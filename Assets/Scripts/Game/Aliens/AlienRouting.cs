using System;
using System.Collections.Generic;
using GraveyardShift.Marines;
using GraveyardShift.World;
using UnityEngine;
#if ASTAR_PATHFINDING
using Pathfinding;
#endif

namespace GraveyardShift.Aliens
{
    /// <summary>
    /// How aliens choose their way, so a swarm doesn't walk one shortest line. Every alien has its own route costs on
    /// top of the A* grid (AlienPathing passes them to each path):
    /// <list type="bullet">
    /// <item>a route personality: one of a few smooth noise maps made each night, so aliens sharing one walk the same
    /// detour in small columns and the routes change from night to night;</item>
    /// <item>an alley preference per alien kind (AlienData.alleyPreference): Crawlers and Grabbers like the narrow ways;</item>
    /// <item>crowding: cells full of aliens cost more, so a jam spills into the next street;</item>
    /// <item>danger: turret cover and the squad, so a cunning wave goes round them.</item>
    /// </list>
    /// How much of all this tonight's aliens use is the night's cunning (NightPacing.cunning, 0 to 1), and each wave
    /// rolls a plan weighted by it: Rush (near the shortest way), Spread (strong personalities), Flank (a share goes
    /// round to come at the target from another side) or Probe (keeps away from turrets and marines). Created at the
    /// start of each night by ShiftDirector. Without A* there are no route costs (the flow fields are shared by every
    /// alien), but the plans and the stats still run.
    /// </summary>
    public class AlienRouting : MonoBehaviour
    {
        public enum WavePlan { Calm, Rush, Spread, Flank, Probe }

        /// <summary>How likely a wave plan is, from the night's cunning.</summary>
        [Serializable]
        public class PlanOdds
        {
            [Tooltip("The plan can't come up below this cunning.")]
            [Range(0f, 1f)] public float fromCunning;
            [Tooltip("Its weight at that cunning.")]
            [Min(0f)] public float weightThen = 1f;
            [Tooltip("Its weight at cunning 1.")]
            [Min(0f)] public float weightAtFull = 1f;

            public PlanOdds(float from, float then, float full)
            {
                fromCunning = from;
                weightThen = then;
                weightAtFull = full;
            }

            public float Weight(float cunning) => cunning < fromCunning ? 0f
                : Mathf.Lerp(weightThen, weightAtFull, Mathf.InverseLerp(fromCunning, 1f, cunning));
        }

        /// <summary>The tuning (on NightPacing). Costs are in grid steps: 1 makes a half-cell node cost twice as much to cross.</summary>
        [Serializable]
        public class Settings
        {
            [Header("Route personalities")]
            [Tooltip("How many different noise maps a night has; aliens sharing one walk the same way.")]
            [Range(1, 16)] public int personalities = 8;
            [Tooltip("Size of the noise blobs, in cells: bigger picks between whole streets, smaller wiggles.")]
            [Min(2f)] public float blobCells = 14f;
            [Tooltip("Extra cost at the noise's strongest at cunning 0 and at cunning 1.")]
            public Vector2 detour = new(0.3f, 3f);

            [Header("Alleys")]
            [Tooltip("Cost an alien that likes alleys pays on open ground (and one that likes streets pays in alleys), at alleyPreference 1.")]
            [Min(0f)] public float alleyCost = 1.5f;
            [Tooltip("A way this wide (cells) or narrower is an alley.")]
            [Min(0.5f)] public float alleyCells = 2f;
            [Tooltip("A way this wide (cells) or wider is a street.")]
            [Min(1f)] public float streetCells = 6f;
            [Tooltip("Share of the kind's alley preference used at cunning 0 (all of it at 1).")]
            [Range(0f, 1f)] public float alleyAtZero = 0.4f;

            [Header("Crowding")]
            [Tooltip("Extra cost per alien close by, at cunning 0 and at cunning 1.")]
            public Vector2 crowd = new(0.3f, 1f);
            [Tooltip("Aliens counted at most per place.")]
            [Min(1)] public int crowdCap = 4;

