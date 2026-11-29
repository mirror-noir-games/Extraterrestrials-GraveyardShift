using GraveyardShift.Aliens;
using UnityEngine;

namespace GraveyardShift.Sound
{
    /// <summary>
    /// Plays sound effects from a pool of voices. It's created at startup and lives across the nightly scene
    /// reloads. Sounds are placed by hand rather than with 3D audio: they're panned toward where they happen on
    /// screen and fade with distance from the camera, so an alarm off to the left is heard on the left. Also plays
    /// the far-off alien calls during a night and pauses everything while the night is paused.
    /// </summary>
    public class GameAudio : MonoBehaviour
    {
        const int VoiceCount = 32;
        /// <summary>A sound that fades with distance plays at full volume anywhere on screen and fades out over this
        /// many cells beyond the screen's edge (the view is 60 cells wide at 16:9 and up to 120 at 32:9, and the camera
        /// stops at the map's edge, so the marine you control isn't always in the middle).</summary>
        const float FadeBeyondView = 24f;
        /// <summary>A sound this far to the side is panned fully in co-op (in single player: the screen's edge).</summary>
        const float PanDistance = 20f;
        const float MaxPan = 0.8f;
        /// <summary>The widest pan in co-op: both players share the speakers, so each one's sounds stay mostly in the
        /// middle (at 0.8 a player standing apart was heard almost only on one side).</summary>
        const float CoopMaxPan = 0.4f;

        static GameAudio s_instance;

        SoundLibrary _library;
        AudioSource[] _voices;
        SoundEffect[] _voiceEffect;
        float[] _voiceStarted;
        /// <summary>Each voice's volume before the radio ducking.</summary>
        float[] _voiceVolume;
        /// <summary>0 normally, 1 fully ducked under a radio line.</summary>
        float _ducked;
        readonly System.Collections.Generic.Dictionary<SoundEffect, float> _lastStart = new();
        float _nextAlienCall;
        float _nextStructureAlarm;
        int _wavesHeard = -1;

        public static SoundLibrary Library => s_instance != null ? s_instance._library : null;

        /// <summary>
        /// Radio ducking: what effects and ambience are multiplied by right now, 1 normally and lower while a radio line
        /// plays (<see cref="SoundLibrary.radioDuck"/>), eased down and back up, so the line is heard over a fight.
        /// Menu sounds aren't ducked.
        /// </summary>
        public static float Duck => s_instance != null && s_instance._library != null ? Mathf.Lerp(1f, s_instance._library.radioDuck, s_instance._ducked) : 1f;

        /// <summary>The same for the music (<see cref="SoundLibrary.radioDuckMusic"/>).</summary>
        public static float MusicDuck => s_instance != null && s_instance._library != null ? Mathf.Lerp(1f, s_instance._library.radioDuckMusic, s_instance._ducked) : 1f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Create()
        {
            var go = new GameObject("GameAudio");
            DontDestroyOnLoad(go);
            s_instance = go.AddComponent<GameAudio>();
            go.AddComponent<MusicPlayer>();
        }

        SoundLoop _heartbeat, _nightBed, _dayBed;
        GameObject _lastSelected;
        NightController.State _lastNightState;
        bool _lowAmmoSaid, _hordeSaid;

        SoundLoop MakeLoop(string name, SoundEffect effect)
        {
            if (effect == null)
            {
                return null;
            }
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.AddComponent<AudioSource>();
            return SoundLoop.Attach(go, effect);
        }

        const float SwarmRadius = 14f;
        SoundLoop _swarm;

        void Awake()
        {
            _library = Resources.Load<SoundLibrary>("SoundLibrary");
            if (_library != null && _library.swarm != null)
            {
                var swarm = new GameObject("Swarm");
                swarm.transform.SetParent(transform, false);
                swarm.AddComponent<AudioSource>();
                _swarm = SoundLoop.Attach(swarm, _library.swarm);
            }
            _heartbeat = MakeLoop("Heartbeat", _library != null ? _library.heartbeat : null);
            _nightBed = MakeLoop("Night Ambience", _library != null ? _library.nightAmbience : null);
            _dayBed = MakeLoop("Day Ambience", _library != null ? _library.dayAmbience : null);
            _voices = new AudioSource[VoiceCount];
            _voiceEffect = new SoundEffect[VoiceCount];
            _voiceStarted = new float[VoiceCount];
            _voiceVolume = new float[VoiceCount];
            for (int i = 0; i < VoiceCount; i++)
            {
                var source = gameObject.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.spatialBlend = 0f;
                _voices[i] = source;
            }
        }

