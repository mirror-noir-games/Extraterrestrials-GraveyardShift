using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using GraveyardShift.Aliens;
using GraveyardShift.Campaign;
using GraveyardShift.Marines;
using GraveyardShift.Sound;
using GraveyardShift.World;
using UnityEngine;

namespace GraveyardShift.Dev
{
    /// <summary>
    /// The sound mix of one night, measured, to compare single player with local co-op. Run a desktop player with
    /// <c>-audioprobe out/solo -audiocoop 0 -audionight 7 -audiosecs 200 -audioweather Clear</c>. The AI squad plays the
    /// night in real time; two of its marines stand in for player 1 and player 2 (the camera on player 1; with
    /// <c>-audiocoop 1</c> sounds are heard as in co-op, from both). Every few seconds it plays a side-task or quest cue
    /// (supply drop, breaker, colonists found, siren...) at the shelter, the generator or a marine, and a story radio line.
    /// Writes <c>out_sounds.csv</c> (every sound placed: its volume and pan as played, and as it would be in single player
    /// and in co-op at the same moment), <c>out_meter.csv</c> (the finished mix each second, left and right, from
    /// <see cref="AudioMeter"/>) and <c>out_pan.csv</c> (a calibration of Unity's stereo pan, measured at the start).
    /// <c>Tools/Audio/analyze_probe.py</c> sums them up. It plays out loud.
    /// </summary>
    [DefaultExecutionOrder(200)]   // after the cameras
    public class AudioProbe : MonoBehaviour
    {
        const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
        const float CueEvery = 8f, LineEvery = 24f, PickPlayer2At = 20f;

        int _night = 7, _secs = 200;
        bool _coop;
        NightWeather.Kind _weather = NightWeather.Kind.Clear;
        string _out;

        AudioMeter _meter, _radioMeter;
        readonly StringBuilder _sounds = new("t,kind,name,everywhere,loc,dist1,dist2,sep,played,vol,pan,solo_vol,solo_pan,coop_vol,coop_pan,clip_db\n");
        readonly StringBuilder _mix = new("t,left_db,right_db,peak_db,frames,aliens,sep,radio,sounds,radio_db\n");
        readonly StringBuilder _pan = new("pan,left_db,right_db\n");
        readonly Dictionary<AudioClip, float> _clipDb = new();
        bool _running;
        float _start;
        string _cueLoc;
        int _soundsThisSecond;
        AudioClip _lastLine;
        float _lastLineTime;
        bool _player2Picked;
        string _sourceCheck = "";

        static string F(float v) => float.IsNaN(v) ? "" : v.ToString("0.###", CultureInfo.InvariantCulture);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void StartIfAsked()
        {
            string prefix = SimOptions.Arg("-audioprobe", null);
            if (string.IsNullOrEmpty(prefix) || FindAnyObjectByType<AudioProbe>() != null)
            {
                return;
            }
            var go = new GameObject("Audio Probe");
            DontDestroyOnLoad(go);
            var probe = go.AddComponent<AudioProbe>();
            probe._out = prefix;
            probe._coop = SimOptions.Arg("-audiocoop", "0") == "1";
            probe._night = int.Parse(SimOptions.Arg("-audionight", "7"));
            probe._secs = int.Parse(SimOptions.Arg("-audiosecs", "200"));
            probe._weather = (NightWeather.Kind)System.Enum.Parse(typeof(NightWeather.Kind), SimOptions.Arg("-audioweather", "Clear"));
        }

        static ShiftDirector Director => FindAnyObjectByType<ShiftDirector>();

