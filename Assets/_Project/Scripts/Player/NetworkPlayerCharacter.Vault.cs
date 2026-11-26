using System;
using ProjectHollywood.Gameplay;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Player
{
    /// <summary>
    /// One vault as the host started it (locomotion plan phase 5): its kind and its straight line. Written once a vault, so every
    /// peer can play the right clip by how far along the line the body has got. Presentation only; the vault itself stays the
    /// host's (_vaultTimer and friends).
    /// </summary>
    public struct VaultMove : INetworkSerializable, IEquatable<VaultMove>
    {
        public VaultKind kind;
        public ushort sequence;
        public Vector3 from, to;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref kind); serializer.SerializeValue(ref sequence);
            serializer.SerializeValue(ref from); serializer.SerializeValue(ref to);
        }
        public bool Equals(VaultMove other) => kind == other.kind && sequence == other.sequence && from == other.from && to == other.to;
    }

    public partial class NetworkPlayerCharacter
    {
        public NetworkVariable<VaultMove> VaultShown = new NetworkVariable<VaultMove>();
        private VaultKind _vaultKind;
        // Movement weight (phase 6): the ground speed going into a vault, carried out of it along its line (a vault starts a new
        // movement epoch, which would otherwise leave the player to build up speed again from standing on landing).
        private float _vaultCarrySpeed;

        private void CarryOutOfVaultServer()
        {
            Vector3 line = _vaultTargetPos - _vaultStartPos; line.y = 0f;
            _serverPlanar = _vaultKind != VaultKind.HaulOut && line.sqrMagnitude > .01f ? line.normalized * _vaultCarrySpeed : Vector3.zero;
            _vaultCarrySpeed = 0f;
        }

        // Server: share the vault that just started, before VaultPresentation goes up for it.
        private void ShowVaultServer(VaultKind kind, Vector3 from, Vector3 to)
        {
            _vaultKind = kind;
            if (!IsSpawned) return;
            VaultShown.Value = new VaultMove { kind = kind, sequence = (ushort)(VaultShown.Value.sequence + 1), from = from, to = to };
            SayServer(ProjectHollywood.Audio.VoiceLine.Vault);
        }

        // The share of the vault's line the capsule is at, from the share of its time: eased, except a pool climb-out, whose
        // clip is timed against a straight pull.
        private float VaultLineShare(float t) => _vaultKind == VaultKind.HaulOut ? t : VaultRules.Ease(t);
    }
}
