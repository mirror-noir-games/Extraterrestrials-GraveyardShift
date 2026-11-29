using System;
using UnityEngine;

namespace GraveyardShift.Marines
{
    /// <summary>
    /// The traits a marine can have: one strength each, and about half also have a flaw. Rolled at New campaign and
    /// when hiring (see CampaignSettings.flawChance). Every number is a multiplier on the marine's normal value.
    /// </summary>
    [CreateAssetMenu(menuName = "Graveyard Shift/Traits", fileName = "Traits")]
    public class TraitList : ScriptableObject
    {
        [Serializable]
        public class Trait
        {
            [Tooltip("Stable id used in saves.")]
            public string id;
            public string displayName;
            [Tooltip("Shown on the Squad page.")]
            public string description;
            [Tooltip("A flaw rather than a strength.")]
            public bool flaw;
            public float health = 1f;
            public float moveSpeed = 1f;
            [Tooltip("Weapon spread.")]
            public float spread = 1f;
            [Tooltip("Reload time.")]
            public float reload = 1f;
            [Tooltip("Ammo used per shot.")]
            public float ammo = 1f;
            [Tooltip("How far the marine sees and engages (also in fog).")]
            public float sight = 1f;
            [Tooltip("AI aim error.")]
            public float aimError = 1f;
            [Tooltip("With no other marine within panicRadius: aim error x panicAimError and calls for help at fewer aliens.")]
            public bool panicsAlone;
            public float panicRadius = 6f;
            public float panicAimError = 2f;
            [Tooltip("Heals other marines within medicRadius by this much per second.")]
            public float medicHealPerSecond;
            public float medicRadius = 3f;
        }

        public Trait[] traits =
        {
            new() { id = "steady", displayName = "Steady aim", description = "Tighter spread, better aim.", spread = 0.6f, aimError = 0.6f },
            new() { id = "fastreload", displayName = "Fast reload", description = "Reloads 35% faster.", reload = 0.65f },
            new() { id = "tough", displayName = "Tough", description = "+25% health.", health = 1.25f },
            new() { id = "quick", displayName = "Quick", description = "Moves 15% faster.", moveSpeed = 1.15f },
            new() { id = "sharpeyes", displayName = "Sharp eyes", description = "Sees and engages 25% farther, also in fog.", sight = 1.25f },
            new() { id = "thrifty", displayName = "Thrifty", description = "Uses 20% less ammo.", ammo = 0.8f },
            new() { id = "medic", displayName = "Medic", description = "Heals marines nearby, 2 HP a second.", medicHealPerSecond = 2f },
            new() { id = "panics", displayName = "Panics alone", flaw = true, description = "Worse aim and calls for help sooner with no marine within 6 tiles.", panicsAlone = true },
            new() { id = "slow", displayName = "Slow", flaw = true, description = "Moves 15% slower.", moveSpeed = 0.85f },
            new() { id = "shaky", displayName = "Shaky aim", flaw = true, description = "40% wider spread.", spread = 1.4f, aimError = 1.4f },
            new() { id = "wasteful", displayName = "Wasteful", flaw = true, description = "Uses 20% more ammo.", ammo = 1.2f },
            new() { id = "fragile", displayName = "Fragile", flaw = true, description = "20% less health.", health = 0.8f },
        };

        public Trait Find(string id) => string.IsNullOrEmpty(id) ? null : Array.Find(traits, t => t.id == id);

        /// <summary>A random strength, and a flaw with <paramref name="flawChance"/>.</summary>
        public (string strength, string flaw) Roll(float flawChance)
        {
            var strengths = Array.FindAll(traits, t => !t.flaw);
            var flaws = Array.FindAll(traits, t => t.flaw);
            string strength = strengths.Length > 0 ? strengths[UnityEngine.Random.Range(0, strengths.Length)].id : "";
            string flaw = flaws.Length > 0 && UnityEngine.Random.value < flawChance ? flaws[UnityEngine.Random.Range(0, flaws.Length)].id : "";
            return (strength, flaw);
        }
    }
}
