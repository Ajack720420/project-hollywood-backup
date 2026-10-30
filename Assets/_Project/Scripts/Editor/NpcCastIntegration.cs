#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Motion;
using ProjectHollywood.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor
{
    /// <summary>Imports the 2026 CC4 crowd exports, creates game-rig visuals and wires the cast into DetroitNeighborhood.</summary>
    public static class NpcCastIntegration
    {
        public const string Root = "Assets/_Project/Characters/NpcCast";
        public const string ManifestPath = Root + "/ImportManifest.json";
        public const string PrefabFolder = Root + "/Prefabs";
        public const string ScenePath = "Assets/_Project/Scenes/DetroitNeighborhood.unity";

        [Serializable] private sealed class Manifest { public Export[] exports; }
        [Serializable] private sealed class Export
        {
            public string name, fbxPath;
            public bool isLodGroup;
            public MaterialInfo[] materials;
            public MeshBinding[] meshBindings;
        }
        [Serializable] private sealed class MaterialInfo
        {
            public string materialName, materialType;
            public string baseColor, normal, ao, metallicAlpha, metallic, roughness, opacity;
            public string baseColorName, normalName, aoName, metallicAlphaName, metallicName, roughnessName, opacityName;
            public bool alphaClip, transparent;
        }
        [Serializable] private sealed class MeshBinding { public string meshName; public string[] materialNames; }

        private static Manifest ReadManifest()
        {
            var asset = AssetDatabase.LoadAssetAtPath<TextAsset>(ManifestPath);
            if (!asset) throw new FileNotFoundException("NPC cast import manifest not found", ManifestPath);
            var manifest = JsonUtility.FromJson<Manifest>(asset.text);
            if (manifest?.exports == null || manifest.exports.Length == 0) throw new InvalidDataException("NPC cast import manifest is empty");
            return manifest;
        }

        [MenuItem("Tools/Project Hollywood/Import Finished NPC Cast")]
        public static void ImportFinishedCast()
        {
            var manifest = ReadManifest();
            ConfigureFbxImports(manifest);
            ConfigureSourceTextures(manifest);
            CreateMaterials(manifest);

            // The two Malik exports replace the first two player choices. Nia and Ice Spice remain selectable.
            CC4Survivors.Import();
            CC4Survivors.BuildRigs();
            CC4Survivors.Bake();
            CC4Survivors.BuildVisual();
            CC4Survivors.InstallInPlayer();

            CreateNpcVisuals(manifest);
            BakeNpcPacks(manifest);
            WireDetroitNeighborhood(manifest);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[NPC cast] Imported nine final CC4 exports, installed the two Malik playable looks, baked their and their NPC motion packs, and wired DetroitNeighborhood.");
        }

        private static void ConfigureFbxImports(Manifest manifest)
        {
            foreach (var export in manifest.exports)
            {
                if (!(AssetImporter.GetAtPath(export.fbxPath) is ModelImporter model))
                    throw new InvalidOperationException("FBX did not import: " + export.fbxPath);
                model.animationType = ModelImporterAnimationType.Generic;
                model.avatarSetup = ModelImporterAvatarSetup.NoAvatar;
                model.importAnimation = false;
                model.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
                model.materialLocation = ModelImporterMaterialLocation.External;
                model.importBlendShapes = false;
                model.importCameras = model.importLights = false;
                model.optimizeGameObjects = false;
                model.SaveAndReimport();
            }
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        }

        private static void ConfigureSourceTextures(Manifest manifest)
        {
            foreach (var export in manifest.exports)
            foreach (var material in export.materials)
            {
                int size = TextureSize(export.name);
                SetTexture(material.baseColor, TextureImporterType.Default, true, size);
                SetTexture(material.normal, TextureImporterType.NormalMap, false, size);
                SetTexture(material.ao, TextureImporterType.Default, false, size);
                SetTexture(material.metallicAlpha, TextureImporterType.Default, false, size);
                SetTexture(material.metallic, TextureImporterType.Default, false, size);
                SetTexture(material.roughness, TextureImporterType.Default, false, size);
                SetTexture(material.opacity, TextureImporterType.Default, true, size);
                SetExtractedTexture(export, material.baseColorName, TextureImporterType.Default, true, size);
                SetExtractedTexture(export, material.normalName, TextureImporterType.NormalMap, false, size);
                SetExtractedTexture(export, material.aoName, TextureImporterType.Default, false, size);
                SetExtractedTexture(export, material.metallicAlphaName, TextureImporterType.Default, false, size);
                SetExtractedTexture(export, material.metallicName, TextureImporterType.Default, false, size);
                SetExtractedTexture(export, material.roughnessName, TextureImporterType.Default, false, size);
                SetExtractedTexture(export, material.opacityName, TextureImporterType.Default, true, size);
            }
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        }

        private static string ExtractedTexturePath(Export export, string textureName)
        {
            if (string.IsNullOrEmpty(textureName)) return null;
            string directory = Path.GetDirectoryName(export.fbxPath).Replace('\\', '/');
            string modelName = Path.GetFileNameWithoutExtension(export.fbxPath);
            return $"{directory}/{modelName}.fbm/{textureName}";
        }

        /// <summary>
        /// Texture size for an export: the two Malik looks are playable survivors and get the survivors' 1024; the
        /// background cast gets 512. At 2048 the nine exports held ~1.2 GB of textures, more than a 2 GB integrated GPU
        /// has for the whole match.
        /// </summary>
        public static int TextureSize(string exportName) => exportName.StartsWith("Malik_", StringComparison.Ordinal) ? 1024 : 512;

        private static void SetExtractedTexture(Export export, string textureName, TextureImporterType type, bool srgb, int size) =>
            SetTexture(ExtractedTexturePath(export, textureName), type, srgb, size);

        private static void SetTexture(string path, TextureImporterType type, bool srgb, int size)
        {
            if (string.IsNullOrEmpty(path) || !(AssetImporter.GetAtPath(path) is TextureImporter texture)) return;
            texture.textureType = type;
            texture.sRGBTexture = srgb;
            texture.mipmapEnabled = true;
            texture.maxTextureSize = size;
            texture.textureCompression = TextureImporterCompression.CompressedHQ;
            texture.anisoLevel = 2;
            texture.SaveAndReimport();
        }

        private static string Safe(string name)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            return name.Replace('/', '_').Replace('\\', '_');
        }

        private static string MaterialPath(Export export, MaterialInfo material) =>
            $"{Root}/Materials/{export.name}/{Safe(material.materialName)}.mat";

        private static Texture2D EmbeddedTexture(Export export, string textureName)
        {
            if (string.IsNullOrEmpty(textureName)) return null;
            var extracted = AssetDatabase.LoadAssetAtPath<Texture2D>(ExtractedTexturePath(export, textureName));
            if (extracted) return extracted;
            string target = Path.GetFileNameWithoutExtension(textureName);
            var textures = AssetDatabase.LoadAllAssetsAtPath(export.fbxPath).OfType<Texture2D>().ToArray();
            return textures.FirstOrDefault(t => string.Equals(t.name, target, StringComparison.OrdinalIgnoreCase))
                ?? textures.FirstOrDefault(t => t.name.EndsWith(target, StringComparison.OrdinalIgnoreCase));
        }

        private static Texture2D MaterialTexture(Export export, MaterialInfo material, string map)
        {
            string path = map switch
            {
                "baseColor" => material.baseColor, "normal" => material.normal, "ao" => material.ao,
                "metallicAlpha" => material.metallicAlpha, "metallic" => material.metallic,
                "roughness" => material.roughness, "opacity" => material.opacity, _ => null,
            };
            var texture = string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (texture) return texture;
            string name = map switch
            {
                "baseColor" => material.baseColorName, "normal" => material.normalName, "ao" => material.aoName,
                "metallicAlpha" => material.metallicAlphaName, "metallic" => material.metallicName,
                "roughness" => material.roughnessName, "opacity" => material.opacityName, _ => null,
            };
            return EmbeddedTexture(export, name);
        }

        private static void CreateMaterials(Manifest manifest)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            if (!shader) throw new InvalidOperationException("URP Lit shader could not be found");
            foreach (var export in manifest.exports)
            foreach (var info in export.materials)
            {
                string path = MaterialPath(export, info);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                var material = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (!material)
                {
                    material = new Material(shader) { name = Safe(info.materialName) };
                    AssetDatabase.CreateAsset(material, path);
                }
                material.shader = shader;
                material.SetTexture("_BaseMap", MaterialTexture(export, info, "baseColor"));
                material.SetColor("_BaseColor", Color.white);
                var normal = MaterialTexture(export, info, "normal");
                material.SetTexture("_BumpMap", normal);
                material.SetFloat("_BumpScale", 1f);
                if (normal) material.EnableKeyword("_NORMALMAP"); else material.DisableKeyword("_NORMALMAP");
                var metallic = MaterialTexture(export, info, "metallicAlpha") ?? MaterialTexture(export, info, "metallic");
                material.SetTexture("_MetallicGlossMap", metallic);
                material.SetFloat("_Metallic", metallic ? .25f : 0f);
                material.SetFloat("_Smoothness", .42f);
                material.SetFloat("_SmoothnessTextureChannel", 0f);
                if (metallic) material.EnableKeyword("_METALLICSPECGLOSSMAP"); else material.DisableKeyword("_METALLICSPECGLOSSMAP");
                var ao = MaterialTexture(export, info, "ao");
                material.SetTexture("_OcclusionMap", ao);
                material.SetFloat("_OcclusionStrength", ao ? .8f : 0f);
                if (ao) material.EnableKeyword("_OCCLUSIONMAP"); else material.DisableKeyword("_OCCLUSIONMAP");
                ConfigureAlpha(material, info);
                EditorUtility.SetDirty(material);
            }
            AssetDatabase.SaveAssets();
        }

        private static void ConfigureAlpha(Material material, MaterialInfo info)
        {
            material.SetFloat("_AlphaClip", info.alphaClip ? 1f : 0f);
            if (info.alphaClip)
            {
                material.SetFloat("_Cutoff", .34f);
                material.EnableKeyword("_ALPHATEST_ON");
                material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
            }
            else material.DisableKeyword("_ALPHATEST_ON");

            if (info.transparent)
            {
                material.SetFloat("_Surface", 1f);
                material.SetFloat("_Blend", 0f);
                material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                material.SetFloat("_ZWrite", 0f);
                material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            }
            else
            {
                material.SetFloat("_Surface", 0f);
                material.SetFloat("_ZWrite", 1f);
                material.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                if (!info.alphaClip) material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Geometry;
            }
        }

        private static string NpcPrefabPath(string exportName) => $"{PrefabFolder}/{exportName}.prefab";

        public static string PackName(string exportName) => exportName switch
        {
            "Malik_RetailStaff_LODGroup" => "CC4MalikRetailStaff",
            "Malik_Shopper_LODGroup" => "CC4MalikShopper",
            "Imani_ClubDancer_LODGroup" => "CC4ImaniClubDancer",
            _ => "CC4" + exportName.Replace("_LODGroup", "").Replace("_", ""),
        };

        public static string VisualPath(string exportName) => exportName switch
        {
            "Malik_RetailStaff_LODGroup" => CC4Survivors.RigPath("MalikRetailStaff"),
            "Malik_Shopper_LODGroup" => CC4Survivors.RigPath("MalikShopper"),
            _ => NpcPrefabPath(exportName),
        };

        private static void CreateNpcVisuals(Manifest manifest)
        {
            Directory.CreateDirectory(PrefabFolder);
            foreach (var export in manifest.exports.Where(e => !e.name.StartsWith("Malik_", StringComparison.Ordinal)))
            {
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(export.fbxPath);
                if (!model) throw new InvalidOperationException("Imported character model is missing: " + export.fbxPath);
                var go = (GameObject)PrefabUtility.InstantiatePrefab(model);
                if (PrefabUtility.IsPartOfPrefabInstance(go)) PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                go.name = export.name + "_Rig";
                AssignMaterials(go, export);
                RenameBones(go);
                if (export.isLodGroup) ConfigureLods(go);
                PrefabUtility.SaveAsPrefabAsset(go, NpcPrefabPath(export.name));
                Object.DestroyImmediate(go);
            }
            AssetDatabase.SaveAssets();
        }

        private static void AssignMaterials(GameObject go, Export export)
        {
            var library = export.materials.ToDictionary(m => m.materialName,
                m => AssetDatabase.LoadAssetAtPath<Material>(MaterialPath(export, m)), StringComparer.OrdinalIgnoreCase);
            var bindings = export.meshBindings.ToDictionary(b => b.meshName, b => b.materialNames, StringComparer.OrdinalIgnoreCase);
            foreach (var renderer in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                string meshName = renderer.sharedMesh ? renderer.sharedMesh.name : renderer.name;
                if (!bindings.TryGetValue(meshName, out var names))
                {
                    var match = bindings.Keys.FirstOrDefault(k => meshName.IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0 || renderer.name.IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0);
                    if (match != null) names = bindings[match];
                }
                if (names == null) throw new InvalidOperationException($"No material mapping for {export.name}/{meshName}");
                var materials = names.Select(n => library.TryGetValue(n, out var m) ? m : null).ToArray();
                if (materials.Any(m => !m)) throw new InvalidOperationException($"Missing imported materials for {export.name}/{meshName}: " + string.Join(", ", names));
                renderer.sharedMaterials = materials;
                renderer.updateWhenOffscreen = false;
            }
        }

        private static void RenameBones(GameObject root)
        {
            var map = CC4Survivors.BoneNames();
            foreach (var bone in root.GetComponentsInChildren<Transform>(true))
                if (map.TryGetValue(bone.name, out var name)) bone.name = name;
        }

        private static void ConfigureLods(GameObject root)
        {
            var renderers = root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            SkinnedMeshRenderer[] At(int lod) => renderers.Where(r => r.name.EndsWith("LOD" + lod, StringComparison.OrdinalIgnoreCase)).ToArray();
            var lod0 = At(0); var lod1 = At(1); var lod2 = At(2);
            if (lod0.Length == 0 || lod1.Length == 0 || lod2.Length == 0)
                throw new InvalidOperationException($"LODGroup export {root.name} did not import three renderers ({lod0.Length}/{lod1.Length}/{lod2.Length})");
            var group = root.GetComponent<LODGroup>() ?? root.AddComponent<LODGroup>();
            group.fadeMode = LODFadeMode.None;
            group.SetLODs(new[] { new LOD(.42f, lod0), new LOD(.16f, lod1), new LOD(.012f, lod2) });
            group.RecalculateBounds();
        }

        private static void BakeNpcPacks(Manifest manifest)
        {
            var rigs = manifest.exports.Where(e => !e.name.StartsWith("Malik_", StringComparison.Ordinal))
                .Select(e => new MotionBake.RigSpec { name = PackName(e.name), modelPath = NpcPrefabPath(e.name) }).ToArray();
            MotionBake.BakeRigs(rigs);
        }

        private static void WireDetroitNeighborhood(Manifest manifest)
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var assignments = new Dictionary<string, (string export, NpcActivity[] activities)>
            {
                ["Wal-Debt cashier (ambient)"] = ("Malik_RetailStaff_LODGroup", new[] { NpcActivity.Talk, NpcActivity.Idle }),
                ["Combover customer 1 (ambient, seated)"] = ("Imani_Shopper", new[] { NpcActivity.SeatedTalk }),
                ["Combover customer 2 (ambient, seated)"] = ("Malik_Shopper_LODGroup", new[] { NpcActivity.SeatedTalk }),
                ["Combover cashier (ambient)"] = ("Nadia_FastFoodStaff", new[] { NpcActivity.Talk, NpcActivity.Idle }),
                ["Wal-Debt shopper on the phone (ambient)"] = ("Nadia_RetailStaff", new[] { NpcActivity.Talk, NpcActivity.Phone, NpcActivity.Idle }),
            };
            var npcs = Object.FindObjectsByType<AmbientNpc>(FindObjectsSortMode.None);
            foreach (var npc in npcs)
            {
                if (!assignments.TryGetValue(npc.gameObject.name, out var assignment)) continue;
                SetNpc(npc, VisualPath(assignment.export), PackName(assignment.export), assignment.activities);
            }
            foreach (string expected in assignments.Keys)
                if (!npcs.Any(n => n.gameObject.name == expected)) throw new InvalidOperationException("Expected scene NPC not found: " + expected);

            const string extensionRootName = "Imported character NPC cast (added)";
            var previous = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true))
                .FirstOrDefault(t => t.name == extensionRootName);
            if (previous) Object.DestroyImmediate(previous.gameObject);
            var extension = new GameObject(extensionRootName);
            var existingCastRoot = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true))
                .FirstOrDefault(t => t.name == "Ambient staff and customers (local presentation, no collision)");
            if (existingCastRoot) extension.transform.SetParent(existingCastRoot, false);

            // The game map's named dance floor and north booths are the placement anchors.
            AddNpc(extension.transform, "Imani - club dancer", "Imani_ClubDancer_LODGroup", new[] { NpcActivity.Dance }, new Vector3(-2f, -7.12f, 167f), 180f);
            AddNpc(extension.transform, "Lucia - club dancer", "Lucia_ClubDancer_V2", new[] { NpcActivity.Dance }, new Vector3(.2f, -7.12f, 167f), 180f);
            AddNpc(extension.transform, "Sora - club dancer", "Sora_ClubDancer_V2", new[] { NpcActivity.Dance }, new Vector3(2.4f, -7.12f, 167f), 180f);
            AddNpc(extension.transform, "Madison - club guest", "Madison_ClubDancer_V1", new[] { NpcActivity.Talk, NpcActivity.Phone, NpcActivity.Idle }, new Vector3(16.5f, -6.18f, 153f), 90f);
            AddNpc(extension.transform, "Aubree - former survivor, now NPC", "Aubs", new[] { NpcActivity.Talk, NpcActivity.Idle }, new Vector3(18.2f, -6.18f, 153f), 90f);
            AddNpc(extension.transform, "Jalen - former survivor, now NPC", "Jalen", new[] { NpcActivity.Talk, NpcActivity.Phone, NpcActivity.Idle }, new Vector3(19.9f, -6.18f, 153f), 90f);

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Could not save " + ScenePath);
        }

        private static void SetNpc(AmbientNpc npc, string visualPath, string pack, NpcActivity[] activities)
        {
            var visual = AssetDatabase.LoadAssetAtPath<GameObject>(visualPath);
            if (!visual) throw new InvalidOperationException("NPC visual prefab missing: " + visualPath);
            npc.visualPrefab = visual;
            npc.motionPack = pack;
            npc.preserveMaterials = true;
            npc.activities = activities;
            EditorUtility.SetDirty(npc);
        }

        [MenuItem("Tools/Project Hollywood/Add More Party NPCs")]
        public static void AddMorePartyNpcs()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            const string parentName = "Ambient staff and customers (local presentation, no collision)";
            const string groupName = "Additional party crowd (added)";
            var parent = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true))
                .FirstOrDefault(t => t.name == parentName);
            if (!parent) throw new InvalidOperationException("Ambient NPC parent not found: " + parentName);

            var oldGroup = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true))
                .FirstOrDefault(t => t.name == groupName);
            if (oldGroup) Object.DestroyImmediate(oldGroup.gameObject);
            var group = new GameObject(groupName);
            group.transform.SetParent(parent, false);

            // One distinct finished look per added guest: two Black men, two Black women, and two additional women.
            // The named mansion/pool spots are clear floor points from the level's item-placement survey.
            AddNpc(group.transform, "Devon - forecourt security", "Malik_RetailStaff_LODGroup",
                new[] { NpcActivity.Talk, NpcActivity.Idle }, new Vector3(8f, .05f, 80f), 180f, 41, 8.5f, 1.03f);
            AddNpc(group.transform, "Jordan - pool party guest", "Malik_Shopper_LODGroup",
                new[] { NpcActivity.Talk, NpcActivity.Phone, NpcActivity.Idle }, new Vector3(58.6f, .05f, 110f), 250f, 53, 9.5f, 1.02f);
            AddNpc(group.transform, "Kaliyah - mansion lounge guest", "Imani_Shopper",
                new[] { NpcActivity.Talk, NpcActivity.Phone, NpcActivity.Idle }, new Vector3(-21f, .3f, 123.4f), 90f, 67, 10.5f, 1f);
            AddNpc(group.transform, "Nadia - party caterer", "Nadia_FastFoodStaff",
                new[] { NpcActivity.Talk, NpcActivity.Idle }, new Vector3(21.5f, .3f, 115.5f), 270f, 79, 8f, 1.01f);
            AddNpc(group.transform, "Valentina - poolside guest", "Lucia_ClubDancer_V2",
                new[] { NpcActivity.Talk, NpcActivity.Phone, NpcActivity.Idle }, new Vector3(63.3f, .05f, 128f), 180f, 83, 9f, 1f);
            AddNpc(group.transform, "Madison - east garden guest", "Madison_ClubDancer_V1",
                new[] { NpcActivity.Talk, NpcActivity.Phone, NpcActivity.Idle }, new Vector3(48f, .05f, 126f), 270f, 97, 11f, 1.01f);

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Could not save " + ScenePath);
            Debug.Log("[NPC cast] Added six more party NPCs across the mansion, pool and lawn.");
        }

        private static void AddNpc(Transform parent, string name, string exportName, NpcActivity[] activities, Vector3 position, float yaw,
            int seed = 1, float segmentSeconds = 11f, float scale = 1f)
        {
            string visualPath, pack;
            if (exportName == "Aubs" || exportName == "Jalen")
            {
                visualPath = CC4Survivors.RigPath(exportName);
                pack = CC4Survivors.PackName(exportName);
            }
            else
            {
                visualPath = VisualPath(exportName);
                pack = PackName(exportName);
            }
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(position, Quaternion.Euler(0, yaw, 0));
            var npc = go.AddComponent<AmbientNpc>();
            SetNpc(npc, visualPath, pack, activities);
            npc.seed = seed;
            npc.segmentSeconds = segmentSeconds;
            go.transform.localScale = Vector3.one * scale;
        }
    }
}
#endif
