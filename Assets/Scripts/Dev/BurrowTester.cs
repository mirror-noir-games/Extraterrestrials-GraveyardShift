using System.Reflection;
using GraveyardShift.Aliens;
using GraveyardShift.Campaign;
using GraveyardShift.Combat;
using GraveyardShift.Marines;
using GraveyardShift.World;
using UnityEngine;

namespace GraveyardShift.Dev
{
    /// <summary>
    /// Dev_Burrows: an on-screen panel (mouse) over the sandbox night scene for trying burrows. Start a night, spawn a
    /// Crawler that digs right away near your marine, open a burrow somewhere, set off a blast where you aim (like a
    /// grenade), fill them all, change the limits and the digger chance, keep the squad alive, and speed time up.
    /// </summary>
    public class BurrowTester : MonoBehaviour
    {
        bool _panelOpen = true;
        bool _invulnerable = true;
        float _speed = 1f;
        int _night = 5;

        void Update()
        {
            if (_invulnerable)
            {
                foreach (var marine in Marine.Alive)
                {
                    if (marine.Health.Current < marine.Health.Max)
                    {
                        marine.Health.SetCurrent(marine.Health.Max);
                    }
                }
            }
            var night = NightController.Instance;
            if (night != null && night.Current == NightController.State.Playing && !GraveyardShift.UI.OrderMenu.IsOpen && !Mathf.Approximately(Time.timeScale, _speed))
            {
                Time.timeScale = _speed;
            }
        }

        void OnGUI()
        {
            // Scale the panel with the window so it stays readable from 720p to 4K.
            float scale = Mathf.Max(1f, Screen.height / 540f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            GUILayout.BeginArea(new Rect(8f, 120f, 270f, _panelOpen ? 400f : 40f), GUI.skin.box);
            if (GUILayout.Button(_panelOpen ? "Burrow test  [hide]" : "Burrow test  [show]"))
            {
                _panelOpen = !_panelOpen;
            }
            if (_panelOpen)
            {
                DrawPanel();
            }
            GUILayout.EndArea();
        }

        void DrawPanel()
        {
            var burrows = BurrowManager.Instance;
            var night = NightController.Instance;
            if (burrows == null || night == null)
            {
                GUILayout.Label("No burrow manager in this scene.");
                return;
            }
            bool inNight = night.Current is NightController.State.Playing or NightController.State.Intro or NightController.State.Paused;
            GUILayout.Label($"{(inNight ? $"Night {night.NightNumber}, {night.ClockText}" : "Day shift")}\n"
                + $"Burrows open {burrows.OpenCount} / {burrows.MaxOpen}, new tonight {burrows.OpenedTonight} / {burrows.PerNight}");

            if (!inNight)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label($"Night {_night}", GUILayout.Width(70f));
                _night = Mathf.RoundToInt(GUILayout.HorizontalSlider(_night, 1f, 10f));
                GUILayout.EndHorizontal();
                if (GUILayout.Button($"Start night {_night}"))
                {
                    StartNight(_night);
                }
            }

            GUI.enabled = inNight;
            if (GUILayout.Button("Spawn a digging Crawler near me"))
            {
                SpawnDigger();
            }
            if (GUILayout.Button("Open a burrow somewhere"))
            {
                burrows.OpenSomewhere(out _);
            }
            if (GUILayout.Button("Blast where I aim (like a grenade)"))
            {
                var player = FindAnyObjectByType<PlayerMarineInput>();
                if (player != null && ProjectilePool.Instance != null)
                {
                    ProjectilePool.Instance.ExplodeAt(player.AimPoint, 40f, 1.6f);
                }
            }
            if (GUILayout.Button("Blow up the generator") && Generator.Instance != null)
            {
                Generator.Instance.Health.TakeDamage(Generator.Instance.Health.Current + 1f);
            }
            GUI.enabled = true;
            if (GUILayout.Button("Fill all burrows"))
            {
                burrows.FillAll();
            }

            GUILayout.Label($"Max open {burrows.MaxOpen}, new per night {burrows.PerNight}, digger chance {burrows.DiggerChance:0.00}");
            int maxOpen = Mathf.RoundToInt(GUILayout.HorizontalSlider(burrows.MaxOpen, 1f, 10f));
            int perNight = Mathf.RoundToInt(GUILayout.HorizontalSlider(burrows.PerNight, 1f, 10f));
            float chance = GUILayout.HorizontalSlider(burrows.DiggerChance, 0f, 1f);
            if (maxOpen != burrows.MaxOpen || perNight != burrows.PerNight || !Mathf.Approximately(chance, burrows.DiggerChance))
            {
                burrows.SetLimits(maxOpen, perNight, chance);
            }

            _invulnerable = GUILayout.Toggle(_invulnerable, "Squad can't die");
            GUILayout.BeginHorizontal();
            GUILayout.Label($"Speed {_speed:0}x", GUILayout.Width(70f));
            foreach (float speed in new[] { 1f, 2f, 4f })
            {
                if (GUILayout.Button($"{speed:0}x"))
                {
                    _speed = speed;
                }
            }
            GUILayout.EndHorizontal();
        }

        /// <summary>Starts a night straight from the day shift (no dusk), at the chosen night number.</summary>
        static void StartNight(int number)
        {
            var state = CampaignState.Current;
            var director = FindAnyObjectByType<ShiftDirector>();
            if (state == null || director == null)
            {
                return;
            }
            state.night = number;
            director.GetType().GetMethod("StartNight", BindingFlags.NonPublic | BindingFlags.Instance)?.Invoke(director, null);
        }

        /// <summary>A Crawler 4-6 cells from your marine, on open floor, that digs at the first clear spot.</summary>
        static void SpawnDigger()
        {
            var player = FindAnyObjectByType<PlayerMarineInput>();
            var grid = ColonyGrid.Instance;
            if (player == null || player.Marine == null || grid == null)
            {
                return;
            }
            foreach (var spawner in FindObjectsByType<AlienSpawner>(FindObjectsInactive.Exclude))
            {
                if (spawner.Prefab == null || spawner.Prefab.name != "Crawler")
                {
                    continue;
                }
                for (int attempt = 0; attempt < 30; attempt++)
                {
                    var at = player.Marine.Position + Random.insideUnitCircle.normalized * Random.Range(4f, 6f);
                    if (grid.IsWalkable(grid.WorldToCell(at)))
                    {
                        spawner.SpawnAt(at).ForceDigger();
                        return;
                    }
                }
            }
        }
    }
}
