#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.ExteriorFinish
{
    // Matched before/after review sheets for the exterior finish, from one process: every view is rendered as saved
    // (finished), with the finish's masks shown, and again with the recorded originals put back in memory (nothing is
    // saved). One JPG a view, 3 x 2 cells of 640 x 360:
    //   top    the scene's own lighting      before | after | masks (grey sky, blue run-off, orange grime, green growth, purple = left alone)
    //   bottom neutral key light, flat sky,  before | after | difference x4 (where anything changed at all)
    // Views: three spread three-quarter views of each house that a clear line of sight allows, and one close view of a
    // wall's foot.
    //   Batch: -executeMethod ProjectHollywood.Editor.ExteriorFinish.ExteriorFinishReview.Capture   (env EF_MAPS, EF_LABEL)
    public static class ExteriorFinishReview
    {
        const int W = 1280, H = 720, CW = W / 2, CH = H / 2;

        public static void Capture()
        {
            string only = Environment.GetEnvironmentVariable("EF_MAPS");
            string label = Environment.GetEnvironmentVariable("EF_LABEL");
            if (string.IsNullOrEmpty(label)) label = "review";
            bool asyncShaders = ShaderUtil.allowAsyncCompilation; ShaderUtil.allowAsyncCompilation = false;
            try
            {
                foreach (var cfg in ExteriorFinishBaker.Configs)
                    if (string.IsNullOrEmpty(only) || only.Split(',').Contains(cfg.map)) CaptureMap(cfg, label);
            }
            finally { ShaderUtil.allowAsyncCompilation = asyncShaders; Shader.DisableKeyword("EXTERIOR_FINISH_DEBUG"); }
        }

        sealed class Shot { public string name; public Vector3 eye, at; public Color32[] afterLit, afterFlat, masks, beforeLit, beforeFlat; }

        static void CaptureMap(ExteriorFinishBaker.MapConfig cfg, string label)
        {
            EditorSceneManager.OpenScene(cfg.scene, OpenSceneMode.Single);
            var swaps = ExteriorFinishBaker.RecordedSwaps(cfg, out int missing);
            if (swaps.Count == 0) { Debug.LogWarning($"[ExteriorFinishReview] {cfg.map}: no finish recorded, nothing to compare"); return; }
            var finishedState = swaps.Select(s => (s.renderer, mesh: s.renderer.GetComponent<MeshFilter>().sharedMesh, materials: s.renderer.sharedMaterials)).ToList();
            var shots = Views(cfg).Select(v => new Shot { name = v.name, eye = v.eye, at = v.at }).ToList();
            string dir = $"{ExteriorFinishSurvey.Output}/{label}_{cfg.map}";
            Directory.CreateDirectory(dir);

            var go = new GameObject("Temporary exterior finish review camera") { hideFlags = HideFlags.HideAndDontSave };
            var cam = go.AddComponent<Camera>();
            cam.fieldOfView = 58f; cam.nearClipPlane = .05f; cam.farClipPlane = 600f; cam.allowHDR = true; cam.useOcclusionCulling = false;
            cam.clearFlags = CameraClearFlags.Skybox;
            var data = go.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = true; data.requiresDepthTexture = true; data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            var keyGo = new GameObject("Temporary exterior finish key light") { hideFlags = HideFlags.HideAndDontSave };
            var key = keyGo.AddComponent<Light>();
            key.type = LightType.Directional; key.intensity = 1.1f; key.shadows = LightShadows.Soft; key.enabled = false;
            var suns = Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude).Where(l => l.enabled && l.type == LightType.Directional && l != key).ToList();
            var mode = RenderSettings.ambientMode; var ambient = RenderSettings.ambientLight; var probe = RenderSettings.ambientProbe;
            float intensity = RenderSettings.ambientIntensity; bool fog = RenderSettings.fog; var sun = RenderSettings.sun;
            float boost = cfg.daylight ? 1f : 1.6f;
            try
            {
                void Lit() { RenderSettings.ambientMode = mode; RenderSettings.ambientLight = ambient; RenderSettings.ambientProbe = probe; RenderSettings.fog = fog; RenderSettings.sun = sun; RenderSettings.ambientIntensity = intensity * boost; key.enabled = false; foreach (var l in suns) l.enabled = true; }
                void Flat()
                {
                    RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(.34f, .35f, .37f); RenderSettings.fog = false;
                    var sh = new SphericalHarmonicsL2(); sh.AddAmbientLight(new Color(.34f, .35f, .37f)); RenderSettings.ambientProbe = sh; RenderSettings.ambientIntensity = 1f;
                    foreach (var l in suns) l.enabled = false;
                    key.enabled = true; RenderSettings.sun = key;
                }
                foreach (var s in shots)
                {
                    Aim(cam, key, s);
                    Lit(); s.afterLit = Render(cam);
                    Flat(); s.afterFlat = Render(cam);
                    Lit(); Shader.EnableKeyword("EXTERIOR_FINISH_DEBUG"); s.masks = Render(cam); Shader.DisableKeyword("EXTERIOR_FINISH_DEBUG");
                }
                foreach (var (renderer, mesh, materials) in swaps) { renderer.GetComponent<MeshFilter>().sharedMesh = mesh; renderer.sharedMaterials = materials; }
                foreach (var s in shots)
                {
                    Aim(cam, key, s);
                    Lit(); s.beforeLit = Render(cam);
                    Flat(); s.beforeFlat = Render(cam);
                }
                foreach (var (renderer, mesh, materials) in finishedState) { renderer.GetComponent<MeshFilter>().sharedMesh = mesh; renderer.sharedMaterials = materials; }
            }
            finally
            {
                RenderSettings.ambientMode = mode; RenderSettings.ambientLight = ambient; RenderSettings.ambientProbe = probe;
                RenderSettings.ambientIntensity = intensity; RenderSettings.fog = fog; RenderSettings.sun = sun;
                foreach (var l in suns) if (l) l.enabled = true;
                Object.DestroyImmediate(keyGo); Object.DestroyImmediate(go);
            }

            var sheet = new Texture2D(CW * 3, CH * 2, TextureFormat.RGB24, false);
            var pixels = new Color32[CW * 3 * CH * 2];
            foreach (var s in shots)
            {
                Put(pixels, s.beforeLit, 0, 1); Put(pixels, s.afterLit, 1, 1); Put(pixels, s.masks, 2, 1);
                Put(pixels, s.beforeFlat, 0, 0); Put(pixels, s.afterFlat, 1, 0);
                var diff = new Color32[CW * CH];
                for (int i = 0; i < diff.Length; i++)
                {
                    var a = s.afterFlat[i]; var b = s.beforeFlat[i];
                    diff[i] = new Color32(Amp(a.r, b.r), Amp(a.g, b.g), Amp(a.b, b.b), 255);
                }
                Put(pixels, diff, 2, 0);
                sheet.SetPixels32(pixels); sheet.Apply();
                File.WriteAllBytes($"{dir}/{s.name}.jpg", sheet.EncodeToJPG(86));
            }
            Object.DestroyImmediate(sheet);
            File.WriteAllLines($"{dir}/views.txt", shots.Select(s => $"{s.name}\teye {s.eye:F1}\tat {s.at:F1}"));
            Debug.Log($"[ExteriorFinishReview] {cfg.map}: {shots.Count} sheets in {dir} ({swaps.Count} finished renderers compared, {missing} unresolved)");
        }

        static byte Amp(byte a, byte b) => (byte)Mathf.Min(255, Mathf.Abs(a - b) * 4);

        static void Aim(Camera cam, Light key, Shot s)
        {
            cam.transform.position = s.eye; cam.transform.LookAt(s.at);
            key.transform.rotation = cam.transform.rotation * Quaternion.Euler(32f, -38f, 0f);
        }

        // Rendered at 1280 x 720 (three frames, so temporal effects settle), then box-filtered to the 640 x 360 cell.
        static Color32[] Render(Camera cam)
        {
            var hdr = RenderTexture.GetTemporary(W, H, 24, RenderTextureFormat.DefaultHDR);
            var ldr = RenderTexture.GetTemporary(W, H, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var previous = RenderTexture.active;
            var picture = new Texture2D(W, H, TextureFormat.RGBA32, false);
            try
            {
                cam.targetTexture = hdr;
                for (int i = 0; i < 3; i++) RenderPipeline.SubmitRenderRequest(cam, new RenderPipeline.StandardRequest { destination = hdr });
                Graphics.Blit(hdr, ldr); RenderTexture.active = ldr;
                picture.ReadPixels(new Rect(0, 0, W, H), 0, 0); picture.Apply();
                var src = picture.GetPixels32(); var cell = new Color32[CW * CH];
                for (int y = 0; y < CH; y++)
                    for (int x = 0; x < CW; x++)
                    {
                        int i = 2 * y * W + 2 * x;
                        Color32 a = src[i], b = src[i + 1], c = src[i + W], d = src[i + W + 1];
                        cell[y * CW + x] = new Color32((byte)((a.r + b.r + c.r + d.r) >> 2), (byte)((a.g + b.g + c.g + d.g) >> 2), (byte)((a.b + b.b + c.b + d.b) >> 2), 255);
                    }
                return cell;
            }
            finally
            {
                RenderTexture.active = previous; cam.targetTexture = null;
                RenderTexture.ReleaseTemporary(hdr); RenderTexture.ReleaseTemporary(ldr); Object.DestroyImmediate(picture);
            }
        }

        static void Put(Color32[] sheet, Color32[] cell, int column, int row)
        {
            int sheetW = CW * 3;
            for (int y = 0; y < CH; y++) Array.Copy(cell, y * CW, sheet, (row * CH + y) * sheetW + column * CW, CW);
        }

        // ------------------------------------------------------------------ views

        internal static List<(string name, Vector3 eye, Vector3 at)> Views(ExteriorFinishBaker.MapConfig cfg)
        {
            Physics.SyncTransforms();
            var houses = ExteriorFinishSurvey.Houses();
            foreach (var extra in cfg.extraHouses)
            {
                var parts = Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude)
                    .Where(r => r.enabled && Under(ExteriorFinishSurvey.PathOf(r.transform), extra) && r.bounds.size.x < 150f && r.bounds.size.z < 150f).ToList();
                if (parts.Count == 0) continue;
                var b = parts[0].bounds; foreach (var r in parts) b.Encapsulate(r.bounds);
                houses.Add((extra, b));
            }
            var views = new List<(string, Vector3, Vector3)>();
            for (int h = 0; h < houses.Count; h++)
            {
                var (name, walls) = houses[h];
                string tag = $"{h + 1:00}_{Short(name)}";
                float reach = Mathf.Max(walls.extents.x, walls.extents.z);
                var clear = new List<(float angle, Vector3 eye, Vector3 at)>();
                for (int i = 0; i < 8; i++)
                {
                    float angle = i * 45f + 22.5f;
                    var dir = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
                    float ground = Ground(walls.center + dir * (reach + 3f), walls.min.y);
                    var at = new Vector3(walls.center.x + dir.x * walls.extents.x * .35f, ground + Mathf.Min(3.2f, walls.size.y * .5f + .4f), walls.center.z + dir.z * walls.extents.z * .35f);
                    var candidates = new[] { 1.15f, 1.45f, .95f, 1.8f }.Select(f => { var p = walls.center + dir * (reach * f + 6f); p.y = Ground(p, walls.min.y) + 1.7f; return p; }).ToArray();
                    if (ClearEye(at, reach * .9f + 1.5f, candidates, out var eye)) clear.Add((angle, eye, at));
                }
                var picked = new List<(float angle, Vector3 eye, Vector3 at)>();
                foreach (var v in clear)
                    if (picked.Count < 3 && picked.All(p => Mathf.Abs(Mathf.DeltaAngle(p.angle, v.angle)) >= 90f)) picked.Add(v);
                for (int k = 0; k < picked.Count; k++) views.Add(($"{tag}_{k + 1}", picked[k].eye, picked[k].at));
                if (picked.Count == 0) continue;
                // Close in on the first view's wall: stop 4 m short of it and look at its foot.
                var first = picked[0];
                var toward = first.at - first.eye; toward.y = 0f; toward.Normalize();
                if (Physics.Raycast(first.eye, toward, out var hit, 80f, ~0, QueryTriggerInteraction.Ignore) && hit.distance > 5f)
                {
                    var close = first.eye + toward * (hit.distance - 4f); close.y = Ground(close, walls.min.y) + 1.45f;
                    var foot = hit.point - toward * .3f; foot.y = Ground(foot, walls.min.y) + .9f;
                    views.Add(($"{tag}_close", close, foot));
                }
            }
            return views;
        }

        static float Ground(Vector3 p, float fallback)
        {
            return Physics.Raycast(new Vector3(p.x, fallback + 40f, p.z), Vector3.down, out var hit, 80f, ~0, QueryTriggerInteraction.Ignore) ? hit.point.y : fallback;
        }

        // The first candidate that is not inside collision and sees the target (a hit within `reach` of it counts as the target).
        static bool ClearEye(Vector3 at, float reach, Vector3[] candidates, out Vector3 eye)
        {
            foreach (var c in candidates)
            {
                if (Physics.CheckSphere(c, .25f, ~0, QueryTriggerInteraction.Ignore)) continue;
                float distance = Vector3.Distance(c, at);
                if (Physics.Raycast(c, (at - c) / distance, out var hit, distance, ~0, QueryTriggerInteraction.Ignore) && hit.distance < distance - reach) continue;
                eye = c; return true;
            }
            eye = candidates[0]; return false;
        }

        static bool Under(string path, string prefix) => path == prefix || path.StartsWith(prefix + " / ", StringComparison.Ordinal);

        static string Short(string name)
        {
            var last = name.Split('/').Last().Trim();
            var clean = new string(last.Where(ch => char.IsLetterOrDigit(ch) || ch == '_' || ch == ' ').ToArray()).Trim().Replace(' ', '_');
            return clean.Length > 28 ? clean.Substring(0, 28) : clean;
        }
    }
}
#endif