            [Header("Danger")]
            [Tooltip("Cunning from which aliens start keeping away from turrets and marines (Probe waves do anyway).")]
            [Range(0f, 1f)] public float dangerFromCunning = 0.6f;
            [Tooltip("Cost next to a turret, fading to nothing at the edge of its range.")]
            [Min(0f)] public float turretCost = 2f;
            [Tooltip("Cost next to a marine, fading out at the distance below.")]
            [Min(0f)] public float marineCost = 1.5f;
            [Min(1f)] public float marineCells = 6f;

            [Header("Wave plans")]
            public PlanOdds rush = new(0f, 1f, 0.35f);
            public PlanOdds spread = new(0f, 0.4f, 1f);
            public PlanOdds flank = new(0.45f, 0.3f, 1f);
            public PlanOdds probe = new(0.7f, 0.3f, 0.8f);
            [Tooltip("Rush: scale on the personality detour.")]
            [Min(0f)] public float rushDetour = 0.3f;
            [Tooltip("Spread: scale on the personality detour.")]
            [Min(0f)] public float spreadDetour = 1.6f;
            [Tooltip("Probe: how strongly its aliens keep away from turrets and marines (1 = as at full cunning).")]
            [Min(0f)] public float probeDanger = 2.5f;
            [Tooltip("Flank: share of the wave's aliens that go round.")]
            [Range(0f, 1f)] public float flankShare = 0.35f;
            [Tooltip("Flank: how far from the target, in cells, they go round to before coming in.")]
            [Min(3f)] public float flankCells = 12f;
            [Tooltip("Flank: each alien's random shift of that point, in cells.")]
            [Min(0f)] public float flankJitterCells = 3f;
            [Tooltip("Flank: an alien gives up going round after this long.")]
            [Min(5f)] public float flankSeconds = 40f;
            [Tooltip("During the horde a new plan is rolled this often (seconds).")]
            [Min(10f)] public float hordeReplanSeconds = 60f;
            [Tooltip("Scale on the personality detour while chasing a marine (they come at you from several sides, not the long way round).")]
            [Range(0f, 1f)] public float chaseDetour = 0.3f;
        }

        /// <summary>One alien's routing, given when it spawns. Costs in grid steps.</summary>
        public struct Orders
        {
            public int personality;
            public float detour;
            public float alley;
            public float crowd;
            public float danger;
            /// <summary>Flank: the direction from its target to come in from (zero = straight in).</summary>
            public Vector2 flankDirection;
            public Vector2 flankJitter;
            public float flankCells;
            public float flankUntil;
            public float chaseDetour;
            public WavePlan plan;
        }

        public static AlienRouting Instance { get; private set; }
        /// <summary>A wave rolled its plan: the plan, and for a Flank the direction from the shelter they go round to (Radio calls it out).</summary>
        public static event Action<WavePlan, Vector2> PlanRolled;
        /// <summary>Dev (balance sim, -simcunning): tonight's cunning instead of the night's own (below 0 = off).</summary>
        public static float CunningOverride { get; set; } = -1f;

        // ---------- Route cost maps, read by the A* thread ----------
        // One value per node of the A* grids (both graphs have the same size). Arrays are replaced whole, never
        // changed in place, so a path being searched never sees half an update.
        static float[][] s_noise;
        static float[] s_alley;
        static float[] s_crowd = Array.Empty<float>();
        static float[] s_danger = Array.Empty<float>();
        static int s_width, s_depth;
        static Vector2 s_origin;
        const float NodeSize = 0.5f;

        Settings _settings = new();
        float _cunning;
        WavePlan _plan = WavePlan.Calm;
        int _wave = -1;
        float _nextHordePlan;
        Vector2 _flankDirection;
        float _nextCrowd, _nextDanger;
        float[] _crowdBack = Array.Empty<float>();
        float[] _dangerBack = Array.Empty<float>();

        public float Cunning => _cunning;
        public WavePlan Plan => _plan;

        // ---------- Stats for the balance sim ----------
        public static readonly List<WavePlan> PlansTonight = new();
        /// <summary>Aliens that came through the fence on each side tonight: north, east, south, west.</summary>
        public static readonly int[] EntriesBySide = new int[4];
        static int s_samples, s_alleySamples;
        public static float AlleyShare => s_samples > 0 ? (float)s_alleySamples / s_samples : 0f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Instance = null;
            PlanRolled = null;
            CunningOverride = -1f;
            s_noise = null;
            s_alley = null;
            s_crowd = Array.Empty<float>();
            s_danger = Array.Empty<float>();
        }

