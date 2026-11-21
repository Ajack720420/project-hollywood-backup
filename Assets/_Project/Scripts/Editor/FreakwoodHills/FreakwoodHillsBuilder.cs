#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ProjectHollywood.Editor.Expansion;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using L = ProjectHollywood.Gameplay.FreakwoodHillsLayout;

namespace ProjectHollywood.Editor.FreakwoodHills
{
    /// <summary>
    /// Builds Freakwood Hills (FreakwoodHillsLayout) from nothing into Scenes/FreakwoodHills.unity: Diddy's Beverly Hills
    /// château on its terrace with the pool garden, the motor court, the garage and the guest house; the Walk of Fame and
    /// the shop arcade; Bel Air Ln's villas and the tennis court; the hedge maze, the party tent and Palm Dr; the privacy
    /// hedge with its four locked gates; the hills with the FREAKWOOD sign; a sunny afternoon; and the gameplay layer a
    /// receipts match reads (spawns, Interior_/Yard_ markers, doors, hiding spots, vaults, pickups). Its own geometry is
    /// modelled here (Geo): stone walls pierced by arched openings, mouldings, mansard roofs, balustrades, columns. Re-running
    /// rebuilds the whole scene.
    /// </summary>
    public static partial class FreakwoodHillsBuilder
    {
        public const string ScenePath = "Assets/_Project/Scenes/FreakwoodHills.unity";
        public const string AssetRoot = "Assets/_Project/FreakwoodHills";
        public const string Output = "Recordings/FreakwoodHills_2026-11-03";
        const string Mats = AssetRoot + "/Generated/Materials";
        const string Meshes = AssetRoot + "/Generated/Meshes";
        const string Textures = AssetRoot + "/Generated/Textures";

        // Root names the runtime looks for (HouseLayout, ReceiptWorldPresenter, NightLightingDirector) keep their spelling.
        const string LotsRoot = HouseLayout.LotsRoot;
        const string PerimeterRoot = "05 Woodland buffer and security perimeter";

        static Transform groundRoot, lots, gameplay, markers, perimeter, chateauRoot, gardensRoot, estateRoot, villasRoot, blvdRoot, day, backdropRoot, interiorRoot;
        static System.Random rng;
        static readonly List<string> log = new List<string>();
        static int interiorCount, yardCount;

        [MenuItem("ProjectHollywood/Freakwood Hills/Build Level")]
        public static void Build()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Directory.CreateDirectory(Output);
            ResetState();
            MapLandmarks.ActiveScene = L.Scene;
            PrepareFolders();
            FreakwoodHillsBirds.EnsureClip();
            FreakwoodHillsRainSounds.EnsureClips();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            groundRoot = Root("01 Ground, terraces and streets");
            lots = Root(LotsRoot);
            gameplay = Root("03 Networked gameplay");
            markers = Root("04 Traversal checkpoints");
            perimeter = Root(PerimeterRoot);
            chateauRoot = Root("06 The chateau");
            gardensRoot = Root("07 Pool garden, maze and party tent");
            estateRoot = Root("08 Motor court, garage, guest house and tennis");
            day = Root(NightLightingRules.DayMarker);
            blvdRoot = Root("10 Walk of Fame and the shops");
            villasRoot = Root("11 Bel Air Ln");
            interiorRoot = Root("12 Interiors");
            backdropRoot = Root("13 The hills and the city all round");

            Materials();
            Ground();
            Chateau();
            ChateauInterior();
            Gardens();
            Estate();
            Villas();
            Boulevard();
            Perimeter();
            Backdrop();
            StreetDressing();
            GameplayLayer();
            Crowd();
            Lighting();
            SunShower();
            BirdFlocks();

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
            // Where the triangles are: by scene root, and the heaviest meshes by total (count x size).
            foreach (var g in filters.GroupBy(f => f.transform.root.name).OrderByDescending(g => g.Sum(f => Tris(f.sharedMesh))))
                log.Add($"tris by root {g.Key}: {g.Sum(f => Tris(f.sharedMesh)):N0} in {g.Count()} renderers");
            foreach (var g in filters.GroupBy(f => f.sharedMesh).OrderByDescending(g => g.Count() * Tris(g.Key)).Take(25))
                log.Add($"heavy mesh {g.Key.name}: {g.Count()} x {Tris(g.Key):N0} = {g.Count() * Tris(g.Key):N0}");
            log.Insert(0, $"Freakwood Hills built: interiors {interiorCount}, yards {yardCount}, network objects {UnityEngine.Object.FindObjectsByType<Unity.Netcode.NetworkObject>(FindObjectsSortMode.None).Length}, renderers {renderers}, triangles {tris:N0}, meshes {pendingCount}");
            File.WriteAllLines(Output + "/build.txt", log);
            Debug.Log("[FreakwoodHills] " + log[0]);
        }

        /// <summary>Build, save, reopen (fresh NetworkObject ids), validate and bake the players' navigation. Review shots run in a
        /// fresh process (FreakwoodHillsValidation.Capture): meshes rebuilt in this one can still draw from stale buffers.</summary>
        public static void BuildAndVerify()
        {
            Build();
            FinalizeNetworkIds();
            FreakwoodHillsValidation.Run();
            FreakwoodHillsValidation.BakeNavigation();
        }

