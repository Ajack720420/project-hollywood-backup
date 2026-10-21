using System;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Networking
{
    // Replicated state of the movable Wal-Debt props (one shopping cart, three supply cartons).
    [Serializable]
    public struct PropState : INetworkSerializable, IEquatable<PropState>
    {
        public const byte Placed = 1, Consumed = 2;
        public ulong holder;      // NetworkObjectId of the carrier or pusher; 0 when nobody has it
        public Vector3 position;  // resting pose when Placed; otherwise the prop sits at its authored home
        public float yaw;
        public byte flags;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref holder); serializer.SerializeValue(ref position);
            serializer.SerializeValue(ref yaw); serializer.SerializeValue(ref flags);
        }
        public bool Equals(PropState other) => holder == other.holder && position == other.position && yaw == other.yaw && flags == other.flags;
    }

    // Server time at which each searchable shelf is stocked again (0 = stocked now).
    [Serializable]
    public struct ShelfStock : INetworkSerializable, IEquatable<ShelfStock>
    {
        public const int Capacity = 6;
        public double s0, s1, s2, s3, s4, s5;

        public double Get(int i) => i switch { 0 => s0, 1 => s1, 2 => s2, 3 => s3, 4 => s4, 5 => s5, _ => 0 };
        public ShelfStock With(int i, double readyAt)
        {
            var copy = this;
            switch (i) { case 0: copy.s0 = readyAt; break; case 1: copy.s1 = readyAt; break; case 2: copy.s2 = readyAt; break;
                case 3: copy.s3 = readyAt; break; case 4: copy.s4 = readyAt; break; case 5: copy.s5 = readyAt; break; }
            return copy;
        }
        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref s0); serializer.SerializeValue(ref s1); serializer.SerializeValue(ref s2);
            serializer.SerializeValue(ref s3); serializer.SerializeValue(ref s4); serializer.SerializeValue(ref s5);
        }
        public bool Equals(ShelfStock o) => s0 == o.s0 && s1 == o.s1 && s2 == o.s2 && s3 == o.s3 && s4 == o.s4 && s5 == o.s5;
    }

    /// <summary>
    /// World state for the animation mechanics (MechanicsWorldDirector owns the rules). It lives on the match object so
    /// it reaches late joiners with everything else; maps without the props simply never write it.
    /// </summary>
    public partial class MatchStateNetwork
    {
        public const int MechanicsPropCount = 4;
        public NetworkVariable<PropState> MechanicsProp0 = new NetworkVariable<PropState>();
        public NetworkVariable<PropState> MechanicsProp1 = new NetworkVariable<PropState>();
        public NetworkVariable<PropState> MechanicsProp2 = new NetworkVariable<PropState>();
        public NetworkVariable<PropState> MechanicsProp3 = new NetworkVariable<PropState>();
        public NetworkVariable<ShelfStock> MechanicsShelves = new NetworkVariable<ShelfStock>();

        public NetworkVariable<PropState> MechanicsProp(int index) => index switch
        {
            0 => MechanicsProp0, 1 => MechanicsProp1, 2 => MechanicsProp2, 3 => MechanicsProp3, _ => null,
        };
    }
}
