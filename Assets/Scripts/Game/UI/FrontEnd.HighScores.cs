using System;
using System.Collections.Generic;
using GraveyardShift.Campaign;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace GraveyardShift.UI
{
    public partial class FrontEnd
    {
        const string Letters = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";

        /// <summary>
        /// The run's score at its end: the points line by line and the total. If it makes a high score list
        /// (<paramref name="rank"/> above 0), three letters for the initials (Up / Down change a letter, Left / Right
        /// move), started from <paramref name="initials"/>. <paramref name="done"/> gets the initials, or null when the
        /// score didn't make the list.
        /// </summary>
        public void ShowRunScore(string title, string subtitle, IList<(string label, string count, int points)> lines, int total,
            int rank, string listName, string initials, bool overGame, Action<string> done)
        {
            Clear();
            float top = string.IsNullOrEmpty(subtitle) ? 180f : 240f;
            float height = top + lines.Count * 58f + 90f + (rank > 0 ? 290f : 0f) + 160f;
            var window = Window(title, new Vector2(1300f, height), overGame);
            if (!string.IsNullOrEmpty(subtitle))
            {
                var sub = Label(window, subtitle, 28, Dim, TextAnchor.UpperCenter);
                Place(sub.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -150f), new Vector2(1100f, 40f));
            }
            float y = -top;
            void Line(string label, string count, string points, Color colour)
            {
                var l = Label(window, label, 32, Dim, TextAnchor.MiddleLeft);
                Place(l.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(140f, y), new Vector2(620f, 50f));
                var c = Label(window, count, 32, Ink, TextAnchor.MiddleRight);
                Place(c.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(700f, y), new Vector2(160f, 50f));
                var p = Label(window, points, 32, colour, TextAnchor.MiddleRight);
                Place(p.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-140f, y), new Vector2(300f, 50f));
                p.rectTransform.pivot = new Vector2(1f, 1f);
            }
            foreach (var (label, count, points) in lines)
            {
                Line(label, count, points.ToString("N0"), Ink);
                y -= 58f;
            }
            y -= 20f;
            Line("SCORE", "", total.ToString("N0"), Accent);
            y -= 90f;

            var slots = new List<LetterSlot>();
            var letters = (initials ?? "AAA").PadRight(3, 'A').Substring(0, 3).ToUpperInvariant().ToCharArray();
            Button continueButton = null;
            if (rank > 0)
            {
                var news = Label(window, $"NEW HIGH SCORE: #{rank} on {listName}", 32, Accent, TextAnchor.UpperCenter);
                Place(news.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, y), new Vector2(1100f, 50f));
                var hint = Label(window, "Up / Down: letter   Left / Right: move", 22, Dim, TextAnchor.UpperCenter);
                Place(hint.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, y - 50f), new Vector2(1100f, 34f));
                for (int i = 0; i < 3; i++)
                {
                    int index = Letters.IndexOf(letters[i]);
                    if (index < 0)
                    {
                        index = 0;
                        letters[i] = Letters[0];
                    }
                    var slot = LetterButton(window, letters[i].ToString(), new Vector2((i - 1) * 130f, y - 130f));
                    var text = slot.GetComponentInChildren<Text>();
                    int at = i;
                    void Arrow(string glyph, float dy, int step)
                    {
                        var arrow = Label(slot.transform, glyph, 24, Accent, TextAnchor.MiddleCenter);
                        Place(arrow.rectTransform, new Vector2(0.5f, dy > 0 ? 1f : 0f), new Vector2(0.5f, dy > 0 ? 1f : 0f), new Vector2(0f, dy), new Vector2(60f, 30f));
                        Clickable(arrow, () => Step(step));
                    }
                    void Step(int d)
                    {
                        index = (index + d + Letters.Length) % Letters.Length;
                        letters[at] = Letters[index];
                        text.text = letters[at].ToString();
                    }
                    slot.Changed = Step;
                    Arrow("^", 40f, 1);
                    Arrow("v", -40f, -1);
                    slots.Add(slot);
                }
            }
            continueButton = MenuButton(window, "Continue", Vector2.zero, new Vector2(480f, 72f),
                () => done(rank > 0 ? new string(letters) : null));
            var rect = (RectTransform)continueButton.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0f);
            rect.anchoredPosition = new Vector2(0f, 60f);

            if (slots.Count == 0)
            {
                Select(new List<Button> { continueButton });
                return;
            }
            for (int i = 0; i < slots.Count; i++)
            {
                int next = i + 1;
                slots[i].navigation = new Navigation
                {
                    mode = Navigation.Mode.Explicit,
                    selectOnLeft = i > 0 ? slots[i - 1] : null,
                    selectOnRight = next < slots.Count ? slots[next] : continueButton,
                };
                // Enter / (A) moves to the next letter, and from the last to Continue.
                slots[i].Submitted = () => EventSystem.current?.SetSelectedGameObject(next < slots.Count ? slots[next].gameObject : continueButton.gameObject);
            }
            continueButton.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnUp = slots[^1], selectOnLeft = slots[^1] };
            EventSystem.current?.SetSelectedGameObject(slots[0].gameObject);
        }

        /// <summary>A letter of the initials, on the steel button frame, with the selected frame of <see cref="MenuButton"/>.</summary>
        LetterSlot LetterButton(RectTransform parent, string letter, Vector2 position)
        {
            var button = MenuButton(parent, letter, Vector2.zero, new Vector2(100f, 112f), () => { });
            var go = button.gameObject;
            var colors = button.colors;
            var graphic = button.targetGraphic;
            DestroyImmediate(button);
            var slot = go.AddComponent<LetterSlot>();
            slot.colors = colors;
            slot.targetGraphic = graphic;
            var rect = (RectTransform)go.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = position;
            var text = go.GetComponentInChildren<Text>();
            GameFont.Apply(text, 56);
            text.color = Accent;
            return slot;
        }

        /// <summary>
        /// The high score lists: Mode, Difficulty and Players rows pick one (Left / Right), the table shows its best ten.
        /// </summary>
        public void ShowHighScores(int mode, int difficulty, bool coop, IList<string> difficultyNames, Action back)
        {
            Clear();
            var window = Window("HIGH SCORES", new Vector2(1500f, 1040f), false);
            var rows = new List<Selectable>();
            var table = new GameObject("Table", typeof(RectTransform)).GetComponent<RectTransform>();
            table.SetParent(window, false);
            Place(table, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

            void Refresh()
            {
                foreach (Transform child in table)
                {
                    Destroy(child.gameObject);
                }
                float y = -350f;
                void Cell(string text, float x, float width, TextAnchor anchor, Color colour)
                {
                    var t = Label(table, text, 26, colour, anchor);
                    Place(t.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x, y), new Vector2(width, 40f));
                }
                void Row(string rank, string name, string score, string nights, string kills, string colonists, string date, Color colour)
                {
                    Cell(rank, 110f, 70f, TextAnchor.MiddleRight, colour);
                    Cell(name, 210f, 140f, TextAnchor.MiddleLeft, colour);
                    Cell(score, 350f, 230f, TextAnchor.MiddleRight, colour);
                    Cell(nights, 600f, 160f, TextAnchor.MiddleRight, colour);
                    Cell(kills, 780f, 160f, TextAnchor.MiddleRight, colour);
                    Cell(colonists, 960f, 160f, TextAnchor.MiddleRight, colour);
                    Cell(date, 1150f, 260f, TextAnchor.MiddleRight, colour);
                }
                Row("#", "NAME", "SCORE", "NIGHTS", "KILLS", "SAVED", "DATE", Accent);
                y -= 50f;
                var list = HighScores.List(mode, difficulty, coop);
                if (list.Count == 0)
                {
                    var none = Label(table, "No shifts on record yet.", 30, Dim, TextAnchor.MiddleCenter);
                    Place(none.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, y - 120f), new Vector2(1000f, 50f));
                    return;
                }
                for (int i = 0; i < list.Count; i++)
                {
                    var e = list[i];
                    Row($"{i + 1}.", e.initials, e.score.ToString("N0"), e.nights.ToString(), e.kills.ToString("N0"),
                        e.colonists.ToString(), e.date, e.won ? Accent : Ink);
                    y -= 46f;
                }
            }

            float rowY = -160f;
            void Add(string label, Func<string> value, Action<int> step)
            {
                rows.Add(OptionRow(window, rowY, label, value, d => { step(d); Refresh(); }));
                rowY -= 54f;
            }
            Add("Mode", () => mode == HighScores.Endless ? "Endless shift" : "Campaign", _ => mode = 1 - mode);
            Add("Difficulty", () => difficultyNames[Mathf.Clamp(difficulty, 0, difficultyNames.Count - 1)],
                d => difficulty = (difficulty + d + difficultyNames.Count) % difficultyNames.Count);
            Add("Players", () => coop ? "Co-op" : "Solo", _ => coop = !coop);
            var backButton = MenuButton(window, "Back", Vector2.zero, new Vector2(480f, 72f), back);
            var rect = (RectTransform)backButton.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0f);
            rect.anchoredPosition = new Vector2(0f, 50f);
            rows.Add(backButton);
            for (int i = 0; i < rows.Count; i++)
            {
                rows[i].navigation = new Navigation
                {
                    mode = Navigation.Mode.Explicit,
                    selectOnUp = rows[(i + rows.Count - 1) % rows.Count],
                    selectOnDown = rows[(i + 1) % rows.Count],
                };
            }
            var note = Label(window, "Won campaigns in amber.", 22, Dim, TextAnchor.MiddleRight);
            Place(note.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-110f, 70f), new Vector2(400f, 34f));
            Refresh();
            EventSystem.current?.SetSelectedGameObject(rows[0].gameObject);
            StartCoroutine(BackOnPause(back));
        }
    }
}
