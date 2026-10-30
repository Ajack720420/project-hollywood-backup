#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;
using L = ProjectHollywood.Gameplay.WhitePartyLayout;

namespace ProjectHollywood.Editor.WhiteParty
{
    // 2026-10-29 model upgrade (UP_ meshes). The 2026-10-29 survey ranked these the weakest models still on the routes:
    //   - Brownstone garden stairs: seven solid iron boxes, each hanging a 0.25 m skirt, read as a black sawtooth
    //     against the snow. Now an open steel stair: channel stringers, checker-plate treads on angle cleats with
    //     packed snow, open risers and pipe handrails both sides, feet bedded in snow.
    //   - Brownstone back decks: one black 0.12 m slab. Now a framed deck: rim channels, plate, joists, knee braces
    //     to the wall, corner posts on base plates, and snow lying inside the rim.
    //   - Stoop steps: stacked flat boxes. Now brownstone treads with a bullnosed nosing over recessed risers and a
    //     moulded landing slab, in the stoop's own stone (tread tops unchanged, so the authored snow still sits on them).
    //   - The two arrival red carpets: flat 12 mm velvet blocks. Now a carpet runner with pile texture, rounded edges
    //     and brass-braid binding.
    // All of it is render-only under root 15; colliders, the stair ramps and the snow drifts are untouched.
    public static partial class WhitePartyVisualPolish
    {
        public const string UpgradeOutput = ModelUpgradeReview.Output + "/WhiteParty";
        // Mirrors WhitePartyBuilder.Stoop / BackDeck (risers, tread depth), which these replacements follow.
        const int StoopRisers = 7, BackRisers = 7; const float StoopTread = .3f;

