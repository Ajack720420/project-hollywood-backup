#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor
{
    public static partial class OtherLevelsTreePolish
    {
        public const string Output="Recordings/OtherLevel_Trees_2026-10-29";
        const string Assets="Assets/_Project/OtherLevelTreeQuality";
        const string SceneFolder="Assets/_Project/Scenes/";
        static readonly string[] Levels={"WhiteParty","AfterParty"};
        const string ProtectedScene=SceneFolder+"Mansion.unity";

        [Serializable] class FileRecord { public string path,sha256; }
        [Serializable] class ProtectedFiles { public FileRecord[] files; }
        static string Digest(string path)
        {
            using(var hash=SHA256.Create()) using(var file=File.OpenRead(path)) return BitConverter.ToString(hash.ComputeHash(file)).Replace("-","").ToLowerInvariant();
        }

        static void ProtectMansion()
        {
            Directory.CreateDirectory(Output);
            string manifest=Output+"/mansion-protected-files.json";
            if(File.Exists(manifest)) { CheckMansion(); return; }
            var paths=new HashSet<string>(AssetDatabase.GetDependencies(ProtectedScene,true).Where(File.Exists),StringComparer.Ordinal);
            foreach(var path in paths.ToArray()) if(File.Exists(path+".meta")) paths.Add(path+".meta");
            string folder=SceneFolder+"Mansion";
            if(Directory.Exists(folder)) foreach(var path in Directory.GetFiles(folder,"*",SearchOption.AllDirectories)) paths.Add(path.Replace('\\','/'));
            paths.Add(ProtectedScene); paths.Add(ProtectedScene+".meta");
            var record=new ProtectedFiles {files=paths.OrderBy(p=>p,StringComparer.Ordinal).Select(p=>new FileRecord {path=p,sha256=Digest(p)}).ToArray()};
            File.WriteAllText(manifest,JsonUtility.ToJson(record,true));
            Debug.Log($"[OtherLevelTrees] Protected Mansion and {record.files.Length} dependency/source files; no Mansion scene was opened.");
        }

        static void CheckMansion()
        {
            var record=JsonUtility.FromJson<ProtectedFiles>(File.ReadAllText(Output+"/mansion-protected-files.json"));
            foreach(var file in record.files) if(!File.Exists(file.path) || Digest(file.path)!=file.sha256) throw new InvalidOperationException("Protected Mansion file changed: "+file.path);
            File.WriteAllText(Output+"/mansion-verification.txt",$"PASS Mansion.unity and all {record.files.Length} protected scene/dependency files are byte-identical.\nMansion scene was never opened, saved, regenerated or baked by this pass.\n");
        }

        static void Guard()
        {
            var scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            if(!Levels.Contains(scene.name) || scene.path!=SceneFolder+scene.name+".unity") throw new InvalidOperationException("Tree pass only permits WhiteParty and AfterParty.");
        }
        static string PathOf(Transform t) => t.parent ? PathOf(t.parent)+"/"+t.name : t.name;
        static bool Under(Transform t,string name) { for(;t;t=t.parent) if(t.name==name) return true; return false; }
        static bool Visible(Renderer r) => r.enabled && r.gameObject.activeInHierarchy;
        static MeshRenderer[] Trees() => Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include,FindObjectsSortMode.None)
            .Where(r=>r.TryGetComponent<MeshFilter>(out var f) && f.sharedMesh &&
                (r.name.StartsWith("Winter_tree_",StringComparison.Ordinal) && r.name.EndsWith("_bark",StringComparison.Ordinal)
                 || r.name=="Evergreen_bark" || f.sharedMesh.name.StartsWith("DHB_Tree",StringComparison.Ordinal)
                 || Under(r.transform,"Palm") || Under(r.transform,"Italian cypress"))).ToArray();

        public static void Survey()
        {
            ProtectMansion(); var log=new StringBuilder();
            foreach(string level in Levels)
            {
                string path=SceneFolder+level+".unity";
                if(!File.Exists(Output+"/"+level+".before.unity")) File.Copy(path,Output+"/"+level+".before.unity");
                EditorSceneManager.OpenScene(path,OpenSceneMode.Single); Guard();
                var trees=Trees(); log.AppendLine($"{level}: {trees.Length} tree renderers, {trees.Count(Visible)} enabled.");
                var rows=new List<string>{"path\tmesh\tasset\tposition\trotation\tscale\tbounds\tmaterials"};
                foreach(var r in trees)
                {
                    var f=r.GetComponent<MeshFilter>();
                    rows.Add($"{PathOf(r.transform)}\t{f.sharedMesh.name}\t{AssetDatabase.GetAssetPath(f.sharedMesh)}\t{r.transform.position:F4}\t{r.transform.eulerAngles:F4}\t{r.transform.lossyScale:F4}\t{r.bounds}\t{string.Join(";",r.sharedMaterials.Select(m=>m?AssetDatabase.GetAssetPath(m):"MISSING"))}");
                }
                File.WriteAllLines(Output+"/"+level+"-trees-before.tsv",rows);
                foreach(var group in trees.GroupBy(r=>r.GetComponent<MeshFilter>().sharedMesh))
                {
                    var mesh=group.Key; var r=group.First();
                    log.AppendLine($"  {mesh.name}: {group.Count()} instances, {mesh.vertexCount} vertices, {mesh.subMeshCount} slots; local {mesh.bounds}; transform {r.transform.position:F3}/{r.transform.eulerAngles:F2}/{r.transform.lossyScale:F4}");
                    var uv=mesh.uv;
                    for(int s=0;s<mesh.subMeshCount;s++)
                    {
                        var indices=mesh.GetTriangles(s).Distinct().ToArray();
                        log.AppendLine($"    slot {s}: indices {mesh.GetIndexCount(s)}; {mesh.GetSubMesh(s).bounds}; material {(s<r.sharedMaterials.Length?r.sharedMaterials[s]?.name:"MISSING")}; UV {indices.Min(i=>uv[i].x):F2}..{indices.Max(i=>uv[i].x):F2}, {indices.Min(i=>uv[i].y):F2}..{indices.Max(i=>uv[i].y):F2}");
                    }
                }
                foreach(var c in Object.FindObjectsByType<Collider>(FindObjectsSortMode.None).Where(c=>c.name.Contains("ground",StringComparison.OrdinalIgnoreCase)||c.name.Contains("snow",StringComparison.OrdinalIgnoreCase)||c.name.Contains("terrain",StringComparison.OrdinalIgnoreCase)))log.AppendLine("Ground: "+PathOf(c.transform)+" "+c.bounds);
                Capture(level,"before");
            }
            File.WriteAllText(Output+"/survey.txt",log.ToString()); CheckMansion(); Debug.Log("[OtherLevelTrees] Survey complete.\n"+log);
        }

        static Vector3 Foot(MeshRenderer r,int submesh=0,Mesh original=null)
        {
            var mesh=original?original:r.GetComponent<MeshFilter>().sharedMesh; var vertices=mesh.vertices;
            var points=mesh.GetTriangles(submesh).Distinct().Select(i=>r.transform.TransformPoint(vertices[i])).ToArray();
            float bottom=points.Min(p=>p.y); var low=points.Where(p=>p.y<bottom+.025f).ToArray();
            return new Vector3(low.Average(p=>p.x),bottom,low.Average(p=>p.z));
        }

        static void Capture(string level,string label)
        {
            Guard(); string folder=Output+"/"+level+"/"+label; Directory.CreateDirectory(folder);
            var go=new GameObject("Temporary tree review camera"); var cam=go.AddComponent<Camera>();
            cam.fieldOfView=58; cam.nearClipPlane=.045f; cam.farClipPlane=350; cam.allowHDR=true; cam.useOcclusionCulling=false;
            cam.clearFlags=CameraClearFlags.Skybox;
            var data=go.AddComponent<UniversalAdditionalCameraData>(); data.renderPostProcessing=true; data.antialiasing=AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            var views=new List<(string,Vector3,Vector3)>(); var trees=Trees().Where(Visible).ToArray();
            string bindingFile=Output+"/"+level+"-tree-bindings.json";
            var bindings=File.Exists(bindingFile)?JsonUtility.FromJson<Bindings>(File.ReadAllText(bindingFile)):null;
            Vector3 CameraFoot(MeshRenderer r,int slot=0)
            {
                string id=GlobalObjectId.GetGlobalObjectIdSlow(r).ToString();var record=bindings?.trees.FirstOrDefault(b=>b.renderer==id);
                return Foot(r,slot,record!=null?LoadMesh(record.mesh,record.meshName):null);
            }
            if(level=="WhiteParty")
            {
                views.Add(("winter_park",new Vector3(13,2,-24),new Vector3(20,4,-36)));
                views.Add(("christmas_tree",new Vector3(31,2.8f,-18.5f),new Vector3(41,4.6f,-25.5f)));
                var tree=trees.Where(r=>r.name.StartsWith("Winter_tree_",StringComparison.Ordinal)).OrderBy(r=>(r.bounds.center-new Vector3(20,3,-36)).sqrMagnitude).First();
                var foot=CameraFoot(tree); views.Add(("winter_bark",foot+new Vector3(1.3f,1,1.55f),foot+Vector3.up*1.1f));
                views.Add(("snow_contact",foot+new Vector3(1,.55f,1.3f),foot+Vector3.up*.18f));
            }
            else
            {
                views.Add(("palm_avenue",new Vector3(-24,1.75f,-3.5f),new Vector3(10,6,8)));
                var broad=trees.Where(r=>r.GetComponent<MeshFilter>().sharedMesh.name.StartsWith("DHB_Tree",StringComparison.Ordinal)).OrderBy(r=>(r.transform.position-new Vector3(-55,0,-12)).sqrMagnitude).FirstOrDefault();
                if(broad) { var foot=CameraFoot(broad); views.Add(("woodland_bark",foot+new Vector3(1.8f,1,2),foot+Vector3.up*1.15f)); views.Add(("woodland_contact",foot+new Vector3(1.5f,.7f,1.8f),foot+Vector3.up*.2f)); }
                var palm=trees.Where(r=>Under(r.transform,"Palm")).OrderBy(r=>(r.bounds.center-new Vector3(-20,8,7)).sqrMagnitude).FirstOrDefault();
                if(palm)
                {
                    int slot=Array.FindIndex(palm.sharedMaterials,m=>m && (m.name.Contains("Trunk",StringComparison.OrdinalIgnoreCase)||m.name.Contains("Palm bark",StringComparison.OrdinalIgnoreCase)));
                    var foot=CameraFoot(palm,Mathf.Max(0,slot)); views.Add(("palm_bark",foot+new Vector3(1.4f,1.2f,1.7f),foot+Vector3.up*1.35f));
                }
            }
            var mode=RenderSettings.ambientMode; var light=RenderSettings.ambientLight; var fog=RenderSettings.fog; GameObject lamp=null;
            try
            {
                foreach(bool inspection in new[]{false,true})
                {
                    if(inspection)
                    {
                        RenderSettings.ambientMode=AmbientMode.Flat; RenderSettings.ambientLight=new Color(.34f,.36f,.40f); RenderSettings.fog=false;
                        lamp=new GameObject("Temporary tree inspection light"); var l=lamp.AddComponent<Light>(); l.type=LightType.Directional; l.intensity=.9f; l.shadows=LightShadows.Soft; lamp.transform.rotation=Quaternion.Euler(46,-34,0);
                    }
                    foreach(var view in views) { cam.transform.position=view.Item2; cam.transform.LookAt(view.Item3); Render(cam,folder+"/"+view.Item1+(inspection?"_inspection":"_night")+".png"); }
                }
            }
            finally {RenderSettings.ambientMode=mode;RenderSettings.ambientLight=light;RenderSettings.fog=fog;if(lamp)Object.DestroyImmediate(lamp);Object.DestroyImmediate(go);}
        }

        static void Render(Camera cam,string path)
        {
            var hdr=new RenderTexture(1600,900,24,RenderTextureFormat.DefaultHDR); var ldr=RenderTexture.GetTemporary(1600,900,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
            var old=RenderTexture.active;var picture=new Texture2D(1600,900,TextureFormat.RGB24,false);cam.targetTexture=hdr;
            try { for(int i=0;i<3;i++)RenderPipeline.SubmitRenderRequest(cam,new RenderPipeline.StandardRequest{destination=hdr});Graphics.Blit(hdr,ldr);RenderTexture.active=ldr;picture.ReadPixels(new Rect(0,0,1600,900),0,0);picture.Apply();File.WriteAllBytes(path,picture.EncodeToPNG()); }
            finally {RenderTexture.active=old;cam.targetTexture=null;RenderTexture.ReleaseTemporary(ldr);hdr.Release();Object.DestroyImmediate(hdr);Object.DestroyImmediate(picture);}
        }
    }
}
#endif
