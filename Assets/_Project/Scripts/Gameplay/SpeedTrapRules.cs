using System;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// The speed trap's board as every peer sees it (MatchStateNetwork.SpeedTrap): the session's record and the last car
    /// clocked. The host keeps a copy in HangoutSession, so the record survives a trip into a map and back.
    /// </summary>
    public struct SpeedTrapState : INetworkSerializable, IEquatable<SpeedTrapState>
    {
        public FixedString32Bytes recordName, lastName;
        public ushort recordKmh, lastKmh;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref recordName); serializer.SerializeValue(ref recordKmh);
            serializer.SerializeValue(ref lastName); serializer.SerializeValue(ref lastKmh);
        }

        public bool Equals(SpeedTrapState other) =>
            recordKmh == other.recordKmh && lastKmh == other.lastKmh && recordName.Equals(other.recordName) && lastName.Equals(other.lastName);
        public override bool Equals(object obj) => obj is SpeedTrapState other && Equals(other);
        public override int GetHashCode() => (recordKmh * 397) ^ (lastKmh * 31) ^ recordName.GetHashCode() ^ (lastName.GetHashCode() * 7);
    }

    /// <summary>
    /// The open world's speed trap (HANGOUT_OPEN_WORLD_PLAN_2026-11-16.md, phase 4): a line across the Loop's south straight.
    /// Every driven car that crosses it, either way, is clocked by the host; the time goes up on the board over the line and
    /// to everyone, and the fastest stands as the session's record.
    /// </summary>
    public static class SpeedTrapRules
    {
        /// <summary>The line across the south straight: 90 m east of the south road's junction, 250 m on from the west bend.</summary>
        public const float LineX = 90f;
        public static float LineZ => -HangoutWorldLayout.LoopRadius;
        /// <summary>How far either side of the Loop's centre line a crossing counts: the carriageway, shoulders and a metre.</summary>
        public static float HalfWidth => HangoutWorldLayout.LoopWidth * .5f + HangoutWorldLayout.LoopShoulder + 1f;
        /// <summary>Slower than this isn't worth a flash.</summary>
        public const int MinKmh = 40;
        /// <summary>One car is clocked once in this long (rocking back and forth over the line counts once).</summary>
        public const float CooldownSeconds = 4f;
        /// <summary>A jump longer than this between two looks is a teleport (put back, BACK TO SPAWN), not a drive.</summary>
        public const float MaxStep = 10f;

        /// <summary>True when a car went over the line between two positions, either way, on the road.</summary>
        public static bool Crossed(Vector3 from, Vector3 to)
        {
            if ((from.x < LineX) == (to.x < LineX)) return false;
            float dx = to.x - from.x, dz = to.z - from.z;
            if (dx * dx + dz * dz > MaxStep * MaxStep) return false;
            float z = from.z + dz * ((LineX - from.x) / dx);
            return Mathf.Abs(z - LineZ) <= HalfWidth;
        }

        public static int Kmh(float metresPerSecond) => Mathf.RoundToInt(Mathf.Abs(metresPerSecond) * 3.6f);
        public static bool Counts(int kmh) => kmh >= MinKmh;

        /// <summary>The board after a car is clocked: the last time always, the record when it's beaten.</summary>
        public static SpeedTrapState Clock(SpeedTrapState board, string driver, int kmh, out bool record)
        {
            var name = new FixedString32Bytes(WorldTripRules.ShortName(driver));
            ushort speed = (ushort)Mathf.Clamp(kmh, 0, ushort.MaxValue);
            record = speed > board.recordKmh;
            board.lastName = name; board.lastKmh = speed;
            if (record) { board.recordName = name; board.recordKmh = speed; }
            return board;
        }

        /// <summary>What everyone is told: "SPEED TRAP · JAY 142 KM/H · NEW RECORD", or the record to beat.</summary>
        public static string Clocked(string driver, int kmh, bool record, SpeedTrapState before) => record
            ? $"SPEED TRAP · {Upper(WorldTripRules.ShortName(driver))} {kmh} KM/H · NEW RECORD"
            : $"SPEED TRAP · {Upper(WorldTripRules.ShortName(driver))} {kmh} KM/H · RECORD {Upper(before.recordName.ToString())} {before.recordKmh}";

        /// <summary>The board's two lines.</summary>
        public static string RecordLine(SpeedTrapState board) =>
            board.recordKmh == 0 ? "RECORD  ---" : $"RECORD  {Upper(board.recordName.ToString())}  {board.recordKmh} KM/H";
        public static string LastLine(SpeedTrapState board) =>
            board.lastKmh == 0 ? "FLOOR IT DOWN THE STRAIGHT" : $"LAST  {Upper(board.lastName.ToString())}  {board.lastKmh} KM/H";

        static string Upper(string s) => (s ?? "").ToUpperInvariant();
    }
}
