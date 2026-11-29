using GraveyardShift.Aliens;
using UnityEngine;

namespace GraveyardShift.Sound
{
    /// <summary>
    /// Plays the title theme on the title (silent under the studio card), the day track on the day shift, the game-over
    /// and evacuation pieces once at those moments (Moment, set by ShiftDirector), and at night three tracks by how many aliens are
    /// alive: tense while few are about, combat while a handful attack, intense while the swarm is big, stepping back
    /// down a level once it thins out for a while. It lives on GameAudio's object, so the day music carries
    /// on across the nightly scene reload. Quieter while the night is paused; silent after a night ends.
    /// </summary>
    public class MusicPlayer : MonoBehaviour
    {
        enum Track { None, Day, Tense, Intense, Title, GameOver, Evacuation, Combat }
        const int TrackCount = 8;

        /// <summary>A moment with its own music, set by ShiftDirector; None lets the day and night music play.</summary>
        public enum Special { None, Title, GameOver, Evacuation }

        public static Special Moment { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetMoment() => Moment = Special.None;

        const float FadeSeconds = 2.5f;
        /// <summary>Seconds the swarm has to stay small before the music calms down.</summary>
        const float CalmDelay = 8f;

        AudioSource[] _sources;
        /// <summary>Each track's fading volume, before the radio ducking.</summary>
        float[] _levels;
        readonly bool[] _playedOnce = new bool[TrackCount];
        Track _intensity = Track.Tense;
        float _calmSince = -1f;

        void Start()
        {
            var library = GameAudio.Library;
            _sources = new AudioSource[TrackCount];
            _levels = new float[TrackCount];
            if (library == null)
            {
                return;
            }
            _sources[(int)Track.Day] = Make(library.dayMusic);
            _sources[(int)Track.Tense] = Make(library.nightTense);
            _sources[(int)Track.Combat] = Make(library.nightCombat);
            _sources[(int)Track.Intense] = Make(library.nightIntense);
            _sources[(int)Track.Title] = Make(library.titleMusic);
            _sources[(int)Track.GameOver] = Make(library.gameOverMusic, false);
            _sources[(int)Track.Evacuation] = Make(library.evacuationMusic, false);
        }

        AudioSource Make(AudioClip clip, bool loop = true)
        {
            if (clip == null)
            {
                return null;
            }
            var source = gameObject.AddComponent<AudioSource>();
            source.clip = clip;
            source.loop = loop;
            source.playOnAwake = false;
            source.volume = 0f;
            source.spatialBlend = 0f;
            // Keeps playing (quietly) while the night is paused, which pauses everything else.
            source.ignoreListenerPause = true;
            return source;
        }

        AudioSource _sting;
        NightController.State _lastState;

        /// <summary>The victory sting, once, when a night is won (the night music fades out under it).</summary>
        void PlayStingOnWin(NightController night, SoundLibrary library)
        {
            var state = night != null ? night.Current : NightController.State.Idle;
            if (state == NightController.State.Won && _lastState != NightController.State.Won && library.victorySting != null)
            {
                if (_sting == null)
                {
                    _sting = gameObject.AddComponent<AudioSource>();
                    _sting.playOnAwake = false;
                    _sting.spatialBlend = 0f;
                }
                var clip = library.victorySting.PickClip();
                if (clip != null)
                {
                    _sting.PlayOneShot(clip, library.victorySting.volume * GameSettings.Music);
                }
            }
            _lastState = state;
        }

        void Update()
        {
            var library = GameAudio.Library;
            if (library == null)
            {
                return;
            }
            var night = NightController.Instance;
            PlayStingOnWin(night, library);
            Track wanted = Track.Day;
            float volume = library.musicVolume * GameSettings.Music;
            if (night != null && night.Current != NightController.State.Idle)
            {
                wanted = night.IsOver ? Track.None : NightIntensity(library);
                if (night.Current == NightController.State.Paused)
                {
                    volume *= 0.4f;
                }
            }
            else
            {
                _intensity = Track.Tense;
            }
            if (Moment != Special.None)
            {
                wanted = Moment switch { Special.Title => Track.Title, Special.GameOver => Track.GameOver, _ => Track.Evacuation };
                volume = library.musicVolume * GameSettings.Music;
            }
            if (StudioCardShowing)
            {
                wanted = Track.None;   // silence under the studio card
            }

            float step = Time.unscaledDeltaTime / FadeSeconds;
            for (int i = 1; i < _sources.Length; i++)
            {
                var source = _sources[i];
                if (source == null)
                {
                    continue;
                }
                bool on = (Track)i == wanted;
                // The night tracks restart from the top each night; the day track carries on.
                // The game-over and evacuation pieces play once each time their moment comes.
                if (on && !source.isPlaying && (source.loop || !_playedOnce[i]))
                {
                    source.Play();
                    _playedOnce[i] = true;
                }
                if (!on)
                {
                    _playedOnce[i] = false;
                }
                _levels[i] = Mathf.MoveTowards(_levels[i], on ? volume : 0f, step * Mathf.Max(0.05f, library.musicVolume));
                // Down a little under a radio line.
                source.volume = _levels[i] * GameAudio.MusicDuck;
                if (!on && _levels[i] <= 0f && source.isPlaying)
                {
                    if ((Track)i == Track.Day)
                    {
                        source.Pause();
                    }
                    else
                    {
                        source.Stop();
                    }
                }
            }
        }

        static bool StudioCardShowing => UI.StudioCard.IsShowing;

        Track NightIntensity(SoundLibrary library)
        {
            int alive = AlienSpawner.TotalAlive;
            // Without the combat track, the night goes straight between tense and intense.
            bool hasCombat = _sources[(int)Track.Combat] != null;
            Track up = _intensity;
            if (alive >= library.intenseAt)
            {
                up = Track.Intense;
            }
            else if (hasCombat && _intensity == Track.Tense && alive >= library.combatAt)
            {
                up = Track.Combat;
            }
            if (up != _intensity)
            {
                _intensity = up;
                _calmSince = -1f;
                return _intensity;
            }
            // Down one level once the swarm has stayed small for a while.
            int below = _intensity == Track.Intense ? (hasCombat ? library.calmBelow : library.quietBelow)
                : _intensity == Track.Combat ? library.quietBelow : 0;
            if (alive < below)
            {
                if (_calmSince < 0f)
                {
                    _calmSince = Time.time;
                }
                else if (Time.time - _calmSince >= CalmDelay)
                {
                    _intensity = _intensity == Track.Intense && hasCombat ? Track.Combat : Track.Tense;
                    _calmSince = -1f;
                }
            }
            else
            {
                _calmSince = -1f;
            }
            return _intensity;
        }
    }
}
