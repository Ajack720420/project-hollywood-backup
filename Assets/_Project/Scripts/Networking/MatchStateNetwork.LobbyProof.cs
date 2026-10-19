using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;

namespace ProjectHollywood.Networking
{
    /// <summary>Per-client lobby proofs on an internet (MPS) host; see NetLobbyProofRules.</summary>
    public partial class MatchStateNetwork
    {
        private readonly Dictionary<ulong, string> _lobbyProofs = new Dictionary<ulong, string>();

        /// <summary>
        /// Host only: gives a connected remote client its proof, to that client alone. Called when the client finishes
        /// connecting, and again on spawn for clients that connected while the host was still loading the scene.
        /// </summary>
        public void IssueLobbyProofServer(ulong clientId)
        {
            var manager = NetworkManager.Singleton;
            if (!IsServer || !IsSpawned || manager == null || clientId == NetworkManager.ServerClientId
                || !manager.ConnectedClients.ContainsKey(clientId)) return;
            if (SessionController.Instance == null || !SessionController.Instance.HostsInternetLobby) return;
            if (!_lobbyProofs.TryGetValue(clientId, out string proof))
                _lobbyProofs[clientId] = proof = NetLobbyProofRules.NewProof();
            LobbyProofRpc(new FixedString64Bytes(proof), RpcTarget.Single(clientId, RpcTargetUse.Temp));
        }

        private void IssueMissingLobbyProofsServer()
        {
            if (!IsServer || NetworkManager.Singleton == null) return;
            foreach (ulong client in NetworkManager.Singleton.ConnectedClientsIds)
                if (!_lobbyProofs.ContainsKey(client)) IssueLobbyProofServer(client);
        }

        /// <summary>Host only: the client's proof, forgotten here so each departure is handled once.</summary>
        public string TakeLobbyProofServer(ulong clientId)
            => IsServer && _lobbyProofs.Remove(clientId, out string proof) ? proof : null;

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        private void LobbyProofRpc(FixedString64Bytes proof, RpcParams rpcParams = default)
        {
            if (!IsServer) SessionController.Instance?.ReceiveLobbyProof(proof.ToString());
        }
    }
}
