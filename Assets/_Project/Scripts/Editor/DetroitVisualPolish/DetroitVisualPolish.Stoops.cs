#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ProjectHollywood.Editor.WhiteParty;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object=UnityEngine.Object;

namespace ProjectHollywood.Editor.NeighborhoodArt
{
    // 2026-10-29 model upgrade: every house's front and back door stood on an "Accessible doorway tread" — a flat grey
    // 1.07 m cube landing and five stacked step boxes (the steps drawn through the draw-merge cells). They become cast
    // concrete stoops: a landing slab with a bullnosed nosing, treads that overhang recessed risers, chamfered arrises,
    // the library's aged concrete, and a coir mat at the door. The step colliders stay exactly where they were; the
    // visible treads follow their tops and outer edges. The two Wal-Debt roof boxes get the packaged rooftop unit.
    public static partial class DetroitVisualPolish
    {
        public const string StoopOutput=ModelUpgradeReview.Output+"/Detroit";
        static Material StoopConcrete=>Mat("Cast concrete stoop",new Color(.80f,.79f,.76f),.16f,0,
            "Assets/DetroitHouseBuilder/Generated/Materials/Concrete_Aged_V1.mat");
        static Material StoopNosing=>Mat("Cast concrete stoop nosing",new Color(.70f,.69f,.66f),.20f,0,
            "Assets/DetroitHouseBuilder/Generated/Materials/Concrete_Aged_V2.mat");
        static Material CoirMat=>Mat("Coir door mat",new Color(.36f,.27f,.17f),.08f);
        static Material CoirBorder=>Mat("Coir door mat rubber border",new Color(.05f,.05f,.05f),.20f);

        sealed class Stoop
        {
            public Transform landing; public List<Transform> steps; public bool inPorch;
            public Vector3 o,outward,across; public float depth,height,width;
            public Vector3 At(float x,float y,float z)=>o+across*x+Vector3.up*y+outward*z;
        }

        // Landing = the tall tread box; its steps are the lower ones within 3.2 m. Frame: o = ground under the landing's
        // door-side face, centred; outward = towards the steps (axis-aligned); across = right of outward.
        // Porch-enclosed landings (front doors) come back only with includePorch, flagged and without a frame.
        static IEnumerable<Stoop> DoorwayStoops(bool includePorch=false)
        {
            foreach(var house in Object.FindObjectsByType<Transform>().Where(t=>t.name=="HOUSE"&&t.parent&&t.parent.name.StartsWith("Lot_",StringComparison.Ordinal)).OrderBy(t=>PathOf(t),StringComparer.Ordinal))
            {
                var parts=house.Cast<Transform>().Where(t=>t.name=="Accessible doorway tread"&&t.TryGetComponent<BoxCollider>(out _)).ToList();
                // Front-door treads sit inside the brick porch (only their top pokes through its floor): leave those.
                var porch=house.Find("PORCH/Porch");var porchBounds=porch&&porch.TryGetComponent<Collider>(out var pc)?pc.bounds:new Bounds(V(0,-1000,0),Vector3.zero);
                foreach(var landing in parts.Where(t=>!parts.Any(o=>o!=t&&Box(o).size.y>Box(t).size.y&&Vector2.Distance(XZ(Box(o).center),XZ(Box(t).center))<1.6f))
                    .OrderBy(t=>t.GetSiblingIndex()))
                {
                    var top=Box(landing);
                    if(porchBounds.Contains(V(top.center.x,top.max.y-.02f,top.center.z)))
                    {if(includePorch) yield return new Stoop{landing=landing,inPorch=true};continue;}
                    var steps=parts.Where(t=>t!=landing&&Box(t).size.y<top.size.y-.05f&&Vector2.Distance(XZ(Box(t).center),XZ(top.center))<3.2f)
                        .OrderByDescending(t=>Box(t).size.y).ToList();
                    if(steps.Count==0) throw new InvalidOperationException("Doorway tread without steps: "+PathOf(landing));
                    var away=XZ(Box(steps.Last()).center)-XZ(top.center);
                    var outward=Mathf.Abs(away.x)>Mathf.Abs(away.y)?V(Mathf.Sign(away.x),0,0):V(0,0,Mathf.Sign(away.y));
                    float Along(Vector3 p)=>Vector3.Dot(p,outward);
                    float doorFace=Mathf.Min(Along(top.min),Along(top.max));
                    var o=top.center-outward*(Along(top.center)-doorFace);o.y=top.min.y;
                    var across=Vector3.Cross(Vector3.up,outward);
                    yield return new Stoop{landing=landing,steps=steps,o=o,outward=outward,across=across,
                        depth=Mathf.Max(Along(top.min),Along(top.max))-doorFace,height=top.size.y,width=Mathf.Abs(Vector3.Dot(top.size,across))};
                }
            }
            static Bounds Box(Transform t)=>t.GetComponent<BoxCollider>().bounds;
        }

