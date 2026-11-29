using GraveyardShift.Dev;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace GraveyardShift.Editor
{
    /// <summary>
    /// Builds Dev_Perspective: the same small piece of colony twice, side by side. Left: true top-down (what the game
    /// uses now: flat walls, rotating sprites). Right: a 3/4 view like SNES-era Zelda (front walls with height,
    /// upright characters facing 4 directions, sorted so they can walk behind buildings). A marine walks the same
    /// loop in both, chased by three aliens.
    /// </summary>
    static class PerspectiveDemoBuilder
    {
        const string Art = "Assets/Art/Placeholder";
        const string Perspective = Art + "/Perspective";

        // Both halves share this layout, in coordinates local to each half's centre.
        static readonly RectInt BuildingFootprint = new(-5, 1, 6, 3);
        static readonly Vector2[] Crates = { new(3.5f, -2.5f), new(4.5f, -2.5f), new(-7.5f, -1.5f) };
        static readonly Vector2[] Loop = { new(-7f, -3.5f), new(6f, -3.5f), new(6f, 5.5f), new(-7f, 5.5f) };
        const float FenceY = -6.5f;

        [MenuItem("Tools/Graveyard Shift/Dev Scenes/Rebuild Perspective Demo")]
        static void Build()
        {
            ConfigurePerspectiveArt();
            var scene = DevSceneBuilder.NewBaseScene(out Light2D globalLight);
            globalLight.intensity = 0.85f;
            Object.DestroyImmediate(GameObject.Find("Scale Marker (16px)"));
            // 3/4 sorting uses -y * 16, so the floor has to sit below every possible order.
            GameObject.Find("Floor").GetComponent<SpriteRenderer>().sortingOrder = -10000;
            var pixelPerfect = Object.FindAnyObjectByType<PixelPerfectCamera>();
            pixelPerfect.gridSnapping = PixelPerfectCamera.GridSnapping.UpscaleRenderTexture;

            BuildTopDown(new Vector2(-10f, 0f));
            BuildThreeQuarter(new Vector2(10f, 0f));

            var divider = new GameObject("Divider").AddComponent<SpriteRenderer>();
            divider.sprite = Load($"{Art}/Effects/bullet");
            divider.color = new Color(1f, 0.85f, 0.3f);
            // The bullet sprite is long along x; scale that and stand it up.
            divider.transform.localScale = new Vector3(400f, 0.6f, 1f);
            divider.transform.rotation = Quaternion.Euler(0f, 0f, 90f);
            divider.sortingOrder = 2000;

            BuildLabels();
            DevSceneBuilder.Save(scene, "Dev_Perspective");
        }

        // ---------- Left: true top-down ----------

        static void BuildTopDown(Vector2 centre)
        {
            var root = new GameObject("Top-down (current)").transform;
            Tiled(root, "Building", Load($"{Art}/Tiles/wall"), centre + BuildingFootprint.center, BuildingFootprint.size, -50);
            foreach (var crate in Crates)
            {
                Sprite(root, "Crate", Load($"{Art}/Tiles/crate"), centre + crate, -50);
            }
            Tiled(root, "Fence", Load($"{Art}/Tiles/fence"), centre + new Vector2(0f, FenceY), new Vector2(20f, 1f), -50);

            var marine = Walker(root, "Marine", DemoWalker.Style.TopDown, Load($"{Art}/Characters/marine"), centre, 3f, null, Vector2.zero);
            for (int i = 0; i < 3; i++)
            {
                Walker(root, $"Alien {i + 1}", DemoWalker.Style.TopDown, Load($"{Art}/Characters/runner"), centre + Loop[0] + Vector2.left * (2 + i),
                    2.6f, marine.transform, new Vector2(-1.2f * (i + 1), 0.6f * (i - 1)));
            }
        }

        // ---------- Right: 3/4 view ----------

        static void BuildThreeQuarter(Vector2 centre)
        {
            var root = new GameObject("3/4 view").transform;
            // The building's footprint is where it stands; its front wall rises 2 tiles from the footprint's
            // bottom edge and the roof sits above that, so it covers whatever walks behind it.
            var footprint = BuildingFootprint;
            int order = SortOrder(centre.y + footprint.yMin);
            float wallHeight = 2f;
            var wallCentre = centre + new Vector2(footprint.center.x, footprint.yMin + wallHeight / 2f);
            Tiled(root, "Front Wall", Load($"{Perspective}/wall34"), wallCentre, new Vector2(footprint.width, wallHeight), order);
            Sprite(root, "Window", Load($"{Perspective}/window34"), centre + new Vector2(footprint.xMin + 1.5f, footprint.yMin + 1.5f), order + 1);
            Sprite(root, "Door", Load($"{Perspective}/door34"), centre + new Vector2(footprint.xMin + 4.5f, footprint.yMin + 0.5f), order + 1);
            Sprite(root, "Window", Load($"{Perspective}/window34"), centre + new Vector2(footprint.xMin + 3.5f, footprint.yMin + 1.5f), order + 1);
            float roofHeight = footprint.height + 1f;
            var roofCentre = centre + new Vector2(footprint.center.x, footprint.yMin + wallHeight + roofHeight / 2f);
            Tiled(root, "Roof", Load($"{Perspective}/roof34"), roofCentre, new Vector2(footprint.width, roofHeight), order);

            foreach (var crate in Crates)
            {
                // Pivot at the bottom: the crate stands on its ground position.
                var position = centre + crate - new Vector2(0f, 0.5f);
                Sprite(root, "Crate", Load($"{Perspective}/crate34"), position, SortOrder(position.y));
            }
            var fencePosition = centre + new Vector2(0f, FenceY - 0.5f);
            for (float x = -10f; x < 10f; x += 1f)
            {
                Sprite(root, "Fence", Load($"{Perspective}/fence34"), fencePosition + new Vector2(x + 0.5f, 0f), SortOrder(fencePosition.y));
            }

            var marine = Walker(root, "Marine", DemoWalker.Style.ThreeQuarter, Load($"{Perspective}/marine34_down_0"), centre, 3f, null, Vector2.zero);
            Set(marine, "_down", new Object[] { Load($"{Perspective}/marine34_down_0"), Load($"{Perspective}/marine34_down_1") });
            Set(marine, "_up", new Object[] { Load($"{Perspective}/marine34_up_0"), Load($"{Perspective}/marine34_up_1") });
            Set(marine, "_side", new Object[] { Load($"{Perspective}/marine34_right_0"), Load($"{Perspective}/marine34_right_1") });
            for (int i = 0; i < 3; i++)
            {
                var alien = Walker(root, $"Alien {i + 1}", DemoWalker.Style.ThreeQuarter, Load($"{Perspective}/runner34_0"), centre + Loop[0] + Vector2.left * (2 + i),
                    2.6f, marine.transform, new Vector2(-1.2f * (i + 1), 0.6f * (i - 1)));
                var frames = new Object[] { Load($"{Perspective}/runner34_0"), Load($"{Perspective}/runner34_1") };
                Set(alien, "_down", frames);
                Set(alien, "_up", frames);
                Set(alien, "_side", frames);
            }
        }

        // ---------- Helpers ----------

        static DemoWalker Walker(Transform parent, string name, DemoWalker.Style style, Sprite sprite, Vector2 start, float speed, Transform follow, Vector2 followOffset)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent);
            go.transform.position = follow == null ? start + Loop[0] : start;
            var body = new GameObject("Sprite");
            body.transform.SetParent(go.transform, false);
            var renderer = body.AddComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            renderer.sortingOrder = 10;
            if (style == DemoWalker.Style.ThreeQuarter)
            {
                var shadow = new GameObject("Shadow").AddComponent<SpriteRenderer>();
                shadow.transform.SetParent(go.transform, false);
                shadow.sprite = Load($"{Perspective}/shadow34");
                shadow.sortingOrder = -9000;
            }
            var walker = go.AddComponent<DemoWalker>();
            Set(walker, "_style", (int)style);
            Set(walker, "_renderer", renderer);
            Set(walker, "_speed", speed);
            Set(walker, "_follow", follow);
            Set(walker, "_followOffset", followOffset);
            var so = new SerializedObject(walker);
            var pathProperty = so.FindProperty("_path");
            pathProperty.arraySize = Loop.Length;
            for (int i = 0; i < Loop.Length; i++)
            {
                pathProperty.GetArrayElementAtIndex(i).vector2Value = start + Loop[i];
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            return walker;
        }

        static int SortOrder(float y) => -Mathf.RoundToInt(y * 16f);

        static SpriteRenderer Sprite(Transform parent, string name, Sprite sprite, Vector2 position, int order)
        {
            var renderer = new GameObject(name).AddComponent<SpriteRenderer>();
            renderer.transform.SetParent(parent);
            renderer.transform.position = position;
            renderer.sprite = sprite;
            renderer.sortingOrder = order;
            return renderer;
        }

        static SpriteRenderer Tiled(Transform parent, string name, Sprite sprite, Vector2 centre, Vector2 size, int order)
        {
            var renderer = Sprite(parent, name, sprite, centre, order);
            renderer.drawMode = SpriteDrawMode.Tiled;
            renderer.size = size;
            return renderer;
        }

        static void BuildLabels()
        {
            var canvasObject = new GameObject("Labels");
            var canvas = canvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            Label(canvasObject, "TRUE TOP-DOWN (now)", new Vector2(0.25f, 1f));
            Label(canvasObject, "3/4 VIEW (like SNES Zelda)", new Vector2(0.75f, 1f));
        }

        static void Label(GameObject canvas, string text, Vector2 anchor)
        {
            var go = new GameObject(text);
            go.transform.SetParent(canvas.transform, false);
            var rect = go.AddComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = new Vector2(0f, -20f);
            rect.sizeDelta = new Vector2(900f, 60f);
            var label = go.AddComponent<Text>();
            label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.fontSize = 40;
            label.alignment = TextAnchor.UpperCenter;
            label.color = Color.white;
            go.AddComponent<Outline>().effectColor = Color.black;
        }

        static Sprite Load(string path) =>
            AssetDatabase.LoadAssetAtPath<Sprite>(path + ".png") ?? throw new System.IO.FileNotFoundException(path + ".png");

        /// <summary>Pixel-art import settings; 3/4 sprites pivot at the bottom (their feet / ground line).</summary>
        static void ConfigurePerspectiveArt()
        {
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { Perspective }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.spritePixelsPerUnit = 16;
                importer.filterMode = FilterMode.Point;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.mipmapEnabled = false;
                var settings = new TextureImporterSettings();
                importer.ReadTextureSettings(settings);
                settings.spriteMeshType = SpriteMeshType.FullRect;
                bool tile = path.Contains("roof34") || path.Contains("wall34") || path.Contains("window34") || path.Contains("door34");
                settings.spriteAlignment = (int)(tile ? SpriteAlignment.Center : SpriteAlignment.BottomCenter);
                importer.SetTextureSettings(settings);
                importer.SaveAndReimport();
            }
        }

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
                case null:
                    property.objectReferenceValue = null;
                    break;
                case float number:
                    property.floatValue = number;
                    break;
                case int number:
                    property.intValue = number;
                    break;
                case Vector2 vector:
                    property.vector2Value = vector;
                    break;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
