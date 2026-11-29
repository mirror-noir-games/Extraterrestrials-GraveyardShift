namespace GraveyardShift.World
{
    /// <summary>
    /// How much power reaches a powered thing on the map (lamps, roof fans, windows, beacons), 0 to 1. The generator
    /// feeds everything: full power above its degraded line, then less toward a quarter, and none once it's down. A
    /// power cut (<see cref="Floodlight.Blackout"/>) cuts everything; a tripped breaker cuts its own circuit. Ambient
    /// things join a circuit through the nearest lamp post (set when the scene is built), the same areas the two
    /// breakers' 8-lamp circuits cover.
    /// </summary>
    public static class Power
    {
        /// <summary>The generator's output, 0 to 1, before any cut.</summary>
        public static float Generator()
        {
            var generator = World.Generator.Instance;
            if (generator == null)
            {
                return 1f;
            }
            float health = generator.Health.Fraction;
            float line = generator.DegradedBelow;
            return health <= 0f ? 0f : health >= line ? 1f : UnityEngine.Mathf.Lerp(0.25f, 1f, health / line);
        }

        /// <summary>The generator is hurt below its line: powered things flicker.</summary>
        public static bool Unsteady
        {
            get
            {
                var generator = World.Generator.Instance;
                return generator != null && generator.IsDegraded && !generator.IsDown;
            }
        }

        /// <summary>Power on the circuit of <paramref name="lamp"/> (null: on no breaker's circuit).</summary>
        public static float Level(Floodlight lamp) => Floodlight.Blackout || (lamp != null && lamp.PowerCut) ? 0f : Generator();
    }
}
