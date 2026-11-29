using UnityEngine;
using UnityEngine.InputSystem;

namespace GraveyardShift
{
    /// <summary>
    /// Reads the GameControls actions for the rest of the game, and tracks whether the player is aiming with the
    /// mouse or a gamepad stick (whichever was used last). Each player has one: every instance works on its own copy
    /// of the actions, limited to that player's devices in local co-op (<see cref="SetDevices"/>).
    /// </summary>
    public class GameInput : MonoBehaviour
    {
        public enum AimDevice { Pointer, Stick }

        const float StickDeadzone = 0.3f;

        [SerializeField] InputActionAsset _actions;

        InputAction _move, _aimPointer, _aimStick, _fire, _reload, _pause, _confirm, _toggleAimHelper;
        InputAction _switchNext, _switchPrevious, _swapWeapon, _special, _tabPrevious, _tabNext, _orders, _dodge, _shove, _flare, _cancel, _navigatePad;
        readonly InputAction[] _selectMarine = new InputAction[3];
        InputDevice[] _devices;

        static readonly System.Collections.Generic.List<GameInput> s_all = new();
        /// <summary>Every player's input (player 1's, and player 2's in local co-op).</summary>
        public static System.Collections.Generic.IReadOnlyList<GameInput> All => s_all;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => s_all.Clear();

        /// <summary>Whether any player pressed Esc / Start this frame.</summary>
        public static bool AnyPausePressed
        {
            get
            {
                if (Marines.CoopPlayers.JoinPressedThisFrame)
                {
                    return false;
                }
                foreach (var input in s_all)
                {
                    if (input.isActiveAndEnabled && input.PausePressed)
                    {
                        return true;
                    }
                }
                return false;
            }
        }

