using GraveyardShift.Sound;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace GraveyardShift.World
{
    /// <summary>
    /// A fire on the map (a bonfire, a burning barrel): plays its animation, flickers its light and loops the
    /// crackle, which fades with distance like the other sounds.
    /// </summary>
    public class Fire : MonoBehaviour
    {
        [SerializeField] SpriteRenderer _sprite;
        [SerializeField] Sprite[] _frames;
        [SerializeField] float _framesPerSecond = 9f;
        [SerializeField] Light2D _light;
        [SerializeField] float _intensity = 1.2f;
        [Tooltip("How much the light's intensity wavers, as a fraction of it.")]
        [SerializeField] float _flicker = 0.3f;

        float _offset;
        float _radius;

        void Awake()
        {
            // Fires shouldn't flicker in step with each other.
            _offset = Random.value * 100f;
            if (_light != null)
            {
                _radius = _light.pointLightOuterRadius;
            }
        }

        void OnEnable() => ShadowSources.Add(_light);

        void OnDisable() => ShadowSources.Remove(_light);

        void Start()
        {
            var library = GameAudio.Library;
            if (library != null && library.fire != null)
            {
                SoundLoop.Attach(gameObject, library.fire).Playing = true;
            }
        }

        void Update()
        {
            float t = Time.time + _offset;
            if (_frames != null && _frames.Length > 0)
            {
                _sprite.sprite = _frames[(int)(t * _framesPerSecond) % _frames.Length];
            }
            if (_light != null)
            {
                float wave = Mathf.PerlinNoise1D(t * 6f) * 2f - 1f;
                _light.intensity = _intensity * (1f + _flicker * wave);
                _light.pointLightOuterRadius = _radius * (1f + 0.08f * wave);
            }
        }
    }
}
