using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace GraveyardShift.UI
{
    public partial class FrontEnd
    {
        /// <summary>What the ending shows: the campaign's totals and the fallen.</summary>
        public sealed class EndingStats
        {
            public int colonists, colonistsStart, colonistsLost, colonistsTaken, colonistsRescued;
            public int kills, nights, nightsPlayed, nightsRested;
            public string difficulty;
            public List<(string name, Sprite portrait, int night, int stripes)> fallen = new();
            /// <summary>The marines who made it, with their stripes.</summary>
            public List<(string name, Sprite portrait, int stripes)> survivors = new();
            /// <summary>The story's ending (Campaign.Story): a fourth picture with one line over it, and the totals'
            /// "Cold store" line ("Exposed" / "Covered up"); null without the story.</summary>
            public string storyPicture, storyLine, storySpeaker, storyOutcome;
        }

        /// <summary>The ending's illustrations (PixelLab Pro, 384×216), in Resources/Ending.</summary>
        static readonly string[] EndingPictures = { "Ending/ending_1", "Ending/ending_2", "Ending/ending_3" };

        /// <summary>
        /// The campaign's ending: the evacuation in up to three pictures with a caption each (Enter / (A) moves on), then
        /// the totals, then the memorial for the fallen, then <paramref name="done"/>.
        /// </summary>
        public void PlayEnding(EndingStats stats, Action done)
        {
            Clear();
            StartCoroutine(EndingPicturesThen(stats, () => ShowEndingStats(stats, () => ShowMemorial(stats, done))));
        }

        IEnumerator EndingPicturesThen(EndingStats stats, Action then)
        {
            string[] captions =
            {
                $"Dawn after the {Ordinal(stats.nights)} night. The evacuation ship sets down on the main street.",
                stats.colonists == 1 ? "The squad holds the ramp while the last colonist climbs aboard."
                    : $"The squad holds the ramp while {stats.colonists} colonists climb aboard.",
                "Tessaly-9 falls away below. The night shift is over.",
            };
            Background(null, 1f);
            var picture = new GameObject("Picture", typeof(RectTransform)).AddComponent<RawImage>();
            picture.transform.SetParent(_root, false);
            Place(picture.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            picture.color = Color.clear;
            var band = Image(_root, "Caption Band", null, new Color(0f, 0f, 0f, 0f));
            // Across the top (the radio subtitles use the bottom). Stretched rects: Place takes the bottom-left offset
            // and the negated top-right one.
            Place(band.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -150f), Vector2.zero);
            var caption = Label(band.rectTransform, "", 34, Ink, TextAnchor.MiddleCenter);
            caption.horizontalOverflow = HorizontalWrapMode.Wrap;
            Place(caption.rectTransform, Vector2.zero, Vector2.one, new Vector2(100f, 0f), new Vector2(100f, 0f));
            var hint = Label(_root, "Enter / (A): next", 22, new Color(1f, 1f, 1f, 0.35f), TextAnchor.LowerRight);
            Place(hint.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-30f, 16f), new Vector2(500f, 30f));
            hint.rectTransform.pivot = new Vector2(1f, 0f);

            yield return null;
            for (int i = 0; i < EndingPictures.Length; i++)
            {
                var texture = Resources.Load<Texture2D>(EndingPictures[i]);
                if (texture == null)
                {
                    continue;
                }
                picture.texture = texture;
                caption.text = captions[Mathf.Min(i, captions.Length - 1)];
                if (i == 0)
                {
                    Sound.GameAudio.PlayUi(Sound.GameAudio.Library?.shipLanding);
                }
                bool skipped = false;
                // Fade in, hold (until Enter / A or 6 s), fade out.
                for (float t = 0f; t < 6.8f; t += Time.unscaledDeltaTime)
                {
                    if (t > 0.3f && Skip())
                    {
                        skipped = true;
                        break;
                    }
                    float a = Mathf.Clamp01(t / 0.8f);
                    picture.color = new Color(1f, 1f, 1f, a);
                    band.color = new Color(0f, 0f, 0f, 0.65f * a);
                    caption.color = new Color(Ink.r, Ink.g, Ink.b, Mathf.Clamp01((t - 0.4f) / 0.6f));
                    yield return null;
                }
                for (float t = 0f; t < 0.5f; t += Time.unscaledDeltaTime)
                {
                    float a = 1f - t / 0.5f;
                    picture.color = new Color(a, a, a, 1f);
                    caption.color = new Color(Ink.r, Ink.g, Ink.b, a);
                    yield return null;
                }
                picture.color = Color.clear;
                if (skipped)
                {
                    yield return null;   // the press that skipped mustn't skip the next one too
                }
            }
            // The story's ending: who the ship takes home, over the picture, with its line.
            var story = stats.storyPicture != null ? Resources.Load<Texture2D>(stats.storyPicture) : null;
            if (story != null)
            {
                picture.texture = story;
                band.color = Color.clear;
                caption.text = "";
                for (float t = 0f; t < 0.8f; t += Time.unscaledDeltaTime)
                {
                    picture.color = new Color(1f, 1f, 1f, t / 0.8f);
                    yield return null;
                }
                picture.color = Color.white;
                yield return new WaitForSecondsRealtime(0.4f);
                if (stats.storyLine != null)
                {
                    yield return SayAndWait(stats.storyLine, stats.storySpeaker);
                }
                for (float t = 0f; t < 1.6f && !Skip(); t += Time.unscaledDeltaTime)
                {
                    yield return null;
                }
                for (float t = 0f; t < 0.5f; t += Time.unscaledDeltaTime)
                {
                    float a = 1f - t / 0.5f;
                    picture.color = new Color(a, a, a, 1f);
                    yield return null;
                }
                yield return null;
            }
            then();
        }

        static string Ordinal(int n) => n switch
        {
            1 => "first", 2 => "second", 3 => "third", 4 => "fourth", 5 => "fifth", 6 => "sixth", 7 => "seventh",
            8 => "eighth", 9 => "ninth", 10 => "tenth", _ => $"{n}th",
        };

        /// <summary>The campaign's totals: colonists saved, aliens killed, nights worked and rested, the difficulty.</summary>
        void ShowEndingStats(EndingStats stats, Action next)
        {
            Clear();
            var window = Window("EVACUATED", new Vector2(1300f, 900f), false);
            float y = -180f;
            void Line(string label, string value, Color colour)
            {
                var l = Label(window, label, 32, Dim, TextAnchor.MiddleLeft);
                Place(l.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(140f, y), new Vector2(700f, 50f));
                var v = Label(window, value, 32, colour, TextAnchor.MiddleRight);
                Place(v.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-140f, y), new Vector2(500f, 50f));
                v.rectTransform.pivot = new Vector2(1f, 1f);
                y -= 62f;
            }
            Line("Colonists saved", stats.colonistsStart > 0 ? $"{stats.colonists} of {stats.colonistsStart}" : stats.colonists.ToString(), Accent);
            if (stats.colonistsStart > 0)
            {
                Line("Lost in the shelter", stats.colonistsLost.ToString(), Ink);
                Line("Taken by Grabbers", stats.colonistsTaken > 0 ? $"{stats.colonistsTaken} ({stats.colonistsRescued} rescued)" : "0", Ink);
            }
            Line("Aliens killed", stats.kills.ToString(), Ink);
            Line("Nights worked", stats.nightsPlayed + stats.nightsRested > 0 ? $"{stats.nightsPlayed} of {stats.nights} (rested {stats.nightsRested})" : stats.nights.ToString(), Ink);
            Line("Marines who came home", stats.survivors.Count.ToString(), stats.survivors.Count > 0 ? Ink : ColonyStatusPanel.Critical);
            Line("Marines lost", stats.fallen.Count.ToString(), stats.fallen.Count > 0 ? ColonyStatusPanel.Critical : Ink);
            if (stats.storyOutcome != null)
            {
                Line("Cold store", stats.storyOutcome, stats.storyOutcome == "Exposed" ? Accent : ColonyStatusPanel.Critical);
            }
            Line("Difficulty", stats.difficulty, Ink);
            var button = MenuButton(window, "Continue", Vector2.zero, new Vector2(480f, 72f), next);
            var rect = (RectTransform)button.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0f);
            rect.anchoredPosition = new Vector2(0f, 60f);
            Select(new List<Button> { button });
        }

        /// <summary>The fallen, with portrait, rank, the night they died and their stripes; or that everyone came home.</summary>
        void ShowMemorial(EndingStats stats, Action next)
        {
            Clear();
            var window = Window("IN MEMORY", new Vector2(1300f, 960f), false);
            if (stats.fallen.Count == 0)
            {
                var none = Label(window, "Every marine came home.", 36, Accent, TextAnchor.MiddleCenter);
                Place(none.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 40f), new Vector2(1000f, 60f));
            }
            else
            {
                var intro = Label(window, "They held the line so the colony could leave.", 28, Dim, TextAnchor.UpperCenter);
                Place(intro.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -160f), new Vector2(1100f, 40f));
                // Two columns of up to five: portrait, name and when they fell.
                for (int i = 0; i < Mathf.Min(10, stats.fallen.Count); i++)
                {
                    var (name, portrait, night, stripes) = stats.fallen[i];
                    float x = i < 5 ? 120f : 680f;
                    float y = -230f - (i % 5) * 116f;
                    var frame = Image(window, "Portrait", portrait, portrait != null ? new Color(0.75f, 0.75f, 0.78f) : new Color(0.2f, 0.2f, 0.22f));
                    frame.preserveAspect = true;
                    Place(frame.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x, y), new Vector2(96f, 96f));
                    Chevrons.AddTo(frame.rectTransform, stripes);
                    var label = Label(window, name, 30, Ink, TextAnchor.UpperLeft);
                    Place(label.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x + 116f, y - 10f), new Vector2(420f, 40f));
                    var when = Label(window, $"Fell on night {night}", 24, Dim, TextAnchor.UpperLeft);
                    Place(when.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x + 116f, y - 54f), new Vector2(420f, 34f));
                }
            }
            var button = MenuButton(window, "Continue", Vector2.zero, new Vector2(480f, 72f), next);
            var rect = (RectTransform)button.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0f);
            rect.anchoredPosition = new Vector2(0f, 60f);
            Select(new List<Button> { button });
        }

        /// <summary>
        /// After the evacuation: the company asks the squad to stay on (endless mode) for a bonus, or they leave on the ship.
        /// </summary>
        public void ShowStayOnOffer(int bonus, Action stay, Action leave)
        {
            Clear();
            var window = Window("THE COMPANY'S OFFER", new Vector2(1300f, 640f), false);
            var body = Label(window,
                $"The ore under Tessaly-9 is worth more than a colony. The company will pay ${bonus:N0} up front, and wages every "
                + "night, to a crew that keeps the mine running and the lights on. The aliens won't stop coming, and every night will be worse.",
                30, Ink, TextAnchor.UpperLeft);
            body.horizontalOverflow = HorizontalWrapMode.Wrap;
            Place(body.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(120f, -170f), new Vector2(1060f, 160f));
            var note = Label(window, "Staying on starts endless mode: the same squad and colony, night after night, until it falls.", 24, Dim, TextAnchor.UpperLeft);
            note.horizontalOverflow = HorizontalWrapMode.Wrap;
            Place(note.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(120f, -350f), new Vector2(1060f, 80f));
            var buttons = new List<Button>();
            var stayButton = MenuButton(window, "Stay on", Vector2.zero, new Vector2(480f, 72f), stay);
            var r1 = (RectTransform)stayButton.transform;
            r1.anchorMin = r1.anchorMax = r1.pivot = new Vector2(0.5f, 0f);
            r1.anchoredPosition = new Vector2(-260f, 60f);
            var leaveButton = MenuButton(window, "Leave on the ship", Vector2.zero, new Vector2(480f, 72f), leave);
            var r2 = (RectTransform)leaveButton.transform;
            r2.anchorMin = r2.anchorMax = r2.pivot = new Vector2(0.5f, 0f);
            r2.anchoredPosition = new Vector2(260f, 60f);
            buttons.Add(stayButton);
            buttons.Add(leaveButton);
            Select(buttons);
            stayButton.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnRight = leaveButton, selectOnLeft = leaveButton };
            leaveButton.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnRight = stayButton, selectOnLeft = stayButton };
        }
    }
}
