using System.Collections.Generic;
using System.IO;
using System.Linq;
using GraveyardShift.Aliens;
using GraveyardShift.Campaign;
using GraveyardShift.Combat;
using GraveyardShift.Marines;
using GraveyardShift.UI;
using GraveyardShift.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering.Universal;
using UnityEngine.Tilemaps;
using UnityEngine.UI;

namespace GraveyardShift.Editor
{
    /// <summary>
    /// Builds the night scene from code: placeholder art import settings, tiles, data, prefabs and the colony
    /// map. Weapon and alien data are only created when missing, so tuning in the Inspector survives a rebuild.
    /// Prefabs and the scene are overwritten.
    /// </summary>
    static partial class NightSceneBuilder
    {
        const string Menu = "Tools/Graveyard Shift/Night Scene/";
        const string ArtFolder = "Assets/Art/Placeholder";
        const string PrefabFolder = "Assets/Prefabs";
        const string ScenePath = "Assets/Scenes/Night.unity";
        const string SandboxPath = "Assets/Scenes/Dev/Dev_Sandbox.unity";
        const string BurrowsPath = "Assets/Scenes/Dev/Dev_Burrows.unity";
        const string UnlitMaterialPath = "Packages/com.unity.render-pipelines.universal/Runtime/Materials/Sprite-Unlit-Default.mat";
        const int Ppu = 16;

        // Map layout, in cells. The colony is fenced in; aliens come from the open ground outside. The view is
        // 60 x 34 cells (16:9), so the colony is about twice the view each way and you can't watch two gates at once.
        // Redrawn bigger on 2026-11-09 (124 x 88, was 88 x 56): the same streets, blocks 15 cells tall with big
        // buildings facing both streets, and open squares around the turrets.
        const int MapWidth = 124, MapHeight = 88;
        static readonly RectInt Colony = new(8, 8, 108, 72);
        // The colony is laid out along streets: a main street 6 cells wide (as wide as the gates) joins all three
        // gates, an avenue running east-west with branches to the north and south gates, and narrower side streets
        // split the rest into blocks 15 cells tall. Buildings sit inside the blocks in two rows, facing the streets,
        // with a one-cell pavement along each street. The interior runs from (9, 9) to (114, 78); the fence is on the
        // colony's edge. Rows from the south: block y 9-23, lane 24-25, block 26-40, avenue 41-46, block 47-61,
        // lane 62-63, block 64-78.
        /// <summary>The roads from the east, north and south gates to the map edge.</summary>
        static readonly RectInt[] OutsideRoads = { new(116, 41, MapWidth - 116, 6), new(53, 80, 6, MapHeight - 80), new(26, 0, 6, 8) };
        static readonly (RectInt area, bool main)[] Streets =
        {
            (new(9, 41, 106, 6), true),   // the avenue, west side to the east gate
            (new(26, 9, 6, 32), true),    // to the south gate
            (new(53, 47, 6, 32), true),   // to the north gate
            (new(9, 62, 44, 2), false), (new(59, 62, 56, 2), false),                                // north lane
            (new(9, 24, 17, 2), false), (new(32, 24, 83, 2), false),                                // south lane
            (new(84, 9, 2, 15), false), (new(84, 26, 2, 15), false), (new(84, 47, 2, 15), false), (new(84, 64, 2, 15), false), // east lane
            (new(55, 9, 2, 15), false), (new(55, 26, 2, 15), false),                                // south-middle lane
            (new(30, 47, 2, 15), false), (new(30, 64, 2, 15), false),                               // north-west lane
            // Outside the fence the main street runs on from each gate to the edge of the map.
            (OutsideRoads[0], true), (OutsideRoads[1], true), (OutsideRoads[2], true),
        };
        // The shelter (6x6) by the north street just above the avenue; the generator (6x4) south of the avenue near
        // the middle of the map. Their colliders fit the opaque part of the sprite.
        static readonly RectInt ShelterCells = new(45, 48, 6, 6);
        static readonly RectInt GeneratorCells = new(58, 35, 6, 4);
        /// <summary>Vents inside the colony, where Crawlers come up.</summary>
        static readonly Vector2Int[] Vents = { new(93, 52), new(22, 30), new(76, 68), new(46, 14), new(113, 17) };
        static readonly Vector2 MapCenter = new(62f, 44f);
        // Side task places (2026-11-11): each task has two, one picked at random each night, on open ground checked
        // against the buildings' opaque cells, the crates, props, lamps, streets and vents.
        /// <summary>The supply drop's landing pads, 6x6 cells like their sprite (5x5 until 2026-11-11): by the east fence
        /// south of the gate, and by the west fence just below the avenue (moved off the vent at 22,30 the same day,
        /// two crate stacks cleared to centre it).</summary>
        static readonly (RectInt cells, string where)[] SupplyPads = { (new(108, 27, 6, 6), "by the east fence"), (new(10, 33, 6, 6), "by the west fence") };
        /// <summary>Where the stranded colonists hide: the open square in front of the north-west mess hall, and open
        /// ground by the south fence between the warehouses.</summary>
        static readonly (RectInt cells, string where)[] ColonistHideouts = { (new(19, 64, 5, 5), "in the north-west"), (new(79, 10, 5, 5), "by the south fence") };
        /// <summary>The breaker boxes (lights out), 2x2: against the north-east comms building's south wall, and
        /// against the south-west comms building's east side (two free rows from the crate stack below it).</summary>
        static readonly (RectInt cells, string where)[] BreakerBoxes = { (new(110, 69, 2, 2), "in the north-east"), (new(23, 38, 2, 2), "in the south-west") };
        /// <summary>The story's quest (2026-11-11): the cold store's hatch, 3x3 cells, east of the mine head (the
        /// machinery in the south-east corner, bld_machine_06; moved there from beside the shelter on 2026-11-12, so
        /// the run to it in the story's power cut is a real one), on open ground between two crate stacks; where Ilić's
        /// tool case lies in front of the south warehouse (bld_warehouse_09_b), and the transmitter mast on the open ground
        /// right of the generator, halfway to the building east of it (moved from the east comms building on 2026-11-15: it was too
        /// far from the fight). Checked against the built scene.</summary>
        static readonly RectInt ColdStoreHatch = new(104, 10, 3, 3), ToolCaseCells = new(91, 14, 2, 2), MastCells = new(68, 36, 2, 2);
        /// <summary>The marines' posts: one at each gate (the shelter post was dropped on 2026-11-07).</summary>
        static readonly (string name, Vector2 position, Vector2 patrol)[] Posts =
        {
            ("East gate", new(110.5f, 44f), new(0f, 3f)),
            ("North gate", new(56f, 74.5f), new(3f, 0f)),
            ("South gate", new(29f, 13.5f), new(3f, 0f)),
        };
        /// <summary>
        /// Turret build spots (the turret's centre). Each stands in an open square kept free of buildings and props,
        /// so it can fire several ways: the gate turrets near their gates, the shelter turret west of the shelter and
        /// the yard turret across the avenue from the generator.
        /// </summary>
        static readonly (string name, Vector2 position)[] BuildSpots =
        {
            ("East gate", new(109f, 38f)), ("North gate", new(62f, 67f)), ("South gate", new(21f, 13f)),
            ("Shelter", new(36f, 50f)), ("Yard", new(66f, 49f)),
        };
        /// <summary>
        /// The colony's buildings: PixelLab Pro sprites from Assets/Art/Sprites/Buildings, drawn at their real size
        /// (1x, same pixel size as everything else; see docs/ART_STYLE.md), each cropped to whole cells by
        /// Tools/Art/clean_sprites.py. The cell is the bottom-left corner; the footprint follows the sprite's own shape.
        /// Every version of the five big types is used at least once (a few twice, far apart); bld_machine_* are
        /// spare generator drafts used as machinery. Listed north to south.
        /// </summary>
        static readonly (string sprite, Vector2Int cell)[] ColonyBuildings =
        {
            ("bld_barracks_08_01", new(10, 73)), ("bld_barracks_08_02", new(41, 73)), ("bld_comms_13_01", new(33, 72)), ("bld_messhall_01_02", new(61, 72)),
            ("bld_barracks_08_03", new(87, 72)), ("bld_workshop_02_03", new(99, 72)), ("bld_messhall_01_01", new(22, 71)), ("bld_comms_13_01", new(108, 71)),
            ("bld_warehouse_07", new(69, 70)), ("bld_workshop_02_01", new(10, 65)), ("bld_workshop_02_02", new(33, 65)), ("bld_comms_13_02", new(43, 65)),
            ("bld_comms_13_03", new(87, 65)), ("bld_barracks_08_04", new(95, 65)), ("bld_machine_08", new(42, 57)), ("bld_workshop_02_04", new(18, 55)),
            ("bld_messhall_01_04", new(74, 55)), ("bld_workshop_14_01", new(87, 55)), ("bld_comms_19_01", new(104, 55)), ("bld_messhall_01_03", new(10, 54)),
            ("bld_messhall_04_01", new(96, 54)), ("bld_warehouse_09", new(60, 53)), ("bld_machine_03", new(109, 50)), ("bld_comms_13_04", new(17, 48)),
            ("bld_machine_05", new(24, 48)), ("bld_barracks_11_04", new(73, 48)), ("bld_barracks_08_02", new(95, 48)), ("bld_comms_19_02", new(17, 34)),
            ("bld_messhall_04_02", new(47, 34)), ("bld_workshop_14_03", new(74, 34)), ("bld_comms_19_03", new(95, 34)), ("bld_warehouse_07_a", new(34, 33)),
            ("bld_barracks_11_02", new(10, 27)), ("bld_barracks_08_01", new(33, 27)), ("bld_workshop_14_02", new(46, 27)), ("bld_messhall_04_03", new(58, 27)),
            ("bld_barracks_08_01", new(66, 27)), ("bld_comms_13_02", new(77, 27)), ("bld_barracks_11_03", new(87, 27)), ("bld_barracks_11_04", new(10, 17)),
            ("bld_workshop_14_04", new(58, 17)), ("bld_messhall_04_04", new(47, 16)), ("bld_warehouse_07_b", new(33, 15)), ("bld_warehouse_09_a", new(68, 15)),
            ("bld_warehouse_09_b", new(87, 15)), ("bld_warehouse_09_a", new(100, 15)), ("bld_comms_19_04", new(10, 10)), ("bld_machine_02", new(65, 10)),
            ("bld_machine_06", new(94, 10)),
            // Added 2026-11-13 in the empty patch left of the shelter, above its turret square (with a tank and a spool
            // beside it in ColonyProps).
            ("bld_messhall_04_02", new(34, 55)),
        };
        /// <summary>Buildings are drawn at 1x; kept as a constant so the footprint maths stays readable.</summary>
        const int BuildingScale = 1;
        /// <summary>Crate stacks (2x2, the bottom-left cell), each against one building's wall, off the pavement by the
        /// streets and at least 2 cells from anything else, so nobody gets stuck between them (2026-11-09). The two by the
        /// west fence below the avenue (10,33 and 15,37) were taken out on 2026-11-11 to make room for supply pad 2.</summary>
        static readonly Vector2Int[] Crates =
        {
            new(75, 13), new(23, 34), new(22, 69), new(97, 27), new(100, 32), new(112, 13), new(89, 13), new(91, 33), new(80, 76),
            new(80, 58), new(26, 55), new(107, 48), new(105, 67), new(15, 49), new(34, 13), new(107, 13), new(41, 13), new(102, 13),
            new(11, 52), new(110, 58), new(81, 36), new(49, 65), new(49, 69),
        };
        /// <summary>Single barrels and crates, placed like the crate stacks. They block walking, but shots fly over them
        /// and a rolling marine goes over them (the Props layer).</summary>
        static readonly (string tile, Vector2Int cell)[] SmallProps =
        {
            ("crate_wood", new(112, 49)), ("barrel", new(80, 71)), ("crate_military", new(53, 21)), ("crate_military", new(80, 19)), ("crate_wood", new(72, 69)), ("barrel", new(60, 16)),
            ("crate_wood", new(101, 36)), ("crate_wood", new(112, 22)), ("crate_wood", new(113, 54)), ("barrel", new(18, 69)), ("crate_military", new(63, 52)),
            ("barrel", new(28, 70)), ("crate_military", new(72, 50)), ("barrel", new(53, 37)), ("barrel", new(18, 65)), ("crate_military", new(41, 60)), ("crate_wood", new(63, 16)),
            ("barrel", new(70, 10)), ("crate_wood", new(99, 10)), ("barrel", new(63, 39)), ("barrel", new(48, 54)), ("crate_wood", new(108, 52)), ("crate_military", new(50, 15)),
            ("crate_military", new(112, 77)), ("barrel", new(20, 20)), ("crate_military", new(88, 33)), ("barrel", new(94, 48)), ("barrel", new(64, 10)), ("crate_wood", new(33, 34)),
        };
        static readonly Vector2[] SpawnPoints =
        {
            // None on the roads out of the gates (x 116+ at y 41-46, x 53-58 at y 80+, x 26-31 at y 0-7).
            new(120f, 14f), new(120f, 28f), new(120f, 58f), new(120f, 72f),
            new(14f, 84f), new(38f, 84f), new(76f, 84f), new(100f, 84f),
            new(12f, 4f), new(46f, 4f), new(70f, 4f), new(98f, 4f),
            new(4f, 24f), new(4f, 50f), new(4f, 70f),
        };
        /// <summary>
        /// Lamp posts with a floodlight, in mirrored pairs on either side of a street: the post's foot (on the
        /// pavement) and the way its arm reaches out over the street. A pair at each gate, at the avenue's two
        /// junctions and at three places along the avenue (those reach up or down, so the sprite is turned); since
        /// 2026-11-11 also where the north lane meets the north street and across the avenue from both junctions.
        /// </summary>
        static readonly (Vector2 foot, Vector2Int arm)[] Floodlights =
        {
            (new(52.47f, 76.625f), new(1, 0)), (new(59.53f, 76.625f), new(-1, 0)),
            (new(52.47f, 48.625f), new(1, 0)), (new(59.53f, 48.625f), new(-1, 0)),
            (new(25.47f, 10.625f), new(1, 0)), (new(32.53f, 10.625f), new(-1, 0)),
            (new(25.47f, 38.625f), new(1, 0)), (new(32.53f, 38.625f), new(-1, 0)),
            (new(113.625f, 40.47f), new(0, 1)), (new(113.625f, 47.53f), new(0, -1)),
            // The westmost pair stands near the fence (x 14.6 until 2026-11-11), clear of the south street's lamps.
            (new(10.625f, 40.47f), new(0, 1)), (new(10.625f, 47.53f), new(0, -1)),
            (new(73.625f, 40.47f), new(0, 1)), (new(73.625f, 47.53f), new(0, -1)),
            (new(92.625f, 40.47f), new(0, 1)), (new(92.625f, 47.53f), new(0, -1)),
            // Added 2026-11-11 for symmetry: where the north lane meets the north street, one each side, staggered
            // across the lane; a pair south of the avenue facing the north street's junction, and a pair north of the
            // avenue facing the south street's.
            (new(52.47f, 64.625f), new(1, 0)), (new(59.53f, 60.625f), new(-1, 0)),
            (new(52.625f, 40.47f), new(0, 1)), (new(59.375f, 40.47f), new(0, 1)),
            (new(24.625f, 47.53f), new(0, -1)), (new(33.375f, 47.53f), new(0, -1)),
            // And where the south lane crosses the south street, one each side, staggered across the lane.
            (new(25.47f, 26.625f), new(1, 0)), (new(32.53f, 22.625f), new(-1, 0)),
        };

        static bool IsStreet(int x, int y, out bool main)
        {
            main = false;
            bool any = false;
            foreach (var (area, isMain) in Streets)
            {
                if (area.Contains(new Vector2Int(x, y)))
                {
                    any = true;
                    main |= isMain;
                }
            }
            return any;
        }

        /// <summary>The three openings in the fence, 6 cells wide.</summary>
        static bool IsGate(int x, int y) =>
            (x == Colony.xMax - 1 && y >= 41 && y <= 46) ||
            (y == Colony.yMax - 1 && x >= 53 && x <= 58) ||
            (y == Colony.yMin && x >= 26 && x <= 31);

        [MenuItem(Menu + "Rebuild Everything (overwrites prefabs and scene)")]
        static void RebuildEverything()
        {
            ConfigureArt();
            var prefabs = BuildPrefabs();
            AssignMuzzleFlashes();
            BuildScene(prefabs, ScenePath, false);
            BuildScene(prefabs, SandboxPath, true);
            BuildBurrowsScene(prefabs);
        }

        [MenuItem(Menu + "Rebuild Dev Burrows (overwrites)")]
        static void RebuildBurrows() => BuildBurrowsScene(LoadPrefabs());

        /// <summary>Dev_Burrows: the sandbox night scene with the burrow test panel (Assets/Scripts/Dev/BurrowTester).</summary>
        static void BuildBurrowsScene(Prefabs prefabs)
        {
            BuildScene(prefabs, BurrowsPath, true);
            var scene = EditorSceneManager.OpenScene(BurrowsPath, OpenSceneMode.Single);
            new GameObject("Burrow Tester").AddComponent<GraveyardShift.Dev.BurrowTester>();
            EditorSceneManager.SaveScene(scene, BurrowsPath);
        }

        [MenuItem(Menu + "Rebuild Scene (overwrites)")]
        static void RebuildScene()
        {
            BuildScene(LoadPrefabs(), ScenePath, false);
        }

        [MenuItem(Menu + "Rebuild Dev Sandbox (overwrites)")]
        static void RebuildSandbox()
        {
            BuildScene(LoadPrefabs(), SandboxPath, true);
        }

        struct Prefabs
        {
            public GameObject marine, runner, crawler, brute, snatcher, spitter, leaper, bullet, splat, turret;
        }

        // ---------- Art ----------

        static void ConfigureArt()
        {
            ConfigureSprites(ArtFolder);
            foreach (string folder in new[] { SpriteFolder, EffectFolder, "Assets/Art/UI" })
            {
                if (AssetDatabase.IsValidFolder(folder))
                {
                    ConfigureSprites(folder);
                }
            }
        }

