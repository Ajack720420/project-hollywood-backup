#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
using ProjectHollywood.Editor.FreakwoodHills;
using ProjectHollywood.Editor.WhiteParty;

namespace ProjectHollywood.Editor.CristalLake
{
    /// <summary>Cast-iron housing for the ranger station's existing glowing wood stove.</summary>
    public static class RangerStoveShapes
    {
        public const string FireShaderPath="Assets/_Project/Shaders/RangerStoveFlame.shader";
        public const string FireMaterialPath="Assets/_Project/CristalLake/Generated/Materials/CL_RangerStoveFire.mat";
        public static Mesh Stove(Vector3 foot)
        {
            var g=new PropMesh();
            // Recess the firebox behind its face so the existing ember panel remains visible.
            g.SoftBox(foot+new Vector3(-.035f,.38f,0),new Vector3(.55f,.56f,.52f),.025f);
            g.SoftBox(foot+new Vector3(.275f,.1525f,0),new Vector3(.07f,.105f,.52f),.009f);
            g.SoftBox(foot+new Vector3(.275f,.5575f,0),new Vector3(.07f,.205f,.52f),.009f);
            foreach(int side in new[]{-1,1})
            {
                g.SoftBox(foot+new Vector3(.275f,.33f,side*.195f),new Vector3(.07f,.25f,.13f),.009f);
                g.SoftBox(foot+new Vector3(.317f,.33f,side*.148f),new Vector3(.026f,.25f,.036f),.006f);
                g.SoftBox(foot+new Vector3(.317f,.33f+side*.115f,0),new Vector3(.026f,.025f,.26f),.006f);
                // Formed seams on the cast body, still inside the existing stove footprint.
                g.SoftBox(foot+new Vector3(-.045f,.38f,side*.251f),new Vector3(.49f,.46f,.018f),.006f);
            }
            // The existing little ember rectangle stays unobstructed behind this door rim.
            g.SoftBox(foot+new Vector3(.329f,.33f,.205f),new Vector3(.03f,.08f,.032f),.006f);
            g.SoftBox(foot+new Vector3(.344f,.33f,.188f),new Vector3(.012f,.016f,.08f),.004f);
            // Crossed, dark fuel inside the existing fire opening, not separate scene props.
            g.Rod(foot+new Vector3(.323f,.264f,-.105f),foot+new Vector3(.323f,.287f,.105f),.008f,sides:8);
            g.Rod(foot+new Vector3(.323f,.287f,-.078f),foot+new Vector3(.323f,.257f,.090f),.007f,sides:8);
            g.SoftBox(foot+new Vector3(0,.67f,0),new Vector3(.7f,.04f,.6f),.012f);
            foreach(int x in new[]{-1,1})foreach(int z in new[]{-1,1})
                g.SoftBox(foot+new Vector3(x*.25f,.05f,z*.2f),new Vector3(.07f,.1f,.07f),.012f);
            return g.ToMesh("Ranger cast-iron stove");
        }

        public static Mesh Fire(Vector3 foot)
        {
            var g=new Geo(1);
            // One bounded surface lets the fire's color and flicker animate behind the existing door.
            Vector3 P(float z,float y)=>foot+new Vector3(.3144f,y,z);
            g.QuadUV(P(-.13f,.25f),P(.13f,.25f),P(.13f,.39f),P(-.13f,.39f),Vector2.zero,Vector2.right,Vector2.one,Vector2.up,Vector3.right);
            return g.ToMesh("Ranger stove fire");
        }

        public static Material FireMaterial()
        {
            var material=AssetDatabase.LoadAssetAtPath<Material>(FireMaterialPath);
            if(!material)
            {
                var shader=AssetDatabase.LoadAssetAtPath<Shader>(FireShaderPath);
                if(!shader || !shader.isSupported)throw new System.InvalidOperationException("Ranger stove fire shader is unavailable");
                material=new Material(shader){name="CL_RangerStoveFire"};AssetDatabase.CreateAsset(material,FireMaterialPath);
            }
            return material;
        }

        public static void Append(Geo target,Mesh mesh)
        {
            try{target.AppendIndexed(mesh);}finally{Object.DestroyImmediate(mesh);}
        }
    }
}
#endif
