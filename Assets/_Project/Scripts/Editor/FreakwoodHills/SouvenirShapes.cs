#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;
using ProjectHollywood.Editor.WhiteParty;

namespace ProjectHollywood.Editor.FreakwoodHills
{
    /// <summary>Finished versions of the souvenir shop's existing mugs and tins.</summary>
    public static class SouvenirShapes
    {
        public static Mesh Mug(Vector3 at,float height,float yaw=0,bool smoothRedFinish=false)
        {
            var g=new PropMesh();
            g.Lathe(Vector3.zero,new[]{
                new Vector2(0,0),new Vector2(.037f,0),new Vector2(.043f,height*.04f),
                new Vector2(.045f,height*.14f),new Vector2(.046f,height*.87f),new Vector2(.047f,height*.97f),
                new Vector2(.045f,height),new Vector2(.041f,height*.99f),new Vector2(.040f,height*.94f),
                new Vector2(.038f,height*.18f),new Vector2(.034f,height*.13f),new Vector2(0,height*.13f)
            },18);
            var handle=new List<Vector3>();var radii=new List<float>();
            for(int i=0;i<=16;i++)
            {
                float a=Mathf.Lerp(-90,90,i/16f)*Mathf.Deg2Rad;
                handle.Add(new Vector3(.041f+.026f*Mathf.Cos(a),height*(.49f+.31f*Mathf.Sin(a)),0));radii.Add(.0045f);
            }
            g.Tube(handle,radii,8);
            var mesh=g.ToMesh("Open souvenir mug");
            if(smoothRedFinish)
            {
                // The shared red material's normal map is intended for flowers. Sample a neutral
                // patch for these ceramic mugs without changing the flowers or their material.
                var uv=mesh.uv;
                for(int i=0;i<uv.Length;i++)uv[i]=new Vector2(.4243164f+(uv[i].x-.5f)*.001f,.5219727f+(uv[i].y-.05f)*.001f);
                mesh.uv=uv;mesh.RecalculateTangents();
            }
            return Place(mesh,at,yaw);
        }

        public static Mesh Tin(Vector3 at,float height)
        {
            var g=new PropMesh();
            g.Lathe(at,new[]{
                new Vector2(0,0),new Vector2(.041f,0),new Vector2(.047f,height*.04f),
                new Vector2(.047f,height*.09f),new Vector2(.045f,height*.12f),new Vector2(.045f,height*.84f),
                new Vector2(.047f,height*.88f),new Vector2(.047f,height*.94f),new Vector2(.044f,height*.96f),
                new Vector2(.041f,height),new Vector2(0,height)
            },18);
            return g.ToMesh("Lidded souvenir tin");
        }

        public static void Append(Geo target,Mesh mesh)
        {
            try { target.AppendIndexed(mesh); }
            finally { Object.DestroyImmediate(mesh); }
        }

        static Mesh Place(Mesh mesh,Vector3 at,float yaw)
        {
            var rot=Quaternion.Euler(0,yaw,0);var v=mesh.vertices;var n=mesh.normals;var tangents=mesh.tangents;
            for(int i=0;i<v.Length;i++)
            {
                v[i]=at+rot*v[i];n[i]=rot*n[i];var tangent=rot*new Vector3(tangents[i].x,tangents[i].y,tangents[i].z);
                tangents[i]=new Vector4(tangent.x,tangent.y,tangent.z,tangents[i].w);
            }
            mesh.vertices=v;mesh.normals=n;mesh.tangents=tangents;mesh.RecalculateBounds();return mesh;
        }
    }
}
#endif
