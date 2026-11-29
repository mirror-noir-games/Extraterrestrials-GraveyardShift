using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace GraveyardShift.UI
{
    /// <summary>
    /// One row of the day-shift list. The whole row is the selectable (keyboard, gamepad and mouse hover all land on
    /// it): Submit presses its button, Left / Right step its option. The buy chip and the arrows are clickable too.
    /// </summary>
    public class DayRow : Selectable, ISubmitHandler, IPointerClickHandler
    {
        public Action Submitted;
        public Action<int> Stepped;
        public Action Focused;
        public Graphic Accent;

        public void OnSubmit(BaseEventData eventData) => Submitted?.Invoke();

        public void OnPointerClick(PointerEventData eventData)
        {
            // A click on the row body presses it, like Submit (the chip and arrows handle their own clicks).
            if (eventData.button == PointerEventData.InputButton.Left)
            {
                Submitted?.Invoke();
            }
        }

        public override void OnMove(AxisEventData eventData)
        {
            if (Stepped != null && (eventData.moveDir == MoveDirection.Left || eventData.moveDir == MoveDirection.Right))
            {
                Sound.GameAudio.PlayUi(Sound.GameAudio.Library?.uiMove);
                Stepped(eventData.moveDir == MoveDirection.Left ? -1 : 1);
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

        public override void OnSelect(BaseEventData eventData)
        {
            base.OnSelect(eventData);
            if (Accent != null)
            {
                Accent.enabled = true;
            }
            Focused?.Invoke();
        }

        public override void OnDeselect(BaseEventData eventData)
        {
            base.OnDeselect(eventData);
            if (Accent != null)
            {
                Accent.enabled = false;
            }
        }
    }
}
