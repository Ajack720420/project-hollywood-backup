#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ProjectHollywood.Editor
{
    // Matched before/after review renders for the 2026-10-29 model upgrade pass (Detroit stoops/roof plant, White Party
    // brownstone backs, stoops and carpets). Each view is rendered twice: "inspection" (neutral key light, flat ambient,
    // no fog: shape and material) and "night" (the scene's own lighting, ambient lifted like the earlier review passes).
    // Small JPGs: the dev PC's C: drive is nearly full.
    public static class ModelUpgradeReview
    {
        public const string Output = "Recordings/ModelUpgrade_2026-10-29";

        public static void Shoot(string map, string label, IEnumerable<(string name, Vector3 eye, Vector3 at)> shots, float nightAmbientBoost)
        {
            var go = new GameObject("Temporary model upgrade review camera"); var cam = go.AddComponent<Camera>();
            cam.fieldOfView = 55; cam.nearClipPlane = .04f; cam.farClipPlane = 200; cam.allowHDR = true; cam.useOcclusionCulling = false;
            var data = go.AddComponent<UniversalAdditionalCameraData>(); data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            var mode = RenderSettings.ambientMode; var ambient = RenderSettings.ambientLight; var probe = RenderSettings.ambientProbe;
            float intensity = RenderSettings.ambientIntensity; bool fog = RenderSettings.fog; var sun = RenderSettings.sun;
            var keyGo = new GameObject("Temporary model upgrade key light"); var key = keyGo.AddComponent<Light>();
            key.type = LightType.Directional; key.intensity = .9f; key.shadows = LightShadows.Soft; key.shadowBias = .02f; key.shadowNormalBias = .015f;
            try
            {
                foreach (bool inspection in new[] { true, false })
                {
                    string dir = Path.Combine(Output, map, label + (inspection ? "_inspection" : "_night")); Directory.CreateDirectory(dir);
                    if (inspection)
                    {
                        RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(.30f, .32f, .34f); RenderSettings.fog = false;
                        var sh = new SphericalHarmonicsL2(); sh.AddAmbientLight(new Color(.20f, .22f, .24f)); RenderSettings.ambientProbe = sh;
                        key.enabled = true; RenderSettings.sun = key;
                    }
                    else
                    {
                        RenderSettings.ambientMode = mode; RenderSettings.ambientLight = ambient; RenderSettings.ambientProbe = probe; RenderSettings.fog = fog;
                        RenderSettings.sun = sun; RenderSettings.ambientIntensity = intensity * nightAmbientBoost; key.enabled = false;
                    }
                    foreach (var shot in shots)
                    {
                        cam.transform.position = shot.eye; cam.transform.LookAt(shot.at);
                        key.transform.rotation = cam.transform.rotation * Quaternion.Euler(28, -32, 0);
                        Render(cam, Path.Combine(dir, shot.name + ".jpg"));
                    }
                    RenderSettings.ambientIntensity = intensity;
                }
            }
            finally
            {
                RenderSettings.ambientMode = mode; RenderSettings.ambientLight = ambient; RenderSettings.ambientProbe = probe;
                RenderSettings.ambientIntensity = intensity; RenderSettings.fog = fog; RenderSettings.sun = sun;
                Object.DestroyImmediate(keyGo); Object.DestroyImmediate(go);
            }
            Debug.Log($"[ModelUpgradeReview] {map} {label}: captured");
        }

        // The first candidate eye that is not inside collision and sees the target (anything hit within reach of the
        // target counts as the target itself); the first candidate when none does.
        public static Vector3 ClearEye(Vector3 at, float reach, params Vector3[] candidates)
        {
            Physics.SyncTransforms();
            foreach (var eye in candidates)
            {
                if (Physics.CheckSphere(eye, .22f, ~0, QueryTriggerInteraction.Ignore)) continue;
                float distance = Vector3.Distance(eye, at);
                if (Physics.Raycast(eye, (at - eye) / distance, out var hit, distance, ~0, QueryTriggerInteraction.Ignore) && hit.distance < distance - reach) continue;
                return eye;
            }
            return candidates[0];
        }

        static void Render(Camera cam, string path)
        {
            const int w = 1280, h = 720;
            var hdr = new RenderTexture(w, h, 24, RenderTextureFormat.DefaultHDR);
            var ldr = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var previous = RenderTexture.active; cam.targetTexture = hdr;
            var picture = new Texture2D(w, h, TextureFormat.RGB24, false);
            try
            {
                for (int i = 0; i < 3; i++) RenderPipeline.SubmitRenderRequest(cam, new RenderPipeline.StandardRequest { destination = hdr });
                Graphics.Blit(hdr, ldr); RenderTexture.active = ldr;
                picture.ReadPixels(new Rect(0, 0, w, h), 0, 0); picture.Apply();
                File.WriteAllBytes(path, picture.EncodeToJPG(90));
            }
            finally
            {
                RenderTexture.active = previous; cam.targetTexture = null;
                RenderTexture.ReleaseTemporary(ldr); hdr.Release(); Object.DestroyImmediate(hdr); Object.DestroyImmediate(picture);
            }
        }
    }
}
#endif
