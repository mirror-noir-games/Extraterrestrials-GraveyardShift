using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace GraveyardShift.World
{
    /// <summary>
    /// Marks a light that casts shadows from buildings, props, turrets and marines (flashlights, floodlights), always on
    /// (there's no setting: a busy night runs fine in the browser too). Also lists the light for the aliens' blob shadows.
    /// </summary>
    [RequireComponent(typeof(Light2D))]
    public class ShadowLight : MonoBehaviour
    {
        public const float Intensity = 0.85f;

        Light2D _light;

        void OnEnable()
        {
            _light = GetComponent<Light2D>();
            _light.shadowsEnabled = true;
            _light.shadowIntensity = Intensity;
            ShadowSources.Add(_light);
        }

        void OnDisable() => ShadowSources.Remove(_light);
    }
}
