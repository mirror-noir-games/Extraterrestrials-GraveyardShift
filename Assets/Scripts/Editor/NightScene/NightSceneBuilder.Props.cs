using System.Collections.Generic;
using System.Linq;
using GraveyardShift.World;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.Tilemaps;

namespace GraveyardShift.Editor
{
    /// <summary>
    /// The colony's smaller props (Assets/Art/Sprites/Props, Tools/Art/clean_sprites.py): tanks, scrubbers, heat
    /// exchangers, gas racks, lockers, cargo and the like, each against a building's wall, and overhead cables. The
    /// solid ones block their footprint on the Props layer, like the crate stacks (shots fly over, a dive roll
    /// clears them). <see cref="CheckPaths"/> fails the build if they cut off any walkable cell.
    /// </summary>
    static partial class NightSceneBuilder
    {
        /// <summary>
        /// Props: sprite, bottom-left cell, turned a quarter (its footprint swaps width and height). Proposed by
        /// Tools/Art/place_props.py from the built map (against a wall, off the streets, clear of the keep-clear spots,
        /// a free cell round it and three straight out), 2026-11-13.
        /// </summary>
        static readonly (string sprite, Vector2Int cell, bool turned)[] ColonyProps =
        {
            // Beside the mess hall left of the shelter (2026-11-13).
            ("prop_tank", new(32, 58), false), ("prop_spool", new(32, 55), false),
            ("prop_compactor", new(47, 22), false), ("prop_gasrack", new(92, 60), false), ("prop_solar", new(93, 37), false),
            ("prop_weather", new(18, 39), false), ("prop_spool", new(69, 68), false), ("prop_gasrack", new(72, 34), false),
            ("prop_pallet", new(59, 57), false), ("prop_junction", new(28, 49), false), ("prop_hauler", new(71, 14), true),
            ("prop_spool", new(23, 60), false), ("prop_weather", new(107, 60), false), ("prop_pallet", new(86, 22), false),
            ("prop_junction", new(50, 72), false), ("prop_charger", new(59, 22), false), ("prop_heatx", new(44, 60), false),
            ("prop_charger", new(39, 70), false), ("prop_heatx", new(91, 10), false), ("prop_compactor", new(78, 54), false),
            ("prop_hauler", new(37, 12), false), ("prop_heatx", new(101, 39), false), ("prop_lockers", new(14, 22), false),
            ("prop_container", new(86, 12), false), ("prop_hydro", new(28, 75), false), ("prop_tank", new(11, 60), false),
            ("prop_charger", new(86, 53), false), ("prop_spool", new(97, 22), false), ("prop_scrubber", new(19, 71), false),
            ("prop_lockers", new(99, 64), false), ("prop_compactor", new(14, 54), false), ("prop_tank", new(46, 39), false),
            ("prop_junction", new(104, 50), false), ("prop_pallet", new(53, 27), false), ("prop_scrubber", new(65, 32), false),
            ("prop_solar", new(23, 52), false), ("prop_junction", new(82, 29), false), ("prop_scrubber", new(20, 17), true),
            ("prop_hydro", new(59, 71), false), ("prop_drone", new(80, 73), false), ("prop_lockers", new(19, 26), false),
            ("prop_solar", new(103, 60), false), ("prop_pallet", new(17, 60), false), ("prop_heatx", new(65, 13), false),
            ("prop_drone", new(99, 14), false), ("prop_scrubber", new(104, 64), true), ("prop_gasrack", new(26, 58), false),
            ("prop_tank", new(69, 60), false), ("prop_tank", new(79, 16), false),
        };


        /// <summary>
        /// Overhead power cables: where the cable's left (or bottom, turned a quarter) end starts, in cells, strung
        /// across a 2-4 cell alley between two buildings with its ends on the roofs. Drawn above everyone; they block
        /// nothing. From Tools/Art/place_props.py.
        /// </summary>
        static readonly (string kind, Vector2 at, bool turned)[] ColonyCables =
        {
            ("cable", new(88f, 69f), true), ("cable", new(10f, 69.5f), true), ("cable", new(62.5f, 29f), false),
            ("cable", new(68f, 12.5f), true), ("cable", new(102f, 69f), true), ("cable", new(104f, 52f), false),
            ("cable", new(50f, 66f), true), ("cable", new(97f, 16f), false), ("cable", new(44f, 18f), false),
            ("cable", new(74.5f, 31f), false),
        };

        const string PropFolder = SpriteFolder + "/Props";
        /// <summary>Overhead cables: above the marines and aliens, under the smoke.</summary>
        const int CableOrder = 25;

