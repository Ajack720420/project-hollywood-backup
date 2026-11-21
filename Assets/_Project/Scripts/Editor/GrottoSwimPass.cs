#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ProjectHollywood.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor
{
    // 2026-10-23: the estate grotto and a swimmable pool, as an in-place pass on the live DetroitNeighborhood scene
    // (the exterior generator can no longer re-run: the scene has moved on since its backup).
    //
    // Grotto: the 23 stacked, mirrored ovoid boulders read as a pile of pebbles. They are switched off (kept, inactive)
    // and replaced by ONE sculpted rock formation: a signed-distance model of two pillars, a roof slab over the deep end,
    // a back wall, crown rocks and scree, with a cave carved under the roof. Ridged noise and horizontal strata give it
    // layered stone; it is meshed with surface nets and box-mapped in world metres. The waterfalls, lights and planting
    // stay (the plants are re-seated on the new rock). Gameplay collision is a few boxes outside the pool.
    //
    // Pool: the solid block over the pool (top 1.1 m) is switched off. A swim surface (SwimWater) sits 0.25 m under the
    // deck, the woodland ground's collider gets the pool cut out (as its render mesh already had), and thin deck boxes
    // cover what that cut takes from under the paving. Then the bots' navigation is re-baked.
    //
    // Re-running removes what this pass built and builds it again; the scene is backed up once before the first run.
    // Batch: -executeMethod ProjectHollywood.Editor.GrottoSwimPass.Run
    public static class GrottoSwimPass
    {
        const string ScenePath = "Assets/_Project/Scenes/DetroitNeighborhood.unity";
        const string Out = "Assets/_Project/Generated/GrottoSwim";
        const string Backup = "Recordings/GrottoSwim_2026-10-23/DetroitNeighborhood.before-grotto-swim.unity";
        const string ExteriorRoot = "11 Mansion estate exterior — motor court, pool, grotto and gardens";
        const string FormationName = "Grotto rock formation (2026-10-23)";
        const string SwimName = "Pool swim surface (2026-10-23)";
        const string DeckName = "Pool deck collision (2026-10-23)";
        // The grotto's frame: centred on the pool's deep end, world (57.6, 0, 137.6). The pool is x +-4, z -23.6..0.4 here.
        static readonly Vector3 G = new Vector3(57.6f, 0f, 137.6f);
        static readonly Rect PoolRect = Rect.MinMaxRect(53.6f, 114f, 61.6f, 138f);
        public const float SwimTop = -.25f;

        public static void Run()
        {
            var log = new StringBuilder();
            try
            {
                if (!File.Exists(Backup)) { Directory.CreateDirectory(Path.GetDirectoryName(Backup)); File.Copy(ScenePath, Backup); log.AppendLine("Backed up the scene to " + Backup); }
                var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                var ext = GameObject.Find(ExteriorRoot)?.transform ?? throw new InvalidOperationException("Missing " + ExteriorRoot);
                var grotto = ext.Cast<Transform>().First(t => t.name.StartsWith("Grotto"));
                var pool = ext.Cast<Transform>().First(t => t.name.StartsWith("Pool resort"));
                Directory.CreateDirectory(Out);

                // Undo a previous run.
                foreach (var old in new[] { grotto.Find(FormationName), pool.Find(SwimName), pool.Find(DeckName) }) if (old) Object.DestroyImmediate(old.gameObject);

                Grotto(grotto, log);
                Pool(pool, log);

                Physics.SyncTransforms();
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                AssetDatabase.SaveAssets();
                log.AppendLine("Scene saved.");
                Expansion.ExpansionBuilder.BakePlayerNavigation();
                log.AppendLine("Navigation re-baked.");
            }
            catch (Exception e) { log.AppendLine("[GrottoSwimPass] FAILED: " + e); }
            Debug.Log("[GrottoSwimPass]\n" + log);
            Directory.CreateDirectory("Recordings/GrottoSwim_2026-10-23");
            File.WriteAllText("Recordings/GrottoSwim_2026-10-23/pass_report.txt", log.ToString());
        }

        // ------------------------------------------------------------------ grotto
        static void Grotto(Transform grotto, StringBuilder log)
        {
            Material rock = null;
            int hidden = 0, colliders = 0;
            foreach (Transform c in grotto)
            {
                if (c.name == "Grotto boulder") { rock ??= c.GetComponent<Renderer>()?.sharedMaterials.FirstOrDefault(m => m && m.name.Contains("layered")); c.gameObject.SetActive(false); hidden++; }
                else if (c.name.StartsWith("Grotto") && c.name.EndsWith("collision") && c.TryGetComponent<BoxCollider>(out var box)) { box.enabled = false; colliders++; }
            }
            rock ??= AssetDatabase.FindAssets("t:Material Grotto layered stone").Select(g => AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(g))).FirstOrDefault();
            if (rock == null) throw new InvalidOperationException("Grotto stone material not found");
            var mossMat = LoadOrBuildMossStoneMaterial(rock);
            var glow = grotto.Find("Grotto cave amber glow")?.GetComponent<Light>();
            if (glow) { glow.color = new Color(1f, .64f, .30f); glow.intensity = 6.5f; glow.range = 8.5f; }
            log.AppendLine($"Grotto: hid {hidden} old boulders, disabled {colliders} old collision boxes; stone {rock.name}, moss {mossMat.name}");

            var root = new GameObject(FormationName).transform;
            root.SetParent(grotto, false); root.position = G;
            var mesh = BuildRockMesh(log);
            string path = Out + "/GrottoRockFormation.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing) { existing.Clear(); EditorUtility.CopySerialized(mesh, existing); Object.DestroyImmediate(mesh); mesh = existing; }
            else AssetDatabase.CreateAsset(mesh, path);

            var body = new GameObject("Grotto rock — sculpted layered stone");
            body.transform.SetParent(root, false);
            body.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = body.AddComponent<MeshRenderer>(); r.sharedMaterials = new[] { rock, mossMat }; r.shadowCastingMode = ShadowCastingMode.On;
            body.isStatic = true;

            // Gameplay collision: outside the water, so the deep end and the cave behind the falls stay swimmable.
            void Hull(string name, Vector3 min, Vector3 max)
            {
                var go = new GameObject(name); go.transform.SetParent(root, false);
                go.transform.position = (min + max) * .5f; go.isStatic = true;
                go.AddComponent<BoxCollider>().size = max - min;
            }
            Hull("Grotto west pillar collision", new Vector3(50.6f, 0f, 132.2f), new Vector3(53.55f, 5.2f, 141.6f));
            Hull("Grotto east pillar collision", new Vector3(61.65f, 0f, 134.9f), new Vector3(64.5f, 4.8f, 141.6f));
            Hull("Grotto east ledge collision", new Vector3(61.65f, 1.55f, 132.4f), new Vector3(64.3f, 2.9f, 134.9f));
            Hull("Grotto back wall collision", new Vector3(53.55f, 0f, 138.35f), new Vector3(61.65f, 5.6f, 141.7f));
            foreach (var (c, s) in Scree)
            {
                var w = G + c;
                Hull("Grotto scree collision", new Vector3(w.x - s.x * .72f, 0f, w.z - s.z * .72f), new Vector3(w.x + s.x * .72f, c.y + s.y * .85f, w.z + s.z * .72f));
            }

            // Re-seat the planting on the new rock tops (a temporary collider of the rock mesh).
            var probe = body.AddComponent<MeshCollider>(); probe.sharedMesh = mesh;
            Physics.SyncTransforms();
            int seated = 0, dropped = 0;
            foreach (Transform c in grotto)
            {
                if (!c.gameObject.activeSelf || !(c.name.Contains("Palm") || c.name.Contains("Fern"))) continue;
                var from = new Vector3(c.position.x, 12f, c.position.z);
                var hit = Physics.RaycastAll(from, Vector3.down, 14f).Where(h => h.collider == probe).OrderBy(h => h.distance).FirstOrDefault();
                if (hit.collider == null || hit.normal.y < .45f) { c.gameObject.SetActive(false); dropped++; continue; }
                c.position = new Vector3(c.position.x, hit.point.y - .12f, c.position.z); seated++;
            }
            Object.DestroyImmediate(probe);
            log.AppendLine($"Grotto: rock {mesh.vertexCount} vertices, {mesh.triangles.Length / 3} triangles, bounds {mesh.bounds.min + G:F2}..{mesh.bounds.max + G:F2}; plants re-seated {seated}, dropped {dropped}");
        }

        static Material LoadOrBuildMossStoneMaterial(Material fallback)
        {
            string path = Out + "/GrottoMossyWetStone.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat)
            {
                var rubble = AssetDatabase.FindAssets("t:Material Grotto rubble stone").Select(g => AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(g))).FirstOrDefault() ?? fallback;
                mat = new Material(rubble) { name = "GrottoMossyWetStone", enableInstancing = true };
                AssetDatabase.CreateAsset(mat, path);
            }
            // Cool damp moss-tinted granite with higher wet sheen for waterfall splash & upper foliage shelves.
            mat.SetColor("_BaseColor", new Color(.34f, .44f, .33f, 1f));
            mat.SetFloat("_Smoothness", .48f);
            mat.SetFloat("_BumpScale", 1.05f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static readonly (Vector3 c, Vector3 r)[] Scree =
        {
            (new Vector3(-6.1f, .12f, -3.2f), new Vector3(.95f, .55f, .9f)), (new Vector3(-6.2f, .15f, 1.8f), new Vector3(.85f, .5f, 1.0f)),
            (new Vector3(6.0f, .12f, -1.6f), new Vector3(.9f, .5f, .9f)), (new Vector3(5.9f, .2f, 2.8f), new Vector3(.95f, .55f, .85f)),
            (new Vector3(2.4f, .18f, 3.25f), new Vector3(1.1f, .48f, .72f)), (new Vector3(-2.6f, .14f, 3.25f), new Vector3(.95f, .46f, .72f)),
            (new Vector3(0.1f, .26f, 3.20f), new Vector3(1.65f, .56f, .78f)),
        };

        // Signed distance of the formation, in the grotto frame (metres; negative inside).
        public static float Sdf(Vector3 p)
        {
            // West & east structural pillars bounding (never crowding) the pool sides (pool X = -4..+4).
            float d = RoundBox(p, new Vector3(-5.35f, 1.85f, -0.35f), new Vector3(1.05f, 2.0f, 3.15f), .55f);        // west pillar
            d = SmoothMin(d, RoundBox(p, new Vector3(5.35f, 1.75f, 0.0f), new Vector3(1.05f, 1.9f, 2.85f), .55f), .65f); // east pillar
            // Asymmetric feature shelves: west jump rock + steps, east cascade ledge, front spillway lip.
            d = SmoothMin(d, RoundBox(p, new Vector3(-4.65f, 1.15f, -4.15f), new Vector3(1.1f, .42f, 1.05f), .28f), .45f); // west jump/diving boulder
            d = SmoothMin(d, Ellipsoid(p, new Vector3(-5.7f, .55f, -4.85f), new Vector3(1.05f, .62f, .95f)), .4f);       // west step shoulder
            d = SmoothMin(d, RoundBox(p, new Vector3(3.85f, 2.25f, -3.75f), new Vector3(1.15f, .26f, .7f), .18f), .42f);  // east cascade shelf
            d = SmoothMin(d, RoundBox(p, new Vector3(0f, 3.24f, -4.15f), new Vector3(1.9f, .22f, .62f), .16f), .38f);     // main waterfall spillway lip
            // Thick watertight cavern arch roof + organic curved back wall (1.7+ m solid stone above cave ceiling).
            d = SmoothMin(d, RoundBox(p, new Vector3(0f, 4.18f, -0.45f), new Vector3(4.55f, .92f, 3.65f), .48f), .75f);  // thick arch vault
            d = SmoothMin(d, RoundBox(p, new Vector3(0f, 2.20f, 2.55f), new Vector3(4.35f, 2.40f, .82f), .55f), .75f);   // contoured back cavern wall
            // Asymmetric tiered granite crown peaks & stepped upper terraces (kept cleanly below y=6.0 and inside fence bounds).
            d = SmoothMin(d, Ellipsoid(p, new Vector3(-2.4f, 4.85f, .15f), new Vector3(2.2f, .95f, 2.0f)), .55f);
            d = SmoothMin(d, Ellipsoid(p, new Vector3(1.6f, 5.25f, .95f), new Vector3(2.35f, 1.05f, 1.85f)), .55f);
            d = SmoothMin(d, Ellipsoid(p, new Vector3(4.25f, 4.35f, -0.8f), new Vector3(1.55f, .82f, 1.65f)), .5f);
            d = SmoothMin(d, Ellipsoid(p, new Vector3(-.55f, 4.65f, -2.55f), new Vector3(2.15f, .68f, 1.35f)), .48f);
            d = SmoothMin(d, Ellipsoid(p, new Vector3(4.45f, 3.1f, 1.65f), new Vector3(1.35f, .95f, 1.25f)), .45f);
            foreach (var (c, r) in Scree) d = SmoothMin(d, Ellipsoid(p, c, r), .4f);

            // Inner swim cavern under the vault, open to the deep end (x = -3.6..+3.6, z <= +2.1).
            float cave = -RoundBox(p, new Vector3(0f, 1.15f, -1.0f), new Vector3(3.35f, 1.38f, 2.55f), .42f);
            d = SmoothMax(d, cave, .45f);

            // Smooth outer envelope before noise so sides & rear keep natural rock strata/bulges (no flat sliced back wall!).
            d = SmoothMax(d, p.x - 6.38f, .72f);
            d = SmoothMax(d, -6.48f - p.x, .72f);
            d = SmoothMax(d, p.z - 3.45f, .85f);

            // Layered stone textures & horizontal strata; fade noise slightly near thin vault edges so no sky holes ever puncture.
            float lumps = SdfMesher.Fbm(p * .28f + new Vector3(5f, 0f, 2f), 2) - .5f;
            float ridged = 1f - Mathf.Abs(SdfMesher.Fbm(p * .58f, 3) * 2f - 1f);
            float grain = SdfMesher.Fbm(p * 1.8f + new Vector3(31f, 7f, 13f), 2) - .5f;
            float crevice = 1f - Mathf.Abs(SdfMesher.Fbm(new Vector3(p.x * .8f, p.y * .16f, p.z * .8f) + new Vector3(3f, 11f, 5f), 2) * 2f - 1f);
            float bedding = SdfMesher.Fbm(p * .45f + new Vector3(9f, 2f, 1f), 2);
            float strata = Mathf.Sin((p.y + .06f * p.x - .03f * p.z + .45f * SdfMesher.Fbm(p * .33f, 2)) * (Mathf.PI * 2f / .48f));
            float rawRelief = lumps * .82f + ridged * .24f - .10f + grain * .11f + strata * .055f * Mathf.SmoothStep(.3f, .7f, bedding);
            // Protect thin cave ceiling slab from negative erosion holes while allowing dramatic relief outside.
            bool inRoofZone = p.y > 2.2f && p.y < 3.9f && Mathf.Abs(p.x) < 4.0f && p.z > -4.0f && p.z < 2.2f;
            float relief = inRoofZone ? Mathf.Clamp(rawRelief, -.12f, .28f) : rawRelief;
            d -= relief;
            d += Mathf.Pow(crevice, 6f) * .20f;
            // Outer clearance safety clamp against estate wall (rear z<=4.05, sides within 6.85).
            d = Mathf.Max(d, p.x - 6.82f);
            d = Mathf.Max(d, -6.92f - p.x);
            d = Mathf.Max(d, p.z - 4.02f);
            return Mathf.Max(d, -(p.y + .55f));
        }

        static float RoundBox(Vector3 p, Vector3 c, Vector3 h, float r)
        {
            Vector3 q = new Vector3(Mathf.Abs(p.x - c.x) - h.x, Mathf.Abs(p.y - c.y) - h.y, Mathf.Abs(p.z - c.z) - h.z);
            return Vector3.Max(q, Vector3.zero).magnitude + Mathf.Min(Mathf.Max(q.x, Mathf.Max(q.y, q.z)), 0f) - r;
        }
        static float Ellipsoid(Vector3 p, Vector3 c, Vector3 r) => SdfMesher.Ellipsoid(p, c, r);
        static float SmoothMin(float a, float b, float k) => SdfMesher.SmoothMin(a, b, k);
        static float SmoothMax(float a, float b, float k) => -SmoothMin(-a, -b, k);

        // The formation meshed with surface nets at 18 cm, box-mapped in world metres (2.4 m per texture tile), 2 submeshes (stone, damp moss).
        static Mesh BuildRockMesh(StringBuilder log)
        {
            int SubmeshOf(Vector3 pos, Vector3 n)
            {
                bool splashFace = pos.y < 3.35f && pos.z < -2.75f && Mathf.Abs(pos.x) < 2.1f && pos.z > -4.9f;
                bool mossyTop = n.y > .60f && pos.y > 1.15f && (SdfMesher.Fbm(pos * .65f + new Vector3(4f, 1f, 8f), 2) > .46f || splashFace);
                bool splashWall = Mathf.Abs(pos.x - 3.8f) < 1.1f && pos.y < 2.4f && pos.z < -2.6f;
                return (mossyTop || splashFace || splashWall) ? 1 : 0;
            }
            var mesh = SdfMesher.Build("Grotto rock formation", Sdf, new Vector3(-7.3f, -.7f, -6.0f), new Vector3(7.2f, 6.4f, 4.4f), .18f, G, 2.4f, SubmeshOf, 2);
            log.AppendLine($"Rock mesh: {mesh.vertexCount} vertices");
            return mesh;
        }

        // ------------------------------------------------------------------ pool
        static void Pool(Transform pool, StringBuilder log)
        {
            var block = pool.Find("Pool collision");
            if (block && block.TryGetComponent<BoxCollider>(out var box)) { box.enabled = false; log.AppendLine("Pool: the solid block over the water is off."); }

            var surface = new GameObject(SwimName);
            surface.transform.SetParent(pool, false);
            surface.transform.position = new Vector3(PoolRect.center.x, SwimTop - .25f, PoolRect.center.y);
            surface.AddComponent<BoxCollider>().size = new Vector3(PoolRect.width, .5f, PoolRect.height);
            var water = surface.AddComponent<SwimWater>();
            water.waterline = -.07f; water.shallowFloor = -1.1f; water.deepFloor = -1.9f;
            surface.isStatic = true;

            // Cut the pool out of the woodland ground's collider (its render mesh already has the hole).
            var ground = GameObject.Find("Rolling forest ground with dirt loop");
            var col = ground ? ground.GetComponent<MeshCollider>() : null;
            if (col == null) throw new InvalidOperationException("Ground collider missing");
            var src = col.sharedMesh;
            if (src.name.EndsWith("_SwimCut")) { log.AppendLine("Ground collider already cut."); }
            else
            {
                var m = Object.Instantiate(src); m.name = src.name + "_SwimCut";
                var vtx = m.vertices; var tf = ground.transform; Rect reach = new Rect();
                bool first = true; int cut = 0;
                for (int s = 0; s < m.subMeshCount; s++)
                {
                    var t = m.GetTriangles(s); var keep = new List<int>(t.Length);
                    for (int i = 0; i < t.Length; i += 3)
                    {
                        Vector3 a = tf.TransformPoint(vtx[t[i]]), b = tf.TransformPoint(vtx[t[i + 1]]), c = tf.TransformPoint(vtx[t[i + 2]]);
                        var tri = Rect.MinMaxRect(Mathf.Min(a.x, Mathf.Min(b.x, c.x)), Mathf.Min(a.z, Mathf.Min(b.z, c.z)), Mathf.Max(a.x, Mathf.Max(b.x, c.x)), Mathf.Max(a.z, Mathf.Max(b.z, c.z)));
                        if (tri.Overlaps(PoolRect))
                        {
                            cut++;
                            reach = first ? tri : Rect.MinMaxRect(Mathf.Min(reach.xMin, tri.xMin), Mathf.Min(reach.yMin, tri.yMin), Mathf.Max(reach.xMax, tri.xMax), Mathf.Max(reach.yMax, tri.yMax));
                            first = false; continue;
                        }
                        keep.Add(t[i]); keep.Add(t[i + 1]); keep.Add(t[i + 2]);
                    }
                    m.SetTriangles(keep, s);
                }
                string path = Out + "/" + m.name + ".asset";
                if (AssetDatabase.LoadAssetAtPath<Mesh>(path)) AssetDatabase.DeleteAsset(path);
                AssetDatabase.CreateAsset(m, path);
                col.sharedMesh = m;
                log.AppendLine($"Ground collider: cut {cut} triangles reaching {reach.xMin:F2},{reach.yMin:F2}..{reach.xMax:F2},{reach.yMax:F2} (pool {PoolRect.xMin}..{PoolRect.xMax}, {PoolRect.yMin}..{PoolRect.yMax})");
                if (reach.xMin < 50.2f || reach.xMax > 65.4f || reach.yMin < 112.2f || reach.yMax > 141.8f) throw new InvalidOperationException("The ground cut reaches past the deck boxes");
            }

            // Deck boxes over the cut's margin, just under the paving.
            var deck = new GameObject(DeckName).transform; deck.SetParent(pool, false);
            void Deck(float x0, float z0, float x1, float z1)
            {
                var go = new GameObject("Deck collision"); go.transform.SetParent(deck, false);
                go.transform.position = new Vector3((x0 + x1) * .5f, -.27f, (z0 + z1) * .5f); go.isStatic = true;
                go.AddComponent<BoxCollider>().size = new Vector3(x1 - x0, .5f, z1 - z0);
            }
            Deck(50.0f, 112.0f, 53.6f, 142.0f); Deck(61.6f, 112.0f, 65.6f, 142.0f);
            Deck(53.6f, 112.0f, 61.6f, 114.0f); Deck(53.6f, 138.0f, 61.6f, 142.0f);
            log.AppendLine("Pool: swim surface at " + SwimTop + ", deck boxes top -0.02.");
        }
    }
}
#endif
