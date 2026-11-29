using UnityEngine;
#if ASTAR_PATHFINDING
using Pathfinding;
#endif

namespace GraveyardShift.Aliens
{
    /// <summary>
    /// Sets up A* Pathfinding for the aliens when the asset is in the project: two 2D grid graphs over the map at
    /// half-cell resolution, one for normal aliens and one with wider clearance for the Bruiser, so it doesn't try
    /// gaps it can't fit through. Walls, the fence and structures block; the gate barriers don't (they only stop
    /// marines). Created in code, so the scene doesn't depend on the paid asset; without it, aliens keep using the
    /// flow fields in ColonyGrid.
    /// </summary>
    public static class AlienNavigation
    {
        public const string NormalGraph = "Aliens";
        public const string WideGraph = "Wide aliens";

        /// <summary>True when A* is in the project and the graphs are ready.</summary>
        public static bool Available { get; private set; }

        /// <summary>Builds the graphs (once per scene) and scans them, e.g. at the start of a night after turrets
        /// were built.</summary>
        public static void Scan(Rect map)
        {
#if ASTAR_PATHFINDING
            if (AstarPath.active == null)
            {
                var go = new GameObject("A* Pathfinding");
                var astar = go.AddComponent<AstarPath>();
                astar.scanOnStartup = false;
                astar.logPathResults = PathLog.None;
                AddGraph(astar, NormalGraph, map, 1.3f);
                AddGraph(astar, WideGraph, map, 2.6f);
            }
            Physics2D.SyncTransforms();
            AstarPath.active.Scan();
            Available = true;
#endif
        }

        /// <summary>Rescans part of the graphs after the map changed there (a fence breach).</summary>
        public static void UpdateArea(Bounds bounds)
        {
#if ASTAR_PATHFINDING
            if (Available && AstarPath.active != null)
            {
                AstarPath.active.UpdateGraphs(bounds);
            }
#endif
        }

#if ASTAR_PATHFINDING
        static void AddGraph(AstarPath astar, string name, Rect map, float diameterInNodes)
        {
            var graph = (GridGraph)astar.data.AddGraph(typeof(GridGraph));
            graph.name = name;
            graph.is2D = true;
            const float nodeSize = 0.5f;
            graph.SetDimensions(Mathf.CeilToInt(map.width / nodeSize), Mathf.CeilToInt(map.height / nodeSize), nodeSize);
            graph.center = new Vector3(map.center.x, map.center.y, 0f);
            graph.neighbours = NumNeighbours.Eight;
            graph.cutCorners = false;
            graph.collision.use2D = true;
            graph.collision.type = ColliderType.Sphere;
            graph.collision.diameter = diameterInNodes;
            graph.collision.heightCheck = false;
            graph.collision.mask = (1 << GameLayers.Walls) | (1 << GameLayers.Fence) | (1 << GameLayers.Structures) | (1 << GameLayers.Props);
        }
#endif
    }
}
