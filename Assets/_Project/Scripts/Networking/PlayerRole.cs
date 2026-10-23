using System;
using Unity.Collections;
using Unity.Netcode;

namespace ProjectHollywood.Networking
{
    public enum PlayerRole : byte
    {
        None = 0,
        Survivor = 1,
        Hunter = 2,
        Spectator = 3
    }

    public enum MatchPhase : byte
    {
        WaitingForPlayers = 0,
        Countdown = 1,
        Playing = 2,
        RoundTransition = 3,
        Results = 4
    }

    public enum RoundStage : byte
    {
        None = 0,
        Round1 = 1,
        Round2 = 2,
        Round3 = 3
    }

    public enum MatchWinReason : byte
    {
        None = 0,
        HunterEliminatedAll = 1,
        SurvivorsOutlastedTimer = 2,
        HostEndedMatch = 3,
        SurvivorsEscaped = 4,
        PartyNeverEnds = 5
    }

    /// <summary>What a player is on, shown beside their name in a lobby that mixes PC and phone players.</summary>
    public enum PlayerPlatform : byte
    {
        Unknown = 0,
        Pc = 1,
        Phone = 2
    }

    public static class PlayerPlatforms
    {
        /// <summary>This copy of the game: phones and tablets (and the editor's Device Simulator) are Phone.</summary>
        public static PlayerPlatform Local => UnityEngine.Application.isMobilePlatform ? PlayerPlatform.Phone : PlayerPlatform.Pc;

        /// <summary>A guest's ticket value, or Unknown for anything that isn't a platform (the value comes from the guest).</summary>
        public static PlayerPlatform Parse(int value) =>
            value == (int)PlayerPlatform.Pc || value == (int)PlayerPlatform.Phone ? (PlayerPlatform)value : PlayerPlatform.Unknown;

        public static string Tag(PlayerPlatform platform) => platform switch
        {
            PlayerPlatform.Pc => "PC",
            PlayerPlatform.Phone => "PHONE",
            _ => ""
        };
    }

    [Serializable]
    public struct PlayerSessionData : INetworkSerializable, IEquatable<PlayerSessionData>
    {
        public ulong clientId;
        public FixedString64Bytes playerName;
        public PlayerRole role;
        public PlayerRole preferredRole;
        public int health;
        public bool isAlive;
        public bool isHidden;
        public bool isBot;
        public bool isReady;
        public bool isConnected;
        public double reconnectDeadline;
        public int medkitCount;
        public int babyOilCount;
        public int batDurability;
        public PlayerPlatform platform;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref clientId);
            serializer.SerializeValue(ref playerName);
            serializer.SerializeValue(ref role);
            serializer.SerializeValue(ref preferredRole);
            serializer.SerializeValue(ref health);
            serializer.SerializeValue(ref isAlive);
            serializer.SerializeValue(ref isHidden);
            serializer.SerializeValue(ref isBot);
            serializer.SerializeValue(ref isReady);
            serializer.SerializeValue(ref isConnected);
            serializer.SerializeValue(ref reconnectDeadline);
            serializer.SerializeValue(ref medkitCount);
            serializer.SerializeValue(ref babyOilCount);
            serializer.SerializeValue(ref batDurability);
            serializer.SerializeValue(ref platform);
        }

        public bool Equals(PlayerSessionData other)
        {
            return clientId == other.clientId &&
                   playerName.Equals(other.playerName) &&
                   role == other.role &&
                   preferredRole == other.preferredRole &&
                   health == other.health &&
                   isAlive == other.isAlive &&
                   isHidden == other.isHidden &&
                   isBot == other.isBot &&
                   isReady == other.isReady && isConnected == other.isConnected &&
                   reconnectDeadline.Equals(other.reconnectDeadline) &&
                   medkitCount == other.medkitCount &&
                   babyOilCount == other.babyOilCount &&
                   batDurability == other.batDurability &&
                   platform == other.platform;
        }
    }
}
