using GraveyardShift.Campaign;
using UnityEngine;

namespace GraveyardShift.World
{
    /// <summary>
    /// The Level 2 building upgrades bought on the day shift: the reinforced shelter (more health, and its plating
    /// takes a share of every hit, so fewer colonists are lost) and the shielded generator (more health, and a backup
    /// battery keeps turrets and lights at full strength down to a lower line). Applied to the scene's buildings, with
    /// the steel plating and battery box laid over their sprites.
    /// </summary>
    public static class BuildingUpgrades
    {
        // Each scene's buildings are read once, before an upgrade raises their health (the scene reloads every night).
        static Shelter _shelter;
        static Generator _generator;
        static float _shelterBase, _generatorBase;

        /// <summary>The shelter's health before any upgrade (the scene's value).</summary>
        public static float ShelterBase
        {
            get
            {
                if (Shelter.Instance != _shelter)
                {
                    _shelter = Shelter.Instance;
                    _shelterBase = _shelter != null ? _shelter.Health.Max : 0f;
                }
                return _shelterBase;
            }
        }

        /// <summary>The generator's health before any upgrade (the scene's value).</summary>
        public static float GeneratorBase
        {
            get
            {
                if (Generator.Instance != _generator)
                {
                    _generator = Generator.Instance;
                    _generatorBase = _generator != null ? _generator.Health.Max : 0f;
                }
                return _generatorBase;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            _shelter = null;
            _generator = null;
        }

        public static float ShelterMax(CampaignState state, CampaignSettings settings) =>
            ShelterBase + (state != null && state.shelterReinforced ? settings.shelterUpgradeHealth : 0f);

        public static float GeneratorMax(CampaignState state, CampaignSettings settings) =>
            GeneratorBase + (state != null && state.generatorShielded ? settings.generatorUpgradeHealth : 0f);

        /// <summary>Sets both buildings' health limit, plating, battery line and overlay from the campaign.</summary>
        public static void Apply(CampaignState state, CampaignSettings settings)
        {
            _ = ShelterBase;
            _ = GeneratorBase;
            var shelter = Shelter.Instance;
            if (shelter != null)
            {
                float current = shelter.Health.Current;
                shelter.Health.ResetHealth(ShelterMax(state, settings));
                shelter.Health.SetCurrent(current);
                shelter.Health.DamageScale = state.shelterReinforced ? settings.shelterPlating : 1f;
                ShowOverlay(shelter.transform, state.shelterReinforced);
            }
            var generator = Generator.Instance;
            if (generator != null)
            {
                float current = generator.Health.Current;
                generator.Health.ResetHealth(GeneratorMax(state, settings));
                generator.Health.SetCurrent(current);
                generator.DegradedBelow = state.generatorShielded ? settings.generatorBatteryLine : 0.5f;
                generator.HasBattery = state.generatorShielded;
                ShowOverlay(generator.transform, state.generatorShielded);
            }
        }

        /// <summary>The "Upgrade" sprite the scene builder lays over the building, hidden until bought.</summary>
        static void ShowOverlay(Transform building, bool on)
        {
            var overlay = building.Find("Sprite/Upgrade");
            if (overlay != null)
            {
                overlay.gameObject.SetActive(on);
            }
        }
    }
}
