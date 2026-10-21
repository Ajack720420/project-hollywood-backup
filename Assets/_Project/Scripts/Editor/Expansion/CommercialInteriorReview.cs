#if UNITY_EDITOR
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectHollywood.Editor.Expansion
{
    public static class CommercialInteriorReview
    {
        public const string Output="Recordings/CommercialInteriors_2026-10-20";
        public static Transform Restaurant,Store;
        public static void Load()
        {
            var scene=EditorSceneManager.OpenScene(ExpansionBuilder.ScenePath,OpenSceneMode.Single);
            Restaurant=scene.GetRootGameObjects().Single(g=>g.name==ExpansionRestaurant.RootName).transform;
            Store=scene.GetRootGameObjects().Single(g=>g.name==ExpansionStore.RootName).transform;
            Directory.CreateDirectory(Output);Physics.SyncTransforms();
        }
        public static void Inspect()
        {
            Load();var report=new StringBuilder();
            foreach(var root in new[]{Restaurant,Store})
            {
                report.AppendLine(root.name);
                var items=root.GetComponentsInChildren<Transform>(true).Where(t=>t.name.StartsWith("RI_Fast_")||t.name.Contains("Placed_")||t.name.StartsWith("DSS_STOCK")||t.name.Contains("Fountain"));
                foreach(var t in items)
                {
                    if(t.name.Contains("LOD")||t.parent.name.Contains("LOD"))continue;
                    var b=StorefrontBrandingAudit.LocalBounds(root,t);
                    report.AppendLine($"{Path(t,root)} | p {root.InverseTransformPoint(t.position):F3} | yaw {(Quaternion.Inverse(root.rotation)*t.rotation).eulerAngles.y:F1} | centre {b.center:F3} | size {b.size:F3}");
                }
            }
            File.WriteAllText(Output+"/inventory.txt",report.ToString());Capture("before");
        }
        static string Path(Transform t,Transform root){string name=t.name;while(t.parent&&t.parent!=root){t=t.parent;name=t.name+"/"+name;}return name;}
        public static void Capture(string prefix)
        {
            foreach(var v in Views)
            {
                var frame=v.store?Store:Restaurant;
                ExpansionCapture.View("../../../"+Output+"/"+prefix+"_"+v.name+".png",frame.TransformPoint(v.from),frame.TransformPoint(v.to),v.fov,1600,900,120);
            }
        }
        public static readonly (string name,bool store,Vector3 from,Vector3 to,float fov)[] Views={
            ("burger_counter",false,new Vector3(-1,1.65f,-6),new Vector3(0,1.15f,-11),66),
            ("burger_dining",false,new Vector3(-7.7f,1.65f,-2),new Vector3(0,1,-8.5f),66),
            ("burger_drinks",false,new Vector3(-5.7f,1.65f,-.8f),new Vector3(-7.8f,1.4f,-2.5f),60),
            ("burger_kitchen",false,new Vector3(-3.8f,1.65f,-13.2f),new Vector3(5.5f,1.15f,-14),70),
            ("store_checkouts",true,new Vector3(-10.5f,1.65f,2.2f),new Vector3(-3,1,5),65),
            ("store_grocery",true,new Vector3(-8.8f,1.65f,6.5f),new Vector3(-8.8f,1.3f,16),68),
            ("store_apparel",true,new Vector3(3,1.65f,6.2f),new Vector3(7.5f,1.1f,10),65),
            ("store_stockroom",true,new Vector3(-9,1.65f,23),new Vector3(1,1.2f,26),70)};
    }
}
#endif
