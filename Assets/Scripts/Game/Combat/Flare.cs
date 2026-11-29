using System.Collections.Generic;
using GraveyardShift.Sound;
using GraveyardShift.World;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace GraveyardShift.Combat
{
    /// <summary>
    /// A thrown flare: it arcs to where the marine threw it, then burns red for <see cref="BurnSeconds"/>, lighting a
    /// wide circle (<see cref="Radius"/> cells). For the last <see cref="SputterSeconds"/> it sputters and dies. At most
    /// <see cref="MaxBurning"/> burn at once; another one puts out the oldest. The stick and its glow are drawn here.
    /// </summary>
    public class Flare : MonoBehaviour
    {
        public const float BurnSeconds = 30f, SputterSeconds = 5f, Radius = 10f, Intensity = 1.35f;
        public const int MaxBurning = 5;
        /// <summary>How far a flare can be thrown, in cells.</summary>
        public const float MaxThrow = 9f;
        const float FlightSeconds = 0.45f;
        const int PixelsPerUnit = 16;
        static readonly Color LightColour = new(1f, 0.32f, 0.24f);

        static readonly List<Flare> s_burning = new();
        static Sprite s_stick, s_glow;
        static Material s_unlit;

        Vector2 _from, _to;
        float _thrownAt, _landedAt = -1f, _outAt = -1f;
        Light2D _light;
        SpriteRenderer _stick, _glow;
        SoundLoop _hiss;
        float _seed;

        /// <summary>Flares burning now.</summary>
        public static IReadOnlyList<Flare> Burning => s_burning;

        /// <summary>How far a burning flare draws aliens that aren't after anything closer (cells).</summary>
        public const float LureRadius = 14f;

        /// <summary>
        /// The nearest flare drawing aliens at a point: landed, burning steadily (not sputtering out or put out), within
        /// <see cref="LureRadius"/>. Aliens with nothing to fight head for it (Alien.FixedUpdate).
        /// </summary>
        public static bool LureNear(Vector2 position, out Vector2 at)
        {
            at = default;
            float best = LureRadius * LureRadius;
            bool found = false;
            foreach (var flare in s_burning)
            {
                if (flare == null || flare._landedAt < 0f || flare._outAt >= 0f || Time.time - flare._landedAt >= BurnSeconds - SputterSeconds)
                {
                    continue;
                }
                float d = ((Vector2)flare.transform.position - position).sqrMagnitude;
                if (d < best)
                {
                    best = d;
                    at = flare.transform.position;
                    found = true;
                }
            }
            return found;
        }

        /// <summary>Flares thrown since the game started (the balance sim counts them per night).</summary>
        public static int Thrown { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_burning.Clear();
            Thrown = 0;
        }

        /// <summary>Whether a burning flare lights this point: AI marines and turrets standing in its circle see as on a
        /// moonlit night (<see cref="World.NightConditions.SightAt"/>).</summary>
        public static bool Lights(Vector2 point)
        {
            foreach (var flare in s_burning)
            {
                if (flare != null && flare._outAt < 0f && ((Vector2)flare.transform.position - point).sqrMagnitude <= Radius * Radius)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>Throws a flare from <paramref name="from"/> toward <paramref name="to"/> (clamped to <see cref="MaxThrow"/>).</summary>
        public static Flare Throw(Vector2 from, Vector2 to)
        {
            Thrown++;
            var go = new GameObject("Flare");
            var flare = go.AddComponent<Flare>();
            flare._from = from;
            flare._to = from + Vector2.ClampMagnitude(to - from, MaxThrow);
            flare._thrownAt = Time.time;
            flare._seed = Random.value * 100f;
            go.transform.position = from;
            flare.Build();
            GameAudio.Play(GameAudio.Library?.flareIgnite, from);
            return flare;
        }

        void Build()
        {
            s_unlit ??= MakeUnlit();
            _glow = new GameObject("Glow").AddComponent<SpriteRenderer>();
            _glow.transform.SetParent(transform, false);
            _glow.sprite = s_glow ??= GlowSprite();
            _glow.sortingOrder = 3;
            _glow.color = new Color(1f, 0.35f, 0.25f, 0.55f);
            _stick = new GameObject("Stick").AddComponent<SpriteRenderer>();
            _stick.transform.SetParent(transform, false);
            _stick.sprite = s_stick ??= StickSprite();
            _stick.sortingOrder = 12;
            if (s_unlit != null)
            {
                _glow.sharedMaterial = s_unlit;
                _stick.sharedMaterial = s_unlit;
            }
            _light = gameObject.AddComponent<Light2D>();
            _light.lightType = Light2D.LightType.Point;
            _light.color = LightColour;
            _light.pointLightInnerRadius = 0f;
            _light.pointLightOuterRadius = 2f;
            _light.intensity = 0.8f;
            // A gentle falloff, like the flashlights', so the red reaches most of the circle.
            _light.falloffIntensity = 0.35f;
            _light.shadowsEnabled = false;
        }

        static Material MakeUnlit()
        {
            var shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
            return shader != null ? new Material(shader) : null;
        }

        void Update()
        {
            if (_landedAt < 0f)
            {
                Fly();
                return;
            }
            float age = Time.time - _landedAt;
            float flicker = 0.88f + 0.12f * Mathf.PerlinNoise(_seed, Time.time * 9f);
            float strength;
            if (_outAt >= 0f)
            {
                // Put out early by a newer flare: a quick fade.
                strength = 1f - (Time.time - _outAt) / 0.6f;
            }
            else if (age < 0.4f)
            {
                strength = age / 0.4f;   // catching
            }
            else if (age < BurnSeconds - SputterSeconds)
            {
                strength = 1f;
            }
            else
            {
                // Sputtering: weaker and weaker, with dropouts.
                float t = (age - (BurnSeconds - SputterSeconds)) / SputterSeconds;
                strength = (1f - t) * (Mathf.PerlinNoise(_seed + 7f, Time.time * 14f) < 0.35f ? 0.25f : 1f);
            }
            if (strength <= 0f || age >= BurnSeconds)
            {
                Destroy(gameObject);
                return;
            }
            _light.intensity = Intensity * strength * flicker;
            _glow.color = new Color(1f, 0.35f, 0.25f, 0.55f * strength * flicker);
            _glow.transform.localScale = Vector3.one * (0.9f + 0.15f * flicker);
            if (_hiss != null)
            {
                _hiss.VolumeScale = Mathf.Clamp01(strength);
            }
        }

        /// <summary>The throw: along a low arc, spinning, a small light with it; on landing it catches.</summary>
        void Fly()
        {
            float t = Mathf.Clamp01((Time.time - _thrownAt) / FlightSeconds);
            Vector2 at = Vector2.Lerp(_from, _to, t);
            transform.position = at;
            float height = 4f * t * (1f - t);
            _stick.transform.localScale = Vector3.one * (1f + 0.6f * height);
            _stick.transform.localRotation = Quaternion.Euler(0f, 0f, t * 720f);
            if (t < 1f)
            {
                return;
            }
            _landedAt = Time.time;
            _stick.transform.localScale = Vector3.one;
            _stick.transform.localRotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
            _light.pointLightOuterRadius = Radius;
            ShadowSources.Add(_light);
            if (GameAudio.Library != null && GameAudio.Library.flareBurn != null)
            {
                _hiss = SoundLoop.Attach(gameObject, GameAudio.Library.flareBurn);
                _hiss.Playing = true;
            }
            // At most MaxBurning: the oldest goes out.
            s_burning.Add(this);
            int lit = 0;
            foreach (var flare in s_burning)
            {
                lit += flare._outAt < 0f ? 1 : 0;
            }
            for (int i = 0; i < s_burning.Count && lit > MaxBurning; i++)
            {
                if (s_burning[i]._outAt < 0f)
                {
                    s_burning[i]._outAt = Time.time;
                    lit--;
                }
            }
        }

        void OnDestroy()
        {
            s_burning.Remove(this);
            if (_light != null)
            {
                ShadowSources.Remove(_light);
            }
        }

        /// <summary>The flare stick's sprite, also the HUD's flare icon.</summary>
        public static Sprite Icon => s_stick != null ? s_stick : s_stick = StickSprite();

        /// <summary>A 6×2 flare stick: red casing, a white-hot burning end.</summary>
        static Sprite StickSprite()
        {
            var colours = new Color32[]
            {
                new(150, 24, 30, 255), new(190, 34, 38, 255), new(190, 34, 38, 255), new(214, 52, 44, 255), new(255, 196, 150, 255), new(255, 250, 236, 255),
                new(110, 18, 24, 255), new(150, 24, 30, 255), new(150, 24, 30, 255), new(190, 34, 38, 255), new(255, 150, 110, 255), new(255, 236, 214, 255),
            };
            var texture = new Texture2D(6, 2, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            texture.SetPixels32(colours);
            texture.Apply();
            var sprite = Sprite.Create(texture, new Rect(0, 0, 6, 2), new Vector2(0.5f, 0.5f), PixelsPerUnit);
            sprite.name = "flare_stick";
            return sprite;
        }

        /// <summary>A soft round glow in three steps, 14 px across, under the stick.</summary>
        static Sprite GlowSprite()
        {
            const int size = 14;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) / size * 2f - 1f, dy = (y + 0.5f) / size * 2f - 1f;
                    float q = Mathf.Sqrt(dx * dx + dy * dy);
                    byte a = q < 0.35f ? (byte)255 : q < 0.65f ? (byte)150 : q < 1f ? (byte)60 : (byte)0;
                    pixels[y * size + x] = new Color32(255, 255, 255, a);
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply();
            var sprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), PixelsPerUnit);
            sprite.name = "flare_glow";
            return sprite;
        }
    }
}
