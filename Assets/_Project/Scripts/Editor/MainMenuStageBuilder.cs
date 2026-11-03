#if UNITY_EDITOR
using System.IO;
using System.Linq;
using System.Text;
using ProjectHollywood.Motion;
using ProjectHollywood.Player;
using ProjectHollywood.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectHollywood.Editor
{
    /// <summary>
    /// Turns MainMenu.unity into the club stage: deletes the recovered mansion/basketball-court environment, its source
    /// lights, decals and post volume, keeps Diddy, the camera and the menu controller, and adds MainMenuStage (which
    /// builds the set at runtime). Also bakes Diddy's menu dances onto the hunter rig as a small separate pack, so the
    /// gameplay HunterPack is untouched. Safe to re-run.
    ///   Unity.exe -batchmode -projectPath . -executeMethod ProjectHollywood.Editor.MainMenuStageBuilder.BakeAndApply -quit
    /// </summary>
    public static class MainMenuStageBuilder
    {
        public const string ScenePath = "Assets/_Project/Scenes/MainMenu.unity";
        public const string Report = "Recordings/MainMenuStage_2026-10-30";
        public static readonly string[] OldRoots =
        {
            "Original_MainMenu_Environment", "Original_MainMenu_Lighting", "Original_MainMenu_Decals",
            "Original_MainMenu_PostProcess", "EveningSun", "MenuKey",
        };

        [MenuItem("Tools/Project Hollywood/Main Menu/Bake Dances And Build Club Stage")]
        public static void BakeAndApply() { BakeDances(); Apply(); }

        public static void BakeDances()
        {
            var log = new StringBuilder();
            AssetDatabase.Refresh();
            var manifest = new MotionBake.Manifest
            {
                clips = MainMenuStage.Dances.Select(key => new MotionBake.Entry
                {
                    key = key, source = "dance/" + key, category = "dance", loop = true, rootMode = "loop", yMode = "keep", faceForward = true,
                }).ToArray(),
            };
            var pack = MotionBake.BakeRig(MotionBake.Rigs.First(r => r.name == "Hunter"), manifest, log);
            foreach (string key in MainMenuStage.Dances)
                if (pack.Get(key) == null) throw new System.InvalidOperationException("Menu dance did not bake: " + key + "\n" + log);
            string path = MotionBake.OutputFolder + "/" + MainMenuStage.DancePack + "Pack.bytes";
            File.WriteAllBytes(path, pack.ToBytes());
            AssetDatabase.ImportAsset(path);
            MotionPack.ClearCache();
            foreach (string key in MainMenuStage.Dances) { var c = pack.Get(key); log.AppendLine($"[MenuDance] {key}: {c.duration:F2} s, {c.frames} frames"); }
            log.AppendLine($"[MenuDance] wrote {path}: {new FileInfo(path).Length / 1024} KB");
            Directory.CreateDirectory(Report);
            File.WriteAllText(Report + "/dance_bake.txt", log.ToString());
            Debug.Log(log.ToString());
        }

        public static void Apply()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var log = new StringBuilder();
            var actor = Object.FindObjectsByType<RecoveredCharacterAnimation>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .FirstOrDefault(a => a.menuPose) ?? GameObject.Find("MenuDiddy")?.GetComponent<RecoveredCharacterAnimation>();
            if (actor == null) throw new System.InvalidOperationException("No menu Diddy in " + ScenePath);
            var diddy = actor.gameObject;
            diddy.transform.SetParent(null, true);
            diddy.name = "MenuDiddy";
            diddy.SetActive(true);
            foreach (var root in scene.GetRootGameObjects())
                if (OldRoots.Contains(root.name)) { log.AppendLine("deleted " + root.name + " (" + root.GetComponentsInChildren<Transform>(true).Length + " objects)"); Object.DestroyImmediate(root); }

            var controller = GameObject.Find("MainMenuController") ?? new GameObject("MainMenuController");
            if (!controller.GetComponent<MainMenuUI>()) controller.AddComponent<MainMenuUI>();
            var stage = controller.GetComponent<MainMenuStage>() ?? controller.AddComponent<MainMenuStage>();
            stage.diddy = diddy;
            stage.stageCamera = GameObject.Find("MainCamera")?.GetComponent<Camera>() ?? Camera.main;
            stage.stageShader = Shader.Find("ProjectHollywood/Menu stage");
            stage.signShader = Shader.Find("ProjectHollywood/World sign text");
            if (!stage.stageShader || !stage.signShader || !stage.stageCamera) throw new System.InvalidOperationException("Menu stage references missing");
            EditorUtility.SetDirty(stage);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            log.AppendLine("roots now: " + string.Join(", ", scene.GetRootGameObjects().Select(g => g.name)));
            Directory.CreateDirectory(Report);
            File.WriteAllText(Report + "/scene_build.txt", log.ToString());
            Debug.Log("[MainMenuStageBuilder]\n" + log);
        }
    }
}
#endif
