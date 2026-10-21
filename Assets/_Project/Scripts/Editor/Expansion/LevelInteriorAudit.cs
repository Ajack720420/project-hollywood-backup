#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectHollywood.Editor.Expansion
{
    // Read-only: interior props that look like placeholders (primitive / box meshes with flat untextured
    // materials), grouped by the generator group that made them, plus props floating above or sunk into floors.
    public static class LevelInteriorAudit
    {
        const string Out = "Recordings/LevelPolish_2026-10-20/interior_audit.txt";
        static readonly string[] Primitives = { "Cube", "Cylinder", "Sphere", "Capsule", "Plane", "Quad" };
        static readonly string[] InteriorRoots = { "07 Furnished", "08 Flint", "09 Enclosed", "10 Original mansion", "11 Combover", "12 Wal-Debt", "Detroit Neighborhood", "13 Level polish" };

        public static void Run()
        {
            var scene = EditorSceneManager.OpenScene(ExpansionBuilder.ScenePath, OpenSceneMode.Single);
            var sb = new StringBuilder();
            var flagged = new List<(string group, string line)>();
            int props = 0;
            foreach (var root in scene.GetRootGameObjects().Where(g => !g.name.StartsWith("14 Interior polish")))
                foreach (var r in root.GetComponentsInChildren<MeshRenderer>(false))
                {
                    if (!r.enabled) continue;
                    var f = r.GetComponent<MeshFilter>(); if (!f || !f.sharedMesh) continue;
                    var b = r.bounds; float max = Mathf.Max(b.size.x, b.size.y, b.size.z), min = Mathf.Min(b.size.x, b.size.y, b.size.z);
                    if (max > 2.8f || max < .06f) continue;          // architecture, or specks
                    if (min < .015f && max > 1.2f) continue;          // wall panels, rugs and floor finishes
                    props++;
                    var mesh = f.sharedMesh;
                    bool primitive = Primitives.Contains(mesh.name) || mesh.name.StartsWith("Block_") || mesh.vertexCount <= 24;
                    if (!primitive) continue;
                    var m = r.sharedMaterial;
                    bool textured = m && m.HasProperty("_BaseMap") && m.GetTexture("_BaseMap");
                    string group = Group(r.transform);
                    flagged.Add((group, $"    {r.name} | mesh {mesh.name} v{mesh.vertexCount} | size {b.size:F2} at {b.center:F1} | {(m ? m.name : "-")}{(textured ? " [tex]" : " [flat]")}"));
                }
            sb.AppendLine($"Interior-scale props checked: {props}; box/primitive meshes among them: {flagged.Count}");
            foreach (var g in flagged.GroupBy(x => x.group).OrderByDescending(g => g.Count()))
            {
                sb.AppendLine($"== {g.Key}  ({g.Count()})");
                foreach (var x in g.Take(40)) sb.AppendLine(x.line);
                if (g.Count() > 40) sb.AppendLine($"    ... {g.Count() - 40} more");
            }
            File.WriteAllText(Out, sb.ToString());
        }

        // The generator-level group: the second or third ancestor below the scene root.
        static string Group(Transform t)
        {
            var chain = new List<Transform>();
            for (var p = t; p; p = p.parent) chain.Add(p);
            chain.Reverse();
            return string.Join(" / ", chain.Take(Mathf.Min(3, chain.Count - 1)).Select(c => c.name));
        }
    }
}
#endif
