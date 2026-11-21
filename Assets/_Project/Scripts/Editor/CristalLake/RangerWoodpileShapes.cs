#if UNITY_EDITOR
using ProjectHollywood.Editor.FreakwoodHills;
using UnityEngine;

namespace ProjectHollywood.Editor.CristalLake
{
    /// <summary>Reuses the ranger station's nine logs, with bark and sawn ends.</summary>
    public static class RangerWoodpileShapes
    {
        public static Mesh[] Parts(Vector3 pile)
        {
            var bark=new Geo(1f);var grain=new Geo(1f);var dark=new Geo(1f);
            const int sides=10;var centres=new Vector3[9];var radii=new float[9];
            for(int k=0;k<9;k++)
            {
                int row=k/4,i=k%4;
                float radius=.057f+(k%4)*.0018f,halfLength=.198f+(k%5)*.003f;
                float x=-.21f+i*.14f+row*.07f,y=radius;
                if(row>0)
                {
                    y=0;
                    for(int j=(row-1)*4;j<row*4;j++)
                    {
                        float dx=Mathf.Abs(x-centres[j].x),sum=radius+radii[j];
                        if(dx<sum)y=Mathf.Max(y,centres[j].y+Mathf.Sqrt(sum*sum-dx*dx)-.0005f);
                    }
                    if(y==0)throw new System.InvalidOperationException("Woodpile log has no support");
                }
                centres[k]=new Vector3(x,y,0);radii[k]=radius;var centre=pile+centres[k];
                float twist=k*.71f;
                for(int j=0;j<sides;j++)
                {
                    float a=twist+Mathf.PI*2f*j/sides,b=twist+Mathf.PI*2f*(j+1)/sides;
                    var d0=new Vector3(Mathf.Cos(a),Mathf.Sin(a),0);var d1=new Vector3(Mathf.Cos(b),Mathf.Sin(b),0);
                    Vector3 P(Vector3 d,float z,float r)=>centre+d*r+Vector3.forward*z;
                    bark.QuadUV(P(d0,-halfLength,radius),P(d1,-halfLength,radius),P(d1,halfLength,radius),P(d0,halfLength,radius),
                        new Vector2(j/(float)sides,0),new Vector2((j+1f)/sides,0),new Vector2((j+1f)/sides,1),new Vector2(j/(float)sides,1),(d0+d1).normalized);
                    foreach(int end in new[]{-1,1})
                    {
                        float z=end*halfLength;var normal=Vector3.forward*end;var c=centre+Vector3.forward*z;
                        grain.Tri(c,P(d0,z,radius*.86f),P(d1,z,radius*.86f),normal);
                        dark.Quad(P(d0,z,radius*.86f),P(d0,z,radius),P(d1,z,radius),P(d1,z,radius*.86f),normal);
                        dark.Tri(c+normal*.0005f,P(d0,z+end*.0005f,radius*.13f),P(d1,z+end*.0005f,radius*.13f),normal);
                    }
                }
            }
            return new[]{bark.ToMesh("Ranger woodpile bark"),grain.ToMesh("Ranger woodpile cut ends"),dark.ToMesh("Ranger woodpile end details")};
        }
    }
}
#endif
