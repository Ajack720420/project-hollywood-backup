using System.Collections.Generic;
using ProjectHollywood.Audio;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;
using UnityEngine;

namespace ProjectHollywood.Player
{
    public enum SurvivorThreat { Calm, Alert, Chased }
    // Cornered: chased with nowhere to run (SurvivorTactics.CorneredTick). New plans go on the end: tools log them by name.
    public enum SurvivorPlan { Wander, Objective, Pickup, Flee, Vault, Hide, Hidden, Fight, Down, Rescue, Interfere, Traitor, Cover, Cornered }

    /// <summary>
    /// The judgement calls behind a survivor bot, kept free of scene state so they can be tested: how loud Diddy is,
    /// how scared to be, whether an escape route runs into him, and when a hiding spot is safe to use.
    /// </summary>
    public static class SurvivorTacticsRules
    {
        // Seen this recently and this close: run. Heard or called out this recently: be careful.
        public const float ChasedMemory = 3f, ChasedRange = 22f, CloseHeardRange = 9f, AlertMemory = 15f, AlertRange = 30f;
        // Getting in or out of a spot rustles (HidingSpotInteractable.TransitionSoundRange); a full spot pings every 30 s.
        public const float SilentHideDistance = HidingSpotInteractable.TransitionSoundRange + 1f;
        public const float MaxHideSeconds = 25f;
        // Out of his sight this long and this far ahead, a guest may gamble on a closet even though he could hear the door.
        public const float GambleAfterLosingSight = 1.5f, GambleHideDistance = 7f;
        // Diddy's shout rattles guests within 9 m that he can see; his swing reaches about 2.4 m.
        public const float ShoutDanger = 9.5f, ReachMargin = 2.6f;

        // The traitor bot shadowing its mark (SurvivorTactics.TraitorTick): a teammate's few metres off (still well inside
        // DealRules.SnitchRadius), more room for a guest who has stopped, and close only to do the dirty work. It used to
        // stop at 3 m whenever Diddy was about, outside its 1.8 m trip, and stand there: in a phone nook that pinned a guest
        // for the rest of the match.
        public const float TraitorShadow = 5f, TraitorGiveRoom = 10f, TraitorShadowSlack = 2f;
        /// <summary>A mark that hasn't moved this long (and isn't uploading or hiding) gets TraitorGiveRoom.</summary>
        public const float TraitorStillSeconds = 4f;
        /// <summary>How long a strike may chase before the traitor gives up and backs off for TraitorStrikeRest.</summary>
        public const float TraitorStrikeSeconds = 4f, TraitorStrikeRest = 8f;
        /// <summary>Close enough to trip (DealRules.TripRange 1.8 m) or lock a hiding mark's closet (LockRange 3 m). The path
        /// follower stops about 1.5 m short of another body (BotCollisionSteering), so the trip reach must be beyond that.</summary>
        public const float TraitorTripReach = 1.7f, TraitorLockReach = 2.5f;

        public enum TraitorMove { Hold, Follow, StepBack, Strike }

        /// <summary>What the traitor bot does about its mark: strike when its dirty work is ready (and Diddy is near enough to
        /// cash in), otherwise keep the stand-off distance, never parked at the mark's elbow. A step back, once started, goes
        /// on to about the stand-off distance rather than stopping at the edge of the band.</summary>
        public static TraitorMove TraitorStance(float distance, bool strike, bool markStill, bool steppingBack = false)
        {
            if (strike) return TraitorMove.Strike;
            float want = TraitorStandOff(markStill);
            if (distance < want - (steppingBack ? .5f : 1.5f)) return TraitorMove.StepBack;
            return distance > want + TraitorShadowSlack ? TraitorMove.Follow : TraitorMove.Hold;
        }

        public static float TraitorStandOff(bool markStill) => markStill ? TraitorGiveRoom : TraitorShadow;

        /// <summary>How far a survivor hears Diddy's footsteps: the same step profile and wall muffling the hunter hears with.</summary>
        public static float HunterAudibleRange(bool sprinting, bool cloaked, bool lineOfSight, float hearing = 1f)
        {
            float range = StealthAudioRules.StepProfile(PlayerRole.Hunter, false, sprinting, cloaked).Range;
            return range * (lineOfSight ? 1f : HunterSearchMemory.OccludedHearing) * Mathf.Max(0f, hearing);
        }

        /// <summary>
        /// How scared to be. Placing him by the heartbeat (<paramref name="sinceFelt"/>, BotKitRules.LocateByBeat) is a reason
        /// for care, never to run: he hasn't seen or heard us, and running is loud.
        /// </summary>
        public static SurvivorThreat Classify(float sinceSeen, float sinceHeard, float distance, float sinceFelt = float.PositiveInfinity)
        {
            if (sinceSeen < ChasedMemory && distance < ChasedRange) return SurvivorThreat.Chased;
            if (sinceHeard < 2f && distance < CloseHeardRange) return SurvivorThreat.Chased;
            if (Mathf.Min(Mathf.Min(sinceSeen, sinceHeard), sinceFelt) < AlertMemory && distance < AlertRange) return SurvivorThreat.Alert;
            return SurvivorThreat.Calm;
        }

