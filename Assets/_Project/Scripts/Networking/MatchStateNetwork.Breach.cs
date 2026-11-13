using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using ProjectHollywood.Audio;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Player;

namespace ProjectHollywood.Networking
{
    /// <summary>One of the Feds' smoke canisters: where it was thrown from, where it landed and when (match clock).</summary>
    [Serializable]
    public struct FedsSmokeSlot : INetworkSerializable, IEquatable<FedsSmokeSlot>
    {
        public Vector3 position, from;
        public double thrownAt;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref position); serializer.SerializeValue(ref from); serializer.SerializeValue(ref thrownAt);
        }

        public bool Equals(FedsSmokeSlot other) => position == other.position && from == other.from && thrownAt == other.thrownAt;
    }

    // The raid's answers to Diddy holding the way out. Camp the open gate's approach and the Feds send a second team in
    // through the gate furthest from him (ReceiptRules.SecondTeam*); and a guest in sight of an open gate can point him out
    // to the Feds, who smoke him (FedsSmokeRules). Breach 0 is the first gate (RaidGate), breach 1 the second team's.
    public partial class MatchStateNetwork
    {
        public NetworkVariable<RaidStage> RaidB = new NetworkVariable<RaidStage>(RaidStage.None,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public NetworkVariable<Vector3> RaidGateB = new NetworkVariable<Vector3>(Vector3.zero,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public NetworkVariable<float> RaidFuseB = new NetworkVariable<float>(0f,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        /// <summary>When the Feds can throw their next canister (match clock).</summary>
        public NetworkVariable<double> FedsSmokeReadyAt = new NetworkVariable<double>(0d,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public NetworkList<FedsSmokeSlot> FedsSmokes;

        /// <summary>How long Diddy has held the open gate's approach (ReceiptRules.CampProgress).</summary>
        private float _campProgress;
        private readonly Dictionary<NetworkPlayerCharacter, int> _exitChoice = new Dictionary<NetworkPlayerCharacter, int>();

        /// <summary>Standing point just inside a gate, where guests count as escaped.</summary>
        public static Vector3 EscapePointFor(Vector3 gate)
        {
            Vector3 inward = -gate; inward.y = 0;
            return gate + (inward.sqrMagnitude > .01f ? inward.normalized : Vector3.zero) * 2.5f;
        }

        public Vector3 EscapePointB => EscapePointFor(RaidGateB.Value);
        /// <summary>How many gates the raid has hit: 0, 1, or 2 once Diddy camped the first and a second team came in.</summary>
        public int BreachCount => Raid.Value == RaidStage.None ? 0 : RaidB.Value == RaidStage.None ? 1 : 2;
        public RaidStage BreachStage(int breach) => breach == 0 ? Raid.Value : RaidB.Value;
        public Vector3 BreachGate(int breach) => breach == 0 ? RaidGate.Value : RaidGateB.Value;
        public Vector3 BreachExit(int breach) => breach == 0 ? EscapePoint : EscapePointB;
        public bool BreachOpen(int breach) => breach < BreachCount && BreachStage(breach) == RaidStage.GateOpen;
        /// <summary>Diddy hears of the first gate after his tip-off; the second team's gate everyone hears of at once.</summary>
        public bool DiddyKnowsBreach(int breach) => breach == 0 ? DiddyKnowsGate : RaidB.Value != RaidStage.None;
        /// <summary>The way out Diddy goes for: the newest gate he knows of, or -1.</summary>
        public int DiddysBreach => RaidB.Value != RaidStage.None ? 1 : DiddyKnowsGate ? 0 : -1;
        /// <summary>The nearest open way out to a point (flat distance), or -1 when none is open.</summary>
        public int NearestOpenBreach(Vector3 point, out float distance)
        {
            int best = -1; distance = float.MaxValue;
            for (int b = 0; b < BreachCount; b++)
            {
                if (!BreachOpen(b)) continue;
                float d = HorizontalDistance(point, BreachExit(b));
                if (d < distance) { distance = d; best = b; }
            }
            return best;
        }

        private double MatchNow => NetworkManager != null ? MatchClock.Now(NetworkManager) : Time.timeAsDouble;
        public float FedsSmokeCooldownLeft => Mathf.Max(0f, (float)(FedsSmokeReadyAt.Value - MatchNow));

        private static bool TryDiddyPosition(out Vector3 position)
        {
            foreach (var c in NetworkPlayerCharacter.MechanicsActors)
                if (c != null && c.IsSpawned && c.IsAlive.Value && c.Role.Value == PlayerRole.Hunter) { position = c.transform.position; return true; }
            position = default; return false;
        }

        /// <summary>
        /// The way out a guest should run for: of the open ones (or the gate being breached, before any is open), the one
        /// they beat Diddy to by most (ReceiptRules.ExitRace). A choice is kept unless another beats it by
        /// ReceiptRules.ExitSwitchMargin, so a bot doesn't dither between gates. -1 outside a raid.
        /// </summary>
        public int ExitFor(NetworkPlayerCharacter guest)
        {
            int count = BreachCount;
            if (count == 0 || guest == null) return -1;
            bool anyOpen = false;
            for (int b = 0; b < count; b++) anyOpen |= BreachOpen(b);
            bool hasDiddy = TryDiddyPosition(out var diddy);
            int best = -1; float bestRace = float.MaxValue;
            float Race(int b) => hasDiddy ? ReceiptRules.ExitRace(guest.transform.position, diddy, BreachExit(b)) : HorizontalDistance(guest.transform.position, BreachExit(b));
            for (int b = 0; b < count; b++)
            {
                if (anyOpen && !BreachOpen(b)) continue;
                float race = Race(b);
                if (race < bestRace) { bestRace = race; best = b; }
            }
            if (_exitChoice.TryGetValue(guest, out int kept) && kept != best && kept < count && (!anyOpen || BreachOpen(kept)) &&
                Race(kept) < bestRace + ReceiptRules.ExitSwitchMargin)
                best = kept;
            _exitChoice[guest] = best;
            return best;
        }

        private void ClearBreachesServer()
        {
            RaidB.Value = RaidStage.None; RaidFuseB.Value = 0f; RaidGateB.Value = Vector3.zero;
            FedsSmokeReadyAt.Value = 0d;
            if (FedsSmokes != null) FedsSmokes.Clear();
            _campProgress = 0f; _exitChoice.Clear();
        }

        // ---------- The second team ----------

        private void TickSecondTeamServer(float dt)
        {
            if (Raid.Value != RaidStage.GateOpen) return;
            if (RaidB.Value == RaidStage.Incoming)
            {
                RaidFuseB.Value = Mathf.Max(0f, RaidFuseB.Value - dt);
                if (RaidFuseB.Value <= 0f) OpenSecondGateServer();
                return;
            }
            if (RaidB.Value != RaidStage.None || _gates == null || _gates.Length < 2 || LivingGuestsInsideServer() == 0 || !TryDiddyPosition(out var diddy)) return;
            bool holding = HorizontalDistance(diddy, EscapePoint) <= ReceiptRules.SecondTeamWatchRadius;
            _campProgress = ReceiptRules.CampProgress(_campProgress, holding, dt);
            if (_campProgress >= ReceiptRules.SecondTeamCampSeconds) StartSecondBreachServer(diddy);
        }

        private void StartSecondBreachServer(Vector3 diddy)
        {
            int pick = ReceiptRules.PickSecondGate(_gates, RaidGate.Value, diddy);
            if (pick < 0) return;
            RaidGateB.Value = _gates[pick];
            RaidFuseB.Value = ReceiptRules.RaidFuseSeconds;
            RaidB.Value = RaidStage.Incoming;
            // No tip-off delay this time: everyone, Diddy included, hears which gate at once.
            Announce(AnnouncementKind.Raid, $"ANOTHER EXIT! {ReceiptRules.GateSide(RaidGateB.Value)} GATE OPENS IN {ReceiptRules.RaidFuseSeconds:0}s.");
            SessionController.Instance?.WriteTelemetry($"RAID_SECOND_TEAM gate={RaidGateB.Value}");
        }

        private void OpenSecondGateServer()
        {
            RaidB.Value = RaidStage.GateOpen;
            // A way out across the map needs the time to get there.
            if (!GuestsGotOut) PhaseTimer.Value = Mathf.Max(PhaseTimer.Value, ReceiptRules.SecondGateWindowSeconds);
            PlaySoundRpc(SoundCue.Explosion, RaidGateB.Value);
            Announce(AnnouncementKind.Raid, $"{ReceiptRules.GateSide(RaidGateB.Value)} GATE OPEN! TWO WAYS OUT.");
            SessionController.Instance?.WriteTelemetry("RAID_SECOND_GATE_OPEN");
        }

        // ---------- The Feds' smoke ----------

        /// <summary>Raised on every peer when the Feds throw a canister (landing point).</summary>
        public static event Action<Vector3> FedsSmokeThrown;

        /// <summary>Whether a sightline passes through any of the Feds' smoke that is still hanging.</summary>
        public bool SmokeBlocks(Vector3 from, Vector3 to)
        {
            if (FedsSmokes == null || FedsSmokes.Count == 0) return false;
            double now = MatchNow;
            for (int i = 0; i < FedsSmokes.Count; i++)
            {
                var smoke = FedsSmokes[i];
                if (now - smoke.thrownAt < FedsSmokeRules.FlightSeconds || now - smoke.thrownAt > FedsSmokeRules.FlightSeconds + FedsSmokeRules.CloudSeconds) continue;
                if (FedsSmokeRules.Blocks(from, to, smoke.position)) return true;
            }
            return false;
        }

        /// <summary>Whether a point is inside the Feds' smoke.</summary>
        public bool InFedsSmoke(Vector3 point)
        {
            if (FedsSmokes == null || FedsSmokes.Count == 0) return false;
            double now = MatchNow;
            for (int i = 0; i < FedsSmokes.Count; i++)
            {
                var smoke = FedsSmokes[i];
                if (now - smoke.thrownAt <= FedsSmokeRules.FlightSeconds + FedsSmokeRules.CloudSeconds && FedsSmokeRules.Inside(point, smoke.position)) return true;
            }
            return false;
        }

        /// <summary>
        /// Server: a guest pointed Diddy out (the POINT emote). If they are in sight of an open gate and he is near it, the
        /// Feds throw a canister at his feet. Returns why they didn't (for the guest), "" when it means nothing here (no
        /// open gate), or null when they threw.
        /// </summary>
        public string FedsSignalServer(NetworkPlayerCharacter guest)
        {
            if (!IsServer || guest == null || !guest.IsLoyalGuest || FedsSmokes == null) return "";
            int breach = NearestOpenBreach(guest.transform.position, out float toExit);
            if (breach < 0) return "";
            Vector3 gate = BreachGate(breach), exit = BreachExit(breach);
            // In sight of the gate: the guest's eyes to the top of the way out or the gate (over a parked car or a barrier).
            Vector3 eye = guest.transform.position + Vector3.up * 1.6f;
            bool seesGate = toExit <= FedsSmokeRules.SignalRange &&
                (ClearOfScenery(eye, exit + Vector3.up * 2.5f) || ClearOfScenery(eye, exit + Vector3.up * 4f) || ClearOfScenery(eye, gate + Vector3.up * 4f));
            NetworkPlayerCharacter diddy = null;
            foreach (var c in NetworkPlayerCharacter.MechanicsActors)
                if (c != null && c.IsSpawned && c.IsAlive.Value && c.Role.Value == PlayerRole.Hunter) { diddy = c; break; }
            float diddyToExit = diddy != null ? HorizontalDistance(diddy.transform.position, exit) : float.MaxValue;
            string refusal = FedsSmokeRules.Refusal(toExit, seesGate, diddyToExit, FedsSmokeCooldownLeft);
            if (refusal != null) return refusal;

            // From just outside the gate, over the fence, to his feet.
            Vector3 inward = exit - gate; inward.y = 0;
            Vector3 from = gate - (inward.sqrMagnitude > .01f ? inward.normalized : Vector3.zero) * 3f + Vector3.up * 2.5f;
            // A volley: one at his feet, the rest either side of him toward the way out (a wall of smoke, not one puff),
            // landing a beat apart. Side canisters settle on the walkable ground nearest where they were aimed.
            Vector3 landing = diddy.transform.position;
            var landings = FedsSmokeRules.VolleyLandings(landing, exit);
            double now = MatchNow;
            for (int i = 0; i < landings.Length; i++)
            {
                Vector3 at = landings[i];
                if (i > 0) at = UnityEngine.AI.NavMesh.SamplePosition(at, out var ground, 4f, UnityEngine.AI.NavMesh.AllAreas) ? ground.position : new Vector3(at.x, landing.y, at.z);
                float delay = i * FedsSmokeRules.VolleyStaggerSeconds;
                FedsSmokes.Add(new FedsSmokeSlot { position = at, from = from, thrownAt = now + delay });
                StartCoroutine(FlashBangServer(at, delay));
            }
            FedsSmokeReadyAt.Value = now + FedsSmokeRules.Cooldown;
            FedsSmokeThrownRpc(from, landing);
            Announce(AnnouncementKind.Stun, "THE FEDS SMOKED THE GATE! DIDDY CAN'T SEE THROUGH IT. RUN!");
            SessionController.Instance?.WriteTelemetry($"FEDS_SMOKE by={guest.PlayerNameNet.Value} at={landing} canisters={landings.Length}");
            return null;
        }

        // The Feds see the guest past anyone standing in between (Diddy himself, mostly); only the scenery blocks it.
        private static bool ClearOfScenery(Vector3 from, Vector3 to)
        {
            Vector3 delta = to - from;
            if (delta.sqrMagnitude < .0001f) return true;
            foreach (var hit in Physics.RaycastAll(from, delta.normalized, delta.magnitude, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                if (hit.collider.GetComponentInParent<NetworkPlayerCharacter>() == null) return false;
            return true;
        }

        /// <summary>For the HUD: a guest here could point Diddy out to the Feds right now (near an open gate he is near,
        /// canister ready). The server still checks they can see the gate.</summary>
        public bool FedsSmokeOffer(Vector3 guest)
        {
            int breach = NearestOpenBreach(guest, out float toExit);
            return breach >= 0 && toExit <= FedsSmokeRules.SignalRange && FedsSmokeCooldownLeft <= 0f && TryDiddyPosition(out var diddy) &&
                HorizontalDistance(diddy, BreachExit(breach)) <= FedsSmokeRules.ThrowRange;
        }

        private System.Collections.IEnumerator FlashBangServer(Vector3 landing, float delay = 0f)
        {
            float landAt = Time.time + delay + FedsSmokeRules.FlightSeconds;
            while (Time.time < landAt) yield return null;
            // The match (or the host) can end while it is in the air.
            if (!IsSpawned || NetworkManager == null || !NetworkManager.IsListening) yield break;
            PlaySoundRpc(SoundCue.Explosion, landing);
            foreach (var c in NetworkPlayerCharacter.MechanicsActors)
                if (c != null && c.IsSpawned && c.IsAlive.Value && c.Role.Value == PlayerRole.Hunter &&
                    HorizontalDistance(c.transform.position, landing) <= FedsSmokeRules.FlashRadius)
                    c.ApplyStunServer(FedsSmokeRules.FlashStunSeconds);
        }

        private void TickFedsSmokeServer()
        {
            if (FedsSmokes == null) return;
            double now = MatchNow;
            for (int i = FedsSmokes.Count - 1; i >= 0; i--)
                if (now - FedsSmokes[i].thrownAt > FedsSmokeRules.FlightSeconds + FedsSmokeRules.CloudSeconds + 1d) FedsSmokes.RemoveAt(i);
        }

        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        private void FedsSmokeThrownRpc(Vector3 from, Vector3 landing)
        {
            AudioManager.Instance?.Play3D(SoundCue.BabyOilThrow, from, 40f);
            FedsSmokeThrown?.Invoke(landing);
        }
    }
}
