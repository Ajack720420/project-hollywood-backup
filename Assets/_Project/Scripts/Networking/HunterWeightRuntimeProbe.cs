#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEngine;
using UnityEngine.SceneManagement;
using ProjectHollywood.Player;
using ProjectHollywood.Gameplay;

namespace ProjectHollywood.Networking
{
    // Installed only by an explicit command-line flag in a Development build.
    // No RPC, role, inventory, settings, transform or saved asset is changed.
    public sealed class HunterWeightRuntimeProbe : MonoBehaviour
    {
        [Serializable] sealed class Check { public string name,detail;public bool passed;public int frame; }
        [Serializable] sealed class Report
        {
            public string status="running",mode,scene,error="",roleBefore,roleAfter,assemblySha256,originalFingerprint;
            public int qualityBefore,qualityAfter,startFrame,endFrame;
            public string cameraFollowPhase;
            public float cameraFollowDistance,cameraFollowAngle,cameraFollowWaitSeconds;
            public int cameraFollowFrames;
            public bool manuallyAppliesOrReleasesWeights=false,usesSendMessage=false;
            public string switchScope="Actual saved visual roots are switched with SetActive; network Role is deliberately unchanged.";
            public Check[] checks=Array.Empty<Check>();
            public string[] captures=Array.Empty<string>();
        }
        string _folder,_mode;bool _quit,_baselineSaved,_restored;
        Report _report;readonly List<Check> _checks=new List<Check>();readonly List<GameObject> _clones=new List<GameObject>();
        GameObject _hunter,_survivor;bool _hunterActive,_survivorActive,_bridgeEnabled,_ownerEnabled;
        NetworkPlayerCharacter _owner;RecoveredHunterWeights _bridge;
        SkinWeights _quality;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            var args=Environment.GetCommandLineArgs();int flag=Array.IndexOf(args,"-hunterWeightProbe");
            if(flag<0)return;
            if(flag+2>=args.Length || (args[flag+2]!="menu" && args[flag+2]!="gameplay")) { Debug.LogError("-hunterWeightProbe requires <output-directory> <menu|gameplay>");return; }
            var go=new GameObject("OptInHunterWeightRuntimeProbe");DontDestroyOnLoad(go);
            var probe=go.AddComponent<HunterWeightRuntimeProbe>();probe._folder=Path.GetFullPath(args[flag+1]);probe._mode=args[flag+2];probe._quit=Array.IndexOf(args,"-hunterWeightProbeQuit")>=0;
            Directory.CreateDirectory(probe._folder);probe.StartCoroutine(probe.Drive());
        }
        void Record(string name,bool okay,string detail="")
        {
            _checks.Add(new Check { name=name,passed=okay,detail=detail,frame=Time.frameCount });Write();
            if(!okay)throw new InvalidOperationException(name+": "+detail);
        }
        void Write()
        {
            _report.checks=_checks.ToArray();_report.endFrame=Time.frameCount;
            File.WriteAllText(Path.Combine(_folder,"hunter_weight_runtime_"+_mode+".json"),JsonUtility.ToJson(_report,true));
        }
        void CaptureFrame(string label)
        {
            var frame=ScreenCapture.CaptureScreenshotAsTexture();
            if(frame==null)throw new InvalidOperationException("Rendered frame capture unavailable");
            try
            {
                string path=Path.Combine(_folder,_mode+"_"+label+".png");
                File.WriteAllBytes(path,frame.EncodeToPNG());
                var pixels=frame.GetPixels32();double sum=0,squares=0;
                foreach(var pixel in pixels)
                {
                    double value=(pixel.r+pixel.g+pixel.b)/3.0;sum+=value;squares+=value*value;
                }
                double mean=sum/pixels.Length,variance=Math.Max(0,squares/pixels.Length-mean*mean);
                _report.captures=_report.captures.Concat(new[]{path}).ToArray();
                Record("rendered_"+label+"_capture",frame.width>=640 && frame.height>=360 && variance>9,
                    "path="+path+"; size="+frame.width+"x"+frame.height+"; variance="+variance.ToString("F3"));
            }
            finally { Destroy(frame); }
        }
        IEnumerator Drive()
        {
            _quality=QualitySettings.skinWeights;_report=new Report { mode=_mode,qualityBefore=(int)_quality,startFrame=Time.frameCount };
            string assembly=Path.Combine(Application.dataPath,"Managed/Assembly-CSharp.dll");
            if(File.Exists(assembly))using(var sha=SHA256.Create())using(var input=File.OpenRead(assembly))_report.assemblySha256=BitConverter.ToString(sha.ComputeHash(input)).Replace("-","").ToLowerInvariant();
            Write();var steps=ExerciseSavedVisuals();
            while(true)
            {
                object next;bool moved;
                try { moved=steps.MoveNext();next=moved?steps.Current:null; }
                catch(Exception error) { _report.error=error.GetBaseException().Message;break; }
                if(!moved)break;yield return next;
            }
            (steps as IDisposable)?.Dispose();Restore();
            // Destroy(Object) is deferred. Two real PlayerLoop frames cross the
            // intervening end-of-frame even in a headless standalone player.
            yield return null;yield return null;
            _report.qualityAfter=(int)QualitySettings.skinWeights;
            if(QualitySettings.skinWeights!=_quality)_report.error+=" Global quality changed during probe.";
            _report.status=string.IsNullOrEmpty(_report.error)&&_checks.All(c=>c.passed)?"passed":"failed";Write();
            Debug.Log("[HunterWeightRuntimeProbe] "+_mode+" "+_report.status+"; "+_checks.Count+" checks; "+_report.error);
            if(_quit)Application.Quit(_report.status=="passed"?0:1);
        }
        static int OwnedCount()=>Resources.FindObjectsOfTypeAll<Mesh>().Count(m=>m.name=="OriginalHunter_FullSourceWeights");
        void FullWeights(string label,SkinnedMeshRenderer renderer)
        {
            var counts=renderer.sharedMesh.GetBonesPerVertex();int over=0,max=0;
            for(int i=0;i<counts.Length;i++) { max=Math.Max(max,counts[i]);if(counts[i]>4)over++; }
            Record(label,counts.Length==187293 && max==8 && over==8372 && renderer.quality==SkinQuality.Auto,"vertices="+counts.Length+" max="+max+" over4="+over);
        }
        GameObject DisposableCopy()
        {
            // Copy only the inactive saved presentation root, whose mesh has
            // already been restored to the immutable imported source asset.
            var clone=Instantiate(_hunter,transform,false);clone.name="OptInDisposableHunterVisual";_clones.Add(clone);
            foreach(var component in clone.GetComponentsInChildren<Component>(true))if(component!=null && component.GetType().FullName=="Unity.Netcode.NetworkObject")throw new InvalidOperationException("Presentation clone unexpectedly contains a network object");
            foreach(var renderer in clone.GetComponentsInChildren<Renderer>(true))renderer.enabled=false;
            clone.SetActive(true);return clone;
        }
        IEnumerator ExerciseSavedVisuals()
        {
            float deadline=Time.realtimeSinceStartup+90;
            while(_hunter==null && Time.realtimeSinceStartup<deadline)
            {
                if(_mode=="menu" && SceneManager.GetActiveScene().name=="MainMenu")
                    _hunter=FindObjectsByType<RecoveredCharacterAnimation>().Where(a=>a.gameObject.scene.name=="MainMenu").Select(a=>a.gameObject).FirstOrDefault(g=>g.GetComponent<SkinnedMeshRenderer>()!=null && g.GetComponent<SkinnedMeshRenderer>().bones.Length==111);
                if(_mode=="gameplay")
                {
                    _owner=NetworkPlayerCharacter.LocalPlayer;
                    var match=MatchStateNetwork.Instance;
                    if(match!=null && match.IsSpawned && match.Phase.Value==MatchPhase.Playing && _owner!=null && _owner.IsSpawned && _owner.Role.Value==PlayerRole.Hunter && _owner.hunterVisualRoot!=null && _owner.hunterVisualRoot.activeInHierarchy)
                    { _hunter=_owner.hunterVisualRoot;_survivor=_owner.survivorVisualRoot; }
                }
                if(_hunter==null)yield return null;
            }
            Record("saved_"+_mode+"_hunter_found",_hunter!=null,"Requires an active saved menu hunter or local assigned gameplay Hunter.");
            _report.scene=SceneManager.GetActiveScene().name;_report.roleBefore=_owner!=null?_owner.Role.Value.ToString():"Menu";
            _bridge=_hunter.GetComponent<RecoveredHunterWeights>();var renderer=_hunter.GetComponent<SkinnedMeshRenderer>();
            Record("real_saved_OnEnable_hook_applied",_bridge!=null && _bridge.enabled && _bridge.Applied);
            // Phase/role replication precedes this controller's LateUpdate.
            // Let the normal camera follow the new Hunter spawn before freezing
            // the opt-in lifecycle fixture; otherwise it captures the old lobby
            // Survivor position while checking the correct Hunter mesh elsewhere.
            if(_owner!=null)
            {
                float followStarted=Time.realtimeSinceStartup;
                float followDeadline=followStarted+8f;int settledFrames=0;
                int followStartFrame=Time.frameCount;
                while(settledFrames<3 && Time.realtimeSinceStartup<followDeadline)
                {
                    yield return new WaitForEndOfFrame();
                    var camera=Camera.main;var match=MatchStateNetwork.Instance;
                    var pivot=_owner.transform.position+Vector3.up*1.55f;
                    float distance=camera!=null?Vector3.Distance(camera.transform.position,pivot):float.PositiveInfinity;
                    float angle=camera!=null?Vector3.Angle(camera.transform.forward,pivot-camera.transform.position):180f;
                    bool followed=camera!=null && _owner.enabled && _owner.IsSpawned &&
                        _owner.Role.Value==PlayerRole.Hunter && match!=null && match.IsSpawned && match.Phase.Value==MatchPhase.Playing &&
                        _hunter.activeInHierarchy && renderer.enabled && _bridge.Applied &&
                        distance>=.9f && distance<=6f && angle<=3f &&
                        GeometryUtility.TestPlanesAABB(GeometryUtility.CalculateFrustumPlanes(camera),renderer.bounds);
                    settledFrames=followed?settledFrames+1:0;
                    _report.cameraFollowDistance=distance;_report.cameraFollowAngle=angle;
                    _report.cameraFollowPhase=match!=null && match.IsSpawned?match.Phase.Value.ToString():"None";
                }
                _report.cameraFollowWaitSeconds=Time.realtimeSinceStartup-followStarted;
                _report.cameraFollowFrames=Time.frameCount-followStartFrame;
                Record("normal_Playing_Hunter_camera_follow_before_owner_disable",settledFrames==3,
                    "phase="+_report.cameraFollowPhase+"; distance="+_report.cameraFollowDistance+"; angle="+_report.cameraFollowAngle+"; frames="+_report.cameraFollowFrames);
            }
            _hunterActive=_hunter.activeSelf;_survivorActive=_survivor!=null&&_survivor.activeSelf;_bridgeEnabled=_bridge.enabled;_ownerEnabled=_owner!=null&&_owner.enabled;_baselineSaved=true;
            if(_owner!=null)_owner.enabled=false; // Isolated opt-in visual fixture; no role/RPC mutation.
            int baselineCount=OwnedCount();FullWeights("initial_saved_hunter_full_weights",renderer);
            yield return new WaitForEndOfFrame();CaptureFrame("initial_saved_hunter");
            var firstOwned=renderer.sharedMesh;var firstId=firstOwned.GetEntityId();
            _bridge.enabled=false;var original=renderer.sharedMesh;
            yield return null;yield return null;
            Record("real_component_OnDisable_releases_after_frame",firstOwned==null && !_bridge.Applied && original!=null && OwnedCount()==baselineCount-1);
            _report.originalFingerprint=RecoveredHunterWeights.Fingerprint(original);
            Record("restored_imported_source_fingerprint",_report.originalFingerprint=="a600bd4f0dffb66d65a37f4ff4e2f80f75c680aed093fcf1743ba74e2e532375");
            _bridge.enabled=true;yield return null;yield return null;
            Record("real_component_OnEnable_reactivation",_bridge.Applied && renderer.sharedMesh!=original && !renderer.sharedMesh.GetEntityId().Equals(firstId));
            FullWeights("reactivated_hunter_full_weights",renderer);
            Mesh survivorMesh=null;string survivorFingerprint=null;
            if(_survivor!=null)
            {
                var survivorRenderer=_survivor.GetComponent<SkinnedMeshRenderer>();survivorMesh=survivorRenderer.sharedMesh;survivorFingerprint=RecoveredHunterWeights.Fingerprint(survivorMesh);
                Record("survivor_initially_unmodified",survivorRenderer.bones.Length==68 && _survivor.GetComponent<RecoveredHunterWeights>()==null);
            }
            var beforeSwitch=renderer.sharedMesh;_hunter.SetActive(false);if(_survivor!=null)_survivor.SetActive(true);
            yield return null;yield return null;
            Record("saved_visual_switch_disables_hunter_and_releases_mesh",beforeSwitch==null && renderer.sharedMesh==original && !_bridge.Applied && OwnedCount()==baselineCount-1);
            if(_survivor!=null)Record("survivor_switch_isolated",_survivor.activeInHierarchy && _survivor.GetComponent<RecoveredHunterWeights>()==null && _survivor.GetComponent<SkinnedMeshRenderer>().sharedMesh==survivorMesh && RecoveredHunterWeights.Fingerprint(survivorMesh)==survivorFingerprint);
            var one=DisposableCopy();var two=DisposableCopy();yield return null;yield return null;
            var r1=one.GetComponent<SkinnedMeshRenderer>();var r2=two.GetComponent<SkinnedMeshRenderer>();var owned1=r1.sharedMesh;var owned2=r2.sharedMesh;
            Record("independent_real_OnEnable_clone_ownership",one.GetComponent<RecoveredHunterWeights>().Applied && two.GetComponent<RecoveredHunterWeights>().Applied && owned1!=owned2 && owned1!=original && owned2!=original && OwnedCount()==baselineCount+1);
            var destroyComponent=two.GetComponent<RecoveredHunterWeights>();Destroy(one);Destroy(destroyComponent);
            yield return null;yield return null;
            Record("real_GameObject_destroy_releases_native_mesh",one==null && owned1==null);
            Record("real_component_destroy_restores_source_mesh",destroyComponent==null && owned2==null && r2.sharedMesh==original);
            Destroy(two);yield return null;yield return null;
            Record("per_instance_native_mesh_count_returns",OwnedCount()==baselineCount-1);
            if(_survivor!=null)_survivor.SetActive(_survivorActive);_hunter.SetActive(true);
            yield return null;yield return null;
            Record("saved_hunter_reactivates_after_visual_switch",_bridge.Applied && renderer.sharedMesh!=original && OwnedCount()==baselineCount);
            FullWeights("final_saved_hunter_full_weights",renderer);
            yield return new WaitForEndOfFrame();CaptureFrame("reactivated_saved_hunter");
            Record("imported_mesh_and_global_quality_untouched",RecoveredHunterWeights.Fingerprint(original)==_report.originalFingerprint && QualitySettings.skinWeights==_quality);
            _report.roleAfter=_owner!=null?_owner.Role.Value.ToString():"Menu";
            Record("network_role_unchanged",_report.roleBefore==_report.roleAfter);
        }
        void Restore()
        {
            if(_restored)return;_restored=true;
            foreach(var clone in _clones)if(clone!=null)Destroy(clone);
            if(!_baselineSaved)return;
            if(_bridge!=null)_bridge.enabled=_bridgeEnabled;
            if(_survivor!=null)_survivor.SetActive(_survivorActive);
            if(_hunter!=null)_hunter.SetActive(_hunterActive);
            if(_owner!=null)_owner.enabled=_ownerEnabled;
        }
        void OnDestroy()=>Restore();
    }
}
#endif
