using UnityEngine;
using UnityEngine.UI;

namespace GraveyardShift.UI
{
    /// <summary>
    /// A marine's service stripes (veterancy) as gold chevrons in the bottom-right corner of their portrait: one to
    /// three, pixel art drawn in code at the UI's art-pixel size (<see cref="UiPixels"/>).
    /// </summary>
    public static class Chevrons
    {
        const int Max = 3;
        static readonly Sprite[] s_sprites = new Sprite[Max + 1];
        static readonly Color32 Gold = new(242, 196, 92, 255), Edge = new(40, 26, 10, 255);

        /// <summary>Puts (or replaces, or with 0 removes) the chevrons on a portrait.</summary>
        public static void AddTo(RectTransform portrait, int stripes)
        {
            var old = portrait.Find("Chevrons");
            if (old != null)
            {
                Object.Destroy(old.gameObject);
            }
            stripes = Mathf.Clamp(stripes, 0, Max);
            if (stripes == 0)
            {
                return;
            }
            var sprite = Sprite(stripes);
            var image = new GameObject("Chevrons", typeof(RectTransform)).AddComponent<Image>();
            image.transform.SetParent(portrait, false);
            image.sprite = sprite;
            image.raycastTarget = false;
            var r = image.rectTransform;
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(1f, 0f);
            r.anchoredPosition = new Vector2(UiPixels.Size, -UiPixels.Size);
            r.sizeDelta = new Vector2(sprite.texture.width, sprite.texture.height) * UiPixels.Size;
        }

        /// <summary>Chevrons stacked upward: each a 9×4 "^" with a dark outline.</summary>
        static Sprite Sprite(int stripes)
        {
            if (s_sprites[stripes] != null)
            {
                return s_sprites[stripes];
            }
            const int w = 11, step = 5;
            int h = 6 + (stripes - 1) * step;
            var texture = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[w * h];
            for (int s = 0; s < stripes; s++)
            {
                int baseY = 1 + s * step;
                // A "^": from the edges up to the middle, two pixels thick.
                for (int x = 1; x < w - 1; x++)
                {
                    int rise = Mathf.Min(x - 1, w - 2 - x) / 2;
                    for (int t = 0; t < 2; t++)
                    {
                        int y = baseY + rise + t;
                        if (y < h)
                        {
                            pixels[y * w + x] = Gold;
                        }
                    }
                }
            }
            // A dark outline around the gold, so it reads on any portrait.
            var outlined = (Color32[])pixels.Clone();
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    if (pixels[y * w + x].a > 0)
                    {
                        continue;
                    }
                    bool near = false;
                    for (int dy = -1; dy <= 1 && !near; dy++)
                    {
                        for (int dx = -1; dx <= 1 && !near; dx++)
                        {
                            int nx = x + dx, ny = y + dy;
                            near = nx >= 0 && ny >= 0 && nx < w && ny < h && pixels[ny * w + nx].a > 0;
                        }
                    }
                    if (near)
                    {
                        outlined[y * w + x] = Edge;
                    }
                }
            }
            texture.SetPixels32(outlined);
            texture.Apply();
            return s_sprites[stripes] = UnityEngine.Sprite.Create(texture, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 16f);
        }
    }
}
