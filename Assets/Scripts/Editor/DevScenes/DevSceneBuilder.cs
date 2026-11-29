using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using GraveyardShift.Dev;

namespace GraveyardShift.Editor
{
    /// <summary>
    /// Builds the dev test scenes in Assets/Scenes/Dev/ from code, so they can be rebuilt at any time. (Dev_Sandbox is
    /// built by NightSceneBuilder: the full night scene in dev mode.)
    /// Every dev scene shares the same base: a pixel-perfect camera at 640×360 / 16 PPU, a Global Light 2D
    /// and a placeholder floor. Dev scenes are not in the build settings.
    /// </summary>
    static class DevSceneBuilder
    {
        const string Menu = "Tools/Graveyard Shift/Dev Scenes/";
        const string SceneFolder = "Assets/Scenes/Dev";
        const string DevArtFolder = "Assets/Art/Dev";
        const int Ppu = 16;

        [MenuItem(Menu + "Rebuild Weather Demo")]
        static void BuildWeatherDemo()
        {
            var scene = NewBaseScene(out Light2D globalLight);
            globalLight.intensity = 0.3f;

            var lamp = CreateLight("Lamp", Light2D.LightType.Point, new Vector3(-8f, 4f, 0f), new Color(1f, 0.85f, 0.6f), 1.2f);
            lamp.pointLightOuterRadius = 7f;
            lamp.pointLightInnerRadius = 1f;

            var flashlight = CreateLight("Flashlight", Light2D.LightType.Point, Vector3.zero, new Color(1f, 0.96f, 0.85f), 1.5f);
            flashlight.pointLightOuterRadius = 10f;
            flashlight.pointLightInnerAngle = 30f;
            flashlight.pointLightOuterAngle = 50f;
            flashlight.transform.rotation = Quaternion.Euler(0f, 0f, -90f);

#if SEMAPYRUS_WEATHER
            // The weather managers find these objects by name at runtime, so keep the names as they are.
            var weather = new GameObject(PYRUSemaTools.EnvironmentSystemConfig.mWeatherSystemName);
            AddWeatherPrefab(weather.transform, PYRUSemaTools.EnvironmentSystemConfig.mWindSystemPrefabName, PYRUSemaTools.EnvironmentSystemConfig.mWindSystemName);
            var rain = AddWeatherPrefab(weather.transform, PYRUSemaTools.EnvironmentSystemConfig.mRainSystemPrefabName, PYRUSemaTools.EnvironmentSystemConfig.mRainSystemName);
            AddWeatherPrefab(weather.transform, PYRUSemaTools.EnvironmentSystemConfig.mFogSystemPrefabName, PYRUSemaTools.EnvironmentSystemConfig.mFogSystemName);

            // The asset's rain and wind prefabs already play its sample sounds. Its thunder points to a clip that isn't
            // in the package, so use the bundled Thunder.wav (child 3 is the thunder light, as RainManager expects).
            var thunderClip = AssetDatabase.LoadAssetAtPath<AudioClip>(WeatherAssetFolder + "/Audio/SFX/Thunder.wav");
            if (rain != null && thunderClip != null)
            {
                rain.transform.GetChild(3).GetComponent<AudioSource>().clip = thunderClip;
            }
#else
            Debug.LogWarning("The SemaPyrus weather asset isn't imported, so the weather demo has no weather. See docs/third-party-assets.md.");
#endif
            new GameObject("Weather Demo").AddComponent<WeatherDemoController>();
            Save(scene, "Dev_Weather");
        }

        [MenuItem(Menu + "New Dev Scene...")]
        static void NewDevScene()
        {
            Directory.CreateDirectory(SceneFolder);
            string path = EditorUtility.SaveFilePanelInProject("New dev scene", "Dev_", "unity", "Name the dev scene", SceneFolder);
            if (string.IsNullOrEmpty(path))
            {
                return;
            }
            var scene = NewBaseScene(out _);
            EditorSceneManager.SaveScene(scene, path);
        }

#if SEMAPYRUS_WEATHER
        const string WeatherAssetFolder = "Assets/" + PYRUSemaCore.ToolBoxConfig.publisherName + "/" + PYRUSemaCore.ToolBoxConfig.packageName;

        static GameObject AddWeatherPrefab(Transform parent, string prefabName, string objectName)
        {
            string path = $"{WeatherAssetFolder}/Prefabs/{prefabName}.prefab";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null)
            {
                Debug.LogError($"Weather prefab not found: {path}");
                return null;
            }
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            instance.name = objectName;
            return instance;
        }
#endif

