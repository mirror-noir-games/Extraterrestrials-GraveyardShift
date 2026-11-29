using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace GraveyardShift.UI
{
    /// <summary>
    /// Keeps the menus usable without a mouse: a click on empty space no longer clears the selection, and when the
    /// selection is lost anyway (a menu closed under it, a pause during a transition), the first arrow, stick or
    /// confirm press selects again: the last thing selected if it's still there, otherwise the topmost menu's top
    /// button. Not while a night is being played (the stick moves the marine then). Created at startup.
    /// </summary>
    public class SelectionKeeper : MonoBehaviour
    {
        static SelectionKeeper s_instance;

        GameObject _last;
        InputSystemUIInputModule _module;
        bool _wasMoving;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Create()
        {
            if (s_instance != null)
            {
                return;
            }
            var go = new GameObject("SelectionKeeper");
            DontDestroyOnLoad(go);
            s_instance = go.AddComponent<SelectionKeeper>();
        }

        void Update()
        {
            var events = EventSystem.current;
            if (events == null)
            {
                return;
            }
            var module = events.currentInputModule as InputSystemUIInputModule;
            if (module != _module)
            {
                _module = module;
                if (module != null)
                {
                    module.deselectOnBackgroundClick = false;
                }
            }

            bool moving = module != null && module.move != null && module.move.action != null
                && module.move.action.ReadValue<Vector2>().sqrMagnitude > 0.25f;
            bool navigated = moving && !_wasMoving
                || module != null && module.submit != null && module.submit.action != null && module.submit.action.WasPressedThisFrame();
            _wasMoving = moving;

            var selected = events.currentSelectedGameObject;
            if (Usable(selected))
            {
                _last = selected;
                return;
            }
            if (!navigated || InPlay())
            {
                return;
            }
            var pick = Usable(_last) ? _last : TopSelectable();
            if (pick != null)
            {
                events.SetSelectedGameObject(pick);
                _last = pick;
            }
        }

        /// <summary>A night being played: no menu is up, and the stick and keys steer the marine.</summary>
        static bool InPlay()
        {
            var night = NightController.Instance;
            return night != null && Time.timeScale > 0f
                && night.Current is NightController.State.Playing or NightController.State.Intro
                && !(GuidedTour.Current != null && GuidedTour.Current.isActiveAndEnabled);
        }

        static bool Usable(GameObject go)
        {
            if (go == null || !go.activeInHierarchy)
            {
                return false;
            }
            var selectable = go.GetComponent<Selectable>();
            return selectable == null || selectable.IsInteractable();
        }

        /// <summary>The top button of the frontmost canvas (the highest sorting order, then the highest on screen).</summary>
        static GameObject TopSelectable()
        {
            Selectable best = null;
            int bestOrder = int.MinValue;
            float bestY = float.MinValue, bestX = float.MaxValue;
            foreach (var selectable in Selectable.allSelectablesArray)
            {
                if (selectable == null || !selectable.IsInteractable() || !selectable.isActiveAndEnabled
                    || selectable.navigation.mode == Navigation.Mode.None)
                {
                    continue;
                }
                var canvas = selectable.GetComponentInParent<Canvas>();
                int order = canvas != null ? canvas.rootCanvas.sortingOrder : 0;
                Vector3 at = selectable.transform.position;
                if (order > bestOrder || order == bestOrder && (at.y > bestY + 0.5f || Mathf.Abs(at.y - bestY) <= 0.5f && at.x < bestX))
                {
                    best = selectable;
                    bestOrder = order;
                    bestY = at.y;
                    bestX = at.x;
                }
            }
            return best != null ? best.gameObject : null;
        }
    }
}
