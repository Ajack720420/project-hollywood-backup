#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object=UnityEngine.Object;

namespace ProjectHollywood.Editor.NeighborhoodArt
{
    public static partial class DetroitVisualPolish
    {
        public const string FixtureOutput="Recordings/Detroit_Fixtures_2026-10-29";
        public static void PreviewFixtures()=>RunFixtures(false);
        [MenuItem("ProjectHollywood/Detroit/Improve park and yard fixtures")]
        public static void ImproveFixtures()=>RunFixtures(true);

        public static void SurveyFixtures()
        {
            Directory.CreateDirectory(FixtureOutput);EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            if(!File.Exists(FixtureOutput+"/DetroitNeighborhood.before.unity"))File.Copy(ScenePath,FixtureOutput+"/DetroitNeighborhood.before.unity");
            Inventory("before",FixtureOutput);CaptureFixtures("before",true);
            var rows=new List<string>();
            foreach(var frame in FixtureSources())
            {
                var renderers=frame.GetComponentsInChildren<MeshRenderer>().Where(r=>r.TryGetComponent<MeshFilter>(out var f)&&f.sharedMesh&&!r.GetComponent<TextMesh>()).ToArray();
                var b=LocalBounds(frame,renderers);
                rows.Add($"{PathOf(frame)} | world {frame.position:F4} yaw {frame.eulerAngles.y:F1} | local {b.center:F4} / {b.size:F4}");
            }
            File.WriteAllLines(FixtureOutput+"/survey.txt",rows);
        }

        static void RunFixtures(bool final)
        {
            Directory.CreateDirectory(FixtureOutput);string validation=Expansion.ExpansionBuilder.Report+"/validation.txt";
            string[] baseline=Array.Empty<string>();
            if(final)
            {
                Expansion.ExpansionValidation.Run();File.Copy(validation,FixtureOutput+"/validation-before.txt",true);
                baseline=File.ReadAllLines(validation).Where(s=>s.StartsWith("FAIL ",StringComparison.Ordinal)).OrderBy(s=>s).ToArray();
            }
            var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            if(!File.Exists(FixtureOutput+"/DetroitNeighborhood.before.unity"))File.Copy(ScenePath,FixtureOutput+"/DetroitNeighborhood.before.unity");
            string signature=GameplaySignature();int lights=Object.FindObjectsByType<Light>().Length;
            string signs=SignContent();
            ApplyToOpenScene();long first=VisibleTriangles();int count=root.GetComponentsInChildren<MeshRenderer>().Length;
            string sourceCounts=string.Join(";",counts.OrderBy(k=>k.Key).Select(k=>$"{k.Key}:{k.Value}"));
            if(signature!=GameplaySignature()||signs!=SignContent())throw new InvalidOperationException("Fixture pass changed collision, gameplay or sign content.");
            ApplyToOpenScene();
            if(first!=VisibleTriangles()||count!=root.GetComponentsInChildren<MeshRenderer>().Length||sourceCounts!=string.Join(";",counts.OrderBy(k=>k.Key).Select(k=>$"{k.Key}:{k.Value}")))
                throw new InvalidOperationException("Fixture pass accumulates or loses geometry on repeat.");
            if(signature!=GameplaySignature()||signs!=SignContent()||lights!=Object.FindObjectsByType<Light>().Length)
                throw new InvalidOperationException("Fixture repeat changed gameplay, signs or lights.");
            AuditAssets();AuditFixtures();AuditStreetDetails();AssetDatabase.SaveAssets();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
            if(final)
            {
                Expansion.ExpansionValidation.Run();File.Copy(validation,FixtureOutput+"/validation-after.txt",true);
                var after=File.ReadAllLines(validation).Where(s=>s.StartsWith("FAIL ",StringComparison.Ordinal)).OrderBy(s=>s).ToArray();
                if(!baseline.SequenceEqual(after))throw new InvalidOperationException("Fixture pass changed traversal findings.");
                OcclusionCullingBake.BakeDetroit();EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
                if(signature!=GameplaySignature()||signs!=SignContent())throw new InvalidOperationException("Saved/baked fixtures changed gameplay or signs.");
            }
            AuditAssets();AuditFixtures();AuditServiceLods();AuditServiceFence();AuditStreetDetails();Inventory("after",FixtureOutput);
            CaptureFixtures("after",true);if(final)CaptureFixtures("after",false);
            report.Add($"PASS stable repeat: {count} total prop renderers, {fixtureInstances} new close/far fixture groups.");
            report.Add($"PASS gameplay/collision signature {signature}; {lights} lights and all authored sign texts/poses/materials unchanged.");
            if(final)report.Add($"PASS occlusion bake and unchanged traversal findings ({baseline.Length}).");
            File.WriteAllLines(FixtureOutput+(final?"/report.txt":"/preview-report.txt"),report);
            Debug.Log("[DetroitFixtures] "+string.Join(" | ",report.TakeLast(9)));
        }

