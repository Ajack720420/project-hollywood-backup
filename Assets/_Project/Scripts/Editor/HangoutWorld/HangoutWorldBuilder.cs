#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ProjectHollywood.Editor.FreakwoodHills;
using ProjectHollywood.Editor.Expansion;
using ProjectHollywood.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using W = ProjectHollywood.Gameplay.HangoutWorldLayout;

namespace ProjectHollywood.Editor.HangoutWorld
{
    /// <summary>
    /// Builds the hangout's OPEN WORLD (HangoutWorldLayout, HANGOUT_OPEN_WORLD_PLAN_2026-11-16.md) from nothing into
    /// Scenes/HangoutWorld.unity: Four Corners and its avenues of New York houses, the Loop, four long roads with their towns,
    /// countryside, woods, snow, desert and swamp, a bridge on each, a gate at each road's end, the night sky and the
    /// weather that changes along the roads. Built for phones from the start: ground in 128 m chunks, trees drawn by GPU
    /// instancing (WorldScatter), shared house meshes with LODs, real lights only in towns and at the gates.
    /// Re-running rebuilds the whole scene. The map scenes and their builders are never touched.
    /// </summary>
    public static partial class HangoutWorldBuilder
    {
        public const string ScenePath = "Assets/_Project/Scenes/HangoutWorld.unity";
        public const string AssetRoot = "Assets/_Project/HangoutWorld";
        public const string Output = "Recordings/HangoutWorld_2026-11-16";
        const string Mats = AssetRoot + "/Generated/Materials";
        const string Meshes = AssetRoot + "/Generated/Meshes";
        const string DataDir = AssetRoot + "/Generated/Data";
        const string ResourceDir = "Assets/Resources/HangoutWorld";

        static Transform groundRoot, roadsRoot, hubRoot, gatesRoot, townsRoot, landsRoot, bridgesRoot, gameplay, night, lampsRoot, signsRoot, treesRoot, stuntsRoot, combatRoot;
        static readonly List<string> log = new List<string>();
        static int lightCount;

        [MenuItem("ProjectHollywood/Open World/Build")]
        public static void Build()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            Directory.CreateDirectory(Output);
            ResetState();
            MapLandmarks.ActiveScene = W.Scene;
            PrepareFolders();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            groundRoot = Root("01 Ground");
            roadsRoot = Root("02 Roads and the Loop");
            gameplay = Root("03 Networked gameplay");
            hubRoot = Root("04 Four Corners");
            gatesRoot = Root("05 Gates to the maps");
            townsRoot = Root("06 Towns and New York houses");
            landsRoot = Root("07 Lands along the roads");
            bridgesRoot = Root("08 Bridges");
            night = Root(NightLightingRules.SceneMarker);
            lampsRoot = Group(night, "Street lamps");
            signsRoot = Root("10 Signs and distance boards");
            treesRoot = Root("11 Trees");
            stuntsRoot = Root("12 Stunt playgrounds");
            combatRoot = Root("13 Shooting and zombie arenas");

            Materials();
            Step("materials", watch);
            Terrain();
            Step("terrain", watch);
            Roads();
            Step("roads", watch);
            Hub();
            Step("hub", watch);
            Bridges();
            Step("bridges", watch);
            Gates();
            Step("gates", watch);
            Towns();
            Step("towns", watch);
            Lands();
            Step("lands", watch);
            Lighting();
            GameplayLayer();
            Atmosphere();
            MapPicture();
            Step("lighting, gameplay, map", watch);

            foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                if (r.sharedMaterials.Any(m => m == null)) log.Add("WARN null material on " + PathOf(r.transform));
            CreatePendingMeshes();
            AssetDatabase.SaveAssets();
            EditorSceneManager.SaveScene(scene, ScenePath);
            var scenes = EditorBuildSettings.scenes.ToList();
            if (!scenes.Any(s => s.path == ScenePath)) scenes.Add(new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
            Stats();
            log.Insert(0, $"Open world built in {watch.Elapsed.TotalSeconds:0} s: {UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None).Length} renderers, " +
                $"{pendingCount} mesh assets in {containerCount} files, {lightCount} real lights, {treeTotal} trees, {houseTotal} houses");
            File.WriteAllLines(Output + "/build.txt", log);
            Debug.Log("[OpenWorld] " + log[0]);
        }

        static void Step(string what, System.Diagnostics.Stopwatch watch) { log.Add($"{what} done at {watch.Elapsed.TotalSeconds:0.0} s"); Debug.Log("[OpenWorld] " + what + " " + watch.Elapsed.TotalSeconds.ToString("0.0") + " s"); }

        /// <summary>Build, save, reopen (fresh NetworkObject ids) and validate. Review shots run in a fresh process (HangoutWorldValidation.Capture).</summary>
        public static void BuildAndVerify()
        {
            Build();
            FinalizeNetworkIds();
            HangoutWorldValidation.Run();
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
            Debug.Log($"[OpenWorld] network ids: {all.Length} objects, {dupes} duplicate hashes");
            if (dupes > 0) throw new InvalidOperationException("Duplicate NetworkObject hashes: " + dupes);
        }

        static void ResetState()
        {
            log.Clear(); matCache.Clear(); pendingMeshes.Clear(); meshNames.Clear(); pendingCount = 0; containerCount = 0; lightCount = 0;
            treeTotal = 0; houseTotal = 0; houseMeshes.Clear(); keepClear.Clear();
        }

        // ---------------------------------------------------------------- folders, meshes, renderers

