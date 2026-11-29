using UnityEngine;

namespace GraveyardShift.Combat
{
    /// <summary>
    /// The squad's shared ammo. Magazines are refilled from it on reload; the day shift buys more. Outside a campaign
    /// (dev scenes) it's effectively unlimited.
    /// </summary>
    public static class AmmoPool
    {
        public static int Rounds { get; set; } = 99999;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Rounds = 99999;

        /// <summary>Takes up to <paramref name="amount"/> rounds and returns how many it got.</summary>
        public static int Take(int amount)
        {
            int taken = Mathf.Clamp(amount, 0, Rounds);
            Rounds -= taken;
            return taken;
        }
    }
}
