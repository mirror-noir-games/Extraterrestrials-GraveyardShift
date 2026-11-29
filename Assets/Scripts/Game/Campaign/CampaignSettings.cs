using System;
using System.Collections.Generic;
using GraveyardShift.Aliens;
using GraveyardShift.Combat;
using GraveyardShift.Marines;
using GraveyardShift.World;
using UnityEngine;

namespace GraveyardShift.Campaign
{
    /// <summary>Tuning for the 10-night campaign: economy, prices, difficulty growth and the squad.</summary>
    [CreateAssetMenu(menuName = "Graveyard Shift/Campaign Settings", fileName = "CampaignSettings")]
    public class CampaignSettings : ScriptableObject
    {
        [Header("Campaign")]
        public int nights = 10;
        public int startMoney = 150;
        public int startColonists = 30;
        [Tooltip("Waves, calm stretches and alien caps for each night of the campaign.")]
        public NightPacing pacing;
        [Tooltip("Off-night threat grows by this fraction each night (night 1 = 1x). Played nights use the pacing, or this too if there's none.")]
        public float spawnIncreasePerNight = 0.2f;

        [Header("Sunset and dawn")]
        [Tooltip("Sunset on each night (HH:MM), earlier as winter comes on. Nights past the list use the last one.")]
        public string[] sunset = { "20:26", "20:13", "20:02", "19:49", "19:37", "19:26", "19:13", "19:01", "18:49", "18:37" };
        [Tooltip("Sunrise after each night (HH:MM), later as winter comes on.")]
        public string[] sunrise = { "05:34", "05:43", "05:51", "06:01", "06:09", "06:18", "06:27", "06:37", "06:46", "06:57" };
        [Tooltip("Real seconds of night 1; a longer night lasts longer in proportion (night 10, about 12 h of dark: about 4 minutes). Each night's aliens are spread over it, so the total stays the same.")]
        public float nightSecondsBase = 180f;

        [Header("Economy")]
        public int incomePerColonist = 4;
        public int incomePerKill = 1;
        [Tooltip("Each this much damage the shelter takes in a night costs one colonist.")]
        public float shelterDamagePerColonist = 50f;

        [Header("Day shift prices")]
        public int repairCost = 40;
        public float repairAmount = 200f;
        [Tooltip("Rebuilding a destroyed generator: this fee on top of its first repair step (it then repairs as usual).")]
        public int generatorRebuildCost = 200;
        [Tooltip("A rested night never takes the generator below this share of its health (it can't be destroyed off-screen).")]
        [Range(0f, 0.5f)] public float restGeneratorFloor = 0.1f;
        public int healCost = 60;
        public int hireCost = 150;
        public int turretCost = 150;

        [Header("Building upgrades (Level 2)")]
        [Tooltip("Reinforced shelter: its price, the health it adds and the share of damage it still takes (plating).")]
        public int shelterUpgradeCost = 300;
        public float shelterUpgradeHealth = 600f;
        [Range(0.1f, 1f)] public float shelterPlating = 0.75f;
        [Tooltip("Shielded generator: its price, the health it adds and the health share below which turrets and lights " +
                 "suffer (0.5 without the backup battery).")]
        public int generatorUpgradeCost = 300;
        public float generatorUpgradeHealth = 600f;
        [Range(0f, 0.5f)] public float generatorBatteryLine = 0.25f;

        [Header("Armory")]
        [Tooltip("Every weapon in the game. Weapons with price 0 are owned from the start.")]
        public WeaponData[] armory;
        public int startAmmo = 3000;
        public int ammoPackSize = 500;
        public int ammoPackCost = 50;

        [Header("Fatigue and rest")]
        [Tooltip("Fatigue gained per night worked; at 100 you collapse and must rest.")]
        public float fatiguePerNight = 35f;
        public float restRecovery = 50f;
        public int stimCost = 40;
        public float stimRecovery = 20f;
        [Tooltip("Rested-night threat with no aliens, in 'healthy marines' worth of pressure.")]
        public float restBaseThreat = 0.6f;
        [Tooltip("Rested-night threat added per expected alien that night (see NightPacing).")]
        public float restThreatPerAlien = 0.005f;
        [Tooltip("On rested nights up to this one, marines can be wounded but not killed.")]
        public int restSafeNights = 3;
        [Tooltip("A turret's worth in a rested night, compared with a healthy marine (1).")]
        public float restTurretStrength = 0.6f;
        [Tooltip("Above 1, rested nights go worse than the numbers alone would say.")]
        public float restPenalty = 1.2f;

