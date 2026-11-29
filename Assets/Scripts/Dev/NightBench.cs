using System.Collections;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using GraveyardShift.Aliens;
using GraveyardShift.Campaign;
using GraveyardShift.Marines;
using GraveyardShift.World;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace GraveyardShift.Dev
{
    /// <summary>
    /// A frame-rate benchmark of one night, played by the AI squad in real time. Desktop: run a player with
    /// <c>-bench -benchnight 10 -benchweather Storm -benchsecs 180 -benchalienshadows 1 -benchout bench.csv -benchshots dir</c>.
    /// Web: open the page with <c>?bench=1&amp;night=10&amp;weather=Storm&amp;secs=180</c> (results go to the console).
    /// Every second it logs the frames drawn, the slowest frame, the aliens alive and the shadow casters and blob shadows
    /// in use; at the end, the average frame rate and the 1% lows per crowd size. Alien blob shadows can be left out with
    /// <c>-benchalienshadows 0</c> (<c>alienshadows=0</c> on the web), and the colony dressing (fans, glows, smoke, prop
    /// looks, cables) with <c>-benchdressing 0</c> (<c>dressing=0</c>), to compare.
    /// </summary>
    public class NightBench : MonoBehaviour
    {
        const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;

        int _night = 10, _secs = 180, _alienShadows = -1, _dressing = 1;
        NightWeather.Kind _weather = NightWeather.Kind.Clear;
        string _out, _shots;
        bool _web;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void StartIfAsked()
        {
            if (FindAnyObjectByType<NightBench>() != null)
            {
                return;
            }
            bool desktop = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-bench") >= 0;
            bool web = Application.platform == RuntimePlatform.WebGLPlayer && Query("bench") == "1";
            if (!desktop && !web)
            {
                return;
            }
            var go = new GameObject("Night Bench");
            DontDestroyOnLoad(go);
            var bench = go.AddComponent<NightBench>();
            bench._web = web;
            bench._night = int.Parse(web ? Query("night") ?? "10" : SimOptions.Arg("-benchnight", "10"));
            bench._secs = int.Parse(web ? Query("secs") ?? "180" : SimOptions.Arg("-benchsecs", "180"));
            bench._weather = (NightWeather.Kind)System.Enum.Parse(typeof(NightWeather.Kind), web ? Query("weather") ?? "Clear" : SimOptions.Arg("-benchweather", "Clear"));
            bench._alienShadows = int.Parse(web ? Query("alienshadows") ?? "-1" : SimOptions.Arg("-benchalienshadows", "-1"));
            bench._dressing = int.Parse(web ? Query("dressing") ?? "1" : SimOptions.Arg("-benchdressing", "1"));
            bench._out = web ? null : SimOptions.Arg("-benchout", "bench.csv");
            bench._shots = web ? null : SimOptions.Arg("-benchshots", "");
        }

        static string Query(string key)
        {
            string url = Application.absoluteURL;
            int q = url.IndexOf('?');
            if (q < 0)
            {
                return null;
            }
            foreach (var part in url.Substring(q + 1).Split('&'))
            {
                var kv = part.Split('=');
                if (kv.Length == 2 && kv[0] == key)
                {
                    return kv[1];
                }
            }
            return null;
        }

        static ShiftDirector Director => FindAnyObjectByType<ShiftDirector>();

        IEnumerator Start()
        {
            // Nobody is there to read the first-time tours.
            GraveyardShift.Campaign.Tours.Suppressed = true;
            Application.runInBackground = true;
            // The title screen has no campaign yet; the bench makes its own.
            while (Director == null || Shelter.Instance == null || Generator.Instance == null)
            {
                yield return null;
            }
            var director = Director;
            var settings = (CampaignSettings)typeof(ShiftDirector).GetField("_settings", Private).GetValue(director);
            var state = CampaignState.NewGame(settings, BuildingUpgrades.ShelterBase, BuildingUpgrades.GeneratorBase, 1);
            state.night = _night;
            state.weather = (int)_weather;
            state.weatherNight = _night;
            // The scene again with this state, as the campaign sim does.
            var old = director;
            typeof(ShiftDirector).GetMethod("Reload", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, new object[] { state });
            float waited = 0f;
            while ((Director == old || Director == null) && waited < 30f)
            {
                waited += Time.unscaledDeltaTime;
                yield return null;
            }
            for (int i = 0; i < 60; i++)
            {
                yield return null;
            }
            director = Director;
            state = CampaignState.Current;
            state.weather = (int)_weather;
            state.weatherNight = _night;

            AlienShadow.DevOff = _alienShadows == 0;
            if (_dressing == 0)
            {
                // The colony dressing hidden (fans, glows, smoke, props' looks, cables), to see what it costs.
                // The props still block, so the night plays the same.
                foreach (var path in new[] { "Ambient", "Map/Colony Props", "Map/Overhead Cables" })
                {
                    var found = GameObject.Find(path);
                    if (found != null && found.GetComponent<UnityEngine.Tilemaps.Tilemap>() == null)
                    {
                        found.SetActive(false);
                    }
                }
            }

            if (!_web)
            {
                // Uncapped, to see the headroom (a 120 Hz screen's vsync would cap everything at 120).
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = -1;
            }
            Squad.DevAutoPlay = true;
            // -simcunning / ?cunning=: tonight's alien cunning (AlienRouting), to compare what the routing costs.
            AlienRouting.CunningOverride = float.Parse((_web ? Query("cunning") : SimOptions.Arg("-simcunning", null)) ?? "-1", CultureInfo.InvariantCulture);
            typeof(ShiftDirector).GetMethod("StartNight", Private).Invoke(director, null);
            Time.timeScale = 1f;

            var log = new StringBuilder("second,frames,worstMs,aliens,casters,blobs\n");
            var lows = new System.Collections.Generic.List<float>[4];
            for (int i = 0; i < lows.Length; i++)
            {
                lows[i] = new System.Collections.Generic.List<float>();
            }
            int frames = 0;
            float worst = 0f, secondStart = Time.unscaledTime, start = Time.unscaledTime;
            int second = 0, shot = 0;
            var controller = NightController.Instance;
            while (Time.unscaledTime - start < _secs && controller != null && controller.Current != NightController.State.Lost)
            {
                if (Time.timeScale <= 0f)
                {
                    Time.timeScale = 1f;   // the night report or a hint pauses; keep going
                }
                yield return null;
                float dt = Time.unscaledDeltaTime;
                frames++;
                worst = Mathf.Max(worst, dt);
                int alive = AlienSpawner.TotalAlive;
                lows[alive < 30 ? 0 : alive < 80 ? 1 : alive < 150 ? 2 : 3].Add(dt);
                if (Time.unscaledTime - secondStart >= 1f)
                {
                    int casters = 0, blobs = 0;
                    foreach (var c in FindObjectsByType<ShadowCaster2D>(FindObjectsInactive.Exclude))
                    {
                        if (c.isActiveAndEnabled)
                        {
                            casters++;
                        }
                    }
                    foreach (var b in FindObjectsByType<AlienShadow>(FindObjectsInactive.Exclude))
                    {
                        var r = b.transform.Find(AlienShadow.ObjectName);
                        if (r != null && r.GetComponent<SpriteRenderer>().enabled)
                        {
                            blobs++;
                        }
                    }
                    string line = $"{second},{frames},{(worst * 1000f).ToString("0.0", CultureInfo.InvariantCulture)},{alive},{casters},{blobs}";
                    log.AppendLine(line);
                    if (_web)
                    {
                        Debug.Log("[NightBench] " + line);
                    }
                    frames = 0;
                    worst = 0f;
                    secondStart = Time.unscaledTime;
                    second++;
                    if (!string.IsNullOrEmpty(_shots) && second % 30 == 15)
                    {
                        Directory.CreateDirectory(_shots);
                        ScreenCapture.CaptureScreenshot(Path.Combine(_shots, $"{_weather}_n{_night}_{shot++:00}_{second}s_{alive}aliens.png"));
                    }
                }
            }

            var summary = new StringBuilder();
            string[] names = { "under 30 aliens", "30-79 aliens", "80-149 aliens", "150+ aliens" };
            for (int i = 0; i < lows.Length; i++)
            {
                var list = lows[i];
                if (list.Count == 0)
                {
                    continue;
                }
                list.Sort();
                float total = 0f;
                foreach (float f in list)
                {
                    total += f;
                }
                // The 1% low: the frame rate of the slowest 1% of frames.
                int n = Mathf.Max(1, list.Count / 100);
                float slow = 0f;
                for (int k = list.Count - n; k < list.Count; k++)
                {
                    slow += list[k];
                }
                summary.AppendLine($"# {names[i]}: {list.Count} frames, average {(list.Count / total).ToString("0.0", CultureInfo.InvariantCulture)} fps, 1% low {(n / slow).ToString("0.0", CultureInfo.InvariantCulture)} fps");
            }
            summary.AppendLine($"# night {_night}, {_weather}, alien shadows {(AlienShadow.DevOff ? "off" : "on")}, {Screen.width}x{Screen.height}, {SystemInfo.graphicsDeviceName}");
            summary.AppendLine($"# cunning {(AlienRouting.Instance != null ? AlienRouting.Instance.Cunning : 0f).ToString("0.00", CultureInfo.InvariantCulture)}, plans {string.Join(" ", AlienRouting.PlansTonight)}");
            if (_web)
            {
                Debug.Log("[NightBench] done\n" + summary);
            }
            else
            {
                File.WriteAllText(_out, log.ToString() + summary);
            }
            AlienShadow.DevOff = false;
            if (!_web)
            {
                Application.Quit();
            }
        }
    }
}
