#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using ProjectHollywood.Editor.WhiteParty;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

namespace ProjectHollywood.Editor.NeighborhoodArt
{
    public static partial class DetroitVisualPolish
    {
        const string StaffPrefix="ND_Staff_Prop_";
        static int staffInstances;
        static readonly string[] StaffNames={"Break counter","Mop bucket and wringer","Hand truck","Fire extinguisher","First aid box","Time clock and card rack"};
        static Transform[] StaffSources()=>Object.FindObjectsByType<Transform>().Where(t=>t.root.name.StartsWith("24 Surface finish",StringComparison.Ordinal)&&StaffNames.Contains(t.name))
            .OrderBy(PathOf,StringComparer.Ordinal).ToArray();
        static Material StaffEnamel=>Mat("Staff appliance warm enamel",new Color(.79f,.80f,.77f),.32f);
        static Material StaffMetal=>Mat("Staff satin aluminium",new Color(.48f,.52f,.53f),.42f,.30f);
        static Material StaffYellow=>Mat("Staff moulded safety yellow",new Color(.77f,.53f,.075f),.28f);
        static Material StaffRed=>Mat("Staff safety enamel red",new Color(.56f,.045f,.032f),.30f,.08f);
        static Material StaffGlass=>Mat("Staff opaque smoked glass",new Color(.045f,.071f,.078f),.67f,.18f);
        static Material StaffPolymer=>Mat("Staff charcoal appliance polymer",new Color(.11f,.125f,.135f),.30f);

        static void ApplyStaffFacilities(HashSet<MeshRenderer> merged)
        {
            var frames=StaffSources();if(frames.Length!=6)throw new InvalidOperationException("Expected six staff facility groups: "+frames.Length);
            foreach(var frame in frames)
            {
                var sources=frame.GetComponentsInChildren<MeshRenderer>().Where(r=>(r.enabled||merged.Contains(r))&&r.GetComponent<MeshFilter>()&&!r.GetComponent<TextMesh>()).ToArray();
                if(sources.Length==0)throw new InvalidOperationException("Missing staff fixture source: "+frame.name);
                var bounds=LocalBounds(frame,sources);
                var high=GetModel("Staff detailed "+frame.name,m=>
                {
                    m.fittingBounds=bounds;
                    switch(frame.name)
                    {
                        case "Break counter":StaffCounter(m,sources);break;
                        case "Mop bucket and wringer":StaffMopBucket(m);break;
                        case "Hand truck":StaffHandTruck(m);break;
                        case "Fire extinguisher":StaffExtinguisher(m);break;
                        case "First aid box":StaffFirstAid(m);break;
                        case "Time clock and card rack":StaffTimeClock(m);break;
                    }
                });
                // Preserve the original distant appearance, combining its pieces by material.
                var low=GetModel("Staff original distant "+frame.name,m=>
                {
                    m.fittingBounds=bounds;
                    foreach(var r in sources)
                    {
                        var mesh=r.GetComponent<MeshFilter>().sharedMesh;
                        for(int s=0;s<mesh.subMeshCount;s++)m.P(r.sharedMaterials[s]).Append(mesh,s,frame.worldToLocalMatrix*r.localToWorldMatrix);
                    }
                });
                CutFixtureSources(frame,sources.Where(merged.Contains));
                foreach(var r in sources){r.enabled=false;hidden.Add(r);}
                string instance=StaffPrefix+(++staffInstances).ToString("00")+" "+frame.name;
                AttachStreetModel(frame,bounds,high,low,null,instance,true);
                if(frame.name=="Break counter")foreach(var r in root.Find(instance).GetComponent<LODGroup>().GetLODs()[0].renderers)
                    if(r.sharedMaterial==Dark)r.sharedMaterial=StaffPolymer;
                counts[high.name]=1;
            }
        }

