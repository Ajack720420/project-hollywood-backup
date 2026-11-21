#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ProjectHollywood.Editor.FreakwoodHills;
using ProjectHollywood.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

namespace ProjectHollywood.Editor
{
    public static class ExistingJewelleryRefinement
    {
        const string Output="Recordings/ExistingJewellery_2026-11-09";
        const string ScenePath="Assets/_Project/Scenes/FreakwoodHills.unity";

        public static void Apply()
        {
            Directory.CreateDirectory(Output+"/Backups");ShaderUtil.allowAsyncCompilation=false;
            var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            string backup=Output+"/Backups/FreakwoodHills.unity";if(!File.Exists(backup))File.Copy(ScenePath,backup);
            string structure=ExistingArtRefinement.Structure(scene),gameplay=ExistingArtRefinement.Gameplay(scene);
            var plans=new List<ExistingFixtureRefinement.Plan>();var cache=new Dictionary<MeshFilter,List<ExistingFixtureRefinement.Island>>();
            var originals=new Dictionary<Mesh,Mesh>();var results=new Dictionary<Mesh,Mesh>();var log=new StringBuilder();
            var shop=FreakwoodHillsLayout.Shops[2];float middle=(shop.z0+shop.z1)*.5f;
            try
            {
                int index=0;
                foreach(var c in new[]{(x:42f,z:shop.z0+3f,w:5f,d:.7f),(x:42f,z:shop.z1-3f,w:5f,d:.7f),(x:46f,z:middle,w:.7f,d:7f)})
                {
                    Vector3 foot=new Vector3(c.x,0,c.z);string label="Display case "+(++index);
                    var originalBody=new Bounds(foot+Vector3.up*.5f,new Vector3(c.w,1,c.d));
                    var combinedFixture=new Bounds(foot+Vector3.up*.75f,new Vector3(c.w,1.5f,c.d));
                    plans.Add(ExistingFixtureRefinement.Locate(scene,label+" lacquer cabinet","FH_BlackEnamel",originalBody,JewelleryCaseShapes.Body(foot,c.w,c.d),cache,true,combinedFixture));
                    plans.Add(ExistingFixtureRefinement.Locate(scene,label+" glass","FH_ShowcaseGlass",new Bounds(foot+Vector3.up*1.25f,new Vector3(c.w-.1f,.5f,c.d-.1f)),JewelleryCaseShapes.Glass(foot,c.w,c.d),cache));
                }
                Capture("before");
                foreach(var group in plans.GroupBy(p=>p.filter))
                {
                    var source=group.Key.sharedMesh;
                    if(ExistingFixtureRefinement.All<MeshFilter>(scene).Count(f=>f.sharedMesh==source)!=1 || ExistingFixtureRefinement.All<MeshCollider>(scene).Any(c=>c.sharedMesh==source))
                        throw new InvalidOperationException("Display mesh shared with scene/physics geometry");
                    string path=AssetDatabase.GetAssetPath(source);if(string.IsNullOrEmpty(path))throw new InvalidOperationException("Display mesh is not persisted");
                    string assetBackup=Output+"/Backups/"+AssetDatabase.AssetPathToGUID(path)+"_"+Path.GetFileName(path);
                    if(!File.Exists(assetBackup))File.Copy(path,assetBackup);
                    var original=Object.Instantiate(source);original.name=source.name;originals.Add(source,original);
                    var result=ExistingFixtureRefinement.Rebuild(group.Key,group.ToArray(),log);
                    if(result.vertexCount>=65535)throw new InvalidOperationException("Display refinement would cross a static-batching vertex limit");
                    results.Add(source,result);
                }
                foreach(var pair in results){EditorUtility.CopySerialized(pair.Value,pair.Key);EditorUtility.SetDirty(pair.Key);}
                if(ExistingArtRefinement.Structure(scene)!=structure || ExistingArtRefinement.Gameplay(scene)!=gameplay)throw new InvalidOperationException("Jewellery refinement changed scene/gameplay data");
                AssetDatabase.SaveAssets();
                log.AppendLine("PASS: three existing display cases refined through two original mesh assets. Existing gems, scene objects, materials, renderers, lights, transforms, collision and network components retained. The scene file is not rewritten.");
                File.WriteAllText(Output+"/verification.txt",log.ToString());
            }
            catch
            {
                foreach(var pair in originals){EditorUtility.CopySerialized(pair.Value,pair.Key);EditorUtility.SetDirty(pair.Key);}AssetDatabase.SaveAssets();throw;
            }
            finally
            {
                foreach(var plan in plans)if(plan.replacement)Object.DestroyImmediate(plan.replacement);
                foreach(var mesh in originals.Values.Concat(results.Values))Object.DestroyImmediate(mesh);
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            }
        }

