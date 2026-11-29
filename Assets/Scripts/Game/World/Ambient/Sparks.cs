using UnityEngine;

namespace GraveyardShift.World
{
    /// <summary>
    /// Sparks spitting from the generator or a junction box while the generator is hurt below its line: a short
    /// burst animation now and then, more often the worse it gets. Nothing while it's fine or once it's down.
    /// </summary>
    public class Sparks : MonoBehaviour
    {
        [SerializeField] SpriteRenderer _sprite;
        [SerializeField] Sprite[] _frames;
        [SerializeField] float _framesPerSecond = 16f;
        [Tooltip("Seconds between bursts at the generator's degraded line; it halves toward 0 health.")]
        [SerializeField] Vector2 _interval = new(3f, 9f);

        float _next;
        float _start = -1f;

        public void Setup(SpriteRenderer sprite, Sprite[] frames)
        {
            _sprite = sprite;
            _frames = frames;
        }

        void Awake()
        {
            _sprite.enabled = false;
            _next = Time.time + Random.Range(_interval.x, _interval.y);
        }

        void Update()
        {
            if (_frames == null || _frames.Length == 0)
            {
                return;
            }
            float now = Time.time;
            if (_start >= 0f)
            {
                int frame = (int)((now - _start) * _framesPerSecond);
                if (frame >= _frames.Length)
                {
                    _start = -1f;
                    _sprite.enabled = false;
                }
                else
                {
                    _sprite.sprite = _frames[frame];
                }
                return;
            }
            if (now < _next)
            {
                return;
            }
            var generator = Generator.Instance;
            bool hurt = Power.Unsteady;
            float worse = generator != null ? Mathf.Clamp01(1f - generator.Health.Fraction / Mathf.Max(0.01f, generator.DegradedBelow)) : 0f;
            _next = now + Random.Range(_interval.x, _interval.y) * Mathf.Lerp(1f, 0.4f, worse);
            if (!hurt || !AmbientView.Near(transform.position))
            {
                return;
            }
            _start = now;
            _sprite.enabled = true;
            _sprite.flipX = Random.value < 0.5f;
            _sprite.sprite = _frames[0];
            Sound.GameAudio.Play(Sound.GameAudio.Library?.sparks, transform.position);
        }
    }
}
