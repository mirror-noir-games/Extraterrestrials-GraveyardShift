using System.Collections.Generic;
using GraveyardShift.World;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace GraveyardShift.Aliens
{
    /// <summary>
    /// A soft blob shadow on the ground under an alien, leaning away from the lights that reach it (flashlights within
    /// their beam, floodlights, burning barrels), always on (there's no setting). Real 2D shadows
    /// were too dark for aliens: URP sets shadow strength per light, and each alien's shadow ran to the light's edge.
    /// The blob is a lit sprite, so it only shows where there's light. Cheap enough for the browser too: a busy night 10 in Firefox ran at 112 fps with the blobs and 113 without.
    /// </summary>
    public class AlienShadow : MonoBehaviour
    {
        /// <summary>The blob's name; <see cref="Alien"/>'s tint leaves it alone.</summary>
        public const string ObjectName = "Shadow";

        /// <summary>How dark the blob is at its middle.</summary>
        const float Strength = 0.7f;
        /// <summary>How far the blob leans out from under the alien, as a fraction of its radius.</summary>
        const float Lean = 1.6f;
        const float AimInterval = 0.1f;
        const int PixelsPerUnit = 16;

        [Tooltip("The blob's radius (about the alien's body without its legs), set by the night scene builder.")]
        [SerializeField] float _radius = 0.3f;

        static readonly Dictionary<int, Sprite> s_blobs = new();

        /// <summary>Turns the blobs off for a benchmark (Dev/NightBench) to compare against; not a player setting.</summary>
        public static bool DevOff { get; set; }

        // Play mode starts without a domain reload, so last session's (destroyed) sprites must go.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => s_blobs.Clear();

        SpriteRenderer _blob;
        Vector2 _offset, _target;
        float _nextAim;

        void Awake()
        {
            var go = new GameObject(ObjectName) { layer = gameObject.layer };
            go.transform.SetParent(transform, false);
            _blob = go.AddComponent<SpriteRenderer>();
            _blob.sprite = Blob(Mathf.Max(4, Mathf.RoundToInt(_radius * 2f * PixelsPerUnit)));
            _blob.color = new Color(0f, 0f, 0f, Strength);
            // Over the ground and the splats, under every alien and marine.
            _blob.sortingOrder = 1;
        }

        void OnEnable()
        {
            _offset = _target = Vector2.zero;
            _nextAim = Time.time + Random.value * AimInterval;   // aliens don't all aim on the same frame
            _blob.enabled = !DevOff;
        }

        void LateUpdate()
        {
            if (!_blob.enabled)
            {
                return;
            }
            if (Time.time >= _nextAim)
            {
                _nextAim = Time.time + AimInterval;
                _target = Away(transform.position);
            }
            _offset = Vector2.Lerp(_offset, _target, 1f - Mathf.Exp(-12f * Time.deltaTime));
            var blob = _blob.transform;
            blob.localPosition = _offset;
            // Stretched along the way it leans; the blob's long side is its x.
            float angle = _offset.sqrMagnitude > 1e-4f ? Mathf.Atan2(_offset.y, _offset.x) * Mathf.Rad2Deg : 0f;
            blob.rotation = Quaternion.Euler(0f, 0f, angle);
        }

        /// <summary>The blob's offset: away from the lights reaching this spot, weighted by how strongly each lights it.</summary>
        Vector2 Away(Vector2 position)
        {
            Vector2 sum = Vector2.zero;
            float total = 0f;
            foreach (var light in ShadowSources.Lights)
            {
                if (light == null || !light.isActiveAndEnabled || light.intensity <= 0.01f)
                {
                    continue;
                }
                Vector2 from = (Vector2)light.transform.position;
                Vector2 d = position - from;
                float r = light.pointLightOuterRadius;
                float dist = d.magnitude;
                if (dist >= r || dist < 1e-3f)
                {
                    continue;
                }
                // A flashlight only throws a shadow inside its beam.
                if (light.pointLightOuterAngle < 359f && Vector2.Angle(light.transform.up, d) > light.pointLightOuterAngle * 0.5f)
                {
                    continue;
                }
                float w = light.intensity * (1f - dist / r);
                sum += d / dist * w;
                total += w;
            }
            if (total <= 0f)
            {
                return Vector2.zero;
            }
            // Leans further the more one side's light outweighs the others.
            return sum / total * (_radius * Lean);
        }

        /// <summary>A pixel-art oval blob, darker in the middle in three steps, wider than tall.</summary>
        static Sprite Blob(int size)
        {
            if (s_blobs.TryGetValue(size, out var cached) && cached != null)
            {
                return cached;
            }
            int w = Mathf.RoundToInt(size * 1.3f), h = size;
            var texture = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float dx = (x + 0.5f) / w * 2f - 1f, dy = (y + 0.5f) / h * 2f - 1f;
                    float q = Mathf.Sqrt(dx * dx + dy * dy);
                    byte a = q < 0.55f ? (byte)255 : q < 0.8f ? (byte)170 : q < 1f ? (byte)90 : (byte)0;
                    pixels[y * w + x] = new Color32(255, 255, 255, a);
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply();
            var sprite = Sprite.Create(texture, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), PixelsPerUnit);
            sprite.name = $"alien_shadow_{size}";
            s_blobs[size] = sprite;
            return sprite;
        }
    }
}
