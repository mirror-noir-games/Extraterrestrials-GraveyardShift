using System;
using UnityEngine;

namespace GraveyardShift.Aliens
{
    /// <summary>
    /// How each night of the campaign is paced: the first nights are single aliens and long quiet stretches, later
    /// nights alternate calm stretches with waves that grow night by night. Each spawner's own curve still sets its
    /// rate over the night; this multiplies all of them, and caps how many aliens are out at once.
    /// </summary>
    [CreateAssetMenu(menuName = "Graveyard Shift/Night Pacing", fileName = "NightPacing")]
    public class NightPacing : ScriptableObject
    {
        [Serializable]
        public class Night
        {
            [Tooltip("Waves in this night, spread over it after the quiet start. 0 = only the calm level.")]
            [Min(0)] public int waves;
            [Tooltip("Spawn rate between waves, as a multiple of the spawners' curves.")]
            [Min(0f)] public float calm = 0.15f;
            [Tooltip("Spawn rate at the height of a wave.")]
            [Min(0f)] public float wave = 1f;
            [Tooltip("Most aliens of all kinds alive at once.")]
            [Min(1)] public int maxAlive = 60;
            [Tooltip("About how many aliens come in this night (from a simulation of the spawners and this pacing); a rested night is resolved from it.")]
            [Min(0)] public int expectedAliens = 100;
            [Tooltip("When the horde starts, as a fraction of the night (0 = no horde). From then until dawn the spawn rate stays at the horde level; the waves come before it.")]
            [Range(0f, 0.95f)] public float hordeFrom;
            [Tooltip("Spawn rate during the horde, as a multiple of the spawners' curves.")]
            [Min(0f)] public float horde = 5f;
            [Tooltip("Most aliens alive at once during the horde.")]
            [Min(1)] public int hordeMaxAlive = 280;
            [Tooltip("Extra scale on the Bruisers' spawn rate this night, on top of the levels above (1 = as the others).")]
            [Min(0f)] public float bruisers = 1f;
        }

        [Tooltip("One entry per night. Nights past the end (endless) use the last one on every 10th night (its horde) and the one before it otherwise.")]
        public Night[] nights =
        {
            new() { waves = 0, calm = 0.05f, wave = 0f, maxAlive = 3 },
            new() { waves = 1, calm = 0.06f, wave = 0.45f, maxAlive = 10 },
            new() { waves = 2, calm = 0.1f, wave = 0.9f, maxAlive = 30 },
            new() { waves = 2, calm = 0.15f, wave = 1.3f, maxAlive = 50 },
            new() { waves = 3, calm = 0.2f, wave = 1.7f, maxAlive = 70 },
            new() { waves = 3, calm = 0.25f, wave = 2.2f, maxAlive = 100 },
            new() { waves = 3, calm = 0.3f, wave = 2.6f, maxAlive = 130 },
            new() { waves = 4, calm = 0.35f, wave = 3f, maxAlive = 160 },
            new() { waves = 4, calm = 0.4f, wave = 3.4f, maxAlive = 190 },
            new() { waves = 3, calm = 0.5f, wave = 4f, maxAlive = 240, hordeFrom = 0.68f, horde = 5.5f, hordeMaxAlive = 280 },
        };

        [Tooltip("Fraction of the night before the first wave can start.")]
        [Range(0f, 0.5f)] public float quietStart = 0.12f;
        [Tooltip("Length of one wave, as a fraction of the night (night 1 is 3 minutes, night 10 about 4).")]
        [Range(0.02f, 0.3f)] public float waveLength = 0.1f;
        [Tooltip("Random shift of each wave's start, as a fraction of the night.")]
        [Range(0f, 0.1f)] public float jitter = 0.03f;

        [Header("Alien cunning")]
        [Tooltip("How cleverly the aliens choose their way on each night (0 = near the shortest way, 1 = every trick: " +
                 "spread routes, flanking groups, keeping away from turrets and marines). Nights past the end use the last one. See AlienRouting.")]
        public float[] cunning = { 0f, 0.05f, 0.15f, 0.25f, 0.35f, 0.45f, 0.55f, 0.65f, 0.8f, 1f };
        [Tooltip("How the night's cunning turns into routes and wave plans.")]
        public AlienRouting.Settings routing = new();

        /// <summary>
        /// A night's pacing. Nights past the list (the endless shift) use the last night, with its horde, only on every
        /// list-length night (20, 30, ...); the others use the night before it, the hardest without a horde.
        /// </summary>
        public Night For(int night)
        {
            int count = nights.Length;
            if (night > count && count >= 2 && night % count != 0)
            {
                return nights[count - 2];
            }
            return nights[Mathf.Clamp(night - 1, 0, count - 1)];
        }

        public float CunningFor(int night) => cunning == null || cunning.Length == 0 ? 0f
            : Mathf.Clamp01(cunning[Mathf.Clamp(night - 1, 0, cunning.Length - 1)]);

