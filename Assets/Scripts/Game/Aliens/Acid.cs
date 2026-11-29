using System.Collections.Generic;
using GraveyardShift.Combat;
using GraveyardShift.Marines;
using GraveyardShift.Sound;
using GraveyardShift.World;
using UnityEngine;

namespace GraveyardShift.Aliens
{
    /// <summary>
    /// The Spitters' acid: slow globs flying straight at where a marine was, splashing on the first marine, wall or
    /// building they hit (or at the end of their flight), and the puddles they leave, which hurt marines standing in
    /// them for a few seconds. Created when the first glob is spat; needs nothing in the scene.
    /// </summary>
    public class Acid : MonoBehaviour
    {
        class Glob
        {
            public SpriteRenderer renderer;
            public Vector2 position, direction;
            public float speed, remaining, damage;
            public AlienData data;
        }

        class Puddle
        {
            public SpriteRenderer renderer;
            public Vector2 position;
            public float radius, until, damagePerSecond, started, seconds;
        }

        const float GlobRadius = 0.2f;

        static Acid s_instance;
        readonly List<Glob> _globs = new();
        readonly List<Puddle> _puddles = new();
        readonly Collider2D[] _hits = new Collider2D[8];
        readonly RaycastHit2D[] _cast = new RaycastHit2D[8];
        int _hitMask;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => s_instance = null;

        static Acid Instance
        {
            get
            {
                if (s_instance == null)
                {
                    s_instance = new GameObject("Acid").AddComponent<Acid>();
                }
                return s_instance;
            }
        }

        void Awake()
        {
            _hitMask = (1 << GameLayers.Marines) | (1 << GameLayers.Walls) | (1 << GameLayers.Structures);
        }

        void OnDestroy()
        {
            if (s_instance == this)
            {
                s_instance = null;
            }
        }

