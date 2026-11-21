#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DetroitHouseBuilder;
using DetroitHouseBuilder.Editor;
using ProjectHollywood.Editor.Expansion;
using ProjectHollywood.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using L = ProjectHollywood.Gameplay.WhitePartyLayout;

namespace ProjectHollywood.Editor.WhiteParty
{
    /// <summary>
    /// Builds the White Party (WhitePartyLayout) from nothing into Scenes/WhiteParty.unity: a snowed-in uptown New York
    /// crossing (W 360th St and Bad Boy Blvd) with the brownstone row and the corner bodega, Diddy's limestone townhouse,
    /// its winter garden and the mews, Not-Ray's Pizza, the laundromat and the construction site, St. Nick Park and its
    /// rink, the D train's two stations and tunnel under 360th St, the city all round, the police gates at the four street
    /// ends, and the gameplay layer a receipts match reads (spawns, Interior_/Yard_ markers, doors, hiding spots, vaults,
    /// pickups). Re-running rebuilds the whole scene.
    /// </summary>
    public static partial class WhitePartyBuilder
    {
        public const string ScenePath = "Assets/_Project/Scenes/WhiteParty.unity";
        public const string AssetRoot = "Assets/_Project/WhiteParty";
        public const string TextureRoot = AssetRoot + "/Textures";
        public const string Output = "Recordings/WhiteParty_2026-10-27";
        const string Mats = AssetRoot + "/Generated/Materials";
        const string Meshes = AssetRoot + "/Generated/Meshes";

        // Root names the runtime looks for (HouseLayout, ReceiptWorldPresenter, NightLightingRules) keep Detroit's spelling.
        const string LotsRoot = HouseLayout.LotsRoot;
        const string PerimeterRoot = "05 Woodland buffer and security perimeter";

        static Transform streets, lots, gameplay, markers, perimeter, subway, townhouseRoot, shopsRoot, parkRoot, night, dressing, interiorRoot, cityRoot, snowRoot;
        static KitCatalog catalog;
        static MaterialLibrary library;
        static KitSpawner kit;
        static System.Random rng;
        static readonly List<string> log = new List<string>();
        static int interiorCount, yardCount;
        static readonly Dictionary<string, int> meshNames = new Dictionary<string, int>();

        [MenuItem("ProjectHollywood/White Party/Build Level")]
        public static void Build()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Directory.CreateDirectory(Output);
            EnsureFolder(Mats); EnsureFolder(Meshes);
            log.Clear(); interiorCount = yardCount = 0; meshNames.Clear(); matCache.Clear(); pendingMeshes.Clear();
            guestSpawns.Clear(); hunterSpawns.Clear(); archWindows = archTris = 0;
            rng = new System.Random(2026_10_27);
            MapLandmarks.ActiveScene = L.Scene;
            PrepareTextures();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            if ((AssetDatabase.LoadAssetAtPath<KitCatalog>(KitCatalogBuilder.CatalogPath) == null ||
                 AssetDatabase.LoadAssetAtPath<MaterialLibrary>(MaterialLibraryBuilder.LibraryPath) == null) && !DhbEditor.SetupKit())
                throw new InvalidOperationException("Detroit kit setup failed.");
            catalog = AssetDatabase.LoadAssetAtPath<KitCatalog>(KitCatalogBuilder.CatalogPath);
            library = AssetDatabase.LoadAssetAtPath<MaterialLibrary>(MaterialLibraryBuilder.LibraryPath);
            var palette = new MaterialPalette();
            palette.Set("R_FenceMetal", "Metal_Galvanized", 0); palette.Set("R_ChainLink", "ChainLink_Galv", 0);
            kit = new KitSpawner(catalog, new MaterialResolver(library, palette, catalog));

            streets = Root("01 Streets and sidewalks");
            lots = Root(LotsRoot);
            gameplay = Root("03 Networked gameplay");
            markers = Root("04 Traversal checkpoints");
            perimeter = Root(PerimeterRoot);
            subway = Root("06 The D train");
            townhouseRoot = Root("07 Diddy's townhouse");
            shopsRoot = Root("08 Bodega, pizza and laundromat");
            night = Root(NightLightingRules.SceneMarker);
            parkRoot = Root("10 St. Nick Park, the cage and the site");
            interiorRoot = Root("11 Brownstone interiors");
            dressing = Root("12 Street dressing");
            cityRoot = Root("13 The city all round");
            snowRoot = Root("14 Snow");

            Materials();
            Ground();
            Streets();
            Subway();
            Brownstones();
            Shops();
            Townhouse();
            WinterGarden();
            MewsAndAlleys();
            Park();
            Cage();
            Site();
            City();
            Perimeter();
            StreetDressing();
            GameplayLayer();
            Lighting();
            WhitePartyVisualPolish.ApplyToOpenScene();
            SnowCaps();
            WhitePartyBuildingPolish.ApplyToOpenScene();

