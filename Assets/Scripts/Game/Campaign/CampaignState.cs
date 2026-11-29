using System;
using System.Collections.Generic;
using UnityEngine;

namespace GraveyardShift.Campaign
{
    [Serializable]
    public class MarineRecord
    {
        public string name;
        public float health;
        public int post;
        public bool alive = true;
        public string slot1 = "rifle";
        public string slot2 = "";
        /// <summary>Trait ids (TraitList); empty in saves from before traits.</summary>
        public string trait = "";
        public string flaw = "";
        /// <summary>Nights this marine has come through alive (played or rested), for their service stripes and rank.</summary>
        public int nightsServed;
    }

    /// <summary>A marine who died, for the memorial at the end.</summary>
    [Serializable]
    public class FallenRecord
    {
        public string name;
        public int night;
        public int nightsServed;
    }

    [Serializable]
    public class WeaponProgress
    {
        public string id;
        public bool owned;
        /// <summary>0 = stock, 1 = upgrade I, 2 = upgrade II (special).</summary>
        public int tier;
    }

    /// <summary>
    /// Everything that carries over between nights. Lives in a static while the game runs (the night scene is
    /// reloaded for every shift) and is saved to PlayerPrefs at the start of each day.
    /// </summary>
    [Serializable]
    public class CampaignState
    {
        /// <summary>Separate save slots, e.g. "Dev" for the dev sandbox, so testing never touches the real campaign.</summary>
        public static string SaveSlot { get; set; } = "";
        static string SaveKey => string.IsNullOrEmpty(SaveSlot) ? "GraveyardShift.Campaign" : $"GraveyardShift.Campaign.{SaveSlot}";

        public int night = 1;
        /// <summary>0 Easy, 1 Normal, 2 Hard (CampaignSettings.difficulties); Normal in saves from before difficulty.</summary>
        public int difficulty = 1;
        /// <summary>Colonists taken by Grabbers last night, and how many of them were rescued (for the report).</summary>
        public int lastTaken, lastRescued;
        public int money;
        public int colonists;
        public float shelterHealth;
        public float generatorHealth;
        /// <summary>The generator was destroyed and hasn't been rebuilt (its health is 0): the next night starts blacked out.</summary>
        public bool generatorDown;
        /// <summary>Times the generator was blown up on a night this run (each costs points).</summary>
        public int generatorsLost;
        /// <summary>Level 2 upgrades bought on the day shift (BuildingUpgrades): more health and a perk each.</summary>
        public bool shelterReinforced, generatorShielded;
        /// <summary>The shared ammo pool; -1 in saves from before it existed.</summary>
        public int ammo = -1;
        /// <summary>0-100; at 100 the player collapses and must rest.</summary>
        public float fatigue;
        /// <summary>Tonight's weather (NightWeather.Kind).</summary>
        public int weather;
        /// <summary>The night the weather was rolled for, so loading a save doesn't roll it again.</summary>
        public int weatherNight;
        public List<WeaponProgress> weapons = new();
        public int totalKills;
        public int nextRecruit;
        public List<MarineRecord> marines = new();
        public List<int> turrets = new();
        /// <summary>Open burrows, as cell x, y pairs (x0, y0, x1, y1, ...).</summary>
        public List<int> burrows = new();
        /// <summary>Open fence breaches (FenceBreaches section indices).</summary>
        public List<int> breaches = new();
        /// <summary>Flares carried by the squad (Flare), and whether the free starter pack was sent.</summary>
        public int flares;
        public bool freeFlaresSent;
        /// <summary>The nights with a power cut, rolled once a campaign (empty in older saves: rolled on load).</summary>
        public List<int> powerCutNights = new();
        public bool powerCutsRolled;
        /// <summary>The previous night's report, shown when the day starts.</summary>
        public string lastReport;

        // ---------- The story (Story) ----------
        /// <summary>This campaign has the story: set for new campaigns (older saves and the endless shift go without).</summary>
        public bool storyOn;
        /// <summary>The quest step to do next (1-5), 6 when all are done.</summary>
        public int questStep = 1;
        /// <summary>The quest can't be finished any more (a last night passed, the mast fell, or the bribe was taken).</summary>
        public bool questFailed, questBribe;
        /// <summary>The night of the story's power cut (step 3), so a random one never comes the night after.</summary>
        public int storyCutNight;
        /// <summary>Story beats to show before the next day (Story.Find ids).</summary>
        public List<string> storyQueue = new();

        // ---------- The whole campaign, for the ending ----------
        public List<FallenRecord> fallen = new();
        /// <summary>Colonists at the start (0 in saves from before these stats: the ending then shows what it can).</summary>
        public int colonistsStart;
        public int colonistsLost, colonistsTaken, colonistsRescued;
        public int nightsPlayed, nightsRested;

