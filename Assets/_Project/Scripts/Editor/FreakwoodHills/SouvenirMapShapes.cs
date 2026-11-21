#if UNITY_EDITOR
using UnityEngine;
using ProjectHollywood.Editor.WhiteParty;

namespace ProjectHollywood.Editor.FreakwoodHills
{
    /// <summary>Map artwork and frames for the shop's existing blank souvenir plaques.</summary>
    public static class SouvenirMapShapes
    {
        public static Mesh Panel(Vector3 at,int side)
        {
            var g=new PropMesh();
            g.SoftBox(at+Vector3.up*.1f,new Vector3(.24f,.2f,.03f),.006f);
            g.SoftBox(at+new Vector3(0,.1f,side*.0155f),new Vector3(.204f,.164f,.002f),.001f);
            return g.ToMesh("Souvenir map board and paper");
        }

        static void Stroke(Geo g,Vector3 at,int side,Vector2 a,Vector2 b,float width,float depth,bool red)
        {
            var delta=(b-a).normalized;var offset=new Vector2(-delta.y,delta.x)*width*.5f;
            Vector3 P(Vector2 p)=>at+new Vector3(-side*p.x,p.y,side*depth);
            // The shared red material normally uses a leaf normal map; sample its neutral patch
            // so the ink reads as print while leaving the original material untouched.
            var uv0=red?new Vector2(.4240f,.5217f):Vector2.zero;
            var uv1=red?new Vector2(.4246f,.5217f):Vector2.right;
            var uv2=red?new Vector2(.4246f,.5223f):Vector2.one;
            var uv3=red?new Vector2(.4240f,.5223f):Vector2.up;
            g.QuadUV(P(a-offset),P(a+offset),P(b+offset),P(b-offset),uv0,uv1,uv2,uv3,Vector3.forward*side);
        }

        // Filled Barlow Condensed glyphs sampled from the project's licensed world-sign font.
        static readonly int[] HeaderRects={
            6,0,11,1,18,0,34,4,42,0,47,1,55,0,66,1,81,0,86,2,94,0,98,1,
            108,0,113,1,121,0,132,1,143,0,148,1,4,1,13,2,41,1,47,4,55,1,67,2,
            93,1,98,3,107,1,113,4,121,1,133,2,141,1,150,2,3,2,14,3,55,2,68,3,
            81,2,87,3,121,2,134,3,140,2,151,3,2,3,15,4,55,3,69,4,81,3,88,5,
            92,3,98,4,121,3,135,4,139,3,152,4,2,4,7,5,10,4,15,5,24,4,28,28,
            41,4,48,5,55,4,60,12,64,4,70,5,91,4,98,6,107,4,114,5,121,4,126,12,
            130,4,136,5,139,4,144,5,147,4,152,5,1,5,6,9,11,5,16,8,40,5,48,8,
            65,5,70,7,81,5,89,7,106,5,114,8,131,5,136,7,138,5,143,9,148,5,153,8,
            90,6,98,7,66,7,70,9,81,7,98,9,132,7,136,9,12,8,16,9,40,8,44,9,
            45,8,49,13,106,8,110,9,111,8,115,13,149,8,153,9,2,9,7,10,39,9,43,14,
            65,9,70,11,81,9,93,10,94,9,98,28,105,9,109,14,131,9,136,11,139,9,144,10,
            2,10,8,11,81,10,86,28,87,10,93,11,139,10,145,11,3,11,9,12,64,11,70,12,
            87,11,92,12,130,11,136,12,140,11,146,12,3,12,10,13,55,12,69,14,88,12,91,13,
            121,12,135,14,140,12,147,13,4,13,12,14,45,13,50,14,89,13,91,14,111,13,116,14,
            141,13,149,14,6,14,13,15,38,14,42,19,46,14,50,17,55,14,68,15,89,14,90,15,
            104,14,108,19,112,14,116,17,121,14,134,15,143,14,150,15,7,15,14,16,55,15,67,16,
            121,15,132,16,144,15,151,16,8,16,15,17,55,16,60,28,62,16,67,17,121,16,126,28,
            145,16,152,17,10,17,15,18,46,17,51,19,63,17,67,18,112,17,117,19,147,17,152,18,
            11,18,16,20,63,18,68,20,148,18,153,20,2,19,6,20,37,19,51,22,103,19,117,22,
            139,19,143,20,1,20,6,22,12,20,16,21,64,20,68,21,138,20,143,22,149,20,153,21,
            11,21,16,23,64,21,69,24,148,21,153,23,2,22,6,23,37,22,52,23,103,22,118,23,
            139,22,143,23,2,23,7,24,10,23,16,24,36,23,41,26,47,23,52,25,102,23,107,26,
            113,23,118,25,139,23,144,24,147,23,153,24,2,24,15,25,65,24,70,27,139,24,152,25,
            3,25,15,26,48,25,52,27,114,25,118,27,140,25,152,26,4,26,13,27,36,26,40,28,
            102,26,106,28,141,26,150,27,6,27,12,28,48,27,53,28,66,27,70,28,114,27,119,28,
            143,27,149,28,
        };
        static void Header(Geo g,Vector3 at,int side)
        {
            Vector3 P(float x,float y)=>at+new Vector3(-side*x,y,side*.0175f);
            for(int i=0;i<HeaderRects.Length;i+=4)
            {
                float x0=-.084f+HeaderRects[i]*.0006f,x1=-.084f+HeaderRects[i+2]*.0006f;
                float y1=.176f-HeaderRects[i+1]*.0006f,y0=.176f-HeaderRects[i+3]*.0006f;
                g.QuadUV(P(x0,y0),P(x1,y0),P(x1,y1),P(x0,y1),Vector2.zero,Vector2.right,Vector2.one,Vector2.up,Vector3.forward*side);
            }
        }

