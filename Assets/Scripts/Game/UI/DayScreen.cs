using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace GraveyardShift.UI
{
    /// <summary>
    /// The day-shift screen: a status bar across the top (with tonight's forecast), last night's report on one line
    /// under it, and on the right a panel with the page tabs, the page's rows and a hint line for the selected row.
    /// A row is a label with a buy chip, an option with arrows or a status; a section title; a marine card (post and
    /// both weapons, each its own stop); or a weapon card (shown two to a line). Rebuilt whenever something changes;
    /// keeps the selection across rebuilds so gamepad navigation doesn't jump.
    /// </summary>
    public class DayScreen : MonoBehaviour
    {
        public enum Kind { Buy, Choice, Info, Command, Primary, Section, Marine, Weapon }

        /// <summary>A marine card: portrait, name, health, trait chips, and the post and weapons to step through.</summary>
        public sealed class MarineCard
        {
            public Sprite portrait;
            /// <summary>Service stripes (veterancy), shown as chevrons on the portrait.</summary>
            public int stripes;
            public float health;
            public string healthText;
            public (string text, bool flaw)[] chips = Array.Empty<(string, bool)>();
            public string post;
            public Action<int> stepPost;
            public (Sprite icon, string label, Action<int> step) weapon1, weapon2;
            public string postHint, weaponHint;
        }

        /// <summary>A weapon card: icon, name, upgrade pips (filled = tiers bought), and what Submit buys.</summary>
        public sealed class WeaponCard
        {
            public Sprite icon;
            public int tier, maxTier;
            public bool owned;
        }

        /// <summary>A part of the map a row is about, outlined while the row is selected.</summary>
        public readonly struct Focus
        {
            public readonly Bounds bounds;
            public readonly string caption;

            public Focus(Bounds bounds, string caption)
            {
                this.bounds = bounds;
                this.caption = caption;
            }
        }

        /// <summary>One item of the status bar: a caption and a value (warnings in red). A big item shows its value
        /// large, followed by the caption ("DAY 4  7 NIGHTS TO EVAC"); the others show the caption first.</summary>
        public readonly struct Stat
        {
            public readonly string caption;
            public readonly string value;
            public readonly bool warn;
            public readonly bool big;
            /// <summary>A status colour for the value (good / low / critical), or none for the usual ink.</summary>
            public readonly Color? color;

            public Stat(string caption, string value, bool warn = false, bool big = false, Color? color = null)
            {
                this.caption = caption;
                this.value = value;
                this.warn = warn;
                this.big = big;
                this.color = color;
            }
        }

        public readonly struct Row
        {
            public readonly Kind kind;
            public readonly string label;
            /// <summary>Buy: the chip text (the price). Choice: the current option. Info: the status.</summary>
            public readonly string value;
            public readonly bool enabled;
            public readonly Action action;
            public readonly Action<int> step;
            public readonly string hint;
            public readonly Focus[] focus;
            /// <summary>A small picture before the label, or null.</summary>
            public readonly Sprite icon;
            /// <summary>The icon is drawn as it is, not on the lit screen used for the dark weapon silhouettes.</summary>
            public readonly bool plainIcon;
            /// <summary>A 10-cell health bar between the label and the chip (0-1), or below 0 for none.</summary>
            public readonly float meter;
            public readonly MarineCard marine;
            public readonly WeaponCard weapon;

            Row(Kind kind, string label, string value, bool enabled, Action action, Action<int> step, string hint, Focus[] focus,
                Sprite icon = null, bool plainIcon = false, float meter = -1f, MarineCard marine = null, WeaponCard weapon = null)
            {
                this.icon = icon;
                this.plainIcon = plainIcon;
                this.meter = meter;
                this.marine = marine;
                this.weapon = weapon;
                this.kind = kind;
                this.label = label;
                this.value = value;
                this.enabled = enabled;
                this.action = action;
                this.step = step;
                this.hint = hint;
                this.focus = focus ?? Array.Empty<Focus>();
            }

            /// <summary>A purchase: the chip shows the price, greyed out when it can't be bought.</summary>
            public static Row Buy(string label, string price, bool enabled, Action action, string hint = null, params Focus[] focus)
                => new(Kind.Buy, label, price, enabled && action != null, action, null, hint, focus);

            /// <summary>An option stepped with Left / Right (Submit steps forward).</summary>
            public static Row Choice(string label, string value, Action<int> step, string hint = null, params Focus[] focus)
                => new(Kind.Choice, label, value, step != null, step != null ? () => step(1) : null, step, hint, focus);

            /// <summary>A status that can't be changed, such as a built turret.</summary>
            public static Row Info(string label, string value, string hint = null, params Focus[] focus)
                => new(Kind.Info, label, value, false, null, null, hint, focus);

            public static Row Command(string label, bool enabled, Action action, string hint = null, bool primary = false)
                => new(primary ? Kind.Primary : Kind.Command, label, null, enabled && action != null, action, null, hint, null);

            /// <summary>The same row with an icon before the label (plain: drawn as it is, not on a lit screen).</summary>
            public Row WithIcon(Sprite sprite, bool plain = false) => new(kind, label, value, enabled, action, step, hint, focus, sprite, plain, meter, marine, weapon);

            /// <summary>The same row with a 10-cell health bar (0-1) before the chip.</summary>
            public Row WithMeter(float fraction) => new(kind, label, value, enabled, action, step, hint, focus, icon, plainIcon, Mathf.Clamp01(fraction), marine, weapon);

            /// <summary>A small amber title over a group of rows; not a stop for the selection.</summary>
            public static Row Section(string title) => new(Kind.Section, title, null, false, null, null, null, null);

            /// <summary>A marine's card: Left / Right on its post or a weapon slot steps it.</summary>
            public static Row Marine(string name, MarineCard card, params Focus[] focus) => new(Kind.Marine, name, null, true, null, null, card.postHint, focus, marine: card);

            /// <summary>A weapon card; Submit buys or upgrades. Consecutive weapon cards are shown two to a line.</summary>
            public static Row Weapon(string name, string chip, bool enabled, Action action, WeaponCard card, string hint)
                => new(Kind.Weapon, name, chip, enabled && action != null, action, null, hint, null, weapon: card);
        }

        // Flat, high-contrast colours so labels stay readable on any row.
        static readonly Color RowColor = new(0.10f, 0.12f, 0.14f, 0.96f);
        static readonly Color RowSelected = new(0.24f, 0.19f, 0.10f, 1f);
        /// <summary>The gap above the main command, so it doesn't sit right under Rest tonight.</summary>
        const float CommandGap = 22f;
        static readonly Color Amber = new(0.95f, 0.64f, 0.23f);
        static readonly Color Ink = new(0.93f, 0.94f, 0.92f);
        static readonly Color Dim = new(0.52f, 0.55f, 0.58f);
        static readonly Color Ready = new(0.55f, 0.82f, 0.58f);
        static readonly Color ChipText = new(0.09f, 0.06f, 0.02f);
        static readonly Color ChipOff = new(0.2f, 0.21f, 0.23f);
        static readonly Color Warn = new(0.95f, 0.4f, 0.32f);

        static readonly Color CardColor = new(0.07f, 0.09f, 0.11f, 0.96f);
        static readonly Color CellOff = new(0.15f, 0.17f, 0.22f);
        static readonly Color ChipLine = new(0.23f, 0.29f, 0.31f);
        static readonly Color FlawLine = new(0.42f, 0.23f, 0.2f);
        static readonly Color FlawText = new(0.94f, 0.64f, 0.61f);
        static readonly Color LitScreen = new(0.52f, 0.62f, 0.58f);

        // Fixed heights (min = preferred), so a full page never squeezes its rows and they sit in the same place on
        // every page; 36 / 30 so the fullest Colony page (three burrows open) still fits.
        const float SectionHeight = 30f;
        const float RowHeight = 36f, ChipWidth = 184f, ValueWidth = 320f, CardHeight = 112f, WeaponHeight = 100f;

        [SerializeField] GameObject _root;
        [Tooltip("The status bar across the top: its items are made here, left to right, with the forecast at the end.")]
        [SerializeField] RectTransform _bar;
        [SerializeField] Text _report;
        [SerializeField] Text _hint;
        [SerializeField] Button _buttonTemplate;
        [SerializeField] Transform _list;

        /// <summary>Every selectable stop, in navigation order (a card holds several), and whether it can be pressed.</summary>
        readonly List<DayRow> _rows = new();
        readonly List<bool> _enabled = new();
        /// <summary>Everything made under the list for this page (rows, cards, lines of weapon cards).</summary>
        readonly List<GameObject> _items = new();
        /// <summary>The page's rows between the tabs and the Rest / Start commands scroll in here when they don't fit
        /// (a full Colony page: five turret spots, the fence, burrows), so they never push the commands off the panel.</summary>
        ScrollRect _scroll;
        RectTransform _content;
        GameObject _lastSelected;
        /// <summary>"MORE ABOVE" / "MORE BELOW" over the scrolling area's edges while rows are hidden there.</summary>
        GameObject _moreAbove, _moreBelow;
        readonly List<GameObject> _barItems = new();
        /// <summary>What the bar shows, kept to lay it out again when the UI scale (and with it the font sizes) changes.</summary>
        IReadOnlyList<Stat> _barStats;
        string _barForecast;

        /// <summary>Raised when a greyed-out buy chip or card is pressed, with its chip text (e.g. "$150").</summary>
        public event Action<string> DisabledPressed;

        /// <summary>Raised when a row is selected, with the parts of the map it's about (empty for none).</summary>
        public event Action<Focus[]> Focused;
        /// <summary>The row last selected (by the gamepad, the keys or the mouse), kept across a rebuild of the list.</summary>
        int _focusedRow = -1;

        public bool IsOpen => _root.activeSelf;

        /// <summary>The next <see cref="Show"/> selects START again instead of the row last selected (after a tour).</summary>
        public void ForgetSelection() => _focusedRow = -1;

        /// <summary>Where the first items of the page's commands (Rest tonight, START) are in the list.</summary>
        int _commandsFrom = -1;

        // The parts of the screen the day shift's tour points at (GuidedTour).
        public RectTransform BarArea => _bar;
        public RectTransform TabArea => _items.Count > 0 && _items[0] != null ? (RectTransform)_items[0].transform : null;
        public RectTransform ListArea => _scroll != null ? (RectTransform)_scroll.transform : null;
        public RectTransform[] CommandArea
        {
            get
            {
                var area = new List<RectTransform>();
                for (int i = Mathf.Max(0, _commandsFrom); _commandsFrom >= 0 && i < _items.Count; i++)
                {
                    if (_items[i] != null)
                    {
                        area.Add((RectTransform)_items[i].transform);
                    }
                }
                return area.ToArray();
            }
        }

        Text _banner, _players;

        /// <summary>Local co-op: the line above the page tabs saying how many play and how player 2 joins or leaves.</summary>
        public void SetPlayers(string text, bool two)
        {
            if (_players == null)
            {
                _players = Label(_list.parent, "", TextAnchor.MiddleCenter, Dim);
                GameFont.Apply(_players, 18);
                var rect = _players.rectTransform;
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 1f);
                rect.anchoredPosition = new Vector2(0f, -86f);
                rect.sizeDelta = new Vector2(620f, 28f);
            }
            _players.text = text;
            _players.color = two ? Amber : Dim;
        }

        /// <summary>A line at the top of the panel: the difficulty (Hard's day-shift clock is under the map, <see cref="DayClockBanner"/>).</summary>
        public void SetBanner(string text, bool urgent = false)
        {
            if (_banner == null)
            {
                _banner = Label(_list.parent, "", TextAnchor.MiddleCenter, Amber);
                var rect = _banner.rectTransform;
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 1f);
                rect.anchoredPosition = new Vector2(0f, -54f);
                rect.sizeDelta = new Vector2(540f, 40f);
            }
            _banner.text = text;
            _banner.color = urgent ? Warn : Amber;
        }

        public void Show(IReadOnlyList<Stat> stats, string forecast, string report, IReadOnlyList<Row> rows)
        {
            // The row that was selected: the selected row itself, or the row a clicked chip or arrow sits on (a mouse click
            // on the chip selects the chip, not the row), or else the row last moved to. Without this, buying or repairing
            // something sent the selection to Start night shift.
            var current = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            var currentRow = current != null ? current.GetComponentInParent<DayRow>() : null;
            int selected = currentRow != null ? _rows.IndexOf(currentRow) : -1;
            if (selected < 0 && _focusedRow >= 0 && _focusedRow < _rows.Count)
            {
                selected = _focusedRow;
            }
            _root.SetActive(true);
            ShowBar(stats, forecast);
            _report.text = report;
            // A quest line on top makes it up to three lines, which still end above the map; and the hint line under the
            // buttons never takes their clicks.
            _report.verticalOverflow = VerticalWrapMode.Overflow;
            if (_hint != null)
            {
                _hint.raycastTarget = false;
            }
            if (_buttonTemplate != null)
            {
                _buttonTemplate.gameObject.SetActive(false);
            }

            foreach (var old in _items)
            {
                old.SetActive(false);
                old.transform.SetParent(null, false); // out of the layout now; destroyed at the end of the frame
                Destroy(old);
            }
            _items.Clear();
            _rows.Clear();
            _enabled.Clear();
            if (_scroll == null)
            {
                BuildScroll();
            }

            int firstCommandItem = -1;
            for (int i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                if (firstCommandItem < 0 && row.kind is Kind.Command or Kind.Primary && AllCommandsFrom(rows, i))
                {
                    firstCommandItem = _items.Count;
                }
                switch (row.kind)
                {
                    case Kind.Section:
                        _items.Add(MakeSection(row));
                        break;
                    case Kind.Marine:
                        _items.Add(MakeMarineCard(row));
                        break;
                    case Kind.Weapon:
                    {
                        // Two weapon cards to a line.
                        var line = Line(_list, WeaponHeight);
                        MakeWeaponCard(row, line.transform);
                        if (i + 1 < rows.Count && rows[i + 1].kind == Kind.Weapon)
                        {
                            MakeWeaponCard(rows[++i], line.transform);
                        }
                        _items.Add(line);
                        break;
                    }
                    default:
                        if (row.kind == Kind.Primary && i > 0 && rows[i - 1].kind == Kind.Command)
                        {
                            // Room between Rest tonight and the night shift, so they aren't pressed by mistake.
                            var gap = new GameObject("Gap", typeof(RectTransform));
                            gap.transform.SetParent(_list, false);
                            var gapElement = gap.AddComponent<LayoutElement>();
                            gapElement.preferredHeight = gapElement.minHeight = CommandGap;
                            _items.Add(gap);
                        }
                        _items.Add(MakeRow(row).gameObject);
                        break;
                }
            }
            // The tabs stay at the top and the commands at the bottom; everything between goes into the scrolling area.
            int end = firstCommandItem >= 0 ? firstCommandItem : _items.Count;
            _commandsFrom = end;
            for (int i = 1; i < end; i++)
            {
                _items[i].transform.SetParent(_content, false);
            }
            _scroll.transform.SetSiblingIndex(_items.Count > 0 ? 1 : 0);
            for (int i = end; i < _items.Count; i++)
            {
                _items[i].transform.SetAsLastSibling();
            }
            if (selected < 0)
            {
                _content.anchoredPosition = Vector2.zero;   // a new page starts at its top
            }
            _lastSelected = null;
            for (int i = 0; i < _rows.Count; i++)
            {
                _rows[i].navigation = new Navigation
                {
                    mode = Navigation.Mode.Explicit,
                    selectOnUp = _rows[(i + _rows.Count - 1) % _rows.Count],
                    selectOnDown = _rows[(i + 1) % _rows.Count],
                };
            }

            // Keep the selection where it was; otherwise start on the last stop that can be pressed
            // ("Start night shift", or "Rest tonight" when too exhausted to work).
            int index = selected >= 0 && selected < _rows.Count ? selected : -1;
            for (int i = _rows.Count - 1; index < 0 && i >= 0; i--)
            {
                if (_enabled[i])
                {
                    index = i;
                }
            }
            if (index >= 0 && EventSystem.current != null)
            {
                EventSystem.current.SetSelectedGameObject(null);
                EventSystem.current.SetSelectedGameObject(_rows[index].gameObject);
            }
        }

        /// <summary>
        /// The scrolling area between the tabs and the commands: it takes the space left (a flexible layout element), clips
        /// what doesn't fit (RectMask2D, which also stops hidden rows taking clicks) and scrolls with the mouse wheel; the
        /// selected row is kept in view when moving with the keyboard or a gamepad (LateUpdate).
        /// </summary>
        void BuildScroll()
        {
            var layout = _list.GetComponent<VerticalLayoutGroup>();
            layout.childControlHeight = true;
            layout.childForceExpandHeight = false;
            layout.childAlignment = TextAnchor.UpperCenter;
            var area = new GameObject("Scroll", typeof(RectTransform));
            area.transform.SetParent(_list, false);
            var element = area.AddComponent<LayoutElement>();
            element.flexibleHeight = 1f;
            element.minHeight = 0f;
            element.preferredHeight = 0f;
            area.AddComponent<RectMask2D>();
            _content = new GameObject("Rows", typeof(RectTransform)).GetComponent<RectTransform>();
            _content.SetParent(area.transform, false);
            _content.anchorMin = new Vector2(0f, 1f);
            _content.anchorMax = new Vector2(1f, 1f);
            _content.pivot = new Vector2(0.5f, 1f);
            _content.offsetMin = _content.offsetMax = Vector2.zero;
            var rows = _content.gameObject.AddComponent<VerticalLayoutGroup>();
            rows.spacing = layout.spacing;
            rows.childControlWidth = layout.childControlWidth;
            rows.childForceExpandWidth = layout.childForceExpandWidth;
            rows.childControlHeight = true;
            rows.childForceExpandHeight = false;
            rows.childAlignment = TextAnchor.UpperCenter;
            _content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            _scroll = area.AddComponent<ScrollRect>();
            _scroll.content = _content;
            _scroll.viewport = (RectTransform)area.transform;
            _scroll.horizontal = false;
            _scroll.vertical = true;
            _scroll.movementType = ScrollRect.MovementType.Clamped;
            _scroll.inertia = false;
            _scroll.scrollSensitivity = RowHeight;
            _moreAbove = MoreMark(area.transform, "MORE ABOVE", true);
            _moreBelow = MoreMark(area.transform, "MORE BELOW", false);
        }

        /// <summary>A thin dark strip with a small amber label along the top or bottom edge of the scrolling area.</summary>
        GameObject MoreMark(Transform area, string text, bool top)
        {
            var strip = new GameObject(text, typeof(RectTransform)).AddComponent<Image>();
            strip.transform.SetParent(area, false);
            strip.color = new Color(0.02f, 0.03f, 0.04f, 0.9f);
            strip.raycastTarget = false;
            var rect = strip.rectTransform;
            rect.anchorMin = new Vector2(0f, top ? 1f : 0f);
            rect.anchorMax = new Vector2(1f, top ? 1f : 0f);
            rect.pivot = new Vector2(0.5f, top ? 1f : 0f);
            rect.sizeDelta = new Vector2(0f, 22f);
            rect.anchoredPosition = Vector2.zero;
            var label = Label(strip.transform, text, TextAnchor.MiddleCenter, Amber);
            GameFont.Apply(label, 18);
            var labelRect = label.rectTransform;
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = labelRect.offsetMax = Vector2.zero;
            strip.gameObject.SetActive(false);
            return strip.gameObject;
        }

        /// <summary>Keeps a newly selected row inside the scrolling area, and marks the edges with rows hidden past them.</summary>
        void LateUpdate()
        {
            if (_scroll == null || !IsOpen || EventSystem.current == null)
            {
                return;
            }
            var viewport = (RectTransform)_scroll.transform;
            var selected = EventSystem.current.currentSelectedGameObject;
            if (selected != _lastSelected)
            {
                _lastSelected = selected;
                if (selected != null && selected.transform.IsChildOf(_content))
                {
                    // The page may have just been rebuilt: lay it out before measuring.
                    LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)_list);
                    KeepInView(viewport, (RectTransform)selected.transform);
                }
            }
            float hidden = _content.rect.height - viewport.rect.height;
            float at = _content.anchoredPosition.y;
            SetActive(_moreAbove, hidden > 1f && at > 1f);
            SetActive(_moreBelow, hidden > 1f && at < hidden - 1f);
        }

        static void SetActive(GameObject go, bool on)
        {
            if (go != null && go.activeSelf != on)
            {
                go.SetActive(on);
            }
        }

        void KeepInView(RectTransform viewport, RectTransform row)
        {
            var corners = new Vector3[4];
            row.GetWorldCorners(corners);
            float bottom = viewport.InverseTransformPoint(corners[0]).y, top = viewport.InverseTransformPoint(corners[1]).y;
            var view = viewport.rect;
            // Clear of the MORE ABOVE / MORE BELOW strips too.
            float viewTop = view.yMax - 24f, viewBottom = view.yMin + 24f;
            float shift = top > viewTop ? top - viewTop : bottom < viewBottom ? bottom - viewBottom : 0f;
            if (shift != 0f)
            {
                float most = Mathf.Max(0f, _content.rect.height - view.height);
                _content.anchoredPosition = new Vector2(0f, Mathf.Clamp(_content.anchoredPosition.y - shift, 0f, most));
            }
        }

        static bool AllCommandsFrom(IReadOnlyList<Row> rows, int start)
        {
            for (int i = start; i < rows.Count; i++)
            {
                if (rows[i].kind is not (Kind.Command or Kind.Primary))
                {
                    return false;
                }
            }
            return true;
        }

        void OnEnable() => UiScale.Changed += RelayBar;
        void OnDisable() => UiScale.Changed -= RelayBar;

        /// <summary>A new UI scale snaps the fonts to new sizes, so the bar's widths change: lay it out again.</summary>
        void RelayBar()
        {
            if (_barStats != null && _root != null && _root.activeSelf)
            {
                ShowBar(_barStats, _barForecast);
            }
        }

        /// <summary>One status bar item: its value and caption texts (either may be missing) in the order they read.</summary>
        sealed class BarItem
        {
            public Text first, second, caption, value;
            public float Width(bool stacked)
            {
                if (first == null || second == null)
                {
                    return (first ?? second).preferredWidth;
                }
                return stacked ? Mathf.Max(first.preferredWidth, second.preferredWidth)
                    : first.preferredWidth + PairGap + second.preferredWidth;
            }
        }

        const float PairGap = 10f, ItemGap = 30f, MinItemGap = 10f;

        /// <summary>
        /// The status bar: each item a value with its caption, left to right; the forecast chip at the end. When they
        /// don't all fit beside the chip, the gaps between items shrink (down to a third); if that isn't enough, the
        /// items with the longest captions put the caption above the value, one by one, until they fit (an endless
        /// shift's or the last night's long caption with tonight's weather, or a scale where the fonts snap larger).
        /// </summary>
        void ShowBar(IReadOnlyList<Stat> stats, string forecast)
        {
            _barStats = stats;
            _barForecast = forecast;
            foreach (var item in _barItems)
            {
                Destroy(item);
            }
            _barItems.Clear();
            if (_bar == null)
            {
                return;
            }
            float chipWidth = 0f;
            if (!string.IsNullOrEmpty(forecast))
            {
                // A chip at the right end: tonight's weather and what it does.
                var chip = Block(_bar, "Forecast", ChipLine);
                var rect = chip.rectTransform;
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1f, 0.5f);
                var inner = Block(chip.transform, "Inner", RowColor);
                Stretch(inner.rectTransform, Vector2.zero, Vector2.one, new Vector2(3f, 3f), new Vector2(-3f, -3f));
                var text = Label(chip.transform, forecast, TextAnchor.MiddleCenter, Amber);
                GameFont.Apply(text, 22);
                Stretch(text.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                rect.sizeDelta = new Vector2(text.preferredWidth + 40f, 44f);
                rect.anchoredPosition = new Vector2(-24f, 0f);
                _barItems.Add(chip.gameObject);
                chipWidth = rect.sizeDelta.x + 24f + 20f;
            }
            var items = new List<BarItem>();
            foreach (var stat in stats)
            {
                var item = new BarItem();
                if (!string.IsNullOrEmpty(stat.value))
                {
                    item.value = BarText(stat.value, stat.big ? 42 : 32, ValueColor(stat));
                }
                if (!string.IsNullOrEmpty(stat.caption))
                {
                    item.caption = BarText(stat.caption, 22, Dim);
                }
                item.first = stat.big ? item.value ?? item.caption : item.caption ?? item.value;
                item.second = item.first == item.value ? item.caption : item.value;
                if (item.first != null)
                {
                    items.Add(item);
                }
            }
            if (items.Count == 0)
            {
                return;
            }
            float room = _bar.rect.width - chipWidth - 30f;
            // Stack the longest captions first, until everything fits with the narrowest gaps (or all are stacked).
            var stackOrder = new List<BarItem>();
            foreach (var item in items)
            {
                if (item.caption != null && item.value != null)
                {
                    stackOrder.Add(item);
                }
            }
            stackOrder.Sort((a, b) => b.caption.preferredWidth.CompareTo(a.caption.preferredWidth));
            var stacked = new HashSet<BarItem>();
            float needed = Needed(items, stacked);
            for (int i = 0; i < stackOrder.Count && needed + MinItemGap * (items.Count - 1) > room; i++)
            {
                stacked.Add(stackOrder[i]);
                needed = Needed(items, stacked);
            }
            float gap = items.Count > 1 ? Mathf.Clamp((room - needed) / (items.Count - 1), MinItemGap, ItemGap) : ItemGap;
            float x = 30f;
            foreach (var item in items)
            {
                if (stacked.Contains(item))
                {
                    // Caption above, value below, the pair centred in the bar.
                    float captionHeight = item.caption.fontSize, valueHeight = item.value.fontSize, between = 2f;
                    float top = (captionHeight + between + valueHeight) / 2f;
                    PlaceStacked(item.caption, x, top, captionHeight, new Vector2(0f, 1f));
                    PlaceStacked(item.value, x, -top, valueHeight, Vector2.zero);
                    x += item.Width(true) + gap;
                }
                else
                {
                    x = PlaceBarText(item.first, x, item.second != null ? PairGap : gap);
                    if (item.second != null)
                    {
                        x = PlaceBarText(item.second, x, gap);
                    }
                }
            }
        }

        static float Needed(List<BarItem> items, HashSet<BarItem> stacked)
        {
            float total = 0f;
            foreach (var item in items)
            {
                total += item.Width(stacked.Contains(item));
            }
            return total;
        }

        /// <summary>One line of a stacked item: left at <paramref name="x"/>, its top or bottom edge (by the pivot) at <paramref name="y"/> from the bar's middle.</summary>
        static void PlaceStacked(Text text, float x, float y, float height, Vector2 pivot)
        {
            var rect = text.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 0.5f);
            rect.pivot = pivot;
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(text.preferredWidth + 4f, height + 2f);
            text.alignment = pivot.y > 0.5f ? TextAnchor.UpperLeft : TextAnchor.LowerLeft;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
        }

        static Color ValueColor(Stat stat) => stat.color ?? (stat.warn ? Warn : Ink);

        Text BarText(string content, int size, Color color)
        {
            var text = Label(_bar, content, TextAnchor.MiddleLeft, color);
            GameFont.Apply(text, size);
            _barItems.Add(text.gameObject);
            return text;
        }

        static float PlaceBarText(Text text, float x, float gapAfter)
        {
            var rect = text.rectTransform;
            rect.anchorMin = new Vector2(0f, 0f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 0.5f);
            float width = text.preferredWidth;
            rect.anchoredPosition = new Vector2(x, 0f);
            rect.sizeDelta = new Vector2(width + 4f, 0f);
            return x + width + gapAfter;
        }

        public void Hide()
        {
            _focusedRow = -1;   // a new day starts on its main command again
            _root.SetActive(false);
            Focused?.Invoke(Array.Empty<Focus>());
        }

        DayRow MakeRow(Row row)
        {
            var go = new GameObject(row.label, typeof(RectTransform));
            go.transform.SetParent(_list, false);
            ((RectTransform)go.transform).sizeDelta = new Vector2(0f, RowHeight);
            var rowElement = go.AddComponent<LayoutElement>();
            rowElement.preferredHeight = rowElement.minHeight = RowHeight;
            var background = go.AddComponent<Image>();
            var ui = go.AddComponent<DayRow>();
            ui.targetGraphic = background;
            bool primary = row.kind == Kind.Primary;
            var colors = ui.colors;
            background.color = Color.white;
            colors.normalColor = primary ? (row.enabled ? Amber * 0.8f : ChipOff) : RowColor;
            colors.highlightedColor = colors.normalColor;
            colors.selectedColor = primary ? (row.enabled ? Amber : ChipOff) : RowSelected;
            colors.pressedColor = primary ? Color.white : new Color(0.34f, 0.27f, 0.12f);
            colors.disabledColor = colors.normalColor;
            colors.colorMultiplier = 1f;
            colors.fadeDuration = 0.05f;
            SetColors(ui, colors);

            // An amber bar on the left marks the selected row.
            var accent = Block(go.transform, "Accent", primary ? ChipText : Amber);
            Stretch(accent.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0f), new Vector2(6f, 0f));
            accent.enabled = false;
            ui.Accent = accent;

            bool centred = row.kind is Kind.Command or Kind.Primary || (row.kind == Kind.Choice && string.IsNullOrEmpty(row.label));
            float labelLeft = 18f;
            if (row.icon != null && row.plainIcon)
            {
                var picture = Block(go.transform, "Icon", Color.white);
                picture.sprite = row.icon;
                picture.preserveAspect = true;
                Stretch(picture.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(18f, -10.5f), new Vector2(39f, 10.5f));
                labelLeft = 54f;
            }
            else if (row.icon != null)
            {
                // The weapon icons are dark silhouettes, so they sit on a small lit screen, like on the night HUD.
                var screen = Block(go.transform, "Icon", LitScreen);
                Stretch(screen.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(14f, -16f), new Vector2(50f, 16f));
                var picture = Block(screen.transform, "Picture", Color.white);
                picture.sprite = row.icon;
                picture.preserveAspect = true;
                Stretch(picture.rectTransform, Vector2.zero, Vector2.one, new Vector2(2f, 2f), new Vector2(-2f, -2f));
                labelLeft = 62f;
            }
            float right = row.kind switch { Kind.Buy => ChipWidth + 16f, Kind.Choice => ValueWidth + 16f, Kind.Info => ValueWidth + 16f, _ => 16f };
            if (row.meter >= 0f)
            {
                // Label, then 10 cells and the percentage, then the chip.
                const float labelWidth = 170f, percentWidth = 84f;
                float cellsLeft = labelLeft + labelWidth;
                var cells = new GameObject("Cells", typeof(RectTransform));
                cells.transform.SetParent(go.transform, false);
                Stretch((RectTransform)cells.transform, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(cellsLeft, -10.5f), new Vector2(-right - percentWidth, 10.5f));
                var grid = cells.AddComponent<HorizontalLayoutGroup>();
                grid.spacing = 3f;
                grid.childControlWidth = grid.childControlHeight = true;
                grid.childForceExpandWidth = grid.childForceExpandHeight = true;
                int lit = Mathf.CeilToInt(row.meter * 10f - 0.0001f);
                var on = row.meter > 0.6f ? ColonyStatusPanel.Good : row.meter > 0.3f ? ColonyStatusPanel.Low : ColonyStatusPanel.Critical;
                for (int c = 0; c < 10; c++)
                {
                    Block(cells.transform, "Cell", c < lit ? on : CellOff);
                }
                var percent = Label(go.transform, $"{Mathf.CeilToInt(row.meter * 100f)}%", TextAnchor.MiddleRight, row.meter > 0.6f ? Ink : on);
                Stretch(percent.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-right - percentWidth, 0f), new Vector2(-right - 8f, 0f));
                right += percentWidth + labelWidth;
            }
            bool command = row.kind == Kind.Command;
            if (command && row.enabled)
            {
                // A secondary command (Rest tonight) is a framed button, so it doesn't read as a disabled row.
                Frame(go.transform, Amber, 2f);
            }
            if (!string.IsNullOrEmpty(row.label))
            {
                var label = Label(go.transform, row.label, centred ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft,
                    primary ? (row.enabled ? ChipText : Dim) : command ? (row.enabled ? Amber : Dim) : row.kind == Kind.Buy && !row.enabled && row.meter < 0f ? Dim : Ink);
                var labelRect = label.rectTransform;
                if (row.meter >= 0f)
                {
                    Stretch(labelRect, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(labelLeft, 0f), new Vector2(labelLeft + 170f, 0f));
                }
                else
                {
                    Stretch(labelRect, Vector2.zero, Vector2.one, new Vector2(centred ? 18f : labelLeft, 0f), new Vector2(centred ? -16f : -right, 0f));
                }
            }

            switch (row.kind)
            {
                case Kind.Buy:
                {
                    var chip = Block(go.transform, "Chip", row.enabled ? Amber : ChipOff);
                    Stretch(chip.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-8f - ChipWidth, -15f), new Vector2(-8f, 15f));
                    var text = Label(chip.transform, row.value, TextAnchor.MiddleCenter, row.enabled ? ChipText : Dim);
                    Stretch(text.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                    if (row.enabled)
                    {
                        Clickable(chip.gameObject, row.action);
                    }
                    break;
                }
                case Kind.Choice:
                {
                    bool full = string.IsNullOrEmpty(row.label);
                    var area = new GameObject("Option", typeof(RectTransform));
                    area.transform.SetParent(go.transform, false);
                    var rect = (RectTransform)area.transform;
                    if (full)
                    {
                        Stretch(rect, Vector2.zero, Vector2.one, new Vector2(16f, 0f), new Vector2(-16f, 0f));
                    }
                    else
                    {
                        Stretch(rect, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-8f - ValueWidth, 0f), new Vector2(-8f, 0f));
                    }
                    var left = Label(area.transform, "<", TextAnchor.MiddleCenter, Amber);
                    Stretch(left.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 1f), Vector2.zero, new Vector2(32f, 0f));
                    left.raycastTarget = true;
                    Clickable(left.gameObject, () => row.step(-1));
                    var value = Label(area.transform, row.value, TextAnchor.MiddleCenter, Ink);
                    value.supportRichText = true;
                    Stretch(value.rectTransform, Vector2.zero, Vector2.one, new Vector2(32f, 0f), new Vector2(-32f, 0f));
                    var rightArrow = Label(area.transform, ">", TextAnchor.MiddleCenter, Amber);
                    Stretch(rightArrow.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-32f, 0f), Vector2.zero);
                    rightArrow.raycastTarget = true;
                    Clickable(rightArrow.gameObject, () => row.step(1));
                    ui.Stepped = row.step;
                    break;
                }
                case Kind.Info:
                {
                    var value = Label(go.transform, row.value, TextAnchor.MiddleRight, Ready);
                    Stretch(value.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-16f - ValueWidth, 0f), new Vector2(-16f, 0f));
                    break;
                }
            }

            var action = row.enabled ? row.action : null;
            bool buy = row.kind == Kind.Buy;
            string chipText = row.value;
            ui.Submitted = () =>
            {
                if (action != null)
                {
                    if (!buy)
                    {
                        Sound.GameAudio.PlayUi(Sound.GameAudio.Library?.uiConfirm);   // purchases make the till sound instead
                    }
                    action();
                }
                else if (buy)
                {
                    DisabledPressed?.Invoke(chipText);
                }
            };
            Register(ui, row.enabled, row.hint, row.focus);
            return ui;
        }

        /// <summary>Adds a stop to the navigation order; selecting it shows its hint and outlines its part of the map.</summary>
        void Register(DayRow ui, bool enabled, string hint, Focus[] focus)
        {
            hint ??= "";
            focus ??= Array.Empty<Focus>();
            int index = _rows.Count;
            ui.Focused = () =>
            {
                _focusedRow = index;
                if (_hint != null)
                {
                    _hint.text = hint;
                }
                Focused?.Invoke(focus);
            };
            _rows.Add(ui);
            _enabled.Add(enabled);
        }

        /// <summary>
        /// Gives a new row its colours at once. Set straight on a fresh selectable they fade in from white over the
        /// fade time, so every row flashed when the list was rebuilt (after a purchase); the fade is put back after.
        /// </summary>
        static void SetColors(Selectable ui, ColorBlock colors)
        {
            float fade = colors.fadeDuration;
            colors.fadeDuration = 0f;
            ui.colors = colors;
            colors.fadeDuration = fade;
            ui.colors = colors;
        }

        /// <summary>A thin frame just inside a rectangle.</summary>
        void Frame(Transform parent, Color color, float width)
        {
            var top = Block(parent, "Frame", color);
            Stretch(top.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -width), Vector2.zero);
            var bottom = Block(parent, "Frame", color);
            Stretch(bottom.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, width));
            var left = Block(parent, "Frame", color);
            Stretch(left.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 1f), Vector2.zero, new Vector2(width, 0f));
            var right = Block(parent, "Frame", color);
            Stretch(right.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-width, 0f), Vector2.zero);
            foreach (var edge in new[] { top, bottom, left, right })
            {
                edge.raycastTarget = false;
            }
        }

        /// <summary>A stop's look: flat colour, a warmer colour while selected, the amber bar on its left.</summary>
        DayRow Stop(GameObject go, Color normal)
        {
            var background = go.GetComponent<Image>() ?? go.AddComponent<Image>();
            background.color = Color.white;
            var ui = go.AddComponent<DayRow>();
            ui.targetGraphic = background;
            var colors = ui.colors;
            colors.normalColor = normal;
            colors.highlightedColor = normal;
            colors.selectedColor = RowSelected;
            colors.pressedColor = new Color(0.34f, 0.27f, 0.12f);
            colors.disabledColor = normal;
            colors.colorMultiplier = 1f;
            colors.fadeDuration = 0.05f;
            SetColors(ui, colors);
            var accent = Block(go.transform, "Accent", Amber);
            Stretch(accent.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0f), new Vector2(5f, 0f));
            accent.enabled = false;
            ui.Accent = accent;
            return ui;
        }

        /// <summary>A line of the list with a fixed height (a card, or two weapon cards side by side).</summary>
        static GameObject Line(Transform parent, float height)
        {
            var go = new GameObject("Line", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var element = go.AddComponent<LayoutElement>();
            element.preferredHeight = element.minHeight = height;
            element.flexibleHeight = 0f;   // the layout group would ask for the spare height otherwise
            var layout = go.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 8f;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = layout.childForceExpandHeight = true;
            return go;
        }

        GameObject MakeSection(Row row)
        {
            var go = new GameObject(row.label, typeof(RectTransform));
            go.transform.SetParent(_list, false);
            var sectionElement = go.AddComponent<LayoutElement>();
            sectionElement.preferredHeight = sectionElement.minHeight = SectionHeight;
            var text = Label(go.transform, row.label, TextAnchor.LowerLeft, Amber);
            GameFont.Apply(text, 20);
            Stretch(text.rectTransform, Vector2.zero, Vector2.one, new Vector2(6f, 4f), new Vector2(0f, 0f));
            var rule = Block(go.transform, "Rule", ChipLine);
            Stretch(rule.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, 2f));
            return go;
        }

        /// <summary>
        /// A marine card: portrait, name and health, a health bar and trait chips on top; along the bottom three stops:
        /// the post, weapon 1 and weapon 2, each stepped with Left / Right (or its arrows).
        /// </summary>
        GameObject MakeMarineCard(Row row)
        {
            var card = row.marine;
            var go = new GameObject(row.label, typeof(RectTransform));
            go.transform.SetParent(_list, false);
            var cardElement = go.AddComponent<LayoutElement>();
            cardElement.preferredHeight = cardElement.minHeight = CardHeight;
            var background = go.AddComponent<Image>();
            background.color = CardColor;
            background.raycastTarget = false;

            var portrait = Block(go.transform, "Portrait", Color.white);
            portrait.sprite = card.portrait;
            portrait.enabled = card.portrait != null;
            Stretch(portrait.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(10f, -74f), new Vector2(74f, -10f));
            Chevrons.AddTo(portrait.rectTransform, card.stripes);

            var name = Label(go.transform, row.label, TextAnchor.UpperLeft, Ink);
            GameFont.Apply(name, 24);
            Stretch(name.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(86f, -36f), new Vector2(-100f, -10f));
            var color = card.health > 0.6f ? ColonyStatusPanel.Good : card.health > 0.3f ? ColonyStatusPanel.Low : ColonyStatusPanel.Critical;
            var health = Label(go.transform, card.healthText, TextAnchor.UpperRight, color);
            GameFont.Apply(health, 24);
            Stretch(health.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-100f, -36f), new Vector2(-12f, -10f));
            var bar = Block(go.transform, "Health", CellOff);
            Stretch(bar.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(86f, -46f), new Vector2(-12f, -38f));
            var fill = Block(bar.transform, "Fill", color);
            Stretch(fill.rectTransform, Vector2.zero, new Vector2(Mathf.Clamp01(card.health), 1f), Vector2.zero, Vector2.zero);

            // Trait and flaw chips.
            float x = 86f;
            foreach (var (text, flaw) in card.chips)
            {
                var chip = Block(go.transform, "Chip", flaw ? FlawLine : ChipLine);
                var inner = Block(chip.transform, "Inner", CardColor);
                Stretch(inner.rectTransform, Vector2.zero, Vector2.one, new Vector2(2f, 2f), new Vector2(-2f, -2f));
                var label = Label(chip.transform, text, TextAnchor.MiddleCenter, flaw ? FlawText : Ink);
                GameFont.Apply(label, 17);
                Stretch(label.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                float width = label.preferredWidth + 20f;
                Stretch(chip.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x, -76f), new Vector2(x + width, -52f));
                x += width + 8f;
            }

            // The three stops along the bottom.
            var stops = new GameObject("Stops", typeof(RectTransform));
            stops.transform.SetParent(go.transform, false);
            Stretch((RectTransform)stops.transform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(8f, 4f), new Vector2(-8f, 34f));
            var layout = stops.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 6f;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandHeight = true;
            layout.childForceExpandWidth = false;
            StepStop(stops.transform, "Post", null, card.post, card.stepPost, 1.25f, card.postHint, row.focus);
            StepStop(stops.transform, "Weapon 1", card.weapon1.icon, card.weapon1.label, card.weapon1.step, 1f, card.weaponHint, row.focus);
            StepStop(stops.transform, "Weapon 2", card.weapon2.icon, card.weapon2.label, card.weapon2.step, 1f, card.weaponHint, row.focus);
            return go;
        }

        /// <summary>A small stop with "&lt; value &gt;" (and an icon on a lit screen), stepped with Left / Right.</summary>
        void StepStop(Transform parent, string name, Sprite icon, string value, Action<int> step, float weight, string hint, Focus[] focus)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            go.AddComponent<LayoutElement>().flexibleWidth = weight;
            var ui = Stop(go, RowColor);
            float left = 4f;
            var arrowLeft = Label(go.transform, "<", TextAnchor.MiddleCenter, Amber);
            GameFont.Apply(arrowLeft, 20);
            Stretch(arrowLeft.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(left, 0f), new Vector2(left + 22f, 0f));
            arrowLeft.raycastTarget = true;
            Clickable(arrowLeft.gameObject, () => step?.Invoke(-1));
            left += 24f;
            if (icon != null)
            {
                var screen = Block(go.transform, "Icon", LitScreen);
                Stretch(screen.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(left, -12f), new Vector2(left + 24f, 12f));
                var picture = Block(screen.transform, "Picture", Color.white);
                picture.sprite = icon;
                picture.preserveAspect = true;
                Stretch(picture.rectTransform, Vector2.zero, Vector2.one, new Vector2(1f, 1f), new Vector2(-1f, -1f));
                left += 28f;
            }
            var text = Label(go.transform, value, TextAnchor.MiddleCenter, Ink);
            GameFont.Apply(text, 18);
            Stretch(text.rectTransform, Vector2.zero, Vector2.one, new Vector2(left, 0f), new Vector2(-26f, 0f));
            var arrowRight = Label(go.transform, ">", TextAnchor.MiddleCenter, Amber);
            GameFont.Apply(arrowRight, 20);
            Stretch(arrowRight.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-26f, 0f), new Vector2(-4f, 0f));
            arrowRight.raycastTarget = true;
            Clickable(arrowRight.gameObject, () => step?.Invoke(1));
            ui.Stepped = step;
            ui.Submitted = () =>
            {
                Sound.GameAudio.PlayUi(Sound.GameAudio.Library?.uiMove);
                step?.Invoke(1);
            };
            Register(ui, step != null, hint, focus);
        }

        /// <summary>A weapon card: the icon on its lit screen, the name, upgrade pips and the buy chip. Submit buys.</summary>
        void MakeWeaponCard(Row row, Transform line)
        {
            var card = row.weapon;
            var go = new GameObject(row.label, typeof(RectTransform));
            go.transform.SetParent(line, false);
            var ui = Stop(go, CardColor);
            var screen = Block(go.transform, "Icon", LitScreen);
            Stretch(screen.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(12f, -34f), new Vector2(80f, 34f));
            var picture = Block(screen.transform, "Picture", Color.white);
            picture.sprite = card.icon;
            picture.preserveAspect = true;
            picture.enabled = card.icon != null;
            Stretch(picture.rectTransform, Vector2.zero, Vector2.one, new Vector2(2f, 2f), new Vector2(-2f, -2f));
            var name = Label(go.transform, row.label.ToUpperInvariant(), TextAnchor.UpperLeft, Ink);
            GameFont.Apply(name, 20);
            Stretch(name.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(92f, -36f), new Vector2(-8f, -12f));
            // Pips: one per upgrade tier, filled when bought; none until the weapon is owned.
            for (int p = 0; card.owned && p < card.maxTier; p++)
            {
                var pip = Block(go.transform, "Pip", Amber);
                Stretch(pip.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(92f + p * 18f, -54f), new Vector2(104f + p * 18f, -42f));
                if (p >= card.tier)
                {
                    var hole = Block(pip.transform, "Empty", CardColor);
                    Stretch(hole.rectTransform, Vector2.zero, Vector2.one, new Vector2(2f, 2f), new Vector2(-2f, -2f));
                }
            }
            var chip = Block(go.transform, "Chip", row.enabled ? Amber : ChipOff);
            Stretch(chip.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(92f, 10f), new Vector2(-10f, 38f));
            var chipText = Label(chip.transform, row.value, TextAnchor.MiddleCenter, row.enabled ? ChipText : Dim);
            GameFont.Apply(chipText, 18);
            Stretch(chipText.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var action = row.enabled ? row.action : null;
            string chipValue = row.value;
            ui.Submitted = () =>
            {
                if (action != null)
                {
                    action();
                }
                else
                {
                    DisabledPressed?.Invoke(chipValue);
                }
            };
            if (row.enabled)
            {
                Clickable(chip.gameObject, row.action);
            }
            Register(ui, row.enabled, row.hint, row.focus);
        }

        static Image Block(Transform parent, string name, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var image = go.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        static Text Label(Transform parent, string content, TextAnchor anchor, Color color)
        {
            var go = new GameObject("Text", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var text = go.AddComponent<Text>();
            GameFont.Apply(text, 27);
            text.text = content;
            text.alignment = anchor;
            text.color = color;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            return text;
        }

        /// <summary>Makes a child clickable with the mouse without making it a navigation stop.</summary>
        static void Clickable(GameObject go, Action action)
        {
            var graphic = go.GetComponent<Graphic>();
            graphic.raycastTarget = true;
            var button = go.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.onClick.AddListener(() => action());
        }

        static void Stretch(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
        {
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;
        }
    }
}