        IEnumerator Start()
        {
            Tours.Suppressed = true;
            Application.runInBackground = true;
            while (Director == null || Shelter.Instance == null || Generator.Instance == null)
            {
                yield return null;
            }
            // A new campaign on the chosen night, as NightBench does.
            var director = Director;
            var settings = (CampaignSettings)typeof(ShiftDirector).GetField("_settings", Private).GetValue(director);
            var state = CampaignState.NewGame(settings, BuildingUpgrades.ShelterBase, BuildingUpgrades.GeneratorBase, 1);
            state.night = _night;
            state.weather = (int)_weather;
            state.weatherNight = _night;
            var old = director;
            typeof(ShiftDirector).GetMethod("Reload", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, new object[] { state });
            float waited = 0f;
            while ((Director == old || Director == null) && waited < 30f)
            {
                waited += Time.unscaledDeltaTime;
                yield return null;
            }
            for (int i = 0; i < 60; i++)
            {
                yield return null;
            }
            director = Director;
            state = CampaignState.Current;
            state.weather = (int)_weather;
            state.weatherNight = _night;

            var listener = FindAnyObjectByType<AudioListener>();
            _meter = listener.gameObject.AddComponent<AudioMeter>();
            yield return CalibratePan();
            // The radio on its own (a filter on its source's object hears that source), to tell speech from the rest.
            if (Radio.DevSource != null)
            {
                _radioMeter = Radio.DevSource.gameObject.AddComponent<AudioMeter>();
            }

            Squad.DevAutoPlay = true;
            GameAudio.DevPlayed += OnPlayed;
            typeof(ShiftDirector).GetMethod("StartNight", Private).Invoke(director, null);
            Time.timeScale = 1f;
            SplitScreen.DevCoop = _coop;
            PickPlayers();
            _meter.Take(out _, out _, out _, out _);
            _radioMeter?.Take(out _, out _, out _, out _);
            _start = Time.unscaledTime;
            _running = true;

            float nextCue = 12f, nextLine = 16f, nextSecond = 1f;
            int cue = 0, line = 0;
            var controller = NightController.Instance;
            while (Elapsed < _secs && controller != null && controller.Current != NightController.State.Lost)
            {
                if (Time.timeScale <= 0f)
                {
                    Time.timeScale = 1f;   // a hint or the report pauses; keep going
                }
                if (!_player2Picked && Elapsed >= PickPlayer2At)
                {
                    _player2Picked = true;
                    SplitScreen.DevPlayer2 = Farthest(SplitScreen.DevPlayer1, null);
                }
                PickPlayers();
                if (Elapsed >= nextCue)
                {
                    nextCue += CueEvery;
                    PlayCue(cue++);
                }
                if (Elapsed >= nextLine)
                {
                    nextLine += LineEvery;
                    string[] lines = { "n_q1_start", "n_q1_half", "n_q1_done", "n_q2_done", "n_q2_fail" };
                    string key = lines[line++ % lines.Length];
                    Radio.Say(key, Story.Speaker(key), 0f, true);
                }
                WatchRadio();
                if (Elapsed >= nextSecond)
                {
                    _meter.Take(out float left, out float right, out float peak, out long frames);
                    float radioDb = float.NaN;
                    if (_radioMeter != null)
                    {
                        _radioMeter.Take(out float radioLeft, out float radioRight, out _, out _);
                        radioDb = Mathf.Max(radioLeft, radioRight);
                    }
                    _mix.AppendLine($"{F(nextSecond)},{F(left)},{F(right)},{F(peak)},{frames},{AlienSpawner.TotalAlive},{F(Separation)},{(Radio.Talking ? 1 : 0)},{_soundsThisSecond},{F(radioDb)}");
                    _soundsThisSecond = 0;
                    nextSecond += 1f;
                }
                yield return null;
            }

            _running = false;
            GameAudio.DevPlayed -= OnPlayed;
            SplitScreen.DevCoop = false;
            string header = $"# {(_coop ? "coop" : "solo")}, night {_night}, {_weather}, master {GameSettings.MasterVolume}, effects {GameSettings.EffectsVolume}, "
                + $"voices {GameSettings.VoiceVolume}, music {F(GameSettings.Music)}, {AudioSettings.outputSampleRate} Hz {AudioSettings.speakerMode}\n";
            string folder = Path.GetDirectoryName(Path.GetFullPath(_out));
            Directory.CreateDirectory(folder);
            File.WriteAllText(_out + "_sounds.csv", header + _sounds);
            File.WriteAllText(_out + "_meter.csv", header + _mix);
            File.WriteAllText(_out + "_pan.csv", header + _sourceCheck + _pan);
            Application.Quit();
        }

        float Elapsed => Time.unscaledTime - _start;

        float Separation => SplitScreen.DevPlayers(out var a, out var b) ? Vector2.Distance(a, b) : float.NaN;

        void LateUpdate()
        {
            // The camera on player 1, as the single-player camera (and player 1's half in co-op) would be.
            var camera = Camera.main;
            var marine = SplitScreen.DevPlayer1;
            if (!_running || camera == null || marine == null)
            {
                return;
            }
            Vector2 target = marine.Position;
            var grid = ColonyGrid.Instance;
            if (grid != null)
            {
                Rect map = grid.WorldRect;
                float halfHeight = camera.orthographicSize, halfWidth = halfHeight * camera.aspect;
                target.x = map.width > halfWidth * 2f ? Mathf.Clamp(target.x, map.xMin + halfWidth, map.xMax - halfWidth) : map.center.x;
                target.y = map.height > halfHeight * 2f ? Mathf.Clamp(target.y, map.yMin + halfHeight, map.yMax - halfHeight) : map.center.y;
            }
            camera.transform.position = new Vector3(target.x, target.y, camera.transform.position.z);
        }

