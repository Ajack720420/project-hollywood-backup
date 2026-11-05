#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectHollywood.Editor
{
    // Development builds for trying crossplay on your own devices: a Windows player and an Android APK made from the same
    // files, so both carry the same multiplayer build id (MultiplayerBuildStamper) and see each other's lobbies. A script
    // change between the two builds splits the id, so build both together.
    //   Unity -batchmode -projectPath . -executeMethod ProjectHollywood.Editor.CrossplayDevBuilds.BuildWindows -quit
    //   Unity -batchmode -projectPath . -executeMethod ProjectHollywood.Editor.CrossplayDevBuilds.BuildAndroid -quit
    // The Android build uses a throwaway package id (the store one is permanent once published, so it's chosen later), the
    // debug keystore, IL2CPP ARM64 and Vulkan only. Its textures are at most 1024 and use the fast ASTC encoder: quick to
    // build and small, and Medium on a phone shows half-size textures anyway. The player settings it changes are put back
    // afterwards, and the editor goes back to Windows so play mode and the other tools keep running on PC.
    public static class CrossplayDevBuilds
    {
        public const string Folder = "Builds/Crossplay_Dev";
        public const string DevPackageId = "com.redumbrellagames.projecthollywood.dev";
        private const int AndroidMaxTextureSize = 1024;

        private static string[] Scenes => EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();

        [MenuItem("ProjectHollywood/Builds/Crossplay dev build - Windows")]
        public static void BuildWindows()
        {
            string folder = Path.GetFullPath(Path.Combine(Folder, "Windows"));
            Directory.CreateDirectory(folder);
            Build(new BuildPlayerOptions
            {
                scenes = Scenes, locationPathName = Path.Combine(folder, "ProjectHollywood.exe"),
                target = BuildTarget.StandaloneWindows64, options = BuildOptions.Development,
            }, folder);
        }

        [MenuItem("ProjectHollywood/Builds/Crossplay dev build - Android APK")]
        public static void BuildAndroid() => BuildAndroid(DevPackageId, "Android", "ProjectHollywood-dev.apk");

        /// <summary>The same Android development build under another package id and folder (MobileEditionBuilds' FreeAds APK).</summary>
        internal static void BuildAndroid(string packageId, string subfolder, string apkName)
        {
            string folder = Path.GetFullPath(Path.Combine(Folder, subfolder));
            Directory.CreateDirectory(folder);
            var android = NamedBuildTarget.Android;
            var targetWas = EditorUserBuildSettings.activeBuildTarget;
            var groupWas = BuildPipeline.GetBuildTargetGroup(targetWas);
            int maxTextureSizeWas = EditorUserBuildSettings.overrideMaxTextureSize;
            var compressionWas = EditorUserBuildSettings.overrideTextureCompression;
            string idWas = PlayerSettings.GetApplicationIdentifier(android);
            bool apisDefaultWas = PlayerSettings.GetUseDefaultGraphicsAPIs(BuildTarget.Android);
            var apisWas = PlayerSettings.GetGraphicsAPIs(BuildTarget.Android);
            bool bundleWas = EditorUserBuildSettings.buildAppBundle;
            string il2cppArgsWas = PlayerSettings.GetAdditionalIl2CppArgs();
            var symbols = DebugSymbolLevel();
            object symbolsWas = symbols?.GetValue(null);
            try
            {
                // No native debug symbols (they only serve crash reports): writing them was the largest single file of
                // the build, and the step that ran a nearly full drive out of space.
                symbols?.SetValue(null, Enum.Parse(symbols.PropertyType, "None"));
                PlayerSettings.SetApplicationIdentifier(android, packageId);
                PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
                PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.Vulkan });
                EditorUserBuildSettings.buildAppBundle = false;
                // Scene data remains resident while IL2CPP runs. Limit its conversion/compiler workers on this machine
                // so the editor and native compiler fit in memory together.
                PlayerSettings.SetAdditionalIl2CppArgs(il2cppArgsWas + " --jobs=2 --bee-jobs=2");
                // Set before switching, so the Android import runs once, with them.
                EditorUserBuildSettings.overrideMaxTextureSize = AndroidMaxTextureSize;
                EditorUserBuildSettings.overrideTextureCompression = OverrideTextureCompression.ForceFastCompressor;
                if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android &&
                    !EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android))
                    throw new InvalidOperationException("Could not switch the editor to Android (is the Android module installed?)");
                Build(new BuildPlayerOptions
                {
                    scenes = Scenes, locationPathName = Path.Combine(folder, apkName),
                    target = BuildTarget.Android, options = BuildOptions.Development,
                }, folder);
            }
            finally
            {
                PlayerSettings.SetApplicationIdentifier(android, idWas);
                PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, apisWas);
                PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, apisDefaultWas);
                EditorUserBuildSettings.buildAppBundle = bundleWas;
                PlayerSettings.SetAdditionalIl2CppArgs(il2cppArgsWas);
                if (symbols != null && symbolsWas != null) symbols.SetValue(null, symbolsWas);
                // Restore before switching back, so the previous target uses its original cached import settings.
                EditorUserBuildSettings.overrideMaxTextureSize = maxTextureSizeWas;
                EditorUserBuildSettings.overrideTextureCompression = compressionWas;
                if (EditorUserBuildSettings.activeBuildTarget != targetWas)
                    EditorUserBuildSettings.SwitchActiveBuildTarget(groupWas, targetWas);
                AssetDatabase.SaveAssets();
            }
        }

        // UnityEditor.Android.UserBuildSettings.DebugSymbols.level, found by name so this file compiles without the Android module.
        private static System.Reflection.PropertyInfo DebugSymbolLevel()
        {
            var type = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("UnityEditor.Android.UserBuildSettings+DebugSymbols")).FirstOrDefault(t => t != null);
            var level = type?.GetProperty("level", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            Debug.Log(level != null ? $"[CrossplayDevBuilds] Android debug symbols were {level.GetValue(null)}" : "[CrossplayDevBuilds] Android debug symbol setting not found; leaving it as is");
            return level;
        }

        private static void Build(BuildPlayerOptions options, string folder)
        {
            string buildId = MultiplayerBuildStamper.ComputeContentBuildId();
            var report = BuildPipeline.BuildPlayer(options);
            var summary = report.summary;
            string result = $"{summary.result} in {summary.totalTime:hh\\:mm\\:ss}, {summary.totalSize / (1024 * 1024)} MB, {summary.totalErrors} errors";
            // The id has to be compiled into the player, or it falls back to its own build GUID and never sees the other
            // platform's lobbies; the build log alone can't tell (see MultiplayerBuildStamper.RestoreAfterAbortedBuild).
            bool carried = summary.result == BuildResult.Succeeded && PlayerCarriesId(options, buildId);
            File.WriteAllText(Path.Combine(folder, "CROSSPLAY_DEV_BUILD.txt"),
                $"{options.target} development build for crossplay testing.\nBuilt {DateTime.Now:yyyy-MM-dd HH:mm}\n{result}\n" +
                $"Multiplayer build id: {buildId} ({(carried ? "found in the player" : "NOT in the player")})\n" +
                $"In game the build label reads v{PlayerSettings.bundleVersion} · {ShortId(buildId)}; " +
                "PC and Android must show the same one to see each other's lobbies.\nScenes: " + string.Join(", ", options.scenes) + "\n");
            Debug.Log($"[CrossplayDevBuilds] {options.target}: {result}; build id {buildId}, in the player: {carried}");
            if (summary.result != BuildResult.Succeeded) throw new InvalidOperationException($"{options.target} build failed: {result}");
            if (!carried) throw new InvalidOperationException($"{options.target} player was built without its multiplayer build id {buildId}");
        }

        // The id is a string compiled into the player: in Assembly-CSharp.dll (UTF-16) for Mono, in IL2CPP's metadata
        // (UTF-8) otherwise (inside the APK on Android).
        private static bool PlayerCarriesId(BuildPlayerOptions options, string id)
        {
            if (options.target == BuildTarget.Android)
            {
                using var apk = new System.IO.Compression.ZipArchive(File.OpenRead(options.locationPathName));
                var entry = apk.GetEntry("assets/bin/Data/Managed/Metadata/global-metadata.dat");
                if (entry == null) return false;
                using var stream = entry.Open();
                using var copy = new MemoryStream();
                stream.CopyTo(copy);
                return Contains(copy.ToArray(), System.Text.Encoding.UTF8.GetBytes(id));
            }
            string data = Path.Combine(Path.GetDirectoryName(options.locationPathName), Path.GetFileNameWithoutExtension(options.locationPathName) + "_Data");
            string mono = Path.Combine(data, "Managed", "Assembly-CSharp.dll"), il2cpp = Path.Combine(data, "il2cpp_data", "Metadata", "global-metadata.dat");
            return File.Exists(mono) ? Contains(File.ReadAllBytes(mono), System.Text.Encoding.Unicode.GetBytes(id))
                : File.Exists(il2cpp) && Contains(File.ReadAllBytes(il2cpp), System.Text.Encoding.UTF8.GetBytes(id));
        }

        internal static bool Contains(byte[] haystack, byte[] needle)
        {
            for (int i = 0; i + needle.Length <= haystack.Length; i++)
            {
                int j = 0;
                while (j < needle.Length && haystack[i + j] == needle[j]) j++;
                if (j == needle.Length) return true;
            }
            return false;
        }

        private static string ShortId(string id)
        {
            string trimmed = id.StartsWith(ProjectHollywood.Networking.NetBuildStampRules.ContentIdPrefix, StringComparison.Ordinal)
                ? id.Substring(ProjectHollywood.Networking.NetBuildStampRules.ContentIdPrefix.Length) : id;
            return trimmed.Length > 8 ? trimmed.Substring(0, 8) : trimmed;
        }
    }
}
#endif
