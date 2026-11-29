using UnityEditor;
using UnityEngine;

namespace GraveyardShift.Editor
{
    /// <summary>
    /// Import settings for generated audio. Sound effects are mono (GameAudio pans them itself) and decompressed on
    /// load so they start instantly; loops stay compressed in memory. Music streams. Voice lines are mono and stay
    /// compressed in memory (there are a few hundred).
    /// </summary>
    public class AudioImportSettings : AssetPostprocessor
    {
        void OnPreprocessAudio()
        {
            var importer = (AudioImporter)assetImporter;
            var settings = importer.defaultSampleSettings;
            settings.compressionFormat = AudioCompressionFormat.Vorbis;
            if (assetPath.StartsWith("Assets/Audio/SFX/"))
            {
                bool loop = assetPath.Contains("_loop") || assetPath.Contains("_hum");
                importer.forceToMono = true;
                settings.loadType = loop ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad;
                settings.quality = 0.7f;
            }
            else if (assetPath.StartsWith("Assets/Audio/Voice/"))
            {
                importer.forceToMono = true;
                settings.loadType = AudioClipLoadType.CompressedInMemory;
                settings.quality = 0.6f;
            }
            else if (assetPath.StartsWith("Assets/Audio/Music/"))
            {
                importer.forceToMono = false;
                settings.loadType = AudioClipLoadType.Streaming;
                settings.quality = 0.6f;
            }
            else
            {
                return;
            }
            importer.defaultSampleSettings = settings;
        }
    }
}
