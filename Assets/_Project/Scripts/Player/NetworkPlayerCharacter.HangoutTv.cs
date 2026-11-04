using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using Unity.Collections;
using Unity.Netcode;

namespace ProjectHollywood.Player
{
    /// <summary>A guest's TV remote (PlayerMenuUI.HangoutTv): every button goes to the host, which decides (MatchStateNetwork.HangoutTv).</summary>
    public partial class NetworkPlayerCharacter
    {
        /// <summary>Owner: put a cleaned address on the TV (HangoutTvRules.CleanUrl first, so it fits the string).</summary>
        public bool SendHangoutTvUrl(string typed, bool browsing)
        {
            if (!IsOwner || !HangoutTvRules.CleanUrl(typed, out string url)) return false;
            HangoutTvUrlRpc(new FixedString512Bytes(url), browsing);
            return true;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void HangoutTvUrlRpc(FixedString512Bytes url, bool browsing)
        {
            if (!IsServer || !HangoutOn) return;
            MatchStateNetwork.Instance?.SetHangoutTvUrlServer(this, url.ToString(), browsing);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void HangoutTvCommandRpc(HangoutTvCommand command, float localTime)
        {
            if (!IsServer || !HangoutOn) return;
            MatchStateNetwork.Instance?.HangoutTvCommandServer(this, command, localTime);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void HangoutTvOffRpc()
        {
            if (!IsServer || !HangoutOn) return;
            MatchStateNetwork.Instance?.TurnOffHangoutTvServer(this);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void HangoutTvTakeRemoteRpc()
        {
            if (!IsServer || !HangoutOn) return;
            MatchStateNetwork.Instance?.TakeHangoutTvRemoteServer(this);
        }
    }
}
