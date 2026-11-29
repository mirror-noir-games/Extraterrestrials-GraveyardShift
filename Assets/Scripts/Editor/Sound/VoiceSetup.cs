using System.Collections.Generic;
using System.IO;
using GraveyardShift.Sound;
using UnityEditor;
using UnityEngine;

namespace GraveyardShift.Editor
{
    /// <summary>
    /// Builds Resources/VoiceLibrary.asset from Tools/Audio/voices.json (the approved lines, who says them, each
    /// marine's voice) and the clips in Assets/Audio/Voice/&lt;voice&gt;/&lt;line&gt;.mp3 made by
    /// Tools/Audio/generate_voices.py (night lines through Tools/Audio/radio_filter.py). Safe to run again.
    /// </summary>
    public static class VoiceSetup
    {
        const string Manifest = "Tools/Audio/voices.json";
        const string ClipFolder = "Assets/Audio/Voice";
        const string LibraryPath = "Assets/Resources/VoiceLibrary.asset";

        static readonly string[] VoiceFolders = { "okafor", "lindqvist", "moreno", "recruit_a", "recruit_b", "control", "ilic", "shale" };

        [System.Serializable]
        class ManifestLine
        {
            public string id;
            public string @event;
            public string text;
        }

        [System.Serializable]
        class ManifestLines
        {
            public ManifestLine[] lines;
        }

        [MenuItem("Tools/Graveyard Shift/Audio/Set Up Voices")]
        public static string Run()
        {
            if (!File.Exists(Manifest))
            {
                return $"{Manifest} not found";
            }
            AssetDatabase.Refresh();
            string json = File.ReadAllText(Manifest);
            var lines = JsonUtility.FromJson<ManifestLines>(json).lines;
            var library = AssetDatabase.LoadAssetAtPath<VoiceLibrary>(LibraryPath);
            if (library == null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LibraryPath));
                library = ScriptableObject.CreateInstance<VoiceLibrary>();
                AssetDatabase.CreateAsset(library, LibraryPath);
            }

            int clips = 0;
            var built = new List<VoiceLibrary.Line>();
            foreach (var line in lines)
            {
                var entry = new VoiceLibrary.Line { id = line.id, group = line.@event, text = line.text, clips = new AudioClip[VoiceLibrary.VoiceCount] };
                for (int v = 0; v < VoiceFolders.Length; v++)
                {
                    var clip = AssetDatabase.LoadAssetAtPath<AudioClip>($"{ClipFolder}/{VoiceFolders[v]}/{line.id}.mp3");
                    entry.clips[v] = clip;
                    if (clip != null)
                    {
                        clips++;
                    }
                }
                built.Add(entry);
            }
            library.lines = built.ToArray();
            library.speakers = Speakers(json);
            EditorUtility.SetDirty(library);
            AssetDatabase.SaveAssets();
            return $"{built.Count} lines, {clips} clips, {library.speakers.Length} speakers";
        }

        /// <summary>The "speakers" map of the manifest (surname to voice folder), read by hand since JsonUtility has no dictionaries.</summary>
        static VoiceLibrary.Speaker[] Speakers(string json)
        {
            var result = new List<VoiceLibrary.Speaker>();
            int start = json.IndexOf("\"speakers\"");
            if (start < 0)
            {
                return result.ToArray();
            }
            int open = json.IndexOf('{', start), close = json.IndexOf('}', open);
            foreach (var pair in json.Substring(open + 1, close - open - 1).Split(','))
            {
                var parts = pair.Split(':');
                if (parts.Length != 2)
                {
                    continue;
                }
                string surname = parts[0].Trim().Trim('"');
                int voice = System.Array.IndexOf(VoiceFolders, parts[1].Trim().Trim('"'));
                if (voice >= 0)
                {
                    result.Add(new VoiceLibrary.Speaker { surname = surname, voice = (VoiceLibrary.Voice)voice });
                }
            }
            return result.ToArray();
        }
    }
}
