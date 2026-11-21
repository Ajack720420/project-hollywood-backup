using Unity.Netcode;

namespace ProjectHollywood.Player
{
    public partial class NetworkPlayerCharacter
    {
        // Voice capability is local to each device. A connected group-only peer needs the whole room on the fallback.
        public NetworkVariable<bool> VoiceNeedsGroupFallback = new NetworkVariable<bool>(false,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        public static bool RoomNeedsGroupVoice
        {
            get
            {
                foreach (var player in MechanicsActors)
                    if (player != null && player.IsSpawned && !player.IsBot.Value && !player.IsRecoveryProxy.Value &&
                        player.VoiceNeedsGroupFallback.Value) return true;
                return false;
            }
        }
    }
}
