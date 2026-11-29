using UnityEngine;

namespace GraveyardShift.World
{
    /// <summary>
    /// A windsock by a landing pad: drawn blowing east and mirrored when the wind blows west (its pole stays put), it
    /// flaps faster the stronger tonight's wind is.
    /// </summary>
    public class Windsock : MonoBehaviour
    {
        [SerializeField] SpriteRenderer _sprite;
        [SerializeField] Sprite[] _frames;
        [SerializeField] float _framesPerSecond = 8f;

        float _phase;
        Sound.SoundLoop _loop;

        public void Setup(SpriteRenderer sprite, Sprite[] frames)
        {
            _sprite = sprite;
            _frames = frames;
        }

        void Start()
        {
            _phase = Random.value * 10f;
            // Drawn blowing east; the night's wind comes mostly from the west, so it's only ever mirrored.
            _sprite.flipX = NightWeather.Wind.x < 0f;
            var flutter = Sound.GameAudio.Library != null ? Sound.GameAudio.Library.windsockFlutter : null;
            if (flutter != null)
            {
                // Only a real wind (rain, storms) makes the sock audible.
                _loop = Sound.SoundLoop.Attach(gameObject, flutter);
                _loop.Playing = NightWeather.Wind.magnitude >= 0.35f;
            }
        }

        void Update()
        {
            if (_frames == null || _frames.Length == 0 || !AmbientView.Near(transform.position))
            {
                return;
            }
            float strength = NightWeather.Wind.magnitude;
            _phase += Time.deltaTime * _framesPerSecond * Mathf.Lerp(0.2f, 1.6f, strength);
            _sprite.sprite = _frames[(int)_phase % _frames.Length];
        }
    }
}