        /// <summary>Player 1: the squad's first marine alive. Player 2: from 20 s in, the marine farthest from player 1 then
        /// (two people tend to cover different sides); before that, the next one. Someone who falls is replaced.</summary>
        void PickPlayers()
        {
            if (SplitScreen.DevPlayer1 == null || SplitScreen.DevPlayer1.Health.IsDead)
            {
                SplitScreen.DevPlayer1 = null;
                foreach (var marine in Marine.Alive)
                {
                    if (marine != SplitScreen.DevPlayer2)
                    {
                        SplitScreen.DevPlayer1 = marine;
                        break;
                    }
                }
            }
            if (SplitScreen.DevPlayer2 == null || SplitScreen.DevPlayer2.Health.IsDead)
            {
                SplitScreen.DevPlayer2 = _player2Picked ? Farthest(SplitScreen.DevPlayer1, null) : Next(SplitScreen.DevPlayer1);
            }
        }

        static Marine Next(Marine not)
        {
            foreach (var marine in Marine.Alive)
            {
                if (marine != not)
                {
                    return marine;
                }
            }
            return null;
        }

        static Marine Farthest(Marine from, Marine not)
        {
            Marine best = null;
            float far = -1f;
            foreach (var marine in Marine.Alive)
            {
                if (marine == from || marine == not || from == null)
                {
                    continue;
                }
                float d = Vector2.Distance(marine.Position, from.Position);
                if (d > far)
                {
                    far = d;
                    best = marine;
                }
            }
            return best ?? Next(from);
        }

        /// <summary>One side-task or quest cue, at the shelter, the generator, a teammate or either player, in turn.</summary>
        void PlayCue(int index)
        {
            var library = GameAudio.Library;
            if (library == null)
            {
                return;
            }
            SoundEffect[] placed = { library.supplyLand, library.supplyPickup, library.supplyDelivered, library.colonistsFound,
                library.breakerTrip, library.breakerReset, library.powerDown, library.powerUp };
            SoundEffect[] everywhere = { library.waveSiren, library.hordeHorn };
            int round = index / (placed.Length + everywhere.Length), slot = index % (placed.Length + everywhere.Length);
            if (slot >= placed.Length)
            {
                _cueLoc = "everywhere";
                GameAudio.PlayEverywhere(everywhere[slot - placed.Length]);
                _cueLoc = null;
                return;
            }
            string[] names = { "shelter", "generator", "teammate", "player2", "player1" };
            int loc = (slot + round) % names.Length;
            Vector2 at = loc switch
            {
                0 => Shelter.Instance.transform.position,
                1 => Generator.Instance.transform.position,
                2 => Teammate(),
                3 => SplitScreen.DevPlayer2 != null ? SplitScreen.DevPlayer2.Position : Vector2.zero,
                _ => SplitScreen.DevPlayer1 != null ? SplitScreen.DevPlayer1.Position : Vector2.zero,
            };
            _cueLoc = names[loc];
            GameAudio.Play(placed[slot], at);
            _cueLoc = null;
        }

        static Vector2 Teammate()
        {
            var list = new List<Marine>();
            foreach (var marine in Marine.Alive)
            {
                if (marine != SplitScreen.DevPlayer1 && marine != SplitScreen.DevPlayer2)
                {
                    list.Add(marine);
                }
            }
            return list.Count > 0 ? list[Random.Range(0, list.Count)].Position : Shelter.Instance.transform.position;
        }

        void OnPlayed(SoundEffect effect, AudioClip clip, Vector2 at, float volume, float pan, bool played)
        {
            if (!_running || effect == null)
            {
                return;
            }
            _soundsThisSecond++;
            GameAudio.PlaceAs(false, at, effect.falloff, effect.range, out float soloVol, out float soloPan);
            GameAudio.PlaceAs(true, at, effect.falloff, effect.range, out float coopVol, out float coopPan);
            // Placement is 0-1; the rest (the effect's volume, the call's scale, the effects slider) is the same in both.
            float placed = _coop ? coopVol : soloVol;
            float scale = placed > 0.0001f ? volume / placed : effect.volume * GameSettings.Effects;
            bool everywhere = GameAudio.DevPlacingEverywhere;
            float d1 = SplitScreen.DevPlayer1 != null ? Vector2.Distance(at, SplitScreen.DevPlayer1.Position) : float.NaN;
            float d2 = SplitScreen.DevPlayer2 != null ? Vector2.Distance(at, SplitScreen.DevPlayer2.Position) : float.NaN;
            _sounds.AppendLine($"{F(Elapsed)},{(_cueLoc != null ? "cue" : "sfx")},{effect.name},{(everywhere ? 1 : 0)},{_cueLoc ?? ""},{F(d1)},{F(d2)},{F(Separation)},"
                + $"{(played ? 1 : 0)},{F(volume)},{F(pan)},{F(soloVol * scale)},{F(soloPan)},{F(coopVol * scale)},{F(coopPan)},{F(ClipDb(clip))}");
        }

