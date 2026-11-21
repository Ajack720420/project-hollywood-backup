#if UNITY_EDITOR
using System;
using System.IO;
using ProjectHollywood.Motion;
using ProjectHollywood.Player;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor
{
    public static class ReviewPlayableCast
    {
        public static void RepairAndDiagnose()
        {
            PlayableCastBuilder.RepairMayaMaterials();
            DiagnoseImani();
        }

        public static void FixAndCaptureSpotChecks()
        {
            PlayableCastBuilder.FixCandidateMaterials();
            Capture(true);
        }
        public static void FixBoxersAndCapture()
        {
            PlayableCastBuilder.RemoveClippedBoxers();
            Capture(true);
        }

        public static void DiagnoseImani()
        {
            const string output = ".utmp/SurvivorRoster/Review";
            Directory.CreateDirectory(output);
            var visual = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PlayableCastBuilder.Candidate));
            var looks = visual.GetComponent<SurvivorLooks>();
            looks.Apply(6, true);
            var pack = MotionPack.Load(looks.PackName);
            MotionRigBinding.Bind(visual, pack).ApplyClip(pack.Get("idle"), 0f);
            RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(.55f, .55f, .57f);
            var light = new GameObject("Review light").AddComponent<Light>();
            light.type = LightType.Directional; light.intensity = 1.2f; light.transform.rotation = Quaternion.Euler(30, 150, 0);
            var camera = new GameObject("Review camera").AddComponent<Camera>();
            camera.fieldOfView = 32; camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.12f, .13f, .16f);
            camera.transform.position = new Vector3(0, 1.05f, 4.2f); camera.transform.LookAt(new Vector3(0, .95f, 0));
            var rt = new RenderTexture(400, 700, 24); camera.targetTexture = rt;
            var mats = new System.Collections.Generic.List<Material>();
            foreach (var renderer in looks.Active.lod0)
            {
                var copies = Array.ConvertAll(renderer.sharedMaterials, m => { var copy = new Material(m); mats.Add(copy); return copy; });
                renderer.sharedMaterials = copies;
            }
            foreach (string mode in new[] { "original", "no_normal", "no_normal_or_ao" })
            {
                if (mode != "original") foreach (var m in mats) m.DisableKeyword("_NORMALMAP");
                if (mode == "no_normal_or_ao") foreach (var m in mats) { m.DisableKeyword("_OCCLUSIONMAP"); m.SetFloat("_OcclusionStrength", 0); }
                camera.Render(); RenderTexture.active = rt;
                var image = new Texture2D(400, 700, TextureFormat.RGB24, false);
                image.ReadPixels(new Rect(0, 0, 400, 700), 0, 0); image.Apply();
                File.WriteAllBytes($"{output}/Imani_{mode}.png", image.EncodeToPNG()); Object.DestroyImmediate(image);
            }
            RenderTexture.active = null;
            foreach (var material in mats) Object.DestroyImmediate(material);
            Object.DestroyImmediate(rt); Object.DestroyImmediate(camera.gameObject); Object.DestroyImmediate(light.gameObject); Object.DestroyImmediate(visual);
        }

        public static void Capture() => Capture(false);
        public static void CaptureSpotChecks() => Capture(true);

        private static void Capture(bool spotChecks)
        {
            const string output = ".utmp/SurvivorRoster/Review";
            Directory.CreateDirectory(output);
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(PlayableCastBuilder.Candidate);
            if (!asset) throw new InvalidOperationException("The candidate visual is missing.");
            var visual = Object.Instantiate(asset);
            var looks = visual.GetComponent<SurvivorLooks>();
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.55f, .55f, .57f);
            var light = new GameObject("Review light").AddComponent<Light>();
            light.type = LightType.Directional; light.intensity = 1.2f; light.transform.rotation = Quaternion.Euler(30, 150, 0);
            var camera = new GameObject("Review camera").AddComponent<Camera>();
            camera.fieldOfView = 32; camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.12f, .13f, .16f);
            camera.transform.position = new Vector3(0, 1.05f, 4.2f); camera.transform.LookAt(new Vector3(0, .95f, 0));
            var rt = new RenderTexture(400, 700, 24); camera.targetTexture = rt;
            for (int i = 0; i < looks.Count; i++)
            {
                if (spotChecks && i != 6 && i != 12 && i != 13 && i != 14 && (i < 26 || i > 29) && i != 31) continue;
                looks.Apply(i, true);
                var pack = MotionPack.Load(looks.PackName);
                var rig = MotionRigBinding.Bind(visual, pack);
                var idle = pack?.Get("idle");
                if (rig == null || idle == null) throw new InvalidOperationException("Cannot preview " + looks.Active.key);
                rig.ApplyClip(idle, 0f); camera.Render(); camera.Render();
                RenderTexture.active = rt;
                var image = new Texture2D(400, 700, TextureFormat.RGB24, false);
                image.ReadPixels(new Rect(0, 0, 400, 700), 0, 0); image.Apply();
                File.WriteAllBytes($"{output}/{i:00}_{looks.Active.key}.png", image.EncodeToPNG());
                Object.DestroyImmediate(image);
                Debug.Log("[PlayableCast review] captured " + looks.Active.key);
            }
            RenderTexture.active = null;
            Object.DestroyImmediate(rt); Object.DestroyImmediate(camera.gameObject); Object.DestroyImmediate(light.gameObject); Object.DestroyImmediate(visual);
        }
    }
}
#endif
