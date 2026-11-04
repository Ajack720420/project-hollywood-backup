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
    [Serializable]
    public struct OilTrapSlot : INetworkSerializable, IEquatable<OilTrapSlot>
    {
        public Vector3 position;
        public byte uses;
        public double placedAt;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref position); serializer.SerializeValue(ref uses); serializer.SerializeValue(ref placedAt);
        }

        public bool Equals(OilTrapSlot other) => position == other.position && uses == other.uses && placedAt == other.placedAt;
    }

    /// <summary>
    /// Diddy's baby-oil slip traps (OilTrapRules), host-authoritative: poured with the bottle button held, they lie on the
    /// floor all round until a guest moving through one slips (NetworkPlayerCharacter.SlipOnTrapServer). Every peer draws
    /// them from this list (OilTrapPresenter): Diddy sees all of his, a guest only a sheen up close. The charges and their
    /// recharge are the match's (there is one Diddy). Bots plant them too (HunterBotController) and tiptoe round the ones
    /// they spot (SurvivorTactics).
    /// </summary>
    public partial class MatchStateNetwork
    {
        public NetworkList<OilTrapSlot> OilTraps;
        public NetworkVariable<int> OilTrapCharges = new NetworkVariable<int>(OilTrapRules.StartCharges);
        /// <summary>Seconds until the next charge comes back (while below the cap).</summary>
        public NetworkVariable<float> OilTrapRecharge = new NetworkVariable<float>(OilTrapRules.RechargeSeconds);

        /// <summary>Raised on every peer when a trap goes off: where, and who slipped.</summary>
        public static event Action<Vector3, string> OilTrapSprung;

        private double TrapNow => NetworkManager != null ? MatchClock.Now(NetworkManager) : Time.timeAsDouble;

        private void ResetOilTrapsServer()
        {
            if (!IsServer) return;
            OilTraps?.Clear();
            OilTrapCharges.Value = OilTrapRules.StartCharges; OilTrapRecharge.Value = OilTrapRules.RechargeSeconds;
        }

        public bool CanPourOilTrap(NetworkPlayerCharacter diddy) =>
            diddy != null && Phase.Value == MatchPhase.Playing && diddy.Role.Value == PlayerRole.Hunter && diddy.IsAlive.Value &&
            !diddy.IsHidden.Value && !diddy.IsCarryingGuest && OilTrapCharges.Value > 0;

        /// <summary>Server: Diddy pours a trap where he aims (within reach, on walkable floor). Returns the notice for him.</summary>
        public bool PlaceOilTrapServer(NetworkPlayerCharacter diddy, Vector3 aim, out string notice)
        {
            notice = "";
            if (!IsServer || diddy == null || !GameplayPhysics.IsFinite(aim)) return false;
            if (!CanPourOilTrap(diddy) || !diddy.CanActServer)
            {
                if (diddy.Role.Value == PlayerRole.Hunter && OilTrapCharges.Value <= 0) notice = $"NO TRAPS LEFT — NEXT IN {OilTrapRecharge.Value:0}s";
                return false;
            }
            Vector3 feet = diddy.transform.position;
            bool found = false; Vector3 at = feet;
            foreach (var spot in OilTrapRules.PourSpots(feet, aim, diddy.transform.forward))
                if (FindTrapFloor(spot, feet, out at)) { found = true; break; }
            if (!found) { notice = "CAN'T POUR IT THERE"; return false; }
            var others = new List<Vector3>();
            for (int i = 0; i < OilTraps.Count; i++) others.Add(OilTraps[i].position);
            if (OilTrapRules.TooClose(at, others)) { notice = "TOO CLOSE TO ANOTHER TRAP"; return false; }
            string dried = "";
            if (OilTraps.Count >= OilTrapRules.MaxActive)
            {
                var placed = new List<double>();
                for (int i = 0; i < OilTraps.Count; i++) placed.Add(OilTraps[i].placedAt);
                OilTraps.RemoveAt(OilTrapRules.Oldest(placed));
                dried = " · OLDEST ONE DRIED UP";
            }
            OilTraps.Add(new OilTrapSlot { position = at, uses = OilTrapRules.UsesPerTrap, placedAt = TrapNow });
            if (OilTrapCharges.Value >= OilTrapRules.MaxCharges) OilTrapRecharge.Value = OilTrapRules.RechargeSeconds;
            OilTrapCharges.Value--;
            OilTrapPouredRpc(at);
            notice = $"SLIP TRAP SET  {OilTraps.Count}/{OilTrapRules.MaxActive}{dried}";
            return true;
        }

        // Walkable floor at (or under) a point, about level with Diddy. The navmesh has to be right there too, at that
        // height: a table or a counter top under the cast is flat and near enough to the floor's navmesh to pass a loose
        // check, and a trap up there would never be stepped in.
        private static bool FindTrapFloor(Vector3 point, Vector3 feet, out Vector3 at)
        {
            at = point;
            if (!Physics.Raycast(point + Vector3.up * 1.6f, Vector3.down, out var hit, 4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                hit.normal.y < .7f || Mathf.Abs(hit.point.y - feet.y) > OilTrapRules.MaxPourRise) return false;
            if (hit.collider.GetComponentInParent<NetworkPlayerCharacter>() != null) return false;
            if (!UnityEngine.AI.NavMesh.SamplePosition(hit.point, out var nav, .8f, UnityEngine.AI.NavMesh.AllAreas)) return false;
            if (Mathf.Abs(nav.position.y - hit.point.y) > .4f) return false;
            at = new Vector3(hit.point.x, hit.point.y + .02f, hit.point.z);
            return true;
        }

        private void TickOilTrapsServer(float dt)
        {
            if (OilTrapCharges.Value < OilTrapRules.MaxCharges)
            {
                OilTrapRecharge.Value = Mathf.Max(0f, OilTrapRecharge.Value - dt);
                if (OilTrapRecharge.Value <= 0f) { OilTrapCharges.Value++; OilTrapRecharge.Value = OilTrapRules.RechargeSeconds; }
            }
            var actors = NetworkPlayerCharacter.MechanicsActors;
            for (int t = OilTraps.Count - 1; t >= 0; t--)
            {
                var slot = OilTraps[t];
                for (int i = 0; i < actors.Count; i++)
                {
                    var guest = actors[i];
                    if (guest == null || !guest.IsSpawned || guest.Role.Value != PlayerRole.Survivor || !guest.IsAlive.Value || guest.IsHidden.Value ||
                        guest.IsDealt || guest.IsKnockedDown || guest.HasEscaped.Value) continue;
                    Vector3 d = guest.transform.position - slot.position;
                    float flat = new Vector2(d.x, d.z).magnitude;
                    if (!OilTrapRules.Triggers(flat, d.y, guest.ServerPlanarSpeed, guest.IsCrouching.Value)) continue;
                    if (!guest.SlipOnTrapServer()) continue;
                    slot.uses--;
                    OilTrapSprungRpc(slot.position, new FixedString64Bytes(guest.PlayerNameNet.Value.ToString().ToUpperInvariant()));
                    break;
                }
                if (slot.uses == 0) OilTraps.RemoveAt(t);
                else if (!slot.Equals(OilTraps[t])) OilTraps[t] = slot;
            }
        }

        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        private void OilTrapPouredRpc(Vector3 at)
        {
            AudioManager.Instance?.Play3D(SoundCue.BabyOilSplash, at, 9f, .7f);
        }

        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        private void OilTrapSprungRpc(Vector3 at, FixedString64Bytes victim)
        {
            AudioManager.Instance?.Play3D(SoundCue.BabyOilSplash, at, 26f, 1.3f);
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null) WeaponFx.Splash(at + Vector3.up * .08f);
            OilTrapSprung?.Invoke(at, victim.ToString());
        }
    }
}
