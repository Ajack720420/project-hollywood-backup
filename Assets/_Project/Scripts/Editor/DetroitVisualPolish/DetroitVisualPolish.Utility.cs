#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

namespace ProjectHollywood.Editor.NeighborhoodArt
{
    public static partial class DetroitVisualPolish
    {
        static Vector3 V(float x,float y,float z)=>new Vector3(x,y,z);
        static Vector2 R(float radius,float height)=>new Vector2(radius,height);
        static void Bolts(Model m,Vector3 c,Vector3 right,Vector3 up,float w,float h,Quaternion? q=null)
        {
            foreach(int x in new[]{-1,1}) foreach(int y in new[]{-1,1})
                m.P(Steel).Ellipsoid(c+right*(x*w/2)+up*(y*h/2),V(.009f,.009f,.006f),3,6,q);
        }

        static void Condenser(Model m)
        {
            var shell=Mat("Condenser faded sage enamel",new Color(.48f,.53f,.48f),.3f,.28f);
            var concrete=Mat("Utility concrete pad",new Color(.57f,.55f,.49f),.13f,0,
                "Assets/_Project/EnvironmentTextures20261019/Materials/ImgGenFlint_AgedConcrete_Concrete_Aged_V0_KitUV.mat");
            m.Box(concrete,V(0,.045f,0),V(.9f,.09f,1.1f),.02f);
            foreach(float x in new[]{-.29f,.29f}) foreach(float z in new[]{-.35f,.35f}) m.Box(Dark,V(x,.12f,z),V(.13f,.08f,.16f),.012f);
            m.Box(shell,V(0,.72f,0),V(.84f,1.08f,.99f),.038f);
            m.Box(Iron,V(0,1.275f,0),V(.86f,.065f,1.01f),.025f);
            // Deep side coils behind individually shaped protective fins.
            foreach(int side in new[]{-1,1})
            {
                m.Box(Dark,V(side*.425f,.72f,0),V(.012f,.83f,.77f),.002f);
                for(int i=0;i<22;i++) m.Box(shell,V(side*.439f,.33f+i*.036f,0),V(.027f,.014f,.79f),.003f);
                foreach(float z in new[]{-.42f,.42f}) m.Box(shell,V(side*.437f,.72f,z),V(.027f,.91f,.035f),.005f);
                m.Box(Dark,V(0,.72f,side*.502f),V(.64f,.83f,.012f),.002f);
                for(int i=0;i<22;i++) m.Box(shell,V(0,.33f+i*.036f,side*.516f),V(.66f,.014f,.025f),.003f);
            }
            m.P(Dark).Lathe(V(0,1.31f,0),new[]{R(0,0),R(.34f,0),R(.34f,.012f),R(0,.012f)},32);
            for(int i=0;i<5;i++)
            {
                float a=i*Mathf.PI*2/5;
                Vector3 P(float radius,float offset)=>V(Mathf.Cos(a+offset)*radius,1.326f,Mathf.Sin(a+offset)*radius);
                m.P(Steel).Quad(P(.11f,.46f),P(.31f,.27f),P(.27f,-.16f),P(.055f,-.05f));
            }
            for(int i=0;i<7;i++) m.P(Iron).Ring(V(0,1.344f,0),Vector3.up,.07f+i*.043f,.005f,32,5);
            for(int i=0;i<8;i++)
            {
                float a=i*Mathf.PI/4; m.Rod(Iron,V(0,1.348f,0),V(Mathf.Cos(a)*.34f,1.348f,Mathf.Sin(a)*.34f),.006f,6);
            }
            m.P(Steel).Lathe(V(0,1.33f,0),new[]{R(0,0),R(.048f,0),R(.048f,.019f),R(0,.019f)},16);
            // Service panel with folded hem, screw heads and a small rating plate.
            m.Box(shell,V(.23f,.72f,.535f),V(.28f,.76f,.028f),.012f);
            m.Box(Cream,V(.23f,.91f,.552f),V(.17f,.1f,.003f),.001f);
            Label(m,"R410A",V(.23f,.915f,.555f),.135f,Dark);
            Bolts(m,V(.23f,.72f,.555f),Vector3.right,Vector3.up,.21f,.66f);
            m.P(Dark).Tube(new[]{V(.28f,.26f,-.48f),V(.28f,.19f,-.54f),V(.23f,.15f,-.54f)},new[]{.019f,.019f,.019f},8);
            m.P(Steel).Tube(new[]{V(.12f,.30f,-.48f),V(.12f,.20f,-.54f),V(.07f,.15f,-.54f)},new[]{.009f,.009f,.009f},8);
        }

