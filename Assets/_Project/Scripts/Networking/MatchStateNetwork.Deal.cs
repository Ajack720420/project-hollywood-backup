using System;
using System.Collections.Generic;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Player;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

namespace ProjectHollywood.Networking
{
    // The 360 Deal's shared state (DealRules): the signing tables, who is sat at each, the match's one signature and the
    // secret traitor it makes, the announcements (which never give the traitor away), and the rule that ends it when no
    // loyal guest is left on their feet. It runs alongside the receipts game on the Detroit map.
    public partial class MatchStateNetwork
    {
        public NetworkList<DealTableSlot> DealTables;
        /// <summary>Diddy has had his one signature this match.</summary>
        public NetworkVariable<bool> DealSigned = new NetworkVariable<bool>(false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        /// <summary>The traitor's latest tip-off for Diddy's HUD: where, what, and until when (server time).</summary>
        public NetworkVariable<Vector3> TraitorTipAt = new NetworkVariable<Vector3>(Vector3.zero, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public NetworkVariable<FixedString64Bytes> TraitorTipLabel = new NetworkVariable<FixedString64Bytes>(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public NetworkVariable<double> TraitorTipUntil = new NetworkVariable<double>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        /// <summary>Server: the traitor tipped Diddy off about a spot (a bot Diddy goes and looks).</summary>
        public static event Action<Vector3> TraitorTip;

        private float _dealCheckAt;
        private string _signingLine;

        /// <summary>The 360 Deal is on: a receipts match is being played and the tables are out.</summary>
        public bool DealActive => IsSpawned && ReceiptMode.Value && DealTables != null && DealTables.Count > 0 && Phase.Value == MatchPhase.Playing;

        /// <summary>Diddy can offer the deal: he hasn't had his signature, and nobody is in his arms or at a table already.</summary>
        public bool CanOfferDeal
        {
            get
            {
                if (!DealActive || DealSigned.Value) return false;
                for (int i = 0; i < DealTables.Count; i++) if (DealTables[i].occupant != DealRules.NoOne) return false;
                foreach (var c in NetworkPlayerCharacter.MechanicsActors) if (c != null && c.IsSpawned && c.IsCarryingGuest) return false;
                return true;
            }
        }

        public bool TraitorTipLive => IsSpawned && MatchClock.Now(NetworkManager) < TraitorTipUntil.Value;

        private void InitDeal() => DealTables = new NetworkList<DealTableSlot>();

        public string TableLabel(int index) => index >= 0 && DealTables != null && index < DealTables.Count ? DealRules.TableLabel((LandmarkMap ?? MapLandmarks.Detroit).dealTables, DealTables[index].label) : "A SIGNING TABLE";
        public bool TableFree(int index) => index >= 0 && DealTables != null && index < DealTables.Count && DealTables[index].occupant == DealRules.NoOne;

        /// <summary>The free table nearest <paramref name="from"/> within <paramref name="range"/> metres (flat), or -1.</summary>
        public int NearestFreeTable(Vector3 from, float range)
        {
            int best = -1; float bestDistance = range;
            for (int i = 0; DealTables != null && i < DealTables.Count; i++)
            {
                if (DealTables[i].occupant != DealRules.NoOne) continue;
                Vector3 d = DealTables[i].position - from;
                if (!float.IsPositiveInfinity(range) && Mathf.Abs(d.y) > 1.6f) continue;
                float distance = new Vector2(d.x, d.z).magnitude + (float.IsPositiveInfinity(range) ? Mathf.Abs(d.y) * 3f : 0f);
                if (distance <= bestDistance) { bestDistance = distance; best = i; }
            }
            return best;
        }

        public void OccupyTableServer(int index, NetworkPlayerCharacter guest)
        {
            if (!IsServer || index < 0 || index >= DealTables.Count) return;
            var slot = DealTables[index]; slot.occupant = guest != null ? guest.NetworkObjectId : DealRules.NoOne; DealTables[index] = slot;
        }

        public void ReleaseTableServer(int index)
        {
            if (!IsServer || index < 0 || index >= DealTables.Count || DealTables[index].occupant == DealRules.NoOne) return;
            var slot = DealTables[index]; slot.occupant = DealRules.NoOne; DealTables[index] = slot;
        }

        // Called once the receipts game is set up: lay out the tables that are reachable on this map.
        private void BeginDealServer()
        {
            DealTables.Clear();
            DealSigned.Value = false; TraitorTipUntil.Value = 0;
            BotNavigationWorld.EnsureReady();
            var tables = (LandmarkMap ?? MapLandmarks.Detroit).dealTables;
            for (int i = 0; i < tables.Length; i++)
            {
                var spot = tables[i];
                if (!NavMesh.SamplePosition(spot.position, out var hit, 1.5f, NavMesh.AllAreas) || Mathf.Abs(hit.position.y - spot.position.y) > .8f) continue;
                DealTables.Add(new DealTableSlot { position = hit.position, yaw = spot.yaw, label = (byte)i, occupant = DealRules.NoOne });
            }
            SessionController.Instance?.WriteTelemetry($"DEAL_BEGIN tables={DealTables.Count}");
            PlaceShadesServer();
        }

        private void ClearDealTablesServer()
        {
            if (IsServer && DealTables != null) DealTables.Clear();
            if (IsServer) { DealSigned.Value = false; TraitorTipUntil.Value = 0; }
            ClearPowersServer();
            _signingLine = null;
        }

        private void TickDealServer()
        {
            if (!DealActive || Time.time < _dealCheckAt) return;
            _dealCheckAt = Time.time + .25f;
            // A table whose guest has gone (signed, freed, left) is free again.
            for (int i = 0; i < DealTables.Count; i++)
            {
                ulong occupant = DealTables[i].occupant;
                if (occupant == DealRules.NoOne) continue;
                var guest = NetworkPlayerCharacter.ById(occupant);
                if (guest == null || !guest.IsTabled || guest.DealTable != i) ReleaseTableServer(i);
            }
            // No loyal guest left on their feet to come for anyone: everyone still down or at a table is finished.
            int standing = 0; List<NetworkPlayerCharacter> dealt = null;
            foreach (var c in NetworkPlayerCharacter.MechanicsActors)
            {
                if (c == null || !c.IsSpawned || !c.IsLoyalGuest || !c.IsAlive.Value) continue;
                if (c.IsFreeGuest) standing++;
                else if (c.IsDealt) (dealt ??= new List<NetworkPlayerCharacter>()).Add(c);
            }
            if (standing > 0 || dealt == null) return;
            Announce(AnnouncementKind.Deal, "NOBODY LEFT STANDING. DIDDY FINISHES IT.");
            foreach (var guest in dealt) if (guest != null && guest.IsDealt) guest.FinishDownedServer(HunterClientId.Value);
        }

        /// <summary>Server: is this session player Diddy's traitor? (They lose and win with him.)</summary>
        public bool IsTraitorSession(ulong sessionClientId)
        {
            foreach (var c in NetworkPlayerCharacter.MechanicsActors)
                if (c != null && c.IsSpawned && c.SessionClientId == sessionClientId) return c.IsTraitor.Value;
            return false;
        }

        private string Name(NetworkPlayerCharacter c) => c != null ? c.PlayerNameNet.Value.ToString().ToUpperInvariant() : "SOMEBODY";

        // Every way back up that isn't a teammate's doing reads the same to the room, signing included.
        private void BackOnFeet(NetworkPlayerCharacter guest) => Announce(AnnouncementKind.Deal, $"{Name(guest)} IS BACK ON THEIR FEET.");

        // Diddy (every human hunter) gets the truth privately.
        private void TellDiddy(string message)
        {
            foreach (var c in NetworkPlayerCharacter.MechanicsActors)
                if (c != null && c.IsSpawned && c.Role.Value == PlayerRole.Hunter) c.ItemNoticeRpc(new FixedString128Bytes(message));
        }

        public void OnGuestDownedServer(NetworkPlayerCharacter guest, ulong attackerId)
        {
            SyncPlayerStatsServer(guest);
            SessionController.Instance?.WriteTelemetry($"DEAL_DOWN victim={guest.PlayerNameNet.Value} attacker={attackerId}");
            Announce(AnnouncementKind.Deal, string.Format(ReceiptRules.Pick(DealRules.DownLines, _announceSeed++), Name(guest)));
        }

        // Carries and tables are only seen by whoever is there to see them (the HUD's spotted markers); nothing is announced.
        public void OnGuestPickedUpServer(NetworkPlayerCharacter guest, NetworkPlayerCharacter diddy) =>
            SessionController.Instance?.WriteTelemetry($"DEAL_PICKUP victim={guest.PlayerNameNet.Value}");

        public void OnGuestDroppedServer(NetworkPlayerCharacter guest, NetworkPlayerCharacter diddy, bool freed)
        {
            SessionController.Instance?.WriteTelemetry($"DEAL_DROP victim={guest.PlayerNameNet.Value} freed={freed}");
            if (freed && !guest.IsDealt) BackOnFeet(guest);
        }

        public void OnGuestTabledServer(NetworkPlayerCharacter guest, int table) =>
            SessionController.Instance?.WriteTelemetry($"DEAL_TABLE victim={guest.PlayerNameNet.Value} table={TableLabel(table)} strikes={guest.Deal.Value.strikes}");

        public void OnGuestHelpedUpServer(NetworkPlayerCharacter guest, NetworkPlayerCharacter helper)
        {
            SessionController.Instance?.WriteTelemetry($"DEAL_HELPED victim={guest.PlayerNameNet.Value} helper={helper.PlayerNameNet.Value}");
            Announce(AnnouncementKind.Deal, $"{Name(helper)} GOT {Name(guest)} BACK ON THEIR FEET.");
        }

        public void OnGuestFreedServer(NetworkPlayerCharacter guest, NetworkPlayerCharacter rescuer)
        {
            SessionController.Instance?.WriteTelemetry($"DEAL_FREED victim={guest.PlayerNameNet.Value} rescuer={(rescuer != null ? rescuer.PlayerNameNet.Value.ToString() : "-")}");
            Announce(AnnouncementKind.Deal, string.Format(ReceiptRules.Pick(DealRules.FreedLines, _announceSeed++), Name(guest), Name(rescuer)));
        }

        public void OnGuestCameToServer(NetworkPlayerCharacter guest) => BackOnFeet(guest);

        public void OnGuestWriggledFreeServer(NetworkPlayerCharacter guest)
        {
            SessionController.Instance?.WriteTelemetry($"DEAL_WRIGGLE victim={guest.PlayerNameNet.Value}");
            // The drop already said they're back up (OnGuestDroppedServer).
        }

        /// <summary>The match's one signature: the room hears what it always hears; Diddy and the traitor hear the truth.</summary>
        public void OnGuestSignedServer(NetworkPlayerCharacter guest, int table)
        {
            DealSigned.Value = true;
            SessionController.Instance?.WriteTelemetry($"DEAL_SIGNED traitor={guest.PlayerNameNet.Value} table={TableLabel(table)}");
            BackOnFeet(guest);
            TellDiddy($"{Name(guest)} SIGNED. THEY WORK FOR YOU NOW — THE OTHERS DON'T KNOW");
            guest.ItemNoticeRpc(new FixedString128Bytes("YOU SIGNED THE 360 DEAL. YOU WORK FOR DIDDY NOW. DON'T GET CAUGHT."));
            SyncPlayerStatsServer(guest);
            EvaluateMatchContinuationServer();
        }

        public void OnTraitorTripServer(NetworkPlayerCharacter traitor, NetworkPlayerCharacter guest)
        {
            SessionController.Instance?.WriteTelemetry($"TRAITOR_TRIP traitor={traitor.PlayerNameNet.Value} victim={guest.PlayerNameNet.Value}");
            TipDiddyServer(guest.transform.position, $"{Name(guest)} TRIPPED");
        }

        public void OnTraitorLockedServer(NetworkPlayerCharacter traitor, Vector3 where, string what)
        {
            SessionController.Instance?.WriteTelemetry($"TRAITOR_LOCK traitor={traitor.PlayerNameNet.Value} what={what}");
            TipDiddyServer(where, what);
        }

        private void TipDiddyServer(Vector3 where, string what)
        {
            TraitorTipAt.Value = where;
            TraitorTipLabel.Value = new FixedString64Bytes(what.Length > 60 ? what.Substring(0, 60) : what);
            TraitorTipUntil.Value = MatchClock.Now(NetworkManager) + DealRules.TraitorPingSeconds;
            TellDiddy($"YOUR TRAITOR: {what}");
            TraitorTip?.Invoke(where);
        }

        /// <summary>The next elimination announcement is Diddy finishing this guest off.</summary>
        public void NoteFinishedServer(NetworkPlayerCharacter guest) => _signingLine = $"DIDDY FINISHED {Name(guest)}.";

        // The results screen gives the traitor away.
        private void RevealTraitorServer()
        {
            foreach (var c in NetworkPlayerCharacter.MechanicsActors)
                if (c != null && c.IsSpawned && c.IsTraitor.Value)
                    Announce(AnnouncementKind.Deal, $"{Name(c)} SIGNED THE 360 DEAL. THEY WORKED FOR DIDDY ALL ALONG.");
        }
    }
}
