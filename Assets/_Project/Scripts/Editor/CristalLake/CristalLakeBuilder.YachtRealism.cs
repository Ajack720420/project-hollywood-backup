#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ProjectHollywood.Editor.FreakwoodHills;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using L = ProjectHollywood.Gameplay.CristalLakeLayout;

namespace ProjectHollywood.Editor.CristalLake
{
    public static partial class CristalLakeBuilder
    {
        const string YachtPbrRoot = AssetRoot + "/YachtPBR/Textures";
        const string YachtReview = "Recordings/YachtRealism_2026-11-08";

        // Only the yacht is rebuilt. Existing mesh assets keep their GUIDs and all other scene objects stay in place.
        [MenuItem("ProjectHollywood/Cristal Lake/Improve Yacht Materials and Details")]
        public static void RebuildYacht()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            ResetState(); flintDone.Clear(); chromeMat = null; tintMat = null;
            lakeRoot = GameObject.Find("08 The lake and the yacht").transform;
            var old = lakeRoot.Find("The yacht (LIQUID ASSETS)");
            if (!old) throw new InvalidOperationException("Yacht root missing");
            UnityEngine.Object.DestroyImmediate(old.gameObject);
            Material Shared(string name) => Existing(Mats + "/CL_" + name + ".mat");
            iron = Shared("BlackIron"); blackPaint = Shared("BlackEnamel"); rugRed = Shared("WoolRug");
            whiteLeather = Shared("WhiteLeather"); glowWarm = Shared("BulbWarm"); glowPink = Shared("YachtPink");
            Yacht();
            foreach (var (mesh, path) in pendingMeshes)
            {
                var saved = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (saved)
                {
                    EditorUtility.CopySerialized(mesh, saved); EditorUtility.SetDirty(saved);
                    foreach (var f in lakeRoot.GetComponentsInChildren<MeshFilter>()) if (f.sharedMesh == mesh) f.sharedMesh = saved;
                    UnityEngine.Object.DestroyImmediate(mesh);
                }
                else AssetDatabase.CreateAsset(mesh, path);
            }
            pendingMeshes.Clear();
            AssetDatabase.SaveAssets();
            var yacht = lakeRoot.Find("The yacht (LIQUID ASSETS)");
            var probe = yacht.GetComponentInChildren<ReflectionProbe>();
            string reflectionPath = AssetRoot + "/YachtPBR/YachtReflection.exr";
            probe.mode = ReflectionProbeMode.Baked;
            if (!Lightmapping.BakeReflectionProbe(probe, reflectionPath)) throw new InvalidOperationException("Yacht reflection bake failed");
            AssetDatabase.ImportAsset(reflectionPath, ImportAssetOptions.ForceSynchronousImport);
            probe.mode = ReflectionProbeMode.Custom;
            probe.customBakedTexture = AssetDatabase.LoadAssetAtPath<Cubemap>(reflectionPath);
            if (!probe.customBakedTexture) throw new InvalidOperationException("Yacht reflection cubemap missing");
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
            ValidateYacht();
            Debug.Log("[YachtRealism] Rebuilt and saved yacht; other scene roots preserved.");
        }