        static void UpgradeBrownstoneBacks()
        {
            var steel = Mat("UP painted stair steel", new Color(.075f, .072f, .07f), .38f, .55f, null, Original("FireEscapeIron"));
            var plate = Mat("UP checker plate", new Color(.22f, .21f, .2f), .45f, .6f, null, Original("CorniceIron"));
            var snow = Original("Snow");
            int built = 0;
            foreach (var stair in Replace("Garden stair").Where(r => r.transform.parent && r.transform.parent.name == "Back deck").OrderBy(r => ScenePath(r.transform), StringComparer.Ordinal))
            {
                var deckRenderer = stair.transform.parent.Cast<Transform>().Select(t => t.GetComponent<MeshRenderer>()).FirstOrDefault(r => r && r.name == "Deck");
                if (!deckRenderer) throw new InvalidOperationException("Back deck without its deck: " + ScenePath(stair.transform));
                deckRenderer.enabled = false;
                var sb = stair.GetComponent<MeshFilter>().sharedMesh.bounds; var db = deckRenderer.GetComponent<MeshFilter>().sharedMesh.bounds;
                var M = stair.transform.localToWorldMatrix;
                if (deckRenderer.transform.localToWorldMatrix != M) throw new InvalidOperationException("Deck and stair frames differ.");
                var parts = new Dictionary<Material, PropMesh>();
                PropMesh P(Material m) => parts.TryGetValue(m, out var p) ? p : parts[m] = new PropMesh();

                // Stair, in the lot frame: it climbs towards -z from its foot (max z) to the deck edge (min z).
                float pf = db.max.y, cx = sb.center.x, w = sb.size.x, footZ = sb.max.z, topZ = sb.min.z;
                float r = pf - sb.max.y, footY = pf - BackRisers * r, t = (footZ - topZ) / (BackRisers - 1);
                var slope = new Vector3(0, pf - footY, topZ - footZ); var along = slope.normalized;
                var q = Quaternion.LookRotation(along, Vector3.Cross(along, Vector3.right) * -1f);
                foreach (int s in new[] { -1, 1 })
                {
                    float x = cx + s * (w * .5f + .035f);
                    // Channel stringer: web plus top and bottom flanges turned inwards.
                    var a = new Vector3(x, footY - .02f, footZ + .06f); var b = new Vector3(x, pf - .03f, topZ);
                    var mid = (a + b) * .5f + q * new Vector3(0, -.07f, 0); float len = (b - a).magnitude;
                    P(steel).SoftBox(mid, new Vector3(.012f, .2f, len), .004f, q);
                    foreach (int f in new[] { -1, 1 }) P(steel).SoftBox(mid + new Vector3(-s * .028f, 0, 0) + q * new Vector3(0, f * .094f, 0), new Vector3(.055f, .012f, len), .003f, q);
                    // Pipe handrail on three posts, 0.9 m over the nosing line, returning down at the foot.
                    float railX = cx + s * (w * .5f + .075f);
                    var posts = new List<Vector3>();
                    foreach (int i in new[] { 0, (BackRisers - 1) / 2, BackRisers - 2 })
                    {
                        var nose = new Vector3(railX, footY + (i + 1) * r, footZ - i * t - .06f);
                        P(steel).Rod(nose + Vector3.down * .03f, nose + Vector3.up * .9f, .019f, -1, 10); posts.Add(nose + Vector3.up * .9f);
                        P(steel).Ring(nose + Vector3.up * .02f, Vector3.up, .028f, .012f, 10, 4);
                    }
                    var topPost = new Vector3(railX, pf, topZ - .03f);
                    P(steel).Rod(topPost, topPost + Vector3.up * .9f, .019f, -1, 10);
                    var rail = new List<Vector3> { posts[0] + new Vector3(0, -.25f, .05f), posts[0] + new Vector3(0, -.02f, .015f) };
                    rail.AddRange(posts); rail.Add(topPost + Vector3.up * .9f);
                    P(steel).Tube(rail, Enumerable.Repeat(.021f, rail.Count).ToArray(), 10);
                    P(steel).Rod(posts[0] + Vector3.down * .45f, topPost + Vector3.up * .45f, .013f, -1, 8);
                }
                for (int i = 0; i < BackRisers - 1; i++)
                {
                    float top = footY + (i + 1) * r, zc = footZ - (i + .5f) * t;
                    P(plate).SoftBox(new Vector3(cx, top - .012f, zc), new Vector3(w + .02f, .024f, t + .03f), .006f);
                    P(steel).SoftBox(new Vector3(cx, top - .05f, zc + t * .5f - .01f), new Vector3(w, .05f, .012f), .003f);   // nosing angle
                    foreach (int s in new[] { -1, 1 }) P(steel).SoftBox(new Vector3(cx + s * (w * .5f - .03f), top - .055f, zc), new Vector3(.04f, .06f, t * .8f), .004f);   // cleats
                    // Packed snow: thicker towards the riser, kicked off the nosing by footsteps.
                    float k = .5f + .5f * Mathf.Sin(i * 2.3f + cx);
                    P(snow).SoftBox(new Vector3(cx + (k - .5f) * .12f, top + .016f, zc - .03f), new Vector3(w - .14f - k * .1f, .036f, t - .07f), .016f);
                }
                // Stringer feet bedded in a low drift.
                foreach (int s in new[] { -1, 1 })
                    P(snow).Drift(new Vector3(cx + s * (w * .5f + .05f), footY, footZ + .08f), new Vector3(.16f, .045f, .2f), built * 7 + 3 + s, 5, 12);

                // Deck, x0..x1 by z0 (wall)..z1, top at pf.
                float x0 = db.min.x, x1 = db.max.x, z0 = db.min.z, z1 = db.max.z;
                P(plate).SoftBox(new Vector3((x0 + x1) * .5f, pf - .012f, (z0 + z1) * .5f), new Vector3(x1 - x0 - .06f, .024f, z1 - z0 - .03f), .005f);
                P(steel).SoftBox(new Vector3((x0 + x1) * .5f, pf - .09f, z1 - .03f), new Vector3(x1 - x0, .18f, .06f), .008f);
                foreach (float x in new[] { x0 + .03f, x1 - .03f })
                    P(steel).SoftBox(new Vector3(x, pf - .09f, (z0 + z1) * .5f), new Vector3(.06f, .18f, z1 - z0), .008f);
                for (int j = 1; j <= 3; j++)
                    P(steel).SoftBox(new Vector3(x0 + (x1 - x0) * j / 4f, pf - .085f, (z0 + z1) * .5f), new Vector3(.045f, .14f, z1 - z0 - .08f), .004f);
                foreach (float x in new[] { x0 + .1f, x1 - .1f })
                {
                    P(steel).Rod(new Vector3(x, pf - .95f, z0 + .02f), new Vector3(x, pf - .16f, z1 - .12f), .022f, -1, 8);   // knee brace
                    P(steel).SoftBox(new Vector3(x, pf - .95f, z0 + .02f), new Vector3(.14f, .2f, .015f), .003f);   // wall plate
                    var foot = new Vector3(x, footY, z1 - .07f);
                    P(steel).Rod(foot, new Vector3(x, pf - .17f, z1 - .07f), .04f, -1, 12);
                    P(steel).SoftBox(foot + Vector3.up * .006f, new Vector3(.18f, .012f, .18f), .003f);
                    P(snow).Drift(foot + new Vector3(0, -.005f, .02f), new Vector3(.15f, .035f, .13f), built * 11 + (int)(x * 10), 5, 12);
                }
                P(snow).SoftBox(new Vector3((x0 + x1) * .5f, pf + .02f, (z0 + z1) * .5f + .02f), new Vector3(x1 - x0 - .2f, .044f, z1 - z0 - .16f), .02f);

                string key = "UP_Brownstone_back_" + built;
                foreach (var kv in parts)
                {
                    var local = kv.Value.ToMesh("local"); var world = new PropMesh(); world.Append(local, 0, M); Object.DestroyImmediate(local);
                    Emit(key + "_" + kv.Key.name.Replace(' ', '_'), world, kv.Key, kv.Key != snow);
                }
                built++;
            }
            if (built == 0) throw new InvalidOperationException("No brownstone garden stairs found.");
            report.Add($"Brownstone backs: {built} garden stairs and decks rebuilt as open steel stairs and framed decks.");
        }