        static void StaffCounter(Model m,MeshRenderer[] sources)
        {
            var laminate=sources.Single(r=>r.name=="Base cabinet").sharedMaterial;
            var top=sources.Single(r=>r.name=="Worktop").sharedMaterial;
            m.Box(laminate,V(0,.45f,.008f),V(2,.82f,.55f),.012f);
            m.Box(Dark,V(0,.06f,-.267f),V(1.98f,.12f,.035f),.004f);
            foreach(float x in new[]{-.75f,-.25f,.25f,.75f})
            {
                m.Box(laminate,V(x,.48f,-.288f),V(.486f,.72f,.025f),.009f);
                foreach(float dx in new[]{-.032f,.032f})m.Rod(StaffMetal,V(x+.12f+dx,.74f,-.303f),V(x+.12f+dx,.74f,-.339f),.005f,7);
                m.Rod(StaffMetal,V(x+.086f,.74f,-.339f),V(x+.154f,.74f,-.339f),.006f,8);
            }
            m.Box(top,V(0,.885f,-.01f),V(2.04f,.05f,.62f),.012f);
            // Microwave: rounded enamel case, inset opaque window, handle, display and keypad.
            m.Box(StaffEnamel,V(-.55f,1.063f,.02f),V(.50f,.29f,.375f),.014f);
            foreach(float x in new[]{-.72f,-.38f})foreach(float z in new[]{-.105f,.145f})m.Box(Dark,V(x,.914f,z),V(.025f,.009f,.025f),.002f);
            m.Box(Dark,V(-.603f,1.075f,-.173f),V(.355f,.23f,.014f),.009f);
            m.Box(StaffGlass,V(-.607f,1.075f,-.182f),V(.308f,.19f,.004f),.002f);
            foreach(float y in new[]{1.005f,1.135f})m.Rod(StaffMetal,V(-.397f,y,-.181f),V(-.397f,y,-.209f),.004f,7);
            m.Rod(StaffMetal,V(-.397f,1.003f,-.209f),V(-.397f,1.137f,-.209f),.006f,8);
            m.Box(Dark,V(-.349f,1.075f,-.176f),V(.080f,.23f,.014f),.004f);
            m.Box(StaffGlass,V(-.349f,1.151f,-.185f),V(.064f,.034f,.003f),.001f);
            var display=Mat("Staff appliance display green",new Color(.23f,.42f,.23f),.2f);
            for(int d=0;d<3;d++)
            {
                float x=-.372f+d*.022f;
                foreach(float y in new[]{1.141f,1.151f,1.161f})m.Box(display,V(x,y,-.187f),V(.011f,.002f,.001f),0);
                foreach(float dx in new[]{-.006f,.006f})m.Box(display,V(x+dx,1.151f,-.187f),V(.002f,.020f,.001f),0);
            }
            for(int row=0;row<4;row++)for(int col=0;col<3;col++)m.Box(StaffEnamel,V(-.373f+col*.024f,1.108f-row*.032f,-.185f),V(.015f,.019f,.004f),.002f);
            for(int slot=0;slot<7;slot++)m.Box(Dark,V(-.801f,1.055f+slot*.015f,.06f),V(.002f,.005f,.14f),0);
            // An open brewing bay replaces the solid coffee-maker block.
            m.Box(Dark,V(.25f,.925f,.055f),V(.24f,.030f,.26f),.009f);
            m.Box(Dark,V(.25f,1.105f,.145f),V(.22f,.34f,.075f),.010f);
            m.Box(Dark,V(.25f,1.235f,.038f),V(.235f,.13f,.255f),.012f);
            m.Box(StaffMetal,V(.25f,1.235f,-.095f),V(.18f,.065f,.006f),.004f);
            m.Rod(Dark,V(.25f,1.132f,-.04f),V(.25f,1.171f,-.04f),.009f,8);
            m.P(StaffRed).Ellipsoid(V(.32f,1.234f,-.100f),V(.009f,.009f,.004f),3,8);
            m.P(StaffGlass).Lathe(V(.25f,.943f,-.04f),new[]{R(0,0),R(.064f,0),R(.075f,.018f),R(.075f,.07f),R(.052f,.12f),R(.043f,.13f),R(0,.13f)},22);
            m.P(Dark).Lathe(V(.25f,1.073f,-.04f),new[]{R(0,0),R(.049f,0),R(.049f,.012f),R(0,.012f)},20);
            m.P(Dark).Tube(new[]{V(.31f,1.065f,-.04f),V(.358f,1.06f,-.04f),V(.363f,.982f,-.04f),V(.32f,.969f,-.04f)},new[]{.009f,.010f,.010f,.009f},8);
            Cup(V(.55f,.91f,-.12f),StaffEnamel);Cup(V(.66f,.91f,-.05f),StaffRed);
            m.P(StaffEnamel).Lathe(V(.85f,.91f,.10f),new[]{R(0,0),R(.058f,0),R(.061f,.245f),R(.055f,.26f),R(.018f,.26f),R(.018f,.012f),R(0,.012f)},20);
            m.P(Dark).Lathe(V(.85f,1.171f,.10f),new[]{R(.010f,0),R(.017f,0),R(.017f,.002f),R(.010f,.002f)},16);
            void Cup(Vector3 at,Material material)
            {
                m.P(material).Lathe(at,new[]{R(0,0),R(.040f,0),R(.045f,.095f),R(.043f,.101f),R(.036f,.101f),R(.034f,.012f),R(0,.012f)},20);
                m.P(material).Tube(new[]{at+V(.039f,.081f,0),at+V(.069f,.083f,0),at+V(.078f,.063f,0),at+V(.071f,.031f,0),at+V(.041f,.027f,0)},new[]{.006f,.007f,.007f,.007f,.006f},8);
            }
        }

