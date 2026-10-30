#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

namespace ProjectHollywood.Editor.NeighborhoodArt
{
    public static partial class DetroitVisualPolish
    {
        static Material WorkshopRed => Mat("Workshop faded oxblood enamel",new Color(.36f,.105f,.073f),.32f,.35f);
        static Material WorkshopTeal => Mat("Workshop worn turquoise enamel",new Color(.14f,.29f,.29f),.30f,.40f);
        static Material Brass => Mat("Workshop brass unions",new Color(.55f,.43f,.21f),.40f,.75f);

        static void Compressor(Model m)
        {
            m.fittingBounds=new Bounds(V(0,.36715f,0),V(.723f,.7343f,.526f));
            var q=Quaternion.Euler(0,0,-90);
            m.P(WorkshopTeal).Lathe(V(-.35f,.25f,0),new[]{R(0,0),R(.09f,.02f),R(.15f,.065f),R(.17f,.13f),R(.17f,.57f),R(.15f,.635f),R(.09f,.68f),R(0,.70f)},28,q);
            foreach(float x in new[]{-.22f,.22f})
            {
                m.P(Steel).Ring(V(x,.25f,0),Vector3.right,.172f,.006f,24,5);
                m.Box(Iron,V(x,.40f,-.015f),V(.065f,.055f,.21f),.007f);
            }
            // Wheels at one end; rubber feet at the other keep the trolley tank grounded.
            foreach(int side in new[]{-1,1})
            {
                m.P(Dark).Lathe(V(-.24f,.08f,side*.20f),new[]{R(.022f,0),R(.065f,0),R(.079f,.01f),R(.08f,.035f),R(.067f,.05f),R(.02f,.05f)},20,Quaternion.Euler(side*90,0,0));
                m.P(Steel).Lathe(V(-.24f,.08f,side*.251f),new[]{R(0,0),R(.022f,0),R(.022f,.004f),R(0,.004f)},12,Quaternion.Euler(side*90,0,0));
                m.Rod(Iron,V(.24f,.04f,side*.12f),V(.24f,.12f,side*.12f),.018f,8);
                m.Box(Dark,V(.24f,.02f,side*.12f),V(.09f,.04f,.08f),.009f);
            }
            m.Rod(Steel,V(-.24f,.08f,-.23f),V(-.24f,.08f,.23f),.012f,8);
            m.P(Iron).Tube(new[]{V(-.26f,.31f,-.19f),V(-.26f,.63f,-.19f),V(-.26f,.71f,-.12f),V(-.26f,.71f,.12f),V(-.26f,.63f,.19f),V(-.26f,.31f,.19f)},new[]{.013f,.013f,.013f,.013f,.013f,.013f},10);
            m.Rod(Dark,V(-.26f,.71f,-.11f),V(-.26f,.71f,.11f),.019f,12);
            m.Box(Iron,V(.01f,.465f,-.02f),V(.48f,.045f,.28f),.012f);
            for(int i=0;i<6;i++) m.Box(Steel,V(-.10f,.50f+i*.026f,-.04f),V(.16f,.011f,.18f),.004f);
            m.Box(Iron,V(-.10f,.65f,-.04f),V(.17f,.04f,.19f),.012f);
            m.P(Iron).Lathe(V(.03f,.55f,-.04f),new[]{R(0,0),R(.075f,0),R(.079f,.035f),R(.079f,.21f),R(.067f,.24f),R(0,.25f)},22,q);
            for(int i=0;i<10;i++)
            {
                float a=i*Mathf.PI/5;
                m.Rod(Steel,V(.06f,.55f+Mathf.Cos(a)*.08f,-.04f+Mathf.Sin(a)*.08f),V(.23f,.55f+Mathf.Cos(a)*.08f,-.04f+Mathf.Sin(a)*.08f),.0035f,5);
            }
            m.P(Steel).Tube(new[]{V(-.11f,.67f,.06f),V(-.10f,.70f,.09f),V(.07f,.70f,.10f),V(.14f,.64f,.08f)},new[]{.009f,.009f,.009f,.009f},8);
            m.Rod(Brass,V(.20f,.38f,.12f),V(.20f,.53f,.12f),.013f,10);
            m.Box(Brass,V(.20f,.54f,.14f),V(.17f,.04f,.055f),.008f);
            m.P(Steel).Lathe(V(.20f,.59f,.17f),new[]{R(0,0),R(.041f,0),R(.045f,.012f),R(.041f,.026f),R(0,.026f)},22,Quaternion.Euler(90,0,0));
            m.P(Cream).Lathe(V(.20f,.59f,.198f),new[]{R(0,0),R(.037f,0),R(.037f,.002f),R(0,.002f)},22,Quaternion.Euler(90,0,0));
            for(int i=0;i<9;i++)
            {
                float a=(-30+i*30)*Mathf.Deg2Rad;
                m.Rod(Iron,V(.20f+Mathf.Cos(a)*.026f,.59f+Mathf.Sin(a)*.026f,.202f),V(.20f+Mathf.Cos(a)*.031f,.59f+Mathf.Sin(a)*.031f,.202f),.0013f,5);
            }
            m.Rod(WorkshopRed,V(.20f,.59f,.204f),V(.184f,.614f,.204f),.0018f,6);
            m.P(Dark).Lathe(V(.27f,.55f,.14f),new[]{R(0,0),R(.025f,0),R(.027f,.035f),R(0,.039f)},14);
            m.Rod(Brass,V(.27f,.535f,.16f),V(.27f,.535f,.235f),.011f,10);
            m.Box(Cream,V(0,.25f,.172f),V(.21f,.065f,.004f),.003f);Label(m,"AIR",V(0,.25f,.175f),.12f,Iron);
            var hose=new List<Vector3>();var radii=new List<float>();
            for(int i=0;i<=128;i++)
            {float f=i/128f,a=f*Mathf.PI*8;hose.Add(V(.31f,.26f+Mathf.Cos(a)*.105f,Mathf.Sin(a)*.105f));radii.Add(.006f);}
            m.P(Dark).Tube(hose,radii,6);
        }

