using System;
using UnityEngine;

namespace GraveyardShift.Sound
{
    /// <summary>
    /// The voice lines (Resources/VoiceLibrary.asset): each approved line with its text and one clip per voice that
    /// says it, grouped by the event it belongs to, plus which voice each marine has. Built from
    /// Tools/Audio/voices.json and Assets/Audio/Voice by Tools → Graveyard Shift → Audio → Set Up Voices.
    /// </summary>
    public class VoiceLibrary : ScriptableObject
    {
        public enum Voice { Okafor, Lindqvist, Moreno, RecruitA, RecruitB, Control, Ilic, Shale }

        public const int VoiceCount = 8;

        [Serializable]
        public class Line
        {
            public string id;
            [Tooltip("The event the line belongs to (n_wave, d_turret...); one line of the group is picked at random.")]
            public string group;
            public string text;
            [Tooltip("One clip per voice (in Voice order); empty where that voice doesn't say it.")]
            public AudioClip[] clips = new AudioClip[VoiceCount];
        }

        [Serializable]
        public class Speaker
        {
            public string surname;
            public Voice voice;
        }

        public Line[] lines = Array.Empty<Line>();
        [Tooltip("Which voice each marine speaks with, by surname.")]
        public Speaker[] speakers = Array.Empty<Speaker>();
        [Range(0f, 1f)] public float volume = 0.9f;
    }
}
