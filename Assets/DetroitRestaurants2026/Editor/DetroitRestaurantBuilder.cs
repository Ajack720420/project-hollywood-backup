#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Detroit.Restaurants.Editor
{
    [Serializable] public class RestaurantData { public RestaurantItem[] items; public RestaurantMaterial[] materials; public RestaurantRoom[] rooms; }
    [Serializable] public class RestaurantItem { public string id, name, category; public RestaurantLOD[] lods; }
    [Serializable] public class RestaurantLOD { public string node; public int level, triangles; }
    [Serializable] public class RestaurantMaterial { public string name, base_color, normal, emission_map, metallic_smoothness; public float[] color, emission; public float metallic, roughness, normal_strength, emission_strength; public bool transparent; }
    [Serializable] public class RestaurantRoom { public string name, file; public RestaurantPlacement[] placements; }
    [Serializable] public class RestaurantPlacement { public string node, asset, category; }

    public static class DetroitRestaurantBuilder
    {
        const string Root = "Assets/DetroitRestaurants2026";
        static Texture2D Texture(string rel, bool normal = false, bool linear = false)
        {
            if (string.IsNullOrEmpty(rel)) return null;
            string path = Root + "/" + rel;
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (!importer) throw new FileNotFoundException(path);
            bool change = importer.textureType != (normal ? TextureImporterType.NormalMap : TextureImporterType.Default) || importer.sRGBTexture != (!normal && !linear) || importer.wrapMode != TextureWrapMode.Repeat;
            if (change) { importer.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default; importer.sRGBTexture = !normal && !linear; importer.wrapMode = TextureWrapMode.Repeat; importer.SaveAndReimport(); }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
        static Color ColorOf(float[] v) { return v != null && v.Length >= 3 ? new Color(v[0], v[1], v[2], v.Length > 3 ? v[3] : 1) : Color.white; }
        static Material MakeMaterial(RestaurantMaterial s, Shader shader, bool urp)
        {
            string path = Root + "/Materials/" + s.name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
            m.shader = shader; m.shaderKeywords = Array.Empty<string>(); m.enableInstancing = true;
            var color = string.IsNullOrEmpty(s.base_color) ? ColorOf(s.color) : Color.white;
            if (s.transparent) color.a = .24f;
            m.SetColor(urp ? "_BaseColor" : "_Color", color);
            m.SetTexture(urp ? "_BaseMap" : "_MainTex", Texture(s.base_color));
            m.SetFloat("_Metallic", s.metallic);
            m.SetFloat(urp ? "_Smoothness" : "_Glossiness", 1 - s.roughness);
            var normal = Texture(s.normal, true);
            m.SetTexture("_BumpMap", normal); m.SetFloat("_BumpScale", s.normal_strength);
            if (normal) m.EnableKeyword("_NORMALMAP");
            var packed = Texture(s.metallic_smoothness, false, true);
            if (packed) { m.SetTexture("_MetallicGlossMap", packed); m.EnableKeyword("_METALLICGLOSSMAP"); m.SetFloat(urp ? "_Smoothness" : "_GlossMapScale", 1); }
            m.SetTexture("_EmissionMap", Texture(s.emission_map));
            if (s.emission_strength > 0 && ColorOf(s.emission).maxColorComponent > 0)
            {
                m.SetColor("_EmissionColor", ColorOf(s.emission) * s.emission_strength); m.EnableKeyword("_EMISSION");
            }
            if (urp)
            {
                m.SetFloat("_Surface", s.transparent ? 1 : 0); m.SetFloat("_Blend", 0);
                m.SetFloat("_SrcBlend", (float)(s.transparent ? BlendMode.SrcAlpha : BlendMode.One)); m.SetFloat("_DstBlend", (float)(s.transparent ? BlendMode.OneMinusSrcAlpha : BlendMode.Zero)); m.SetFloat("_ZWrite", s.transparent ? 0 : 1);
                if (s.transparent) m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            }
            else
            {
                m.SetFloat("_Mode", s.transparent ? 3 : 0); m.SetFloat("_SrcBlend", (float)BlendMode.One); m.SetFloat("_DstBlend", (float)(s.transparent ? BlendMode.OneMinusSrcAlpha : BlendMode.Zero)); m.SetFloat("_ZWrite", s.transparent ? 0 : 1);
                if (s.transparent) m.EnableKeyword("_ALPHAPREMULTIPLY_ON");
            }
            m.SetOverrideTag("RenderType", s.transparent ? "Transparent" : "Opaque"); m.renderQueue = s.transparent ? 3000 : -1; m.SetShaderPassEnabled("ShadowCaster", !s.transparent);
            EditorUtility.SetDirty(m); return m;
        }
        static void Assign(GameObject root, Dictionary<string, Material> bank)
        {
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                r.sharedMaterials = r.sharedMaterials.Select(m => {
                    if (!m || !bank.TryGetValue(m.name.Replace(" (Instance)", ""), out var replacement)) throw new InvalidOperationException("Unmapped restaurant material on " + r.name + ": " + (m ? m.name : "empty slot"));
                    return replacement;
                }).ToArray();
            }
        }
        static bool Solid(string category) { return new[] { "seating", "table", "architecture", "counter", "service", "kitchen" }.Contains(category); }
        static void Collision(GameObject root, Transform parent)
        {
            foreach (var f in root.GetComponentsInChildren<MeshFilter>(true))
            {
                var o = new GameObject(f.name + "_Collider"); o.transform.SetParent(parent, false); o.transform.position = f.transform.position; o.transform.rotation = f.transform.rotation; o.transform.localScale = f.transform.lossyScale;
                var collider = o.AddComponent<MeshCollider>(); collider.sharedMesh = f.sharedMesh; collider.convex = false;
            }
        }
        static GameObject MakeItem(RestaurantItem item, GameObject library, Dictionary<string, Material> bank)
        {
            var root = new GameObject(item.id);
            try
            {
                var levels = new List<LOD>(); GameObject far = null;
                foreach (var lod in item.lods)
                {
                    // Retain the imported model's coordinate basis around the selected node.
                    var visual = (GameObject)PrefabUtility.InstantiatePrefab(library); visual.transform.SetParent(root.transform, false); PrefabUtility.UnpackPrefabInstance(visual, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                    var wanted = visual.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == lod.node);
                    if (!wanted) throw new InvalidOperationException("Missing LOD node " + lod.node);
                    foreach (var f in visual.GetComponentsInChildren<MeshFilter>(true)) if (f.transform != wanted && !f.transform.IsChildOf(wanted)) UnityEngine.Object.DestroyImmediate(f.gameObject);
                    visual.name = "Visual_LOD" + lod.level; Assign(visual, bank); levels.Add(new LOD(lod.level == 0 ? .25f : lod.level == 1 ? .10f : .012f, visual.GetComponentsInChildren<Renderer>(true))); far = visual;
                }
                if (Solid(item.category) && far) { var persistent = new GameObject("Persistent_Static_Collision"); persistent.transform.SetParent(root.transform, false); Collision(far, persistent.transform); }
                var group = root.AddComponent<LODGroup>(); group.SetLODs(levels.ToArray()); group.RecalculateBounds();
                return PrefabUtility.SaveAsPrefabAsset(root, Root + "/Prefabs/" + item.id + ".prefab");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }
        static void MakeRoom(RestaurantRoom room, Dictionary<string, GameObject> prefabs, Dictionary<string, Material> bank)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/" + room.file);
            if (!model) throw new FileNotFoundException(room.file);
            var copy = (GameObject)PrefabUtility.InstantiatePrefab(model); PrefabUtility.UnpackPrefabInstance(copy, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            try
            {
                Assign(copy, bank); copy.name = room.name;
                foreach (var p in room.placements)
                {
                    var source = copy.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == p.node);
                    if (!source) throw new InvalidOperationException("Missing room node " + p.node);
                    if (string.IsNullOrEmpty(p.asset))
                    {
                        if (p.node.Contains("Floor") || p.node.Contains("Ceiling") || p.node.Contains("Partition") || p.node.Contains("Entry_Header") || p.node.Contains("Odd_Side"))
                            foreach (var f in source.GetComponentsInChildren<MeshFilter>(true)) { var c = f.gameObject.AddComponent<MeshCollider>(); c.sharedMesh = f.sharedMesh; c.convex = false; }
                        continue;
                    }
                    var prefab = prefabs[p.asset]; var template = prefab.transform.Find("Visual_LOD0").GetComponentsInChildren<MeshFilter>(true).First().transform;
                    Matrix4x4 placement = source.localToWorldMatrix * template.localToWorldMatrix.inverse;
                    var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab); instance.transform.SetParent(copy.transform, false); instance.name = p.node; instance.transform.position = placement.GetColumn(3); instance.transform.rotation = placement.rotation; instance.transform.localScale = placement.lossyScale;
                    UnityEngine.Object.DestroyImmediate(source.gameObject);
                }
                PrefabUtility.SaveAsPrefabAsset(copy, Root + "/Examples/" + room.name + ".prefab");
            }
            finally { UnityEngine.Object.DestroyImmediate(copy); }
        }
        [MenuItem("Tools/Detroit/Restaurants/Build Materials and Prefabs")]
        public static void Build()
        {
            try
            {
                var pipeline = GraphicsSettings.currentRenderPipeline; bool urp = pipeline && pipeline.GetType().Name.Contains("Universal");
                if (pipeline && !urp) throw new InvalidOperationException("Restaurant materials support Built-in and URP. HDRP needs conversion.");
                var shader = Shader.Find(urp ? "Universal Render Pipeline/Lit" : "Standard"); if (!shader) throw new InvalidOperationException("Required material shader is unavailable.");
                foreach (string folder in new[] { "Materials", "Prefabs", "Examples" }) Directory.CreateDirectory(Root + "/" + folder);
                AssetDatabase.Refresh(); var data = JsonUtility.FromJson<RestaurantData>(File.ReadAllText(Root + "/RestaurantBindings.json"));
                foreach (var path in new[] { "Models/Restaurant_Modular_Library.fbx" }.Concat(data.rooms.Select(r => r.file)))
                {
                    var importer = AssetImporter.GetAtPath(Root + "/" + path) as ModelImporter; if (!importer) throw new FileNotFoundException(path);
                    importer.importAnimation = false; importer.addCollider = false; importer.isReadable = false; importer.generateSecondaryUV = false; importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard; importer.SaveAndReimport();
                }
                var bank = data.materials.ToDictionary(m => m.name, m => MakeMaterial(m, shader, urp));
                var library = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/Models/Restaurant_Modular_Library.fbx");
                var prefabs = new Dictionary<string, GameObject>();
                for (int i = 0; i < data.items.Length; i++) { EditorUtility.DisplayProgressBar("Restaurant interiors", data.items[i].name, (float)i / data.items.Length); prefabs[data.items[i].id] = MakeItem(data.items[i], library, bank); }
                foreach (var room in data.rooms) MakeRoom(room, prefabs, bank);
                AssetDatabase.SaveAssets(); AssetDatabase.Refresh(); Debug.Log("Restaurant setup created " + prefabs.Count + " modular LOD prefabs and " + data.rooms.Length + " furnished restaurant prefabs. Check lighting, player collision and performance in your game.");
            }
            finally { EditorUtility.ClearProgressBar(); }
        }
    }
}
#endif
