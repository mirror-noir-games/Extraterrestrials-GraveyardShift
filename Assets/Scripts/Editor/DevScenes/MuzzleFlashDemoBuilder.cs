using GraveyardShift.Combat;
using GraveyardShift.Dev;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace GraveyardShift.Editor
{
    /// <summary>
    /// Builds Dev_MuzzleFlash: the two muzzle flash styles side by side on a dark night, at the game's 960×540 view.
    /// Left: one look picked at random for each round (<see cref="MuzzleFlash.Style.PerShot"/>). Right: the looks
    /// cycled for as long as the gun fires (<see cref="MuzzleFlash.Style.Loop"/>). One row each for the rifle, the
    /// machine gun, the shotgun and a turret; every gun fires bursts with plain tracers (<see cref="MuzzleFlashDemo"/>).
    /// </summary>
    static class MuzzleFlashDemoBuilder
    {
        const string Sprites = "Assets/Art/Sprites";
        const string Effects = "Assets/Art/Effects";
        const string UnlitMaterialPath = "Packages/com.unity.render-pipelines.universal/Runtime/Materials/Sprite-Unlit-Default.mat";
        const float ViewHeight = 540f / 16f;

        static readonly (string label, string weapon, string kind, float y)[] Rows =
        {
            ("RIFLE", "Rifle", "rifle", 10.5f),
            ("MACHINE GUN", "MachineGun", "mg", 4f),
            ("SHOTGUN", "Shotgun", "shotgun", -2.5f),
            ("TURRET", null, "turret", -9f),
        };

        [MenuItem("Tools/Graveyard Shift/Dev Scenes/Rebuild Muzzle Flash Demo")]
        static void Build()
        {
            ConfigureFlashArt();
            var scene = DevSceneBuilder.NewBaseScene(out Light2D globalLight);
            // A dark night's ambient light (in the game NightSky sets it from the moon).
            globalLight.intensity = 0.11f;
            globalLight.color = new Color(0.55f, 0.62f, 0.85f);
            Object.DestroyImmediate(GameObject.Find("Scale Marker (16px)"));
            GameObject.Find("Floor").GetComponent<SpriteRenderer>().size = new Vector2(70f, 40f);
            var camera = Object.FindAnyObjectByType<Camera>();
            camera.orthographicSize = ViewHeight / 2f;
            var pixelPerfect = Object.FindAnyObjectByType<PixelPerfectCamera>();
            pixelPerfect.refResolutionX = 960;
            pixelPerfect.refResolutionY = 540;
            pixelPerfect.gridSnapping = PixelPerfectCamera.GridSnapping.UpscaleRenderTexture;

            var unlit = AssetDatabase.LoadAssetAtPath<Material>(UnlitMaterialPath);
            foreach (var row in Rows)
            {
                Gun(row.weapon, row.kind, new Vector2(-24f, row.y), MuzzleFlash.Style.PerShot, unlit);
                Gun(row.weapon, row.kind, new Vector2(6f, row.y), MuzzleFlash.Style.Loop, unlit);
            }

            // The bullet sprite fades along its length, so two of them, bright end out, make one line top to bottom.
            foreach (float angle in new[] { 90f, -90f })
            {
                var divider = new GameObject("Divider").AddComponent<SpriteRenderer>();
                divider.sprite = Load($"{Effects}/bullet");
                divider.color = new Color(1f, 0.85f, 0.3f, 0.5f);
                divider.sharedMaterial = unlit;
                divider.transform.localScale = new Vector3(40f, 0.5f, 1f);
                divider.transform.SetPositionAndRotation(new Vector3(0f, angle > 0f ? 9f : -9f, 0f), Quaternion.Euler(0f, 0f, angle));
            }

            BuildLabels();
            DevSceneBuilder.Save(scene, "Dev_MuzzleFlash");
        }

        static void Gun(string weaponAsset, string kind, Vector2 position, MuzzleFlash.Style style, Material unlit)
        {
            var root = new GameObject($"{kind} ({style})");
            root.transform.position = position;
            Transform muzzleParent;
            Vector3 muzzleOffset;
            if (weaponAsset != null)
            {
                var body = Sprite(root, "Sprite", Load($"{Sprites}/marine_1"), 10);
                Light(root, "Glow", 2.2f, 0.5f, new Color(0.8f, 0.85f, 1f));
                var flashlight = Light(root, "Flashlight", 11f, 1.45f, new Color(1f, 0.96f, 0.85f));
                flashlight.transform.localPosition = new Vector3(0.47f, 0f, 0f);
                flashlight.falloffIntensity = 0.3f;
                flashlight.pointLightInnerAngle = 25f;
                flashlight.pointLightOuterAngle = 55f;
                flashlight.transform.localRotation = Quaternion.Euler(0f, 0f, -90f);
                muzzleParent = root.transform;
                // The weapon's own gun in the marine's hands, as in the game (NightSceneBuilder.GunGrip).
                var held = AssetDatabase.LoadAssetAtPath<WeaponData>($"Assets/Data/Weapons/{weaponAsset}.asset");
                var heldGun = Sprite(body.gameObject, "Gun", held != null ? held.heldSprite : null, 11);
                heldGun.transform.localPosition = NightSceneBuilder.GunGrip;
                muzzleOffset = held != null && held.heldSprite != null
                    ? NightSceneBuilder.GunGrip + held.heldMuzzle
                    : NightSceneBuilder.BarrelTip(body.sprite, new Vector2(0.6f, -0.09f));
            }
            else
            {
                Sprite(root, "Base", Load($"{Sprites}/turret_base"), 4);
                var head = Sprite(root, "Head", Load($"{Sprites}/turret_head"), 6);
                var beam = Light(head.gameObject, "Search Beam", 9f, 0.55f, new Color(0.85f, 0.92f, 1f));
                beam.pointLightInnerAngle = 8f;
                beam.pointLightOuterAngle = 26f;
                beam.transform.localRotation = Quaternion.Euler(0f, 0f, -90f);
                Light(root, "Light", 1.5f, 0.5f, new Color(1f, 0.4f, 0.3f));
                muzzleParent = head.transform;
                muzzleOffset = NightSceneBuilder.BarrelTip(head.sprite, new Vector2(0.65f, 0f));
            }

            var muzzle = new GameObject("Muzzle");
            muzzle.transform.SetParent(muzzleParent, false);
            muzzle.transform.localPosition = muzzleOffset;
            var flash = Sprite(muzzle, "Flash", Load($"{Effects}/muzzle_{kind}_1"), 12);
            flash.sharedMaterial = unlit;
            flash.enabled = false;
            var flashLight = Light(muzzle, "Flash Light", 3f, 1.2f, new Color(1f, 0.8f, 0.45f));
            flashLight.enabled = false;

            var gun = root.AddComponent<MuzzleFlashDemo>();
            var data = weaponAsset == null ? null : AssetDatabase.LoadAssetAtPath<WeaponData>($"Assets/Data/Weapons/{weaponAsset}.asset");
            var gunObject = new SerializedObject(gun);
            gunObject.FindProperty("_data").objectReferenceValue = data;
            gunObject.FindProperty("_muzzle").objectReferenceValue = muzzle.transform;
            gunObject.FindProperty("_tracer").objectReferenceValue = Load($"{Effects}/{(kind == "shotgun" ? "pellet" : "bullet")}");
            gunObject.FindProperty("_tracerMaterial").objectReferenceValue = unlit;
            gunObject.ApplyModifiedPropertiesWithoutUndo();

            var muzzleFlash = muzzle.AddComponent<MuzzleFlash>();
            var flashObject = new SerializedObject(muzzleFlash);
            flashObject.FindProperty("_source").objectReferenceValue = gun;
            flashObject.FindProperty("_sprite").objectReferenceValue = flash;
            flashObject.FindProperty("_light").objectReferenceValue = flashLight;
            flashObject.FindProperty("_style").enumValueIndex = (int)style;
            flashObject.FindProperty("_overrideStyle").boolValue = true;
            var looks = flashObject.FindProperty("_looks");
            var turretLooks = NightSceneBuilder.MuzzleLooks("turret");
            looks.arraySize = turretLooks.Length;
            for (int i = 0; i < turretLooks.Length; i++)
            {
                looks.GetArrayElementAtIndex(i).objectReferenceValue = turretLooks[i];
            }
            flashObject.FindProperty("_lightRadius").floatValue = 3f;
            flashObject.FindProperty("_lightIntensity").floatValue = 1.3f;
            flashObject.ApplyModifiedPropertiesWithoutUndo();
        }

        static SpriteRenderer Sprite(GameObject parent, string name, Sprite sprite, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent.transform, false);
            var renderer = go.AddComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            renderer.sortingOrder = order;
            return renderer;
        }

        static Light2D Light(GameObject parent, string name, float radius, float intensity, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent.transform, false);
            var light = go.AddComponent<Light2D>();
            light.lightType = Light2D.LightType.Point;
            light.pointLightOuterRadius = radius;
            light.pointLightInnerRadius = 0f;
            light.intensity = intensity;
            light.color = color;
            light.falloffIntensity = 0.6f;
            light.shadowsEnabled = false;
            return light;
        }

        static void BuildLabels()
        {
            var canvasObject = new GameObject("Labels");
            var canvas = canvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;
            Label(canvasObject, "A: ONE LOOK PER ROUND", new Vector2(0.25f, 1f), new Vector2(0f, -16f), 36);
            Label(canvasObject, "B: LOOP WHILE FIRING", new Vector2(0.75f, 1f), new Vector2(0f, -16f), 36);
            foreach (var row in Rows)
            {
                float y = 0.5f + (row.y + 1.6f) / ViewHeight;
                Label(canvasObject, row.label, new Vector2(0.25f, y), new Vector2(-330f, 0f), 24);
                Label(canvasObject, row.label, new Vector2(0.75f, y), new Vector2(-330f, 0f), 24);
            }
        }

        static void Label(GameObject canvas, string text, Vector2 anchor, Vector2 offset, int size)
        {
            var go = new GameObject(text);
            go.transform.SetParent(canvas.transform, false);
            var rect = go.AddComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = offset;
            rect.sizeDelta = new Vector2(700f, 60f);
            var label = go.AddComponent<Text>();
            label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.fontSize = size;
            label.alignment = TextAnchor.UpperCenter;
            label.color = new Color(1f, 1f, 1f, 0.85f);
            go.AddComponent<Outline>().effectColor = Color.black;
        }

        static Sprite Load(string path) =>
            AssetDatabase.LoadAssetAtPath<Sprite>(path + ".png") ?? throw new System.IO.FileNotFoundException(path + ".png");

        /// <summary>Pixel-art import settings for the flash looks, with the pivot at the barrel tip (left middle).</summary>
        static void ConfigureFlashArt()
        {
            AssetDatabase.Refresh();
            foreach (string guid in AssetDatabase.FindAssets("muzzle_ t:Texture2D", new[] { Effects }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.spritePixelsPerUnit = 16;
                importer.filterMode = FilterMode.Point;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.mipmapEnabled = false;
                importer.alphaIsTransparency = true;
                var settings = new TextureImporterSettings();
                importer.ReadTextureSettings(settings);
                settings.spriteMeshType = SpriteMeshType.FullRect;
                settings.spriteAlignment = (int)SpriteAlignment.LeftCenter;
                importer.SetTextureSettings(settings);
                importer.SaveAndReimport();
            }
        }
    }
}
