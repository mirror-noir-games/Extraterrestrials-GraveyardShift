using System;
using System.Collections.Generic;
using GraveyardShift.Aliens;
using GraveyardShift.Combat;
using GraveyardShift.Marines;
using GraveyardShift.UI;
using GraveyardShift.World;
using UnityEngine;
using UnityEngine.UI;

namespace GraveyardShift.Sound
{
    /// <summary>
    /// The voices: marines on the radio at night and Colony control by day (lines in Resources/VoiceLibrary). One
    /// line at a time, each event with its own cooldown, and a subtitle with the speaker's name (Settings: Voices,
    /// Subtitles). Created at startup and kept across the nightly scene reloads. It watches the night itself (start,
    /// waves, breaches, the shelter and generator, Bruisers, ammo, quiet spells, dawn) and listens to the game's
    /// events (help calls, switching, marines down, turrets lost, grenades, Grabbers); the day shift calls
    /// <see cref="Say"/> for its actions. Night lines are recorded with the radio sound baked in.
    /// </summary>
    public class Radio : MonoBehaviour
    {
        const string Control = "Colony control";

        static Radio s_instance;

        /// <summary>Nights in the campaign, so the last one gets its own opening line.</summary>
        public static int Nights { get; set; } = 10;

        VoiceLibrary _library;
        AudioSource _source;
        Text _subtitle;
        /// <summary>The dark see-through box behind the subtitle, sized to the text; the text sits inside it.</summary>
        RectTransform _subtitleRect;
        /// <summary>Padding between the subtitle box's edge and the text (reference units, whole art pixels).</summary>
        static readonly Vector2 SubtitlePadding = new(8f * UiPixels.Size, 4f * UiPixels.Size);
        float _busyUntil, _subtitleUntil, _speakingUntil, _startedAt = float.NegativeInfinity;
        string _speaker;

        /// <summary>Whether this marine started a line in the last <paramref name="seconds"/> (the HUD marks where
        /// the voice comes from).</summary>
        public static bool SpokeRecently(string marineName, float seconds) =>
            s_instance != null && s_instance._speaker != null && s_instance._speaker == marineName
            && Time.unscaledTime - s_instance._startedAt < seconds;

        /// <summary>Whether this marine is talking on the radio right now (their squad card shows it).</summary>
        public static bool IsSpeaking(string marineName) =>
            s_instance != null && s_instance._speaker != null && s_instance._speaker == marineName && Time.unscaledTime < s_instance._speakingUntil;
        readonly Dictionary<string, float> _readyAt = new();
        readonly Dictionary<string, List<VoiceLibrary.Line>> _groups = new();
        readonly Dictionary<string, VoiceLibrary.Line> _lines = new();

        // What the night has done so far, to notice changes.
        NightController _night;
        NightController.State _lastState;
        float _shelterLast = -1f, _generatorLast = -1f;
        bool _shelterLowSaid, _powerLowSaid, _lowAmmoSaid, _emptySaid, _bruiserSaid, _dawnCalled;
        readonly bool[] _wasReloading = new bool[2];   // per player
        float _nextScan, _quietSince = -1f;
        bool _waveFought;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Create()
        {
            var go = new GameObject("Radio");
            DontDestroyOnLoad(go);
            s_instance = go.AddComponent<Radio>();
        }

        void Awake()
        {
            _library = Resources.Load<VoiceLibrary>("VoiceLibrary");
            _source = gameObject.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.spatialBlend = 0f;
            if (_library != null)
            {
                foreach (var line in _library.lines)
                {
                    _lines[line.id] = line;
                    if (!_groups.TryGetValue(line.group, out var list))
                    {
                        _groups[line.group] = list = new List<VoiceLibrary.Line>();
                    }
                    list.Add(line);
                }
            }
            BuildSubtitle();
        }

