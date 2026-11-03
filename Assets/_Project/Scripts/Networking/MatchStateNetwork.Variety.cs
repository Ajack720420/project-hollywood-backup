using System;
using System.Collections.Generic;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using ProjectHollywood.Player;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

namespace ProjectHollywood.Networking
{
    // Match variety (MatchVarietyRules): Diddy's random starting kit, a fresh set of live medkit spots each match, and
    // rounds that escalate. Round two locks one house down for a minute and leaves spills on the block; round three runs
    // a security sweep every thirty seconds (guests in a hiding spot are safe), with a countdown on everyone's HUD.
    public partial class MatchStateNetwork
    {
        public NetworkVariable<DiddyKit> Kit = new NetworkVariable<DiddyKit>(DiddyKit.None,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        /// <summary>Round three: seconds to the next security sweep; below zero when none is coming.</summary>
        public NetworkVariable<float> SweepIn = new NetworkVariable<float>(-1f,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        /// <summary>The house locked down right now (HouseLayout index), or -1.</summary>
        public NetworkVariable<int> LockdownHouse = new NetworkVariable<int>(-1,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public NetworkVariable<double> LockdownUntil = new NetworkVariable<double>(0,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        private static DiddyKit _lastKit;
        /// <summary>Tests: a fixed kit (None = no kit) instead of the random draw; null draws as usual.</summary>
        public static DiddyKit? KitOverride;
        private System.Random _varietyRng;

        /// <summary>The kit in play this match (None outside a match).</summary>
        public static DiddyKit KitNow => Instance != null && Instance.IsSpawned && Instance.Phase.Value == MatchPhase.Playing ? Instance.Kit.Value : DiddyKit.None;

        /// <summary>Diddy's pink cocaine is open: from halftime, or from the start with the Early Pink kit.</summary>
        public bool PinkOpen => PastHalfway || MatchVarietyRules.PinkFromStart(KitNow);

        /// <summary>Lockdowns, spills and sweeps that ran (tests).</summary>
        public int LockdownsRun { get; private set; }
        public int SpillsSpawned { get; private set; }
        public int EscalationSweeps { get; private set; }

        private void BeginVarietyServer()
        {
            _varietyRng = new System.Random(Environment.TickCount);
            SweepIn.Value = -1f;
            EndLockdownServer(false);
            foreach (var door in FindObjectsByType<DoorInteractable>(FindObjectsSortMode.None))
                if (door != null && door.IsSpawned) door.LockedUntil.Value = 0;

            var kit = KitOverride ?? MatchVarietyRules.Draw(_varietyRng, _lastKit);
            if (kit != DiddyKit.None) _lastKit = kit;
            Kit.Value = kit;
            DealDiddyPowersServer(kit);
            if (kit == DiddyKit.None) return;
            foreach (var c in NetworkPlayerCharacter.MechanicsActors)
                if (c != null && c.IsSpawned && c.Role.Value == PlayerRole.Hunter) c.ApplyKitServer(kit);
            // He arrived with the shades on: none are left lying around.
            if (kit == DiddyKit.BlackoutShades) ShadesOut.Value = false;
            Announce(AnnouncementKind.Info, MatchVarietyRules.Announcement(kit));
            SessionController.Instance?.WriteTelemetry($"DIDDY_KIT {kit}");
        }

        /// <summary>Medkits are on only some of their spots each match, so the safe route to one changes.</summary>
        private void ShuffleMedkitsServer(WorldItemPickup[] pickups)
        {
            var medkits = new List<WorldItemPickup>();
            foreach (var p in pickups) if (p != null && p.IsSpawned && p.itemType == PickupItemType.Medkit) medkits.Add(p);
            if (medkits.Count <= MatchVarietyRules.MedkitsPerMatch) { foreach (var m in medkits) m.SetLiveThisMatchServer(true); return; }
            var live = MatchVarietyRules.LiveSpots(medkits.Count, MatchVarietyRules.MedkitsPerMatch, _varietyRng ??= new System.Random(Environment.TickCount));
            for (int i = 0; i < medkits.Count; i++) medkits[i].SetLiveThisMatchServer(live[i]);
        }

        private void OnRoundVarietyServer(RoundStage round)
        {
            if (round == RoundStage.Round2)
            {
                LockdownServer();
                SpillsServer();
            }
            else if (round == RoundStage.Round3 && Raid.Value == RaidStage.None)
            {
                SweepIn.Value = MatchVarietyRules.FirstSweepSeconds;
                Announce(AnnouncementKind.Event, $"FINAL ROUND: SECURITY SWEEPS THE BLOCK EVERY {MatchVarietyRules.SweepEverySeconds:0} SECONDS. HIDE WHEN THEY COME.");
            }
        }

        private void TickVarietyServer(float dt)
        {
            if (LockdownHouse.Value >= 0 && MatchClock.Now(NetworkManager) >= LockdownUntil.Value) EndLockdownServer(true);
            if (SweepIn.Value < 0f) return;
            // The raid is the finale: the sweeps stop for it.
            if (Raid.Value != RaidStage.None || CurrentRound.Value != RoundStage.Round3) { SweepIn.Value = -1f; return; }
            float left = SweepIn.Value - dt;
            if (left > 0f) { SweepIn.Value = left; return; }
            EscalationSweeps++;
            SweepServer();
            SweepIn.Value = MatchVarietyRules.SweepEverySeconds;
        }

        // ---------- Round two: a house locked down ----------

        private void LockdownServer()
        {
            var houses = HouseLayout.All;
            if (houses.Count == 0) return;
            var doorsByHouse = new Dictionary<HouseLayout.House, List<DoorInteractable>>();
            foreach (var door in FindObjectsByType<DoorInteractable>(FindObjectsSortMode.None))
            {
                if (door == null || !door.IsSpawned) continue;
                var house = door.OutsideHouse;
                if (house == null) continue;
                if (!doorsByHouse.TryGetValue(house, out var list)) doorsByHouse[house] = list = new List<DoorInteractable>();
                list.Add(door);
            }
            var candidates = new List<HouseLayout.House>();
            foreach (var pair in doorsByHouse)
            {
                // Not the house with a live tip line in it: a lockdown slows the leaks, it doesn't cancel them.
                var walls = pair.Key.walls; walls.Expand(1f);
                if (walls.Contains(TipLineA.Value) || walls.Contains(TipLineB.Value)) continue;
                candidates.Add(pair.Key);
            }
            if (candidates.Count == 0) return;
            var chosen = candidates[(_varietyRng ??= new System.Random()).Next(candidates.Count)];
            double until = MatchClock.Now(NetworkManager) + MatchVarietyRules.LockdownSeconds;
            foreach (var door in doorsByHouse[chosen]) door.LockDownServer(until);
            LockdownHouse.Value = chosen.index;
            LockdownUntil.Value = until;
            LockdownsRun++;
            Announce(AnnouncementKind.Event, $"SECURITY LOCKED DOWN {HouseLabel(chosen)} FOR {MatchVarietyRules.LockdownSeconds:0} SECONDS. TRAPPED INSIDE? USE A WINDOW.");
            SessionController.Instance?.WriteTelemetry($"LOCKDOWN house={chosen.name} doors={doorsByHouse[chosen].Count}");
        }

        private void EndLockdownServer(bool announce)
        {
            if (LockdownHouse.Value < 0) return;
            LockdownHouse.Value = -1;
            LockdownUntil.Value = 0;
            if (announce) Announce(AnnouncementKind.Info, "THE LOCKDOWN IS OVER. THE DOORS ARE OPEN AGAIN.");
        }

        /// <summary>"THE 2ND HOUSE ON THE NORTH SIDE": its side of the street, counted from the west end.</summary>
        public static string HouseLabel(HouseLayout.House house)
        {
            // Maps whose houses have names of their own (Freakwood Hills: the villas, the guest house, the pool house).
            if (MapLandmarks.Current.houseLabel != null) return MapLandmarks.Current.houseLabel(house.walls.center);
            if (MapLandmarks.Current == MapLandmarks.AfterParty)
            {
                // Freak St runs south from the Ave: the side of the street, counted from the Ave.
                bool west = house.walls.center.x < 0f;
                int fromAve = 0;
                foreach (var other in HouseLayout.All)
                    if (other != house && (other.walls.center.x < 0f) == west && other.walls.center.z > house.walls.center.z) fromAve++;
                return MatchVarietyRules.StreetHouseLabel(west ? "WEST" : "EAST", fromAve, MapLandmarks.AfterParty.houseStreet);
            }
            if (MapLandmarks.Current == MapLandmarks.WhiteParty)
            {
                // The brownstones line 360th St west of the Blvd: the side of the street, counted from the Blvd.
                bool northSide = house.walls.center.z > 0f;
                int fromBlvd = 0;
                foreach (var other in HouseLayout.All)
                    if (other != house && (other.walls.center.z > 0f) == northSide && other.walls.center.x > house.walls.center.x) fromBlvd++;
                return MatchVarietyRules.StreetHouseLabel(northSide ? "NORTH" : "SOUTH", fromBlvd, MapLandmarks.WhiteParty.houseStreet);
            }
            bool north = house.walls.center.z > 0f;
            int fromWest = 0;
            foreach (var other in HouseLayout.All)
                if (other != house && (other.walls.center.z > 0f) == north && other.walls.center.x < house.walls.center.x) fromWest++;
            return MatchVarietyRules.HouseLabel(north, fromWest);
        }

        // ---------- Round two: spills on the block ----------

        // Amber fryer oil trips Diddy, pale baby oil trips guests: both are out, so everyone watches their feet.
        private void SpillsServer()
        {
            if (_receiptSpots == null || _receiptSpots.Count == 0) return;
            var rng = _varietyRng ??= new System.Random();
            var used = new HashSet<int>();
            for (int i = 0; i < MatchVarietyRules.SpillsEach * 2; i++)
            {
                if (!TrySpotPosition(_receiptSpots, null, used, rng, null, out var spot)) continue;
                if (!NavMesh.SamplePosition(spot, out var hit, 1f, NavMesh.AllAreas)) continue;
                SpillsSpawned++;
                HazardSpillRpc(hit.position, i % 2 == 1);
            }
            Announce(AnnouncementKind.Info, "THE PARTY GOT SLOPPY: OIL ALL OVER THE BLOCK. AMBER TRIPS DIDDY, CLEAR TRIPS YOU.");
        }

        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        private void HazardSpillRpc(Vector3 point, bool forGuests) =>
            CookingOilSlick.Spawn(point, IsServer, ulong.MaxValue, forGuests, MatchVarietyRules.SpillSeconds);
    }
}