        /// <summary>A kind's variants (Props/&lt;kind&gt;_1.png, _2, ...; Tools/Art/clean_sprites.py), all the same size.</summary>
        static Sprite[] PropVariants(string kind)
        {
            var result = new List<Sprite>();
            for (int i = 1; ; i++)
            {
                var sprite = AssetDatabase.LoadAssetAtPath<Sprite>($"{PropFolder}/{kind}_{i}.png");
                if (sprite == null)
                {
                    return result.ToArray();
                }
                result.Add(sprite);
            }
        }

        /// <summary>The variant a copy at this spot uses: picked from the spot, so a rebuild gives the same map.</summary>
        static string PropVariant(string kind, Vector2 at)
        {
            var variants = PropVariants(kind);
            if (variants.Length == 0)
            {
                return null;
            }
            uint hash = (uint)(Mathf.RoundToInt(at.x * 2f) * 73856093) ^ (uint)(Mathf.RoundToInt(at.y * 2f) * 19349663);
            return $"{kind}_{hash % (uint)variants.Length + 1}";
        }

        static Sprite PropSprite(string variant) => variant == null ? null : AssetDatabase.LoadAssetAtPath<Sprite>($"{PropFolder}/{variant}.png");

        /// <summary>A prop's footprint in cells, turned or not.</summary>
        static Vector2Int PropSize(Sprite sprite, bool turned)
        {
            var size = new Vector2Int((int)sprite.rect.width / Ppu, (int)sprite.rect.height / Ppu);
            return turned ? new Vector2Int(size.y, size.x) : size;
        }

        static GameObject PlaceProp(GameObject parent, string variant, Vector2Int cell, bool turned, int order)
        {
            var sprite = PropSprite(variant);
            var size = PropSize(sprite, turned);
            var renderer = MakeSprite(Child(parent, variant), sprite, order);
            renderer.transform.position = new Vector3(cell.x + size.x / 2f, cell.y + size.y / 2f, 0f);
            if (turned)
            {
                // A quarter turn keeps every pixel on the grid.
                renderer.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            }
            return renderer.gameObject;
        }

        /// <summary>The props (blocking their whole footprint) and the overhead cables.</summary>
        static void PlaceProps(GameObject grid, Tilemaps maps)
        {
            var parent = Child(grid, "Colony Props");
            var block = BlockingTile();
            foreach (var (kind, cell, turned) in ColonyProps)
            {
                string variant = PropVariant(kind, cell);
                var sprite = PropSprite(variant);
                if (sprite == null)
                {
                    continue;
                }
                // No shadow caster: 47 more cost about a sixth of the frame rate (NightBench, 2026-11-13).
                PlaceProp(parent, variant, cell, turned, -44);
                // The whole footprint blocks (the sprites fill most of it), so no cell is left shut in beside one.
                var size = PropSize(sprite, turned);
                for (int y = 0; y < size.y; y++)
                {
                    for (int x = 0; x < size.x; x++)
                    {
                        maps.props.SetTile(new Vector3Int(cell.x + x, cell.y + y, 0), block);
                    }
                }
            }
            var overhead = Child(grid, "Overhead Cables");
            foreach (var (kind, at, turned) in ColonyCables)
            {
                var sprite = PropSprite(PropVariant(kind, at));
                if (sprite == null)
                {
                    continue;
                }
                var cable = MakeSprite(Child(overhead, "Cable"), sprite, CableOrder);
                // Four cells long, centred on its row (or column); its ends lie on the two roofs.
                cable.transform.position = turned ? new Vector3(at.x + 0.5f, at.y + 2f, 0f) : new Vector3(at.x + 2f, at.y + 0.5f, 0f);
                if (turned)
                {
                    cable.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                }
            }
        }

        /// <summary>
        /// Every cell inside the fence that could be walked to before the props went in must still be reachable after
        /// (from the avenue's middle), or the build stops with the cut-off cells, so a prop never shuts a passage.
        /// </summary>
        static void CheckPaths(Tilemaps maps, HashSet<Vector2Int> before)
        {
            var after = Walkable(maps);
            var lost = before.Where(c => !after.Contains(c) && !maps.props.HasTile((Vector3Int)c)).ToList();
            if (lost.Count > 0)
            {
                throw new System.InvalidOperationException($"Colony props cut off {lost.Count} walkable cells, e.g. {string.Join(", ", lost.Take(8))}. Move the props in ColonyProps.");
            }
        }

