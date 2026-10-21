#if UNITY_EDITOR
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectHollywood.Editor.Expansion
{
    public static class StorefrontBrandingAudit
    {
        public const string Output = "Recordings/StorefrontBranding_2026-10-20";
        public static Bounds LocalBounds(Transform frame, Transform node)
        {
            var b = new Bounds(); bool first = true;
            foreach (var r in node.GetComponentsInChildren<Renderer>(true))
            {
                if (r.name.Contains("LOD") && !r.name.Contains("LOD0")) continue;
                var w = r.bounds;
                for (int i=0;i<8;i++)
                {
                    var p = frame.InverseTransformPoint(w.center + Vector3.Scale(w.extents,
                        new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1)));
                    if(first) { b = new Bounds(p,Vector3.zero); first=false; } else b.Encapsulate(p);
                }
            }
            return b;
        }

        public static void Inspect()
        {
            Directory.CreateDirectory(Output);
            var scene = EditorSceneManager.OpenScene(ExpansionBuilder.ScenePath, OpenSceneMode.Single);
            var sb = new StringBuilder();
            foreach (var root in scene.GetRootGameObjects().Where(g=>g.name.StartsWith("11 Combover") || g.name.StartsWith("12 Wal-Debt")))
            {
                sb.AppendLine(root.name + " " + root.transform.position + " / " + root.transform.eulerAngles);
                foreach(var t in root.GetComponentsInChildren<Transform>(true).Where(t=>t.name.Contains("Menu")||t.name.Contains("Poster")||t.name.Contains("Business")||t.name.Contains("Kiosk")||t.name.Contains("sign")||t.name.Contains("fascia")))
                    sb.AppendLine($"  {t.name}: pos={t.localPosition:F3} rot={t.localEulerAngles:F1} bounds={LocalBounds(root.transform,t).center:F3} / {LocalBounds(root.transform,t).size:F3}");
            }
            File.WriteAllText(Output+"/original_signs.txt", sb.ToString());
            foreach(var (name,from,to) in Views)
                ExpansionCapture.View("../../../"+Output+"/before_"+name+".png",from,to,62,1600,900,300);
        }

        public static readonly (string, Vector3, Vector3)[] Views =
        {
            ("waldebt",new Vector3(40,2.2f,-23),new Vector3(61,4,-29)),
            ("combover",new Vector3(41,2.1f,22),new Vector3(61,2.5f,22)),
            ("counter",ExpansionRestaurant.Local(-1,-3,1.7f),ExpansionRestaurant.Local(-1,-12,2)),
            ("dining",ExpansionRestaurant.Local(-7.8f,-2,1.7f),ExpansionRestaurant.Local(3,-11.8f,1.8f)),
            ("brandwall",ExpansionRestaurant.Local(1,-7,1.7f),ExpansionRestaurant.Local(-6.6f,-11.9f,1.7f)),
        };
    }
}
#endif
