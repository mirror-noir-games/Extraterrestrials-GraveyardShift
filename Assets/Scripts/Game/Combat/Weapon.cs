using System;
using GraveyardShift.Sound;
using UnityEngine;

namespace GraveyardShift.Combat
{
    /// <summary>
    /// The weapon in a marine's hands: fires projectiles from the muzzle, handles the magazine, and reloads from the
    /// shared ammo pool. The marine equips one of its two loadout weapons into it. Upgrade tier 1 adds damage and
    /// magazine size; tier 2 adds the weapon's special.
    /// </summary>
    public class Weapon : MonoBehaviour, IShotSource
    {
        [SerializeField] WeaponData _data;
        [SerializeField] Transform _muzzle;
        [Tooltip("The gun drawn in the marine's hands (a child of the body sprite); shows the equipped weapon's held sprite.")]
        [SerializeField] SpriteRenderer _held;

        float _nextShotTime;
        float _reloadDoneTime = -1f;
        float _nextSpecialTime;
        float _lastTriggerTime = float.NegativeInfinity;
        float _lastShotTime = float.NegativeInfinity;
        float _spin;
        SoundLoop _fireLoop;

        public WeaponData Data => _data;
        public int Tier { get; private set; }
        public Vector2 MuzzlePosition => _muzzle.position;

        /// <summary>Moves the muzzle (and its flash) to the barrel's tip in the marine's own look, in body space.</summary>
        public void SetMuzzle(Vector2 local) => _muzzle.localPosition = new Vector3(local.x, local.y, _muzzle.localPosition.z);
        public int RoundsInMagazine { get; private set; }
        public int MagazineSize => Mathf.RoundToInt(_data.magazineSize * (Tier >= 1 ? _data.upgradeMagazine : 1f));
        public float Damage => _data.damage * (Tier >= 1 ? _data.upgradeDamage : 1f);
        public bool IsReloading => _reloadDoneTime >= 0f;
        /// <summary>Above 1 makes reloads slower (a tired player).</summary>
        public float ReloadTimeScale { get; set; } = 1f;
        /// <summary>The marine's traits: reload time, spread and ammo per shot (1 = normal).</summary>
        public float TraitReloadScale { get; set; } = 1f;
        public float SpreadScale { get; set; } = 1f;
        public float AmmoScale { get; set; } = 1f;
        float ReloadSeconds => _data.reloadSeconds * ReloadTimeScale * TraitReloadScale;
        /// <summary>0 to 1 while reloading.</summary>
        public float ReloadProgress => IsReloading ? 1f - Mathf.Clamp01((_reloadDoneTime - Time.time) / ReloadSeconds) : 0f;
        public bool HasGrenadeLauncher => Tier >= 2 && _data.special == WeaponData.Special.GrenadeLauncher;
        /// <summary>The machine gun's upgrade II: hold Special to brace (with its piercing rounds).</summary>
        public bool HasBrace => Tier >= 2 && _data.special == WeaponData.Special.Piercing;
        /// <summary>The flamethrower's upgrade II: Special sprays a line of burning fuel (with its sticky fuel).</summary>
        public bool HasFireLine => Tier >= 2 && _data.special == WeaponData.Special.Burning;
        /// <summary>A special fired with Special and then recharging: the grenade launcher or the fire line.</summary>
        public bool HasCooldownSpecial => HasGrenadeLauncher || HasFireLine;
        public bool SpecialReady => HasCooldownSpecial && Time.time >= _nextSpecialTime;
        /// <summary>Braced: the marine can't move, and the gun fires at full rate at once, faster and tighter.</summary>
        public bool Braced { get; private set; }

        /// <summary>Braces or unbraces (only with the brace upgrade); set every frame from the Special button.</summary>
        public void SetBraced(bool braced)
        {
            bool now = braced && HasBrace;
            if (now && !Braced)
            {
                GameAudio.Play(GameAudio.Library?.brace, _muzzle.position);
            }
            Braced = now;
        }

        /// <summary>A short name for the special and whether it's ready, for the HUD ("" without one).</summary>
        public string SpecialStatus => HasGrenadeLauncher ? (SpecialReady ? "GL OK" : "GL ..")
            : HasFireLine ? (SpecialReady ? "FIRE OK" : "FIRE ..")
            : HasBrace ? (Braced ? "BRACED" : "BRACE") : "";
        /// <summary>How far a grenade flies at most: 12.6 cells, as before the rifle's range was doubled (2026-11-09).</summary>
        public float GrenadeRange => 12.6f;
        /// <summary>Fired within the last moment, e.g. for slowing a marine with a heavy weapon.</summary>
        public bool RecentlyFired => Time.time - _lastShotTime < 0.2f;

        public event Action Fired;
        /// <summary>Seconds between rounds at the rate of the last shot.</summary>
        public float ShotInterval { get; private set; } = 0.15f;
        public WeaponData FlashData => _data;

        void Awake()
        {
            RoundsInMagazine = MagazineSize;
            ShowHeld();
        }

        /// <summary>Hides the gun in hand while the body's own frames are drawn (dive roll, death), which have one painted in.</summary>
        public bool HeldVisible
        {
            set
            {
                if (_held != null)
                {
                    _held.enabled = value;
                }
            }
        }

        /// <summary>The equipped weapon's gun in the marine's hands, and the muzzle at its barrel's tip.</summary>
        void ShowHeld()
        {
            if (_held == null || _data == null)
            {
                return;
            }
            _held.sprite = _data.heldSprite;
            if (_data.heldSprite != null)
            {
                // The gun hangs off the body sprite, which sits at the body's middle when not rolling: same space.
                SetMuzzle((Vector2)_held.transform.localPosition + _data.heldMuzzle);
            }
        }

