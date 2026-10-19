#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using ProjectHollywood.Player;

namespace ProjectHollywood.UI
{
    public sealed class ArtSmokeCapture : MonoBehaviour
    {
        private string _directory;
        private string _mode;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Init()
        {
            var args=Environment.GetCommandLineArgs();int index=Array.IndexOf(args,"-artCapture");
            if(index<0||index+2>=args.Length)return;
            var capture=new GameObject("OptInArtCapture").AddComponent<ArtSmokeCapture>();
            capture._directory=args[index+1];capture._mode=args[index+2];DontDestroyOnLoad(capture.gameObject);capture.StartCoroutine(capture.Run());
        }
        private IEnumerator Capture(string name)
        {
            // Hidden Windows players can have a black presentation buffer.
            // Render the game camera and its UI explicitly into an offscreen
            // target so verification does not depend on desktop occlusion.
            var camera=Camera.main;
            if(camera==null)throw new InvalidOperationException("No game camera for art capture");
            var canvases=FindObjectsByType<Canvas>();
            var modes=new RenderMode[canvases.Length];var cameras=new Camera[canvases.Length];
            for(int i=0;i<canvases.Length;i++)
            {
                modes[i]=canvases[i].renderMode;cameras[i]=canvases[i].worldCamera;
                if(modes[i]==RenderMode.ScreenSpaceOverlay){canvases[i].renderMode=RenderMode.ScreenSpaceCamera;canvases[i].worldCamera=camera;canvases[i].planeDistance=camera.nearClipPlane+.1f;}
            }
            var target=new RenderTexture(1600,900,24);var previous=RenderTexture.active;var oldTarget=camera.targetTexture;
            camera.targetTexture=target;Canvas.ForceUpdateCanvases();yield return null;
            UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(camera,new UnityEngine.Rendering.RenderPipeline.StandardRequest{destination=target});RenderTexture.active=target;
            var texture=new Texture2D(1600,900,TextureFormat.RGB24,false);texture.ReadPixels(new Rect(0,0,1600,900),0,0);texture.Apply();
            File.WriteAllBytes(Path.Combine(_directory,name+".png"),texture.EncodeToPNG());Destroy(texture);
            camera.targetTexture=oldTarget;RenderTexture.active=previous;target.Release();Destroy(target);
            for(int i=0;i<canvases.Length;i++){canvases[i].renderMode=modes[i];canvases[i].worldCamera=cameras[i];}
            Debug.Log("[ArtCapture] Saved "+name);
        }
        private IEnumerator Run()
        {
            Directory.CreateDirectory(_directory);Screen.SetResolution(1600,900,false);
            yield return new WaitForSeconds(15);
            if(_mode=="menu")
            {
                yield return Capture("01_MainMenu");
                foreach(var page in new[]{"QUICK PLAY","JOIN GAME","OPTIONS","CREDITS"})
                {
                    var button=GameObject.Find("Nav_"+page)?.GetComponent<Button>();
                    if(button==null)throw new InvalidOperationException("Missing original menu action "+page);
                    button.onClick.Invoke();yield return null;yield return Capture("Menu_"+page.Replace(' ','_'));
                }
            }
            else
            {
                var player=NetworkPlayerCharacter.LocalPlayer;
                if(player==null)throw new InvalidOperationException("No live host character for art capture.");
                yield return Capture("02_OriginalMansion_Player");
                var cam=Camera.main;var actor=player.hunterVisualRoot;
                if(cam!=null&&actor!=null)
                {
                    cam.transform.position=player.transform.position+player.transform.forward*3.5f+Vector3.up*1.1f;
                    cam.transform.LookAt(player.transform.position+Vector3.up*.95f);
                    player.enabled=false;yield return null;yield return Capture("03_OriginalHunter");
                }
            }
            File.WriteAllText(Path.Combine(_directory,_mode+"_capture_complete.txt"),"Completed at "+DateTime.UtcNow.ToString("O"));
            Application.Quit();
        }
    }
}
#endif
