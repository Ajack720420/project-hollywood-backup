using System.Collections.Generic;
using System.IO;
using ProjectHollywood.Networking;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace ProjectHollywood.Editor
{
    /// <summary>
    /// Bakes a deterministic multiplayer content id into GeneratedBuildInfo.cs for EVERY player
    /// build (release, dev, and the online smoke player alike) and restores the null placeholder
    /// afterwards so the working tree never carries a baked value. Works by rewriting the source
    /// file on disk right before Unity's player-script compilation reads it — the file is already
    /// in the asmdef file list, so only its contents change and no asset refresh is needed.
    ///
    /// The id itself is a hash of every SHIPPED runtime source file (editor/tests/examples are
    /// excluded — see <see cref="NetBuildStampRules.IsShippedSourcePath"/>) plus the Unity version
    /// and player version, so two clean builds of the same content produce the SAME id on any
    /// machine, and the handshake stops rejecting a friend who rebuilt identical content.
    /// </summary>
    public sealed class MultiplayerBuildStamper : IPreprocessBuildWithReport, IPostprocessBuildWithReport
    {
        private const string GeneratedFilePath = "Assets/_Project/Scripts/Networking/GeneratedBuildInfo.cs";

        /// <summary>Folders whose runtime .cs content defines multiplayer compatibility.</summary>
        private static readonly string[] StampedSourceRoots =
        {
            "Assets/_Project/Scripts",
        };

        public int callbackOrder => -100;

        public void OnPreprocessBuild(BuildReport report)
        {
            StampForBuild();
        }

        public void OnPostprocessBuild(BuildReport report)
        {
            // Leave a sidecar next to the build so release ops can compare two distributed builds
            // without launching them, then put the repo back the way we found it.
            TryWriteSidecar(report);
            RestoreAfterBuild();
        }

        /// <summary>
        /// Explicit build-entrypoint hook used by the project-owned release and smoke builders.
        /// Unity also invokes this through <see cref="IPreprocessBuildWithReport"/>; keeping the
        /// operation idempotent makes both paths safe and guarantees the source is baked before
        /// player-script compilation begins.
        /// </summary>
        public static void StampForBuild()
        {
            string buildId = ComputeContentBuildId();
            File.WriteAllText(GeneratedFilePath, NetBuildStampRules.ComposeGeneratedFile(buildId));
            Debug.Log("[MultiplayerBuildStamper] Baked multiplayer build id " + buildId
                + " into " + GeneratedFilePath + " for this build.");
        }

        /// <summary>Restores the null placeholder after an explicit or callback-driven build.</summary>
        public static void RestoreAfterBuild()
        {
            RestorePlaceholder(logIfRestored: true);
        }

        /// <summary>
        /// A crashed/aborted build can skip OnPostprocessBuild and leave a baked value behind;
        /// every domain reload cheaply self-heals that so a stale id is never committed or reused.
        /// </summary>
        [InitializeOnLoadMethod]
        private static void RestoreAfterAbortedBuild()
        {
            // Asset import workers load this editor code too, and one can start mid-build, between stamping and the
            // player script compile: healing there quietly built an Android player with the placeholder id (and its own
            // log was the only trace). Only the main editor heals, and never during a build.
            if (AssetDatabase.IsAssetImportWorkerProcess() || BuildPipeline.isBuildingPlayer) return;
            RestorePlaceholder(logIfRestored: true);
        }

        [MenuItem("ProjectHollywood/Online/Preview Multiplayer Build Id")]
        public static void PreviewBuildId()
        {
            Debug.Log("[MultiplayerBuildStamper] Current content id would be: " + ComputeContentBuildId());
        }

        public static string ComputeContentBuildId()
        {
            var inputs = new List<NetBuildStampRules.StampInput>
            {
                // Virtual entries: engine + player version changes must split the id even when no
                // script text changed, because serialized data / engine behavior may differ.
                new NetBuildStampRules.StampInput("virtual:unityVersion", Application.unityVersion),
                new NetBuildStampRules.StampInput("virtual:playerVersion", PlayerSettings.bundleVersion),
                new NetBuildStampRules.StampInput("virtual:protocol", JoinTicket.Protocol),
            };

            for (int i = 0; i < StampedSourceRoots.Length; i++)
            {
                string root = StampedSourceRoots[i];
                if (!Directory.Exists(root))
                {
                    continue;
                }

                string[] files = Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories);
                for (int f = 0; f < files.Length; f++)
                {
                    string path = files[f].Replace('\\', '/');
                    if (!NetBuildStampRules.IsShippedSourcePath(path)
                        || string.Equals(path, GeneratedFilePath, System.StringComparison.OrdinalIgnoreCase))
                    {
                        continue; // never hash the file we are about to rewrite
                    }

                    inputs.Add(new NetBuildStampRules.StampInput(path, File.ReadAllText(path)));
                }
            }

            return NetBuildStampRules.ComputeContentId(inputs);
        }

        private static void RestorePlaceholder(bool logIfRestored)
        {
            if (!File.Exists(GeneratedFilePath))
            {
                return;
            }

            string current = File.ReadAllText(GeneratedFilePath);
            if (!NetBuildStampRules.TryExtractBakedId(current, out string staleId))
            {
                return; // already the placeholder
            }

            File.WriteAllText(GeneratedFilePath, NetBuildStampRules.ComposeGeneratedFile(null));
            if (logIfRestored)
            {
                Debug.Log("[MultiplayerBuildStamper] Restored GeneratedBuildInfo placeholder (was "
                    + staleId + ").");
            }
        }

        private static void TryWriteSidecar(BuildReport report)
        {
            try
            {
                string outputPath = report != null ? report.summary.outputPath : null;
                if (string.IsNullOrEmpty(outputPath))
                {
                    return;
                }

                string dir = Directory.Exists(outputPath) ? outputPath : Path.GetDirectoryName(outputPath);
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
                {
                    return;
                }

                string bakedId = NetBuildStampRules.TryExtractBakedId(
                    File.ReadAllText(GeneratedFilePath), out string id)
                    ? id
                    : "(placeholder — stamping did not run?)";
                File.WriteAllText(Path.Combine(dir, "MultiplayerBuildId.txt"), bakedId + "\n");
            }
            catch (System.Exception e)
            {
                // The sidecar is a convenience; never fail a finished build over it.
                Debug.LogWarning("[MultiplayerBuildStamper] Could not write MultiplayerBuildId.txt: " + e.Message);
            }
        }
    }
}
