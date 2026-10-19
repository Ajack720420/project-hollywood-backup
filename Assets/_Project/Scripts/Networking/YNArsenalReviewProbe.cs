#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.IO;
using System.Linq;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Player;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectHollywood.Networking
{
    // Opt-in fixtures exercise real owner RPCs. They are never installed in a normal session.
    public sealed class YNArsenalReviewProbe : MonoBehaviour
    {
        [Serializable] private class Command { public int sequence, weapon; public string action; public bool enabled; public float x, z, yaw, pitch; }
        [Serializable] private class Person
        {
            public ulong id, owner; public string role, weapon; public bool alive, proxy, stunned, sliding, switchActive, presentation, hud, controller;
            public int freeze, time, pressure, kills, queued, health; public uint epoch;
            public float x, y, z, frozen, immunity, timeSlow, timeImmunity, freezeCooldown, timeCooldown, charge, recovery, drag;
        }
        [Serializable] private class Snapshot { public int command, ownershipDenials; public ulong localId; public string error, phase, scene, protocol; public Person[] players; }
        private string _directory, _peer, _error = "";
        private int _sequence, _ownershipDenials; private float _next, _yaw; private bool _drive; private Vector2 _move;
        private GameObject _wall;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            var args = Environment.GetCommandLineArgs(); int at = Array.IndexOf(args, "-arsenalProbe");
            if (at < 0 || at + 2 >= args.Length) return;
            var go = new GameObject("OptInYNArsenalQA"); DontDestroyOnLoad(go);
            var probe = go.AddComponent<YNArsenalReviewProbe>();
            probe._directory = Path.GetFullPath(args[at + 1]); probe._peer = args[at + 2]; Directory.CreateDirectory(probe._directory);
            QualitySettings.vSyncCount = 0; Application.targetFrameRate = 60;
        }
        private void Update()
        {
            if (_directory == null) return;
            if (_drive && NetworkPlayerCharacter.LocalPlayer) NetworkPlayerCharacter.LocalPlayer.SetReviewPredictionInput(_move, _yaw, false, false);
            var path = Path.Combine(_directory, _peer + "-arsenal-command.json");
            if (File.Exists(path)) try
            {
                var cmd = JsonUtility.FromJson<Command>(File.ReadAllText(path));
                if (cmd.sequence > _sequence) { _sequence = cmd.sequence; _error = ""; Execute(cmd); }
            }
            catch (Exception ex) { _error = ex.GetBaseException().Message; }
            if (Time.unscaledTime < _next) return; _next = Time.unscaledTime + .04f;
            var match = MatchStateNetwork.Instance;
            var state = new Snapshot { command = _sequence, ownershipDenials = _ownershipDenials, error = _error, localId = NetworkPlayerCharacter.LocalPlayer?.NetworkObjectId ?? 0,
                phase = match != null && match.IsSpawned ? match.Phase.Value.ToString() : "None", scene = SceneManager.GetActiveScene().name,
                protocol = JoinTicket.Protocol, players = FindObjectsByType<NetworkPlayerCharacter>().Where(p => p.IsSpawned).Select(p => new Person
                {
                    id = p.NetworkObjectId, owner = p.OwnerClientId, role = p.Role.Value.ToString(), weapon = p.EquippedSurvivorWeapon.Value.ToString(),
                    alive = p.IsAlive.Value, proxy = p.IsRecoveryProxy.Value, stunned = p.IsStunned.Value, sliding = p.IsOilSliding.Value,
                    switchActive = p.SwitchActive.Value, freeze = p.FreezeCharges.Value, time = p.TimeCharges.Value, pressure = p.OilGunPressure.Value,
                    kills = p.OilEliminations.Value, queued = p.SwitchQueuedShots.Value, health = p.Health.Value, epoch = p.MovementEpoch.Value,
                    frozen = p.FrozenRemaining.Value, immunity = p.FreezeImmunityRemaining.Value, timeSlow = p.TimeSlowRemaining.Value,
                    timeImmunity = p.TimeImmunityRemaining.Value, freezeCooldown = p.FreezeFireCooldown.Value, timeCooldown = p.TimeFireCooldown.Value,
                    charge = p.SwitchCharge.Value, recovery = p.SwitchRecoveryRemaining.Value, drag = p.SwitchDragRemaining.Value,
                    x = p.transform.position.x, y = p.transform.position.y, z = p.transform.position.z,
                    presentation = p.GetComponent<YNArsenalPresentation>() != null, hud = p.GetComponentInChildren<UI.YNArsenalHud>() != null,
                    controller = p.GetComponent<CharacterController>().enabled
                }).ToArray() };
            File.WriteAllText(Path.Combine(_directory, _peer + "-arsenal-state.json"), JsonUtility.ToJson(state));
        }
        private static NetworkPlayerCharacter Actor(PlayerRole role) => FindObjectsByType<NetworkPlayerCharacter>()
            .First(p => p.IsSpawned && !p.IsBot.Value && !p.IsRecoveryProxy.Value && p.Role.Value == role);
        private void ExpectOwnershipDenial(Action request)
        {
            try { request(); }
            catch (RpcException ex) when (ex.Message == "This RPC can only be sent by its owner.") { _ownershipDenials++; }
        }
        private void Execute(Command cmd)
        {
            var local = NetworkPlayerCharacter.LocalPlayer;
            switch (cmd.action)
            {
                case "quit": NetworkManager.Singleton?.Shutdown(); Application.Quit(); return;
                case "freeze": local.RequestSurvivorRayRpc(false, cmd.pitch); return;
                case "time": local.RequestSurvivorRayRpc(true, cmd.pitch); return;
                case "nan": local.RequestSurvivorRayRpc(false, float.NaN); return;
                case "foreign_freeze": ExpectOwnershipDenial(() => Actor(PlayerRole.Survivor).RequestSurvivorRayRpc(false, 0)); return;
                case "foreign_switch": ExpectOwnershipDenial(() => Actor(PlayerRole.Hunter).ToggleSwitchRpc()); return;
                case "select": local.SelectSurvivorWeaponRpc((SurvivorWeapon)cmd.weapon); return;
                case "switch": local.ToggleSwitchRpc(); return;
                case "queue": local.RequestOilGunRpc(cmd.pitch); return;
                case "spam_freeze": for (int i = 0; i < 20; i++) local.RequestSurvivorRayRpc(false, 0); return;
                case "move": _move = new Vector2(cmd.x, cmd.z); _yaw = cmd.yaw; _drive = true; return;
                case "stop": _drive = false; local?.SetReviewPredictionInput(Vector2.zero, _yaw, false, false); return;
                case "capture": StartCoroutine(gameObject.AddComponent<UI.OnlineUpgradeCapture>().Save(Path.Combine(_directory, _peer + "-" + _sequence + ".png"))); return;
            }
            if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer) throw new InvalidOperationException("Host-only arsenal fixture.");
            // This command must work when no human still has the Survivor role.
            if (cmd.action == "restore_survivor")
            {
                FindObjectsByType<NetworkPlayerCharacter>().First(p => p.IsSpawned && p.Role.Value == PlayerRole.Spectator && !p.IsBot.Value && !p.IsRecoveryProxy.Value).Role.Value = PlayerRole.Survivor;
                return;
            }
            var hunter = Actor(PlayerRole.Hunter); var survivor = Actor(PlayerRole.Survivor);
            switch (cmd.action)
            {
                case "setup":
                    if (_wall) Destroy(_wall);
                    hunter.ResetForMatchServer(PlayerRole.Hunter, new Vector3(4, .05f, -10), 0);
                    survivor.ResetForMatchServer(PlayerRole.Survivor, new Vector3(4, .05f, -4), 180);
                    MatchStateNetwork.Instance.PhaseTimer.Value = 600;
                    foreach (var p in FindObjectsByType<NetworkPlayerCharacter>().Where(p => p.IsSpawned && p.IsBot.Value))
                    { var bot = p.GetComponent<SurvivorBotController>(); if (bot) bot.enabled = false; p.TeleportServer(new Vector3(12, .05f, 12), 0); }
                    break;
                case "wall":
                    if (_wall) Destroy(_wall); _wall = GameObject.CreatePrimitive(PrimitiveType.Cube); _wall.name = "Arsenal QA wall";
                    _wall.transform.position = new Vector3(4, 1.5f, -7); _wall.transform.localScale = new Vector3(5, 3, .3f); Physics.SyncTransforms(); break;
                case "clear_wall": if (_wall) Destroy(_wall); break;
                case "unlock":
                    var victim = MatchStateNetwork.Instance.SpawnBotSurvivorServer();
                    if (!victim) throw new InvalidOperationException("No capacity for unlock fixture.");
                    var brain = victim.GetComponent<SurvivorBotController>(); if (brain) brain.enabled = false;
                    victim.ApplyDamageServer(100, hunter.OwnerClientId); break;
                case "clear_freeze_cooldown": survivor.FreezeFireCooldown.Value = 0; break;
                case "clear_time_cooldown": survivor.TimeFireCooldown.Value = 0; break;
                case "clear_all_effects":
                    hunter.IsStunned.Value = false; hunter.StunRemaining.Value = hunter.FrozenRemaining.Value = hunter.TimeSlowRemaining.Value = 0; break;
                case "stun": hunter.ApplyStunServer(2); break;
                case "hidden": survivor.IsHidden.Value = cmd.enabled; break;
                case "spectator": survivor.Role.Value = PlayerRole.Spectator; break;
                case "far": survivor.TeleportServer(new Vector3(4, .05f, 7), 180); break;
                case "near": survivor.TeleportServer(new Vector3(4, .05f, -4), 180); break;
                case "recover_hunter": var saved = hunter.CaptureRecoveryState(); hunter.RestoreRecoveryStateServer(saved); break;
                case "recover_survivor": var savedSurvivor = survivor.CaptureRecoveryState(); survivor.RestoreRecoveryStateServer(savedSurvivor); break;
                case "end_match": MatchStateNetwork.Instance.EndMatchWithResultsServer(MatchWinReason.HunterEliminatedAll); break;
                default: throw new InvalidOperationException("Unknown arsenal command " + cmd.action);
            }
        }
    }
}
#endif
