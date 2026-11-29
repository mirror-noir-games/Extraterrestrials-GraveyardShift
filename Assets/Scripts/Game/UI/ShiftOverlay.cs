using UnityEngine;
using UnityEngine.UI;

namespace GraveyardShift.UI
{
    /// <summary>
    /// The full-screen layer for the shift changes: a big clock and a caption ("DUSK", "DAWN") over the map, and a
    /// black fade for cutting between the day overview and the night camera. It builds its own canvas, so the
    /// scene needs nothing for it.
    /// </summary>
    public class ShiftOverlay : MonoBehaviour
    {
        Image _fade;
        Text _clock;
        Text _caption;
        Text _hint;

        public static ShiftOverlay Create()
        {
            var go = new GameObject("Shift Overlay");
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 500;
            UiScale.AddTo(go);
            var overlay = go.AddComponent<ShiftOverlay>();
            overlay._fade = Child(go, "Fade").AddComponent<Image>();
            overlay._fade.color = new Color(0f, 0f, 0f, 0f);
            Stretch(overlay._fade.rectTransform);
            overlay._clock = Label(go, "Clock", 150, new Vector2(0f, 40f));
            overlay._caption = Label(go, "Caption", 44, new Vector2(0f, -70f));
            overlay._caption.color = new Color(0.95f, 0.75f, 0.4f);
            overlay._hint = Label(go, "Hint", 26, new Vector2(0f, -320f));   // just above the HUD's bottom row
            overlay._hint.color = new Color(1f, 1f, 1f, 0.45f);
            overlay._hint.text = "";   // no control hints during the shifts (How to play has them)
            return overlay;
        }

        public void SetClock(int minutes)
        {
            minutes = ((minutes % 1440) + 1440) % 1440;
            _clock.text = $"{minutes / 60:00}:{minutes % 60:00}";
        }

        public void SetCaption(string caption) => _caption.text = caption;

        /// <summary>0 = clear, 1 = black.</summary>
        public void SetFade(float amount) => _fade.color = new Color(0f, 0f, 0f, amount);

        /// <summary>Fades the clock, caption and hint together, e.g. as the night begins.</summary>
        public void SetTextAlpha(float alpha)
        {
            foreach (var text in new[] { _clock, _caption, _hint })
            {
                var c = text.color;
                text.color = new Color(c.r, c.g, c.b, text == _hint ? alpha * 0.45f : alpha);
            }
        }

        static GameObject Child(GameObject parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent.transform, false);
            return go;
        }

        static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        static Text Label(GameObject parent, string name, int size, Vector2 offset)
        {
            var text = Child(parent, name).AddComponent<Text>();
            GameFont.Apply(text, size);
            text.alignment = TextAnchor.MiddleCenter;
            text.color = Color.white;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            var outline = text.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.8f);
            outline.effectDistance = new Vector2(3f, -3f);
            var rect = text.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(1200f, size * 1.4f);
            rect.anchoredPosition = offset;
            return text;
        }
    }
}
