#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;
using ProjectHollywood.Editor.WhiteParty;

namespace ProjectHollywood.Editor.FreakwoodHills
{
    /// <summary>Tailored replacements for the boutique's existing hanging slabs and hanger bars.</summary>
    public static class BoutiqueGarmentShapes
    {
        public static Mesh Coat(Vector3 foot,float height,int seed)
        {
            var outline=new List<Vector2>{
                new Vector2(-.045f,height),new Vector2(-.19f,height-.05f),new Vector2(-.22f,height-.18f),
                new Vector2(-.215f,height-.64f),new Vector2(-.165f,height-.66f),new Vector2(-.115f,height-.28f),
                new Vector2(-.13f,0),new Vector2(.13f,0),new Vector2(.115f,height-.28f),
                new Vector2(.165f,height-.66f),new Vector2(.215f,height-.64f),new Vector2(.22f,height-.18f),
                new Vector2(.19f,height-.05f),new Vector2(.045f,height),new Vector2(0,height-.12f)
            };
            var shell=new Geo(1);shell.Slab(new Vector3(-.0095f,0,0),Vector3.forward,Vector3.up,Vector3.right,.019f,outline);
            var source=shell.ToMesh("Coat pattern");var finished=new Geo(1);
            try
            {
                var v=source.vertices;var n=source.normals;var uv=source.uv;var t=source.triangles;
                void Warp(Vector3 p,Vector3 normal,out Vector3 point,out Vector3 resultNormal)
                {
                    float phase=p.z*40+seed*.73f,fade=1-.65f*p.y/height,wave=.5f+.5f*Mathf.Sin(phase);
                    float thickness=.0095f+.006f*fade*wave;
                    point=p;point.x=p.x/.0095f*thickness;point+=foot;
                    resultNormal=normal;
                    if(Mathf.Abs(normal.x)>.9f)
                    {
                        float dy=-.0039f/height*wave,dz=.12f*fade*Mathf.Cos(phase);
                        resultNormal=new Vector3(Mathf.Sign(normal.x),-dy,-dz).normalized;
                    }
                }
                void Triangle(Vector3 a,Vector3 b,Vector3 c,Vector3 na,Vector3 nb,Vector3 nc,Vector2 ua,Vector2 ub,Vector2 uc,int depth)
                {
                    if(depth>0)
                    {
                        var ab=(a+b)*.5f;var bc=(b+c)*.5f;var ca=(c+a)*.5f;
                        var nab=(na+nb).normalized;var nbc=(nb+nc).normalized;var nca=(nc+na).normalized;
                        var uab=(ua+ub)*.5f;var ubc=(ub+uc)*.5f;var uca=(uc+ua)*.5f;
                        Triangle(a,ab,ca,na,nab,nca,ua,uab,uca,depth-1);
                        Triangle(ab,b,bc,nab,nb,nbc,uab,ub,ubc,depth-1);
                        Triangle(ca,bc,c,nca,nbc,nc,uca,ubc,uc,depth-1);
                        Triangle(ab,bc,ca,nab,nbc,nca,uab,ubc,uca,depth-1);return;
                    }
                    Warp(a,na,out var pa,out var normalA);Warp(b,nb,out var pb,out var normalB);Warp(c,nc,out var pc,out var normalC);
                    finished.TriSmoothUV(pa,pb,pc,normalA,normalB,normalC,ua,ub,uc);
                }
                for(int i=0;i<t.Length;i+=3)
                {
                    int a=t[i],b=t[i+1],c=t[i+2];Triangle(v[a],v[b],v[c],n[a],n[b],n[c],uv[a],uv[b],uv[c],1);
                }
                // Folded lapel wedges are integral to the same garment mesh and material.
                foreach(int side in new[]{-1,1})
                {
                    var front=new[]{new Vector3(-.0165f,height,side*.045f),new Vector3(-.0165f,height*.94f,side*.085f),
                        new Vector3(-.026f,height*.72f,side*.045f),new Vector3(-.022f,height*.84f,side*.010f)};
                    var back=new Vector3[4];for(int i=0;i<4;i++){front[i]+=foot;back[i]=new Vector3(foot.x-.0089f,front[i].y,front[i].z);}
                    Vector3 centre=Vector3.zero;foreach(var p in front)centre+=p;foreach(var p in back)centre+=p;centre/=8;
                    void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d)
                    {
                        var normal=Vector3.Cross(b-a,c-a).normalized;
                        if(Vector3.Dot((a+b+c+d)*.25f-centre,normal)<0)normal=-normal;
                        finished.Quad(a,b,c,d,normal);
                    }
                    Quad(front[0],front[1],front[2],front[3]);Quad(back[3],back[2],back[1],back[0]);
                    for(int i=0;i<4;i++){int next=(i+1)%4;Quad(front[i],front[next],back[next],back[i]);}
                }
                return finished.ToMesh("Tailored hanging coat");
            }
            finally{Object.DestroyImmediate(source);}
        }

        public static Mesh Hanger(Vector3 originalBar)
        {
            var g=new PropMesh();
            Vector3 P(float y,float z)=>originalBar+new Vector3(0,y,z);
            g.Tube(new[]{P(-.01f,0),P(-.11f,-.16f),P(-.115f,-.16f),P(-.115f,.16f),P(-.11f,.16f),P(-.01f,0)},
                new[]{.0025f,.0025f,.0025f,.0025f,.0025f,.0025f},8);
            g.Rod(P(-.01f,0),P(.022f,0),.0025f,sides:8);
            var path=new List<Vector3>();var radii=new List<float>();
            for(int i=0;i<=20;i++)
            {
                float a=Mathf.Lerp(-90,160,i/20f)*Mathf.Deg2Rad;
                path.Add(P(.048f+Mathf.Sin(a)*.026f,Mathf.Cos(a)*.026f));radii.Add(.0025f);
            }
            g.Tube(path,radii,8);return g.ToMesh("Curved boutique hanger");
        }

        public static void Append(Geo target,Mesh mesh)
        {
            try
            {
                var v=mesh.vertices;var n=mesh.normals;var uv=mesh.uv;var t=mesh.triangles;
                for(int i=0;i<t.Length;i+=3)
                {
                    int a=t[i],b=t[i+1],c=t[i+2];target.TriSmoothUV(v[a],v[b],v[c],n[a],n[b],n[c],uv[a],uv[b],uv[c]);
                }
            }
            finally{Object.DestroyImmediate(mesh);}
        }
    }
}
#endif
