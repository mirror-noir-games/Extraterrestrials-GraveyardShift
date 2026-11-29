using GraveyardShift.Combat;
using GraveyardShift.Sound;
using UnityEngine;

namespace GraveyardShift.World
{
    /// <summary>
    /// An automatic sentry: turns toward the nearest alien in range and line of sight, and fires. Fires at half rate
    /// while the generator is damaged; with the generator destroyed it's dead (its head still, its beam out) unless
    /// the shielded generator's backup battery keeps it going at half rate. Bruisers can wreck it. With nothing to shoot it sweeps its head (and search beam)
    /// in a random pattern: turns to a new heading at search speed, holds it a moment, then picks another.
    /// </summary>
    [RequireComponent(typeof(Health))]
    public class Turret : MonoBehaviour, IShotSource
    {
        [SerializeField] Transform _head;
        [SerializeField] Transform _muzzle;
        [SerializeField] float _range = 12f;
        [SerializeField] float _roundsPerSecond = 4f;
        [SerializeField] float _damage = 8f;
        [SerializeField] float _projectileSpeed = 36f;
        [SerializeField] float _spreadDegrees = 4f;
        [Tooltip("How far ahead of a moving alien it aims, as a share of where the alien will be when the round gets there (0 = at the alien, 1 = a perfect lead).")]
        [SerializeField, Range(0f, 1f)] float _leadShare = 0.2f;
        [Tooltip("Degrees per second the head can turn.")]
        [SerializeField] float _turnSpeed = 360f;
        [Tooltip("Degrees per second the head turns while searching (random in this range for each sweep).")]
        [SerializeField] Vector2 _searchSpeed = new(35f, 90f);
        [Tooltip("Seconds the head holds a heading before the next sweep (random in this range).")]
        [SerializeField] Vector2 _searchPause = new(0.3f, 1.8f);
        [Tooltip("Largest turn of one sweep, in degrees (each sweep turns a random amount up to this, either way).")]
        [SerializeField] float _searchArc = 150f;
        [SerializeField] SpriteRenderer _baseSprite;
        [SerializeField] Sprite _wreckSprite;
        [SerializeField] GameObject _light;

        readonly Collider2D[] _nearby = new Collider2D[64];
        ContactFilter2D _alienFilter;
        Collider2D _target;
        float _retargetAt;
        float _nextShotTime;
        float _searchHeading;
        float _searchTurnSpeed;
        float _searchResumeAt;
        bool _searchHolding = true;

        Health _health;

        public bool IsDestroyed => _health.IsDead;
        /// <summary>How far it shoots (cells), e.g. for cunning aliens keeping out of its cover.</summary>
        public float Range => _range;
        public Health Health => _health;

        /// <summary>Raised for each round, for the muzzle flash.</summary>
        public event System.Action Fired;
        public float ShotInterval { get; private set; } = 0.25f;
        public WeaponData FlashData => null;

        static readonly System.Collections.Generic.List<Turret> s_all = new();
        /// <summary>Every turret built on the map, wrecked ones included.</summary>
        public static System.Collections.Generic.IReadOnlyList<Turret> All => s_all;

        void Awake()
        {
            _alienFilter = new ContactFilter2D { useLayerMask = true, layerMask = GameLayers.AlienMask };
            _health = GetComponent<Health>();
            _health.Died += _ => Wreck();
            // When it was last hit, so a marine can come and defend it.
            StructureAlarm.Track(_health, transform);
        }

        void OnEnable() => s_all.Add(this);
        void OnDisable() => s_all.Remove(this);

        /// <summary>A turret was wrecked, for the radio voices.</summary>
        public static event System.Action<Turret> Destroyed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetDestroyed()
        {
            Destroyed = null;
            s_all.Clear();
        }

        void Wreck()
        {
            Sound.GameAudio.Play(Sound.GameAudio.Library?.turretDestroyed, transform.position);
            Destroyed?.Invoke(this);
            _baseSprite.sprite = _wreckSprite;
            _head.gameObject.SetActive(false);
            _light.SetActive(false);
        }

