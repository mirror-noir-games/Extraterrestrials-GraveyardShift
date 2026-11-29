using System.Collections.Generic;
using GraveyardShift.Sound;
using UnityEngine;
using UnityEngine.Pool;
using UnityEngine.Rendering.Universal;

namespace GraveyardShift.Combat
{
    /// <summary>
    /// Moves all bullets, pellets and flame puffs. Each one sweeps a small circle along the distance it travels per
    /// frame, so fast projectiles can't skip through thin aliens or walls, and near misses still count. Also flies
    /// and detonates grenades.
    /// </summary>
    public class ProjectilePool : MonoBehaviour
    {
        [SerializeField] SpriteRenderer _bulletPrefab;
        [Tooltip("Radius of a bullet's hitbox, in world units (1 = 16 px).")]
        [SerializeField] float _hitRadius = 0.15f;
        [SerializeField] Sprite _grenadeSprite;
        [SerializeField] Sprite _explosionSprite;
        [SerializeField] float _grenadeFlightTime = 0.45f;

        class Bullet
        {
            public SpriteRenderer renderer;
            public Vector2 position, direction;
            public float speed, range, remainingRange, damage, knockback;
            /// <summary>The weapon that sets hit aliens burning (Burning special), or null.</summary>
            public WeaponData burn;
            public int pierceLeft;
            /// <summary>Who fired it (a marine's weapon, a turret), for aliens that turn on whoever hurts them.</summary>
            public Transform source;
            public float startScale, endScale;
            public bool fadeOut;
            public readonly List<Collider2D> alreadyHit = new();
        }

        class Grenade
        {
            public SpriteRenderer renderer;
            public Vector2 from, to;
            public float startTime, damage, radius;
            public Transform source;
            public bool landed;
        }

        class Blast
        {
            public SpriteRenderer renderer;
            public Light2D light;
            public float startTime, radius;
        }

        const float BlastDuration = 0.3f;

        public static ProjectilePool Instance { get; private set; }

        /// <summary>The unlit material bullets use, for other glowing effects (acid).</summary>
        public Material EffectMaterial => _bulletPrefab != null ? _bulletPrefab.sharedMaterial : null;

        ObjectPool<Bullet> _pool;
        Sprite _defaultSprite;
        readonly List<Bullet> _active = new();
        readonly List<Grenade> _grenades = new();
        readonly List<Blast> _blasts = new();
        readonly Collider2D[] _blastHits = new Collider2D[64];
        readonly RaycastHit2D[] _castHits = new RaycastHit2D[16];
        ContactFilter2D _projectileFilter;
        ContactFilter2D _alienFilter;

        void Awake()
        {
            Instance = this;
            _defaultSprite = _bulletPrefab.sprite;
            _alienFilter = new ContactFilter2D { useLayerMask = true, layerMask = GameLayers.AlienMask };
            _projectileFilter = new ContactFilter2D { useLayerMask = true, layerMask = GameLayers.ProjectileHitMask };
            _pool = new ObjectPool<Bullet>(
                () => new Bullet { renderer = Instantiate(_bulletPrefab, transform) },
                b => b.renderer.gameObject.SetActive(true),
                b => b.renderer.gameObject.SetActive(false),
                b => Destroy(b.renderer.gameObject),
                defaultCapacity: 64, maxSize: 1024);
        }

        void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        /// <summary>Fires a projectile. <paramref name="style"/> (optional) supplies pierce, swelling and fading.</summary>
        public void Fire(Vector2 origin, Vector2 direction, float speed, float range, float damage, Sprite sprite = null, float knockback = 0f,
            WeaponData style = null, int extraPierce = 0, bool burning = false, Transform source = null)
        {
            var bullet = _pool.Get();
            bullet.source = source;
            bullet.position = origin;
            bullet.direction = direction;
            bullet.speed = speed;
            bullet.range = range;
            bullet.remainingRange = range;
            bullet.damage = damage;
            bullet.knockback = knockback;
            bullet.pierceLeft = (style != null ? style.pierce : 0) + extraPierce;
            bullet.burn = burning ? style : null;
            bullet.startScale = style != null ? style.startScale : 1f;
            bullet.endScale = style != null ? style.endScale : 1f;
            bullet.fadeOut = style != null && style.fadeOut;
            bullet.alreadyHit.Clear();
            bullet.renderer.sprite = sprite != null ? sprite : _defaultSprite;
            bullet.renderer.color = Color.white;
            bullet.renderer.transform.localScale = Vector3.one * bullet.startScale;
            bullet.renderer.transform.SetPositionAndRotation(origin, Quaternion.FromToRotation(Vector3.right, direction));
            _active.Add(bullet);
        }

