using UnityEngine;
#if SEMAPYRUS_WEATHER
using PYRUSemaTools;
#endif

namespace GraveyardShift.World
{
    /// <summary>
    /// Tonight's weather, on top of the SemaPyrus weather asset: clear, rain, fog or a thunderstorm. The asset only
    /// covers about one screen; here the weather is stretched over the whole map once and stays put, so walking,
    /// switching marines and both halves of a split screen all see it. They're created from the asset's
    /// prefabs when first needed rather than placed in the scene, so a clone without the asset has no missing-prefab
    /// errors; there the references are empty and this does nothing.
    /// </summary>
    public class NightWeather : MonoBehaviour
    {
        public enum Kind { Clear, Rain, Fog, Storm }

        [SerializeField] Camera _camera;
        [Tooltip("Seconds between thunder strikes in a storm (random in this range).")]
        [SerializeField] Vector2 _thunderInterval = new(8f, 20f);
        [Tooltip("The asset's Wind, Rain and Fog system prefabs.")]
        [SerializeField] GameObject _windPrefab;
        [SerializeField] GameObject _rainPrefab;
        [SerializeField] GameObject _fogPrefab;
        [Tooltip("The rain prefab's thunder points to a clip that isn't in the package; this replaces it.")]
        [SerializeField] AudioClip _thunderClip;

        public Kind Current { get; private set; }

        /// <summary>
        /// Tonight's wind on the map, for smoke, windsocks and the anemometer: a direction rolled each night (mostly
        /// from the west) times a strength from 0 (still) to 1 (a storm). Kept here, apart from the weather asset, so
        /// it works without it.
        /// </summary>
        public static Vector2 Wind { get; private set; } = new(0.15f, 0f);

        static void SetWind(Kind kind, float fogWind)
        {
            float strength = kind switch { Kind.Storm => 1f, Kind.Rain => 0.4f, Kind.Fog => Mathf.Clamp01(fogWind / 35f), _ => 0.15f };
            float angle = Random.Range(-60f, 60f) * Mathf.Deg2Rad;
            Wind = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * strength;
        }

        /// <summary>How thick the fog is in a thunderstorm (0-100). The asset ties a storm's fog to its rain
        /// intensity (100), which hid the whole map; this sets it on its own.</summary>
        public float StormFog { get; set; } = 100f;

        /// <summary>Cells of weather past each edge of the map, so the camera never sees where it ends.</summary>
        const float MapMargin = 4f;

        /// <summary>
        /// The asset's rain drops start on a line above the screen and fall about 52 cells, thinning out as they go;
        /// a screen shows the first 34 of that. The map gets a row of such lines every <see cref="RainBandSpacing"/>
        /// cells, so every spot looks like the top of a screen did, at <see cref="RainBandDensity"/> of each line's
        /// rate, since the next line's longer falls add to it.
        /// </summary>
        const float RainBandSpacing = 34f;
        const float RainBandDensity = 0.88f;

        /// <summary>Raised on each lightning strike in a storm (the map lights up for a moment).</summary>
        public static event System.Action Thunder;

        float _nextThunder;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Thunder = null;

        /// <summary>Thunder comes every few seconds in a storm, with or without the weather asset.</summary>
        void UpdateThunder()
        {
            if (Current != Kind.Storm || Time.time < _nextThunder)
            {
                return;
            }
            _nextThunder = Time.time + Random.Range(_thunderInterval.x, _thunderInterval.y);
#if SEMAPYRUS_WEATHER
            RainManager.ApplyThunderEffect();
#endif
            Thunder?.Invoke();
        }

        public static string Describe(Kind kind) => kind switch
        {
            Kind.Rain => "rain",
            Kind.Fog => "fog",
            Kind.Storm => "thunderstorm",
            _ => "clear skies",
        };

#if SEMAPYRUS_WEATHER
        GameObject _weatherSystem;
        // Not kept over a script reload in play mode: the asset's static references are reset then, so it has to
        // be set up again (otherwise FogManager throws every frame).
        [System.NonSerialized] bool _initialized;
        float _fogIntensity = 75f;
        float _fogWind = 4f;
        ParticleSystem _rainDrops;
        /// <summary>Copies of the rain drops further down the map; the asset only drives the first.</summary>
        readonly System.Collections.Generic.List<ParticleSystem> _rainBands = new();
        /// <summary>No colony grid (a test scene): the weather follows the camera instead.</summary>
        bool _followCamera;