        /// <summary>Pixel-art sprite import settings for every texture in a folder.</summary>
        static void ConfigureSprites(string folder)
        {
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { folder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.spritePixelsPerUnit = Ppu;
                importer.filterMode = FilterMode.Point;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.mipmapEnabled = false;
                importer.alphaIsTransparency = true;
                var settings = new TextureImporterSettings();
                importer.ReadTextureSettings(settings);
                settings.spriteMeshType = SpriteMeshType.FullRect;
                if (Path.GetFileName(path).StartsWith("muzzle_") && folder == EffectFolder)
                {
                    // Muzzle flashes start at the barrel tip: the left edge's middle.
                    settings.spriteAlignment = (int)SpriteAlignment.LeftCenter;
                }
                if (Path.GetFileName(path).StartsWith("gun_") && folder == SpriteFolder)
                {
                    // A gun in hand hangs from its stock's end, half its height (rounded down) below its top edge,
                    // on a pixel corner: that point goes on the body at GunGrip.
                    importer.GetSourceTextureWidthAndHeight(out _, out int height);
                    settings.spriteAlignment = (int)SpriteAlignment.Custom;
                    settings.spritePivot = new Vector2(0f, (height - height / 2) / (float)height);
                }
                importer.SetTextureSettings(settings);
                importer.SaveAndReimport();
            }
        }

        const string SpriteFolder = "Assets/Art/Sprites";
        const string EffectFolder = "Assets/Art/Effects";

        /// <summary>A picked PixelLab sprite from Assets/Art/Sprites (Tools/Art/clean_sprites.py).</summary>
        static Sprite GameSprite(string name) =>
            AssetDatabase.LoadAssetAtPath<Sprite>($"{SpriteFolder}/{name}.png") ?? throw new FileNotFoundException($"{SpriteFolder}/{name}.png");

        /// <summary>
        /// Where a gun's barrel ends in a sprite drawn facing right, in the sprite's local space (cells from its pivot):
        /// the middle of the rightmost column of opaque pixels, at its outer edge, so the muzzle flash (pivot on its
        /// left edge) starts right at the tip. <paramref name="fallback"/> when the image can't be read.
        /// </summary>
        internal static Vector2 BarrelTip(Sprite sprite, Vector2 fallback)
        {
            string path = sprite != null ? AssetDatabase.GetAssetPath(sprite) : null;
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                return fallback;
            }
            var image = new Texture2D(2, 2);
            if (!image.LoadImage(File.ReadAllBytes(path)))
            {
                Object.DestroyImmediate(image);
                return fallback;
            }
            var rect = sprite.rect;
            int x0 = (int)rect.x, y0 = (int)rect.y, w = (int)rect.width, h = (int)rect.height;
            for (int x = w - 1; x >= 0; x--)
            {
                int low = -1, high = -1;
                for (int y = 0; y < h; y++)
                {
                    if (image.GetPixel(x0 + x, y0 + y).a > 0.5f)
                    {
                        low = low < 0 ? y : low;
                        high = y;
                    }
                }
                if (low >= 0)
                {
                    Object.DestroyImmediate(image);
                    float mid = (low + high + 1) * 0.5f;   // pixel rows from the bottom; the middle of the barrel
                    return new Vector2((x + 1 - sprite.pivot.x) / sprite.pixelsPerUnit, (mid - sprite.pivot.y) / sprite.pixelsPerUnit);
                }
            }
            Object.DestroyImmediate(image);
            return fallback;
        }

        /// <summary>The four muzzle flash looks of one gun (muzzle_&lt;kind&gt;_1..4), those that exist.</summary>
        internal static Sprite[] MuzzleLooks(string kind)
        {
            var looks = new System.Collections.Generic.List<Sprite>();
            for (int i = 1; i <= 4; i++)
            {
                var look = AssetDatabase.LoadAssetAtPath<Sprite>($"{EffectFolder}/muzzle_{kind}_{i}.png");
                if (look != null)
                {
                    looks.Add(look);
                }
            }
            return looks.ToArray();
        }

        /// <summary>
        /// Gives each weapon its flash looks and light, only where its data has none yet (the data assets are tuning
        /// and are never overwritten). The flamethrower gets no flash: its flames light up on their own.
        /// </summary>
        internal static void AssignMuzzleFlashes()
        {
            void Assign(string asset, string kind, float radius, float intensity, MuzzleFlash.Style style = MuzzleFlash.Style.PerShot)
            {
                var data = AssetDatabase.LoadAssetAtPath<WeaponData>($"Assets/Data/Weapons/{asset}.asset");
                if (data == null || (data.muzzleFlashes != null && data.muzzleFlashes.Length > 0))
                {
                    return;
                }
                data.muzzleFlashes = kind == null ? new Sprite[0] : MuzzleLooks(kind);
                data.flashLightRadius = radius;
                data.flashLightIntensity = intensity;
                data.flashStyle = style;
                EditorUtility.SetDirty(data);
            }
            Assign("Rifle", "rifle", 3.5f, 1.4f);
            Assign("MachineGun", "mg", 3.5f, 1.3f, MuzzleFlash.Style.Loop);
            Assign("Shotgun", "shotgun", 5f, 1.7f);
            Assign("Flamethrower", null, 0f, 0f);
            AssetDatabase.SaveAssets();
        }

        /// <summary>A small effect drawn by Tools/Art/draw_effects.py.</summary>
        static Sprite Effect(string name) =>
            AssetDatabase.LoadAssetAtPath<Sprite>($"{EffectFolder}/{name}.png") ?? throw new FileNotFoundException($"{EffectFolder}/{name}.png");

        static Sprite Art(string relativePath) =>
            AssetDatabase.LoadAssetAtPath<Sprite>($"{ArtFolder}/{relativePath}.png") ?? throw new FileNotFoundException($"{ArtFolder}/{relativePath}.png");

        static Tile TileAsset(string spriteName, bool blocking)
        {
            string path = $"{ArtFolder}/Tiles/{spriteName}.asset";
            var tile = AssetDatabase.LoadAssetAtPath<Tile>(path);
            if (tile == null)
            {
                tile = ScriptableObject.CreateInstance<Tile>();
                AssetDatabase.CreateAsset(tile, path);
            }
            tile.sprite = Art($"Tiles/{spriteName}");
            tile.colliderType = blocking ? Tile.ColliderType.Grid : Tile.ColliderType.None;
            EditorUtility.SetDirty(tile);
            return tile;
        }

        /// <summary>Loads a data asset, or creates it (with <paramref name="initialise"/> applied) when missing.</summary>
        // Player-facing names: Drooler (internal id spitter) and Hopper (leaper).
        const string DroolerHint = "New tonight: Droolers. When one swells up and glows green, it spits acid that pools on the ground. Dive roll out of the way.";
        const string HopperHint = "New tonight: Hoppers. When one crouches and flashes red, it's about to jump at you. Dive roll aside.";

        /// <summary>Share of their damage the small aliens (all but the Bruiser) do to the shelter and the generator.</summary>
        const float SwarmBuildingDamage = 0.333f;

