using System.Collections.Generic;
using GraveyardShift.Combat;
using UnityEngine;
using UnityEngine.UI;

namespace GraveyardShift.UI
{
    /// <summary>
    /// The night HUD's weapon panel, right of the colony status panel: the weapon's icon and name (the carried weapon
    /// in grey on the right), the magazine as a row of rounds emptying as it fires (fat shells for a shotgun, 30 ticks
    /// of a few rounds each for a big magazine, refilling in blue while reloading), the rounds left in big digits, the
    /// squad's shared ammo by the ammo box, and the special and the shove as small tags: lit when ready, the shove's
    /// filling as it recharges. Built by NightSceneBuilder.
    /// </summary>
    public class WeaponPanel : MonoBehaviour
    {
        [SerializeField] Image _icon;
        [SerializeField] Text _name;
        [SerializeField] Text _other;
        [Tooltip("The magazine row: the rounds are made in it whenever the magazine size changes.")]
        [SerializeField] RectTransform _rounds;
        [SerializeField] Text _count;
        [Tooltip("\"/30\" after the count, or the reload percentage.")]
        [SerializeField] Text _size;
        [SerializeField] Text _pool;
        [Tooltip("A tag is a border with an inner face: green all over when ready, an outline when not.")]
        [SerializeField] Image _specialChip;
        [SerializeField] Image _specialFace;
        [SerializeField] Text _special;
        [SerializeField] Image _shoveChip;
        [SerializeField] Image _shoveFace;
        [Tooltip("Inside the shove tag's face, growing from the left while the shove recharges.")]
        [SerializeField] Image _shoveFill;
        [SerializeField] Text _shove;

        /// <summary>At most this many ticks; a bigger magazine gets one tick per few rounds.</summary>
        const int MaxTicks = 30;
        /// <summary>Magazines up to this size are drawn as fat shells (the shotgun's 6, upgraded 9).</summary>
        const int MaxShells = 12;
        const float Px = UiPixels.Size;

        static readonly Color Brass = new(0.87f, 0.73f, 0.38f);
        static readonly Color ShellHull = new(0.77f, 0.24f, 0.2f);
        static readonly Color Reloading = new(0.38f, 0.59f, 0.87f);
        static readonly Color Empty = new(0.16f, 0.18f, 0.23f);
        static readonly Color Ink = new(0.88f, 0.91f, 0.89f);
        static readonly Color Dim = new(0.42f, 0.45f, 0.46f);
        static readonly Color ChipInk = new(0.06f, 0.12f, 0.07f);
        /// <summary>The plate's dark screen, for an unlit tag's face.</summary>
        static readonly Color Screen = new(0.07f, 0.08f, 0.09f);
        static readonly Color Charging = new(0.31f, 0.34f, 0.36f);

        readonly List<(RectTransform fill, Image hull, Image @base)> _ticks = new();
        int _ticksFor = -1;
        float _tickHeight;
        string _countText;
        WeaponData _nameFor;
        int _nameTier = -1;
        string _nameOther;
        int _nameSize, _countSize;

        /// <summary>
        /// A copy of this panel beside it, for local co-op's second player. The rounds and the flare count this one
        /// made are left out of the copy; it makes its own.
        /// </summary>
        public WeaponPanel CloneFor(string name)
        {
            var copy = Instantiate(this, transform.parent);
            copy.name = name;
            foreach (Transform round in copy._rounds)
            {
                Destroy(round.gameObject);
            }
            var flares = copy._size.transform.parent.Find("Flares");
            if (flares != null)
            {
                Destroy(flares.gameObject);
            }
            return copy;
        }

        /// <summary>Shows <paramref name="marine"/>'s weapon; called every frame by the HUD.</summary>
        public void Show(Marines.Marine marine)
        {
            if (marine == null || marine.Weapon == null || marine.Weapon.Data == null)
            {
                return;
            }
            var weapon = marine.Weapon;
            // The carried weapon in three letters on the right; the name shortened when the two don't fit side by side.
            _other.text = marine.OtherWeapon != null ? "+" + Short(marine.OtherWeapon.displayName) : "";
            string pluses = weapon.Tier > 0 ? new string('+', weapon.Tier) : "";
            // Fitted again when the weapon or the font size (UI scale) changes.
            if (_nameFor != weapon.Data || _nameTier != weapon.Tier || _nameOther != _other.text || _nameSize != _name.fontSize)
            {
                _nameSize = _name.fontSize;
                _nameFor = weapon.Data;
                _nameTier = weapon.Tier;
                _nameOther = _other.text;
                FitName(weapon.Data.displayName.ToUpperInvariant(), pluses);
            }
            if (_icon != null)
            {
                _icon.sprite = weapon.Data.icon;
                _icon.enabled = weapon.Data.icon != null;
            }

            int size = Mathf.Max(1, weapon.MagazineSize);
            if (_ticksFor != size)
            {
                MakeRounds(size);
            }
            bool reloading = weapon.IsReloading;
            float fraction = reloading ? weapon.ReloadProgress : (float)weapon.RoundsInMagazine / size;
            ShowRounds(fraction, reloading, size <= MaxShells);

            string count = reloading ? "RELOAD" : weapon.RoundsInMagazine.ToString();
            _count.text = count;
            _count.color = reloading ? Reloading : Ink;
            _size.text = reloading ? $"{Mathf.RoundToInt(weapon.ReloadProgress * 100f)}%" : $"/{size}";
            _size.color = reloading ? Reloading : Dim;
            if (_countText != count || _countSize != _count.fontSize)
            {
                _countSize = _count.fontSize;
                // The small text sits right after the big digits, on their baseline.
                _countText = count;
                var r = _size.rectTransform;
                r.anchoredPosition = new Vector2(_count.rectTransform.anchoredPosition.x + Snap(_count.preferredWidth) + (reloading ? 4f * Px : 2f * Px),
                    r.anchoredPosition.y);
            }

            ShowPool();
            ShowFlares();
            ShowChips(marine, weapon);
        }

