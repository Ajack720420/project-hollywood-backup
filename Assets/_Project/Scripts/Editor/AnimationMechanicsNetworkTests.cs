#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Editor.Expansion;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.Tests
{
    // Real host/client validation of the animation mechanics: this editor hosts DetroitNeighborhood and a development build
    // (MechanicsValidationBuild) joins as a guest through the opt-in MechanicsReviewProbe. The host refuses fresh players
    // once a match is playing, so join-in-progress is the real recovery path: the guest's connection drops mid-match and
    // its session reconnects into the live state. The guest only sends ordinary owner requests; every check reads
    // replicated state on the far side. Host and dev-build guest together need ~9 GB; on the 14 GB dev PC the guest pages
    // and freezes for 15-50 s at a time, so every wait on the guest allows for that (rules are still checked exactly).
    //   set MECHANICS_CLIENT_EXE to the built ProjectHollywood.exe (defaults to MechanicsValidationBuild.Folder)
    public sealed partial class ControllerMenuPlayTests
    {
        [Serializable] class ProbeActor { public ulong id, owner; public string role, motionKey, layerKey, prompt, action, hold; public bool bot, alive, local; public int variant, holdId, stamina, soda, health; public uint sequence; public float elapsed, duration, x, y, z, yaw, seatFit, bodyOff; public int predictedDodges, corrections; public float predictionError; public Vector3 P => new Vector3(x, y, z); }
        [Serializable] class ProbeProp { public int index, flags; public ulong holder; public float x, y, z, yaw, shownX, shownY, shownZ; public Vector3 Shown => new Vector3(shownX, shownY, shownZ); }
        [Serializable] class ProbeNpc { public string name, key; public bool hyped; }
        [Serializable] class ProbeSnapshot { public int command; public string lastAction, error, scene, phase; public bool connected; public ulong localObject; public double serverTime; public ProbeActor[] actors; public ProbeProp[] props; public float[] shelfRestockIn; public ProbeNpc[] npcs; }
        [Serializable] class ProbeCommand { public int sequence; public string action, arg; public float x, z, yaw, seconds; }

        sealed class RemoteClient
        {
            public string name, dir; public System.Diagnostics.Process process; int _sequence; ProbeSnapshot _last;
            // The probe replaces its file ten times a second; a read that lands mid-replace keeps the last good snapshot.
            public ProbeSnapshot Snapshot
            {
                get
                {
                    try { string p = Path.Combine(dir, name + ".json"); var s = File.Exists(p) ? JsonUtility.FromJson<ProbeSnapshot>(File.ReadAllText(p)) : null; if (s != null) _last = s; }
                    catch (IOException) { }
                    catch (ArgumentException) { }
                    return _last;
                }
            }
            public ProbeActor Actor(ulong id) => Snapshot?.actors?.FirstOrDefault(a => a.id == id);
            public IEnumerator Send(string action, string arg = null, float x = 0, float z = 0, float yaw = 0, float seconds = 0)
            {
                int seq = ++_sequence;
                string json = JsonUtility.ToJson(new ProbeCommand { sequence = seq, action = action, arg = arg, x = x, z = z, yaw = yaw, seconds = seconds });
                // The probe may be reading the file at this moment: retry briefly on a sharing violation.
                for (int attempt = 0; ; attempt++)
                {
                    try { File.WriteAllText(Path.Combine(dir, name + "-command.json"), json); break; }
                    catch (IOException) when (attempt < 50) { System.Threading.Thread.Sleep(20); }
                }
                if (action == "quit") yield break;   // the guest closes at once; its departure is checked on the host
                yield return Until(() => Snapshot?.command >= seq, $"{name} acknowledged {action}", 120);
                Assert.IsTrue(string.IsNullOrEmpty(Snapshot.error), $"{name} {action}: {Snapshot.error}");
            }
        }

        static RemoteClient LaunchClient(string exe, string dir, ushort port, string name)
        {
            // A probe left over from an aborted run would still hold its log and keep reconnecting to this port.
            string pidFile = Path.Combine(dir, name + ".pid");
            if (File.Exists(pidFile) && int.TryParse(File.ReadAllText(pidFile), out int stale)) Stop(stale);
            foreach (var f in Directory.GetFiles(dir, name + "*")) File.Delete(f);
            var info = new System.Diagnostics.ProcessStartInfo(exe,
                $"-mechanicsProbe \"{dir}\" {port} -probeName {name} -mpBuildIdOverride \"{NetBuildIdentity.Current}\" -screen-width 640 -screen-height 360 -screen-fullscreen 0 -logFile \"{Path.Combine(dir, name + ".log")}\"")
            { UseShellExecute = false };
            var process = System.Diagnostics.Process.Start(info);
            File.WriteAllText(pidFile, process.Id.ToString());
            return new RemoteClient { name = name, dir = dir, process = process };
        }

        // Process.Kill does not reliably end the player from the editor's runtime; taskkill by id does.
        static void Stop(int pid)
        {
            try { using (var p = System.Diagnostics.Process.GetProcessById(pid)) if (!p.ProcessName.StartsWith("ProjectHollywood")) return; }
            catch (Exception) { return; }   // already gone
            string taskkill = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "taskkill.exe");
            using (var kill = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(taskkill, $"/F /T /PID {pid}") { UseShellExecute = false, CreateNoWindow = true }))
                kill.WaitForExit(15000);
        }

        // A coroutine test that fails is not disposed, so its finally never runs: the client and report are handled here too.
        static Action _mechanicsClientCleanup;
        [TearDown]
        public void StopMechanicsClient() { var cleanup = _mechanicsClientCleanup; _mechanicsClientCleanup = null; cleanup?.Invoke(); }

        [UnityTest, Explicit, Timeout(2400000)]
        public IEnumerator MechanicsHostClientValidation()
        {
            string exe = Environment.GetEnvironmentVariable("MECHANICS_CLIENT_EXE");
            if (string.IsNullOrEmpty(exe)) exe = Path.GetFullPath(MechanicsValidationBuild.Folder + "/ProjectHollywood.exe");
            Assert.IsTrue(File.Exists(exe), "Build the client first: MechanicsValidationBuild.Build (" + exe + ")");
            string dir = Path.GetFullPath(MechanicsReport + "/netprobe"); Directory.CreateDirectory(dir);
            var log = new List<string>(); const ushort port = 7955;
            RemoteClient guest = null;
            // Host and guest share this PC, and a cold DetroitNeighborhood load can stall either for longer than the shipped
            // 30 s transport timeout or the 10 s approval wait, and a slow guest frame overflows the 128-packet receive queue;
            // the probe raises its side to match. Restored afterwards.
            var transport = NetworkManager.Singleton.GetComponent<Unity.Netcode.Transports.UTP.UnityTransport>();
            int shippedTimeout = transport.DisconnectTimeoutMS, shippedQueue = transport.MaxPacketQueueSize, shippedApproval = NetworkManager.Singleton.NetworkConfig.ClientConnectionBufferTimeout;
            try
            {
                transport.DisconnectTimeoutMS = 180000; NetworkManager.Singleton.NetworkConfig.ClientConnectionBufferTimeout = 120;
                transport.MaxPacketQueueSize = 16384;
                SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
                SessionController.Instance.preferredRole = PlayerRole.Hunter;
                var host = SessionController.Instance.StartLocalHostAsync("127.0.0.1", port, "DetroitNeighborhood");
                yield return Until(() => host.IsCompleted, "Host startup timed out");
                Assert.IsTrue(host.Result.success, host.Result.errorMessage);
                yield return UntilNeighborhoodLoaded();
                var match = MatchStateNetwork.Instance; var hunter = NetworkPlayerCharacter.LocalPlayer;

                // The host readies only once the guest is in: alone and ready, the lobby fills with a bot and starts.
                guest = LaunchClient(exe, dir, port, "guest");
                int guestPid = guest.process.Id;
                _mechanicsClientCleanup = () => { File.WriteAllLines(Path.Combine(dir, "host_report.txt"), log); Stop(guestPid); };
                NetworkPlayerCharacter client = null;
                yield return Until(() => (client = Object.FindObjectsByType<NetworkPlayerCharacter>()
                    .FirstOrDefault(p => p.OwnerClientId != NetworkManager.ServerClientId && !p.IsBot.Value)) != null, "the guest joined", 420);
                // The probe readies as soon as its player spawns, which can land before the host has registered the lobby entry.
                yield return Until(() => guest.Snapshot != null && guest.Snapshot.connected && guest.Snapshot.localObject != 0, "the guest spawned its own player", 300);
                // Its first frames in the neighborhood can stall for many seconds; wait until its clock runs past ours.
                double joinedAt = MechanicsWorldDirector.Now;
                yield return Until(() => guest.Snapshot.serverTime > joinedAt + 3, "the guest is running in the neighborhood", 300);
                bool GuestReady() { foreach (var p in match.Players) if (p.clientId == client.OwnerClientId && p.isReady) return true; return false; }
                for (int attempt = 0; attempt < 10 && !GuestReady(); attempt++) { yield return guest.Send("ready"); yield return WaitGameSeconds(1.5f); }
                Assert.IsTrue(GuestReady(), "the guest readied up");
                var bot = match.SpawnBotSurvivorServer(); bot.GetComponent<SurvivorTactics>().enabled = false;
                var carrier = match.SpawnBotSurvivorServer(); carrier.GetComponent<SurvivorTactics>().enabled = false;
                hunter.SetLobbyReadyRpc(true); yield return null;
                if (match.Phase.Value == MatchPhase.WaitingForPlayers) match.StartCountdownNowServer();
                yield return Until(() => match.Phase.Value != MatchPhase.WaitingForPlayers, "countdown started", 10);
                if (match.Phase.Value == MatchPhase.Countdown) match.RequestAdvanceRoundOrEndServerRpc();
                yield return Until(() => match.Phase.Value == MatchPhase.Playing, "match started");
                yield return Until(() => guest.Snapshot?.phase == "Playing", "the guest sees the match", 120);
                Assert.AreEqual(PlayerRole.Survivor, client.Role.Value);
                log.Add($"guest {client.OwnerClientId} joined as {client.Role.Value}; host build id {NetBuildIdentity.Current}");
                var world = MechanicsWorldDirector.Instance;
                var store = GameObject.Find(ExpansionStore.RootName).transform;
                Vector3 open = OnFloor(store.TransformPoint(new Vector3(-9f, .05f, 7.2f)));

                // Remote observer: the host's emote reaches the guest with the right clip.
                // A shared PC stalls the dev-build guest for a while after the match starts; observe once it keeps time with the host.
                yield return Until(() => Math.Abs(guest.Snapshot.serverTime - MechanicsWorldDirector.Now) < 1, "the guest keeps time with the host", 180);
                Assert.IsTrue(hunter.PerformEmoteServer(EmoteId.Clap));
                yield return Until(() => guest.Actor(hunter.NetworkObjectId)?.motionKey == "emote_clap", "the guest sees the hunter applaud", 9);
                hunter.InterruptMechanicsServer(MechanicsInterrupt.Combat);
                log.Add("remote observer: guest saw the host's applause on the hunter rig");

                // Guest emote request, replicated back; request spam is limited on the host.
                yield return Place(client, open, store.eulerAngles.y); yield return WaitGameSeconds(1f);
                yield return guest.Send("emote", "Chicken");
                yield return Until(() => client.IsBodyAction(BodyActionKind.Emote) && client.BodyAction.Value.variant == (byte)EmoteId.Chicken, "host accepted the guest's emote", 60);
                yield return Until(() => guest.Actor(client.NetworkObjectId)?.motionKey == "emote_chicken", "the guest's own rig plays it", 60);
                uint before = client.BodyAction.Value.sequence;
                yield return guest.Send("spam_emote", "Cheer");
                yield return WaitGameSeconds(1f);
                Assert.LessOrEqual(client.BodyAction.Value.sequence - before, 1u, "ten requests in one frame start at most one emote");
                log.Add($"spam: {client.BodyAction.Value.sequence - before} of 10 emote requests accepted");

                // Guest dodge: stepped on the guest's own client at once (no round trip), then on the host from the same
                // commands; both end in the same place without the host correcting the guest.
                yield return Place(client, open, store.eulerAngles.y); yield return WaitGameSeconds(1.5f);
                Vector3 from = client.transform.position; var seen = new HashSet<string>();
                int correctionsBefore = guest.Actor(client.NetworkObjectId)?.corrections ?? 0;
                yield return guest.Send("dodge", "Forward");
                yield return Until(() => client.IsDodging, "host started the guest's roll", 15);
                byte hostVariant = client.BodyAction.Value.variant;
                while (client.IsDodging) { var a = guest.Actor(client.NetworkObjectId); if (a != null) seen.Add(a.motionKey); yield return null; }
                yield return WaitGameSeconds(.6f);
                float rolled = Vector3.Distance(from, client.transform.position);
                var me = guest.Actor(client.NetworkObjectId);
                Assert.Greater(rolled, 2f); Assert.IsTrue(seen.Contains("dodge_forward"), "the guest saw its roll: " + string.Join(",", seen));
                Assert.Less(Vector3.Distance(me.P, client.transform.position), .35f, "guest and host agree where the roll ended");
                Assert.Less(me.stamina, 100, "the guest sees the stamina it spent");
                Assert.GreaterOrEqual(me.predictedDodges, 1, "the guest's client started the roll itself, ahead of the host");
                Assert.AreEqual((byte)DodgeDirection.Forward | EvadeRules.PredictedVariant, hostVariant,
                    "the host stepped it as the guest's own dodge");
                log.Add($"guest roll {rolled:F2} m (stepped on the guest's client: {me.predictedDodges}); guest/host end positions " +
                        $"{Vector3.Distance(me.P, client.transform.position):F3} m apart; host corrections during it {me.corrections - correctionsBefore}");

                // Guest sits by pressing interact, sips once, stands up; the bot cannot take the reserved seat.
                var seats = Object.FindObjectsByType<SeatInteractable>().Where(s => !s.npcOnly).OrderBy(s => s.seatId).ToList();
                yield return Place(client, seats[0].ApproachPoint, seats[0].FacingYaw);
                yield return guest.Send("interact");
                yield return Until(() => client.IsSeated && client.Hold.Value.id == seats[0].seatId, "guest seated by interact", 60);
                yield return Place(bot, seats[0].ApproachPoint + Vector3.forward * .1f, 0);
                Assert.IsFalse(bot.TrySitServer(seats[0]), "the reserved seat refuses a second sitter");
                yield return Place(bot, open + store.right * 4, 0);
                yield return Until(() => guest.Actor(client.NetworkObjectId)?.motionKey == "seat_idle", "the guest sees itself seated", 60);
                client.SodaCount.Value = 1; client.Health.Value = 50;
                yield return guest.Send("drink"); yield return guest.Send("drink");
                yield return Until(() => client.SodaCount.Value == 0, "guest drank", 60);
                yield return WaitGameSeconds(2f);
                Assert.AreEqual(60, client.Health.Value, "one soda, one benefit, despite two requests");
                yield return guest.Send("interact");
                yield return Until(() => client.Hold.Value.kind == HoldKind.None, "guest stood up", 60);
                Assert.IsTrue(GameplayPhysics.CanOccupy(client.transform.position, 1.8f, .38f, client.transform));

                // Simultaneous claims on one seat: exactly one sitter wins.
                var contested = seats[1];
                yield return Place(client, contested.ApproachPoint, contested.FacingYaw);
                yield return Place(bot, contested.exitPoints.Length > 0 ? contested.exitPoints[0].position : contested.ApproachPoint, contested.FacingYaw);
                var send = guest.Send("interact");
                bool botWon = bot.TrySitServer(contested);
                yield return send;
                yield return WaitGameSeconds(.5f);
                int sitters = (client.IsSeated && client.Hold.Value.id == contested.seatId ? 1 : 0) + (bot.IsSeated && bot.Hold.Value.id == contested.seatId ? 1 : 0);
                Assert.AreEqual(1, sitters, "exactly one sitter");
                log.Add($"contested seat {contested.seatId}: {(botWon ? "bot" : "guest")} won");
                yield return Until(() => !client.BodyActionBusy && !bot.BodyActionBusy, "sit-downs settled", 5);
                if (client.IsSeated) { yield return guest.Send("interact"); } else bot.TryStandServer();
                yield return Until(() => !client.IsSeated && !bot.IsSeated, "both standing", 6);

                // Guest pushes the cart; the host owns its collision and both peers agree where it rests.
                var cart = world.carts.Single(); float cartYaw = cart.transform.eulerAngles.y;
                yield return Place(client, cart.StandPoint(cart.transform.position, cartYaw), cartYaw);
                yield return guest.Send("interact");
                yield return Until(() => client.IsPushingCart, "guest took the cart", 60);
                yield return Place(bot, cart.StandPoint(cart.transform.position, cartYaw) - cart.transform.forward, cartYaw);
                Assert.IsFalse(bot.TryGrabCartServer(cart), "one pusher at a time");
                yield return Place(bot, open + store.right * 4, 0);
                // Drive only once the guest itself sees the hold (and the movement epoch that came with it).
                yield return Until(() => guest.Actor(client.NetworkObjectId)?.hold == "Cart" && !client.BodyActionBusy, "the guest sees itself on the cart", 90);
                yield return WaitGameSeconds(.5f);
                Vector3 cartStart = cart.transform.position;
                yield return guest.Send("move", null, 0, 1, cartYaw, 3f);
                int overlaps = 0; float end = Time.realtimeSinceStartup + 8f;
                while (Time.realtimeSinceStartup < end && (Vector3.Distance(cartStart, cart.transform.position) < 1f || client.transform.hasChanged))
                {
                    client.transform.hasChanged = false;
                    if (!cart.PoseClear(cart.transform.position, cart.transform.eulerAngles.y, client.transform)) overlaps++;
                    yield return WaitGameSeconds(.1f);
                }
                Assert.Greater(Vector3.Distance(cartStart, cart.transform.position), .5f, "the guest pushed the cart");
                Assert.AreEqual(0, overlaps);
                yield return Until(() => Vector3.Distance(guest.Snapshot.props[cart.propIndex].Shown, cart.transform.position) < .4f, "the guest draws the cart where the host has it", 60);
                yield return guest.Send("interact");
                yield return Until(() => !client.IsPushingCart, "guest let go", 60);
                yield return WaitGameSeconds(.5f);
                var restOnGuest = guest.Snapshot.props[cart.propIndex];
                Assert.AreEqual(0ul, restOnGuest.holder); Assert.AreEqual(PropState.Placed, restOnGuest.flags);
                Assert.Less(Vector3.Distance(restOnGuest.Shown, cart.transform.position), .05f, "both peers agree where the cart rests");

                // A searched shelf (picked clean, restocking).
                var shelf = world.shelves.First(s => s.reward == PickupItemType.Medkit);
                bot.MedkitCount.Value = 0;
                yield return Place(bot, shelf.StandPoint, shelf.FacingYaw);
                shelf.InteractServer(bot);
                yield return Until(() => bot.MedkitCount.Value == 1, "bot finished searching", 6);

                // Live state for a mid-match rejoin: a seated bot, a carried carton, a looping emote, the parked cart, the used shelf.
                yield return Place(bot, seats[2].ApproachPoint, seats[2].FacingYaw);
                Assert.IsTrue(bot.TrySitServer(seats[2]));
                var carton = world.cartons[0];
                yield return Place(carrier, carton.transform.position - carton.transform.forward * .9f, carton.transform.eulerAngles.y);
                Assert.IsTrue(carrier.TryPickUpCartonServer(carton));
                yield return Place(carrier, open + store.right * 2, store.eulerAngles.y);
                yield return Until(() => !bot.BodyActionBusy, "bot seated", 5);

                yield return guest.Send("drop");
                yield return Until(() => guest.Snapshot != null && !guest.Snapshot.connected, "the guest's connection dropped", 60);
                log.Add("guest connection dropped mid-match");
                float giveUp = Time.realtimeSinceStartup + 300; bool resumed = false;
                ProbeSnapshot back = null;
                while (Time.realtimeSinceStartup < giveUp)
                {
                    if (!hunter.IsBodyAction(BodyActionKind.Emote)) hunter.PerformEmoteServer(EmoteId.Clap);
                    back = guest.Snapshot;
                    if (back != null && back.connected && back.localObject != 0 && back.phase == "Playing" && back.actors != null && back.actors.Length >= 4 &&
                        back.actors.Any(a => a.id == hunter.NetworkObjectId && a.motionKey == "emote_clap") && back.actors.Any(a => a.id == bot.NetworkObjectId && a.motionKey == "seat_idle")) break;
                    // The session retries on its own; nudge it once if it is still idle after the first back-off.
                    if (!resumed && Time.realtimeSinceStartup > giveUp - 210) { resumed = true; yield return guest.Send("resume"); }
                    yield return null;
                }
                Assert.IsTrue(back != null && back.connected && back.localObject != 0, "the guest reconnected into the match");
                client = Object.FindObjectsByType<NetworkPlayerCharacter>().FirstOrDefault(p => p.OwnerClientId != NetworkManager.ServerClientId && !p.IsBot.Value && !p.IsRecoveryProxy.Value);
                Assert.IsNotNull(client, "the guest has a character again");
                // Every check reads the one snapshot that showed the rejoined guest the live clap and seat.
                ProbeActor SeenBy(ulong id) => back.actors.FirstOrDefault(a => a.id == id);
                var seenBot = SeenBy(bot.NetworkObjectId); var seenHunter = SeenBy(hunter.NetworkObjectId); var seenCarrier = SeenBy(carrier.NetworkObjectId);
                Assert.AreEqual("Seat", seenBot.hold); Assert.AreEqual(seats[2].seatId, seenBot.holdId); Assert.AreEqual("seat_idle", seenBot.motionKey, "the rejoined guest sees the bot seated");
                Assert.AreEqual("Emote", seenHunter.action); Assert.AreEqual((int)EmoteId.Clap, seenHunter.variant); Assert.AreEqual("emote_clap", seenHunter.motionKey);
                Assert.AreEqual("Carton", seenCarrier.hold); Assert.AreEqual("store_carry", seenCarrier.layerKey, "carry pose on a remote carrier");
                var seenProps = back.props;
                Assert.AreEqual(carrier.NetworkObjectId, seenProps[carton.propIndex].holder);
                Assert.Less(Vector3.Distance(seenProps[carton.propIndex].Shown, seenCarrier.P + Vector3.up), 1.2f, "the held carton is drawn at the carrier");
                Assert.Less(Vector3.Distance(seenProps[cart.propIndex].Shown, cart.transform.position), .05f, "the parked cart");
                Assert.Greater(back.shelfRestockIn[shelf.spotIndex], 1f, "the searched shelf is still restocking");
                Assert.GreaterOrEqual(back.npcs.Count(n => !string.IsNullOrEmpty(n.key)), 3, "ambient staff animate on the rejoined guest");
                log.Add($"rejoin: bot {seenBot.hold}/{seenBot.motionKey}, hunter {seenHunter.motionKey}, carrier {seenCarrier.hold}/{seenCarrier.layerKey}, shelf restock {back.shelfRestockIn[shelf.spotIndex]:F0}s");

                // Disconnect while carrying: the guest's carton is freed where it was, for everyone left.
                hunter.InterruptMechanicsServer(MechanicsInterrupt.Combat);
                var own = world.cartons[1];
                yield return Place(client, own.transform.position - own.transform.forward * .9f, own.transform.eulerAngles.y);
                yield return guest.Send("interact");
                yield return Until(() => client.IsCarryingCarton, "guest picked up a carton", 60);
                yield return Until(() => guest.Actor(client.NetworkObjectId)?.layerKey == "store_carry", "carry pose on the guest", 60);
                yield return guest.Send("quit");
                yield return Until(() => client == null || !client.IsSpawned || client.IsRecoveryProxy.Value, "guest left", 120);
                yield return Until(() => world.PropAvailable(own.propIndex), "the carton was freed", 5);
                Assert.AreEqual(PropState.Placed, world.Prop(own.propIndex).flags);
                log.Add("disconnect while carrying: carton freed");
            }
            finally
            {
                transport.DisconnectTimeoutMS = shippedTimeout; transport.MaxPacketQueueSize = shippedQueue;
                if (NetworkManager.Singleton) NetworkManager.Singleton.NetworkConfig.ClientConnectionBufferTimeout = shippedApproval;
                File.WriteAllLines(Path.Combine(dir, "host_report.txt"), log);
                if (guest?.process != null) Stop(guest.process.Id);
            }
        }
    }
}
#endif
