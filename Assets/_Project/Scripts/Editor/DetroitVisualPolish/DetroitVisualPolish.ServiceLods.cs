#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.NeighborhoodArt
{
    public static partial class DetroitVisualPolish
    {
        const string ServiceLodFile=AssetRoot+"/service-lod-originals.json";
        const string ServicePartPrefix="ND_Service_Part";
        [Serializable] sealed class LodLevelRecord {public float height,fade;public string[] renderers;}
        [Serializable] sealed class LodGroupRecord
        {
            public string group;public float size;public Vector3 reference;public LodLevelRecord[] levels;
        }
        [Serializable] sealed class LodRecordList {public List<LodGroupRecord> groups=new List<LodGroupRecord>();}

        public static bool IsServiceDetail(Transform at)
        {
            for(;at;at=at.parent) if(at.name.StartsWith(ServicePrefix,StringComparison.Ordinal) || at.name==ServicePartPrefix) return true;
            return false;
        }

        static void RestoreServiceLods()
        {
            if(File.Exists(ServiceLodFile))
                foreach(var record in JsonUtility.FromJson<LodRecordList>(File.ReadAllText(ServiceLodFile)).groups)
                {
                    var group=Resolve<LODGroup>(record.group);if(!group) continue;
                    var levels=record.levels.Select(l=>new LOD(l.height,l.renderers.Select(Resolve<Renderer>).Where(r=>r).ToArray()){fadeTransitionWidth=l.fade}).ToArray();
                    group.SetLODs(levels);group.size=record.size;group.localReferencePoint=record.reference;
                }
            foreach(var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include).Where(t=>t.name==ServicePrefix || t.name==ServicePartPrefix).ToArray())
                Object.DestroyImmediate(t.gameObject);
        }

        // Fence details remain under the security perimeter. ReceiptWorldPresenter discovers and hides these short
        // renderers when a raid blows a gate, and restores them afterward. A district-wide batch would break that.
        static void AttachServicePart(MeshRenderer source,Model model)
        {
            var target=source.GetComponent<MeshFilter>().sharedMesh.bounds;
            var scale=V(target.size.x/model.bounds.size.x,target.size.y/model.bounds.size.y,target.size.z/model.bounds.size.z);
            var visual=new GameObject(ServicePartPrefix).transform;visual.SetParent(source.transform,false);
            visual.localPosition=target.center-Vector3.Scale(model.bounds.center,scale);visual.localScale=scale;
            foreach(var part in model.baked)
            {
                var go=new GameObject(part.material.name);go.transform.SetParent(visual,false);go.layer=source.gameObject.layer;
                go.AddComponent<MeshFilter>().sharedMesh=part.mesh;var r=go.AddComponent<MeshRenderer>();r.sharedMaterial=part.material;
                GameObjectUtility.SetStaticEditorFlags(go,StaticEditorFlags.ReflectionProbeStatic);
            }
        }

        static string ServiceKind(LODGroup group)=>group.name.Split(' ')[0];

        static void ApplyServiceLods()
        {
            var records=new LodRecordList();int detailRenderers=0;
            foreach(var group in ServiceGroups().ToArray())
            {
                if(!group.enabled) continue;
                Model model=null;
                switch(ServiceKind(group))
                {
                    case "air_compressor":model=GetModel("Workshop compressor",Compressor);break;
                    case "workbench":model=GetModel("Workshop bench",Workbench);break;
                    case "tool_cabinet":model=GetModel("Workshop tool chest",ToolChest);break;
                    case "floor_jack":model=GetModel("Workshop trolley jack",FloorJack);break;
                    case "tire_stack":model=GetModel("Workshop spare tires",TireStack);break;
                    case "utility_sink":model=GetModel("Workshop utility sink",UtilitySink);break;
                }
                if(model==null) continue;
                var lods=group.GetLODs();if(lods.Length<2 || lods[0].renderers.Length==0) throw new InvalidOperationException("Missing workshop LODs.");
                records.groups.Add(new LodGroupRecord {group=GlobalObjectId.GetGlobalObjectIdSlow(group).ToString(),size=group.size,reference=group.localReferencePoint,
                    levels=lods.Select(l=>new LodLevelRecord {height=l.screenRelativeTransitionHeight,fade=l.fadeTransitionWidth,
                        renderers=l.renderers.Where(r=>r).Select(r=>GlobalObjectId.GetGlobalObjectIdSlow(r).ToString()).ToArray()}).ToArray()});
                var target=LocalBounds(group.transform,lods[0].renderers);
                var scale=V(target.size.x/model.bounds.size.x,target.size.y/model.bounds.size.y,target.size.z/model.bounds.size.z);
                var visual=new GameObject(ServicePrefix).transform;visual.SetParent(group.transform,false);
                visual.localPosition=target.center-Vector3.Scale(model.bounds.center,scale);visual.localScale=scale;
                var renderers=new List<Renderer>();
                foreach(var part in model.baked)
                {
                    var go=new GameObject(part.material.name);go.transform.SetParent(visual,false);go.layer=group.gameObject.layer;
                    go.AddComponent<MeshFilter>().sharedMesh=part.mesh;var r=go.AddComponent<MeshRenderer>();r.sharedMaterial=part.material;
                    GameObjectUtility.SetStaticEditorFlags(go,StaticEditorFlags.OccludeeStatic|StaticEditorFlags.ReflectionProbeStatic);
                    renderers.Add(r);detailRenderers++;
                }
                foreach(var r in lods[0].renderers.OfType<MeshRenderer>()) {r.enabled=false;hidden.Add(r);}
                // Keep the imported mid/far LODs. The new silhouette stays detailed over the useful inspection distance;
                // distant props still reduce cost and cull through the original LODGroup.
                lods[0]=new LOD(.09f,renderers.ToArray());
                for(int i=1;i<lods.Length;i++)
                {var l=lods[i];l.screenRelativeTransitionHeight=i==1?.025f:.008f;lods[i]=l;}
                group.SetLODs(lods);group.RecalculateBounds();
                counts[model.name]=counts.TryGetValue(model.name,out var n)?n+1:1;
            }
            File.WriteAllText(ServiceLodFile,JsonUtility.ToJson(records,true));
            report.Add($"Workshop LODs: {records.groups.Count} props, {detailRenderers} detailed material renderers; original mid/far meshes retained.");
        }

        static void AuditServiceLods()
        {
            var records=JsonUtility.FromJson<LodRecordList>(File.ReadAllText(ServiceLodFile));
            if(records.groups.Count!=19) throw new InvalidOperationException("Expected 19 workshop prop groups.");
            foreach(var record in records.groups)
            {
                var group=Resolve<LODGroup>(record.group);if(!group) throw new InvalidOperationException("Missing workshop LOD owner.");
                var lods=group.GetLODs();
                if(lods[0].renderers.Any(r=>!r || !r.transform.IsChildOf(group.transform) || !IsServiceDetail(r.transform)))
                    throw new InvalidOperationException("Detached workshop LOD renderers.");
                for(int i=1;i<lods.Length;i++)
                {
                    var ids=lods[i].renderers.Select(r=>GlobalObjectId.GetGlobalObjectIdSlow(r).ToString()).ToArray();
                    if(!ids.SequenceEqual(record.levels[i].renderers)) throw new InvalidOperationException("Original distant LOD references changed.");
                    if(lods[i].screenRelativeTransitionHeight>=lods[i-1].screenRelativeTransitionHeight) throw new InvalidOperationException("Invalid LOD ordering.");
                }
                var detail=group.transform.Find(ServicePrefix);
                if(detail.GetComponentsInChildren<Collider>(true).Length!=0 || detail.GetComponentsInChildren<MonoBehaviour>(true).Length!=0 || detail.GetComponentsInChildren<Light>(true).Length!=0)
                    throw new InvalidOperationException("Workshop detail contains gameplay components.");
            }
        }
    }
}
#endif
