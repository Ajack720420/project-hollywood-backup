#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.IO;
using System.Linq;
using ProjectHollywood.Player;
using ProjectHollywood.Gameplay;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Networking
{
    // Explicit development-only switch. Fixtures stay separate from production actions.
    public sealed class OilArsenalReviewProbe:MonoBehaviour
    {
        [Serializable] private class Command { public int sequence;public string action;public float value; }
        [Serializable] private class Person
        {
            public ulong id,owner;public string role;public bool alive,bot,sliding,gun,axe,hud;
            public int health,pressure,kills;public uint epoch;public float x,y,z,slide,fire,spray,rush;
        }
        [Serializable] private class Snapshot
        {
            public int command,mode;public string error,phase;public Person[] players;
        }
        private string _directory,_peer,_error="";private int _sequence;private float _next;
        private GameObject _wall;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            var args=Environment.GetCommandLineArgs();int i=Array.IndexOf(args,"-oilReview");
            if(i<0||i+2>=args.Length)return;
            var go=new GameObject("OptInOilArsenalReview");DontDestroyOnLoad(go);
            var probe=go.AddComponent<OilArsenalReviewProbe>();probe._directory=Path.GetFullPath(args[i+1]);probe._peer=args[i+2];
            Directory.CreateDirectory(probe._directory);
        }
        private void Update()
        {
            if(_directory==null)return;
            var path=Path.Combine(_directory,_peer+"-oil-command.json");
            if(File.Exists(path))try
            {
                var cmd=JsonUtility.FromJson<Command>(File.ReadAllText(path));
                if(cmd.sequence>_sequence){_sequence=cmd.sequence;_error="";Execute(cmd);}
            }
            catch(Exception e){_error=e.GetBaseException().Message;}
            if(Time.unscaledTime<_next)return;_next=Time.unscaledTime+.04f;
            var match=MatchStateNetwork.Instance;
            var state=new Snapshot {command=_sequence,error=_error,phase=match!=null&&match.IsSpawned?match.Phase.Value.ToString():"None",
                mode=NetworkPlayerCharacter.LocalPlayer?.PredictionMovementMode??0,
                players=FindObjectsByType<NetworkPlayerCharacter>().Where(p=>p.IsSpawned).Select(p=>new Person
                {id=p.NetworkObjectId,owner=p.OwnerClientId,role=p.Role.Value.ToString(),alive=p.IsAlive.Value,bot=p.IsBot.Value,
                    health=p.Health.Value,pressure=p.OilGunPressure.Value,kills=p.OilEliminations.Value,sliding=p.IsOilSliding.Value,
                    slide=p.OilSlideRemaining.Value,fire=p.OilFireCooldown.Value,spray=p.OilSprayCooldown.Value,rush=p.OilRushRemaining.Value,
                    x=p.transform.position.x,y=p.transform.position.y,z=p.transform.position.z,epoch=p.MovementEpoch.Value,
                    gun=p.GetComponentsInChildren<Transform>(true).Any(t=>t.name=="Baby Oil Pressure Gun"),
                    axe=p.GetComponentsInChildren<Transform>(true).Any(t=>t.name=="Hunter Axe"),hud=p.GetComponentInChildren<UI.OilArsenalHud>()!=null}).ToArray()};
            File.WriteAllText(Path.Combine(_directory,_peer+"-oil-state.json"),JsonUtility.ToJson(state));
        }
        private void Execute(Command cmd)
        {
            var local=NetworkPlayerCharacter.LocalPlayer;
            var all=FindObjectsByType<NetworkPlayerCharacter>().Where(p=>p.IsSpawned).ToArray();
            var hunter=all.FirstOrDefault(p=>p.Role.Value==PlayerRole.Hunter);
            var survivor=all.FirstOrDefault(p=>p.Role.Value==PlayerRole.Survivor&&!p.IsBot.Value);
            switch(cmd.action)
            {
                case "quit":Application.Quit();return;
                case "ready":local.SetLobbyReadyRpc(true);return;
                case "start":MatchStateNetwork.Instance.RequestStartCountdownServerRpc();return;
                case "fire":local.RequestOilGunRpc(cmd.value);return;
                case "spray":local.RequestOilSprayRpc(cmd.value);return;
                case "rush":local.RequestOilRushRpc();return;
                case "axe":local.RequestPrimaryAttackServerRpc();return;
                case "spam":for(int i=0;i<20;i++)local.RequestOilGunRpc(0);return;
                case "foreign_fire":hunter.RequestOilGunRpc(0);return;
                case "invalid_pitch":local.RequestOilGunRpc(float.NaN);return;
                case "capture":StartCoroutine(gameObject.AddComponent<UI.OnlineUpgradeCapture>().Save(Path.Combine(_directory,_peer+"-"+_sequence+".png")));return;
            }
            if(NetworkManager.Singleton==null||!NetworkManager.Singleton.IsServer)throw new InvalidOperationException("Host-only oil fixture.");
            switch(cmd.action)
            {
                case "setup":
                    if(_wall)Destroy(_wall);
                    hunter.ResetForMatchServer(PlayerRole.Hunter,new Vector3(4,.05f,-10),0);
                    survivor.ResetForMatchServer(PlayerRole.Survivor,new Vector3(4,.05f,-2),180);
                    foreach(var p in all.Where(p=>p.IsBot.Value))
                    {var bot=p.GetComponent<SurvivorBotController>();if(bot)bot.enabled=false;p.TeleportServer(new Vector3(12,.05f,12),0);}
                    break;
                case "wall":
                    if(_wall)Destroy(_wall);_wall=GameObject.CreatePrimitive(PrimitiveType.Cube);_wall.name="Oil review wall";
                    _wall.transform.position=new Vector3(4,1.5f,-6);_wall.transform.localScale=new Vector3(5,3,.3f);Physics.SyncTransforms();break;
                case "clear_wall":if(_wall)Destroy(_wall);break;
                case "stun":hunter.ApplyStunServer(2);break;
                case "far":survivor.TeleportServer(new Vector3(4,.05f,5),180);break;
                case "reposition":survivor.TeleportServer(new Vector3(4,.05f,-2),180);break;
                case "setup_kill":
                    var victim=all.FirstOrDefault(p=>p.IsBot.Value&&p.IsAlive.Value)??MatchStateNetwork.Instance.SpawnBotSurvivorServer();
                    if(victim==null)throw new InvalidOperationException("Could not create test survivor.");
                    var controller=victim.GetComponent<SurvivorBotController>();if(controller)controller.enabled=false;
                    victim.ResetForMatchServer(PlayerRole.Survivor,hunter.transform.position+hunter.transform.forward*1.6f,180);
                    victim.Health.Value=25;survivor.TeleportServer(new Vector3(12,.05f,8),180);break;
                case "restock":hunter.OilGunPressure.Value=hunter.OilGunCapacity;break;
                case "recover_hunter":
                    var saved=hunter.CaptureRecoveryState();hunter.ResetForMatchServer(PlayerRole.Hunter,hunter.transform.position,0);
                    hunter.RestoreRecoveryStateServer(saved);break;
                case "swap":
                    hunter.ResetForMatchServer(PlayerRole.Survivor,new Vector3(4,.05f,-2),180);
                    survivor.ResetForMatchServer(PlayerRole.Hunter,new Vector3(4,.05f,-10),0);break;
                case "pressure_zero":hunter.OilGunPressure.Value=0;break;
                case "rewind_rush":
                    hunter.TeleportServer(new Vector3(4,.05f,-10),0);hunter.OilRushCooldown.Value=0;
                    hunter.OilGunPressure.Value=hunter.OilGunCapacity;break;
                default:throw new InvalidOperationException("Unknown oil fixture: "+cmd.action);
            }
        }
    }
}
#endif

