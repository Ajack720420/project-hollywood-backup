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
    public enum RaidStage : byte { None = 0, Incoming = 1, GateOpen = 2 }
    public enum AnnouncementKind : byte { Info = 0, Leak = 1, Elimination = 2, Escape = 3, Raid = 4, Shred = 5, Stun = 6, Dare = 7, Deal = 8, Event = 9, Clock = 10 }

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
    /// "Leak the Receipts" objective layer. Only active on maps with a locked perimeter gate and
    /// house markers (DetroitNeighborhood); other maps keep the classic survive-the-timer rules.
    /// All decisions are host-authoritative; peers render from the replicated state.
    /// </summary>
    public partial class MatchStateNetwork
    {
        public static event Action<AnnouncementKind, string> Announced;
        /// <summary>A burner rang at this spot, audible this far (muffled inside a closet).</summary>
        public static event Action<Vector3, float> RingHeard;
        /// <summary>Server: a receipt was just leaked at this payphone (the whole block hears the call go through).</summary>
        public static event Action<Vector3> LeakHeard;
        public static event Action<Vector3, string> ShoutHeard;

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
        public NetworkVariable<Vector3> TipLineA = new NetworkVariable<Vector3>(Vector3.zero,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public NetworkVariable<Vector3> TipLineB = new NetworkVariable<Vector3>(Vector3.zero,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        // How many guests started the match: half of them must escape for the guests to win (ReceiptRules.GuestsGotOut).
        public int GuestsAtStart { get; private set; }
        public bool GuestsGotOut => ReceiptRules.GuestsGotOut(EscapedCount.Value, GuestsAtStart);

        public NetworkVariable<int> EscapedCount = new NetworkVariable<int>(0,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public NetworkList<ReceiptSlot> Receipts;

        private readonly Dictionary<NetworkPlayerCharacter, (int tip, float started, int health)> _uploads =
            new Dictionary<NetworkPlayerCharacter, (int, float, int)>();
        private readonly Dictionary<int, float> _shredRespawnAt = new Dictionary<int, float>();
        private readonly Dictionary<NetworkPlayerCharacter, float> _nextRingAt = new Dictionary<NetworkPlayerCharacter, float>();
        private List<Vector3> _receiptSpots;
        private Vector3[] _gates;
        private int _announceSeed;

        public Vector3 TipLine(int index) => index == 0 ? TipLineA.Value : TipLineB.Value;
        public bool RaidGateOpen => ReceiptMode.Value && Raid.Value == RaidStage.GateOpen;

        /// <summary>Standing point just inside the opened gate, where guests count as escaped.</summary>
        public Vector3 EscapePoint
        {
            get
            {
                Vector3 gate = RaidGate.Value; Vector3 inward = -gate; inward.y = 0;
                return gate + (inward.sqrMagnitude > .01f ? inward.normalized : Vector3.zero) * 2.5f;
            }
        }

        private void InitReceipts()
        {
            Receipts = new NetworkList<ReceiptSlot>();
            Gadgets = new NetworkList<GadgetSlot>();
            Barricades = new NetworkList<BarricadeSlot>();
            EscapeWindows = new NetworkList<EscapeWindowSlot>();
        }

        private void EnsureReceiptPresenter()
        {
            if (FindFirstObjectByType<ReceiptWorldPresenter>() == null)
            {
                var presenter = new GameObject("ReceiptWorldPresenter");
                presenter.AddComponent<ReceiptWorldPresenter>();
                presenter.AddComponent<GadgetWorldPresenter>();
                presenter.AddComponent<DealWorldPresenter>();
                presenter.AddComponent<BarricadeWorldPresenter>();
                presenter.AddComponent<EscapeWindowPresenter>();
                presenter.AddComponent<DoorBracePresenter>();
                presenter.AddComponent<DealCarryPresenter>();
                presenter.AddComponent<HeadLookPresenter>();
                presenter.AddComponent<CoverShadePresenter>();
                presenter.AddComponent<ShadesPresenter>();
                presenter.AddComponent<PartyEventPresenter>();
                presenter.AddComponent<ProjectHollywood.UI.MatchMomentsHud>();
                presenter.AddComponent<ProjectHollywood.UI.MinimapHud>();
            }
        }

        // ---------- Map discovery ----------

        // ---------- Random starts ----------

        private readonly List<Vector3> _guestStarts = new List<Vector3>();
        private List<Vector3> _startPool;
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
            foreach (var mark in marks)
            {
                if (!NavMesh.SamplePosition(mark, out var hit, 1.5f, NavMesh.AllAreas) || Mathf.Abs(hit.position.y - mark.y) > .8f) continue;
                bool crowded = false;
                foreach (var p in _startPool) if (Vector3.Distance(p, hit.position) < 4f) { crowded = true; break; }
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
            if (!StartPlanner.Plan(pool, guests, new System.Random(Environment.TickCount), out var picks, out int diddy)) return false;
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

        // Away from the guest spawns and the payphones (ReceiptRules.FarEnough), relaxing the gaps only if the map can't
        // honour them.
        private Vector3 RandomReceiptPosition(HashSet<int> usedSpots, System.Random rng)
        {
            // Keep receipts away from where the guests actually started this match (or the fixed spawns).
            var starts = new List<Vector3>(_guestStarts);
            if (starts.Count == 0 && survivorSpawnPoints != null) foreach (var spawn in survivorSpawnPoints) if (spawn) starts.Add(spawn.position);
            foreach (float strictness in new[] { 1f, .6f })
            {
                var eligible = new List<int>();
                for (int i = 0; i < _receiptSpots.Count; i++)
                    if (ReceiptRules.FarEnough(_receiptSpots[i], starts, TipLineA.Value, TipLineB.Value, strictness)) eligible.Add(i);
                if (eligible.Count > 0 && TrySpotPosition(_receiptSpots, eligible, usedSpots, rng,
                        p => ReceiptRules.FarEnough(p, starts, TipLineA.Value, TipLineB.Value, strictness), out var position))
                    return position;
            }
            return RandomSpotPosition(_receiptSpots, usedSpots, rng);
        }

        private Vector3 RandomSpotPosition(List<Vector3> spots, HashSet<int> usedSpots, System.Random rng) =>
            TrySpotPosition(spots, null, usedSpots, rng, null, out var position) ? position : spots[rng.Next(spots.Count)];

        private bool TrySpotPosition(List<Vector3> spots, List<int> eligible, HashSet<int> usedSpots, System.Random rng,
            Func<Vector3, bool> accept, out Vector3 position)
        {
            position = default;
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
                for (int i = 0; i < Receipts.Count && !crowded; i++)
                    if (Receipts[i].state == ReceiptState.Available && Vector3.Distance(Receipts[i].position, hit.position) < 6f) crowded = true;
                for (int i = 0; i < Gadgets.Count && !crowded; i++)
                    if (Gadgets[i].available && Vector3.Distance(Gadgets[i].position, hit.position) < 3f) crowded = true;
                if (!crowded && NearBarricade(hit.position, 1.2f)) crowded = true;
                if (crowded) continue;
                usedSpots.Add(spot);
                position = hit.position;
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

        private float _receiptsBeganAt;

        // Hidden receipts turn up one at a time on ReceiptRules' schedule, each somewhere new and away from the phones.
        private void ReleaseReceiptsServer()
        {
            if (Raid.Value != RaidStage.None) return;
            int released = 0;
            for (int i = 0; i < Receipts.Count; i++) if (Receipts[i].state != ReceiptState.Hidden) released++;
            if (released >= ReceiptRules.ReleasedBy(Time.time - _receiptsBeganAt, Receipts.Count)) return;
            for (int i = 0; i < Receipts.Count; i++)
            {
                if (Receipts[i].state != ReceiptState.Hidden) continue;
                var slot = Receipts[i];
                slot.state = ReceiptState.Available;
                slot.position = RandomReceiptPosition(new HashSet<int>(), new System.Random(Environment.TickCount + i));
                Receipts[i] = slot;
                Announce(AnnouncementKind.Info, $"Word is the {ReceiptRules.ItemName(slot.item)} just turned up somewhere on the block.");
                return;
            }
        }

        private void BeginReceiptsServer()
        {
            ClearReceiptsServer();
            BotNavigationWorld.EnsureReady();
            // Barricades first, so gadgets and receipts are never placed inside one or where one will fall.
            SpawnBarricadesServer();
            SpawnEscapeWindowsServer();
            SpawnGadgetsServer();
            if (!DiscoverReceiptMapServer()) { ReceiptMode.Value = false; return; }

            int survivors = 0;
            foreach (var p in Players) if (p.role == PlayerRole.Survivor) survivors++;
            int required = ReceiptRules.Required(survivors);
            GuestsAtStart = survivors;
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
                    position = i < released ? RandomReceiptPosition(used, rng) : Vector3.zero
                });
            }
            _receiptsBeganAt = Time.time;

            ReceiptsRequired.Value = required;
            ReceiptMode.Value = true;
            BeginDealServer();
            Announce(AnnouncementKind.Info, $"DIDDY LOCKED THE GATES. FIND {required} RECEIPTS AND LEAK THEM TO THE FEDS!");
            SessionController.Instance?.WriteTelemetry($"RECEIPTS_BEGIN required={required} spawned={Receipts.Count} gates={_gates.Length}");
        }

        private float _gateCampTime;

        // Diddy parked on the open gate: after ReceiptRules.FedsCampSeconds the Feds tase him, a window for the guests.
        private void TickFedsCordonServer(float dt)
        {
            foreach (var hunter in NetworkPlayerCharacter.MechanicsActors)
            {
                if (!hunter.IsSpawned || !hunter.IsAlive.Value || hunter.Role.Value != PlayerRole.Hunter || hunter.IsStunned.Value) continue;
                bool camping = HorizontalDistance(hunter.transform.position, RaidGate.Value) <= ReceiptRules.FedsCampRadius ||
                    HorizontalDistance(hunter.transform.position, EscapePoint) <= ReceiptRules.FedsCampRadius;
                _gateCampTime = camping ? _gateCampTime + dt : Mathf.Max(0f, _gateCampTime - dt);
                if (_gateCampTime < ReceiptRules.FedsCampSeconds) continue;
                _gateCampTime = 0f;
                hunter.ApplyStunServer(ReceiptRules.FedsTaseSeconds);
                Announce(AnnouncementKind.Raid, "THE FEDS TASED DIDDY AT THE GATE. GO, GO, GO!");
                SessionController.Instance?.WriteTelemetry("FEDS_TASED_DIDDY");
            }
        }

        private struct Squeeze { public float progress; public int health; }
        // TickReceiptsServer's per-frame bookkeeping, kept rather than made anew every frame.
        private readonly List<NetworkPlayerCharacter> _uploadsFinished = new List<NetworkPlayerCharacter>(4), _uploadsCancelled = new List<NetworkPlayerCharacter>(4);
        private readonly Dictionary<NetworkPlayerCharacter, Squeeze> _escaping = new Dictionary<NetworkPlayerCharacter, Squeeze>();

        private void ClearReceiptsServer()
        {
            _uploads.Clear(); _escaping.Clear(); _gateCampTime = 0f; _shredRespawnAt.Clear(); _nextRingAt.Clear();
            ClearGadgetsServer();
            ClearBarricadesServer();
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
        }

        private void TickReceiptsServer(float dt)
        {
            TickGadgetsServer();
            if (!ReceiptMode.Value) return;

            // Uploads: stay near the phone, keep the receipt, don't get hit.
            var finished = _uploadsFinished; var cancelled = _uploadsCancelled;
            finished.Clear(); cancelled.Clear();
            foreach (var pair in _uploads)
            {
                var who = pair.Key;
                if (who == null || !who.CanActServer || who.IsHidden.Value || who.CarriedReceipt.Value < 0 ||
                    who.Health.Value < pair.Value.health || who.ShookRemaining.Value > 0f ||
                    HorizontalDistance(who.transform.position, TipLine(pair.Value.tip)) > ReceiptRules.UploadRange + .4f)
                { cancelled.Add(who); continue; }
                float progress = (Time.time - pair.Value.started) / ReceiptRules.UploadSeconds;
                who.UploadProgress.Value = Mathf.Clamp01(progress);
                if (progress >= 1f) finished.Add(who);
            }
            foreach (var who in cancelled) { _uploads.Remove(who); if (who != null) who.UploadProgress.Value = 0f; }
            foreach (var who in finished) CompleteLeakServer(who);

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
                    Announce(AnnouncementKind.Info, $"Somebody kept a copy... the {ReceiptRules.ItemName(slot.item)} turned up again.");
                }
            }

            // Burner phones ring: the carrier is loud and Diddy can hear it.
            foreach (var character in NetworkPlayerCharacter.MechanicsActors)
            {
                if (!character.IsSpawned || !character.IsAlive.Value || character.CarriedReceipt.Value < 0) continue;
                if (!_nextRingAt.TryGetValue(character, out float at)) { _nextRingAt[character] = Time.time + 2.5f; continue; }
                if (Time.time < at) continue;
                _nextRingAt[character] = Time.time + ReceiptRules.RingInterval + UnityEngine.Random.Range(-1.2f, 1.2f);
                // Hiding muffles it, but a closet that rings when he's close by is a dead giveaway.
                RingRpc(character.transform.position, RingRange(character.IsHidden.Value ? ReceiptRules.MuffledRingRange : ReceiptRules.RingHearingRange));
            }

            if (Raid.Value == RaidStage.Incoming)
            {
                RaidFuse.Value = Mathf.Max(0f, RaidFuse.Value - dt);
                if (RaidFuse.Value <= 0f) OpenGateServer();
            }
            else if (Raid.Value == RaidStage.GateOpen)
            {
                // Hold at the gate for ReceiptRules.EscapeSeconds (shown on the leak bar); stepping away, a hit or a shout
                // starts it over.
                Vector3 escape = EscapePoint;
                foreach (var character in NetworkPlayerCharacter.MechanicsActors)
                {
                    if (!character.IsSpawned || !character.IsAlive.Value || character.Role.Value != PlayerRole.Survivor || character.IsHidden.Value || character.IsDealt)
                    {
                        if (_escaping.Remove(character)) character.UploadProgress.Value = 0f;
                        continue;
                    }
                    bool atGate = HorizontalDistance(character.transform.position, escape) <= ReceiptRules.EscapeRadius ||
                        HorizontalDistance(character.transform.position, RaidGate.Value) <= ReceiptRules.EscapeRadius;
                    _escaping.TryGetValue(character, out var squeeze);
                    if (!atGate || character.ShookRemaining.Value > 0f || (squeeze.progress > 0f && character.Health.Value < squeeze.health))
                    {
                        if (_escaping.Remove(character)) character.UploadProgress.Value = 0f;
                        continue;
                    }
                    squeeze.progress += dt / ReceiptRules.EscapeSeconds; squeeze.health = character.Health.Value;
                    if (squeeze.progress < 1f) { _escaping[character] = squeeze; character.UploadProgress.Value = squeeze.progress; continue; }
                    _escaping.Remove(character); character.UploadProgress.Value = 0f;
                    EscapeServer(character);
                }
                TickFedsCordonServer(dt);
            }
        }

        public void RingAtServer(Vector3 position) { if (IsServer) RingRpc(position, RingRange(ReceiptRules.RingHearingRange)); }

        private static float HorizontalDistance(Vector3 a, Vector3 b) { a.y = b.y = 0; return Vector3.Distance(a, b); }

        // ---------- Player actions ----------

        public bool CanGrabReceipt(NetworkPlayerCharacter player, int index)
        {
            if (!ReceiptMode.Value || player == null || index < 0 || index >= Receipts.Count) return false;
            var slot = Receipts[index];
            if (slot.state != ReceiptState.Available || !player.IsAlive.Value || player.IsHidden.Value || player.IsDealt) return false;
            if (Phase.Value != MatchPhase.Playing || HorizontalDistance(player.transform.position, slot.position) > ReceiptRules.PickupRange) return false;
            if (player.Role.Value == PlayerRole.Hunter) return Raid.Value == RaidStage.None;
            return player.Role.Value == PlayerRole.Survivor && player.CarriedReceipt.Value < 0;
        }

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
                Announce(AnnouncementKind.Shred, $"DIDDY SHREDDED THE {ReceiptRules.ItemName(slot.item)}. Nothing to see here.");
                return;
            }
            slot.state = ReceiptState.Carried; slot.carrier = player.NetworkObjectId;
            Receipts[index] = slot;
            player.CarriedReceipt.Value = index;
            _nextRingAt[player] = Time.time + 2f;
            PlaySoundRpc(SoundCue.ItemPickup, player.transform.position);
            player.PresentInteractionServer(InteractionKind.Pickup);
        }

        public bool CanUseTipLine(NetworkPlayerCharacter player, int tip)
        {
            return ReceiptMode.Value && player != null && player.Role.Value == PlayerRole.Survivor && player.IsAlive.Value &&
                   !player.IsHidden.Value && !player.IsDealt && player.CarriedReceipt.Value >= 0 && Raid.Value == RaidStage.None &&
                   Phase.Value == MatchPhase.Playing &&
                   HorizontalDistance(player.transform.position, TipLine(tip)) <= ReceiptRules.UploadRange;
        }

        public bool IsUploading(NetworkPlayerCharacter player) => player != null && _uploads.ContainsKey(player);

        public void BeginUploadServer(NetworkPlayerCharacter player, int tip)
        {
            if (!IsServer || !player.CanActServer || !CanUseTipLine(player, tip) || _uploads.ContainsKey(player)) return;
            _uploads[player] = (tip, Time.time, player.Health.Value);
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
            player.UploadProgress.Value = 0f;
            int index = player.CarriedReceipt.Value;
            player.CarriedReceipt.Value = -1;
            if (index < 0 || index >= Receipts.Count) return;
            var slot = Receipts[index];
            slot.state = ReceiptState.Leaked; slot.carrier = ulong.MaxValue;
            Receipts[index] = slot;
            ReceiptsLeaked.Value++;
            LeakHeard?.Invoke(phone);
            string line = string.Format(ReceiptRules.Pick(ReceiptRules.LeakLines, _announceSeed++),
                player.PlayerNameNet.Value.ToString(), ReceiptRules.ItemName(slot.item));
            Announce(AnnouncementKind.Leak, $"{line}  ({ReceiptsLeaked.Value}/{ReceiptsRequired.Value})");
            PlaySoundRpc(SoundCue.Leak, player.transform.position);
            CountLeakServer(player);
            // Diddy gets a "SNITCH!" marker on the phone that was just used.
            SnitchSpottedRpc(phone);
            if (ReceiptsLeaked.Value == ReceiptsRequired.Value - 1)
            {
                Announce(AnnouncementKind.Raid, "ONE MORE RECEIPT AND THE FEDS MOVE IN. DIDDY IS GETTING PARANOID...");
                foreach (var c in FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None))
                    if (c.Role.Value == PlayerRole.Hunter) c.ShoutCooldown.Value = 0f;
            }
            SessionController.Instance?.WriteTelemetry($"RECEIPT_LEAKED by={player.PlayerNameNet.Value} total={ReceiptsLeaked.Value}/{ReceiptsRequired.Value}");
            if (ReceiptsLeaked.Value >= ReceiptsRequired.Value && Raid.Value == RaidStage.None) StartRaidServer();
            else if (usedTip >= 0) MoveTipLineServer(usedTip, player.transform.position);
        }

        public void DropReceiptServer(NetworkPlayerCharacter player)
        {
            if (!IsServer || player == null) return;
            CancelUploadServer(player);
            int index = player.CarriedReceipt.Value;
            if (index < 0) return;
            player.CarriedReceipt.Value = -1;
            if (index >= Receipts.Count) return;
            var slot = Receipts[index];
            Vector3 drop = player.transform.position;
            if (NavMesh.SamplePosition(drop, out var hit, 1.5f, NavMesh.AllAreas)) drop = hit.position;
            slot.state = ReceiptState.Available; slot.carrier = ulong.MaxValue; slot.position = drop;
            Receipts[index] = slot;
        }

        // A carrier whose avatar despawns (disconnect, kick) must not take the receipt along: the slot would stay
        // Carried by an object that no longer exists, so nobody could pick it up or shred it for the rest of the match,
        // and the reconnect proxy restores the guest empty-handed. Leaves the departing avatar's variables alone.
        public void ReleaseDepartingCarrierServer(NetworkPlayerCharacter player)
        {
            if (!IsServer || !IsSpawned || player == null || NetworkManager == null || NetworkManager.ShutdownInProgress) return;
            _uploads.Remove(player); _nextRingAt.Remove(player);
            if (Receipts == null || Phase.Value != MatchPhase.Playing || Raid.Value != RaidStage.None) return;
            for (int i = 0; i < Receipts.Count; i++)
            {
                var slot = Receipts[i];
                if (slot.state != ReceiptState.Carried || slot.carrier != player.NetworkObjectId) continue;
                Vector3 drop = player.transform.position;
                if (NavMesh.SamplePosition(drop, out var hit, 1.5f, NavMesh.AllAreas)) drop = hit.position;
                slot.state = ReceiptState.Available; slot.carrier = ulong.MaxValue; slot.position = drop;
                Receipts[i] = slot;
                Announce(AnnouncementKind.Info, $"The {ReceiptRules.ItemName(slot.item)} hit the floor. Somebody grab it!");
            }
        }

        // ---------- Raid + escape ----------

        private void StartRaidServer()
        {
            // The Feds can hit any gate: nobody, Diddy included, knows which until the fuse is lit.
            Vector3 gate = _gates[UnityEngine.Random.Range(0, _gates.Length)];
            RaidGate.Value = gate;
            RaidFuse.Value = ReceiptRules.RaidFuseSeconds;
            Raid.Value = RaidStage.Incoming;
            // Evidence is in; burners stop ringing so everyone can just run.
            foreach (var c in FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None))
            { CancelUploadServer(c); c.CarriedReceipt.Value = -1; }
            string side = gate.x < 0 ? "WEST" : "EAST";
            Announce(AnnouncementKind.Raid, $"THE FEDS ARE HERE. BREACHING THE {side} GATE IN {ReceiptRules.RaidFuseSeconds:0}...");
            SessionController.Instance?.WriteTelemetry($"RAID_INCOMING gate={gate}");
        }

        private void OpenGateServer()
        {
            Raid.Value = RaidStage.GateOpen;
            CurrentRound.Value = RoundStage.Round3;
            PhaseTimer.Value = ReceiptRules.RaidEscapeWindowSeconds; // The raid is the finale: two minutes to get out.
            PlaySoundRpc(SoundCue.Explosion, RaidGate.Value);
            Announce(AnnouncementKind.Raid, $"GATE BLOWN OPEN! RUN! DIDDY: \"CAN'T STOP, WON'T STOP!\"");
            SessionController.Instance?.WriteTelemetry("RAID_GATE_OPEN");
        }

        private void EscapeServer(NetworkPlayerCharacter survivor)
        {
            // Diddy's traitor isn't going anywhere.
            if (survivor.IsTraitor.Value) return;
            survivor.MarkEscapedServer(RaidGate.Value - EscapePoint + RaidGate.Value);
            EscapedCount.Value++;
            Announce(AnnouncementKind.Escape, string.Format(ReceiptRules.Pick(ReceiptRules.EscapeLines, _announceSeed++), survivor.PlayerNameNet.Value.ToString()));
            SyncPlayerStatsServer(survivor);
            SessionController.Instance?.WriteTelemetry($"SURVIVOR_ESCAPED name={survivor.PlayerNameNet.Value} total={EscapedCount.Value}");
            // The guests have the win: whoever is still inside gets a last call instead of the rest of the escape window.
            if (GuestsGotOut && PhaseTimer.Value > ReceiptRules.LastCallSeconds && LivingGuestsInsideServer() > 0)
            {
                PhaseTimer.Value = ReceiptRules.LastCallSeconds;
                Announce(AnnouncementKind.Raid, $"LAST CALL! {ReceiptRules.LastCallSeconds:0} SECONDS TO GET OUT!");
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
            DropReceiptServer(victim);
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
            if (Raid.Value == RaidStage.GateOpen) { goal = EscapePoint; return true; }
            if (Raid.Value == RaidStage.Incoming) { goal = RaidGate.Value + (EscapePoint - RaidGate.Value) * 3f; return true; }
            if (bot.CarriedReceipt.Value >= 0)
            {
                tipIndex = HorizontalDistance(bot.transform.position, TipLineA.Value) <= HorizontalDistance(bot.transform.position, TipLineB.Value) ? 0 : 1;
                // Stand at the booth's open side, not inside its collider.
                goal = TipLineFront(tipIndex); return true;
            }
            float best = float.PositiveInfinity;
            for (int i = 0; i < Receipts.Count; i++)
            {
                if (Receipts[i].state != ReceiptState.Available) continue;
                float d = HorizontalDistance(bot.transform.position, Receipts[i].position);
                if (d < best) { best = d; receiptIndex = i; goal = Receipts[i].position; }
            }
            return receiptIndex >= 0;
        }

        // ---------- Presentation RPCs ----------

        private void Announce(AnnouncementKind kind, string text)
        {
            if (text.Length > 200) text = text.Substring(0, 200);
            AnnounceRpc(kind, new FixedString512Bytes(text));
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
        private void RingRpc(Vector3 position, float range)
        {
            AudioManager.Instance?.Play3D(SoundCue.Ringtone, position, range, range < ReceiptRules.RingHearingRange ? .55f : .9f);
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
            AudioManager.Instance?.Play3D(SoundCue.Shout, position, 32f, 1f);
            ShoutHeard?.Invoke(position, ReceiptRules.Pick(ReceiptRules.ShoutLines, lineIndex));
        }
    }
}
