#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

namespace ProjectHollywood.Editor.NeighborhoodArt
{
    public static partial class DetroitVisualPolish
    {
        static void Timber(Model m,Vector3 a,Vector3 b,Vector2 cross,Material mat=null)
            =>m.Box(mat??Wood,(a+b)*.5f,V(cross.x,cross.y,(b-a).magnitude),.009f,Quaternion.LookRotation(b-a));

        static void Picnic(Model m)
        {
            for(int i=0;i<5;i++) m.Box(i%3==0?WoodLight:Wood,V(0,.735f,-.30f+i*.15f),V(1.8f,.065f,.14f),.009f);
            foreach(int side in new[]{-1,1})
            {
                for(int i=0;i<2;i++) m.Box(Wood,V(0,.435f,side*(.68f+i*.145f)),V(1.8f,.055f,.135f),.009f);
                foreach(float x in new[]{-.60f,.60f})
                {
                    Timber(m,V(x,.045f,side*.77f),V(x,.70f,side*.22f),new Vector2(.09f,.085f));
                    m.Box(Wood,V(x,.39f,0),V(.10f,.085f,1.65f),.009f);
                    m.Box(Iron,V(x,.095f,side*.72f),V(.105f,.08f,.13f),.008f);
                }
            }
            foreach(float x in new[]{-.60f,.60f}) m.Box(WoodLight,V(x,.68f,0),V(.105f,.065f,.8f),.009f);
            m.Box(Wood,V(0,.28f,0),V(1.25f,.095f,.085f),.009f);
            Timber(m,V(-.55f,.65f,0),V(0,.29f,0),new Vector2(.045f,.065f));
            Timber(m,V(.55f,.65f,0),V(0,.29f,0),new Vector2(.045f,.065f));
            foreach(float x in new[]{-.60f,.60f})
            {
                for(int i=0;i<5;i++) m.P(Steel).Ellipsoid(V(x,.770f,-.30f+i*.15f),V(.009f,.002f,.009f),3,8);
                foreach(int side in new[]{-1,1}) foreach(float z in new[]{.68f,.825f})
                    m.P(Steel).Ellipsoid(V(x,.464f,side*z),V(.009f,.002f,.009f),3,8);
                foreach(int side in new[]{-1,1}) m.P(Steel).Ellipsoid(V(x,.40f,side*.84f),V(.012f,.012f,.005f),3,8);
            }
            // Sparse worn grain and checks, sized as timber detail rather than deep black stripes.
            var grain=Mat("Cedar weathered checks",new Color(.26f,.24f,.20f),.14f);
            for(int i=0;i<9;i++)
            {
                float z=-.30f+(i%5)*.15f+((i%3)-1)*.022f;
                float x=-.68f+(i%4)*.36f;
                m.P(grain).Triangle(V(x,.769f,z),V(x+.14f,.769f,z+.0018f),V(x+.04f,.769f,z+.003f));
            }
        }

