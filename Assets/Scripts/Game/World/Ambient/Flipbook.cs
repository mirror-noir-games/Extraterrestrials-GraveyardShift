using UnityEngine;

namespace GraveyardShift.World
{
    /// <summary>
    /// A looping animation on the map: a roof fan, a scrubber's intake, the anemometer, drying lines in the wind. A
    /// powered one runs at the power on its circuit and spins down (about two seconds) when the power goes and back up
    /// when it returns; a wind-driven one runs faster in a stronger wind; the generator's own fan runs while it does. Off screen it keeps time but doesn't draw.
    /// </summary>
    public class Flipbook : MonoBehaviour
    {
        public enum Drive { Always, Powered, Wind, Generator }

        [SerializeField] SpriteRenderer _sprite;
        [SerializeField] Sprite[] _frames;
        [SerializeField] float _framesPerSecond = 12f;
        [SerializeField] Drive _drive;
        [Tooltip("Powered: the lamp whose breaker circuit this is on (null: on no breaker).")]
        [SerializeField] Floodlight _circuit;
        [Tooltip("Seconds to spin down from full speed (and back up).")]
        [SerializeField] float _spinTime = 2f;
        [Tooltip("Loops the fan hum here (not on every fan, so a block of roofs doesn't drone).")]
        [SerializeField] bool _hum;

        float _phase;
        float _speed = 1f;
        Sound.SoundLoop _loop;

        public void Setup(SpriteRenderer sprite, Sprite[] frames, float framesPerSecond, Drive drive, Floodlight circuit, bool hum = false)
        {
            _hum = hum;
            _sprite = sprite;
            _frames = frames;
            _framesPerSecond = framesPerSecond;
            _drive = drive;
            _circuit = circuit;
        }

        void Awake() => _phase = Random.value * 100f;

        void Start()
        {
            var hum = Sound.GameAudio.Library != null ? Sound.GameAudio.Library.fanHum : null;
            if (_hum && hum != null)
            {
                _loop = Sound.SoundLoop.Attach(gameObject, hum);
            }
        }

        void Update()
        {
            if (_frames == null || _frames.Length == 0)
            {
                return;
            }
            float target = _drive switch
            {
                Drive.Powered => Power.Level(_circuit),
                Drive.Wind => 0.25f + 1.75f * NightWeather.Wind.magnitude,
                // The generator's own fan runs while it does, whatever the breakers do.
                Drive.Generator => Power.Generator() > 0f ? 1f : 0f,
                _ => 1f,
            };
            _speed = Mathf.MoveTowards(_speed, target, Time.deltaTime / Mathf.Max(0.01f, _spinTime));
            _phase += Time.deltaTime * _framesPerSecond * _speed;
            if (_loop != null)
            {
                // The hum winds down with the fan.
                _loop.Playing = _speed > 0.02f;
                _loop.VolumeScale = _speed;
                _loop.Pitch = Mathf.Lerp(0.6f, 1f, _speed);
            }
            if (AmbientView.Near(transform.position))
            {
                _sprite.sprite = _frames[(int)_phase % _frames.Length];
            }
        }
    }
}
