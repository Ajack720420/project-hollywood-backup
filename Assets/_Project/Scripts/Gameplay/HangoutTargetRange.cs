using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Networked coordinator for one shooting range complex: replicates steel knockdown poppers, spinning wheels,
    /// sliding rail hits, bottle shatters, and explosive barrel blasts across all connected friends.
    /// </summary>
    public sealed class HangoutTargetRange : NetworkBehaviour
    {
        public string rangeName = "Shooting Range";
        public WorldShootingTarget[] targets;

        private void Awake()
        {
            if (targets == null || targets.Length == 0)
                targets = GetComponentsInChildren<WorldShootingTarget>(true);
            for (int i = 0; i < targets.Length; i++)
                if (targets[i] != null) { targets[i].rangeOwner = this; targets[i].targetIndex = i; }
        }

        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        public void BroadcastHitRpc(int targetIndex, Vector3 hitPoint, Vector3 dir, float power)
        {
            if (targets == null || targetIndex < 0 || targetIndex >= targets.Length) return;
            var t = targets[targetIndex];
            if (t != null) t.PlayLocalReaction(hitPoint, dir, power);
        }
    }
}
