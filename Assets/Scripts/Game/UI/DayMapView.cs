using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace GraveyardShift.UI
{
    /// <summary>
    /// The colony map during the day shift: a PixelLab frame around it, health tags on the shelter and the
    /// generator, and, for the selected day-shift row, amber corner brackets around what it changes plus a
    /// spotlight on the (slightly darkened) map. Lives on the menu canvas, below the day panel.
    /// </summary>
    public class DayMapView : MonoBehaviour
    {
        static readonly Color Amber = new(0.95f, 0.64f, 0.23f);
        static readonly Color Good = new(0.55f, 0.82f, 0.58f);
        static readonly Color Hurt = new(0.95f, 0.75f, 0.3f);
        static readonly Color Bad = new(0.92f, 0.36f, 0.3f);

        const float FramePadding = 12f * UiPixels.Size; // the frame's metal edge (12 art pixels) sits just outside the map

        Camera _camera;
        RectTransform _frame;
        Rect _map;
        Light2D _spot;
        DayClockBanner _clock;
        /// <summary>The tiled wall around the map box (above, below, left, right of it), drawn in the UI so it hides
        /// the parts of the map outside the box.</summary>
        readonly List<RectTransform> _walls = new();
        readonly List<Bracket> _brackets = new();
        readonly List<(Tag tag, Transform target, System.Func<float> health)> _tags = new();
        DayScreen.Focus[] _focus = System.Array.Empty<DayScreen.Focus>();

        sealed class Bracket
        {
            public RectTransform root;
            public Image[] bars;
            public Text caption;
        }

        sealed class Tag
        {
            public string name;
            /// <summary>Overrides the name when set, e.g. "SHELTER II" once upgraded.</summary>
            public System.Func<string> label;
            public RectTransform root;
            public Text text;
            public Image fill;
        }

        public static DayMapView Create(RectTransform canvas, Camera camera, Sprite frame, Sprite backdrop)
        {
            var go = new GameObject("Day Map", typeof(RectTransform));
            go.transform.SetParent(canvas, false);
            go.transform.SetAsFirstSibling();
            var view = go.AddComponent<DayMapView>();
            view._camera = camera;
            var rect = (RectTransform)go.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;

            var image = new GameObject("Frame", typeof(RectTransform)).AddComponent<Image>();
            image.transform.SetParent(go.transform, false);
            image.raycastTarget = false;
            if (frame != null)
            {
                image.sprite = frame;
                image.type = Image.Type.Sliced;
                image.fillCenter = false;
                image.pixelsPerUnitMultiplier = UiPixels.Multiplier;
            }
            else
            {
                image.color = new Color(0f, 0f, 0f, 0f);
            }
            view._frame = image.rectTransform;
            view._frame.anchorMin = view._frame.anchorMax = new Vector2(0.5f, 0.5f);

            // The wall around the map box, tiled at the UI pixel size like the other UI art, on black: the backdrop art
            // has see-through gaps, and the map camera renders the ground past the map's edge behind it. Four pieces
            // (above, below, left and right of the map), each clipping a tiled backdrop the size of the whole screen, so
            // the pattern starts from the same corner in all four and runs on unbroken across them (see Place).
            for (int i = 0; i < 4; i++)
            {
                var wall = new GameObject("Wall", typeof(RectTransform)).AddComponent<Image>();
                wall.transform.SetParent(go.transform, false);
                wall.transform.SetSiblingIndex(i);
                wall.raycastTarget = false;
                wall.color = Color.black;
                wall.gameObject.AddComponent<RectMask2D>();
                if (backdrop != null)
                {
                    var art = new GameObject("Backdrop", typeof(RectTransform)).AddComponent<Image>();
                    art.transform.SetParent(wall.transform, false);
                    art.raycastTarget = false;
                    art.sprite = backdrop;
                    art.type = Image.Type.Tiled;
                    art.pixelsPerUnitMultiplier = UiPixels.Multiplier;
                    var r = art.rectTransform;
                    r.anchorMin = Vector2.zero;
                    r.anchorMax = Vector2.one;
                    r.offsetMin = r.offsetMax = Vector2.zero;
                }
                view._walls.Add(wall.rectTransform);
            }

            view._clock = DayClockBanner.Create(go.transform);

            view._spot = new GameObject("Day Spotlight").AddComponent<Light2D>();
            view._spot.shadowsEnabled = false;
            view._spot.lightType = Light2D.LightType.Point;
            view._spot.color = new Color(1f, 0.9f, 0.72f);
            view._spot.intensity = 1.3f;
            view._spot.falloffIntensity = 0.6f;
            view._spot.enabled = false;
            go.SetActive(false);
            return view;
        }

        /// <summary>Shows the frame around <paramref name="map"/> (world rect) and tags on the given buildings.</summary>
        /// <summary>The map's frame on the day screen (for the day shift's tour).</summary>
        public RectTransform Frame => _frame;

        public void Show(Rect map)
        {
            _map = map;
            gameObject.SetActive(true);
            FitCamera();
            LateUpdate();
        }

        /// <summary>
        /// Where the map goes inside the day shift's 1920x1080 frame (reference units from its bottom-left): the left,
        /// under the status bar and the report (the frame spans x 29-1143, y 26-930), inset by the frame's edge.
        /// </summary>
        static readonly Rect MapArea = Rect.MinMaxRect(29f + FramePadding, BoxBottom + FramePadding, 1143f - FramePadding, 930f - FramePadding);

        /// <summary>The bottom of the map's box in the 1920x1080 frame, in line with the day panel's bottom.</summary>
        const float BoxBottom = 26f;

        Vector2Int _fittedScreen;

        /// <summary>
        /// Fits the map into <see cref="MapArea"/> from side to side, centred, and places the frame around the map and the wall
        /// around it (the map is wider than the box, so there's wall above and below it). Runs again whenever the window
        /// or resolution changes.
        /// </summary>
        void FitCamera()
        {
            // The camera and the UI both cover the 16:9 picture (Letterbox), so positions are relative to it.
            int width = Letterbox.Width, height = Letterbox.Height;
            _fittedScreen = new Vector2Int(width, height);
            float s = UiScale.Factor;
            var frame = new Vector2((width - 1920f * s) / 2f, (height - 1080f * s) / 2f);
            var area = Rect.MinMaxRect((frame.x + MapArea.xMin * s) / width, (frame.y + MapArea.yMin * s) / height,
                (frame.x + MapArea.xMax * s) / width, (frame.y + MapArea.yMax * s) / height);
            // The map always fills the box from side to side, centred; it's wider than the box, so there's a strip of
            // wall above and below it.
            _camera.orthographicSize = _map.width / 2f / (_camera.aspect * area.width);
            float viewHeight = _camera.orthographicSize * 2f;
            float viewWidth = viewHeight * _camera.aspect;
            _camera.transform.position = new Vector3(_map.center.x - (area.center.x - 0.5f) * viewWidth,
                _map.center.y - (area.center.y - 0.5f) * viewHeight, _camera.transform.position.z);
            // Where the map lands on the screen (0-1): the frame hugs it, the wall covers the rest of the box.
            var size = new Vector2(_map.width / viewWidth, _map.height / viewHeight);
            var box = area;
            area = new Rect(area.center - size / 2f, size);
            if (_clockRoom)
            {
                // Hard: the map goes to the top of its box, so all the spare height is under it, for the clock.
                area.y = box.yMax - size.y;
                _camera.transform.position += new Vector3(0f, (box.center.y - area.center.y) * viewHeight, 0f);
            }

            // The frame's metal edge just outside the map; the wall everywhere else.
            _frame.anchorMin = area.min;
            _frame.anchorMax = area.max;
            _frame.offsetMin = -Vector2.one * FramePadding;
            _frame.offsetMax = Vector2.one * FramePadding;
            Place(_walls[0], new Vector2(0f, 0f), new Vector2(1f, area.yMin));
            Place(_walls[1], new Vector2(0f, area.yMax), new Vector2(1f, 1f));
            Place(_walls[2], new Vector2(0f, area.yMin), new Vector2(area.xMin, area.yMax));
            Place(_walls[3], new Vector2(area.xMax, area.yMin), new Vector2(1f, area.yMax));

            // The Hard day clock under the map's frame, as wide as it, its bottom in line with the day panel's.
            var pad = new Vector2(FramePadding * s / width, FramePadding * s / height);
            _clock.Place(new Vector2(area.xMin - pad.x, (frame.y + BoxBottom * s) / height), new Vector2(area.xMax + pad.x, area.yMin - pad.y));
            // The subtitle: centred on the map, its bottom a little above the map's bottom edge (inside the frame), with
            // or without the clock.
            SubtitleAnchor = new Vector2(area.center.x, area.yMin + SubtitleLift * s / height);
        }

        bool _clockRoom;

        /// <summary>
        /// Where the bottom centre of the radio subtitle goes on the day shift, in 0-1 of the picture (the canvases'
        /// frames): centred on the map, <see cref="SubtitleLift"/> above its bottom edge, on every difficulty.
        /// </summary>
        public static Vector2 SubtitleAnchor { get; private set; } = new(0.305f, 0.15f);

        /// <summary>How far above the map's bottom edge the day subtitle's box sits (reference units).</summary>
        const float SubtitleLift = 8f * UiPixels.Size;

        /// <summary>
        /// The day-shift clock under the map (Hard): seconds left, or zero or less to hide it. <paramref name="room"/>
        /// keeps the map at the top of its box for the whole day shift (also after the clock runs out), so it doesn't move.
        /// </summary>
        public void SetClock(float secondsLeft, bool room)
        {
            if (room != _clockRoom)
            {
                _clockRoom = room;
                FitCamera();
            }
            _clock.Set(secondsLeft);
        }

        /// <summary>
        /// Puts a wall piece over <paramref name="min"/>-<paramref name="max"/> (0-1 of the screen) and stretches its
        /// backdrop over the whole screen (the piece clips it), so every piece tiles from the screen's bottom-left corner.
        /// </summary>
        void Place(RectTransform rect, Vector2 min, Vector2 max)
        {
            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            if (rect.childCount > 0)
            {
                var screen = ((RectTransform)transform).rect.size;
                var art = (RectTransform)rect.GetChild(0);
                art.anchorMin = Vector2.zero;
                art.anchorMax = Vector2.one;
                art.offsetMin = -Vector2.Scale(min, screen);
                art.offsetMax = Vector2.Scale(Vector2.one - max, screen);
            }
        }

        public void Hide()
        {
            gameObject.SetActive(false);
            _spot.enabled = false;
        }

        /// <summary>A health tag (name, percent, bar) above a building, kept up to date while the map is shown.</summary>
        public void AddTag(string name, Transform target, System.Func<float> health, System.Func<string> label = null)
        {
            var root = new GameObject($"Tag {name}", typeof(RectTransform)).GetComponent<RectTransform>();
            root.SetParent(transform, false);
            root.anchorMin = root.anchorMax = new Vector2(0.5f, 0.5f);
            root.pivot = new Vector2(0.5f, 0f);
            root.sizeDelta = new Vector2(200f, 40f);
            var back = root.gameObject.AddComponent<Image>();
            back.color = new Color(0.04f, 0.05f, 0.06f, 0.85f);
            back.raycastTarget = false;
            var text = MakeText(root, name, Color.white);
            text.rectTransform.anchorMin = new Vector2(0f, 0.3f);
            text.rectTransform.anchorMax = Vector2.one;
            text.rectTransform.offsetMin = text.rectTransform.offsetMax = Vector2.zero;
            var bar = new GameObject("Bar", typeof(RectTransform)).AddComponent<Image>();
            bar.transform.SetParent(root, false);
            bar.color = new Color(0.2f, 0.2f, 0.22f);
            bar.raycastTarget = false;
            bar.rectTransform.anchorMin = new Vector2(0f, 0f);
            bar.rectTransform.anchorMax = new Vector2(1f, 0.22f);
            bar.rectTransform.offsetMin = new Vector2(6f, 4f);
            bar.rectTransform.offsetMax = new Vector2(-6f, 4f);
            var fill = new GameObject("Fill", typeof(RectTransform)).AddComponent<Image>();
            fill.transform.SetParent(bar.transform, false);
            fill.raycastTarget = false;
            fill.rectTransform.anchorMin = Vector2.zero;
            fill.rectTransform.anchorMax = Vector2.one;
            fill.rectTransform.offsetMin = fill.rectTransform.offsetMax = Vector2.zero;
            _tags.Add((new Tag { name = name, label = label, root = root, text = text, fill = fill }, target, health));
        }

        public void SetFocus(DayScreen.Focus[] focus)
        {
            _focus = focus ?? System.Array.Empty<DayScreen.Focus>();
            while (_brackets.Count < _focus.Length)
            {
                _brackets.Add(MakeBracket());
            }
            for (int i = 0; i < _brackets.Count; i++)
            {
                bool used = i < _focus.Length;
                _brackets[i].root.gameObject.SetActive(used);
                if (used)
                {
                    _brackets[i].caption.text = _focus[i].caption ?? "";
                }
            }
            if (_focus.Length > 0)
            {
                // One spotlight over everything the row is about.
                var all = _focus[0].bounds;
                foreach (var f in _focus)
                {
                    all.Encapsulate(f.bounds);
                }
                _spot.transform.position = new Vector3(all.center.x, all.center.y, 0f);
                _spot.pointLightOuterRadius = Mathf.Max(3f, all.extents.magnitude + 2.5f);
                _spot.pointLightInnerRadius = _spot.pointLightOuterRadius * 0.45f;
            }
            _spot.enabled = _focus.Length > 0 && gameObject.activeSelf;
        }

        void LateUpdate()
        {
            if (_camera == null)
            {
                return;
            }
            if (_fittedScreen != new Vector2Int(Letterbox.Width, Letterbox.Height))
            {
                FitCamera();
            }

            float pulse = 0.65f + 0.35f * Mathf.Sin(Time.unscaledTime * 5f);
            for (int i = 0; i < _focus.Length && i < _brackets.Count; i++)
            {
                var b = _brackets[i];
                var lo = ToCanvas(_focus[i].bounds.min);
                var hi = ToCanvas(_focus[i].bounds.max);
                b.root.anchoredPosition = (lo + hi) / 2f;
                b.root.sizeDelta = hi - lo + Vector2.one * 12f;
                foreach (var bar in b.bars)
                {
                    bar.color = new Color(Amber.r, Amber.g, Amber.b, pulse);
                }
            }

            foreach (var (tag, target, health) in _tags)
            {
                if (target == null)
                {
                    tag.root.gameObject.SetActive(false);
                    continue;
                }
                var bounds = BoundsOf(target);
                tag.root.anchoredPosition = ToCanvas(new Vector3(bounds.center.x, bounds.max.y, 0f)) + new Vector2(0f, 6f);
                float k = Mathf.Clamp01(health());
                var color = k > 0.7f ? Good : k > 0.35f ? Hurt : Bad;
                tag.fill.rectTransform.anchorMax = new Vector2(k, 1f);
                tag.fill.color = color;
                tag.text.text = $"{tag.label?.Invoke() ?? tag.name} {Mathf.CeilToInt(k * 100f)}%";
                // Wider for a longer name ("GENERATOR II 100%"), never narrower than the usual 200.
                tag.root.sizeDelta = new Vector2(Mathf.Max(200f, Mathf.Ceil(tag.text.preferredWidth) + 16f), tag.root.sizeDelta.y);
                tag.text.color = k > 0.7f ? Color.white : color;
            }
        }

        Vector2 ToCanvas(Vector3 world)
        {
            var screen = _camera.WorldToScreenPoint(world);
            RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)transform, screen, null, out var local);
            return local;
        }

        /// <summary>The combined sprite bounds of a building (its art sits on child objects).</summary>
        public static Bounds BoundsOf(Transform target)
        {
            var renderers = target.GetComponentsInChildren<SpriteRenderer>();
            if (renderers.Length == 0)
            {
                return new Bounds(target.position, Vector3.one * 2f);
            }
            var bounds = renderers[0].bounds;
            foreach (var r in renderers)
            {
                bounds.Encapsulate(r.bounds);
            }
            return bounds;
        }

        Bracket MakeBracket()
        {
            var root = new GameObject("Bracket", typeof(RectTransform)).GetComponent<RectTransform>();
            root.SetParent(transform, false);
            root.anchorMin = root.anchorMax = new Vector2(0.5f, 0.5f);
            var bars = new List<Image>();
            const float length = 22f, thick = 5f;
            foreach (var corner in new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) })
            {
                float sx = corner.x == 0f ? 1f : -1f, sy = corner.y == 0f ? 1f : -1f;
                bars.Add(Bar(root, corner, new Vector2(sx * length, sy * thick)));
                bars.Add(Bar(root, corner, new Vector2(sx * thick, sy * length)));
            }
            var caption = MakeText(root, "", Amber);
            caption.alignment = TextAnchor.LowerCenter;
            caption.rectTransform.anchorMin = new Vector2(0f, 1f);
            caption.rectTransform.anchorMax = new Vector2(1f, 1f);
            caption.rectTransform.offsetMin = new Vector2(-100f, 6f);
            caption.rectTransform.offsetMax = new Vector2(100f, 40f);
            var outline = caption.gameObject.AddComponent<Outline>();
            outline.effectColor = Color.black;
            outline.effectDistance = new Vector2(2f, -2f);
            return new Bracket { root = root, bars = bars.ToArray(), caption = caption };
        }

        static Image Bar(RectTransform parent, Vector2 corner, Vector2 size)
        {
            var image = new GameObject("Bar", typeof(RectTransform)).AddComponent<Image>();
            image.transform.SetParent(parent, false);
            image.raycastTarget = false;
            var rect = image.rectTransform;
            rect.anchorMin = rect.anchorMax = corner;
            rect.pivot = corner;
            rect.sizeDelta = new Vector2(Mathf.Abs(size.x), Mathf.Abs(size.y));
            rect.anchoredPosition = Vector2.zero;
            return image;
        }

        static Text MakeText(Transform parent, string content, Color color)
        {
            var text = new GameObject("Text", typeof(RectTransform)).AddComponent<Text>();
            text.transform.SetParent(parent, false);
            GameFont.Apply(text, 22);
            text.text = content;
            text.color = color;
            text.alignment = TextAnchor.MiddleCenter;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            return text;
        }
    }
}