        static void PrepareFolders()
        {
            EnsureFolder(Mats); EnsureFolder(DataDir); EnsureFolder(ResourceDir);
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

        // Meshes are saved many to a file (a container per group), so the world is a few dozen asset files, not thousands.
        static readonly Dictionary<string, int> meshNames = new Dictionary<string, int>();
        static readonly Dictionary<string, List<Mesh>> pendingMeshes = new Dictionary<string, List<Mesh>>();
        static int pendingCount, containerCount;

        static Mesh Queue(Mesh mesh, string container, string name)
        {
            string clean = new string(name.Select(c => char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : '_').ToArray());
            if (clean.Length > 70) clean = clean.Substring(0, 70);
            meshNames.TryGetValue(clean, out int count); meshNames[clean] = count + 1;
            mesh.name = "HW_" + (count == 0 ? clean : clean + "_" + count);
            if (!pendingMeshes.TryGetValue(container, out var list)) pendingMeshes[container] = list = new List<Mesh>();
            list.Add(mesh);
            return mesh;
        }

        static void CreatePendingMeshes()
        {
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var kv in pendingMeshes)
                {
                    if (kv.Value.Count == 0) continue;
                    string path = Meshes + "/HW_" + kv.Key + ".asset";
                    AssetDatabase.CreateAsset(kv.Value[0], path);
                    for (int i = 1; i < kv.Value.Count; i++) AssetDatabase.AddObjectToAsset(kv.Value[i], path);
                    pendingCount += kv.Value.Count; containerCount++;
                }
            }
            finally { AssetDatabase.StopAssetEditing(); }
            pendingMeshes.Clear();
        }

        /// <summary>One static renderer per material of the set (render only).</summary>
        static List<GameObject> Emit(GeoSet set, Transform parent, string name, string container, ShadowCastingMode shadows = ShadowCastingMode.On)
        {
            var made = new List<GameObject>();
            foreach (var kv in set.parts)
            {
                if (kv.Value.Empty) continue;
                var go = new GameObject(name + " - " + kv.Key.name.Replace("HW_", ""));
                go.transform.SetParent(parent, false);
                go.AddComponent<MeshFilter>().sharedMesh = Queue(kv.Value.ToMesh(name), container, name + "_" + kv.Key.name);
                var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = kv.Key;
                bool glows = kv.Key.IsKeywordEnabled("_EMISSION");
                r.shadowCastingMode = kv.Key.renderQueue >= 3000 || glows ? ShadowCastingMode.Off : shadows;
                Static(go);
                made.Add(go);
            }
            set.parts.Clear();
            return made;
        }

        /// <summary>Static for culling and lighting, but never static-batched: a build would copy every shared mesh per placement.</summary>
        static void Static(GameObject go)
        {
            var flags = StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ReflectionProbeStatic;
            GameObjectUtility.SetStaticEditorFlags(go, flags);
        }

        /// <summary>A single mesh with one submesh per (material, geometry), for shared house and set-piece meshes.</summary>
        static (Mesh mesh, Material[] materials) Combine(string container, string name, IEnumerable<(Material material, Geo geo)> parts)
        {
            var list = parts.Where(p => p.material != null && p.geo != null && !p.geo.Empty).ToList();
            var combine = list.Select(p => new CombineInstance { mesh = p.geo.ToMesh(name), transform = Matrix4x4.identity }).ToArray();
            // The index format is chosen before the data goes in: changing it afterwards drops the triangles.
            int vertices = combine.Sum(c => c.mesh.vertexCount);
            var mesh = new Mesh { indexFormat = vertices > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.CombineMeshes(combine, false, false);
            mesh.RecalculateBounds();
            foreach (var c in combine) UnityEngine.Object.DestroyImmediate(c.mesh);
            return (Queue(mesh, container, name), list.Select(p => p.material).ToArray());
        }

        static GameObject Place(Transform parent, string name, Mesh mesh, Material[] materials, Vector3 position, float yaw, ShadowCastingMode shadows = ShadowCastingMode.On)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterials = materials; r.shadowCastingMode = shadows;
            Static(go);
            return go;
        }