        static void ElectricMeter(Model m)
        {
            var enamel=Mat("Utility oyster enamel",new Color(.57f,.60f,.58f),.35f,.25f);
            var face=Mat("Meter pale dial",new Color(.82f,.85f,.78f),.48f,.12f);
            m.Box(enamel,V(0,.79f,0),V(.28f,.38f,.12f),.018f);
            m.Box(Iron,V(0,.79f,.066f),V(.245f,.34f,.014f),.008f);
            m.Box(enamel,V(0,.79f,.076f),V(.235f,.33f,.018f),.008f);
            var q=Quaternion.Euler(90,0,0);
            m.P(Steel).Lathe(V(0,.82f,.087f),new[]{R(0,0),R(.112f,0),R(.12f,.012f),R(.116f,.027f),R(.103f,.031f),R(0,.031f)},28,q);
            m.P(face).Lathe(V(0,.82f,.12f),new[]{R(0,0),R(.101f,0),R(.101f,.012f),R(0,.012f)},28,q);
            m.P(Iron).Ring(V(0,.82f,.135f),Vector3.forward,.099f,.005f,28,5);
            m.Box(Dark,V(0,.845f,.137f),V(.142f,.033f,.003f),.002f);
            Label(m,"04861",V(0,.845f,.14f),.116f,Cream);
            for(int i=0;i<4;i++)
            {
                float x=-.058f+i*.039f;
                m.P(Iron).Ring(V(x,.789f,.137f),Vector3.forward,.014f,.0016f,12,4);
                m.Rod(Iron,V(x,.789f,.139f),V(x+.007f,.796f,.139f),.0012f,5);
            }
            Label(m,"DTE",V(0,.905f,.139f),.044f,Iron);
            m.Rod(Steel,V(0,0,0),V(0,.60f,0),.023f,12);
            m.Rod(Steel,V(0,.98f,0),V(0,1.16f,0),.025f,12);
            foreach(float y in new[]{.18f,.52f,1.10f})
            {m.P(Iron).Ring(V(0,y,0),Vector3.up,.027f,.004f,12,5);m.Box(enamel,V(0,y,-.02f),V(.075f,.028f,.023f),.005f);}
            Bolts(m,V(0,.79f,.09f),Vector3.right,Vector3.up,.204f,.277f);
            m.P(Steel).Ring(V(.09f,.63f,.1f),Vector3.forward,.011f,.002f,10,4);
        }

        static void GasMeter(Model m)
        {
            var grey=Mat("Gas meter weathered aluminium",new Color(.49f,.51f,.49f),.31f,.56f);
            var brass=Mat("Valve aged brass",new Color(.54f,.43f,.21f),.32f,.7f);
            m.Box(grey,V(0,.42f,0),V(.37f,.34f,.25f),.05f);
            m.Box(grey,V(0,.42f,.135f),V(.31f,.26f,.035f),.02f);
            m.Box(Cream,V(0,.47f,.156f),V(.22f,.1f,.006f),.003f);
            m.Box(Dark,V(0,.48f,.161f),V(.184f,.04f,.003f),.001f);
            Label(m,"03682",V(0,.48f,.164f),.155f,Cream);
            Label(m,"GAS",V(0,.405f,.156f),.085f,Iron);
            foreach(int side in new[]{-1,1})
            {
                float x=side*.23f;
                m.P(grey).Tube(new[]{V(x,0,-.03f),V(x,.66f,-.03f),V(x*.92f,.72f,-.03f),V(side*.14f,.72f,-.03f),V(side*.14f,.59f,-.03f)},new[]{.022f,.022f,.022f,.022f,.022f},10);
                foreach(float y in new[]{.12f,.63f,.76f})
                    m.P(Steel).Lathe(V(x,y,-.03f),new[]{R(.022f,0),R(.038f,0),R(.038f,.035f),R(.022f,.035f)},8);
            }
            m.P(grey).Lathe(V(-.23f,.78f,-.03f),new[]{R(0,0),R(.067f,0),R(.067f,.03f),R(.05f,.07f),R(0,.07f)},16);
            m.P(brass).Lathe(V(.23f,.24f,-.03f),new[]{R(.022f,0),R(.034f,0),R(.034f,.09f),R(.022f,.09f)},8);
            m.Box(brass,V(.23f,.30f,.015f),V(.11f,.022f,.022f),.004f);
            Bolts(m,V(0,.42f,.158f),Vector3.right,Vector3.up,.255f,.19f);
        }

