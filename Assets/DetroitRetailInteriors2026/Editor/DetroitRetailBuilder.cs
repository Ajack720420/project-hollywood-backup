using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEditor;

namespace Detroit.RetailInteriors.Editor
{
    [Serializable] public class RetailLod { public string node, file; public int triangles; }
    [Serializable] public class Binding { public string source_name, key; }
    [Serializable] public class RetailItem { public string id, name, category, pivot; public RetailLod[] lods; public Binding[] materials; }
    [Serializable] public class RetailMaterial {
        public string key, base_color, normal, metallic_smoothness, ao, emission_map, alpha_mode;
        public float[] color, emission; public float metallic, roughness, normal_strength, occlusion_strength, alpha_cutoff, transmission, emission_strength;
        public bool double_sided;
    }
    [Serializable] public class RetailPlacement { public string node, asset, role; }
    [Serializable] public class RetailShop { public string name, store_type, file; public Binding[] materials; public RetailPlacement[] placements; }
    [Serializable] public class RetailCatalog { public int version; public RetailItem[] items; public RetailMaterial[] materials; public RetailShop[] shops; }

    public sealed class RetailImportSettings : AssetPostprocessor
    {
        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(DetroitRetailBuilder.Root + "/Models/", StringComparison.Ordinal) &&
                !assetPath.StartsWith(DetroitRetailBuilder.Root + "/ReferenceModels/", StringComparison.Ordinal)) return;
            var m = (ModelImporter)assetImporter;
            m.importAnimation = false; m.importBlendShapes = false; m.globalScale = 1; m.useFileScale = true;
            m.bakeAxisConversion = true; m.importNormals = ModelImporterNormals.Import;
            m.importTangents = ModelImporterTangents.CalculateMikk; m.generateSecondaryUV = false;
            m.isReadable = false; m.addCollider = false; m.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
        }
        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(DetroitRetailBuilder.Root + "/Textures/", StringComparison.Ordinal)) return;
            var t = (TextureImporter)assetImporter;
            bool normal = Path.GetFileName(assetPath).StartsWith("DRI_Normal_", StringComparison.Ordinal);
            bool scalar = Path.GetFileName(assetPath).StartsWith("DRI_MetallicSmoothness_", StringComparison.Ordinal) || Path.GetFileName(assetPath).StartsWith("DRI_AO_", StringComparison.Ordinal);
            t.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            t.sRGBTexture = !normal && !scalar; t.maxTextureSize = 2048; t.mipmapEnabled = true;
            t.wrapMode = TextureWrapMode.Repeat; t.alphaSource = TextureImporterAlphaSource.FromInput;
            t.textureCompression = TextureImporterCompression.Compressed; t.isReadable = false;
        }
    }

    public static class DetroitRetailBuilder
    {
        public const string Root = "Assets/DetroitRetailInteriors2026";
        static bool building;
        static Texture2D Tex(string file) { return string.IsNullOrEmpty(file) ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "/Textures/" + file); }
        static void Put(Material m, string slot, string file) { if (m.HasProperty(slot) && !string.IsNullOrEmpty(file)) m.SetTexture(slot, Tex(file)); }
        static void Float(Material m, string slot, float value) { if (m.HasProperty(slot)) m.SetFloat(slot, value); }
        static Color LinearColor(float[] x) { return x != null && x.Length >= 3 ? new Color(x[0], x[1], x[2], x.Length > 3 ? x[3] : 1) : Color.white; }
        static Material MakeMaterial(RetailMaterial s, Shader shader, bool urp)
        {
            string path = Root + "/Materials/" + s.key + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
            m.shader = shader; m.shaderKeywords = Array.Empty<string>(); m.enableInstancing = true;
            // Serialized shader Color properties use display-space values; source glTF factors are linear.
            Color color = LinearColor(s.color).gamma;
            bool glass = s.transmission > .01f;
            bool transparent = s.alpha_mode == "BLEND" || glass;
            bool cutout = s.alpha_mode == "MASK";
            if (glass) color.a = Mathf.Clamp(1 - s.transmission, .08f, .65f);
            if (m.HasProperty("_Color")) m.SetColor("_Color", color);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            Put(m, "_MainTex", s.base_color); Put(m, "_BaseMap", s.base_color);
            Put(m, "_BumpMap", s.normal); Float(m, "_BumpScale", s.normal_strength);
            if (!string.IsNullOrEmpty(s.normal)) m.EnableKeyword("_NORMALMAP");
            Put(m, "_MetallicGlossMap", s.metallic_smoothness);
            Float(m, "_Metallic", s.metallic);
            Float(m, "_Glossiness", 1 - s.roughness); Float(m, "_Smoothness", 1 - s.roughness);
            Float(m, "_GlossMapScale", 1);
            if (!string.IsNullOrEmpty(s.metallic_smoothness))
            {
                m.EnableKeyword("_METALLICGLOSSMAP"); m.EnableKeyword("_METALLICSPECGLOSSMAP");
                // Converted texture alpha already contains one minus roughness.
                Float(m, "_GlossMapScale", 1); Float(m, "_Smoothness", 1);
            }
            Put(m, "_OcclusionMap", s.ao); Float(m, "_OcclusionStrength", s.occlusion_strength);
            if (!string.IsNullOrEmpty(s.ao)) m.EnableKeyword("_OCCLUSIONMAP");
            bool emitting = s.emission != null && s.emission.Any(v => v > 0);
            if (emitting)
            {
                m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", LinearColor(s.emission) * s.emission_strength);
                Put(m, "_EmissionMap", s.emission_map); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
            }
            else if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", Color.black);
            Float(m, "_Cutoff", s.alpha_cutoff); Float(m, "_Cull", s.double_sided ? 0 : 2);
            Float(m, "_SmoothnessTextureChannel", 0); Float(m, "_WorkflowMode", 1);
            if (urp)
            {
                Float(m, "_Surface", transparent ? 1 : 0); Float(m, "_AlphaClip", cutout ? 1 : 0);
                Float(m, "_Blend", 0); Float(m, "_ZWrite", transparent ? 0 : 1);
                Float(m, "_SrcBlend", transparent ? (float)BlendMode.SrcAlpha : (float)BlendMode.One);
                Float(m, "_DstBlend", transparent ? (float)BlendMode.OneMinusSrcAlpha : (float)BlendMode.Zero);
                if (transparent) m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                if (cutout) m.EnableKeyword("_ALPHATEST_ON");
                m.SetShaderPassEnabled("ShadowCaster", !transparent);
            }
            else
            {
                Float(m, "_Mode", transparent ? 3 : cutout ? 1 : 0);
                Float(m, "_SrcBlend", (float)BlendMode.One);
                Float(m, "_DstBlend", transparent ? (float)BlendMode.OneMinusSrcAlpha : (float)BlendMode.Zero);
                Float(m, "_ZWrite", transparent ? 0 : 1);
                if (transparent) m.EnableKeyword("_ALPHAPREMULTIPLY_ON");
                if (cutout) m.EnableKeyword("_ALPHATEST_ON");
            }
            m.SetOverrideTag("RenderType", transparent ? "Transparent" : cutout ? "TransparentCutout" : "Opaque");
            m.renderQueue = transparent ? (int)RenderQueue.Transparent : cutout ? (int)RenderQueue.AlphaTest : (int)RenderQueue.Geometry;
            EditorUtility.SetDirty(m); return m;
        }
        static void Assign(GameObject root, Binding[] bindings, Dictionary<string, Material> bank)
        {
            var map = bindings.ToDictionary(x => x.source_name, x => bank[x.key]);
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                var slots = r.sharedMaterials;
                for (int i = 0; i < slots.Length; i++)
                {
                    if (!slots[i]) throw new InvalidOperationException("Empty imported material slot on " + r.name);
                    string name = slots[i].name.Replace(" (Instance)", "");
                    if (!map.TryGetValue(name, out Material replacement)) throw new InvalidOperationException("Unmapped material " + name + " on " + r.name);
                    slots[i] = replacement;
                }
                r.sharedMaterials = slots; r.lightProbeUsage = LightProbeUsage.BlendProbes; r.reflectionProbeUsage = ReflectionProbeUsage.BlendProbes;
            }
        }
        static bool Solid(string category)
        {
            // Small merchandise is decorative by default. Architectural openings retain actual mesh collision.
            return new[] { "floor_module", "wall_module", "door_leaf", "door_frame", "gondola", "cooler", "checkout", "bottle_shelf", "clothing_rail", "clothing_rack", "clothing_display", "wall_display", "fitting_room", "coffee_equipment", "food_equipment", "clothing_accessory", "utility", "security" }.Contains(category);
        }
        static GameObject CreateItem(RetailItem item, Dictionary<string, Material> materials)
        {
            var root = new GameObject(item.id); GameObject far = null;
            try
            {
                var levels = new List<LOD>();
                for (int i = 0; i < item.lods.Length; i++)
                {
                    var lod = item.lods[i]; var model = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/" + lod.file);
                    if (!model) throw new FileNotFoundException(lod.file);
                    var copy = (GameObject)PrefabUtility.InstantiatePrefab(model); copy.transform.SetParent(root.transform, false);
                    PrefabUtility.UnpackPrefabInstance(copy, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                    var wanted = copy.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == lod.node);
                    if (!wanted) throw new InvalidOperationException("Missing LOD node " + lod.node);
                    foreach (var f in copy.GetComponentsInChildren<MeshFilter>(true))
                        if (f && f.transform != wanted && !f.transform.IsChildOf(wanted)) UnityEngine.Object.DestroyImmediate(f.gameObject);
                    copy.name = "Visual_LOD" + i; Assign(copy, item.materials, materials);
                    var renderers = copy.GetComponentsInChildren<Renderer>(true);
                    if (renderers.Length == 0) throw new InvalidOperationException("LOD has no renderer " + lod.node);
                    levels.Add(new LOD(i == 0 ? .25f : i == 1 ? .10f : .015f, renderers)); far = copy;
                }
                if (Solid(item.category) && far)
                {
                    var persistent = new GameObject("Persistent_Collision"); persistent.transform.SetParent(root.transform, false);
                    foreach (var f in far.GetComponentsInChildren<MeshFilter>(true))
                    {
                        var body = new GameObject(f.name + "_Collision"); body.transform.SetParent(persistent.transform, false);
                        body.transform.position = f.transform.position; body.transform.rotation = f.transform.rotation; body.transform.localScale = f.transform.lossyScale;
                        var collider = body.AddComponent<MeshCollider>(); collider.sharedMesh = f.sharedMesh; collider.convex = false;
                    }
                }
                var group = root.AddComponent<LODGroup>(); group.SetLODs(levels.ToArray()); group.RecalculateBounds();
                return PrefabUtility.SaveAsPrefabAsset(root, Root + "/Prefabs/" + item.id + ".prefab");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }
        static void CreateShop(RetailShop shop, Dictionary<string, GameObject> prefabs, Dictionary<string, Material> materials)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/" + shop.file);
            if (!model) throw new FileNotFoundException(shop.file);
            var copy = (GameObject)PrefabUtility.InstantiatePrefab(model);
            try
            {
                PrefabUtility.UnpackPrefabInstance(copy, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                Assign(copy, shop.materials, materials); copy.name = "Retail_" + shop.store_type;
                foreach (var p in shop.placements)
                {
                    var source = copy.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == p.node);
                    if (!source) throw new InvalidOperationException("Missing shop placement " + p.node);
                    if (string.IsNullOrEmpty(p.asset))
                    {
                        // The authored cashier cage remains separate from the merchandise.
                        // Static collision keeps players out of glazing and backbar geometry;
                        // a game can later replace the named staff door with an animated one.
                        if (new[] { "security_barrier", "staff_security_door", "checkout_extension", "premium_bottle_shelf", "atm_kiosk" }.Contains(p.role))
                            foreach (var f in source.GetComponentsInChildren<MeshFilter>(true))
                                if (f && f.sharedMesh && !f.GetComponent<Collider>())
                                {
                                    var collider = f.gameObject.AddComponent<MeshCollider>();
                                    collider.sharedMesh = f.sharedMesh; collider.convex = false;
                                }
                        continue; // Unique signs and shelf brackets remain as authored.
                    }
                    var prefab = prefabs[p.asset];
                    var visual = prefab.transform.Find("Visual_LOD0");
                    var template = visual.GetComponentsInChildren<MeshFilter>(true).First().transform;
                    // Match imported FBX bases rather than guessing a Blender-to-Unity axis mapping.
                    Matrix4x4 placement = source.localToWorldMatrix * template.localToWorldMatrix.inverse;
                    var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab); instance.transform.SetParent(copy.transform, false);
                    instance.name = p.node;
                    instance.transform.position = placement.GetColumn(3); instance.transform.rotation = placement.rotation; instance.transform.localScale = placement.lossyScale;
                    UnityEngine.Object.DestroyImmediate(source.gameObject);
                }
                // Preview illumination is deliberately editable; scene lighting/probes still need integration.
                var lightObject = new GameObject("Preview_Interior_Light"); lightObject.transform.SetParent(copy.transform, false);
                lightObject.transform.localPosition = new Vector3(0, 2.65f, 0);
                var light = lightObject.AddComponent<Light>(); light.type = LightType.Point; light.range = 18; light.intensity = 1.5f; light.color = new Color(1, .93f, .82f); light.shadows = LightShadows.None;
                PrefabUtility.SaveAsPrefabAsset(copy, Root + "/Examples/" + copy.name + ".prefab");
            }
            finally { UnityEngine.Object.DestroyImmediate(copy); }
        }
        [MenuItem("Tools/Detroit/Retail Interiors/Build Materials and Prefabs")]
        public static void Build()
        {
            if (building) return; building = true;
            try
            {
                var data = JsonUtility.FromJson<RetailCatalog>(File.ReadAllText(Root + "/Data/RetailUnityCatalog.json"));
                bool urp = GraphicsSettings.currentRenderPipeline != null;
                if (urp && GraphicsSettings.currentRenderPipeline.GetType().Name.IndexOf("Universal", StringComparison.OrdinalIgnoreCase) < 0)
                    throw new InvalidOperationException("Retail material setup supports Built-in and URP; HDRP requires its own material conversion.");
                var shader = Shader.Find(urp ? "Universal Render Pipeline/Lit" : "Standard");
                if (!shader) throw new InvalidOperationException("Lit shader unavailable in this project.");
                foreach (string folder in new[] { "Materials", "Prefabs", "Examples" }) Directory.CreateDirectory(Root + "/" + folder);
                AssetDatabase.Refresh();
                foreach (string path in Directory.GetFiles(Root + "/Textures"))
                {
                    if (path.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)) continue;
                    string assetPath = path.Replace('\\', '/');
                    var t = AssetImporter.GetAtPath(assetPath) as TextureImporter;
                    if (!t) continue;
                    string filename = Path.GetFileName(assetPath);
                    bool normal = filename.StartsWith("DRI_Normal_", StringComparison.Ordinal);
                    bool scalar = filename.StartsWith("DRI_MetallicSmoothness_", StringComparison.Ordinal) || filename.StartsWith("DRI_AO_", StringComparison.Ordinal);
                    var type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                    if (t.textureType != type || t.sRGBTexture != (!normal && !scalar) || t.maxTextureSize != 2048 || !t.mipmapEnabled || t.isReadable)
                    {
                        t.textureType = type; t.sRGBTexture = !normal && !scalar; t.maxTextureSize = 2048; t.mipmapEnabled = true;
                        t.wrapMode = TextureWrapMode.Repeat; t.alphaSource = TextureImporterAlphaSource.FromInput;
                        t.textureCompression = TextureImporterCompression.Compressed; t.isReadable = false; t.SaveAndReimport();
                    }
                }
                // Settings also apply when the FBX files existed before the editor script imported.
                foreach (string path in Directory.GetFiles(Root, "*.fbx", SearchOption.AllDirectories))
                {
                    var importer = AssetImporter.GetAtPath(path.Replace('\\', '/')) as ModelImporter;
                    if (importer && !importer.bakeAxisConversion) { importer.bakeAxisConversion = true; importer.SaveAndReimport(); }
                }
                var materials = data.materials.ToDictionary(s => s.key, s => MakeMaterial(s, shader, urp));
                var prefabs = new Dictionary<string, GameObject>();
                for (int i = 0; i < data.items.Length; i++)
                {
                    var item = data.items[i]; EditorUtility.DisplayProgressBar("Detroit retail library", item.name, (float)i / data.items.Length);
                    prefabs[item.id] = CreateItem(item, materials);
                }
                foreach (var shop in data.shops) CreateShop(shop, prefabs, materials);
                AssetDatabase.SaveAssets(); AssetDatabase.Refresh();
                Debug.Log("Created " + prefabs.Count + " retail LOD prefabs, " + materials.Count + " PBR materials and " + data.shops.Length + " furnished shop prefabs. Check player collision, lighting and transparent materials in your project.");
            }
            finally { building = false; EditorUtility.ClearProgressBar(); }
        }
    }
}
