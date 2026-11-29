using UnityEngine;

namespace GraveyardShift
{
    /// <summary>
    /// How tired the player is tonight, 0 (fresh) to 1 (about to collapse). Affects whichever marine the player
    /// controls: aim sway, slower reloads, and a darker screen edge.
    /// </summary>
    public static class Fatigue
    {
        public static float Level { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Level = 0f;

        /// <summary>Degrees to rotate the aim right now: a slow, uneven drift that grows with fatigue.</summary>
        public static float SwayDegrees(float time) =>
            Level * 7f * (Mathf.Sin(time * 1.3f) + 0.5f * Mathf.Sin(time * 3.1f + 1f));

        public static float ReloadTimeScale => 1f + Level * 0.6f;
    }
}