        void OnDestroy()
        {
            if (s_instance == this)
            {
                s_instance = null;
            }
        }

        /// <summary>Plays one version of a sound at a point in the world.</summary>
        public static void Play(SoundEffect effect, Vector2 at, float volumeScale = 1f)
        {
            if (s_instance != null && effect != null)
            {
                s_instance.PlayAt(effect, at, volumeScale);
            }
        }

        AudioSource _ui;

        /// <summary>
        /// A menu sound: centred, full volume, and heard while the night is paused (which pauses every other sound).
        /// </summary>
        public static void PlayUi(SoundEffect effect)
        {
            var self = s_instance;
            if (self == null || effect == null)
            {
                return;
            }
            float now = Time.unscaledTime;
            if (self._lastStart.TryGetValue(effect, out float last) && now - last < effect.minInterval)
            {
                return;
            }
            var clip = effect.PickClip();
            if (clip == null)
            {
                return;
            }
            self._lastStart[effect] = now;
            if (self._ui == null)
            {
                self._ui = self.gameObject.AddComponent<AudioSource>();
                self._ui.playOnAwake = false;
                self._ui.spatialBlend = 0f;
                self._ui.ignoreListenerPause = true;
            }
            self._ui.pitch = 1f + Random.Range(-effect.pitchVariance, effect.pitchVariance);
            self._ui.PlayOneShot(clip, effect.volume * GameSettings.Effects);
        }

        /// <summary>A sound that isn't placed anywhere (a siren over the whole colony, a sting): centred, full volume, for
        /// both players in co-op.</summary>
        public static void PlayEverywhere(SoundEffect effect)
        {
            if (s_instance == null || effect == null)
            {
                return;
            }
            // Not placed at all: in co-op the main camera is player 1's, so placing it there pulled it to their side.
            var camera = Camera.main;
            DevPlacingEverywhere = true;
            try
            {
                s_instance.PlayAt(effect, camera != null ? (Vector2)camera.transform.position : Vector2.zero, 1f, unplaced: true);
            }
            finally
            {
                DevPlacingEverywhere = false;
            }
        }

        /// <summary>The shelter or generator is under attack: sounds the klaxon, at most every few seconds.</summary>
        public static void RaiseStructureAlarm(Vector2 at)
        {
            var self = s_instance;
            if (self == null || self._library == null || Time.time < self._nextStructureAlarm)
            {
                return;
            }
            self._nextStructureAlarm = Time.time + self._library.alarmStructureCooldown;
            Play(self._library.alarmStructure, at);
        }

        /// <summary>
        /// Dev only (<c>AudioProbe</c>): every sound placed, after placing (effect, clip, where, volume, pan, whether it
        /// played: a sound under 1% volume is skipped). <see cref="DevPlacingEverywhere"/> is set during the call for an
        /// unplaced sound.
        /// </summary>
        public static event System.Action<SoundEffect, AudioClip, Vector2, float, float, bool> DevPlayed;
        /// <summary>Dev only: the sound being placed came from <see cref="PlayEverywhere"/>.</summary>
        public static bool DevPlacingEverywhere { get; private set; }

        /// <summary>-1: heard as the game is set (co-op or not); 0 or 1: as in single player or co-op (<see cref="PlaceAs"/>).</summary>
        static int s_devMode = -1;

        /// <summary>
        /// Dev only: where a sound would be heard in single player (from the camera) or in co-op (from the dev stand-ins,
        /// <see cref="World.SplitScreen.DevPlayer1"/> and <c>DevPlayer2</c>), whichever the game is in now, so a probe can
        /// compare the two on the same night.
        /// </summary>
        public static void PlaceAs(bool coop, Vector2 at, float falloff, float range, out float volume, out float pan)
        {
            s_devMode = coop ? 1 : 0;
            try
            {
                Place(at, falloff, range, out volume, out pan);
            }
            finally
            {
                s_devMode = -1;
            }
        }

