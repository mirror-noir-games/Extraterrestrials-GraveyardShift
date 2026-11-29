using System.Collections.Generic;
using System.Linq;
using GraveyardShift.World;
using UnityEngine;
using UnityEngine.Pool;

namespace GraveyardShift.Aliens
{
    /// <summary>
    /// Spawns one kind of alien at its spawn points, faster as the night goes on. There's one spawner per kind,
    /// each starting on its own night.
    /// </summary>
    public class AlienSpawner : MonoBehaviour
    {
        [SerializeField] Alien _prefab;
        [SerializeField] Transform[] _spawnPoints;
        [Tooltip("Aliens per second over the night (0 = sunset, 1 = dawn) at night 1's length; longer nights spread them out.")]
        [SerializeField] AnimationCurve _spawnsPerSecond = new(new Keyframe(0f, 0.7f), new Keyframe(0.7f, 2.8f), new Keyframe(1f, 3.6f));
        [SerializeField] int _maxAlive = 140;
        [SerializeField] float _spawnRadius = 1.5f;
        [Tooltip("The first night this kind of alien appears.")]
        [SerializeField] int _firstNight = 1;
        [Tooltip("Other places this kind also comes from, and the share of them that does (Crawlers: half come from " +
                 "the spawn points outside instead of the vents).")]
        [SerializeField] Transform[] _otherPoints = new Transform[0];
        [SerializeField, Range(0f, 1f)] float _otherShare;
        [Tooltip("A burrow inside the fence gets this many aliens for each one at a spawn point (so fewer than an " +
                 "outside spawn point gets).")]
        [SerializeField, Range(0f, 1f)] float _burrowWeight = 0.5f;

        static readonly List<AlienSpawner> s_active = new();
        /// <summary>Burrows dug inside the fence: extra places this kind comes up (BurrowManager).</summary>
        readonly List<Transform> _extraPoints = new();

        public void AddSpawnPoint(Transform point)
        {
            if (!_extraPoints.Contains(point))
            {
                _extraPoints.Add(point);
            }
        }

        public void RemoveSpawnPoint(Transform point) => _extraPoints.Remove(point);

        /// <summary>The kind of alien this spawner makes (for the dev scenes).</summary>
        public Alien Prefab => _prefab;
        public int FirstNight => _firstNight;

        /// <summary>Spawns one alien of this kind at a point, outside the night's pacing (dev scenes).</summary>
        public Alien SpawnAt(Vector2 position)
        {
            var alien = _pool.Get();
            alien.Spawn(position);
            return alien;
        }

        /// <summary>
        /// A Bruiser's escort (AlienData.escortKind, from escortFromNight): that many aliens of the escort's kind, from
        /// its own spawner (outside the night's caps), spaced evenly round it in a ring that moves with it.
        /// </summary>
        void SpawnEscort(Alien leader)
        {
            var data = leader.Data;
            if (data == null || data.escortKind == null || Night < data.escortFromNight)
            {
                return;
            }
            AlienSpawner from = null;
            foreach (var spawner in s_active)
            {
                if (spawner._prefab != null && spawner._prefab.Data == data.escortKind)
                {
                    from = spawner;
                    break;
                }
            }
            if (from == null)
            {
                return;
            }
            int count = Mathf.Min(data.escortMaxCount, data.escortCount + (Night - data.escortFromNight));
            float turn = Random.Range(0f, 360f);
            for (int i = 0; i < count; i++)
            {
                float angle = (turn + 360f * i / count) * Mathf.Deg2Rad;
                var escort = from.SpawnAt(leader.Position + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 1.2f);
                escort.Escort(leader, angle);
            }
        }

        ObjectPool<Alien> _pool;
        float _budget;

        /// <summary>Scales the spawn rate, so later nights bring more aliens.</summary>
        public float SpawnMultiplier { get; set; } = 1f;
        /// <summary>Dev only (balance sim): play on the co-op difficulty table even with one player.</summary>
        public static bool SimulatedCoop { get; set; }
        /// <summary>Spawns scaled for a night event: fewer during a power cut, none in the calm before it (SideTasks).</summary>
        public static float EventScale { get; set; } = 1f;
        /// <summary>Tonight's number; the spawner stays quiet before its first night.</summary>
        public int Night { get; set; } = 1;
        public int Kills { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_active.Clear();
            SimulatedCoop = false;
            EventScale = 1f;
        }