        Text _flares;
        Image _flareIcon;

        /// <summary>The squad's flares at the right end of the count's row: a flare stick and the number (red at 0).</summary>
        void ShowFlares()
        {
            if (_flares == null)
            {
                var plate = (RectTransform)transform;
                _flares = Instantiate(_size, _size.transform.parent);
                _flares.name = "Flares";
                _flares.alignment = TextAnchor.UpperRight;
                var r = _flares.rectTransform;
                float right = plate.rect.width - 12f * Px;
                r.anchoredPosition = new Vector2(right - r.sizeDelta.x, _size.rectTransform.anchoredPosition.y);
                // A child of the number, so it stays beside it whatever the UI scale or the number's width.
                _flareIcon = NewImage("Flare Icon", _flares.transform, Color.white);
                _flareIcon.sprite = Combat.Flare.Icon;
                var ir = _flareIcon.rectTransform;
                ir.anchorMin = ir.anchorMax = new Vector2(1f, 1f);
                ir.pivot = new Vector2(1f, 0.5f);
                // The 6×2 stick at twice the panel's art pixel, so it reads as a flare.
                ir.sizeDelta = new Vector2(12f * Px, 4f * Px);
                ir.localRotation = Quaternion.Euler(0f, 0f, 45f);
            }
            int count = FlarePool.Count;
            _flares.text = count > 99 ? "99" : count.ToString();
            _flares.color = count > 0 ? Ink : ColonyStatusPanel.Critical;
            // Left of the number's first digit, level with the middle of the digits (the text sits at the top of its box;
            // the font's digits sit 3 art pixels above where 30% of the size would put them).
            _flareIcon.rectTransform.anchoredPosition = new Vector2(-Snap(_flares.preferredWidth) - 3f * Px, -Mathf.Round(_flares.fontSize * 0.3f / Px) * Px + 3f * Px);
        }

        /// <summary>
        /// The name with its upgrade pluses, as long as it fits left of the carried weapon: else the initials of a
        /// name of several words ("MG++"), else the name cut short.
        /// </summary>
        void FitName(string name, string pluses)
        {
            float room = _name.rectTransform.rect.width - (_other.text.Length > 0 ? _other.preferredWidth + 4f * Px : 0f);
            _name.text = name + pluses;
            if (_name.preferredWidth <= room)
            {
                return;
            }
            var words = name.Split(' ', System.StringSplitOptions.RemoveEmptyEntries);
            if (words.Length > 1)
            {
                var initials = new System.Text.StringBuilder();
                foreach (var word in words)
                {
                    initials.Append(word[0]);
                }
                name = initials.ToString();
                _name.text = name + pluses;
            }
            while (_name.preferredWidth > room && name.Length > 1)
            {
                name = name.Substring(0, name.Length - 1);
                _name.text = name + "." + pluses;
            }
        }

        static string Short(string name)
        {
            string upper = name.ToUpperInvariant().Replace(" ", "");
            return upper.Length <= 3 ? upper : upper.Substring(0, 3);
        }

        static float Snap(float units) => Mathf.Ceil(units / Px) * Px;

