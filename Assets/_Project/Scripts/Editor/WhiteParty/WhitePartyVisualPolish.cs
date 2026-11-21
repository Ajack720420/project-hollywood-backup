#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using ProjectHollywood.Gameplay;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
using L = ProjectHollywood.Gameplay.WhitePartyLayout;

namespace ProjectHollywood.Editor.WhiteParty
{
    /// <summary>A repeatable visual-only upgrade for the NYC scene. Original collision, interaction roots,
    /// markers and network IDs survive; coarse renderers are replaced by material-batched meshes and existing
    /// practical lights are aimed at the finished props.</summary>
    public static partial class WhitePartyVisualPolish
    {
        public const string Output = "Recordings/WhiteParty_VisualPolish_2026-10-27";
        public const string RootName = "15 Object visual polish";
        const string Assets = WhitePartyBuilder.AssetRoot + "/VisualPolish";
        const string OriginalMats = WhitePartyBuilder.AssetRoot + "/Generated/Materials/WP_";
        static Transform root;
        static MeshRenderer[] sources;
        static readonly List<string> report = new List<string>();
        static readonly Dictionary<string, Material> materials = new Dictionary<string, Material>();
        static readonly List<(Mesh mesh, string path)> pending = new List<(Mesh, string)>();
        static System.Random random;
        static float R(float a, float b) => a + (float)random.NextDouble() * (b - a);
        static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);
        static Vector2 P(float radius, float height) => new Vector2(radius, height);