        /// <summary>Whether a player other than <paramref name="except"/> pressed Esc / Start this frame.</summary>
        public static bool PausePressedExcept(GameInput except)
        {
            if (Marines.CoopPlayers.JoinPressedThisFrame)
            {
                return false;
            }
            foreach (var input in s_all)
            {
                if (input != except && input.isActiveAndEnabled && input.PausePressed)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Any player pressed Esc, Start or (B) this frame: back out of a menu to the one above it (or resume from the
        /// pause menu). In local co-op either player's pad works.
        /// </summary>
        public static bool AnyBackPressed
        {
            get
            {
                if (Marines.CoopPlayers.JoinPressedThisFrame)
                {
                    return false;
                }
                foreach (var input in s_all)
                {
                    if (input.isActiveAndEnabled && (input.PausePressed || input.CancelPressed))
                    {
                        return true;
                    }
                }
                return false;
            }
        }

        /// <summary>Any player pressed Enter / Space / (A) this frame (skipping the story, the intro, the logo).</summary>
        public static bool AnyConfirmPressed => Any(input => input.ConfirmPressed);

        /// <summary>Any player pressed Esc / (B) this frame.</summary>
        public static bool AnyCancelPressed => Any(input => input.CancelPressed);

        static bool Any(System.Func<GameInput, bool> pressed)
        {
            foreach (var input in s_all)
            {
                if (input.isActiveAndEnabled && pressed(input))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Q / E (LB / RB) from any player this frame, for pages every player may flip (the day shift): +1 next,
        /// -1 previous, 0 none.
        /// </summary>
        public static int AnyTabStep
        {
            get
            {
                foreach (var input in s_all)
                {
                    if (!input.isActiveAndEnabled)
                    {
                        continue;
                    }
                    if (input.TabNextPressed)
                    {
                        return 1;
                    }
                    if (input.TabPreviousPressed)
                    {
                        return -1;
                    }
                }
                return 0;
            }
        }

        /// <summary>A second player's input: their own copy of the actions, on their devices only (a pad, or the keyboard and mouse).</summary>
        public static GameInput Create(InputActionAsset actions, InputDevice[] devices, string name)
        {
            var go = new GameObject(name);
            go.SetActive(false);
            var input = go.AddComponent<GameInput>();
            input._actions = actions;
            go.SetActive(true);
            input.SetDevices(devices);
            return input;
        }

        public InputActionAsset Actions => _actions;

        /// <summary>Limits this player to these devices (null: every device, as in single player).</summary>
        public void SetDevices(InputDevice[] devices)
        {
            _devices = devices;
            // A null array would turn into an empty list (no devices at all), not "every device": pass a null list.
            if (devices == null)
            {
                _actions.devices = null;
                return;
            }
            _actions.devices = devices;
            // Aiming follows the devices this player has: the stick without a mouse, the mouse without a pad.
            bool mouse = System.Array.Exists(devices, d => d is Mouse);
            bool pad = System.Array.Exists(devices, d => d is Gamepad);
            if (!mouse)
            {
                LastAimDevice = AimDevice.Stick;
            }
            else if (!pad)
            {
                LastAimDevice = AimDevice.Pointer;
            }
        }

        /// <summary>
        /// This player's gamepad for rumble: their own pad in co-op, otherwise the current pad while they play with one
        /// (null on keyboard and mouse).
        /// </summary>
        public Gamepad Gamepad
        {
            get
            {
                if (_devices != null)
                {
                    foreach (var device in _devices)
                    {
                        if (device is Gamepad pad)
                        {
                            return pad;
                        }
                    }
                    return null;
                }
                return LastAimDevice == AimDevice.Stick ? Gamepad.current : null;
            }
        }

        /// <summary>This player has the mouse (they decide whether the system cursor shows).</summary>
        public bool UsesMouse => Uses(Mouse.current);

        bool Uses(InputDevice device) => device != null && (_devices == null || System.Array.IndexOf(_devices, device) >= 0);

        public AimDevice LastAimDevice { get; private set; } = AimDevice.Pointer;
        public Vector2 Move => _move.ReadValue<Vector2>();
        public Vector2 PointerPosition => _aimPointer.ReadValue<Vector2>();
        public Vector2 AimStick => _aimStick.ReadValue<Vector2>();
        public bool AimStickActive => AimStick.sqrMagnitude > StickDeadzone * StickDeadzone;
        public bool FireHeld => _fire.IsPressed();
        public bool ReloadPressed => _reload.WasPressedThisFrame();
        public bool PausePressed => _pause.WasPressedThisFrame();
        public bool ConfirmPressed => _confirm.WasPressedThisFrame();
        public bool ToggleAimHelperPressed => _toggleAimHelper.WasPressedThisFrame();
        public bool ToggleAimHelperReleased => _toggleAimHelper.WasReleasedThisFrame();
        public bool SwitchNextPressed => _switchNext.WasPressedThisFrame();
        public bool SwapWeaponPressed => _swapWeapon.WasPressedThisFrame();
        public bool SpecialPressed => _special.WasPressedThisFrame();
        public bool SpecialHeld => _special.IsPressed();
        /// <summary>C / D-pad up: the squad order menu.</summary>
        public bool OrdersPressed => _orders.WasPressedThisFrame();
        /// <summary>Space / A: the dive roll.</summary>
        public bool DodgePressed => _dodge.WasPressedThisFrame();
        /// <summary>F / R3: the rifle-butt shove.</summary>
        public bool ShovePressed => _shove.WasPressedThisFrame();
        /// <summary>Throw a flare (Flare).</summary>
        public bool FlarePressed => _flare.WasPressedThisFrame();
        public bool CancelPressed => _cancel.WasPressedThisFrame();
        /// <summary>The gamepad's D-pad, for moving around menus.</summary>
        public Vector2 NavigatePad => _navigatePad.ReadValue<Vector2>();
        public bool SpecialReleased => _special.WasReleasedThisFrame();
        public bool SwitchPreviousPressed => _switchPrevious.WasPressedThisFrame();
        /// <summary>Q / LB: the previous page of the day shift.</summary>
        public bool TabPreviousPressed => _tabPrevious.WasPressedThisFrame();
        /// <summary>E / RB: the next page of the day shift.</summary>
        public bool TabNextPressed => _tabNext.WasPressedThisFrame();

        /// <summary>The squad slot (0-2) whose select key was pressed this frame, or -1.</summary>
        public int SelectedMarineSlot
        {
            get
            {
                for (int i = 0; i < _selectMarine.Length; i++)
                {
                    if (_selectMarine[i].WasPressedThisFrame())
                    {
                        return i;
                    }
                }
                return -1;
            }
        }

        void Awake()
        {
            // A private copy, so each player's device limits don't affect the others, with the player's own bindings.
            _actions = Instantiate(_actions);
            InputBindings.Apply(_actions);
            InputBindings.Changed += ReapplyBindings;
            var player = _actions.FindActionMap("Player", true);
            _move = player.FindAction("Move", true);
            _aimPointer = player.FindAction("AimPointer", true);
            _aimStick = player.FindAction("AimStick", true);
            _fire = player.FindAction("Fire", true);
            _reload = player.FindAction("Reload", true);
            _pause = player.FindAction("Pause", true);
            _toggleAimHelper = player.FindAction("ToggleAimHelper", true);
            _switchNext = player.FindAction("SwitchNext", true);
            _swapWeapon = player.FindAction("SwapWeapon", true);
            _special = player.FindAction("Special", true);
            _switchPrevious = player.FindAction("SwitchPrevious", true);
            for (int i = 0; i < _selectMarine.Length; i++)
            {
                _selectMarine[i] = player.FindAction($"SelectMarine{i + 1}", true);
            }
            var ui = _actions.FindActionMap("UI", true);
            _confirm = ui.FindAction("Confirm", true);
            _tabPrevious = ui.FindAction("TabPrevious", true);
            _tabNext = ui.FindAction("TabNext", true);
            _cancel = ui.FindAction("Cancel", true);
            _navigatePad = ui.FindAction("NavigatePad", true);
            _orders = player.FindAction("Orders", true);
            _dodge = player.FindAction("Dodge", true);
            _shove = player.FindAction("Shove", true);
            _flare = player.FindAction("Flare", true);
            if (Gamepad.current != null && Mouse.current == null)
            {
                LastAimDevice = AimDevice.Stick;
            }
        }

        void OnEnable()
        {
            _actions.Enable();
            s_all.Add(this);
        }

        void OnDisable()
        {
            _actions.Disable();
            s_all.Remove(this);
        }

        void ReapplyBindings() => InputBindings.Apply(_actions);

        /// <summary>
        /// What to press for a Player action on the device this player is using ("F" or "R3"), for on-screen hints.
        /// </summary>
        public string Prompt(string action) => Prompt(action, LastAimDevice == AimDevice.Stick);

        /// <summary>What to press for an action (Player or UI map) on the gamepad or on the keyboard and mouse.</summary>
        public string Prompt(string action, bool gamepad)
        {
            var found = _actions.FindAction(action);
            if (found == null)
            {
                return "";
            }
            string text = InputBindings.Display(found, gamepad ? InputBindings.GamepadGroup : InputBindings.KeyboardGroup);
            return text.ToUpperInvariant();
        }

        void OnDestroy()
        {
            InputBindings.Changed -= ReapplyBindings;
            if (_actions != null)
            {
                Destroy(_actions);
            }
        }

        void Update()
        {
            if (AimStickActive)
            {
                LastAimDevice = AimDevice.Stick;
            }
            else if (Uses(Mouse.current) && (Mouse.current.delta.ReadValue().sqrMagnitude > 4f || Mouse.current.leftButton.wasPressedThisFrame))
            {
                LastAimDevice = AimDevice.Pointer;
            }
        }
    }
}
