#if UNITY_EDITOR
using UnityEditor;

namespace ProjectHollywood.Editor
{
    // The bake reads exact curve values from the source clips, so keep the importer from
    // compressing or rewriting them. Only the bake-source folder is touched.
    public sealed class MotionImportSettings : AssetPostprocessor
    {
        public const string SourceFolder = "Assets/_Project/Animation/Source/";

        private void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(SourceFolder, System.StringComparison.Ordinal)) return;
            var importer = (ModelImporter)assetImporter;
            importer.animationType = ModelImporterAnimationType.Generic;
            importer.importAnimation = true;
            importer.animationCompression = ModelImporterAnimationCompression.Off;
            importer.resampleCurves = true;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.importCameras = false;
            importer.importLights = false;
            importer.importBlendShapes = false;
            importer.importVisibility = false;
        }
    }
}
#endif
