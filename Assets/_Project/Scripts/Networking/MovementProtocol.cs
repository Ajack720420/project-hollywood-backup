using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Networking
{
    public struct MovementCommand : INetworkSerializable
    {
        public uint sequence, epoch;
        public Vector2 move;
        public float yaw;
        public bool sprint, jump;
        public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
        {
            s.SerializeValue(ref sequence); s.SerializeValue(ref epoch); s.SerializeValue(ref move);
            s.SerializeValue(ref yaw); s.SerializeValue(ref sprint); s.SerializeValue(ref jump);
        }
    }

    public struct MovementSnapshot : INetworkSerializable
    {
        public uint serial;
        public uint sequence, epoch;
        public Vector3 position;
        public float yaw, vertical;
        public byte mode;
        public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
        {
            s.SerializeValue(ref serial); s.SerializeValue(ref sequence); s.SerializeValue(ref epoch); s.SerializeValue(ref position);
            s.SerializeValue(ref yaw); s.SerializeValue(ref vertical); s.SerializeValue(ref mode);
        }
    }

    public struct MovementSnapshotOrder
    {
        private uint _serial;
        private bool _received;
        public uint Serial => _serial;
        public bool TryAccept(uint serial)
        {
            if (serial == 0 || (_received && !MovementProtocol.Newer(serial, _serial))) return false;
            _received = true; _serial = serial; return true;
        }
    }

    public static class MovementProtocol
    {
        public const int HistoryLimit = 128;
        public const int ServerQueueLimit = 12;
        public static bool Newer(uint value, uint previous) => unchecked((int)(value - previous)) > 0;
        public static bool Valid(MovementCommand input) => Gameplay.GameplayPhysics.IsFinite(input.move)
            && Gameplay.GameplayPhysics.IsFinite(input.yaw) && Mathf.Abs(input.yaw) <= 1000000 && input.sequence != 0;
        public static bool NeedsCorrection(Vector3 predicted, Vector3 authoritative)
            => (predicted - authoritative).sqrMagnitude > .0016f;
    }
}