        void OnEnable()
        {
            MarineAI.CalledForHelp += OnHelp;
            Squad.TookControl += OnTookControl;
            Marine.AnyDied += OnMarineDied;
            Turret.Destroyed += OnTurretDestroyed;
            ProjectilePool.GrenadeLaunched += OnGrenade;
            Alien.Grabbed += OnGrabbed;
            AbductionManager.ColonistRescued += OnRescued;
            AbductionManager.ColonistLost += OnLost;
            World.FenceBreaches.Opened += OnBreach;
            AlienRouting.PlanRolled += OnPlanRolled;
        }

        void OnDisable()
        {
            MarineAI.CalledForHelp -= OnHelp;
            Squad.TookControl -= OnTookControl;
            Marine.AnyDied -= OnMarineDied;
            Turret.Destroyed -= OnTurretDestroyed;
            ProjectilePool.GrenadeLaunched -= OnGrenade;
            Alien.Grabbed -= OnGrabbed;
            AbductionManager.ColonistRescued -= OnRescued;
            AbductionManager.ColonistLost -= OnLost;
            World.FenceBreaches.Opened -= OnBreach;
            AlienRouting.PlanRolled -= OnPlanRolled;
        }

        // ---------- Saying lines ----------

        /// <summary>
        /// Says one line of a group (n_wave) or a single line (d_turret_2) in the speaker's voice: a marine's name, or
        /// null for Colony control. Skipped while another line plays (unless <paramref name="interrupt"/>) or while the
        /// group is on its cooldown. True if it played.
        /// </summary>
        /// <summary>Dev only (<c>AudioProbe</c>): the source the lines play on.</summary>
        public static AudioSource DevSource => s_instance != null ? s_instance._source : null;

        /// <summary>A line is playing right now (the story beats wait for each line to end).</summary>
        public static bool Talking => s_instance != null && s_instance._source != null && s_instance._source.isPlaying;

        /// <summary>Stops the line playing now and hides its subtitle (a story beat skipped).</summary>
        public static void Stop()
        {
            if (s_instance == null)
            {
                return;
            }
            s_instance._source.Stop();
            s_instance._busyUntil = s_instance._speakingUntil = 0f;
            s_instance._subtitleUntil = 0f;
            if (s_instance._subtitleRect != null)
            {
                s_instance._subtitleRect.gameObject.SetActive(false);
            }
        }

        public static bool Say(string groupOrLine, string speaker = null, float cooldown = 8f, bool interrupt = false)
        {
            return s_instance != null && s_instance.SayLine(groupOrLine, speaker, cooldown, interrupt);
        }

        bool SayLine(string key, string speaker, float cooldown, bool interrupt)
        {
            if (_library == null)
            {
                return false;
            }
            float now = Time.unscaledTime;
            if ((!interrupt && now < _busyUntil) || (_readyAt.TryGetValue(key, out float ready) && now < ready))
            {
                return false;
            }
            var voice = VoiceOf(speaker);
            var choices = new List<VoiceLibrary.Line>();
            if (_lines.TryGetValue(key, out var single))
            {
                choices.Add(single);
            }
            else if (_groups.TryGetValue(key, out var group))
            {
                choices.AddRange(group);
            }
            choices.RemoveAll(l => l.clips == null || (int)voice >= l.clips.Length || l.clips[(int)voice] == null);
            if (choices.Count == 0)
            {
                return false;
            }
            var line = choices[UnityEngine.Random.Range(0, choices.Count)];
            var clip = line.clips[(int)voice];
            _source.Stop();
            _source.clip = clip;
            _source.volume = _library.volume * GameSettings.VoiceVolume / 10f;
            _source.Play();
            _busyUntil = now + clip.length + 0.4f;
            _speaker = speaker;
            _startedAt = now;
            _speakingUntil = now + clip.length;
            _readyAt[key] = now + Mathf.Max(cooldown, clip.length);
            ShowSubtitle(speaker == null ? Control : speaker, line.text, clip.length + 1.2f);
            return true;
        }