        static void Cart(Model m,bool recycling)
        {
            var plastic=Mat(recycling?"Recycling blue HDPE":"Refuse forest green HDPE",recycling?new Color(.09f,.24f,.39f):new Color(.14f,.24f,.19f),.28f);
            var highlight=Mat(recycling?"Recycling blue edges":"Refuse green edges",recycling?new Color(.14f,.32f,.48f):new Color(.21f,.32f,.25f),.27f);
            // Tapered shell and rolled lip; handles, moulded ribs and wheels break up the box silhouette.
            var body=m.P(plastic);
            var low=new[]{V(-.25f,.13f,-.23f),V(.25f,.13f,-.23f),V(.25f,.13f,.23f),V(-.25f,.13f,.23f)};
            var high=new[]{V(-.34f,.97f,-.31f),V(.34f,.97f,-.31f),V(.34f,.97f,.31f),V(-.34f,.97f,.31f)};
            for(int i=0;i<4;i++) {int j=(i+1)%4;body.Quad(low[i],high[i],high[j],low[j]);}
            m.Box(Dark,V(0,.96f,0),V(.63f,.015f,.57f),.015f);
            m.Box(highlight,V(0,.995f,0),V(.73f,.065f,.69f),.026f);
            m.Box(plastic,V(0,1.032f,-.02f),V(.68f,.035f,.61f),.016f);
            for(int side=-1;side<=1;side+=2)
            {
                m.Rod(plastic,V(side*.265f,.19f,.253f),V(side*.31f,.9f,.316f),.016f,8);
                m.Rod(plastic,V(side*.278f,.20f,-.247f),V(side*.33f,.91f,-.313f),.016f,8);
                m.Box(highlight,V(side*.19f,.91f,-.354f),V(.065f,.08f,.09f),.012f);
                m.Rod(plastic,V(side*.19f,.94f,-.39f),V(-side*.19f,.94f,-.39f),.018f,10);
                m.P(Dark).Lathe(V(side*.29f,.13f,-.225f),new[]{R(.032f,0),R(.105f,0),R(.127f,.012f),R(.13f,.055f),R(.117f,.085f),R(.035f,.085f)},20,Quaternion.Euler(0,0,-side*90));
                m.P(Steel).Lathe(V(side*.376f,.13f,-.225f),new[]{R(0,0),R(.034f,0),R(.034f,.006f),R(0,.006f)},12,Quaternion.Euler(0,0,-side*90));
                m.Box(plastic,V(side*.20f,.95f,.36f),V(.09f,.022f,.045f),.006f);
            }
            m.Rod(Iron,V(-.32f,.13f,-.225f),V(.32f,.13f,-.225f),.013f,8);
            Label(m,"DETROIT",V(0,.74f,.298f),.36f,Cream);
            Label(m,recycling?"RECYCLE":"CURBSIDE",V(0,.64f,.292f),.30f,Cream);
            m.Box(Iron,V(0,.41f,.279f),V(.14f,.05f,.003f),.002f);
            Label(m,"96 GAL",V(0,.41f,.282f),.105f,Cream);
            // Shallow moulded horizontal reinforcement, not extra solid volume around the collider.
            for(int i=0;i<3;i++) m.Box(highlight,V(0,.24f+i*.07f,.257f+i*.006f),V(.42f,.012f,.009f),.003f);
        }

        static void Grill(Model m)
        {
            var enamel=Mat("Grill aged oxblood enamel",new Color(.22f,.065f,.045f),.48f,.52f);
            m.P(enamel).Lathe(V(0,.55f,0),new[]{R(0,0),R(.12f,0),R(.24f,.09f),R(.29f,.20f),R(.29f,.245f),R(.27f,.255f),R(.24f,.22f),R(.18f,.13f),R(0,.09f)},28);
            m.P(Iron).Ring(V(0,.797f,0),Vector3.up,.29f,.013f,28,6);
            m.P(enamel).Lathe(V(0,.80f,0),new[]{R(.28f,0),R(.27f,.08f),R(.22f,.17f),R(.13f,.23f),R(0,.25f)},28);
            for(int i=0;i<3;i++)
            {
                float a=i*Mathf.PI*2/3; var bottom=V(Mathf.Cos(a)*.23f,.06f,Mathf.Sin(a)*.23f);
                m.Rod(Steel,bottom,V(Mathf.Cos(a)*.16f,.62f,Mathf.Sin(a)*.16f),.017f,10);
                m.P(Dark).Ellipsoid(bottom,V(.04f,.025f,.04f),4,10);
            }
            m.P(Steel).Ring(V(0,.23f,0),Vector3.up,.19f,.01f,20,6);
            m.Rod(Dark,V(-.09f,1.055f,0),V(-.09f,1.10f,0),.014f,8);
            m.Rod(Dark,V(.09f,1.055f,0),V(.09f,1.10f,0),.014f,8);
            m.Rod(Dark,V(-.09f,1.10f,0),V(.09f,1.10f,0),.018f,10);
            m.P(Steel).Lathe(V(.12f,1.01f,0),new[]{R(0,0),R(.055f,0),R(.055f,.006f),R(0,.006f)},16);
            for(int i=0;i<3;i++) m.P(Dark).Ellipsoid(V(.095f+i*.024f,1.018f,0),V(.006f,.002f,.012f),3,8);
            m.P(Steel).Lathe(V(0,.38f,0),new[]{R(0,0),R(.11f,0),R(.13f,.02f),R(.13f,.05f),R(0,.05f)},18);
        }

