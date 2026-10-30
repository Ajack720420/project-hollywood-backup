#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectHollywood.Editor.WhiteParty
{
    // Snow lying on everything out of doors: railings, lamp heads, signal heads, sills, stoops, benches, fence and wall
    // tops, signs, branches. Every face that looks up (from the built level and the prop polish alike), is out in the open
    // (nothing above it for 40 m) and is off the ground gets a copy of itself lifted 1.5-4.5 cm (deeper on wider faces), with
    // a skirt down round its outline, in the snow material; the copies are merged into one mesh per 40 m cell. Render only, built once, no runtime cost beyond the
    // triangles. Skipped: the ground and anything on it (sidewalks, streets, yards: shovelled, ploughed or snow already),
    // slivers under 3 cm wide, big faces (roofs and terraces, which have their own snow), glass, glowing and see-through materials, the snow itself,
    // anything that moves (doors, pickups, the trains, the searchlights) and everything under a roof.
    public static partial class WhitePartyBuilder
    {
        const float CapMinWidth = .03f, CapMinArea = .0012f, CapMaxArea = 1.6f, CapMinHeight = .35f, CapCell = 40f;
        const int CapBudget = 300000;

        static bool InModelledFacade(Transform t)
        {
            // These generated details already carry fitted snow. Re-capping their disconnected parts leaves
            // floating fragments when a prop is replaced and doubles the snow on branches and small fittings.
            for (; t; t = t.parent)
                if (t.name == FacadeGroup || t.name == WhitePartyVisualPolish.RootName || t.name == WhitePartyBuildingPolish.RootName) return true;
            return false;
        }

        public static void RebuildSnowCapsForOpenScene()
        {
            snowRoot = GameObject.Find("14 Snow").transform;
            streets = GameObject.Find("01 Streets and sidewalks").transform;
            subway = GameObject.Find("06 The D train").transform;
            markers = GameObject.Find("04 Traversal checkpoints").transform;
            snow = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(Mats + "/WP_Snow.mat");
            var previous = snowRoot.Find("Snow caps"); if (previous) Object.DestroyImmediate(previous.gameObject);
            SnowCaps(); CreatePendingMeshes();
        }

        static void SnowCaps()
        {
            Physics.SyncTransforms();
            var root = Group(snowRoot, "Snow caps");
            var cells = new Dictionary<Vector2Int, (List<Vector3> v, List<Vector2> uv, List<int> t)>();
            int tris = 0, covered = 0, renderers = 0;
            var skipRoots = new[] { streets, snowRoot, subway, markers };
            foreach (var mr in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (!mr.enabled || !mr.gameObject.activeInHierarchy || mr.GetComponent<TextMesh>()) continue;
                if (skipRoots.Any(r => r && mr.transform.IsChildOf(r))) continue;
                if (InModelledFacade(mr.transform)) continue;   // its ledges have their own snow (Architecture)
                if (mr.GetComponentInParent<NetworkObject>() || mr.GetComponentInParent<Rigidbody>() || mr.GetComponentInParent<Gameplay.SearchlightSweep>()) continue;
                if (InParkedCar(mr.transform)) continue;   // cars have their own draped snow (CarSnow)
                var mf = mr.GetComponent<MeshFilter>(); var mesh = mf ? mf.sharedMesh : null;
                if (!mesh || mesh.vertexCount > 120000) continue;
                var mats = mr.sharedMaterials;
                var world = mr.transform.localToWorldMatrix;
                Vector3[] verts = null; bool used = false;
                for (int sm = 0; sm < mesh.subMeshCount; sm++)
                {
                    var mat = mats.Length == 0 ? null : mats[Mathf.Min(sm, mats.Length - 1)];
                    if (!Cappable(mat)) continue;
                    verts ??= mesh.vertices.Select(p => world.MultiplyPoint3x4(p)).ToArray();
                    var idx = mesh.GetTriangles(sm);
                    var faces = new List<(Vector3 a, Vector3 b, Vector3 c, Vector3 centre)>();
                    for (int i = 0; i + 2 < idx.Length; i += 3)
                    {
                        Vector3 a = verts[idx[i]], b = verts[idx[i + 1]], c = verts[idx[i + 2]];
                        var n = Vector3.Cross(b - a, c - a); float twice = n.magnitude;
                        if (twice < CapMinArea * 2f || twice > CapMaxArea * 2f || n.y / twice < .72f) continue;
                        // Slivers (shutter ribs, mouldings' lips) hold no snow worth drawing.
                        if (Mathf.Min((b - a).magnitude, Mathf.Min((c - b).magnitude, (a - c).magnitude)) < CapMinWidth) continue;
                        var centre = (a + b + c) / 3f;
                        if (centre.y < CapMinHeight || centre.y < GroundBelow(centre) + .3f) continue;
                        if (Physics.Raycast(centre + Vector3.up * .06f, Vector3.up, 40f, ~0, QueryTriggerInteraction.Ignore)) { covered++; continue; }
                        faces.Add((a, b, c, centre));
                    }
                    // Edges only one capped face has are the cap's outline: those get a skirt down to the surface, so the
                    // snow has a body from the side (the edges between capped faces stay inside it).
                    var edges = new Dictionary<(Vector3Int, Vector3Int), int>();
                    foreach (var f in faces)
                        foreach (var (u, w) in new[] { (f.a, f.b), (f.b, f.c), (f.c, f.a) })
                        {
                            var key = EdgeKey(u, w); edges.TryGetValue(key, out int count); edges[key] = count + 1;
                        }
                    foreach (var f in faces)
                    {
                        if (tris >= CapBudget) break;
                        var cellKey = new Vector2Int(Mathf.FloorToInt(f.centre.x / CapCell), Mathf.FloorToInt(f.centre.z / CapCell));
                        if (!cells.TryGetValue(cellKey, out var cell)) cells[cellKey] = cell = (new List<Vector3>(), new List<Vector2>(), new List<int>());
                        // As deep as the thing is narrow (a rail carries a thin line, a sill or a bench a proper layer).
                        float shortest = Mathf.Min((f.b - f.a).magnitude, Mathf.Min((f.c - f.b).magnitude, (f.a - f.c).magnitude));
                        var up = Vector3.up * Mathf.Clamp(shortest * .7f, .015f, .045f);
                        Tri(cell, f.a + up, f.b + up, f.c + up); tris++;
                        foreach (var (u, w) in new[] { (f.a, f.b), (f.b, f.c), (f.c, f.a) })
                        {
                            if (edges[EdgeKey(u, w)] > 1) continue;
                            var drop = Vector3.down * .006f;
                            Vector3 p0 = u + up, p1 = w + up, p2 = w + drop, p3 = u + drop;
                            // Face the skirt away from the cap's middle.
                            if (Vector3.Dot(Vector3.Cross(p1 - p0, p2 - p0), (u + w) * .5f - f.centre) < 0f) { (p0, p1) = (p1, p0); (p2, p3) = (p3, p2); }
                            Tri(cell, p0, p1, p2); Tri(cell, p0, p2, p3); tris += 2;
                        }
                        used = true;
                    }
                }
                if (used) renderers++;
            }
            foreach (var (key, cell) in cells.OrderBy(c => c.Key.x).ThenBy(c => c.Key.y))
            {
                var mesh = new Mesh { indexFormat = cell.v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                mesh.SetVertices(cell.v); mesh.SetUVs(0, cell.uv); mesh.SetTriangles(cell.t, 0);
                mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
                var go = new GameObject($"Snow caps {key.x},{key.y}"); go.transform.SetParent(root, false);
                go.AddComponent<MeshFilter>().sharedMesh = SaveSnowCapMesh(mesh, $"WP_Snow_caps_{key.x}_{key.y}");
                var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = snow; r.shadowCastingMode = ShadowCastingMode.Off;
                go.isStatic = true;
            }
            log.Add($"Snow caps: {tris} triangles on {renderers} renderers in {cells.Count} cells ({covered} faces under cover skipped){(tris >= CapBudget ? " BUDGET REACHED" : "")}");
        }

        static Mesh SaveSnowCapMesh(Mesh fresh, string name)
        {
            string path = Meshes + "/" + name + ".asset";
            var mesh = UnityEditor.AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (!mesh) { fresh.name = name; pendingMeshes.Add((fresh, path)); return fresh; }
            // Mesh APIs invalidate uploaded buffers when stale caps are replaced with a different vertex layout.
            mesh.Clear(); mesh.indexFormat = fresh.indexFormat;
            mesh.SetVertices(fresh.vertices); mesh.SetNormals(fresh.normals); mesh.SetUVs(0, fresh.uv);
            mesh.SetTangents(fresh.tangents); mesh.SetTriangles(fresh.triangles, 0); mesh.bounds = fresh.bounds;
            UnityEditor.EditorUtility.SetDirty(mesh); Object.DestroyImmediate(fresh); return mesh;
        }

        static void Tri((List<Vector3> v, List<Vector2> uv, List<int> t) cell, Vector3 a, Vector3 b, Vector3 c)
        {
            int k = cell.v.Count;
            foreach (var p in new[] { a, b, c }) { cell.v.Add(p); cell.uv.Add(new Vector2(p.x + p.y, p.z + p.y) * .5f); }
            cell.t.Add(k); cell.t.Add(k + 1); cell.t.Add(k + 2);
        }

        // An edge by its two ends, to the millimetre and either way round (meshes split vertices at seams).
        static (Vector3Int, Vector3Int) EdgeKey(Vector3 u, Vector3 w)
        {
            Vector3Int a = Vector3Int.RoundToInt(u * 1000f), b = Vector3Int.RoundToInt(w * 1000f);
            return a.x < b.x || a.x == b.x && (a.y < b.y || a.y == b.y && a.z < b.z) ? (a, b) : (b, a);
        }

        static bool InParkedCar(Transform t)
        {
            for (; t; t = t.parent) if (t.name.StartsWith("Parked car")) return true;
            return false;
        }

        // The first ground below a point (the collider it would land on), for "is this face off the ground".
        static float GroundBelow(Vector3 p) =>
            Physics.Raycast(p + Vector3.up * .05f, Vector3.down, out var hit, 30f, ~0, QueryTriggerInteraction.Ignore) && hit.point.y < p.y - .02f
                ? hit.point.y : p.y - 30f;

        // Solid, unlit-by-itself surfaces only: no glass, nothing glowing or see-through, not the snow and slush themselves.
        static bool Cappable(Material m)
        {
            if (!m) return false;
            string name = m.name;
            if (name.Contains("Snow") || name.Contains("Slush") || name.Contains("Ice") || name.Contains("Glass") || name.Contains("Water") ||
                name.Contains("Neon") || name.Contains("Glow") || name.Contains("Light") || name.Contains("Flame") || name.Contains("Steam")) return false;
            if (m.renderQueue >= 2450 || m.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT")) return false;
            if (m.IsKeywordEnabled("_EMISSION") && m.HasProperty("_EmissionColor") && m.GetColor("_EmissionColor").maxColorComponent > .05f) return false;
            return true;
        }
    }
}
#endif