        VoiceLibrary.Voice VoiceOf(string speaker)
        {
            if (string.IsNullOrEmpty(speaker))
            {
                return VoiceLibrary.Voice.Control;
            }
            foreach (var s in _library.speakers)
            {
                if (speaker.EndsWith(s.surname, StringComparison.OrdinalIgnoreCase))
                {
                    return s.voice;
                }
            }
            return VoiceLibrary.Voice.RecruitA;
        }

        // ---------- Subtitle ----------

        void BuildSubtitle()
        {
            var canvasObject = new GameObject("Radio Subtitle");
            canvasObject.transform.SetParent(transform, false);
            var canvas = canvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 450;   // over the HUD and the day shift, under the transitions and the pause menu
            UiScale.AddTo(canvasObject);
            var back = new GameObject("Subtitle", typeof(RectTransform)).AddComponent<Image>();
            back.transform.SetParent(canvasObject.transform, false);
            back.color = new Color(0.02f, 0.03f, 0.05f, 0.6f);
            back.raycastTarget = false;
            _subtitleRect = back.rectTransform;
            var go = new GameObject("Text", typeof(RectTransform));
            go.transform.SetParent(back.transform, false);
            _subtitle = go.AddComponent<Text>();
            GameFont.Apply(_subtitle, 28);
            _subtitle.alignment = TextAnchor.MiddleCenter;
            _subtitle.horizontalOverflow = HorizontalWrapMode.Wrap;
            _subtitle.verticalOverflow = VerticalWrapMode.Overflow;
            _subtitle.raycastTarget = false;
            _subtitle.supportRichText = true;
            var outline = go.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.9f);
            outline.effectDistance = new Vector2(2f, -2f);
            var textRect = _subtitle.rectTransform;
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = SubtitlePadding;
            textRect.offsetMax = -SubtitlePadding;
            back.gameObject.SetActive(false);
        }

        bool SubtitleShowing => _subtitleRect != null && _subtitleRect.gameObject.activeSelf;

        /// <summary>How far below the top the night subtitle starts (set by the night HUD from the toast's size).</summary>
        public static float NightSubtitleTop = 108f;

        void ShowSubtitle(string speaker, string text, float seconds)
        {
            if (!GameSettings.Subtitles || _subtitle == null)
            {
                return;
            }
            _subtitle.text = $"<color=#f2a33a>{speaker.ToUpperInvariant()}:</color> {text}";
            _subtitleUntil = Time.unscaledTime + seconds;
            _subtitleRect.gameObject.SetActive(true);
            PlaceSubtitle();
        }

        /// <summary>
        /// At night in the top-centre band under the toast's two lines (TopCentre: clear of the toast and the side task
        /// panel, growing downward); by day centred on the map, just above its bottom edge (DayMapView), on every
        /// difficulty. The box hugs the text, up to the line width. Runs every frame while the subtitle shows, so it
        /// follows a window resize or the day map moving.
        /// </summary>
        void PlaceSubtitle()
        {
            bool day = _dayScreen != null ? _dayScreen.IsOpen : (_dayScreen = FindAnyObjectByType<DayScreen>()) is { IsOpen: true };
            float frameWidth = _subtitleRect.parent is RectTransform frame ? frame.rect.width : 1920f;
            _subtitle.alignment = day ? TextAnchor.LowerCenter : TextAnchor.UpperCenter;
            // By day the map view says where (in 0-1 of the picture, so it holds on any screen shape).
            _subtitleRect.anchorMin = _subtitleRect.anchorMax = day ? DayMapView.SubtitleAnchor : new Vector2(0.5f, 1f);
            _subtitleRect.pivot = day ? new Vector2(0.5f, 0f) : new Vector2(0.5f, 1f);
            _subtitleRect.anchoredPosition = day ? Vector2.zero : new Vector2(0f, -NightSubtitleTop);
            // The longest line the text may take, then the box shrunk to what the text needs.
            float maxWidth = day ? 1000f : TopCentre.BandWidth(frameWidth);
            float width = Mathf.Min(maxWidth, _subtitle.preferredWidth);
            _subtitleRect.sizeDelta = new Vector2(width + SubtitlePadding.x * 2f, 0f);
            _subtitleRect.sizeDelta = new Vector2(_subtitleRect.sizeDelta.x, _subtitle.preferredHeight + SubtitlePadding.y * 2f);
        }

