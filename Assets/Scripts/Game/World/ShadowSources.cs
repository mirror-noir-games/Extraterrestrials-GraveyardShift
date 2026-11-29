using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace GraveyardShift.World
{
    /// <summary>
    /// The lights that throw shadows on the ground (flashlights, floodlights, burning barrels), for the soft blob shadows
    /// under the aliens (<see cref="Aliens.AlienShadow"/>), which lean away from them.
    /// </summary>
    public static class ShadowSources
    {
        public static readonly List<Light2D> Lights = new();

        // Play mode starts without a domain reload, so last session's lights must go.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Lights.Clear();

        public static void Add(Light2D light)
        {
            if (light != null && !Lights.Contains(light))
            {
                Lights.Add(light);
            }
        }

        public static void Remove(Light2D light) => Lights.Remove(light);
    }
}