        [Header("Squad")]
        public float marineMaxHealth = 100f;
        [Header("Endless shift")]
        [Tooltip("Paid when the squad stays on after the evacuation.")]
        public int endlessBonus = 1500;
        [Tooltip("Extra start money for an endless shift started from the title (on top of the normal start money).")]
        public int endlessStartMoney = 2500;
        [Tooltip("More aliens per night past the last night (spawn rate and the cap on aliens alive), as a fraction.")]
        public float endlessGrowth = 0.12f;
        [Tooltip("The cap on aliens alive at once grows at most to this multiple (performance).")]
        public float endlessMaxCap = 1.6f;
        [Header("High scores")]
        [Tooltip("Points for a run on the high score lists (HighScores). The endless shift counts only its own nights and kills.")]
        public Scoring scoring = new();
        [Header("Veterancy")]
        [Tooltip("Nights a marine comes through alive per service stripe (each stripe can promote them a rank).")]
        public int nightsPerStripe = 2;
        public int maxStripes = 3;
        [Tooltip("Extra health per stripe, as a fraction of full health.")]
        public float stripeHealth = 0.05f;
        [Tooltip("Faster reloads per stripe, as a fraction.")]
        public float stripeReload = 0.05f;
        public string[] startingSquad = { "Sgt. Okafor", "Cpl. Lindqvist", "Pvt. Moreno" };
        public string[] recruits = { "Pvt. Nakamura", "Pvt. Brandt", "Pvt. Achebe", "Pvt. Kowal", "Pvt. Silva", "Pvt. Doyle" };
        [Tooltip("Each marine's portrait and in-game look, by name; names not listed fall back to a look picked from the name.")]
        public MarineLook[] looks = Array.Empty<MarineLook>();
        public TraitList traits;
        [Tooltip("Chance that a marine also has a flaw besides their strength.")]
        [Range(0f, 1f)] public float flawChance = 0.5f;

        [Header("Difficulty (Easy, Normal, Hard)")]
        public Difficulty[] difficulties =
        {
            new() { name = "Easy", description = "Fewer aliens that hit softer, more income.", aliens = 0.8f, alienDamage = 0.8f, income = 1.2f },
            new() { name = "Normal", description = "The game as designed." },
            new() { name = "Hard", description = "More aliens that hit harder, less income, and 90 seconds for each day shift.",
                aliens = 1.25f, alienDamage = 1.25f, income = 0.8f, dayClockSeconds = 90f },
        };
        [Header("Co-op difficulty (two players in)")]
        [Tooltip("Used instead of the table above while a second player is in: each level plays one step easier.")]
        public Difficulty[] coopDifficulties =
        {
            new() { name = "Easy", description = "Fewer aliens that hit softer, more income.", aliens = 0.65f, alienDamage = 0.65f, income = 1.2f },
            new() { name = "Normal", description = "The game as designed.", aliens = 0.8f, alienDamage = 0.8f, income = 1.1f },
            new() { name = "Hard", description = "More aliens that hit harder, less income, and 90 seconds for each day shift.", dayClockSeconds = 90f },
        };

        [Header("Weather")]
        [Tooltip("Chance of bad weather (rain, fog or a storm) on the first night it can happen and from the last night on; between, it grows evenly.")]
        public int badWeatherFrom = 3;
        [Range(0f, 1f)] public float badWeatherFirstChance = 0.25f;
        public int badWeatherFullAt = 9;
        [Range(0f, 1f)] public float badWeatherLastChance = 0.6f;
        [Tooltip("Of the bad weather, the share of rain, fog and storms (normalised).")]
        public float rainShare = 0.45f, fogShare = 0.35f, stormShare = 0.2f;
        [Tooltip("Fog nights: the weather asset's fog intensity (0-100), the same slider as in Dev_Weather.")]
        [Range(0f, 100f)] public float fogIntensity = 10f;
        [Tooltip("Fog nights: wind speed, which drifts the fog banks along (the asset's wind slider).")]
        [Range(0f, 40f)] public float fogWind = 4f;
        [Tooltip("Thunderstorms: how thick their fog is (0-100). The weather asset would tie it to the storm's rain (100), which hid the map.")]
        [Range(0f, 100f)] public float stormFog = 10f;
        [Tooltip("In fog, the aim helper's laser reaches at most this many cells.")]
        public float fogSight = 9f;
        [Tooltip("In fog, AI marines', turrets' and aliens' sight is multiplied by this.")]
        [Range(0.2f, 1f)] public float fogRange = 0.65f;
        [Tooltip("In rain and storms, alien sounds play at this volume.")]
        [Range(0f, 1f)] public float rainAlienVolume = 0.4f;
        [Tooltip("In rain and storms, the marines' help-call beeps play at this volume.")]
        [Range(0f, 1f)] public float rainHelpVolume = 0.6f;
        [Tooltip("Rested nights in fog or a storm go this much worse (turrets see less).")]
        public float restBadWeatherPenalty = 1.25f;