        void Update()
        {
            if (_health.IsDead)
            {
                return;
            }
            var generator = Generator.Instance;
            bool unpowered = generator != null && generator.IsDown && !generator.HasBattery;
            if (_light.activeSelf == unpowered)
            {
                _light.SetActive(!unpowered);
            }
            if (unpowered)
            {
                return;
            }
            var night = NightController.Instance;
            if (night == null || !night.IsCombatActive)
            {
                Search();
                return;
            }

            Vector2 position = transform.position;
            if (Time.time >= _retargetAt || _target == null || !_target.gameObject.activeInHierarchy)
            {
                _retargetAt = Time.time + 0.2f;
                _target = FindTarget(position);
            }
            if (_target == null)
            {
                Search();
                return;
            }
            _searchHolding = true;
            _searchResumeAt = Time.time + Random.Range(_searchPause.x, _searchPause.y);

            Vector2 to = (Vector2)_target.transform.position - position;
            if (_target.TryGetComponent(out Aliens.Alien alien))
            {
                // Part of the way to where it will be when the round arrives: crossing aliens get hit more, not always.
                to += alien.Velocity * (to.magnitude / Mathf.Max(1f, _projectileSpeed) * _leadShare);
            }
            float wanted = Mathf.Atan2(to.y, to.x) * Mathf.Rad2Deg;
            float angle = Mathf.MoveTowardsAngle(_head.eulerAngles.z, wanted, _turnSpeed * Time.deltaTime);
            _head.rotation = Quaternion.Euler(0f, 0f, angle);

            if (Mathf.Abs(Mathf.DeltaAngle(angle, wanted)) < 10f && Time.time >= _nextShotTime)
            {
                // On battery (half rate) while the generator is badly damaged or down, or the power is cut.
                bool lowPower = (generator != null && generator.IsDegraded) || SideTasks.PowerCutActive;
                ShotInterval = (lowPower ? 2f : 1f) / _roundsPerSecond;
                _nextShotTime = Time.time + ShotInterval;
                float spread = Random.Range(-_spreadDegrees, _spreadDegrees);
                Vector2 shot = Quaternion.Euler(0f, 0f, angle + spread) * Vector2.right;
                ProjectilePool.Instance.Fire(_muzzle.position, shot, _projectileSpeed, _range + 1f, _damage);
                GameAudio.Play(GameAudio.Library?.turretShot, _muzzle.position);
                Fired?.Invoke();
            }
        }

        /// <summary>Sweeps the head: turn to a random new heading, hold it a moment, repeat.</summary>
        void Search()
        {
            float angle = _head.eulerAngles.z;
            if (_searchHolding)
            {
                if (Time.time < _searchResumeAt)
                {
                    return;
                }
                _searchHolding = false;
                float turn = Random.Range(25f, _searchArc) * (Random.value < 0.5f ? -1f : 1f);
                _searchHeading = angle + turn;
                _searchTurnSpeed = Random.Range(_searchSpeed.x, _searchSpeed.y);
            }
            angle = Mathf.MoveTowardsAngle(angle, _searchHeading, _searchTurnSpeed * Time.deltaTime);
            _head.rotation = Quaternion.Euler(0f, 0f, angle);
            if (Mathf.Abs(Mathf.DeltaAngle(angle, _searchHeading)) < 0.5f)
            {
                _searchHolding = true;
                _searchResumeAt = Time.time + Random.Range(_searchPause.x, _searchPause.y);
            }
        }

        Collider2D FindTarget(Vector2 position)
        {
            // Fog shortens how far the turret sees.
            int count = Physics2D.OverlapCircle(position, _range * NightConditions.SightAt(position), _alienFilter, _nearby);
            Collider2D best = null;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                Vector2 alien = _nearby[i].transform.position;
                float distance = Vector2.Distance(position, alien);
                if (distance < bestDistance && !Physics2D.Linecast(position, alien, 1 << GameLayers.Walls))
                {
                    bestDistance = distance;
                    best = _nearby[i];
                }
            }
            return best;
        }
    }
}