        /// <summary>A rifle grenade was launched, for the radio voices.</summary>
        public static event System.Action GrenadeLaunched;

        public void LaunchGrenade(Vector2 from, Vector2 to, float damage, float radius, Transform source = null)
        {
            GrenadeLaunched?.Invoke();
            var renderer = new GameObject("Grenade").AddComponent<SpriteRenderer>();
            renderer.transform.SetParent(transform);
            renderer.sprite = _grenadeSprite;
            renderer.sharedMaterial = _bulletPrefab.sharedMaterial;
            renderer.sortingOrder = 20;
            _grenades.Add(new Grenade { renderer = renderer, from = from, to = to, startTime = Time.time, damage = damage, radius = radius, source = source });
        }

        void Update()
        {
            UpdateBullets();
            UpdateGrenades();
            UpdateBlasts();
        }

        void UpdateBullets()
        {
            for (int i = _active.Count - 1; i >= 0; i--)
            {
                var b = _active[i];
                float step = Mathf.Min(b.speed * Time.deltaTime, b.remainingRange);
                if (Sweep(b, step))
                {
                    Release(i);
                    continue;
                }

                b.position += b.direction * step;
                b.remainingRange -= step;
                b.renderer.transform.position = b.position;
                if (b.startScale != b.endScale || b.fadeOut)
                {
                    float t = 1f - b.remainingRange / b.range;
                    b.renderer.transform.localScale = Vector3.one * Mathf.Lerp(b.startScale, b.endScale, t);
                    if (b.fadeOut)
                    {
                        // Flames go from yellow-white to deep red as they burn out.
                        b.renderer.color = new Color(1f, Mathf.Lerp(1f, 0.35f, t), Mathf.Lerp(1f, 0.2f, t), 1f - t * t);
                    }
                }
                if (b.remainingRange <= 0f)
                {
                    Release(i);
                }
            }
        }