        static void Path(Geo g,Vector3 at,int side,Vector2[] points,float width,float depth,bool red)
        {
            for(int i=0;i<points.Length-1;i++)Stroke(g,at,side,points[i],points[i+1],width,depth,red);
        }

        public static Mesh Frame(Vector3 at,int side,int seed)
        {
            var g=new Geo(1);var trim=new PropMesh();
            foreach(int edge in new[]{-1,1})
            {
                trim.SoftBox(at+new Vector3(edge*.113f,.1f,side*.017f),new Vector3(.014f,.196f,.006f),.002f);
                trim.SoftBox(at+new Vector3(0,.1f+edge*.092f,side*.017f),new Vector3(.212f,.014f,.006f),.002f);
            }
            SouvenirShapes.Append(g,trim.ToMesh("Existing map frame trim"));
            // Irregular streets and a coastline make this read as a place, not a chart.
            var roads=new[]{
                new[]{new Vector2(-.081f,.051f),new Vector2(-.055f,.057f),new Vector2(-.019f,.053f),new Vector2(.020f,.061f),new Vector2(.081f,.056f)},
                new[]{new Vector2(-.080f,.083f),new Vector2(-.047f,.080f),new Vector2(-.016f,.087f),new Vector2(.021f,.084f),new Vector2(.080f,.078f)},
                new[]{new Vector2(-.080f,.116f),new Vector2(-.044f,.119f),new Vector2(-.016f,.114f),new Vector2(.023f,.120f),new Vector2(.080f,.112f)},
                new[]{new Vector2(-.078f,.144f),new Vector2(-.046f,.141f),new Vector2(-.016f,.147f),new Vector2(.024f,.138f),new Vector2(.080f,.141f)},
                new[]{new Vector2(-.048f,.040f),new Vector2(-.044f,.080f),new Vector2(-.045f,.119f),new Vector2(-.046f,.149f)},
                new[]{new Vector2(-.018f,.040f),new Vector2(-.016f,.087f),new Vector2(-.015f,.114f),new Vector2(-.016f,.149f)},
                new[]{new Vector2(.021f,.040f),new Vector2(.021f,.084f),new Vector2(.023f,.120f),new Vector2(.024f,.149f)},
                new[]{new Vector2(.057f,.040f),new Vector2(.055f,.078f),new Vector2(.058f,.112f),new Vector2(.056f,.149f)}
            };
            foreach(var road in roads)Path(g,at,side,road,.0014f,.0172f,false);
            Path(g,at,side,new[]{new Vector2(-.091f,.042f),new Vector2(-.077f,.053f),new Vector2(-.079f,.066f),
                new Vector2(-.069f,.074f),new Vector2(-.074f,.088f),new Vector2(-.060f,.099f),
                new Vector2(-.066f,.116f),new Vector2(-.055f,.129f),new Vector2(-.061f,.147f)},.0022f,.0173f,false);
            Stroke(g,at,side,new Vector2(-.084f,.029f),new Vector2(-.049f,.029f),.0021f,.0173f,false);
            Stroke(g,at,side,new Vector2(-.042f,.029f),new Vector2(-.022f,.029f),.0021f,.0173f,false);
            Stroke(g,at,side,new Vector2(.069f,.155f),new Vector2(.079f,.155f),.0018f,.0173f,false);
            Stroke(g,at,side,new Vector2(.074f,.150f),new Vector2(.074f,.160f),.0018f,.0173f,false);
            Header(g,at,side);
            return g.ToMesh("Gold souvenir map frame and street detail");
        }

        public static Mesh Route(Vector3 at,int side,int seed)
        {
            var g=new Geo(1);int variant=(seed%3+3)%3;
            var routes=new[]{
                new[]{new Vector2(-.068f,.080f),new Vector2(-.044f,.080f),new Vector2(-.044f,.119f),new Vector2(-.015f,.114f),new Vector2(-.016f,.087f),new Vector2(.021f,.084f),new Vector2(.023f,.120f),new Vector2(.058f,.112f),new Vector2(.055f,.078f),new Vector2(.075f,.078f)},
                new[]{new Vector2(-.072f,.140f),new Vector2(-.046f,.141f),new Vector2(-.045f,.119f),new Vector2(-.015f,.114f),new Vector2(-.016f,.087f),new Vector2(.021f,.084f),new Vector2(.021f,.061f),new Vector2(.057f,.056f),new Vector2(.055f,.078f),new Vector2(.075f,.078f)},
                new[]{new Vector2(-.070f,.054f),new Vector2(-.048f,.057f),new Vector2(-.044f,.080f),new Vector2(-.016f,.087f),new Vector2(-.015f,.114f),new Vector2(.023f,.120f),new Vector2(.024f,.138f),new Vector2(.056f,.141f),new Vector2(.058f,.112f),new Vector2(.074f,.112f)}
            };
            var route=routes[variant];Path(g,at,side,route,.0032f,.018f,true);
            foreach(var p in new[]{route[0],route[route.Length-1]})
            {
                // A round location marker with a small point at the road endpoint.
                var center=p+Vector2.up*.005f;
                for(int i=0;i<12;i++)
                {
                    float a=i*Mathf.PI*2/12,b=(i+1)*Mathf.PI*2/12;
                    Stroke(g,at,side,center+new Vector2(Mathf.Cos(a),Mathf.Sin(a))*.0045f,
                        center+new Vector2(Mathf.Cos(b),Mathf.Sin(b))*.0045f,.002f,.0181f,true);
                }
                Stroke(g,at,side,p,center-Vector2.up*.003f,.002f,.0181f,true);
            }
            return g.ToMesh("Printed souvenir map route");
        }
    }
}
#endif