            if (kit.Missing.Count > 0) throw new InvalidOperationException("Missing kit pieces: " + string.Join(",", kit.Missing));
            foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                if (r.sharedMaterials.Any(m => m == null)) log.Add("WARN null material on " + PathOf(r.transform));
            CreatePendingMeshes();
            AssetDatabase.SaveAssets();
            EditorSceneManager.SaveScene(scene, ScenePath);
            var scenes = EditorBuildSettings.scenes.ToList();
            if (!scenes.Any(s => s.path == ScenePath)) scenes.Add(new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
            log.Insert(0, $"White Party built: interiors {interiorCount}, yards {yardCount}, network objects {UnityEngine.Object.FindObjectsByType<Unity.Netcode.NetworkObject>(FindObjectsSortMode.None).Length}, renderers {UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None).Length}");
            File.WriteAllLines(Output + "/build.txt", log);
            Debug.Log("[WhiteParty] " + log[0]);
        }

        /// <summary>Build, save, reopen (fresh NetworkObject ids), validate, bake the players' navigation and take the review shots.</summary>
        public static void BuildAndVerify()
        {
            Build();
            FinalizeNetworkIds();
            WhitePartyValidation.Run();
            WhitePartyValidation.BakeNavigation();
            if (Environment.GetEnvironmentVariable("WP_SKIP_SHOTS") != "1") WhitePartyValidation.Capture();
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
            Debug.Log($"[WhiteParty] network ids: {all.Length} objects, {dupes} duplicate hashes");
            if (dupes > 0) throw new InvalidOperationException("Duplicate NetworkObject hashes: " + dupes);
        }

        // ---------------------------------------------------------------- helpers

        static Transform Root(string name) => new GameObject(name).transform;
        static Transform Group(Transform parent, string name) { var t = new GameObject(name).transform; t.SetParent(parent, false); return t; }
        static string PathOf(Transform t) => t.parent ? PathOf(t.parent) + "/" + t.name : t.name;
        static float Rand(float a, float b) => (float)(a + rng.NextDouble() * (b - a));
        static bool Chance(double p) => rng.NextDouble() < p;

