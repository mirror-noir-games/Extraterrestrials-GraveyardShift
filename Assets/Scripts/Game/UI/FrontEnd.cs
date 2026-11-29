using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using GraveyardShift.Marines;

namespace GraveyardShift.UI
{
    /// <summary>
    /// The title screen, the How to play screen and the story intro. Builds its own canvas (over everything else)
    /// from the title background and the PixelLab panel and button art, so the scene needs nothing for it. Buttons
    /// work with the mouse, the keyboard and a gamepad through the scene's UI event system.
    /// </summary>
    public partial class FrontEnd : MonoBehaviour
    {
        public struct Art
        {
            public Sprite title, panel, button;
            /// <summary>The detailed day-panel frame (hazard corners), used for How to play when present.</summary>
            public Sprite detailedPanel;
        }

        static readonly Color Accent = new(0.95f, 0.75f, 0.4f);
        static readonly Color Ink = new(0.85f, 0.9f, 0.88f);
        static readonly Color Dim = new(0.6f, 0.66f, 0.66f);
        /// <summary>A setting that can't be changed right now.</summary>
        static readonly Color Disabled = new(0.36f, 0.39f, 0.4f);

        /// <summary>The campaign's length, for How to play.</summary>
        public int Nights = 10;
        /// <summary>Fatigue per night worked, per rested night and per coffee and stims, for How to play.</summary>
        public float FatiguePerNight = 35f, RestRecovery = 50f, StimRecovery = 20f;

        Art _art;
        Sprite _panel, _button;
        RectTransform _root;
        GameInput _input;

        public static FrontEnd Create(Art art, GameInput input)
        {
            var go = new GameObject("Front End");
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 400;
            UiScale.AddTo(go);
            go.AddComponent<GraphicRaycaster>();
            var front = go.AddComponent<FrontEnd>();
            front._art = art;
            front._input = input;
            // The PixelLab frames, 9-sliced so they stretch without blurring their corners.
            front._panel = art.detailedPanel != null ? Sliced(art.detailedPanel, 21) : Sliced(art.panel, 10);
            front._button = Sliced(art.button, 8);
            // Screens are built in the canvas's 16:9 frame (UiScale), which Clear empties without destroying it.
            front._root = go.GetComponent<UiScale>().Content;
            return front;
        }

        /// <summary>The sprite 9-sliced: by its own import border (set by the scene builder) when it has one, else by
        /// <paramref name="border"/> pixels on every side.</summary>
        static Sprite Sliced(Sprite sprite, int border)
        {
            if (sprite == null)
            {
                return null;
            }
            var sides = sprite.border != Vector4.zero ? sprite.border : new Vector4(border, border, border, border);
            return Sprite.Create(sprite.texture, sprite.rect, new Vector2(0.5f, 0.5f), sprite.pixelsPerUnit, 0,
                SpriteMeshType.FullRect, sides);
        }

        void Clear()
        {
            StopAllCoroutines();
            foreach (Transform child in _root)
            {
                Destroy(child.gameObject);
            }
        }

        public void Close() => Destroy(gameObject);

        // ---------- Title ----------

        public void ShowTitle(string subtitle, IList<(string label, Action action)> options)
        {
            Clear();
            Background(_art.title, 1f);
            // Darken the left side, where the menu sits, so the text reads over the art.
            var shade = Image(_root, "Shade", null, new Color(0.03f, 0.05f, 0.08f, 0.7f));
            Place(shade.rectTransform, new Vector2(0f, 0f), new Vector2(0.46f, 1f), Vector2.zero, Vector2.zero);

            var small = Label(_root, "EXTRATERRESTRIALS", 40, Accent, TextAnchor.UpperLeft);
            Place(small.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(120f, -150f), new Vector2(900f, 60f));
            var big = Label(_root, "GRAVEYARD SHIFT", 112, Color.white, TextAnchor.UpperLeft);
            Place(big.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(112f, -200f), new Vector2(1200f, 140f));
            var line = Label(_root, subtitle, 30, Dim, TextAnchor.UpperLeft);
            Place(line.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(120f, -350f), new Vector2(760f, 120f));
            line.horizontalOverflow = HorizontalWrapMode.Wrap;

            // The buttons share the space under the subtitle: 88 units apart when they fit (up to six), closer and a
            // little lower otherwise (a save, a won campaign and Quit make eight), so the last one never leaves the frame.
            const float menuTop = 490f, menuBottom = 48f;
            float frameHeight = _root.rect.height > 0f ? _root.rect.height : 1080f;
            float pitch = options.Count > 0 ? Mathf.Min(88f, Mathf.Floor((frameHeight - menuTop - menuBottom) / options.Count)) : 88f;
            float buttonHeight = Mathf.Min(72f, pitch - 10f);
            var buttons = new List<Button>();
            for (int i = 0; i < options.Count; i++)
            {
                var (label, action) = options[i];
                buttons.Add(MenuButton(_root, label, new Vector2(120f, -menuTop - i * pitch), new Vector2(560f, buttonHeight), action));
            }
            Version(_root, new Vector2(1f, 0f), new Vector2(-32f, 24f));
            Select(buttons);
        }

        /// <summary>
        /// The game's version ("v0.5.0", from the Player settings) in small dim text, so screenshots and bug reports show
        /// which build they're from: the title screen's bottom-right corner and the bottom of the pause window.
        /// </summary>
        void Version(RectTransform parent, Vector2 anchor, Vector2 position)
        {
            var text = Label(parent, "v" + Application.version, 20, new Color(Dim.r, Dim.g, Dim.b, 0.8f), anchor.x > 0.75f ? TextAnchor.LowerRight : TextAnchor.LowerCenter);
            Place(text.rectTransform, anchor, anchor, position, new Vector2(300f, 40f));
        }

        // ---------- How to play ----------

