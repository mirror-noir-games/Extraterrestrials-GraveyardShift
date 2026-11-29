using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace GraveyardShift.World
{
    /// <summary>
    /// A generator-powered light: steady while the generator is fine; below half the generator's health it dims and
    /// flickers, and at 0% it goes out.
    /// </summary>
    [RequireComponent(typeof(Light2D))]
    public class Floodlight : MonoBehaviour
    {
        Light2D _light;
        float _intensity;
        float _nextFlicker;

        /// <summary>
        /// The floodlights' shadows are lighter and softer than the flashlights' (ShadowLight.Intensity): the post's own
        /// base throws a wedge from its lamp that never moves, and at full strength it read as a black slab.
        /// </summary>
        public const float ShadowStrength = 0.5f, ShadowSoftness = 0.75f;

        void Awake()
        {
            _light = GetComponent<Light2D>();
            _intensity = _light.intensity;
        }

        // After ShadowLight has switched the shadows on (OnEnable runs before any Start).
        void Start()
        {
            _light.shadowIntensity = ShadowStrength;
            _light.shadowSoftness = ShadowSoftness;
        }

        /// <summary>Off at the breaker (the lights-out side task), whatever the generator does.</summary>
        public bool PowerCut { get; set; }

        /// <summary>Every floodlight out: the colony's power is cut (the power cut, SideTasks).</summary>
        public static bool Blackout { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Blackout = false;

        void Update()
        {
            if (PowerCut || Blackout)
            {
                _light.intensity = 0f;
                return;
            }
            // Full power above the generator's line (half, a quarter with the backup battery); then dimming toward a
            // quarter, and off at 0.
            float power = Power.Generator();
            if (!Power.Unsteady || power <= 0f)
            {
                _light.intensity = _intensity * power;
                return;
            }
            if (Time.time >= _nextFlicker)
            {
                _nextFlicker = Time.time + Random.Range(0.05f, 0.4f);
                bool dark = Random.value < 0.35f;
                _light.intensity = power * (dark ? _intensity * Random.Range(0f, 0.3f) : _intensity * Random.Range(0.7f, 1f));
                if (dark && Random.value < 0.08f)
                {
                    // Now and then the lamp buzzes as it cuts out (not on every flicker, or the lamps would chatter).
                    Sound.GameAudio.Play(Sound.GameAudio.Library?.lightFlicker, transform.position);
                }
            }
        }
    }
}
