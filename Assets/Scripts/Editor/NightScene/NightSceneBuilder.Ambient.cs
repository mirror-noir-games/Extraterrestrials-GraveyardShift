using System.Collections.Generic;
using System.IO;
using System.Linq;
using GraveyardShift.World;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace GraveyardShift.Editor
{
    /// <summary>
    /// The colony's moving and glowing details (World/Ambient): roof fans spinning in their own pixels, lit windows,
    /// indicator lights, antenna beacons, chimney and exhaust smoke, vent steam, the generator's sparks, the landing
    /// pads' chase lights and windsocks, and moths at the lamps. Roof features come from
    /// Tools/Art/building_fixtures.json; fan frames from Tools/Art/fan_frames.py; windows, lights and the light dots
    /// from Tools/Art/building_glow.py. Missing art is skipped.
    /// </summary>
    static partial class NightSceneBuilder
    {
        const string FixturesPath = "Tools/Art/building_fixtures.json";
        const int AmbientOrder = -48;        // just above the buildings (-49)
        const int SmokeOrder = 30;           // over the roofs and everyone on the ground
        // Smoke and steam are faint, see-through wisps (Colony Dressing review: "very faint transparent smoke").
        /// <summary>Fans this big (radius, px) or bigger loop the fan hum; smaller ones are silent.</summary>
        const int HummingFan = 7;

        class Fixture
        {
            public List<int[]> fans = new(), smoke = new(), beacons = new(), amber = new(), sparks = new();
        }

        static Dictionary<string, Fixture> LoadFixtures()
        {
            var result = new Dictionary<string, Fixture>();
            if (!File.Exists(FixturesPath))
            {
                return result;
            }
            var buildings = (JObject)JObject.Parse(File.ReadAllText(FixturesPath))["buildings"];
            foreach (var (name, token) in buildings)
            {
                List<int[]> Points(string key) => token[key]?.Select(p => p.Select(v => (int)v).ToArray()).ToList() ?? new List<int[]>();
                result[name] = new Fixture { fans = Points("fans"), smoke = Points("smoke"), beacons = Points("beacons"), amber = Points("amber"), sparks = Points("sparks") };
            }
            return result;
        }

        /// <summary>A breaker's circuit by area, the same split as the lamps' (BuildScene): any lamp on it stands for
        /// it; null where no breaker reaches.</summary>
        static Floodlight Circuit(Vector2 at, List<Object>[] breakerLamps)
        {
            int breaker = at.x > 56f && at.y > 39f ? 0 : at.x < 56f && at.y < 44f ? 1 : -1;
            return breaker >= 0 && breakerLamps[breaker].Count > 0 ? (Floodlight)breakerLamps[breaker][0] : null;
        }

        static Sprite GlowSprite(string name) => AssetDatabase.LoadAssetAtPath<Sprite>($"{SpriteFolder}/Glow/{name}.png");

        /// <summary>A building's lit-window or indicator overlay (Tools/Art/building_glow.py), the building's own size.</summary>
        static Sprite BuildingGlow(string name) => AssetDatabase.LoadAssetAtPath<Sprite>($"{SpriteFolder}/Buildings/Glow/{name}.png");

        static readonly Color WindowLightColor = new(1f, 0.78f, 0.42f);
        const float WindowLightIntensity = 1.1f;
        /// <summary>A building gets one window light per this many pixels its windows spread over (at most 3).</summary>
        const int WindowLightSpan = 80;

        /// <summary>
        /// Warm lights over a window overlay (no shadows): its lit pixels split into 1 to 3 groups along their longer
        /// spread (k-means), a light over the middle of each, reaching 2 cells past the group's edge.
        /// </summary>
        static Light2D[] WindowLights(Sprite overlay, GameObject parent)
        {
            string path = AssetDatabase.GetAssetPath(overlay);
            var image = new Texture2D(2, 2);
            if (string.IsNullOrEmpty(path) || !image.LoadImage(File.ReadAllBytes(path)))
            {
                Object.DestroyImmediate(image);
                return new Light2D[0];
            }
            var lit = new List<Vector2>();
            for (int y = 0; y < image.height; y++)
            {
                for (int x = 0; x < image.width; x++)
                {
                    if (image.GetPixel(x, y).a > 0.5f)
                    {
                        lit.Add(new Vector2(x + 0.5f, y + 0.5f));
                    }
                }
            }
            var size = new Vector2(image.width, image.height);
            Object.DestroyImmediate(image);
            if (lit.Count == 0)
            {
                return new Light2D[0];
            }
            var min = lit.Aggregate(Vector2.Min);
            var max = lit.Aggregate(Vector2.Max);
            int k = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(max.x - min.x, max.y - min.y) / WindowLightSpan), 1, 3);
            // Start the groups spread evenly along the longer side, then settle them (a few rounds of k-means).
            bool wide = max.x - min.x >= max.y - min.y;
            var centres = Enumerable.Range(0, k).Select(i => Vector2.Lerp(min, max, (i + 0.5f) / k)).ToArray();
            if (!wide)
            {
                centres = Enumerable.Range(0, k).Select(i => new Vector2((min.x + max.x) / 2f, Mathf.Lerp(min.y, max.y, (i + 0.5f) / k))).ToArray();
            }
            var group = new int[lit.Count];
            for (int round = 0; round < 8; round++)
            {
                for (int p = 0; p < lit.Count; p++)
                {
                    group[p] = Enumerable.Range(0, k).OrderBy(i => (lit[p] - centres[i]).sqrMagnitude).First();
                }
                for (int i = 0; i < k; i++)
                {
                    var members = lit.Where((_, p) => group[p] == i).ToList();
                    if (members.Count > 0)
                    {
                        centres[i] = members.Aggregate(Vector2.zero, (sum, v) => sum + v) / members.Count;
                    }
                }
            }
            var lights = new List<Light2D>();
            for (int i = 0; i < k; i++)
            {
                var members = lit.Where((_, p) => group[p] == i).ToList();
                if (members.Count == 0)
                {
                    continue;
                }
                float reach = members.Max(v => (v - centres[i]).magnitude) / Ppu;
                var light = MakeLight(Child(parent, "Window Light"), reach + 2f, WindowLightIntensity, WindowLightColor);
                // The overlay's pivot is its middle.
                light.transform.localPosition = (centres[i] - size / 2f) / Ppu;
                lights.Add(light);
            }
            return lights.ToArray();
        }

        /// <summary>World position of a sprite pixel's centre, for a sprite whose bottom-left corner is at origin.</summary>
        static Vector2 PixelAt(Vector2 origin, int x, int y) => origin + new Vector2((x + 0.5f) / Ppu, (y + 0.5f) / Ppu);

        static void BuildAmbient(List<Object>[] breakerLamps, List<Floodlight> lamps)
        {
            var unlit = AssetDatabase.LoadAssetAtPath<Material>(UnlitMaterialPath);
            var fixtures = LoadFixtures();
            var root = new GameObject("Ambient");
            var smokeFrames = AnimFrames("fx_smoke", false);
            var sparkFrames = AnimFrames("fx_spark", false);
            var random = new System.Random(1113);

            // The buildings: fans, windows, indicator lights, beacons, chimneys.
            var counts = new Dictionary<string, int>();
            foreach (var (name, cell) in ColonyBuildings)
            {
                var sprite = AssetDatabase.LoadAssetAtPath<Sprite>($"{SpriteFolder}/Buildings/{name}.png");
                if (sprite == null)
                {
                    continue;
                }
                counts[name] = counts.TryGetValue(name, out int n) ? n + 1 : 1;
                var building = Child(root, $"{name} {counts[name]}");
                Vector2 origin = cell;
                Vector2 centre = origin + sprite.rect.size / Ppu / 2f;
                building.transform.position = centre;
                var circuit = Circuit(centre, breakerLamps);
                fixtures.TryGetValue(name, out var fixture);
                AddFixtures(building, name, origin, fixture, circuit, unlit, smokeFrames, random, Flipbook.Drive.Powered);

                // Lit windows: most steady, some flickering, a few dark (nobody home).
                var windows = BuildingGlow($"{name}_windows");
                double roll = random.NextDouble();
                if (windows != null && roll > 0.1)
                {
                    var glow = MakeSprite(Child(building, "Windows"), windows, AmbientOrder + 1, unlit);
                    glow.color = new Color(1f, 1f, 1f, 0.6f);
                    // A warm light over each group of windows, which warms the roof and spills onto the street; it
                    // flickers and goes out with the windows (picked on 2026-11-21 over a pixel halo).
                    var lights = WindowLights(windows, glow.gameObject);
                    glow.gameObject.AddComponent<Glow>().Setup(glow, roll > 0.25 ? Glow.Pattern.Steady : Glow.Pattern.Flicker, 1f, 0f, circuit, lights);
                }
                // Indicator lights in two sets, blinking out of step.
                for (int set = 0; set < 2; set++)
                {
                    var lights = BuildingGlow($"{name}_lights_{"ab"[set]}");
                    if (lights != null)
                    {
                        var glow = MakeSprite(Child(building, "Indicators"), lights, AmbientOrder + 2, unlit);
                        glow.gameObject.AddComponent<Glow>().Setup(glow, Glow.Pattern.Blink, 0.9f + set * 0.5f, 0.55f, circuit);
                    }
                }
            }

            // The generator: its fan runs while it does, its exhaust smokes (darker as it's hurt) and it sparks below
            // its line. All on the intact sprite, so they go with it when it blows up.
            var generator = Object.FindAnyObjectByType<Generator>();
            if (generator != null && fixtures.TryGetValue("generator", out var generatorFixture))
            {
                var intact = generator.transform.Find("Sprite");
                var sprite = intact.GetComponent<SpriteRenderer>().sprite;
                Vector2 origin = (Vector2)intact.position - sprite.rect.size / Ppu / 2f;
                var host = Child(intact.gameObject, "Ambient");
                var intactSprite = intact.GetComponent<SpriteRenderer>();
                AddFixtures(host, "generator", origin, generatorFixture, null, unlit, smokeFrames, random, Flipbook.Drive.Generator, generatorSmoke: true, order: intactSprite.sortingOrder + 1);
                if (sparkFrames.Length > 0)
                {
                    foreach (var at in new[] { new Vector2(1.2f, -0.6f), new Vector2(-1.8f, 0.5f) })
                    {
                        var spark = MakeSprite(Child(host, "Sparks"), sparkFrames[0], SmokeOrder - 1, unlit);
                        spark.transform.position = (Vector2)generator.transform.position + at;
                        spark.gameObject.AddComponent<Sparks>().Setup(spark, sparkFrames);
                    }
                }
            }

            // Steam from the vent grates now and then.
            if (smokeFrames.Length > 0)
            {
                foreach (var vent in Vents)
                {
                    var steam = Child(root, "Vent Steam");
                    steam.transform.position = new Vector2(vent.x + 0.5f, vent.y + 0.5f);
                    steam.AddComponent<Smoke>().Setup(smokeFrames, Smoke.Kind.Bursts, 1f, new Color(0.88f, 0.9f, 0.92f, 0.18f), SmokeOrder, null);
                }
            }

            // The landing pads: amber chase lights round the edge and a windsock at one corner.
            var amber = GlowSprite("dot_amber");
            var windsock = AnimFrames("windsock", false);
            foreach (var (cells, _) in SupplyPads)
            {
                var pad = Child(root, "Landing Pad Lights");
                pad.transform.position = cells.center;
                var circuit = Circuit(cells.center, breakerLamps);
                if (amber != null)
                {
                    // Eight lights round the rim (corners and mid-sides), half a cell in from the edge, lit in turn.
                    float h = cells.width / 2f - 0.4f;
                    var rim = new[] { new Vector2(-h, h), new(0f, h), new(h, h), new(h, 0f), new(h, -h), new(0f, -h), new(-h, -h), new(-h, 0f) };
                    for (int i = 0; i < rim.Length; i++)
                    {
                        var dot = MakeSprite(Child(pad, "Chase Light"), amber, -96, unlit);
                        dot.transform.localPosition = rim[i];
                        dot.gameObject.AddComponent<Glow>().Setup(dot, Glow.Pattern.Chase, 2.4f, i / (float)rim.Length, circuit);
                    }
                }
                if (windsock.Length > 0)
                {
                    var sock = Child(root, "Windsock");
                    // Just outside the pad's top corner nearer the fence, clear of the pad and its approach.
                    bool east = cells.center.x > MapCenter.x;
                    sock.transform.position = new Vector2(east ? cells.xMax + 0.5f : cells.xMin - 0.5f, cells.yMax - 0.5f);
                    var sockSprite = MakeSprite(Child(sock, "Sprite"), windsock[0], MarineSortingOrder + 1);
                    sock.AddComponent<Windsock>().Setup(sockSprite, windsock);
                }
            }

            BuildPropAmbient(root, fixtures, breakerLamps, unlit, smokeFrames, sparkFrames, random);

            // The transmitter mast (only up on the last night) blinks red at the top.
            var red = GlowSprite("beacon_red");
            var mast = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include).FirstOrDefault(t => t.name == "Transmitter Mast");
            if (mast != null && red != null)
            {
                var beacon = MakeSprite(Child(mast.gameObject, "Beacon"), red, -43, unlit);
                beacon.transform.localPosition = new Vector3(0.4f, 0.7f, 0f);
                beacon.gameObject.AddComponent<Glow>().Setup(beacon, Glow.Pattern.Blink, 1.4f, 0.2f, Circuit(mast.position, breakerLamps));
            }

            // Moths round each lamp's pool of light.
            var moth = GlowSprite("moth");
            if (moth != null)
            {
                foreach (var lamp in lamps)
                {
                    var swarm = Child(lamp.gameObject, "Moths");
                    var moths = new SpriteRenderer[3];
                    for (int i = 0; i < moths.Length; i++)
                    {
                        moths[i] = MakeSprite(Child(swarm, "Moth"), moth, SmokeOrder, unlit);
                    }
                    swarm.AddComponent<Moths>().Setup(lamp.GetComponent<Light2D>(), moths);
                }
            }
        }

        /// <summary>A roof's fans, beacons and chimneys, from its fixture (sprite pixels from <paramref name="origin"/>,
        /// the sprite's bottom-left corner). <paramref name="order"/> must be above the sprite they sit on (the generator
        /// and the props are drawn higher than the buildings).</summary>
        static void AddFixtures(GameObject host, string name, Vector2 origin, Fixture fixture, Floodlight circuit, Material unlit,
            Sprite[] smokeFrames, System.Random random, Flipbook.Drive fanDrive, bool generatorSmoke = false, int order = AmbientOrder)
        {
            if (fixture == null)
            {
                return;
            }
            for (int i = 0; i < fixture.fans.Count; i++)
            {
                var frames = AnimFrames($"fans/{name}_{i + 1}", false);
                if (frames.Length == 0)
                {
                    continue;
                }
                var (x, y, r) = (fixture.fans[i][0], fixture.fans[i][1], fixture.fans[i][2]);
                var fan = MakeSprite(Child(host, "Fan"), frames[0], order);
                fan.transform.position = PixelAt(origin, x, y);
                // Big fans spin a little slower than small ones, and not all at the same speed.
                float fps = Mathf.Lerp(18f, 10f, Mathf.InverseLerp(3f, 13f, r)) * (0.85f + 0.3f * (float)random.NextDouble());
                fan.gameObject.AddComponent<Flipbook>().Setup(fan, frames, fps, fanDrive, circuit, r >= HummingFan);
            }
            var red = GlowSprite("beacon_red");
            foreach (var at in fixture.beacons)
            {
                if (red == null)
                {
                    break;
                }
                var beacon = MakeSprite(Child(host, "Beacon"), red, order + 3, unlit);
                beacon.transform.position = PixelAt(origin, at[0], at[1]);
                beacon.gameObject.AddComponent<Glow>().Setup(beacon, Glow.Pattern.Blink, 1.2f + 0.6f * (float)random.NextDouble(), 0.18f, circuit);
            }
            if (smokeFrames.Length == 0)
            {
                return;
            }
            foreach (var at in fixture.smoke)
            {
                var smoke = Child(host, "Smoke");
                smoke.transform.position = PixelAt(origin, at[0], at[1]);
                smoke.AddComponent<Smoke>().Setup(smokeFrames, generatorSmoke ? Smoke.Kind.Generator : Smoke.Kind.Puffs,
                    generatorSmoke ? 1.2f : 0.5f + 0.4f * (float)random.NextDouble(), new Color(0.78f, 0.79f, 0.8f, 0.2f), SmokeOrder, null);
            }
        }
    }
}
