#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object=UnityEngine.Object;

namespace ProjectHollywood.Editor
{
    public static partial class OtherLevelsTreePolish
    {
        public static void VerifyGroundSaved()
        {
            CheckMansion();
            foreach(string level in Levels)
            {
                EditorSceneManager.OpenScene(SceneFolder+level+".unity",OpenSceneMode.Single);Guard();
                AuditGround(level,Sources(level));
            }
            var palm=AssetDatabase.LoadAssetAtPath<Material>(Assets+"/Materials/LA Palm bark PBR.mat");
            palm.SetFloat("_BumpScale",.22f);EditorUtility.SetDirty(palm);AssetDatabase.SaveAssets();CheckMansion();
        }

        static void AuditGround(string level,Bindings records)
        {
            Physics.SyncTransforms();
            var supporting=new HashSet<Collider>(Object.FindObjectsByType<Collider>(FindObjectsSortMode.None).Where(c=>
                c.enabled && c.gameObject.activeInHierarchy &&
                (PathOf(c.transform).StartsWith("01 Streets and sidewalks/",StringComparison.Ordinal)
                 || c.name=="Woodland floor with trail loop" || c.name=="Park snow" || c.name=="Garden snow")));
            var cache=new Dictionary<(Mesh,int),Vector3[]>();var sourceCache=new Dictionary<(string,string),Vector3[]>();
            int samples=0,trees=0,uncovered=0;float gap=float.NegativeInfinity;
            var failures=new List<string>();
            foreach(var record in records.trees)
            {
                var r=Resolve(record.renderer);var mesh=r.GetComponent<MeshFilter>().sharedMesh;int slot=record.barkSlots.Length>0?record.barkSlots[0]:0;
                if(!cache.TryGetValue((mesh,slot),out var points))
                {
                    var vertices=mesh.vertices;var used=mesh.GetTriangles(slot).Distinct().ToArray();
                    // Tree assets use Y-up for the kit/NYC and Z-up for the recovered palms/cypress.
                    bool zUp=record.kind=="Palm"||record.kind=="Cypress";
                    float height(Vector3 p)=>zUp?p.z:p.y;
                    float bottom=used.Min(i=>height(vertices[i]));
                    points=used.Where(i=>height(vertices[i])<bottom+.04f).Select(i=>vertices[i]).Distinct().ToArray();
                    cache[(mesh,slot)]=points;
                }
                var sourceKey=(record.mesh,record.meshName);
                if(!sourceCache.TryGetValue(sourceKey,out var original))sourceCache[sourceKey]=original=LoadMesh(record.mesh,record.meshName).vertices;
                // The old foot gives a stable ray origin, independent of how far the new base is buried.
                float oldBottom=original.Min(p=>r.transform.TransformPoint(p).y);
                bool hitTree=false;float worst=float.NegativeInfinity;
                foreach(var local in points.Take(32))
                {
                    var p=r.transform.TransformPoint(local);var ray=new Ray(new Vector3(p.x,oldBottom+2,p.z),Vector3.down);
                    var hits=Physics.RaycastAll(ray,5,~0,QueryTriggerInteraction.Ignore).Where(h=>supporting.Contains(h.collider)&&h.normal.y>.35f).ToArray();
                    if(hits.Length==0)continue;
                    float soil=hits.Max(h=>h.point.y);float value=p.y-soil;gap=Mathf.Max(gap,value);worst=Mathf.Max(worst,value);samples++;hitTree=true;
                }
                if(hitTree)trees++;else uncovered++;
                if(worst>.005f)failures.Add($"{record.kind} {record.path}: base {worst:F5}m above surface");
            }
            var log=new StringBuilder($"{level}: {samples} real collider ray samples across {trees} trees; highest sampled foot {gap:F5}m relative to soil/snow; {uncovered} trees without collider coverage.\n");
            foreach(var failure in failures)log.AppendLine("FAIL "+failure);
            File.WriteAllText(Output+"/"+level+"-ground-contact.txt",log.ToString());
            if(samples==0||failures.Count>0)throw new InvalidOperationException(level+": actual soil contact failed on "+failures.Count+" trees. See ground-contact report.");
            Debug.Log("[OtherLevelTrees] PASS actual ground contact. "+log);
        }
    }
}
#endif