        static void StaffMopBucket(Model m)
        {
            var bowl=new PropMesh();bowl.Lathe(Vector3.zero,new[]{R(0,.07f),R(.155f,.07f),R(.205f,.29f),R(.210f,.32f),R(.185f,.32f),R(.180f,.294f),R(.135f,.095f),R(0,.095f)},24);
            var mesh=bowl.ToMesh("Oval hollow mop bucket");m.P(StaffYellow).Append(mesh,0,Matrix4x4.Scale(V(1,1,.80f)));Object.DestroyImmediate(mesh);
            foreach(float z in new[]{-.12f,.12f})m.Box(StaffMetal,V(0,.066f,z),V(.36f,.026f,.045f),.003f);
            foreach(float x in new[]{-.16f,.16f})foreach(float z in new[]{-.12f,.12f})
            {
                m.Box(StaffMetal,V(x,.055f,z),V(.027f,.04f,.035f),.002f);
                m.Rod(Dark,V(x-.021f,.029f,z),V(x+.021f,.029f,z),.029f,12);
            }
            m.Box(StaffYellow,V(.08f,.326f,0),V(.20f,.025f,.25f),.004f);
            foreach(int side in new[]{-1,1})
            {
                m.Box(StaffYellow,V(.08f,.41f,side*.123f),V(.20f,.16f,.020f),.009f);
                for(int rib=0;rib<6;rib++)m.Box(Dark,V(-.002f+rib*.033f,.41f,side*.135f),V(.013f,.105f,.003f),.001f);
                m.Box(StaffYellow,V(.08f+side*.093f,.41f,0),V(.014f,.16f,.25f),.004f);
            }
            m.Rod(StaffMetal,V(.08f,.47f,-.13f),V(.08f,.47f,.13f),.012f,10);
            m.P(StaffMetal).Tube(new[]{V(.08f,.47f,.145f),V(.08f,.56f,.19f),V(.08f,.61f,.08f)},new[]{.011f,.011f,.011f},8);
            m.Rod(Dark,V(.04f,.61f,.08f),V(.12f,.61f,.08f),.018f,10);
            var bottom=V(.052f,.25f,.02f);var top=V(-.20f,1.40f,.02f);
            m.Rod(StaffMetal,bottom,top,.012f,10);m.Rod(Dark,Vector3.Lerp(bottom,top,.87f),top,.016f,10);
            for(int i=0;i<10;i++)m.P(Cream).Tube(new[]{bottom+V((i%5-2)*.012f,0,(i/5-.5f)*.035f),bottom+V((i%5-2)*.019f,-.12f,(i/5-.5f)*.055f)},new[]{.008f,.011f},6);
            foreach(int side in new[]{-1,1})m.Rod(StaffMetal,V(side*.16f,.26f,0),V(side*.16f,.41f,-.05f),.006f,8);
            m.Rod(Dark,V(-.16f,.41f,-.05f),V(.16f,.41f,-.05f),.009f,8);
        }

        static void StaffHandTruck(Model m)
        {
            var paint=Mat("Staff trolley blue steel",new Color(.095f,.22f,.36f),.30f,.20f);
            foreach(int side in new[]{-1,1})
            {
                m.P(paint).Tube(new[]{V(side*.17f,.08f,.10f),V(side*.17f,.89f,-.035f),V(side*.17f,1.18f,-.075f),V(side*.13f,1.23f,-.03f)},new[]{.016f,.016f,.016f,.016f},10);
                m.Rod(Dark,V(side*.13f,1.23f,-.03f),V(side*.13f,1.23f,.08f),.023f,10);
                m.Rod(Dark,V(side*.20f,.10f,.10f),V(side*.26f,.10f,.10f),.10f,20);
                m.Rod(StaffMetal,V(side*.262f,.10f,.10f),V(side*.266f,.10f,.10f),.043f,12);
                m.Box(paint,V(side*.17f,.13f,.085f),V(.055f,.13f,.035f),.004f);
            }
            foreach(float y in new[]{.20f,.48f,.76f})m.Rod(paint,V(-.17f,y,.10f-(y-.08f)*.165f),V(.17f,y,.10f-(y-.08f)*.165f),.012f,8);
            m.Rod(StaffMetal,V(-.25f,.1f,.1f),V(.25f,.1f,.1f),.016f,10);
            m.Box(StaffMetal,V(0,.022f,-.08f),V(.36f,.020f,.22f),.009f);
            m.Box(paint,V(0,.07f,.025f),V(.36f,.09f,.015f),.004f);
            for(int i=0;i<5;i++)m.Box(Dark,V(-.14f+i*.07f,.033f,-.08f),V(.012f,.002f,.17f),0);
        }

