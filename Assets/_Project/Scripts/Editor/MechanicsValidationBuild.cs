#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace ProjectHollywood.Editor
{
    // Development Windows player used only as the remote client in the animation-mechanics host/client validation
    // (MechanicsReviewProbe). It does not re-bake navigation or touch any delivery build folder.
    //   Unity -batchmode -executeMethod ProjectHollywood.Editor.MechanicsValidationBuild.Build -quit
    public static class MechanicsValidationBuild
    {
        public const string Folder = "Builds/Windows_MechanicsValidation_2026-10-20";

        public static void Build()
        {
            string folder = Path.GetFullPath(Folder);
            Directory.CreateDirectory(folder);
            string[] scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes, locationPathName = folder + "/ProjectHollywood.exe",
                target = BuildTarget.StandaloneWindows64, options = BuildOptions.Development,
            });
            string summary = $"{report.summary.result} in {report.summary.totalTime}, {report.summary.totalSize / (1024 * 1024)} MB, errors {report.summary.totalErrors}";
            File.WriteAllText(folder + "/VALIDATION_BUILD.txt",
                "Development build for the animation-mechanics host/client validation only (not a delivery candidate).\n" +
                "Built UTC " + DateTime.UtcNow.ToString("O") + "\n" + summary + "\nScenes: " + string.Join(", ", scenes) + "\n");
            Debug.Log("[MechanicsValidationBuild] " + summary);
            if (report.summary.result != BuildResult.Succeeded) throw new InvalidOperationException("Validation build failed: " + summary);
        }
    }
}
#endif
