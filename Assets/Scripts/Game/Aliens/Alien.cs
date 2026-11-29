using System.Collections.Generic;
using System;
using GraveyardShift.Combat;
using GraveyardShift.Marines;
using GraveyardShift.Sound;
using GraveyardShift.World;
using UnityEngine;

namespace GraveyardShift.Aliens
{
    /// <summary>
    /// Goes for the nearest marine within aggro range, otherwise the shelter (or whichever of the shelter and the
    /// generator is nearer, for Sprinters and Grabbers), following the colony's flow fields
    /// around walls and through the fence gates, and attacks whatever it reaches.
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D), typeof(Health))]
    public class Alien : MonoBehaviour
    {
        [SerializeField] AlienData _data;
        [SerializeField] Transform _body;
        [Tooltip("The colonist a Grabber carries, shown while it carries one.")]
        [SerializeField] SpriteRenderer _carried;
        [Tooltip("The colonists a Grabber may be carrying; one is picked at random for each grab.")]
        [SerializeField] Sprite[] _colonists;

        Rigidbody2D _rb;
        Health _health;
        float _radius;
        /// <summary>Which way this alien goes round an obstacle it meets head-on (Steering).</summary>
        int _side = 1;
        CircleCollider2D _collider;
        float _speed;
        float _nextAttackTime;
        AlienPathing _pathing;
        float _burnUntil, _burnDamagePerSecond;
        // Digging a burrow (Crawlers): whether this one will, when it started, and when it may start looking.
        bool _digger;
        float _digStartedAt = -1f, _digFrom;
        float _flickerPhase;
        float _nextMoveSound;
        // Shelter or generator, whichever was nearer when it first had nothing better to do (nearerBuilding).
        Structure _building;
        // A Bruiser provoked by a marine's fire: damage taken from them lately, and whom it chases until when.
        Marine _provoker;
        float _provokeDamage, _provokeLastHit, _provokedUntil;
        // The special attack (Spitters, Leapers): what it's doing, since when, at whom and where.
        enum SpecialState { Ready, Windup, Leaping, Recovering }
        SpecialState _special;
        float _specialStarted, _nextSpecial;
        Marine _specialMarine;
        Vector2 _leapFrom, _leapTo;
        static readonly int s_leapBlockMask = (1 << GameLayers.Walls) | (1 << GameLayers.Fence) | (1 << GameLayers.Structures);
        static readonly int s_spitBlockMask = 1 << GameLayers.Walls;
        // Walls and the fence only: an escort may press against the shelter, the generator or a turret, and hit it.
        static readonly int s_escortBlockMask = (1 << GameLayers.Walls) | (1 << GameLayers.Fence) | (1 << GameLayers.Props);

        static readonly System.Collections.Generic.List<Alien> s_active = new();
        /// <summary>The aliens on the map right now.</summary>
        public static System.Collections.Generic.IReadOnlyList<Alien> Active => s_active;

        /// <summary>How many live aliens are within this distance of a point (the swarm ambience).</summary>
        public static int CountNear(Vector2 at, float radius)
        {
            int count = 0;
            float r2 = radius * radius;
            foreach (var alien in s_active)
            {
                if (((Vector2)alien.transform.position - at).sqrMagnitude <= r2)
                {
                    count++;
                }
            }
            return count;
        }

        void OnEnable()
        {
            s_active.Add(this);
            _nextMoveSound = Time.time + UnityEngine.Random.Range(0.5f, _data.moveSoundInterval.y);
        }

        void OnDisable()
        {
            s_active.Remove(this);
            BurnLight(false, 0f);
        }

        /// <summary>Burning aliens light up their surroundings; at most this many burn lights at once.</summary>
        public const int MaxBurnLights = 6;
        static int s_burnLights;
        UnityEngine.Rendering.Universal.Light2D _burnLight;
        bool _holdsBurnLight;

        /// <summary>Turns this alien's fire light on (if there's room under the cap) or off, at a flicker strength.</summary>
        void BurnLight(bool on, float flicker)
        {
            if (!on)
            {
                if (_holdsBurnLight)
                {
                    _holdsBurnLight = false;
                    s_burnLights--;
                    if (_burnLight != null)
                    {
                        _burnLight.enabled = false;
                    }
                }
                return;
            }
            if (!_holdsBurnLight)
            {
                if (s_burnLights >= MaxBurnLights)
                {
                    return;
                }
                if (_burnLight == null)
                {
                    var go = new GameObject("Burn Light");
                    go.transform.SetParent(transform, false);
                    _burnLight = go.AddComponent<UnityEngine.Rendering.Universal.Light2D>();
                    _burnLight.lightType = UnityEngine.Rendering.Universal.Light2D.LightType.Point;
                    _burnLight.color = new Color(1f, 0.55f, 0.2f);
                    _burnLight.pointLightInnerRadius = 0f;
                    _burnLight.pointLightOuterRadius = 2.5f;
                    _burnLight.falloffIntensity = 0.6f;
                    _burnLight.shadowsEnabled = false;
                }
                _holdsBurnLight = true;
                s_burnLights++;
                _burnLight.enabled = true;
            }
            _burnLight.intensity = 1.1f * flicker;
        }
        SpriteRenderer[] _renderers;

        public Health Health => _health;

        /// <summary>The difficulty's scale on alien damage (1 = Normal), set when the night starts.</summary>
        public static float DamageScale { get; set; } = 1f;

        /// <summary>Dev (balance sim): every blow an alien lands, with its kind, target and damage.</summary>
        public static event Action<AlienData, Health, float> BlowLanded;

        /// <summary>Raised when the alien dies, so its spawner can take it back.</summary>
        public event Action<Alien> Killed;

        /// <summary>Raised on each attack that lands, e.g. for the bite animation.</summary>
        public event Action Attacked;

        /// <summary>A Grabber carrying a colonist toward a gate or vent.</summary>
        public bool Carrying { get; private set; }
        /// <summary>The Bruiser this one rings like a shield, or null (see EscortUpdate).</summary>
        public Alien Leader { get; private set; }
        float _escortAngle;
        // Where this alien is heading to hit, and how far off it is (for its escorts to open the ring in front).
        Vector2 _targetPoint;
        float _targetDistance = float.MaxValue;
        /// <summary>Dev (sim trace): what it's going for, and how far from reaching it.</summary>
        public string DebugTarget { get; private set; } = "";
        public float TargetGap => _targetDistance;
        public Vector2 Position => _rb.position;
        /// <summary>Where this Grabber runs with its colonist, picked when it grabs one.</summary>
        Vector2 _escapeGoal;
        public AlienData Data => _data;
        /// <summary>Its A* way and routing (AlienRouting reads it for its stats, the dev view draws it).</summary>
        public AlienPathing Pathing => _pathing;
        /// <summary>A Crawler digging a burrow right now (the squad AI shoots it first).</summary>
        public bool IsDigging => _digStartedAt >= 0f;
        /// <summary>Winding up a spit or a jump (the warning before its special).</summary>
        public bool IsWindingUp => _special == SpecialState.Windup;
        /// <summary>How it's moving, for marines leading their shots.</summary>
        public Vector2 Velocity => _rb != null ? _rb.linearVelocity : Vector2.zero;
        public bool IsSnatcher => _data.snatcher;

        /// <summary>A Grabber grabbed a colonist / got away with one (AbductionManager, the HUD).</summary>
        public static event Action<Alien> Grabbed;
        public static event Action<Alien> Escaped;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetEvents()
        {
            s_active.Clear();
            s_burnLights = 0;
            Grabbed = null;
            Escaped = null;
        }

        void Awake()
        {
            _rb = GetComponent<Rigidbody2D>();
            _health = GetComponent<Health>();
            _flickerPhase = UnityEngine.Random.value * 10f; // Random can't run in a field initializer
            _collider = GetComponent<CircleCollider2D>();
            _radius = _collider.radius;
            _side = Steering.SideOf(this);
            // Bruisers (which go for structures) path on the wider-clearance graph.
            _pathing = new AlienPathing(gameObject, _data.targetsStructures);
            _health.Died += _ =>
            {
                GameAudio.Play(_data.deathSound, transform.position, NightConditions.AlienVolume);
                Killed?.Invoke(this);
            };
        }

        /// <summary>Aliens spawned since the game started, of every kind (the balance sim counts a night's).</summary>
        public static int SpawnedCount { get; private set; }

        public void Spawn(Vector2 position)
        {
            SpawnedCount++;
            transform.position = position;
            _rb.position = position;
            _rb.linearVelocity = Vector2.zero;
            _health.ResetHealth(_data.maxHealth);
            _speed = _data.moveSpeed * (1f + UnityEngine.Random.Range(-_data.speedVariance, _data.speedVariance));
            _nextAttackTime = Time.time + _data.attackCooldown;
            _pathing.Reset();
            _pathing.Orders = AlienRouting.Assign(_data);
            _burnUntil = 0f;
            _building = null;
            _provoker = null;
            _provokeDamage = 0f;
            _provokedUntil = 0f;
            _special = SpecialState.Ready;
            _nextSpecial = Time.time + UnityEngine.Random.Range(0.5f, 1.5f) * _data.specialCooldown;
            _specialMarine = null;
            _rb.excludeLayers = 0;
            Tint(Color.white);
            Carrying = false;
            ReleaseEscort();
            _targetDistance = float.MaxValue;
            if (_carried != null)
            {
                _carried.enabled = false;
            }
            // Some Crawlers dig a burrow: they head in like the others for a few seconds, then look for a spot.
            _digger = _data.digs && BurrowManager.Instance != null && BurrowManager.Instance.WantsDigger();
            _digStartedAt = -1f;
            _digFrom = Time.time + UnityEngine.Random.Range(3f, 8f);
            if (_body != null)
            {
                _body.localPosition = Vector3.zero;
            }
        }

        /// <summary>
        /// Now and then, while it's moving, a footstep or skitter; GameAudio fades it with distance and keeps only a
        /// few at once, so it's the aliens near the camera you hear.
        /// </summary>
        void MoveSound()
        {
            if (_data.moveSound == null || Time.time < _nextMoveSound)
            {
                return;
            }
            _nextMoveSound = Time.time + UnityEngine.Random.Range(_data.moveSoundInterval.x, _data.moveSoundInterval.y);
            if (_rb.linearVelocity.sqrMagnitude > 0.25f && !_health.IsDead)
            {
                GameAudio.Play(_data.moveSound, transform.position, NightConditions.AlienVolume);
            }
        }

        /// <summary>
        /// A marine's shot or grenade hit it. A Bruiser that takes enough damage from one marine close to it in a short
        /// time turns on them for a while (provokeDamage, provokeRange).
        /// </summary>
        public void HitBy(Transform source, float damage)
        {
            if (_data.provokeDamage <= 0f || _health.IsDead)
            {
                return;
            }
            var marine = source.GetComponentInParent<Marine>();
            if (marine == null)
            {
                return;
            }
            if (_data.provokeRange > 0f && ((Vector2)marine.Position - _rb.position).sqrMagnitude > _data.provokeRange * _data.provokeRange)
            {
                return;
            }
            if (marine != _provoker || Time.time - _provokeLastHit > _data.provokeWindow)
            {
                // Someone else, or a while ago: start counting again (a chase already on goes on).
                _provokeDamage = 0f;
                if (Time.time >= _provokedUntil)
                {
                    _provoker = marine;
                }
            }
            if (marine != _provoker)
            {
                return;
            }
            _provokeDamage += damage;
            _provokeLastHit = Time.time;
            if (_provokeDamage >= _data.provokeDamage)
            {
                _provokedUntil = Time.time + _data.provokeSeconds;
                _provokeDamage = 0f;
            }
        }

        float _nextHurtSound;

        /// <summary>A shriek when shot but not killed (at most every 0.8 s per alien).</summary>
        public void PlayHurt()
        {
            if (Time.time < _nextHurtSound)
            {
                return;
            }
            _nextHurtSound = Time.time + 0.8f;
            GameAudio.Play(GameAudio.Library?.alienHurt, transform.position, NightConditions.AlienVolume);
        }

        /// <summary>The marine a provoked Bruiser is chasing, or null.</summary>
        Marine Provoker => Time.time < _provokedUntil && _provoker != null && !_provoker.Health.IsDead ? _provoker : null;

        /// <summary>
        /// Where an alien with no marine in range goes: the shelter, or (nearerBuilding) whichever of the shelter and
        /// the generator was nearer when it first chose, until that one falls.
        /// </summary>
        Structure FallbackBuilding(Vector2 position)
        {
            var shelter = Shelter.Instance != null && !Shelter.Instance.Health.IsDead ? Shelter.Instance.GetComponent<Structure>() : null;
            if (!_data.nearerBuilding)
            {
                return shelter;
            }
            if (_building != null && !_building.Health.IsDead)
            {
                return _building;
            }
            var generator = Generator.Instance != null && !Generator.Instance.Health.IsDead ? Generator.Instance.GetComponent<Structure>() : null;
            if (generator == null || shelter == null)
            {
                return _building = shelter != null ? shelter : generator;
            }
            float toShelter = (shelter.ClosestPoint(position) - position).sqrMagnitude;
            float toGenerator = (generator.ClosestPoint(position) - position).sqrMagnitude;
            return _building = toGenerator < toShelter ? generator : shelter;
        }

        float _stunnedUntil = float.NegativeInfinity;

        /// <summary>Knocked back or staggered by a marine's shove, until this time.</summary>
        public bool IsStunned => Time.time < _stunnedUntil;

        /// <summary>
        /// A marine's rifle-butt shove: light damage, knocked away from the marine at this speed and stunned for a
        /// moment (a Bruiser only staggers: it isn't pushed and recovers sooner). A crouching Hopper or a rearing Drooler
        /// loses its attack. Aliens mid-leap or digging aren't affected. False if it wasn't shoved.
        /// </summary>
        public bool Shove(Transform source, Vector2 from, float damage, float speed, float stunSeconds)
        {
            if (_health.IsDead || IsDigging || _special == SpecialState.Leaping)
            {
                return false;
            }
            bool heavy = _data.targetsStructures;
            Vector2 away = (Vector2)transform.position - from;
            away = away.sqrMagnitude > 0.0001f ? away.normalized : UnityEngine.Random.insideUnitCircle.normalized;
            _rb.linearVelocity = heavy ? Vector2.zero : away * speed;
            float stun = heavy ? stunSeconds * 0.4f : stunSeconds;
            _stunnedUntil = Mathf.Max(_stunnedUntil, Time.time + stun);
            _nextAttackTime = Mathf.Max(_nextAttackTime, _stunnedUntil + 0.15f);
            if (_special == SpecialState.Windup)
            {
                _special = SpecialState.Recovering;
                _specialStarted = Time.time;
            }
            _health.TakeDamage(damage);
            HitBy(source, damage);
            if (!_health.IsDead)
            {
                PlayHurt();
            }
            return true;
        }

        /// <summary>Sets the alien burning (the flamethrower's sticky fuel): damage over time, a flickering orange tint.</summary>
        public void Ignite(float damagePerSecond, float seconds)
        {
            _burnDamagePerSecond = Mathf.Max(_burnDamagePerSecond, damagePerSecond);
            _burnUntil = Mathf.Max(_burnUntil, Time.time + seconds);
        }

        SoundLoop _digLoop;

        /// <summary>A digging Crawler scratches away (a loop on a child object, made the first time it digs).</summary>
        void DigSound()
        {
            bool digging = IsDigging && !_health.IsDead && isActiveAndEnabled;
            if (digging && _digLoop == null && GameAudio.Library != null && GameAudio.Library.crawlerDig != null)
            {
                var go = new GameObject("Dig Sound");
                go.transform.SetParent(transform, false);
                go.AddComponent<AudioSource>();
                _digLoop = SoundLoop.Attach(go, GameAudio.Library.crawlerDig);
            }
            if (_digLoop != null)
            {
                _digLoop.Playing = digging;
                _digLoop.VolumeScale = NightConditions.AlienVolume;
            }
        }

        void Update()
        {
            MoveSound();
            DigSound();
            Telegraph();
            if (_burnUntil <= 0f)
            {
                return;
            }
            if (Time.time >= _burnUntil || _health.IsDead)
            {
                _burnUntil = 0f;
                _burnDamagePerSecond = 0f;
                Tint(Color.white);
                BurnLight(false, 0f);
                return;
            }
            var night = NightController.Instance;
            if (night != null && night.IsCombatActive)
            {
                _health.TakeDamage(_burnDamagePerSecond * Time.deltaTime);
            }
            float flicker = 0.75f + 0.25f * Mathf.Sin(Time.time * 30f + _flickerPhase);
            Tint(new Color(1f, 0.55f * flicker + 0.2f, 0.25f));
            BurnLight(true, flicker);
        }

        /// <summary>A Leaper winding up to jump at this marine, or a Spitter about to spit at them (the AI rolls away).</summary>
        public static bool ThreatTo(Marine marine, out Vector2 from)
        {
            foreach (var alien in s_active)
            {
                // A Leaper about to jump at them: late in the crouch, since it aims where the marine is when it jumps.
                // (A Spitter's glob is dodged once it flies: Acid.Incoming.)
                if (alien._special == SpecialState.Windup && alien._specialMarine == marine && alien._data.special == AlienData.Special.Leap
                    && Time.time - alien._specialStarted >= alien._data.windup - 0.3f)
                {
                    from = alien.transform.position;
                    return true;
                }
            }
            from = default;
            return false;
        }

        /// <summary>
        /// The warning before a special: a Spitter rears up and glows green, a Leaper crouches, shakes and flashes red,
        /// so a marine has time to roll away.
        /// </summary>
        void Telegraph()
        {
            if (_body == null || _data.special == AlienData.Special.None || _burnUntil > 0f)
            {
                return;
            }
            if (_special == SpecialState.Leaping)
            {
                return;
            }
            if (_special != SpecialState.Windup)
            {
                if (_body.localScale != Vector3.one && _digStartedAt < 0f)
                {
                    _body.localScale = Vector3.one;
                    _body.localPosition = Vector3.zero;
                    Tint(Color.white);
                }
                return;
            }
            float t = Mathf.Clamp01((Time.time - _specialStarted) / Mathf.Max(0.05f, _data.windup));
            bool leap = _data.special == AlienData.Special.Leap;
            float size = leap ? Mathf.Lerp(1f, 0.82f, t) : Mathf.Lerp(1f, 1.25f, t);
            _body.localScale = new Vector3(size, size, 1f);
            _body.localPosition = (Vector3)(UnityEngine.Random.insideUnitCircle * (leap ? 0.04f + 0.06f * t : 0.03f));
            float flash = 0.5f + 0.5f * Mathf.Sin(Time.time * (leap ? 40f : 25f));
            Tint(leap ? Color.Lerp(Color.white, new Color(1f, 0.3f, 0.25f), flash * t) : Color.Lerp(Color.white, new Color(0.55f, 1f, 0.35f), flash * t));
        }

        /// <summary>
        /// Spitters and Leapers: with a marine in range and in plain sight, wind up (the warning), then spit a glob at
        /// where the marine is, or jump at that spot and land hard. True while the special has the alien busy.
        /// </summary>
        bool SpecialUpdate(Vector2 position, Marine marine)
        {
            switch (_special)
            {
                case SpecialState.Windup:
                {
                    _rb.linearVelocity = Vector2.zero;
                    var target = _specialMarine != null && !_specialMarine.Health.IsDead ? _specialMarine : null;
                    if (target == null)
                    {
                        _special = SpecialState.Ready;
                        return false;
                    }
                    Vector2 to = target.Position - position;
                    if (to.sqrMagnitude > 0.0001f)
                    {
                        _body.right = to;
                    }
                    if (Time.time - _specialStarted < _data.windup)
                    {
                        return true;
                    }
                    _nextSpecial = Time.time + _data.specialCooldown;
                    GameAudio.Play(_data.specialSound, position, NightConditions.AlienVolume);
                    Attacked?.Invoke();
                    if (_data.special == AlienData.Special.Spit)
                    {
                        Acid.Spit(_data, position + to.normalized * _radius, target.Position);
                        _special = SpecialState.Ready;
                        return true;
                    }
                    // The jump goes for where the marine is now; rolling away in time makes it miss.
                    _leapFrom = position;
                    _leapTo = position + Vector2.ClampMagnitude(to, _data.specialRange + 1f);
                    _special = SpecialState.Leaping;
                    _specialStarted = Time.time;
                    // Over the marines, not into them: the landing is what hurts.
                    _rb.excludeLayers = 1 << GameLayers.Marines;
                    return true;
                }
                case SpecialState.Leaping:
                {
                    Vector2 path = _leapTo - _leapFrom;
                    float length = Mathf.Max(0.1f, path.magnitude);
                    float flight = length / Mathf.Max(0.1f, _data.specialSpeed);
                    float t = (Time.time - _specialStarted) / flight;
                    // A little hop in size, so it reads as a jump from above.
                    float hop = 1f + 0.35f * Mathf.Sin(Mathf.Clamp01(t) * Mathf.PI);
                    _body.localScale = new Vector3(hop, hop, 1f);
                    // Ends early when it slams into a wall.
                    bool stuck = t > 0.2f && _rb.linearVelocity.sqrMagnitude < 0.25f * _data.specialSpeed * _data.specialSpeed;
                    if (t < 1f && !stuck)
                    {
                        _rb.linearVelocity = path / length * _data.specialSpeed;
                        return true;
                    }
                    Land(position);
                    return true;
                }
                case SpecialState.Recovering:
                    _rb.linearVelocity = Vector2.zero;
                    if (Time.time - _specialStarted < _data.recover)
                    {
                        return true;
                    }
                    _special = SpecialState.Ready;
                    return false;
            }

            // Ready: start one if a marine is in range and nothing's in the way.
            if (marine == null || Time.time < _nextSpecial)
            {
                return false;
            }
            Vector2 toMarine = marine.Position - position;
            float distance = toMarine.magnitude;
            if (distance > _data.specialRange || distance < (_data.special == AlienData.Special.Leap ? 2f : 1.5f))
            {
                return false;
            }
            int block = _data.special == AlienData.Special.Leap ? s_leapBlockMask : s_spitBlockMask;
            if (Physics2D.Linecast(position, marine.Position, block))
            {
                return false;
            }
            _special = SpecialState.Windup;
            _specialStarted = Time.time;
            _specialMarine = marine;
            _rb.linearVelocity = Vector2.zero;
            GameAudio.Play(_data.windupSound, position, NightConditions.AlienVolume);
            return true;
        }

        void Land(Vector2 position)
        {
            _rb.linearVelocity = Vector2.zero;
            _rb.excludeLayers = 0;
            _body.localScale = Vector3.one;
            // A copy: a marine killed by the landing leaves Marine.Alive.
            foreach (var m in new List<Marine>(Marine.Alive))
            {
                if ((m.Position - position).magnitude - m.Radius <= _data.leapHitRadius)
                {
                    m.Health.TakeDamage(_data.specialDamage * DamageScale);
                }
            }
            GameAudio.Play(_data.attackSound, position, NightConditions.AlienVolume);
            Feedback.Impact(position, 0.3f, 7f);
            _special = SpecialState.Recovering;
            _specialStarted = Time.time;
        }

        /// <summary>Makes this alien dig a burrow at the first clear spot, right away (dev scenes).</summary>
        public void ForceDigger()
        {
            _digger = true;
            _digStartedAt = -1f;
            _digFrom = Time.time;
        }

        /// <summary>
        /// A digger stops at the first clear spot inside the fence and digs (shaking) for a few seconds; if it lives,
        /// a burrow opens under it and it carries on. True while it's digging.
        /// </summary>
        bool DigUpdate(Vector2 position)
        {
            var burrows = BurrowManager.Instance;
            if (burrows == null)
            {
                _digger = false;
                return false;
            }
            if (_digStartedAt < 0f)
            {
                if (Time.time < _digFrom || !burrows.CanDigAt(position))
                {
                    return false;
                }
                _digStartedAt = Time.time;
                burrows.ReportDigStarted(position);
            }
            _rb.linearVelocity = Vector2.zero;
            if (_body != null)
            {
                _body.localPosition = (Vector3)(UnityEngine.Random.insideUnitCircle * 0.06f);
            }
            if (Time.time - _digStartedAt < burrows.DigSeconds)
            {
                return true;
            }
            burrows.Open(position);
            _digger = false;
            if (_body != null)
            {
                _body.localPosition = Vector3.zero;
            }
            return false;
        }

        void Tint(Color color)
        {
            _renderers ??= GetComponentsInChildren<SpriteRenderer>();
            foreach (var r in _renderers)
            {
                // Leave the glowing eye layers and the shadow blob (AlienShadow) as they are.
                if (!r.name.Contains("Eyes") && r.name != AlienShadow.ObjectName)
                {
                    r.color = color;
                }
            }
        }

        void FixedUpdate()
        {
            var night = NightController.Instance;
            var grid = ColonyGrid.Instance;
            if (night == null || !night.IsCombatActive || grid == null)
            {
                _rb.linearVelocity = Vector2.zero;
                return;
            }

            if (IsStunned)
            {
                // Sliding to a stop after a shove.
                _rb.linearVelocity = Vector2.MoveTowards(_rb.linearVelocity, Vector2.zero, 10f * Time.fixedDeltaTime);
                return;
            }
            Vector2 position = _rb.position;
            if (_data.snatcher && SnatcherUpdate(position, grid))
            {
                return;
            }
            if (_digger && DigUpdate(position))
            {
                return;
            }
            if (Leader != null && EscortUpdate(position, grid))
            {
                return;
            }
            Health target;
            Vector2 targetPoint;
            float targetRadius = 0f;
            FlowField field;
            var intent = AlienPathing.Intent.Building;
            var marine = _data.targetsStructures ? Provoker : NearestMarine(position);
            if (_data.special != AlienData.Special.None && SpecialUpdate(position, marine))
            {
                return;
            }
            // Outside the fence a Bruiser also goes for tonight's breakable fence sections: the shortest way in.
            bool outside = BurrowManager.Instance == null || !BurrowManager.Instance.Interior.Contains(Vector2Int.FloorToInt(position));
            var structure = _data.targetsStructures && marine == null ? Structure.Nearest(position, outside) : null;
            if (structure != null)
            {
                target = structure.Health;
                targetPoint = structure.ClosestPoint(position);
                field = grid.FieldTowards((Vector2)structure.transform.position);
            }
            else if (marine != null)
            {
                target = marine.Health;
                targetPoint = marine.Position;
                targetRadius = marine.Radius;
                field = grid.FieldTowards(marine);
                intent = AlienPathing.Intent.Marine;
            }
            else if (!_data.targetsStructures && !_data.snatcher && _targetDistance > _data.attackRange + 0.5f
                && Combat.Flare.LureNear(position, out Vector2 lure))
            {
                // Nothing to fight nearby and not at a building yet: a burning flare draws it in.
                LureUpdate(position, lure);
                return;
            }
            else
            {
                var building = FallbackBuilding(position);
                if (building == null)
                {
                    _rb.linearVelocity = Vector2.zero;
                    return;
                }
                target = building.Health;
                targetPoint = building.ClosestPoint(position);
                field = Shelter.Instance != null && building.gameObject == Shelter.Instance.gameObject
                    ? grid.ShelterField : grid.FieldTowards((Vector2)building.transform.position);
            }

            Vector2 toTarget = targetPoint - position;
            float distance = toTarget.magnitude;
            _targetPoint = targetPoint;
            _targetDistance = distance - targetRadius - _radius;
            DebugTarget = target != null ? target.name : "";
            Vector2 desired;
            // A Spitter keeps its distance from a marine it can spit at, and only bites when one comes close.
            bool holdOff = _data.special == AlienData.Special.Spit && marine != null && distance > 1.5f && distance < _data.specialRange * 0.7f
                && !Physics2D.Linecast(position, marine.Position, s_spitBlockMask);
            if (holdOff)
            {
                _rb.linearVelocity = Vector2.MoveTowards(_rb.linearVelocity, Vector2.zero, _data.acceleration * Time.fixedDeltaTime);
                _body.right = toTarget;
                return;
            }
            if (distance - targetRadius - _radius <= _data.attackRange)
            {
                desired = Vector2.zero;
                if (Time.time >= _nextAttackTime)
                {
                    _nextAttackTime = Time.time + _data.attackCooldown;
                    float blow = _data.damage * DamageScale;
                    if ((Shelter.Instance != null && target == Shelter.Instance.Health) || (Generator.Instance != null && target == Generator.Instance.Health))
                    {
                        blow *= _data.buildingDamage;
                    }
                    target.TakeDamage(blow);
                    BlowLanded?.Invoke(_data, target, blow);
                    GameAudio.Play(_data.attackSound, position, NightConditions.AlienVolume);
                    if (_data.targetsStructures)
                    {
                        // A Bruiser's blow lands hard, on a building or a marine.
                        Feedback.Impact(position, 0.35f, 9f);
                    }
                    Attacked?.Invoke();
                }
            }
            else
            {
                // Head straight in at close range; otherwise follow the A* path, or the flow field without A*.
                Vector2 direction = distance < 1.5f ? toTarget / distance : _pathing.Direction(position, targetPoint, intent);
                if (direction == Vector2.zero && distance >= 1.5f)
                {
                    direction = field.DirectionAt(position);
                }
                if (direction == Vector2.zero)
                {
                    direction = toTarget / distance;
                }
                // Round a corner, a crate or a lamp post instead of pushing into it. Close in, the alien heads straight
                // for its target, but still round a post in the way (a marine standing behind one held it there); the
                // building it's going for doesn't count.
                direction = Steering.AroundCorners(position, direction, _radius,
                    distance >= 1.5f ? Steering.Obstacles : Steering.Obstacles & ~GameLayers.StructureMask, _side);
                desired = direction * _speed;
            }

            _rb.linearVelocity = Vector2.MoveTowards(_rb.linearVelocity, desired, _data.acceleration * Time.fixedDeltaTime);
            Vector2 facing = desired.sqrMagnitude > 0.01f ? desired : toTarget;
            if (facing.sqrMagnitude > 0.0001f)
            {
                _body.right = facing;
            }
        }

        /// <summary>
        /// A Grabber heads for the shelter, takes a colonist there (if any are left to take) and runs for the nearest
        /// gate or vent at the carry speed; reaching it, it's gone with the colonist. Returns false to fall back to the
        /// normal behaviour (attacking the shelter when nobody can be taken).
        /// </summary>
        /// <summary>Joins a Bruiser's escort at this place in its ring (radians).</summary>
        public void Escort(Alien leader, float angle)
        {
            Leader = leader;
            _escortAngle = angle;
            // The ring never bumps its own Bruiser: squeezed between it and a fence or a wall, escorts would pin it.
            Physics2D.IgnoreCollision(_collider, leader._collider, true);
        }

        /// <summary>Leaves the escort (the Bruiser died, or this alien is reused): an ordinary alien again.</summary>
        void ReleaseEscort()
        {
            if (Leader != null && Leader._collider != null)
            {
                Physics2D.IgnoreCollision(_collider, Leader._collider, false);
            }
            Leader = null;
        }

        /// <summary>
        /// An escort keeps its place in the ring round its Bruiser, moving with it, so shots meet the ring first. It
        /// bites a marine who touches it and hits a building it touches, but doesn't leave its place for either. Once
        /// the Bruiser is dead it's an ordinary alien again. Returns false then.
        /// </summary>
        bool EscortUpdate(Vector2 position, ColonyGrid grid)
        {
            var leader = Leader;
            if (leader == null || !leader.isActiveAndEnabled || leader._health.IsDead)
            {
                ReleaseEscort();
                return false;
            }
            Vector2 centre = leader._rb.position;
            float ring = leader._radius + _radius + leader._data.escortGap;
            // Close to what the Bruiser is going for, the ring opens in front so it can reach it: the escorts spread
            // over the other 240 degrees (sides and back) instead of standing in its way.
            float angle = _escortAngle;
            if (leader._targetDistance < 2.5f)
            {
                Vector2 front = leader._targetPoint - centre;
                float frontAngle = front.sqrMagnitude > 0.001f ? Mathf.Atan2(front.y, front.x) : 0f;
                float share = Mathf.Repeat(_escortAngle, 2f * Mathf.PI) / (2f * Mathf.PI);
                angle = frontAngle + Mathf.PI / 3f + share * (4f * Mathf.PI / 3f);
            }
            Vector2 outward = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            Vector2 slot = centre + outward * ring;
            // No room there (a wall or the fence): fall in behind the Bruiser instead, so in a narrow street
            // the ring stretches into a short column, and step back out to the place once there's room again.
            if (Physics2D.OverlapCircle(slot, _radius * 0.9f, s_escortBlockMask) != null)
            {
                Vector2 heading = leader._rb.linearVelocity.sqrMagnitude > 0.04f ? leader._rb.linearVelocity.normalized : -outward;
                Vector2 side = new Vector2(-heading.y, heading.x) * (Mathf.Sin(angle * 3f) * 0.4f);
                slot = centre - heading * (ring + _radius * 2f * (1f + Mathf.Repeat(_escortAngle, 1f))) + side;
                outward = -heading;
            }

            if (Time.time >= _nextAttackTime)
            {
                Health hit = null;
                foreach (var marine in Marine.Alive)
                {
                    if (Vector2.Distance(position, marine.Position) - marine.Radius - _radius <= _data.attackRange)
                    {
                        hit = marine.Health;
                        break;
                    }
                }
                if (hit == null)
                {
                    foreach (var structure in Structure.All)
                    {
                        if (structure != null && !structure.IsFence && !structure.Health.IsDead
                            && Vector2.Distance(position, structure.ClosestPoint(position)) - _radius <= _data.attackRange + 0.1f)
                        {
                            hit = structure.Health;
                            break;
                        }
                    }
                }
                if (hit != null)
                {
                    _nextAttackTime = Time.time + _data.attackCooldown;
                    float blow = _data.damage * DamageScale;
                    if ((Shelter.Instance != null && hit == Shelter.Instance.Health) || (Generator.Instance != null && hit == Generator.Instance.Health))
                    {
                        blow *= _data.buildingDamage;
                    }
                    hit.TakeDamage(blow);
                    BlowLanded?.Invoke(_data, hit, blow);
                    GameAudio.Play(_data.attackSound, position, NightConditions.AlienVolume);
                    Attacked?.Invoke();
                }
            }

            Vector2 toSlot = slot - position;
            float distance = toSlot.magnitude;
            Vector2 desired;
            if (distance > 4f)
            {
                // Fallen behind (round a corner): path back to the Bruiser.
                Vector2 direction = _pathing.Direction(position, centre);
                if (direction == Vector2.zero)
                {
                    direction = grid.FieldTowardsMoving(leader, centre).DirectionAt(position);
                }
                desired = (direction == Vector2.zero ? toSlot / distance : direction) * _speed;
            }
            else
            {
                // Keep pace with the Bruiser and close the gap to the place in the ring.
                desired = leader._rb.linearVelocity + toSlot * 5f;
                if (desired.magnitude > _speed)
                {
                    desired = desired.normalized * _speed;
                }
            }
            _rb.linearVelocity = Vector2.MoveTowards(_rb.linearVelocity, desired, _data.acceleration * Time.fixedDeltaTime);
            // Facing out from the ring once in place, like a guard.
            _body.right = distance < 0.4f ? outward : (desired.sqrMagnitude > 0.01f ? desired : outward);
            return true;
        }

        bool SnatcherUpdate(Vector2 position, ColonyGrid grid)
        {
            var manager = AbductionManager.Instance;
            if (manager == null)
            {
                return false;
            }
            Vector2 goal;
            FlowField field;
            float speed = _speed;
            if (!Carrying)
            {
                var shelter = Shelter.Instance;
                if (shelter == null || shelter.Health.IsDead || !manager.CanTake)
                {
                    return false;
                }
                goal = shelter.ClosestPoint(position);
                field = grid.ShelterField;
                if ((goal - position).magnitude - _radius <= _data.attackRange + 0.1f)
                {
                    Carrying = true;
                    _escapeGoal = manager.PickEscape(position);
                    if (_carried != null)
                    {
                        if (_colonists != null && _colonists.Length > 0)
                        {
                            _carried.sprite = _colonists[UnityEngine.Random.Range(0, _colonists.Length)];
                        }
                        _carried.enabled = true;
                    }
                    GameAudio.Play(_data.grabSound, position, NightConditions.AlienVolume);
                    Grabbed?.Invoke(this);
                    return true;
                }
            }
            else
            {
                goal = _escapeGoal;
                field = grid.FieldTowards(goal);
                speed *= manager.CarrySpeed;
                if ((goal - position).magnitude < 0.9f)
                {
                    Escaped?.Invoke(this);
                    return true;
                }
            }
            Vector2 toGoal = goal - position;
            float distance = toGoal.magnitude;
            // Grabbers sneak both ways (they like alleys), but don't flank: a Grabber never gets flank orders.
            Vector2 direction = distance < 1.5f ? toGoal / Mathf.Max(distance, 0.001f)
                : _pathing.Direction(position, goal, Carrying ? AlienPathing.Intent.Escape : AlienPathing.Intent.Building);
            if (direction == Vector2.zero && distance >= 1.5f)
            {
                direction = field.DirectionAt(position);
            }
            if (direction == Vector2.zero)
            {
                direction = toGoal / Mathf.Max(distance, 0.001f);
            }
            Vector2 desired = direction * speed;
            _rb.linearVelocity = Vector2.MoveTowards(_rb.linearVelocity, desired, _data.acceleration * Time.fixedDeltaTime);
            if (desired.sqrMagnitude > 0.01f)
            {
                _body.right = desired;
            }
            return true;
        }

        /// <summary>Heads for a flare, then mills round it until something better comes (a marine in reach).</summary>
        void LureUpdate(Vector2 position, Vector2 lure)
        {
            Vector2 to = lure - position;
            float distance = to.magnitude;
            Vector2 desired;
            if (distance < 2f)
            {
                // Circling the light, slowly.
                Vector2 round = distance > 0.01f ? new Vector2(-to.y, to.x) / distance : Vector2.right;
                desired = round * (_speed * 0.35f);
            }
            else
            {
                Vector2 direction = _pathing.Direction(position, lure, AlienPathing.Intent.Building);
                if (direction == Vector2.zero)
                {
                    direction = to / distance;
                }
                direction = Steering.AroundCorners(position, direction, _radius, Steering.Obstacles, _side);
                desired = direction * _speed;
            }
            _rb.linearVelocity = Vector2.MoveTowards(_rb.linearVelocity, desired, _data.acceleration * Time.fixedDeltaTime);
            if (desired.sqrMagnitude > 0.01f)
            {
                _body.right = desired;
            }
        }

        Marine NearestMarine(Vector2 position)
        {
            Marine nearest = null;
            float best = _data.aggroRange * _data.aggroRange;
            foreach (var marine in Marine.Alive)
            {
                float d = (marine.Position - position).sqrMagnitude;
                if (d < best)
                {
                    best = d;
                    nearest = marine;
                }
            }
            return nearest;
        }
    }
}