        /// <summary>A glob in flight, closing on this marine (the AI rolls out of the way).</summary>
        public static bool Incoming(Vector2 at, float within, out Vector2 direction)
        {
            direction = default;
            if (s_instance == null)
            {
                return false;
            }
            foreach (var glob in s_instance._globs)
            {
                Vector2 to = at - glob.position;
                // Coming this way and on a course that hits (within about a body's width of its line).
                float across = Mathf.Abs(to.x * glob.direction.y - to.y * glob.direction.x);
                if (to.sqrMagnitude < within * within && Vector2.Dot(to, glob.direction) > 0f && across < 0.9f)
                {
                    direction = glob.direction;
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Which way to step to get out of (or stay clear of) the acid near this point: away from each puddle within its
        /// radius plus the margin, stronger the deeper in. Zero when no puddle is that close.
        /// </summary>
        public static Vector2 PuddlePush(Vector2 at, float margin)
        {
            Vector2 push = Vector2.zero;
            if (s_instance == null)
            {
                return push;
            }
            foreach (var puddle in s_instance._puddles)
            {
                Vector2 away = at - puddle.position;
                float reach = puddle.radius + margin, distance = away.magnitude;
                if (distance < reach)
                {
                    push += (distance > 0.01f ? away / distance : Vector2.right) * (1f - distance / reach + 0.3f);
                }
            }
            return push;
        }

        /// <summary>A puddle of acid covers this point (the AI steps out of it).</summary>
        public static bool InPuddle(Vector2 at)
        {
            if (s_instance == null)
            {
                return false;
            }
            foreach (var puddle in s_instance._puddles)
            {
                if ((at - puddle.position).sqrMagnitude < puddle.radius * puddle.radius)
                {
                    return true;
                }
            }
            return false;
        }

        public static void Spit(AlienData data, Vector2 from, Vector2 to)
        {
            var self = Instance;
            Vector2 toTarget = to - from;
            float distance = Mathf.Max(0.5f, toTarget.magnitude);
            var renderer = self.MakeRenderer("Glob", data.globSprite, 20);
            renderer.transform.position = from;
            // Flies a little past the marine's spot, so a marine who stays put is hit and one who moves is missed.
            self._globs.Add(new Glob
            {
                renderer = renderer, position = from, direction = toTarget / distance, speed = data.specialSpeed,
                remaining = distance + 1f, damage = data.specialDamage * Alien.DamageScale, data = data,
            });
        }

        SpriteRenderer MakeRenderer(string name, Sprite sprite, int order)
        {
            var renderer = new GameObject(name).AddComponent<SpriteRenderer>();
            renderer.transform.SetParent(transform);
            renderer.sprite = sprite;
            renderer.sortingOrder = order;
            var pool = ProjectilePool.Instance;
            if (pool != null && pool.EffectMaterial != null)
            {
                renderer.sharedMaterial = pool.EffectMaterial;
            }
            return renderer;
        }

        void Update()
        {
            var night = NightController.Instance;
            if (night != null && night.Current == NightController.State.Paused)
            {
                return; // globs and puddles wait out the pause
            }
            bool active = night != null && night.IsCombatActive;
            for (int i = _globs.Count - 1; i >= 0; i--)
            {
                var g = _globs[i];
                float step = Mathf.Min(g.speed * Time.deltaTime, g.remaining);
                int count = Physics2D.CircleCast(g.position, GlobRadius, g.direction, new ContactFilter2D { useLayerMask = true, layerMask = _hitMask }, _cast, step);
                bool splashed = false;
                for (int h = 0; h < count && !splashed; h++)
                {
                    var hit = _cast[h];
                    if (hit.collider.gameObject.layer == GameLayers.Structures && !GameLayers.StopsProjectiles(hit.collider))
                    {
                        continue; // flies over turrets and the fence, like bullets
                    }
                    if (hit.collider.TryGetComponent(out Marine marine))
                    {
                        marine.Health.TakeDamage(g.damage);
                    }
                    g.position = hit.centroid;
                    splashed = true;
                }
                if (!splashed)
                {
                    g.position += g.direction * step;
                    g.remaining -= step;
                    splashed = g.remaining <= 0f;
                }
                g.renderer.transform.position = g.position;
                g.renderer.transform.Rotate(0f, 0f, 540f * Time.deltaTime);
                if (splashed || !active)
                {
                    if (splashed)
                    {
                        Splash(g);
                    }
                    Destroy(g.renderer.gameObject);
                    _globs.RemoveAt(i);
                }
            }

            for (int i = _puddles.Count - 1; i >= 0; i--)
            {
                var p = _puddles[i];
                if (Time.time >= p.until || !active)
                {
                    Destroy(p.renderer.gameObject);
                    _puddles.RemoveAt(i);
                    continue;
                }
                float age = (Time.time - p.started) / p.seconds;
                float grow = Mathf.Min(1f, age * 8f);
                p.renderer.transform.localScale = Vector3.one * p.radius * 2f * Mathf.Lerp(0.4f, 1f, grow) / SpriteSize(p.renderer.sprite);
                var c = p.renderer.color;
                c.a = age < 0.75f ? 0.9f : Mathf.Lerp(0.9f, 0f, (age - 0.75f) / 0.25f);
                p.renderer.color = c;
                int n = Physics2D.OverlapCircle(p.position, p.radius, new ContactFilter2D { useLayerMask = true, layerMask = 1 << GameLayers.Marines }, _hits);
                for (int h = 0; h < n; h++)
                {
                    if (_hits[h].TryGetComponent(out Marine marine))
                    {
                        marine.Health.TakeDamage(p.damagePerSecond * Alien.DamageScale * Time.deltaTime);
                    }
                }
            }
        }

        static float SpriteSize(Sprite sprite) => sprite != null ? Mathf.Max(0.01f, sprite.bounds.size.x) : 1f;

        void Splash(Glob g)
        {
            GameAudio.Play(g.data.splashSound, g.position, NightConditions.AlienVolume);
            var renderer = MakeRenderer("Acid Puddle", g.data.puddleSprite, -85);
            renderer.transform.position = g.position;
            renderer.transform.rotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
            _puddles.Add(new Puddle
            {
                renderer = renderer, position = g.position, radius = g.data.puddleRadius, started = Time.time,
                seconds = g.data.puddleSeconds, until = Time.time + g.data.puddleSeconds, damagePerSecond = g.data.puddleDamagePerSecond,
            });
        }
    }
}
