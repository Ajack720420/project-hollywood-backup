#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DetroitHouseBuilder;
using DetroitHouseBuilder.Editor;
using ProjectHollywood.Editor.Expansion;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using L = ProjectHollywood.Gameplay.AfterPartyLayout;

namespace ProjectHollywood.Editor.AfterParty
{
    /// <summary>
    /// Builds the After-Party level (AfterPartyLayout) from nothing into Scenes/AfterParty.unity: Hexleaf Ave and Freak St,
    /// six Detroit House Builder homes with furnished, partitioned ground floors, the HexLeaf dispensary (the imported
    /// interior model made walkable, with working doors), Bad Boy Salvage, the party lot, the courts and the community
    /// garden, a wooded strip and the security fence with four raid gates, and the gameplay layer the receipts match reads
    /// (spawns, Interior_/Yard_ markers, doors, hiding spots, vaults, pickups). Re-running rebuilds the whole scene.
    /// </summary>
    public static partial class AfterPartyBuilder
    {
        public const string ScenePath = "Assets/_Project/Scenes/AfterParty.unity";
        public const string Output = "Recordings/AfterParty_2026-10-26";
        const string Mats = AfterPartyAssets.Generated + "/Materials";
        const string Meshes = AfterPartyAssets.Generated + "/Meshes";

        // Root names the runtime looks for (HouseLayout, ReceiptWorldPresenter, NightLightingRules) keep Detroit's spelling.
        const string LotsRoot = HouseLayout.LotsRoot;
        const string PerimeterRoot = "05 Woodland buffer and security perimeter";

        static Transform streets, lots, gameplay, markers, perimeter, dispensaryRoot, salvageRoot, partyRoot, night, outdoorRoot, interiorRoot;
        static KitCatalog catalog;
        static MaterialLibrary library;
        static KitSpawner kit;
        static System.Random rng;
        static readonly List<string> log = new List<string>();
        static readonly List<Vector3> interiorMarks = new List<Vector3>();
        static int interiorCount, yardCount;

        [MenuItem("ProjectHollywood/After-Party/Build Level")]
        public static void Build()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Directory.CreateDirectory(Output);
            EnsureFolder(Mats); EnsureFolder(Meshes);
            log.Clear(); interiorMarks.Clear(); interiorCount = yardCount = 0;
            rng = new System.Random(2026_10_26);
            MapLandmarks.ActiveScene = L.Scene;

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
            dispensaryRoot = Root("06 HexLeaf dispensary");
            salvageRoot = Root("07 Bad Boy Salvage");
            partyRoot = Root("08 The party lot");
            night = Root(NightLightingRules.SceneMarker);
            outdoorRoot = Root("10 Courts, garden and street dressing");
            interiorRoot = Root("11 House interiors");

            Ground();
            Streets();
            Houses();
            Dispensary();
            Salvage();
            PartyLot();
            CourtsAndGarden();
            StreetDressing();
            LosAngelesFinish();
            Woods();
            Perimeter();
            GameplayLayer();
            Lighting();

            if (kit.Missing.Count > 0) throw new InvalidOperationException("Missing kit pieces: " + string.Join(",", kit.Missing));
            foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                if (r.sharedMaterials.Any(m => m == null)) log.Add("WARN null material on " + Path(r.transform));
            AssetDatabase.SaveAssets();
            EditorSceneManager.SaveScene(scene, ScenePath);
            var scenes = EditorBuildSettings.scenes.ToList();
            if (!scenes.Any(s => s.path == ScenePath)) scenes.Add(new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
            log.Insert(0, $"After-Party built: interiors {interiorCount}, yards {yardCount}, network objects {UnityEngine.Object.FindObjectsByType<Unity.Netcode.NetworkObject>(FindObjectsSortMode.None).Length}");
            File.WriteAllLines(Output + "/build.txt", log);
            Debug.Log("[AfterParty] " + log[0]);
        }

