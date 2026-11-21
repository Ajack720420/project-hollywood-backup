#if UNITY_EDITOR
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace ProjectHollywood.Editor.Tests
{
    // Opt-in survey of the estate pool and grotto: where every piece sits, which colliders cover the pool, and plain
    // renders (night as built, plus a flat "work light" pass that shows the rock forms). Output in Recordings/GrottoSwim_2026-10-23/<label>/.
    public sealed class GrottoPoolSurvey
    {
        public static string Folder(string label) => Path.GetFullPath(Path.Combine(Application.dataPath, "../Recordings/GrottoSwim_2026-10-23", label));

        [Test, Explicit]
        public void SurveyGrottoAndPool()
        {
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/DetroitNeighborhood.unity", OpenSceneMode.Single);
            Physics.SyncTransforms();
            var label = System.Environment.GetEnvironmentVariable("GROTTO_SHOT_LABEL") is { Length: > 0 } l ? l : "survey";
            var log = new StringBuilder();
            var ext = GameObject.Find("11 Mansion estate exterior — motor court, pool, grotto and gardens");
            Assert.IsNotNull(ext, "estate exterior root");
            foreach (Transform group in ext.transform)
            {
                if (!group.name.StartsWith("Grotto") && !group.name.StartsWith("Pool")) continue;
                log.AppendLine($"== {group.name} at {group.position:F2} rot {group.eulerAngles:F0} scale {group.lossyScale:F2}");
                foreach (Transform c in group)
                {
                    if (group.name.StartsWith("Pool") && !(c.name.Contains("Pool") || c.name.Contains("Spa") || c.name.Contains("coping"))) continue;
                    var r = c.GetComponent<Renderer>(); var col = c.GetComponent<Collider>();
                    string what = r ? $"render {r.bounds.min:F2}..{r.bounds.max:F2} mesh {c.GetComponent<MeshFilter>()?.sharedMesh?.name}" : col ? $"collider {col.GetType().Name} {col.bounds.min:F2}..{col.bounds.max:F2} enabled {col.enabled}" : c.GetComponent<Light>() ? "light" : "";
                    log.AppendLine($"  {c.name} pos {c.position:F2} yaw {c.eulerAngles.y:F0} {what} active {c.gameObject.activeSelf}");
                }
            }
            // What stands in the pool footprint, by raycasting down over it.
            var water = ext.GetComponentsInChildren<Transform>(true).First(t => t.name == "Pool water");
            var wb = water.GetComponent<Renderer>().bounds;
            log.AppendLine($"Pool water bounds {wb.min:F2}..{wb.max:F2}");
            foreach (float fz in new[] { .1f, .3f, .5f, .7f, .9f })
                foreach (float fx in new[] { .2f, .5f, .8f })
                {
                    var p = new Vector3(Mathf.Lerp(wb.min.x, wb.max.x, fx), 6f, Mathf.Lerp(wb.min.z, wb.max.z, fz));
                    var hits = Physics.RaycastAll(p, Vector3.down, 12f, ~0, QueryTriggerInteraction.Collide).OrderBy(h => h.distance).Select(h => $"{h.collider.name}({h.collider.GetType().Name}{(h.collider.isTrigger ? ",trigger" : "")})@{h.point.y:F2}");
                    log.AppendLine($"  down at ({p.x:F1},{p.z:F1}): " + string.Join(", ", hits));
                }
            var ground = GameObject.Find("Rolling forest ground with dirt loop");
            if (ground) log.AppendLine($"Ground: mesh {ground.GetComponent<MeshFilter>()?.sharedMesh?.name}, collider {ground.GetComponent<Collider>()?.GetType().Name} {(ground.GetComponent<MeshCollider>()?.sharedMesh?.name)}");
            Directory.CreateDirectory(Folder(label));
            File.WriteAllText(Path.Combine(Folder(label), "survey.txt"), log.ToString());
            Debug.Log("[GrottoSurvey]\n" + log);

            Vector3 c0 = new Vector3(wb.center.x, 0f, wb.max.z);   // the grotto sits over the deep (far) end
            Shots(label, c0, wb);
        }

        [Test, Explicit]
        public void SurveySwimSources()
        {
            var log = new StringBuilder();
            foreach (var key in new[] { "swim", "swim_idle", "tpose" })
            {
                string path = "Assets/_Project/Animation/Source/" + key + ".fbx";
                var model = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(path);
                var clips = UnityEditor.AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview__")).ToArray();
                log.AppendLine($"== {key}: model {(model ? "yes" : "no")}, clips " + string.Join(", ", clips.Select(c => $"{c.name} {c.length:F2}s {c.frameRate}fps")));
                if (!model) continue;
                var go = Object.Instantiate(model);
                try
                {
                    var all = go.GetComponentsInChildren<Transform>(true);
                    log.AppendLine("  bones: " + string.Join(" ", all.Select(t => t.name)));
                    var hips = all.FirstOrDefault(t => t.name.EndsWith("Hips") || t.name == "pelvis");
                    var lhand = all.FirstOrDefault(t => t.name.EndsWith("LeftHand") || t.name == "hand_l");
                    var lfoot = all.FirstOrDefault(t => t.name.EndsWith("LeftFoot") || t.name == "foot_l");
                    var head = all.FirstOrDefault(t => t.name.EndsWith("Head") || t.name == "head");
                    log.AppendLine($"  rest: hips {hips?.position:F3} lhand {lhand?.position:F3} lfoot {lfoot?.position:F3} head {head?.position:F3} rootScale {go.transform.lossyScale}");
                    foreach (var clip in clips)
                        foreach (float f in new[] { 0f, .25f, .5f, .75f })
                        {
                            clip.SampleAnimation(go, clip.length * f);
                            log.AppendLine($"  {clip.name}@{f:F2}: hips {hips?.position:F3} head {head?.position:F3} lfoot {lfoot?.position:F3} lhand {lhand?.position:F3}");
                        }
                }
                finally { Object.DestroyImmediate(go); }
            }
            Directory.CreateDirectory(Folder("survey"));
            File.WriteAllText(Path.Combine(Folder("survey"), "swim_sources.txt"), log.ToString());
        }

        public static void Shots(string label, Vector3 grotto, Bounds pool)
        {
            var views = new (string name, Vector3 eye, Vector3 at)[]
            {
                ("a_from_shallow_end", new Vector3(pool.center.x, 1.7f, pool.min.z - 3f), grotto + new Vector3(0, 1.6f, 0)),
                ("b_mid_pool_side", new Vector3(pool.max.x + 4.5f, 1.7f, pool.center.z + 4f), grotto + new Vector3(0, 1.4f, -1f)),
                ("c_close_deep_end", new Vector3(pool.center.x - 1.5f, 1.65f, pool.max.z - 9f), grotto + new Vector3(0, 1.4f, 0)),
                ("d_high_overview", new Vector3(pool.max.x + 10f, 9f, pool.max.z - 12f), grotto + new Vector3(0, 1f, 0)),
                ("e_west_side", new Vector3(pool.min.x - 5f, 1.7f, pool.max.z - 6f), grotto + new Vector3(0, 1.4f, 0)),
                ("f_behind", new Vector3(pool.center.x + 4f, 2.2f, pool.max.z + 9f), grotto + new Vector3(0, 1.4f, 0)),
                ("g_spa_and_lounge", new Vector3(pool.max.x + 2.5f, 2.1f, pool.min.z - 12.5f), new Vector3(pool.center.x, 0.8f, pool.min.z - 3.5f)),
                ("h_outdoor_bar", new Vector3(49.2f, 1.85f, 102.2f), new Vector3(43.4f, 1.15f, 108.0f)),
                ("i_deck_loungers", new Vector3(pool.min.x - 4.2f, 1.65f, pool.min.z + 0.5f), new Vector3(pool.center.x - 1.5f, 0.6f, pool.center.z + 2f)),
                ("j_cave_interior", new Vector3(pool.center.x - 1.2f, 0.75f, pool.max.z - 4.4f), new Vector3(pool.center.x + 0.6f, 0.65f, pool.max.z + 1.5f)),
            };
            var go = new GameObject("Grotto survey camera");
            var cam = go.AddComponent<Camera>(); cam.enabled = false; cam.allowHDR = true; cam.fieldOfView = 62f; cam.nearClipPlane = .05f; cam.farClipPlane = 600f;
            go.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing = true;
            var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            cam.targetTexture = rt;
            var work = new GameObject("Work light").AddComponent<Light>(); work.type = LightType.Directional; work.intensity = 0f; work.shadows = LightShadows.Soft;
            work.transform.rotation = Quaternion.Euler(42f, -35f, 0f);
            try
            {
                foreach (bool lit in new[] { false, true })
                {
                    work.intensity = lit ? 1.6f : 0f;
                    foreach (var v in views)
                    {
                        go.transform.SetPositionAndRotation(v.eye, Quaternion.LookRotation(v.at - v.eye));
                        cam.Render(); cam.Render();
                        var prev = RenderTexture.active; RenderTexture.active = rt;
                        tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply(); RenderTexture.active = prev;
                        File.WriteAllBytes(Path.Combine(Folder(label), (lit ? "lit_" : "night_") + v.name + ".png"), tex.EncodeToPNG());
                    }
                }
            }
            finally { cam.targetTexture = null; Object.DestroyImmediate(go); Object.DestroyImmediate(work.gameObject); rt.Release(); Object.DestroyImmediate(rt); Object.DestroyImmediate(tex); }
        }
    }
}
#endif