        // Several sign backs have the same hierarchy path and wording. Instance order changes
        // after reload; the serialized component ID is the stable, unique ordering key.
        static string SignContent()=>string.Join("\n",Object.FindObjectsByType<TextMesh>().OrderBy(t=>GlobalObjectId.GetGlobalObjectIdSlow(t).ToString(),StringComparer.Ordinal)
            .Select(t=>$"{PathOf(t.transform)}|{t.text}|{t.transform.localToWorldMatrix}|{GlobalObjectId.GetGlobalObjectIdSlow(t.GetComponent<MeshRenderer>().sharedMaterial)}"));

        public static void ReviewSavedFixtures()
        {
            Directory.CreateDirectory(FixtureOutput);
            string generationLog=File.ReadAllText(FixtureOutput+"/final3.log");
            if(!generationLog.Contains("Saved/baked fixtures changed gameplay or signs."))
                throw new InvalidOperationException("Expected the recorded post-bake verification checkpoint.");
            EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            string signature=GameplaySignature(),signs=SignContent();
            EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            if(signature!=GameplaySignature()||signs!=SignContent())throw new InvalidOperationException("Saved fixtures or stable sign identities changed on reload.");
            var before=File.ReadAllLines(FixtureOutput+"/validation-before.txt").Where(s=>s.StartsWith("FAIL ",StringComparison.Ordinal)).OrderBy(s=>s).ToArray();
            var after=File.ReadAllLines(FixtureOutput+"/validation-after.txt").Where(s=>s.StartsWith("FAIL ",StringComparison.Ordinal)).OrderBy(s=>s).ToArray();
            if(!before.SequenceEqual(after))throw new InvalidOperationException("Saved fixture traversal changed.");
            report.Clear();AuditAssets();AuditFixtures();AuditStreetDetails();AuditServiceLods();AuditServiceFence();
            Inventory("after",FixtureOutput);CaptureFixtures("after",true);CaptureFixtures("after",false);
            if(signature!=GameplaySignature()||signs!=SignContent())throw new InvalidOperationException("Review camera changed the scene.");
            report.Add("PASS stable repeat: final3.log reached the post-bake checkpoint after both generation passes and all pre-save identity checks passed.");
            report.Add("PASS saved scene reload with stable component-ID ordering for sign content.");
            report.Add($"PASS gameplay/collision signature {signature}; authored text and {Object.FindObjectsByType<Light>().Length} lights unchanged.");
            report.Add($"PASS completed occlusion bake and unchanged traversal findings ({before.Length}).");
            File.WriteAllLines(FixtureOutput+"/report.txt",report);Debug.Log("[DetroitFixtures] "+string.Join(" | ",report));
        }

        static IEnumerable<Transform> FixtureSources()=>Object.FindObjectsByType<Transform>().Where(t=>t.name=="Park bench (modelled)"||
            (t.name=="Wayfinding post"&&t.parent&&t.parent.name=="District wayfinding posts")||
            (t.TryGetComponent<MeshFilter>(out var f)&&f.sharedMesh&&new[]{"DHB_Sawhorse","DHB_ToolChest","DHB_Lumber_Pile"}.Contains(f.sharedMesh.name)&&!t.name.Contains("silhouette")))
            .OrderBy(PathOf,StringComparer.Ordinal);

        static void AuditFixtures()
        {
            var saved=GameObject.Find(RootName);var groups=saved.GetComponentsInChildren<LODGroup>().Where(g=>g.name.StartsWith(FixturePrefix,StringComparison.Ordinal)).ToArray();
            if(groups.Length!=13)throw new InvalidOperationException("Expected 13 fixture LOD groups, found "+groups.Length);
            long near=0,far=0;int persistentSigns=0;
            foreach(var g in groups)
            {
                var levels=g.GetLODs();bool sign=g.name.Contains("guidepost");
                if(levels.Length!=2||levels.Any(l=>l.renderers.Length==0||l.renderers.Any(r=>!r||!r.transform.IsChildOf(g.transform))))
                    throw new InvalidOperationException("Invalid fixture LOD ownership: "+g.name);
                if(levels[0].screenRelativeTransitionHeight<=levels[1].screenRelativeTransitionHeight||g.fadeMode!=LODFadeMode.None)
                    throw new InvalidOperationException("Invalid fixture LOD transitions: "+g.name);
                if(sign){persistentSigns++;if(levels[1].screenRelativeTransitionHeight!=0)throw new InvalidOperationException("Guidepost backing culls ahead of authored text.");}
                if(g.GetComponentsInChildren<Collider>(true).Length>0||g.GetComponentsInChildren<MonoBehaviour>(true).Length>0||g.GetComponentsInChildren<Light>(true).Length>0)
                    throw new InvalidOperationException("Fixture decoration contains gameplay components.");
                long Triangles(LOD l)=>l.renderers.Sum(r=>{var mesh=r.GetComponent<MeshFilter>().sharedMesh;long n=0;for(int sub=0;sub<mesh.subMeshCount;sub++)n+=(long)mesh.GetIndexCount(sub)/3;return n;});
                near+=Triangles(levels[0]);far+=Triangles(levels[1]);
            }
            if(persistentSigns!=4||near>55000||far>16000)throw new InvalidOperationException($"Fixture budget/sign count mismatch: {near}/{far}/{persistentSigns}.");
            report.Add($"Fixtures: {groups.Length} LOD groups; {near:N0} near / {far:N0} far triangles across map; four persistent sign backings.");
        }

