using GraveyardShift.Sound;
using GraveyardShift.World;
using UnityEngine;

namespace GraveyardShift.Marines
{
    /// <summary>
    /// Runs a marine while the player controls someone else: follow its order (patrol the post, guard the shelter or
    /// the generator, follow the player, hold a spot), stop and shoot the nearest alien in sight, and radio for help
    /// when overrun or badly hurt. On its post it also helps on its own: when its gate has been quiet for a while and
    /// the shelter or generator is being hit, or a squadmate calls for help, the nearest such marine goes there and
    /// comes back once it's quiet (or when aliens reach its own gate).
    /// </summary>
    [RequireComponent(typeof(Marine))]
    public class MarineAI : MonoBehaviour
    {
        [SerializeField] float _engageRange = 12f;
        [Tooltip("Random aim error in degrees, so AI marines are a little worse shots than the player.")]
        [SerializeField] float _aimError = 4f;
        [SerializeField] float _helpRadius = 4f;
        [Tooltip("This many aliens within the help radius makes the marine call for help.")]
        [SerializeField] int _helpAlienCount = 3;
        [SerializeField] float _postTolerance = 0.4f;
        [Tooltip("While fighting, a marine further than this from the post walks back toward it.")]
        [SerializeField] float _leash = 3f;
        [SerializeField] Vector2 _patrolPause = new(1f, 2.5f);
        [Tooltip("Only fire once the marine has turned this close (degrees) to its target.")]
        [SerializeField] float _fireAngle = 20f;
        [Tooltip("Shortest gap, in seconds, between two radio calls for help from this marine.")]
        [SerializeField] float _helpCallCooldown = 6f;

        Marine _marine;
        Post _assignedPost;
        Vector2 _post;
        int _patrolLeg;
        float _pauseUntil = -1f;
        Collider2D _target;
        Aliens.Alien _targetAlien;
        float _holdFireUntil;
        Aliens.Alien _helpAlien;
        /// <summary>What the marine is doing, for the dev overlay.</summary>
        public string DebugState { get; private set; } = "";
        /// <summary>How many marines are shooting at each alien, so the squad spreads its fire.</summary>
        static readonly System.Collections.Generic.Dictionary<Aliens.Alien, int> s_claims = new();
        float _retargetAt;
        int _aliensClose;
        readonly Collider2D[] _nearby = new Collider2D[96];
        ContactFilter2D _alienFilter;

        float _nextHelpCall;

        public enum Order { Post, GuardShelter, GuardGenerator, Follow, Hold }

        [Header("Dodging")]
        [Tooltip("Chance an AI marine rolls away from a Leaper winding up at them or a Spitter's glob.")]
        [SerializeField, Range(0f, 1f)] float _dodgeChance = 0.6f;

        [Header("Weapons")]
        [Tooltip("Fire the grenade launcher into a bunch of at least this many aliens, or at a Bruiser on its own.")]
        [SerializeField] int _grenadeCluster = 3;
        [Tooltip("Closest a grenade may land to the marine (and to any other marine).")]
        [SerializeField] float _grenadeSafeDistance = 4f;
        [Tooltip("Seconds between two weapon swaps.")]
        [SerializeField] float _swapCooldown = 3f;
        [Tooltip("Aliens closer than this make the marine take the short-range weapon (shotgun, flamethrower).")]
        [SerializeField] float _closeRange = 5f;

        float _nextGrenadeCheck, _nextSwap;

        [Header("Orders and helping")]
        [SerializeField] float _guardLeash = 4f;
        [SerializeField] float _followLeash = 4f;
        [SerializeField] float _holdLeash = 2f;
        [SerializeField] float _helpLeash = 5f;
        [Tooltip("Seconds the marine's own gate must be quiet before it leaves to help.")]
        [SerializeField] float _quietBeforeHelping = 3f;
        [Tooltip("Seconds of quiet at the trouble spot before the helper walks back.")]
        [SerializeField] float _quietBeforeReturning = 6f;
        [Tooltip("How far from a building's wall a guard stands, so it can shoot in many directions.")]
        [SerializeField] float _guardDistance = 4.5f;
        [Tooltip("A guard with nothing to shoot walks round its building: seconds it stops at each of 8 spots.")]
        [SerializeField] float _guardPatrolStop = 4f;

        int _guardWaypoint;
        float _guardArrivedAt = -1f;
        bool _guardPatrolling;

        [Header("Turrets")]
        [Tooltip("With its gate's turret working, a marine on post patrols this share of the way from the gate toward "
            + "the nearest building (shelter or generator) in quiet moments.")]
        [SerializeField, Range(0f, 1f)] float _roveShare = 0.5f;
        [Tooltip("Another marine within this many cells of a turret in danger is already looking after it.")]
        [SerializeField] float _turretCoveredWithin = 8f;
        [Tooltip("How far from a turret a marine defending it stands.")]
        [SerializeField] float _turretStandOff = 3f;

        /// <summary>A turret below this share of health while being hit is in danger (one with a Bruiser at it always is).</summary>
        const float TurretDangerBelow = 0.6f;

        BuildSpot _gateSpot;
        Vector2? _rovePoint;
        bool _fighting, _gateBusy;
        float _nextGateScan;
        World.Turret _helpTurret;

        [Header("Keeping distance")]
        [Tooltip("Aliens closer than this (cells) make a fighting marine back off while it keeps shooting.")]
        [SerializeField] float _keepAway = 3.5f;
        [Tooltip("The same with a short-range weapon (shotgun, flamethrower), which needs them closer.")]
        [SerializeField] float _keepAwayClose = 2f;
        [Tooltip("How far past its order's leash a marine may back off.")]
        [SerializeField] float _backOffLeash = 5f;
        [Tooltip("How far (cells) outside an acid puddle a marine stays.")]
        [SerializeField] float _acidMargin = 0.6f;

        public Order CurrentOrder { get; private set; } = Order.Post;
        /// <summary>On its own errand to help at the shelter, the generator or a squadmate.</summary>
        public bool Helping => _helpKey != null;
        /// <summary>A short word for the squad card: the order, or HELPING.</summary>
        public string StatusText => Helping ? "HELPING" : CurrentOrder switch
        {
            Order.GuardShelter => "SHELTER",
            Order.GuardGenerator => "GENERATOR",
            Order.Follow => "FOLLOW",
            Order.Hold => "HOLD",
            _ => "POST",
        };

        Vector2 _orderPoint;
        int _nearbyCount;
        readonly Collider2D[] _attackers = new Collider2D[32];
        float _sidestepUntil;
        Vector2 _sidestep;
        object _helpKey;
        Marine _helpMate;
        Transform _helpStructure;
        float _gateQuietSince = -1f, _troubleQuietSince = -1f, _nextHelpScan;
        /// <summary>Who is already on the way to each trouble spot, so only one goes.</summary>
        static readonly System.Collections.Generic.Dictionary<object, MarineAI> s_responders = new();

        public bool IsCallingForHelp { get; private set; }

        /// <summary>A marine radioed for help (with their post's name, or null), for the radio voices.</summary>
        public static event System.Action<Marine, string> CalledForHelp;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetCalledForHelp()
        {
            CalledForHelp = null;
            s_responders.Clear();
            s_claims.Clear();
            // Claims on aliens destroyed outside the pools (Grabbers) are dropped with the scene after every night.
            UnityEngine.SceneManagement.SceneManager.sceneUnloaded -= ClearClaims;
            UnityEngine.SceneManagement.SceneManager.sceneUnloaded += ClearClaims;
        }

        static void ClearClaims(UnityEngine.SceneManagement.Scene scene) => s_claims.Clear();

        /// <summary>Gives this marine an order (from the order menu); it answers on the radio.</summary>
        /// <summary>Which player a Follow order follows (local co-op: the one who gave it; 0 in single player).</summary>
        public int FollowPlayer { get; set; }

        public void GiveOrder(Order order, bool announce = true)
        {
            StopHelping(false);
            CurrentOrder = order;
            _guardWaypoint = Random.Range(0, 8);
            _guardArrivedAt = -1f;
            Vector2 position = _marine.Position;
            _orderPoint = order switch
            {
                Order.GuardShelter => GuardSpot(Shelter.Instance != null ? Shelter.Instance.transform : null, s => Shelter.Instance.ClosestPoint(s)),
                Order.GuardGenerator when GeneratorDown => GuardSpot(Shelter.Instance != null ? Shelter.Instance.transform : null, s => Shelter.Instance.ClosestPoint(s)),
                Order.GuardGenerator => GuardSpot(Generator.Instance != null ? Generator.Instance.transform : null, GeneratorClosest),
                Order.Hold => position,
                _ => _post,
            };
            if (announce)
            {
                Radio.Say(order switch
                {
                    Order.GuardShelter => "o_shelter",
                    Order.GuardGenerator => "o_generator",
                    Order.Follow => "o_follow",
                    Order.Hold => "o_hold",
                    _ => "o_post",
                }, _marine.DisplayName, 0f, true);
            }
        }

