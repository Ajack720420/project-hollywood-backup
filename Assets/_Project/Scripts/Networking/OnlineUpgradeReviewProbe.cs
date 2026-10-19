#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using ProjectHollywood.Player;
using ProjectHollywood.UI;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectHollywood.Networking
{
    /// <summary>Opt-in standalone QA; never reads/writes recovery capabilities to evidence files.</summary>
    public sealed class OnlineUpgradeReviewProbe : MonoBehaviour
    {
        [Serializable] private class Command { public int sequence;public string action,text;public float x,z,yaw; }
        [Serializable] private class Person
        {
            public ulong client,owner;public string role,name;public bool alive,proxy,bot;
            public int health,medkits,oil,bat;public float x,y,z,slow;
        }
        [Serializable] private class Snapshot
        {
            public int command,roster,ready,reservations,pending,corrections,diagnosticPeers;
            public uint ack,snapshot;public int predictionMode,rejectedModes;
            public bool connected,listening,reconnecting,busy,canRetry,hostReady,clientReady;
            public string error,phase,scene,status,diagnostics,cloudProject,joinCode,sessionMode;
            public CloudLobby[] publicSessions;
            public float earlyLocalTravel,earlyServerTravel,predictionError,rtt,jitter;
            public Person[] players;
            public LobbyRow[] rosterEntries;
        }
        [Serializable] private class LobbyRow { public ulong client;public string name;public bool ready,connected; }
        [Serializable] private class CloudLobby { public string Id,Name,Map;public int Players,Capacity; }
        private string _directory,_peer,_error="",_originalCapability;
        private string _reviewJoinAddress="127.0.0.1";
        private ushort _reviewJoinPort=7804;
        private int _sequence;private float _nextWrite,_sampleAt=-1;
        private Vector3 _sampleStart;
        private float _earlyLocal,_earlyServer;
        private static readonly BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            var args=Environment.GetCommandLineArgs();int index=Array.IndexOf(args,"-onlineProbe");
            if(index<0||index+2>=args.Length)return;
            var go=new GameObject("OptInOnlineUpgradeReview");DontDestroyOnLoad(go);
            var probe=go.AddComponent<OnlineUpgradeReviewProbe>();
            probe._directory=Path.GetFullPath(args[index+1]);probe._peer=args[index+2];Directory.CreateDirectory(probe._directory);
            int port=Array.IndexOf(args,"-port");
            if(port>=0&&port+1<args.Length&&ushort.TryParse(args[port+1],out ushort configuredPort))probe._reviewJoinPort=configuredPort;
            int address=Array.IndexOf(args,"-ip");
            if(address>=0&&address+1<args.Length)probe._reviewJoinAddress=args[address+1];
        }

        private void Update()
        {
            if(_directory==null)return;
            string path=Path.Combine(_directory,_peer+"-online-command.json");
            if(File.Exists(path))try
            {
                var command=JsonUtility.FromJson<Command>(File.ReadAllText(path));
                if(command.sequence>_sequence){_sequence=command.sequence;_error="";Execute(command);}
            }
            catch(Exception ex){_error=ex.GetBaseException().Message;}
            var local=NetworkPlayerCharacter.LocalPlayer;
            if(_sampleAt>0&&Time.unscaledTime>=_sampleAt&&local!=null)
            {_earlyLocal=Vector3.Distance(local.transform.position,_sampleStart);_earlyServer=Vector3.Distance(local.SyncedPosition.Value,_sampleStart);_sampleAt=-1;}
            if(Time.unscaledTime<_nextWrite)return;_nextWrite=Time.unscaledTime+.03f;
            var session=SessionController.Instance;var match=MatchStateNetwork.Instance;var manager=NetworkManager.Singleton;
            bool hostReady=false,clientReady=false;
            var rows=Array.Empty<LobbyRow>();
            if(match!=null&&match.IsSpawned)foreach(var p in match.Players)
            {if(p.clientId==0)hostReady=p.isReady;else if(!p.isBot)clientReady=p.isReady;}
            if(match!=null&&match.IsSpawned)
            {
                rows=new LobbyRow[match.Players.Count];
                for(int i=0;i<rows.Length;i++) {var p=match.Players[i];rows[i]=new LobbyRow
                    {client=p.clientId,name=p.playerName.ToString(),ready=p.isReady,connected=p.isConnected};}
            }
            var state=new Snapshot
            {
                command=_sequence,error=_error,scene=SceneManager.GetActiveScene().name,
                connected=manager!=null&&manager.IsConnectedClient,listening=manager!=null&&manager.IsListening,
                phase=match!=null&&match.IsSpawned?match.Phase.Value.ToString():"None",
                roster=match!=null&&match.IsSpawned?match.Players.Count:0,ready=match!=null&&match.IsSpawned?match.ReadyHumans:0,
                reservations=session?.RecoveryReservations??0,reconnecting=session!=null&&session.IsReconnecting,busy=session!=null&&session.IsSessionBusy,
                canRetry=session!=null&&session.CanRetryConnection,
                status=session?.LastStatusMessage??"",diagnostics=session?.Diagnostics?.Status??"",
                cloudProject=Application.cloudProjectId,joinCode=session?.ActiveJoinCodeOrAddress??"",
                sessionMode=session?.ActiveService?.Mode.ToString()??"None",
                publicSessions=session?.PublicSessions?.Select(p=>new CloudLobby {Id=p.Id,Name=p.Name,Map=p.Map,Players=p.Players,Capacity=p.Capacity}).ToArray()??Array.Empty<CloudLobby>(),
                diagnosticPeers=session?.Diagnostics?.PeerCount??0,rtt=session?.Diagnostics?.LocalLink?.Rtt??0,jitter=session?.Diagnostics?.LocalLink?.Jitter??0,
                earlyLocalTravel=_earlyLocal,earlyServerTravel=_earlyServer,
                pending=local?.PredictionPendingInputs??0,ack=local?.LastAcknowledgedInput??0,corrections=local?.PredictionCorrections??0,
                snapshot=local?.LastAcceptedSnapshot??0,predictionMode=local?.PredictionMovementMode??0,rejectedModes=local?.RejectedSnapshotModeChanges??0,
                predictionError=local?.LastPredictionError??0,hostReady=hostReady,clientReady=clientReady,
                rosterEntries=rows,
                players=FindObjectsByType<NetworkPlayerCharacter>().Where(p=>p.IsSpawned).Select(p=>new Person
                {client=p.SessionClientId,owner=p.OwnerClientId,role=p.Role.Value.ToString(),name=p.PlayerNameNet.Value.ToString(),
                    proxy=p.IsRecoveryProxy.Value,bot=p.IsBot.Value,alive=p.IsAlive.Value,health=p.Health.Value,medkits=p.MedkitCount.Value,
                    oil=p.BabyOilCount.Value,bat=p.BatDurability.Value,slow=p.OilSlowRemaining.Value,x=p.transform.position.x,y=p.transform.position.y,z=p.transform.position.z}).ToArray()
            };
            File.WriteAllText(Path.Combine(_directory,_peer+"-online-state.json"),JsonUtility.ToJson(state));
        }

        private JoinTicket Ticket => (JoinTicket)typeof(SessionController).GetField("_ticket",Private).GetValue(SessionController.Instance);
        private void Execute(Command command)
        {
            var session=SessionController.Instance;var local=NetworkPlayerCharacter.LocalPlayer;var match=MatchStateNetwork.Instance;
            switch(command.action)
            {
                case "quit":Application.Quit();break;
                case "capture":StartCoroutine(gameObject.AddComponent<OnlineUpgradeCapture>().Save(Path.Combine(_directory,_peer+"-"+_sequence+".png")));break;
                case "browser":
                    var menu=FindFirstObjectByType<MainMenuUI>();
                    typeof(MainMenuUI).GetMethod("ShowPublicBrowser",Private).Invoke(menu,null);break;
                case "ready":local.SetLobbyReadyRpc(true);break;
                case "unready":local.SetLobbyReadyRpc(false);break;
                case "foreign_ready":FindObjectsByType<NetworkPlayerCharacter>().First(p=>p.OwnerClientId==0&&!p.IsBot.Value&&!p.IsRecoveryProxy.Value).SetLobbyReadyRpc(true);break;
                case "predict":_sampleStart=local.transform.position;_sampleAt=Time.unscaledTime+.06f;local.SetReviewPredictionInput(new Vector2(command.x,command.z),command.yaw,false,false);break;
                case "stop":local.SetReviewPredictionInput(Vector2.zero,command.yaw,false,false);break;
                case "drop":NetworkManager.Singleton.Shutdown();break;
                case "hold_reconnect":typeof(SessionController).GetField("_intentionalLeave",Private).SetValue(session,true);break;
                case "resume":session.RetryLastConnection();break;
                case "bad_capability":_originalCapability=Ticket.capability;Ticket.capability=JoinTicket.Create("x",PlayerRole.None).capability;break;
                case "restore_capability":Ticket.capability=_originalCapability;break;
                case "wrong_protocol":Ticket.protocol="WRONG";break;
                case "correct_protocol":Ticket.protocol=JoinTicket.Protocol;break;
                case "find_public":_=session.FindPublicSessionsAsync();break;
                case "relay_host":_=session.StartRelayHostAsync("NetworkTest");break;
                case "relay_join":_=session.JoinRelayByCodeAsync(command.text);break;
                case "relay_join_public":_=session.JoinPublicSessionAsync(session.PublicSessions.First(p=>p.Id==command.text));break;
                case "leave":session.LeaveSessionAndReturnToMenu();break;
                case "host_again":_=session.StartLocalHostAsync(_reviewJoinAddress,_reviewJoinPort,"NetworkTest");break;
                case "join_again":_=session.JoinLocalAsync(_reviewJoinAddress,_reviewJoinPort);break;
                case "invalid_input":
                case "stale_input":
                    var input=new MovementCommand {sequence=local.LastAcknowledgedInput+100,epoch=local.MovementEpoch.Value,move=new Vector2(float.NaN,0)};
                    if(command.action=="stale_input"){input.epoch--;input.move=Vector2.one;}
                    typeof(NetworkPlayerCharacter).GetMethod("SubmitMovementBatchRpc",Private).Invoke(local,new object[]{input,input,input});break;
                case "setup_recovery":
                    RequireHost();var survivor=FindObjectsByType<NetworkPlayerCharacter>().First(p=>p.Role.Value==PlayerRole.Survivor&&!p.IsBot.Value&&!p.IsRecoveryProxy.Value);
                    survivor.Health.Value=50;survivor.MedkitCount.Value=1;survivor.BatDurability.Value=1;survivor.ApplyOilSlowServer(20);
                    match.SyncPlayerStatsServer(survivor);session.CacheRecoveryState(survivor);break;
                case "snapshot_ordering":
                    RequireHost();StartCoroutine(FindObjectsByType<NetworkPlayerCharacter>().First(p=>!p.IsOwner&&!p.IsBot.Value&&!p.IsRecoveryProxy.Value).ReviewSnapshotOrdering());break;
                case "expire":
                    RequireHost();var ledger=(RecoveryLedger)typeof(SessionController).GetField("_recovery",Private).GetValue(session);
                    foreach(var entry in ledger.Records)entry.expiresAt=Time.realtimeSinceStartupAsDouble-.1;break;
            }
        }
        private static void RequireHost(){if(NetworkManager.Singleton==null||!NetworkManager.Singleton.IsServer)throw new InvalidOperationException("Host-only fixture.");}
    }
}
#endif
