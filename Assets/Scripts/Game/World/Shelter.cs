using GraveyardShift.Combat;
using GraveyardShift.Sound;
using UnityEngine;

namespace GraveyardShift.World
{
    /// <summary>The colonists' shelter. Aliens attack it when no marine is near; if it falls, the night is lost.</summary>
    // Before ColonyGrid, which builds the shelter's flow field in Awake.
    [DefaultExecutionOrder(-100)]
    [RequireComponent(typeof(Health), typeof(Collider2D))]
    public class Shelter : MonoBehaviour
    {
        public static Shelter Instance { get; private set; }

        Collider2D _collider;

        public Health Health { get; private set; }
        public Bounds Bounds => _collider.bounds;

        void Awake()
        {
            Instance = this;
            Health = GetComponent<Health>();
            _collider = GetComponent<Collider2D>();
            StructureAlarm.Watch(Health, transform);
        }

        void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        public Vector2 ClosestPoint(Vector2 from) => _collider.ClosestPoint(from);
    }
}