        internal static UnityEngine.SceneManagement.Scene NewBaseScene(out Light2D globalLight)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var cameraObject = new GameObject("Main Camera") { tag = "MainCamera" };
            cameraObject.transform.position = new Vector3(0f, 0f, -10f);
            var camera = cameraObject.AddComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = 360f / Ppu / 2f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            cameraObject.AddComponent<UniversalAdditionalCameraData>();
            cameraObject.AddComponent<AudioListener>();
            var pixelPerfect = cameraObject.AddComponent<PixelPerfectCamera>();
            pixelPerfect.assetsPPU = Ppu;
            pixelPerfect.refResolutionX = 640;
            pixelPerfect.refResolutionY = 360;
            pixelPerfect.cropFrame = PixelPerfectCamera.CropFrame.None;
            pixelPerfect.gridSnapping = PixelPerfectCamera.GridSnapping.PixelSnapping;

            // Named like this because the weather asset's day/night manager looks it up by name.
            globalLight = CreateLight("Global Light 2D", Light2D.LightType.Global, Vector3.zero, Color.white, 1f);

            var floor = new GameObject("Floor").AddComponent<SpriteRenderer>();
            floor.sprite = DevSprite("DevFloor", DrawFloorTile);
            floor.drawMode = SpriteDrawMode.Tiled;
            floor.size = new Vector2(48f, 30f);
            floor.sortingOrder = -100;

            var marker = new GameObject("Scale Marker (16px)").AddComponent<SpriteRenderer>();
            marker.sprite = DevSprite("DevMarker", DrawMarker);

            return scene;
        }

        static Light2D CreateLight(string name, Light2D.LightType type, Vector3 position, Color color, float intensity)
        {
            var light = new GameObject(name).AddComponent<Light2D>();
            light.lightType = type;
            light.transform.position = position;
            light.color = color;
            light.intensity = intensity;
            return light;
        }

        internal static void Save(UnityEngine.SceneManagement.Scene scene, string name)
        {
            Directory.CreateDirectory(SceneFolder);
            string path = $"{SceneFolder}/{name}.unity";
            EditorSceneManager.SaveScene(scene, path);
            Debug.Log($"Built dev scene {path}");
        }

        // Placeholder art, generated once so dev scenes don't depend on paid sprite packs.
        static Sprite DevSprite(string name, System.Action<Texture2D> draw)
        {
            string path = $"{DevArtFolder}/{name}.png";
            if (!File.Exists(path))
            {
                Directory.CreateDirectory(DevArtFolder);
                var texture = new Texture2D(Ppu, Ppu, TextureFormat.RGBA32, false);
                draw(texture);
                File.WriteAllBytes(path, texture.EncodeToPNG());
                Object.DestroyImmediate(texture);
                AssetDatabase.ImportAsset(path);

                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                importer.textureType = TextureImporterType.Sprite;
                importer.spritePixelsPerUnit = Ppu;
                importer.filterMode = FilterMode.Point;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.mipmapEnabled = false;
                importer.wrapMode = TextureWrapMode.Repeat;
                var settings = new TextureImporterSettings();
                importer.ReadTextureSettings(settings);
                settings.spriteMeshType = SpriteMeshType.FullRect;
                importer.SetTextureSettings(settings);
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        static void DrawFloorTile(Texture2D t)
        {
            var plate = new Color32(58, 62, 70, 255);
            for (int y = 0; y < Ppu; y++)
            {
                for (int x = 0; x < Ppu; x++)
                {
                    Color32 c = plate;
                    if (x == 0 || y == Ppu - 1) c = new Color32(74, 79, 88, 255);
                    else if (x == Ppu - 1 || y == 0) c = new Color32(40, 43, 49, 255);
                    else if ((x == 2 || x == Ppu - 3) && (y == 2 || y == Ppu - 3)) c = new Color32(90, 95, 104, 255);
                    t.SetPixel(x, y, c);
                }
            }
            t.Apply();
        }

        static void DrawMarker(Texture2D t)
        {
            var outline = new Color32(16, 18, 20, 255);
            var body = new Color32(64, 104, 72, 255);
            var visor = new Color32(120, 220, 255, 255);
            for (int y = 0; y < Ppu; y++)
            {
                for (int x = 0; x < Ppu; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(8f, 8f));
                    Color32 c = d < 5f ? body : d < 6f ? outline : new Color32(0, 0, 0, 0);
                    if (x >= 9 && x <= 10 && y >= 7 && y <= 9) c = visor;
                    t.SetPixel(x, y, c);
                }
            }
            t.Apply();
        }
    }
}