        /// <summary>The magazine row: one tick per round up to 30 (shells up to 12), else 30 ticks of a few rounds each.</summary>
        void MakeRounds(int size)
        {
            foreach (var tick in _ticks)
            {
                Destroy(tick.fill.parent.gameObject);
            }
            _ticks.Clear();
            _ticksFor = size;
            int count = Mathf.Min(size, MaxTicks);
            bool shells = size <= MaxShells;
            float width = _rounds.rect.width;
            _tickHeight = _rounds.rect.height;
            float step = Mathf.Floor(width / count / Px) * Px;
            // A gap of one art pixel between ticks, three between shells.
            float tickWidth = shells ? step - 3f * Px : Mathf.Max(Px, step - Px);
            for (int i = 0; i < count; i++)
            {
                var back = NewImage($"Round {i + 1}", _rounds, Empty);
                var br = back.rectTransform;
                br.anchorMin = br.anchorMax = br.pivot = new Vector2(0f, 0f);
                br.anchoredPosition = new Vector2(i * step, 0f);
                br.sizeDelta = new Vector2(tickWidth, _tickHeight);
                // The fill grows up from the bottom: a round fed in, or a part-empty tick of a big magazine.
                var hull = NewImage("Fill", br, Brass);
                var fr = hull.rectTransform;
                fr.anchorMin = new Vector2(0f, 0f);
                fr.anchorMax = new Vector2(1f, 0f);
                fr.pivot = new Vector2(0.5f, 0f);
                fr.offsetMin = fr.offsetMax = Vector2.zero;
                Image @base = null;
                if (shells)
                {
                    // The shell's brass head, three art pixels high.
                    @base = NewImage("Brass", br, Brass);
                    var r = @base.rectTransform;
                    r.anchorMin = new Vector2(0f, 0f);
                    r.anchorMax = new Vector2(1f, 0f);
                    r.pivot = new Vector2(0.5f, 0f);
                    r.offsetMin = Vector2.zero;
                    r.offsetMax = new Vector2(0f, 3f * Px);
                }
                _ticks.Add((fr, hull, @base));
            }
        }

        void ShowRounds(float fraction, bool reloading, bool shells)
        {
            float filled = fraction * _ticks.Count;
            // Brass while there's a good part left, red in the last 30%; blue while reloading.
            bool low = !reloading && fraction <= 0.3f;
            var colour = reloading ? Reloading : low ? ColonyStatusPanel.Critical : shells ? ShellHull : Brass;
            for (int i = 0; i < _ticks.Count; i++)
            {
                var (fill, hull, @base) = _ticks[i];
                float part = Mathf.Clamp01(filled - i);
                // Whole art pixels, and a round that's there at all shows at least one.
                float height = part <= 0f ? 0f : Mathf.Max(Px, Mathf.Floor(_tickHeight * part / Px) * Px);
                fill.sizeDelta = new Vector2(0f, height);
                hull.color = colour;
                if (@base != null)
                {
                    @base.enabled = part >= 1f;
                    @base.color = reloading || low ? colour : Brass;
                }
            }
        }

        /// <summary>The shared ammo: amber when low, red, blinking and with "!" below a third of that.</summary>
        void ShowPool()
        {
            int rounds = AmmoPool.Rounds;
            string count = rounds > 9999 ? "9999+" : rounds.ToString();
            int low = NightHud.LowAmmoAt;
            bool critical = rounds < low / 3;
            _pool.text = critical ? count + "!" : count;
            _pool.color = rounds >= low ? Ink
                : critical && Mathf.Repeat(Time.unscaledTime, 0.7f) > 0.45f ? Color.white
                : critical ? ColonyStatusPanel.Critical : ColonyStatusPanel.Low;
        }

        void ShowChips(Marines.Marine marine, Weapon weapon)
        {
            // The shove: lit when ready, filling up while it recharges.
            var shove = marine.Shove;
            float charge = shove != null ? shove.Charge : 1f;
            bool shoveReady = shove == null || shove.Ready;
            _shoveChip.color = shoveReady ? ColonyStatusPanel.Good : Dim;
            _shoveFace.color = shoveReady ? ColonyStatusPanel.Good : Screen;
            _shoveFill.enabled = !shoveReady;
            _shoveFill.color = Charging;
            var sr = _shoveFill.rectTransform;
            float inner = _shoveFace.rectTransform.rect.width;
            sr.sizeDelta = new Vector2(Mathf.Floor(inner * charge / Px) * Px, sr.sizeDelta.y);
            _shove.color = shoveReady ? ChipInk : Dim;

            // The special to its left: GL, FIRE or BRACE, lit when ready (or braced).
            string label = weapon.HasGrenadeLauncher ? "GL" : weapon.HasFireLine ? "FIRE" : weapon.HasBrace ? "BRACE" : "";
            bool on = weapon.HasBrace ? weapon.Braced : weapon.SpecialReady;
            _specialChip.gameObject.SetActive(label.Length > 0);
            if (label.Length > 0)
            {
                _special.text = label;
                _special.color = on ? ChipInk : Dim;
                _specialChip.color = on ? ColonyStatusPanel.Good : Dim;
                _specialFace.color = on ? ColonyStatusPanel.Good : Screen;
                var cr = (RectTransform)_specialChip.transform;
                float width = Snap(_special.preferredWidth) + 4f * Px;
                var shoveRect = (RectTransform)_shoveChip.transform;
                cr.sizeDelta = new Vector2(width, cr.sizeDelta.y);
                cr.anchoredPosition = new Vector2(shoveRect.anchoredPosition.x - shoveRect.rect.width - 3f * Px, cr.anchoredPosition.y);
            }
        }

        static Image NewImage(string name, Transform parent, Color colour)
        {
            var image = new GameObject(name, typeof(RectTransform)).AddComponent<Image>();
            image.transform.SetParent(parent, false);
            image.color = colour;
            image.raycastTarget = false;
            return image;
        }
    }
}
