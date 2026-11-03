using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectHollywood.Gameplay
{
    // Meter-scale cosmetic geometry. No colliders, physics components, networking or damage state.
    public sealed class WeaponModelRig
    {
        public Transform root, muzzle, slide, needle, fluid, reservoirFluid, cryoAssembly, chronoAssembly;
        public readonly List<Renderer> indicators = new List<Renderer>();
        public readonly List<Renderer> accents = new List<Renderer>();
        public Vector3 slideRest;
        int _lastPressure=-1, _lastCapacity=-1;
        public void Pressure(int value,int capacity)
        {
            if(value==_lastPressure && capacity==_lastCapacity)return;
            _lastPressure=value;_lastCapacity=capacity;
            float f=Mathf.Clamp01(value/(float)Mathf.Max(1,capacity));
            if(needle)needle.localRotation=Quaternion.Euler(0,0,Mathf.Lerp(120,-120,f));
            if(fluid)
            {
                float fill=.12f+.88f*f;var s=fluid.localScale;s.y=fill;fluid.localScale=s;
                var p=fluid.localPosition;p.y=.05f-.0525f*(1-fill);fluid.localPosition=p;
            }
            if(reservoirFluid)
            {
                float fill=.18f+.82f*f;var s=reservoirFluid.localScale;s.y=fill;reservoirFluid.localScale=s;
                var p=reservoirFluid.localPosition;p.y=-.002f-.04f*(1-fill);reservoirFluid.localPosition=p;
            }
            for(int i=0;i<indicators.Count;i++)indicators[i].sharedMaterial=WeaponModelFactory.Material(i<Mathf.CeilToInt(f*indicators.Count)?"PressureLight":"Rubber");
        }
        public void Kick(float normalized)
        {if(slide)slide.localPosition=slideRest+Vector3.back*(Mathf.Sin(Mathf.Clamp01(normalized)*Mathf.PI)*.045f);}
        public void RayColour(bool time)
        {
            foreach(var r in accents)r.sharedMaterial=WeaponModelFactory.Material(time?"Chrono":"Cryo");
            if(cryoAssembly)cryoAssembly.gameObject.SetActive(!time);if(chronoAssembly)chronoAssembly.gameObject.SetActive(time);
        }
    }

    public static class WeaponModelFactory
    {
        static readonly Dictionary<string,Material> Mats=new Dictionary<string,Material>();
        static readonly Dictionary<string,Mesh> Meshes=new Dictionary<string,Mesh>();
        public static Material Material(string key)
        {
            if(Mats.TryGetValue(key,out var m)&&m)return m;
            m=key=="Oil"?Resources.Load<Material>("WeaponPolish/M_ClearOilVolume"):null;
            if(!m)m=Resources.Load<Material>("WeaponPolish/M_"+key);
            if(!m)
            {
                Color c=Colour(key);m=new Material(Shader.Find("Universal Render Pipeline/Lit")??Shader.Find("Standard")){name="Weapon "+key};
                m.SetColor("_BaseColor",c);m.SetFloat("_Smoothness",key=="Steel"?.65f:key=="Rubber"?.2f:.35f);
                m.SetFloat("_Metallic",key=="Steel"||key=="Gunmetal"||key=="Brass"?.7f:0);
                if(key=="Cryo"||key=="Chrono"||key=="PressureLight")
                {m.EnableKeyword("_EMISSION");m.SetColor("_EmissionColor",c*1.5f);m.globalIlluminationFlags=MaterialGlobalIlluminationFlags.RealtimeEmissive;}
            }
            Mats[key]=m;return m;
        }
        public static Color Colour(string k)
        {
            switch(k)
            {
                case "Steel":return new Color(.65f,.72f,.75f);
                case "Brass":return new Color(.6f,.38f,.12f);
                case "Ivory":return new Color(.81f,.78f,.63f);
                case "Oil":return new Color(.91f,.96f,1f,.075f);
                case "Glass":return new Color(.96f,.98f,1f,.055f);
                case "BlueCap":return new Color(.23f,.51f,.75f);
                case "Hidden":return Color.clear;
                case "Teal":return new Color(.035f,.23f,.24f);
                case "Wood":return new Color(.35f,.19f,.085f);
                case "Red":return new Color(.52f,.07f,.045f);
                case "Cryo":return new Color(.12f,.66f,1f);
                case "Chrono":return new Color(1f,.55f,.08f);
                case "PressureLight":return new Color(.35f,.95f,.64f);
                case "Label":return Color.white;
                case "LabelPaper":return new Color(.95f,.96f,.96f);
                case "Rubber":return new Color(.025f,.03f,.034f);
                default:return new Color(.12f,.16f,.19f);
            }
        }
        public static Transform Root(Transform parent,string name)
        {var t=new GameObject(name).transform;t.SetParent(parent,false);t.gameObject.layer=2;return t;}
        static Transform MeshPart(Transform parent,string name,Mesh mesh,Material mat,Vector3 p,Quaternion q)
        {
            var t=Root(parent,name);t.localPosition=p;t.localRotation=q;
            t.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;var r=t.gameObject.AddComponent<MeshRenderer>();r.sharedMaterial=mat;
            r.shadowCastingMode=ShadowCastingMode.On;r.receiveShadows=true;return t;
        }
        public static Transform Box(Transform parent,string name,Vector3 p,Vector3 size,string mat,float bevel=.008f,Vector3 euler=default)
        {
            string key=$"b{size.x:F4},{size.y:F4},{size.z:F4},{bevel:F4}";
            if(!Meshes.TryGetValue(key,out var mesh)||!mesh)
            {
                float x=size.x/2,y=size.y/2,b=Mathf.Min(bevel,Mathf.Min(x,y)*.7f);
                var outline=new[]{new Vector2(-x+b,-y),new Vector2(x-b,-y),new Vector2(x,-y+b),new Vector2(x,y-b),new Vector2(x-b,y),new Vector2(-x+b,y),new Vector2(-x,y-b),new Vector2(-x,-y+b)};
                Meshes[key]=mesh=Extruded(outline,size.z,name);
            }
            return MeshPart(parent,name,mesh,Material(mat),p,Quaternion.Euler(euler));
        }
        public static Transform Shape(Transform parent,string name,Vector2[] points,float depth,string mat,Vector3 p=default)
        {
            string key=name+depth;
            if(!Meshes.TryGetValue(key,out var mesh)||!mesh)Meshes[key]=mesh=Extruded(points,depth,name);
            return MeshPart(parent,name,mesh,Material(mat),p,Quaternion.identity);
        }
        static Mesh Extruded(Vector2[] outline,float depth,string name)
        {
            float area=0;for(int i=0;i<outline.Length;i++){var a=outline[i];var b=outline[(i+1)%outline.Length];area+=a.x*b.y-b.x*a.y;}
            if(area<0){outline=(Vector2[])outline.Clone();System.Array.Reverse(outline);}
            var v=new List<Vector3>();var uv=new List<Vector2>();var tri=new List<int>();
            void Face(Vector3 a,Vector3 b,Vector3 c)
            {
                int n=v.Count;v.Add(a);v.Add(b);v.Add(c);var normal=Vector3.Cross(b-a,c-a);
                Vector2 UV(Vector3 p)=>Mathf.Abs(normal.z)>=Mathf.Max(Mathf.Abs(normal.x),Mathf.Abs(normal.y))?new Vector2(p.x*2,p.y*2):Mathf.Abs(normal.x)>=Mathf.Abs(normal.y)?new Vector2(p.z*2,p.y*2):new Vector2(p.x*2,p.z*2);
                uv.Add(UV(a));uv.Add(UV(b));uv.Add(UV(c));tri.AddRange(new[]{n,n+1,n+2});
            }
            Vector3 P(int i,float z)=>new Vector3(outline[i].x,outline[i].y,z);
            for(int i=1;i<outline.Length-1;i++){Face(P(0,depth/2),P(i,depth/2),P(i+1,depth/2));Face(P(0,-depth/2),P(i+1,-depth/2),P(i,-depth/2));}
            for(int i=0;i<outline.Length;i++){int j=(i+1)%outline.Length;Face(P(i,-depth/2),P(j,-depth/2),P(j,depth/2));Face(P(i,-depth/2),P(j,depth/2),P(i,depth/2));}
            var mesh=new Mesh{name=name};mesh.SetVertices(v);mesh.SetUVs(0,uv);mesh.SetTriangles(tri,0);mesh.RecalculateNormals();mesh.RecalculateBounds();return mesh;
        }
        public static Transform Lathe(Transform parent,string name,Vector2[] profile,string mat,Vector3 p=default,Vector3 euler=default,int sides=20)
        {
            string key=name+sides;
            if(!Meshes.TryGetValue(key,out var mesh)||!mesh)
            {
                var v=new List<Vector3>();var uv=new List<Vector2>();var tri=new List<int>();
                for(int row=0;row<profile.Length;row++)for(int j=0;j<=sides;j++)
                {float a=j*Mathf.PI*2/sides;v.Add(new Vector3(Mathf.Cos(a)*profile[row].x,profile[row].y,Mathf.Sin(a)*profile[row].x));uv.Add(new Vector2(j/(float)sides,row/(float)(profile.Length-1)));}
                for(int i=0;i<profile.Length-1;i++)for(int j=0;j<sides;j++)
                {int a=i*(sides+1)+j,b=a+sides+1;tri.AddRange(new[]{a,b,a+1,a+1,b,b+1});}
                mesh=new Mesh{name=name};mesh.SetVertices(v);mesh.SetUVs(0,uv);mesh.SetTriangles(tri,0);mesh.RecalculateNormals();mesh.RecalculateBounds();Meshes[key]=mesh;
            }
            return MeshPart(parent,name,mesh,Material(mat),p,Quaternion.Euler(euler));
        }
        public static Transform Cylinder(Transform parent,string name,Vector3 p,float radius,float height,string mat,Vector3 euler=default)
        {
            string key=$"Cylinder {radius:F4} {height:F4}";
            return Lathe(parent,key,new[]{new Vector2(0,-height/2),new Vector2(radius*.9f,-height/2),new Vector2(radius,-height*.4f),new Vector2(radius,height*.4f),new Vector2(radius*.9f,height/2),new Vector2(0,height/2)},mat,p,euler);
        }
        public static LineRenderer Cable(Transform parent,string name,Vector3[] points,float width,string mat,bool loop=false)
        {
            var t=Root(parent,name);var l=t.gameObject.AddComponent<LineRenderer>();l.useWorldSpace=false;l.sharedMaterial=Material(mat);l.loop=loop;l.positionCount=points.Length;l.SetPositions(points);
            l.widthMultiplier=width;l.numCornerVertices=3;l.numCapVertices=3;l.shadowCastingMode=ShadowCastingMode.Off;return l;
        }
        public static void Ring(Transform parent,string name,float radius,Vector3 p,string mat,float width=.009f,int segments=36,Vector3 euler=default)
        {
            var points=new Vector3[segments];for(int i=0;i<segments;i++){float a=i*Mathf.PI*2/segments;points[i]=new Vector3(Mathf.Cos(a)*radius,Mathf.Sin(a)*radius,0);}
            var l=Cable(parent,name,points,width,mat,true);l.transform.localPosition=p;l.transform.localRotation=Quaternion.Euler(euler);
        }
        public static Transform Label(Transform parent,Vector3 p,Vector2 size,Vector3 euler=default)
        {
            const string key="label quad";
            if(!Meshes.TryGetValue(key,out var m)||!m)
            {
                m=new Mesh{name="Printed label face"};m.vertices=new[]{new Vector3(-.5f,-.5f,0),new Vector3(.5f,-.5f,0),new Vector3(.5f,.5f,0),new Vector3(-.5f,.5f,0)};
                m.uv=new[]{new Vector2(1,0),new Vector2(0,0),new Vector2(0,1),new Vector2(1,1)};m.triangles=new[]{0,1,2,0,2,3};m.RecalculateNormals();m.RecalculateBounds();Meshes[key]=m;
            }
            var t=MeshPart(parent,"Slippin' & Slippin' printed label",m,Material("Label"),p,Quaternion.Euler(euler));t.localScale=new Vector3(size.x,size.y,1);return t;
        }
        public static void WrappedLabel(Transform parent,Vector3 centre,float radius,float height,float arc,float yaw=0)
        {
            string key=$"Wrap {radius:F4} {height:F4} {arc:F4}";
            if(!Meshes.TryGetValue(key,out var mesh)||!mesh)
            {
                var v=new List<Vector3>();var uv=new List<Vector2>();var tri=new List<int>();const int cols=24;
                for(int row=0;row<2;row++)for(int i=0;i<=cols;i++)
                {float u=i/(float)cols,a=(.5f-u)*arc;v.Add(new Vector3(Mathf.Sin(a)*radius,(row-.5f)*height,Mathf.Cos(a)*radius));uv.Add(new Vector2(u,row));}
                for(int i=0;i<cols;i++)tri.AddRange(new[]{i,i+cols+1,i+1,i+1,i+cols+1,i+cols+2});
                mesh=new Mesh{name="Curved printed bottle label"};mesh.SetVertices(v);mesh.SetUVs(0,uv);mesh.SetTriangles(tri,0);mesh.RecalculateNormals();mesh.RecalculateBounds();Meshes[key]=mesh;
            }
            MeshPart(parent,"Curved Slipstream reservoir label",mesh,Material("Label"),centre,Quaternion.Euler(0,yaw,0));
        }
        public static WeaponModelRig OilGun(Transform parent)
        {
            var rig=new WeaponModelRig{root=Root(parent,"Slippin' & Slippin' — baby oil pressure gun")};var r=rig.root;
            Box(r,"Cast receiver",new Vector3(0,.05f,.12f),new Vector3(.165f,.17f,.36f),"Gunmetal",.025f);
            Box(r,"Ivory service side plate",new Vector3(-.09f,.07f,.1f),new Vector3(.012f,.11f,.25f),"Ivory");
            Box(r,"Teal receiver top rail",new Vector3(0,.145f,.15f),new Vector3(.18f,.035f,.33f),"Teal");
            Box(r,"Raked rubber pistol grip",new Vector3(0,-.105f,.015f),new Vector3(.095f,.235f,.12f),"Rubber",.018f,new Vector3(-12,0,0));
            for(int i=0;i<6;i++)Box(r,"Grip traction ridge",new Vector3(0,-.19f+i*.027f,-.047f+i*.002f),new Vector3(.102f,.007f,.012f),"Gunmetal",.002f);
            Cable(r,"Steel trigger guard",new[]{new Vector3(0,-.045f,.08f),new Vector3(0,-.17f,.11f),new Vector3(0,-.16f,.22f),new Vector3(0,-.06f,.24f)},.016f,"Steel");
            Box(r,"Brass trigger",new Vector3(0,-.09f,.14f),new Vector3(.025f,.07f,.018f),"Brass",.004f,new Vector3(-20,0,0));
            Cylinder(r,"Brass barrel seat",new Vector3(0,.06f,.34f),.068f,.1f,"Brass",new Vector3(90,0,0));
            Cylinder(r,"Stepped steel nozzle",new Vector3(0,.06f,.45f),.045f,.15f,"Steel",new Vector3(90,0,0));
            Cylinder(r,"Black nozzle opening",new Vector3(0,.06f,.531f),.027f,.009f,"Rubber",new Vector3(90,0,0));
            Ring(r,"Nozzle lip",.038f,new Vector3(0,.06f,.537f),"Brass",.007f);
            rig.muzzle=Root(r,"Muzzle");rig.muzzle.localPosition=new Vector3(0,.06f,.55f);
            var reservoir=Root(r,"Pressure reservoir");
            var tank=Bottle(reservoir);tank.localPosition=new Vector3(0,.23f,.08f);tank.localScale=Vector3.one*1.5f;
            rig.reservoirFluid=tank.Find("Colourless mineral oil");
            rig.fluid=Box(r,"Live: oil sight glass level",new Vector3(.089f,.05f,.16f),new Vector3(.012f,.105f,.035f),"Oil",.002f);
            Cable(r,"Reinforced oil feed hose",new[]{new Vector3(-.11f,.2f,.08f),new Vector3(-.17f,.17f,.09f),new Vector3(-.195f,.04f,.17f),new Vector3(-.19f,-.035f,.32f),new Vector3(-.115f,.025f,.37f),new Vector3(-.055f,.06f,.35f)},.024f,"Rubber");
            rig.slide=Root(r,"Live: pump carriage");rig.slide.localPosition=new Vector3(0,-.06f,.3f);rig.slideRest=rig.slide.localPosition;
            Cylinder(rig.slide,"Pump housing",Vector3.zero,.058f,.14f,"Teal",new Vector3(90,0,0));
            for(int i=0;i<5;i++)Cylinder(rig.slide,"Pump rib",new Vector3(0,0,-.06f+i*.03f),.062f,.009f,"Rubber",new Vector3(90,0,0));
            var gauge=Root(r,"Live: pressure gauge");gauge.localPosition=new Vector3(-.104f,.09f,.01f);gauge.localRotation=Quaternion.Euler(0,-90,0);
            Cylinder(gauge,"Gauge steel bezel",Vector3.zero,.06f,.018f,"Steel",new Vector3(90,0,0));
            Cylinder(gauge,"Gauge ivory dial",new Vector3(0,0,.011f),.05f,.006f,"Ivory",new Vector3(90,0,0));
            for(int i=0;i<9;i++){float a=(-120+i*30)*Mathf.Deg2Rad;var t=Box(gauge,"Gauge scale",new Vector3(Mathf.Sin(a)*.04f,Mathf.Cos(a)*.04f,.016f),new Vector3(.003f,.009f,.002f),i<2?"Red":"Gunmetal",.001f);t.localRotation=Quaternion.Euler(0,0,-a*Mathf.Rad2Deg);}
            rig.needle=Root(gauge,"Live: gauge needle");rig.needle.localPosition=new Vector3(0,0,.02f);Box(rig.needle,"Needle",new Vector3(0,.016f,0),new Vector3(.003f,.04f,.003f),"Red",.001f);
            for(int i=0;i<6;i++)rig.indicators.Add(Box(r,"Live: pressure LED",new Vector3(.089f,.075f,.015f+i*.029f),new Vector3(.008f,.014f,.018f),"PressureLight",.002f).GetComponent<Renderer>());
            foreach(float z in new[]{-.015f,.22f})Cylinder(r,"Service plate retaining screw",new Vector3(-.101f,.07f,z),.009f,.007f,"Steel",new Vector3(0,0,90));
            rig.Pressure(6,6);return rig;
        }
        public static Transform Axe(Transform parent)
        {
            var r=Root(parent,"Forged rescue axe");
            Lathe(r,"Tapered ash shaft",new[]{new Vector2(0,-.26f),new Vector2(.027f,-.25f),new Vector2(.022f,.08f),new Vector2(.027f,.4f),new Vector2(.025f,.61f),new Vector2(0,.62f)},"Wood");
            for(int i=0;i<12;i++)Cylinder(r,"Leather handle wrap",new Vector3(0,-.23f+i*.021f,0),.029f,.014f,"Rubber");
            Cylinder(r,"Grip heel",new Vector3(0,-.26f,0),.036f,.024f,"Brass");
            Shape(r,"Forged axe cheek",new[]{new Vector2(-.075f,.48f),new Vector2(-.075f,.66f),new Vector2(.10f,.66f),new Vector2(.25f,.72f),new Vector2(.28f,.67f),new Vector2(.31f,.44f),new Vector2(.27f,.40f),new Vector2(.12f,.47f)},.07f,"Gunmetal");
            Shape(r,"Honed axe bevel",new[]{new Vector2(.25f,.72f),new Vector2(.28f,.74f),new Vector2(.35f,.69f),new Vector2(.39f,.40f),new Vector2(.31f,.36f),new Vector2(.27f,.40f),new Vector2(.31f,.44f),new Vector2(.28f,.67f)},.072f,"Steel");
            Cylinder(r,"Head eye collar",new Vector3(0,.53f,0),.043f,.17f,"Steel");return r;
        }
        public static Transform Bottle(Transform parent)
        {
            var r=Root(parent,"Slippin' & Slippin' oil bottle");
            BottleShell(r,"Clear PET bottle",1,"Glass");
            var oil=BottleShell(r,"Colourless mineral oil",.94f,"Oil");oil.localPosition=Vector3.down*.002f;
            Cylinder(r,"Baby blue ribbed safety cap",new Vector3(0,.247f,0),.032f,.036f,"BlueCap");
            for(int i=0;i<24;i++){float a=i*Mathf.PI/12;var rib=Box(r,"Cap grip rib",new Vector3(Mathf.Cos(a)*.032f,.247f,Mathf.Sin(a)*.032f),new Vector3(.003f,.026f,.003f),"BlueCap",.001f);rib.localRotation=Quaternion.Euler(0,-a*Mathf.Rad2Deg,0);}
            Label(r,new Vector3(0,.073f,.0385f),new Vector2(.103f,.13f));
            Box(r,"White reverse of front label",new Vector3(0,.073f,.0379f),new Vector3(.103f,.13f,.0005f),"LabelPaper",.003f);
            Label(r,new Vector3(0,.073f,-.0385f),new Vector2(.103f,.13f),new Vector3(0,180,0));
            Box(r,"White reverse of rear label",new Vector3(0,.073f,-.0379f),new Vector3(.103f,.13f,.0005f),"LabelPaper",.003f);return r;
        }
        static Transform BottleShell(Transform parent,string name,float size,string material)
        {
            string key="Rounded rectangular baby oil bottle "+material;
            if(!Meshes.TryGetValue(key,out var mesh)||!mesh)
            {
                // Width, height, depth of the classic soft rectangular drugstore bottle.
                var rows=new[]{new Vector3(0,-.04f,0),new Vector3(.055f,-.04f,.031f),new Vector3(.065f,-.029f,.037f),new Vector3(.066f,.145f,.037f),new Vector3(.061f,.175f,.034f),new Vector3(.043f,.201f,.028f),new Vector3(.026f,.216f,.024f),new Vector3(.026f,.232f,.024f),new Vector3(0,.232f,0)};
                if(material=="Oil")rows=new[]{new Vector3(0,-.04f,0),new Vector3(.055f,-.04f,.031f),new Vector3(.065f,-.029f,.037f),new Vector3(.066f,.145f,.037f),new Vector3(.061f,.176f,.034f),new Vector3(0,.176f,0)};
                const int sides=48;var v=new List<Vector3>();var uv=new List<Vector2>();var tri=new List<int>();
                foreach(var row in rows)for(int i=0;i<=sides;i++)
                {float a=i*Mathf.PI*2/sides,c=Mathf.Cos(a),s=Mathf.Sin(a);v.Add(new Vector3(Mathf.Sign(c)*Mathf.Sqrt(Mathf.Abs(c))*row.x,row.y,Mathf.Sign(s)*Mathf.Sqrt(Mathf.Abs(s))*row.z));uv.Add(new Vector2(i/(float)sides,(row.y+.04f)/.272f));}
                for(int j=0;j<rows.Length-1;j++)for(int i=0;i<sides;i++){int a=j*(sides+1)+i,b=a+sides+1;tri.AddRange(new[]{a,b,a+1,a+1,b,b+1});}
                mesh=new Mesh{name=key};mesh.SetVertices(v);mesh.SetUVs(0,uv);mesh.SetTriangles(tri,0);mesh.RecalculateNormals();mesh.RecalculateBounds();Meshes[key]=mesh;
            }
            var t=MeshPart(parent,name,mesh,Material(material),Vector3.zero,Quaternion.identity);t.localScale=Vector3.one*size;
            t.GetComponent<Renderer>().shadowCastingMode=ShadowCastingMode.Off;return t;
        }
        public static Transform Bat(Transform parent)
        {
            var r=Root(parent,"Turned maple baseball bat");
            Lathe(r,"Maple bat profile",new[]{new Vector2(0,-.13f),new Vector2(.035f,-.13f),new Vector2(.035f,-.1f),new Vector2(.018f,-.09f),new Vector2(.018f,.16f),new Vector2(.026f,.32f),new Vector2(.043f,.57f),new Vector2(.049f,.76f),new Vector2(.043f,.84f),new Vector2(0,.86f)},"Wood");
            for(int i=0;i<15;i++)Cylinder(r,"Woven grip tape",new Vector3(0,-.085f+i*.016f,0),.021f,.011f,"Rubber");
            Cylinder(r,"Bat collar stripe",new Vector3(0,.4f,0),.033f,.024f,"Red");Cylinder(r,"Bat heel cap",new Vector3(0,-.132f,0),.035f,.014f,"Gunmetal");return r;
        }
        public static Transform Spatula(Transform parent)
        {
            var r=Root(parent,"Slotted cook-line spatula");Box(r,"Black handle",new Vector3(0,.1f,0),new Vector3(.035f,.25f,.034f),"Rubber",.012f);
            Box(r,"Forged neck",new Vector3(0,.265f,.018f),new Vector3(.023f,.09f,.014f),"Steel",.004f,new Vector3(-18,0,0));
            Box(r,"Blade heel",new Vector3(0,.307f,.032f),new Vector3(.13f,.025f,.008f),"Steel",.004f);
            for(int i=0;i<5;i++)Box(r,"Slotted blade tine",new Vector3(-.058f+i*.029f,.366f,.034f),new Vector3(.018f,.13f,.007f),"Steel",.003f);
            Box(r,"Blade tip",new Vector3(0,.432f,.034f),new Vector3(.134f,.018f,.006f),"Steel",.003f);
            foreach(float y in new[]{.035f,.16f})Cylinder(r,"Handle rivet",new Vector3(0,y,.019f),.005f,.005f,"Steel",new Vector3(90,0,0));return r;
        }
        public static WeaponModelRig UtilityGun(Transform parent)
        {
            var rig=new WeaponModelRig{root=Root(parent,"Field utility ray — cryo and chrono")};var r=rig.root;
            Box(r,"Machined receiver",new Vector3(0,.025f,.11f),new Vector3(.15f,.17f,.34f),"Gunmetal",.025f);
            Box(r,"Insulated grip",new Vector3(0,-.13f,.01f),new Vector3(.09f,.22f,.12f),"Rubber",.018f,new Vector3(-12,0,0));
            Box(r,"Ivory instrument casing",new Vector3(0,.13f,.11f),new Vector3(.17f,.045f,.24f),"Ivory");
            Cylinder(r,"Emitter barrel",new Vector3(0,.04f,.36f),.052f,.26f,"Steel",new Vector3(90,0,0));
            for(int i=0;i<4;i++)
            {
                var coil=Root(r,"Live: induction collar");coil.localPosition=new Vector3(0,.04f,.26f+i*.065f);
                Ring(coil,"Illuminated coil",.069f,Vector3.zero,"Cryo",.014f);rig.accents.Add(coil.GetComponentInChildren<Renderer>());
            }
            var core=Box(r,"Live: power cell",new Vector3(0,.2f,.12f),new Vector3(.105f,.10f,.18f),"Cryo",.012f);rig.accents.Add(core.GetComponent<Renderer>());
            foreach(float x in new[]{-.065f,.065f})Box(r,"Power-cell guard",new Vector3(x,.205f,.12f),new Vector3(.022f,.13f,.21f),"Gunmetal");
            Cylinder(r,"Emitter dark bore",new Vector3(0,.04f,.495f),.04f,.009f,"Rubber",new Vector3(90,0,0));
            Ring(r,"Emitter lens ring",.032f,new Vector3(0,.04f,.503f),"Cryo",.013f);rig.accents.Add(r.GetChild(r.childCount-1).GetComponent<Renderer>());
            for(int i=0;i<3;i++){Box(r,"Receiver vent",new Vector3(-.078f,.03f,.04f+i*.055f),new Vector3(.008f,.065f,.02f),"Rubber");}
            rig.slide=Box(r,"Live: recoil block",new Vector3(0,.04f,-.095f),new Vector3(.12f,.12f,.06f),"Steel",.015f);rig.slideRest=rig.slide.localPosition;
            rig.cryoAssembly=Root(r,"Cryo cooling-fin assembly");
            foreach(float x in new[]{-.087f,.087f})for(int i=0;i<4;i++)Box(rig.cryoAssembly,"Cryo radiator fin",new Vector3(x,.035f,.25f+i*.06f),new Vector3(.021f,.16f,.014f),"Teal",.003f);
            rig.chronoAssembly=Root(r,"Chrono clockwork module");
            var clock=Root(rig.chronoAssembly,"Time regulator dial");clock.localPosition=new Vector3(-.102f,.09f,.12f);clock.localRotation=Quaternion.Euler(0,-90,0);
            Cylinder(clock,"Clockwork brass bezel",Vector3.zero,.09f,.025f,"Brass",new Vector3(90,0,0));
            Cylinder(clock,"Clockwork ivory face",new Vector3(0,0,.014f),.078f,.005f,"Ivory",new Vector3(90,0,0));
            for(int i=0;i<12;i++){float a=i*Mathf.PI/6;Box(clock,"Time dial index",new Vector3(Mathf.Sin(a)*.062f,Mathf.Cos(a)*.062f,.02f),new Vector3(.005f,.012f,.003f),"Gunmetal",.001f,new Vector3(0,0,-i*30));}
            Box(clock,"Minute hand",new Vector3(0,.025f,.024f),new Vector3(.005f,.053f,.003f),"Gunmetal",.001f,new Vector3(0,0,-25));
            Box(clock,"Hour hand",new Vector3(.014f,0,.027f),new Vector3(.033f,.005f,.003f),"Red",.001f);
            Ring(rig.chronoAssembly,"Chrono stabilizer hoop",.13f,new Vector3(0,.2f,.12f),"Brass",.012f,40,new Vector3(35,0,0));
            Ring(rig.chronoAssembly,"Chrono orbital light",.1f,new Vector3(0,.2f,.12f),"Chrono",.008f,40,new Vector3(-35,45,0));
            rig.muzzle=Root(r,"Muzzle");rig.muzzle.localPosition=new Vector3(0,.04f,.52f);rig.RayColour(false);return rig;
        }
        public static Transform GadgetModel(Transform parent,Gadget gadget,float scale)
        {
            var r=Root(parent,"GadgetModel");r.localScale=Vector3.one*scale;
            switch(gadget)
            {
                case Gadget.FreezeRay:
                case Gadget.TimeGun:
                    UtilityGun(r).RayColour(gadget==Gadget.TimeGun);
                    break;
                case Gadget.PaparazziCamera:
                    Box(r,"Camera magnesium body",Vector3.zero,new Vector3(.21f,.135f,.095f),"Gunmetal",.018f);
                    Box(r,"Camera rubber grip",new Vector3(.08f,-.005f,.025f),new Vector3(.06f,.13f,.07f),"Rubber",.014f);
                    Cylinder(r,"Camera lens barrel",new Vector3(-.025f,0,.085f),.047f,.095f,"Gunmetal",new Vector3(90,0,0));
                    for(int i=0;i<3;i++)Cylinder(r,"Focus ring",new Vector3(-.025f,0,.062f+i*.025f),.051f,.009f,"Rubber",new Vector3(90,0,0));
                    Cylinder(r,"Lens glass",new Vector3(-.025f,0,.135f),.038f,.006f,"Teal",new Vector3(90,0,0));
                    Box(r,"Hotshoe flash",new Vector3(-.035f,.105f,.005f),new Vector3(.115f,.065f,.055f),"Rubber");
                    Box(r,"Flash diffuser",new Vector3(-.035f,.105f,.036f),new Vector3(.098f,.047f,.008f),"Ivory",.004f);
                    Cylinder(r,"Red shutter button",new Vector3(.07f,.074f,.0f),.012f,.009f,"Red");
                    Box(r,"Rear camera display",new Vector3(-.01f,0,-.052f),new Vector3(.13f,.08f,.006f),"Teal",.004f);
                    break;
                case Gadget.AirHorn:
                    Lathe(r,"Horn pressure canister",new[]{new Vector2(0,-.105f),new Vector2(.038f,-.105f),new Vector2(.043f,-.09f),new Vector2(.043f,.08f),new Vector2(.035f,.1f),new Vector2(0,.1f)},"Red");
                    Cylinder(r,"Horn cap",new Vector3(0,.109f,0),.04f,.025f,"Gunmetal");
                    Cylinder(r,"Horn valve",new Vector3(0,.145f,0),.018f,.055f,"Brass");
                    Lathe(r,"Flared acoustic trumpet",new[]{new Vector2(.014f,-.055f),new Vector2(.017f,-.04f),new Vector2(.025f,.015f),new Vector2(.057f,.07f),new Vector2(.06f,.075f),new Vector2(.052f,.075f),new Vector2(.014f,-.035f)},"Ivory",new Vector3(0,.18f,.02f),new Vector3(90,0,0));
                    Ring(r,"Horn red bell edge",.058f,new Vector3(0,.18f,.097f),"Red",.008f);
                    Box(r,"Horn safety label",new Vector3(0,-.01f,.044f),new Vector3(.056f,.085f,.005f),"Ivory",.003f);
                    for(int i=0;i<3;i++)Box(r,"Warning label stripe",new Vector3(0,-.035f+i*.023f,.048f),new Vector3(.045f,.005f,.002f),"Gunmetal",.001f);
                    break;
                case Gadget.Subpoena:
                    Box(r,"Legal folder",Vector3.zero,new Vector3(.23f,.015f,.31f),"Teal");
                    for(int i=0;i<3;i++)Box(r,"Legal page",new Vector3(i*.002f,.012f+i*.003f,-.006f+i*.002f),new Vector3(.21f,.002f,.285f),"Ivory",.002f);
                    Cylinder(r,"Embossed red seal",new Vector3(.055f,.023f,-.09f),.025f,.004f,"Red");
                    for(int i=0;i<8;i++)Box(r,"Printed legal line",new Vector3(-.006f,.024f,.09f-i*.017f),new Vector3(i==0?.13f:.16f,.001f,i==0?.009f:.003f),"Gunmetal",.001f);
                    Box(r,"Folder tab",new Vector3(-.06f,0,.16f),new Vector3(.07f,.015f,.028f),"Teal",.003f);
                    break;
            }
            return r;
        }
    }
}
