using System.Collections.Generic;
using System.Text;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using ProjectHollywood.Player;
using ProjectHollywood.Progression;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Networking
{
    /// <summary>
    /// Diddy's Dare in every match, online or solo: as play begins the host deals each human a secret dare for their role
    /// and the map, watches what they do, shouts out anyone who pulls theirs off to the whole lobby, and puts the verdict
    /// in their match results (in solo it is also worth points). Bots get no dares.
    /// </summary>
    public partial class MatchStateNetwork
    {
        private sealed class DareTracker
        {
            public NetworkPlayerCharacter player;
            public DiddyDare dare;
            public DareProgress progress;
            public bool done;
            public int startHealth, spatula, grease, helmet, shopMask;
            public float sugar;
        }

        private readonly Dictionary<ulong, DareTracker> _dares = new Dictionary<ulong, DareTracker>();

        public DiddyDare DareOf(NetworkPlayerCharacter player) => Tracker(player)?.dare ?? DiddyDare.None;
        public bool DareDone(NetworkPlayerCharacter player) => Tracker(player)?.done ?? false;

        private DareTracker Tracker(NetworkPlayerCharacter player) =>
            player != null && _dares.TryGetValue(player.SessionClientId, out var tracker) ? tracker : null;

        private DareMap CurrentDareMap()
        {
            var map = new DareMap { receipts = ReceiptMode.Value };
            foreach (var pickup in FindObjectsByType<WorldItemPickup>(FindObjectsSortMode.None))
                if (pickup.IsSpawned && IsShopItem(pickup.itemType)) { map.shops = true; break; }
            bool cctv = false, fryer = false;
            foreach (var station in FindObjectsByType<HunterStationInteractable>(FindObjectsSortMode.None))
            {
                if (!station.IsSpawned) continue;
                if (station.station == HunterStation.SecurityMonitors) cctv = true; else fryer = true;
            }
            map.stations = cctv && fryer;
            return map;
        }

        private static bool IsShopItem(PickupItemType type) =>
            type == PickupItemType.Spatula || type == PickupItemType.CookingOil || type == PickupItemType.EnergyDrink || type == PickupItemType.Helmet;

        // Roles are assigned and the receipts laid out by now, so each dare fits the player's role and this map.
        private void DealDaresServer()
        {
            _dares.Clear();
            var map = CurrentDareMap();
            foreach (var character in FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None))
            {
                if (!character.IsSpawned || character.IsBot.Value || character.IsRecoveryProxy.Value) continue;
                AssignDareServer(character, DiddyDareRules.Pick(character.Role.Value, map, Random.value));
            }
        }

        /// <summary>Deals (or replaces) one player's dare, telling only that player what it is.</summary>
        public void AssignDareServer(NetworkPlayerCharacter player, DiddyDare dare)
        {
            if (!IsServer || player == null || player.IsBot.Value) return;
            if (dare == DiddyDare.None) { _dares.Remove(player.SessionClientId); return; }
            _dares[player.SessionClientId] = new DareTracker
            {
                player = player, dare = dare, startHealth = player.Health.Value,
                spatula = player.SpatulaDurability.Value, grease = player.GreaseCharges.Value,
                helmet = player.HelmetCharges.Value, sugar = player.SugarRushRemaining.Value,
            };
            DareDealtRpc(dare, RpcTarget.Single(player.OwnerClientId, RpcTargetUse.Temp));
        }

        private void TickDaresServer()
        {
            foreach (var tracker in _dares.Values)
            {
                var player = tracker.player;
                if (player == null || !player.IsSpawned) continue;
                if (player.IsAlive.Value)
                {
                    tracker.progress.hid |= player.IsHidden.Value;
                    tracker.progress.lit |= player.IsFlashlightOn.Value;
                    tracker.progress.stunned |= player.IsStunned.Value;
                    tracker.progress.hurt |= player.Health.Value < tracker.startHealth;
                    // A Combover/Wal-Debt item shows up as a fresh charge on the player.
                    if (player.SpatulaDurability.Value > tracker.spatula) tracker.shopMask |= 1;
                    if (player.GreaseCharges.Value > tracker.grease) tracker.shopMask |= 2;
                    if (player.HelmetCharges.Value > tracker.helmet) tracker.shopMask |= 4;
                    if (player.SugarRushRemaining.Value > tracker.sugar + .5f) tracker.shopMask |= 8;
                    tracker.spatula = player.SpatulaDurability.Value; tracker.grease = player.GreaseCharges.Value;
                    tracker.helmet = player.HelmetCharges.Value; tracker.sugar = player.SugarRushRemaining.Value;
                    int kinds = 0;
                    for (int bit = tracker.shopMask; bit != 0; bit >>= 1) kinds += bit & 1;
                    tracker.progress.shopKinds = kinds;
                }
                tracker.progress.escaped |= player.HasEscaped.Value;
                CheckDareServer(tracker);
            }
        }

        private DareProgress Progress(DareTracker tracker)
        {
            var progress = tracker.progress;
            if (_stats.TryGetValue(tracker.player.SessionClientId, out var counts)) { progress.leaks = counts.leaks; progress.stuns = counts.stuns; }
            return progress;
        }

        // Count dares are done the moment they are reached: shout it out to the whole lobby right then.
        private void CheckDareServer(DareTracker tracker)
        {
            if (tracker == null || tracker.done || tracker.player == null || Phase.Value != MatchPhase.Playing) return;
            if (!DiddyDareRules.AchievedEarly(tracker.dare, Progress(tracker))) return;
            tracker.done = true;
            Announce(AnnouncementKind.Dare, DiddyDareRules.PulledOff(tracker.player.PlayerNameNet.Value.ToString(), tracker.dare));
            DareCompletedRpc(tracker.dare, RpcTarget.Single(tracker.player.OwnerClientId, RpcTargetUse.Temp));
        }

        private void NoteDareStunServer(NetworkPlayerCharacter guest, string weapon)
        {
            var tracker = Tracker(guest);
            if (tracker == null) return;
            if (weapon == GadgetRules.Name(Gadget.AirHorn) || weapon == GadgetRules.Name(Gadget.PaparazziCamera) || weapon == GadgetRules.Name(Gadget.Subpoena))
                tracker.progress.gadgetStuns++;
            CheckDareServer(tracker);
        }

        private void NoteDareLeakServer(NetworkPlayerCharacter guest) => CheckDareServer(Tracker(guest));

        private void NoteDareShredServer(NetworkPlayerCharacter hunter)
        {
            var tracker = Tracker(hunter);
            if (tracker == null) return;
            tracker.progress.shreds++;
            CheckDareServer(tracker);
        }

        /// <summary>The Wal-Debt CCTV or the Combover deep fryer was used.</summary>
        public void NoteDareStationServer(NetworkPlayerCharacter hunter, HunterStation station)
        {
            var tracker = Tracker(hunter);
            if (tracker == null) return;
            if (station == HunterStation.SecurityMonitors) tracker.progress.usedCctv = true; else tracker.progress.usedFryer = true;
        }

        /// <summary>A hunter search pulled a guest out of a hiding spot (closet, cabinet, under the bed...).</summary>
        public void NoteDareDragOutServer()
        {
            if (!IsServer) return;
            foreach (var tracker in _dares.Values)
                if (tracker.player != null && tracker.player.Role.Value == PlayerRole.Hunter) { tracker.progress.dragOuts++; CheckDareServer(tracker); }
        }

        // The match is over: judge the end-of-match dares before the highlights and results go out.
        private void FinalizeDaresServer(MatchWinReason reason)
        {
            if (!IsServer || Phase.Value == MatchPhase.Results) return;
            float seconds = Time.time - _matchStartedAt;
            foreach (var tracker in _dares.Values)
            {
                if (tracker.done || tracker.player == null || !tracker.player.IsSpawned) continue;
                var player = tracker.player;
                var summary = new MatchResultSummary { role = player.Role.Value, reason = reason, alive = player.IsAlive.Value, escaped = player.HasEscaped.Value };
                tracker.done = DiddyDareRules.Met(tracker.dare, summary, seconds, Progress(tracker));
            }
        }

        private string DareHighlights()
        {
            var text = new StringBuilder();
            foreach (var tracker in _dares.Values)
            {
                if (!tracker.done || tracker.player == null) continue;
                text.Append(text.Length == 0 ? "   DARES PULLED OFF: " : ", ")
                    .Append(tracker.player.PlayerNameNet.Value.ToString()).Append(" (").Append(DiddyDareRules.Title(tracker.dare)).Append(')');
            }
            return text.ToString();
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        private void DareDealtRpc(DiddyDare dare, RpcParams rpcParams = default)
        {
            DiddyDares.Dealt(dare);
            Announced?.Invoke(AnnouncementKind.Dare, DiddyDareRules.Dealt(dare));
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        private void DareCompletedRpc(DiddyDare dare, RpcParams rpcParams = default) => DiddyDares.Completed(dare);

        /// <summary>
        /// Server: a player rejoined mid-match on a new connection id. Their leaks, stuns, dare and Diddy turn move over from
        /// the old id, so the results and the highlights still count what they did before the drop.
        /// </summary>
        private void TransferSessionProgressServer(ulong previousClientId, NetworkPlayerCharacter player)
        {
            if (!IsServer || player == null) return;
            ulong current = player.SessionClientId;
            if (current == previousClientId) return;
            if (_stats.TryGetValue(previousClientId, out var stats)) { _stats.Remove(previousClientId); _stats[current] = stats; }
            if (_diddyLastTurn.TryGetValue(previousClientId, out int turn)) { _diddyLastTurn.Remove(previousClientId); _diddyLastTurn[current] = turn; }
            if (_dares.TryGetValue(previousClientId, out var tracker))
            {
                _dares.Remove(previousClientId); _dares[current] = tracker;
                tracker.player = player;
                // Their HUD gets the dare back quietly (no second "dare dealt" shout-out).
                DareRestoredRpc(tracker.dare, tracker.done, RpcTarget.Single(player.OwnerClientId, RpcTargetUse.Temp));
            }
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        private void DareRestoredRpc(DiddyDare dare, bool done, RpcParams rpcParams = default) => DiddyDares.Judged(dare, done);
    }
}