        /// <summary>Build, save, reopen (fresh NetworkObject ids), validate, bake the players' navigation and take the review shots.</summary>
        public static void BuildAndVerify()
        {
            Build();
            FinalizeNetworkIds();
            AfterPartyValidation.Run();
            AfterPartyValidation.BakeNavigation();
            AfterPartyValidation.Capture();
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
            Debug.Log($"[AfterParty] network ids: {all.Length} objects, {dupes} duplicate hashes");
            if (dupes > 0) throw new InvalidOperationException("Duplicate NetworkObject hashes: " + dupes);
        }

        // ---------------------------------------------------------------- helpers

        static Transform Root(string name) => new GameObject(name).transform;
        static Transform Group(Transform parent, string name) { var t = new GameObject(name).transform; t.SetParent(parent, false); return t; }
        static string Path(Transform t) => t.parent ? Path(t.parent) + "/" + t.name : t.name;
        static float Rand(float a, float b) => (float)(a + rng.NextDouble() * (b - a));

        static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder)) return;
            EnsureFolder(System.IO.Path.GetDirectoryName(folder).Replace('\\', '/'));
            AssetDatabase.CreateFolder(System.IO.Path.GetDirectoryName(folder).Replace('\\', '/'), System.IO.Path.GetFileName(folder));
        }

        static readonly Dictionary<string, Material> matCache = new Dictionary<string, Material>();

        /// <summary>A URP Lit material saved under AfterParty/Generated (refilled on re-runs).</summary>
        static Material Mat(string name, Color color, float smoothness = .3f, float metallic = 0f, Texture albedo = null, Texture normal = null,
            Vector2? tiling = null, Color? emission = null)
        {
            if (matCache.TryGetValue(name, out var cached) && cached) return cached;
            string path = Mats + "/AP_" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
            m.SetColor("_BaseColor", color); m.SetFloat("_Smoothness", smoothness); m.SetFloat("_Metallic", metallic);
            m.SetTexture("_BaseMap", albedo);
            m.SetTextureScale("_BaseMap", tiling ?? Vector2.one);
            if (normal) { m.SetTexture("_BumpMap", normal); m.SetTextureScale("_BumpMap", tiling ?? Vector2.one); m.EnableKeyword("_NORMALMAP"); }
            else { m.SetTexture("_BumpMap", null); m.DisableKeyword("_NORMALMAP"); }
            if (emission.HasValue)
            {
                m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", emission.Value);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            else { m.DisableKeyword("_EMISSION"); m.SetColor("_EmissionColor", Color.black); }
            if (color.a < .99f)
            {
                m.SetFloat("_Surface", 1); m.SetFloat("_Blend", 0); m.SetFloat("_ZWrite", 0);
                m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.renderQueue = 3000; m.SetOverrideTag("RenderType", "Transparent");
                m.SetShaderPassEnabled("ShadowCaster", false);
            }
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return matCache[name] = m;
        }

        /// <summary>A material from one of the Flint PBR texture sets copied into AfterParty/Textures (UVs in metres / tile).</summary>
        static Material Pbr(string name, string set, Color tint, float smoothness, float metallic = 0f, float tileMetres = 2f)
        {
            string folder = AfterPartyAssets.Textures + "/" + set;
            Texture2D Load(string suffix)
            {
                var file = Directory.GetFiles(folder, "*" + suffix + ".jpg").FirstOrDefault();
                return file == null ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(file.Replace('\\', '/'));
            }
            var normalFile = Directory.GetFiles(folder, "*NormalGL.jpg").FirstOrDefault();
            if (normalFile != null && AssetImporter.GetAtPath(normalFile.Replace('\\', '/')) is TextureImporter ti && ti.textureType != TextureImporterType.NormalMap)
            { ti.textureType = TextureImporterType.NormalMap; ti.SaveAndReimport(); }
            // Block meshes carry UVs in tiles of tileMetres already.
            return Mat(name, tint, smoothness, metallic, Load("_Color"), Load("_NormalGL"));
        }

        static Material Flint(string file) =>
            AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/EnvironmentTextures20261019/Materials/" + file + ".mat")
            ?? throw new InvalidOperationException("Missing Flint material " + file);

        /// <summary>A static block with metre UVs (ExpansionKit's mesh cache).</summary>
        static GameObject Block(Transform parent, string name, Vector3 center, Vector3 size, Material mat, bool collide = true, float uvMetres = 2f, float yaw = 0f, bool shadows = true)
            => ExpansionKit.Block(parent, name, center, size, mat, collide, uvMetres, yaw, shadows);

        static GameObject Prop(string assetPath, Transform parent, Vector3 world, float yaw, float scale = 1f, bool collide = true, string name = null)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath) ?? throw new InvalidOperationException("Missing asset " + assetPath);
            var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, parent);
            go.name = name ?? asset.name;
            go.transform.position = world; go.transform.rotation = Quaternion.Euler(0, yaw, 0); go.transform.localScale = Vector3.one * scale;
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.isStatic = true;
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) UnityEngine.Object.DestroyImmediate(c);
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
            var go = Prop(AfterPartyAssets.FlintProp(name), parent, world, yaw, scale, collide);
            if (overrideMat) foreach (var r in go.GetComponentsInChildren<Renderer>(true)) r.sharedMaterials = Enumerable.Repeat(overrideMat, r.sharedMaterials.Length).ToArray();
            return go;
        }

        /// <summary>Renderer bounds in the root's local frame (unscaled by its own rotation).</summary>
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

        // World lettering: the project's depth-tested one-sided text shader (the font's GUI shader draws through walls).
        static Material signTextMat;
        static TextMesh SignText(Transform parent, string text, Vector3 local, float yaw, float characterSize, Color color)
        {
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (!signTextMat)
            {
                string path = Mats + "/AP_SignText.mat";
                var shader = Shader.Find("ProjectHollywood/World sign text") ?? throw new InvalidOperationException("World sign text shader missing");
                signTextMat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (!signTextMat) { signTextMat = new Material(shader); AssetDatabase.CreateAsset(signTextMat, path); }
                signTextMat.shader = shader; signTextMat.mainTexture = font.material.mainTexture; signTextMat.color = Color.white; EditorUtility.SetDirty(signTextMat);
            }
            var go = new GameObject("Sign text: " + text);
            go.transform.SetParent(parent, false); go.transform.localPosition = local; go.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            var mesh = go.AddComponent<TextMesh>();
            mesh.text = text; mesh.font = font; mesh.fontSize = 64; mesh.characterSize = characterSize; mesh.anchor = TextAnchor.MiddleCenter;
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
        static void InteriorMarker(Vector3 world) { if (interiorCount < 16) { Marker("Interior_" + ++interiorCount, world + Vector3.up * .08f); interiorMarks.Add(world); } }
        static void YardMarker(Vector3 world) { if (yardCount < 16) Marker("Yard_" + ++yardCount, world + Vector3.up * .08f); }

        static Light PointLight(Transform parent, string name, Vector3 world, Color color, float intensity, float range, bool shadows = false)
        {
            var l = ExpansionKit.Light(parent, name, Vector3.zero, color, intensity, range, LightType.Point, shadows);
            l.transform.position = world; return l;
        }

        static void Beam(Transform parent, string name, Vector3 a, Vector3 b, float thickness, Material mat, bool collide = false)
        {
            var go = ProjectSetup.CreateStaticBox(parent, name, (a + b) * .5f, new Vector3(thickness, (b - a).magnitude, thickness), mat);
            go.transform.rotation = Quaternion.FromToRotation(Vector3.up, (b - a).normalized); go.isStatic = true;
            if (!collide) UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
        }

        // ---------------------------------------------------------------- ground and streets

        static Material asphalt, sidewalk, lawn, dirt, gravel, curb, paint, steel, rust, corrugated, brick, concrete, wood, darkWood, plaster, black, glow;

        static void Ground()
        {
            asphalt = Flint("ImgGenFlint_WeatheredAsphalt_Asphalt_Street_V0_4mUV");
            sidewalk = Flint("ImgGenFlint_AgedConcrete_Concrete_Aged_V0_4mUV");
            lawn = Flint("ImgGenFlint_LivingLawn_Lawn_Patchy_V0_4mUV");
            dirt = Flint("ImgGenFlint_LeafLitter_Dirt_V0_4mUV");
            gravel = Pbr("Gravel", "Ground068", new Color(.62f, .6f, .56f), .08f);
            curb = Mat("Curb", new Color(.42f, .42f, .4f), .15f);
            paint = Mat("RoadPaint", new Color(.86f, .74f, .36f), .25f);
            steel = Mat("Steel", new Color(.24f, .26f, .27f), .45f, .55f);
            rust = Pbr("Rust", "Rust001", new Color(.8f, .7f, .65f), .2f, .25f);
            corrugated = Pbr("SheetMetal", "SheetMetal002", new Color(.75f, .78f, .8f), .35f, .5f);
            brick = Pbr("Brick", "Bricks002", new Color(.78f, .62f, .56f), .12f);
            concrete = Pbr("Concrete", "Concrete035", new Color(.7f, .7f, .68f), .15f);
            wood = Mat("Timber", new Color(.36f, .25f, .16f), .25f);
            darkWood = Mat("DarkTimber", new Color(.18f, .12f, .08f), .3f);
            plaster = Mat("Plaster", new Color(.72f, .69f, .62f), .12f);
            black = Mat("Black", new Color(.03f, .03f, .035f), .3f);
            glow = Mat("PartyGlow", new Color(.9f, .2f, .75f), .4f, 0f, null, null, null, new Color(2.6f, .45f, 2.1f));

            // Flat play area (the woods ring and the hills beyond the fence are their own mesh).
            CaliforniaMaterials();
            // Southern California ground: the Flint lawn, sun-dried.
            var dryGround = Mat("DryGround", new Color(.9f, .82f, .58f), .05f, 0, lawn.GetTexture("_BaseMap"), lawn.GetTexture("_BumpMap"));
            Block(streets, "Ground — dry lawn", new Vector3(0, -.2f, 0), new Vector3(L.Woods * 2 + 2, .4f, L.Woods * 2 + 2), dryGround, true, 4f);
        }

        static void Streets()
        {
            float ave = L.AveHalfWidth, walk = L.Sidewalk;
            // Hexleaf Ave: gate to gate.
            Block(streets, "Hexleaf Ave", new Vector3(0, -.04f, 0), new Vector3(L.Fence * 2 + 4, .1f, ave * 2), asphalt, true, 4f);
            for (float x = -L.Fence + 3; x < L.Fence - 2; x += 7)
                if (Mathf.Abs(x) > L.FreakHalfWidth + 1) Block(streets, "Centre line", new Vector3(x, .012f, 0), new Vector3(3f, .01f, .14f), paint, false, 1f, 0, false);
            foreach (int side in new[] { -1, 1 })
            {
                // Sidewalks with a curb face toward the road (11 cm: under the controller's step).
                float z = side * (ave + walk * .5f);
                if (side > 0) Block(streets, "Ave sidewalk north", new Vector3(0, .055f, z), new Vector3(L.Woods * 2, .11f, walk), sidewalk, true, 4f);
                else foreach (int s in new[] { -1, 1 })
                {
                    float x0 = L.FreakHalfWidth, x1 = L.Woods;
                    Block(streets, "Ave sidewalk south", new Vector3(s * (x0 + x1) * .5f, .055f, z), new Vector3(x1 - x0, .11f, walk), sidewalk, true, 4f);
                }
                Block(streets, "Ave curb", new Vector3(0, .055f, side * (ave + .06f)), new Vector3(L.Woods * 2, .11f, .12f), curb, false, 1f);
            }
            // Crosswalk at the T.
            for (int i = -4; i <= 4; i++) Block(streets, "Crosswalk", new Vector3(i * .9f, .013f, -ave + 1.6f), new Vector3(.5f, .01f, 2.6f), paint, false, 1f, 0, false);

            // Freak St down to the south gate.
            float freakLength = L.Fence - ave + 2;
            Block(streets, "Freak St", new Vector3(0, -.03f, -ave - freakLength * .5f), new Vector3(L.FreakHalfWidth * 2, .1f, freakLength), asphalt, true, 4f);
            for (float z = -ave - 4; z > -L.Woods; z -= 7) Block(streets, "Centre line", new Vector3(0, .014f, z), new Vector3(.14f, .01f, 3f), paint, false, 1f, 0, false);

            // Rear alleys behind the houses, and the drive to the north gate behind the party lot.
            foreach (int s in new[] { -1, 1 })
                Block(streets, "Rear alley", new Vector3(s * L.AlleyX, -.02f, -(ave + walk + L.Woods) * .5f), new Vector3(L.AlleyHalfWidth * 2, .1f, L.Woods - ave - walk + 1), gravel, true, 3f);
            Block(streets, "North service drive", new Vector3(4f, -.02f, 63f), new Vector3(9f, .1f, 34f), gravel, true, 3f);
        }

        // ---------------------------------------------------------------- woods and perimeter

        static float WoodsHeight(float x, float z)
        {
            float r = Mathf.Max(Mathf.Abs(x), Mathf.Abs(z));
            if (r < L.Woods + 1f) return -.02f;
            // Gate roads stay flat; so does the trail loop.
            bool road = (Mathf.Abs(z) < 7f && Mathf.Abs(x) > L.Woods) || (Mathf.Abs(x) < 7f && z < -L.Woods) || (Mathf.Abs(x - 4f) < 7f && z > L.Woods);
            float n = Mathf.PerlinNoise(x * .045f + 31, z * .045f + 7);
            if (r < L.Fence - .5f)
            {
                if (road) return -.02f;
                float trail = Mathf.Abs(r - (L.Woods + 7.5f));
                return -.02f + Mathf.SmoothStep(0, 1, (r - L.Woods - 1) / 4f) * Mathf.SmoothStep(0, 1, (trail - 1.2f) / 2f) * (.15f + n * .55f);
            }
            return -.02f + Mathf.SmoothStep(0, 1, (r - L.Fence) / 18f) * (2.5f + n * 7f) * (road ? .35f : 1f);
        }

        static void Woods()
        {
            var root = Group(perimeter, "Wooded strip");
            const float spacing = 2f; float half = L.Fence + 30f; int cells = Mathf.RoundToInt(half * 2 / spacing);
            var v = new Vector3[(cells + 1) * (cells + 1)]; var uv = new Vector2[v.Length];
            var green = new List<int>(); var trail = new List<int>();
            for (int z = 0; z <= cells; z++) for (int x = 0; x <= cells; x++)
            {
                int i = z * (cells + 1) + x; float px = x * spacing - half, pz = z * spacing - half;
                v[i] = new Vector3(px, WoodsHeight(px, pz), pz); uv[i] = new Vector2(px / 4f, pz / 4f);
            }
            for (int z = 0; z < cells; z++) for (int x = 0; x < cells; x++)
            {
                float px = (x + .5f) * spacing - half, pz = (z + .5f) * spacing - half;
                float r = Mathf.Max(Mathf.Abs(px), Mathf.Abs(pz));
                if (r < L.Woods + 1f) continue;
                var list = r < L.Fence && Mathf.Abs(r - (L.Woods + 7.5f)) < 1.6f ? trail : green;
                int a = z * (cells + 1) + x, b = a + 1, c = a + cells + 1, d = c + 1;
                list.AddRange(new[] { a, c, b, b, c, d });
            }
            var mesh = new Mesh { name = "AP_WoodsGround", indexFormat = IndexFormat.UInt32 };
            mesh.vertices = v; mesh.uv = uv; mesh.subMeshCount = 2; mesh.SetTriangles(green, 0); mesh.SetTriangles(trail, 1);
            mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
            mesh = SaveMesh(mesh, "AP_WoodsGround");
            var ground = Group(root, "Woodland floor with trail loop");
            ground.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            ground.gameObject.AddComponent<MeshRenderer>().sharedMaterials = new[] { dryLawn ?? library.Get("Lawn_Patchy"), dirt };
            ground.gameObject.AddComponent<MeshCollider>().sharedMesh = mesh; ground.gameObject.isStatic = true;

            // Trees: dense outside the fence (the horizon), a playable stand inside it with the trail clear.
            var trees = Group(root, "Trees");
            string[] ids = { "DHB_Tree_Spruce", "DHB_Tree_Volunteer", "DHB_Tree_Street_Maple", "DHB_Tree_Spruce", "DHB_Tree_Street_Locust" };
            int planted = 0;
            for (float x = -half + 3; x < half - 3; x += 4.6f)
                for (float z = -half + 3; z < half - 3; z += 4.6f)
                {
                    float px = x + Rand(-1.6f, 1.6f), pz = z + Rand(-1.6f, 1.6f);
                    float r = Mathf.Max(Mathf.Abs(px), Mathf.Abs(pz));
                    if (r < L.Woods + 2.5f) continue;
                    bool inside = r < L.Fence - 1.5f;
                    if (r > L.Fence - 2.5f && r < L.Fence + 2.5f) continue;              // the fence line
                    if (inside && Mathf.Abs(r - (L.Woods + 7.5f)) < 2.6f) continue;     // the trail
                    if (Mathf.Abs(pz) < 8f || Mathf.Abs(px) < 8f || Mathf.Abs(px - 4f) < 8f) continue;   // gate roads
                    if (inside && rng.NextDouble() < .35f) continue;
                    if (InSignView(px, pz)) continue;                                  // the hills sign's backdrop
                    // Inside the fence in front of the hills sign the woods stay, but as cypress that stands below its sightline.
                    bool low = inside && pz > L.Woods && Mathf.Abs(px - SignX) < 26f;
                    var t = StripTree(trees, new Vector3(px, WoodsHeight(px, pz) - .05f, pz), inside, low);
                    if (t) { planted++; foreach (var c in t.GetComponentsInChildren<Transform>(true)) c.gameObject.isStatic = true; }
                    if (inside && rng.NextDouble() < .45f)
                        kit.Spawn(rng.NextDouble() < .5 ? "DHB_Shrub_Overgrown" : "DHB_Shrub_Juniper", trees, new Vector3(px + Rand(-2, 2), WoodsHeight(px, pz), pz + Rand(-2, 2)), Quaternion.Euler(0, Rand(0, 360), 0), Vector3.one * Rand(.8f, 1.3f), null, null, false);
                }
            // Fallen logs and stumps on the trail for cover.
            for (int i = 0; i < 18; i++)
            {
                float a = i / 18f * Mathf.PI * 2f, r = L.Woods + Rand(3.5f, 5.5f);
                var p = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * r;
                float sq = Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.z)); p *= (L.Woods + Rand(3.5f, 5.5f)) / Mathf.Max(sq, .01f);
                if (Mathf.Abs(p.z) < 9 || Mathf.Abs(p.x) < 9) continue;
                p.y = WoodsHeight(p.x, p.z);
                if (i % 2 == 0) Flintprop("tree_stump_02", trees, p, Rand(0, 360), 1f, true, Mat("Bark", new Color(.24f, .18f, .13f), .1f));
                else kit.Spawn("DHB_Branch_Pile", trees, p, Quaternion.Euler(0, Rand(0, 360), 0), null, null, null, true);
            }
            log.Add($"Woods: {planted} trees");
        }

        static Mesh SaveMesh(Mesh mesh, string name)
        {
            string path = Meshes + "/" + name + ".asset";
            var old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (old == null) { mesh.name = name; AssetDatabase.CreateAsset(mesh, path); return mesh; }
            EditorUtility.CopySerialized(mesh, old); old.name = name; EditorUtility.SetDirty(old); UnityEngine.Object.DestroyImmediate(mesh); return old;
        }

        // The security fence: continuous collision, chain-link bays, and a locked double gate at each road (the raid gates:
        // ReceiptWorldPresenter.FindGates pairs the "Locked gate frame" posts 9 m apart).
        static void Perimeter()
        {
            var fence = Group(perimeter, "Security fence — continuous collision");
            var yellow = Mat("WarningYellow", new Color(.8f, .55f, .09f), .15f);
            float F = L.Fence;
            var sides = new[] { (new Vector3(-F, 0, -F), new Vector3(F, 0, -F)), (new Vector3(F, 0, -F), new Vector3(F, 0, F)), (new Vector3(F, 0, F), new Vector3(-F, 0, F)), (new Vector3(-F, 0, F), new Vector3(-F, 0, -F)) };
            for (int s = 0; s < 4; s++)
            {
                var (a, b) = sides[s]; var edge = Group(fence, "Fence side " + s);
                var dir = (b - a).normalized; var inward = Vector3.Cross(dir, Vector3.up); var rot = Quaternion.LookRotation(inward);
                var wall = Group(edge, "Solid continuous boundary"); wall.position = (a + b) * .5f + Vector3.up * 3.05f; wall.rotation = rot;
                wall.gameObject.AddComponent<BoxCollider>().size = new Vector3((b - a).magnitude + .4f, 6.8f, .3f);
                int bays = Mathf.RoundToInt((b - a).magnitude / 3f);
                for (int bay = 0; bay < bays; bay++)
                {
                    Vector3 c = a + dir * (bay * 3 + 1.5f);
                    for (int tier = 0; tier < 2; tier++) kit.Spawn("DHB_Fence_Chain_Bay_H183", edge, c + Vector3.up * (.1f + tier * 1.83f), rot, null, null, "Chain link bay", false);
                    Vector3 post = a + dir * (bay * 3);
                    Block(edge, "Steel post", post + Vector3.up * 2.05f, new Vector3(.1f, 4.1f, .1f), steel, false, 1f, 0, true);
                    Beam(edge, "Anti-climb arm", post + Vector3.up * 4.05f, post + Vector3.up * 4.55f + inward * .45f, .05f, steel);
                }
                for (int strand = 0; strand < 3; strand++)
                {
                    Vector3 off = Vector3.up * (4.15f + strand * .18f) + inward * (.08f + strand * .16f);
                    Beam(edge, "Razor wire", a + off, b + off, .02f, steel);
                }
            }
            foreach (var gate in L.Gates)
            {
                var g = Group(fence, "Raid gate " + gate);
                var inward = -gate; inward.y = 0; inward.Normalize();
                var along = Vector3.Cross(Vector3.up, inward);
                foreach (int s in new[] { -1, 1 }) Beam(g, "Locked gate frame", gate + along * (s * 4.5f), gate + along * (s * 4.5f) + Vector3.up * 5.2f, .22f, steel);
                Beam(g, "Gate cross beam", gate - along * 4.5f + Vector3.up * 5.2f, gate + along * 4.5f + Vector3.up * 5.2f, .2f, steel);
                var rot = Quaternion.LookRotation(inward);
                foreach (int s in new[] { -1, 1 })
                    kit.Spawn("DHB_Gate_Chain_Drive_W180_H183", g, gate + along * (s * 2.2f) + inward * .05f, rot, new Vector3(2.4f, 1.15f, 1f), null, "Locked gate leaf", false);
                var plate = Block(g, "Locked access warning plate", gate + Vector3.up * 2.1f + inward * .2f, new Vector3(2f, .65f, .06f), yellow, false, 1f);
                plate.transform.rotation = rot;
            }
        }

        // ---------------------------------------------------------------- gameplay layer, lighting

        static readonly List<Vector3> guestSpawns = new List<Vector3>();
        static readonly List<(Vector3 at, float yaw)> hunterSpawns = new List<(Vector3, float)>();

        static void GameplayLayer()
        {
            var match = ProjectSetup.CreateSceneMatchStateAndHud(hunterSpawns.Select(h => h.at).ToArray(), guestSpawns.ToArray());
            for (int i = 0; i < match.hunterSpawnPoints.Length; i++) match.hunterSpawnPoints[i].rotation = Quaternion.Euler(0, hunterSpawns[i].yaw, 0);
            foreach (var s in match.hunterSpawnPoints.Concat(match.survivorSpawnPoints)) Marker("Spawn_" + s.name, s.position);
            // Street supplies (the houses, shops and yards add their own).
            Pickup("Ave_Oil_West", PickupItemType.BabyOil, new Vector3(-30f, .78f, 6.6f));
            Pickup("Ave_Oil_East", PickupItemType.BabyOil, new Vector3(30f, .78f, -6.6f));
            Pickup("Freak_St_Bat", PickupItemType.BaseballBat, new Vector3(-7.2f, .78f, -45f));
            // Route checkpoints the validation walks to (alleys, gates, woods trail).
            foreach (int s in new[] { -1, 1 }) { Marker("Alley_" + s + "_north", new Vector3(s * L.AlleyX, .1f, -12f)); Marker("Alley_" + s + "_south", new Vector3(s * L.AlleyX, .1f, -60f)); }
            foreach (var gate in L.Gates) { var inward = -gate; inward.y = 0; Marker("Gate_" + gate, gate + inward.normalized * 3f + Vector3.up * .1f); }
            for (int i = 0; i < 8; i++)
            {
                float a = i / 8f * Mathf.PI * 2f + .3f; var p = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                p *= (L.Woods + 7.5f) / Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.z));
                p.y = WoodsHeight(p.x, p.z) + .1f; Marker("Trail_" + i, p);
            }
        }

        static WorldItemPickup Pickup(string name, PickupItemType type, Vector3 at)
        {
            var p = ProjectSetup.CreateSceneItemPickup(name, type, at); p.transform.SetParent(gameplay, true); return p;
        }

        // Detroit's night (DetroitHorrorPresentation.ApplyNightLighting) without its Detroit-only dressing: the same sky
        // material, ambient, fog and grade, so GameplayBrightness and NightLightingDirector treat both maps alike. The fog
        // leans a little toward the party's magenta.
        static void Lighting()
        {
            ProjectSetup.SetupSceneLightingAndCamera("After-Party overview camera", new Vector3(-70, 55, -80));
            var camera = Camera.main; camera.transform.LookAt(Vector3.zero); camera.farClipPlane = 260;
            var moon = GameObject.Find("Directional Light").GetComponent<Light>();
            moon.name = "Moonlight"; moon.transform.SetParent(night, true);
            RenderSettings.sun = moon;
            var sky = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/DetroitHorror/OvercastNightSky.mat");
            if (sky) RenderSettings.skybox = sky;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(.16f, .2f, .31f); RenderSettings.ambientEquatorColor = new Color(.085f, .105f, .17f); RenderSettings.ambientGroundColor = new Color(.04f, .045f, .065f);
            RenderSettings.ambientIntensity = 1; RenderSettings.reflectionIntensity = .14f;
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared; RenderSettings.fogDensity = .026f;
            RenderSettings.fogColor = new Color(.13f, .14f, .21f);
            moon.transform.rotation = Quaternion.Euler(32, -38, 0); moon.color = new Color(.62f, .74f, 1f); moon.intensity = .4f;
            moon.shadows = LightShadows.Soft; moon.shadowStrength = .85f;
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>("Assets/_Project/DetroitHorror/NightGrade.asset");
            if (profile) { var volume = night.gameObject.AddComponent<Volume>(); volume.isGlobal = true; volume.priority = 100; volume.sharedProfile = profile; }
            camera.clearFlags = CameraClearFlags.Skybox; camera.backgroundColor = RenderSettings.fogColor; camera.allowHDR = true;
            if (!camera.TryGetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>(out var data))
                data = camera.gameObject.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            data.renderPostProcessing = true; data.requiresDepthTexture = true;
            CaliforniaSky();
        }
    }
}
#endif
