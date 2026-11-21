#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;
using ProjectHollywood.Editor.WhiteParty;

namespace ProjectHollywood.Editor.FreakwoodHills
{
    /// <summary>Panelled travel trunks inside the existing luggage display footprints.</summary>
    public static class BoutiqueTrunkShapes
    {
        static List<Vector3> Welt(float width,float depth,float y)
        {
            float radius=.022f;var path=new List<Vector3>();
            for(int corner=0;corner<4;corner++)for(int i=0;i<=5;i++)
            {
                float angle=(corner*90+i*18)*Mathf.Deg2Rad;
                float x=(corner==0 || corner==3?1:-1)*(width*.5f-radius),z=(corner<2?1:-1)*(depth*.5f-radius);
                path.Add(new Vector3(x+Mathf.Cos(angle)*radius,y,z+Mathf.Sin(angle)*radius));
            }
            path.Add(path[0]);return path;
        }

        public static Mesh Body(Vector3 at,float yaw,Vector3 size)
        {
            float w=size.x,h=size.y,d=size.z;var g=new PropMesh();
            g.SoftBox(new Vector3(0,h*.369f,0),new Vector3(w-.02f,h*.738f,d-.028f),.026f);
            // Recessed tongue closes the narrow lid joint while leaving a visible shadow seam.
            g.SoftBox(new Vector3(0,h*.75f,0),new Vector3(w-.026f,h*.05f,d-.026f),.012f);
            g.SoftBox(new Vector3(0,h*.8825f,0),new Vector3(w,h*.235f,d),.035f);
            g.SoftBox(new Vector3(0,h*.018f,0),new Vector3(w,h*.036f,d),.008f);
            foreach(int side in new[]{-1,1})
            {
                // Two proud fields support the existing wrap bands; the carry handle sits in the recessed centre.
                foreach(int face in new[]{-1,1})g.SoftBox(new Vector3(side*w*.355f,h*.373f,face*(d*.5f-.014f)),new Vector3(w*.27f,h*.67f,.028f),.011f);
                g.SoftBox(new Vector3(side*(w*.5f-.009f),h*.373f,0),new Vector3(.018f,h*.65f,d-.07f),.009f);
                foreach(int end in new[]{-1,1})g.SoftBox(new Vector3(side*(w*.5f-.011f),h*.373f,end*(d*.5f-.020f)),new Vector3(.022f,h*.66f,.04f),.008f);
            }
            foreach(float y in new[]{h*.075f,h*.782f})
            {
                var path=Welt(w-.027f,d-.027f,y);var radii=new List<float>();foreach(var p in path)radii.Add(.0028f);g.Tube(path,radii,6);
            }
            var handle=new List<Vector3>();var handleRadii=new List<float>();
            for(int i=0;i<=16;i++)
            {
                float a=i*Mathf.PI/16;handle.Add(new Vector3(Mathf.Cos(a)*w*.18f,h*.45f+.025f*Mathf.Sin(a),d*.5f-.023f+.018f*Mathf.Sin(a)));handleRadii.Add(.0048f);
            }
            g.Tube(handle,handleRadii,8);
            return Place(g.ToMesh("Panelled leather trunk and lid joint"),at,yaw);
        }

        public static Mesh Hardware(Vector3 at,float yaw,Vector3 size)
        {
            float w=size.x,h=size.y,d=size.z;var bands=new Geo(1);
            // A closed ribbon follows a rounded section; it replaces each solid, box-shaped band.
            foreach(float x in new[]{-w*.3f,w*.3f})
            {
                var outer=new List<Vector3>();var inner=new List<Vector3>();const float radius=.027f,thickness=.006f;
                for(int corner=0;corner<4;corner++)for(int i=0;i<=5;i++)
                {
                    float a=(corner*90+i*18)*Mathf.Deg2Rad;
                    float y=corner<2?h+.006f-radius:-.006f+radius,z=(corner==0 || corner==3?1:-1)*(d*.5f+.006f-radius);
                    outer.Add(new Vector3(x,y+Mathf.Sin(a)*radius,z+Mathf.Cos(a)*radius));
                    inner.Add(new Vector3(x,y+Mathf.Sin(a)*(radius-thickness),z+Mathf.Cos(a)*(radius-thickness)));
                }
                for(int i=0;i<outer.Count;i++)
                {
                    int j=(i+1)%outer.Count;Vector3 left=Vector3.left*.020f,right=-left;
                    Vector3 normal=Vector3.Cross(Vector3.right,outer[j]-outer[i]).normalized;
                    bands.Quad(outer[i]+left,outer[i]+right,outer[j]+right,outer[j]+left,normal);
                    bands.Quad(inner[i]+right,inner[i]+left,inner[j]+left,inner[j]+right,-normal);
                    bands.Quad(inner[i]+left,outer[i]+left,outer[j]+left,inner[j]+left,Vector3.left);
                    bands.Quad(outer[i]+right,inner[i]+right,inner[j]+right,outer[j]+right,Vector3.right);
                }
            }
            var g=new PropMesh();
            foreach(float x in new[]{-w*.3f,w*.3f})foreach(int face in new[]{-1,1})
            {
                // Fitted buckle frames, rather than another block on the band.
                float z=face*(d*.5f+.007f),y=h*.56f;
                foreach(int side in new[]{-1,1})
                {
                    g.SoftBox(new Vector3(x+side*.017f,y,z),new Vector3(.006f,.065f,.006f),.002f);
                    g.SoftBox(new Vector3(x,y+side*.030f,z),new Vector3(.034f,.006f,.006f),.002f);
                }
                g.Rod(new Vector3(x-.014f,y,z),new Vector3(x+.014f,y,z),.002f,sides:6);
                foreach(float height in new[]{h*.20f,h*.87f})g.Ellipsoid(new Vector3(x,height,face*(d*.5f+.007f)),new Vector3(.004f,.004f,.002f),4,8);
            }
            g.SoftBox(new Vector3(0,h*.72f,d*.5f+.003f),new Vector3(.052f,.074f,.004f),.003f);
            g.SoftBox(new Vector3(0,h*.735f,d*.5f+.008f),new Vector3(.018f,.035f,.006f),.002f);
            g.Ring(new Vector3(0,h*.678f,d*.5f+.008f),Vector3.forward,.006f,.0018f,12,6);
            foreach(int side in new[]{-1,1})g.SoftBox(new Vector3(side*w*.18f,h*.45f,d*.5f-.011f),new Vector3(.022f,.028f,.006f),.002f);
            BoutiqueGarmentShapes.Append(bands,g.ToMesh("Trunk buckles and mounts"));
            return Place(bands.ToMesh("Fitted brass trunk bands and latches"),at,yaw);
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
