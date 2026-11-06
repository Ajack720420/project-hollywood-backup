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
    /// <summary>
    /// iOS builds: exports the Xcode project that Xcode (on a Mac, with the Unity iOS Build Support module) turns into an app.
    /// Unity can't make an .ipa itself, and this machine-independent step is all a non-Mac can do; see IOS_PORT.md.
    ///   Unity -batchmode -projectPath . -buildTarget iOS -executeMethod ProjectHollywood.Editor.IosBuilds.BuildDevelopment -quit -logFile -
    ///   Unity -batchmode -projectPath . -buildTarget iOS -executeMethod ProjectHollywood.Editor.IosBuilds.BuildRelease -quit -logFile -
    /// Optional: -iosBundleId com.example.game (or PH_IOS_BUNDLE_ID; default IosBuildRules.DevBundleId) and -iosTeamId ABCDE12345
    /// (or PH_IOS_TEAM_ID) to turn on Xcode automatic signing for that team. Neither is saved into ProjectSettings.
    /// Output: Builds/iOS/Development/Xcode or Builds/iOS/Release/Xcode (Unity-iPhone.xcodeproj), plus IOS_BUILD.txt.
    /// Both builds carry the same multiplayer build id as a Windows or Android build made from the same files.
    /// </summary>
    public static class IosBuilds
    {
        private const int DevelopmentMaxTextureSize = 1024;

        private static string[] Scenes => EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();

        [MenuItem("ProjectHollywood/Builds/iOS - apply player settings")]
        public static void ApplyPlayerSettings()
        {
            var ios = NamedBuildTarget.iOS;
            // IL2CPP is the only backend iOS has; ARM64 the only device architecture; the device SDK, not the simulator.
            PlayerSettings.SetScriptingBackend(ios, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetArchitecture(ios, (int)AppleMobileArchitecture.ARM64);
            PlayerSettings.iOS.sdkVersion = iOSSdkVersion.DeviceSDK;
            if (!IosBuildRules.MeetsMinimumOs(PlayerSettings.iOS.targetOSVersionString))
                PlayerSettings.iOS.targetOSVersionString = IosBuildRules.MinimumOsVersion;
            PlayerSettings.iOS.targetDevice = iOSTargetDevice.iPhoneAndiPad;
            // Metal is iOS's only graphics API; made explicit so a stray list can't sneak another in.
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.iOS, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.iOS, new[] { GraphicsDeviceType.Metal });
            // As on Windows and Android: static batching built gigabytes of combined meshes for Detroit (ANDROID_PORT.md, tenth pass).
            PlayerSettings.SetStaticBatchingForPlatform(BuildTarget.iOS, false);
            // Vivox and Unity Services are reached by reflection; Minimal keeps their assemblies whole (link.xml too).
            PlayerSettings.SetManagedStrippingLevel(ios, ManagedStrippingLevel.Minimal);
            if (string.IsNullOrWhiteSpace(PlayerSettings.iOS.microphoneUsageDescription))
                PlayerSettings.iOS.microphoneUsageDescription = IosBuildRules.MicrophoneUsage;
            // A full-screen landscape game: no iPad split view, and a first swipe from the top or bottom edge stays in the game
            // (the second one reaches Notification Center or Home), so the move stick and PAUSE aren't lost to a stray swipe.
            PlayerSettings.iOS.requiresFullScreen = true;
            PlayerSettings.iOS.deferSystemGesturesMode = UnityEngine.iOS.SystemGestureDeferMode.TopEdge | UnityEngine.iOS.SystemGestureDeferMode.BottomEdge;
            PlayerSettings.iOS.appInBackgroundBehavior = iOSAppInBackgroundBehavior.Suspend;
            AssetDatabase.SaveAssets();
            Debug.Log("[IosBuilds] iOS player settings applied: IL2CPP, ARM64, device SDK, iOS " + PlayerSettings.iOS.targetOSVersionString +
                      "+, iPhone and iPad, Metal, landscape (shared), no static batching, Minimal stripping, microphone usage text.");
        }

        [MenuItem("ProjectHollywood/Builds/iOS - development Xcode project")]
        public static void BuildDevelopment() => Build(true, IosBuildRules.DevBundleId);

        [MenuItem("ProjectHollywood/Builds/iOS - release Xcode project")]
        public static void BuildRelease() => Build(false, IosBuildRules.DevBundleId);

        /// <summary>An iOS export; <paramref name="defaultBundleId"/> applies when neither -iosBundleId nor PH_IOS_BUNDLE_ID is given.</summary>
        internal static void Build(bool development, string defaultBundleId)
        {
            string[] args = Environment.GetCommandLineArgs();
            string bundleId = IosBuildRules.ResolveBundleId(args, Environment.GetEnvironmentVariable, defaultBundleId);
            string teamId = IosBuildRules.ResolveTeamId(args, Environment.GetEnvironmentVariable);
            string folder = Path.GetFullPath(IosBuildRules.OutputFolder(development));
            Directory.CreateDirectory(folder);

            var ios = NamedBuildTarget.iOS;
            var targetWas = EditorUserBuildSettings.activeBuildTarget;
            var groupWas = BuildPipeline.GetBuildTargetGroup(targetWas);
            int maxTextureSizeWas = EditorUserBuildSettings.overrideMaxTextureSize;
            var compressionWas = EditorUserBuildSettings.overrideTextureCompression;
            string idWas = PlayerSettings.GetApplicationIdentifier(ios);
            string teamWas = PlayerSettings.iOS.appleDeveloperTeamID;
            bool autoSignWas = PlayerSettings.iOS.appleEnableAutomaticSigning;
            try
            {
                ApplyPlayerSettings();
                PlayerSettings.SetApplicationIdentifier(ios, bundleId);
                if (teamId != null)
                {
                    PlayerSettings.iOS.appleDeveloperTeamID = teamId;
                    PlayerSettings.iOS.appleEnableAutomaticSigning = true;
                }
                if (development)
                {
                    // Quick to import and small, as in the Android dev build; Medium on a phone shows half-size textures anyway.
                    EditorUserBuildSettings.overrideMaxTextureSize = DevelopmentMaxTextureSize;
                    EditorUserBuildSettings.overrideTextureCompression = OverrideTextureCompression.ForceFastCompressor;
                }
                if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.iOS &&
                    !EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.iOS, BuildTarget.iOS))
                    throw new InvalidOperationException("Could not switch the editor to iOS (is the iOS Build Support module installed?)");
                var options = new BuildPlayerOptions
                {
                    scenes = Scenes, locationPathName = folder, target = BuildTarget.iOS,
                    options = development ? BuildOptions.Development : BuildOptions.None,
                };
                string buildId = MultiplayerBuildStamper.ComputeContentBuildId();
                var report = BuildPipeline.BuildPlayer(options);
                var summary = report.summary;
                string result = $"{summary.result} in {summary.totalTime:hh\\:mm\\:ss}, {summary.totalErrors} errors";
                bool carried = summary.result == BuildResult.Succeeded && CarriesId(folder, buildId);
                File.WriteAllText(Path.Combine(folder, "..", "IOS_BUILD.txt"),
                    $"iOS {(development ? "development" : "release")} Xcode project (not yet an app: build it in Xcode on a Mac).\n" +
                    $"Built {DateTime.Now:yyyy-MM-dd HH:mm}\n{result}\nBundle id: {bundleId}\n" +
                    $"Signing: {(teamId != null ? "automatic, team " + teamId : "not set (choose a team in Xcode > Signing & Capabilities)")}\n" +
                    $"Multiplayer build id: {buildId} ({(carried ? "found in the player" : "NOT in the player")})\n" +
                    $"In game the build label reads v{PlayerSettings.bundleVersion}; PC, Android and iOS must show the same one to meet.\n" +
                    "Scenes: " + string.Join(", ", options.scenes) + "\n");
                Debug.Log($"[IosBuilds] {result}; Xcode project at {folder}; build id {buildId}, in the player: {carried}");
                if (summary.result != BuildResult.Succeeded) throw new InvalidOperationException("iOS export failed: " + result);
                if (!carried) throw new InvalidOperationException($"iOS player was exported without its multiplayer build id {buildId}");
            }
            finally
            {
                PlayerSettings.SetApplicationIdentifier(ios, idWas);
                PlayerSettings.iOS.appleDeveloperTeamID = teamWas;
                PlayerSettings.iOS.appleEnableAutomaticSigning = autoSignWas;
                EditorUserBuildSettings.overrideMaxTextureSize = maxTextureSizeWas;
                EditorUserBuildSettings.overrideTextureCompression = compressionWas;
                if (EditorUserBuildSettings.activeBuildTarget != targetWas)
                    EditorUserBuildSettings.SwitchActiveBuildTarget(groupWas, targetWas);
                AssetDatabase.SaveAssets();
            }
        }

        // IL2CPP keeps the id as UTF-8 in global-metadata.dat, which the Xcode project carries in its Data folder.
        private static bool CarriesId(string xcodeFolder, string id)
        {
            string metadata = Path.Combine(xcodeFolder, "Data", "Managed", "Metadata", "global-metadata.dat");
            return File.Exists(metadata) && CrossplayDevBuilds.Contains(File.ReadAllBytes(metadata), System.Text.Encoding.UTF8.GetBytes(id));
        }
    }

    /// <summary>
    /// Info.plist keys Player Settings has no field for, added to every iOS export (also ones made from File > Build).
    /// The microphone text is Unity's own field; it is checked here so a build never ships voice without it (iOS ends an
    /// app that asks for the mic without one).
    /// </summary>
    public sealed class IosInfoPlistProcessor : IPostprocessBuildWithReport
    {
        public int callbackOrder => 100;

        public void OnPostprocessBuild(BuildReport report)
        {
            if (report.summary.platform != BuildTarget.iOS) return;
            string path = Path.Combine(report.summary.outputPath, "Info.plist");
            if (!File.Exists(path)) { Debug.LogWarning("[IosBuilds] No Info.plist at " + path); return; }
            string plist = File.ReadAllText(path);
            // The microphone usage string (voice chat).
            plist = IosBuildRules.AddPlistString(plist, "NSMicrophoneUsageDescription",
                string.IsNullOrWhiteSpace(PlayerSettings.iOS.microphoneUsageDescription) ? IosBuildRules.MicrophoneUsage : PlayerSettings.iOS.microphoneUsageDescription);
            // HOST/JOIN LOCAL / LAN talks to a typed Wi-Fi address (no Bonjour, broadcast or multicast), which iOS 14+ asks about.
            plist = IosBuildRules.AddPlistString(plist, "NSLocalNetworkUsageDescription", IosBuildRules.LocalNetworkUsage);
            // Bug reports (PlaytestReports) live in the app's Documents folder; this shows it in the Files app.
            plist = IosBuildRules.AddPlistBool(plist, "UIFileSharingEnabled", true);
            plist = IosBuildRules.AddPlistBool(plist, "LSSupportsOpeningDocumentsInPlace", true);
            File.WriteAllText(path, plist);
            Debug.Log("[IosBuilds] Info.plist: microphone and local network usage text, Files app access for bug reports");
        }
    }
}
#endif