        static bool CoopListeners(out Vector2 first, out Vector2 second)
        {
            if (s_devMode == 0)
            {
                first = second = default;
                return false;
            }
            return s_devMode == 1 ? World.SplitScreen.DevPlayers(out first, out second) : World.SplitScreen.CoopMarines(out first, out second);
        }

        /// <summary>Like <see cref="Place(Vector2, float, out float, out float)"/>, but for an ambient sound with a hearing
        /// range: loudest where you stand, fading to nothing <paramref name="range"/> cells away (from the nearer player in
        /// co-op; the marine you control otherwise), fading evenly with distance.</summary>
        public static void Place(Vector2 at, float falloff, float range, out float volume, out float pan)
        {
            Place(at, falloff, out volume, out pan);
            if (range <= 0f)
            {
                return;
            }
            float distance;
            if (CoopListeners(out var first, out var second))
            {
                distance = Mathf.Min(Vector2.Distance(at, first), Vector2.Distance(at, second));
            }
            else
            {
                // From the marine you control (the camera stops at the map's edge, so it isn't always on him); in co-op
                // with player 1's marine dead, the other player's, whom the camera follows.
                var marine = Marines.PlayerMarineInput.Lead;
                var camera = Camera.main;
                Vector2 listener = marine != null ? (Vector2)marine.transform.position : camera != null ? (Vector2)camera.transform.position : at;
                distance = Vector2.Distance(at, listener);
            }
            float near = 1f - Mathf.Clamp01(distance / range);
            volume = Mathf.Lerp(volume, near, falloff);
        }

        /// <summary>Volume (0-1) and stereo pan for a sound at a point, as heard from the camera.</summary>
        public static void Place(Vector2 at, float falloff, out float volume, out float pan)
        {
            var camera = Camera.main;
            if (camera == null)
            {
                volume = 1f;
                pan = 0f;
                return;
            }
            float beyond;
            if (CoopListeners(out var first, out var second))
            {
                // Local co-op: heard from whichever player is nearer, as far as a single-player view around them reaches
                // (so nothing goes quieter than in single player), panned gently from the point between them.
                beyond = Mathf.Min(BeyondView(at - first), BeyondView(at - second));
                pan = Mathf.Clamp((at.x - (first.x + second.x) * 0.5f) / PanDistance, -1f, 1f) * CoopMaxPan;
            }
            else
            {
                // How far outside the view the sound is (0 on screen), and where it is across the screen for the pan.
                Vector2 offset = at - (Vector2)camera.transform.position;
                float halfHeight = camera.orthographic ? camera.orthographicSize : 17f;
                float halfWidth = halfHeight * camera.aspect;
                float dx = Mathf.Max(0f, Mathf.Abs(offset.x) - halfWidth), dy = Mathf.Max(0f, Mathf.Abs(offset.y) - halfHeight);
                beyond = Mathf.Sqrt(dx * dx + dy * dy);
                pan = Mathf.Clamp(offset.x / Mathf.Max(1f, halfWidth), -1f, 1f) * MaxPan;
            }
            float fade = 1f - Mathf.Clamp01(beyond / FadeBeyondView);
            volume = Mathf.Lerp(1f, fade * fade, falloff);
        }

        /// <summary>How far a point (from a player) lies outside a single-player view centred on them, in cells.</summary>
        static float BeyondView(Vector2 offset)
        {
            float halfHeight = World.GameView.Height * 0.5f / World.GameView.Ppu, halfWidth = World.GameView.Width * 0.5f / World.GameView.Ppu;
            float dx = Mathf.Max(0f, Mathf.Abs(offset.x) - halfWidth), dy = Mathf.Max(0f, Mathf.Abs(offset.y) - halfHeight);
            return Mathf.Sqrt(dx * dx + dy * dy);
        }

