using GraveyardShift.Marines;
using UnityEngine;
using UnityEngine.UI;

namespace GraveyardShift.UI
{
    /// <summary>
    /// One marine's card on the night HUD: portrait, name and slot number, and a health bar. The marine you control
    /// is highlighted; one calling for help flashes red; a fallen marine greys out; one talking on the radio shows a
    /// pulsing speaker by the portrait.
    /// </summary>
    public class SquadCard : MonoBehaviour
    {
        [SerializeField] Image _frame;
        [SerializeField] Image _portrait;
        [SerializeField] Image _healthFill;
        [SerializeField] Text _name;
        [SerializeField] Text _status;
        [Tooltip("The health in percent, right of the bar (like the shelter and generator).")]
        [SerializeField] Text _healthPercent;
        [Tooltip("A little speaker by the portrait, shown (pulsing) while this marine talks on the radio.")]
        [SerializeField] Image _talking;
        [Tooltip("The slot number (the key that switches to this marine), on the portrait's top-left corner.")]
        [SerializeField] Text _slot;

        static readonly Color Controlled = new(1f, 0.86f, 0.4f);
        static readonly Color Normal = Color.white;   // the plate as drawn, like the colony status panel
        static readonly Color Help = new(1f, 0.4f, 0.32f);
        static readonly Color Fallen = new(0.35f, 0.35f, 0.38f);

        const int NameSize = 22, NameMinSize = 14;

        Sprite _slotPortrait;

        string _shownName;
        int _shownStripes = -1;

        public void Show(Marine marine, int slot, bool controlled, bool calling, bool blink)
        {
            gameObject.SetActive(marine != null);
            if (marine == null)
            {
                return;
            }
            // The marine's own portrait (tied to their name); the slot's stand-in otherwise.
            _slotPortrait ??= _portrait.sprite;
            _portrait.sprite = marine.Portrait != null ? marine.Portrait : _slotPortrait;
            if (marine.Stripes != _shownStripes)
            {
                _shownStripes = marine.Stripes;
                Chevrons.AddTo(_portrait.rectTransform, marine.Stripes);
            }
            bool dead = marine.Health.IsDead;
            // The slot number has its own badge on the portrait, so the name line keeps the room for "SSgt. Lindqvist".
            if (_slot != null)
            {
                _slot.text = slot.ToString();
            }
            string name = _slot != null ? marine.DisplayName : $"{slot} {marine.DisplayName}";
            if (name != _shownName)
            {
                _shownName = name;
                FitName(name);
            }
            float health = dead ? 0f : Mathf.Clamp01(marine.Health.Fraction);
            _healthFill.rectTransform.anchorMax = new Vector2(health, 1f);
            var healthColor = health > 0.6f ? ColonyStatusPanel.Good : health > 0.3f ? ColonyStatusPanel.Low : ColonyStatusPanel.Critical;
            _healthFill.color = healthColor;
            if (_healthPercent != null)
            {
                _healthPercent.text = dead ? "0%" : $"{Mathf.CeilToInt(health * 100f)}%";
                _healthPercent.color = dead ? Fallen : health > 0.6f ? Color.white : healthColor;
            }
            var ai = dead || controlled || calling ? null : marine.GetComponent<MarineAI>();
            _status.text = dead ? "KIA" : calling ? "HELP!" : controlled ? (Marines.CoopPlayers.IsCoop ? $"P{marine.ControlledBy + 1}" : "YOU") : ai != null ? ai.StatusText : "";
            _status.color = calling ? Help : controlled ? Controlled : ai != null && ai.Helping ? Controlled : Normal * 0.8f;
            Color frame = dead ? Fallen : calling && blink ? Help : controlled ? Controlled : Normal;
            _frame.color = frame;
            _portrait.color = dead ? Fallen : Color.white;
            if (_talking != null)
            {
                bool talking = !dead && Sound.Radio.IsSpeaking(marine.DisplayName);
                _talking.enabled = talking;
                if (talking)
                {
                    _talking.color = new Color(1f, 1f, 1f, 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 9f)));
                }
            }
        }

        /// <summary>Long names ("2 Cpl. Lindqvist") step the font down until they fit inside the card.</summary>
        void FitName(string name)
        {
            _name.text = name;
            float width = _name.rectTransform.rect.width;
            for (int size = NameSize; size >= NameMinSize; size -= 2)
            {
                GameFont.Apply(_name, size);
                if (width <= 0f || _name.preferredWidth <= width)
                {
                    return;
                }
            }
        }
    }
}
