#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.RoadNetwork
{
    // 2026-12-12 survey of Detroit's streets ("some parts aren't connected, it spawns out of nowhere; the roads should lead
    // to the exit"). Read only: lists the low, wide surfaces and what stands on the ground near the roads, samples the
    // ground on a 1 m grid, and shoots plans (cut at 3 m, so canopies and roofs are out of the way) and eye-level views of
    // every road end and both exits. The same views are shot before and after DetroitRoadNetwork.
    // Batch: -executeMethod ProjectHollywood.Editor.RoadNetwork.DetroitRoadSurvey.Run   (ROAD_LABEL=before|after...)
    public static class DetroitRoadSurvey
    {
        public const string Out = "Recordings/RoadNetwork_2026-12-12";
        public const string ScenePath = "Assets/_Project/Scenes/DetroitNeighborhood.unity";

        public static void Run()
        {
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            Survey(Environment.GetEnvironmentVariable("ROAD_LABEL") ?? "before");
        }

        public static void Survey(string label)
        {
            string dir = Out + "/" + label; Directory.CreateDirectory(dir);
            Physics.SyncTransforms();
            Lists(dir); Grid(dir); Views(dir);
            Debug.Log("[DetroitRoadSurvey] " + label + " done");
        }

        static string PathOf(Transform t) => t.parent == null ? t.name : PathOf(t.parent) + "/" + t.name;

        static void Lists(string dir)
        {
            var low = new StringBuilder(); var props = new StringBuilder();
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include).OrderBy(r => PathOf(r.transform), StringComparer.Ordinal))
            {
                var b = r.bounds; var f = r.GetComponent<MeshFilter>();
                string row = string.Format(inv, "{0}\t{1}\t{2:F2}\t{3:F2}\t{4:F2}\t{5:F2}\t{6:F3}\t{7:F3}\t{8}\t{9}\t{10}", PathOf(r.transform), r.enabled && r.gameObject.activeInHierarchy ? 1 : 0,
                    b.min.x, b.max.x, b.min.z, b.max.z, b.min.y, b.max.y, string.Join("|", r.sharedMaterials.Select(m => m ? m.name : "-")), f && f.sharedMesh ? f.sharedMesh.name : "-", r.TryGetComponent<Collider>(out var c) && c.enabled ? "col" : "");
                if (b.size.y < .7f && b.max.y < 1f && b.min.y > -1f && b.size.x * b.size.z > 3f) low.AppendLine(row);
                else if (b.min.y < 1.2f && b.max.y > -.5f) props.AppendLine(row);
            }
            File.WriteAllText(dir + "/low_surfaces.tsv", low.ToString()); File.WriteAllText(dir + "/props.tsv", props.ToString());
            var cols = new StringBuilder();
            foreach (var c in Object.FindObjectsByType<Collider>(FindObjectsInactive.Exclude).Where(c => c.enabled).OrderBy(c => PathOf(c.transform), StringComparer.Ordinal))
            {
                var b = c.bounds; if (b.min.y > 2f || b.max.y < -1f) continue;
                cols.AppendLine(string.Format(inv, "{0}\t{1}\t{2:F2}\t{3:F2}\t{4:F2}\t{5:F2}\t{6:F3}\t{7:F3}\t{8}\t{9}", PathOf(c.transform), c.GetType().Name, b.min.x, b.max.x, b.min.z, b.max.z, b.min.y, b.max.y, c.isTrigger ? "trigger" : "", LayerMask.LayerToName(c.gameObject.layer)));
            }
            File.WriteAllText(dir + "/colliders.tsv", cols.ToString());
            var lights = new StringBuilder();
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsInactive.Include))
                lights.AppendLine($"{PathOf(l.transform)}\t{l.type}\t{l.transform.position:F2}\t{l.range:F1}\t{l.intensity:F2}\t{l.color}\t{l.enabled && l.gameObject.activeInHierarchy}");
            File.WriteAllText(dir + "/lights.tsv", lights.ToString());
        }

        // What the feet stand on, every metre: height and collider.
        static void Grid(string dir)
        {
            var names = new Dictionary<string, int>(); var rows = new StringBuilder();
            for (int z = -125; z <= 100; z++)
            {
                for (int x = -128; x <= 168; x++)
                {
                    // From just under head height, so canopies, lamps and wires don't hide the ground.
                    if (Physics.Raycast(new Vector3(x + .5f, Mathf.Abs(x) > 66 ? 20f : 2.2f, z + .5f), Vector3.down, out var hit, 40f, ~0, QueryTriggerInteraction.Ignore))
                    {
                        string n = hit.collider.name; if (!names.TryGetValue(n, out int id)) names[n] = id = names.Count;
                        rows.Append(x).Append('\t').Append(z).Append('\t').Append(hit.point.y.ToString("F3", System.Globalization.CultureInfo.InvariantCulture)).Append('\t').Append(id).Append('\n');
                    }
                }
            }
            File.WriteAllText(dir + "/grid.tsv", rows.ToString());
            File.WriteAllLines(dir + "/grid_names.tsv", names.OrderBy(p => p.Value).Select(p => p.Value + "\t" + p.Key));
        }

        static readonly (string name, Vector3 at, Vector3 look, float fov)[] Eyes =
        {
            ("w1_street_west_end", new Vector3(-30f, 1.7f, 0f), new Vector3(-60f, .8f, 0f), 60f),
            ("w2_street_to_west_gate", new Vector3(-46f, 1.7f, -2f), new Vector3(-72f, 1.5f, 0f), 65f),
            ("w3_west_gate_outside", new Vector3(-69f, 1.7f, 0f), new Vector3(-100f, 1.5f, 0f), 65f),
            ("w4_west_gate_back", new Vector3(-70f, 2.6f, 1.5f), new Vector3(-40f, .5f, 0f), 65f),
            ("w5_nw_alley_end", new Vector3(-36f, 1.7f, 41.5f), new Vector3(-60f, .8f, 41.5f), 65f),
            ("w6_sw_alley_end", new Vector3(-36f, 1.7f, -41.5f), new Vector3(-60f, .8f, -41.5f), 65f),
            ("w7_west_road_north", new Vector3(-53f, 2.4f, -8f), new Vector3(-53f, .5f, 30f), 65f),
            ("w8_west_road_south", new Vector3(-53f, 2.4f, 8f), new Vector3(-53f, .5f, -30f), 65f),
            ("w9_west_junction_high", new Vector3(-36f, 11f, -14f), new Vector3(-58f, 0f, 2f), 65f),
            ("e1_street_east", new Vector3(34f, 1.7f, 0f), new Vector3(70f, .8f, 0f), 60f),
            ("e2_spur_to_gate", new Vector3(50f, 1.7f, -1f), new Vector3(110f, 1.2f, 0f), 60f),
            ("e3_lot_to_gate", new Vector3(84f, 1.7f, 0f), new Vector3(112f, 1.2f, 0f), 65f),
            ("e4_east_gate_outside", new Vector3(107f, 1.7f, 0f), new Vector3(140f, 1.5f, 0f), 65f),
            ("e5_east_gate_back", new Vector3(108f, 2.6f, 1.5f), new Vector3(60f, .5f, 0f), 65f),
            ("e6_east_junction_high", new Vector3(42f, 12f, -16f), new Vector3(66f, 0f, 2f), 65f),
            ("s1_spur_south_end", new Vector3(54f, 1.7f, -32f), new Vector3(54f, .5f, -56f), 65f),
            ("s2_south_lane", new Vector3(70f, 1.7f, -52f), new Vector3(48f, .5f, -50f), 65f),
            ("s3_south_corner_high", new Vector3(44f, 10f, -36f), new Vector3(62f, 0f, -54f), 65f),
            ("n1_spur_north_end", new Vector3(54f, 1.7f, 26f), new Vector3(54f, .5f, 50f), 65f),
            ("n2_north_lane", new Vector3(74f, 1.7f, 36f), new Vector3(50f, .5f, 38f), 65f),
            ("n3_north_corner_high", new Vector3(44f, 10f, 28f), new Vector3(62f, 0f, 44f), 65f),
            ("c1_service_court_north", new Vector3(98f, 1.7f, 4f), new Vector3(98f, .5f, 40f), 65f),
            ("c2_service_court_south", new Vector3(98f, 1.7f, -4f), new Vector3(98f, .5f, -50f), 65f),
            ("d1_private_drive", new Vector3(4f, 1.7f, 40f), new Vector3(8f, 1f, 70f), 65f),
            ("d2_alley_to_drive", new Vector3(-14f, 1.7f, 41.5f), new Vector3(20f, .8f, 43f), 65f),
            ("a1_ne_alley_link", new Vector3(36f, 1.7f, 41.5f), new Vector3(60f, .6f, 40f), 65f),
            ("a2_se_alley_link", new Vector3(36f, 1.7f, -41.5f), new Vector3(60f, .6f, -42f), 65f),
        };

        static void Views(string dir)
        {
            RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(.85f, .85f, .85f); RenderSettings.fog = false;
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude).Where(r => r.name.StartsWith("Drifting ground mist"))) r.enabled = false;
            Plan(dir + "/plan_all.jpg", new Vector3(19f, 2.6f, 10f), 112f, 160f, 1500);
            Plan(dir + "/plan_west.jpg", new Vector3(-62f, 2.6f, 0f), 50f, 160f, 1200);
            Plan(dir + "/plan_block.jpg", new Vector3(0f, 2.6f, 0f), 50f, 160f, 1200);
            Plan(dir + "/plan_east.jpg", new Vector3(80f, 2.6f, 0f), 50f, 160f, 1200);
            Plan(dir + "/plan_south_east.jpg", new Vector3(70f, 2.6f, -45f), 28f, 160f, 1000);
            Plan(dir + "/plan_north_east.jpg", new Vector3(62f, 2.6f, 38f), 28f, 160f, 1000);
            Plan(dir + "/plan_drive.jpg", new Vector3(5f, 2.6f, 62f), 30f, 160f, 1000);
            foreach (var (name, at, look, fov) in Eyes) Eye(dir + "/" + name + ".jpg", at, look, fov);
        }

        static void Plan(string file, Vector3 at, float half, float depth, int size)
        {
            var go = new GameObject("Plan camera"); var cam = go.AddComponent<Camera>();
            cam.orthographic = true; cam.orthographicSize = half; go.transform.SetPositionAndRotation(at, Quaternion.Euler(90, 0, 0));
            cam.nearClipPlane = .02f; cam.farClipPlane = depth; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(1, 0, 1);
            Save(cam, file, size, size); Object.DestroyImmediate(go);
        }

        static void Eye(string file, Vector3 at, Vector3 look, float fov)
        {
            var go = new GameObject("Eye camera"); var cam = go.AddComponent<Camera>();
            cam.fieldOfView = fov; cam.nearClipPlane = .05f; cam.farClipPlane = 300f; go.transform.SetPositionAndRotation(at, Quaternion.LookRotation(look - at));
            Save(cam, file, 1280, 720); Object.DestroyImmediate(go);
        }

        static void Save(Camera cam, string file, int w, int h)
        {
            var rt = new RenderTexture(w, h, 24); cam.targetTexture = rt; cam.useOcclusionCulling = false; cam.Render();
            RenderTexture.active = rt; var tex = new Texture2D(w, h, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
            RenderTexture.active = null; File.WriteAllBytes(file, tex.EncodeToJPG(82)); cam.targetTexture = null;
            Object.DestroyImmediate(rt); Object.DestroyImmediate(tex);
        }
    }
}
#endif