        static Vector2 GeneratorClosest(Vector2 from)
        {
            var collider = Generator.Instance.GetComponentInChildren<Collider2D>();
            return collider != null ? collider.ClosestPoint(from) : (Vector2)Generator.Instance.transform.position;
        }

        /// <summary>A spot just outside a building on the side facing this marine's gate.</summary>
        Vector2 GuardSpot(Transform building, System.Func<Vector2, Vector2> closest)
        {
            if (building == null)
            {
                return _post;
            }
            Vector2 edge = closest(_post);
            Vector2 outward = edge - (Vector2)building.position;
            return edge + (outward.sqrMagnitude > 0.001f ? outward.normalized : Vector2.down) * _guardDistance;
        }

        /// <summary>The building an order guards (the shelter or the generator), or null. Once the generator is
        /// destroyed, its guards look after the shelter instead.</summary>
        static Component GuardedBuilding(Order order) => Guarding(order) switch
        {
            Order.GuardShelter => Shelter.Instance,
            Order.GuardGenerator => Generator.Instance,
            _ => null,
        };

        /// <summary>The generator has been destroyed tonight (or wasn't rebuilt): nothing left there to guard.</summary>
        static bool GeneratorDown => Generator.Instance != null && Generator.Instance.IsDown;

        /// <summary>The order as it is played: Guard Generator acts as Guard Shelter once the generator is gone.</summary>
        static Order Guarding(Order order) => order == Order.GuardGenerator && GeneratorDown ? Order.GuardShelter : order;

        /// <summary>
        /// A guard with nothing at its building walks round it: 8 spots a guard distance out from the walls (those on
        /// open ground), stopping a few seconds at each. Each order starts at a random spot.
        /// </summary>
        Vector2 GuardPatrolPoint(Component building, Vector2 position)
        {
            var collider = building != null ? building.GetComponentInChildren<Collider2D>() : null;
            var grid = ColonyGrid.Instance;
            if (collider == null)
            {
                return _orderPoint;
            }
            Vector2 centre = collider.bounds.center;
            for (int tries = 0; tries < 8; tries++)
            {
                float angle = (_guardWaypoint + tries) * Mathf.PI / 4f;
                Vector2 direction = new(Mathf.Cos(angle), Mathf.Sin(angle));
                Vector2 point = collider.ClosestPoint(centre + direction * 50f) + direction * _guardDistance;
                if (grid != null && !grid.IsWalkable(grid.WorldToCell(point)))
                {
                    continue;
                }
                if (tries > 0)
                {
                    _guardWaypoint = (_guardWaypoint + tries) % 8;
                    _guardArrivedAt = -1f;
                }
                // At the spot: wait, then on to the next.
                if ((position - point).sqrMagnitude < 1f)
                {
                    if (_guardArrivedAt < 0f)
                    {
                        _guardArrivedAt = Time.time;
                    }
                    else if (Time.time - _guardArrivedAt >= _guardPatrolStop)
                    {
                        _guardWaypoint = (_guardWaypoint + 1) % 8;
                        _guardArrivedAt = -1f;
                    }
                }
                return point;
            }
            return _orderPoint;
        }

        float _nextAttackScan;
        Vector2? _attackedSide;

        /// <summary>
        /// A spot just outside the guarded building, on the side where an alien is at it (the attacker nearest this
        /// marine), or null when nothing is. Rescanned a few times a second.
        /// </summary>
        Vector2? AttackedSide(bool shelter)
        {
            if (Time.time < _nextAttackScan)
            {
                return _attackedSide;
            }
            _nextAttackScan = Time.time + 0.3f;
            _attackedSide = null;
            Component building = shelter ? Shelter.Instance : Generator.Instance;
            var collider = building != null ? building.GetComponentInChildren<Collider2D>() : null;
            if (collider == null)
            {
                return null;
            }
            Vector2 centre = collider.bounds.center;
            float reach = collider.bounds.extents.magnitude + 2.5f;
            int count = Physics2D.OverlapCircle(centre, reach, _alienFilter, _attackers);
            Vector2 position = _marine.Position;
            float best = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                Vector2 alien = _attackers[i].transform.position;
                Vector2 edge = collider.ClosestPoint(alien);
                if ((alien - edge).magnitude > 2.5f)
                {
                    continue;   // near, but not at the building
                }
                float distance = (alien - position).sqrMagnitude;
                if (distance < best)
                {
                    best = distance;
                    Vector2 outward = edge - centre;
                    _attackedSide = edge + (outward.sqrMagnitude > 0.001f ? outward.normalized : Vector2.down) * (_guardDistance - 1f);
                }
            }
            return _attackedSide;
        }

        /// <summary>Where the marine stands for its order or errand, and how far it may stray from there to fight.</summary>
        (Vector2 point, float leash) Anchor()
        {
            _guardPatrolling = false;
            if (Helping)
            {
                if (_helpAlien != null)
                {
                    // Chasing a carrier or a digger: close enough to shoot it.
                    return (_helpAlien.transform.position, Mathf.Min(_marine.Weapon.Data.range * 0.6f, 7f));
                }
                if (_helpTurret != null)
                {
                    return (_orderPoint, _helpLeash);
                }
                if (_helpStructure != null)
                {
                    // Round to whichever side of the building is being hit, so it isn't between the marine and the attacker.
                    bool shelter = Shelter.Instance != null && _helpStructure == Shelter.Instance.transform;
                    var hit = AttackedSide(shelter);
                    if (hit != null)
                    {
                        return (hit.Value, 2f);
                    }
                    // Nothing at it right now: round the building until it's quiet long enough to go back.
                    _guardPatrolling = true;
                    return (GuardPatrolPoint(shelter ? Shelter.Instance : Generator.Instance, _marine.Position), _guardLeash);
                }
                Vector2 spot = _helpMate != null ? _helpMate.Position : _orderPoint;
                return (spot, _helpLeash);
            }
            switch (CurrentOrder)
            {
                case Order.GuardShelter:
                case Order.GuardGenerator:
                    // Go round to whichever side of the building is being hit; otherwise walk round it.
                    var attacked = AttackedSide(Guarding(CurrentOrder) == Order.GuardShelter);
                    if (attacked != null)
                    {
                        return (attacked.Value, 2f);
                    }
                    _guardPatrolling = true;
                    return (GuardPatrolPoint(GuardedBuilding(CurrentOrder), _marine.Position), _guardLeash);
                case Order.Hold:
                    return (_orderPoint, _holdLeash);
                case Order.Follow:
                    return (FollowPoint(), _followLeash);
                default:
                    // Roving: fight from wherever on the line the marine is, rather than walking back to the gate.
                    return Roving ? (ClosestOnSegment(_post, RovePoint(), _marine.Position), _leash) : (_post, _leash);
            }
        }

        /// <summary>A little behind the marine you control; two followers stand side by side.</summary>
        Vector2 FollowPoint()
        {
            var leader = Marine.Alive.Count > 0 ? FindLeader(FollowPlayer) : null;
            if (leader == null)
            {
                return _marine.Position;
            }
            int index = 0, count = 0;
            foreach (var other in Marine.Alive)
            {
                var ai = other.GetComponent<MarineAI>();
                if (other == leader || ai == null || ai.CurrentOrder != Order.Follow || ai.Helping)
                {
                    continue;
                }
                if (other == _marine)
                {
                    index = count;
                }
                count++;
            }
            Vector2 back = -leader.Facing.normalized;
            Vector2 side = new(-back.y, back.x);
            float offset = count > 1 ? (index - (count - 1) / 2f) * 1.4f : 0f;
            return leader.Position + back * 2.2f + side * offset;
        }

        /// <summary>The marine that player controls, or else any controlled marine (the other player's).</summary>
        static Marine FindLeader(int player)
        {
            Marine any = null;
            foreach (var marine in Marine.Alive)
            {
                if (!marine.IsControlled)
                {
                    continue;
                }
                if (marine.ControlledBy == player)
                {
                    return marine;
                }
                any ??= marine;
            }
            return any;
        }

        float SightScale => _marine.SightScale;

        TraitList.Trait PanicTrait => _marine.Strength != null && _marine.Strength.panicsAlone ? _marine.Strength : _marine.Flaw;