        static void ApplyDoorwayStoops(HashSet<MeshRenderer> merged)
        {
            int built=0;
            // Merged tread boxes are drawn by their cell only. (An interrupted run once restored the porch-front ones from
            // a stale hidden list, and since those are skipped here nothing switched them off again: they double-drew.)
            foreach(var r in Object.FindObjectsByType<Transform>().Where(t=>t.name=="Accessible doorway tread").SelectMany(t=>t.GetComponents<MeshRenderer>()))
                if(merged.Contains(r)) r.enabled=false;
            int porchSlabs=0;
            foreach(var s in DoorwayStoops(true))
            {
                if(s.inPorch)
                {
                    // Inside a brick porch only the landing's top shows: a flat grey slab 4 cm proud of the porch floor.
                    // The porch floor and its mat read correctly without it (the collider stays, 4 cm is under a shoe).
                    foreach(var r in s.landing.GetComponentsInChildren<MeshRenderer>(true).Where(r=>r.enabled&&!merged.Contains(r))){r.enabled=false;hidden.Add(r);}
                    porchSlabs++;continue;
                }
                var q=Quaternion.LookRotation(s.outward);
                var mesh=new Dictionary<Material,(PropMesh mesh,Vector3 origin)>();
                void Box(Material m,float z0,float z1,float y0,float y1,float halfWidth,float bevel)
                {
                    if(!mesh.TryGetValue(m,out var cell)) mesh[m]=cell=CellMesh(s.o,m);
                    cell.mesh.SoftBox(s.At(0,(y0+y1)*.5f,(z0+z1)*.5f)-cell.origin,V(halfWidth*2,y1-y0,z1-z0),bevel,q);
                }
                float h=s.height,half=s.width*.5f;
                // Landing: a body set back under a 45 mm slab whose nosing overhangs 25 mm at the front and sides.
                Box(StoopConcrete,0,s.depth-.025f,0,h-.045f,half-.025f,.012f);
                Box(StoopNosing,-.02f,s.depth,h-.05f,h,half,.018f);
                // Steps follow the colliders: each tread's top and outer edge come from its box.
                float previousEdge=s.depth;
                foreach(var step in s.steps)
                {
                    var b=step.GetComponent<BoxCollider>().bounds;
                    float edge=Mathf.Max(Vector3.Dot(b.min-s.o,s.outward),Vector3.Dot(b.max-s.o,s.outward)),rise=b.max.y-s.o.y;
                    Box(StoopConcrete,s.depth-.1f,edge-.025f,0,rise-.04f,half-.025f,.01f);
                    Box(StoopNosing,previousEdge-.03f,edge,rise-.045f,rise,half,.016f);
                    previousEdge=edge;
                }
                // A worn coir mat at the threshold, inside a thin rubber border.
                float matDepth=Mathf.Min(.5f,s.depth-.2f);
                Box(CoirBorder,.08f,.08f+matDepth,h,h+.012f,Mathf.Min(.42f,half-.15f),.004f);
                Box(CoirMat,.1f,.06f+matDepth,h+.004f,h+.016f,Mathf.Min(.40f,half-.17f),.003f);

                foreach(var r in s.steps.Prepend(s.landing).SelectMany(t=>t.GetComponentsInChildren<MeshRenderer>(true)))
                {
                    if(merged.Contains(r)) CutSourceFromDrawCells(r);
                    else if(!r.enabled) continue;   // hidden by an earlier pass (the surface-finish twin draws the landing)
                    r.enabled=false;hidden.Add(r);
                }
                built++;
            }
            if(built==0) throw new InvalidOperationException("No doorway treads found.");
            counts["Cast concrete doorway stoop"]=built;
            report.Add($"Porch-front treads: {porchSlabs} landing slabs poking through porch floors hidden.");
            report.Add($"Doorway stoops: {built} cube landings and stacked step boxes replaced by cast concrete stoops; step colliders unchanged.");
        }

