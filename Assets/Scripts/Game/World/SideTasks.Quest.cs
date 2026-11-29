using GraveyardShift.Campaign;
using GraveyardShift.Combat;
using GraveyardShift.Marines;
using GraveyardShift.Sound;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace GraveyardShift.World
{
    /// <summary>
    /// The story's quest steps (Campaign.Story, docs/DESIGN.md Story), one a night in place of the side task:
    /// 1 trace the drain at both breaker boxes, 2 carry Ilić's cutter from the south warehouse to the generator,
    /// 3 cut the cold store's feed at its hatch during the story's power cut, 4 carry the data core from the hatch to the
    /// comms building, 5 keep the transmitter mast standing until dawn. Ilić talks the marine you control through each.
    /// </summary>
    public partial class SideTasks
    {
        [Header("Story quest")]
        [Tooltip("The cold store's hatch by the mine head (step 3 is done here, step 4's data core lies here).")]
        [SerializeField] Transform _hatch;
        [Tooltip("Where the data core lies, on open ground beside the hatch (the hatch's pad blocks its cells).")]
        [SerializeField] Transform _dataCorePoint;
        [Tooltip("The hatch's sprite and its looks as the story goes on (Story.Hatch), and its cold light (frosted or open).")]
        [SerializeField] SpriteRenderer _hatchSprite;
        [SerializeField] Sprite _hatchPlain, _hatchFrosted, _hatchOpen;
        [SerializeField] Light2D _hatchLight;
        [Tooltip("Where Ilić's tool case lies, in front of the south warehouse (step 2).")]
        [SerializeField] Transform _toolCasePoint;
        [SerializeField] Sprite _toolCaseSprite, _dataCoreSprite;
        [Tooltip("The transmitter mast right of the generator (step 5; only there on that night) and its wreck.")]
        [SerializeField] Structure _mast;
        [SerializeField] GameObject _mastWreck;
        [SerializeField] float _hatchReach = 2.6f;

        /// <summary>DEV: the quest step forced with the DEV side task row set to "the cold store".</summary>
        public static int DevQuestStep = 1;

        /// <summary>The quest step tried tonight (0 none) and whether it was done.</summary>
        int _questStep;
        public int QuestStepDone { get; private set; }

        /// <summary>The transmitter mast while it stands on night 10 (AI marines come to defend it), or null.</summary>
        public Structure ActiveMast => _questStep == 5 && _mast != null && _mast.gameObject.activeInHierarchy
            && _stage != Stage.Done && !_mast.GetComponent<Health>().IsDead ? _mast : null;

        bool _mastWatched;

        /// <summary>The title on the task panel: the story's steps show as the cold store, even the power cut.</summary>
        public string Title => _questStep > 0 ? Describe(Kind.Quest) : Describe(Current);

        // Carrying the tool case (step 2) or the data core (step 4).
        SpriteRenderer _item;
        Marine _itemCarrier;
        float _itemCarrierHealth;
        bool _itemWasCarried;
        // Step 1: the breaker boxes read.
        readonly bool[] _read = new bool[2];
        // Step 5: the mast's health warning said, the halfway line said.
        bool _mastHitSaid, _halfSaid, _failSaid;
        /// <summary>A line waiting for the radio to be free (Ilić shouldn't cut a marine off mid-call).</summary>
        string _nextLine;

        void BeginQuest()
        {
            _questStep = 0;
            QuestStepDone = 0;
            _mastHitSaid = _halfSaid = _failSaid = false;
            _nextLine = null;
            _read[0] = _read[1] = false;
            _itemWasCarried = false;
            if (_item != null)
            {
                Destroy(_item.gameObject);
                _item = null;
            }
            ShowMast(false, false);
        }

        void PickQuest(int step, CampaignSettings settings)
        {
            if (step == 3)
            {
                // The story's power cut; with the generator down there's no power to cut, so it waits for another night.
                if (Generator.Instance != null && Generator.Instance.IsDown)
                {
                    return;
                }
                Current = Kind.PowerCut;
                PowerCutResult = "pending";
                _startAt = Random.Range(settings.powerCutFrom, Mathf.Max(settings.powerCutFrom, settings.powerCutTo));
                _questStep = 3;
                return;
            }
            Current = Kind.Quest;
            _questStep = step;
            if (step == 5)
            {
                _startAt = 0f;
                ShowMast(true, false);
                if (_mast != null)
                {
                    var health = _mast.GetComponent<Health>();
                    health.ResetHealth(settings.mastHealth);
                    // Hits on it sound the alarm and call the squad, like the shelter and the generator.
                    if (!_mastWatched)
                    {
                        _mastWatched = true;
                        StructureAlarm.Watch(health, _mast.transform);
                    }
                }
            }
        }

        /// <summary>The hatch as the campaign has it, or as tonight's step needs it (the sandbox's DEV row can force one).</summary>
        void ShowHatch()
        {
            var look = Story.Hatch(CampaignState.Current);
            if (_questStep is 3 or 4)
            {
                look = Story.HatchLook.Frosted;
            }
            else if (_questStep == 5)
            {
                look = Story.HatchLook.Open;
            }
            ShowHatch(look);
        }

        void ShowHatch(Story.HatchLook look)
        {
            if (_hatchSprite != null)
            {
                var sprite = look switch
                {
                    Story.HatchLook.Frosted => _hatchFrosted,
                    Story.HatchLook.Open => _hatchOpen,
                    _ => _hatchPlain,
                };
                if (sprite != null)
                {
                    _hatchSprite.sprite = sprite;
                }
            }
            if (_hatchLight != null)
            {
                _hatchLight.enabled = look is Story.HatchLook.Frosted or Story.HatchLook.Open;
            }
        }

        void ShowMast(bool mast, bool wreck)
        {
            if (_mast != null)
            {
                _mast.gameObject.SetActive(mast);
            }
            if (_mastWreck != null)
            {
                _mastWreck.SetActive(wreck);
            }
        }

        /// <summary>Ilić (or Shale) on the radio: now, cutting off whoever is talking, or when the radio is free.</summary>
        void Say(string line, bool now)
        {
            if (now)
            {
                Radio.Say(line, Story.Speaker(line), 0f, true);
            }
            else
            {
                _nextLine = line;
            }
        }

        void UpdateQuest(NightController night)
        {
            if (_nextLine != null && Radio.Say(_nextLine, Story.Speaker(_nextLine), 0f))
            {
                _nextLine = null;
            }
            switch (_questStep)
            {
                case 1: UpdateDrain(night); break;
                case 2: UpdateCarry(night, _toolCasePoint, _toolCaseSprite, "n_q2", "Ilić's cutter"); break;
                case 4: UpdateCarry(night, _dataCorePoint != null ? _dataCorePoint : _hatch, _dataCoreSprite, "n_q4", "the data core"); break;
                case 5: UpdateMast(night); break;
            }
        }

        // ---------- Step 1: trace the drain ----------

        void UpdateDrain(NightController night)
        {
            switch (_stage)
            {
                case Stage.Waiting:
                    Target = null;
                    if (night.Progress >= _startAt && _breakers.Length >= 2)
                    {
                        _stage = Stage.OnGround;
                        _pickup = 0f;
                        Say("n_q1_start_1", true);
                    }
                    break;

                case Stage.OnGround:
                {
                    // The nearest box not read yet, to whichever player is nearest to one (co-op).
                    Marine marine = null;
                    int next = -1;
                    float best = float.MaxValue;
                    for (int i = 0; i < 2; i++)
                    {
                        var m = Controlled(_breakers[i].point.position);
                        float d = m != null ? Vector2.Distance(m.Position, _breakers[i].point.position) : i;
                        if (!_read[i] && d < best)
                        {
                            best = d;
                            next = i;
                            marine = m;
                        }
                    }
                    var box = _breakers[next];
                    Target = box.point.position;
                    int done = (_read[0] ? 1 : 0) + (_read[1] ? 1 : 0);
                    Objective = $"Check the breaker box {box.where} with the meter";
                    Detail = $"Checked {done} of 2";
                    bool near = marine != null && !marine.Health.IsDead && best <= _breakerReach;
                    _pickup = near ? _pickup + Time.deltaTime : 0f;
                    if (near)
                    {
                        Detail = $"Reading {Mathf.Min(99, Mathf.FloorToInt(_pickup / _settings.storyMeterSeconds * 100f))}%";
                    }
                    if (_pickup >= _settings.storyMeterSeconds)
                    {
                        _pickup = 0f;
                        _read[next] = true;
                        GameAudio.Play(GameAudio.Library?.breakerReset, box.point.position);
                        if (_read[0] && _read[1])
                        {
                            QuestDone("n_q1_done_1", "The power goes under the mine head",
                                "Ilić's meter readings: the missing power goes somewhere under the mine head. ");
                        }
                        else
                        {
                            Say("n_q1_half_1", true);
                        }
                    }
                    break;
                }

                default:
                    Target = null;
                    break;
            }
        }

        void QuestDone(string line, string outcome, string report)
        {
            QuestStepDone = _questStep;
            _stage = Stage.Done;
            Target = null;
            Report = report;
            Finish(outcome, true);
            Say(line, true);
        }

        /// <summary>Dawn with the step not done: Ilić says so (once), and it comes back on a later night.</summary>
        void QuestNotDone(string line, string outcome, string report)
        {
            if (_failSaid)
            {
                return;
            }
            _failSaid = true;
            _stage = Stage.Done;
            Target = null;
            Report = report;
            Finish(outcome, false);
            if (line != null)
            {
                Say(line, true);
            }
        }

        // ---------- Steps 2 and 4: carry something ----------

        void UpdateCarry(NightController night, Transform from, Sprite sprite, string lines, string what)
        {
            if (night.Progress >= 1f && _stage != Stage.Done && _stage != Stage.Waiting)
            {
                DropItemForGood();
                QuestNotDone($"{lines}_fail_1", $"{Capital(what)} didn't get there tonight",
                    $"{Capital(what)} didn't get there before dawn. ");
                return;
            }
            Vector2 goal = _questStep == 2
                ? (Generator.Instance != null ? (Vector2)Generator.Instance.transform.position : Vector2.zero)
                : (_mast != null ? (Vector2)_mast.transform.position : Vector2.zero);
            string goalName = _questStep == 2 ? "the generator" : "the comms building";
            switch (_stage)
            {
                case Stage.Waiting:
                    Target = null;
                    if (night.Progress >= _startAt && from != null)
                    {
                        PlaceItem(sprite, from.position);
                        Say($"{lines}_start_1", true);
                    }
                    break;

                case Stage.OnGround:
                {
                    Vector2 at = _item.transform.position;
                    Target = at;
                    Objective = _itemWasCarried ? $"Pick up {what} again" : _questStep == 2
                        ? "Get Ilić's cutter from the south warehouse" : "Take the data core from the cold store hatch";
                    Detail = "";
                    var marine = Controlled(at);
                    bool near = marine != null && !marine.IsRolling && !marine.Health.IsDead && Vector2.Distance(marine.Position, at) <= _pickupReach;
                    _pickup = near ? _pickup + Time.deltaTime : 0f;
                    if (near)
                    {
                        Detail = $"Picking up {Mathf.Min(99, Mathf.FloorToInt(_pickup / _pickupSeconds * 100f))}%";
                    }
                    if (_pickup >= _pickupSeconds)
                    {
                        _pickup = 0f;
                        _itemCarrier = marine;
                        _itemCarrierHealth = marine.Health.Current;
                        marine.HandsFull = true;
                        _stage = Stage.Carried;
                        _itemWasCarried = true;
                        GameAudio.Play(GameAudio.Library?.supplyPickup, marine.Position);
                        if (_questStep == 4)
                        {
                            ShowHatch(Story.HatchLook.Open);   // the core came out of the store
                        }
                    }
                    break;
                }

                case Stage.Carried:
                {
                    Target = goal;
                    if (_itemCarrier == null || !_itemCarrier.IsControlled || _itemCarrier.Health.IsDead
                        || _itemCarrier.Health.Current < _itemCarrierHealth - 0.01f || _itemCarrier.IsRolling)
                    {
                        DropItem();
                        break;
                    }
                    _itemCarrierHealth = _itemCarrier.Health.Current;
                    _item.transform.position = _itemCarrier.Position + new Vector2(0f, 0.85f);
                    Objective = $"Carry {what} to {goalName}";
                    Detail = "No shooting. A roll or a hit drops it";
                    // Handed in near the generator's wall, as the supply crate at the shelter's.
                    var generatorBox = _questStep == 2 && Generator.Instance != null ? Generator.Instance.GetComponentInChildren<Collider2D>() : null;
                    bool there = _questStep == 2
                        ? generatorBox != null && Vector2.Distance(_itemCarrier.Position, generatorBox.ClosestPoint(_itemCarrier.Position)) <= _deliverReach
                        : Vector2.Distance(_itemCarrier.Position, goal) <= _deliverReach + 1f;
                    if (there)
                    {
                        _itemCarrier.HandsFull = false;
                        _itemCarrier = null;
                        Destroy(_item.gameObject);
                        _item = null;
                        GameAudio.Play(GameAudio.Library?.supplyDelivered, goal);
                        if (_questStep == 2)
                        {
                            QuestDone("n_q2_done_1", "Ilić has her cutter", "You brought Ilić her cutter. ");
                        }
                        else
                        {
                            QuestDone("n_q4_done_1", "The data core is at the comms building",
                                "The cold store's data core is at the comms building; Ilić is copying it. ");
                        }
                    }
                    break;
                }

                default:
                    Target = null;
                    break;
            }
        }

        static string Capital(string s) => s.Length > 0 ? char.ToUpperInvariant(s[0]) + s.Substring(1) : s;

        void PlaceItem(Sprite sprite, Vector2 at)
        {
            if (_item == null)
            {
                var go = new GameObject("Quest Item");
                go.transform.SetParent(transform, false);
                _item = go.AddComponent<SpriteRenderer>();
                _item.sprite = sprite;
                _item.sortingOrder = 12;
                // A cold blue glow, so it can be found in the dark (the supply crate's is amber).
                var glow = new GameObject("Glow").AddComponent<Light2D>();
                glow.transform.SetParent(go.transform, false);
                glow.lightType = Light2D.LightType.Point;
                glow.pointLightOuterRadius = 2.5f;
                glow.pointLightInnerRadius = 0.3f;
                glow.intensity = 1.1f;
                glow.color = new Color(0.55f, 0.85f, 1f);
                glow.shadowsEnabled = false;
            }
            _item.transform.position = at;
            _stage = Stage.OnGround;
        }

        void DropItem()
        {
            Vector2 at = _itemCarrier != null ? _itemCarrier.Position : (Vector2)_item.transform.position;
            if (_itemCarrier != null)
            {
                _itemCarrier.HandsFull = false;
            }
            _itemCarrier = null;
            _item.transform.position = at;
            _stage = Stage.OnGround;
            GameAudio.Play(GameAudio.Library?.supplyDrop, at);
            Announce(_questStep == 2 ? "THE CUTTER WAS DROPPED!" : "THE DATA CORE WAS DROPPED!");
        }

        void DropItemForGood()
        {
            if (_itemCarrier != null)
            {
                _itemCarrier.HandsFull = false;
                _itemCarrier = null;
            }
            if (_item != null)
            {
                Destroy(_item.gameObject);
                _item = null;
            }
        }

        // ---------- Step 3: the story's power cut ----------

        /// <summary>
        /// The power cut, as in <see cref="UpdatePowerCut"/>, but the job is at the cold store hatch: standing there cuts
        /// the store's feed and the power comes back at once. If it comes back by itself first, the step waits for
        /// another night.
        /// </summary>
        void UpdateStoryCut(NightController night)
        {
            if (_nextLine != null && Radio.Say(_nextLine, Story.Speaker(_nextLine), 0f))
            {
                _nextLine = null;
            }
            var generator = Generator.Instance;
            switch (_stage)
            {
                case Stage.Waiting:
                {
                    Target = null;
                    float calm = _settings.powerCutCalmSeconds / Mathf.Max(1f, _settings.NightSeconds(night.NightNumber));
                    Aliens.AlienSpawner.EventScale = night.Progress >= _startAt - calm ? 0f : 1f;
                    if (night.Progress >= _startAt && generator != null && _hatch != null)
                    {
                        SetPowerCut(true);
                        _cutAt = Time.time;
                        _pickup = 0f;
                        _stage = Stage.OnGround;
                        PowerCutResult = "out";
                        GameAudio.Play(Either(GameAudio.Library?.powerDown, GameAudio.Library?.breakerTrip), generator.transform.position);
                        Announce("POWER CUT! GET TO THE HATCH BY THE MINE HEAD");
                        Say("n_q3_start_1", true);
                        _nextLine = "n_q3_shale_1";
                    }
                    break;
                }

                case Stage.OnGround:
                {
                    Target = _hatch.position;
                    Objective = "Cut the cold store's feed at the hatch by the mine head";
                    float left = _settings.powerCutSeconds - (Time.time - _cutAt);
                    Detail = $"Power back by itself in {Mathf.CeilToInt(Mathf.Max(0f, left))} s";
                    bool near = Controlled(_hatch.position) is { } marine && !marine.Health.IsDead
                        && Vector2.Distance(marine.Position, _hatch.position) <= _hatchReach;
                    if (near)
                    {
                        _pickup += Time.deltaTime;
                    }
                    if (near || _pickup > 0f)
                    {
                        Detail = $"Cutting {Mathf.Min(99, Mathf.FloorToInt(_pickup / _settings.storyCutSeconds * 100f))}%" + (near ? "" : " (paused)");
                    }
                    if (_pickup >= _settings.storyCutSeconds)
                    {
                        PowerBack();
                        PowerCutResult = "reset";
                        _nextLine = null;
                        QuestDone("n_q3_done_1", "Feed cut: the lights are back",
                            "You cut the cold store's feed under the mine head, and the lights came back. ");
                    }
                    else if (left <= 0f)
                    {
                        PowerBack();
                        PowerCutResult = "self";
                        _nextLine = null;
                        QuestNotDone("n_q3_fail_1", "The power came back first",
                            "The power came back by itself before you cut the cold store's feed. ");
                    }
                    break;
                }

                default:
                    Target = null;
                    break;
            }
        }

        // ---------- Step 5: hold the mast ----------

        void UpdateMast(NightController night)
        {
            if (_mast == null || _stage == Stage.Done)
            {
                Target = null;
                return;
            }
            if (_stage == Stage.Waiting)
            {
                _stage = Stage.OnGround;
                // After the night's opening call.
                _nextLine = "n_q5_start_1";
            }
            Target = _mast.transform.position;
            var health = _mast.GetComponent<Health>();
            if (health.IsDead)
            {
                ShowMast(false, true);
                GameAudio.Play(GameAudio.Library?.turretDestroyed, _mast.transform.position);
                Announce("THE MAST IS DOWN!");
                _nextLine = null;
                QuestNotDone("n_q5_fail_1", "The mast fell: the upload was lost",
                    "The transmitter mast fell before the upload was done. ");
                return;
            }
            float upload = night.Progress;
            Objective = "Keep the mast by the generator standing";
            Detail = $"Upload {Mathf.FloorToInt(upload * 100f)}%   Mast {Mathf.CeilToInt(health.Fraction * 100f)}%";
            if (!_mastHitSaid && health.Fraction < 0.75f)
            {
                _mastHitSaid = true;
                Say("n_q5_hit_1", true);
            }
            else if (!_halfSaid && upload >= 0.5f)
            {
                _halfSaid = true;
                Say("n_q5_half_1", false);
            }
            if (upload >= 1f)
            {
                QuestDone("n_q5_done_1", "Upload done: the files are out",
                    "The upload finished at dawn: the ship has every file on the cold store. ");
            }
        }

        void EndQuest()
        {
            DropItemForGood();
            if (_questStep == 1 && _stage == Stage.OnGround)
            {
                Report = "Ilić's readings weren't finished. ";
            }
        }
    }
}
