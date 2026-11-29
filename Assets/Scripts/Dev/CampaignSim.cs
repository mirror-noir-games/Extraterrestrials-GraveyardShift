using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using GraveyardShift.Aliens;
using GraveyardShift.Campaign;
using GraveyardShift.Combat;
using GraveyardShift.Marines;
using GraveyardShift.World;
using UnityEngine;

namespace GraveyardShift.Dev
{
    /// <summary>
    /// Headless campaign simulation (the Linux Balance Sim build, started with -simcampaign):
    /// plays whole campaigns, nights 1-10 in a row, with everything carried over as in the real game (damage, dead
    /// marines, colonists, money, ammo, turrets, burrows, breaches, fatigue, rolled weather). Each day a simple shopper
    /// spends the money the way a careful player might (see Shop), and works or rests. A lost night is retried from
    /// that day's start, like the game's "Retry from day N", up to -simretries times (default 2); then the campaign
    /// counts as lost. The squad plays on AI (Squad.DevAutoPlay) at a fixed 1/30 s step.
    /// Arguments: -simdiff 0,1,2, -simreps 3 (campaigns per difficulty), -simretries 2, -simout campaign.csv,
    /// -simcoop (the co-op difficulty table; the squad is still all AI), -simcoopswitch 60 (each played night turns
    /// co-op on at that second and off again at twice it, as player 2 joining and leaving, and logs the difficulty
    /// numbers either side), and the tuning options in SimOptions.
    /// What the player would do at night that the squad AI doesn't, it does here (MarineAI, only with
    /// Squad.DevAutoPlay): flares thrown into the dark at crowds it can hear, and a marine sent to reset the breaker in a
    /// power cut. The other side tasks (supply drops, stranded colonists, lights out) stay off.
    /// One CSV line per day: what was bought, then how the night went.
    /// </summary>
    public class CampaignSim : MonoBehaviour
    {
        const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void StartIfAsked()
        {
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-simcampaign") < 0)
            {
                return;
            }
            var go = new GameObject("Campaign Sim");
            DontDestroyOnLoad(go);
            go.AddComponent<CampaignSim>();
        }

        static string Arg(string name, string fallback) => SimOptions.Arg(name, fallback);

        string _output;

        IEnumerator Start()
        {
            // Nobody is there to read the first-time tours.
            GraveyardShift.Campaign.Tours.Suppressed = true;
            Time.captureDeltaTime = 1f / 30f;
            AlienSpawner.SimulatedCoop = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-simcoop") >= 0;
            Application.runInBackground = true;
            var difficulties = new List<int>();
            foreach (var part in Arg("-simdiff", "1").Split(','))
            {
                difficulties.Add(int.Parse(part));
            }
            int reps = int.Parse(Arg("-simreps", "3"));
            int retries = int.Parse(Arg("-simretries", "2"));
            _output = Arg("-simout", "campaign.csv");
            File.WriteAllText(_output, "difficulty,campaign,night,attempt,weather,rested,result,moneyBefore,spent,bought,moneyAfterNight,income,"
                + "shelter,generator,colonists,marines,turrets,ammoBefore,ammoAfter,fatigue,kills,taken,rescued,loseReason,generatorHitsBy,shelterHitsBy,"
                + "cunning,routePlans,entries,alleyShare,moon,moonSets,hazardPay,powerCut,flaresBefore,flaresThrown,flaresAfter,endAt,peakAlive,hordeShelter,hordeGenerator,style,startedDark,generatorDownAt,spawned\n");

            while (Director == null || CampaignState.Current == null)
            {
                yield return null;
            }
            foreach (int difficulty in difficulties)
            {
                for (int campaign = 1; campaign <= reps; campaign++)
                {
                    yield return PlayCampaign(difficulty, campaign, retries);
                }
            }
            Debug.Log("[CampaignSim] done");
            Application.Quit();
        }

        static ShiftDirector Director => FindAnyObjectByType<ShiftDirector>();
        static CampaignSettings Settings(ShiftDirector d) => (CampaignSettings)typeof(ShiftDirector).GetField("_settings", Private).GetValue(d);

