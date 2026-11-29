using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.U2D.Sprites;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace GraveyardShift.Editor
{
    /// <summary>
    /// The map art from the PALands packs (16x16), for NightSceneBuilder. The packs are paid and not in git: when
    /// they're missing, <see cref="Available"/> is false and the builder keeps its placeholder art.
    ///
    /// Only the cells we use are sliced, by name, so their sprite ids stay stable in the committed .meta files. The
    /// Tile assets live outside the ignored pack folder (Assets/Art/Tiles/PALands), so they survive a clone.
    ///
    /// The ground sheets are autotile blocks; we only use the seamless middle of a fill and tile it as a pattern:
    /// Set 2 grey rock (4x4 cells, tinted blue-grey) outside the fence, four kinds of stone slab (2x2) inside, so the two meet under the fence with no
    /// transition. The packs' walls, fences and crates are drawn in 3/4 view, which doesn't fit the top-down
    /// camera, so those stay placeholders.
    /// </summary>
    static class PalandsArt
    {
        const string Set1 = "Assets/Art/ThirdParty/PALands_Set1";
        const string Ground = Set1 + "/main_lev.png";
        const string Roofs = Set1 + "/buildings_roofs.png";
        const string Rocks = Set1 + "/terrain_props_2.png";
        const string Ground2 = "Assets/Art/ThirdParty/PALands_Set2/main_lev.png";
        const string Bonfire = Set1 + "/anim/bonfire.png";
        const string TrashFire = Set1 + "/anim/trash_can_fire.png";
        const string Props = Set1 + "/dec_props.png";

        /// <summary>Outside the fence the ground is Set 2's grey rock, tinted a cool dark blue-grey for the night.</summary>
        static readonly Color OutsideTint = new(0.69f, 0.75f, 0.87f);
        const string TileFolder = "Assets/Art/Tiles/PALands";
        const int Cell = 16;

        // Pixel rects (left, top, right, bottom, from the sheet's top-left) of loose props in terrain_props_2.
        static readonly RectInt[] SmallRockRects =
        {
            Px(470, 230, 521, 286), Px(433, 242, 462, 271), Px(150, 245, 217, 288), Px(533, 245, 585, 280),
            Px(359, 646, 410, 702), Px(418, 658, 447, 687), Px(295, 661, 347, 696), Px(663, 661, 730, 704),
        };
        // Only the smaller holes; the big ones are ten cells wide.
        static readonly RectInt[] HoleRects =
        {
            Px(5, 292, 124, 359), Px(262, 313, 359, 379), Px(756, 708, 875, 775), Px(521, 729, 618, 795),
        };

        static RectInt Px(int left, int top, int right, int bottom) => new(left, top, right - left, bottom - top);

        public static bool Available => File.Exists(Ground) && File.Exists(Roofs) && File.Exists(Rocks) && File.Exists(Ground2);

        // ---------- Import ----------

        /// <summary>Sets the import settings and slices the cells we use. Safe to run again.</summary>
        public static void Import()
        {
            var ground = new List<(string, RectInt)>();
            Block(ground, "dirt", 7, 8, 4);
            Block(ground, "dirtSprigs", 19, 8, 4);
            Block(ground, "stone", 35, 29, 2);
            Block(ground, "stoneCracked", 52, 29, 2);
            Block(ground, "slabs", 57, 22, 2);
            Block(ground, "worn", 66, 22, 2);
            ground.Add(("grate", new RectInt(56 * Cell, 26 * Cell, 2 * Cell, 2 * Cell)));
            Slice(Ground, ground);

            // Fire animations: the bonfire has 6 frames of 32x48 (4 on the first row, 2 on the second), the burning
            // trash can 6 frames of 16x48 in one row.
            if (File.Exists(Bonfire))
            {
                Slice(Bonfire, Enumerable.Range(0, 6).Select(i => ($"bonfire_{i}", new RectInt(i % 4 * 32, i / 4 * 48, 32, 48))).ToList());
            }
            if (File.Exists(TrashFire))
            {
                Slice(TrashFire, Enumerable.Range(0, 6).Select(i => ($"trashfire_{i}", new RectInt(i * 16, 0, 16, 48))).ToList());
            }

            var ground2 = new List<(string, RectInt)>();
            Block(ground2, "rockGrey", 39, 19, 4);
            Slice(Ground2, ground2);

            var roofs = new List<(string, RectInt)>
            {
                ("roofShingles", CellRect(0, 0)),
                ("roofMetal", CellRect(11, 4)),
            };
            Block(roofs, "skylight", 0, 0, 4);
            Block(roofs, "hatch", 4, 0, 4);
            Slice(Roofs, roofs);

            var rocks = new List<(string, RectInt)>();
            rocks.AddRange(SmallRockRects.Select((r, i) => ($"rock_{i}", r)));
            rocks.AddRange(HoleRects.Select((r, i) => ($"hole_{i}", r)));
            Slice(Rocks, rocks);

            // The lit street lamp (arm to the right), used as the floodlight post.
            if (File.Exists(Props))
            {
                Slice(Props, new List<(string, RectInt)> { ("lampLit", new RectInt(192, 0, 32, 96)) });
            }
        }

        static RectInt CellRect(int column, int row) => new(column * Cell, row * Cell, Cell, Cell);

        /// <summary>Adds a size x size block of cells named name_column_row (row 0 at the top).</summary>
        static void Block(List<(string, RectInt)> list, string name, int column, int row, int size)
        {
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    list.Add(($"{name}_{x}_{y}", CellRect(column + x, row + y)));
                }
            }
        }

        static void Slice(string path, List<(string name, RectInt topLeftRect)> cells)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Multiple;
            importer.spritePixelsPerUnit = Cell;
            importer.filterMode = FilterMode.Point;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteMeshType = SpriteMeshType.FullRect;
            importer.SetTextureSettings(settings);
            importer.GetSourceTextureWidthAndHeight(out _, out int height);

            var factory = new SpriteDataProviderFactories();
            factory.Init();
            var provider = factory.GetSpriteEditorDataProviderFromObject(importer);
            provider.InitSpriteEditorDataProvider();
            // Keep the ids of sprites that already exist, so tiles and scenes that use them stay linked.
            var existing = provider.GetSpriteRects().ToDictionary(r => r.name, r => r.spriteID);
            var rects = cells.Select(c => new SpriteRect
            {
                name = c.name,
                // Unity's sprite rects start at the bottom-left.
                rect = new Rect(c.topLeftRect.x, height - c.topLeftRect.y - c.topLeftRect.height, c.topLeftRect.width, c.topLeftRect.height),
                alignment = SpriteAlignment.Center,
                pivot = new Vector2(0.5f, 0.5f),
                spriteID = existing.TryGetValue(c.name, out var id) ? id : GUID.Generate(),
            }).ToArray();
            provider.SetSpriteRects(rects);
            provider.GetDataProvider<ISpriteNameFileIdDataProvider>()
                .SetNameFileIdPairs(rects.Select(r => new SpriteNameFileIdPair(r.name, r.spriteID)));
            provider.Apply();
            importer.SaveAndReimport();
        }

        // ---------- Lookups ----------

        static readonly Dictionary<string, Sprite> s_sprites = new();

        static Sprite Sprite(string sheet, string name)
        {
            string key = sheet + "/" + name;
            if (!s_sprites.TryGetValue(key, out var sprite) || sprite == null)
            {
                sprite = AssetDatabase.LoadAllAssetsAtPath(sheet).OfType<Sprite>().FirstOrDefault(s => s.name == name)
                    ?? throw new FileNotFoundException($"Sprite {name} not found in {sheet}; run the import again.");
                s_sprites[key] = sprite;
            }
            return sprite;
        }

        static Tile Tile(string sheet, string name, bool blocking, Color? tint = null)
        {
            string tag = tint.HasValue ? $"_t{(int)(tint.Value.r * 100)}{(int)(tint.Value.g * 100)}{(int)(tint.Value.b * 100)}" : "";
            string path = $"{TileFolder}/{name}{(blocking ? "_solid" : "")}{tag}.asset";
            var tile = AssetDatabase.LoadAssetAtPath<Tile>(path);
            if (tile == null)
            {
                Directory.CreateDirectory(TileFolder);
                tile = ScriptableObject.CreateInstance<Tile>();
                AssetDatabase.CreateAsset(tile, path);
            }
            tile.sprite = Sprite(sheet, name);
            tile.colliderType = blocking ? UnityEngine.Tilemaps.Tile.ColliderType.Grid : UnityEngine.Tilemaps.Tile.ColliderType.None;
            tile.color = tint ?? Color.white;
            EditorUtility.SetDirty(tile);
            return tile;
        }

        static int Hash(int x, int y) => ((x * 73856093) ^ (y * 19349663)) & 0x7fffffff;

        /// <summary>Patterned fill: the cell of a size x size block that this map cell falls on. Map y runs up,
        /// sheet rows run down, so rows are flipped to keep the pattern continuous.</summary>
        static string PatternCell(string name, int x, int y, int size) => $"{name}_{x % size}_{size - 1 - y % size}";

        /// <summary>Open ground outside the fence: dirt, with every so often a block that has dry sprigs.</summary>
        public static Tile GroundTile(int x, int y) => Tile(Ground2, PatternCell("rockGrey", x, y, 4), false, OutsideTint);

        /// <summary>The colony floor: stone slabs, some with dirt in the cracks.</summary>
        public static Tile FloorTile(int x, int y)
        {
            // All four fills share the same 2-cell slab grid, so they mix without seams. Zones of about 6x6 cells
            // alternate between the two clean slab types; within a zone some 2x2 blocks are cracked or worn.
            string fill = Hash(x / 6 + 11, y / 6 + 3) % 2 == 0 ? "stone" : "slabs";
            int roll = Hash(x / 2 + 101, y / 2 + 7) % 100;
            if (roll < 18)
            {
                fill = "stoneCracked";
            }
            else if (roll < 26)
            {
                fill = "worn";
            }
            return Tile(Ground, PatternCell(fill, x, y, 2), false);
        }

        /// <summary>The frames of a fire animation ("bonfire" or "trashfire"), or none without the pack's anim sheets.</summary>
        public static Sprite[] FireFrames(string kind)
        {
            string sheet = kind == "bonfire" ? Bonfire : TrashFire;
            return File.Exists(sheet) ? Enumerable.Range(0, 6).Select(i => Sprite(sheet, $"{kind}_{i}")).ToArray() : new Sprite[0];
        }

        /// <summary>Street paving: the large slabs, darker on the main street than on the side lanes.</summary>
        public static Tile StreetTile(int x, int y, bool main) =>
            Tile(Ground, PatternCell("slabs", x, y, 2), false, main ? new Color(0.62f, 0.64f, 0.7f) : new Color(0.78f, 0.79f, 0.84f));

        public static Sprite Grate => Sprite(Ground, "grate");

        public static Sprite SmallRock(int i) => Sprite(Rocks, $"rock_{i % SmallRockRects.Length}");
        public static Sprite Hole(int i) => Sprite(Rocks, $"hole_{i % HoleRects.Length}");
        public static int SmallRockCount => SmallRockRects.Length;
        public static int HoleCount => HoleRects.Length;
    }
}
