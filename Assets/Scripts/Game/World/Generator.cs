using System.Collections;
using GraveyardShift.Combat;
using GraveyardShift.Sound;
using UnityEngine;

namespace GraveyardShift.World
{
    /// <summary>
    /// Powers the turrets and floodlights. Below half health (a quarter with the shielded generator's backup battery)
    /// the turrets fire at half rate and the lights dim and flicker. Destroyed, it blows up (killing every alien close
    /// to it and hurting marines) and burns until dawn, and the colony is blacked out: floodlights off, turrets dead
    /// (at half rate on the backup battery), the dark shortening sight. It stays a wreck until it's rebuilt on the
    /// day shift; a night that starts with it down starts blacked out.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    [RequireComponent(typeof(Health))]
    public class Generator : MonoBehaviour
    {
        public static Generator Instance { get; private set; }

        [Tooltip("The generator's own sprite, hidden while it's a wreck.")]
        [SerializeField] GameObject _intact;
        [Tooltip("The wreck: the destroyed sprite and the scorch mark, shown while it's down.")]
        [SerializeField] GameObject _wreck;
        [Tooltip("The fires over the wreck, lit when it blows up and burning until dawn.")]
        [SerializeField] GameObject _fires;
        [Tooltip("The green status lamp, out while it's down.")]
        [SerializeField] GameObject _statusLight;
        [Tooltip("Every alien this close to its walls (cells) dies in the blast.")]
        [SerializeField] float _blastReach = 3f;
        [Tooltip("Damage to each marine within the blast's reach.")]
        [SerializeField] float _marineBlastDamage = 40f;

        public Health Health { get; private set; }
        /// <summary>The health share below which turrets and lights suffer (lowered by the backup battery).</summary>
        public float DegradedBelow { get; set; } = 0.5f;
        /// <summary>Damaged enough that turrets and lights suffer.</summary>
        public bool IsDegraded => Health.Fraction < DegradedBelow;
        /// <summary>Destroyed: the colony has no power until it's rebuilt.</summary>
        public bool IsDown => Health.IsDead;
        /// <summary>The shielded generator's backup battery: with the generator down, turrets still fire at half rate.</summary>
        public bool HasBattery { get; set; }
        /// <summary>The night's progress when it blew up tonight, or -1.</summary>
        public float DownAt { get; private set; } = -1f;

        /// <summary>The generator blew up during a night (for the radio, the score and the HUD).</summary>
        public static event System.Action<Generator> Exploded;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Exploded = null;

        SoundLoop _hum;
        bool _wrecked;
        readonly Collider2D[] _hits = new Collider2D[128];

        void Awake()
        {
            Instance = this;
            Health = GetComponent<Health>();
            StructureAlarm.Watch(Health, transform);
            Health.Changed += _ => ShowWreck(Health.IsDead);
            Health.Died += _ => Explode();
            if (_fires != null)
            {
                _fires.SetActive(false);
            }
            if (_wreck != null)
            {
                _wreck.SetActive(false);
            }
        }

        void Start()
        {
            if (GameAudio.Library != null && GameAudio.Library.generatorHum != null)
            {
                _hum = SoundLoop.Attach(gameObject, GameAudio.Library.generatorHum);
            }
            ShowWreck(Health.IsDead);
        }

        void Update()
        {
            if (_hum == null)
            {
                return;
            }
            _hum.Playing = !Health.IsDead && !SideTasks.PowerCutActive;
            // Damaged, it runs low and uneven, like the flickering lights.
            _hum.Pitch = IsDegraded ? 0.85f : 1f;
            _hum.VolumeScale = IsDegraded ? Mathf.Lerp(0.3f, 1f, Mathf.PerlinNoise1D(Time.time * 3f)) : 1f;
        }

        /// <summary>The wreck while it's down, the generator once it's rebuilt (repairs on the day shift).</summary>
        void ShowWreck(bool down)
        {
            if (down == _wrecked)
            {
                return;
            }
            _wrecked = down;
            if (_intact != null)
            {
                _intact.SetActive(!down);
            }
            if (_wreck != null)
            {
                _wreck.SetActive(down);
            }
            if (_statusLight != null)
            {
                _statusLight.SetActive(!down);
            }
            if (!down && _fires != null)
            {
                _fires.SetActive(false);
            }
        }

        /// <summary>
        /// Blown up by the aliens: a blast that kills every alien at its walls and hurts the marines there, a few
        /// smaller bursts across the wreck, and fires that burn until dawn.
        /// </summary>
        void Explode()
        {
            ShowWreck(true);
            var night = NightController.Instance;
            DownAt = night != null ? night.Progress : 0f;
            var box = GetComponentInChildren<Collider2D>();
            Bounds bounds = box != null ? box.bounds : new Bounds(transform.position, Vector3.one * 4f);
            Vector2 centre = bounds.center;

            var library = GameAudio.Library;
            GameAudio.Play(library != null && library.generatorExplode != null ? library.generatorExplode : library?.generatorDown, centre);
            Feedback.Impact(centre, 1f, 30f);

            // Measured from its walls, not its middle: the aliens hitting it stand at the walls.
            float reach = bounds.extents.magnitude + _blastReach;
            int count = Physics2D.OverlapCircle(centre, reach, new ContactFilter2D { useLayerMask = true, layerMask = GameLayers.AlienMask }, _hits);
            for (int i = 0; i < count; i++)
            {
                if (WithinReach(box, _hits[i].transform.position, centre) && _hits[i].TryGetComponent(out Health alien))
                {
                    alien.TakeDamage(alien.Max * 10f + 1000f);
                }
            }
            count = Physics2D.OverlapCircle(centre, reach, new ContactFilter2D { useLayerMask = true, layerMask = 1 << GameLayers.Marines }, _hits);
            for (int i = 0; i < count; i++)
            {
                if (WithinReach(box, _hits[i].transform.position, centre) && _hits[i].TryGetComponent(out Marines.Marine marine))
                {
                    marine.Health.TakeDamage(_marineBlastDamage);
                }
            }

            if (_fires != null)
            {
                _fires.SetActive(true);
            }
            StartCoroutine(Bursts(bounds));
            SideTasks.Announce("POWER LOST! THE GENERATOR IS GONE");
            Exploded?.Invoke(this);
        }

        bool WithinReach(Collider2D box, Vector2 point, Vector2 centre)
        {
            Vector2 edge = box != null ? box.ClosestPoint(point) : centre;
            return Vector2.Distance(point, edge) <= _blastReach;
        }

        /// <summary>The flash in the middle, then a few smaller blasts across the wreck (no damage: the light, the
        /// shake and the burst sprite of a grenade).</summary>
        IEnumerator Bursts(Bounds bounds)
        {
            var pool = ProjectilePool.Instance;
            if (pool == null)
            {
                yield break;
            }
            pool.ExplodeAt(bounds.center, 0f, bounds.extents.magnitude + _blastReach * 0.5f);
            for (int i = 0; i < 4; i++)
            {
                yield return new WaitForSeconds(Random.Range(0.12f, 0.3f));
                Vector2 at = new(Random.Range(bounds.min.x, bounds.max.x), Random.Range(bounds.min.y, bounds.max.y));
                pool.ExplodeAt(at, 0f, Random.Range(1.2f, 2f));
            }
        }

        void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }
    }
}
