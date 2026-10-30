using System;
using Unity.Netcode;

namespace ProjectHollywood.Gameplay
{
    public enum HunterEquipment : byte { Axe, OilGun, Throwable }
    // Pour has no upper-body clip on purpose: the guest keeps running and the left arm is posed by IK (UniqueItemPresentation).
    public enum CharacterAction : byte { None, Equip, Axe, Bat, Fire, Throw, Eliminate, Pour }
    public struct CharacterActionState : INetworkSerializable, IEquatable<CharacterActionState>
    {
        public CharacterAction kind;
        public uint sequence;
        public double started;
        public float duration;
        /// <summary>A melee swing's target (MeleeAssistRules): the opponent's NetworkObjectId, 0 for none.</summary>
        public ulong target;
        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref kind); serializer.SerializeValue(ref sequence);
            serializer.SerializeValue(ref started); serializer.SerializeValue(ref duration);
            serializer.SerializeValue(ref target);
        }
        public bool Equals(CharacterActionState other) => kind == other.kind && sequence == other.sequence && started == other.started && duration == other.duration && target == other.target;
    }
    public static class CombatTimeline
    {
        public const float AxeContact = .28f, AxeDuration = .74f;
        public const float BatContact = .22f, BatDuration = .78f;
        public const float FireContact = .16f, FireDuration = .40f;
        public const float ThrowContact = .30f, ThrowDuration = .65f;
    }
}
