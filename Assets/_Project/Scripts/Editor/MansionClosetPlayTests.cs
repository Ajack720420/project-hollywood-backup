#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using Unity.Netcode;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ProjectHollywood.Editor.Tests
{
 public sealed partial class ControllerMenuPlayTests
 {
  // Physical mansion placements are validated against the saved review scene by the authoring checks.
  // This lightweight hosted fixture exercises the exact exported closet hierarchies through gameplay interactions.
  [UnityTest,Timeout(180000)]
  public IEnumerator MansionClosetsSupportHideExitAndHunterSearch()
  {
   const string folder="Assets/_Project/MansionRenovation20261019/Review/PlayableClosets/";
   var names=new[]{"Master_walk-in_closet","Guest_wall_closet","Morning_room_built-in_linen_closet","West_wing_built-in_storage_closet"};
   var prefabs=names.Select(n=>AssetDatabase.LoadAssetAtPath<GameObject>(folder+n+".prefab")).ToArray();
   Assert.IsTrue(prefabs.All(p=>p),"Every current architectural closet must be exported from the saved mansion.");
   foreach(var prefab in prefabs)NetworkManager.Singleton.AddNetworkPrefab(prefab);
   SceneManager.sceneLoaded+=PrepareSceneIdsForEditor;SessionController.Instance.preferredRole=PlayerRole.Hunter;
   var host=SessionController.Instance.StartLocalHostAsync("127.0.0.1",18891,"NetworkTest");
   yield return Until(()=>host.IsCompleted,"Closet host did not start");Assert.IsTrue(host.Result.success,host.Result.errorMessage);
   yield return Until(()=>NetworkPlayerCharacter.LocalPlayer&&MatchStateNetwork.Instance&&MatchStateNetwork.Instance.IsSpawned,"Hosted match did not load");
   var hunter=NetworkPlayerCharacter.LocalPlayer;var match=MatchStateNetwork.Instance;hunter.SetLobbyReadyRpc(true);
   var survivor=match.SpawnBotSurvivorServer();Assert.IsNotNull(survivor);survivor.GetComponent<SurvivorTactics>().enabled=false;
   match.RequestAdvanceRoundOrEndServerRpc();yield return null;match.RequestAdvanceRoundOrEndServerRpc();yield return null;
   yield return Until(()=>match.Phase.Value==MatchPhase.Playing,"Closet fixture match did not begin");
   hunter.IsBot.Value=true;hunter.GetComponent<HunterBotController>().enabled=false;
   var lines=new List<string>();
   for(int index=0;index<prefabs.Length;index++)
   {
    var origin=new Vector3(70+index*18,5,70);var clone=Object.Instantiate(prefabs[index],origin,Quaternion.identity);
    var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);floor.name="Temporary closet gameplay fixture floor";floor.transform.position=origin+new Vector3(0,-.1f,0);floor.transform.localScale=new Vector3(12,.2f,18);
    var net=clone.GetComponent<NetworkObject>();net.Spawn();yield return null;
    var spot=clone.GetComponent<HidingSpotInteractable>();var door=clone.GetComponentInChildren<BuiltInClosetDoor>();
    Assert.IsTrue(spot.IsSpawned&&door.IsSpawned&&door.NetworkObject==net,"Door and hiding behaviour must share the spawned closet identity.");
    Assert.IsTrue(door.slideLeaves,"Current mansion closets use architectural pocket doors.");
    hunter.TeleportServer(origin+new Vector3(5,.05f,0),0);
    survivor.TeleportServer(spot.entryPoint.position,0);yield return null;Physics.SyncTransforms();
    Assert.IsFalse(spot.CanInteract(survivor),spot.spotDisplayName+": hiding through the closed wall must be rejected");
    Assert.IsTrue(door.CanInteract(survivor));survivor.PerformInteractServer();
    yield return Until(()=>door.HasTraversalClearance,"Pocket doors did not open through the player's interaction selection");
    yield return WalkClosetActor(survivor,spot.hiddenPoint.position);
    Assert.IsTrue(spot.CanInteract(survivor));survivor.PerformInteractServer();yield return null;
    Assert.IsTrue(spot.IsOccupied.Value&&survivor.IsHidden.Value);
    Assert.AreEqual(survivor.NetworkObjectId,spot.OccupantObjectId.Value);
    yield return Until(()=>!door.IsOpen.Value&&door.leafPivots.Select((p,i)=>Vector3.Distance(p.localPosition,door.closedLocalPositions[i])<.025f).All(v=>v),"Occupied closet did not close its doors");
    survivor.PerformInteractServer();yield return null;
    Assert.IsFalse(survivor.IsHidden.Value||spot.IsOccupied.Value,"The hidden player's interact input must release occupancy");
    yield return Until(()=>door.HasTraversalClearance,"Exit did not reopen the closet doors");
    Assert.IsTrue(GameplayPhysics.CanOccupy(survivor.transform.position,1.8f,.38f,survivor.transform),"Closet exit must fit the full player capsule");
    yield return WalkClosetActor(survivor,spot.hiddenPoint.position);survivor.PerformInteractServer();yield return null;
    Assert.IsTrue(survivor.IsHidden.Value);
    yield return Until(()=>!door.IsOpen.Value,"Second hide did not close the doors");
    hunter.TeleportServer(spot.entryPoint.position+door.transform.forward*.6f,180);yield return null;Physics.SyncTransforms();
    Assert.IsTrue(door.CanInteract(hunter));Assert.That(door.GetPromptText(hunter),Does.Contain("Search"));hunter.PerformInteractServer();yield return null;
    Assert.IsFalse(spot.IsOccupied.Value||survivor.IsHidden.Value,"Hunter search must release the hidden survivor");
    Assert.AreEqual(HidingSpotInteractable.NoOccupantId,spot.OccupantObjectId.Value);
    Assert.IsTrue(GameplayPhysics.CanOccupy(survivor.transform.position,1.8f,.38f,survivor.transform),"Hunter search must choose a safe exit even when the doorway is occupied");
    lines.Add("PASS "+spot.spotDisplayName+": spawned door + hide, physical entry, occupancy close, survivor exit, Hunter search and safe exit");
    hunter.TeleportServer(new Vector3(0,.1f,0),0);survivor.TeleportServer(new Vector3(2,.1f,0),0);net.Despawn(true);Object.Destroy(floor);yield return null;
   }
   Directory.CreateDirectory("../Porting/MansionMainFloor20261019");File.WriteAllLines("../Porting/MansionMainFloor20261019/hosted_closet_gameplay.txt",lines);
  }
  static IEnumerator WalkClosetActor(NetworkPlayerCharacter actor,Vector3 target)
  {
   var cc=actor.GetComponent<CharacterController>();float deadline=Time.realtimeSinceStartup+5;
   while(Time.realtimeSinceStartup<deadline)
   {
    var delta=target-actor.transform.position;delta.y=0;if(delta.magnitude<.06f)break;
    cc.Move(Vector3.ClampMagnitude(delta,Mathf.Max(.015f,Time.deltaTime*3))+Vector3.down*.015f);yield return null;
   }
   Assert.Less(Vector3.ProjectOnPlane(actor.transform.position-target,Vector3.up).magnitude,.12f,"Full-size hosted character could not enter the closet");
  }
 }
}
#endif
