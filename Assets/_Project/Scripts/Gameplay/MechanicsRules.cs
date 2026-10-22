using System;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    // Timed full-body actions announced by the host. Like CharacterAction they replicate as (kind, sequence, start,
    // duration), so every peer — including one that joins mid-action — derives the same phase from server time.
    // None of them moves the controller or applies damage by itself: the host does that in NetworkPlayerCharacter.
    // DealHelp / DealFree: a guest kneeling to help a downed teammate up, or tearing up a teammate's contract (DealRules).
    public enum BodyActionKind : byte { None, Emote, Dodge, OilStumble, OilKnockdown, Reaction, Search, Drink, SeatEnter, SeatExit, PushEnter, PushExit, DealHelp, DealFree }
    public enum EmoteId : byte { None, SillyDance, Chicken, Point, Clap, Shrug, Taunt, Cheer, Victory, Disappointed }
    public enum DodgeDirection : byte { Forward, Left, Right }
    public enum ReactionKind : byte { Fear, Disappointed }
    public enum SearchKind : byte { Shelf, Pockets }
    // Persistent "what is this body attached to" state. Exclusive: one seat, one carton or one cart at a time.
    public enum HoldKind : byte { None, Seat, Carton, Cart }

    public struct BodyActionState : INetworkSerializable, IEquatable<BodyActionState>
    {
        public BodyActionKind kind;
        public byte variant;
        public uint sequence;
        public double started;
        public float duration;
        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref kind); serializer.SerializeValue(ref variant); serializer.SerializeValue(ref sequence);
            serializer.SerializeValue(ref started); serializer.SerializeValue(ref duration);
        }
        public bool Equals(BodyActionState other) => kind == other.kind && variant == other.variant && sequence == other.sequence && started == other.started && duration == other.duration;
    }

    public struct HoldState : INetworkSerializable, IEquatable<HoldState>
    {
        public HoldKind kind;
        public short id;
        public double since;
        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        { serializer.SerializeValue(ref kind); serializer.SerializeValue(ref id); serializer.SerializeValue(ref since); }
        public bool Equals(HoldState other) => kind == other.kind && id == other.id && since == other.since;
    }

    public struct EmoteInfo
    {
        public EmoteId id; public string label, clip; public bool loop; public float seconds;
        public EmoteInfo(EmoteId id, string label, string clip, bool loop, float seconds) { this.id = id; this.label = label; this.clip = clip; this.loop = loop; this.seconds = seconds; }
    }

    public static class MechanicsRules
    {
        // Emote wheel, in wheel order (clockwise from the top). One-shot durations play the baked, trimmed clip at (or near)
        // its recorded speed; loops (seams checked in the bake) run for MechanicsTuning.loopingEmoteSeconds unless cancelled.
        public static readonly EmoteInfo[] Emotes =
        {
            new EmoteInfo(EmoteId.Cheer, "CHEER", "emote_cheer", false, 1.9f),
            new EmoteInfo(EmoteId.SillyDance, "SILLY DANCE", "emote_silly_dance", true, 0),
            new EmoteInfo(EmoteId.Point, "POINT", "emote_point", false, 2.0f),
            new EmoteInfo(EmoteId.Clap, "APPLAUD", "emote_clap", true, 0),
            new EmoteInfo(EmoteId.Shrug, "SHRUG", "emote_shrug", false, 2.0f),
            new EmoteInfo(EmoteId.Chicken, "CHICKEN DANCE", "emote_chicken", true, 0),
            new EmoteInfo(EmoteId.Taunt, "TAUNT", "emote_taunt", false, 1.95f),
            new EmoteInfo(EmoteId.Disappointed, "DISAPPOINTED", "react_disappointed", false, 3.3f),
            new EmoteInfo(EmoteId.Victory, "VICTORY", "emote_victory", false, 4.6f),
        };

        public static bool TryGetEmote(EmoteId id, out EmoteInfo info)
        {
            foreach (var e in Emotes) if (e.id == id) { info = e; return true; }
            info = default; return false;
        }

        public static float EmoteSeconds(EmoteId id, MechanicsTuning tuning) =>
            TryGetEmote(id, out var e) ? (e.loop ? Mathf.Max(1f, tuning.loopingEmoteSeconds) : e.seconds) : 0f;

        // Dodge envelopes are fitted to each clip's own measured pelvis travel (Recordings/MechanicAnimationBake_2026-10-20/
        // analysis): the dive roll covers 3.81 m of source travel over its 2.2 s trim, nearly linearly; the standing side
        // evades cover 1.91 m over 0.9 s with a soft start. Distances are scaled to the survivor rig (pelvis ratio .95) and
        // the clips are played a little faster than recorded; the host moves the capsule along Travel, never the animation.
        public struct DodgeEnvelope { public float distance, seconds; public Vector2[] travel; }
        private static readonly Vector2[] RollTravel = { new Vector2(0, 0), new Vector2(.09f, .085f), new Vector2(.27f, .26f), new Vector2(.45f, .45f), new Vector2(.64f, .64f), new Vector2(.82f, .82f), new Vector2(1, 1) };
        private static readonly Vector2[] SideTravel = { new Vector2(0, 0), new Vector2(.06f, .025f), new Vector2(.17f, .13f), new Vector2(.39f, .37f), new Vector2(.61f, .62f), new Vector2(.83f, .857f), new Vector2(.94f, .967f), new Vector2(1, 1) };
        public static DodgeEnvelope Envelope(DodgeDirection direction) => direction == DodgeDirection.Forward
            ? new DodgeEnvelope { distance = 3.6f, seconds = 1.35f, travel = RollTravel }
            : new DodgeEnvelope { distance = 1.8f, seconds = .75f, travel = SideTravel };

        // Fraction of the envelope distance covered at normalised time t (0..1).
        public static float DodgeProgress(DodgeEnvelope envelope, float t)
        {
            t = Mathf.Clamp01(t); var k = envelope.travel;
            for (int i = 1; i < k.Length; i++)
                if (t <= k[i].x) return Mathf.Lerp(k[i - 1].y, k[i].y, Mathf.InverseLerp(k[i - 1].x, k[i].x, t));
            return 1f;
        }

        public static Vector3 DodgeVector(DodgeDirection direction, Quaternion facing) =>
            facing * (direction == DodgeDirection.Forward ? Vector3.forward : direction == DodgeDirection.Left ? Vector3.left : Vector3.right);

        // Stick/keys -> dodge: mostly sideways input picks a side evade; anything else is the forward dive roll.
        public static DodgeDirection DirectionFromInput(Vector2 move)
        {
            if (Mathf.Abs(move.x) > .35f && Mathf.Abs(move.x) >= Mathf.Abs(move.y) * .8f) return move.x < 0 ? DodgeDirection.Left : DodgeDirection.Right;
            return DodgeDirection.Forward;
        }

        // Oil knockdown: fall, stay down briefly, get up. Fixed length, never refreshed by further oil, and followed by
        // MechanicsTuning.knockdownImmunity. Variant 0 is the puddle slip (feet fly out, onto the back); variant 1 is the
        // stumble backwards from a second direct splash, whose end pose (sitting, torso 30 deg back) is the get-up's first
        // frame. Taking damage while down skips straight to getting up.
        public const byte SlipKnockdown = 0, StumbleKnockdown = 1;
        public const float KnockdownGetUp = 1.6f;
        public static float KnockdownFall(byte variant) => variant == StumbleKnockdown ? 1.8f : .95f;
        public static float KnockdownDown(byte variant) => variant == StumbleKnockdown ? .2f : .55f;
        public static float KnockdownSeconds(byte variant) => KnockdownFall(variant) + KnockdownDown(variant) + KnockdownGetUp;
        public enum KnockdownPhase { Falling, Down, GettingUp, Done }
        public static KnockdownPhase Knockdown(byte variant, float elapsed, out float phaseTime)
        {
            float fall = KnockdownFall(variant), down = KnockdownDown(variant);
            if (elapsed < fall) { phaseTime = elapsed; return KnockdownPhase.Falling; }
            if (elapsed < fall + down) { phaseTime = elapsed - fall; return KnockdownPhase.Down; }
            if (elapsed < fall + down + KnockdownGetUp) { phaseTime = elapsed - fall - down; return KnockdownPhase.GettingUp; }
            phaseTime = 0; return KnockdownPhase.Done;
        }
        // The stagger reuses the first, still-standing part of the stumble.
        public const float StumbleClipSeconds = .85f;

        // Seats. The stand-to-sit clip moves the pelvis 0.46 m back (source scale); the host slides the capsule from the
        // approach point onto the seat over the same window, so the pelvis lands on the authored seat point.
        public const float SeatEnterSeconds = 1.8f, SeatExitSeconds = 1.8f, SeatApproachDistance = .45f;
        public const float SeatSlideStart = .3f, SeatSlideEnd = .8f;
        // Sodas: standing reuses the existing drinking motion (upper body, left hand), seated uses the seated sip (right
        // hand). The soda is spent and the benefit lands exactly once, at the consume point; interrupting before it keeps it.
        public const float DrinkStandingSeconds = 1.8f, DrinkSeatedSeconds = 3.2f, DrinkConsumeFraction = .5f;
        public static float DrinkSeconds(bool seated) => seated ? DrinkSeatedSeconds : DrinkStandingSeconds;

        // Wal-Debt props.
        public const float PushEnterSeconds = .7f, PushExitSeconds = .6f, CartHandleDistance = .95f;
        public const float PocketSearchSeconds = 1.8f;
        public const float ReactionFearSeconds = 2.0f, ReactionDisappointedSeconds = 3.0f;

        public static float ReactionSeconds(ReactionKind kind) => kind == ReactionKind.Fear ? ReactionFearSeconds : ReactionDisappointedSeconds;

        public static float RegenerateStamina(float current, float dt, float sinceSpend, MechanicsTuning tuning)
        {
            if (sinceSpend < tuning.staminaRegenDelay) return Mathf.Clamp(current, 0, tuning.staminaMax);
            return Mathf.Min(tuning.staminaMax, Mathf.Max(0, current) + tuning.staminaRegenPerSecond * dt);
        }

        public static bool CanRoleDodge(Networking.PlayerRole role, MechanicsTuning tuning) =>
            role == Networking.PlayerRole.Survivor ? tuning.survivorsCanDodge : role == Networking.PlayerRole.Hunter && tuning.huntersCanDodge;
    }

    // Accepts at most one request per interval and at most `burst` in any window (emote spam guard).
    public struct RequestLimiter
    {
        private double _nextAllowed, _windowStart;
        private int _inWindow;
        private bool _started;
        public bool Allow(double now, float interval, int burst, float window)
        {
            if (now < _nextAllowed) return false;
            if (!_started || now - _windowStart > window) { _started = true; _windowStart = now; _inWindow = 0; }
            if (_inWindow >= burst) return false;
            _inWindow++; _nextAllowed = now + interval; return true;
        }
        public void Reset() { this = default; }
    }
}