        static void HoseReel(Model m)
        {
            var green=Mat("Hose reel green enamel",new Color(.13f,.27f,.18f),.32f,.42f);
            var hose=Mat("Garden hose sage rubber",new Color(.23f,.35f,.22f),.19f);
            var brass=Mat("Hose brass fittings",new Color(.60f,.47f,.22f),.44f,.8f);
            foreach(int side in new[]{-1,1})
            {
                m.P(green).Tube(new[]{V(side*.21f,.025f,.14f),V(side*.21f,.025f,-.14f),V(side*.21f,.11f,-.18f),V(side*.21f,.51f,-.18f),V(side*.21f,.57f,-.12f)},new[]{.018f,.018f,.018f,.018f,.018f},10);
                m.Box(Dark,V(side*.21f,.021f,.10f),V(.07f,.04f,.11f),.009f);
            }
            m.Rod(green,V(-.21f,.57f,-.12f),V(.21f,.57f,-.12f),.022f,10);
            m.Rod(Steel,V(0,.31f,-.16f),V(0,.31f,.16f),.023f,12);
            foreach(float z in new[]{-.12f,.12f})
            {
                m.P(green).Ring(V(0,.31f,z),Vector3.forward,.22f,.015f,24,6);
                m.P(green).Ring(V(0,.31f,z),Vector3.forward,.075f,.011f,16,6);
                for(int i=0;i<6;i++)
                {float a=i*Mathf.PI/3;m.Rod(green,V(0,.31f,z),V(Mathf.Cos(a)*.215f,.31f+Mathf.Sin(a)*.215f,z),.008f,6);}
            }
            var coil=new List<Vector3>(); var radius=new List<float>();
            for(int i=0;i<=240;i++)
            {
                float f=i/240f; float a=f*Mathf.PI*2*8;
                coil.Add(V(Mathf.Cos(a)*.173f,.31f+Mathf.Sin(a)*.173f,-.09f+f*.18f)); radius.Add(.012f);
            }
            m.P(hose).Tube(coil,radius,7);
            m.P(hose).Tube(new[]{V(.17f,.31f,.10f),V(.21f,.24f,.14f),V(.23f,.09f,.15f),V(.19f,.055f,.15f),V(.12f,.065f,.15f)},new[]{.012f,.012f,.012f,.012f,.012f},8);
            m.Rod(brass,V(.12f,.065f,.15f),V(.07f,.085f,.15f),.017f,10);
            m.Rod(Steel,V(0,.31f,.16f),V(.085f,.38f,.16f),.012f,8);
            m.Rod(Dark,V(.085f,.38f,.16f),V(.085f,.38f,.21f),.019f,10);
        }

        static void Slide(Model m)
        {
            var blue=Mat("Play equipment faded blue HDPE",new Color(.10f,.29f,.43f),.29f);
            var red=Mat("Play equipment faded coral",new Color(.60f,.18f,.10f),.28f);
            var yellow=Mat("Play slide warm yellow HDPE",new Color(.83f,.59f,.18f),.34f);
            var slide=new[]{V(0,1.00f,.38f),V(0,1.00f,.24f),V(0,.88f,.05f),V(0,.61f,-.22f),V(0,.34f,-.48f),V(0,.15f,-.70f),V(0,.12f,-.87f)};
            var xs=new[]{-.27f,-.225f,0,.225f,.27f}; var lift=new[]{.065f,.012f,0,.012f,.065f};
            for(int i=0;i<slide.Length-1;i++) for(int j=0;j<xs.Length-1;j++)
            {
                Vector3 P(int row,int col)=>slide[row]+V(xs[col],lift[col],0);
                m.P(yellow).Quad(P(i,j),P(i,j+1),P(i+1,j+1),P(i+1,j));
                m.P(yellow).Quad(P(i,j)-Vector3.up*.024f,P(i+1,j)-Vector3.up*.024f,P(i+1,j+1)-Vector3.up*.024f,P(i,j+1)-Vector3.up*.024f);
            }
            foreach(int side in new[]{-1,1})
            {
                var rail=new List<Vector3>(); var thickness=new List<float>();
                foreach(var p in slide) {rail.Add(p+V(side*.27f,.08f,0)); thickness.Add(.033f);}
                m.P(red).Tube(rail,thickness,10);
                m.P(blue).Tube(new[]{V(side*.28f,.04f,.73f),V(side*.28f,.75f,.48f),V(side*.28f,1.12f,.38f),V(side*.28f,1.17f,.29f),V(side*.28f,1.10f,.13f)},new[]{.045f,.045f,.045f,.045f,.045f},12);
                m.Rod(blue,V(side*.28f,.06f,-.11f),V(side*.28f,.99f,.26f),.042f,12);
                m.Box(blue,V(side*.28f,.04f,.70f),V(.15f,.08f,.20f),.025f);
                m.Box(blue,V(side*.28f,.04f,-.12f),V(.15f,.08f,.20f),.025f);
                for(int i=0;i<4;i++)
                    m.P(Steel).Ellipsoid(V(side*.325f,.2f+i*.235f,.66f-i*.085f),V(.006f,.014f,.014f),3,8);
            }
            for(int i=0;i<4;i++)
            {
                float y=.2f+i*.235f,z=.66f-i*.085f;
                m.Box(blue,V(0,y,z),V(.56f,.065f,.20f),.018f);
                for(int ridge=0;ridge<4;ridge++) m.Box(red,V(0,y+.034f,z-.06f+ridge*.04f),V(.42f,.009f,.014f),.004f);
            }
            m.Box(yellow,V(0,1.0f,.35f),V(.50f,.065f,.26f),.015f);
            m.Box(yellow,V(0,.105f,-.85f),V(.54f,.06f,.14f),.022f);
            m.Rod(blue,V(-.28f,.12f,-.05f),V(.28f,.12f,-.05f),.028f,10);
        }

