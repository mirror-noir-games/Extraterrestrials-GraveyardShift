using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace GraveyardShift.Marines
{
    /// <summary>
    /// A marine's flashlight stutters when they're badly hurt (below <see cref="HurtBelow"/> of their health) or
    /// panicking alone (the trait): short dips and the odd blackout, more often the worse it gets. Added by the
    /// marine at startup.
    /// </summary>
    public class FlashlightFlicker : MonoBehaviour
    {
        public const float HurtBelow = 0.3f;

        Marine _marine;
        MarineAI _ai;
        Light2D _light;
        float _intensity, _nextChange, _until, _dip = 1f;

        public static void AddTo(Marine marine)
        {
            var flashlight = marine.transform.Find("Body/Flashlight");
            if (flashlight == null || !flashlight.TryGetComponent(out Light2D light))
            {
                return;
            }
            var flicker = marine.gameObject.AddComponent<FlashlightFlicker>();
            flicker._marine = marine;
            flicker._light = light;
            flicker._intensity = light.intensity;
            flicker._ai = marine.GetComponent<MarineAI>();
        }

        void Update()
        {
            if (_light == null || !_light.enabled || _marine.Health.IsDead)
            {
                return;
            }
            float health = _marine.Health.Fraction;
            bool panicking = _ai != null && _ai.enabled && _ai.Panicking;
            // 0 when fine, toward 1 the worse it gets.
            float trouble = Mathf.Max(health < HurtBelow ? 1f - health / HurtBelow * 0.6f : 0f, panicking ? 0.5f : 0f);
            if (trouble <= 0f)
            {
                _light.intensity = _intensity;
                return;
            }
            if (Time.time >= _nextChange)
            {
                // A dip every so often: mostly a quick dim, sometimes a moment of black.
                _nextChange = Time.time + Random.Range(0.25f, 2.2f) / (0.5f + trouble);
                bool black = Random.value < 0.25f * trouble;
                _dip = black ? 0f : Random.Range(0.35f, 0.75f);
                _until = Time.time + (black ? Random.Range(0.08f, 0.3f) : Random.Range(0.04f, 0.12f));
            }
            _light.intensity = Time.time < _until ? _intensity * _dip : _intensity;
        }
    }
}
