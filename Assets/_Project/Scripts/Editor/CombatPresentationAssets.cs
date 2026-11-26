#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectHollywood.Editor
{
    // Combat one-shots want uncompressed mono (they are positioned in 3D and their transient is
    // the point); the effect art wants clamped edges and, where it is a soft sprite, real alpha.
    public sealed class CombatPresentationImportSettings : AssetPostprocessor
    {
        public const string SfxFolder = "Assets/_Project/Resources/Audio/Sfx/";
        public const string VfxFolder = "Assets/_Project/Resources/Vfx/";
        public const string FootstepFolder = "Assets/_Project/Resources/Audio/Footsteps/";
        // Hangout guns, the cars' horn and engine loop, the D train's horn and chime: mono PCM like the other one-shots.
        public const string GunFolder = "Assets/_Project/Resources/Audio/Guns/";
        public const string VehicleFolder = "Assets/_Project/Resources/Audio/Vehicles/";
        public const string TrainFolder = "Assets/_Project/Resources/Audio/Train/";
        public const string MusicFolder = "Assets/_Project/Resources/Audio/Music/";
        public const string MenuTheme = MusicFolder + "MenuTheme.ogg", ChaseTheme = MusicFolder + "ChaseTheme.ogg";
        // Character voice lines (Audio/VoiceBank): hundreds of short takes, so mono Vorbis in memory rather than PCM
        // (about a tenth of the memory); a phone keeps them at 22 kHz, which is plenty for a voice.
        public const string VoiceFolder = "Assets/_Project/Resources/Audio/Voice/";

        public static void ApplyVoiceImport(AudioImporter voice)
        {
            voice.forceToMono = true;
            voice.loadInBackground = false;
            var settings = voice.defaultSampleSettings;
            settings.loadType = AudioClipLoadType.CompressedInMemory;
            settings.compressionFormat = AudioCompressionFormat.Vorbis;
            settings.quality = .6f;
            settings.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
            settings.preloadAudioData = true;
            voice.defaultSampleSettings = settings;
            var phone = settings;
            phone.quality = .45f;
            phone.sampleRateSetting = AudioSampleRateSetting.OverrideSampleRate;
            phone.sampleRateOverride = 22050;
            voice.SetOverrideSampleSettings("Android", phone);
            voice.SetOverrideSampleSettings("iOS", phone);
        }

        private void OnPreprocessAudio()
        {
            if (assetPath.StartsWith(VoiceFolder, StringComparison.Ordinal))
            {
                ApplyVoiceImport((AudioImporter)assetImporter);
                return;
            }
            if (assetPath.StartsWith(MusicFolder, StringComparison.Ordinal))
            {
                // Chase music stays stereo and uncompressed, so the 8 s loop point is sample-exact.
                var music = (AudioImporter)assetImporter;
                music.forceToMono = false;
                music.loadInBackground = false;
                var musicSettings = music.defaultSampleSettings;
                if (assetPath == MenuTheme || assetPath == ChaseTheme)
                {
                    // The full-length tracks (menu, chase) run to minutes: as PCM they would hold 10 and 37 MB, so they stay
                    // Vorbis in memory and decode as they play (a looping Vorbis clip still loops sample-exact). They load in
                    // the background so nothing stalls; the chase theme loads with the match so the first chase never waits.
                    music.loadInBackground = true;
                    musicSettings.loadType = AudioClipLoadType.CompressedInMemory;
                    musicSettings.compressionFormat = AudioCompressionFormat.Vorbis;
                    musicSettings.quality = .7f;
                    musicSettings.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
                    musicSettings.preloadAudioData = assetPath == ChaseTheme;
                    music.defaultSampleSettings = musicSettings;
                    return;
                }
                musicSettings.loadType = AudioClipLoadType.DecompressOnLoad;
                musicSettings.compressionFormat = AudioCompressionFormat.PCM;
                musicSettings.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
                music.defaultSampleSettings = musicSettings;
                return;
            }
            if (!assetPath.StartsWith(SfxFolder, StringComparison.Ordinal) && !assetPath.StartsWith(FootstepFolder, StringComparison.Ordinal) &&
                !assetPath.StartsWith(GunFolder, StringComparison.Ordinal) && !assetPath.StartsWith(VehicleFolder, StringComparison.Ordinal) &&
                !assetPath.StartsWith(TrainFolder, StringComparison.Ordinal)) return;
            var importer = (AudioImporter)assetImporter;
            importer.forceToMono = true;
            importer.loadInBackground = false;
            var settings = importer.defaultSampleSettings;
            settings.loadType = AudioClipLoadType.DecompressOnLoad;
            settings.compressionFormat = AudioCompressionFormat.PCM;
            settings.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
            importer.defaultSampleSettings = settings;
        }

        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(VfxFolder, StringComparison.Ordinal)) return;
            var importer = (TextureImporter)assetImporter;
            bool softSprite = assetPath.IndexOf("/Spark", StringComparison.Ordinal) >= 0 || assetPath.IndexOf("/Smoke", StringComparison.Ordinal) >= 0;
            // Blood atlases (Tools/build_blood_textures.py): crisp-edged shapes with real alpha, seen up close on floors and on screen.
            bool blood = assetPath.IndexOf("/Blood", StringComparison.Ordinal) >= 0;
            importer.textureType = TextureImporterType.Default;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.mipmapEnabled = true;
            importer.maxTextureSize = blood ? 1024 : 512;
            importer.alphaSource = softSprite || blood ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
            importer.alphaIsTransparency = softSprite || blood;
            // Small soft gradients band badly under block compression; the big starbursts and the blood do not.
            importer.textureCompression = softSprite ? TextureImporterCompression.Uncompressed : TextureImporterCompression.CompressedHQ;
        }
    }

    /// <summary>Builds the particle materials the runtime effects load from Resources/Vfx.</summary>
    public static class CombatPresentationAssets
    {
        private const string Shader = "Universal Render Pipeline/Particles/Unlit";
        private const string VfxFolder = "Assets/_Project/Resources/Vfx";

        [MenuItem("Tools/Project Hollywood/Build Combat VFX Materials")]
        public static void Build()
        {
            // Reimport so the importer settings above apply to files that were dropped in before they existed.
            AssetDatabase.ImportAsset("Assets/_Project/Resources/Audio/Sfx", ImportAssetOptions.ImportRecursive | ImportAssetOptions.ForceUpdate);
            AssetDatabase.ImportAsset(VfxFolder, ImportAssetOptions.ImportRecursive | ImportAssetOptions.ForceUpdate);
            var shader = UnityEngine.Shader.Find(Shader);
            if (shader == null) throw new InvalidOperationException("URP particle shader not found: " + Shader);

            Make(shader, "Vfx_FlashRed", "Flash_Red", additive: true);
            Make(shader, "Vfx_FlashHot", "Flash_Hot", additive: true);
            Make(shader, "Vfx_FlashElectric", "Flash_Electric", additive: true);
            Make(shader, "Vfx_Spark", "SparkDot", additive: true);
            Make(shader, "Vfx_Puff", "SmokePuff", additive: false);
            Make(shader, "Vfx_BloodDrop", "SparkDot", additive: false);
            MakeBloodDecal();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[CombatVfx] materials built in " + VfxFolder);
        }

        // The marks BloodDecals lays on floors and walls: lit (dark in the dark, glinting under a lamp like wet blood),
        // alpha blended from the BloodSplats atlas, never casting shadows or writing depth.
        private static void MakeBloodDecal()
        {
            const string path = VfxFolder + "/Vfx_BloodDecal.mat";
            var shader = UnityEngine.Shader.Find("Universal Render Pipeline/Lit");
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(VfxFolder + "/BloodSplats.png");
            if (shader == null || texture == null) throw new InvalidOperationException("Need the URP Lit shader and BloodSplats.png (Tools/build_blood_textures.py)");
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null) { material = new Material(shader); AssetDatabase.CreateAsset(material, path); }
            material.shader = shader;
            material.SetTexture("_BaseMap", texture);
            material.SetColor("_BaseColor", Color.white);
            material.SetFloat("_Smoothness", .82f);
            material.SetFloat("_Metallic", 0f);
            material.SetFloat("_SpecularHighlights", 1f);
            material.SetFloat("_EnvironmentReflections", 1f);
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", 0f);
            // URP's "Preserve Specular Lighting" (on by default) premultiplies and keeps reflections at full strength where
            // the alpha is 0, which drew a pale square round every splat. Blood fades its shine with its alpha.
            material.SetFloat("_BlendModePreserveSpecular", 0f);
            material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            material.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.SetFloat("_Cull", (float)CullMode.Back);
            material.SetFloat("_ReceiveShadows", 1f);
            material.SetOverrideTag("RenderType", "Transparent");
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.DisableKeyword("_ALPHATEST_ON");
            material.SetShaderPassEnabled("ShadowCaster", false);
            material.SetShaderPassEnabled("DepthOnly", false);
            // Just after the opaque world: ahead of the glass, water and particles, which draw over it.
            material.renderQueue = (int)RenderQueue.Transparent - 50;
            EditorUtility.SetDirty(material);
        }

        private static void Make(Shader shader, string materialName, string textureName, bool additive)
        {
            string path = VfxFolder + "/" + materialName + ".mat";
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(VfxFolder + "/" + textureName + ".png");
            if (texture == null) throw new InvalidOperationException("Missing texture " + textureName + ".png in " + VfxFolder);
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null) { material = new Material(shader); AssetDatabase.CreateAsset(material, path); }
            material.shader = shader;
            material.SetTexture("_BaseMap", texture);
            material.SetColor("_BaseColor", Color.white);
            material.SetFloat("_Surface", 1f);                       // transparent
            material.SetFloat("_Blend", additive ? 2f : 0f);         // additive : alpha
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            material.SetFloat("_DstBlendAlpha", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            material.SetFloat("_ZWrite", 0f);
            material.SetFloat("_Cull", (float)CullMode.Off);
            material.SetOverrideTag("RenderType", "Transparent");
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(material);
        }
    }
}
#endif
