using System;
using System.Collections.Generic;
using GraveyardShift.Combat;
using GraveyardShift.World;
using UnityEngine;

namespace GraveyardShift.Aliens
{
    /// <summary>
    /// Burrows: holes Crawlers dig inside the fence, which stay open from night to night as entry points for
    /// Sprinters and Crawlers. From a set night, some Crawlers stop at a clear spot and dig for a few seconds; if they
    /// live, the hole opens (at most a few a night, a few open at once). A grenade or any explosion on a hole collapses
    /// it; by day it can be filled for money (ShiftDirector). The open holes are kept in the campaign state.
    /// </summary>
    public class BurrowManager : MonoBehaviour
    {
        [SerializeField] Sprite _holeSprite;
        [Tooltip("The spawners whose aliens also come up out of burrows (Sprinters and Crawlers).")]
        [SerializeField] AlienSpawner[] _spawners;
        [Tooltip("Where burrows can be dug: the colony inside the fence, in cells.")]
        [SerializeField] RectInt _area;
        [Tooltip("Places a burrow keeps away from (the shelter, the generator, the vents), and how far.")]
        [SerializeField] Vector2[] _keepClear;
        [SerializeField] float _keepClearRadius = 4f;
        [Tooltip("The shelter and generator: burrows keep further away from these, so aliens out of a burrow don't " +
                 "start right at them.")]
        [SerializeField] Vector2[] _keepFar = new Vector2[0];
        [SerializeField] float _keepFarRadius = 12f;

        public static BurrowManager Instance { get; private set; }

        /// <summary>A Crawler started digging (where), a burrow opened, a burrow collapsed.</summary>
        public static event Action<Vector2> DigStarted, Opened, Collapsed;

        sealed class Hole
        {
            public Vector2Int cell;
            public GameObject go;
        }

        readonly List<Hole> _holes = new();
        int _night, _firstNight = 4, _maxOpen = 3, _perNight = 1, _openedTonight;
        float _diggerChance = 0.25f;

        public float DigSeconds { get; private set; } = 6f;

        /// <summary>The open burrows' cells.</summary>
        public IEnumerable<Vector2Int> Cells
        {
            get
            {
                foreach (var hole in _holes)
                {
                    yield return hole.cell;
                }
            }
        }

        public int OpenCount => _holes.Count;

        /// <summary>The colony inside the fence, in cells.</summary>
        public RectInt Interior => _area;
        public int OpenedTonight => _openedTonight;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            DigStarted = Opened = Collapsed = null;
        }

        void Awake() => Instance = this;

        void OnEnable() => ProjectilePool.Exploded += OnExploded;

        void OnDisable()
        {
            ProjectilePool.Exploded -= OnExploded;
            if (Instance == this)
            {
                Instance = null;
            }
        }

        /// <summary>Shows the saved burrows (day and night) and sets tonight's rules.</summary>
        public void Begin(int night, IEnumerable<Vector2Int> saved, int firstNight, int maxOpen, int perNight, float digSeconds, float diggerChance)
        {
            _night = night;
            _firstNight = firstNight;
            _maxOpen = maxOpen;
            _perNight = perNight;
            DigSeconds = digSeconds;
            _diggerChance = diggerChance;
            _openedTonight = 0;
            // Through Remove, so the spawners forget the old holes too (a destroyed spawn point left in a spawner
            // broke spawning and left dead aliens standing on the map).
            for (int i = _holes.Count - 1; i >= 0; i--)
            {
                Remove(i);
            }
            foreach (var cell in saved)
            {
                Add(cell);
            }
        }

        bool CanOpenMore => _night >= _firstNight && _openedTonight < _perNight && _holes.Count < _maxOpen;

        /// <summary>Changes tonight's limits and digger chance (dev scenes).</summary>
        public void SetLimits(int maxOpen, int perNight, float diggerChance)
        {
            _maxOpen = maxOpen;
            _perNight = perNight;
            _diggerChance = diggerChance;
        }

        public int MaxOpen => _maxOpen;
        public int PerNight => _perNight;
        public float DiggerChance => _diggerChance;

        /// <summary>Fills every burrow (dev scenes).</summary>
        public void FillAll()
        {
            for (int i = _holes.Count - 1; i >= 0; i--)
            {
                Remove(i);
            }
        }

