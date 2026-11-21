#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
using ProjectHollywood.Editor.WhiteParty;

namespace ProjectHollywood.Editor.AfterParty
{
    /// <summary>Detailed shapes for the existing After-Party speaker stacks.</summary>
    public static class AfterPartySpeakerShapes
    {
        public const string CabinetPath="Assets/_Project/Art/PropModels/Meshes/Refined_AP_speaker_cabinet.asset";
        public const string WooferPath="Assets/_Project/Art/PropModels/Meshes/AP_Woofer.asset";

        public static Mesh Cabinet()
        {
            var g=new PropMesh();
            // Recessed enclosure and front baffle, surrounded by formed protective rails.
            g.SoftBox(new Vector3(0,0,.02f),new Vector3(.94f,1.02f,.76f),.026f);
            g.SoftBox(new Vector3(0,0,-.38f),new Vector3(.93f,.99f,.04f),.012f);
            foreach(int sign in new[]{-1,1})
            {
                g.SoftBox(new Vector3(0,sign*.515f,0),new Vector3(.96f,.05f,.8f),.015f);
                // The gap in each side rail is the recessed grip in the original cabinet volume.
                foreach(int vertical in new[]{-1,1})
                    g.SoftBox(new Vector3(sign*.48f,vertical*.32f,0),new Vector3(.04f,.44f,.8f),.012f);
                foreach(int depth in new[]{-1,1})
                    g.SoftBox(new Vector3(sign*.48f,0,depth*.28f),new Vector3(.04f,.2f,.24f),.012f);
                g.SoftBox(new Vector3(sign*.435f,0,-.392f),new Vector3(.035f,.96f,.016f),.006f);
            }
            return g.ToMesh("Refined_AP_speaker_cabinet");
        }

        public static Mesh Woofer()
        {
            var g=new PropMesh();
            // Outside-to-centre profile: mounting flange, rolled surround, recessed cone and dust cap.
            var profile=new[]{
                new Vector2(.24f,0),new Vector2(.24f,.062f),new Vector2(.235f,.070f),
                new Vector2(.220f,.070f),new Vector2(.214f,.064f),new Vector2(.208f,.068f),
                new Vector2(.202f,.078f),new Vector2(.190f,.080f),new Vector2(.180f,.073f),
                new Vector2(.173f,.060f),new Vector2(.160f,.052f),new Vector2(.080f,.036f),
                new Vector2(.065f,.037f),new Vector2(.058f,.050f),new Vector2(.048f,.060f),
                new Vector2(.034f,.065f),new Vector2(0,.066f)
            };
            // The originals overlap by four centimetres; keep both drivers inside the cabinet with a clear gap.
            for(int i=0;i<profile.Length;i++)profile[i].x*=.9f;
            g.Lathe(Vector3.zero,profile,32);
            for(int i=0;i<8;i++)
            {
                float a=(i+.5f)*Mathf.PI*2/8;var at=new Vector3(Mathf.Cos(a)*.2052f,0,Mathf.Sin(a)*.2052f);
                g.Lathe(at,new[]{new Vector2(0,.070f),new Vector2(.0054f,.070f),new Vector2(.0063f,.073f),
                    new Vector2(.0063f,.077f),new Vector2(.0054f,.079f),new Vector2(0,.079f)},8);
            }
            return g.ToMesh("AP_Woofer");
        }

        public static Mesh CabinetAsset()
        {
            var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(CabinetPath);
            if(!mesh){mesh=Cabinet();AssetDatabase.CreateAsset(mesh,CabinetPath);}
            return mesh;
        }

        public static Mesh WooferAsset()
        {
            var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(WooferPath);
            if(!mesh){mesh=Woofer();AssetDatabase.CreateAsset(mesh,WooferPath);}
            else if(mesh.vertexCount<200)
            {
                var updated=Woofer();try{EditorUtility.CopySerialized(updated,mesh);EditorUtility.SetDirty(mesh);}
                finally{Object.DestroyImmediate(updated);}
            }
            return mesh;
        }
    }
}
#endif
