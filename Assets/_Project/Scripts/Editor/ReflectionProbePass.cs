#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor
{
    // 2026-10-23: baked reflections for the outdoor night (root 22). Glossy things outside (the damp streets, car paint,
    // shop glass, the pool) reflected only the sky. Box-projected probes over the back alleys, the commercial strip and car
    // park, the estate drive and the pool are baked offline into small HDR cubemaps (128 px), so lamps, signs and lit
    // windows show in them; the street's realtime probe, which re-rendered the scene six times at load, is baked the same
    // way. The probes are low dynamic range at 65% strength: lamps and signs saturate instead of blazing, so a damp road
    // at a grazing angle shows a soft sheen rather than a hard white band. Runtime cost: a cubemap read per pixel (URP
    // blends the two nearest), well under 1 MB in all, nothing at load.
    // Re-running rebuilds root 22 and re-bakes. Batch: -executeMethod ProjectHollywood.Editor.ReflectionProbePass.Run
    public static class ReflectionProbePass
    {
        const string ScenePath = "Assets/_Project/Scenes/DetroitNeighborhood.unity";
        const string Root = "22 Night reflections 2026-10-23 — baked box probes";
        const string Folder = "Assets/_Project/MapFinish20261023/Reflections";
        const string StreetProbe = "Street reflections — one capture on load";

        static readonly (string name, Vector3 centre, Vector3 size)[] Probes =
        {
            ("North back alley", new Vector3(0f, 3f, 41.5f), new Vector3(94f, 10f, 9f)),
            ("South back alley", new Vector3(0f, 3f, -41.5f), new Vector3(94f, 10f, 9f)),
            ("Commercial strip and car park", new Vector3(71f, 4f, -6f), new Vector3(40f, 14f, 90f)),
            ("Loading and service court", new Vector3(98.5f, 4f, -8.5f), new Vector3(19f, 12f, 95f)),
            ("Estate drive and motor court", new Vector3(14f, 4f, 62f), new Vector3(64f, 14f, 36f)),
            ("Pool terrace", new Vector3(57.6f, 2.5f, 124f), new Vector3(18f, 9f, 44f)),
        };

        public static void Run()
        {
            var log = new StringBuilder();
            try
            {
                var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                var old = scene.GetRootGameObjects().FirstOrDefault(g => g.name == Root);
                if (old) Object.DestroyImmediate(old);
                Directory.CreateDirectory(Folder);
                var root = new GameObject(Root).transform;
                var probes = Probes.Select(p =>
                {
                    var go = new GameObject("Reflection probe — " + p.name); go.transform.SetParent(root, false);
                    go.transform.position = p.centre;
                    var probe = go.AddComponent<ReflectionProbe>();
                    probe.mode = ReflectionProbeMode.Custom; probe.boxProjection = true; probe.size = p.size;
                    probe.resolution = 128; probe.hdr = false; probe.intensity = .65f; probe.blendDistance = 2f; probe.importance = 1;
                    probe.nearClipPlane = .3f; probe.farClipPlane = 220f;
                    return (p.name, probe);
                }).ToList();
                // The street's realtime probe: baked now, same box and capture point.
                var street = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<ReflectionProbe>(true)).FirstOrDefault(r => r.name == StreetProbe);
                if (street) { street.mode = ReflectionProbeMode.Custom; street.hdr = false; street.intensity = .65f; probes.Add(("Street", street)); }

                foreach (var (name, probe) in probes)
                {
                    string path = Folder + "/" + new string(name.Where(c => char.IsLetterOrDigit(c) || c == ' ').ToArray()).Replace(' ', '_') + (probe.hdr ? ".exr" : ".png");
                    if (!Lightmapping.BakeReflectionProbe(probe, path)) { log.AppendLine("  bake failed: " + name); continue; }
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                    var ti = AssetImporter.GetAtPath(path) as TextureImporter;
                    if (ti && (ti.textureShape != TextureImporterShape.TextureCube || ti.maxTextureSize != 128))
                    { ti.textureShape = TextureImporterShape.TextureCube; ti.maxTextureSize = 128; ti.SaveAndReimport(); }
                    probe.customBakedTexture = AssetDatabase.LoadAssetAtPath<Cubemap>(path);
                    log.AppendLine($"  {name}: {path} {(probe.customBakedTexture ? "ok" : "MISSING CUBEMAP")}");
                }
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                log.AppendLine($"Baked {probes.Count} reflection probes; scene saved.");
            }
            catch (Exception e) { log.AppendLine("[ReflectionProbePass] FAILED: " + e); }
            Debug.Log("[ReflectionProbePass]\n" + log);
            Directory.CreateDirectory("Recordings/Graphics_2026-10-23");
            File.WriteAllText("Recordings/Graphics_2026-10-23/probes_report.txt", log.ToString());
        }
    }
}
#endif