        DayScreen _dayScreen;

        // ---------- Watching the night ----------

        void Update()
        {
            if (SubtitleShowing)
            {
                if (Time.unscaledTime > _subtitleUntil)
                {
                    _subtitleRect.gameObject.SetActive(false);
                }
                else
                {
                    PlaceSubtitle();
                }
            }
            var night = NightController.Instance;
            if (night != _night)
            {
                _night = night;
                ResetNight();
            }
            if (night == null)
            {
                return;
            }
            var state = night.Current;
            if (state != _lastState)
            {
                if (state == NightController.State.Playing && _lastState == NightController.State.Intro)
                {
                    // The evacuation night only: the endless shift's nights past it are ordinary ones.
                    bool endless = Campaign.CampaignState.Current != null && Campaign.CampaignState.Current.endless;
                    Say(night.NightNumber >= Nights && !endless ? "n_last" : "n_start", RandomMarine(true), 0f, true);
                }
                else if (state == NightController.State.Won)
                {
                    Say("n_dawn", RandomMarine(false), 0f, true);
                }
                _lastState = state;
            }
            // Dawn with aliens still about: the squad finishes them off.
            if (night.DawnReached && !_dawnCalled && state == NightController.State.Playing)
            {
                _dawnCalled = true;
                if (GraveyardShift.Aliens.AlienSpawner.TotalAlive > 0)
                {
                    Say("n_mopup", RandomMarine(false), 0f, true);
                }
            }
            if (state != NightController.State.Playing)
            {
                return;
            }
            WatchStructures();
            WatchAmmo();
            if (Time.time >= _nextScan)
            {
                _nextScan = Time.time + 0.5f;
                ScanAliens(night);
            }
        }

        void ResetNight()
        {
            _lastState = _night != null ? _night.Current : NightController.State.Idle;
            _shelterLast = _generatorLast = -1f;
            _shelterLowSaid = _powerLowSaid = _lowAmmoSaid = _emptySaid = _bruiserSaid = _dawnCalled = false;
            System.Array.Clear(_wasReloading, 0, _wasReloading.Length);
            _quietSince = -1f;
            _waveFought = false;
            _planCall = null;
        }

        void WatchStructures()
        {
            if (Shelter.Instance != null)
            {
                float f = Shelter.Instance.Health.Fraction;
                if (_shelterLast >= 0f && f < _shelterLast - 0.0001f)
                {
                    if (f < 0.3f && !_shelterLowSaid)
                    {
                        _shelterLowSaid = Say("n_shelter_low", RandomMarine(false), 0f, true);
                    }
                    else
                    {
                        Say("n_shelter", RandomMarine(false), 20f);
                    }
                }
                _shelterLast = f;
            }
            if (Generator.Instance != null)
            {
                float f = Generator.Instance.Health.Fraction;
                if (_generatorLast >= 0f && f < _generatorLast - 0.0001f)
                {
                    if (f <= 0f)
                    {
                        // Blown up: the colony is blacked out.
                        Say("n_generator_lost", RandomMarine(false), 0f, true);
                    }
                    else if (f < 0.5f && !_powerLowSaid)
                    {
                        _powerLowSaid = Say("n_power_low", RandomMarine(false), 0f, true);
                    }
                    else
                    {
                        Say("n_generator", RandomMarine(false), 20f);
                    }
                }
                _generatorLast = f;
            }
        }

