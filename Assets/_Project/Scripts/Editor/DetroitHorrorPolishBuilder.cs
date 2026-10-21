#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DetroitHouseBuilder;
using DetroitHouseBuilder.Editor;
using ProjectHollywood.Interaction;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object=UnityEngine.Object;

namespace ProjectHollywood.Editor
{
    /// <summary>Reproducible, collision-free finishing for Detroit's horror presentation.</summary>
    public static class DetroitHorrorPolishBuilder
    {
        const string AssetsRoot="Assets/_Project/DetroitHorror/Polish";
        public const string Evidence="Recordings/HorrorPolish";
        static Material metal,lens;

        [MenuItem("ProjectHollywood/Detroit/Polish Horror Atmosphere and Entrances %#F6")]
        public static void ApplyAndCapture()
        {
            Directory.CreateDirectory(Evidence);
            var scene=EditorSceneManager.OpenScene(DetroitNeighborhoodBuilder.ScenePath);
            if(!File.Exists(Evidence+"/before_street.png"))DetroitHorrorPresentation.CaptureViews("before",Evidence);
            string collision=CollisionSignature();int network=Object.FindObjectsByType<NetworkObject>().Length;
            DetroitHorrorPresentation.ApplyNightLighting();
            if(collision!=CollisionSignature()||network!=Object.FindObjectsByType<NetworkObject>().Length)
                throw new InvalidOperationException("Presentation polish changed existing collision or network identities.");
            var failures=new List<string>();
            var doors=Object.FindObjectsByType<DoorInteractable>().Where(d=>d.transform.Find("Original designed door frame")).ToArray();
            DetroitNeighborhoodBuilder.ValidateDoorTraversal(doors,failures);
            if(failures.Count>0)throw new InvalidOperationException(string.Join("\n",failures));
            AssetDatabase.SaveAssets();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
            DetroitHorrorPresentation.CaptureViews("after",Evidence);
            var craft=doors.First(d=>d.GetComponentsInChildren<MeshFilter>().Any(f=>f.sharedMesh&&f.sharedMesh.name.Contains("Front_Craftsman")));
            var target=craft.transform.position+craft.transform.right*.6f+Vector3.up*1.15f;
            DetroitHorrorPresentation.Capture("after_entrance",target-craft.transform.forward*1.85f,target,Evidence);
            DetroitHorrorPresentation.Capture("after_lamppost",new Vector3(-27,1.7f,2),new Vector3(-18,2.1f,-5),Evidence);
            DetroitHorrorPresentation.Capture("after_sky",new Vector3(0,12,0),new Vector3(30,45,-30),Evidence);
            File.WriteAllText(Evidence+"/validation.txt",$"PASS: collision signature unchanged; network objects {network}.\nPASS: {doors.Length*2}/{doors.Length*2} exterior door traversal directions.\n"+
                $"Ground mist volumes: {Object.FindObjectsByType<MeshRenderer>().Count(r=>r.name.StartsWith("Drifting ground mist"))}.\n"+
                $"Rear entrance practicals: {Object.FindObjectsByType<Light>().Count(l=>l.name=="Rear entrance practical")}.\n"+
                "Scene saved. Mist is depth-clipped, moving, and limited to outdoor strips; no new colliders.\n");
            Debug.Log("[DetroitHorrorPolish] Saved damp streets, drifting mist and finished practical lighting. Door traversal passed.");
        }
        static string CollisionSignature()=>string.Join("\n",Object.FindObjectsByType<Collider>().Select(c=>GlobalObjectId.GetGlobalObjectIdSlow(c)+" "+c.enabled+" "+c.isTrigger+" "+c.bounds).OrderBy(s=>s,StringComparer.Ordinal));
        internal static void ShadowTier(Light light,int tier)
        {
            var data=light.GetComponent<UniversalAdditionalLightData>();if(!data)data=light.gameObject.AddComponent<UniversalAdditionalLightData>();
            var serialized=new SerializedObject(data);serialized.FindProperty("m_AdditionalLightsShadowResolutionTier").intValue=tier;serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        public static void Dress(Transform nightRoot)
        {
            KitCatalogBuilder.EnsureFolder(AssetsRoot);
            var root=new GameObject("Atmosphere details — no collision").transform;root.SetParent(nightRoot,false);
            metal=Lit("Weathered lamp housing",new Color(.045f,.055f,.06f),.4f,.35f);
            lens=Lit("Warm frosted lamp lens",new Color(.8f,.57f,.3f),.25f,0);
            lens.EnableKeyword("_EMISSION");lens.globalIlluminationFlags=MaterialGlobalIlluminationFlags.RealtimeEmissive;lens.SetColor("_EmissionColor",new Color(1,.61f,.26f)*2.7f);EditorUtility.SetDirty(lens);
            FinishStreetLamps(root);
            FinishEntrances(root);
            DampStreets(root);
            GroundMist(root);
        }
        static Material Lit(string name,Color color,float smoothness,float metallic)
        {
            string path=AssetsRoot+"/"+name+".mat";var m=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!m){m=new Material(Shader.Find("Universal Render Pipeline/Lit"));AssetDatabase.CreateAsset(m,path);}
            m.color=color;m.SetFloat("_Smoothness",smoothness);m.SetFloat("_Metallic",metallic);m.enableInstancing=true;EditorUtility.SetDirty(m);return m;
        }
        static Mesh SaveMesh(Mesh mesh,string name)
        {
            string path=AssetsRoot+"/"+name+".asset";var saved=AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if(!saved){mesh.name=name;AssetDatabase.CreateAsset(mesh,path);return mesh;}
            EditorUtility.CopySerialized(mesh,saved);EditorUtility.SetDirty(saved);Object.DestroyImmediate(mesh);return saved;
        }
        static GameObject Visual(PrimitiveType type,string name,Transform parent,Vector3 position,Vector3 scale,Material material)
        {
            var go=GameObject.CreatePrimitive(type);go.name=name;go.transform.SetParent(parent,false);go.transform.localPosition=position;go.transform.localScale=scale;
            Object.DestroyImmediate(go.GetComponent<Collider>());go.GetComponent<MeshRenderer>().sharedMaterial=material;go.isStatic=true;return go;
        }
        static void FinishStreetLamps(Transform root)
        {
            var ring=new[]{new Vector2(-.34f,-.5f),new Vector2(.34f,-.5f),new Vector2(.5f,-.34f),new Vector2(.5f,.34f),new Vector2(.34f,.5f),new Vector2(-.34f,.5f),new Vector2(-.5f,.34f),new Vector2(-.5f,-.34f)};
            var verts=new List<Vector3>();foreach(int level in new[]{-1,1})foreach(var p in ring)verts.Add(new Vector3(p.x*(level==1?.8f:1),level*.5f,p.y*(level==1?.8f:1)));
            var tris=new List<int>();for(int i=0;i<8;i++){int j=(i+1)%8;tris.AddRange(new[]{i,j,i+8,j,j+8,i+8});}
            for(int i=1;i<7;i++){tris.AddRange(new[]{8,8+i,9+i});tris.AddRange(new[]{0,i+1,i});}
            for(int i=0;i<tris.Count;i+=3){int t=tris[i+1];tris[i+1]=tris[i+2];tris[i+2]=t;}
            var mesh=new Mesh{vertices=verts.ToArray(),triangles=tris.ToArray()};mesh.RecalculateNormals();mesh.RecalculateBounds();mesh=SaveMesh(mesh,"Chamfered street lamp hood");
            foreach(var head in Object.FindObjectsByType<MeshRenderer>().Where(r=>r.name=="Lamp head"))
            {
                head.GetComponent<MeshFilter>().sharedMesh=mesh;head.sharedMaterial=metal;
                var diffuser=Visual(PrimitiveType.Cube,"Frosted streetlamp underside",root,head.transform.position-Vector3.up*.09f,new Vector3(.39f,.025f,.47f),lens);
                diffuser.GetComponent<Renderer>().shadowCastingMode=ShadowCastingMode.Off;
                var source=head.transform.parent.Find("Light source").GetComponent<Light>();
                source.type=LightType.Spot;source.transform.rotation=Quaternion.Euler(90,0,0);source.spotAngle=116;source.innerSpotAngle=65;
                source.intensity=12;source.range=17;source.color=new Color(1,.70f,.43f);source.shadowNormalBias=.18f;source.shadowBias=.035f;
            }
        }
        static void FinishEntrances(Transform root)
        {
            var catalog=AssetDatabase.LoadAssetAtPath<KitCatalog>(KitCatalogBuilder.CatalogPath);
            var library=AssetDatabase.LoadAssetAtPath<MaterialLibrary>(MaterialLibraryBuilder.LibraryPath);
            var kit=new KitSpawner(catalog,new MaterialResolver(library,new MaterialPalette(),catalog));
            foreach(Transform lot in GameObject.Find("02 Modular Detroit lots").transform)
            {
                int index=int.Parse(lot.name.Substring(4,2))-1;
                var plan=DetroitHorrorPresentation.Plan(index,catalog,library);var house=lot.Find("HOUSE");
                // Align the light to the house designer's existing wall fixture, including baked fixtures.
                var placement=plan.house.details.FirstOrDefault(d=>d.piece=="DHB_Light_Porch"&&d.facade==Facade.Front);
                if(placement!=null)
                {
                    var source=Object.FindObjectsByType<Light>().First(l=>l.name==lot.name+" porch practical");
                    var bulb=house.TransformPoint(new Vector3(placement.u,placement.height+.18f,-.12f));
                    source.transform.position=bulb-house.forward*.16f;source.intensity=1.35f;source.range=5;
                    var glow=Visual(PrimitiveType.Sphere,"Porch fixture warm bulb",root,bulb,new Vector3(.052f,.085f,.052f),lens);
                    glow.GetComponent<Renderer>().shadowCastingMode=ShadowCastingMode.Off;
                }
            }
            foreach(var door in Object.FindObjectsByType<DoorInteractable>().Where(d=>d.transform.Find("Original designed door frame")&&Mathf.Abs(d.transform.position.z)>23))
            {
                var mount=door.transform.position-door.transform.right*.25f+Vector3.up*1.72f-door.transform.forward*.035f;
                var fixture=kit.Spawn("DHB_Light_Porch",root,mount,Quaternion.LookRotation(-door.transform.forward),Vector3.one,null,"Rear door wall lantern",false);
                var renderer=fixture.GetComponent<MeshRenderer>();var materials=renderer.sharedMaterials;materials[1]=lens;renderer.sharedMaterials=materials;
                var go=new GameObject("Rear entrance practical");go.transform.SetParent(root,false);go.transform.position=mount-door.transform.forward*.28f+Vector3.up*.18f;
                var light=go.AddComponent<Light>();light.type=LightType.Point;light.color=new Color(1,.67f,.39f);light.intensity=.85f;light.range=4.5f;light.shadows=LightShadows.Soft;ShadowTier(light,0);
            }
        }
        static void DampStreets(Transform root)
        {
            var sceneRoot=GameObject.Find("Detroit Neighborhood — Eight Mile Court");
            foreach(var renderer in sceneRoot.GetComponentsInChildren<MeshRenderer>())
            {
                if(renderer.name.StartsWith("Drifting ground mist")||!renderer.sharedMaterial)continue;
                var source=renderer.sharedMaterial;
                if(source.name.StartsWith("WetSurface_"))continue;
                if(!source.name.StartsWith("Asphalt_Street")&&!source.name.StartsWith("Asphalt_Drive"))continue;
                string path=AssetsRoot+"/WetSurface_"+source.name+".mat";var wet=AssetDatabase.LoadAssetAtPath<Material>(path);
                if(!wet){wet=new Material(source);wet.name="WetSurface_"+source.name;AssetDatabase.CreateAsset(wet,path);}
                wet.SetFloat("_Smoothness",.68f);wet.SetFloat("_Metallic",.10f);EditorUtility.SetDirty(wet);renderer.sharedMaterial=wet;
            }
            var water=Lit("Shallow roadside puddles",new Color(.025f,.035f,.044f),.94f,.22f);
            var random=new System.Random(72193);int count=0;
            foreach(int side in new[]{-1,1})foreach(float x in new[]{-37f,-22,-8,9,26,40})
            {
                var center=new Vector3(x,.004f,side*4.58f);var vertices=new List<Vector3>{Vector3.zero};const int points=24;
                for(int i=0;i<points;i++){float angle=i*Mathf.PI*2/points;float radius=.8f+(float)random.NextDouble()*.2f;vertices.Add(new Vector3(Mathf.Cos(angle)*radius*(1.3f+(count%3)*.35f),0,Mathf.Sin(angle)*radius*.44f));}
                var triangles=new List<int>();for(int i=0;i<points;i++)triangles.AddRange(new[]{0,(i+1)%points+1,i+1});
                var mesh=new Mesh{vertices=vertices.ToArray(),triangles=triangles.ToArray()};mesh.RecalculateNormals();mesh.RecalculateBounds();
                var go=new GameObject("Shallow curb puddle "+count);go.transform.SetParent(root,false);go.transform.position=center;
                go.AddComponent<MeshFilter>().sharedMesh=SaveMesh(mesh,"Curb puddle "+count++);var renderer=go.AddComponent<MeshRenderer>();renderer.sharedMaterial=water;renderer.shadowCastingMode=ShadowCastingMode.Off;go.isStatic=true;
            }
            var probeObject=new GameObject("Street reflections — one capture on load");probeObject.transform.SetParent(root,false);probeObject.transform.position=Vector3.up*2.3f;
            var probe=probeObject.AddComponent<ReflectionProbe>();probe.mode=ReflectionProbeMode.Realtime;probe.refreshMode=ReflectionProbeRefreshMode.OnAwake;probe.timeSlicingMode=ReflectionProbeTimeSlicingMode.IndividualFaces;
            probe.resolution=128;probe.boxProjection=true;probe.size=new Vector3(94,16,23);probe.intensity=.65f;probe.cullingMask=~(1<<1);probe.farClipPlane=75;probe.shadowDistance=18;probe.backgroundColor=RenderSettings.fogColor;
        }
        static void GroundMist(Transform root)
        {
            Mist(root,"street",new Vector3(0,.77f,0),new Vector3(93,1.5f,11),.16f);
            foreach(int side in new[]{-1,1})
            {
                Mist(root,"rear alley "+side,new Vector3(0,.7f,side*41.5f),new Vector3(91,1.4f,4.8f),.12f);
                Mist(root,"woodland bank "+side,new Vector3(side*55,.85f,0),new Vector3(12,1.7f,91),.11f);
                Mist(root,"woodland edge "+side,new Vector3(0,.85f,side*55),new Vector3(91,1.7f,12),.11f);
            }
        }
        static void Mist(Transform root,string name,Vector3 center,Vector3 size,float density)
        {
            string path=AssetsRoot+"/Mist "+name+".mat";var material=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!material){material=new Material(Shader.Find("ProjectHollywood/Detroit drifting ground mist"));AssetDatabase.CreateAsset(material,path);}
            material.SetVector("_VolumeMin",center-size*.5f);material.SetVector("_VolumeMax",center+size*.5f);material.SetFloat("_Density",density);material.SetColor("_FogColor",new Color(.24f,.29f,.35f));
            var lamps=Object.FindObjectsByType<Light>().Where(l=>l.name=="Light source").OrderBy(l=>Vector3.Distance(l.transform.position,center)).Take(8).ToArray();
            for(int i=0;i<8;i++){Vector4 p=i<lamps.Length?(Vector4)lamps[i].transform.position:Vector4.zero;p.w=i<lamps.Length?.6f:0;material.SetVector("_Lamp"+i,p);}EditorUtility.SetDirty(material);
            var go=Visual(PrimitiveType.Cube,"Drifting ground mist — "+name,root,center,size,material);go.layer=1;go.isStatic=false;
            var renderer=go.GetComponent<MeshRenderer>();renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;renderer.lightProbeUsage=LightProbeUsage.Off;renderer.reflectionProbeUsage=ReflectionProbeUsage.Off;
        }
    }
}
#endif
