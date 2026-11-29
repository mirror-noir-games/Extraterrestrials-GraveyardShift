using UnityEngine;

namespace GraveyardShift.Marines
{
    /// <summary>
    /// Drives the controlled marine from the player's input. The stick aims where it points (no aim assist since
    /// 2026-11-18; the user turned it off for now).
    /// </summary>
    public class PlayerMarineInput : MonoBehaviour
    {
        [SerializeField] GameInput _input;
        [SerializeField] Marine _marine;
        [SerializeField] Camera _camera;

        [Header("Gamepad grenade throw")]
        [Tooltip("Where the grenade will land while LT is held (gamepad only).")]
        [SerializeField] SpriteRenderer _grenadeMarker;
        [Tooltip("The shortest throw, right after LT is pressed.")]
        [SerializeField] float _grenadeMinDistance = 3f;
        [Tooltip("Seconds of holding LT to reach the grenade's full range.")]
        [SerializeField] float _grenadeChargeSeconds = 0.9f;

        float _chargeStarted = -1f;

        public Marine Marine => _marine;

        static readonly System.Collections.Generic.List<PlayerMarineInput> s_all = new();

        /// <summary>Every player's controller in the scene (one, or two in local co-op).</summary>
        public static System.Collections.Generic.IReadOnlyList<PlayerMarineInput> All => s_all;

        void OnEnable() => s_all.Add(this);

        /// <summary>
        /// The marine the game is heard and talked from: player 1's, or in local co-op the other player's while player 1
        /// has none alive (as the camera follows them then); player 1's (maybe dead) when nobody's is alive.
        /// </summary>
        public static Marine Lead
        {
            get
            {
                Marine first = null, alive = null;
                foreach (var player in s_all)
                {
                    var marine = player != null ? player.Marine : null;
                    if (marine == null)
                    {
                        continue;
                    }
                    if (first == null || player.Index == 0)
                    {
                        first = marine;
                    }
                    if (!marine.Health.IsDead && (alive == null || player.Index == 0))
                    {
                        alive = marine;
                    }
                }
                return alive != null ? alive : first;
            }
        }

        /// <summary>Whether a person leads <paramref name="marine"/> (either player in local co-op).</summary>
        public static bool IsControlled(Marine marine)
        {
            foreach (var player in s_all)
            {
                if (player != null && player.Marine == marine)
                {
                    return true;
                }
            }
            return false;
        }

        public void SetMarine(Marine marine) => _marine = marine;

        /// <summary>This player's input (player 2's is created when they join).</summary>
        public GameInput Input => _input;

        /// <summary>0 for player 1, 1 for player 2.</summary>
        public int Index { get; private set; }

        /// <summary>Sets up a copy of player 1's controller for another player.</summary>
        public void InitPlayer(GameInput input, int index)
        {
            _input = input;
            Index = index;
            _marine = null;
        }

        /// <summary>Where the player is aiming in the world, for the camera's look-ahead.</summary>
        public Vector2 AimPoint { get; private set; }
        /// <summary>The camera this player sees the night through (the main one unless the screen is split).</summary>
        public Camera ViewCamera => _camera;