        // In-scene NetworkObjects get their GlobalObjectIdHash in OnValidate, which only sees the saved scene's ids: reopen,
        // touch every one and save again (the Detroit expansion hit duplicate hashes without this).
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
            Debug.Log($"[FreakwoodHills] network ids: {all.Length} objects, {dupes} duplicate hashes");
            if (dupes > 0) throw new InvalidOperationException("Duplicate NetworkObject hashes: " + dupes);
        }

        static void ResetState()
        {
            log.Clear(); interiorCount = yardCount = 0; meshNames.Clear(); matCache.Clear(); pendingMeshes.Clear(); pendingCount = 0;
            guestSpawns.Clear(); hunterSpawns.Clear(); reservedDoors.Clear(); palmMats.Clear();
            rng = new System.Random(2026_11_03);
        }

        // ---------------------------------------------------------------- folders, meshes, renderers

        static void PrepareFolders()
        {
            EnsureFolder(Mats); EnsureFolder(Textures);
            // Meshes are generated afresh each build (new assets, so nothing draws from a stale buffer of an overwritten one).
            if (AssetDatabase.IsValidFolder(Meshes)) AssetDatabase.DeleteAsset(Meshes);
            EnsureFolder(Meshes);
        }

        static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder)) return;
            string parent = System.IO.Path.GetDirectoryName(folder).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(folder));
        }

        static Transform Root(string name) => new GameObject(name).transform;
        static Transform Group(Transform parent, string name) { var t = new GameObject(name).transform; t.SetParent(parent, false); return t; }
        static string PathOf(Transform t) => t.parent ? PathOf(t.parent) + "/" + t.name : t.name;
        static float Rand(float a, float b) => (float)(a + rng.NextDouble() * (b - a));
        static bool Chance(double p) => rng.NextDouble() < p;

        static readonly Dictionary<string, int> meshNames = new Dictionary<string, int>();
        static readonly List<(Mesh mesh, string path)> pendingMeshes = new List<(Mesh, string)>();
        static int pendingCount;

        /// <summary>Names a generated mesh and queues it to be saved as an asset with the rest at the end of the build.</summary>
        static Mesh Queue(Mesh mesh, string name)
        {
            string clean = new string(name.Select(c => char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : '_').ToArray());
            if (clean.Length > 70) clean = clean.Substring(0, 70);
            meshNames.TryGetValue(clean, out int count); meshNames[clean] = count + 1;
            string unique = count == 0 ? clean : clean + "_" + count;
            mesh.name = "FH_" + unique;
            pendingMeshes.Add((mesh, Meshes + "/FH_" + unique + ".asset"));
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
                var go = new GameObject(name + " - " + kv.Key.name.Replace("FH_", ""));
                go.transform.SetParent(parent, false);
                go.AddComponent<MeshFilter>().sharedMesh = Queue(kv.Value.ToMesh(name), name + "_" + kv.Key.name);
                var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = kv.Key;
                r.shadowCastingMode = kv.Key.renderQueue >= 3000 ? ShadowCastingMode.Off : shadows; r.receiveShadows = receiveShadows;
                go.isStatic = true;
                made.Add(go);
            }
            set.parts.Clear();
            return made;
        }

        /// <summary>Collision boxes (in the parent's space), grouped onto one object per facing so a building's hundred boxes are a
        /// handful of objects.</summary>
        static void Colliders(Transform parent, string name, IEnumerable<(Vector3 centre, Vector3 size, Quaternion rotation)> boxes)
        {
            var groups = new Dictionary<int, Transform>();
            foreach (var (centre, size, rotation) in boxes)
            {
                if (size.x < .01f || size.y < .01f || size.z < .01f) continue;
                int key = Mathf.RoundToInt(rotation.eulerAngles.y * 10f) % 3600;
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

        // ---------------------------------------------------------------- materials

        static readonly Dictionary<string, Material> matCache = new Dictionary<string, Material>();

        /// <summary>A URP Lit material saved under FreakwoodHills/Generated (refilled on re-runs).</summary>
        static Material Mat(string name, Color color, float smoothness = .3f, float metallic = 0f, Texture albedo = null, Texture normal = null,
            Color? emission = null, float normalScale = 1f)
        {
            if (matCache.TryGetValue(name, out var cached) && cached) return cached;
            string path = Mats + "/FH_" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            if (!m) { m = new Material(lit); AssetDatabase.CreateAsset(m, path); }
            m.shader = lit;
            m.SetColor("_BaseColor", color); m.SetFloat("_Smoothness", smoothness); m.SetFloat("_Metallic", metallic);
            m.SetTexture("_BaseMap", albedo); m.SetTextureScale("_BaseMap", Vector2.one);
            if (normal) { m.SetTexture("_BumpMap", normal); m.SetFloat("_BumpScale", normalScale); m.EnableKeyword("_NORMALMAP"); }
            else { m.SetTexture("_BumpMap", null); m.DisableKeyword("_NORMALMAP"); }
            if (emission.HasValue)
            {
                m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", emission.Value);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            else { m.DisableKeyword("_EMISSION"); m.SetColor("_EmissionColor", Color.black); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack; }
            if (color.a < .99f)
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
                m.renderQueue = -1; m.SetOverrideTag("RenderType", "Opaque"); m.SetShaderPassEnabled("ShadowCaster", true);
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

        const string ExtTex = "Assets/_Project/MansionExterior20261019/Textures/", WpTex = "Assets/_Project/WhiteParty/Textures/", ApTex = "Assets/_Project/AfterParty/Textures/";

        // Stone and building.
        static Material limestone, trim, rustic, slate, lead, glass, frame, iron, gold, lanternGlow, plaster, ceiling, marbleFloor, oak, carpet, doorWood, whitePaint, darkGlass;
        // Ground.
        static Material lawn, travertine, paver, gravel, terrazzo, star, asphalt, concrete, curb, roadPaint, hedge, mulch, poolTile, waterline, water, villaWater, fountainWater, poolFloor;
        // Other buildings and dressing.
        static Material stucco, stuccoPink, clayTile, awning, canvas, flowerPink, flowerWhite, flowerRed, blackPaint, chrome, chaparral, tennisBlue, tennisGreen, courtLine, windscreen, signBlack, brass;

        static void Materials()
        {
            var ashlar = AshlarTextures();
            var marble = ExtTex + "Marble012";
            limestone = Mat("Limestone", new Color(.87f, .81f, .71f), .2f, 0f, ashlar.albedo, ashlar.normal, null, .65f);
            trim = Mat("LimestoneTrim", new Color(.88f, .83f, .75f), .26f, 0f, Tex(marble, "_Color"), Tex(marble, "_NormalGL"), null, .35f);
            rustic = Mat("RusticatedBase", new Color(.78f, .73f, .64f), .16f, 0f, ashlar.albedo, ashlar.normal, null, 1.4f);
            var slates = SlateTextures();
            slate = Mat("Slate", new Color(.36f, .38f, .44f), .55f, 0f, slates.albedo, slates.normal, null, 1f);
            lead = Mat("LeadFlashing", new Color(.2f, .21f, .23f), .45f, .55f);
            glass = Mat("WindowGlass", new Color(.14f, .19f, .23f, .34f), .96f);
            darkGlass = Mat("DarkGlass", new Color(.16f, .21f, .26f), .95f, .55f);
            frame = Mat("WindowFrameBronze", new Color(.11f, .085f, .065f), .45f, .1f);
            iron = Mat("WroughtIron", new Color(.03f, .03f, .034f), .35f, .55f);
            gold = Mat("GildedBrass", new Color(1f, .77f, .4f), .74f, 1f);
            brass = Mat("Brass", new Color(.86f, .66f, .34f), .6f, .9f);
            lanternGlow = Mat("LanternGlow", new Color(1f, .86f, .62f), .4f, 0f, null, null, new Color(1.6f, 1.15f, .62f));
            var wallPlaster = Desaturated(Tex(WpTex + "Plaster001", "_Color"), "WallPlaster_v1", .35f, .78f);
            plaster = Mat("InteriorPlaster", new Color(.96f, .945f, .92f), .14f, 0f, Desaturated(Tex(WpTex + "Plaster001", "_Color"), "WallPaint_v1", .3f, .8f, .2f), Tex(WpTex + "Plaster001", "_NormalGL"), null, .1f);
            ceiling = Mat("Ceiling", new Color(.97f, .96f, .94f), .1f);
            var marbleTiles = MarbleTileTextures();
            marbleFloor = Mat("MarbleFloor", new Color(.85f, .84f, .82f), .6f, 0f, marbleTiles.albedo, marbleTiles.normal);
            oak = Mat("HerringboneOak", new Color(.95f, .82f, .68f), .5f, 0f, Tex(WpTex + "WoodFloor054", "_Color"), Tex(WpTex + "WoodFloor054", "_NormalGL"), null, .6f);
            // The carpet photo is a deep red: ivory has to be drawn out of it, a tint only made it blood-coloured.
            carpet = Mat("IvoryCarpet", new Color(.9f, .87f, .81f), .05f, 0f, Desaturated(Tex(WpTex + "Carpet001", "_Color"), "IvoryCarpet_v1", .06f, .76f, .3f), Tex(WpTex + "Carpet001", "_NormalGL"), null, .3f);
            doorWood = Mat("WalnutDoor", new Color(.2f, .12f, .075f), .52f);
            whitePaint = Mat("WhitePaint", new Color(.8f, .8f, .78f), .45f);
            // Weathered teak for the benches and loungers (made here first so every later Mat("Teak") gets this one).
            Mat("Teak", new Color(.44f, .31f, .21f), .48f);

            var lawnSource = Existing("Assets/_Project/EnvironmentTextures20261019/Materials/ImgGenFlint_LivingLawn_Lawn_Maintained_V0_KitUV.mat");
            // It has been raining: every hard surface out of doors is darker and glossier than it would be dry, so the sky lies in it.
            lawn = Mat("ManicuredLawn", new Color(.74f, .86f, .62f), .2f, 0f, Desaturated(lawnSource.GetTexture("_BaseMap"), "LawnGrass_v1", .62f), lawnSource.GetTexture("_BumpMap"));
            travertine = Mat("Travertine", new Color(.74f, .7f, .62f), .55f, 0f, Tex(ExtTex + "Tiles139", "_Color"), Tex(ExtTex + "Tiles139", "_NormalGL"), null, .7f);
            paver = Mat("EstatePavers", new Color(.74f, .69f, .6f), .45f, 0f, Tex(ExtTex + "PavingStones122", "_Color"), Tex(ExtTex + "PavingStones122", "_NormalGL"));
            // The ground photo is an orange clay in big blotches: mostly grey, calmer and finer, it reads as the pale fines of a garden path.
            gravel = Mat("DecomposedGranite", new Color(.76f, .7f, .58f), .2f, 0f, Desaturated(Tex(ApTex + "Ground068", "_Color"), "GraniteFines_v1", .22f, .62f, .55f), Tex(ApTex + "Ground068", "_NormalGL"));
            gravel.SetTextureScale("_BaseMap", Vector2.one * 2f); gravel.SetTextureScale("_BumpMap", Vector2.one * 2f);
            var tz = TerrazzoTextures();
            terrazzo = Mat("BlackTerrazzo", Color.white, .75f, 0f, tz.terrazzo, null);
            star = Mat("WalkOfFameStar", Color.white, .78f, .15f, tz.star, null);
            var asphaltSource = Existing("Assets/_Project/EnvironmentTextures20261019/Materials/ImgGenFlint_WeatheredAsphalt_Asphalt_Drive_V0_4mUV.mat");
            asphalt = Mat("SunBleachedAsphalt", new Color(.46f, .46f, .48f), .5f, 0f, asphaltSource.GetTexture("_BaseMap"), asphaltSource.GetTexture("_BumpMap"));
            var concreteSource = Existing("Assets/_Project/EnvironmentTextures20261019/Materials/ImgGenFlint_AgedConcrete_Concrete_Aged_V0_4mUV.mat");
            concrete = Mat("Sidewalk", new Color(.72f, .7f, .67f), .38f, 0f, concreteSource.GetTexture("_BaseMap"), concreteSource.GetTexture("_BumpMap"));
            curb = Mat("Curb", new Color(.8f, .79f, .76f), .18f);
            roadPaint = Mat("RoadPaint", new Color(.95f, .95f, .92f), .45f);
            // The estate's clipped boxwood leaves, small (hedges here are seen up close, from inside the maze), flattened of their
            // painted rosettes and tinted a natural box green (the estate's copy read neon in the LA sun).
            var hedgeLeaves = HedgeLeaves();
            hedge = Mat("ClippedHedge", new Color(.58f, .64f, .44f), .18f, 0f, hedgeLeaves.albedo, hedgeLeaves.normal, null, 1f);
            hedge.SetTextureScale("_BaseMap", Vector2.one * 3f); hedge.SetTextureScale("_BumpMap", Vector2.one * 3f);
            mulch = Existing("Assets/_Project/MansionExterior20261019/Materials/Planter bark mulch - Flint Rocks010.mat");
            poolTile = Existing("Assets/_Project/MansionExterior20261019/Materials/Pool mosaic - Flint Tiles002.mat");
            waterline = Existing("Assets/_Project/MansionExterior20261019/Materials/Pool waterline glass mosaic - Flint Tiles002.mat");
            water = PoolWaterMaterial();
            // The main pool's depth slopes from the steps (minZ) to the deep end (maxZ); the villas' pools are level.
            {
                var pl = L.Pool; float shallowDepth = -.07f - PoolShallowFloor, deepDepth = -.07f - L.PoolDeep;
                float slope = (deepDepth - shallowDepth) / (pl.maxZ - pl.minZ);
                water.SetVector("_DepthPlane", new Vector4(0f, slope, shallowDepth - slope * pl.minZ, 0f));
            }
            villaWater = PoolWaterMaterial("FH_VillaPoolWater", new Vector4(0f, 0f, -.07f - VillaPoolFloor, 0f));
            fountainWater = PoolWaterMaterial("FH_FountainWater", new Vector4(0f, 0f, .35f, 0f));
            poolFloor = Mat("PoolFloor", new Color(.04f, .26f, .42f), .5f, 0f, Tex(ExtTex + "Tiles002", "_Color"), Tex(ExtTex + "Tiles002", "_NormalGL"), null, .5f);

            stucco = Mat("WhiteStucco", new Color(.98f, .97f, .94f), .1f, 0f, wallPlaster, Tex(WpTex + "Plaster001", "_NormalGL"), null, .8f);
            stuccoPink = Mat("PinkStucco", new Color(1f, .82f, .8f), .1f, 0f, wallPlaster, Tex(WpTex + "Plaster001", "_NormalGL"), null, .8f);
            clayTile = Mat("ClayTile", new Color(1f, .66f, .5f), .4f, 0f, Tex(ApTex + "RoofingTiles014B", "_Color"), Tex(ApTex + "RoofingTiles014B", "_NormalGL"));
            awning = Mat("BlackCanvasAwning", new Color(.045f, .045f, .05f), .22f, 0f, Tex(WpTex + "Fabric076", "_Color"), Tex(WpTex + "Fabric076", "_NormalGL"), null, .6f);
            canvas = Mat("TentCanvas", new Color(.86f, .86f, .84f), .15f, 0f, null, Tex(WpTex + "Fabric076", "_NormalGL"), null, .3f);
            var leaves = Tex(ExtTex + "Foliage001", "_Color"); var leafNormal = Tex(ExtTex + "Foliage001", "_NormalGL");
            // Flowers in clean colour over the leaves' relief (the leaf albedo turned pink and white muddy brown).
            flowerPink = Mat("Bougainvillea", new Color(.93f, .2f, .56f), .25f, 0f, null, leafNormal, null, 1.2f);
            flowerWhite = Mat("Hydrangea", new Color(.95f, .95f, .92f), .2f, 0f, null, leafNormal, null, 1.2f);
            flowerRed = Mat("Geranium", new Color(.85f, .1f, .12f), .25f, 0f, null, leafNormal, null, 1.2f);
            blackPaint = Mat("BlackEnamel", new Color(.08f, .085f, .10f), .42f, .15f);
            chrome = Mat("Chrome", new Color(.78f, .8f, .82f), .85f, 1f);
            chaparral = Mat("Chaparral", new Color(.22f, .3f, .17f), .05f, 0f, leaves, null);
            tennisBlue = Mat("TennisCourtBlue", new Color(.16f, .36f, .58f), .25f);
            tennisGreen = Mat("TennisSurround", new Color(.18f, .42f, .3f), .25f);
            courtLine = Mat("CourtLine", new Color(.95f, .95f, .93f), .3f);
            windscreen = Mat("WindscreenGreen", new Color(.05f, .16f, .1f), .2f, 0f, Tex(WpTex + "Fabric076", "_Color"), null);
            signBlack = Mat("SignBlack", new Color(.02f, .02f, .022f), .6f);
            DecorMaterials();
        }

        // ---------------------------------------------------------------- ground

        static void Ground()
        {
            // The whole site is one flat lawn at y 0 with collision (cut round the pools, which you can swim in); paving, roads
            // and beds are thin render layers on it.
            var g = new GeoSet(4f);
            float F = L.Fence + 3f;
            var holes = new List<L.Patch> { L.Pool, VillaPoolWorld(false), VillaPoolWorld(true) };
            foreach (var (x0, z0, x1, z1) in CutRects(-F, -F, F, F, holes))
            {
                Surface(g, lawn, x0, z0, x1, z1, 0f);
                Collider(groundRoot, "Ground collision", new Vector3((x0 + x1) * .5f, -.3f, (z0 + z1) * .5f), new Vector3(x1 - x0, .6f, z1 - z0));
            }
            Emit(g, groundRoot, "Ground lawn", ShadowCastingMode.Off);
        }

        /// <summary>
        /// The rectangle (x0,z0)-(x1,z1) less the holes (axis-aligned, apart): a grid on every hole edge, the cells outside the
        /// holes merged along each row, so the ground needs few pieces and few collision boxes.
        /// </summary>
        static List<(float, float, float, float)> CutRects(float x0, float z0, float x1, float z1, List<L.Patch> holes)
        {
            var xs = new List<float> { x0, x1 }; var zs = new List<float> { z0, z1 };
            foreach (var h in holes) { xs.Add(h.minX); xs.Add(h.maxX); zs.Add(h.minZ); zs.Add(h.maxZ); }
            xs = xs.Distinct().OrderBy(v => v).ToList(); zs = zs.Distinct().OrderBy(v => v).ToList();
            var result = new List<(float, float, float, float)>();
            for (int j = 0; j + 1 < zs.Count; j++)
            {
                float za = zs[j], zb = zs[j + 1]; float? start = null;
                for (int i = 0; i + 1 < xs.Count; i++)
                {
                    float xa = xs[i], xb = xs[i + 1];
                    float cx = (xa + xb) * .5f, cz = (za + zb) * .5f;
                    bool cut = holes.Any(h => cx > h.minX && cx < h.maxX && cz > h.minZ && cz < h.maxZ);
                    if (!cut && start == null) start = xa;
                    if (cut && start != null) { result.Add((start.Value, za, xa, zb)); start = null; }
                }
                if (start != null) result.Add((start.Value, za, xs[xs.Count - 1], zb));
            }
            return result;
        }

        /// <summary>A flat render-only surface (paving, lawn panels, road) a little over the ground.</summary>
        static void Surface(GeoSet set, Material m, float x0, float z0, float x1, float z1, float y) =>
            set[m].Quad(new Vector3(x0, y, z0), new Vector3(x1, y, z0), new Vector3(x1, y, z1), new Vector3(x0, y, z1), Vector3.up);

        // ---------------------------------------------------------------- the perimeter

        // A clipped ficus privacy hedge round the whole site (4 m, with continuous invisible collision behind it), broken only at
        // the four gates: limestone piers with lanterns and urns and a pair of locked iron gates (the raid gates:
        // ReceiptWorldPresenter.FindGates pairs the "Locked gate frame" piers 9 m apart). Where the Walk of Fame runs out
        // past the line the Feds have parked a barricade across it.
        static void Perimeter()
        {
            var root = Group(perimeter, "Privacy hedge and estate gates");
            float F = L.Fence;
            var sides = new[] { (new Vector3(-F, 0, -F), new Vector3(F, 0, -F)), (new Vector3(F, 0, -F), new Vector3(F, 0, F)), (new Vector3(F, 0, F), new Vector3(-F, 0, F)), (new Vector3(-F, 0, F), new Vector3(-F, 0, -F)) };
            var set = new GeoSet(2f);
            for (int s = 0; s < 4; s++)
            {
                var (a, b) = sides[s];
                var dir = (b - a).normalized; float length = (b - a).magnitude;
                var inward = Vector3.Cross(dir, Vector3.up);
                // Collision: a box centred on this side's gate (the raid opens the one nearest the gate), and the rest.
                var gate = L.Gates.First(gg => Mathf.Abs(Vector3.Dot(gg - a, inward)) < 1f);
                float gu = Vector3.Dot(gate - a, dir);
                void Boundary(float u0, float u1)
                {
                    // In the hedge itself (it has no collision of its own), taller than it so nobody hops over.
                    var c = a + dir * ((u0 + u1) * .5f) + Vector3.up * 3.4f + inward * .9f;
                    var go = new GameObject("Solid continuous boundary"); go.transform.SetParent(root, false);
                    go.transform.SetPositionAndRotation(c, Quaternion.LookRotation(inward));
                    go.AddComponent<BoxCollider>().size = new Vector3(u1 - u0 + .8f, 6.8f, 1.7f);
                }
                Boundary(gu - 20f, gu + 20f);
                Boundary(-1f, gu - 20f); Boundary(gu + 20f, length + 1f);
                // The hedge, in runs between the gate's piers and the corners (and the Walk of Fame's barricade).
                var gaps = new List<(float, float)> { (gu - 5.2f, gu + 5.2f) };
                if (s == 0 || s == 2)
                {
                    float w0 = s == 0 ? L.WalkWest + F : F - L.WalkEast, w1 = s == 0 ? L.WalkEast + F : F - L.WalkWest;
                    gaps.Add((w0, w1));
                }
                gaps.Sort((p, q) => p.Item1.CompareTo(q.Item1));
                float cursor = -.8f;
                foreach (var (g0, g1) in gaps.Append((length + .8f, length + .8f)))
                {
                    if (g0 - cursor > .3f) HedgeRun(set[hedge], a + dir * cursor + inward * .9f, a + dir * g0 + inward * .9f, 4.2f, 1.7f);
                    cursor = g1;
                }
                // Behind the hedge, the neighbours' tall cypress screen (just shapes, over the hedge line).
                for (float u = 6f; u < length - 6f; u += Rand(9f, 14f))
                {
                    if (gaps.Any(gp => u > gp.Item1 - 3f && u < gp.Item2 + 3f)) continue;
                    CypressShape(set, a + dir * u - inward * Rand(2.5f, 4f), Rand(7f, 10.5f));
                }
            }
            Emit(set, root, "Privacy hedge");
            foreach (var gate in L.Gates) EstateGate(root, gate);
            foreach (int s in new[] { -1, 1 }) Barricade(root, new Vector3((L.WalkWest + L.WalkEast) * .5f, 0, s * (F - .5f)));
        }

        /// <summary>A clipped hedge between two ground points: rounded over at the top, a little narrower up there than at the
        /// foot, its faces gently billowing where the shears have left the growth (render only; callers add the collider).</summary>
        static void HedgeRun(Geo g, Vector3 a, Vector3 b, float height, float thickness)
        {
            b.y = a.y;
            g.Sweep(a, b, HedgeProfile(height, thickness), height < 1.2f ? .9f : 1.2f, HedgeBump);
        }

        // Foot to foot over the top: rows about every .8 m up the sides, three steps round each shoulder, a crown line on wide tops.
        static Vector2[] HedgeProfile(float height, float thickness)
        {
            float half = thickness * .5f, radius = Mathf.Min(.34f, Mathf.Min(half * .8f, height * .4f)), side = height - radius;
            var rise = new List<Vector2>();
            int rows = Mathf.Max(1, Mathf.RoundToInt(side / .8f));
            for (int i = 0; i < rows; i++) rise.Add(new Vector2(half, side * i / rows));
            for (int i = 0; i <= 3; i++)
            {
                float a = i / 3f * Mathf.PI * .5f;
                rise.Add(new Vector2(half - radius + Mathf.Cos(a) * radius, side + Mathf.Sin(a) * radius));
            }
            for (int i = 0; i < rise.Count; i++) rise[i] = new Vector2(rise[i].x * (1f - .05f * rise[i].y / height), rise[i].y);
            var profile = new List<Vector2>(rise.Count * 2 + 1);
            for (int i = 0; i < rise.Count; i++) profile.Add(new Vector2(-rise[i].x, rise[i].y));
            if (half - radius > .3f) profile.Add(new Vector2(0f, height));
            for (int i = rise.Count - 1; i >= 0; i--) profile.Add(rise[i]);
            return profile.ToArray();
        }

        // How far the growth stands proud of the clipped line, in metres: a slow swell and a finer lumpiness.
        static float HedgeBump(Vector3 p) =>
            (Mathf.PerlinNoise(p.x * .55f + 31.7f, p.z * .55f + p.y * .8f + 11.3f) - .5f) * .22f +
            (Mathf.PerlinNoise(p.x * 1.7f + p.y * 1.3f + 5.1f, p.z * 1.7f - p.y * 1.1f + 77.9f) - .5f) * .1f;

        // The gate: two rusticated limestone piers (the "Locked gate frame" pair the raid finds), each with a cornice cap, a
        // lantern and an urn, and two leaves of black iron with gilded finials, chained shut. The leaves are their own renderers
        // (under 10 m across) so the raid can hide them when the Feds blow the gate.
        static void EstateGate(Transform root, Vector3 gate)
        {
            var g = Group(root, "Estate gate " + gate);
            var inward = -gate; inward.y = 0; inward.Normalize();
            var along = Vector3.Cross(Vector3.up, inward);
            var set = new GeoSet(1.2f);
            var rot = Quaternion.LookRotation(inward);
            foreach (int s in new[] { -1, 1 })
            {
                var foot = gate + along * (s * 4.5f);
                var frame = new GameObject("Locked gate frame").transform; frame.SetParent(g, false); frame.position = foot;
                set[rustic].Bevel(foot + Vector3.up * 1.6f, new Vector3(1.1f, 3.2f, 1.1f), rot, .03f);
                set[trim].Bevel(foot + Vector3.up * 3.28f, new Vector3(1.3f, .16f, 1.3f), rot, .03f);
                set[trim].Bevel(foot + Vector3.up * 3.42f, new Vector3(1.16f, .12f, 1.16f), rot, .02f);
                Urn(set[trim], foot + Vector3.up * 3.48f, .42f);
                Lantern(set, foot + Vector3.up * 2.35f + inward * .62f, .9f);
                Collider(g, "Gate pier collision", foot + Vector3.up * 1.7f, new Vector3(1.1f, 3.4f, 1.1f), rot.eulerAngles.y);
            }
            Emit(set, g, "Estate gate piers");
            // Leaves: frames, bars rising to the middle with spear tops, a crest rail; the padlock where they meet.
            var leaves = new GeoSet(1f);
            var leafSet = leaves[iron];
            foreach (int s in new[] { -1, 1 })
            {
                var hinge = gate + along * (s * 3.95f);
                var mid = gate + along * (s * .03f);
                var lr = Quaternion.LookRotation(along * s);
                float w = 3.9f;
                Vector3 P(float u, float y) => hinge - along * (s * u) + Vector3.up * y;
                leafSet.Box((P(0, 0) + P(w, 0)) * .5f + Vector3.up * .18f, new Vector3(.08f, .08f, w), lr);
                leafSet.Box((P(0, 0) + P(w, 0)) * .5f + Vector3.up * 1.2f, new Vector3(.06f, .06f, w), lr);
                leafSet.Box(P(.04f, 1.55f), new Vector3(.09f, 3.1f, .09f), lr);
                leafSet.Box(P(w - .04f, 1.4f), new Vector3(.09f, 2.8f, .09f), lr);
                for (float u = .2f; u < w - .1f; u += .14f)
                {
                    float top = 2.4f + Mathf.Sin(u / w * Mathf.PI * .5f) * .6f;
                    leafSet.Box(P(u, top * .5f + .1f), new Vector3(.022f, top - .1f, .022f), lr);
                    leaves[gold].Box(P(u, top + .06f), new Vector3(.04f, .12f, .04f), lr * Quaternion.Euler(0, 0, 45));
                }
                // A scrolled crest band.
                leafSet.Box((P(0, 0) + P(w, 0)) * .5f + Vector3.up * 2.25f, new Vector3(.05f, .05f, w), lr);
            }
            leaves[gold].Box(gate + Vector3.up * 1.2f, new Vector3(.18f, .24f, .1f), rot);
            Emit(leaves, g, "Estate gate leaves");
            // The closed gate's collision is the boundary box (the raid splits it); the leaves themselves don't collide.
        }

        static void Barricade(Transform root, Vector3 at)
        {
            var g = Group(root, "Feds barricade across the Walk of Fame");
            var set = new GeoSet(1f);
            var white = Mat("BarricadeWhite", new Color(.95f, .95f, .93f), .35f); var orange = Mat("BarricadeOrange", new Color(1f, .45f, .08f), .35f);
            for (float x = L.WalkWest + 1.2f; x < L.WalkEast - 1f; x += 2.6f)
            {
                var c = new Vector3(x, 0, at.z);
                foreach (float y in new[] { .55f, .95f }) set[y > .7f ? orange : white].Box(c + Vector3.up * y, new Vector3(2.3f, .2f, .05f));
                foreach (int s in new[] { -1, 1 }) set[white].Box(c + new Vector3(s * 1.05f, .55f, 0), new Vector3(.06f, 1.1f, .5f));
            }
            Emit(set, g, "Barricade");
        }

        // ---------------------------------------------------------------- lighting: a sunny afternoon

        static void Lighting()
        {
            ProjectSetup.SetupSceneLightingAndCamera("Freakwood Hills overview camera", new Vector3(-20, 60, -95));
            var camera = Camera.main; camera.transform.LookAt(new Vector3(-6, 0, 10)); camera.farClipPlane = 900;
            var sun = GameObject.Find("Directional Light").GetComponent<Light>();
            sun.name = "Sun"; sun.transform.SetParent(day, true);
            // From the south-south-west, about 50 degrees up: the château's garden front and the pool are in full sun.
            sun.transform.rotation = Quaternion.Euler(50f, 22f, 0f);
            sun.color = new Color(1f, .95f, .86f); sun.intensity = 1.9f;   // the shower takes up to a quarter of this off (SunShowerRules)
            sun.shadows = LightShadows.Soft; sun.shadowStrength = 1f; sun.shadowBias = .06f; sun.shadowNormalBias = .5f;
            RenderSettings.sun = sun;

            var sky = DaySky(-sun.transform.forward);
            RenderSettings.skybox = sky;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            // Authored for the Brightness setting's default 2.5x (GameplayBrightness scales these).
            RenderSettings.ambientSkyColor = new Color(.27f, .31f, .37f);
            RenderSettings.ambientEquatorColor = new Color(.25f, .25f, .235f);
            RenderSettings.ambientGroundColor = new Color(.165f, .15f, .125f);
            RenderSettings.ambientIntensity = 1f;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox; RenderSettings.reflectionIntensity = .5f;
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared; RenderSettings.fogDensity = .0042f;
            // A warm LA haze over the distance rather than a blue mist.
            RenderSettings.fogColor = new Color(.75f, .78f, .8f);
            camera.clearFlags = CameraClearFlags.Skybox; camera.backgroundColor = RenderSettings.fogColor; camera.allowHDR = true;
            if (!camera.TryGetComponent<UniversalAdditionalCameraData>(out var data)) data = camera.gameObject.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = true; data.requiresDepthTexture = true;
            var volume = day.gameObject.AddComponent<Volume>(); volume.isGlobal = true; volume.priority = 100; volume.sharedProfile = DayGrade();
        }

        // The pools and fountains (ProjectHollywood/Pool water). The floor's tiles and the sky do most of the work.
        /// <summary>The main pool's floor at the steps (its deep end is L.PoolDeep); the villa pools' level floor.</summary>
        const float PoolShallowFloor = -1.2f, VillaPoolFloor = -1.55f;

        static Material PoolWaterMaterial() => PoolWaterMaterial("FH_PoolWater", new Vector4(0f, 0f, 1.6f, 0f));

        static Material PoolWaterMaterial(string name, Vector4 depthPlane)
        {
            string path = Mats + "/" + name + ".mat";
            var shader = Shader.Find("ProjectHollywood/Pool water") ?? throw new InvalidOperationException("Pool water shader missing");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
            m.shader = shader; m.shaderKeywords = new string[0]; m.renderQueue = -1;
            m.SetTexture("_Ripples", WaterRipples().normal);
            m.SetColor("_Zenith", new Color(.24f, .47f, .82f)); m.SetColor("_Horizon", new Color(.66f, .77f, .88f));
            m.SetVector("_DepthPlane", depthPlane);
            // Clear water: the floor shows through the shallows and fades towards the deep end.
            m.SetFloat("_Murk", .24f);
            m.SetColor("_Shallow", new Color(.08f, .5f, .58f));
            m.SetColor("_Body", new Color(.015f, .13f, .26f));
            EditorUtility.SetDirty(m);
            return m;
        }

        static Material DaySky(Vector3 sunDirection)
        {
            string path = Mats + "/FH_LADaySky.mat";
            var shader = Shader.Find("ProjectHollywood/LA day sky") ?? throw new InvalidOperationException("LA day sky shader missing");
            var sky = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!sky) { sky = new Material(shader); AssetDatabase.CreateAsset(sky, path); }
            sky.shader = shader;
            sky.SetColor("_Zenith", new Color(.24f, .47f, .82f)); sky.SetColor("_Horizon", new Color(.66f, .77f, .88f));
            sky.SetColor("_Haze", new Color(.82f, .82f, .8f)); sky.SetFloat("_HazeHeight", .11f);
            sky.SetVector("_SunDirection", sunDirection); sky.SetColor("_SunColor", new Color(1f, .95f, .84f));
            sky.SetFloat("_SunSize", 1.5f); sky.SetFloat("_SunBrightness", 16f); sky.SetFloat("_SunGlow", .32f);
            sky.SetFloat("_CloudCover", .5f); sky.SetColor("_CloudColor", new Color(1f, 1f, 1f)); sky.SetColor("_CloudShade", new Color(.5f, .56f, .66f));
            sky.SetColor("_StormSky", new Color(.27f, .33f, .43f)); sky.SetFloat("_StormAmount", .95f);
            sky.SetFloat("_CloudScale", .5f); sky.SetFloat("_CloudSpeed", .012f); sky.SetColor("_Ground", new Color(.56f, .6f, .56f));
            EditorUtility.SetDirty(sky);
            return sky;
        }

        // ACES with gentle warmth. Hard contrast and a cool lift crushed the shade to navy and blew the sunlit stone out, so the
        // sun does the modelling here: open shade stays readable, soft bloom sits on the hot highlights (the sun, chrome, water
        // glints), and the vignette is barely there.
        // All of it folds into the colour-grading LUT, so it costs a phone nothing more.
        static VolumeProfile DayGrade()
        {
            string path = AssetRoot + "/Generated/FH_DayGrade.asset";
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (!profile) { profile = ScriptableObject.CreateInstance<VolumeProfile>(); AssetDatabase.CreateAsset(profile, path); }
            foreach (var c in profile.components.ToArray()) { UnityEngine.Object.DestroyImmediate(c, true); }
            profile.components.Clear();
            T Add<T>() where T : VolumeComponent { var c = profile.Add<T>(false); c.name = typeof(T).Name; AssetDatabase.AddObjectToAsset(c, profile); return c; }
            var tone = Add<Tonemapping>(); tone.mode.Override(TonemappingMode.ACES);
            var bloom = Add<Bloom>(); bloom.threshold.Override(1.1f); bloom.intensity.Override(.2f); bloom.scatter.Override(.62f);
            var color = Add<ColorAdjustments>(); color.postExposure.Override(.2f); color.contrast.Override(6f); color.saturation.Override(4f);
            var wb = Add<WhiteBalance>(); wb.temperature.Override(6f); wb.tint.Override(1f);
            var lgg = Add<LiftGammaGain>(); lgg.gain.Override(new Vector4(1.015f, 1f, .98f, 0f));
            var vignette = Add<Vignette>(); vignette.intensity.Override(.14f); vignette.smoothness.Override(.4f);
            EditorUtility.SetDirty(profile);
            return profile;
        }

        // ---------------------------------------------------------------- gameplay layer

        static readonly List<Vector3> guestSpawns = new List<Vector3>();
        static readonly List<(Vector3 at, float yaw)> hunterSpawns = new List<(Vector3, float)>();
        static readonly List<Vector3> reservedDoors = new List<Vector3>();

        static void GameplayLayer()
        {
            if (hunterSpawns.Count == 0 || guestSpawns.Count == 0) throw new InvalidOperationException($"Spawns missing: {hunterSpawns.Count} hunter, {guestSpawns.Count} guest");
            var match = ProjectSetup.CreateSceneMatchStateAndHud(hunterSpawns.Select(h => h.at).ToArray(), guestSpawns.ToArray());
            for (int i = 0; i < match.hunterSpawnPoints.Length; i++) match.hunterSpawnPoints[i].rotation = Quaternion.Euler(0, hunterSpawns[i].yaw, 0);
            foreach (var s in match.hunterSpawnPoints.Concat(match.survivorSpawnPoints)) Marker("Spawn_" + s.name, s.position);
            // Route checkpoints the validation walks to: the gates, the streets, the corners of the estate.
            foreach (var gate in L.Gates) { var inward = -gate; inward.y = 0; Marker("Gate_" + gate, gate + inward.normalized * 3.5f + Vector3.up * .1f); }
            Marker("Walk_north", new Vector3(24.8f, .1f, 70f)); Marker("Walk_south", new Vector3(24.8f, .1f, -70f));
            Marker("Rodeo_Drip", new Vector3(66f, .1f, 0f)); Marker("Back_lot_north", new Vector3(70f, .1f, 60f)); Marker("Back_lot_south", new Vector3(70f, .1f, -60f));
            Marker("Bel_Air_Ln", new Vector3(-70f, .1f, 0f)); Marker("Palm_Dr", new Vector3(L.ChateauX, .1f, -66f));
            Marker("Motor_court", new Vector3(-24f, .1f, 70f));
            // Door and hiding-spot markers were placed at their floor's height by guess: settle each on what is under it now that
            // all the collision exists (a villa's door step, the terrace, the ground).
            foreach (Transform m in markers)
            {
                if (!(m.name.StartsWith("Door") || m.name.StartsWith("LockerExit"))) continue;
                Physics.SyncTransforms();
                if (Physics.Raycast(m.position + Vector3.up * .9f, Vector3.down, out var hit, 2f, ~0, QueryTriggerInteraction.Ignore))
                    m.position = hit.point + Vector3.up * .07f;
            } Marker("Terrace_east", L.Chateau(L.HouseHalf + 2f, L.Podium + .05f, 8f));
            Marker("Terrace_west", L.Chateau(-L.HouseHalf - 2f, L.Podium + .05f, 8f));
        }

        static Transform Marker(string name, Vector3 world) => ExpansionKit.Marker(markers, name, world);

        /// <summary>A receipt marker inside a building (Interior_n): the match uses up to 16 of each kind.</summary>
        static void InteriorMarker(Vector3 world) { if (interiorCount < 16) Marker("Interior_" + ++interiorCount, world + Vector3.up * .08f); else log.Add("NOTE interior marker past 16 at " + world); }
        static void YardMarker(Vector3 world) { if (yardCount < 16) Marker("Yard_" + ++yardCount, world + Vector3.up * .08f); else log.Add("NOTE yard marker past 16 at " + world); }

        static WorldItemPickup Pickup(string name, PickupItemType type, Vector3 at)
        {
            var p = ProjectSetup.CreateSceneItemPickup(name, type, at); p.transform.SetParent(gameplay, true); return p;
        }

        static Light PointLight(Transform parent, string name, Vector3 world, Color color, float intensity, float range, bool shadows = false)
        {
            var l = ExpansionKit.Light(parent, name, Vector3.zero, color, intensity, range, LightType.Point, shadows);
            l.transform.position = world; return l;
        }

        static Light DownSpotLight(Transform parent, string name, Vector3 world, Color color, float intensity, float range, float outerAngle = 144f, bool shadows = false)
        {
            var l = ExpansionKit.Light(parent, name, Vector3.zero, color, intensity, range, LightType.Spot, shadows, outerAngle);
            l.transform.position = world; return l;
        }

        /// <summary>The nearest point (rings out to 2.5 m) where a player stands on floor without touching anything.</summary>
        static Vector3 FreeFloor(Vector3 near)
        {
            Physics.SyncTransforms();
            for (float r = 0f; r <= 2.51f; r += .25f)
                for (int i = 0; i < (r == 0f ? 1 : 16); i++)
                {
                    var c = near + Quaternion.Euler(0, i * 22.5f, 0) * Vector3.forward * r;
                    if (!Physics.Raycast(c + Vector3.up * 1.2f, Vector3.down, out var hit, 2f, ~0, QueryTriggerInteraction.Ignore)) continue;
                    var feet = hit.point + Vector3.up * .04f;
                    if (Mathf.Abs(feet.y - near.y) < .5f && GameplayPhysics.CanOccupy(feet, 1.8f, .42f, null)) return feet;
                }
            log.Add("WARN no free floor near " + near);
            return near;
        }

        // World lettering: the project's depth-tested one-sided text shader (the font's GUI shader draws through walls).
        static Material signTextMat;
        static TextMesh SignText(Transform parent, string text, Vector3 world, float yaw, float characterSize, Color color, float pitch = 0f)
        {
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (!signTextMat)
            {
                string path = Mats + "/FH_SignText.mat";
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

        /// <summary>
        /// A networked door in a doorway: hinged at <paramref name="hinge"/> (one jamb, on the floor), the leaf running
        /// <paramref name="along"/> across the opening and swinging open toward <paramref name="swingToward"/>; a panelled or a
        /// glazed leaf drawn here. "outside" names which way is out, for the door-sweep markers the validation walks.
        /// </summary>
        static DoorInteractable Door(string name, Vector3 hinge, Vector3 along, float width, float height, Vector3 swingToward, bool glazed,
            string markerName = null, Vector3? outside = null)
        {
            along.y = 0; along.Normalize(); swingToward.y = 0;
            var hingeRot = Quaternion.LookRotation(Vector3.Cross(along, Vector3.up), Vector3.up);   // local x = along
            // Yaw -90 turns the leaf toward local +z, +90 toward -z.
            float openYaw = Vector3.Dot(hingeRot * Vector3.forward, swingToward) >= 0f ? -90f : 90f;
            var leaf = new GameObject("Door leaf visual");
            leaf.transform.SetPositionAndRotation(hinge, hingeRot);
            var set = new GeoSet(1f);
            float w = width - .04f, t = .06f;
            var stiles = glazed ? frame : doorWood;
            // The leaf is drawn in its own frame (x across the opening from the hinge, y up).
            var rot = Quaternion.identity;
            Vector3 L0(float u, float y, float z = 0f) => new Vector3(u, y, z);
            set[stiles].Bevel(L0(.06f, height * .5f), new Vector3(.12f, height - .02f, t), rot, .008f);
            set[stiles].Bevel(L0(w - .06f, height * .5f), new Vector3(.12f, height - .02f, t), rot, .008f);
            set[stiles].Bevel(L0(w * .5f, height - .07f), new Vector3(w - .2f, .12f, t), rot, .008f);
            set[stiles].Bevel(L0(w * .5f, .14f), new Vector3(w - .2f, .26f, t), rot, .008f);
            if (glazed)
            {
                set[glass].Box(L0(w * .5f, height * .52f), new Vector3(w - .24f, height - .4f, .012f), rot);
                for (int i = 1; i < 4; i++) set[stiles].Box(L0(w * .5f, .27f + (height - .4f) * i / 4f), new Vector3(w - .24f, .03f, .035f), rot);
                set[stiles].Box(L0(w * .5f, height * .52f), new Vector3(.03f, height - .4f, .035f), rot);
            }
            else
            {
                // Two raised panels a side.
                set[stiles].Bevel(L0(w * .5f, height * .5f), new Vector3(w - .2f, height - .4f, t * .7f), rot, .01f);
                foreach (float y in new[] { height * .3f, height * .72f })
                    foreach (int sgn in new[] { -1, 1 }) set[stiles].Bevel(L0(w * .5f, y, sgn * t * .45f), new Vector3(w - .42f, height * .3f, .02f), rot, .012f);
            }
            set[gold].Box(L0(w - .14f, 1.02f, .06f), new Vector3(.03f, .26f, .03f), rot);
            set[gold].Box(L0(w - .14f, 1.02f, -.06f), new Vector3(.03f, .26f, .03f), rot);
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

        /// <summary>A hiding spot (wardrobe, cabinet, booth) whose visual the caller draws round it; LockerExit marker for the
        /// validation.</summary>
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
            foreach (int s in new[] { -1, 1 }) Marker($"VaultLanding_{name}_{s}", new Vector3(centre.x, 0f, centre.z) + fwd * (s * (size.z * .5f + 1.3f)) + Vector3.up * (centre.y - size.y * .5f + .08f));
            return vault.transform;
        }
    }
}
#endif