        static Vector2 XZ(Vector3 p)=>new Vector2(p.x,p.z);

        // The draw cell (same 20 x 6 x 20 m grid as CollectModel) that owns point p, for direct world-space modelling.
        static (PropMesh mesh,Vector3 origin) CellMesh(Vector3 p,Material material)
        {
            var cell=new Vector3Int(Mathf.FloorToInt(p.x/20),Mathf.FloorToInt(p.y/6),Mathf.FloorToInt(p.z/20));
            if(!cells.TryGetValue((cell,material),out var b)) cells[(cell,material)]=b=new PropMesh();
            return (b,new Vector3(cell.x*20,cell.y*6,cell.z*20));
        }

        static IEnumerable<MeshRenderer> WalDebtRoofBoxes()=>Object.FindObjectsByType<MeshRenderer>()
            .Where(r=>r.name=="Rooftop unit"&&r.transform.parent&&r.transform.parent.name.StartsWith("Shell — floor, walls, roof",StringComparison.Ordinal)
                &&r.transform.root.name.StartsWith("12 Wal-Debt",StringComparison.Ordinal)).OrderBy(r=>PathOf(r.transform),StringComparer.Ordinal);

        // Wal-Debt's shell still carried two galvanised box "rooftop units" beside the modelled plant.
        static void ApplyWalDebtRoofBoxes(HashSet<MeshRenderer> merged)
        {
            var high=GetModel("Packaged rooftop unit with guarded fans",m=>PackagedRooftopUnit(m,true));
            var low=GetModel("Rooftop unit distant shell",m=>PackagedRooftopUnit(m,false));int replaced=0;
            foreach(var box in WalDebtRoofBoxes().Where(r=>r.enabled||merged.Contains(r)))
            {
                var b=box.bounds;
                // Keep the model's own proportions (a stretched fan deck reads as a box again), long side along the box's.
                var frame=new GameObject("Temporary rooftop frame").transform;
                frame.SetPositionAndRotation(V(b.center.x,b.min.y,b.center.z),Quaternion.Euler(0,b.size.x>=b.size.z?0:90,0));
                if(merged.Contains(box)) CutSourceFromDrawCells(box);
                box.enabled=false;hidden.Add(box);
                AttachStreetModel(frame,new Bounds(V(0,.775f*1.2f,0),V(2.30f,1.55f,1.50f)*1.2f),high,low,null,NextUtilityName(high.name),true);
                Object.DestroyImmediate(frame.gameObject);replaced++;
            }
            if(replaced!=2) throw new InvalidOperationException("Expected the two Wal-Debt roof boxes, found "+replaced);
            counts[high.name]=(counts.TryGetValue(high.name,out var n)?n:0)+replaced;
        }