        void Start() => EnsureInitialized();

        void EnsureInitialized()
        {
            if (_initialized)
            {
                return;
            }
            _initialized = true;
            if (GameObject.Find(EnvironmentSystemConfig.mWeatherSystemName) == null)
            {
                CreateWeatherObjects();
            }
            WeatherManager.Initialize();
            _weatherSystem = WeatherManager.mWeatherSystem;
            FollowCamera();
            // The asset starts at 0 °C, where rain falls as snow; this colony is warmer.
            TemperatureManager.Initialize(15f);
        }

        /// <summary>
        /// Puts the weather over the whole map (the colony grid's area plus <see cref="MapMargin"/>) and leaves it
        /// there; without a grid it follows the camera.
        /// </summary>
        void FollowCamera()
        {
            if (_weatherSystem == null)
            {
                return;
            }
            var grid = ColonyGrid.Instance;
            if (grid == null)
            {
                _followCamera = true;
                return;
            }
            Rect map = grid.WorldRect;
            var area = Rect.MinMaxRect(map.xMin - MapMargin, map.yMin - MapMargin, map.xMax + MapMargin, map.yMax + MapMargin);
            _weatherSystem.transform.position = new Vector3(area.center.x, area.center.y, 0f);
            var rain = _weatherSystem.transform.Find(EnvironmentSystemConfig.mRainSystemName);
            var fog = _weatherSystem.transform.Find(EnvironmentSystemConfig.mFogSystemName);
            _rainDrops = CoverArea(rain, fog, area.size, _rainBands);
        }

        /// <summary>
        /// Stretches the asset's rain, splashes, lightning and fog over an area <paramref name="size"/> cells big,
        /// centred on the weather object. Splashes and fog keep their density (their particle caps grow with the area,
        /// since the asset sets their rates from the caps); the rain drops get extra bands of copies down the area.
        /// Returns the asset's own rain drops (null without them).
        /// </summary>
        public static ParticleSystem CoverArea(Transform rain, Transform fog, Vector2 size, System.Collections.Generic.List<ParticleSystem> bands)
        {
            ParticleSystem drops = null;
            if (rain != null)
            {
                var light = rain.GetChild(3).GetComponent<UnityEngine.Rendering.Universal.Light2D>();
                if (light != null && light.lightType == UnityEngine.Rendering.Universal.Light2D.LightType.Freeform)
                {
                    Vector2 h = size / 2f;
                    light.SetShapePath(new Vector3[] { new(-h.x, -h.y), new(h.x, -h.y), new(h.x, h.y), new(-h.x, h.y) });
                }
                Widen(rain.Find("RainSplashParticles")?.GetComponent<ParticleSystem>(), size.x, size.y);
                drops = rain.GetChild(0).GetComponent<ParticleSystem>();
                if (drops != null)
                {
                    // One line across the map's width, at the top; copies below it every band.
                    var shape = drops.shape;
                    float width = shape.scale.x;
                    shape.scale = new Vector3(size.x, shape.scale.y, shape.scale.z);
                    var main = drops.main;
                    main.maxParticles = Mathf.CeilToInt(main.maxParticles * size.x / Mathf.Max(1f, width) * RainBandDensity);
                    Vector3 top = drops.transform.localPosition;
                    top.y = size.y / 2f;
                    drops.transform.localPosition = top;
                    int count = Mathf.CeilToInt(size.y / RainBandSpacing);
                    for (int i = 1; i < count; i++)
                    {
                        var band = Instantiate(drops, rain);
                        band.name = $"RainDropBand{i}";
                        band.transform.localPosition = top + Vector3.down * (RainBandSpacing * i);
                        bands?.Add(band);
                    }
                }
            }
            if (fog != null)
            {
                Widen(fog.GetComponentInChildren<ParticleSystem>(true), size.x, size.y);
            }
            return drops;
        }

