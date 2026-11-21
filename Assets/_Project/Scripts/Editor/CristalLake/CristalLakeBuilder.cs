#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ProjectHollywood.Editor.Expansion;
using ProjectHollywood.Editor.FreakwoodHills;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using L = ProjectHollywood.Gameplay.CristalLakeLayout;

namespace ProjectHollywood.Editor.CristalLake
{
    /// <summary>
    /// Builds Cristal Lake (CristalLakeLayout) from nothing into Scenes/CristalLake.unity: the ground (a heightfield with the lake
    /// sunk into it, beaches, the creek, a drawn colour map for the trail, the mud and the forest floor), the black lake with the
    /// yacht anchored out on it, the lit loop trail with its red carpet and dead string lights, the lodge and the white party's
    /// marquee, the four log cabin studios on the camp green, the boathouse and the dock, the fire tower, the ranger station,
    /// the generator shed, the VIP clearing, the tents, the creek bridge, the production trailers, the old camp gate and the
    /// dead white car, the pine woods (groves and thickets that block sight, hollow logs and porta-potties to hide in), the
    /// rusted camp fence with its four locked gates, a blue moon and fog; and the gameplay layer a receipts match reads
    /// (spawns, Interior_/Yard_ markers, doors, hiding spots, vaults, pickups, swim water). Geometry comes from the Freakwood Geo
    /// kit. Re-running rebuilds the whole scene.
    /// </summary>
    public static partial class CristalLakeBuilder
    {
        public const string ScenePath = "Assets/_Project/Scenes/CristalLake.unity";
        public const string AssetRoot = "Assets/_Project/CristalLake";
        public const string Output = "Recordings/CristalLake_2026-11-06";
        const string Mats = AssetRoot + "/Generated/Materials";
        const string Meshes = AssetRoot + "/Generated/Meshes";
        const string Textures = AssetRoot + "/Generated/Textures";

        // Root names the runtime looks for (HouseLayout, ReceiptWorldPresenter, NightLightingDirector) keep their spelling.
        const string LotsRoot = HouseLayout.LotsRoot;
        const string PerimeterRoot = "05 Woodland buffer and security perimeter";

        static Transform groundRoot, lots, gameplay, markers, perimeter, lodgeRoot, campRoot, lakeRoot, night, westRoot, woodsRoot, trailRoot;
        static System.Random rng;
        static readonly List<string> log = new List<string>();
        static int interiorCount, yardCount;

        [MenuItem("ProjectHollywood/Cristal Lake/Build Level")]
        public static void Build()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Directory.CreateDirectory(Output);
            ResetState();
            MapLandmarks.ActiveScene = L.Scene;
            PrepareFolders();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            groundRoot = Root("01 Ground, lake and creek");
            lots = Root(LotsRoot);
            gameplay = Root("03 Networked gameplay");
            markers = Root("04 Traversal checkpoints");
            perimeter = Root(PerimeterRoot);
            lodgeRoot = Root("06 The lodge and the white party");
            campRoot = Root("07 Cabin studios, boathouse and dock");
            lakeRoot = Root("08 The lake and the yacht");
            night = Root(NightLightingRules.SceneMarker);
            westRoot = Root("10 Fire tower, ranger station, generator and the clearings");
            trailRoot = Root("11 The loop trail");
            woodsRoot = Root("12 The woods");

            Materials();
            Ground();
            Lake();
            Lodge();
            PartyLawn();
            Drive();
            Production();
            Cabins();
            Boathouse();
            Yacht();
            FireTower();
            RangerStation();
            GeneratorShed();
            VipClearing();
            Tents();
            CreekBridge();
            Trail();
            Woods();
            Perimeter();
            GameplayLayer();
            Crowd();
            Lighting();
            PowerCutDressing();

            foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                if (r.sharedMaterials.Any(m => m == null)) log.Add("WARN null material on " + PathOf(r.transform));
            CreatePendingMeshes();
            AssetDatabase.SaveAssets();
            EditorSceneManager.SaveScene(scene, ScenePath);
            var scenes = EditorBuildSettings.scenes.ToList();
            if (!scenes.Any(s => s.path == ScenePath)) scenes.Add(new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
            int renderers = UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None).Length;
            var filters = UnityEngine.Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None).Where(f => f.sharedMesh).ToList();
            long Tris(Mesh m) { long n = 0; for (int i = 0; i < m.subMeshCount; i++) n += m.GetIndexCount(i) / 3; return n; }
            long tris = filters.Sum(f => Tris(f.sharedMesh));
            foreach (var g in filters.GroupBy(f => f.transform.root.name).OrderByDescending(g => g.Sum(f => Tris(f.sharedMesh))))
                log.Add($"tris by root {g.Key}: {g.Sum(f => Tris(f.sharedMesh)):N0} in {g.Count()} renderers");
            // (2026-11-09) by material too, top 25: which kind of surface the triangles go to (foliage vs bark vs buildings).
            foreach (var g in filters.Where(f => f.TryGetComponent<Renderer>(out var rr) && rr.sharedMaterial).GroupBy(f => f.GetComponent<Renderer>().sharedMaterial.name)
                .OrderByDescending(g => g.Sum(f => Tris(f.sharedMesh))).Take(25))
                log.Add($"tris by material {g.Key}: {g.Sum(f => Tris(f.sharedMesh)):N0} in {g.Count()} renderers");
            foreach (var g in filters.GroupBy(f => f.sharedMesh).OrderByDescending(g => g.Count() * Tris(g.Key)).Take(20))
                log.Add($"heavy mesh {g.Key.name}: {g.Count()} x {Tris(g.Key):N0} = {g.Count() * Tris(g.Key):N0}");
            log.Insert(0, $"Cristal Lake built: interiors {interiorCount}, yards {yardCount}, network objects {UnityEngine.Object.FindObjectsByType<Unity.Netcode.NetworkObject>(FindObjectsSortMode.None).Length}, renderers {renderers}, triangles {tris:N0}, meshes {pendingCount}, trees {treeCount}, colliders {UnityEngine.Object.FindObjectsByType<Collider>(FindObjectsSortMode.None).Length}");
            File.WriteAllLines(Output + "/build.txt", log);
            Debug.Log("[CristalLake] " + log[0]);
        }

        /// <summary>Build, save, reopen (fresh NetworkObject ids), validate and bake the players' navigation. Review shots run in a
        /// fresh process (CristalLakeValidation.Capture).</summary>
        public static void BuildAndVerify()
        {
            Build();
            FinalizeNetworkIds();
            CristalLakeValidation.Run();
            CristalLakeValidation.BakeNavigation();
        }

        public static void FinalizeNetworkIds()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var validate = typeof(Unity.Netcode.NetworkObject).GetMethod("OnValidate", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
            var all = UnityEngine.Object.FindObjectsByType<Unity.Netcode.NetworkObject>(FindObjectsSortMode.None);
            foreach (var n in all) { validate?.Invoke(n, null); EditorUtility.SetDirty(n); }
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            var hashes = all.Select(n => (uint)typeof(Unity.Netcode.NetworkObject).GetField("GlobalObjectIdHash", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public).GetValue(n)).ToList();
            int dupes = hashes.Count - hashes.Distinct().Count();
            Debug.Log($"[CristalLake] network ids: {all.Length} objects, {dupes} duplicate hashes");
            if (dupes > 0) throw new InvalidOperationException("Duplicate NetworkObject hashes: " + dupes);
        }

        static void ResetState()
        {
            flintDone.Clear(); // Materials are reset on every build; reapply their PBR maps in this build too.
            log.Clear(); interiorCount = yardCount = 0; meshNames.Clear(); matCache.Clear(); roofMaterials.Clear(); noShadowMaterials.Clear(); shadowOnlyMaterials.Clear(); pendingMeshes.Clear(); pendingCount = 0;
            guestSpawns.Clear(); hunterSpawns.Clear(); reservedDoors.Clear(); keepClear.Clear(); treeCount = 0;
            rng = new System.Random(2026_11_06);
        }

        // ---------------------------------------------------------------- folders, meshes, renderers

        static void PrepareFolders()
        {
            EnsureFolder(Mats); EnsureFolder(Textures);
            if (AssetDatabase.IsValidFolder(Meshes)) AssetDatabase.DeleteAsset(Meshes);
            EnsureFolder(Meshes);
        }

        static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder)) return;
            string parent = Path.GetDirectoryName(folder).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
        }

        static Transform Root(string name) => new GameObject(name).transform;
        static Transform Group(Transform parent, string name) { var t = new GameObject(name).transform; t.SetParent(parent, false); return t; }
        static string PathOf(Transform t) => t.parent ? PathOf(t.parent) + "/" + t.name : t.name;
        static float Rand(float a, float b) => (float)(a + rng.NextDouble() * (b - a));
        static bool Chance(double p) => rng.NextDouble() < p;

        static readonly Dictionary<string, int> meshNames = new Dictionary<string, int>();
        static readonly List<(Mesh mesh, string path)> pendingMeshes = new List<(Mesh, string)>();
        static int pendingCount;

        static Mesh Queue(Mesh mesh, string name)
        {
            string clean = new string(name.Select(c => char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : '_').ToArray());
            if (clean.Length > 70) clean = clean.Substring(0, 70);
            meshNames.TryGetValue(clean, out int count); meshNames[clean] = count + 1;
            string unique = count == 0 ? clean : clean + "_" + count;
            mesh.name = "CL_" + unique;
            pendingMeshes.Add((mesh, Meshes + "/CL_" + unique + ".asset"));
            return mesh;
        }

        static void CreatePendingMeshes()
        {
            AssetDatabase.StartAssetEditing();
            try { foreach (var (mesh, path) in pendingMeshes) AssetDatabase.CreateAsset(mesh, path); }
            finally { AssetDatabase.StopAssetEditing(); }
            pendingCount = pendingMeshes.Count;
            pendingMeshes.Clear();
        }

        /// <summary>One static renderer per material of the set (render only; collision is built separately).</summary>
        static List<GameObject> Emit(GeoSet set, Transform parent, string name, ShadowCastingMode shadows = ShadowCastingMode.On, bool receiveShadows = true)
        {
            var made = new List<GameObject>();
            foreach (var kv in set.parts)
            {
                if (kv.Value.Empty) continue;
                if (kv.Key.name == "CL_LogBark" || kv.Key.name == "CL_MossyLog") kv.Value.SwapUvAxes();
                var go = new GameObject(name + " - " + kv.Key.name.Replace("CL_", ""));
                go.transform.SetParent(parent, false);
                go.AddComponent<MeshFilter>().sharedMesh = Queue(kv.Value.ToMesh(name), name + "_" + kv.Key.name);
                var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = kv.Key;
                bool glows = kv.Key.IsKeywordEnabled("_EMISSION");
                r.shadowCastingMode = kv.Key.renderQueue >= 3000 || glows ? ShadowCastingMode.Off
                    : shadowOnlyMaterials.Contains(kv.Key) ? ShadowCastingMode.ShadowsOnly
                    : noShadowMaterials.Contains(kv.Key) ? ShadowCastingMode.Off
                    : shadows == ShadowCastingMode.On && roofMaterials.Contains(kv.Key) ? ShadowCastingMode.TwoSided : shadows;
                r.receiveShadows = receiveShadows;
                go.isStatic = true;
                made.Add(go);
            }
            set.parts.Clear();
            return made;
        }

        /// <summary>Collision boxes grouped onto one object per facing (yaw only).</summary>
        static void Colliders(Transform parent, string name, IEnumerable<(Vector3 centre, Vector3 size, Quaternion rotation)> boxes)
        {
            var groups = new Dictionary<int, Transform>();
            foreach (var (centre, size, rotation) in boxes)
            {
                if (size.x < .01f || size.y < .01f || size.z < .01f) continue;
                var e = rotation.eulerAngles;
                if (Mathf.Abs(Mathf.DeltaAngle(e.x, 0f)) > .5f || Mathf.Abs(Mathf.DeltaAngle(e.z, 0f)) > .5f) { Tilted(parent, name + " slope", centre, size, rotation); continue; }
                int key = Mathf.RoundToInt(e.y * 10f) % 3600;
                if (!groups.TryGetValue(key, out var g))
                {
                    g = Group(parent, $"{name} collision ({key / 10f:0} deg)"); g.localPosition = Vector3.zero; g.localRotation = Quaternion.Euler(0, key / 10f, 0);
                    g.gameObject.isStatic = true; groups[key] = g;
                }
                var box = g.gameObject.AddComponent<BoxCollider>();
                box.center = Quaternion.Inverse(g.localRotation) * centre; box.size = size;
            }
        }

        static void Collider(Transform parent, string name, Vector3 centre, Vector3 size, float yaw = 0f)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(centre, Quaternion.Euler(0, yaw, 0));
            go.AddComponent<BoxCollider>().size = size; go.isStatic = true;
        }

        /// <summary>A box collider at any rotation (stair ramps, fallen trunks).</summary>
        static void Tilted(Transform parent, string name, Vector3 centre, Vector3 size, Quaternion rotation)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(centre, rotation);
            go.AddComponent<BoxCollider>().size = size; go.isStatic = true;
        }

        // ---------------------------------------------------------------- materials

        static readonly Dictionary<string, Material> matCache = new Dictionary<string, Material>();

        /// <summary>A URP Lit material saved under CristalLake/Generated (refilled on re-runs).</summary>
        static Material Mat(string name, Color color, float smoothness = .3f, float metallic = 0f, Texture albedo = null, Texture normal = null,
            Color? emission = null, float normalScale = 1f, float cutout = 0f)
        {
            if (matCache.TryGetValue(name, out var cached) && cached) return cached;
            string path = Mats + "/CL_" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            if (!m) { m = new Material(lit); AssetDatabase.CreateAsset(m, path); }
            m.shader = lit;
            m.SetColor("_BaseColor", color); m.SetFloat("_Smoothness", smoothness); m.SetFloat("_Metallic", metallic);
            m.SetTexture("_BaseMap", albedo); m.SetTextureScale("_BaseMap", Vector2.one);
            if (normal) { m.SetTexture("_BumpMap", normal); m.SetFloat("_BumpScale", normalScale); m.EnableKeyword("_NORMALMAP"); }
            else { m.SetTexture("_BumpMap", null); m.DisableKeyword("_NORMALMAP"); }
            // (Flint() adds these back for materials that take a Flint PBR set.)
            m.SetTexture("_MetallicGlossMap", null); m.DisableKeyword("_METALLICSPECGLOSSMAP"); m.SetTexture("_OcclusionMap", null); m.DisableKeyword("_OCCLUSIONMAP");
            if (emission.HasValue)
            {
                m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", emission.Value);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            else { m.DisableKeyword("_EMISSION"); m.SetColor("_EmissionColor", Color.black); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack; }
            if (cutout > 0f)
            {
                m.SetFloat("_AlphaClip", 1f); m.SetFloat("_Cutoff", cutout); m.EnableKeyword("_ALPHATEST_ON");
                m.SetFloat("_Cull", 0f); m.renderQueue = 2450; m.SetOverrideTag("RenderType", "TransparentCutout");
            }
            else { m.SetFloat("_AlphaClip", 0f); m.DisableKeyword("_ALPHATEST_ON"); m.SetFloat("_Cull", 2f); }
            if (color.a < .99f && cutout <= 0f)
            {
                m.SetFloat("_Surface", 1); m.SetFloat("_Blend", 0); m.SetFloat("_ZWrite", 0);
                m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.renderQueue = 3000; m.SetOverrideTag("RenderType", "Transparent");
                m.SetShaderPassEnabled("ShadowCaster", false);
            }
            else
            {
                m.SetFloat("_Surface", 0); m.SetFloat("_ZWrite", 1); m.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.SetFloat("_SrcBlend", (float)BlendMode.One); m.SetFloat("_DstBlend", (float)BlendMode.Zero);
                if (cutout <= 0f) { m.renderQueue = -1; m.SetOverrideTag("RenderType", "Opaque"); }
                m.SetShaderPassEnabled("ShadowCaster", true);
            }
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return matCache[name] = m;
        }

        /// <summary>A texture from one of the project's Flint PBR sets (normal maps imported as such).</summary>
        static Texture2D Tex(string folder, string suffix)
        {
            if (!Directory.Exists(folder)) return null;
            var file = Directory.GetFiles(folder, "*" + suffix + ".*").FirstOrDefault(f => !f.EndsWith(".meta"));
            if (file == null) return null;
            file = file.Replace('\\', '/');
            if (suffix.Contains("Normal") && AssetImporter.GetAtPath(file) is TextureImporter ti && ti.textureType != TextureImporterType.NormalMap)
            { ti.textureType = TextureImporterType.NormalMap; ti.SaveAndReimport(); }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(file);
        }

        static Material Existing(string path) => AssetDatabase.LoadAssetAtPath<Material>(path) ?? throw new InvalidOperationException("Missing material " + path);

        /// <summary>A texture drawn once into CristalLake/Generated/Textures (kept on re-runs: delete the PNG to redraw).</summary>
        static Texture2D Sheet(string name, int w, int h, Func<Color[]> draw, bool repeat, bool alpha = false)
        {
            string path = Textures + "/CL_" + name + ".png";
            if (!File.Exists(path))
            {
                var tex = new Texture2D(w, h, alpha ? TextureFormat.RGBA32 : TextureFormat.RGB24, false);
                tex.SetPixels(draw()); File.WriteAllBytes(path, tex.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(path);
            }
            if (AssetImporter.GetAtPath(path) is TextureImporter ti)
            {
                var wrap = repeat ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
                if (ti.wrapMode != wrap || ti.maxTextureSize != 2048 || ti.anisoLevel != 4 || ti.alphaIsTransparency != alpha || ti.textureCompression != TextureImporterCompression.CompressedHQ)
                {
                    ti.wrapMode = wrap; ti.maxTextureSize = 2048; ti.anisoLevel = 4; ti.mipmapEnabled = true; ti.filterMode = FilterMode.Trilinear;
                    ti.alphaIsTransparency = alpha; ti.textureCompression = TextureImporterCompression.CompressedHQ;
                    ti.SaveAndReimport();
                }
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 2147483647);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xFFFFFF) / 16777215f;
            }
        }

        const string ExtTex = "Assets/_Project/MansionExterior20261019/Textures/", WpTex = "Assets/_Project/WhiteParty/Textures/", ApTex = "Assets/_Project/AfterParty/Textures/";

        // Buildings.
        static Material floorBoards, deckBoards;
        static Material logWall, logEnd, planks, wetPlanks, deckPlanks, shingle, fieldStone, chinking, glass, frame, iron, gold, platinum, brass, steel, rust;
        static Material whitePaint, blackPaint, cream, plaster, ceilingWood, rugRed, leather, whiteLeather, canvas, glowWarm, glowDead, glowRed, glowPink, glowScreen, lanternGlow;
        // Ground and the woods.
        static Material bark, needles, needlesFar, undergrowth, moss, wetMud, redCarpet, velvet, chainLink, signPaint, signBoard;

        static void Materials()
        {
            logWall = Mat("LogWall", new Color(1f, .98f, .95f), .22f, 0f, Sheet("LogWall_v1", 512, 512, LogWallPixels, true));
            logEnd = Flint(Mat("LogEnds", new Color(.48f, .4f, .35f), .2f), "Wood095");
            chinking = Mat("Chinking", new Color(.42f, .4f, .36f), .1f);
            planks = Flint(Mat("WeatheredPlanks", new Color(.5f, .47f, .46f), .26f), "Wood095", normalScale: .8f);
            floorBoards = Flint(Mat("FloorBoards", new Color(.83f, .79f, .74f), .3f), "WoodFloor054", normalScale: .7f);
            deckBoards = Flint(Mat("DeckBoards", new Color(.92f, .88f, .84f), .24f), "WoodSiding006", tiling: 2f);
            // Only the carpet, the dock and the mud are wet.
            wetPlanks = Flint(Mat("WetDockPlanks", new Color(.32f, .28f, .25f), .72f), "Wood095", contrast: .6f);
            deckPlanks = Flint(Mat("TeakDeck", new Color(.5f, .39f, .3f), .55f), "Wood095");
            shingle = Flint(Mat("CedarShingles", new Color(.42f, .34f, .3f), .22f), "RoofingTiles014B");
            fieldStone = Flint(Mat("FieldStone", new Color(.78f, .76f, .72f), .22f), "Cobblestone001");
            glass = Mat("WindowGlass", new Color(.08f, .11f, .14f, .42f), .95f);
            frame = Mat("BlackFrame", new Color(.05f, .045f, .04f), .4f);
            iron = Flint(Mat("BlackIron", new Color(.03f, .03f, .034f), .35f, .55f), "Metal055B", albedo: false);
            gold = Mat("GoldRecord", new Color(1f, .78f, .38f), .82f, 1f);
            platinum = Mat("PlatinumRecord", new Color(.86f, .88f, .92f), .86f, 1f);
            brass = Mat("Brass", new Color(.86f, .66f, .34f), .6f, .9f);
            steel = Flint(Mat("GalvanisedSteel", new Color(.32f, .33f, .35f), .45f, .35f), "Metal055B", albedo: false);
            rust = Flint(Mat("RustedSteel", new Color(.7f, .55f, .45f), .3f, .2f), "Rust001");
            whitePaint = Mat("WhitePaint", new Color(.86f, .86f, .84f), .55f);
            blackPaint = Mat("BlackEnamel", new Color(.02f, .02f, .024f), .6f, .2f);
            cream = Mat("CreamPaint", new Color(.8f, .74f, .6f), .3f);
            plaster = Flint(Mat("PineBoardInterior", new Color(.72f, .69f, .65f), .18f), "Wood095");
            ceilingWood = Flint(Mat("CeilingBoards", new Color(.56f, .52f, .47f), .15f), "Wood095");
            rugRed = Mat("WoolRug", new Color(.48f, .12f, .09f), .04f, 0f, Sheet("WovenRug_v1", 256, 256, WovenRugPixels, true), null);
            leather = Flint(Mat("BrownLeather", new Color(.22f, .12f, .07f), .45f), "AIGenLeather001", albedo: false, tiling: 4f);
            whiteLeather = Flint(Mat("WhiteLeather", new Color(.86f, .84f, .8f), .5f), "AIGenLeather001", albedo: false, tiling: 4f);
            canvas = CanvasMaterial("MarqueeCanvas", new Color(.8f, .79f, .77f));   // welded panels, stitching, weave (CristalLakeBuilder.Canvas.cs); was a flat .86 white
            glowWarm = Mat("BulbWarm", new Color(1f, .82f, .55f), .3f, 0f, null, null, new Color(2.2f, 1.4f, .65f));
            glowDead = Mat("BulbDead", new Color(.08f, .07f, .06f), .9f);
            // Oil and battery lanterns: they stay lit when Diddy cuts the camp's power (GeneratorRules).
            lanternGlow = Mat("LanternFlame", new Color(1f, .74f, .42f), .3f, 0f, null, null, new Color(2.4f, 1.4f, .55f));
            glowRed = Mat("RecordingLight", new Color(1f, .1f, .08f), .4f, 0f, null, null, new Color(6f, .2f, .15f));
            glowPink = Mat("YachtPink", new Color(1f, .45f, .7f), .4f, 0f, null, null, new Color(2.4f, .5f, 1.3f));
            glowScreen = Mat("ScreenGlow", new Color(.5f, .6f, .8f), .8f, 0f, null, null, new Color(.35f, .45f, .7f));
            ExteriorMaterials();

            bark = NaturalPineBark();
            var foliage = Tex(ExtTex + "Foliage001", "_Color");
            needles = NeedleMaterial("PineNeedles", new Color(.2f, .2f, .19f));   // drawn fir sprigs (CristalLakeBuilder.Needles.cs), was a leaf-pile photo
            needlesFar = Mat("PineNeedlesFar", new Color(.06f, .085f, .07f), .02f);
            undergrowth = Mat("Undergrowth", new Color(.1f, .135f, .085f), .04f, 0f, foliage, Tex(ExtTex + "Foliage001", "_NormalGL"));
            logBark = NaturalBarkMaterial("LogBark", new Color(.9f, .88f, .84f));
            moss = NaturalBarkMaterial("MossyLog", new Color(.68f, .75f, .56f));
            wetMud = Flint(Mat("WetMud", new Color(.11f, .09f, .07f), .78f), "Ground068", normalScale: .8f, contrast: .5f);
            // The red carpet: a deep wet red, near enough to a trail of blood (the photo is already a deep red).
            redCarpet = Mat("WetRedCarpet", new Color(.5f, .06f, .07f), .62f, 0f, Tex(WpTex + "Carpet001", "_Color"), Tex(WpTex + "Carpet001", "_NormalGL"), null, .5f);
            velvet = Mat("VelvetRope", new Color(.36f, .02f, .04f), .35f);
            chainLink = Mat("ChainLinkFence", new Color(.5f, .48f, .45f), .4f, .5f, Sheet("ChainLink_v1", 256, 256, ChainLinkPixels, true, true), null, null, 1f, .5f);
            signPaint = Mat("SignPaint", new Color(.84f, .76f, .56f), .3f);
            signBoard = Flint(Mat("SignBoard", new Color(.15f, .11f, .085f), .3f), "Wood095");
            ModelMaterials();
        }

        // Horizontal logs about 28 cm high: a rounded light band down each log, dark chinking between, grain streaks and knots.
        static Color[] LogWallPixels()
        {
            const int n = 512; var px = new Color[n * n];
            const int rows = 8;   // the texture repeats every 2.24 m (tile), so 8 logs of 28 cm
            for (int y = 0; y < n; y++)
            {
                float row = y / (float)n * rows; int log = Mathf.FloorToInt(row); float v = row - log;
                float round = Mathf.Sin(v * Mathf.PI);
                for (int x = 0; x < n; x++)
                {
                    float u = x / (float)n;
                    float grain = Mathf.PerlinNoise(u * 3f + log * 7.1f, v * 22f + log * 3.3f) * .5f + Mathf.PerlinNoise(u * 40f + log, v * 4f) * .2f;
                    float knot = Hash(x / 40, log, 11) > .93f ? Mathf.Clamp01(1f - Mathf.Abs(u * 12.8f % 1f - .5f) * 6f) * Mathf.Clamp01(1f - Mathf.Abs(v - .5f) * 4f) : 0f;
                    float tone = .5f + round * .38f + grain * .22f - knot * .3f + (Hash(log, 3, 5) - .5f) * .12f;
                    var c = new Color(.62f, .47f, .33f) * tone;
                    if (v < .07f || v > .93f) c = new Color(.13f, .12f, .1f);   // chinking
                    c.a = 1f; px[y * n + x] = c;
                }
            }
            return px;
        }

        // Woven kilim/diamond rug pattern so large interior carpets read as rich textile rather than a flat slab.
        static Color[] WovenRugPixels()
        {
            const int n = 256; var px = new Color[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (x / (float)n * 8f) % 1f, v = (y / (float)n * 8f) % 1f;
                    float du = Mathf.Abs(u - .5f), dv = Mathf.Abs(v - .5f);
                    float d = du + dv;
                    bool goldMotif = Mathf.Abs(d - .34f) < .045f || (du < .08f && dv < .08f);
                    bool darkLine = Mathf.Abs(d - .52f) < .03f;
                    float weave = ((x + y) % 2 == 0 ? .04f : -.04f) + (Hash(x, y, 73) - .5f) * .06f;
                    Color baseCol = goldMotif ? new Color(.84f, .68f, .42f) : darkLine ? new Color(.48f, .38f, .34f) : new Color(.94f, .9f, .86f);
                    baseCol += new Color(weave, weave, weave, 0f);
                    baseCol.a = 1f;
                    px[y * n + x] = baseCol;
                }
            return px;
        }

        // Chain-link diamonds of galvanised wire, cut out (alpha) between the wires.
        static Color[] ChainLinkPixels()
        {
            const int n = 256; var px = new Color[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = x / (float)n * 4f, v = y / (float)n * 4f;
                    float a = Mathf.Abs((u + v) % 1f - .5f), b = Mathf.Abs((u - v + 8f) % 1f - .5f);
                    float wire = Mathf.Max(Mathf.Clamp01(1f - a * 22f), Mathf.Clamp01(1f - b * 22f));
                    float rustSpot = Mathf.PerlinNoise(x * .05f, y * .05f);
                    var c = Color.Lerp(new Color(.62f, .62f, .6f), new Color(.45f, .3f, .2f), rustSpot * .7f);
                    c.a = wire > .3f ? 1f : 0f; px[y * n + x] = c;
                }
            return px;
        }

        // ---------------------------------------------------------------- lighting: a blue moon, fog off the water

        static void Lighting()
        {
            ProjectSetup.SetupSceneLightingAndCamera("Cristal Lake overview camera", new Vector3(-40, 70, -140));
            var camera = Camera.main; camera.transform.LookAt(new Vector3(0, 0, 10)); camera.farClipPlane = 420;
            var moon = GameObject.Find("Directional Light").GetComponent<Light>();
            moon.name = "Moonlight"; moon.transform.SetParent(night, true);
            // A low moon in the south-south-west: looking out over the lake from the lodge, it hangs over the water.
            moon.transform.rotation = Quaternion.Euler(34f, 18f, 0f);
            moon.color = new Color(.8f, .83f, .9f); moon.intensity = .46f;   // NightLightingDirector multiplies by its moon gain (colour 2026-11-09: was .66/.75/.97, the whole level read "blue shaded")
            moon.shadows = LightShadows.Soft; moon.shadowStrength = .86f; moon.shadowBias = .06f; moon.shadowNormalBias = .5f;
            RenderSettings.sun = moon;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(.26f, .27f, .3f); RenderSettings.ambientEquatorColor = new Color(.2f, .2f, .215f);
            RenderSettings.ambientGroundColor = new Color(.12f, .12f, .13f);
            RenderSettings.ambientIntensity = 1f; RenderSettings.reflectionIntensity = .25f;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            // Fog off the lake: blue-black, thick enough to swallow the far shore and the woods, thin enough to read the trail.
            // (Scarier, 2026-11-07: .0145 -> .019. Inside the 18 m a guest sees Diddy at, it costs 4% of contrast; at 40 m the woods
            // are half gone and the far shore is a shape in the murk. Greyer and a touch green rather than clean blue.)
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared; RenderSettings.fogDensity = .019f;
            RenderSettings.fogColor = new Color(.13f, .138f, .145f);   // moonlit haze: trunks silhouette against it (was .085/.1/.135, black on black)
            NightSky();
            camera.clearFlags = CameraClearFlags.Skybox; camera.backgroundColor = RenderSettings.fogColor; camera.allowHDR = true;
            if (!camera.TryGetComponent<UniversalAdditionalCameraData>(out var data)) data = camera.gameObject.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = true; data.requiresDepthTexture = true;
            var volume = night.gameObject.AddComponent<Volume>(); volume.isGlobal = true; volume.priority = 100; volume.sharedProfile = NightGrade();
            // Indoors a lighter grade takes over as the view goes inside (IndoorGradeVolume follows the indoor blend).
            var indoor = new GameObject(IndoorGradeName); indoor.transform.SetParent(night, false);
            var indoorVolume = indoor.AddComponent<Volume>(); indoorVolume.isGlobal = true; indoorVolume.priority = 101; indoorVolume.weight = 0f;
            indoorVolume.sharedProfile = IndoorGrade(); indoor.AddComponent<IndoorGradeVolume>();
            LakeMist();
        }

        public const string IndoorGradeName = "Indoor grade";

        /// <summary>The rooms' grade: lamp warmth back, softer contrast, a lighter vignette; grain and bloom carry on from the night.</summary>
        static VolumeProfile IndoorGrade()
        {
            string path = AssetRoot + "/Generated/CL_IndoorGrade.asset";
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (!profile) { profile = ScriptableObject.CreateInstance<VolumeProfile>(); AssetDatabase.CreateAsset(profile, path); }
            foreach (var c in profile.components.ToArray()) UnityEngine.Object.DestroyImmediate(c, true);
            profile.components.Clear();
            T Add<T>() where T : VolumeComponent { var c = profile.Add<T>(false); c.name = typeof(T).Name; AssetDatabase.AddObjectToAsset(c, profile); return c; }
            var color = Add<ColorAdjustments>(); color.postExposure.Override(.95f); color.contrast.Override(8f); color.saturation.Override(-5f);
            var wb = Add<WhiteBalance>(); wb.temperature.Override(-2f); wb.tint.Override(0f);
            var split = Add<SplitToning>(); split.shadows.Override(new Color(.5f, .5f, .5f)); split.highlights.Override(new Color(.5f, .5f, .5f)); split.balance.Override(0f);
            var lgg = Add<LiftGammaGain>(); lgg.lift.Override(new Vector4(1f, 1f, 1f, 0f)); lgg.gain.Override(new Vector4(1.02f, 1f, 1f, 0f));
            var vignette = Add<Vignette>(); vignette.intensity.Override(.27f); vignette.smoothness.Override(.48f);
            EditorUtility.SetDirty(profile);
            return profile;
        }

        /// <summary>Mist lying on the lake, drifting (the Detroit ground-mist volume shader: depth-clipped, densest at the water,
        /// feathered at its edges, warmed round the nearest lamps). Its top stays under the yacht's deck and the box stops short of
        /// the boathouse, so no room has mist in it; the dock, the swim and the yacht's hull stand in it.</summary>
        static void LakeMist()
        {
            var shader = Shader.Find("ProjectHollywood/Detroit drifting ground mist");
            if (!shader) { log.Add("WARN no ground mist shader"); return; }
            var centre = new Vector3(0f, (L.WaterY + 1.2f) * .5f, 0f); var size = new Vector3(L.LakeA * 2f + 4f, 1.2f - L.WaterY, 82f);
            string path = Mats + "/CL_LakeMist.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material) { material = new Material(shader); AssetDatabase.CreateAsset(material, path); } else material.shader = shader;
            material.SetVector("_VolumeMin", centre - size * .5f); material.SetVector("_VolumeMax", centre + size * .5f);
            // Subtle moonlit mist matching the water's luminance (bright chalky mist made clear noise troughs read as black potholes).
            material.SetFloat("_Density", .15f); material.SetColor("_FogColor", new Color(.24f, .26f, .29f));
            var lamps = UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Where(l => l.type == LightType.Point)
                .OrderBy(l => Vector2.Distance(new Vector2(l.transform.position.x, l.transform.position.z), new Vector2(Mathf.Clamp(l.transform.position.x, -size.x * .5f, size.x * .5f), Mathf.Clamp(l.transform.position.z, -size.z * .5f, size.z * .5f))))
                .Take(8).ToArray();
            for (int i = 0; i < 8; i++) { Vector4 p = i < lamps.Length ? (Vector4)lamps[i].transform.position : Vector4.zero; p.w = i < lamps.Length ? .45f : 0f; material.SetVector("_Lamp" + i, p); }
            EditorUtility.SetDirty(material);
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube); go.name = "Drifting lake mist";
            UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(night, false); go.transform.position = centre; go.transform.localScale = size; go.layer = 1;
            var renderer = go.GetComponent<MeshRenderer>(); renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off; renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        static void NightSky()
        {
            var source = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/DetroitHorror/OvercastNightSky.mat");
            if (!source) { log.Add("WARN no night sky material"); return; }
            string path = Mats + "/CL_LakeNightSky.mat";
            var sky = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!sky) { sky = new Material(source); AssetDatabase.CreateAsset(sky, path); } else sky.shader = source.shader;
            // The lake's own clouds: banks with clear sky between, moonlit edges (Shaders/LakeNightSky.shader; Detroit's drew smoke swirls).
            var lakeSky = Shader.Find("ProjectHollywood/Lake night sky"); if (lakeSky) sky.shader = lakeSky; else log.Add("WARN no lake sky shader");
            sky.SetColor("_Zenith", new Color(.008f, .01f, .016f)); sky.SetColor("_Horizon", new Color(.045f, .05f, .058f));
            // No city: a faint cold glow low over the trees instead of sodium.
            sky.SetColor("_GlowColor", new Color(.035f, .037f, .042f)); sky.SetFloat("_GlowHeight", 12f); sky.SetVector("_GlowDirection", new Vector4(0, 0, -1, 0));
            sky.SetFloat("_CloudCover", .55f); sky.SetColor("_CloudColor", new Color(.09f, .092f, .098f)); sky.SetFloat("_CloudSpeed", .003f);
            sky.SetFloat("_Stars", .32f); sky.SetFloat("_MoonBrightness", 2.6f); sky.SetFloat("_MoonSize", 2.8f);
            sky.SetColor("_MoonColor", new Color(.9f, .92f, .95f));
            // A ragged line of pines all round the horizon.
            sky.SetFloat("_RidgeHeight", 3.2f); sky.SetFloat("_RidgePeak", 1.2f); sky.SetFloat("_RidgeLights", 0f);
            sky.SetVector("_MoonDirection", -RenderSettings.sun.transform.forward);
            EditorUtility.SetDirty(sky);
            RenderSettings.skybox = sky;
        }

        // Cold and contrasty, with bloom for the bulbs, the yacht and the recording lights. It folds into the LUT except bloom.
        // Scarier (2026-11-07): most of the colour drained (the party's warm bulbs read as islands, not a festival), a green cast
        // in the shadows, harder contrast, a heavier vignette and fine film grain. Exposure is left alone: the first night pass
        // showed darker is not scarier, it is just unreadable.
        static VolumeProfile NightGrade()
        {
            string path = AssetRoot + "/Generated/CL_NightGrade.asset";
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (!profile) { profile = ScriptableObject.CreateInstance<VolumeProfile>(); AssetDatabase.CreateAsset(profile, path); }
            foreach (var c in profile.components.ToArray()) UnityEngine.Object.DestroyImmediate(c, true);
            profile.components.Clear();
            T Add<T>() where T : VolumeComponent { var c = profile.Add<T>(false); c.name = typeof(T).Name; AssetDatabase.AddObjectToAsset(c, profile); return c; }
            var tone = Add<Tonemapping>(); tone.mode.Override(TonemappingMode.ACES);
            var bloom = Add<Bloom>(); bloom.threshold.Override(.95f); bloom.intensity.Override(.42f); bloom.scatter.Override(.68f);
            var color = Add<ColorAdjustments>(); color.postExposure.Override(.8f); color.contrast.Override(13f); color.saturation.Override(-15f);
            var wb = Add<WhiteBalance>(); wb.temperature.Override(-2f); wb.tint.Override(-2f);
            var split = Add<SplitToning>(); split.shadows.Override(new Color(.47f, .5f, .5f)); split.highlights.Override(new Color(.52f, .51f, .49f)); split.balance.Override(-10f);
            var lgg = Add<LiftGammaGain>(); lgg.gain.Override(new Vector4(1.02f, 1f, 1f, 0f)); lgg.lift.Override(new Vector4(1f, 1f, 1.004f, 0f));   // cold blacks (a lift offset of even .02 washes the whole frame grey)
            var vignette = Add<Vignette>(); vignette.intensity.Override(.36f); vignette.smoothness.Override(.5f);
            var grain = Add<FilmGrain>(); grain.type.Override(FilmGrainLookup.Medium3); grain.intensity.Override(.22f); grain.response.Override(.85f);
            EditorUtility.SetDirty(profile);
            return profile;
        }

        // ---------------------------------------------------------------- gameplay layer

        static readonly List<Vector3> guestSpawns = new List<Vector3>();
        static readonly List<(Vector3 at, float yaw)> hunterSpawns = new List<(Vector3, float)>();
        static readonly List<Vector3> reservedDoors = new List<Vector3>();

        static void GameplayLayer()
        {
            // Diddy starts on the porch, the camp green, the boathouse yard or by the fire tower; the match picks one far from guests.
            hunterSpawns.Add((new Vector3(0f, L.LodgeFloor + .08f, 67.2f), 180f));
            hunterSpawns.Add((new Vector3(78f, .1f, -14f), 270f));
            hunterSpawns.Add((new Vector3(-14f, .1f, -56f), 0f));
            hunterSpawns.Add((new Vector3(-80f, .1f, -10f), 90f));
            if (hunterSpawns.Count == 0 || guestSpawns.Count == 0) throw new InvalidOperationException($"Spawns missing: {hunterSpawns.Count} hunter, {guestSpawns.Count} guest");
            for (int i = 0; i < hunterSpawns.Count; i++) hunterSpawns[i] = (Settle(hunterSpawns[i].at), hunterSpawns[i].yaw);
            for (int i = 0; i < guestSpawns.Count; i++) guestSpawns[i] = Settle(guestSpawns[i]);
            var match = ProjectSetup.CreateSceneMatchStateAndHud(hunterSpawns.Select(h => h.at).ToArray(), guestSpawns.ToArray());
            for (int i = 0; i < match.hunterSpawnPoints.Length; i++) match.hunterSpawnPoints[i].rotation = Quaternion.Euler(0, hunterSpawns[i].yaw, 0);
            foreach (var s in match.hunterSpawnPoints.Concat(match.survivorSpawnPoints)) Marker("Spawn_" + s.name, s.position);
            // Route checkpoints the validation walks to: the gates, round the trail, the clearings.
            foreach (var gate in L.Gates) { var inward = -gate; inward.y = 0; Marker("Gate_" + gate, Settle(gate + inward.normalized * 3.5f)); }
            for (int a = 0; a < 360; a += 30) Marker("Trail_" + a, Settle(L.Trail(a)));
            foreach (var c in L.Clearings) Marker("Clearing_" + c.name.Replace(" ", "_"), Settle(c.centre + new Vector3(c.radius * .6f, 0f, -c.radius * .6f)));
            Marker("Camp_green", Settle(new Vector3(77f, 0f, 12f))); Marker("Lodge_drive", Settle(new Vector3(0f, 0f, 100f)));
            Marker("Dock_end", new Vector3(0f, L.DockY + .08f, -25.2f)); Marker("Yacht_deck", L.OnYacht(-8f, L.YachtDeck + .08f, 0f));
            Marker("Yacht_platform", L.OnYacht(-L.YachtLength * .5f - 1.2f, L.YachtPlatform + .08f, 0f));
            Marker("Tower_deck", new Vector3(L.FireTower.x + .6f, L.TowerDeck + .08f, L.FireTower.z + .6f));
            Marker("Creek_bridge", Settle(new Vector3(55f, 0f, -31f)));
            foreach (Transform m in markers)
            {
                if (!(m.name.StartsWith("Door") || m.name.StartsWith("LockerExit"))) continue;
                Physics.SyncTransforms();
                if (Physics.Raycast(m.position + Vector3.up * .9f, Vector3.down, out var hit, 2f, ~0, QueryTriggerInteraction.Ignore))
                    m.position = hit.point + Vector3.up * .07f;
            }
        }

        /// <summary>A ground point raised onto whatever collision is under it (the terrain is not flat).</summary>
        static Vector3 Settle(Vector3 p, float above = .08f)
        {
            Physics.SyncTransforms();
            if (Physics.Raycast(new Vector3(p.x, p.y + 2.5f, p.z), Vector3.down, out var hit, 6f, ~0, QueryTriggerInteraction.Ignore)) return hit.point + Vector3.up * above;
            return new Vector3(p.x, Height(p.x, p.z) + above, p.z);
        }

        static Transform Marker(string name, Vector3 world) => ExpansionKit.Marker(markers, name, world);

        /// <summary>A receipt marker inside a building (Interior_n): the match uses up to 16 of each kind.</summary>
        static void InteriorMarker(Vector3 world) { if (interiorCount < 16) Marker("Interior_" + ++interiorCount, world + Vector3.up * .08f); else log.Add("NOTE interior marker past 16 at " + world); }
        static void YardMarker(Vector3 world) { if (yardCount < 16) Marker("Yard_" + ++yardCount, Settle(world)); else log.Add("NOTE yard marker past 16 at " + world); }

        static WorldItemPickup Pickup(string name, PickupItemType type, Vector3 at)
        {
            var p = ProjectSetup.CreateSceneItemPickup(name, type, at); p.transform.SetParent(gameplay, true); return p;
        }

        /// <summary>A point light. The camp's practicals were authored too dim for a map with no streetlights (2026-11-06 review):
        /// every one is lit twice as bright and reaches 40% further than the number given.</summary>
        static Light PointLight(Transform parent, string name, Vector3 world, Color color, float intensity, float range, bool shadows = false)
        {
            var l = ExpansionKit.Light(parent, name, Vector3.zero, color, intensity * 2f, range * 1.4f, LightType.Point, shadows);
            l.transform.position = world; return l;
        }

        /// <summary>Tags a light the camp's power cut leaves on (a lantern, a fire, the yacht, a car's battery).</summary>
        static Light OffGrid(Light light) { light.gameObject.AddComponent<OffGridLight>(); return light; }

        /// <summary>The glowing things on the mains (string bulbs, lit windows, screens, the chandelier) go dark with a power cut:
        /// every renderer drawn in one of those materials, except the yacht's (its own generator) and the dead car's (battery).</summary>
        static void PowerCutDressing()
        {
            var mains = new HashSet<Material> { glowWarm, glowScreen, LitBlind(), Mat("LitWindow", new Color(1f, .72f, .42f), .9f, 0f, null, null, new Color(1.6f, .95f, .45f)),
                Mat("Crystal", new Color(1f, .95f, .85f), .95f, 0f, null, null, new Color(2.6f, 2.2f, 1.6f)),
                Mat("LampShade", new Color(.85f, .75f, .58f), .2f, 0f, null, null, new Color(.55f, .38f, .18f)),
                Mat("BankerGreen", new Color(.05f, .3f, .14f), .9f, 0f, null, null, new Color(.05f, .35f, .12f)) };
            var list = new List<Renderer>(); var glow = new List<Color>();
            foreach (var r in UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                var m = r.sharedMaterial;
                if (m == null || !mains.Contains(m)) continue;
                if (PathOf(r.transform).Contains("The yacht") || PathOf(r.transform).Contains("The lodge drive")) continue;
                list.Add(r); glow.Add(m.GetColor("_EmissionColor"));
                log.Add($"power cut dresses {PathOf(r.transform)} ({m.name})");
            }
            var go = new GameObject("Power cut dressing (mains glow)"); go.transform.SetParent(night, false);
            var dressing = go.AddComponent<PowerCutDressing>();
            dressing.renderers = list.ToArray(); dressing.emission = glow.ToArray();
            log.Add($"power cut dressing: {list.Count} glowing renderers on the mains");
        }

        static Light SpotLight(Transform parent, string name, Vector3 world, Vector3 aim, Color color, float intensity, float range, float angle)
        {
            var l = ExpansionKit.Light(parent, name, Vector3.zero, color, intensity, range, LightType.Spot, false, angle);
            l.transform.position = world; l.transform.rotation = Quaternion.LookRotation(aim); return l;
        }

        /// <summary>The nearest point (rings out to 2.5 m) where a player stands on floor without touching anything.</summary>
        static Vector3 FreeFloor(Vector3 near)
        {
            Physics.SyncTransforms();
            for (float r = 0f; r <= 2.51f; r += .25f)
                for (int i = 0; i < (r == 0f ? 1 : 16); i++)
                {
                    var c = near + Quaternion.Euler(0, i * 22.5f, 0) * Vector3.forward * r;
                    if (!Physics.Raycast(c + Vector3.up * 1.2f, Vector3.down, out var hit, 2.4f, ~0, QueryTriggerInteraction.Ignore)) continue;
                    var feet = hit.point + Vector3.up * .04f;
                    if (Mathf.Abs(feet.y - near.y) < .6f && GameplayPhysics.CanOccupy(feet, 1.8f, .42f, null)) return feet;
                }
            log.Add("WARN no free floor near " + near);
            return near;
        }

        // World lettering: the project's depth-tested one-sided text shader.
        static Material signTextMat;
        static TextMesh SignText(Transform parent, string text, Vector3 world, float yaw, float characterSize, Color color, float pitch = 0f)
        {
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (!signTextMat)
            {
                string path = Mats + "/CL_SignText.mat";
                var shader = Shader.Find("ProjectHollywood/World sign text") ?? throw new InvalidOperationException("World sign text shader missing");
                signTextMat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (!signTextMat) { signTextMat = new Material(shader); AssetDatabase.CreateAsset(signTextMat, path); }
                signTextMat.shader = shader; signTextMat.mainTexture = font.material.mainTexture; signTextMat.color = Color.white; EditorUtility.SetDirty(signTextMat);
            }
            var go = new GameObject("Sign text: " + text);
            go.transform.SetParent(parent, false); go.transform.SetPositionAndRotation(world, Quaternion.Euler(pitch, yaw, 0));
            var mesh = go.AddComponent<TextMesh>();
            mesh.text = text; mesh.font = font; mesh.fontSize = 64; mesh.characterSize = characterSize; mesh.anchor = TextAnchor.MiddleCenter;
            mesh.alignment = TextAlignment.Center; mesh.color = color;
            var r = go.GetComponent<MeshRenderer>(); r.sharedMaterial = signTextMat; r.shadowCastingMode = ShadowCastingMode.Off;
            go.isStatic = true;
            ProjectHollywood.Gameplay.WorldTypography.Apply(mesh);
            return mesh;
        }

        // ---------------------------------------------------------------- shared pieces: doors, hiding spots, vaults

        /// <summary>A networked plank door in a doorway: hinged at <paramref name="hinge"/>, the leaf running <paramref name="along"/>
        /// across the opening and swinging open toward <paramref name="swingToward"/>.</summary>
        static DoorInteractable Door(string name, Vector3 hinge, Vector3 along, float width, float height, Vector3 swingToward,
            string markerName = null, Vector3? outside = null, bool glazed = false)
        {
            along.y = 0; along.Normalize(); swingToward.y = 0;
            var hingeRot = Quaternion.LookRotation(Vector3.Cross(along, Vector3.up), Vector3.up);
            float openYaw = Vector3.Dot(hingeRot * Vector3.forward, swingToward) >= 0f ? -90f : 90f;
            var leaf = new GameObject("Door leaf visual");
            leaf.transform.SetPositionAndRotation(hinge, hingeRot);
            var set = new GeoSet(1f);
            float w = width - .04f, t = .06f;
            var rot = Quaternion.identity;
            Vector3 P(float u, float y, float z = 0f) => new Vector3(u, y, z);
            // Vertical boards with two ledges and a brace (a cabin door); a glazed one has a top light.
            int boards = Mathf.Max(3, Mathf.RoundToInt(w / .16f));
            for (int i = 0; i < boards; i++)
            {
                float u = (i + .5f) * w / boards;
                if (glazed) set[planks].RBox(P(u, height * .27f), new Vector3(w / boards - .008f, height * .52f, t), rot);
                else set[planks].RBox(P(u, height * .5f), new Vector3(w / boards - .008f, height - .02f, t), rot);
            }
            if (glazed)
            {
                set[glass].RBox(P(w * .5f, height * .76f), new Vector3(w - .16f, height * .42f, .012f), rot);
                foreach (float u in new[] { .04f, w - .04f }) set[planks].RBox(P(u, height * .76f), new Vector3(.08f, height * .46f, t), rot);
                set[planks].RBox(P(w * .5f, height - .04f), new Vector3(w, .08f, t), rot);
            }
            foreach (float y in new[] { .3f, height - .3f }) foreach (int s in new[] { -1, 1 }) set[planks].RBox(P(w * .5f, y, s * t * .7f), new Vector3(w - .1f, .12f, .03f), rot);
            set[iron].RBox(P(w - .12f, 1.02f, .06f), new Vector3(.03f, .2f, .03f), rot);
            set[iron].RBox(P(w - .12f, 1.02f, -.06f), new Vector3(.03f, .2f, .03f), rot);
            foreach (var go in Emit(set, leaf.transform, name + " leaf", ShadowCastingMode.On)) go.isStatic = false;
            var door = ExpansionKit.Door(gameplay, name, hinge, hingeRot, leaf, new Vector3(width * .5f, height * .5f, 0), new Vector3(width - .02f, height - .02f, .1f), openYaw);
            leaf.transform.SetParent(door.hingePivot, true);
            reservedDoors.Add(hinge + along * width * .5f);
            if (markerName != null)
            {
                var mid = hinge + along * width * .5f;
                var o = outside ?? -swingToward; o.y = 0; o.Normalize();
                Marker("DoorOutside_" + markerName, mid + o * 1f + Vector3.up * .07f);
                Marker("DoorInside_" + markerName, mid - o * 1f + Vector3.up * .07f);
            }
            return door;
        }

        /// <summary>A hiding spot whose visual the caller draws round it; LockerExit marker for the validation.</summary>
        static HidingSpotInteractable Hide(string label, Vector3 world, float yaw, float entryDistance, Vector3 interactSize)
        {
            var spot = ExpansionKit.Hide(gameplay, label, world, yaw, new Vector3(0, .08f, entryDistance), new Vector3(0, .08f, 0),
                new Vector3(0, 1.05f, entryDistance * .5f), interactSize);
            Marker("LockerExit_" + spot.name, spot.entryPoint.position);
            return spot;
        }

        /// <summary>A vaultable obstacle (guests go over, Diddy goes round) whose visual the caller draws; landing markers.</summary>
        static Transform Vault(string name, Vector3 centre, float yaw, Vector3 size, Material mat)
        {
            var vault = ProjectSetup.CreateSceneVaultObstacle(centre, Quaternion.Euler(0, yaw, 0), mat);
            vault.name = "Vault " + name; vault.transform.SetParent(gameplay, true);
            UnityEngine.Object.DestroyImmediate(vault.transform.GetChild(0).gameObject);
            var col = vault.gameObject.AddComponent<BoxCollider>(); col.size = size;
            var fwd = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
            foreach (int s in new[] { -1, 1 })
            {
                var land = new Vector3(centre.x, 0f, centre.z) + fwd * (s * (size.z * .5f + 1.3f));
                Marker($"VaultLanding_{name}_{s}", Settle(land));
            }
            return vault.transform;
        }

        // ---------------------------------------------------------------- keep-clear areas the woods leave alone

        /// <summary>Ground (circles: centre and radius) the trees and thickets keep off: buildings, paths, props.</summary>
        static readonly List<(Vector3 c, float r)> keepClear = new List<(Vector3, float)>();
        static void KeepClear(Vector3 c, float r) => keepClear.Add((new Vector3(c.x, 0f, c.z), r));
        static void KeepClear(L.Patch p, float margin) { var c = p.Centre; KeepClear(c, Mathf.Sqrt(p.Size.x * p.Size.x + p.Size.z * p.Size.z) * .5f + margin); }
        static bool IsClear(Vector3 p, float margin)
        {
            foreach (var (c, r) in keepClear) { float dx = p.x - c.x, dz = p.z - c.z, rr = r + margin; if (dx * dx + dz * dz < rr * rr) return false; }
            return true;
        }

        // ---------------------------------------------------------------- shared shapes

        /// <summary>A round bar between two points (logs, rails, ropes, chains, pipes), with optional end caps.</summary>
        static void Tube(Geo g, Vector3 a, Vector3 b, float radius, int segments = 8, bool caps = true)
        {
            // Smooth-shaded round its girth (logs, posts and rails read round, not faceted), more sides on the thick ones.
            if (radius >= .1f) segments = Mathf.Max(segments, 12); else if (radius >= .04f) segments = Mathf.Max(segments, 8);
            var axis = b - a; float len = axis.magnitude; if (len < 1e-4f) return; axis /= len;
            var side = Vector3.Cross(axis, Mathf.Abs(axis.y) > .9f ? Vector3.right : Vector3.up).normalized;
            var up = Vector3.Cross(side, axis);
            // Capped ends of anything thicker than a rail get an eased rim (no razor edge round a post top or a beam end).
            float e = Mathf.Min(radius * .25f, .025f);
            if (caps && radius >= .05f && len > e * 4f)
            {
                var a2 = a + axis * e; var b2 = b - axis * e;
                for (int i = 0; i < segments; i++)
                {
                    float t0 = i / (float)segments * Mathf.PI * 2f, t1 = (i + 1) / (float)segments * Mathf.PI * 2f;
                    Vector3 d0 = side * Mathf.Cos(t0) + up * Mathf.Sin(t0), d1 = side * Mathf.Cos(t1) + up * Mathf.Sin(t1), m = (d0 + d1).normalized;
                    g.TriSmooth(a2 + d0 * radius, b2 + d0 * radius, b2 + d1 * radius, d0, d0, d1, m);
                    g.TriSmooth(a2 + d0 * radius, b2 + d1 * radius, a2 + d1 * radius, d0, d1, d1, m);
                    foreach (var (end, ax) in new[] { (b2, axis), (a2, -axis) })
                    {
                        Vector3 R(Vector3 d, float k) => end + ax * (e * k) + d * (radius - e * (k < .9f ? .3f : 1f) * (k > 0f ? 1f : 0f));
                        Vector3 N(Vector3 d, float k) => (d * (1f - k * .75f) + ax * k).normalized;
                        foreach (var (k0, k1) in new[] { (0f, .7f), (.7f, 1f) })
                        {
                            g.TriSmooth(R(d0, k0), R(d0, k1), R(d1, k1), N(d0, k0), N(d0, k1), N(d1, k1), (m + ax).normalized);
                            g.TriSmooth(R(d0, k0), R(d1, k1), R(d1, k0), N(d0, k0), N(d1, k1), N(d1, k0), (m + ax).normalized);
                        }
                        g.Tri(end + ax * e, R(d0, 1f), R(d1, 1f), ax);
                    }
                }
                return;
            }
            for (int i = 0; i < segments; i++)
            {
                float a0 = i / (float)segments * Mathf.PI * 2f, a1 = (i + 1) / (float)segments * Mathf.PI * 2f;
                Vector3 d0 = side * Mathf.Cos(a0) + up * Mathf.Sin(a0), d1 = side * Mathf.Cos(a1) + up * Mathf.Sin(a1);
                var mid = (d0 + d1).normalized;
                g.TriSmooth(a + d0 * radius, b + d0 * radius, b + d1 * radius, d0, d0, d1, mid);
                g.TriSmooth(a + d0 * radius, b + d1 * radius, a + d1 * radius, d0, d1, d1, mid);
                if (caps) { g.Tri(a, a + d0 * radius, a + d1 * radius, -axis); g.Tri(b, b + d0 * radius, b + d1 * radius, axis); }
            }
        }

        /// <summary>A rope or a string of lights sagging between two posts: points along the catenary-ish curve.</summary>
        static List<Vector3> Sag(Vector3 a, Vector3 b, float sag, int points)
        {
            var list = new List<Vector3>();
            for (int i = 0; i <= points; i++) { float t = i / (float)points; list.Add(Vector3.Lerp(a, b, t) + Vector3.down * (4f * sag * t * (1f - t))); }
            return list;
        }

        /// <summary>A gable roof over a rectangle (ridge along x when <paramref name="ridgeAlongX"/>): shingle courses, a soffit, fascia
        /// boards, gable walls right up to the soffit, a frieze closing the slot over each eave wall, and the trim (RoofTrim).</summary>
        /// <summary>Materials laid as roofs: their renderers cast shadows from both faces, or the moon gets in through the gaps
        /// between shingle courses (each course's step faces down-slope, so it is culled from the shadow pass on the far slope).</summary>
        static readonly HashSet<Material> roofMaterials = new HashSet<Material>();
        /// <summary>Drawn but casting no shadow (the pines' solid whorls), and casting a shadow but never drawn (their shadow cores):
        /// see Pine for why.</summary>
        static readonly HashSet<Material> noShadowMaterials = new HashSet<Material>(), shadowOnlyMaterials = new HashSet<Material>();

        static float GableRoof(GeoSet set, float x0, float z0, float x1, float z1, float eave, float pitchDeg, float overhang, bool ridgeAlongX, Material roof, Material gableFace)
        {
            roofMaterials.Add(roof);
            float tan = Mathf.Tan(pitchDeg * Mathf.Deg2Rad);
            float span = ridgeAlongX ? z1 - z0 : x1 - x0; float rise = tan * (span * .5f + overhang);
            float ridgeY = eave + rise, atWall = eave + tan * overhang - .1f;
            var g = set[roof]; var face = set[gableFace];
            if (ridgeAlongX)
            {
                float zm = (z0 + z1) * .5f;
                var r0 = new Vector3(x0 - overhang, ridgeY, zm); var r1 = new Vector3(x1 + overhang, ridgeY, zm);
                foreach (int s in new[] { -1, 1 })
                {
                    float ze = s < 0 ? z0 - overhang : z1 + overhang;
                    var e0 = new Vector3(x0 - overhang, eave, ze); var e1 = new Vector3(x1 + overhang, eave, ze);
                    var n = Vector3.Cross(e1 - e0, r0 - e0).normalized; if (n.y < 0) n = -n;
                    ShingledPlane(g, e0, e1, r0, r1, n, s + 3);
                    g.Quad(e0 + Vector3.down * .12f, e1 + Vector3.down * .12f, r1 + Vector3.down * .12f, r0 + Vector3.down * .12f, -n);
                    RoofEdge(set, e0, e1, new Vector3(0, 0, s));
                    float zw = s < 0 ? z0 - .01f : z1 + .01f;
                    face.Quad(new Vector3(x0, eave - .06f, zw), new Vector3(x1, eave - .06f, zw), new Vector3(x1, atWall, zw), new Vector3(x0, atWall, zw), new Vector3(0, 0, s));
                }
                foreach (float x in new[] { x0, x1 })
                {
                    var n = new Vector3(x < (x0 + x1) * .5f ? -1 : 1, 0, 0);
                    Vector3 a = new Vector3(x, eave, z0), b = new Vector3(x, eave, z1), a2 = new Vector3(x, atWall, z0), b2 = new Vector3(x, atWall, z1), apex = new Vector3(x, ridgeY - .1f, zm);
                    face.Tri(a, b, apex, n); face.Tri(b, b2, apex, n); face.Tri(a2, a, apex, n);
                }
            }
            else
            {
                float xm = (x0 + x1) * .5f;
                var r0 = new Vector3(xm, ridgeY, z0 - overhang); var r1 = new Vector3(xm, ridgeY, z1 + overhang);
                foreach (int s in new[] { -1, 1 })
                {
                    float xe = s < 0 ? x0 - overhang : x1 + overhang;
                    var e0 = new Vector3(xe, eave, z0 - overhang); var e1 = new Vector3(xe, eave, z1 + overhang);
                    var n = Vector3.Cross(e1 - e0, r0 - e0).normalized; if (n.y < 0) n = -n;
                    ShingledPlane(g, e0, e1, r0, r1, n, s + 5);
                    g.Quad(e0 + Vector3.down * .12f, e1 + Vector3.down * .12f, r1 + Vector3.down * .12f, r0 + Vector3.down * .12f, -n);
                    RoofEdge(set, e0, e1, new Vector3(s, 0, 0));
                    float xw = s < 0 ? x0 - .01f : x1 + .01f;
                    face.Quad(new Vector3(xw, eave - .06f, z0), new Vector3(xw, eave - .06f, z1), new Vector3(xw, atWall, z1), new Vector3(xw, atWall, z0), new Vector3(s, 0, 0));
                }
                foreach (float z in new[] { z0, z1 })
                {
                    var n = new Vector3(0, 0, z < (z0 + z1) * .5f ? -1 : 1);
                    Vector3 a = new Vector3(x0, eave, z), b = new Vector3(x1, eave, z), a2 = new Vector3(x0, atWall, z), b2 = new Vector3(x1, atWall, z), apex = new Vector3(xm, ridgeY - .1f, z);
                    face.Tri(a, b, apex, n); face.Tri(b, b2, apex, n); face.Tri(a2, a, apex, n);
                }
            }
            RoofTrim(set, x0, z0, x1, z1, eave, ridgeY, overhang, ridgeAlongX);
            return ridgeY;
        }

        /// <summary>Log ends standing proud at a corner of a log building (the saddle-notched look), every other course.</summary>
        static void LogCorner(GeoSet set, Vector3 corner, float y0, float y1, Vector3 outA, Vector3 outB)
        {
            for (float y = y0 + .14f; y < y1; y += .56f)
            {
                LogEnd(set, corner + Vector3.up * y - outA * .3f, corner + Vector3.up * y + outA * .32f, .15f);
                LogEnd(set, corner + Vector3.up * (y + .28f) - outB * .3f, corner + Vector3.up * (y + .28f) + outB * .32f, .15f);
            }
        }

        /// <summary>A log stub from a to b whose outer end (b) is eased round its rim and shows its end grain.</summary>
        static void LogEnd(GeoSet set, Vector3 a, Vector3 b, float r)
        {
            var dir = (b - a).normalized; const float ease = .03f;
            Tube(set[logEnd], a, b - dir * ease, r, 14, false);
            AxisLathe(set[logEnd], b - dir * ease, dir, new[] { new Vector2(r, 0f), new Vector2(r - .006f, ease * .7f), new Vector2(r - .025f, ease) }, 14);
            EndGrain(set, b, r - .025f, 14, dir);
        }
    }
}
#endif