        static readonly Dictionary<char,string[]> Letters=new Dictionary<char,string[]> {
            ['A']=new[]{"01110","10001","10001","11111","10001","10001","10001"},
            ['B']=new[]{"11110","10001","10001","11110","10001","10001","11110"},
            ['C']=new[]{"01111","10000","10000","10000","10000","10000","01111"},
            ['D']=new[]{"11110","10001","10001","10001","10001","10001","11110"},
            ['E']=new[]{"11111","10000","10000","11110","10000","10000","11111"},
            ['F']=new[]{"11111","10000","10000","11110","10000","10000","10000"},
            ['G']=new[]{"01111","10000","10000","10111","10001","10001","01111"},
            ['H']=new[]{"10001","10001","10001","11111","10001","10001","10001"},
            ['I']=new[]{"11111","00100","00100","00100","00100","00100","11111"},
            ['J']=new[]{"00111","00010","00010","00010","10010","10010","01100"},
            ['K']=new[]{"10001","10010","10100","11000","10100","10010","10001"},
            ['L']=new[]{"10000","10000","10000","10000","10000","10000","11111"},
            ['M']=new[]{"10001","11011","10101","10101","10001","10001","10001"},
            ['N']=new[]{"10001","11001","11001","10101","10011","10011","10001"},
            ['O']=new[]{"01110","10001","10001","10001","10001","10001","01110"},
            ['P']=new[]{"11110","10001","10001","11110","10000","10000","10000"},
            ['Q']=new[]{"01110","10001","10001","10001","10101","10010","01101"},
            ['R']=new[]{"11110","10001","10001","11110","10100","10010","10001"},
            ['S']=new[]{"01111","10000","10000","01110","00001","00001","11110"},
            ['T']=new[]{"11111","00100","00100","00100","00100","00100","00100"},
            ['U']=new[]{"10001","10001","10001","10001","10001","10001","01110"},
            ['V']=new[]{"10001","10001","10001","10001","01010","01010","00100"},
            ['W']=new[]{"10001","10001","10001","10101","10101","10101","01010"},
            ['X']=new[]{"10001","10001","01010","00100","01010","10001","10001"},
            ['Y']=new[]{"10001","10001","01010","00100","00100","00100","00100"},
            ['Z']=new[]{"11111","00001","00010","00100","01000","10000","11111"},
            ['0']=new[]{"01110","10001","10011","10101","11001","10001","01110"},
            ['1']=new[]{"00100","01100","00100","00100","00100","00100","01110"},
            ['2']=new[]{"01110","10001","00001","00010","00100","01000","11111"},
            ['3']=new[]{"11110","00001","00001","01110","00001","00001","11110"},
            ['4']=new[]{"00010","00110","01010","10010","11111","00010","00010"},
            ['5']=new[]{"11111","10000","10000","11110","00001","00001","11110"},
            ['6']=new[]{"01110","10000","10000","11110","10001","10001","01110"},
            ['7']=new[]{"11111","00001","00010","00100","01000","01000","01000"},
            ['8']=new[]{"01110","10001","10001","01110","10001","10001","01110"},
            ['9']=new[]{"01110","10001","10001","01111","00001","00001","01110"},
        };

        static void Label(Model m,string text,Vector3 centre,float width,Material ink)
        {
            float px=width/(text.Length*6-1); float right=centre.x+width*.5f,top=centre.y+3.5f*px;
            for(int i=0;i<text.Length;i++) if(Letters.TryGetValue(text[i],out var glyph))
                for(int row=0;row<7;row++) for(int col=0;col<5;col++) if(glyph[row][col]=='1')
                {
                    float x=right-(i*6+col+1)*px,y=top-(row+1)*px;
                    m.P(ink).Quad(V(x,y,centre.z),V(x+px,y,centre.z),V(x+px,y+px,centre.z),V(x,y+px,centre.z));
                }
        }
    }
}
#endif