        static Material LeafA => Mat("Garden leaves sage",new Color(.19f,.32f,.10f),.2f);
        static Material LeafB => Mat("Garden leaves olive",new Color(.30f,.40f,.14f),.18f);

        // A folded leaf has an actual midrib and two lit faces; it remains opaque without noisy crossed alpha cards.
        static void Leaf(Model m,Vector3 start,Vector3 end,float width,Material mat)
        {
            var axis=(end-start).normalized; var side=Vector3.Cross(axis,Vector3.up);
            if(side.sqrMagnitude<.01f) side=Vector3.right; side.Normalize();
            var mid=Vector3.Lerp(start,end,.47f)+Vector3.up*.012f;
            var left=mid-side*width;var right=mid+side*width;var ridge=mid+Vector3.up*.012f;
            m.P(mat).Triangle(start,left,ridge,true);m.P(mat).Triangle(left,end,ridge,true);
            m.P(mat).Triangle(start,ridge,right,true);m.P(mat).Triangle(right,ridge,end,true);
        }

        static void Herb(Model m,Vector3 baseAt,float height,int seed)
        {
            var top=baseAt+V(.012f,height,0);m.Rod(LeafA,baseAt,top,.004f,6);
            for(int i=0;i<7;i++)
            {
                float a=i*2.4f+seed; float y=height*(.16f+i*.105f);var start=baseAt+V(0,y,0);
                float length=.10f*(1-i*.07f);
                Leaf(m,start,start+V(Mathf.Cos(a)*length,.045f,Mathf.Sin(a)*length),.035f*(1-i*.06f),i%2==0?LeafA:LeafB);
            }
        }

        static void RaisedBed(Model m)
        {
            for(int layer=0;layer<3;layer++)
            {
                float y=.055f+layer*.10f;
                foreach(int side in new[]{-1,1})
                {
                    m.Box(layer%2==0?Wood:WoodLight,V(0,y,side*.55f),V(2.4f,.095f,.095f),.009f);
                    m.Box(Wood,V(side*1.15f,y,0),V(.095f,.095f,1.02f),.009f);
                }
            }
            m.Box(Soil,V(0,.225f,0),V(2.20f,.10f,.99f),.006f);
            foreach(int x in new[]{-1,1}) foreach(int z in new[]{-1,1})
            {
                m.Box(Iron,V(x*1.205f,.16f,z*.49f),V(.018f,.30f,.11f),.004f);
                m.Box(Iron,V(x*1.10f,.16f,z*.604f),V(.18f,.30f,.018f),.004f);
                for(int bolt=0;bolt<3;bolt++) m.P(Steel).Ellipsoid(V(x*1.11f,.06f+bolt*.1f,z*.617f),V(.009f,.009f,.004f),3,8);
            }
            for(int row=0;row<2;row++) for(int col=0;col<6;col++)
            {
                var p=V(-.91f+col*.36f,.28f,-.24f+row*.48f);
                Herb(m,p,.24f+(col%3)*.04f,row*5+col);
                if(col%3==1)
                {
                    var terracotta=Mat("Ripe garden tomatoes",new Color(.61f,.13f,.045f),.29f);
                    m.P(terracotta).Ellipsoid(p+V(.065f,.15f,.01f),V(.031f,.028f,.031f),5,10);
                    m.P(terracotta).Ellipsoid(p+V(-.04f,.22f,-.02f),V(.027f,.025f,.027f),5,10);
                }
            }
            for(int i=0;i<2;i++)
            {
                m.Box(WoodLight,V(-.92f+i*1.48f,.39f,.39f),V(.018f,.24f,.02f),.003f);
                m.Box(Cream,V(-.92f+i*1.48f,.49f,.405f),V(.13f,.055f,.012f),.003f);
                Label(m,i==0?"HERBS":"KALE",V(-.92f+i*1.48f,.49f,.413f),.106f,Iron);
            }
        }

