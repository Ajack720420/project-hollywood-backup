#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace ProjectHollywood.Editor.AfterParty
{
    /// <summary>Measures the imported dispensary pack and Flint props (bounds, groups, materials) for the After-Party layout.</summary>
    public static class AfterPartySurvey
    {
        const string Output = "Recordings/AfterParty_2026-10-26";

        public static void Run()
        {
            Directory.CreateDirectory(Output);
            AssetDatabase.Refresh();
            var setup = System.Type.GetType("GameAssets.DispAMaterialSetup, Assembly-CSharp-Editor");
            setup?.GetMethod("Run")?.Invoke(null, null);
            AssetDatabase.Refresh();
            var lines = new List<string>();
            var interior = AssetDatabase.LoadAssetAtPath<GameObject>(AfterPartyAssets.DispensaryModel);
            if (interior == null) lines.Add("DISPENSARY MODEL MISSING");
            else
            {
                var go = (GameObject)Object.Instantiate(interior);
                lines.Add("Dispensary whole: " + Fmt(Bounds(go)));
                foreach (Transform group in go.transform)
                {
                    lines.Add($"GROUP {group.name}: {Fmt(Bounds(group.gameObject))} children={group.childCount}");
                    foreach (Transform child in group)
                    {
                        var r = child.GetComponent<Renderer>();
                        int tris = child.GetComponent<MeshFilter>() && child.GetComponent<MeshFilter>().sharedMesh ? child.GetComponent<MeshFilter>().sharedMesh.triangles.Length / 3 : 0;
                        lines.Add($"   {child.name}: {Fmt(Bounds(child.gameObject))} tris={tris} mats={(r ? string.Join(",", r.sharedMaterials.Select(m => m ? m.name : "null")) : "")}");
                    }
                }
                Object.DestroyImmediate(go);
            }
            foreach (var path in Directory.GetFiles("Assets/Dispensary_A_HexLeaf/Props", "*.fbx").Concat(Directory.GetFiles(AfterPartyAssets.FlintProps, "*.glb")))
            {
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path.Replace('\\', '/'));
                if (asset == null) { lines.Add("PROP MISSING " + path); continue; }
                var go = (GameObject)Object.Instantiate(asset);
                var mats = go.GetComponentsInChildren<Renderer>().SelectMany(r => r.sharedMaterials).Where(m => m).Select(m => m.name).Distinct();
                lines.Add($"PROP {Path.GetFileName(path)}: {Fmt(Bounds(go))} renderers={go.GetComponentsInChildren<Renderer>().Length} mats={string.Join(",", mats)}");
                Object.DestroyImmediate(go);
            }
            File.WriteAllLines(Output + "/survey.txt", lines);
            Debug.Log("[AfterPartySurvey] wrote " + lines.Count + " lines");
        }

        /// <summary>Top-down plan of the dispensary's walls and glass at waist and head height, 0.25 m cells ('#' wall, '+' low only, '.' free).</summary>
        public static void Plan()
        {
            Directory.CreateDirectory(Output);
            var go = (GameObject)Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(AfterPartyAssets.DispensaryModel));
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
            {
                string g = mf.transform.parent ? mf.transform.parent.name : "";
                if (g.StartsWith("ARCH_Walls") || g.StartsWith("ARCH_Glass") || g.StartsWith("FIX_") || g.StartsWith("LAY_") || mf.name.StartsWith("Lobby_CedarSlats") || mf.name.StartsWith("Sales_Concrete"))
                    mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
            }
            Physics.SyncTransforms();
            var lines = new List<string>();
            const float cell = .25f;
            for (float z = .6f; z >= -24.6f; z -= cell)
            {
                var row = new System.Text.StringBuilder();
                for (float x = -26.6f; x <= .6f; x += cell)
                {
                    var c = new Vector3(x, 0, z);
                    bool head = Physics.CheckBox(c + Vector3.up * 1.7f, new Vector3(cell * .45f, .25f, cell * .45f));
                    bool waist = Physics.CheckBox(c + Vector3.up * .7f, new Vector3(cell * .45f, .45f, cell * .45f));
                    var hits = Physics.OverlapBox(c + Vector3.up * 1.2f, new Vector3(cell * .45f, 1f, cell * .45f));
                    char ch = '.';
                    if (hits.Length > 0)
                    {
                        string n = hits[0].name;
                        ch = n == "Walls" ? '#' : n.Contains("Glass") ? 'G' : n.Contains("Frame") || n.Contains("Portal") ? 'F' : head ? 'o' : waist ? '+' : '.';
                    }
                    row.Append(ch);
                }
                lines.Add($"{z,7:F2} {row}");
            }
            lines.Insert(0, "x from -26.6 step .25; rows z from .6 down");
            File.WriteAllLines(Output + "/dispensary_plan.txt", lines);
            // Each wall gap along the outer walls and BOH partitions as text, for door placement.
            Object.DestroyImmediate(go);
        }

        /// <summary>Writes the dispensary's combined wall mesh in the model frame as OBJ (for offline analysis of its pieces).</summary>
        public static void ExportWalls()
        {
            Directory.CreateDirectory(Output);
            var go = (GameObject)Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(AfterPartyAssets.DispensaryModel));
            var walls = go.GetComponentsInChildren<MeshFilter>().First(m => m.name == "Walls");
            var mesh = walls.sharedMesh; var sb = new System.Text.StringBuilder();
            foreach (var v in mesh.vertices) { var p = go.transform.InverseTransformPoint(walls.transform.TransformPoint(v)); sb.AppendLine($"v {p.x:F4} {p.y:F4} {p.z:F4}"); }
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                var t = mesh.GetTriangles(s);
                for (int i = 0; i < t.Length; i += 3) sb.AppendLine($"f {t[i] + 1} {t[i + 1] + 1} {t[i + 2] + 1}");
            }
            File.WriteAllText(Output + "/dispensary_walls.obj", sb.ToString());
            Object.DestroyImmediate(go);
        }

        /// <summary>The project's palm / cypress / plant models: bounds, material slots, and the recovered palm materials' textures.</summary>
        public static void Plants()
        {
            Directory.CreateDirectory(Output);
            var lines = new List<string>();
            foreach (var path in Directory.GetFiles("Assets/_Project/Models/Mansion/StaticMeshes/Veg", "*.FBX"))
            {
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path.Replace('\\', '/'));
                if (!asset) continue;
                var go = (GameObject)Object.Instantiate(asset);
                var mats = go.GetComponentsInChildren<Renderer>().SelectMany(r => r.sharedMaterials.Select(m => m ? m.name + "(" + (m.mainTexture ? m.mainTexture.name : "-") + ")" : "null"));
                lines.Add($"{Path.GetFileName(path)}: {Fmt(Bounds(go))} renderers={go.GetComponentsInChildren<Renderer>().Length} slots={string.Join(",", mats)}");
                Object.DestroyImmediate(go);
            }
            foreach (var path in Directory.GetFiles("Assets/_Project/Recovered/Materials", "*Palm*.mat"))
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(path.Replace('\\', '/'));
                lines.Add($"MAT {m.name}: shader {m.shader.name} tex {(m.mainTexture ? AssetDatabase.GetAssetPath(m.mainTexture) : "-")} cutoff {(m.HasProperty("_AlphaClip") ? m.GetFloat("_AlphaClip") : -1)}");
            }
            File.WriteAllLines(Output + "/plants.txt", lines);
        }

        public static void PalmModel()
        {
            UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene);
            var lines = new List<string>();
            foreach (var n in new[] { "SM_Veg_PalmTree_01", "SM_Veg_Tree_Cypress", "SM_Veg_Plant_Palm_01" })
            {
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Models/Mansion/StaticMeshes/Veg/" + n + ".FBX");
                var go = (GameObject)PrefabUtility.InstantiatePrefab(asset);
                Physics.SyncTransforms();
                foreach (var t in go.GetComponentsInChildren<Transform>(true))
                    lines.Add($"{n} node {t.name} localPos {t.localPosition:F2} localRot {t.localEulerAngles:F1} localScale {t.localScale:F3}");
                var mf = go.GetComponentInChildren<MeshFilter>(); var mr = go.GetComponentInChildren<MeshRenderer>();
                lines.Add($"  mesh bounds {mf.sharedMesh.bounds.center:F1} size {mf.sharedMesh.bounds.size:F1}; renderer bounds {mr.bounds.size:F2}; localBounds {LocalBoundsOf(go.transform).size:F2}");
                for (int i = 0; i < mf.sharedMesh.subMeshCount; i++) lines.Add($"  submesh {i} bounds {mf.sharedMesh.GetSubMesh(i).bounds.size:F1}");
                var imp = (ModelImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(asset));
                lines.Add($"  importer globalScale {imp.globalScale} useFileScale {imp.useFileScale} fileScale {imp.fileScale} bakeAxis {imp.bakeAxisConversion}");
                Object.DestroyImmediate(go);
            }
            File.WriteAllLines(Output + "/palmmodel.txt", lines);
        }

        static Bounds LocalBoundsOf(Transform root)
        {
            bool any = false; var b = new Bounds();
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>())
            {
                var mb = mf.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var p = root.InverseTransformPoint(mf.transform.TransformPoint(mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1))));
                    if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p);
                }
            }
            return b;
        }

        public static void PalmCheck()
        {
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene(AfterPartyBuilder.ScenePath);
            var lines = new List<string>();
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Where(t => t.name == "Palm" || t.name == "Italian cypress").Take(6))
            {
                var r = t.GetComponentInChildren<Renderer>();
                lines.Add($"{t.name} at {t.position:F1} scale {t.localScale.x:F5} bounds {r.bounds.size:F2} mats {string.Join(",", r.sharedMaterials.Select(m => m ? m.name : "null"))} child {r.transform.localRotation.eulerAngles:F0}/{r.transform.localScale:F3}");
            }
            lines.Add("palms " + Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Count(t => t.name == "Palm"));
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Where(t => t.name.StartsWith("DHB_Tree")).Take(4)) lines.Add("kit tree " + t.name + " under " + t.parent.name + "/" + (t.parent.parent ? t.parent.parent.name : ""));
            File.WriteAllLines(Output + "/palms.txt", lines);
        }

        static Bounds Bounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
            var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); return b;
        }

        static string Fmt(Bounds b) => $"min {b.min.x:F2},{b.min.y:F2},{b.min.z:F2} max {b.max.x:F2},{b.max.y:F2},{b.max.z:F2} size {b.size.x:F2}x{b.size.y:F2}x{b.size.z:F2}";
    }
}
#endif
