using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace GraveyardShift.UI
{
    /// <summary>
    /// The Mirror Noir Games card, as in the Extraterrestrials project: the studio's mark (the M of Mirror over a horizon,
    /// its fading reflection the N of Noir) and the name in Jost Light on black. Fades in, holds, fades out; the skip
    /// check (Enter / A, Esc / Start) cuts the hold short. Silent: the listener is muted while it shows. Shown once per launch before the title, and again after the
    /// evacuation ending. The mark is Resources/Branding/StudioMark (from Extraterrestrials' make-branding.sh), the font
    /// Resources/Fonts/Jost-Light (SIL Open Font License).
    /// </summary>
    public class StudioCard : MonoBehaviour
    {
        const float FadeIn = 0.8f, Hold = 1.5f, FadeOut = 0.8f;
        static readonly Color Ink = new(0.86f, 0.9f, 0.95f);

        static bool s_shownAtLaunch;
        static int s_showing;

        /// <summary>A card is on screen (all sound is muted, and the music waits).</summary>
        public static bool IsShowing => s_showing > 0;

        CanvasGroup _content;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_shownAtLaunch = false;
            s_showing = 0;
        }

        /// <summary>The card at launch: plays once per launch, later calls go straight to <paramref name="done"/>.</summary>
        public static void PlayAtLaunch(Func<bool> skip, Action done)
        {
            if (s_shownAtLaunch)
            {
                done?.Invoke();
                return;
            }
            s_shownAtLaunch = true;
            Play(skip, done);
        }

        /// <summary>Plays the card now (e.g. after the ending), then calls <paramref name="done"/>.</summary>
        public static void Play(Func<bool> skip, Action done)
        {
            var card = Create();
            card.StartCoroutine(card.Run(skip, done));
        }

        static StudioCard Create()
        {
            var go = new GameObject("Studio Card");
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1000;
            UiScale.AddTo(go);
            var card = go.AddComponent<StudioCard>();

            var black = Child(go.transform, "Black").AddComponent<Image>();
            black.color = Color.black;
            var blackRect = black.rectTransform;
            blackRect.anchorMin = Vector2.zero;
            blackRect.anchorMax = Vector2.one;
            blackRect.offsetMin = new Vector2(-4000f, -4000f);   // past the 16:9 frame too
            blackRect.offsetMax = new Vector2(4000f, 4000f);

            var content = Child(go.transform, "Content");
            card._content = content.AddComponent<CanvasGroup>();
            card._content.alpha = 0f;
            var contentRect = content.GetComponent<RectTransform>();
            contentRect.anchorMin = contentRect.anchorMax = new Vector2(0.5f, 0.5f);
            contentRect.sizeDelta = new Vector2(1200f, 600f);

            var mark = Child(content.transform, "Mark").AddComponent<RawImage>();
            mark.texture = Resources.Load<Texture2D>("Branding/StudioMark");
            mark.color = Color.white;
            Place(mark.rectTransform, new Vector2(0f, 90f), new Vector2(270f, 270f));

            var font = Resources.Load<Font>("Fonts/Jost-Light");
            Label(content.transform, "Name", "M I R R O R    N O I R", font, 46, 1f, new Vector2(0f, -100f));
            Label(content.transform, "Subtitle", "G A M E S", font, 24, 0.45f, new Vector2(0f, -160f));
            return card;
        }

        IEnumerator Run(Func<bool> skip, Action done)
        {
            s_showing++;
            // Silent card: no music, ambience, voices or effects while it's up.
            AudioListener.volume = 0f;
            yield return Fade(0f, 1f, FadeIn, null);
            bool skipped = false;
            for (float t = 0f; t < Hold && !skipped; t += Time.unscaledDeltaTime)
            {
                skipped = t > 0.2f && skip != null && skip();
                yield return null;
            }
            yield return Fade(_content.alpha, 0f, skipped ? FadeOut * 0.5f : FadeOut, null);
            s_showing--;
            if (s_showing == 0)
            {
                AudioListener.volume = GameSettings.MasterVolume / 10f;
            }
            done?.Invoke();
            Destroy(gameObject);
        }

        IEnumerator Fade(float from, float to, float seconds, Func<bool> skip)
        {
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            {
                _content.alpha = Mathf.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t / seconds));
                yield return null;
            }
            _content.alpha = to;
        }

        static GameObject Child(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go;
        }

        static void Place(RectTransform rect, Vector2 position, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }

        static void Label(Transform parent, string name, string text, Font font, int size, float alpha, Vector2 position)
        {
            var label = Child(parent, name).AddComponent<Text>();
            label.font = font;
            label.fontSize = size;
            label.text = text;
            label.alignment = TextAnchor.MiddleCenter;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.color = new Color(Ink.r, Ink.g, Ink.b, alpha);
            label.raycastTarget = false;
            Place(label.rectTransform, position, new Vector2(1200f, size * 2f));
        }
    }
}
