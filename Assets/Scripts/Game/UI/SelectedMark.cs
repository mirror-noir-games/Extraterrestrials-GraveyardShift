using UnityEngine;
using UnityEngine.EventSystems;

namespace GraveyardShift.UI
{
    /// <summary>
    /// Shows a mark (the amber frame around a menu button) while its selectable is selected, so you can tell where you
    /// are with the keyboard or a gamepad.
    /// </summary>
    public class SelectedMark : MonoBehaviour, ISelectHandler, IDeselectHandler
    {
        [SerializeField] GameObject _mark;

        public GameObject Mark
        {
            get => _mark;
            set
            {
                _mark = value;
                Refresh();
            }
        }

        void OnEnable() => Refresh();

        public void OnSelect(BaseEventData eventData) => Show(true);

        public void OnDeselect(BaseEventData eventData) => Show(false);

        void Refresh() => Show(EventSystem.current != null && EventSystem.current.currentSelectedGameObject == gameObject);

        void Show(bool on)
        {
            if (_mark != null)
            {
                _mark.SetActive(on);
            }
        }
    }
}
