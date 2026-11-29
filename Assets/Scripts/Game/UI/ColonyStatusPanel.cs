using GraveyardShift.Combat;
using GraveyardShift.World;
using UnityEngine;
using UnityEngine.UI;

namespace GraveyardShift.UI
{
    /// <summary>
    /// The night HUD's status panel, between the squad cards and the weapon panel: the night and the clock, a bar
    /// filling from sunset toward the dawn mark (tonight's dawn time after it, a tick for each hour of darkness under
    /// it; after dawn the clock counts down the mop-up in amber, the bar drains and the dawn time reads RETREAT), and the shelter and generator as segmented bars with their
    /// percentage. A bar turns amber below 60% and red below 30%, and flashes while its building is being hit.
    /// Built by NightSceneBuilder.
    /// </summary>
    public class ColonyStatusPanel : MonoBehaviour
    {
        [SerializeField] Text _night;
        [SerializeField] Text _time;
        [Tooltip("The night's progress: stretched from the left edge of its track.")]
        [SerializeField] RectTransform _nightFill;
        [SerializeField] Text _dawnTime;
        [SerializeField] Image[] _shelterCells;
        [SerializeField] Image[] _generatorCells;
        [SerializeField] Text _shelterPercent;
        [SerializeField] Text _generatorPercent;

        // Green, amber and red by default. Settings → Colour-blind colours switches to teal, amber and red: checked with
        // simulated protanopia, deuteranopia and tritanopia (2026-11-08), every pair stays clearly apart (the closest,
        // amber and red with deuteranopia, also differs in lightness). Bar lengths, percentages and blinking carry the
        // same information too.
        static readonly Color GoodNormal = new(0.38f, 0.78f, 0.41f);
        static readonly Color LowNormal = new(0.94f, 0.67f, 0.2f);
        static readonly Color CriticalNormal = new(0.86f, 0.25f, 0.2f);
        static readonly Color GoodSafe = new(0.3f, 0.76f, 0.74f);
        static readonly Color LowSafe = new(0.96f, 0.72f, 0.22f);
        static readonly Color CriticalSafe = new(0.84f, 0.2f, 0.18f);

        public static Color Good => GameSettings.ColourBlindColours ? GoodSafe : GoodNormal;
        public static Color Low => GameSettings.ColourBlindColours ? LowSafe : LowNormal;
        public static Color Critical => GameSettings.ColourBlindColours ? CriticalSafe : CriticalNormal;
        static readonly Color Empty = new(0.16f, 0.18f, 0.23f);
        static readonly Color Ink = new(0.88f, 0.91f, 0.89f);
        const float FlashSeconds = 0.5f;

        Image _nightFillImage;
        Color? _fillColour, _timeColour;
        float _shelterLast = -1f, _generatorLast = -1f;
        int _ticksForNight = -1;
        readonly System.Collections.Generic.List<GameObject> _ticks = new();
        float _shelterHitAt = -10f, _generatorHitAt = -10f;

        public static Color ColorFor(float fraction) => fraction > 0.6f ? Good : fraction > 0.3f ? Low : Critical;

        void LateUpdate()
        {
            var night = NightController.Instance;
            if (night == null)
            {
                return;
            }
            _night.text = $"NIGHT {night.NightNumber}";
            _nightFillImage ??= _nightFill.GetComponent<Image>();
            if (_nightFillImage != null && _fillColour == null)
            {
                _fillColour = _nightFillImage.color;
            }
            if (night.DawnReached && night.IsCombatActive)
            {
                // The dawn mop-up: the clock counts down to when the aliens left go back underground, and the bar
                // drains with it.
                float left = night.MopUpLeft;
                int seconds = Mathf.CeilToInt(left);
                _time.text = $"{seconds / 60}:{seconds % 60:00}";
                _time.color = Low;
                _nightFill.anchorMax = new Vector2(left / Mathf.Max(1f, NightController.MopUpSeconds), 1f);
                if (_nightFillImage != null)
                {
                    _nightFillImage.color = Low;
                }
                if (_dawnTime != null)
                {
                    _dawnTime.text = "RETREAT";
                }
            }
            else
            {
                _time.text = night.ClockText;
                _time.color = _timeColour ??= _time.color;
                _nightFill.anchorMax = new Vector2(night.Progress, 1f);
                if (_nightFillImage != null && _fillColour != null)
                {
                    _nightFillImage.color = _fillColour.Value;
                }
                if (_dawnTime != null)
                {
                    _dawnTime.text = night.DawnText;
                }
            }
            if (_ticksForNight != night.NightNumber)
            {
                MakeTicks(night.DarkHours);
                _ticksForNight = night.NightNumber;
            }

            Show(Shelter.Instance != null ? Shelter.Instance.Health : null, _shelterCells, _shelterPercent, ref _shelterLast, ref _shelterHitAt);
            Show(Generator.Instance != null ? Generator.Instance.Health : null, _generatorCells, _generatorPercent, ref _generatorLast, ref _generatorHitAt, "OFF");
        }

        /// <summary>A tick under the night bar at each full hour of darkness.</summary>
        void MakeTicks(float hours)
        {
            foreach (var tick in _ticks)
            {
                Destroy(tick);
            }
            _ticks.Clear();
            var track = (RectTransform)_nightFill.parent;
            for (int hour = 1; hour < hours; hour++)
            {
                var image = new GameObject($"Tick {hour}", typeof(RectTransform)).AddComponent<Image>();
                image.transform.SetParent(track, false);
                image.color = new Color(0.35f, 0.39f, 0.47f);
                image.raycastTarget = false;
                var rect = image.rectTransform;
                float x = Mathf.Round(hour / hours * track.rect.width / UiPixels.Size) * UiPixels.Size;
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
                rect.anchoredPosition = new Vector2(x, -track.rect.height - UiPixels.Size * 2f);
                rect.sizeDelta = new Vector2(UiPixels.Size, UiPixels.Size);
                _ticks.Add(image.gameObject);
            }
        }

        /// <param name="dead">The text in place of 0% once it's destroyed (the generator: OFF), or null.</param>
        void Show(Health health, Image[] cells, Text percent, ref float last, ref float hitAt, string dead = null)
        {
            float fraction = health != null ? health.Fraction : 1f;
            if (last >= 0f && fraction < last - 0.0001f)
            {
                hitAt = Time.time;
            }
            last = fraction;

            // Flashing red-white while hit, otherwise the health colour.
            bool hit = Time.time - hitAt < FlashSeconds;
            bool flashOn = hit && Mathf.Repeat(Time.time * 8f, 1f) < 0.5f;
            var colour = flashOn ? Critical : ColorFor(fraction);
            int lit = Mathf.CeilToInt(fraction * cells.Length - 0.0001f);
            for (int i = 0; i < cells.Length; i++)
            {
                cells[i].color = i < lit ? colour : Empty;
            }
            percent.text = dead != null && health != null && health.IsDead ? dead : $"{Mathf.CeilToInt(fraction * 100f)}%";
            percent.color = flashOn ? Critical : fraction > 0.6f ? Ink : colour;
        }
    }
}
