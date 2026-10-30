#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object=UnityEngine.Object;

namespace ProjectHollywood.Editor.NeighborhoodArt
{
    public static partial class DetroitVisualPolish
    {
        const string ExteriorPrefix="ND_Exterior_Prop_";
        static int exteriorInstances;
        static string NextExteriorName(string name)=>ExteriorPrefix+(++exteriorInstances).ToString("00")+" "+name;

        static bool DumpsterFrame(Transform t)=>t.parent&&t.parent.name=="Commercial dumpsters — modelled"&&t.name.StartsWith("Commercial dumpster ",StringComparison.Ordinal);
        static bool UnderDumpsterLid(Transform t)
        {for(;t;t=t.parent)if(t.name=="Lid hinge")return true;return false;}

        static void ApplyCommercialDumpsterBodies(HashSet<MeshRenderer> merged)
        {
            foreach(var frame in Object.FindObjectsByType<Transform>().Where(DumpsterFrame).OrderBy(t=>t.name,StringComparer.Ordinal))
            {
                var sources=frame.GetComponentsInChildren<MeshRenderer>().Where(r=>!UnderDumpsterLid(r.transform)&&(r.enabled||merged.Contains(r))).ToArray();
                if(sources.Length!=16)throw new InvalidOperationException("Expected 16 dumpster body parts: "+frame.name+" / "+sources.Length);
                var body=frame.Find("Body").GetComponent<MeshRenderer>();bool rust=body.sharedMaterial.name.IndexOf("rust",StringComparison.OrdinalIgnoreCase)>=0;
                var high=GetModel(rust?"Rusted hollow commercial dumpster":"Green hollow commercial dumpster",m=>CommercialDumpster(m,rust,true));
                var low=GetModel(rust?"Rusted dumpster distant body":"Green dumpster distant body",m=>CommercialDumpster(m,rust,false));
                var bounds=LocalBounds(frame,sources);
                CutFixtureSources(frame,sources.Where(merged.Contains));
                foreach(var r in sources){r.enabled=false;hidden.Add(r);}
                AttachStreetModel(frame,bounds,high,low,null,NextExteriorName(high.name),true);
                counts[high.name]=counts.TryGetValue(high.name,out var n)?n+1:1;
            }
            report.Add($"Service exteriors: {exteriorInstances} close/far groups; original dumpster lids and their propped angles preserved.");
        }

        static void GarageDoor(Model m,bool timber)
        {
            m.fittingBounds=new Bounds(V(0,timber?1.065f:1.061f,0),V(2.44f,timber?2.13f:2.122f,timber?.080f:.070f));
            var paint=timber?Mat("Garage aged timber",new Color(.61f,.58f,.48f),.18f,0,"Assets/DetroitHouseBuilder/Generated/Materials/Wood_Weathered_V0.mat"):
                Mat("Garage aged ivory enamel",new Color(.73f,.75f,.71f),.25f,.15f);
            m.Box(paint,V(0,1.061f,0),V(2.44f,2.122f,.040f),.004f);
            if(timber)
            {
                for(int board=0;board<10;board++)
                    m.Box(paint,V(-1.098f+board*.244f,1.065f,.008f),V(.236f,2.105f,.055f),.006f);
                foreach(float y in new[]{.23f,1.10f,1.92f})m.Box(paint,V(0,y,-.038f),V(2.36f,.105f,.035f),.006f);
                float angle=Mathf.Atan2(1.63f,2.12f)*Mathf.Rad2Deg;
                m.Box(paint,V(0,1.075f,-.042f),V(Mathf.Sqrt(1.63f*1.63f+2.12f*2.12f),.095f,.032f),.006f,Quaternion.Euler(0,0,angle));
                var glass=Mat("Garage weathered dark window",new Color(.10f,.15f,.16f),.56f,.12f);
                foreach(float x in new[]{-.885f,-.295f,.295f,.885f})
                {
                    m.Box(Iron,V(x,1.83f,.043f),V(.50f,.275f,.016f),.008f);
                    m.Box(glass,V(x,1.83f,.053f),V(.454f,.229f,.006f),.002f);
                    m.Box(paint,V(x,1.83f,.058f),V(.020f,.232f,.012f),.003f);
                }
            }
            else
            {
                m.Box(paint,V(0,1.061f,.005f),V(2.42f,2.104f,.037f),.007f);
                for(int row=0;row<4;row++)
                {
                    float y=.266f+row*.528f;
                    foreach(float x in new[]{-.906f,-.302f,.302f,.906f})
                        m.Box(paint,V(x,y,.029f),V(.550f,.432f,.024f),.011f);
                    if(row<3)
                    {
                        m.Box(Dark,V(0,.530f+row*.528f,.025f),V(2.39f,.011f,.003f),.001f);
                        m.Box(paint,V(0,.530f+row*.528f,-.028f),V(2.39f,.045f,.012f),.003f);
                    }
                }
            }
            m.Box(Dark,V(0,.023f,.009f),V(2.42f,.046f,.070f),.006f);
            foreach(float x in new[]{-1.20f,1.20f})m.Box(paint,V(x,1.062f,.010f),V(.035f,2.095f,.058f),.006f);
            foreach(float y in new[]{.53f,1.06f,1.59f})foreach(float x in new[]{-.99f,0,.99f})
            {
                m.Box(Steel,V(x,y,-.032f),V(.048f,.095f,.012f),.004f);
                m.Rod(Steel,V(x-.032f,y,-.042f),V(x+.032f,y,-.042f),.009f,8);
                foreach(float dy in new[]{-.027f,.027f})m.P(Iron).Ellipsoid(V(x,y+dy,-.041f),V(.005f,.005f,.003f),3,6);
            }
            foreach(float x in new[]{-.31f,.31f})
            {
                m.Box(Iron,V(x,.82f,.045f),V(.028f,.11f,.014f),.006f);
                m.P(Iron).Tube(new[]{V(x-.024f,.79f,.052f),V(x-.024f,.79f,.082f),V(x+.024f,.79f,.082f),V(x+.024f,.79f,.052f)},new[]{.008f,.008f,.008f,.008f},8);
            }
            m.P(Steel).Ellipsoid(V(0,.82f,.044f),V(.020f,.020f,.006f),4,10);
            m.Box(Dark,V(0,.82f,.051f),V(.004f,.010f,.002f),.001f);
        }

