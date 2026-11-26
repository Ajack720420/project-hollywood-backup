using Unity.Netcode;
using UnityEngine;
using ProjectHollywood.Audio;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;

namespace ProjectHollywood.Player
{
    // Per-player state for the evidence objective: photos on the phone, uploads, escapes, and Diddy's "TAKE THAT!" shout.
    public partial class NetworkPlayerCharacter
    {
        /// <summary>The evidence slot of the latest unsent photo on this guest's phone, or -1 with none ("has photos").</summary>
        public NetworkVariable<int> CarriedReceipt = new NetworkVariable<int>(-1,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        /// <summary>Unsent photos of evidence on this guest's phone (0..ReceiptRules.MaxPhotos): each one adds to their nerves.</summary>
        public NetworkVariable<int> Photos = new NetworkVariable<int>(0,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        /// <summary>0..1 while lining up a photo of a piece of evidence (ReceiptRules.PhotoSeconds), else 0.</summary>
        public NetworkVariable<float> PhotoProgress = new NetworkVariable<float>(0f,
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
            // Nerves: every unsent photo on the phone slows a guest down a little more.
            if (Role.Value == PlayerRole.Survivor) factor *= ReceiptRules.NervesSpeedFactor(Photos.Value);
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
            MatchStateNetwork.Instance?.CancelPhotoServer(this);
            CarriedReceipt.Value = -1;
            Photos.Value = 0;
            PhotoProgress.Value = 0f;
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
            MatchStateNetwork.Instance?.CancelPhotoServer(this);
            CarriedReceipt.Value = -1;
            Photos.Value = 0;
            if (_currentHidingSpot != null) { _currentHidingSpot.ForceReleaseServer(); _currentHidingSpot = null; }
            HasEscaped.Value = true;
            IsAlive.Value = false;
            IsCrouching.Value = false;
            IsOilSlowed.Value = false;
            ShookRemaining.Value = 0f;
            TeleportServer(outside, transform.eulerAngles.y);
            PlaySoundClientRpc(SoundCue.Leak, outside);
            SayServer(VoiceLine.Escaped);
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
                    match.HiddenGuestFlinchedServer(other.transform.position);
                    continue;
                }
                if (!GameplayPhysics.HasLineOfSight(mouth, other.transform.position + Vector3.up * 1.2f, transform, other.transform)) continue;
                // Shook: slowed, and any photo being lined up or sent is spoiled (the photos already taken stay on the phone).
                other.ShookRemaining.Value = ReceiptRules.ShookSeconds;
                match.CancelPhotoServer(other);
            }
            match.ShoutRpc(transform.position, Random.Range(0, 1000));
            // His own voice once the Shout folder has takes (ShoutRpc then leaves out the built-in shout sound).
            SayServer(VoiceLine.Shout);
        }
    }
}
