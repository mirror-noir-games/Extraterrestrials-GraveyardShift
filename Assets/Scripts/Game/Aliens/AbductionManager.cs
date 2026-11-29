using System.Collections.Generic;
using GraveyardShift.Combat;
using GraveyardShift.Sound;
using GraveyardShift.World;
using UnityEngine;

namespace GraveyardShift.Aliens
{
    /// <summary>
    /// Tonight's Grabbers: brings them in at a vent or a burrow, spread over the night, and keeps count of the
    /// colonists they take, the ones the squad gets back by killing the Grabber, and the ones lost when a Grabber
    /// reaches a gate or a vent. ShiftDirector starts it each night and reads the counts for the report.
    /// </summary>
    public class AbductionManager : MonoBehaviour
    {
        [SerializeField] Alien _prefab;
        [SerializeField] Transform[] _burrows;
        [SerializeField] Transform[] _vents;
        [Tooltip("Where a Grabber carrying a colonist gets away: just outside each gate, and the vents.")]
        [SerializeField] Vector2[] _escapePoints;
        [Tooltip("A Grabber carrying a colonist runs for a random escape point at least this far (cells) from the shelter.")]
        [SerializeField] float _minEscapeDistance = 15f;

        public static AbductionManager Instance { get; private set; }

        /// <summary>The Grabber's data (its first-sighting hint, on the night Grabbers start).</summary>
        public AlienData GrabberData => _prefab != null ? _prefab.Data : null;

        public int Taken { get; private set; }
        public int Rescued { get; private set; }
        public int Lost { get; private set; }
        public int Kills { get; private set; }
        public float CarrySpeed { get; private set; } = 0.6f;

        /// <summary>Grabbers carrying a colonist right now, for the HUD's arrow.</summary>
        public IReadOnlyList<Alien> Carriers => _carriers;
        /// <summary>Grabbers carrying a colonist right now: the night isn't won at dawn while one is still out.</summary>
        public static int CarriersAlive => Instance != null ? Instance._carriers.Count : 0;

        /// <summary>Whether a Grabber can still take someone (colonists left that aren't already being carried off).</summary>
        public bool CanTake => _colonists - Lost - (Taken - Rescued - Lost) > 0;

        readonly List<Alien> _carriers = new();
        readonly List<float> _spawnAt = new();
        int _colonists;

        /// <summary>A Grabber carrying a colonist was killed / got away, for the radio voices.</summary>
        public static event System.Action ColonistRescued, ColonistLost;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetEvents() => ColonistRescued = ColonistLost = null;

        void Awake() => Instance = this;

        void OnEnable()
        {
            Alien.Grabbed += OnGrabbed;
            Alien.Escaped += OnEscaped;
        }

        void OnDisable()
        {
            Alien.Grabbed -= OnGrabbed;
            Alien.Escaped -= OnEscaped;
            if (Instance == this)
            {
                Instance = null;
            }
        }

        /// <summary>Plans tonight: <paramref name="count"/> Grabbers, evenly over the night with a little jitter.</summary>
        public void Begin(int count, int colonists, float carrySpeed)
        {
            _colonists = colonists;
            CarrySpeed = carrySpeed;
            Taken = Rescued = Lost = Kills = 0;
            _spawnAt.Clear();
            for (int i = 0; i < count; i++)
            {
                float at = Mathf.Lerp(0.2f, 0.85f, count == 1 ? 0.5f : (float)i / (count - 1));
                _spawnAt.Add(Mathf.Clamp01(at + Random.Range(-0.04f, 0.04f)));
            }
        }

        void Update()
        {
            var night = NightController.Instance;
            if (night == null || !night.IsCombatActive || _spawnAt.Count == 0 || _prefab == null)
            {
                return;
            }
            if (night.Progress >= _spawnAt[0])
            {
                _spawnAt.RemoveAt(0);
                Spawn();
            }
        }

        void Spawn()
        {
            // A vent (already inside) or a burrow outside, at random.
            bool vent = _vents.Length > 0 && (_burrows.Length == 0 || Random.value < 0.5f);
            var points = vent ? _vents : _burrows;
            if (points.Length == 0)
            {
                return;
            }
            var point = points[Random.Range(0, points.Length)];
            var alien = Instantiate(_prefab, transform);
            alien.Killed += OnKilled;
            alien.Spawn((Vector2)point.position + Random.insideUnitCircle * 0.5f);
        }

        /// <summary>
        /// Where a Grabber that just took a colonist runs: a random escape point at least _minEscapeDistance from the
        /// shelter, so there's time to stop it (the nearest vent is only a few seconds away); the nearest one if none is.
        /// </summary>
        public Vector2 PickEscape(Vector2 from)
        {
            var shelter = Shelter.Instance;
            var far = new List<Vector2>();
            foreach (var point in _escapePoints)
            {
                Vector2 edge = shelter != null ? shelter.ClosestPoint(point) : from;
                if (Vector2.Distance(point, edge) >= _minEscapeDistance)
                {
                    far.Add(point);
                }
            }
            return far.Count > 0 ? far[Random.Range(0, far.Count)] : NearestEscape(from);
        }

        /// <summary>The escape point nearest to a position.</summary>
        public Vector2 NearestEscape(Vector2 from)
        {
            Vector2 best = from;
            float bestDistance = float.MaxValue;
            foreach (var point in _escapePoints)
            {
                float d = (point - from).sqrMagnitude;
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = point;
                }
            }
            return best;
        }

        void OnGrabbed(Alien alien)
        {
            Taken++;
            _carriers.Add(alien);
            GameAudio.Play(GameAudio.Library?.alarmAbduction, alien.transform.position);
        }

        void OnEscaped(Alien alien)
        {
            // Escaped can fire again on the next physics step before the object is gone: count it once.
            if (!_carriers.Remove(alien))
            {
                return;
            }
            Lost++;
            ColonistLost?.Invoke();
            Destroy(alien.gameObject);
        }

        void OnKilled(Alien alien)
        {
            Kills++;
            if (alien.Carrying)
            {
                Rescued++;
                ColonistRescued?.Invoke();
            }
            _carriers.Remove(alien);
            DecalPool.Instance?.Splat(alien.transform.position);
            Destroy(alien.gameObject);
        }
    }
}
