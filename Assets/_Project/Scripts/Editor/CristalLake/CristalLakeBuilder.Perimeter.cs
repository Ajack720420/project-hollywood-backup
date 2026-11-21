#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using ProjectHollywood.Editor.FreakwoodHills;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using L = ProjectHollywood.Gameplay.CristalLakeLayout;
using Box = System.ValueTuple<UnityEngine.Vector3, UnityEngine.Vector3, UnityEngine.Quaternion>;

namespace ProjectHollywood.Editor.CristalLake
{
    // The camp fence: rusted chain-link on steel posts with barbed wire along the top, round the whole site, broken only at the
    // four locked gates (the raid gates: ReceiptWorldPresenter pairs the "Locked gate frame" posts 9 m apart, and splits the
    // "Solid continuous boundary" box centred on the gate it opens). And the party's crowd, all adults in white.
    public static partial class CristalLakeBuilder
    {
        static void Perimeter()
        {
            var root = Group(perimeter, "Camp fence and gates");
            float F = L.Fence;
            var sides = new[] { (new Vector3(-F, 0, -F), new Vector3(F, 0, -F)), (new Vector3(F, 0, -F), new Vector3(F, 0, F)), (new Vector3(F, 0, F), new Vector3(-F, 0, F)), (new Vector3(-F, 0, F), new Vector3(-F, 0, -F)) };
            var set = new GeoSet(3f);
            const float height = 3.1f;
            for (int s = 0; s < 4; s++)
            {
                var (a, b) = sides[s];
                var dir = (b - a).normalized; float length = (b - a).magnitude;
                var inward = Vector3.Cross(dir, Vector3.up);
                var gate = L.Gates.First(gg => Mathf.Abs(Vector3.Dot(gg - a, inward)) < 1f);
                float gu = Vector3.Dot(gate - a, dir);
                void Boundary(float u0, float u1)
                {
                    var c = a + dir * ((u0 + u1) * .5f) + Vector3.up * 3.4f;
                    var go = new GameObject("Solid continuous boundary"); go.transform.SetParent(root, false);
                    go.transform.SetPositionAndRotation(c, Quaternion.LookRotation(inward));
                    go.AddComponent<BoxCollider>().size = new Vector3(u1 - u0 + .8f, 8f, 1.2f);
                }
                Boundary(gu - 20f, gu + 20f);
                Boundary(-1f, gu - 20f); Boundary(gu + 20f, length + 1f);
                // Posts every 3 m with the chain-link between, three strands of barbed wire on arms leaning out.
                float g0 = gu - 5.2f, g1 = gu + 5.2f;
                foreach (var (r0, r1) in new[] { (0f, g0), (g1, length) })
                {
                    int spans = Mathf.Max(1, Mathf.RoundToInt((r1 - r0) / 3f));
                    for (int i = 0; i <= spans; i++)
                    {
                        float u = Mathf.Lerp(r0, r1, i / (float)spans);
                        var p = a + dir * u; var foot = new Vector3(p.x, Height(p.x, p.z) - .3f, p.z);
                        set[steel].RCylinder(foot, .045f, height + .35f, 6);
                        Tube(set[steel], foot + Vector3.up * (height + .3f), foot + Vector3.up * (height + .75f) - inward * .4f, .025f, 4, false);
                        if (i == spans) continue;
                        float un = Mathf.Lerp(r0, r1, (i + 1) / (float)spans);
                        var q = a + dir * un; var qf = new Vector3(q.x, Height(q.x, q.z) - .3f, q.z);
                        float bottom = Mathf.Min(foot.y, qf.y) + .2f;
                        var p0 = new Vector3(p.x, bottom, p.z); var p1 = new Vector3(q.x, bottom, q.z);
                        set[chainLink].Quad(p0, p1, p1 + Vector3.up * (height + .3f - (bottom - foot.y)), p0 + Vector3.up * (height + .3f - (bottom - foot.y)), inward);
                        Tube(set[steel], foot + Vector3.up * (height + .3f), qf + Vector3.up * (height + .3f), .02f, 4, false);
                        for (int w = 0; w < 3; w++)
                        {
                            var off = Vector3.up * (height + .4f + w * .14f) - inward * (.1f + w * .12f);
                            Tube(set[rust], foot + off, qf + off, .008f, 3, false);
                        }
                    }
                }
                // Signs on the fence now and then.
                for (float u = 22f; u < length - 10f; u += 41f)
                {
                    if (Mathf.Abs(u - gu) < 12f) continue;
                    var p = a + dir * u; p.y = Height(p.x, p.z) + 1.6f;
                    var r = Quaternion.LookRotation(-inward);
                    set[cream].RBox(p + inward * .04f, new Vector3(1.1f, .7f, .02f), r);
                    SignText(root, ((int)u / 41) % 2 == 0 ? "PRIVATE PROPERTY\nNO TRESPASSING" : "SMILE\nYOU'RE ON\nMAKING THE BRAND", p + inward * .06f, r.eulerAngles.y + 180f, .025f, new Color(.6f, .08f, .06f));
                }
            }
            Emit(set, root, "Camp fence");
            foreach (var gate in L.Gates) CampGate(root, gate);
            // Outside the gates the roads go on into the fog (render only, beyond the boundary).
            var outside = new GeoSet(4f);
            var dirt = Mat("RoadBeyond", new Color(.18f, .15f, .12f), .1f);
            foreach (var gate in L.Gates)
            {
                var o = gate.normalized; o.y = 0; var side = Vector3.Cross(Vector3.up, o) * 2.6f;
                var a = gate + o * 1f; var b = gate + o * 60f;
                a.y = Height(a.x, a.z) + .04f; b.y = 1.6f;
                outside[dirt].Quad(a - side, a + side, b + side, b - side, Vector3.up);
            }
            Emit(outside, root, "Roads beyond the gates", ShadowCastingMode.Off);
        }

