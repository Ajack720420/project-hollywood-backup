#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ProjectHollywood.Motion;
using ProjectHollywood.Player;
using UnityEditor;
using UnityEngine;

namespace ProjectHollywood.Editor
{
    // Renders contact sheets of baked clips on the real character meshes so retargeting can be reviewed by eye.
    // The retargeted skeleton (red) is drawn over the original source skeleton (blue, scaled to the rig).
    // Batch usage: Unity -executeMethod ProjectHollywood.Editor.MotionPreview.RunFromCommandLine
    //              -previewSpec "Hunter:walk_f:6,Survivor:vault:8" -previewOut <dir>
    public static class MotionPreview
    {
        private const int TileW = 300, TileH = 420;

        private static string Arg(string name)
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == name) return args[i + 1];
            return null;
        }

        public static void BakeAndPreview() { MotionBake.BakeAll(null); RunFromCommandLine(); }

        public static void RunFromCommandLine()
        {
            string spec = Arg("-previewSpec") ?? "Hunter:walk_f:6", outDir = Arg("-previewOut") ?? "Temp/MotionPreview";
            Directory.CreateDirectory(outDir);
            AssetDatabase.Refresh();
            foreach (var item in spec.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var p = item.Split(':');
                try { Sheet(p[0], p[1], p.Length > 2 ? int.Parse(p[2]) : 6, outDir, p.Length > 3 ? float.Parse(p[3]) : 1.15f); }
                catch (Exception e) { Debug.LogError("[MotionPreview] " + item + ": " + e); }
            }
        }

        private static Mesh LineMesh(List<Vector3> pts, Color color)
        {
            var mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(pts); mesh.SetColors(Enumerable.Repeat(color, pts.Count).ToList());
            mesh.SetIndices(Enumerable.Range(0, pts.Count).ToArray(), MeshTopology.Lines, 0);
            return mesh;
        }

        private static GameObject LineObject(Mesh mesh, Material material)
        {
            var go = new GameObject("lines"); go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = material; return go;
        }

        public static void Sheet(string rigName, string key, int frames, string outDir, float orthoSize)
        {
            var rigSpec = MotionBake.Rigs.First(r => r.name == rigName);
            var pack = MotionPack.FromBytes(File.ReadAllBytes(MotionBake.OutputFolder + "/" + rigName + "Pack.bytes"));
            var clip = pack.Get(key) ?? throw new InvalidOperationException("No clip " + key + " in " + rigName + " pack");
            var manifest = JsonUtility.FromJson<MotionBake.Manifest>(File.ReadAllText(MotionBake.ManifestPath));
            var entry = manifest.clips.First(c => c.key == key);

            var model = AssetDatabase.LoadAssetAtPath<GameObject>(rigSpec.modelPath);
            var go = UnityEngine.Object.Instantiate(model);
            go.transform.rotation = Quaternion.Euler(0, -90, 0);   // the game's visual-root orientation: faces +Z
            if (rigName == "Hunter")
            {
                RecoveredHunterWeights.Ensure(go);
                try { go.GetComponent<RecoveredHunterWeights>()?.ApplyOrThrow(); } catch (Exception e) { Debug.LogWarning("hunter weights: " + e.Message); }
            }
            var smr = go.GetComponent<SkinnedMeshRenderer>(); smr.enabled = false;
            var tgtIdx = go.GetComponentsInChildren<Transform>(true).GroupBy(t => t.name).ToDictionary(g => g.Key, g => g.First());
            var srcGo = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(MotionImportSettings.SourceFolder + "tpose.fbx"));
            var srcIdx = srcGo.GetComponentsInChildren<Transform>(true).GroupBy(t => t.name).ToDictionary(g => g.Key, g => g.First());
            Quaternion ft = MotionBake.Frame(tgtIdx), fsInv = Quaternion.Inverse(MotionBake.Frame(srcIdx));
            float k = tgtIdx["pelvis"].position.y / srcIdx["pelvis"].position.y; Vector3 srcPelvisT = srcIdx["pelvis"].position;
            var srcClip = AssetDatabase.LoadAllAssetsAtPath(MotionImportSettings.SourceFolder + key + ".fbx").OfType<AnimationClip>().First(c => !c.name.StartsWith("__preview__"));
            var binding = MotionRigBinding.Bind(go, pack) ?? throw new InvalidOperationException("Rig does not match pack");

            // Skeleton edges between pack bones (nearest pack-bone ancestor), expressed with target/source names.
            var map = MotionBake.BuildMap(); var packSet = new HashSet<string>(pack.bones);
            var edges = new List<(string tgt, string src)>();
            var mapSrc = map.ToDictionary(m => m.tgt, m => m.src);
            var edgePairs = new List<(string a, string b)>();
            foreach (var name in pack.bones)
            {
                var p = tgtIdx[name].parent; while (p != null && !packSet.Contains(p.name)) p = p.parent;
                if (p != null) edgePairs.Add((p.name, name));
            }

            var unlit = new Material(Shader.Find("Sprites/Default")); Shader.SetGlobalInt("unity_GUIZTestMode", (int)UnityEngine.Rendering.CompareFunction.Always); unlit.renderQueue = 4000;
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane); ground.transform.localScale = new Vector3(0.6f, 1, 0.6f);
            var camGo = new GameObject("PreviewCam"); var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true; cam.orthographicSize = orthoSize; cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.62f, 0.68f, 0.76f); cam.nearClipPlane = 0.05f; cam.farClipPlane = 30;
            var lightGo = new GameObject("PreviewLight"); var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional; light.intensity = 1.1f; lightGo.transform.rotation = Quaternion.Euler(40, 150, 0);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.55f, 0.55f, 0.58f);
            var rt = new RenderTexture(TileW, TileH, 24, RenderTextureFormat.ARGB32); cam.targetTexture = rt;
            var tile = new Texture2D(TileW, TileH, TextureFormat.RGBA32, false);
            var sheet = new Texture2D(TileW * frames, TileH * 4, TextureFormat.RGBA32, false);
            var views = new[] { new Vector3(1.7f, 1.15f, 2.4f), new Vector3(3.2f, 1.0f, 0f), new Vector3(0f, 0.2f, 3.2f), new Vector3(3.2f, 0.2f, 0f) };
            for (int i = 0; i < frames; i++)
            {
                float t = clip.loop ? clip.duration * i / frames : (frames > 1 ? clip.duration * i / (frames - 1) : 0);
                t = Mathf.Min(t, clip.duration - 0.0001f);
                binding.ApplyClip(clip, t);
                srcClip.SampleAnimation(srcGo, Mathf.Min(entry.trimStart + t, srcClip.length));
                var baked = new Mesh(); smr.BakeMesh(baked, true);
                Vector3 pelvisT = tgtIdx["pelvis"].position, pelvisS = srcIdx[mapSrc["pelvis"]].position;
                Vector3 FromSrc(string tgtName) => pelvisT + ft * (fsInv * (srcIdx[mapSrc[tgtName]].position - pelvisS) * k);
                var bakedGo = new GameObject("baked"); bakedGo.AddComponent<MeshFilter>().sharedMesh = baked;
                var bakedRenderer = bakedGo.AddComponent<MeshRenderer>(); bakedRenderer.sharedMaterials = smr.sharedMaterials;
                bakedGo.transform.SetPositionAndRotation(smr.transform.position, smr.transform.rotation); bakedGo.transform.localScale = smr.transform.lossyScale;
                for (int v = 0; v < views.Length; v++)
                {
                    bakedGo.SetActive(v < 2);
                    Vector3 focus = new Vector3(0, orthoSize * 0.82f, 0);
                    camGo.transform.position = focus + views[v]; camGo.transform.LookAt(focus);
                    // Draw each skeleton three times, nudged in screen space, so the 1px lines read at this tile size.
                    var tgtLines = new List<Vector3>(); var srcLines = new List<Vector3>();
                    foreach (var nudge in new[] { Vector3.zero, camGo.transform.right * 0.011f, camGo.transform.up * 0.011f })
                        foreach (var (a, b) in edgePairs)
                        {
                            tgtLines.Add(tgtIdx[a].position + nudge); tgtLines.Add(tgtIdx[b].position + nudge);
                            srcLines.Add(FromSrc(a) + nudge); srcLines.Add(FromSrc(b) + nudge);
                        }
                    var tgtMesh = LineMesh(tgtLines, Color.red); var srcMesh = LineMesh(srcLines, new Color(0.1f, 0.2f, 1f));
                    var lineGos = new[] { LineObject(srcMesh, unlit), LineObject(tgtMesh, unlit) };
                    cam.Render();
                    RenderTexture.active = rt; tile.ReadPixels(new Rect(0, 0, TileW, TileH), 0, 0); tile.Apply(); RenderTexture.active = null;
                    sheet.SetPixels(i * TileW, (views.Length - 1 - v) * TileH, TileW, TileH, tile.GetPixels());
                    foreach (var l in lineGos) UnityEngine.Object.DestroyImmediate(l);
                    UnityEngine.Object.DestroyImmediate(tgtMesh); UnityEngine.Object.DestroyImmediate(srcMesh);
                }
                UnityEngine.Object.DestroyImmediate(bakedGo); UnityEngine.Object.DestroyImmediate(baked);
            }
            sheet.Apply();
            string path = Path.Combine(outDir, rigName + "_" + key + ".png");
            File.WriteAllBytes(path, sheet.EncodeToPNG());
            Debug.Log($"[MotionPreview] {path} (clip {clip.duration:F2}s, {clip.frames} frames, contact {clip.contact:F2})");
            foreach (var o in new UnityEngine.Object[] { go, srcGo, ground, camGo, lightGo, rt, tile, sheet, unlit }) UnityEngine.Object.DestroyImmediate(o);
        }
    }
}
#endif
