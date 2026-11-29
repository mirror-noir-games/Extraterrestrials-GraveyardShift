using UnityEngine;

namespace GraveyardShift
{
    /// <summary>
    /// Keeps a round body from snagging on a corner: paths go from cell to cell in straight lines, and a body standing
    /// half beside a crate or a building's corner would otherwise push straight into it and stop.
    /// </summary>
    public static class Steering
    {
        /// <summary>What a walker can catch on: walls, the fence, the shelter and generator, and small props.</summary>
        public static readonly int Obstacles = (1 << GameLayers.Walls) | (1 << GameLayers.Fence) | (1 << GameLayers.Structures) | (1 << GameLayers.Props);

        /// <summary>
        /// <paramref name="direction"/> (normalised), or, if something is right in the way, along its edge on the side
        /// that still heads the same way, with a little of the original direction kept. Head-on into something round
        /// (a lamp post) neither side heads the same way more than the other, and the pick flipped from frame to frame:
        /// the body shook on the spot (seen 2026-11-28). Then <paramref name="side"/> decides (+1 left, -1 right of the
        /// direction), one fixed side per walker (<see cref="SideOf"/>).
        /// </summary>
        public static Vector2 AroundCorners(Vector2 position, Vector2 direction, float radius, int mask, int side = 1)
        {
            if (direction.sqrMagnitude < 0.0001f)
            {
                return direction;
            }
            direction.Normalize();
            var hit = Physics2D.CircleCast(position, radius * 0.95f, direction, 0.2f, mask);
            if (hit.collider == null || hit.distance > 0.15f)
            {
                return direction;
            }
            Vector2 along = new(-hit.normal.y, hit.normal.x);
            float ahead = Vector2.Dot(along, direction);
            if (Mathf.Abs(ahead) < HeadOn)
            {
                Vector2 left = new(-direction.y, direction.x);
                if (Vector2.Dot(along, left) * side < 0f)
                {
                    along = -along;
                }
            }
            else if (ahead < 0f)
            {
                along = -along;
            }
            return (along + direction * 0.25f).normalized;
        }

        /// <summary>How square-on (the edge's share of the direction) counts as head-on.</summary>
        const float HeadOn = 0.3f;

        /// <summary>A walker's fixed side for going round something head-on: half go left, half right.</summary>
        public static int SideOf(Object walker) => (walker.GetHashCode() & 1) == 0 ? 1 : -1;
    }
}