        static void Box(Transform parent, string name, Vector3 centre, Vector3 size, float yaw = 0f)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(centre, Quaternion.Euler(0f, yaw, 0f));
            go.AddComponent<BoxCollider>().size = size;
            go.isStatic = true;
        }

        static void MeshCollider(Transform parent, string name, Mesh mesh)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false);
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
            go.isStatic = true;
        }

        // ---------------------------------------------------------------- materials

        static readonly Dictionary<string, Material> matCache = new Dictionary<string, Material>();
        const string EnvTex = "Assets/_Project/EnvironmentTextures20261019/Textures/", WpTex = "Assets/_Project/WhiteParty/Textures/", ExtTex = "Assets/_Project/MansionExterior20261019/Textures/";
        const string FlintTex = "Assets/_Project/CristalLake/FlintPBR/Textures/";

        static Texture2D Tex(string path)
        {
            var t = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (!t) log.Add("WARN texture missing " + path);
            return t;
        }

        static Texture2D Normal(string path)
        {
            if (AssetImporter.GetAtPath(path) is TextureImporter ti && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; ti.SaveAndReimport(); }
            return Tex(path);
        }

        /// <summary>A URP Lit material saved under HangoutWorld/Generated (refilled on re-runs).</summary>
        static Material Mat(string name, Color color, float smoothness = .3f, float metallic = 0f, Texture albedo = null, Texture normal = null,
            Color? emission = null, Texture emissionMap = null, float tiling = 1f, float normalScale = 1f, float cutout = 0f)
        {
            if (matCache.TryGetValue(name, out var cached) && cached) return cached;
            string path = Mats + "/HW_" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            if (!m) { m = new Material(lit); AssetDatabase.CreateAsset(m, path); }
            m.shader = lit;
            m.SetColor("_BaseColor", color); m.SetFloat("_Smoothness", smoothness); m.SetFloat("_Metallic", metallic);
            m.SetTexture("_BaseMap", albedo); m.SetTextureScale("_BaseMap", Vector2.one * tiling);
            if (normal) { m.SetTexture("_BumpMap", normal); m.SetFloat("_BumpScale", normalScale); m.EnableKeyword("_NORMALMAP"); }
            else { m.SetTexture("_BumpMap", null); m.DisableKeyword("_NORMALMAP"); }
            if (emission.HasValue)
            {
                m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", emission.Value); m.SetTexture("_EmissionMap", emissionMap);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            else { m.DisableKeyword("_EMISSION"); m.SetColor("_EmissionColor", Color.black); m.SetTexture("_EmissionMap", null); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack; }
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

        static Material ground, asphalt, shoulder, shoulderSnow, sidewalk, sidewalkSnow, kerb, paving, lineWhite, lineYellow, roadPatch;
        static Material stone, darkStone, concrete, rust, steel, siloMetal, iron, bronze, timber, redBarn, whiteSiding, shingle, glass, shopGlass, water, swampWater, black, cream, brick;
        static Material glowWarm, glowSodium, glowRed, glowWhite, glowCard, glowSignSoft, glowCyan, glowOrange, glowMagenta, glowBioGreen, barrelRed, billboardFace, signGreen, signPaint, signBoard, postMetal, lawn, hedge, rock, sandstoneRock, graniteRock, sand, gravel, snowMat, cornField, hayBale, coneOrange;
        static Material boxcarRed, boxcarBlue, boxcarRust, awningGreen, awningSlate;
        static Material[] facades;
        static Material roofTar, trim, doorPaint, ironRail;

        static void Materials()
        {
            var asphaltTex = Tex(EnvTex + "WeatheredAsphalt/WeatheredAsphalt_BaseColor.png");
            var asphaltNorm = Normal(EnvTex + "WeatheredAsphalt/Asphalt001_1K-JPG_NormalGL.jpg");
            // The road's material name carries "WP_Asphalt" so the night lighting director gives it wet-road reflections.
            asphalt = Mat("WP_Asphalt_Road", new Color(.35f, .35f, .36f), .34f, 0f, asphaltTex, asphaltNorm, normalScale: .72f);
            shoulder = Mat("WP_Asphalt_Shoulder", new Color(.28f, .27f, .255f), .15f, 0f, asphaltTex, asphaltNorm, normalScale: 1.0f);
            shoulderSnow = Mat("WP_Asphalt_ShoulderSnow", new Color(.48f, .49f, .50f), .22f, 0f, asphaltTex, asphaltNorm, normalScale: .85f);
            roadPatch = Mat("WP_Asphalt_Lot", new Color(.33f, .33f, .34f), .26f, 0f, asphaltTex, asphaltNorm, normalScale: .75f);
            sidewalk = Mat("Concrete_Sidewalk", new Color(.56f, .55f, .52f), .20f, 0f, Tex(EnvTex + "AgedConcrete/AgedConcrete_BaseColor.png"),
                Normal(EnvTex + "AgedConcrete/Concrete035_1K-JPG_NormalGL.jpg"), normalScale: .8f);
            sidewalkSnow = Mat("Concrete_SidewalkSnow", new Color(.70f, .73f, .76f), .28f, 0f, Tex(WpTex + "Snow010A/Snow010A_1K-JPG_Color.jpg"),
                Normal(EnvTex + "AgedConcrete/Concrete035_1K-JPG_NormalGL.jpg"), normalScale: .55f);
            kerb = Mat("Concrete_Kerb", new Color(.60f, .59f, .56f), .18f, 0f, Tex(WpTex + "Concrete035/Concrete035_1K-JPG_Color.jpg"), Normal(WpTex + "Concrete035/Concrete035_1K-JPG_NormalGL.jpg"), normalScale: .85f);
            paving = Mat("Paving_Square", new Color(.62f, .60f, .56f), .26f, 0f, Tex(ExtTex + "PavingStones122/PavingStones122_2K-JPG_Color.jpg"), Normal(ExtTex + "PavingStones122/PavingStones122_2K-JPG_NormalGL.jpg"), normalScale: .9f);
            // Road markings carry the asphalt normal so paint reads as worn into the tarmac, not plastic tape.
            lineWhite = Mat("RoadLineWhite", new Color(.70f, .70f, .66f), .24f, 0f, null, asphaltNorm, normalScale: .45f);
            lineYellow = Mat("RoadLineYellow", new Color(.74f, .56f, .14f), .24f, 0f, null, asphaltNorm, normalScale: .45f);
            concrete = Mat("Concrete", new Color(.54f, .53f, .51f), .18f, 0f, Tex(WpTex + "Concrete035/Concrete035_1K-JPG_Color.jpg"), Normal(WpTex + "Concrete035/Concrete035_1K-JPG_NormalGL.jpg"), normalScale: .85f);
            stone = Mat("Stone", new Color(.77f, .73f, .67f), .18f, 0f, Tex(WpTex + "Rock022/Rock022_1K-JPG_Color.jpg"), Normal(WpTex + "Rock022/Rock022_1K-JPG_NormalGL.jpg"), normalScale: 1.05f);
            darkStone = Mat("DarkStone", new Color(.47f, .44f, .40f), .18f, 0f, Tex(WpTex + "Rock022/Rock022_1K-JPG_Color.jpg"), Normal(WpTex + "Rock022/Rock022_1K-JPG_NormalGL.jpg"), normalScale: 1.05f);
            rock = Mat("Rock", new Color(.50f, .51f, .52f), .16f, 0f, Tex(ExtTex + "Rocks010/Rocks010_2K-JPG_Color.jpg"), Normal(ExtTex + "Rocks010/Rocks010_2K-JPG_NormalGL.jpg"), normalScale: 1.15f);
            sandstoneRock = Mat("RockSandstone", new Color(.64f, .65f, .62f), .14f, 0f, Tex(WpTex + "Rock022/Rock022_1K-JPG_Color.jpg"), Normal(WpTex + "Rock022/Rock022_1K-JPG_NormalGL.jpg"), normalScale: 1.25f);
            graniteRock = Mat("RockGranite", new Color(.50f, .52f, .55f), .18f, 0f, Tex(WpTex + "Rock022/Rock022_1K-JPG_Color.jpg"), Normal(WpTex + "Rock022/Rock022_1K-JPG_NormalGL.jpg"), normalScale: 1.2f);
            brick = Mat("Brick", new Color(.74f, .62f, .56f), .16f, 0f, Tex(WpTex + "Bricks002/Bricks002_1K-JPG_Color.jpg"), Normal(WpTex + "Bricks002/Bricks002_1K-JPG_NormalGL.jpg"), normalScale: 1.0f);
            var rustTex = Tex(WpTex + "Rust001/Rust001_1K-JPG_Color.jpg");
            var rustNorm = Normal(WpTex + "Rust001/Rust001_1K-JPG_NormalGL.jpg");
            rust = Mat("Rust", new Color(.48f, .32f, .23f), .22f, .28f, rustTex, rustNorm, normalScale: 1.0f);
            var steelTex = Tex(WpTex + "Steel001/Steel001_1K-JPG_Color.jpg");
            var steelNorm = Normal(WpTex + "Steel001/Steel001_1K-JPG_NormalGL.jpg");
            var metalNorm = Normal(WpTex + "Metal055B/Metal055B_2K-JPG_NormalGL.jpg");
            var sheetTex = Tex(WpTex + "SheetMetal002/SheetMetal002_1K-JPG_Color.jpg");
            var sheetNorm = Normal(WpTex + "SheetMetal002/SheetMetal002_1K-JPG_NormalGL.jpg");
            steel = Mat("Steel", new Color(.52f, .54f, .57f), .46f, .62f, steelTex, steelNorm, normalScale: .75f);
            siloMetal = Mat("SiloMetal", new Color(.64f, .65f, .66f), .48f, .68f, sheetTex, sheetNorm, tiling: 1.4f, normalScale: .95f);
            boxcarRed = Mat("BoxcarRed", new Color(.52f, .17f, .13f), .22f, .25f, sheetTex, sheetNorm, normalScale: .9f);
            boxcarBlue = Mat("BoxcarBlue", new Color(.22f, .28f, .34f), .24f, .28f, sheetTex, sheetNorm, normalScale: .9f);
            boxcarRust = Mat("BoxcarRust", new Color(.48f, .31f, .22f), .20f, .30f, rustTex, rustNorm, normalScale: 1.0f);
            iron = Mat("BlackIron", new Color(.08f, .085f, .092f), .38f, .56f, null, metalNorm, normalScale: .45f);
            bronze = Mat("Bronze", new Color(.42f, .34f, .22f), .54f, .72f, null, metalNorm, normalScale: .45f);
            ironRail = Mat("IronRailing", new Color(.06f, .065f, .07f), .4f, .52f, null, metalNorm, normalScale: .4f);
            postMetal = Mat("PostMetal", new Color(.24f, .25f, .26f), .34f, .48f, steelTex, steelNorm, normalScale: .6f);
            var woodTex = Tex(FlintTex + "Flint_Wood095_Color.jpg");
            var woodNorm = Normal(FlintTex + "Flint_Wood095_Normal.jpg");
            var plasterTex = Tex(WpTex + "Plaster001/Plaster001_1K-JPG_Color.jpg");
            var sidingNorm = Normal(FlintTex + "Flint_WoodSiding006_Normal.jpg");
            var shingleTex = Tex(FlintTex + "Flint_RoofingTiles014B_Color.jpg");
            var shingleNorm = Normal(FlintTex + "Flint_RoofingTiles014B_Normal.jpg");
            timber = Mat("Timber", new Color(.50f, .40f, .31f), .16f, 0f, woodTex, woodNorm, normalScale: .95f);
            // Painted barn-red and crisp moonlit white clapboard siding: clean bright base texture paired with wood siding plank normals.
            redBarn = Mat("BarnRed", new Color(.56f, .13f, .095f), .18f, 0f, plasterTex, sidingNorm, normalScale: 1.05f);
            whiteSiding = Mat("WhiteSiding", new Color(.80f, .79f, .75f), .20f, 0f, plasterTex, sidingNorm, normalScale: .95f);
            shingle = Mat("Shingle", new Color(.36f, .35f, .34f), .14f, 0f, shingleTex, shingleNorm, normalScale: 1.0f);
            glass = Mat("Glass", new Color(.08f, .1f, .12f), .9f, .1f);
            var shopTex = ShopGlassTexture();
            shopGlass = Mat("ShopGlass", new Color(.92f, .86f, .78f), .88f, .12f, shopTex, null, new Color(.52f, .38f, .22f), shopTex);
            awningGreen = Mat("AwningGreen", new Color(.10f, .22f, .14f), .15f, 0f, Tex(WpTex + "Fabric076/Fabric076_1K-JPG_Color.jpg"), Normal(WpTex + "Fabric076/Fabric076_1K-JPG_NormalGL.jpg"), normalScale: .6f);
            awningSlate = Mat("AwningSlate", new Color(.18f, .18f, .20f), .15f, 0f, Tex(WpTex + "Fabric076/Fabric076_1K-JPG_Color.jpg"), Normal(WpTex + "Fabric076/Fabric076_1K-JPG_NormalGL.jpg"), normalScale: .6f);
            black = Mat("Black", new Color(.02f, .02f, .022f), .2f);
            cream = Mat("CreamPaint", new Color(.80f, .76f, .68f), .24f, 0f, Tex(WpTex + "Plaster001/Plaster001_1K-JPG_Color.jpg"), Normal(WpTex + "Plaster001/Plaster001_1K-JPG_NormalGL.jpg"), normalScale: .5f);
            lawn = Mat("Lawn", new Color(.48f, .52f, .46f), .1f, 0f, Tex(ExtTex + "Grass001/Grass001_1K-JPG_Color.jpg"), Normal(ExtTex + "Grass001/Grass001_1K-JPG_NormalGL.jpg"), tiling: .5f);
            hedge = Mat("Hedge", new Color(.26f, .34f, .24f), .08f, 0f, Tex(ExtTex + "Foliage001/Foliage001_1K-JPG_Color.jpg"), Normal(ExtTex + "Foliage001/Foliage001_1K-JPG_NormalGL.jpg"), normalScale: .9f);
            sand = Mat("Sand", new Color(.66f, .66f, .62f), .08f, 0f, Tex(FlintTex + "Flint_Ground068_Color.jpg"), Normal(FlintTex + "Flint_Ground068_Normal.jpg"), normalScale: .9f);
            gravel = Mat("Gravel", new Color(.44f, .45f, .46f), .12f, 0f, Tex(WpTex + "Rock022/Rock022_1K-JPG_Color.jpg"), Normal(FlintTex + "Flint_Ground068_Normal.jpg"), tiling: 2.5f, normalScale: .85f);
            snowMat = Mat("Snow", new Color(.86f, .87f, .89f), .42f, 0f, Tex(WpTex + "Snow010A/Snow010A_1K-JPG_Color.jpg"), Normal(WpTex + "Snow010A/Snow010A_1K-JPG_NormalGL.jpg"), normalScale: .7f);
            cornField = Mat("FieldRows", new Color(.36f, .32f, .2f), .08f);
            glowWarm = Mat("LampWarm", new Color(1f, .86f, .62f), .3f, 0f, null, null, new Color(3.0f, 2.0f, 1.0f));
            glowSignSoft = Mat("ShopSignWarm", new Color(.92f, .82f, .64f), .25f, 0f, null, null, new Color(.78f, .56f, .32f));
            billboardFace = Mat("BillboardFace", new Color(.80f, .77f, .71f), .18f, 0f, Tex(WpTex + "Plaster001/Plaster001_1K-JPG_Color.jpg"), null, new Color(.34f, .31f, .26f));
            glowSodium = Mat("LampSodium", new Color(1f, .7f, .35f), .3f, 0f, null, null, new Color(3.2f, 1.8f, .55f));
            glowRed = Mat("ReflectorRed", new Color(.9f, .1f, .08f), .5f, 0f, null, null, new Color(1.5f, .12f, .08f));
            glowWhite = Mat("ReflectorWhite", new Color(.9f, .9f, .85f), .5f, 0f, null, null, new Color(1.1f, 1.05f, .95f));
            glowCyan = Mat("StuntCyan", new Color(.06f, .80f, .96f), .45f, 0f, null, null, new Color(.06f, 1.05f, 1.38f));
            glowOrange = Mat("StuntOrange", new Color(.98f, .38f, .04f), .45f, 0f, null, null, new Color(1.42f, .42f, .04f));
            glowMagenta = Mat("StuntMagenta", new Color(.92f, .14f, .58f), .45f, 0f, null, null, new Color(1.28f, .14f, .66f));
            glowBioGreen = Mat("BiohazardGreen", new Color(.14f, .88f, .24f), .45f, 0f, null, null, new Color(.16f, 1.30f, .24f));
            barrelRed = Mat("ExplosiveBarrelRed", new Color(.78f, .10f, .08f), .38f, .18f, null, null, new Color(.22f, .02f, .02f));
            hayBale = Mat("HayBale", new Color(.66f, .54f, .24f), .08f, 0f, Tex(FlintTex + "Flint_Ground068_Color.jpg"), Normal(FlintTex + "Flint_Ground068_Normal.jpg"), normalScale: 1.0f);
            coneOrange = Mat("ConeOrange", new Color(.94f, .32f, .04f), .42f, 0f, null, null, new Color(.22f, .05f, 0f));
            // The gates' far ends: soft glowing mist in layers (bright low down, thinning upward and at the sides), so the
            // doorway reads as "somewhere else" and the dark wall behind shows through as depth.
            var mist = MistTexture();
            glowCard = Mat("GateMistCard", new Color(.5f, .52f, .55f, .62f), 0f, 0f, mist, null, new Color(.62f, .6f, .55f), mist);
            glowCard.SetShaderPassEnabled("ShadowCaster", false);
            signGreen = Mat("SignGreen", new Color(.05f, .27f, .15f), .35f, .05f, null, metalNorm, normalScale: .25f);
            signPaint = Mat("SignWhite", new Color(.84f, .84f, .81f), .32f);
            signBoard = Mat("SignBoard", new Color(.07f, .07f, .075f), .28f, .1f, null, metalNorm, normalScale: .3f);
            roofTar = Mat("RoofTar", new Color(.22f, .22f, .23f), .14f, 0f, asphaltTex, asphaltNorm, normalScale: .6f);
            // Clean architectural limestone trim (eliminates blotchy dark concrete staining on cornices & sills).
            trim = Mat("TrimStone", new Color(.70f, .68f, .64f), .22f, 0f, plasterTex, Normal(WpTex + "Concrete035/Concrete035_1K-JPG_NormalGL.jpg"), normalScale: .35f);
            doorPaint = Mat("DoorPaint", new Color(.14f, .08f, .06f), .38f, 0f, woodTex, woodNorm, normalScale: .5f);
            WaterMaterials();
            HouseMaterials();
            GroundMaterial();
        }

        static void WaterMaterials()
        {
            var shader = Shader.Find("ProjectHollywood/World Water");
            var ripples = WaterRippleNormal();
            Material MakeWater(string name, Color body, Color murk, float murkAmt, float scale, float strength, float speed, Color horizon, float baseRefl, float maxRefl, float sheen, float glint, float alpha)
            {
                if (!shader) return Mat(name, body, .85f);
                string path = Mats + "/HW_" + name + ".mat";
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (!m) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
                m.shader = shader;
                m.SetTexture("_Ripples", ripples);
                m.SetFloat("_RippleScale", scale); m.SetFloat("_RippleStrength", strength); m.SetFloat("_RippleSpeed", speed);
                m.SetColor("_BodyColor", body); m.SetColor("_MurkColor", murk); m.SetFloat("_MurkAmount", murkAmt);
                m.SetColor("_Zenith", new Color(.032f, .042f, .052f)); m.SetColor("_Horizon", horizon);
                m.SetFloat("_CloudReflect", .48f); m.SetFloat("_BaseReflect", baseRefl); m.SetFloat("_MaxReflect", maxRefl);
                m.SetFloat("_MoonSheen", sheen); m.SetFloat("_Glint", glint); m.SetFloat("_Alpha", alpha);
                m.enableInstancing = true;
                EditorUtility.SetDirty(m);
                return matCache[name] = m;
            }
            water = MakeWater("Water", new Color(.030f, .058f, .066f), new Color(.056f, .088f, .080f), .50f, .19f, .38f, .032f,
                new Color(.27f, .30f, .33f), .22f, .90f, .52f, 2.2f, .93f);
            swampWater = MakeWater("SwampWater", new Color(.032f, .072f, .050f), new Color(.068f, .112f, .064f), .78f, .15f, .28f, .012f,
                new Color(.225f, .275f, .240f), .21f, .86f, .44f, 1.35f, .95f);
        }

        // Seamless tileable water ripple normal map generated from periodic harmonics (zero dependency on other maps' Generated folders).
        static Texture2D WaterRippleNormal()
        {
            string path = Mats + "/HW_WaterRipples.png";
            const int size = 256;
            float[,] h = new float[size, size];
            const float twoPi = Mathf.PI * 2f;
            float[][] waves =
            {
                new[] { 2f, 1f, 0.30f, 0.4f }, new[] { -1f, 3f, 0.24f, 1.7f }, new[] { 3f, -2f, 0.18f, 2.9f },
                new[] { 5f, 2f, 0.14f, 0.8f }, new[] { -4f, 5f, 0.12f, 4.1f }, new[] { 7f, -4f, 0.09f, 5.2f },
                new[] { -6f, -7f, 0.08f, 2.1f }, new[] { 10f, 3f, 0.06f, 3.6f }, new[] { -9f, 11f, 0.05f, 1.2f },
                new[] { 13f, -8f, 0.04f, 4.7f },
            };
            for (int y = 0; y < size; y++)
            {
                float v = y / (float)size;
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size;
                    float sum = 0f;
                    foreach (var w in waves) sum += Mathf.Sin(twoPi * (w[0] * u + w[1] * v) + w[3]) * w[2];
                    h[x, y] = sum;
                }
            }
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false, true);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = (h[(x + 1) % size, y] - h[(x - 1 + size) % size, y]) * 2.2f;
                    float dy = (h[x, (y + 1) % size] - h[x, (y - 1 + size) % size]) * 2.2f;
                    var n = new Vector3(-dx, -dy, 1f).normalized;
                    tex.SetPixel(x, y, new Color(n.x * .5f + .5f, n.y * .5f + .5f, n.z * .5f + .5f, 1f));
                }
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path);
            if (AssetImporter.GetAtPath(path) is TextureImporter ti && (ti.textureType != TextureImporterType.NormalMap || ti.wrapMode != TextureWrapMode.Repeat))
            {
                ti.textureType = TextureImporterType.NormalMap; ti.wrapMode = TextureWrapMode.Repeat; ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // Procedural late-night display-window interior gradient (warm lit floor display, shadowed ceiling, subtle curtain bays).
        static Texture2D ShopGlassTexture()
        {
            string path = Mats + "/HW_ShopGlass.png";
            const int Wp = 128, Hp = 64;
            var tex = new Texture2D(Wp, Hp, TextureFormat.RGBA32, false);
            for (int y = 0; y < Hp; y++)
            {
                float v = (y + .5f) / Hp;
                // Warm interior display glow toward lower display zone, dimming smoothly into dark ceiling shadows at top.
                float floorGlow = Mathf.SmoothStep(.92f, .12f, v);
                float spot = .65f + .35f * Mathf.Pow(Mathf.Sin(Mathf.PI * ((y * 0.02f) + 0.35f)), 2f);
                for (int x = 0; x < Wp; x++)
                {
                    float u = (x + .5f) / Wp;
                    float bay = .55f + .45f * Mathf.Sin(u * Mathf.PI * 6f) * Mathf.Sin(u * Mathf.PI * 6f);
                    float curtain = 1f - .38f * Mathf.SmoothStep(.45f, 1.0f, v) * (.5f + .5f * Mathf.Sin(u * 38f));
                    float lum = Mathf.Clamp01((.14f + .72f * floorGlow * bay * spot) * curtain);
                    tex.SetPixel(x, y, new Color(lum * .95f, lum * .74f, lum * .48f, 1f));
                }
            }
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path);
            if (AssetImporter.GetAtPath(path) is TextureImporter ti && ti.wrapMode != TextureWrapMode.Repeat)
            {
                ti.wrapMode = TextureWrapMode.Repeat; ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // The gate mist: clear at the sides and the top, thick near the ground, with slow wisps through it. The colour fades
        // with the alpha (premultiplied): URP adds a transparent surface's emission without scaling it by alpha, and the
        // card's glow comes from this same texture.
        static Texture2D MistTexture()
        {
            string path = Mats + "/HW_GateMist.png";
            const int size = 128;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (x + .5f) / size, v = (y + .5f) / size;
                    float sides = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, .34f, u)) * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1f, .66f, u));
                    float rise = Mathf.Pow(1f - .9f * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, .85f, v)), 1.6f);
                    float top = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.84f, 1f, v));
                    float wisp = .78f + .22f * Mathf.PerlinNoise(u * 5f + 3.1f, v * 2.2f + 7.7f);
                    float a = Mathf.Clamp01(sides * rise * top * wisp);
                    tex.SetPixel(x, y, new Color(a, a, a, a));
                }
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path);
            if (AssetImporter.GetAtPath(path) is TextureImporter ti && (ti.alphaIsTransparency || ti.wrapMode != TextureWrapMode.Clamp))
            {
                ti.alphaIsTransparency = false; ti.wrapMode = TextureWrapMode.Clamp; ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // ---------------------------------------------------------------- lighting

        static void Lighting()
        {
            ProjectSetup.SetupSceneLightingAndCamera("Open world overview camera", new Vector3(-60f, 45f, -150f));
            var camera = Camera.main; camera.transform.LookAt(new Vector3(0f, 0f, 20f)); camera.farClipPlane = 900f;
            var moon = GameObject.Find("Directional Light").GetComponent<Light>();
            moon.name = "Moonlight"; moon.transform.SetParent(night, true);
            moon.transform.rotation = Quaternion.Euler(38f, 150f, 0f);
            // Crisp silver-white moonlight and deep atmospheric ambient: kills the muddy brown cast without turning blue.
            moon.color = new Color(.87f, .90f, .93f); moon.intensity = .60f;
            moon.shadows = LightShadows.Soft; moon.shadowStrength = .86f; moon.shadowBias = .06f; moon.shadowNormalBias = .5f;
            RenderSettings.sun = moon;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(.25f, .27f, .30f); RenderSettings.ambientEquatorColor = new Color(.19f, .21f, .22f);
            RenderSettings.ambientGroundColor = new Color(.11f, .13f, .12f);
            RenderSettings.ambientIntensity = 1f; RenderSettings.reflectionIntensity = .30f;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            var hub = W.Info(W.Land.Hub);
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared; RenderSettings.fogDensity = hub.fog; RenderSettings.fogColor = hub.fogColor;
            NightSky();
            camera.clearFlags = CameraClearFlags.Skybox; camera.backgroundColor = RenderSettings.fogColor; camera.allowHDR = true;
            if (!camera.TryGetComponent<UniversalAdditionalCameraData>(out var data)) data = camera.gameObject.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = true; data.requiresDepthTexture = true;
            var volume = night.gameObject.AddComponent<Volume>(); volume.isGlobal = true; volume.priority = 100; volume.sharedProfile = NightGrade();
        }

        static void NightSky()
        {
            var source = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/DetroitHorror/OvercastNightSky.mat");
            if (!source) { log.Add("WARN no night sky material"); return; }
            string path = Mats + "/HW_NightSky.mat";
            var sky = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!sky) { sky = new Material(source); AssetDatabase.CreateAsset(sky, path); } else sky.shader = source.shader;
            var lakeSky = Shader.Find("ProjectHollywood/Lake night sky");
            if (lakeSky)
            {
                sky.shader = lakeSky;
                sky.SetColor("_Zenith", new Color(.020f, .025f, .034f)); sky.SetColor("_Horizon", new Color(.118f, .126f, .138f));
                // Subtle neutral horizon glow over the hub, crisp moonlit clouds & stars overhead.
                sky.SetColor("_GlowColor", new Color(.068f, .066f, .064f)); sky.SetFloat("_GlowHeight", 16f); sky.SetVector("_GlowDirection", new Vector4(0, 0, 1, 0));
                sky.SetFloat("_CloudCover", .56f); sky.SetColor("_CloudColor", new Color(.160f, .168f, .178f)); sky.SetFloat("_CloudSpeed", .003f);
                sky.SetFloat("_Stars", .80f); sky.SetFloat("_MoonBrightness", 3.2f); sky.SetFloat("_MoonSize", 2.8f);
                sky.SetColor("_MoonColor", new Color(.93f, .94f, .96f));
                // Real 3D hills and corridor berms already ring the open world: disable the skybox ridge so no dark stripe cuts across the fog horizon.
                sky.SetFloat("_RidgeHeight", 0f); sky.SetFloat("_RidgePeak", 0f); sky.SetFloat("_RidgeLights", 0f);
                sky.SetVector("_MoonDirection", -RenderSettings.sun.transform.forward);
            }
            else log.Add("WARN no lake sky shader");
            EditorUtility.SetDirty(sky);
            RenderSettings.skybox = sky;
        }

        // Crisp, rich nocturnal film grade: deep shadows, vibrant moonlit foliage greens, warm amber lamps, zero muddy brown cast.
        static VolumeProfile NightGrade()
        {
            string path = AssetRoot + "/Generated/HW_NightGrade.asset";
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (!profile) { profile = ScriptableObject.CreateInstance<VolumeProfile>(); AssetDatabase.CreateAsset(profile, path); }
            foreach (var c in profile.components.ToArray()) UnityEngine.Object.DestroyImmediate(c, true);
            profile.components.Clear();
            T Add<T>() where T : VolumeComponent { var c = profile.Add<T>(false); c.name = typeof(T).Name; AssetDatabase.AddObjectToAsset(c, profile); return c; }
            var tone = Add<Tonemapping>(); tone.mode.Override(TonemappingMode.ACES);
            var bloom = Add<Bloom>(); bloom.threshold.Override(.92f); bloom.intensity.Override(.45f); bloom.scatter.Override(.68f);
            var color = Add<ColorAdjustments>(); color.postExposure.Override(.90f); color.contrast.Override(12f); color.saturation.Override(4f);
            var wb = Add<WhiteBalance>(); wb.temperature.Override(-2f); wb.tint.Override(0f);
            var split = Add<SplitToning>(); split.shadows.Override(new Color(.48f, .50f, .51f)); split.highlights.Override(new Color(.52f, .51f, .49f)); split.balance.Override(-4f);
            var vignette = Add<Vignette>(); vignette.intensity.Override(.28f); vignette.smoothness.Override(.5f);
            var grain = Add<FilmGrain>(); grain.type.Override(FilmGrainLookup.Medium3); grain.intensity.Override(.14f); grain.response.Override(.85f);
            EditorUtility.SetDirty(profile);
            return profile;
        }

        // Tapered cast-iron cobra-head streetlight pole with stepped plinth collar, arm brace strut, contoured hood, and luminous diffuser.
        // Real point lights are placed strictly where requested within MaxLights (zero extra lights added).
        static void Lamp(Transform parent, Vector3 foot, float yaw, bool real, float height = 7.5f, Material head = null)
        {
            var set = new GeoSet(1f);
            var f = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            // Tapered cast-iron shaft with stepped octagonal plinth base & top neck collar.
            set[iron].Lathe(foot, new[]
            {
                new Vector2(.20f, 0f), new Vector2(.20f, .24f), new Vector2(.15f, .34f), new Vector2(.14f, .92f),
                new Vector2(.105f, 1.06f), new Vector2(.072f, height - .25f), new Vector2(.10f, height - .15f),
                new Vector2(.10f, height + .04f), new Vector2(0f, height + .12f)
            }, 8, false, false);
            // Horizontal cantilever arm + diagonal lower gusset brace strut.
            set[iron].Box(foot + Vector3.up * (height - .08f) + f * .72f, new Vector3(.075f, .075f, 1.46f), yaw);
            var bA = foot + Vector3.up * (height - .68f) + f * .06f;
            var bB = foot + Vector3.up * (height - .10f) + f * .78f;
            var brace = bB - bA;
            set[iron].Box((bA + bB) * .5f, new Vector3(.045f, .045f, brace.magnitude), Quaternion.LookRotation(brace.normalized), true, true);
            // Contoured cobra-head luminaire hood with upper cap & recessed glowing diffuser lens.
            var headAt = foot + Vector3.up * (height - .24f) + f * 1.40f;
            set[steel].Box(headAt + Vector3.up * .15f, new Vector3(.40f, .08f, .64f), yaw);
            set[iron].Box(headAt + Vector3.up * .08f, new Vector3(.46f, .10f, .70f), yaw);
            set[head ?? glowWarm].Box(headAt - Vector3.up * .01f, new Vector3(.34f, .08f, .52f), yaw);
            lampSets.Add(set);
            if (real && lightCount < MaxLights)
            {
                var l = ExpansionKit.Light(parent, "Light source", Vector3.zero, new Color(1f, .82f, .6f), 2.6f, 20f);
                l.transform.position = headAt - Vector3.up * .3f;
                lightCount++;
            }
        }
        const int MaxLights = 120;
        static readonly List<GeoSet> lampSets = new List<GeoSet>();

        static void FlushLamps(string container)
        {
            var merged = new GeoSet(1f);
            foreach (var s in lampSets) foreach (var kv in s.parts) merged[kv.Key].AppendIndexed(kv.Value.ToMesh("lamp"));
            lampSets.Clear();
            Emit(merged, lampsRoot, "Street lamps " + container, "Lamps_" + container, ShadowCastingMode.Off);
        }

        // ---------------------------------------------------------------- sign lettering
        static Material signTextMat;
        static TextMesh SignText(Transform parent, string text, Vector3 world, float yaw, float characterSize, Color color)
        {
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (!signTextMat)
            {
                string path = Mats + "/HW_SignText.mat";
                var shader = Shader.Find("ProjectHollywood/World sign text") ?? throw new InvalidOperationException("World sign text shader missing");
                signTextMat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (!signTextMat) { signTextMat = new Material(shader); AssetDatabase.CreateAsset(signTextMat, path); }
                signTextMat.shader = shader; signTextMat.mainTexture = font.material.mainTexture; signTextMat.color = Color.white; EditorUtility.SetDirty(signTextMat);
            }
            var go = new GameObject("Sign text: " + text);
            go.transform.SetParent(parent, false); go.transform.SetPositionAndRotation(world, Quaternion.Euler(0f, yaw, 0f));
            var mesh = go.AddComponent<TextMesh>();
            mesh.text = text; mesh.font = font; mesh.fontSize = 64; mesh.characterSize = characterSize; mesh.anchor = TextAnchor.MiddleCenter;
            mesh.alignment = TextAlignment.Center; mesh.color = color;
            var r = go.GetComponent<MeshRenderer>(); r.sharedMaterial = signTextMat; r.shadowCastingMode = ShadowCastingMode.Off;
            go.isStatic = true;
            WorldTypography.Apply(mesh);
            return mesh;
        }

        // ---------------------------------------------------------------- gameplay layer

        static void GameplayLayer()
        {
            var spawns = W.Spawns.Select(s => Ground(s) + Vector3.up * .08f).ToArray();
            var match = ProjectSetup.CreateSceneMatchStateAndHud(new[] { Ground(new Vector3(0f, 0f, -20f)) + Vector3.up * .08f }, spawns);
            foreach (var s in match.survivorSpawnPoints)
            {
                var face = -s.position; face.y = 0f;
                s.rotation = Quaternion.LookRotation(face.sqrMagnitude > .01f ? face : Vector3.forward);
            }
            match.transform.SetParent(gameplay, true);
            GameObject.Find("SpawnPoints")?.transform.SetParent(gameplay, true);
        }

        /// <summary>The ground (or road) height under a point, from the layout's own function (the scene's colliders may not exist yet).</summary>
        static Vector3 Ground(Vector3 p)
        {
            var near = W.Nearest(p.x, p.z);
            float y = near.distance <= near.halfPaved + .2f && near.road >= 0 ? near.y : near.road < 0 && near.distance <= near.halfPaved + .2f ? 0f : W.GroundHeight(p.x, p.z, near);
            return new Vector3(p.x, y, p.z);
        }

        // The weather along the roads and the falling snow in the snowy lands.
        static void Atmosphere()
        {
            var go = new GameObject("Weather along the roads"); go.transform.SetParent(night, false);
            var atmosphere = go.AddComponent<WorldRegionAtmosphere>();
            var snowGo = new GameObject("Falling snow"); snowGo.transform.SetParent(go.transform, false);
            var ps = snowGo.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main; main.loop = true; main.playOnAwake = false; main.startLifetime = 9f; main.startSpeed = 0f; main.startSize = new ParticleSystem.MinMaxCurve(.04f, .09f);
            main.gravityModifier = .06f; main.maxParticles = Application.isMobilePlatform ? 600 : 1800; main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startColor = new Color(1f, 1f, 1f, .85f);
            var emission = ps.emission; emission.rateOverTime = 180f;
            var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Box; shape.scale = new Vector3(70f, 2f, 70f);
            var noise = ps.noise; noise.enabled = true; noise.strength = .35f; noise.frequency = .2f;
            var renderer = snowGo.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = Mat("SnowFlake", new Color(1f, 1f, 1f, .9f), 0f, 0f, null, null, new Color(.6f, .6f, .62f));
            renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
            atmosphere.snow = ps;
        }

        // The minimap's road map, saved compressed for phones.
        static void MapPicture()
        {
            var texture = WorldMapTexture.Draw(WorldMapTexture.Size);
            texture.Apply(false);
            string path = ResourceDir + "/WorldMap.png";
            File.WriteAllBytes(path, texture.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(path);
            if (AssetImporter.GetAtPath(path) is TextureImporter ti)
            {
                ti.textureType = TextureImporterType.Default; ti.wrapMode = TextureWrapMode.Clamp; ti.mipmapEnabled = true; ti.maxTextureSize = 2048;
                ti.textureCompression = TextureImporterCompression.Compressed; ti.sRGBTexture = true; ti.alphaSource = TextureImporterAlphaSource.None;
                ti.SaveAndReimport();
            }
        }

        // ---------------------------------------------------------------- report
        static int treeTotal, houseTotal;

        static void Stats()
        {
            var filters = UnityEngine.Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None).Where(f => f.sharedMesh).ToList();
            long Tris(Mesh m) { long n = 0; for (int i = 0; i < m.subMeshCount; i++) n += m.GetIndexCount(i) / 3; return n; }
            foreach (var g in filters.GroupBy(f => f.transform.root.name).OrderBy(g => g.Key))
                log.Add($"root {g.Key}: {g.Count()} renderers, {g.Sum(f => Tris(f.sharedMesh)):N0} triangles");
            log.Add($"lights: {UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Length}, colliders: {UnityEngine.Object.FindObjectsByType<Collider>(FindObjectsSortMode.None).Length}");
            long bytes = 0;
            foreach (var file in Directory.GetFiles(Meshes, "*.asset")) bytes += new FileInfo(file).Length;
            log.Add($"mesh assets on disk: {bytes / 1048576f:0.0} MB");
        }
    }
}
#endif