        // The gate: two square timber posts (the "Locked gate frame" pair the raid finds), a crossbar, two chain-link leaves on
        // steel frames chained shut with a padlock, a sign. The leaves are their own small renderers so the raid can hide them.
        static void CampGate(Transform root, Vector3 gate)
        {
            var g = Group(root, "Camp gate " + gate);
            var inward = -gate; inward.y = 0; inward.Normalize();
            var along = Vector3.Cross(Vector3.up, inward);
            var rot = Quaternion.LookRotation(inward);
            var set = new GeoSet(1.2f); var boxes = new List<Box>();
            foreach (int s in new[] { -1, 1 })
            {
                var foot = gate + along * (s * 4.5f); foot.y = Height(foot.x, foot.z) - .3f;
                var frame = new GameObject("Locked gate frame").transform; frame.SetParent(g, false); frame.position = foot;
                set[bark].RCylinder(foot, .2f, 4.2f, 14);   // barked pine (was stretched end grain)
                set[fieldStone].Bevel(foot + Vector3.up * .6f, new Vector3(.55f, 1.2f, .55f), rot, .05f);
                boxes.Add((foot + Vector3.up * .6f, new Vector3(.55f, 1.2f, .55f), rot));
                set[iron].RBox(foot + Vector3.up * 4.25f, new Vector3(.42f, .1f, .42f), rot);
                boxes.Add((foot + Vector3.up * 2.1f, new Vector3(.4f, 4.2f, .4f), rot));
            }
            Tube(set[logBark], gate + Vector3.up * 4f - along * 4.9f, gate + Vector3.up * 4f + along * 4.9f, .17f, 12, false);
            foreach (int e in new[] { -1, 1 }) EndGrain(set, gate + Vector3.up * 4f + along * (e * 4.9f), .17f, 12, along * e);
            set[signBoard].RBox(gate + Vector3.up * 3.45f + inward * .05f, new Vector3(4.6f, .58f, .06f), rot);
            foreach (int sy in new[] { -1, 1 }) set[brass].RBox(gate + Vector3.up * (3.45f + sy * .28f) + inward * .055f, new Vector3(4.64f, .03f, .075f), rot);
            foreach (int sx in new[] { -1, 1 }) set[iron].RBox(gate + Vector3.up * 3.86f + along * (sx * 1.35f) + inward * .04f, new Vector3(.05f, .28f, .05f), rot);
            SignText(g, "CRISTAL LAKE  ·  PRIVATE", gate + Vector3.up * 3.45f + inward * .1f, rot.eulerAngles.y + 180f, .037f, new Color(.9f, .82f, .6f));
            Emit(set, g, "Camp gate posts");
            Colliders(g, "Camp gate", boxes);
            var leaves = new GeoSet(1f);
            foreach (int s in new[] { -1, 1 })
            {
                var hinge = gate + along * (s * 4.25f);
                Vector3 P(float u, float y) => hinge - along * (s * u) + Vector3.up * (Height(hinge.x, hinge.z) - .1f + y);
                float w = 4.2f;
                Tube(leaves[steel], P(0, .1f), P(w, .1f), .035f, 5); Tube(leaves[steel], P(0, 2.4f), P(w, 2.4f), .035f, 5);
                Tube(leaves[steel], P(.03f, .1f), P(.03f, 2.4f), .035f, 5); Tube(leaves[steel], P(w, .1f), P(w, 2.4f), .035f, 5);
                Tube(leaves[steel], P(0, .1f), P(w, 2.4f), .025f, 4);
                leaves[chainLink].Quad(P(0, .1f), P(w, .1f), P(w, 2.4f), P(0, 2.4f), inward);
            }
            for (int i = 0; i < 6; i++) leaves[steel].RBox(gate + Vector3.up * (1.2f + i * .06f) + inward * (i % 2 == 0 ? .04f : -.04f), new Vector3(.06f, .05f, .1f), rot);
            leaves[brass].Bevel(gate + Vector3.up * 1.05f + inward * .08f, new Vector3(.12f, .16f, .05f), rot, .02f);
            Emit(leaves, g, "Camp gate leaves");
        }

