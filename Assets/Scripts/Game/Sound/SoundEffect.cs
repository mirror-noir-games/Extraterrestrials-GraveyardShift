using UnityEngine;

namespace GraveyardShift.Sound
{
    /// <summary>
    /// One sound effect: its versions (one is picked at random each time), how loud it is, and how often it may
    /// play at once, so a swarm or a machine gun doesn't stack up hundreds of copies.
    /// </summary>
    [CreateAssetMenu(menuName = "Graveyard Shift/Sound Effect", fileName = "Sound")]
    public class SoundEffect : ScriptableObject
    {
        public AudioClip[] clips = new AudioClip[0];
        [Range(0f, 1f)] public float volume = 0.8f;
        [Tooltip("Random pitch either side of 1, so repeats don't sound identical.")]
        [Range(0f, 0.5f)] public float pitchVariance = 0.06f;
        [Tooltip("Most copies playing at once; the oldest is cut off for a new one.")]
        [Min(1)] public int maxVoices = 4;
        [Tooltip("Shortest gap between two starts, in seconds.")]
        [Min(0f)] public float minInterval = 0.03f;
        [Tooltip("How much it fades with distance from the camera (0 = heard everywhere, like an alarm).")]
        [Range(0f, 1f)] public float falloff = 1f;
        [Tooltip("Ambient sounds on the map (fires, the generator, fans): heard within this many cells of the marine you " +
                 "control, louder the closer you are (0 = the usual: full volume anywhere on screen, fading off it).")]
        [Min(0f)] public float range;

        public AudioClip PickClip() => clips.Length == 0 ? null : clips[Random.Range(0, clips.Length)];
    }
}