        // ---------- Endless mode ----------
        /// <summary>On the endless shift: nights go on past the last one, harder each night, until the colony falls.</summary>
        public bool endless;
        /// <summary>Nights held on the endless shift.</summary>
        public int endlessNights;
        /// <summary>Total kills when the endless shift began, so its high score counts only its own.</summary>
        public int endlessStartKills;

        // ---------- High scores ----------
        /// <summary>This run, so a retried night keeps one high score entry (HighScores); made on load for older saves.</summary>
        public string runId = "";
        /// <summary>A second player was in on a played night: the run goes on the co-op lists.</summary>
        public bool coop;
        /// <summary>Lost nights retried ("Retry from day N"); each costs points. Reset when the endless shift starts.</summary>
        public int retries;

        /// <summary>A key of this save slot's own: the dev sandbox and the balance sim never set the real game's flags.</summary>
        public static string SlotKey(string key) => string.IsNullOrEmpty(SaveSlot) ? key : $"{key}.{SaveSlot}";

        static string WonKey => SlotKey("GraveyardShift.CampaignWon");
        static string BestKey => SlotKey("GraveyardShift.EndlessBest");

        /// <summary>A campaign has been won on this machine (the title then offers the endless shift).</summary>
        public static bool CampaignWon
        {
            get => PlayerPrefs.GetInt(WonKey, 0) == 1;
            set { PlayerPrefs.SetInt(WonKey, value ? 1 : 0); PlayerPrefs.Save(); }
        }

        /// <summary>The most nights held on an endless shift.</summary>
        public static int EndlessBest
        {
            get => PlayerPrefs.GetInt(BestKey, 0);
            set { PlayerPrefs.SetInt(BestKey, value); PlayerPrefs.Save(); }
        }

        public static CampaignState Current { get; set; }
        public static bool HasSave => PlayerPrefs.HasKey(SaveKey);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Current = null;
            SaveSlot = "";
        }

        public static CampaignState NewGame(CampaignSettings settings, float shelterMaxHealth, float generatorMaxHealth, int difficulty = 1)
        {
            var state = new CampaignState
            {
                difficulty = difficulty,
                money = settings.startMoney,
                colonists = settings.startColonists,
                colonistsStart = settings.startColonists,
                shelterHealth = shelterMaxHealth,
                generatorHealth = generatorMaxHealth,
                ammo = settings.startAmmo,
                runId = Guid.NewGuid().ToString("N"),
                storyOn = true,
            };
            for (int i = 0; i < settings.startingSquad.Length; i++)
            {
                state.marines.Add(NewMarine(settings, settings.startingSquad[i], i));
            }
            return state;
        }

        /// <summary>A new marine record with full health and a rolled trait (and maybe a flaw).</summary>
        public static MarineRecord NewMarine(CampaignSettings settings, string name, int post)
        {
            var record = new MarineRecord { name = name, post = post };
            if (settings.traits != null)
            {
                (record.trait, record.flaw) = settings.traits.Roll(settings.flawChance);
            }
            record.health = MaxHealth(settings, record);
            return record;
        }

        // ---------- Veterancy ----------

        static readonly string[] RankPrefixes = { "Pvt.", "Cpl.", "Sgt.", "SSgt." };

        /// <summary>Service stripes: one per <see cref="CampaignSettings.nightsPerStripe"/> nights come through alive, up to the maximum.</summary>
        public static int Stripes(CampaignSettings settings, MarineRecord record) =>
            Mathf.Clamp(record.nightsServed / Mathf.Max(1, settings.nightsPerStripe), 0, settings.maxStripes);

        /// <summary>The rank in a name ("Cpl. Moreno" = 1), 0 for none.</summary>
        public static int RankOf(string name)
        {
            for (int i = RankPrefixes.Length - 1; i >= 0; i--)
            {
                if (name.StartsWith(RankPrefixes[i] + " "))
                {
                    return i;
                }
            }
            return 0;
        }

        /// <summary>The name without its rank ("Moreno").</summary>
        public static string Surname(string name) => name.Contains(". ") ? name.Substring(name.IndexOf(". ") + 2) : name;

        /// <summary>The name with a rank ("Sgt. Moreno").</summary>
        public static string WithRank(string name, int rank) => $"{RankPrefixes[Mathf.Clamp(rank, 0, RankPrefixes.Length - 1)]} {Surname(name)}";

