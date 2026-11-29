using System.Collections.Generic;
using UnityEngine;
#if ASTAR_PATHFINDING
using Pathfinding;
#endif

namespace GraveyardShift.Aliens
{
    /// <summary>
    /// One alien's way to its target with A*: asks for a path every so often (staggered, sooner if the target
    /// moves), follows the waypoints, and gets itself unstuck (repath and sidestep) if it stops making progress.
    /// Each path carries the alien's own route costs (AlienRouting.Orders: its route personality, alley preference,
    /// crowding and danger), and a flanking alien first goes round to a point on the far side of its target.
    /// Returns no direction when A* isn't available or there's no path yet, so the caller falls back to the flow
    /// field.
    /// </summary>
    public class AlienPathing
    {
        /// <summary>What the alien is heading for, which sets how much of its routing it uses.</summary>
        public enum Intent
        {
            /// <summary>A building or structure: the full routing, flanking included.</summary>
            Building,
            /// <summary>A marine: crowding (so they come from several sides) and a little of the personality.</summary>
            Marine,
            /// <summary>Back to its Bruiser: the shortest way.</summary>
            Follow,
            /// <summary>A Grabber running off with a colonist: the full routing, without flanking.</summary>
            Escape,
        }

        /// <summary>This alien's routing, given when it spawns (AlienRouting.Assign).</summary>
        public AlienRouting.Orders Orders;
        /// <summary>For AlienRouting's stats: 0 not seen yet, 1 outside the fence, 2 inside.</summary>
        public int Outside;

#if ASTAR_PATHFINDING
        readonly Seeker _seeker;
        readonly bool _wide;
        readonly RouteCost _cost = new();
        GraphMask? _graph;
        List<Vector3> _path;
        int _waypoint;
        float _nextRepath;
        Vector2 _pathTarget;
        Vector2 _progressFrom;
        float _progressCheck;
        Vector2 _sidestep;
        float _sidestepUntil;
        Vector2 _flankFor;
        Vector2 _flankPoint;
        bool _flankReady;
#endif

        public AlienPathing(GameObject alien, bool wide)
        {
#if ASTAR_PATHFINDING
            _seeker = alien.GetComponent<Seeker>();
            if (_seeker == null)
            {
                _seeker = alien.AddComponent<Seeker>();
            }
            _wide = wide;
#endif
        }

        /// <summary>Forget the old path, e.g. when a pooled alien spawns again.</summary>
        public void Reset()
        {
            Orders = default;
            Outside = 0;
#if ASTAR_PATHFINDING
            _path = null;
            _nextRepath = 0f;
            _sidestepUntil = 0f;
            _progressCheck = Time.time + 1f;
            _flankReady = false;
#endif
        }

        /// <summary>For the dev view: the path being followed and the point it's at (null without one).</summary>
        public IReadOnlyList<Vector3> CurrentPath
        {
            get
            {
#if ASTAR_PATHFINDING
                return _path;
#else
                return null;
#endif
            }
        }

        public int Waypoint
        {
            get
            {
#if ASTAR_PATHFINDING
                return _waypoint;
#else
                return 0;
#endif
            }
        }

        /// <summary>Going round to a flank point now (for the dev view).</summary>
        public bool Flanking => Orders.flankDirection != Vector2.zero;