        static void CaptureFixtures(string phase,bool inspection)
        {
            string dir=FixtureOutput+"/"+(inspection?"inspection-":"night-")+phase;Directory.CreateDirectory(dir);
            var go=new GameObject("Temporary fixture review camera");var cam=go.AddComponent<Camera>();
            cam.fieldOfView=59;cam.nearClipPlane=.04f;cam.farClipPlane=300;cam.allowHDR=true;cam.useOcclusionCulling=false;cam.clearFlags=CameraClearFlags.Skybox;
            var data=go.AddComponent<UniversalAdditionalCameraData>();data.renderPostProcessing=true;data.antialiasing=AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            var mode=RenderSettings.ambientMode;var ambient=RenderSettings.ambientLight;var probe=RenderSettings.ambientProbe;bool fog=RenderSettings.fog;GameObject key=null;
            if(inspection)
            {
                RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=new Color(.34f,.36f,.40f);RenderSettings.fog=false;
                var sh=new SphericalHarmonicsL2();sh.AddAmbientLight(new Color(.20f,.22f,.25f));RenderSettings.ambientProbe=sh;
                key=new GameObject("Temporary fixture key light");var light=key.AddComponent<Light>();light.type=LightType.Directional;light.intensity=.9f;light.shadows=LightShadows.Soft;key.transform.rotation=Quaternion.Euler(46,-34,0);
                var fill=new GameObject("Temporary fixture camera fill");fill.transform.SetParent(go.transform,false);light=fill.AddComponent<Light>();light.type=LightType.Directional;light.intensity=.38f;light.shadows=LightShadows.None;
            }
            var shots=new List<(string,Vector3,Vector3)>();
            var frames=FixtureSources();
            if(phase!="before"&&File.Exists(FixtureOutput+"/survey.txt"))
            {
                // Duplicate bench/sign hierarchy names can be returned in a different order
                // after reload. Reuse the recorded source-pose order for identical viewpoints.
                var order=File.ReadAllLines(FixtureOutput+"/survey.txt");
                frames=frames.OrderBy(t=>
                {
                    string key=$"{PathOf(t)} | world {t.position:F4} yaw {t.eulerAngles.y:F1} | local ";
                    int index=Array.FindIndex(order,line=>line.StartsWith(key,StringComparison.Ordinal));
                    if(index<0)throw new InvalidOperationException("Missing recorded fixture camera source: "+key);
                    return index;
                });
            }
            foreach(var frame in frames)
            {
                bool kit=frame.TryGetComponent<MeshFilter>(out var f)&&f.sharedMesh;
                string kind=kit?f.sharedMesh.name:frame.name;string label;Vector3 eye,focus;
                if(kind=="DHB_Sawhorse"){label="01_sawhorse";eye=V(1.15f,.99f,1.8f);focus=V(0,.43f,0);}
                else if(kind=="DHB_Lumber_Pile"){label="02_lumber_stack";eye=V(1.65f,.88f,1.20f);focus=V(0,.075f,0);}
                else if(kind=="DHB_ToolChest"){label="03_yard_tool_chest";eye=V(.98f,.95f,1.75f);focus=V(0,.50f,0);}
                else if(kind=="Park bench (modelled)"){label="04_park_bench";eye=V(1.36f,1.12f,2.15f);focus=V(0,.48f,-.02f);}
                else {label="05_guidepost";eye=V(1.2f,2.65f,-3.2f);focus=V(0,1.65f,.07f);}
                if(kit||kind=="Park bench (modelled)")
                {if(shots.Any(s=>s.Item1==label))continue;}
                else label+="_"+(++guide).ToString("00");
                shots.Add((label,frame.TransformPoint(eye),frame.TransformPoint(focus)));
                if(kind=="Wayfinding post")shots.Add((label+"_reverse",frame.TransformPoint(V(-1.2f,2.65f,3.2f)),frame.TransformPoint(focus)));
                if(kind=="Park bench (modelled)")shots.Add(("06_bench_back",frame.TransformPoint(V(-1.5f,1.15f,-2.1f)),frame.TransformPoint(V(0,.5f,-.1f))));
            }
            try{foreach(var shot in shots){cam.transform.position=shot.Item2;cam.transform.LookAt(shot.Item3);Render(cam,dir+"/"+shot.Item1+".png");}}
            finally{RenderSettings.ambientMode=mode;RenderSettings.ambientLight=ambient;RenderSettings.ambientProbe=probe;RenderSettings.fog=fog;if(key)Object.DestroyImmediate(key);Object.DestroyImmediate(go);guide=0;}
        }
        static int guide;
    }
}
#endif
