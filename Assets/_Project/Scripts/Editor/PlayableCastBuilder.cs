#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ProjectHollywood.Motion;
using ProjectHollywood.Player;
using ProjectHollywood.Gameplay;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor
{
    internal sealed class PlayableCastTextureImport : AssetPostprocessor
    {
        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(PlayableCastBuilder.Root + "/Source/", StringComparison.Ordinal)) return;
            var importer = (TextureImporter)assetImporter;
            importer.maxTextureSize = 1024;
            importer.textureCompression = TextureImporterCompression.Compressed;
            string name = Path.GetFileNameWithoutExtension(assetPath).ToLowerInvariant();
            bool normal = name.Contains("normal");
            if (normal) importer.textureType = TextureImporterType.NormalMap;
            if (normal || name.Contains("roughness") || name.Contains("metallic") || name.EndsWith("_ao")) importer.sRGBTexture = false;
        }
    }

    /// <summary>Converts the finished CC4 exports to game rigs, then builds a reviewable shared survivor visual.</summary>
    public static class PlayableCastBuilder
    {
        public const string Root = "Assets/_Project/Characters/PlayableCast20261111";
        public const string Candidate = Root + "/SurvivorVisual_Candidate.prefab";
        private static readonly string[] Exports = {
            "Andre_Kincaid_OutfitV2", "Darius_Cole_OutfitV2", "Party_Guest_Black_Glam_01", "Party_Guest_Black_Glam_02",
            "Party_Guest_Black_Glam_03", "Party_Guest_Black_Glam_04", "Party_Guest_Black_Glam_05", "Party_Guest_Black_Glam_05_HairV2",
            "Party_Guest_Black_Glam_06", "Party_Guest_Black_Glam_06_HairV2", "Party_Guest_Black_Glam_07", "Party_Guest_Black_Glam_08",
            "Party_Guest_EastAsian_Glam_10", "Party_Guest_Glam", "Party_Guest_Man", "Party_Guest_Man_OutfitV2",
            "Party_Guest_White_Chad_11", "Party_Guest_White_Chad_12", "Party_Guest_White_Glam_09", "Maya_Brooks"
        };
        private static readonly (string key, string display, string path, string pack)[] Existing = {
            ("Aubs", "Aubree", CC4Survivors.Root + "/Aubs/Aubs_Rig.prefab", "CC4Aubs"),
            ("Jalen", "Jalen", CC4Survivors.Root + "/Jalen/Jalen_Rig.prefab", "CC4Jalen"),
            ("ImaniClubDancer", "Imani (Club)", NpcCastIntegration.PrefabFolder + "/Imani_ClubDancer_LODGroup.prefab", "CC4ImaniClubDancer"),
            ("ImaniShopper", "Imani (Shopper)", NpcCastIntegration.PrefabFolder + "/Imani_Shopper.prefab", "CC4ImaniShopper"),
            ("LuciaClubDancerV2", "Lucia", NpcCastIntegration.PrefabFolder + "/Lucia_ClubDancer_V2.prefab", "CC4LuciaClubDancerV2"),
            ("MadisonClubDancerV1", "Madison", NpcCastIntegration.PrefabFolder + "/Madison_ClubDancer_V1.prefab", "CC4MadisonClubDancerV1"),
            ("NadiaFastFoodStaff", "Nadia (Fast Food)", NpcCastIntegration.PrefabFolder + "/Nadia_FastFoodStaff.prefab", "CC4NadiaFastFoodStaff"),
            ("NadiaRetailStaff", "Nadia (Retail)", NpcCastIntegration.PrefabFolder + "/Nadia_RetailStaff.prefab", "CC4NadiaRetailStaff"),
            ("SoraClubDancerV2", "Sora", NpcCastIntegration.PrefabFolder + "/Sora_ClubDancer_V2.prefab", "CC4SoraClubDancerV2")
        };
        private static string Model(string key) => key == "Maya_Brooks" ? "Assets/_Project/Characters/NpcCast/Source/Maya_Brooks.fbx" : $"{Root}/Source/{key}/{key}.fbx";
        private static string Rig(string key) => $"{Root}/Rigs/{key}.prefab";
        private static string Pack(string key) => "CC4Playable" + key.Replace("_", "");
        private static string Display(string key) => key switch {
            "Andre_Kincaid_OutfitV2" => "Andre Kincaid", "Darius_Cole_OutfitV2" => "Darius Cole", "Maya_Brooks" => "Maya Brooks",
            "Party_Guest_EastAsian_Glam_10" => "East Asian Guest", "Party_Guest_White_Chad_11" => "Party Guest 11",
            "Party_Guest_White_Chad_12" => "Party Guest 12", "Party_Guest_White_Glam_09" => "Party Guest 09",
            "Party_Guest_Glam" => "Sanaa Robinson", "Party_Guest_Man" => "Party Guest", "Party_Guest_Man_OutfitV2" => "Party Guest (Alt)",
            _ => key.Replace("Party_Guest_Black_Glam_", "Glam Guest ").Replace("_HairV2", " (Alt Hair)")
        };

        public static void Prepare()
        {
            Directory.CreateDirectory(Root + "/Rigs"); Directory.CreateDirectory(Root + "/Materials");
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            foreach (string key in Exports)
            {
                string path = Model(key);
                if (!(AssetImporter.GetAtPath(path) is ModelImporter model)) throw new FileNotFoundException("CC4 export not imported", path);
                // The final look copies only meshes and bones, so source animation, cameras and lights do not enter the
                // player prefab. Keep already-compatible imports intact to avoid a second large FBX cache on disk.
                bool needsReimport = model.animationType != ModelImporterAnimationType.Generic || model.optimizeGameObjects ||
                    model.materialImportMode != ModelImporterMaterialImportMode.ImportViaMaterialDescription;
                if (needsReimport)
                {
                    model.animationType = ModelImporterAnimationType.Generic; model.avatarSetup = ModelImporterAvatarSetup.NoAvatar;
                    model.importAnimation = false; model.optimizeGameObjects = false; model.importCameras = false; model.importLights = false;
                    model.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription; model.SaveAndReimport();
                }
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (!prefab) throw new InvalidOperationException("Missing imported model " + path);
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                try
                {
                    if (PrefabUtility.IsPartOfPrefabInstance(go)) PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                    var map = CC4Survivors.BoneNames();
                    foreach (var bone in go.GetComponentsInChildren<Transform>(true)) if (map.TryGetValue(bone.name, out var renamed)) bone.name = renamed;
                    var renderers = go.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                    if (renderers.Length == 0) throw new InvalidOperationException("No skinned meshes in " + key);
                    foreach (var r in renderers) r.sharedMaterials = r.sharedMaterials.Select(m => ConvertMaterial(key, m)).ToArray();
                    PrefabUtility.SaveAsPrefabAsset(go, Rig(key));
                    Debug.Log($"[PlayableCast] prepared {key}: {renderers.Length} meshes");
                }
                finally { Object.DestroyImmediate(go); }
            }
            AssetDatabase.SaveAssets(); AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            MotionBake.BakeRigs(Exports.Select(key => new MotionBake.RigSpec { name = Pack(key), modelPath = Rig(key) }).ToArray());
            string report = File.ReadAllText("Temp/motion_bake_report_rigs.txt");
            if (report.Contains("[MotionBake] FAILED")) throw new InvalidOperationException(report);
            foreach (string key in Exports) if (MotionPack.Load(Pack(key)) == null) throw new InvalidOperationException("Missing baked animation for " + key);
            BuildCandidate();
        }

        private static Material ConvertMaterial(string key, Material source)
        {
            if (!source) throw new InvalidOperationException("Missing source material for " + key);
            string name = string.Concat(source.name.Select(c => char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : '_'));
            string directory = Root + "/Materials/" + key; Directory.CreateDirectory(directory);
            string path = directory + "/" + name + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat) { mat = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(mat, path); }
            Texture texture = source.mainTexture;
            string folder = $"{Root}/Source/{key}/{key}.fbm";
            string materialBase = name.EndsWith("_Diffuse", StringComparison.OrdinalIgnoreCase) ? name.Substring(0, name.Length - "_Diffuse".Length) : name;
            if (!texture) texture = FindTexture(folder, materialBase, "Diffuse") ?? FindEmbeddedTexture(key, materialBase, "Diffuse");
            mat.SetTexture("_BaseMap", texture);
            if (!texture) Debug.LogWarning($"[PlayableCast] No base-color texture found for {key}/{name}; inspect this material in the review candidate.");
            mat.SetColor("_BaseColor", source.HasProperty("_Color") ? source.color : Color.white);
            var normal = FindTexture(folder, materialBase, "Normal") ?? FindEmbeddedTexture(key, materialBase, "Normal");
            if (normal) { mat.SetTexture("_BumpMap", normal); mat.EnableKeyword("_NORMALMAP"); }
            string lower = name.ToLowerInvariant();
            if (lower.Contains("hair") || lower.Contains("eyelash") || lower.Contains("scalp") || lower.Contains("transparency") || lower.Contains("cornea"))
            { mat.SetFloat("_AlphaClip", 1); mat.SetFloat("_Cutoff", .35f); mat.SetFloat("_Cull", (float)CullMode.Off); mat.EnableKeyword("_ALPHATEST_ON"); mat.renderQueue = (int)RenderQueue.AlphaTest; }
            EditorUtility.SetDirty(mat); return mat;
        }
        private static Texture FindEmbeddedTexture(string key, string name, string kind)
        {
            string target = name + "_" + kind;
            return AssetDatabase.LoadAllAssetsAtPath(Model(key)).OfType<Texture2D>()
                .FirstOrDefault(t => string.Equals(t.name, target, StringComparison.OrdinalIgnoreCase));
        }
        private static Texture FindTexture(string folder, string name, string kind)
        {
            if (!Directory.Exists(folder)) return null;
            foreach (string ext in new[] { ".png", ".jpg", ".tga" })
            {
                string path = folder + "/" + name + "_" + kind + ext;
                var texture = AssetDatabase.LoadAssetAtPath<Texture>(path); if (texture) return texture;
            }
            return null;
        }

        public static void RepairMayaMaterials()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(Model("Maya_Brooks"));
            if (!model) throw new InvalidOperationException("Maya's source model is missing.");
            foreach (var renderer in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                foreach (var material in renderer.sharedMaterials) ConvertMaterial("Maya_Brooks", material);
            AssetDatabase.SaveAssets();
            Debug.Log("[PlayableCast] Reconnected Maya's recovered embedded textures.");
        }

        public static void FixCandidateMaterials()
        {
            const string directory = Root + "/Materials/ReviewFixes";
            Directory.CreateDirectory(directory);
            var root = PrefabUtility.LoadPrefabContents(Candidate);
            try
            {
                var visual = root.GetComponent<SurvivorLooks>();
                foreach (var look in visual.looks)
                foreach (var renderer in look.group.GetComponentsInChildren<Renderer>(true))
                {
                    var materials = renderer.sharedMaterials;
                    for (int i = 0; i < materials.Length; i++)
                    {
                        var original = materials[i]; if (!original) continue;
                        string lower = original.name.ToLowerInvariant();
                        bool eyeOverlay = lower.Contains("eye_occlusion") || lower.Contains("tearline");
                        bool badNormal = look.key == "ImaniShopper";
                        if (!eyeOverlay && !badNormal) continue;
                        string guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(original));
                        if (string.IsNullOrEmpty(guid)) throw new InvalidOperationException("Material is not an asset: " + original.name);
                        string path = $"{directory}/{guid}_{(badNormal ? "im" : "eye")}.mat";
                        var fixedMaterial = AssetDatabase.LoadAssetAtPath<Material>(path);
                        if (!fixedMaterial) { fixedMaterial = new Material(original); AssetDatabase.CreateAsset(fixedMaterial, path); }
                        if (badNormal) { fixedMaterial.DisableKeyword("_NORMALMAP"); fixedMaterial.SetTexture("_BumpMap", null); }
                        if (eyeOverlay)
                        {
                            var color = fixedMaterial.GetColor("_BaseColor"); color.a = 0; fixedMaterial.SetColor("_BaseColor", color);
                            fixedMaterial.SetFloat("_AlphaClip", 1); fixedMaterial.SetFloat("_Cutoff", .5f);
                            fixedMaterial.EnableKeyword("_ALPHATEST_ON"); fixedMaterial.renderQueue = (int)RenderQueue.AlphaTest;
                        }
                        EditorUtility.SetDirty(fixedMaterial); materials[i] = fixedMaterial;
                    }
                    renderer.sharedMaterials = materials;
                }
                PrefabUtility.SaveAsPrefabAsset(root, Candidate); AssetDatabase.SaveAssets();
                Debug.Log("[PlayableCast] Fixed eye overlays and Imani's normal maps on the candidate.");
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        public static void RemoveClippedBoxers()
        {
            var root = PrefabUtility.LoadPrefabContents(Candidate);
            try
            {
                int removed = 0, removedBras = 0;
                foreach (var look in root.GetComponent<SurvivorLooks>().looks)
                {
                    var renderers = look.group.GetComponentsInChildren<Renderer>(true);
                    bool hasPants = renderers.Any(r => IsPants(r.name));
                    if (!hasPants) continue;
                    var boxers = renderers.Where(r => r.name.EndsWith("_Boxers", StringComparison.OrdinalIgnoreCase) ||
                        r.name.EndsWith("_Underwear_Bottoms", StringComparison.OrdinalIgnoreCase)).ToArray();
                    if (boxers.Length == 0) continue;
                    var hidden = new HashSet<Renderer>(boxers);
                    look.lod0 = look.lod0.Where(r => !hidden.Contains(r)).ToArray();
                    look.lod1 = look.lod1.Where(r => !hidden.Contains(r)).ToArray();
                    look.lod2 = look.lod2.Where(r => !hidden.Contains(r)).ToArray();
                    foreach (var boxer in boxers) { Object.DestroyImmediate(boxer.gameObject); removed++; }
                }
                foreach (var look in root.GetComponent<SurvivorLooks>().looks)
                {
                    var renderers = look.group.GetComponentsInChildren<Renderer>(true);
                    if (!renderers.Any(r => IsShirt(r.name))) continue;
                    var bras = renderers.Where(r => r.name.EndsWith("_Bra", StringComparison.OrdinalIgnoreCase)).ToArray();
                    var hidden = new HashSet<Renderer>(bras);
                    look.lod0 = look.lod0.Where(r => !hidden.Contains(r)).ToArray();
                    look.lod1 = look.lod1.Where(r => !hidden.Contains(r)).ToArray();
                    look.lod2 = look.lod2.Where(r => !hidden.Contains(r)).ToArray();
                    foreach (var bra in bras) { Object.DestroyImmediate(bra.gameObject); removedBras++; }
                }
                PrefabUtility.SaveAsPrefabAsset(root, Candidate); AssetDatabase.SaveAssets();
                Debug.Log($"[PlayableCast] Removed {removed} hidden boxer meshes and {removedBras} bras under clothes.");
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        public static void InstallReviewedCandidate()
        {
            RemoveClippedBoxers();
            var original = AssetDatabase.LoadAssetAtPath<GameObject>(CC4Survivors.VisualPath);
            if (!original) throw new InvalidOperationException("Original survivor visual is missing.");
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(original, out string guid, out long rootId);
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(original.transform, out _, out long transformId);
            const string backup = ".utmp/SurvivorRoster/CC4SurvivorVisual.before.prefab";
            if (!File.Exists(backup)) throw new FileNotFoundException("Original survivor backup is missing", backup);
            var candidate = PrefabUtility.LoadPrefabContents(Candidate);
            try
            {
                var looks = candidate.GetComponent<SurvivorLooks>();
                if (!looks || !looks.looks.Select(l => l.key).SequenceEqual(SurvivorCharacters.Keys))
                    throw new InvalidOperationException("The candidate and playable roster are not in the same order.");
                candidate.name = original.name;
                PrefabUtility.SaveAsPrefabAsset(candidate, CC4Survivors.VisualPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(candidate); }
            try
            {
                AssetDatabase.ImportAsset(CC4Survivors.VisualPath, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                var installed = AssetDatabase.LoadAssetAtPath<GameObject>(CC4Survivors.VisualPath);
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(installed, out string newGuid, out long newRootId);
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(installed.transform, out _, out long newTransformId);
                if (guid != newGuid || rootId != newRootId || transformId != newTransformId)
                    throw new InvalidOperationException("Installing the visual would break existing prefab references.");
                var player = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/NetworkPlayer.prefab");
                var visual = player ? player.GetComponent<NetworkPlayerCharacter>()?.survivorVisualRoot : null;
                if (!visual || !visual.GetComponent<SurvivorLooks>() || visual.GetComponent<SurvivorLooks>().Count != SurvivorCharacters.Count)
                    throw new InvalidOperationException("The network player did not retain its survivor visual.");
                Debug.Log("[PlayableCast] Installed the reviewed roster without changing the survivor prefab references.");
            }
            catch
            {
                File.Copy(backup, CC4Survivors.VisualPath, true);
                AssetDatabase.ImportAsset(CC4Survivors.VisualPath, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                throw;
            }
        }

        public static void NameSanaa()
        {
            foreach (string path in new[] { Candidate, CC4Survivors.VisualPath })
            {
                var root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    var look = root.GetComponent<SurvivorLooks>().looks.Single(l => l.key == "Party_Guest_Glam");
                    look.displayName = "Sanaa Robinson";
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                }
                finally { PrefabUtility.UnloadPrefabContents(root); }
            }
            AssetDatabase.SaveAssets(); Debug.Log("[PlayableCast] Named the Sanaa-derived party look.");
        }

        private static bool IsPants(string name)
        {
            string lower = name.ToLowerInvariant();
            return lower.Contains("pants") || lower.Contains("jeans") || lower.Contains("trouser") || lower.Contains("shorts");
        }

        private static bool IsShirt(string name) => name.IndexOf("T_shirts", StringComparison.OrdinalIgnoreCase) >= 0;

        public static void BuildCandidate()
        {
            var root = PrefabUtility.LoadPrefabContents(CC4Survivors.VisualPath);
            try
            {
                var visual = root.GetComponent<SurvivorLooks>();
                var keep = new[] { "MalikRetailStaff", "Nia", "IceSpice" };
                var looks = keep.Select(key => visual.looks.First(x => x.key == key)).ToList();
                foreach (var other in visual.looks.Where(x => !keep.Contains(x.key))) if (other.group) Object.DestroyImmediate(other.group);
                var bones = visual.bones.ToList(); var byName = new Dictionary<string, Transform>();
                foreach (var bone in bones) if (bone && !byName.ContainsKey(bone.name)) byName.Add(bone.name, bone);
                var extras = Existing.Concat(Exports.Select(key => (key: key, display: Display(key), path: Rig(key), pack: Pack(key))));
                foreach (var extra in extras) AddLook(root, bones, byName, looks, extra.key, extra.display, extra.path, extra.pack);
                foreach (var look in looks)
                {
                    Array.Resize(ref look.restPositions, bones.Count); Array.Resize(ref look.restRotations, bones.Count);
                    Array.Resize(ref look.restScales, bones.Count); Array.Resize(ref look.hasRest, bones.Count);
                }
                visual.bones = bones.ToArray(); visual.looks = looks.ToArray(); visual.Apply(0, true);
                foreach (var look in visual.looks)
                {
                    if (look.lod0.Length == 0 || look.lod0.Any(r => !r || r.sharedMaterials.Any(m => !m))) throw new InvalidOperationException("Invalid mesh/materials " + look.key);
                    if (MotionRigBinding.Bind(root, MotionPack.Load(look.pack)) == null) throw new InvalidOperationException("Cannot bind motion " + look.key);
                }
                PrefabUtility.SaveAsPrefabAsset(root, Candidate); AssetDatabase.SaveAssets();
                Debug.Log("[PlayableCast] Review candidate saved with " + looks.Count + " looks and " + bones.Count + " bones.");
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        private static void AddLook(GameObject root, List<Transform> bones, Dictionary<string, Transform> byName,
            List<SurvivorLooks.Look> looks, string key, string display, string path, string pack)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!prefab || MotionPack.Load(pack) == null) throw new InvalidOperationException("Missing rig or motion for " + key);
            var source = Object.Instantiate(prefab);
            try
            {
                var original = source.GetComponentsInChildren<Transform>(true).GroupBy(t => t.name).ToDictionary(g => g.Key, g => g.First());
                Transform Ensure(Transform t)
                {
                    if (!t) throw new InvalidOperationException(key + " has a missing bone");
                    if (byName.TryGetValue(t.name, out var found)) return found;
                    Transform parent = !t.parent || t.parent == source.transform ? root.transform : Ensure(t.parent);
                    var created = new GameObject(t.name).transform; created.SetParent(parent, false);
                    created.localPosition = t.localPosition; created.localRotation = t.localRotation; created.localScale = t.localScale;
                    bones.Add(created); byName.Add(t.name, created); return created;
                }
                var src = source.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                if (src.Length == 0) throw new InvalidOperationException("No meshes on " + key);
                foreach (var r in src) { foreach (var b in r.bones) Ensure(b); if (r.rootBone) Ensure(r.rootBone); }
                var group = new GameObject("Look_" + key); group.transform.SetParent(root.transform, false);
                var lods = new[] { new List<Renderer>(), new List<Renderer>(), new List<Renderer>() };
                var sourceLodGroup = source.GetComponent<LODGroup>();
                var sourceLods = sourceLodGroup ? sourceLodGroup.GetLODs() : null;
                bool hasPants = src.Any(r => IsPants(r.name));
                bool hasShirt = src.Any(r => IsShirt(r.name));
                foreach (var r in src)
                {
                    if (hasPants && (string.Equals(r.name, "Boxers", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(r.name, "Underwear_Bottoms", StringComparison.OrdinalIgnoreCase))) continue;
                    if (hasShirt && string.Equals(r.name, "Bra", StringComparison.OrdinalIgnoreCase)) continue;
                    var go = new GameObject(key + "_" + r.name); go.transform.SetParent(group.transform, false);
                    go.transform.localPosition = source.transform.InverseTransformPoint(r.transform.position);
                    go.transform.localRotation = Quaternion.Inverse(source.transform.rotation) * r.transform.rotation; go.transform.localScale = r.transform.lossyScale;
                    var copy = go.AddComponent<SkinnedMeshRenderer>(); copy.sharedMesh = r.sharedMesh; copy.sharedMaterials = r.sharedMaterials;
                    copy.bones = r.bones.Select(Ensure).ToArray(); copy.rootBone = r.rootBone ? Ensure(r.rootBone) : null; copy.localBounds = r.localBounds;
                    bool assigned = false;
                    if (sourceLods != null) for (int i = 0; i < Math.Min(3, sourceLods.Length); i++)
                        if (sourceLods[i].renderers.Contains(r)) { lods[i].Add(copy); assigned = true; }
                    if (!assigned) for (int i = 0; i < 3; i++) lods[i].Add(copy);
                }
                for (int i = 1; i < 3; i++) if (lods[i].Count == 0) lods[i].AddRange(lods[0]);
                var look = new SurvivorLooks.Look { key = key, displayName = display, pack = pack, group = group,
                    lod0 = lods[0].ToArray(), lod1 = lods[1].ToArray(), lod2 = lods[2].ToArray(), restPositions = new Vector3[bones.Count],
                    restRotations = new Quaternion[bones.Count], restScales = new Vector3[bones.Count], hasRest = new bool[bones.Count] };
                for (int i = 0; i < bones.Count; i++) if (original.TryGetValue(bones[i].name, out var t))
                { look.hasRest[i] = true; look.restPositions[i] = t.localPosition; look.restRotations[i] = t.localRotation; look.restScales[i] = t.localScale; }
                looks.Add(look); Debug.Log($"[PlayableCast] {key}: {src.Length} meshes, {bones.Count} bones");
            }
            finally { Object.DestroyImmediate(source); }
        }
    }
}
#endif
