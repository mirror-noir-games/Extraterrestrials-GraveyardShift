using UnityEngine;
using UnityEngine.UI;

namespace GraveyardShift.UI
{
    /// <summary>
    /// The side task's window in the top-right corner of the night HUD, on the same steel plate as the HUD panels: the
    /// task's name, what to do now and how it's going (colonists following and safe). It shows from the task's start
    /// until it's done, then the outcome for a few seconds. Made by <see cref="NightHud"/> at runtime.
    /// The top-centre texts wrap in a band that stops short of it (<see cref="TopCentre"/>), so they never run into it,
    /// and it draws under the HUD's edge arrows so they always show.
    /// </summary>
    public class TaskPanel : MonoBehaviour
    {
        const float OutcomeSeconds = 5f;
        const float Width = TopCentre.PanelWidth, Inset = 30f, Margin = TopCentre.PanelMargin;

        static readonly Color TitleColour = new(0.95f, 0.64f, 0.23f);   // the day shift's amber
        static readonly Color DetailColour = new(0.62f, 0.66f, 0.68f);
        static readonly Color Good = new(0.45f, 0.95f, 0.5f);           // the task arrow's green
        static readonly Color Bad = new(1f, 0.4f, 0.32f);

        Image _plate;
        Text _title, _objective, _detail;

        /// <summary>
        /// A panel in the top-right corner of <paramref name="frame"/>, on <paramref name="plate"/> (9-sliced), drawn under
        /// <paramref name="drawUnder"/> (the arrows).
        /// </summary>
        public static TaskPanel Create(RectTransform frame, Sprite plate, params Transform[] drawUnder)
        {
            var go = new GameObject("Task Panel", typeof(RectTransform));
            go.transform.SetParent(frame, false);
            var panel = go.AddComponent<TaskPanel>();
            var rect = (RectTransform)go.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1f, 1f);
            rect.anchoredPosition = new Vector2(-Margin, -Margin);
            rect.sizeDelta = new Vector2(Width, 0f);

            // The plate on a child that stretches behind the text and stays out of the layout (the sliced sprite's own
            // size would set the panel's height otherwise).
            var back = new GameObject("Plate", typeof(RectTransform));
            back.transform.SetParent(go.transform, false);
            back.AddComponent<LayoutElement>().ignoreLayout = true;
            var backRect = (RectTransform)back.transform;
            backRect.anchorMin = Vector2.zero;
            backRect.anchorMax = Vector2.one;
            backRect.offsetMin = backRect.offsetMax = Vector2.zero;
            int under = -1;
            foreach (var t in drawUnder)
            {
                if (t != null && t.parent == frame && (under < 0 || t.GetSiblingIndex() < under))
                {
                    under = t.GetSiblingIndex();
                }
            }
            if (under >= 0)
            {
                go.transform.SetSiblingIndex(under);
            }
            panel._plate = back.AddComponent<Image>();
            panel._plate.sprite = plate;
            panel._plate.type = Image.Type.Sliced;
            panel._plate.pixelsPerUnitMultiplier = UiPixels.Multiplier;
            panel._plate.color = plate != null ? Color.white : new Color(0.07f, 0.08f, 0.09f, 0.95f);
            panel._plate.raycastTarget = false;

            // The plate grows with the text: a column with the plate's border as padding.
            var column = go.AddComponent<VerticalLayoutGroup>();
            column.padding = new RectOffset((int)Inset, (int)Inset, (int)(Inset * 0.8f), (int)(Inset * 0.8f));
            column.spacing = 10f;
            column.childControlWidth = column.childControlHeight = true;
            column.childForceExpandWidth = true;
            column.childForceExpandHeight = false;
            go.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            panel._title = Line(go.transform, "Title", 28, TitleColour);
            panel._objective = Line(go.transform, "Objective", 20, Color.white);
            panel._detail = Line(go.transform, "Detail", 20, DetailColour);
            go.SetActive(false);
            return panel;
        }

        /// <summary>The panel's height on screen while it shows (0 while hidden).</summary>
        public float ShownHeight => gameObject.activeSelf ? ((RectTransform)transform).rect.height : 0f;

        /// <summary>
        /// In the top-right corner (single player), or top centre (split-screen co-op, where the top-right corner is
        /// only player 2's half and the centre is between the two views).
        /// </summary>
        public void SetCentred(bool centred)
        {
            var rect = (RectTransform)transform;
            var anchor = centred ? new Vector2(0.5f, 1f) : new Vector2(1f, 1f);
            if (rect.anchorMin == anchor)
            {
                return;
            }
            rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
            rect.anchoredPosition = new Vector2(centred ? 0f : -Margin, -Margin);
        }

        static Text Line(Transform parent, string name, int size, Color colour)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var text = go.AddComponent<Text>();
            GameFont.Apply(text, size);
            text.alignment = TextAnchor.UpperLeft;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            text.color = colour;
            go.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.8f);
            return text;
        }

        /// <summary>Shows tonight's task while it runs, and its outcome for a few seconds after.</summary>
        public void Refresh(World.SideTasks tasks)
        {
            bool running = tasks != null && tasks.Objective.Length > 0;
            bool ended = tasks != null && !running && tasks.Outcome.Length > 0 && Time.time - tasks.OutcomeAt < OutcomeSeconds;
            if (running != _wasRunning || ended != _wasEnded)
            {
                _wasRunning = running;
                _wasEnded = ended;
                gameObject.SetActive(running || ended);
                if (running)
                {
                    _shownAt = Time.time;
                }
            }
            if (!running && !ended)
            {
                return;
            }
            Set(_title, tasks.Title.ToUpperInvariant());
            // A new task blinks its title for a few seconds, so it isn't missed (the big centre toast is gone).
            float age = Time.time - _shownAt;
            _title.color = running && age < BlinkSeconds && Mathf.Repeat(age, 0.5f) > 0.25f ? Color.white : TitleColour;
            if (running)
            {
                Set(_objective, tasks.Objective);
                _objective.color = Color.white;
                Set(_detail, tasks.Detail);
            }
            else
            {
                Set(_objective, (tasks.OutcomeGood ? "DONE: " : "FAILED: ") + tasks.Outcome);
                _objective.color = tasks.OutcomeGood ? Good : Bad;
                Set(_detail, "");
            }
        }

        const float BlinkSeconds = 3f;
        bool _wasRunning, _wasEnded;
        float _shownAt = -99f;

        static void Set(Text text, string value)
        {
            if (text.text != value)
            {
                text.text = value;
            }
            bool show = value.Length > 0;
            if (text.gameObject.activeSelf != show)
            {
                text.gameObject.SetActive(show);
            }
        }
    }
}