        // ---------------------------------------------------------------- the crowd

        static void Crowd(bool repairExisting = false)
        {
            const string crowdName = "14 Ambient crowd (local presentation, no collision)";
            var root = repairExisting ? GameObject.Find(crowdName).transform : new GameObject(crowdName).transform;
            var talk = new[] { NpcActivity.Talk, NpcActivity.Idle };
            var chat = new[] { NpcActivity.Talk, NpcActivity.Phone, NpcActivity.Idle };
            var call = new[] { NpcActivity.Phone, NpcActivity.Idle, NpcActivity.Phone };
            var dance = new[] { NpcActivity.Dance };
            void N(string name, string export, NpcActivity[] acts, float x, float y, float z, float yaw, int seed, bool spare = false)
            {
                var want = new Vector3(x, y, z);
                if (!repairExisting) { AddNpc(root, name, export, acts, want, yaw, seed, spare); return; }
                var existing = root.Find(name);
                if (!existing) throw new System.InvalidOperationException("Missing existing crowd member " + name);
                var spot = CrowdSpot(want, existing);
                if (spot == null) throw new System.InvalidOperationException("No supported crowd floor for " + name);
                existing.position = spot.Value;
            }
            // Under the marquee: dancers facing the DJ, a guest at the champagne tower, two on the lounge sofas' side.
            N("Imani - marquee dancer", "Imani_ClubDancer_LODGroup", dance, -1.6f, 0f, 58.4f, 0f, 91);
            N("Lucia - marquee dancer", "Lucia_ClubDancer_V2", dance, .6f, 0f, 58.1f, 0f, 92);
            N("Sora - marquee dancer", "Sora_ClubDancer_V2", dance, 2.6f, 0f, 58.6f, 0f, 93);
            N("Madison - marquee dancer", "Madison_ClubDancer_V1", dance, -3.2f, 0f, 57.2f, 10f, 94, true);
            N("Jordan - champagne tower", "Malik_Shopper_LODGroup", chat, -19.4f, 0f, 59.6f, 250f, 53);
            N("Kaliyah - champagne tower", "Imani_Shopper", chat, -22.6f, 0f, 59.8f, 110f, 67, true);
            N("Aubree - lawn", "Aubs", chat, 12f, 0f, 53.5f, 270f, 29);
            N("Jalen - lawn", "Jalen", chat, 10.6f, 0f, 53.5f, 90f, 31);
            // The lodge porch, the production village's crew, the green's fire pit, the dock.
            N("Security - lodge porch", "Malik_RetailStaff_LODGroup", talk, 6f, L.LodgeFloor, 67.2f, 180f, 41, true);
            N("Producer - video village", "Nadia_RetailStaff", call, 37.4f, 0f, 76.2f, 180f, 71);
            N("Camera op - trailers", "Malik_RetailStaff_LODGroup", talk, 29f, 0f, 71.6f, 220f, 44, true);
            N("Writer - fire pit", "Nadia_FastFoodStaff", chat, 74.2f, 0f, 2.6f, 120f, 12);
            N("Writer 2 - fire pit", "Malik_Shopper_LODGroup", chat, 78.2f, 0f, 2.4f, 240f, 13, true);
            N("Couple A - dock", "Lucia_ClubDancer_V2", chat, -3.8f, L.DockY, -24.6f, 90f, 33, true);
            N("Couple B - dock", "Malik_Shopper_LODGroup", chat, -2.5f, L.DockY, -24.6f, 270f, 34, true);
            N("Guest - yacht aft deck", "Madison_ClubDancer_V1", call, L.OnYacht(-12.5f, L.YachtDeck, 0f).x, L.YachtDeck, L.OnYacht(-12.5f, L.YachtDeck, 0f).z, 90f, 63, true);
            log.Add($"crowd {root.childCount} ambient characters");
        }

