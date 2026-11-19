#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;

namespace ProjectHollywood.Editor
{
    // The car radio's songs (Resources/Audio/Radio, CarRadioRules.Stations) run to minutes each: they stream from disk as they
    // play, stereo, so a phone never holds a station's worth of decoded music. The files arrive level-matched (-14.3 LUFS).
    public sealed class CarRadioImportSettings : AssetPostprocessor
    {
        public const string RadioFolder = "Assets/_Project/Resources/Audio/Radio/";

        private void OnPreprocessAudio()
        {
            if (!assetPath.StartsWith(RadioFolder, StringComparison.Ordinal)) return;
            var importer = (AudioImporter)assetImporter;
            importer.forceToMono = false;
            importer.loadInBackground = false;
            var settings = importer.defaultSampleSettings;
            settings.loadType = AudioClipLoadType.Streaming;
            settings.compressionFormat = AudioCompressionFormat.Vorbis;
            settings.quality = .6f;
            settings.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
            settings.preloadAudioData = false;
            importer.defaultSampleSettings = settings;
        }
    }
}
#endif
