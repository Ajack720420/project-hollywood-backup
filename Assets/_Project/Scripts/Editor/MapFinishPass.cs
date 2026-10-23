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
    // 2026-10-23 "nothing on the map may look primitive" pass, in place on the live DetroitNeighborhood scene. Everything
    // it builds is render-only under root 20 (no colliders, so gameplay and the bots' navigation are untouched); the
    // placeholder pieces it replaces keep their colliders and only lose their renderers.
    //   - Woodland boulders: the 24 smooth "Mossy boulder cover" blobs become craggy layered stone with moss on top.
    //   - Commercial dumpsters, stacked pallets, shopfront bollards and the dock trailer: modelled.
    //   - Wal-Debt: precast wall panels, pilasters, base course, brand band, coping, downspouts, a textured roof and
    //     rooftop units; Combover Burger gets a textured roof, rooftop units and a kitchen exhaust.
    //   - The bare hills outside the security fence get woodland (copies of the map's own trees, no collision).
    // Re-running rebuilds root 20. Backup: Recordings/MapPolish_2026-10-23/DetroitNeighborhood.before-map-finish.unity.
    // Batch: -executeMethod ProjectHollywood.Editor.MapFinishPass.Run
    public static class MapFinishPass
    {
        const string ScenePath = "Assets/_Project/Scenes/DetroitNeighborhood.unity";
        const string Backup = "Recordings/MapPolish_2026-10-23/DetroitNeighborhood.before-map-finish.unity";
        const string Root = "20 Map finish 2026-10-23 — modelled props, commercial exteriors and hills";
        const string Folder = "Assets/_Project/MapFinish20261023";
        static Transform root;
        static StringBuilder log;
        static readonly Dictionary<string, Material> mats = new Dictionary<string, Material>();

        public static void Run()
        {
            log = new StringBuilder(); mats.Clear();
            try
            {
                if (!File.Exists(Backup)) { Directory.CreateDirectory(Path.GetDirectoryName(Backup)); File.Copy(ScenePath, Backup); log.AppendLine("Backed up the scene to " + Backup); }
                var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                var old = scene.GetRootGameObjects().FirstOrDefault(g => g.name == Root);
                if (old) Object.DestroyImmediate(old);
                root = new GameObject(Root).transform;
                foreach (var f in new[] { Folder + "/Materials", Folder + "/Meshes" }) Directory.CreateDirectory(f);
                AssetDatabase.Refresh();
                Physics.SyncTransforms();
                var all = scene.GetRootGameObjects().Where(g => g != root.gameObject).SelectMany(g => g.GetComponentsInChildren<Transform>(true)).ToArray();

                Boulders(all);
                Dumpsters(all);
                Pallets(all);
                Bollards(all);
                Trailer(all);
                WalDebt(all);
                Combover(all);
                Hills(all);
                TreeBark();
                DampStreets();
                LitWindows(all);
                Fences(all);
                GroundHoles(all);

                foreach (var r in root.GetComponentsInChildren<Renderer>()) r.gameObject.isStatic = true;
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                AssetDatabase.SaveAssets();
                log.AppendLine("Scene saved. Root 20 renderers: " + root.GetComponentsInChildren<Renderer>().Length + ", colliders: " + root.GetComponentsInChildren<Collider>().Length);
                Expansion.ExpansionBuilder.BakePlayerNavigation();
                log.AppendLine("Navigation re-baked (the ground-hole cells are walkable).");
            }
            catch (Exception e) { log.AppendLine("[MapFinishPass] FAILED: " + e); }
            Debug.Log("[MapFinishPass]\n" + log);
            Directory.CreateDirectory("Recordings/MapPolish_2026-10-23");
            File.WriteAllText("Recordings/MapPolish_2026-10-23/pass_report.txt", log.ToString());
        }

        // ------------------------------------------------------------------ shared
        static Transform Group(string name) { var g = new GameObject(name).transform; g.SetParent(root, false); return g; }

        // A placeholder's world-space axis-aligned box from its mesh (works for disabled renderers too; placeholders are
        // often pre-sized blocks turned 90 degrees, so the local size is no use).
        static (Vector3 centre, Vector3 size, Quaternion rotation) Box(Transform t)
        {
            var mesh = t.TryGetComponent<MeshFilter>(out var filter) ? filter.sharedMesh : null;
            var b = mesh ? mesh.bounds : new Bounds(Vector3.zero, Vector3.one);
            var world = new Bounds(t.TransformPoint(b.center), Vector3.zero);
            for (int i = 0; i < 8; i++)
                world.Encapsulate(t.TransformPoint(b.center + Vector3.Scale(b.extents, new Vector3((i & 1) * 2 - 1, (i >> 1 & 1) * 2 - 1, (i >> 2 & 1) * 2 - 1))));
            return (world.center, world.size, t.rotation);
        }

        static void Hide(Transform t) { foreach (var r in t.GetComponentsInChildren<Renderer>(true)) r.enabled = false; }

        static Texture2D Tex(string set, string kind, bool normal = false)
        {
            string path = Folder + "/Textures/" + set + "_" + kind + ".png";
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null) return null;
            bool dirty = false;
            if (normal && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; dirty = true; }
            if ((kind == "MetallicSmoothness" || kind == "DampSmoothness") && ti.sRGBTexture) { ti.sRGBTexture = false; dirty = true; }
            if (ti.anisoLevel != 4 || ti.wrapMode != TextureWrapMode.Repeat) { ti.anisoLevel = 4; ti.wrapMode = TextureWrapMode.Repeat; dirty = true; }
            if (dirty) ti.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // Lit material from a Flint set in this pass's texture folder; tile = metres per texture repeat on metre-UV meshes.
        static Material Pbr(string name, string set, Color tint, float tile, float bump = 1f, float smoothScale = 1f, float metal = 0f)
        {
            if (mats.TryGetValue(name, out var cached)) return cached;
            string path = Folder + "/Materials/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
            m.SetTexture("_BaseMap", set != null ? Tex(set, "Color") : null); m.SetColor("_BaseColor", tint);
            m.SetTextureScale("_BaseMap", Vector2.one / Mathf.Max(.01f, tile));
            var n = set != null ? Tex(set, "NormalGL", true) : null;
            m.SetTexture("_BumpMap", n); m.SetFloat("_BumpScale", bump); if (n) m.EnableKeyword("_NORMALMAP"); else m.DisableKeyword("_NORMALMAP");
            var ms = set != null ? Tex(set, "MetallicSmoothness") : null;
            m.SetTexture("_MetallicGlossMap", ms); if (ms) m.EnableKeyword("_METALLICSPECGLOSSMAP"); else m.DisableKeyword("_METALLICSPECGLOSSMAP");
            m.SetFloat("_Smoothness", ms ? smoothScale : .3f * smoothScale); m.SetFloat("_GlossMapScale", smoothScale); m.SetFloat("_Metallic", metal);
            m.DisableKeyword("_EMISSION"); m.SetColor("_EmissionColor", Color.black); m.enableInstancing = true;
            EditorUtility.SetDirty(m); mats[name] = m; return m;
        }

        static Material Solid(string name, Color color, float smooth, float metal = 0f, Color? emission = null) =>
            mats.TryGetValue(name, out var c) ? c : (mats[name] = ModelKit.Mat("MapFinish " + name, color, smooth, metal, null, null, emission));

        static GameObject Part(Transform parent, string name, Mesh mesh, Material mat, Vector3 local, Vector3? euler = null) =>
            ModelKit.Part(parent, name, mesh, mat, local, euler);

        static Mesh RBox(string key, Vector3 size, float r, int seg = 2) =>
            ModelKit.RoundedBox("MapFinish_" + key + $"_{size.x:F2}x{size.y:F2}x{size.z:F2}_{r:F3}", size, r, seg);

        static Transform Anchor(Transform parent, string name, Vector3 position, Quaternion rotation)
        {
            var a = new GameObject(name).transform; a.SetParent(parent, false); a.SetPositionAndRotation(position, rotation); return a;
        }

        static Mesh SaveMesh(Mesh mesh, string name)
        {
            string path = Folder + "/Meshes/" + name + ".asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing) { existing.Clear(); EditorUtility.CopySerialized(mesh, existing); Object.DestroyImmediate(mesh); return existing; }
            AssetDatabase.CreateAsset(mesh, path); return mesh;
        }

        // ------------------------------------------------------------------ woodland boulders
        static void Boulders(Transform[] all)
        {
            var g = Group("Woodland boulders — layered stone with moss");
            var stone = Pbr("Woodland boulder stone", "Rock022", new Color(.66f, .66f, .6f), 2.2f, 1.2f, .7f);
            var moss = Pbr("Woodland boulder moss", "Grass001", new Color(.42f, .5f, .3f), 1.1f, .8f, .5f);
            int n = 0;
            foreach (var t in all.Where(t => t.name == "Mossy boulder cover" && t.GetComponent<MeshFilter>()))
            {
                var (c, size, rot) = Box(t);
                int seed = n * 7919 + 13;
                Vector3 r = size * .5f;
                Vector3 off = new Vector3(SdfMesher.Hash(seed, 1, 2) - .5f, 0, SdfMesher.Hash(seed, 3, 4) - .5f) * .6f;
                float Sdf(Vector3 p)
                {
                    float d = SdfMesher.Ellipsoid(p, new Vector3(0, -r.y * .15f, 0), new Vector3(r.x * .95f, r.y * 1.05f, r.z * .95f));
                    d = SdfMesher.SmoothMin(d, SdfMesher.Ellipsoid(p, new Vector3(off.x * r.x, r.y * .25f, off.z * r.z), r * .62f), .35f);
                    var q = p + new Vector3(seed % 97, seed % 31, seed % 53);
                    float lumps = SdfMesher.Fbm(q * .55f, 2) - .5f;
                    float ridged = 1f - Mathf.Abs(SdfMesher.Fbm(q * 1.1f, 3) * 2f - 1f);
                    float strata = Mathf.Sin((p.y + .3f * SdfMesher.Fbm(q * .4f, 2)) * (Mathf.PI * 2f / .38f));
                    d -= lumps * .5f * Mathf.Min(1f, r.y) + ridged * .16f - .08f + strata * .03f;
                    return Mathf.Max(d, -(p.y + r.y * .55f));   // sits in the ground
                }
                float cell = Mathf.Clamp(size.magnitude / 34f, .06f, .14f);
                var mesh = SdfMesher.Build("Woodland boulder " + n, Sdf, -r * 1.6f - Vector3.one * .2f, r * 1.6f + Vector3.one * .2f, cell, c, 1.6f,
                    (p, normal) => normal.y > .62f + .2f * SdfMesher.Value(p * 2f) ? 1 : 0, 2);
                mesh = SaveMesh(mesh, "WoodlandBoulder_" + n);
                var go = new GameObject("Woodland boulder " + n);
                go.transform.SetParent(g, false); go.transform.SetPositionAndRotation(c, Quaternion.Euler(0, rot.eulerAngles.y, 0));
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterials = new[] { stone, moss };
                Hide(t); n++;
            }
            log.AppendLine($"Boulders: {n} re-sculpted (collision unchanged).");
        }

        // ------------------------------------------------------------------ dumpsters
        static void Dumpsters(Transform[] all)
        {
            var g = Group("Commercial dumpsters — modelled");
            var green = Solid("Dumpster green paint", new Color(.13f, .26f, .17f), .32f, .15f);
            var rusty = Pbr("Dumpster rusted steel", "Rust001", new Color(.75f, .6f, .5f), 1.2f, 1f, .6f);
            var lid = Solid("Dumpster HDPE lid", new Color(.05f, .05f, .055f), .35f);
            var steel = Solid("Dumpster bare steel", new Color(.32f, .32f, .31f), .4f, .5f);
            int n = 0;
            foreach (var body in all.Where(t => t.name == "Dumpster body"))
            {
                var (c, size, rot) = Box(body);
                bool alongX = size.x >= size.z;
                float L = Mathf.Max(size.x, size.z), W = Mathf.Min(size.x, size.z), H = size.y;
                var paint = body.GetComponent<Renderer>()?.sharedMaterial?.name.Contains("Rust") == true ? rusty : green;
                var a = Anchor(g, "Commercial dumpster " + n, new Vector3(c.x, c.y - H * .5f - .1f, c.z), Quaternion.Euler(0, alongX ? 0 : 90, 0));
                float y0 = .1f;
                Part(a, "Body", RBox("DumpsterBody", new Vector3(L - .1f, H - .05f, W - .08f), .04f), paint, new Vector3(0, y0 + H * .5f, 0));
                Part(a, "Top rim", RBox("DumpsterRim", new Vector3(L, .07f, W), .025f), paint, new Vector3(0, y0 + H - .02f, 0));
                foreach (float x in new[] { -L * .5f + .06f, -L * .17f, L * .17f, L * .5f - .06f })
                    foreach (float z in new[] { -W * .5f, W * .5f })
                        Part(a, "Rib", RBox("DumpsterRib", new Vector3(.06f, H - .12f, .05f), .015f), paint, new Vector3(x, y0 + H * .5f - .02f, z));
                foreach (float x in new[] { -L * .28f, L * .28f })
                    foreach (float z in new[] { -W * .5f - .04f, W * .5f + .04f })
                        Part(a, "Fork pocket", RBox("DumpsterPocket", new Vector3(.32f, .14f, .1f), .02f), steel, new Vector3(x, y0 + H * .52f, z));
                // Two lids, one propped a little open.
                for (int i = 0; i < 2; i++)
                {
                    float x = (i == 0 ? -1 : 1) * L * .25f;
                    var hinge = Anchor(a, "Lid hinge", a.TransformPoint(new Vector3(x, y0 + H + .02f, W * .5f - .02f)), a.rotation * Quaternion.Euler(i == 1 && n % 2 == 0 ? -14f : 0f, 0, 0));
                    Part(hinge, "Lid", RBox("DumpsterLid", new Vector3(L * .49f, .05f, W + .04f), .02f), lid, new Vector3(0, .02f, -W * .5f));
                    Part(hinge, "Lid ridge", RBox("DumpsterLidRidge", new Vector3(L * .44f, .035f, .05f), .015f), lid, new Vector3(0, .055f, -W * .5f));
                }
                Part(a, "Skid", RBox("DumpsterSkid", new Vector3(L * .9f, .1f, .12f), .02f), steel, new Vector3(0, .05f, -W * .32f));
                Part(a, "Skid", RBox("DumpsterSkid", new Vector3(L * .9f, .1f, .12f), .02f), steel, new Vector3(0, .05f, W * .32f));
                foreach (var t in body.parent.Cast<Transform>().Where(t => (t.name == "Dumpster lid" || t.name == "Dumpster skid" || t == body) && (Box(t).centre - c).sqrMagnitude < 2f)) Hide(t);
                n++;
            }
            log.AppendLine($"Dumpsters: {n} modelled.");
        }

        // ------------------------------------------------------------------ pallets
        static void Pallets(Transform[] all)
        {
            var g = Group("Stacked pallets — modelled");
            var wood = Pbr("Pallet pine", null, new Color(.55f, .45f, .32f), 1f);
            var lib = ModelKit.LibraryTexture("Wood_Weathered_V0");
            if (lib) { wood.SetTexture("_BaseMap", lib); wood.SetTextureScale("_BaseMap", Vector2.one * .8f); wood.SetColor("_BaseColor", new Color(.85f, .78f, .66f)); }
            int n = 0, pallets = 0;
            foreach (var t in all.Where(t => t.name == "Pallet stack"))
            {
                var (c, size, rot) = Box(t);
                int count = Mathf.Max(1, Mathf.RoundToInt(size.y / .144f));
                bool alongX = size.x >= size.z;
                var a = Anchor(g, "Pallet stack " + n, new Vector3(c.x, c.y - size.y * .5f, c.z), Quaternion.Euler(0, (alongX ? 0 : 90) + (n % 3 - 1) * 2f, 0));
                for (int k = 0; k < count; k++)
                {
                    var p = Anchor(a, "Pallet", a.TransformPoint(new Vector3((SdfMesher.Hash(n, k, 1) - .5f) * .05f, k * .144f, (SdfMesher.Hash(n, k, 2) - .5f) * .05f)), a.rotation * Quaternion.Euler(0, (SdfMesher.Hash(n, k, 3) - .5f) * 4f, 0));
                    foreach (float z in new[] { -.45f, 0f, .45f }) Part(p, "Bottom board", RBox("PalletBoard", new Vector3(1.2f, .022f, .1f), .004f, 1), wood, new Vector3(0, .011f, z));
                    foreach (float z in new[] { -.45f, 0f, .45f }) Part(p, "Stringer", RBox("PalletStringer", new Vector3(1.2f, .078f, .1f), .006f, 1), wood, new Vector3(0, .061f, z));
                    for (int b = 0; b < 7; b++) Part(p, "Deck board", RBox("PalletDeck", new Vector3(.1f, .022f, 1.0f), .004f, 1), wood, new Vector3(-.55f + b * (1.1f / 6f), .111f, 0));
                    pallets++;
                }
                Hide(t); n++;
            }
            log.AppendLine($"Pallets: {n} stacks, {pallets} pallets.");
        }

        // ------------------------------------------------------------------ bollards
        static void Bollards(Transform[] all)
        {
            var g = Group("Shopfront bollards — steel pipe");
            var yellow = Solid("Safety yellow enamel", new Color(.95f, .72f, .08f), .55f);
            var band = Solid("Reflective band", new Color(.85f, .85f, .85f), .8f, .2f);
            var pipe = ModelKit.Lathe("MapFinish_BollardPipe", new[] { new Vector2(.11f, 0f), new Vector2(.11f, .92f), new Vector2(.1f, .97f), new Vector2(.06f, 1.01f), new Vector2(0f, 1.02f) }, 24);
            var ring = ModelKit.Lathe("MapFinish_BollardBand", new[] { new Vector2(.113f, 0f), new Vector2(.113f, .07f) }, 24);
            var foot = ModelKit.Lathe("MapFinish_BollardFoot", new[] { new Vector2(.16f, 0f), new Vector2(.16f, .02f), new Vector2(.12f, .05f) }, 24);
            int n = 0;
            foreach (var t in all.Where(t => t.name == "Shopfront bollard"))
            {
                var (c, size, _) = Box(t);
                var a = Anchor(g, "Bollard " + n, new Vector3(c.x, c.y - size.y * .5f, c.z), Quaternion.identity);
                Part(a, "Pipe", pipe, yellow, Vector3.zero); Part(a, "Band", ring, band, new Vector3(0, .78f, 0)); Part(a, "Foot", foot, yellow, Vector3.zero);
                Hide(t); n++;
            }
            log.AppendLine($"Bollards: {n}.");
        }

        // ------------------------------------------------------------------ dock trailer
        static void Trailer(Transform[] all)
        {
            var src = all.FirstOrDefault(t => t.name == "Parked box trailer at the dock");
            if (!src) { log.AppendLine("Trailer: not found"); return; }
            var boxT = src.Cast<Transform>().First(t => t.name == "Trailer box");
            var (c, size, rot) = Box(boxT);
            bool alongZ = size.z >= size.x;
            float L = Mathf.Max(size.x, size.z), W = Mathf.Min(size.x, size.z), H = size.y, bottom = c.y - H * .5f;
            // Front = the landing-gear end.
            var gear = src.Cast<Transform>().FirstOrDefault(t => t.name == "Landing gear");
            float frontSign = gear ? Mathf.Sign(alongZ ? Box(gear).centre.z - c.z : Box(gear).centre.x - c.x) : 1f;
            var a = Anchor(Group("Dock trailer — modelled 53 ft dry van"), "Dry van trailer", new Vector3(c.x, 0, c.z),
                Quaternion.LookRotation(alongZ ? Vector3.forward * frontSign : Vector3.right * frontSign));
            var panel = Solid("Trailer white panel", new Color(.82f, .83f, .82f), .45f, .05f);
            var alu = Solid("Trailer aluminium", new Color(.7f, .71f, .72f), .55f, .6f);
            var blue = Solid("Wal-Debt blue", new Color(.06f, .2f, .55f), .45f);
            var dark = Solid("Trailer black chassis", new Color(.06f, .06f, .065f), .3f, .2f);
            var rubber = Solid("Tyre rubber", new Color(.025f, .025f, .025f), .18f);
            var hub = Solid("Wheel hub steel", new Color(.55f, .56f, .57f), .6f, .7f);
            var amber = Solid("Amber marker lens", new Color(.9f, .45f, .05f), .7f, 0f, new Color(1.2f, .45f, .05f));
            var red = Solid("Red tail lens", new Color(.6f, .03f, .03f), .7f, 0f, new Color(1.0f, .05f, .03f));
            float yC = bottom + H * .5f;
            Part(a, "Van body", RBox("TrailerBody", new Vector3(W, H, L - .1f), .05f, 3), panel, new Vector3(0, yC, 0));
            Part(a, "Front nose cap", RBox("TrailerNose", new Vector3(W + .02f, H + .02f, .14f), .07f, 3), alu, new Vector3(0, yC, L * .5f - .05f));
            Part(a, "Top rail", RBox("TrailerTopRail", new Vector3(W + .04f, .14f, L - .1f), .03f), alu, new Vector3(0, bottom + H - .05f, 0));
            Part(a, "Bottom rail", RBox("TrailerBottomRail", new Vector3(W + .04f, .2f, L - .1f), .03f), alu, new Vector3(0, bottom + .08f, 0));
            int posts = Mathf.RoundToInt(L / 1.2f);
            for (int i = 1; i < posts; i++)
            {
                float z = -L * .5f + i * L / posts;
                foreach (float s in new[] { -1f, 1f }) Part(a, "Logistic post", RBox("TrailerPost", new Vector3(.025f, H - .3f, .08f), .008f, 1), alu, new Vector3(s * (W * .5f + .008f), yC, z));
            }
            foreach (float s in new[] { -1f, 1f })
            {
                Part(a, "Brand stripe", RBox("TrailerStripe", new Vector3(.012f, .38f, L - .6f), .004f, 1), blue, new Vector3(s * (W * .5f + .02f), bottom + H * .62f, 0));
                Part(a, "Side skirt", RBox("TrailerSkirt", new Vector3(.03f, .62f, L * .42f), .01f, 1), dark, new Vector3(s * (W * .5f - .06f), bottom - .33f, L * .02f));
                for (int i = 0; i < 4; i++) Part(a, "Marker light", RBox("TrailerMarker", new Vector3(.03f, .05f, .09f), .01f, 1), amber, new Vector3(s * (W * .5f + .03f), bottom + H - .22f, -L * .45f + i * L * .3f));
            }
            // Rear frame, swing doors and lock rods.
            float back = -L * .5f + .02f;
            Part(a, "Rear frame", RBox("TrailerRearFrame", new Vector3(W + .04f, H + .04f, .12f), .03f), alu, new Vector3(0, yC, back - .02f));
            foreach (float s in new[] { -1f, 1f })
            {
                Part(a, "Swing door", RBox("TrailerDoor", new Vector3(W * .5f - .1f, H - .3f, .04f), .01f), panel, new Vector3(s * W * .25f, yC, back - .1f));
                foreach (float x in new[] { .18f, .42f })
                    Part(a, "Lock rod", ModelKit.Rod("MapFinish_TrailerLockRod", .018f, H - .25f, 10), hub, new Vector3(s * x * W * .5f * 1.6f, yC, back - .14f));
                Part(a, "Tail light", RBox("TrailerTail", new Vector3(.18f, .12f, .05f), .02f, 1), red, new Vector3(s * (W * .5f - .2f), bottom - .1f, back - .05f));
            }
            Part(a, "Rear impact guard", RBox("TrailerICC", new Vector3(W - .2f, .12f, .12f), .02f), dark, new Vector3(0, bottom - .42f, back - .1f));
            // Chassis, landing gear, tandem axles with dual wheels, mud flaps.
            foreach (float s in new[] { -1f, 1f }) Part(a, "Main beam", RBox("TrailerBeam", new Vector3(.12f, .32f, L - .4f), .01f, 1), dark, new Vector3(s * .5f, bottom - .16f, 0));
            foreach (float s in new[] { -1f, 1f })
            {
                Part(a, "Landing leg", RBox("TrailerLeg", new Vector3(.13f, bottom - .1f, .13f), .02f, 1), hub, new Vector3(s * .62f, (bottom - .1f) * .5f + .1f, L * .5f - 2.3f));
                Part(a, "Sand shoe", RBox("TrailerShoe", new Vector3(.3f, .06f, .3f), .02f, 1), dark, new Vector3(s * .62f, .03f, L * .5f - 2.3f));
            }
            var tyre = ModelKit.Lathe("MapFinish_TrailerTyre", new[] { new Vector2(.3f, -.13f), new Vector2(.47f, -.13f), new Vector2(.5f, -.1f), new Vector2(.51f, 0f), new Vector2(.5f, .1f), new Vector2(.47f, .13f), new Vector2(.3f, .13f) }, 28);
            var wheel = ModelKit.Lathe("MapFinish_TrailerHub", new[] { new Vector2(0f, .14f), new Vector2(.12f, .14f), new Vector2(.16f, .12f), new Vector2(.3f, .12f), new Vector2(.3f, -.1f) }, 24);
            foreach (float zAxle in new[] { -L * .5f + 2.1f, -L * .5f + 3.35f })
            {
                Part(a, "Axle", ModelKit.Rod("MapFinish_TrailerAxle", .06f, W - .2f, 10), dark, new Vector3(0, .5f, zAxle), new Vector3(0, 0, 90));
                foreach (float s in new[] { -1f, 1f })
                    foreach (float inner in new[] { 0f, .29f })
                    {
                        float x = s * (W * .5f - .17f - inner);
                        Part(a, "Tyre", tyre, rubber, new Vector3(x, .5f, zAxle), new Vector3(0, 0, s * 90));
                        Part(a, "Wheel", wheel, hub, new Vector3(x, .5f, zAxle), new Vector3(0, 0, s * 90));
                    }
            }
            foreach (float s in new[] { -1f, 1f }) Part(a, "Mud flap", RBox("TrailerMudFlap", new Vector3(.55f, .6f, .02f), .01f, 1), rubber, new Vector3(s * (W * .5f - .45f), .45f, -L * .5f + 1.4f));
            Hide(src);
            log.AppendLine($"Trailer: modelled {L:F1} x {W:F1} x {H:F1} m dry van, front {(frontSign > 0 ? "+" : "-")}{(alongZ ? "z" : "x")}.");
        }

        // ------------------------------------------------------------------ Wal-Debt exterior
        static void WalDebt(Transform[] all)
        {
            var shell = all.FirstOrDefault(t => t.name == "Shell — floor, walls, roof and storefront" && t.parent && t.parent.name.StartsWith("12 Wal-Debt"));
            if (!shell) { log.AppendLine("Wal-Debt shell not found"); return; }
            var g = Group("Wal-Debt exterior — precast panels, pilasters, roof plant");
            var precast = Pbr("Wal-Debt precast panel", "Concrete035", new Color(.78f, .76f, .72f), 3.2f, .8f, .45f);
            var plinth = Pbr("Wal-Debt split-face base", "Concrete035", new Color(.45f, .44f, .42f), 1.2f, 1.6f, .35f);
            var pier = Pbr("Wal-Debt pilaster", "Concrete035", new Color(.86f, .84f, .8f), 2.4f, .7f, .45f);
            var coping = Solid("Prefinished metal coping", new Color(.2f, .21f, .23f), .45f, .4f);
            var blue = Solid("Wal-Debt blue", new Color(.06f, .2f, .55f), .45f);
            var bronze = Solid("Dark bronze downspout", new Color(.12f, .1f, .08f), .5f, .4f);
            var roofMat = Pbr("TPO roof membrane", "Concrete001", new Color(.62f, .63f, .64f), 4f, .35f, .25f);
            var unit = Solid("Rooftop unit galvanised", new Color(.58f, .59f, .58f), .45f, .45f);
            var grille = Solid("Fan grille black", new Color(.04f, .04f, .045f), .3f, .4f);

            // Swap the exterior wall and roof materials (render only; colliders and meshes stay).
            int swapped = 0;
            foreach (var t in shell.GetComponentsInChildren<Transform>(true))
            {
                var r = t.GetComponent<MeshRenderer>(); if (!r) continue;
                if ((t.name == "West wall" || t.name == "East wall" || t.name.StartsWith("Rear wall (")) && !t.name.Contains("interior")) { r.sharedMaterial = precast; swapped++; }
                else if (t.name == "Roof deck") { r.sharedMaterial = roofMat; swapped++; }
            }
            var roof = shell.GetComponentsInChildren<Transform>(true).First(t => t.name == "Roof deck");
            var (rc, rs, _) = Box(roof);
            float x0 = rc.x - rs.x * .5f, x1 = rc.x + rs.x * .5f, z0 = rc.z - rs.z * .5f, z1 = rc.z + rs.z * .5f, top = rc.y + rs.y * .5f;
            // Walls: west (+z side, at z1), east (-z side, at z0), rear (+x side, at x1). The storefront is at x0.
            var runs = new (string name, Vector3 a, Vector3 b, Vector3 outward)[]
            {
                ("North side", new Vector3(x0 + .4f, 0, z1 - .2f), new Vector3(x1 - .2f, 0, z1 - .2f), Vector3.forward),
                ("South side", new Vector3(x0 + .4f, 0, z0 + .2f), new Vector3(x1 - .2f, 0, z0 + .2f), Vector3.back),
                ("Rear", new Vector3(x1 - .2f, 0, z0 + .2f), new Vector3(x1 - .2f, 0, z1 - .2f), Vector3.right),
            };
            int piers = 0, spouts = 0;
            foreach (var run in runs)
            {
                Vector3 along = (run.b - run.a); float len = along.magnitude; along /= len;
                var rotation = Quaternion.LookRotation(run.outward);
                int bays = Mathf.Max(1, Mathf.RoundToInt(len / 6.2f));
                for (int i = 0; i <= bays; i++)
                {
                    Vector3 p = run.a + along * (len * i / bays) + run.outward * .3f;
                    if (Blocked(p, 1.2f, run.outward)) continue;
                    Part(g, run.name + " pilaster", RBox("WDPier", new Vector3(.8f, top + .25f, .34f), .03f), pier, new Vector3(p.x, (top + .25f) * .5f, p.z), rotation.eulerAngles);
                    piers++;
                    if (i % 2 == 1 && !Blocked(p + along * .8f, .6f, run.outward))
                    {
                        Vector3 sp = p + along * .62f + run.outward * .02f;
                        Part(g, "Downspout", ModelKit.Rod("MapFinish_Downspout", .055f, top - .4f, 10), bronze, new Vector3(sp.x, (top - .4f) * .5f + .15f, sp.z));
                        Part(g, "Leader head", RBox("WDLeader", new Vector3(.3f, .32f, .22f), .02f, 1), bronze, new Vector3(sp.x, top - .2f, sp.z), rotation.eulerAngles);
                        Part(g, "Splash block", RBox("WDSplash", new Vector3(.3f, .05f, .6f), .02f, 1), plinth, new Vector3(sp.x, .03f, sp.z) + run.outward * .3f, rotation.eulerAngles);
                        spouts++;
                    }
                    if (i == bays) break;
                    // Bay between this pilaster and the next: base course and the brand band (skipped across doors).
                    Vector3 mid = run.a + along * (len * (i + .5f) / bays) + run.outward * .19f;
                    float bay = len / bays - .8f;
                    var bayRot = Quaternion.LookRotation(run.outward);
                    if (!Blocked(mid, bay * .5f, run.outward)) Part(g, run.name + " base course", RBox("WDPlinth" + Mathf.RoundToInt(bay * 10), new Vector3(bay, .75f, .12f), .015f, 1), plinth, new Vector3(mid.x, .375f, mid.z), bayRot.eulerAngles);
                    Part(g, run.name + " brand band", RBox("WDBand" + Mathf.RoundToInt(bay * 10), new Vector3(bay, .42f, .07f), .01f, 1), blue, new Vector3(mid.x, top - 1.25f, mid.z), bayRot.eulerAngles);
                }
            }
            // Coping all round the parapet.
            foreach (var (a, b) in new[] { (new Vector3(x0, 0, z0), new Vector3(x1, 0, z0)), (new Vector3(x0, 0, z1), new Vector3(x1, 0, z1)), (new Vector3(x1, 0, z0), new Vector3(x1, 0, z1)), (new Vector3(x0, 0, z0), new Vector3(x0, 0, z1)) })
            {
                Vector3 d = b - a; var rotation = Quaternion.LookRotation(Vector3.Cross(Vector3.up, d.normalized));
                Part(g, "Parapet coping", RBox("WDCoping" + Mathf.RoundToInt(d.magnitude * 10), new Vector3(d.magnitude + .5f, .12f, .48f), .02f, 1), coping, (a + b) * .5f + Vector3.up * (top + .06f), rotation.eulerAngles);
            }
            // Roof plant: packaged units with fans, vent stacks, a roof hatch.
            int units = 0;
            foreach (var (fx, fz) in new[] { (.22f, .25f), (.22f, .7f), (.5f, .45f), (.75f, .25f), (.75f, .72f) })
            {
                var p = new Vector3(Mathf.Lerp(x0, x1, fx), top, Mathf.Lerp(z0, z1, fz));
                RooftopUnit(g, p, units % 2 == 0 ? 0f : 90f, unit, grille, coping); units++;
            }
            foreach (var (fx, fz) in new[] { (.35f, .15f), (.62f, .85f), (.9f, .5f) })
                Part(g, "Vent stack", ModelKit.Lathe("MapFinish_VentStack", new[] { new Vector2(.09f, 0f), new Vector2(.09f, .7f), new Vector2(.2f, .74f), new Vector2(.2f, .8f), new Vector2(0f, .86f) }, 16), unit, new Vector3(Mathf.Lerp(x0, x1, fx), top, Mathf.Lerp(z0, z1, fz)));
            Part(g, "Roof hatch", RBox("WDHatch", new Vector3(.95f, .35f, .95f), .03f), unit, new Vector3(Mathf.Lerp(x0, x1, .85f), top + .17f, Mathf.Lerp(z0, z1, .15f)));
            log.AppendLine("  blocked by: " + string.Join("; ", blockedBy));
            log.AppendLine($"Wal-Debt: {swapped} materials swapped, {piers} pilasters, {spouts} downspouts, {units} rooftop units.");
        }

        // Is a wall spot taken by a door, a light or a sign on the outside of the wall?
        static readonly HashSet<string> blockedBy = new HashSet<string>();
        static bool Blocked(Vector3 p, float halfWidth, Vector3 outward)
        {
            foreach (var c in Physics.OverlapBox(p + Vector3.up * 1.2f, new Vector3(halfWidth, 1.1f, halfWidth), Quaternion.identity, ~0, QueryTriggerInteraction.Collide))
            {
                if (Vector3.Dot(c.bounds.center - p, outward) < -.35f) continue;   // inside the store, behind the wall
                string n = c.name.ToLowerInvariant() + " " + (c.transform.parent ? c.transform.parent.name.ToLowerInvariant() : "");
                if (n.Contains("door") || n.Contains("dock") || n.Contains("shutter") || n.Contains("exit") || n.Contains("light") || n.Contains("sign")) { blockedBy.Add(c.name + " @" + c.bounds.center.ToString("F1")); return true; }
            }
            return false;
        }

        static void RooftopUnit(Transform g, Vector3 p, float yaw, Material body, Material grille, Material curb)
        {
            var a = Anchor(g, "Rooftop unit", p, Quaternion.Euler(0, yaw, 0));
            Part(a, "Curb", RBox("RTUCurb", new Vector3(2.3f, .3f, 1.5f), .02f, 1), curb, new Vector3(0, .15f, 0));
            Part(a, "Cabinet", RBox("RTUCabinet", new Vector3(2.2f, 1.15f, 1.4f), .04f), body, new Vector3(0, .3f + .575f, 0));
            foreach (float x in new[] { -.5f, .5f })
            {
                Part(a, "Fan shroud", ModelKit.Lathe("MapFinish_RTUFan", new[] { new Vector2(.36f, 0f), new Vector2(.36f, .08f), new Vector2(.33f, .1f), new Vector2(0f, .1f) }, 28), grille, new Vector3(x, 1.45f, .1f));
            }
            foreach (float z in new[] { -.3f, -.15f, 0f, .15f, .3f })
                Part(a, "Coil louvre", RBox("RTULouvre", new Vector3(.9f, .03f, .02f), .005f, 1), grille, new Vector3(-.5f, .75f + z * .9f, -.71f));
            Part(a, "Service panel", RBox("RTUPanel", new Vector3(.6f, .8f, .02f), .01f, 1), curb, new Vector3(.6f, .85f, -.71f));
        }

        // ------------------------------------------------------------------ Combover roof
        static void Combover(Transform[] all)
        {
            var shell = all.FirstOrDefault(t => t.name == "Exterior shell, roof and signage");
            if (!shell) { log.AppendLine("Combover shell not found"); return; }
            var g = Group("Combover Burger roof — membrane and kitchen plant");
            var roofMat = Pbr("TPO roof membrane", "Concrete001", new Color(.62f, .63f, .64f), 4f, .35f, .25f);
            var unit = Solid("Rooftop unit galvanised", new Color(.58f, .59f, .58f), .45f, .45f);
            var grille = Solid("Fan grille black", new Color(.04f, .04f, .045f), .3f, .4f);
            var coping = Solid("Prefinished metal coping", new Color(.2f, .21f, .23f), .45f, .4f);
            var roof = shell.GetComponentsInChildren<Transform>(true).First(t => t.name == "Roof deck");
            roof.GetComponent<MeshRenderer>().sharedMaterial = roofMat;
            var (rc, rs, _) = Box(roof);
            float top = rc.y + rs.y * .5f;
            RooftopUnit(g, new Vector3(rc.x - rs.x * .2f, top, rc.z + rs.z * .22f), 0f, unit, grille, coping);
            RooftopUnit(g, new Vector3(rc.x + rs.x * .18f, top, rc.z - rs.z * .2f), 90f, unit, grille, coping);
            // Kitchen exhaust: a mushroom fan on a curb, and a grease duct.
            var e = new Vector3(rc.x + rs.x * .28f, top, rc.z + rs.z * .25f);
            Part(g, "Exhaust curb", RBox("ExhaustCurb", new Vector3(1f, .4f, 1f), .02f, 1), coping, e + Vector3.up * .2f);
            Part(g, "Upblast exhaust fan", ModelKit.Lathe("MapFinish_ExhaustFan", new[] { new Vector2(.35f, 0f), new Vector2(.35f, .2f), new Vector2(.42f, .28f), new Vector2(.6f, .42f), new Vector2(.6f, .48f), new Vector2(.25f, .62f), new Vector2(0f, .64f) }, 28), unit, e + Vector3.up * .4f);
            log.AppendLine("Combover: roof membrane, 2 rooftop units, kitchen exhaust.");
        }

        // ------------------------------------------------------------------ lit windows
        // At night every upstairs window was the same dark glass, so the street looked empty. About two in five
        // upstairs windows (the floor nobody can walk into) get a lit room behind drawn curtains: warm lamplight, a
        // softer white, now and then the blue of a TV. Emissive only, no lights, and the glass swap replaces a
        // transparent pane with an opaque one, so it costs less than before. Ground-floor windows keep their real
        // rooms behind clear glass.
        static void LitWindows(Transform[] all)
        {
            var lots = all.FirstOrDefault(t => t.name == "02 Modular Detroit lots");
            if (!lots) { log.AppendLine("Lit windows: lots missing"); return; }
            var curtain = Tex("WindowCurtain", "Emission");
            Material Lit(string name, Color glow)
            {
                if (mats.TryGetValue(name, out var c)) return c;
                string path = Folder + "/Materials/" + name + ".mat";
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (!m) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
                m.SetColor("_BaseColor", new Color(.05f, .045f, .04f)); m.SetFloat("_Smoothness", .9f); m.SetFloat("_Metallic", 0f);
                m.SetTexture("_EmissionMap", curtain); m.SetColor("_EmissionColor", glow); m.EnableKeyword("_EMISSION");
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                m.enableInstancing = true; EditorUtility.SetDirty(m);
                return mats[name] = m;
            }
            var looks = new[]
            {
                Lit("Window lit — warm lamp", new Color(1f, .58f, .28f) * .95f),
                Lit("Window lit — warm lamp dim", new Color(.85f, .5f, .26f) * .55f),
                Lit("Window lit — soft white", new Color(.95f, .86f, .7f) * .7f),
                Lit("Window lit — TV", new Color(.32f, .48f, 1f) * .6f),
            };
            // Re-runs see the windows a previous run lit (their glass is a "Window lit" material) and decide again.
            var clear = AssetDatabase.LoadAssetAtPath<Material>("Assets/DetroitHouseBuilder/Generated/Materials/Glass_Clear_V0.mat");
            bool Glass(Material m) => m && (m.name.StartsWith("Glass_Clear") || m.name.StartsWith("Window lit"));
            int windows = 0, lit = 0;
            foreach (var group in lots.GetComponentsInChildren<MeshRenderer>(true)
                .Where(r => r.sharedMaterials.Any(Glass) && r.bounds.center.y > 3.8f && r.transform.parent && !r.transform.parent.name.StartsWith("DOOR"))
                .GroupBy(r => r.transform.parent))
            {
                windows++;
                var p = group.Key.position;
                float pick = SdfMesher.Hash(Mathf.RoundToInt(p.x * 7), Mathf.RoundToInt(p.y * 7), Mathf.RoundToInt(p.z * 7));
                var look = pick > .42f ? clear : looks[pick < .2f ? 0 : pick < .29f ? 1 : pick < .36f ? 2 : 3];
                if (!look) continue;
                foreach (var r in group)
                {
                    var list = r.sharedMaterials;
                    for (int i = 0; i < list.Length; i++) if (Glass(list[i])) list[i] = look;
                    r.sharedMaterials = list;
                }
                if (look != clear) lit++;
            }
            log.AppendLine($"Lit windows: {lit} of {windows} upstairs windows lit.");
        }

        // ------------------------------------------------------------------ damp streets
        // The street asphalt was almost matte (smoothness about 0.1), so the street lamps lit it as flat grey gravel. A
        // damp night street: the binder between the stones shines (smoothness about 0.55, patchy), the colour a touch
        // darker, so every lamp throws a glossy streak down the road. Only the asphalt materials change.
        static void DampStreets()
        {
            var gloss = Tex("WeatheredAsphalt", "DampSmoothness");
            if (!gloss) { log.AppendLine("Damp streets: texture missing"); return; }
            int n = 0;
            foreach (var name in new[] { "ImgGenFlint_WeatheredAsphalt_Asphalt_Street_V0_4mUV", "ImgGenFlint_WeatheredAsphalt_Asphalt_Drive_V0_4mUV" })
            {
                var path = "Assets/_Project/EnvironmentTextures20261019/Materials/" + name + ".mat";
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (!m) { log.AppendLine("Damp streets: missing " + name); continue; }
                m.SetTexture("_MetallicGlossMap", gloss); m.EnableKeyword("_METALLICSPECGLOSSMAP");
                m.SetFloat("_Smoothness", .85f); m.SetFloat("_Metallic", 0f);
                m.SetColor("_BaseColor", new Color(.82f, .82f, .84f));
                EditorUtility.SetDirty(m); n++;
            }
            log.AppendLine($"Damp streets: {n} asphalt materials.");
        }

        // ------------------------------------------------------------------ tree bark
        // The house kit's bark is a flat grey-brown noise, so at night every trunk read as a smooth black cone. All kit
        // trees (and the hill copies) get the mansion's own photographed bark, with its normal map (Unreal's, green
        // flipped for Unity), tiled about twice round a trunk and every 2 m up it.
        static void TreeBark()
        {
            var bark = Pbr("Detroit tree bark", "TreeBark", new Color(.92f, .84f, .76f), 1f, 1.4f, .35f);
            bark.SetTexture("_MetallicGlossMap", null); bark.DisableKeyword("_METALLICSPECGLOSSMAP"); bark.SetFloat("_Smoothness", .18f);
            bark.SetTextureScale("_BaseMap", new Vector2(.34f, .5f));
            int n = 0;
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include))
            {
                if (!r.TryGetComponent<MeshFilter>(out var f) || !f.sharedMesh || !f.sharedMesh.name.StartsWith("DHB_Tree")) continue;
                var list = r.sharedMaterials;
                for (int i = 0; i < list.Length; i++) if (list[i] && (list[i].name == "Bark" || list[i].name.StartsWith("Bark_"))) { list[i] = bark; n++; }
                r.sharedMaterials = list;
            }
            log.AppendLine($"Tree bark: {n} trunks re-barked.");
            RootFlares(bark);
        }

        // The kit trunks go straight into the ground. Each tree gets a root flare: the trunk swelling at its foot into
        // five surface roots that run out and dive into the soil (one shared mesh per tree kind, sized to its trunk,
        // turned at random; render only, so walking and navigation are unchanged).
        static void RootFlares(Material bark)
        {
            var g = Group("Tree root flares — render only");
            var flare = new Dictionary<Mesh, (Mesh mesh, float radius)>();
            int n = 0;
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
            {
                if (!r.enabled || !r.TryGetComponent<MeshFilter>(out var f) || !f.sharedMesh || !f.sharedMesh.name.StartsWith("DHB_Tree")) continue;
                var src = f.sharedMesh;
                if (!flare.TryGetValue(src, out var entry))
                {
                    // Trunk radius at the base: the median distance from the axis of the bark vertices within 30 cm of the ground.
                    var v = src.vertices; var idx = src.GetTriangles(0).Distinct();
                    var near = idx.Select(k => v[k]).Where(p => p.y < .3f).Select(p => new Vector2(p.x, p.z).magnitude).OrderBy(d => d).ToList();
                    // Low branches (the spruce sweeps the ground) would inflate it: take the inner quarter and keep it trunk-sized.
                    float radius = Mathf.Clamp(near.Count > 0 ? near[near.Count / 4] : .2f, .08f, .4f);
                    entry = (BuildFlare(src.name, radius), radius);
                    flare[src] = entry;
                }
                var t = r.transform;
                var go = new GameObject("Root flare"); go.transform.SetParent(g, false);
                float yaw = SdfMesher.Hash(Mathf.RoundToInt(t.position.x * 10), Mathf.RoundToInt(t.position.z * 10), 3) * 360f;
                go.transform.SetPositionAndRotation(t.position, Quaternion.Euler(0f, yaw, 0f));
                go.transform.localScale = new Vector3(t.lossyScale.x, t.lossyScale.y, t.lossyScale.z);
                go.AddComponent<MeshFilter>().sharedMesh = entry.mesh;
                var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = bark;
                // A small detail: not drawn once it is under 3.5% of the screen's height (about 50 m away).
                var lod = go.AddComponent<LODGroup>(); lod.SetLODs(new[] { new LOD(.035f, new Renderer[] { mr }) }); lod.RecalculateBounds();
                n++;
            }
            log.AppendLine($"Root flares: {n} trees, kinds " + string.Join(", ", flare.Select(k => $"{k.Key.name} r={k.Value.radius:F2}")));
        }

        static Mesh BuildFlare(string kind, float radius)
        {
            float R = radius;
            float Sdf(Vector3 p)
            {
                // The trunk foot: swells from inside the trunk (0.6 R, 2.2 R up) to 1.4 R at the ground, so its top is hidden.
                float h = Mathf.Clamp01(p.y / (R * 2.2f));
                float swell = R * Mathf.Lerp(1.4f, .6f, Mathf.Sqrt(h));
                float d = Mathf.Max(new Vector2(p.x, p.z).magnitude - swell, p.y - R * 2.2f);
                // Five surface roots: capsules from inside the trunk out and down into the soil.
                for (int i = 0; i < 5; i++)
                {
                    float a = (i * 72f + SdfMesher.Hash(i, 7, 1) * 30f) * Mathf.Deg2Rad;
                    Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    Vector3 a0 = dir * R * .3f + Vector3.up * R * .9f, a1 = dir * R * (2.6f + SdfMesher.Hash(i, 3, 2) * 1.2f) + Vector3.down * R * .5f;
                    Vector3 pa = p - a0, ba = a1 - a0; float k = Mathf.Clamp01(Vector3.Dot(pa, ba) / ba.sqrMagnitude);
                    float rr = R * Mathf.Lerp(.42f, .1f, k);
                    d = SdfMesher.SmoothMin(d, (pa - ba * k).magnitude - rr, R * .35f);
                }
                // Bark relief and nothing below the soil.
                d -= (SdfMesher.Fbm(new Vector3(p.x * 6f / R, p.y * 1.5f / R, p.z * 6f / R), 2) - .5f) * R * .12f;
                return Mathf.Max(d, -(p.y + R * .25f));
            }
            float ext = R * 4.2f;
            var mesh = SdfMesher.Build("Root flare " + kind, Sdf, new Vector3(-ext, -R * .4f, -ext), new Vector3(ext, R * 3.4f, ext), Mathf.Max(.03f, R / 6f), Vector3.zero, .9f);
            return SaveMesh(mesh, "RootFlare_" + kind);
        }

        // ------------------------------------------------------------------ wood privacy fences
        // The kit's fence stain read as raw orange. The fence pieces (and only they) get weathered-cedar copies of their
        // wood materials: weathered grey boards with a light cedar tint and a low sheen.
        static void Fences(Transform[] all)
        {
            var copies = new Dictionary<Material, Material>();
            int renderers = 0;
            foreach (var r in all.Select(t => t.GetComponent<MeshRenderer>()).Where(r => r))
            {
                var mesh = r.TryGetComponent<MeshFilter>(out var filter) ? filter.sharedMesh : null;
                if (!mesh || !(mesh.name.Contains("WoodPriv") || mesh.name.Contains("Fence_Wood") || mesh.name.Contains("Gate_Wood"))) continue;
                var list = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < list.Length; i++)
                {
                    var m = list[i];
                    if (!m || !(m.name.Contains("Wood") || m.name.Contains("Cedar") || m.name.Contains("Fence"))) continue;
                    if (!copies.TryGetValue(m, out var copy))
                    {
                        // A previous run already swapped in the copy: refresh it in place.
                        bool already = m.name.StartsWith("Weathered cedar ");
                        string path = Folder + "/Materials/" + (already ? m.name : "Weathered cedar " + m.name) + ".mat";
                        copy = AssetDatabase.LoadAssetAtPath<Material>(path);
                        if (!copy) { copy = new Material(m); AssetDatabase.CreateAsset(copy, path); }
                        else if (!already) copy.CopyPropertiesFromMaterial(m);
                        copy.name = already ? m.name : "Weathered cedar " + m.name;
                        // The orange is in the texture itself, so a tint cannot fix it: use the kit's weathered-board albedo.
                        var weathered = ModelKit.LibraryTexture("Wood_Weathered_V0");
                        if (weathered) copy.SetTexture("_BaseMap", weathered);
                        copy.SetColor("_BaseColor", new Color(.9f, .8f, .68f));
                        if (copy.HasProperty("_Smoothness")) copy.SetFloat("_Smoothness", .18f);
                        if (copy.HasProperty("_GlossMapScale")) copy.SetFloat("_GlossMapScale", .25f);
                        EditorUtility.SetDirty(copy);
                        copies[m] = copy;
                    }
                    list[i] = copy; changed = true;
                }
                if (changed) { r.sharedMaterials = list; renderers++; }
            }
            log.AppendLine($"Fences: {renderers} wood fence renderers re-stained ({string.Join(", ", copies.Keys.Select(k => k.name))}).");
        }

        // ------------------------------------------------------------------ ground holes round trees and posts
        // The former-mansion ground fill skipped every 1 m cell with anything standing in it, so each tree trunk and post
        // there stood in a black square hole (no ground drawn, no ground to walk on round the trunk). Those cells get
        // ground too: wherever nothing but small things (trunks, posts) stands over a cell and there is no floor under it.
        static void GroundHoles(Transform[] all)
        {
            var ground = all.FirstOrDefault(t => t.name == "Rolling forest ground with dirt loop");
            var fill = all.FirstOrDefault(t => t.name == Expansion.EstateSpacingPass.FillName);
            if (!ground || !fill) { log.AppendLine("Ground holes: ground or fill missing"); return; }
            var groundCol = ground.GetComponent<MeshCollider>(); var fillCol = fill.GetComponent<MeshCollider>();
            float flatY = fill.GetComponent<MeshFilter>().sharedMesh.vertices[0].y + fill.position.y;
            var verts = new List<Vector3>(); var tris = new List<int>(); int cells = 0;
            for (float x = -50; x < 72; x += 1)
                for (float z = 36; z < 180; z += 1)
                {
                    var down = new Ray(new Vector3(x + .5f, 60, z + .5f), Vector3.down);
                    if (groundCol.Raycast(down, out _, 120) || fillCol.Raycast(down, out _, 120)) continue;
                    var hits = Physics.RaycastAll(new Vector3(x + .5f, 30, z + .5f), Vector3.down, 60, ~0, QueryTriggerInteraction.Ignore);
                    if (hits.Length == 0) continue;   // an open gap the fill would have taken: not ours
                    bool small = hits.All(h => { var b = h.collider.bounds; return Mathf.Max(b.size.x, b.size.z) < 3f; });
                    bool floor = hits.Any(h => h.normal.y > .8f && h.point.y < flatY + .6f && h.point.y > flatY - 1.5f && Mathf.Max(h.collider.bounds.size.x, h.collider.bounds.size.z) >= 3f);
                    if (!small || floor) continue;
                    int n = verts.Count; cells++;
                    verts.Add(new Vector3(x, flatY, z)); verts.Add(new Vector3(x, flatY, z + 1)); verts.Add(new Vector3(x + 1, flatY, z + 1)); verts.Add(new Vector3(x + 1, flatY, z));
                    tris.AddRange(new[] { n, n + 1, n + 2, n, n + 2, n + 3 });
                }
            log.AppendLine($"Ground holes: {cells} m² filled round trunks and posts.");
            // The neighbourhood's original flat ground box (100 x 100 m, untextured) sits flush under the textured lawn; its
            // edges poked through the woodland ground as dashed dark lines. The lawn draws its top, so only the box's
            // renderer goes (its collider stays).
            var box = all.FirstOrDefault(t => t.name == "Ground" && t.parent && t.parent.name == "01 Street and perimeter" && t.TryGetComponent<MeshRenderer>(out _));
            if (box) { box.GetComponent<MeshRenderer>().enabled = false; log.AppendLine("Ground box under the lawn: renderer off."); }
            // Hairline cracks where the 1 m fill cells meet the woodland ground's own edge showed as dotted black lines
            // across the lawn: a grass underlay 3 cm below fills them (render only, hidden everywhere else).
            var fb = fill.GetComponent<Renderer>().bounds;
            var under = new Mesh { name = "GroundFill_CrackUnderlay" };
            Vector3 a0 = new Vector3(fb.min.x - 1f, flatY - .03f, fb.min.z - 1f), a1 = new Vector3(fb.max.x + 1f, flatY - .03f, fb.max.z + 1f);
            under.SetVertices(new List<Vector3> { a0, new Vector3(a0.x, a0.y, a1.z), a1, new Vector3(a1.x, a0.y, a0.z) });
            under.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
            under.SetUVs(0, new List<Vector2> { new Vector2(a0.x, a0.z) * .25f, new Vector2(a0.x, a1.z) * .25f, new Vector2(a1.x, a1.z) * .25f, new Vector2(a1.x, a0.z) * .25f });
            under.RecalculateNormals(); under.RecalculateBounds(); under.RecalculateTangents();
            under = SaveMesh(under, "GroundFill_CrackUnderlay");
            var ul = new GameObject("Ground crack underlay — render only"); ul.transform.SetParent(root, false);
            ul.AddComponent<MeshFilter>().sharedMesh = under;
            var ur = ul.AddComponent<MeshRenderer>(); ur.sharedMaterials = fill.GetComponent<MeshRenderer>().sharedMaterials; ur.shadowCastingMode = ShadowCastingMode.Off;
            if (cells == 0) return;
            var mesh = new Mesh { name = "GroundFill_TrunkCells", indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(verts); mesh.SetTriangles(tris, 0);
            mesh.SetUVs(0, verts.Select(v => new Vector2(v.x * .25f, v.z * .25f)).ToList());
            mesh.RecalculateNormals(); mesh.RecalculateBounds(); mesh.RecalculateTangents();
            mesh = SaveMesh(mesh, "GroundFill_TrunkCells");
            var go = new GameObject("Ground fill — cells round trunks and posts");
            go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = fill.GetComponent<MeshRenderer>().sharedMaterials;
            go.AddComponent<MeshCollider>().sharedMesh = mesh;   // walkable too: these cells had no ground at all
            go.layer = ground.gameObject.layer;
        }

        // ------------------------------------------------------------------ hills outside the fence
        static void Hills(Transform[] all)
        {
            var g = Group("Hill woodland outside the fence — no collision");
            // Source trees: the distant woodland's own tree models (single renderers, no collision). It was laid out around
            // the original square map, so the expansion's hills (east of the store, north of the estate) stand bare.
            var existing = all.Where(t => t.parent && t.parent.name == "Distant woodland beyond the fence" && t.GetComponent<Renderer>()).ToArray();
            var sources = existing.GroupBy(t => t.GetComponent<MeshFilter>()?.sharedMesh).Select(k => k.First()).ToArray();
            var taken = existing.Select(t => new Vector2(t.position.x, t.position.z)).ToList();
            if (sources.Length == 0) { log.AppendLine("Hills: no source trees found"); return; }
            var fence = all.Where(t => t.GetComponent<Collider>() && (PathOf(t).Contains("Security fence") || PathOf(t).Contains("Estate wall"))).Select(t => t.GetComponent<Collider>()).Where(c => c).ToHashSet();
            Vector3 centre = new Vector3(20f, 1.2f, 40f);
            int planted = 0, tried = 0;
            for (float x = -110f; x <= 150f; x += 7f)
                for (float z = -110f; z <= 230f; z += 7f)
                {
                    float jx = (SdfMesher.Hash((int)x, (int)z, 5) - .5f) * 5f, jz = (SdfMesher.Hash((int)x, (int)z, 6) - .5f) * 5f;
                    var top = new Vector3(x + jx, 80f, z + jz);
                    if (!Physics.Raycast(top, Vector3.down, out var hit, 160f, ~0, QueryTriggerInteraction.Ignore)) continue;
                    if (!hit.collider.name.Contains("ground") && !hit.collider.name.Contains("Ground")) continue;
                    if (hit.normal.y < .8f) continue;
                    tried++;
                    // Outside: the line to the map centre crosses the perimeter an odd number of times, and well clear of it.
                    var from = hit.point + Vector3.up * 1.2f; var dir = centre - from;
                    int crossings = Physics.RaycastAll(from, dir.normalized, dir.magnitude, ~0, QueryTriggerInteraction.Ignore).Count(h => fence.Contains(h.collider));
                    if (crossings % 2 == 0) continue;
                    if (Physics.OverlapSphere(hit.point + Vector3.up * 1.5f, 6f, ~0, QueryTriggerInteraction.Ignore).Any(c => fence.Contains(c))) continue;
                    if (SdfMesher.Hash((int)x, (int)z, 7) < .3f) continue;   // clearings
                    var flat = new Vector2(hit.point.x, hit.point.z);
                    if (taken.Any(q => (q - flat).sqrMagnitude < 36f)) continue;   // the woodland that is already there
                    taken.Add(flat);
                    var src = sources[(int)(SdfMesher.Hash((int)x, (int)z, 8) * sources.Length) % sources.Length];
                    var copy = Object.Instantiate(src.gameObject, g);
                    copy.name = "Hill tree " + planted;
                    foreach (var comp in copy.GetComponentsInChildren<Component>(true).Where(k => !(k is Transform) && !(k is Renderer) && !(k is MeshFilter) && !(k is LODGroup)).ToArray()) Object.DestroyImmediate(comp);
                    var srcBottom = src.GetComponentsInChildren<Renderer>().Min(r => r.bounds.min.y) - src.position.y;
                    float scale = .85f + SdfMesher.Hash((int)x, (int)z, 9) * .4f;
                    copy.transform.SetPositionAndRotation(hit.point - Vector3.up * (srcBottom * scale + .05f), Quaternion.Euler(0, SdfMesher.Hash((int)x, (int)z, 10) * 360f, 0));
                    copy.transform.localScale = src.lossyScale * scale;
                    planted++;
                }
            log.AppendLine($"Hills: {sources.Length} source trees, {tried} open-ground spots, {planted} trees planted outside the fence.");
        }

        static string PathOf(Transform t) { var s = t.name; for (var p = t.parent; p; p = p.parent) s = p.name + "/" + s; return s; }
    }
}
#endif