        /// <summary>The bands copy the asset's rain drops: whether they fall, how fast they're made and the wind.</summary>
        void SyncRainBands()
        {
            if (_rainDrops == null)
            {
                return;
            }
            float rate = _rainDrops.emission.rateOverTime.constant;
            float wind = _rainDrops.velocityOverLifetime.x.constant;
            bool playing = _rainDrops.isPlaying;
            foreach (var band in _rainBands)
            {
                if (band == null)
                {
                    continue;
                }
                var emission = band.emission;
                emission.rateOverTime = rate;
                var velocity = band.velocityOverLifetime;
                velocity.x = wind;
                if (playing && !band.isPlaying)
                {
                    band.Play();
                }
                else if (!playing && band.isPlaying)
                {
                    band.Stop();
                }
            }
        }

        /// <summary>The asset finds its objects by name, so they get the names it expects.</summary>
        void CreateWeatherObjects()
        {
            var root = new GameObject(EnvironmentSystemConfig.mWeatherSystemName).transform;
            Instantiate(_windPrefab, root).name = EnvironmentSystemConfig.mWindSystemName;
            var rain = Instantiate(_rainPrefab, root);
            rain.name = EnvironmentSystemConfig.mRainSystemName;
            // The fog's puffs are 100 cells across, so they already cover the widest view (and more of them would
            // only make it thicker).
            Instantiate(_fogPrefab, root).name = EnvironmentSystemConfig.mFogSystemName;
            if (_thunderClip != null)
            {
                // Child 3 is the thunder light, as RainManager expects.
                rain.transform.GetChild(3).GetComponent<AudioSource>().clip = _thunderClip;
            }
        }

        /// <summary>Gives a particle area a new size and its particle cap the same share, so it stays as dense.</summary>
        static void Widen(ParticleSystem particles, float width, float height)
        {
            if (particles == null)
            {
                return;
            }
            var shape = particles.shape;
            float area = shape.scale.x * shape.scale.y;
            shape.scale = new Vector3(width, height, shape.scale.z);
            var main = particles.main;
            main.maxParticles = Mathf.CeilToInt(main.maxParticles * width * height / Mathf.Max(1f, area));
        }

        /// <summary>Starts tonight's weather. Fog nights use the asset's fog at <paramref name="fogIntensity"/> (0-100),
        /// drifting with <paramref name="fogWind"/>.</summary>
        public void Set(Kind kind, float fogIntensity = 75f, float fogWind = 4f)
        {
            EnsureInitialized();
            Current = kind;
            SetWind(kind, fogWind);
            _fogIntensity = fogIntensity;
            _fogWind = fogWind;
            switch (kind)
            {
                case Kind.Rain:
                    WindManager.SetWindSpeed(10f);
                    WeatherManager.SetIntensity(70f);
                    WeatherManager.SetWeather(eWeatherType.Rain);
                    break;
                case Kind.Fog:
                    WindManager.SetWindSpeed(fogWind);
                    WeatherManager.SetIntensity(fogIntensity);
                    WeatherManager.SetWeather(eWeatherType.Fog);
                    break;
                case Kind.Storm:
                    // Rain with strong wind and high intensity is the asset's thunderstorm (rain plus fog).
                    WindManager.SetWindSpeed(35f);
                    WeatherManager.SetIntensity(100f);
                    WeatherManager.SetWeather(eWeatherType.Rain);
                    _nextThunder = Time.time + Random.Range(2f, 6f);
                    break;
                default:
                    WindManager.SetWindSpeed(0f);
                    WeatherManager.SetIntensity(0f);
                    WeatherManager.SetWeather(eWeatherType.Clear);
                    break;
            }
        }

        void Update()
        {
            if (!_initialized)
            {
                // After a script reload in play mode: set the asset up again with tonight's weather.
                Set(Current, _fogIntensity, _fogWind);
            }
            WeatherManager.UpdateWeather();
            if (Current == Kind.Storm && _initialized)
            {
                // Right after the asset set the storm's fog from its rain intensity: our own amount instead.
                FogManager.ApplyFogEffect(StormFog);
            }
            SyncRainBands();
            UpdateThunder();
        }

        void LateUpdate()
        {
            if (_followCamera && _weatherSystem != null)
            {
                Vector3 position = _camera.transform.position;
                position.z = 0f;
                _weatherSystem.transform.position = position;
            }
        }
#else
        public void Set(Kind kind, float fogIntensity = 75f, float fogWind = 4f)
        {
            Current = kind;
            SetWind(kind, fogWind);
            _nextThunder = Time.time + Random.Range(2f, 6f);
        }

        void Update() => UpdateThunder();
#endif
    }
}