        /// <summary>Tonight's routing, after the A* graphs are scanned.</summary>
        public static void Begin(NightPlan plan)
        {
            if (Instance == null)
            {
                Instance = new GameObject("Alien Routing").AddComponent<AlienRouting>();
            }
            Instance.StartNight(plan);
        }

        void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        void StartNight(NightPlan plan)
        {
            _settings = plan?.Routing ?? new Settings();
            _cunning = CunningOverride >= 0f ? Mathf.Clamp01(CunningOverride) : plan?.Cunning ?? 0f;
            _plan = WavePlan.Calm;
            _wave = -1;
            _nextHordePlan = 0f;
            PlansTonight.Clear();
            Array.Clear(EntriesBySide, 0, 4);
            s_samples = s_alleySamples = 0;
            BuildMaps();
        }

        /// <summary>The routing for an alien spawning now.</summary>
        public static Orders Assign(AlienData data)
        {
            var routing = Instance;
            if (routing == null || data == null)
            {
                return default;
            }
            var s = routing._settings;
            float c = routing._cunning;
            var plan = routing._plan;
            var orders = new Orders
            {
                plan = plan,
                personality = UnityEngine.Random.Range(0, Mathf.Max(1, s.personalities)),
                detour = Mathf.Lerp(s.detour.x, s.detour.y, c) * data.routeVariety
                    * (plan == WavePlan.Rush ? s.rushDetour : plan == WavePlan.Spread ? s.spreadDetour : 1f),
                alley = data.alleyPreference * s.alleyCost * Mathf.Lerp(s.alleyAtZero, 1f, c),
                crowd = Mathf.Lerp(s.crowd.x, s.crowd.y, c) * (plan == WavePlan.Rush ? 0.5f : 1f),
                // Bruisers hunt turrets and buildings: they don't shy away from them.
                danger = data.targetsStructures ? 0f
                    : (c >= s.dangerFromCunning ? Mathf.InverseLerp(s.dangerFromCunning, 1f, c) : 0f) + (plan == WavePlan.Probe ? s.probeDanger : 0f),
                chaseDetour = s.chaseDetour,
                flankCells = s.flankCells,
            };
            // Escorts follow their Bruiser, and Grabbers have their own errand: neither flanks.
            if (plan == WavePlan.Flank && !data.snatcher && UnityEngine.Random.value < s.flankShare)
            {
                orders.flankDirection = routing._flankDirection;
                orders.flankJitter = UnityEngine.Random.insideUnitCircle * s.flankJitterCells;
                orders.flankUntil = Time.time + s.flankSeconds;
            }
            return orders;
        }

        void Update()
        {
            var night = NightController.Instance;
            var plan = NightPlan.Current;
            if (night == null || !night.IsCombatActive)
            {
                return;
            }
            float progress = night.Progress;
            if (plan != null && plan.InHorde(progress))
            {
                if (Time.time >= _nextHordePlan)
                {
                    _nextHordePlan = Time.time + _settings.hordeReplanSeconds;
                    Roll();
                }
            }
            else if (plan != null && plan.WaveAmount(progress) > 0f)
            {
                int wave = plan.WavesStarted(progress);
                if (wave != _wave)
                {
                    _wave = wave;
                    Roll();
                }
            }
            else
            {
                _plan = WavePlan.Calm;
            }

            if (Time.time >= _nextCrowd)
            {
                _nextCrowd = Time.time + 0.5f;
                UpdateCrowd();
            }
            if (Time.time >= _nextDanger)
            {
                _nextDanger = Time.time + 1f;
                UpdateDanger();
            }
        }

        /// <summary>A new plan for the wave (or the next stretch of the horde), weighted by tonight's cunning.</summary>
        void Roll()
        {
            var s = _settings;
            float rush = s.rush.Weight(_cunning), spread = s.spread.Weight(_cunning);
            float flank = s.flank.Weight(_cunning), probe = s.probe.Weight(_cunning);
            float roll = UnityEngine.Random.value * (rush + spread + flank + probe);
            _plan = roll < rush ? WavePlan.Rush
                : roll < rush + spread ? WavePlan.Spread
                : roll < rush + spread + flank ? WavePlan.Flank
                : rush + spread + flank + probe > 0f ? WavePlan.Probe : WavePlan.Rush;
            if (_plan == WavePlan.Flank)
            {
                _flankDirection = PickFlank();
            }
            PlansTonight.Add(_plan);
            PlanRolled?.Invoke(_plan, _plan == WavePlan.Flank ? _flankDirection : Vector2.zero);
        }

