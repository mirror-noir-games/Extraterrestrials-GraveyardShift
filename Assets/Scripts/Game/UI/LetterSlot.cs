using System;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace GraveyardShift.UI
{
    /// <summary>
    /// One letter of the high score initials: Up / Down change it, Left / Right move to the next slot (its explicit
    /// navigation), Submit moves on. Works with the keyboard, a gamepad and the mouse through the UI event system.
    /// </summary>
    public class LetterSlot : Selectable, ISubmitHandler
    {
        /// <summary>+1 for Up (the next letter), -1 for Down.</summary>
        public Action<int> Changed;
        public Action Submitted;

        public void OnSubmit(BaseEventData eventData) => Submitted?.Invoke();

        public override void OnMove(AxisEventData eventData)
        {
            if (Changed != null && (eventData.moveDir == MoveDirection.Up || eventData.moveDir == MoveDirection.Down))
            {
                Sound.GameAudio.PlayUi(Sound.GameAudio.Library?.uiMove);
                Changed(eventData.moveDir == MoveDirection.Up ? 1 : -1);
                eventData.Use();
                return;
            }
            base.OnMove(eventData);
        }

        public override void OnPointerEnter(PointerEventData eventData)
        {
            base.OnPointerEnter(eventData);
            if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject != gameObject)
            {
                EventSystem.current.SetSelectedGameObject(gameObject);
            }
        }
    }
}
