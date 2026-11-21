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
        /// <summary>0 a corridor piece (topples along Fall, height = its height); 1/2 a door blocker (slides height metres along
        /// Fall across the doorway, its front facing +Along / -Along, into the room it guards).</summary>
        public byte mode;
        public BarricadeState state;
        public double changedAt;

        public Vector3 Fall => Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
        public Vector3 Along => Quaternion.Euler(0f, yaw, 0f) * Vector3.right;
        public bool Door => mode != 0;
        public float Width => BarricadeRules.Width(kind);
        public float Depth => BarricadeRules.Depth(kind);
        /// <summary>How tall the piece stands (a door blocker's height is its kind's; a corridor piece's is its reach).</summary>
        public float Tall => Door ? BarricadeRules.Of(kind).minHeight : height;
        /// <summary>A door blocker's room side: where it stands, and where guests can slide it back from.</summary>
        public Vector3 Room => mode == 2 ? -Along : Along;
        public Vector3 FallenCentre => Door ? position + Fall * height : position + Fall * (Depth * .5f + height * .5f);
        /// <summary>Half extents (along Along, along Fall) of the piece down / across its doorway, and standing.</summary>
        public Vector2 DownHalf => Door ? new Vector2(Depth * .5f, Width * .5f) : new Vector2(Width * .5f, height * .5f);
        public Vector2 StandingHalf => Door ? new Vector2(Depth * .5f, Width * .5f) : new Vector2(Width * .5f, Depth * .5f);

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref position); serializer.SerializeValue(ref yaw); serializer.SerializeValue(ref height);
            serializer.SerializeValue(ref kind); serializer.SerializeValue(ref chops); serializer.SerializeValue(ref mode); serializer.SerializeValue(ref state);
            serializer.SerializeValue(ref changedAt);
        }

        public bool Equals(BarricadeSlot other) => position == other.position && yaw == other.yaw && height == other.height && kind == other.kind &&
            chops == other.chops && mode == other.mode && state == other.state && changedAt == other.changedAt;
    }

    /// <summary>
    /// Knock-over barricades (BarricadeRules), host-authoritative. Placed once per map by BarricadePlanner and reset
    /// standing every match. A guest pulls one over: it topples across the corridor, and when it hits the floor Diddy is
    /// stunned if he is still under it (the topple is a tell he can dodge) and anyone caught there is shoved out to their
    /// own side. Fallen, guests vault it (interact or jump) and Diddy chops through it, or kicks through while carrying a
    /// guest. Bots use them too: a guest bot pulls one between itself and Diddy, and bots that walk into a fallen one
    /// vault, chop or kick. Door blockers (BarricadePlanner.FindDoors) work the same way but slide across a doorway: no
    /// stun, no vault, one more chop, and guests on the room side can slide them back. Every peer draws them and builds
    /// their colliders from this list (BarricadeWorldPresenter).
    /// </summary>
    public partial class MatchStateNetwork
    {
        public NetworkList<BarricadeSlot> Barricades;

        private static string _barricadeScene;
        private static List<BarricadePlanner.Spot> _barricadeSpots;
        private readonly Dictionary<NetworkPlayerCharacter, float> _barricadeBotCooldown = new Dictionary<NetworkPlayerCharacter, float>();
        private readonly Dictionary<NetworkPlayerCharacter, float> _barricadeKickReady = new Dictionary<NetworkPlayerCharacter, float>();
        // Pulled pieces still toppling: when each hits the floor, and who pulled it.
        private readonly List<(int index, double at, NetworkPlayerCharacter puller)> _barricadeImpacts = new List<(int, double, NetworkPlayerCharacter)>();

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
                // Map pickups (medkits, bats...) are network objects the planner can't see: never bury one under a fall.
                foreach (var pickup in FindObjectsByType<WorldItemPickup>(FindObjectsSortMode.None)) keepClear.Add(pickup.transform.position);
                var started = Time.realtimeSinceStartup;
                // Tip-line phones go up in a booth: never stand a barricade where a booth could be, or where callers queue.
                var phones = new List<Vector3>();
                foreach (var phone in (MapLandmarks.For(scene) ?? MapLandmarks.Detroit).phones) phones.Add(phone.position);
                _barricadeSpots = BarricadePlanner.Find(keepClear, scene.GetHashCode(), phones);
                // Then some doors get a blocker, chosen for the part of the map they are in.
                keepClear.AddRange(phones);
                _barricadeSpots.AddRange(BarricadePlanner.FindDoors(keepClear, _barricadeSpots, scene.GetHashCode()));
                _barricadeScene = scene;
                SessionController.Instance?.WriteTelemetry($"BARRICADES planned={_barricadeSpots.Count} ms={(Time.realtimeSinceStartup - started) * 1000f:0} {BarricadePlanner.LastReport}; {BarricadePlanner.LastDoorReport}");
                Debug.Log($"[Barricades] {BarricadePlanner.LastReport}; {BarricadePlanner.LastDoorReport} in {(Time.realtimeSinceStartup - started) * 1000f:0} ms");
            }
            for (int i = 0; i < _barricadeSpots.Count; i++)
            {
                var spot = _barricadeSpots[i];
                Barricades.Add(new BarricadeSlot { position = spot.position, yaw = spot.Yaw, height = spot.height, kind = (byte)spot.kind, mode = spot.mode,
                    state = BarricadeState.Standing, changedAt = BarricadeNow - 10.0 });
            }
        }

        private void ClearBarricadesServer()
        {
            if (Barricades != null && IsServer) Barricades.Clear();
            _barricadeBotCooldown.Clear(); _barricadeKickReady.Clear(); _barricadeImpacts.Clear();
        }

        public bool CanPullBarricade(NetworkPlayerCharacter player, int index) =>
            player != null && index >= 0 && index < Barricades.Count && Barricades[index].state == BarricadeState.Standing &&
            Phase.Value == MatchPhase.Playing && player.Role.Value == PlayerRole.Survivor && !player.IsTraitor.Value && player.IsAlive.Value &&
            !player.IsHidden.Value && !player.IsDealt && DistanceToStanding(Barricades[index], player.transform.position) <= BarricadeRules.PullReach + .4f;

        public bool CanCrossBarricade(NetworkPlayerCharacter player, int index) =>
            player != null && index >= 0 && index < Barricades.Count && Barricades[index].state == BarricadeState.Down &&
            Phase.Value == MatchPhase.Playing && player.IsAlive.Value && !player.IsHidden.Value && !player.IsDealt &&
            ((player.Role.Value == PlayerRole.Survivor && !Barricades[index].Door) || player.Role.Value == PlayerRole.Hunter);

        /// <summary>A guest on a door blocker's room side, at it, can slide it back out of the doorway.</summary>
        public bool CanUnblockDoor(NetworkPlayerCharacter player, int index)
        {
            if (player == null || index < 0 || index >= Barricades.Count || Phase.Value != MatchPhase.Playing) return false;
            var slot = Barricades[index];
            return slot.Door && slot.state == BarricadeState.Down && player.Role.Value == PlayerRole.Survivor && !player.IsTraitor.Value &&
                   player.IsAlive.Value && !player.IsHidden.Value && !player.IsDealt && OnRoomSide(slot, player.transform.position) &&
                   DistanceToFallen(slot, player.transform.position) <= BarricadeRules.PullReach + .4f;
        }

        private static bool OnRoomSide(BarricadeSlot slot, Vector3 p) => Vector3.Dot(p - slot.FallenCentre, slot.Room) > slot.DownHalf.x - .1f;

        /// <summary>Server: a guest slides a door blocker back to the wall (anyone where it goes is shoved out of the way).</summary>
        public void UnblockDoorServer(NetworkPlayerCharacter guest, int index)
        {
            if (!IsServer || !guest.CanActServer || !CanUnblockDoor(guest, index)) return;
            var slot = Barricades[index];
            slot.state = BarricadeState.Standing; slot.changedAt = BarricadeNow;
            Barricades[index] = slot;
            guest.PresentInteractionServer(InteractionKind.Door);
            foreach (var actor in NetworkPlayerCharacter.MechanicsActors)
            {
                if (actor == null || actor == guest || !actor.IsSpawned || !actor.IsAlive.Value || actor.IsHidden.Value || actor.IsCarried || actor.IsTabled ||
                    DistanceToStanding(slot, actor.transform.position) > .35f) continue;
                Vector3 p = actor.transform.position;
                float out_ = slot.StandingHalf.x + .6f - Vector3.Dot(p - slot.position, slot.Room);
                actor.TeleportServer(p + slot.Room * out_, actor.transform.eulerAngles.y);
            }
        }

        /// <summary>Server: a guest pulls it over.</summary>
        public void PullBarricadeServer(NetworkPlayerCharacter guest, int index)
        {
            if (!IsServer || !guest.CanActServer || !CanPullBarricade(guest, index)) return;
            var slot = Barricades[index];
            slot.state = BarricadeState.Down; slot.changedAt = BarricadeNow;
            Barricades[index] = slot;
            guest.PresentInteractionServer(InteractionKind.Door);
            // It blocks from the moment it starts to go (BarricadeWorldPresenter), but it only hits whoever is still under
            // it when it lands; every peer plays the crash at that moment.
            _barricadeImpacts.Add((index, slot.changedAt + (slot.Door ? BarricadeRules.SlideImpactSeconds : BarricadeRules.ImpactSeconds), guest));
        }

        private void LandBarricadeServer(int index, NetworkPlayerCharacter puller)
        {
            if (index >= Barricades.Count || Barricades[index].state != BarricadeState.Down) return;
            var slot = Barricades[index];
            // Everyone under it is shoved out to the side they were on; Diddy goes down with a stun.
            bool flattened = false;
            foreach (var actor in NetworkPlayerCharacter.MechanicsActors)
            {
                if (actor == null || !actor.IsSpawned || !actor.IsAlive.Value || actor.IsHidden.Value || actor.IsCarried || actor.IsTabled ||
                    !UnderFallen(slot, actor.transform.position, .35f)) continue;
                actor.TeleportServer(ClearOfFallen(slot, index, actor), actor.transform.eulerAngles.y);
                // A door blocker slides into place: it shoves people out of the doorway but flattens nobody.
                if (slot.Door || actor.Role.Value != PlayerRole.Hunter) continue;
                actor.ApplyStunServer(BarricadeRules.StunSeconds);
                flattened = true;
            }
            if (slot.Door && puller != null) puller.ItemNoticeRpc($"THE {BarricadeRules.Name(slot.kind)} IS BLOCKING THE DOOR");
            if (!flattened || puller == null) return;
            ReportDiddyStunServer(puller, BarricadeRules.Name(slot.kind));
            puller.PresentCombatFeedbackRpc(CombatFeedbackKind.Stun, slot.FallenCentre, 0);
            puller.ItemNoticeRpc($"THE {BarricadeRules.Name(slot.kind)} FLATTENED DIDDY");
            PlaySoundRpc(SoundCue.BatStunHit, slot.FallenCentre);
        }

        // Out from under a fallen piece: to the side they were on, a little further if that is taken, else the other side.
        private static Vector3 ClearOfFallen(BarricadeSlot slot, int index, NetworkPlayerCharacter actor)
        {
            Vector3 p = actor.transform.position;
            float side = Vector3.Dot(p - slot.FallenCentre, slot.Along), sign = side >= 0f ? 1f : -1f;
            Transform body = BarricadeWorldPresenter.FallenBody(index);
            foreach (float s in new[] { sign, -sign })
                foreach (float extra in new[] { .6f, 1f, 1.5f })
                {
                    Vector3 outside = p + slot.Along * (s * (slot.DownHalf.x + extra) - side);
                    if (GameplayPhysics.CanOccupy(outside, 1.8f, .4f, actor.transform, body)) return outside;
                }
            return p + slot.Along * (sign * (slot.DownHalf.x + .6f) - side);
        }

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
                Vector3 destination = slot.FallenCentre + slot.Fall * a - slot.Along * ((side >= 0f ? 1f : -1f) * (slot.DownHalf.x + BarricadeRules.VaultClear));
                destination.y = guest.transform.position.y;
                if (!GameplayPhysics.CanOccupy(destination, 1.8f, .4f, guest.transform)) continue;
                guest.PerformVaultServer(destination, obstacle, VaultKind.Low);   // a fallen barricade is hopped, not vaulted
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
            DamageBarricadeServer(best);
            return true;
        }

        private void DamageBarricadeServer(int index)
        {
            var chopped = Barricades[index];
            chopped.chops++;
            if (chopped.chops >= BarricadeRules.ChopsFor(chopped.kind)) { chopped.state = BarricadeState.Broken; chopped.changedAt = BarricadeNow; }
            Barricades[index] = chopped;
            PlaySoundRpc(chopped.state == BarricadeState.Broken ? SoundCue.BarricadeCrash : SoundCue.MeleeHit, chopped.FallenCentre);
        }

        /// <summary>
        /// Server: Diddy through a fallen one. With the axe free he turns to it and swings (the swing's contact chops it);
        /// carrying a guest, he can't swing, so he kicks it instead, one blow per KickSeconds. Either way he is never stuck.
        /// </summary>
        public void BreakThroughBarricadeServer(NetworkPlayerCharacter hunter, int index)
        {
            if (!IsServer || hunter == null || hunter.Role.Value != PlayerRole.Hunter || !CanCrossBarricade(hunter, index) || !hunter.CanActServer) return;
            var slot = Barricades[index];
            if (DistanceToFallen(slot, hunter.transform.position) > BarricadeRules.ChopReach) return;
            Vector3 face = Vector3.Project(slot.FallenCentre - hunter.transform.position, slot.Along); face.y = 0f;
            if (face.sqrMagnitude > .01f) hunter.transform.rotation = Quaternion.LookRotation(face.normalized);
            if (!hunter.MechanicsBlocksCombat) { hunter.PerformPrimaryAttackServer(); return; }
            if (_barricadeKickReady.TryGetValue(hunter, out float ready) && Time.time < ready) return;
            _barricadeKickReady[hunter] = Time.time + BarricadeRules.KickSeconds;
            hunter.PresentInteractionServer(InteractionKind.Door);
            DamageBarricadeServer(index);
        }

        private void TickBarricadesServer()
        {
            if (Barricades == null || Barricades.Count == 0) return;
            for (int i = _barricadeImpacts.Count - 1; i >= 0; i--)
            {
                if (BarricadeNow < _barricadeImpacts[i].at) continue;
                var impact = _barricadeImpacts[i];
                _barricadeImpacts.RemoveAt(i);
                LandBarricadeServer(impact.index, impact.puller);
            }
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
                        bool worth = slot.Door
                            // Shut him out: the guest in the room, Diddy coming to the door from outside.
                            ? OnRoomSide(slot, p) && !OnRoomSide(slot, diddy.transform.position) && HorizontalDistance(diddy.transform.position, slot.FallenCentre) < BarricadeRules.BotDropRange + 2f
                            : BarricadeRules.WorthDropping(guestAlong, diddyAlong, HorizontalDistance(diddy.transform.position, slot.FallenCentre), slot.Width * .5f);
                        if (worth)
                        {
                            PullBarricadeServer(actor, i);
                            _barricadeBotCooldown[actor] = Time.time + 1f;
                            break;
                        }
                    }
                    else if (slot.Door && slot.state == BarricadeState.Down && actor.Role.Value == PlayerRole.Survivor && CanUnblockDoor(actor, i) &&
                             BarricadeNow - slot.changedAt > BarricadeRules.BotUnblockSeconds &&
                             (diddy == null || HorizontalDistance(diddy.transform.position, slot.FallenCentre) > BarricadeRules.BotUnblockRange))
                    {
                        // Shut in with Diddy gone elsewhere: let themselves back out.
                        UnblockDoorServer(actor, i);
                        _barricadeBotCooldown[actor] = Time.time + 1f;
                        break;
                    }
                    else if (slot.state == BarricadeState.Down && DistanceToFallen(slot, p) <= BarricadeRules.BotUseReach && (!slot.Door || actor.Role.Value == PlayerRole.Hunter))
                    {
                        // A bot walking into a fallen one: guests hop it, Diddy chops it.
                        Vector3 toward = slot.FallenCentre - p; toward.y = 0f;
                        if (Vector3.Dot(actor.transform.forward, toward.normalized) < .35f) continue;
                        if (actor.Role.Value == PlayerRole.Survivor) VaultBarricadeServer(actor, i, BarricadeWorldPresenter.FallenBody(i));
                        else if (actor.Role.Value == PlayerRole.Hunter) BreakThroughBarricadeServer(actor, i);
                        _barricadeBotCooldown[actor] = Time.time + .9f;
                        break;
                    }
                }
            }
        }

        /// <summary>
        /// Is <paramref name="point"/> within <paramref name="pad"/> of a barricade, standing or where a standing one would
        /// fall, or down? Spawners use it so nothing is placed inside one or buried by one (receipts, gadgets, staged props).
        /// </summary>
        public bool NearBarricade(Vector3 point, float pad)
        {
            if (Barricades == null) return false;
            for (int i = 0; i < Barricades.Count; i++)
            {
                var slot = Barricades[i];
                if (slot.state == BarricadeState.Broken) continue;
                if (DistanceToFallen(slot, point) < pad || (slot.state == BarricadeState.Standing && DistanceToStanding(slot, point) < pad)) return true;
            }
            return false;
        }

        private static bool UnderFallen(BarricadeSlot slot, Vector3 point, float pad)
        {
            Vector3 local = point - slot.FallenCentre;
            return Mathf.Abs(Vector3.Dot(local, slot.Along)) <= slot.DownHalf.x + pad &&
                   Mathf.Abs(Vector3.Dot(local, slot.Fall)) <= slot.DownHalf.y + pad * .5f && Mathf.Abs(local.y) < 2f;
        }

        // Flat distance from a point to the standing piece's footprint (0 inside it).
        private static float DistanceToStanding(BarricadeSlot slot, Vector3 point)
        {
            Vector3 local = point - slot.position;
            float along = Mathf.Max(0f, Mathf.Abs(Vector3.Dot(local, slot.Along)) - slot.StandingHalf.x);
            float across = Mathf.Max(0f, Mathf.Abs(Vector3.Dot(local, slot.Fall)) - slot.StandingHalf.y);
            return Mathf.Abs(local.y) > 2f ? float.MaxValue : Mathf.Sqrt(along * along + across * across);
        }

        private static float DistanceToFallen(BarricadeSlot slot, Vector3 point)
        {
            Vector3 local = point - slot.FallenCentre;
            float along = Mathf.Max(0f, Mathf.Abs(Vector3.Dot(local, slot.Along)) - slot.DownHalf.x);
            float across = Mathf.Max(0f, Mathf.Abs(Vector3.Dot(local, slot.Fall)) - slot.DownHalf.y);
            return Mathf.Abs(local.y) > 2f ? float.MaxValue : Mathf.Sqrt(along * along + across * across);
        }
    }
}
