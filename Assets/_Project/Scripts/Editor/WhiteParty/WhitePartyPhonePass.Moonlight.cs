#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.WhiteParty
{
    // The moon is the only light that casts shadows (extra-light shadows are off) and it never turns. A static piece that lies
    // wholly in the moon shadow of other static casters adds nothing to the shadow map: every ray from a point it would shade
    // goes on through it into the caster that already shades that point. Such pieces up to 4 m across (furniture in closed
    // rooms, props on the shadow side of the street) stop casting. Tested against the casters' own triangles (temporary
    // mesh colliders on a spare layer, never saved), on the piece's own vertices and its centre, with the piece itself left
    // out; the pieces switched off are then left out of the blockers too and re-tested until nothing changes, so every one is
    // still shaded by something that casts. Moving, script-held, LOD-switched and see-through pieces neither block nor change.
    public static partial class WhitePartyPhonePass
    {
        const int BlockerLayer = 31, AsideLayer = 30;
        const float MinBlocker = 1f;   // a blocker this big at least one way (small trim hides too little to be worth cooking)
        const float MaxShaded = 4f;    // the biggest piece that may stop casting
        // Only blockers this close count: the phone's 24 m cascades don't keep far casters (a city block across the street
        // "shaded" the townhouse window frames, and with the frames off the moon lit the hall).
        const float BlockerReach = 15f, Margin = .35f;
        // ReceiptWorldPresenter hides the raid gate's fence pieces at runtime (found by this root's name, not a reference).
        const string PerimeterRoot = "05 Woodland buffer and security perimeter";

        static void MoonShadowedCasters(HashSet<GameObject> referenced)
        {
            var moon = Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Where(l => l.type == LightType.Directional && l.isActiveAndEnabled && l.shadows != LightShadows.None).OrderByDescending(l => l.intensity).FirstOrDefault();
            if (!moon) { report.Add("Moon shadows: no shadow-casting directional light, nothing done."); return; }
            var toMoon = -moon.transform.forward;
            var lodMembers = new HashSet<Renderer>();
            foreach (var g in Object.FindObjectsByType<LODGroup>(FindObjectsSortMode.None)) foreach (var lod in g.GetLODs()) foreach (var r in lod.renderers) if (r) lodMembers.Add(r);

            bool Still(MeshRenderer r, out Mesh mesh)
            {
                mesh = null;
                if (!r.enabled || !r.gameObject.activeInHierarchy || lodMembers.Contains(r) || r.transform.root.name == PerimeterRoot) return false;
                if (!r.TryGetComponent<MeshFilter>(out var f) || !(mesh = f.sharedMesh)) return false;
                if (GameObjectUtility.GetStaticEditorFlags(r.gameObject) == 0) return false;
                if (r.sharedMaterials.Length == 0 || r.sharedMaterials.Any(m => !m || OcclusionBakeRules.SeeThrough(m.renderQueue) || !m.GetShaderPassEnabled("ShadowCaster"))) return false;
                for (var t = r.transform; t; t = t.parent)
                    if (referenced.Contains(t.gameObject) || t.GetComponents<Component>().Any(c => c is MonoBehaviour || c is Animator || c is Animation || c is Rigidbody || c is ParticleSystem))
                        return false;
                return true;
            }

            var casters = new List<(MeshRenderer r, Mesh m)>();
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
                if ((r.shadowCastingMode == ShadowCastingMode.On || r.shadowCastingMode == ShadowCastingMode.TwoSided) && Still(r, out var m)) casters.Add((r, m));

            // Temporary blockers: each caster's mesh as a collider on the spare layer.
            var temp = new GameObject("Phone pass moon blockers (temporary)") { hideFlags = HideFlags.HideAndDontSave };
            var blockerOf = new Dictionary<MeshRenderer, GameObject>();
            try
            {
                foreach (var (r, m) in casters)
                {
                    var s = r.bounds.size;
                    if (Mathf.Max(s.x, Mathf.Max(s.y, s.z)) < MinBlocker) continue;
                    // Props on Mesh LODs thin out with distance: they never stand in for another piece's shadow.
                    if (AssetDatabase.GetAssetPath(m).StartsWith(Assets + "/MeshLods/", System.StringComparison.Ordinal)) continue;
                    var go = new GameObject("blocker") { layer = BlockerLayer, hideFlags = HideFlags.HideAndDontSave };
                    go.transform.SetParent(temp.transform, false);
                    go.transform.SetPositionAndRotation(r.transform.position, r.transform.rotation); go.transform.localScale = r.transform.lossyScale;
                    var mc = go.AddComponent<MeshCollider>(); mc.sharedMesh = m;
                    blockerOf[r] = go;
                }
                Physics.SyncTransforms();
                bool before = Physics.queriesHitBackfaces; Physics.queriesHitBackfaces = true;
                var mask = 1 << BlockerLayer;
                var samples = new Dictionary<MeshRenderer, Vector3[]>();
                // Each sample and four points round it across the moon's rays: a piece at the edge of a lit patch keeps casting.
                var side = Vector3.Cross(toMoon, Vector3.up).normalized; var up = Vector3.Cross(side, toMoon).normalized;
                var around = new[] { Vector3.zero, side * Margin, -side * Margin, up * Margin, -up * Margin };
                bool Shaded(MeshRenderer r, Mesh m)
                {
                    if (!samples.TryGetValue(r, out var pts)) samples[r] = pts = Samples(r, m);
                    blockerOf.TryGetValue(r, out var own);
                    int was = own ? own.layer : 0; if (own) own.layer = AsideLayer;
                    try
                    {
                        foreach (var p in pts)
                            foreach (var o in around)
                                if (!Physics.Raycast(p + o + toMoon * .02f, toMoon, BlockerReach, mask, QueryTriggerInteraction.Collide)) return false;
                        return true;
                    }
                    finally { if (own) own.layer = was; }
                }
                // Only pieces up to MaxShaded across may stop casting: the samples are points, and a roof or wall that slipped
                // between them would let the moon into a whole room (it did, into the townhouse hall). A missed spot on a prop
                // costs at most that prop's own shadow.
                bool Small(MeshRenderer r) { var s = r.bounds.size; return Mathf.Max(s.x, Mathf.Max(s.y, s.z)) <= MaxShaded; }
                var shaded = new HashSet<MeshRenderer>(casters.Where(c => Small(c.r) && Shaded(c.r, c.m)).Select(c => c.r));
                // Those switched off must not be what shades the others: take them out of the blockers and check again.
                for (int round = 0; round < 8; round++)
                {
                    foreach (var r in shaded) if (blockerOf.TryGetValue(r, out var go)) go.layer = AsideLayer;
                    Physics.SyncTransforms();
                    var lost = casters.Where(c => shaded.Contains(c.r) && !Shaded(c.r, c.m)).Select(c => c.r).ToList();
                    if (lost.Count == 0) break;
                    foreach (var r in lost) { shaded.Remove(r); if (blockerOf.TryGetValue(r, out var go)) go.layer = BlockerLayer; }
                }
                Physics.queriesHitBackfaces = before;
                long tris = 0;
                foreach (var r in shaded)
                {
                    ShadowOff(r);
                    var m = r.GetComponent<MeshFilter>().sharedMesh; for (int s = 0; s < m.subMeshCount; s++) tris += m.GetIndexCount(s) / 3;
                }
                var byRoot = shaded.GroupBy(r => r.transform.root.name).OrderByDescending(g => g.Count()).Select(g => $"{g.Key} {g.Count()}");
                report.Add($"Moon shadows: {shaded.Count} of {casters.Count} static casters lie wholly in other casters' moon shadow and no longer cast ({tris:N0} triangles; " +
                    $"{blockerOf.Count} blockers): " + string.Join(", ", byRoot));
            }
            finally { Object.DestroyImmediate(temp); }
        }

        // World points on the piece: about 34 of its vertices (every n-th, plus the extreme one each way), the middles of its
        // 24 biggest triangles (a long beam's middle can catch light its ends don't) and its centre.
        static Vector3[] Samples(MeshRenderer r, Mesh m)
        {
            var world = r.localToWorldMatrix; var verts = m.vertices;
            var pts = new List<Vector3> { r.bounds.center };
            if (verts.Length == 0) return pts.ToArray();
            var idx = m.triangles;
            var big = Enumerable.Range(0, idx.Length / 3)
                .Select(t => (t, area: Vector3.Cross(verts[idx[t * 3 + 1]] - verts[idx[t * 3]], verts[idx[t * 3 + 2]] - verts[idx[t * 3]]).sqrMagnitude))
                .OrderByDescending(x => x.area).Take(24);
            foreach (var (t, _) in big) pts.Add(world.MultiplyPoint3x4((verts[idx[t * 3]] + verts[idx[t * 3 + 1]] + verts[idx[t * 3 + 2]]) / 3f));
            int step = Mathf.Max(1, verts.Length / 34);
            for (int i = 0; i < verts.Length; i += step) pts.Add(world.MultiplyPoint3x4(verts[i]));
            var all = verts.Select(v => world.MultiplyPoint3x4(v)).ToArray();
            pts.Add(all.OrderBy(p => p.x).First()); pts.Add(all.OrderBy(p => p.x).Last());
            pts.Add(all.OrderBy(p => p.y).First()); pts.Add(all.OrderBy(p => p.y).Last());
            pts.Add(all.OrderBy(p => p.z).First()); pts.Add(all.OrderBy(p => p.z).Last());
            return pts.ToArray();
        }
    }
}
#endif
