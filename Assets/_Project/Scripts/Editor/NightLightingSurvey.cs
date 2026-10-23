#if UNITY_EDITOR
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectHollywood.Editor.Tests
{
    // Opt-in survey of the Detroit scene for the night lighting: how the indoor probe sees each family home (ceiling and
    // wall hits at standing height over a grid), and the street lamps' fittings. Written to Recordings/LightingPass_2026-10-22/survey.txt.
    public sealed class NightLightingSurvey
    {
        [Test, Explicit]
        public void SurveyIndoorProbeAndStreetLamps()
        {
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/DetroitNeighborhood.unity", OpenSceneMode.Single);
            Physics.SyncTransforms();
            var log = new StringBuilder();
            const int mask = Physics.DefaultRaycastLayers;
            var finishes = GameObject.Find("08 Flint interior finishes and lighting").transform;
            foreach (Transform finish in finishes)
            {
                var renderers = finish.GetComponentsInChildren<Renderer>();
                if (renderers.Length == 0) continue;
                var b = renderers[0].bounds; foreach (var r in renderers) b.Encapsulate(r.bounds);
                int points = 0, indoors = 0; var ceil = new int[6]; var walls = new int[9];
                var firstUp = new System.Collections.Generic.Dictionary<string, int>();
                for (float x = b.min.x + .5f; x < b.max.x - .5f; x += 1f)
                    for (float z = b.min.z + .5f; z < b.max.z - .5f; z += 1f)
                    {
                        // Every floor under this column: walk down from the top.
                        float y = b.max.y + 1f;
                        for (int level = 0; level < 4; level++)
                        {
                            if (!Physics.Raycast(new Vector3(x, y, z), Vector3.down, out var floor, y - b.min.y + 1f, mask, QueryTriggerInteraction.Ignore)) break;
                            y = floor.point.y - .3f;
                            if (floor.normal.y < .8f) continue;
                            var p = floor.point + Vector3.up * 1.6f;
                            if (Physics.CheckSphere(p, .3f, mask, QueryTriggerInteraction.Ignore)) continue;
                            if (Physics.Raycast(p, Vector3.up, out var up, 9f, mask, QueryTriggerInteraction.Ignore))
                            { string k = up.collider.name + " @" + up.distance.ToString("F1"); firstUp[k] = firstUp.TryGetValue(k, out var n) ? n + 1 : 1; }
                            else firstUp["(nothing)"] = firstUp.TryGetValue("(nothing)", out var n0) ? n0 + 1 : 1;
                            int c = 0;
                            for (int i = 0; i < 5; i++)
                            {
                                Vector3 from = i == 0 ? p : p + Quaternion.Euler(0f, 45f + 90f * i, 0f) * Vector3.forward * NightLightingRules.CeilingSpread;
                                if (Physics.Raycast(from, Vector3.up, NightLightingRules.CeilingReach, mask, QueryTriggerInteraction.Ignore)) c++;
                            }
                            int w = 0;
                            for (int i = 0; i < 8; i++)
                            {
                                float a = i * Mathf.PI * 2f / 8;
                                if (Physics.Raycast(p, new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)), NightLightingRules.WallReach, mask, QueryTriggerInteraction.Ignore)) w++;
                            }
                            points++; ceil[c]++; walls[w]++;
                            if (NightLightingDirector.ProbeIndoors(p)) indoors++;
                        }
                    }
                log.AppendLine($"{finish.name}: bounds {b.min:F1}..{b.max:F1}, {points} standing points, indoors {indoors}");
                log.AppendLine("  ceilings hit 0..5: " + string.Join(" ", ceil) + "   walls hit 0..8: " + string.Join(" ", walls));
                foreach (var kv in firstUp.OrderByDescending(kv => kv.Value).Take(8)) log.AppendLine($"    up: {kv.Value} x {kv.Key}");
            }
            log.AppendLine();
            foreach (var light in Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude).Where(l => l.name == "Light source"))
            {
                var t = light.transform;
                float height = Physics.Raycast(t.position + t.forward * .2f, t.forward, out var hit, 40f, mask, QueryTriggerInteraction.Ignore) ? hit.distance + .2f : -1f;
                log.AppendLine($"Street lamp {t.position:F1} parent {t.parent?.name}/{t.parent?.parent?.name}: {light.type} int {light.intensity} range {light.range} angle {light.spotAngle} inner {light.innerSpotAngle} colour {light.color} shadows {light.shadows} enabled {light.enabled} throw {height:F1} to {hit.collider?.name}");
            }
            var path = Path.GetFullPath(Path.Combine(Application.dataPath, "../Recordings/LightingPass_2026-10-22/survey.txt"));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, log.ToString());
            Debug.Log("[LightingSurvey]\n" + log);
        }
    }
}
#endif