        /// <summary>
        /// Moves a projectile's hit circle along this frame's step. Damages aliens it hasn't hit yet; stops at walls
        /// or when out of pierce. Returns true when the projectile is spent.
        /// </summary>
        bool Sweep(Bullet b, float step)
        {
            int count = Physics2D.CircleCast(b.position, _hitRadius, b.direction, _projectileFilter, _castHits, step);
            // Hits come back nearest first.
            for (int h = 0; h < count; h++)
            {
                var hit = _castHits[h];
                if (b.alreadyHit.Contains(hit.collider))
                {
                    continue;
                }
                if (hit.collider.gameObject.layer == GameLayers.Structures)
                {
                    // Our own structures: the shelter and generator stop the shot unharmed, turrets let it pass.
                    if (GameLayers.StopsProjectiles(hit.collider))
                    {
                        HitSound(b, GameAudio.Library?.hitWall, hit.point);
                        return true;
                    }
                    b.alreadyHit.Add(hit.collider);
                    continue;
                }
                if (!hit.collider.TryGetComponent(out Health health))
                {
                    HitSound(b, GameAudio.Library?.hitWall, hit.point);
                    return true; // a wall
                }
                health.TakeDamage(b.damage);
                HitSound(b, GameAudio.Library?.hitAlien, hit.point);
                if (!health.IsDead && hit.collider.TryGetComponent(out Aliens.Alien hurt))
                {
                    hurt.PlayHurt();
                }
                if (b.source != null && hit.collider.TryGetComponent(out Aliens.Alien shot))
                {
                    shot.HitBy(b.source, b.damage);
                }
                if (b.knockback > 0f && hit.rigidbody != null)
                {
                    hit.rigidbody.AddForce(b.direction * b.knockback, ForceMode2D.Impulse);
                }
                if (b.burn != null && hit.collider.TryGetComponent(out Aliens.Alien alien))
                {
                    alien.Ignite(b.burn.burnDamagePerSecond, b.burn.burnSeconds);
                }
                b.alreadyHit.Add(hit.collider);
                if (b.pierceLeft-- <= 0)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>A bullet's impact sound (flames make none: the flamethrower has its own loop).</summary>
        static void HitSound(Bullet b, SoundEffect effect, Vector2 at)
        {
            if (b.burn == null && !b.fadeOut)
            {
                GameAudio.Play(effect, at);
            }
        }

        void UpdateGrenades()
        {
            for (int i = _grenades.Count - 1; i >= 0; i--)
            {
                var g = _grenades[i];
                float t = (Time.time - g.startTime) / _grenadeFlightTime;
                if (t >= 0.8f && !g.landed)
                {
                    g.landed = true;
                    GameAudio.Play(GameAudio.Library?.grenadeBounce, g.to);
                }
                if (t < 1f)
                {
                    // A little arc so it reads as a lob, not a bullet.
                    g.renderer.transform.position = Vector2.Lerp(g.from, g.to, t) + Vector2.up * Mathf.Sin(t * Mathf.PI) * 0.8f;
                    continue;
                }
                Explode(g.to, g.damage, g.radius, g.source);
                Destroy(g.renderer.gameObject);
                _grenades.RemoveAt(i);
            }
        }

        /// <summary>Raised for every explosion: where and how big (burrows in it collapse).</summary>
        public static event System.Action<Vector2, float> Exploded;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetExploded()
        {
            Exploded = null;
            GrenadeLaunched = null;
        }

        /// <summary>An explosion at a point, like a grenade's (dev scenes).</summary>
        public void ExplodeAt(Vector2 at, float damage, float radius) => Explode(at, damage, radius);

        /// <summary>Share of a blast's damage that the colony's own buildings take (shelter, generator, turrets, the
        /// story's mast; not the fence): a grenade thrown at aliens on a building hurts it too.</summary>
        public const float BuildingDamageShare = 0.2f;

        static readonly List<World.Structure> s_blastStructures = new();

        /// <summary>Whether a blast here would reach one of the colony's buildings (the AI holds its grenades then).</summary>
        public static bool HitsBuilding(Vector2 at, float radius)
        {
            foreach (var structure in World.Structure.All)
            {
                if (!structure.IsFence && !structure.Health.IsDead && Vector2.Distance(structure.ClosestPoint(at), at) <= radius)
                {
                    return true;
                }
            }
            return false;
        }

        void Explode(Vector2 at, float damage, float radius, Transform source = null)
        {
            Exploded?.Invoke(at, radius);
            GameAudio.Play(GameAudio.Library?.explosion, at);
            int count = Physics2D.OverlapCircle(at, radius, _alienFilter, _blastHits);
            for (int i = 0; i < count; i++)
            {
                if (_blastHits[i].TryGetComponent(out Health health))
                {
                    // Full damage in the middle, half at the edge.
                    float falloff = 1f - 0.5f * Vector2.Distance(at, _blastHits[i].transform.position) / radius;
                    health.TakeDamage(damage * falloff);
                    if (source != null && _blastHits[i].TryGetComponent(out Aliens.Alien hitAlien))
                    {
                        hitAlien.HitBy(source, damage * falloff);
                    }
                }
            }
            if (damage > 0f)
            {
                // The colony's buildings in reach take a share, by the distance to their nearest edge. A copy: a
                // building that falls leaves the list.
                s_blastStructures.Clear();
                s_blastStructures.AddRange(World.Structure.All);
                foreach (var structure in s_blastStructures)
                {
                    if (structure == null || structure.IsFence || structure.Health.IsDead)
                    {
                        continue;
                    }
                    float distance = Vector2.Distance(structure.ClosestPoint(at), at);
                    if (distance <= radius)
                    {
                        structure.Health.TakeDamage(damage * BuildingDamageShare * (1f - 0.5f * distance / radius));
                    }
                }
            }

            var renderer = new GameObject("Blast").AddComponent<SpriteRenderer>();
            renderer.transform.SetParent(transform);
            renderer.transform.position = at;
            renderer.sprite = _explosionSprite;
            renderer.sharedMaterial = _bulletPrefab.sharedMaterial;
            renderer.sortingOrder = 25;
            var light = renderer.gameObject.AddComponent<Light2D>();
            light.shadowsEnabled = false;
            light.lightType = Light2D.LightType.Point;
            light.pointLightOuterRadius = radius * 2.5f;
            light.color = new Color(1f, 0.7f, 0.35f);
            _blasts.Add(new Blast { renderer = renderer, light = light, startTime = Time.time, radius = radius });
        }

        void UpdateBlasts()
        {
            for (int i = _blasts.Count - 1; i >= 0; i--)
            {
                var b = _blasts[i];
                float t = (Time.time - b.startTime) / BlastDuration;
                if (t >= 1f)
                {
                    Destroy(b.renderer.gameObject);
                    _blasts.RemoveAt(i);
                    continue;
                }
                float size = b.radius * 2f / 3f * Mathf.Lerp(0.6f, 1.1f, t);
                b.renderer.transform.localScale = new Vector3(size, size, 1f);
                b.renderer.color = new Color(1f, 1f, 1f, 1f - t);
                b.light.intensity = 2f * (1f - t);
            }
        }

        void Release(int index)
        {
            var b = _active[index];
            _active[index] = _active[_active.Count - 1];
            _active.RemoveAt(_active.Count - 1);
            _pool.Release(b);
        }
    }
}