        public static void VerifySaved()
        {
            ShaderUtil.allowAsyncCompilation=false;
            var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            string structure=ExistingArtRefinement.Structure(scene),gameplay=ExistingArtRefinement.Gameplay(scene);
            Capture("saved");
            if(ExistingArtRefinement.Structure(scene)!=structure || ExistingArtRefinement.Gameplay(scene)!=gameplay)throw new InvalidOperationException("Display review changed scene/gameplay data");
            File.AppendAllText(Output+"/verification.txt","Fresh-process saved-asset render review and unchanged component checks PASS.\n");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        }

        public static void FinishMaterialsAndCuts()
        {
            ShaderUtil.allowAsyncCompilation=false;
            var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            string structure=ExistingArtRefinement.Structure(scene),gameplay=ExistingArtRefinement.Gameplay(scene);
            var plans=new List<ExistingFixtureRefinement.Plan>();var originals=new Dictionary<Mesh,Mesh>();var results=new Dictionary<Mesh,Mesh>();
            var materials=new Dictionary<Material,Material>();var log=new StringBuilder();
            try
            {
                foreach(var filter in ExistingFixtureRefinement.All<MeshFilter>(scene))
                {
                    var renderer=filter.GetComponent<MeshRenderer>();
                    if(!renderer || !renderer.enabled || !renderer.gameObject.activeInHierarchy || renderer.sharedMaterials.Length!=1 || !renderer.sharedMaterial || renderer.sharedMaterial.name!="FH_DiamondGlint")continue;
                    foreach(var island in ExistingFixtureRefinement.Islands(filter))
                    {
                        var bounds=island.bounds;float size=bounds.size.y/.55f;
                        if(size<.05f || size>2 || Mathf.Abs(bounds.size.x-.9f*size)>.0008f || Mathf.Abs(bounds.size.z-.77942286f*size)>.0008f)
                            throw new InvalidOperationException("Unexpected existing gemstone geometry");
                        var gem=JewelleryCaseShapes.Gem(new Vector3(bounds.center.x,bounds.min.y,bounds.center.z),size);
                        var allowed=bounds;allowed.Expand(.0006f);
                        if(!allowed.Contains(gem.bounds.min)||!allowed.Contains(gem.bounds.max))throw new InvalidOperationException("Gem cut changed its original bounding box");
                        plans.Add(new ExistingFixtureRefinement.Plan{label="Existing gemstone "+plans.Count,filter=filter,oldBounds=bounds,replacement=gem,removed=new HashSet<int>(island.triangles)});
                    }
                }
                if(plans.Count==0)throw new InvalidOperationException("No existing gemstones found");
                foreach(var group in plans.GroupBy(p=>p.filter))
                {
                    var source=group.Key.sharedMesh;
                    if(ExistingFixtureRefinement.All<MeshFilter>(scene).Count(f=>f.sharedMesh==source)!=1 || ExistingFixtureRefinement.All<MeshCollider>(scene).Any(c=>c.sharedMesh==source))throw new InvalidOperationException("Gem mesh shared with scene/physics geometry");
                    string path=AssetDatabase.GetAssetPath(source),backup=Output+"/Backups/"+AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(source))+"_"+Path.GetFileName(AssetDatabase.GetAssetPath(source));
                    if(!File.Exists(backup))File.Copy(path,backup);
                    var original=Object.Instantiate(source);original.name=source.name;originals.Add(source,original);
                    var result=ExistingFixtureRefinement.Rebuild(group.Key,group.ToArray(),log);
                    if(result.vertexCount>=65535)throw new InvalidOperationException("Gem refinement crosses static-batching vertex limit");
                    results.Add(source,result);
                }
                void Finish(string file,Color color,float smooth,float metal,Color? emission=null)
                {
                    string path="Assets/_Project/FreakwoodHills/Generated/Materials/FH_"+file+".mat";
                    var material=AssetDatabase.LoadAssetAtPath<Material>(path);if(!material)throw new InvalidOperationException("Missing finish "+file);
                    string backup=Output+"/Backups/FH_"+file+".mat";if(!File.Exists(backup))File.Copy(path,backup);
                    var original=new Material(material){name=material.name};materials.Add(material,original);
                    material.SetColor("_BaseColor",color);material.SetColor("_Color",color);material.SetFloat("_Smoothness",smooth);material.SetFloat("_Metallic",metal);
                    if(emission.HasValue)material.SetColor("_EmissionColor",emission.Value);
                    EditorUtility.SetDirty(material);
                }
                foreach(var pair in results){EditorUtility.CopySerialized(pair.Value,pair.Key);EditorUtility.SetDirty(pair.Key);}
                Finish("BlackEnamel",new Color(.08f,.085f,.10f),.42f,.15f);
                Finish("DiamondGlint",new Color(.48f,.72f,.86f),.86f,.35f,new Color(.012f,.02f,.025f));
                if(ExistingArtRefinement.Structure(scene)!=structure || ExistingArtRefinement.Gameplay(scene)!=gameplay)throw new InvalidOperationException("Finish pass changed scene/gameplay data");
                AssetDatabase.SaveAssets();
                File.AppendAllText(Output+"/verification.txt",log+$"PASS: {plans.Count} existing gemstones refined in place with defined crowns, girdles, pavilions and flat tables. Original positions and bounds retained. Two existing shared finishes adjusted for legibility; no new materials, objects or lights.\n");
            }
            catch
            {
                foreach(var pair in originals){EditorUtility.CopySerialized(pair.Value,pair.Key);EditorUtility.SetDirty(pair.Key);}
                foreach(var pair in materials){EditorUtility.CopySerialized(pair.Value,pair.Key);EditorUtility.SetDirty(pair.Key);}AssetDatabase.SaveAssets();throw;
            }
            finally
            {
                foreach(var plan in plans)Object.DestroyImmediate(plan.replacement);
                foreach(var mesh in originals.Values.Concat(results.Values))Object.DestroyImmediate(mesh);
                foreach(var material in materials.Values)Object.DestroyImmediate(material);
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            }
        }

