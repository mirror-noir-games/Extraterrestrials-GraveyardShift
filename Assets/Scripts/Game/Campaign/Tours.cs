using GraveyardShift.Marines;
using UnityEngine;

namespace GraveyardShift.Campaign
{
    /// <summary>
    /// When the first-time tours show (<see cref="UI.GuidedTour"/>): the day shift's on the first day shift a player
    /// sees, the night HUD's on their first night, each once per player (PlayerPrefs, like the orders hint), and only
    /// while Settings → Tutorial hints is on. The pause menu replays either at any time. The steps themselves are in
    /// ShiftDirector.Tours.cs.
    /// </summary>
    public static class Tours
    {
        /// <summary>The split-screen night tour has steps of its own, so it's seen apart from the single-player one.</summary>
        public enum Kind { Day, Night, CoopNight }

        /// <summary>Set by the dev runs that play without a person (campaign sim, bench, page screenshots).</summary>
        public static bool Suppressed { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Suppressed = false;

        // Per save slot, so the sandbox's DEV reset doesn't reset the real game's tours.
        static string Key(Kind kind) => CampaignState.SlotKey(kind switch
        {
            Kind.Day => "GraveyardShift.Tour.Day",
            Kind.Night => "GraveyardShift.Tour.Night",
            _ => "GraveyardShift.Tour.CoopNight",
        });

        public static bool Seen(Kind kind) => PlayerPrefs.GetInt(Key(kind), 0) == 1;

        public static void MarkSeen(Kind kind)
        {
            PlayerPrefs.SetInt(Key(kind), 1);
            PlayerPrefs.Save();
        }

        /// <summary>Both tours show again (the sandbox's DEV row).</summary>
        public static void Reset()
        {
            PlayerPrefs.DeleteKey(Key(Kind.Day));
            PlayerPrefs.DeleteKey(Key(Kind.Night));
            PlayerPrefs.DeleteKey(Key(Kind.CoopNight));
            PlayerPrefs.Save();
        }

        public static bool ShouldShow(Kind kind) =>
            GameSettings.TutorialHints && !Seen(kind) && !Suppressed && !Squad.DevAutoPlay && !Application.isBatchMode;
    }
}