        /// <summary>A marine who panics alone, with no other living marine within the trait's radius.</summary>
        public bool Panicking
        {
            get
            {
                if (!_marine.PanicsAlone)
                {
                    return false;
                }
                float radius = PanicTrait.panicRadius;
                foreach (var other in Marine.Alive)
                {
                    if (other != _marine && (other.Position - _marine.Position).sqrMagnitude < radius * radius)
                    {
                        return false;
                    }
                }
                return true;
            }
        }

        void Awake()
        {
            _marine = GetComponent<Marine>();
            _post = transform.position;
            _alienFilter = new ContactFilter2D { useLayerMask = true, layerMask = GameLayers.AlienMask };
        }

        public void SetPost(Post post)
        {
            _assignedPost = post;
            _post = post.Position;
            _gateSpot = null;
            _rovePoint = null;
        }

        /// <summary>The end of the patrol line the marine is walking to, or the post itself. While roving, the line
        /// runs from the gate to the rove point.</summary>
        Vector2 PatrolPoint => Roving
            ? (_patrolLeg == 0 ? _post : RovePoint())
            : _assignedPost == null || _assignedPost.PatrolOffset == Vector2.zero
                ? _post
                : _post + _assignedPost.PatrolOffset * (_patrolLeg == 0 ? 1f : -1f);

        /// <summary>On post at a gate whose turret is built and working: the turret holds the gate, so the marine is
        /// freer (patrols toward the buildings when it's quiet, answers trouble at once, and stays on an errand while
        /// the gate is busy).</summary>
        bool TurretHoldsGate
        {
            get
            {
                if (CurrentOrder != Order.Post || _assignedPost == null)
                {
                    return false;
                }
                if (_gateSpot == null)
                {
                    _gateSpot = BuildSpot.Named(_assignedPost.DisplayName);
                }
                return _gateSpot != null && _gateSpot.HasWorkingTurret;
            }
        }

        /// <summary>Patrolling the long line toward the buildings: the gate's turret is working and no aliens are at the gate.</summary>
        bool Roving => TurretHoldsGate && !_gateBusy && !Helping;

        /// <summary>The far end of the long patrol line: part of the way from the gate to the nearer of the shelter and
        /// the generator, on open ground.</summary>
        Vector2 RovePoint()
        {
            if (_rovePoint != null)
            {
                return _rovePoint.Value;
            }
            Vector2 target = _post;
            float best = float.MaxValue;
            void Consider(Vector2 centre)
            {
                float distance = (centre - _post).sqrMagnitude;
                if (distance < best)
                {
                    best = distance;
                    target = centre;
                }
            }
            if (Shelter.Instance != null)
            {
                Consider(Shelter.Instance.Bounds.center);
            }
            var generator = Generator.Instance != null && !GeneratorDown ? Generator.Instance.GetComponentInChildren<Collider2D>() : null;
            if (generator != null)
            {
                Consider(generator.bounds.center);
            }
            var grid = ColonyGrid.Instance;
            Vector2 point = _post;
            for (float t = _roveShare; t > 0.04f; t -= 0.05f)
            {
                Vector2 candidate = Vector2.Lerp(_post, target, t);
                if (grid == null || grid.IsWalkable(grid.WorldToCell(candidate)))
                {
                    point = candidate;
                    break;
                }
            }
            _rovePoint = point;
            return point;
        }

        static Vector2 ClosestOnSegment(Vector2 a, Vector2 b, Vector2 p)
        {
            Vector2 ab = b - a;
            float length = ab.sqrMagnitude;
            return length < 0.0001f ? a : a + ab * Mathf.Clamp01(Vector2.Dot(p - a, ab) / length);
        }

        [Tooltip("Aliens within the shove's reach that make the marine shove.")]
        [SerializeField] int _shoveCrowd = 3;

        void Update()
        {
            var night = NightController.Instance;
            if (_marine.IsControlled || _marine.Health.IsDead || night == null || !night.MarinesCanAct)
            {
                IsCallingForHelp = false;
                SetTarget(null);
                if (!_marine.IsControlled)
                {
                    _marine.SetMove(Vector2.zero);
                    _marine.Weapon.SetBraced(false);
                }
                return;
            }

            Vector2 position = _marine.Position;
            if (Dodge(position))
            {
                return;
            }
            // Swarmed: shove them off (three or more aliens within reach).
            if (_marine.Shove.Ready && Aliens.Alien.CountNear(position, Shove.Reach) >= _shoveCrowd)
            {
                _marine.Shove.TryShove();
            }
            if (Squad.DevAutoPlay)
            {
                TryFlare(position);
            }
            if (Time.time >= _retargetAt)
            {
                _retargetAt = Time.time + 0.15f;
                SetTarget(FindTarget(position));
            }
            bool fighting = _target != null && _target.gameObject.activeInHierarchy;
            _fighting = fighting;
            if (Time.time >= _nextGateScan)
            {
                _nextGateScan = Time.time + 0.3f;
                _gateBusy = Physics2D.OverlapCircle(_post, _engageRange, GameLayers.AlienMask) != null;
            }
            UpdateHelping(position, fighting, night);
            var (anchor, leash) = Anchor();

            Vector2 acid = Aliens.Acid.PuddlePush(position, _acidMargin);
            if (Time.time < _sidestepUntil)
            {
                // Stepping out of a glob's path (when a roll wasn't on).
                _marine.SetMove(_sidestep);
            }
            else if (Squad.DevAutoPlay && BreakerRunner(position) == this)
            {
                // The balance sim's stand-in for you: run to the generator and hold there until the breaker is reset.
                Vector2 edge = GeneratorClosest(position);
                Vector2 outward = edge - (Vector2)Generator.Instance.transform.position;
                Vector2 spot = edge + (outward.sqrMagnitude > 0.001f ? outward.normalized : Vector2.down) * 0.6f;
                if (!World.SideTasks.Instance.AtGenerator(Generator.Instance, position))
                {
                    MoveTo(position, spot, 0.2f);
                }
                else
                {
                    _marine.SetMove(acid);
                }
            }
            else if (fighting)
            {
                // Keep a healthy distance while shooting: back off from aliens that get close (toward the shelter, the
                // generator or a squadmate where that's the way away), out of any acid; otherwise hold still to shoot,
                // unless pushed too far from where the order puts the marine.
                Vector2 back = BackOff(position, anchor, leash);
                if (back != Vector2.zero || acid != Vector2.zero)
                {
                    Vector2 move = back + acid * 1.5f;
                    _marine.SetMove(move.normalized * Mathf.Clamp(move.magnitude, 0.6f, 1f));
                }
                else if (Vector2.Distance(position, anchor) > leash)
                {
                    MoveTo(position, anchor);
                }
                else
                {
                    _marine.SetMove(Vector2.zero);
                }
            }
            else if (acid != Vector2.zero && Aliens.Acid.InPuddle(position))
            {
                _marine.SetMove(acid.normalized);
            }
            else if (CurrentOrder == Order.Post && !Helping)
            {
                Patrol(position);
            }
            else
            {
                // Following keeps a little slack so the marine doesn't shuffle at every step you take.
                MoveTo(position, anchor, CurrentOrder == Order.Follow && !Helping ? 1.2f : _postTolerance);
            }

            if (fighting)
            {
                Vector2 to = LeadPoint(position) - position;
                PickWeapon(to.magnitude);
                TryGrenade(position);
                TryFireLine(position, to);
                // Brace the machine gun for targets further off, when nothing is close and it isn't stepping aside.
                _marine.Weapon.SetBraced(_marine.Weapon.HasBrace && to.magnitude > _braceFrom && Time.time >= _sidestepUntil
                    && Aliens.Alien.CountNear(position, _braceClear) == 0);
                _marine.SetAim(to);
                // Only pull the trigger in range (so short-range weapons don't waste ammo) and once turned toward it.
                SwapInsteadOfReloading(to.magnitude);
                if (!_marine.IsRolling && Time.time >= _holdFireUntil && to.magnitude <= _marine.Weapon.Data.range * 0.95f && Vector2.Angle(_marine.Facing, to) <= _fireAngle)
                {
                    float error = _aimError * _marine.AimErrorScale * (Panicking ? PanicTrait.panicAimError : 1f);
                    Vector2 shot = Quaternion.Euler(0f, 0f, Random.Range(-error, error)) * to.normalized;
                    _marine.Weapon.TryFire(shot);
                }
            }
            else
            {
                _marine.Weapon.SetBraced(false);
                TopUp();
            }
            DebugState = Describe(fighting);

            bool hurt = _marine.Health.Fraction < 0.4f && Time.time - _marine.LastDamagedAt < 3f;
            bool wasCalling = IsCallingForHelp;
            // Panicking marines (no one near) call for help at fewer aliens.
            IsCallingForHelp = _aliensClose >= (Panicking ? Mathf.Max(1, _helpAlienCount - 1) : _helpAlienCount) || hurt;
            if (IsCallingForHelp && !wasCalling && night.IsCombatActive && Time.time >= _nextHelpCall)
            {
                _nextHelpCall = Time.time + _helpCallCooldown;
                GameAudio.Play(GameAudio.Library?.alarmHelp, position, World.NightConditions.HelpVolume);
                CalledForHelp?.Invoke(_marine, _assignedPost != null ? _assignedPost.DisplayName : null);
            }
        }

