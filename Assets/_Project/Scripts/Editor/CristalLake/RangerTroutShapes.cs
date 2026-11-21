#if UNITY_EDITOR
using System;
using System.IO;
using ProjectHollywood.Editor.FreakwoodHills;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

namespace ProjectHollywood.Editor.CristalLake
{
    /// <summary>The ranger station's existing wall-mounted trout.</summary>
    public static class RangerTroutShapes
    {
        public const string SkinPath="Assets/_Project/CristalLake/Generated/Textures/CL_RangerTrout.png";
        public const string MaterialPath="Assets/_Project/CristalLake/Generated/Materials/CL_RangerTrout.mat";
        const string OriginalMaterial="Assets/_Project/CristalLake/Generated/Materials/CL_TroutSkin.mat";
        static Vector2 UV(float x,float y)=>new Vector2((x+.31f)/.67f,(y+.13f)/.26f);

        public static Mesh Trout(Vector3 plaque)
        {
            var g=new Geo(1);const int sides=16;
            float[] x={-.300f,-.282f,-.250f,-.205f,-.140f,-.050f,.045f,.135f,.205f,.245f,.270f};
            float[] cy={0,-.002f,-.002f,0,.002f,.003f,.003f,.001f,-.001f,-.002f,-.002f};
            float[] ry={.003f,.021f,.038f,.052f,.067f,.072f,.069f,.055f,.035f,.020f,.014f};
            float[] rz={.003f,.014f,.025f,.035f,.041f,.043f,.040f,.033f,.022f,.014f,.010f};
            Vector3 Point(int i,float a)=>plaque+new Vector3(x[i],cy[i]+Mathf.Sin(a)*ry[i],-.06f-Mathf.Cos(a)*rz[i]);
            Vector3 Normal(int i,float a)
            {
                int lo=Mathf.Max(0,i-1),hi=Mathf.Min(x.Length-1,i+1);float dx=x[hi]-x[lo];
                var tangent=new Vector3(1,(cy[hi]-cy[lo]+Mathf.Sin(a)*(ry[hi]-ry[lo]))/dx,-Mathf.Cos(a)*(rz[hi]-rz[lo])/dx);
                var around=new Vector3(0,Mathf.Cos(a)*ry[i],Mathf.Sin(a)*rz[i]);return Vector3.Cross(around,tangent).normalized;
            }
            void Smooth(int i,float a,int j,float b,int k,float c)
            {
                var p=Point(i,a);var q=Point(j,b);var r=Point(k,c);
                g.TriSmoothUV(p,q,r,Normal(i,a),Normal(j,b),Normal(k,c),UV(p.x-plaque.x,p.y-plaque.y),UV(q.x-plaque.x,q.y-plaque.y),UV(r.x-plaque.x,r.y-plaque.y));
            }
            for(int i=0;i<x.Length-1;i++)for(int j=0;j<sides;j++)
            {
                float a=j*Mathf.PI*2/sides,b=(j+1)*Mathf.PI*2/sides;
                Smooth(i,a,i+1,a,i+1,b);Smooth(i,a,i+1,b,i,b);
            }
            Vector3 P(float px,float py,float pz)=>plaque+new Vector3(px,py,pz);
            void Flat(Vector2 a,Vector2 b,Vector2 c,float z,Vector3 n)
            {
                g.TriSmoothUV(P(a.x,a.y,z),P(b.x,b.y,z),P(c.x,c.y,z),n,n,n,UV(a.x,a.y),UV(b.x,b.y),UV(c.x,c.y));
            }
            void Fin(Vector2 a,Vector2 b,Vector2 c,Vector2 d,float z)
            {
                var mid=(a+b+c+d)*.25f;var center=P(mid.x,mid.y,z-.004f);var edge=new[]{a,b,c,d};
                for(int i=0;i<edge.Length;i++)
                {
                    var q=edge[i];var r=edge[(i+1)%edge.Length];var p1=P(q.x,q.y,z);var p2=P(r.x,r.y,z);
                    var normal=Vector3.Cross(p1-center,p2-center).normalized;if(Vector3.Dot(normal,Vector3.back)<0)normal=-normal;
                    g.TriSmoothUV(center,p1,p2,normal,normal,normal,UV(mid.x,mid.y),UV(q.x,q.y),UV(r.x,r.y));
                }
                Flat(a,c,b,z+.003f,Vector3.forward);Flat(a,d,c,z+.003f,Vector3.forward);
            }
            // A forked tail and fins are part of this same mounted fish mesh.
            Fin(new Vector2(.245f,0),new Vector2(.250f,.016f),new Vector2(.350f,.066f),new Vector2(.318f,0),-.061f);
            Fin(new Vector2(.245f,0),new Vector2(.318f,0),new Vector2(.350f,-.066f),new Vector2(.250f,-.016f),-.061f);
            Fin(new Vector2(-.125f,.057f),new Vector2(-.045f,.121f),new Vector2(.010f,.105f),new Vector2(.055f,.059f),-.068f);
            Fin(new Vector2(-.165f,-.025f),new Vector2(-.120f,-.071f),new Vector2(-.065f,-.079f),new Vector2(-.086f,-.030f),-.094f);
            Fin(new Vector2(.090f,-.045f),new Vector2(.135f,-.081f),new Vector2(.170f,-.070f),new Vector2(.188f,-.027f),-.070f);
            return g.ToMesh("Ranger mounted trout");
        }

