using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace GraveyardShift.World
{
    /// <summary>
    /// A small light drawn as an unlit sprite (it shows in the dark without a Light2D): a lit window or skylight, an
    /// antenna's red beacon, a landing pad's chase lights, a status lamp. It follows the power on its circuit, goes
    /// out in a power cut or when the generator is down, and stutters while the generator is hurt. Some have real
    /// small lights too (no shadows) that follow it: the grow pods' spill, the warm light around lit windows.
    /// </summary>
    public class Glow : MonoBehaviour
    {
        public enum Pattern { Steady, Blink, Chase, Flicker }

        [SerializeField] SpriteRenderer _sprite;
        [SerializeField] Pattern _pattern;
        [Tooltip("Seconds per cycle (Blink, Chase).")]
        [SerializeField] float _period = 1.5f;
        [Tooltip("Blink: the part of the cycle the light is on. Chase: this light's place in the run, 0 to 1.")]
        [SerializeField] float _phase = 0.15f;
        [SerializeField] Floodlight _circuit;
        [SerializeField] Light2D[] _lights = new Light2D[0];

        Color _color;
        float[] _lightIntensity;
        float _offset;
        float _nextStutter;
        bool _stutterOff;

        public void Setup(SpriteRenderer sprite, Pattern pattern, float period, float phase, Floodlight circuit, params Light2D[] lights)
        {
            _sprite = sprite;
            _pattern = pattern;
            _period = period;
            _phase = phase;
            _circuit = circuit;
            _lights = System.Array.FindAll(lights ?? new Light2D[0], l => l != null);
        }

        void Awake()
        {
            _color = _sprite.color;
            _lightIntensity = System.Array.ConvertAll(_lights, l => l.intensity);
            // Blinkers and flickering windows don't keep step with each other; a chase run does.
            _offset = _pattern == Pattern.Chase ? 0f : Random.value * 10f;
        }

        void Update()
        {
            if (!AmbientView.Near(transform.position))
            {
                return;
            }
            float power = Power.Level(_circuit);
            float t = Time.time + _offset;
            float on = _pattern switch
            {
                Pattern.Blink => Mathf.Repeat(t / _period, 1f) < _phase ? 1f : 0f,
                Pattern.Chase => Mathf.Repeat(t / _period - _phase, 1f) < 0.2f ? 1f : 0.15f,
                Pattern.Flicker => Mathf.PerlinNoise1D(t * 3f) > 0.35f ? 1f : 0.3f,
                _ => 1f,
            };
            if (power > 0f && Power.Unsteady)
            {
                if (Time.time >= _nextStutter)
                {
                    _nextStutter = Time.time + Random.Range(0.05f, 0.5f);
                    _stutterOff = Random.value < 0.3f;
                }
                if (_stutterOff)
                {
                    on *= 0.2f;
                }
            }
            float level = on * power;
            var color = _color;
            color.a *= level;
            _sprite.color = color;
            for (int i = 0; i < _lights.Length; i++)
            {
                _lights[i].intensity = _lightIntensity[i] * level;
            }
        }
    }
}
