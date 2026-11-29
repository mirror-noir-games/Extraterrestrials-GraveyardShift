using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GraveyardShift.Marines
{
    /// <summary>
    /// Local co-op: a second player joins on the day shift or during a night (not on the title), and gets their own
    /// input, controller, aim helper and a free marine. Three setups, with one keyboard and mouse and up to two pads:
    /// player 1 on the keyboard and mouse and player 2 on a pad (Start on a pad player 1 isn't using), both on pads
    /// (the same), or player 1 on a pad and player 2 on the keyboard and mouse (J, only once player 1 has played with a
    /// pad). Player 1 keeps every device player 2 doesn't take. Who is player 2 is kept across the nightly scene
    /// reloads; they leave by holding Back (View) on their pad or J on the keyboard for 2 s, from the pause menu, or by
    /// unplugging their device.
    /// </summary>
    public class CoopPlayers : MonoBehaviour
    {
        [SerializeField] Squad _squad;
        [SerializeField] PlayerMarineInput _player1;
        [SerializeField] GameInput _input1;
        [SerializeField] AimHelper _aimHelper1;
        [Tooltip("Seconds player 2 holds Back (View) to leave.")]
        [SerializeField] float _leaveHoldSeconds = 2f;

        UI.DayScreen _day;
        float _leaveHeld;

        static Gamepad s_player2Pad, s_player1Pad;
        static bool s_player1UsedKeyboard;
        /// <summary>Player 2 is on the keyboard and mouse (player 1 on a pad).</summary>
        static bool s_player2Keyboard;
        /// <summary>The leave button has been let go since joining (the J that joined isn't a hold to leave).</summary>
        bool _leaveArmed;

        public static CoopPlayers Instance { get; private set; }
        /// <summary>Whether a second player is in.</summary>
        public static bool IsCoop => s_player2Pad != null || s_player2Keyboard;

        /// <summary>Player 2 could join on the keyboard now: player 1 has played with a pad (for the hints).</summary>
        public static bool KeyboardJoinOpen => !IsCoop && s_player1Pad != null && s_player1Pad.added && Keyboard.current != null;

        /// <summary>How player 2 joins, for the hints.</summary>
        public static string JoinHint => KeyboardJoinOpen ? "P2: PRESS START OR J TO JOIN" : "P2: PRESS START ON A PAD TO JOIN";

        /// <summary>How player 2 leaves, for the hints.</summary>
        public static string LeaveHint => s_player2Keyboard ? "P2: HOLD J TO LEAVE" : "P2: HOLD BACK TO LEAVE";
        /// <summary>Raised when player 2 joins (true) or leaves (false), for the HUD and the spawners.</summary>
        public static event System.Action<bool> Changed;

        public PlayerMarineInput Player2 { get; private set; }
        AimHelper _aimHelper2;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_player2Pad = s_player1Pad = null;
            s_player1UsedKeyboard = s_player2Keyboard = false;
            Changed = null;
        }

        void Awake() => Instance = this;

        void OnEnable() => InputSystem.onDeviceChange += OnDeviceChange;

        void OnDisable() => InputSystem.onDeviceChange -= OnDeviceChange;

        void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        void Start()
        {
            _day = FindAnyObjectByType<UI.DayScreen>(FindObjectsInactive.Include);
            // Player 2 stays in from the last night (the scene reloads after every night).
            if ((s_player2Pad != null && s_player2Pad.added) || (s_player2Keyboard && Keyboard.current != null))
            {
                CreatePlayer2();
            }
            else
            {
                s_player2Pad = null;
                s_player2Keyboard = false;
            }
        }

        /// <summary>Joining is open on the day shift and during a night (not on the title or in the pause menu).</summary>
        static bool JoinOpen
        {
            get
            {
                if (Instance == null || Time.timeScale <= 0f)
                {
                    return false;
                }
                var night = NightController.Instance;
                bool nightOn = night != null && night.Current is NightController.State.Intro or NightController.State.Playing;
                return nightOn || (Instance._day != null && Instance._day.IsOpen);
            }
        }

        void Update()
        {
            if (IsCoop)
            {
                // Holding Back (View), or J on the keyboard, leaves (once it was let go after joining).
                bool held = s_player2Keyboard ? Keyboard.current != null && Keyboard.current.jKey.isPressed
                    : s_player2Pad != null && s_player2Pad.selectButton.isPressed;
                _leaveArmed |= !held;
                _leaveHeld = held && _leaveArmed ? _leaveHeld + Time.unscaledDeltaTime : 0f;
                if (_leaveHeld >= _leaveHoldSeconds)
                {
                    _leaveHeld = 0f;
                    Leave();
                }
                return;
            }
            // The join is checked before player 1's devices are tracked, so the J that joins isn't taken as player 1
            // going back to the keyboard.
            var joining = JoiningPad();
            if (joining != null)
            {
                Join(joining);
                return;
            }
            if (KeyboardJoinPressed())
            {
                JoinOnKeyboard();
                return;
            }
            TrackPlayer1();
        }

        /// <summary>
        /// A pad whose Start was pressed this frame to join: one player 1 isn't using. With no pad of player 1's yet,
        /// only once player 1 has shown they're on the keyboard, so a lone pad's first Start pauses instead.
        /// </summary>
        static Gamepad JoiningPad()
        {
            if (IsCoop || !JoinOpen)
            {
                return null;
            }
            foreach (var pad in Gamepad.all)
            {
                if (pad.startButton.wasPressedThisFrame && pad != s_player1Pad && (s_player1Pad != null || s_player1UsedKeyboard))
                {
                    return pad;
                }
            }
            return null;
        }

        /// <summary>J on the keyboard this frame, with player 1 on a pad.</summary>
        static bool KeyboardJoinPressed() => JoinOpen && KeyboardJoinOpen && Keyboard.current.jKey.wasPressedThisFrame;

        /// <summary>This frame's Start is player 2 joining, not a pause.</summary>
        public static bool JoinPressedThisFrame => s_joinedFrame == Time.frameCount || JoiningPad() != null;

        static int s_joinedFrame = -1;

        /// <summary>Remembers which pad (if any) player 1 plays with: the last one with anything but Start pressed.</summary>
        static void TrackPlayer1()
        {
            if ((Keyboard.current != null && Keyboard.current.anyKey.wasPressedThisFrame)
                || (Mouse.current != null && (Mouse.current.leftButton.wasPressedThisFrame || Mouse.current.delta.ReadValue().sqrMagnitude > 4f)))
            {
                s_player1UsedKeyboard = true;
            }
            foreach (var pad in Gamepad.all)
            {
                if (Active(pad))
                {
                    s_player1Pad = pad;
                }
            }
        }

        static bool Active(Gamepad pad) =>
            pad.leftStick.ReadValue().sqrMagnitude > 0.25f || pad.rightStick.ReadValue().sqrMagnitude > 0.25f
            || pad.dpad.ReadValue().sqrMagnitude > 0.25f || pad.leftTrigger.isPressed || pad.rightTrigger.isPressed
            || pad.buttonSouth.isPressed || pad.buttonEast.isPressed || pad.buttonWest.isPressed || pad.buttonNorth.isPressed
            || pad.leftShoulder.isPressed || pad.rightShoulder.isPressed;

        void Join(Gamepad pad)
        {
            s_joinedFrame = Time.frameCount;
            s_player2Pad = pad;
            UI.OrderMenu.CloseIfOpen();   // its slow motion is for one player only
            CreatePlayer2();
            Changed?.Invoke(true);
        }

        void JoinOnKeyboard()
        {
            s_joinedFrame = Time.frameCount;
            s_player2Keyboard = true;
            UI.OrderMenu.CloseIfOpen();   // its slow motion is for one player only
            CreatePlayer2();
            Changed?.Invoke(true);
        }

        /// <summary>Player 2's devices: their pad, or every keyboard and mouse.</summary>
        static InputDevice[] Player2Devices => s_player2Keyboard
            ? InputSystem.devices.Where(d => d is Keyboard || d is Mouse).ToArray()
            : new InputDevice[] { s_player2Pad };

        static bool IsPlayer2Device(InputDevice device) => s_player2Keyboard ? device is Keyboard || device is Mouse : device == s_player2Pad;

        /// <summary>Player 2 leaves (pause menu, or their pad was unplugged).</summary>
        public void Leave()
        {
            if (!IsCoop)
            {
                return;
            }
            s_player2Pad = null;
            s_player2Keyboard = false;
            if (Player2 != null)
            {
                _squad.RemovePlayer(Player2);
                Destroy(Player2.Input.gameObject);
                Destroy(Player2.gameObject);
                Player2 = null;
            }
            if (_aimHelper2 != null)
            {
                Destroy(_aimHelper2.gameObject);
            }
            _input1.SetDevices(null);
            Changed?.Invoke(false);
        }

        void CreatePlayer2()
        {
            _leaveArmed = false;
            _leaveHeld = 0f;
            var input = GameInput.Create(_input1.Actions, Player2Devices, "Player 2 Input");
            Player2 = Instantiate(_player1, _player1.transform.parent);
            Player2.name = "Player 2";
            Player2.InitPlayer(input, 1);
            _squad.AddPlayer(Player2);
            if (_aimHelper1 != null)
            {
                _aimHelper2 = Instantiate(_aimHelper1, _aimHelper1.transform.parent);
                _aimHelper2.name = "Aim Helper 2";
                _aimHelper2.SetPlayer(Player2, input);
            }
            UpdatePlayer1Devices();
        }

        /// <summary>Player 1 gets every device player 2 doesn't have.</summary>
        void UpdatePlayer1Devices()
        {
            if (IsCoop)
            {
                _input1.SetDevices(InputSystem.devices.Where(d => !IsPlayer2Device(d)).ToArray());
                if (s_player2Keyboard && Player2 != null)
                {
                    Player2.Input.SetDevices(Player2Devices);
                }
            }
        }

        void OnDeviceChange(InputDevice device, InputDeviceChange change)
        {
            bool gone = change == InputDeviceChange.Removed || change == InputDeviceChange.Disconnected;
            if (gone && ((s_player2Pad != null && device == s_player2Pad) || (s_player2Keyboard && device is Keyboard && Keyboard.current == null)))
            {
                Leave();
            }
            else if (change == InputDeviceChange.Added || change == InputDeviceChange.Reconnected)
            {
                UpdatePlayer1Devices();
            }
        }
    }
}
