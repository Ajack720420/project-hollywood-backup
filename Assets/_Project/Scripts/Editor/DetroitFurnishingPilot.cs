#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Detroit.ModularHomes;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectHollywood.Editor
{
    public static partial class DetroitHouseholdLibraryBuilder
    {
        public const string Evidence="../Porting/DetroitNeighborhood/Furnishing";
        public static void ValidateLibrary()
        {
            var authored=JsonUtility.FromJson<CatalogFile>(File.ReadAllText(Root+"/Data/NeighborhoodFurnitureCatalog.json"));
            var library=AssetDatabase.LoadAssetAtPath<HomeKitCatalog>(LibraryPath);
            var lines=new List<string>();var failures=new List<string>();
            int totalTriangles=0;
            foreach(var option in library.furniture)
            {
                var expected=authored.items.First(x=>x.id==option.id);
                var instance=(GameObject)PrefabUtility.InstantiatePrefab(option.prefab);
                try
                {
                    var group=instance.GetComponent<LODGroup>();var levels=group.GetLODs();
                    var bounds=levels[0].renderers[0].bounds;foreach(var r in levels[0].renderers)bounds.Encapsulate(r.bounds);
                    bool scale=Mathf.Abs(bounds.size.x-expected.width)<.05f&&Mathf.Abs(bounds.size.y-expected.height)<.05f&&Mathf.Abs(bounds.size.z-expected.depth)<.05f;
                    bool material=instance.GetComponentsInChildren<Renderer>(true).All(r=>r.sharedMaterials.All(m=>m&&m.shader&&m.shader.name=="Universal Render Pipeline/Lit"));
                    bool collision=option.mount!="floor"||option.category=="rug"||instance.GetComponentsInChildren<MeshCollider>().Length>0;
                    bool pivot=option.mount=="wall"||Mathf.Abs(bounds.min.y)<.035f;
                    var triangles=levels.Select(level=>level.renderers.Sum(r=>r.GetComponent<MeshFilter>().sharedMesh.triangles.Length/3)).ToArray();
                    bool lod=levels.Length==3&&levels.All(level=>level.renderers.Length>0)&&triangles[0]>=triangles[1]&&triangles[1]>=triangles[2];
                    bool isolated=instance.GetComponentsInChildren<LODGroup>(true).Length==1&&levels.SelectMany(level=>level.renderers).Distinct().Count()==levels.Sum(level=>level.renderers.Length);
                    bool budget=triangles.Select((count,i)=>count<=Mathf.Max(4,expected.lods[i].triangles*1.05f)).All(x=>x);
                    bool pass=scale&&material&&collision&&pivot&&lod&&isolated&&budget;
                    totalTriangles+=triangles[0];
                    string line=$"{(pass?"PASS":"FAIL")} {option.id}: dimensions={bounds.size:F3}, scale={scale}, URP={material}, collision={collision}, pivot={pivot}, LOD={lod}, isolated={isolated}, budget={budget}, triangles={string.Join("/",triangles)}";
                    lines.Add(line);if(!pass)failures.Add(line);
                }
                finally{UnityEngine.Object.DestroyImmediate(instance);}
            }
            foreach(var spec in authored.materials)
            {
                var material=AssetDatabase.LoadAssetAtPath<Material>(Root+"/Generated/Materials/"+spec.name+".mat");
                bool pass=material&&(string.IsNullOrEmpty(spec.base_color)||material.GetTexture("_BaseMap") is Texture2D)&&
                    (string.IsNullOrEmpty(spec.normal)||material.GetTexture("_BumpMap") is Texture2D)&&
                    (string.IsNullOrEmpty(spec.metallic_smoothness)||material.GetTexture("_MetallicGlossMap") is Texture2D)&&
                    (string.IsNullOrEmpty(spec.ao)||material.GetTexture("_OcclusionMap") is Texture2D);
                string line=(pass?"PASS ":"FAIL ")+"PBR texture bindings "+spec.name;lines.Add(line);if(!pass)failures.Add(line);
            }
            Directory.CreateDirectory(Evidence);File.WriteAllLines(Evidence+"/library_validation.txt",lines.Concat(new[]{"Failures: "+failures.Count,"LOD0 triangles across all options: "+totalTriangles}));
            if(failures.Count>0)throw new InvalidOperationException(string.Join("; ",failures));
            Debug.Log("[DetroitHousehold] Library PASS: "+lines.Count+" geometry/material checks, "+totalTriangles+" LOD0 triangles across all options.");
        }
        [MenuItem("ProjectHollywood/Detroit/Household/Inspect Imported Pilot")]
        public static void RunPilot()
        {
            var args=Environment.GetCommandLineArgs();int flag=Array.IndexOf(args,"-householdPilotLabel");
            string pilotOutput=Evidence+"/"+(flag>=0&&flag+1<args.Length?Path.GetFileName(args[flag+1]):"pilot")+"_qa";
            Directory.CreateDirectory(pilotOutput);
            var authored=JsonUtility.FromJson<CatalogFile>(File.ReadAllText(Root+"/Data/NeighborhoodFurnitureCatalog.json"));
            Build();
            var library=AssetDatabase.LoadAssetAtPath<HomeKitCatalog>(LibraryPath);
            var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            var lines=new List<string>();var failures=new List<string>();
            var ground=GameObject.CreatePrimitive(PrimitiveType.Cube);ground.name="Temporary pilot ground";
            ground.transform.position=new Vector3(6,-.12f,3);ground.transform.localScale=new Vector3(22,.2f,16);
            var groundMat=new Material(Shader.Find("Universal Render Pipeline/Lit"));groundMat.color=new Color(.34f,.37f,.36f);
            ground.GetComponent<Renderer>().sharedMaterial=groundMat;
            for(int i=0;i<library.furniture.Length;i++)
            {
                var option=library.furniture[i];var expected=authored.items.First(x=>x.id==option.id);
                var instance=(GameObject)PrefabUtility.InstantiatePrefab(option.prefab);
                var group=instance.GetComponent<LODGroup>();
                bool lod=group&&group.GetLODs().Length==3&&group.GetLODs().All(level=>level.renderers.Length>0);
                var renderers=group.GetLODs()[0].renderers;
                var bounds=renderers[0].bounds;foreach(var renderer in renderers)bounds.Encapsulate(renderer.bounds);
                bool scale=Mathf.Abs(bounds.size.x-expected.width)<.04f&&Mathf.Abs(bounds.size.y-expected.height)<.04f&&Mathf.Abs(bounds.size.z-expected.depth)<.04f;
                bool material=instance.GetComponentsInChildren<Renderer>(true).All(r=>r.sharedMaterials.All(m=>m&&m.shader&&m.shader.name=="Universal Render Pipeline/Lit"));
                bool collision=option.mount!="floor"||option.category=="rug"||instance.GetComponentsInChildren<MeshCollider>().Length>0;
                bool pivot=option.mount=="wall"||Mathf.Abs(bounds.min.y)<.035f;
                bool pass=lod&&scale&&material&&collision&&pivot;
                string line=$"{(pass?"PASS":"FAIL")} {option.id}: dimensions={bounds.size:F3}, LODs={lod}, scale={scale}, URP={material}, collision={collision}, pivot={pivot}";
                lines.Add(line);if(!pass)failures.Add(line);
                instance.transform.position=new Vector3((i%4)*4,0,(i/4)*4);instance.transform.rotation=Quaternion.Euler(0,180,0);
                library.ApplyPalette(instance,"palette_"+(i%8));
            }
            foreach(var spec in authored.materials)
            {
                var material=AssetDatabase.LoadAssetAtPath<Material>(Root+"/Generated/Materials/"+spec.name+".mat");
                bool textures=(string.IsNullOrEmpty(spec.base_color)||material.GetTexture("_BaseMap"))&&
                    (string.IsNullOrEmpty(spec.normal)||material.GetTexture("_BumpMap"))&&
                    (string.IsNullOrEmpty(spec.metallic_smoothness)||material.GetTexture("_MetallicGlossMap"));
                string line=(textures?"PASS ":"FAIL ")+"PBR maps "+spec.name;lines.Add(line);if(!textures)failures.Add(line);
            }
            var sun=new GameObject("Pilot daylight").AddComponent<Light>();sun.type=LightType.Directional;
            sun.transform.rotation=Quaternion.Euler(43,-34,0);sun.intensity=2.1f;sun.shadows=LightShadows.Soft;
            RenderSettings.ambientMode=AmbientMode.Trilight;RenderSettings.ambientSkyColor=new Color(.62f,.67f,.72f);
            RenderSettings.ambientEquatorColor=new Color(.42f,.45f,.43f);RenderSettings.ambientGroundColor=new Color(.25f,.24f,.22f);
            RenderSettings.fog=false;
            var camera=new GameObject("Household pilot camera").AddComponent<Camera>();camera.tag="MainCamera";
            camera.nearClipPlane=.05f;camera.farClipPlane=120;camera.backgroundColor=new Color(.2f,.23f,.25f);camera.clearFlags=CameraClearFlags.SolidColor;
            Capture(camera,pilotOutput+"/01_FurnitureGallery.png",new Vector3(13,10,-13),new Vector3(5.5f,.7f,2),52);
            int sofa=Array.FindIndex(library.furniture,item=>item.category=="sofa");var sofaAt=new Vector3((sofa%4)*4,0,(sofa/4)*4);
            Capture(camera,pilotOutput+"/02_SofaScaleAndFinish.png",sofaAt+new Vector3(-2.4f,1.5f,-2.7f),sofaAt+Vector3.up*.6f,52);
            int fridge=Array.FindIndex(library.furniture,item=>item.category=="refrigerator");var fridgeAt=new Vector3((fridge%4)*4,0,(fridge/4)*4);
            Capture(camera,pilotOutput+"/03_ApplianceFront.png",fridgeAt+new Vector3(1.5f,1.6f,-2.5f),fridgeAt+Vector3.up*.9f,54);
            File.WriteAllLines(pilotOutput+"/validation.txt",lines.Concat(new[]{"Failures: "+failures.Count}));
            UnityEngine.Object.DestroyImmediate(groundMat);
            if(failures.Count>0)throw new InvalidOperationException(string.Join("; ",failures));
            Debug.Log("[DetroitHousehold] Pilot PASS: "+lines.Count+" items, scale/URP/LOD/collision validated. Temporary scene was not saved.");
        }

        public static void Capture(Camera camera,string path,Vector3 position,Vector3 lookAt,float fov=67)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));camera.transform.position=position;camera.transform.LookAt(lookAt);
            camera.fieldOfView=fov;var target=new RenderTexture(1600,900,24);var old=RenderTexture.active;var oldTarget=camera.targetTexture;
            Texture2D texture=null;
            try
            {
                camera.targetTexture=target;
                for(int frame=0;frame<3;frame++)RenderPipeline.SubmitRenderRequest(camera,new RenderPipeline.StandardRequest{destination=target});
                RenderTexture.active=target;texture=new Texture2D(1600,900,TextureFormat.RGB24,false);
                texture.ReadPixels(new Rect(0,0,1600,900),0,0);texture.Apply();File.WriteAllBytes(path,texture.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture=oldTarget;RenderTexture.active=old;if(texture)UnityEngine.Object.DestroyImmediate(texture);
                target.Release();UnityEngine.Object.DestroyImmediate(target);
            }
        }
    }
}
#endif