        static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder)) return;
            EnsureFolder(System.IO.Path.GetDirectoryName(folder).Replace('\\', '/'));
            AssetDatabase.CreateFolder(System.IO.Path.GetDirectoryName(folder).Replace('\\', '/'), System.IO.Path.GetFileName(folder));
        }

        // Copied textures come in at 1024 at most (the Ally pages when a map holds too much texture), normal maps as such.
        static void PrepareTextures()
        {
            AssetDatabase.Refresh();
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { TextureRoot }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!(AssetImporter.GetAtPath(path) is TextureImporter ti)) continue;
                bool normal = path.Contains("NormalGL"), lit = path.EndsWith("_lit.png");
                // Flint masks (packed smoothness, AO) are data, not colour.
                bool mask = path.Contains("MetallicSmoothness") || path.Contains("AmbientOcclusion");
                bool change = ti.maxTextureSize != 1024 || (normal && ti.textureType != TextureImporterType.NormalMap) || ti.textureCompression != TextureImporterCompression.CompressedHQ
                    || (mask && ti.sRGBTexture);
                if (!change) continue;
                ti.maxTextureSize = 1024; ti.textureCompression = TextureImporterCompression.CompressedHQ; ti.mipmapEnabled = true;
                if (normal) ti.textureType = TextureImporterType.NormalMap;
                if (lit) ti.sRGBTexture = true;
                if (mask) ti.sRGBTexture = false;
                ti.SaveAndReimport();
            }
        }

        static readonly Dictionary<string, Material> matCache = new Dictionary<string, Material>();

        /// <summary>A URP Lit material saved under WhiteParty/Generated (refilled on re-runs).</summary>
        static Material Mat(string name, Color color, float smoothness = .3f, float metallic = 0f, Texture albedo = null, Texture normal = null,
            Color? emission = null, Texture emissionMap = null, float normalScale = 1f)
        {
            if (matCache.TryGetValue(name, out var cached) && cached) return cached;
            string path = Mats + "/WP_" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
            m.shader = Shader.Find("Universal Render Pipeline/Lit");
            m.SetColor("_BaseColor", color); m.SetFloat("_Smoothness", smoothness); m.SetFloat("_Metallic", metallic);
            m.SetTexture("_BaseMap", albedo); m.SetTextureScale("_BaseMap", Vector2.one);
            if (normal) { m.SetTexture("_BumpMap", normal); m.SetFloat("_BumpScale", normalScale); m.EnableKeyword("_NORMALMAP"); }
            else { m.SetTexture("_BumpMap", null); m.DisableKeyword("_NORMALMAP"); }
            if (emission.HasValue)
            {
                m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", emission.Value); m.SetTexture("_EmissionMap", emissionMap);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            else { m.DisableKeyword("_EMISSION"); m.SetColor("_EmissionColor", Color.black); m.SetTexture("_EmissionMap", null); }
            if (color.a < .99f)
            {
                m.SetFloat("_Surface", 1); m.SetFloat("_Blend", 0); m.SetFloat("_ZWrite", 0);
                m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.renderQueue = 3000; m.SetOverrideTag("RenderType", "Transparent");
                m.SetShaderPassEnabled("ShadowCaster", false);
            }
            else
            {
                m.SetFloat("_Surface", 0); m.SetFloat("_ZWrite", 1); m.DisableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.renderQueue = -1;
                m.SetOverrideTag("RenderType", "Opaque"); m.SetShaderPassEnabled("ShadowCaster", true);
                m.SetFloat("_SrcBlend", (float)BlendMode.One); m.SetFloat("_DstBlend", (float)BlendMode.Zero);
            }
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return matCache[name] = m;
        }

        static Texture2D Tex(string relative) =>
            AssetDatabase.LoadAssetAtPath<Texture2D>(TextureRoot + "/" + relative) ?? throw new InvalidOperationException("Missing texture " + relative);

        /// <summary>A material from one of the PBR sets copied into WhiteParty/Textures (UVs are world metres / tile).</summary>
        static Material Pbr(string name, string set, Color tint, float smoothness, float metallic = 0f, float normalScale = 1f)
        {
            string folder = TextureRoot + "/" + set;
            Texture2D Load(string suffix)
            {
                var file = Directory.GetFiles(folder, "*" + suffix + ".jpg").FirstOrDefault();
                return file == null ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(file.Replace('\\', '/'));
            }
            return Mat(name, tint, smoothness, metallic, Load("_Color"), Load("_NormalGL"), null, null, normalScale);
        }

        /// <summary>
        /// A full Flint PBR set copied into WhiteParty/Textures/<paramref name="set"/>: colour, normal, the roughness packed as URP
        /// smoothness (alpha; <paramref name="smoothness"/> scales it) and ambient occlusion where the set has one.
        /// </summary>
        static Material FlintPbr(string name, string set, Color tint, float smoothness, float normalScale = 1f)
        {
            string folder = TextureRoot + "/" + set;
            Texture2D Load(string suffix)
            {
                var file = Directory.GetFiles(folder).FirstOrDefault(f => !f.EndsWith(".meta") && Path.GetFileNameWithoutExtension(f).EndsWith(suffix));
                return file == null ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(file.Replace('\\', '/'));
            }
            var m = Mat(name, tint, smoothness, 0f, Load("_Color") ?? throw new InvalidOperationException("Flint set missing: " + set), Load("_NormalGL"), null, null, normalScale);
            var gloss = Load("_MetallicSmoothness"); var ao = Load("_AmbientOcclusion");
            m.SetTexture("_MetallicGlossMap", gloss); m.SetFloat("_SmoothnessTextureChannel", 0);
            if (gloss) m.EnableKeyword("_METALLICSPECGLOSSMAP"); else m.DisableKeyword("_METALLICSPECGLOSSMAP");
            m.SetTexture("_OcclusionMap", ao); m.SetFloat("_OcclusionStrength", .85f);
            if (ao) m.EnableKeyword("_OCCLUSIONMAP"); else m.DisableKeyword("_OCCLUSIONMAP");
            EditorUtility.SetDirty(m);
            return m;
        }

        static Material Flint(string file) =>
            AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/EnvironmentTextures20261019/Materials/" + file + ".mat")
            ?? throw new InvalidOperationException("Missing Flint material " + file);

        /// <summary>A static block with metre UVs (ExpansionKit's mesh cache).</summary>
        static GameObject Block(Transform parent, string name, Vector3 center, Vector3 size, Material mat, bool collide = true, float uvMetres = 2f, float yaw = 0f, bool shadows = true)
            => ExpansionKit.Block(parent, name, center, size, mat, collide, uvMetres, yaw, shadows);

        /// <summary>Collision only: an invisible static box.</summary>
        static GameObject Solid(Transform parent, string name, Vector3 center, Vector3 size, float yaw = 0f)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false);
            go.transform.localPosition = center; go.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            go.AddComponent<BoxCollider>().size = size; go.isStatic = true;
            return go;
        }

        static GameObject Solid(Transform parent, string name, Vector3 center, Vector3 size, Quaternion rotation)
        {
            var go = Solid(parent, name, center, size); go.transform.localRotation = rotation; return go;
        }

        static GameObject Prop(string assetPath, Transform parent, Vector3 world, float yaw, float scale = 1f, bool collide = true, string name = null)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            if (!asset) { log.Add("WARN missing asset " + assetPath); return null; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, parent);
            go.name = name ?? asset.name;
            go.transform.position = world; go.transform.rotation = Quaternion.Euler(0, yaw, 0); go.transform.localScale = Vector3.one * scale;
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.isStatic = true;
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) UnityEngine.Object.DestroyImmediate(c);
            foreach (var g in go.GetComponentsInChildren<LODGroup>(true).Skip(1)) UnityEngine.Object.DestroyImmediate(g);
            if (collide)
            {
                Physics.SyncTransforms();
                var b = LocalBounds(go.transform);
                var box = go.AddComponent<BoxCollider>(); box.center = b.center; box.size = b.size;
            }
            return go;
        }

        static GameObject Flintprop(string name, Transform parent, Vector3 world, float yaw, float scale = 1f, bool collide = true, Material overrideMat = null)
        {
            var go = Prop("Assets/_Project/AfterParty/FlintProps/" + name + ".glb", parent, world, yaw, scale, collide);
            if (go && overrideMat) foreach (var r in go.GetComponentsInChildren<Renderer>(true)) r.sharedMaterials = Enumerable.Repeat(overrideMat, r.sharedMaterials.Length).ToArray();
            return go;
        }

        /// <summary>Renderer bounds in the root's local frame.</summary>
        static Bounds LocalBounds(Transform root)
        {
            bool any = false; var b = new Bounds();
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                var mf = r.GetComponent<MeshFilter>(); if (!mf || !mf.sharedMesh) continue;
                var mb = mf.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var p = root.InverseTransformPoint(r.transform.TransformPoint(corner));
                    if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p);
                }
            }
            return b;
        }

        static Mesh SaveMesh(Mesh mesh, string name)
        {
            if (meshNames.TryGetValue(name, out int count)) { meshNames[name] = count + 1; name += "_" + count; } else meshNames[name] = 1;
            string path = Meshes + "/" + name + ".asset";
            MeshUtility.SetMeshCompression(mesh, ModelImporterMeshCompression.Low);
            var old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (old == null) { mesh.name = name; pendingMeshes.Add((mesh, path)); return mesh; }
            EditorUtility.CopySerialized(mesh, old); old.name = name; EditorUtility.SetDirty(old); UnityEngine.Object.DestroyImmediate(mesh); return old;
        }

        static readonly List<(Mesh mesh, string path)> pendingMeshes = new List<(Mesh, string)>();

        static void CreatePendingMeshes()
        {
            if (pendingMeshes.Count == 0) return;
            AssetDatabase.StartAssetEditing();
            try { foreach (var (mesh, path) in pendingMeshes) AssetDatabase.CreateAsset(mesh, path); }
            finally { AssetDatabase.StopAssetEditing(); }
            log.Add($"Created {pendingMeshes.Count} new mesh assets");
            pendingMeshes.Clear();
        }

        /// <summary>Prefix for mesh asset names. In-place passes set it, so helpers with fixed names (fire escapes) can't
        /// overwrite the full build's assets of the same name.</summary>
        static string meshTag = "";

        /// <summary>One renderer for everything a mesh builder collected (saved as a mesh asset); null when it is empty.</summary>
        static GameObject Merged(Transform parent, string name, Material mat, Mb mb, bool shadows = true)
        {
            if (mb.Empty) return null;
            var go = new GameObject(name); go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = SaveMesh(mb.ToMesh(name), "WP_" + meshTag + name.Replace(' ', '_').Replace('—', '-').Replace('/', '_').Replace('\'', '_'));
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat;
            if (!shadows) r.shadowCastingMode = ShadowCastingMode.Off;
            go.isStatic = true;
            return go;
        }

        // World lettering: the project's depth-tested one-sided text shader (the font's GUI shader draws through walls).
        static Material signTextMat;
        static TextMesh SignText(Transform parent, string text, Vector3 world, float yaw, float characterSize, Color color, TextAnchor anchor = TextAnchor.MiddleCenter)
        {
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (!signTextMat)
            {
                string path = Mats + "/WP_SignText.mat";
                var shader = Shader.Find("ProjectHollywood/World sign text") ?? throw new InvalidOperationException("World sign text shader missing");
                signTextMat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (!signTextMat) { signTextMat = new Material(shader); AssetDatabase.CreateAsset(signTextMat, path); }
                signTextMat.shader = shader; signTextMat.mainTexture = font.material.mainTexture; signTextMat.color = Color.white; EditorUtility.SetDirty(signTextMat);
            }
            var go = new GameObject("Sign text: " + text.Replace('\n', ' '));
            go.transform.SetParent(parent, false); go.transform.position = world; go.transform.rotation = Quaternion.Euler(0, yaw, 0);
            var mesh = go.AddComponent<TextMesh>();
            mesh.text = text; mesh.font = font; mesh.fontSize = 64; mesh.characterSize = characterSize; mesh.anchor = anchor;
            mesh.alignment = TextAlignment.Center; mesh.color = color;
            var r = go.GetComponent<MeshRenderer>(); r.sharedMaterial = signTextMat; r.shadowCastingMode = ShadowCastingMode.Off;
            go.isStatic = true;
            ProjectHollywood.Gameplay.WorldTypography.Apply(mesh);
            return mesh;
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

        static Transform Marker(string name, Vector3 world) => ExpansionKit.Marker(markers, name, world);

        /// <summary>A receipt marker inside a building (Interior_n) — the match finds up to 16 of each kind.</summary>
        static void InteriorMarker(Vector3 world) { if (interiorCount < 16) Marker("Interior_" + ++interiorCount, world + Vector3.up * .08f); }
        static void YardMarker(Vector3 world) { if (yardCount < 16) Marker("Yard_" + ++yardCount, world + Vector3.up * .08f); }

        static Light PointLight(Transform parent, string name, Vector3 world, Color color, float intensity, float range, bool shadows = false)
        {
            var l = ExpansionKit.Light(parent, name, Vector3.zero, color, intensity, range, LightType.Point, shadows);
            l.transform.position = world; return l;
        }

        static Light SpotLight(Transform parent, string name, Vector3 world, Vector3 euler, Color color, float intensity, float range, float angle, bool shadows = false)
        {
            var l = ExpansionKit.Light(parent, name, Vector3.zero, color, intensity, range, LightType.Spot, shadows, angle, euler);
            l.transform.position = world; return l;
        }

        static readonly List<Vector3> guestSpawns = new List<Vector3>();
        static readonly List<(Vector3 at, float yaw)> hunterSpawns = new List<(Vector3, float)>();

        static WorldItemPickup Pickup(string name, PickupItemType type, Vector3 at)
        {
            var p = ProjectSetup.CreateSceneItemPickup(name, type, at); p.transform.SetParent(gameplay, true); return p;
        }

        // ---------------------------------------------------------------- stairs

        /// <summary>
        /// One straight flight going up along <paramref name="up"/> (flat) from the foot of its first riser at
        /// <paramref name="foot"/>: <paramref name="risers"/> risers to <paramref name="rise"/>, the last one stepping onto whatever
        /// is at the top. The steps go into <paramref name="mb"/>; the walking surface is one invisible ramp through the middle of
        /// every tread (the controller and the bots' navmesh both like a ramp better than a stack of boxes).
        /// Returns the top: the foot of the landing above.
        /// </summary>
        static Vector3 Flight(Mb mb, Transform collision, Vector3 foot, Vector3 up, float width, float rise, int risers, float tread = .28f, float skirt = .25f)
        {
            up.y = 0f; up.Normalize();
            var across = Vector3.Cross(Vector3.up, up);
            float r = rise / risers; int treads = risers - 1;
            var rot = Quaternion.LookRotation(up);
            for (int i = 0; i < treads; i++)
            {
                float top = foot.y + (i + 1) * r, bottom = Mathf.Min(foot.y + i * r - skirt, top - .05f);
                var c = foot + up * ((i + .5f) * tread); c.y = (top + bottom) * .5f;
                mb.Box(c, new Vector3(width, top - bottom, tread + .002f), rot);
                // A worn nosing strip on each tread.
            }
            float run = treads * tread;
            if (collision)
            {
                // Through the middle of every tread: h(along) = r/2 + along * r/tread, from half a tread before the first
                // riser (on the floor) to half a tread past the last (inside the landing).
                float a0 = -tread * .5f, a1 = run + tread * .5f;
                float h0 = 0f, h1 = rise;
                var p0 = foot + up * a0 + Vector3.up * h0; var p1 = foot + up * a1 + Vector3.up * h1;
                var slope = (p1 - p0); float length = slope.magnitude;
                var ramp = Quaternion.LookRotation(slope.normalized, Vector3.Cross(slope, across).normalized);
                const float thick = .3f;
                var centre = (p0 + p1) * .5f - (ramp * Vector3.up) * (thick * .5f);
                Solid(collision, "Stair ramp", centre, new Vector3(width, thick, length), ramp);
            }
            return foot + up * run + Vector3.up * rise;
        }

        /// <summary>Railing: posts and a top rail between two points (into a mesh builder).</summary>
        static void Railing(Mb mb, Vector3 a, Vector3 b, float height = 1.05f, float postEvery = 1.4f, float bar = .045f, bool balusters = false)
        {
            var d = b - a; float len = d.magnitude; if (len < .05f) return;
            var dir = d / len; var rot = Quaternion.LookRotation(dir);
            var upright = Quaternion.LookRotation(Vector3.ProjectOnPlane(dir, Vector3.up).normalized);
            mb.Box((a + b) * .5f + Vector3.up * height, new Vector3(bar * 1.3f, bar * 1.3f, len + bar), rot);
            mb.Box((a + b) * .5f + Vector3.up * (height * .45f), new Vector3(bar * .7f, bar * .7f, len), rot);
            int posts = Mathf.Max(1, Mathf.RoundToInt(len / postEvery));
            for (int i = 0; i <= posts; i++) mb.Box(a + dir * (len * i / posts) + Vector3.up * (height * .5f), new Vector3(bar, height, bar), upright);
            if (balusters)
                for (float s = .12f; s < len - .06f; s += .12f) mb.Box(a + dir * s + Vector3.up * (height * .5f), new Vector3(bar * .45f, height, bar * .45f), upright);
        }

        // ---------------------------------------------------------------- materials

        static Material asphalt, slush, sidewalk, curb, paint, snow, snowDirty, snowPacked, ice, steel, black, iron, brass, gold, glass, glassDark, white,
            brownstone, brownstoneDark, limestone, brick, brickDark, concrete, wood, darkWood, plaster, tile, subwayTile, grate, graffiti, rooftop,
            marble, oak, carpetRed, trainSide, trainFloor, yellowLine, orange, warmWindow, neonPink, neonBlue, neonGreen, cream, green, chrome, crossing;

        static void Materials()
        {
            var weathered = Flint("ImgGenFlint_WeatheredAsphalt_Asphalt_Street_V0_4mUV");
            var aged = Flint("ImgGenFlint_AgedConcrete_Concrete_Aged_V0_4mUV");
            // Wet, salted, slushy road: darker and shinier than Detroit's.
            asphalt = Mat("Asphalt", new Color(.42f, .42f, .44f), .62f, 0, weathered.GetTexture("_BaseMap"), weathered.GetTexture("_BumpMap"));
            // Grey-brown and wet: lighter, it read as a pale painted stripe down every lane at night.
            slush = Mat("Slush", new Color(.36f, .34f, .33f), .7f, 0, Tex("Snow010A/Snow010A_1K-JPG_Color.jpg"), Tex("Snow010A/Snow010A_1K-JPG_NormalGL.jpg"), null, null, .6f);
            sidewalk = Mat("Sidewalk", new Color(.92f, .93f, .97f), .34f, 0, aged.GetTexture("_BaseMap"), aged.GetTexture("_BumpMap"));
            crossing = Mat("CrossingPaint", new Color(.85f, .86f, .88f), .35f);
            curb = Mat("Curb", new Color(.52f, .52f, .52f), .3f);
            paint = Mat("RoadPaint", new Color(.88f, .78f, .4f), .3f);
            snow = Pbr("Snow", "Snow010A", new Color(.93f, .95f, 1f), .32f);
            snowDirty = Pbr("SnowDirty", "Snow010A", new Color(.6f, .59f, .58f), .42f);
            snowPacked = Pbr("SnowPacked", "Footsteps002", new Color(.88f, .9f, .95f), .38f);
            ice = Pbr("Ice", "Ice003", new Color(.78f, .88f, .98f), .92f);
            steel = Mat("Steel", new Color(.3f, .32f, .34f), .5f, .6f);
            black = Mat("Black", new Color(.03f, .03f, .035f), .3f);
            iron = Mat("Iron", new Color(.05f, .055f, .06f), .45f, .55f);
            brass = Mat("Brass", new Color(.78f, .6f, .3f), .72f, .9f);
            gold = Mat("Gold", new Color(.95f, .76f, .32f), .85f, 1f);
            chrome = Mat("Chrome", new Color(.85f, .86f, .88f), .9f, 1f);
            glass = Mat("Glass", new Color(.55f, .65f, .72f, .28f), .95f);
            glassDark = Mat("GlassDark", new Color(.05f, .07f, .09f), .92f, .2f);
            white = Mat("WhiteGloss", new Color(.94f, .94f, .92f), .55f);
            cream = Mat("Cream", new Color(.88f, .84f, .74f), .25f);
            // Fine-grained sandstone and honed limestone from the Flint bank (the plaster set read as lumpy stucco).
            brownstone = FlintPbr("Brownstone", "Concrete035", new Color(.56f, .37f, .28f), .5f, 1.1f);
            brownstoneDark = FlintPbr("BrownstoneDark", "Concrete035", new Color(.38f, .25f, .2f), .5f, 1.1f);
            limestone = FlintPbr("Limestone", "Marble012", new Color(.84f, .8f, .72f), .35f, .8f);
            brick = Mat("Brick", new Color(.78f, .6f, .54f), .14f, 0, AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Project/AfterParty/Textures/Bricks002/Bricks002_1K-JPG_Color.jpg"),
                AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Project/AfterParty/Textures/Bricks002/Bricks002_1K-JPG_NormalGL.jpg"));
            brickDark = Mat("BrickAlley", new Color(.8f, .78f, .76f), .14f, 0, Tex("Realistic/realistic_brick_alley.png"));
            concrete = Pbr("Concrete", "Concrete001", new Color(.62f, .62f, .6f), .2f);
            wood = Mat("Timber", new Color(.4f, .28f, .18f), .3f);
            darkWood = Mat("DarkTimber", new Color(.17f, .11f, .07f), .38f);
            plaster = Mat("Plaster", new Color(.8f, .77f, .7f), .14f);
            tile = Pbr("FloorTile", "Tiles002", new Color(.82f, .82f, .8f), .55f);
            subwayTile = Mat("SubwayTile", new Color(.95f, .94f, .9f), .7f, 0, Tex("Realistic/realistic_subway_tile.png"));
            grate = Mat("Grate", new Color(.7f, .7f, .7f), .4f, .5f, Tex("Realistic/realistic_metal_grate.png"));
            graffiti = Mat("Graffiti", Color.white, .25f, 0, Tex("Realistic/realistic_graffiti_wall.png"));
            rooftop = Mat("Rooftop", new Color(.75f, .75f, .75f), .2f, 0, Tex("Realistic/realistic_rooftop.png"));
            marble = Pbr("Marble", "Marble012", new Color(1f, 1f, 1f), .82f);
            oak = Pbr("Oak", "WoodFloor054", new Color(.9f, .85f, .8f), .5f);
            carpetRed = Pbr("CarpetWhite", "Carpet001", new Color(.95f, .94f, .92f), .1f);
            trainSide = Mat("TrainSide", new Color(.9f, .9f, .92f), .62f, .55f, Tex("Realistic/train_exterior_d.png"));
            trainFloor = Mat("TrainFloor", new Color(.8f, .8f, .8f), .3f, 0, Tex("Realistic/realistic_train_floor.png"));
            yellowLine = Mat("PlatformEdge", new Color(.95f, .78f, .15f), .35f);
            orange = Mat("DTrainOrange", new Color(1f, .42f, .05f), .45f, 0, null, null, new Color(.9f, .32f, .02f));
            warmWindow = Mat("WarmWindow", new Color(.9f, .7f, .45f), .9f, 0, null, null, new Color(.95f, .62f, .32f));
            neonPink = Mat("NeonPink", new Color(1f, .3f, .8f), .5f, 0, null, null, new Color(4f, .8f, 3f));
            neonBlue = Mat("NeonBlue", new Color(.3f, .6f, 1f), .5f, 0, null, null, new Color(.8f, 1.8f, 4.2f));
            neonGreen = Mat("NeonGreen", new Color(.3f, 1f, .4f), .5f, 0, null, null, new Color(.6f, 3.6f, .9f));
            green = Mat("SubwayGreen", new Color(.08f, .3f, .2f), .45f, .3f);
        }

        // ---------------------------------------------------------------- ground and streets

        // The street deck: everything stands on one 0.75 m slab whose underside is the subway's ceiling; it is cut only where
        // the four corner stairs go down.
        static void Ground()
        {
            var deck = Group(streets, "Street deck (subway ceiling)");
            float far = 100f, top = -.05f, bottom = L.DeckY, h = top - bottom, y = (top + bottom) * .5f;
            // The stairwell is open over the upper flight; the lower flight runs on under the sidewalk.
            float z0 = L.StairZ0, z1 = L.StairZ1, xi = L.StairTop, xo = StairOpenEnd;
            void Slab(float ax, float az, float bx, float bz) => Block(deck, "Deck", new Vector3((ax + bx) * .5f, y, (az + bz) * .5f), new Vector3(bx - ax, h, bz - az), concrete, true, 4f, 0, false);
            // Under the sidewalks and the blocks: cut where the stations' back entrances come up (SubwayExits).
            foreach (var r in Rects(new Rect(-far, z1, far * 2, far - z1), SubwayExitHoles())) Slab(r.x, r.y, r.xMax, r.yMax);
            foreach (var r in Rects(new Rect(-far, -far, far * 2, far - z1), SubwayExitHoles())) Slab(r.x, r.y, r.xMax, r.yMax);
            Slab(-far, -z0, far, z0);
            foreach (int s in new[] { -1, 1 })
            {
                float za = s > 0 ? z0 : -z1, zb = s > 0 ? z1 : -z0;
                Slab(-far, za, -xo, zb); Slab(-xi, za, xi, zb); Slab(xo, za, far, zb);
            }
        }

        static void Streets()
        {
            float sh = L.StreetHalf, bh = L.BlvdHalf, w = L.Walk, far = 100f;
            // Carriageways: slushy asphalt, wheel ruts of grey slush, a white crown of plough spill along the kerbs.
            Block(streets, "W 360th St", new Vector3(0, -.025f, 0), new Vector3(far * 2, .05f, sh * 2), asphalt, true, 4f);
            Block(streets, "Bad Boy Blvd south", new Vector3(0, -.025f, -(sh + far) * .5f), new Vector3(bh * 2, .05f, far - sh), asphalt, true, 4f);
            Block(streets, "Bad Boy Blvd north", new Vector3(0, -.025f, (sh + far) * .5f), new Vector3(bh * 2, .05f, far - sh), asphalt, true, 4f);
            // Grey slush where the tyres don't go: down the middle of each lane and banked along the kerbs (the wheel
            // tracks themselves are black, wet asphalt).
            var ruts = new Mb(3f);
            foreach (float z in new[] { -2.5f, 2.5f }) ruts.Box(new Vector3(0, .004f, z), new Vector3(far * 2, .008f, .9f));
            foreach (float z in new[] { -4.55f, 4.55f }) ruts.Box(new Vector3(0, .005f, z), new Vector3(far * 2, .01f, .7f));
            foreach (int e in new[] { -1, 1 })
            {
                foreach (float x in new[] { -3.5f, 3.5f }) ruts.Box(new Vector3(x, .004f, e * (sh + far) * .5f), new Vector3(1f, .008f, far - sh));
                foreach (float x in new[] { -6.55f, 6.55f }) ruts.Box(new Vector3(x, .005f, e * (sh + far) * .5f), new Vector3(.7f, .01f, far - sh));
            }
            Merged(streets, "Slush between the wheel tracks", slush, ruts, false);
            // Lane paint shows only between the ruts: double yellow down the Blvd, dashes on 360th.
            var lines = new Mb(1f);
            for (float x = -far + 2; x < far; x += 6) if (Mathf.Abs(x) > bh + 3) lines.Box(new Vector3(x, .006f, 0), new Vector3(3f, .008f, .13f));
            foreach (int s in new[] { -1, 1 })
                for (float z = sh + 3; z < far; z += 7) { lines.Box(new Vector3(-.12f, .006f, s * (z + 2.5f)), new Vector3(.12f, .008f, 5f)); lines.Box(new Vector3(.12f, .006f, s * (z + 2.5f)), new Vector3(.12f, .008f, 5f)); }
            Merged(streets, "Road markings", paint, lines, false);
            // Zebra crossings on all four arms (white, half-buried in slush).
            var zebra = new Mb(1f);
            for (int i = -5; i <= 5; i++)
            {
                foreach (int s in new[] { -1, 1 }) zebra.Box(new Vector3(i * .9f, .006f, s * (sh + 1.6f)), new Vector3(.5f, .008f, 2.6f));
                foreach (int s in new[] { -1, 1 }) if (Mathf.Abs(i) <= 3) zebra.Box(new Vector3(s * (bh + 1.6f), .006f, i * .9f), new Vector3(2.6f, .008f, .5f));
            }
            Merged(streets, "Crossings", crossing, zebra, false);
            // Snow banked along the building side of every sidewalk, trodden grey at the kerb.
            var banked = new Mb(2f);
            foreach (int s in new[] { -1, 1 })
                foreach (int e in new[] { -1, 1 })
                {
                    banked.Span(new Vector3(e > 0 ? L.StationInner : -far, L.SidewalkTop, s > 0 ? sh + w - .55f : -sh - w), new Vector3(e > 0 ? far : -L.StationInner, L.SidewalkTop + .05f, s > 0 ? sh + w : -sh - w + .55f));
                    banked.Span(new Vector3(e > 0 ? bh + w - .55f : -bh - w, L.SidewalkTop, s > 0 ? sh + w + 1f : -far), new Vector3(e > 0 ? bh + w : -bh - w + .55f, L.SidewalkTop + .05f, s > 0 ? far : -sh - w - 1f));
                }
            Merged(snowRoot, "Sidewalk snow", snow, banked, false);

            // Sidewalks with granite kerbs (11 cm: under the controller's step), cut round the stairwells.
            var walks = Group(streets, "Sidewalks");
            float t = L.SidewalkTop;
            void Walk(float ax, float az, float bx, float bz) => Block(walks, "Sidewalk", new Vector3((ax + bx) * .5f, t * .5f - .03f, (az + bz) * .5f), new Vector3(bx - ax, t + .06f, bz - az), sidewalk, true, 4f);
            foreach (int s in new[] { -1, 1 })
            {
                float za = s > 0 ? sh : -sh - w, zb = s > 0 ? sh + w : -sh;
                float sa = s > 0 ? L.StairZ0 : -L.StairZ1, sb = s > 0 ? L.StairZ1 : -L.StairZ0;
                foreach (int e in new[] { -1, 1 })
                {
                    float near = bh, a = L.StairTop, b = StairOpenEnd;
                    Walk(e > 0 ? near : -a, za, e > 0 ? a : -near, zb);                 // the corner
                    Walk(e > 0 ? a : -b, za, e > 0 ? b : -a, sa);                         // either side of the stairwell
                    Walk(e > 0 ? a : -b, sb, e > 0 ? b : -a, zb);
                    Walk(e > 0 ? b : -far, za, e > 0 ? far : -b, zb);
                }
                // The Blvd's sidewalks, crossing to crossing.
                foreach (int e in new[] { -1, 1 })
                    Walk(e > 0 ? bh : -bh - w, s > 0 ? sh + w : -far, e > 0 ? bh + w : -bh, s > 0 ? far : -sh - w);
            }
            var kerbs = new Mb(1f);
            foreach (int s in new[] { -1, 1 })
            {
                foreach (int e in new[] { -1, 1 })
                {
                    kerbs.Box(new Vector3(e * (bh + far) * .5f, .055f, s * (sh + .08f)), new Vector3(far - bh, .13f, .18f));
                    kerbs.Box(new Vector3(e * (bh + .08f), .055f, s * (sh + far) * .5f), new Vector3(.18f, .13f, far - sh));
                }
            }
            Merged(streets, "Granite kerbs", curb, kerbs);
        }
    }
}
#endif