        void Update()
        {
            if (_marine == null)
            {
                return;
            }
            var night = NightController.Instance;
            bool canAct = night == null || night.MarinesCanAct;
            // The order menu holds the marine still (its keys and sticks pick orders).
            if (!canAct || _marine.Health.IsDead || UI.OrderMenu.OpenedBy == _input)
            {
                CancelCharge();
                _marine.Weapon.SetBraced(false);
                _marine.SetMove(Vector2.zero);
                return;
            }

            _marine.SetMove(_input.Move);
            if (_input.DodgePressed)
            {
                _marine.TryRoll(_input.Move);
            }
            if (_input.ShovePressed)
            {
                _marine.Shove.TryShove();
            }
            var sway = Quaternion.Euler(0f, 0f, Fatigue.SwayDegrees(Time.time));
            bool throwFlare = _input.FlarePressed;

            if (_input.LastAimDevice == GameInput.AimDevice.Pointer)
            {
                AimPoint = World.SplitScreen.ScreenToWorld(_camera, _input.PointerPosition, Index);
                _marine.SetAim(sway * (AimPoint - _marine.Position));
            }
            else
            {
                if (_input.AimStickActive)
                {
                    _marine.SetAim(sway * _input.AimStick.normalized);
                }
                AimPoint = _marine.Position + _marine.AimDirection * 4f;
            }

            // A flare goes at the pointer with the mouse, a few cells out along the aim on a gamepad.
            if (throwFlare && !_marine.IsRolling && Combat.FlarePool.TryTake())
            {
                Vector2 target = _input.LastAimDevice == GameInput.AimDevice.Pointer ? AimPoint : _marine.Position + _marine.AimDirection * 7f;
                Combat.Flare.Throw(_marine.Position, target);
            }

            // Carrying a side task's crate: hands full, no weapons.
            if (_marine.HandsFull)
            {
                CancelCharge();
                _marine.Weapon.SetBraced(false);
                return;
            }
            if (_input.SwapWeaponPressed)
            {
                _marine.SwapWeapon();
            }
            // The machine gun's brace is held; the fire line is sprayed along the aim.
            _marine.Weapon.SetBraced(_input.SpecialHeld && !_marine.IsRolling);
            if (_marine.Weapon.HasFireLine)
            {
                CancelCharge();
                if (_input.SpecialPressed)
                {
                    _marine.Weapon.TrySpecial(_marine.Position + _marine.AimDirection * _marine.Weapon.Data.fireLineLength);
                }
            }
            else if (_input.LastAimDevice == GameInput.AimDevice.Pointer)
            {
                // The mouse throws at the pointer.
                CancelCharge();
                if (_input.SpecialPressed)
                {
                    _marine.Weapon.TrySpecial(AimPoint);
                }
            }
            else
            {
                GamepadGrenade();
            }
            if (_input.FireHeld && !_marine.IsRolling)
            {
                _marine.Weapon.TryFire(_marine.AimDirection);
                // Out of ammo altogether: the trigger just clicks (the sound limits itself to a few a second).
                if (_marine.Weapon.RoundsInMagazine <= 0 && !_marine.Weapon.IsReloading && Combat.AmmoPool.Rounds <= 0)
                {
                    Sound.GameAudio.Play(Sound.GameAudio.Library?.dryFire, _marine.Position);
                }
            }
            if (_input.ReloadPressed)
            {
                _marine.Weapon.StartReload();
            }
        }

        /// <summary>
        /// On a gamepad, holding LT pushes a landing marker out along the aim, from a short throw to the grenade's full
        /// range; letting go throws it there.
        /// </summary>
        void GamepadGrenade()
        {
            var weapon = _marine.Weapon;
            if (_input.SpecialPressed && weapon.SpecialReady)
            {
                _chargeStarted = Time.time;
            }
            if (_chargeStarted < 0f)
            {
                return;
            }
            float t = Mathf.Clamp01((Time.time - _chargeStarted) / Mathf.Max(0.05f, _grenadeChargeSeconds));
            float distance = Mathf.Lerp(Mathf.Min(_grenadeMinDistance, weapon.GrenadeRange), weapon.GrenadeRange, t);
            Vector2 target = _marine.Position + _marine.AimDirection * distance;
            if (_grenadeMarker != null)
            {
                _grenadeMarker.enabled = true;
                _grenadeMarker.transform.position = target;
                float pulse = 1f + 0.12f * Mathf.Sin(Time.time * 14f);
                _grenadeMarker.transform.localScale = new Vector3(pulse, pulse, 1f);
            }
            if (_input.SpecialReleased || !_input.SpecialHeld)
            {
                weapon.TrySpecial(target);
                CancelCharge();
            }
        }

        void CancelCharge()
        {
            _chargeStarted = -1f;
            if (_grenadeMarker != null)
            {
                _grenadeMarker.enabled = false;
            }
        }

        void OnDisable()
        {
            s_all.Remove(this);
            CancelCharge();
        }
    }
}
