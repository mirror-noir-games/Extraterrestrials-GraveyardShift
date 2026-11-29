using System.Collections.Generic;
using GraveyardShift.Marines;
using UnityEngine;
using UnityEngine.UI;

namespace GraveyardShift.UI
{
    /// <summary>
    /// The squad order menu (C / D-pad up during a night): a column of orders above each squad card and an ALL column
    /// above the colony status panel. Left / Right (or 1-3) picks a marine, Up / Down an order, Enter / Space / (A)
    /// gives it, Esc / (B) / C closes. Time runs slow while it's open (in single player; in local co-op it keeps running)
    /// and the opener's marine stands still. Either player can open it, with their own controls. Built in code on the
    /// HUD canvas; the builder supplies the column positions and the plate art.
    /// </summary>
    public class OrderMenu : MonoBehaviour
    {
        [SerializeField] GameInput _input;
        [SerializeField] Squad _squad;
        [SerializeField] Sprite _plate;
        [Tooltip("Left edge of each column in reference units (three marine columns, then ALL), and the column width.")]
        [SerializeField] float[] _columnX = { 16f, 360f, 704f, 1048f };
        [SerializeField] float[] _columnWidth = { 332f, 332f, 332f, 324f };
        [SerializeField] float _bottom = 192f;
        [SerializeField, Range(0.05f, 1f)] float _timeScale = 0.25f;
        [Tooltip("Bottom of the columns while the screen is split (above the colony panel and the AI marine's card).")]
        [SerializeField] float _splitBottom = 300f;

        static readonly MarineAI.Order[] Orders =
            { MarineAI.Order.Post, MarineAI.Order.GuardShelter, MarineAI.Order.GuardGenerator, MarineAI.Order.Follow, MarineAI.Order.Hold };
        static readonly string[] OrderNames = { "POST", "GUARD SHELTER", "GUARD GENERATOR", "FOLLOW ME", "HOLD HERE" };

        static readonly Color Amber = new(0.95f, 0.64f, 0.23f);
        static readonly Color Ink = new(0.86f, 0.89f, 0.88f);
        static readonly Color Dim = new(0.42f, 0.45f, 0.46f);
        static readonly Color Cursor = new(0.95f, 0.64f, 0.23f, 0.28f);

        const int AllColumn = 3;
        const float RowHeight = 30f, Inset = 30f, TitleHeight = 40f;

        public static bool IsOpen => OpenedBy != null;
        /// <summary>The player input that opened the menu (and drives it), or null while it's closed.</summary>
        public static GameInput OpenedBy { get; private set; }
        /// <summary>The frame the menu was closed with Esc, so the same press doesn't also open the pause menu.</summary>
        public static int ClosedFrame { get; private set; } = -1;

        GameObject _root;
        readonly List<Image> _plates = new();
        readonly List<Text> _titles = new();
        readonly List<Text[]> _rows = new();
        readonly List<Image[]> _cursors = new();
        int _column, _row;
        Vector2 _lastNav;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            OpenedBy = null;
            ClosedFrame = -1;
        }

        static OrderMenu s_instance;

        void Awake()
        {
            s_instance = this;
            Build();
        }

        void OnDisable()
        {
            if (IsOpen)
            {
                Close(false);
            }
        }

        /// <summary>
        /// Closes the menu without an order: the other co-op player paused, or player 2 joined (no slow motion with two
        /// players).
        /// </summary>
        public static void CloseIfOpen()
        {
            if (IsOpen && s_instance != null)
            {
                s_instance.Close(false);
            }
        }