        /// <summary>The cells reachable on foot from the avenue's middle (4-way, inside the map).</summary>
        static HashSet<Vector2Int> Walkable(Tilemaps maps)
        {
            bool Open(Vector2Int c) => c.x >= 0 && c.y >= 0 && c.x < MapWidth && c.y < MapHeight
                && !maps.walls.HasTile((Vector3Int)c) && !maps.fence.HasTile((Vector3Int)c) && !maps.props.HasTile((Vector3Int)c);
            var start = new Vector2Int(56, 44);
            var seen = new HashSet<Vector2Int> { start };
            var queue = new Queue<Vector2Int>();
            queue.Enqueue(start);
            while (queue.Count > 0)
            {
                var c = queue.Dequeue();
                foreach (var next in new[] { c + Vector2Int.up, c + Vector2Int.down, c + Vector2Int.left, c + Vector2Int.right })
                {
                    if (Open(next) && seen.Add(next))
                    {
                        queue.Enqueue(next);
                    }
                }
            }
            return seen;
        }

        /// <summary>The props' moving and glowing bits: fans, the anemometer, lamps, beacons, sparks, grow lights.</summary>
        static void BuildPropAmbient(GameObject root, Dictionary<string, Fixture> fixtures, List<Object>[] breakerLamps, Material unlit,
            Sprite[] smokeFrames, Sprite[] sparkFrames, System.Random random)
        {
            var parent = Child(root, "Props");
            var amber = GlowSprite("dot_amber");
            int growLights = 0;
            foreach (var (kind, cell, turned) in ColonyProps)
            {
                string name = PropVariant(kind, cell);
                var sprite = PropSprite(name);
                if (sprite == null)
                {
                    continue;
                }
                // The ambient bits share the prop's turn: built unturned round its middle, then the holder is turned.
                var size = PropSize(sprite, turned);
                var holder = Child(parent, name);
                holder.transform.position = new Vector3(cell.x + size.x / 2f, cell.y + size.y / 2f, 0f);
                var circuit = Circuit(holder.transform.position, breakerLamps);
                Vector2 origin = (Vector2)holder.transform.position - sprite.rect.size / Ppu / 2f;
                // A variant's own fixture if it has one, else its kind's.
                if (!fixtures.TryGetValue(name, out var fixture))
                {
                    fixtures.TryGetValue(kind, out fixture);
                }
                var drive = kind == "prop_weather" ? Flipbook.Drive.Wind : Flipbook.Drive.Powered;
                // Above the prop itself (-44).
                AddFixtures(holder, name, origin, fixture, circuit, unlit, smokeFrames, random, drive, order: -43);
                // A variant with its own loop (the fans spinning, drawn by PixelLab): the whole sprite plays it over the
                // still one, on the breaker's power, humming.
                var spin = AnimFrames($"props/{name}", false);
                if (spin.Length > 0)
                {
                    var loop = MakeSprite(Child(holder, "Spinning"), spin[0], -43);
                    loop.transform.position = holder.transform.position;
                    loop.gameObject.AddComponent<Flipbook>().Setup(loop, spin, 12f, Flipbook.Drive.Powered, circuit, true);
                }
                if (fixture != null && amber != null)
                {
                    foreach (var at in fixture.amber)
                    {
                        var dot = MakeSprite(Child(holder, "Amber Light"), amber, -41, unlit);
                        dot.transform.position = PixelAt(origin, at[0], at[1]);
                        dot.gameObject.AddComponent<Glow>().Setup(dot, Glow.Pattern.Blink, 0.8f, 0.5f, circuit);
                    }
                }
                if (fixture != null && sparkFrames.Length > 0)
                {
                    foreach (var at in fixture.sparks)
                    {
                        var spark = MakeSprite(Child(holder, "Sparks"), sparkFrames[0], SmokeOrder - 1, unlit);
                        spark.transform.position = PixelAt(origin, at[0], at[1]);
                        spark.gameObject.AddComponent<Sparks>().Setup(spark, sparkFrames);
                    }
                }
                bool grow = kind == "prop_hydro";
                for (int set = 0; set < 2; set++)
                {
                    var lights = AssetDatabase.LoadAssetAtPath<Sprite>($"{PropFolder}/Glow/{name}_lights_{"ab"[set]}.png");
                    if (lights == null)
                    {
                        continue;
                    }
                    var glow = MakeSprite(Child(holder, "Lamp"), lights, -42, unlit);
                    glow.transform.position = holder.transform.position;
                    Light2D light = null;
                    if (grow && set == 0 && growLights < 2)
                    {
                        // The grow lights' soft green spill (one small light per pod, no shadows; two at most).
                        light = MakeLight(Child(holder, "Grow Light"), 2.2f, 0.5f, new Color(0.55f, 1f, 0.6f));
                        growLights++;
                    }
                    glow.gameObject.AddComponent<Glow>().Setup(glow, grow ? Glow.Pattern.Steady : Glow.Pattern.Blink, 1f + set * 0.6f, 0.5f, circuit, light);
                }
                if (turned)
                {
                    holder.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                }
            }
        }
    }
}
