#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using ProjectHollywood.Player;
using ProjectHollywood.Interaction;
using ProjectHollywood.Gameplay;

namespace ProjectHollywood.Networking
{
    // Explicit opt-in development test driver. Commands exercise real player RPCs
    // in separate processes; host-only fixture commands arrange a known test scene.
    public sealed class PortReviewProbe : MonoBehaviour
    {
        public static bool ControlsLocalInput { get; private set; }
        [Serializable] private class Command { public int sequence; public string action; public float x; public float z; public float yaw; public int house; public ulong actorOwner; public string point; }
        [Serializable] private class Person
        {
            public ulong id, owner;
            public string role;
            public bool bot, alive, hidden, cloaked, slowed;
            public int health, medkits;
            public int skinBones;
            public bool animationPlaying;
            public float x, y, z;
        }
        [Serializable] private class Point { public float x,y,z; }
        [Serializable] private class ClosetState
        {
            public int house, leaves;
            public ulong networkObjectId, occupantObjectId;
            public string name, style;
            public bool open, occupied, fullyOpen, fullyClosed, accessActive;
            public float yaw, walkYaw, openingWidth;
            public float[] leafYaw;
            public Point entry, inside, door;
        }
        [Serializable] private class Snapshot
        {
            public int command;
            public string lastAction, error, scene, phase, round;
            public bool listening;
            public ulong localObject;
            public int projectiles, slicks;
            public int environmentMeshes;
            public int doors, openDoors;
            public bool sourceDoorCrossingComplete, sourceDoorClosedBlocks, sourceDoorOpenCrosses, sourceDoorProxyCollidersDisabled;
            public float sourceDoorClosedTravel, sourceDoorOpenTravel, sourceDoorRequestedTravel;
            public Person[] players;
            public ClosetState[] closets;
            public string localTargetType, localTargetName;
        }

        private string _directory, _peer, _lastAction = "", _error = "";
        private int _sequence;
        private float _nextSnapshot;
        private GameObject _wall;
        private float _quitAt;
        private bool _driveMovement;
        private Vector2 _movement;
        private float _yaw;
        private bool _doorComplete, _doorClosedBlocks, _doorOpenCrosses, _doorProxyDisabled;
        private float _doorClosedTravel, _doorOpenTravel, _doorRequestedTravel;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            var args = Environment.GetCommandLineArgs();
            int flag = Array.IndexOf(args, "-reviewProbe");
            if (flag < 0 || flag + 2 >= args.Length) return;
            var go = new GameObject("OptInPortReviewProbe");
            DontDestroyOnLoad(go);
            var probe = go.AddComponent<PortReviewProbe>();
            probe._directory = Path.GetFullPath(args[flag + 1]);
            probe._peer = args[flag + 2];
            Directory.CreateDirectory(probe._directory);
            probe._quitAt = Time.realtimeSinceStartup + 240f;
            ControlsLocalInput = true;
        }