        void PlayAt(SoundEffect effect, Vector2 at, float volumeScale, bool unplaced = false)
        {
            float now = Time.unscaledTime;
            if (_lastStart.TryGetValue(effect, out float last) && now - last < effect.minInterval)
            {
                return;
            }
            float volume = 1f, pan = 0f;
            if (!unplaced)
            {
                Place(at, effect.falloff, effect.range, out volume, out pan);
            }
            volume *= effect.volume * volumeScale * GameSettings.Effects;
            var clip = effect.PickClip();
            DevPlayed?.Invoke(effect, clip, at, volume, pan, volume >= 0.01f && clip != null);
            if (volume < 0.01f || clip == null)
            {
                return;
            }
            _lastStart[effect] = now;

            int voice = PickVoice(effect);
            var source = _voices[voice];
            source.Stop();
            source.clip = clip;
            _voiceVolume[voice] = volume;
            source.volume = volume * Duck;
            source.panStereo = pan;
            source.pitch = 1f + Random.Range(-effect.pitchVariance, effect.pitchVariance);
            source.Play();
            _voiceEffect[voice] = effect;
            _voiceStarted[voice] = now;
        }

        /// <summary>A free voice; or, if the sound is at its limit, its oldest copy; or else the oldest voice.</summary>
        int PickVoice(SoundEffect effect)
        {
            int copies = 0, oldestCopy = -1, free = -1, oldest = 0;
            for (int i = 0; i < VoiceCount; i++)
            {
                if (!_voices[i].isPlaying)
                {
                    if (free < 0)
                    {
                        free = i;
                    }
                    continue;
                }
                if (_voiceEffect[i] == effect)
                {
                    copies++;
                    if (oldestCopy < 0 || _voiceStarted[i] < _voiceStarted[oldestCopy])
                    {
                        oldestCopy = i;
                    }
                }
                if (_voiceStarted[i] < _voiceStarted[oldest])
                {
                    oldest = i;
                }
            }
            if (copies >= effect.maxVoices)
            {
                return oldestCopy;
            }
            return free >= 0 ? free : oldest;
        }

        void Update()
        {
            var night = NightController.Instance;
            AudioListener.pause = night != null && night.Current == NightController.State.Paused;
            UpdateDuck();
            UpdateSwarm(night);
            UpdateMenus();
            UpdateMoments(night);
            UpdateBeds(night);
            if (night == null || !night.IsCombatActive || _library == null || _library.alienCall == null)
            {
                _nextAlienCall = Time.time + Random.Range(2f, 6f);
                _wavesHeard = -1;
                return;
            }
            var plan = NightPlan.Current;
            // A wave announces itself with a call from outside the fence, unless the rain drowns it out.
            int waves = plan != null ? plan.WavesStarted(night.Progress) : -1;
            bool waveStarted = waves > _wavesHeard && !World.NightConditions.Rainy;
            if (waves > _wavesHeard && _wavesHeard >= 0)
            {
                PlayEverywhere(_library.waveSiren);   // the colony's siren, rain or not
            }
            _wavesHeard = waves;
            if (waveStarted || Time.time >= _nextAlienCall)
            {
                // Calls come more often in the quiet stretches, where they build the tension.
                bool calm = plan == null || plan.WaveAmount(night.Progress) < 0.2f;
                float interval = Random.Range(_library.alienCallInterval.x, _library.alienCallInterval.y);
                _nextAlienCall = Time.time + (calm ? interval * 0.6f : interval);
                if (AlienSpawner.TryRandomSpawnPoint(out Vector2 point))
                {
                    Play(_library.alienCall, point, (waveStarted ? 1.4f : 1f) * World.NightConditions.AlienVolume);
                }
            }
        }

        /// <summary>Eases the radio ducking toward a line playing or not, and applies it to the voices already playing.</summary>
        void UpdateDuck()
        {
            if (_library == null)
            {
                return;
            }
            bool talking = Radio.Talking && !AudioListener.pause;
            float seconds = talking ? _library.radioDuckIn : _library.radioDuckOut;
            _ducked = Mathf.MoveTowards(_ducked, talking ? 1f : 0f, Time.unscaledDeltaTime / Mathf.Max(0.01f, seconds));
            float duck = Duck;
            for (int i = 0; i < VoiceCount; i++)
            {
                if (_voices[i].isPlaying)
                {
                    _voices[i].volume = _voiceVolume[i] * duck;
                }
            }
        }

