using System.Collections.Generic;
using GraveyardShift.Aliens;
using GraveyardShift.Sound;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace GraveyardShift.Combat
{
    /// <summary>
    /// The flamethrower's fire line (upgrade II): a strip of burning fuel sprayed along the ground from the muzzle, up
    /// to a wall, that sets alight every alien crossing it for a few seconds, to hold a gate or a lane. It doesn't hurt
    /// marines. Created when the first line is sprayed; needs nothing in the scene.
    /// </summary>
    public class FireLine : MonoBehaviour
    {
        /// <summary>Spacing between the flames along the line, in cells.</summary>
        const float Step = 0.5f;
        const float HitRadius = 0.5f;
        const float TickSeconds = 0.2f;
        const float FadeSeconds = 1f;

        class Line
        {
            public readonly List<SpriteRenderer> flames = new();
            public readonly List<Vector2> points = new();
            public Light2D light;
            public SoundLoop crackle;
            public GameObject root;
            public float started, seconds, burn, burnSeconds;
            public Transform source;
        }

        static FireLine s_instance;
        static readonly int s_blockMask = (1 << GameLayers.Walls) | (1 << GameLayers.Structures);

        readonly List<Line> _lines = new();
        readonly Collider2D[] _hits = new Collider2D[32];
        ContactFilter2D _alienFilter;
        float _nextTick;

        /// <summary>Sprays a fire line from a point along a direction, with the weapon's settings.</summary>
        public static void Spray(Vector2 from, Vector2 direction, WeaponData data, Transform source)
        {
            if (s_instance == null)
            {
                s_instance = new GameObject("Fire Lines").AddComponent<FireLine>();
                s_instance._alienFilter = new ContactFilter2D { useLayerMask = true, layerMask = GameLayers.AlienMask, useTriggers = true };
            }
            s_instance.Add(from, direction, data, source);
        }

        void Add(Vector2 from, Vector2 direction, WeaponData data, Transform source)
        {
            float length = data.fireLineLength;
            var wall = Physics2D.Raycast(from, direction, length, s_blockMask);
            if (wall.collider != null)
            {
                length = Mathf.Max(Step, wall.distance - 0.2f);
            }
            var line = new Line
            {
                root = new GameObject("Fire Line"), started = Time.time, seconds = data.fireLineSeconds,
                burn = data.fireLineBurn, burnSeconds = data.burnSeconds, source = source,
            };
            line.root.transform.SetParent(transform);
            Vector2 middle = from + direction * (length * 0.5f);
            line.root.transform.position = middle;
            var pool = ProjectilePool.Instance;
            for (float d = Step * 0.5f; d <= length; d += Step)
            {
                Vector2 point = from + direction * d + Random.insideUnitCircle * 0.12f;
                line.points.Add(point);
                var flame = new GameObject("Flame").AddComponent<SpriteRenderer>();
                flame.transform.SetParent(line.root.transform);
                flame.transform.position = point;
                flame.sprite = data.projectileSprite;
                flame.sortingOrder = -80;
                if (pool != null && pool.EffectMaterial != null)
                {
                    flame.sharedMaterial = pool.EffectMaterial;
                }
                line.flames.Add(flame);
            }
            line.light = line.root.AddComponent<Light2D>();
            line.light.shadowsEnabled = false;
            line.light.lightType = Light2D.LightType.Point;
            line.light.pointLightOuterRadius = length * 0.5f + 2f;
            line.light.pointLightInnerRadius = 0f;
            line.light.color = new Color(1f, 0.6f, 0.25f);
            line.light.intensity = 0f;
            if (GameAudio.Library != null && GameAudio.Library.fire != null)
            {
                line.root.AddComponent<AudioSource>();
                line.crackle = SoundLoop.Attach(line.root, GameAudio.Library.fire);
                line.crackle.Playing = true;
            }
            GameAudio.Play(GameAudio.Library?.fireLine, from);
            _lines.Add(line);
        }

        void Update()
        {
            bool tick = Time.time >= _nextTick;
            if (tick)
            {
                _nextTick = Time.time + TickSeconds;
            }
            for (int i = _lines.Count - 1; i >= 0; i--)
            {
                var line = _lines[i];
                float age = Time.time - line.started;
                if (age >= line.seconds)
                {
                    Destroy(line.root);
                    _lines.RemoveAt(i);
                    continue;
                }
                // Catches quickly along the line, burns, and dies down over the last second.
                float grow = Mathf.Clamp01(age / 0.25f);
                float fade = Mathf.Clamp01((line.seconds - age) / FadeSeconds);
                for (int f = 0; f < line.flames.Count; f++)
                {
                    float lit = Mathf.Clamp01(grow * line.flames.Count - f);
                    float flicker = 0.8f + 0.25f * Mathf.Sin(Time.time * 17f + f * 2.3f);
                    float size = 0.75f * lit * fade * flicker;
                    line.flames[f].transform.localScale = new Vector3(size, size, 1f);
                    line.flames[f].color = new Color(1f, 1f, 1f, 0.9f * fade);
                }
                line.light.intensity = 1.1f * grow * fade * (0.85f + 0.15f * Mathf.Sin(Time.time * 11f));
                if (line.crackle != null)
                {
                    line.crackle.VolumeScale = fade;
                }
                if (tick && grow > 0.5f)
                {
                    Burn(line);
                }
            }
        }

        void Burn(Line line)
        {
            foreach (var point in line.points)
            {
                int count = Physics2D.OverlapCircle(point, HitRadius, _alienFilter, _hits);
                for (int k = 0; k < count; k++)
                {
                    var alien = _hits[k].GetComponentInParent<Alien>();
                    if (alien != null && !alien.Health.IsDead && !alien.IsDigging)
                    {
                        alien.Ignite(line.burn, line.burnSeconds);
                        if (line.source != null)
                        {
                            alien.HitBy(line.source, line.burn * TickSeconds);
                        }
                    }
                }
            }
        }
    }
}
