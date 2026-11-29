using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace GraveyardShift.UI
{
    /// <summary>
    /// A step-by-step tour over a screen: everything is dimmed except the part a step is about (outlined in amber), and
    /// a callout next to it says what it is, with SKIP, BACK and NEXT. Built on its own canvas (over the day screen and
    /// the night HUD, under the pause menu), in the picture-sized frame like every other canvas. Works with the mouse,
    /// the keyboard and a gamepad: Enter / (A) or a click on NEXT goes on, Cancel goes back, Esc / Start skips. Runs on
    /// unscaled time, so it works with the game paused. Step texts can name keys as {Action} (a Player or UI action),
    /// shown as the binding on the device the player last used (see <see cref="GameInput.Prompt(string, bool)"/>).
    /// The steps and when tours show are in <see cref="Campaign.Tours"/>.
    /// </summary>
    public class GuidedTour : MonoBehaviour
    {
        /// <summary>One step: where to point (a rect in the frame's local space, centre origin; null for a centred card)
        /// and what to set up on the screen first (a page, a map highlight).</summary>
        public sealed class Step
        {
            public string title;
            public string body;
            public Func<RectTransform, Rect?> target;
            /// <summary>Optional: something elsewhere the step is also about, outlined over the shade (a spot on the map).</summary>
            public Func<RectTransform, Rect?> mark;
            public Action enter;
        }

        static readonly Color Amber = new(0.95f, 0.64f, 0.23f);
        static readonly Color Ink = new(0.93f, 0.94f, 0.92f);
        static readonly Color Dim = new(0.52f, 0.55f, 0.58f);
        static readonly Color Shade = new(0f, 0f, 0f, 0.82f);

        const float CalloutWidth = 680f, Padding = 36f, Margin = 24f, Gap = 28f, Edge = 4f, ButtonHeight = 60f;
        public const int SortingOrder = 900;

        /// <summary>The tour on screen, if any.</summary>
        public static GuidedTour Current { get; private set; }

        IList<Step> _steps;
        Action _done;
        GameInput _input;
        int _index = -1;
        bool _pad;
        RectTransform _frame;
        readonly Image[] _shade = new Image[4];
        readonly Image[] _outline = new Image[4];
        readonly Image[] _corners = new Image[8];
        readonly Image[] _mark = new Image[4];
        RectTransform _callout;
        Text _title, _body, _counter;
        Button _skip, _back, _next;
        Text _nextLabel;
        string _lastBody;
        /// <summary>The screen size the callout was measured at.</summary>
        int _measuredAt;
        int _openedFrame;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Current = null;

        /// <summary>Shows the tour; <paramref name="done"/> runs when it ends (finished or skipped).</summary>
        public static GuidedTour Run(IList<Step> steps, GameInput input, Sprite panel, Sprite button, Action done)
        {
            if (Current != null)
            {
                Destroy(Current.gameObject);
            }
            var go = new GameObject("Guided Tour");
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = SortingOrder;
            UiScale.AddTo(go);
            go.AddComponent<GraphicRaycaster>();
            var tour = go.AddComponent<GuidedTour>();
            tour._steps = steps;
            tour._done = done;
            tour._input = input;
            tour._frame = go.GetComponent<UiScale>().Content;
            tour._pad = input != null && input.LastAimDevice == GameInput.AimDevice.Stick;
            tour.Build(Sliced(panel, 10), Sliced(button, 8));
            Current = tour;
            tour.Show(0);
            return tour;
        }

        void OnEnable() => UiScale.Changed += Remeasure;

        void OnDisable() => UiScale.Changed -= Remeasure;

        /// <summary>The font sizes snap differently at each UI scale, so the callout is measured again.</summary>
        void Remeasure() => _lastBody = null;

        void OnDestroy()
        {
            if (Current == this)
            {
                Current = null;
            }
        }

        // ---------- Building ----------

        void Build(Sprite panel, Sprite button)
        {
            _openedFrame = Time.frameCount;
            // Takes every click outside the callout, so nothing under the tour can be pressed.
            var blocker = Image(_frame, "Blocker", null, Color.clear);
            Stretch(blocker.rectTransform);
            for (int i = 0; i < 4; i++)
            {
                _shade[i] = Image(_frame, "Shade", null, Shade);
                _shade[i].raycastTarget = false;
            }
            for (int i = 0; i < 4; i++)
            {
                _outline[i] = Image(_frame, "Outline", null, Amber);
                _outline[i].raycastTarget = false;
            }
            for (int i = 0; i < 8; i++)
            {
                _corners[i] = Image(_frame, "Corner", null, Amber);
                _corners[i].raycastTarget = false;
            }
            for (int i = 0; i < 4; i++)
            {
                _mark[i] = Image(_frame, "Mark", null, Amber);
                _mark[i].raycastTarget = false;
            }

            var box = Image(_frame, "Callout", panel, panel != null ? Color.white : new Color(0.07f, 0.09f, 0.11f, 0.97f));
            if (panel != null)
            {
                box.type = UnityEngine.UI.Image.Type.Sliced;
                box.pixelsPerUnitMultiplier = UiPixels.Multiplier;
            }
            _callout = box.rectTransform;
            _callout.anchorMin = _callout.anchorMax = _callout.pivot = new Vector2(0.5f, 0.5f);

            _title = Label(_callout, 36, Amber, TextAnchor.UpperLeft);
            Top(_title.rectTransform, Padding, 48f);
            _counter = Label(_callout, 22, Dim, TextAnchor.UpperRight);
            Top(_counter.rectTransform, Padding + 6f, 40f);
            _body = Label(_callout, 28, Ink, TextAnchor.UpperLeft);
            _body.horizontalOverflow = HorizontalWrapMode.Wrap;
            _body.lineSpacing = 1.15f;

            _skip = MakeButton(button, "SKIP", 150f, Skip);
            _back = MakeButton(button, "BACK", 150f, () => Show(_index - 1));
            _next = MakeButton(button, "NEXT", 210f, () => Show(_index + 1));
            _nextLabel = _next.GetComponentInChildren<Text>();
        }

        Button MakeButton(Sprite sprite, string label, float width, Action action)
        {
            var image = Image(_callout, label, sprite, sprite != null ? Color.white : new Color(0.2f, 0.21f, 0.23f));
            if (sprite != null)
            {
                image.type = UnityEngine.UI.Image.Type.Sliced;
                image.pixelsPerUnitMultiplier = UiPixels.Multiplier;
            }
            var rect = image.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 0f);
            rect.sizeDelta = new Vector2(width, ButtonHeight);
            var button = image.gameObject.AddComponent<Button>();
            var colors = button.colors;
            colors.normalColor = new Color(0.75f, 0.8f, 0.8f);
            colors.highlightedColor = colors.selectedColor = Color.white;
            colors.pressedColor = new Color(0.7f, 0.6f, 0.4f);
            button.colors = colors;
            // The selected button gets the thin amber frame the menus use.
            var mark = new GameObject("Selected", typeof(RectTransform));
            mark.transform.SetParent(rect, false);
            Stretch((RectTransform)mark.transform);
            foreach (var (min, max, offsetMin, offsetMax) in new[]
            {
                (new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -Edge), Vector2.zero),
                (new Vector2(0f, 0f), new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, Edge)),
                (new Vector2(0f, 0f), new Vector2(0f, 1f), Vector2.zero, new Vector2(Edge, 0f)),
                (new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-Edge, 0f), Vector2.zero),
            })
            {
                var side = Image(mark.transform, "Edge", null, Amber);
                side.raycastTarget = false;
                side.rectTransform.anchorMin = min;
                side.rectTransform.anchorMax = max;
                side.rectTransform.offsetMin = offsetMin;
                side.rectTransform.offsetMax = offsetMax;
            }
            image.gameObject.AddComponent<SelectedMark>().Mark = mark;
            button.onClick.AddListener(() =>
            {
                Sound.GameAudio.PlayUi(Sound.GameAudio.Library?.uiConfirm);
                action();
            });
            var text = Label(rect, 28, Color.white, TextAnchor.MiddleCenter);
            text.text = label;
            Stretch(text.rectTransform);
            return button;
        }

        // ---------- Steps ----------

        void Show(int index)
        {
            if (index >= _steps.Count)
            {
                Finish();
                return;
            }
            index = Mathf.Max(0, index);
            _index = index;
            var step = _steps[index];
            step.enter?.Invoke();
            _title.text = step.title;
            _counter.text = $"{index + 1}/{_steps.Count}";
            _back.gameObject.SetActive(index > 0);
            _nextLabel.text = index == _steps.Count - 1 ? "GOT IT" : "NEXT";
            _lastBody = null;
            Layout();
            Select(_next);
        }

        void Skip()
        {
            Sound.GameAudio.PlayUi(Sound.GameAudio.Library?.uiBack);
            Finish();
        }

        void Finish()
        {
            var done = _done;
            _done = null;
            Destroy(gameObject);
            Current = null;
            done?.Invoke();
        }

        /// <summary>The label on the last step's NEXT button (GOT IT by default).</summary>
        public string LastLabel { get; set; } = "GOT IT";

        void Layout()
        {
            if (_index < 0)
            {
                return;
            }
            var step = _steps[_index];
            string body = Keys(step.body);
            if (body == _lastBody && _callout.sizeDelta.x > 0f && _measuredAt == Screen.width * 100000 + Screen.height)
            {
                PlaceAll(step);
                return;
            }
            _lastBody = body;
            _measuredAt = Screen.width * 100000 + Screen.height;
            if (_index == _steps.Count - 1)
            {
                _nextLabel.text = LastLabel;
            }
            _body.text = body;
            float inner = CalloutWidth - 2f * Padding;
            var bodyRect = _body.rectTransform;
            bodyRect.anchorMin = bodyRect.anchorMax = bodyRect.pivot = new Vector2(0f, 1f);
            bodyRect.sizeDelta = new Vector2(inner, 0f);
            float bodyHeight = Mathf.Ceil(LayoutUtility.GetPreferredHeight(bodyRect)) + 8f;
            bodyRect.sizeDelta = new Vector2(inner, bodyHeight);
            bodyRect.anchoredPosition = new Vector2(Padding, -(Padding + 62f));
            float height = Padding + 62f + bodyHeight + 24f + ButtonHeight + Padding;
            _callout.sizeDelta = new Vector2(CalloutWidth, height);

            // SKIP on the left, BACK and NEXT on the right.
            Place(_skip, Padding);
            float nextWidth = ((RectTransform)_next.transform).sizeDelta.x;
            Place(_next, CalloutWidth - Padding - nextWidth);
            Place(_back, CalloutWidth - Padding - nextWidth - 16f - ((RectTransform)_back.transform).sizeDelta.x);
            Navigate();
            PlaceAll(step);
        }

        void Place(Button button, float x) => ((RectTransform)button.transform).anchoredPosition = new Vector2(x, Padding);

        void Navigate()
        {
            var order = new List<Selectable> { _skip };
            if (_back.gameObject.activeSelf)
            {
                order.Add(_back);
            }
            order.Add(_next);
            for (int i = 0; i < order.Count; i++)
            {
                order[i].navigation = new Navigation
                {
                    mode = Navigation.Mode.Explicit,
                    selectOnLeft = order[(i + order.Count - 1) % order.Count],
                    selectOnRight = order[(i + 1) % order.Count],
                };
            }
        }

        /// <summary>The cut-out over the step's target and the callout beside it (or centred when there's no target).</summary>
        void PlaceAll(Step step)
        {
            var frame = _frame.rect;
            Rect? found = step.target?.Invoke(_frame);
            bool has = found.HasValue && found.Value.width > 1f && found.Value.height > 1f;
            Rect hole = has ? Pad(found.Value, 8f) : new Rect(0f, 0f, 0f, 0f);
            if (has)
            {
                hole = Rect.MinMaxRect(Mathf.Max(hole.xMin, frame.xMin), Mathf.Max(hole.yMin, frame.yMin),
                    Mathf.Min(hole.xMax, frame.xMax), Mathf.Min(hole.yMax, frame.yMax));
            }

            // Four shade blocks around the hole (all the frame when there's none).
            if (has)
            {
                SetRect(_shade[0], Rect.MinMaxRect(frame.xMin, hole.yMax, frame.xMax, frame.yMax));   // above
                SetRect(_shade[1], Rect.MinMaxRect(frame.xMin, frame.yMin, frame.xMax, hole.yMin));   // below
                SetRect(_shade[2], Rect.MinMaxRect(frame.xMin, hole.yMin, hole.xMin, hole.yMax));     // left
                SetRect(_shade[3], Rect.MinMaxRect(hole.xMax, hole.yMin, frame.xMax, hole.yMax));     // right
            }
            else
            {
                SetRect(_shade[0], frame);
                for (int i = 1; i < 4; i++)
                {
                    SetRect(_shade[i], Rect.zero);
                }
            }
            // The amber outline just inside the hole, and heavier corner brackets.
            for (int i = 0; i < 4; i++)
            {
                _outline[i].enabled = has;
            }
            for (int i = 0; i < 8; i++)
            {
                _corners[i].enabled = has;
            }
            if (has)
            {
                SetRect(_outline[0], Rect.MinMaxRect(hole.xMin, hole.yMax - Edge, hole.xMax, hole.yMax));
                SetRect(_outline[1], Rect.MinMaxRect(hole.xMin, hole.yMin, hole.xMax, hole.yMin + Edge));
                SetRect(_outline[2], Rect.MinMaxRect(hole.xMin, hole.yMin, hole.xMin + Edge, hole.yMax));
                SetRect(_outline[3], Rect.MinMaxRect(hole.xMax - Edge, hole.yMin, hole.xMax, hole.yMax));
                float len = Mathf.Min(32f, hole.width / 3f, hole.height / 3f) + 2f * Edge, t = 2f * Edge;
                int c = 0;
                foreach (var (x, y, sx, sy) in new[] { (hole.xMin, hole.yMin, 1f, 1f), (hole.xMax, hole.yMin, -1f, 1f), (hole.xMin, hole.yMax, 1f, -1f), (hole.xMax, hole.yMax, -1f, -1f) })
                {
                    float ox = x - sx * Edge, oy = y - sy * Edge;
                    SetRect(_corners[c++], Span(ox, oy, ox + sx * len, oy + sy * t));
                    SetRect(_corners[c++], Span(ox, oy, ox + sx * t, oy + sy * len));
                }
            }

            // The second thing the step is about, outlined over the shade.
            Rect? marked = step.mark?.Invoke(_frame);
            for (int i = 0; i < 4; i++)
            {
                _mark[i].enabled = marked.HasValue;
            }
            if (marked.HasValue)
            {
                var m = Pad(marked.Value, 6f);
                SetRect(_mark[0], Rect.MinMaxRect(m.xMin, m.yMax - Edge, m.xMax, m.yMax));
                SetRect(_mark[1], Rect.MinMaxRect(m.xMin, m.yMin, m.xMax, m.yMin + Edge));
                SetRect(_mark[2], Rect.MinMaxRect(m.xMin, m.yMin, m.xMin + Edge, m.yMax));
                SetRect(_mark[3], Rect.MinMaxRect(m.xMax - Edge, m.yMin, m.xMax, m.yMax));
            }

            _callout.anchoredPosition = has ? CalloutPlace(frame, hole, marked) : frame.center;
        }

        /// <summary>
        /// Where the callout goes: beside the hole on a side with room for it, clear of the step's marked spot; the
        /// side with the most room wins. Each side is tried lined up with the hole and slid to either end of it.
        /// </summary>
        Vector2 CalloutPlace(Rect frame, Rect hole, Rect? marked)
        {
            var size = _callout.sizeDelta;
            Vector2 half = size / 2f;
            Rect avoid = marked.HasValue ? Pad(marked.Value, 20f) : Rect.zero;
            var sides = new (float room, Vector2 at, bool vertical)[]
            {
                (frame.xMax - hole.xMax - Gap - Margin - size.x, new Vector2(hole.xMax + Gap + half.x, hole.center.y), true),
                (hole.xMin - frame.xMin - Gap - Margin - size.x, new Vector2(hole.xMin - Gap - half.x, hole.center.y), true),
                (frame.yMax - hole.yMax - Gap - Margin - size.y, new Vector2(hole.center.x, hole.yMax + Gap + half.y), false),
                (hole.yMin - frame.yMin - Gap - Margin - size.y, new Vector2(hole.center.x, hole.yMin - Gap - half.y), false),
            };
            // Most room first; but a wide, flat target low on the screen (the row of HUD plates) gets its callout
            // above it, where it can't cover the plates next to it, whenever there's room there.
            bool flat = hole.width > 2f * hole.height && hole.yMin < frame.yMin + frame.height * 0.25f;
            System.Array.Sort(sides, (a, b) =>
            {
                bool fitA = a.room >= 0f, fitB = b.room >= 0f;
                if (fitA != fitB)
                {
                    return fitA ? -1 : 1;
                }
                if (flat && fitA && a.vertical != b.vertical)
                {
                    return a.vertical ? 1 : -1;
                }
                return b.room.CompareTo(a.room);
            });
            Vector2 Clamp(Vector2 c) => new(
                Mathf.Clamp(c.x, frame.xMin + Margin + half.x, frame.xMax - Margin - half.x),
                Mathf.Clamp(c.y, frame.yMin + Margin + half.y, frame.yMax - Margin - half.y));
            foreach (var (room, at, vertical) in sides)
            {
                if (room < 0f && sides[0].room >= 0f)
                {
                    continue;
                }
                var tries = vertical
                    ? new[] { at, new Vector2(at.x, hole.yMax - half.y), new Vector2(at.x, hole.yMin + half.y) }
                    : new[] { at, new Vector2(hole.xMin + half.x, at.y), new Vector2(hole.xMax - half.x, at.y) };
                foreach (var t in tries)
                {
                    var c = Clamp(t);
                    if (!marked.HasValue || !new Rect(c - half, size).Overlaps(avoid))
                    {
                        return c;
                    }
                }
            }
            return Clamp(sides[0].at);
        }

        static Rect Span(float x0, float y0, float x1, float y1) => Rect.MinMaxRect(Mathf.Min(x0, x1), Mathf.Min(y0, y1), Mathf.Max(x0, x1), Mathf.Max(y0, y1));

        static Rect Pad(Rect r, float by) => Rect.MinMaxRect(r.xMin - by, r.yMin - by, r.xMax + by, r.yMax + by);

        static void SetRect(Image image, Rect r)
        {
            var rect = image.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = Vector2.zero;
            rect.anchoredPosition = r.position;
            rect.sizeDelta = new Vector2(Mathf.Max(0f, r.width), Mathf.Max(0f, r.height));
        }

        // ---------- Input ----------

        void Update()
        {
            // The device last used decides how keys are named.
            var pad = Gamepad.current;
            if (pad != null && (pad.wasUpdatedThisFrame && (pad.leftStick.ReadValue().sqrMagnitude > 0.25f || pad.rightStick.ReadValue().sqrMagnitude > 0.25f
                || pad.buttonSouth.wasPressedThisFrame || pad.buttonEast.wasPressedThisFrame || pad.dpad.ReadValue().sqrMagnitude > 0.25f || pad.startButton.wasPressedThisFrame)))
            {
                _pad = true;
            }
            else if ((Keyboard.current != null && Keyboard.current.anyKey.wasPressedThisFrame)
                || (Mouse.current != null && (Mouse.current.delta.ReadValue().sqrMagnitude > 4f || Mouse.current.leftButton.wasPressedThisFrame)))
            {
                _pad = false;
            }

            // The key that opened the tour must not also close it. Either player can skip it or go back (local co-op);
            // NEXT is a button, which any pad or the keyboard presses through the event system.
            if (Time.frameCount > _openedFrame + 1)
            {
                if (GameInput.AnyPausePressed)
                {
                    Skip();
                    return;
                }
                if (GameInput.AnyCancelPressed && _index > 0)
                {
                    Sound.GameAudio.PlayUi(Sound.GameAudio.Library?.uiBack);
                    Show(_index - 1);
                    return;
                }
            }
            // Whatever the screen underneath does (a page rebuilt, a mouse click on the shade), the tour keeps the selection.
            var es = EventSystem.current;
            if (es != null)
            {
                var selected = es.currentSelectedGameObject;
                if (selected == null || !selected.transform.IsChildOf(transform))
                {
                    Select(_next);
                }
            }
            // Keys follow the device; things on the screen may move (the night camera, a resized window).
            Layout();
        }

        static void Select(Selectable selectable)
        {
            if (EventSystem.current != null && selectable != null)
            {
                EventSystem.current.SetSelectedGameObject(selectable.gameObject);
            }
        }

        static readonly Regex KeyToken = new(@"\{(\w+)\}");

        /// <summary>{Action} replaced by its key on the device in use, in amber brackets.</summary>
        string Keys(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return "";
            }
            // Local co-op: each player's own key, player 1's first ("[P1 Q] [P2 LB]"), or one when they're the same.
            GameInput other = null;
            if (Marines.CoopPlayers.IsCoop)
            {
                foreach (var input in GameInput.All)
                {
                    if (input != _input && input.isActiveAndEnabled)
                    {
                        other = input;
                    }
                }
            }
            return KeyToken.Replace(text, m =>
            {
                string action = m.Groups[1].Value;
                if (other != null && _input != null)
                {
                    string key1 = _input.Prompt(action), key2 = other.Prompt(action);
                    if (key1 != key2)
                    {
                        return string.IsNullOrEmpty(key1) && string.IsNullOrEmpty(key2) ? ""
                            : $"<color=#f2a33a>[P1 {key1}] [P2 {key2}]</color>";
                    }
                }
                string key = _input != null ? _input.Prompt(action, _pad) : "";
                return string.IsNullOrEmpty(key) ? "" : $"<color=#f2a33a>[{key}]</color>";
            });
        }

        // ---------- Targets ----------

        /// <summary>The rect (in <paramref name="frame"/>'s local space) covering UI elements on any screen-space overlay canvas.</summary>
        public static Rect? Around(RectTransform frame, params RectTransform[] targets)
        {
            Rect? all = null;
            var corners = new Vector3[4];
            foreach (var target in targets)
            {
                if (target == null || !target.gameObject.activeInHierarchy)
                {
                    continue;
                }
                target.GetWorldCorners(corners);
                foreach (var corner in corners)
                {
                    RectTransformUtility.ScreenPointToLocalPointInRectangle(frame, corner, null, out var local);
                    all = all.HasValue ? Rect.MinMaxRect(Mathf.Min(all.Value.xMin, local.x), Mathf.Min(all.Value.yMin, local.y),
                        Mathf.Max(all.Value.xMax, local.x), Mathf.Max(all.Value.yMax, local.y)) : new Rect(local, Vector2.zero);
                }
            }
            return all;
        }

        /// <summary>The rect (in <paramref name="frame"/>'s local space) covering a part of the world, seen through a
        /// camera that shows the whole picture.</summary>
        public static Rect? Around(RectTransform frame, Camera camera, Bounds world)
        {
            if (camera == null)
            {
                return null;
            }
            var size = frame.rect.size;
            Vector2 lo = camera.WorldToViewportPoint(world.min), hi = camera.WorldToViewportPoint(world.max);
            lo = Vector2.Scale(lo - new Vector2(0.5f, 0.5f), size);
            hi = Vector2.Scale(hi - new Vector2(0.5f, 0.5f), size);
            return Rect.MinMaxRect(Mathf.Min(lo.x, hi.x), Mathf.Min(lo.y, hi.y), Mathf.Max(lo.x, hi.x), Mathf.Max(lo.y, hi.y));
        }

        // ---------- Building blocks ----------

        static Sprite Sliced(Sprite sprite, int border)
        {
            if (sprite == null)
            {
                return null;
            }
            var sides = sprite.border != Vector4.zero ? sprite.border : new Vector4(border, border, border, border);
            return Sprite.Create(sprite.texture, sprite.rect, new Vector2(0.5f, 0.5f), sprite.pixelsPerUnit, 0, SpriteMeshType.FullRect, sides);
        }

        static Image Image(Transform parent, string name, Sprite sprite, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var image = go.AddComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            return image;
        }

        static Text Label(Transform parent, int size, Color color, TextAnchor anchor)
        {
            var go = new GameObject("Text", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var text = go.AddComponent<Text>();
            GameFont.Apply(text, size);
            text.color = color;
            text.alignment = anchor;
            text.supportRichText = true;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            var outline = go.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.75f);
            outline.effectDistance = new Vector2(2f, -2f);
            return text;
        }

        static void Top(RectTransform rect, float top, float height)
        {
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.offsetMin = new Vector2(Padding, -top - height);
            rect.offsetMax = new Vector2(-Padding, -top);
        }

        static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }
    }
}
