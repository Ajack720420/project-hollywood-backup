using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Player
{
    // Sneaking (StealthRules): a crouched guest tucked under or in behind something is in cover, half hidden from
    // Diddy; and every guest carries a couple of decoy burners to throw, which ring where they land.
    public partial class NetworkPlayerCharacter
    {
        public NetworkVariable<bool> InCover = new NetworkVariable<bool>(false,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public NetworkVariable<byte> Decoys = new NetworkVariable<byte>(StealthRules.DecoysPerMatch,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        private float _coverCheckAt;
        private double _decoyReadyAt;
        private static readonly RaycastHit[] CoverHits = new RaycastHit[8];

        // ---------------------------------------------------------------- cover
        private void TickCoverServer()
        {
            if (Time.time < _coverCheckAt) return;
            _coverCheckAt = Time.time + StealthRules.CoverCheckInterval;
            bool cover = Role.Value == PlayerRole.Survivor && IsAlive.Value && !IsHidden.Value && !IsDealt && IsCrouching.Value && HasCoverAround();
            if (InCover.Value != cover) InCover.Value = cover;
        }

        // Something close overhead, or boxed in on enough sides: a lone wall to crouch against doesn't count.
        private bool HasCoverAround()
        {
            Vector3 feet = transform.position;
            if (CoverBlocked(feet + Vector3.up * .5f, Vector3.up, StealthRules.OverheadReach)) return true;
            int sides = 0;
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.PI / 4f;
                if (CoverBlocked(feet + Vector3.up * StealthRules.SideHeight, new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)), StealthRules.SideReach) &&
                    ++sides >= StealthRules.SidesForCover) return true;
            }
            return false;
        }

        private bool CoverBlocked(Vector3 from, Vector3 direction, float reach)
        {
            int count = Physics.RaycastNonAlloc(from, direction, CoverHits, reach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var hit = CoverHits[i].collider;
                if (hit.transform.IsChildOf(transform) || hit.GetComponentInParent<NetworkPlayerCharacter>() != null) continue;
                return true;
            }
            return false;
        }

        // ---------------------------------------------------------------- decoys
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestDecoyRpc(Vector3 aim) => ThrowDecoyServer(aim);

        /// <summary>Server: lob a decoy burner toward <paramref name="aim"/> (within StealthRules' throw range). It rings where it lands.</summary>
        public bool ThrowDecoyServer(Vector3 aim)
        {
            if (!CanActServer || Role.Value != PlayerRole.Survivor || IsHidden.Value || ActionBusy || _vaultTimer > 0 || MechanicsBlocksCombat) return false;
            if (Decoys.Value == 0) { MechanicsNoticeServer("NO DECOY BURNERS LEFT"); return false; }
            if (PresentationTime < _decoyReadyAt) { MechanicsNoticeServer($"DECOY READY IN {Mathf.CeilToInt((float)(_decoyReadyAt - PresentationTime))}s"); return false; }
            Vector3 flat = aim - transform.position; flat.y = 0f;
            if (!GameplayPhysics.IsFinite(aim) || flat.sqrMagnitude < .01f) flat = transform.forward;
            Vector3 hand = transform.position + Vector3.up * 1.4f;
            Vector3 land = transform.position + flat.normalized * Mathf.Clamp(flat.magnitude, StealthRules.DecoyMinThrow, StealthRules.DecoyMaxThrow);
            // It drops short of a wall in the way rather than flying through it.
            Vector3 toLand = land + Vector3.up * .6f - hand;
            if (Physics.Raycast(hand, toLand.normalized, out var wall, toLand.magnitude, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) &&
                wall.collider.GetComponentInParent<NetworkPlayerCharacter>() == null)
                land = wall.point - toLand.normalized * .35f;
            if (UnityEngine.AI.NavMesh.SamplePosition(land, out var floor, 3f, UnityEngine.AI.NavMesh.AllAreas)) land = floor.position;
            Decoys.Value--;
            _decoyReadyAt = PresentationTime + StealthRules.DecoyCooldownSeconds;
            Vector3 from = hand;
            BeginCharacterActionServer(CharacterAction.Throw, CombatTimeline.ThrowDuration, CombatTimeline.ThrowContact,
                () => MatchStateNetwork.Instance?.LandDecoyServer(this, from, land));
            MechanicsNoticeServer(Decoys.Value > 0 ? $"DECOY THROWN · {Decoys.Value} LEFT" : "DECOY THROWN · THAT WAS YOUR LAST");
            return true;
        }

        private void ResetStealthServer()
        {
            if (InCover.Value) InCover.Value = false;
            Decoys.Value = Role.Value == PlayerRole.Survivor ? StealthRules.DecoysPerMatch : (byte)0;
            _decoyReadyAt = 0;
        }

        private bool TryStealthPrompt(out string prompt)
        {
            prompt = null;
            if (Role.Value != PlayerRole.Survivor || !IsAlive.Value || IsHidden.Value || IsDealt) return false;
            if (!InCover.Value) return false;
            prompt = Decoys.Value > 0 ? $"IN COVER — he can barely see you · [{GameControls.DecoyLabel}] throw a decoy burner ({Decoys.Value})" : "IN COVER — he can barely see you";
            return true;
        }
    }
}
