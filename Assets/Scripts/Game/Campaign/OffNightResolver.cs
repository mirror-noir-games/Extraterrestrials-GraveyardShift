using System.Collections.Generic;
using UnityEngine;

namespace GraveyardShift.Campaign
{
    /// <summary>
    /// Works out a night the player rests through: compares the colony's defence (marines by health, turrets) with
    /// the night's threat and turns the difference into damage, injuries, losses and a report. Resting always costs
    /// a little more than playing the night would.
    /// </summary>
    public static class OffNightResolver
    {
        public struct Result
        {
            public float shelterDamage, generatorDamage;
            public int kills, ammoUsed;
            /// <summary>Colonists the night's Grabbers got away with.</summary>
            public int taken;
            public List<int> wreckedTurrets;
            public List<string> fallen;
        }

        /// <param name="shelterMax">The shelter's health before upgrades, so a reinforced shelter isn't hit harder.</param>
        /// <param name="generatorMax">The generator's health before upgrades.</param>
        public static Result Resolve(CampaignState state, CampaignSettings settings, int turretCount, float shelterMax, float generatorMax)
        {
            var result = new Result { wreckedTurrets = new List<int>(), fallen = new List<string>() };

            // As many aliens as a played night of this number would bring (the night pacing).
            int expected = settings.pacing != null ? settings.pacing.For(state.night).expectedAliens : Mathf.RoundToInt(70f * (1f + settings.spawnIncreasePerNight * (state.night - 1)));
            float threat = (settings.restBaseThreat + settings.restThreatPerAlien * expected) * settings.DifficultyFor(state.difficulty, Marines.CoopPlayers.IsCoop || Aliens.AlienSpawner.SimulatedCoop).aliens;
            if (state.endless && state.night > settings.nights)
            {
                // The endless shift grows past the last night, as a played night does.
                threat *= 1f + settings.endlessGrowth * (state.night - settings.nights);
            }
            // Fog and storms: the turrets see less.
            var weather = (World.NightWeather.Kind)state.weather;
            if (weather == World.NightWeather.Kind.Fog || weather == World.NightWeather.Kind.Storm)
            {
                threat *= settings.restBadWeatherPenalty;
            }
            float defence = turretCount * settings.restTurretStrength;
            foreach (var marine in state.marines)
            {
                if (marine.alive)
                {
                    defence += marine.health / CampaignState.MaxHealth(settings, marine);
                }
            }
            // Below 1 the colony is outmatched; nobody being there to switch between posts costs extra.
            float ratio = defence / Mathf.Max(0.1f, threat) / settings.restPenalty;
            float pressure = Mathf.Clamp(1.4f - ratio, 0f, 2f);

            // The reinforced shelter's plating takes its share here too.
            float plating = state.shelterReinforced ? settings.shelterPlating : 1f;
            result.shelterDamage = Mathf.Min(state.shelterHealth, shelterMax * plating * (0.05f + 0.35f * pressure) * Random.Range(0.8f, 1.2f));
            // Never below the floor: the generator isn't destroyed on a rested night (nor hurt when it's already down).
            result.generatorDamage = state.night >= 3
                ? Mathf.Clamp(generatorMax * (0.03f + 0.25f * pressure) * Random.Range(0.6f, 1.2f), 0f,
                    Mathf.Max(0f, state.generatorHealth - generatorMax * settings.restGeneratorFloor))
                : 0f;
            result.kills = Mathf.RoundToInt(expected * 0.85f * Random.Range(0.9f, 1.1f));
            result.ammoUsed = Mathf.Min(state.ammo, Mathf.RoundToInt(result.kills * 4f));

            foreach (var marine in state.marines)
            {
                if (!marine.alive)
                {
                    continue;
                }
                marine.health -= settings.marineMaxHealth * Random.Range(0.1f, 0.3f + 0.4f * pressure);
                // Early rested nights only wound: nobody dies while the player is still finding their feet.
                if (state.night <= settings.restSafeNights)
                {
                    marine.health = Mathf.Max(marine.health, settings.marineMaxHealth * 0.15f);
                    continue;
                }
                if (marine.health <= 0f || Random.value < 0.25f * pressure)
                {
                    marine.alive = false;
                    marine.health = 0f;
                    result.fallen.Add(marine.name);
                }
            }

            // Grabbers: the turrets stop some of them, pressure lets more through.
            int snatchers = settings.SnatchersOn(state.night, settings.nights);
            for (int i = 0; i < snatchers; i++)
            {
                if (Random.value < 0.35f + 0.25f * pressure - 0.08f * turretCount)
                {
                    result.taken++;
                }
            }

            // Bruisers (from night 3) go for the turrets.
            if (state.night >= 3)
            {
                foreach (int spot in state.turrets)
                {
                    if (Random.value < 0.08f + 0.2f * pressure)
                    {
                        result.wreckedTurrets.Add(spot);
                    }
                }
            }
            return result;
        }
    }
}