        /// <summary>Logs each radio line as it starts (centred, the voice volume).</summary>
        void WatchRadio()
        {
            var source = Radio.DevSource;
            if (source == null || !source.isPlaying || source.clip == null)
            {
                return;
            }
            if (source.clip == _lastLine && source.time >= _lastLineTime)
            {
                _lastLineTime = source.time;
                return;
            }
            _lastLine = source.clip;
            _lastLineTime = source.time;
            _soundsThisSecond++;
            _sounds.AppendLine($"{F(Elapsed)},radio,{source.clip.name},0,,,,{F(Separation)},1,{F(source.volume)},0,{F(source.volume)},0,{F(source.volume)},0,{F(ClipDb(source.clip))}");
        }

        /// <summary>A clip's loudness: the loudest 400 ms of it, RMS, in dBFS (blank if its samples can't be read).</summary>
        float ClipDb(AudioClip clip)
        {
            if (clip == null)
            {
                return float.NaN;
            }
            if (_clipDb.TryGetValue(clip, out float db))
            {
                return db;
            }
            db = float.NaN;
            if (clip.loadState != AudioDataLoadState.Loaded)
            {
                clip.LoadAudioData();
            }
            var data = new float[clip.samples * clip.channels];
            if (data.Length > 0 && clip.GetData(data, 0))
            {
                int window = Mathf.Max(1, (int)(clip.frequency * 0.4f)) * clip.channels;
                double sum = 0, best = 0;
                for (int i = 0; i < data.Length; i++)
                {
                    sum += data[i] * data[i];
                    if (i >= window)
                    {
                        sum -= data[i - window] * data[i - window];
                    }
                    best = System.Math.Max(best, sum);
                }
                db = AudioMeter.Db(System.Math.Sqrt(best / Mathf.Min(window, data.Length)));
            }
            _clipDb[clip] = db;
            return db;
        }

        /// <summary>
        /// Unity's stereo pan, measured: everything else muted, a steady test noise (made here, never heard in the game;
        /// the same on both channels, like a centred effect) at each pan from -1 to 1 while the meter listens, so the
        /// analysis can turn a sound's pan into its level on each side.
        /// </summary>
        IEnumerator CalibratePan()
        {
            const int Rate = 48000;
            var noise = new float[Rate * 2 * 2];
            var random = new System.Random(1);
            for (int i = 0; i < noise.Length; i += 2)
            {
                noise[i] = noise[i + 1] = (float)(random.NextDouble() * 2.0 - 1.0) * 0.25f;
            }
            var clip = AudioClip.Create("Probe Noise", Rate * 2, 2, Rate, false);
            clip.SetData(noise, 0);
            var muted = new List<AudioSource>();
            foreach (var other in FindObjectsByType<AudioSource>(FindObjectsInactive.Exclude))
            {
                if (!other.mute)
                {
                    other.mute = true;
                    muted.Add(other);
                }
            }
            var source = gameObject.AddComponent<AudioSource>();
            source.spatialBlend = 0f;
            source.loop = true;
            source.clip = clip;
            source.volume = 0.5f;
            source.ignoreListenerPause = true;
            source.Play();
            for (int step = -5; step <= 5; step++)
            {
                source.panStereo = step / 5f;
                yield return new WaitForSecondsRealtime(0.3f);
                _meter.Take(out _, out _, out _, out _);
                yield return new WaitForSecondsRealtime(1.2f);
                _meter.Take(out float left, out float right, out _, out _);
                _pan.AppendLine($"{F(step / 5f)},{F(left)},{F(right)}");
            }
            Destroy(source);

            // Whether a meter on a source's object hears it before or after its volume: the same noise at 0.25 on its
            // own object, metered there and at the listener (written as "# source meter" in out_pan.csv).
            var check = new GameObject("Probe Source Check");
            check.transform.SetParent(transform, false);
            var checkSource = check.AddComponent<AudioSource>();
            checkSource.spatialBlend = 0f;
            checkSource.loop = true;
            checkSource.clip = clip;
            checkSource.volume = 0.25f;
            checkSource.ignoreListenerPause = true;
            var checkMeter = check.AddComponent<AudioMeter>();
            checkSource.Play();
            yield return new WaitForSecondsRealtime(0.3f);
            _meter.Take(out _, out _, out _, out _);
            checkMeter.Take(out _, out _, out _, out _);
            yield return new WaitForSecondsRealtime(1.2f);
            _meter.Take(out float atListener, out _, out _, out _);
            checkMeter.Take(out float atSource, out _, out _, out _);
            _sourceCheck = $"# source meter {F(atSource)} listener {F(atListener)} volume 0.25\n";
            Destroy(check);
            foreach (var other in muted)
            {
                if (other != null)
                {
                    other.mute = false;
                }
            }
        }
    }
}
