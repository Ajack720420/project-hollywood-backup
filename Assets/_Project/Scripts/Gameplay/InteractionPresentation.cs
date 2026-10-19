using System;
using Unity.Netcode;

namespace ProjectHollywood.Gameplay
{
    // One-shot "this player just did something with their hands" events, replicated so every peer can play the
    // matching animation. Unlike CharacterAction these never block attacks or movement: they are presentation only.
    public enum InteractionKind : byte { None, Door, Pickup, Heal, Shred, Shout }

    public struct InteractionState : INetworkSerializable, IEquatable<InteractionState>
    {
        public InteractionKind kind;
        public uint sequence;
        public double started;
        public float duration;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref kind); serializer.SerializeValue(ref sequence);
            serializer.SerializeValue(ref started); serializer.SerializeValue(ref duration);
        }
        public bool Equals(InteractionState other) => kind == other.kind && sequence == other.sequence && started == other.started && duration == other.duration;
    }

    public static class InteractionTimeline
    {
        public const float DoorDuration = .85f, PickupDuration = 1f, HealDuration = 1.8f, ShredDuration = 1f, ShoutDuration = 1.6f;

        public static float DurationOf(InteractionKind kind)
        {
            switch (kind)
            {
                case InteractionKind.Door: return DoorDuration;
                case InteractionKind.Pickup: return PickupDuration;
                case InteractionKind.Heal: return HealDuration;
                case InteractionKind.Shred: return ShredDuration;
                case InteractionKind.Shout: return ShoutDuration;
                default: return 0;
            }
        }
    }
}
