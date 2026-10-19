using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEditor;
using Detroit.ModularHomes;
using UnityEditor.SceneManagement;

namespace ProjectHollywood.Editor
{
    public static partial class DetroitHouseholdLibraryBuilder
    {
        public const string Root = "Assets/DetroitModularHomes2026";
        public const string LibraryPath = Root + "/Generated/NeighborhoodFurnitureLibrary.asset";
        static bool building;
        static Color ColorOf(float[] values)
        { return values != null && values.Length >= 3 ? new Color(values[0], values[1], values[2], values.Length > 3 ? values[3] : 1) : Color.white; }
        static Texture2D Texture(string file)
        { return string.IsNullOrEmpty(file) ? null : LoadRequiredTexture(file); }
        static void SetTexture(Material material, string property, string file)
        { if (material.HasProperty(property) && Texture(file)) material.SetTexture(property, Texture(file)); }
        static Material MakeMaterial(MaterialSpec spec, Shader shader, HomePalette palette, int index)
        {
            string path = Root + "/Generated/Materials/" + spec.name + (palette == null ? "" : "__palette" + index) + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool create = !material; if (create) material = new Material(shader);
            material.shader = shader; material.enableInstancing = true;
            Color color = Color.white;
            string albedo = spec.base_color;
            if (palette != null && spec.role != "fixed")
            {
                float[] rgba = spec.role == "wood" ? palette.wood : spec.role == "fabric" ? palette.fabric :
                    spec.role == "paint" ? palette.paint : spec.role == "plastic" ? palette.plastic : palette.accent;
                // Light neutral albedo retains surface grain; the shared tint provides the household palette.
                color = ColorOf(rgba); albedo = "DMH_Neutral_" + spec.role + ".png";
            }
            else if (string.IsNullOrEmpty(albedo)) color = ColorOf(spec.color);
            if (material.HasProperty("_Color")) material.SetColor("_Color", color);
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            SetTexture(material, "_MainTex", albedo); SetTexture(material, "_BaseMap", albedo);
            SetTexture(material, "_BumpMap", spec.normal); SetTexture(material, "_MetallicGlossMap", spec.metallic_smoothness);
            SetTexture(material, "_OcclusionMap", spec.ao);
            if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", string.IsNullOrEmpty(spec.metallic_smoothness) ? spec.metallic : 1);
            if (material.HasProperty("_Glossiness")) material.SetFloat("_Glossiness", 1 - spec.roughness);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", string.IsNullOrEmpty(spec.metallic_smoothness) ? 1 - spec.roughness : 1);
            if (material.HasProperty("_GlossMapScale")) material.SetFloat("_GlossMapScale", 1);
            if (material.HasProperty("_BumpScale")) material.SetFloat("_BumpScale", spec.normal_strength > 0 ? spec.normal_strength : .68f);
            if (!string.IsNullOrEmpty(spec.normal)) material.EnableKeyword("_NORMALMAP");
            if (!string.IsNullOrEmpty(spec.metallic_smoothness))
            { material.EnableKeyword("_METALLICGLOSSMAP"); material.EnableKeyword("_METALLICSPECGLOSSMAP"); }
            if (!string.IsNullOrEmpty(spec.ao)) material.EnableKeyword("_OCCLUSIONMAP");
            if (spec.emission_strength > 0)
            { material.EnableKeyword("_EMISSION"); material.SetColor("_EmissionColor", new Color(1, .88f, .72f) * spec.emission_strength); }
            if(create)AssetDatabase.CreateAsset(material,path);
            EditorUtility.SetDirty(material); return material;
        }
        static Bounds ModelBounds(GameObject model)
        {
            var renderers = model.GetComponentsInChildren<Renderer>(true);
            var bounds = renderers.Length == 0 ? new Bounds(Vector3.zero, Vector3.one) : renderers[0].bounds;
            foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
            return bounds;
        }
        [MenuItem("ProjectHollywood/Detroit/Household/Rebuild Selected Furniture Library")]
        public static void Build()
        {
            if (building) return;
            building = true;
            try
            {
                var data = JsonUtility.FromJson<CatalogFile>(File.ReadAllText(Root + "/Data/NeighborhoodFurnitureCatalog.json"));
                bool urp = GraphicsSettings.currentRenderPipeline != null;
                Shader shader = urp ? Shader.Find("Universal Render Pipeline/Lit") : Shader.Find("Standard");
                if (!shader) throw new InvalidOperationException("This kit supports Built-in and URP. Convert its PBR materials explicitly for other pipelines.");
                Directory.CreateDirectory(Root + "/Generated/Materials"); Directory.CreateDirectory(Root + "/Generated/Prefabs");
                AssetDatabase.Refresh();
                ConfigureSelectedImports();
                var materials = new Dictionary<string, Material>();
                foreach (var spec in data.materials) materials[spec.name] = MakeMaterial(spec, shader, null, 0);
                for (int paletteIndex = 0; paletteIndex < data.palettes.Length; paletteIndex++)
                {
                    var palette = data.palettes[paletteIndex];
                    var names = new List<string>(); var bank = new List<Material>();
                    foreach (var spec in data.materials)
                    {
                        names.Add(spec.name);
                        bank.Add(spec.role == "fixed" ? materials[spec.name] : MakeMaterial(spec, shader, palette, paletteIndex));
                    }
                    palette.materialNames = names.ToArray(); palette.materials = bank.ToArray();
                }
                for (int itemIndex = 0; itemIndex < data.items.Length; itemIndex++)
                {
                    var item = data.items[itemIndex];
                    if(!Application.isBatchMode)EditorUtility.DisplayProgressBar("Building neighborhood furniture", item.name, (float)itemIndex / data.items.Length);
                    var root = new GameObject(item.id);
                    try
                    {
                        var levels = new List<LOD>(); GameObject last = null; Vector3 pivot = Vector3.zero;
                        for (int lod = 0; lod < item.lods.Length; lod++)
                        {
                            var model = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/" + item.lods[lod].file);
                            if (!model) throw new FileNotFoundException("Furniture model not imported: " + item.lods[lod].file);
                            var instance = (GameObject)PrefabUtility.InstantiatePrefab(model); instance.transform.SetParent(root.transform, false);
                            // Unity also synthesizes groups from FBX _LOD names. The generated
                            // furniture root owns switching, so discard those nested groups.
                            PrefabUtility.UnpackPrefabInstance(instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                            foreach (var importedGroup in instance.GetComponentsInChildren<LODGroup>(true))
                                UnityEngine.Object.DestroyImmediate(importedGroup);
                            // Four newer source entries omit the catalog node even though all three
                            // detail levels share one FBX. Select their named level explicitly too.
                            string nodeName = string.IsNullOrEmpty(item.lods[lod].node) ? item.id + "_LOD" + lod : item.lods[lod].node;
                            if (!string.IsNullOrEmpty(nodeName))
                            {
                                var wanted = Array.Find(instance.GetComponentsInChildren<Transform>(true), value => value.name == nodeName);
                                if (!wanted) throw new InvalidOperationException("Missing shared-library mesh node " + nodeName);
                                // Keep the imported axis conversion, then remove the other library props.
                                foreach (var filter in instance.GetComponentsInChildren<MeshFilter>(true))
                                    if (filter && filter.transform != wanted && !filter.transform.IsChildOf(wanted) && !wanted.IsChildOf(filter.transform))
                                        UnityEngine.Object.DestroyImmediate(filter.gameObject);
                            }
                            instance.name = "Visual_LOD" + lod;
                            if (lod == 0)
                            {
                                Bounds bounds = ModelBounds(instance);
                                item.width = bounds.size.x; item.depth = bounds.size.z; item.height = bounds.size.y;
                                pivot = new Vector3(bounds.center.x, item.mount == "wall" ? bounds.center.y : bounds.min.y, bounds.center.z);
                            }
                            instance.transform.localPosition -= pivot;
                            var renderers = instance.GetComponentsInChildren<Renderer>(true);
                            foreach (var renderer in renderers)
                            {
                                var slots = renderer.sharedMaterials;
                                for (int n = 0; n < slots.Length; n++)
                                {
                                    if (!slots[n]) continue;
                                    Material replacement;
                                    string name = slots[n].name.Replace(" (Instance)", "");
                                    if (materials.TryGetValue(name, out replacement)) slots[n] = replacement;
                                    else Debug.LogWarning("Unmapped source material " + name + " on " + item.id);
                                }
                                renderer.sharedMaterials = slots;
                                renderer.lightProbeUsage = LightProbeUsage.BlendProbes;
                                renderer.reflectionProbeUsage = ReflectionProbeUsage.BlendProbes;
                            }
                            levels.Add(new LOD(lod == 0 ? .25f : lod == 1 ? .10f : .015f, renderers)); last = instance;
                        }
                        // Separate collision stays active when visual LODs switch or cull. Actual low-detail
                        // mesh surfaces preserve open bookcase bays and gaps underneath furniture.
                        if (item.mount == "floor" && item.category != "rug" && last)
                        {
                            var physicsRoot = new GameObject("Persistent_Collision"); physicsRoot.transform.SetParent(root.transform, false);
                            foreach (var filter in last.GetComponentsInChildren<MeshFilter>(true))
                            {
                                if (!filter.sharedMesh) continue;
                                var collision = new GameObject(filter.name + "_Collision"); collision.transform.SetParent(physicsRoot.transform, false);
                                collision.transform.localPosition = root.transform.InverseTransformPoint(filter.transform.position);
                                collision.transform.localRotation = Quaternion.Inverse(root.transform.rotation) * filter.transform.rotation;
                                collision.transform.localScale = filter.transform.lossyScale;
                                var collider = collision.AddComponent<MeshCollider>(); collider.sharedMesh = filter.sharedMesh; collider.convex = false;
                            }
                        }
                        var group = root.AddComponent<LODGroup>(); group.SetLODs(levels.ToArray()); group.RecalculateBounds();
                        item.prefab = PrefabUtility.SaveAsPrefabAsset(root, Root + "/Generated/Prefabs/" + item.id + ".prefab");
                    }
                    finally { UnityEngine.Object.DestroyImmediate(root); }
                }
                var library = AssetDatabase.LoadAssetAtPath<HomeKitCatalog>(LibraryPath);
                if (!library) { library = ScriptableObject.CreateInstance<HomeKitCatalog>(); AssetDatabase.CreateAsset(library, LibraryPath); }
                library.contentVersion = data.version; library.generatorVersion = 131;
                library.furniture = data.items; library.palettes = data.palettes; library.layouts = data.room_layouts;
                EditorUtility.SetDirty(library); AssetDatabase.SaveAssets();
                ValidateLibrary();
                Debug.Log("Modular home library created: " + data.items.Length + " furniture options, " + data.palettes.Length + " palettes, " + data.room_layouts.Length + " layouts.");
            }
            finally { building = false; EditorUtility.ClearProgressBar(); }
        }
    }
}
