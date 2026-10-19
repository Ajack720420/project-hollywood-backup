#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using ProjectHollywood.Player;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectHollywood.Editor
{
    public static class GameplayRevisionDelivery
    {
        private static readonly string[] GameplayScenes = { "NetworkTest", "Mansion", "DetroitNeighborhood" };
        private static void RequireSpace()
        {
            var drive = new DriveInfo(Path.GetPathRoot(Application.dataPath));
            if (drive.AvailableFreeSpace < 12.5 * 1024 * 1024 * 1024)
                throw new InvalidOperationException("Gameplay delivery needs at least 12.5 GiB free to preserve the 10 GiB reserve.");
        }
        [MenuItem("ProjectHollywood/Gameplay revision/Bake saved collision navigation")]
        public static void BakeNavigation()
        {
            RequireSpace();
            var setup = EditorSceneManager.GetSceneManagerSetup();
            for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
                if (UnityEngine.SceneManagement.SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("Save open scene changes before baking navigation.");
            const string folder = "Assets/_Project/Resources/Navigation";
            Directory.CreateDirectory(folder); AssetDatabase.Refresh();
            try
            {
                foreach (string name in GameplayScenes)
                {
                    EditorSceneManager.OpenScene("Assets/_Project/Scenes/" + name + ".unity");
                    var data = BotNavigationWorld.BuildCollisionData();
                    if (!data) throw new InvalidOperationException("No collision navigation for " + name);
                    data.name = name + " collision navigation";
                    string asset = folder + "/" + name + ".asset";
                    var saved = AssetDatabase.LoadAssetAtPath<UnityEngine.AI.NavMeshData>(asset);
                    if (saved) { EditorUtility.CopySerialized(data, saved); UnityEngine.Object.DestroyImmediate(data); EditorUtility.SetDirty(saved); }
                    else AssetDatabase.CreateAsset(data, asset);
                }
                AssetDatabase.SaveAssets();
            }
            finally
            {
                if (setup.Length > 0 && setup.Any(scene => scene.isLoaded)) EditorSceneManager.RestoreSceneManagerSetup(setup);
                else EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            }
        }
        [MenuItem("ProjectHollywood/Gameplay revision/Build fresh Windows candidate")]
        public static void Build()
        {
            RequireSpace(); BakeNavigation();
            string folder = Path.GetFullPath("Builds/Windows_GameplayRevision_" + DateTime.UtcNow.ToString("yyyyMMdd_HHmmss"));
            string[] scenes = new[] { "Bootstrap", "MainMenu" }.Concat(GameplayScenes).Select(name => "Assets/_Project/Scenes/" + name + ".unity").ToArray();
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = scenes, locationPathName = folder + "/ProjectHollywood.exe",
                target = BuildTarget.StandaloneWindows64, options = BuildOptions.Development });
            if (report.summary.result != BuildResult.Succeeded) throw new InvalidOperationException("Gameplay candidate build failed: " + report.summary.result);
            File.WriteAllText(folder + "/CANDIDATE.txt", "Gameplay revision candidate. Visual acceptance pending. Built UTC " + DateTime.UtcNow.ToString("O"));
            Debug.Log("GAMEPLAY_CANDIDATE=" + folder);
        }
    }
}
#endif
