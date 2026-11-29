using System.Collections.Generic;
using GraveyardShift.Combat;
using UnityEngine;

namespace GraveyardShift.World
{
    /// <summary>Something aliens can wreck: the shelter, the generator, turrets. Bruisers go for the nearest one.</summary>
    [RequireComponent(typeof(Health), typeof(Collider2D))]
    public class Structure : MonoBehaviour
    {
        static readonly List<Structure> s_all = new();

        public static IReadOnlyList<Structure> All => s_all;

        Collider2D _collider;

        public Health Health { get; private set; }
        public Bounds Bounds => _collider.bounds;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => s_all.Clear();

        void Awake()
        {
            Health = GetComponent<Health>();
            _collider = GetComponent<Collider2D>();
            IsFence = GetComponent<FenceBreaches.Section>() != null;
        }

        void OnEnable() => s_all.Add(this);
        void OnDisable() => s_all.Remove(this);

        public Vector2 ClosestPoint(Vector2 from) => _collider.ClosestPoint(from);

        /// <summary>A breakable fence section (FenceBreaches), not a building.</summary>
        public bool IsFence { get; private set; }

        /// <summary>The nearest structure that isn't destroyed, or null. Fence sections only count when asked for (an
        /// alien outside the fence); inside, they'd only lead an alien back out.</summary>
        public static Structure Nearest(Vector2 position, bool includeFence = false)
        {
            Structure nearest = null;
            float best = float.MaxValue;
            foreach (var structure in s_all)
            {
                if (structure.Health.IsDead || (structure.IsFence && !includeFence))
                {
                    continue;
                }
                float distance = ((Vector2)structure.transform.position - position).sqrMagnitude;
                if (distance < best)
                {
                    best = distance;
                    nearest = structure;
                }
            }
            return nearest;
        }
    }
}
