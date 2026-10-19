using Unity.Netcode;
using UnityEngine;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;

namespace ProjectHollywood.Interaction
{
    /// <summary>
    /// Host-validated vaultable obstacle ported from Bp_Survivor vaulting.
    /// Allows survivors to traverse low mansion railings/tables cleanly without clipping.
    /// </summary>
    public class VaultObstacle : NetworkBehaviour, IInteractable
    {
        public float vaultDistance = 2.3f;

        public string GetPromptText(NetworkPlayerCharacter player)
        {
            if (player != null && player.Role.Value == PlayerRole.Survivor)
            {
                return "[F / Space] Vault Obstacle";
            }
            return string.Empty;
        }

        public bool CanInteract(NetworkPlayerCharacter player)
        {
            if (player == null || !player.IsAlive.Value || player.IsHidden.Value || player.IsStunned.Value)
            {
                return false;
            }

            if (player.Role.Value != PlayerRole.Survivor)
            {
                return false;
            }

            return Vector3.Distance(player.transform.position, transform.position) <= 2.4f;
        }

        public void InteractServer(NetworkPlayerCharacter player)
        {
            if (!IsServer || !CanInteract(player)) return;

            Vector3 dir = (transform.position - player.transform.position);
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.01f)
            {
                dir = player.transform.forward;
            }
            dir.Normalize();

            Vector3 destination = transform.position + dir * (vaultDistance * 0.65f);
            destination.y = player.transform.position.y;
            player.PerformVaultServer(destination, transform);
        }
    }
}
