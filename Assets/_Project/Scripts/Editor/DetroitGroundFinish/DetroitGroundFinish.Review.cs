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
    public static partial class DetroitGroundFinish
    {
        public const string RootName="28 Ground finish — pavement and lawn transitions";
        public const string AssetRoot="Assets/_Project/DetroitGroundFinish";
        public const string Output="Recordings/Detroit_PavementConnections_2026-10-29";
        const string ScenePath=DetroitVisualPolish.ScenePath;

        public static void Survey()
        {
            Directory.CreateDirectory(Output);
            EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            if(!File.Exists(Output+"/DetroitNeighborhood.before.unity")) File.Copy(ScenePath,Output+"/DetroitNeighborhood.before.unity");
            DetroitVisualPolish.Inventory("before",Output);
            var lines=new List<string>();var seen=new HashSet<string>();
            foreach(var r in Object.FindObjectsByType<MeshRenderer>().Where(r=>r.enabled))
            {
                var f=r.GetComponent<MeshFilter>();if(!f || !f.sharedMesh) continue;
                string name=f.sharedMesh.name;
                bool pavement=name.StartsWith("DHB_Walk_")||name.StartsWith("DHB_Drive_")||r.name=="Side pedestrian connection"||r.name=="Central pedestrian cut through";
                bool grass=name=="DHB_Grass_Clump_A"||name=="DHB_Grass_Clump_B";
                if(!pavement && !grass) continue;
                if(!seen.Add(name)) continue;
                var mesh=f.sharedMesh;int up=0;var v=mesh.vertices;var indices=mesh.triangles;
                for(int i=0;i<indices.Length;i+=3) if(Vector3.Cross(v[indices[i+1]]-v[indices[i]],v[indices[i+2]]-v[indices[i]]).normalized.y>.5f) up++;
                lines.Add($"{name}: {mesh.vertexCount} vertices, {indices.Length/3} triangles, {up} upward. Local bounds {mesh.bounds.center:F4} / {mesh.bounds.size:F4}. Materials {string.Join(";",r.sharedMaterials.Select(m=>m?m.name+" ["+m.shader.name+"]":"MISSING"))}");
                foreach(var p in v.Distinct().Take(16)) lines.Add("  "+p.ToString("F4"));
            }
            File.WriteAllLines(Output+"/source-meshes.txt",lines);
            Capture("before",true);
        }

        public static void CaptureSaved()
        {EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);Audit();Capture("after",true);Capture("after",false);}

        static Vector3 V(float x,float y,float z)=>new Vector3(x,y,z);
        static void Capture(string phase,bool inspection)
        {
            string dir=Output+"/"+(inspection?"inspection-":"night-")+phase;Directory.CreateDirectory(dir);
            var go=new GameObject("Temporary Detroit pavement review camera");var cam=go.AddComponent<Camera>();
            cam.fieldOfView=60;cam.nearClipPlane=.035f;cam.farClipPlane=300;cam.allowHDR=true;cam.useOcclusionCulling=false;cam.clearFlags=CameraClearFlags.Skybox;
            var data=go.AddComponent<UniversalAdditionalCameraData>();data.renderPostProcessing=true;data.antialiasing=AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            var mode=RenderSettings.ambientMode;var ambient=RenderSettings.ambientLight;bool fog=RenderSettings.fog;GameObject key=null;
            if(inspection)
            {
                RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=new Color(.34f,.36f,.40f);RenderSettings.fog=false;
                key=new GameObject("Temporary neutral pavement inspection light");var l=key.AddComponent<Light>();l.type=LightType.Directional;l.intensity=.9f;l.shadows=LightShadows.Soft;key.transform.rotation=Quaternion.Euler(46,-34,0);
                var fill=new GameObject("Temporary pavement camera fill");fill.transform.SetParent(go.transform,false);l=fill.AddComponent<Light>();l.type=LightType.Point;l.intensity=.85f;l.range=5;l.shadows=LightShadows.None;
            }
            var shots=new[] {
                ("01_north_sidewalk",V(-37,1.75f,6.9f),V(-25,.035f,8.9f)),
                ("02_sidewalk_lawn_close",V(-33,.70f,6.9f),V(-32,.025f,7.7f)),
                ("03_front_walk_junction",V(-13.3f,1.5f,7.7f),V(-12.5f,.04f,11.7f)),
                ("04_driveway_apron",V(-20.8f,1.5f,4.4f),V(-23.8f,.02f,8.5f)),
                ("05_concrete_drive_edge",V(-21.8f,1.15f,16),V(-23.3f,.025f,20.4f)),
                ("06_asphalt_drive_edge",V(36,1.4f,12.1f),V(38.2f,.04f,18.4f)),
                ("07_apron_sidewalk_crossing",V(-2.1f,1.55f,6),V(-3.8f,.025f,10.5f)),
                ("08_south_sidewalk",V(33,1.65f,-5.7f),V(21,.035f,-8.25f)),
                ("09_west_path",V(-42.7f,1.65f,-12),V(-44,.06f,8)),
                ("10_central_cut_through",V(-1.2f,1.5f,29),V(0,.07f,20)),
                ("11_east_path",V(46.4f,1.65f,5),V(44.2f,.06f,18)),
                ("12_ground_overview",V(-37,20,-1),V(-14,0,12)),
                ("13_garage_pad",V(38.3f,1.5f,25),V(37.9f,.04f,29.8f)),
                ("14_asphalt_lawn_close",V(36.7f,.60f,16),V(37.2f,.025f,17)),
                ("15_lawn_player_height",V(-21.8f,1.65f,16),V(-23.3f,.10f,20.4f)),
                ("16_lawn_blades_close",V(-21.2f,.40f,16.4f),V(-21.0f,.10f,17.4f)),
                ("17_backyard_grass_overview",V(-20,12,15),V(-28,0,26)),
            };
            try {foreach(var shot in shots) {cam.transform.position=shot.Item2;cam.transform.LookAt(shot.Item3);DetroitVisualPolish.Render(cam,dir+"/"+shot.Item1+".png");}}
            finally {RenderSettings.ambientMode=mode;RenderSettings.ambientLight=ambient;RenderSettings.fog=fog;if(key) Object.DestroyImmediate(key);Object.DestroyImmediate(go);}
            Debug.Log("[DetroitGroundFinish] Captured "+dir);
        }
    }
}
#endif