        void WatchAmmo()
        {
            var player = PlayerMarine();
            if (AmmoPool.Rounds <= 0 && !_emptySaid)
            {
                _emptySaid = Say("n_empty", player?.DisplayName, 0f, true);
            }
            else if (AmmoPool.Rounds < 200 && !_lowAmmoSaid)
            {
                _lowAmmoSaid = Say("n_low_ammo", player?.DisplayName, 0f);
            }
            // Each player's own reloads (both in local co-op).
            foreach (var input in PlayerMarineInput.All)
            {
                var marine = input != null ? input.Marine : null;
                int i = input != null ? Mathf.Clamp(input.Index, 0, _wasReloading.Length - 1) : 0;
                bool reloading = marine != null && !marine.Health.IsDead && marine.Weapon.IsReloading;
                if (reloading && !_wasReloading[i] && UnityEngine.Random.value < 0.3f)
                {
                    Say("n_reload", marine.DisplayName, 10f);
                }
                _wasReloading[i] = reloading;
            }
        }

        /// <summary>Waves, breaches, the first Bruiser in view, and quiet once a wave is over.</summary>
        void ScanAliens(NightController night)
        {
            var plan = NightPlan.Current;
            if (plan != null && plan.WaveJustStarted(night.Progress, 0.02f))
            {
                Say("n_wave", RandomMarine(false), 25f);
            }
            SayPlanCall();
            int alive = AlienSpawner.TotalAlive;
            if (alive >= 6)
            {
                _waveFought = true;
                _quietSince = -1f;
            }
            else if (alive == 0 && _waveFought)
            {
                if (_quietSince < 0f)
                {
                    _quietSince = Time.time;
                }
                else if (Time.time - _quietSince > 20f && Say("n_calm", RandomMarine(false), 30f))
                {
                    _waveFought = false;
                }
            }

            var burrows = BurrowManager.Instance;
            var camera = Camera.main;
            var camera2 = World.SplitScreen.Player2Camera;   // player 2's half, while split
            foreach (var alien in Alien.Active)
            {
                if (!alien.isActiveAndEnabled || alien.Data == null)
                {
                    continue;
                }
                Vector2 at = alien.transform.position;
                // Breach: a Sprinter or Bruiser inside the fence (Crawlers and Grabbers come up inside anyway).
                if (burrows != null && !alien.Data.digs && !alien.IsSnatcher && burrows.Interior.Contains(Vector2Int.FloorToInt(at)))
                {
                    Say("n_breach", RandomMarine(false), 40f);
                }
                if (!_bruiserSaid && alien.Data.targetsStructures)
                {
                    // Whoever sees it first says it.
                    if (InView(camera, at))
                    {
                        _bruiserSaid = Say("n_brute", PlayerMarine()?.DisplayName, 0f, true);
                    }
                    else if (InView(camera2, at))
                    {
                        _bruiserSaid = Say("n_brute", MarineOf(1)?.DisplayName, 0f, true);
                    }
                }
            }
        }

        // ---------- Game events ----------

        void OnHelp(Marine marine, string post)
        {
            // The post's own line now and then: "Heavy contact at the east gate!" (posts are East, North, South).
            int index = post switch { "East gate" => 1, "North gate" => 2, "South gate" => 3, _ => 0 };
            if (index > 0 && UnityEngine.Random.value < 0.5f && Say($"n_help_post_{index}", marine.DisplayName, 12f))
            {
                return;
            }
            Say("n_help", marine.DisplayName, 10f);
        }

        void OnTookControl(Marine marine, bool wasCalling)
        {
            if (_night == null || _night.Current != NightController.State.Playing)
            {
                return;
            }
            Say(wasCalling ? "n_saved" : "n_switch", marine.DisplayName, wasCalling ? 6f : 12f, wasCalling);
        }

        static readonly string[] Fallen = { "Okafor", "Lindqvist", "Moreno", "Nakamura", "Brandt", "Achebe", "Kowal", "Silva", "Doyle" };