        static void Workbench(Model m)
        {
            // Keep the authored top at 0.935 m so existing cartons, phone and plant stay seated on it.
            m.fittingBounds=new Bounds(V(0,.4675f,0),V(1.88f,.935f,.74f));
            foreach(float x in new[]{-.84f,.84f}) foreach(float z in new[]{-.28f,.28f})
            {
                m.Box(Iron,V(x,.455f,z),V(.055f,.85f,.055f),.009f);
                m.Box(Dark,V(x,.025f,z),V(.075f,.05f,.075f),.009f);
            }
            foreach(float y in new[]{.14f,.84f})
            {
                foreach(int side in new[]{-1,1})
                {
                    m.Box(Iron,V(0,y,side*.28f),V(1.74f,.055f,.045f),.009f);
                    m.Box(Iron,V(side*.84f,y,0),V(.045f,.055f,.56f),.009f);
                }
            }
            for(int i=0;i<3;i++)
            {
                m.Box(i==1?WoodLight:Wood,V(0,.905f,-.245f+i*.245f),V(1.88f,.06f,.235f),.012f);
                m.Box(Wood,V(0,.175f,-.20f+i*.20f),V(1.65f,.04f,.19f),.009f);
            }
            foreach(float x in new[]{-.936f,.936f}) m.Box(WoodLight,V(x,.905f,0),V(.015f,.06f,.74f),.005f);
            var paint=Mat("Workbench grey green cabinet",new Color(.28f,.34f,.30f),.27f,.38f);
            m.Box(Iron,V(.51f,.55f,0),V(.56f,.56f,.54f),.018f);
            for(int i=0;i<4;i++)
            {
                float y=.35f+i*.126f;
                m.Box(paint,V(.51f,y,.282f),V(.52f,.116f,.028f),.009f);
                m.P(Steel).Tube(new[]{V(.34f,y,.30f),V(.34f,y,.33f),V(.68f,y,.33f),V(.68f,y,.30f)},new[]{.008f,.008f,.008f,.008f},8);
            }
            // A small bench vise sits between the original objects on top, with jaws, lead screw and sliding handle.
            m.Box(Iron,V(0,.95f,.235f),V(.20f,.03f,.14f),.009f);
            m.Box(WorkshopTeal,V(.035f,1.005f,.235f),V(.13f,.08f,.10f),.014f);
            foreach(float x in new[]{-.073f,.081f})
            {m.Box(WorkshopTeal,V(x,1.055f,.235f),V(.04f,.06f,.145f),.007f);m.Box(Steel,V(x,1.086f,.235f),V(.043f,.012f,.15f),.003f);}
            m.Rod(Steel,V(-.18f,1.015f,.235f),V(.10f,1.015f,.235f),.011f,10);
            m.Rod(Steel,V(-.18f,.96f,.235f),V(-.18f,1.085f,.235f),.007f,8);
            foreach(float y in new[]{.958f,1.087f}) m.P(Iron).Ellipsoid(V(-.18f,y,.235f),V(.012f,.009f,.012f),4,8);
            m.Rod(Steel,V(.02f,.942f,-.26f),V(.19f,.942f,-.26f),.008f,6);
            foreach(float x in new[]{.01f,.20f}) m.P(Steel).Ring(V(x,.942f,-.26f),Vector3.up,.022f,.006f,14,5);
            foreach(float x in new[]{-.84f,.84f}) foreach(float z in new[]{-.245f,0,.245f})
                m.P(Steel).Ellipsoid(V(x,.936f,z),V(.007f,.002f,.007f),3,6);
        }

