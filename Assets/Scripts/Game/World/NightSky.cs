using GraveyardShift.Campaign;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace GraveyardShift.World
{
    /// <summary>
    /// The night's ambient light, from tonight's moon (CampaignSettings, Moon): bright under a full moon, fading to the
    /// dark level over <see cref="CampaignSettings.moonsetSeconds"/> when the moon sets, dark all night with no moon.
    /// Rain and storms cover the moon. Drives the global light while the night runs (the intro, play and pause; dusk
    /// and dawn fade to and from <see cref="StartLight"/> and <see cref="Ambient"/>), with lightning added on top.
    /// Also sets how far AI marines and turrets see in the dark (<see cref="NightConditions.DarkFactor"/>), lower
    /// still while a power cut has the floodlights out. In the dawn mop-up the sky starts to lighten: the light rises
    /// and warms toward the dawn over its 30 seconds, and the Dawn transition carries on from there. Made by the
    /// ShiftDirector.
    /// </summary>
    public class NightSky : MonoBehaviour
    {
        public static NightSky Instance { get; private set; }

        /// <summary>The global light's colours and the day's brightness (the dusk and dawn transitions use them too).</summary>
        public static readonly Color NightLight = new(0.55f, 0.62f, 0.85f);
        public static readonly Color DawnLight = new(1f, 0.72f, 0.52f);
        public const float DayIntensity = 0.62f;
        /// <summary>
        /// How far toward day the light gets by the end of the mop-up: a share of the way to the day's brightness, and
        /// to the dawn colour. Sight in the dark (DarkFactor) stays as it was, so the mop-up plays the same.
        /// </summary>
        const float MopUpBrightening = 0.35f, MopUpWarming = 0.55f;

        Light2D _global;
        CampaignSettings _settings;
        float _brightness, _setsAt = 1f, _fadeShare = 0.1f;
        bool _announced;

        /// <summary>Added to the ambient light for a moment (lightning).</summary>
        public float Flash { get; set; }
        /// <summary>The floodlights are out (PowerCut): sight is shorter still.</summary>
        public static bool PowerOut { get; set; }
        /// <summary>The ambient light right now.</summary>
        public float Ambient { get; private set; } = 0.11f;
        /// <summary>The moon has set (or there was none).</summary>
        public bool MoonDown { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => PowerOut = false;

        public static NightSky Create(Light2D global)
        {
            var sky = new GameObject("Night Sky").AddComponent<NightSky>();
            sky._global = global;
            return sky;
        }

        void Awake() => Instance = this;

        void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
            NightConditions.DarkFactor = 1f;
        }

        /// <summary>The ambient light at sunset on a night, for the dusk fade.</summary>
        public static float StartLight(CampaignSettings settings, int night, NightWeather.Kind weather) =>
            Mathf.Lerp(settings.darkLight, settings.moonLight, settings.MoonBrightness(night, weather));

        /// <summary>Sets up tonight's moon; the light follows the night's progress from now on.</summary>
        public void Begin(CampaignSettings settings, int night, NightWeather.Kind weather)
        {
            _settings = settings;
            _brightness = settings.MoonBrightness(night, weather);
            _setsAt = settings.MoonOn(night).setsAt;
            // The fade takes the same real seconds on every night.
            _fadeShare = Mathf.Clamp01(settings.moonsetSeconds / Mathf.Max(1f, settings.NightSeconds(night)));
            _announced = _brightness <= 0f || _setsAt >= 1f;
            PowerOut = false;
            Ambient = StartLight(settings, night, weather);
            MoonDown = _brightness <= 0f;
        }

        void LateUpdate()
        {
            var night = NightController.Instance;
            if (_settings == null || night == null)
            {
                return;
            }
            bool running = night.Current is NightController.State.Intro or NightController.State.Playing or NightController.State.Paused;
            if (!running)
            {
                NightConditions.DarkFactor = 1f;
                return;
            }
            float moon = _brightness;
            float k = 0f;
            if (_setsAt < 1f && _brightness > 0f)
            {
                k = Mathf.Clamp01((night.Progress - _setsAt) / Mathf.Max(0.001f, _fadeShare));
                moon = Mathf.Lerp(_brightness, 0f, k);
            }
            MoonDown = _brightness <= 0f || k >= 1f;
            if (!_announced && night.Progress >= _setsAt && night.IsCombatActive)
            {
                _announced = true;
                SideTasks.Announce("THE MOON HAS SET");
            }
            Ambient = Mathf.Lerp(_settings.darkLight, _settings.moonLight, moon);
            // The mop-up: from first light to the end of the retreat, slow at both ends.
            float dawn = night.DawnReached && NightController.MopUpSeconds > 0f
                ? Mathf.SmoothStep(0f, 1f, 1f - night.MopUpLeft / NightController.MopUpSeconds)
                : 0f;
            Ambient = Mathf.Lerp(Ambient, DayIntensity, MopUpBrightening * dawn);
            _global.color = Color.Lerp(NightLight, DawnLight, MopUpWarming * dawn);
            _global.intensity = Ambient + Flash;
            float dark = MoonDown ? _settings.darkSight : Mathf.Lerp(_settings.darkSight, 1f, moon);
            bool blackout = PowerOut || (Generator.Instance != null && Generator.Instance.IsDown);
            NightConditions.DarkFactor = blackout ? Mathf.Min(dark, _settings.powerCutSight) : dark;
        }
    }
}
