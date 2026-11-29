using System.Collections.Generic;
using UnityEngine;

namespace GraveyardShift.World
{
    /// <summary>
    /// For every walkable cell of the colony grid, the direction to walk to reach a goal along the shortest path.
    /// One field serves every alien heading for the same goal, which keeps big swarms cheap.
    /// </summary>
    public class FlowField
    {
        const int Unreached = int.MaxValue;

        static readonly Vector2Int[] s_orthogonal = { Vector2Int.right, Vector2Int.left, Vector2Int.up, Vector2Int.down };

        readonly ColonyGrid _grid;
        readonly int[] _distance;
        readonly Vector2[] _direction;
        readonly Queue<int> _frontier = new();

        public FlowField(ColonyGrid grid)
        {
            _grid = grid;
            _distance = new int[grid.Width * grid.Height];
            _direction = new Vector2[grid.Width * grid.Height];
        }

        public Vector2 DirectionAt(Vector2 worldPosition)
        {
            var cell = _grid.WorldToCell(worldPosition);
            return _grid.InBounds(cell) ? _direction[_grid.Index(cell)] : Vector2.zero;
        }

        public void Build(IEnumerable<Vector2Int> goals)
        {
            System.Array.Fill(_distance, Unreached);
            _frontier.Clear();
            foreach (var goal in goals)
            {
                if (_grid.IsWalkable(goal))
                {
                    _distance[_grid.Index(goal)] = 0;
                    _frontier.Enqueue(_grid.Index(goal));
                }
            }

            // Breadth-first search over the walkable cells.
            while (_frontier.Count > 0)
            {
                int index = _frontier.Dequeue();
                var cell = _grid.CellOf(index);
                foreach (var step in s_orthogonal)
                {
                    var next = cell + step;
                    if (_grid.IsWalkable(next) && _distance[_grid.Index(next)] == Unreached)
                    {
                        _distance[_grid.Index(next)] = _distance[index] + 1;
                        _frontier.Enqueue(_grid.Index(next));
                    }
                }
            }

            // Point each cell at its closest neighbour, diagonals included when both sides are open.
            for (int y = 0; y < _grid.Height; y++)
            {
                for (int x = 0; x < _grid.Width; x++)
                {
                    var cell = new Vector2Int(x, y);
                    int index = _grid.Index(cell);
                    _direction[index] = Vector2.zero;
                    if (_distance[index] == Unreached || _distance[index] == 0)
                    {
                        continue;
                    }

                    int best = _distance[index];
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            if (dx == 0 && dy == 0)
                            {
                                continue;
                            }
                            var next = new Vector2Int(x + dx, y + dy);
                            if (!_grid.IsWalkable(next))
                            {
                                continue;
                            }
                            if (dx != 0 && dy != 0 && (!_grid.IsWalkable(new Vector2Int(x + dx, y)) || !_grid.IsWalkable(new Vector2Int(x, y + dy))))
                            {
                                continue;
                            }
                            int d = _distance[_grid.Index(next)];
                            if (d < best)
                            {
                                best = d;
                                _direction[index] = new Vector2(dx, dy).normalized;
                            }
                        }
                    }
                }
            }
        }
    }
}
