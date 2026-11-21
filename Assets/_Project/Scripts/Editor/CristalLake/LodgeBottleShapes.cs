#if UNITY_EDITOR
using ProjectHollywood.Editor.FreakwoodHills;
using ProjectHollywood.Editor.WhiteParty;
using UnityEngine;

namespace ProjectHollywood.Editor.CristalLake
{
    /// <summary>Shaped versions of the lodge bar's existing bottles.</summary>
    public static class LodgeBottleShapes
    {
        public static Mesh Bottle(Vector3 foot,float radius,float height,int kind)
        {
            float shoulder=kind==1?.72f:kind==2?.62f:kind==3?.66f:.69f;
            float neck=radius*(kind==1?.38f:kind==3?.36f:.34f);
            var profile=new[]{
                new Vector2(0,0),new Vector2(radius*.78f,0),new Vector2(radius*.96f,height*.018f),
                new Vector2(radius,height*.055f),new Vector2(radius,height*(shoulder-.07f)),
                new Vector2(radius*.97f,height*shoulder),new Vector2(radius*.80f,height*(shoulder+.05f)),
                new Vector2(neck*1.12f,height*(shoulder+.14f)),new Vector2(neck,height*(shoulder+.17f)),
                new Vector2(neck,height*.935f),new Vector2(neck*1.15f,height*.94f),
                new Vector2(neck*1.15f,height*.985f),new Vector2(neck,height),new Vector2(0,height)};
            var g=new PropMesh();g.Lathe(foot,profile,12);return g.ToMesh("Lodge bar bottle");
        }

        public static void Append(Geo target,Vector3 foot,float radius,float height,int kind)
        {
            var mesh=Bottle(foot,radius,height,kind);
            try{target.AppendIndexed(mesh);}finally{Object.DestroyImmediate(mesh);}
        }
    }
}
#endif
