#if UNITY_EDITOR
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectHollywood.Editor
{
    // Prints each home's frame and the heights of its floors, ceilings and wall linings (home space), for the surface pass.
    public static class HomeStructureProbe
    {
        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/DetroitNeighborhood.unity", OpenSceneMode.Single);
            var sb = new StringBuilder();
            var homes = GameObject.Find("07 Furnished households and daily life").transform.Cast<Transform>().Where(t => t.name.StartsWith("Home ")).ToArray();
            var lots = GameObject.Find("02 Modular Detroit lots").transform;
            for (int i = 0; i < homes.Length; i++)
            {
                var home = homes[i]; var house = lots.GetChild(i).Find("HOUSE");
                sb.AppendLine($"{home.name}: pos {home.position:F2} yaw {home.eulerAngles.y:F0}  lot {lots.GetChild(i).name}");
                foreach (var r in house.GetComponentsInChildren<Renderer>(true).Where(r => r.transform.parent == house || r.transform.parent.parent == house).Take(60))
                {
                    var b = r.bounds; var lo = home.InverseTransformPoint(b.min); var hi = home.InverseTransformPoint(b.max);
                    sb.AppendLine($"   {r.name,-34} y {Mathf.Min(lo.y, hi.y):F2}..{Mathf.Max(lo.y, hi.y):F2}  {r.sharedMaterial?.name}  enabled={r.enabled}");
                }
            }
            Directory.CreateDirectory("Recordings/SurfaceSurvey");
            File.WriteAllText("Recordings/SurfaceSurvey/homes.txt", sb.ToString());
        }
    }
}
#endif
