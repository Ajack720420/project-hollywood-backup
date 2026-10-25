#if UNITY_EDITOR
using System.IO;
using System.Text;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectHollywood.Editor
{
    // Prints where the block's lots and houses sit in the scene, and two lots' HOUSE hierarchy (3 levels), for HouseLayout.
    public static class HouseHierarchyProbe
    {
        public static void Run()
        {
            var scene = EditorSceneManager.OpenScene("Assets/_Project/Scenes/DetroitNeighborhood.unity", OpenSceneMode.Single);
            var sb = new StringBuilder();
            foreach (var root in scene.GetRootGameObjects())
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                    if (t.name == "02 Modular Detroit lots") sb.AppendLine("lots at: " + Path(t) + " active=" + t.gameObject.activeInHierarchy);
            var lots = GameObject.Find("02 Modular Detroit lots");
            if (lots != null)
                for (int i = 0; i < Mathf.Min(2, lots.transform.childCount); i++)
                {
                    var lot = lots.transform.GetChild(i);
                    sb.AppendLine("LOT " + lot.name);
                    Dump(lot, 0, sb);
                }
            Directory.CreateDirectory("Recordings/HouseWindows_2026-10-25");
            File.WriteAllText("Recordings/HouseWindows_2026-10-25/hierarchy.txt", sb.ToString());
        }

        static void Dump(Transform t, int depth, StringBuilder sb)
        {
            if (depth > 3) return;
            foreach (Transform c in t)
            {
                var r = c.GetComponent<Renderer>(); var col = c.GetComponent<Collider>();
                sb.AppendLine(new string(' ', depth * 3 + 3) + c.name + (r ? $"  [renderer {r.bounds.size:F1}]" : "") + (col ? $"  [{col.GetType().Name}]" : "") + $"  children={c.childCount}");
                if (c.childCount < 40) Dump(c, depth + 1, sb);
            }
        }

        static string Path(Transform t) { var s = t.name; while (t.parent) { t = t.parent; s = t.name + "/" + s; } return s; }
    }
}
#endif