        /// <summary>
        /// The worst lead a route keeps over a hunter running straight at each point of it: metres of distance left after
        /// he covers what he can while the survivor gets there. Negative means he can be waiting (or swinging) on the route.
        /// Only the first <paramref name="horizon"/> metres count: further on, both will have changed plans.
        /// </summary>
        public static float InterceptMargin(IList<Vector3> corners, Vector3 hunter, float survivorSpeed, float hunterSpeed, float horizon = 24f)
        {
            if (corners == null || corners.Count == 0) return float.NegativeInfinity;
            float margin = float.PositiveInfinity, travelled = 0;
            survivorSpeed = Mathf.Max(.5f, survivorSpeed);
            margin = Mathf.Min(margin, Flat(corners[0], hunter));
            for (int i = 1; i < corners.Count && travelled < horizon; i++)
            {
                float leg = Flat(corners[i - 1], corners[i]);
                for (float along = 1f; along <= leg + .001f && travelled + along <= horizon; along += 1f)
                {
                    Vector3 point = Vector3.Lerp(corners[i - 1], corners[i], along / Mathf.Max(.001f, leg));
                    margin = Mathf.Min(margin, Flat(point, hunter) - hunterSpeed * (travelled + along) / survivorSpeed);
                }
                travelled += leg;
            }
            return margin;
        }

        /// <summary>
        /// A flee route he can be waiting on (a negative InterceptMargin) loses this much: more than everything else a
        /// route can score put together, so it is only run when there is nothing he can't cut off. Without it such a route
        /// still won on where it ended (far from him, out of his sight, near a closet), and the guest ran into him.
        /// </summary>
        public const float CutOffPenalty = 100f;

        /// <summary>What a flee route's lead over him (InterceptMargin) is worth: a little either way for a few metres more
        /// or less, and CutOffPenalty off the moment he can be standing on it first.</summary>
        public static float MarginScore(float margin) =>
            Mathf.Clamp(margin - ReachMargin, -12f, 8f) * 2.5f - (margin < 0f ? CutOffPenalty : 0f);

        /// <summary>A route counts as walking into him when it passes this close to where he stands (his swing starts at
        /// 2.9 m and the lunge carries it in) within its first IntoHimHorizon metres.</summary>
        public const float IntoHimReach = 3.5f, IntoHimHorizon = 12f;

        /// <summary>
        /// Does this route walk into a Diddy the guest can see? True when, early on, it comes inside his reach and a good
        /// stride nearer him than where it starts: through the doorway he is standing in, round the car he is behind.
        /// That is never a way out (the guest turns to face him instead, SurvivorTactics.CorneredTick). A route that only
        /// starts inside his reach (he is already on top of us) and leads away is not one of these, and stretches a storey
        /// above or below him don't count.
        /// </summary>
        public static bool LeadsIntoHim(IList<Vector3> corners, Vector3 hunter, float reach = IntoHimReach, float horizon = IntoHimHorizon)
        {
            if (corners == null || corners.Count < 2) return false;
            float within = Mathf.Min(reach, Flat(corners[0], hunter) - 1f), travelled = 0f;
            if (within <= 0f) return false;
            for (int i = 1; i < corners.Count && travelled < horizon; i++)
            {
                Vector3 a = corners[i - 1], b = corners[i];
                float leg = Flat(a, b);
                // Only as much of this leg as is left of the horizon.
                if (leg > horizon - travelled) b = Vector3.Lerp(a, b, (horizon - travelled) / leg);
                Vector2 ab = new Vector2(b.x - a.x, b.z - a.z), ah = new Vector2(hunter.x - a.x, hunter.z - a.z);
                float t = ab.sqrMagnitude > .0001f ? Mathf.Clamp01(Vector2.Dot(ah, ab) / ab.sqrMagnitude) : 0f;
                if ((ah - ab * t).magnitude < within && OnHisLevel(Mathf.Lerp(a.y, b.y, t), hunter.y)) return true;
                travelled += leg;
            }
            return false;
        }

        // Getting up from a throw (or a slip) with him standing over them: a player rolls clear the moment they can, and
        // the throw's grace (MechanicsRules.LaunchGrace) covers the roll. How often a bot manages it goes with the
        // difficulty: about 3 in 5 on Normal, not every time.
        public const float RiseRollRange = 6f;
        /// <summary>The roll needs this much open floor to be worth making, and is kept trying this long after getting up
        /// (the body can take a few frames to be let go of the get-up).</summary>
        public const float RiseRollRoom = 1f, RiseRollWindow = .6f;

