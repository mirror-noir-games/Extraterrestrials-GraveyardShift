using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace GraveyardShift.World
{
    /// <summary>
    /// A few moths circling a lit lamp: single pale pixels on wobbling orbits around the lamp head. They scatter
    /// (hide) while the lamp is out and come back when it's lit. Rain and storms keep them away.
    /// </summary>
    public class Moths : MonoBehaviour
    {
        [SerializeField] Light2D _lamp;
        [SerializeField] SpriteRenderer[] _moths;
        [SerializeField] float _radius = 0.55f;

        float[] _speed;
        float[] _offset;

        public void Setup(Light2D lamp, SpriteRenderer[] moths)
        {
            _lamp = lamp;
            _moths = moths;
        }

        void Awake()
        {
            _speed = new float[_moths.Length];
            _offset = new float[_moths.Length];
            for (int i = 0; i < _moths.Length; i++)
            {
                _speed[i] = Random.Range(1.6f, 3.2f) * (Random.value < 0.5f ? -1f : 1f);
                _offset[i] = Random.value * 50f;
            }
        }

        void Update()
        {
            bool near = AmbientView.Near(transform.position);
            bool lit = _lamp != null && _lamp.intensity > 0.3f && NightWeather.Wind.magnitude < 0.35f;
            for (int i = 0; i < _moths.Length; i++)
            {
                var moth = _moths[i];
                moth.enabled = near && lit;
                if (!moth.enabled)
                {
                    continue;
                }
                float t = Time.time + _offset[i];
                float angle = t * _speed[i];
                float radius = _radius * (0.5f + 0.5f * Mathf.PerlinNoise1D(t * 0.9f));
                moth.transform.localPosition = new Vector3(Mathf.Cos(angle) * radius, Mathf.Sin(angle * 1.3f) * radius * 0.8f, 0f);
            }
        }
    }
}
