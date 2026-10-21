#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectHollywood.Editor.Expansion
{
    // Read-only findings for the 2026-10-20 polish pass: dead emissives, plants standing on walks, signage, light spread.
    public static class LevelPolishAudit
    {
        const string Out = "Recordings/LevelPolish_2026-10-20/audit.txt";

        public static void Run()
        {
            var scene = EditorSceneManager.OpenScene(ExpansionBuilder.ScenePath, OpenSceneMode.Single);
            var sb = new StringBuilder();
            var renderers = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Renderer>(true)).ToList();

            sb.AppendLine("== Emissive colour set but not rendering (keyword off or GI flags None) ==");
            var mats = new Dictionary<Material, int>();
            foreach (var r in renderers)
                foreach (var m in r.sharedMaterials)
                    if (m) mats[m] = mats.TryGetValue(m, out int c) ? c + 1 : 1;
            foreach (var kv in mats.OrderBy(k => AssetDatabase.GetAssetPath(k.Key)))
            {
                var m = kv.Key;
                if (!m.HasProperty("_EmissionColor")) continue;
                var e = m.GetColor("_EmissionColor");
                if (e.maxColorComponent < .02f) continue;
                bool kw = m.IsKeywordEnabled("_EMISSION");
                var gi = m.globalIlluminationFlags;
                string flag = !kw ? "KEYWORD-OFF" : (gi & (MaterialGlobalIlluminationFlags.RealtimeEmissive | MaterialGlobalIlluminationFlags.BakedEmissive)) == 0 ? "GI-NONE" : "ok";
                sb.AppendLine($"  [{flag}] {AssetDatabase.GetAssetPath(m)} :: {m.name} shader={m.shader.name} e={e} uses={kv.Value}");
            }

            sb.AppendLine("== Tall plants overlapping walk/path/paving surfaces ==");
            bool IsWalk(Renderer r)
            {
                string n = r.name.ToLowerInvariant();
                return (n.Contains("walk") || n.Contains("path") || n.Contains("paver") || n.Contains("paving") || n.Contains("sidewalk") || n.Contains("deck") || n.Contains("terrace"))
                    && r.bounds.size.y < .6f && Mathf.Max(r.bounds.size.x, r.bounds.size.z) > 2f;
            }
            bool IsPlant(Renderer r)
            {
                string n = (r.name + "|" + (r.transform.parent ? r.transform.parent.name : "")).ToLowerInvariant();
                return (n.Contains("tree") || n.Contains("cypress") || n.Contains("palm") || n.Contains("oak") || n.Contains("maple") || n.Contains("pine")
                        || n.Contains("birch") || n.Contains("conifer") || n.Contains("shrub") || n.Contains("bush") || n.Contains("veg") || n.Contains("fern"))
                    && r.bounds.size.y > 1.5f;
            }
            var walks = renderers.Where(IsWalk).ToList();
            foreach (var p in renderers.Where(IsPlant))
            {
                // Trunk footprint: a small square at the bottom-centre of the plant's bounds.
                var c = p.bounds.center; var foot = new Rect(c.x - .35f, c.z - .35f, .7f, .7f);
                foreach (var w in walks)
                {
                    var wb = w.bounds;
                    if (Mathf.Abs(wb.max.y - p.bounds.min.y) > 1.2f) continue;
                    if (!new Rect(wb.min.x, wb.min.z, wb.size.x, wb.size.z).Overlaps(foot)) continue;
                    sb.AppendLine($"  {Path(p.transform)} at {c:F1} h={p.bounds.size.y:F1} on {Path(w.transform)} {wb.center:F1}/{wb.size:F1}");
                    break;
                }
            }

            sb.AppendLine("== Signs ==");
            foreach (var t in scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Transform>(true)))
            {
                string n = t.name.ToLowerInvariant();
                if (!(n.Contains("sign") || n.Contains("logo") || n.Contains("letter") || n.Contains("monument"))) continue;
                var tm = t.GetComponent<TextMesh>(); var r = t.GetComponent<Renderer>();
                sb.AppendLine($"  {Path(t)} pos={t.position:F1} fwd={t.forward:F2} active={t.gameObject.activeInHierarchy}"
                    + (tm ? $" text='{tm.text}' col={tm.color}" : "") + (r && r.sharedMaterial ? $" mat={r.sharedMaterial.name}" : ""));
            }

            sb.AppendLine("== Lights by area (x,z 20 m cells) ==");
            foreach (var g in Object.FindObjectsByType<Light>().Where(l => l.type != LightType.Directional && l.isActiveAndEnabled)
                         .GroupBy(l => (Mathf.FloorToInt(l.transform.position.x / 20) * 20, Mathf.FloorToInt(l.transform.position.z / 20) * 20)).OrderBy(g => g.Key.Item2).ThenBy(g => g.Key.Item1))
                sb.AppendLine($"  cell x{g.Key.Item1} z{g.Key.Item2}: {g.Count()} lights, sum intensity {g.Sum(l => l.intensity):F0}, shadowed {g.Count(l => l.shadows != LightShadows.None)}");

            sb.AppendLine("== Doors (mansion and shops) ==");
            foreach (var d in Object.FindObjectsByType<ProjectHollywood.Interaction.DoorInteractable>())
                if (d.transform.position.z > 40 || d.transform.position.x > 45)
                    sb.AppendLine($"  {Path(d.transform)} pos={d.transform.position:F1} fwd={d.transform.forward:F2}");

            sb.AppendLine("== Large floor materials ==");
            foreach (var r in renderers.Where(r => r.name.ToLowerInvariant().Contains("floor") && r.sharedMaterial).GroupBy(r => r.sharedMaterial).Take(60))
            {
                var m = r.Key;
                string col = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor").ToString() : "-";
                string sm = m.HasProperty("_Smoothness") ? m.GetFloat("_Smoothness").ToString("F2") : "-";
                sb.AppendLine($"  {m.name} base={col} smooth={sm} tex={(m.HasProperty("_BaseMap") && m.GetTexture("_BaseMap") ? m.GetTexture("_BaseMap").name : "none")} n={r.Count()} e.g. {Path(r.First().transform)}");
            }

            sb.AppendLine("== Render settings ==");
            sb.AppendLine($"  ambient mode={RenderSettings.ambientMode} sky={RenderSettings.ambientSkyColor} eq={RenderSettings.ambientEquatorColor} ground={RenderSettings.ambientGroundColor} light={RenderSettings.ambientLight} intensity={RenderSettings.ambientIntensity}");
            sb.AppendLine($"  fog={RenderSettings.fog} mode={RenderSettings.fogMode} col={RenderSettings.fogColor} density={RenderSettings.fogDensity} start={RenderSettings.fogStartDistance} end={RenderSettings.fogEndDistance}");
            File.WriteAllText(Out, sb.ToString());
        }

        static string Path(Transform t)
        {
            var parts = new List<string>();
            for (; t; t = t.parent) parts.Add(t.name);
            parts.Reverse();
            return string.Join("/", parts.Skip(Mathf.Max(0, parts.Count - 4)));
        }
    }
}
#endif