        /// <summary>Whether a newly spawned Crawler should be a digger tonight.</summary>
        public bool WantsDigger() => CanOpenMore && UnityEngine.Random.value < _diggerChance;

        /// <summary>Whether a burrow could be dug here: inside the fence, on open floor, clear of the important places.</summary>
        public bool CanDigAt(Vector2 position)
        {
            if (!CanOpenMore)
            {
                return false;
            }
            var grid = ColonyGrid.Instance;
            var cell = grid != null ? grid.WorldToCell(position) : Vector2Int.FloorToInt(position);
            if (!_area.Contains(cell) || (grid != null && !grid.IsWalkable(cell)))
            {
                return false;
            }
            foreach (var point in _keepClear)
            {
                if (Vector2.Distance(point, position) < _keepClearRadius)
                {
                    return false;
                }
            }
            foreach (var point in _keepFar)
            {
                if (Vector2.Distance(point, position) < _keepFarRadius)
                {
                    return false;
                }
            }
            foreach (var hole in _holes)
            {
                if (Vector2.Distance(Centre(hole.cell), position) < _keepClearRadius)
                {
                    return false;
                }
            }
            return true;
        }

        public void ReportDigStarted(Vector2 position) => DigStarted?.Invoke(position);

        /// <summary>A digger finished: the burrow opens under it (if one still can tonight).</summary>
        public bool Open(Vector2 position)
        {
            if (!CanDigAt(position))
            {
                return false;
            }
            var grid = ColonyGrid.Instance;
            var cell = grid != null ? grid.WorldToCell(position) : Vector2Int.FloorToInt(position);
            Add(cell);
            _openedTonight++;
            Opened?.Invoke(Centre(cell));
            return true;
        }

        /// <summary>Opens a burrow somewhere valid without a digger (a rested night); false if there's no room.</summary>
        public bool OpenSomewhere(out Vector2Int opened)
        {
            opened = default;
            for (int attempt = 0; attempt < 200; attempt++)
            {
                var cell = new Vector2Int(UnityEngine.Random.Range(_area.xMin, _area.xMax), UnityEngine.Random.Range(_area.yMin, _area.yMax));
                if (CanDigAt(Centre(cell)))
                {
                    Add(cell);
                    _openedTonight++;
                    opened = cell;
                    return true;
                }
            }
            return false;
        }

        /// <summary>Fills a burrow (by day); false if there's none at that cell.</summary>
        public bool Fill(Vector2Int cell)
        {
            int index = _holes.FindIndex(h => h.cell == cell);
            if (index < 0)
            {
                return false;
            }
            Remove(index);
            return true;
        }

        public static Vector2 Centre(Vector2Int cell) => new(cell.x + 0.5f, cell.y + 0.5f);

        void Add(Vector2Int cell)
        {
            var go = new GameObject($"Burrow {cell.x},{cell.y}");
            go.transform.SetParent(transform, false);
            go.transform.position = Centre(cell);
            var renderer = go.AddComponent<SpriteRenderer>();
            renderer.sprite = _holeSprite;
            renderer.sortingOrder = 2;   // on the floor, under the aliens and marines
            _holes.Add(new Hole { cell = cell, go = go });
            foreach (var spawner in _spawners)
            {
                if (spawner != null)
                {
                    spawner.AddSpawnPoint(go.transform);
                }
            }
        }

        void Remove(int index)
        {
            var hole = _holes[index];
            foreach (var spawner in _spawners)
            {
                if (spawner != null)
                {
                    spawner.RemoveSpawnPoint(hole.go.transform);
                }
            }
            Destroy(hole.go);
            _holes.RemoveAt(index);
        }

        /// <summary>A grenade or any explosion collapses the burrows it reaches.</summary>
        void OnExploded(Vector2 at, float radius)
        {
            for (int i = _holes.Count - 1; i >= 0; i--)
            {
                var centre = Centre(_holes[i].cell);
                if (Vector2.Distance(centre, at) <= radius + 0.6f)
                {
                    Remove(i);
                    DecalPool.Instance?.Splat(centre);
                    Sound.GameAudio.Play(Sound.GameAudio.Library?.burrowCollapse, centre);
                    Collapsed?.Invoke(centre);
                }
            }
        }
    }
}
