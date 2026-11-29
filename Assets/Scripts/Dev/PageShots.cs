using System.Collections;
using System.IO;
using System.Reflection;
using GraveyardShift.Aliens;
using GraveyardShift.Campaign;
using GraveyardShift.Marines;
using GraveyardShift.World;
using UnityEngine;

namespace GraveyardShift.Dev
{
    /// <summary>
    /// Screenshots for the itch.io page, taken by a desktop player started with
    /// <c>-pageshots dir -pagenight 7 -pageweather Clear -pagesecs 200 -pagedawn 1</c> (best at 1920×1080 windowed):
    /// the title, the day shift, then one night played by the AI squad (as the balance sim plays it) with the camera
    /// on the marine who has the most aliens around, a shot every 20 s, and with -pagedawn 1 a jump to dawn at the end
    /// for the mop-up countdown. Nobody is controlled, so the squad cards show no YOU. Files: dir/n7_Clear_*.png.
    /// </summary>
    public class PageShots : MonoBehaviour
    {
        const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
        const float FollowRadius = 9f, SwitchEvery = 4f;

        string _dir;
        int _night;
        float _secs;
        bool _dawn;
        NightWeather.Kind _weather;
        Marine _followed;
        float _switchAt;
        Vector3 _velocity;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void StartIfAsked()
        {
            string dir = SimOptions.Arg("-pageshots", "");
            if (dir.Length == 0 || FindAnyObjectByType<PageShots>() != null)
            {
                return;
            }
            var go = new GameObject("Page Shots");
            DontDestroyOnLoad(go);
            var shots = go.AddComponent<PageShots>();
            shots._dir = dir;
            shots._night = int.Parse(SimOptions.Arg("-pagenight", "7"));
            shots._secs = float.Parse(SimOptions.Arg("-pagesecs", "200"), System.Globalization.CultureInfo.InvariantCulture);
            shots._dawn = SimOptions.Arg("-pagedawn", "1") != "0";
            shots._weather = (NightWeather.Kind)System.Enum.Parse(typeof(NightWeather.Kind), SimOptions.Arg("-pageweather", "Clear"));
        }

        static ShiftDirector Director => FindAnyObjectByType<ShiftDirector>();

        string Name(string what) => Path.Combine(_dir, $"n{_night}_{_weather}_{what}.png");

        IEnumerator Shot(string what)
        {
            Directory.CreateDirectory(_dir);
            ScreenCapture.CaptureScreenshot(Name(what));
            yield return null;
            yield return null;
        }

        IEnumerator Start()
        {
            // Nobody is there to read the first-time tours.
            GraveyardShift.Campaign.Tours.Suppressed = true;
            Application.runInBackground = true;
            while (Director == null || Shelter.Instance == null || Generator.Instance == null)
            {
                yield return null;
            }
            // The title as it first shows.
            yield return new WaitForSecondsRealtime(8f);
            yield return Shot("00_title");

            // The day shift of the chosen night.
            var director = Director;
            var settings = (CampaignSettings)typeof(ShiftDirector).GetField("_settings", Private).GetValue(director);
            var state = CampaignState.NewGame(settings, BuildingUpgrades.ShelterBase, BuildingUpgrades.GeneratorBase, 1);
            state.night = _night;
            state.weather = (int)_weather;
            state.weatherNight = _night;
            state.flares = 6;
            var old = director;
            typeof(ShiftDirector).GetMethod("Reload", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, new object[] { state });
            while (Director == old || Director == null)
            {
                yield return null;
            }
            yield return new WaitForSecondsRealtime(5f);
            yield return Shot("01_day");
            director = Director;
            state = CampaignState.Current;
            state.weather = (int)_weather;
            state.weatherNight = _night;

            // The night, played by the AI squad.
            Squad.DevAutoPlay = true;
            typeof(ShiftDirector).GetMethod("StartNight", Private).Invoke(director, null);
            var night = NightController.Instance;
            float start = Time.unscaledTime, nextShot = start + 30f;
            int shot = 2;
            bool dawnDone = false;
            while (night != null && night.Current != NightController.State.Lost && night.Current != NightController.State.Won)
            {
                if (Time.timeScale <= 0f)
                {
                    Time.timeScale = 1f;
                }
                Follow();
                float t = Time.unscaledTime - start;
                if (_dawn && !dawnDone && t >= _secs && !night.DawnReached)
                {
                    // To dawn, for the countdown.
                    var f = typeof(NightController).GetField("_elapsed", Private);
                    var shift = (float)typeof(NightController).GetField("_shiftSeconds", Private).GetValue(night);
                    f.SetValue(night, shift);
                    dawnDone = true;
                    nextShot = Time.unscaledTime + 3f;
                }
                if (Time.unscaledTime >= nextShot)
                {
                    yield return Shot($"{shot++:00}_{(night.DawnReached ? "dawn" : $"{Mathf.RoundToInt(t)}s")}_{AlienSpawner.TotalAlive}aliens");
                    nextShot = Time.unscaledTime + 20f;
                    if (dawnDone)
                    {
                        break;
                    }
                }
                if (!_dawn && t >= _secs)
                {
                    break;
                }
                yield return null;
            }
            Application.Quit();
        }

        /// <summary>The camera on the living marine with the most aliens within reach, switching at most every few seconds.</summary>
        void Follow()
        {
            var camera = Camera.main;
            var squad = FindAnyObjectByType<Squad>();
            if (camera == null || squad == null)
            {
                return;
            }
            if (_followed == null || _followed.Health.IsDead || Time.unscaledTime >= _switchAt)
            {
                _switchAt = Time.unscaledTime + SwitchEvery;
                int best = -1;
                foreach (var marine in squad.Members)
                {
                    int near = marine.Health.IsDead ? -1 : Alien.CountNear(marine.Position, FollowRadius);
                    if (near > best)
                    {
                        best = near;
                        _followed = marine;
                    }
                }
            }
            if (_followed == null)
            {
                return;
            }
            Vector2 target = _followed.Position;
            var grid = ColonyGrid.Instance;
            if (grid != null)
            {
                Rect map = grid.WorldRect;
                float halfHeight = camera.orthographicSize, halfWidth = halfHeight * camera.aspect;
                target.x = Mathf.Clamp(target.x, map.xMin + halfWidth, map.xMax - halfWidth);
                target.y = Mathf.Clamp(target.y, map.yMin + halfHeight, map.yMax - halfHeight);
            }
            var p = camera.transform.position;
            camera.transform.position = Vector3.SmoothDamp(p, new Vector3(target.x, target.y, p.z), ref _velocity, 0.6f, Mathf.Infinity, Time.unscaledDeltaTime);
        }
    }
}
