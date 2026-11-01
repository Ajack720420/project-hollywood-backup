#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectHollywood.Editor
{
    // A renderer listed by two LODGroups is switched by both: Unity logs a stack-traced warning each time
    // either group registers (scene load, enable), and the groups can disagree, so the prop pops or vanishes.
    // The mansion collection builder instantiated each library FBX (whose importer adds its own LODGroup),
    // renamed it Visual_LODn and added the item's real group on the root; the props were then unpacked into
    // the scenes. Keep the outer group: drop a nested group whose renderers the outer one already switches,
    // or take the shared renderers out of it when it also switches renderers of its own.
    public static class SharedLodGroupFix
    {
        public static readonly string[] Scenes =
        {
            "Assets/_Project/Scenes/MainMenu.unity", "Assets/_Project/Scenes/Mansion.unity", "Assets/_Project/Scenes/DetroitNeighborhood.unity",
            "Assets/_Project/Scenes/AfterParty.unity", "Assets/_Project/Scenes/WhiteParty.unity",
        };

        public static IEnumerable<Renderer> Listed(LODGroup group) =>
            group.GetLODs().SelectMany(l => l.renderers ?? new Renderer[0]).Where(r => r);

        // Renderers listed by more than one group, with the groups that list them.
        public static Dictionary<Renderer, List<LODGroup>> Shared(IEnumerable<LODGroup> groups)
        {
            var owners = new Dictionary<Renderer, List<LODGroup>>();
            foreach (var group in groups)
                foreach (var renderer in Listed(group).Distinct())
                {
                    if (!owners.TryGetValue(renderer, out var list)) owners[renderer] = list = new List<LODGroup>();
                    list.Add(group);
                }
            return owners.Where(o => o.Value.Count > 1).ToDictionary(o => o.Key, o => o.Value);
        }

        // Returns (groups removed, groups trimmed, renderers still shared between unrelated groups).
        public static (int removed, int trimmed, int unresolved) Fix(IList<LODGroup> groups)
        {
            int removed = 0, trimmed = 0;
            var shared = Shared(groups);
            foreach (var inner in shared.Values.SelectMany(g => g).Distinct().ToArray())
            {
                if (!inner || inner.transform.parent == null) continue;
                var outer = inner.transform.parent.GetComponentsInParent<LODGroup>(true);
                var covered = new HashSet<Renderer>(outer.SelectMany(Listed));
                var own = Listed(inner).ToArray();
                if (!own.Any(covered.Contains)) continue;
                if (own.All(covered.Contains)) { Object.DestroyImmediate(inner); removed++; continue; }
                var lods = inner.GetLODs();
                for (int i = 0; i < lods.Length; i++) lods[i].renderers = (lods[i].renderers ?? new Renderer[0]).Where(r => r && !covered.Contains(r)).ToArray();
                inner.SetLODs(lods); inner.RecalculateBounds(); trimmed++;
            }
            int unresolved = Shared(groups.Where(g => g)).Count;
            return (removed, trimmed, unresolved);
        }

        public static LODGroup[] SceneGroups() =>
            Object.FindObjectsByType<LODGroup>(FindObjectsInactive.Include);

        [MenuItem("ProjectHollywood/Fix renderers shared by two LOD groups")]
        public static void FixAll()
        {
            // Prefabs first, so scene instances of them pick the fix up.
            int prefabs = 0;
            foreach (string path in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" }).Select(AssetDatabase.GUIDToAssetPath))
            {
                // Cheap text filter: only prefabs holding two or more LODGroups can share a renderer.
                if (!path.EndsWith(".prefab") || CountGroups(File.ReadAllText(path)) < 2) continue;
                var contents = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    var result = Fix(contents.GetComponentsInChildren<LODGroup>(true));
                    if (result.removed + result.trimmed == 0) continue;
                    PrefabUtility.SaveAsPrefabAsset(contents, path); prefabs++;
                    Debug.Log($"[SharedLodGroupFix] {path}: removed {result.removed}, trimmed {result.trimmed}, unresolved {result.unresolved}");
                }
                finally { PrefabUtility.UnloadPrefabContents(contents); }
            }
            foreach (string scenePath in Scenes)
            {
                var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
                var groups = SceneGroups();
                var result = Fix(groups.Where(g => !PrefabUtility.IsPartOfPrefabInstance(g)).ToArray());
                Debug.Log($"[SharedLodGroupFix] {scenePath}: {groups.Length} groups, removed {result.removed}, trimmed {result.trimmed}, unresolved {result.unresolved}, still shared {Shared(SceneGroups()).Count}");
                if (result.removed + result.trimmed > 0) { EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); }
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[SharedLodGroupFix] fixed {prefabs} prefabs");
        }

        static int CountGroups(string yaml)
        {
            int count = 0;
            for (int at = yaml.IndexOf("\nLODGroup:"); at >= 0; at = yaml.IndexOf("\nLODGroup:", at + 1)) count++;
            return count;
        }
    }
}
#endif