        [Header("Moon")]
        [Tooltip("Each night's moon (night 1 first; nights past the list, in the endless shift, start it over): how bright it is (1 full, 0 none) and when it sets, as a share of the night (1 = it stays up all night).")]
        public Moon[] moons =
        {
            new() { brightness = 1f, setsAt = 1f }, new() { brightness = 1f, setsAt = 1f },
            new() { brightness = 0.9f, setsAt = 0.7f }, new() { brightness = 0.6f, setsAt = 0.5f },
            new() { brightness = 0.55f, setsAt = 0.4f }, new() { brightness = 0.35f, setsAt = 0.35f },
            new() { brightness = 0f, setsAt = 0f }, new() { brightness = 0.3f, setsAt = 0.3f },
            new() { brightness = 0.2f, setsAt = 0.25f }, new() { brightness = 0f, setsAt = 0f },
        };
        [Tooltip("The night's ambient light under a full moon and with no moon (it was 0.11 every night before the moon).")]
        public float moonLight = 0.16f, darkLight = 0.06f;
        [Tooltip("Real seconds the light takes to fade when the moon sets.")]
        public float moonsetSeconds = 20f;
        [Tooltip("Rain and storms cover the moon: its brightness is multiplied by this.")]
        [Range(0f, 1f)] public float cloudCover = 0.3f;
        [Tooltip("AI marines' and turrets' sight once the moon is down (or with none), and during a power cut.")]
        [Range(0.2f, 1f)] public float darkSight = 0.85f, powerCutSight = 0.7f;
        [Tooltip("Paid at dawn after a played night with no moon (or one hidden by rain or a storm).")]
        public int hazardPay = 25;

        [Header("Flares")]
        [Tooltip("A pack of flares on the Armory page.")]
        public int flarePackSize = 3, flarePackCost = 40;
        [Tooltip("The most flares the squad can carry.")]
        public int flareMax = 12;
        [Tooltip("Free flares sent before this night (the first night the moon sets), once a campaign.")]
        public int freeFlaresNight = 3, freeFlares = 3;

        [Header("Power cut")]
        [Tooltip("One power cut on a random night in this range...")]
        public int powerCutFirstFrom = 6, powerCutFirstTo = 8;
        [Tooltip("...and a second one, with this chance, on a later night up to this one (never the night after the first).")]
        [Range(0f, 1f)] public float powerCutSecondChance = 0.5f;
        public int powerCutLastNight = 10;
        [Tooltip("The power cut starts at a random point between these shares of the night.")]
        [Range(0f, 1f)] public float powerCutFrom = 0.3f, powerCutTo = 0.7f;
        [Tooltip("Seconds until the power comes back on its own; seconds at the generator to reset the breaker.")]
        public float powerCutSeconds = 60f, powerCutResetSeconds = 15f;
        [Tooltip("Alien spawns while the power is out, and in the calm just before it trips (seconds).")]
        [Range(0f, 1f)] public float powerCutSpawns = 0.6f;
        public float powerCutCalmSeconds = 8f;
        [Tooltip("Paid at dawn for resetting the breaker before the power came back by itself.")]
        public int powerCutMoney = 50;

        [Header("Side tasks")]
        [Tooltip("From this night some nights have a side task (a supply drop, stranded colonists, a tripped breaker).")]
        public int sideTaskFirstNight = 3;
        [Tooltip("Chance of a side task on the first night it can happen and on night 9; between, it grows evenly. Never on a rested night.")]
        [Range(0f, 1f)] public float sideTaskFirstChance = 0.4f;
        [Range(0f, 1f)] public float sideTaskLastChance = 0.6f;
        [Tooltip("Every side task starts at a random point between these shares of the night (the crate lands, the colonists are found, the breaker trips).")]
        [Range(0f, 1f)] public float sideTaskStartFrom = 0.25f, sideTaskStartTo = 0.5f;
        [Tooltip("Supply drop: what bringing the crate to the shelter gives.")]
        public int supplyAmmo = 300, supplyMoney = 100;
        [Tooltip("Stranded colonists: how many hide in the north-west (each one brought to the shelter joins the colony).")]
        public int strandedColonists = 3;
        [Tooltip("Lights out: how long resetting the breaker takes (seconds) and what it pays at dawn.")]
        public float breakerSeconds = 6f;
        public int lightsOutMoney = 50;

