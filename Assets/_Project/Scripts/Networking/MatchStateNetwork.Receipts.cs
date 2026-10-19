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
    public enum AnnouncementKind : byte { Info = 0, Leak = 1, Elimination = 2, Escape = 3, Raid = 4, Shred = 5, Stun = 6 }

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
        public static event Action<Vector3> RingHeard;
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
        }

        private void EnsureReceiptPresenter()
        {
            if (FindFirstObjectByType<ReceiptWorldPresenter>() == null)
            {
                var presenter = new GameObject("ReceiptWorldPresenter");
                presenter.AddComponent<ReceiptWorldPresenter>();
                presenter.AddComponent<GadgetWorldPresenter>();
            }
        }

        // ---------- Map discovery ----------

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

        private Vector3 RandomReceiptPosition(HashSet<int> usedSpots, System.Random rng) => RandomSpotPosition(_receiptSpots, usedSpots, rng);

        private Vector3 RandomSpotPosition(List<Vector3> spots, HashSet<int> usedSpots, System.Random rng)
        {
            var pickups = FindObjectsByType<WorldItemPickup>(FindObjectsSortMode.None);
            var link = new NavMeshPath();
            for (int attempt = 0; attempt < 40; attempt++)
            {
                int spot = rng.Next(spots.Count);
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
                    (!NavMesh.CalculatePath(anchor.position, hit.position, NavMesh.AllAreas, link) || link.status != NavMeshPathStatus.PathComplete)) continue;
                bool crowded = false;
                foreach (var pickup in pickups)
                    if (pickup != null && Vector3.Distance(pickup.transform.position, hit.position) < 1.4f) crowded = true;
                for (int i = 0; i < Receipts.Count && !crowded; i++)
                    if (Receipts[i].state == ReceiptState.Available && Vector3.Distance(Receipts[i].position, hit.position) < 3f) crowded = true;
                for (int i = 0; i < Gadgets.Count && !crowded; i++)
                    if (Gadgets[i].available && Vector3.Distance(Gadgets[i].position, hit.position) < 3f) crowded = true;
                if (crowded) continue;
                usedSpots.Add(spot);
                return hit.position;
            }
            return spots[rng.Next(spots.Count)];
        }

        // ---------- Match lifecycle ----------

        private void BeginReceiptsServer()
        {
            ClearReceiptsServer();
            BotNavigationWorld.EnsureReady();
            SpawnGadgetsServer();
            if (!DiscoverReceiptMapServer()) { ReceiptMode.Value = false; return; }

            int survivors = 0;
            foreach (var p in Players) if (p.role == PlayerRole.Survivor) survivors++;
            int required = ReceiptRules.Required(survivors);
            var rng = new System.Random(Environment.TickCount);
            var used = new HashSet<int>();
            int itemOffset = rng.Next(ReceiptRules.ItemNames.Length);
            for (int i = 0; i < ReceiptRules.Spawned(required); i++)
            {
                Receipts.Add(new ReceiptSlot
                {
                    state = ReceiptState.Available,
                    item = (byte)((itemOffset + i) % ReceiptRules.ItemNames.Length),
                    carrier = ulong.MaxValue,
                    position = RandomReceiptPosition(used, rng)
                });
            }

            TipLineA.Value = FindTipLineSpot(new Vector3(-13f, 0f, 0f), 1f);
            TipLineB.Value = FindTipLineSpot(new Vector3(13f, 0f, 0f), -1f);
            ReceiptsRequired.Value = required;
            ReceiptMode.Value = true;
            Announce(AnnouncementKind.Info, $"DIDDY LOCKED THE GATES. FIND {required} RECEIPTS AND LEAK THEM TO THE FEDS!");
            SessionController.Instance?.WriteTelemetry($"RECEIPTS_BEGIN required={required} spawned={Receipts.Count} gates={_gates.Length}");
        }

        private void ClearReceiptsServer()
        {
            _uploads.Clear(); _shredRespawnAt.Clear(); _nextRingAt.Clear();
            ClearGadgetsServer();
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
            var finished = new List<NetworkPlayerCharacter>();
            var cancelled = new List<NetworkPlayerCharacter>();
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
            foreach (var character in FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None))
            {
                if (!character.IsSpawned || !character.IsAlive.Value || character.CarriedReceipt.Value < 0) continue;
                if (!_nextRingAt.TryGetValue(character, out float at)) { _nextRingAt[character] = Time.time + 2.5f; continue; }
                if (Time.time < at) continue;
                _nextRingAt[character] = Time.time + ReceiptRules.RingInterval + UnityEngine.Random.Range(-1.2f, 1.2f);
                // Hiding doesn't silence it: a ringing closet is a dead giveaway.
                RingRpc(character.transform.position);
            }

            if (Raid.Value == RaidStage.Incoming)
            {
                RaidFuse.Value = Mathf.Max(0f, RaidFuse.Value - dt);
                if (RaidFuse.Value <= 0f) OpenGateServer();
            }
            else if (Raid.Value == RaidStage.GateOpen)
            {
                Vector3 escape = EscapePoint;
                foreach (var character in FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None))
                {
                    if (!character.IsSpawned || !character.IsAlive.Value || character.Role.Value != PlayerRole.Survivor || character.IsHidden.Value) continue;
                    if (HorizontalDistance(character.transform.position, escape) <= ReceiptRules.EscapeRadius ||
                        HorizontalDistance(character.transform.position, RaidGate.Value) <= ReceiptRules.EscapeRadius)
                        EscapeServer(character);
                }
            }
        }

        public void RingAtServer(Vector3 position) { if (IsServer) RingRpc(position); }

        private static float HorizontalDistance(Vector3 a, Vector3 b) { a.y = b.y = 0; return Vector3.Distance(a, b); }

        // ---------- Player actions ----------

        public bool CanGrabReceipt(NetworkPlayerCharacter player, int index)
        {
            if (!ReceiptMode.Value || player == null || index < 0 || index >= Receipts.Count) return false;
            var slot = Receipts[index];
            if (slot.state != ReceiptState.Available || !player.IsAlive.Value || player.IsHidden.Value) return false;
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
                   !player.IsHidden.Value && player.CarriedReceipt.Value >= 0 && Raid.Value == RaidStage.None &&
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
            Vector3 phone = _uploads.TryGetValue(player, out var upload) ? TipLine(upload.tip) : player.transform.position;
            _uploads.Remove(player);
            player.UploadProgress.Value = 0f;
            int index = player.CarriedReceipt.Value;
            player.CarriedReceipt.Value = -1;
            if (index < 0 || index >= Receipts.Count) return;
            var slot = Receipts[index];
            slot.state = ReceiptState.Leaked; slot.carrier = ulong.MaxValue;
            Receipts[index] = slot;
            ReceiptsLeaked.Value++;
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
            // The Feds hit whichever gate is farthest from Diddy: guests get a fighting chance.
            Vector3 hunterPos = Vector3.zero;
            foreach (var c in FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None))
                if (c.Role.Value == PlayerRole.Hunter) hunterPos = c.transform.position;
            Vector3 gate = _gates[0];
            foreach (var g in _gates) if (HorizontalDistance(g, hunterPos) > HorizontalDistance(gate, hunterPos)) gate = g;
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
            survivor.MarkEscapedServer(RaidGate.Value - EscapePoint + RaidGate.Value);
            EscapedCount.Value++;
            Announce(AnnouncementKind.Escape, string.Format(ReceiptRules.Pick(ReceiptRules.EscapeLines, _announceSeed++), survivor.PlayerNameNet.Value.ToString()));
            SyncPlayerStatsServer(survivor);
            SessionController.Instance?.WriteTelemetry($"SURVIVOR_ESCAPED name={survivor.PlayerNameNet.Value} total={EscapedCount.Value}");
            EvaluateMatchContinuationServer();
        }

        private void AnnounceEliminationServer(NetworkPlayerCharacter victim)
        {
            DropReceiptServer(victim);
            Announce(AnnouncementKind.Elimination,
                string.Format(ReceiptRules.Pick(ReceiptRules.EliminationLines, _announceSeed++), victim.PlayerNameNet.Value.ToString()));
        }

        public bool IsEscaped(ulong sessionClientId)
        {
            foreach (var c in FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None))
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
                // Stand on the street side of the payphone, not inside its collider.
                Vector3 tip = TipLine(tipIndex);
                goal = tip + new Vector3(0f, 0f, -Mathf.Sign(tip.z == 0f ? 1f : tip.z) * 1.3f); return true;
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
        private void RingRpc(Vector3 position)
        {
            AudioManager.Instance?.Play3D(SoundCue.Ringtone, position, ReceiptRules.RingHearingRange, .9f);
            RingHeard?.Invoke(position);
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
