using ProjectHollywood.Player;

namespace ProjectHollywood.Interaction
{
    public interface IInteractable
    {
        string GetPromptText(NetworkPlayerCharacter player);
        bool CanInteract(NetworkPlayerCharacter player);
        void InteractServer(NetworkPlayerCharacter player);
    }

    // Some objects remain inspectable while unavailable, so their explanation can still be shown when alone.
    public interface IInteractionAvailability
    {
        bool HasAvailableAction(NetworkPlayerCharacter player);
    }
}
