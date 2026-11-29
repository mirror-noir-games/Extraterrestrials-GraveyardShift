using UnityEngine;
using UnityEngine.UI;

namespace GraveyardShift.UI
{
    /// <summary>
    /// Keeps a Text's pixel-font size on a 4-screen-pixel step at the current <see cref="UiScale"/> step (half of the
    /// font's 8-pixel design), so it stays as crisp as it can at any resolution. Added by <see cref="GameFont.Apply"/>.
    /// </summary>
    [RequireComponent(typeof(Text))]
    public class PixelText : MonoBehaviour
    {
        [Tooltip("Size in reference units at 1080p before snapping.")]
        [SerializeField] float _size = 16f;

        public float Size
        {
            get => _size;
            set
            {
                _size = value;
                Apply();
            }
        }

        void OnEnable()
        {
            UiScale.Changed += Apply;
            Apply();
        }

        void OnDisable() => UiScale.Changed -= Apply;

        void Apply() => GetComponent<Text>().fontSize = GameFont.Crisp(_size);
    }
}