        static void ToolChest(Model m)
        {
            m.fittingBounds=new Bounds(V(0,.4685f,0),V(.8325f,.937f,.503f));
            m.Box(WorkshopRed,V(0,.515f,0),V(.77f,.65f,.45f),.025f);
            m.Box(Iron,V(0,.51f,.233f),V(.714f,.61f,.012f),.007f);
            for(int i=0;i<6;i++)
            {
                float y=.25f+i*.10f;
                m.Box(WorkshopRed,V(0,y,.247f),V(.69f,.090f,.018f),.006f);
                m.Box(Steel,V(0,y+.027f,.263f),V(.58f,.019f,.022f),.005f);
                m.Box(Dark,V(0,y+.012f,.264f),V(.53f,.012f,.007f),.002f);
            }
            m.Box(WorkshopRed,V(0,.873f,0),V(.81f,.075f,.49f),.018f);
            m.Box(Dark,V(0,.915f,0),V(.74f,.025f,.43f),.011f);
            foreach(int x in new[]{-1,1}) foreach(int z in new[]{-1,1})
            {
                m.Box(Steel,V(x*.31f,.16f,z*.17f),V(.07f,.07f,.065f),.008f);
                m.P(Dark).Lathe(V(x*.31f-.023f,.075f,z*.17f),new[]{R(.016f,0),R(.055f,0),R(.065f,.01f),R(.065f,.04f),R(.052f,.05f),R(.016f,.05f)},16,Quaternion.Euler(0,0,-90));
                m.P(Steel).Ellipsoid(V(x*.31f-.026f,.075f,z*.17f),V(.006f,.018f,.018f),3,8);
            }
            m.P(Iron).Tube(new[]{V(-.385f,.73f,-.12f),V(-.416f,.73f,-.12f),V(-.416f,.73f,.12f),V(-.385f,.73f,.12f)},new[]{.011f,.011f,.011f,.011f},10);
            for(int i=0;i<5;i++) m.Box(Dark,V(.388f,.36f+i*.045f,0),V(.004f,.012f,.20f),.001f);
            m.P(Brass).Lathe(V(.27f,.832f,.26f),new[]{R(0,0),R(.012f,0),R(.012f,.005f),R(0,.005f)},12,Quaternion.Euler(90,0,0));
        }

