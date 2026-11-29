namespace GraveyardShift.World
{
    /// <summary>
    /// What tonight's weather does to play, set when the night starts (ShiftDirector) and read by whoever is
    /// affected: in fog, sight is shorter for the AI marines, turrets and the aim helper, and a haze closes in around
    /// your marine; in rain and storms, alien sounds and help calls are muffled and waves come unannounced.
    /// </summary>
    public static class NightConditions
    {
        public static NightWeather.Kind Weather { get; private set; }

        /// <summary>Multiplies how far AI marines and turrets see: fog, times the dark (1 on a clear moonlit night).</summary>
        public static float SightFactor => FogFactor * DarkFactor;

        /// <summary><see cref="SightFactor"/> for an AI marine or turret at this point: a burning flare's circle takes
        /// the dark away (not the fog).</summary>
        public static float SightAt(UnityEngine.Vector2 point) =>
            DarkFactor < 1f && Combat.Flare.Lights(point) ? FogFactor : SightFactor;

        /// <summary>The fog's share of <see cref="SightFactor"/> (1 when there's no fog).</summary>
        public static float FogFactor { get; private set; } = 1f;

        /// <summary>The dark's share of <see cref="SightFactor"/>: lower once the moon is down and in a power cut (NightSky).</summary>
        public static float DarkFactor { get; set; } = 1f;

        /// <summary>In fog, the haze closes in at this distance around your marine; 0 when there's no fog.</summary>
        public static float FogSight { get; private set; }

        /// <summary>Volume multiplier for alien sounds and for the marines' help-call beeps.</summary>
        public static float AlienVolume { get; private set; } = 1f;
        public static float HelpVolume { get; private set; } = 1f;

        public static bool Rainy => Weather == NightWeather.Kind.Rain || Weather == NightWeather.Kind.Storm;

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Set(NightWeather.Kind.Clear, 1f, 0f, 1f, 1f);
            DarkFactor = 1f;
        }

        public static void Set(NightWeather.Kind weather, float fogRange, float fogSight, float rainAlienVolume, float rainHelpVolume)
        {
            Weather = weather;
            bool fog = weather == NightWeather.Kind.Fog;
            bool rain = weather == NightWeather.Kind.Rain || weather == NightWeather.Kind.Storm;
            FogFactor = fog ? fogRange : 1f;
            FogSight = fog ? fogSight : 0f;
            AlienVolume = rain ? rainAlienVolume : 1f;
            HelpVolume = rain ? rainHelpVolume : 1f;
        }
    }
}