        void OnEnable() => s_active.Add(this);
        void OnDisable() => s_active.Remove(this);

        /// <summary>Aliens of every type alive right now.</summary>
        public static int TotalAlive => s_active.Sum(s => s._pool.CountActive);

        /// <summary>A spawn point of any alien type that's out tonight, e.g. for a far-off call.</summary>
        public static bool TryRandomSpawnPoint(out Vector2 point)
        {
            point = default;
            int count = 0;
            foreach (var spawner in s_active)
            {
                if (spawner.Night >= spawner._firstNight)
                {
                    count += spawner._spawnPoints.Length;
                }
            }
            if (count == 0)
            {
                return false;
            }
            int pick = Random.Range(0, count);
            foreach (var spawner in s_active)
            {
                if (spawner.Night < spawner._firstNight)
                {
                    continue;
                }
                if (pick < spawner._spawnPoints.Length)
                {
                    point = spawner._spawnPoints[pick].position;
                    return true;
                }
                pick -= spawner._spawnPoints.Length;
            }
            return false;
        }

        void Awake()
        {
            _pool = new ObjectPool<Alien>(Create, a => a.gameObject.SetActive(true), a => a.gameObject.SetActive(false),
                a => { if (a != null) Destroy(a.gameObject); }, defaultCapacity: _maxAlive, maxSize: _maxAlive);
        }

        Alien Create()
        {
            var alien = Instantiate(_prefab, transform);
            alien.Killed += OnKilled;
            return alien;
        }

        void OnKilled(Alien alien)
        {
            Kills++;
            DecalPool.Instance?.Splat(alien.transform.position);
            _pool.Release(alien);
        }

        void Update()
        {
            var night = NightController.Instance;
            if (night == null || !night.IsCombatActive || night.DawnReached || _spawnPoints.Length + _extraPoints.Count == 0 || Night < _firstNight)
            {
                return;
            }

            var plan = NightPlan.Current;
            float pacing = plan != null ? plan.Intensity(night.Progress) : 1f;
            if (plan != null && _prefab != null && _prefab.Data != null && _prefab.Data.targetsStructures)
            {
                pacing *= plan.BruiserScale;
            }
            _budget += _spawnsPerSecond.Evaluate(night.Progress) * SpawnMultiplier * pacing * EventScale * Time.deltaTime;
            while (_budget >= 1f && _pool.CountActive < _maxAlive && (plan == null || TotalAlive < plan.MaxAliveAt(night.Progress)))
            {
                _budget -= 1f;
                // Pick the point before taking an alien from the pool: a pooled alien is still dead from last time
                // until Spawn resets it, so it must never come out without being spawned.
                _extraPoints.RemoveAll(p => p == null);
                Transform point;
                int pick;
                if (_otherPoints.Length > 0 && Random.value < _otherShare)
                {
                    point = _otherPoints[Random.Range(0, _otherPoints.Length)];
                    pick = 0;
                }
                else
                {
                    // Each burrow weighs less than a spawn point.
                    float roll = Random.value * (_spawnPoints.Length + _extraPoints.Count * _burrowWeight);
                    pick = roll < _spawnPoints.Length
                        ? Mathf.Min((int)roll, _spawnPoints.Length - 1)
                        : _spawnPoints.Length + Mathf.Min((int)((roll - _spawnPoints.Length) / Mathf.Max(0.01f, _burrowWeight)), _extraPoints.Count - 1);
                    point = pick < _spawnPoints.Length ? _spawnPoints[pick] : _extraPoints[pick - _spawnPoints.Length];
                }
                if (point == null)
                {
                    break;
                }
                var alien = _pool.Get();
                alien.Spawn((Vector2)point.position + Random.insideUnitCircle * _spawnRadius);
                SpawnEscort(alien);
                if (pick >= _spawnPoints.Length)
                {
                    // Out of a burrow inside the fence.
                    Sound.GameAudio.Play(Sound.GameAudio.Library?.burrowEmerge, point.position, World.NightConditions.AlienVolume);
                }
            }
            _budget = Mathf.Min(_budget, 3f);
        }
    }
}