        /// <summary>
        /// After a night: every living marine has served one more. A new stripe promotes them one rank if they're
        /// below the rank their stripes earn (a private reaches corporal at one stripe, sergeant at two, staff sergeant
        /// at three; a sergeant from the start only at three). Returns the promotions, as "Cpl. Moreno" (new names).
        /// </summary>
        public List<string> ServeNight(CampaignSettings settings)
        {
            var promoted = new List<string>();
            foreach (var m in marines)
            {
                if (!m.alive)
                {
                    continue;
                }
                int before = Stripes(settings, m);
                float fraction = m.health / MaxHealth(settings, m);
                m.nightsServed++;
                int stripes = Stripes(settings, m);
                if (stripes > before)
                {
                    // The extra health of a stripe comes with it, at the same fraction.
                    m.health = fraction * MaxHealth(settings, m);
                    if (RankOf(m.name) < stripes)
                    {
                        m.name = WithRank(m.name, stripes);
                        promoted.Add(m.name);
                    }
                }
            }
            return promoted;
        }

        /// <summary>A marine's full health, with their traits and service stripes.</summary>
        public static float MaxHealth(CampaignSettings settings, MarineRecord record)
        {
            float health = settings.marineMaxHealth * (1f + Stripes(settings, record) * settings.stripeHealth);
            if (settings.traits != null)
            {
                health *= (settings.traits.Find(record.trait)?.health ?? 1f) * (settings.traits.Find(record.flaw)?.health ?? 1f);
            }
            return health;
        }

        public int AliveMarines
        {
            get
            {
                int count = 0;
                foreach (var marine in marines)
                {
                    count += marine.alive ? 1 : 0;
                }
                return count;
            }
        }

        public void Save()
        {
            PlayerPrefs.SetString(SaveKey, JsonUtility.ToJson(this));
            PlayerPrefs.Save();
        }

        public static CampaignState LoadSave()
        {
            if (!HasSave)
            {
                return null;
            }
            var state = JsonUtility.FromJson<CampaignState>(PlayerPrefs.GetString(SaveKey));
            if (state != null && string.IsNullOrEmpty(state.runId))
            {
                // A save from before high scores: give the run its id and keep it, so retries stay one run.
                state.runId = Guid.NewGuid().ToString("N");
                state.Save();
            }
            return state;
        }

        /// <summary>
        /// The run as a high score entry (without initials): on the endless shift its own nights and kills, else the
        /// campaign's. <paramref name="won"/>: the colony was evacuated. <paramref name="extraKills"/>: kills on a lost
        /// night, which never reach <see cref="totalKills"/>.
        /// </summary>
        public HighScoreEntry ToHighScore(CampaignSettings settings, bool won, int extraKills, out List<(string label, string count, int points)> breakdown)
        {
            var points = settings.scoring ?? new CampaignSettings.Scoring();
            int kills = totalKills + extraKills - (endless ? endlessStartKills : 0);
            int nights = endless ? endlessNights : won ? settings.nights : Mathf.Max(0, night - 1);
            int marinesHome = won && !endless ? AliveMarines : 0;
            breakdown = new List<(string, string, int)>
            {
                (endless ? "Endless nights held" : "Nights survived", nights.ToString(), nights * points.perNight),
                (won ? "Colonists saved" : "Colonists alive", colonists.ToString(), colonists * points.perColonist),
                ("Aliens killed", kills.ToString(), kills * points.perKill),
            };
            if (won && !endless)
            {
                breakdown.Add(("Marines who came home", marinesHome.ToString(), marinesHome * points.perMarine));
                breakdown.Add(("Evacuated", "", points.evacuated));
                if (Story.Exposed(this))
                {
                    breakdown.Add(("Cold store exposed", "", points.questComplete));
                }
            }
            if (retries > 0)
            {
                breakdown.Add(("Lost nights retried", retries.ToString(), -retries * points.perRetry));
            }
            if (generatorsLost > 0)
            {
                breakdown.Add(("Generator blown up", generatorsLost.ToString(), -generatorsLost * points.perGeneratorLost));
            }
            int score = 0;
            foreach (var line in breakdown)
            {
                score += line.Item3;
            }
            score = Mathf.Max(0, score);
            return new HighScoreEntry
            {
                score = score, mode = endless ? HighScores.Endless : HighScores.Campaign, difficulty = difficulty, coop = coop,
                won = won && !endless, nights = nights, kills = kills, colonists = colonists, marines = marinesHome,
                date = DateTime.Now.ToString("yyyy-MM-dd"), runId = runId,
            };
        }

        public static void DeleteSave()
        {
            PlayerPrefs.DeleteKey(SaveKey);
            PlayerPrefs.Save();
        }
    }
}
