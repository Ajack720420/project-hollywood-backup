#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;
using M = ProjectHollywood.Editor.ModelKit;
using C = ProjectHollywood.Editor.Expansion.CommercialItemModels;
using K = ProjectHollywood.Editor.Expansion.ExpansionKit;

namespace ProjectHollywood.Editor.Expansion
{
    // Furnish the existing seating pockets, with explicit solid table collision and
    // additional walking approaches. Existing architecture and network objects stay intact.
    public static class ClubAtmospherePass
    {
        public const string Output="Recordings/ClubAtmosphere_2026-10-21";
        const string Art="Assets/_Project/ClubAccess20261021";
        const string RootName="After Hours — lounges and atmosphere";
        static Transform club,frame,root;
        static Material brass,graphite,stone,walnut,paper,glass,glow,teal,acoustic;
        static readonly Dictionary<string,Mesh> meshes=new Dictionary<string,Mesh>();
        static readonly List<string> notes=new List<string>();
        static readonly (string name,Vector3 p,int anchor,Vector3 approach)[] Tables={
            ("North lounge",new Vector3(-83.5f,-10.04f,33.285f),12,new Vector3(-82.2f,-9.99f,33.285f)),
            ("South lounge",new Vector3(-83.9f,-10.04f,-8.46f),13,new Vector3(-82.6f,-9.99f,-8.46f)),
            ("South dance booth",new Vector3(-93.6f,-10.99f,.02f),15,new Vector3(-93.6f,-10.94f,1.32f)),
            ("North dance booth",new Vector3(-93.5f,-10.99f,24.65f),14,new Vector3(-93.5f,-10.94f,23.35f)),
            ("Inner south booth",new Vector3(-81,-10.99f,5.5f),15,new Vector3(-81,-10.94f,4.2f)),
            ("Outer south booth",new Vector3(-81,-10.99f,.02f),15,new Vector3(-81,-10.94f,1.32f)),
            ("Entrance lounge",new Vector3(-63.4f,-9.95f,23.85f),5,new Vector3(-63.4f,-9.90f,22.6f)),
        };

        // Full district probes found no floor beyond these perimeter apertures.
        // The supported internal doorway at 4038 remains open.
        static readonly (int id,Vector3 p,Vector3 outward)[] Perimeter={
            (4031,new Vector3(-93.49f,-10.99f,27.21f),Vector3.forward),
            (4034,new Vector3(-93.49f,-10.99f,-2.89f),Vector3.back),
            (4032,new Vector3(-66.54f,-9.95f,2.61f),Vector3.right),
            (4033,new Vector3(-53.89f,-9.85f,18.09f),Vector3.back),
            (4035,new Vector3(-58.56f,-9.95f,12.2f),Vector3.right),
            (4037,new Vector3(-63.49f,-9.95f,7.23f),Vector3.back),
        };