        [Header("Story (The Cold Store)")]
        [Tooltip("Quest step 1: seconds with the meter at each breaker box.")]
        public float storyMeterSeconds = 4f;
        [Tooltip("Quest step 3: seconds at the cold store hatch to cut its feed during the story's power cut.")]
        public float storyCutSeconds = 10f;
        [Tooltip("Shale's bribe, the morning after the cold store is found.")]
        public int storyBribe = 300;
        [Tooltip("Quest step 5: the transmitter mast's health on night 10.")]
        public float mastHealth = 600f;

        [Header("Burrows")]
        [Tooltip("From this night, Crawlers inside the fence may dig a burrow: a hole that becomes an entry point on later nights.")]
        public int burrowFirstNight = 4;
        [Tooltip("At most this many burrows open at once, and this many new ones a night.")]
        public int burrowMaxOpen = 3, burrowsPerNight = 1;
        [Tooltip("Seconds a Crawler digs before the hole opens; kill it before then.")]
        public float burrowDigSeconds = 6f;
        [Tooltip("Chance that a Crawler (while a burrow can still open tonight) is a digger.")]
        [Range(0f, 1f)] public float burrowDiggerChance = 0.25f;
        [Tooltip("On a rested night from the first burrow night, the chance the Crawlers dig one in.")]
        [Range(0f, 1f)] public float burrowRestChance = 0.5f;
        [Tooltip("Filling a burrow by day (a grenade or any explosion on it at night collapses it for free).")]
        public int burrowFillCost = 100;

        [Header("Fence breaches")]
        [Tooltip("First night Bruisers smash open fence sections (FenceBreaches); one breakable section that night, one more every three nights.")]
        public int breachFirstNight = 3;
        [Tooltip("Most breaches open at once.")]
        public int breachMaxOpen = 4;
        [Tooltip("Health of a breakable fence section (a Bruiser does 35 a hit).")]
        public float breachSectionHealth = 400f;
        [Tooltip("Mending one breach on the day shift.")]
        public int breachMendCost = 80;

        [Header("Abductions (the Grabber)")]
        public int snatcherFirstNight = 3;
        [Tooltip("Grabbers on the first night they come and on the last night; between, the count grows evenly.")]
        public int snatchersFirst = 1;
        public int snatchersLast = 3;
        [Tooltip("A Grabber carrying a colonist moves at this fraction of its speed.")]
        [Range(0.2f, 1f)] public float carrySpeed = 0.6f;

        /// <summary>A preset for one difficulty level; every number multiplies Normal.</summary>
        [Serializable]
        public class Difficulty
        {
            public string name = "Normal";
            public string description = "";
            [Tooltip("Spawn rate and the cap on aliens alive at once.")]
            public float aliens = 1f;
            public float alienDamage = 1f;
            public float income = 1f;
            [Tooltip("Seconds for each day shift before the night starts on its own; 0 = no clock.")]
            public float dayClockSeconds;
        }

        /// <summary>One night's moon.</summary>
        [Serializable]
        public class Moon
        {
            [Range(0f, 1f)] public float brightness = 1f;
            [Tooltip("When it sets, as a share of the night (1 = up all night, 0 = no moon).")]
            [Range(0f, 1f)] public float setsAt = 1f;
        }

        /// <summary>A night's moon. Nights past the list (the endless shift) start it over, like a moon cycle, so they
        /// aren't all moonless like the last night.</summary>
        public Moon MoonOn(int night) => moons == null || moons.Length == 0 ? new Moon() : moons[Mathf.Max(0, night - 1) % moons.Length];

        /// <summary>
        /// The moon's brightness on a night in this weather: rain and storms cover it. 0 when there's no moon.
        /// </summary>
        public float MoonBrightness(int night, NightWeather.Kind weather)
        {
            var moon = MoonOn(night);
            if (moon.setsAt <= 0f)
            {
                return 0f;
            }
            bool clouds = weather == NightWeather.Kind.Rain || weather == NightWeather.Kind.Storm;
            return moon.brightness * (clouds ? cloudCover : 1f);
        }

