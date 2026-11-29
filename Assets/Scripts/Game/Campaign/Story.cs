using System.Collections.Generic;

namespace GraveyardShift.Campaign
{
    /// <summary>
    /// The campaign story, "The Cold Store" (docs/DESIGN.md, Story): the beats shown between nights and the optional
    /// quest of five one-off night tasks that leads to the full ending. The state lives in <see cref="CampaignState"/>
    /// (storyOn, questStep, questFailed, questBribe, storyQueue); the night tasks are run by World.SideTasks.
    /// </summary>
    public static class Story
    {
        public const string Ilic = "Rosa Ilić";
        public const string Shale = "Garrett Shale";

        /// <summary>The quest is finished when questStep reaches this.</summary>
        public const int Complete = 6;

        /// <summary>One quest step: its name for the day screen and its first and last night.</summary>
        public readonly struct Step
        {
            public readonly string name;
            public readonly int from, last;
            public Step(string name, int from, int last)
            {
                this.name = name;
                this.from = from;
                this.last = last;
            }
        }

        /// <summary>Steps 1 to 5 (index 0 unused). A step can only come after the one before it was done, on a later
        /// night; the first night of each is the earliest it can happen at all.</summary>
        public static readonly Step[] Steps =
        {
            default,
            new("Trace the drain", 3, 5),
            new("Ilić's cutter", 4, 7),
            new("Cut the feed", 6, 8),
            new("The data core", 7, 9),
            new("Hold the mast", 10, 10),
        };

        /// <summary>The story runs in this campaign: started with it (not an older save), not the endless shift.</summary>
        public static bool On(CampaignState s) => s != null && s.storyOn && !s.endless;

        /// <summary>The quest can still be finished.</summary>
        public static bool Active(CampaignState s) => On(s) && !s.questFailed && s.questStep >= 1 && s.questStep < Complete;

        /// <summary>The quest step for tonight, or 0: the current step, if tonight is within its nights.</summary>
        public static int TonightStep(CampaignState s)
        {
            if (!Active(s))
            {
                return 0;
            }
            var step = Steps[s.questStep];
            return s.night >= step.from && s.night <= step.last ? s.questStep : 0;
        }

        /// <summary>
        /// After a night (played or rested): a step done tonight moves the quest on and queues its beat; a step whose
        /// last night this was fails the quest. <paramref name="stepDone"/>: the step done tonight, or 0.
        /// </summary>
        public static void AfterNight(CampaignState s, int stepDone)
        {
            if (!On(s))
            {
                return;
            }
            // Ilić's first beat, the morning after night 2.
            if (s.night == 2)
            {
                Queue(s, "logs");
            }
            if (!Active(s))
            {
                return;
            }
            if (stepDone > 0 && stepDone == s.questStep)
            {
                s.questStep++;
                switch (stepDone)
                {
                    case 1: Queue(s, "wiring"); break;
                    case 2: Queue(s, "follow"); break;
                    case 3:
                        s.storyCutNight = s.night;
                        Queue(s, "store");
                        Queue(s, "offer");
                        break;
                    case 4: Queue(s, "manifest"); break;
                }
                return;
            }
            if (s.night >= Steps[s.questStep].last)
            {
                s.questFailed = true;
                // Lost before the cold store was found, or after; the last step is on the last night, and its outcome
                // shows in the ending, not a morning beat.
                if (s.questStep < 5)
                {
                    Queue(s, s.questStep <= 2 ? "lost_early" : "lost_late");
                }
            }
        }

        static void Queue(CampaignState s, string beat)
        {
            if (!s.storyQueue.Contains(beat))
            {
                s.storyQueue.Add(beat);
            }
        }

        /// <summary>The bribe was taken: the money now, and the quest ends.</summary>
        public static void TakeBribe(CampaignState s, int money)
        {
            s.money += money;
            s.questBribe = true;
            s.questFailed = true;
        }