        static void UpgradeStoopSteps()
        {
            int built = 0;
            // Not Replace("Steps"): other flights share the name; only the brownstone stoops' are rebuilt here.
            foreach (var steps in sources.Where(r => r.name == "Steps" && r.transform.parent && r.transform.parent.name == "Stoop").OrderBy(r => ScenePath(r.transform), StringComparer.Ordinal))
            {
                steps.enabled = false;
                var b = steps.GetComponent<MeshFilter>().sharedMesh.bounds; var M = steps.transform.localToWorldMatrix;
                float pf = b.max.y, x = b.center.x, w = b.size.x, footZ = b.min.z, run = (StoopRisers - 1) * StoopTread;
                float landing = b.max.z - footZ - run, r = (pf - L.SidewalkTop) / StoopRisers;
                if (landing < .5f || landing > 2f) throw new InvalidOperationException("Unexpected stoop proportions: " + ScenePath(steps.transform));
                var stone = new PropMesh(); var snowed = new PropMesh();
                for (int i = 0; i < StoopRisers - 1; i++)
                {
                    float top = L.SidewalkTop + (i + 1) * r, front = footZ + i * StoopTread;
                    // Shovelled down the middle: snow left against both cheeks and in the riser corner.
                    foreach (int s in new[] { -1, 1 })
                        snowed.SoftBox(new Vector3(x + s * (w * .5f - .14f), top + .014f, front + StoopTread * .5f + .02f), new Vector3(.26f + .04f * Mathf.Sin(i * 1.7f + s), .03f, StoopTread - .04f), .014f);
                    // Riser body set 35 mm back; the tread slab above it carries a rounded nosing.
                    stone.SoftBox(new Vector3(x, (L.SidewalkTop - .04f + top - .05f) * .5f, (front + .035f + b.max.z - landing + .05f) * .5f),
                        new Vector3(w - .03f, top - .05f - L.SidewalkTop + .04f, b.max.z - landing + .05f - front - .035f), .008f);
                    stone.SoftBox(new Vector3(x, top - .032f, front + StoopTread * .5f), new Vector3(w, .064f, StoopTread + .03f), .026f);
                }
                float landingFront = b.max.z - landing;
                stone.SoftBox(new Vector3(x, (L.SidewalkTop - .04f + pf - .06f) * .5f, (landingFront + .035f + b.max.z) * .5f), new Vector3(w - .03f, pf - .06f - L.SidewalkTop + .04f, landing - .035f), .008f);
                stone.SoftBox(new Vector3(x, pf - .036f, (landingFront + b.max.z) * .5f), new Vector3(w, .072f, landing), .028f);
                // A moulded fillet under the landing nosing.
                stone.SoftBox(new Vector3(x, pf - .09f, landingFront + .045f), new Vector3(w - .05f, .04f, .03f), .012f);
                var local = stone.ToMesh("local"); var world = new PropMesh(); world.Append(local, 0, M); Object.DestroyImmediate(local);
                Emit("UP_Stoop_steps_" + built, world, steps.sharedMaterial);
                local = snowed.ToMesh("local"); world = new PropMesh(); world.Append(local, 0, M); Object.DestroyImmediate(local);
                Emit("UP_Stoop_snow_" + built, world, Original("Snow"), false);
                built++;
            }
            if (built == 0) throw new InvalidOperationException("No brownstone stoops found.");
            report.Add($"Stoops: {built} stacked-box flights rebuilt with bullnosed treads over recessed risers.");
        }

