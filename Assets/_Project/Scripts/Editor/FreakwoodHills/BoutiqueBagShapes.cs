#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;
using ProjectHollywood.Editor.WhiteParty;

namespace ProjectHollywood.Editor.FreakwoodHills
{
    /// <summary>Shaped leather and curved hardware for the arcade's existing handbag displays.</summary>
    public static class BoutiqueBagShapes
    {
        static readonly float[] Heights={0,.045f,.16f,.36f,.72f,.94f,1};
        static readonly float[] Widths={.43f,.48f,.50f,.49f,.45f,.405f,.37f};
        static readonly float[] Depths={.035f,.048f,.052f,.052f,.047f,.035f,.028f};

        static void Profile(float y,out float width,out float depth)
        {
            int row=0;while(row<Heights.Length-2 && y>Heights[row+1])row++;
            float t=Mathf.InverseLerp(Heights[row],Heights[row+1],y);
            width=Mathf.Lerp(Widths[row],Widths[row+1],t);depth=Mathf.Lerp(Depths[row],Depths[row+1],t);
        }

        static Vector3 Surface(float angle,float y,float w)
        {
            Profile(y,out float halfWidth,out float depth);
            float c=Mathf.Cos(angle),s=Mathf.Sin(angle);
            return new Vector3(w*halfWidth*Mathf.Sign(c)*Mathf.Pow(Mathf.Abs(c),.45f),y*w*.72f,
                depth*Mathf.Sign(s)*Mathf.Pow(Mathf.Abs(s),.6f));
        }

        static Vector3 Flap(float u,float t,float w)
        {
            float y=Mathf.Lerp(.50f+.10f*u*u,.965f,t),x=u*w*.365f;
            Profile(y,out float halfWidth,out float depth);
            float cosine=Mathf.Pow(Mathf.Abs(x)/(w*halfWidth),1/.45f);
            float z=depth*Mathf.Pow(Mathf.Max(0,1-cosine*cosine),.3f)+.004f;
            return new Vector3(x,y*w*.72f,z);
        }

        public static Mesh Body(Vector3 at,float yaw,float w)
        {
            const int sides=24;var g=new Geo(1);float h=w*.72f;
            var rows=new Vector3[Heights.Length,sides];var normals=new Vector3[Heights.Length,sides];
            for(int r=0;r<Heights.Length;r++)for(int i=0;i<sides;i++)
            {
                float a=i*Mathf.PI*2/sides,y=Heights[r];rows[r,i]=Surface(a,y,w);
                Vector3 around=Surface(a+.002f,y,w)-Surface(a-.002f,y,w);
                Vector3 vertical=Surface(a,Mathf.Min(1,y+.002f),w)-Surface(a,Mathf.Max(0,y-.002f),w);
                var normal=Vector3.Cross(vertical,around);normals[r,i]=normal/Mathf.Sqrt(Mathf.Max(1e-30f,normal.sqrMagnitude));
            }
            for(int r=0;r<Heights.Length-1;r++)for(int i=0;i<sides;i++)
            {
                int j=(i+1)%sides;
                g.TriSmoothUV(rows[r,i],rows[r,j],rows[r+1,i],normals[r,i],normals[r,j],normals[r+1,i],new Vector2(i/(float)sides,Heights[r]),new Vector2((i+1)/(float)sides,Heights[r]),new Vector2(i/(float)sides,Heights[r+1]));
                g.TriSmoothUV(rows[r,j],rows[r+1,j],rows[r+1,i],normals[r,j],normals[r+1,j],normals[r+1,i],new Vector2((i+1)/(float)sides,Heights[r]),new Vector2((i+1)/(float)sides,Heights[r+1]),new Vector2(i/(float)sides,Heights[r+1]));
            }
            for(int i=0;i<sides;i++)
            {
                int j=(i+1)%sides;g.Tri(Vector3.zero,rows[0,j],rows[0,i],Vector3.down);
                g.Tri(Vector3.up*h,rows[Heights.Length-1,i],rows[Heights.Length-1,j],Vector3.up);
            }
            // A raised, closed fold-over flap follows the body's curved front instead of floating over it.
            const int columns=10,bands=4;
            for(int row=0;row<bands;row++)for(int col=0;col<columns;col++)
            {
                Vector3 a=Flap(col*2f/columns-1,row/(float)bands,w),b=Flap((col+1)*2f/columns-1,row/(float)bands,w),
                    c=Flap((col+1)*2f/columns-1,(row+1)/(float)bands,w),d=Flap(col*2f/columns-1,(row+1)/(float)bands,w);
                g.Quad(a,b,c,d,Vector3.Cross(b-a,d-a).normalized);
                g.Quad(a-Vector3.forward*.003f,d-Vector3.forward*.003f,c-Vector3.forward*.003f,b-Vector3.forward*.003f,Vector3.back);
            }
            var edge=new List<Vector3>();
            for(int i=0;i<=columns;i++)edge.Add(Flap(i*2f/columns-1,0,w));
            for(int i=1;i<=bands;i++)edge.Add(Flap(1,i/(float)bands,w));
            for(int i=columns-1;i>=0;i--)edge.Add(Flap(i*2f/columns-1,1,w));
            for(int i=bands-1;i>=0;i--)edge.Add(Flap(-1,i/(float)bands,w));
            for(int i=0;i<edge.Count-1;i++)
            {
                Vector3 a=edge[i],b=edge[i+1];g.Quad(a,a-Vector3.forward*.003f,b-Vector3.forward*.003f,b,Vector3.Cross(-Vector3.forward,b-a).normalized);
            }
            var seam=new PropMesh();var radii=new List<float>();foreach(var p in edge)radii.Add(.0018f);
            seam.Tube(edge,radii,6);BoutiqueGarmentShapes.Append(g,seam.ToMesh("Flap welt"));
            return Place(g.ToMesh("Tapered leather satchel"),at,yaw);
        }

        public static Mesh Hardware(Vector3 at,float yaw,float w)
        {
            float h=w*.72f;var g=new PropMesh();var path=new List<Vector3>();var radii=new List<float>();
            // The old right-angle handle becomes one continuous arch with fitted mounts.
            for(int i=0;i<=20;i++)
            {
                float a=i*Mathf.PI/20;path.Add(new Vector3(Mathf.Cos(a)*w*.28f,h+.016f+Mathf.Sin(a)*.103f,0));radii.Add(.006f);
            }
            g.Tube(path,radii,8);
            foreach(int side in new[]{-1,1})g.SoftBox(new Vector3(side*w*.28f,h+.003f,0),new Vector3(.017f,.034f,.014f),.004f);
            g.SoftBox(new Vector3(0,h*.62f,.064f),new Vector3(.047f,.029f,.008f),.003f);
            g.SoftBox(new Vector3(0,h*.62f,.069f),new Vector3(.024f,.006f,.002f),.001f);
            return Place(g.ToMesh("Arched handbag hardware"),at,yaw);
        }

        static Mesh Place(Mesh mesh,Vector3 at,float yaw)
        {
            var rot=Quaternion.Euler(0,yaw,0);var v=mesh.vertices;var n=mesh.normals;var t=mesh.tangents;
            for(int i=0;i<v.Length;i++)
            {
                v[i]=at+rot*v[i];n[i]=rot*n[i];var tangent=rot*new Vector3(t[i].x,t[i].y,t[i].z);t[i]=new Vector4(tangent.x,tangent.y,tangent.z,t[i].w);
            }
            mesh.vertices=v;mesh.normals=n;mesh.tangents=t;mesh.RecalculateBounds();return mesh;
        }
    }
}
#endif
