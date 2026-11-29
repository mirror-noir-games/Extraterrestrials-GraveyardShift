using System;
using UnityEngine;

namespace GraveyardShift
{
    /// <summary>
    /// The player's settings, kept in PlayerPrefs: volumes, window mode and tutorial hints (the aim helper keeps its
    /// own key in AimHelper). Volumes are 0-10.
    /// </summary>
    public static class GameSettings
    {
        const string Prefix = "GraveyardShift.Settings.";

        public static event Action Changed;

        public static int MasterVolume { get => Get("Master", 10); set => Set("Master", Mathf.Clamp(value, 0, 10)); }
        public static int MusicVolume { get => Get("Music", 10); set => Set("Music", Mathf.Clamp(value, 0, 10)); }
        public static int EffectsVolume { get => Get("Effects", 10); set => Set("Effects", Mathf.Clamp(value, 0, 10)); }
        public static bool TutorialHints { get => Get("TutorialHints", 1) == 1; set => Set("TutorialHints", value ? 1 : 0); }
        public static int VoiceVolume { get => Get("Voices", 10); set => Set("Voices", Mathf.Clamp(value, 0, 10)); }
        /// <summary>Subtitles for the radio and Colony control voices.</summary>
        public static bool Subtitles { get => Get("Subtitles", 1) == 1; set => Set("Subtitles", value ? 1 : 0); }

        /// <summary>Screen shake on explosions, heavy blows and when your marine is hurt.</summary>
        public static bool ScreenShake { get => Get("ScreenShake", 1) == 1; set => Set("ScreenShake", value ? 1 : 0); }
        /// <summary>Gamepad rumble.</summary>
        public static bool Rumble { get => Get("Rumble", 1) == 1; set => Set("Rumble", value ? 1 : 0); }
        /// <summary>Teal instead of green for "good" status colours, easier to tell apart with colour blindness. Off by default.</summary>
        public static bool ColourBlindColours { get => Get("ColourBlindColours", 0) == 1; set => Set("ColourBlindColours", value ? 1 : 0); }

        /// <summary>Music volume as a 0-1 multiplier.</summary>
        public static float Music => MusicVolume / 10f;

        /// <summary>Sound effects volume as a 0-1 multiplier.</summary>
        public static float Effects => EffectsVolume / 10f;

        // Unity applies a window mode change only at the end of the frame, so right after a switch Screen still
        // reports the old mode. Until it catches up, the mode just picked is what the Settings row shows.
        static bool? s_requestedFullscreen;

        public static bool Fullscreen
        {
            get
            {
                bool actual = Screen.fullScreenMode != FullScreenMode.Windowed;
                if (s_requestedFullscreen.HasValue && s_requestedFullscreen.Value != actual)
                {
                    return s_requestedFullscreen.Value;
                }
                s_requestedFullscreen = null;
                return actual;
            }
            set
            {
                s_requestedFullscreen = value;
                ApplyWindow(value);
                Changed?.Invoke();
            }
        }

        /// <summary>Window heights to choose from (16:9): 720p, 1080p, 1440p and 2160p.</summary>
        static readonly int[] WindowHeights = { 720, 1080, 1440, 2160 };

        /// <summary>The standard window height: 1080p shows the 960x540 game at exactly 2x.</summary>
        const int StandardWindowHeight = 1080;

        /// <summary>The window sizes that fit on this monitor (its resolution or less), smallest first.</summary>
        public static int[] AvailableWindowHeights
        {
            get
            {
                int displayWidth = Display.main.systemWidth, displayHeight = Display.main.systemHeight;
                var fits = System.Array.FindAll(WindowHeights, h => h <= displayHeight && h * 16 / 9 <= displayWidth);
                return fits.Length > 0 ? fits : new[] { WindowHeights[0] };
            }
        }

        /// <summary>
        /// The window's height in windowed mode (its width is 16:9 of it). Defaults to 1080p, or on a smaller monitor
        /// to the largest size below the monitor's, so the window and its title bar fit; any size up to the monitor's
        /// own can be picked.
        /// </summary>
        public static int WindowHeight
        {
            get
            {
                var available = AvailableWindowHeights;
                int stored = Get("WindowHeight", 0);
                if (System.Array.IndexOf(available, stored) >= 0)
                {
                    return stored;
                }
                var below = System.Array.FindAll(available, h => h < Display.main.systemHeight);
                // 1080p is the standard (the 960x540 game at exactly 2x); a smaller monitor gets the largest that fits.
                if (System.Array.IndexOf(below, StandardWindowHeight) >= 0)
                {
                    return StandardWindowHeight;
                }
                return below.Length > 0 ? below[below.Length - 1] : available[0];
            }
            set => Set("WindowHeight", value);
        }

        /// <summary>Steps the window size through the sizes that fit, and resizes the window if it isn't fullscreen.</summary>
        public static void StepWindowHeight(int direction)
        {
            var available = AvailableWindowHeights;
            int index = Mathf.Clamp(System.Array.IndexOf(available, WindowHeight) + direction, 0, available.Length - 1);
            WindowHeight = available[index];
            if (!Fullscreen)
            {
                ApplyWindow(false);
            }
        }

        public static string WindowSizeName(int height) => $"{height * 16 / 9}x{height}";

        /// <summary>
        /// Fullscreen fills the monitor at its own resolution (the game keeps 16:9 with black bars, see Letterbox);
        /// a window is the picked 16:9 size.
        /// </summary>
        static void ApplyWindow(bool fullscreen)
        {
            if (fullscreen)
            {
                Screen.SetResolution(Display.main.systemWidth, Display.main.systemHeight, FullScreenMode.FullScreenWindow);
            }
            else
            {
                int height = WindowHeight;
                Screen.SetResolution(height * 16 / 9, height, FullScreenMode.Windowed);
            }
        }

        /// <summary>Applies the stored settings at startup.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void ApplyStored() => AudioListener.volume = MasterVolume / 10f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => s_requestedFullscreen = null;

        static int Get(string key, int fallback) => PlayerPrefs.GetInt(Prefix + key, fallback);

        static void Set(string key, int value)
        {
            PlayerPrefs.SetInt(Prefix + key, value);
            PlayerPrefs.Save();
            AudioListener.volume = MasterVolume / 10f;
            Changed?.Invoke();
        }
    }
}