        static void FloorJack(Model m)
        {
            m.fittingBounds=new Bounds(V(0,.31275f,0),V(.34f,.6255f,1.1033f));
            var polygon=new[]{V(0,.045f,-.46f),V(0,.13f,-.44f),V(0,.20f,-.15f),V(0,.16f,.25f),V(0,.09f,.44f),V(0,.045f,.46f)};
            foreach(int side in new[]{-1,1})
            {
                var outside=new Vector3[polygon.Length];var inside=new Vector3[polygon.Length];
                for(int i=0;i<polygon.Length;i++) {outside[i]=polygon[i]+Vector3.right*(side*.135f);inside[i]=polygon[i]+Vector3.right*(side*.11f);}
                for(int i=1;i<polygon.Length-1;i++)
                {m.P(WorkshopRed).Triangle(outside[0],outside[i],outside[i+1],true);m.P(WorkshopRed).Triangle(inside[0],inside[i+1],inside[i],true);}
                for(int i=0;i<polygon.Length;i++) {int next=(i+1)%polygon.Length;m.P(WorkshopRed).Quad(outside[i],inside[i],inside[next],outside[next]);}
                foreach(float z in new[]{-.37f,.33f})
                    m.P(Iron).Lathe(V(side*.14f,.065f,z),new[]{R(.018f,0),R(.054f,0),R(.063f,.01f),R(.063f,.028f),R(.05f,.035f),R(.018f,.035f)},18,Quaternion.Euler(0,0,-side*90));
                m.P(Steel).Ellipsoid(V(side*.15f,.13f,.15f),V(.007f,.021f,.021f),3,8);
                m.Rod(Steel,V(side*.075f,.13f,.18f),V(side*.075f,.22f,-.28f),.022f,10);
            }
            foreach(float z in new[]{-.37f,.33f}) m.Rod(Steel,V(-.16f,.065f,z),V(.16f,.065f,z),.012f,8);
            m.P(Iron).Lathe(V(0,.215f,-.28f),new[]{R(0,0),R(.045f,0),R(.060f,.025f),R(.060f,.045f),R(0,.045f)},20);
            m.P(Dark).Lathe(V(0,.26f,-.28f),new[]{R(0,0),R(.057f,0),R(.057f,.008f),R(0,.008f)},20);
            m.Box(Iron,V(0,.12f,.27f),V(.10f,.08f,.10f),.015f);
            m.Rod(Steel,V(0,.14f,.27f),V(0,.62f,.55f),.012f,10);
            m.Rod(Dark,V(0,.50f,.48f),V(0,.62f,.55f),.020f,12);
            m.Rod(Brass,V(-.035f,.17f,.25f),V(.035f,.17f,.25f),.008f,8);
        }

        static void TireStack(Model m)
        {
            m.fittingBounds=new Bounds(V(0,.322f,0),V(.631f,.644f,.631f));
            var tread=Mat("Tire tread worn rubber",new Color(.051f,.060f,.061f),.19f);
            for(int tire=0;tire<3;tire++)
            {
                float y=tire*.214f;
                m.P(Dark).Lathe(V(0,y,0),new[]{R(.16f,.015f),R(.24f,.015f),R(.29f,.035f),R(.315f,.075f),R(.315f,.14f),R(.29f,.18f),R(.24f,.20f),R(.16f,.20f),R(.15f,.18f),R(.15f,.035f),R(.16f,.015f)},32);
                foreach(float yy in new[]{.027f,.188f}) m.P(tread).Ring(V(0,y+yy,0),Vector3.up,.257f,.004f,32,5);
                for(int i=0;i<32;i++)
                {
                    float a=(i+tire*.27f)*Mathf.PI/16;var radial=V(Mathf.Cos(a),0,Mathf.Sin(a));
                    m.Box(tread,V(0,y+.108f,0)+radial*.315f,V(.041f,.095f,.008f),.002f,Quaternion.LookRotation(radial)*Quaternion.Euler(0,0,i%2==0?12:-12));
                }
            }
        }

