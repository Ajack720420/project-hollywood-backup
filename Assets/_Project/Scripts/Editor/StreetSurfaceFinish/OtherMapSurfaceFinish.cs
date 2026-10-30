#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object=UnityEngine.Object;

namespace ProjectHollywood.Editor.SurfaceArt
{
    public static partial class OtherMapSurfaceFinish
    {
        public const string Output="Recordings/OtherMaps_Pavement_2026-10-29";
        const string AssetRoot="Assets/_Project/OtherMapsPavement20261029";
        const string RootName="Pavement and ground contact — 2026-10-29";
        const string Mansion="Assets/_Project/Scenes/Mansion.unity";
        static readonly string[] Maps={"AfterParty","WhiteParty"};
        static string MapPath(string name)
        {
            if(!Maps.Contains(name)) throw new InvalidOperationException("Surface tool accepts AfterParty and WhiteParty only.");
            return "Assets/_Project/Scenes/"+name+".unity";
        }
        static Vector3 V(float x,float y,float z)=>new Vector3(x,y,z);
        static string PathOf(Transform t)=>t.parent?PathOf(t.parent)+"/"+t.name:t.name;
        static string Hash(string path)
        {using(var stream=File.OpenRead(path)) using(var sha=SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","");}
        [Serializable] sealed class ProtectedFile {public string path,hash;public long length,ticks;}
        [Serializable] sealed class Protection {public List<ProtectedFile> files=new List<ProtectedFile>();}
        static void ProtectMansion()
        {
            Directory.CreateDirectory(Output);string file=Output+"/mansion-protected.json";
            if(File.Exists(file)) {AssertMansion();return;}
            var paths=AssetDatabase.GetDependencies(Mansion,true).Concat(new[]{Mansion,Mansion+".meta","Assets/_Project/Resources/Navigation/Mansion.asset"})
                .Where(p=>p.StartsWith("Assets/",StringComparison.Ordinal)&&File.Exists(p)).Distinct().OrderBy(s=>s,StringComparer.Ordinal);
            var record=new Protection();
            foreach(var path in paths)
            {
                var info=new FileInfo(path);
                record.files.Add(new ProtectedFile {path=path,length=info.Length,hash=Hash(path)});
            }
            File.WriteAllText(file,JsonUtility.ToJson(record,true));
            if(Hash(Mansion)!="5A4F82D3C4C20972CCD3D2936EE045EC27ADAFB3ACC7C2FA6EF365D8B160ACAC") throw new InvalidOperationException("Mansion differs from the user's protected starting scene.");
        }
        static void AssertMansion()
        {
            var record=JsonUtility.FromJson<Protection>(File.ReadAllText(Output+"/mansion-protected.json"));
            foreach(var p in record.files)
            {
                var info=new FileInfo(p.path);
                if(!info.Exists||info.Length!=p.length||(p.hash!=null?Hash(p.path)!=p.hash:info.LastWriteTimeUtc.Ticks!=p.ticks))
                    throw new InvalidOperationException("Protected Mansion dependency changed: "+p.path);
            }
        }
        static string Signature()
        {
            var lines=new List<string>();
            foreach(var c in Object.FindObjectsByType<Collider>(FindObjectsInactive.Include))
                if(!AllowedCollision(c)) lines.Add(PathOf(c.transform)+"|"+c.transform.localToWorldMatrix.ToString("F6",CultureInfo.InvariantCulture)+"|"+EditorJsonUtility.ToJson(c));
            foreach(var c in Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include))
                if(c&&c.gameObject.scene.IsValid()) lines.Add(PathOf(c.transform)+"|"+c.transform.localToWorldMatrix.ToString("F6",CultureInfo.InvariantCulture)+"|"+c.GetType().FullName+"|"+EditorJsonUtility.ToJson(c));
            lines.Sort(StringComparer.Ordinal);using(var sha=SHA256.Create()) return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(string.Join("\n",lines))));
        }
        public static void Survey()
        {
            ProtectMansion();
            foreach(var map in Maps)
            {
                EditorSceneManager.OpenScene(MapPath(map),OpenSceneMode.Single);
                string dir=Output+"/"+map;Directory.CreateDirectory(dir);
                if(!File.Exists(dir+"/scene.before.unity")) File.Copy(MapPath(map),dir+"/scene.before.unity");
                File.WriteAllText(dir+"/gameplay-before.txt",Signature());
                var lines=new List<string>{"hierarchy\tmesh\tenabled\tcenter\tsize\tmaterial\tasset"};
                foreach(var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include).Where(r=>r.TryGetComponent<MeshFilter>(out var f)&&f.sharedMesh)
                    .OrderBy(r=>PathOf(r.transform),StringComparer.Ordinal))
                {
                    var m=r.GetComponent<MeshFilter>().sharedMesh;
                    if((r.bounds.max.y>.8f||r.bounds.min.y<-1f)&&!m.name.StartsWith("DHB_Drive_")&&!m.name.StartsWith("DHB_Walk_")&&!m.name.StartsWith("DHB_Curb_")) continue;
                    lines.Add($"{PathOf(r.transform)}\t{m.name}\t{r.enabled}\t{r.bounds.center:F4}\t{r.bounds.size:F4}\t{string.Join(";",r.sharedMaterials.Select(x=>x?x.name:"MISSING"))}\t{AssetDatabase.GetAssetPath(m)}");
                }
                File.WriteAllLines(dir+"/surfaces-before.tsv",lines);Capture(map,"before");
            }
            AssertMansion();Debug.Log("[OtherMapSurface] Both map surveys captured; Mansion and its dependencies preserved.");
        }
        public static void DiagnoseAfterParty()
        {
            ProtectMansion();activeMap="AfterParty";EditorSceneManager.OpenScene(MapPath(activeMap),OpenSceneMode.Single);
            var all=Object.FindObjectsByType<MeshRenderer>();var lawn=all.Where(r=>r.enabled&&r.sharedMaterials.Any(m=>m&&m.name.Contains("Drought_lawn"))).ToArray();
            var root=GameObject.Find(RootName);var paved=root.GetComponentsInChildren<MeshRenderer>().Where(r=>r.sharedMaterial&&r.sharedMaterial.name.Contains("Broom_concrete")).ToArray();
            var lines=new List<string>();
            foreach(var r in lawn.Concat(paved))
            {
                var mesh=r.GetComponent<MeshFilter>().sharedMesh;var vv=mesh.vertices.Select(r.transform.TransformPoint).ToArray();var ii=mesh.triangles;int up=0,down=0;
                for(int i=0;i<ii.Length;i+=3) {float ny=Vector3.Cross(vv[ii[i+1]]-vv[ii[i]],vv[ii[i+2]]-vv[ii[i]]).normalized.y;if(ny>.8f) up++;if(ny<-.8f) down++;}
                lines.Add($"{PathOf(r.transform)} | {r.sharedMaterial.name} | {r.bounds.center:F5} / {r.bounds.size:F5} | up {up}, down {down}, triangles {ii.Length/3}");
            }
            File.WriteAllLines(Output+"/AfterParty/diagnostic-surfaces.txt",lines);
            var saved=paved.Select(r=>r.sharedMaterials).ToArray();var solid=new Material(Shader.Find("Universal Render Pipeline/Lit"));solid.SetColor("_BaseColor",new Color(.85f,.13f,.6f));solid.SetFloat("_Smoothness",.1f);
            try
            {
                foreach(var r in lawn) r.enabled=false;Capture(activeMap,"diagnostic-without-lawns");foreach(var r in lawn) r.enabled=true;
                foreach(var r in paved) r.sharedMaterial=solid;Capture(activeMap,"diagnostic-solid-pavement");
            }
            finally {foreach(var r in lawn) r.enabled=true;for(int i=0;i<paved.Length;i++) paved[i].sharedMaterials=saved[i];Object.DestroyImmediate(solid);}
            AssertMansion();
        }
        static void Capture(string map,string phase)
        {
            string dir=Output+"/"+map+"/"+phase;Directory.CreateDirectory(dir);
            var shots=new List<(string,Vector3,Vector3)>();
            if(map=="AfterParty")
            {
                int index=0;
                foreach(var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include).Where(r=>r.TryGetComponent<MeshFilter>(out var f)&&f.sharedMesh&&f.sharedMesh.name=="DHB_Drive_Apron").OrderBy(r=>PathOf(r.transform),StringComparer.Ordinal))
                {
                    var t=r.transform;var at=t.position+t.forward*3+t.right*1.8f+Vector3.up*1.65f;
                    shots.Add(($"{++index:00}_driveway",at,t.position-t.forward*2+Vector3.up*.04f));
                }
                shots.Add(("07_ave_corner",V(0,8,-1),V(0,.05f,-14)));
                shots.Add(("08_parking_entrance",V(56,1.7f,3),V(56,.07f,13)));
                shots.Add(("09_storefront_plaza",V(23,1.65f,6),V(35,.10f,14)));
                shots.Add(("10_sidewalk_run",V(6.2f,1.65f,-30),V(8.3f,.04f,-49)));
                shots.Add(("11_court_edge",V(41.5f,1.65f,-37),V(47,.04f,-41)));
                shots.Add(("12_overview",V(27,34,-1),V(0,0,-30)));
                shots.Add(("13_parking_crossover",V(51.2f,1.65f,3.5f),V(53,.08f,10.5f)));
                shots.Add(("14_woodland_sidewalk_grade",V(6.5f,1.65f,-71),V(8.25f,.20f,-66)));
            }
            else shots.AddRange(new[]{
                ("01_street_corner",V(11,1.8f,3.4f),V(11,.11f,10)),
                ("02_park_entrance",V(14,1.7f,-6),V(21,.14f,-18)),
                ("03_park_side_gate",V(9.3f,1.65f,-42),V(19,.16f,-42)),
                ("04_park_path_edge",V(25,.7f,-37),V(28.5f,.14f,-38)),
                ("05_winter_garden",V(32,1.7f,32),V(35,.16f,39)),
                ("06_mews_drive",V(18,1.7f,54),V(33,.08f,56)),
                ("07_curb_contact",V(-30,.7f,3.5f),V(-30,.11f,5.3f)),
                ("08_overview",V(56,34,8),V(33,0,-27)),
                ("09_mews_road_entrance",V(4.5f,1.65f,54.3f),V(14,.09f,56))});
            var go=new GameObject("Temporary pavement inspection camera");var camera=go.AddComponent<Camera>();camera.fieldOfView=62;camera.nearClipPlane=.035f;camera.farClipPlane=280;camera.allowHDR=true;camera.useOcclusionCulling=false;camera.clearFlags=CameraClearFlags.Skybox;
            go.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing=true;
            var mode=RenderSettings.ambientMode;var ambient=RenderSettings.ambientLight;bool fog=RenderSettings.fog;
            var key=new GameObject("Temporary neutral surface inspection light");var light=key.AddComponent<Light>();light.type=LightType.Directional;light.intensity=.75f;light.shadows=LightShadows.Soft;key.transform.rotation=Quaternion.Euler(48,-38,0);
            RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=new Color(.3f,.33f,.38f);RenderSettings.fog=false;
            try {foreach(var shot in shots) {camera.transform.position=shot.Item2;camera.transform.LookAt(shot.Item3);NeighborhoodArt.DetroitVisualPolish.Render(camera,dir+"/"+shot.Item1+".png");}}
            finally {RenderSettings.ambientMode=mode;RenderSettings.ambientLight=ambient;RenderSettings.fog=fog;Object.DestroyImmediate(key);Object.DestroyImmediate(go);}
        }
    }
}
#endif