        [MenuItem("ProjectHollywood/White Party/Improve object visuals and verify")]
        public static void ApplyAndVerify()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(WhitePartyBuilder.ScenePath, OpenSceneMode.Single);
            Directory.CreateDirectory(Output);
            if (!GameObject.Find(RootName)) Capture("before");
            string baselineLabel = Environment.GetEnvironmentVariable("WP_POLISH_BEFORE_LABEL");
            if (!string.IsNullOrWhiteSpace(baselineLabel)) Capture(baselineLabel);
            bool studioSeatingMoved = FinishStudioSeating();
            string before = GameplaySignature();
            ApplyToOpenScene();
            WhitePartyBuilder.RebuildSnowCapsForOpenScene();
            if (before != GameplaySignature()) throw new InvalidOperationException("Visual polish changed collision or gameplay identity.");
            report.Add("PASS: collision, checkpoint transforms and network identity unchanged.");
            EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
            EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            int failures = WhitePartyValidation.Run();
            File.Copy(WhitePartyBuilder.Output + "/validation.txt", Output + "/validation.txt", true);
            if (failures > 0) throw new InvalidOperationException("White Party validation failures: " + failures);
            report.Add("PASS: saved level traversal, doors, landmarks, assets and subway validation.");
            if (studioSeatingMoved) WhitePartyValidation.BakeNavigation();
            OcclusionCullingBake.BakeWhiteParty();
            EditorSceneManager.OpenScene(WhitePartyBuilder.ScenePath, OpenSceneMode.Single);
            Capture("after");
            File.WriteAllLines(Output + "/report.txt", report);
            Debug.Log("[WhitePartyPolish] Complete. " + string.Join(" | ", report));
        }

        // Called by the level builder too, so regeneration cannot bring the placeholder props back.
        public static void ApplyToOpenScene()
        {
            if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name != "WhiteParty" && !GameObject.Find("06 The D train"))
                throw new InvalidOperationException("Open the White Party scene before applying its prop polish.");
            Ensure(Assets + "/Meshes"); Ensure(Assets + "/Materials");
            FinishStudioSeating();
            long beforeTriangles = VisibleTriangles();
            var previous = GameObject.Find(RootName); if (previous) Object.DestroyImmediate(previous);
            FinishRemoveMovingVisuals();
            sources = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None);
            root = new GameObject(RootName).transform;
            report.Clear(); materials.Clear(); pending.Clear(); random = new System.Random(271027);
            Evergreen(); WinterTrees(); WaterTowers(); StreetFixtures(); ParkLamps(); Snowmen();
            IceSwans(); PartyEquipment(); Laundry(); Champagne(); ShopDetails(); SubwayDetails(); Groceries(); Hedges();
            TerraceFurniture(); GardenEntertaining(); ParkPavilion(); CageEquipment(); ConstructionProps();
            StreetKiosk(); StreetUtilities(); MewsGarages(); SidewalkScaffolding();
            LevelSnowAndStreet(); LevelRinkAndRental(); LevelPlayground(); LevelMonument();
            LevelConstruction(); LevelSubway(); LevelGardenStructures(); LevelInteriorFixtures();
            FinishEntertainment(); FinishDiningAndService(); FinishCabinetsAndArt(); FinishWallPanels(); FinishSiteOffice(); FinishTrains();
            FinishRoomLighting();
            CivicRailings(); CivicTrackwork(); CivicSignalRoom(); CivicArrival(); CivicStreetDetails();
            SubwayFinish();
            UpgradeBrownstoneBacks(); UpgradeStoopSteps(); UpgradeRedCarpets(); UpgradeTownhouseRear(); UpgradeCityBacks();
            AssetDatabase.StartAssetEditing();
            try { foreach (var item in pending) AssetDatabase.CreateAsset(item.mesh, item.path); }
            finally { AssetDatabase.StopAssetEditing(); pending.Clear(); }
            long afterTriangles = VisibleTriangles();
            report.Add($"Visible mesh triangles: {beforeTriangles:N0} before, {afterTriangles:N0} after ({afterTriangles - beforeTriangles:+#,0;-#,0;0}).");
            report.Add($"Added {root.GetComponentsInChildren<MeshRenderer>().Length} batched prop renderers; no runtime scripts, textures or colliders added.");
            Debug.Log("[WhitePartyPolish] " + string.Join(" | ", report));
            WhitePartyPhonePass.ApplyToOpenScene();   // re-cut into 24 m cells for phones (render only)
        }

        static void Ensure(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/'); Ensure(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
        static Material Original(string name) => AssetDatabase.LoadAssetAtPath<Material>(OriginalMats + name + ".mat")
            ?? throw new InvalidOperationException("Missing White Party material " + name);

        static Material Mat(string name, Color color, float smooth = .3f, float metal = 0, Color? glow = null, Material texture = null)
        {
            if (materials.TryGetValue(name, out var found)) return found;
            string path = Assets + "/Materials/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
            m.SetColor("_BaseColor", color); m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", metal);
            m.SetTexture("_BaseMap", texture ? texture.GetTexture("_BaseMap") : null);
            m.SetTexture("_BumpMap", texture ? texture.GetTexture("_BumpMap") : null);
            if (texture && texture.GetTexture("_BumpMap")) { m.EnableKeyword("_NORMALMAP"); m.SetFloat("_BumpScale", .45f); }
            else m.DisableKeyword("_NORMALMAP");
            m.SetFloat("_Surface", color.a < .99f ? 1 : 0); m.SetFloat("_ZWrite", color.a < .99f ? 0 : 1);
            m.SetFloat("_SrcBlend", (float)(color.a < .99f ? BlendMode.SrcAlpha : BlendMode.One));
            m.SetFloat("_DstBlend", (float)(color.a < .99f ? BlendMode.OneMinusSrcAlpha : BlendMode.Zero));
            if (color.a < .99f) { m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.renderQueue = 3000; m.SetOverrideTag("RenderType", "Transparent"); }
            else { m.DisableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.renderQueue = -1; m.SetOverrideTag("RenderType", "Opaque"); }
            m.SetShaderPassEnabled("ShadowCaster", color.a >= .99f);
            m.SetColor("_EmissionColor", glow ?? Color.black);
            m.globalIlluminationFlags = glow.HasValue ? MaterialGlobalIlluminationFlags.RealtimeEmissive : MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            if (glow.HasValue) m.EnableKeyword("_EMISSION"); else m.DisableKeyword("_EMISSION");
            m.enableInstancing = true; EditorUtility.SetDirty(m); return materials[name] = m;
        }

        static MeshRenderer[] Replace(params string[] names)
        {
            var selected = sources.Where(r => names.Contains(r.name)).ToArray();
            foreach (var r in selected) r.enabled = false;
            return selected;
        }

        static void Emit(string key, PropMesh geometry, Material material, bool shadow = true, Transform owner = null, bool moving = false)
        {
            if (geometry.Empty) return;
            var mesh = geometry.ToMesh("WP_Polish_" + key);
            string path = Assets + "/Meshes/" + key + ".asset";
            var saved = AssetDatabase.LoadAssetAtPath<Mesh>(path) ?? pending.FirstOrDefault(p => p.path == path).mesh;
            if (saved)
            {
                // CopySerialized can leave Unity's already-uploaded vertex buffer at its old layout.
                // Updating through Mesh APIs also invalidates that GPU buffer when topology changes.
                saved.Clear(); saved.indexFormat = mesh.indexFormat;
                saved.SetVertices(mesh.vertices); saved.SetNormals(mesh.normals); saved.SetUVs(0, mesh.uv);
                saved.SetTangents(mesh.tangents); saved.SetTriangles(mesh.triangles, 0); saved.bounds = mesh.bounds;
                saved.name = mesh.name; EditorUtility.SetDirty(saved); Object.DestroyImmediate(mesh); mesh = saved;
            }
            else pending.Add((mesh, path));
            var go = new GameObject(key); go.transform.SetParent(owner ? owner : root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>(); renderer.sharedMaterial = material;
            renderer.shadowCastingMode = shadow ? ShadowCastingMode.On : ShadowCastingMode.Off;
            // Small open props can be occluded; branches and gaps must never occlude whole rooms.
            GameObjectUtility.SetStaticEditorFlags(go, moving ? 0 : StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
        }

        static long VisibleTriangles() => Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None)
            .Where(m => m.sharedMesh && m.TryGetComponent<Renderer>(out var r) && r.enabled && r.gameObject.activeInHierarchy)
            .Sum(m => (long)m.sharedMesh.GetIndexCount(0) / 3);

        static string ScenePath(Transform t) => t.parent ? ScenePath(t.parent) + "/" + t.name : t.name;
        static string GameplaySignature()
        {
            var lines = new List<string>();
            foreach (var c in Object.FindObjectsByType<Collider>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                lines.Add(ScenePath(c.transform) + "|" + c.transform.localToWorldMatrix.ToString("F6", CultureInfo.InvariantCulture) + "|" + EditorJsonUtility.ToJson(c));
            foreach (var n in Object.FindObjectsByType<NetworkObject>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                lines.Add(ScenePath(n.transform) + "|" + EditorJsonUtility.ToJson(n));
            var markers = GameObject.Find("04 Traversal checkpoints");
            if (markers) foreach (Transform t in markers.transform) lines.Add(ScenePath(t) + "|" + t.position.ToString("F6"));
            lines.Sort(StringComparer.Ordinal);
            using (var sha = SHA256.Create()) return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(string.Join("\n", lines))));
        }

        static void Evergreen()
        {
            Replace("Christmas tree", "Tree lights (gold)", "Tree lights (red)", "Tree trunk", "Star");
            Vector3 foot = V(41, .14f, -25.5f);
            var bark = new PropMesh(); var needles = new PropMesh(); var tips = new PropMesh(); var snowy = new PropMesh();
            var wire = new PropMesh(); var warm = new PropMesh(); var red = new PropMesh(); var gold = new PropMesh(); var star = new PropMesh();
            bark.Rod(foot, foot + Vector3.up * 9.5f, .29f, .018f, 14);
            // Separate boughs with side shoots and individual needle fans, rather than stacked cones.
            for (int tier = 0; tier < 15; tier++)
            {
                float height = .85f + tier * .55f, reach = 3.08f * Mathf.Pow(1 - tier / 16f, .86f);
                int count = 12 - tier / 3;
                for (int j = 0; j < count; j++)
                {
                    float a = j * Mathf.PI * 2 / count + tier * 2.39996f + R(-.12f, .12f);
                    Vector3 dir = V(Mathf.Cos(a), 0, Mathf.Sin(a)), side = Vector3.Cross(Vector3.up, dir);
                    Vector3 start = foot + Vector3.up * (height + R(-.1f, .1f));
                    Vector3 end = start + dir * (reach * R(.85f, 1.08f)) + Vector3.up * (.1f + tier * .012f);
                    bark.Tube(new[] { start, Vector3.Lerp(start, end, .55f) + Vector3.down * .12f, end }, new[] { .055f * (1 - tier / 18f), .025f, .006f }, 6);
                    Spray(j % 3 == 0 ? tips : needles, start, end, .36f * (1 - tier / 24f));
                    for (int k = 1; k <= 3; k++) foreach (int s in new[] { -1, 1 })
                    {
                        Vector3 at = Vector3.Lerp(start, end, k * .175f);
                        Vector3 to = at + dir * reach * .22f + side * (s * reach * (.32f - k * .04f)) + Vector3.up * .07f;
                        Spray((j + k) % 3 == 0 ? tips : needles, at, to, .28f * (1 - tier / 23f));
                        if ((j + k + tier) % 4 == 0)
                            snowy.Rod(at + Vector3.up * .055f, Vector3.Lerp(at, to, .82f) + Vector3.up * .04f, .038f, .009f, 5);
                    }
                }
            }
            // Fine fairy lights follow an actual cable. Smaller bulbs keep the branch silhouette legible.
            var cable = new List<Vector3>(); var thickness = new List<float>();
            for (int i = 0; i <= 330; i++)
            {
                float u = i / 330f, a = u * Mathf.PI * 2 * 9.5f;
                float y = 1.15f + u * 7.65f, radius = 2.9f * Mathf.Pow(1 - (y - .7f) / 9.4f, .9f);
                Vector3 p = foot + V(Mathf.Cos(a) * radius, y + Mathf.Sin(a * 2) * .06f, Mathf.Sin(a) * radius);
                cable.Add(p); thickness.Add(.009f);
                if (i % 2 == 0) (i % 10 == 0 ? red : warm).Ellipsoid(p, Vector3.one * .037f, 4, 7);
                if (i % 11 == 0) { gold.Ellipsoid(p + Vector3.down * .12f, Vector3.one * .075f, 6, 10); wire.Rod(p, p + Vector3.down * .06f, .005f, .005f, 5); }
            }
            wire.Tube(cable, thickness, 5, false);
            star.Star(foot + Vector3.up * 9.72f, .45f, .09f);
            Emit("Evergreen_bark", bark, Original("Bark"));
            Emit("Evergreen_needles", needles, Mat("SpruceDeep", new Color(.055f, .18f, .105f), .18f));
            Emit("Evergreen_new_growth", tips, Mat("SpruceTips", new Color(.12f, .29f, .18f), .22f));
            Emit("Evergreen_snow", snowy, Original("Snow"));
            Emit("Evergreen_light_cable", wire, Original("Iron"));
            Emit("Evergreen_fairy_lights", warm, Mat("FairyWarm", new Color(1, .77f, .4f), .5f, 0, new Color(2.1f, 1.2f, .45f)), false);
            Emit("Evergreen_red_lights", red, Mat("FairyRed", new Color(.9f, .08f, .045f), .5f, 0, new Color(1.7f, .08f, .025f)), false);
            Emit("Evergreen_star_and_baubles", gold, Mat("FestiveGold", new Color(.85f, .58f, .18f), .75f, .75f, new Color(.25f, .12f, .015f)));
            Emit("Evergreen_star", star, Mat("StarLight", new Color(1, .78f, .3f), .7f, .4f, new Color(2.5f, 1.65f, .45f)), false);
            report.Add("Christmas tree: layered needle boughs, snowy shoots, cable lights, gold ornaments and a five-point star.");
        }

        static void Spray(PropMesh mesh, Vector3 start, Vector3 end, float width)
        {
            Vector3 forward = (end - start).normalized, side = Vector3.Cross(Vector3.up, forward).normalized;
            for (int i = 0; i < 7; i++)
            {
                float u = i / 7f; Vector3 p = Vector3.Lerp(start, end, u);
                float length = width * (1 - u * .7f) * R(.8f, 1.2f);
                foreach (int s in new[] { -1, 1 })
                {
                    Vector3 tip = p + side * (s * length) + forward * length * .65f + Vector3.up * length * (.15f + (i % 3) * .35f);
                    mesh.Triangle(p - forward * .035f, tip, p + forward * .065f, true);
                    mesh.Triangle(p, tip + Vector3.up * length * .35f, p + forward * .06f, true);
                }
            }
        }

        static void WinterTrees()
        {
            var trees = sources.Where(s => s.name == "Bark" && s.transform.parent.name == "Bare tree").OrderBy(s => s.bounds.center.x).ThenBy(s => s.bounds.center.z).ToArray();
            int index = 0;
            foreach (var tree in trees)
            {
                var collision = tree.transform.parent.Find("Trunk").GetComponent<BoxCollider>();
                Vector3 foot = collision.bounds.center - Vector3.up * collision.bounds.extents.y;
                float height = Mathf.Max(5, tree.bounds.max.y - foot.y);
                foreach (var r in tree.transform.parent.GetComponentsInChildren<MeshRenderer>()) r.enabled = false;
                var wood = new PropMesh(); var snowy = new PropMesh();
                Vector3 lean = V(R(-.3f, .3f), 0, R(-.3f, .3f));
                var spine = new List<Vector3>(); var radii = new List<float>();
                for (int i = 0; i <= 7; i++) { float u = i / 7f; spine.Add(foot + Vector3.up * (height * u) + lean * u * u); radii.Add(Mathf.Lerp(.17f, .012f, u)); }
                wood.Tube(spine, radii, 10);
                for (int j = 0; j < 9; j++)
                {
                    float u = .32f + j * .062f, a = j * 2.39996f + index * .71f;
                    Vector3 dir = V(Mathf.Cos(a), .45f + u * .65f, Mathf.Sin(a)).normalized;
                    Branch(wood, snowy, foot + Vector3.up * height * u + lean * u * u, dir, height * (.38f - u * .2f), .085f * (1 - u), 2);
                }
                // Buttress roots ease the cylinder-to-ground transition without enlarging the collision footprint.
                for (int j = 0; j < 5; j++)
                {
                    Vector3 d = Quaternion.Euler(0, j * 72, 0) * Vector3.forward;
                    wood.Tube(new[] { foot + d * .29f + Vector3.up * .025f, foot + d * .13f + Vector3.up * .13f, foot + Vector3.up * .5f }, new[] { .035f, .065f, .08f }, 6);
                }
                Emit("Winter_tree_" + index + "_bark", wood, Original("Bark"));
                Emit("Winter_tree_" + index++ + "_snow", snowy, Original("Snow"));
            }
            report.Add($"{trees.Length} winter trees: curved tapered trunks, organic forks, twigs and selective snow.");
        }

        static void Branch(PropMesh wood, PropMesh snow, Vector3 start, Vector3 dir, float length, float radius, int depth)
        {
            Vector3 mid = start + dir * length * .5f, end = start + dir * length + Vector3.up * length * .14f;
            wood.Tube(new[] { start, mid, end }, new[] { radius, radius * .64f, radius * .25f }, 7);
            if (depth > 0 && dir.y < .8f) snow.Rod(start + Vector3.up * radius, mid + Vector3.up * radius * .6f, radius * .42f, radius * .22f, 5);
            if (depth == 0) return;
            for (int j = 0; j < 3; j++)
            {
                Vector3 side = Quaternion.AngleAxis(j * 120 + R(-25, 25), dir) * Vector3.Cross(dir, Vector3.up).normalized;
                Vector3 d = (dir * .75f + side * R(.35f, .65f) + Vector3.up * .25f).normalized;
                Branch(wood, snow, Vector3.Lerp(start, end, .55f + j * .18f), d, length * R(.42f, .65f), radius * .45f, depth - 1);
            }
        }
    }
}
#endif
