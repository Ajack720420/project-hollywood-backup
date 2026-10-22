using System.Collections.Generic;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Player;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

namespace ProjectHollywood.Networking
{
    // The 360 Deal's shared state (DealRules): the signing tables, who is sat at each, the announcements, and the rule
    // that ends it when nobody is left on their feet. It runs alongside the receipts game on the Detroit map.
    public partial class MatchStateNetwork
    {
        public NetworkList<DealTableSlot> DealTables;
        private float _dealCheckAt;
        private string _signingLine;

        /// <summary>The 360 Deal is on: a receipts match is being played and the tables are out.</summary>
        public bool DealActive => IsSpawned && ReceiptMode.Value && DealTables != null && DealTables.Count > 0 && Phase.Value == MatchPhase.Playing;

        private void InitDeal() => DealTables = new NetworkList<DealTableSlot>();

        public string TableLabel(int index) => index >= 0 && DealTables != null && index < DealTables.Count ? DealRules.TableLabel(DealTables[index].label) : "A SIGNING TABLE";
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
            BotNavigationWorld.EnsureReady();
            for (int i = 0; i < DealRules.Tables.Length; i++)
            {
                var spot = DealRules.Tables[i];
                if (!NavMesh.SamplePosition(spot.position, out var hit, 1.5f, NavMesh.AllAreas) || Mathf.Abs(hit.position.y - spot.position.y) > .8f) continue;
                DealTables.Add(new DealTableSlot { position = hit.position, yaw = spot.yaw, label = (byte)i, occupant = DealRules.NoOne });
            }
            SessionController.Instance?.WriteTelemetry($"DEAL_BEGIN tables={DealTables.Count}");
        }

        private void ClearDealTablesServer()
        {
            if (IsServer && DealTables != null) DealTables.Clear();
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
            // Nobody left on their feet to come for anyone: every open contract is signed.
            int standing = 0; List<NetworkPlayerCharacter> dealt = null;
            foreach (var c in NetworkPlayerCharacter.MechanicsActors)
            {
                if (c == null || !c.IsSpawned || c.Role.Value != PlayerRole.Survivor || !c.IsAlive.Value) continue;
                if (c.IsFreeGuest) standing++;
                else if (c.IsDealt) (dealt ??= new List<NetworkPlayerCharacter>()).Add(c);
            }
            if (standing > 0 || dealt == null) return;
            Announce(AnnouncementKind.Deal, "NOBODY LEFT STANDING. EVERY CONTRACT GETS SIGNED.");
            foreach (var guest in dealt) if (guest != null && guest.IsDealt) guest.SignDealServer();
        }

        private string Name(NetworkPlayerCharacter c) => c != null ? c.PlayerNameNet.Value.ToString().ToUpperInvariant() : "SOMEBODY";

        public void OnGuestDownedServer(NetworkPlayerCharacter guest, ulong attackerId)
        {
            SyncPlayerStatsServer(guest);
            SessionController.Instance?.WriteTelemetry($"DEAL_DOWN victim={guest.PlayerNameNet.Value} attacker={attackerId}");
            Announce(AnnouncementKind.Deal, string.Format(ReceiptRules.Pick(DealRules.DownLines, _announceSeed++), Name(guest)));
        }

        public void OnGuestPickedUpServer(NetworkPlayerCharacter guest, NetworkPlayerCharacter diddy)
        {
            SessionController.Instance?.WriteTelemetry($"DEAL_PICKUP victim={guest.PlayerNameNet.Value}");
            Announce(AnnouncementKind.Deal, $"DIDDY PICKED {Name(guest)} UP. HE'S TAKING THEM TO SIGN.");
        }

        public void OnGuestDroppedServer(NetworkPlayerCharacter guest, NetworkPlayerCharacter diddy, bool freed)
        {
            SessionController.Instance?.WriteTelemetry($"DEAL_DROP victim={guest.PlayerNameNet.Value} freed={freed}");
            if (freed && !guest.IsDealt) Announce(AnnouncementKind.Deal, $"DIDDY DROPPED {Name(guest)}. RUN!");
        }

        public void OnGuestTabledServer(NetworkPlayerCharacter guest, int table)
        {
            int seconds = Mathf.CeilToInt(guest.DealRemaining);
            SessionController.Instance?.WriteTelemetry($"DEAL_TABLE victim={guest.PlayerNameNet.Value} table={TableLabel(table)} strikes={guest.Deal.Value.strikes}");
            Announce(AnnouncementKind.Deal, guest.Deal.Value.strikes >= DealRules.StrikesToSign
                ? $"{Name(guest)} IS BACK AT {TableLabel(table)}. NO SECOND CHANCES."
                : string.Format(ReceiptRules.Pick(DealRules.TableLines, _announceSeed++), Name(guest), TableLabel(table), seconds));
        }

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

        public void OnGuestCameToServer(NetworkPlayerCharacter guest) =>
            Announce(AnnouncementKind.Deal, $"{Name(guest)} GOT BACK UP ON THEIR OWN.");

        public void OnGuestWriggledFreeServer(NetworkPlayerCharacter guest)
        {
            SessionController.Instance?.WriteTelemetry($"DEAL_WRIGGLE victim={guest.PlayerNameNet.Value}");
            Announce(AnnouncementKind.Deal, $"{Name(guest)} WRIGGLED OUT OF DIDDY'S ARMS.");
        }

        /// <summary>The next elimination announcement is this signing.</summary>
        public void NoteSigningServer(NetworkPlayerCharacter guest, int table) =>
            _signingLine = table >= 0 ? $"{Name(guest)} SIGNED THE 360 DEAL AT {TableLabel(table)}." : $"{Name(guest)} SIGNED THE 360 DEAL.";
    }
}
