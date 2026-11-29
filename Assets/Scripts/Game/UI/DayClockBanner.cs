using UnityEngine;
using UnityEngine.UI;

namespace GraveyardShift.UI
{
    /// <summary>
    /// The day-shift clock on Hard: a banner under the map with hazard stripes at both ends and "NIGHT FALLS IN 1:23" in
    /// the middle. In the last <see cref="UrgentSeconds"/> seconds the time and the stripes turn red, the time blinks and
    /// the stripes start to move. Placed by <see cref="DayMapView"/> in the strip between the map's frame and the bottom
    /// of the picture.
    /// </summary>
    public class DayClockBanner : MonoBehaviour
    {
        public const int UrgentSeconds = 15;

        static readonly Color Amber = new(0.95f, 0.64f, 0.23f);
        static readonly Color Warn = new(0.95f, 0.4f, 0.32f);
        static readonly Color Edge = new(0.23f, 0.27f, 0.35f);
        static readonly Color Fill = new(0.027f, 0.04f, 0.063f);

        /// <summary>The banner's height in reference units when the strip has room for it (it shrinks to fit otherwise).</summary>
        public const float Height = 88f;
        const float Border = 2f * UiPixels.Size;
        const float HazardWidth = 120f;
        /// <summary>One stripe period in art pixels (half amber, half dark), the size of the stripe texture.</summary>
        const int StripePeriod = 14;

        RectTransform _rect;
        Text _label, _time;
        RawImage[] _hazards;
        static Texture2D _stripes;

        public static DayClockBanner Create(Transform parent)
        {
            var edge = new GameObject("Day Clock", typeof(RectTransform)).AddComponent<Image>();
            edge.transform.SetParent(parent, false);
            edge.color = Edge;
            edge.raycastTarget = false;
            var banner = edge.gameObject.AddComponent<DayClockBanner>();
            banner._rect = edge.rectTransform;

            var fill = Child<Image>(banner._rect, "Fill");
            fill.color = Fill;
            Stretch(fill.rectTransform, Vector2.zero, Vector2.one, Vector2.one * Border, -Vector2.one * Border);

            banner._hazards = new RawImage[2];
            for (int i = 0; i < 2; i++)
            {
                var hazard = Child<RawImage>(fill.rectTransform, i == 0 ? "Hazard Left" : "Hazard Right");
                hazard.texture = Stripes;
                float x = i == 0 ? 0f : 1f;
                var r = hazard.rectTransform;
                r.anchorMin = new Vector2(x, 0f);
                r.anchorMax = new Vector2(x, 1f);
                r.pivot = new Vector2(x, 0.5f);
                r.sizeDelta = new Vector2(HazardWidth, 0f);
                r.anchoredPosition = Vector2.zero;
                banner._hazards[i] = hazard;
            }

            // The label and the time side by side in the middle.
            var middle = new GameObject("Middle", typeof(RectTransform)).GetComponent<RectTransform>();
            middle.SetParent(fill.rectTransform, false);
            Stretch(middle, Vector2.zero, Vector2.one, new Vector2(HazardWidth, 0f), new Vector2(-HazardWidth, 0f));
            var row = middle.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.childAlignment = TextAnchor.MiddleCenter;
            row.spacing = 28f;
            row.childControlWidth = row.childControlHeight = true;
            row.childForceExpandWidth = row.childForceExpandHeight = false;
            banner._label = Label(middle, "NIGHT FALLS IN", 36, Color.white);
            banner._time = Label(middle, "1:30", 90, Amber);
            edge.gameObject.SetActive(false);
            return banner;
        }

        /// <summary>
        /// Puts the banner at the bottom of a strip (anchors, 0-1 of the parent), as wide as the strip and up to
        /// <see cref="Height"/> tall, leaving a gap above it.
        /// </summary>
        public void Place(Vector2 min, Vector2 max)
        {
            _rect.anchorMin = new Vector2(min.x, min.y);
            _rect.anchorMax = new Vector2(max.x, min.y);
            _rect.pivot = new Vector2(0.5f, 0f);
            float strip = (max.y - min.y) * ((RectTransform)_rect.parent).rect.height;
            _rect.sizeDelta = new Vector2(0f, Mathf.Min(Height, Mathf.Max(48f, strip - 12f)));
            _rect.anchoredPosition = Vector2.zero;
        }

        /// <summary>Shows the clock with <paramref name="secondsLeft"/> on it, or hides it when that's zero or less.</summary>
        public void Set(float secondsLeft)
        {
            bool show = secondsLeft > 0f;
            if (gameObject.activeSelf != show)
            {
                gameObject.SetActive(show);
            }
            if (!show)
            {
                return;
            }
            int seconds = Mathf.CeilToInt(secondsLeft);
            bool urgent = seconds <= UrgentSeconds;
            _time.text = $"{seconds / 60}:{seconds % 60:00}";
            var color = urgent ? Warn : Amber;
            // Blink: the time dims for the second half of each second.
            bool dim = urgent && secondsLeft - Mathf.Floor(secondsLeft) < 0.5f;
            _time.color = dim ? new Color(color.r, color.g, color.b, 0.35f) : color;
            // The stripes move with the clock, so they stop while the game is paused.
            float scroll = urgent ? -secondsLeft * 1.6f : 0f;
            foreach (var hazard in _hazards)
            {
                hazard.color = color;
                var size = hazard.rectTransform.rect.size / UiPixels.Size / StripePeriod;
                hazard.uvRect = new Rect(-scroll, 0f, size.x, size.y);
            }
        }

        /// <summary>A diagonal stripe tile (white on clear, tinted by the RawImage), one period wide.</summary>
        static Texture2D Stripes
        {
            get
            {
                if (_stripes == null)
                {
                    _stripes = new Texture2D(StripePeriod, StripePeriod, TextureFormat.RGBA32, false)
                    {
                        filterMode = FilterMode.Point,
                        wrapMode = TextureWrapMode.Repeat,
                        name = "Hazard Stripes",
                    };
                    var pixels = new Color32[StripePeriod * StripePeriod];
                    for (int y = 0; y < StripePeriod; y++)
                    {
                        for (int x = 0; x < StripePeriod; x++)
                        {
                            bool on = (x + y) % StripePeriod < StripePeriod / 2;
                            pixels[y * StripePeriod + x] = on ? new Color32(255, 255, 255, 255) : new Color32(0, 0, 0, 0);
                        }
                    }
                    _stripes.SetPixels32(pixels);
                    _stripes.Apply();
                }
                return _stripes;
            }
        }

        static T Child<T>(Transform parent, string name) where T : Graphic
        {
            var graphic = new GameObject(name, typeof(RectTransform)).AddComponent<T>();
            graphic.transform.SetParent(parent, false);
            graphic.raycastTarget = false;
            return graphic;
        }

        static void Stretch(RectTransform rect, Vector2 min, Vector2 max, Vector2 offsetMin, Vector2 offsetMax)
        {
            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;
        }

        static Text Label(Transform parent, string content, int size, Color color)
        {
            var text = Child<Text>(parent, content);
            GameFont.Apply(text, size);
            text.text = content;
            text.color = color;
            text.alignment = TextAnchor.MiddleCenter;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            return text;
        }
    }
}