        public static void Apply()
        {
            Directory.CreateDirectory(Output);notes.Clear();meshes.Clear();
            var scene=EditorSceneManager.OpenScene(ClubAccessReview.ScenePath,OpenSceneMode.Single);
            club=scene.GetRootGameObjects().Single(g=>g.name==ClubPass.RootName).transform;
            frame=scene.GetRootGameObjects().Single(g=>g.name==ExpansionMansion.RootName).transform.Find("Recovered mansion pieces (source frame)");
            if((club.TransformPoint(Vector3.one)-frame.TransformPoint(Vector3.one)).sqrMagnitude>.00001f)
                throw new InvalidOperationException("Club and mansion source frames differ");
            if(club.Find(RootName))Object.DestroyImmediate(club.Find(RootName).gameObject);
            root=K.Group(club,RootName);Physics.SyncTransforms();
            AssetDatabase.StartAssetEditing();
            try
            {
                Materials();
                for(int i=0;i<Tables.Length;i++)
                {
                    var entry=Tables[i];var p=FloorUnder(entry.p);
                    if(!ProjectHollywood.Gameplay.GameplayPhysics.CanOccupy(frame.TransformPoint(p)+Vector3.up*.04f,1.8f,.38f,null))
                        throw new InvalidOperationException("Table location overlaps existing furniture: "+entry.name);
                    var furniture=C.Group(root,entry.name+" — cocktail table",p);
                    Table(furniture,i);C.Merge(furniture,"AH3_Table_"+i);
                    // Keep collision independent of visual batching: a closed lathed profile
                    // follows the broad foot, narrow stem and stone top of the actual table.
                    var obstacle=K.Group(root,entry.name+" solid cocktail table");obstacle.localPosition=p;
                    obstacle.gameObject.AddComponent<MeshCollider>().sharedMesh=Cached("AH3_TableCollision",()=>M.Lathe("AH3_TableCollision",new[]{
                        new Vector2(0,0),new Vector2(.27f,0),new Vector2(.27f,.04f),new Vector2(.045f,.06f),
                        new Vector2(.045f,.49f),new Vector2(.47f,.49f),new Vector2(.48f,.515f),new Vector2(.47f,.56f),new Vector2(0,.56f)},32));
                    Pendant(p,i);
                    notes.Add(entry.name+" table source position "+p.ToString("F3"));
                }
                WallArt(new Vector3(-83.5f,-7.45f,35.09f),180,"NORTH LOUNGE",0);
                WallArt(new Vector3(-83.9f,-7.45f,-10.77f),0,"SOUTH LOUNGE",1);
                Portal();
                PerimeterPanels();
                FinishLighting();
                C.BakeLabelsScoped("AfterHoursAtmosphere_",root);
            }
            finally {AssetDatabase.StopAssetEditing();}
            foreach(var t in root.GetComponentsInChildren<Transform>())t.gameObject.isStatic=true;
            if(root.GetComponentsInChildren<Collider>(true).Length!=Tables.Length+Perimeter.Length)
                throw new InvalidOperationException("Expected seven table colliders and six solid perimeter backers");
            Physics.SyncTransforms();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();
            notes.Add("Seven solid cocktail tables and matching pendants, two framed lounge artworks, a softened dance floor, illuminated portal edges and six closed perimeter voids");
            File.WriteAllLines(Output+"/changes.txt",notes);
            Debug.Log("[ClubAtmosphere] "+string.Join("; ",notes));
        }