        IEnumerator PlayCampaign(int difficulty, int campaign, int retries)
        {
            var director = Director;
            var settings = Settings(director);
            SimOptions.ApplySettingsOverrides(settings);
            var state = CampaignState.NewGame(settings, BuildingUpgrades.ShelterBase, BuildingUpgrades.GeneratorBase, difficulty);
            SimOptions.ApplyPowerCuts(state);
            // -simstartnight N: the campaign starts on night N (a quick look at one late night; the squad and money
            // are a new campaign's, so raise startMoney with -simsettings for a fair squad).
            state.night = Mathf.Clamp(int.Parse(Arg("-simstartnight", "1")), 1, settings.nights);
            string style = RollStyle();
            int attempt = 1;
            string daySave = null;
            int dayOf = 0;
            while (state.night <= settings.nights)
            {
                if (dayOf != state.night)
                {
                    // A new day: what "Retry from day N" goes back to.
                    daySave = JsonUtility.ToJson(state);
                    dayOf = state.night;
                    attempt = 1;
                }
                int night = state.night;

                // The morning: the scene with this state (turrets built, damage shown), weather, then the shopping.
                yield return Reload(state);
                director = Director;
                state = CampaignState.Current;
                settings = Settings(director);
                SimOptions.ApplySettingsOverrides(settings);
                foreach (var tester in FindObjectsByType<BurrowTester>(FindObjectsInactive.Include))
                {
                    Destroy(tester);
                }
                var weather = (NightWeather.Kind)typeof(ShiftDirector).GetMethod("RollWeather", Private).Invoke(director, new object[] { night });
                state.weather = (int)weather;
                state.weatherNight = night;
                int moneyBefore = state.money, ammoBefore = state.ammo, flaresBefore = state.flares;
                var bought = new List<string>();
                bool rest = Shop(state, settings, bought);
                int spent = moneyBefore - state.money;
                // The scene again, so new turrets, repairs and hires are in the world.
                yield return Reload(state);
                director = Director;
                state = CampaignState.Current;
                foreach (var tester in FindObjectsByType<BurrowTester>(FindObjectsInactive.Include))
                {
                    Destroy(tester);
                }
                settings = Settings(director);
                SimOptions.ApplySettingsOverrides(settings);
                SimOptions.ApplyAlienOverrides();
                SimOptions.ApplyPacingOverrides();
                SimOptions.ApplyRoutingOverrides();
                SimOptions.ApplyMopUp();

                int moneyBeforeNight = state.money;
                int spawnedBefore = Alien.SpawnedCount;
                string result;
                int kills = 0;
                string loseReason = "";
                int taken = 0, rescued = 0, flaresThrown = 0, peakAlive = 0;
                float endAt = 0f, hordeShelter = -1f, hordeGenerator = -1f;
                string powerCut = "";
                // Whether tonight starts blacked out (the generator not rebuilt), and when it blew up tonight.
                bool startedDark = state.generatorDown;
                float generatorDownAt = -1f;
                if (rest)
                {
                    typeof(ShiftDirector).GetMethod("RestNight", Private).Invoke(director, null);
                    result = state.night > night ? "Rested" : "LostResting";
                }
                else
                {
                    Squad.DevAutoPlay = true;
                    int thrownBefore = Combat.Flare.Thrown;
                    typeof(ShiftDirector).GetMethod("StartNight", Private).Invoke(director, null);
                    SimOptions.ApplySpawnOverrides();
                    SimOptions.StartNight();
                    Time.timeScale = 1f;
                    var controller = NightController.Instance;
                    var pacings = Resources.FindObjectsOfTypeAll<NightPacing>();
                    var pacing = pacings.Length > 0 ? pacings[0].For(night) : null;
                    float gameTime = 0f;
                    float coopSwitch = float.Parse(Arg("-simcoopswitch", "0"), System.Globalization.CultureInfo.InvariantCulture);
                    int switches = 0;
                    while (controller != null && controller.Current != NightController.State.Won && controller.Current != NightController.State.Lost && gameTime < 900f)
                    {
                        if (Time.timeScale <= 0f)
                        {
                            Time.timeScale = 1f;
                        }
                        gameTime += Time.deltaTime;
                        SimOptions.Trace(night, gameTime);
                        if (coopSwitch > 0f && switches < 2 && gameTime >= coopSwitch * (switches + 1))
                        {
                            SwitchCoop(director, night, gameTime);
                            switches++;
                        }
                        // When it ends, the crowd at its biggest, and the buildings' health as the horde starts.
                        endAt = controller.Progress;
                        peakAlive = Mathf.Max(peakAlive, Alien.Active.Count);
                        if (hordeShelter < 0f && pacing != null && pacing.hordeFrom > 0f && controller.Progress >= pacing.hordeFrom)
                        {
                            hordeShelter = Shelter.Instance != null ? Shelter.Instance.Health.Fraction : 0f;
                            hordeGenerator = Generator.Instance != null ? Generator.Instance.Health.Fraction : 0f;
                        }
                        yield return null;
                    }
                    flaresThrown = Combat.Flare.Thrown - thrownBefore;
                    generatorDownAt = Generator.Instance != null ? Generator.Instance.DownAt : -1f;
                    powerCut = World.SideTasks.Instance != null ? World.SideTasks.Instance.PowerCutResult : "";
                    var abductions = AbductionManager.Instance;
                    taken = abductions != null ? abductions.Taken : 0;
                    rescued = abductions != null ? abductions.Rescued : 0;
                    loseReason = controller != null && controller.Current == NightController.State.Lost ? controller.LoseReason?.Replace(",", "") : "";
                    kills = (int)typeof(ShiftDirector).GetProperty("Kills", Private).GetValue(director);
                    if (controller != null && controller.Current == NightController.State.Won)
                    {
                        // Dawn plays out, then the night report: the night counter moves on.
                        float waited = 0f;
                        while (state.night == night && waited < 30f)
                        {
                            waited += Time.deltaTime;
                            yield return null;
                        }
                        result = state.night > night ? "Won" : "Stuck";
                    }
                    else
                    {
                        result = controller == null ? "None" : controller.Current == NightController.State.Lost ? "Lost" : "Timeout";
                    }
                }

                int alive = state.AliveMarines;
                int income = state.night > night ? state.money - moneyBeforeNight : 0;
                Write(string.Join(",", difficulty, campaign, night, attempt, weather, rest ? 1 : 0, result, moneyBefore, spent,
                    string.Join(" ", bought), state.money, income, state.shelterHealth.ToString("0"), state.generatorHealth.ToString("0"),
                    state.colonists, alive, state.turrets.Count, ammoBefore, state.ammo, state.fatigue.ToString("0"), kills,
                    taken, rescued, loseReason, rest ? "" : SimOptions.Blows('G'), rest ? "" : SimOptions.Blows('S'),
                    rest || AlienRouting.Instance == null ? "" : AlienRouting.Instance.Cunning.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture),
                    rest ? "" : SimOptions.RoutePlans(), rest ? "" : SimOptions.RouteEntries(),
                    rest ? "" : AlienRouting.AlleyShare.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture),
                    settings.MoonBrightness(night, weather).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture),
                    settings.MoonOn(night).setsAt.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture),
                    !rest && result == "Won" && settings.MoonlessNight(night, weather) ? settings.hazardPay : 0,
                    powerCut, flaresBefore, flaresThrown, state.flares,
                    rest ? "" : endAt.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), rest ? "" : peakAlive.ToString(),
                    hordeShelter < 0f ? "" : hordeShelter.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture),
                    hordeGenerator < 0f ? "" : hordeGenerator.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), style,
                    startedDark ? 1 : 0, generatorDownAt < 0f ? "" : generatorDownAt.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture),
                    rest ? "" : (Alien.SpawnedCount - spawnedBefore).ToString()));

                if (state.night > night)
                {
                    continue;   // on to the next day
                }
                // Lost: retry from the start of the day, or give up on this campaign.
                if (attempt > retries)
                {
                    Write($"{difficulty},{campaign},{night},{attempt},,,CampaignLost,,,,,,,,,,,,,,");
                    yield break;
                }
                attempt++;
                state = JsonUtility.FromJson<CampaignState>(daySave);
            }
            Write($"{difficulty},{campaign},{settings.nights},,,,CampaignWon,,,,{state.money},,,,{state.colonists},{state.AliveMarines},{state.turrets.Count},,{state.ammo},,{state.totalKills}");
        }

        /// <summary>
        /// -simcoopswitch: player 2 joining or leaving mid-night, as far as the difficulty goes. Flips the simulated
        /// co-op and calls the director's join / leave handler (what CoopPlayers.Changed calls), logging the numbers.
        /// </summary>
        static void SwitchCoop(ShiftDirector director, int night, float gameTime)
        {
            string before = DifficultyNumbers(director);
            AlienSpawner.SimulatedCoop = !AlienSpawner.SimulatedCoop;
            typeof(ShiftDirector).GetMethod("OnCoopChanged", Private).Invoke(director, new object[] { AlienSpawner.SimulatedCoop });
            Debug.Log($"[CoopSwitch] night {night} at {gameTime:0}s, co-op {(AlienSpawner.SimulatedCoop ? "on" : "off")}: {before} -> {DifficultyNumbers(director)}");
        }

        static string DifficultyNumbers(ShiftDirector director)
        {
            var spawners = (AlienSpawner[])typeof(ShiftDirector).GetField("_spawners", Private).GetValue(director);
            float spawn = spawners != null && spawners.Length > 0 ? spawners[0].SpawnMultiplier : -1f;
            float cap = NightPlan.Current != null ? NightPlan.Current.CapScale : -1f;
            return $"damage {Alien.DamageScale:0.00} spawn {spawn:0.000} cap {cap:0.00}";
        }

        void Write(string line)
        {
            File.AppendAllText(_output, line + "\n");
            Debug.Log($"[CampaignSim] {line}");
        }

        /// <summary>Reloads the scene with this state (the game's way between nights) and waits for the new day.</summary>
        static IEnumerator Reload(CampaignState state)
        {
            var old = Director;
            typeof(ShiftDirector).GetMethod("Reload", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, new object[] { state });
            float waited = 0f;
            while ((Director == old || Director == null) && waited < 30f)
            {
                waited += Time.unscaledDeltaTime;
                yield return null;
            }
            for (int i = 0; i < 30; i++)
            {
                yield return null;
            }
        }

        // ---------- The shopper ----------

        /// <summary>
        /// A careful player's day (rest and stims vary by campaign, see RollStyle): keep the shelter and generator above 75%, keep three marines (hire), heal anyone
        /// badly hurt, keep enough ammo for tonight, keep six flares from the first dark night, fill burrows and mend the fence, then save up for the next thing on a fixed wish list (turrets
        /// and weapons in a sensible order) and buy it once affordable. Work the night unless exhausted (stims when
        /// there's money left over). Returns true to rest tonight.
        /// </summary>
        static bool Shop(CampaignState s, CampaignSettings settings, List<string> bought)
        {
            float shelterMax = BuildingUpgrades.ShelterMax(s, settings), generatorMax = BuildingUpgrades.GeneratorMax(s, settings);
            // 1. Repairs, the most important first; a destroyed generator is rebuilt before anything else.
            if (s.generatorDown && s.money >= settings.generatorRebuildCost + settings.repairCost)
            {
                s.money -= settings.generatorRebuildCost + settings.repairCost;
                s.generatorDown = false;
                s.generatorHealth = Mathf.Min(generatorMax, settings.repairAmount);
                bought.Add("rebuildG");
            }
            while (s.money >= settings.repairCost && (s.shelterHealth < shelterMax * 0.75f || (!s.generatorDown && s.generatorHealth < generatorMax * 0.75f)))
            {
                bool shelterFirst = s.generatorDown || s.shelterHealth / shelterMax <= s.generatorHealth / generatorMax;
                s.money -= settings.repairCost;
                if (shelterFirst)
                {
                    s.shelterHealth = Mathf.Min(shelterMax, s.shelterHealth + settings.repairAmount);
                }
                else
                {
                    s.generatorHealth = Mathf.Min(generatorMax, s.generatorHealth + settings.repairAmount);
                }
                bought.Add(shelterFirst ? "repairS" : "repairG");
            }
            // 2. A full squad.
            while (s.AliveMarines < 3 && s.money >= settings.hireCost)
            {
                s.money -= settings.hireCost;
                s.marines.RemoveAll(m => !m.alive);
                string recruit = settings.recruits[s.nextRecruit % settings.recruits.Length];
                s.marines.Add(CampaignState.NewMarine(settings, recruit, FreePost(s)));
                s.nextRecruit++;
                bought.Add("hire");
            }
            // 3. Heal when someone is badly hurt.
            if (s.money >= settings.healCost && s.marines.Exists(m => m.alive && m.health < CampaignState.MaxHealth(settings, m) * 0.5f))
            {
                s.money -= settings.healCost;
                foreach (var m in s.marines)
                {
                    m.health = CampaignState.MaxHealth(settings, m);
                }
                bought.Add("heal");
            }
            // 4. Enough ammo for tonight (the balance sim's squads used up to about 1,300 rounds a night).
            int ammoTarget = 500 + 150 * s.night;
            while (s.ammo < ammoTarget && s.money >= settings.ammoPackCost)
            {
                s.money -= settings.ammoPackCost;
                s.ammo += settings.ammoPackSize;
                bought.Add("ammo");
            }
            // 4a. Flares for the dark nights: keep half a full load once the moon starts setting.
            int flareTarget = s.night >= settings.freeFlaresNight && SimOptions.Flares ? settings.flareMax / 2 : 0;
            while (s.flares < flareTarget && s.money >= settings.flarePackCost + 100)
            {
                s.money -= settings.flarePackCost;
                s.flares = Mathf.Min(settings.flareMax, s.flares + settings.flarePackSize);
                bought.Add("flares");
            }
            // 4b. Fill open burrows and mend the fence: both let aliens in past the gates.
            while (s.burrows.Count >= 2 && s.money >= settings.burrowFillCost)
            {
                s.money -= settings.burrowFillCost;
                s.burrows.RemoveRange(s.burrows.Count - 2, 2);
                bought.Add("fill");
            }
            if (s.breaches.Count > 0 && s.money >= s.breaches.Count * settings.breachMendCost)
            {
                s.money -= s.breaches.Count * settings.breachMendCost;
                bought.Add($"mend{s.breaches.Count}");
                s.breaches.Clear();
            }
            // 5. Fatigue: at 100 the night has to be rested. Each campaign's player is a little different (RollStyle):
            // some rest early once tired, some keep going on stims, most a bit of both.
            // The evacuation night can't be rested (ShiftDirector.EvacuationNight): stims to take the edge off instead.
            bool lastNight = !s.endless && s.night >= settings.nights;
            bool rest = s.fatigue >= 100f && !lastNight;
            if (!rest && !lastNight && s.fatigue >= 70f && Random.value < s_earlyRest)
            {
                rest = true;
                bought.Add("restEarly");
            }
            if (!rest && s.fatigue + settings.fatiguePerNight > 100f && s.fatigue > 0f && (lastNight || Random.value < s_stimLean))
            {
                while (s.fatigue + settings.fatiguePerNight > 100f && s.money >= settings.stimCost + s_stimReserve)
                {
                    s.money -= settings.stimCost;
                    s.fatigue = Mathf.Max(0f, s.fatigue - settings.stimRecovery);
                    bought.Add("stims");
                }
            }
            // 6. The wish list, in order; stop at the first thing not affordable yet (saving up for it).
            int spots = FindObjectsByType<BuildSpot>(FindObjectsInactive.Exclude).Length;
            foreach (var (kind, id) in WishList)
            {
                if (kind == "upgrade")
                {
                    // The Level 2 buildings (-simupgrades 0 leaves them out, for comparison).
                    bool shelter = id == "shelter";
                    if (SimOptions.Arg("-simupgrades", "1") == "0" || (shelter ? s.shelterReinforced : s.generatorShielded))
                    {
                        continue;
                    }
                    int upgradeCost = shelter ? settings.shelterUpgradeCost : settings.generatorUpgradeCost;
                    if (s.money < upgradeCost)
                    {
                        break;
                    }
                    s.money -= upgradeCost;
                    if (shelter)
                    {
                        s.shelterReinforced = true;
                        s.shelterHealth += settings.shelterUpgradeHealth;
                    }
                    else
                    {
                        s.generatorShielded = true;
                        s.generatorHealth += settings.generatorUpgradeHealth;
                    }
                    bought.Add(shelter ? "shelterII" : "generatorII");
                    continue;
                }
                if (kind == "turret")
                {
                    int spot = int.Parse(id);
                    if (spot >= spots || s.turrets.Contains(spot))
                    {
                        continue;
                    }
                    if (s.money < settings.turretCost)
                    {
                        break;
                    }
                    s.money -= settings.turretCost;
                    s.turrets.Add(spot);
                    bought.Add($"turret{spot + 1}");
                    continue;
                }
                var weapon = System.Array.Find(settings.armory, w => w.id == id);
                if (weapon == null)
                {
                    continue;
                }
                var progress = Progress(s, weapon);
                int targetTier = kind == "buy" ? 0 : kind == "up1" ? 1 : 2;
                if ((kind == "buy" && progress.owned) || (kind != "buy" && progress.tier >= targetTier))
                {
                    continue;
                }
                if (s.night < (kind == "up2" ? weapon.specialDay : weapon.buyDay))
                {
                    continue;   // not in the shop yet
                }
                if (kind != "buy" && (!progress.owned || progress.tier != targetTier - 1))
                {
                    continue;
                }
                int cost = kind == "buy" ? weapon.price : kind == "up1" ? weapon.upgradeCost : weapon.specialCost;
                if (s.money < cost)
                {
                    break;
                }
                s.money -= cost;
                if (kind == "buy")
                {
                    progress.owned = true;
                }
                else
                {
                    progress.tier = targetTier;
                }
                bought.Add($"{kind}:{id}");
            }
            // 7. Loadouts: the first marine on rifles (with the flamethrower as their second weapon once bought), the
            // second on the machine gun, the third on the shotgun (with the rifle as their second weapon), as they're bought.
            int index = 0;
            foreach (var m in s.marines)
            {
                if (!m.alive)
                {
                    continue;
                }
                m.slot1 = "rifle";
                m.slot2 = index == 0 && Owned(s, "flamer") ? "flamer" : "";
                if (index == 1 && Owned(s, "mg"))
                {
                    m.slot1 = "mg";
                }
                if (index == 2 && Owned(s, "shotgun"))
                {
                    m.slot1 = "shotgun";
                    m.slot2 = "rifle";
                }
                index++;
            }
            return rest;
        }

        // This campaign's player (RollStyle): the chance to rest early once fatigue is 70 or more, the chance to push on
        // with stims when tomorrow would hit 100, and the money they keep back when buying stims.
        static float s_earlyRest, s_stimLean;
        static int s_stimReserve = 150;

        static string RollStyle()
        {
            s_earlyRest = Random.Range(0f, 0.4f);
            s_stimLean = Random.Range(0.3f, 1f);
            s_stimReserve = Random.Range(0, 4) * 50;
            return $"early{s_earlyRest:0.00}/stims{s_stimLean:0.00}/keep{s_stimReserve}".Replace(',', '.');
        }

        /// <summary>What a careful player saves up for, in order.</summary>
        static readonly (string kind, string id)[] WishList =
        {
            // The generator upgrade early (most late losses are the generator), the shelter's after the third turret.
            ("turret", "0"), ("up1", "rifle"), ("up2", "rifle"), ("turret", "1"), ("upgrade", "generator"), ("buy", "mg"), ("turret", "2"),
            ("upgrade", "shelter"),
            ("up1", "mg"), ("buy", "shotgun"), ("turret", "3"), ("up2", "mg"), ("up1", "shotgun"), ("buy", "flamer"),
            ("up2", "shotgun"), ("up1", "flamer"), ("turret", "4"), ("up2", "flamer"), ("turret", "5"),
        };

        static WeaponProgress Progress(CampaignState s, WeaponData weapon)
        {
            var progress = s.weapons.Find(w => w.id == weapon.id);
            if (progress == null)
            {
                progress = new WeaponProgress { id = weapon.id, owned = weapon.price == 0 };
                s.weapons.Add(progress);
            }
            return progress;
        }

        static bool Owned(CampaignState s, string id)
        {
            var progress = s.weapons.Find(w => w.id == id);
            return progress != null && progress.owned;
        }

        static int FreePost(CampaignState s)
        {
            for (int post = 0; post < 8; post++)
            {
                if (!s.marines.Exists(m => m.alive && m.post == post))
                {
                    return post;
                }
            }
            return 0;
        }
    }
}
