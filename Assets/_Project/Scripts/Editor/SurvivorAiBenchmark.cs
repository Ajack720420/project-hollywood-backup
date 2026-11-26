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
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ProjectHollywood.Editor.Tests
{
    public sealed partial class ControllerMenuPlayTests
    {
        // A whole solo Detroit match against survivor bots, measured: how long the guests last, how they get hit (hidden,
        // fighting back, shouted at, in the open), and how far the receipts get. BENCH_HUNTER=ai plays the AI Diddy against
        // three bots (the player's own guest is taken out at the start); BENCH_HUNTER=pilot plays Diddy as a human would
        // (BenchHunterPilot) against four. BENCH_LABEL / BENCH_DIFFICULTY / BENCH_SCALE name the output, pick the solo tuning
        // and speed the clock.
        [UnityTest, Explicit, Timeout(3600000)]
        public IEnumerator SurvivorAiBenchmarkMatch()
        {
            string label = System.Environment.GetEnvironmentVariable("BENCH_LABEL") ?? "run";
            bool piloted = System.Environment.GetEnvironmentVariable("BENCH_HUNTER") == "pilot";
            yield return BenchMatch(label, piloted);
        }

        // Many matches in ONE editor session (the editor start-up dominates a short match): BENCH_AI and BENCH_PILOT say how
        // many of each, BENCH_LABEL prefixes the output names (bench_<label>a1.txt, <label>p1...), BENCH_SCALE speeds the clock.
        private static IEnumerable<NUnit.Framework.TestCaseData> BalanceCases()
        {
            int ai = int.TryParse(System.Environment.GetEnvironmentVariable("BENCH_AI"), out var a) ? a : 4;
            int pilot = int.TryParse(System.Environment.GetEnvironmentVariable("BENCH_PILOT"), out var p) ? p : 3;
            for (int i = 0; i < ai; i++) yield return new NUnit.Framework.TestCaseData(false, i).Returns(null);
            for (int i = 0; i < pilot; i++) yield return new NUnit.Framework.TestCaseData(true, i).Returns(null);
        }

        [UnityTest, Explicit, Timeout(3600000), NUnit.Framework.TestCaseSource(nameof(BalanceCases))]
        public IEnumerator SurvivorAiBalanceRun(bool piloted, int index)
        {
            string tag = System.Environment.GetEnvironmentVariable("BENCH_LABEL") ?? "b";
            yield return BenchMatch($"{tag}{(piloted ? "p" : "a")}{index + 1}", piloted);
        }

        private static ushort _benchPort = 18811;

        private IEnumerator BenchMatch(string label, bool piloted)
        {
            var difficulty = System.Enum.TryParse<SoloDifficulty>(System.Environment.GetEnvironmentVariable("BENCH_DIFFICULTY"), out var d) ? d : SoloDifficulty.Normal;
            float scale = float.TryParse(System.Environment.GetEnvironmentVariable("BENCH_SCALE"), out var s) ? s : 8f;
            float realStarted = Time.realtimeSinceStartup, oldMaxDelta = Time.maximumDeltaTime;
            HunterBotController.BloodTrailsAllowed = System.Environment.GetEnvironmentVariable("BENCH_NOBLOOD") != "1";
            HunterBotController.ProwlAllowed = System.Environment.GetEnvironmentVariable("BENCH_NOPROWL") != "1";
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            // BENCH_MAP picks the level (DetroitNeighborhood by default, AfterParty for the second map).
            string map = System.Environment.GetEnvironmentVariable("BENCH_MAP") ?? "DetroitNeighborhood";
            var start = SessionController.Instance.StartSoloAsync(map, piloted ? SoloRole.Hunter : SoloRole.Survivor, difficulty, 4, _benchPort++);
            yield return Until(() => start.IsCompleted, "Solo host did not start");
            Assert.IsTrue(start.Result.success, start.Result.errorMessage);
            yield return Until(() => NetworkPlayerCharacter.LocalPlayer && MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned, "the map did not load", 900);
            var match = MatchStateNetwork.Instance;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Solo match did not start on its own", 300);
            int trapsSprung = 0; System.Action<Vector3, string> countSprung = (_, __) => trapsSprung++;
            MatchStateNetwork.OilTrapSprung += countSprung;
            // The raid: when it starts, how far everyone is from the gate it picked, Diddy's tip-off, the Feds' shoves.
            var raidStage = RaidStage.None; float raidAt = -1f, openAt = -1f, tipAt = -1f, diddyAtTip = -1f; int cordonShoves = 0, guestsAtOpen = -1;
            var escapeAfterOpen = new List<string>();
            // The answers to camping: a second team's gate and the Feds' smoke.
            var secondStage = RaidStage.None; float secondAt = -1f; int smokes = 0, loggedSmokes = 0, viaSecond = 0;
            var partyNow = PartyEvent.None; var partyEvents = new List<string>();
            System.Action<Vector3> countSmoke = _ => smokes++;
            MatchStateNetwork.FedsSmokeThrown += countSmoke;
            System.Action<AnnouncementKind, string> countShoves = (_, text) => { if (text.Contains("SHOVED DIDDY")) cordonShoves++; };
            MatchStateNetwork.Announced += countShoves;
            float FlatTo(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;
            var me = NetworkPlayerCharacter.LocalPlayer;
            var hunter = Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None).Single(c => c.IsSpawned && c.Role.Value == PlayerRole.Hunter);
            var brain = hunter.GetComponent<HunterBotController>();
            BenchHunterPilot pilot = null;
            if (piloted)
            {
                Assert.AreEqual(me, hunter, "the player is Diddy");
                hunter.SelectHunterEquipmentServer(HunterEquipment.Axe);
                pilot = new BenchHunterPilot { Me = hunter };
            }
            // BENCH_HUMAN=idle keeps the player's own guest in the match, parked where it started: a person keeping to one
            // corner of the map (the 2026-11-22 Cristal Lake playtest), to measure how soon AI Diddy comes round (ProwlRules).
            bool parkedHuman = !piloted && System.Environment.GetEnvironmentVariable("BENCH_HUMAN") == "idle";
            if (!piloted)
            {
                Assert.IsTrue(hunter.IsBot.Value, "the AI plays Diddy");
                if (!parkedHuman)
                {
                    me.ApplyDamageServer(1000, hunter.OwnerClientId);
                    yield return Until(() => !me.IsAlive.Value, "the player's own guest did not leave the match");
                }
            }
            var guests = Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None)
                .Where(c => c.IsSpawned && c.IsBot.Value && c.Role.Value == PlayerRole.Survivor).ToList();
            Assert.GreaterOrEqual(guests.Count, 2, "survivor bots: " + string.Join(", ", Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None).Select(c => $"{c.PlayerNameNet.Value} {c.Role.Value} bot={c.IsBot.Value} alive={c.IsAlive.Value}")));
            Vector3 hunterLast = hunter.transform.position; float hunterTravel = 0;
            // Bots steer once per frame, so keep a frame under ~0.1 s of game time: a faster clock then just slows down if the
            // machine can't keep up, rather than skewing how far a bot moves per decision.
            Time.maximumDeltaTime = .1f; Time.timeScale = scale;
            // Nobody watches a benchmark: no slow motion (the bench sets the speed, and the match
            // clock must keep to game time), and nothing rendered unless BENCH_RENDER=1 (each frame is then just the
            // simulation, so the speed-up actually holds).
            SoloMatch.TimeEffectsAllowed = false;
            var switchedOff = new List<Camera>();
            if (System.Environment.GetEnvironmentVariable("BENCH_RENDER") != "1")
                foreach (var cam in Camera.allCameras) if (cam.enabled) { cam.enabled = false; switchedOff.Add(cam); }
            // Netcode's clock runs on real time; at 8x the axe's contact moment came after the swing had ended, so every
            // AI swing missed. Keep it on game time.
            var clock = new ShowcaseClock(); Unity.Netcode.NetworkUpdateLoop.RegisterNetworkUpdate(clock, Unity.Netcode.NetworkUpdateStage.Initialization);
            float benchStartedAt = Time.realtimeSinceStartup;
            pilot?.Listen(true);

            // BENCH_START=street drops Diddy in the middle of the block, to measure the chase rather than the walk from the mansion.
            if (System.Environment.GetEnvironmentVariable("BENCH_START") == "street")
            {
                UnityEngine.AI.NavMesh.SamplePosition(new Vector3(0, .1f, 0), out var street, 6f, UnityEngine.AI.NavMesh.AllAreas);
                hunter.TeleportServer(street.position + Vector3.up * .05f, 0);
                yield return null;
            }
            var log = new List<string>();
            log.Add($"start: Diddy {hunter.transform.position:F0}; tip lines {match.TipLine(0):F0} {match.TipLine(1):F0}; required {match.ReceiptsRequired.Value}");
            foreach (var r in match.Receipts) log.Add($"  receipt {r.state} at {r.position:F0}");
            foreach (var g in guests) log.Add($"  guest {g.PlayerNameNet.Value} at {g.transform.position:F0}");
            float began = Time.time;
            // What a spectator would laugh at (BotBehaviourAudit): DUMB lines in the log, counted in the summary.
            var audit = new BotBehaviourAudit(match, hunter, guests, () => $"{Time.time - began,6:F1}s", log, parkedHuman ? new[] { me } : null);
            int leaked = match.ReceiptsLeaked.Value;
            float traceAt = 0;
            string T() => $"{Time.time - began,6:F1}s";
            var health = guests.ToDictionary(g => g, g => g.Health.Value);
            var alive = guests.ToDictionary(g => g, g => true);
            var near = guests.ToDictionary(g => g, g => 0f);
            var lastHidden = guests.ToDictionary(g => g, g => -100f);
            int hits = 0, hitsHidden = 0, hitsFighting = 0, hitsShook = 0, hitsOpen = 0, shouts = 0, hides = 0, pulledOut = 0, chases = 0, escapes = 0;
            float aliveSeconds = 0, seenSeconds = 0, oilSlowed = 0;
            var wasHidden = guests.ToDictionary(g => g, g => false);
            bool lastChasing = false; float chaseStart = -1; float lastShout = hunter.ShoutCooldown.Value;
            // Game-flow measures: where the guests spend their time, where receipts turn up, found ray guns, moved phones.
            var placeSeconds = new Dictionary<string, float>();
            var receiptPlaces = new Dictionary<string, int>();
            var receiptSeen = new HashSet<int>();
            int rayFinds = 0, freezes = 0, slows = 0, phoneMoves = 0; bool lastCall = false;
            var charges = guests.ToDictionary(g => g, g => g.FreezeCharges.Value + g.TimeCharges.Value);
            bool wasFrozen = false, wasSlowed = false, wasSwinging = false; int swings = 0;
            int bottlesLogged = 0, rushesLogged = 0, spraysLogged = 0, switchesLogged = 0;
            Vector3 phoneA = match.TipLine(0), phoneB = match.TipLine(1);
            // Pacing (EvidencePacingRules, ProwlRules): how far each new piece turns up from the evidence waiting, the guests
            // and the Starlinks; how far apart the Starlinks are; when Diddy first comes within 20 m of each guest, their
            // longest stretch with him over 30 m away, and how much of their time he is within 30 m.
            var pieceGaps = new List<float>(); var pieceGuestGaps = new List<float>(); var pieceStarGaps = new List<float>();
            var starGaps = new List<float> { FlatTo(phoneA, phoneB) };
            var firstContact = guests.ToDictionary(g => g, g => -1f);
            var calmNow = guests.ToDictionary(g => g, g => 0f); var calmMax = guests.ToDictionary(g => g, g => 0f);
            float aroundSeconds = 0f;
            // The parked player (BENCH_HUMAN=idle): first time Diddy is within 20 m, how often he comes within 30 m, their
            // longest stretch without him, until they are down or the match ends.
            int prowlsLogged = 0;
            float humanFirst = -1f, humanCalm = 0f, humanCalmMax = 0f, humanSeconds = 0f, humanAround = 0f, humanDownAt = -1f; int humanVisits = 0; bool humanWasNear = false;
            string Place(Vector3 p) => p.y < -3f ? "CLUB" : ShowcasePlaces.Name(p);
            NetworkPlayerCharacter chaseTarget = null;
            // The 360 Deal: every change of a guest's stage.
            var stage = guests.ToDictionary(g => g, g => DealStage.None);
            int downs = 0, pickups = 0, tablings = 0, freed = 0, helpedOrCameTo = 0, carryEscapes = 0, finished = 0, turned = 0, knockdowns = 0, locks = 0;
            var knocked = new HashSet<NetworkPlayerCharacter>(); var lockedIn = new HashSet<NetworkPlayerCharacter>();
            float step = .1f, next = Time.time;
            while (match.Phase.Value == MatchPhase.Playing && Time.time - began < 1800f)
            {
                yield return null;
                pilot?.Step();
                audit.Frame(Time.deltaTime);
                if (Mathf.Abs(Time.timeScale - scale) > .01f && Time.timeScale > 0) Time.timeScale = scale;   // hold the editor benchmark's explicitly requested speed
                if (Time.time < next) continue;
                float dt = Time.time - next + step; next = Time.time + step;
                audit.Step(dt);
                if (hunter.ShoutCooldown.Value > lastShout + 1f) { shouts++; log.Add($"{T()} SHOUT"); }
                lastShout = hunter.ShoutCooldown.Value;
                if (!piloted && Time.time >= traceAt)
                {
                    traceAt = Time.time + 4f;
                    string F(object o, string n) => o.GetType().GetField(n, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.GetValue(o)?.ToString();
                    var receiptStates = new System.Text.StringBuilder();
                    for (int r = 0; r < match.Receipts.Count; r++) receiptStates.Append(match.Receipts[r].state.ToString()[0]);
                    log.Add($"{T()} DIDDY {brain.State} at {hunter.transform.position:F0} sprinting {hunter.IsSprinting.Value} watch {F(brain, "_watchTip")} post {F(brain, "_watchPost")} next {F(brain, "_nextWatchAt")} patrol {F(brain, "_patrolIndex")} lead {F(brain, "_followingLead")} receipts {receiptStates} | guests " +
                        string.Join(" ", guests.Where(g => g.IsAlive.Value).Select(g => { var t = g.GetComponent<SurvivorTactics>(); return $"{g.transform.position:F0}{(g.IsHidden.Value ? "H" : "")} {t.Threat}/{t.Plan} up {match.IsUploading(g)} ph{g.Photos.Value}"; })));
                }
                if (match.ReceiptsLeaked.Value != leaked) { leaked = match.ReceiptsLeaked.Value; log.Add($"{T()} LEAKED total {leaked}"); }
                if (match.Raid.Value != raidStage)
                {
                    raidStage = match.Raid.Value; Vector3 gate = match.RaidGate.Value;
                    var standing = guests.Where(g => g.IsAlive.Value && !g.HasEscaped.Value && !g.IsTraitor.Value).ToList();
                    if (raidAt < 0f) raidAt = Time.time - began;
                    if (raidStage == RaidStage.GateOpen) { openAt = Time.time - began; guestsAtOpen = standing.Count; }
                    log.Add($"{T()} RAID {raidStage} gate {gate:F0} diddy {FlatTo(hunter.transform.position, gate):F0} m guests " +
                        string.Join(" ", standing.Select(g => $"{FlatTo(g.transform.position, gate):F0}")) + " m");
                }
                if (match.RaidB.Value != secondStage)
                {
                    secondStage = match.RaidB.Value;
                    if (secondAt < 0f && secondStage != RaidStage.None) secondAt = Time.time - began;
                    log.Add($"{T()} SECOND TEAM {secondStage} gate {match.RaidGateB.Value:F0} diddy {FlatTo(hunter.transform.position, match.RaidGateB.Value):F0} m");
                }
                if (smokes != loggedSmokes) { loggedSmokes = smokes; log.Add($"{T()} FEDS SMOKE #{smokes} on Diddy at {hunter.transform.position:F0}"); }
                // Party events and the room they were drawn in (PartyEventRules pacing).
                if (match.PartyEventNow.Value != partyNow)
                {
                    partyNow = match.PartyEventNow.Value;
                    if (partyNow != PartyEvent.None) { partyEvents.Add($"{T().Trim()}:{partyNow}"); log.Add($"{T()} PARTY EVENT {partyNow} (quiet for {match.QuietForServer:F0} s)"); }
                }
                if (tipAt < 0f && match.Raid.Value != RaidStage.None && match.DiddyKnowsGate)
                {
                    tipAt = Time.time - began; diddyAtTip = FlatTo(hunter.transform.position, match.RaidGate.Value);
                    log.Add($"{T()} DIDDY TIPPED OFF {diddyAtTip:F0} m from the gate");
                }
                for (int r = 0; r < match.Receipts.Count; r++)
                    if (match.Receipts[r].state == ReceiptState.Available && receiptSeen.Add(r))
                    {
                        string where = Place(match.Receipts[r].position);
                        receiptPlaces[where] = receiptPlaces.TryGetValue(where, out int n) ? n + 1 : 1;
                        Vector3 piece = match.Receipts[r].position;
                        float toWaiting = float.MaxValue, toGuest = float.MaxValue;
                        for (int o = 0; o < match.Receipts.Count; o++)
                            if (o != r && match.Receipts[o].state == ReceiptState.Available) toWaiting = Mathf.Min(toWaiting, FlatTo(piece, match.Receipts[o].position));
                        foreach (var g in guests) if (g.IsAlive.Value && !g.HasEscaped.Value) toGuest = Mathf.Min(toGuest, FlatTo(piece, g.transform.position));
                        float toStar = Mathf.Min(FlatTo(piece, match.TipLine(0)), FlatTo(piece, match.TipLine(1)));
                        if (toWaiting < float.MaxValue) pieceGaps.Add(toWaiting);
                        if (Time.time - began > 1f && toGuest < float.MaxValue) pieceGuestGaps.Add(toGuest);
                        pieceStarGaps.Add(toStar);
                        log.Add($"{T()} RECEIPT OUT at {piece:F0} ({where}) nearestWaiting {(toWaiting < float.MaxValue ? toWaiting.ToString("F0") : "-")} m nearestGuest {toGuest:F0} m nearestStarlink {toStar:F0} m");
                    }
                if (Vector3.Distance(match.TipLine(0), phoneA) > 2f || Vector3.Distance(match.TipLine(1), phoneB) > 2f)
                { phoneMoves++; phoneA = match.TipLine(0); phoneB = match.TipLine(1); starGaps.Add(FlatTo(phoneA, phoneB)); log.Add($"{T()} PHONES now {match.TipLineLabel(0)} / {match.TipLineLabel(1)} ({FlatTo(phoneA, phoneB):F0} m apart)"); }
                // Every swing: how close the nearest guest was and what they were doing.
                bool swinging = hunter.ActionBusy && hunter.ActionState.Value.kind == CharacterAction.Axe;
                if (swinging && !wasSwinging)
                {
                    swings++;
                    var nearestGuest = guests.Where(g => g.IsAlive.Value && !g.IsHidden.Value).OrderBy(g => Vector3.Distance(g.transform.position, hunter.transform.position)).FirstOrDefault();
                    if (nearestGuest)
                    {
                        Vector3 gap = nearestGuest.transform.position - hunter.transform.position; gap.y = 0;
                        log.Add($"{T()} SWING at {nearestGuest.PlayerNameNet.Value} {gap.magnitude:F1} m facing {Vector3.Dot(hunter.transform.forward, gap.normalized):F2} guest dodging {nearestGuest.IsDodging} stunned {hunter.IsStunned.Value} guestPlan {nearestGuest.GetComponent<SurvivorTactics>()?.Plan}");
                    }
                }
                wasSwinging = swinging;
                // The rest of his kit (BotKitRules): each bottle, rush, spray and switch burst, with whoever is nearest.
                if (brain != null && (brain.BottlesThrown != bottlesLogged || brain.Rushes != rushesLogged || brain.Sprays != spraysLogged || brain.SwitchBursts != switchesLogged))
                {
                    string what = brain.BottlesThrown != bottlesLogged ? "BOTTLE" : brain.Rushes != rushesLogged ? "RUSH" : brain.Sprays != spraysLogged ? "SPRAY" : "SWITCH";
                    bottlesLogged = brain.BottlesThrown; rushesLogged = brain.Rushes; spraysLogged = brain.Sprays; switchesLogged = brain.SwitchBursts;
                    var nearestGuest = guests.Where(g => g.IsAlive.Value && !g.IsHidden.Value).OrderBy(g => Vector3.Distance(g.transform.position, hunter.transform.position)).FirstOrDefault();
                    log.Add($"{T()} {what} at {(nearestGuest ? nearestGuest.PlayerNameNet.Value.ToString() : "nobody")} {(nearestGuest ? FlatTo(nearestGuest.transform.position, hunter.transform.position) : 0f):F1} m");
                }
                bool frozen = hunter.FrozenRemaining.Value > 0f, slowed = hunter.TimeSlowRemaining.Value > 0f;
                if (frozen && !wasFrozen) { freezes++; log.Add($"{T()} DIDDY FROZEN"); }
                if (slowed && !wasSlowed) { slows++; log.Add($"{T()} DIDDY TIME-SLOWED"); }
                wasFrozen = frozen; wasSlowed = slowed;
                if (!lastCall && match.Raid.Value == RaidStage.GateOpen && match.GuestsGotOut) { lastCall = true; log.Add($"{T()} LAST CALL"); }
                hunterTravel += Vector3.Distance(hunter.transform.position, hunterLast); hunterLast = hunter.transform.position;
                if (brain != null && brain.Prowls != prowlsLogged)
                {
                    prowlsLogged = brain.Prowls;
                    log.Add($"{T()} PROWL #{prowlsLogged} (Diddy at {hunter.transform.position:F0}{(parkedHuman ? $", {FlatTo(hunter.transform.position, me.transform.position):F0} m from the parked player" : "")})");
                }
                if (parkedHuman && humanDownAt < 0f)
                {
                    if (!me.IsAlive.Value || me.IsDealt) { humanDownAt = Time.time - began; log.Add($"{T()} PARKED PLAYER DOWN/OUT"); }
                    else
                    {
                        float toMe = FlatTo(me.transform.position, hunter.transform.position);
                        humanSeconds += dt;
                        if (toMe < 20f && humanFirst < 0f) { humanFirst = Time.time - began; log.Add($"{T()} PARKED PLAYER FIRST CONTACT"); }
                        bool nearMe = toMe < 30f;
                        if (nearMe) { humanAround += dt; humanCalm = 0f; if (!humanWasNear) { humanVisits++; log.Add($"{T()} DIDDY NEAR PARKED PLAYER ({toMe:F0} m)"); } }
                        else { humanCalm += dt; humanCalmMax = Mathf.Max(humanCalmMax, humanCalm); }
                        humanWasNear = nearMe;
                    }
                }
                foreach (var g in guests)
                {
                    if (!alive[g]) continue;
                    float distance = Vector3.Distance(g.transform.position, hunter.transform.position);
                    if (!g.IsAlive.Value)
                    {
                        alive[g] = false;
                        if (!g.HasEscaped.Value && stage[g] != DealStage.None) finished++;
                        log.Add($"{T()} {(g.HasEscaped.Value ? "ESCAPED" : stage[g] != DealStage.None ? "FINISHED" : "ELIMINATED")} {g.PlayerNameNet.Value}");
                        if (g.HasEscaped.Value) escapeAfterOpen.Add(openAt >= 0f ? $"{Time.time - began - openAt:F0}" : "?");
                        if (g.HasEscaped.Value && match.BreachCount > 1 && FlatTo(g.transform.position, match.RaidGateB.Value) < FlatTo(g.transform.position, match.RaidGate.Value)) viaSecond++;
                        continue;
                    }
                    // Tripped or slipped (the traitor's dirty work, or Diddy's baby oil), and locked into a closet.
                    bool flat = g.IsKnockedDown;
                    if (flat && !knocked.Contains(g)) { knockdowns++; log.Add($"{T()} KNOCKED DOWN {g.PlayerNameNet.Value} at {Place(g.transform.position)}"); }
                    if (flat) knocked.Add(g); else knocked.Remove(g);
                    if (g.LockedIn && !lockedIn.Contains(g)) { locks++; log.Add($"{T()} LOCKED IN {g.PlayerNameNet.Value}"); }
                    if (g.LockedIn) lockedIn.Add(g); else lockedIn.Remove(g);
                    var stageWas = stage[g]; var stageNow = g.DealStage;
                    if (stageNow != stageWas)
                    {
                        if (stageNow == DealStage.Downed && stageWas == DealStage.None) downs++;
                        else if (stageNow == DealStage.Carried) pickups++;
                        else if (stageNow == DealStage.Tabled) tablings++;
                        else if (stageNow == DealStage.None && stageWas == DealStage.Tabled && g.IsTraitor.Value) { turned++; log.Add($"{T()} TRAITOR {g.PlayerNameNet.Value} signed and works for Diddy"); }
                        else if (stageNow == DealStage.None && stageWas == DealStage.Tabled) freed++;
                        else if (stageNow == DealStage.None && stageWas == DealStage.Downed) helpedOrCameTo++;
                        else if (stageNow == DealStage.None && stageWas == DealStage.Carried) carryEscapes++;
                        string at = stageNow == DealStage.Tabled ? $" at {match.TableLabel(g.DealTable)}" : $" at {Place(g.transform.position)}";
                        log.Add($"{T()} DEAL {g.PlayerNameNet.Value} {stageWas}->{stageNow}{at} strikes {g.Deal.Value.strikes} hunter {distance:F1} m");
                        stage[g] = stageNow;
                    }
                    aliveSeconds += dt;
                    if (g.IsOilSlowed.Value) oilSlowed += dt;
                    string place = Place(g.transform.position);
                    placeSeconds[place] = (placeSeconds.TryGetValue(place, out float sofar) ? sofar : 0f) + dt;
                    int now = g.FreezeCharges.Value + g.TimeCharges.Value;
                    if (now > charges[g]) { rayFinds++; log.Add($"{T()} RAY FOUND {g.PlayerNameNet.Value} at {Place(g.transform.position)}"); }
                    charges[g] = now;
                    if (distance < 9f && !g.IsHidden.Value) near[g] += dt;
                    if (distance < 20f && !g.IsHidden.Value && firstContact[g] < 0f) { firstContact[g] = Time.time - began; log.Add($"{T()} FIRST CONTACT {g.PlayerNameNet.Value} (Diddy within 20 m)"); }
                    if (distance < 30f) { aroundSeconds += dt; calmNow[g] = 0f; }
                    else { calmNow[g] += dt; calmMax[g] = Mathf.Max(calmMax[g], calmNow[g]); }
                    if (g.IsHidden.Value && !wasHidden[g]) { hides++; lastHidden[g] = Time.time; log.Add($"{T()} HIDE {g.PlayerNameNet.Value} hunter {distance:F1} m"); }
                    if (!g.IsHidden.Value && wasHidden[g] && distance < 3f) { pulledOut++; log.Add($"{T()} PULLED OUT/LEFT NEAR HUNTER {g.PlayerNameNet.Value}"); }
                    wasHidden[g] = g.IsHidden.Value;
                    if (g.Health.Value < health[g])
                    {
                        hits++;
                        string how;
                        if (Time.time - lastHidden[g] < 2f || g.IsHidden.Value) { hitsHidden++; how = "found hiding"; }
                        else if (g.ShookRemaining.Value > 0f) { hitsShook++; how = "shook by shout"; }
                        else if (Vector3.Dot(g.transform.forward, (hunter.transform.position - g.transform.position).normalized) > .7f) { hitsFighting++; how = "facing him (fighting/cornered)"; }
                        else { hitsOpen++; how = "running"; }
                        log.Add($"{T()} HIT {g.PlayerNameNet.Value} {health[g]}->{g.Health.Value} {how} carrying {g.CarriedReceipt.Value >= 0}");
                    }
                    health[g] = g.Health.Value;
                }
                bool chasing = piloted ? pilot.Chasing : brain.State == HunterBrainState.Chase || brain.State == HunterBrainState.Attack;
                if (chasing) seenSeconds += dt;
                bool wasChasing = lastChasing;
                if (chasing && !wasChasing) { chases++; chaseStart = Time.time; }
                if (!chasing && wasChasing && Time.time - chaseStart > .5f) escapes++;
                lastChasing = chasing;
            }
            Time.timeScale = 1f; Time.maximumDeltaTime = oldMaxDelta;
            SoloMatch.TimeEffectsAllowed = true;
            foreach (var cam in switchedOff) if (cam) cam.enabled = true;
            Unity.Netcode.NetworkUpdateLoop.UnregisterNetworkUpdate(clock, Unity.Netcode.NetworkUpdateStage.Initialization);
            pilot?.Listen(false);
            MatchStateNetwork.OilTrapSprung -= countSprung;
            MatchStateNetwork.Announced -= countShoves;
            MatchStateNetwork.FedsSmokeThrown -= countSmoke;
            float total = Time.time - began;
            var summary = new List<string>
            {
                $"label={label} map={map} hunter={(piloted ? "pilot" : "ai")} difficulty={difficulty} scale={scale} guests={guests.Count} effectiveSpeed={(Time.time - began) / Mathf.Max(.01f, Time.realtimeSinceStartup - benchStartedAt):F1}x",
                $"result={(match.Phase.Value == MatchPhase.Playing ? "still playing (time cap)" : match.Phase.Value.ToString())} round={match.CurrentRound.Value} seconds={total:F0}",
                $"winner={(match.Phase.Value == MatchPhase.Playing ? "undecided" : match.WinReason.Value == MatchWinReason.HunterEliminatedAll || match.WinReason.Value == MatchWinReason.PartyNeverEnds ? "DIDDY" : "GUESTS")} reason={match.WinReason.Value}",
                $"eliminated={guests.Count(g => !g.IsAlive.Value && !g.HasEscaped.Value)}/{guests.Count} escaped={match.EscapedCount.Value} receiptsLeaked={match.ReceiptsLeaked.Value} raid={match.Raid.Value}",
                $"survivorSecondsAlive={aliveSeconds:F0} hunterChaseSeconds={seenSeconds:F0} chases={chases} chasesLost={escapes}",
                $"hits={hits} hidden={hitsHidden} shook={hitsShook} facing={hitsFighting} running={hitsOpen} shouts={shouts}",
                $"hunterTravel={hunterTravel:F0}m hides={hides} leftOrPulledNearHunter={pulledOut} secondsWithin9mUnhidden={near.Values.Sum():F0}",
                $"rayFinds={rayFinds} diddyFrozen={freezes} diddySlowed={slows} phoneMoves={phoneMoves} lastCall={lastCall} swings={swings} bloodLeads={(brain != null ? brain.BloodLeads : 0)} windowDives={match.WindowDives} doorsBraced={Object.FindObjectsByType<SurvivorTactics>(FindObjectsSortMode.None).Sum(t => t.DoorsBraced)} detours={Object.FindObjectsByType<SurvivorTactics>(FindObjectsSortMode.None).Sum(t => t.Detours)}",
                $"deal: downs={downs} pickups={pickups} tablings={tablings} freedFromTable={freed} helpedUpOrCameTo={helpedOrCameTo} droppedWhileCarried={carryEscapes} finishedOnTheSpot={finished} turnedTraitor={turned} knockdowns={knockdowns} lockedIn={locks}",
                $"slipTraps: set={match.OilTraps.Count} chargesLeft={match.OilTrapCharges.Value} sprung={trapsSprung}",
                $"raid: startedAt={raidAt:F0} gateOpenAt={openAt:F0} diddyTippedAt={tipAt:F0} diddyFromGateAtTip={diddyAtTip:F0}m guestsStandingAtOpen={guestsAtOpen} cordonShoves={cordonShoves} escapedSecondsAfterOpen=[{string.Join(",", escapeAfterOpen)}]",
                $"campAnswers: secondTeamAt={secondAt:F0} escapedViaSecondGate={viaSecond} fedsSmokes={smokes}",
                $"gun: windowSeconds={(brain != null ? brain.GunWindowSeconds : 0):F0} lineOpenSeconds={(brain != null ? brain.GunLineSeconds : 0):F0} restedSeconds={(brain != null ? brain.GunRestedSeconds : 0):F0} readySeconds={(brain != null ? brain.GunReadySeconds : 0):F0} pulls={hunter.OilPullsLanded}",
                $"kit: streams={(brain != null ? brain.Streams : 0)} pulls={hunter.OilPullsLanded} trapsPoured={(brain != null ? brain.TrapsPoured : 0)} chaseTraps={(brain != null ? brain.ChaseTraps : 0)} bottlesThrown={(brain != null ? brain.BottlesThrown : 0)} bottlesPickedUp={(brain != null ? brain.BottlesPickedUp : 0)} rushes={(brain != null ? brain.Rushes : 0)} sprays={(brain != null ? brain.Sprays : 0)} switchBursts={(brain != null ? brain.SwitchBursts : 0)} powers={hunter.DiddyPowers.Value} " +
                    $"beatFixes={Object.FindObjectsByType<SurvivorTactics>(FindObjectsSortMode.None).Sum(t => t.BeatFixes)} teamSaves={Object.FindObjectsByType<SurvivorTactics>(FindObjectsSortMode.None).Sum(t => t.TeamSaves)} oilSlowedSeconds={oilSlowed:F0}",
                $"unstuck: diddy={(brain != null ? brain.Unstucks : 0)} rescued={(brain != null ? brain.Rescues : 0)} hunches={(brain != null ? brain.Hunches : 0)} guests={Object.FindObjectsByType<SurvivorTactics>(FindObjectsSortMode.None).Sum(t => t.Unstucks)} guestsRescued={Object.FindObjectsByType<SurvivorTactics>(FindObjectsSortMode.None).Sum(t => t.Rescues)} partyEvents=[{string.Join(",", partyEvents)}]",
                "guestSecondsByPlace " + string.Join(" ", placeSeconds.OrderByDescending(kv => kv.Value).Select(kv => $"{kv.Key.Replace(' ', '_')}={kv.Value:F0}")),
                "receiptsByPlace " + string.Join(" ", receiptPlaces.OrderByDescending(kv => kv.Value).Select(kv => $"{kv.Key.Replace(' ', '_')}={kv.Value}")),
            };
            string Stats(List<float> values) => values.Count == 0 ? "-" : $"min {values.Min():F0} median {values.OrderBy(v => v).ElementAt(values.Count / 2):F0}";
            summary.Add($"pacing: pieces={receiptSeen.Count} toWaiting=[{Stats(pieceGaps)}] toGuest=[{Stats(pieceGuestGaps)}] toStarlink=[{Stats(pieceStarGaps)}] starlinksApart=[{Stats(starGaps)}] " +
                $"prowls={(brain != null ? brain.Prowls : 0)} prowlOn={HunterBotController.ProwlAllowed} carryStalls={(brain != null ? brain.CarryStalls : 0)}");
            if (parkedHuman)
                summary.Add($"parkedPlayer: firstContact={(humanFirst < 0f ? "never" : humanFirst.ToString("F0"))} visits={humanVisits} longestCalm={humanCalmMax:F0} " +
                    $"within30mShare={humanAround / Mathf.Max(1f, humanSeconds):P0} downAt={(humanDownAt < 0f ? "never" : humanDownAt.ToString("F0"))} watched={humanSeconds:F0}");
            summary.Add($"presence: firstContact=[{string.Join(",", guests.Select(g => firstContact[g] < 0f ? "never" : firstContact[g].ToString("F0")))}] " +
                $"longestCalm=[{string.Join(",", guests.Select(g => calmMax[g].ToString("F0")))}] within30mShare={aroundSeconds / Mathf.Max(1f, aliveSeconds):P0}");
            var tacticsAll = Object.FindObjectsByType<SurvivorTactics>(FindObjectsSortMode.None);
            summary.Add($"footing: diddyStepDowns={(brain != null ? brain.StepDowns : 0)} diddyPutBacks={(brain != null ? brain.PutBacks : 0)} diddyIslandRescues={(brain != null ? brain.IslandRescues : 0)} " +
                $"perchedChases={(brain != null ? brain.PerchedChases : 0)} perchedGiveUps={(brain != null ? brain.PerchedGiveUps : 0)} guestStepDowns={tacticsAll.Sum(t => t.StepDowns)} guestPutBacks={tacticsAll.Sum(t => t.PutBacks)} " +
                $"guestIslandRescues={tacticsAll.Sum(t => t.IslandRescues)} riseRolls={tacticsAll.Sum(t => t.RiseRolls)} corners={tacticsAll.Sum(t => t.Corners)} cornerRolls={tacticsAll.Sum(t => t.CornerRolls)} hidesGivenUp={tacticsAll.Sum(t => t.HidesGivenUp)}");
            summary.AddRange(audit.Summary(total));
            foreach (var line in summary) Debug.Log("[SurvivorBench] " + line);
            // BENCH_DIR says where the files go (the old folder by default, so earlier labels stay comparable).
            string folder = System.Environment.GetEnvironmentVariable("BENCH_DIR");
            if (string.IsNullOrEmpty(folder)) folder = "Recordings/SurvivorAi_2026-10-20";
            Directory.CreateDirectory(folder);
            File.WriteAllLines($"{folder}/bench_{label}.txt", summary.Concat(new[] { "" }).Concat(log));
        }
    }

    // Diddy played the way a person plays him: chase whoever is in sight, shout and swing up close, follow phone rings and
    // closet noises, check the closets where someone vanished, and otherwise walk the receipts and tip lines.
    sealed class BenchHunterPilot
    {
        public NetworkPlayerCharacter Me;
        public bool Chasing => Time.time - _seenAt < 1f;
        const float SightRange = 30f;
        readonly NavMeshPath _path = new NavMeshPath();
        readonly List<HidingSpotInteractable> _search = new List<HidingSpotInteractable>();
        Vector3 _lastSeen, _lead, _patrol, _lastPosition, _steer, _steerFor;
        float _seenAt = -100, _leadAt = -100, _attackAt, _repathAt, _strafeUntil, _lastProgress, _searchUntil;
        float _strafeSide = 1f;
        bool _hasPatrol, _hasSteer, _searched = true;

        public void Listen(bool on)
        {
            if (on) { MatchStateNetwork.RingHeard += Heard; HidingSpotInteractable.SoundServer += Rustle; }
            else { MatchStateNetwork.RingHeard -= Heard; HidingSpotInteractable.SoundServer -= Rustle; }
        }

        void Heard(Vector3 at, float range) { if (Vector3.Distance(at, Me.transform.position) < range) { _lead = at; _leadAt = Time.time; } }

        void Rustle(HidingSpotInteractable spot, float range)
        {
            if (!spot || Vector3.Distance(spot.transform.position, Me.transform.position) > range) return;
            _lead = spot.entryPoint ? spot.entryPoint.position : spot.transform.position; _leadAt = Time.time;
            if (!_search.Contains(spot)) _search.Insert(0, spot);
            _searchUntil = Time.time + 12f;
        }

        public void Step()
        {
            if (!Me || !Me.IsSpawned || !Me.IsAlive.Value) return;
            var match = MatchStateNetwork.Instance;
            if (match == null || match.Phase.Value != MatchPhase.Playing) { Me.SetReviewPredictionInput(Vector2.zero, Me.transform.eulerAngles.y, false, false); return; }
            Vector3 eye = Me.transform.position + Vector3.up * 1.5f;
            NetworkPlayerCharacter target = null; float nearest = float.MaxValue;
            foreach (var p in NetworkPlayerCharacter.MechanicsActors)
            {
                if (p == null || !p.IsSpawned || p.Role.Value != PlayerRole.Survivor || !p.IsAlive.Value || p.IsHidden.Value || p.IsDealt || p.IsTraitor.Value || p.IsRecoveryProxy.Value) continue;
                float d = Vector3.Distance(p.transform.position, Me.transform.position);
                if (d > SightRange || d >= nearest || !GameplayPhysics.HasLineOfSight(eye, p.transform.position + Vector3.up, Me.transform, p.transform) ||
                    match.SmokeBlocks(eye, p.transform.position + Vector3.up)) continue;
                nearest = d; target = p;
            }
            if (DealStep(match, target, nearest)) return;
            // Raid: a person runs for the announced gate and holds it, chasing only guests near the way out.
            int breach = match.ReceiptMode.Value ? match.DiddysBreach : -1;
            bool raid = breach >= 0;
            bool nearExit = false;
            for (int b = 0; target && b < match.BreachCount; b++)
                nearExit |= match.DiddyKnowsBreach(b) && Vector3.Distance(target.transform.position, match.BreachExit(b)) <= ReceiptRules.RaidChaseRadius;
            if (raid && target && !nearExit) { target = null; nearest = float.MaxValue; }
            if (target) { _lastSeen = target.transform.position; _seenAt = Time.time; _searched = false; }
            // Where to go: who we can see, where they vanished, a closet worth opening, the last noise, or the objectives.
            Vector3 goal; bool sprint = true; HidingSpotInteractable open = null;
            if (target) goal = target.transform.position;
            else if (raid) goal = ReceiptRules.CordonPost(match.BreachGate(breach), match.BreachExit(breach));
            else if (Time.time - _seenAt < 5f) goal = _lastSeen;
            else
            {
                if (!_searched)
                {
                    // Where they vanished: a person checks the nearby closets.
                    _searched = true; _searchUntil = Time.time + 15f;
                    foreach (var spot in Object.FindObjectsByType<HidingSpotInteractable>(FindObjectsSortMode.None).OrderBy(s => Vector3.Distance(s.transform.position, _lastSeen)).Take(3))
                        if (Vector3.Distance(spot.transform.position, _lastSeen) < 9f && !_search.Contains(spot)) _search.Add(spot);
                }
                if (_search.Count > 0 && Time.time < _searchUntil) { open = _search[0]; goal = open.entryPoint ? open.entryPoint.position : open.transform.position; }
                else if (Time.time - _leadAt < 10f && Vector3.Distance(Me.transform.position, _lead) > 2f) goal = _lead;
                else
                {
                    _search.Clear();
                    if (!_hasPatrol || Vector3.Distance(Me.transform.position, _patrol) < 2.5f) PickPatrol(match);
                    goal = _patrol; sprint = false;
                }
            }
            if (open)
            {
                if (open.CanInteract(Me)) { open.InteractServer(Me); _search.RemoveAt(0); }
                else if (Vector3.Distance(Me.transform.position, goal) < 1.2f) _search.RemoveAt(0);
            }
            if (target && nearest < 7f && Me.ShoutReady) Me.PerformShoutServer();
            if (!target) PlantTrap(match);
            Drive(goal, sprint, target ? nearest : float.MaxValue);
            if (target && nearest <= CombatAimRules.BotSwingDistance && Time.time >= _attackAt) { Me.PerformPrimaryAttackServer(); _attackAt = Time.time + .75f; }
        }

        // Carrying someone: to the nearest free table and sit them down, then hang about it a moment. Someone down nearby
        // (a player sees them on the floor): pick them up, unless a guest on their feet is in swinging range.
        int _table = -1; float _guardUntil = -1; Vector3 _guardAt;
        bool DealStep(MatchStateNetwork match, NetworkPlayerCharacter target, float nearest)
        {
            if (!match.DealActive) return false;
            if (Me.IsCarryingGuest)
            {
                int close = match.NearestFreeTable(Me.transform.position, DealRules.TableRange - .3f);
                if (close >= 0 && Me.TryPlaceOnTableServer(close)) { _guardUntil = Time.time + 6f; _guardAt = match.DealTables[close].position; _table = -1; return true; }
                if (_table < 0 || !match.TableFree(_table))
                {
                    _table = -1; float best = float.MaxValue;
                    for (int i = 0; i < match.DealTables.Count; i++)
                        if (match.TableFree(i) && BotNavigationWorld.Path(Me.transform.position, match.DealTables[i].position, _path, out _))
                        { float length = BotNavigationWorld.Length(_path); if (length < best) { best = length; _table = i; } }
                }
                if (_table < 0) { Me.DropCarriedGuestServer(false); return false; }
                Drive(match.DealTables[_table].position, true, float.MaxValue);
                return true;
            }
            if (!(target && nearest < 7f))
            {
                NetworkPlayerCharacter downed = null; float best = 25f;
                foreach (var p in NetworkPlayerCharacter.MechanicsActors)
                    if (p != null && p.IsSpawned && p.IsDowned && !p.IsFalling)
                    { float d = Vector3.Distance(p.transform.position, Me.transform.position); if (d < best) { best = d; downed = p; } }
                if (downed)
                {
                    if (best <= DealRules.PickUpRange - .2f)
                    {
                        // A person offers the deal when a table is near enough to carry them to; otherwise finishes them.
                        bool offer = match.CanOfferDeal && Enumerable.Range(0, match.DealTables.Count).Any(i => match.TableFree(i) &&
                            BotNavigationWorld.Path(Me.transform.position, match.DealTables[i].position, _path, out _) && BotNavigationWorld.Length(_path) <= DealRules.BotCarryReach);
                        if (offer && Me.TryPickUpGuestServer(downed)) return true;
                        Vector3 to = downed.transform.position - Me.transform.position;
                        float aim = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
                        Me.SetReviewPredictionInput(Vector2.zero, aim, false, false);
                        if (Mathf.Abs(Mathf.DeltaAngle(Me.transform.eulerAngles.y, aim)) < 20f) Me.PerformPrimaryAttackServer();
                        return true;
                    }
                    // Walk right up to them: Drive stops 2.2 m short of a target it is given a distance to, out of reach.
                    Drive(downed.transform.position, true, float.MaxValue);
                    return true;
                }
            }
            if (!target && Time.time < _guardUntil) { Drive(_guardAt + Vector3.right * 3f * Mathf.Sin(Time.time), false, float.MaxValue); return true; }
            return false;
        }

        // A person playing Diddy pours a slip trap whenever they pass somewhere guests must go (a phone's front, a receipt,
        // the way out in a raid) that isn't covered yet, with a trap in hand.
        void PlantTrap(MatchStateNetwork match)
        {
            if (match.OilTraps == null || match.OilTrapCharges.Value <= 0 || !match.ReceiptMode.Value) return;
            var covered = new List<Vector3>();
            for (int i = 0; i < match.OilTraps.Count; i++) covered.Add(match.OilTraps[i].position);
            var spots = new List<Vector3>();
            if (match.DiddysBreach >= 0) spots.Add(ReceiptRules.CordonPost(match.BreachGate(match.DiddysBreach), match.BreachExit(match.DiddysBreach), 1f));
            for (int i = 0; i < 2; i++) if (match.TipLine(i) != Vector3.zero) spots.Add(match.TipLineFront(i));
            foreach (var r in match.Receipts) if (r.state == ReceiptState.Available) spots.Add(r.position);
            foreach (var spot in spots)
                if (Flat(spot - Me.transform.position).magnitude < 3f && !OilTrapRules.TooClose(spot, covered)) { match.PlaceOilTrapServer(Me, spot, out _); return; }
        }

        void PickPatrol(MatchStateNetwork match)
        {
            var points = new List<Vector3> { match.TipLine(0), match.TipLine(1) };
            foreach (var r in match.Receipts) if (r.state == ReceiptState.Available) points.Add(r.position);
            _patrol = points[Random.Range(0, points.Count)]; _hasPatrol = true;
        }

        void Drive(Vector3 goal, bool sprint, float targetDistance)
        {
            Vector3 here = Me.transform.position;
            if (Time.time >= _repathAt || Vector3.Distance(goal, _steerFor) > 1.5f)
            {
                _repathAt = Time.time + .4f; _steerFor = goal;
                _hasSteer = BotNavigationWorld.Path(here, goal, _path, out _);
                if (_hasSteer)
                {
                    var corners = BotNavigationWorld.Corners(_path); int next = 1;
                    while (next < corners.Length - 1 && Flat(corners[next] - here).magnitude < .7f) next++;
                    _hasSteer = corners.Length > 1; if (_hasSteer) _steer = corners[next];
                }
            }
            Vector3 aim = targetDistance <= 2.4f || !_hasSteer ? goal : _steer;
            float yaw = Mathf.Atan2(aim.x - here.x, aim.z - here.z) * Mathf.Rad2Deg;
            bool trying = Flat(goal - here).magnitude > (targetDistance < float.MaxValue ? 2.2f : .8f);
            Vector2 move = Vector2.zero;
            if (Blocked(trying)) { _strafeUntil = Time.time + .8f; _strafeSide = -_strafeSide; Me.PerformInteractServer(); _repathAt = 0; }   // a closed door: open it
            if (Time.time < _strafeUntil) move = new Vector2(_strafeSide * .8f, .6f);
            else if (trying) move = new Vector2(0, 1);
            Me.SetReviewPredictionInput(move, yaw, sprint && trying, false);
        }

        bool Blocked(bool trying)
        {
            Vector3 now = Me.transform.position;
            if (!trying || Vector3.Distance(now, _lastPosition) > .35f) { _lastPosition = now; _lastProgress = Time.time; return false; }
            return Time.time - _lastProgress > .9f;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0, v.z);
    }
}
#endif