        static void Planter(Model m,bool flowers)
        {
            var pot=Mat(flowers?"Aged terracotta planter":"Weathered ivory ceramic",flowers?new Color(.50f,.27f,.15f):new Color(.70f,.71f,.62f),flowers?.22f:.34f);
            m.P(pot).Lathe(Vector3.zero,new[]{R(0,0),R(.14f,0),R(.15f,.025f),R(.19f,.28f),R(.22f,.29f),R(.222f,.335f),R(.20f,.35f),R(.18f,.35f),R(.18f,.315f),R(.165f,.30f),R(.13f,.06f),R(0,.06f)},28);
            m.P(Soil).Lathe(V(0,.315f,0),new[]{R(0,0),R(.171f,0),R(.171f,.006f),R(0,.006f)},24);
            m.P(pot).Ring(V(0,.06f,0),Vector3.up,.15f,.008f,28,5);
            if(flowers)
            {
                var flower=Mat("Faded marigold petals",new Color(.78f,.47f,.16f),.16f);
                var centre=Mat("Flower umber centres",new Color(.27f,.16f,.07f),.12f);
                for(int i=0;i<9;i++)
                {
                    float a=i*2.4f,r=.05f+(i%3)*.04f;
                    var start=V(Mathf.Cos(a)*r*.5f,.32f,Mathf.Sin(a)*r*.5f);
                    var end=V(Mathf.Cos(a)*r,.48f+(i%3)*.06f,Mathf.Sin(a)*r);
                    m.Rod(LeafA,start,end,.0035f,6);
                    Leaf(m,Vector3.Lerp(start,end,.5f),Vector3.Lerp(start,end,.5f)+V(Mathf.Cos(a+.6f)*.10f,.045f,Mathf.Sin(a+.6f)*.10f),.023f,LeafB);
                    for(int petal=0;petal<8;petal++)
                    {
                        float p=petal*Mathf.PI/4;
                        m.P(flower).Ellipsoid(end+V(Mathf.Cos(p)*.027f,0,Mathf.Sin(p)*.027f),V(.029f,.009f,.016f),3,8,Quaternion.Euler(0,-p*Mathf.Rad2Deg,0));
                    }
                    m.P(centre).Ellipsoid(end+Vector3.up*.008f,V(.017f,.008f,.017f),3,10);
                }
            }
            else
            {
                for(int i=0;i<11;i++)
                {
                    float a=i*2.4f;var dir=V(Mathf.Cos(a),0,Mathf.Sin(a));
                    var start=V(0,.33f,0);var mid=start+dir*.13f+Vector3.up*(.22f+(i%3)*.025f);
                    var end=start+dir*(.27f+(i%2)*.04f)+Vector3.up*.21f;
                    m.P(LeafA).Tube(new[]{start,mid,end},new[]{.004f,.003f,.001f},6);
                    var across=Vector3.Cross(Vector3.up,dir);
                    for(int j=1;j<7;j++)
                    {
                        float f=j/7f;var stem=(1-f)*(1-f)*start+2*(1-f)*f*mid+f*f*end;
                        foreach(int side in new[]{-1,1})
                            Leaf(m,stem,stem+across*side*(.065f*(1-f)+.02f)+dir*.035f-Vector3.up*.012f,.011f,j%2==0?LeafA:LeafB);
                    }
                }
            }
        }

