#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.WhiteParty
{
    // 2026-10-29 model upgrade, round 3: city-block backs. DetailedSides dresses only faces turned towards the map centre;
    // the rest kept the old box with windows painted on a flat texture. Some of those are in plain view — from the
    // townhouse terrace and fire escape, the winter garden, the side alleys. Each undressed face is scored by rays from
    // the playable navmesh (standing eye height) to points over the face; faces past the threshold get the builder's
    // own pre-war facade (WhitePartyBuilder.BuildRearFacadesForOpenScene), and their painted quads are cut from a copy of
    // the merged "City facades" mesh (the builder's asset is untouched; a re-run starts again from it).
    public static partial class WhitePartyVisualPolish
    {
        public const int CityBackThreshold = 50;   // visible (viewer, point) pairs; see Recordings/ModelUpgrade_2026-10-29/WhiteParty/city_backs.txt
        const string CityMeshes = WhitePartyBuilder.AssetRoot + "/Generated/Meshes/WP_City_facades_";

        public readonly struct CityBackScore
        {
            public readonly WhitePartyBuilder.CityFace face; public readonly int score; public readonly Vector3 bestEye, nearEye;
            public CityBackScore(WhitePartyBuilder.CityFace face, int score, Vector3 bestEye, Vector3 nearEye)
            { this.face = face; this.score = score; this.bestEye = bestEye; this.nearEye = nearEye; }
        }

        /// <summary>How much of each undressed city face the play area sees (deterministic for a given scene and navmesh).</summary>
        public static List<CityBackScore> ScoreCityBacks()
        {
            Physics.SyncTransforms();
            var data = Resources.Load<NavMeshData>("Navigation/WhiteParty") ?? throw new InvalidOperationException("No White Party navigation.");
            var instance = NavMesh.AddNavMeshData(data);
            try
            {
                var tri = NavMesh.CalculateTriangulation();
                var eyes = new SortedDictionary<long, Vector3>();
                for (int i = 0; i + 2 < tri.indices.Length; i += 3)
                {
                    var c = (tri.vertices[tri.indices[i]] + tri.vertices[tri.indices[i + 1]] + tri.vertices[tri.indices[i + 2]]) / 3f;
                    // The play area only: inside the police gates (the navmesh also runs on beyond them and over the city
                    // roofs), above the subway (it sees no facades), at most the townhouse terrace's height.
                    if (c.y < -1f || c.y > 13f || Mathf.Abs(c.x) > 72.5f || Mathf.Abs(c.z) > 72.5f || WhitePartyBuilder.InsideCityBlock(c + Vector3.up * .5f)) continue;
                    long key = ((long)Mathf.FloorToInt(c.x / 3f) + 1000) * 4000000L + ((long)Mathf.FloorToInt(c.y / 2f) + 100) * 2000L + (Mathf.FloorToInt(c.z / 3f) + 1000);
                    if (!eyes.ContainsKey(key)) eyes[key] = c + Vector3.up * 1.6f;
                }
                var viewers = eyes.Values.ToArray();
                var result = new List<CityBackScore>();
                foreach (var face in WhitePartyBuilder.UndressedCityFaces())
                {
                    var n = face.Outward; int score = 0; var best = Vector3.zero; int bestCount = -1; var near = Vector3.zero; float nearest = float.MaxValue;
                    var points = new List<Vector3>();
                    for (float u = Mathf.Min(2f, face.len * .5f); u <= face.len - 1.9f || points.Count == 0; u += 4f)
                        foreach (float y in new[] { 2.5f, face.height * .5f, face.height - 3f }) points.Add(face.P(u, y, .35f));
                    foreach (var eye in viewers)
                    {
                        var mid = face.P(face.len * .5f, face.height * .5f, 0);
                        if (Vector3.Dot(eye - mid, n) < 1f || (new Vector2(eye.x - mid.x, eye.z - mid.z)).magnitude > 90f + face.len * .5f) continue;
                        int seen = 0;
                        foreach (var p in points)
                        {
                            var d = p - eye; float dist = d.magnitude;
                            if (!Physics.Raycast(eye, d / dist, dist - .05f, ~0, QueryTriggerInteraction.Ignore)) seen++;
                        }
                        score += seen; if (seen > bestCount) { bestCount = seen; best = eye; }
                        // The closest standing spot (10 m+ for framing) that sees at least half the face: the review camera.
                        float distance = Vector3.Distance(eye, mid);
                        if (seen * 2 >= points.Count && distance >= 10f && distance < nearest) { nearest = distance; near = eye; }
                    }
                    result.Add(new CityBackScore(face, score, best, nearest < float.MaxValue ? near : best));
                }
                return result;
            }
            finally { NavMesh.RemoveNavMeshData(instance); }
        }

        public static IEnumerable<WhitePartyBuilder.CityFace> ChosenCityBacks(List<CityBackScore> scores) => scores.Where(s => s.score >= CityBackThreshold).Select(s => s.face);
        public const string CityBacksGroup = "UP City block backs";
        public static Material CityLimestone => AssetDatabase.LoadAssetAtPath<Material>(WhitePartyBuilder.AssetRoot + "/Generated/Materials/WP_CityLimestoneAshlar.mat")
            ?? throw new InvalidOperationException("Missing WP_CityLimestoneAshlar");
        public static Mesh OriginalCityBody(int i) => AssetDatabase.LoadAssetAtPath<Mesh>(CityMeshes + i + ".asset");

        static void UpgradeCityBacks()
        {
            var scores = ScoreCityBacks();
            var chosen = ChosenCityBacks(scores).ToList();
            var group = new GameObject(CityBacksGroup).transform; group.SetParent(root, false);
            int built = WhitePartyBuilder.BuildRearFacadesForOpenScene(group, chosen.Select(f => (f.block, f.side)).ToList());
            foreach (var r in group.GetComponentsInChildren<MeshRenderer>())
                GameObjectUtility.SetStaticEditorFlags(r.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
            int cut = CutCityBodyFaces(chosen);
            // The limestone-faced blocks (every fourth, fronts and these backs) used the brownstone concrete too: Portland
            // ashlar instead, a little greyer than the townhouse's. Their walls are Mb(1.1) (1.1 m per UV unit).
            PortlandAshlar(CityLimestone, 1.1f, new Color(.86f, .84f, .8f));
            report.Add($"City-block backs: {built} visible undressed faces built as pre-war facades ({cut} painted quads cut from the city body copies); scores: " +
                string.Join(", ", scores.OrderByDescending(s => s.score).Take(12).Select(s => $"b{s.face.block}s{s.face.side}={s.score}")));
        }

        // The merged city bodies keep their painted quad on each chosen face, coplanar with the new wall's face: draw copies
        // without those quads (rebuilt from the builder's mesh asset every run).
        static int CutCityBodyFaces(List<WhitePartyBuilder.CityFace> faces)
        {
            var city = GameObject.Find("13 The city all round") ?? throw new InvalidOperationException("No city root.");
            int removed = 0;
            for (int i = 0; i < 3; i++)
            {
                var renderer = city.transform.Find("City facades " + i)?.GetComponent<MeshFilter>();
                var original = AssetDatabase.LoadAssetAtPath<Mesh>(CityMeshes + i + ".asset");
                if (!renderer || !original) throw new InvalidOperationException("City facades " + i + " not found.");
                var T = renderer.transform.localToWorldMatrix; var v = original.vertices; var t = original.triangles; var keep = new List<int>(t.Length);
                for (int k = 0; k < t.Length; k += 3)
                {
                    Vector3 a = T.MultiplyPoint3x4(v[t[k]]), b = T.MultiplyPoint3x4(v[t[k + 1]]), c = T.MultiplyPoint3x4(v[t[k + 2]]);
                    var normal = Vector3.Cross(b - a, c - a).normalized;
                    bool onFace = faces.Any(f =>
                    {
                        var n = f.Outward; if (Vector3.Dot(normal, n) < .9f) return false;
                        foreach (var p in new[] { a, b, c })
                        {
                            var q = p - f.origin; float u = Vector3.Dot(q, f.along);
                            if (Mathf.Abs(Vector3.Dot(q, n)) > .02f || u < -.02f || u > f.len + .02f || p.y > f.height + .02f) return false;
                        }
                        return true;
                    });
                    if (onFace) { removed++; continue; }
                    keep.Add(t[k]); keep.Add(t[k + 1]); keep.Add(t[k + 2]);
                }
                if (keep.Count == t.Length) { renderer.sharedMesh = original; continue; }
                var copy = Object.Instantiate(original); copy.name = original.name + " backs dressed"; copy.SetTriangles(keep, 0); copy.RecalculateBounds();
                var geometry = new PropMesh(); geometry.Append(copy, 0, Matrix4x4.identity); Object.DestroyImmediate(copy);
                // Saved through Emit's asset handling, then moved onto the city renderer (Emit's own object is discarded).
                Emit("UP_City_facades_" + i + "_backs", geometry, renderer.GetComponent<MeshRenderer>().sharedMaterial);
                var temp = root.Find("UP_City_facades_" + i + "_backs");
                renderer.sharedMesh = temp.GetComponent<MeshFilter>().sharedMesh; Object.DestroyImmediate(temp.gameObject);
            }
            return removed / 2;
        }
    }
}
#endif