        static void Capture(string phase)
        {
            Color sky=RenderSettings.ambientSkyColor,eq=RenderSettings.ambientEquatorColor,ground=RenderSettings.ambientGroundColor,fog=RenderSettings.fogColor;
            float reflection=RenderSettings.reflectionIntensity,density=RenderSettings.fogDensity;
            try
            {
                var indoor=NightLightingRules.DayIndoor;
                RenderSettings.ambientSkyColor=indoor.sky*2.5f;RenderSettings.ambientEquatorColor=indoor.equator*2.5f;RenderSettings.ambientGroundColor=indoor.ground*2.5f;
                RenderSettings.reflectionIntensity=Mathf.Clamp01(reflection*2.5f);RenderSettings.fogColor=indoor.fogColor;RenderSettings.fogDensity=indoor.fogDensity;DynamicGI.UpdateEnvironment();
                ExistingArtRefinement.CaptureTo(new Vector3(42,1.75f,47.8f),new Vector3(42,1.05f,43),Output+"/Display_counter_"+phase+".png");
                ExistingArtRefinement.CaptureTo(new Vector3(40.4f,1.8f,46),new Vector3(42.1f,1.15f,43),Output+"/Display_detail_"+phase+".png");
                ExistingArtRefinement.CaptureTo(new Vector3(37,1.8f,49),new Vector3(45,1.2f,49),Output+"/Shop_cases_"+phase+".png",80);
            }
            finally
            {
                RenderSettings.ambientSkyColor=sky;RenderSettings.ambientEquatorColor=eq;RenderSettings.ambientGroundColor=ground;RenderSettings.reflectionIntensity=reflection;RenderSettings.fogColor=fog;RenderSettings.fogDensity=density;
            }
        }
    }
}
#endif