        static void UpgradeRedCarpets()
        {
            var pile = Mat("UP red carpet pile", new Color(.52f, .035f, .05f), .08f, 0, null, Original("CarpetWhite"));
            var braid = Original("Brass");
            int built = 0;
            foreach (var carpet in Replace("Red carpet", "Red carpet (sidewalk)").OrderBy(r => ScenePath(r.transform), StringComparer.Ordinal))
            {
                var b = WorldBounds(carpet); bool alongZ = b.size.z >= b.size.x;
                var dir = alongZ ? Vector3.forward : Vector3.right; var side = alongZ ? Vector3.right : Vector3.forward;
                float length = alongZ ? b.size.z : b.size.x, width = alongZ ? b.size.x : b.size.z, y = b.max.y;
                var cloth = new PropMesh(); var trim = new PropMesh();
                var c = new Vector3(b.center.x, y - .007f, b.center.z);
                cloth.SoftBox(c, alongZ ? new Vector3(width - .03f, .014f, length - .03f) : new Vector3(length - .03f, .014f, width - .03f), .006f);
                foreach (int s in new[] { -1, 1 })
                {
                    trim.Rod(c + side * s * (width * .5f - .012f) - dir * (length * .5f - .01f) + Vector3.up * .002f,
                        c + side * s * (width * .5f - .012f) + dir * (length * .5f - .01f) + Vector3.up * .002f, .009f, -1, 8);
                    trim.Rod(c + dir * s * (length * .5f - .012f) - side * (width * .5f - .01f) + Vector3.up * .002f,
                        c + dir * s * (length * .5f - .012f) + side * (width * .5f - .01f) + Vector3.up * .002f, .009f, -1, 8);
                }
                Emit("UP_Red_carpet_" + built, cloth, pile, false);
                Emit("UP_Red_carpet_binding_" + built, trim, braid, false);
                built++;
            }
            if (built != 2) throw new InvalidOperationException("Expected the two red carpets, found " + built);
            report.Add("Red carpets: 2 runners with pile texture and brass-braid binding.");
        }

