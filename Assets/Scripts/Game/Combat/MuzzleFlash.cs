using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.Serialization;

namespace GraveyardShift.Combat
{
    /// <summary>
    /// The flash at a gun's barrel: a sprite and a short light. Two styles, compared in Dev_MuzzleFlash (per shot
    /// for every gun but the machine gun, which loops; set on each WeaponData):
    /// <see cref="Style.PerShot"/> shows one of the gun's looks, picked at random, for a moment on each round, with the
    /// light fading out after it; <see cref="Style.Loop"/> cycles through the looks for as long as the gun keeps firing,
    /// with a flickering light. The looks and light come from the weapon's <see cref="WeaponData"/>, or from this
    /// component for a turret. At most <see cref="MaxLights"/> flash lights are on at once; past that a flash shows
    /// its sprite only.
    /// </summary>
    public class MuzzleFlash : MonoBehaviour
    {
        public enum Style { PerShot, Loop }

        /// <summary>Flash lights allowed on at once across the map, so a big fight doesn't stack up lights.</summary>
        public const int MaxLights = 8;
        static int s_lit;

        [Tooltip("What fires: a Weapon or a Turret (anything that is an IShotSource).")]
        [FormerlySerializedAs("_weapon")]
        [SerializeField] MonoBehaviour _source;
        [SerializeField] SpriteRenderer _sprite;
        [SerializeField] Light2D _light;
        [SerializeField] Style _style = Style.PerShot;
        [Tooltip("Use the style above even when the weapon has its own (the comparison in Dev_MuzzleFlash).")]
        [SerializeField] bool _overrideStyle;
        [Tooltip("Looks used when the source has no WeaponData (turrets).")]
        [SerializeField] Sprite[] _looks = new Sprite[0];
        [Tooltip("Light radius (cells) and brightness when the source has no WeaponData.")]
        [SerializeField] float _lightRadius = 3f, _lightIntensity = 1.2f;
        [Tooltip("Per shot: seconds the sprite shows, and seconds the light then takes to fade out.")]
        [SerializeField] float _holdSeconds = 0.05f, _fadeSeconds = 0.05f;
        [Tooltip("Loop: looks shown per second.")]
        [SerializeField] float _loopFps = 24f;

        IShotSource _shots;
        float _shownAt = float.NegativeInfinity;
        float _loopUntil = float.NegativeInfinity;
        float _loopStart;
        int _lastLook = -1;
        int _loopFrame = -1;
        bool _holdsLight;

        /// <summary>The weapon's own style, or this flash's for a turret.</summary>
        Style CurrentStyle => !_overrideStyle && _shots?.FlashData != null ? _shots.FlashData.flashStyle : _style;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetLights() => s_lit = 0;

        void Awake() => _shots = _source as IShotSource;

        void OnEnable()
        {
            if (_shots != null)
            {
                _shots.Fired += OnFired;
            }
            Hide();
        }

        void OnDisable()
        {
            if (_shots != null)
            {
                _shots.Fired -= OnFired;
            }
            Hide();
        }

        Sprite[] Looks => _shots?.FlashData != null ? _shots.FlashData.muzzleFlashes : _looks;
        float Radius => _shots?.FlashData != null ? _shots.FlashData.flashLightRadius : _lightRadius;
        float Intensity => _shots?.FlashData != null ? _shots.FlashData.flashLightIntensity : _lightIntensity;

        void OnFired()
        {
            if (_loopFrame < 0)
            {
                _loopStart = Time.time;
            }
            _shownAt = Time.time;
            // Loop: keep going while the next round is due; a little slack so one late round doesn't break it.
            _loopUntil = Time.time + Mathf.Max(_shots.ShotInterval * 1.35f, 0.1f);
            if (CurrentStyle == Style.PerShot)
            {
                ShowLook(RandomLook());
            }
            TakeLight();
        }

        int RandomLook()
        {
            int count = Looks.Length;
            if (count <= 1)
            {
                return 0;
            }
            int look = Random.Range(0, count - 1);
            if (look >= _lastLook)
            {
                look++;
            }
            return look;
        }

        void ShowLook(int look)
        {
            var looks = Looks;
            if (looks.Length == 0 || _sprite == null)
            {
                return;
            }
            _lastLook = look % looks.Length;
            _sprite.sprite = looks[_lastLook];
            _sprite.flipY = Random.value < 0.5f;
            _sprite.enabled = true;
        }

        void TakeLight()
        {
            if (_light == null || Radius <= 0f || _holdsLight)
            {
                return;
            }
            if (s_lit >= MaxLights)
            {
                return;
            }
            s_lit++;
            _holdsLight = true;
            _light.pointLightOuterRadius = Radius;
            _light.enabled = true;
        }

        void DropLight()
        {
            if (!_holdsLight)
            {
                return;
            }
            s_lit--;
            _holdsLight = false;
            if (_light != null)
            {
                _light.enabled = false;
            }
        }

        void Hide()
        {
            if (_sprite != null)
            {
                _sprite.enabled = false;
            }
            DropLight();
            _loopFrame = -1;
        }

        void LateUpdate()
        {
            if (CurrentStyle == Style.PerShot)
            {
                float age = Time.time - _shownAt;
                if (_sprite != null && _sprite.enabled && age >= _holdSeconds)
                {
                    _sprite.enabled = false;
                }
                if (_holdsLight)
                {
                    float fade = age <= _holdSeconds ? 1f : 1f - (age - _holdSeconds) / Mathf.Max(_fadeSeconds, 0.001f);
                    if (fade <= 0f)
                    {
                        DropLight();
                    }
                    else
                    {
                        _light.intensity = Intensity * fade;
                    }
                }
                return;
            }

            if (Time.time >= _loopUntil)
            {
                if (_loopFrame >= 0)
                {
                    Hide();
                }
                return;
            }
            int frame = Mathf.FloorToInt((Time.time - _loopStart) * _loopFps);
            if (frame != _loopFrame)
            {
                _loopFrame = frame;
                ShowLook(RandomLook());
                if (_holdsLight)
                {
                    _light.intensity = Intensity * Random.Range(0.7f, 1f);
                }
            }
        }
    }
}
