using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Flint.WorldBuilder.Editor
{
    internal sealed class FlintBuiltInTexturePostprocessor : AssetPostprocessor
    {
        private void OnPreprocessTexture()
        {
            string normalized = assetPath.Replace('\\', '/');
            string name = Path.GetFileNameWithoutExtension(normalized);
            if (!normalized.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase)
                || normalized.IndexOf("/Textures/Flint_", StringComparison.OrdinalIgnoreCase) < 0
                || !name.StartsWith("Flint_", StringComparison.OrdinalIgnoreCase))
                return;

            var importer = assetImporter as TextureImporter;
            if (importer == null)
                return;

            bool normal = name.EndsWith("_Normal", StringComparison.OrdinalIgnoreCase);
            bool linear = normal
                || name.EndsWith("_Roughness", StringComparison.OrdinalIgnoreCase)
                || name.EndsWith("_Occlusion", StringComparison.OrdinalIgnoreCase)
                || name.EndsWith("_Metalness", StringComparison.OrdinalIgnoreCase)
                || name.EndsWith("_Displacement", StringComparison.OrdinalIgnoreCase);

            importer.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.sRGBTexture = !linear;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.mipmapEnabled = true;
            importer.maxTextureSize = 2048;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
        }
    }
}
