using UnityEngine;

namespace GraveyardShift.World
{
    /// <summary>
    /// Ground splats from dead aliens. Reuses a fixed number of sprites, so the oldest disappear first. A fresh splat
    /// glows in the dark for <see cref="GlowSeconds"/> (an unlit copy over it that fades out), at most
    /// <see cref="GlowCapacity"/> at once.
    /// </summary>
    public class DecalPool : MonoBehaviour
    {
        [SerializeField] SpriteRenderer _decalPrefab;
        [SerializeField] int _capacity = 200;
        [Tooltip("Splat sprites to pick from at random; empty keeps the prefab's sprite.")]
        [SerializeField] Sprite[] _variants;

        public static DecalPool Instance { get; private set; }

        SpriteRenderer[] _decals;
        int _next;

        public const float GlowSeconds = 10f;
        public const int GlowCapacity = 32;
        /// <summary>How strongly a fresh splat glows (its alpha), fading to nothing.</summary>
        const float GlowStart = 0.85f;
        readonly SpriteRenderer[] _glows = new SpriteRenderer[GlowCapacity];
        readonly float[] _glowAt = new float[GlowCapacity];
        int _nextGlow;
        Material _unlit;

        void Awake()
        {
            Instance = this;
            _decals = new SpriteRenderer[_capacity];
        }

        void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        public void Splat(Vector2 position)
        {
            if (_decals[_next] == null)
            {
                _decals[_next] = Instantiate(_decalPrefab, transform);
            }
            var decal = _decals[_next];
            decal.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, 0f, Random.Range(0, 4) * 90f));
            decal.flipX = Random.value < 0.5f;
            if (_variants != null && _variants.Length > 0)
            {
                decal.sprite = _variants[Random.Range(0, _variants.Length)];
            }
            decal.gameObject.SetActive(true);
            _next = (_next + 1) % _capacity;
            Glow(decal);
        }

        /// <summary>An unlit copy over the splat, so the fresh blood glows in the dark, then fades.</summary>
        void Glow(SpriteRenderer decal)
        {
            if (_unlit == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
                if (shader == null)
                {
                    return;
                }
                _unlit = new Material(shader);
            }
            var glow = _glows[_nextGlow];
            if (glow == null)
            {
                glow = _glows[_nextGlow] = new GameObject("Splat Glow").AddComponent<SpriteRenderer>();
                glow.transform.SetParent(transform, false);
                glow.sharedMaterial = _unlit;
            }
            glow.sprite = decal.sprite;
            glow.flipX = decal.flipX;
            glow.sortingOrder = decal.sortingOrder + 1;
            glow.transform.SetPositionAndRotation(decal.transform.position, decal.transform.rotation);
            glow.transform.localScale = decal.transform.lossyScale;
            glow.color = new Color(1f, 1f, 1f, GlowStart);
            glow.gameObject.SetActive(true);
            _glowAt[_nextGlow] = Time.time;
            _nextGlow = (_nextGlow + 1) % GlowCapacity;
        }

        void Update()
        {
            for (int i = 0; i < GlowCapacity; i++)
            {
                var glow = _glows[i];
                if (glow == null || !glow.gameObject.activeSelf)
                {
                    continue;
                }
                float t = (Time.time - _glowAt[i]) / GlowSeconds;
                if (t >= 1f)
                {
                    glow.gameObject.SetActive(false);
                    continue;
                }
                // Bright at first, then a long dim tail.
                glow.color = new Color(1f, 1f, 1f, GlowStart * (1f - t) * (1f - t));
            }
        }
    }
}
