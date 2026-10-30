#if UNITY_EDITOR
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using ProjectHollywood.Interaction;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectHollywood.Editor
{
    // A floor plan in text: solid colliders, doors, hiding spots and lights inside a box (REGION_BOX="cx,cy,cz,sx,sy,sz").
    public static class RegionLayoutProbe
    {
        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/DetroitNeighborhood.unity", OpenSceneMode.Single);
            var n = (Environment.GetEnvironmentVariable("REGION_BOX") ?? "83,1.5,-41,18,3,14").Split(',').Select(v => float.Parse(v, CultureInfo.InvariantCulture)).ToArray();
            var box = new Bounds(new Vector3(n[0], n[1], n[2]), new Vector3(n[3], n[4], n[5]));
            var sb = new StringBuilder($"Region {box.center} size {box.size}\n== solid colliders ==\n");
            string P(Transform t) { string p = t.name; for (int i = 0; i < 2 && t.parent; i++) { t = t.parent; p = t.name + "/" + p; } return p; }
            foreach (var c in UnityEngine.Object.FindObjectsByType<Collider>(FindObjectsInactive.Exclude).Where(c => !c.isTrigger && c.enabled && c.bounds.Intersects(box)).OrderBy(c => c.bounds.center.x))
            {
                var b = c.bounds; if (b.size.x > 60 || b.size.z > 60) continue;
                sb.AppendLine($"  x {b.min.x,6:F2}..{b.max.x,6:F2}  z {b.min.z,7:F2}..{b.max.z,7:F2}  y {b.min.y,5:F2}..{b.max.y,5:F2}  {P(c.transform)}");
            }
            sb.AppendLine("== doors ==");
            foreach (var d in UnityEngine.Object.FindObjectsByType<DoorInteractable>(FindObjectsInactive.Exclude).Where(d => box.Contains(d.transform.position)))
                sb.AppendLine($"  {d.transform.position:F2} yaw {d.transform.eulerAngles.y:F0} {P(d.transform)}");
            sb.AppendLine("== hiding spots ==");
            foreach (var h in UnityEngine.Object.FindObjectsByType<HidingSpotInteractable>(FindObjectsInactive.Exclude).Where(h => box.Contains(h.transform.position)))
                sb.AppendLine($"  {h.transform.position:F2} entry {(h.entryPoint ? h.entryPoint.position : Vector3.zero):F2} {h.name}");
            sb.AppendLine("== lights ==");
            foreach (var l in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude).Where(l => box.Contains(l.transform.position)))
                sb.AppendLine($"  {l.transform.position:F2} {l.type} {l.intensity:F1} range {l.range:F1} {P(l.transform)}");
            Directory.CreateDirectory("Recordings/SurfaceSurvey");
            File.WriteAllText("Recordings/SurfaceSurvey/region.txt", sb.ToString());
        }
    }
}
#endif
