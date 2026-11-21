#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using ProjectHollywood.Config;
using ProjectHollywood.Editor.CristalLake;
using ProjectHollywood.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

namespace ProjectHollywood.Editor
{
    /// <summary>Reviews the ranger station's existing mounted trout in place.</summary>
    public static class ExistingRangerTroutRefinement
    {
        const string ScenePath="Assets/_Project/Scenes/CristalLake.unity";
        const string Output="Recordings/ExistingRangerTrout_2026-11-10";
        static Vector3 Fish=>new Vector3(-38.6f,CristalLakeLayout.RangerFloor+1.9f,CristalLakeLayout.RangerStation.maxZ-.26f-.03f);

        public static void Preview()
        {
            Directory.CreateDirectory(Output);ShaderUtil.allowAsyncCompilation=false;
            var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            string structure=ExistingArtRefinement.Structure(scene),gameplay=ExistingArtRefinement.Gameplay(scene);
            var renderer=ExistingFixtureRefinement.All<MeshRenderer>(scene).Single(r=>r.name=="Ranger station - TroutSkin" && r.enabled && r.gameObject.activeInHierarchy);
            var filter=renderer.GetComponent<MeshFilter>();var originalMesh=filter.sharedMesh;var originalMaterial=renderer.sharedMaterial;
            if(!originalMesh || !originalMaterial || originalMaterial.name!="CL_TroutSkin")throw new InvalidOperationException("Unexpected mounted trout");
            if(ExistingFixtureRefinement.All<MeshFilter>(scene).Count(f=>f.sharedMesh==originalMesh)!=1 || ExistingFixtureRefinement.All<MeshCollider>(scene).Any(c=>c.sharedMesh==originalMesh))
                throw new InvalidOperationException("Mounted trout mesh is shared with other scene or physics geometry");
            var mesh=RangerTroutShapes.Trout(Fish);var skin=RangerTroutShapes.Skin();var material=RangerTroutShapes.TemporaryMaterial(skin);
            try
            {
                Capture("before");filter.sharedMesh=mesh;renderer.sharedMaterial=material;Capture("preview");
            }
            finally
            {
                filter.sharedMesh=originalMesh;renderer.sharedMaterial=originalMaterial;Object.DestroyImmediate(mesh);Object.DestroyImmediate(material);Object.DestroyImmediate(skin);
                if(ExistingArtRefinement.Structure(scene)!=structure || ExistingArtRefinement.Gameplay(scene)!=gameplay)throw new InvalidOperationException("Trout preview changed scene/gameplay components");
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            }
        }

        public static void VerifySaved()
        {
            ShaderUtil.allowAsyncCompilation=false;
            var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            string structure=ExistingArtRefinement.Structure(scene),gameplay=ExistingArtRefinement.Gameplay(scene);
            var renderer=ExistingFixtureRefinement.All<MeshRenderer>(scene).Single(r=>r.name=="Ranger station - TroutSkin" && r.enabled && r.gameObject.activeInHierarchy);
            var filter=renderer.GetComponent<MeshFilter>();var actual=filter.sharedMesh;var material=renderer.sharedMaterial;
            var skin=AssetDatabase.LoadAssetAtPath<Texture2D>(RangerTroutShapes.SkinPath);var expected=RangerTroutShapes.Trout(Fish);
            try
            {
                if(!actual || !material || AssetDatabase.GetAssetPath(material)!=RangerTroutShapes.MaterialPath || !skin || material.GetTexture("_BaseMap")!=skin)
                    throw new InvalidOperationException("Saved trout finish is incorrect");
                if(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(actual))!="1d435f6756ea174409b86fe6beb51e53" ||
                    ExistingFixtureRefinement.All<MeshFilter>(scene).Count(f=>f.sharedMesh==actual)!=1 || ExistingFixtureRefinement.All<MeshCollider>(scene).Any(c=>c.sharedMesh==actual))
                    throw new InvalidOperationException("Saved trout mesh is shared or has an unexpected identity");
                if(actual.vertexCount!=expected.vertexCount || actual.triangles.Length!=expected.triangles.Length)
                    throw new InvalidOperationException("Saved trout geometry is incomplete");
                var av=actual.vertices;var ev=expected.vertices;
                for(int i=0;i<av.Length;i++)if(Vector3.Distance(filter.transform.TransformPoint(av[i]),ev[i])>.0003f)
                    throw new InvalidOperationException("Saved trout geometry does not match the intended model");
                Capture("saved");
                if(ExistingArtRefinement.Structure(scene)!=structure || ExistingArtRefinement.Gameplay(scene)!=gameplay)
                    throw new InvalidOperationException("Trout review changed scene/gameplay components");
                File.WriteAllText(Output+"/verification.txt","PASS: The existing mounted trout uses the saved refined mesh and texture, within its original plaque. The original mesh identity is retained, the renderer and gameplay components are unchanged, and the saved scene rendered successfully.\n");
            }
            finally
            {
                Object.DestroyImmediate(expected);EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            }
        }

        static void Capture(string phase)
        {
            Color sky=RenderSettings.ambientSkyColor,eq=RenderSettings.ambientEquatorColor,ground=RenderSettings.ambientGroundColor,fog=RenderSettings.fogColor;
            float reflection=RenderSettings.reflectionIntensity,density=RenderSettings.fogDensity;var sun=RenderSettings.sun;float sunIntensity=sun?sun.intensity:0;
            try
            {
                float gain=PlayerSettingsData.DefaultBrightness;var indoor=NightLightingRules.Indoor;
                RenderSettings.ambientSkyColor=indoor.sky*gain;RenderSettings.ambientEquatorColor=indoor.equator*gain;RenderSettings.ambientGroundColor=indoor.ground*gain;
                RenderSettings.reflectionIntensity=Mathf.Clamp01(reflection*gain);RenderSettings.fogColor=indoor.fogColor;RenderSettings.fogDensity=indoor.fogDensity;
                if(sun)sun.intensity=sunIntensity*NightLightingRules.MoonGain;DynamicGI.UpdateEnvironment();
                ExistingArtRefinement.CaptureTo(Fish+new Vector3(.06f,.05f,-1.35f),Fish+new Vector3(0,0,-.06f),Output+"/trout_"+phase+".png",38);
                ExistingArtRefinement.CaptureTo(Fish+new Vector3(-1.25f,-.42f,-2.65f),Fish+new Vector3(0,-.03f,-.06f),Output+"/room_"+phase+".png",54);
            }
            finally
            {
                RenderSettings.ambientSkyColor=sky;RenderSettings.ambientEquatorColor=eq;RenderSettings.ambientGroundColor=ground;RenderSettings.reflectionIntensity=reflection;
                RenderSettings.fogColor=fog;RenderSettings.fogDensity=density;if(sun)sun.intensity=sunIntensity;DynamicGI.UpdateEnvironment();
            }
        }
    }
}
#endif