        public static Texture2D Skin()
        {
            const int w=768,h=384;var pixels=new Color[w*h];
            var back=new Color(.31f,.38f,.29f);var side=new Color(.65f,.67f,.58f);var belly=new Color(.77f,.74f,.64f);var blush=new Color(.64f,.37f,.37f);
            for(int y=0;y<h;y++)for(int x=0;x<w;x++)
            {
                float u=x/(float)(w-1),v=y/(float)(h-1),px=u*.67f-.31f,py=v*.26f-.13f;
                float light=Mathf.InverseLerp(-.085f,.085f,py);
                Color color=light<.45f?Color.Lerp(belly,side,light/.45f):Color.Lerp(side,back,(light-.45f)/.55f);
                float stripe=Mathf.Exp(-Mathf.Pow((py-.002f-.004f*Mathf.Sin(px*13f))/.016f,2))*Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.255f,-.17f,px))*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.32f,.17f,px));
                color=Color.Lerp(color,blush,stripe*.45f);
                float grain=(Mathf.PerlinNoise(u*30f+1.1f,v*19f+7.4f)-.5f)*.075f;
                pixels[y*w+x]=new Color(Mathf.Clamp01(color.r+grain),Mathf.Clamp01(color.g+grain),Mathf.Clamp01(color.b+grain),1);
            }
            void Dot(float px,float py,float rx,float ry,Color color,float opacity)
            {
                var center=UV(px,py);int x0=Mathf.Max(0,Mathf.FloorToInt((center.x-rx/.67f)*w)),x1=Mathf.Min(w-1,Mathf.CeilToInt((center.x+rx/.67f)*w));
                int y0=Mathf.Max(0,Mathf.FloorToInt((center.y-ry/.26f)*h)),y1=Mathf.Min(h-1,Mathf.CeilToInt((center.y+ry/.26f)*h));
                for(int iy=y0;iy<=y1;iy++)for(int ix=x0;ix<=x1;ix++)
                {
                    float dx=(ix/(float)(w-1)-center.x)*.67f/rx,dy=(iy/(float)(h-1)-center.y)*.26f/ry,dist=Mathf.Sqrt(dx*dx+dy*dy);
                    float a=(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.55f,1f,dist)))*opacity;if(a>0)pixels[iy*w+ix]=Color.Lerp(pixels[iy*w+ix],color,a);
                }
            }
            var random=new System.Random(7351);
            for(int i=0;i<170;i++)
            {
                float px=Mathf.Lerp(-.225f,.31f,(float)random.NextDouble()),py=Mathf.Lerp(-.035f,.10f,Mathf.Pow((float)random.NextDouble(),.72f));
                float r=Mathf.Lerp(.0012f,.0032f,(float)random.NextDouble());
                Dot(px,py,r,r*Mathf.Lerp(.65f,1.25f,(float)random.NextDouble()),new Color(.12f,.17f,.12f),Mathf.Lerp(.28f,.6f,(float)random.NextDouble()));
            }
            // A restrained gill line, mouth and eye make the small profile legible.
            for(int i=0;i<=28;i++)
            {
                float y=Mathf.Lerp(-.035f,.038f,i/28f),x=-.194f+.010f*(1-Mathf.Pow(y/.04f,2));
                Dot(x,y,.0012f,.0012f,new Color(.19f,.24f,.18f),.55f);
            }
            for(int i=0;i<=12;i++)Dot(Mathf.Lerp(-.298f,-.267f,i/12f),-.006f,.0012f,.0012f,new Color(.18f,.20f,.15f),.7f);
            Dot(-.248f,.014f,.010f,.009f,new Color(.48f,.43f,.29f),1);
            Dot(-.248f,.014f,.006f,.0055f,new Color(.055f,.065f,.047f),1);
            Dot(-.250f,.016f,.0017f,.0016f,new Color(.85f,.84f,.70f),.9f);
            var texture=new Texture2D(w,h,TextureFormat.RGBA32,true,false){name="Ranger trout skin",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Trilinear};
            texture.SetPixels(pixels);texture.Apply(true,false);return texture;
        }

        public static Material TemporaryMaterial(Texture2D skin)
        {
            var original=AssetDatabase.LoadAssetAtPath<Material>(OriginalMaterial);
            if(!original)throw new InvalidOperationException("Original trout finish is unavailable");
            var material=new Material(original){name="CL_RangerTrout"};
            material.SetTexture("_BaseMap",skin);material.SetTexture("_MainTex",skin);
            material.SetColor("_BaseColor",Color.white);material.SetColor("_Color",Color.white);
            material.SetFloat("_Metallic",.05f);material.SetFloat("_Smoothness",.35f);return material;
        }

        public static Material SavedMaterial()
        {
            var material=AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);if(material)return material;
            var skin=AssetDatabase.LoadAssetAtPath<Texture2D>(SkinPath);
            if(!skin)
            {
                var generated=Skin();try{File.WriteAllBytes(SkinPath,generated.EncodeToPNG());}finally{Object.DestroyImmediate(generated);}
                AssetDatabase.ImportAsset(SkinPath,ImportAssetOptions.ForceSynchronousImport);
                var importer=(TextureImporter)AssetImporter.GetAtPath(SkinPath);importer.wrapMode=TextureWrapMode.Clamp;importer.filterMode=FilterMode.Trilinear;
                importer.npotScale=TextureImporterNPOTScale.None;importer.mipmapEnabled=true;importer.SaveAndReimport();
                skin=AssetDatabase.LoadAssetAtPath<Texture2D>(SkinPath);
            }
            if(!skin)throw new InvalidOperationException("Trout texture is unavailable");
            material=TemporaryMaterial(skin);AssetDatabase.CreateAsset(material,MaterialPath);return material;
        }
    }
}
#endif
