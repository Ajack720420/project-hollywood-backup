#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ProjectHollywood.Player;
using ProjectHollywood.Gameplay;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using ProjectHollywood.Motion;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor
{
    public static class SurvivorRosterCuration
    {
        public const string Candidate = "Assets/_Project/Characters/PlayableCast20261111/CuratedSurvivorVisual_Candidate6.prefab";
        private const string MeshFolder = "Assets/_Project/Characters/PlayableCast20261111/CuratedMeshes6";
        private const string Source = "Assets/_Project/Characters/PlayableCast20261111/CurationSource.prefab";
        private static readonly string[] Retained = {
            "MalikRetailStaff", "Nia", "IceSpice", "Aubs", "ImaniClubDancer", "MadisonClubDancerV1", "SoraClubDancerV2",
            "Andre_Kincaid_OutfitV2", "Darius_Cole_OutfitV2", "Party_Guest_Glam", "Party_Guest_White_Chad_12", "Party_Guest_White_Glam_09", "Maya_Brooks"
        };

        private static float Smooth(float a, float b, float value)
        {
            float t = Mathf.Clamp01((value - a) / (b - a));
            return t * t * (3f - 2f * t);
        }

        private static Vector3 Fuller(Vector3 point, Vector3 pelvis, float ground, float height, out float sx, out float sz)
        {
            float y = (point.y - ground) / height;
            float vertical = Smooth(.49f, .57f, y) * (1f - Smooth(.69f, .81f, y));
            float hips = Smooth(.38f, .47f, y) * (1f - Smooth(.48f, .55f, y));
            float distance = Mathf.Abs(point.x - pelvis.x);
            float core = 1f - Smooth(.25f, .49f, distance);
            float amount = vertical * core;
            sx = 1f + (.48f * vertical + .18f * hips) * core;
            sz = 1f + (.40f * vertical + .08f * hips) * core;
            return new Vector3(pelvis.x + (point.x - pelvis.x) * sx, point.y,
                pelvis.z + (point.z - pelvis.z) * sz + .04f * amount);
        }

        private static void AddWeighted(ref Matrix4x4 sum, Matrix4x4[] matrices, int index, float weight)
        {
            if (weight <= 0f) return;
            if (index < 0 || index >= matrices.Length) throw new InvalidDataException("Invalid skin bone index " + index);
            var matrix = matrices[index];
            for (int i = 0; i < 16; i++) sum[i] += matrix[i] * weight;
        }

        private static void MakeFuller(SurvivorLooks visual, SurvivorLooks.Look look, StringBuilder report)
        {
            visual.Apply(Array.IndexOf(visual.looks, look), true);
            var pelvis = visual.bones.First(t => t && t.name == "pelvis");
            float ground = visual.transform.position.y;
            float height = visual.HeadBone.position.y - ground + .16f;
            int made = 0, changedVertices = 0;
            foreach (var renderer in look.group.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var mesh = renderer.sharedMesh;
                if (!mesh) continue;
                var vertices = mesh.vertices; var normals = mesh.normals; var tangents = mesh.tangents;
                var weights = mesh.boneWeights; var bindposes = mesh.bindposes; var bones = renderer.bones;
                if (vertices.Length != weights.Length || bones.Length != bindposes.Length)
                    throw new InvalidDataException($"{look.key}/{renderer.name} has incomplete skinning data");
                var matrices = new Matrix4x4[bones.Length];
                var armBones = new bool[bones.Length];
                var leftArm = visual.bones.FirstOrDefault(t => t && t.name == "upperarm_l");
                var rightArm = visual.bones.FirstOrDefault(t => t && t.name == "upperarm_r");
                for (int b = 0; b < bones.Length; b++)
                {
                    if (!bones[b]) throw new InvalidDataException($"{look.key}/{renderer.name} has a missing bone");
                    matrices[b] = bones[b].localToWorldMatrix * bindposes[b];
                    armBones[b] = (leftArm && (bones[b] == leftArm || bones[b].IsChildOf(leftArm))) ||
                                  (rightArm && (bones[b] == rightArm || bones[b].IsChildOf(rightArm)));
                }
                var edited = (Vector3[])vertices.Clone(); var editedNormals = (Vector3[])normals.Clone();
                bool changed = false;
                for (int v = 0; v < vertices.Length; v++)
                {
                    var w = weights[v]; var skin = Matrix4x4.zero;
                    AddWeighted(ref skin, matrices, w.boneIndex0, w.weight0); AddWeighted(ref skin, matrices, w.boneIndex1, w.weight1);
                    AddWeighted(ref skin, matrices, w.boneIndex2, w.weight2); AddWeighted(ref skin, matrices, w.boneIndex3, w.weight3);
                    if (Mathf.Abs(skin.determinant) < 1e-8f) continue;
                    Vector3 world = skin.MultiplyPoint3x4(vertices[v]);
                    Vector3 fuller = Fuller(world, pelvis.position, ground, height, out float sx, out float sz);
                    float armWeight = (armBones[w.boneIndex0] ? w.weight0 : 0) + (armBones[w.boneIndex1] ? w.weight1 : 0) +
                                      (armBones[w.boneIndex2] ? w.weight2 : 0) + (armBones[w.boneIndex3] ? w.weight3 : 0);
                    // Keep hands and arms rigid in their own skin space. Moving each finger vertex in world space
                    // makes the different finger bones pull apart when animated; the shoulder bones are shifted below.
                    armWeight = Mathf.Clamp01(armWeight);
                    fuller = Vector3.Lerp(fuller, world, armWeight);
                    sx = Mathf.Lerp(sx, 1f, armWeight); sz = Mathf.Lerp(sz, 1f, armWeight);
                    if ((fuller - world).sqrMagnitude < 1e-10f) continue;
                    var inverse = skin.inverse;
                    edited[v] = inverse.MultiplyPoint3x4(fuller);
                    if (normals.Length == vertices.Length)
                    {
                        Vector3 normal = inverse.transpose.MultiplyVector(normals[v]).normalized;
                        normal = new Vector3(normal.x / sx, normal.y, normal.z / sz).normalized;
                        editedNormals[v] = skin.transpose.MultiplyVector(normal).normalized;
                    }
                    changed = true; changedVertices++;
                }
                if (!changed) continue;
                // Construct a lean gameplay mesh: the CC4 source includes hundreds of unused facial blend shapes,
                // which otherwise duplicate hundreds of megabytes per character and exhaust the project drive.
                var copy = new Mesh { name = look.key + "_" + renderer.name + "_fuller", indexFormat = mesh.indexFormat };
                copy.vertices = edited; copy.bindposes = bindposes; copy.boneWeights = weights;
                if (normals.Length == vertices.Length) copy.normals = editedNormals;
                if (tangents.Length == vertices.Length) copy.tangents = tangents;
                var colors = mesh.colors32; if (colors.Length == vertices.Length) copy.colors32 = colors;
                for (int channel = 0; channel < 8; channel++)
                {
                    var uv = new List<Vector4>(); mesh.GetUVs(channel, uv);
                    if (uv.Count == vertices.Length) copy.SetUVs(channel, uv);
                }
                copy.subMeshCount = mesh.subMeshCount;
                for (int submesh = 0; submesh < mesh.subMeshCount; submesh++)
                    copy.SetIndices(mesh.GetIndices(submesh), mesh.GetTopology(submesh), submesh, false);
                if (tangents.Length == vertices.Length) copy.RecalculateTangents();
                copy.RecalculateBounds();
                string path = $"{MeshFolder}/{look.key}_{made:00}.asset";
                var old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (old) { EditorUtility.CopySerialized(copy, old); Object.DestroyImmediate(copy); copy = old; }
                else AssetDatabase.CreateAsset(copy, path);
                renderer.sharedMesh = copy;
                var bounds = renderer.localBounds; bounds.Expand(.4f); renderer.localBounds = bounds;
                made++;
            }
            if (made == 0 || changedVertices < 100) throw new InvalidOperationException("No body geometry changed for " + look.key);
            foreach (var name in new[] { "upperarm_l", "upperarm_r" })
            {
                int index = Array.FindIndex(visual.bones, b => b && b.name == name);
                if (index < 0 || !look.hasRest[index]) throw new InvalidOperationException("Missing arm rest pose for " + look.key);
                var bone = visual.bones[index];
                float side = Mathf.Sign(bone.position.x - pelvis.position.x);
                float shoulderShift = look.key == "Darius_Cole_OutfitV2" ? .03f : .08f;
                look.restPositions[index] += bone.parent.InverseTransformVector(new Vector3(side * shoulderShift, 0, 0));
            }
            report.AppendLine($"{look.key}: reshaped {changedVertices} vertices across {made} meshes");
        }

        public static void BuildAndCapture()
        {
            BuildCandidate(); AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport); CaptureCandidate();
        }

        public static void BuildAndCaptureBaked()
        {
            BuildCandidate(); AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            SurvivorCurationDiagnostics.CaptureCandidatesBaked();
        }

        private static void DressMaya(SurvivorLooks visual)
        {
            var maya = visual.looks.Single(l => l.key == "Maya_Brooks");
            var donor = visual.looks.Single(l => l.key == "Party_Guest_Black_Glam_04");
            var replacement = new Dictionary<Renderer, Renderer>();
            foreach (var pair in new[] { (oldName: "Basic_T_shirts", newName: "Noodle_Strap_Top"), (oldName: "Biker_Jeans", newName: "Denim_shorts") })
            {
                var oldRenderer = maya.group.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single(r => r.name.EndsWith("_" + pair.oldName, StringComparison.Ordinal));
                var donorRenderer = donor.group.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single(r => r.name.EndsWith("_" + pair.newName, StringComparison.Ordinal));
                var garment = Object.Instantiate(donorRenderer.gameObject, maya.group.transform, false);
                garment.name = "Maya_Brooks_" + pair.newName;
                replacement.Add(oldRenderer, garment.GetComponent<Renderer>());
            }
            Renderer[] Replace(Renderer[] list) => list.Select(r => replacement.TryGetValue(r, out var next) ? next : r).ToArray();
            maya.lod0 = Replace(maya.lod0); maya.lod1 = Replace(maya.lod1); maya.lod2 = Replace(maya.lod2);
            foreach (var old in replacement.Keys) Object.DestroyImmediate(old.gameObject);
        }

        public static void BuildCandidate()
        {
            Directory.CreateDirectory(MeshFolder);
            var root = PrefabUtility.LoadPrefabContents(Source);
            var report = new StringBuilder();
            try
            {
                var visual = root.GetComponent<SurvivorLooks>();
                DressMaya(visual);
                AssetDatabase.StartAssetEditing();
                try
                {
                    foreach (string key in new[] { "Darius_Cole_OutfitV2", "Maya_Brooks" })
                        MakeFuller(visual, visual.looks.Single(l => l.key == key), report);
                }
                finally { AssetDatabase.StopAssetEditing(); }
                var retained = new HashSet<string>(Retained);
                foreach (var look in visual.looks.Where(l => !retained.Contains(l.key))) if (look.group) Object.DestroyImmediate(look.group);
                visual.looks = visual.looks.Where(l => retained.Contains(l.key)).ToArray();
                if (!visual.looks.Select(l => l.key).SequenceEqual(Retained)) throw new InvalidOperationException("Unexpected roster order");
                visual.Apply(0, true);
                PrefabUtility.SaveAsPrefabAsset(root, Candidate); AssetDatabase.SaveAssets();
                Directory.CreateDirectory(".utmp/SurvivorCuration");
                File.WriteAllText(".utmp/SurvivorCuration/build.txt", report.ToString());
                Debug.Log("[SurvivorCuration] " + report);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        public static void CaptureCandidate() => Capture(Candidate, "");
        public static void CaptureOriginal() => Capture(CC4Survivors.VisualPath, "original_");

        public static void InstallCandidate()
        {
            const string backup = ".utmp/SurvivorCuration/CC4SurvivorVisual.install-rollback.prefab";
            var original = AssetDatabase.LoadAssetAtPath<GameObject>(CC4Survivors.VisualPath);
            if (!original) throw new InvalidOperationException("Original survivor visual is missing.");
            Directory.CreateDirectory(Path.GetDirectoryName(backup));
            File.Copy(CC4Survivors.VisualPath, backup, true);
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(original, out string guid, out long rootId);
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(original.transform, out _, out long transformId);
            try
            {
                var candidate = PrefabUtility.LoadPrefabContents(Candidate);
                try
                {
                    var looks = candidate.GetComponent<SurvivorLooks>();
                    if (!looks || !looks.looks.Select(l => l.key).SequenceEqual(SurvivorCharacters.Keys))
                        throw new InvalidOperationException("Candidate and roster order do not match.");
                    candidate.name = original.name;
                    PrefabUtility.SaveAsPrefabAsset(candidate, CC4Survivors.VisualPath);
                }
                finally { PrefabUtility.UnloadPrefabContents(candidate); }
                AssetDatabase.ImportAsset(CC4Survivors.VisualPath, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                var installed = AssetDatabase.LoadAssetAtPath<GameObject>(CC4Survivors.VisualPath);
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(installed, out string newGuid, out long newRootId);
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(installed.transform, out _, out long newTransformId);
                if (guid != newGuid || rootId != newRootId || transformId != newTransformId)
                    throw new InvalidOperationException("Installing the visual would break prefab references.");
                var player = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/NetworkPlayer.prefab");
                var visual = player ? player.GetComponent<NetworkPlayerCharacter>()?.survivorVisualRoot : null;
                if (!visual || !visual.GetComponent<SurvivorLooks>() || visual.GetComponent<SurvivorLooks>().Count != SurvivorCharacters.Count)
                    throw new InvalidOperationException("The network player did not retain its survivor visual.");
                Debug.Log("[SurvivorCuration] Installed the curated roster with existing references intact.");
            }
            catch
            {
                File.Copy(backup, CC4Survivors.VisualPath, true);
                AssetDatabase.ImportAsset(CC4Survivors.VisualPath, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                throw;
            }
        }

        private static void Capture(string path, string prefix)
        {
            const string output = ".utmp/SurvivorCuration";
            Directory.CreateDirectory(output);
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!asset) throw new InvalidOperationException("The curated candidate is missing.");
            var root = Object.Instantiate(asset); var looks = root.GetComponent<SurvivorLooks>();
            RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(.55f, .55f, .57f);
            var light = new GameObject("Curation light").AddComponent<Light>();
            light.type = LightType.Directional; light.intensity = 1.2f; light.transform.rotation = Quaternion.Euler(30, 150, 0);
            var camera = new GameObject("Curation camera").AddComponent<Camera>(); camera.fieldOfView = 32;
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.12f, .13f, .16f);
            camera.transform.position = new Vector3(0, 1.05f, 4.2f); camera.transform.LookAt(new Vector3(0, .95f, 0));
            var rt = new RenderTexture(600, 900, 24); camera.targetTexture = rt;
            foreach (string key in new[] { "Darius_Cole_OutfitV2", "Maya_Brooks" })
            {
                int index = Array.FindIndex(looks.looks, l => l.key == key); looks.Apply(index, true);
                var pack = MotionPack.Load(looks.PackName); var rig = MotionRigBinding.Bind(root, pack);
                if (rig == null) throw new InvalidOperationException("Cannot bind " + key);
                foreach (string pose in new[] { "idle", "run_f" })
                {
                    var clip = pack.Get(pose); if (clip == null) throw new InvalidOperationException("Missing " + pose);
                    rig.ApplyClip(clip, pose == "idle" ? 0f : clip.duration * .25f);
                    camera.Render(); camera.Render(); RenderTexture.active = rt;
                    var shot = new Texture2D(600, 900, TextureFormat.RGB24, false); shot.ReadPixels(new Rect(0, 0, 600, 900), 0, 0); shot.Apply();
                    File.WriteAllBytes($"{output}/{prefix}{key}_{pose}.png", shot.EncodeToPNG()); Object.DestroyImmediate(shot);
                }
            }
            RenderTexture.active = null; Object.DestroyImmediate(rt); Object.DestroyImmediate(camera.gameObject);
            Object.DestroyImmediate(light.gameObject); Object.DestroyImmediate(root);
        }

        public static void Inspect()
        {
            var root = PrefabUtility.LoadPrefabContents(CC4Survivors.VisualPath);
            var report = new StringBuilder();
            try
            {
                var looks = root.GetComponent<SurvivorLooks>();
                foreach (string key in new[] { "Darius_Cole_OutfitV2", "Maya_Brooks" })
                {
                    var look = looks.looks.First(l => l.key == key);
                    looks.Apply(Array.IndexOf(looks.looks, look), true);
                    report.AppendLine($"{key}: head {looks.HeadBone.position}, bones {looks.bones.Length}");
                    foreach (var renderer in look.lod0.OfType<SkinnedMeshRenderer>())
                    {
                        var mesh = renderer.sharedMesh;
                        try
                        {
                            var vertices = mesh.vertices;
                            var weights = mesh.boneWeights;
                            report.AppendLine($"  {renderer.name}: {vertices.Length} vertices, {weights.Length} weights, readable={mesh.isReadable}, bounds={renderer.bounds}");
                        }
                        catch (Exception ex) { report.AppendLine($"  {renderer.name}: {ex.GetType().Name}: {ex.Message}"); }
                    }
                }
                Directory.CreateDirectory(".utmp/SurvivorCuration");
                File.WriteAllText(".utmp/SurvivorCuration/mesh-inspection.txt", report.ToString());
                Debug.Log("[SurvivorCuration] " + report);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
    }
}
#endif
