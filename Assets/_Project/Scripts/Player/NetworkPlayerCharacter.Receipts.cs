using Unity.Netcode;
using UnityEngine;
using ProjectHollywood.Audio;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;

namespace ProjectHollywood.Player
{
    // Per-player state for "Leak the Receipts": carried evidence, uploads, escapes,
    // and Diddy's "TAKE THAT!" ad-lib shout.
    public partial class NetworkPlayerCharacter
    {
        public NetworkVariable<int> CarriedReceipt = new NetworkVariable<int>(-1,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public NetworkVariable<float> UploadProgress = new NetworkVariable<float>(0f,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public NetworkVariable<bool> HasEscaped = new NetworkVariable<bool>(false,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public NetworkVariable<float> ShookRemaining = new NetworkVariable<float>(0f,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public NetworkVariable<float> ShoutCooldown = new NetworkVariable<float>(0f,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        private float ReceiptSpeedFactor()
        {
            float factor = 1f;
            var match = MatchStateNetwork.Instance;
            if (Role.Value == PlayerRole.Hunter && match != null && match.IsSpawned && match.RaidGateOpen)
                factor *= ReceiptRules.FrenzySpeedFactor;
            if (ShookRemaining.Value > 0f) factor *= ReceiptRules.ShookSpeedFactor;
            if (CarriedReceipt.Value >= 0) factor *= ReceiptRules.CarrySpeedFactor;
            return factor;
        }

        private void TickReceiptServer(float dt)
        {
            if (ShookRemaining.Value > 0f) ShookRemaining.Value = Mathf.Max(0f, ShookRemaining.Value - dt);
            if (ShoutCooldown.Value > 0f) ShoutCooldown.Value = Mathf.Max(0f, ShoutCooldown.Value - dt);
        }

        private void ResetReceiptStateServer()
        {
            MatchStateNetwork.Instance?.CancelUploadServer(this);
            CarriedReceipt.Value = -1;
            UploadProgress.Value = 0f;
            HasEscaped.Value = false;
            ShookRemaining.Value = 0f;
            ShoutCooldown.Value = Role.Value == PlayerRole.Hunter ? 8f : 0f;
            ResetGadgetStateServer();
        }

        public void MarkEscapedServer(Vector3 outside)
        {
            if (!IsServer || !IsAlive.Value) return;
            MatchStateNetwork.Instance?.CancelUploadServer(this);
            CarriedReceipt.Value = -1;
            if (_currentHidingSpot != null) { _currentHidingSpot.ForceReleaseServer(); _currentHidingSpot = null; }
            HasEscaped.Value = true;
            IsAlive.Value = false;
            IsCrouching.Value = false;
            IsOilSlowed.Value = false;
            ShookRemaining.Value = 0f;
            TeleportServer(outside, transform.eulerAngles.y);
            PlaySoundClientRpc(SoundCue.Leak, outside);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestShoutRpc() => PerformShoutServer();

        public bool ShoutReady => Role.Value == PlayerRole.Hunter && ShoutCooldown.Value <= 0f;

        public void PerformShoutServer()
        {
            var match = MatchStateNetwork.Instance;
            if (!CanActServer || match == null || Role.Value != PlayerRole.Hunter || IsHidden.Value || ShoutCooldown.Value > 0f) return;
            ShoutCooldown.Value = ReceiptRules.ShoutCooldown;
            PresentInteractionServer(InteractionKind.Shout);
            // You can't be subtle and yell your own catchphrase.
            if (IsCloaked.Value) { IsCloaked.Value = false; CloakRemaining.Value = 0f; }

            Vector3 mouth = transform.position + Vector3.up * 1.6f;
            foreach (var other in FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None))
            {
                if (other == this || !other.IsSpawned || !other.IsAlive.Value || other.Role.Value != PlayerRole.Survivor) continue;
                float distance = Vector3.Distance(other.transform.position, transform.position);
                if (distance > ReceiptRules.ShoutRange) continue;
                if (other.IsHidden.Value)
                {
                    // Hidden guests flinch: Diddy hears a gasp from the closet.
                    other.PlaySoundClientRpc(SoundCue.HidingSpotPing, other.transform.position);
                    match.RingAtServer(other.transform.position);
                    continue;
                }
                if (!GameplayPhysics.HasLineOfSight(mouth, other.transform.position + Vector3.up * 1.2f, transform, other.transform)) continue;
                other.ShookRemaining.Value = ReceiptRules.ShookSeconds;
                match.DropReceiptServer(other);
            }
            match.ShoutRpc(transform.position, Random.Range(0, 1000));
        }
    }
}