        /// <summary>
        /// Automatic helping, only on Post: leave a quiet gate for the nearest trouble nobody is answering yet, and walk
        /// back once it's quiet there, or at once when aliens come to the marine's own gate.
        /// </summary>
        void UpdateHelping(Vector2 position, bool fighting, NightController night)
        {
            if (!night.IsCombatActive || CurrentOrder == Order.Follow || CurrentOrder == Order.Hold)
            {
                StopHelping(false);
                return;
            }
            if (CurrentOrder != Order.Post)
            {
                UpdateGuardHelping(fighting);
                return;
            }
            if (Helping)
            {
                bool mateGone = (_helpMate != null && (_helpMate.Health.IsDead || _helpMate.IsControlled))
                    || (_helpAlien != null && (!_helpAlien.isActiveAndEnabled || (!_helpAlien.Carrying && !_helpAlien.IsDigging)))
                    || (_helpTurret != null && _helpTurret.IsDestroyed)
                    // The mast fell (or the night's story task is over): nothing left there to defend.
                    || (_helpStructure != null && _helpStructure == s_mastHelped && Mast == null);
                // A shelter or generator in real danger keeps its helper even while the helper's own gate is busy.
                bool holdBuilding = _helpStructure != null
                    && ((Shelter.Instance != null && _helpStructure == Shelter.Instance.transform && ShelterInDanger())
                        || (Generator.Instance != null && _helpStructure == Generator.Instance.transform && GeneratorInDanger())
                        || (Mast != null && _helpStructure == Mast.transform && MastInDanger()));
                // So does a colonist being carried off: the chase goes on until the Grabber is dead or gone.
                bool holdChase = _helpAlien != null && _helpAlien.Carrying;
                // A gate with a working turret is held by the turret, so the errand goes on unless that turret is in danger.
                bool gateBusy = !holdBuilding && !holdChase && (TurretHoldsGate
                    ? _gateSpot.Turret != _helpTurret && TurretInDanger(_gateSpot.Turret)
                    : Physics2D.OverlapCircle(_post, _engageRange * 0.6f, GameLayers.AlienMask) != null);
                bool troubleQuiet = _helpAlien != null ? false : _helpMate != null
                    ? !_helpMate.GetComponent<MarineAI>().IsCallingForHelp
                    : Time.time - StructureAlarm.LastHitAt(_helpTurret != null ? _helpTurret.transform : _helpStructure) > 2f;
                if (!troubleQuiet || fighting)
                {
                    _troubleQuietSince = -1f;
                }
                else if (_troubleQuietSince < 0f)
                {
                    _troubleQuietSince = Time.time;
                }
                if (mateGone || gateBusy || (_troubleQuietSince >= 0f && Time.time - _troubleQuietSince >= _quietBeforeReturning))
                {
                    StopHelping(true);
                }
                return;
            }

            // Is the marine's own gate quiet? A shelter or generator in real danger is answered even from a busy gate.
            bool urgent = ShelterInDanger() || GeneratorInDanger() || MastInDanger() || ColonistCarried();
            // A building being hit with nobody guarding it is answered at once from a gate with no aliens at it
            // (the nearest such marine goes), without waiting for the gate to stay quiet.
            bool gateFree = !fighting && _aliensClose == 0;
            bool shelterOpen = gateFree && Shelter.Instance != null && Unanswered(Shelter.Instance.transform);
            bool generatorOpen = gateFree && Generator.Instance != null && Unanswered(Generator.Instance.transform);
            var mast = Mast;
            bool mastOpen = gateFree && mast != null && Unanswered(mast.transform);
            bool turretOpen = false;
            if (gateFree)
            {
                foreach (var turret in World.Turret.All)
                {
                    if (TurretNeedsHelp(turret))
                    {
                        turretOpen = true;
                        break;
                    }
                }
            }
            bool answerNow = shelterOpen || generatorOpen || mastOpen || turretOpen;
            if (fighting || _aliensClose > 0)
            {
                _gateQuietSince = -1f;
                if (!urgent)
                {
                    return;
                }
            }
            else if (_gateQuietSince < 0f)
            {
                _gateQuietSince = Time.time;
            }
            bool quiet = QuietForHelp;
            if ((!quiet && !urgent && !answerNow) || Time.time < _nextHelpScan)
            {
                return;
            }
            _nextHelpScan = Time.time + 0.5f;

            // The nearest trouble nobody has answered yet: a building being hit, or a squadmate calling for help.
            object bestKey = null;
            Vector2 bestPoint = default;
            float bestDistance = float.MaxValue;
            void Consider(object key, Vector2 point)
            {
                if (s_responders.TryGetValue(key, out var other) && other != null && other != this && other.Helping)
                {
                    return;
                }
                float distance = Vector2.Distance(position, point);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    bestKey = key;
                    bestPoint = point;
                }
            }
            if ((quiet || ShelterInDanger() || shelterOpen) && Shelter.Instance != null && Time.time - StructureAlarm.LastHitAt(Shelter.Instance.transform) < 2f)
            {
                Consider(Shelter.Instance.transform, GuardSpot(Shelter.Instance.transform, s => Shelter.Instance.ClosestPoint(s)));
            }
            // From a busy gate only an endangered building is answered; a quiet gate answers anything.
            if ((quiet || GeneratorInDanger() || generatorOpen) && Generator.Instance != null && Time.time - StructureAlarm.LastHitAt(Generator.Instance.transform) < 2f)
            {
                Consider(Generator.Instance.transform, GuardSpot(Generator.Instance.transform, GeneratorClosest));
            }
            // The story's transmitter mast on night 10 (SideTasks.Quest), like the generator: losing it loses the upload.
            if ((quiet || MastInDanger() || mastOpen) && mast != null && Time.time - StructureAlarm.LastHitAt(mast.transform) < 2f)
            {
                Consider(mast.transform, GuardSpot(mast.transform, p => mast.ClosestPoint(p)));
            }
            // A turret in danger (hurt, or a Bruiser at it) that no marine is near: answered from a gate with no aliens at it.
            if (quiet || gateFree)
            {
                foreach (var turret in World.Turret.All)
                {
                    if (TurretNeedsHelp(turret))
                    {
                        Consider(turret, TurretStandPoint(turret, position));
                    }
                }
            }
            foreach (var mate in Marine.Alive)
            {
                var ai = mate.GetComponent<MarineAI>();
                if (quiet && mate != _marine && !mate.IsControlled && ai != null && ai.IsCallingForHelp)
                {
                    Consider(mate, mate.Position);
                }
            }
            // A Grabber carrying a colonist off, or a Crawler digging a burrow: both cost the colony for good. A carrier
            // is chased even from a busy gate; a digger only from a quiet one.
            if (quiet || ColonistCarried())
            {
                foreach (var alien in Aliens.Alien.Active)
                {
                    if (alien.isActiveAndEnabled && (alien.Carrying || (quiet && alien.IsDigging))
                        && Vector2.Distance(position, alien.transform.position) < _engageRange * 2.5f)
                    {
                        Consider(alien, alien.transform.position);
                    }
                }
            }
            if (bestKey == null)
            {
                return;
            }
            // Only the nearest quiet marine on post goes.
            foreach (var other in Marine.Alive)
            {
                var ai = other.GetComponent<MarineAI>();
                bool otherQuiet = ai != null && ai.QuietForHelp;
                if (other == _marine || other.IsControlled || ai == null || ai.CurrentOrder != Order.Post || ai.Helping
                    || (!otherQuiet && !urgent && !(answerNow && ai._gateQuietSince >= 0f)))
                {
                    continue;
                }
                if (Vector2.Distance(other.Position, bestPoint) < bestDistance && (bestKey as Object) != other)
                {
                    return;
                }
            }
            _helpKey = bestKey;
            _helpMate = bestKey as Marine;
            _helpStructure = bestKey as Transform;
            _helpAlien = bestKey as Aliens.Alien;
            _helpTurret = bestKey as World.Turret;
            _orderPoint = bestPoint;
            _troubleQuietSince = -1f;
            s_responders[bestKey] = this;
            if (mast != null && _helpStructure == mast.transform)
            {
                s_mastHelped = _helpStructure;
            }
            if (_helpAlien != null)
            {
                return;   // no radio line for a chase
            }
            Radio.Say(mast != null && _helpStructure == mast.transform ? "o_respond_mast" : _helpTurret != null ? "o_respond_turret" : _helpMate != null ? "o_respond_mate" : Shelter.Instance != null && _helpStructure == Shelter.Instance.transform ? "o_respond_shelter" : "o_respond_generator", _marine.DisplayName, 6f);
        }

        /// <summary>The gate has been quiet long enough to leave it, or (with the gate's turret working) there's simply
        /// nothing at the marine right now.</summary>
        bool QuietForHelp => (TurretHoldsGate && !_fighting && _aliensClose == 0)
            || (_gateQuietSince >= 0f && Time.time - _gateQuietSince >= _quietBeforeHelping);

        static readonly Collider2D[] s_turretAttackers = new Collider2D[32];

        /// <summary>A working turret hit in the last 2 s that is below <see cref="TurretDangerBelow"/> or has a Bruiser at it.</summary>
        static bool TurretInDanger(World.Turret turret)
        {
            if (turret == null || turret.IsDestroyed || Time.time - StructureAlarm.LastHitAt(turret.transform) > 2f)
            {
                return false;
            }
            if (turret.Health.Fraction < TurretDangerBelow)
            {
                return true;
            }
            var filter = new ContactFilter2D { useLayerMask = true, layerMask = GameLayers.AlienMask };
            int count = Physics2D.OverlapCircle(turret.transform.position, 2.5f, filter, s_turretAttackers);
            for (int i = 0; i < count; i++)
            {
                if (s_turretAttackers[i].TryGetComponent(out Aliens.Alien alien) && alien.Data != null && alien.Data.targetsStructures)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>A turret in danger with no other marine near it (an AI marine already on the way counts through the responders).</summary>
        bool TurretNeedsHelp(World.Turret turret)
        {
            if (!TurretInDanger(turret))
            {
                return false;
            }
            Vector2 at = turret.transform.position;
            foreach (var mate in Marine.Alive)
            {
                if (mate != _marine && (mate.Position - at).sqrMagnitude < _turretCoveredWithin * _turretCoveredWithin)
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary>A spot a few cells from the turret on the side the marine comes from, on open ground if possible.</summary>
        Vector2 TurretStandPoint(World.Turret turret, Vector2 from)
        {
            Vector2 at = turret.transform.position;
            Vector2 away = from - at;
            Vector2 point = at + (away.sqrMagnitude > 0.001f ? away.normalized : Vector2.down) * _turretStandOff;
            var grid = ColonyGrid.Instance;
            return grid == null || grid.IsWalkable(grid.WorldToCell(point)) ? point : Vector2.MoveTowards(at, from, 1.5f);
        }

        /// <summary>A building hit in the last 2 s with nobody guarding it, answering it or (you) near it.</summary>
        bool Unanswered(Transform building) =>
            Time.time - StructureAlarm.LastHitAt(building) < 2f && !IsGuarded(building, this);

        /// <summary>Someone other than <paramref name="except"/> is looking after this building: a marine on its guard
        /// order (and not off helping), a marine already on the way, or the marine you control within 10 cells.</summary>
        static bool IsGuarded(Transform building, MarineAI except)
        {
            foreach (var mate in Marine.Alive)
            {
                var ai = mate.GetComponent<MarineAI>();
                if (ai == null || ai == except)
                {
                    continue;
                }
                if (mate.IsControlled)
                {
                    if (Vector2.Distance(mate.Position, building.position) < 10f)
                    {
                        return true;
                    }
                    continue;
                }
                var guarded = GuardedBuilding(ai.CurrentOrder);
                if ((!ai.Helping && guarded != null && guarded.transform == building) || (ai.Helping && ai._helpStructure == building))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// A marine guarding the shelter or the generator also answers the other building when it's hit and nobody is
        /// looking after it, unless its own building is being hit too; it goes back once its own is hit or the other
        /// has been quiet for a while.
        /// </summary>
        void UpdateGuardHelping(bool fighting)
        {
            var own = GuardedBuilding(CurrentOrder);
            Component other = Guarding(CurrentOrder) != Order.GuardShelter ? Shelter.Instance : GeneratorDown ? null : Generator.Instance;
            if (own == null || other == null)
            {
                StopHelping(false);
                return;
            }
            bool ownHit = Time.time - StructureAlarm.LastHitAt(own.transform) < 2f;
            if (Helping)
            {
                bool quiet = Time.time - StructureAlarm.LastHitAt(_helpStructure) > 2f;
                if (!quiet || fighting)
                {
                    _troubleQuietSince = -1f;
                }
                else if (_troubleQuietSince < 0f)
                {
                    _troubleQuietSince = Time.time;
                }
                if (ownHit || (_troubleQuietSince >= 0f && Time.time - _troubleQuietSince >= _quietBeforeReturning))
                {
                    StopHelping(true);
                }
                return;
            }
            if (ownHit || Time.time < _nextHelpScan)
            {
                return;
            }
            _nextHelpScan = Time.time + 0.5f;
            if (!Unanswered(other.transform))
            {
                return;
            }
            _helpKey = other.transform;
            _helpStructure = other.transform;
            _troubleQuietSince = -1f;
            s_responders[_helpKey] = this;
            Radio.Say(other is Shelter ? "o_respond_shelter" : "o_respond_generator", _marine.DisplayName, 6f);
        }

        static float s_dangerCheckedAt = -1f;
        static bool s_shelterInDanger, s_generatorInDanger;

        /// <summary>
        /// The shelter is being hit and is either below 75% or has a Bruiser at it: worth leaving a busy gate for.
        /// Checked once per frame for the whole squad.
        /// </summary>
        static bool ShelterInDanger()
        {
            CheckDanger();
            return s_shelterInDanger;
        }

        /// <summary>The same for the generator: losing it blacks out the colony.</summary>
        static bool GeneratorInDanger()
        {
            CheckDanger();
            return s_generatorInDanger;
        }

        /// <summary>The story's transmitter mast while it stands on night 10, or null.</summary>
        static World.Structure Mast => World.SideTasks.Instance != null ? World.SideTasks.Instance.ActiveMast : null;

        /// <summary>The mast the squad last went to help, so a helper can tell when it has fallen.</summary>
        static Transform s_mastHelped;

        /// <summary>The mast is being hit and is below 75% or has a Bruiser at it: worth leaving a busy gate for.</summary>
        static bool MastInDanger()
        {
            var mast = Mast;
            if (mast == null || Time.time - StructureAlarm.LastHitAt(mast.transform) > 2f)
            {
                return false;
            }
            if (mast.Health.Fraction < 0.75f)
            {
                return true;
            }
            var filter = new ContactFilter2D { useLayerMask = true, layerMask = GameLayers.AlienMask };
            int count = Physics2D.OverlapCircle(mast.transform.position, 2.5f, filter, s_turretAttackers);
            for (int i = 0; i < count; i++)
            {
                if (s_turretAttackers[i].TryGetComponent(out Aliens.Alien alien) && alien.Data != null && alien.Data.targetsStructures)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>A Grabber is carrying a colonist off right now.</summary>
        static bool ColonistCarried()
        {
            var manager = Aliens.AbductionManager.Instance;
            return manager != null && manager.Carriers.Count > 0;
        }

        static void CheckDanger()
        {
            if (Mathf.Approximately(s_dangerCheckedAt, Time.time))
            {
                return;
            }
            s_dangerCheckedAt = Time.time;
            var shelter = Shelter.Instance;
            s_shelterInDanger = shelter != null && InDanger(shelter.transform, shelter.Health, shelter.Bounds);
            var generator = Generator.Instance;
            var collider = generator != null ? generator.GetComponentInChildren<Collider2D>() : null;
            s_generatorInDanger = generator != null && collider != null && InDanger(generator.transform, generator.Health, collider.bounds);
        }

        static bool InDanger(Transform building, Combat.Health health, Bounds bounds)
        {
            if (health.IsDead || Time.time - StructureAlarm.LastHitAt(building) > 2f)
            {
                return false;
            }
            if (health.Fraction < 0.75f)
            {
                return true;
            }
            foreach (var hit in Physics2D.OverlapCircleAll(bounds.center, bounds.extents.magnitude + 1.5f, GameLayers.AlienMask))
            {
                if (hit.TryGetComponent(out Aliens.Alien alien) && alien.Data != null && alien.Data.targetsStructures)
                {
                    return true;
                }
            }
            return false;
        }

        void StopHelping(bool announce)
        {
            if (_helpKey == null)
            {
                return;
            }
            if (s_responders.TryGetValue(_helpKey, out var who) && who == this)
            {
                s_responders.Remove(_helpKey);
            }
            _helpKey = null;
            _helpMate = null;
            _helpStructure = null;
            _helpAlien = null;
            _helpTurret = null;
            _gateQuietSince = -1f;
            if (announce)
            {
                Radio.Say("o_return", _marine.DisplayName, 6f);
            }
        }

        void OnDisable()
        {
            StopHelping(false);
            SetTarget(null);
        }

        /// <summary>Changes target and keeps the squad's count of who shoots what up to date.</summary>
        void SetTarget(Collider2D target)
        {
            var alien = target != null ? target.GetComponent<Aliens.Alien>() : null;
            if (alien == _targetAlien)
            {
                _target = target;
                return;
            }
            // A plain reference check: a destroyed Grabber still has a claim to give back.
            if (!ReferenceEquals(_targetAlien, null) && s_claims.TryGetValue(_targetAlien, out int n))
            {
                if (n <= 1) s_claims.Remove(_targetAlien);
                else s_claims[_targetAlien] = n - 1;
            }
            _target = target;
            _targetAlien = alien;
            if (alien != null)
            {
                s_claims[alien] = s_claims.TryGetValue(alien, out int m) ? m + 1 : 1;
                _holdFireUntil = Time.time + Random.Range(_reaction.x, _reaction.y);
            }
        }

        /// <summary>
        /// With two weapons: the short-range one (shotgun, flamethrower) when aliens are close, the long one (rifle,
        /// machine gun) when they're further off. A few seconds between swaps so the marine doesn't flick back and forth.
        /// </summary>
        void PickWeapon(float distance)
        {
            var other = _marine.OtherWeapon;
            if (other == null || Time.time < _nextSwap || _marine.Weapon.IsReloading)
            {
                return;
            }
            bool currentShort = _marine.Weapon.Data.range < 10f, otherShort = other.range < 10f;
            if (currentShort == otherShort)
            {
                return;
            }
            bool wantShort = distance < _closeRange;
            // Out of reach for the short weapon: always the long one.
            if (currentShort && distance > _marine.Weapon.Data.range * 0.9f)
            {
                wantShort = false;
            }
            if (wantShort != currentShort && !(_marine.OtherRounds == 0 && distance < _closeRange))
            {
                _marine.SwapWeapon();
                _nextSwap = Time.time + _swapCooldown;
            }
        }

        /// <summary>
        /// The grenade launcher, when it's ready: into the thickest bunch of aliens in range, if it's far enough from
        /// this marine and the others.
        /// </summary>
        // Whether this marine already decided about the threat it's facing (one roll of the dice per threat).
        bool _threatSeen;

        bool Hurt => _marine.Health.Fraction < _hurtFraction;

        /// <summary>
        /// Magazine empty with aliens close: swap to the other weapon if it has rounds, rather than standing there
        /// reloading (the empty one reloads later, in a quiet moment).
        /// </summary>
        void SwapInsteadOfReloading(float distance)
        {
            var weapon = _marine.Weapon;
            if (weapon.RoundsInMagazine > 0 || distance > _closeRange * 1.5f || _marine.OtherRounds == 0)
            {
                return;
            }
            if (weapon.IsReloading && weapon.ReloadProgress > 0.6f)
            {
                return;   // nearly done: finish it
            }
            _marine.SwapWeapon();
            _nextSwap = Time.time + _swapCooldown;
        }

        /// <summary>
        /// A quiet moment: reload the weapon in hand below half, and if it's full and the other one is below half,
        /// swap to that one so it gets reloaded too (the next quiet moment swaps back as needed).
        /// </summary>
        void TopUp()
        {
            var weapon = _marine.Weapon;
            if (weapon.IsReloading)
            {
                return;
            }
            if (weapon.RoundsInMagazine < weapon.MagazineSize / 2)
            {
                weapon.StartReload();
                return;
            }
            var other = _marine.OtherWeapon;
            if (other != null && _marine.OtherRounds < Mathf.Max(1, other.magazineSize / 2) && Time.time >= _nextSwap && _aliensClose == 0)
            {
                _marine.SwapWeapon();
                _nextSwap = Time.time + 1f;
            }
        }

        string Describe(bool fighting)
        {
            var parts = new System.Text.StringBuilder(CurrentOrder.ToString().ToUpperInvariant());
            if (Helping)
            {
                parts.Append(_helpAlien != null ? " CHASING" : _helpTurret != null ? " TURRET" : " HELPING");
            }
            else if (Roving)
            {
                parts.Append(" ROVING");
            }
            if (Time.time < _sidestepUntil) parts.Append(" SIDESTEP");
            if (_marine.IsRolling) parts.Append(" ROLL");
            if (Hurt) parts.Append(" HURT");
            if (_marine.Weapon.IsReloading) parts.Append(" RELOAD");
            if (fighting && _targetAlien != null)
            {
                parts.Append(" > ").Append(_targetAlien.Data.name);
                if (_targetAlien.Carrying) parts.Append(" (carrier)");
                else if (_targetAlien.IsDigging) parts.Append(" (digging)");
                else if (_targetAlien.IsWindingUp) parts.Append(" (winding up)");
            }
            if (IsCallingForHelp) parts.Append(" HELP!");
            return parts.ToString();
        }

        /// <summary>
        /// Which way to back off from the aliens that are too close (none: zero). It leans toward the shelter, the
        /// generator or a squadmate when one of them lies that way, so a marine falls back on the colony and the squad
        /// rather than into a corner, and it stays within the order's leash plus a little.
        /// </summary>
        Vector2 BackOff(Vector2 position, Vector2 anchor, float leash)
        {
            var data = _marine.Weapon.Data;
            float keep = data != null && data.range < 7f ? _keepAwayClose : _keepAway;
            bool hurt = Hurt;
            if (hurt)
            {
                keep *= _hurtKeepAway;   // badly hurt: fight from further back
            }
            Vector2 away = Vector2.zero;
            for (int i = 0; i < _nearbyCount; i++)
            {
                if (_nearby[i] == null || !_nearby[i].gameObject.activeInHierarchy)
                {
                    continue;
                }
                Vector2 from = position - (Vector2)_nearby[i].transform.position;
                float distance = from.magnitude;
                if (distance < keep && distance > 0.01f)
                {
                    away += from / distance * (1f - distance / keep + 0.25f);
                }
            }
            if (away == Vector2.zero)
            {
                return Vector2.zero;
            }
            Vector2 awayDir = away.normalized;

            // A friendly place that way: the shelter, the generator or a squadmate.
            Vector2? refuge = null;
            float bestDot = 0.2f;
            void Consider(Vector2 point)
            {
                Vector2 to = point - position;
                float distance = to.magnitude;
                if (distance < 1.5f)
                {
                    return;
                }
                float dot = Vector2.Dot(awayDir, to / distance);
                if (dot > bestDot)
                {
                    bestDot = dot;
                    refuge = point;
                }
            }
            if (Shelter.Instance != null && !Shelter.Instance.Health.IsDead)
            {
                Consider(Shelter.Instance.transform.position);
            }
            if (Generator.Instance != null && !Generator.Instance.Health.IsDead)
            {
                Consider(Generator.Instance.transform.position);
            }
            foreach (var mate in Marine.Alive)
            {
                if (mate != _marine)
                {
                    Consider(mate.Position);
                }
            }

            Vector2 direction;
            if (refuge != null)
            {
                Vector2 toward = ColonyGrid.Instance != null && Vector2.Distance(position, refuge.Value) > 1.5f
                    ? ColonyGrid.Instance.FieldTowards(refuge.Value).DirectionAt(position)
                    : (refuge.Value - position).normalized;
                direction = (awayDir + (toward == Vector2.zero ? (refuge.Value - position).normalized : toward)).normalized;
            }
            else
            {
                direction = awayDir;
            }
            if (Vector2.Distance(position, anchor) > leash + _backOffLeash * (hurt ? _hurtKeepAway : 1f) && Vector2.Dot(direction, position - anchor) > 0f)
            {
                return Vector2.zero;   // as far from the order's spot as it may go: stand and fight
            }
            // Slide along a wall rather than into it.
            const int blockers = (1 << GameLayers.Walls) | (1 << GameLayers.Fence) | (1 << GameLayers.Structures) | (1 << GameLayers.Props);
            if (Physics2D.Raycast(position, direction, 1f, blockers))
            {
                Vector2 side = new Vector2(-direction.y, direction.x);
                direction = Physics2D.Raycast(position, side, 1f, blockers) ? -side : side;
            }
            return direction * Mathf.Clamp01(away.magnitude + 0.4f);
        }

        /// <summary>
        /// Rolls sideways out of a Leaper's jump or a glob's path, sometimes (the dodge chance), as a person might.
        /// True while rolling.
        /// </summary>
        bool Dodge(Vector2 position)
        {
            if (_marine.IsRolling)
            {
                return true;
            }
            Vector2 threat;
            bool threatened;
            if (Aliens.Alien.ThreatTo(_marine, out var from))
            {
                threat = position - from;
                threatened = true;
            }
            else
            {
                threatened = Aliens.Acid.Incoming(position, 2.5f, out threat);
            }
            if (!threatened)
            {
                _threatSeen = false;
                return false;
            }
            if (_threatSeen)
            {
                return false;
            }
            _threatSeen = true;
            // Sideways to the threat, whichever side has room.
            Vector2 side = new Vector2(-threat.y, threat.x).normalized;
            if (Physics2D.Raycast(position, side, 3f, (1 << GameLayers.Walls) | (1 << GameLayers.Fence) | (1 << GameLayers.Structures) | (1 << GameLayers.Props)))
            {
                side = -side;
            }
            if (Random.value <= _dodgeChance && _marine.RollReady && _marine.TryRoll(side))
            {
                return true;
            }
            // No roll: at least step aside (still shooting).
            _sidestep = side;
            _sidestepUntil = Time.time + 0.45f;
            return false;
        }

        [Tooltip("Brace the machine gun (upgrade II) for targets at least this far, with no alien within Brace Clear.")]
        [SerializeField] float _braceFrom = 5f;
        [SerializeField] float _braceClear = 3f;
        [Tooltip("Aliens in the fire line's path that make the marine spray it (flamethrower upgrade II).")]
        [SerializeField] int _fireLineCrowd = 4;
        float _nextFireLineCheck;

        /// <summary>
        /// Sprays the flamethrower's fire line toward the target when enough aliens are coming along that way and no
        /// squadmate stands in it.
        /// </summary>
        void TryFireLine(Vector2 position, Vector2 toTarget)
        {
            var weapon = _marine.Weapon;
            if (!weapon.HasFireLine || !weapon.SpecialReady || Time.time < _nextFireLineCheck || toTarget.sqrMagnitude < 0.01f)
            {
                return;
            }
            _nextFireLineCheck = Time.time + 0.5f;
            Vector2 direction = toTarget.normalized;
            float reach = weapon.Data.fireLineLength + 1.5f;
            int crowd = 0;
            foreach (var alien in Aliens.Alien.Active)
            {
                Vector2 to = (Vector2)alien.transform.position - position;
                float along = Vector2.Dot(to, direction);
                if (along > 0.5f && along < reach && Mathf.Abs(Vector3.Cross(direction, to).z) < 1.5f)
                {
                    crowd++;
                }
            }
            if (crowd < _fireLineCrowd)
            {
                return;
            }
            foreach (var other in Marine.Alive)
            {
                if (other == _marine)
                {
                    continue;
                }
                Vector2 to = other.Position - position;
                float along = Vector2.Dot(to, direction);
                if (along > 0f && along < weapon.Data.fireLineLength + 0.5f && Mathf.Abs(Vector3.Cross(direction, to).z) < 1f)
                {
                    return;
                }
            }
            weapon.TrySpecial(position + direction * weapon.Data.fireLineLength);
        }

        // ---------- Balance sim only (Squad.DevAutoPlay): what the player would do ----------

        static MarineAI s_breakerRunner;
        static float s_nextFlareAt;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetSimStatics()
        {
            s_breakerRunner = null;
            s_nextFlareAt = 0f;
        }

        /// <summary>During a power cut, the marine nearest the generator goes to reset the breaker; null otherwise.</summary>
        static MarineAI BreakerRunner(Vector2 position)
        {
            var tasks = World.SideTasks.Instance;
            if (tasks == null || !tasks.BreakerWaiting || Generator.Instance == null)
            {
                s_breakerRunner = null;
                return null;
            }
            if (s_breakerRunner == null || !s_breakerRunner.isActiveAndEnabled || s_breakerRunner._marine.Health.IsDead)
            {
                s_breakerRunner = null;
                float best = float.MaxValue;
                foreach (var marine in Marine.Alive)
                {
                    float d = Vector2.Distance(marine.Position, Generator.Instance.transform.position);
                    if (!marine.Health.IsDead && marine.TryGetComponent(out MarineAI ai) && d < best)
                    {
                        best = d;
                        s_breakerRunner = ai;
                    }
                }
            }
            return s_breakerRunner;
        }

        /// <summary>
        /// In the dark (the moon down or a power cut), with no flare already lighting this spot: when at least
        /// <see cref="SimFlareCrowd"/> aliens are within full night sight (heard, not yet seen), throw a flare among
        /// them. One throw for the whole squad every <see cref="SimFlareGap"/> seconds; -simflares 0 turns it off.
        /// </summary>
        void TryFlare(Vector2 position)
        {
            if (Time.time < s_nextFlareAt || !SimFlares || World.NightConditions.DarkFactor >= 0.999f
                || Combat.FlarePool.Count <= 0 || Combat.Flare.Lights(position) || _marine.IsRolling)
            {
                return;
            }
            int count = Physics2D.OverlapCircle(position, _engageRange * SightScale, _alienFilter, _nearby);
            if (count < SimFlareCrowd)
            {
                return;
            }
            Vector2 sum = Vector2.zero;
            for (int i = 0; i < count; i++)
            {
                sum += (Vector2)_nearby[i].transform.position;
            }
            if (!Combat.FlarePool.TryTake())
            {
                return;
            }
            s_nextFlareAt = Time.time + SimFlareGap;
            // Between the marine and the crowd, so the circle covers both.
            Vector2 to = sum / count - position;
            Combat.Flare.Throw(position, position + Vector2.ClampMagnitude(to * 0.6f, Combat.Flare.MaxThrow));
        }

        const int SimFlareCrowd = 4;
        const float SimFlareGap = 12f;
        static bool? s_simFlares;
        static bool SimFlares => s_simFlares ??= SimArg("-simflares") != "0";

        static string SimArg(string name)
        {
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : "";
        }

        void TryGrenade(Vector2 position)
        {
            var weapon = _marine.Weapon;
            if (!weapon.SpecialReady || Time.time < _nextGrenadeCheck)
            {
                return;
            }
            _nextGrenadeCheck = Time.time + 0.5f;
            float radius = weapon.Data.grenadeRadius;
            int count = Physics2D.OverlapCircle(position, weapon.GrenadeRange, _alienFilter, _nearby);
            int best = 0;
            Vector2 bestPoint = default;
            Vector2? bruiser = null;
            for (int i = 0; i < count; i++)
            {
                Vector2 point = _nearby[i].transform.position;
                if (Vector2.Distance(point, position) < _grenadeSafeDistance)
                {
                    continue;
                }
                // Grenades hurt the colony's buildings too (ProjectilePool.BuildingDamageShare): none that would reach one.
                if (Combat.ProjectilePool.HitsBuilding(point, radius))
                {
                    continue;
                }
                if (bruiser == null && _nearby[i].TryGetComponent(out Aliens.Alien alien) && alien.Data != null && alien.Data.targetsStructures)
                {
                    bruiser = point;
                }
                int around = 0;
                for (int j = 0; j < count; j++)
                {
                    if (((Vector2)_nearby[j].transform.position - point).sqrMagnitude <= radius * radius)
                    {
                        around++;
                    }
                }
                if (around > best)
                {
                    best = around;
                    bestPoint = point;
                }
            }
            // A bunch, or else a Bruiser on its own: worth a grenade too.
            if (best < _grenadeCluster && bruiser != null)
            {
                bestPoint = bruiser.Value;
                best = _grenadeCluster;
            }
            if (best < _grenadeCluster || Physics2D.Linecast(position, bestPoint, 1 << GameLayers.Walls))
            {
                return;
            }
            foreach (var other in Marine.Alive)
            {
                if (Vector2.Distance(other.Position, bestPoint) < radius + 1f)
                {
                    return;
                }
            }
            weapon.TrySpecial(bestPoint);
        }

        /// <summary>Walk to one end of the patrol line, pause, then head for the other end.</summary>
        void Patrol(Vector2 position)
        {
            // Out on the long line when aliens come to the gate: run back to it.
            if (!Roving && TurretHoldsGate && _gateBusy && Vector2.Distance(position, _post) > _leash + 1f)
            {
                MoveTo(position, _post);
                return;
            }
            if (MoveTo(position, PatrolPoint))
            {
                return;
            }
            if (_pauseUntil < 0f)
            {
                _pauseUntil = Time.time + Random.Range(_patrolPause.x, _patrolPause.y);
            }
            else if (Time.time >= _pauseUntil)
            {
                _pauseUntil = -1f;
                _patrolLeg = 1 - _patrolLeg;
            }
        }

        /// <summary>Steers toward a point (around walls via the flow field). Returns false once there.</summary>
        bool MoveTo(Vector2 position, Vector2 point, float tolerance = -1f)
        {
            Vector2 to = point - position;
            float distance = to.magnitude;
            if (distance <= (tolerance >= 0f ? tolerance : _postTolerance))
            {
                _marine.SetMove(Vector2.zero);
                return false;
            }
            Vector2 direction = distance < 1.5f || ColonyGrid.Instance == null
                ? to / distance
                : ColonyGrid.Instance.FieldTowards(point).DirectionAt(position);
            // Patrol at a walk, not a run; orders and errands at a run.
            bool patrolling = (CurrentOrder == Order.Post && !Helping && (point != _post || Roving)) || _guardPatrolling;
            float speed = patrolling ? 0.6f : 1f;
            Vector2 move = direction == Vector2.zero ? to / distance : direction;
            // Round a corner or a crate instead of pushing into it.
            move = Steering.AroundCorners(position, move, _marine.Radius, Steering.Obstacles, Steering.SideOf(_marine));
            // Around acid on the way, not through it.
            Vector2 acid = Aliens.Acid.PuddlePush(position + move * 0.8f, _acidMargin);
            if (acid != Vector2.zero)
            {
                Vector2 side = new Vector2(-move.y, move.x);
                move = (move + side * Mathf.Sign(Vector2.Dot(side, acid) + 0.001f) * 1.2f + acid).normalized;
            }
            _marine.SetMove(move * speed);
            // Look where you walk; while fighting, the aim at the target wins (set after this).
            _marine.SetAim(move);
            return true;
        }

        [Header("Hurt, reloading, reacting")]
        [Tooltip("Below this share of health a marine fights from further back.")]
        [SerializeField, Range(0f, 1f)] float _hurtFraction = 0.3f;
        [Tooltip("Keep-away distance and leash grow by this factor while hurt.")]
        [SerializeField] float _hurtKeepAway = 1.6f;
        [Tooltip("Seconds before firing at a newly picked alien (min, max), like a person's reaction.")]
        [SerializeField] Vector2 _reaction = new(0.1f, 0.22f);

        [Header("Targets")]
        [Tooltip("Aliens this close (cells) count as attacking the marine itself and come first among equals.")]
        [SerializeField] float _selfDefence = 2.5f;
        [Tooltip("Score bonuses (in cells of distance) for the aliens that matter most.")]
        [SerializeField] float _carrierBonus = 12f, _diggerBonus = 10f, _windupBonus = 8f, _specialBonus = 3f, _buildingBonus = 6f, _bruiserAtBuildingBonus = 20f;
        [Tooltip("Score cut per other marine already shooting the same alien (not for Bruisers, where focusing helps).")]
        [SerializeField] float _sharedPenalty = 4f;

        /// <summary>
        /// The alien to shoot: the best-scoring one in sight with no wall in between. Closer is better, and aliens
        /// that cost the colony something come first: a Grabber carrying a colonist, a Crawler digging a burrow, a
        /// Drooler or Hopper winding up, aliens at the shelter or the generator (a Bruiser most of all). Aliens already
        /// under another marine's fire score lower, and one that fire will finish is skipped, so the squad spreads out.
        /// Also counts the aliens close by.
        /// </summary>
        Collider2D FindTarget(Vector2 position)
        {
            // Fog shortens sight; Sharp eyes lengthens it.
            int count = Physics2D.OverlapCircle(position, _engageRange * World.NightConditions.SightAt(position) * SightScale, _alienFilter, _nearby);
            _nearbyCount = count;
            Collider2D best = null;
            float bestScore = float.MinValue;
            _aliensClose = 0;
            float range = _marine.Weapon.Data != null ? _marine.Weapon.Data.range : _engageRange;
            for (int i = 0; i < count; i++)
            {
                Vector2 point = _nearby[i].transform.position;
                float distance = Vector2.Distance(position, point);
                if (distance <= _helpRadius)
                {
                    _aliensClose++;
                }
                // Bullets stop at walls and at the shelter and generator (not turrets or fence sections): no shooting through them.
                if (ShotBlocked(position, point))
                {
                    continue;
                }
                float score = -distance;
                if (distance <= _selfDefence)
                {
                    score += 6f;
                }
                if (distance > range)
                {
                    score -= 8f;   // can't hit it from here yet
                }
                var alien = _nearby[i].GetComponent<Aliens.Alien>();
                if (alien != null)
                {
                    score += Priority(alien, point);
                    int others = s_claims.TryGetValue(alien, out int n) ? n - (alien == _targetAlien ? 1 : 0) : 0;
                    if (others > 0 && !alien.Data.targetsStructures)
                    {
                        // About a second of the others' fire: if that finishes it, leave it to them.
                        score -= alien.Health.Current <= others * 25f ? 20f : _sharedPenalty * others;
                    }
                    if (alien == _targetAlien)
                    {
                        score += 1.5f;   // don't flick between near-equal targets
                    }
                }
                if (score > bestScore)
                {
                    bestScore = score;
                    best = _nearby[i];
                }
            }
            return best;
        }

        float Priority(Aliens.Alien alien, Vector2 point)
        {
            float bonus = 0f;
            if (alien.Carrying)
            {
                bonus += _carrierBonus;
            }
            if (alien.IsDigging)
            {
                bonus += _diggerBonus;
            }
            if (alien.Data.special != Aliens.AlienData.Special.None)
            {
                bonus += alien.IsWindingUp ? _windupBonus : _specialBonus;
            }
            if (AtBuilding(point))
            {
                bonus += _buildingBonus + (alien.Data.targetsStructures ? _bruiserAtBuildingBonus : 0f);
            }
            return bonus;
        }

        static Collider2D s_shelterCollider, s_generatorCollider;

        /// <summary>Within a couple of cells of the shelter or the generator: hitting it, or about to.</summary>
        static bool AtBuilding(Vector2 point)
        {
            if (s_shelterCollider == null && Shelter.Instance != null)
            {
                s_shelterCollider = Shelter.Instance.GetComponentInChildren<Collider2D>();
            }
            if (s_generatorCollider == null && Generator.Instance != null)
            {
                s_generatorCollider = Generator.Instance.GetComponentInChildren<Collider2D>();
            }
            return Near(s_shelterCollider) || Near(s_generatorCollider);

            bool Near(Collider2D building) => building != null && building.enabled
                && (building.ClosestPoint(point) - point).sqrMagnitude < 2.5f * 2.5f;
        }

        /// <summary>
        /// Where to shoot to hit a moving alien: where it will be when the bullet gets there (one refinement step is
        /// plenty at these speeds).
        /// </summary>
        Vector2 LeadPoint(Vector2 position)
        {
            Vector2 point = _target.transform.position;
            var data = _marine.Weapon.Data;
            if (_targetAlien == null || data == null || data.projectileSpeed <= 0.01f)
            {
                return point;
            }
            Vector2 velocity = _targetAlien.Velocity;
            float time = Vector2.Distance(position, point) / data.projectileSpeed;
            Vector2 ahead = point + velocity * time;
            time = Vector2.Distance(position, ahead) / data.projectileSpeed;
            return point + velocity * time;
        }

        static readonly RaycastHit2D[] s_lineHits = new RaycastHit2D[8];
        static ContactFilter2D s_lineFilter = new() { useLayerMask = true, layerMask = (1 << GameLayers.Walls) | (1 << GameLayers.Structures) };

        /// <summary>Whether a shot from <paramref name="from"/> to <paramref name="to"/> would stop on the way, as <see cref="GameLayers.StopsProjectiles"/> decides for bullets.</summary>
        static bool ShotBlocked(Vector2 from, Vector2 to)
        {
            int count = Physics2D.Linecast(from, to, s_lineFilter, s_lineHits);
            for (int i = 0; i < count; i++)
            {
                var collider = s_lineHits[i].collider;
                if (collider.gameObject.layer == GameLayers.Walls || GameLayers.StopsProjectiles(collider))
                {
                    return true;
                }
            }
            return false;
        }
    }
}