        // World AABB from the mesh (a disabled renderer's bounds are not reliable).
        static Bounds WorldBounds(MeshRenderer r)
        {
            var b = r.GetComponent<MeshFilter>().sharedMesh.bounds; var T = r.transform.localToWorldMatrix;
            var world = new Bounds(T.MultiplyPoint3x4(b.center), Vector3.zero);
            for (int i = 0; i < 8; i++) world.Encapsulate(T.MultiplyPoint3x4(b.center + Vector3.Scale(b.extents, new Vector3((i & 1) * 2 - 1, (i >> 1 & 1) * 2 - 1, (i >> 2 & 1) * 2 - 1))));
            return world;
        }

        [MenuItem("ProjectHollywood/White Party/Improve brownstone stairs, stoops and carpets and verify")]
        public static void ApplyUpgradeAndVerify()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Directory.CreateDirectory(UpgradeOutput);
            var scene = EditorSceneManager.OpenScene(WhitePartyBuilder.ScenePath, OpenSceneMode.Single);
            if (!File.Exists(UpgradeOutput + "/WhiteParty.before.unity")) File.Copy(WhitePartyBuilder.ScenePath, UpgradeOutput + "/WhiteParty.before.unity");
            if (!Directory.Exists(UpgradeOutput + "/before_inspection")) CaptureUpgrade("before");
            string signature = WhitePartyBuildingPolish.GameplaySignature(); long before = VisibleTriangles();
            int lights = Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Length;
            ApplyToOpenScene(); long first = VisibleTriangles(); int count = root.GetComponentsInChildren<MeshRenderer>().Length;
            ApplyToOpenScene();
            if (first != VisibleTriangles() || count != root.GetComponentsInChildren<MeshRenderer>().Length)
                throw new InvalidOperationException("Upgrade geometry accumulates on reapplication.");
            WhitePartyBuilder.RebuildSnowCapsForOpenScene();
            first = VisibleTriangles(); WhitePartyBuilder.RebuildSnowCapsForOpenScene();
            if (first != VisibleTriangles()) throw new InvalidOperationException("Snow refresh changes on reapplication.");
            if (lights != Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Length) throw new InvalidOperationException("Upgrade pass added lights.");
            if (signature != WhitePartyBuildingPolish.GameplaySignature()) throw new InvalidOperationException("Upgrade pass changed gameplay/collision identity.");
            report.Add($"PASS stable repeated application and snow refresh. Scene triangles {before:N0} -> {VisibleTriangles():N0} ({VisibleTriangles() - before:+#,0;-#,0;0}); {lights} lights.");
            AssetDatabase.SaveAssets(); EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
            int failures = WhitePartyValidation.Run();
            File.Copy(WhitePartyBuilder.Output + "/validation.txt", UpgradeOutput + "/validation.txt", true);
            if (failures > 0) throw new InvalidOperationException("Level validation failures: " + failures);
            OcclusionCullingBake.BakeWhiteParty();
            EditorSceneManager.OpenScene(WhitePartyBuilder.ScenePath, OpenSceneMode.Single);
            if (signature != WhitePartyBuildingPolish.GameplaySignature()) throw new InvalidOperationException("Saved scene changed gameplay/collision identity.");
            foreach (string name in new[] { "Garden stair", "Deck", "Red carpet", "Red carpet (sidewalk)" })
                if (Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None).Any(r => r.name == name && r.enabled && (name != "Deck" || r.transform.parent.name == "Back deck")))
                    throw new InvalidOperationException("Unreplaced placeholder: " + name);
            CaptureUpgrade("after");
            report.Add("PASS collision, serialized gameplay, checkpoint and network identity preserved: " + signature);
            report.Add("PASS saved-scene traversal/assets validation (0 failures) and occlusion bake.");
            File.WriteAllLines(UpgradeOutput + "/report.txt", report); Debug.Log("[WhitePartyUpgrade] Complete. " + string.Join(" | ", report));
        }

        [MenuItem("ProjectHollywood/White Party/Capture brownstone stair, stoop and carpet views")]
        public static void CaptureSavedUpgrade()
        { EditorSceneManager.OpenScene(WhitePartyBuilder.ScenePath, OpenSceneMode.Single); CaptureUpgrade(Environment.GetEnvironmentVariable("MU_LABEL") is { Length: > 0 } l ? l : "after"); }

        static void CaptureUpgrade(string label)
        {
            var shots = new List<(string, Vector3, Vector3)>(); int n = 0;
            var all = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None);
            foreach (var (stair, k) in all.Where(r => r.name == "Garden stair").OrderBy(r => ScenePath(r.transform), StringComparer.Ordinal).Select((r, k) => (r, k)).Where(p => p.k % 2 == 0))
            {
                var b = stair.GetComponent<MeshFilter>().sharedMesh.bounds; var T = stair.transform;
                Vector3 At(float x, float y, float z) => T.TransformPoint(b.center + new Vector3(x, y, z));
                shots.Add(($"{++n:00}_garden_stair_{k}", ModelUpgradeReview.ClearEye(At(0, .1f, -.3f), 1.2f, At(2.3f, .9f, 2.6f), At(-2.3f, .9f, 2.6f), At(0, 1.2f, 3.2f), At(2.6f, .6f, .5f)), At(0, .1f, -.3f)));
                if (k == 0)
                {
                    shots.Add(($"{++n:00}_garden_stair_side", T.TransformPoint(b.center + new Vector3(-2.6f, .5f, .3f)), T.TransformPoint(b.center + new Vector3(0, .2f, -.2f))));
                    shots.Add(($"{++n:00}_back_deck", T.TransformPoint(b.center + new Vector3(1.6f, 1.6f, 3.4f)), T.TransformPoint(b.center + new Vector3(0, .9f, -1.6f))));
                }
            }
            foreach (var (steps, k) in all.Where(r => r.name == "Steps" && r.transform.parent && r.transform.parent.name == "Stoop").OrderBy(r => ScenePath(r.transform), StringComparer.Ordinal).Select((r, k) => (r, k)).Where(p => p.k % 2 == 0))
            {
                var b = steps.GetComponent<MeshFilter>().sharedMesh.bounds; var T = steps.transform;
                var at = T.TransformPoint(new Vector3(b.center.x, .55f, b.min.z + 1f));
                shots.Add(($"{++n:00}_stoop_{k}", ModelUpgradeReview.ClearEye(at, 1.2f, T.TransformPoint(new Vector3(b.center.x + 1.9f, 1.55f, b.min.z - 2.4f)),
                    T.TransformPoint(new Vector3(b.center.x - 1.9f, 1.55f, b.min.z - 2.4f)), T.TransformPoint(new Vector3(b.center.x, 1.7f, b.min.z - 3f))), at));
                if (k == 0) shots.Add(($"{++n:00}_stoop_close", T.TransformPoint(new Vector3(b.center.x - .5f, 1.05f, b.min.z - .9f)), T.TransformPoint(new Vector3(b.center.x, .35f, b.min.z + .6f))));
            }
            foreach (var carpet in all.Where(r => r.name == "Red carpet" || r.name == "Red carpet (sidewalk)").OrderBy(r => r.name, StringComparer.Ordinal))
            {
                var b = carpet.GetComponent<MeshFilter>().sharedMesh.bounds; var c = carpet.transform.TransformPoint(b.center);
                shots.Add(($"{++n:00}_red_carpet", c + new Vector3(1.4f, 1.2f, -1.8f), c + new Vector3(0, 0, .6f)));
            }
            ModelUpgradeReview.Shoot("WhiteParty", label, shots, 2.5f);
        }
    }
}
#endif