        /// <summary>A dark night for hazard pay: no moon, or one hidden by rain or a storm.</summary>
        public bool MoonlessNight(int night, NightWeather.Kind weather) =>
            MoonOn(night).setsAt <= 0f || MoonOn(night).brightness <= 0f || MoonBrightness(night, weather) < 0.2f;

        /// <summary>The nights with a power cut, rolled once a campaign (see the Power cut settings).</summary>
        public List<int> RollPowerCuts()
        {
            var nights = new List<int>();
            int first = UnityEngine.Random.Range(powerCutFirstFrom, powerCutFirstTo + 1);
            nights.Add(first);
            if (UnityEngine.Random.value < powerCutSecondChance && first + 2 <= powerCutLastNight)
            {
                nights.Add(UnityEngine.Random.Range(first + 2, powerCutLastNight + 1));
            }
            return nights;
        }

        /// <summary>A marine's portrait and in-game sprite, tied to their name.</summary>
        [Serializable]
        public class MarineLook
        {
            public string name;
            public Sprite portrait;
            [Tooltip("Index into the squad's marine sprites (marine_1 = 0).")]
            public int look;
        }

        /// <summary>Points for a run on the high score lists.</summary>
        [Serializable]
        public class Scoring
        {
            public int perNight = 250;
            public int perColonist = 100;
            public int perKill = 2;
            [Tooltip("Each marine who comes home (won campaigns only).")]
            public int perMarine = 300;
            public int evacuated = 3000;
            [Tooltip("Taken off for each lost night retried (the score never goes below 0).")]
            public int perRetry = 500;
            [Tooltip("Taken off each time the generator is blown up.")]
            public int perGeneratorLost = 250;
            [Tooltip("A won campaign with the story's quest finished (the cold store exposed).")]
            public int questComplete = 1500;
        }

        /// <summary>A level's preset, from the co-op table while two players are in (one step easier).</summary>
        public Difficulty DifficultyFor(int level, bool coop)
        {
            var table = coop && coopDifficulties != null && coopDifficulties.Length > 0 ? coopDifficulties : difficulties;
            return table[Mathf.Clamp(level, 0, table.Length - 1)];
        }

        /// <summary>A marine's look by surname, so it stays theirs when they're promoted ("Pvt. Moreno" → "Cpl. Moreno").</summary>
        public MarineLook LookFor(string name) => Array.Find(looks, l => CampaignState.Surname(l.name) == CampaignState.Surname(name));

        /// <summary>Chance of bad weather on a night.</summary>
        public float BadWeatherChance(int night) => night < badWeatherFrom ? 0f
            : Mathf.Lerp(badWeatherFirstChance, badWeatherLastChance, Mathf.InverseLerp(badWeatherFrom, badWeatherFullAt, night));

        /// <summary>How many Grabbers come on a night.</summary>
        public int SnatchersOn(int night, int lastNight) => night < snatcherFirstNight ? 0
            : Mathf.RoundToInt(Mathf.Lerp(snatchersFirst, snatchersLast, Mathf.InverseLerp(snatcherFirstNight, lastNight, night)));

        // ---------- Sunset and dawn ----------

        /// <summary>Minutes after midnight of a "HH:MM" time.</summary>
        static int Minutes(string time)
        {
            var parts = time.Split(':');
            return parts.Length == 2 && int.TryParse(parts[0], out int h) && int.TryParse(parts[1], out int m) ? h * 60 + m : 0;
        }

        static string Pick(string[] list, int night) => list[Mathf.Clamp(night - 1, 0, list.Length - 1)];

        /// <summary>Tonight's sunset, in minutes after midnight.</summary>
        public int SunsetMinutes(int night) => Minutes(Pick(sunset, night));

        /// <summary>The morning's sunrise, in minutes after midnight.</summary>
        public int SunriseMinutes(int night) => Minutes(Pick(sunrise, night));

        /// <summary>Minutes of darkness from tonight's sunset to the next sunrise.</summary>
        public int DarkMinutes(int night) => ((SunriseMinutes(night) - SunsetMinutes(night)) % 1440 + 1440) % 1440;

        /// <summary>Real seconds of tonight's shift: night 1's length, scaled by how much longer tonight is.</summary>
        public float NightSeconds(int night) => nightSecondsBase * DarkMinutes(night) / Mathf.Max(1, DarkMinutes(1));

        /// <summary>"19:37" for minutes after midnight (wrapping past midnight).</summary>
        public static string ClockText(int minutes)
        {
            minutes = (minutes % 1440 + 1440) % 1440;
            return $"{minutes / 60:00}:{minutes % 60:00}";
        }
    }
}
