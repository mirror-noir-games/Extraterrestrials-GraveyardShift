using System.Collections.Generic;
using GraveyardShift.Marines;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace GraveyardShift.World
{
    /// <summary>
    /// The colony map as a walkability grid, read from the tilemaps at startup, plus the flow fields aliens follow:
    /// one to the shelter and one per marine, rebuilt when that marine moves to another cell.
    /// </summary>
    public class ColonyGrid : MonoBehaviour
    {
        [SerializeField] Tilemap _ground;
        [Tooltip("Tilemaps whose tiles block walking (walls, crates, fence).")]
        [SerializeField] Tilemap[] _blocking;
        [Tooltip("The map's own cells. The ground tilemap also has a band of open ground around the map for wide views; " +
                 "the grid, the camera and the day map stay inside this area. Empty: the whole ground tilemap.")]
        [SerializeField] RectInt _mapArea;

        public static ColonyGrid Instance { get; private set; }

        BoundsInt _bounds;
        bool[] _walkable;
        readonly Dictionary<Marine, (FlowField field, Vector2Int cell)> _marineFields = new();
        readonly Dictionary<Vector2Int, FlowField> _pointFields = new();
        readonly Dictionary<Object, (FlowField field, Vector2Int cell)> _movingFields = new();

        public int Width => _bounds.size.x;
        public int Height => _bounds.size.y;
        public FlowField ShelterField { get; private set; }

        /// <summary>The map's area in world space (without the open ground around it), for clamping the camera and
        /// framing the day map.</summary>
        public Rect WorldRect
        {
            get
            {
                Vector3 min = _ground.CellToWorld(_bounds.min);
                Vector3 max = _ground.CellToWorld(_bounds.max);
                return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
            }
        }

        void Awake()
        {
            Instance = this;
            _ground.CompressBounds();
            _bounds = _ground.cellBounds;
            if (_mapArea.width > 0 && _mapArea.height > 0)
            {
                var min = Vector3Int.Max(_bounds.min, new Vector3Int(_mapArea.xMin, _mapArea.yMin, _bounds.zMin));
                var max = Vector3Int.Min(_bounds.max, new Vector3Int(_mapArea.xMax, _mapArea.yMax, _bounds.zMax));
                _bounds = new BoundsInt(min, max - min);
            }
            _walkable = new bool[Width * Height];

            Physics2D.SyncTransforms();
            for (int y = 0; y < Height; y++)
            {
                for (int x = 0; x < Width; x++)
                {
                    var tileCell = new Vector3Int(_bounds.xMin + x, _bounds.yMin + y, 0);
                    bool walkable = _ground.HasTile(tileCell);
                    foreach (var blocking in _blocking)
                    {
                        walkable &= !blocking.HasTile(tileCell);
                    }
                    if (walkable && Physics2D.OverlapBox(_ground.GetCellCenterWorld(tileCell), Vector2.one * 0.9f, 0f, GameLayers.StructureMask))
                    {
                        walkable = false;
                    }
                    // A lamp post's foot (a round collider on the fence layer, not a tile): its cell is closed, so the
                    // marines' flow fields lead round it rather than into it. The smaller box keeps the cell beside it
                    // open (the foot reaches a few hundredths into it).
                    if (walkable && Physics2D.OverlapBox(_ground.GetCellCenterWorld(tileCell), Vector2.one * 0.8f, 0f, 1 << GameLayers.Fence))
                    {
                        walkable = false;
                    }
                    _walkable[x + y * Width] = walkable;
                }
            }

            ShelterField = new FlowField(this);
            if (Shelter.Instance != null)
            {
                ShelterField.Build(CellsAround(Shelter.Instance.Bounds));
            }
        }

        void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        public FlowField FieldTowards(Marine marine)
        {
            var cell = NearestWalkable(WorldToCell(marine.Position));
            if (!_marineFields.TryGetValue(marine, out var entry))
            {
                entry = (new FlowField(this), new Vector2Int(int.MinValue, int.MinValue));
            }
            if (entry.cell != cell)
            {
                entry.field.Build(new[] { cell });
                entry.cell = cell;
                _marineFields[marine] = entry;
            }
            return entry.field;
        }

        /// <summary>
        /// A field toward something that moves (a Bruiser its escorts fall behind): one field per <paramref name="key"/>,
        /// rebuilt when the point enters another cell, so a moving goal doesn't leave a field behind on every cell.
        /// </summary>
        public FlowField FieldTowardsMoving(Object key, Vector2 point)
        {
            var cell = NearestWalkable(WorldToCell(point));
            if (!_movingFields.TryGetValue(key, out var entry))
            {
                entry = (new FlowField(this), new Vector2Int(int.MinValue, int.MinValue));
            }
            if (entry.cell != cell)
            {
                entry.field.Build(new[] { cell });
                entry.cell = cell;
                _movingFields[key] = entry;
            }
            return entry.field;
        }

        /// <summary>A field toward a fixed point, such as a marine's post. Built once per cell and kept.</summary>
        public FlowField FieldTowards(Vector2 point)
        {
            var cell = NearestWalkable(WorldToCell(point));
            if (!_pointFields.TryGetValue(cell, out var field))
            {
                field = new FlowField(this);
                field.Build(new[] { cell });
                _pointFields[cell] = field;
            }
            return field;
        }

        /// <summary>
        /// Changes whether map cells can be walked (a fence breach opening or being mended) and rebuilds the flow
        /// fields that depend on it.
        /// </summary>
        public void SetWalkable(IEnumerable<Vector2Int> mapCells, bool walkable)
        {
            foreach (var mapCell in mapCells)
            {
                var cell = new Vector2Int(mapCell.x - _bounds.xMin, mapCell.y - _bounds.yMin);
                if (InBounds(cell))
                {
                    _walkable[Index(cell)] = walkable;
                }
            }
            _pointFields.Clear();
            _marineFields.Clear();
            _movingFields.Clear();
            if (Shelter.Instance != null)
            {
                ShelterField.Build(CellsAround(Shelter.Instance.Bounds));
            }
        }

        public Vector2Int WorldToCell(Vector2 world)
        {
            var cell = _ground.WorldToCell(world);
            return new Vector2Int(cell.x - _bounds.xMin, cell.y - _bounds.yMin);
        }

        public bool InBounds(Vector2Int cell) => cell.x >= 0 && cell.y >= 0 && cell.x < Width && cell.y < Height;
        public bool IsWalkable(Vector2Int cell) => InBounds(cell) && _walkable[Index(cell)];
        public int Index(Vector2Int cell) => cell.x + cell.y * Width;
        public Vector2Int CellOf(int index) => new(index % Width, index / Width);

        Vector2Int NearestWalkable(Vector2Int cell)
        {
            if (IsWalkable(cell))
            {
                return cell;
            }
            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    var next = cell + new Vector2Int(dx, dy);
                    if (IsWalkable(next))
                    {
                        return next;
                    }
                }
            }
            return cell;
        }

        /// <summary>The walkable cells touching a world-space area, used as goals around the shelter.</summary>
        IEnumerable<Vector2Int> CellsAround(Bounds area)
        {
            var min = WorldToCell(area.min) - Vector2Int.one;
            var max = WorldToCell(area.max - new Vector3(0.01f, 0.01f)) + Vector2Int.one;
            for (int y = min.y; y <= max.y; y++)
            {
                for (int x = min.x; x <= max.x; x++)
                {
                    var cell = new Vector2Int(x, y);
                    if (IsWalkable(cell))
                    {
                        yield return cell;
                    }
                }
            }
        }
    }
}
