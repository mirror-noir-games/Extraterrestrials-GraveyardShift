using System;
using System.Collections.Generic;
using GraveyardShift.Aliens;
using GraveyardShift.Combat;
using GraveyardShift.Marines;
using GraveyardShift.Sound;
using GraveyardShift.UI;
using GraveyardShift.World;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace GraveyardShift.Campaign
{
    /// <summary>
    /// Runs the campaign around the night shifts: title screen, day shift (shop, turrets, posts), starting the night,
    /// the morning report and game over. The scene is reloaded after every night, so each one starts clean;
    /// the campaign itself lives in CampaignState.
    /// </summary>
    public partial class ShiftDirector : MonoBehaviour
    {
        [SerializeField] CampaignSettings _settings;
        [SerializeField] NightController _night;
        [SerializeField] Squad _squad;
        [SerializeField] AlienSpawner[] _spawners;
        [SerializeField] BuildSpot[] _buildSpots;
        [SerializeField] Turret _turretPrefab;
        [SerializeField] Camera _camera;
        [SerializeField] PixelPerfectCamera _pixelPerfect;
        [SerializeField] Light2D _globalLight;
        [SerializeField] MenuPanel _menu;
        [SerializeField] DayScreen _day;
        [SerializeField] GameObject _nightHud;
        [SerializeField] NightWeather _weather;
        [Header("Front end art (Assets/Art/UI)")]
        [SerializeField] Sprite _titleArt;
        [SerializeField] Sprite _panelArt;
        [SerializeField] Sprite _dayFrameArt;
        [SerializeField] Sprite _dayPanelArt;
        [SerializeField] Sprite _backdropArt;
        [Tooltip("Small icons for the shelter (green cross) and generator (bolt) repair rows on the day shift.")]
        [SerializeField] Sprite _shelterIcon;
        [SerializeField] Sprite _powerIcon;
        [SerializeField] Sprite _buttonArt;
        [Tooltip("Dev sandbox: own save slot, no title, lots of money, every weapon, and dev rows in the day shift.")]
        [SerializeField] bool _devSandbox;

        static readonly Color NightLight = NightSky.NightLight;
        static readonly Color DayLight = new(1f, 0.96f, 0.88f);
        static readonly Color DuskLight = new(1f, 0.62f, 0.45f);
        static readonly Color DawnLight = NightSky.DawnLight;
        // The day map is a little dark so the spotlight on the selected row's target stands out.
        // The night's light comes from tonight's moon (NightSky, CampaignSettings Moon) since 2026-11-11; it was a flat
        // 0.28, then 0.15 (2026-11-09), then 0.11 (2026-11-10).
        const float DayIntensity = NightSky.DayIntensity;

        NightSky _sky;
        /// <summary>Drives the night's light from the moon (made on first use).</summary>
        NightSky Sky => _sky != null ? _sky : _sky = NightSky.Create(_globalLight);

        /// <summary>The light at sunset tonight, from the moon and the weather.</summary>
        float TonightStartLight => State != null ? NightSky.StartLight(_settings, State.night, (NightWeather.Kind)State.weather) : _settings.darkLight;

        // ---------- Shift changes ----------

        /// <summary>Enter / (A) skips a transition (Esc / Start pauses it instead).</summary>
        /// <summary>Enter / (A) from either player (local co-op).</summary>
        /// <summary>Enter / (A) to skip a transition, but not a press meant for the pause menu (or the one that closed it).</summary>
        bool SkipPressed => GameInput.AnyConfirmPressed && _pause == null && Time.frameCount - _pauseClosedFrame > 1;
        int _pauseClosedFrame = -10;

        /// <summary>
        /// The day shift ends: the clock fast-forwards to tonight's sunset (from 4 h 30 before it), slowing as it gets there, while the
        /// light goes from day through an orange dusk to the blue night and the map grows from its box on the day
        /// screen until it fills the screen. A short fade to black hides the cut from the map overview to the
        /// marine, then the night begins. Enter / (A) skips.
        /// </summary>
        System.Collections.IEnumerator Dusk()
        {
            _dusk = true;
            _transitions++;
            Radio.Say("d_start", null, 0f, true);
            _day.Hide();
            _mapView?.Hide();
            var overlay = ShiftOverlay.Create();
            overlay.SetCaption("SUNSET");
            int sunset = _settings.SunsetMinutes(State.night);
            // From the day screen's framing (the map in its box, lower left) to the whole map filling the screen.
            Vector3 fromPosition = _camera.transform.position;
            float fromSize = _camera.orthographicSize;
            var (toPosition, toSize) = FullMapView();
            const float duration = 4f;
            for (float t = 0f; t < duration; t += Time.deltaTime)
            {
                if (t > 0.25f && SkipPressed)
                {
                    break;
                }
                float k = 1f - Mathf.Pow(1f - t / duration, 3f);   // fast at first, slowing toward sunset
                float grow = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / (duration * 0.8f)));
                _camera.transform.position = Vector3.Lerp(fromPosition, toPosition, grow);
                _camera.orthographicSize = Mathf.Lerp(fromSize, toSize, grow);
                overlay.SetClock(Mathf.RoundToInt(Mathf.Lerp(sunset - 270, sunset, k)));
                _globalLight.intensity = Mathf.Lerp(DayIntensity, TonightStartLight, k);
                _globalLight.color = k < 0.5f ? Color.Lerp(DayLight, DuskLight, k * 2f) : Color.Lerp(DuskLight, NightLight, (k - 0.5f) * 2f);
                yield return null;
            }
            overlay.SetClock(sunset);
            yield return Fade(overlay, 0f, 1f, 0.3f);
            StartNight();
            overlay.SetCaption("NIGHT SHIFT");
            yield return new WaitForSeconds(0.15f);
            for (float t = 0f; t < 0.6f; t += Time.deltaTime)
            {
                overlay.SetFade(1f - t / 0.6f);
                overlay.SetTextAlpha(1f - t / 0.6f);
                yield return null;
            }
            Destroy(overlay.gameObject);
            _transitions--;
        }

        /// <summary>
        /// Dawn breaks at tonight's sunrise. The clock runs on 1 h 30 while the light warms through an orange dawn to day and the
        /// aliens still out there fade away as they retreat; then the morning report. Enter / (A) skips.
        /// </summary>
        System.Collections.IEnumerator Dawn()
        {
            _transitions++;
            var overlay = ShiftOverlay.Create();
            overlay.SetCaption("DAWN");
            int sunrise = _settings.SunriseMinutes(State.night);
            // The camera lets go of the marine and pulls back until the whole map fills the screen; the next day
            // opens from there (DayIntro). The HUD steps aside for it.
            _nightHud.SetActive(false);
            _pixelPerfect.enabled = false;
            var follow = _camera.GetComponent<CameraFollow>();
            if (follow != null)
            {
                follow.enabled = false;
            }
            Vector3 fromPosition = _camera.transform.position;
            float fromSize = _camera.orthographicSize;
            var (toPosition, toSize) = FullMapView();
            var aliens = FindObjectsByType<Alien>(FindObjectsInactive.Exclude);
            // From the light the mop-up left (already lightening toward the dawn).
            float nightLight = Sky.Ambient;
            Color nightColour = _globalLight.color;
            const float duration = 4f;
            for (float t = 0f; t < duration; t += Time.deltaTime)
            {
                if (t > 0.25f && SkipPressed)
                {
                    break;
                }
                float k = t / duration;
                float pull = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / (duration * 0.8f)));
                _camera.transform.position = Vector3.Lerp(fromPosition, toPosition, pull);
                _camera.orthographicSize = Mathf.Lerp(fromSize, toSize, pull);
                overlay.SetClock(Mathf.RoundToInt(Mathf.Lerp(sunrise, sunrise + 90, k)));
                _globalLight.intensity = Mathf.Lerp(nightLight, DayIntensity, k);
                _globalLight.color = k < 0.5f ? Color.Lerp(nightColour, DawnLight, k * 2f) : Color.Lerp(DawnLight, DayLight, (k - 0.5f) * 2f);
                foreach (var alien in aliens)
                {
                    if (alien != null && alien.isActiveAndEnabled)
                    {
                        foreach (var sprite in alien.GetComponentsInChildren<SpriteRenderer>())
                        {
                            var c = sprite.color;
                            sprite.color = new Color(c.r, c.g, c.b, Mathf.Clamp01(1f - k * 1.6f));
                        }
                    }
                }
                yield return null;
            }
            foreach (var alien in aliens)
            {
                if (alien != null)
                {
                    alien.gameObject.SetActive(false);
                }
            }
            _camera.transform.position = toPosition;
            _camera.orthographicSize = toSize;
            Destroy(overlay.gameObject);
            _transitions--;
            FinishNight();
        }

        /// <summary>The camera position and size at which the whole map fills the screen (the width fits; a few
        /// cells at the top and bottom fall outside).</summary>
        (Vector3 position, float size) FullMapView()
        {
            var z = _camera.transform.position.z;
            if (ColonyGrid.Instance == null)
            {
                return (_camera.transform.position, _camera.orthographicSize);
            }
            var map = ColonyGrid.Instance.WorldRect;
            return (new Vector3(map.center.x, map.center.y, z), Mathf.Min(map.height / 2f, map.width / 2f / _camera.aspect));
        }

        /// <summary>
        /// The day after a night opens where dawn left off: the whole map fills the screen, then shrinks into its
        /// box on the day screen while the day panels fade in. Not skippable: Enter would also press the selected row,
        /// so the panels take no input until it's done (1.4 seconds).
        /// </summary>
        System.Collections.IEnumerator DayIntro()
        {
            var group = _day.GetComponent<CanvasGroup>();
            if (group == null)
            {
                group = _day.gameObject.AddComponent<CanvasGroup>();
            }
            Vector3 toPosition = _camera.transform.position;
            float toSize = _camera.orthographicSize;
            var (fromPosition, fromSize) = FullMapView();
            group.blocksRaycasts = false;
            group.interactable = false;
            _transitions++;
            if (!MustRest)
            {
                // A destroyed generator comes first: Colony control asks for it to be rebuilt.
                if (State == null || !State.generatorDown || !Radio.Say("d_generator_down", null, 0f, true))
                {
                    Radio.Say("d_morning", null, 0f, true);
                }
            }
            const float duration = 1.4f;
            for (float t = 0f; t < duration; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / duration);
                _camera.transform.position = Vector3.Lerp(fromPosition, toPosition, k);
                _camera.orthographicSize = Mathf.Lerp(fromSize, toSize, k);
                group.alpha = Mathf.Clamp01((t / duration - 0.45f) / 0.55f);
                yield return null;
            }
            _camera.transform.position = toPosition;
            _camera.orthographicSize = toSize;
            group.alpha = 1f;
            group.blocksRaycasts = true;
            group.interactable = true;
            _transitions--;
            MaybeDayTour();
        }

        static System.Collections.IEnumerator Fade(ShiftOverlay overlay, float from, float to, float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                overlay.SetFade(Mathf.Lerp(from, to, t / seconds));
                yield return null;
            }
            overlay.SetFade(to);
        }

        /// <summary>The day shift's pages; Dev only in the dev sandbox.</summary>
        enum DayPage { Colony, Squad, Armory, Dev }

        int DayPageCount => _devSandbox ? 4 : 3;

        readonly List<MarineRecord> _onShift = new();
        DayPage _page;
        float _shelterAtNightStart;

        static CampaignState State => CampaignState.Current;
        float ShelterMax => Shelter.Instance.Health.Max;
        float GeneratorMax => Generator.Instance.Health.Max;

        /// <summary>A new campaign at the difficulty just picked (or the current campaign's, for "New campaign" after a loss).</summary>
        CampaignState NewGame() => CampaignState.NewGame(_settings, BuildingUpgrades.ShelterBase, BuildingUpgrades.GeneratorBase, State != null ? State.difficulty : _pickedDifficulty);

        int _pickedDifficulty = 1;

        /// <summary>The campaign's level, from the co-op table while two players are in (it follows joins and leaves).</summary>
        CampaignSettings.Difficulty Difficulty => _settings.DifficultyFor(State != null ? State.difficulty : 1, Coop);

        static bool Coop => CoopPlayers.IsCoop || AlienSpawner.SimulatedCoop;

        CampaignState NewDevGame()
        {
            var state = NewGame();
            state.money = 100000;
            state.ammo = 100000;
            foreach (var weapon in _settings.armory)
            {
                state.weapons.Add(new WeaponProgress { id = weapon.id, owned = true });
            }
            return state;
        }

        int Kills
        {
            get
            {
                int kills = 0;
                foreach (var spawner in _spawners)
                {
                    kills += spawner.Kills;
                }
                return kills + (AbductionManager.Instance != null ? AbductionManager.Instance.Kills : 0);
            }
        }

        void OnDestroy()
        {
            CoopPlayers.Changed -= OnCoopChanged;
            NightPlan.Current = null;
            NightWeather.Thunder -= OnThunder;
        }

        void Start()
        {
            _night.StateChanged += OnNightStateChanged;
            CoopPlayers.Changed += OnCoopChanged;
            if (_devSandbox)
            {
                CampaignState.SaveSlot = "Dev";
            }
            if (State == null && _devSandbox)
            {
                Begin(CampaignState.LoadSave() ?? NewDevGame());
            }
            else if (State == null)
            {
                // The studio card once per launch (black until the title comes up), then the title.
                StudioCard.PlayAtLaunch(() => SkipPressed, ShowTitle);
            }
            else
            {
                // Back from a night (the scene reloads after each one): the story's beats first, if any.
                ApplyStateToWorld();
                PlayStoryQueue(() =>
                {
                    EnterDay();
                    StartCoroutine(DayIntro());
                });
            }
        }

        // ---------- Title, day ----------

        /// <summary>The story intro before night 1 (draft text, see docs/DESIGN.md).</summary>
        string[] IntroLines => new[]
        {
            "Frontier colony Tessaly-9. Thirty colonists, one ridge of ore.",
            "Six weeks ago the deep drill broke into something under the ridge.",
            "They only come out in the dark. At first light they go back underground.",
            "And the days are getting shorter; every night is a little longer than the last.",
            $"The evacuation ship is {NumberWord(_settings.nights)} days out.",
            "Until it lands, three marines hold the night shift.",
            "Keep the lights on. Keep the shelter standing. Make it to the ship.",
        };

        /// <summary>A number in words up to twenty ("ten"), digits beyond.</summary>
        static string NumberWord(int n)
        {
            string[] words = { "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven",
                "twelve", "thirteen", "fourteen", "fifteen", "sixteen", "seventeen", "eighteen", "nineteen", "twenty" };
            return n >= 0 && n < words.Length ? words[n] : n.ToString();
        }

        /// <summary>"1 alien", "3 aliens".</summary>
        static string Count(int n, string noun) => $"{n} {noun}{(n == 1 ? "" : "s")}";

        FrontEnd _front;

        void ShowTitle()
        {
            OnDayShift = false;
            MusicPlayer.Moment = MusicPlayer.Special.Title;
            SetDayView(true);
            MapView.Hide(); // the title covers the map; no frame or tags behind it
            if (_front == null)
            {
                _front = FrontEnd.Create(new FrontEnd.Art { title = _titleArt, panel = _panelArt, button = _buttonArt, detailedPanel = _dayPanelArt }, _night.Input);
                _front.Nights = _settings.nights;
                SetFatigueNumbers(_front);
            }
            var options = new List<(string, Action)>();
            var saved = CampaignState.LoadSave();
            if (saved != null)
            {
                // A save made as the campaign was won (the quit came during the ending): back to the ending.
                bool won = saved.night > _settings.nights && !saved.endless;
                options.Add((won ? "Continue (evacuation)" : $"Continue (day {saved.night})",
                    () => CloseFrontEnd(() => { if (won) ResumeEnding(saved); else Begin(saved); })));
            }
            options.Add(("New campaign", StartNewCampaign));
            if (CampaignState.CampaignWon)
            {
                options.Add((CampaignState.EndlessBest > 0 ? $"Endless shift (best {CampaignState.EndlessBest})" : "Endless shift", StartEndless));
            }
            options.Add(("High scores", ShowHighScoreList));
            options.Add(("How to play", () => _front.ShowHowToPlay("Back", ShowTitle)));
            options.Add(("Settings", () => _front.ShowSettings(ShowTitle, false)));
            options.Add(("Credits", () => _front.ShowCredits(ShowTitle)));
#if !UNITY_WEBGL
            options.Add(("Quit", Application.Quit));
#endif
            _front.ShowTitle($"Hold the colony for {_settings.nights} nights until the evacuation ship arrives. Work the night shift, defend the shelter, keep your squad alive.", options);
        }

        /// <summary>The high score lists, opened on the list of the last entry made.</summary>
        void ShowHighScoreList()
        {
            var names = new List<string>();
            foreach (var level in _settings.difficulties)
            {
                names.Add(level.name);
            }
            var (mode, difficulty, coop) = HighScores.LastList;
            _front.ShowHighScores(mode, difficulty, coop, names, ShowTitle);
        }

        /// <summary>
        /// The run has ended (lost, or the campaign won): its score line by line, and initials if it makes its high
        /// score list, then <paramref name="then"/>. On a front end already showing (the ending) it uses that one,
        /// otherwise it opens its own over the game. The AI squad (balance sim, screenshots) records it as "SIM" with no
        /// screen, so headless runs never wait.
        /// </summary>
        void RecordRun(bool won, int extraKills, string subtitle, FrontEnd existing, Action then)
        {
            var s = State;
            if (s == null)
            {
                then();
                return;
            }
            var entry = s.ToHighScore(_settings, won, extraKills, out var lines);
            if (Squad.DevAutoPlay)
            {
                entry.initials = "SIM";
                HighScores.Submit(entry);
                then();
                return;
            }
            int rank = HighScores.RankFor(entry);
            string listName = $"{(entry.mode == HighScores.Endless ? "Endless" : "Campaign")}, {Difficulty.name}, {(entry.coop ? "Co-op" : "Solo")}";
            var front = existing != null ? existing
                : FrontEnd.Create(new FrontEnd.Art { title = _titleArt, panel = _panelArt, button = _buttonArt, detailedPanel = _dayPanelArt }, _night.Input);
            string title = s.endless ? "ENDLESS SHIFT SCORE" : "CAMPAIGN SCORE";
            front.ShowRunScore(title, subtitle, lines, entry.score, rank, listName, HighScores.LastInitials, existing == null, initials =>
            {
                if (existing == null)
                {
                    front.Close();
                }
                if (initials != null)
                {
                    entry.initials = initials;
                    HighScores.LastInitials = initials;
                    HighScores.Submit(entry);
                }
                then();
            });
        }

        /// <summary>
        /// A lost night: retry from the start of the day (the run goes on, but each retry costs points), or end the run:
        /// its score and initials, the save deleted, back to the title. <paramref name="killsTonight"/>: the lost night's
        /// kills, which count only if the run ends here.
        /// </summary>
        void ShowLoss(string title, string reason, int killsTonight)
        {
            var s = State;
            int penalty = _settings.scoring != null ? _settings.scoring.perRetry : 0;
            _menu.Show(title, $"{reason}\n{NightOf(s.night)}.{EndlessRecord()}",
                (penalty > 0 ? $"Retry from day {s.night} (-{penalty} points)" : $"Retry from day {s.night}", () =>
                {
                    var saved = CampaignState.LoadSave() ?? NewGame();
                    // The save is from this morning: carry over what tonight added to the run.
                    saved.retries = s.retries + 1;
                    saved.coop |= s.coop;
                    Reload(saved);
                }),
                ("End the run", () =>
                {
                    _menu.Hide();
                    RecordRun(false, killsTonight, $"{title[0]}{title.Substring(1).ToLowerInvariant()}: {reason}", null, () =>
                    {
                        CampaignState.DeleteSave();
                        Reload(null);
                    });
                }));
        }

        /// <summary>New campaign: the story intro, then How to play (skippable), then the first day.</summary>
        void StartNewCampaign()
        {
            var levels = new List<(string, string)>();
            foreach (var level in _settings.difficulties)
            {
                levels.Add((level.name, level.description));
            }
            _front.ShowDifficulty(levels, 1, picked =>
            {
                _pickedDifficulty = picked;
                _front.PlayIntro(IntroLines, () => PlayBeat(_front, "arrival", _ =>
                    _front.ShowHowToPlay("Start the first day", () => CloseFrontEnd(() => Begin(NewGame())))));
            }, ShowTitle);
        }

        /// <summary>
        /// The endless shift from the title (after a won campaign): a fresh squad and colony at the last night's
        /// strength with extra money to arm up, then night after night until it falls.
        /// </summary>
        void StartEndless()
        {
            var levels = new List<(string, string)>();
            foreach (var level in _settings.difficulties)
            {
                levels.Add((level.name, level.description));
            }
            _front.ShowDifficulty(levels, 1, picked =>
            {
                _pickedDifficulty = picked;
                var state = NewGame();
                state.endless = true;
                state.night = _settings.nights;
                state.money += _settings.endlessStartMoney;
                state.endlessStartKills = state.totalKills;
                CloseFrontEnd(() => Begin(state));
            }, ShowTitle);
        }

        void CloseFrontEnd(Action then)
        {
            if (_front != null)
            {
                _front.Close();
                _front = null;
            }
            then();
        }

        void Begin(CampaignState state)
        {
            CampaignState.Current = state;
            _menu.Hide();
            ApplyStateToWorld();
            // Beats still waiting from the last night (the game was closed on the night report) play first.
            PlayStoryQueue(() =>
            {
                EnterDay();
                MaybeDayTour();
            });
        }

        void ApplyStateToWorld()
        {
            SpreadOutPosts();
            // The Level 2 upgrades first: they raise the health limits the saved health is set against.
            BuildingUpgrades.Apply(State, _settings);
            Shelter.Instance.Health.SetCurrent(State.shelterHealth);
            if (State.ammo < 0)
            {
                State.ammo = _settings.startAmmo;
            }
            // Saves from before the generator existed have no value for it (a destroyed one is marked down).
            if (State.generatorHealth <= 0f && !State.generatorDown)
            {
                State.generatorHealth = GeneratorMax;
            }
            Generator.Instance.Health.SetCurrent(State.generatorHealth);
            foreach (int spot in State.turrets)
            {
                if (spot >= 0 && spot < _buildSpots.Length)
                {
                    _buildSpots[spot].Build(_turretPrefab);
            GameAudio.PlayUi(GameAudio.Library?.turretBuild);
                }
            }
            BurrowManager.Instance?.Begin(State.night, SavedBurrows(), _settings.burrowFirstNight, _settings.burrowMaxOpen,
                _settings.burrowsPerNight, _settings.burrowDigSeconds, _settings.burrowDiggerChance);
            FenceBreaches.Instance?.Restore(State.breaches);
        }

        // ---------- Fence breaches ----------

        void SaveBreaches()
        {
            State.breaches.Clear();
            if (FenceBreaches.Instance != null)
            {
                State.breaches.AddRange(FenceBreaches.Instance.Open);
            }
        }

        /// <summary>Mends every open breach, at the mending price each.</summary>
        void MendBreaches()
        {
            var breaches = FenceBreaches.Instance;
            if (breaches == null)
            {
                return;
            }
            int cost = breaches.Open.Count * _settings.breachMendCost;
            if (cost <= 0 || State.money < cost)
            {
                return;
            }
            Spend(cost);
            foreach (int i in new List<int>(breaches.Open))
            {
                breaches.Mend(i);
            }
            SaveBreaches();
            Changed();
        }

        // ---------- Burrows ----------

        IEnumerable<Vector2Int> SavedBurrows()
        {
            for (int i = 0; i + 1 < State.burrows.Count; i += 2)
            {
                yield return new Vector2Int(State.burrows[i], State.burrows[i + 1]);
            }
        }

        /// <summary>Copies the open burrows into the campaign state.</summary>
        void SaveBurrows()
        {
            State.burrows.Clear();
            if (BurrowManager.Instance == null)
            {
                return;
            }
            foreach (var cell in BurrowManager.Instance.Cells)
            {
                State.burrows.Add(cell.x);
                State.burrows.Add(cell.y);
            }
        }

        /// <summary>"near the yard": the nearest turret spot, for naming a burrow.</summary>
        string PlaceNear(Vector2 position)
        {
            string best = "the colony";
            float bestDistance = float.MaxValue;
            foreach (var spot in _buildSpots)
            {
                float d = Vector2.Distance(spot.transform.position, position);
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = spot.DisplayName;
                }
            }
            return best;
        }

        void FillBurrow(Vector2Int cell)
        {
            if (State.money < _settings.burrowFillCost || BurrowManager.Instance == null || !BurrowManager.Instance.Fill(cell))
            {
                return;
            }
            Spend(_settings.burrowFillCost);
            GameAudio.PlayUi(GameAudio.Library?.burrowCollapse);
            SaveBurrows();
            Changed();
        }

        void EnterDay()
        {
            OnDayShift = true;
            MusicPlayer.Moment = MusicPlayer.Special.None;
            if (!_devSandbox && State.weatherNight != State.night)
            {
                State.weather = (int)RollWeather(State.night);
                State.weatherNight = State.night;
            }
            // Once a campaign: the nights with a power cut, and a few free flares before the first night the moon sets.
            if (!State.powerCutsRolled)
            {
                State.powerCutNights = _settings.RollPowerCuts();
                State.powerCutsRolled = true;
            }
            if (!State.freeFlaresSent && State.night >= _settings.freeFlaresNight)
            {
                State.freeFlaresSent = true;
                State.flares = Mathf.Min(_settings.flareMax, State.flares + _settings.freeFlares);
                State.lastReport = (State.lastReport ?? "") + $" Supply sent {_settings.freeFlares} flares for the dark nights ahead.";
            }
            State.Save();
            SetDayView(true);
            // Hard: the day shift has a clock; the night starts on its own when it runs out.
            _dayClock = _devSandbox ? 0f : Difficulty.dayClockSeconds;
            _dayHasClock = _dayClock > 0f;
            // Before the day's first radio line, so its subtitle already sits above the clock banner.
            MapView.SetClock(_dayClock, _dayHasClock);
            RefreshDay();
            Radio.Nights = _settings.nights;
            if (MustRest)
            {
                Radio.Say("d_exhausted", null, 0f, true);
            }
            else if (State.night == 1 && string.IsNullOrEmpty(State.lastReport))
            {
                Radio.Say("d_first", null, 0f, true);
            }
        }

        float _dayClock;
        /// <summary>This day shift has a clock (Hard): the map keeps room under it for the clock banner.</summary>
        bool _dayHasClock;
        bool _dusk;

        /// <summary>Transitions running (dusk, dawn, the day opening); the pause menu works during them too.</summary>
        int _transitions;
        /// <summary>The pause menu is open outside the night (day shift, a transition or the night's opening).</summary>
        bool _pausedOutsideNight;
        /// <summary>The story's beats are on screen: Esc / Start skips a line there (as on the title's intro), not pause.</summary>
        bool _storyPlaying;

        /// <summary>
        /// Esc / Start opens the pause menu on the day shift, during the transitions and the night's opening message;
        /// while the night is being played, the NightController handles it.
        /// </summary>
        bool CanPauseOutsideNight =>
            _pause == null && _front == null && !_menu.IsOpen && !_storyPlaying
            && _night.Current is not (NightController.State.Playing or NightController.State.Paused or NightController.State.Won or NightController.State.Lost)
            && (_day.IsOpen || _transitions > 0 || _night.Current == NightController.State.Intro);

        void Update()
        {
            // A second player in on a played night puts the run on the co-op high score lists, for good.
            if (State != null && !State.coop && CoopPlayers.IsCoop && _night.Current == NightController.State.Playing)
            {
                State.coop = true;
            }
            // A tour on screen takes the input (and the Esc / Start that closes it doesn't open the pause menu).
            if (TourOpen)
            {
                return;
            }
            if (CanPauseOutsideNight && GameInput.AnyPausePressed)
            {
                _pausedOutsideNight = true;
                Time.timeScale = 0f;
                ShowPauseMenu();
                return;
            }
            if (_pausedOutsideNight || !_day.IsOpen || _dusk)
            {
                return;
            }
            // Q / E (LB / RB on a gamepad) flip straight between the Colony, Squad and Armory pages.
            // Either player in local co-op.
            int tab = GameInput.AnyTabStep;
            if (tab != 0)
            {
                StepPage(tab);
            }
            _day.SetPlayers(CoopPlayers.IsCoop ? $"PLAYERS 2  ·  {CoopPlayers.LeaveHint}" : $"PLAYERS 1  ·  {CoopPlayers.JoinHint}", CoopPlayers.IsCoop);
            _day.SetBanner(Coop ? $"{Difficulty.name.ToUpperInvariant()}  ·  CO-OP" : Difficulty.name.ToUpperInvariant());
            if (_dayClock <= 0f)
            {
                MapView.SetClock(0f, _dayHasClock);
                return;
            }
            // Hard: the clock is the banner under the map.
            _dayClock -= Time.unscaledDeltaTime;
            MapView.SetClock(_dayClock, _dayHasClock);
            if (_dayClock <= 0f)
            {
                // Too exhausted to work: the squad rests instead (the START row is off).
                if (MustRest)
                {
                    RestNight();
                }
                else
                {
                    StartCoroutine(Dusk());
                }
            }
        }

        void SetDayView(bool day)
        {
            _pixelPerfect.enabled = !day;
            _globalLight.intensity = day ? DayIntensity : TonightStartLight;
            _globalLight.color = day ? DayLight : NightLight;
            if (day)
            {
                // The map view fits the camera so the whole colony sits in its frame, on any screen.
                MapView.Show(ColonyGrid.Instance.WorldRect);
            }
            else if (_mapView != null)
            {
                _mapView.Hide();
            }
            foreach (var spot in _buildSpots)
            {
                spot.ShowMarker(day);
            }
            foreach (var post in _squad.Posts)
            {
                post.ShowMarker(day);
            }
            _nightHud.SetActive(!day);
        }

        DayMapView _mapView;

        /// <summary>The frame, health tags and highlights over the day map, made on first use.</summary>
        DayMapView MapView
        {
            get
            {
                if (_mapView == null)
                {
                    _mapView = DayMapView.Create((RectTransform)_day.transform, _camera, _dayFrameArt != null ? _dayFrameArt : _panelArt, _backdropArt);
                    if (Shelter.Instance != null)
                    {
                        _mapView.AddTag("SHELTER", Shelter.Instance.transform, () => State != null ? State.shelterHealth / ShelterMax : 1f,
                            () => State != null && State.shelterReinforced ? "SHELTER II" : "SHELTER");
                    }
                    if (Generator.Instance != null)
                    {
                        _mapView.AddTag("GENERATOR", Generator.Instance.transform, () => State != null ? State.generatorHealth / GeneratorMax : 1f,
                            () => State != null && State.generatorDown ? "GENERATOR DOWN" : State != null && State.generatorShielded ? "GENERATOR II" : "GENERATOR");
                    }
                    _day.Focused += _mapView.SetFocus;
                    _day.DisabledPressed += OnDisabledPressed;
                }
                return _mapView;
            }
        }

        void RefreshDay()
        {
            var s = State;
            var pages = Array.FindAll((DayPage[])Enum.GetValues(typeof(DayPage)), p => (int)p < DayPageCount);
            string tabs = string.Join("   ", Array.ConvertAll(pages,
                p => p == _page ? $"<color=#f2a33a>{p.ToString().ToUpperInvariant()}</color>" : p.ToString().ToUpperInvariant()));
            var rows = new List<DayScreen.Row> { DayScreen.Row.Choice("", tabs, StepPage, "Colony, squad and armory.") };
            switch (_page)
            {
                case DayPage.Dev:
                    {
                        rows.Add(DayScreen.Row.Choice("DEV night", s.night.ToString(), d => { s.night = Wrap(s.night - 1 + d, _settings.nights) + 1; Changed(); }));
                        rows.Add(DayScreen.Row.Choice("DEV weather", NightWeather.Describe((NightWeather.Kind)s.weather), d => { s.weather = Wrap(s.weather + d, 4); Changed(); }));
                        rows.Add(DayScreen.Row.Buy("DEV money", "+$10000", true, () => { s.money += 10000; Changed(); }));
                        rows.Add(DayScreen.Row.Choice("DEV side task", SideTasks.DevForce < 0 ? "random" : SideTasks.Describe((SideTasks.Kind)SideTasks.DevForce),
                            d => { SideTasks.DevForce = Wrap(SideTasks.DevForce + 1 + d, Enum.GetValues(typeof(SideTasks.Kind)).Length + 1) - 1; Changed(); }));
                        // Each side task has two places (the power cut has one, at the generator).
                        rows.Add(DayScreen.Row.Choice("DEV task place", SideTasks.DevPlace < 0 ? "random" : $"place {SideTasks.DevPlace + 1}",
                            d => { SideTasks.DevPlace = Wrap(SideTasks.DevPlace + 1 + d, 3) - 1; Changed(); }));
                        rows.Add(DayScreen.Row.Buy("DEV wreck generator", "WRECK", !s.generatorDown, () =>
                        {
                            s.generatorDown = true;
                            s.generatorHealth = 0f;
                            Generator.Instance.Health.SetCurrent(0f);
                            Changed();
                        }));
                        // The story: set the quest step (or lose it), and play any beat.
                        rows.Add(DayScreen.Row.Choice("DEV quest step", !s.storyOn ? "no story" : s.questFailed ? "failed" : s.questStep >= Story.Complete ? "complete" : $"{s.questStep} {Story.Steps[s.questStep].name}",
                            d =>
                            {
                                s.storyOn = true;
                                int v = Wrap((s.questFailed ? 6 : s.questStep - 1) + d, 7);
                                s.questFailed = v == 6;
                                s.questStep = v == 6 ? s.questStep : v + 1;
                                SideTasks.DevQuestStep = Mathf.Clamp(s.questStep, 1, 5);
                                Changed();
                            }, "With DEV side task on \"the cold store\", tonight is this step whatever the night."));
                        rows.Add(DayScreen.Row.Choice("DEV story beat", Story.Order[_devBeat], d => { _devBeat = Wrap(_devBeat + d, Story.Order.Length); Changed(); }));
                        rows.Add(DayScreen.Row.Buy("DEV play beat", "PLAY", true, () =>
                        {
                            s.storyQueue.Add(Story.Order[_devBeat]);
                            _day.Hide();
                            PlayStoryQueue(() => { SetDayView(true); RefreshDay(); });
                        }));
                        rows.Add(DayScreen.Row.Choice("DEV fatigue", $"{s.fatigue:0}%", d => { s.fatigue = Wrap(Mathf.RoundToInt(s.fatigue / 50f) + d, 3) * 50f; Changed(); }));
                        rows.Add(DayScreen.Row.Buy("DEV reset sandbox", "RESET", true, () => Reload(NewDevGame())));
                        rows.Add(DayScreen.Row.Buy("DEV reset tours", Tours.Seen(Tours.Kind.Day) || Tours.Seen(Tours.Kind.Night) || Tours.Seen(Tours.Kind.CoopNight) ? "RESET" : "UNSEEN", true,
                            () => { Tours.Reset(); Changed(); }, "The day shift and night HUD tours show again (the day's on the next day shift)."));
                    }
                    break;

                case DayPage.Colony:
                {
                    rows.Add(DayScreen.Row.Section("REPAIRS"));
                    rows.Add(Repairs("Shelter", s.shelterHealth / ShelterMax, s.shelterHealth < ShelterMax, Repair, Shelter.Instance != null ? Shelter.Instance.transform : null, _shelterIcon));
                    rows.Add(s.generatorDown
                        ? Rebuild(Generator.Instance != null ? Generator.Instance.transform : null)
                        : Repairs("Generator", s.generatorHealth / GeneratorMax, s.generatorHealth < GeneratorMax, RepairGenerator, Generator.Instance != null ? Generator.Instance.transform : null, _powerIcon));
                    int repairAll = RepairAllCost();
                    rows.Add(repairAll > 0
                        ? DayScreen.Row.Buy("Repair all", $"${repairAll}", s.money >= repairAll, RepairAll, "The shelter and the generator back to full health.")
                        : DayScreen.Row.Info("Repair all", "ALL OK", "Nothing is damaged."));
                    rows.Add(DayScreen.Row.Section("UPGRADES"));
                    rows.Add(Upgrade("Reinforced shelter", s.shelterReinforced, _settings.shelterUpgradeCost, BuyShelterUpgrade,
                        $"+{_settings.shelterUpgradeHealth:0} health, and steel plating takes {Mathf.RoundToInt((1f - _settings.shelterPlating) * 100f)}% off every hit, so fewer colonists are lost.",
                        Shelter.Instance != null ? Shelter.Instance.transform : null, _shelterIcon));
                    rows.Add(Upgrade("Shielded generator", s.generatorShielded, _settings.generatorUpgradeCost, BuyGeneratorUpgrade,
                        $"+{_settings.generatorUpgradeHealth:0} health, and a backup battery keeps turrets and lights at full power down to {Mathf.RoundToInt(_settings.generatorBatteryLine * 100f)}%.",
                        Generator.Instance != null ? Generator.Instance.transform : null, _powerIcon, s.generatorDown ? "REBUILD FIRST" : null));
                    int built = Array.FindAll(_buildSpots, b => b.Turret != null).Length;
                    rows.Add(DayScreen.Row.Section($"TURRETS · {built} OF {_buildSpots.Length} BUILT"));
                    for (int i = 0; i < _buildSpots.Length; i++)
                    {
                        int spot = i;
                        var place = _buildSpots[i];
                        var focus = new DayScreen.Focus(new Bounds(place.transform.position, new Vector3(3f, 3f, 0f)), place.DisplayName.ToUpperInvariant());
                        rows.Add(place.Turret != null
                            ? DayScreen.Row.Info(place.DisplayName, "ARMED", "The turret fires on its own at night.", focus)
                            : DayScreen.Row.Buy(place.DisplayName, $"BUILD ${_settings.turretCost}", s.money >= _settings.turretCost, () => BuildTurret(spot),
                                "Build an automatic turret here. It fires on its own at night.", focus));
                    }
                    var fence = FenceBreaches.Instance;
                    if (fence != null && fence.Open.Count > 0)
                    {
                        int mend = fence.Open.Count * _settings.breachMendCost;
                        var focus = new List<DayScreen.Focus>();
                        var where = new List<string>();
                        foreach (int i in fence.Open)
                        {
                            focus.Add(new DayScreen.Focus(new Bounds(fence.CentreOf(i), new Vector3(3f, 3f, 0f)), "BREACH"));
                            where.Add(fence.NameOf(i));
                        }
                        rows.Add(DayScreen.Row.Section($"FENCE · {fence.Open.Count} BROKEN"));
                        rows.Add(DayScreen.Row.Buy(fence.Open.Count == 1 ? "Mend the breach" : $"Mend {fence.Open.Count} breaches", $"MEND ${mend}", s.money >= mend, MendBreaches,
                            $"Bruisers broke through at the {string.Join(", ", where)}. Aliens come in there until it's mended.", focus.ToArray()));
                    }
                    var burrows = BurrowManager.Instance;
                    if (burrows != null && burrows.OpenCount > 0)
                    {
                        rows.Add(DayScreen.Row.Section($"BURROWS · {burrows.OpenCount} OPEN"));
                        foreach (var cell in new List<Vector2Int>(burrows.Cells))
                        {
                            var c = cell;
                            var centre = BurrowManager.Centre(c);
                            var focus = new DayScreen.Focus(new Bounds(centre, new Vector3(2.5f, 2.5f, 0f)), "BURROW");
                            rows.Add(DayScreen.Row.Buy($"Burrow near {PlaceNear(centre)}", $"FILL ${_settings.burrowFillCost}", s.money >= _settings.burrowFillCost,
                                () => FillBurrow(c), "Aliens come up here at night. Fill it now, or collapse it with a grenade at night.", focus));
                        }
                    }
                    break;
                }

                case DayPage.Squad:
                    foreach (var marine in s.marines)
                    {
                        if (!marine.alive)
                        {
                            continue;
                        }
                        var m = marine;
                        rows.Add(DayScreen.Row.Marine(m.name, MarineCardFor(m), MarineFocus(m)));
                    }
                    rows.Add(DayScreen.Row.Buy("Heal squad", $"${_settings.healCost}", s.money >= _settings.healCost && SquadHurt(), Heal,
                        SquadHurt() ? "Every marine back to full health." : "Nobody is hurt.", MarineFocus(null)));
                    rows.Add(DayScreen.Row.Buy($"Coffee and stims", $"${_settings.stimCost}", s.money >= _settings.stimCost && s.fatigue > 0f, Stims,
                        $"-{_settings.stimRecovery:0} fatigue. Fatigue is {s.fatigue:0}%."));
                    if (s.AliveMarines < _settings.startingSquad.Length)
                    {
                        rows.Add(DayScreen.Row.Buy($"Hire {NextRecruitName()}", $"${_settings.hireCost}", s.money >= _settings.hireCost, Hire, "A new marine joins the squad."));
                    }
                    break;

                case DayPage.Armory:
                    rows.Add(DayScreen.Row.Buy($"Ammo {s.ammo}", $"+{_settings.ammoPackSize} ${_settings.ammoPackCost}", s.money >= _settings.ammoPackCost, BuyAmmo,
                        $"{_settings.ammoPackSize} more rounds, shared by the whole squad."));
                    int flaresRoom = Mathf.Min(_settings.flarePackSize, _settings.flareMax - s.flares);
                    rows.Add(flaresRoom > 0
                        ? DayScreen.Row.Buy($"Flares {s.flares}", $"+{flaresRoom} ${_settings.flarePackCost}", s.money >= _settings.flarePackCost, BuyFlares,
                            $"Throw one ({FlareKeys()}) to light a wide circle red for {Combat.Flare.BurnSeconds:0} seconds. The squad carries up to {_settings.flareMax}.")
                        : DayScreen.Row.Info($"Flares {s.flares}", "FULL", $"The squad carries up to {_settings.flareMax} flares."));
                    rows.Add(DayScreen.Row.Section("WEAPONS"));
                    foreach (var weapon in _settings.armory)
                    {
                        var w = weapon;
                        var progress = Progress(w.id);
                        var card = new DayScreen.WeaponCard
                        {
                            icon = w.icon,
                            owned = progress.owned,
                            tier = progress.tier,
                            maxTier = w.special != WeaponData.Special.None ? 2 : 1,
                        };
                        if (!progress.owned && s.night < w.buyDay)
                        {
                            rows.Add(DayScreen.Row.Weapon(w.displayName, $"FROM DAY {w.buyDay}", false, null, card, $"The {w.displayName.ToLowerInvariant()} comes in with the supply drop on day {w.buyDay}."));
                        }
                        else if (!progress.owned)
                        {
                            rows.Add(DayScreen.Row.Weapon(w.displayName, $"BUY ${w.price}", s.money >= w.price, () => BuyWeapon(w), card, $"Buy the {w.displayName.ToLowerInvariant()}."));
                        }
                        else if (progress.tier == 0)
                        {
                            rows.Add(DayScreen.Row.Weapon(w.displayName, $"UPGRADE ${w.upgradeCost}", s.money >= w.upgradeCost, () => Upgrade(w, w.upgradeCost), card, $"{w.displayName} upgrade I: +damage, +magazine."));
                        }
                        else if (progress.tier == 1 && w.special != WeaponData.Special.None && s.night < w.specialDay)
                        {
                            rows.Add(DayScreen.Row.Weapon(w.displayName, $"FROM DAY {w.specialDay}", false, null, card, $"{w.displayName} upgrade II ({w.specialName}) comes in on day {w.specialDay}."));
                        }
                        else if (progress.tier == 1 && w.special != WeaponData.Special.None)
                        {
                            rows.Add(DayScreen.Row.Weapon(w.displayName, $"UPGRADE ${w.specialCost}", s.money >= w.specialCost, () => Upgrade(w, w.specialCost), card, $"{w.displayName} upgrade II: adds {w.specialName}."));
                        }
                        else
                        {
                            rows.Add(DayScreen.Row.Weapon(w.displayName, "MAXED", false, null, card, "Fully upgraded."));
                        }
                    }
                    break;
            }
            rows.Add(EvacuationNight
                ? DayScreen.Row.Command("Rest tonight", false, null, "Not tonight: the ship comes at dawn and everyone has to hold the colony until then.")
                : DayScreen.Row.Command("Rest tonight", true, RestNight, $"-{_settings.restRecovery:0} fatigue. The night plays out without you, a little worse than if you were there."));
            rows.Add(MustRest
                ? DayScreen.Row.Command("Too exhausted to work tonight", false, null, "Rest tonight, or buy coffee and stims.", primary: true)
                : DayScreen.Row.Command($"START NIGHT SHIFT {s.night}", true, () => StartCoroutine(Dusk()), $"Sunset at {Sunset(s.night)}. Hold the colony until dawn ({Sunrise(s.night)}).", primary: true));

            // The status bar (the shelter and generator show on the map and the repair rows instead).
            int nightsLeft = _settings.nights - s.night + 1;
            var stats = new[]
            {
                new DayScreen.Stat(s.endless ? $"ENDLESS SHIFT · BEST {CampaignState.EndlessBest}" : nightsLeft == 1 ? "LAST NIGHT BEFORE EVAC" : $"{nightsLeft} NIGHTS TO EVAC", $"DAY {s.night}", big: true),
                new DayScreen.Stat("", $"${s.money}", big: true),
                // Ammo and fatigue in the status colours: green, amber, red (as the shelter and generator bars).
                new DayScreen.Stat("AMMO", s.ammo.ToString(), color: s.ammo < _settings.ammoPackSize ? ColonyStatusPanel.Critical
                    : s.ammo < 2 * _settings.ammoPackSize ? ColonyStatusPanel.Low : ColonyStatusPanel.Good),
                new DayScreen.Stat("COLONISTS", s.colonists.ToString()),
                new DayScreen.Stat("FATIGUE", $"{s.fatigue:0}%", color: s.fatigue >= 70f ? ColonyStatusPanel.Critical
                    : s.fatigue >= 40f ? ColonyStatusPanel.Low : ColonyStatusPanel.Good),
                // Tonight's moon in the caption (amber hours on a dark night), short enough to leave room for the weather chip.
                new DayScreen.Stat($"DARK · {MoonText(s.night, (NightWeather.Kind)s.weather)}", $"{Sunset(s.night)}-{Sunrise(s.night)}",
                    color: _settings.MoonlessNight(s.night, (NightWeather.Kind)s.weather) ? ColonyStatusPanel.Low : (Color?)null),
            };
            // Last night's report on one line; on the first day, a pointer to How to play instead.
            string report = string.IsNullOrEmpty(s.lastReport) ? "Your first day: get the colony ready before sunset." : s.lastReport.Replace("\n", "  ");
            // The story's quest on its own line above it: what to do next and by when. (Not a row on the Colony page:
            // the fullest page, with the fence and three burrows, has no room left.)
            string quest = Story.DayLine(s);
            if (quest.Length > 0)
            {
                report = $"<color=#f2a33a>QUEST: {quest}</color>\n{report}";
            }
            _day.Show(stats, Forecast((NightWeather.Kind)s.weather), report, rows);
        }

        string Sunset(int night) => CampaignSettings.ClockText(_settings.SunsetMinutes(night));

        /// <summary>
        /// Tonight's moon for the day's status bar, kept short to fit beside the weather chip: "FULL MOON", "HALF MOON",
        /// "THIN MOON", "MOON SETS 00:40", "NO MOON", or "MOON HIDDEN" when rain or a storm covers it.
        /// </summary>
        string MoonText(int night, NightWeather.Kind weather)
        {
            var moon = _settings.MoonOn(night);
            if (moon.setsAt <= 0f || moon.brightness <= 0f)
            {
                return "NO MOON";
            }
            if (weather is NightWeather.Kind.Rain or NightWeather.Kind.Storm)
            {
                return "MOON HIDDEN";
            }
            return moon.setsAt < 1f
                ? $"MOON SETS {CampaignSettings.ClockText(_settings.SunsetMinutes(night) + Mathf.RoundToInt(moon.setsAt * _settings.DarkMinutes(night)))}"
                : moon.brightness >= 0.85f ? "FULL MOON" : moon.brightness >= 0.45f ? "HALF MOON" : "THIN MOON";
        }

        string Sunrise(int night) => CampaignSettings.ClockText(_settings.SunriseMinutes(night));

        /// <summary>The name without the rank ("Cpl. Lindqvist" -> "Lindqvist"), to keep squad rows short.</summary>
        static string Surname(string name) => CampaignState.Surname(name);

        /// <summary>
        /// Tonight's weather: clear for the first nights, then bad weather (rain, fog or a storm) more and more often
        /// (CampaignSettings, Weather).
        /// </summary>
        NightWeather.Kind RollWeather(int night)
        {
            if (UnityEngine.Random.value >= _settings.BadWeatherChance(night))
            {
                return NightWeather.Kind.Clear;
            }
            float total = _settings.rainShare + _settings.fogShare + _settings.stormShare;
            float roll = UnityEngine.Random.value * total;
            return roll < _settings.rainShare ? NightWeather.Kind.Rain
                : roll < _settings.rainShare + _settings.fogShare ? NightWeather.Kind.Fog
                : NightWeather.Kind.Storm;
        }

        static int Wrap(int value, int count) => ((value % count) + count) % count;

        DayScreen.Row Repairs(string label, float health, bool damaged, Action repair, Transform building, Sprite icon)
        {
            // No caption: the building's health tag already names it.
            var focus = building != null ? new[] { new DayScreen.Focus(DayMapView.BoundsOf(building), null) } : Array.Empty<DayScreen.Focus>();
            var row = damaged
                ? DayScreen.Row.Buy(label, $"${_settings.repairCost}", State.money >= _settings.repairCost, repair, $"+{_settings.repairAmount:0} health.", focus)
                : DayScreen.Row.Info(label, "OK", "Not damaged.", focus);
            row = row.WithMeter(health);
            return icon != null ? row.WithIcon(icon, plain: true) : row;
        }

        /// <summary>The destroyed generator's row: rebuilding it (the fee and its first repair step) brings the power back.</summary>
        DayScreen.Row Rebuild(Transform building)
        {
            var focus = building != null ? new[] { new DayScreen.Focus(DayMapView.BoundsOf(building), null) } : Array.Empty<DayScreen.Focus>();
            int cost = RebuildCost;
            var row = DayScreen.Row.Buy("Rebuild generator", $"${cost}", State.money >= cost, RebuildGenerator,
                $"It was destroyed: no lights or turrets tonight until it's rebuilt. ${_settings.generatorRebuildCost} to rebuild, back with {_settings.repairAmount:0} health; repair it from there.", focus)
                .WithMeter(0f);
            return _powerIcon != null ? row.WithIcon(_powerIcon, plain: true) : row;
        }

        int RebuildCost => _settings.generatorRebuildCost + _settings.repairCost;

        void RebuildGenerator()
        {
            Spend(RebuildCost);
            State.generatorDown = false;
            State.generatorHealth = Mathf.Min(GeneratorMax, _settings.repairAmount);
            Generator.Instance.Health.SetCurrent(State.generatorHealth);
            Radio.Say("d_generator_rebuilt", null, 0f, true);
            Changed();
        }

        /// <summary>A Level 2 building upgrade: its price until bought, then LV 2.</summary>
        DayScreen.Row Upgrade(string label, bool bought, int cost, Action buy, string description, Transform building, Sprite icon, string blocked = null)
        {
            var focus = building != null ? new[] { new DayScreen.Focus(DayMapView.BoundsOf(building), null) } : Array.Empty<DayScreen.Focus>();
            var row = bought
                ? DayScreen.Row.Info(label, "LV 2", description, focus)
                : blocked != null
                    ? DayScreen.Row.Buy(label, blocked, false, buy, description, focus)
                    : DayScreen.Row.Buy(label, $"${cost}", State.money >= cost, buy, description, focus);
            return icon != null ? row.WithIcon(icon, plain: true) : row;
        }

        /// <summary>A greyed-out price was pressed: Colony control says so when it's the money (not, say, nobody hurt).</summary>
        void OnDisabledPressed(string chip)
        {
            GameAudio.PlayUi(GameAudio.Library?.uiDenied);
            var digits = new string(Array.FindAll(chip.ToCharArray(), char.IsDigit));
            if (int.TryParse(digits, out int price) && State != null && State.money < price)
            {
                Radio.Say("d_broke", null, 4f, true);
            }
        }

        /// <summary>How many single repairs (+repairAmount each) it takes to bring a building back to full.</summary>
        int RepairSteps(float health, float max) => health >= max ? 0 : Mathf.CeilToInt((max - health) / Mathf.Max(1f, _settings.repairAmount));

        /// <summary>Repair all: every repair step both buildings still need, at the single-repair price each.</summary>
        int RepairAllCost() => (RepairSteps(State.shelterHealth, ShelterMax) + RepairSteps(State.generatorHealth, GeneratorMax)) * _settings.repairCost
            + (State.generatorDown ? _settings.generatorRebuildCost : 0);

        /// <summary>Brings the shelter and the generator back to full, paying for each repair step they need.</summary>
        void RepairAll()
        {
            int cost = RepairAllCost();
            if (cost <= 0 || State.money < cost)
            {
                return;
            }
            Spend(cost);
            State.shelterHealth = ShelterMax;
            State.generatorHealth = GeneratorMax;
            State.generatorDown = false;
            Shelter.Instance.Health.SetCurrent(State.shelterHealth);
            Generator.Instance.Health.SetCurrent(State.generatorHealth);
            Radio.Say("d_repair_shelter", null, 0f, true);
            Changed();
        }

        /// <summary>The forecast chip: tonight's weather and what it does, or nothing on a clear night.</summary>
        static string Forecast(NightWeather.Kind weather) => weather switch
        {
            NightWeather.Kind.Rain => "RAIN · MUFFLED",
            NightWeather.Kind.Fog => "FOG · SHORT SIGHT",
            NightWeather.Kind.Storm => "STORM · MUFFLED",
            _ => null,
        };

        /// <summary>A marine's card on the Squad page: portrait, health, traits, post and weapons.</summary>
        DayScreen.MarineCard MarineCardFor(MarineRecord m)
        {
            float max = CampaignState.MaxHealth(_settings, m);
            var chips = new List<(string, bool)>();
            var strength = _settings.traits != null ? _settings.traits.Find(m.trait) : null;
            var flaw = _settings.traits != null ? _settings.traits.Find(m.flaw) : null;
            if (strength != null)
            {
                chips.Add((strength.displayName.ToUpperInvariant(), false));
            }
            if (flaw != null)
            {
                chips.Add((flaw.displayName.ToUpperInvariant(), true));
            }
            var w1 = FindWeapon(m.slot1);
            var w2 = FindWeapon(m.slot2);
            return new DayScreen.MarineCard
            {
                portrait = _settings.LookFor(m.name)?.portrait,
                stripes = CampaignState.Stripes(_settings, m),
                health = m.health / max,
                healthText = $"{Mathf.Min(100, Mathf.CeilToInt(m.health / max * 100f))}%",
                chips = chips.ToArray(),
                post = _squad.Posts[m.post].DisplayName,
                stepPost = d => CyclePost(m, d),
                weapon1 = (w1 != null ? w1.icon : null, WeaponShort(m.slot1), d => CycleWeapon(m, 1, d)),
                weapon2 = (w2 != null ? w2.icon : null, WeaponShort(m.slot2), d => CycleWeapon(m, 2, d)),
                postHint = TraitHint(m),
                weaponHint = "The weapons you own.",
            };
        }

        /// <summary>A weapon's name short enough for a card's slot ("MG+" for an upgraded machine gun), or "-".</summary>
        string WeaponShort(string id)
        {
            var weapon = FindWeapon(id);
            if (weapon == null)
            {
                return "-";
            }
            string name = weapon.displayName.ToUpperInvariant() switch
            {
                "MACHINE GUN" => "MG",
                "FLAMETHROWER" => "FLAMER",
                var other => other,
            };
            return name + new string('+', Progress(id).tier);
        }

        /// <summary>The post of one marine, or of every living marine when <paramref name="only"/> is null.</summary>
        DayScreen.Focus[] MarineFocus(MarineRecord only)
        {
            var focus = new List<DayScreen.Focus>();
            foreach (var m in State.marines)
            {
                if (m.alive && (only == null || m == only) && m.post < _squad.Posts.Count)
                {
                    var post = _squad.Posts[m.post];
                    focus.Add(new DayScreen.Focus(new Bounds(post.transform.position, new Vector3(2f, 2f, 0f)), m.name.ToUpperInvariant()));
                }
            }
            return focus.ToArray();
        }

        /// <summary>Pays for something on the day shift (with the till sound).</summary>
        void Spend(int amount)
        {
            State.money -= amount;
            GameAudio.PlayUi(GameAudio.Library?.uiBuy);
        }

        /// <summary>True while the day shift is on screen (the day ambience plays).</summary>
        public static bool OnDayShift { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetPhase() => OnDayShift = false;

        void StepPage(int direction)
        {
            GameAudio.PlayUi(GameAudio.Library?.uiPage);
            _page = (DayPage)Wrap((int)_page + direction, DayPageCount);
            RefreshDay();
        }

        WeaponData FindWeapon(string id) => string.IsNullOrEmpty(id) ? null : System.Array.Find(_settings.armory, w => w.id == id);

        /// <summary>The campaign's record for a weapon, created on first use (weapons with price 0 start owned).</summary>
        WeaponProgress Progress(string id)
        {
            var progress = State.weapons.Find(w => w.id == id);
            if (progress == null)
            {
                progress = new WeaponProgress { id = id, owned = FindWeapon(id)?.price == 0 };
                State.weapons.Add(progress);
            }
            return progress;
        }

        /// <summary>Steps a marine's weapon slot through the owned weapons (slot 2 can also be empty).</summary>
        void CycleWeapon(MarineRecord marine, int slot, int direction)
        {
            var options = new List<string>();
            if (slot == 2)
            {
                options.Add("");
            }
            foreach (var weapon in _settings.armory)
            {
                if (Progress(weapon.id).owned)
                {
                    options.Add(weapon.id);
                }
            }
            string current = slot == 1 ? marine.slot1 : marine.slot2;
            string next = options[Wrap(options.IndexOf(current) + direction, options.Count)];
            if (slot == 1)
            {
                marine.slot1 = next;
            }
            else
            {
                marine.slot2 = next;
            }
            Radio.Say("d_loadout", marine.name, 4f, true);
            Changed();
        }

        void BuyAmmo()
        {
            Spend(_settings.ammoPackCost);
            State.ammo += _settings.ammoPackSize;
            Radio.Say("d_ammo", null, 0f, true);
            Changed();
        }

        void BuyFlares()
        {
            Spend(_settings.flarePackCost);
            State.flares = Mathf.Min(_settings.flareMax, State.flares + _settings.flarePackSize);
            Changed();
        }

        /// <summary>The flare keys for the shop's hint: "G / B".</summary>
        string FlareKeys()
        {
            var input = _night.Input;
            if (input == null || input.Actions == null)
            {
                return "G";
            }
            var action = input.Actions.FindAction("Flare");
            return action == null ? "G"
                : $"{InputBindings.Display(action, InputBindings.KeyboardGroup)} / {InputBindings.Display(action, InputBindings.GamepadGroup)}".ToUpperInvariant();
        }

        void BuyWeapon(WeaponData weapon)
        {
            Spend(weapon.price);
            Progress(weapon.id).owned = true;
            // One line per weapon for sale (the armory after the free rifle: shotgun, machine gun, flamethrower).
            Radio.Say($"d_weapon_{Array.IndexOf(_settings.armory, weapon)}", null, 0f, true);
            Changed();
        }

        void Upgrade(WeaponData weapon, int cost)
        {
            Spend(cost);
            Progress(weapon.id).tier++;
            Radio.Say("d_upgrade", null, 0f, true);
            Changed();
        }

        bool SquadHurt() => State.marines.Exists(m => m.alive && m.health < CampaignState.MaxHealth(_settings, m));

        /// <summary>"Tough: +25% health. Flaw: Slow, moves 15% slower." for the Squad page.</summary>
        string TraitHint(MarineRecord m)
        {
            var strength = _settings.traits != null ? _settings.traits.Find(m.trait) : null;
            var flaw = _settings.traits != null ? _settings.traits.Find(m.flaw) : null;
            string text = strength != null ? $"{strength.displayName}: {strength.description}" : "Where this marine holds at night.";
            return flaw != null ? $"{text} Flaw: {flaw.displayName}, {char.ToLowerInvariant(flaw.description[0])}{flaw.description.Substring(1)}" : text;
        }

        /// <summary>The next recruit in the settings' order, skipping names a living marine already has (after a full round).</summary>
        int NextRecruitIndex()
        {
            int count = _settings.recruits.Length;
            for (int k = 0; k < count; k++)
            {
                int i = (State.nextRecruit + k) % count;
                string name = _settings.recruits[i];
                if (!State.marines.Exists(m => m.alive && m.name == name))
                {
                    return i;
                }
            }
            return State.nextRecruit % count;
        }

        string NextRecruitName() => _settings.recruits[NextRecruitIndex()];

        void Repair()
        {
            Spend(_settings.repairCost);
            State.shelterHealth = Mathf.Min(ShelterMax, State.shelterHealth + _settings.repairAmount);
            Shelter.Instance.Health.SetCurrent(State.shelterHealth);
            Radio.Say("d_repair_shelter", null, 0f, true);
            Changed();
        }

        void RepairGenerator()
        {
            Spend(_settings.repairCost);
            State.generatorHealth = Mathf.Min(GeneratorMax, State.generatorHealth + _settings.repairAmount);
            Generator.Instance.Health.SetCurrent(State.generatorHealth);
            Radio.Say("d_repair_generator", null, 0f, true);
            Changed();
        }

        /// <summary>The reinforced shelter: its added health comes at full strength, and the plating is laid on.</summary>
        void BuyShelterUpgrade()
        {
            Spend(_settings.shelterUpgradeCost);
            State.shelterReinforced = true;
            State.shelterHealth += _settings.shelterUpgradeHealth;
            BuildingUpgrades.Apply(State, _settings);
            Shelter.Instance.Health.SetCurrent(State.shelterHealth);
            Changed();
        }

        /// <summary>The shielded generator: its added health comes at full strength, and the battery box goes in.</summary>
        void BuyGeneratorUpgrade()
        {
            Spend(_settings.generatorUpgradeCost);
            State.generatorShielded = true;
            State.generatorHealth += _settings.generatorUpgradeHealth;
            BuildingUpgrades.Apply(State, _settings);
            Generator.Instance.Health.SetCurrent(State.generatorHealth);
            Changed();
        }

        void Stims()
        {
            Spend(_settings.stimCost);
            State.fatigue = Mathf.Max(0f, State.fatigue - _settings.stimRecovery);
            Radio.Say("d_stims", null, 0f, true);
            Changed();
        }

        void Heal()
        {
            Spend(_settings.healCost);
            foreach (var marine in State.marines)
            {
                marine.health = CampaignState.MaxHealth(_settings, marine);
            }
            Radio.Say("d_heal", null, 0f, true);
            Changed();
        }

        void Hire()
        {
            Spend(_settings.hireCost);
            State.marines.RemoveAll(m => !m.alive);
            int index = NextRecruitIndex();
            string recruit = _settings.recruits[index];
            State.marines.Add(CampaignState.NewMarine(_settings, recruit, FreePost(null, 0)));
            State.nextRecruit = index + 1;
            // The recruit introduces themself (one line per recruit, in their order in the settings).
            Radio.Say($"d_hire_{Array.IndexOf(_settings.recruits, recruit) + 1}", recruit, 0f, true);
            Changed();
        }

        void BuildTurret(int spot)
        {
            Spend(_settings.turretCost);
            State.turrets.Add(spot);
            _buildSpots[spot].Build(_turretPrefab);
            Radio.Say($"d_turret_{spot + 1}", null, 0f, true);
            Changed();
        }

        /// <summary>Moves the marine to the next post nobody else holds, so two marines never share one.</summary>
        void CyclePost(MarineRecord marine, int direction)
        {
            marine.post = FreePost(marine, marine.post + direction, direction);
            Radio.Say($"d_post_{marine.post + 1}", marine.name, 0f, true);
            Changed();
        }

        /// <summary>The first post from <paramref name="start"/> on (wrapping) not held by another living marine.</summary>
        int FreePost(MarineRecord marine, int start, int direction = 1)
        {
            int count = _squad.Posts.Count;
            for (int i = 0; i < count; i++)
            {
                int post = Wrap(start + i * direction, count);
                if (!State.marines.Exists(m => m != marine && m.alive && m.post == post))
                {
                    return post;
                }
            }
            return marine?.post ?? 0;
        }

        /// <summary>Gives marines that share a post, or stand on one that no longer exists (the shelter post, in saves
        /// from before 2026-11-07), a free one instead.</summary>
        void SpreadOutPosts()
        {
            foreach (var marine in State.marines)
            {
                if (marine.alive && (marine.post < 0 || marine.post >= _squad.Posts.Count
                    || State.marines.Exists(m => m != marine && m.alive && m.post == marine.post && State.marines.IndexOf(m) < State.marines.IndexOf(marine))))
                {
                    marine.post = FreePost(marine, 0);
                }
            }
        }

        void Changed()
        {
            State.Save();
            RefreshDay();
        }

        // ---------- Night ----------

        /// <summary>
        /// Tonight's alien numbers and damage from the difficulty: at the start of the night, and again when player 2
        /// joins or leaves during it, since co-op plays on the table one step easier.
        /// </summary>
        void ApplyNightDifficulty()
        {
            // The endless shift: night 10's plan, more aliens every night past it.
            float endless = State.endless && State.night > _settings.nights ? 1f + _settings.endlessGrowth * (State.night - _settings.nights) : 1f;
            if (NightPlan.Current != null)
            {
                NightPlan.Current.CapScale = Difficulty.aliens * Mathf.Min(endless, _settings.endlessMaxCap);
            }
            Alien.DamageScale = Difficulty.alienDamage;
            foreach (var spawner in _spawners)
            {
                // With pacing, the plan sets how many come; otherwise a plain ramp from night to night.
                spawner.SpawnMultiplier = (NightPlan.Current != null ? 1f : 1f + _settings.spawnIncreasePerNight * (State.night - 1)) * Difficulty.aliens
                    // Longer winter nights spread the same aliens over more time.
                    * _settings.nightSecondsBase / _settings.NightSeconds(State.night) * endless;
            }
        }

        /// <summary>Player 2 joined or left: a night under way takes the other difficulty table at once.</summary>
        void OnCoopChanged(bool coop)
        {
            if (State != null && !OnDayShift && _night.Current is NightController.State.Intro or NightController.State.Playing or NightController.State.Paused)
            {
                ApplyNightDifficulty();
            }
        }

        void StartNight()
        {
            OnDayShift = false;
            _day.Hide();
            SetDayView(false);
            _onShift.Clear();
            foreach (var record in State.marines)
            {
                if (record.alive)
                {
                    // Each name has its own look and portrait (CampaignSettings.looks) and its own traits.
                    var look = _settings.LookFor(record.name);
                    var marine = _squad.Spawn(record.name, record.health, record.post, CampaignState.MaxHealth(_settings, record), look != null ? look.look : -1);
                    marine.Portrait = look?.portrait;
                    var primary = FindWeapon(record.slot1) ?? _settings.armory[0];
                    var secondary = FindWeapon(record.slot2);
                    marine.SetLoadout(primary, Progress(primary.id).tier, secondary, secondary != null ? Progress(secondary.id).tier : 0);
                    marine.SetTraits(_settings.traits != null ? _settings.traits.Find(record.trait) : null,
                        _settings.traits != null ? _settings.traits.Find(record.flaw) : null);
                    marine.SetStripes(CampaignState.Stripes(_settings, record), _settings.stripeReload);
                    _onShift.Add(record);
                }
            }
            _squad.TakeControl(_squad.Members[0]);
            _squad.SeatOtherPlayers();
            NightPlan.Current = _settings.pacing != null ? _settings.pacing.Plan(State.night) : null;
            foreach (var spawner in _spawners)
            {
                spawner.Night = State.night;
            }
            ApplyNightDifficulty();
            // Tonight's burrow rules (the night number may have changed since the day began, e.g. the sandbox's DEV row).
            BurrowManager.Instance?.Begin(State.night, SavedBurrows(), _settings.burrowFirstNight, _settings.burrowMaxOpen,
                _settings.burrowsPerNight, _settings.burrowDigSeconds, _settings.burrowDiggerChance);
            FenceBreaches.Instance?.BeginNight(State.night, _settings.breachFirstNight, _settings.breachMaxOpen, _settings.breachSectionHealth);
            AbductionManager.Instance?.Begin(_settings.SnatchersOn(State.night, _settings.nights), State.colonists, _settings.carrySpeed);
            // Tonight's side task, if any (not when the squad plays itself, as in the campaign sim, which can't do them).
            // The power cut comes on its nights either way (the sim's squad just waits it out).
            // The story's quest step replaces it (never in the sim); while the quest's power cut (step 3) is still to come,
            // the random ones wait, and none comes the night after the story's.
            int questStep = Squad.DevAutoPlay ? 0 : Story.TonightStep(State);
            bool powerCut = State.powerCutNights.Contains(State.night)
                && !(Story.Active(State) && State.questStep <= 3) && State.storyCutNight != State.night - 1;
            SideTasks.Instance?.Begin(State.night, _settings, powerCut, others: !Squad.DevAutoPlay, questStep: questStep);
            _shelterAtNightStart = Shelter.Instance.Health.Current;
            // A* graphs (when the asset is in the project), scanned now that tonight's turrets are built.
            AlienNavigation.Scan(ColonyGrid.Instance.WorldRect);
            // How cleverly tonight's aliens choose their way (route costs from the scanned graphs, wave plans).
            AlienRouting.Begin(NightPlan.Current);
            AmmoPool.Rounds = State.ammo;
            Fatigue.Level = State.fatigue / 100f;
            Sky.Begin(_settings, State.night, (NightWeather.Kind)State.weather);
            FlarePool.Count = State.flares;
            FlarePool.Max = _settings.flareMax;
            _weather.StormFog = _settings.stormFog;
            _weather.Set((NightWeather.Kind)State.weather, _settings.fogIntensity, _settings.fogWind);
            // What the weather does to play: fog shortens sight, rain muffles sound (NightConditions).
            NightConditions.Set((NightWeather.Kind)State.weather, _settings.fogRange, _settings.fogSight, _settings.rainAlienVolume, _settings.rainHelpVolume);
            NightWeather.Thunder -= OnThunder;
            NightWeather.Thunder += OnThunder;
            // The night HUD's tour first, the first time (the night waits for it).
            bool tour = NightTourTonight;
            if (GameSettings.TutorialHints && _nightHud.TryGetComponent(out NightTutorial tutorial))
            {
                if (State.night == 1)
                {
                    // The tour already says what to defend and that the other marines hold their posts.
                    tutorial.Begin(skipOpening: tour || Tours.Seen(Tours.Kind.Night));
                }
                tutorial.AnnounceNewAliens(State.night, _settings.snatcherFirstNight);
            }
            int night = State.night;
            void BeginTonight() => _night.Begin(night, _settings.SunsetMinutes(night), _settings.DarkMinutes(night), _settings.NightSeconds(night));
            if (tour)
            {
                _night.Prepare(night, _settings.SunsetMinutes(night), _settings.DarkMinutes(night), _settings.NightSeconds(night));
                StartCoroutine(NightTourThenBegin(BeginTonight));
            }
            else
            {
                BeginTonight();
            }
        }

        void OnNightStateChanged(NightController.State state)
        {
            if (state == NightController.State.Won)
            {
                StartCoroutine(Dawn());
            }
            else if (state == NightController.State.Paused)
            {
                ShowPauseMenu();
            }
            else if (state == NightController.State.Lost)
            {
                MusicPlayer.Moment = MusicPlayer.Special.GameOver;
                ShowLoss("SHIFT FAILED", _night.LoseReason, Kills);
            }
        }

        FrontEnd _pause;

        /// <summary>A lightning strike lights the whole map for a moment (two quick flashes).</summary>
        void OnThunder()
        {
            if (this != null && _night != null && _night.IsCombatActive)
            {
                StartCoroutine(LightningFlash());
            }
        }

        System.Collections.IEnumerator LightningFlash()
        {
            // On top of the moonlight (NightSky adds the flash to the night's light).
            foreach (var (peak, length) in new[] { (1.1f, 0.08f), (0.25f, 0.06f), (1.3f, 0.12f) })
            {
                Sky.Flash = peak;
                yield return new WaitForSeconds(length);
            }
            for (float t = 0f; t < 0.5f; t += Time.deltaTime)
            {
                Sky.Flash = Mathf.Lerp(0.8f, 0f, t / 0.5f);
                yield return null;
            }
            Sky.Flash = 0f;
        }


        void SetFatigueNumbers(FrontEnd front)
        {
            front.FatiguePerNight = _settings.fatiguePerNight;
            front.RestRecovery = _settings.restRecovery;
            front.StimRecovery = _settings.stimRecovery;
        }

        /// <summary>The pause menu over the night, the day shift or a transition: resume, settings, controls, quit to the title.</summary>
        void ShowPauseMenu()
        {
            if (_pause == null)
            {
                _pause = FrontEnd.Create(new FrontEnd.Art { title = _titleArt, panel = _panelArt, button = _buttonArt, detailedPanel = _dayPanelArt }, _night.Input);
                _pause.Nights = _settings.nights;
                SetFatigueNumbers(_pause);
                // Above everything else, the transition overlay (500) included.
                _pause.GetComponent<Canvas>().sortingOrder = 1000;
            }
            // The tour of the screen under the menu: the day shift (not during a transition) or the night being played.
            bool dayTour = _day.IsOpen && _transitions == 0;
            bool nightTour = _night.Current == NightController.State.Paused;
            _pause.ShowPause(Resume,
                () => _pause.ShowSettings(ShowPauseMenu, true),
                () => _pause.ShowHowToPlay("Back", ShowPauseMenu),
                () => _pause.ShowConfirm("QUIT TO TITLE?", _night.Current is NightController.State.Playing or NightController.State.Paused
                        ? "Tonight is lost. Continue on the title screen starts this day again."
                        : "What you did today is saved. Continue on the title screen comes back to this day.",
                    "Quit to title", () =>
                    {
                        Time.timeScale = 1f;
                        Reload(null);
                    }, "Keep playing", ShowPauseMenu, true),
                CoopPlayers.IsCoop ? () =>
                {
                    CoopPlayers.Instance?.Leave();
                    ShowPauseMenu();
                } : null,
                dayTour || nightTour ? () =>
                {
                    _pause.Close();
                    _pause = null;
                    if (dayTour)
                    {
                        RunDayTour(ShowPauseMenu);
                    }
                    else
                    {
                        RunNightTour(ShowPauseMenu);
                    }
                } : null);
        }

        /// <summary>Closes the pause menu and carries on: the night, or the day shift / transition it paused.</summary>
        void Resume()
        {
            GameAudio.PlayUi(GameAudio.Library?.uiBack);
            _pauseClosedFrame = Time.frameCount;
            if (_pause != null)
            {
                _pause.Close();
                _pause = null;
            }
            if (_pausedOutsideNight)
            {
                _pausedOutsideNight = false;
                Time.timeScale = 1f;
                if (_day.IsOpen && _transitions == 0)
                {
                    RefreshDay(); // gives the selection back to the day shift's rows
                }
                return;
            }
            _night.Resume();
        }

        void FinishNight()
        {
            var s = State;
            SaveBurrows();
            SaveBreaches();
            float shelterDamage = Mathf.Max(0f, _shelterAtNightStart - Shelter.Instance.Health.Current);

            var fallen = new List<string>();
            for (int i = 0; i < _onShift.Count; i++)
            {
                var marine = _squad.Members[i];
                _onShift[i].health = marine.Health.Current;
                if (marine.Health.IsDead)
                {
                    _onShift[i].alive = false;
                    fallen.Add(_onShift[i].name);
                }
            }

            SideTasks.Instance?.EndNight();
            _questDoneTonight = SideTasks.Instance != null ? SideTasks.Instance.QuestStepDone : 0;
            s.money += SideTasks.Instance != null ? SideTasks.Instance.MoneyEarned : 0;
            // Stranded colonists brought to the shelter join the colony.
            s.colonists += SideTasks.Instance != null ? SideTasks.Instance.ColonistsSaved : 0;
            s.shelterHealth = Shelter.Instance.Health.Current;
            s.generatorHealth = Generator.Instance.Health.Current;
            s.generatorDown = Generator.Instance.IsDown;
            if (Generator.Instance.DownAt >= 0f)
            {
                s.generatorsLost++;
            }
            s.ammo = AmmoPool.Rounds;
            s.flares = Mathf.Clamp(FlarePool.Count, 0, _settings.flareMax);
            // Hazard pay for a night with no moon (or one hidden by rain or a storm).
            _hazardPay = _settings.MoonlessNight(s.night, (NightWeather.Kind)s.weather) ? _settings.hazardPay : 0;
            s.money += _hazardPay;
            var wrecked = new List<int>();
            for (int i = 0; i < _buildSpots.Length; i++)
            {
                if (_buildSpots[i].Turret != null && !_buildSpots[i].HasWorkingTurret)
                {
                    wrecked.Add(i);
                }
            }
            s.fatigue = Mathf.Min(100f, s.fatigue + _settings.fatiguePerNight);
            var abductions = AbductionManager.Instance;
            s.nightsPlayed++;
            EndNight($"Night {s.night} report", Kills, shelterDamage, fallen, wrecked, $"DAWN {Sunrise(s.night)} - NIGHT {s.night} SURVIVED",
                abductions != null ? abductions.Taken : 0, abductions != null ? abductions.Rescued : 0);
        }

        /// <summary>Skips the night: it's worked out from the colony's defences, and the player recovers.</summary>
        /// <summary>The last night before the evacuation (not on the endless shift): it can't be rested, everyone works it,
        /// exhausted or not.</summary>
        bool EvacuationNight => State != null && !State.endless && State.night >= _settings.nights;

        /// <summary>Too exhausted to work tonight: fatigue at 100, except on the evacuation night.</summary>
        bool MustRest => State != null && State.fatigue >= 100f && !EvacuationNight;

        void RestNight()
        {
            if (EvacuationNight)
            {
                return;   // the last night has to be played
            }
            var s = State;
            _hazardPay = 0;
            _questDoneTonight = 0;
            Radio.Say("d_rest", null, 0f, true);
            OnDayShift = false;
            var result = OffNightResolver.Resolve(s, _settings, s.turrets.Count, BuildingUpgrades.ShelterBase, BuildingUpgrades.GeneratorBase);
            s.shelterHealth -= result.shelterDamage;
            s.generatorHealth -= result.generatorDamage;
            s.ammo -= result.ammoUsed;
            s.fatigue = Mathf.Max(0f, s.fatigue - _settings.restRecovery);

            bool squadGone = s.AliveMarines == 0;
            if (s.shelterHealth <= 0f || squadGone)
            {
                string reason = squadGone ? "Your squad was wiped out." : "The shelter fell.";
                _day.Hide();
                OnDayShift = false;
                MusicPlayer.Moment = MusicPlayer.Special.GameOver;
                GameAudio.PlayUi(GameAudio.Library?.defeatSting);
                ShowLoss("THE COLONY FELL WHILE YOU SLEPT", reason, 0);
                return;
            }
            _day.Hide();
            // Nobody stops the Crawlers digging in on a rested night.
            var burrowManager = BurrowManager.Instance;
            if (burrowManager != null && s.night >= _settings.burrowFirstNight && UnityEngine.Random.value < _settings.burrowRestChance
                && burrowManager.OpenSomewhere(out _))
            {
                SaveBurrows();
            }
            s.nightsRested++;
            EndNight($"Night {s.night} (you rested)", result.kills, result.shelterDamage, result.fallen, result.wreckedTurrets, $"DAWN {Sunrise(s.night)} - NIGHT {s.night} (RESTED)",
                result.taken, 0);
        }

        /// <summary>Hazard pay for tonight (a played moonless night), for the report.</summary>
        int _hazardPay;
        /// <summary>The story's quest step done tonight (0 none).</summary>
        int _questDoneTonight;
        /// <summary>DEV: the story beat picked on the DEV page.</summary>
        int _devBeat;

        /// <summary>Shared end of a night, played or rested: colonists, money, turrets, report, next day.</summary>
        void EndNight(string title, int kills, float shelterDamage, List<string> fallen, List<int> wreckedSpots, string menuTitle, int taken, int rescued)
        {
            var s = State;
            int colonistsLost = Mathf.Min(s.colonists, Mathf.FloorToInt(shelterDamage / _settings.shelterDamagePerColonist));
            // Colonists the Grabbers got away with (taken and not rescued).
            int abducted = Mathf.Min(s.colonists - colonistsLost, Mathf.Max(0, taken - rescued));
            s.colonists -= colonistsLost + abducted;
            s.lastTaken = taken;
            s.lastRescued = rescued;
            s.colonistsLost += colonistsLost;
            s.colonistsTaken += abducted;
            s.colonistsRescued += rescued;
            // The fallen go on the memorial; the living serve one more night (stripes and promotions).
            foreach (string name in fallen)
            {
                var record = s.marines.Find(m => m.name == name);
                s.fallen.Add(new FallenRecord { name = name, night = s.night, nightsServed = record != null ? record.nightsServed : 0 });
            }
            var promoted = s.ServeNight(_settings);
            var wrecked = new List<string>();
            foreach (int spot in wreckedSpots)
            {
                s.turrets.Remove(spot);
                wrecked.Add(_buildSpots[spot].DisplayName);
            }

            int income = Mathf.RoundToInt((s.colonists * _settings.incomePerColonist + kills * _settings.incomePerKill) * Difficulty.income);
            s.money += income;
            s.totalKills += kills;
            s.lastReport = $"{title}: {Count(kills, "alien")} killed. "
                + (colonistsLost > 0 ? $"{Count(colonistsLost, "colonist")} lost. " : "No colonists lost. ")
                + (fallen.Count > 0 ? $"Killed in action: {string.Join(", ", fallen)}. " : "")
                + (taken > 0 ? $"{Count(taken, "colonist")} taken by Grabbers, {rescued} rescued. " : "")
                + (wrecked.Count > 0 ? $"Turrets destroyed: {string.Join(", ", wrecked)}. " : "")
                + (Generator.Instance != null && Generator.Instance.DownAt >= 0f ? "The generator blew up: rebuild it on the Colony page, or tonight starts in the dark. " : "")
                + (BurrowManager.Instance != null && BurrowManager.Instance.OpenedTonight > 0 ? "Crawlers dug a new burrow inside the fence. " : "")
                + (FenceBreaches.Instance != null && FenceBreaches.Instance.OpenedTonight > 0 ? "Bruisers broke through the fence. " : "")
                + (promoted.Count > 0 ? $"Promoted: {string.Join(", ", promoted)}. " : "")
                + (SideTasks.Instance != null ? SideTasks.Instance.Report : "")
                + (_hazardPay > 0 ? $"Hazard pay for a dark night +${_hazardPay}. " : "")
                + $"Income +${income}."
                + (s.fatigue < 100f ? "" : !s.endless && s.night + 1 >= _settings.nights
                    ? " You're exhausted, but nobody rests the last night: coffee and stims will help."
                    : " You're exhausted: tonight you have to rest.");
            // The story moves on (or its quest is lost), and its beats wait for the morning.
            Story.AfterNight(s, _questDoneTonight);
            s.night++;

            if (s.night > _settings.nights && !s.endless)
            {
                OnDayShift = false;
                MusicPlayer.Moment = MusicPlayer.Special.Evacuation;
                CampaignState.CampaignWon = true;
                s.Save();   // a quit during the ending keeps the win
                ShowEnding(s);
                return;
            }
            if (s.endless)
            {
                s.endlessNights++;
                CampaignState.EndlessBest = Mathf.Max(CampaignState.EndlessBest, s.endlessNights);
            }

            s.Save();
            _menu.Show(menuTitle, s.lastReport, ("Continue to the day shift", () => Reload(s)));
        }

        /// <summary>
        /// The campaign is won: the evacuation pictures, the totals and the memorial, then the company's offer to stay
        /// on (the endless shift, keeping the squad and colony) or the ship home (the studio card, then the title).
        /// </summary>
        /// <summary>Continue on a save from the won campaign's ending: the ending again (the run is only recorded once).</summary>
        void ResumeEnding(CampaignState s)
        {
            CampaignState.Current = s;
            _menu.Hide();
            OnDayShift = false;
            MusicPlayer.Moment = MusicPlayer.Special.Evacuation;
            ShowEnding(s);
        }

        void ShowEnding(CampaignState s)
        {
            var stats = new FrontEnd.EndingStats
            {
                colonists = s.colonists, colonistsStart = s.colonistsStart, colonistsLost = s.colonistsLost,
                colonistsTaken = s.colonistsTaken, colonistsRescued = s.colonistsRescued, kills = s.totalKills,
                nights = _settings.nights, nightsPlayed = s.nightsPlayed, nightsRested = s.nightsRested, difficulty = Difficulty.name,
            };
            // The story's ending: the full one for a finished quest, the lesser one otherwise.
            if (Story.On(s))
            {
                bool exposed = Story.Exposed(s);
                var beat = Story.Find(exposed ? "end_full" : "end_lesser");
                stats.storyPicture = Story.Picture(beat.id);
                (stats.storyLine, stats.storySpeaker) = beat.lines[0];
                stats.storyOutcome = exposed ? "Exposed" : "Covered up";
            }
            foreach (var f in s.fallen)
            {
                int stripes = Mathf.Clamp(f.nightsServed / Mathf.Max(1, _settings.nightsPerStripe), 0, _settings.maxStripes);
                stats.fallen.Add((f.name, _settings.LookFor(f.name)?.portrait, f.night, stripes));
            }
            foreach (var m in s.marines)
            {
                if (m.alive)
                {
                    stats.survivors.Add((m.name, _settings.LookFor(m.name)?.portrait, CampaignState.Stripes(_settings, m)));
                }
            }
            var front = FrontEnd.Create(new FrontEnd.Art { title = _titleArt, panel = _panelArt, button = _buttonArt, detailedPanel = _dayPanelArt }, _night.Input);
            Radio.Say("e_evacuation", null, 0f, true);
            front.PlayEnding(stats, () => RecordRun(true, 0, "The colony is evacuated.", front, () =>
            {
                Radio.Say("e_stay", null, 0f, true);
                front.ShowStayOnOffer(_settings.endlessBonus,
                    () =>
                    {
                        // Stay on: the same squad and colony, the bonus paid, the endless shift from the next day.
                        front.Close();
                        s.endless = true;
                        s.endlessStartKills = s.totalKills;
                        s.retries = 0;
                        s.money += _settings.endlessBonus;
                        Reload(s);
                    },
                    () =>
                    {
                        front.Close();
                        CampaignState.DeleteSave();
                        StudioCard.Play(() => SkipPressed, () => Reload(null));
                    });
            }));
        }

        // ---------- Story ----------

        /// <summary>
        /// The story's beats waiting for this morning (Story), one after another over everything, then
        /// <paramref name="then"/>. Not when the squad plays itself (the sim, the page screenshots).
        /// </summary>
        void PlayStoryQueue(Action then)
        {
            var s = State;
            if (s == null || s.storyQueue.Count == 0 || Squad.DevAutoPlay)
            {
                s?.storyQueue.Clear();
                then();
                return;
            }
            var beats = new List<string>(s.storyQueue);
            s.storyQueue.Clear();
            var front = FrontEnd.Create(new FrontEnd.Art { title = _titleArt, panel = _panelArt, button = _buttonArt, detailedPanel = _dayPanelArt }, _night.Input);
            _transitions++;
            _storyPlaying = true;
            int next = 0;
            void PlayNext()
            {
                if (next >= beats.Count)
                {
                    front.Close();
                    _transitions--;
                    _storyPlaying = false;
                    then();
                    return;
                }
                PlayBeat(front, beats[next++], _ => PlayNext());
            }
            PlayNext();
        }

        /// <summary>One story beat on <paramref name="front"/>; Shale's offer pays the bribe and ends the quest if taken.</summary>
        void PlayBeat(FrontEnd front, string id, Action<bool> done)
        {
            var beat = Story.Find(id);
            if (beat == null)
            {
                done(false);
                return;
            }
            (string, string, string, string, string)? offer = null;
            if (beat.offer && State != null && Story.Active(State))
            {
                offer = ($"Take the ${_settings.storyBribe} (the quest ends)", "Refuse", "s_taken_1", "s_refused_1", Story.Shale);
            }
            front.PlayBeat(Story.Picture(id), beat.lines, offer, took =>
            {
                if (took && State != null)
                {
                    Story.TakeBribe(State, _settings.storyBribe);
                    State.lastReport = (State.lastReport ?? "") + $" Shale paid you ${_settings.storyBribe} to forget the cold store.";
                }
                done(took);
            });
        }

        /// <summary>"Night 6 of 10", or on the endless shift "Night 14 (endless shift)".</summary>
        string NightOf(int night) => State != null && State.endless ? $"Night {night} (endless shift)" : $"Night {night} of {_settings.nights}";

        /// <summary>After a lost night on the endless shift: how long it held, and the best.</summary>
        string EndlessRecord() => State != null && State.endless
            ? $"\nThe endless shift held {Count(State.endlessNights, "night")}. Best: {Count(CampaignState.EndlessBest, "night")}." : "";

        static void Reload(CampaignState state)
        {
            CampaignState.Current = state;
            state?.Save();
            Time.timeScale = 1f;
            var scene = SceneManager.GetActiveScene();
#if UNITY_EDITOR
            // Dev scenes aren't in the build settings, so load by path in the Editor.
            UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(scene.path, new LoadSceneParameters(LoadSceneMode.Single));
#else
            SceneManager.LoadScene(scene.buildIndex);
#endif
        }
    }
}