        void Build()
        {
            _root = new GameObject("Order Menu", typeof(RectTransform));
            _root.transform.SetParent(transform, false);
            var rootRect = (RectTransform)_root.transform;
            rootRect.anchorMin = Vector2.zero;
            rootRect.anchorMax = Vector2.one;
            rootRect.offsetMin = rootRect.offsetMax = Vector2.zero;
            float height = Inset * 2f + TitleHeight + Orders.Length * RowHeight;
            for (int c = 0; c < _columnX.Length; c++)
            {
                var plate = new GameObject($"Column {c + 1}", typeof(RectTransform)).AddComponent<Image>();
                plate.transform.SetParent(_root.transform, false);
                plate.sprite = _plate;
                plate.type = Image.Type.Sliced;
                plate.pixelsPerUnitMultiplier = UiPixels.Multiplier;
                plate.raycastTarget = false;
                var r = plate.rectTransform;
                r.anchorMin = r.anchorMax = r.pivot = Vector2.zero;
                r.anchoredPosition = new Vector2(_columnX[c], _bottom);
                r.sizeDelta = new Vector2(_columnWidth[c], height);
                _plates.Add(plate);

                var title = Label(plate.transform, "", TextAnchor.UpperLeft, 22);
                Place(title.rectTransform, Inset, -Inset + 2f, _columnWidth[c] - 2f * Inset, TitleHeight);
                _titles.Add(title);

                var rows = new Text[Orders.Length];
                var cursors = new Image[Orders.Length];
                for (int o = 0; o < Orders.Length; o++)
                {
                    float y = -Inset - TitleHeight - o * RowHeight;
                    var cursor = new GameObject("Cursor", typeof(RectTransform)).AddComponent<Image>();
                    cursor.transform.SetParent(plate.transform, false);
                    cursor.color = Cursor;
                    cursor.raycastTarget = false;
                    Place(cursor.rectTransform, Inset - 6f, y + 2f, _columnWidth[c] - 2f * Inset + 12f, RowHeight);
                    cursors[o] = cursor;
                    rows[o] = Label(plate.transform, OrderNames[o], TextAnchor.MiddleLeft, 18);
                    Place(rows[o].rectTransform, Inset, y, _columnWidth[c] - 2f * Inset, RowHeight);
                }
                _rows.Add(rows);
                _cursors.Add(cursors);
            }
            _root.SetActive(false);
        }

        static Text Label(Transform parent, string content, TextAnchor anchor, int size)
        {
            var go = new GameObject("Text", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var text = go.AddComponent<Text>();
            GameFont.Apply(text, size);
            text.text = content;
            text.alignment = anchor;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            go.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.8f);
            return text;
        }

        static void Place(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(width, height);
        }

        void Update()
        {
            var night = NightController.Instance;
            if (_input == null || _squad == null || night == null)
            {
                return;
            }
            // The player who opened it left (local co-op): their input is gone, so the menu closes.
            if (!IsOpen && _root != null && _root.activeSelf)
            {
                Close(false);
            }
            if (!IsOpen)
            {
                if (night.Current != NightController.State.Playing || Time.timeScale <= 0f || !AnyOrderable())
                {
                    return;
                }
                foreach (var player in _squad.Players)
                {
                    if (player.Input != null && player.Input.OrdersPressed)
                    {
                        Open(player.Input);
                        break;
                    }
                }
                return;
            }
            var input = OpenedBy;
            if (night.Current != NightController.State.Playing)
            {
                Close(false);
                return;
            }

            // D-pad up also opens the menu; while it's open it only moves the cursor.
            bool padUp = input.NavigatePad.y > 0.5f;
            if (input.CancelPressed || (input.OrdersPressed && !padUp))
            {
                Close(true);
                return;
            }
            int slot = input.SelectedMarineSlot;
            if (slot >= 0 && slot < AllColumn && Orderable(slot))
            {
                _column = slot;
                _row = CurrentRow(_column);
            }
            Vector2 nav = input.Move + input.NavigatePad;
            int dx = Step(nav.x, _lastNav.x), dy = Step(nav.y, _lastNav.y);
            _lastNav = nav;
            if (dx != 0)
            {
                MoveColumn(dx);
            }
            if (dy != 0)
            {
                _row = (_row - dy + Orders.Length) % Orders.Length;
            }
            if (input.ConfirmPressed)
            {
                Give();
                Close(false);
                return;
            }
            Refresh();
        }

        /// <summary>+1 / -1 on the frame a direction is pushed past halfway, 0 otherwise.</summary>
        static int Step(float now, float before) => now > 0.5f && before <= 0.5f ? 1 : now < -0.5f && before >= -0.5f ? -1 : 0;

        Marine MarineAt(int column) => column < _squad.Members.Count ? _squad.Members[column] : null;

        bool Orderable(int column)
        {
            if (column == AllColumn)
            {
                // In co-op one AI marine is usual; ALL only shows when there are at least two to order.
                return World.SplitScreen.Active ? OrderableCount() >= 2 : AnyOrderable();
            }
            var marine = MarineAt(column);
            return marine != null && !marine.Health.IsDead && !marine.IsControlled;
        }

        int OrderableCount()
        {
            int count = 0;
            for (int i = 0; i < AllColumn; i++)
            {
                if (Orderable(i))
                {
                    count++;
                }
            }
            return count;
        }

        bool AnyOrderable()
        {
            for (int i = 0; i < AllColumn; i++)
            {
                if (Orderable(i))
                {
                    return true;
                }
            }
            return false;
        }

        int CurrentRow(int column)
        {
            var ai = column < AllColumn ? MarineAt(column)?.GetComponent<MarineAI>() : null;
            return ai != null ? System.Array.IndexOf(Orders, ai.CurrentOrder) : 0;
        }

