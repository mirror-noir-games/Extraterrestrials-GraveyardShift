using UnityEngine;
using UnityEngine.UI;

namespace GraveyardShift.UI
{
    /// <summary>
    /// The red flash at the screen edges when a player's marine is hurt, strongest on the side the hit came from
    /// (<see cref="Feedback.HurtFlash"/>). One per player; in split screen each covers its player's half.
    /// </summary>
    public class HurtFlash : MonoBehaviour
    {
        static Sprite s_gradient;

        int _player;
        RectTransform _root;
        // Left, right, bottom, top.
        readonly Image[] _edges = new Image[4];
        static readonly Vector2[] Normals = { Vector2.left, Vector2.right, Vector2.down, Vector2.up };

        public static HurtFlash Create(Transform parent, int player)
        {
            var go = new GameObject($"Hurt Flash P{player + 1}", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            go.transform.SetAsFirstSibling();
            var flash = go.AddComponent<HurtFlash>();
            flash._player = player;
            flash._root = (RectTransform)go.transform;
            flash.Cover(0f, 1f);
            for (int i = 0; i < 4; i++)
            {
                var edge = new GameObject("Edge", typeof(RectTransform)).AddComponent<Image>();
                edge.transform.SetParent(go.transform, false);
                bool vertical = i < 2;
                edge.sprite = Gradient(vertical);
                edge.raycastTarget = false;
                edge.color = Color.clear;
                var r = edge.rectTransform;
                // A strip along each edge, the fade mirrored so it's opaque at the screen edge.
                r.anchorMin = i switch { 1 => new Vector2(1f, 0f), 3 => new Vector2(0f, 1f), _ => Vector2.zero };
                r.anchorMax = i switch { 0 => new Vector2(0f, 1f), 2 => new Vector2(1f, 0f), _ => Vector2.one };
                r.pivot = i switch { 0 => new Vector2(0f, 0.5f), 1 => new Vector2(1f, 0.5f), 2 => new Vector2(0.5f, 0f), _ => new Vector2(0.5f, 1f) };
                r.sizeDelta = vertical ? new Vector2(Depth, 0f) : new Vector2(0f, Depth);
                r.anchoredPosition = Vector2.zero;
                r.localScale = i switch { 1 => new Vector3(-1f, 1f, 1f), 3 => new Vector3(1f, -1f, 1f), _ => Vector3.one };
                flash._edges[i] = edge;
            }
            return flash;
        }

        const float Depth = 220f;

        /// <summary>Places the flash over a horizontal slice of the screen (0-1), e.g. one player's half.</summary>
        public void Cover(float xMin, float xMax)
        {
            _root.anchorMin = new Vector2(xMin, 0f);
            _root.anchorMax = new Vector2(xMax, 1f);
            _root.offsetMin = _root.offsetMax = Vector2.zero;
        }

        void LateUpdate()
        {
            float strength = Feedback.HurtFlash(_player, out var from);
            for (int i = 0; i < 4; i++)
            {
                float side = from == Vector2.zero ? 0.6f : Mathf.Clamp01(Vector2.Dot(from, Normals[i]) * 1.2f) + 0.12f;
                _edges[i].color = new Color(0.75f, 0.04f, 0.03f, Mathf.Clamp01(strength * side) * 0.8f);
            }
        }

        static Sprite s_gradientV;

        /// <summary>A strip that fades from opaque at its left (or bottom) to clear.</summary>
        static Sprite Gradient(bool alongX)
        {
            ref Sprite cached = ref alongX ? ref s_gradient : ref s_gradientV;
            if (cached != null)
            {
                return cached;
            }
            const int length = 32;
            int w = alongX ? length : 1, h = alongX ? 1 : length;
            var texture = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            for (int i = 0; i < length; i++)
            {
                float t = 1f - i / (length - 1f);
                texture.SetPixel(alongX ? i : 0, alongX ? 0 : i, new Color(1f, 1f, 1f, t * t));
            }
            texture.Apply();
            cached = Sprite.Create(texture, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
            return cached;
        }
    }
}