        /// <summary>Lays out tonight's waves.</summary>
        public NightPlan Plan(int night)
        {
            var n = For(night);
            var starts = new float[n.waves];
            // With a horde, the waves fit in before it; otherwise the last one ends at dawn.
            float end = n.hordeFrom > 0f ? n.hordeFrom - 0.02f : 1f;
            float span = Mathf.Max(0f, end - quietStart - waveLength);
            for (int i = 0; i < n.waves; i++)
            {
                // Evenly spread, the last one ending at dawn, each nudged a little.
                float start = quietStart + span * (n.waves == 1 ? 0.6f : (float)i / (n.waves - 1));
                starts[i] = Mathf.Clamp(start + UnityEngine.Random.Range(-jitter, jitter), quietStart, end - waveLength);
            }
            return new NightPlan(starts, waveLength, n.calm, n.wave, n.maxAlive, n.hordeFrom, n.horde, n.hordeMaxAlive) { BruiserScale = n.bruisers, Cunning = CunningFor(night), Routing = routing };
        }
    }

    /// <summary>Tonight's waves, laid out by NightPacing when the night starts.</summary>
    public class NightPlan
    {
        readonly float[] _waveStarts;
        readonly float _waveLength;
        readonly float _calm;
        readonly float _wave;
        readonly float _hordeStart, _horde;
        readonly int _hordeMaxAlive;

        /// <summary>The plan for the night being played, or null outside one.</summary>
        public static NightPlan Current { get; set; }

        public int MaxAlive { get; }

        /// <summary>The difficulty's scale on the cap of aliens alive at once (1 = Normal).</summary>
        public float CapScale { get; set; } = 1f;
        /// <summary>Extra scale on the Bruisers' spawn rate tonight (NightPacing.Night.bruisers).</summary>
        public float BruiserScale { get; set; } = 1f;
        /// <summary>Tonight's alien cunning, 0 to 1 (NightPacing.cunning), and how it's used (AlienRouting).</summary>
        public float Cunning { get; set; }
        public AlienRouting.Settings Routing { get; set; }
        public bool HasHorde => _hordeStart > 0f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Current = null;

        public NightPlan(float[] waveStarts, float waveLength, float calm, float wave, int maxAlive,
            float hordeStart = 0f, float horde = 0f, int hordeMaxAlive = 0)
        {
            _hordeStart = hordeStart;
            _horde = horde;
            _hordeMaxAlive = Mathf.Max(maxAlive, hordeMaxAlive);
            _waveStarts = waveStarts;
            _waveLength = waveLength;
            _calm = calm;
            _wave = wave;
            MaxAlive = maxAlive;
        }

        /// <summary>0 in a calm stretch, rising to 1 at the height of a wave.</summary>
        public float WaveAmount(float progress)
        {
            float amount = 0f;
            foreach (float start in _waveStarts)
            {
                float x = (progress - start) / _waveLength;
                if (x > 0f && x < 1f)
                {
                    // A quick build, a hold, then a quick fall-off.
                    amount = Mathf.Max(amount, Mathf.Clamp01(Mathf.Sin(x * Mathf.PI) * 1.6f));
                }
            }
            return amount;
        }

        /// <summary>Spawn rate multiplier at this point of the night (0 = 22:00, 1 = 06:00).</summary>
        public float Intensity(float progress)
        {
            float level = Mathf.Lerp(_calm, _wave, WaveAmount(progress));
            if (InHorde(progress))
            {
                // Builds over about 15 game-minutes, then holds until dawn.
                level = Mathf.Max(level, Mathf.Lerp(_wave, _horde, Mathf.Clamp01((progress - _hordeStart) / 0.03f)));
            }
            return level;
        }

        public bool InHorde(float progress) => HasHorde && progress >= _hordeStart;

        /// <summary>The cap on aliens alive at this point of the night (raised during the horde).</summary>
        public int MaxAliveAt(float progress) => Mathf.RoundToInt((InHorde(progress) ? _hordeMaxAlive : MaxAlive) * CapScale);

        /// <summary>True for a moment after the horde begins, for the warning on the HUD.</summary>
        public bool HordeJustStarted(float progress, float window) => InHorde(progress) && progress - _hordeStart < window;

        /// <summary>The wave that has started by this point of the night, counting from 0; -1 before the first.</summary>
        public int WavesStarted(float progress)
        {
            int started = -1;
            for (int i = 0; i < _waveStarts.Length; i++)
            {
                if (progress >= _waveStarts[i])
                {
                    started = i;
                }
            }
            return started;
        }

        /// <summary>True for a moment after a wave begins, for the warning on the HUD.</summary>
        public bool WaveJustStarted(float progress, float window)
        {
            foreach (float start in _waveStarts)
            {
                if (progress >= start && progress - start < window)
                {
                    return true;
                }
            }
            return false;
        }
    }
}
