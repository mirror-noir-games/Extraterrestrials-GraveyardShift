using GraveyardShift.Campaign;
using GraveyardShift.Combat;
using GraveyardShift.Marines;
using GraveyardShift.Sound;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace GraveyardShift.World
{
    /// <summary>
    /// Side tasks: on some nights from night 3, one small job somewhere off the main streets, for the marine you
    /// control (AI marines keep their posts). An arrow points the way; a task left undone lapses at dawn.
    /// The tasks: the supply drop (a crate lands on a landing pad; carry it to the shelter for ammo and money),
    /// stranded colonists (lead them from where they hide to the shelter) and lights out (a breaker trips and the
    /// lamps on its circuit go dark until it's reset). Each has two places, one picked at random each night.
    /// See docs/DESIGN.md, Side tasks.
    /// </summary>
    public partial class SideTasks : MonoBehaviour
    {
        /// <summary>One of the places a task can happen: a landing pad, a hideout or a breaker box.</summary>
        [System.Serializable]
        public class Place
        {
            [Tooltip("Where it is, for the task panel and the morning report (\"by the east fence\", \"in the north-west\").")]
            public string where;
            public Transform point;
            [Tooltip("Lights out only: the lamps on this breaker's circuit.")]
            public Floodlight[] lamps = new Floodlight[0];
        }

        /// <summary>The tasks; PowerCut comes only on its own nights (CampaignState.powerCutNights), never at random.</summary>
        public enum Kind { None, SupplyDrop, Colonists, LightsOut, PowerCut, Quest }

        [Tooltip("The landing pads (the middle, where the supply crate comes down); one is picked each night.")]
        [SerializeField] Place[] _pads = new Place[0];
        [SerializeField] Sprite _crateSprite;
        [Tooltip("Seconds standing at the crate to pick it up.")]
        [SerializeField] float _pickupSeconds = 2f;
        [Tooltip("How close (cells) a marine must be to pick up the crate, and to the shelter's wall to hand it in.")]
        [SerializeField] float _pickupReach = 1.4f, _deliverReach = 2.5f;

        [Header("Stranded colonists")]
        [Tooltip("Where the colonists may hide; one is picked each night.")]
        [SerializeField] Place[] _hideouts = new Place[0];
        [SerializeField] Sprite[] _colonistSprites = new Sprite[0];
        [Tooltip("Seconds standing at the hideout before the colonists come out, and how close to stand.")]
        [SerializeField] float _callSeconds = 2f, _hideoutReach = 2.2f;
        [Tooltip("Colonists' walking speed (cells a second) and the gap between them in the file.")]
        [SerializeField] float _colonistSpeed = 6f, _colonistGap = 1.1f;
        [Tooltip("An alien this close for this long kills a colonist.")]
        [SerializeField] float _biteRange = 0.9f, _biteSeconds = 0.5f;

        [Header("Lights out")]
        [Tooltip("The breaker boxes, each with the lamps on its circuit; one is picked each night.")]
        [SerializeField] Place[] _breakers = new Place[0];
        [SerializeField] float _breakerReach = 2.6f;
        [Tooltip("Power cut: how close (cells, from the generator's edge, on any side) a marine must stand to reset its breaker.")]
        [SerializeField] float _generatorEdgeReach = 1.2f;

        /// <summary>A power cut has the whole colony dark right now: floodlights out, turrets on battery.</summary>
        public static bool PowerCutActive { get; private set; }

        public static SideTasks Instance { get; private set; }

        /// <summary>DEV: tonight's task in the sandbox (-1 = picked at random as usual).</summary>
        public static int DevForce = -1;
        /// <summary>DEV: which of the task's places it happens at (-1 = picked at random as usual).</summary>
        public static int DevPlace = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            DevForce = -1;
            DevPlace = -1;
            PowerCutActive = false;
        }

        /// <summary>Tonight's task (None on most nights).</summary>
        public Kind Current { get; private set; }
        /// <summary>Where the arrow on the HUD points, or null.</summary>
        public Vector2? Target { get; private set; }
        /// <summary>Money earned tonight, added at dawn, and the line for the morning report.</summary>
        public int MoneyEarned { get; private set; }
        /// <summary>Stranded colonists brought to the shelter tonight (they join the colony at dawn).</summary>
        public int ColonistsSaved { get; private set; }
        public string Report { get; private set; } = "";
        /// <summary>Tonight's power cut: "" (none tonight), "pending", "out", "reset" (the breaker was reset) or "self"
        /// (it came back by itself). Read by the balance sim.</summary>
        public string PowerCutResult { get; private set; } = "";
        /// <summary>The power is out and the breaker at the generator is waiting to be reset.</summary>
        public bool BreakerWaiting => Current == Kind.PowerCut && _stage == Stage.OnGround;
        /// <summary>What to do now, for the task panel on the HUD ("" before the task starts and once it's over).</summary>
        public string Objective { get; private set; } = "";
        /// <summary>A second line under the objective (colonists following and safe), or "".</summary>
        public string Detail { get; private set; } = "";
        /// <summary>How the task ended ("" while it runs), when, and whether it went well (green) or not (red).</summary>
        public string Outcome { get; private set; } = "";
        public float OutcomeAt { get; private set; }
        public bool OutcomeGood { get; private set; }

        /// <summary>Bad news worth a toast on the HUD ("SUPPLIES DROPPED", "A COLONIST WAS KILLED"); the rest is on the task panel.</summary>
        public static event System.Action<string> Announced;

        /// <summary>A toast on the HUD from elsewhere (the moon setting, a power cut).</summary>
        public static void Announce(string text) => Announced?.Invoke(text);

        enum Stage { Waiting, OnGround, Carried, Done }

        CampaignSettings _settings;
        Stage _stage;
        SpriteRenderer _crate;
        Marine _carrier;
        float _carrierHealth, _pickup;
        /// <summary>Share of the night when tonight's task starts (random between sideTaskStartFrom and sideTaskStartTo).</summary>
        float _startAt;
        bool _wasCarried;
        /// <summary>Tonight's place for the task (an index into its places).</summary>
        int _place;

        Place[] PlacesOf(Kind kind) => kind switch
        {
            Kind.SupplyDrop => _pads,
            Kind.Colonists => _hideouts,
            Kind.LightsOut => _breakers,
            _ => null,
        };

        /// <summary>Tonight's place, or null (no task, the power cut, or none set up).</summary>
        Place Here
        {
            get
            {
                var places = PlacesOf(Current);
                return places != null && places.Length > 0 ? places[Mathf.Clamp(_place, 0, places.Length - 1)] : null;
            }
        }

        Transform Point => Here?.point;
        string Where => Here?.where ?? "";

        /// <summary>The places a task can happen at (for the DEV row).</summary>
        public int PlaceCount(Kind kind) => PlacesOf(kind)?.Length ?? 0;

        void Finish(string outcome, bool good)
        {
            Objective = Detail = "";
            Outcome = outcome;
            OutcomeAt = Time.time;
            OutcomeGood = good;
        }

        void Awake() => Instance = this;

        /// <summary>The cold store's hatch shows the campaign's state from the day shift on.</summary>
        void Start() => ShowHatch();

        void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
            Marine.Rolled -= OnRolled;
        }

        public static string Describe(Kind kind) => kind switch
        {
            Kind.SupplyDrop => "supply drop",
            Kind.Colonists => "stranded colonists",
            Kind.LightsOut => "lights out",
            Kind.PowerCut => "power cut",
            Kind.Quest => "the cold store",
            _ => "none",
        };

        /// <summary>
        /// Picks tonight's task, if any (a played night only): the power cut on its nights, otherwise maybe one of the
        /// others (not when <paramref name="others"/> is false, as in the campaign sim, whose squad can't do them).
        /// </summary>
        public void Begin(int night, CampaignSettings settings, bool powerCut = false, bool others = true, int questStep = 0)
        {
            BeginQuest();
            _settings = settings;
            Current = Kind.None;
            Target = null;
            Report = "";
            Objective = Detail = Outcome = "";
            _wasCarried = false;
            MoneyEarned = 0;
            ColonistsSaved = 0;
            PowerCutResult = "";
            _stage = Stage.Waiting;
            _pickup = 0f;
            _startAt = Random.Range(settings.sideTaskStartFrom, Mathf.Max(settings.sideTaskStartFrom, settings.sideTaskStartTo));
            Marine.Rolled -= OnRolled;
            Marine.Rolled += OnRolled;
            SetPowerCut(false);
            // Every breaker's lamps on: tonight's breaker is picked below.
            foreach (var breaker in _breakers)
            {
                SetLamps(breaker, true);
            }
            PickTask(night, settings, powerCut, others, questStep);
            ShowHatch();
            int count = PlaceCount(Current);
            _place = count == 0 ? 0 : DevPlace >= 0 ? Mathf.Min(DevPlace, count - 1) : Random.Range(0, count);
        }

        void PickTask(int night, CampaignSettings settings, bool powerCut, bool others, int questStep)
        {
            if (DevForce == (int)Kind.Quest && questStep == 0)
            {
                questStep = DevQuestStep;
            }
            // The story's quest step replaces tonight's side task (and the random power cut).
            if (questStep > 0 && (DevForce < 0 || DevForce == (int)Kind.Quest))
            {
                PickQuest(questStep, settings);
                return;
            }
            if (DevForce >= 0)
            {
                Current = (Kind)Mathf.Clamp(DevForce, 0, (int)Kind.PowerCut);
                if (Current == Kind.PowerCut)
                {
                    _startAt = Random.Range(settings.powerCutFrom, Mathf.Max(settings.powerCutFrom, settings.powerCutTo));
                }
                return;
            }
            // With the generator down there's no power to cut or restore: no power cut, no lights out.
            bool noPower = Generator.Instance != null && Generator.Instance.IsDown;
            if (powerCut && !noPower)
            {
                Current = Kind.PowerCut;
                PowerCutResult = "pending";
                _startAt = Random.Range(settings.powerCutFrom, Mathf.Max(settings.powerCutFrom, settings.powerCutTo));
                return;
            }
            if (!others || night < settings.sideTaskFirstNight)
            {
                return;
            }
            // The first night side tasks can come brings one for sure, and the easiest: a supply drop, so the task
            // panel and its arrow are learned before the harder ones.
            if (night == settings.sideTaskFirstNight)
            {
                Current = Kind.SupplyDrop;
                return;
            }
            float t = Mathf.InverseLerp(settings.sideTaskFirstNight, 9f, night);
            if (Random.value < Mathf.Lerp(settings.sideTaskFirstChance, settings.sideTaskLastChance, t))
            {
                Current = (Kind)Random.Range(1, (int)(noPower ? Kind.LightsOut : Kind.LightsOut + 1));
            }
        }

        void Update()
        {
            var night = NightController.Instance;
            if (Current == Kind.None || night == null || !night.IsCombatActive || _settings == null)
            {
                return;
            }
            if ((Current == Kind.LightsOut || Current == Kind.PowerCut) && _stage != Stage.Done
                && Generator.Instance != null && Generator.Instance.IsDown)
            {
                CancelForBlackout();
                return;
            }
            switch (Current)
            {
                case Kind.SupplyDrop:
                    UpdateSupplyDrop(night);
                    break;
                case Kind.Colonists:
                    UpdateColonists(night);
                    break;
                case Kind.LightsOut:
                    UpdateLightsOut(night);
                    break;
                case Kind.PowerCut when _questStep == 3:
                    UpdateStoryCut(night);
                    break;
                case Kind.PowerCut:
                    UpdatePowerCut(night);
                    break;
                case Kind.Quest:
                    UpdateQuest(night);
                    break;
            }
        }

        // ---------- Supply drop ----------

        void UpdateSupplyDrop(NightController night)
        {
            switch (_stage)
            {
                case Stage.Waiting:
                    Target = null;
                    if (night.Progress >= _startAt && Point != null)
                    {
                        LandCrate(Point.position);
                        // Heard across the colony: the landing falls off only a little with distance.
                        GameAudio.Play(GameAudio.Library?.supplyLand, Point.position);
                    }
                    break;

                case Stage.OnGround:
                {
                    Vector2 crate = _crate.transform.position;
                    Target = crate;
                    Objective = _wasCarried ? "Pick the dropped crate up again" : $"Pick up the crate {Where}";
                    Detail = "";
                    var marine = Controlled(crate);
                    bool near = marine != null && !marine.IsRolling && !marine.Health.IsDead
                        && Vector2.Distance(marine.Position, crate) <= _pickupReach;
                    _pickup = near ? _pickup + Time.deltaTime : 0f;
                    if (near)
                    {
                        Detail = $"Picking up {Mathf.Min(99, Mathf.FloorToInt(_pickup / _pickupSeconds * 100f))}%";
                    }
                    if (_pickup >= _pickupSeconds)
                    {
                        _pickup = 0f;
                        PickUp(marine);
                    }
                    break;
                }

                case Stage.Carried:
                {
                    if (Shelter.Instance != null)
                    {
                        Target = Shelter.Instance.transform.position;
                    }
                    // Dropped when the carrier is no longer yours, dies or is hit (a roll drops it too, see OnRolled).
                    if (_carrier == null || !_carrier.IsControlled || _carrier.Health.IsDead || _carrier.Health.Current < _carrierHealth - 0.01f)
                    {
                        Drop();
                        break;
                    }
                    _carrierHealth = _carrier.Health.Current;
                    _crate.transform.position = _carrier.Position + new Vector2(0f, 0.85f);
                    Objective = "Carry the crate to the shelter";
                    Detail = "No shooting. A roll or a hit drops it";
                    if (Shelter.Instance != null && Vector2.Distance(_carrier.Position, Shelter.Instance.ClosestPoint(_carrier.Position)) <= _deliverReach)
                    {
                        Deliver();
                    }
                    break;
                }

                default:
                    Target = null;
                    break;
            }
        }

        void LandCrate(Vector2 at)
        {
            if (_crate == null)
            {
                var go = new GameObject("Supply Crate");
                go.transform.SetParent(transform, false);
                _crate = go.AddComponent<SpriteRenderer>();
                _crate.sprite = _crateSprite;
                _crate.sortingOrder = 12;
                // A small amber beacon on the crate, so it can be found in the dark.
                var beacon = new GameObject("Beacon").AddComponent<Light2D>();
                beacon.transform.SetParent(go.transform, false);
                beacon.lightType = Light2D.LightType.Point;
                beacon.pointLightOuterRadius = 2.5f;
                beacon.pointLightInnerRadius = 0.3f;
                beacon.intensity = 1.2f;
                beacon.color = new Color(1f, 0.75f, 0.35f);
                beacon.shadowsEnabled = false;
            }
            _crate.transform.position = at;
            _stage = Stage.OnGround;
        }

        void PickUp(Marine marine)
        {
            _carrier = marine;
            _carrierHealth = marine.Health.Current;
            marine.HandsFull = true;
            _stage = Stage.Carried;
            _wasCarried = true;
            GameAudio.Play(GameAudio.Library?.supplyPickup, marine.Position);
        }

        void Drop()
        {
            Vector2 at = _carrier != null ? _carrier.Position : (Vector2)_crate.transform.position;
            if (_carrier != null)
            {
                _carrier.HandsFull = false;
            }
            _carrier = null;
            LandCrate(at);
            GameAudio.Play(GameAudio.Library?.supplyDrop, at);
            Announced?.Invoke("SUPPLIES DROPPED! PICK THEM UP AGAIN");
        }

        void OnRolled(Marine marine)
        {
            if (_stage == Stage.Carried && marine == _carrier)
            {
                Drop();
            }
        }

        void Deliver()
        {
            _carrier.HandsFull = false;
            _carrier = null;
            Destroy(_crate.gameObject);
            _crate = null;
            _stage = Stage.Done;
            Target = null;
            AmmoPool.Rounds += _settings.supplyAmmo;
            MoneyEarned += _settings.supplyMoney;
            Report = $"Supply crate recovered: +${_settings.supplyMoney}, +{_settings.supplyAmmo} ammo. ";
            Finish($"Delivered: +{_settings.supplyAmmo} ammo, +${_settings.supplyMoney}", true);
            GameAudio.Play(GameAudio.Library?.supplyDelivered, Shelter.Instance != null ? (Vector2)Shelter.Instance.transform.position : Vector2.zero);
        }

        // ---------- Stranded colonists ----------

        class Colonist
        {
            public Transform body;
            public float bitten;
        }

        readonly System.Collections.Generic.List<Colonist> _colonists = new();
        readonly System.Collections.Generic.List<Vector2> _trail = new();
        Marine _leader;
        int _lostColonists;

        void UpdateColonists(NightController night)
        {
            // Whichever player is nearer the hideout, or the colonists once they're out.
            Vector2 nearest = _stage == Stage.Carried && _colonists.Count > 0 ? (Vector2)_colonists[_colonists.Count - 1].body.position
                : _leader != null ? _leader.Position : Point != null ? (Vector2)Point.position : Vector2.zero;
            var marine = Controlled(nearest);
            switch (_stage)
            {
                case Stage.Waiting:
                    // Found at the task's start time: from then on the arrow shows where they hide.
                    if (Point == null || night.Progress < _startAt)
                    {
                        Target = null;
                        return;
                    }
                    Target = Point.position;
                    Objective = $"Find the {_settings.strandedColonists} colonists hiding {Where}";
                    Detail = "";
                    bool near = marine != null && !marine.Health.IsDead && Vector2.Distance(marine.Position, Point.position) <= _hideoutReach;
                    _pickup = near ? _pickup + Time.deltaTime : 0f;
                    if (near)
                    {
                        Detail = $"Calling them out {Mathf.Min(99, Mathf.FloorToInt(_pickup / _callSeconds * 100f))}%";
                    }
                    if (_pickup >= _callSeconds)
                    {
                        CallOut(marine);
                    }
                    break;

                case Stage.Carried:
                    UpdateFollowers(marine);
                    break;

                default:
                    Target = null;
                    break;
            }
        }

        void CallOut(Marine marine)
        {
            _colonists.Clear();
            _trail.Clear();
            _lostColonists = 0;
            for (int i = 0; i < _settings.strandedColonists; i++)
            {
                var go = new GameObject("Stranded Colonist");
                go.transform.SetParent(transform, false);
                go.transform.position = (Vector2)Point.position + Random.insideUnitCircle * 0.8f;
                var renderer = go.AddComponent<SpriteRenderer>();
                renderer.sprite = _colonistSprites.Length > 0 ? _colonistSprites[Random.Range(0, _colonistSprites.Length)] : null;
                renderer.sortingOrder = 10;
                _colonists.Add(new Colonist { body = go.transform });
            }
            _leader = marine;
            _trail.Add(marine.Position);
            _stage = Stage.Carried;
            GameAudio.Play(GameAudio.Library?.colonistsFound, Point.position);
        }

        void UpdateFollowers(Marine marine)
        {
            // A new leader when the marine you control comes back to them (after a switch, or if the leader fell).
            if (_leader != null && (!_leader.IsControlled || _leader.Health.IsDead))
            {
                _leader = null;
            }
            if (_leader == null && marine != null && _colonists.Count > 0
                && Vector2.Distance(marine.Position, _colonists[_colonists.Count - 1].body.position) <= _hideoutReach + 1f)
            {
                _leader = marine;
                _trail.Clear();
                for (int i = _colonists.Count - 1; i >= 0; i--)
                {
                    _trail.Add(_colonists[i].body.position);
                }
                _trail.Add(marine.Position);
            }
            if (_leader != null)
            {
                // The leader's path, as breadcrumbs: the colonists walk where the marine walked, so not into walls.
                // One crumb every 0.35 cells, filled in along the way when the marine moved further (a roll).
                Vector2 last = _trail[_trail.Count - 1];
                while (Vector2.Distance(last, _leader.Position) >= 0.35f)
                {
                    last = Vector2.MoveTowards(last, _leader.Position, 0.35f);
                    _trail.Add(last);
                }
                if (_trail.Count > 400)
                {
                    _trail.RemoveRange(0, 100);
                }
                Target = Shelter.Instance != null ? Shelter.Instance.transform.position : null;
                Objective = "Lead the colonists to the shelter";
            }
            else
            {
                Target = _colonists.Count > 0 ? _colonists[_colonists.Count - 1].body.position : null;
                Objective = "Go back to the colonists";
            }

            int steps = Mathf.Max(1, Mathf.RoundToInt(_colonistGap / 0.35f));
            // With the leader at the shelter, the file closes up on them, so everyone gets in.
            bool home = _leader != null && Shelter.Instance != null
                && Vector2.Distance(_leader.Position, Shelter.Instance.ClosestPoint(_leader.Position)) <= _deliverReach + 0.5f;
            for (int i = _colonists.Count - 1; i >= 0; i--)
            {
                var c = _colonists[i];
                Vector2 position = c.body.position;
                if (_leader != null)
                {
                    int index = Mathf.Max(0, _trail.Count - 1 - (home ? 0 : (i + 1) * steps));
                    Vector2 goal = _trail[index];
                    Vector2 next = Vector2.MoveTowards(position, goal, _colonistSpeed * Time.deltaTime);
                    if ((next - position).sqrMagnitude > 0.0001f)
                    {
                        c.body.right = next - position;
                    }
                    c.body.position = next;
                    position = next;
                }
                // An alien next to a colonist kills them.
                c.bitten = Physics2D.OverlapCircle(position, _biteRange, GameLayers.AlienMask) != null ? c.bitten + Time.deltaTime : 0f;
                if (c.bitten >= _biteSeconds)
                {
                    GameAudio.Play(GameAudio.Library?.marineHurt, position);
                    Destroy(c.body.gameObject);
                    _colonists.RemoveAt(i);
                    _lostColonists++;
                    Announced?.Invoke("A COLONIST WAS KILLED!");
                    continue;
                }
                // At the shelter: safe.
                if (Shelter.Instance != null && Vector2.Distance(position, Shelter.Instance.ClosestPoint(position)) <= _deliverReach)
                {
                    Destroy(c.body.gameObject);
                    _colonists.RemoveAt(i);
                    ColonistsSaved++;
                    GameAudio.Play(GameAudio.Library?.supplyDelivered, position);
                }
            }
            Detail = $"Following {(_leader != null ? _colonists.Count : 0)}   Safe {ColonistsSaved}" + (_lostColonists > 0 ? $"   Lost {_lostColonists}" : "");
            if (_colonists.Count == 0)
            {
                _stage = Stage.Done;
                Target = null;
                Finish(ColonistsSaved == 0 ? "All the colonists were killed"
                    : $"{ColonistsSaved} colonist{(ColonistsSaved == 1 ? "" : "s")} safe in the shelter" + (_lostColonists > 0 ? $", {_lostColonists} lost" : ""),
                    ColonistsSaved > 0);
            }
        }

        // ---------- Lights out ----------

        void UpdateLightsOut(NightController night)
        {
            switch (_stage)
            {
                case Stage.Waiting:
                    Target = null;
                    if (night.Progress >= _startAt && Point != null)
                    {
                        SetLamps(Here, false);
                        _stage = Stage.OnGround;
                        GameAudio.Play(GameAudio.Library?.breakerTrip, Point.position);
                    }
                    break;

                case Stage.OnGround:
                {
                    Target = Point.position;
                    Objective = $"Reset the breaker {Where}";
                    Detail = "";
                    var marine = Controlled(Point.position);
                    bool near = marine != null && !marine.Health.IsDead && Vector2.Distance(marine.Position, Point.position) <= _breakerReach;
                    _pickup = near ? _pickup + Time.deltaTime : 0f;
                    if (near)
                    {
                        Detail = $"Resetting {Mathf.Min(99, Mathf.FloorToInt(_pickup / _settings.breakerSeconds * 100f))}%";
                    }
                    if (_pickup >= _settings.breakerSeconds)
                    {
                        SetLamps(Here, true);
                        _stage = Stage.Done;
                        Target = null;
                        MoneyEarned += _settings.lightsOutMoney;
                        Report = $"You reset the breaker {Where}: +${_settings.lightsOutMoney}. ";
                        Finish($"Power back on: +${_settings.lightsOutMoney}", true);
                        GameAudio.Play(GameAudio.Library?.breakerReset, Point.position);
                    }
                    break;
                }

                default:
                    Target = null;
                    break;
            }
        }

        // ---------- Power cut ----------

        float _cutAt;

        /// <summary>
        /// A short calm, then the whole colony goes dark: every floodlight out, turrets at half rate on battery, fewer
        /// aliens coming while it lasts. The marine you control resets the breaker at the generator; otherwise the power
        /// comes back by itself after a while.
        /// </summary>
        void UpdatePowerCut(NightController night)
        {
            var generator = Generator.Instance;
            switch (_stage)
            {
                case Stage.Waiting:
                {
                    Target = null;
                    // The calm before it: nothing new comes for a few seconds.
                    float calm = _settings.powerCutCalmSeconds / Mathf.Max(1f, _settings.NightSeconds(night.NightNumber));
                    Aliens.AlienSpawner.EventScale = night.Progress >= _startAt - calm ? 0f : 1f;
                    if (night.Progress >= _startAt && generator != null)
                    {
                        SetPowerCut(true);
                        _cutAt = Time.time;
                        _pickup = 0f;
                        _stage = Stage.OnGround;
                        PowerCutResult = "out";
                        GameAudio.Play(Either(GameAudio.Library?.powerDown, GameAudio.Library?.breakerTrip), generator.transform.position);
                        Announce("POWER CUT! RESET THE BREAKER AT THE GENERATOR");
                    }
                    break;
                }

                case Stage.OnGround:
                {
                    Target = generator != null ? generator.transform.position : null;
                    Objective = "Reset the breaker at the generator";
                    float left = _settings.powerCutSeconds - (Time.time - _cutAt);
                    Detail = $"Power back by itself in {Mathf.CeilToInt(Mathf.Max(0f, left))} s";
                    // The balance sim has no controlled marine: any marine at the generator resets it (MarineAI sends one).
                    bool near = generator != null && (Squad.DevAutoPlay
                        ? AnyMarineAtGenerator(generator)
                        : ControlledAtGenerator(generator));
                    // A long hold under attack: stepping away (a dive roll, a shove) pauses it instead of starting over.
                    if (near)
                    {
                        _pickup += Time.deltaTime;
                    }
                    if (near || _pickup > 0f)
                    {
                        Detail = $"Resetting {Mathf.Min(99, Mathf.FloorToInt(_pickup / _settings.powerCutResetSeconds * 100f))}%"
                            + (near ? "" : " (paused)");
                    }
                    if (_pickup >= _settings.powerCutResetSeconds)
                    {
                        PowerBack();
                        PowerCutResult = "reset";
                        MoneyEarned += _settings.powerCutMoney;
                        Report = $"You got the power back on after the cut: +${_settings.powerCutMoney}. ";
                        Finish($"Power back on: +${_settings.powerCutMoney}", true);
                    }
                    else if (left <= 0f)
                    {
                        PowerBack();
                        PowerCutResult = "self";
                        Report = "The power came back by itself after the cut. ";
                        Finish("The power came back by itself", false);
                    }
                    break;
                }

                default:
                    Target = null;
                    break;
            }
        }

        /// <summary>The generator blew up during a lights-out or power-cut task: nothing left to reset.</summary>
        void CancelForBlackout()
        {
            bool started = _stage != Stage.Waiting;
            SetPowerCut(false);
            _stage = Stage.Done;
            Target = null;
            if (Current == Kind.PowerCut)
            {
                PowerCutResult = "lost";
            }
            if (started)
            {
                Report = Current == Kind.PowerCut ? "The generator blew up during the power cut. " : $"The lamps {Where} never came back on: the generator blew up. ";
                Finish("No power left to restore", false);
            }
            else
            {
                Objective = Detail = "";
            }
        }

        void PowerBack()
        {
            SetPowerCut(false);
            _stage = Stage.Done;
            Target = null;
            var generator = Generator.Instance;
            if (generator != null)
            {
                GameAudio.Play(Either(GameAudio.Library?.powerUp, GameAudio.Library?.breakerReset), generator.transform.position);
            }
        }

        /// <summary>The first sound if it's set up, else the second (Unity objects don't work with ??).</summary>
        static SoundEffect Either(SoundEffect first, SoundEffect second) => first != null ? first : second;

        static void SetPowerCut(bool cut)
        {
            PowerCutActive = cut;
            Floodlight.Blackout = cut;
            NightSky.PowerOut = cut;
            Aliens.AlienSpawner.EventScale = cut && Instance != null && Instance._settings != null ? Instance._settings.powerCutSpawns : 1f;
        }

        static void SetLamps(Place breaker, bool on)
        {
            if (breaker?.lamps == null)
            {
                return;
            }
            foreach (var lamp in breaker.lamps)
            {
                if (lamp != null)
                {
                    lamp.PowerCut = !on;
                }
            }
        }

        /// <summary>At dawn: an undone task only lapses.</summary>
        public void EndNight()
        {
            EndQuest();
            if (_carrier != null)
            {
                _carrier.HandsFull = false;
            }
            if (Current == Kind.SupplyDrop && _stage != Stage.Done && _stage != Stage.Waiting)
            {
                Report = "The supply crate was left behind. ";
            }
            if (Current == Kind.Colonists && _stage != Stage.Waiting)
            {
                int lost = _lostColonists, left = _colonists.Count;
                Report = (ColonistsSaved > 0 ? $"{ColonistsSaved} stranded colonist{(ColonistsSaved == 1 ? "" : "s")} brought to the shelter. " : "")
                    + (lost > 0 ? $"{lost} of them killed on the way. " : "")
                    + (left > 0 ? $"{left} left behind. " : "");
            }
            if (Current == Kind.LightsOut && _stage == Stage.OnGround)
            {
                Report = $"The lamps {Where} stayed dark all night. ";
            }
            if (Current == Kind.PowerCut && _stage == Stage.OnGround)
            {
                Report = "The power was still out at dawn. ";
            }
            SetPowerCut(false);
            Target = null;
            Objective = Detail = Outcome = "";
        }

        /// <summary>Close enough to reset the breaker: within the reach of the generator's edge, on any side (it's
        /// wider than it is tall, so a reach from its middle only worked from above or below).</summary>
        public bool AtGenerator(Generator generator, Vector2 position)
        {
            var box = generator.GetComponentInChildren<Collider2D>();
            Vector2 edge = box != null ? box.ClosestPoint(position) : (Vector2)generator.transform.position;
            return Vector2.Distance(position, edge) <= _generatorEdgeReach;
        }

        bool AnyMarineAtGenerator(Generator generator)
        {
            foreach (var marine in Marine.Alive)
            {
                if (!marine.Health.IsDead && AtGenerator(generator, marine.Position))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// The living marine a player controls that is nearest to <paramref name="near"/>: in local co-op either
        /// player can do the task, whoever is closer.
        /// </summary>
        static Marine Controlled(Vector2 near)
        {
            Marine best = null;
            float bestDistance = float.MaxValue;
            foreach (var marine in Marine.Alive)
            {
                if (!marine.IsControlled || marine.Health.IsDead)
                {
                    continue;
                }
                float d = (marine.Position - near).sqrMagnitude;
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = marine;
                }
            }
            return best;
        }

        bool ControlledAtGenerator(Generator generator)
        {
            foreach (var marine in Marine.Alive)
            {
                if (marine.IsControlled && !marine.Health.IsDead && AtGenerator(generator, marine.Position))
                {
                    return true;
                }
            }
            return false;
        }
    }
}
