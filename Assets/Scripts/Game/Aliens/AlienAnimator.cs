using UnityEngine;

namespace GraveyardShift.Aliens
{
    /// <summary>
    /// Animates an alien seen from above: loops the move cycle while it walks (faster the faster it goes) and
    /// plays the bite once each time it attacks. The glowing eyes are animated frame by frame alongside the body,
    /// so they stay on the head. A Grabber carrying a colonist loops its carry cycle instead of the move cycle.
    ///
    /// Each alien type has several looks (the frames set here plus <see cref="_looks"/>); every alien picks one at
    /// random when it spawns, so a swarm isn't made of copies.
    /// </summary>
    [RequireComponent(typeof(Alien))]
    public class AlienAnimator : MonoBehaviour
    {
        [SerializeField] SpriteRenderer _body;
        [SerializeField] SpriteRenderer _eyes;
        [SerializeField] Sprite[] _move;
        [SerializeField] Sprite[] _moveEyes;
        [SerializeField] Sprite[] _bite;
        [SerializeField] Sprite[] _biteEyes;
        [Tooltip("Grabbers: the move cycle while carrying a colonist (none: the move cycle).")]
        [SerializeField] Sprite[] _carry;
        [SerializeField] Sprite[] _carryEyes;
        [Tooltip("More looks for this alien type, each with its own frames; one look (these or the ones above) is picked at random on spawn.")]
        [SerializeField] Look[] _looks = new Look[0];
        [Tooltip("Move cycle frames per second at the alien's normal speed.")]
        [SerializeField] float _moveFps = 12f;
        [SerializeField] float _biteFps = 12f;
        [Tooltip("The alien's normal speed, for scaling the move cycle.")]
        [SerializeField] float _referenceSpeed = 4f;

        /// <summary>One look of an alien type: its frames and their glowing-eye layers.</summary>
        [System.Serializable]
        public class Look
        {
            public Sprite[] move, moveEyes, bite, biteEyes, carry, carryEyes;
        }

        Look[] _all;
        Look _look;
        Rigidbody2D _rb;
        Alien _alien;
        float _movePhase;
        float _biteTime = -1f;

        void Awake()
        {
            _rb = GetComponent<Rigidbody2D>();
            _alien = GetComponent<Alien>();
            _alien.Attacked += () => _biteTime = 0f;
            var first = new Look { move = _move, moveEyes = _moveEyes, bite = _bite, biteEyes = _biteEyes, carry = _carry, carryEyes = _carryEyes };
            _all = new Look[_looks.Length + 1];
            _all[0] = first;
            _looks.CopyTo(_all, 1);
            _look = first;
        }

        void OnEnable()
        {
            _biteTime = -1f;
            _movePhase = 0f;
            _nextBlink = Time.time + Random.Range(0.5f, 6f);
            // Aliens are pooled, so a reused one gets a new look too.
            _look = _all[Random.Range(0, _all.Length)];
            if (_look.move != null && _look.move.Length > 0)
            {
                Show(_look.move, _look.moveEyes, 0);
            }
        }

        void Update()
        {
            var bite = _look.bite;
            if (_biteTime >= 0f && bite != null && bite.Length > 0)
            {
                int frame = (int)(_biteTime * _biteFps);
                if (frame < bite.Length)
                {
                    Show(bite, _look.biteEyes, frame);
                    _biteTime += Time.deltaTime;
                    return;
                }
                _biteTime = -1f;
            }
            var move = _look.move;
            if (move == null || move.Length == 0)
            {
                return;
            }
            float speed = _rb != null ? _rb.linearVelocity.magnitude : 0f;
            if (speed > 0.2f)
            {
                _movePhase += Time.deltaTime * _moveFps * Mathf.Clamp(speed / _referenceSpeed, 0.4f, 2f);
            }
            else
            {
                _movePhase = 0f;   // standing still: the first frame
            }
            bool carrying = _alien.Carrying && _look.carry != null && _look.carry.Length > 0;
            var frames = carrying ? _look.carry : move;
            Show(frames, carrying ? _look.carryEyes : _look.moveEyes, (int)_movePhase % frames.Length);
        }

        // ---------- The eyes in the dark ----------

        /// <summary>The eyes' tint outside a flashlight beam, and inside one (they catch the light).</summary>
        static readonly Color EyesDark = new(0.8f, 0.8f, 0.8f, 1f), EyesLit = Color.white;
        float _nextBlink, _blinkUntil, _nextBeamCheck;
        bool _inBeam;

        /// <summary>Now and then the eyes blink shut for a moment; in a flashlight's beam they shine brighter.</summary>
        void LateUpdate()
        {
            if (_eyes == null)
            {
                return;
            }
            if (Time.time >= _nextBlink)
            {
                _blinkUntil = Time.time + Random.Range(0.08f, 0.16f);
                _nextBlink = Time.time + Random.Range(2f, 6f);
            }
            if (Time.time >= _nextBeamCheck)
            {
                _nextBeamCheck = Time.time + 0.12f;
                _inBeam = InBeam(transform.position);
            }
            _eyes.enabled = Time.time >= _blinkUntil;
            var c = _inBeam ? EyesLit : EyesDark;
            // Keep the alpha (the dawn fade sets it on every sprite).
            _eyes.color = new Color(c.r, c.g, c.b, _eyes.color.a);
        }

        /// <summary>Inside some flashlight's beam (a light that isn't all round) and in its reach.</summary>
        static bool InBeam(Vector2 position)
        {
            foreach (var light in World.ShadowSources.Lights)
            {
                if (light == null || !light.isActiveAndEnabled || light.pointLightOuterAngle >= 359f)
                {
                    continue;
                }
                Vector2 d = position - (Vector2)light.transform.position;
                if (d.sqrMagnitude < light.pointLightOuterRadius * light.pointLightOuterRadius
                    && Vector2.Angle(light.transform.up, d) <= light.pointLightOuterAngle * 0.5f)
                {
                    return true;
                }
            }
            return false;
        }

        void Show(Sprite[] body, Sprite[] eyes, int frame)
        {
            _body.sprite = body[frame];
            if (_eyes != null && eyes != null && frame < eyes.Length)
            {
                _eyes.sprite = eyes[frame];
            }
        }
    }
}
