using Unity.Netcode;
using UnityEngine;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;

namespace ProjectHollywood.Player
{
    // Guest stun gadgets: paparazzi camera, subpoena, DJ air horn. Host-authoritative like every other weapon.
    public partial class NetworkPlayerCharacter
    {
        public NetworkVariable<Gadget> HeldGadget = new NetworkVariable<Gadget>(Gadget.None,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public NetworkVariable<int> GadgetCharges = new NetworkVariable<int>(0,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        private float _gadgetReadyAt, _gadgetImmuneUntil;

        public bool GadgetStunImmune => Time.time < _gadgetImmuneUntil;

        /// <summary>Server: the held gadget would go off if used now (a charge left, off cooldown, not shook or hidden).</summary>
        public bool GadgetReadyServer => HeldGadget.Value != Gadget.None && GadgetCharges.Value > 0 && !IsHidden.Value &&
            ShookRemaining.Value <= 0f && Time.time >= _gadgetReadyAt;

        private void ResetGadgetStateServer()
        {
            HeldGadget.Value = Gadget.None;
            GadgetCharges.Value = 0;
            _gadgetReadyAt = _gadgetImmuneUntil = 0f;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestUseGadgetRpc(float pitch) => PerformGadgetServer();

        public void PerformGadgetServer()
        {
            if (!CanActServer || Role.Value != PlayerRole.Survivor || IsHidden.Value || ActionBusy || _vaultTimer > 0f ||
                ShookRemaining.Value > 0f || Time.time < _gadgetReadyAt) return;
            var gadget = HeldGadget.Value;
            if (gadget == Gadget.None || GadgetCharges.Value <= 0) return;
            _gadgetReadyAt = Time.time + GadgetRules.UseCooldown;
            bool thrown = gadget == Gadget.Subpoena;
            BeginCharacterActionServer(thrown ? CharacterAction.Throw : CharacterAction.Fire,
                thrown ? CombatTimeline.ThrowDuration : CombatTimeline.FireDuration,
                thrown ? CombatTimeline.ThrowContact : CombatTimeline.FireContact,
                () => ResolveGadgetServer(gadget));
        }

        private void ResolveGadgetServer(Gadget gadget)
        {
            var match = MatchStateNetwork.Instance;
            if (match == null || HeldGadget.Value != gadget || GadgetCharges.Value <= 0) return;
            GadgetCharges.Value--;
            if (GadgetCharges.Value <= 0) HeldGadget.Value = Gadget.None;

            NetworkPlayerCharacter hunter = null;
            foreach (var c in FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None))
                if (c.IsSpawned && c.IsAlive.Value && c.Role.Value == PlayerRole.Hunter && !c.IsHidden.Value) { hunter = c; break; }

            Vector3 origin = ArsenalMuzzleOrigin();
            Vector3 forward = transform.forward; forward.y = 0f; forward.Normalize();
            float reach = gadget == Gadget.Subpoena ? GadgetRules.SubpoenaRange : gadget == Gadget.PaparazziCamera ? GadgetRules.CameraRange : GadgetRules.HornRadius;
            Vector3 to = origin + forward * reach;
            bool hit = false;
            if (hunter != null)
            {
                Vector3 head = hunter.transform.position + Vector3.up * 1.5f;
                Vector3 flat = hunter.transform.position - transform.position; flat.y = 0f;
                float distance = flat.magnitude;
                Vector3 direction = distance > .01f ? flat / distance : forward;
                bool sight = GameplayPhysics.HasLineOfSight(origin, head, transform, hunter.transform);
                switch (gadget)
                {
                    case Gadget.PaparazziCamera:
                        // A flash only blinds him if he's looking your way.
                        hit = sight && distance <= GadgetRules.CameraRange && Vector3.Dot(forward, direction) >= GadgetRules.CameraConeDot &&
                              Vector3.Dot(hunter.transform.forward, -direction) >= GadgetRules.CameraFacingDot;
                        break;
                    case Gadget.Subpoena:
                        hit = sight && distance <= GadgetRules.SubpoenaRange && Vector3.Angle(forward, direction) <= GadgetRules.SubpoenaAimDegrees;
                        break;
                    case Gadget.AirHorn:
                        hit = sight && distance <= GadgetRules.HornRadius;
                        break;
                }
                if (hit) { to = head; hit = hunter.TryGadgetStunServer(gadget, this); }
            }
            match.PresentGadgetServer(gadget, origin, to, hit);
            if (!hit) return;
            match.ReportDiddyStunServer(this, GadgetRules.Name(gadget));
            // Same confirmation as a bat stun (hit marker, notice, camera punch) so a landed gadget reads on screen.
            PresentCombatFeedbackRpc(CombatFeedbackKind.Stun, hunter.transform.position, 0);
        }

        private bool TryGadgetStunServer(Gadget gadget, NetworkPlayerCharacter source)
        {
            if (!IsServer || !IsAlive.Value || Role.Value != PlayerRole.Hunter || IsHidden.Value || IsStunned.Value || GadgetStunImmune) return false;
            float stun = GadgetRules.StunSeconds(gadget);
            ApplyStunServer(stun);
            _gadgetImmuneUntil = Time.time + stun + GadgetRules.StunImmunitySeconds;
            if (gadget == Gadget.AirHorn) ShoveServer(transform.position - source.transform.position, GadgetRules.HornKnockback);
            return true;
        }
    }
}
