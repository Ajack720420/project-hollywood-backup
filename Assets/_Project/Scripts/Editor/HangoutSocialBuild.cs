#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace ProjectHollywood.Editor
{
    /// <summary>Builds a separate review player using every enabled saved map, without regenerating or saving scenes.</summary>
    public static class HangoutSocialBuild
    {
        public const string Folder = "Builds/HangoutSocial_Windows_2026-11-03";

        [MenuItem("ProjectHollywood/Builds/Hangout social review - Windows")]
        public static void BuildWindows()
        {
            string folder = Path.GetFullPath(Folder);
            Directory.CreateDirectory(folder);
            string buildId = MultiplayerBuildStamper.ComputeContentBuildId();
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
                locationPathName = Path.Combine(folder, "ProjectHollywood.exe"),
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.Development,
            });
            var summary = report.summary;
            bool stamped = PlayerCarriesId(folder, buildId);
            string result = $"{summary.result}; {summary.totalErrors} errors; {summary.totalSize / (1024 * 1024)} MB; {summary.totalTime}";
            File.WriteAllText(Path.Combine(folder, "HANGOUT_REVIEW_BUILD.txt"),
                "Project Hollywood - Hangout social improvements\nBuilt UTC " + DateTime.UtcNow.ToString("O") + "\n" + result +
                "\nMultiplayer build id: " + buildId + " (in the player: " + stamped + ")\n" +
                "Open HANGOUT from the main menu. Pause > HANGOUT has chill mode and the friend picker.\n" +
                "Everyone joining must use this build. Earlier Windows builds and the existing Android APK carry a different content id.\n");
            Debug.Log("[HangoutSocialBuild] " + result + "; " + buildId + "; in player: " + stamped);
            if (summary.result != BuildResult.Succeeded || !stamped) throw new InvalidOperationException("Hangout review build failed: " + result);
        }

        public static void VerifyWindows()
        {
            string folder = Path.GetFullPath(Folder);
            string buildId = MultiplayerBuildStamper.ComputeContentBuildId();
            string note = Path.Combine(folder, "HANGOUT_REVIEW_BUILD.txt");
            if (!File.Exists(Path.Combine(folder, "ProjectHollywood.exe")) || !File.Exists(note) ||
                !File.ReadAllText(note).Contains("Succeeded; 0 errors") || !PlayerCarriesId(folder, buildId))
                throw new InvalidOperationException("The Windows review player did not pass build and content-id verification.");
            File.WriteAllText(note, File.ReadAllText(note).Replace("in the player: False", "in the player: True") +
                "Content id verified by byte comparison UTC " + DateTime.UtcNow.ToString("O") + "\n");
            Debug.Log("[HangoutSocialBuild] VERIFIED existing Windows player; " + buildId);
        }

        private static bool PlayerCarriesId(string folder, string buildId)
        {
            string data = Path.Combine(folder, "ProjectHollywood_Data");
            string assembly = Path.Combine(data, "Managed", "Assembly-CSharp.dll");
            string metadata = Path.Combine(data, "il2cpp_data", "Metadata", "global-metadata.dat");
            if (File.Exists(assembly)) return Contains(File.ReadAllBytes(assembly), Encoding.Unicode.GetBytes(buildId));
            return File.Exists(metadata) && Contains(File.ReadAllBytes(metadata), Encoding.UTF8.GetBytes(buildId));
        }

        // A DLL's string may start at an odd byte offset: decoding the whole binary as UTF-16 can miss a valid id.
        private static bool Contains(byte[] data, byte[] needle)
        {
            for (int i = 0; i <= data.Length - needle.Length; i++)
            {
                int j = 0;
                while (j < needle.Length && data[i + j] == needle[j]) j++;
                if (j == needle.Length) return true;
            }
            return false;
        }
    }
}
#endif
