#if UNITY_EDITOR
using UnityEngine;
using ProjectHollywood.Editor.WhiteParty;

namespace ProjectHollywood.Editor.FreakwoodHills
{
    /// <summary>Refines the existing jewellery cases inside their original combined footprints.</summary>
    public static class JewelleryCaseShapes
    {
        static Mesh Place(Mesh mesh, Vector3 foot, bool alongZ)
        {
            var rotation=alongZ?Quaternion.Euler(0,90,0):Quaternion.identity;
            var vertices=mesh.vertices;var normals=mesh.normals;var tangents=mesh.tangents;
            for(int i=0;i<vertices.Length;i++)
            {
                vertices[i]=foot+rotation*vertices[i];normals[i]=rotation*normals[i];
                Vector3 tangent=rotation*new Vector3(tangents[i].x,tangents[i].y,tangents[i].z);
                tangents[i]=new Vector4(tangent.x,tangent.y,tangent.z,tangents[i].w);
            }
            mesh.vertices=vertices;mesh.normals=normals;mesh.tangents=tangents;mesh.RecalculateBounds();return mesh;
        }

        public static Mesh Body(Vector3 foot,float width,float depth)
        {
            bool alongZ=depth>width;float length=Mathf.Max(width,depth),d=Mathf.Min(width,depth),gl=length-.1f,gd=d-.1f;
            var g=new PropMesh();
            g.SoftBox(new Vector3(0,.065f,0),new Vector3(length-.12f,.13f,d-.12f),.018f);
            g.SoftBox(new Vector3(0,.52f,0),new Vector3(length-.12f,.86f,d-.10f),.02f);
            g.SoftBox(new Vector3(0,.975f,0),new Vector3(length,.05f,d),.012f);
            foreach(int side in new[]{-1,1})g.SoftBox(new Vector3(side*(length*.5f-.025f),.525f,0),new Vector3(.05f,.9f,d),.014f);
            int panels=Mathf.Max(2,Mathf.RoundToInt(length/1.25f));float step=(length-.1f)/panels,panelWidth=step-.03f;
            for(int i=0;i<panels;i++)foreach(int side in new[]{-1,1})
            {
                float x=-length*.5f+.05f+(i+.5f)*step;
                g.SoftBox(new Vector3(x,.5f,side*(d*.5f-.045f)),new Vector3(panelWidth-.06f,.72f,.025f),.008f);
                foreach(int edge in new[]{-1,1})
                {
                    g.SoftBox(new Vector3(x+edge*(panelWidth*.5f-.0175f),.5f,side*(d*.5f-.012f)),new Vector3(.035f,.76f,.024f),.009f);
                    g.SoftBox(new Vector3(x,.5f+edge*.3625f,side*(d*.5f-.012f)),new Vector3(panelWidth,.035f,.024f),.009f);
                }
            }
            // All glazing supports are part of this same existing case mesh and lacquer material.
            foreach(float y in new[]{1.0125f,1.4825f})
            {
                float h=y>1.4f?.035f:.025f;
                foreach(int side in new[]{-1,1})
                {
                    g.SoftBox(new Vector3(0,y,side*((gd+.03f)*.5f-.0125f)),new Vector3(gl+.03f,h,.025f),.008f);
                    g.SoftBox(new Vector3(side*((gl+.03f)*.5f-.0125f),y,0),new Vector3(.025f,h,gd-.02f),.008f);
                }
            }
            int bays=Mathf.Max(2,Mathf.RoundToInt(length/1.6f));
            for(int i=0;i<=bays;i++)foreach(int side in new[]{-1,1})
                g.SoftBox(new Vector3(-gl*.5f+.01f+i*(gl-.02f)/bays,1.25f,side*(gd*.5f-.01f)),new Vector3(.02f,.46f,.02f),.006f);
            return Place(g.ToMesh("Jewellery framed lacquer case"),foot,alongZ);
        }

        public static Mesh Glass(Vector3 foot,float width,float depth)
        {
            bool alongZ=depth>width;float length=Mathf.Max(width,depth),d=Mathf.Min(width,depth),gl=length-.1f,gd=d-.1f;
            var g=new PropMesh();
            g.SoftBox(new Vector3(0,1.4935f,0),new Vector3(gl-.005f,.013f,gd-.005f),.003f);
            int bays=Mathf.Max(2,Mathf.RoundToInt(length/1.6f));float bay=(gl-.02f)/bays;
            for(int i=0;i<bays;i++)foreach(int side in new[]{-1,1})
                g.SoftBox(new Vector3(-gl*.5f+.01f+(i+.5f)*bay,1.25f,side*(gd*.5f-.0045f)),new Vector3(bay-.02f,.45f,.009f),.002f);
            foreach(int side in new[]{-1,1})
                g.SoftBox(new Vector3(side*(gl*.5f-.0045f),1.25f,0),new Vector3(.009f,.45f,gd-.04f),.002f);
            return Place(g.ToMesh("Jewellery fitted glass panes"),foot,alongZ);
        }

        public static Mesh Gem(Vector3 foot,float scale)
        {
            // The oval cut preserves the original six-sided stone's world-space bounding box.
            const int sides=12;var g=new PropMesh();
            Vector3[] Ring(float radius,float height,float offset)
            {
                var points=new Vector3[sides];
                for(int i=0;i<sides;i++)
                {
                    float a=(i+offset)*Mathf.PI*2/sides;
                    points[i]=foot+new Vector3(Mathf.Cos(a)*radius,height,Mathf.Sin(a)*radius*.8660254f)*scale;
                }
                return points;
            }
            var rows=new[]{Ring(.235f,.15f,.5f),Ring(.45f,.315f,0),Ring(.45f,.3333333f,0),Ring(.2833333f,.475f,.5f),Ring(.1916667f,.55f,0)};
            void Face(Vector3 a,Vector3 b,Vector3 c)
            {
                Vector3 direction=(a+b+c)/3-(foot+Vector3.up*(.27f*scale));
                if(Vector3.Dot(Vector3.Cross(b-a,c-a),direction)<0)g.Triangle(a,c,b);else g.Triangle(a,b,c);
            }
            for(int i=0;i<sides;i++)
            {
                int next=(i+1)%sides;
                Face(foot,rows[0][next],rows[0][i]);
                for(int r=0;r<rows.Length-1;r++)
                {
                    Face(rows[r][i],rows[r][next],rows[r+1][i]);
                    Face(rows[r][next],rows[r+1][next],rows[r+1][i]);
                }
                Face(foot+Vector3.up*(.55f*scale),rows[rows.Length-1][i],rows[rows.Length-1][next]);
            }
            return g.ToMesh("Oval cut gemstone facets");
        }

        public static void Append(Geo target,Mesh mesh)
        {
            try
            {
                var v=mesh.vertices;var n=mesh.normals;var uv=mesh.uv;var t=mesh.triangles;
                for(int i=0;i<t.Length;i+=3)
                {
                    int a=t[i],b=t[i+1],c=t[i+2];
                    target.TriSmoothUV(v[a],v[b],v[c],n[a],n[b],n[c],uv[a],uv[b],uv[c]);
                }
            }
            finally{Object.DestroyImmediate(mesh);}
        }
    }
}
#endif
