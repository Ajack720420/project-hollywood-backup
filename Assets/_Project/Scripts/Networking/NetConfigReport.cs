using System.Linq;
using System.Text;
using Unity.Netcode;

namespace ProjectHollywood.Networking
{
    /// <summary>
    /// What goes into Netcode's connection check (NetworkConfig.GetConfig): the protocol, the switches and, with
    /// ForceSamePrefabs, every registered network prefab's id. A "NetworkConfig mismatch" refusal means the two peers differ
    /// in one of these; print both sides and compare. Diagnostics only (the review probe and the host/client tests).
    /// </summary>
    public static class NetConfigReport
    {
        public static string Describe(NetworkManager manager)
        {
            if (manager == null) return "no NetworkManager";
            var c = manager.NetworkConfig;
            var text = new StringBuilder();
            text.Append("protocol ").Append(c.ProtocolVersion).Append(" tick ").Append(c.TickRate).Append(" approval ").Append(c.ConnectionApproval)
                .Append(" samePrefabs ").Append(c.ForceSamePrefabs).Append(" scenes ").Append(c.EnableSceneManagement)
                .Append(" nvSafety ").Append(c.EnsureNetworkVariableLengthSafety).Append(" rpcHash ").Append(c.RpcHashSize)
                .Append(" hash ").Append(c.GetConfig(false)).Append('\n');
            var prefabs = c.Prefabs?.Prefabs;
            if (prefabs == null) return text.Append("no prefab list").ToString();
            foreach (var p in prefabs.OrderBy(p => p.SourcePrefabGlobalObjectIdHash))
                text.Append("  ").Append(p.SourcePrefabGlobalObjectIdHash).Append(' ').Append(p.Prefab ? p.Prefab.name : "(none)").Append('\n');
            return text.ToString();
        }
    }
}