        void MoveColumn(int direction)
        {
            for (int step = 1; step <= _columnX.Length; step++)
            {
                int c = (_column + direction * step + _columnX.Length * 4) % _columnX.Length;
                if (Orderable(c))
                {
                    _column = c;
                    _row = CurrentRow(c);
                    return;
                }
            }
        }

        void Open(GameInput input)
        {
            OpenedBy = input;
            _root.SetActive(true);
            _lastNav = input.Move + input.NavigatePad;
            // Start on the first marine you can order.
            _column = -1;
            MoveColumn(1);
            // Slow motion only when one person is playing; two players share the clock.
            if (!Marines.CoopPlayers.IsCoop)
            {
                Time.timeScale = _timeScale;
            }
            Refresh();
        }

        void Close(bool cancelled)
        {
            OpenedBy = null;
            if (cancelled)
            {
                ClosedFrame = Time.frameCount;
            }
            if (_root != null)
            {
                _root.SetActive(false);
            }
            if (Time.timeScale > 0f)
            {
                Time.timeScale = 1f;
            }
        }

        /// <summary>The player (0 or 1) whose input this is; 0 when unknown.</summary>
        int PlayerIndexOf(GameInput input)
        {
            foreach (var player in _squad.Players)
            {
                if (player.Input == input)
                {
                    return player.Index;
                }
            }
            return 0;
        }

        void Give()
        {
            var order = Orders[_row];
            bool announced = false;
            for (int i = 0; i < AllColumn; i++)
            {
                if ((_column == AllColumn || _column == i) && Orderable(i))
                {
                    var ai = MarineAt(i).GetComponent<MarineAI>();
                    ai.FollowPlayer = PlayerIndexOf(OpenedBy);
                    ai.GiveOrder(order, !announced);
                    announced = true;
                }
            }
        }

        /// <summary>
        /// Single player: a column above each squad card and ALL above the colony panel. Split screen (co-op): only the
        /// AI marines' columns (and ALL for two or more), centred between the two views above the bottom-centre panels.
        /// </summary>
        bool Visible(int c) => World.SplitScreen.Active ? Orderable(c) : c == AllColumn || MarineAt(c) != null;

        void Layout()
        {
            bool split = World.SplitScreen.Active;
            float total = 0f;
            for (int c = 0; c < _plates.Count; c++)
            {
                if (split && Visible(c))
                {
                    total += _columnWidth[c] + 12f;
                }
            }
            // Centred on the HUD frame, which is wider than 1920 on an ultrawide screen.
            var frame = _plates.Count > 0 ? _plates[0].rectTransform.parent as RectTransform : null;
            float centre = frame != null && frame.rect.width > 0f ? frame.rect.width * 0.5f : 960f;
            float x = centre - (total - 12f) * 0.5f;
            for (int c = 0; c < _plates.Count; c++)
            {
                var r = _plates[c].rectTransform;
                if (!split)
                {
                    r.anchoredPosition = new Vector2(_columnX[c], _bottom);
                }
                else if (Visible(c))
                {
                    r.anchoredPosition = new Vector2(x, Mathf.Max(_splitBottom, NightHud.SplitMenuBottom));
                    x += _columnWidth[c] + 12f;
                }
            }
        }

        void Refresh()
        {
            Layout();
            for (int c = 0; c < _plates.Count; c++)
            {
                bool usable = Orderable(c);
                bool selected = c == _column;
                var marine = c < AllColumn ? MarineAt(c) : null;
                _plates[c].gameObject.SetActive(Visible(c));
                _plates[c].color = selected ? new Color(1f, 0.86f, 0.4f) : Color.white;
                _titles[c].text = c == AllColumn ? "ALL" : marine == null ? "" : marine.Health.IsDead ? $"{c + 1} KIA" : marine.IsControlled ? (Marines.CoopPlayers.IsCoop ? $"{c + 1} P{marine.ControlledBy + 1}" : $"{c + 1} YOU") : $"{c + 1} {Surname(marine.DisplayName)}";
                _titles[c].color = usable ? (selected ? Amber : Ink) : Dim;
                var ai = marine != null ? marine.GetComponent<MarineAI>() : null;
                for (int o = 0; o < Orders.Length; o++)
                {
                    bool current = ai != null && usable && ai.CurrentOrder == Orders[o];
                    _rows[c][o].text = (current ? "> " : "  ") + OrderNames[o];
                    _rows[c][o].color = !usable ? Dim : current ? Amber : Ink;
                    _cursors[c][o].enabled = selected && o == _row;
                }
            }
        }

        static string Surname(string displayName)
        {
            int space = displayName.LastIndexOf(' ');
            return (space >= 0 ? displayName.Substring(space + 1) : displayName).ToUpperInvariant();
        }
    }
}