        static Material Load(string name)=>AssetDatabase.LoadAssetAtPath<Material>(Art+"/Materials/"+name+".mat")
            ??throw new InvalidOperationException("Missing club material: "+name);
        static void Materials()
        {
            brass=Load("Club brushed champagne");graphite=Load("Hospitality_satin graphite");
            stone=Load("Club honed dark stone");walnut=Load("Hospitality_smoked walnut");
            paper=Load("Hospitality_warm paper");glass=Load("Hospitality_smoked glass");teal=Load("Club teal diffuser");
            string path=Art+"/Materials/Atmosphere soft amber diffuser.mat";
            glow=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!glow){glow=new Material(Shader.Find("Universal Render Pipeline/Unlit"));AssetDatabase.CreateAsset(glow,path);}
            glow.SetColor("_BaseColor",new Color(1.12f,.72f,.34f));glow.enableInstancing=true;EditorUtility.SetDirty(glow);
            path=Art+"/Materials/Atmosphere acoustic plum.mat";
            acoustic=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!acoustic){acoustic=new Material(Shader.Find("Universal Render Pipeline/Lit"));AssetDatabase.CreateAsset(acoustic,path);}
            acoustic.SetColor("_BaseColor",new Color(.16f,.075f,.10f));acoustic.SetFloat("_Smoothness",.12f);
            acoustic.enableInstancing=true;EditorUtility.SetDirty(acoustic);
            path=Art+"/Materials/Atmosphere honed dance tile.mat";
            var floor=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!floor){floor=new Material(Load("AfterHours_MI_MarbleTile_1"));AssetDatabase.CreateAsset(floor,path);}
            floor.SetColor("_BaseColor",new Color(.6f,.6f,.68f));floor.SetFloat("_BumpScale",.22f);floor.SetFloat("_Smoothness",.2f);
            floor.SetFloat("_SpecularHighlights",0);floor.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");EditorUtility.SetDirty(floor);
            var pieces=club.Find("Club pieces (source frame)");
            foreach(int id in new[]{4056,4059,4062})
            {
                var r=pieces.Cast<Transform>().Single(t=>t.name.Contains("_"+id+"__")).GetComponent<MeshRenderer>();
                var mats=r.sharedMaterials;for(int k=0;k<mats.Length;k++)if((mats[k]&&mats[k].name.Contains("MarbleTile"))||mats[k]==floor)mats[k]=floor;
                r.sharedMaterials=mats;
            }
        }
        static Mesh Cached(string key,Func<Mesh> make)
        {if(!meshes.TryGetValue(key,out var m))meshes[key]=m=make();return m;}
        static GameObject Box(Transform parent,string name,Vector3 p,Vector3 size,Material m,float radius=.006f,Vector3? euler=null)
        {
            string key=$"AH3_Box_{size.x:F3}_{size.y:F3}_{size.z:F3}_{radius:F3}";
            return M.Part(parent,name,Cached(key,()=>M.RoundedBox(key,size,radius,2)),m,p,euler);
        }
        static GameObject Rod(Transform parent,string name,Vector3 p,float radius,float length,Material m,Vector3? euler=null)
        {
            string key=$"AH3_Rod_{radius:F3}_{length:F3}";
            return M.Part(parent,name,Cached(key,()=>M.Rod(key,radius,length,16)),m,p,euler);
        }
        static GameObject Lathe(Transform parent,string name,string key,Vector3 p,Vector2[] profile,Material m,int sides=32)
            =>M.Part(parent,name,Cached(key,()=>M.Lathe(key,profile,sides)),m,p);
        static Vector3 FloorUnder(Vector3 p)
        {
            var ray=new Ray(frame.TransformPoint(new Vector3(p.x,-8,p.z)),Vector3.down);
            var h=Physics.RaycastAll(ray,4,~0,QueryTriggerInteraction.Ignore)
                .Where(hit=>hit.collider.enabled&&hit.collider.transform.IsChildOf(club)&&hit.normal.y>.95f)
                .OrderBy(hit=>hit.distance).FirstOrDefault();
            if(!h.collider)throw new InvalidOperationException("No club floor below table "+p);
            var floor=frame.InverseTransformPoint(h.point);
            if(Mathf.Abs(floor.y-p.y)>.15f)throw new InvalidOperationException("Unexpected floor height below table "+p+": "+floor);
            return floor+Vector3.up*.006f;
        }

        static void Table(Transform g,int index)
        {
            Lathe(g,"Weighted bronze pedestal","AH3_TablePedestal",Vector3.zero,new[]{new Vector2(0,0),new Vector2(.25f,0),
                new Vector2(.27f,.012f),new Vector2(.27f,.034f),new Vector2(.23f,.05f),new Vector2(.048f,.07f),new Vector2(.036f,.1f),
                new Vector2(.036f,.48f),new Vector2(.19f,.495f),new Vector2(0,.495f)},brass);
            Lathe(g,"Honed stone table top","AH3_TableTop",Vector3.zero,new[]{new Vector2(0,.49f),new Vector2(.46f,.49f),
                new Vector2(.48f,.515f),new Vector2(.48f,.54f),new Vector2(.46f,.56f),new Vector2(0,.56f)},stone,48);
            Lathe(g,"Thin bronze table rim","AH3_TableRim",Vector3.zero,new[]{new Vector2(.474f,.514f),new Vector2(.482f,.514f),
                new Vector2(.482f,.528f),new Vector2(.474f,.528f)},brass,48);
            // A small enclosed table lamp, placed above the solid table surface.
            var at=new Vector3(0,.563f,-.08f);
            Rod(g,"Lamp base",at+Vector3.up*.012f,.07f,.024f,brass);
            Lathe(g,"Frosted amber lamp","AH3_TableLamp",at,new[]{new Vector2(0,.025f),new Vector2(.045f,.025f),
                new Vector2(.047f,.14f),new Vector2(.04f,.165f),new Vector2(0,.17f)},glow,24);
            Rod(g,"Lamp crown",at+Vector3.up*.174f,.05f,.014f,brass);
            for(int k=0;k<4;k++)
            {float a=k*Mathf.PI*.5f;Rod(g,"Lamp bronze cage",at+new Vector3(Mathf.Cos(a)*.048f,.097f,Mathf.Sin(a)*.048f),.0035f,.15f,brass);}
            K.Light(g,"Table lamp warm pool",at+Vector3.up*.14f,new Color(1,.79f,.57f),.32f,1.9f);
            for(int k=0;k<2;k++)
            {
                var p=new Vector3(k==0?-.21f:.21f,.563f,.1f);
                Rod(g,"Drink coaster",p,.061f,.006f,brass);
                Lathe(g,"Short cocktail glass","AH3_TableGlass",p+Vector3.up*.004f,new[]{new Vector2(0,0),new Vector2(.033f,0),
                    new Vector2(.037f,.095f),new Vector2(.033f,.095f),new Vector2(.03f,.012f),new Vector2(0,.012f)},glass,24);
            }
            Box(g,"Folded linen napkin",new Vector3(.05f,.565f,.24f),new Vector3(.12f,.006f,.085f),paper,.002f,new Vector3(0,-12,0));
        }

        static void Pendant(Vector3 floor,int index)
        {
            var g=C.Group(root,"Warm pendant "+index,new Vector3(floor.x,floor.y+3.15f,floor.z));
            Lathe(g,"Graphite drum shade","AH3_DrumShade",Vector3.zero,new[]{new Vector2(.32f,-.08f),new Vector2(.36f,-.08f),
                new Vector2(.36f,.14f),new Vector2(.24f,.21f),new Vector2(.22f,.21f),new Vector2(.31f,.11f),new Vector2(.32f,-.08f)},graphite,40);
            Lathe(g,"Warm pendant underside","AH3_DrumDiffuser",Vector3.zero,new[]{new Vector2(0,-.087f),new Vector2(.318f,-.087f),
                new Vector2(.318f,-.082f),new Vector2(0,-.082f)},glow,40);
            float ceiling=floor.y<-10.5f?-5.53f:-5.25f;
            float cable=Mathf.Max(.15f,ceiling-(floor.y+3.36f));
            Rod(g,"Pendant suspension",new Vector3(0,.21f+cable*.5f,0),.007f,cable,brass);
            var l=K.Light(g,"Pendant soft downlight",new Vector3(0,-.09f,0),new Color(1,.81f,.64f),24,5,LightType.Spot,false,108);
            l.renderMode=LightRenderMode.ForcePixel;
            K.Light(g,"Pendant seating fill",new Vector3(0,-.5f,0),new Color(1,.82f,.68f),3.3f,4.1f);
            C.Merge(g,"AH3_Pendant_"+index);
        }
        static void WallArt(Vector3 p,float yaw,string title,int index)
        {
            var g=C.Group(root,title+" framed soundwave artwork",p,yaw);
            Box(g,"Velvet acoustic panel",Vector3.zero,new Vector3(4.4f,1.7f,.055f),graphite,.025f);
            foreach(int side in new[]{-1,1})
            {
                Box(g,"Brushed brass frame side",new Vector3(side*2.2f,0,.02f),new Vector3(.022f,1.73f,.025f),brass);
                Box(g,"Brushed brass frame edge",new Vector3(0,side*.85f,.02f),new Vector3(4.42f,.022f,.025f),brass);
            }
            var arc=Cached("AH3_SoundArtArc",()=>M.Arc("AH3_SoundArtArc",.57f,.009f,30,330,56,6));
            for(int k=-1;k<=1;k++)
                M.Part(g,"Interlocking soundwave arc",arc,brass,new Vector3(k*1.12f,-.1f,.045f),new Vector3(0,0,k*180));
            Box(g,"Quiet teal artwork underline",new Vector3(0,-.72f,.04f),new Vector3(2.1f,.008f,.008f),teal,.002f);
            var text=C.Group(root,title+" lettering",p,yaw);C.Text(text,title,new Vector3(0,.65f,.047f),2.1f,.13f,new Color(.78f,.65f,.43f));
            K.Light(g,"Artwork warm wash",new Vector3(0,.7f,.8f),new Color(1,.83f,.67f),3.6f,3.2f);
            C.Merge(g,"AH3_Art_"+index);
        }
        static void Portal()
        {
            var g=K.Group(root,"Entrance portal light edges");
            foreach(float x in new[]{-45.36f,-42.24f})
            {
                Box(g,"Portal graphite jamb",new Vector3(x,-8.33f,27.07f),new Vector3(.12f,3.05f,.14f),graphite,.008f);
                Box(g,"Portal bronze edge",new Vector3(x,-8.33f,27.146f),new Vector3(.05f,3.02f,.012f),brass,.003f);
                Box(g,"Portal amber edge",new Vector3(x,-8.33f,27.155f),new Vector3(.014f,2.88f,.008f),glow,.002f);
            }
            C.Merge(g,"AH3_Portal");
        }
        static void FinishLighting()
        {
            var prior=club.Find("After Hours — entrance, stage and architectural lighting");
            foreach(var l in prior.GetComponentsInChildren<Light>())
            {
                if(l.name=="Dance floor soft violet")l.intensity=75;
                if(l.name=="Lounge warm downlight")l.intensity=42;
                if(l.name=="Warm entrance downlight")l.intensity=42;
            }
            foreach(var r in prior.GetComponentsInChildren<MeshRenderer>())
                if(r.name=="Entrance warm light line")r.sharedMaterial=glow;
            notes.Add("Local honed dance tile removes the harsh icy specular highlight; warm pendants reveal the booth seating");
        }

        static void PerimeterPanels()
        {
            foreach(var edge in Perimeter)
            {
                var panel=C.Group(root,"Solid perimeter backer "+edge.id,edge.p+edge.outward*.035f);
                panel.localRotation=Quaternion.LookRotation(-edge.outward,Vector3.up);
                Box(panel,"Walnut aperture backing",new Vector3(0,1.68f,-.08f),new Vector3(3.16f,3.36f,.16f),walnut,.005f);
                for(int k=-3;k<=3;k++)
                    Box(panel,"Acoustic felt channel",new Vector3(k*.44f,1.68f,.008f),new Vector3(.395f,3.23f,.022f),acoustic,.009f);
                foreach(int side in new[]{-1,1})
                    Box(panel,"Walnut inset stile",new Vector3(side*1.56f,1.68f,.016f),new Vector3(.055f,3.36f,.035f),walnut);
                var collider=panel.gameObject.AddComponent<BoxCollider>();
                collider.center=new Vector3(0,1.68f,-.08f);collider.size=new Vector3(3.16f,3.36f,.16f);
                C.Merge(panel,"AH3_Boundary_"+edge.id);
                notes.Add("Closed unsupported perimeter aperture "+edge.id+" with solid walnut and acoustic felt backing");
            }
        }

        [Serializable] public class BoundaryReport
        {
            public bool passed;public int checks;public int[] sealedOpeningIds;
            public List<string> failures=new List<string>();
        }
        static void ValidateBoundaries(string label)
        {
            var scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            var venue=scene.GetRootGameObjects().Single(g=>g.name==ClubPass.RootName).transform.Find(RootName);
            Physics.SyncTransforms();var report=new BoundaryReport{sealedOpeningIds=Perimeter.Select(p=>p.id).ToArray()};
            foreach(var edge in Perimeter)
            {
                var panel=venue.Find("Solid perimeter backer "+edge.id);var collider=panel?panel.GetComponent<BoxCollider>():null;
                if(!collider||!collider.enabled||collider.isTrigger){report.failures.Add("Missing solid boundary "+edge.id);continue;}
                // Target each backer directly; a nearby chair cannot mask a missing wall.
                foreach(float x in new[]{-1.48f,-.98f,-.49f,0,.49f,.98f,1.48f})foreach(float y in new[]{.12f,.9f,1.7f})
                {
                    report.checks++;
                    var ray=new Ray(panel.TransformPoint(new Vector3(x,y,.65f)),-panel.forward);
                    if(!collider.Raycast(ray,out var hit,.85f)||Vector3.Dot(hit.normal,panel.forward)<.98f)
                        report.failures.Add($"Perimeter gap {edge.id}, x={x:F2}, y={y:F2}");
                }
            }
            report.passed=report.checks==126&&report.failures.Count==0;
            File.WriteAllText(Output+"/"+label+"_boundaries.json",JsonUtility.ToJson(report,true));
            if(!report.passed)throw new InvalidOperationException("Boundary validation failed: "+string.Join("; ",report.failures));
            Debug.Log("[ClubBoundary] "+label+": "+report.checks+" solid perimeter coverage checks passed");
        }

        static void ConfigureReview()
        {
            ClubAccessReview.Output=Output;
            ClubAccessReview.ExtraStops=Tables.Select(t=>(t.name+" table approach",t.approach,t.anchor)).ToArray();
        }
        public static void CaptureAndValidate()
        {
            ConfigureReview();ClubAccessReview.ReviewAfter();ValidateBoundaries("focused");
            ClubAccessReview.Shot("after_north_lounge",new Vector3(-79.4f,-8.35f,30),new Vector3(-83.5f,-8.7f,33.3f),76);
            ClubAccessReview.Shot("after_south_booth",new Vector3(-96.6f,-9.28f,3.6f),new Vector3(-93.6f,-10,.02f),74);
            ClubAccessReview.Shot("after_entrance_lounge",new Vector3(-66,-8.3f,19.7f),new Vector3(-63.4f,-8.9f,24),74);
        }
        public static void ValidateMaster()
        {ConfigureReview();ClubAccessReview.ValidateSavedCollision();ValidateBoundaries("master");}

        public static void InspectOpenings()
        {
            Directory.CreateDirectory(Output);
            var scene=EditorSceneManager.OpenScene("Assets/_Project/ClubAccess20261021/ClubCollision.unity",OpenSceneMode.Single);
            frame=scene.GetRootGameObjects().Single(g=>g.name==ExpansionMansion.RootName).transform.Find("Recovered mansion pieces (source frame)");
            Physics.SyncTransforms();var lines=new List<string>();
            foreach(var (id,p,direction) in new[]{
                (4031,new Vector3(-93.49f,-10.99f,27.21f),Vector3.forward),
                (4034,new Vector3(-93.49f,-10.99f,-2.89f),Vector3.back),
                (4032,new Vector3(-66.54f,-9.95f,2.61f),Vector3.right),
                (4033,new Vector3(-53.89f,-9.85f,18.09f),Vector3.back),
                (4035,new Vector3(-58.56f,-9.95f,12.2f),Vector3.right),
                (4037,new Vector3(-63.49f,-9.95f,7.23f),Vector3.back),
                (4038,new Vector3(-66.55f,-9.95f,21.61f),Vector3.right)})
            {
                foreach(float distance in new[]{-.8f,.8f,1.8f,2.8f})
                {
                    var target=p+direction*distance;var ray=new Ray(frame.TransformPoint(target+Vector3.up*.7f),Vector3.down);
                    var hits=Physics.RaycastAll(ray,16,~0,QueryTriggerInteraction.Ignore).Where(h=>h.normal.y>.85f).OrderBy(h=>h.distance).ToArray();
                    string evidence=hits.Length>0?"floor="+frame.InverseTransformPoint(hits[0].point).ToString("F3")+", collider="+hits[0].collider.name:"NO FLOOR";
                    lines.Add(id+" offset "+distance.ToString("F1")+" "+evidence);
                }
            }
            File.WriteAllLines(Output+"/boundary_before.txt",lines);Debug.Log("[ClubBoundary] "+string.Join("; ",lines));
        }
    }
}
#endif