        static void PorchSwing(Model m)
        {
            var wood=Mat("Swing faded painted cedar",new Color(.64f,.69f,.63f),.21f,0,
                "Assets/DetroitHouseBuilder/Generated/Materials/Wood_PaintedWhite_V0.mat");
            for(int i=0;i<6;i++) m.Box(wood,V(0,.12f,-.22f+i*.082f),V(1.34f,.042f,.073f),.009f);
            foreach(float x in new[]{-.52f,.52f})
            {
                m.Box(Iron,V(x,.085f,0),V(.038f,.043f,.57f),.008f);
                m.P(Iron).Tube(new[]{V(x,.13f,.23f),V(x,.35f,.26f),V(x,.39f,.18f),V(x,.39f,-.22f),V(x,.34f,-.27f),V(x,.16f,-.24f)},new[]{.015f,.015f,.015f,.015f,.015f,.015f},10);
                m.P(Steel).Ring(V(x,.39f,-.22f),Vector3.right,.028f,.005f,12,5);
            }
            for(int i=0;i<10;i++) m.Box(wood,V(-.59f+i*.131f,.36f,.24f),V(.105f,.45f,.035f),.009f,Quaternion.Euler(10,0,0));
            m.Box(wood,V(0,.59f,.28f),V(1.36f,.07f,.055f),.018f);
            m.Box(wood,V(0,.19f,.20f),V(1.30f,.055f,.045f),.009f);
            foreach(float x in new[]{-.52f,.52f}) for(int i=0;i<6;i++)
                m.P(Steel).Ellipsoid(V(x,.143f,-.22f+i*.082f),V(.005f,.002f,.005f),3,6);
        }

        static void Awning(Model m)
        {
            var paint=Mat("Awning faded cream coated metal",new Color(.76f,.75f,.65f),.29f,.36f);
            // Rolled front edge, standing seams and open wall brackets replace the closed triangular wedge.
            var back=V(0,.56f,-.51f); var front=V(0,.13f,.51f);
            m.P(paint).Quad(back+V(-.80f,0,0),front+V(-.80f,0,0),front+V(.80f,0,0),back+V(.80f,0,0));
            m.P(paint).Quad(back+V(.80f,-.016f,0),front+V(.80f,-.016f,0),front+V(-.80f,-.016f,0),back+V(-.80f,-.016f,0));
            for(int i=0;i<=10;i++)
            {
                float x=-.8f+i*.16f;
                m.Rod(paint,back+V(x,.007f,0),front+V(x,.007f,0),.009f,6);
            }
            m.Rod(paint,V(-.8f,.128f,.51f),V(.8f,.128f,.51f),.016f,10);
            m.Box(paint,V(0,.08f,.51f),V(1.60f,.095f,.022f),.009f);
            m.Box(paint,V(0,.57f,-.51f),V(1.60f,.08f,.023f),.009f);
            foreach(float x in new[]{-.69f,.69f})
            {
                m.Box(Iron,V(x,.27f,-.49f),V(.055f,.52f,.035f),.009f);
                m.Rod(Iron,V(x,.015f,-.48f),V(x,.12f,.43f),.018f,10);
                m.Rod(Iron,V(x,.50f,-.48f),V(x,.12f,.43f),.012f,8);
                m.P(Iron).Tube(new[]{V(x,.11f,-.35f),V(x,.14f,-.17f),V(x,.23f,-.06f),V(x,.29f,-.11f),V(x,.26f,-.21f)},new[]{.009f,.009f,.009f,.009f,.009f},8);
                foreach(float y in new[]{.08f,.45f}) m.P(Steel).Ellipsoid(V(x,y,-.467f),V(.009f,.009f,.004f),3,8);
            }
        }
    }
}
#endif