        static readonly (string action, string keyboard, string gamepad)[] Controls =
        {
            ("Move", "W A S D", "Left stick"),
            ("Aim", "Mouse", "Right stick"),
            // {Action} is replaced by that action's current binding (Settings → Key bindings).
            ("Fire", "{Fire}", "{Fire}"),
            ("Special (upgrade II)", "{Special}", "{Special} (grenade: hold, release)"),
            ("Reload", "{Reload}", "{Reload}"),
            ("Swap weapon", "{SwapWeapon}", "{SwapWeapon}"),
            ("Dive roll", "{Dodge}", "{Dodge}"),
            ("Shove (aliens on you)", "{Shove}", "{Shove}"),
            ("Throw flare", "{Flare} (at the pointer)", "{Flare} (where you aim)"),
            ("Switch marine", "{SwitchNext} (caller), {SelectMarine1} {SelectMarine2} {SelectMarine3}", "{SwitchPrevious} / {SwitchNext}"),
            ("Aim helper", "{ToggleAimHelper}", "{ToggleAimHelper}"),
            ("Squad orders", "{Orders}", "{Orders}"),
            ("Player 2 (day or night)", "J: join, hold J: leave", "Start: join, hold Back: leave"),
            ("Pause / back in menus", "Esc", "Start / B"),
            ("Day shift pages", "Q / E", "LB / RB"),
        };

        public void ShowHowToPlay(string backLabel, Action back)
        {
            Clear();
            Background(_art.title, 0.35f);
            var panel = Image(_root, "Panel", _panel, Color.white);
            panel.type = UnityEngine.UI.Image.Type.Sliced;
            panel.pixelsPerUnitMultiplier = UiPixels.Multiplier;
            // Nearly the whole 1920x1080 frame (the smallest picture, 16:9), so the text wraps into fewer lines and the
            // controls table and the button below it fit with room to spare.
            Place(panel.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1760f, 1060f));
            var content = panel.rectTransform;

            var title = Label(content, "HOW TO PLAY", 64, Accent, TextAnchor.UpperLeft);
            Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(Margin, -64f), new Vector2(900f, 80f));
            var goal = Label(content,
                "Hold the colony for " + Nights + " nights until the evacuation ship arrives.\n"
                + "By day, spend the colonists' wages: weapons, ammo, turrets, repairs. Choose whether to work the night or rest.\n"
                + "By night, keep the shelter and the generator standing until dawn. You control one marine; the others hold their posts. "
                + "When one radios for help, switch to them.",
                28, Ink, TextAnchor.UpperLeft);
            goal.horizontalOverflow = HorizontalWrapMode.Wrap;
            Place(goal.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(Margin, 0f), new Vector2(TextWidth, 0f));
            var (heading, body, bar) = FatigueChapter(content);

            // The controls: a header and 15 rows, 28 apart.
            var controls = Block(content, "Controls");
            float y = 0f;
            Row(controls, y, "", "KEYBOARD AND MOUSE", "GAMEPAD", Accent, true);
            foreach (var (action, keyboard, gamepad) in Controls)
            {
                y -= 28f;
                Row(controls, y, action, Bound(keyboard, InputBindings.KeyboardGroup), Bound(gamepad, InputBindings.GamepadGroup), Ink, true);
            }
            const float buttonTop = -975f;
            var backButton = MenuButton(content, backLabel, new Vector2(Margin, buttonTop), new Vector2(480f, 52f), back);

            // Stacked top-down by measured height: the pixel font snaps to a different size at each UI scale, so the
            // paragraphs wrap to more or fewer lines; the gaps give way first, so nothing runs into the next block.
            var stack = content.gameObject.AddComponent<Stack>();
            stack.Top = -136f;
            stack.Bottom = buttonTop;
            stack.BottomGap = 24f;
            stack.MinBottomGap = 12f;
            stack.Add(goal.rectTransform, goal, 0f, 0f, 0f);
            stack.Add(heading.rectTransform, heading, 0f, 28f, 12f);
            stack.Add(body.rectTransform, body, 0f, 10f, 4f);
            stack.Add(bar, null, BarBlockHeight, 24f, 10f);
            stack.Add(controls, null, 15 * 28f + 24f, 28f, 12f);
            stack.Layout();

