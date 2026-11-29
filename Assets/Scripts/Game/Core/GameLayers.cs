using UnityEngine;

namespace GraveyardShift
{
    /// <summary>Physics layers set up in the project's Tags and Layers settings.</summary>
    public static class GameLayers
    {
        public const int Walls = 6;
        public const int Marines = 7;
        public const int Aliens = 8;
        public const int Structures = 9;
        public const int Fence = 10;
        /// <summary>Invisible walls in the gates: they stop marines leaving the colony, nothing else.</summary>
        public const int GateBarrier = 11;
        /// <summary>Small props (single barrels and crates): they block walking, but shots fly over them and a
        /// rolling marine goes over them.</summary>
        public const int Props = 12;
        public static readonly int PropsMask = 1 << Props;

        /// <summary>What bullets hit: they fly over the chain-link fence.</summary>
        /// <summary>What stops a projectile: walls, aliens and structures (the shelter and generator block shots
        /// without taking damage; turrets let them pass, see <see cref="StopsProjectiles"/>).</summary>
        public static readonly int ProjectileHitMask = (1 << Walls) | (1 << Aliens) | (1 << Structures);

        /// <summary>
        /// Whether a collider on the projectile mask stops a shot. Turrets don't, so marines can fire past them; the
        /// shelter and generator do, like the other buildings.
        /// </summary>
        public static bool StopsProjectiles(UnityEngine.Collider2D collider) =>
            collider.GetComponentInParent<GraveyardShift.World.Turret>() == null && collider.GetComponent<GraveyardShift.World.FenceBreaches.Section>() == null;
        public static readonly int AlienMask = 1 << Aliens;
        public static readonly int StructureMask = 1 << Structures;

        /// <summary>Gate barriers collide with marines only, so aliens still come through the gates.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void SetUpGateBarrier()
        {
            for (int layer = 0; layer < 32; layer++)
            {
                Physics2D.IgnoreLayerCollision(GateBarrier, layer, layer != Marines);
            }
        }
    }
}
