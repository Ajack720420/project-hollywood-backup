#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.Tests
{
    // Locomotion plan phase 2: the drawn body's facing (BodyFacing) is worked out on every peer from replicated values, so a
    // remote client must draw each character facing the same way its host does. This editor hosts
    // NetworkTest and the mechanics validation build (MechanicsValidationBuild) joins through MechanicsReviewProbe, which reports how it
    // draws every character (bodyOff). Diddy (the host's own player, driven as a bot) walks sideways, aims, backs up and looks
    // round on the spot; the guest moves its own survivor through its client prediction. Both sides must agree.
    //   set MECHANICS_CLIENT_EXE to the built ProjectHollywood.exe (defaults to MechanicsValidationBuild.Folder)
    public sealed partial class ControllerMenuPlayTests
    {
        [UnityTest, Explicit, Timeout(1800000)]
        public IEnumerator FacingHostClientValidation()
        {
            string exe = Environment.GetEnvironmentVariable("MECHANICS_CLIENT_EXE");
            if (string.IsNullOrEmpty(exe)) exe = Path.GetFullPath(MechanicsValidationBuild.Folder + "/ProjectHollywood.exe");
            Assert.IsTrue(File.Exists(exe), "Build the client first: MechanicsValidationBuild.Build (" + exe + ")");
            string dir = Path.GetFullPath("Recordings/Locomotion_2026-11/netprobe-facing"); Directory.CreateDirectory(dir);
            var log = new List<string>(); const ushort port = 7957;
            var transport = NetworkManager.Singleton.GetComponent<Unity.Netcode.Transports.UTP.UnityTransport>();
            int shippedTimeout = transport.DisconnectTimeoutMS, shippedQueue = transport.MaxPacketQueueSize, shippedApproval = NetworkManager.Singleton.NetworkConfig.ClientConnectionBufferTimeout;
            try
            {
                // Host and guest share this PC: allow for long stalls on either side (as MechanicsHostClientValidation does).
                transport.DisconnectTimeoutMS = 180000; NetworkManager.Singleton.NetworkConfig.ClientConnectionBufferTimeout = 120;
                transport.MaxPacketQueueSize = 16384;
                // The small NetworkTest scene (Detroit: the editor host alone took ~13.6 GB of commit on 2026-11-20). Its scene
                // objects now store their Netcode ids (NetworkPrefabIds.StampNetworkTestScene), so a built client matches them:
                // no PrepareSceneIdsForEditor here, its renumbering is for single-process tests only.
                SessionController.Instance.preferredRole = PlayerRole.Hunter;
                var host = SessionController.Instance.StartLocalHostAsync("127.0.0.1", port, "NetworkTest");
                yield return Until(() => host.IsCompleted, "Host startup timed out");
                Assert.IsTrue(host.Result.success, host.Result.errorMessage);
                yield return Until(() => NetworkPlayerCharacter.LocalPlayer && MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned, "Lobby did not load");
                var match = MatchStateNetwork.Instance; var hunter = NetworkPlayerCharacter.LocalPlayer;

                File.WriteAllText(Path.Combine(dir, "host_netconfig.txt"), NetConfigReport.Describe(NetworkManager.Singleton));
                var guest = LaunchClient(exe, dir, port, "facing");
                int guestPid = guest.process.Id;
                _mechanicsClientCleanup = () => { File.WriteAllLines(Path.Combine(dir, "host_report.txt"), log); Stop(guestPid); };
                NetworkPlayerCharacter client = null;
                yield return Until(() => (client = Object.FindObjectsByType<NetworkPlayerCharacter>()
                    .FirstOrDefault(p => p.OwnerClientId != NetworkManager.ServerClientId && !p.IsBot.Value)) != null, "the guest joined", 420);
                yield return Until(() => guest.Snapshot != null && guest.Snapshot.connected && guest.Snapshot.localObject != 0, "the guest spawned its own player", 300);
                double Now() => NetworkManager.Singleton.ServerTime.Time;
                double joinedAt = Now();
                yield return Until(() => guest.Snapshot.serverTime > joinedAt + 3, "the guest is running", 300);
                bool GuestReady() { foreach (var p in match.Players) if (p.clientId == client.OwnerClientId && p.isReady) return true; return false; }
                for (int attempt = 0; attempt < 10 && !GuestReady(); attempt++) { yield return guest.Send("ready"); yield return WaitGameSeconds(1.5f); }
                Assert.IsTrue(GuestReady(), "the guest readied up");
                hunter.SetLobbyReadyRpc(true); yield return null;
                if (match.Phase.Value == MatchPhase.WaitingForPlayers) match.StartCountdownNowServer();
                yield return Until(() => match.Phase.Value != MatchPhase.WaitingForPlayers, "countdown started", 10);
                if (match.Phase.Value == MatchPhase.Countdown) match.RequestAdvanceRoundOrEndServerRpc();
                yield return Until(() => match.Phase.Value == MatchPhase.Playing, "match started");
                yield return Until(() => guest.Snapshot?.phase == "Playing", "the guest sees the match", 120);
                yield return Until(() => Math.Abs(guest.Snapshot.serverTime - Now()) < 1, "the guest keeps time with the host", 180);
                Assert.AreEqual(PlayerRole.Hunter, hunter.Role.Value); Assert.AreEqual(PlayerRole.Survivor, client.Role.Value);
                log.Add($"guest {client.OwnerClientId} joined as {client.Role.Value}; protocol {JoinTicket.Protocol}");

                // Diddy is driven like the locomotion gym drives its character: the host's own player as a bot, its look held.
                hunter.IsBot.Value = true; hunter.GetComponent<HunterBotController>().enabled = false;
                var spot = FindOpenSpot(hunter.transform.position, out float half);
                Assert.GreaterOrEqual(half, 4f, "an open floor");
                float HostOff(NetworkPlayerCharacter p) => p.GetComponent<SkeletalActionPresentation>().BodyYawOffset;
                string HostKey(NetworkPlayerCharacter p) => p.GetComponent<SkeletalActionPresentation>().Motion?.CurrentKey ?? "";
                var failures = new List<string>();

                // Drives Diddy for a while, then compares the two sides over the last second (the guest's view lags by its
                // interpolation, so only the settled stretch counts). Angles within 15 degrees, the same clip at the end.
                IEnumerator Diddy(string what, Vector2 move, float yaw, float seconds, float expect)
                {
                    // Start back from the middle of the open floor so the walk stays on it.
                    yield return Place(hunter, spot - new Vector3(move.x, 0f, move.y) * 2.2f, 0f);
                    float until = Time.time + seconds, sampleFrom = until - 1f;
                    var hostOffs = new List<float>(); var guestOffs = new List<float>();
                    while (Time.time < until)
                    {
                        hunter.SetBotInputServer(move, yaw, false);
                        if (Time.time >= sampleFrom)
                        {
                            hostOffs.Add(HostOff(hunter));
                            var seen = guest.Actor(hunter.NetworkObjectId);
                            if (seen != null) guestOffs.Add(seen.bodyOff);
                        }
                        yield return null;
                    }
                    var last = guest.Actor(hunter.NetworkObjectId);
                    float h = hostOffs.Count > 0 ? hostOffs.Average() : float.NaN, g = guestOffs.Count > 0 ? guestOffs.Average() : float.NaN;
                    string line = $"{what}: host off {h:0.0} ({HostKey(hunter)}), guest off {g:0.0} ({last?.motionKey}), expected {expect:0}";
                    log.Add(line); Debug.Log("FACING_NET " + line);
                    if (float.IsNaN(g) || Mathf.Abs(Mathf.DeltaAngle(h, g)) > 15f) failures.Add(line + " -- the sides disagree");
                    if (Mathf.Abs(Mathf.DeltaAngle(h, expect)) > 15f) failures.Add(line + " -- the host is off what the rules say");
                    hunter.SetBotInputServer(Vector2.zero, yaw, false);
                }

                yield return Diddy("Diddy walking right (travel stance)", new Vector2(1f, 0f), 0f, 2f, 90f);
                hunter.PresentationFlags.Value = NetworkPlayerCharacter.PresentAiming;
                yield return Diddy("Diddy aiming, walking right (strafe stance)", new Vector2(1f, 0f), 0f, 2f, 0f);
                hunter.PresentationFlags.Value = 0;
                yield return Diddy("Diddy backing up (past his 120 degree limit: strafe)", new Vector2(0f, -1f), 0f, 2f, 0f);
                // Standing, square first, then the look turns 50 degrees: the body holds where it was.
                yield return Diddy("Diddy standing", Vector2.zero, 0f, 1.5f, 0f);
                yield return Diddy("Diddy standing, look turned 50 degrees (the body holds)", Vector2.zero, 50f, 1.5f, -50f);

                // The guest's own survivor, moved through its client prediction: running right turns its body on both sides.
                // A lane 2.5 m beside Diddy, who stands on the spot (the first runs straight into him and stopped after 2.2 m).
                yield return Place(client, spot + Vector3.forward * 2.5f - Vector3.right * 3f, 0f); yield return WaitGameSeconds(2f);
                float clientYaw = client.transform.eulerAngles.y;
                Vector3 hostBefore = client.transform.position; var ownBefore = guest.Actor(client.NetworkObjectId);
                var guestHost = new List<float>(); var guestOwn = new List<float>();
                // A jog (60% of the stick; the stick's response curve makes 35% a 0.7 m/s creep, right on the moving threshold).
                // Each side is sampled only while it sees the survivor running, after the turn (0.5 s in): the guest's own view
                // runs ahead of the host's by the network delay, so a fixed time window caught one side stopping.
                yield return guest.Send("move", null, .6f, 0f, clientYaw, 3f);
                var clientMotion = client.GetComponent<SkeletalActionPresentation>().Motion;
                float end = Time.time + 4f; int hostRun = 0, guestRun = 0;
                while (Time.time < end)
                {
                    if (clientMotion != null && clientMotion.Moving && clientMotion.Speed > 1f) { if (++hostRun > 30) guestHost.Add(HostOff(client)); }
                    var own = guest.Actor(client.NetworkObjectId);
                    if (own != null && !own.motionKey.StartsWith("idle")) { if (++guestRun > 3) guestOwn.Add(own.bodyOff); }
                    yield return null;
                }
                {
                    var ownAfter = guest.Actor(client.NetworkObjectId);
                    string moved = $"host saw the survivor move {Vector3.Distance(hostBefore, client.transform.position):0.00} m; the guest reports " +
                        $"{(ownBefore != null && ownAfter != null ? Vector3.Distance(ownBefore.P, ownAfter.P) : -1f):0.00} m; guest error '{guest.Snapshot?.error}', " +
                        $"alive {client.IsAlive.Value}, hidden {client.IsHidden.Value}, stunned {client.IsStunned.Value}, hold {client.Hold.Value.kind}";
                    log.Add(moved); Debug.Log("FACING_NET " + moved);
                    float h = guestHost.Count > 0 ? guestHost.Average() : float.NaN, g = guestOwn.Count > 0 ? guestOwn.Average() : float.NaN;
                    string line = $"guest's survivor running right: host draws {h:0.0} ({HostKey(client)}), the guest draws its own {g:0.0} ({guest.Actor(client.NetworkObjectId)?.motionKey}), expected 90";
                    log.Add(line); Debug.Log("FACING_NET " + line);
                    if (float.IsNaN(g) || Mathf.Abs(Mathf.DeltaAngle(h, g)) > 15f) failures.Add(line + " -- the sides disagree");
                    if (Mathf.Abs(Mathf.DeltaAngle(h, 90f)) > 15f) failures.Add(line + " -- off what the rules say");
                }
                File.WriteAllLines(Path.Combine(dir, "host_report.txt"), log);
                Assert.IsEmpty(failures, string.Join("\n", failures));
            }
            finally
            {
                transport.DisconnectTimeoutMS = shippedTimeout; transport.MaxPacketQueueSize = shippedQueue;
                NetworkManager.Singleton.NetworkConfig.ClientConnectionBufferTimeout = shippedApproval;
            }
        }
    }
}
#endif
