using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>Which clip a dodge plays (the dodge's BodyAction variant): the dive roll, or a standing side evade.</summary>
    public enum DodgeDirection : byte { Forward, Left, Right }

    /// <summary>
    /// One dodge's shape. The clip is sampled through a time warp that skips its own wind-up and front-loads it, and the host
    /// moves the capsule along the clip's measured pelvis travel through the same warp, so the body bursts away at once,
    /// eases into the recovery, and the feet stay on the ground they cover.
    /// </summary>
    public struct DodgeEnvelope
    {
        public float distance, seconds;
        /// <summary>Clip phase (0..1) the dodge starts at: the clip's crouch or lean before it moves is skipped.</summary>
        public float clipStart;
        /// <summary>Ease-out power of the time warp. Above 1 the dive and the push-off play fastest, the recovery slowest.</summary>
        public float burst;
        /// <summary>Seconds from the start in which a swing passes through them (the evade's invulnerable part).</summary>
        public float evadeSeconds;
        /// <summary>Seconds from the start after which moving, swinging or another dodge cuts the recovery short.</summary>
        public float cancelSeconds;
        /// <summary>The clip's own pelvis travel: (clip phase, share of the clip's distance).</summary>
        public Vector2[] travel;
    }

    /// <summary>What a dodge request becomes: which clip, which way the capsule travels and which way the body faces.</summary>
    public struct DodgePlan
    {
        public DodgeDirection kind;
        public float travelYaw, bodyYaw;
    }

    /// <summary>
    /// The guests' evade, shaped like an action game's: it goes the way the stick points (relative to the camera), bursts
    /// out faster than a run, passes through the axe while it is committed, and hands control back early. Stamina is what
    /// limits it, not a long cooldown. Shared by the host (which moves the capsule and decides hits) and the presenters.
    /// </summary>
    public static class EvadeRules
    {
        // Pelvis travel measured from each clip (Recordings/MechanicAnimationBake_2026-10-20/analysis): the dive roll is
        // nearly linear over its 2.2 s; the standing side evade crouches for 0.1 s, then hops at an even speed.
        private static readonly Vector2[] RollTravel = { new Vector2(0, 0), new Vector2(.09f, .085f), new Vector2(.27f, .26f), new Vector2(.45f, .45f), new Vector2(.64f, .64f), new Vector2(.82f, .82f), new Vector2(1, 1) };
        private static readonly Vector2[] SideTravel = { new Vector2(0, 0), new Vector2(.06f, .025f), new Vector2(.17f, .13f), new Vector2(.39f, .37f), new Vector2(.61f, .62f), new Vector2(.83f, .857f), new Vector2(.94f, .967f), new Vector2(1, 1) };

        /// <summary>The dive roll: 3.8 m in 0.86 s, leaving at 7.7 m/s; through the axe for the dive and the tumble (0.4 s), run
        /// out of it after 0.6 s.</summary>
        public static readonly DodgeEnvelope Roll = new DodgeEnvelope
            { distance = 3.8f, seconds = .86f, clipStart = .07f, burst = 1.9f, evadeSeconds = .4f, cancelSeconds = .6f, travel = RollTravel };
        /// <summary>The side evade: 2.2 m in 0.52 s, leaving at 7.2 m/s; through the axe for the push-off and the hop (0.3 s), free
        /// again after 0.36 s.</summary>
        public static readonly DodgeEnvelope Side = new DodgeEnvelope
            { distance = 2.2f, seconds = .52f, clipStart = .1f, burst = 1.8f, evadeSeconds = .3f, cancelSeconds = .36f, travel = SideTravel };

        public static DodgeEnvelope Envelope(DodgeDirection direction) => direction == DodgeDirection.Forward ? Roll : Side;

        /// <summary>Stick angles (degrees off forward) that make a side evade; nearer forward or back is the roll.</summary>
        public const float SideFrom = 50f, SideTo = 145f;
        /// <summary>A stick inside this is at rest.</summary>
        public const float StickRest = .2f;
        /// <summary>With the stick at rest, a threat this close is evaded across its line instead of rolling forward.</summary>
        public const float ThreatRange = 8f;
        /// <summary>A press this early (while another dodge or a swing is still running) is kept and played the moment it can be.</summary>
        public const float BufferSeconds = .25f;
        /// <summary>A guest's own request may be dated back this far by the host, to where they pressed it on their screen.</summary>
        public const float MaxRewind = .15f;
        /// <summary>A swing that passed through the evade gives back this much stamina, so a well-read swing can be read again.</summary>
        public const float EvadeRefund = 18f;

        /// <summary>Normalised clip phase (0..1) at normalised dodge time <paramref name="t"/>.</summary>
        public static float ClipPhase(in DodgeEnvelope envelope, float t) =>
            envelope.clipStart + (1f - envelope.clipStart) * (1f - Mathf.Pow(1f - Mathf.Clamp01(t), Mathf.Max(1f, envelope.burst)));

        /// <summary>Share of the dodge's distance covered at normalised time <paramref name="t"/> (0 at the start, 1 at the end).</summary>
        public static float Progress(in DodgeEnvelope envelope, float t)
        {
            float from = Travel(envelope.travel, envelope.clipStart);
            return Mathf.Clamp01((Travel(envelope.travel, ClipPhase(envelope, t)) - from) / Mathf.Max(.001f, 1f - from));
        }

        private static float Travel(Vector2[] k, float u)
        {
            u = Mathf.Clamp01(u);
            for (int i = 1; i < k.Length; i++)
                if (u <= k[i].x) return Mathf.Lerp(k[i - 1].y, k[i].y, Mathf.InverseLerp(k[i - 1].x, k[i].x, u));
            return 1f;
        }

        /// <summary>Is a dodge <paramref name="elapsed"/> seconds in still passing through swings?</summary>
        public static bool Evading(in DodgeEnvelope envelope, float elapsed) => elapsed >= 0f && elapsed < envelope.evadeSeconds;

        /// <summary>Has a dodge reached its recovery, where moving, swinging or dodging again ends it?</summary>
        public static bool Recovering(in DodgeEnvelope envelope, float elapsed) => elapsed >= envelope.cancelSeconds;

        /// <summary>
        /// The dodge the stick asks for. <paramref name="facingYaw"/> is where the camera (and so the body) faces. Mostly
        /// sideways is a side evade that travels where the stick points, the body turned so the clip's sideways hop lines up
        /// with it; forward, back and the diagonals near them are the dive roll toward the stick, the body turning into it.
        /// A stick at rest rolls forward (EvadeThreat picks a side evade instead when someone is close).
        /// </summary>
        public static DodgePlan Plan(Vector2 move, float facingYaw)
        {
            if (move.sqrMagnitude < StickRest * StickRest) return new DodgePlan { kind = DodgeDirection.Forward, travelYaw = facingYaw, bodyYaw = facingYaw };
            float local = Mathf.Atan2(move.x, move.y) * Mathf.Rad2Deg;
            float travel = Mathf.Repeat(facingYaw + local, 360f), off = Mathf.Abs(local);
            if (off > SideFrom && off < SideTo)
            {
                var kind = local < 0f ? DodgeDirection.Left : DodgeDirection.Right;
                return new DodgePlan { kind = kind, travelYaw = travel, bodyYaw = Mathf.Repeat(travel + (kind == DodgeDirection.Left ? 90f : -90f), 360f) };
            }
            return new DodgePlan { kind = DodgeDirection.Forward, travelYaw = travel, bodyYaw = travel };
        }

        /// <summary>
        /// With the stick at rest and someone close: the two evades that cross their line without turning the body. A threat
        /// ahead or behind is side-stepped (right first); one off to the side is rolled past, forward first. The host takes
        /// whichever has more room.
        /// </summary>
        public static void EvadeThreat(Vector3 self, float facingYaw, Vector3 threat, out DodgePlan first, out DodgePlan second)
        {
            float bearing = Mathf.Abs(Mathf.DeltaAngle(facingYaw, LockOnRules.YawTo(self, threat)));
            if (bearing < 60f || bearing > 120f)
            {
                first = Facing(DodgeDirection.Right, facingYaw); second = Facing(DodgeDirection.Left, facingYaw);
                return;
            }
            first = Facing(DodgeDirection.Forward, facingYaw);
            second = Plan(new Vector2(0f, -1f), facingYaw);
        }

        /// <summary>
        /// A guest's dodge on their own client runs ahead of the host: it is stepped one movement command at a time, there and
        /// again on the host when the command arrives, so both make the same decisions on the same command. Command
        /// <paramref name="tick"/> (1 = the one it started on) of <paramref name="dt"/> seconds with stick <paramref name="move"/>:
        /// false when this command is on foot instead (the dodge is over, or its recovery had begun and the stick is pushed),
        /// else the share of the distance covered by its end.
        /// </summary>
        public static bool DodgeTick(in DodgeEnvelope envelope, int tick, float dt, Vector2 move, out float progress)
        {
            progress = 1f;
            float before = (tick - 1) * dt;
            if (tick < 1 || before >= envelope.seconds - 1e-4f) return false;
            if (before >= envelope.cancelSeconds - 1e-4f && move.sqrMagnitude > StickRest * StickRest) return false;
            progress = Progress(envelope, Mathf.Min(1f, tick * dt / envelope.seconds));
            return true;
        }

        /// <summary>Has a command-stepped dodge (see DodgeTick) run far enough, after <paramref name="ticks"/> commands, to start the next?</summary>
        public static bool ReadyAfter(in DodgeEnvelope envelope, int ticks, float dt, float cooldown) => ticks * dt >= envelope.cancelSeconds + cooldown - 1e-4f;

        /// <summary>Set on a dodge's BodyAction variant when the guest's own client stepped it first (its owner has already
        /// drawn it, so draws its own copy, not the host's).</summary>
        public const byte PredictedVariant = 0x80;
        public static DodgeDirection KindOf(byte variant) => (DodgeDirection)(variant & 0x7F);

        /// <summary>A plan from a client: a known clip, finite angles, and the body turned the way that clip needs.</summary>
        public static bool Valid(in DodgePlan plan)
        {
            if (plan.kind > DodgeDirection.Right || float.IsNaN(plan.travelYaw) || float.IsInfinity(plan.travelYaw) ||
                float.IsNaN(plan.bodyYaw) || float.IsInfinity(plan.bodyYaw)) return false;
            float turn = plan.kind == DodgeDirection.Left ? 90f : plan.kind == DodgeDirection.Right ? -90f : 0f;
            return Mathf.Abs(Mathf.DeltaAngle(plan.travelYaw + turn, plan.bodyYaw)) < 1f;
        }

        /// <summary>Unit travel direction (on the ground) of a plan.</summary>
        public static Vector3 TravelVector(in DodgePlan plan) => Quaternion.Euler(0f, plan.travelYaw, 0f) * Vector3.forward;

        /// <summary>The old body-relative pick (bots and probes): left, right or the forward roll, in the direction the body faces.</summary>
        public static DodgePlan Facing(DodgeDirection direction, float facingYaw)
        {
            float travel = direction == DodgeDirection.Left ? facingYaw - 90f : direction == DodgeDirection.Right ? facingYaw + 90f : facingYaw;
            return new DodgePlan { kind = direction, travelYaw = Mathf.Repeat(travel, 360f), bodyYaw = Mathf.Repeat(facingYaw, 360f) };
        }

        /// <summary>
        /// When the host starts a guest's own dodge: back at the moment they pressed it, as their clock had it, but never more
        /// than <see cref="MaxRewind"/> ago nor in the future. Movement and the evade window then line up with what they saw.
        /// </summary>
        public static double StartTime(double now, double pressedAt) =>
            double.IsNaN(pressedAt) || pressedAt <= 0 ? now : System.Math.Min(now, System.Math.Max(now - MaxRewind, pressedAt));

        /// <summary>
        /// How much the drawn body is turned away from the capsule's facing, eased toward <paramref name="target"/> (both in
        /// degrees). A roll that turns the body round, or the turn back to the camera after it, is a quick pivot, not a snap.
        /// </summary>
        public static float EaseTurn(float shown, float target, float deltaTime, float rate = 26f) =>
            target + Mathf.DeltaAngle(target, shown) * Mathf.Exp(-rate * Mathf.Max(0f, deltaTime));
    }
}