        [MenuItem("ProjectHollywood/Detroit/Improve doorway stoops and verify")]
        public static void ImproveDoorwayStoops()
        {
            Directory.CreateDirectory(StoopOutput);
            if(!File.Exists(StoopOutput+"/DetroitNeighborhood.before.unity"))File.Copy(ScenePath,StoopOutput+"/DetroitNeighborhood.before.unity");
            Expansion.ExpansionValidation.Run();string validation=Expansion.ExpansionBuilder.Report+"/validation.txt";
            File.Copy(validation,StoopOutput+"/validation-before.txt",true);var baseline=Failures(validation);
            EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            if(!Directory.Exists(StoopOutput+"/before_inspection"))CaptureStoops("before");
            string signature=GameplaySignature();int lights=Object.FindObjectsByType<Light>().Length;long before=VisibleTriangles();
            ApplyToOpenScene();long triangles=VisibleTriangles();int nodes=root.GetComponentsInChildren<MeshRenderer>().Length;
            CheckProtected();
            ApplyToOpenScene();
            if(triangles!=VisibleTriangles()||nodes!=root.GetComponentsInChildren<MeshRenderer>().Length)throw new InvalidOperationException("Stoop pass repeat accumulates or loses geometry.");
            CheckProtected();AuditAssets();
            report.Add($"PASS stable repeat. Visible triangles {before:N0} -> {VisibleTriangles():N0} ({VisibleTriangles()-before:+#,0;-#,0;0}); {nodes} root renderers.");
            AssetDatabase.SaveAssets();var scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
            Expansion.ExpansionValidation.Run();File.Copy(validation,StoopOutput+"/validation-after.txt",true);
            if(!baseline.SequenceEqual(Failures(validation)))throw new InvalidOperationException("Stoop pass changed traversal findings.");
            OcclusionCullingBake.BakeDetroit();EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            CheckProtected();AuditAssets();CaptureStoops("after");CheckProtected();
            report.Add($"PASS saved/baked gameplay signature {signature}; {lights} lights unchanged; traversal findings unchanged ({baseline.Length} existing).");
            File.WriteAllLines(StoopOutput+"/report.txt",report);Debug.Log("[DetroitStoops] "+string.Join(" | ",report.TakeLast(6)));
            void CheckProtected()
            {
                if(signature!=GameplaySignature()||lights!=Object.FindObjectsByType<Light>().Length)
                    throw new InvalidOperationException("Stoop pass changed protected gameplay/light state.");
            }
        }

        [MenuItem("ProjectHollywood/Detroit/Capture doorway stoop views")]
        public static void CaptureSavedStoops(){EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);CaptureStoops(Environment.GetEnvironmentVariable("MU_LABEL") is {Length:>0} l?l:"after");}

        static void CaptureStoops(string label)
        {
            var shots=new List<(string,Vector3,Vector3)>();int i=0;
            foreach(var s in DoorwayStoops().Where((s,k)=>k%3==0))
            {
                string lot=s.landing.parent.parent.name;
                var at=s.At(0,.55f,s.depth*.7f);
                shots.Add(($"{++i:00}_{lot}_stoop",ModelUpgradeReview.ClearEye(at,1.3f,s.At(1.5f,1.55f,s.depth+2.7f),s.At(-1.5f,1.55f,s.depth+2.7f),
                    s.At(.5f,1.6f,s.depth+3.3f),s.At(2.3f,1.35f,s.depth+1.4f),s.At(-2.3f,1.35f,s.depth+1.4f),s.At(0,1.7f,s.depth+2f)),at));
                var near=s.At(0,.45f,s.depth+.25f);
                if(i<=2) shots.Add(($"{++i:00}_{lot}_stoop_close",ModelUpgradeReview.ClearEye(near,1.3f,s.At(-.95f,1.15f,s.depth+1.05f),s.At(.95f,1.15f,s.depth+1.05f),s.At(0,1.3f,s.depth+1.3f)),near));
            }
            foreach(var r in WalDebtRoofBoxes())
            {
                var b=r.GetComponent<MeshFilter>().sharedMesh.bounds;var c=r.transform.TransformPoint(b.center);
                shots.Add(($"{++i:00}_waldebt_roof_unit",c+V(3.6f,2.1f,3.2f),c));
            }
            ModelUpgradeReview.Shoot("Detroit",label,shots,1f);
        }
    }
}
#endif