        // Imagegen supplies the base colour. Companion maps are conservative material estimates, not measured scan data.
        // All companion maps use identical UVs. Data textures are linear; tangent normals are imported as normal maps.
        static void PrepareYachtMaps(bool force = false)
        {
            string normalPath = YachtPbrRoot + "/YachtTeak_Normal.png";
            if (force || !File.Exists(normalPath))
            {
                var source = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                source.LoadImage(File.ReadAllBytes(YachtPbrRoot + "/YachtTeak_BaseColor.png"));
                const int n = 1024;
                var height = new float[n * n]; var seam = new float[n * n];
                for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
                {
                    var c = source.GetPixelBilinear((x + .5f) / n, (y + .5f) / n);
                    float l = c.grayscale; int i = y * n + x;
                    seam[i] = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.18f, .36f, l));
                    height[i] = .5f - seam[i] * .18f + (l - .48f) * .07f;
                }
                UnityEngine.Object.DestroyImmediate(source);
                float H(int x, int y) => height[((y + n) % n) * n + ((x + n) % n)];
                var normals = new Color[n * n]; var rough = new Color[n * n]; var ao = new Color[n * n]; var mask = new Color[n * n];
                for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
                {
                    int i = y * n + x;
                    var v = new Vector3((H(x - 1, y) - H(x + 1, y)) * 2.4f, (H(x, y - 1) - H(x, y + 1)) * 2.4f, 1f).normalized;
                    normals[i] = new Color(v.x * .5f + .5f, v.y * .5f + .5f, v.z * .5f + .5f);
                    float r = Mathf.Clamp01(.48f + seam[i] * .3f + (Hash(x, y, 913) - .5f) * .06f);
                    rough[i] = new Color(r, r, r); ao[i] = Color.white * (1f - seam[i] * .22f); ao[i].a = 1f;
                    mask[i] = new Color(0f, 0f, 0f, 1f - r);
                }
                WriteYachtMap("YachtTeak_Normal", n, normals);
                WriteYachtMap("YachtTeak_Roughness", n, rough);
                WriteYachtMap("YachtTeak_Occlusion", n, ao);
                WriteYachtMap("YachtTeak_MetallicSmoothness", n, mask);
            }
            if (force || !File.Exists(YachtPbrRoot + "/MarineCoating_Normal.png"))
            {
                const int n = 512; var normal = new Color[n * n]; var rough = new Color[n * n];
                var coat = new Color[n * n]; var metal = new Color[n * n];
                for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
                {
                    int i = y * n + x; float noise = Hash(x, y, 823) - .5f;
                    normal[i] = new Color(.5f + noise * .012f, .5f + (Hash(x, y, 824) - .5f) * .012f, 1f);
                    float r = .2f + noise * .025f;
                    rough[i] = new Color(r, r, r); coat[i] = new Color(0f, 0f, 0f, 1f - r);
                    metal[i] = new Color(1f, 1f, 1f, .8f + Mathf.Sin(y * 2.4f) * .025f + noise * .025f);
                }
                WriteYachtMap("MarineCoating_Normal", n, normal); WriteYachtMap("MarineCoating_Roughness", n, rough);
                WriteYachtMap("MarineCoating_MetallicSmoothness", n, coat); WriteYachtMap("Stainless_MetallicSmoothness", n, metal);
            }
            // Keep the standalone roughness exports linear as well as the packed masks used by URP.
            YachtMap("YachtTeak_Roughness"); YachtMap("MarineCoating_Roughness");
        }

        static void WriteYachtMap(string name, int size, Color[] pixels)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false, true);
            texture.SetPixels(pixels); texture.Apply();
            File.WriteAllBytes(YachtPbrRoot + "/" + name + ".png", texture.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(texture);
        }

        static Texture2D YachtMap(string name, bool normal = false, bool color = false)
        {
            string path = YachtPbrRoot + "/" + name + ".png";
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            var type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (ti.textureType != type || ti.sRGBTexture != color || ti.anisoLevel != 8 || ti.maxTextureSize != 2048 || ti.wrapMode != TextureWrapMode.Repeat)
            {
                ti.textureType = type; ti.sRGBTexture = color; ti.wrapMode = TextureWrapMode.Repeat;
                ti.anisoLevel = 8; ti.maxTextureSize = 2048; ti.mipmapEnabled = true;
                ti.filterMode = FilterMode.Trilinear; ti.textureCompression = TextureImporterCompression.CompressedHQ;
                var mobile = ti.GetPlatformTextureSettings("Android"); mobile.overridden = true; mobile.maxTextureSize = 1024; ti.SetPlatformTextureSettings(mobile);
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static Material YachtPbr(string name, Color color, string surface, float smoothness = 1f)
        {
            var m = Mat(name, color, smoothness, surface == "Stainless" ? 1f : 0f);
            m.SetTexture("_BumpMap", YachtMap(surface == "YachtTeak" ? "YachtTeak_Normal" : "MarineCoating_Normal", normal: true));
            m.SetFloat("_BumpScale", surface == "YachtTeak" ? .65f : .035f); m.EnableKeyword("_NORMALMAP");
            m.SetTexture("_MetallicGlossMap", YachtMap(surface + "_MetallicSmoothness")); m.EnableKeyword("_METALLICSPECGLOSSMAP");
            m.SetFloat("_SmoothnessTextureChannel", 0); m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_EnvironmentReflections", 1); m.SetFloat("_SpecularHighlights", 1);
            if (surface == "YachtTeak")
            {
                m.SetTexture("_BaseMap", YachtMap("YachtTeak_BaseColor", color: true));
                m.SetTexture("_OcclusionMap", YachtMap("YachtTeak_Occlusion")); m.SetFloat("_OcclusionStrength", .5f); m.EnableKeyword("_OCCLUSIONMAP");
                // 8 planks per 1.28 m, with the grain running along the yacht's fore/aft axis.
                m.SetTextureScale("_BaseMap", new Vector2(.5f, 1.5625f));
            }
            EditorUtility.SetDirty(m); return m;
        }

        static Material YachtGlass(string name = "YachtSalonGlass", float alpha = .3f)
        {
            var m = Mat(name, new Color(.16f, .18f, .19f, alpha), .91f);
            m.SetFloat("_Blend", 1); m.SetFloat("_SrcBlend", (float)BlendMode.One);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha); m.EnableKeyword("_ALPHAPREMULTIPLY_ON");
            m.SetFloat("_Cull", 0); m.SetFloat("_BlendModePreserveSpecular", 1);
            return m;
        }

        static float YachtInsideBeam(float outer) => outer - Mathf.Min(.15f, outer * .45f);

        static void YachtHullLettering(Transform root)
        {
            const float a = 10.5f;
            float y = HullCurve(a, false) - .45f;
            foreach (int s in new[] { -1, 1 })
            {
                var normal = YachtHullNormal(a, y, s);
                var p = YachtHullSurface(a, y, s) + normal * .065f;
                var text = SignText(root, "LIQUID ASSETS", p, 0, .05f, new Color(.85f, .7f, .35f));
                // TextMesh's readable side points along local -Z.
                text.transform.rotation = Quaternion.LookRotation(-normal, Vector3.up);
            }
        }

        static void YachtFrontGlazing(GeoSet set, Material glass, Material frame, float a, float deck, float roof, float half)
        {
            Vector3 B(float u) => L.OnYacht(a + .75f, deck + .82f, Mathf.Lerp(-(half - .35f), half - .35f, u));
            Vector3 T(float u) => L.OnYacht(a - .2f, roof - .02f, Mathf.Lerp(-(half - .05f), half - .05f, u));
            var normal = new Vector3(roof - deck - .84f, .95f, 0).normalized;
            for (int i = 0; i < 3; i++)
                set[glass].Quad(B(i / 3f), B((i + 1) / 3f), T((i + 1) / 3f), T(i / 3f), normal);
            Tube(set[frame], B(0), B(1), .025f, 8);
            Tube(set[frame], T(0), T(1), .025f, 8);
            for (int i = 0; i <= 3; i++) Tube(set[frame], B(i / 3f), T(i / 3f), .023f, 8);
        }

        static void YachtUpperGlazing(Geo glass, Vector3 origin, float height)
        {
            Vector3 B(float a, float z) => origin + new Vector3(a, 0, z);
            Vector3 T(float a, float z) => origin + new Vector3(a, height, z);
            void Pane(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward)
                => glass.Quad(a, b, c, d, outward);
            Pane(B(1.6f, -2.4f), B(1.6f, 2.4f), T(.7f, 2.25f), T(.7f, -2.25f), new Vector3(1, .9f / height, 0));
            Pane(B(-4.6f, 2.4f), B(-4.6f, -2.4f), T(-4.3f, -2.25f), T(-4.3f, 2.25f), new Vector3(-1, .3f / height, 0));
            Pane(B(-4.6f, 2.4f), B(1.6f, 2.4f), T(.7f, 2.25f), T(-4.3f, 2.25f), new Vector3(0, .15f / height, 1));
            Pane(B(1.6f, -2.4f), B(-4.6f, -2.4f), T(-4.3f, -2.25f), T(.7f, -2.25f), new Vector3(0, .15f / height, -1));
            // No transparent top face: the opaque roof already closes this volume.
        }

        static void YachtFittings(GeoSet set, Transform root, Material paint, Material metal, Material gasket, float deck, float roof)
        {
            Vector3 Y(float a, float y, float z) => L.OnYacht(a, y, z);
            // A recessed transom hatch, ventilation grilles, and actual cleats with uprights and crossbars.
            YachtSternService(set, paint, metal, gasket);
            foreach (int s in new[] { -1, 1 })
            {
                for (int k = 0; k < 7; k++)
                {
                    float a = -12.8f + k * .14f;
                    set[gasket].Bevel(YachtHullSurface(a, 1.65f, s) + new Vector3(0, 0, s * .012f), new Vector3(.07f, .32f, .025f), Quaternion.identity, .01f);
                }
                foreach (float a in new[] { -15.8f, -9f, 11.4f })
                {
                    float z = s * (HullCurve(a, true) * 1.02f - .065f), y = HullCurve(a, false) + .0375f;
                    set[metal].Bevel(Y(a, y, z), new Vector3(.4f, .045f, .16f), Quaternion.identity, .02f);
                    foreach (float da in new[] { -.1f, .1f }) set[metal].RCylinder(Y(a + da, y + .02f, z), .035f, .1f, 8);
                    Tube(set[metal], Y(a - .27f, y + .12f, z), Y(a + .27f, y + .12f, z), .035f, 8);
                }
                // Frames on the outer glass break up the long salon ribbon into real panes.
                foreach (float a in new[] { -7.68f, -5.4f, -3.1f, -.8f, 1.5f })
                    set[gasket].Bevel(Y(a, (deck + .8f + roof - .3f) * .5f, s * 2.57f), new Vector3(.065f, roof - deck - 1.1f, .065f), Quaternion.identity, .018f);
                // Narrow accent strip under the eaves; the window itself has no emissive backing.
                var accent = Mat("YachtAccent", new Color(.55f, .25f, .31f), .4f, 0f, null, null, new Color(.34f, .08f, .12f));
                set[accent].RBox(Y(-1.5f, roof - .22f, s * 2.42f), new Vector3(11.8f, .025f, .018f));
                for (int k = 0; k < 4; k++)
                {
                    float a = -6.5f + k * 2.8f;
                    set[metal].FaceDisc(Y(a, roof - .2f, s * 1.6f), .085f, 16, Vector3.down);
                    set[glowWarm].FaceDisc(Y(a, roof - .205f, s * 1.6f), .055f, 16, Vector3.down);
                }
            }
            // Fine nosing on the teak stairs reads as a manufactured stair rather than a stack of blocks.
            for (int k = 1; k <= 7; k++)
            {
                float a = -17f + .3f * (k - 1), y = Mathf.Lerp(L.YachtPlatform, deck, k / 7f);
                set[metal].Bevel(Y(a + .018f, y - .018f, 0), new Vector3(.04f, .035f, 1.96f), Quaternion.identity, .01f);
            }
            // Roof vents and a foredeck escape hatch with a raised gasket and tinted lens.
            set[gasket].Bevel(Y(11.9f, deck + .05f, 0), new Vector3(.95f, .075f, .85f), Quaternion.identity, .035f);
            set[YachtGlass()].Quad(Y(11.48f, deck + .091f, -.37f), Y(12.32f, deck + .091f, -.37f),
                Y(12.32f, deck + .091f, .37f), Y(11.48f, deck + .091f, .37f), Vector3.up);
            foreach (int s in new[] { -1, 1 }) set[metal].RCylinder(Y(2.8f, roof + .01f, s * 1.6f), .14f, .08f, 16);
        }

        static void YachtReflection(Transform root)
        {
            var go = new GameObject("Yacht local reflections"); go.transform.SetParent(root, false);
            go.transform.position = L.OnYacht(-10f, 5f, 0f);
            var probe = go.AddComponent<ReflectionProbe>();
            probe.size = new Vector3(48f, 20f, 20f); probe.center = new Vector3(9f, -1f, 0f);
            probe.resolution = 128; probe.hdr = true; probe.boxProjection = true;
            probe.intensity = .45f; probe.blendDistance = 3f; probe.importance = 10;
            probe.clearFlags = ReflectionProbeClearFlags.Skybox; probe.nearClipPlane = .3f; probe.farClipPlane = 170f;
            var baked = AssetDatabase.LoadAssetAtPath<Cubemap>(AssetRoot + "/YachtPBR/YachtReflection.exr");
            probe.mode = baked ? ReflectionProbeMode.Custom : ReflectionProbeMode.Realtime;
            probe.customBakedTexture = baked; probe.refreshMode = ReflectionProbeRefreshMode.OnAwake;
            probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.AllFacesAtOnce;
        }

        public static void ValidateSavedYacht()
        {
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            PrepareYachtMaps();
            ValidateYacht();
        }

        public static void ValidateYacht()
        {
            var yacht = GameObject.Find("The yacht (LIQUID ASSETS)");
            if (!yacht) throw new InvalidOperationException("Yacht missing");
            var lines = new List<string>();
            foreach (var name in new[] { "YachtHull", "YachtHullGraphite", "YachtBootTop", "YachtBootStripe", "YachtTeak", "YachtPlatformCaulking", "YachtSternServicePanel", "YachtStainless", "YachtIvoryLeather", "YachtNavyFabric", "YachtWovenRug", "YachtCabinetWood" })
            {
                var m = Existing(Mats + "/CL_" + name + ".mat");
                foreach (string slot in new[] { "_BumpMap", "_MetallicGlossMap" })
                    if (!m.GetTexture(slot)) throw new InvalidOperationException(name + " missing " + slot);
                if (m.shader.name != "Universal Render Pipeline/Lit") throw new InvalidOperationException(name + " must be URP Lit");
                lines.Add(name + ": PASS normal + metallic/smoothness maps, URP Lit");
            }
            foreach (var f in yacht.GetComponentsInChildren<MeshFilter>())
            {
                var mesh = f.sharedMesh;
                if (!mesh || mesh.uv.Length != mesh.vertexCount || mesh.tangents.Length != mesh.vertexCount)
                    throw new InvalidOperationException("Missing UVs/tangents: " + f.name);
                if (f.GetComponent<Renderer>().sharedMaterials.Any(m => !m || m.shader.name.Contains("InternalError")))
                    throw new InvalidOperationException("Invalid material: " + f.name);
            }
            lines.Add("PASS all yacht meshes have UVs, tangent frames and valid materials");
            lines.Add("Yacht mesh renderers: " + yacht.GetComponentsInChildren<MeshRenderer>().Length);
            lines.Add("Yacht colliders: " + yacht.GetComponentsInChildren<Collider>().Length);
            ValidateYachtGeometry(yacht.transform, lines);
            Directory.CreateDirectory(YachtReview); File.WriteAllLines(YachtReview + "/material-validation.txt", lines);
            Debug.Log("[YachtRealism] " + string.Join("; ", lines));
        }

        static void ValidateYachtGeometry(Transform yacht, List<string> lines)
        {
            var deck = yacht.GetComponentsInChildren<MeshFilter>().Single(f => f.GetComponent<Renderer>().sharedMaterial.name == "CL_YachtTeak");
            var probe = new GameObject("Temporary yacht surface audit");
            probe.layer = 2; // exclude the audit mesh from independent gameplay-physics rays
            try
            {
                var collider = probe.AddComponent<MeshCollider>(); collider.sharedMesh = deck.sharedMesh;
                Physics.SyncTransforms();
                // Test the rendered top surface against the intended tread height, independently of gameplay collision.
                for (int step = 1; step <= 7; step++)
                {
                    var p = L.OnYacht(-17f + .3f * (step - .5f), L.YachtDeck + 2f, 0f);
                    float expected = Mathf.Lerp(L.YachtPlatform, L.YachtDeck, step / 7f);
                    if (!collider.Raycast(new Ray(p, Vector3.down), out var hit, 5f) || Mathf.Abs(hit.point.y - expected) > .025f)
                        throw new InvalidOperationException("Rendered stair tread is covered or missing: " + step);
                }
                foreach (float a in new[] { -19.2f, -18.8f, -18.2f, -17.4f }) foreach (float z in new[] { -2f, 0f, 2f })
                {
                    var p = L.OnYacht(a, L.YachtPlatform + .5f, z);
                    if (!collider.Raycast(new Ray(p, Vector3.down), out var platformMesh, 1f) || Mathf.Abs(platformMesh.point.y - L.YachtPlatform) > .025f)
                        throw new InvalidOperationException("Swim platform mesh has a gap at " + a + ", " + z);
                    if (!Physics.Raycast(L.OnYacht(a, L.YachtPlatform + .12f, z), Vector3.down, out var floor, .25f, ~(1 << 2), QueryTriggerInteraction.Ignore) ||
                        Mathf.Abs(floor.point.y - platformMesh.point.y) > .025f)
                        throw new InvalidOperationException("Swim platform floor and collision disagree at " + a + ", " + z);
                }
                foreach (float z in new[] { -3.3f, 3.3f })
                    if (Physics.Raycast(L.OnYacht(-19.3f, L.YachtPlatform + .12f, z), Vector3.down, .25f, ~(1 << 2), QueryTriggerInteraction.Ignore))
                        throw new InvalidOperationException("Invisible platform floor remains outside the rounded corner");
                foreach (float a in new[] { 11f, 12f, 13f, 14f, 15f, 15.5f })
                {
                    var p = L.OnYacht(a, L.YachtDeck + 2f, 0);
                    if (!collider.Raycast(new Ray(p, Vector3.down), out var visual, 3f) || Mathf.Abs(visual.point.y - L.YachtDeck) > .025f)
                        throw new InvalidOperationException("Bow deck mesh does not support its centreline at " + a);
                    var feet = L.OnYacht(a, L.YachtDeck + .12f, 0);
                    if (!Physics.Raycast(feet, Vector3.down, out var support, .25f, ~(1 << 2), QueryTriggerInteraction.Ignore) ||
                        Mathf.Abs(support.point.y - visual.point.y) > .025f)
                        throw new InvalidOperationException("Bow collision and rendered floor disagree at " + a);
                }
                var liner = yacht.GetComponentsInChildren<MeshFilter>().Single(f => f.GetComponent<Renderer>().sharedMaterial.name == "CL_YachtHull");
                collider.sharedMesh = liner.sharedMesh; Physics.SyncTransforms();
                foreach (int side in new[] { -1, 1 })
                    if (!collider.Raycast(new Ray(L.OnYacht(-15.5f, 1.8f, side * 2f), Vector3.left), out var hit, 2f) ||
                        Mathf.Abs(hit.point.x - L.OnYacht(-16.94f, 0, 0).x) > .025f)
                        throw new InvalidOperationException("Inner transom liner missing on side " + side);
                var hull = yacht.GetComponentsInChildren<MeshFilter>().Single(f => f.GetComponent<Renderer>().sharedMaterial.name == "CL_YachtHullGraphite");
                collider.sharedMesh = hull.sharedMesh; Physics.SyncTransforms();
                if (!collider.Raycast(new Ray(L.OnYacht(20, .5f, 0), Vector3.left), out var stem, 10f) ||
                    stem.point.x - L.Yacht.x > 16.8f || stem.point.x - L.Yacht.x < 15f)
                    throw new InvalidOperationException("Raked stem cap is missing or not swept aft");
            }
            finally { UnityEngine.Object.DestroyImmediate(probe); }
            if (YachtInsideBeam(HullCurve(17, true) * 1.02f) <= 0f) throw new InvalidOperationException("Bow deck crosses its centreline");
            lines.Add("PASS seven stair treads, supported rounded swim platform without invisible corner floors, inner transom liners, supported bow centreline and sealed raked stem");
        }

        public static void VerifyYachtNavigation()
        {
            // Geometry edits require a real bake; the occlusion step only keeps the asset timestamp current.
            CristalLakeValidation.BakeNavigation();
            int failures = CristalLakeValidation.Run();
            File.Copy(Output + "/validation.txt", YachtReview + "/scene-validation.txt", true);
            if (failures > 0) throw new InvalidOperationException("Cristal Lake validation failures: " + failures);
        }

        public static void ReviewYacht()
        {
            PrepareYachtMaps(force: true);
            VerifyYachtNavigation();
            ProjectHollywood.Editor.OcclusionCullingBake.BakeCristalLake();
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            ValidateYacht();
            CristalLakeValidation.Capture();
        }
    }
}
#endif