        /// <summary>Puts a weapon in hand. Negative rounds means a full magazine.</summary>
        public void Equip(WeaponData data, int tier, int rounds)
        {
            _data = data;
            ShowHeld();
            Tier = tier;
            RoundsInMagazine = rounds < 0 ? MagazineSize : Mathf.Min(rounds, MagazineSize);
            _reloadDoneTime = -1f;
            _nextShotTime = Time.time + 0.25f;
        }

        void Update()
        {
            UpdateFireLoop();
            // Spin-up builds while the trigger is held and winds down when it's released.
            if (_data.spinUpSeconds > 0f)
            {
                bool held = Time.time - _lastTriggerTime < 0.15f;
                _spin = Mathf.Clamp01(_spin + (held ? 1f : -2f) * Time.deltaTime / _data.spinUpSeconds);
            }
            if (IsReloading && Time.time >= _reloadDoneTime)
            {
                _reloadDoneTime = -1f;
                int wanted = MagazineSize - RoundsInMagazine;
                // Thrifty marines take less from the shared pool per round, Wasteful ones more.
                float cost = _data.ammoPerShot * AmmoScale;
                int taken = AmmoPool.Take(Mathf.CeilToInt(wanted * cost));
                RoundsInMagazine += Mathf.Min(wanted, Mathf.FloorToInt(taken / cost + 0.001f));
            }
        }

        /// <summary>Fires if the weapon is ready. An empty magazine starts a reload.</summary>
        public void TryFire(Vector2 direction)
        {
            _lastTriggerTime = Time.time;
            if (IsReloading || Time.time < _nextShotTime)
            {
                return;
            }
            if (RoundsInMagazine <= 0)
            {
                StartReload();
                return;
            }

            float rate = Braced ? _data.roundsPerSecond * _data.braceRate
                : _data.spinUpSeconds > 0f ? _data.roundsPerSecond * Mathf.Lerp(_data.spinUpStartFraction, 1f, _spin) : _data.roundsPerSecond;
            ShotInterval = 1f / rate;
            _nextShotTime = Time.time + ShotInterval;
            _lastShotTime = Time.time;
            RoundsInMagazine--;
            float knockback = Tier >= 2 && _data.special == WeaponData.Special.Knockback ? _data.knockback : 0f;
            int extraPierce = Tier >= 2 && _data.special == WeaponData.Special.Piercing ? _data.specialPierce : 0;
            bool burning = Tier >= 2 && _data.special == WeaponData.Special.Burning;
            for (int i = 0; i < _data.pellets; i++)
            {
                float spread = UnityEngine.Random.Range(-_data.spreadDegrees, _data.spreadDegrees) * SpreadScale * (Braced ? _data.braceSpread : 1f);
                Vector2 shot = Quaternion.Euler(0f, 0f, spread) * direction.normalized;
                float speed = _data.projectileSpeed * (_data.pellets > 1 ? UnityEngine.Random.Range(0.85f, 1.1f) : 1f);
                ProjectilePool.Instance.Fire(_muzzle.position, shot, speed, _data.range, Damage, _data.projectileSprite, knockback, _data, extraPierce, burning, transform);
            }
            GameAudio.Play(_data.fireSound, _muzzle.position);
            Fired?.Invoke();
        }

        void UpdateFireLoop()
        {
            if (_data.fireLoop == null && _fireLoop == null)
            {
                return;
            }
            if (_fireLoop == null)
            {
                _fireLoop = SoundLoop.Attach(_muzzle.gameObject, _data.fireLoop);
            }
            _fireLoop.SetEffect(_data.fireLoop);
            _fireLoop.Playing = RecentlyFired;
        }

        /// <summary>
        /// Fires the weapon's special toward a point, if it's ready: a grenade lands there (the grenade launcher), or a
        /// line of burning fuel is sprayed that way (the fire line).
        /// </summary>
        public void TrySpecial(Vector2 target)
        {
            if (HasFireLine)
            {
                TryFireLine(target);
                return;
            }
            if (!SpecialReady || AmmoPool.Rounds < _data.grenadeAmmo)
            {
                return;
            }
            AmmoPool.Take(_data.grenadeAmmo);
            _nextSpecialTime = Time.time + _data.grenadeCooldown;
            Vector2 from = _muzzle.position;
            Vector2 to = from + Vector2.ClampMagnitude(target - from, GrenadeRange);
            ProjectilePool.Instance.LaunchGrenade(from, to, _data.grenadeDamage, _data.grenadeRadius, transform);
            GameAudio.Play(GameAudio.Library?.grenadeLaunch, from);
        }

        void TryFireLine(Vector2 target)
        {
            if (!SpecialReady || AmmoPool.Rounds < _data.fireLineAmmo)
            {
                return;
            }
            AmmoPool.Take(_data.fireLineAmmo);
            _nextSpecialTime = Time.time + _data.fireLineCooldown;
            Vector2 from = _muzzle.position;
            Vector2 direction = target - from;
            if (direction.sqrMagnitude < 0.0001f)
            {
                direction = transform.right;
            }
            FireLine.Spray(from, direction.normalized, _data, transform);
            _lastShotTime = Time.time;
            Fired?.Invoke();
        }

        public void StartReload()
        {
            if (IsReloading || RoundsInMagazine >= MagazineSize || AmmoPool.Rounds < _data.ammoPerShot)
            {
                return;
            }
            _reloadDoneTime = Time.time + ReloadSeconds;
            GameAudio.Play(GameAudio.Library?.reload, _muzzle.position);
        }
    }
}
