using System;
using System.Collections;
using System.Collections.Generic;
using GraveyardShift.Sound;
using UnityEngine;
using UnityEngine.UI;

namespace GraveyardShift.UI
{
    public partial class FrontEnd
    {
        /// <summary>
        /// A story beat (Campaign.Story): one picture from Resources full screen, the characters' lines spoken over it with
        /// subtitles (Radio), no captions. Enter / (A) skips the line playing. With <paramref name="offer"/> two buttons
        /// come after the lines (take the money or refuse) and the reply is spoken; <paramref name="done"/> gets whether
        /// the money was taken.
        /// </summary>
        public void PlayBeat(string picture, IList<(string line, string speaker)> lines, (string take, string refuse, string takenLine, string refusedLine, string speaker)? offer,
            Action<bool> done)
        {
            Clear();
            Background(null, 1f);
            StartCoroutine(Beat(picture, lines, offer, done));
        }

        IEnumerator Beat(string pictureName, IList<(string line, string speaker)> lines,
            (string take, string refuse, string takenLine, string refusedLine, string speaker)? offer, Action<bool> done)
        {
            var picture = new GameObject("Picture", typeof(RectTransform)).AddComponent<RawImage>();
            picture.transform.SetParent(_root, false);
            Place(picture.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            picture.texture = Resources.Load<Texture2D>(pictureName);
            picture.color = Color.clear;
            var hint = Label(_root, "Enter / (A): next", 22, new Color(1f, 1f, 1f, 0.35f), TextAnchor.LowerRight);
            Place(hint.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-30f, 16f), new Vector2(500f, 30f));
            hint.rectTransform.pivot = new Vector2(1f, 0f);

            for (float t = 0f; t < 0.8f; t += Time.unscaledDeltaTime)
            {
                picture.color = new Color(1f, 1f, 1f, picture.texture != null ? t / 0.8f : 0f);
                yield return null;
            }
            picture.color = picture.texture != null ? Color.white : Color.clear;
            yield return new WaitForSecondsRealtime(0.3f);

            foreach (var (line, speaker) in lines)
            {
                yield return SayAndWait(line, speaker);
            }

            bool took = false;
            if (offer is { } o)
            {
                bool picked = false;
                var buttons = new List<Button>();
                var takeButton = MenuButton(_root, o.take, Vector2.zero, new Vector2(640f, 72f), () => { took = true; picked = true; });
                var refuseButton = MenuButton(_root, o.refuse, Vector2.zero, new Vector2(640f, 72f), () => picked = true);
                var r1 = (RectTransform)takeButton.transform;
                r1.anchorMin = r1.anchorMax = r1.pivot = new Vector2(0.5f, 0f);
                r1.anchoredPosition = new Vector2(-340f, 230f);
                var r2 = (RectTransform)refuseButton.transform;
                r2.anchorMin = r2.anchorMax = r2.pivot = new Vector2(0.5f, 0f);
                r2.anchoredPosition = new Vector2(340f, 230f);
                // Refuse first, and neither takes a press for a moment: the confirm that skipped the last line mustn't
                // take the bribe (which ends the quest for good).
                buttons.Add(refuseButton);
                buttons.Add(takeButton);
                takeButton.interactable = refuseButton.interactable = false;
                Select(buttons);
                takeButton.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnRight = refuseButton, selectOnLeft = refuseButton };
                refuseButton.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnRight = takeButton, selectOnLeft = takeButton };
                hint.text = "";
                yield return new WaitForSecondsRealtime(0.6f);
                takeButton.interactable = refuseButton.interactable = true;
                UnityEngine.EventSystems.EventSystem.current?.SetSelectedGameObject(refuseButton.gameObject);
                while (!picked)
                {
                    yield return null;
                }
                Destroy(takeButton.gameObject);
                Destroy(refuseButton.gameObject);
                hint.text = "Enter / (A): next";
                yield return null;   // the press that picked mustn't skip the reply
                yield return SayAndWait(took ? o.takenLine : o.refusedLine, o.speaker);
            }

            for (float t = 0f; t < 0.5f; t += Time.unscaledDeltaTime)
            {
                float a = 1f - t / 0.5f;
                picture.color = new Color(a, a, a, picture.texture != null ? 1f : 0f);
                yield return null;
            }
            done(took);
        }

        /// <summary>Says one line and waits for it to end (or Enter / (A), which stops it), with a short pause after.</summary>
        IEnumerator SayAndWait(string line, string speaker)
        {
            if (!Radio.Say(line, speaker, 0f, true))
            {
                yield break;
            }
            yield return null;
            while (Radio.Talking)
            {
                if (Skip())
                {
                    Radio.Stop();
                    yield return null;   // the press that skipped mustn't skip the next line too
                    yield break;
                }
                yield return null;
            }
            for (float t = 0f; t < 0.4f && !Skip(); t += Time.unscaledDeltaTime)
            {
                yield return null;
            }
        }
    }
}