        private void Update()
        {
            if (_directory == null) return;
            if (_driveMovement && NetworkPlayerCharacter.LocalPlayer != null) SendMovement(_movement, _yaw);
            if (Time.realtimeSinceStartup > _quitAt) { Application.Quit(); return; }
            string commandPath = Path.Combine(_directory, _peer + "-command.json");
            if (File.Exists(commandPath))
            {
                try
                {
                    var cmd = JsonUtility.FromJson<Command>(File.ReadAllText(commandPath));
                    if (cmd.sequence > _sequence)
                    {
                        _sequence = cmd.sequence;
                        _lastAction = cmd.action;
                        _error = "";
                        Execute(cmd);
                    }
                }
                catch (Exception ex) { _error = ex.GetBaseException().Message; }
            }
            if (Time.realtimeSinceStartup < _nextSnapshot) return;
            _nextSnapshot = Time.realtimeSinceStartup + 0.1f;
            var match = MatchStateNetwork.Instance;
            var state = new Snapshot
            {
                command = _sequence, lastAction = _lastAction, error = _error,
                scene = SceneManager.GetActiveScene().name,
                listening = NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening,
                localObject = NetworkPlayerCharacter.LocalPlayer != null ? NetworkPlayerCharacter.LocalPlayer.NetworkObjectId : 0,
                projectiles = FindObjectsByType<BabyOilProjectile>().Length,
                slicks = FindObjectsByType<BabyOilSlickZone>().Length,
                environmentMeshes = FindObjectsByType<MeshFilter>().Length,
                doors = FindObjectsByType<DoorInteractable>().Length,
                openDoors = FindObjectsByType<DoorInteractable>().Count(d=>d.IsSpawned && d.IsOpen.Value),
                sourceDoorCrossingComplete=_doorComplete, sourceDoorClosedBlocks=_doorClosedBlocks, sourceDoorOpenCrosses=_doorOpenCrosses, sourceDoorProxyCollidersDisabled=_doorProxyDisabled,
                sourceDoorClosedTravel=_doorClosedTravel, sourceDoorOpenTravel=_doorOpenTravel, sourceDoorRequestedTravel=_doorRequestedTravel,
                phase = match != null && match.IsSpawned ? match.Phase.Value.ToString() : "None",
                round = match != null && match.IsSpawned ? match.CurrentRound.Value.ToString() : "None",
                closets = FindObjectsByType<BuiltInClosetDoor>().Where(d=>d.IsSpawned&&d.hidingSpot!=null).Select(ClosetSnapshot).OrderBy(c=>c.house).ToArray(),
                localTargetType = NearestTarget()?.GetType().Name ?? "",
                localTargetName = (NearestTarget() as Component)?.name ?? "",
                players = FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None)
                    .Where(p => p.IsSpawned).Select(p => new Person
                    {
                        id = p.NetworkObjectId, owner = p.OwnerClientId, role = p.Role.Value.ToString(),
                        bot = p.IsBot.Value, alive = p.IsAlive.Value, hidden = p.IsHidden.Value,
                        cloaked = p.IsCloaked.Value, slowed = p.IsOilSlowed.Value,
                        health = p.Health.Value, medkits = p.MedkitCount.Value,
                        skinBones = RoleVisual(p)?.GetComponent<SkinnedMeshRenderer>()?.bones.Length ?? 0,
                        animationPlaying = RoleVisual(p)?.GetComponent<Animation>()?.isPlaying ?? false,
                        x = p.transform.position.x, y = p.transform.position.y, z = p.transform.position.z
                    }).ToArray()
            };
            File.WriteAllText(Path.Combine(_directory, _peer + "-state.json"), JsonUtility.ToJson(state));
        }

        private static GameObject RoleVisual(NetworkPlayerCharacter p)
            => p.Role.Value == PlayerRole.Hunter ? p.hunterVisualRoot : p.survivorVisualRoot;

        private void Execute(Command cmd)
        {
            if(cmd.action=="source_door_crossing") { RequireHost();StartCoroutine(CheckSourceDoorCrossing());return; }
            if(cmd.action=="source_door_open" && NetworkManager.Singleton!=null && NetworkManager.Singleton.IsServer)
            {
                var door=FindObjectsByType<DoorInteractable>().First(d=>d.name.StartsWith("RecoveredDoor_") && d.IsSpawned);
                var player=FindObjectsByType<NetworkPlayerCharacter>().First(p=>p.Role.Value==PlayerRole.Hunter);
                Vector3 original=player.transform.position;var controller=player.GetComponent<CharacterController>();controller.enabled=false;
                player.transform.position=door.transform.position+door.transform.forward*1.5f;door.InteractServer(player);
                player.transform.position=original;controller.enabled=true;return;
            }
            var all = FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None).Where(p => p.IsSpawned).ToArray();
            var local = NetworkPlayerCharacter.LocalPlayer;
            var hunter = all.FirstOrDefault(p => p.Role.Value == PlayerRole.Hunter);
            var survivor = all.FirstOrDefault(p => p.Role.Value == PlayerRole.Survivor && !p.IsBot.Value);
            var match = MatchStateNetwork.Instance;
            switch (cmd.action)
            {
                case "ready": local.SetLobbyReadyRpc(true); break;
                case "closet_pose":
                    RequireHost();
                    if(cmd.house<1||cmd.house>8)throw new ArgumentException("Closet house must be1..8");
                    var closet=FindObjectsByType<BuiltInClosetDoor>().Single(d=>ClosetHouse(d)==cmd.house);
                    var actor=all.Single(p=>p.OwnerClientId==cmd.actorOwner&&!p.IsBot.Value&&!p.IsRecoveryProxy.Value);
                    if(actor.IsHidden.Value)throw new InvalidOperationException("Exit with the actual owner interact RPC before a fixture pose.");
                    Vector3 pose=ResolveClosetPose(closet,cmd.actorOwner,cmd.point,actor.transform);
                    var toward=closet.hidingSpot.hiddenPoint.position-closet.hidingSpot.entryPoint.position;toward.y=0;
                    actor.TeleportServer(pose,Quaternion.LookRotation(toward).eulerAngles.y);
                    break;
                case "closet_capture":
                    ScreenCapture.CaptureScreenshot(Path.Combine(_directory,$"{_peer}-closet-{cmd.house:00}-{cmd.sequence}.png"));
                    break;
                case "quit": Application.Quit(); break;
                case "leave": SessionController.Instance.LeaveSessionAndReturnToMenu(); break;
                case "host": _ = SessionController.Instance.StartLocalHostAsync("127.0.0.1", 7793, "NetworkTest"); break;
                case "join": _ = SessionController.Instance.JoinLocalAsync("127.0.0.1", 7793); break;
                case "attack": local.RequestPrimaryAttackServerRpc(); break;
                case "heal": local.RequestHealServerRpc(); break;
                case "interact": local.RequestInteractServerRpc(); break;
                case "cloak": local.RequestCloakAbilityServerRpc(); break;
                case "throw": local.RequestThrowBabyOilServerRpc(10); break;
                case "foreign_cloak": hunter.RequestCloakAbilityServerRpc(); break;
                case "advance": match.RequestAdvanceRoundOrEndServerRpc(); break;
                case "rematch": match.RequestRematchServerRpc(); break;
                case "bot": match.RequestSpawnBotServerRpc(); break;
                case "move":
                    _movement = new Vector2(cmd.x, cmd.z); _yaw = cmd.yaw; _driveMovement = true;
                    SendMovement(_movement, _yaw);
                    break;
                case "stop": _driveMovement = false; SendMovement(Vector2.zero, _yaw); break;
                case "silent": _driveMovement = false; break;
                case "invalid_move": SendMovement(new Vector2(float.NaN, 0), float.NaN); break;
                case "setup_combat":
                    RequireHost();
                    if (_wall != null) Destroy(_wall);
                    hunter.ResetForMatchServer(PlayerRole.Hunter, new Vector3(0, 0.05f, -10), 0);
                    survivor.ResetForMatchServer(PlayerRole.Survivor, new Vector3(0, 0.05f, -8.35f), 180);
                    survivor.MedkitCount.Value = 2;
                    break;
                case "wall_on":
                    RequireHost();
                    _wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    _wall.name = "ReviewFixtureWall";
                    _wall.transform.position = new Vector3(0, 1.5f, -9.15f);
                    _wall.transform.localScale = new Vector3(4, 3, 0.15f);
                    Physics.SyncTransforms();
                    break;
                case "wall_off": RequireHost(); if (_wall != null) Destroy(_wall); break;
                case "setup_hiding":
                    RequireHost();
                    var spot = FindObjectsByType<HidingSpotInteractable>(FindObjectsSortMode.None).OrderBy(s => s.transform.position.x).First();
                    survivor.ResetForMatchServer(PlayerRole.Survivor, spot.entryPoint.position + spot.transform.forward * 0.4f, spot.transform.eulerAngles.y + 180);
                    hunter.TeleportServer(spot.entryPoint.position + spot.transform.forward * 2.5f, spot.transform.eulerAngles.y + 180);
                    break;
                case "neighborhood_doors":
                    RequireHost();
                    Vector3 originalPosition=hunter.transform.position;
                    float originalYaw=hunter.transform.eulerAngles.y;
                    foreach(var door in FindObjectsByType<DoorInteractable>())
                    {
                        hunter.TeleportServer(door.transform.position+door.transform.forward*1.1f,door.transform.eulerAngles.y);
                        door.InteractServer(hunter);
                    }
                    hunter.TeleportServer(originalPosition,originalYaw);
                    break;
                case "setup_neighborhood_vault":
                    RequireHost();
                    var vault=FindObjectsByType<VaultObstacle>().OrderBy(v=>v.transform.position.x).First();
                    var vaultStart=vault.transform.position+vault.transform.forward*1.25f;vaultStart.y=.08f;
                    survivor.ResetForMatchServer(PlayerRole.Survivor,vaultStart,vault.transform.eulerAngles.y+180);
                    hunter.TeleportServer(vaultStart+vault.transform.right*5,0);
                    break;
                case "hunter_at_spot":
                    RequireHost();
                    var occupied = FindObjectsByType<HidingSpotInteractable>(FindObjectsSortMode.None).First(s => s.IsOccupied.Value);
                    hunter.TeleportServer(occupied.entryPoint.position + occupied.transform.forward * 0.4f, occupied.transform.eulerAngles.y + 180);
                    break;
                case "results": RequireHost(); match.EndMatchWithResultsServer(MatchWinReason.SurvivorsOutlastedTimer); break;
            }
        }

        // Opt-in development fixture: move a real CharacterController through
        // the saved Bp_Door opening, first closed and then after its network toggle.
        private IEnumerator CheckSourceDoorCrossing()
        {
            var leaf=FindObjectsByType<RecoveredPlacementInfo>().Single(i=>i.sourceId=="Mansion:3590");
            var door=leaf.GetComponentInParent<DoorInteractable>();
            var collider=leaf.GetComponent<MeshCollider>();
            var hunter=FindObjectsByType<NetworkPlayerCharacter>().First(p=>p.Role.Value==PlayerRole.Hunter);
            _doorProxyDisabled=door.GetComponentsInChildren<Collider>(true).Where(c=>c.name=="DoorLeaf").All(c=>!c.enabled);
            var localBounds=collider.sharedMesh.bounds;
            Vector3 axis=localBounds.size.x<localBounds.size.z?Vector3.right:Vector3.forward;
            var direction=leaf.transform.TransformDirection(axis);direction.y=0;direction.Normalize();
            var center=leaf.transform.TransformPoint(localBounds.center);
            float thickness=Mathf.Abs(Vector3.Dot(collider.bounds.extents,direction));
            var start=center-direction*(thickness+.9f);
            if(!Physics.Raycast(start+Vector3.up*2,Vector3.down,out var floor,5,~0,QueryTriggerInteraction.Ignore)) { _error="No source door approach floor";yield break; }
            start.y=floor.point.y+.05f;_doorRequestedTravel=2*(thickness+.9f);
            var test=new GameObject("OptInSourceDoorCapsule");var capsule=test.AddComponent<CharacterController>();capsule.height=1.8f;capsule.radius=.38f;capsule.center=Vector3.up*.9f;
            var original=hunter.transform.position;float yaw=hunter.transform.eulerAngles.y;
            bool wasOpen=door.IsOpen.Value;
            Action toggle=()=> { hunter.TeleportServer(door.transform.position+direction, yaw);door.InteractServer(hunter);hunter.TeleportServer(original,yaw); };
            if(wasOpen)toggle();yield return new WaitForSeconds(.75f);
            capsule.enabled=false;test.transform.position=start;capsule.enabled=true;Physics.SyncTransforms();
            for(int i=0;i<40;i++) { capsule.Move(direction*(_doorRequestedTravel/40));yield return null; }
            _doorClosedTravel=Vector3.Dot(test.transform.position-start,direction);_doorClosedBlocks=_doorClosedTravel<_doorRequestedTravel-.3f;
            toggle();yield return new WaitForSeconds(.75f);
            capsule.enabled=false;test.transform.position=start;capsule.enabled=true;Physics.SyncTransforms();
            for(int i=0;i<40;i++) { capsule.Move(direction*(_doorRequestedTravel/40));yield return null; }
            _doorOpenTravel=Vector3.Dot(test.transform.position-start,direction);_doorOpenCrosses=_doorOpenTravel>=_doorRequestedTravel-.1f;
            Destroy(test);if(!wasOpen)toggle();_doorComplete=true;
        }

        private static Vector3 ResolveClosetPose(BuiltInClosetDoor closet,ulong owner,string point,Transform actor)
        {
            var access=(BoxCollider)closet.hidingSpot.accessVolume;
            Vector3[] candidates;
            switch(point)
            {
                case "entry":candidates=new[]{closet.hidingSpot.entryPoint.position};break;
                case "inside":candidates=new[]{closet.hidingSpot.hiddenPoint.position};break;
                case "approach":candidates=new[]{closet.hidingSpot.entryPoint.position+closet.transform.forward*.2f};break;
                case "side":
                    float minX=access.center.x-access.size.x/2;
                    float maxZ=access.center.z+access.size.z/2;
                    candidates=new[]{access.transform.TransformPoint(new Vector3(minX+.23f,.1f,maxZ+.60f)),access.transform.TransformPoint(new Vector3(minX-.55f,.1f,maxZ+.60f))};
                    break;
                case "park":
                    var origin=GameObject.Find("HunterSpawn_1").transform.position;
                    candidates=Enumerable.Range(0,12).Select(i=>origin+Vector3.right*(2+owner*1.8f+i*.9f)).ToArray();
                    break;
                default:throw new ArgumentException("Use entry/inside/approach/side/park");
            }
            var rejections=new List<string>();
            foreach(var candidate in candidates)
            {
                bool support=Physics.Raycast(candidate+Vector3.up*.25f,Vector3.down,.75f,~0,QueryTriggerInteraction.Ignore);
                var hits=Physics.OverlapCapsule(candidate+Vector3.up*.42f,candidate+Vector3.up*1.40f,.38f,~0,QueryTriggerInteraction.Ignore).Where(c=>actor==null||!c.transform.IsChildOf(actor)).ToArray();
                bool clear=hits.Length==0;
                if(support&&clear)return candidate;
                rejections.Add(candidate.ToString("F4")+" support="+support+" blockers="+string.Join(" | ",hits.Select(c=>HierarchyPath(c.transform)+" bounds="+c.bounds.ToString("F4"))));
            }
            throw new InvalidOperationException("House "+ClosetHouse(closet)+" no supported clear full-radius capsule for "+point+": "+string.Join("; ",rejections));
        }

        private static string HierarchyPath(Transform t)
        {
            var names=new List<string>();while(t!=null){names.Add(t.name);t=t.parent;}names.Reverse();return string.Join("/",names);
        }

        private static int ClosetHouse(BuiltInClosetDoor door)
        {
            var name=door.hidingSpot.name;
            const string prefix="HidingSpot_House_";
            return name.StartsWith(prefix,StringComparison.Ordinal) && name.Length>=prefix.Length+2 &&
                int.TryParse(name.Substring(prefix.Length,2),out var house) ? house : 0;
        }
        private static Point Position(Vector3 p) => new Point{x=p.x,y=p.y,z=p.z};
        private static ClosetState ClosetSnapshot(BuiltInClosetDoor door)
        {
            var spot=door.hidingSpot;var delta=spot.hiddenPoint.position-spot.entryPoint.position;delta.y=0;
            return new ClosetState{house=ClosetHouse(door),name=spot.spotDisplayName,style=door.doorStyle,
                networkObjectId=spot.NetworkObjectId,occupantObjectId=spot.OccupantObjectId.Value,
                open=door.IsOpen.Value,occupied=spot.IsOccupied.Value,leaves=door.leafPivots.Length,
                accessActive=spot.accessVolume!=null&&spot.accessVolume.enabled&&spot.accessVolume.gameObject.activeInHierarchy,
                yaw=door.transform.eulerAngles.y,walkYaw=Quaternion.LookRotation(delta).eulerAngles.y,openingWidth=door.openingWidth,
                leafYaw=door.leafPivots.Select(p=>p.localEulerAngles.y).ToArray(),
                fullyClosed=door.leafPivots.Select((p,i)=>Quaternion.Angle(p.localRotation,Quaternion.Euler(0,door.closedYaw[i],0))<2).All(v=>v),
                fullyOpen=door.leafPivots.Select((p,i)=>Quaternion.Angle(p.localRotation,Quaternion.Euler(0,door.closedYaw[i]+door.openYaw[i],0))<2).All(v=>v),
                entry=Position(spot.entryPoint.position),inside=Position(spot.hiddenPoint.position),door=Position(door.transform.position)};
        }
        private static IInteractable NearestTarget()
        {
            var player=NetworkPlayerCharacter.LocalPlayer;if(player==null||!player.IsSpawned)return null;
            return typeof(NetworkPlayerCharacter).GetMethod("FindBestInteractable",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(player,new object[]{0f}) as IInteractable;
        }

        private static void SendMovement(Vector2 movement, float yaw)
        {
            typeof(NetworkPlayerCharacter).GetMethod("SubmitMovementInputServerRpc", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
                .Invoke(NetworkPlayerCharacter.LocalPlayer, new object[] { movement, yaw, false, false });
        }

        private static void RequireHost()
        {
            if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer)
                throw new InvalidOperationException("Fixture setup is host-only.");
        }
    }
}
#endif
