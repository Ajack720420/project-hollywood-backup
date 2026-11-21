#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.IO;
using System.Linq;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using ProjectHollywood.Player;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectHollywood.Networking
{
    // Opt-in development driver for validating the animation mechanics across real processes. A built client started with
    //   -mechanicsProbe <dir> <port> [-mpBuildIdOverride <id>]
    // joins 127.0.0.1:<port>, readies up, sends only ordinary owner requests (emote, dodge, drink, interact, movement)
    // when the host writes <dir>/client-command.json, and every 0.1 s writes what this peer sees to <dir>/<name>.json.
    // It never writes gameplay state itself: everything it reports came through replication.
    public sealed class MechanicsReviewProbe : MonoBehaviour
    {
        [Serializable] private class Command { public int sequence; public string action, arg; public float x, z, yaw, seconds; }
        [Serializable] private class Actor
        {
            public ulong id, owner; public string role, motionKey, layerKey, prompt;
            public bool bot, alive, local;
            public string action; public int variant; public uint sequence; public float elapsed, duration;
            public string hold; public int holdId; public int stamina, soda, health;
            public float x, y, z, yaw, seatFit;
            // How this client draws the body turned from the look (BodyFacing, locomotion plan phase 2).
            public float bodyOff;
            // The local guest's own prediction: dodges stepped ahead of the host, corrections the host made, the last error.
            public int predictedDodges, corrections; public float predictionError;
        }
        [Serializable] private class Prop { public int index; public ulong holder; public int flags; public float x, y, z, yaw, shownX, shownY, shownZ; }
        [Serializable] private class Npc { public string name, key; public bool hyped; }
        [Serializable] private class Snapshot
        {
            public int command; public string lastAction, error, scene, phase;
            public bool connected; public ulong localObject; public double serverTime;
            public Actor[] actors; public Prop[] props; public float[] shelfRestockIn; public Npc[] npcs;
        }

        private string _directory, _name;
        private ushort _port;
        private int _sequence; private string _lastAction = "", _error = "";
        private float _nextSnapshot, _moveUntil;
        private Vector2 _move; private float _moveYaw;
        private bool _joined;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            var args = Environment.GetCommandLineArgs();
            int flag = Array.IndexOf(args, "-mechanicsProbe");
            if (flag < 0 || flag + 2 >= args.Length) return;
            var go = new GameObject("OptInMechanicsReviewProbe");
            DontDestroyOnLoad(go);
            var probe = go.AddComponent<MechanicsReviewProbe>();
            probe._directory = Path.GetFullPath(args[flag + 1]);
            probe._port = ushort.Parse(args[flag + 2]);
            int nameFlag = Array.IndexOf(args, "-probeName");
            probe._name = nameFlag >= 0 && nameFlag + 1 < args.Length ? args[nameFlag + 1] : "client";
            Directory.CreateDirectory(probe._directory);
            probe.StartCoroutine(probe.Join());
        }

        private IEnumerator Join()
        {
            float give = Time.realtimeSinceStartup + 60;
            while (SessionController.Instance == null && Time.realtimeSinceStartup < give) yield return null;
            yield return new WaitForSecondsRealtime(1.5f);
            if (SessionController.Instance == null) { _error = "no session controller"; yield break; }
            SessionController.Instance.localPlayerName = "Probe " + _name;
            SessionController.Instance.preferredRole = PlayerRole.Survivor;
            // Review runs share one PC with the editor host: a cold DetroitNeighborhood load can stall either side for longer
            // than the shipped 30 s transport timeout or the 10 s approval wait, and a long frame overflows the 128-packet
            // receive queue. Opt-in probe only; normal clients keep the
            // scene settings. A join that still times out is retried rather than abandoned.
            // The guest shares a 14 GB PC with the editor host and pages for tens of seconds at full quality: quarter-resolution
            // textures (before the neighborhood loads) and no shadows keep it resident. Review probe only.
            QualitySettings.globalTextureMipmapLimit = 2;
            QualitySettings.shadows = ShadowQuality.Disable;
            var manager = NetworkManager.Singleton;
            var transport = manager ? manager.GetComponent<Unity.Netcode.Transports.UTP.UnityTransport>() : null;
            if (transport) { transport.DisconnectTimeoutMS = 180000; transport.MaxPacketQueueSize = 16384; }
            if (manager) manager.NetworkConfig.ClientConnectionBufferTimeout = 120;
            for (int attempt = 1; NetworkPlayerCharacter.LocalPlayer == null; attempt++)
            {
                if (attempt > 6) { _error = "join failed after 6 attempts"; yield break; }
                while (manager && (manager.IsListening || manager.ShutdownInProgress)) yield return null;
                var join = SessionController.Instance.JoinLocalAsync("127.0.0.1", _port);
                while (!join.IsCompleted) yield return null;
                Debug.Log("[MechanicsReviewProbe] NETCONFIG attempt " + attempt + "\n" + NetConfigReport.Describe(manager));
                if (!join.Result.success) { _error = "join failed: " + join.Result.errorMessage; yield return new WaitForSecondsRealtime(3); continue; }
                // Until the local player spawns, or the attempt ends (approval timed out, refused) and the client stops listening.
                while (NetworkPlayerCharacter.LocalPlayer == null && manager && manager.IsListening) yield return null;
                if (NetworkPlayerCharacter.LocalPlayer == null) yield return new WaitForSecondsRealtime(3);
            }
            _error = "";
            _joined = true;
            NetworkPlayerCharacter.LocalPlayer.SetLobbyReadyRpc(true);
        }

        private void LateUpdate()
        {
            if (_directory == null) return;
            var me = NetworkPlayerCharacter.LocalPlayer;
            // Movement is queued after the controller's own (empty) input so this one is what the next physics step sends.
            if (me != null && Time.realtimeSinceStartup < _moveUntil) me.SetReviewPredictionInput(_move, _moveYaw, false, false);
            string commandPath = Path.Combine(_directory, _name + "-command.json");
            if (File.Exists(commandPath))
            {
                try
                {
                    var cmd = JsonUtility.FromJson<Command>(File.ReadAllText(commandPath));
                    if (cmd != null && cmd.sequence > _sequence) { _sequence = cmd.sequence; _lastAction = cmd.action; _error = ""; Execute(cmd, me); }
                }
                catch (IOException) { }
                catch (Exception e) { _error = e.GetBaseException().Message; }
            }
            if (Time.realtimeSinceStartup < _nextSnapshot) return;
            _nextSnapshot = Time.realtimeSinceStartup + .1f;
            try { Write(me); } catch (IOException) { }
        }

        private void Execute(Command cmd, NetworkPlayerCharacter me)
        {
            if (cmd.action == "quit") { Application.Quit(); return; }
            // A transport drop (not a leave): the session's own reconnect brings this guest back mid-match.
            if (cmd.action == "drop") { NetworkManager.Singleton.Shutdown(); return; }
            if (cmd.action == "resume") { SessionController.Instance.RetryLastConnection(); return; }
            if (me == null) throw new InvalidOperationException("not joined");
            switch (cmd.action)
            {
                case "ready": me.SetLobbyReadyRpc(true); break;
                case "emote": me.RequestEmoteRpc((EmoteId)Enum.Parse(typeof(EmoteId), cmd.arg)); break;
                case "spam_emote": for (int i = 0; i < 10; i++) me.RequestEmoteRpc((EmoteId)Enum.Parse(typeof(EmoteId), cmd.arg)); break;
                case "dodge":
                {
                    // As a player presses it: the stick that picks this dodge and the camera's yaw. Holding still meanwhile keeps
                    // the movement commands coming, which a guest's dodge is stepped on (NetworkPlayerCharacter.PressDodge).
                    var direction = (DodgeDirection)Enum.Parse(typeof(DodgeDirection), cmd.arg);
                    var stick = direction == DodgeDirection.Left ? Vector2.left : direction == DodgeDirection.Right ? Vector2.right : Vector2.up;
                    float yaw = me.transform.eulerAngles.y;
                    _move = Vector2.zero; _moveYaw = yaw; _moveUntil = Time.realtimeSinceStartup + 2.5f;
                    me.SetReviewPredictionInput(Vector2.zero, yaw, false, false);
                    me.PressDodge(stick, yaw);
                    break;
                }
                case "drink": me.RequestDrinkRpc(); break;
                case "interact": me.RequestInteractServerRpc(); break;
                case "move": _move = new Vector2(cmd.x, cmd.z); _moveYaw = cmd.yaw; _moveUntil = Time.realtimeSinceStartup + cmd.seconds; break;
                default: throw new InvalidOperationException("unknown action " + cmd.action);
            }
        }

        private void Write(NetworkPlayerCharacter me)
        {
            var match = MatchStateNetwork.Instance;
            var world = MechanicsWorldDirector.Instance;
            double now = MechanicsWorldDirector.Now;
            var state = new Snapshot
            {
                command = _sequence, lastAction = _lastAction, error = _error, scene = SceneManager.GetActiveScene().name,
                phase = match != null && match.IsSpawned ? match.Phase.Value.ToString() : "None",
                connected = _joined && NetworkManager.Singleton != null && NetworkManager.Singleton.IsConnectedClient,
                localObject = me != null ? me.NetworkObjectId : 0, serverTime = now,
                actors = NetworkPlayerCharacter.MechanicsActors.Where(p => p != null && p.IsSpawned).Select(p =>
                {
                    var motion = p.GetComponent<SkeletalActionPresentation>()?.Motion;
                    var a = p.BodyAction.Value;
                    return new Actor
                    {
                        id = p.NetworkObjectId, owner = p.OwnerClientId, role = p.Role.Value.ToString(), bot = p.IsBot.Value, alive = p.IsAlive.Value, local = p == me,
                        action = p.BodyActionBusy ? a.kind.ToString() : "None", variant = a.variant, sequence = a.sequence, elapsed = p.BodyActionElapsed, duration = a.duration,
                        hold = p.Hold.Value.kind.ToString(), holdId = p.Hold.Value.id, stamina = p.StaminaPercent.Value, soda = p.SodaCount.Value, health = p.Health.Value,
                        x = p.transform.position.x, y = p.transform.position.y, z = p.transform.position.z, yaw = p.transform.eulerAngles.y,
                        motionKey = motion?.CurrentKey ?? "", layerKey = motion?.MechanicsLayerKey ?? "", seatFit = motion?.SeatAlignment ?? 0,
                        bodyOff = p.GetComponent<SkeletalActionPresentation>()?.BodyYawOffset ?? 0f,
                        prompt = p == me ? p.CurrentInteractionPrompt : "",
                        predictedDodges = p == me ? p.OwnDodgesPredicted : 0, corrections = p == me ? p.PredictionCorrections : 0,
                        predictionError = p == me ? p.LastPredictionError : 0,
                    };
                }).ToArray(),
                props = world == null ? new Prop[0] : Enumerable.Range(0, MatchStateNetwork.MechanicsPropCount).Select(i =>
                {
                    var s = world.Prop(i);
                    Transform shown = world.carts.Where(c => c && c.propIndex == i).Select(c => c.transform).FirstOrDefault()
                        ?? world.cartons.Where(c => c && c.propIndex == i).Select(c => c.transform).FirstOrDefault();
                    return new Prop { index = i, holder = s.holder, flags = s.flags, x = s.position.x, y = s.position.y, z = s.position.z, yaw = s.yaw,
                        shownX = shown ? shown.position.x : 0, shownY = shown ? shown.position.y : 0, shownZ = shown ? shown.position.z : 0 };
                }).ToArray(),
                shelfRestockIn = world == null ? new float[0] : Enumerable.Range(0, ShelfStock.Capacity).Select(i => world.ShelfRestockIn(i)).ToArray(),
                npcs = FindObjectsByType<AmbientNpc>().Select(n => new Npc { name = n.name, key = n.CurrentKey, hyped = n.Hyped }).ToArray(),
            };
            string path = Path.Combine(_directory, _name + ".json");
            File.WriteAllText(path + ".tmp", JsonUtility.ToJson(state, true));
            File.Copy(path + ".tmp", path, true);
        }
    }
}
#endif