        static void StaffExtinguisher(Model m)
        {
            m.Box(StaffMetal,V(0,0,.008f),V(.12f,.20f,.016f),.008f);
            m.P(StaffRed).Lathe(V(0,-.25f,.09f),new[]{R(0,0),R(.052f,0),R(.072f,.018f),R(.075f,.07f),R(.075f,.40f),R(.064f,.46f),R(.026f,.49f),R(0,.49f)},24);
            m.P(Cream).Lathe(V(0,-.125f,.09f),new[]{R(.0755f,0),R(.0755f,.19f)},24);
            m.Box(StaffRed,V(0,-.05f,.167f),V(.067f,.025f,.002f),.001f);
            for(int row=0;row<4;row++)m.Box(Dark,V(0,-.075f+row*.022f,.168f),V(.055f,.004f,.001f),0);
            m.Rod(StaffMetal,V(0,.235f,.09f),V(0,.30f,.09f),.021f,12);
            m.Box(Dark,V(.015f,.306f,.09f),V(.12f,.018f,.030f),.004f);
            m.Box(StaffMetal,V(.012f,.336f,.09f),V(.12f,.012f,.025f),.004f,Quaternion.Euler(0,0,-10));
            m.P(StaffMetal).Ring(V(-.055f,.314f,.09f),Vector3.forward,.018f,.003f,16,5);
            m.Rod(Dark,V(0,.258f,.11f),V(0,.258f,.141f),.024f,16);
            m.Rod(Cream,V(0,.258f,.142f),V(0,.258f,.144f),.019f,16);
            m.Rod(Dark,V(0,.258f,.146f),V(.010f,.267f,.146f),.0016f,5);
            m.P(Dark).Tube(new[]{V(.035f,.28f,.09f),V(.106f,.23f,.09f),V(.112f,.10f,.09f),V(.098f,-.14f,.09f)},new[]{.009f,.009f,.009f,.009f},9);
            m.Rod(Dark,V(.098f,-.12f,.09f),V(.094f,-.20f,.09f),.015f,10);
        }

        static void StaffFirstAid(Model m)
        {
            m.Box(StaffEnamel,V(0,0,.057f),V(.36f,.28f,.114f),.012f);
            m.Box(Dark,V(0,0,.117f),V(.34f,.26f,.006f),.004f);
            m.Box(StaffEnamel,V(0,0,.125f),V(.333f,.253f,.013f),.009f);
            m.Box(StaffRed,V(0,0,.134f),V(.052f,.15f,.004f),.001f);m.Box(StaffRed,V(0,0,.134f),V(.15f,.052f,.004f),.001f);
            foreach(float y in new[]{-.083f,.083f})m.Rod(StaffMetal,V(-.177f,y-.018f,.12f),V(-.177f,y+.018f,.12f),.006f,8);
            m.Box(StaffMetal,V(.152f,0,.137f),V(.017f,.055f,.010f),.002f);
            m.P(StaffMetal).Tube(new[]{V(-.05f,.14f,.055f),V(-.05f,.17f,.055f),V(.05f,.17f,.055f),V(.05f,.14f,.055f)},new[]{.005f,.005f,.005f,.005f},8);
        }

        static void StaffTimeClock(Model m)
        {
            m.Box(StaffEnamel,V(0,0,.07f),V(.26f,.30f,.14f),.012f);
            m.Box(Dark,V(0,.05f,.145f),V(.19f,.105f,.012f),.008f);
            m.Box(StaffGlass,V(0,.05f,.153f),V(.165f,.080f,.004f),.002f);
            foreach(float x in new[]{-.055f,-.019f,.019f,.055f})
            {
                foreach(float y in new[]{.025f,.05f,.075f})m.Box(Cream,V(x,y,.156f),V(.022f,.003f,.002f),0);
                foreach(float dx in new[]{-.011f,.011f})m.Box(Cream,V(x+dx,.05f,.156f),V(.003f,.05f,.002f),0);
            }
            m.Box(Dark,V(0,-.092f,.145f),V(.15f,.016f,.008f),.002f);
            m.Box(StaffMetal,V(0,-.107f,.148f),V(.17f,.008f,.012f),.002f);
            m.Box(StaffMetal,V(0,-.45f,.025f),V(.30f,.45f,.05f),.009f);
            for(int row=0;row<2;row++)for(int col=0;col<3;col++)
            {
                float x=-.09f+col*.09f,y=-.36f-row*.18f;
                m.Box(Cream,V(x,y,.054f),V(.075f,.15f,.004f),.001f);
                m.Box(StaffEnamel,V(x,y-.050f,.065f),V(.084f,.072f,.018f),.003f);
                for(int line=0;line<3;line++)m.Box(Dark,V(x,y+.035f+line*.013f,.058f),V(.048f,.002f,.001f),0);
            }
        }
    }
}
#endif
