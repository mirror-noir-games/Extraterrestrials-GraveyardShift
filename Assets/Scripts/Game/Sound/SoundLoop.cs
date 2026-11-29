using UnityEngine;

namespace GraveyardShift.Sound
{
    /// <summary>
    /// A looping sound attached to something in the world (a flamethrower, the generator), panned and faded like
    /// GameAudio's one-shots. Turn it on and off with Playing; it fades in and out quickly instead of clicking.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public class SoundLoop : MonoBehaviour
    {
        const float FadeSpeed = 8f;

        AudioSource _source;
        SoundEffect _effect;
        float _fade;

        public bool Playing { get; set; }
        /// <summary>Multiplies the effect's volume, e.g. a damaged generator running unevenly.</summary>
        public float VolumeScale { get; set; } = 1f;
        public float Pitch { get; set; } = 1f;

        /// <summary>Adds a loop for this effect to an object (or returns the one already set up there).</summary>
        public static SoundLoop Attach(GameObject owner, SoundEffect effect)
        {
            var loop = owner.GetComponent<SoundLoop>();
            if (loop == null)
            {
                loop = owner.AddComponent<SoundLoop>();
            }
            loop.SetEffect(effect);
            return loop;
        }

        void Awake()
        {
            _source = GetComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.loop = true;
            _source.spatialBlend = 0f;
        }

        public void SetEffect(SoundEffect effect)
        {
            if (_effect == effect)
            {
                return;
            }
            _effect = effect;
            _source.Stop();
            _source.clip = effect != null ? effect.PickClip() : null;
            _fade = 0f;
        }

        void Update()
        {
            bool on = Playing && _effect != null && _source.clip != null;
            _fade = Mathf.MoveTowards(_fade, on ? 1f : 0f, FadeSpeed * Time.unscaledDeltaTime);
            if (_fade <= 0f)
            {
                if (_source.isPlaying)
                {
                    _source.Stop();
                }
                return;
            }
            GameAudio.Place(transform.position, _effect.falloff, _effect.range, out float volume, out float pan);
            _source.volume = volume * _effect.volume * VolumeScale * _fade * GameSettings.Effects * GameAudio.Duck;
            _source.panStereo = pan;
            _source.pitch = Pitch;
            if (!_source.isPlaying)
            {
                // Start somewhere in the loop so several copies don't phase against each other.
                _source.time = Random.Range(0f, _source.clip.length * 0.9f);
                _source.Play();
            }
        }

        void OnDisable() => _fade = 0f;
    }
}