        /// <summary>How the cold store's hatch by the mine head looks (World.SideTasks shows it).</summary>
        public enum HatchLook { Plain, Frosted, Open }

        /// <summary>
        /// The hatch's look in this campaign: a plain, closed service hatch until the story's power cut is next (step 3),
        /// frosted from then on, open once the data core is taken (or the store exposed), closed again once the quest is
        /// lost. Plain without the story.
        /// </summary>
        public static HatchLook Hatch(CampaignState s)
        {
            if (!On(s) || s.questStep < 3 || s.questFailed)
            {
                return HatchLook.Plain;
            }
            return s.questStep >= 5 ? HatchLook.Open : HatchLook.Frosted;
        }

        /// <summary>The full ending: every step done.</summary>
        public static bool Exposed(CampaignState s) => On(s) && s.questStep >= Complete && !s.questFailed;

        /// <summary>For the day screen: "Trace the drain, by night 5", or "" when there's nothing to do.</summary>
        public static string DayLine(CampaignState s)
        {
            if (!Active(s) || s.night < 3)
            {
                return "";
            }
            var step = Steps[s.questStep];
            return step.last == step.from ? $"{step.name}, night {step.last}" : $"{step.name}, by night {step.last}";
        }

        /// <summary>A beat: its picture (Resources/Story/story_&lt;id&gt;) and the lines spoken over it.</summary>
        public sealed class Beat
        {
            public string id;
            public (string line, string speaker)[] lines;
            /// <summary>The bribe: the choice comes after the lines.</summary>
            public bool offer;
        }

        static readonly Dictionary<string, Beat> s_beats = new()
        {
            ["arrival"] = new Beat { id = "arrival", lines = new[] { ("s_welcome_1", Shale) } },
            ["logs"] = new Beat { id = "logs", lines = new[] { ("i_logs_1", Ilic), ("i_logs_2", Ilic) } },
            ["wiring"] = new Beat { id = "wiring", lines = new[] { ("s_wiring_1", Shale), ("i_wiring_1", Ilic) } },
            ["follow"] = new Beat { id = "follow", lines = new[] { ("i_follow_1", Ilic) } },
            ["store"] = new Beat { id = "store", lines = new[] { ("i_store_1", Ilic) } },
            ["offer"] = new Beat { id = "offer", lines = new[] { ("s_offer_1", Shale), ("s_offer_2", Shale) }, offer = true },
            ["manifest"] = new Beat { id = "manifest", lines = new[] { ("i_manifest_1", Ilic), ("i_manifest_2", Ilic) } },
            // The quest lost before the store was found (a container wheeled away) or after (its hatch welded shut).
            ["lost_early"] = new Beat { id = "lost_early", lines = new[] { ("i_lost_1", Ilic) } },
            ["lost_late"] = new Beat { id = "lost_late", lines = new[] { ("i_lost_late_1", Ilic) } },
            ["end_full"] = new Beat { id = "end_full", lines = new[] { ("i_end_full_1", Ilic) } },
            ["end_lesser"] = new Beat { id = "end_lesser", lines = new[] { ("s_end_lesser_1", Shale) } },
        };

        public static Beat Find(string id) => id != null && s_beats.TryGetValue(id, out var beat) ? beat : null;

        /// <summary>Every beat, in story order (for the DEV row).</summary>
        public static readonly string[] Order = { "arrival", "logs", "wiring", "follow", "store", "offer", "manifest", "lost_early", "lost_late", "end_full", "end_lesser" };

        /// <summary>The picture for a beat (Resources/Story/story_&lt;id&gt;).</summary>
        public static string Picture(string id) => "Story/story_" + id;

        /// <summary>The night radio lines of the quest steps, said by Ilić (and Shale once).</summary>
        public static string Speaker(string line) => line.StartsWith("n_q3_shale") || line.StartsWith("s_") ? Shale : Ilic;
    }
}
