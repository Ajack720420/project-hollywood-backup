using System;
using System.Collections.Generic;
using System.Text;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;
using ProjectHollywood.Audio;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using ProjectHollywood.Player;

namespace ProjectHollywood.Networking
{
    [Serializable]
    public struct GadgetSlot : INetworkSerializable, IEquatable<GadgetSlot>
    {
        public Gadget gadget;
        public bool available;
        public Vector3 position;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref gadget);
            serializer.SerializeValue(ref available);
            serializer.SerializeValue(ref position);
        }

        public bool Equals(GadgetSlot other) => gadget == other.gadget && available == other.available && position == other.position;
    }

    /// <summary>Guest stun gadgets plus the per-match stats behind the results highlights.</summary>
    public partial class MatchStateNetwork
    {
        public static event Action<Gadget, Vector3, Vector3, bool> GadgetUsed;
        public static event Action<Vector3> SnitchSpotted;

        public NetworkList<GadgetSlot> Gadgets;
        public NetworkVariable<FixedString512Bytes> MatchHighlights = new NetworkVariable<FixedString512Bytes>(default,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        private readonly Dictionary<int, float> _gadgetRespawnAt = new Dictionary<int, float>();
        private readonly Dictionary<ulong, MatchStats> _stats = new Dictionary<ulong, MatchStats>();
        private int _shredCount;

        private sealed class MatchStats { public string name; public int leaks, stuns, closeCalls; public float meters, hiddenSeconds; }

        // ---------- Spawning ----------

        private List<Vector3> GadgetSpotsServer()
        {
            DiscoverReceiptMapServer();
            var spots = new List<Vector3>(_receiptSpots);
            if (spots.Count >= 4) return spots;
            // Maps without house markers: use hiding approaches, survivor starts and supply spots.
            foreach (var spot in FindObjectsByType<HidingSpotInteractable>(FindObjectsSortMode.None))
                if (spot.entryPoint) spots.Add(spot.entryPoint.position);
            if (survivorSpawnPoints != null) foreach (var t in survivorSpawnPoints) if (t) spots.Add(t.position);
            foreach (var pickup in FindObjectsByType<WorldItemPickup>(FindObjectsSortMode.None)) spots.Add(pickup.transform.position);
            return spots;
        }

        private void SpawnGadgetsServer()
        {
            var spots = GadgetSpotsServer();
            if (spots.Count == 0) return;
            var rng = new System.Random(Environment.TickCount ^ 0x5eed);
            var used = new HashSet<int>();
            int offset = rng.Next(3);
            for (int i = 0; i < GadgetRules.FieldCount; i++)
                Gadgets.Add(new GadgetSlot { gadget = GadgetRules.ForSlot(offset + i), available = true, position = SpreadGadgetSpot(spots, used, rng) });
            // One freeze ray and one time gun on the map at a time, at their own spots.
            Vector3 freeze = ArsenalSpotServer(rng, Vector3.one * 9999f);
            Gadgets.Add(new GadgetSlot { gadget = Gadget.FreezeRay, available = true, position = freeze });
            Gadgets.Add(new GadgetSlot { gadget = Gadget.TimeGun, available = true, position = ArsenalSpotServer(rng, freeze) });
        }

        private void TickGadgetsServer()
        {
            if (_gadgetRespawnAt.Count == 0) return;
            var due = new List<int>();
            foreach (var pair in _gadgetRespawnAt) if (Time.time >= pair.Value) due.Add(pair.Key);
            if (due.Count == 0) return;
            var spots = GadgetSpotsServer();
            var rng = new System.Random(Environment.TickCount);
            foreach (int index in due)
            {
                _gadgetRespawnAt.Remove(index);
                if (index >= Gadgets.Count || spots.Count == 0) continue;
                var kind = Gadgets[index].gadget;
                if (GadgetRules.IsArsenal(kind)) { Gadgets[index] = new GadgetSlot { gadget = kind, available = true, position = ArsenalSpotServer(rng, Gadgets[index].position) }; continue; }
                Gadgets[index] = new GadgetSlot { gadget = GadgetRules.ForSlot(rng.Next(3)), available = true, position = SpreadGadgetSpot(spots, new HashSet<int>(), rng, index) };
            }
        }

        // Gadgets are spread like the evidence (EvidencePacingRules): the best of a few random spots, scored by how far it is
        // from the other gadgets lying about, so a whole kit doesn't turn up in one room.
        private Vector3 SpreadGadgetSpot(List<Vector3> spots, HashSet<int> used, System.Random rng, int skip = -1)
        {
            var others = new List<Vector3>();
            for (int i = 0; i < Gadgets.Count; i++) if (i != skip && Gadgets[i].available) others.Add(Gadgets[i].position);
            var tried = new HashSet<int>(used);
            float cap = (LandmarkMap ?? MapLandmarks.Current).Spacing.pieceGap * 2f;
            Vector3 best = default; int bestSpot = -1; float bestScore = float.NegativeInfinity;
            for (int k = 0; k < 6; k++)
            {
                if (!TrySpotPosition(spots, null, tried, rng, null, out var candidate, out int spot)) break;
                float score = EvidencePacingRules.Nearest(candidate, others, cap) + (float)rng.NextDouble() * cap * .25f;
                if (score > bestScore) { bestScore = score; best = candidate; bestSpot = spot; }
            }
            if (bestSpot < 0) return RandomSpotPosition(spots, used, rng);
            used.Add(bestSpot);
            return best;
        }

        private void ClearGadgetsServer()
        {
            _gadgetRespawnAt.Clear();
            if (Gadgets != null) Gadgets.Clear();
            _stats.Clear();
            _shredCount = 0;
            MatchHighlights.Value = default;
        }

        // ---------- Pickup ----------

        public bool CanGrabGadget(NetworkPlayerCharacter player, int index)
        {
            if (player == null || index < 0 || index >= Gadgets.Count || !Gadgets[index].available) return false;
            if (Phase.Value != MatchPhase.Playing || player.Role.Value != PlayerRole.Survivor || !player.IsAlive.Value || player.IsHidden.Value || player.IsDealt) return false;
            if (HorizontalDistance(player.transform.position, Gadgets[index].position) > GadgetRules.PickupRange) return false;
            // Both manual and automatic pickup must respect floors and walls, even when their horizontal reach overlaps.
            if (Mathf.Abs(player.transform.position.y - Gadgets[index].position.y) > AutoPickupRules.HeightReach ||
                !GameplayPhysics.HasLineOfSight(player.transform.position + Vector3.up * .9f,
                    Gadgets[index].position + Vector3.up * .5f, player.transform, null)) return false;
            if (Gadgets[index].gadget == Gadget.FreezeRay) return player.FreezeCharges.Value < YNArsenalRules.MaxFreezeCharges;
            if (Gadgets[index].gadget == Gadget.TimeGun) return player.TimeCharges.Value < YNArsenalRules.MaxTimeCharges;
            var held = player.HeldGadget.Value;
            return held == Gadget.None || (held == Gadgets[index].gadget && player.GadgetCharges.Value < GadgetRules.Charges(held));
        }

        public void GrabGadgetServer(NetworkPlayerCharacter player, int index, bool equip = true)
        {
            if (!IsServer || player == null || !player.CanActServer || !CanGrabGadget(player, index)) return;
            var slot = Gadgets[index];
            if (slot.gadget == Gadget.FreezeRay) player.FreezeCharges.Value += GadgetRules.Charges(slot.gadget);
            else if (slot.gadget == Gadget.TimeGun) player.TimeCharges.Value += GadgetRules.Charges(slot.gadget);
            else { player.HeldGadget.Value = slot.gadget; player.GadgetCharges.Value = GadgetRules.Charges(slot.gadget); }
            if (equip && GadgetRules.IsArsenal(slot.gadget)) player.EquippedSurvivorWeapon.Value = slot.gadget == Gadget.TimeGun ? SurvivorWeapon.TimeGun : SurvivorWeapon.FreezeRay;
            slot.available = false;
            Gadgets[index] = slot;
            _gadgetRespawnAt[index] = Time.time + (GadgetRules.IsArsenal(slot.gadget) ? GadgetRules.ArsenalRespawnSeconds : GadgetRules.RespawnSeconds);
            PlaySoundRpc(SoundCue.ItemPickup, slot.position);
            player.PresentInteractionServer(InteractionKind.Pickup);
        }

        // ---------- Stuns, stats, highlights ----------

        private MatchStats Stats(NetworkPlayerCharacter player)
        {
            ulong id = player.SessionClientId;
            if (!_stats.TryGetValue(id, out var stats)) _stats[id] = stats = new MatchStats();
            stats.name = player.PlayerNameNet.Value.ToString();
            return stats;
        }

        public void ReportDiddyStunServer(NetworkPlayerCharacter guest, string weapon)
        {
            if (!IsServer || guest == null) return;
            guest.SayServer(VoiceLine.HitDiddy);
            Stats(guest).stuns++;
            NoteDareStunServer(guest, weapon);
            Announce(AnnouncementKind.Stun, string.Format(ReceiptRules.Pick(GadgetRules.StunAnnouncements, _announceSeed++),
                guest.PlayerNameNet.Value.ToString(), weapon));
        }

        private void CountLeakServer(NetworkPlayerCharacter guest) { if (guest != null) { Stats(guest).leaks++; NoteDareLeakServer(guest); } }

        private void BuildHighlightsServer()
        {
            MatchStats snitch = null, stuntman = null;
            foreach (var stats in _stats.Values)
            {
                if (stats.leaks > 0 && (snitch == null || stats.leaks > snitch.leaks)) snitch = stats;
                if (stats.stuns > 0 && (stuntman == null || stats.stuns > stuntman.stuns)) stuntman = stats;
            }
            int signed = 0;
            foreach (var p in Players) if (p.role == PlayerRole.Survivor && ((!p.isAlive && !IsEscaped(p.clientId)) || IsTraitorSession(p.clientId))) signed++;
            var text = new StringBuilder();
            if (snitch != null) text.Append($"TOP UPLOADER: {snitch.name} ({snitch.leaks} photo{(snitch.leaks == 1 ? "" : "s")})   ");
            if (stuntman != null) text.Append($"STUNTMAN: {stuntman.name} ({stuntman.stuns} Diddy stun{(stuntman.stuns == 1 ? "" : "s")})   ");
            text.Append(AwardsHighlights());
            text.Append($"DIDDY: {signed} guest{(signed == 1 ? "" : "s")} signed");
            if (_shredCount > 0) text.Append($", {_shredCount} piece{(_shredCount == 1 ? "" : "s")} of evidence destroyed");
            text.Append(DareHighlights());
            string value = text.ToString();
            if (value.Length > 420) value = value.Substring(0, 420);
            MatchHighlights.Value = new FixedString512Bytes(value);
        }

        // ---------- Presentation ----------

        public void PresentGadgetServer(Gadget gadget, Vector3 from, Vector3 to, bool hit)
        {
            if (IsServer) GadgetFxRpc(gadget, from, to, hit);
        }

        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        private void GadgetFxRpc(Gadget gadget, Vector3 from, Vector3 to, bool hit)
        {
            if (AudioManager.Instance != null)
            {
                var cue = gadget == Gadget.PaparazziCamera ? SoundCue.CameraFlash : gadget == Gadget.AirHorn ? SoundCue.AirHorn : SoundCue.BabyOilThrow;
                AudioManager.Instance.Play3D(cue, from, gadget == Gadget.AirHorn ? 45f : 25f);
                if (hit) AudioManager.Instance.Play3D(SoundCue.BatStunHit, to, 30f);
            }
            GadgetUsed?.Invoke(gadget, from, to, hit);
            if (hit) ShoutHeard?.Invoke(to, GadgetRules.HitLine(gadget));
        }

        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        private void SnitchSpottedRpc(Vector3 position) => SnitchSpotted?.Invoke(position);
    }
}
