#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;

namespace ProjectHollywood.Editor
{
    public static class PortReviewSceneRepair
    {
        public static void RepairDiningSpawnAndBuild()
        {
            var scene = EditorSceneManager.OpenScene("Assets/_Project/Scenes/Mansion.unity", OpenSceneMode.Single);
            var match = UnityEngine.Object.FindAnyObjectByType<MatchStateNetwork>();
            Transform spawn = match.survivorSpawnPoints[2];
            Debug.Log($"[PortReview] Dining spawn before repair: {spawn.position}");
            Vector3 original = spawn.position;
            foreach (var col in Physics.OverlapCapsule(original + Vector3.up * 0.4f, original + Vector3.up * 1.4f, 0.325f))
                Debug.Log($"[PortReview] Original spawn overlap: {col.name}");
            spawn.position = new Vector3(17f, 0.15f, -13f);
            Physics.SyncTransforms();
            if (!GameplayPhysics.CanOccupy(spawn.position, 1.8f, 0.35f, null))
                throw new InvalidOperationException("Replacement dining spawn is obstructed; scene not saved.");
            EditorUtility.SetDirty(spawn);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[PortReview] Repaired dining spawn: {spawn.position}");
            ProjectSetup.BuildWindowsStandalone();
        }
    }
}
#endif
