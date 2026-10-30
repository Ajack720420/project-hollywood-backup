#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace ProjectHollywood.Editor.NeighborhoodArt
{
    public static partial class DetroitVisualPolish
    {
        const string UtilityPrefix="ND_Utility_Prop_";
        static int utilityInstances;
        static string NextUtilityName(string name)=>UtilityPrefix+(++utilityInstances).ToString("00")+" "+name;
        static bool IsUtilityFrame(Transform t)=>t.root.name.StartsWith("20 Map finish",StringComparison.Ordinal)&&
            (t.name=="Rooftop unit"||t.name=="Dry van trailer"||(t.parent&&t.parent.name=="Shopfront bollards — steel pipe"&&t.name.StartsWith("Bollard ",StringComparison.Ordinal)));
        static IEnumerable<Transform> UtilitySources()=>Object.FindObjectsByType<Transform>().Where(IsUtilityFrame)
            .OrderBy(t=>GlobalObjectId.GetGlobalObjectIdSlow(t).ToString(),StringComparer.Ordinal);

        static void ApplyUtilityProps(HashSet<MeshRenderer> merged)
        {
            foreach(var frame in UtilitySources())
            {
                if(frame.name=="Dry van trailer")
                {
                    var fittings=GetModel("Dock trailer latch hinge and wheel hardware",m=>TrailerHardware(m,frame));
                    AttachTrailerHardware(frame,fittings);counts[fittings.name]=1;continue;
                }
                bool roof=frame.name=="Rooftop unit";
                var sources=frame.GetComponentsInChildren<MeshRenderer>().Where(r=>r.enabled||merged.Contains(r)).ToArray();
                if(sources.Length!=(roof?10:3))throw new InvalidOperationException("Unexpected utility source count: "+PathOf(frame)+" / "+sources.Length);
                var bounds=LocalBounds(frame,sources);
                var high=GetModel(roof?"Packaged rooftop unit with guarded fans":"Flanged safety bollard",m=>{if(roof)PackagedRooftopUnit(m,true);else SafetyBollard(m,true);});
                var low=GetModel(roof?"Rooftop unit distant shell":"Safety bollard distant shell",m=>{if(roof)PackagedRooftopUnit(m,false);else SafetyBollard(m,false);});
                CutFixtureSources(frame,sources.Where(merged.Contains));
                foreach(var r in sources){r.enabled=false;hidden.Add(r);}
                AttachStreetModel(frame,bounds,high,low,null,NextUtilityName(high.name),true);
                counts[high.name]=counts.TryGetValue(high.name,out var n)?n+1:1;
            }
            report.Add($"Utility props: {utilityInstances} shared detail groups; original trailer retained with nearby fittings only.");
        }

        static Material SafetyYellow=>Mat("Bollard safety yellow steel",new Color(.84f,.62f,.07f),.32f,.35f);

        static void SafetyBollard(Model m,bool detail)
        {
            m.fittingBounds=new Bounds(V(0,.51f,0),V(.32f,1.02f,.32f));
            var band=Mat("Bollard reflective ivory band",new Color(.82f,.84f,.79f),.54f,.16f);
            m.P(SafetyYellow).Lathe(Vector3.zero,new[]{R(0,.05f),R(.11f,.05f),R(.11f,.92f),R(.10f,.97f),R(.06f,1.01f),R(0,1.02f)},detail?24:12);
            m.P(band).Lathe(Vector3.zero,new[]{R(.113f,.772f),R(.113f,.842f)},detail?24:12);
            if(!detail)
            {m.P(SafetyYellow).Lathe(Vector3.zero,new[]{R(0,0),R(.16f,0),R(.16f,.02f),R(.11f,.05f)},12);return;}
            m.Box(Iron,V(0,.004f,0),V(.29f,.008f,.29f),.003f);
            m.Box(Steel,V(0,.019f,0),V(.285f,.030f,.285f),.006f);
            m.P(SafetyYellow).Lathe(Vector3.zero,new[]{R(.11f,.03f),R(.14f,.03f),R(.14f,.042f),R(.12f,.062f),R(.11f,.085f)},24);
            foreach(float y in new[]{.767f,.848f})m.P(Iron).Ring(V(0,y,0),Vector3.up,.113f,.0025f,24,4);
            foreach(int x in new[]{-1,1})foreach(int z in new[]{-1,1})
            {
                var p=V(x*.104f,.035f,z*.104f);
                m.P(Steel).Lathe(p,new[]{R(0,0),R(.018f,0),R(.018f,.003f),R(0,.003f)},12);
                m.P(Iron).Lathe(p+Vector3.up*.003f,new[]{R(0,0),R(.011f,0),R(.011f,.012f),R(0,.012f)},6);
            }
        }

        static void PackagedRooftopUnit(Model m,bool detail)
        {
            m.fittingBounds=new Bounds(V(0,.775f,0),V(2.30f,1.55f,1.50f));
            var shell=Mat("Packaged HVAC pale steel",new Color(.52f,.56f,.55f),.30f,.58f);
            m.Box(Iron,V(0,.135f,0),V(2.25f,.27f,1.45f),.005f);
            m.Box(Steel,V(0,.277f,0),V(2.30f,.045f,1.50f),.006f);
            m.Box(shell,V(0,.875f,0),V(2.20f,1.15f,1.40f),detail?.025f:.003f);
            if(!detail)
            {
                foreach(float x in new[]{-.5f,.5f})m.P(Dark).Lathe(V(x,1.451f,.1f),new[]{R(0,0),R(.35f,0),R(.35f,.08f),R(0,.08f)},12);
                return;
            }
            foreach(float x in new[]{-.5f,.5f})
            {
                var origin=V(x,1.451f,.1f);
                m.P(Dark).Lathe(origin,new[]{R(0,0),R(.324f,0),R(.324f,.008f),R(0,.008f)},24);
                m.P(shell).Lathe(origin,new[]{R(.33f,0),R(.36f,0),R(.36f,.06f),R(.345f,.08f),R(.325f,.08f),R(.325f,.01f),R(.33f,0)},28);
                for(int blade=0;blade<5;blade++)
                {
                    float a=blade*Mathf.PI*2/5;
                    Vector3 P(float radius,float angle,float y)=>V(x+Mathf.Cos(a+angle)*radius,y,.1f+Mathf.Sin(a+angle)*radius);
                    m.P(Steel).Quad(P(.06f,-.20f,1.485f),P(.10f,.58f,1.485f),P(.29f,.48f,1.470f),P(.28f,.08f,1.480f));
                }
                m.P(Steel).Lathe(V(x,1.484f,.1f),new[]{R(0,0),R(.060f,0),R(.052f,.015f),R(0,.020f)},16);
                foreach(float radius in new[]{.08f,.16f,.24f,.32f})m.P(Iron).Ring(V(x,1.538f,.1f),Vector3.up,radius,.0035f,24,4);
                for(int spoke=0;spoke<4;spoke++)
                {float a=spoke*Mathf.PI*.5f;m.Rod(Iron,V(x,1.538f,.1f),V(x+Mathf.Cos(a)*.338f,1.538f,.1f+Mathf.Sin(a)*.338f),.004f,6);}
            }
            m.Box(Dark,V(-.50f,.86f,-.708f),V(.95f,.80f,.013f),.003f);
            m.Box(Dark,V(0,.86f,.708f),V(1.85f,.80f,.013f),.003f);
            foreach(int side in new[]{-1,1})m.Box(Dark,V(side*1.106f,.86f,0),V(.012f,.80f,1.05f),.003f);
            for(int row=0;row<14;row++)
            {
                float y=.49f+row*.057f;
                m.Box(shell,V(-.50f,y,-.724f),V(.96f,.018f,.025f),.003f);
                m.Box(shell,V(0,y,.724f),V(1.86f,.018f,.025f),.003f);
                foreach(int side in new[]{-1,1})m.Box(shell,V(side*1.120f,y,0),V(.023f,.018f,1.06f),.003f);
            }
            m.Box(Iron,V(.61f,.85f,-.712f),V(.67f,.87f,.014f),.005f);
            m.Box(shell,V(.61f,.85f,-.727f),V(.635f,.835f,.025f),.008f);
            foreach(float x in new[]{.34f,.88f})foreach(float y in new[]{.50f,1.20f})
                m.P(Iron).Ellipsoid(V(x,y,-.743f),V(.008f,.008f,.004f),3,7);
            m.Rod(Iron,V(.88f,.82f,-.748f),V(.88f,.91f,-.748f),.008f,8);
            m.Box(Steel,V(.61f,1.075f,-.744f),V(.20f,.085f,.004f),.001f);
            for(int line=0;line<3;line++)m.Box(Dark,V(.605f,1.055f+line*.019f,-.747f),V(line==2?.10f:.145f,.004f,.002f),.0005f);
            m.P(Iron).Tube(new[]{V(.92f,.40f,-.72f),V(.92f,.31f,-.76f),V(.88f,.20f,-.73f)},new[]{.012f,.012f,.012f},8);
            m.P(Steel).Tube(new[]{V(-.94f,.43f,-.72f),V(-.94f,.32f,-.75f),V(-.91f,.22f,-.73f)},new[]{.008f,.008f,.008f},8);
        }

        static void TrailerHardware(Model m,Transform frame)
        {
            var body=frame.Find("Van body");var bb=body.GetComponent<MeshFilter>().sharedMesh.bounds;
            float width=bb.size.x,height=bb.size.y,centre=body.localPosition.y;
            float rear=frame.Cast<Transform>().First(t=>t.name=="Swing door").localPosition.z;
            foreach(int side in new[]{-1,1})foreach(float y in new[]{centre-height*.36f,centre,centre+height*.36f})
            {
                m.Box(Steel,V(side*(width*.5f-.16f),y,rear-.029f),V(.25f,.068f,.017f),.004f);
                m.Rod(Steel,V(side*(width*.5f-.028f),y-.055f,rear-.036f),V(side*(width*.5f-.028f),y+.055f,rear-.036f),.019f,10);
                foreach(float dx in new[]{-.075f,.075f})foreach(float dy in new[]{-.020f,.020f})
                    m.P(Iron).Ellipsoid(V(side*(width*.5f-.16f)+dx,y+dy,rear-.040f),V(.006f,.006f,.003f),3,6);
            }
            foreach(var rod in frame.Cast<Transform>().Where(t=>t.name=="Lock rod"))
            {
                var p=rod.localPosition;
                foreach(float y in new[]{centre-height*.34f,centre,centre+height*.34f})
                {
                    m.Box(Steel,V(p.x,y,p.z+.016f),V(.090f,.050f,.016f),.004f);
                    m.P(Steel).Ring(V(p.x,y,p.z),Vector3.up,.025f,.005f,12,4);
                }
                float hand=centre-height*.29f,direction=Mathf.Sign(p.x);
                m.Box(Steel,V(p.x+direction*.08f,hand,p.z+.012f),V(.22f,.075f,.018f),.005f);
                m.Rod(Iron,V(p.x,hand,p.z-.026f),V(p.x+direction*.205f,hand,p.z-.026f),.009f,8);
                m.Rod(Iron,V(p.x+direction*.09f,hand,p.z-.026f),V(p.x+direction*.20f,hand,p.z-.026f),.014f,8);
                m.P(Steel).Ring(V(p.x+direction*.14f,hand-.048f,p.z-.018f),Vector3.forward,.016f,.003f,12,4);
            }
            var guard=frame.Find("Rear impact guard");
            foreach(int side in new[]{-1,1})
            {
                var top=V(side*width*.30f,centre-height*.5f+.04f,rear+.08f);
                var bottom=V(top.x,guard.localPosition.y+.055f,guard.localPosition.z);
                m.Box(Iron,(top+bottom)*.5f,V(.080f,(top-bottom).magnitude,.080f),.005f,Quaternion.FromToRotation(Vector3.up,top-bottom));
            }
            var wheels=frame.Cast<Transform>().Where(t=>t.name=="Wheel").ToArray();
            foreach(var wheel in wheels.Where(t=>Mathf.Abs(t.localPosition.x)>wheels.Max(a=>Mathf.Abs(a.localPosition.x))-.01f))
            {
                var p=wheel.localPosition;float side=Mathf.Sign(p.x),face=p.x+side*.135f;var q=Quaternion.Euler(0,0,-side*90);
                // Seat the nuts and vents on a faceplate rather than suspending them across
                // the retained kit hub's open profile. Its tyre caps sit at +/- .13 m, so
                // place the new rim face just outside those caps instead of behind them.
                m.P(Steel).Lathe(V(p.x+side*.131f,p.y,p.z),new[]{R(0,0),R(.285f,0),R(.285f,.004f),R(0,.004f)},24,q);
                m.P(Steel).Lathe(V(face,p.y,p.z),new[]{R(0,0),R(.080f,0),R(.080f,.010f),R(.055f,.018f),R(0,.018f)},16,q);
                for(int i=0;i<8;i++)
                {
                    float a=i*Mathf.PI/4;
                    m.P(Iron).Lathe(V(face,p.y+Mathf.Cos(a)*.18f,p.z+Mathf.Sin(a)*.18f),new[]{R(0,0),R(.012f,0),R(.012f,.014f),R(0,.014f)},6,q);
                    m.P(Dark).Ellipsoid(V(face+side*.0025f,p.y+Mathf.Cos(a+.15f)*.24f,p.z+Mathf.Sin(a+.15f)*.24f),V(.002f,.021f,.021f),3,8);
                }
            }
        }

        static void AttachTrailerHardware(Transform frame,Model model)
        {
            var item=new GameObject(NextUtilityName(model.name)).transform;item.SetParent(root,false);
            item.SetPositionAndRotation(frame.position,frame.rotation);item.localScale=frame.lossyScale;
            var parts=new List<Renderer>();
            foreach(var part in model.baked)
            {
                var go=new GameObject(part.material.name);go.transform.SetParent(item,false);go.AddComponent<MeshFilter>().sharedMesh=part.mesh;
                var r=go.AddComponent<MeshRenderer>();r.sharedMaterial=part.material;r.reflectionProbeUsage=ReflectionProbeUsage.Off;
                r.shadowCastingMode=ShadowCastingMode.Off;GameObjectUtility.SetStaticEditorFlags(go,StaticEditorFlags.OccludeeStatic);parts.Add(r);
            }
            var group=item.gameObject.AddComponent<LODGroup>();group.SetLODs(new[]{new LOD(.3f,parts.ToArray())});group.RecalculateBounds();
            float size=group.size*Mathf.Max(item.lossyScale.x,item.lossyScale.y,item.lossyScale.z);
            group.SetLODs(new[]{new LOD(Mathf.Clamp(size/(2*12*.57735f),.001f,.9f),parts.ToArray())});group.fadeMode=LODFadeMode.None;
        }
    }
}
#endif
