using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace DetroitHouseBuilder.Editor
{
    /// <summary>
    /// Bakes a generated property into a reusable, static prefab: procedural meshes (walls, roof,
    /// lawns...) are copied into mesh assets with lightmap UVs; large surfaces contribute GI, foliage
    /// and small kit pieces use light probes. Kit meshes stay shared (instancing is preserved).
    /// The bake works on a copy: the property in the scene stays live and can keep regenerating.
    /// Export to FBX from the prefab with Unity's FBX Exporter package if needed.
    /// </summary>
    public static class PropertyBaker
    {
        public const string BakedRoot = "Assets/DetroitHouseBuilder/Baked";

        [MenuItem("Tools/Detroit House Builder/Bake Selected Property to Prefab", priority = 80)]
        public static void BakeSelected()
        {
            var go = Selection.activeGameObject;
            var p = go != null ? go.GetComponentInParent<DetroitProperty>() : null;
            if (p == null) { EditorUtility.DisplayDialog("Detroit House Builder", "Select a PROPERTY first.", "OK"); return; }
            string path = Bake(p);
            EditorGUIUtility.PingObject(AssetDatabase.LoadAssetAtPath<GameObject>(path));
        }

        [MenuItem("Tools/Detroit House Builder/Bake Selected Property to Prefab", true)]
        static bool BakeSelectedValidate() => Selection.activeGameObject != null && Selection.activeGameObject.GetComponentInParent<DetroitProperty>() != null;

        public static string Bake(DetroitProperty p, bool lightmapUVs = true)
        {
            string folder = $"{BakedRoot}/{Sanitize(p.name)}_{p.seeds.master}";
            KitCatalogBuilder.EnsureFolder(folder);
            var clone = Object.Instantiate(p.gameObject);
            clone.name = p.name;
            int count = 0;
            try
            {
                // the prefab is a static result: it does not carry the generator
                Object.DestroyImmediate(clone.GetComponent<DetroitProperty>());
                var copies = new Dictionary<Mesh, Mesh>();
                Mesh CopyOf(Mesh src, string label)
                {
                    if (src == null || AssetDatabase.Contains(src)) return src;      // kit meshes are already assets
                    if (copies.TryGetValue(src, out var c)) return c;
                    c = Object.Instantiate(src);
                    c.name = label;
                    if (lightmapUVs)
                    {
                        UnwrapParam.SetDefaults(out var settings);
                        settings.packMargin = 0.01f;
                        Unwrapping.GenerateSecondaryUVSet(c, settings);
                    }
                    AssetDatabase.CreateAsset(c, $"{folder}/{label}_{count++:000}.asset");
                    copies[src] = c;
                    return c;
                }
                foreach (var mf in clone.GetComponentsInChildren<MeshFilter>(true))
                    mf.sharedMesh = CopyOf(mf.sharedMesh, Sanitize((mf.transform.parent != null ? mf.transform.parent.name + "_" : "") + mf.name));
                foreach (var mc in clone.GetComponentsInChildren<MeshCollider>(true))
                    mc.sharedMesh = CopyOf(mc.sharedMesh, Sanitize(mc.name + "_Collider"));
                foreach (var r in clone.GetComponentsInChildren<MeshRenderer>(true))
                {
                    bool foliage = false;
                    foreach (var m in r.sharedMaterials)
                        if (m != null && (m.name.StartsWith("Leaves_") || m.name.StartsWith("GrassCard") || m.name.StartsWith("WeedsCard") || m.name.StartsWith("FlowersCard"))) foliage = true;
                    bool large = r.bounds.size.x > 1.5f || r.bounds.size.z > 1.5f;
                    var flags = StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ReflectionProbeStatic;
                    if (large && !foliage) flags |= StaticEditorFlags.ContributeGI | StaticEditorFlags.OccluderStatic;
                    GameObjectUtility.SetStaticEditorFlags(r.gameObject, flags);
                    r.receiveGI = (large && !foliage) ? ReceiveGI.Lightmaps : ReceiveGI.LightProbes;
                    if (foliage) r.shadowCastingMode = ShadowCastingMode.On;
                }
                string path = $"{folder}/{Sanitize(p.name)}.prefab";
                PrefabUtility.SaveAsPrefabAsset(clone, path);
                AssetDatabase.SaveAssets();
                Debug.Log($"[DHB] Baked {p.name}: {count} procedural meshes -> {path}");
                return path;
            }
            finally
            {
                Object.DestroyImmediate(clone);
            }
        }

        static string Sanitize(string s)
        {
            foreach (char c in System.IO.Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
            return s.Replace(' ', '_');
        }
    }
}
