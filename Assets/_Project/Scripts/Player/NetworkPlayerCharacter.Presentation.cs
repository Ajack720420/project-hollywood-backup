using Unity.Netcode;

namespace ProjectHollywood.Player
{
    // Cosmetic state the owner shares so every peer draws the body the same way (locomotion plan phase 2): whether the
    // player is aiming or locked on, which squares the drawn body up to the look (BodyFacing). Owner-written like
    // FlashlightPitch. Presentation only: no gameplay code may read it.
    public partial class NetworkPlayerCharacter
    {
        public const byte PresentAiming = 1, PresentLockedOn = 2;
        public NetworkVariable<byte> PresentationFlags = new NetworkVariable<byte>(0,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        private bool LocalPresentationOwner => IsOwner && !IsBot.Value && !IsRecoveryProxy.Value;

        /// <summary>Whether this character is drawn aiming (the owner's own value, or the flag it shares).</summary>
        public bool ShownAiming => LocalPresentationOwner ? HangoutAiming : (PresentationFlags.Value & PresentAiming) != 0;
        /// <summary>Whether this character is drawn locked on to someone.</summary>
        public bool ShownLockedOn => LocalPresentationOwner ? LockOnActive : (PresentationFlags.Value & PresentLockedOn) != 0;

        // Owner, every frame: share a change (it changes a few times a minute at most).
        private void UpdatePresentationFlags()
        {
            if (!IsSpawned || !LocalPresentationOwner) return;
            byte wanted = (byte)((HangoutAiming ? PresentAiming : 0) | (LockOnActive ? PresentLockedOn : 0));
            if (PresentationFlags.Value != wanted) PresentationFlags.Value = wanted;
        }
    }
}
