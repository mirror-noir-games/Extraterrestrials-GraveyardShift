using System;
using System.Collections.Generic;
using UnityEngine;

namespace GraveyardShift.Campaign
{
    /// <summary>One run on a high score list.</summary>
    [Serializable]
    public class HighScoreEntry
    {
        public string initials = "";
        public int score;
        /// <summary><see cref="HighScores.Campaign"/> or <see cref="HighScores.Endless"/>.</summary>
        public int mode;
        public int difficulty;
        public bool coop;
        /// <summary>The campaign was won (the colony evacuated).</summary>
        public bool won;
        public int nights, kills, colonists, marines;
        /// <summary>When it was recorded, as yyyy-MM-dd.</summary>
        public string date = "";
        /// <summary>The run (<see cref="CampaignState.runId"/>): retries of the same run keep one entry, the best.</summary>
        public string runId = "";
    }

    /// <summary>
    /// The local high score lists: one per mode (campaign, endless shift), difficulty and player count (solo, co-op),
    /// the best <see cref="Size"/> of each. Saved as JSON in PlayerPrefs, in the same slot as the campaign
    /// (<see cref="CampaignState.SaveSlot"/>), so the dev sandbox and the balance sim never touch the real lists.
    /// </summary>
    public static class HighScores
    {
        public const int Campaign = 0, Endless = 1;
        public const int Size = 10;

        [Serializable]
        class Store
        {
            public List<HighScoreEntry> entries = new();
        }

        static string Key => string.IsNullOrEmpty(CampaignState.SaveSlot) ? "GraveyardShift.HighScores" : $"GraveyardShift.HighScores.{CampaignState.SaveSlot}";
        const string InitialsKey = "GraveyardShift.HighScores.Initials";

        /// <summary>The initials entered last time, offered again next time.</summary>
        public static string LastInitials
        {
            get => PlayerPrefs.GetString(InitialsKey, "AAA");
            set { PlayerPrefs.SetString(InitialsKey, value); PlayerPrefs.Save(); }
        }

        /// <summary>The list the last entry went on (mode, difficulty, co-op), so the high score screen opens there.</summary>
        public static (int mode, int difficulty, bool coop) LastList { get; private set; } = (Campaign, 1, false);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => LastList = (Campaign, 1, false);

        static Store Load()
        {
            try
            {
                return PlayerPrefs.HasKey(Key) ? JsonUtility.FromJson<Store>(PlayerPrefs.GetString(Key)) ?? new Store() : new Store();
            }
            catch (ArgumentException)
            {
                return new Store();
            }
        }

        static void Save(Store store)
        {
            PlayerPrefs.SetString(Key, JsonUtility.ToJson(store));
            PlayerPrefs.Save();
        }

        static bool SameList(HighScoreEntry e, int mode, int difficulty, bool coop) => e.mode == mode && e.difficulty == difficulty && e.coop == coop;

        /// <summary>One list, best first.</summary>
        public static List<HighScoreEntry> List(int mode, int difficulty, bool coop)
        {
            var list = Load().entries.FindAll(e => SameList(e, mode, difficulty, coop));
            list.Sort(Better);
            return list;
        }

        /// <summary>Higher score first; on a tie, the earlier entry stays ahead.</summary>
        static int Better(HighScoreEntry a, HighScoreEntry b) => b.score.CompareTo(a.score);

        /// <summary>
        /// The place (1 = top) this entry would take, or 0 if it doesn't make the list or its run already has an entry
        /// at least as good there.
        /// </summary>
        public static int RankFor(HighScoreEntry entry)
        {
            var list = List(entry.mode, entry.difficulty, entry.coop);
            var same = list.Find(e => e.runId == entry.runId);
            if (same != null)
            {
                if (same.score >= entry.score)
                {
                    return 0;
                }
                list.Remove(same);
            }
            int rank = 1;
            foreach (var e in list)
            {
                if (e.score >= entry.score)
                {
                    rank++;
                }
            }
            return rank <= Size ? rank : 0;
        }

        /// <summary>
        /// Puts the entry on its list if it makes it: the run's earlier entry there (a retry) is replaced only by a
        /// better score. Keeps the best <see cref="Size"/>. Returns the place it took, or 0.
        /// </summary>
        public static int Submit(HighScoreEntry entry)
        {
            int rank = RankFor(entry);
            if (rank == 0)
            {
                return 0;
            }
            var store = Load();
            store.entries.RemoveAll(e => SameList(e, entry.mode, entry.difficulty, entry.coop) && e.runId == entry.runId);
            store.entries.Add(entry);
            var list = store.entries.FindAll(e => SameList(e, entry.mode, entry.difficulty, entry.coop));
            list.Sort(Better);
            for (int i = Size; i < list.Count; i++)
            {
                store.entries.Remove(list[i]);
            }
            Save(store);
            LastList = (entry.mode, entry.difficulty, entry.coop);
            return rank;
        }
    }
}
