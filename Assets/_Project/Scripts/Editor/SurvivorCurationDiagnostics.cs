#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Text;
using ProjectHollywood.Motion;
using ProjectHollywood.Player;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor
{
    public static class SurvivorCurationDiagnostics
    {
        public static void CaptureCandidatesBaked()
        {
            const string folder = ".utmp/SurvivorCuration";
            Directory.CreateDirectory(folder);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.55f, .55f, .57f);
            var light = new GameObject("Diagnostic light").AddComponent<Light>();
            light.type = LightType.Directional; light.intensity = 1.2f; light.transform.rotation = Quaternion.Euler(30, 150, 0);
            var camera = new GameObject("Diagnostic camera").AddComponent<Camera>();
            camera.fieldOfView = 32; camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.12f, .13f, .16f);
            camera.transform.position = new Vector3(0, 1.05f, 4.2f); camera.transform.LookAt(new Vector3(0, .95f, 0));
            var rt = new RenderTexture(600, 900, 24); camera.targetTexture = rt;
            foreach (var version in new[] { "6" })
            foreach (var key in new[] { "Darius_Cole_OutfitV2", "Maya_Brooks" })
            foreach (var pose in new[] { "idle", "run_f" })
            foreach (var angle in new[] { "front", "side" })
            {
                camera.transform.position = angle == "front" ? new Vector3(0, 1.05f, 4.2f) : new Vector3(4.2f, 1.05f, 0);
                camera.transform.LookAt(new Vector3(0, .95f, 0));
                var path = version == "source" ? "Assets/_Project/Characters/PlayableCast20261111/CurationSource.prefab" :
                    $"Assets/_Project/Characters/PlayableCast20261111/CuratedSurvivorVisual_Candidate{version}.prefab";
                var source = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (!source) throw new InvalidOperationException("Missing candidate " + path);
                var root = Object.Instantiate(source); var looks = root.GetComponent<SurvivorLooks>();
                looks.Apply(Array.FindIndex(looks.looks, l => l.key == key), true);
                var pack = MotionPack.Load(looks.PackName); var rig = MotionRigBinding.Bind(root, pack);
                var clip = pack.Get(pose); rig.ApplyClip(clip, pose == "idle" ? 0 : clip.duration * .25f);
                var meshes = new System.Collections.Generic.List<Mesh>();
                foreach (var renderer in looks.Active.group.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(r => r.enabled && r.gameObject.activeInHierarchy))
                {
                    var mesh = new Mesh(); renderer.BakeMesh(mesh); meshes.Add(mesh);
                    var go = new GameObject("Baked " + renderer.name); go.transform.SetParent(renderer.transform, false);
                    go.AddComponent<MeshFilter>().sharedMesh = mesh; go.AddComponent<MeshRenderer>().sharedMaterials = renderer.sharedMaterials;
                    renderer.enabled = false;
                }
                camera.Render(); RenderTexture.active = rt;
                var shot = new Texture2D(600, 900, TextureFormat.RGB24, false);
                shot.ReadPixels(new Rect(0, 0, 600, 900), 0, 0); shot.Apply();
                File.WriteAllBytes($"{folder}/baked_candidate{version}_{key}_{pose}_{angle}.png", shot.EncodeToPNG());
                Object.DestroyImmediate(shot); Object.DestroyImmediate(root);
                foreach (var mesh in meshes) Object.DestroyImmediate(mesh);
            }
            camera.targetTexture = null; RenderTexture.active = null;
            Object.DestroyImmediate(rt); Object.DestroyImmediate(camera.gameObject); Object.DestroyImmediate(light.gameObject);
        }

        public static void InspectAndCaptureBaked()
        {
            const string folder = ".utmp/SurvivorCuration";
            Directory.CreateDirectory(folder);
            var source = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Characters/PlayableCast20261111/CurationSource.prefab");
            var root = Object.Instantiate(source);
            var looks = root.GetComponent<SurvivorLooks>();
            var report = new StringBuilder();
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.55f, .55f, .57f);
            var light = new GameObject("Diagnostic light").AddComponent<Light>();
            light.type = LightType.Directional; light.intensity = 1.2f; light.transform.rotation = Quaternion.Euler(30, 150, 0);
            var camera = new GameObject("Diagnostic camera").AddComponent<Camera>();
            camera.fieldOfView = 32; camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.12f, .13f, .16f);
            camera.transform.position = new Vector3(0, 1.05f, 4.2f); camera.transform.LookAt(new Vector3(0, .95f, 0));
            var rt = new RenderTexture(600, 900, 24); camera.targetTexture = rt;
            foreach (var key in new[] { "Darius_Cole_OutfitV2", "Maya_Brooks" })
            {
                looks.Apply(Array.FindIndex(looks.looks, l => l.key == key), true);
                foreach (var renderer in looks.Active.group.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    var mesh = renderer.sharedMesh;
                    if (!mesh) continue;
                    report.AppendLine($"{key}/{renderer.name}: {mesh.blendShapeCount} shapes");
                    for (int i = 0; i < mesh.blendShapeCount; i++) report.AppendLine("  " + mesh.GetBlendShapeName(i));
                }
                var pack = MotionPack.Load(looks.PackName); var rig = MotionRigBinding.Bind(root, pack);
                var clip = pack.Get("run_f"); rig.ApplyClip(clip, clip.duration * .25f);
                var bakedObjects = new System.Collections.Generic.List<GameObject>();
                var bakedMeshes = new System.Collections.Generic.List<Mesh>();
                foreach (var renderer in looks.Active.group.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(r => r.enabled && r.gameObject.activeInHierarchy))
                {
                    var mesh = new Mesh(); renderer.BakeMesh(mesh); bakedMeshes.Add(mesh);
                    var go = new GameObject("Baked " + renderer.name); go.transform.SetParent(renderer.transform, false);
                    go.AddComponent<MeshFilter>().sharedMesh = mesh; go.AddComponent<MeshRenderer>().sharedMaterials = renderer.sharedMaterials;
                    bakedObjects.Add(go); renderer.enabled = false;
                }
                camera.Render(); RenderTexture.active = rt;
                var shot = new Texture2D(600, 900, TextureFormat.RGB24, false);
                shot.ReadPixels(new Rect(0, 0, 600, 900), 0, 0); shot.Apply();
                File.WriteAllBytes($"{folder}/baked_{key}_run.png", shot.EncodeToPNG()); Object.DestroyImmediate(shot);
                foreach (var go in bakedObjects) Object.DestroyImmediate(go);
                foreach (var mesh in bakedMeshes) Object.DestroyImmediate(mesh);
            }
            File.WriteAllText(folder + "/blendshapes.txt", report.ToString());
            camera.targetTexture = null; RenderTexture.active = null;
            Object.DestroyImmediate(rt); Object.DestroyImmediate(camera.gameObject); Object.DestroyImmediate(light.gameObject); Object.DestroyImmediate(root);
        }
    }
}
#endif
