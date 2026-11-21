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
    // Overhauls the Detroit mansion estate Grotto and entire Pool Resort area in-place on
    // Assets/_Project/Scenes/DetroitNeighborhood.unity while preserving all swimmable water bounds,
    // east coping climb-out clearance, grotto cavern swim access, and bot navigation.
    // Batch: -executeMethod ProjectHollywood.Editor.DetroitGrottoPoolPolishPass.Run
    public static class DetroitGrottoPoolPolishPass
    {
        const string ScenePath = "Assets/_Project/Scenes/DetroitNeighborhood.unity";
        const string OutDir = "Assets/_Project/Generated/GrottoPoolPolish";
        const string ExteriorRoot = "11 Mansion estate exterior — motor court, pool, grotto and gardens";
        const string PolishGroupName = "Pool and grotto resort overhaul (2026-11-15)";

        static readonly Color WarmAmber = new Color(1f, 0.72f, 0.40f);
        static readonly Color WarmFestoon = new Color(1f, 0.78f, 0.46f);
        static readonly Color PoolAqua = new Color(0.28f, 0.86f, 0.98f);
        static readonly Color PlungeCyan = new Color(0.42f, 0.94f, 1f);

        static readonly Dictionary<string, Material> Mats = new Dictionary<string, Material>();
        static readonly Dictionary<string, Mesh> Meshes = new Dictionary<string, Mesh>();

        public static void Run()
        {
            var log = new StringBuilder();
            try
            {
                // First ensure the watertight 2-submesh sculpted SDF rock formation & swim colliders are up to date.
                GrottoSwimPass.Run();

                var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                var ext = GameObject.Find(ExteriorRoot)?.transform ?? throw new InvalidOperationException("Missing " + ExteriorRoot);
                var grotto = ext.Cast<Transform>().First(t => t.name.StartsWith("Grotto"));
                var pool = ext.Cast<Transform>().First(t => t.name.StartsWith("Pool resort"));
                var extras = ext.Cast<Transform>().FirstOrDefault(t => t.name.StartsWith("Resort extras"));

                Directory.CreateDirectory(OutDir);
                Mats.Clear();
                Meshes.Clear();

                // Remove any previous overhaul group cleanly before rebuilding.
                var prev = ext.Find(PolishGroupName);
                if (prev) Object.DestroyImmediate(prev.gameObject);

                var root = new GameObject(PolishGroupName).transform;
                root.SetParent(ext, false);

                var poolBounds = GetPoolBounds(pool);
                log.AppendLine($"Pool world bounds: {poolBounds.min:F2}..{poolBounds.max:F2}");

                // Order matters cleanly: materials & textures -> pool water/hardware -> grotto -> spa -> fire lounge -> deck -> outdoor bar.
                PrepareSharedMaterials();
                UpgradePoolWaterAndHardware(root, pool, poolBounds, log);
                UpgradeGrottoCavernWaterfallsAndSurroundings(root, ext, grotto, poolBounds, log);
                UpgradeSpilloverSpa(root, pool, log);
                UpgradeFireLounge(root, pool, log);
                UpgradeLoungersFireBowlsAndValet(root, pool, extras, poolBounds, log);
                UpgradeOutdoorBar(root, extras, log);

                Physics.SyncTransforms();
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                AssetDatabase.SaveAssets();
                log.AppendLine("Saved polished scene.");

                // Re-merge small static draw calls & rebake NavMesh so runtime visuals & bot paths match cleanly.
                StaticDrawMerge.Run();
                Expansion.ExpansionBuilder.BakePlayerNavigation();
                log.AppendLine("Static draw merge & navigation rebake completed.");
            }
            catch (Exception e)
            {
                log.AppendLine("[DetroitGrottoPoolPolish] FAILED: " + e);
                Debug.LogException(e);
            }

            Debug.Log("[DetroitGrottoPoolPolish]\n" + log);
            Directory.CreateDirectory("Recordings/GrottoSwim_2026-10-23");
            File.WriteAllText("Recordings/GrottoSwim_2026-10-23/polish_report.txt", log.ToString());
        }

        static Bounds GetPoolBounds(Transform pool)
        {
            var pw = pool.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Pool water");
            if (pw && pw.TryGetComponent<MeshRenderer>(out var mr)) return mr.bounds;
            return new Bounds(new Vector3(57.6f, -0.07f, 126f), new Vector3(8f, 0.1f, 24f));
        }

        // ------------------------------------------------------------------ Materials & Procedural Textures
        static Material LoadExtMat(string fileName) =>
            AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/MansionExterior20261019/Materials/" + fileName);

        static void PrepareSharedMaterials()
        {
            // Tune existing Pool water material so normal ripples scroll and caustics/lighting read crisply.
            var water = LoadExtMat("Pool water - Flint Ice003 normal.mat");
            if (water)
            {
                water.SetColor("_BaseColor", new Color(0.04f, 0.37f, 0.48f, 0.50f));
                water.SetFloat("_BumpScale", 0.68f);
                water.SetTextureScale("_BumpMap", new Vector2(2.6f, 4.2f));
                water.SetFloat("_Smoothness", 0.96f);
                water.EnableKeyword("_EMISSION");
                water.SetColor("_EmissionColor", new Color(0.010f, 0.055f, 0.080f));
                EditorUtility.SetDirty(water);
                Mats["Water"] = water;
            }

            // Soften harsh pure-white coping LED reveal strip into sleek icy-cyan architectural glow.
            var poolGlow = LoadExtMat("Pool light glow.mat");
            if (poolGlow)
            {
                poolGlow.SetColor("_BaseColor", new Color(0.62f, 0.94f, 1f));
                poolGlow.SetColor("_EmissionColor", new Color(0.38f, 1.25f, 1.75f));
                EditorUtility.SetDirty(poolGlow);
            }

            Mats["Travertine"] = LoadExtMat("Travertine pool deck - Flint Tiles139.mat");
            Mats["Limestone"] = LoadExtMat("Honed limestone - Flint Marble012.mat");
            Mats["Teak"] = LoadExtMat("Outdoor teak - oak veneer and Flint Wood095.mat");
            Mats["Iron"] = LoadExtMat("Satin black iron.mat");
            Mats["Stainless"] = LoadExtMat("Brushed stainless.mat");
            Mats["Copper"] = LoadExtMat("Aged copper.mat");
            Mats["Granite"] = LoadExtMat("Honed black granite - Flint Marble012.mat");
            Mats["Cushion"] = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/MansionLuxury20261019/Materials/Ivory tailored upholstery - Flint Fabric076.mat");
            Mats["GlowWarm"] = LoadExtMat("Lantern warm glow.mat");
            Mats["Falls"] = LoadExtMat("Falling water sheet - streaks and Flint Ice003.mat");
            Mats["Rock"] = LoadExtMat("Grotto layered stone - Flint Rock022.mat");
            Mats["MossStone"] = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Generated/GrottoSwim/GrottoMossyWetStone.mat");

            // Rich wet dark slate/basalt for interior cave bench, spillway weir lip, and cauldron pedestals.
            var wetSlate = BuildSolidOrCloneMat("WetDarkSlate", Mats["Rock"], new Color(0.24f, 0.25f, 0.27f), 0.62f, 0f, bumpScale: 0.95f);
            Mats["WetSlate"] = wetSlate;

            // Volcanic lava stones + subtle glowing embers for fire table & fire bowls.
            Mats["LavaStone"] = BuildSolidOrCloneMat("LavaStone", Mats["Granite"], new Color(0.11f, 0.10f, 0.10f), 0.14f, 0.05f, bumpScale: 1.1f);
            Mats["EmberGlow"] = BuildSolidOrCloneMat("EmberGlow", null, new Color(0.22f, 0.06f, 0.02f), 0.18f, 0f,
                emission: new Color(2.4f, 0.55f, 0.08f));

            // Warm Edison bulb & bar amber LED strip.
            Mats["EdisonGlow"] = BuildSolidOrCloneMat("EdisonBulbGlow", null, new Color(1f, 0.82f, 0.52f), 0.2f, 0f,
                emission: new Color(2.8f, 1.65f, 0.62f));
            Mats["BarLedGlow"] = BuildSolidOrCloneMat("BarAmberLed", null, new Color(1f, 0.72f, 0.36f), 0.3f, 0f,
                emission: new Color(2.0f, 1.08f, 0.36f));

            // Brushed bronze + clear glass + cocktail / towel accents.
            Mats["Bronze"] = BuildSolidOrCloneMat("WarmBrushedBronze", null, new Color(0.32f, 0.23f, 0.15f), 0.64f, 0.82f);
            Mats["Chrome"] = BuildSolidOrCloneMat("PolishedPoolChrome", null, new Color(0.84f, 0.87f, 0.90f), 0.92f, 0.96f);
            Mats["TowelIvory"] = BuildSolidOrCloneMat("TowelIvoryCotton", Mats["Cushion"], new Color(0.93f, 0.91f, 0.87f), 0.14f, 0f);
            Mats["TowelNavy"] = BuildSolidOrCloneMat("TowelNavyCotton", Mats["Cushion"], new Color(0.11f, 0.20f, 0.33f), 0.14f, 0f);
            Mats["GlassClear"] = BuildTransparentMat("HurricaneClearGlass", new Color(0.86f, 0.94f, 0.98f, 0.30f), 0.96f, false);
            Mats["DrinkAmber"] = BuildTransparentMat("CocktailAmber", new Color(0.88f, 0.44f, 0.10f, 0.74f), 0.88f, false,
                emission: new Color(0.14f, 0.06f, 0.01f));
            Mats["DrinkTeal"] = BuildTransparentMat("CocktailBlueCuracao", new Color(0.18f, 0.78f, 0.92f, 0.76f), 0.88f, false,
                emission: new Color(0.03f, 0.14f, 0.20f));

            // Animated Laminar jet stream material (flowing translucent crystal water jet).
            var jetTex = GenerateStreakTexture("LaminarJet_Streak.png");
            var jetMat = BuildTransparentMat("LaminarWaterJet", new Color(0.74f, 0.94f, 1f, 0.56f), 0.94f, true,
                emission: new Color(0.08f, 0.24f, 0.34f), tex: jetTex, additive: false);
            Mats["Jet"] = jetMat;

            // Splash foam apron texture & material using Particles/Unlit additive so zero disc boundary ever appears over water.
            var foamTex = GenerateSplashFoamTexture("SplashFoam_Apron.png");
            string foamPath = $"{OutDir}/WaterfallSplashFoam.mat";
            var foamMat = AssetDatabase.LoadAssetAtPath<Material>(foamPath);
            if (!foamMat) { foamMat = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit")) { name = "WaterfallSplashFoam" }; AssetDatabase.CreateAsset(foamMat, foamPath); }
            else foamMat.shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            foamMat.enableInstancing = true;
            foamMat.SetTexture("_BaseMap", foamTex);
            foamMat.SetColor("_BaseColor", new Color(0.52f, 0.78f, 0.88f, 0.65f));
            foamMat.SetFloat("_Surface", 1f);
            foamMat.SetFloat("_Blend", 2f);
            foamMat.SetFloat("_Cull", 0f);
            foamMat.SetFloat("_ZWrite", 0f);
            foamMat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            foamMat.SetFloat("_DstBlend", (float)BlendMode.One);
            foamMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            foamMat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            foamMat.DisableKeyword("_ALPHAMODULATE_ON");
            foamMat.renderQueue = 3100;
            foamMat.SetOverrideTag("RenderType", "Transparent");
            foamMat.SetShaderPassEnabled("ShadowCaster", false);
            EditorUtility.SetDirty(foamMat);
            Mats["SplashFoam"] = foamMat;

            // Pool floor animated caustics shimmer material.
            var causticsTex = GenerateCausticsTexture("PoolCaustics_Tile.png");
            var causticsMat = BuildTransparentMat("PoolFloorCaustics", new Color(0.32f, 0.84f, 0.96f, 0.24f), 0.1f, false,
                emission: new Color(0.14f, 0.42f, 0.54f), tex: causticsTex, additive: true);
            causticsMat.SetTexture("_EmissionMap", causticsTex);
            EditorUtility.SetDirty(causticsMat);
            Mats["Caustics"] = causticsMat;

            // Textured woven resort outdoor rug under the fire lounge.
            var rugTex = GenerateOutdoorRugTexture("ResortPatioRug.png");
            var rugMat = BuildSolidOrCloneMat("ResortOutdoorRug", null, Color.white, 0.10f, 0f, tex: rugTex);
            Mats["Rug"] = rugMat;

            // Warm multi-layered flame material (softer than harsh spiky neon yellow).
            var flameTex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Project/MansionExterior20261019/Textures/Generated/Flame.png");
            var softFlame = BuildTransparentMat("ResortSoftFlame", new Color(1.85f, 0.92f, 0.36f, 0.88f), 0f, true,
                tex: flameTex, additive: true);
            Mats["SoftFlame"] = softFlame;
        }

        static Material BuildSolidOrCloneMat(string name, Material cloneFrom, Color color, float smoothness, float metallic,
            float bumpScale = 0f, Color? emission = null, Texture2D tex = null)
        {
            string path = $"{OutDir}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat)
            {
                mat = cloneFrom ? new Material(cloneFrom) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
                mat.name = name;
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.enableInstancing = true;
            if (tex != null) mat.SetTexture("_BaseMap", tex);
            else if (cloneFrom == null) mat.SetTexture("_BaseMap", null);
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_Metallic", metallic);
            if (bumpScale > 0f && mat.HasProperty("_BumpScale")) mat.SetFloat("_BumpScale", bumpScale);
            if (emission.HasValue)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emission.Value);
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            else if (cloneFrom == null)
            {
                mat.DisableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", Color.black);
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static Material BuildTransparentMat(string name, Color color, float smoothness, bool doubleSided,
            Color? emission = null, Texture2D tex = null, bool additive = false)
        {
            string path = $"{OutDir}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.enableInstancing = true;
            mat.SetTexture("_BaseMap", tex);
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_Metallic", 0f);
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", additive ? 2f : 0f);
            mat.SetFloat("_AlphaClip", 0f);
            mat.SetFloat("_ZWrite", 0f);
            mat.SetFloat("_Cull", doubleSided ? 0f : 2f);
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            mat.SetFloat("_DstBlendAlpha", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.DisableKeyword("_ALPHATEST_ON");
            mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            mat.renderQueue = additive ? 3050 : 3000;
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.SetShaderPassEnabled("ShadowCaster", false);
            mat.SetShaderPassEnabled("DepthOnly", false);
            if (emission.HasValue)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetTexture("_EmissionMap", tex);
                mat.SetColor("_EmissionColor", emission.Value);
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            else
            {
                mat.DisableKeyword("_EMISSION");
                mat.SetTexture("_EmissionMap", null);
                mat.SetColor("_EmissionColor", Color.black);
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // ------------------------------------------------------------------ Pool Water, Underwater Niches & Hardware
        static void UpgradePoolWaterAndHardware(Transform root, Transform pool, Bounds pb, StringBuilder log)
        {
            var g = Group(root, "01 Pool Water, Caustics, Niche Lights & Hardware");

            // 1. Caustics shimmer layer gently hovering just above the sloped floor (visual only).
            var causticsMesh = SaveMesh("PoolCausticsMesh", () =>
            {
                var b = new MeshBuild();
                float w = pb.size.x - 0.16f, l = pb.size.z - 0.16f;
                int nx = 8, nz = 24;
                for (int j = 0; j <= nz; j++)
                {
                    float tz = (float)j / nz;
                    float z = -l * 0.5f + l * tz;
                    float y = -Mathf.Lerp(1.02f, 1.82f, Mathf.SmoothStep(0f, 1f, tz));
                    for (int i = 0; i <= nx; i++)
                    {
                        float x = -w * 0.5f + w * i / nx;
                        b.Add(new Vector3(x, y, z), Vector3.up, new Vector2(x / 3.2f, z / 3.2f));
                    }
                }
                for (int j = 0; j < nz; j++)
                    for (int i = 0; i < nx; i++)
                    {
                        int a = j * (nx + 1) + i;
                        b.QuadFacing(a, a + nx + 1, a + nx + 2, a + 1, Vector3.up);
                    }
                return b.ToMesh();
            });
            var causticsGo = SpawnMesh(g, "Pool floor caustics shimmer", causticsMesh, Mats["Caustics"],
                new Vector3(pb.center.x, 0f, pb.center.z), 0f, shadows: false);
            causticsGo.isStatic = false;
            var cam = causticsGo.AddComponent<EstateAmbientMotion>();
            cam.kind = EstateAmbientMotion.Kind.WaterFlow;
            cam.flow = new Vector2(0.035f, 0.028f);

            // 2. Replace the 4 mid-floor "UFO dot" underwater lights with recessed chrome wall niches along west & east walls.
            var oldPoolLights = pool.GetComponentsInChildren<Light>(true).Where(l => l.name == "Pool underwater light").ToArray();
            var nicheSpecs = new[]
            {
                (pos: new Vector3(pb.min.x + 0.02f, -0.52f, pb.min.z + 5.8f), aim: Vector3.right),
                (pos: new Vector3(pb.max.x - 0.02f, -0.52f, pb.min.z + 5.8f), aim: Vector3.left),
                (pos: new Vector3(pb.min.x + 0.02f, -0.68f, pb.min.z + 14.8f), aim: Vector3.right),
                (pos: new Vector3(pb.max.x - 0.02f, -0.68f, pb.min.z + 14.8f), aim: Vector3.left),
            };
            var nicheMesh = BuildPoolNicheMesh();
            for (int i = 0; i < nicheSpecs.Length; i++)
            {
                var (p, aim) = nicheSpecs[i];
                float yaw = Mathf.Atan2(aim.x, aim.z) * Mathf.Rad2Deg;
                SpawnMesh(g, "Pool wall light niche", nicheMesh, new[] { Mats["Chrome"], loadPoolGlowFallback() }, p, yaw, shadows: false);
                if (i < oldPoolLights.Length)
                {
                    var l = oldPoolLights[i];
                    l.transform.position = p + aim * 0.14f;
                    l.type = LightType.Spot;
                    l.transform.rotation = Quaternion.LookRotation((aim * 2.2f + Vector3.down * 0.35f).normalized);
                    l.spotAngle = 115f;
                    l.innerSpotAngle = 62f;
                    l.color = new Color(0.28f, 0.84f, 1f);
                    l.intensity = 3.2f;
                    l.range = 8.5f;
                }
            }

            // 3. Brushed stainless shallow-end entry handrails (SW steps) & west deep-end pool ladder (keeps east climb-out clear!).
            var railMesh = BuildPoolHandrailMesh();
            foreach (float rx in new[] { pb.min.x + 0.25f, pb.min.x + 2.25f })
                SpawnMesh(g, "Stainless pool entry handrail", railMesh, Mats["Chrome"], new Vector3(rx, 0.045f, pb.min.z - 0.18f), 0f, shadows: true);

            var ladderMesh = BuildPoolLadderMesh();
            SpawnMesh(g, "Stainless deep-end exit ladder", ladderMesh, Mats["Chrome"], new Vector3(pb.min.x + 0.02f, 0.045f, pb.min.z + 13.8f), 90f, shadows: true);

            // 4. Four bronze laminar deck water jets along the pool edges arcing shimmering aqua streams into the pool.
            var jetNozzleMesh = BuildDeckJetNozzleMesh();
            var jetArcMesh = BuildParabolicJetMesh(1.85f, 0.68f);
            foreach (float jz in new[] { pb.min.z + 4.4f, pb.min.z + 11.2f })
            {
                foreach (bool west in new[] { true, false })
                {
                    float nx = west ? pb.min.x - 0.32f : pb.max.x + 0.32f;
                    float yaw = west ? 90f : -90f;
                    var np = new Vector3(nx, 0.046f, jz);
                    SpawnMesh(g, "Bronze deck jet nozzle", jetNozzleMesh, Mats["Bronze"], np, yaw, shadows: false);
                    var arcGo = SpawnMesh(g, "Laminar water arc", jetArcMesh, Mats["Jet"], np + new Vector3(west ? 0.05f : -0.05f, 0.02f, 0f), yaw, shadows: false);
                    arcGo.isStatic = false;
                    var flow = arcGo.AddComponent<EstateAmbientMotion>();
                    flow.kind = EstateAmbientMotion.Kind.WaterFlow;
                    flow.flow = new Vector2(0f, -1.35f);
                }
            }

            log.AppendLine("Pool: caustics shimmer added, 4 wall niche lights converted, 2 SW handrails, 1 west ladder, 4 laminar deck jets.");
        }

        static Material loadPoolGlowFallback() =>
            LoadExtMat("Pool light glow.mat") ?? Mats["EdisonGlow"];

        // ------------------------------------------------------------------ Grotto Waterfalls, Cave Shelf, Mossy Boulders, Foliage & Torches
        static void UpgradeGrottoCavernWaterfallsAndSurroundings(Transform root, Transform ext, Transform grotto, Bounds pb, StringBuilder log)
        {
            var g = Group(root, "02 Grotto Sanctuary, Waterfalls, Moss Boulders & Torches");

            // Hide legacy flat shower-curtain waterfalls visually so we replace them with layered sculpted rock-lip cascades & plunge foam.
            foreach (var oldName in new[] { "Grotto waterfall", "Grotto side cascade" })
            {
                var old = grotto.Find(oldName);
                if (old) old.gameObject.SetActive(false);
            }

            // Re-color or disable the sterile grey concrete cube palm planters beside the grotto (keep hulls intact if needed, or replace neatly).
            foreach (Transform t in ext.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "Palm planter" && t.position.z > pb.max.z - 8f)
                {
                    // Re-skin grotto shoulder planters from harsh white limestone box into dark natural wet slate base so boulders cradle them naturally.
                    if (t.TryGetComponent<MeshRenderer>(out var pr))
                    {
                        var ms = pr.sharedMaterials;
                        if (ms.Length > 0) ms[0] = Mats["WetSlate"];
                        pr.sharedMaterials = ms;
                    }
                }
                // Tone down rear grotto wall uplights that previously burned white hotspots right against the back rock face.
                if (t.TryGetComponent<Light>(out var light) && t.position.z > pb.max.z - 0.5f && t.position.z < pb.max.z + 5f &&
                    t.position.x > pb.min.x - 3f && t.position.x < pb.max.x + 3f && light.name != "Grotto cave amber glow" && light.name != "Waterfall backlight")
                {
                    light.intensity = Mathf.Min(light.intensity, 0.7f);
                    light.range = Mathf.Min(light.range, 3.8f);
                }
            }

            // 1. Cloak the exposed interior beige travertine deck strip inside the grotto cave (z = 137.85..141.6) with a wet dark carved slate cavern bench!
            var shelfMesh = SaveMesh("GrottoCavernBench", () =>
            {
                var b = new MeshBuild();
                var rule = new UvRule(1.4f, 1, 0);
                // Lower wet step shelf flush just above waterline (-0.10..+0.28) spanning rear cave width.
                AddRoundedBevelBox(b, new Vector3(7.6f, 0.38f, 2.35f), new Vector3(0f, 0.09f, 0.80f), 0.06f, rule);
                // Upper dry rocky candle/fern ledge (+0.26..+0.64) tucked cleanly back against cave rear stone wall.
                AddRoundedBevelBox(b, new Vector3(7.0f, 0.38f, 1.38f), new Vector3(0f, 0.45f, 1.42f), 0.07f, rule);
                return b.ToMesh();
            });
            SpawnMesh(g, "Grotto interior wet slate cavern ledge", shelfMesh, Mats["WetSlate"],
                new Vector3(pb.center.x, 0f, pb.max.z + 0.04f), 0f, shadows: true);

            // 2. Sculpted dark wet rock spillway weir lips + multi-layered main, side, and west trickle waterfalls + surface splash foam rings.
            float gz = pb.max.z - 4.45f; // ~133.55
            var mainWeir = SaveMesh("MainWeirRockLip", () =>
            {
                var b = new MeshBuild();
                AddRoundedBevelBox(b, new Vector3(3.6f, 0.24f, 0.78f), Vector3.zero, 0.09f, new UvRule(1.2f, 1, 0));
                return b.ToMesh();
            });
            SpawnMesh(g, "Main waterfall wet stone weir lip", mainWeir, Mats["WetSlate"], new Vector3(pb.center.x, 3.04f, gz - 0.15f), 0f, shadows: true);

            var sideWeir = SaveMesh("SideWeirRockLip", () =>
            {
                var b = new MeshBuild();
                AddRoundedBevelBox(b, new Vector3(1.15f, 0.20f, 0.62f), Vector3.zero, 0.08f, new UvRule(1.2f, 1, 0));
                return b.ToMesh();
            });
            SpawnMesh(g, "East cascade wet stone lip", sideWeir, Mats["WetSlate"], new Vector3(pb.max.x - 0.55f, 2.08f, gz + 0.05f), 14f, shadows: true);

            // Curved dual-layer waterfall sheets ending neatly right at y = -0.075 (with splash foam disk hiding the waterline edge!).
            SpawnFlowingWaterfall(g, "Main waterfall outer sheet", 3.30f, 3.08f, -0.075f, 0.52f, new Vector3(pb.center.x, 0f, gz - 0.32f), 180f, new Vector2(0f, -0.92f));
            SpawnFlowingWaterfall(g, "Main waterfall inner core", 2.90f, 3.04f, -0.075f, 0.38f, new Vector3(pb.center.x, 0f, gz - 0.24f), 180f, new Vector2(0.02f, -1.18f));
            SpawnFlowingWaterfall(g, "East cascade sheet", 0.92f, 2.10f, -0.075f, 0.32f, new Vector3(pb.max.x - 0.60f, 0f, gz - 0.14f), 196f, new Vector2(0f, -1.05f));
            SpawnFlowingWaterfall(g, "West grotto rock trickle", 0.42f, 1.52f, -0.075f, 0.20f, new Vector3(pb.min.x + 0.45f, 0f, gz - 0.35f), 165f, new Vector2(0f, -0.82f));

            // Plunge splash foam discs sitting cleanly on waterline y = -0.056.
            var foamDisc = BuildEllipticalDiscMesh(1f, 1f);
            SpawnSplashApron(g, "Main waterfall splash foam", foamDisc, new Vector3(pb.center.x, -0.056f, gz - 0.82f), new Vector3(2.15f, 1f, 0.72f), 0f);
            SpawnSplashApron(g, "East cascade splash foam", foamDisc, new Vector3(pb.max.x - 0.68f, -0.056f, gz - 0.45f), new Vector3(0.75f, 1f, 0.45f), 16f);
            SpawnSplashApron(g, "West trickle splash foam", foamDisc, new Vector3(pb.min.x + 0.52f, -0.056f, gz - 0.54f), new Vector3(0.45f, 1f, 0.32f), -15f);

            // 3. Dramatic Interior Cave Sconces, Plunge Pool Light, Rock-Wash Uplights & Flanking Fire Cauldrons.
            var sconceMesh = BuildBronzeWallSconceMesh();
            foreach (float sx in new[] { pb.min.x + 0.68f, pb.max.x - 0.68f })
            {
                bool left = sx < pb.center.x;
                var sp = new Vector3(sx, 1.55f, pb.max.z - 1.5f);
                SpawnMesh(g, "Cave bronze lantern sconce", sconceMesh, new[] { Mats["Bronze"], Mats["GlowWarm"] }, sp, left ? 90f : -90f, shadows: false);
                AddPointLight(g, "Cave sconce light", sp + (left ? Vector3.right : Vector3.left) * 0.25f, WarmAmber, 3.6f, 6.2f);
            }
            var caveMainGlow = grotto.Find("Grotto cave amber glow")?.GetComponent<Light>();
            if (caveMainGlow)
            {
                caveMainGlow.transform.position = new Vector3(pb.center.x, 1.65f, pb.max.z - 1.2f);
                caveMainGlow.color = new Color(1f, 0.66f, 0.32f);
                caveMainGlow.intensity = 7.2f;
                caveMainGlow.range = 8.8f;
            }
            var wfBack = grotto.Find("Waterfall backlight")?.GetComponent<Light>();
            if (wfBack)
            {
                wfBack.transform.position = new Vector3(pb.center.x, -0.35f, gz - 0.45f);
                wfBack.color = PlungeCyan;
                wfBack.intensity = 4.6f;
                wfBack.range = 6.5f;
            }
            var faceWash = grotto.Find("Grotto face wash")?.GetComponent<Light>();
            if (faceWash)
            {
                faceWash.intensity = 2.8f;
                faceWash.range = 12f;
                faceWash.color = new Color(1f, 0.85f, 0.68f);
            }

            // Dedicated warm landscape uplights gently grazing the sculpted grotto cliff face & shoulders without hotspots.
            var uplightMesh = BuildRoundUplightMesh();
            foreach (var (upPos, aimTarget) in new[]
            {
                (new Vector3(pb.min.x - 1.55f, 0.03f, gz - 2.35f), new Vector3(pb.min.x - 0.6f, 3.6f, gz + 0.8f)),
                (new Vector3(pb.max.x + 1.55f, 0.03f, gz - 2.35f), new Vector3(pb.max.x + 0.6f, 3.6f, gz + 0.8f)),
                (new Vector3(pb.center.x, 0.03f, pb.max.z + 1.15f), new Vector3(pb.center.x, 4.6f, gz + 1.5f)),
            })
            {
                // Deck-level rock-wash lights (avoid putting one inside water!).
                if (upPos.z < pb.max.z)
                {
                    SpawnMesh(g, "Grotto cliff uplight fixture", uplightMesh, new[] { Mats["Iron"], Mats["GlowWarm"] }, upPos, 0f, shadows: false);
                    AddSpotLight(g, "Grotto cliff warm wash", upPos + Vector3.up * 0.14f, (aimTarget - upPos).normalized,
                        WarmAmber, 1.85f, 9.5f, 72f);
                }
            }

            // Two carved dark basalt & copper tiki fire cauldrons flanking the grotto approach south of the palm planters.
            var cauldronPlinthMesh = BuildBasaltTorchPlinthMesh();
            var copperBowlMesh = BuildHammeredBowlMesh(0.42f);
            var lavaPileMesh = BuildLavaBedMesh(0.32f, 18, 41);
            var torchFlameMesh = BuildLayeredFlameClusterMesh(0.34f, 0.56f, 7, 91);
            foreach (float cx in new[] { pb.min.x - 1.35f, pb.max.x + 1.55f })
            {
                var cp = new Vector3(cx, 0.022f, gz - 3.60f);
                SpawnMesh(g, "Grotto basalt fire pedestal", cauldronPlinthMesh, Mats["WetSlate"], cp, 0f, shadows: true);
                SpawnMesh(g, "Grotto copper fire cauldron", copperBowlMesh, Mats["Copper"], cp + Vector3.up * 1.18f, 0f, shadows: true);
                SpawnMesh(g, "Grotto cauldron lava embers", lavaPileMesh, new[] { Mats["LavaStone"], Mats["EmberGlow"] }, cp + Vector3.up * 1.24f, 0f, shadows: false);
                var fg = SpawnMesh(g, "Grotto cauldron flames", torchFlameMesh, Mats["SoftFlame"], cp + Vector3.up * 1.30f, 0f, shadows: false);
                fg.isStatic = false;
                var l = AddPointLight(g, "Grotto fire cauldron light", cp + Vector3.up * 1.75f, new Color(1f, 0.58f, 0.22f), 3.2f, 7.2f);
                var flick = fg.AddComponent<EstateAmbientMotion>();
                flick.kind = EstateAmbientMotion.Kind.FireFlicker;
                flick.flicker = 0.24f;
                flick.lights = new[] { l };
                AddBoxHull(g, "Grotto fire cauldron collision", cp + Vector3.up * 0.7f, new Vector3(0.68f, 1.4f, 0.68f));
            }

            // 4. Photoreal PolyHaven Mossy Boulders around the grotto shoulders + hanging Ivy vines + rich clustered ferns & palms.
            int mossPlaced = PlaceMossyGrottoBoulders(g, pb, gz);
            int vegPlaced = PlaceLushGrottoPlanting(g, ext, pb, gz);

            log.AppendLine($"Grotto: cavern wet-slate shelf built, 4 waterfalls + splash foam, 2 cave sconces, 2 fire cauldrons, {mossPlaced} mossy boulders, {vegPlaced} ferns/vines/palms.");
        }

        static int PlaceMossyGrottoBoulders(Transform g, Bounds pb, float gz)
        {
            var glb = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/AfterParty/FlintProps/rock_moss_set_01.glb");
            if (!glb) return 0;
            var variants = glb.GetComponentsInChildren<MeshFilter>(true)
                .Where(f => f.sharedMesh && f.GetComponent<MeshRenderer>() != null)
                .ToArray();
            if (variants.Length == 0) return 0;

            var spots = new (Vector3 pos, float yaw, float scale)[]
            {
                // West shoulder boulders beside jump rock & planter (cleanly outside pool coping x <= pb.min.x - 1.15).
                (new Vector3(pb.min.x - 1.25f, 0.02f, gz - 0.95f), 25f, 0.78f),
                (new Vector3(pb.min.x - 2.05f, 0.02f, gz - 0.15f), 118f, 0.92f),
                (new Vector3(pb.min.x - 2.65f, 0.02f, gz + 1.05f), 205f, 0.85f),
                // East shoulder boulders below cascade shelf (clear of coping edge).
                (new Vector3(pb.max.x + 1.25f, 0.02f, gz - 0.65f), 64f, 0.76f),
                (new Vector3(pb.max.x + 2.05f, 0.02f, gz + 0.65f), 148f, 0.95f),
                (new Vector3(pb.max.x + 1.55f, 0.02f, gz - 2.15f), 290f, 0.54f),
                // Rear natural scree boulders anchoring grotto back rock slope into garden ground.
                (new Vector3(pb.center.x - 2.4f, 0.02f, pb.max.z + 2.55f), 135f, 0.92f),
                (new Vector3(pb.center.x + 0.2f, 0.02f, pb.max.z + 2.65f), 312f, 1.05f),
                (new Vector3(pb.center.x + 2.5f, 0.02f, pb.max.z + 2.55f), 48f, 0.94f),
                // Upper grotto crown accent rocks framing palms.
                (new Vector3(pb.min.x + 0.45f, 4.15f, gz + 2.2f), 42f, 0.68f),
                (new Vector3(pb.max.x - 0.35f, 3.85f, gz + 2.1f), 175f, 0.66f),
            };

            var mossMat = Mats["MossStone"] ?? Mats["Rock"];
            int placed = 0;
            for (int i = 0; i < spots.Length; i++)
            {
                var v = variants[i % variants.Length];
                var (pos, yaw, sc) = spots[i];
                var go = new GameObject($"Grotto mossy boulder {i + 1}");
                go.transform.SetParent(g, false);
                go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
                go.transform.localScale = Vector3.one * sc;
                go.AddComponent<MeshFilter>().sharedMesh = v.sharedMesh;
                var mr = go.AddComponent<MeshRenderer>();
                // Override raw .glb shaders with verified URP Lit mossy stone material so zero magenta placeholders appear.
                mr.sharedMaterials = Enumerable.Repeat(mossMat, Mathf.Max(1, v.sharedMesh.subMeshCount)).ToArray();
                mr.shadowCastingMode = ShadowCastingMode.On;
                go.isStatic = true;
                // Sink gently by bottom bound so boulders sit firmly anchored.
                Physics.SyncTransforms();
                go.transform.position -= new Vector3(0f, mr.bounds.min.y - pos.y + 0.08f, 0f);
                placed++;
            }
            return placed;
        }

        static int PlaceLushGrottoPlanting(Transform g, Transform ext, Bounds pb, float gz)
        {
            // Reuse instantiated vegetation templates already carrying crisp URP foliage materials inside the live scene.
            var fernTemplate = ext.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name.Contains("Estate Plant Fern"));
            var dwarfPalmTemplate = ext.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name.Contains("Estate Plant Palm"));
            var tallPalmTemplate = ext.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name.Contains("Estate PalmTree"));

            int count = 0;
            void ClonePlant(Transform tmpl, string label, Vector3 pos, float yaw, float scaleMul)
            {
                if (!tmpl) return;
                var c = Object.Instantiate(tmpl.gameObject, g);
                c.name = label;
                c.SetActive(true);
                c.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
                c.transform.localScale = tmpl.localScale * scaleMul;
                foreach (var child in c.GetComponentsInChildren<Transform>(true)) child.gameObject.SetActive(true);
                count++;
            }

            // Lush fern clusters along the upper cavern bench shelf, grotto cliff pockets & brow.
            foreach (var (pos, yaw, sc) in new[]
            {
                (new Vector3(pb.center.x - 2.3f, 0.63f, pb.max.z + 1.38f), 25f, 1.05f),
                (new Vector3(pb.center.x + 2.3f, 0.63f, pb.max.z + 1.38f), 160f, 1.05f),
                (new Vector3(pb.center.x + 0.1f, 0.63f, pb.max.z + 1.52f), 90f, 0.90f),
                (new Vector3(pb.min.x - 1.1f, 1.65f, gz + 0.2f), 45f, 1.15f),
                (new Vector3(pb.max.x + 0.8f, 2.35f, gz - 0.1f), 210f, 1.10f),
                (new Vector3(pb.min.x - 0.85f, 0.72f, gz - 0.75f), 320f, 0.95f),
                (new Vector3(pb.max.x + 0.85f, 0.72f, gz - 0.55f), 195f, 0.92f),
                (new Vector3(pb.center.x - 2.1f, 3.85f, gz - 0.6f), 115f, 1.25f),
                (new Vector3(pb.center.x + 1.9f, 4.10f, gz - 0.4f), 290f, 1.20f),
            })
                ClonePlant(fernTemplate, "Grotto lush fern", pos, yaw, sc);

            // Dwarf tropical palms framing upper terraces.
            foreach (var (pos, yaw, sc) in new[]
            {
                (new Vector3(pb.center.x - 1.2f, 4.65f, gz + 1.2f), 35f, 0.95f),
                (new Vector3(pb.center.x + 1.4f, 4.95f, gz + 1.5f), 185f, 1.02f),
                (new Vector3(pb.min.x - 2.1f, 3.35f, gz + 0.9f), 120f, 0.85f),
                (new Vector3(pb.max.x + 1.7f, 3.25f, gz + 1.1f), 260f, 0.88f),
            })
                ClonePlant(dwarfPalmTemplate, "Grotto terrace palm", pos, yaw, sc);

            // Additional varied tall palm silhouettes around grotto rear flanks (safely clear of estate wall & deck paths).
            if (tallPalmTemplate)
            {
                ClonePlant(tallPalmTemplate, "Grotto flanking palm west", new Vector3(pb.min.x - 3.0f, 0.02f, gz + 2.5f), 148f, 0.88f);
                ClonePlant(tallPalmTemplate, "Grotto flanking palm east", new Vector3(pb.max.x + 2.2f, 0.02f, gz + 2.8f), 224f, 0.82f);
            }

            return count;
        }

        // ------------------------------------------------------------------ Spillover Spa Overhaul
        static void UpgradeSpilloverSpa(Transform root, Transform pool, StringBuilder log)
        {
            var spaLight = pool.GetComponentsInChildren<Light>(true).FirstOrDefault(l => l.name == "Spa underwater light");
            Vector3 spaC = spaLight ? new Vector3(spaLight.transform.position.x, 0f, spaLight.transform.position.z) : new Vector3(57.6f, 0f, 111.95f);
            var g = Group(root, "03 Spillover Spa Steps, Hydro-Jets & Rail");

            // 1. Two-tier curved travertine & teak spa entry step on the south (-Z) arc facing the fire lounge.
            var stepStone = BuildCurvedArcStepMesh(1.94f, 2.52f, 0.022f, 0.24f, 232f, 308f, 18);
            var stepTread = BuildCurvedArcStepMesh(1.94f, 2.56f, 0.24f, 0.28f, 232f, 308f, 18);
            SpawnMesh(g, "Spa entry step riser", stepStone, Mats["Travertine"], spaC, 0f, shadows: true);
            SpawnMesh(g, "Spa entry step teak tread", stepTread, Mats["Teak"], spaC, 0f, shadows: true);
            AddBoxHull(g, "Spa step collision", spaC + new Vector3(0f, 0.14f, -2.22f), new Vector3(2.2f, 0.28f, 0.62f));

            // 2. Curved stainless spa grab handrail mounted cleanly on the east-south rim margin.
            SpawnMesh(g, "Spa stainless grab handrail", BuildSpaGrabRailMesh(), Mats["Chrome"],
                spaC + new Vector3(1.15f, 0.28f, -1.78f), -32f, shadows: true);

            // 3. Four bronze hydro-jet rings & soft sparkling bubble ring along the spa water edge.
            var jetMesh = BuildCylMesh(0.045f, 0.025f, 12);
            foreach (float ang in new[] { 35f, 145f, 215f, 325f })
            {
                float rad = ang * Mathf.Deg2Rad;
                var dir = new Vector3(Mathf.Cos(rad), 0f, Mathf.Sin(rad));
                SpawnMesh(g, "Spa brass hydro-jet", jetMesh, Mats["Bronze"],
                    spaC + dir * 1.51f + Vector3.up * 0.22f, 90f - ang, shadows: false);
            }

            var ringMesh = BuildAnnularFoamRingMesh(1.22f, 1.52f, 32);
            var frothGo = SpawnMesh(g, "Spa effervescent bubble ring", ringMesh, Mats["SplashFoam"],
                spaC + Vector3.up * 0.426f, 0f, shadows: false);
            frothGo.isStatic = false;
            var am = frothGo.AddComponent<EstateAmbientMotion>();
            am.kind = EstateAmbientMotion.Kind.WaterFlow;
            am.flow = new Vector2(0.18f, 0.12f);

            // 4. Warm hurricane lantern + rolled towel teak stool beside the spa steps.
            var stoolPos = spaC + new Vector3(-2.35f, 0.022f, -1.35f);
            SpawnTeakSideTableWithProps(g, stoolPos, 18f, includeTowel: true, includeLantern: true, includeCocktail: false);

            // Soften central single dot glare in spa light + add warm/cyan perimeter bounce.
            if (spaLight)
            {
                spaLight.intensity = 1.9f;
                spaLight.range = 4.6f;
                spaLight.color = PoolAqua;
            }
            AddPointLight(g, "Spa warm rim lantern glow", stoolPos + Vector3.up * 0.72f, WarmAmber, 1.3f, 4.2f);
            log.AppendLine($"Spa: stepped teak/travertine entry, grab rail, 4 jets, froth ring, towel stool at {spaC:F2}.");
        }

        // ------------------------------------------------------------------ Fire Lounge & Pergola Overhaul
        static void UpgradeFireLounge(Transform root, Transform pool, StringBuilder log)
        {
            var fireTable = pool.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Linear fire table");
            Vector3 ft = fireTable ? fireTable.position : new Vector3(57.6f, 0.022f, 105.6f);
            var pergolaT = pool.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Black steel pergola with oak slats");
            Vector3 fl = pergolaT ? pergolaT.position : new Vector3(ft.x, 0.022f, ft.z - 0.2f);

            var g = Group(root, "04 Fire Lounge Rug, Lava Stones, Side Tables & Festoon Lights");

            // Hide harsh flat spiky flame strips & replace with soft layered ember-bed fire.
            var oldFlames = pool.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Fire flames");
            if (oldFlames) oldFlames.gameObject.SetActive(false);

            // 1. Woven outdoor resort patio area rug flush under the lounge group (mapped 0..1 UVs so pattern + border frame cleanly).
            var rugMesh = SaveMesh("FireLoungeRugMesh", () => BuildUnitUvBoxMesh(6.6f, 0.014f, 5.2f));
            SpawnMesh(g, "Fire lounge woven outdoor rug", rugMesh, Mats["Rug"], fl + new Vector3(0f, 0.008f, -0.15f), 0f, shadows: false);

            // 2. Tumbled volcanic lava stones & soft layered multi-toned ribbon flames along the fire table burner tray.
            var lavaMesh = BuildLinearLavaStoneBedMesh(1.92f, 0.36f, 42);
            SpawnMesh(g, "Fire table volcanic lava stones", lavaMesh, new[] { Mats["LavaStone"], Mats["EmberGlow"] }, ft + Vector3.up * 0.39f, 0f, shadows: false);

            var ribbonFlameMesh = BuildLinearSoftFlameRibbonMesh(1.82f);
            var flameGo = SpawnMesh(g, "Fire table layered flames", ribbonFlameMesh, Mats["SoftFlame"], ft + Vector3.up * 0.41f, 0f, shadows: false);
            flameGo.isStatic = false;
            var fireLight = pool.GetComponentsInChildren<Light>(true).FirstOrDefault(l => l.name == "Fire table glow");
            if (fireLight) { fireLight.color = new Color(1f, 0.56f, 0.20f); fireLight.intensity = 2.8f; fireLight.range = 7.2f; }
            var flick = flameGo.AddComponent<EstateAmbientMotion>();
            flick.kind = EstateAmbientMotion.Kind.FireFlicker;
            flick.flicker = 0.22f;
            if (fireLight) flick.lights = new[] { fireLight };

            // 3. Two teak & travertine cocktail side tables flanking the south sofa with lanterns & drinks.
            foreach (float sx in new[] { -2.25f, 2.25f })
                SpawnTeakSideTableWithProps(g, fl + new Vector3(sx, 0f, -1.75f), sx < 0 ? 15f : -22f,
                    includeTowel: false, includeLantern: true, includeCocktail: true);

            // Low travertine drinks tray right on the fire table stone ledge corner.
            SpawnDrinkTrayProps(g, ft + new Vector3(0.75f, 0.382f, -0.22f), 14f, includeIceBucket: true);

            // 4. Warm Edison festoon string lights draped cleanly under the pergola rafters (y = 2.66).
            SpawnPergolaFestoonLights(g, fl, 8.8f, 5.8f, 2.66f);

            log.AppendLine($"Fire lounge: rug, volcanic stones, soft flames, 2 side tables, drink tray & pergola festoon lights at {fl:F2}.");
        }

        // ------------------------------------------------------------------ Loungers, Valet, Fire Bowls
        static void UpgradeLoungersFireBowlsAndValet(Transform root, Transform pool, Transform extras, Bounds pb, StringBuilder log)
        {
            var g = Group(root, "05 Lounger Side Tables, Towel Valet & Lava Fire Bowls");

            // 1. Place teak side tables between each pair of pool loungers (leaving walking aisles completely clear).
            var chaises = pool.GetComponentsInChildren<Transform>(true)
                .Where(t => t.name == "Teak chaise longue")
                .OrderBy(t => t.position.x).ThenBy(t => t.position.z)
                .ToArray();
            var westZ = chaises.Where(c => c.position.x < pb.center.x).Select(c => c.position.z).OrderBy(z => z).ToArray();
            var eastZ = chaises.Where(c => c.position.x > pb.center.x).Select(c => c.position.z).OrderBy(z => z).ToArray();

            int tables = 0;
            void PairTables(float[] zs, float x, float yaw)
            {
                for (int i = 0; i + 1 < zs.Length; i += 2)
                {
                    float mz = (zs[i] + zs[i + 1]) * 0.5f;
                    SpawnTeakSideTableWithProps(g, new Vector3(x, 0.022f, mz), yaw, includeTowel: true, includeLantern: i == 0, includeCocktail: true);
                    tables++;
                }
            }
            if (westZ.Length >= 2) PairTables(westZ, chaises.First(c => c.position.x < pb.center.x).position.x - 0.15f, 12f);
            if (eastZ.Length >= 2) PairTables(eastZ, chaises.First(c => c.position.x > pb.center.x).position.x + 0.15f, -15f);

            // 2. Southwest poolside Teak Towel Valet & Bronze Outdoor Shower Tower (cleanly off the west walk & clear of loungers).
            var valetPos = new Vector3(pb.min.x - 3.05f, 0.022f, pb.min.z - 0.95f);
            SpawnTowelValetAndShower(g, valetPos, 90f);

            // 3. Upgrade Copper Fire Bowls (replace bright flat orange inner flames & cover glowing orange dish with volcanic lava rocks).
            if (extras)
            {
                foreach (Transform t in extras.GetComponentsInChildren<Transform>(true))
                {
                    if (t.name == "Fire bowl flames")
                    {
                        var bp = t.position;
                        t.gameObject.SetActive(false);
                        var l = extras.GetComponentsInChildren<Light>(true)
                            .Where(x => x.name == "Fire bowl glow" && Vector3.Distance(x.transform.position, bp) < 2.2f)
                            .FirstOrDefault();
                        var lava = BuildLavaBedMesh(0.40f, 22, 17);
                        SpawnMesh(g, "Fire bowl lava rocks", lava, new[] { Mats["LavaStone"], Mats["EmberGlow"] }, bp + Vector3.up * 0.22f, 0f, shadows: false);
                        var soft = BuildLayeredFlameClusterMesh(0.28f, 0.44f, 6, 33);
                        var sfGo = SpawnMesh(g, "Fire bowl sculpted flames", soft, Mats["SoftFlame"], bp + Vector3.up * 0.26f, 0f, shadows: false);
                        sfGo.isStatic = false;
                        var flick = sfGo.AddComponent<EstateAmbientMotion>();
                        flick.kind = EstateAmbientMotion.Kind.FireFlicker;
                        flick.flicker = 0.22f;
                        if (l) { l.intensity = 2.0f; l.range = 6.0f; flick.lights = new[] { l }; }
                    }
                    else if (t.name == "Fire bowl glass bed" && t.TryGetComponent<MeshRenderer>(out var gmr))
                    {
                        gmr.sharedMaterial = Mats["LavaStone"];
                    }
                }
            }

            log.AppendLine($"Deck & Bowls: {tables} chaise side tables with towels/drinks, towel valet & outdoor shower, volcanic embers in fire bowls.");
        }

        // ------------------------------------------------------------------ Outdoor Bar & Grill Overhaul
        static void UpgradeOutdoorBar(Transform root, Transform extras, StringBuilder log)
        {
            if (!extras) { log.AppendLine("Outdoor bar skipped: Resort extras group missing."); return; }
            var island = extras.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Outdoor bar and grill island");
            if (!island) { log.AppendLine("Outdoor bar skipped: Bar island not found."); return; }

            var barPos = island.position; // World coords (~43.6, 0, 108)
            var g = Group(root, "06 Outdoor Bar Patio Pad, Back-Bar Shelf, Bottles & Cushioned Stools");

            // 1. Stone patio pad directly under the outdoor bar & pergola + stepping stone path connecting east onto the garden walk!
            var padRim = SaveMesh("BarPatioBorderMesh", () =>
            {
                var b = new MeshBuild();
                AddRoundedBevelBox(b, new Vector3(4.9f, 0.036f, 6.2f), Vector3.zero, 0.015f, new UvRule(1.6f, 1, 0));
                return b.ToMesh();
            });
            var padDeck = SaveMesh("BarPatioTravertineMesh", () =>
            {
                var b = new MeshBuild();
                AddRoundedBevelBox(b, new Vector3(4.5f, 0.044f, 5.8f), Vector3.zero, 0.010f, new UvRule(3.6f, 1, 0));
                return b.ToMesh();
            });
            SpawnMesh(g, "Outdoor bar limestone border", padRim, Mats["Limestone"], new Vector3(barPos.x + 0.25f, 0.004f, barPos.z), 0f, shadows: false);
            SpawnMesh(g, "Outdoor bar travertine patio", padDeck, Mats["Travertine"], new Vector3(barPos.x + 0.25f, 0.010f, barPos.z), 0f, shadows: false);

            // Stepping pavers bridging cleanly east onto the Limestone garden walk (raised 10mm above ground walk to avoid any z-fighting).
            var stepStoneMesh = SaveMesh("BarSteppingStone", () =>
            {
                var b = new MeshBuild();
                AddRoundedBevelBox(b, new Vector3(0.75f, 0.038f, 1.35f), Vector3.zero, 0.014f, new UvRule(1.4f, 1, 0));
                return b.ToMesh();
            });
            foreach (float sx in new[] { 2.95f, 3.85f })
                SpawnMesh(g, "Bar walkway stepping paver", stepStoneMesh, Mats["Travertine"], new Vector3(barPos.x + sx, 0.012f, barPos.z), 0f, shadows: false);

            // 2. Upholster the 4 bare iron barstools with teak frames & tailored ivory cushions, and add glowing under-bar LED kick lighting.
            var cushionMesh = BuildBarStoolCushionMesh();
            foreach (var stool in extras.GetComponentsInChildren<Transform>(true).Where(t => t.name == "Bar stool" && Vector3.Distance(t.position, barPos) < 4f))
                SpawnMesh(g, "Bar stool ivory cushion", cushionMesh, new[] { Mats["Teak"], Mats["Cushion"] }, stool.position + Vector3.up * 0.74f, 0f, shadows: true);

            var underBarLed = SaveMesh("BarUnderCounterLed", () =>
            {
                var b = new MeshBuild();
                AddRoundedBevelBox(b, new Vector3(0.03f, 0.025f, 3.45f), Vector3.zero, 0.005f, new UvRule(1, 1, 0));
                return b.ToMesh();
            });
            SpawnMesh(g, "Bar counter warm LED strip", underBarLed, Mats["BarLedGlow"], barPos + new Vector3(0.36f, 0.85f, 0f), 0f, shadows: false);
            AddPointLight(g, "Bar counter amber glow", barPos + new Vector3(0.75f, 1.15f, 0f), WarmAmber, 2.2f, 4.8f);

            // 3. Teak & granite back-bar credenza with floating upper bottle shelves along the west side of the bar pergola.
            var backBarPos = barPos + new Vector3(-1.15f, 0.028f, 0f);
            var backBarMesh = BuildBackBarCredenzaMesh();
            SpawnMesh(g, "Outdoor back-bar teak credenza & shelves", backBarMesh, new[] { Mats["Teak"], Mats["Granite"], Mats["Iron"], Mats["BarLedGlow"] },
                backBarPos, 0f, shadows: true);
            AddBoxHull(g, "Back-bar credenza collision", backBarPos + Vector3.up * 0.5f, new Vector3(0.56f, 1.0f, 3.2f));

            // 4. Stock bottles (using AH2_SpiritsBottle mesh!), cocktail shaker, ice well, glasses & hanging bronze cage pendants.
            SpawnBackBarBottlesAndDrinkware(g, backBarPos, barPos);

            var pendantMesh = BuildBronzeCagePendantMesh();
            foreach (float dz in new[] { -0.95f, 0.95f })
            {
                var pp = barPos + new Vector3(0.25f, 2.75f, dz);
                SpawnMesh(g, "Outdoor bar hanging pendant", pendantMesh, new[] { Mats["Iron"], Mats["Bronze"], Mats["EdisonGlow"] }, pp, 0f, shadows: true);
                AddPointLight(g, "Outdoor bar pendant glow", pp + Vector3.down * 0.42f, WarmFestoon, 2.6f, 5.5f);
            }
            // Brighten pergola existing spot washes slightly so the whole bar feels inviting at night.
            foreach (var l in extras.GetComponentsInChildren<Light>(true).Where(x => x.name == "Bar pendant wash"))
            {
                l.intensity = 2.4f;
                l.range = 5.2f;
                l.color = WarmFestoon;
            }

            log.AppendLine($"Outdoor bar: patio stone pad + stepping walk, 4 cushioned stools, under-counter LED, back-bar shelves, bottles, pendants at {barPos:F2}.");
        }

        // ------------------------------------------------------------------ Shared Furniture & Prop Builders
        static void SpawnTeakSideTableWithProps(Transform g, Vector3 pos, float yaw, bool includeTowel, bool includeLantern, bool includeCocktail)
        {
            var tableMesh = BuildTeakSideTableMesh();
            SpawnMesh(g, "Teak & travertine side table", tableMesh, new[] { Mats["Teak"], Mats["Travertine"] }, pos, yaw, shadows: true);
            AddBoxHull(g, "Side table collision", pos + Vector3.up * 0.24f, new Vector3(0.52f, 0.48f, 0.52f), yaw);

            if (includeTowel)
            {
                var towelMesh = BuildFoldedTowelStackMesh();
                SpawnMesh(g, "Folded resort towels", towelMesh, new[] { Mats["TowelIvory"], Mats["TowelNavy"] },
                    pos + Quaternion.Euler(0f, yaw, 0f) * new Vector3(-0.08f, 0.47f, -0.05f), yaw + 12f, shadows: true);
            }
            if (includeLantern)
            {
                var lp = pos + Quaternion.Euler(0f, yaw, 0f) * new Vector3(0.11f, 0.47f, 0.09f);
                SpawnMesh(g, "Tabletop brass hurricane lantern", BuildHurricaneLanternMesh(),
                    new[] { Mats["Bronze"], Mats["GlassClear"], Mats["EdisonGlow"] }, lp, yaw, shadows: false);
                AddPointLight(g, "Table lantern soft glow", lp + Vector3.up * 0.2f, WarmFestoon, 0.75f, 2.6f);
            }
            if (includeCocktail)
            {
                var cp = pos + Quaternion.Euler(0f, yaw, 0f) * new Vector3(0.08f, 0.47f, -0.11f);
                SpawnMesh(g, "Chilled poolside cocktail glass", BuildCocktailGlassMesh(),
                    new[] { Mats["GlassClear"], Mats["DrinkTeal"] }, cp, yaw + 25f, shadows: false);
            }
        }

        static void SpawnDrinkTrayProps(Transform g, Vector3 pos, float yaw, bool includeIceBucket)
        {
            var rot = Quaternion.Euler(0f, yaw, 0f);
            SpawnMesh(g, "Teak service tray", BuildTrayMesh(0.46f, 0.30f), Mats["Teak"], pos, yaw, shadows: false);
            SpawnMesh(g, "Cocktail glass amber", BuildCocktailGlassMesh(), new[] { Mats["GlassClear"], Mats["DrinkAmber"] },
                pos + rot * new Vector3(-0.11f, 0.02f, 0.04f), yaw, shadows: false);
            SpawnMesh(g, "Cocktail glass teal", BuildCocktailGlassMesh(), new[] { Mats["GlassClear"], Mats["DrinkTeal"] },
                pos + rot * new Vector3(-0.02f, 0.02f, -0.06f), yaw + 35f, shadows: false);
            if (includeIceBucket)
            {
                SpawnMesh(g, "Chrome ice bucket", BuildIceBucketMesh(), new[] { Mats["Chrome"], Mats["Bronze"] },
                    pos + rot * new Vector3(0.11f, 0.02f, 0.02f), yaw, shadows: false);
            }
        }

        static void SpawnTowelValetAndShower(Transform g, Vector3 pos, float yaw)
        {
            var rot = Quaternion.Euler(0f, yaw, 0f);
            SpawnMesh(g, "Outdoor shower & towel valet stand", BuildTowelValetMesh(),
                new[] { Mats["Teak"], Mats["Bronze"], Mats["Chrome"], Mats["TowelIvory"], Mats["TowelNavy"] }, pos, yaw, shadows: true);
            AddBoxHull(g, "Towel valet collision", pos + Vector3.up * 0.65f, new Vector3(0.86f, 1.3f, 0.62f), yaw);
            AddPointLight(g, "Towel valet accent wash", pos + rot * new Vector3(0f, 2.0f, 0.45f), WarmAmber, 1.2f, 4.0f);
        }

        static void SpawnPergolaFestoonLights(Transform g, Vector3 center, float w, float d, float y)
        {
            var wireMesh = SaveMesh("PergolaFestoonWires", () =>
            {
                var b = new MeshBuild();
                int strands = 3;
                for (int s = 0; s < strands; s++)
                {
                    float z = -d * 0.36f + d * 0.36f * s;
                    var path = new List<Vector3>();
                    for (int i = 0; i <= 14; i++)
                    {
                        float t = (float)i / 14f;
                        float x = Mathf.Lerp(-w * 0.5f, w * 0.5f, t);
                        float sag = 0.24f * Mathf.Sin(t * Mathf.PI);
                        path.Add(new Vector3(x, y - sag, z));
                    }
                    AddTube(b, path, 0.008f, 5);
                }
                return b.ToMesh();
            });
            SpawnMesh(g, "Pergola festoon wire strands", wireMesh, Mats["Iron"], center, 0f, shadows: false);

            var bulbMesh = BuildSphereBulbMesh(0.032f);
            for (int s = 0; s < 3; s++)
            {
                float z = -d * 0.36f + d * 0.36f * s;
                for (int i = 1; i <= 7; i++)
                {
                    float t = i / 8f;
                    float x = Mathf.Lerp(-w * 0.5f, w * 0.5f, t);
                    float sag = 0.24f * Mathf.Sin(t * Mathf.PI);
                    var bp = center + new Vector3(x, y - sag - 0.045f, z);
                    SpawnMesh(g, "Festoon Edison bulb", bulbMesh, Mats["EdisonGlow"], bp, 0f, shadows: false);
                }
            }
            foreach (float lx in new[] { -2.3f, 2.3f })
                AddPointLight(g, "Pergola festoon warm light", center + new Vector3(lx, y - 0.35f, 0f), WarmFestoon, 2.1f, 6.2f);
        }

        static void SpawnBackBarBottlesAndDrinkware(Transform g, Vector3 backBarPos, Vector3 barPos)
        {
            var spiritMesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/_Project/Art/PropModels/Meshes/AH2_SpiritsBottle.asset");
            var bottleMats = new[] { Mats["DrinkAmber"], Mats["DrinkTeal"], Mats["Chrome"], Mats["Bronze"] };
            for (int shelf = 0; shelf < 2; shelf++)
            {
                float sy = shelf == 0 ? 1.48f : 1.92f;
                for (int k = 0; k < 8; k++)
                {
                    float z = -1.25f + k * 0.35f + (shelf % 2) * 0.06f;
                    var bp = backBarPos + new Vector3(0.04f, sy, z);
                    if (spiritMesh)
                    {
                        var go = new GameObject($"Back-bar spirits bottle {shelf}_{k}");
                        go.transform.SetParent(g, false);
                        go.transform.SetPositionAndRotation(bp, Quaternion.Euler(0f, k * 41f, 0f));
                        go.transform.localScale = Vector3.one * (0.95f + (k % 3) * 0.12f);
                        go.AddComponent<MeshFilter>().sharedMesh = spiritMesh;
                        var mr = go.AddComponent<MeshRenderer>();
                        mr.sharedMaterials = Enumerable.Repeat(bottleMats[(k + shelf) % bottleMats.Length], spiritMesh.subMeshCount).ToArray();
                        go.isStatic = true;
                    }
                    else
                    {
                        SpawnMesh(g, "Back-bar spirits bottle", BuildCylMesh(0.042f, 0.28f, 10),
                            bottleMats[(k + shelf) % bottleMats.Length], bp, 0f, shadows: false);
                    }
                }
            }
            // Bar top cocktail shaker, ice bucket, and drinkware ready to serve.
            SpawnMesh(g, "Bar cocktail shaker", BuildShakerMesh(), Mats["Chrome"], barPos + new Vector3(0.18f, 0.93f, -0.45f), 0f, shadows: false);
            SpawnDrinkTrayProps(g, barPos + new Vector3(0.22f, 0.93f, 0.55f), 8f, includeIceBucket: true);
        }

        // ------------------------------------------------------------------ Helpers: Placement, Flow & Lights
        static GameObject SpawnMesh(Transform parent, string name, Mesh mesh, Material mat, Vector3 pos, float yaw, bool shadows) =>
            SpawnMesh(parent, name, mesh, new[] { mat }, pos, yaw, shadows);

        static GameObject SpawnMesh(Transform parent, string name, Mesh mesh, Material[] mats, Vector3 pos, float yaw, bool shadows)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = mats;
            r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            go.isStatic = true;
            return go;
        }

        static void SpawnFlowingWaterfall(Transform parent, string name, float width, float top, float bottom, float bow, Vector3 pos, float yaw, Vector2 flow)
        {
            var mesh = SaveMesh($"FallCurved_{width:F2}_{top:F2}_{bow:F2}", () =>
            {
                var b = new MeshBuild();
                const int nx = 14, ny = 14;
                for (int j = 0; j <= ny; j++)
                {
                    float t = (float)j / ny;
                    // Smooth outward arc near lip then plunging vertically into pool surface.
                    float z = bow * Mathf.Sin(t * Mathf.PI * 0.5f) * 0.85f + 0.025f * Mathf.Sin(t * 7f);
                    float y = Mathf.Lerp(top, bottom, t);
                    for (int i = 0; i <= nx; i++)
                    {
                        float u = (float)i / nx;
                        float x = -width * 0.5f + width * u + 0.02f * Mathf.Sin(t * 6f + i * 1.4f);
                        b.Add(new Vector3(x, y, z + 0.015f * Mathf.Cos(u * Mathf.PI * 3f)), new Vector3(0f, 0.25f, 1f).normalized,
                            new Vector2(u, t * (top - bottom) / 2.0f));
                    }
                }
                for (int j = 0; j < ny; j++)
                    for (int i = 0; i < nx; i++)
                    {
                        int a = j * (nx + 1) + i;
                        b.Quad(a, a + 1, a + nx + 2, a + nx + 1);
                    }
                var m = b.ToMesh();
                m.RecalculateNormals();
                return m;
            });
            var go = SpawnMesh(parent, name, mesh, Mats["Falls"], pos, yaw, shadows: false);
            go.isStatic = false;
            var am = go.AddComponent<EstateAmbientMotion>();
            am.kind = EstateAmbientMotion.Kind.WaterFlow;
            am.flow = flow;
        }

        static void SpawnSplashApron(Transform parent, string name, Mesh unitDisc, Vector3 pos, Vector3 scale, float yaw)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = unitDisc;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = Mats["SplashFoam"];
            r.shadowCastingMode = ShadowCastingMode.Off;
            go.isStatic = false;
            var am = go.AddComponent<EstateAmbientMotion>();
            am.kind = EstateAmbientMotion.Kind.WaterFlow;
            am.flow = new Vector2(0.08f, -0.18f);
        }

        static void AddBoxHull(Transform parent, string name, Vector3 center, Vector3 size, float yaw = 0f)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(center, Quaternion.Euler(0f, yaw, 0f));
            go.AddComponent<BoxCollider>().size = size;
            go.isStatic = true;
        }

        static Light AddPointLight(Transform parent, string name, Vector3 pos, Color color, float intensity, float range)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = color;
            l.intensity = intensity;
            l.range = range;
            l.shadows = LightShadows.None;
            return l;
        }

        static Light AddSpotLight(Transform parent, string name, Vector3 pos, Vector3 dir, Color color, float intensity, float range, float angle)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(dir.normalized));
            var l = go.AddComponent<Light>();
            l.type = LightType.Spot;
            l.color = color;
            l.intensity = intensity;
            l.range = range;
            l.spotAngle = angle;
            l.innerSpotAngle = angle * 0.55f;
            l.shadows = LightShadows.None;
            return l;
        }

        static Transform Group(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        // ------------------------------------------------------------------ Procedural Geometry Primitives
        static Mesh SaveMesh(string key, Func<Mesh> builder)
        {
            if (Meshes.TryGetValue(key, out var found) && found) return found;
            string path = $"{OutDir}/{key}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing)
            {
                var fresh = builder();
                existing.Clear();
                EditorUtility.CopySerialized(fresh, existing);
                Object.DestroyImmediate(fresh);
                existing.name = key;
                AssetDatabase.ImportAsset(path);
                return Meshes[key] = existing;
            }
            var m = builder();
            m.name = key;
            AssetDatabase.CreateAsset(m, path);
            return Meshes[key] = m;
        }

        sealed class MeshBuild
        {
            public readonly List<Vector3> v = new List<Vector3>();
            public readonly List<Vector3> n = new List<Vector3>();
            public readonly List<Vector2> uv = new List<Vector2>();
            public readonly List<int> t = new List<int>();
            public int Add(Vector3 pos, Vector3 norm, Vector2 u) { v.Add(pos); n.Add(norm.normalized); uv.Add(u); return v.Count - 1; }
            public void Tri(int a, int b, int c) { t.Add(a); t.Add(b); t.Add(c); }
            public void Quad(int a, int b, int c, int d) { Tri(a, b, c); Tri(a, c, d); }
            public void TriFacing(int a, int b, int c, Vector3 hint)
            {
                if (Vector3.Dot(Vector3.Cross(v[b] - v[a], v[c] - v[a]), hint) >= 0f) Tri(a, b, c);
                else Tri(a, c, b);
            }
            public void QuadFacing(int a, int b, int c, int d, Vector3 hint)
            {
                if (Vector3.Dot(Vector3.Cross(v[b] - v[a], v[c] - v[a]), hint) >= 0f) Quad(a, b, c, d);
                else Quad(a, d, c, b);
            }
            public Mesh ToMesh()
            {
                var m = new Mesh { indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(t, 0);
                m.RecalculateBounds();
                if (m.GetIndexCount(0) > 0) m.RecalculateTangents();
                return m;
            }
        }

        struct UvRule { public float span, aspect; public int grain; public UvRule(float s, float a, int g) { span = s; aspect = a; grain = g; } }

        static Mesh CombineSubmeshes(params MeshBuild[] parts)
        {
            var m = new Mesh();
            var vs = new List<Vector3>(); var ns = new List<Vector3>(); var uvs = new List<Vector2>();
            foreach (var p in parts) { vs.AddRange(p.v); ns.AddRange(p.n); uvs.AddRange(p.uv); }
            if (vs.Count > 65000) m.indexFormat = IndexFormat.UInt32;
            m.SetVertices(vs); m.SetNormals(ns); m.SetUVs(0, uvs);
            m.subMeshCount = parts.Length;
            int offset = 0;
            for (int i = 0; i < parts.Length; i++)
            {
                m.SetTriangles(parts[i].t.Select(x => x + offset).ToList(), i);
                offset += parts[i].v.Count;
            }
            m.RecalculateBounds();
            if (vs.Count > 0) m.RecalculateTangents();
            return m;
        }

        static void AddRoundedBevelBox(MeshBuild b, Vector3 size, Vector3 center, float bevel, UvRule rule, Quaternion? rot = null)
        {
            var q = rot ?? Quaternion.identity;
            float hx = size.x * 0.5f, hy = size.y * 0.5f, hz = size.z * 0.5f;
            float bv = Mathf.Clamp(bevel, 0f, Mathf.Min(hx, Mathf.Min(hy, hz)) * 0.35f);
            float ix = hx - bv, iy = hy - bv, iz = hz - bv;
            var dirs = new[] { Vector3.up, Vector3.down, Vector3.forward, Vector3.back, Vector3.right, Vector3.left };
            foreach (var n0 in dirs)
            {
                Vector3 up = Mathf.Abs(n0.y) > 0.9f ? Vector3.forward : Vector3.up;
                Vector3 right = Vector3.Cross(up, n0).normalized;
                up = Vector3.Cross(n0, right).normalized;
                float ex = Mathf.Abs(Vector3.Dot(right, new Vector3(ix, iy, iz)));
                float ey = Mathf.Abs(Vector3.Dot(up, new Vector3(ix, iy, iz)));
                float ez = Mathf.Abs(Vector3.Dot(n0, new Vector3(hx, hy, hz)));
                Vector3 wn = q * n0;
                int s = b.v.Count;
                for (int sy = -1; sy <= 1; sy += 2)
                    for (int sx = -1; sx <= 1; sx += 2)
                    {
                        Vector3 lp = n0 * ez + right * (sx * ex) + up * (sy * ey);
                        b.Add(center + q * lp, wn, new Vector2(sx * ex / rule.span, sy * ey * rule.aspect / rule.span));
                    }
                b.QuadFacing(s, s + 1, s + 3, s + 2, wn);
            }
        }

        static Mesh BuildUnitUvBoxMesh(float w, float h, float d)
        {
            var b = new MeshBuild();
            float hx = w * 0.5f, hy = h * 0.5f, hz = d * 0.5f;
            void Face(Vector3 n, Vector3 uAxis, Vector3 vAxis, float ex, float ey, float ez, bool unitUv)
            {
                int s = b.v.Count;
                for (int sy = 0; sy < 2; sy++)
                    for (int sx = 0; sx < 2; sx++)
                    {
                        float ox = (sx * 2f - 1f) * ex, oy = (sy * 2f - 1f) * ey;
                        Vector2 uv = unitUv ? new Vector2(sx, sy) : new Vector2(0.02f, 0.02f);
                        b.Add(n * ez + uAxis * ox + vAxis * oy, n, uv);
                    }
                b.QuadFacing(s, s + 1, s + 3, s + 2, n);
            }
            Face(Vector3.up, Vector3.right, Vector3.forward, hx, hz, hy, true);
            Face(Vector3.down, Vector3.right, Vector3.back, hx, hz, hy, false);
            Face(Vector3.forward, Vector3.right, Vector3.up, hx, hy, hz, false);
            Face(Vector3.back, Vector3.left, Vector3.up, hx, hy, hz, false);
            Face(Vector3.right, Vector3.back, Vector3.up, hz, hy, hx, false);
            Face(Vector3.left, Vector3.forward, Vector3.up, hz, hy, hx, false);
            return b.ToMesh();
        }

        static void AddTube(MeshBuild b, List<Vector3> path, float radius, int sides)
        {
            if (path.Count < 2) return;
            var rings = new List<int>();
            Vector3 prevRight = Vector3.right;
            for (int i = 0; i < path.Count; i++)
            {
                Vector3 tan = i == 0 ? (path[1] - path[0]).normalized :
                              i == path.Count - 1 ? (path[i] - path[i - 1]).normalized :
                              (path[i + 1] - path[i - 1]).normalized;
                Vector3 up = Mathf.Abs(Vector3.Dot(tan, Vector3.up)) < 0.92f ? Vector3.up : Vector3.forward;
                Vector3 right = Vector3.Cross(tan, up).normalized;
                if (i > 0 && Vector3.Dot(right, prevRight) < 0f) right = -right;
                prevRight = right;
                Vector3 binorm = Vector3.Cross(tan, right).normalized;
                float vCoord = (float)i / (path.Count - 1);
                int r0 = b.v.Count;
                for (int s = 0; s <= sides; s++)
                {
                    float ang = s * Mathf.PI * 2f / sides;
                    Vector3 radial = right * Mathf.Cos(ang) + binorm * Mathf.Sin(ang);
                    b.Add(path[i] + radial * radius, radial, new Vector2((float)s / sides, vCoord));
                }
                rings.Add(r0);
            }
            for (int i = 0; i < path.Count - 1; i++)
            {
                int a0 = rings[i], b0 = rings[i + 1];
                for (int s = 0; s < sides; s++) b.Quad(a0 + s, a0 + s + 1, b0 + s + 1, b0 + s);
            }
        }

        static Mesh BuildPoolNicheMesh() => SaveMesh("PoolNicheHousing", () =>
        {
            var metal = new MeshBuild(); var glow = new MeshBuild();
            AddTubeCylinder(metal, Vector3.zero, Vector3.forward * 0.04f, 0.14f, 16);
            AddTubeCylinder(glow, Vector3.forward * 0.03f, Vector3.forward * 0.055f, 0.105f, 16);
            return CombineSubmeshes(metal, glow);
        });

        static Mesh BuildPoolHandrailMesh() => SaveMesh("PoolEntryHandrail", () =>
        {
            var b = new MeshBuild();
            var pts = new List<Vector3>
            {
                new Vector3(0f, 0f, -0.35f), new Vector3(0f, 0.62f, -0.35f), new Vector3(0f, 0.78f, -0.15f),
                new Vector3(0f, 0.78f, 0.55f), new Vector3(0f, 0.62f, 0.92f), new Vector3(0f, -0.22f, 1.08f),
                new Vector3(0f, -0.78f, 1.08f)
            };
            AddTube(b, pts, 0.024f, 8);
            AddTubeCylinder(b, new Vector3(0f, -0.02f, -0.35f), new Vector3(0f, 0.04f, -0.35f), 0.052f, 12);
            AddTubeCylinder(b, new Vector3(0f, -0.80f, 1.08f), new Vector3(0f, -0.72f, 1.08f), 0.048f, 12);
            return b.ToMesh();
        });

        static Mesh BuildPoolLadderMesh() => SaveMesh("PoolExitLadder", () =>
        {
            var b = new MeshBuild();
            foreach (float sx in new[] { -0.26f, 0.26f })
            {
                AddTube(b, new List<Vector3>
                {
                    new Vector3(sx, 0f, -0.32f), new Vector3(sx, 0.58f, -0.32f), new Vector3(sx, 0.72f, -0.14f),
                    new Vector3(sx, 0.72f, 0.05f), new Vector3(sx, 0.52f, 0.12f), new Vector3(sx, -1.22f, 0.12f)
                }, 0.023f, 8);
                AddTubeCylinder(b, new Vector3(sx, -0.02f, -0.32f), new Vector3(sx, 0.04f, -0.32f), 0.05f, 12);
            }
            foreach (float ry in new[] { -0.28f, -0.60f, -0.92f })
                AddRoundedBevelBox(b, new Vector3(0.50f, 0.032f, 0.085f), new Vector3(0f, ry, 0.12f), 0.008f, new UvRule(1, 1, 0));
            return b.ToMesh();
        });

        static Mesh BuildDeckJetNozzleMesh() => SaveMesh("DeckJetNozzle", () =>
        {
            var b = new MeshBuild();
            AddTubeCylinder(b, new Vector3(0f, -0.02f, 0f), new Vector3(0f, 0.015f, 0f), 0.055f, 14);
            AddTubeCylinder(b, new Vector3(0f, 0.01f, 0f), new Vector3(0f, 0.042f, 0.04f), 0.018f, 10);
            return b.ToMesh();
        });

        static Mesh BuildParabolicJetMesh(float reach, float peak) => SaveMesh($"ParabolicJet_{reach:F2}_{peak:F2}", () =>
        {
            var b = new MeshBuild();
            var pts = new List<Vector3>();
            const int n = 18;
            for (int i = 0; i <= n; i++)
            {
                float t = (float)i / n;
                float z = reach * t;
                float y = 4f * peak * t * (1f - t) - 0.10f * t * t;
                pts.Add(new Vector3(0f, y, z));
            }
            AddTube(b, pts, 0.0085f, 6);
            return b.ToMesh();
        });

        static Mesh BuildEllipticalDiscMesh(float rx, float rz) => SaveMesh("SplashFoamDisc", () =>
        {
            var b = new MeshBuild();
            const int seg = 28;
            int c = b.Add(Vector3.zero, Vector3.up, new Vector2(0.5f, 0.5f));
            for (int i = 0; i <= seg; i++)
            {
                float a = i * Mathf.PI * 2f / seg;
                b.Add(new Vector3(Mathf.Cos(a) * rx, 0f, Mathf.Sin(a) * rz), Vector3.up,
                    new Vector2(0.5f + Mathf.Cos(a) * 0.5f, 0.5f + Mathf.Sin(a) * 0.5f));
            }
            for (int i = 0; i < seg; i++) b.TriFacing(c, 2 + i, 1 + i, Vector3.up);
            return b.ToMesh();
        });

        static Mesh BuildCurvedArcStepMesh(float r0, float r1, float y0, float height, float degA, float degB, int seg)
        {
            return SaveMesh($"SpaArcStep_{r0:F2}_{r1:F2}_{height:F2}", () =>
            {
                var b = new MeshBuild();
                float y1 = y0 + height;
                for (int i = 0; i < seg; i++)
                {
                    float a0 = Mathf.Lerp(degA, degB, (float)i / seg) * Mathf.Deg2Rad;
                    float a1 = Mathf.Lerp(degA, degB, (float)(i + 1) / seg) * Mathf.Deg2Rad;
                    Vector3 d0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0));
                    Vector3 d1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1));
                    // Top face
                    int s = b.v.Count;
                    b.Add(d0 * r0 + Vector3.up * y1, Vector3.up, new Vector2((float)i / seg, 0f));
                    b.Add(d1 * r0 + Vector3.up * y1, Vector3.up, new Vector2((float)(i + 1) / seg, 0f));
                    b.Add(d1 * r1 + Vector3.up * y1, Vector3.up, new Vector2((float)(i + 1) / seg, 1f));
                    b.Add(d0 * r1 + Vector3.up * y1, Vector3.up, new Vector2((float)i / seg, 1f));
                    b.Quad(s, s + 1, s + 2, s + 3);
                    // Outer riser
                    s = b.v.Count;
                    Vector3 on = ((d0 + d1) * 0.5f).normalized;
                    b.Add(d0 * r1 + Vector3.up * y0, on, new Vector2((float)i / seg, 0f));
                    b.Add(d1 * r1 + Vector3.up * y0, on, new Vector2((float)(i + 1) / seg, 0f));
                    b.Add(d1 * r1 + Vector3.up * y1, on, new Vector2((float)(i + 1) / seg, 1f));
                    b.Add(d0 * r1 + Vector3.up * y1, on, new Vector2((float)i / seg, 1f));
                    b.Quad(s, s + 3, s + 2, s + 1);
                }
                return b.ToMesh();
            });
        }

        static Mesh BuildSpaGrabRailMesh() => SaveMesh("SpaGrabRail", () =>
        {
            var b = new MeshBuild();
            AddTube(b, new List<Vector3>
            {
                new Vector3(0f, 0f, -0.30f), new Vector3(0f, 0.72f, -0.30f), new Vector3(0f, 0.85f, -0.14f),
                new Vector3(0f, 0.85f, 0.22f), new Vector3(0f, 0.72f, 0.34f), new Vector3(0f, 0.22f, 0.34f)
            }, 0.022f, 8);
            AddTubeCylinder(b, new Vector3(0f, -0.01f, -0.30f), new Vector3(0f, 0.04f, -0.30f), 0.048f, 12);
            AddTubeCylinder(b, new Vector3(0f, 0.21f, 0.34f), new Vector3(0f, 0.26f, 0.34f), 0.046f, 12);
            return b.ToMesh();
        });

        static Mesh BuildAnnularFoamRingMesh(float rIn, float rOut, int seg) => SaveMesh("SpaBubbleRing", () =>
        {
            var b = new MeshBuild();
            for (int i = 0; i <= seg; i++)
            {
                float a = i * Mathf.PI * 2f / seg;
                Vector3 d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                b.Add(d * rIn, Vector3.up, new Vector2((float)i / seg * 3f, 0.2f));
                b.Add(d * rOut, Vector3.up, new Vector2((float)i / seg * 3f, 0.8f));
            }
            for (int i = 0; i < seg; i++)
            {
                int k = i * 2;
                b.Quad(k, k + 2, k + 3, k + 1);
            }
            return b.ToMesh();
        });

        static Mesh BuildBronzeWallSconceMesh() => SaveMesh("CaveWallSconce", () =>
        {
            var metal = new MeshBuild(); var glow = new MeshBuild();
            AddRoundedBevelBox(metal, new Vector3(0.14f, 0.30f, 0.04f), new Vector3(0f, 0f, 0.02f), 0.008f, new UvRule(1, 1, 0));
            AddRoundedBevelBox(metal, new Vector3(0.16f, 0.04f, 0.16f), new Vector3(0f, 0.14f, 0.10f), 0.008f, new UvRule(1, 1, 0));
            AddRoundedBevelBox(metal, new Vector3(0.14f, 0.04f, 0.14f), new Vector3(0f, -0.14f, 0.10f), 0.008f, new UvRule(1, 1, 0));
            AddRoundedBevelBox(glow, new Vector3(0.10f, 0.22f, 0.10f), new Vector3(0f, 0f, 0.10f), 0.006f, new UvRule(1, 1, 0));
            return CombineSubmeshes(metal, glow);
        });

        static Mesh BuildRoundUplightMesh() => SaveMesh("RoundLandscapeUplight", () =>
        {
            var iron = new MeshBuild(); var glow = new MeshBuild();
            AddTubeCylinder(iron, Vector3.zero, new Vector3(0f, 0.08f, 0f), 0.085f, 14);
            AddTubeCylinder(glow, new Vector3(0f, 0.075f, 0f), new Vector3(0f, 0.09f, 0f), 0.062f, 14);
            return CombineSubmeshes(iron, glow);
        });

        static Mesh BuildBasaltTorchPlinthMesh() => SaveMesh("GrottoBasaltPlinth", () =>
        {
            var b = new MeshBuild();
            var rule = new UvRule(1.2f, 1, 0);
            AddRoundedBevelBox(b, new Vector3(0.68f, 0.14f, 0.68f), new Vector3(0f, 0.07f, 0f), 0.025f, rule);
            AddRoundedBevelBox(b, new Vector3(0.52f, 0.92f, 0.52f), new Vector3(0f, 0.60f, 0f), 0.03f, rule);
            AddRoundedBevelBox(b, new Vector3(0.62f, 0.14f, 0.62f), new Vector3(0f, 1.11f, 0f), 0.025f, rule);
            return b.ToMesh();
        });

        static Mesh BuildHammeredBowlMesh(float r) => SaveMesh($"HammeredCopperBowl_{r:F2}", () =>
        {
            var b = new MeshBuild();
            const int seg = 24;
            var prof = new[] { new Vector2(0.14f, 0f), new Vector2(r * 0.88f, 0.12f), new Vector2(r, 0.22f), new Vector2(r * 0.92f, 0.23f), new Vector2(0.12f, 0.07f), new Vector2(0f, 0.06f) };
            for (int i = 0; i < prof.Length; i++)
                for (int s = 0; s <= seg; s++)
                {
                    float a = s * Mathf.PI * 2f / seg;
                    Vector3 d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    b.Add(d * prof[i].x + Vector3.up * prof[i].y, (d + Vector3.up * 0.4f).normalized, new Vector2((float)s / seg, (float)i / prof.Length));
                }
            for (int i = 0; i < prof.Length - 1; i++)
                for (int s = 0; s < seg; s++)
                {
                    int k = i * (seg + 1) + s;
                    b.Quad(k, k + 1, k + seg + 2, k + seg + 1);
                }
            var m = b.ToMesh();
            m.RecalculateNormals();
            return m;
        });

        static Mesh BuildLavaBedMesh(float radius, int count, int seed) => SaveMesh($"LavaBed_{radius:F2}_{seed}", () =>
        {
            var stone = new MeshBuild(); var ember = new MeshBuild();
            var rnd = new System.Random(seed);
            AddRoundedBevelBox(ember, new Vector3(radius * 1.45f, 0.03f, radius * 1.45f), Vector3.zero, 0.01f, new UvRule(1, 1, 0));
            for (int i = 0; i < count; i++)
            {
                float ang = (float)rnd.NextDouble() * Mathf.PI * 2f;
                float dist = Mathf.Sqrt((float)rnd.NextDouble()) * radius * 0.78f;
                float s = 0.055f + (float)rnd.NextDouble() * 0.045f;
                var p = new Vector3(Mathf.Cos(ang) * dist, 0.025f, Mathf.Sin(ang) * dist);
                var q = Quaternion.Euler((float)rnd.NextDouble() * 35f, (float)rnd.NextDouble() * 360f, (float)rnd.NextDouble() * 35f);
                AddRoundedBevelBox(stone, new Vector3(s * 1.3f, s * 0.85f, s), p, s * 0.25f, new UvRule(1, 1, 0), q);
            }
            return CombineSubmeshes(stone, ember);
        });

        static Mesh BuildLinearLavaStoneBedMesh(float len, float depth, int count) => SaveMesh($"LinearLavaBed_{len:F2}", () =>
        {
            var stone = new MeshBuild(); var ember = new MeshBuild();
            var rnd = new System.Random(55);
            AddRoundedBevelBox(ember, new Vector3(len * 0.96f, 0.025f, depth * 0.86f), Vector3.zero, 0.008f, new UvRule(1, 1, 0));
            for (int i = 0; i < count; i++)
            {
                float x = ((float)rnd.NextDouble() - 0.5f) * len * 0.90f;
                float z = ((float)rnd.NextDouble() - 0.5f) * depth * 0.72f;
                float s = 0.06f + (float)rnd.NextDouble() * 0.05f;
                var q = Quaternion.Euler((float)rnd.NextDouble() * 30f, (float)rnd.NextDouble() * 360f, (float)rnd.NextDouble() * 30f);
                AddRoundedBevelBox(stone, new Vector3(s * 1.25f, s * 0.8f, s), new Vector3(x, 0.025f, z), s * 0.22f, new UvRule(1, 1, 0), q);
            }
            return CombineSubmeshes(stone, ember);
        });

        static Mesh BuildLayeredFlameClusterMesh(float rad, float height, int cards, int seed) => SaveMesh($"FlameCluster_{rad:F2}_{seed}", () =>
        {
            var b = new MeshBuild();
            var rnd = new System.Random(seed);
            for (int i = 0; i < cards; i++)
            {
                bool inner = i < 2;
                float a = i * Mathf.PI * 2f / cards + (float)rnd.NextDouble() * 0.4f;
                float d = inner ? rad * 0.15f : rad * 0.42f;
                float h = (inner ? height * 1.05f : height * 0.72f) + (float)rnd.NextDouble() * 0.12f;
                float w = h * 0.55f;
                var c = new Vector3(Mathf.Cos(a) * d, 0f, Mathf.Sin(a) * d);
                var q = Quaternion.Euler(0f, -a * Mathf.Rad2Deg + 45f, 0f);
                var n = q * Vector3.forward;
                int s = b.v.Count;
                b.Add(c + q * new Vector3(-w * 0.5f, 0f, 0f), n, new Vector2(0f, 0f));
                b.Add(c + q * new Vector3(w * 0.5f, 0f, 0f), n, new Vector2(1f, 0f));
                b.Add(c + q * new Vector3(w * 0.5f, h, 0f), n, new Vector2(1f, 1f));
                b.Add(c + q * new Vector3(-w * 0.5f, h, 0f), n, new Vector2(0f, 1f));
                b.Quad(s, s + 1, s + 2, s + 3);
            }
            return b.ToMesh();
        });

        static Mesh BuildLinearSoftFlameRibbonMesh(float len) => SaveMesh($"SoftLinearFlames_{len:F2}", () =>
        {
            var b = new MeshBuild();
            var rnd = new System.Random(19);
            int pairs = 12;
            for (int i = 0; i < pairs; i++)
            {
                float x = -len * 0.44f + len * 0.88f * i / (pairs - 1);
                float h = 0.24f + 0.14f * Mathf.Sin(i * 1.3f) + (float)rnd.NextDouble() * 0.08f;
                float w = 0.22f;
                foreach (float yaw in new[] { -22f, 52f })
                {
                    var q = Quaternion.Euler(0f, yaw + (float)rnd.NextDouble() * 14f, 0f);
                    var n = q * Vector3.forward;
                    int s = b.v.Count;
                    b.Add(new Vector3(x, 0f, 0f) + q * new Vector3(-w * 0.5f, 0f, 0f), n, new Vector2(0f, 0f));
                    b.Add(new Vector3(x, 0f, 0f) + q * new Vector3(w * 0.5f, 0f, 0f), n, new Vector2(1f, 0f));
                    b.Add(new Vector3(x, 0f, 0f) + q * new Vector3(w * 0.5f, h, 0f), n, new Vector2(1f, 1f));
                    b.Add(new Vector3(x, 0f, 0f) + q * new Vector3(-w * 0.5f, h, 0f), n, new Vector2(0f, 1f));
                    b.Quad(s, s + 1, s + 2, s + 3);
                }
            }
            return b.ToMesh();
        });

        static Mesh BuildTeakSideTableMesh() => SaveMesh("ResortTeakSideTable", () =>
        {
            var teak = new MeshBuild(); var top = new MeshBuild();
            foreach (float x in new[] { -0.20f, 0.20f })
                foreach (float z in new[] { -0.20f, 0.20f })
                    AddRoundedBevelBox(teak, new Vector3(0.055f, 0.43f, 0.055f), new Vector3(x, 0.215f, z), 0.01f, new UvRule(1, 2, 1));
            AddRoundedBevelBox(teak, new Vector3(0.46f, 0.04f, 0.46f), new Vector3(0f, 0.12f, 0f), 0.01f, new UvRule(1, 2, 1));
            AddRoundedBevelBox(top, new Vector3(0.52f, 0.045f, 0.52f), new Vector3(0f, 0.448f, 0f), 0.012f, new UvRule(1.2f, 1, 0));
            return CombineSubmeshes(teak, top);
        });

        static Mesh BuildFoldedTowelStackMesh() => SaveMesh("FoldedResortTowels", () =>
        {
            var ivory = new MeshBuild(); var navy = new MeshBuild();
            AddRoundedBevelBox(navy, new Vector3(0.32f, 0.055f, 0.22f), new Vector3(0f, 0.028f, 0f), 0.018f, new UvRule(1, 1, 0));
            AddRoundedBevelBox(ivory, new Vector3(0.30f, 0.055f, 0.21f), new Vector3(0.01f, 0.082f, 0f), 0.018f, new UvRule(1, 1, 0), Quaternion.Euler(0f, 6f, 0f));
            return CombineSubmeshes(ivory, navy);
        });

        static Mesh BuildHurricaneLanternMesh() => SaveMesh("TableHurricaneLantern", () =>
        {
            var metal = new MeshBuild(); var glass = new MeshBuild(); var glow = new MeshBuild();
            AddTubeCylinder(metal, Vector3.zero, new Vector3(0f, 0.025f, 0f), 0.085f, 14);
            AddTubeCylinder(metal, new Vector3(0f, 0.25f, 0f), new Vector3(0f, 0.28f, 0f), 0.082f, 14);
            AddTubeCylinder(glass, new Vector3(0f, 0.025f, 0f), new Vector3(0f, 0.25f, 0f), 0.072f, 14);
            AddTubeCylinder(glow, new Vector3(0f, 0.03f, 0f), new Vector3(0f, 0.13f, 0f), 0.030f, 10);
            return CombineSubmeshes(metal, glass, glow);
        });

        static Mesh BuildCocktailGlassMesh() => SaveMesh("CocktailTumbler", () =>
        {
            var glass = new MeshBuild(); var drink = new MeshBuild();
            AddTubeCylinder(glass, Vector3.zero, new Vector3(0f, 0.115f, 0f), 0.038f, 12);
            AddTubeCylinder(drink, new Vector3(0f, 0.015f, 0f), new Vector3(0f, 0.095f, 0f), 0.033f, 12);
            return CombineSubmeshes(glass, drink);
        });

        static Mesh BuildTrayMesh(float w, float d) => SaveMesh($"ServiceTray_{w:F2}", () =>
        {
            var b = new MeshBuild();
            AddRoundedBevelBox(b, new Vector3(w, 0.02f, d), new Vector3(0f, 0.01f, 0f), 0.006f, new UvRule(1, 2, 1));
            foreach (float s in new[] { -1f, 1f })
                AddRoundedBevelBox(b, new Vector3(0.02f, 0.045f, d), new Vector3(s * (w * 0.5f - 0.01f), 0.022f, 0f), 0.006f, new UvRule(1, 2, 1));
            return b.ToMesh();
        });

        static Mesh BuildIceBucketMesh() => SaveMesh("ChromeIceBucket", () =>
        {
            var chrome = new MeshBuild(); var handle = new MeshBuild();
            AddTubeCylinder(chrome, Vector3.zero, new Vector3(0f, 0.18f, 0f), 0.082f, 14);
            AddTubeCylinder(handle, new Vector3(0f, 0.175f, 0f), new Vector3(0f, 0.195f, 0f), 0.088f, 14);
            return CombineSubmeshes(chrome, handle);
        });

        static Mesh BuildShakerMesh() => SaveMesh("CocktailShaker", () =>
        {
            var b = new MeshBuild();
            AddTubeCylinder(b, Vector3.zero, new Vector3(0f, 0.17f, 0f), 0.044f, 14);
            AddTubeCylinder(b, new Vector3(0f, 0.17f, 0f), new Vector3(0f, 0.23f, 0f), 0.026f, 14);
            return b.ToMesh();
        });

        static Mesh BuildBarStoolCushionMesh() => SaveMesh("BarStoolCushion", () =>
        {
            var teak = new MeshBuild(); var cush = new MeshBuild();
            AddTubeCylinder(teak, Vector3.zero, new Vector3(0f, 0.022f, 0f), 0.21f, 18);
            AddTubeCylinder(cush, new Vector3(0f, 0.022f, 0f), new Vector3(0f, 0.072f, 0f), 0.195f, 18);
            return CombineSubmeshes(teak, cush);
        });

        static Mesh BuildTowelValetMesh() => SaveMesh("OutdoorShowerTowelValet", () =>
        {
            var teak = new MeshBuild(); var bronze = new MeshBuild(); var chrome = new MeshBuild();
            var iv = new MeshBuild(); var nv = new MeshBuild();
            // Slatted teak duckboard shower pad + open towel cabinet shelves.
            AddRoundedBevelBox(teak, new Vector3(0.84f, 0.045f, 0.58f), new Vector3(0f, 0.022f, 0f), 0.01f, new UvRule(1, 2, 1));
            foreach (float sy in new[] { 0.38f, 0.76f, 1.12f })
                AddRoundedBevelBox(teak, new Vector3(0.76f, 0.035f, 0.44f), new Vector3(0f, sy, 0f), 0.008f, new UvRule(1, 2, 1));
            foreach (float px in new[] { -0.35f, 0.35f })
                foreach (float pz in new[] { -0.19f, 0.19f })
                    AddRoundedBevelBox(bronze, new Vector3(0.045f, 1.14f, 0.045f), new Vector3(px, 0.59f, pz), 0.008f, new UvRule(1, 1, 0));
            // Tall outdoor rain-shower riser column + showerhead.
            AddTube(chrome, new List<Vector3> { new Vector3(-0.35f, 1.14f, -0.19f), new Vector3(-0.35f, 2.28f, -0.19f), new Vector3(-0.35f, 2.34f, 0.15f) }, 0.02f, 8);
            AddTubeCylinder(chrome, new Vector3(-0.35f, 2.30f, 0.15f), new Vector3(-0.35f, 2.34f, 0.15f), 0.11f, 14);
            // Rolled towels on middle & upper shelves.
            for (int row = 0; row < 2; row++)
                for (int i = 0; i < 4; i++)
                {
                    float tx = -0.24f + i * 0.16f;
                    float ty = (row == 0 ? 0.45f : 0.83f);
                    AddTubeCylinder(i % 2 == 0 ? iv : nv, new Vector3(tx, ty, -0.14f), new Vector3(tx, ty, 0.14f), 0.058f, 10);
                }
            return CombineSubmeshes(teak, bronze, chrome, iv, nv);
        });

        static Mesh BuildBackBarCredenzaMesh() => SaveMesh("BackBarCredenza", () =>
        {
            var teak = new MeshBuild(); var top = new MeshBuild(); var iron = new MeshBuild(); var led = new MeshBuild();
            // Lower credenza + granite worktop.
            AddRoundedBevelBox(teak, new Vector3(0.50f, 0.86f, 3.10f), new Vector3(0f, 0.43f, 0f), 0.015f, new UvRule(1, 2, 1));
            AddRoundedBevelBox(top, new Vector3(0.56f, 0.05f, 3.16f), new Vector3(0f, 0.885f, 0f), 0.012f, new UvRule(1.2f, 1, 0));
            // Slender iron uprights + two floating backlit shelves.
            foreach (float sz in new[] { -1.45f, 0f, 1.45f })
                AddRoundedBevelBox(iron, new Vector3(0.04f, 1.32f, 0.04f), new Vector3(-0.18f, 1.54f, sz), 0.008f, new UvRule(1, 1, 0));
            foreach (float sy in new[] { 1.44f, 1.88f })
            {
                AddRoundedBevelBox(teak, new Vector3(0.28f, 0.036f, 2.98f), new Vector3(-0.04f, sy, 0f), 0.008f, new UvRule(1, 2, 1));
                AddRoundedBevelBox(led, new Vector3(0.02f, 0.016f, 2.86f), new Vector3(-0.15f, sy - 0.018f, 0f), 0.004f, new UvRule(1, 1, 0));
            }
            return CombineSubmeshes(teak, top, iron, led);
        });

        static Mesh BuildBronzeCagePendantMesh() => SaveMesh("BarBronzePendant", () =>
        {
            var iron = new MeshBuild(); var bronze = new MeshBuild(); var glow = new MeshBuild();
            AddTubeCylinder(iron, Vector3.zero, new Vector3(0f, -0.35f, 0f), 0.012f, 8);
            AddTubeCylinder(bronze, new Vector3(0f, -0.35f, 0f), new Vector3(0f, -0.40f, 0f), 0.06f, 12);
            AddTubeCylinder(bronze, new Vector3(0f, -0.40f, 0f), new Vector3(0f, -0.58f, 0f), 0.13f, 12);
            AddTubeCylinder(glow, new Vector3(0f, -0.41f, 0f), new Vector3(0f, -0.54f, 0f), 0.045f, 10);
            return CombineSubmeshes(iron, bronze, glow);
        });

        static Mesh BuildSphereBulbMesh(float r) => SaveMesh($"FestoonBulb_{r:F3}", () =>
        {
            var b = new MeshBuild();
            const int seg = 10;
            for (int lat = 0; lat <= 6; lat++)
            {
                float phi = lat * Mathf.PI / 6f;
                float y = Mathf.Cos(phi) * r, rr = Mathf.Sin(phi) * r;
                for (int lon = 0; lon <= seg; lon++)
                {
                    float th = lon * Mathf.PI * 2f / seg;
                    Vector3 dir = new Vector3(Mathf.Cos(th) * Mathf.Sin(phi), Mathf.Cos(phi), Mathf.Sin(th) * Mathf.Sin(phi));
                    b.Add(new Vector3(Mathf.Cos(th) * rr, y, Mathf.Sin(th) * rr), dir, new Vector2((float)lon / seg, (float)lat / 6f));
                }
            }
            for (int lat = 0; lat < 6; lat++)
                for (int lon = 0; lon < seg; lon++)
                {
                    int a = lat * (seg + 1) + lon, c = a + seg + 1;
                    b.QuadFacing(a, a + 1, c + 1, c, b.n[a]);
                }
            return b.ToMesh();
        });

        static Mesh BuildCylMesh(float r, float h, int seg) => SaveMesh($"Cyl_{r:F3}_{h:F3}", () =>
        {
            var b = new MeshBuild();
            AddTubeCylinder(b, Vector3.zero, Vector3.up * h, r, seg);
            return b.ToMesh();
        });

        static void AddTubeCylinder(MeshBuild b, Vector3 p0, Vector3 p1, float radius, int seg)
        {
            Vector3 axis = p1 - p0;
            float len = axis.magnitude;
            if (len < 1e-5f) return;
            Vector3 up = axis / len;
            Vector3 right = Vector3.Cross(up, Mathf.Abs(up.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            Vector3 fwd = Vector3.Cross(right, up).normalized;
            int ring0 = b.v.Count;
            for (int s = 0; s <= seg; s++)
            {
                float a = s * Mathf.PI * 2f / seg;
                Vector3 radial = right * Mathf.Cos(a) + fwd * Mathf.Sin(a);
                b.Add(p0 + radial * radius, radial, new Vector2((float)s / seg, 0f));
                b.Add(p1 + radial * radius, radial, new Vector2((float)s / seg, 1f));
            }
            for (int s = 0; s < seg; s++)
            {
                int k = ring0 + s * 2;
                b.QuadFacing(k, k + 1, k + 3, k + 2, b.n[k]);
            }
            int cTop = b.Add(p1, up, new Vector2(0.5f, 0.5f));
            int sTop = b.v.Count;
            for (int s = 0; s <= seg; s++)
            {
                float a = s * Mathf.PI * 2f / seg;
                Vector3 radial = right * Mathf.Cos(a) + fwd * Mathf.Sin(a);
                b.Add(p1 + radial * radius, up, new Vector2(0.5f + Mathf.Cos(a) * 0.5f, 0.5f + Mathf.Sin(a) * 0.5f));
            }
            for (int s = 0; s < seg; s++) b.TriFacing(cTop, sTop + s + 1, sTop + s, up);
        }

        // ------------------------------------------------------------------ Procedural Textures
        static Texture2D SaveTexture(string fileName, int size, Func<int, int, Color> pixel, bool linear = false)
        {
            string path = $"{OutDir}/{fileName}";
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true, linear);
            var cols = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    cols[y * size + x] = pixel(x, y);
            tex.SetPixels(cols);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            if (ti)
            {
                ti.sRGBTexture = !linear;
                ti.alphaIsTransparency = true;
                ti.wrapMode = TextureWrapMode.Repeat;
                ti.mipmapEnabled = true;
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static Texture2D GenerateCausticsTexture(string fileName)
        {
            const int S = 256;
            // Tileable cellular distance difference creates delicate sharp water caustic ridges.
            var pts = new Vector2[28];
            var rnd = new System.Random(101);
            for (int i = 0; i < pts.Length; i++) pts[i] = new Vector2((float)rnd.NextDouble(), (float)rnd.NextDouble());
            return SaveTexture(fileName, S, (x, y) =>
            {
                float u = (float)x / S, v = (float)y / S;
                float d1 = 99f, d2 = 99f;
                foreach (var p in pts)
                {
                    float dx = Mathf.Abs(u - p.x); if (dx > 0.5f) dx = 1f - dx;
                    float dy = Mathf.Abs(v - p.y); if (dy > 0.5f) dy = 1f - dy;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    if (d < d1) { d2 = d1; d1 = d; } else if (d < d2) d2 = d;
                }
                float ridge = Mathf.Exp(-Mathf.Max(0f, d2 - d1) * 32f);
                return new Color(0.55f * ridge, 0.92f * ridge, 1f * ridge, ridge);
            });
        }

        static Texture2D GenerateSplashFoamTexture(string fileName)
        {
            const int S = 256;
            var tex = SaveTexture(fileName, S, (x, y) =>
            {
                float u = (float)x / (S - 1) * 2f - 1f, v = (float)y / (S - 1) * 2f - 1f;
                float r = Mathf.Sqrt(u * u + v * v);
                float ang = Mathf.Atan2(v, u);
                float wave = Mathf.PerlinNoise(u * 5.2f + 12f, v * 5.2f + 7f) * 0.65f +
                             Mathf.PerlinNoise(Mathf.Cos(ang) * 3.5f + 22f, Mathf.Sin(ang) * 3.5f + r * 7f) * 0.35f;
                float fade = Mathf.SmoothStep(0.84f, 0.20f, r);
                fade *= fade;
                float ring = Mathf.Exp(-Mathf.Pow((r - 0.48f) * 4.8f, 2f)) * 0.45f;
                float core = Mathf.SmoothStep(0.62f, 0.0f, r) * 0.52f;
                float foamMask = Mathf.SmoothStep(0.32f, 0.78f, wave);
                float a = Mathf.Clamp01((core + ring) * foamMask * fade);
                return new Color(0.96f, 0.99f, 1f, a);
            });
            var ti = (TextureImporter)AssetImporter.GetAtPath($"{OutDir}/{fileName}");
            if (ti) { ti.wrapMode = TextureWrapMode.Clamp; ti.SaveAndReimport(); }
            return AssetDatabase.LoadAssetAtPath<Texture2D>($"{OutDir}/{fileName}");
        }

        static Texture2D GenerateStreakTexture(string fileName)
        {
            const int S = 128;
            return SaveTexture(fileName, S, (x, y) =>
            {
                float u = (float)x / S, v = (float)y / S;
                float edge = Mathf.Sin(u * Mathf.PI);
                float streak = Mathf.PerlinNoise(u * 14f + 3f, v * 5f + 19f);
                float a = Mathf.Clamp01(edge * (0.45f + 0.55f * streak));
                return new Color(0.84f, 0.96f, 1f, a);
            });
        }

        static Texture2D GenerateOutdoorRugTexture(string fileName)
        {
            const int S = 256;
            return SaveTexture(fileName, S, (x, y) =>
            {
                float u = (float)x / S, v = (float)y / S;
                bool border = u < 0.06f || u > 0.94f || v < 0.06f || v > 0.94f;
                float weave = ((x + y) % 4 < 2 ? 0.04f : -0.04f) + (Mathf.PerlinNoise(u * 28f, v * 28f) - 0.5f) * 0.06f;
                float pattern = Mathf.Abs(((u * 6f) % 1f) - 0.5f) + Mathf.Abs(((v * 6f) % 1f) - 0.5f);
                Color c = border ? new Color(0.14f, 0.14f, 0.15f)
                        : pattern < 0.18f ? new Color(0.58f, 0.53f, 0.45f)
                        : new Color(0.22f, 0.21f, 0.20f);
                return new Color(Mathf.Clamp01(c.r + weave), Mathf.Clamp01(c.g + weave), Mathf.Clamp01(c.b + weave), 1f);
            });
        }
    }
}
#endif
