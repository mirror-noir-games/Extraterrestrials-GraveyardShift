using System;
using System.Collections.Generic;
using GraveyardShift.Combat;
using UnityEngine;

namespace GraveyardShift.Marines
{
    /// <summary>
    /// A marine's body: moves, aims and carries a weapon. Something else decides what it does: the player's input
    /// now, and the squad AI later.
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D), typeof(Health))]
    public class Marine : MonoBehaviour
    {
        static readonly List<Marine> s_alive = new();

        /// <summary>Marines that are alive, for aliens choosing a target.</summary>
        public static IReadOnlyList<Marine> Alive => s_alive;
        public static event Action<Marine> AnyDied;

        [SerializeField] float _moveSpeed = 5.5f;
        [Tooltip("Degrees per second an AI-run marine turns. The player's marine turns instantly with the aim.")]
        [SerializeField] float _turnSpeed = 540f;
        [SerializeField] Transform _body;
        [SerializeField] Weapon _weapon;
        [SerializeField] SpriteRenderer _sprite;

        [Header("Death")]
        [Tooltip("The pool of blood that spreads under a fallen marine.")]
        [SerializeField] Sprite _bloodPool;
        [SerializeField] float _deathFps = 12f;

        [Header("Dive roll")]
        [Tooltip("How far a dive roll carries the marine, in cells.")]
        [SerializeField] float _rollDistance = 3f;
        [SerializeField] float _rollSeconds = 0.4f;
        [Tooltip("Seconds from the start of one roll to the next.")]
        [SerializeField] float _rollCooldown = 1.5f;
        [Tooltip("Part of the roll (from its start) during which hits don't land.")]
        [SerializeField, Range(0f, 1f)] float _rollInvulnerable = 0.85f;

        /// <summary>The marine's current look.</summary>
        public Sprite Sprite => _sprite.sprite;

        /// <summary>The marine's portrait for the squad card (null: the card's own).</summary>
        public Sprite Portrait { get; set; }

        /// <summary>Strength and flaw (either may be null) and what they multiply.</summary>
        public TraitList.Trait Strength { get; private set; }
        public TraitList.Trait Flaw { get; private set; }
        public float MoveScale { get; private set; } = 1f;
        /// <summary>Carrying something (a side task's supply crate): no shooting, and slower.</summary>
        public bool HandsFull { get; set; }
        const float HandsFullSpeed = 0.7f;
        public float AimErrorScale { get; private set; } = 1f;
        public float SightScale { get; private set; } = 1f;

        /// <summary>Applies the marine's traits to movement and their weapon (call after SetLoadout).</summary>
        public void SetTraits(TraitList.Trait strength, TraitList.Trait flaw)
        {
            Strength = strength;
            Flaw = flaw;
            float Product(System.Func<TraitList.Trait, float> value) => (strength != null ? value(strength) : 1f) * (flaw != null ? value(flaw) : 1f);
            MoveScale = Product(t => t.moveSpeed);
            AimErrorScale = Product(t => t.aimError);
            SightScale = Product(t => t.sight);
            _weapon.TraitReloadScale = Product(t => t.reload);
            _weapon.SpreadScale = Product(t => t.spread);
            _weapon.AmmoScale = Product(t => t.ammo);
        }

        /// <summary>Service stripes (veterancy, 0-3), for the HUD's chevrons.</summary>
        public int Stripes { get; private set; }

        /// <summary>Veterancy: faster reloads per stripe (after SetTraits, which sets the trait's reload).</summary>
        public void SetStripes(int stripes, float reloadPerStripe)
        {
            Stripes = stripes;
            _weapon.TraitReloadScale /= 1f + stripes * reloadPerStripe;
        }

        public bool PanicsAlone => (Strength != null && Strength.panicsAlone) || (Flaw != null && Flaw.panicsAlone);

        Rigidbody2D _rb;
        Vector2 _move;
        bool _dead;
        readonly WeaponData[] _loadout = new WeaponData[2];
        readonly int[] _tiers = new int[2];
        readonly int[] _rounds = { -1, -1 };
        int _slot;
        float _lastHealth;
        float _rollStarted = float.NegativeInfinity;
        Sprite[] _rollFrames;
        Sprite _restSprite;
        Sprite[] _deathFrames;
        float _diedAt;
        Transform _blood;
        Vector2 _rollDirection;

        public Health Health { get; private set; }
        /// <summary>The rifle-butt shove.</summary>
        public Shove Shove { get; private set; }
        public Weapon Weapon => _weapon;
        public Vector2 AimDirection { get; private set; } = Vector2.right;
        /// <summary>Where the marine is actually looking (its body), which lags behind the aim for AI marines.</summary>
        public Vector2 Facing => _body.right;
        public string DisplayName { get; private set; } = "Marine";
        /// <summary>True while the player controls this marine; otherwise its AI does.</summary>
        public bool IsControlled { get; private set; }
        public float LastDamagedAt { get; private set; } = float.NegativeInfinity;
        public Vector2 Position => _rb.position;
        /// <summary>Radius of the marine's collider, so attackers can measure from its edge.</summary>
        public float Radius { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_alive.Clear();
            AnyDied = null;
            Rolled = null;
        }

        void Awake()
        {
            _rb = GetComponent<Rigidbody2D>();
            Health = GetComponent<Health>();
            Health.Died += OnDied;
            Health.Changed += OnHealthChanged;
            Radius = GetComponent<CircleCollider2D>().radius;
            _lastHealth = Health.Max;
            FlashlightFlicker.AddTo(this);
            _weapon.Fired += () => Feedback.Fired(this, _weapon.Data);
            Shove = GetComponent<Shove>();
            if (Shove == null)
            {
                Shove = gameObject.AddComponent<Shove>();
            }
        }

        void OnEnable()
        {
            // Health may not have run Awake yet, so track death here instead of asking it.
            if (!_dead)
            {
                s_alive.Add(this);
            }
        }

        void OnDisable() => s_alive.Remove(this);

        /// <summary>The weapon not in hand, or null with a one-weapon loadout.</summary>
        public WeaponData OtherWeapon => _loadout[1 - _slot];
        /// <summary>Rounds in the other weapon's magazine (a weapon not used yet counts as full).</summary>
        public int OtherRounds => OtherWeapon == null ? 0 : _rounds[1 - _slot] < 0 ? int.MaxValue : _rounds[1 - _slot];

        /// <summary>Two weapon slots; the second may be null. Starts with the first in hand.</summary>
        public void SetLoadout(WeaponData primary, int primaryTier, WeaponData secondary, int secondaryTier)
        {
            _loadout[0] = primary;
            _tiers[0] = primaryTier;
            _loadout[1] = secondary;
            _tiers[1] = secondaryTier;
            _rounds[0] = _rounds[1] = -1;
            _slot = 0;
            _weapon.Equip(primary, primaryTier, -1);
        }

        /// <summary>Switches to the other slot, keeping each weapon's magazine.</summary>
        public void SwapWeapon()
        {
            if (OtherWeapon == null || _dead)
            {
                return;
            }
            _rounds[_slot] = _weapon.RoundsInMagazine;
            _slot = 1 - _slot;
            Sound.GameAudio.Play(Sound.GameAudio.Library?.weaponSwap, Position);
            _weapon.Equip(_loadout[_slot], _tiers[_slot], _rounds[_slot]);
        }

        /// <summary>Names the marine and gives them their look: their own sprite, or a tint of the shared one.</summary>
        public void SetIdentity(string displayName, Color tint, Sprite look = null)
        {
            DisplayName = displayName;
            name = displayName;
            if (look != null)
            {
                _sprite.sprite = look;
                _sprite.color = Color.white;
            }
            else
            {
                _sprite.color = tint;
            }
        }

        /// <summary>Which player controls this marine (0 = player 1, 1 = player 2), or -1 for the AI.</summary>
        public int ControlledBy { get; private set; } = -1;

        public void SetControlled(bool controlled, int player = 0)
        {
            IsControlled = controlled;
            ControlledBy = controlled ? player : -1;
        }

        float _nextHurtSound;

        void OnHealthChanged(Health health)
        {
            if (health.Current < _lastHealth)
            {
                LastDamagedAt = Time.time;
                if (_lastHealth - health.Current >= 1f)
                {
                    Feedback.Hurt(this, _lastHealth - health.Current);
                }
                // A grunt, not for every scratch: at most every 1.2 s, and not as they die (that has its own sound).
                if (!health.IsDead && Time.time >= _nextHurtSound && _lastHealth - health.Current >= 3f)
                {
                    _nextHurtSound = Time.time + 1.2f;
                    Sound.GameAudio.Play(Sound.GameAudio.Library?.marineHurt, Position);
                }
            }
            _lastHealth = health.Current;
        }

        public void SetMove(Vector2 move) => _move = Vector2.ClampMagnitude(move, 1f);

        /// <summary>The marine's own dive-roll frames (drawn facing right, like the body); without them the sprite spins.</summary>
        public void SetRollFrames(Sprite[] frames) => _rollFrames = frames != null && frames.Length > 0 ? frames : null;

        /// <summary>The marine's own death frames (falling, then lying still on the last one); without them the body just stays.</summary>
        public void SetDeathFrames(Sprite[] frames) => _deathFrames = frames != null && frames.Length > 0 ? frames : null;

        /// <summary>True during a dive roll: the marine can't fire or steer, and hits don't land for most of it.</summary>
        public bool IsRolling => Time.time - _rollStarted < _rollSeconds;
        public bool RollReady => Time.time - _rollStarted >= _rollCooldown;

        /// <summary>Raised when a marine starts a dive roll (sound, radio).</summary>
        public static event Action<Marine> Rolled;

        /// <summary>
        /// Dives and rolls in the direction it's moving (or, standing still, where it's aiming): fast, through aliens,
        /// and untouchable for most of the roll.
        /// </summary>
        public bool TryRoll(Vector2 direction)
        {
            if (_dead || !RollReady)
            {
                return false;
            }
            if (direction.sqrMagnitude < 0.04f)
            {
                direction = AimDirection;
            }
            _rollDirection = direction.normalized;
            _rollStarted = Time.time;
            Health.Invulnerable = true;
            // Through the aliens and over small props, not into them; walls and the fence still stop it.
            _rb.excludeLayers = GameLayers.AlienMask | GameLayers.PropsMask;
            Sound.GameAudio.Play(Sound.GameAudio.Library?.roll, _rb.position);
            Rolled?.Invoke(this);
            return true;
        }

        void Update()
        {
            if (_dead)
            {
                UpdateDeath();
                return;
            }
            if (float.IsNegativeInfinity(_rollStarted))
            {
                return;
            }
            float t = (Time.time - _rollStarted) / _rollSeconds;
            Health.Invulnerable = !_dead && t < _rollInvulnerable;
            if (t >= 1f)
            {
                // Landed on a crate (a 2x2 stack is nearly a whole roll long): stay free of props until clear of it,
                // so the marine walks off instead of being shoved back out the way they came.
                int exclude = Physics2D.OverlapCircle(_rb.position, Radius * 0.9f, GameLayers.PropsMask) != null ? GameLayers.PropsMask : 0;
                if (_rb.excludeLayers != exclude)
                {
                    _rb.excludeLayers = exclude;
                }
                _sprite.transform.localRotation = Quaternion.identity;
                if (_restSprite != null)
                {
                    _sprite.sprite = _restSprite;
                    _restSprite = null;
                    _weapon.HeldVisible = true;
                }
                // Braced behind the machine gun: hunkered down a little.
                float brace = _weapon.Braced && !_dead ? 0.9f : 1f;
                _sprite.transform.localScale = new Vector3(brace, brace, 1f);
                return;
            }
            if (_rollFrames != null)
            {
                // The roll animation, played once over the roll.
                _restSprite ??= _sprite.sprite;
                _weapon.HeldVisible = false;   // the roll frames have a rifle drawn in
                _sprite.sprite = _rollFrames[Mathf.Min(_rollFrames.Length - 1, (int)(t * _rollFrames.Length))];
                return;
            }
            // Without roll frames, a tumble seen from above: one full turn, crouched small in the middle of it.
            _sprite.transform.localRotation = Quaternion.Euler(0f, 0f, -360f * t);
            float crouch = 1f - 0.25f * Mathf.Sin(t * Mathf.PI);
            _sprite.transform.localScale = new Vector3(crouch, crouch, 1f);
        }

        public void SetAim(Vector2 direction)
        {
            if (direction.sqrMagnitude > 0.0001f)
            {
                AimDirection = direction.normalized;
            }
        }

        void FixedUpdate()
        {
            if (IsRolling && !Health.IsDead)
            {
                // Fast at the start of the dive, slowing as the roll ends.
                float t = (Time.time - _rollStarted) / _rollSeconds;
                _rb.linearVelocity = _rollDirection * (_rollDistance / _rollSeconds) * 2f * (1f - t);
                return;
            }
            float handling = _weapon.Braced ? 0f : _weapon.RecentlyFired ? _weapon.Data.moveSpeedWhileFiring : 1f;
            _rb.linearVelocity = Health.IsDead ? Vector2.zero : _move * _moveSpeed * MoveScale * handling * (HandsFull ? HandsFullSpeed : 1f);
        }

        void LateUpdate()
        {
            if (_dead)
            {
                return;   // lies where they fell
            }
            // A dive roll doesn't turn the marine: they keep facing where they aim, whichever way they roll.
            if (IsControlled)
            {
                _body.right = AimDirection;
                return;
            }
            // Turn like a person would, not in a snap.
            float target = Mathf.Atan2(AimDirection.y, AimDirection.x) * Mathf.Rad2Deg;
            float angle = Mathf.MoveTowardsAngle(_body.eulerAngles.z, target, _turnSpeed * Time.deltaTime);
            _body.rotation = Quaternion.Euler(0f, 0f, angle);
        }

        void OnDied(Health _)
        {
            _dead = true;
            Health.Invulnerable = false;
            _rb.excludeLayers = 0;
            s_alive.Remove(this);
            _move = Vector2.zero;
            _rb.linearVelocity = Vector2.zero;
            _rb.simulated = false;
            _diedAt = Time.time;
            // The sprite back to its normal pose (a roll may have been under way), the flashlight off.
            _sprite.transform.localRotation = Quaternion.identity;
            _sprite.transform.localScale = Vector3.one;
            if (_restSprite != null)
            {
                _sprite.sprite = _restSprite;
                _restSprite = null;
            }
            if (_deathFrames != null)
            {
                _weapon.HeldVisible = false;   // the death frames have a rifle drawn in
            }
            foreach (var light in GetComponentsInChildren<UnityEngine.Rendering.Universal.Light2D>())
            {
                light.enabled = false;
            }
            if (_deathFrames == null)
            {
                _body.localScale = new Vector3(0.8f, 0.8f, 1f);
                _sprite.color *= new Color(0.75f, 0.75f, 0.75f, 1f);
            }
            if (_bloodPool != null)
            {
                // Under the body, spreading over the first seconds.
                var pool = new GameObject("Blood").AddComponent<SpriteRenderer>();
                pool.sprite = _bloodPool;
                pool.sortingLayerID = _sprite.sortingLayerID;
                pool.sortingOrder = _sprite.sortingOrder - 1;
                pool.transform.SetParent(transform, false);
                pool.transform.localRotation = Quaternion.Euler(0f, 0f, UnityEngine.Random.Range(0, 4) * 90f);
                pool.transform.localScale = Vector3.zero;
                _blood = pool.transform;
            }
            Sound.GameAudio.Play(Sound.GameAudio.Library?.marineDeath, Position);
            AnyDied?.Invoke(this);
        }

        /// <summary>The fall (once, ending on the last frame lying still) and the blood spreading under the body.</summary>
        void UpdateDeath()
        {
            float since = Time.time - _diedAt;
            if (_deathFrames != null)
            {
                _sprite.sprite = _deathFrames[Mathf.Min(_deathFrames.Length - 1, (int)(since * _deathFps))];
            }
            if (_blood != null && since < 4f)
            {
                // Starts as the body hits the ground, fast at first, then slowly.
                float grow = Mathf.Clamp01((since - 0.3f) / 3f);
                float scale = 1.1f * (1f - (1f - grow) * (1f - grow));
                _blood.localScale = new Vector3(scale, scale, 1f);
            }
        }
    }
}