        /// <summary>The swarm ambience: on during combat, as loud as the number of aliens near the camera, from the camera.</summary>
        /// <summary>A click whenever the selection moves to another button or row (not when a menu first opens).</summary>
        void UpdateMenus()
        {
            var events = UnityEngine.EventSystems.EventSystem.current;
            var selected = events != null ? events.currentSelectedGameObject : null;
            if (selected != _lastSelected && selected != null && _lastSelected != null && _lastSelected.activeInHierarchy && _library != null)
            {
                PlayUi(_library.uiMove);
            }
            _lastSelected = selected;
        }

        /// <summary>Nightfall, the wave siren, the horde horn, the defeat sting and the low-ammo warning.</summary>
        void UpdateMoments(NightController night)
        {
            if (_library == null)
            {
                return;
            }
            var state = night != null ? night.Current : NightController.State.Idle;
            if (state != _lastNightState)
            {
                if (state == NightController.State.Intro)
                {
                    PlayEverywhere(_library.nightStart);
                    _lowAmmoSaid = _hordeSaid = false;
                }
                else if (state == NightController.State.Lost)
                {
                    PlayEverywhere(_library.defeatSting);
                }
                _lastNightState = state;
            }
            if (night == null || !night.IsCombatActive)
            {
                return;
            }
            var plan = NightPlan.Current;
            if (!_hordeSaid && plan != null && plan.HordeJustStarted(night.Progress, 0.035f))
            {
                _hordeSaid = true;
                PlayEverywhere(_library.hordeHorn);
            }
            if (!_lowAmmoSaid && Combat.AmmoPool.Rounds < _library.lowAmmoAt)
            {
                _lowAmmoSaid = true;
                PlayUi(_library.lowAmmo);
            }
        }

        /// <summary>The ambience beds (night, day shift) and the heartbeat while your marine is badly hurt.</summary>
        void UpdateBeds(NightController night)
        {
            var camera = Camera.main;
            Vector2 at = camera != null ? (Vector2)camera.transform.position : Vector2.zero;
            bool nightOn = night != null && night.Current is NightController.State.Intro or NightController.State.Playing or NightController.State.Paused;
            if (_nightBed != null)
            {
                _nightBed.transform.position = at;
                _nightBed.Playing = nightOn;
            }
            if (_dayBed != null)
            {
                _dayBed.transform.position = at;
                _dayBed.Playing = Campaign.ShiftDirector.OnDayShift;
            }
            if (_heartbeat != null)
            {
                _heartbeat.transform.position = at;
                bool hurt = false;
                if (nightOn && night.Current != NightController.State.Paused)
                {
                    foreach (var marine in Marines.Marine.Alive)
                    {
                        if (marine.IsControlled && marine.Health.Fraction < _library.heartbeatBelow)
                        {
                            hurt = true;
                        }
                    }
                }
                _heartbeat.Playing = hurt;
            }
        }

        void UpdateSwarm(NightController night)
        {
            if (_swarm == null)
            {
                return;
            }
            var camera = Camera.main;
            int near = 0;
            if (camera != null && night != null && night.IsCombatActive)
            {
                // In co-op, as loud as the crowd around the busier player (the point between them can be empty ground).
                near = World.SplitScreen.CoopMarines(out var first, out var second)
                    ? Mathf.Max(Alien.CountNear(first, SwarmRadius), Alien.CountNear(second, SwarmRadius))
                    : Alien.CountNear(World.SplitScreen.ListenerPoint, SwarmRadius);
            }
            if (camera != null)
            {
                _swarm.transform.position = (Vector2)camera.transform.position;
            }
            _swarm.Playing = near > 0;
            _swarm.VolumeScale = Mathf.Clamp01((float)near / Mathf.Max(1, _library.swarmFullCount)) * World.NightConditions.AlienVolume;
        }
    }
}
