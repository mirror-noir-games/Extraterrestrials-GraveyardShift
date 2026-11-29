using UnityEngine;

namespace GraveyardShift.Combat
{
    /// <summary>
    /// The squad's flares: bought on the day shift, thrown at night by the marine you control (<see cref="Flare"/>).
    /// Outside a campaign (dev scenes) there are plenty.
    /// </summary>
    public static class FlarePool
    {
        public static int Count { get; set; } = 99;
        /// <summary>The most the squad can carry (CampaignSettings.flareMax).</summary>
        public static int Max { get; set; } = 12;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Count = 99;
            Max = 12;
        }

        /// <summary>Takes one flare if there is one.</summary>
        public static bool TryTake()
        {
            if (Count <= 0)
            {
                return false;
            }
            Count--;
            return true;
        }
    }
}
