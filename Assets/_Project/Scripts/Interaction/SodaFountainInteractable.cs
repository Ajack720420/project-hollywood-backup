using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;

namespace ProjectHollywood.Interaction
{
    /// <summary>
    /// The Combover drink station: a guest pours one soda (a cup they can drink later, standing or seated). The host
    /// owns the per-guest refill cooldown and the cup count; nothing is granted on the client.
    /// </summary>
    public sealed class SodaFountainInteractable : MonoBehaviour, IInteractable, IInteractionAvailability
    {
        public string displayName = "Combover fountain";
        public bool HasAvailableAction(NetworkPlayerCharacter player) => player != null && player.SodaCount.Value < MechanicsTuning.Instance.sodaCarryLimit;

        public string GetPromptText(NetworkPlayerCharacter player)
        {
            if (player == null || player.Role.Value != PlayerRole.Survivor) return string.Empty;
            if (player.SodaCount.Value >= MechanicsTuning.Instance.sodaCarryLimit)
                return GameControls.UsingController ? "Soda in hand — [D-pad Left] Drink it" : "Soda in hand — [R] Drink it";
            return "[F] Pour a Combover soda";
        }

        public bool CanInteract(NetworkPlayerCharacter player) =>
            player != null && player.Role.Value == PlayerRole.Survivor && player.IsAlive.Value && !player.IsHidden.Value &&
            !player.BodyActionLocksInteraction && (player.transform.position - transform.position).sqrMagnitude <= 2.5f * 2.5f;

        public void InteractServer(NetworkPlayerCharacter player)
        {
            if (player != null && player.IsServer) player.TryPourSodaServer(this);
        }
    }
}