        public static float RiseRollChance(float dodgeSkill) => Mathf.Clamp01(.2f + .8f * dodgeSkill);

        /// <summary>Roll away on getting up? Only from a Diddy who is close, in the clear and able to swing, and only when
        /// the bot's nerve holds (<paramref name="roll01"/> is a uniform random value).</summary>
        public static bool RollAwayOnRising(float hunterDistance, bool hunterDangerous, bool clearLine, float dodgeSkill, float roll01) =>
            hunterDangerous && clearLine && hunterDistance < RiseRollRange && roll01 < RiseRollChance(dodgeSkill);

        /// <summary>Cornered, a guest with the nerve for it (RiseRollChance, once per cornering) rolls across his line once
        /// he is this close: just outside where his swing starts.</summary>
        public const float CornerRollRange = 3f;

        /// <summary>
        /// A spot is worth getting into when he is unlikely to hear it and is not watching, or as a gamble once he has lost
        /// sight of us and is a few strides behind.
        /// </summary>
        public static bool SafeToHide(float hunterDistance, bool hunterKnown, bool hunterSeesIt, bool carryingReceipt, float lostSightFor = 0f) =>
            !hunterSeesIt && (!carryingReceipt || !hunterKnown || hunterDistance >= ReceiptRules.MuffledRingRange + 2f) &&
            (!hunterKnown || hunterDistance >= SilentHideDistance || (lostSightFor >= GambleAfterLosingSight && hunterDistance >= GambleHideDistance));

        /// <summary>
        /// Leave a spot once things are quiet (or before its 30 s ping gives it away), unless he is right outside:
        /// stepping out next to him is worse than the ping.
        /// </summary>
        public static bool ShouldLeaveHiding(float hiddenFor, float quietFor, float calmWanted, float hunterDistance, bool hunterKnown)
        {
            bool nearby = hunterKnown && hunterDistance < 8f;
            if (hiddenFor >= MaxHideSeconds) return !nearby;
            return quietFor >= calmWanted && (!hunterKnown || hunterDistance >= SilentHideDistance);
        }

        /// <summary>
        /// Path danger only counts on his level: a stretch this far above or below him (the subway under the street he's
        /// standing in) is out of his sight and reach. Kept above a storey so upstairs and basements still count.
        /// </summary>
        public const float DangerHeight = 4.5f;
        public static bool OnHisLevel(float y, float hunterY) => Mathf.Abs(y - hunterY) < DangerHeight;

        /// <summary>How a route to the objective scores: shorter is better, and passing near him costs (less so in a raid).</summary>
        /// <summary>
        /// Walking past this many metres costs an objective nothing more: without the cap a receipt across the map scored
        /// below an aimless wander, and a lone guest at the far end (the club under the mansion) never went for one again.
        /// </summary>
        public const float FarObjective = 100f;

        public static float RouteScore(float baseScore, float length, float danger, bool raid) =>
            baseScore - Mathf.Min(length, FarObjective) * .2f - danger * (raid ? 1.5f : 4f);

        /// <summary>Detours are only looked for when the straight way passes this close to him (danger in metres).</summary>
        public const float DetourWorthLooking = 3f;
        /// <summary>A detour has to beat the straight way by this much, and keeps a small edge once chosen (no dithering).</summary>
        public const float DetourPenalty = 2f, DetourStick = 3f;

        /// <summary>
        /// The score of going to the goal via a waypoint: both legs' length, the worse leg's danger, the detour penalty, and
        /// the stick bonus when it is the detour we are already on.
        /// </summary>
        public static float DetourScore(float baseScore, float toWaypoint, float onward, float dangerTo, float dangerOnward, bool raid, bool current) =>
            RouteScore(baseScore, toWaypoint + onward, Mathf.Max(dangerTo, dangerOnward), raid) - DetourPenalty + (current ? DetourStick : 0f);

        public static float Flat(Vector3 a, Vector3 b) { a.y = b.y = 0; return Vector3.Distance(a, b); }

        /// <summary>A height gap this big is another storey: someone straight overhead is a staircase away, not at our elbow.</summary>
        public const float StoreyGap = 2.2f;
        /// <summary>
        /// How far apart two people are for the purposes of keeping company: the flat distance on one level, and a walk's
        /// worth more for every metre of height between storeys. The traitor bot measured flat, so with its mark on the
        /// floor above it stood directly underneath for the rest of a match, sure it was at their side.
        /// </summary>
        public static float Apart(Vector3 a, Vector3 b)
        {
            float rise = Mathf.Abs(a.y - b.y);
            return Flat(a, b) + (rise > StoreyGap ? rise * 3f : 0f);
        }
    }
}
