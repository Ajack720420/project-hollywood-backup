#if UNITY_EDITOR
using System.Reflection;
using Unity.Netcode;
using UnityEditor;
using UnityEngine;

namespace ProjectHollywood.Editor
{
    /// <summary>
    /// Writes a network prefab's Netcode id (NetworkObject.GlobalObjectIdHash) into the asset the way Netcode works it out:
    /// the asset's GlobalObjectId, hashed with Netcode's XXHash32. A player build fills it in while building, but the editor
    /// uses the stored value, and the hangout car prefab was saved with 0 (its builder ran in batch mode, where the
    /// OnValidate route did not take). An editor host then holds a different prefab list from any built client, and Netcode
    /// refuses every one of them ("NetworkConfig mismatch"): the build has 2370085639 for the car.
    ///   Unity -batchmode -executeMethod ProjectHollywood.Editor.NetworkPrefabIds.StampHangoutVehicle -quit
    /// </summary>
    public static class NetworkPrefabIds
    {
        public static void StampHangoutVehicle() => Stamp(HangoutVehicleBuilder.PrefabPath);

        /// <summary>
        /// The same for a scene's placed network objects: NetworkTest's were stored with 0, so an editor host could not match
        /// a built client (the editor-only tests renumber them on load, PrepareSceneIdsForEditor). Netcode's own OnValidate works
        /// each one out; the scene is then saved.
        ///   Unity -batchmode -executeMethod ProjectHollywood.Editor.NetworkPrefabIds.StampNetworkTestScene -quit
        /// </summary>
        public static void StampNetworkTestScene() => StampScene("Assets/_Project/Scenes/NetworkTest.unity");

        public static void StampScene(string path)
        {
            var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(path, UnityEditor.SceneManagement.OpenSceneMode.Single);
            var validate = typeof(NetworkObject).GetMethod("OnValidate", BindingFlags.NonPublic | BindingFlags.Instance);
            foreach (var root in scene.GetRootGameObjects())
                foreach (var network in root.GetComponentsInChildren<NetworkObject>(true))
                {
                    var serialized = new SerializedObject(network);
                    uint before = serialized.FindProperty("GlobalObjectIdHash").uintValue;
                    validate?.Invoke(network, null);
                    serialized.Update();
                    uint after = serialized.FindProperty("GlobalObjectIdHash").uintValue;
                    EditorUtility.SetDirty(network);
                    Debug.Log($"[NetworkPrefabIds] {path}: {network.name} {GlobalObjectId.GetGlobalObjectIdSlow(network)} -> {after} (was {before})");
                }
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
            UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene);
        }

        public static uint Stamp(string path)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var network = prefab != null ? prefab.GetComponent<NetworkObject>() : null;
            if (network == null) { Debug.LogError("[NetworkPrefabIds] No NetworkObject prefab at " + path); return 0u; }
            var globalId = GlobalObjectId.GetGlobalObjectIdSlow(network);
            var hash32 = typeof(NetworkObject).Assembly.GetType("Unity.Netcode.XXHash")
                ?.GetMethod("Hash32", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(string) }, null);
            if (hash32 == null) { Debug.LogError("[NetworkPrefabIds] Netcode's XXHash.Hash32(string) was not found"); return 0u; }
            uint hash = (uint)hash32.Invoke(null, new object[] { globalId.ToString() });
            var serialized = new SerializedObject(network);
            var stored = serialized.FindProperty("GlobalObjectIdHash");
            uint before = stored.uintValue;
            // Netcode's OnValidate fixes the value in memory when the editor loads the asset, so the loaded value can already be
            // right while the file still holds 0 (which is what play mode loads): always write it back.
            stored.uintValue = hash;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(prefab);
            AssetDatabase.SaveAssetIfDirty(prefab);
            AssetDatabase.SaveAssets();
            Debug.Log($"[NetworkPrefabIds] {path}: {globalId} -> {hash} (was {before})");
            return hash;
        }
    }
}
#endif