        static void UtilitySink(Model m)
        {
            m.fittingBounds=new Bounds(V(0,.6227f,0),V(.756f,1.2454f,.6195f));
            var resin=Mat("Utility sink aged porcelain",new Color(.69f,.72f,.66f),.28f);
            foreach(float x in new[]{-.30f,.30f}) foreach(float z in new[]{-.23f,.23f})
            {
                m.Rod(Steel,V(x,.035f,z),V(x,.71f,z),.018f,10);
                m.Box(Dark,V(x,.022f,z),V(.07f,.044f,.07f),.009f);
            }
            foreach(float z in new[]{-.23f,.23f}) m.Rod(Steel,V(-.30f,.25f,z),V(.30f,.25f,z),.013f,8);
            foreach(float x in new[]{-.30f,.30f}) m.Rod(Steel,V(x,.25f,-.23f),V(x,.25f,.23f),.013f,8);
            var top=new[]{V(-.36f,.92f,-.29f),V(.36f,.92f,-.29f),V(.36f,.92f,.29f),V(-.36f,.92f,.29f)};
            var low=new[]{V(-.29f,.65f,-.23f),V(.29f,.65f,-.23f),V(.29f,.65f,.23f),V(-.29f,.65f,.23f)};
            var innerTop=new[]{V(-.32f,.91f,-.25f),V(.32f,.91f,-.25f),V(.32f,.91f,.25f),V(-.32f,.91f,.25f)};
            var innerLow=new[]{V(-.25f,.68f,-.19f),V(.25f,.68f,-.19f),V(.25f,.68f,.19f),V(-.25f,.68f,.19f)};
            for(int i=0;i<4;i++)
            {
                int j=(i+1)%4;
                m.P(resin).Quad(low[i],top[i],top[j],low[j]);
                m.P(resin).Quad(innerLow[j],innerTop[j],innerTop[i],innerLow[i]);
                m.P(resin).Quad(top[i],innerTop[i],innerTop[j],top[j]);
            }
            m.Box(resin,V(0,.665f,0),V(.51f,.03f,.39f),.012f);
            foreach(int side in new[]{-1,1})
            {
                m.Box(resin,V(0,.928f,side*.285f),V(.756f,.045f,.049f),.012f);
                m.Box(resin,V(side*.3535f,.928f,0),V(.049f,.045f,.58f),.012f);
            }
            m.P(Steel).Ring(V(0,.684f,0),Vector3.up,.036f,.006f,20,6);
            m.P(Dark).Lathe(V(0,.682f,0),new[]{R(0,0),R(.031f,0),R(.031f,.002f),R(0,.002f)},18);
            m.P(Steel).Tube(new[]{V(0,.645f,0),V(0,.42f,0),V(.02f,.35f,-.02f),V(.09f,.35f,-.08f),V(.12f,.42f,-.15f),V(.12f,.51f,-.26f)},new[]{.018f,.018f,.018f,.018f,.018f,.018f},10);
            m.Box(resin,V(0,.985f,-.29f),V(.756f,.11f,.035f),.012f);
            m.P(Steel).Tube(new[]{V(0,.95f,-.245f),V(0,1.16f,-.245f),V(0,1.22f,-.22f),V(0,1.245f,-.15f),V(0,1.22f,-.09f),V(0,1.10f,-.09f)},new[]{.017f,.017f,.017f,.017f,.017f,.017f},12);
            foreach(int side in new[]{-1,1})
            {
                m.P(Steel).Lathe(V(side*.105f,.945f,-.24f),new[]{R(0,0),R(.026f,0),R(.026f,.026f),R(.012f,.047f),R(0,.047f)},12);
                m.Rod(Steel,V(side*.105f-.026f,.989f,-.24f),V(side*.105f+.026f,.989f,-.24f),.007f,8);
                m.P(side<0?WorkshopRed:WorkshopTeal).Ellipsoid(V(side*.105f,.997f,-.24f),V(.010f,.004f,.010f),3,8);
            }
            m.P(WorkshopTeal).Lathe(V(-.28f,.95f,-.19f),new[]{R(0,0),R(.022f,0),R(.024f,.07f),R(.013f,.09f),R(.013f,.11f),R(0,.11f)},14);
            m.Rod(Iron,V(-.28f,1.061f,-.19f),V(-.28f,1.061f,-.16f),.006f,6);
        }
    }
}
#endif