        static void AddNpc(Transform parent, string name, string export, NpcActivity[] acts, Vector3 want, float yaw, int seed, bool phoneOptional = false)
        {
            var spot = CrowdSpot(want);
            if (spot == null) { log.Add("WARN no crowd spot near " + want + " for " + name); return; }
            string visualPath, pack;
            if (export == "Aubs" || export == "Jalen") { visualPath = CC4Survivors.RigPath(export); pack = CC4Survivors.PackName(export); }
            else { visualPath = NpcCastIntegration.VisualPath(export); pack = NpcCastIntegration.PackName(export); }
            var visual = AssetDatabase.LoadAssetAtPath<GameObject>(visualPath);
            if (!visual) { log.Add("WARN missing NPC visual " + visualPath); return; }
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(spot.Value, Quaternion.Euler(0, yaw, 0));
            var npc = go.AddComponent<AmbientNpc>();
            npc.visualPrefab = visual; npc.motionPack = pack; npc.preserveMaterials = true; npc.activities = acts;
            npc.seed = seed; npc.segmentSeconds = 8f + seed % 5; npc.phoneOptional = phoneOptional;
        }

        static Vector3? CrowdSpot(Vector3 want, Transform ignore = null)
        {
            Physics.SyncTransforms();
            var avoid = new List<Vector3>(reservedDoors);
            avoid.AddRange(guestSpawns); avoid.AddRange(hunterSpawns.Select(h => h.at));
            avoid.AddRange(Object.FindObjectsByType<HidingSpotInteractable>(FindObjectsSortMode.None).Select(h => h.transform.position));
            var neighbours = Object.FindObjectsByType<AmbientNpc>(FindObjectsSortMode.None).Where(n => n.transform != ignore).Select(n => n.transform.position).ToArray();
            for (float r = 0f; r <= 3.01f; r += .25f)
                for (int i = 0; i < (r == 0f ? 1 : 16); i++)
                {
                    var c = want + Quaternion.Euler(0, i * 22.5f, 0) * Vector3.forward * r;
                    // Cast close to the authored floor. A bench/table top is not a standing floor, even when its top
                    // leaves a clear capsule above it. Terrain anchors follow the terrain, raised decks keep their level.
                    float floor = Mathf.Abs(want.y) < .001f ? Height(c.x, c.z) : want.y;
                    c.y = floor;
                    if (!CrowdFloor(c, out var feet) || !GameplayPhysics.CanOccupy(feet, 1.8f, .45f, null)) continue;
                    if (avoid.Any(a => new Vector2(a.x - feet.x, a.z - feet.z).sqrMagnitude < 4f)) continue;
                    if (neighbours.Any(a => new Vector2(a.x - feet.x, a.z - feet.z).sqrMagnitude < .9f * .9f)) continue;
                    return feet;
                }
            return null;
        }

        static bool CrowdFloor(Vector3 expected, out Vector3 feet)
        {
            feet = default;
            if (!Physics.Raycast(expected + Vector3.up * .25f, Vector3.down, out var hit, .5f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || hit.normal.y < .8f || Mathf.Abs(hit.point.y - expected.y) > .12f) return false;
            // Require support under both sides of the stance, not just one point on a prop or a dock edge.
            foreach (var offset in new[] { Vector3.left, Vector3.right, Vector3.forward, Vector3.back })
                if (!Physics.Raycast(hit.point + offset * .27f + Vector3.up * .16f, Vector3.down, out var side, .28f,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || side.normal.y < .8f || Mathf.Abs(side.point.y - hit.point.y) > .1f) return false;
            feet = hit.point + Vector3.up * .01f;
            return true;
        }
    }
}
#endif
