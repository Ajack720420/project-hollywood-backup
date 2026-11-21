using System.Collections.Generic;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;

namespace ProjectHollywood.UI
{
    public enum MapMarkerKind : byte { Phone, Exit, Receipt, Teammate, Downed, Traitor, Diddy, Event, Table, Trap, Ping, Seen, Find, Scooter }

    public struct MapMarker
    {
        public Vector3 world;
        public Color color;
        public float size;
        /// <summary>Kept on the map's rim when it is out of view (a minimap); otherwise not drawn there.</summary>
        public bool pinned;
        public MapMarkerKind kind;
    }

    /// <summary>
    /// What the local player may see on a map, shared by the corner minimap (MinimapHud) and the full map (PlayerMenuUI's
    /// MAP page) so the two never disagree. Guests: the payphones and, once the Feds come, the way out; receipts lying
    /// about; teammates who aren't hidden. Diddy: his secret traitor, and the free signing tables while he carries
    /// someone. The traitor sees Diddy. Party-event pings for whichever side they're for. Presentation only.
    /// </summary>
    public static class MapMarkers
    {
        public static readonly Color PhoneColor = new Color(1f, .82f, .3f), ReceiptColor = new Color(.95f, .95f, .95f),
            MateColor = new Color(.35f, .75f, 1f), DownColor = new Color(1f, .55f, .2f), DiddyColor = new Color(1f, .3f, .25f),
            ExitColor = new Color(.35f, 1f, .45f), TableColor = new Color(.97f, .78f, .34f), TrapColor = new Color(1f, .5f, .85f),
            ScooterColor = new Color(.16f, .94f, .34f);

        public static void Collect(NetworkPlayerCharacter local, MatchStateNetwork match, List<MapMarker> into)
        {
            if (local == null || match == null) return;
            bool hunter = local.Role.Value == PlayerRole.Hunter, traitor = local.IsTraitor.Value;
            // The open world's gates (to the four maps), and in a map reached from it, the way back out.
            if (match.IsHangout && match.WorldSession.Value)
            {
                if (match.InOpenWorldScene) foreach (var road in HangoutWorldLayout.Roads) Add(into, road.End, ExitColor, 13f, true, MapMarkerKind.Exit);
                else if (WorldExitGate.Active != null) Add(into, WorldExitGate.Active.TriggerCentre, ExitColor, 13f, true, MapMarkerKind.Exit);
            }
            if (match.ReceiptMode.Value)
            {
                // Phones sit at the origin until the match places them.
                if (match.Raid.Value == RaidStage.None)
                {
                    if (match.TipLine(0) != Vector3.zero) Add(into, match.TipLine(0), PhoneColor, 11f, true, MapMarkerKind.Phone);
                    if (match.TipLine(1) != Vector3.zero) Add(into, match.TipLine(1), PhoneColor, 11f, true, MapMarkerKind.Phone);
                    for (int i = 0; i < match.Receipts.Count; i++)
                        if (match.Receipts[i].state == ReceiptState.Available) Add(into, match.Receipts[i].position, ReceiptColor, 7f, false, MapMarkerKind.Receipt);
                }
                for (int b = 0; b < match.BreachCount; b++)
                    if (!hunter || match.DiddyKnowsBreach(b)) Add(into, match.BreachExit(b), ExitColor, 13f, true, MapMarkerKind.Exit);
            }
            foreach (var other in NetworkPlayerCharacter.MechanicsActors)
            {
                if (other == null || other == local || !other.IsSpawned || !other.IsAlive.Value || other.HasEscaped.Value) continue;
                if (other.Role.Value == PlayerRole.Survivor)
                {
                    if (hunter) { if (other.IsTraitor.Value) Add(into, other.transform.position, TableColor, 9f, true, MapMarkerKind.Traitor); continue; }
                    if (other.IsHidden.Value) continue;
                    Add(into, other.transform.position, other.IsDowned ? DownColor : MateColor, 9f, other.IsDowned,
                        other.IsDowned ? MapMarkerKind.Downed : MapMarkerKind.Teammate);
                }
                else if (other.Role.Value == PlayerRole.Hunter && traitor && !other.IsHidden.Value)
                    Add(into, other.transform.position, DiddyColor, 10f, true, MapMarkerKind.Diddy);
            }
            foreach (var ping in PartyEventPresenter.Pings)
                if (ping.forDiddy == hunter && ping.until > Time.time)
                    Add(into, ping.at, ping.color, 11f, true, XRayVision.IsMarker(ping.sender) ? MapMarkerKind.Seen
                        : ShadesPresenter.IsMarker(ping.sender) ? MapMarkerKind.Find : ping.sender != 0 ? MapMarkerKind.Ping : MapMarkerKind.Event);
            if (!hunter && match.IsScooterActive)
            {
                var sc = match.ElectricScooter.Value;
                if (sc.IsParked && sc.HasCharge) Add(into, sc.position, ScooterColor, 9f, false, MapMarkerKind.Scooter);
            }
            if (hunter && match.OilTraps != null)
                for (int i = 0; i < match.OilTraps.Count; i++) Add(into, match.OilTraps[i].position, TrapColor, 7f, false, MapMarkerKind.Trap);
            if (hunter && local.IsCarryingGuest)
                for (int i = 0; i < match.DealTables.Count; i++)
                    if (match.TableFree(i)) Add(into, match.DealTables[i].position, TableColor, 9f, true, MapMarkerKind.Table);
        }

        /// <summary>The full map's legend line for a kind of marker, for the side the local player is on.</summary>
        public static string Describe(MapMarkerKind kind)
        {
            switch (kind)
            {
                case MapMarkerKind.Phone: return "Starlink (upload photos here)";
                case MapMarkerKind.Exit: return MatchStateNetwork.Instance != null && MatchStateNetwork.Instance.IsSpawned && MatchStateNetwork.Instance.WorldSession.Value
                    ? "Gate: everyone heads through together" : "The way out";
                case MapMarkerKind.Receipt: return "Evidence to photograph";
                case MapMarkerKind.Teammate: return "Guest";
                case MapMarkerKind.Downed: return "Guest down";
                case MapMarkerKind.Traitor: return "Your traitor";
                case MapMarkerKind.Diddy: return "Diddy";
                case MapMarkerKind.Event: return "Party event";
                case MapMarkerKind.Table: return "Free signing table";
                case MapMarkerKind.Trap: return "Your slip trap";
                case MapMarkerKind.Ping: return "Guest's ping (red: danger)";
                case MapMarkerKind.Seen: return "Guest your X-ray found (amber: hiding)";
                case MapMarkerKind.Find: return "Your power case / the Blackout Shades";
                case MapMarkerKind.Scooter: return "Electric scooter (limited battery)";
                default: return "";
            }
        }

        private static void Add(List<MapMarker> into, Vector3 world, Color color, float size, bool pinned, MapMarkerKind kind) =>
            into.Add(new MapMarker { world = world, color = color, size = size, pinned = pinned, kind = kind });
    }
}
