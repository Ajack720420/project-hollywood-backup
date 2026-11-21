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

        // Dodges (the direction enum, envelopes, evade window and timing) live in EvadeRules; these keep the older names.
        public static DodgeEnvelope Envelope(DodgeDirection direction) => EvadeRules.Envelope(direction);
        public static float DodgeProgress(DodgeEnvelope envelope, float t) => EvadeRules.Progress(envelope, t);
        public static DodgeDirection DirectionFromInput(Vector2 move) => EvadeRules.Plan(move, 0f).kind;

        // Oil knockdown: fall, stay down briefly, get up. Fixed length, never refreshed by further oil, and followed by
        // MechanicsTuning.knockdownImmunity. Variant 0 is the puddle slip (feet fly out, onto the back); variant 1 is the
        // stumble backwards from a second direct splash, whose end pose (sitting, torso 30 deg back) is the get-up's first
        // frame. Taking damage while down skips straight to getting up. Variant 3 is a slip on one of Diddy's slip traps
        // (OilTrapRules): the same fall, then flat on the floor long enough that the whole knockdown lasts twice a puddle
        // slip's (2026-11-17, user: traps should "down the enemy for twice as long").
        public const byte SlipKnockdown = 0, StumbleKnockdown = 1, LaunchKnockdown = 2, TrapSlipKnockdown = 3;
        /// <summary>Either slip, a puddle's or a trap's: the feet fly out, and a guest at a run slides on along the ground.</summary>
        public static bool IsSlip(byte variant) => variant == SlipKnockdown || variant == TrapSlipKnockdown;
        public const float KnockdownGetUp = 1.6f;
        // Variant 2 is a launch: Diddy's axe throws a guest across the street (the host flies the capsule on an arc and it
        // slides to a stop), the body flopping as a ragdoll until the short get-up. While it flies they can't be hit again.
        public const float LaunchSpeed = 8.5f, LaunchUp = 5.2f, LaunchFriction = 2.6f;
        /// <summary>The axe can't touch a thrown guest for the whole throw and get-up and this long after: the throw clears
        /// them out of reach. (With protection only while airborne, Diddy reached them mid get-up nearly every time, and a
        /// hit became a down: Diddy won every After-Party bot match.)</summary>
        public const float LaunchGrace = .6f;
        public static float LaunchShieldSeconds => KnockdownSeconds(LaunchKnockdown) + LaunchGrace;
        /// <summary>A hit that leaves a guest standing but can't throw them (already on the floor, mid-vault, pulled by the
        /// oil, seated) still keeps the axe off them this long: time to get up and go, not a free second swing. (Without it,
        /// a slip or a vault turned one hit into a down a second later.)</summary>
        public const float HitShieldSeconds = KnockdownGetUp + LaunchGrace;
        /// <summary>A slip at a run carries this share of the running speed into a slide along the ground (capped).</summary>
        public const float SlipCarry = 1.1f, SlipMaxSpeed = 9f;
        public static float KnockdownFall(byte variant) => variant == StumbleKnockdown ? 1.8f : variant == LaunchKnockdown ? 1.15f : .95f;
        public static float KnockdownDown(byte variant) => variant == StumbleKnockdown ? .2f : variant == LaunchKnockdown ? .4f :
            variant == TrapSlipKnockdown ? .55f + KnockdownSeconds(SlipKnockdown) : .55f;
        public static float KnockdownGetUpSeconds(byte variant) => variant == LaunchKnockdown ? 1f : KnockdownGetUp;
        public static float KnockdownSeconds(byte variant) => KnockdownFall(variant) + KnockdownDown(variant) + KnockdownGetUpSeconds(variant);
        /// <summary>A launched guest is in the air or sliding (the host flies the capsule) until the get-up starts.</summary>
        public static bool LaunchProtected(byte variant, float elapsed) => variant == LaunchKnockdown && elapsed < KnockdownFall(variant) + KnockdownDown(variant);
        public enum KnockdownPhase { Falling, Down, GettingUp, Done }
        public static KnockdownPhase Knockdown(byte variant, float elapsed, out float phaseTime)
        {
            float fall = KnockdownFall(variant), down = KnockdownDown(variant);
            if (elapsed < fall) { phaseTime = elapsed; return KnockdownPhase.Falling; }
            if (elapsed < fall + down) { phaseTime = elapsed - fall; return KnockdownPhase.Down; }
            if (elapsed < fall + down + KnockdownGetUpSeconds(variant)) { phaseTime = elapsed - fall - down; return KnockdownPhase.GettingUp; }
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
