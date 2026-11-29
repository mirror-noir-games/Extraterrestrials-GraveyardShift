using GraveyardShift.Sound;
using UnityEngine;

namespace GraveyardShift.Combat
{
    [CreateAssetMenu(menuName = "Graveyard Shift/Weapon", fileName = "Weapon")]
    public class WeaponData : ScriptableObject
    {
        public enum Special { None, GrenadeLauncher, Knockback, Piercing, Burning }

        [Tooltip("Stable id used in saves and loadouts.")]
        public string id = "rifle";
        public string displayName = "Rifle";
        [Tooltip("Shown on the HUD next to the ammo, and in the armory.")]
        public Sprite icon;
        [Min(0.1f)] public float roundsPerSecond = 7f;
        public float damage = 10f;
        [Min(1)] public int magazineSize = 30;
        public float reloadSeconds = 1.6f;
        [Tooltip("Random spread, in degrees either side of the aim direction.")]
        public float spreadDegrees = 2.5f;
        public float projectileSpeed = 40f;
        public float range = 18f;
        [Tooltip("Projectiles per shot (shotgun pellets, flame puffs).")]
        [Min(1)] public int pellets = 1;
        [Tooltip("Rounds taken from the shared ammo pool per shot when reloading.")]
        [Min(1)] public int ammoPerShot = 1;
        [Tooltip("Projectile sprite; empty uses the default bullet.")]
        public Sprite projectileSprite;
        [Tooltip("Extra aliens a projectile passes through after the first hit.")]
        [Min(0)] public int pierce;
        [Tooltip("Projectile size at the muzzle and at the end of its range (flames swell).")]
        public float startScale = 1f;
        public float endScale = 1f;
        [Tooltip("Projectiles fade out over their range.")]
        public bool fadeOut;

        [Header("Handling")]
        [Tooltip("Seconds of firing to reach full rate (0 = instant).")]
        public float spinUpSeconds;
        [Tooltip("Fire rate when starting to spin up, as a fraction of the full rate.")]
        [Range(0.05f, 1f)] public float spinUpStartFraction = 0.35f;
        [Tooltip("Movement speed while firing, as a fraction of normal.")]
        [Range(0.2f, 1f)] public float moveSpeedWhileFiring = 1f;

        [Header("In hand")]
        [Tooltip("The gun drawn over the marine's body, pointing right, pivot at the grip (Assets/Art/Sprites/gun_<id>, set by the scene builder). Empty: none drawn.")]
        public Sprite heldSprite;
        [Tooltip("Where the held gun's barrel ends, from its pivot (cells). Read from the sprite by the scene builder.")]
        public Vector2 heldMuzzle = new(1.2f, 0f);

        [Header("Muzzle flash")]
        [Tooltip("Looks of the flash at the barrel (Tools/Art/draw_muzzle_flashes.py). Empty: no flash sprite, e.g. the flamethrower, whose flames light up on their own.")]
        public Sprite[] muzzleFlashes = new Sprite[0];
        [Tooltip("Per shot: one look for a moment on each round (picked 2026-11-11 for everything but the machine gun). Loop: the looks cycle while the gun keeps firing (the machine gun).")]
        public MuzzleFlash.Style flashStyle = MuzzleFlash.Style.PerShot;
        [Tooltip("The flash's light: radius (cells) and brightness. 0 radius: no light.")]
        public float flashLightRadius = 3.5f;
        public float flashLightIntensity = 1.4f;

        [Header("Sound")]
        [Tooltip("Played on every shot.")]
        public SoundEffect fireSound;
        [Tooltip("Looped while firing, for a continuous weapon like the flamethrower.")]
        public SoundEffect fireLoop;

        [Header("Shop")]
        [Tooltip("0 = everyone starts with it.")]
        public int price;
        public int upgradeCost = 120;
        public int specialCost = 200;
        [Tooltip("The first day it can be bought (1 = from the start).")]
        public int buyDay = 1;
        [Tooltip("The first day upgrade II (the special) can be bought.")]
        public int specialDay = 1;

        [Header("Upgrade I")]
        public float upgradeDamage = 1.25f;
        public float upgradeMagazine = 1.5f;

        [Header("Upgrade II")]
        public Special special;
        public string specialName = "";
        public float grenadeDamage = 70f;
        public float grenadeRadius = 2.5f;
        public float grenadeCooldown = 3f;
        public int grenadeAmmo = 10;
        [Tooltip("Push given to an alien hit by a pellet, with the Knockback special.")]
        public float knockback = 3f;
        [Tooltip("Extra aliens each projectile passes through, with the Piercing special.")]
        [Min(0)] public int specialPierce = 2;
        [Tooltip("Piercing special (machine gun): holding Special braces the gun: no moving, full rate at once, this much faster.")]
        public float braceRate = 1.4f;
        [Tooltip("Spread while braced, as a fraction of the normal spread.")]
        [Range(0.05f, 1f)] public float braceSpread = 0.3f;
        [Tooltip("Damage per second to an alien set alight, with the Burning special.")]
        public float burnDamagePerSecond = 12f;
        [Tooltip("How long a hit alien keeps burning, with the Burning special.")]
        public float burnSeconds = 3f;
        [Tooltip("Burning special (flamethrower): Special sprays a line of burning fuel on the ground this long, in cells.")]
        public float fireLineLength = 4.5f;
        public float fireLineSeconds = 6f;
        [Tooltip("Burn given to an alien crossing the fire line (damage per second, for burnSeconds).")]
        public float fireLineBurn = 16f;
        public int fireLineAmmo = 40;
        public float fireLineCooldown = 8f;
    }
}
