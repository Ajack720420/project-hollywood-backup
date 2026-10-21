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
        public const string MusicFolder = "Assets/_Project/Resources/Audio/Music/";

        private void OnPreprocessAudio()
        {
            if (assetPath.StartsWith(MusicFolder, StringComparison.Ordinal))
            {
                // Chase music stays stereo and uncompressed, so the 8 s loop point is sample-exact.
                var music = (AudioImporter)assetImporter;
                music.forceToMono = false;
                music.loadInBackground = false;
                var musicSettings = music.defaultSampleSettings;
                musicSettings.loadType = AudioClipLoadType.DecompressOnLoad;
                musicSettings.compressionFormat = AudioCompressionFormat.PCM;
                musicSettings.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
                music.defaultSampleSettings = musicSettings;
                return;
            }
            if (!assetPath.StartsWith(SfxFolder, StringComparison.Ordinal) && !assetPath.StartsWith(FootstepFolder, StringComparison.Ordinal)) return;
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
            importer.textureType = TextureImporterType.Default;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.mipmapEnabled = true;
            importer.maxTextureSize = 512;
            importer.alphaSource = softSprite ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
            importer.alphaIsTransparency = softSprite;
            // Small soft gradients band badly under block compression; the big starbursts do not.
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
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[CombatVfx] materials built in " + VfxFolder);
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