        static T DataAsset<T>(string path, System.Action<T> initialise = null) where T : ScriptableObject
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset == null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                asset = ScriptableObject.CreateInstance<T>();
                initialise?.Invoke(asset);
                AssetDatabase.CreateAsset(asset, path);
            }
            return asset;
        }

        // ---------- Prefabs ----------

        static Prefabs LoadPrefabs() => new()
        {
            marine = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabFolder}/Marine.prefab"),
            runner = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabFolder}/Runner.prefab"),
            crawler = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabFolder}/Crawler.prefab"),
            brute = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabFolder}/Brute.prefab"),
            snatcher = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabFolder}/Snatcher.prefab"),
            spitter = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabFolder}/Spitter.prefab"),
            leaper = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabFolder}/Leaper.prefab"),
            bullet = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabFolder}/Bullet.prefab"),
            splat = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabFolder}/Splat.prefab"),
            turret = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabFolder}/Turret.prefab"),
        };

        static Prefabs BuildPrefabs()
        {
            Directory.CreateDirectory(PrefabFolder);
            var unlit = AssetDatabase.LoadAssetAtPath<Material>(UnlitMaterialPath);
            var rifle = DataAsset<WeaponData>("Assets/Data/Weapons/Rifle.asset");
            if (rifle.special == WeaponData.Special.None)
            {
                // The rifle asset predates upgrades; give it its grenade launcher once.
                rifle.special = WeaponData.Special.GrenadeLauncher;
                rifle.specialName = "grenade launcher";
                // Precise and hard-hitting; its rounds go through one alien into the next.
                rifle.damage = 14f; rifle.roundsPerSecond = 6f; rifle.spreadDegrees = 1.2f; rifle.projectileSpeed = 50f; rifle.pierce = 1;
                EditorUtility.SetDirty(rifle);
            }
            AssignWeaponIcons();
            AssignHeldGuns();
            var runnerData = DataAsset<AlienData>("Assets/Data/Aliens/Runner.asset", d => d.buildingDamage = SwarmBuildingDamage);

            // Marine
            var marine = new GameObject("Marine") { layer = GameLayers.Marines };
            Body2D(marine, 0.35f);
            Set(marine.AddComponent<Health>(), "_max", 100f);
            var body = Child(marine, "Body");
            var marineSprite = MakeSprite(Child(body, "Sprite"), GameSprite("marine_1"), 10);
            // The gun in hand, drawn over the body (the weapon picks its sprite and moves the muzzle to its tip).
            var gun = MakeSprite(Child(marineSprite.gameObject, "Gun"), null, 11);
            gun.transform.localPosition = GunGrip;
            var muzzle = Child(body, "Muzzle");
            // At the gun's tip in the default look; the squad moves it to each marine's own look (Squad._muzzles).
            muzzle.transform.localPosition = marineSprite.sprite != null ? (Vector3)BarrelTip(marineSprite.sprite, new Vector2(0.6f, -0.09f)) : new Vector3(0.6f, -0.09f, 0f);
            // The flash looks (Tools/Art/draw_muzzle_flashes.py) come from the weapon's data; their pivot is the barrel tip.
            var flash = MakeSprite(Child(muzzle, "Flash"), Effect("muzzle_rifle_1"), 12, unlit);
            flash.enabled = false;
            var flashLight = MakeLight(Child(muzzle, "Flash Light"), 3f, 1.2f, new Color(1f, 0.8f, 0.45f));
            flashLight.enabled = false;
            var flashlight = CastsShadows(MakeLight(Child(body, "Flashlight"), 11f, 1.45f, new Color(1f, 0.96f, 0.85f)));
            // The flashlight starts at the gun, just outside the marine's own shadow shape, which would otherwise shut
            // it in. The marine's shadow from it falls behind them, outside the beam.
            flashlight.transform.localPosition = new Vector3(MarineShadowRadius + 0.12f, 0f, 0f);
            ShadowShapes.Circle(marine, Vector2.zero, MarineShadowRadius, 8);
            // A gentler falloff than the other lights (0.6), so the beam reaches about 5 cells instead of 2.
            flashlight.falloffIntensity = 0.3f;
            flashlight.pointLightInnerAngle = 25f;
            flashlight.pointLightOuterAngle = 55f;
            flashlight.transform.localRotation = Quaternion.Euler(0f, 0f, -90f);
            MakeLight(Child(marine, "Glow"), 2.2f, 0.5f, new Color(0.8f, 0.85f, 1f));
            var weapon = marine.AddComponent<Weapon>();
            Set(weapon, "_data", rifle);
            Set(weapon, "_muzzle", muzzle.transform);
            Set(weapon, "_held", gun);
            var muzzleFlash = muzzle.AddComponent<MuzzleFlash>();
            Set(muzzleFlash, "_source", weapon);
            Set(muzzleFlash, "_sprite", flash);
            Set(muzzleFlash, "_light", flashLight);
            var marineComponent = marine.AddComponent<Marine>();
            Set(marineComponent, "_body", body.transform);
            Set(marineComponent, "_weapon", weapon);
            Set(marineComponent, "_sprite", marineSprite);
            Set(marineComponent, "_bloodPool", Effect("blood_pool"));
            marine.AddComponent<MarineAI>();

            var crawlerData = DataAsset<AlienData>("Assets/Data/Aliens/Crawler.asset", d =>
            {
                d.maxHealth = 12f; d.moveSpeed = 5.2f; d.damage = 5f; d.attackCooldown = 0.5f; d.aggroRange = 14f; d.buildingDamage = SwarmBuildingDamage;
            });
            // Crawlers dig burrows (BurrowManager); set on the existing asset too, which the builder otherwise leaves alone.
            if (!crawlerData.digs)
            {
                crawlerData.digs = true;
                EditorUtility.SetDirty(crawlerData);
            }
            var bruteData = DataAsset<AlienData>("Assets/Data/Aliens/Brute.asset", d =>
            {
                d.maxHealth = 1000f; d.moveSpeed = 2.4f; d.speedVariance = 0.05f; d.acceleration = 8f;
                d.damage = 22f; d.attackCooldown = 1.2f; d.targetsStructures = true;
                d.provokeDamage = 200f; d.provokeWindow = 4f; d.provokeSeconds = 3f; d.provokeRange = 3f;
                d.escortKind = runnerData; d.escortFromNight = 5; d.escortCount = 4; d.escortMaxCount = 8;
            });
            // Bruisers bring a ring of Sprinters from night 5; set on the existing asset too.
            if (bruteData.escortKind == null)
            {
                bruteData.escortKind = runnerData;
                EditorUtility.SetDirty(bruteData);
            }
            var runner = AlienPrefab("Runner", runnerData, 0.3f, "runner", unlit);
            var crawler = AlienPrefab("Crawler", crawlerData, 0.22f, "crawler", unlit);
            var brute = AlienPrefab("Brute", bruteData, 0.6f, "brute", unlit);
            // The Grabber: Sprinter speed, close to Bruiser health; it carries a colonist off (AbductionManager).
            var snatcherData = DataAsset<AlienData>("Assets/Data/Aliens/Snatcher.asset", d =>
            {
                d.maxHealth = 150f; d.moveSpeed = 4.2f; d.damage = 8f; d.attackCooldown = 0.8f; d.aggroRange = 0f; d.snatcher = true; d.buildingDamage = SwarmBuildingDamage;
            });
            var snatcher = AlienPrefab("Snatcher", snatcherData, 0.38f, "snatcher", unlit);
            // The spitting alien (internal id spitter): keeps its distance, rears up and spits a slow acid glob that
            // leaves a puddle. The jumping one (leaper): crouches and shakes, then jumps at the marine and lands hard.
            var spitterData = DataAsset<AlienData>("Assets/Data/Aliens/Spitter.asset", d =>
            {
                d.maxHealth = 45f; d.moveSpeed = 3.2f; d.damage = 6f; d.attackCooldown = 1f; d.aggroRange = 12f; d.nearerBuilding = true; d.buildingDamage = SwarmBuildingDamage;
                d.special = AlienData.Special.Spit; d.specialRange = 8f; d.windup = 0.7f; d.specialCooldown = 3.5f;
                d.specialDamage = 12f; d.specialSpeed = 6f; d.puddleRadius = 0.9f; d.puddleSeconds = 3.5f; d.puddleDamagePerSecond = 12f;
                d.firstSightingHint = DroolerHint;
            });
            var leaperData = DataAsset<AlienData>("Assets/Data/Aliens/Leaper.asset", d =>
            {
                d.maxHealth = 40f; d.moveSpeed = 3.8f; d.damage = 8f; d.attackCooldown = 0.9f; d.aggroRange = 12f; d.nearerBuilding = true; d.buildingDamage = SwarmBuildingDamage;
                d.special = AlienData.Special.Leap; d.specialRange = 6f; d.windup = 0.75f; d.specialCooldown = 3f;
                d.specialDamage = 28f; d.specialSpeed = 16f; d.leapHitRadius = 0.7f; d.recover = 0.9f;
                d.firstSightingHint = HopperHint;
            });
            // The first-sighting warnings, also filled in on assets made before they existed.
            if (string.IsNullOrEmpty(spitterData.firstSightingHint)) { spitterData.firstSightingHint = DroolerHint; EditorUtility.SetDirty(spitterData); }
            if (string.IsNullOrEmpty(leaperData.firstSightingHint)) { leaperData.firstSightingHint = HopperHint; EditorUtility.SetDirty(leaperData); }
            // The acid's sprites (Tools/Art/draw_effects.py) are kept on the asset even when it already exists.
            spitterData.globSprite = Effect("acid_glob");
            spitterData.puddleSprite = Effect("acid_puddle");
            EditorUtility.SetDirty(spitterData);
            var spitter = AlienPrefab("Spitter", spitterData, 0.32f, "spitter", unlit);
            var leaper = AlienPrefab("Leaper", leaperData, 0.3f, "leaper", unlit);
            var carried = MakeSprite(Child(snatcher.transform.Find("Body").gameObject, "Carried"), GameSprite("colonist_1"), 7);
            // Held out in front of the claws, drawn over the Grabber so it reads clearly.
            carried.transform.localPosition = new Vector3(0.7f, 0f, 0f);
            carried.transform.localScale = new Vector3(0.75f, 0.75f, 1f);
            carried.enabled = false;
            Set(snatcher.GetComponent<Alien>(), "_carried", carried);
            // Ten different colonists (colonist_1 to colonist_10), one picked at random for each grab.
            Set(snatcher.GetComponent<Alien>(), "_colonists", Enumerable.Range(1, 10)
                .Select(i => (Object)GameSprite($"colonist_{i}")).ToArray());

            var bullet = new GameObject("Bullet");
            MakeSprite(bullet, Effect("bullet"), 20, unlit);
            var splat = new GameObject("Splat");
            MakeSprite(splat, GameSprite("splat_1"), -90);
            // The PixelLab Pro splats are 32 px; at 0.6 they're about 1.2 cells, a bit smaller than a Sprinter.
            splat.transform.localScale = new Vector3(0.6f, 0.6f, 1f);

            var turret = new GameObject("Turret") { layer = GameLayers.Structures };
            var turretBase = MakeSprite(turret, GameSprite("turret_base"), 4);
            // The base casts the shadow (the head turns, and its search beam casts none).
            ShadowShapes.FromSprite(turret, turretBase.sprite);
            var head = Child(turret, "Head");
            MakeSprite(head, GameSprite("turret_head"), 6);
            // A narrow search beam that turns with the head (no shadows, to keep it cheap).
            var beam = MakeLight(Child(head, "Search Beam"), 9f, 0.55f, new Color(0.85f, 0.92f, 1f));
            beam.pointLightInnerAngle = 8f;
            beam.pointLightOuterAngle = 26f;
            beam.transform.localRotation = Quaternion.Euler(0f, 0f, -90f);
            var turretMuzzle = Child(head, "Muzzle");
            turretMuzzle.transform.localPosition = BarrelTip(head.GetComponent<SpriteRenderer>().sprite, new Vector2(0.65f, 0f));
            var turretLight = MakeLight(Child(turret, "Light"), 1.5f, 0.5f, new Color(1f, 0.4f, 0.3f));
            var turretFlash = MakeSprite(Child(turretMuzzle, "Flash"), Effect("muzzle_turret_1"), 11, unlit);
            turretFlash.enabled = false;
            var turretFlashLight = MakeLight(Child(turretMuzzle, "Flash Light"), 3f, 1.3f, new Color(1f, 0.8f, 0.45f));
            turretFlashLight.enabled = false;
            turret.AddComponent<CircleCollider2D>().radius = 0.45f;
            Set(turret.AddComponent<Health>(), "_max", 150f);
            turret.AddComponent<Structure>();
            var turretComponent = turret.AddComponent<Turret>();
            Set(turretComponent, "_head", head.transform);
            Set(turretComponent, "_muzzle", turretMuzzle.transform);
            Set(turretComponent, "_baseSprite", turretBase);
            Set(turretComponent, "_wreckSprite", GameSprite("turret_wreck"));
            Set(turretComponent, "_light", turretLight.gameObject);
            var turretMuzzleFlash = turretMuzzle.AddComponent<MuzzleFlash>();
            Set(turretMuzzleFlash, "_source", turretComponent);
            Set(turretMuzzleFlash, "_sprite", turretFlash);
            Set(turretMuzzleFlash, "_light", turretFlashLight);
            Set(turretMuzzleFlash, "_looks", MuzzleLooks("turret"));

            var result = new Prefabs
            {
                marine = SavePrefab(marine),
                runner = SavePrefab(runner),
                crawler = SavePrefab(crawler),
                brute = SavePrefab(brute),
                snatcher = SavePrefab(snatcher),
                spitter = SavePrefab(spitter),
                leaper = SavePrefab(leaper),
                bullet = SavePrefab(bullet),
                splat = SavePrefab(splat),
                turret = SavePrefab(turret),
            };
            AssetDatabase.SaveAssets();
            return result;
        }

        /// <summary>All weapons, rifle first. Assets are created with starting values only when missing.</summary>
        static WeaponData[] Armory() => new[]
        {
            DataAsset<WeaponData>("Assets/Data/Weapons/Rifle.asset"),
            DataAsset<WeaponData>("Assets/Data/Weapons/Shotgun.asset", w =>
            {
                w.id = "shotgun"; w.displayName = "Shotgun"; w.price = 200;
                w.roundsPerSecond = 1.4f; w.damage = 9f; w.magazineSize = 6; w.reloadSeconds = 2.2f;
                w.spreadDegrees = 14f; w.projectileSpeed = 32f; w.range = 9f; w.pellets = 7; w.ammoPerShot = 3;
                w.projectileSprite = Effect("pellet");
                w.special = WeaponData.Special.Knockback; w.specialName = "knockback rounds"; w.knockback = 4f;
            }),
            DataAsset<WeaponData>("Assets/Data/Weapons/MachineGun.asset", w =>
            {
                w.id = "mg"; w.displayName = "Machine gun"; w.price = 300;
                w.roundsPerSecond = 14f; w.damage = 7f; w.magazineSize = 150; w.reloadSeconds = 4.5f;
                w.spreadDegrees = 7f; w.projectileSpeed = 40f; w.range = 16f;
                w.spinUpSeconds = 0.8f; w.spinUpStartFraction = 0.35f; w.moveSpeedWhileFiring = 0.6f;
                w.special = WeaponData.Special.Piercing; w.specialName = "brace and piercing rounds"; w.specialPierce = 2;
            }),
            DataAsset<WeaponData>("Assets/Data/Weapons/Flamethrower.asset", w =>
            {
                w.id = "flamer"; w.displayName = "Flamethrower"; w.price = 350;
                w.roundsPerSecond = 18f; w.damage = 6f; w.magazineSize = 150; w.reloadSeconds = 2.5f;
                w.spreadDegrees = 22f; w.projectileSpeed = 8f; w.range = 5.5f; w.pellets = 3;
                w.pierce = 3; w.fadeOut = true;
                w.special = WeaponData.Special.Burning; w.specialName = "fire line and sticky fuel"; w.burnDamagePerSecond = 12f; w.burnSeconds = 3f;
                w.projectileSprite = GameSprite("flame");
                // The PixelLab flame is 32 px: 0.2 cells at the start, 0.7 at the end.
                float px = w.projectileSprite.rect.width;
                w.startScale = 6.4f / px; w.endScale = 22.4f / px;
            }),
        };

        static GameObject AlienPrefab(string name, AlienData data, float radius, string art, Material unlit)
        {
            var root = new GameObject(name) { layer = GameLayers.Aliens };
            Body2D(root, radius);
            root.GetComponent<Rigidbody2D>().mass = radius * radius * 10f;
            Set(root.AddComponent<Health>(), "_max", data.maxHealth);
            var body = Child(root, "Body");
            var bodySprite = MakeSprite(Child(body, "Sprite"), GameSprite(art), 5);
            var eyesSprite = MakeSprite(Child(body, "Eyes"), GameSprite($"{art}_eyes"), 6, unlit);
            // A soft blob shadow nearly the size of the drawn alien (90% of its shorter side), leaning away from the
            // lights (Settings → Alien shadows).
            var drawn = OpaqueArea(bodySprite.sprite, 1f).size;
            Set(root.AddComponent<AlienShadow>(), "_radius", Mathf.Min(drawn.x, drawn.y) * 0.5f * 0.9f);
            var alien = root.AddComponent<Alien>();
            Set(alien, "_data", data);
            Set(alien, "_body", body.transform);

            // PixelLab move and bite animations (Tools/Art/animate.py, cleaned into Assets/Art/Sprites/Anim).
            var move = AnimFrames($"{art}_move", false);
            if (move.Length > 0)
            {
                var animator = root.AddComponent<AlienAnimator>();
                Set(animator, "_body", bodySprite);
                Set(animator, "_eyes", eyesSprite);
                Set(animator, "_move", move.Cast<Object>().ToArray());
                Set(animator, "_moveEyes", AnimFrames($"{art}_move", true).Cast<Object>().ToArray());
                Set(animator, "_bite", AnimFrames($"{art}_bite", false).Cast<Object>().ToArray());
                Set(animator, "_biteEyes", AnimFrames($"{art}_bite", true).Cast<Object>().ToArray());
                Set(animator, "_carry", AnimFrames($"{art}_carry", false).Cast<Object>().ToArray());
                Set(animator, "_carryEyes", AnimFrames($"{art}_carry", true).Cast<Object>().ToArray());
                // More looks: <art>_2, <art>_3 ... with their own animations (Anim/<art>_2_move and so on).
                var looks = new List<string>();
                for (int n = 2; AssetDatabase.IsValidFolder($"{SpriteFolder}/Anim/{art}_{n}_move"); n++)
                {
                    looks.Add($"{art}_{n}");
                }
                var so = new SerializedObject(animator);
                var lookArray = so.FindProperty("_looks");
                lookArray.arraySize = looks.Count;
                for (int i = 0; i < looks.Count; i++)
                {
                    var look = lookArray.GetArrayElementAtIndex(i);
                    foreach (var (field, anim, eyes) in new[] { ("move", "move", false), ("moveEyes", "move", true), ("bite", "bite", false),
                        ("biteEyes", "bite", true), ("carry", "carry", false), ("carryEyes", "carry", true) })
                    {
                        var frames = AnimFrames($"{looks[i]}_{anim}", eyes);
                        var list = look.FindPropertyRelative(field);
                        list.arraySize = frames.Length;
                        for (int f = 0; f < frames.Length; f++)
                        {
                            list.GetArrayElementAtIndex(f).objectReferenceValue = frames[f];
                        }
                    }
                }
                so.ApplyModifiedPropertiesWithoutUndo();
                Set(animator, "_moveFps", art == "brute" ? 8f : 12f);
                Set(animator, "_biteFps", art == "brute" ? 10f : 12f);
                Set(animator, "_referenceSpeed", data.moveSpeed);
            }
            return root;
        }

        /// <summary>The frames of an animation in Assets/Art/Sprites/Anim/(name), in order, or their eye layers.</summary>
        static Sprite[] AnimFrames(string name, bool eyes)
        {
            string folder = $"{SpriteFolder}/Anim/{name}";
            if (!AssetDatabase.IsValidFolder(folder))
            {
                return new Sprite[0];
            }
            return Directory.GetFiles(folder, "frame_*.png")
                .Where(f => f.EndsWith("_eyes.png") == eyes)
                .OrderBy(f => f)
                .Select(f => AssetDatabase.LoadAssetAtPath<Sprite>(f.Replace('\\', '/')))
                .Where(s => s != null)
                .ToArray();
        }

        static GameObject SavePrefab(GameObject root)
        {
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabFolder}/{root.name}.prefab");
            Object.DestroyImmediate(root);
            return prefab;
        }

        static void Body2D(GameObject go, float radius)
        {
            var rb = go.AddComponent<Rigidbody2D>();
            rb.gravityScale = 0f;
            rb.freezeRotation = true;
            rb.interpolation = RigidbodyInterpolation2D.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            go.AddComponent<CircleCollider2D>().radius = radius;
        }

        // ---------- Scene ----------

        /// <summary>Builds the night scene; the dev sandbox is the same scene in dev mode, outside the build.</summary>
        static void BuildScene(Prefabs prefabs, string path, bool devSandbox)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Camera: renders at 640x360 and upscales, so rotated sprites and lights stay on the pixel grid.
            var cameraObject = new GameObject("Main Camera") { tag = "MainCamera" };
            cameraObject.transform.position = new Vector3(MapCenter.x, MapCenter.y, -10f);
            var camera = cameraObject.AddComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = 360f / Ppu / 2f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            cameraObject.AddComponent<UniversalAdditionalCameraData>();
            cameraObject.AddComponent<AudioListener>();
            var pixelPerfect = cameraObject.AddComponent<PixelPerfectCamera>();
            pixelPerfect.assetsPPU = Ppu;
            pixelPerfect.refResolutionX = 960;
            pixelPerfect.refResolutionY = 540;
            // Always show exactly 960x540 of the map (60x34 cells), scaled to fill the window, so every player sees
            // the same area. 1080p is the standard: one art pixel is exactly 2x2 screen pixels there (4x4 at 4K).
            pixelPerfect.cropFrame = PixelPerfectCamera.CropFrame.StretchFill;
            pixelPerfect.gridSnapping = PixelPerfectCamera.GridSnapping.UpscaleRenderTexture;

            var global = MakeLight(new GameObject("Global Light 2D"), 0f, 0.11f, new Color(0.55f, 0.62f, 0.85f));
            global.lightType = Light2D.LightType.Global;

            var tilemaps = BuildMap();
            // Buildings, crates, props, barrels, lamp posts, turrets and marines cast shadows from their own drawn
            // outlines (ShadowShapes); the see-through fence doesn't.
            BuildShelter();
            BuildGenerator();

            var lights = new GameObject("Floodlights");
            // The lamps on each breaker's circuit (the lights-out side task): the north-east one has the north-east
            // quarter, the east half of the avenue and the east gate; the south-west one the south gate, the south
            // street and the west end of the avenue's south side.
            var breakerLamps = new[] { new List<Object>(), new List<Object>() };
            var allLamps = new List<Floodlight>();
            foreach (var (foot, arm) in Floodlights)
            {
                // The sprite's arm points right (east). Mirrored for west; turned a quarter clockwise for south, and
                // mirrored first for north, so the two posts of a pair are mirror images.
                bool mirrored = arm.x < 0 || arm.y > 0;
                float side = mirrored ? -1f : 1f;
                var turn = Quaternion.Euler(0f, 0f, arm.y != 0 ? -90f : 0f);
                var flood = CastsShadows(MakeLight(Child(lights, "Floodlight"), 7.5f, 1.15f, new Color(0.75f, 0.85f, 1f)));
                // The light pools on the ground under the lamp head, a cell out over the street.
                flood.transform.position = foot + (Vector2)(turn * new Vector2(side, 0.6f));
                var floodlight = flood.gameObject.AddComponent<Floodlight>();
                allLamps.Add(floodlight);
                if (foot.x > 56f && foot.y > 39f)
                {
                    breakerLamps[0].Add(floodlight);
                }
                else if (foot.x < 56f && foot.y < 44f)
                {
                    breakerLamps[1].Add(floodlight);
                }
                // The top-down PixelLab Pro lamp (Art Style Pass) as the post: its round base sits on the foot, the arm
                // and the lit head reach out over the street, where the light pools. It sorts by its foot like a
                // marine, so a marine north of it walks behind the pole, and its foot blocks like the fence (marines
                // and aliens can't walk through it; shots fly past).
                var lampRoot = DepthSorted(Child(lights, "Lamp Post"), foot);
                var post = MakeSprite(Child(lampRoot, "Sprite"), GameSprite("lamp_post"), 0);
                post.flipX = mirrored;
                post.transform.localRotation = turn;
                post.transform.localPosition = turn * new Vector2(0.03f * side, 0.375f);
                lampRoot.layer = GameLayers.Fence;
                lampRoot.AddComponent<CircleCollider2D>().radius = 0.45f;
                // Only the round base casts a shadow: the arm and head reach out over the lamp's own light, which
                // a caster around it would shut in. Its own floodlight's wedge is kept soft (Floodlight).
                ShadowShapes.Circle(lampRoot, Vector2.zero, LampShadowRadius);
            }

            var spawnRoot = new GameObject("Spawn Points");
            var spawnPoints = new List<Object>();
            foreach (var position in SpawnPoints)
            {
                var point = Child(spawnRoot, "Spawn Point");
                point.transform.position = position;
                spawnPoints.Add(point.transform);
            }

            var systems = new GameObject("Night Systems");
            var input = systems.AddComponent<GameInput>();
            Set(input, "_actions", AssetDatabase.LoadAssetAtPath<InputActionAsset>("Assets/Settings/Input/GameControls.inputactions"));
            Set(systems.AddComponent<NightController>(), "_input", input);
            var grid = systems.AddComponent<ColonyGrid>();
            Set(grid, "_ground", tilemaps.ground);
            Set(grid, "_blocking", new Object[] { tilemaps.walls, tilemaps.fence, tilemaps.props });
            // The map itself: the camera, the day map and the aliens' paths stay inside it (nothing is drawn past
            // its edge; the view outside is black).
            Set(grid, "_mapArea", new RectInt(0, 0, MapWidth, MapHeight));
            var projectiles = systems.AddComponent<ProjectilePool>();
            Set(projectiles, "_bulletPrefab", prefabs.bullet.GetComponent<SpriteRenderer>());
            Set(projectiles, "_grenadeSprite", Effect("grenade"));
            Set(projectiles, "_explosionSprite", GameSprite("explosion"));
            var decals = systems.AddComponent<DecalPool>();
            Set(decals, "_decalPrefab", prefabs.splat.GetComponent<SpriteRenderer>());
            Set(decals, "_variants", new Object[] { GameSprite("splat_1"), GameSprite("splat_2"), GameSprite("splat_3") });
            var ventPoints = new List<Object>();
            foreach (var vent in Vents)
            {
                var point = Child(spawnRoot, "Vent");
                point.transform.position = new Vector3(vent.x + 0.5f, vent.y + 0.5f);
                ventPoints.Add(point.transform);
            }
            var aliens = new GameObject("Aliens");
            var spawners = new AlienSpawner[]
            {
                // Caps per kind; the night's pacing caps the total (up to the night 10 horde's 280).
                Spawner(aliens, "Runners", prefabs.runner, spawnPoints, 1, 230, 1.5f, new AnimationCurve(new Keyframe(0f, 0.7f), new Keyframe(0.7f, 2.8f), new Keyframe(1f, 3.6f))),
                Spawner(aliens, "Crawlers", prefabs.crawler, ventPoints, 2, 50, 0.3f, new AnimationCurve(new Keyframe(0f, 0.1f), new Keyframe(1f, 0.6f)), spawnPoints, 0.5f),
                Spawner(aliens, "Brutes", prefabs.brute, spawnPoints, 3, 16, 1.5f, new AnimationCurve(new Keyframe(0f, 0.02f), new Keyframe(1f, 0.1f))),
                Spawner(aliens, "Spitters", prefabs.spitter, spawnPoints, 5, 20, 1.5f, new AnimationCurve(new Keyframe(0f, 0.04f), new Keyframe(1f, 0.22f))),
                Spawner(aliens, "Leapers", prefabs.leaper, spawnPoints, 6, 24, 1.5f, new AnimationCurve(new Keyframe(0f, 0.05f), new Keyframe(1f, 0.26f))),
            };

            // Burrows: holes Crawlers dig inside the fence, entry points for Sprinters and Crawlers from then on. They keep
            // clear of the shelter, the generator, the vents and the gates.
            var burrows = new GameObject("Burrows").AddComponent<BurrowManager>();
            Set(burrows, "_holeSprite", Effect("burrow"));
            Set(burrows, "_spawners", new Object[] { spawners[0], spawners[1] });
            Set(burrows, "_area", new RectInt(Colony.xMin + 2, Colony.yMin + 2, Colony.width - 4, Colony.height - 4));
            var keepClear = new List<Vector2> { new(Colony.xMax - 1f, 44f), new(56f, Colony.yMax - 1f), new(29f, Colony.yMin + 1f) };
            // At least 12 cells from the shelter and the generator (2026-11-09; was 4).
            Set(burrows, "_keepFar", new[] { ShelterCells.center, GeneratorCells.center });
            keepClear.AddRange(Vents.Select(v => new Vector2(v.x + 0.5f, v.y + 0.5f)));
            Set(burrows, "_keepClear", keepClear.ToArray());

            // Grabbers come up at a vent or a burrow and run with a colonist for a gate or a vent.
            // Side tasks (SideTasks), each at one of its two places a night. Both landing pads and both breaker boxes
            // are always on the map.
            var tasks = new GameObject("Side Tasks").AddComponent<SideTasks>();
            // The picked PixelLab Pro pad.
            var padArt = GameSprite("landing_pad");
            var pads = new List<SideTasks.Place>();
            foreach (var (cells, where) in SupplyPads)
            {
                var pad = Child(tasks.gameObject, "Landing Pad");
                pad.transform.position = cells.center;
                if (padArt != null)
                {
                    MakeSprite(pad, padArt, -97);
                }
                pads.Add(new SideTasks.Place { where = where, point = pad.transform });
            }
            Set(tasks, "_pads", pads.ToArray());
            var hideouts = new List<SideTasks.Place>();
            foreach (var (cells, where) in ColonistHideouts)
            {
                var hideout = Child(tasks.gameObject, "Colonist Hideout");
                hideout.transform.position = cells.center;
                hideouts.Add(new SideTasks.Place { where = where, point = hideout.transform });
            }
            Set(tasks, "_hideouts", hideouts.ToArray());
            Set(tasks, "_colonistSprites", Enumerable.Range(1, 10)
                .Select(i => (Object)GameSprite($"colonist_{i}")).ToArray());
            // The breaker boxes, each against a comms building; they block like crates.
            var breakerArt = GameSprite("breaker_box");
            var breakers = new List<SideTasks.Place>();
            for (int i = 0; i < BreakerBoxes.Length; i++)
            {
                var breaker = Child(tasks.gameObject, "Breaker Box");
                breaker.transform.position = BreakerBoxes[i].cells.center;
                MakeSprite(breaker, breakerArt, -44);
                breakers.Add(new SideTasks.Place
                {
                    where = BreakerBoxes[i].where,
                    point = breaker.transform,
                    lamps = breakerLamps[i].Cast<Floodlight>().ToArray(),
                });
            }
            Set(tasks, "_breakers", breakers.ToArray());
            // The story's quest (Story, SideTasks.Quest): the cold store's hatch by the mine head (a concrete pad that
            // blocks its cells; its look follows the story, Story.Hatch, with a cold light when frosted or open), where
            // Ilić's tool case lies, and the transmitter mast right of the generator, which is only there on night
            // 10 (it blocks its cells and the aliens go for it like a building).
            var hatch = Child(tasks.gameObject, "Cold Store Hatch");
            hatch.transform.position = ColdStoreHatch.center;
            Set(tasks, "_hatchSprite", MakeSprite(hatch, GameSprite("cold_store_hatch"), -44));
            Set(tasks, "_hatchPlain", GameSprite("cold_store_hatch"));
            Set(tasks, "_hatchFrosted", GameSprite("cold_store_hatch_frost"));
            Set(tasks, "_hatchOpen", GameSprite("cold_store_hatch_open"));
            var hatchLight = MakeLight(Child(hatch, "Cold Light"), 3.5f, 1.2f, new Color(0.55f, 0.85f, 1f));
            hatchLight.enabled = false;
            Set(tasks, "_hatchLight", hatchLight);
            Set(tasks, "_hatch", hatch.transform);
            // The data core lies on the open ground just north of the pad.
            var dataCore = Child(tasks.gameObject, "Data Core Point");
            dataCore.transform.position = new Vector2(ColdStoreHatch.center.x, ColdStoreHatch.yMax + 0.6f);
            Set(tasks, "_dataCorePoint", dataCore.transform);
            var toolCase = Child(tasks.gameObject, "Tool Case Point");
            toolCase.transform.position = ToolCaseCells.center;
            Set(tasks, "_toolCasePoint", toolCase.transform);
            Set(tasks, "_toolCaseSprite", GameSprite("tool_case"));
            Set(tasks, "_dataCoreSprite", GameSprite("data_core"));
            var mast = new GameObject("Transmitter Mast") { layer = GameLayers.Structures };
            mast.transform.SetParent(tasks.transform, false);
            mast.transform.position = MastCells.center;
            MakeSprite(Child(mast, "Sprite"), GameSprite("transmitter_mast"), -44);
            mast.AddComponent<BoxCollider2D>().size = new Vector2(MastCells.width - 0.2f, MastCells.height - 0.2f);
            Set(mast.AddComponent<Health>(), "_max", 600f);
            Set(tasks, "_mast", mast.AddComponent<Structure>());
            mast.SetActive(false);
            var mastWreck = Child(tasks.gameObject, "Transmitter Mast Wreck");
            mastWreck.transform.position = MastCells.center;
            MakeSprite(mastWreck, GameSprite("transmitter_mast_wreck"), -44);
            mastWreck.SetActive(false);
            Set(tasks, "_mastWreck", mastWreck);
            // The supply crate (the picked PixelLab Pro crate, 2x2 cells, with a lamp on the lid).
            Set(tasks, "_crateSprite", GameSprite("supply_crate"));
            // Fans, lit windows, beacons, smoke, the pads' lights and windsocks, moths (NightSceneBuilder.Ambient).
            BuildAmbient(breakerLamps, allLamps);

            var abductions = new GameObject("Abductions").AddComponent<AbductionManager>();
            Set(abductions, "_prefab", prefabs.snatcher.GetComponent<Alien>());
            Set(abductions, "_burrows", spawnPoints.ToArray());
            Set(abductions, "_vents", ventPoints.ToArray());
            var escapes = new List<Vector2>
            {
                new(Colony.xMax + 1f, 44f), new(56f, Colony.yMax + 1.5f), new(29f, Colony.yMin - 1.5f),
            };
            escapes.AddRange(Vents.Select(v => new Vector2(v.x + 0.5f, v.y + 0.5f)));
            Set(abductions, "_escapePoints", escapes.ToArray());

            var player = new GameObject("Player").AddComponent<PlayerMarineInput>();
            Set(player, "_input", input);
            Set(player, "_camera", camera);
            // The gamepad grenade's landing marker: the crosshair in orange, hidden until LT is held.
            var grenadeMarker = MakeSprite(Child(player.gameObject, "Grenade Marker"), Effect("crosshair"), 31,
                AssetDatabase.LoadAssetAtPath<Material>(UnlitMaterialPath));
            grenadeMarker.color = new Color(1f, 0.55f, 0.15f);
            grenadeMarker.enabled = false;
            Set(player, "_grenadeMarker", grenadeMarker);
            Set(cameraObject.AddComponent<CameraFollow>(), "_player", player);

            var unlit = AssetDatabase.LoadAssetAtPath<Material>(UnlitMaterialPath);
            var aimHelperObject = new GameObject("Aim Helper");
            var crosshair = MakeSprite(Child(aimHelperObject, "Crosshair"), Effect("crosshair"), 30, unlit);
            var laser = Child(aimHelperObject, "Laser").AddComponent<LineRenderer>();
            laser.sharedMaterial = unlit;
            laser.useWorldSpace = true;
            laser.positionCount = 2;
            laser.widthMultiplier = 1f / Ppu;
            laser.startColor = new Color(1f, 0.15f, 0.1f, 0.7f);
            laser.endColor = new Color(1f, 0.15f, 0.1f, 0.25f);
            laser.sortingOrder = 15;
            var aimHelper = aimHelperObject.AddComponent<AimHelper>();
            Set(aimHelper, "_input", input);
            Set(aimHelper, "_player", player);
            Set(aimHelper, "_crosshair", crosshair);
            Set(aimHelper, "_laser", laser);

            var unlitMarkers = AssetDatabase.LoadAssetAtPath<Material>(UnlitMaterialPath);
            var postRoot = new GameObject("Posts");
            var posts = new List<Object>();
            foreach (var (name, position, patrol) in Posts)
            {
                var postObject = Child(postRoot, $"Post - {name}");
                postObject.transform.position = position;
                var post = postObject.AddComponent<Post>();
                Set(post, "_displayName", name);
                Set(post, "_patrolOffset", patrol);
                Set(post, "_marker", MakeSprite(postObject, Art("Effects/post_marker"), 8, unlitMarkers));
                posts.Add(post);
            }
            var spotRoot = new GameObject("Build Spots");
            var spots = new List<Object>();
            foreach (var (name, position) in BuildSpots)
            {
                var spotObject = Child(spotRoot, $"Build Spot - {name}");
                spotObject.transform.position = position;
                var spot = spotObject.AddComponent<BuildSpot>();
                Set(spot, "_displayName", name);
                Set(spot, "_marker", MakeSprite(spotObject, Art("Effects/build_spot"), 3, unlitMarkers));
                spots.Add(spot);
            }

            var squad = new GameObject("Squad").AddComponent<Squad>();
            Set(squad, "_marinePrefab", prefabs.marine.GetComponent<Marine>());
            Set(squad, "_player", player);
            // Local co-op: player 2 joins with Start on another pad; the camera splits when the two are far apart.
            var coop = systems.AddComponent<CoopPlayers>();
            Set(coop, "_squad", squad);
            Set(coop, "_player1", player);
            Set(coop, "_input1", input);
            Set(coop, "_aimHelper1", aimHelper);
            Set(cameraObject.GetComponent<CameraFollow>(), "_squad", squad);
            var split = cameraObject.AddComponent<GraveyardShift.World.SplitScreen>();
            Set(split, "_squad", squad);
            Set(split, "_composite", SplitCompositeMaterial());
            Set(squad, "_posts", posts.ToArray());
            // Each marine's own sprite (the PixelLab squad).
            var lookIndices = Enumerable.Range(1, 9).ToArray();
            Set(squad, "_looks", lookIndices.Select(i => (Object)GameSprite($"marine_{i}")).ToArray());
            Set(squad, "_muzzles", lookIndices.Select(i => BarrelTip(GameSprite($"marine_{i}"), new Vector2(0.6f, -0.09f))).ToArray());
            // Each look's dive roll (Anim/marine_roll_<n>), used only when every look has one of the same length.
            var rolls = lookIndices.Select(i => AnimFrames($"marine_roll_{i}", false)).ToArray();
            int rollCount = rolls.Length > 0 ? rolls[0].Length : 0;
            bool rollsOk = rollCount > 0 && rolls.All(r => r.Length == rollCount);
            Set(squad, "_rollFrames", rollsOk ? rolls.SelectMany(r => r).Cast<Object>().ToArray() : new Object[0]);
            Set(squad, "_rollFrameCount", rollsOk ? rollCount : 0);
            var deaths = lookIndices.Select(i => AnimFrames($"marine_death_{i}", false)).ToArray();
            int deathCount = deaths.Length > 0 ? deaths[0].Length : 0;
            bool deathsOk = deathCount > 0 && deaths.All(r => r.Length == deathCount);
            Set(squad, "_deathFrames", deathsOk ? deaths.SelectMany(r => r).Cast<Object>().ToArray() : new Object[0]);
            Set(squad, "_deathFrameCount", deathsOk ? deathCount : 0);

            var hud = BuildHud(player, squad, camera);
            var (menu, day) = BuildMenus();
            var eventSystem = new GameObject("EventSystem");
            eventSystem.AddComponent<EventSystem>();
            eventSystem.AddComponent<InputSystemUIInputModule>();

            var director = systems.AddComponent<ShiftDirector>();
            var settings = DataAsset<CampaignSettings>("Assets/Data/CampaignSettings.asset");
            settings.armory = Armory();
            if (settings.traits == null)
            {
                settings.traits = DataAsset<TraitList>("Assets/Data/Traits.asset");
            }
            AssignLooks(settings);
            EditorUtility.SetDirty(settings);
            Set(director, "_settings", settings);
            Set(director, "_night", systems.GetComponent<NightController>());
            Set(director, "_squad", squad);
            Set(director, "_spawners", spawners);
            // Front end art (title background, PixelLab panel and button); empty if missing, which the title copes with.
            Set(director, "_titleArt", AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/UI/title.png"));
            Set(director, "_panelArt", AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/UI/panel.png"));
            Set(director, "_shelterIcon", Effect("hud_shelter"));
            Set(director, "_powerIcon", Effect("hud_power"));
            Set(director, "_dayFrameArt", UiArt("map_frame"));
            Set(director, "_dayPanelArt", UiArt("day_panel"));
            Set(director, "_backdropArt", BackdropArt());
            Set(director, "_buttonArt", AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/UI/button.png"));
            Set(director, "_buildSpots", spots.ToArray());
            Set(director, "_turretPrefab", prefabs.turret.GetComponent<Turret>());
            Set(director, "_camera", camera);
            Set(director, "_pixelPerfect", pixelPerfect);
            Set(director, "_globalLight", global);
            Set(director, "_menu", menu);
            Set(director, "_day", day);
            Set(director, "_nightHud", hud);
            Set(director, "_devSandbox", devSandbox);
            if (devSandbox)
            {
                new GameObject("AI Debug Overlay").AddComponent<GraveyardShift.Dev.AiDebugOverlay>();
            }

            var weather = systems.AddComponent<NightWeather>();
            Set(weather, "_camera", camera);
            Set(director, "_weather", weather);
            Set(hud.GetComponent<NightHud>(), "_weather", weather);
            AssignWeatherPrefabs(weather);

            Directory.CreateDirectory(Path.GetDirectoryName(path));
            EditorSceneManager.SaveScene(scene, path);
            if (!devSandbox)
            {
                EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            }
            Debug.Log($"Built {path}");
        }

        struct Tilemaps
        {
            public Tilemap ground, walls, fence, props;
        }

        static Tilemaps BuildMap()
        {
            var floor = new[] { TileAsset("floor_0", false), TileAsset("floor_1", false), TileAsset("floor_2", false) };
            var ground = new[] { TileAsset("ground_0", false), TileAsset("ground_1", false), TileAsset("ground_2", false) };
            // Fence, gates and crates: our own top-down tiles (Tools/Art/draw_map_tiles.py).
            ConfigureSprites(MapArtFolder);
            var crates = new[] { MapTile("crate_wood", true), MapTile("crate_military", true), MapTile("barrel", true) };
            // The PALands packs, when they're in the project; otherwise the placeholders above.
            bool palands = PalandsArt.Available;
            if (palands)
            {
                PalandsArt.Import();
            }

            var gridObject = new GameObject("Map");
            gridObject.AddComponent<Grid>();
            var result = new Tilemaps
            {
                ground = TilemapLayer(gridObject, "Ground", -100, 0, false),
                walls = TilemapLayer(gridObject, "Walls", -50, GameLayers.Walls, true),
                fence = TilemapLayer(gridObject, "Fence", -50, GameLayers.Fence, true),
                // Single barrels and crates: they block walking, but shots fly over them and a roll goes over them.
                props = TilemapLayer(gridObject, "Props", -50, GameLayers.Props, true),
            };
            // Paint on the ground (gate stripes, the main street's centre line); doesn't block anything.
            var markings = TilemapLayer(gridObject, "Markings", -99, 0, false);
            PaintCentreLines(markings);
            AddGateBarriers(gridObject);

            for (int y = 0; y < MapHeight; y++)
            {
                for (int x = 0; x < MapWidth; x++)
                {
                    var cell = new Vector3Int(x, y, 0);
                    bool inside = x > Colony.xMin && x < Colony.xMax - 1 && y > Colony.yMin && y < Colony.yMax - 1;
                    bool onFence = !inside && Colony.Contains(new Vector2Int(x, y));
                    int variant = Variant(x, y);
                    // The fence stands on the colony's floor; the open ground starts outside it. Streets (and the
                    // gate openings, where the main street leaves the colony) are paved.
                    bool floorCell = inside || onFence;
                    bool street = IsStreet(x, y, out bool mainStreet) || (onFence && IsGate(x, y));
                    mainStreet |= onFence && IsGate(x, y);
                    result.ground.SetTile(cell, palands
                        ? street ? PalandsArt.StreetTile(x, y, mainStreet) : floorCell ? PalandsArt.FloorTile(x, y) : PalandsArt.GroundTile(x, y)
                        : floorCell ? floor[variant] : ground[variant]);
                    if (onFence && IsGate(x, y))
                    {
                        bool side = x == Colony.xMin || x == Colony.xMax - 1;
                        markings.SetTile(cell, MapTile(side ? "gate_v" : "gate_h", false));
                    }
                    else if (onFence)
                    {
                        result.fence.SetTile(cell, MapTile($"fence_{FenceMask(x, y)}", true));
                    }
                }
            }
            var vent = TileAsset("vent", false);
            if (palands)
            {
                // Grates are 2x2 cells; they sit centred on the vent's cell.
                var decor = Child(gridObject, "Decor");
                foreach (var cell in Vents)
                {
                    Decal(decor, "Vent", PalandsArt.Grate, new Vector2(cell.x + 0.5f, cell.y + 0.5f), -90);
                }
                ScatterOutside(decor);
            }
            else
            {
                foreach (var cell in Vents)
                {
                    result.ground.SetTile((Vector3Int)cell, vent);
                }
            }
            PlaceBuildings(gridObject, result.walls);
            if (palands)
            {
                PlaceFires(gridObject, result.walls);
            }
            PlaceCrates(gridObject, result);
            // The colony props (NightSceneBuilder.Props), checked so they shut no passage.
            var walkable = Walkable(result);
            PlaceProps(gridObject, result);
            CheckPaths(result, walkable);
            // The side tasks' breaker boxes block their cells like crate stacks.
            foreach (var (box, _) in BreakerBoxes)
            {
                foreach (var cell in box.allPositionsWithin)
                {
                    result.walls.SetTile((Vector3Int)cell, BlockingTile());
                }
            }
            // The cold store's hatch blocks its cells on the Props layer, like the crate stacks: nobody walks over
            // it, but shots fly over it and a dive roll clears it.
            foreach (var cell in ColdStoreHatch.allPositionsWithin)
            {
                result.props.SetTile((Vector3Int)cell, BlockingTile());
            }
            AddFenceBreaches(gridObject, result.fence, markings);

            // The merged collision shapes are saved with the scene, so generate them now that the tiles are placed.
            foreach (var solid in new[] { result.walls, result.fence, result.props })
            {
                solid.GetComponent<TilemapCollider2D>().ProcessTilemapChanges();
                solid.GetComponent<CompositeCollider2D>().GenerateGeometry();
            }
            return result;
        }

        static void Decal(GameObject parent, string name, Sprite sprite, Vector2 position, int order)
        {
            var renderer = Child(parent, name).AddComponent<SpriteRenderer>();
            renderer.transform.position = position;
            renderer.sprite = sprite;
            renderer.sortingOrder = order;
        }

        /// <summary>
        /// Dug-out holes where the aliens come from (one at every spawn point) and loose rocks and holes on the open
        /// ground outside the fence. Decoration only: nothing here blocks movement.
        /// </summary>
        static void ScatterOutside(GameObject decor)
        {
            // Everything stays fully outside the colony (fence plus a cell of margin) and the map, and nothing
            // overlaps: each prop's whole outline is checked, not just its centre.
            var keepOut = new Rect(Colony.x - 1, Colony.y - 1, Colony.width + 2, Colony.height + 2);
            var mapArea = new Rect(0, 0, MapWidth, MapHeight);
            // The roads out of the gates stay clear, with half a cell of verge.
            var taken = OutsideRoads.Select(r => new Rect(r.x - 0.5f, r.y - 0.5f, r.width + 1f, r.height + 1f)).ToList();
            bool TryPlace(string name, Sprite sprite, Vector2 at, float gap)
            {
                var size = (Vector2)sprite.bounds.size;
                var rect = new Rect(at - size / 2f, size);
                var padded = new Rect(rect.position - Vector2.one * gap, rect.size + Vector2.one * gap * 2f);
                if (rect.Overlaps(keepOut) || !mapArea.Contains(rect.min) || !mapArea.Contains(rect.max) || taken.Any(r => r.Overlaps(padded)))
                {
                    return false;
                }
                taken.Add(rect);
                Decal(decor, name, sprite, at, -95);
                return true;
            }

            // A burrow at each spawn point: moved a little (nearest spot first) if it doesn't fit, or another hole.
            var nudges = new List<Vector2>();
            for (float y = -3f; y <= 3f; y += 0.25f)
            {
                for (float x = -3f; x <= 3f; x += 0.25f)
                {
                    nudges.Add(new Vector2(x, y));
                }
            }
            nudges.Sort((a, b) => a.sqrMagnitude.CompareTo(b.sqrMagnitude));
            for (int i = 0; i < SpawnPoints.Length; i++)
            {
                bool done = false;
                for (int h = 0; h < PalandsArt.HoleCount && !done; h++)
                {
                    foreach (var nudge in nudges)
                    {
                        if (done = TryPlace("Burrow", PalandsArt.Hole(i + h), SpawnPoints[i] + nudge, 0.5f))
                        {
                            break;
                        }
                    }
                }
                if (!done)
                {
                    Debug.LogWarning($"No room for a burrow at spawn point {SpawnPoints[i]}.");
                }
            }

            var random = new System.Random(2026);
            for (int placed = 0, tries = 0; placed < 60 && tries < 6000; tries++)
            {
                var at = new Vector2((float)random.NextDouble() * MapWidth, (float)random.NextDouble() * MapHeight);
                bool hole = random.Next(8) == 0;
                var sprite = hole ? PalandsArt.Hole(random.Next(PalandsArt.HoleCount)) : PalandsArt.SmallRock(random.Next(PalandsArt.SmallRockCount));
                if (TryPlace(hole ? "Hole" : "Rocks", sprite, at, 0.5f))
                {
                    placed++;
                }
            }
        }

        /// <summary>
        /// Puts each colony building's sprite on the map at 1x and blocks the cells it covers. A cell blocks when
        /// at least half of its pixels are opaque, so L-shaped and round buildings block by their real shape (the
        /// flow fields and colliders use the walls tilemap). A missing sprite is skipped with a warning.
        /// </summary>
        static void PlaceBuildings(GameObject grid, Tilemap walls)
        {
            var parent = Child(grid, "Buildings");
            var block = BlockingTile();
            foreach (var (name, cell) in ColonyBuildings)
            {
                string path = $"{SpriteFolder}/Buildings/{name}.png";
                var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                if (sprite == null)
                {
                    Debug.LogWarning($"Missing {path}; run Tools/Art/clean_sprites.py.");
                    continue;
                }
                int width = (int)sprite.rect.width * BuildingScale / Ppu, height = (int)sprite.rect.height * BuildingScale / Ppu;
                var renderer = MakeSprite(Child(parent, name), sprite, -49);
                ShadowShapes.FromSprite(renderer.gameObject, sprite);
                renderer.transform.position = new Vector3(cell.x + width / 2f, cell.y + height / 2f, 0f);
                renderer.transform.localScale = new Vector3(BuildingScale, BuildingScale, 1f);

                // Read the PNG itself (the imported texture isn't readable) and block the covered cells.
                var pixels = new Texture2D(2, 2);
                pixels.LoadImage(File.ReadAllBytes(path));
                int span = Ppu / BuildingScale;
                for (int cy = 0; cy < height; cy++)
                {
                    for (int cx = 0; cx < width; cx++)
                    {
                        int opaque = 0;
                        for (int py = 0; py < span; py++)
                        {
                            for (int px = 0; px < span; px++)
                            {
                                if (pixels.GetPixel(cx * span + px, cy * span + py).a > 0.5f)
                                {
                                    opaque++;
                                }
                            }
                        }
                        if (opaque * 2 >= span * span)
                        {
                            walls.SetTile(new Vector3Int(cell.x + cx, cell.y + cy, 0), block);
                        }
                    }
                }
                Object.DestroyImmediate(pixels);
            }
        }

        /// <summary>Burning barrels in the open spots between the buildings.</summary>
        static readonly (string kind, Vector2Int cell)[] Fires =
        {
            // The barrels (2x2) stand in open spots, clear of the streets, the fence, the lamps and the turret squares.
            ("trashfire", new(24, 66)), ("trashfire", new(113, 63)), ("trashfire", new(49, 58)),
            ("trashfire", new(105, 27)), ("trashfire", new(45, 11)), ("trashfire", new(60, 10)),
            ("trashfire", new(81, 65)),   // added 2026-11-11, west of the east lane above the north lane
        };

        /// <summary>
        /// Animated fires with a flickering orange light and a crackle (the Fire component). Each blocks the cells
        /// along its base. Skipped without the pack's anim sheets.
        /// </summary>
        static void PlaceFires(GameObject grid, Tilemap walls)
        {
            var parent = Child(grid, "Fires");
            var block = BlockingTile();
            foreach (var (kind, cell) in Fires)
            {
                // The burning barrel: the top-down PixelLab Pro barrel, animated (Art Style Pass); otherwise the pack's.
                var proBarrel = kind == "trashfire" ? AnimFrames("fire_barrel", false) : System.Array.Empty<Sprite>();
                var frames = proBarrel.Length > 0 ? proBarrel : PalandsArt.FireFrames(kind);
                if (frames.Length == 0)
                {
                    continue;
                }
                bool bonfire = kind == "bonfire";
                int width = (int)frames[0].rect.width / Ppu, height = (int)frames[0].rect.height / Ppu;
                // Sorted by its base row like a marine, so a marine north of it walks behind the flames.
                var root = DepthSorted(Child(parent, bonfire ? "Bonfire" : "Burning Barrel"), new Vector2(cell.x + width / 2f, cell.y + 0.5f));
                float rise = height / 2f - 0.5f;
                var sprite = MakeSprite(Child(root, "Sprite"), frames[0], 0);
                sprite.transform.localPosition = new Vector3(0f, rise, 0f);
                var light = MakeLight(Child(root, "Light"), bonfire ? 7f : 5f, 1.45f, new Color(1f, 0.6f, 0.25f));
                if (proBarrel.Length > 0)
                {
                    // The barrel casts a shadow from the other lights. Its own fire light sits inside that outline, and
                    // URP can't leave one light out of a caster, so the fire's light casts no shadows (it would be
                    // shut in by its own barrel).
                    ShadowShapes.FromSprite(sprite.gameObject, frames[0]);
                }
                else
                {
                    CastsShadows(light);
                }
                light.transform.localPosition = new Vector3(0f, rise + (bonfire ? -0.2f : proBarrel.Length > 0 ? 0f : 0.6f), 0f);
                var fire = root.AddComponent<Fire>();
                Set(fire, "_sprite", sprite);
                Set(fire, "_frames", frames.Cast<Object>().ToArray());
                Set(fire, "_light", light);
                Set(fire, "_intensity", bonfire ? 1.7f : 1.45f);
                // The base row blocks; the top-down barrel is round, so it blocks its whole 2x2 footprint.
                int rows = proBarrel.Length > 0 ? height : 1;
                for (int y = 0; y < rows; y++)
                {
                    for (int x = 0; x < width; x++)
                    {
                        walls.SetTile(new Vector3Int(cell.x + x, cell.y + y, 0), block);
                    }
                }
            }
        }

        /// <summary>
        /// A standing prop drawn side-on (lamp posts, fires): placed at its foot, on the marines' sorting order, so the
        /// 2D renderer's Y sorting (Renderer2D: custom axis 0,1,0) draws it in front of a marine north of the foot and
        /// behind one south of it.
        /// </summary>
        static GameObject DepthSorted(GameObject go, Vector2 foot)
        {
            go.transform.position = foot;
            var group = go.AddComponent<UnityEngine.Rendering.SortingGroup>();
            group.sortingOrder = MarineSortingOrder;
            return go;
        }

        /// <summary>The marines' sprite order; depth-sorted props share it.</summary>
        const int MarineSortingOrder = 10;

        /// <summary>
        /// Crate stacks: the PixelLab Pro stacks (Art Style Pass, 32 px) cover 2x2 cells each, blocking them; one goes
        /// where each crate spot is (shifted a cell if something's already there).
        /// The single barrels and crates (<see cref="SmallProps"/>) go in first. The stacks block on the Props layer too
        /// (since 2026-11-12), so a dive roll clears them and shots fly over them, like the single crates.
        /// </summary>
        static void PlaceCrates(GameObject grid, Tilemaps maps)
        {
            // Single barrels and crates: our own 1x1 tiles, blocking like walls.
            // A tile can't carry a shadow caster, so each one gets an empty object on its cell with the tile's outline.
            var propShadows = Child(grid, "Prop Shadows");
            foreach (var (tile, cell) in SmallProps)
            {
                var propTile = MapTile(tile, true);
                maps.props.SetTile((Vector3Int)cell, propTile);
                var shadow = Child(propShadows, tile);
                shadow.transform.position = new Vector3(cell.x + 0.5f, cell.y + 0.5f, 0f);
                ShadowShapes.FromSprite(shadow, propTile.sprite);
            }
            var stacks = Enumerable.Range(1, 8).Select(i => GameSprite($"crates_{i}")).ToArray();
            var parent = Child(grid, "Crates");
            var block = BlockingTile();
            var used = new HashSet<Vector2Int>();
            bool Free(Vector2Int origin)
            {
                for (int dy = 0; dy < 2; dy++)
                {
                    for (int dx = 0; dx < 2; dx++)
                    {
                        var c = origin + new Vector2Int(dx, dy);
                        if (used.Contains(c) || maps.walls.HasTile((Vector3Int)c) || maps.fence.HasTile((Vector3Int)c) || maps.props.HasTile((Vector3Int)c) || IsStreet(c.x, c.y, out _))
                        {
                            return false;
                        }
                    }
                }
                return true;
            }
            int n = 0;
            foreach (var spot in Crates)
            {
                if (used.Contains(spot))
                {
                    continue;   // the second cell of an old pair is covered by the stack already
                }
                var origin = new[] { spot, spot + Vector2Int.left, spot + Vector2Int.down, spot + new Vector2Int(-1, -1) }.FirstOrDefault(Free);
                if (!Free(origin))
                {
                    continue;
                }
                for (int dy = 0; dy < 2; dy++)
                {
                    for (int dx = 0; dx < 2; dx++)
                    {
                        var c = origin + new Vector2Int(dx, dy);
                        used.Add(c);
                        maps.props.SetTile((Vector3Int)c, block);
                    }
                }
                var sprite = MakeSprite(Child(parent, "Crate Stack"), stacks[n++ % stacks.Length], -44);
                sprite.transform.position = new Vector3(origin.x + 1f, origin.y + 1f, 0f);
                ShadowShapes.FromSprite(sprite.gameObject, sprite.sprite);
            }
        }

        /// <summary>The material for local co-op's split-screen composite (Assets/Art/Shaders/SplitComposite.mat).</summary>
        static Material SplitCompositeMaterial()
        {
            const string path = "Assets/Art/Shaders/SplitComposite.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("GraveyardShift/SplitComposite"));
                AssetDatabase.CreateAsset(material, path);
            }
            return material;
        }

        /// <summary>
        /// The fence sections Bruisers can smash open (FenceBreaches): two cells each, near the spawn points and away
        /// from the gates and from buildings right behind the fence. (first cell, vertical, name, side)
        /// </summary>
        static readonly (Vector2Int cell, bool vertical, string name, string side)[] BreachSections =
        {
            (new(115, 14), true, "east fence, south end", "east"), (new(115, 28), true, "east fence, south of the gate", "east"),
            (new(115, 58), true, "east fence, north of the gate", "east"), (new(115, 68), true, "east fence, north end", "east"),
            (new(20, 79), false, "north fence, west end", "north"), (new(82, 79), false, "north fence, east end", "north"),
            (new(16, 8), false, "south fence, west end", "south"), (new(46, 8), false, "south fence", "south"),
            (new(71, 8), false, "south fence, east of the middle", "south"), (new(99, 8), false, "south fence, east end", "south"),
            (new(8, 24), true, "west fence, south end", "west"), (new(8, 50), true, "west fence, north end", "west"),
        };

        static void AddFenceBreaches(GameObject grid, Tilemap fence, Tilemap rubble)
        {
            var breaches = Child(grid, "Fence Breaches").AddComponent<FenceBreaches>();
            var tiles = new Object[16];
            for (int mask = 1; mask < 16; mask++)
            {
                tiles[mask] = MapTile($"fence_{mask}", true);
            }
            Set(breaches, "_fence", fence);
            Set(breaches, "_rubble", rubble);
            Set(breaches, "_fenceTiles", tiles);
            Set(breaches, "_brokenHorizontal", new Object[] { MapTile("fence_broken_h_1", false), MapTile("fence_broken_h_2", false) });
            Set(breaches, "_brokenVertical", new Object[] { MapTile("fence_broken_v_1", false), MapTile("fence_broken_v_2", false) });
            Set(breaches, "_cells", BreachSections.Select(b => b.cell).ToArray());
            Set(breaches, "_vertical", BreachSections.Select(b => b.vertical).ToArray());
            Set(breaches, "_names", BreachSections.Select(b => b.name).ToArray());
            Set(breaches, "_sides", BreachSections.Select(b => b.side).ToArray());
            var crash = AssetDatabase.LoadAssetAtPath<GraveyardShift.Sound.SoundEffect>("Assets/Data/Sounds/FenceCrash.asset");
            if (crash != null)
            {
                Set(breaches, "_crash", crash);
            }
        }

        /// <summary>A wall tile with no picture, under a building sprite: it only blocks.</summary>
        static Tile BlockingTile()
        {
            const string path = MapArtFolder + "/Tiles/building_block.asset";
            var tile = AssetDatabase.LoadAssetAtPath<Tile>(path);
            if (tile == null)
            {
                Directory.CreateDirectory(MapArtFolder + "/Tiles");
                tile = ScriptableObject.CreateInstance<Tile>();
                AssetDatabase.CreateAsset(tile, path);
            }
            tile.sprite = null;
            tile.colliderType = Tile.ColliderType.Grid;
            EditorUtility.SetDirty(tile);
            return tile;
        }

        /// <summary>A dashed centre line down the main street, broken where the branches join the avenue.</summary>
        static void PaintCentreLines(Tilemap markings)
        {
            var across = MapTile("road_dash_h", false);
            var along = MapTile("road_dash_v", false);
            for (int x = 9; x < MapWidth; x++)
            {
                if (x < 26 || (x > 31 && x < 53) || x > 58)
                {
                    markings.SetTile(new Vector3Int(x, 44, 0), across);   // between rows 43 and 44
                }
            }
            for (int y = 0; y < 41; y++)
            {
                markings.SetTile(new Vector3Int(29, y, 0), along);        // between columns 28 and 29
            }
            for (int y = 47; y < MapHeight; y++)
            {
                markings.SetTile(new Vector3Int(56, y, 0), along);        // between columns 55 and 56
            }
            // Edge lines along both sides of the roads out of the gates, so they read as roads on the dark ground.
            foreach (var road in OutsideRoads)
            {
                bool horizontal = road.width > road.height;
                for (int k = 0; k < (horizontal ? road.width : road.height); k++)
                {
                    if (horizontal)
                    {
                        markings.SetTile(new Vector3Int(road.x + k, road.y, 0), MapTile("road_edge_b", false));
                        markings.SetTile(new Vector3Int(road.x + k, road.yMax - 1, 0), MapTile("road_edge_t", false));
                    }
                    else
                    {
                        markings.SetTile(new Vector3Int(road.x, road.y + k, 0), MapTile("road_edge_l", false));
                        markings.SetTile(new Vector3Int(road.xMax - 1, road.y + k, 0), MapTile("road_edge_r", false));
                    }
                }
            }
        }

        /// <summary>
        /// Invisible walls across the three gates on the GateBarrier layer, which only collides with marines: the
        /// squad stays inside the colony, aliens still come through.
        /// </summary>
        static void AddGateBarriers(GameObject grid)
        {
            var barriers = Child(grid, "Gate Barriers");
            barriers.layer = GameLayers.GateBarrier;
            var gates = new[]
            {
                new Rect(Colony.xMax - 1, 41, 1, 6),   // east
                new Rect(53, Colony.yMax - 1, 6, 1),   // north
                new Rect(26, Colony.yMin, 6, 1),       // south
            };
            foreach (var gate in gates)
            {
                var box = barriers.AddComponent<BoxCollider2D>();
                box.offset = gate.center;
                box.size = gate.size;
            }
        }

        /// <summary>
        /// The opaque part of a sprite, in world units around its centre, at the given scale: for colliders that
        /// fit what you see rather than the whole image with its transparent margin.
        /// </summary>
        static Rect OpaqueArea(Sprite sprite, float scale)
        {
            string path = AssetDatabase.GetAssetPath(sprite);
            var pixels = new Texture2D(2, 2);
            pixels.LoadImage(File.ReadAllBytes(path));
            int minX = int.MaxValue, minY = int.MaxValue, maxX = -1, maxY = -1;
            for (int y = 0; y < pixels.height; y++)
            {
                for (int x = 0; x < pixels.width; x++)
                {
                    if (pixels.GetPixel(x, y).a > 0.5f)
                    {
                        minX = Mathf.Min(minX, x); maxX = Mathf.Max(maxX, x);
                        minY = Mathf.Min(minY, y); maxY = Mathf.Max(maxY, y);
                    }
                }
            }
            float w = pixels.width, h = pixels.height;
            Object.DestroyImmediate(pixels);
            float unit = scale / Ppu;
            return Rect.MinMaxRect((minX - w / 2f) * unit, (minY - h / 2f) * unit, (maxX + 1 - w / 2f) * unit, (maxY + 1 - h / 2f) * unit);
        }

        static bool IsFence(int x, int y)
        {
            var cell = new Vector2Int(x, y);
            bool inside = x > Colony.xMin && x < Colony.xMax - 1 && y > Colony.yMin && y < Colony.yMax - 1;
            return Colony.Contains(cell) && !inside && !IsGate(x, y);
        }

        /// <summary>Which neighbours a fence cell joins: north 1, east 2, south 4, west 8 (as in the tile names).</summary>
        static int FenceMask(int x, int y) =>
            (IsFence(x, y + 1) ? 1 : 0) | (IsFence(x + 1, y) ? 2 : 0) | (IsFence(x, y - 1) ? 4 : 0) | (IsFence(x - 1, y) ? 8 : 0);

        const string MapArtFolder = "Assets/Art/Map";

        /// <summary>A tile for one of our own map sprites in Assets/Art/Map (the tile assets go in its Tiles folder).</summary>
        static Tile MapTile(string spriteName, bool blocking)
        {
            string path = $"{MapArtFolder}/Tiles/{spriteName}.asset";
            var tile = AssetDatabase.LoadAssetAtPath<Tile>(path);
            if (tile == null)
            {
                Directory.CreateDirectory($"{MapArtFolder}/Tiles");
                tile = ScriptableObject.CreateInstance<Tile>();
                AssetDatabase.CreateAsset(tile, path);
            }
            tile.sprite = AssetDatabase.LoadAssetAtPath<Sprite>($"{MapArtFolder}/{spriteName}.png")
                ?? throw new FileNotFoundException($"{MapArtFolder}/{spriteName}.png; run Tools/Art/draw_map_tiles.py");
            tile.colliderType = blocking ? Tile.ColliderType.Grid : Tile.ColliderType.None;
            EditorUtility.SetDirty(tile);
            return tile;
        }

        static int Variant(int x, int y)
        {
            int hash = (x * 73856093) ^ (y * 19349663);
            int roll = (hash & 0x7fffffff) % 10;
            return roll < 7 ? 0 : roll < 9 ? 1 : 2;
        }

        static Tilemap TilemapLayer(GameObject grid, string name, int order, int layer, bool solid)
        {
            var go = Child(grid, name);
            go.layer = layer;
            var tilemap = go.AddComponent<Tilemap>();
            go.AddComponent<TilemapRenderer>().sortingOrder = order;
            if (solid)
            {
                go.AddComponent<TilemapCollider2D>().compositeOperation = Collider2D.CompositeOperation.Merge;
                go.AddComponent<Rigidbody2D>().bodyType = RigidbodyType2D.Static;
                go.AddComponent<CompositeCollider2D>().geometryType = CompositeCollider2D.GeometryType.Polygons;
            }
            return tilemap;
        }

        /// <summary>Points NightWeather at the SemaPyrus weather prefabs; it creates the objects at runtime.</summary>
        static void AssignWeatherPrefabs(NightWeather weather)
        {
#if SEMAPYRUS_WEATHER
            const string folder = "Assets/" + PYRUSemaCore.ToolBoxConfig.publisherName + "/" + PYRUSemaCore.ToolBoxConfig.packageName;
            GameObject Prefab(string name) => AssetDatabase.LoadAssetAtPath<GameObject>($"{folder}/Prefabs/{name}.prefab");
            Set(weather, "_windPrefab", Prefab(PYRUSemaTools.EnvironmentSystemConfig.mWindSystemPrefabName));
            Set(weather, "_rainPrefab", Prefab(PYRUSemaTools.EnvironmentSystemConfig.mRainSystemPrefabName));
            Set(weather, "_fogPrefab", Prefab(PYRUSemaTools.EnvironmentSystemConfig.mFogSystemPrefabName));
            // Converted to Ogg Vorbis on 2026-11-08 (docs/third-party-assets.md); a fresh import still has the WAV.
            var thunder = AssetDatabase.LoadAssetAtPath<AudioClip>(folder + "/Audio/SFX/Thunder.ogg")
                ?? AssetDatabase.LoadAssetAtPath<AudioClip>(folder + "/Audio/SFX/Thunder.wav");
            if (thunder != null)
            {
                Set(weather, "_thunderClip", thunder);
            }
#endif
        }

        static AlienSpawner Spawner(GameObject parent, string name, GameObject prefab, List<Object> points, int firstNight, int maxAlive, float radius, AnimationCurve perSecond,
            List<Object> otherPoints = null, float otherShare = 0f)
        {
            var spawner = Child(parent, name).AddComponent<AlienSpawner>();
            // Crawlers: half come from the spawn points outside instead of the vents (2026-11-09).
            Set(spawner, "_otherPoints", (otherPoints ?? new List<Object>()).ToArray());
            Set(spawner, "_otherShare", otherShare);
            Set(spawner, "_prefab", prefab.GetComponent<Alien>());
            Set(spawner, "_spawnPoints", points.ToArray());
            Set(spawner, "_firstNight", firstNight);
            Set(spawner, "_maxAlive", maxAlive);
            Set(spawner, "_spawnRadius", radius);
            Set(spawner, "_spawnsPerSecond", perSecond);
            return spawner;
        }

        static void BuildGenerator()
        {
            var generator = new GameObject("Generator") { layer = GameLayers.Structures };
            generator.transform.position = GeneratorCells.center;
            // The sprite is on a child, so scaling it to 2x doesn't scale the collider with it.
            var generatorSprite = MakeSprite(Child(generator, "Sprite"), GameSprite("generator"), -45);
            ShadowShapes.FromSprite(generatorSprite.gameObject, generatorSprite.sprite);
            generatorSprite.transform.localScale = new Vector3(BuildingScale, BuildingScale, 1f);
            var generatorBox = generator.AddComponent<BoxCollider2D>();
            var area = OpaqueArea(generatorSprite.sprite, BuildingScale);
            generatorBox.offset = area.center;
            generatorBox.size = area.size;
            UpgradeOverlay(generatorSprite, "generator_lv2");
            Set(generator.AddComponent<Health>(), "_max", 1200f);
            generator.AddComponent<Structure>();
            var component = generator.AddComponent<Generator>();
            var status = MakeLight(Child(generator, "Status Light"), 2f, 0.6f, new Color(0.5f, 1f, 0.6f));
            var (wreck, fires) = GeneratorWreck(generator, generatorSprite);
            Set(component, "_intact", generatorSprite.gameObject);
            Set(component, "_wreck", wreck);
            Set(component, "_fires", fires);
            Set(component, "_statusLight", status.gameObject);
        }

        /// <summary>Where the fires burn on the destroyed generator (cells from its middle), and their light's reach.</summary>
        static readonly (Vector2 at, float light)[] WreckFires = { (new(-1.6f, 0.4f), 3.5f), (new(0.3f, -0.3f), 7f), (new(1.8f, 0.9f), 3.5f) };

        /// <summary>
        /// The destroyed generator, hidden until it's down (Generator shows it): the PixelLab wreck on a soot stain
        /// (Tools/Art/draw_effects.py), or the generator darkened without it, and the fires that burn on it until dawn
        /// after it blows up (the Fire component: animation, flickering light, crackle).
        /// </summary>
        static (GameObject wreck, GameObject fires) GeneratorWreck(GameObject generator, SpriteRenderer intact)
        {
            var wreck = Child(generator, "Wreck");
            var scorch = MakeSprite(Child(wreck, "Scorch"), Effect("scorch"), intact.sortingOrder - 1);
            scorch.sortingLayerID = intact.sortingLayerID;
            scorch.transform.localPosition = intact.transform.localPosition;
            var sprite = MakeSprite(Child(wreck, "Sprite"), GameSprite("generator_wreck"), intact.sortingOrder);
            sprite.sortingLayerID = intact.sortingLayerID;
            sprite.transform.localPosition = intact.transform.localPosition;
            sprite.transform.localScale = intact.transform.localScale;
            ShadowShapes.FromSprite(sprite.gameObject, sprite.sprite);
            wreck.SetActive(false);

            var fires = Child(generator, "Fires");
            var frames = Enumerable.Range(0, 6).Select(i => AssetDatabase.LoadAssetAtPath<Sprite>($"{EffectFolder}/wreck_fire_{i}.png"))
                .Where(f => f != null).ToArray();
            if (frames.Length > 0)
            {
                foreach (var (at, reach) in WreckFires)
                {
                    var root = Child(fires, "Fire");
                    root.transform.localPosition = at;
                    var flame = MakeSprite(Child(root, "Sprite"), frames[0], intact.sortingOrder + 2);
                    flame.sortingLayerID = intact.sortingLayerID;
                    var light = MakeLight(Child(root, "Light"), reach, 1.5f, new Color(1f, 0.55f, 0.22f));
                    var fire = root.AddComponent<Fire>();
                    Set(fire, "_sprite", flame);
                    Set(fire, "_frames", frames.Cast<Object>().ToArray());
                    Set(fire, "_light", light);
                    Set(fire, "_intensity", 1.5f);
                    Set(fire, "_framesPerSecond", 10f);
                }
            }
            fires.SetActive(false);
            return (wreck, fires);
        }

        /// <summary>
        /// The Level 2 upgrade's look (Tools/Art/draw_upgrades.py), laid over the building's sprite and hidden until
        /// the upgrade is bought (BuildingUpgrades shows it).
        /// </summary>
        static void UpgradeOverlay(SpriteRenderer building, string art)
        {
            var overlay = MakeSprite(Child(building.gameObject, "Upgrade"), GameSprite(art), building.sortingOrder + 1, building.sharedMaterial);
            overlay.sortingLayerID = building.sortingLayerID;
            overlay.gameObject.SetActive(false);
        }

        static void BuildShelter()
        {
            var shelter = new GameObject("Shelter") { layer = GameLayers.Structures };
            shelter.transform.position = ShelterCells.center;
            var shelterSprite = MakeSprite(Child(shelter, "Sprite"), GameSprite("shelter"), -45);
            ShadowShapes.FromSprite(shelterSprite.gameObject, shelterSprite.sprite);
            shelterSprite.transform.localScale = new Vector3(BuildingScale, BuildingScale, 1f);
            var shelterBox = shelter.AddComponent<BoxCollider2D>();
            var area = OpaqueArea(shelterSprite.sprite, BuildingScale);
            shelterBox.offset = area.center;
            shelterBox.size = area.size;
            UpgradeOverlay(shelterSprite, "shelter_lv2");
            Set(shelter.AddComponent<Health>(), "_max", 1200f);
            shelter.AddComponent<Structure>();
            shelter.AddComponent<Shelter>();
        }

        static GameObject MakeCanvas(string name, int order)
        {
            var go = new GameObject(name);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = order;
            UiScale.AddTo(go);
            go.AddComponent<GraphicRaycaster>();
            return go;
        }

        static GameObject BuildHud(PlayerMarineInput player, Squad squad, Camera camera)
        {
            var hud = MakeCanvas("HUD", 0);

            // Fatigue vignette first, so it sits behind the HUD text.
            var vignette = Child(hud, "Fatigue Vignette").AddComponent<Image>();
            vignette.rectTransform.anchorMin = Vector2.zero;
            vignette.rectTransform.anchorMax = Vector2.one;
            vignette.rectTransform.offsetMin = vignette.rectTransform.offsetMax = Vector2.zero;
            vignette.sprite = Art("Effects/vignette");
            vignette.raycastTarget = false;
            vignette.color = new Color(0f, 0f, 0f, 0f);

            // The bottom row: three squad cards, the colony status panel and the weapon panel, all the same height on
            // one baseline, with even gaps (HudRow). PixelLab plates are drawn at 3 reference units per art pixel
            // (UiPixels.Size), so they stay crisp at every UI step.
            // The weapon panel is an info plate with the icon backing in a slot on the left and the text beside it.
            // Positions are in layout units (LayoutPx: the first UI art's pixel), so the layout stays as it was when
            // the art moved to the finer UiPixels.Size.
            const float px = LayoutPx;
            const float ammoHeight = HudRow.Height;
            // As wide as the colony status panel, holding the weapon panel (WeaponPanel).
            var ammoPlate = HudPlate(hud, "plate_info", new Vector2(1f, 0f), new Vector2(-HudRow.Margin, HudRow.Bottom),
                new Vector2(HudRow.AmmoWidth, ammoHeight), UiPixels.Size);

            var nightHud = hud.AddComponent<NightHud>();
            Set(nightHud, "_vignette", vignette);
            Set(nightHud, "_player", player);
            Set(nightHud, "_squad", squad);
            Set(nightHud, "_camera", camera);
            ColonyStatusPanelUi(hud);
            Set(nightHud, "_cards", Enumerable.Range(0, 3).Select(i => (Object)SquadCardUi(hud, i)).ToArray());
            var icon = Child(hud, "Weapon Icon").AddComponent<Image>();
            {
                // In the ammo panel's square slot, on the PixelLab icon backing, so it reads at night.
                var backing = Child(ammoPlate.gameObject, "Icon Backing").AddComponent<Image>();
                backing.sprite = UiArt("icon_backing", 0);
                backing.raycastTarget = false;
                var br = backing.rectTransform;
                br.anchorMin = br.anchorMax = br.pivot = new Vector2(0f, 1f);
                // The slot runs from 8 art pixels below the top to 10 above the bottom; the square backing is centred in it.
                float slotTop = 8f * px, slotBottom = ammoHeight - 10f * px;
                // At its own size (50x49 art pixels), so its pixels stay whole.
                var backingSize = new Vector2(50f, 49f) * UiPixels.Size;
                br.sizeDelta = backingSize;
                br.anchoredPosition = new Vector2(8f * px, -((slotTop + slotBottom) / 2f - backingSize.y / 2f));
                // The weapon icons are dark silhouettes, so the backing's window glows like a lit screen behind them.
                var screen = Child(backing.gameObject, "Screen").AddComponent<Image>();
                screen.color = new Color(0.52f, 0.62f, 0.58f);
                screen.raycastTarget = false;
                // The backing's dark window (art pixels 8-42 of 50).
                screen.rectTransform.anchorMin = new Vector2(8f / 50f, 8f / 49f);
                screen.rectTransform.anchorMax = new Vector2(42f / 50f, 41f / 49f);
                screen.rectTransform.offsetMin = screen.rectTransform.offsetMax = Vector2.zero;
                icon.transform.SetParent(backing.transform, false);
                var ir = icon.rectTransform;
                ir.anchorMin = ir.anchorMax = ir.pivot = new Vector2(0.5f, 0.5f);
                ir.anchoredPosition = Vector2.zero;
                ir.sizeDelta = new Vector2(34f, 33f) * UiPixels.Size;   // the 48 px weapon icons, fitted into the backing's window
                // The rest of the panel (magazine, count, ammo, tags) beside the icon.
                var panel = WeaponPanelUi(ammoPlate.gameObject, icon);
                Set(nightHud, "_weaponPanel", panel);
            }
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            Set(nightHud, "_message", Label(hud, "Message", new Vector2(0.5f, 0.5f), new Vector2(0f, 60f), 72, TextAnchor.MiddleCenter));
            Set(nightHud, "_hint", Label(hud, "Hint", new Vector2(0.5f, 0.5f), new Vector2(0f, -20f), 34, TextAnchor.MiddleCenter));
            Set(nightHud, "_toast", Label(hud, "Toast", new Vector2(0.5f, 1f), new Vector2(0f, -40f), 32, TextAnchor.UpperCenter));
            // First-night hints, above the squad cards and the ammo plate.
            var tutorialText = Label(hud, "Tutorial", new Vector2(0.5f, 0f), new Vector2(0f, 214f), 30, TextAnchor.LowerCenter);
            tutorialText.rectTransform.sizeDelta = new Vector2(1500f, 90f);
            tutorialText.horizontalOverflow = HorizontalWrapMode.Wrap;
            tutorialText.color = new Color(1f, 0.86f, 0.55f);
            var tutorial = hud.AddComponent<NightTutorial>();
            Set(tutorial, "_text", tutorialText);
            Set(tutorial, "_player", player);
            Set(tutorial, "_squad", squad);

            var arrows = new List<Object>();
            for (int i = 0; i < 3; i++)
            {
                var arrow = Child(hud, $"Help Arrow {i + 1}").AddComponent<RectTransform>();
                arrow.sizeDelta = new Vector2(72f, 72f);
                arrow.gameObject.AddComponent<Image>().sprite = Art("Effects/ui_arrow");
                var number = Label(arrow.gameObject, "Slot", new Vector2(0.5f, 0.5f), Vector2.zero, 30, TextAnchor.MiddleCenter);
                number.rectTransform.sizeDelta = new Vector2(60f, 40f);
                number.text = (i + 1).ToString();
                arrow.gameObject.SetActive(false);
                arrows.Add(arrow);
            }
            Set(nightHud, "_helpArrows", arrows.ToArray());
            // The squad order menu: a column above each squad card and ALL above the colony status panel.
            var orderMenu = hud.AddComponent<OrderMenu>();
            Set(orderMenu, "_input", Object.FindAnyObjectByType<GameInput>());
            Set(orderMenu, "_squad", squad);
            Set(orderMenu, "_plate", UiArt("plate_info"));
            Set(orderMenu, "_columnX", new[] { HudRow.CardX(0), HudRow.CardX(1), HudRow.CardX(2), HudRow.StatusX });
            Set(orderMenu, "_columnWidth", new[] { HudRow.CardWidth, HudRow.CardWidth, HudRow.CardWidth, HudRow.StatusWidth });
            Set(orderMenu, "_bottom", HudRow.Bottom + HudRow.Height + HudRow.Gap);
            var abductArrow = Child(hud, "Abduction Arrow").AddComponent<RectTransform>();
            abductArrow.sizeDelta = new Vector2(84f, 84f);
            var abductImage = abductArrow.gameObject.AddComponent<Image>();
            abductImage.sprite = Art("Effects/ui_arrow");
            abductImage.color = new Color(1f, 0.35f, 0.3f);
            var mark = Label(abductArrow.gameObject, "Mark", new Vector2(0.5f, 0.5f), Vector2.zero, 34, TextAnchor.MiddleCenter);
            mark.rectTransform.sizeDelta = new Vector2(60f, 40f);
            mark.text = "!";
            abductArrow.gameObject.SetActive(false);
            Set(nightHud, "_abductArrow", abductArrow);
            return hud;
        }

        /// <summary>The day shift's layout in reference units (1920x1080, measured from the top left); DayMapView's map
        /// area matches it.</summary>
        static class DayLayout
        {
            public const float Left = 29f, Right = 1891f, Top = 26f, BarHeight = 81f, ContentTop = 150f, Bottom = 26f;
            public const float PanelLeft = 1171f;
        }

        /// <summary>
        /// The night HUD's bottom row in reference units (1920x1080): three squad cards, the colony status panel and
        /// the weapon panel, all <see cref="Height"/> tall on one baseline, with even gaps and margins.
        /// </summary>
        static class HudRow
        {
            public const float Height = 168f, Bottom = 12f, Margin = 16f, Gap = 12f;
            // The colony status and weapon panels are the same width (2026-11-09); the weapon text fits 16 characters.
            public const float StatusWidth = 410f, AmmoWidth = 410f;
            public const float CardWidth = (1920f - 2f * Margin - StatusWidth - AmmoWidth - 4f * Gap) / 3f;
            public static float CardX(int slot) => Margin + slot * (CardWidth + Gap);
            public static float StatusX => CardX(3);
        }

        /// <summary>
        /// The colony status panel (ColonyStatusPanel): the night and clock with a bar to dawn, then the shelter (green
        /// cross) and generator (bolt) as 10-cell bars with their percentage. Laid out in 3-unit art pixels.
        /// </summary>
        static void ColonyStatusPanelUi(GameObject hud)
        {
            const float px = LayoutPx;
            var frame = HudPlate(hud, "plate_info", Vector2.zero, new Vector2(HudRow.StatusX, HudRow.Bottom),
                new Vector2(HudRow.StatusWidth, HudRow.Height), UiPixels.Size);
            frame.gameObject.name = "Colony Status";
            var root = frame.gameObject;
            const float inset = 10f * px;   // inside the frame's 8-pixel border, plus a little air

            RectTransform Box(string name, Color colour, float x, float y, float w, float h, Sprite sprite = null)
            {
                var image = Child(root, name).AddComponent<Image>();
                image.color = colour;
                image.sprite = sprite;
                image.raycastTarget = false;
                var r = image.rectTransform;
                r.anchorMin = r.anchorMax = r.pivot = new Vector2(0f, 1f);
                r.anchoredPosition = new Vector2(x, y);
                r.sizeDelta = new Vector2(w, h);
                return r;
            }

            // Header: the night on the left, the clock on the right, same size and line.
            // Size 28 so "NIGHT 10" and the clock fit on one line.
            var night = Label(root, "Night", new Vector2(0f, 1f), new Vector2(inset, -inset + 2f), 28, TextAnchor.UpperLeft);
            night.rectTransform.sizeDelta = new Vector2(180f, 32f);
            var time = Label(root, "Time", new Vector2(1f, 1f), new Vector2(-inset, -inset + 2f), 28, TextAnchor.UpperRight);
            time.rectTransform.sizeDelta = new Vector2(120f, 32f);

            // The night bar: sunset to dawn, with hour ticks under it (made each night by the panel), the dawn mark at
            // the end and tonight's dawn time after it.
            const float dawnTextWidth = 66f;
            float trackWidth = HudRow.StatusWidth - 2f * inset - 4f * px - dawnTextWidth;
            float trackY = -inset - 12f * px;
            var track = Box("Night Track", new Color(0.16f, 0.18f, 0.23f), inset, trackY, trackWidth, 3f * px);
            var fill = Child(track.gameObject, "Fill").AddComponent<Image>();
            fill.color = new Color(0.47f, 0.59f, 0.84f);
            fill.raycastTarget = false;
            var fr = fill.rectTransform;
            fr.anchorMin = Vector2.zero;
            fr.anchorMax = new Vector2(0f, 1f);
            fr.offsetMin = fr.offsetMax = Vector2.zero;
            Box("Dawn", new Color(0.98f, 0.8f, 0.35f), inset + trackWidth + px, trackY, 3f * px, 3f * px);
            var dawnTime = Label(root, "Dawn Time", new Vector2(1f, 1f), new Vector2(-inset, trackY + 6f), 20, TextAnchor.MiddleRight);
            dawnTime.rectTransform.pivot = new Vector2(1f, 1f);
            dawnTime.rectTransform.sizeDelta = new Vector2(dawnTextWidth, 21f);
            dawnTime.color = new Color(0.98f, 0.8f, 0.35f);

            // Shelter and generator rows: icon, 10 cells, percentage. The cells fill the room between the icon and the
            // percentage (5 art pixels apiece at the old 324-unit width).
            const float percentWidth = 80f;
            float cellStep = Mathf.Floor((HudRow.StatusWidth - 2f * inset - 10f * px - percentWidth - 2f * px) / 10f);
            Image[] Row(string name, Sprite icon, float y)
            {
                // The 10 px HUD icon at the UI's pixel size (20 units, where the 7 px one at 3 units was 21).
                Box($"{name} Icon", Color.white, inset, y, 10f * UiPixels.Size, 10f * UiPixels.Size, icon);
                var cells = new Image[10];
                for (int i = 0; i < cells.Length; i++)
                {
                    cells[i] = Box($"{name} Cell {i + 1}", ColonyStatusPanel.Good, inset + 10f * px + i * cellStep, y, cellStep - px, 7f * px)
                        .GetComponent<Image>();
                }
                return cells;
            }
            float shelterY = trackY - 7f * px, generatorY = shelterY - 10f * px;
            var shelterCells = Row("Shelter", Effect("hud_shelter"), shelterY);
            var generatorCells = Row("Generator", Effect("hud_power"), generatorY);
            Text Percent(string name, float y)
            {
                var text = Label(root, name, new Vector2(1f, 1f), new Vector2(-inset, y), 28, TextAnchor.MiddleRight);
                text.rectTransform.pivot = new Vector2(1f, 1f);
                text.rectTransform.sizeDelta = new Vector2(percentWidth, 7f * px);
                return text;
            }

            var panel = root.AddComponent<ColonyStatusPanel>();
            Set(panel, "_night", night);
            Set(panel, "_time", time);
            Set(panel, "_nightFill", fr);
            Set(panel, "_dawnTime", dawnTime);
            Set(panel, "_shelterCells", shelterCells.Cast<Object>().ToArray());
            Set(panel, "_generatorCells", generatorCells.Cast<Object>().ToArray());
            Set(panel, "_shelterPercent", Percent("Shelter Percent", shelterY));
            Set(panel, "_generatorPercent", Percent("Generator Percent", generatorY));
        }

        /// <summary>
        /// The weapon panel's contents right of the icon slot (WeaponPanel): the name and carried weapon, the magazine
        /// as a row of rounds, the count in big digits, the shared ammo by the ammo box, and the special and shove tags.
        /// Positions are in reference units from the plate's top left, in whole UI art pixels (UiPixels.Size).
        /// </summary>
        static WeaponPanel WeaponPanelUi(GameObject plate, Image icon)
        {
            const float p = UiPixels.Size;
            const float left = 68f * p, right = HudRow.AmmoWidth - 12f * p;   // right of the icon slot, inside the border
            var ink = new Color(0.88f, 0.91f, 0.89f);

            Text PanelText(GameObject parent, string name, float x, float y, float w, int size, TextAnchor alignment, bool outline = true)
            {
                var text = Label(parent, name, new Vector2(0f, 1f), new Vector2(x, y), size, alignment);
                text.rectTransform.sizeDelta = new Vector2(w, size * 1.6f);
                text.color = ink;
                text.raycastTarget = false;
                text.verticalOverflow = VerticalWrapMode.Overflow;
                if (!outline)
                {
                    Object.DestroyImmediate(text.GetComponent<Outline>());
                }
                return text;
            }

            Image Box(GameObject parent, string name, Color colour)
            {
                var image = Child(parent, name).AddComponent<Image>();
                image.color = colour;
                image.raycastTarget = false;
                return image;
            }

            // A tag: a border with a face one art pixel in, the label centred on it (pivot at its right end, so it
            // lines up against the panel's right edge or the tag after it). Size 28 is the 16-unit pixel font.
            (Image chip, Image face, Text label) Tag(string name, string label, float x, float y)
            {
                var chip = Box(plate, name, ink);
                var r = chip.rectTransform;
                r.anchorMin = r.anchorMax = new Vector2(0f, 1f);
                r.pivot = new Vector2(1f, 1f);
                r.anchoredPosition = new Vector2(x, y);
                r.sizeDelta = new Vector2(label.Length * 8f * p + 4f * p, 10f * p);
                var face = Box(chip.gameObject, "Face", ink);
                face.rectTransform.anchorMin = Vector2.zero;
                face.rectTransform.anchorMax = Vector2.one;
                face.rectTransform.offsetMin = new Vector2(p, p);
                face.rectTransform.offsetMax = new Vector2(-p, -p);
                var text = PanelText(chip.gameObject, "Label", 0f, 0f, 0f, 28, TextAnchor.MiddleCenter, false);
                text.rectTransform.anchorMin = Vector2.zero;
                text.rectTransform.anchorMax = Vector2.one;
                text.rectTransform.offsetMin = new Vector2(0f, 0f);
                text.rectTransform.offsetMax = new Vector2(0f, 0f);
                text.text = label;
                return (chip, face, text);
            }

            var name = PanelText(plate, "Weapon Name", left, -12f * p, right - left, 28, TextAnchor.UpperLeft);
            var other = PanelText(plate, "Other Weapon", left, -12f * p, right - left, 28, TextAnchor.UpperRight);
            other.color = new Color(0.42f, 0.45f, 0.46f);

            var rounds = Child(plate, "Magazine").AddComponent<RectTransform>();
            rounds.anchorMin = rounds.anchorMax = rounds.pivot = new Vector2(0f, 1f);
            rounds.anchoredPosition = new Vector2(left, -26f * p);
            rounds.sizeDelta = new Vector2(right - left, 11f * p);

            // The count in 24-unit digits, the "/30" (or reload percentage) after it on the same baseline.
            var count = PanelText(plate, "Count", left, -41f * p, 160f, 40, TextAnchor.UpperLeft);
            var size = PanelText(plate, "Magazine Size", left + 40f, -45f * p, 120f, 28, TextAnchor.UpperLeft);

            var ammoIcon = Box(plate, "Ammo Icon", Color.white);
            ammoIcon.sprite = Effect("hud_ammo");
            var ai = ammoIcon.rectTransform;
            ai.anchorMin = ai.anchorMax = ai.pivot = new Vector2(0f, 1f);
            ai.anchoredPosition = new Vector2(left, -58f * p);
            ai.sizeDelta = new Vector2(10f * p, 10f * p);
            var pool = PanelText(plate, "Ammo", left + 13f * p, -59f * p, 120f, 28, TextAnchor.UpperLeft);

            var shove = Tag("Shove Tag", "SHV", right, -58f * p);
            var fill = Box(shove.face.gameObject, "Charge", Color.grey);
            fill.rectTransform.anchorMin = Vector2.zero;
            fill.rectTransform.anchorMax = new Vector2(0f, 1f);
            fill.rectTransform.pivot = new Vector2(0f, 0.5f);
            fill.rectTransform.offsetMin = fill.rectTransform.offsetMax = Vector2.zero;
            fill.transform.SetSiblingIndex(0);
            var special = Tag("Special Tag", "GL", right - shove.chip.rectTransform.sizeDelta.x - 3f * p, -58f * p);

            var panel = plate.AddComponent<WeaponPanel>();
            Set(panel, "_icon", icon);
            Set(panel, "_name", name);
            Set(panel, "_other", other);
            Set(panel, "_rounds", rounds);
            Set(panel, "_count", count);
            Set(panel, "_size", size);
            Set(panel, "_pool", pool);
            Set(panel, "_specialChip", special.chip);
            Set(panel, "_specialFace", special.face);
            Set(panel, "_special", special.label);
            Set(panel, "_shoveChip", shove.chip);
            Set(panel, "_shoveFace", shove.face);
            Set(panel, "_shoveFill", fill);
            Set(panel, "_shove", shove.label);
            return panel;
        }

        /// <summary>A squad card for the night HUD: PixelLab panel frame, portrait, name, health bar, status.</summary>
        static SquadCard SquadCardUi(GameObject hud, int slot)
        {
            // The same PixelLab Pro plate as the colony status panel, at the same height.
            var plate = HudPlate(hud, "plate_info", Vector2.zero, new Vector2(HudRow.CardX(slot), HudRow.Bottom),
                new Vector2(HudRow.CardWidth, HudRow.Height), UiPixels.Size);
            var root = plate.gameObject;
            root.name = $"Squad Card {slot + 1}";
            const float inset = 10f * LayoutPx;   // inside the plate's border, like the colony panel
            // The 48 px portrait at 2 reference units per pixel (UiPixels.Size), like the frames: 96 units, pixel for pixel.
            var portrait = Child(root, "Portrait").AddComponent<Image>();
            portrait.sprite = UiArt($"portrait_{slot + 1}", 0);
            portrait.preserveAspect = true;
            var pr = portrait.rectTransform;
            pr.anchorMin = pr.anchorMax = pr.pivot = new Vector2(0f, 0.5f);
            pr.anchoredPosition = new Vector2(inset, 0f);
            pr.sizeDelta = new Vector2(96f, 96f);
            const float textX = inset + 96f + 12f;
            float textWidth = HudRow.CardWidth - textX - inset;
            // Long names step the font down until they fit (SquadCard.FitName).
            var name = Label(root, "Name", new Vector2(0f, 1f), new Vector2(textX, -inset - 4f), 22, TextAnchor.UpperLeft);
            name.rectTransform.sizeDelta = new Vector2(textWidth, 34f);
            var status = Label(root, "Status", new Vector2(0f, 1f), new Vector2(textX, -inset - 40f), 22, TextAnchor.UpperLeft);
            status.rectTransform.sizeDelta = new Vector2(textWidth, 28f);
            var barBack = Child(root, "Health").AddComponent<Image>();
            barBack.color = new Color(0f, 0f, 0f, 0.6f);
            var br = barBack.rectTransform;
            br.anchorMin = br.anchorMax = br.pivot = new Vector2(0f, 0f);
            br.anchoredPosition = new Vector2(textX, inset + 6f);
            const float percentWidth = 84f;
            br.sizeDelta = new Vector2(textWidth - percentWidth, 18f);
            var percent = Label(root, "Health Percent", new Vector2(1f, 0f), new Vector2(-inset - 6f, inset + 6f + 9f), 22, TextAnchor.MiddleRight);
            percent.rectTransform.pivot = new Vector2(1f, 0.5f);
            percent.rectTransform.sizeDelta = new Vector2(percentWidth - 6f, 30f);
            var fill = Child(barBack.gameObject, "Fill").AddComponent<Image>();
            var fr = fill.rectTransform;
            fr.anchorMin = Vector2.zero;
            fr.anchorMax = Vector2.one;
            fr.pivot = new Vector2(0f, 0.5f);
            fr.offsetMin = new Vector2(2f, 2f);
            fr.offsetMax = new Vector2(-2f, -2f);
            // A little speaker at the portrait's top right while this marine talks on the radio (13x10 art pixels at
            // UiPixels.Size).
            var talking = Child(portrait.gameObject, "Talking").AddComponent<Image>();
            talking.sprite = Effect("hud_talk");
            talking.raycastTarget = false;
            talking.enabled = false;
            var tr = talking.rectTransform;
            tr.anchorMin = tr.anchorMax = tr.pivot = new Vector2(1f, 1f);
            tr.anchoredPosition = new Vector2(10f, 6f);
            tr.sizeDelta = new Vector2(13f, 10f) * UiPixels.Size;
            // The slot number on a small dark badge at the portrait's top-left corner (the speaker is top right, the
            // chevrons bottom right).
            var badge = Child(portrait.gameObject, "Slot Badge").AddComponent<Image>();
            badge.color = new Color(0.05f, 0.06f, 0.07f, 0.85f);
            badge.raycastTarget = false;
            var sr = badge.rectTransform;
            sr.anchorMin = sr.anchorMax = sr.pivot = new Vector2(0f, 1f);
            sr.anchoredPosition = new Vector2(-4f, 4f);
            sr.sizeDelta = new Vector2(26f, 28f);
            var slotText = Label(badge.gameObject, "Slot", new Vector2(0.5f, 0.5f), Vector2.zero, 22, TextAnchor.MiddleCenter);
            slotText.rectTransform.sizeDelta = new Vector2(26f, 28f);
            slotText.text = $"{slot + 1}";
            var card = root.AddComponent<SquadCard>();
            Set(card, "_slot", slotText);
            Set(card, "_talking", talking);
            Set(card, "_frame", plate);
            Set(card, "_portrait", portrait);
            Set(card, "_healthFill", fill);
            Set(card, "_name", name);
            Set(card, "_status", status);
            Set(card, "_healthPercent", percent);
            return card;
        }

        static (MenuPanel, DayScreen) BuildMenus()
        {
            var canvas = MakeCanvas("Menus", 10);

            // Menu panel: title screen, morning report, game over.
            var menuRoot = Panel(canvas, "Menu", Vector2.zero, Vector2.one, new Color(0f, 0f, 0f, 0.55f));
            var window = Panel(menuRoot, "Window", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Color(0.08f, 0.09f, 0.11f, 0.95f), framed: true);
            window.GetComponent<RectTransform>().sizeDelta = new Vector2(1200f, 680f);
            var title = Label(window, "Title", new Vector2(0.5f, 1f), new Vector2(0f, -40f), 58, TextAnchor.UpperCenter);
            title.rectTransform.sizeDelta = new Vector2(1100f, 160f);
            var body = Label(window, "Body", new Vector2(0.5f, 1f), new Vector2(0f, -220f), 30, TextAnchor.UpperCenter);
            body.rectTransform.sizeDelta = new Vector2(1060f, 200f);
            body.horizontalOverflow = HorizontalWrapMode.Wrap;
            var buttonColumn = Column(window, "Buttons", new Vector2(0.5f, 0f), new Vector2(0f, 40f), new Vector2(620f, 230f));
            var menuButtons = new Object[3];
            for (int i = 0; i < 3; i++)
            {
                menuButtons[i] = UIButton(buttonColumn, $"Button {i + 1}", 64f, 32);
            }
            var menu = canvas.AddComponent<MenuPanel>();
            Set(menu, "_root", menuRoot);
            Set(menu, "_title", title);
            Set(menu, "_body", body);
            Set(menu, "_buttons", menuButtons);
            menuRoot.SetActive(false);

            // Day screen (approved 2026-11-06): a status bar across the top, last night's report on one line under it,
            // then the colony map (left, framed by DayMapView) and the tall PixelLab day panel (right) with the page
            // tabs, the rows and a hint line (only its plain edges stretch, the hazard corners stay as drawn).
            // A fixed 1920x1080 frame in the middle of the screen: the canvas is always at least that big (UiScale), so on
            // other screen shapes the frame stays whole and the wall backdrop fills the space around it.
            var dayRoot = Child(canvas, "Day Shift");
            var dayRect = dayRoot.AddComponent<RectTransform>();
            dayRect.anchorMin = dayRect.anchorMax = dayRect.pivot = new Vector2(0.5f, 0.5f);
            dayRect.sizeDelta = new Vector2(1920f, 1080f);
            bool dayPanelArt = AssetImporter.GetAtPath("Assets/Art/UI/day_panel.png") != null;
            // The panel: x 1171-1891, from 150 below the top to 26 above the bottom (DayLayout).
            var panel = Panel(dayRoot, "Panel", new Vector2(DayLayout.PanelLeft / 1920f, DayLayout.Bottom / 1080f),
                new Vector2(DayLayout.Right / 1920f, (1080f - DayLayout.ContentTop) / 1080f), new Color(0.06f, 0.07f, 0.09f, 0.97f), framed: true,
                frameArt: dayPanelArt ? "day_panel" : "panel");
            // Rows stay clear of the frame's corner ornaments (about 90 reference pixels each).
            float panelHeight = 1080f - DayLayout.ContentTop - DayLayout.Bottom;
            var list = Column(panel, "Actions", new Vector2(0.5f, 0f), new Vector2(0f, 96f), new Vector2(650f, panelHeight - 96f - 112f));
            list.GetComponent<VerticalLayoutGroup>().spacing = 4f;
            var hint = Label(panel, "Hint", new Vector2(0.5f, 0f), new Vector2(0f, 26f), 22, TextAnchor.MiddleCenter);
            hint.rectTransform.sizeDelta = new Vector2(540f, 64f);
            hint.horizontalOverflow = HorizontalWrapMode.Wrap;
            hint.color = new Color(0.95f, 0.64f, 0.23f);

            // The status bar: DayScreen fills it (day, money, ammo, colonists, fatigue, then tonight's forecast).
            var bar = StatPlate(dayRoot, "Status Bar", new Vector2(DayLayout.Left, -DayLayout.Top), new Vector2(DayLayout.Right - DayLayout.Left, DayLayout.BarHeight));
            // Last night's report on one line just under the bar, lined up with the bar's first item.
            var report = Label(dayRoot, "Report", new Vector2(0f, 1f), new Vector2(DayLayout.Left + 30f, -(DayLayout.Top + DayLayout.BarHeight + 2f)), 22, TextAnchor.UpperLeft);
            report.rectTransform.sizeDelta = new Vector2(DayLayout.Right - DayLayout.Left - 60f, 40f);
            report.horizontalOverflow = HorizontalWrapMode.Wrap;
            report.color = new Color(0.8f, 0.85f, 0.9f);
            report.supportRichText = true;

            var day = canvas.AddComponent<DayScreen>();
            Set(day, "_root", dayRoot);
            Set(day, "_bar", (RectTransform)bar.transform);
            Set(day, "_report", report);
            Set(day, "_hint", hint);
            Set(day, "_list", list.transform);
            dayRoot.SetActive(false);
            return (menu, day);
        }

        static GameObject Panel(GameObject parent, string name, Vector2 anchorMin, Vector2 anchorMax, Color color, bool framed = false, string frameArt = "panel")
        {
            var go = Child(parent, name);
            var rect = go.AddComponent<RectTransform>();
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            var image = go.AddComponent<Image>();
            image.color = color;
            var frame = framed ? UiArt(frameArt) : null;
            if (frame != null)
            {
                // The PixelLab panel frame, 9-sliced.
                image.sprite = frame;
                image.type = Image.Type.Sliced;
                image.pixelsPerUnitMultiplier = UiPixels.Multiplier;
                image.color = new Color(1f, 1f, 1f, color.a);
            }
            return go;
        }

        /// <summary>
        /// Ties each marine's name to a sprite look (marine_1 to marine_9, in the order of the starting squad then the
        /// recruits) and to a portrait (Assets/Art/UI/portrait_&lt;surname&gt;.png once picked, the old slot portraits
        /// as stand-ins for the starting squad). Entries already in the asset keep their look.
        /// </summary>
        static void AssignLooks(CampaignSettings settings)
        {
            var names = settings.startingSquad.Concat(settings.recruits).ToArray();
            var looks = new List<CampaignSettings.MarineLook>();
            for (int i = 0; i < names.Length; i++)
            {
                var existing = settings.LookFor(names[i]);
                string surname = names[i].Contains(". ") ? names[i].Substring(names[i].IndexOf(". ") + 2) : names[i];
                var portrait = UiArt($"portrait_{surname.ToLowerInvariant()}", 0);
                if (portrait == null && i < 3)
                {
                    portrait = UiArt($"portrait_{i + 1}", 0);
                }
                looks.Add(new CampaignSettings.MarineLook
                {
                    name = names[i],
                    look = existing != null ? existing.look : i,
                    portrait = portrait != null ? portrait : existing?.portrait,
                });
            }
            settings.looks = looks.ToArray();
        }

        /// <summary>Gives each weapon its PixelLab icon (Assets/Art/UI/icon_*.png) where it has none yet.</summary>
        static void AssignWeaponIcons()
        {
            var icons = new Dictionary<string, string> { { "rifle", "icon_rifle" }, { "shotgun", "icon_shotgun" }, { "mg", "icon_machinegun" }, { "flamer", "icon_flamethrower" } };
            foreach (string guid in AssetDatabase.FindAssets("t:WeaponData", new[] { "Assets/Data/Weapons" }))
            {
                var weapon = AssetDatabase.LoadAssetAtPath<WeaponData>(AssetDatabase.GUIDToAssetPath(guid));
                if (weapon.icon == null && icons.TryGetValue(weapon.id, out string icon))
                {
                    weapon.icon = UiArt(icon, 0);
                    EditorUtility.SetDirty(weapon);
                }
            }
        }

        /// <summary>Where a held gun's grip (its sprite's pivot) sits on the marine's body sprite, in cells from its middle:
        /// 4 art pixels behind it and 6 below, where the hands reach forward (picked on the Marine Gun Overlays page).</summary>
        internal static readonly Vector2 GunGrip = new(-4f / Ppu, -6f / Ppu);

        /// <summary>Each weapon's gun in hand (Assets/Art/Sprites/gun_&lt;id&gt;) and where its barrel ends.</summary>
        internal static void AssignHeldGuns()
        {
            foreach (string guid in AssetDatabase.FindAssets("t:WeaponData", new[] { "Assets/Data/Weapons" }))
            {
                var weapon = AssetDatabase.LoadAssetAtPath<WeaponData>(AssetDatabase.GUIDToAssetPath(guid));
                var sprite = AssetDatabase.LoadAssetAtPath<Sprite>($"{SpriteFolder}/gun_{weapon.id}.png");
                weapon.heldSprite = sprite;
                weapon.heldMuzzle = sprite != null ? BarrelTip(sprite, new Vector2(1.2f, 0f)) : new Vector2(1.2f, 0f);
                EditorUtility.SetDirty(weapon);
            }
        }

        /// <summary>A UI sprite from Assets/Art/UI with its 9-slice border set (in pixels), or null if it's missing.</summary>
        /// <summary>
        /// One art pixel of the first UI art (3 reference units). HUD and day-shift layouts are written in it, so they
        /// didn't move when the UI art changed to the finer <see cref="UiPixels.Size"/> (2 units, the map's pixel size).
        /// </summary>
        const float LayoutPx = 3f;

        /// <summary>The 9-slice borders of the UI frames in their own art pixels (left, bottom, right, top): the
        /// corner ornaments and the frame edge stay whole, the rest stretches.</summary>
        static readonly Dictionary<string, Vector4> UiBorders = new()
        {
            { "panel", new Vector4(16, 16, 16, 16) },
            { "button", new Vector4(10, 10, 10, 10) },
            { "day_panel", new Vector4(28, 28, 28, 28) },
            { "map_frame", new Vector4(28, 28, 28, 28) },
            { "plate_info", new Vector4(10, 10, 10, 10) },
        };

        /// <summary>A UI sprite, with its 9-slice border from <see cref="UiBorders"/> when it's a frame.</summary>
        static Sprite UiArt(string name) => UiArt(name, UiBorders.TryGetValue(name, out var border) ? border : Vector4.zero);

        static Sprite UiArt(string name, int border) => UiArt(name, new Vector4(border, border, border, border));

        /// <summary>A UI sprite with its 9-slice border as (left, bottom, right, top) in pixels.</summary>
        static Sprite UiArt(string name, Vector4 border)
        {
            string path = $"Assets/Art/UI/{name}.png";
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null)
            {
                return null;
            }
            if (border != Vector4.zero && importer.spriteBorder != border)
            {
                importer.spriteBorder = border;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        /// <summary>The day-shift backdrop tile (Assets/Art/UI/backdrop.png), imported for tiling.</summary>
        static Sprite BackdropArt()
        {
            const string path = "Assets/Art/UI/backdrop.png";
            var importer = AssetImporter.GetAtPath(path) as TextureImporter ?? throw new FileNotFoundException(path);
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            if (settings.spriteMeshType != SpriteMeshType.FullRect || importer.wrapMode != TextureWrapMode.Repeat)
            {
                settings.spriteMeshType = SpriteMeshType.FullRect;
                importer.SetTextureSettings(settings);
                importer.wrapMode = TextureWrapMode.Repeat;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        /// <summary>A PixelLab info plate (9-sliced) placed from the top-left of the screen.</summary>
        static Image StatPlate(GameObject parent, string name, Vector2 topLeft, Vector2 size)
        {
            var image = Child(parent, name).AddComponent<Image>();
            var art = UiArt("plate_info");
            image.sprite = art;
            image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = UiPixels.Multiplier;
            image.color = Color.white;
            image.raycastTarget = false;
            var rect = image.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = topLeft;
            rect.sizeDelta = size;
            return image;
        }

        /// <summary>A 9-sliced PixelLab HUD plate behind some HUD text, anchored to a screen corner.</summary>
        static Image HudPlate(GameObject hud, string art, Vector2 corner, Vector2 position, Vector2 size, float pixelScale)
        {
            var image = Child(hud, $"Plate {art}").AddComponent<Image>();
            image.sprite = UiArt(art);
            image.type = Image.Type.Sliced;
            // pixelScale screen pixels per art pixel at the 1080p reference (the canvas works at 100 per unit).
            image.pixelsPerUnitMultiplier = 100f / Ppu / pixelScale; // UiPixels.Multiplier at UiPixels.Size
            image.raycastTarget = false;
            var rect = image.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = corner;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return image;
        }

        static GameObject Column(GameObject parent, string name, Vector2 anchor, Vector2 offset, Vector2 size)
        {
            var go = Child(parent, name);
            var rect = go.AddComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
            rect.anchoredPosition = offset;
            rect.sizeDelta = size;
            var layout = go.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 6f;
            layout.childAlignment = TextAnchor.LowerCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            return go;
        }

        static Button UIButton(GameObject parent, string name, float height, int fontSize)
        {
            var go = Child(parent, name);
            go.AddComponent<RectTransform>().sizeDelta = new Vector2(0f, height);
            var image = go.AddComponent<Image>();
            var frame = UiArt("button");
            image.sprite = frame;
            image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = UiPixels.Multiplier;
            var button = go.AddComponent<Button>();
            var colors = button.colors;
            // The PixelLab button frame is tinted: dim normally, bright when highlighted, amber when selected.
            colors.normalColor = new Color(0.55f, 0.6f, 0.62f);
            colors.highlightedColor = Color.white;
            colors.selectedColor = new Color(1f, 0.82f, 0.5f);
            colors.pressedColor = new Color(0.85f, 0.7f, 0.2f);
            colors.disabledColor = new Color(0.25f, 0.25f, 0.28f, 0.7f);
            button.colors = colors;
            var label = Label(go, "Label", new Vector2(0.5f, 0.5f), Vector2.zero, fontSize, TextAnchor.MiddleCenter);
            var labelRect = label.rectTransform;
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = new Vector2(16f, 0f);
            labelRect.offsetMax = new Vector2(-16f, 0f);
            return button;
        }

        static Text Label(GameObject parent, string name, Vector2 anchor, Vector2 offset, int size, TextAnchor alignment)
        {
            var go = Child(parent, name);
            var rect = go.AddComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
            rect.anchoredPosition = offset;
            rect.sizeDelta = new Vector2(1400f, size * 1.6f);
            var text = go.AddComponent<Text>();
            GameFont.Apply(text, size);
            text.alignment = alignment;
            text.color = Color.white;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            var outline = go.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.85f);
            outline.effectDistance = new Vector2(2f, -2f);
            return text;
        }

        // ---------- Helpers ----------

        static GameObject Child(GameObject parent, string name)
        {
            var child = new GameObject(name) { layer = parent.layer };
            child.transform.SetParent(parent.transform, false);
            return child;
        }

        static SpriteRenderer MakeSprite(GameObject go, Sprite sprite, int order, Material material = null)
        {
            var renderer = go.AddComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            renderer.sortingOrder = order;
            if (material != null)
            {
                renderer.sharedMaterial = material;
            }
            return renderer;
        }

        static Light2D MakeLight(GameObject go, float radius, float intensity, Color color)
        {
            var light = go.AddComponent<Light2D>();
            light.lightType = Light2D.LightType.Point;
            light.pointLightOuterRadius = radius;
            light.pointLightInnerRadius = 0f;
            light.intensity = intensity;
            light.color = color;
            light.falloffIntensity = 0.6f;
            // Only the lights marked with ShadowLight cast shadows (and only with Settings → Shadows on).
            light.shadowsEnabled = false;
            return light;
        }

        /// <summary>The round shadow shape under a marine (their sprites change at runtime, so it isn't traced).</summary>
        const float MarineShadowRadius = 0.3f;


        /// <summary>A light that casts shadows from buildings and crates (switched with Settings → Shadows).</summary>
        /// <summary>The shadow under a lamp post's round base.</summary>
        // Small, so the wedge its own lamp throws from it is a thin one (0.3 until 2026-11-11).
        const float LampShadowRadius = 0.15f;

        static Light2D CastsShadows(Light2D light)
        {
            light.gameObject.AddComponent<ShadowLight>();
            light.shadowsEnabled = true;
            light.shadowIntensity = ShadowLight.Intensity;
            return light;
        }

        /// <summary>Sets a serialized (usually private) field, as the Inspector would.</summary>
        static void Set(Object target, string field, object value)
        {
            var so = new SerializedObject(target);
            var property = so.FindProperty(field) ?? throw new System.ArgumentException($"{target.GetType().Name} has no field {field}");
            switch (value)
            {
                case Object[] array:
                    property.arraySize = array.Length;
                    for (int i = 0; i < array.Length; i++)
                    {
                        property.GetArrayElementAtIndex(i).objectReferenceValue = array[i];
                    }
                    break;
                case Object reference:
                    property.objectReferenceValue = reference;
                    break;
                case float number:
                    property.floatValue = number;
                    break;
                case int number:
                    property.intValue = number;
                    break;
                case bool flag:
                    property.boolValue = flag;
                    break;
                case Vector2 vector:
                    property.vector2Value = vector;
                    break;
                case RectInt rect:
                    property.rectIntValue = rect;
                    break;
                case SideTasks.Place[] places:
                    property.arraySize = places.Length;
                    for (int i = 0; i < places.Length; i++)
                    {
                        var element = property.GetArrayElementAtIndex(i);
                        element.FindPropertyRelative(nameof(SideTasks.Place.where)).stringValue = places[i].where;
                        element.FindPropertyRelative(nameof(SideTasks.Place.point)).objectReferenceValue = places[i].point;
                        var lamps = element.FindPropertyRelative(nameof(SideTasks.Place.lamps));
                        lamps.arraySize = places[i].lamps.Length;
                        for (int j = 0; j < places[i].lamps.Length; j++)
                        {
                            lamps.GetArrayElementAtIndex(j).objectReferenceValue = places[i].lamps[j];
                        }
                    }
                    break;
                case Vector2Int[] cells:
                    property.arraySize = cells.Length;
                    for (int i = 0; i < cells.Length; i++)
                    {
                        property.GetArrayElementAtIndex(i).vector2IntValue = cells[i];
                    }
                    break;
                case bool[] flags:
                    property.arraySize = flags.Length;
                    for (int i = 0; i < flags.Length; i++)
                    {
                        property.GetArrayElementAtIndex(i).boolValue = flags[i];
                    }
                    break;
                case string[] texts:
                    property.arraySize = texts.Length;
                    for (int i = 0; i < texts.Length; i++)
                    {
                        property.GetArrayElementAtIndex(i).stringValue = texts[i];
                    }
                    break;
                case float[] numbers:
                    property.arraySize = numbers.Length;
                    for (int i = 0; i < numbers.Length; i++)
                    {
                        property.GetArrayElementAtIndex(i).floatValue = numbers[i];
                    }
                    break;
                case Vector2[] vectors:
                    property.arraySize = vectors.Length;
                    for (int i = 0; i < vectors.Length; i++)
                    {
                        property.GetArrayElementAtIndex(i).vector2Value = vectors[i];
                    }
                    break;
                case AnimationCurve curve:
                    property.animationCurveValue = curve;
                    break;
                case string text:
                    property.stringValue = text;
                    break;
                default:
                    throw new System.ArgumentException($"Unsupported value for {field}");
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
