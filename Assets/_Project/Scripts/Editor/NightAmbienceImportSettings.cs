#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
namespace ProjectHollywood.Editor
{
    public sealed class NightAmbienceImportSettings : AssetPostprocessor
    {
        void OnPreprocessAudio()
        {
            if (!assetPath.StartsWith("Assets/_Project/Resources/Audio/Ambience/")) return;
            var importer = (AudioImporter)assetImporter;
            importer.forceToMono = assetPath.EndsWith("WoodlandInsects.wav") || assetPath.EndsWith("DaytimeBirds.wav");
            importer.ambisonic = false; importer.loadInBackground = false;
            var settings = importer.defaultSampleSettings;
            settings.preloadAudioData = true;
            settings.loadType = AudioClipLoadType.DecompressOnLoad;
            settings.compressionFormat = AudioCompressionFormat.Vorbis; settings.quality = .75f;
            settings.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
            importer.defaultSampleSettings = settings;
        }
    }
}
#endif
