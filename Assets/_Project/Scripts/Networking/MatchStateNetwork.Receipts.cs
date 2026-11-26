using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;
using ProjectHollywood.Audio;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Player;

namespace ProjectHollywood.Networking
{
    [Serializable]
    public struct ReceiptSlot : INetworkSerializable, IEquatable<ReceiptSlot>
    {
        public ReceiptState state;
        public byte item;
        public ulong carrier;
        public Vector3 position;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref state);
            serializer.SerializeValue(ref item);
            serializer.SerializeValue(ref carrier);
            serializer.SerializeValue(ref position);
        }

        public bool Equals(ReceiptSlot other) =>
            state == other.state && item == other.item && carrier == other.carrier && position == other.position;
    }

    /// <summary>
    /// The evidence objective (ReceiptRules): guests photograph evidence of Diddy's crimes, send the photos at the Feds'
    /// uplinks (the tip lines), and the Feds raid a gate. Only active on maps with a locked perimeter gate and house
    /// markers; other maps keep the classic survive-the-timer rules. Host-authoritative; peers render the replicated state.
    /// </summary>
    public partial class MatchStateNetwork
    {
        public static event Action<AnnouncementKind, string> Announced;
        /// <summary>A positional sound clue, such as a ringing burner or a guest flinching in a hiding spot.</summary>
        public static event Action<Vector3, float> RingHeard;
        /// <summary>Server: a receipt was just leaked at this payphone (the whole block hears the call go through).</summary>
        public static event Action<Vector3> LeakHeard;
        public static event Action<Vector3, string> ShoutHeard;
        /// <summary>Every peer: a guest's camera flash went off here (a photo of the evidence).</summary>
        public static event Action<Vector3> PhotoFlashed;
        /// <summary>Host only (the AI Diddy): the same flash.</summary>
        public static event Action<Vector3> PhotoFlashServer;

        public NetworkVariable<bool> ReceiptMode = new NetworkVariable<bool>(false,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public NetworkVariable<int> ReceiptsRequired = new NetworkVariable<int>(0,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public NetworkVariable<int> ReceiptsLeaked = new NetworkVariable<int>(0,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public NetworkVariable<RaidStage> Raid = new NetworkVariable<RaidStage>(RaidStage.None,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public NetworkVariable<float> RaidFuse = new NetworkVariable<float>(0f,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public NetworkVariable<Vector3> RaidGate = new NetworkVariable<Vector3>(Vector3.zero,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        /// <summary>When Diddy hears which gate it is (match clock); the guests know from the start of the raid.</summary>
        public NetworkVariable<double> RaidTipOffAt = new NetworkVariable<double>(0d,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        /// <summary>Whether Diddy has been tipped off which gate the Feds hit (ReceiptRules.DiddyTipOffSeconds after the raid).</summary>
        public bool DiddyKnowsGate => Raid.Value != RaidStage.None && (NetworkManager == null || MatchClock.Now(NetworkManager) >= RaidTipOffAt.Value);
        /// <summary>Seconds until Diddy is tipped off (0 once he knows).</summary>
        public float DiddyTipOffIn => Raid.Value == RaidStage.None || NetworkManager == null ? 0f : Mathf.Max(0f, (float)(RaidTipOffAt.Value - MatchClock.Now(NetworkManager)));
        private bool _tipOffAnnounced;
        public NetworkVariable<Vector3> TipLineA = new NetworkVariable<Vector3>(Vector3.zero,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public NetworkVariable<Vector3> TipLineB = new NetworkVariable<Vector3>(Vector3.zero,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        // How many guests started the match: half of them must escape for the guests to win (ReceiptRules.GuestsGotOut).
        private NetworkVariable<int> _guestsAtStart = new NetworkVariable<int>(0,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public int GuestsAtStart => _guestsAtStart.Value;
        public int EscapesNeededToWin => ReceiptRules.EscapesToWin(GuestsAtStart);
        public bool GuestsGotOut => ReceiptRules.GuestsGotOut(EscapedCount.Value, GuestsAtStart);

        public NetworkVariable<int> EscapedCount = new NetworkVariable<int>(0,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public NetworkList<ReceiptSlot> Receipts;

        private readonly Dictionary<NetworkPlayerCharacter, (int tip, float started, int health, float seconds)> _uploads =
            new Dictionary<NetworkPlayerCharacter, (int, float, int, float)>();
        // Photos being lined up (ReceiptRules.PhotoSeconds): which evidence, since when, and the health it started at.
        private readonly Dictionary<NetworkPlayerCharacter, (int index, float started, int health)> _photoTaking =
            new Dictionary<NetworkPlayerCharacter, (int, float, int)>();
        private readonly List<NetworkPlayerCharacter> _photosDone = new List<NetworkPlayerCharacter>(4), _photosSpoiled = new List<NetworkPlayerCharacter>(4);
        private readonly Dictionary<int, float> _shredRespawnAt = new Dictionary<int, float>();
        private readonly Dictionary<NetworkPlayerCharacter, float> _nextRingAt = new Dictionary<NetworkPlayerCharacter, float>();
        private float _nextPassiveRingAt;
        private List<Vector3> _receiptSpots;
        private Vector3[] _gates;
        private int _announceSeed;

        public Vector3 TipLine(int index) => index == 0 ? TipLineA.Value : TipLineB.Value;
        public bool RaidGateOpen => ReceiptMode.Value && Raid.Value == RaidStage.GateOpen;

        /// <summary>Standing point just inside the first raided gate, where guests count as escaped (the second team's:
        /// EscapePointB).</summary>
        public Vector3 EscapePoint => EscapePointFor(RaidGate.Value);

        private void InitReceipts()
        {
            Receipts = new NetworkList<ReceiptSlot>();
            Gadgets = new NetworkList<GadgetSlot>();
            Barricades = new NetworkList<BarricadeSlot>();
            OilTraps = new NetworkList<OilTrapSlot>();
            EscapeWindows = new NetworkList<EscapeWindowSlot>();
            FedsSmokes = new NetworkList<FedsSmokeSlot>();
        }

        private void EnsureReceiptPresenter()
        {
            if (FindFirstObjectByType<ReceiptWorldPresenter>() == null)
            {
                var presenter = new GameObject("ReceiptWorldPresenter");
                presenter.AddComponent<ReceiptWorldPresenter>();
                presenter.AddComponent<GadgetWorldPresenter>();
                presenter.AddComponent<OilTrapPresenter>();
                presenter.AddComponent<FedsSmokePresenter>();
                presenter.AddComponent<DealWorldPresenter>();
                presenter.AddComponent<BarricadeWorldPresenter>();
                presenter.AddComponent<EscapeWindowPresenter>();
                presenter.AddComponent<DoorBracePresenter>();
                presenter.AddComponent<DealCarryPresenter>();
                presenter.AddComponent<HeadLookPresenter>();
                presenter.AddComponent<CoverShadePresenter>();
                presenter.AddComponent<ShadesPresenter>();
                presenter.AddComponent<ElectricScooterPresenter>();
                presenter.AddComponent<PartyEventPresenter>();
                presenter.AddComponent<ProjectHollywood.UI.MatchMomentsHud>();
                presenter.AddComponent<ProjectHollywood.UI.MatchBriefingHud>();
                presenter.AddComponent<ProjectHollywood.UI.MatchCutsceneDirector>();
                presenter.AddComponent<ProjectHollywood.UI.MinimapHud>();
            }
        }

        // ---------- Map discovery ----------

        // ---------- Random starts ----------

        private readonly List<Vector3> _guestStarts = new List<Vector3>();
        private List<Vector3> _startPool;
        /// <summary>How far (flat) a start keeps from a party NPC standing on the map.</summary>
        public const float StartClearOfCrowd = 1.5f;
        /// <summary>The start pool (server, once planned): for the tests.</summary>
        public IReadOnlyList<Vector3> StartPool => _startPool;
        // The middle of the guests' fixed house-front spawns: the street new starts look toward.
        private Vector3 StreetCentre
        {
            get
            {
                Vector3 sum = Vector3.zero; int count = 0;
                if (survivorSpawnPoints != null) foreach (var s in survivorSpawnPoints) if (s) { sum += s.position; count++; }
                return count > 0 ? sum / count : Vector3.zero;
            }
        }

        // Every walkable, street-connected spot the map already marks: house fronts and yards, the expansion buildings'
        // markers, Diddy's old mansion starts and the hiding spots' entrances.
        private List<Vector3> StartPoolServer()
        {
            if (_startPool != null) return _startPool;
            _startPool = new List<Vector3>();
            var marks = new List<Vector3>(_receiptSpots);
            if (survivorSpawnPoints != null) foreach (var s in survivorSpawnPoints) if (s) marks.Add(s.position);
            if (hunterSpawnPoints != null) foreach (var s in hunterSpawnPoints) if (s) marks.Add(s.position);
            foreach (var spot in FindObjectsByType<Interaction.HidingSpotInteractable>(FindObjectsSortMode.None)) if (spot.entryPoint) marks.Add(spot.entryPoint.position);
            Vector3 street = survivorSpawnPoints != null && survivorSpawnPoints.Length > 0 && survivorSpawnPoints[0] ? survivorSpawnPoints[0].position : Vector3.zero;
            if (!NavMesh.SamplePosition(street, out var streetHit, 3f, NavMesh.AllAreas)) return _startPool;
            var path = new NavMeshPath();
            // The party crowd (AmbientNpc: no collider) stands on some of the same clear-floor points as the receipt and
            // hiding marks: a guest started inside a poolside guest's body, her arm round his neck. Keep starts off them.
            var crowd = new List<Vector3>();
            foreach (var npc in FindObjectsByType<AmbientNpc>(FindObjectsInactive.Include)) crowd.Add(npc.transform.position);
            foreach (var mark in marks)
            {
                if (!NavMesh.SamplePosition(mark, out var hit, 1.5f, NavMesh.AllAreas) || Mathf.Abs(hit.position.y - mark.y) > .8f) continue;
                bool crowded = false;
                foreach (var p in _startPool) if (Vector3.Distance(p, hit.position) < 4f) { crowded = true; break; }
                foreach (var npc in crowd)
                    if (!crowded && Mathf.Abs(npc.y - hit.position.y) < 2f && new Vector2(npc.x - hit.position.x, npc.z - hit.position.z).sqrMagnitude < StartClearOfCrowd * StartClearOfCrowd)
                        crowded = true;
                if (crowded || !BotNavigationWorld.Path(hit.position, streetHit.position, path, out _)) continue;
                _startPool.Add(hit.position + Vector3.up * .05f);
            }
            return _startPool;
        }

        private bool PlanRandomStartsServer(int guests, out Vector3 hunterStart)
        {
            _guestStarts.Clear(); hunterStart = default;
            if (guests < 1 || !DiscoverReceiptMapServer() || !BotNavigationWorld.EnsureReady()) return false;
            var pool = StartPoolServer();
            float gap = MapLandmarks.Current.diddyStartGap > 0f ? MapLandmarks.Current.diddyStartGap : StartPlanner.DiddySafeDistance;
            if (!StartPlanner.Plan(pool, guests, new System.Random(Environment.TickCount), out var picks, out int diddy, gap)) return false;
            foreach (int pick in picks) _guestStarts.Add(pool[pick]);
            hunterStart = pool[diddy];
            SessionController.Instance?.WriteTelemetry($"RANDOM_STARTS diddy={hunterStart} guests={string.Join(" ", _guestStarts)}");
            return true;
        }

        private bool DiscoverReceiptMapServer()
        {
            if (_receiptSpots == null)
            {
                _receiptSpots = new List<Vector3>();
                for (int i = 1; i <= 16; i++)
                {
                    foreach (var prefix in new[] { "Interior_", "Yard_" })
                    {
                        var marker = GameObject.Find(prefix + i);
                        if (marker != null) _receiptSpots.Add(marker.transform.position);
                    }
                }

                AddLandmarkStashesServer();
                // Locked gates are the paired steel frames placed on the fence's road ends.
                _gates = ReceiptWorldPresenter.FindGates().ToArray();
            }
            return _receiptSpots.Count >= 4 && _gates != null && _gates.Length > 0;
        }

        private Vector3 FindTipLineSpot(Vector3 preferred, float side)
        {
            // Payphones go on the sidewalk strip between street and front lawns; reject trees/lamps/cars.
            Vector3 best = preferred; float bestScore = float.PositiveInfinity;
            for (int ix = -6; ix <= 6; ix++)
            {
                foreach (float z in new[] { 6.4f, 7.3f, 8.1f, 5.9f })
                {
                    Vector3 candidate = new Vector3(preferred.x + ix * 1.5f, 0f, z * side);
                    if (!NavMesh.SamplePosition(candidate, out var hit, 1.2f, NavMesh.AllAreas)) continue;
                    Vector3 p = hit.position;
                    if (Physics.CheckBox(p + Vector3.up * 1.2f, new Vector3(.9f, .9f, .9f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore)) continue;
                    float score = Mathf.Abs(p.x - preferred.x) + Mathf.Abs(Mathf.Abs(p.z) - 6.8f) * 2f;
                    if (score < bestScore) { bestScore = score; best = p; }
                }
            }
            return best;
        }

        // Everywhere evidence has turned up this match: new pieces are scored away from it (EvidencePacingRules.Score), so the
        // hunt moves round the map instead of coming back to the same rooms.
        private readonly List<Vector3> _evidenceHistory = new List<Vector3>();

        /// <summary>Where every piece of evidence has turned up this match, in order (tests and the benchmark).</summary>
        public IReadOnlyList<Vector3> EvidenceHistory => _evidenceHistory;

        // Away from the guest spawns, Diddy and the Starlinks (ReceiptRules.FarEnough), spread out from the evidence already
        // waiting and from every guest standing (EvidencePacingRules), the best of a few random draws; the gaps relax in steps
        // only when the map can't honour them.
        private Vector3 RandomReceiptPosition(HashSet<int> usedSpots, System.Random rng, bool atStart = false)
        {
            // Keep receipts away from where the guests actually started this match (or the fixed spawns).
            var starts = new List<Vector3>(_guestStarts);
            if (starts.Count == 0 && survivorSpawnPoints != null) foreach (var spawn in survivorSpawnPoints) if (spawn) starts.Add(spawn.position);
            // On a small map, away from Diddy too (MapLandmarks.Map.receiptDiddyGap): a receipt by his feet draws the guests to him.
            Vector3? diddy = null;
            var guests = new List<Vector3>();
            foreach (var c in NetworkPlayerCharacter.MechanicsActors)
            {
                if (c == null || !c.IsSpawned || !c.IsAlive.Value) continue;
                if (c.Role.Value == PlayerRole.Hunter) diddy ??= c.transform.position;
                else if (c.Role.Value == PlayerRole.Survivor && !c.HasEscaped.Value) guests.Add(c.transform.position);
            }
            if (atStart) guests.AddRange(starts);
            var map = LandmarkMap ?? MapLandmarks.Current;
            float diddyGap = map.receiptDiddyGap;
            var spacing = map.Spacing;
            var waiting = new List<Vector3>();
            for (int i = 0; i < Receipts.Count; i++) if (Receipts[i].state == ReceiptState.Available) waiting.Add(Receipts[i].position);
            foreach (var (keep, far) in new[] { (1f, 1f), (.75f, 1f), (.5f, .6f) })
            {
                bool Accept(Vector3 p) => ReceiptRules.FarEnough(p, starts, TipLineA.Value, TipLineB.Value, far, diddy, diddyGap) &&
                    EvidencePacingRules.Keeps(p, waiting, guests, TipLineA.Value, TipLineB.Value, spacing, keep);
                var eligible = new List<int>();
                for (int i = 0; i < _receiptSpots.Count; i++) if (Accept(_receiptSpots[i])) eligible.Add(i);
                if (eligible.Count == 0) continue;
                var tried = new HashSet<int>(usedSpots);
                Vector3 best = default; int bestSpot = -1; float bestScore = float.NegativeInfinity;
                for (int k = 0; k < EvidencePacingRules.CandidatesPerPick; k++)
                {
                    if (!TrySpotPosition(_receiptSpots, eligible, tried, rng, Accept, out var candidate, out int spot)) break;
                    float score = EvidencePacingRules.Score(candidate, waiting, _evidenceHistory, spacing, (float)rng.NextDouble());
                    if (score > bestScore) { bestScore = score; best = candidate; bestSpot = spot; }
                }
                if (bestSpot < 0) continue;
                usedSpots.Add(bestSpot);
                _evidenceHistory.Add(best);
                return best;
            }
            var fallback = RandomSpotPosition(_receiptSpots, usedSpots, rng);
            _evidenceHistory.Add(fallback);
            return fallback;
        }

        private Vector3 RandomSpotPosition(List<Vector3> spots, HashSet<int> usedSpots, System.Random rng) =>
            TrySpotPosition(spots, null, usedSpots, rng, null, out var position) ? position : spots[rng.Next(spots.Count)];

        private bool TrySpotPosition(List<Vector3> spots, List<int> eligible, HashSet<int> usedSpots, System.Random rng,
            Func<Vector3, bool> accept, out Vector3 position) => TrySpotPosition(spots, eligible, usedSpots, rng, accept, out position, out _);

        private bool TrySpotPosition(List<Vector3> spots, List<int> eligible, HashSet<int> usedSpots, System.Random rng,
            Func<Vector3, bool> accept, out Vector3 position, out int chosenSpot)
        {
            position = default; chosenSpot = -1;
            var pickups = FindObjectsByType<WorldItemPickup>(FindObjectsSortMode.None);
            var link = new NavMeshPath();
            for (int attempt = 0; attempt < 40; attempt++)
            {
                int spot = eligible != null ? (spots == _receiptSpots ? PickWeighted(eligible, rng) : eligible[rng.Next(eligible.Count)]) : rng.Next(spots.Count);
                if (usedSpots.Contains(spot) && attempt < 30) continue;
                Vector3 basePos = spots[spot];
                float angle = (float)rng.NextDouble() * Mathf.PI * 2f;
                float radius = 1.2f + (float)rng.NextDouble() * 2.6f;
                Vector3 candidate = basePos + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
                if (!NavMesh.SamplePosition(candidate, out var hit, 1.5f, NavMesh.AllAreas) ||
                    Mathf.Abs(hit.position.y - basePos.y) > .6f) continue;
                // Larger buildings have sealed rooms and roof surfaces next to markers: keep only spots that
                // connect back to their marker, so nothing lands behind a wall or on a roof.
                if (NavMesh.SamplePosition(basePos, out var anchor, 1f, NavMesh.AllAreas) &&
                    (!NavMesh.CalculatePath(anchor.position, hit.position, NavMesh.AllAreas, link) || link.status != NavMeshPathStatus.PathComplete ||
                     PathLength(link) > radius * 2.2f + 1f)) continue;
                if (accept != null && !accept(hit.position)) continue;
                bool crowded = false;
                foreach (var pickup in pickups)
                    if (pickup != null && Vector3.Distance(pickup.transform.position, hit.position) < 1.4f) crowded = true;
                // Photographed evidence stays where it stands (only Diddy's shredder takes it away): keep new pieces off it.
                for (int i = 0; i < Receipts.Count && !crowded; i++)
                    if ((Receipts[i].state == ReceiptState.Available || Receipts[i].state == ReceiptState.Carried || Receipts[i].state == ReceiptState.Leaked) &&
                        Vector3.Distance(Receipts[i].position, hit.position) < 6f) crowded = true;
                for (int i = 0; i < Gadgets.Count && !crowded; i++)
                    if (Gadgets[i].available && Vector3.Distance(Gadgets[i].position, hit.position) < 3f) crowded = true;
                if (!crowded && NearBarricade(hit.position, 1.2f)) crowded = true;
                if (crowded) continue;
                usedSpots.Add(spot);
                position = hit.position; chosenSpot = spot;
                return true;
            }
            return false;
        }

        private static float PathLength(NavMeshPath path)
        {
            float length = 0f; var corners = path.corners;
            for (int i = 1; i < corners.Length; i++) length += Vector3.Distance(corners[i - 1], corners[i]);
            return length;
        }

        // ---------- Match lifecycle ----------

        private float _lastReleaseAt, _receiptsBeganAt;

        // Where a piece turned up, in this map's words ("in THE LODGE"); it is marked on everyone's map, so saying so is fair.
        // (It used to say "somewhere on the block" on every map, Cristal Lake's woods included.)
        private string EvidenceWhere(Vector3 p) => MapLandmarks.Plain((LandmarkMap ?? MapLandmarks.Current).Where(p));

        // Hidden receipts turn up one at a time, never ahead of ReceiptRules' steady schedule and held back by what is still
        // waiting on the map (EvidencePacingRules.ReleaseNow): two waiting slow it, three stop it, and never two back to back.
        // Each turns up somewhere new, spread from the rest and away from the guests and the Starlinks.
        private void ReleaseReceiptsServer()
        {
            if (Raid.Value != RaidStage.None) return;
            int waiting = 0, hidden = 0;
            for (int i = 0; i < Receipts.Count; i++)
            {
                if (Receipts[i].state == ReceiptState.Available) waiting++;
                else if (Receipts[i].state == ReceiptState.Hidden) hidden++;
            }
            if (!EvidencePacingRules.ReleaseNow(Time.time - _lastReleaseAt, waiting, hidden, Receipts.Count - hidden, Time.time - _receiptsBeganAt, Receipts.Count)) return;
            for (int i = 0; i < Receipts.Count; i++)
            {
                if (Receipts[i].state != ReceiptState.Hidden) continue;
                var slot = Receipts[i];
                slot.state = ReceiptState.Available;
                slot.position = RandomReceiptPosition(new HashSet<int>(), new System.Random(Environment.TickCount + i));
                Receipts[i] = slot;
                _lastReleaseAt = Time.time;
                Announce(AnnouncementKind.Info, $"Word is the {ReceiptRules.ItemName(slot.item)} just turned up {EvidenceWhere(slot.position)}.");
                SessionController.Instance?.WriteTelemetry($"RECEIPT_RELEASED item={ReceiptRules.ItemName(slot.item)} at={slot.position} waitingBefore={waiting}");
                return;
            }
        }

        private void BeginReceiptsServer()
        {
            ClearReceiptsServer();
            BotNavigationWorld.EnsureReady();
            // Barricades first, so gadgets and receipts are never placed inside one or where one will fall.
            SpawnBarricadesServer();
            ResetOilTrapsServer();
            SpawnEscapeWindowsServer();
            SpawnGadgetsServer();
            if (!DiscoverReceiptMapServer()) { ReceiptMode.Value = false; return; }

            int survivors = 0;
            foreach (var p in Players) if (p.role == PlayerRole.Survivor) survivors++;
            int required = ReceiptRules.Required(survivors);
            _guestsAtStart.Value = survivors;
            var rng = new System.Random(Environment.TickCount);
            var used = new HashSet<int>();
            int itemOffset = rng.Next(ReceiptRules.ItemNames.Length);
            // Payphones first: receipts are placed a trip away from them.
            ChooseTipLinesServer(rng);
            // A couple are out from the start; the rest stay hidden until ReleaseReceiptsServer turns them up.
            int spawned = ReceiptRules.Spawned(required), released = ReceiptRules.ReleasedBy(0f, spawned);
            for (int i = 0; i < spawned; i++)
            {
                Receipts.Add(new ReceiptSlot
                {
                    state = i < released ? ReceiptState.Available : ReceiptState.Hidden,
                    item = (byte)((itemOffset + i) % ReceiptRules.ItemNames.Length),
                    carrier = ulong.MaxValue,
                    position = i < released ? RandomReceiptPosition(used, rng, atStart: true) : Vector3.zero
                });
            }
            _lastReleaseAt = _receiptsBeganAt = Time.time;

            ReceiptsRequired.Value = required;
            ReceiptMode.Value = true;
            BeginDealServer();
            SessionController.Instance?.WriteTelemetry($"RECEIPTS_BEGIN required={required} spawned={Receipts.Count} gates={_gates.Length}");
        }

        private float _gateCampTime;

        // Each open gate is the Feds' cordon (ReceiptRules.CordonRadius): Diddy can follow someone in, but past
        // CordonGraceSeconds inside it they shove him back out to the edge and tase him. He can't stand on the way out.
        private void TickFedsCordonServer(float dt)
        {
            foreach (var hunter in NetworkPlayerCharacter.MechanicsActors)
            {
                if (!hunter.IsSpawned || !hunter.IsAlive.Value || hunter.Role.Value != PlayerRole.Hunter || hunter.IsStunned.Value) continue;
                float nearest = float.MaxValue; Vector3 centre = default;
                for (int b = 0; b < BreachCount; b++)
                {
                    if (!BreachOpen(b)) continue;
                    float toGate = HorizontalDistance(hunter.transform.position, BreachGate(b)), toExit = HorizontalDistance(hunter.transform.position, BreachExit(b));
                    if (Mathf.Min(toGate, toExit) < nearest) { nearest = Mathf.Min(toGate, toExit); centre = toGate <= toExit ? BreachGate(b) : BreachExit(b); }
                }
                bool inside = nearest <= ReceiptRules.CordonRadius;
                _gateCampTime = inside ? _gateCampTime + dt : 0f;
                if (_gateCampTime < ReceiptRules.CordonGraceSeconds) continue;
                _gateCampTime = 0f;
                hunter.FedsPushOutServer(centre, ReceiptRules.CordonRadius + 1.5f);
                hunter.ApplyStunServer(ReceiptRules.CordonStunSeconds);
                Announce(AnnouncementKind.Stun, "DIDDY WAS PUSHED BACK FROM THE GATE. RUN!");
                SessionController.Instance?.WriteTelemetry("FEDS_CORDON_DIDDY");
            }
        }

        private struct Squeeze { public float progress; public int health; }
        // TickReceiptsServer's per-frame bookkeeping, kept rather than made anew every frame.
        private readonly List<NetworkPlayerCharacter> _uploadsFinished = new List<NetworkPlayerCharacter>(4), _uploadsCancelled = new List<NetworkPlayerCharacter>(4);
        private readonly Dictionary<NetworkPlayerCharacter, Squeeze> _escaping = new Dictionary<NetworkPlayerCharacter, Squeeze>();

        private void ClearReceiptsServer()
        {
            _uploads.Clear(); _photoTaking.Clear(); _escaping.Clear(); _gateCampTime = 0f; _shredRespawnAt.Clear(); _nextRingAt.Clear();
            _nextPassiveRingAt = 0f; _evidenceHistory.Clear(); _burning.Clear();
            ClearGadgetsServer();
            ClearBarricadesServer();
            ResetOilTrapsServer();
            ClearDealTablesServer();
            ClearDecoysServer();
            EndPartyEventServer(); _nextEventIn = float.MaxValue;
            if (Receipts != null) Receipts.Clear();
            ReceiptMode.Value = false;
            ReceiptsRequired.Value = 0;
            ReceiptsLeaked.Value = 0;
            Raid.Value = RaidStage.None;
            RaidFuse.Value = 0f;
            EscapedCount.Value = 0;
            _guestsAtStart.Value = 0;
            ClearBreachesServer();
        }

        private void TickReceiptsServer(float dt)
        {
            TickGadgetsServer();
            if (!ReceiptMode.Value) return;

            TickPhotosServer();

            // Uploads: stay at the uplink, keep the photos, don't get hit.
            var finished = _uploadsFinished; var cancelled = _uploadsCancelled;
            finished.Clear(); cancelled.Clear();
            foreach (var pair in _uploads)
            {
                var who = pair.Key;
                if (who == null || !who.CanActServer || who.IsHidden.Value || who.CarriedReceipt.Value < 0 ||
                    who.Health.Value < pair.Value.health || who.ShookRemaining.Value > 0f ||
                    HorizontalDistance(who.transform.position, TipLine(pair.Value.tip)) > ReceiptRules.UploadRange + .4f)
                { cancelled.Add(who); continue; }
                float progress = (Time.time - pair.Value.started) / Mathf.Max(.1f, pair.Value.seconds);
                who.UploadProgress.Value = Mathf.Clamp01(progress);
                if (progress >= 1f) finished.Add(who);
            }
            foreach (var who in cancelled) { _uploads.Remove(who); if (who != null) who.UploadProgress.Value = 0f; }
            foreach (var who in finished) CompleteLeakServer(who);
            TickBurningTipLinesServer();

            ReleaseReceiptsServer();

            // Shredded receipts reappear somewhere new so the hunt never fully dead-ends.
            if (_shredRespawnAt.Count > 0)
            {
                var due = new List<int>();
                foreach (var pair in _shredRespawnAt) if (Time.time >= pair.Value) due.Add(pair.Key);
                var rng = new System.Random(Environment.TickCount);
                foreach (int index in due)
                {
                    _shredRespawnAt.Remove(index);
                    if (index >= Receipts.Count || Receipts[index].state != ReceiptState.Shredded) continue;
                    var slot = Receipts[index];
                    slot.state = ReceiptState.Available; slot.carrier = ulong.MaxValue;
                    slot.position = RandomReceiptPosition(new HashSet<int>(), rng);
                    Receipts[index] = slot;
                    Announce(AnnouncementKind.Info, $"Somebody kept a copy... the {ReceiptRules.ItemName(slot.item)} turned up again, {EvidenceWhere(slot.position)}.");
                }
            }

            TickReceiptPhoneRingsServer(Time.time);

            if (Raid.Value != RaidStage.None && !_tipOffAnnounced && DiddyKnowsGate)
            {
                _tipOffAnnounced = true;
                AnnounceSideRpc(true, AnnouncementKind.Raid, new FixedString512Bytes($"STOP THE GUESTS AT THE {ReceiptRules.GateSide(RaidGate.Value)} GATE!"));
            }
            if (Raid.Value == RaidStage.Incoming)
            {
                RaidFuse.Value = Mathf.Max(0f, RaidFuse.Value - dt);
                if (RaidFuse.Value <= 0f) OpenGateServer();
            }
            else if (Raid.Value == RaidStage.GateOpen)
            {
                // Hold at an open gate for ReceiptRules.EscapeSeconds (shown on the leak bar); stepping away, a hit or a
                // shout starts it over.
                foreach (var character in NetworkPlayerCharacter.MechanicsActors)
                {
                    if (!character.IsSpawned || !character.IsAlive.Value || character.Role.Value != PlayerRole.Survivor || character.IsHidden.Value || character.IsDealt)
                    {
                        if (_escaping.Remove(character)) character.UploadProgress.Value = 0f;
                        continue;
                    }
                    int through = -1;
                    for (int b = 0; b < BreachCount && through < 0; b++)
                        if (BreachOpen(b) && (HorizontalDistance(character.transform.position, BreachExit(b)) <= ReceiptRules.EscapeRadius ||
                            HorizontalDistance(character.transform.position, BreachGate(b)) <= ReceiptRules.EscapeRadius)) through = b;
                    bool atGate = through >= 0;
                    _escaping.TryGetValue(character, out var squeeze);
                    if (!atGate || character.ShookRemaining.Value > 0f || (squeeze.progress > 0f && character.Health.Value < squeeze.health))
                    {
                        if (_escaping.Remove(character)) character.UploadProgress.Value = 0f;
                        continue;
                    }
                    squeeze.progress += dt / ReceiptRules.EscapeSeconds; squeeze.health = character.Health.Value;
                    if (squeeze.progress < 1f) { _escaping[character] = squeeze; character.UploadProgress.Value = squeeze.progress; continue; }
                    _escaping.Remove(character); character.UploadProgress.Value = 0f;
                    EscapeServer(character, through);
                }
                TickFedsCordonServer(dt);
                TickSecondTeamServer(dt);
            }
            TickFedsSmokeServer();
        }

        private void TickReceiptPhoneRingsServer(float now)
        {
            if (Raid.Value != RaidStage.None) return;

            NetworkPlayerCharacter nextPhone = null;
            float earliestDue = float.PositiveInfinity;
            foreach (var character in NetworkPlayerCharacter.MechanicsActors)
            {
                if (!character.IsSpawned || !character.IsAlive.Value || character.CarriedReceipt.Value < 0 ||
                    character.IsRecoveryProxy.Value || character.IsDealt || character.Photos.Value <= 0 || _uploads.ContainsKey(character)) continue;
                if (!_nextRingAt.TryGetValue(character, out float due))
                {
                    _nextRingAt[character] = now + UnityEngine.Random.Range(ReceiptRules.FirstRingMinSeconds, ReceiptRules.FirstRingMaxSeconds);
                    continue;
                }
                // Choose the longest-waiting phone so a crowded group cannot drown out the same carrier every time.
                if (now < _nextPassiveRingAt || now < due || due >= earliestDue) continue;
                nextPhone = character;
                earliestDue = due;
            }

            if (nextPhone == null) return;
            _nextPassiveRingAt = now + ReceiptRules.PassiveRingGapSeconds;
            _nextRingAt[nextPhone] = now + UnityEngine.Random.Range(ReceiptRules.RepeatRingMinSeconds, ReceiptRules.RepeatRingMaxSeconds);
            PlayPhoneRingServer(nextPhone.transform.position, nextPhone.IsHidden.Value);
        }

        public void RingAtServer(Vector3 position)
        {
            if (IsServer) PlayPhoneRingServer(position, false);
        }

        private void PlayPhoneRingServer(Vector3 position, bool muffled)
        {
            float range = muffled ? ReceiptRules.MuffledRingRange : ReceiptRules.RingHearingRange;
            SoundClueRpc(SoundCue.Ringtone, position, RingRange(range), muffled ? .4f : .65f);
        }

        public void HiddenGuestFlinchedServer(Vector3 position)
        {
            if (IsServer) SoundClueRpc(SoundCue.HidingSpotPing, position, 18f, .65f);
        }

        private static float HorizontalDistance(Vector3 a, Vector3 b) { a.y = b.y = 0; return Vector3.Distance(a, b); }

        // ---------- Player actions ----------

        /// <summary>Can this player act on that evidence now: a guest photograph it (room on the phone), Diddy destroy it?</summary>
        public bool CanGrabReceipt(NetworkPlayerCharacter player, int index)
        {
            if (!ReceiptMode.Value || player == null || index < 0 || index >= Receipts.Count) return false;
            var slot = Receipts[index];
            if (slot.state != ReceiptState.Available || !player.IsAlive.Value || player.IsHidden.Value || player.IsDealt) return false;
            if (Phase.Value != MatchPhase.Playing || HorizontalDistance(player.transform.position, slot.position) > ReceiptRules.PickupRange) return false;
            if (player.Role.Value == PlayerRole.Hunter) return Raid.Value == RaidStage.None;
            return player.Role.Value == PlayerRole.Survivor && !player.IsTraitor.Value && Raid.Value == RaidStage.None &&
                   player.Photos.Value < ReceiptRules.MaxPhotos && !_photoTaking.ContainsKey(player) && !_uploads.ContainsKey(player);
        }

        /// <summary>Is a guest photographing a piece of evidence right now?</summary>
        public bool IsPhotographing(NetworkPlayerCharacter player) => player != null && _photoTaking.ContainsKey(player);

        public void InteractReceiptServer(NetworkPlayerCharacter player, int index)
        {
            if (!IsServer || !player.CanActServer || !CanGrabReceipt(player, index)) return;
            var slot = Receipts[index];
            if (player.Role.Value == PlayerRole.Hunter)
            {
                slot.state = ReceiptState.Shredded; slot.carrier = ulong.MaxValue;
                Receipts[index] = slot;
                _shredRespawnAt[index] = Time.time + ReceiptRules.ShredRespawnSeconds;
                _shredCount++;
                NoteDareShredServer(player);
                PlaySoundRpc(SoundCue.Shred, slot.position);
                player.PresentInteractionServer(InteractionKind.Shred);
                Announce(AnnouncementKind.Shred, $"DIDDY DESTROYED THE EVIDENCE: {ReceiptRules.ItemName(slot.item)}.");
                return;
            }
            // A guest lines up a photo: it takes ReceiptRules.PhotoSeconds close to the evidence (TickPhotosServer).
            _photoTaking[player] = (index, Time.time, player.Health.Value);
            player.PhotoProgress.Value = .01f;
        }

        /// <summary>Server: take the photo at once (tests and tools; players and bots go through InteractReceiptServer).</summary>
        public void PhotographNowServer(NetworkPlayerCharacter player, int index)
        {
            if (!IsServer || player == null || player.Role.Value != PlayerRole.Survivor || !CanGrabReceipt(player, index)) return;
            CompletePhotoServer(player, index);
        }

        public void CancelPhotoServer(NetworkPlayerCharacter player)
        {
            if (player == null) return;
            if (_photoTaking.Remove(player) || player.PhotoProgress.Value != 0f) player.PhotoProgress.Value = 0f;
        }

        // Lining up a photo: stay close, keep your feet, don't get hit or shouted at, and nobody else snaps it first.
        private void TickPhotosServer()
        {
            if (_photoTaking.Count == 0) return;
            var done = _photosDone; var spoiled = _photosSpoiled;
            done.Clear(); spoiled.Clear();
            foreach (var pair in _photoTaking)
            {
                var who = pair.Key; var (index, started, health) = pair.Value;
                if (who == null || !who.CanActServer || who.IsHidden.Value || who.IsDealt || who.Health.Value < health || who.ShookRemaining.Value > 0f ||
                    index >= Receipts.Count || Receipts[index].state != ReceiptState.Available || Raid.Value != RaidStage.None ||
                    who.Photos.Value >= ReceiptRules.MaxPhotos ||
                    HorizontalDistance(who.transform.position, Receipts[index].position) > ReceiptRules.PickupRange + .4f)
                { spoiled.Add(who); continue; }
                float progress = (Time.time - started) / ReceiptRules.PhotoSeconds;
                who.PhotoProgress.Value = Mathf.Clamp(progress, .01f, 1f);
                if (progress >= 1f) done.Add(who);
            }
            foreach (var who in spoiled) CancelPhotoServer(who);
            foreach (var who in done)
                if (_photoTaking.TryGetValue(who, out var taking)) { CancelPhotoServer(who); CompletePhotoServer(who, taking.index); }
        }

        // Snap: the photo is on the phone, the evidence stays where it is (spent), and the flash goes off for all to see.
        private void CompletePhotoServer(NetworkPlayerCharacter player, int index)
        {
            // Several photo timers can finish in one frame. Claim only evidence that is still available now.
            if (!IsServer || player == null || !player.IsSpawned || index < 0 || index >= Receipts.Count ||
                Receipts[index].state != ReceiptState.Available || player.Photos.Value >= ReceiptRules.MaxPhotos) return;
            var slot = Receipts[index];
            slot.state = ReceiptState.Carried; slot.carrier = player.NetworkObjectId;
            Receipts[index] = slot;
            player.Photos.Value = Mathf.Min(ReceiptRules.MaxPhotos, player.Photos.Value + 1);
            player.CarriedReceipt.Value = index;
            Vector3 flash = player.transform.position + Vector3.up * 1.4f + player.transform.forward * .35f;
            PhotoFlashRpc(flash);
            PhotoFlashServer?.Invoke(flash);
            SessionController.Instance?.WriteTelemetry($"PHOTO_TAKEN by={player.PlayerNameNet.Value} item={ReceiptRules.ItemName(slot.item)} photos={player.Photos.Value}");
        }

        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        private void PhotoFlashRpc(Vector3 at)
        {
            AudioManager.Instance?.Play3D(SoundCue.CameraFlash, at, 30f, .8f);
            PhotoFlashed?.Invoke(at);
        }

        public bool CanUseTipLine(NetworkPlayerCharacter player, int tip)
        {
            return ReceiptMode.Value && player != null && player.Role.Value == PlayerRole.Survivor && player.IsAlive.Value &&
                   !player.IsHidden.Value && !player.IsDealt && player.Photos.Value > 0 && Raid.Value == RaidStage.None && !_photoTaking.ContainsKey(player) &&
                   Phase.Value == MatchPhase.Playing && !_burning.ContainsKey(tip) &&
                   HorizontalDistance(player.transform.position, TipLine(tip)) <= ReceiptRules.UploadRange;
        }

        public bool IsUploading(NetworkPlayerCharacter player) => player != null && _uploads.ContainsKey(player);

        public void BeginUploadServer(NetworkPlayerCharacter player, int tip)
        {
            if (!IsServer || !player.CanActServer || !CanUseTipLine(player, tip) || _uploads.ContainsKey(player)) return;
            // Every photo on the phone goes in one send, and more of them take longer (ReceiptRules.UploadSecondsFor).
            _uploads[player] = (tip, Time.time, player.Health.Value, ReceiptRules.UploadSecondsFor(player.Photos.Value));
            player.UploadProgress.Value = 0.01f;
            PlaySoundRpc(SoundCue.Dial, TipLine(tip));
        }

        public void CancelUploadServer(NetworkPlayerCharacter player)
        {
            if (player == null) return;
            if (_uploads.Remove(player)) player.UploadProgress.Value = 0f;
        }

        private void CompleteLeakServer(NetworkPlayerCharacter player)
        {
            int usedTip = _uploads.TryGetValue(player, out var upload) ? upload.tip : -1;
            Vector3 phone = usedTip >= 0 ? TipLine(usedTip) : player.transform.position;
            _uploads.Remove(player);
            _nextRingAt.Remove(player);
            player.UploadProgress.Value = 0f;
            player.CarriedReceipt.Value = -1;
            player.Photos.Value = 0;
            // Every photo on this guest's phone goes through.
            int sent = 0; string firstItem = null;
            for (int i = 0; i < Receipts.Count; i++)
            {
                var slot = Receipts[i];
                if (slot.state != ReceiptState.Carried || slot.carrier != player.NetworkObjectId) continue;
                slot.state = ReceiptState.Leaked; slot.carrier = ulong.MaxValue;
                Receipts[i] = slot;
                firstItem ??= ReceiptRules.ItemName(slot.item);
                sent++;
            }
            if (sent == 0) return;
            int before = ReceiptsLeaked.Value;
            ReceiptsLeaked.Value = before + sent;
            int required = ReceiptsRequired.Value;
            LeakHeard?.Invoke(phone);
            Announce(AnnouncementKind.Leak, ReceiptRules.SentLine(player.PlayerNameNet.Value.ToString(), sent, firstItem, ReceiptsLeaked.Value, required));
            PlaySoundRpc(SoundCue.Leak, player.transform.position);
            for (int i = 0; i < sent; i++) CountLeakServer(player);
            // Diddy gets a "STARLINK JUST USED" marker on the Starlink that was just used.
            SnitchSpottedRpc(phone);
            if (before < required - 1 && ReceiptsLeaked.Value == required - 1)
            {
                foreach (var c in FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None))
                    if (c.Role.Value == PlayerRole.Hunter) c.ShoutCooldown.Value = 0f;
            }
            SessionController.Instance?.WriteTelemetry($"RECEIPT_LEAKED by={player.PlayerNameNet.Value} photos={sent} total={ReceiptsLeaked.Value}/{required}");
            if (ReceiptsLeaked.Value >= required && Raid.Value == RaidStage.None) StartRaidServer();
            else if (usedTip >= 0) BurnTipLineServer(usedTip, player.transform.position);
        }

        // A Starlink that has taken an upload moves somewhere else, but not out from under a teammate still uploading at it:
        // it waits until they are done (and takes no new uploads meanwhile). Two guests at one Starlink used to lose the
        // second upload the moment the first went through (a bench match: the Starlink jumped 150 m across Cristal Lake).
        private readonly Dictionary<int, Vector3> _burning = new Dictionary<int, Vector3>();

        /// <summary>Has this Starlink taken an upload and is only waiting for the ones still running there before it moves?</summary>
        public bool TipLineBurning(int tip) => _burning.ContainsKey(tip);

        private bool UploadRunningAt(int tip)
        {
            foreach (var pair in _uploads) if (pair.Key != null && pair.Value.tip == tip) return true;
            return false;
        }

        private void BurnTipLineServer(int tip, Vector3 caller)
        {
            if (UploadRunningAt(tip)) { _burning[tip] = caller; return; }
            _burning.Remove(tip);
            MoveTipLineServer(tip, caller);
        }

        private readonly List<int> _burnt = new List<int>();
        private void TickBurningTipLinesServer()
        {
            if (_burning.Count == 0) return;
            _burnt.Clear();
            foreach (var pair in _burning) if (!UploadRunningAt(pair.Key)) _burnt.Add(pair.Key);
            foreach (int tip in _burnt)
            {
                Vector3 caller = _burning[tip]; _burning.Remove(tip);
                if (Raid.Value == RaidStage.None) MoveTipLineServer(tip, caller);
            }
        }

        /// <summary>
        /// Server: this guest's unsent photos are gone (Diddy downed them and smashed the phone, or they left). The evidence
        /// never moved, so it lights back up where it stands for anyone to photograph again.
        /// </summary>
        public void SmashPhoneServer(NetworkPlayerCharacter player, bool smashed = true)
        {
            if (!IsServer || player == null) return;
            CancelUploadServer(player); CancelPhotoServer(player);
            int lost = player.Photos.Value;
            player.CarriedReceipt.Value = -1;
            player.Photos.Value = 0;
            _nextRingAt.Remove(player);
            if (Receipts == null) return;
            for (int i = 0; i < Receipts.Count; i++)
            {
                var slot = Receipts[i];
                if (slot.state != ReceiptState.Carried || slot.carrier != player.NetworkObjectId) continue;
                slot.state = ReceiptState.Available; slot.carrier = ulong.MaxValue;
                Receipts[i] = slot;
            }
            if (lost <= 0 || !smashed || Raid.Value != RaidStage.None || Phase.Value != MatchPhase.Playing) return;
            PlaySoundRpc(SoundCue.Shred, player.transform.position);
            Announce(AnnouncementKind.Shred, $"DIDDY SMASHED {player.PlayerNameNet.Value}'S PHONE! {lost} PHOTO{(lost == 1 ? "" : "S")} LOST.");
        }

        // A guest whose avatar despawns (disconnect, kick) must not take photos along: the evidence would stay spent by an
        // object that no longer exists. Leaves the departing avatar's variables alone.
        public void ReleaseDepartingCarrierServer(NetworkPlayerCharacter player)
        {
            if (!IsServer || !IsSpawned || player == null || NetworkManager == null || NetworkManager.ShutdownInProgress) return;
            _uploads.Remove(player); _photoTaking.Remove(player); _nextRingAt.Remove(player);
            if (Receipts == null || Phase.Value != MatchPhase.Playing || Raid.Value != RaidStage.None) return;
            int lost = 0;
            for (int i = 0; i < Receipts.Count; i++)
            {
                var slot = Receipts[i];
                if (slot.state != ReceiptState.Carried || slot.carrier != player.NetworkObjectId) continue;
                slot.state = ReceiptState.Available; slot.carrier = ulong.MaxValue;
                Receipts[i] = slot;
                lost++;
            }
            if (lost > 0) Announce(AnnouncementKind.Info, $"{player.PlayerNameNet.Value}'S PHOTOS WERE LOST. THE EVIDENCE IS STILL OUT THERE.");
        }

        // ---------- Raid + escape ----------

        private void StartRaidServer()
        {
            // The Feds hit a gate a safe distance from everyone (ReceiptRules.PickRaidGate). The guests hear which at once;
            // Diddy only that it's on, until he's tipped off DiddyTipOffSeconds later.
            var players = new List<Vector3>();
            foreach (var c in NetworkPlayerCharacter.MechanicsActors)
                if (c != null && c.IsSpawned && c.IsAlive.Value && !c.HasEscaped.Value) players.Add(c.transform.position);
            int pick = ReceiptRules.PickRaidGate(_gates, players, UnityEngine.Random.value);
            Vector3 gate = _gates[Mathf.Max(0, pick)];
            ClearBreachesServer();
            RaidGate.Value = gate;
            RaidTipOffAt.Value = (NetworkManager != null ? MatchClock.Now(NetworkManager) : Time.timeAsDouble) + ReceiptRules.DiddyTipOffSeconds;
            _tipOffAnnounced = false;
            RaidFuse.Value = ReceiptRules.RaidFuseSeconds;
            Raid.Value = RaidStage.Incoming;
            // The round clock must not run out while the fuse burns: evidence sent in the last seconds of round three would
            // otherwise end the match before the gate it earned ever opened (OpenGateServer resets the clock).
            float fuseClock = ReceiptRules.RaidFuseSeconds + 1f;
            if (PhaseTimer.Value < fuseClock) PhaseTimer.Value = fuseClock;
            // The evidence is in; phones stop buzzing so everyone can just run.
            foreach (var c in FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None))
            { CancelUploadServer(c); CancelPhotoServer(c); c.CarriedReceipt.Value = -1; c.Photos.Value = 0; }
            string side = ReceiptRules.GateSide(gate);
            AnnounceSideRpc(false, AnnouncementKind.Raid, new FixedString512Bytes($"THE EVIDENCE IS IN! {side} GATE OPENS IN {ReceiptRules.RaidFuseSeconds:0}s."));
            AnnounceSideRpc(true, AnnouncementKind.Raid, new FixedString512Bytes($"A GATE IS OPENING! LOCATION REVEALED IN {ReceiptRules.DiddyTipOffSeconds:0}s."));
            SessionController.Instance?.WriteTelemetry($"RAID_INCOMING gate={gate}");
        }

        private void OpenGateServer()
        {
            Raid.Value = RaidStage.GateOpen;
            CurrentRound.Value = RoundStage.Round3;
            PhaseTimer.Value = ReceiptRules.RaidEscapeWindowSeconds; // The raid is the finale: two minutes to get out.
            PlaySoundRpc(SoundCue.Explosion, RaidGate.Value);
            AnnounceSideRpc(false, AnnouncementKind.Raid, new FixedString512Bytes($"{ReceiptRules.GateSide(RaidGate.Value)} GATE OPEN! GET OUT!"));
            // Diddy still learns the location only when his existing reveal delay expires.
            AnnounceSideRpc(true, AnnouncementKind.Raid, new FixedString512Bytes("A GATE IS OPEN! STOP THE GUESTS!"));
            SessionController.Instance?.WriteTelemetry("RAID_GATE_OPEN");
        }

        private void EscapeServer(NetworkPlayerCharacter survivor, int breach)
        {
            // Diddy's traitor isn't going anywhere.
            if (survivor.IsTraitor.Value) return;
            Vector3 gate = BreachGate(breach);
            survivor.MarkEscapedServer(gate - BreachExit(breach) + gate);
            EscapedCount.Value++;
            Announce(AnnouncementKind.Escape, $"{survivor.PlayerNameNet.Value} ESCAPED! {EscapedCount.Value}/{EscapesNeededToWin} NEEDED FOR THE GUESTS TO WIN.");
            SyncPlayerStatsServer(survivor);
            SessionController.Instance?.WriteTelemetry($"SURVIVOR_ESCAPED name={survivor.PlayerNameNet.Value} total={EscapedCount.Value}");
            // The guests have the win: whoever is still inside gets a last call instead of the rest of the escape window.
            if (GuestsGotOut && PhaseTimer.Value > ReceiptRules.LastCallSeconds && LivingGuestsInsideServer() > 0)
            {
                PhaseTimer.Value = ReceiptRules.LastCallSeconds;
                Announce(AnnouncementKind.Raid, $"GUESTS WIN! {ReceiptRules.LastCallSeconds:0}s FOR ANYONE STILL INSIDE TO ESCAPE.");
            }
            EvaluateMatchContinuationServer();
        }

        private int LivingGuestsInsideServer()
        {
            int inside = 0;
            foreach (var c in NetworkPlayerCharacter.MechanicsActors)
                if (c.IsSpawned && c.IsLoyalGuest && c.IsAlive.Value && !c.HasEscaped.Value) inside++;
            return inside;
        }

        private void AnnounceEliminationServer(NetworkPlayerCharacter victim)
        {
            SmashPhoneServer(victim);
            string line = _signingLine ?? string.Format(ReceiptRules.Pick(ReceiptRules.EliminationLines, _announceSeed++), victim.PlayerNameNet.Value.ToString());
            _signingLine = null;
            Announce(AnnouncementKind.Elimination, line);
        }

        // The roster asks for every eliminated player every frame, on every peer: no scene search.
        public bool IsEscaped(ulong sessionClientId)
        {
            foreach (var c in NetworkPlayerCharacter.MechanicsActors)
                if (c.SessionClientId == sessionClientId) return c.HasEscaped.Value;
            return false;
        }

        /// <summary>Bot helper: where a survivor bot should be heading for the objective right now.</summary>
        public bool TryGetSurvivorGoal(NetworkPlayerCharacter bot, out Vector3 goal, out int receiptIndex, out int tipIndex)
        {
            goal = Vector3.zero; receiptIndex = -1; tipIndex = -1;
            if (!ReceiptMode.Value || bot == null || Phase.Value != MatchPhase.Playing) return false;
            // The raid: the way out this guest beats Diddy to (ExitFor); before any gate is open, wait back from it.
            int exit = ExitFor(bot);
            if (exit >= 0)
            {
                goal = BreachOpen(exit) ? BreachExit(exit) : BreachGate(exit) + (BreachExit(exit) - BreachGate(exit)) * 3f;
                return true;
            }
            float best = float.PositiveInfinity;
            for (int i = 0; i < Receipts.Count; i++)
            {
                if (Receipts[i].state != ReceiptState.Available) continue;
                float d = HorizontalDistance(bot.transform.position, Receipts[i].position);
                if (d < best) { best = d; receiptIndex = i; goal = Receipts[i].position; }
            }
            if (bot.Photos.Value > 0)
            {
                tipIndex = HorizontalDistance(bot.transform.position, TipLineA.Value) <= HorizontalDistance(bot.transform.position, TipLineB.Value) ? 0 : 1;
                // A second photo close by and well short of the uplink is worth the nerves; otherwise go and send.
                if (receiptIndex >= 0 && ReceiptRules.AnotherPhotoFirst(bot.Photos.Value, best, HorizontalDistance(bot.transform.position, TipLine(tipIndex))))
                { tipIndex = -1; return true; }
                // Stand at the uplink's open side, not inside its collider.
                receiptIndex = -1; goal = TipLineFront(tipIndex); return true;
            }
            return receiptIndex >= 0;
        }

        // ---------- Presentation RPCs ----------

        private void Announce(AnnouncementKind kind, string text)
        {
            if (text.Length > 200) text = text.Substring(0, 200);
            AnnounceRpc(kind, new FixedString512Bytes(text));
        }

        /// <summary>An announcement for one side only: Diddy (forDiddy) or everyone else.</summary>
        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        private void AnnounceSideRpc(bool forDiddy, AnnouncementKind kind, FixedString512Bytes text)
        {
            var local = NetworkPlayerCharacter.LocalPlayer;
            if (local == null || (local.Role.Value == PlayerRole.Hunter) != forDiddy) return;
            if (kind == AnnouncementKind.Raid) AudioManager.Instance?.Play2D(SoundCue.Siren, .8f);
            Announced?.Invoke(kind, text.ToString());
        }

        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        private void AnnounceRpc(AnnouncementKind kind, FixedString512Bytes text)
        {
            if (AudioManager.Instance != null)
            {
                if (kind == AnnouncementKind.Raid) AudioManager.Instance.Play2D(SoundCue.Siren, .8f);
                else if (kind == AnnouncementKind.Escape || kind == AnnouncementKind.Leak) AudioManager.Instance.Play2D(SoundCue.Leak, .55f);
            }
            Announced?.Invoke(kind, text.ToString());
        }

        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        private void SoundClueRpc(SoundCue cue, Vector3 position, float range, float volume)
        {
            AudioManager.Instance?.Play3D(cue, position, range, volume);
            RingHeard?.Invoke(position, range);
        }

        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        private void PlaySoundRpc(SoundCue cue, Vector3 position)
        {
            AudioManager.Instance?.Play3D(cue, position, 30f);
        }

        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        public void ShoutRpc(Vector3 position, int lineIndex)
        {
            // Diddy's recorded shouts (his Shout voice line, sent with this) take over from the built-in sound.
            if (VoiceBank.Count(VoiceSpeaker.Diddy, null, VoiceLine.Shout) == 0) AudioManager.Instance?.Play3D(SoundCue.Shout, position, 32f, 1f);
            ShoutHeard?.Invoke(position, ReceiptRules.Pick(ReceiptRules.ShoutLines, lineIndex));
        }
    }
}
