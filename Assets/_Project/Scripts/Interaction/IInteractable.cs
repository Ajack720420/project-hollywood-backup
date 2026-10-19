using ProjectHollywood.Player;

namespace ProjectHollywood.Interaction
{
    public interface IInteractable
    {
        string GetPromptText(NetworkPlayerCharacter player);
        bool CanInteract(NetworkPlayerCharacter player);
        void InteractServer(NetworkPlayerCharacter player);
    }
}
