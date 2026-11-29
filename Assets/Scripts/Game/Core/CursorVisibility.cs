using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace GraveyardShift
{
    /// <summary>
    /// Shows and hides the system cursor the way games usually do: it goes away as soon as a gamepad is used (a stick,
    /// the D-pad, any button or trigger), on every screen, and comes back the moment the mouse moves, clicks or scrolls.
    /// At night it also stays hidden while the crosshair stands in for it (<see cref="CrosshairCovers"/>, set by the
    /// aim helper of the player with the mouse). Created at startup and kept across scene reloads.
    /// </summary>
    /// <remarks>
    /// It watches the devices themselves rather than the action map: this is about which device the person last
    /// touched, not about any game action, and the pad's movement and menu navigation must count too.
    /// </remarks>
    public class CursorVisibility : MonoBehaviour
    {
        /// <summary>A stick has to be pushed this far to count, so a resting stick's drift doesn't hide the cursor.</summary>
        const float StickThreshold = 0.35f;
        /// <summary>The mouse has to move this far (pixels in a frame) to bring the cursor back.</summary>
        const float MouseMoveThreshold = 2f;

        static CursorVisibility s_instance;

        /// <summary>The crosshair is drawn where the mouse is, so the system cursor stays hidden (set every frame).</summary>
        public static bool CrosshairCovers { get; set; }
        /// <summary>A gamepad was used more recently than the mouse.</summary>
        public static bool PadInUse { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_instance = null;
            CrosshairCovers = false;
            PadInUse = false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            if (s_instance == null)
            {
                var go = new GameObject("Cursor Visibility");
                DontDestroyOnLoad(go);
                s_instance = go.AddComponent<CursorVisibility>();
            }
        }

        void OnDestroy()
        {
            if (s_instance == this)
            {
                s_instance = null;
                Cursor.visible = true;
            }
        }

        void Update()
        {
            if (MouseUsed())
            {
                PadInUse = false;
            }
            else if (PadUsed())
            {
                PadInUse = true;
            }
            bool visible = !PadInUse && !CrosshairCovers;
            if (Cursor.visible != visible)
            {
                Cursor.visible = visible;
            }
        }

        static bool MouseUsed()
        {
            var mouse = Mouse.current;
            if (mouse == null)
            {
                return false;
            }
            return mouse.delta.ReadValue().sqrMagnitude > MouseMoveThreshold * MouseMoveThreshold
                || mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame
                || mouse.middleButton.wasPressedThisFrame || mouse.scroll.ReadValue().sqrMagnitude > 0f;
        }

        static bool PadUsed()
        {
            foreach (var pad in Gamepad.all)
            {
                if (pad.leftStick.ReadValue().sqrMagnitude > StickThreshold * StickThreshold
                    || pad.rightStick.ReadValue().sqrMagnitude > StickThreshold * StickThreshold
                    || pad.dpad.ReadValue().sqrMagnitude > 0f)
                {
                    return true;
                }
                foreach (var control in pad.allControls)
                {
                    if (control is ButtonControl button && !control.synthetic && button.wasPressedThisFrame)
                    {
                        return true;
                    }
                }
            }
            return false;
        }
    }
}
