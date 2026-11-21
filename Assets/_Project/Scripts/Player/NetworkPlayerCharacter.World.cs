using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Player
{
    /// <summary>The open world's requests from a guest's pause menu (MatchStateNetwork.World).</summary>
    public partial class NetworkPlayerCharacter
    {
        /// <summary>Pause > HANGOUT > TRAVEL: to Four Corners or a road's end, in the open world only.</summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestWorldTravelRpc(byte place)
        {
            if (!IsServer || !IsSpawned || !HangoutOn || IsRecoveryProxy.Value || Time.unscaledTime < _nextHangoutTeleportAt) return;
            if (place >= HangoutWorldLayout.PlaceCount) return;
            _nextHangoutTeleportAt = Time.unscaledTime + HangoutRules.TeleportCooldown;
            MatchStateNetwork.Instance?.WorldTravelServer(this, (HangoutWorldLayout.Place)place);
        }

        /// <summary>The host calls off a trip's countdown from the pause menu.</summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestCancelWorldTripRpc()
        {
            if (!IsServer || !IsSpawned || OwnerClientId != NetworkManager.ServerClientId) return;
            MatchStateNetwork.Instance?.CancelTripServer();
        }
    }
}
