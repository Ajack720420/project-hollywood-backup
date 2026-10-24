using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using ProjectHollywood.Audio;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Player;

namespace ProjectHollywood.Networking
{
    [Serializable]
    public struct BarricadeSlot : INetworkSerializable, IEquatable<BarricadeSlot>
    {
        public Vector3 position;
        public float yaw, height;
        public byte kind, chops;
        public BarricadeState state;
        public double changedAt;

        public Vector3 Fall => Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
        public Vector3 Along => Quaternion.Euler(0f, yaw, 0f) * Vector3.right;
        public float Width => BarricadeRules.Width(kind);
        public float Depth => BarricadeRules.Depth(kind);
        public Vector3 FallenCentre => position + Fall * (Depth * .5f + height * .5f);

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref position); serializer.SerializeValue(ref yaw); serializer.SerializeValue(ref height);
            serializer.SerializeValue(ref kind); serializer.SerializeValue(ref chops); serializer.SerializeValue(ref state);
            serializer.SerializeValue(ref changedAt);
        }

        public bool Equals(BarricadeSlot other) => position == other.position && yaw == other.yaw && height == other.height && kind == other.kind &&
            chops == other.chops && state == other.state && changedAt == other.changedAt;
    }

    /// <summary>
    /// Knock-over barricades (BarricadeRules), host-authoritative. Placed once per map by BarricadePlanner and reset
    /// standing every match. A guest pulls one over: it falls across the passage, stunning Diddy if he is under it and
    /// shoving anyone caught there out to their own side. Fallen, guests vault it and Diddy chops through it. Bots use
    /// them too: a guest bot pulls one between itself and Diddy, and bots that walk into a fallen one vault or chop.
    /// Every peer draws them and builds their colliders from this list (BarricadeWorldPresenter).
    /// </summary>
    public partial class MatchStateNetwork
    {
        public NetworkList<BarricadeSlot> Barricades;
        public static event Action<int, bool> BarricadeDropped; // index, stunned Diddy

        private static string _barricadeScene;
        private static List<BarricadePlanner.Spot> _barricadeSpots;
        private readonly Dictionary<NetworkPlayerCharacter, float> _barricadeBotCooldown = new Dictionary<NetworkPlayerCharacter, float>();

        private double BarricadeNow => NetworkManager != null ? MatchClock.Now(NetworkManager) : Time.timeAsDouble;

        private void SpawnBarricadesServer()
        {
            ClearBarricadesServer();
            string scene = gameObject.scene.name;
            if (_barricadeSpots == null || _barricadeScene != scene)
            {
                var keepClear = new List<Vector3>();
                if (survivorSpawnPoints != null) foreach (var s in survivorSpawnPoints) if (s) keepClear.Add(s.position);
                if (hunterSpawnPoints != null) foreach (var s in hunterSpawnPoints) if (s) keepClear.Add(s.position);
                var started = Time.realtimeSinceStartup;
                // Tip-line phones go up in a booth: never stand a barricade where a booth could be, or where callers queue.
                var phones = new List<Vector3>();
                foreach (var phone in MapLandmarks.Phones) phones.Add(phone.position);
                _barricadeSpots = BarricadePlanner.Find(keepClear, scene.GetHashCode(), phones);
                _barricadeScene = scene;
                SessionController.Instance?.WriteTelemetry($"BARRICADES planned={_barricadeSpots.Count} ms={(Time.realtimeSinceStartup - started) * 1000f:0} {BarricadePlanner.LastReport}");
                Debug.Log($"[Barricades] {BarricadePlanner.LastReport} in {(Time.realtimeSinceStartup - started) * 1000f:0} ms");
            }
            for (int i = 0; i < _barricadeSpots.Count; i++)
            {
                var spot = _barricadeSpots[i];
                Barricades.Add(new BarricadeSlot { position = spot.position, yaw = spot.Yaw, height = spot.height, kind = (byte)spot.kind,
                    state = BarricadeState.Standing, changedAt = BarricadeNow });
            }
        }

        private void ClearBarricadesServer()
        {
            if (Barricades != null && IsServer) Barricades.Clear();
            _barricadeBotCooldown.Clear();
        }

        public bool CanPullBarricade(NetworkPlayerCharacter player, int index) =>
            player != null && index >= 0 && index < Barricades.Count && Barricades[index].state == BarricadeState.Standing &&
            Phase.Value == MatchPhase.Playing && player.Role.Value == PlayerRole.Survivor && !player.IsTraitor.Value && player.IsAlive.Value &&
            !player.IsHidden.Value && !player.IsDealt && DistanceToStanding(Barricades[index], player.transform.position) <= BarricadeRules.PullReach + .4f;

        public bool CanCrossBarricade(NetworkPlayerCharacter player, int index) =>
            player != null && index >= 0 && index < Barricades.Count && Barricades[index].state == BarricadeState.Down &&
            Phase.Value == MatchPhase.Playing && player.IsAlive.Value && !player.IsHidden.Value && !player.IsDealt &&
            (player.Role.Value == PlayerRole.Survivor || player.Role.Value == PlayerRole.Hunter);

        /// <summary>Server: a guest pulls it over.</summary>
        public void PullBarricadeServer(NetworkPlayerCharacter guest, int index)
        {
            if (!IsServer || !guest.CanActServer || !CanPullBarricade(guest, index)) return;
            var slot = Barricades[index];
            slot.state = BarricadeState.Down; slot.changedAt = BarricadeNow;
            Barricades[index] = slot;
            guest.PresentInteractionServer(InteractionKind.Door);
            PlaySoundRpc(SoundCue.BarricadeCrash, slot.FallenCentre);

            // Everyone under it is pushed out to the side they were on; Diddy goes down with a stun.
            bool flattened = false;
            foreach (var actor in NetworkPlayerCharacter.MechanicsActors)
            {
                if (actor == null || !actor.IsSpawned || !actor.IsAlive.Value || actor.IsHidden.Value || !UnderFallen(slot, actor.transform.position, .45f)) continue;
                float side = Vector3.Dot(actor.transform.position - slot.FallenCentre, slot.Along);
                Vector3 outside = actor.transform.position + slot.Along * ((side >= 0f ? 1f : -1f) * (slot.Width * .5f + .6f) - side);
                actor.TeleportServer(outside, actor.transform.eulerAngles.y);
                if (actor.Role.Value != PlayerRole.Hunter) continue;
                actor.ApplyStunServer(BarricadeRules.StunSeconds);
                flattened = true;
            }
            if (flattened)
            {
                ReportDiddyStunServer(guest, BarricadeRules.Name(slot.kind));
                guest.PresentCombatFeedbackRpc(CombatFeedbackKind.Stun, slot.FallenCentre, 0);
                guest.ItemNoticeRpc($"THE {BarricadeRules.Name(slot.kind)} FLATTENED DIDDY");
                PlaySoundRpc(SoundCue.BatStunHit, slot.FallenCentre);
            }
            BarricadeDroppedRpc(index, flattened);
        }

        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        private void BarricadeDroppedRpc(int index, bool flattened) => BarricadeDropped?.Invoke(index, flattened);

        /// <summary>Server: a guest vaults a fallen one, from their side to the other.</summary>
        public void VaultBarricadeServer(NetworkPlayerCharacter guest, int index, Transform obstacle)
        {
            if (!IsServer || guest.Role.Value != PlayerRole.Survivor || !CanCrossBarricade(guest, index)) return;
            var slot = Barricades[index];
            Vector3 offset = guest.transform.position - slot.FallenCentre;
            float side = Vector3.Dot(offset, slot.Along), across = Mathf.Clamp(Vector3.Dot(offset, slot.Fall), -slot.height * .5f + .3f, slot.height * .5f - .3f);
            // Land straight over, or a little to either side of that if someone (or something) is standing there.
            foreach (float shift in new[] { 0f, .5f, -.5f, 1f, -1f })
            {
                float a = Mathf.Clamp(across + shift, -slot.height * .5f + .3f, slot.height * .5f - .3f);
                Vector3 destination = slot.FallenCentre + slot.Fall * a - slot.Along * ((side >= 0f ? 1f : -1f) * (slot.Width * .5f + BarricadeRules.VaultClear));
                destination.y = guest.transform.position.y;
                if (!GameplayPhysics.CanOccupy(destination, 1.8f, .4f, guest.transform)) continue;
                guest.PerformVaultServer(destination, obstacle);
                return;
            }
        }

        /// <summary>
        /// Server, from a landed-nothing axe swing: a fallen barricade in front of him in reach takes a chop; the last
        /// one breaks it. True when a chop landed.
        /// </summary>
        public bool ChopBarricadeServer(NetworkPlayerCharacter hunter)
        {
            if (!IsServer || hunter == null || Barricades == null) return false;
            int best = -1; float bestDistance = BarricadeRules.ChopReach;
            for (int i = 0; i < Barricades.Count; i++)
            {
                var slot = Barricades[i];
                if (slot.state != BarricadeState.Down) continue;
                float distance = DistanceToFallen(slot, hunter.transform.position);
                Vector3 toward = slot.FallenCentre - hunter.transform.position; toward.y = 0f;
                if (distance < bestDistance && (distance < .5f || Vector3.Dot(hunter.transform.forward, toward.normalized) > -.2f)) { best = i; bestDistance = distance; }
            }
            if (best < 0) return false;
            var chopped = Barricades[best];
            chopped.chops++;
            if (chopped.chops >= BarricadeRules.ChopsToBreak) { chopped.state = BarricadeState.Broken; chopped.changedAt = BarricadeNow; }
            Barricades[best] = chopped;
            PlaySoundRpc(chopped.state == BarricadeState.Broken ? SoundCue.BarricadeCrash : SoundCue.MeleeHit, chopped.FallenCentre);
            return true;
        }

        private void TickBarricadesServer()
        {
            if (Barricades == null || Barricades.Count == 0) return;
            NetworkPlayerCharacter diddy = null;
            foreach (var actor in NetworkPlayerCharacter.MechanicsActors)
                if (actor != null && actor.IsSpawned && actor.IsAlive.Value && actor.Role.Value == PlayerRole.Hunter) { diddy = actor; break; }
            foreach (var actor in NetworkPlayerCharacter.MechanicsActors)
            {
                if (actor == null || !actor.IsSpawned || !actor.IsBot.Value || !actor.CanActServer || actor.IsHidden.Value) continue;
                if (_barricadeBotCooldown.TryGetValue(actor, out float until) && Time.time < until) continue;
                for (int i = 0; i < Barricades.Count; i++)
                {
                    var slot = Barricades[i];
                    Vector3 p = actor.transform.position;
                    if (slot.state == BarricadeState.Standing && actor.Role.Value == PlayerRole.Survivor && !actor.IsTraitor.Value && diddy != null &&
                        !diddy.IsStunned.Value && DistanceToStanding(slot, p) <= BarricadeRules.PullReach)
                    {
                        float guestAlong = Vector3.Dot(p - slot.FallenCentre, slot.Along), diddyAlong = Vector3.Dot(diddy.transform.position - slot.FallenCentre, slot.Along);
                        if (BarricadeRules.WorthDropping(guestAlong, diddyAlong, HorizontalDistance(diddy.transform.position, slot.FallenCentre), slot.Width * .5f))
                        {
                            PullBarricadeServer(actor, i);
                            _barricadeBotCooldown[actor] = Time.time + 1f;
                            break;
                        }
                    }
                    else if (slot.state == BarricadeState.Down && DistanceToFallen(slot, p) <= BarricadeRules.BotUseReach)
                    {
                        // A bot walking into a fallen one: guests hop it, Diddy chops it.
                        Vector3 toward = slot.FallenCentre - p; toward.y = 0f;
                        if (Vector3.Dot(actor.transform.forward, toward.normalized) < .35f) continue;
                        if (actor.Role.Value == PlayerRole.Survivor) VaultBarricadeServer(actor, i, BarricadeWorldPresenter.FallenBody(i));
                        else if (actor.Role.Value == PlayerRole.Hunter)
                        {
                            Vector3 face = Vector3.Project(toward, slot.Along);
                            if (face.sqrMagnitude > .01f) actor.transform.rotation = Quaternion.LookRotation(face.normalized);
                            actor.PerformPrimaryAttackServer();
                        }
                        _barricadeBotCooldown[actor] = Time.time + .9f;
                        break;
                    }
                }
            }
        }

        private static bool UnderFallen(BarricadeSlot slot, Vector3 point, float pad)
        {
            Vector3 local = point - slot.FallenCentre;
            return Mathf.Abs(Vector3.Dot(local, slot.Along)) <= slot.Width * .5f + pad &&
                   Mathf.Abs(Vector3.Dot(local, slot.Fall)) <= slot.height * .5f + pad * .5f && Mathf.Abs(local.y) < 2f;
        }

        // Flat distance from a point to the standing piece's footprint (0 inside it).
        private static float DistanceToStanding(BarricadeSlot slot, Vector3 point)
        {
            Vector3 local = point - slot.position;
            float along = Mathf.Max(0f, Mathf.Abs(Vector3.Dot(local, slot.Along)) - slot.Width * .5f);
            float across = Mathf.Max(0f, Mathf.Abs(Vector3.Dot(local, slot.Fall)) - slot.Depth * .5f);
            return Mathf.Abs(local.y) > 2f ? float.MaxValue : Mathf.Sqrt(along * along + across * across);
        }

        private static float DistanceToFallen(BarricadeSlot slot, Vector3 point)
        {
            Vector3 local = point - slot.FallenCentre;
            float along = Mathf.Max(0f, Mathf.Abs(Vector3.Dot(local, slot.Along)) - slot.Width * .5f);
            float across = Mathf.Max(0f, Mathf.Abs(Vector3.Dot(local, slot.Fall)) - slot.height * .5f);
            return Mathf.Abs(local.y) > 2f ? float.MaxValue : Mathf.Sqrt(along * along + across * across);
        }
    }
}