        /// <summary>
        /// The side of the shelter a flanking group comes in from: away from the squad, with some chance in it, so it
        /// isn't always the same side.
        /// </summary>
        Vector2 PickFlank()
        {
            Vector2 centre = Shelter.Instance != null ? (Vector2)Shelter.Instance.transform.position : Vector2.zero;
            Vector2 best = Vector2.right;
            float bestScore = float.MinValue;
            float turn = UnityEngine.Random.Range(0f, 45f);
            for (int i = 0; i < 8; i++)
            {
                float angle = (turn + i * 45f) * Mathf.Deg2Rad;
                var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                Vector2 point = centre + direction * _settings.flankCells;
                float nearest = 30f;
                foreach (var marine in Marine.Alive)
                {
                    nearest = Mathf.Min(nearest, Vector2.Distance(point, marine.Position));
                }
                float score = nearest + UnityEngine.Random.Range(0f, 12f);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = direction;
                }
            }
            return best;
        }

        // ---------- Maps ----------

        static int NodeIndex(Vector2 position)
        {
            int x = Mathf.FloorToInt((position.x - s_origin.x) / NodeSize);
            int z = Mathf.FloorToInt((position.y - s_origin.y) / NodeSize);
            return x < 0 || z < 0 || x >= s_width || z >= s_depth ? -1 : x + z * s_width;
        }

        void BuildMaps()
        {
#if ASTAR_PATHFINDING
            var graph = AstarPath.active != null ? AstarPath.active.data.FindGraph(g => g.name == AlienNavigation.NormalGraph) as GridGraph : null;
            if (graph == null || graph.nodes == null)
            {
                s_noise = null;
                return;
            }
            s_width = graph.width;
            s_depth = graph.depth;
            int count = s_width * s_depth;
            s_origin = (Vector2)graph.center - new Vector2(s_width, s_depth) * (NodeSize * 0.5f);

            // Personalities: smooth noise, pushed apart so each has clear "no-go" blobs and clear ways round them.
            float blob = Mathf.Max(2f, _settings.blobCells) / NodeSize;
            var noise = new float[Mathf.Max(1, _settings.personalities)][];
            for (int p = 0; p < noise.Length; p++)
            {
                var layer = new float[count];
                float ox = UnityEngine.Random.Range(0f, 1000f), oz = UnityEngine.Random.Range(0f, 1000f);
                for (int z = 0; z < s_depth; z++)
                {
                    for (int x = 0; x < s_width; x++)
                    {
                        float n = Mathf.PerlinNoise(ox + x / blob, oz + z / blob);
                        layer[x + z * s_width] = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 0.7f, n));
                    }
                }
                noise[p] = layer;
            }

            // Alleys: how far each walkable node is from the nearest blocked one (breadth-first from all of them).
            var clearance = new int[count];
            var frontier = new Queue<int>();
            for (int i = 0; i < count; i++)
            {
                if (graph.nodes[i] == null || !graph.nodes[i].Walkable)
                {
                    clearance[i] = 0;
                    frontier.Enqueue(i);
                }
                else
                {
                    clearance[i] = int.MaxValue;
                }
            }
            while (frontier.Count > 0)
            {
                int i = frontier.Dequeue();
                int x = i % s_width, z = i / s_width;
                for (int d = 0; d < 4; d++)
                {
                    int nx = x + (d == 0 ? 1 : d == 1 ? -1 : 0), nz = z + (d == 2 ? 1 : d == 3 ? -1 : 0);
                    if (nx < 0 || nz < 0 || nx >= s_width || nz >= s_depth)
                    {
                        continue;
                    }
                    int n = nx + nz * s_width;
                    if (clearance[n] == int.MaxValue)
                    {
                        clearance[n] = clearance[i] + 1;
                        frontier.Enqueue(n);
                    }
                }
            }
            // A way W cells wide has its middle W / 2 cells (W nodes) from its sides. The most clearance near a node
            // (a square window as wide as a street) is that half-width for every node of the way, its edges too.
            float alleyNodes = _settings.alleyCells, streetNodes = Mathf.Max(_settings.alleyCells + 0.5f, _settings.streetCells);
            int window = Mathf.CeilToInt(streetNodes);
            var rows = new int[count];
            for (int z = 0; z < s_depth; z++)
            {
                for (int x = 0; x < s_width; x++)
                {
                    int best = 0;
                    for (int k = Mathf.Max(0, x - window); k <= Mathf.Min(s_width - 1, x + window); k++)
                    {
                        best = Mathf.Max(best, clearance[k + z * s_width]);
                    }
                    rows[x + z * s_width] = best;
                }
            }
            var alley = new float[count];
            for (int z = 0; z < s_depth; z++)
            {
                for (int x = 0; x < s_width; x++)
                {
                    int i = x + z * s_width;
                    if (clearance[i] == 0)
                    {
                        continue;
                    }
                    int halfWidth = 0;
                    for (int k = Mathf.Max(0, z - window); k <= Mathf.Min(s_depth - 1, z + window); k++)
                    {
                        halfWidth = Mathf.Max(halfWidth, rows[x + k * s_width]);
                    }
                    alley[i] = 1f - Mathf.InverseLerp(alleyNodes, streetNodes, halfWidth);
                }
            }

            s_noise = noise;
            s_alley = alley;
            s_crowd = new float[count];
            _crowdBack = new float[count];
            s_danger = new float[count];
            _dangerBack = new float[count];
            _nextCrowd = _nextDanger = 0f;