            Select(new List<Button> { backButton });
            StartCoroutine(BackOnPause(back));
        }

        /// <summary>How to play's left margin and the width of its paragraphs (the panel is 1760 wide).</summary>
        const float Margin = 90f, TextWidth = 1580f;
        const float BarBlockHeight = 100f;

        /// <summary>An empty full-width block on How to play, for <see cref="Stack"/> to place.</summary>
        static RectTransform Block(RectTransform parent, string name)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            Place(rect, new Vector2(0f, 1f), new Vector2(0f, 1f), Vector2.zero, new Vector2(1760f, 0f));
            return rect;
        }

        /// <summary>
        /// How to play's FATIGUE chapter: what it does, and the day screen's fatigue value as a bar (green while fresh,
        /// amber from 40%, red from 70%, must rest at 100%) with what raises and lowers it. Returns the heading, the text
        /// and the bar block, for the caller to stack.
        /// </summary>
        (Text heading, Text body, RectTransform bar) FatigueChapter(RectTransform parent)
        {
            var heading = Label(parent, "FATIGUE", 36, Accent, TextAnchor.UpperLeft);
            Place(heading.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(Margin, 0f), new Vector2(600f, 0f));
            var body = Label(parent,
                "Every night you work makes you more tired: your aim sways and your reloads slow down. The day screen shows it as "
                + "FATIGUE. Rest a night (it plays out without you, a little worse) or buy coffee and stims. At 100% you must rest, except on the last night.",
                26, Ink, TextAnchor.UpperLeft);
            body.horizontalOverflow = HorizontalWrapMode.Wrap;
            Place(body.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(Margin, 0f), new Vector2(TextWidth, 0f));

            // The bar: three zones in the status colours, the marks above it, the zone names below.
            var block = Block(parent, "Fatigue Bar");
            const float barX = Margin, barWidth = 600f, barHeight = 24f, barY = -26f;
            (float from, float to, Color color, string word)[] zones =
            {
                (0f, 0.4f, ColonyStatusPanel.Good, "FRESH"),
                (0.4f, 0.7f, ColonyStatusPanel.Low, "TIRED"),
                (0.7f, 1f, ColonyStatusPanel.Critical, "EXHAUSTED"),
            };
            foreach (var (from, to, color, word) in zones)
            {
                var zone = Image(block, word, null, color);
                zone.raycastTarget = false;
                Place(zone.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(barX + from * barWidth + 2f, barY),
                    new Vector2((to - from) * barWidth - 4f, barHeight));
                var label = Label(block, word, 20, color, TextAnchor.UpperCenter);
                Place(label.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(barX + from * barWidth, barY - barHeight - 8f),
                    new Vector2((to - from) * barWidth, 28f));
            }
            foreach (var (at, text) in new[] { (0f, "0%"), (0.4f, "40%"), (0.7f, "70%"), (1f, "100%") })
            {
                var mark = Label(block, text, 18, Dim, TextAnchor.LowerCenter);
                Place(mark.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(barX + at * barWidth - 40f, barY + 26f), new Vector2(80f, 24f));
            }

            // What changes it, beside the bar (ends at BarBlockHeight).
            var changes = new[]
            {
                ($"+{FatiguePerNight:0}%", "each night you work", ColonyStatusPanel.Critical),
                ($"-{RestRecovery:0}%", "a night of rest", ColonyStatusPanel.Good),
                ($"-{StimRecovery:0}%", "coffee and stims", ColonyStatusPanel.Good),
            };
            for (int i = 0; i < changes.Length; i++)
            {
                var (amount, what, color) = changes[i];
                float y = barY + 22f - i * 32f;
                var a = Label(block, amount, 24, color, TextAnchor.UpperRight);
                Place(a.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(760f, y), new Vector2(110f, 30f));
                var w = Label(block, what, 24, Ink, TextAnchor.UpperLeft);
                Place(w.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(890f, y), new Vector2(520f, 30f));
            }
            return (heading, body, block);
        }

        /// <summary>
        /// Places blocks one under another from <see cref="Top"/> by their height (a text's measured height, so it
        /// follows the pixel font's size at the current UI scale). The gaps shrink toward their minimum when the
        /// blocks need the room to stay above <see cref="Bottom"/>. Kept up to date every frame (a resized window).
        /// </summary>
        sealed class Stack : MonoBehaviour
        {
            public float Top, Bottom;
            public float BottomGap, MinBottomGap;
            readonly List<(RectTransform rect, Text text, float height, float gap, float minGap)> _items = new();

            public void Add(RectTransform rect, Text text, float height, float gap, float minGap) =>
                _items.Add((rect, text, height, gap, minGap));

            void LateUpdate() => Layout();

            public void Layout()
            {
                float content = 0f, gaps = BottomGap, minGaps = MinBottomGap;
                foreach (var item in _items)
                {
                    content += Height(item.text, item.height);
                    gaps += item.gap;
                    minGaps += item.minGap;
                }
                float room = Top - Bottom - content;
                float share = gaps > minGaps ? Mathf.Clamp01((room - minGaps) / (gaps - minGaps)) : 1f;
                float y = Top;
                foreach (var (rect, text, height, gap, minGap) in _items)
                {
                    y -= Mathf.Round(Mathf.Lerp(minGap, gap, share));
                    float h = Height(text, height);
                    var position = new Vector2(rect.anchoredPosition.x, y);
                    if (rect.anchoredPosition != position)
                    {
                        rect.anchoredPosition = position;
                    }
                    var size = new Vector2(rect.sizeDelta.x, h);
                    if (rect.sizeDelta != size)
                    {
                        rect.sizeDelta = size;
                    }
                    y -= h;
                }
            }

            static float Height(Text text, float height) => text != null ? Mathf.Ceil(text.preferredHeight) : height;
        }

        /// <summary>Fills in {Action} with what that action is bound to in a control scheme.</summary>
        string Bound(string text, string group)
        {
            var actions = _input != null ? _input.Actions : null;
            return System.Text.RegularExpressions.Regex.Replace(text, @"\{(\w+)\}", m =>
            {
                var action = actions?.FindAction(m.Groups[1].Value);
                return action != null ? InputBindings.Display(action, group) : m.Groups[1].Value;
            });
        }

        /// <summary>A controls row: the action, its keyboard and its gamepad binding. <paramref name="wide"/>: How to
        /// play's wider panel (1760), with wider binding columns; otherwise the 1500 windows (key bindings).</summary>
        void Row(RectTransform parent, float y, string action, string keyboard, string gamepad, Color color, bool wide = false)
        {
            var a = Label(parent, action, 28, color == Accent ? color : Dim, TextAnchor.UpperLeft);
            Place(a.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(90f, y), new Vector2(wide ? 440f : 420f, 44f));
            var k = Label(parent, keyboard, 28, color, TextAnchor.UpperLeft);
            Place(k.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(wide ? 540f : 480f, y), new Vector2(wide ? 560f : 440f, 44f));
            var g = Label(parent, gamepad, 28, color, TextAnchor.UpperLeft);
            Place(g.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(wide ? 1110f : 920f, y), new Vector2(wide ? 560f : 500f, 44f));
        }

        /// <summary>
        /// Esc, Start or (B), from either player in local co-op, goes back to the menu above (resumes from the pause
        /// menu, answers no to a question). Not while a key or button is being rebound (B may be the new button).
        /// </summary>
        IEnumerator BackOnPause(Action back)
        {
            yield return null;
            while (_rebinding || !GameInput.AnyBackPressed)
            {
                yield return null;
            }
            Sound.GameAudio.PlayUi(Sound.GameAudio.Library?.uiBack);
            back();
        }

        // ---------- Story intro ----------

        /// <summary>Lines fade in one at a time on black, then <paramref name="done"/>. Enter / (A) / Esc skips.</summary>
        public void PlayIntro(IList<string> lines, Action done)
        {
            Clear();
            Background(null, 1f);
            StartCoroutine(Intro(lines, done));
        }

        IEnumerator Intro(IList<string> lines, Action done)
        {
            var texts = new List<Text>();
            float top = 140f + lines.Count * 46f;
            for (int i = 0; i < lines.Count; i++)
            {
                var text = Label(_root, lines[i], 40, new Color(Ink.r, Ink.g, Ink.b, 0f), TextAnchor.MiddleCenter);
                Place(text.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, top - i * 92f), new Vector2(1600f, 60f));
                texts.Add(text);
            }
            if (lines.Count > 0)
            {
                texts[^1].color = new Color(Accent.r, Accent.g, Accent.b, 0f);
            }
            var hint = Label(_root, "Enter / (A): skip", 24, new Color(1f, 1f, 1f, 0.4f), TextAnchor.MiddleCenter);
            Place(hint.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 60f), new Vector2(600f, 40f));

            yield return new WaitForSeconds(0.4f);
            for (int i = 0; i < texts.Count; i++)
            {
                var target = texts[i].color;
                for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime)
                {
                    if (Skip())
                    {
                        done();
                        yield break;
                    }
                    texts[i].color = new Color(target.r, target.g, target.b, Mathf.Clamp01(t / 0.7f));
                    yield return null;
                }
                texts[i].color = new Color(target.r, target.g, target.b, 1f);
                // A longer beat before the last line.
                float hold = i == texts.Count - 2 ? 1.2f : 0.5f;
                for (float t = 0f; t < hold; t += Time.unscaledDeltaTime)
                {
                    if (Skip())
                    {
                        done();
                        yield break;
                    }
                    yield return null;
                }
            }
            for (float t = 0f; t < 2.5f && !Skip(); t += Time.unscaledDeltaTime)
            {
                yield return null;
            }
            done();
        }

        /// <summary>Enter / (A) or Esc / Start from either player (local co-op) skips the intro, a story beat or the ending.</summary>
        static bool Skip() => GameInput.AnyConfirmPressed || GameInput.AnyPausePressed;

        // ---------- Pause, settings, credits ----------

        /// <summary>The panel used by the smaller screens: centred, with a title; returns its content rect.</summary>
        RectTransform Window(string title, Vector2 size, bool overGame)
        {
            if (overGame)
            {
                var dim = Image(_root, "Dim", null, new Color(0f, 0f, 0f, 0.6f));
                Place(dim.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            }
            else
            {
                Background(_art.title, 0.35f);
            }
            var panel = Image(_root, "Panel", _panel, Color.white);
            panel.type = UnityEngine.UI.Image.Type.Sliced;
            panel.pixelsPerUnitMultiplier = UiPixels.Multiplier;
            Place(panel.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, size);
            var heading = Label(panel.rectTransform, title, 56, Accent, TextAnchor.UpperCenter);
            Place(heading.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -70f), new Vector2(size.x - 200f, 80f));
            return panel.rectTransform;
        }

        /// <summary>Buttons stacked down the middle of a window, from <paramref name="top"/>.</summary>
        List<Button> ButtonColumn(RectTransform window, float top, IList<(string label, Action action)> options)
        {
            var buttons = new List<Button>();
            for (int i = 0; i < options.Count; i++)
            {
                var (label, action) = options[i];
                var button = MenuButton(window, label, Vector2.zero, new Vector2(560f, 76f), action);
                var rect = (RectTransform)button.transform;
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 1f);
                rect.anchoredPosition = new Vector2(0f, top - i * 92f);
                buttons.Add(button);
            }
            return buttons;
        }

        /// <summary>The pause menu over the night: resume, settings, controls, quit to the title.</summary>
        /// <param name="player2Leaves">Local co-op: a button for player 2 to leave (null in single player).</param>
        /// <param name="tour">The tour of the screen underneath (null when there's none to show).</param>
        public void ShowPause(Action resume, Action settings, Action controls, Action quit, Action player2Leaves = null, Action tour = null)
        {
            Clear();
            int extra = (player2Leaves != null ? 1 : 0) + (tour != null ? 1 : 0);
            var window = Window("PAUSED", new Vector2(760f, 640f + 92f * extra), overGame: true);
            var options = new List<(string, Action)> { ("Resume", resume), ("Settings", settings), ("Controls", controls) };
            if (tour != null)
            {
                options.Add(("Tour of this screen", tour));
            }
            if (player2Leaves != null)
            {
                options.Add(("Player 2 leaves", player2Leaves));
            }
            options.Add(("Quit to title", quit));
            var buttons = ButtonColumn(window, -190f, options);
            Version(window, new Vector2(0.5f, 0f), new Vector2(0f, 34f));
            Select(buttons);
            StartCoroutine(BackOnPause(resume));
        }

        /// <summary>Picks the campaign's difficulty: a button per level, the selected one described below.</summary>
        public void ShowDifficulty(IList<(string name, string description)> levels, int selected, Action<int> pick, Action back)
        {
            Clear();
            var window = Window("DIFFICULTY", new Vector2(1000f, 780f), overGame: false);
            var options = new List<(string, Action)>();
            for (int i = 0; i < levels.Count; i++)
            {
                int level = i;
                options.Add((levels[i].name, () => pick(level)));
            }
            var buttons = ButtonColumn(window, -180f, options);
            var description = Label(window, "", 28, Ink, TextAnchor.UpperCenter);
            description.horizontalOverflow = HorizontalWrapMode.Wrap;
            Place(description.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 180f), new Vector2(820f, 110f));
            var hint = Label(window, "Fixed for the whole campaign.\nWith two players, each level plays one step easier.", 22, Dim, TextAnchor.UpperCenter);
            Place(hint.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 90f), new Vector2(820f, 64f));
            Select(buttons);
            if (selected >= 0 && selected < buttons.Count)
            {
                EventSystem.current?.SetSelectedGameObject(buttons[selected].gameObject);
            }
            StartCoroutine(Describe(buttons, levels, description));
            StartCoroutine(BackOnPause(back));
        }

        IEnumerator Describe(List<Button> buttons, IList<(string name, string description)> levels, Text text)
        {
            while (true)
            {
                var current = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
                int index = buttons.FindIndex(b => b.gameObject == current);
                if (index >= 0)
                {
                    text.text = levels[index].description;
                }
                yield return null;
            }
        }

        /// <summary>A yes / no question; Esc / Start / (B) answers no.</summary>
        public void ShowConfirm(string title, string body, string yes, Action onYes, string no, Action onNo, bool overGame)
        {
            Clear();
            var window = Window(title, new Vector2(1000f, 520f), overGame);
            var text = Label(window, body, 30, Ink, TextAnchor.UpperCenter);
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            Place(text.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -170f), new Vector2(820f, 120f));
            var buttons = ButtonColumn(window, -300f, new List<(string, Action)> { (no, onNo), (yes, onYes) });
            Select(buttons);
            StartCoroutine(BackOnPause(onNo));
        }

        /// <summary>Volumes, window mode and size, aim helper, tutorial hints and colour-blind colours. Left / Right (or the arrows) change a value.</summary>
        public void ShowSettings(Action back, bool overGame)
        {
            Clear();
            var window = Window("SETTINGS", new Vector2(1100f, 1060f), overGame);
            var rows = new List<Selectable>();
            float y = -190f;
            void Add(string label, Func<string> value, Action<int> step, Func<bool> enabled = null)
            {
                rows.Add(OptionRow(window, y, label, value, step, enabled));
                y -= 54f;
            }
            Add("Master volume", () => Bars(GameSettings.MasterVolume), d => GameSettings.MasterVolume += d);
            Add("Music", () => Bars(GameSettings.MusicVolume), d => GameSettings.MusicVolume += d);
            Add("Sound effects", () => Bars(GameSettings.EffectsVolume), d => GameSettings.EffectsVolume += d);
            Add("Voices", () => Bars(GameSettings.VoiceVolume), d => GameSettings.VoiceVolume += d);
            Add("Subtitles", () => GameSettings.Subtitles ? "On" : "Off", _ => GameSettings.Subtitles = !GameSettings.Subtitles);
#if !UNITY_WEBGL
            Add("Window", () => GameSettings.Fullscreen ? "Fullscreen" : "Windowed", _ => GameSettings.Fullscreen = !GameSettings.Fullscreen);
            // The window's size: greyed out and fixed in fullscreen, where it does nothing.
            Add("Window size", () => GameSettings.WindowSizeName(GameSettings.WindowHeight),
                d => GameSettings.StepWindowHeight(d), () => !GameSettings.Fullscreen);
#endif
            Add("Aim helper", () => AimHelper.ModeName(AimHelper.StoredMode), d => AimHelper.StepStoredMode(d));
            Add("Tutorial hints", () => GameSettings.TutorialHints ? "On" : "Off", _ => GameSettings.TutorialHints = !GameSettings.TutorialHints);
            Add("Screen shake", () => GameSettings.ScreenShake ? "On" : "Off", _ => GameSettings.ScreenShake = !GameSettings.ScreenShake);
            Add("Gamepad rumble", () => GameSettings.Rumble ? "On" : "Off", _ => GameSettings.Rumble = !GameSettings.Rumble);
            Add("Colour-blind colours", () => GameSettings.ColourBlindColours ? "On" : "Off", _ => GameSettings.ColourBlindColours = !GameSettings.ColourBlindColours);
            var bindingsButton = MenuButton(window, "Key bindings", Vector2.zero, new Vector2(420f, 72f), () => ShowBindings(() => ShowSettings(back, overGame), overGame));
            var rect = (RectTransform)bindingsButton.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0f);
            rect.anchoredPosition = new Vector2(-220f, 70f);
            var backButton = MenuButton(window, "Back", Vector2.zero, new Vector2(420f, 72f), back);
            rect = (RectTransform)backButton.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0f);
            rect.anchoredPosition = new Vector2(220f, 70f);
            rows.Add(bindingsButton);
            for (int i = 0; i < rows.Count; i++)
            {
                rows[i].navigation = new Navigation
                {
                    mode = Navigation.Mode.Explicit,
                    selectOnUp = rows[(i + rows.Count - 1) % rows.Count],
                    selectOnDown = i == rows.Count - 1 ? rows[0] : rows[i + 1],
                    selectOnRight = i == rows.Count - 1 ? backButton : null,
                };
            }
            backButton.navigation = new Navigation
            {
                mode = Navigation.Mode.Explicit,
                selectOnUp = rows[rows.Count - 2],
                selectOnDown = rows[0],
                selectOnLeft = bindingsButton,
            };
            EventSystem.current?.SetSelectedGameObject(rows[0].gameObject);
            StartCoroutine(BackOnPause(back));
        }

        // ---------- Key bindings ----------

        bool _rebinding;
        UnityEngine.InputSystem.InputActionRebindingExtensions.RebindingOperation _rebind;

        /// <summary>
        /// Every rebindable action with its keyboard-and-mouse and gamepad binding. Selecting one and pressing Enter / (A)
        /// (or clicking it) waits for the new key or button; Esc / Start cancels. A key another action used swaps over to
        /// it. Saved for every player (<see cref="InputBindings"/>).
        /// </summary>
        public void ShowBindings(Action back, bool overGame, int selectRow = 0, int selectColumn = 0)
        {
            Clear();
            CancelRebind();
            var window = Window("KEY BINDINGS", new Vector2(1500f, 1040f), overGame);
            var actions = _input != null ? _input.Actions : null;
            float y = -150f;
            Row(window, y, "", "KEYBOARD AND MOUSE", "GAMEPAD", Accent);
            var cells = new Selectable[InputBindings.Rebindable.Length, 2];
            for (int r = 0; r < InputBindings.Rebindable.Length; r++)
            {
                // 48 units a row: all 14 end well above the buttons at the bottom (52 ran into them).
                y = -200f - r * 48f;
                var (name, label) = InputBindings.Rebindable[r];
                var action = actions?.FindAction(name);
                var title = Label(window, label, 28, Dim, TextAnchor.MiddleLeft);
                Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(90f, y), new Vector2(420f, 44f));
                for (int c = 0; c < 2; c++)
                {
                    string group = c == 0 ? InputBindings.KeyboardGroup : InputBindings.GamepadGroup;
                    int index = action != null ? InputBindings.BindingIndex(action, group) : -1;
                    int row = r, column = c;
                    cells[r, c] = BindingCell(window, new Vector2(c == 0 ? 470f : 910f, y),
                        index >= 0 ? InputBindings.Display(action, group) : "-", index >= 0,
                        () => StartRebind(action, index, group, back, overGame, row, column));
                }
            }
            var reset = MenuButton(window, "Reset to defaults", Vector2.zero, new Vector2(480f, 64f), () =>
            {
                InputBindings.ResetAll();
                ShowBindings(back, overGame, InputBindings.Rebindable.Length, 0);
            });
            var resetRect = (RectTransform)reset.transform;
            resetRect.anchorMin = resetRect.anchorMax = resetRect.pivot = new Vector2(0.5f, 0f);
            resetRect.anchoredPosition = new Vector2(-260f, 56f);
            var backButton = MenuButton(window, "Back", Vector2.zero, new Vector2(480f, 64f), back);
            var backRect = (RectTransform)backButton.transform;
            backRect.anchorMin = backRect.anchorMax = backRect.pivot = new Vector2(0.5f, 0f);
            backRect.anchoredPosition = new Vector2(260f, 56f);

            // A grid: Up / Down move between rows, Left / Right between the two columns; the buttons sit under it.
            int rows = InputBindings.Rebindable.Length;
            Selectable Cell(int r, int c)
            {
                if (r >= rows)
                {
                    return c == 0 ? reset : backButton;
                }
                if (r < 0)
                {
                    r = rows - 1;
                }
                return cells[r, c].interactable ? cells[r, c] : cells[r, 1 - c];
            }
            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < 2; c++)
                {
                    cells[r, c].navigation = new Navigation
                    {
                        mode = Navigation.Mode.Explicit,
                        selectOnUp = r == 0 ? (c == 0 ? reset : backButton) : Cell(r - 1, c),
                        selectOnDown = Cell(r + 1, c),
                        selectOnLeft = c == 1 ? Cell(r, 0) : null,
                        selectOnRight = c == 0 ? Cell(r, 1) : null,
                    };
                }
            }
            reset.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnUp = Cell(rows - 1, 0), selectOnDown = Cell(0, 0), selectOnRight = backButton };
            backButton.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnUp = Cell(rows - 1, 1), selectOnDown = Cell(0, 1), selectOnLeft = reset };
            var selected = Cell(Mathf.Clamp(selectRow, 0, rows), Mathf.Clamp(selectColumn, 0, 1));
            EventSystem.current?.SetSelectedGameObject(selected.gameObject);
            StartCoroutine(BackOnPause(back));
        }

        /// <summary>One binding on the Key bindings screen: a small button showing the key.</summary>
        Selectable BindingCell(RectTransform window, Vector2 position, string text, bool interactable, Action pick)
        {
            var background = Image(window, text, null, Color.white);
            Place(background.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), position, new Vector2(380f, 42f));
            var button = background.gameObject.AddComponent<Button>();
            button.targetGraphic = background;
            var colors = button.colors;
            colors.normalColor = new Color(0.1f, 0.12f, 0.14f, 0.96f);
            colors.highlightedColor = new Color(0.16f, 0.17f, 0.18f, 1f);
            colors.selectedColor = new Color(0.34f, 0.26f, 0.1f, 1f);
            colors.pressedColor = new Color(0.44f, 0.34f, 0.14f);
            colors.disabledColor = new Color(0.08f, 0.09f, 0.1f, 0.6f);
            colors.fadeDuration = 0.05f;
            button.colors = colors;
            button.interactable = interactable;
            button.onClick.AddListener(() =>
            {
                Sound.GameAudio.PlayUi(Sound.GameAudio.Library?.uiConfirm);
                pick();
            });
            var label = Label(background.rectTransform, text, 28, interactable ? Ink : Dim, TextAnchor.MiddleCenter);
            Place(label.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            return button;
        }

        /// <summary>The keys that stay fixed: movement, pause and Esc; a new binding can't take them.</summary>
        static readonly string[] FixedControls =
        {
            "<Keyboard>/w", "<Keyboard>/a", "<Keyboard>/s", "<Keyboard>/d", "<Keyboard>/upArrow", "<Keyboard>/downArrow",
            "<Keyboard>/leftArrow", "<Keyboard>/rightArrow", "<Keyboard>/escape", "<Gamepad>/start",
            "<Mouse>/position", "<Mouse>/delta", "<Mouse>/scroll", "<Mouse>/scroll/x", "<Mouse>/scroll/y",
            "<Gamepad>/leftStick", "<Gamepad>/rightStick", "<Gamepad>/leftStick/x", "<Gamepad>/leftStick/y",
            "<Gamepad>/rightStick/x", "<Gamepad>/rightStick/y", "<Gamepad>/leftStick/up", "<Gamepad>/leftStick/down",
            "<Gamepad>/leftStick/left", "<Gamepad>/leftStick/right", "<Gamepad>/rightStick/up", "<Gamepad>/rightStick/down",
            "<Gamepad>/rightStick/left", "<Gamepad>/rightStick/right",
        };

        void StartRebind(UnityEngine.InputSystem.InputAction action, int index, string group, Action back, bool overGame, int row, int column)
        {
            if (_rebinding || action == null || index < 0)
            {
                return;
            }
            _rebinding = true;
            // The menu stays put while waiting (the pressed key or button must not move or press anything).
            if (EventSystem.current != null)
            {
                EventSystem.current.sendNavigationEvents = false;
            }
            var selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            var text = selected != null ? selected.GetComponentInChildren<Text>() : null;
            bool pad = group == InputBindings.GamepadGroup;
            if (text != null)
            {
                text.text = pad ? "PRESS A BUTTON (START: CANCEL)" : "PRESS A KEY (ESC: CANCEL)";
                text.color = Accent;
            }
            var map = action.actionMap;
            bool wasEnabled = map.enabled;
            map.Disable();
            string oldPath = action.bindings[index].effectivePath;
            var op = action.PerformInteractiveRebinding(index)
                .WithControlsHavingToMatchPath(pad ? "<Gamepad>" : "<Keyboard>")
                .WithCancelingThrough(pad ? "<Gamepad>/start" : "<Keyboard>/escape")
                .OnMatchWaitForAnother(0.1f);
            if (!pad)
            {
                op.WithControlsHavingToMatchPath("<Mouse>");
            }
            foreach (var path in FixedControls)
            {
                op.WithControlsExcluding(path);
            }
            void Finish(bool changed)
            {
                if (changed)
                {
                    SwapClash(action, index, group, oldPath);
                    InputBindings.Save(action.actionMap.asset);
                }
                if (wasEnabled)
                {
                    map.Enable();
                }
                _rebind?.Dispose();
                _rebind = null;
                if (isActiveAndEnabled)
                {
                    StartCoroutine(EndRebind(() => ShowBindings(back, overGame, row, column)));
                }
            }
            _rebind = op.OnComplete(_ => Finish(true)).OnCancel(_ => Finish(false)).Start();
        }

        /// <summary>Lets go of the menu a moment after the key is released, so it doesn't act on the same press.</summary>
        IEnumerator EndRebind(Action then)
        {
            yield return new WaitForSecondsRealtime(0.2f);
            _rebinding = false;
            if (EventSystem.current != null)
            {
                EventSystem.current.sendNavigationEvents = true;
            }
            then();
        }

        /// <summary>If another action in the same scheme had the new key, it gets this action's old one.</summary>
        static void SwapClash(UnityEngine.InputSystem.InputAction action, int index, string group, string oldPath)
        {
            string newPath = action.bindings[index].effectivePath;
            foreach (var (name, _) in InputBindings.Rebindable)
            {
                var other = action.actionMap.FindAction(name);
                if (other == null || other == action)
                {
                    continue;
                }
                int i = InputBindings.BindingIndex(other, group);
                if (i >= 0 && other.bindings[i].effectivePath == newPath)
                {
                    other.ApplyBindingOverride(i, oldPath);
                }
            }
        }

        void CancelRebind()
        {
            if (_rebind != null)
            {
                // Cancelling runs its OnCancel (which re-enables the actions); it's disposed after.
                var op = _rebind;
                _rebind = null;
                op.Cancel();
                op.Dispose();
            }
            _rebinding = false;
            if (EventSystem.current != null)
            {
                EventSystem.current.sendNavigationEvents = true;
            }
        }

        void OnDestroy() => CancelRebind();

        static string Bars(int value) => new string('|', value) + new string('.', 10 - value) + $" {value * 10}%";

        /// <summary>A settings row: label on the left, "< value >" on the right; Left / Right step it, Enter steps forward.</summary>
        /// <summary>A setting with a value and arrows. When <paramref name="enabled"/> says no, the row is greyed out
        /// without arrows and Left / Right do nothing (checked every frame, as another row can change it).</summary>
        Selectable OptionRow(RectTransform window, float y, string label, Func<string> value, Action<int> step, Func<bool> enabled = null)
        {
            var background = Image(window, label, null, Color.white);
            Place(background.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, y), new Vector2(880f, 56f));
            var row = background.gameObject.AddComponent<DayRow>();
            row.targetGraphic = background;
            var colors = row.colors;
            colors.normalColor = new Color(0.1f, 0.12f, 0.14f, 0.96f);
            colors.highlightedColor = colors.normalColor;
            colors.selectedColor = new Color(0.24f, 0.19f, 0.1f, 1f);
            colors.pressedColor = new Color(0.34f, 0.27f, 0.12f);
            colors.fadeDuration = 0.05f;
            row.colors = colors;
            var accent = Image(background.rectTransform, "Accent", null, Accent);
            Place(accent.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 1f), Vector2.zero, Vector2.zero);
            accent.rectTransform.sizeDelta = new Vector2(6f, 0f);
            accent.rectTransform.anchoredPosition = new Vector2(3f, 0f);
            accent.enabled = false;
            row.Accent = accent;
            var name = Label(background.rectTransform, label, 30, Ink, TextAnchor.MiddleLeft);
            Place(name.rectTransform, Vector2.zero, Vector2.one, new Vector2(24f, 0f), new Vector2(420f, 0f));
            var shown = Label(background.rectTransform, "", 30, Ink, TextAnchor.MiddleCenter);
            Place(shown.rectTransform, Vector2.zero, Vector2.one, new Vector2(470f, 0f), new Vector2(60f, 0f));
            var left = Label(background.rectTransform, "<", 30, Accent, TextAnchor.MiddleCenter);
            Place(left.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(430f, 0f), Vector2.zero);
            left.rectTransform.sizeDelta = new Vector2(40f, 0f);
            left.rectTransform.anchoredPosition = new Vector2(450f, 0f);
            var right = Label(background.rectTransform, ">", 30, Accent, TextAnchor.MiddleCenter);
            Place(right.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 1f), Vector2.zero, Vector2.zero);
            right.rectTransform.sizeDelta = new Vector2(40f, 0f);
            right.rectTransform.anchoredPosition = new Vector2(-30f, 0f);
            void Refresh() => shown.text = value();
            void Step(int d)
            {
                if (enabled != null && !enabled())
                {
                    return;
                }
                step(d);
                Refresh();
            }
            if (enabled != null)
            {
                StartCoroutine(GreyOut(enabled, new[] { name, shown }, new[] { left, right }));
            }
            Clickable(left, () => Step(-1));
            Clickable(right, () => Step(1));
            row.Stepped = Step;
            row.Submitted = () => Step(1);
            Refresh();
            return row;
        }

        /// <summary>Greys out a setting's texts and hides its arrows while it can't be changed.</summary>
        static IEnumerator GreyOut(Func<bool> enabled, Text[] texts, Text[] arrows)
        {
            while (texts[0] != null)
            {
                bool on = enabled();
                foreach (var text in texts)
                {
                    text.color = on ? Ink : Disabled;
                }
                foreach (var arrow in arrows)
                {
                    arrow.enabled = on;
                }
                yield return null;
            }
        }

        static void Clickable(Graphic graphic, Action action)
        {
            graphic.raycastTarget = true;
            var button = graphic.gameObject.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.onClick.AddListener(() =>
            {
                Sound.GameAudio.PlayUi(Sound.GameAudio.Library?.uiConfirm);
                action();
            });
        }

        /// <summary>Who made the game and with what.</summary>
        public void ShowCredits(Action back)
        {
            Clear();
            var window = Window("CREDITS", new Vector2(1500f, 920f), overGame: false);
            var text = Label(window, CreditsText, 26, Ink, TextAnchor.UpperLeft);
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.supportRichText = true;
            Place(text.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(110f, -170f), new Vector2(1280f, 600f));
            var backButton = MenuButton(window, "Back", new Vector2(110f, -808f), new Vector2(480f, 72f), back);
            Select(new List<Button> { backButton });
            StartCoroutine(BackOnPause(back));
        }

        const string CreditsText =
            "<color=#f2a33a>MADE BY</color>\nMirror Noir Games, with Unity.\n\n"
            + "<color=#f2a33a>CODE AND WRITING</color>\nMade together with Claude (Anthropic), using Claude Code.\n\n"
            + "<color=#f2a33a>ART</color>\nCharacters, aliens, buildings, effects and interface: generated with PixelLab and cleaned up for the game.\n"
            + "Ground tiles and some props: PostApo Lands SET1 and SET2 by Szadi art. (szadiart.itch.io).\n\n"
            + "<color=#f2a33a>MUSIC AND SOUND</color>\nGenerated with ElevenLabs.\n\n"
            + "<color=#f2a33a>ALSO USED</color>\nA* Pathfinding Project by Aron Granberg. TopDown Weather System by SemaPyrus.\n"
            + "Font: Press Start 2P by CodeMan38 (SIL Open Font License).";

        // ---------- Building blocks ----------

        void Background(Sprite sprite, float brightness)
        {
            var bg = Image(_root, "Background", sprite, sprite != null ? new Color(brightness, brightness, brightness) : Color.black);
            bg.preserveAspect = false;
            Place(bg.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            if (sprite != null)
            {
                // Covers the whole picture at the image's own shape: on an ultrawide screen the top and bottom are
                // cut off instead of the picture being stretched.
                var fitter = bg.gameObject.AddComponent<AspectRatioFitter>();
                fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
                fitter.aspectRatio = sprite.rect.width / sprite.rect.height;
            }
        }

        Button MenuButton(RectTransform parent, string label, Vector2 position, Vector2 size, Action action)
        {
            var image = Image(parent, label, _button, Color.white);
            image.type = UnityEngine.UI.Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = UiPixels.Multiplier;
            Place(image.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), position, size);
            var button = image.gameObject.AddComponent<Button>();
            var colors = button.colors;
            colors.normalColor = new Color(0.75f, 0.8f, 0.8f);
            colors.highlightedColor = Color.white;
            colors.selectedColor = Color.white;
            colors.pressedColor = new Color(0.7f, 0.6f, 0.4f);
            button.colors = colors;
            // The selected button gets a thin amber frame (the steel button alone barely changes when selected).
            var mark = new GameObject("Selected", typeof(RectTransform));
            mark.transform.SetParent(image.transform, false);
            var mr = (RectTransform)mark.transform;
            mr.anchorMin = Vector2.zero;
            mr.anchorMax = Vector2.one;
            mr.offsetMin = mr.offsetMax = Vector2.zero;
            const float edge = 4f;   // two UI art pixels
            foreach (var (min, max, offsetMin, offsetMax) in new[]
            {
                (new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -edge), Vector2.zero),   // top
                (new Vector2(0f, 0f), new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, edge)),    // bottom
                (new Vector2(0f, 0f), new Vector2(0f, 1f), Vector2.zero, new Vector2(edge, 0f)),    // left
                (new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-edge, 0f), Vector2.zero),   // right
            })
            {
                var side = Image(mark.transform, "Edge", null, Accent);
                side.raycastTarget = false;
                var r = side.rectTransform;
                r.anchorMin = min;
                r.anchorMax = max;
                r.offsetMin = offsetMin;
                r.offsetMax = offsetMax;
            }
            image.gameObject.AddComponent<SelectedMark>().Mark = mark;
            button.onClick.AddListener(() =>
            {
                Sound.GameAudio.PlayUi(Sound.GameAudio.Library?.uiConfirm);
                action();
            });
            var text = Label(image.rectTransform, label, 34, Color.white, TextAnchor.MiddleCenter);
            Place(text.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            return button;
        }

        static void Select(List<Button> buttons)
        {
            for (int i = 0; i < buttons.Count; i++)
            {
                var nav = new Navigation { mode = Navigation.Mode.Explicit };
                nav.selectOnUp = buttons[(i + buttons.Count - 1) % buttons.Count];
                nav.selectOnDown = buttons[(i + 1) % buttons.Count];
                buttons[i].navigation = nav;
            }
            if (buttons.Count > 0)
            {
                EventSystem.current?.SetSelectedGameObject(buttons[0].gameObject);
            }
        }

        Image Image(Transform parent, string name, Sprite sprite, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var image = go.AddComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            return image;
        }

        Text Label(Transform parent, string content, int size, Color color, TextAnchor anchor)
        {
            var go = new GameObject("Text", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var text = go.AddComponent<Text>();
            text.text = content;
            GameFont.Apply(text, size);
            text.color = color;
            text.alignment = anchor;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            var outline = go.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.75f);
            outline.effectDistance = new Vector2(2f, -2f);
            return text;
        }

        static void Place(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax, Vector2 position, Vector2 size)
        {
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = anchorMin == anchorMax ? anchorMin : new Vector2(0.5f, 0.5f);
            if (anchorMin == anchorMax)
            {
                rect.anchoredPosition = position;
                rect.sizeDelta = size;
            }
            else
            {
                rect.offsetMin = position;
                rect.offsetMax = -size;
            }
        }
    }
}
