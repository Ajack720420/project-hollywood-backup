using System;
using System.Collections.Generic;
using ProjectHollywood.Gameplay;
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
        // Neutral commands during menus/focus loss explicitly discard a pending landing jump on the host too.
        public bool cancelJump;
        public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
        {
            s.SerializeValue(ref sequence); s.SerializeValue(ref epoch); s.SerializeValue(ref move);
            s.SerializeValue(ref yaw); s.SerializeValue(ref sprint); s.SerializeValue(ref jump);
            s.SerializeValue(ref cancelJump);
        }
    }

    public struct MovementSnapshot : INetworkSerializable
    {
        public uint serial;
        public uint sequence, epoch;
        public Vector3 position;
        public float yaw, vertical;
        public byte mode;
        public JumpWindowState jumpState; // Authoritative windows, restored before replaying unacknowledged commands.
        // The ground velocity the host's movement weight carries (MovementWeightRules; zero with it off), restored with the
        // position before a replay so the owner's prediction accelerates and brakes from the host's speed.
        public Vector2 planar;
        // This epoch began with the host placing the player somewhere new (a spawn, a hiding spot): their camera turns to
        // the snapshot's yaw. Any other new epoch (a knockdown, a vault, a pull) leaves the camera where they had it.
        public bool turnCamera;
        public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
        {
            s.SerializeValue(ref serial); s.SerializeValue(ref sequence); s.SerializeValue(ref epoch); s.SerializeValue(ref position);
            s.SerializeValue(ref yaw); s.SerializeValue(ref vertical); s.SerializeValue(ref mode);
            s.SerializeValue(ref jumpState.buffered); s.SerializeValue(ref jumpState.grounded);
            s.SerializeValue(ref turnCamera);
            s.SerializeValue(ref planar);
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
        public static bool Newer(uint value, uint previous) => unchecked((int)(value - previous)) > 0;
        public static bool Valid(MovementCommand input) => Gameplay.GameplayPhysics.IsFinite(input.move)
            && Gameplay.GameplayPhysics.IsFinite(input.yaw) && Mathf.Abs(input.yaw) <= 1000000 && input.sequence != 0;
        public static bool NeedsCorrection(Vector3 predicted, Vector3 authoritative)
            => (predicted - authoritative).sqrMagnitude > .0016f;
    }

    /// <summary>What the host does for one remote player on one physics tick (MovementInputBuffer.BeginTick).</summary>
    public enum MovementTick
    {
        /// <summary>Simulate the input taken from the buffer.</summary>
        Simulate,
        /// <summary>
        /// The next input hasn't arrived yet but inputs are coming: keep the player where they are, so the late input
        /// moves them on from the same spot it did on their own screen.
        /// </summary>
        Hold,
        /// <summary>No input for a while: the player stands still.</summary>
        Idle
    }

    /// <summary>
    /// The host's queue of one remote player's movement inputs. Their own machine simulates one input per physics tick,
    /// and the host replays them in order, one per tick. Packets arrive unevenly, though (phones on Wi-Fi or mobile data
    /// most of all), and a host that stalls runs fewer ticks than real time, so inputs pile up. The host used to keep
    /// that pile for the rest of the match, as extra lag on that player, and threw all of it away once it reached 12,
    /// which snapped the player back. Now a late input holds the player still until it comes, and the host catches up
    /// afterwards with at most one extra input per tick. Extra inputs are paid for out of a budget that only real time
    /// earns, so sending inputs early never makes anyone faster than the clock allows.
    /// </summary>
    public sealed class MovementInputBuffer
    {
        /// <summary>Inputs kept waiting, about half a second's worth; past this the oldest is dropped.</summary>
        public const int Capacity = 24;
        /// <summary>Inputs left waiting after catching up, to ride out the next uneven packet.</summary>
        public const int Cushion = 1;
        /// <summary>How long the host waits for a late input before the player counts as idle.</summary>
        public const float HoldSeconds = .35f;

        private readonly Queue<MovementCommand> _inputs = new Queue<MovementCommand>(Capacity);
        private double _budget, _lastTick, _lastArrival = double.NegativeInfinity;
        private bool _ticked;

        public int Count => _inputs.Count;
        /// <summary>Inputs simulated per tick beyond the first, to catch up.</summary>
        public int CaughtUp { get; private set; }
        /// <summary>Inputs dropped because the buffer was full.</summary>
        public int Dropped { get; private set; }

        public void Add(MovementCommand input, double now)
        {
            if (_inputs.Count >= Capacity) { _inputs.Dequeue(); Dropped++; }
            _inputs.Enqueue(input);
            _lastArrival = now;
        }

        /// <summary>A new movement epoch: the inputs still waiting belong to the old one.</summary>
        public void Clear() => _inputs.Clear();

        /// <summary>
        /// The start of a host physics tick at real time <paramref name="now"/>, <paramref name="tickSeconds"/> after the
        /// last one in game time.
        /// </summary>
        public MovementTick BeginTick(double now, double tickSeconds, out MovementCommand input)
        {
            // Every tick's worth of real time earns one input; each input simulated spends one. What a tick without an
            // input, or a stall, leaves unspent is what catching up may use (never more than the buffer can hold).
            if (!_ticked) { _ticked = true; _lastTick = now - tickSeconds; }
            if (now > _lastTick && tickSeconds > 0d)
            {
                _budget = Math.Min(Capacity, _budget + (now - _lastTick) / tickSeconds);
                _lastTick = now;
            }
            if (_inputs.Count > 0) { input = _inputs.Dequeue(); _budget -= 1d; return MovementTick.Simulate; }
            input = default;
            return now - _lastArrival <= HoldSeconds ? MovementTick.Hold : MovementTick.Idle;
        }

        /// <summary>One more waiting input this tick, while there's a backlog and budget for it.</summary>
        public bool TryCatchUp(out MovementCommand input)
        {
            input = default;
            if (_inputs.Count <= Cushion || _budget < 1d) return false;
            input = _inputs.Dequeue(); _budget -= 1d; CaughtUp++;
            return true;
        }
    }
}
