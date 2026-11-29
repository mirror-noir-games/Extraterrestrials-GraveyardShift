using System;

namespace GraveyardShift.Combat
{
    /// <summary>Something that fires rounds and shows a muzzle flash for them: a marine's weapon or a turret.</summary>
    public interface IShotSource
    {
        /// <summary>Raised once for each round (or shotgun blast) fired.</summary>
        event Action Fired;
        /// <summary>Seconds between rounds at the current rate, so a looping flash knows when firing has stopped.</summary>
        float ShotInterval { get; }
        /// <summary>The weapon's own flash looks and light, or null to use the flash's defaults (turrets).</summary>
        WeaponData FlashData { get; }
    }
}
