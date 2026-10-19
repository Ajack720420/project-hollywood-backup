#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;

namespace ProjectHollywood.Editor
{
    public static class SourceMapCaptures
    {
        static string Folder=>Path.GetFullPath("../Porting/ArtRecovery/MapAccuracy/Visuals");
        static void Capture(Camera camera,string name)
        {
            Directory.CreateDirectory(Folder);var rt=new RenderTexture(1600,900,24);var old=RenderTexture.active;var texture=new Texture2D(1600,900,TextureFormat.RGB24,false);
            try { var bridge=UnityEngine.Object.FindFirstObjectByType<SceneExposureBridge>();if(bridge!=null)bridge.AdaptImmediately(camera);for(int i=0;i<3;i++)RenderPipeline.SubmitRenderRequest(camera,new RenderPipeline.StandardRequest { destination=rt });RenderTexture.active=rt;texture.ReadPixels(new Rect(0,0,1600,900),0,0);texture.Apply();File.WriteAllBytes(Path.Combine(Folder,name+".png"),texture.EncodeToPNG()); }
            finally { RenderTexture.active=old;UnityEngine.Object.DestroyImmediate(texture);rt.Release();UnityEngine.Object.DestroyImmediate(rt); }
        }
        static Camera View(Vector3 position,Vector3 target,bool orthographic=false,float size=30)
        {
            var go=new GameObject("TemporarySourceAuditCamera");var camera=go.AddComponent<Camera>();go.transform.position=position;go.transform.LookAt(target,orthographic?Vector3.forward:Vector3.up);camera.nearClipPlane=.05f;camera.farClipPlane=3000;camera.fieldOfView=65;camera.orthographic=orthographic;camera.orthographicSize=size;camera.clearFlags=CameraClearFlags.Skybox;camera.allowHDR=true;camera.GetUniversalAdditionalCameraData().renderPostProcessing=true;return camera;
        }
        public static void CaptureAll()
        {
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/Mansion.unity",OpenSceneMode.Single);
            var visible=UnityEngine.Object.FindObjectsByType<RecoveredPlacementInfo>().Where(i=>i.GetComponent<Renderer>()!=null&&i.GetComponent<Renderer>().enabled&&!i.sourcePackage.Contains("UltraDynamicSky")).Select(i=>i.GetComponent<Renderer>()).ToArray();
            var bounds=visible[0].bounds;foreach(var renderer in visible)bounds.Encapsulate(renderer.bounds);
            float size=Mathf.Max(bounds.extents.z,bounds.extents.x/(1600f/900))*1.08f;
            var overview=View(bounds.center+Vector3.up*600,bounds.center,true,size);Capture(overview,"01_Mansion_WholeMap");UnityEngine.Object.DestroyImmediate(overview.gameObject);
            var exterior=View(new Vector3(-38,13,-37),new Vector3(-6,0,-3));Capture(exterior,"02_Mansion_Exterior_Ground");UnityEngine.Object.DestroyImmediate(exterior.gameObject);
            var match=UnityEngine.Object.FindFirstObjectByType<MatchStateNetwork>();var feet=match.hunterSpawnPoints[2].position;
            var interior=View(feet+Vector3.up*1.6f,feet+Vector3.up*1.6f+new Vector3(1,0,1));Capture(interior,"03_Mansion_Interior");UnityEngine.Object.DestroyImmediate(interior.gameObject);
            var palm=visible.First(r=>r.GetComponent<RecoveredPlacementInfo>().sourcePackage.ToLowerInvariant().Contains("palm"));float distance=Mathf.Max(4,palm.bounds.size.y)*1.3f;
            var foliage=View(palm.bounds.center+new Vector3(-distance,.1f*distance,-distance),palm.bounds.center);Capture(foliage,"05_Mansion_SourceFoliage");UnityEngine.Object.DestroyImmediate(foliage.gameObject);
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/MainMenu.unity",OpenSceneMode.Single);EditorUtility.UnloadUnusedAssetsImmediate();GC.Collect();
            var actor=UnityEngine.Object.FindFirstObjectByType<RecoveredCharacterAnimation>();actor.idle.SampleAnimation(actor.gameObject,0);
            Capture(Camera.main,"04_MainMenu_SourceCamera");
            Debug.Log("[SourceMapCaptures] Fresh whole-map/exterior/interior/source-camera images saved to "+Folder);
        }
        public static void ReconcileAndCapture() { SourceGameplayAudit.ApplyAndAudit();CaptureAll(); }
    }
}
#endif
