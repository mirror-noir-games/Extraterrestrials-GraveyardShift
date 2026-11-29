using UnityEngine;
#if SEMAPYRUS_WEATHER
using PYRUSemaTools;
#endif

namespace GraveyardShift.Dev
{
    /// <summary>
    /// Dev-only on-screen panel for trying the SemaPyrus weather system: weather type, intensity, wind,
    /// temperature (below 1 °C rain turns to snow), thunder and time of day.
    /// </summary>
    public class WeatherDemoController : MonoBehaviour
    {
        [SerializeField] bool _drivesDayNight = true;
        [SerializeField, Range(0f, 24f)] float _hour = 22f;

#if SEMAPYRUS_WEATHER
        float _intensity = 80f;
        float _wind = 15f;
        float _temperature = 15f;
        bool _panelOpen = true;

        void Start()
        {
            WeatherManager.Initialize();
            WeatherManager.SetWeather(eWeatherType.Rain);
            WeatherManager.SetIntensity(_intensity);
            WindManager.SetWindSpeed(_wind);
            TemperatureManager.SetTemperature(_temperature);
            if (_drivesDayNight)
            {
                DayNightManager.Initialize(0, 0, 0);
                ApplyHour();
            }
        }

        void Update()
        {
            WeatherManager.UpdateWeather();
        }

        void ApplyHour()
        {
            DayNightManager.SetGameTimeInSeconds(Mathf.RoundToInt(_hour * 3600f) % 86400);
            DayNightManager.UpdateBrightnessForDayNightCycle();
        }

        void OnGUI()
        {
            // Scale the panel with the window so it stays readable from 720p to 4K.
            float scale = Mathf.Max(1f, Screen.height / 540f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));

            GUILayout.BeginArea(new Rect(8f, 8f, 260f, _panelOpen ? 420f : 40f), GUI.skin.box);
            if (GUILayout.Button(_panelOpen ? "Weather demo  [hide]" : "Weather demo  [show]"))
            {
                _panelOpen = !_panelOpen;
            }
            if (_panelOpen)
            {
                DrawPanel();
            }
            GUILayout.EndArea();
        }

        void DrawPanel()
        {
            GUILayout.Label($"Weather: {WeatherManager.GetCurrentWeatherName()}  (FPS {1f / Mathf.Max(Time.smoothDeltaTime, 0.0001f):0})");

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Clear")) WeatherManager.SetWeather(eWeatherType.Clear);
            if (GUILayout.Button("Rain")) WeatherManager.SetWeather(eWeatherType.Rain);
            if (GUILayout.Button("Fog")) WeatherManager.SetWeather(eWeatherType.Fog);
            if (GUILayout.Button("Thunder")) RainManager.ApplyThunderEffect();
            GUILayout.EndHorizontal();

            _intensity = Slider($"Intensity {_intensity:0}", _intensity, 0f, 100f, WeatherManager.SetIntensity);
            float maxWind = EnvironmentSystemConfig.mDefaultMaxWindSpeed;
            _wind = Slider($"Wind {_wind:0} ({WindManager.GetWindDirectionText()})", _wind, -maxWind, maxWind, WindManager.SetWindSpeed);
            _temperature = Slider($"Temperature {_temperature:0} °C (snow below 1)", _temperature, -40f, 40f, TemperatureManager.SetTemperature);

            if (_drivesDayNight)
            {
                _hour = Slider($"Time {Mathf.FloorToInt(_hour):00}:{Mathf.FloorToInt(_hour % 1f * 60f):00}", _hour, 0f, 23.99f, hour => { _hour = hour; ApplyHour(); });
            }

            GUILayout.Label("Thunderstorm: rain, wind over 25, intensity over 50.\nBlizzard: below -30 °C with wind over 25.\nF1-F5, F10: the asset's own debug keys.");
        }

        static float Slider(string label, float value, float min, float max, System.Action<float> onChange)
        {
            GUILayout.Label(label);
            float newValue = GUILayout.HorizontalSlider(value, min, max);
            if (!Mathf.Approximately(newValue, value))
            {
                onChange(newValue);
            }
            return newValue;
        }
#else
        void Start()
        {
            Debug.LogWarning("WeatherDemoController: the SemaPyrus weather asset isn't imported, see docs/third-party-assets.md.");
        }
#endif
    }
}
