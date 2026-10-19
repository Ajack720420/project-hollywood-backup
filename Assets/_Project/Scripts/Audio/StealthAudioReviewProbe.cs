#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectHollywood.Audio
{
    /// <summary>Explicit opt-in QA driver; no effect without -stealthProbe.</summary>
    public sealed class StealthAudioReviewProbe : MonoBehaviour
    {
        [Serializable] private class Command
        { public int sequence; public string action; public float x,y,z,yaw; public bool enabled; }
        [Serializable] private class Snapshot
        {
            public int command, actors, footsteps, remoteSteps, playedSteps, beats, playedBeats, voices, playingVoices, clips, ticks;
            public long tickBytes, peakTickBytes;
            public float threat, stepGain, stepRange, leftRms, rightRms, maxLeftRms, maxRightRms, master;
            public bool connected, director, serverOnly, heartbeatPlaying, crouched, occluded, localAlive, localHidden;
            public string error, scene, phase, role;
            public ulong localId, stepActor;
            public Vector3 stepWorld, stepVoice, listenerPosition, localPosition;
        }
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private string _directory, _peer, _error = "";
        private int _sequence;
        private float _nextSnapshot, _yaw, _maxLeft, _maxRight;
        private bool _driving, _dedicatedRequested, _dedicatedBotSpawned;
        private Vector2 _move;
        private GameObject _wall;
        private readonly float[] _left = new float[512], _right = new float[512];

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            var args = Environment.GetCommandLineArgs(); int at = Array.IndexOf(args, "-stealthProbe");
            if (at < 0 || at + 2 >= args.Length) return;
            var go = new GameObject("OptInStealthAudioQA"); DontDestroyOnLoad(go);
            var probe = go.AddComponent<StealthAudioReviewProbe>();
            QualitySettings.vSyncCount = 0; Application.targetFrameRate = 60;
            probe._directory = Path.GetFullPath(args[at + 1]); probe._peer = args[at + 2];
            Directory.CreateDirectory(probe._directory);
        }

        private void Update()
        {
            if (_directory == null) return;
            var local = NetworkPlayerCharacter.LocalPlayer;
            if (_driving && local != null) local.SetReviewPredictionInput(_move, _yaw, false, false);
            string path = Path.Combine(_directory, _peer + "-stealth-command.json");
            if (File.Exists(path)) try
            {
                var command = JsonUtility.FromJson<Command>(File.ReadAllText(path));
                if (command.sequence > _sequence) { _sequence = command.sequence; _error = ""; Execute(command); }
            }
            catch (Exception ex) { _error = ex.GetBaseException().Message; }
            if (_dedicatedRequested && !_dedicatedBotSpawned && MatchStateNetwork.Instance != null && MatchStateNetwork.Instance.IsSpawned)
            { MatchStateNetwork.Instance.SpawnBotSurvivorServer(); _dedicatedBotSpawned = true; }
            if (Time.unscaledTime < _nextSnapshot) return; _nextSnapshot = Time.unscaledTime + .05f;
            var director = StealthAudioDirector.Instance; var audio = AudioManager.Instance;
            var network = NetworkManager.Singleton; var match = MatchStateNetwork.Instance; var camera = Camera.main;
            local = NetworkPlayerCharacter.LocalPlayer;
            float left = 0f, right = 0f;
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null && camera != null &&
                camera.TryGetComponent<AudioListener>(out var listener) && listener.isActiveAndEnabled)
            {
                AudioListener.GetOutputData(_left, 0); AudioListener.GetOutputData(_right, 1);
                double l = 0, r = 0;
                for (int i = 0; i < _left.Length; i++) { l += _left[i] * _left[i]; r += _right[i] * _right[i]; }
                left = (float)Math.Sqrt(l / _left.Length); right = (float)Math.Sqrt(r / _right.Length);
                _maxLeft = Mathf.Max(_maxLeft, left); _maxRight = Mathf.Max(_maxRight, right);
            }
            var state = new Snapshot
            {
                command = _sequence, error = _error, scene = SceneManager.GetActiveScene().name,
                phase = match != null && match.IsSpawned ? match.Phase.Value.ToString() : "None",
                connected = network != null && network.IsConnectedClient, serverOnly = network != null && network.IsServer && !network.IsClient,
                director = director != null, actors = director != null ? director.RegisteredActorCount : 0,
                footsteps = director != null ? director.FootstepDecisions : 0, remoteSteps = director != null ? director.RemoteFootstepDecisions : 0,
                playedSteps = director != null ? director.FootstepsPlayed : 0, beats = director != null ? director.HeartbeatDecisions : 0,
                playedBeats = director != null ? director.HeartbeatsPlayed : 0, threat = director != null ? director.HeartbeatThreat : 0f,
                stepGain = director != null ? director.LastStepGain : 0, stepRange = director != null ? director.LastStepRange : 0,
                stepActor = director != null ? director.LastStepActor : 0, crouched = director != null && director.LastStepCrouched,
                occluded = director != null && director.LastStepOccluded, stepWorld = director != null ? director.LastStepWorldPosition : Vector3.zero,
                stepVoice = director != null ? director.LastStepVoicePosition : Vector3.zero,
                voices = audio != null ? audio.StealthVoiceCount : 0, playingVoices = audio != null ? audio.PlayingStealthVoices : 0,
                clips = audio != null ? audio.GeneratedClipCount : 0, heartbeatPlaying = audio != null && audio.HeartbeatVoicePlaying,
                tickBytes = director != null ? director.LastManagedTickBytes : 0, peakTickBytes = director != null ? director.PeakManagedTickBytes : 0,
                ticks = director != null ? director.SampledTicks : 0,
                leftRms = left, rightRms = right, maxLeftRms = _maxLeft, maxRightRms = _maxRight,
                master = audio != null ? audio.masterVolume : 0,
                localId = local != null ? local.NetworkObjectId : 0, localAlive = local != null && local.IsAlive.Value,
                localHidden = local != null && local.IsHidden.Value, role = local != null ? local.Role.Value.ToString() : "None",
                listenerPosition = camera != null ? camera.transform.position : Vector3.zero,
                localPosition = local != null ? local.transform.position : Vector3.zero,
            };
            File.WriteAllText(Path.Combine(_directory, _peer + "-stealth-state.json"), JsonUtility.ToJson(state));
        }

        private static NetworkPlayerCharacter Actor(PlayerRole role) => FindObjectsByType<NetworkPlayerCharacter>()
            .First(p => p.IsSpawned && !p.IsBot.Value && !p.IsRecoveryProxy.Value && p.Role.Value == role);
        private static void Server() { if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer) throw new InvalidOperationException("Host-only fixture."); }

        private void Execute(Command command)
        {
            var local = NetworkPlayerCharacter.LocalPlayer;
            switch (command.action)
            {
                case "move": _move = new Vector2(command.x, command.z); _yaw = command.yaw; _driving = true; break;
                case "stop": _driving = false; local?.SetReviewPredictionInput(Vector2.zero, _yaw, false, false); break;
                case "face": typeof(NetworkPlayerCharacter).GetField("_localCameraYaw", Private).SetValue(local, command.yaw); break;
                case "crouch": typeof(NetworkPlayerCharacter).GetMethod("ToggleCrouchServerRpc", Private).Invoke(local, null); break;
                case "pose_hunter": Server(); Actor(PlayerRole.Hunter).TeleportServer(new Vector3(command.x, command.y, command.z), command.yaw); break;
                case "pose_survivor": Server(); Actor(PlayerRole.Survivor).TeleportServer(new Vector3(command.x, command.y, command.z), command.yaw); break;
                case "cloak": Server(); var hunter = Actor(PlayerRole.Hunter); hunter.IsCloaked.Value = command.enabled; hunter.CloakRemaining.Value = command.enabled ? 20f : 0f; break;
                case "hidden": Server(); Actor(PlayerRole.Survivor).IsHidden.Value = command.enabled; break;
                case "spectator": Server(); var observing = FindObjectsByType<NetworkPlayerCharacter>()
                    .First(p => p.IsSpawned && !p.IsBot.Value && !p.IsRecoveryProxy.Value && p.Role.Value != PlayerRole.Hunter);
                    observing.Role.Value = command.enabled ? PlayerRole.Spectator : PlayerRole.Survivor;
                    MatchStateNetwork.Instance.SyncPlayerStatsServer(observing); break;
                case "eliminate": Server(); var survivor = Actor(PlayerRole.Survivor); survivor.Health.Value = 0; survivor.IsAlive.Value = false;
                    MatchStateNetwork.Instance.OnSurvivorEliminatedServer(survivor, Actor(PlayerRole.Hunter).OwnerClientId); break;
                case "wall_on":
                    if (_wall != null) Destroy(_wall);
                    _wall = GameObject.CreatePrimitive(PrimitiveType.Cube); _wall.name = "OptInSoundOcclusionWall";
                    _wall.transform.position = new Vector3(command.x, command.y, command.z); _wall.transform.localScale = new Vector3(.2f, 3f, 20f);
                    Physics.SyncTransforms(); break;
                case "wall_off": if (_wall != null) Destroy(_wall); break;
                case "mute": AudioManager.Instance.masterVolume = command.enabled ? 0f : .65f; break;
                case "reset_meter": _maxLeft = _maxRight = 0; StealthAudioDirector.Instance?.ResetReviewAllocationPeak(); break;
                case "duplicate_registration": StealthAudioDirector.Register(local); StealthAudioDirector.Register(local); break;
                case "start_dedicated":
                    var network = NetworkManager.Singleton;
                    network.GetComponent<UnityTransport>().SetConnectionData("127.0.0.1", 7811, "127.0.0.1");
                    if (!network.StartServer()) throw new InvalidOperationException("Dedicated fixture did not start.");
                    network.SceneManager.LoadScene("NetworkTest", LoadSceneMode.Single); _dedicatedRequested = true; break;
                case "quit": NetworkManager.Singleton?.Shutdown(); Application.Quit(); break;
            }
        }
    }
}
#endif
