#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor
{
    // 2026-10-23, phone performance: thousands of tiny static pieces (pallet boards, trim, fence wires, small props) each
    // cost a draw call. This pass merges them, render-only, into one mesh per 24 m cell, group, material and shadow mode
    // (root 23). A group is the child of a scene root a piece sits under (one home's interior finish, the Combover's
    // service counter, the yard lockers), so a room's props stay apart from the street's and the occlusion bake can still
    // hide them behind the room's walls. The originals keep their GameObjects, colliders and scripts; only their renderers are switched off, and the
    // list of what it switched off is kept so a re-run puts them back first. Re-run it after any pass that rebuilds props
    // (MapFinishPass, RoomDressingPass, GrottoSwimPass), then the occlusion bake.
    //
    // Never merged: anything that moves or is switched at runtime (doors and closet leaves, pickups, carts, cartons, NPCs,
    // networked, animated or physical objects, the receipt-gate perimeter fence), LOD-group members, see-through materials,
    // and pieces with more than MaxVertices (merging those saves little and copies a lot of geometry).
    // Batch: -executeMethod ProjectHollywood.Editor.StaticDrawMerge.Run   (Survey: ...StaticDrawMerge.Survey)
    public static class StaticDrawMerge
    {
        public const string RootName = "23 Draw merge 2026-10-23 — small static pieces combined";
        public const string ScenePath = "Assets/_Project/Scenes/DetroitNeighborhood.unity";
        const string Folder = "Assets/_Project/Generated/DrawMerge";
        public const string SourcesFile = Folder + "/merged_sources.txt";
        const float Cell = 24f, SmallFace = 1f;
        const int MaxVertices = 1200;
        static readonly string[] NeverUnder =
        {
            "03 Networked gameplay", "05 Woodland buffer and security perimeter", "Occlusion view volume (OcclusionCullingBake)",
            NeighborhoodArt.DetroitVisualPolish.RootName,
            NeighborhoodArt.DetroitGroundFinish.RootName,
        };

        // Game components that only carry data (nothing at runtime touches their renderers).
        static readonly string[] DataOnly = { "IndoorShelter", "RecoveredModelInfo", "RecoveredPlacementInfo", "RecoveredSourceComponentInfo" };

        public static void Survey() => Execute(apply: false);
        public static void Run() => Execute(apply: true);

        static void Execute(bool apply)
        {
            var log = new StringBuilder();
            Debug.Log("[StaticDrawMerge] " + (apply ? "merging" : "survey"));
            try
            {
                var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                Debug.Log("[StaticDrawMerge] scene open");
                // Undo a previous run: switch its originals back on, drop its merged meshes.
                int restored = 0;
                var replaced = NeighborhoodArt.DetroitVisualPolish.ReplacedRenderers();
                replaced.UnionWith(NeighborhoodArt.DetroitGroundFinish.ReplacedRenderers());
                foreach (var r in Sources())
                    if (r != null && !replaced.Contains(r)) { if (apply) r.enabled = true; restored++; }
                var old = scene.GetRootGameObjects().FirstOrDefault(g => g.name == RootName);
                if (old && apply) Object.DestroyImmediate(old);
                if (old && !apply) old.SetActive(false);
                log.AppendLine($"Previous merge: {restored} originals {(apply ? "restored" : "listed")}.");

                var candidates = new List<MeshRenderer>();
                var why = new Dictionary<string, int>();
                void Skip(string reason) => why[reason] = why.TryGetValue(reason, out var n) ? n + 1 : 1;
                var lodMembers = new HashSet<Renderer>();
                foreach (var g in Object.FindObjectsByType<LODGroup>(FindObjectsInactive.Include))
                    foreach (var lod in g.GetLODs()) foreach (var r in lod.renderers) if (r) lodMembers.Add(r);
                foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
                {
                    if (!r.enabled) continue;
                    if (!r.TryGetComponent<MeshFilter>(out var f) || !f.sharedMesh) { Skip("no mesh"); continue; }
                    var mesh = f.sharedMesh;
                    if (r.shadowCastingMode == ShadowCastingMode.ShadowsOnly) { Skip("shadows only"); continue; }
                    if (lodMembers.Contains(r)) { Skip("LOD group"); continue; }
                    if (mesh.vertexCount > MaxVertices) { Skip("too many vertices"); continue; }
                    var b = r.bounds;
                    if (OcclusionBakeRules.Face(b.size.x, b.size.y, b.size.z) >= SmallFace) { Skip("not small"); continue; }
                    if (r.sharedMaterials.Length == 0 || r.sharedMaterials.Any(m => !m || OcclusionBakeRules.SeeThrough(m.renderQueue))) { Skip("see-through"); continue; }
                    if (Under(r.transform, out string reason)) { Skip(reason); continue; }
                    candidates.Add(r);
                }
                long verts = candidates.Sum(r => (long)r.GetComponent<MeshFilter>().sharedMesh.vertexCount);
                int draws = candidates.Sum(r => Mathf.Min(r.sharedMaterials.Length, r.GetComponent<MeshFilter>().sharedMesh.subMeshCount));
                var groups = candidates.GroupBy(r => (Key(r.bounds.center), r.sharedMaterials.Length)).Count();
                log.AppendLine($"Candidates: {candidates.Count} renderers, {draws} draws, {verts / 1000}k vertices.");
                log.AppendLine("Skipped: " + string.Join(", ", why.OrderByDescending(k => k.Value).Select(k => $"{k.Key} {k.Value}")));
                foreach (var top in candidates.GroupBy(r => RootOf(r.transform)).OrderByDescending(g => g.Count()).Take(12))
                    log.AppendLine($"   {top.Count(),5}  {top.Key}");
                if (!apply) log.AppendLine("Survey only: nothing changed.");
                else
                {

                Directory.CreateDirectory(Folder);
                foreach (var stale in Directory.GetFiles(Folder, "Cell_*.asset")) AssetDatabase.DeleteAsset(stale.Replace('\\', '/'));
                var root = new GameObject(RootName).transform;
                // (cell, group, material, shadow casting, receive shadows, layer) -> pieces of submeshes
                var buckets = new Dictionary<(Vector3Int, Transform, Material, ShadowCastingMode, bool, int), List<(MeshRenderer r, Mesh m, int sub)>>();
                foreach (var r in candidates)
                {
                    var mesh = r.GetComponent<MeshFilter>().sharedMesh; var mats = r.sharedMaterials;
                    for (int s = 0; s < Mathf.Min(mesh.subMeshCount, mats.Length); s++)
                    {
                        var key = (Key(r.bounds.center), GroupOf(r.transform), mats[s], r.shadowCastingMode, r.receiveShadows, r.gameObject.layer);
                        if (!buckets.TryGetValue(key, out var list)) buckets[key] = list = new List<(MeshRenderer, Mesh, int)>();
                        list.Add((r, mesh, s));
                    }
                }
                var meshesByCell = new Dictionary<Vector3Int, List<Mesh>>();
                int built = 0; long outVerts = 0;
                foreach (var kv in buckets)
                {
                    var (cell, group, material, cast, receive, layer) = kv.Key;
                    var origin = new Vector3((cell.x + .5f) * Cell, cell.y * Cell, (cell.z + .5f) * Cell);
                    var mesh = Combine(kv.Value, origin, $"Merged {cell.x}_{cell.y}_{cell.z} {group.name} {material.name}", NeedsTangents(material));
                    if (mesh == null) continue;
                    var go = new GameObject($"Merged cell {cell.x},{cell.y},{cell.z} — {group.name} — {material.name}");
                    go.transform.SetParent(root, false); go.transform.position = origin; go.layer = layer;
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = material; mr.shadowCastingMode = cast; mr.receiveShadows = receive;
                    var first = kv.Value[0].r; mr.lightProbeUsage = first.lightProbeUsage; mr.reflectionProbeUsage = first.reflectionProbeUsage;
                    // No ContributeGI: the merged mesh has no lightmap UVs.
                    GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ReflectionProbeStatic);
                    if (!meshesByCell.TryGetValue(cell, out var cm)) meshesByCell[cell] = cm = new List<Mesh>();
                    cm.Add(mesh); built++; outVerts += mesh.vertexCount;
                }
                // One asset file per cell, so no single file grows large.
                foreach (var kv in meshesByCell)
                {
                    string path = $"{Folder}/Cell_{kv.Key.x}_{kv.Key.y}_{kv.Key.z}.asset";
                    // Stored quantised (Unity's Low mesh compression, under a millimetre over a cell): the text asset is a
                    // fraction of the size; the GPU gets the same full-precision mesh.
                    foreach (var m in kv.Value) MeshUtility.SetMeshCompression(m, ModelImporterMeshCompression.Low);
                    AssetDatabase.CreateAsset(kv.Value[0], path);
                    for (int i = 1; i < kv.Value.Count; i++) AssetDatabase.AddObjectToAsset(kv.Value[i], path);
                    // Only ever drawn: no CPU-side copy in the player (the data stays in the asset).
                    foreach (var m in kv.Value) { var so = new SerializedObject(m); so.FindProperty("m_IsReadable").boolValue = false; so.ApplyModifiedPropertiesWithoutUndo(); }
                }
                var ids = new List<string>();
                foreach (var r in candidates) { r.enabled = false; ids.Add(GlobalObjectId.GetGlobalObjectIdSlow(r).ToString()); }
                File.WriteAllLines(SourcesFile, ids);
                AssetDatabase.SaveAssets();
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                log.AppendLine($"Merged {candidates.Count} renderers ({draws} draws) into {built} renderers in {meshesByCell.Count} cells, {outVerts / 1000}k vertices. Scene saved.");
                }
            }
            catch (Exception e) { log.AppendLine("[StaticDrawMerge] FAILED: " + e); }
            Debug.Log("[StaticDrawMerge]\n" + log);
            Directory.CreateDirectory("Recordings/Graphics_2026-10-23");
            File.WriteAllText("Recordings/Graphics_2026-10-23/draw_merge_report.txt", log.ToString());
        }

        /// <summary>The renderers the last merge switched off (null where one is gone), from the open scene.</summary>
        public static MeshRenderer[] Sources()
        {
            if (!File.Exists(SourcesFile)) return new MeshRenderer[0];
            var ids = File.ReadAllLines(SourcesFile).Select(line => GlobalObjectId.TryParse(line, out var id) ? id : default).ToArray();
            var found = new Object[ids.Length];
            GlobalObjectId.GlobalObjectIdentifiersToObjectsSlow(ids, found);   // one pass over the scene for all of them
            return found.Select(o => o as MeshRenderer).ToArray();
        }

        static Vector3Int Key(Vector3 p) => new Vector3Int(Mathf.FloorToInt(p.x / Cell), Mathf.FloorToInt(p.y / Cell), Mathf.FloorToInt(p.z / Cell));

        // The scene root's child a piece sits under (a root's direct children are their own group).
        static Transform GroupOf(Transform t)
        {
            while (t.parent && t.parent.parent) t = t.parent;
            return t;
        }

        static string RootOf(Transform t)
        {
            var chain = new List<string>();
            for (var p = t; p; p = p.parent) chain.Add(p.name);
            chain.Reverse();
            return string.Join(" / ", chain.Take(Mathf.Min(2, chain.Count - 1)));
        }

        // Anything moving, switched or networked, or under a root that runtime code edits.
        static bool Under(Transform t, out string reason)
        {
            for (var at = t; at; at = at.parent)
            {
                if (NeverUnder.Contains(at.name)) { reason = "excluded root"; return true; }
                foreach (var c in at.GetComponents<Component>())
                {
                    if (c == null) continue;
                    var type = c.GetType(); string ns = type.Namespace ?? "";
                    if (c is Animator || c is Animation || c is Rigidbody || c is Cloth || c is ParticleSystem) { reason = "animated or physical"; return true; }
                    if (ns.StartsWith("Unity.Netcode")) { reason = "networked"; return true; }
                    if (ns.StartsWith("ProjectHollywood") && !DataOnly.Contains(type.Name)) { reason = "game script " + type.Name; return true; }
                }
            }
            reason = null; return false;
        }

        // The pieces' submeshes, moved into the cell's frame (positions, normals, tangents if the material uses them, first UVs, colours).
        // URP Lit and Simple Lit read tangents only for a normal map (or Lit's parallax); other shaders keep them.
        static bool NeedsTangents(Material material)
        {
            if (!material.shader.name.StartsWith("Universal Render Pipeline/")) return true;
            return material.IsKeywordEnabled("_NORMALMAP") || material.IsKeywordEnabled("_PARALLAXMAP") ||
                (material.HasProperty("_BumpMap") && material.GetTexture("_BumpMap"));
        }

        static Mesh Combine(List<(MeshRenderer r, Mesh m, int sub)> pieces, Vector3 origin, string name, bool tangents)
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var t = new List<Vector4>(); var uv = new List<Vector2>(); var col = new List<Color32>();
            var tris = new List<int>();
            bool anyColour = pieces.Any(p => p.m.colors32.Length > 0);
            var cache = new Dictionary<Mesh, (Vector3[] v, Vector3[] n, Vector4[] t, Vector2[] uv, Color32[] c)>();
            foreach (var (r, m, sub) in pieces)
            {
                if (!cache.TryGetValue(m, out var d)) cache[m] = d = (m.vertices, m.normals, m.tangents, m.uv, m.colors32);
                var matrix = Matrix4x4.Translate(-origin) * r.localToWorldMatrix;
                bool flip = matrix.determinant < 0f;
                var normalMatrix = matrix.inverse.transpose;
                var idx = m.GetTriangles(sub);
                var remap = new Dictionary<int, int>();
                int Map(int i)
                {
                    if (remap.TryGetValue(i, out int o)) return o;
                    o = v.Count; remap[i] = o;
                    v.Add(matrix.MultiplyPoint3x4(d.v[i]));
                    n.Add(d.n.Length > i ? normalMatrix.MultiplyVector(d.n[i]).normalized : Vector3.up);
                    if (tangents && d.t.Length > i) { var tw = matrix.MultiplyVector(d.t[i]).normalized; t.Add(new Vector4(tw.x, tw.y, tw.z, d.t[i].w * (flip ? -1f : 1f))); }
                    else if (tangents) t.Add(new Vector4(1, 0, 0, 1));
                    uv.Add(d.uv.Length > i ? d.uv[i] : Vector2.zero);
                    if (anyColour) col.Add(d.c.Length > i ? d.c[i] : new Color32(255, 255, 255, 255));
                    return o;
                }
                for (int i = 0; i < idx.Length; i += 3)
                {
                    int a = Map(idx[i]), b = Map(idx[i + 1]), c = Map(idx[i + 2]);
                    if (flip) { tris.Add(a); tris.Add(c); tris.Add(b); } else { tris.Add(a); tris.Add(b); tris.Add(c); }
                }
            }
            if (tris.Count == 0) return null;
            var mesh = new Mesh { name = name, indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv);
            if (tangents) mesh.SetTangents(t);
            if (anyColour) mesh.SetColors(col);
            mesh.SetTriangles(tris, 0); mesh.RecalculateBounds();
            return mesh;
        }
    }
}
#endif
