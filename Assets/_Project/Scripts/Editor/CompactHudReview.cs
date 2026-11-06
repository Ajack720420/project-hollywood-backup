#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using ProjectHollywood.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace ProjectHollywood.Editor
{
    [InitializeOnLoad]
    public static class CompactHudReview
    {
        const string Key="CompactHudReview.Armed";
        public const string Evidence="Recordings/HudRevision";
        static CompactHudReview()
        {
            EditorApplication.playModeStateChanged+=state=>{
                if(state!=PlayModeStateChange.EnteredPlayMode||!SessionState.GetBool(Key,false))return;
                SessionState.SetBool(Key,false);new GameObject("Compact HUD review only").AddComponent<Review>();
            };
        }
        [MenuItem("ProjectHollywood/Review Compact Gameplay HUD %#F10")]
        public static void StartReview()
        {
            if(EditorApplication.isPlaying)return;
            Directory.CreateDirectory(Evidence);EditorSceneManager.OpenScene("Assets/_Project/Scenes/Bootstrap.unity");
            var view=EditorWindow.GetWindow(typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView"));view.maximized=true;view.Focus();
            SessionState.SetBool(Key,true);EditorApplication.isPlaying=true;
        }
        private sealed class Review:MonoBehaviour
        {
            readonly List<string> checks=new List<string>();
            int failures,oldViewIndex=-1;
            bool originalHud;
            Gamepad pad;
            EditorWindow gameView;
            void Awake(){DontDestroyOnLoad(gameObject);originalHud=GameplayHudUI.IsGameplayHudVisible;}
            void OnDestroy()
            {
                if(pad!=null&&pad.added)InputSystem.RemoveDevice(pad);
                GameplayHudUI.SetGameplayHudVisible(originalHud);
                if(gameView&&oldViewIndex>=0)gameView.GetType().GetProperty("selectedSizeIndex",BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic)?.SetValue(gameView,oldViewIndex);
            }
            void Check(bool value,string message){checks.Add((value?"PASS: ":"FAIL: ")+message);if(!value)failures++;File.WriteAllLines(Evidence+"/checks.txt",checks);}
            IEnumerator Start()
            {
                Application.runInBackground=true;PlayerMenuUI.AllowUnfocusedReviewInput=true;GameplayHudUI.SetGameplayHudVisible(true);
                yield return new WaitUntil(()=>SessionController.Instance);
                yield return new WaitForSecondsRealtime(2);
                SessionController.Instance.preferredRole=PlayerRole.Hunter;
                var host=SessionController.Instance.StartLocalHostAsync("127.0.0.1",7896,"DetroitNeighborhood");
                while(!host.IsCompleted)yield return null;
                Check(host.Result.success,"Detroit local host started");if(!host.Result.success)yield break;
                yield return new WaitUntil(()=>NetworkPlayerCharacter.LocalPlayer&&MatchStateNetwork.Instance&&MatchStateNetwork.Instance.IsSpawned);
                var player=NetworkPlayerCharacter.LocalPlayer;var match=MatchStateNetwork.Instance;
                var bot=match.SpawnBotSurvivorServer();bot.GetComponent<SurvivorTactics>().enabled=false;
                player.SetLobbyReadyRpc(true);match.RequestAdvanceRoundOrEndServerRpc();yield return null;match.RequestAdvanceRoundOrEndServerRpc();
                yield return new WaitUntil(()=>match.Phase.Value==MatchPhase.Playing);player.GetComponent<HunterBotController>().enabled=false;
                player.TeleportServer(new Vector3(-37,.15f,1),90);
                SetView(1600,900);yield return new WaitForSecondsRealtime(9);
                yield return Capture("hunter_1600x900");ValidateLayout("hunter 16:9");
                Check(TextNamed("Ability_ATTACK","Name").text=="AXE","Primary action names the equipped axe");
                player.ActiveHunterEquipment.Value=HunterEquipment.OilGun;player.OilGunPressure.Value=0;
                yield return null;yield return Capture("hunter_empty_oil");
                Check(TextNamed("Ability_ATTACK","Name").text=="FIRE OIL"&&TextNamed("Ability_ATTACK","Status").text=="RECHARGING","Equipped oil gun shows its actual pressure state");
                player.OilGunPressure.Value=player.OilGunCapacity;player.ActiveHunterEquipment.Value=HunterEquipment.Axe;
                var door=Object.FindObjectsByType<DoorInteractable>().OrderBy(d=>Vector3.Distance(d.transform.position,new Vector3(-30,1,15))).First();
                player.TeleportServer(door.transform.position+door.transform.right*.6f-door.transform.forward*1.4f+Vector3.up*.06f,door.transform.eulerAngles.y);
                yield return new WaitForSecondsRealtime(3);yield return Capture("door_prompt");
                Check(GameObject.Find("InteractionKey").GetComponent<Text>().text=="F","Interaction chip contains the keyboard binding");
                Check(GameObject.Find("InteractionPromptText").GetComponent<Text>().text=="Open Door","Door prompt names the available action");
                door.InteractServer(player);yield return new WaitForSecondsRealtime(1);
                Check(GameObject.Find("InteractionPromptText").GetComponent<Text>().text=="Close Door","Door prompt updates after the actual door opens");
                door.InteractServer(player);
                player.TeleportServer(new Vector3(-37,.15f,1),90);
                SetView(1280,720);yield return new WaitForSecondsRealtime(1);ValidateLayout("hunter 1280x720");yield return Capture("hunter_1280x720");
                SetView(2560,1080);yield return new WaitForSecondsRealtime(1);ValidateLayout("hunter ultrawide");yield return Capture("hunter_2560x1080");
                SetView(1024,768);yield return new WaitForSecondsRealtime(1);ValidateLayout("hunter 4:3");yield return Capture("hunter_1024x768");
                SetView(1600,900);yield return new WaitForSecondsRealtime(1);
                // Stage survivor-only readouts through network state, without changing saved gameplay data.
                player.Role.Value=PlayerRole.Survivor;player.Health.Value=42;player.MedkitCount.Value=1;player.TimeCharges.Value=2;player.BatDurability.Value=2;
                player.EquippedSurvivorWeapon.Value=SurvivorWeapon.FreezeRay;player.FreezeCharges.Value=0;
                yield return null;yield return Capture("survivor_empty_freeze");ValidateLayout("survivor");
                Check(TextNamed("Ability_BAT","Name").text=="FREEZE RAY"&&TextNamed("Ability_BAT","Status").text=="NO CHARGES","Survivor primary reflects an empty equipped freeze ray, not bat durability");
                player.FrozenRemaining.Value=2.7f;yield return null;yield return Capture("survivor_condition");
                Check(GameObject.Find("ConditionText").GetComponent<Text>().text.StartsWith("FROZEN"),"Temporary status has a dedicated condition badge");
                player.FrozenRemaining.Value=0;player.EquippedSurvivorWeapon.Value=SurvivorWeapon.TimeGun;
                player.TimeFireCooldown.Value=4.5f;yield return null;yield return Capture("survivor_cooldown");
                Check(TextNamed("Ability_BAT","Status").text.EndsWith("s"),"Selected time gun displays its live cooldown");player.TimeFireCooldown.Value=0;
                pad=InputSystem.AddDevice<Gamepad>();pad.MakeCurrent();
                InputSystem.QueueStateEvent(pad,new GamepadState{rightStick=new Vector2(.3f,0)});yield return null;
                GameControls.UpdateDevice();InputSystem.QueueStateEvent(pad,new GamepadState());yield return null;
                yield return Capture("survivor_controller");ValidateLayout("controller prompts");
                Check(GameControls.UsingController&&TextNamed("Ability_BAT","Input").text==GameControls.AttackLabel,"Controller primary binding is shown");
                Check(TextNamed("Ability_BAT","Status").text.Contains("READY"),"Selected time gun returns to ready with charges remaining");
                foreach(var marker in GameObject.Find("ReceiptsHud").GetComponentsInChildren<Text>().Where(t=>t.name=="WorldMarker"&&t.IsActive()))
                {
                    var corners=new Vector3[4];marker.rectTransform.GetWorldCorners(corners);
                    Check(corners[0].x>=0&&corners[2].x<=Screen.width&&corners[0].y>=0&&corners[2].y<=Screen.height,"Complete world-marker label stays on screen: "+marker.text);
                }
                player.HeldGadget.Value=Gadget.PaparazziCamera;player.GadgetCharges.Value=2;yield return null;
                ValidateLayout("equipped camera");yield return Capture("survivor_camera");
                Check(TextNamed("Ability_GADGET","Name").text=="CAMERA"&&TextNamed("Ability_GADGET","Status").text.Contains("READY"),"Equipped gadget name and charges fit the compact card");
                GameplayHudUI.SetGameplayHudVisible(false);yield return null;yield return Capture("hud_hidden");
                Check(!GameObject.Find("RoleGameplayHud")&&!GameObject.Find("ReceiptObjective")&&!GameObject.Find("PromptPanel"),"Hide HUD removes role, objective and interaction panels");
                GameplayHudUI.SetGameplayHudVisible(true);PlayerMenuUI.Instance.OpenPause();yield return null;
                Check(!GameObject.Find("RoleGameplayHud")&&!GameObject.Find("PromptPanel"),"Pause menu hides gameplay overlays");
                Check(GameObject.Find("LowHealthWarning").GetComponent<Text>().text.Length==0,"Pause also hides the low-health warning");PlayerMenuUI.Instance.Close();
                if(pad!=null){InputSystem.RemoveDevice(pad);pad=null;}GameControls.ResetDevice();
                player.Role.Value=PlayerRole.Hunter;player.Health.Value=100;player.ActiveHunterEquipment.Value=HunterEquipment.Axe;
                yield return new WaitForSecondsRealtime(1);yield return Capture("final_hunter");
                File.WriteAllText(Evidence+"/complete.txt",$"HUD review finished. {checks.Count-failures}/{checks.Count} checks passed.\nRole/cooldown/empty/controller states are staged in a local-host Editor review.\n");
                Debug.Log("[CompactHudReview] Finished: "+(checks.Count-failures)+"/"+checks.Count+" checks passed.");
            }
            IEnumerator Capture(string name)
            {
                Canvas.ForceUpdateCanvases();yield return new WaitForEndOfFrame();ScreenCapture.CaptureScreenshot(Evidence+"/"+name+".png");yield return new WaitForEndOfFrame();
            }
            static Text TextNamed(string parent,string child)=>GameObject.Find(parent).transform.Find(child).GetComponent<Text>();
            void ValidateLayout(string stage)
            {
                Canvas.ForceUpdateCanvases();var canvas=GameObject.Find("GameplayHudCanvas").GetComponent<RectTransform>();
                var bounds=new List<(string name,Rect rect)>();
                foreach(string name in new[]{"RoleIdentity","RoundAndTimer","RoleStatus","AbilityTray","ReceiptObjective"})
                {
                    var obj=GameObject.Find(name);if(!obj)continue;
                    var corners=new Vector3[4];obj.GetComponent<RectTransform>().GetWorldCorners(corners);
                    Vector2 a=canvas.InverseTransformPoint(corners[0]),b=canvas.InverseTransformPoint(corners[2]);var rect=new Rect(a,b-a);
                    Check(canvas.rect.Contains(rect.min)&&canvas.rect.Contains(rect.max),stage+": "+name+" stays inside the canvas");bounds.Add((name,rect));
                }
                for(int i=0;i<bounds.Count;i++)for(int j=i+1;j<bounds.Count;j++)Check(!bounds[i].rect.Overlaps(bounds[j].rect),stage+": "+bounds[i].name+" / "+bounds[j].name+" do not overlap");
                foreach(var text in GameObject.Find("GameplayHudCanvas").GetComponentsInChildren<Text>().Where(t=>t.IsActive()&&!string.IsNullOrEmpty(t.text)&&t.transform.IsChildOf(GameObject.Find("RoleGameplayHud").transform)))
                    Check(text.preferredHeight<=text.rectTransform.rect.height+1.5f,stage+": "+text.transform.parent.name+"/"+text.name+" text fits vertically");
            }
            void SetView(int width,int height)
            {
                var assembly=typeof(EditorWindow).Assembly;var viewType=assembly.GetType("UnityEditor.GameView");gameView=EditorWindow.GetWindow(viewType);
                var selected=viewType.GetProperty("selectedSizeIndex",BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance);if(oldViewIndex<0)oldViewIndex=(int)selected.GetValue(gameView);
                var sizesType=assembly.GetType("UnityEditor.GameViewSizes");var singleton=typeof(ScriptableSingleton<>).MakeGenericType(sizesType).GetProperty("instance",BindingFlags.Public|BindingFlags.Static).GetValue(null);
                var groupType=assembly.GetType("UnityEditor.GameViewSizeGroupType");var group=sizesType.GetMethod("GetGroup").Invoke(singleton,new[]{Enum.Parse(groupType,"Standalone")});var gt=group.GetType();
                int count=(int)gt.GetMethod("GetTotalCount").Invoke(group,null),index=-1;
                for(int i=0;i<count;i++){var size=gt.GetMethod("GetGameViewSize").Invoke(group,new object[]{i});if((int)size.GetType().GetProperty("width").GetValue(size)==width&&(int)size.GetType().GetProperty("height").GetValue(size)==height){index=i;break;}}
                if(index<0)
                {
                    var sizeType=assembly.GetType("UnityEditor.GameViewSize");var kind=assembly.GetType("UnityEditor.GameViewSizeType");
                    var size=Activator.CreateInstance(sizeType,BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance,null,new[]{Enum.Parse(kind,"FixedResolution"),(object)width,height,"HUD review "+width+" x "+height},null);
                    gt.GetMethod("AddCustomSize").Invoke(group,new[]{size});index=count;
                }
                selected.SetValue(gameView,index);gameView.Repaint();
            }
        }
    }
}
#endif