#endif
        }

        /// <summary>How many aliens are close to each node, and the stats sample (alleys, where they come in).</summary>
        void UpdateCrowd()
        {
            var interior = BurrowManager.Instance != null ? BurrowManager.Instance.Interior : new RectInt();
            bool haveMaps = s_noise != null && _crowdBack.Length == s_width * s_depth;
            if (haveMaps)
            {
                Array.Clear(_crowdBack, 0, _crowdBack.Length);
            }
            foreach (var alien in Alien.Active)
            {
                Vector2 position = alien.Position;
                var pathing = alien.Pathing;
                // Where it came through the fence.
                bool inside = interior.width > 0 && interior.Contains(Vector2Int.FloorToInt(position));
                if (pathing != null)
                {
                    if (pathing.Outside == 1 && inside)
                    {
                        float left = position.x - interior.xMin, right = interior.xMax - position.x;
                        float bottom = position.y - interior.yMin, top = interior.yMax - position.y;
                        float min = Mathf.Min(Mathf.Min(left, right), Mathf.Min(bottom, top));
                        EntriesBySide[min == top ? 0 : min == right ? 1 : min == bottom ? 2 : 3]++;
                    }
                    pathing.Outside = inside ? 2 : 1;
                }
                if (!haveMaps)
                {
                    continue;
                }
                int centre = NodeIndex(position);
                if (centre < 0)
                {
                    continue;
                }
                if (inside)
                {
                    s_samples++;
                    if (s_alley[centre] > 0.5f)
                    {
                        s_alleySamples++;
                    }
                }
                int cx = centre % s_width, cz = centre / s_width;
                for (int dz = -2; dz <= 2; dz++)
                {
                    for (int dx = -2; dx <= 2; dx++)
                    {
                        int x = cx + dx, z = cz + dz;
                        if (Mathf.Abs(dx) + Mathf.Abs(dz) <= 3 && x >= 0 && z >= 0 && x < s_width && z < s_depth)
                        {
                            _crowdBack[x + z * s_width] += 1f;
                        }
                    }
                }
            }
            if (haveMaps)
            {
                int cap = _settings.crowdCap;
                for (int i = 0; i < _crowdBack.Length; i++)
                {
                    _crowdBack[i] = Mathf.Min(_crowdBack[i], cap);
                }
                // Swap: the A* thread now reads the new counts, and the old array is reused next time.
                (s_crowd, _crowdBack) = (_crowdBack, s_crowd);
            }
        }

        /// <summary>Turret cover and the squad, as a cost per node (already weighted, in grid steps).</summary>
        void UpdateDanger()
        {
            if (s_noise == null || _dangerBack.Length != s_width * s_depth)
            {
                return;
            }
            var danger = _dangerBack;
            Array.Clear(danger, 0, danger.Length);
            foreach (var turret in Turret.All)
            {
                if (turret == null || turret.IsDestroyed)
                {
                    continue;
                }
                Stamp(danger, turret.transform.position, turret.Range, _settings.turretCost);
            }
            foreach (var marine in Marine.Alive)
            {
                Stamp(danger, marine.Position, _settings.marineCells, _settings.marineCost);
            }
            (s_danger, _dangerBack) = (danger, s_danger);
        }

        static void Stamp(float[] map, Vector2 centre, float radius, float cost)
        {
            if (cost <= 0f || radius <= 0f)
            {
                return;
            }
            int r = Mathf.CeilToInt(radius / NodeSize);
            int c = NodeIndex(centre);
            int cx = c >= 0 ? c % s_width : Mathf.FloorToInt((centre.x - s_origin.x) / NodeSize);
            int cz = c >= 0 ? c / s_width : Mathf.FloorToInt((centre.y - s_origin.y) / NodeSize);
            for (int z = Mathf.Max(0, cz - r); z <= Mathf.Min(s_depth - 1, cz + r); z++)
            {
                for (int x = Mathf.Max(0, cx - r); x <= Mathf.Min(s_width - 1, cx + r); x++)
                {
                    float d = Mathf.Sqrt((x - cx) * (x - cx) + (z - cz) * (z - cz)) / r;
                    if (d < 1f)
                    {
                        float falloff = 1f - d;
                        int i = x + z * s_width;
                        map[i] = Mathf.Max(map[i], cost * falloff * falloff);
                    }
                }
            }
        }

        /// <summary>
        /// The extra cost (in grid steps) of entering this node for an alien with these weights. Called from the A*
        /// thread: reads only whole arrays.
        /// </summary>
        public static float NodeCost(int index, int personality, float detour, float alley, float crowd, float danger)
        {
            var noise = s_noise;
            var alleys = s_alley;
            if (noise == null || alleys == null || index < 0 || index >= alleys.Length)
            {
                return 0f;
            }
            float cost = 0f;
            if (detour > 0f)
            {
                cost += detour * noise[personality % noise.Length][index];
            }
            if (alley > 0f)
            {
                cost += alley * (1f - alleys[index]);
            }
            else if (alley < 0f)
            {
                cost -= alley * alleys[index];
            }
            var crowds = s_crowd;
            if (crowd > 0f && index < crowds.Length)
            {
                cost += crowd * crowds[index];
            }
            var dangers = s_danger;
            if (danger > 0f && index < dangers.Length)
            {
                cost += danger * dangers[index];
            }
            return cost;
        }

        /// <summary>
        /// Dev (sim, -simroutemap): tonight's maps as a picture, one pixel per node: red = alley, green = the first
        /// route personality, blue = danger, black = blocked.
        /// </summary>
        public static void SaveMaps(string file)
        {
            var noise = s_noise;
            var alleys = s_alley;
            if (noise == null || alleys == null)
            {
                return;
            }
            var texture = new Texture2D(s_width, s_depth, TextureFormat.RGB24, false);
            var pixels = new Color32[s_width * s_depth];
            var danger = s_danger;
            var blocked = BlockedNodes();
            for (int i = 0; i < pixels.Length; i++)
            {
                pixels[i] = blocked != null && blocked[i] ? new Color32(0, 0, 0, 255) : new Color32((byte)(40 + 215 * alleys[i]),
                    (byte)(40 + 160 * noise[0][i]), (byte)(i < danger.Length ? Mathf.Min(255f, 60f + 80f * danger[i]) : 60f), 255);
            }
            texture.SetPixels32(pixels);
            System.IO.File.WriteAllBytes(file, texture.EncodeToPNG());
            Destroy(texture);
        }

        static bool[] BlockedNodes()
        {
#if ASTAR_PATHFINDING
            var graph = AstarPath.active != null ? AstarPath.active.data.FindGraph(g => g.name == AlienNavigation.NormalGraph) as GridGraph : null;
            if (graph == null || graph.nodes == null)
            {
                return null;
            }
            var blocked = new bool[graph.nodes.Length];
            for (int i = 0; i < blocked.Length; i++)
            {
                blocked[i] = graph.nodes[i] == null || !graph.nodes[i].Walkable;
            }
            return blocked;
#else
            return null;
#endif
        }
    }
}
