using System;
using System.Collections.Generic;
using GraveyardShift.Combat;
using GraveyardShift.Sound;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace GraveyardShift.World
{
    /// <summary>
    /// Fence breaches: fixed two-cell sections of the fence, near the spawn points and away from the gates, that
    /// Bruisers can smash open (from night 3, a few sections each night). A breakable section is a Structure with its
    /// own health, so a Bruiser outside the fence goes for it as the nearest thing to break; once it's down, the fence
    /// tiles there become rubble, aliens path through the gap, and a barrier only marines collide with keeps the squad
    /// inside. Breaches stay open (saved in the campaign) until they're mended on the day shift.
    /// </summary>
    public class FenceBreaches : MonoBehaviour
    {
        /// <summary>Marks a breakable fence section's collider: shots fly over it like over the fence.</summary>
        public class Section : MonoBehaviour
        {
            public int index;
        }

        [SerializeField] Tilemap _fence;
        [Tooltip("Where the rubble of an open breach is drawn (a tilemap that doesn't block).")]
        [SerializeField] Tilemap _rubble;
        [Tooltip("Fence tiles by neighbour mask (N=1, E=2, S=4, W=8), index 0 unused; for the posts next to a gap.")]
        [SerializeField] TileBase[] _fenceTiles = new TileBase[16];
        [SerializeField] TileBase[] _brokenHorizontal, _brokenVertical;
        [Tooltip("Each section's first cell; the second is the next cell along the fence.")]
        [SerializeField] Vector2Int[] _cells;
        [SerializeField] bool[] _vertical;
        [Tooltip("What the radio and the day shift call each section (\"north fence\").")]
        [SerializeField] string[] _names;
        [Tooltip("Which side of the colony each section is on: north, east, south, west (for the radio lines).")]
        [SerializeField] string[] _sides;
        [SerializeField] SoundEffect _crash;

        public static FenceBreaches Instance { get; private set; }

        /// <summary>A section was smashed open tonight (its index).</summary>
        public static event Action<int> Opened;

        readonly HashSet<int> _open = new();
        readonly List<Structure> _sections = new();
        readonly List<GameObject> _barriers = new();

        public IReadOnlyCollection<int> Open => _open;
        public int Count => _cells.Length;
        public int OpenedTonight { get; private set; }
        public string NameOf(int i) => _names[i];
        public string SideOf(int i) => _sides[i];
        public Vector2 CentreOf(int i) => (Vector2)_cells[i] + (_vertical[i] ? new Vector2(0.5f, 1f) : new Vector2(1f, 0.5f));

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Opened = null;

        void Awake()
        {
            Instance = this;
            for (int i = 0; i < _cells.Length; i++)
            {
                // The breakable part: a structure over the two fence cells, off until the night makes it breakable.
                var go = new GameObject($"Fence Section {i + 1}") { layer = GameLayers.Structures };
                go.transform.SetParent(transform, false);
                go.transform.position = CentreOf(i);
                var box = go.AddComponent<BoxCollider2D>();
                box.size = _vertical[i] ? new Vector2(1f, 2f) : new Vector2(2f, 1f);
                go.AddComponent<Section>().index = i;
                var health = go.AddComponent<Health>();
                int index = i;
                health.Died += _ => OpenSection(index, true);
                var structure = go.AddComponent<Structure>();
                _sections.Add(structure);
                structure.enabled = false;
                // The marine-only barrier for when it's open.
                var barrier = new GameObject($"Breach Barrier {i + 1}") { layer = GameLayers.GateBarrier };
                barrier.transform.SetParent(transform, false);
                barrier.transform.position = CentreOf(i);
                barrier.AddComponent<BoxCollider2D>().size = box.size;
                barrier.SetActive(false);
                _barriers.Add(barrier);
            }
        }

        void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        /// <summary>The saved breaches (day or night, at scene start): open, quietly.</summary>
        public void Restore(IEnumerable<int> saved)
        {
            foreach (int i in saved)
            {
                if (i >= 0 && i < _cells.Length)
                {
                    OpenSection(i, false);
                }
            }
        }

        /// <summary>
        /// Tonight's breakable sections: from the first breach night, some closed sections (more as the campaign goes
        /// on), as long as fewer than the most allowed are open.
        /// </summary>
        public void BeginNight(int night, int firstNight, int maxOpen, float sectionHealth)
        {
            OpenedTonight = 0;
            foreach (var structure in _sections)
            {
                structure.enabled = false;
            }
            if (night < firstNight)
            {
                return;
            }
            int breakable = Mathf.Min(1 + (night - firstNight) / 3, maxOpen - _open.Count);
            var closed = new List<int>();
            for (int i = 0; i < _cells.Length; i++)
            {
                if (!_open.Contains(i))
                {
                    closed.Add(i);
                }
            }
            for (int k = 0; k < breakable && closed.Count > 0; k++)
            {
                int pick = closed[UnityEngine.Random.Range(0, closed.Count)];
                closed.Remove(pick);
                _sections[pick].GetComponent<Health>().ResetHealth(sectionHealth);
                _sections[pick].enabled = true;
            }
        }

        void OpenSection(int i, bool announce)
        {
            if (!_open.Add(i))
            {
                return;
            }
            _sections[i].enabled = false;
            _sections[i].GetComponent<Collider2D>().enabled = false;
            _barriers[i].SetActive(true);
            foreach (var cell in CellsOf(i))
            {
                _fence.SetTile((Vector3Int)cell, null);
                var broken = _vertical[i] ? _brokenVertical : _brokenHorizontal;
                if (_rubble != null && broken != null && broken.Length > 0)
                {
                    _rubble.SetTile((Vector3Int)cell, broken[(cell.x + cell.y) % broken.Length]);
                }
            }
            RefreshAround(i);
            if (announce)
            {
                OpenedTonight++;
                GameAudio.Play(_crash, CentreOf(i));
                Opened?.Invoke(i);
            }
        }

        /// <summary>Mends a breach on the day shift: the fence back, the rubble gone.</summary>
        public bool Mend(int i)
        {
            if (!_open.Remove(i))
            {
                return false;
            }
            _barriers[i].SetActive(false);
            _sections[i].GetComponent<Collider2D>().enabled = true;
            foreach (var cell in CellsOf(i))
            {
                _fence.SetTile((Vector3Int)cell, _fenceTiles[15]);
                if (_rubble != null)
                {
                    _rubble.SetTile((Vector3Int)cell, null);
                }
            }
            RefreshAround(i);
            return true;
        }

        IEnumerable<Vector2Int> CellsOf(int i)
        {
            yield return _cells[i];
            yield return _cells[i] + (_vertical[i] ? Vector2Int.up : Vector2Int.right);
        }

        /// <summary>The posts on either side of a gap become end posts; colliders and the aliens' paths are updated.</summary>
        void RefreshAround(int i)
        {
            var cells = new List<Vector2Int>(CellsOf(i));
            var around = new List<Vector2Int>();
            foreach (var cell in cells)
            {
                around.Add(cell);
                around.Add(cell + Vector2Int.up);
                around.Add(cell + Vector2Int.down);
                around.Add(cell + Vector2Int.left);
                around.Add(cell + Vector2Int.right);
            }
            foreach (var cell in around)
            {
                if (_fence.HasTile((Vector3Int)cell))
                {
                    int mask = (Has(cell + Vector2Int.up) ? 1 : 0) | (Has(cell + Vector2Int.right) ? 2 : 0)
                        | (Has(cell + Vector2Int.down) ? 4 : 0) | (Has(cell + Vector2Int.left) ? 8 : 0);
                    if (mask > 0 && _fenceTiles[mask] != null)
                    {
                        _fence.SetTile((Vector3Int)cell, _fenceTiles[mask]);
                    }
                }
            }
            var collider = _fence.GetComponent<TilemapCollider2D>();
            if (collider != null)
            {
                collider.ProcessTilemapChanges();
            }
            var composite = _fence.GetComponent<CompositeCollider2D>();
            if (composite != null)
            {
                composite.GenerateGeometry();
            }
            Physics2D.SyncTransforms();
            ColonyGrid.Instance?.SetWalkable(cells, !_fence.HasTile((Vector3Int)cells[0]));
            Aliens.AlienNavigation.UpdateArea(new Bounds(CentreOf(i), new Vector3(4f, 4f, 1f)));
        }

        bool Has(Vector2Int cell) => _fence.HasTile((Vector3Int)cell);
    }
}
