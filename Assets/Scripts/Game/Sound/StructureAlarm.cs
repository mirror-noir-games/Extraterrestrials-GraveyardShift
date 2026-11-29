using GraveyardShift.Combat;
using UnityEngine;

namespace GraveyardShift.Sound
{
    /// <summary>
    /// Sounds the klaxon when a vital structure (the shelter, the generator) takes damage during a night, with the hit
    /// itself (a blow on the shelter's walls, sparks at the generator, the generator going down).
    /// </summary>
    public static class StructureAlarm
    {
        static readonly System.Collections.Generic.Dictionary<Transform, float> s_lastHit = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_lastHit.Clear();
            // The scene reloads after every night: its structures go with it.
            UnityEngine.SceneManagement.SceneManager.sceneUnloaded -= OnSceneUnloaded;
            UnityEngine.SceneManagement.SceneManager.sceneUnloaded += OnSceneUnloaded;
        }

        static void OnSceneUnloaded(UnityEngine.SceneManagement.Scene scene) => s_lastHit.Clear();

        /// <summary>When this structure was last hit during combat (or -infinity), for the squad's automatic helping.</summary>
        public static float LastHitAt(Transform at) => at != null && s_lastHit.TryGetValue(at, out float t) ? t : float.NegativeInfinity;

        public static void Watch(Health health, Transform at)
        {
            float last = health.Current;
            health.Changed += h =>
            {
                bool hit = h.Current < last;
                last = h.Current;
                var night = NightController.Instance;
                if (hit && night != null && night.IsCombatActive)
                {
                    s_lastHit[at] = Time.time;
                    GameAudio.RaiseStructureAlarm(at.position);
                    // The blow itself: the shelter's walls, the generator's sparks, and the generator going down.
                    var library = GameAudio.Library;
                    bool shelter = World.Shelter.Instance != null && at == World.Shelter.Instance.transform;
                    if (library != null)
                    {
                        GameAudio.Play(shelter ? library.shelterHit : h.IsDead ? library.generatorDown : library.generatorDamage, at.position);
                    }
                }
            };
        }

        /// <summary>Only records when this structure is hit during combat (no klaxon, no sound), for turrets.</summary>
        public static void Track(Health health, Transform at)
        {
            float last = health.Current;
            health.Changed += h =>
            {
                bool hit = h.Current < last;
                last = h.Current;
                var night = NightController.Instance;
                if (hit && night != null && night.IsCombatActive)
                {
                    s_lastHit[at] = Time.time;
                }
            };
        }
    }
}