        /// <summary>The direction to walk toward the target, or zero to fall back to the flow field.</summary>
        public Vector2 Direction(Vector2 position, Vector2 target, Intent intent = Intent.Follow)
        {
#if ASTAR_PATHFINDING
            if (!AlienNavigation.Available)
            {
                return Vector2.zero;
            }
            float now = Time.time;
            Vector2 goal = intent == Intent.Building ? FlankGoal(position, target, now) : target;
            if (now >= _nextRepath || (goal - _pathTarget).sqrMagnitude > 4f)
            {
                // A building doesn't move: its path is refreshed less often (crowding and danger still change).
                _nextRepath = now + (intent == Intent.Marine || intent == Intent.Follow ? Random.Range(0.5f, 0.9f) : Random.Range(1.2f, 2f));
                _pathTarget = goal;
                if (_seeker.IsDone())
                {
                    // Looked up on first use: the graphs only exist once the night has scanned them.
                    _graph ??= GraphMask.FromGraphName(_wide ? AlienNavigation.WideGraph : AlienNavigation.NormalGraph);
                    var path = ABPath.Construct(position, goal);
                    if (_cost.Set(Orders, intent))
                    {
                        path.traversalProvider = _cost;
                    }
                    _seeker.StartPath(path, OnPath, _graph.Value);
                }
            }
            if (now < _sidestepUntil)
            {
                return _sidestep;
            }
            // Stuck: barely moved for a second. Ask for a new path and step sideways for a moment.
            if (now >= _progressCheck)
            {
                if ((position - _progressFrom).sqrMagnitude < 0.04f && _path != null)
                {
                    _nextRepath = 0f;
                    Vector2 ahead = _waypoint < _path.Count ? (Vector2)_path[_waypoint] - position : goal - position;
                    _sidestep = (Vector2.Perpendicular(ahead).normalized * (Random.value < 0.5f ? 1f : -1f) - ahead.normalized * 0.3f).normalized;
                    _sidestepUntil = now + 0.35f;
                }
                _progressFrom = position;
                _progressCheck = now + 1f;
            }
            if (_path == null)
            {
                return Vector2.zero;
            }
            while (_waypoint < _path.Count - 1 && ((Vector2)_path[_waypoint] - position).sqrMagnitude < 0.16f)
            {
                _waypoint++;
            }
            Vector2 to = (Vector2)_path[_waypoint] - position;
            return to.sqrMagnitude > 0.0001f ? to.normalized : Vector2.zero;
#else
            return Vector2.zero;
#endif
        }

#if ASTAR_PATHFINDING
        /// <summary>
        /// A flanking alien heads for a point on its side of the target first. It comes straight in once it's there,
        /// once it's already close on that side, or when it runs out of time.
        /// </summary>
        Vector2 FlankGoal(Vector2 position, Vector2 target, float now)
        {
            var direction = Orders.flankDirection;
            if (direction == Vector2.zero)
            {
                return target;
            }
            if (now > Orders.flankUntil)
            {
                Orders.flankDirection = Vector2.zero;
                return target;
            }
            if (!_flankReady || (target - _flankFor).sqrMagnitude > 1f)
            {
                // Snapped to a walkable node of this alien's graph near the wanted point.
                _flankFor = target;
                _flankReady = true;
                Vector2 wanted = target + direction * Orders.flankCells + Orders.flankJitter;
                var constraint = NNConstraint.Default;
                constraint.graphMask = _graph ?? GraphMask.FromGraphName(_wide ? AlienNavigation.WideGraph : AlienNavigation.NormalGraph);
                var nearest = AstarPath.active != null ? AstarPath.active.GetNearest(wanted, constraint) : default;
                _flankPoint = nearest.node != null ? (Vector2)nearest.position : wanted;
            }
            Vector2 fromTarget = position - target;
            bool there = (position - _flankPoint).sqrMagnitude < 2.5f * 2.5f;
            bool closeOnThatSide = fromTarget.magnitude < Orders.flankCells * 0.8f && Vector2.Dot(fromTarget.normalized, direction) > 0.5f;
            if (there || closeOnThatSide)
            {
                Orders.flankDirection = Vector2.zero;
                return target;
            }
            return _flankPoint;
        }

        void OnPath(Path path)
        {
            if (path.error || path.vectorPath == null || path.vectorPath.Count == 0)
            {
                // No way to the flank point (it's somewhere closed off): go straight for the target instead.
                Orders.flankDirection = Vector2.zero;
                return;
            }
            // A copy: A* may reuse the path's own list once it's done with it.
            _path = new List<Vector3>(path.vectorPath);
            // Skip the first point: it's where the alien was when it asked.
            _waypoint = Mathf.Min(1, _path.Count - 1);
        }

        /// <summary>The alien's route costs, added to every grid node its path enters (read on the A* thread).</summary>
        sealed class RouteCost : ITraversalProvider
        {
            // One grid step of the half-cell graph in A*'s integer costs.
            const float Step = 500f;
            int _personality;
            float _detour, _alley, _crowd, _danger;

            /// <summary>Takes the weights for this intent; false when they're all zero (no provider needed).</summary>
            public bool Set(AlienRouting.Orders orders, Intent intent)
            {
                _personality = orders.personality;
                switch (intent)
                {
                    case Intent.Building:
                    case Intent.Escape:
                        _detour = orders.detour;
                        _alley = orders.alley;
                        _crowd = orders.crowd;
                        _danger = orders.danger;
                        break;
                    case Intent.Marine:
                        _detour = orders.detour * orders.chaseDetour;
                        _alley = orders.alley * 0.5f;
                        _crowd = orders.crowd;
                        _danger = 0f;
                        break;
                    default:
                        _detour = _alley = _crowd = _danger = 0f;
                        break;
                }
                return _detour > 0f || _alley != 0f || _crowd > 0f || _danger > 0f;
            }

            public bool CanTraverse(Path path, GraphNode node) => DefaultITraversalProvider.CanTraverse(path, node);

            public uint GetTraversalCost(Path path, GraphNode node)
            {
                uint cost = DefaultITraversalProvider.GetTraversalCost(path, node);
                if (node is GridNodeBase grid)
                {
                    float extra = AlienRouting.NodeCost(grid.NodeInGridIndex, _personality, _detour, _alley, _crowd, _danger);
                    if (extra > 0f)
                    {
                        cost += (uint)(extra * Step);
                    }
                }
                return cost;
            }
        }
#endif
    }
}