        static void CommercialDumpster(Model m,bool rust,bool detail)
        {
            // These are the original body/skid/fork-pocket bounds, excluding the untouched lids.
            m.fittingBounds=new Bounds(V(0,.7075f,0),V(1.90f,1.415f,1.38f));
            var paint=rust?Mat("Commercial dumpster rusted steel",new Color(.68f,.54f,.43f),.22f,.5f,
                "Assets/_Project/MapFinish20261023/Materials/Dumpster rusted steel.mat"):
                Mat("Commercial dumpster worn green steel",new Color(.14f,.28f,.20f),.24f,.35f);
            if(!detail)
            {
                m.Box(paint,V(0,.75f,0),V(1.80f,1.25f,1.12f),.003f);
                m.Box(paint,V(0,1.38f,0),V(1.90f,.07f,1.20f),.003f);
                foreach(float z in new[]{-.384f,.384f})m.Box(Iron,V(0,.05f,z),V(1.71f,.10f,.12f),.002f);
                return;
            }
            var low=new[]{V(-.79f,.15f,-.47f),V(.79f,.15f,-.47f),V(.79f,.15f,.47f),V(-.79f,.15f,.47f)};
            var high=new[]{V(-.91f,1.36f,-.57f),V(.91f,1.36f,-.57f),V(.91f,1.36f,.57f),V(-.91f,1.36f,.57f)};
            for(int i=0;i<4;i++)
            {
                int j=(i+1)%4;m.P(paint).Quad(low[i],high[i],high[j],low[j]);
                var inward=V((i==1?-1:i==3?1:0)*.015f,0,(i==0?1:i==2?-1:0)*.015f);
                m.P(paint).Quad(low[j]+inward,high[j]+inward,high[i]+inward,low[i]+inward);
            }
            m.P(Dark).Quad(low[0]+Vector3.up*.01f,low[3]+Vector3.up*.01f,low[2]+Vector3.up*.01f,low[1]+Vector3.up*.01f);
            foreach(int side in new[]{-1,1})
            {
                m.Box(paint,V(0,1.385f,side*.575f),V(1.90f,.060f,.050f),.012f);
                m.Box(paint,V(side*.925f,1.385f,0),V(.050f,.060f,1.10f),.012f);
                foreach(float x in new[]{-.85f,-.31f,.31f,.85f})m.Rod(paint,V(x*.875f,.20f,side*.480f),V(x,1.34f,side*.577f),.013f,7);
                foreach(float x in new[]{-.532f,.532f})
                {
                    foreach(float dy in new[]{-.061f,.061f})m.Box(Steel,V(x,.776f+dy,side*.638f),V(.36f,.024f,.13f),.004f);
                    foreach(float dx in new[]{-.168f,.168f})m.Box(Steel,V(x+dx,.776f,side*.638f),V(.024f,.10f,.13f),.004f);
                    m.Box(Dark,V(x,.776f,side*.574f),V(.31f,.094f,.002f),.0005f);
                    foreach(float dx in new[]{-.14f,.14f})m.P(Iron).Ellipsoid(V(x+dx,.849f,side*.709f),V(.007f,.007f,.004f),3,7);
                }
                m.Box(Iron,V(0,.05f,side*.384f),V(1.71f,.10f,.12f),.010f);
                foreach(float x in new[]{-.78f,.78f})m.Box(Steel,V(x,.10f,side*.384f),V(.10f,.055f,.15f),.007f);
            }
            m.Rod(Steel,V(-.90f,1.408f,.58f),V(.90f,1.408f,.58f),.013f,10);
            foreach(float x in new[]{-.72f,-.23f,.23f,.72f})m.Box(paint,V(x,1.35f,.588f),V(.055f,.11f,.025f),.006f);
            var badge=new Model("Temporary dumpster label");
            badge.Box(Cream,Vector3.zero,V(.64f,.20f,.005f),.002f);
            Label(badge,"WASTE ONLY",V(0,.036f,.004f),.53f,Dark);Label(badge,"NO HOT ASH",V(0,-.037f,.004f),.46f,Dark);
            foreach(var part in badge.parts)
            {
                var mesh=part.Value.ToMesh("Temporary dumpster label");m.P(part.Key).Append(mesh,0,Matrix4x4.TRS(V(0,1.03f,.546f),Quaternion.Euler(4.7f,0,0),Vector3.one));Object.DestroyImmediate(mesh);
            }
        }
    }
}
#endif