        void OnMarineDied(Marine marine)
        {
            var speaker = RandomMarine(false, marine);
            if (speaker == null)
            {
                return;
            }
            int index = Array.FindIndex(Fallen, n => marine.DisplayName.EndsWith(n, StringComparison.OrdinalIgnoreCase));
            if (!(index >= 0 && Say($"n_down_name_{index + 1}", speaker, 0f, true)))
            {
                Say("n_down", speaker, 0f, true);
            }
        }

        void OnTurretDestroyed(Turret turret) => Say("n_turret", RandomMarine(false), 15f);

        void OnGrenade() => Say("n_grenade", PlayerMarine()?.DisplayName, 12f);

        void OnGrabbed(Alien alien) => Say("n_grab", RandomMarine(false), 10f, true);

        void OnRescued() => Say("n_rescued", PlayerMarine()?.DisplayName, 5f, true);

        /// <summary>A Bruiser smashed the fence open: which side.</summary>
        void OnBreach(int section)
        {
            var breaches = World.FenceBreaches.Instance;
            if (breaches != null)
            {
                Say($"n_fence_{breaches.SideOf(section)}", RandomMarine(true), 0f, true);
            }
        }

        void OnLost() => Say("n_lost", RandomMarine(false), 5f, true);

        // A cunning wave's plan, called out a few seconds after it starts (after the wave call, as the aliens get going).
        string _planCall;
        float _planCallFrom, _planCallUntil;

        /// <summary>A Flank wave (with the side they come round to) or a Probe wave: queued for the radio.</summary>
        void OnPlanRolled(AlienRouting.WavePlan plan, Vector2 flank)
        {
            string key = plan == AlienRouting.WavePlan.Flank ? $"n_flank_{SideName(flank)}"
                : plan == AlienRouting.WavePlan.Probe ? "n_probe" : null;
            if (key == null)
            {
                return;
            }
            _planCall = key;
            _planCallFrom = Time.time + UnityEngine.Random.Range(4f, 8f);
            _planCallUntil = _planCallFrom + 15f;
        }

        void SayPlanCall()
        {
            if (_planCall == null || Time.time < _planCallFrom)
            {
                return;
            }
            // Waits while another line plays, and gives up if the moment has passed.
            if (Time.time > _planCallUntil || Say(_planCall, RandomMarine(false), 20f))
            {
                _planCall = null;
            }
        }

        static string SideName(Vector2 direction) => Mathf.Abs(direction.x) > Mathf.Abs(direction.y)
            ? (direction.x > 0f ? "east" : "west")
            : (direction.y > 0f ? "north" : "south");

        // ---------- Speakers ----------

        static bool InView(Camera camera, Vector2 at)
        {
            if (camera == null)
            {
                return false;
            }
            var view = camera.WorldToViewportPoint(at);
            return view.x > 0f && view.x < 1f && view.y > 0f && view.y < 1f;
        }

        /// <summary>The marine you lead (in co-op player 1's, or player 2's while player 1 has none alive).</summary>
        static Marine PlayerMarine() => PlayerMarineInput.Lead;

        static Marine MarineOf(int index)
        {
            foreach (var input in PlayerMarineInput.All)
            {
                if (input != null && input.Index == index)
                {
                    return input.Marine;
                }
            }
            return null;
        }

        /// <summary>A living marine's name: anyone, or preferring one you don't control (a radio call), never <paramref name="not"/>.</summary>
        static readonly List<Marine> s_pool = new();

        static string RandomMarine(bool anyone, Marine not = null)
        {
            var player = PlayerMarine();
            var pool = s_pool;
            pool.Clear();
            foreach (var m in Marine.Alive)
            {
                // A radio call comes from a marine nobody leads (neither player's in co-op).
                if (m != not && (anyone || !PlayerMarineInput.IsControlled(m)))
                {
                    pool.Add(m);
                }
            }
            if (pool.Count == 0 && player != null && player != not)
            {
                pool.Add(player);
            }
            return pool.Count > 0 ? pool[UnityEngine.Random.Range(0, pool.Count)].DisplayName : null;
        }
    }
}
