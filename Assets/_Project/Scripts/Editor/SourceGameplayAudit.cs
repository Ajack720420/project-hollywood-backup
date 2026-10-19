#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;

namespace ProjectHollywood.Editor
{
    public static class SourceGameplayAudit
    {
        static string Reports=>Path.GetFullPath("../Porting/ArtRecovery/MapAccuracy");
        [Serializable] class Map { public Actor[] gameplay; }
        [Serializable] class Actor { public string name,type;public int source_export;public float[] matrix; }
        [Serializable] class Marker
        {
            public string name,sourceId,decision,supportObject;
            public float[] sourcePosition,before,after;
            public float horizontalOffsetM,verticalOffsetM;
            public bool capsuleClear,floorSupport,footprintSupport;
        }
        [Serializable] class Report { public Marker[] markers;public string[] failures;public int sourceDoorWrappers;public bool sourceDoorProxyHidden; }
        static Vector3 Source(Actor a)=>new Vector3(a.matrix[3],a.matrix[7],a.matrix[11]);
        static float[] Array(Vector3 v)=>new[]{v.x,v.y,v.z};
        static bool Supported(Vector3 feet,out RaycastHit hit)
        {
            return Physics.Raycast(feet+Vector3.up*.05f,Vector3.down,out hit,.3f,~0,QueryTriggerInteraction.Ignore)&&hit.normal.y>.9f;
        }
        static bool Footprint(Vector3 feet)
        {
            foreach(var offset in new[]{Vector3.forward*.3f,Vector3.back*.3f,Vector3.left*.3f,Vector3.right*.3f})if(!Supported(feet+offset,out _))return false;
            return true;
        }
        static bool ExactFloor(Vector3 marker,out Vector3 feet)
        {
            var hits=Physics.RaycastAll(marker+Vector3.up*4,Vector3.down,12,~0,QueryTriggerInteraction.Ignore)
                .Where(h=>h.normal.y>.9f&&!h.collider.name.ToLowerInvariant().Contains("door")&&!h.collider.name.ToLowerInvariant().Contains("prop_"))
                .OrderBy(h=>Mathf.Abs(h.point.y-marker.y));
            foreach(var hit in hits)
            {
                var candidate=hit.point+Vector3.up*.06f;
                if(Footprint(candidate)&&GameplayPhysics.CanOccupy(candidate,1.8f,.38f,null)) { feet=candidate;return true; }
            }
            feet=Vector3.zero;return false;
        }
        static Marker Reconcile(Transform target,Actor source,Vector3 preferred,string kind)
        {
            Vector3 before=target.position;string decision;
            if(ExactFloor(preferred,out var exact)) { target.position=exact;decision="Original source horizontal position; projected onto supported floor for Unity feet pivot"; }
            else if(Supported(before,out _)&&Footprint(before)&&GameplayPhysics.CanOccupy(before,1.8f,.38f,null))decision="Retained prior supported fallback; original horizontal position has no clear supported capsule";
            else { target.position=ArtRestore.SafeFloor(preferred);decision="Nearest supported fallback required by corrected source collision geometry"; }
            bool support=Supported(target.position,out var hit);var delta=target.position-Source(source);
            return new Marker { name=target.name,sourceId="Mansion:"+source.source_export,decision=kind+": "+decision,sourcePosition=Array(Source(source)),before=Array(before),after=Array(target.position),horizontalOffsetM=new Vector2(delta.x,delta.z).magnitude,verticalOffsetM=delta.y,capsuleClear=GameplayPhysics.CanOccupy(target.position,1.8f,.38f,null),floorSupport=support,footprintSupport=Footprint(target.position),supportObject=support?hit.collider.name:"" };
        }
        public static void ApplyAndAudit()
        {
            var scene=EditorSceneManager.OpenScene("Assets/_Project/Scenes/Mansion.unity",OpenSceneMode.Single);
            var map=JsonUtility.FromJson<Map>(File.ReadAllText("Assets/_Project/Recovered/Mansion_placements.json"));
            Physics.SyncTransforms();var match=UnityEngine.Object.FindFirstObjectByType<MatchStateNetwork>();var rows=new List<Marker>();
            var hunters=map.gameplay.Where(a=>a.type.Contains("KillerStart")).ToArray();var survivors=map.gameplay.Where(a=>a.type.Contains("SurvivorStart")).ToArray();
            if(hunters.Length!=match.hunterSpawnPoints.Length||survivors.Length!=match.survivorSpawnPoints.Length)throw new InvalidOperationException("Source spawn cardinality differs");
            for(int i=0;i<hunters.Length;i++)rows.Add(Reconcile(match.hunterSpawnPoints[i],hunters[i],Source(hunters[i]),"Hunter spawn"));
            for(int i=0;i<survivors.Length;i++)rows.Add(Reconcile(match.survivorSpawnPoints[i],survivors[i],Source(survivors[i]),"Survivor spawn"));
            var hidingActors=map.gameplay.Where(a=>a.type.Contains("Hidden")).ToArray();
            foreach(var spot in UnityEngine.Object.FindObjectsByType<HidingSpotInteractable>())
            {
                var source=hidingActors.OrderBy(a=>(Source(a)-spot.transform.position).sqrMagnitude).First();
                var m=new Matrix4x4();for(int r=0;r<4;r++)for(int c=0;c<4;c++)m[r,c]=source.matrix[r*4+c];
                rows.Add(Reconcile(spot.entryPoint,source,Source(source)+m.rotation*Vector3.forward*1.8f,"Hiding entry"));
            }
            // Replace the old primitive proxy for the actual saved Bp_Door with
            // its recovered mesh, retaining the existing network interaction.
            var nativeDoor=map.gameplay.Single(a=>a.type.Contains("Bp_Door"));
            var sourceLeaf=UnityEngine.Object.FindObjectsByType<RecoveredPlacementInfo>().Single(i=>i.ownerExport==nativeDoor.source_export&&i.sourceClass=="StaticMeshComponent");
            var door=sourceLeaf.GetComponentInParent<DoorInteractable>();
            if(door==null)
            {
                door=UnityEngine.Object.FindObjectsByType<DoorInteractable>().Where(d=>!d.name.StartsWith("RecoveredDoor_")).OrderBy(d=>(d.transform.position-Source(nativeDoor)).sqrMagnitude).First();
                var sourceMatrix=sourceLeaf.transform.localToWorldMatrix;
                foreach(var renderer in door.GetComponentsInChildren<Renderer>())renderer.enabled=false;
                foreach(var collider in door.GetComponentsInChildren<Collider>())collider.enabled=false;
                door.transform.SetPositionAndRotation(sourceLeaf.transform.position,sourceLeaf.transform.rotation);door.transform.localScale=sourceLeaf.transform.lossyScale;
                door.hingePivot.localPosition=Vector3.zero;door.hingePivot.localRotation=Quaternion.identity;door.hingePivot.localScale=Vector3.one;
                sourceLeaf.transform.SetParent(door.hingePivot,false);sourceLeaf.transform.localPosition=Vector3.zero;sourceLeaf.transform.localRotation=Quaternion.identity;sourceLeaf.transform.localScale=Vector3.one;
                door.blockingCollider=sourceLeaf.GetComponent<Collider>();if(door.blockingCollider!=null)door.blockingCollider.enabled=true;
                if((sourceLeaf.transform.position-(Vector3)sourceMatrix.GetColumn(3)).magnitude>.0001f)throw new InvalidOperationException("Source door pose changed during proxy replacement");
            }
            Physics.SyncTransforms();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
            var failures=rows.Where(r=>!r.capsuleClear||!r.floorSupport||!r.footprintSupport).Select(r=>r.name).ToArray();
            var report=new Report { markers=rows.ToArray(),failures=failures,sourceDoorWrappers=UnityEngine.Object.FindObjectsByType<DoorInteractable>().Length,sourceDoorProxyHidden=door.GetComponentsInChildren<MeshRenderer>().Where(r=>r.name=="DoorLeaf").All(r=>!r.enabled) };
            File.WriteAllText(Path.Combine(Reports,"gameplay_marker_audit.json"),JsonUtility.ToJson(report,true));
            Debug.Log($"[SourceGameplay] {rows.Count} spawn/hiding support checks; {failures.Length} failures; source Bp_Door uses recovered mesh.");
            if(failures.Length>0)throw new InvalidOperationException("Source gameplay floor/capsule audit failed");
        }
    }
}
#endif
