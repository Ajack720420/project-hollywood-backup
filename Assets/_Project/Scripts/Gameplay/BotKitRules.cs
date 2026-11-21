using System.Collections.Generic;
using ProjectHollywood.Audio;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// The judgement calls behind how the bots use their kit, kept free of scene state so they can be tested: when AI Diddy
    /// lobs a baby-oil bottle (and where, leading a runner), rams with the oil rush, fans the wide spray or queues the switch
    /// burst; and how a guest bot reads the heartbeat a player feels, working out where he must be standing from how close
    /// he felt at the places it has just been.
    /// </summary>
    public static class BotKitRules
    {
        // ---------------------------------------------------------------- Diddy's baby-oil bottle
        // A splash slows a guest to a crawl for a long while (GameConfig.babyOilSlowDuration), so it is his answer to a guest
        // who is getting away: lobbed beyond his swing at someone the gap isn't closing on, when the oil gun can't do the job
        // (out of its reach, not ready, or no straight line). Bottles are few, so never two in a row. A guest stood at a
        // payphone or lining up a photo is worth one from further out: they can't see it coming.
        public const float BottleMinRange = 6.5f, BottleMaxRange = 22f, BottleRest = 6f, BottleSeenFor = 1f, BottlePinnedRange = 9f;
        /// <summary>The gap has to be closing at least this fast (m/s) for him to keep the bottle in his pocket.</summary>
        public const float BottleClosing = .75f;

        public static bool ShouldThrowBottle(float distance, float closingSpeed, bool gunCanDoIt, bool alreadySlowed, bool pinnedToSpot,
            float sinceLastThrow, float seenFor)
        {
            if (alreadySlowed || sinceLastThrow < BottleRest || seenFor < BottleSeenFor) return false;
            if (distance < BottleMinRange || distance > BottleMaxRange) return false;
            if (pinnedToSpot) return distance >= BottlePinnedRange;
            return !gunCanDoIt && closingSpeed < BottleClosing;
        }

        /// <summary>
        /// Where to lob the bottle so it comes down on a guest running at <paramref name="velocity"/>: where they'll be once the
        /// throw's wind-up and the bottle's flight are over (refined a few times, since a further spot is a longer flight).
        /// </summary>
        public static Vector3 BottleLead(Vector3 launch, Vector3 guest, Vector3 velocity, float throwSpeed, float windup)
        {
            velocity.y = 0f;
            Vector3 aim = guest;
            for (int i = 0; i < 3; i++) aim = guest + velocity * (windup + BottleFlightTime(launch, aim, throwSpeed));
            return aim;
        }

        /// <summary>Seconds a bottle lobbed on the low arc at <paramref name="throwSpeed"/> takes to come down on the target.</summary>
        public static float BottleFlightTime(Vector3 launch, Vector3 target, float throwSpeed)
        {
            CombatAimRules.BottleLaunch(launch, target, throwSpeed, CombatAimRules.BottleGravity, out var velocity);
            float across = new Vector2(velocity.x, velocity.z).magnitude;
            return across > .1f ? Flat(launch, target) / across : 0f;
        }

        // ---------------------------------------------------------------- the oil gun's stream
        // His everyday move, and he has the turning speed to use it: he squares up on a guest anywhere within a right angle of
        // his facing. It stops him dead for the shot, so a miss hands the guest ground. The difficulty sets how soon he tries
        // again (BotTuning.hunterOilRest): every shot the gun allows would pull every guest in every chase.
        public const float StreamTurn = 0f;

        public static bool StreamReady(float sinceLastShot, float rest) => sinceLastShot >= rest;

        // 2026-11-17 (user, after watching him chase guests about with the axe: pull them in with the baby-oil gun, up close
        // too, and set slip traps for them in close quarters): the stream now reaches down to just past the axe lunge (it
        // started at 4 m), and a guest beyond the lunge who is running off gets pulled in rather than swung at (a swing from
        // 2.5-2.9 m at a runner was a whiff).
        /// <summary>The nearest he streams from: just past where the axe lunge reaches.</summary>
        public const float StreamMin = CombatAimRules.AxeLungeReach + .15f;
        /// <summary>A guest moving away from him faster than this (m/s), beyond the lunge, is pulled in rather than swung at.</summary>
        public const float PullAwaySpeed = .5f;

        public static bool PullBeforeSwing(float distance, float awaySpeed) => distance > StreamMin && awaySpeed > PullAwaySpeed;

        // ---------------------------------------------------------------- slip traps in close quarters
        // A guest dodging about near him (round a table or a car, in and out of a doorway) gets a slip trap poured where they
        // are about to run, inside his pouring reach and in front of him: a bot guest he's chasing runs straight through one
        // (they only tiptoe through a trap they've spotted while he's over 9 m away). A guest running straight off gets none,
        // since it would lie behind them, unless they keep circling him (Looping), when it goes down 1.5 m ahead on his own
        // line: the loop's.
        public const float ChaseTrapRange = 9f, ChaseTrapLead = .6f, ChaseTrapRest = 4f, ChaseTrapNear = 1.2f;
        /// <summary>Circling him: kept within LoopRange of him for LoopSeconds while their bearing from him swept LoopSweep
        /// degrees round (a straight chase hardly moves the bearing; a loop round a table or a car sweeps it).</summary>
        public const float LoopRange = 6f, LoopSeconds = 2.5f, LoopSweep = 120f;

        public static bool Looping(float closeFor, float sweptDegrees) => closeFor >= LoopSeconds && sweptDegrees >= LoopSweep;

        /// <summary>
        /// Where to pour a trap for a guest at <paramref name="guest"/> moving at <paramref name="guestVelocity"/>: where they will
        /// be ChaseTrapLead seconds on, when that is in his pouring reach in front of him; for a guest circling him, 1.5 m ahead
        /// on his own line. False when neither applies (a guest running straight off, or too far away).
        /// </summary>
        public static bool ChaseTrapSpot(Vector3 diddy, Vector3 forward, Vector3 guest, Vector3 guestVelocity, bool looping, out Vector3 spot)
        {
            spot = guest;
            if (Flat(diddy, guest) > ChaseTrapRange) return false;
            forward.y = 0f;
            if (forward.sqrMagnitude < 1e-4f) return false;
            forward.Normalize();
            guestVelocity.y = 0f;
            Vector3 ahead = guest + guestVelocity * ChaseTrapLead;
            if (InPouringReach(diddy, forward, ahead)) { spot = ahead; return true; }
            if (!looping) return false;
            spot = diddy + forward * 1.5f;
            return true;
        }

        /// <summary>In front of him (within about 78 degrees of his facing), past his own feet and no further than a pour reaches.</summary>
        public static bool InPouringReach(Vector3 diddy, Vector3 forward, Vector3 at)
        {
            Vector3 d = at - diddy; d.y = 0f;
            float m = d.magnitude;
            return m >= ChaseTrapNear && m <= OilTrapRules.PlaceReach && Vector3.Dot(d / m, forward) > .2f;
        }

        // ---------------------------------------------------------------- the oil rush ram
        // The rush (OilArsenalRules) charges him straight ahead at RushSpeed for RushDuration and floors the first guest it
        // runs into. Worth it on a guest straight ahead, beyond an easy swing but inside what the charge covers given how fast
        // they're pulling away, and not cutting across so fast that they're out of its path by the time it gets there.
        public const float RushFacing = .97f, RushMargin = .4f;

        /// <summary>How far ahead a guest moving away from him at <paramref name="awaySpeed"/> can be and still be rammed.</summary>
        public static float RushReach(float awaySpeed) =>
            OilArsenalRules.RamReach + Mathf.Max(0f, OilArsenalRules.RushSpeed - Mathf.Max(0f, awaySpeed)) * OilArsenalRules.RushDuration - RushMargin;

        public static bool ShouldRush(float distance, float facingDot, float awaySpeed, float crossSpeed, float swingFrom, bool clearPath, bool canBeFloored) =>
            canBeFloored && clearPath && facingDot >= RushFacing && distance > swingFrom && distance <= RushReach(awaySpeed) &&
            Mathf.Abs(crossSpeed) * OilArsenalRules.RushDuration < OilArsenalRules.RamReach + .3f;

        // ---------------------------------------------------------------- the wide spray and the switch burst
        // The spray costs three times a single stream, so he fans it only when a single stream would likely miss: far out, or
        // at a guest cutting across his aim.
        public const float SprayFar = 8f, SprayCrossing = 2.5f;

        public static bool PreferSpray(bool unlocked, float cooldown, int pressure, float distance, float crossSpeed) =>
            unlocked && cooldown <= 0f && pressure >= 3 && (distance >= SprayFar || Mathf.Abs(crossSpeed) >= SprayCrossing);

        /// <summary>
        /// Queue the switch burst (YNArsenalRules) instead: close enough that its field drags them, beyond his swing, with the
        /// charge for a few shots and the oil to pay for them.
        /// </summary>
        public static bool ShouldSwitch(bool unlocked, float charge, float recovery, int pressure, float distance, float swingFrom) =>
            unlocked && recovery <= 0f && charge >= YNArsenalRules.SwitchMinCharge + YNArsenalRules.SwitchQueueCost && pressure >= 2 &&
            distance > swingFrom + 1f && distance <= YNArsenalRules.SwitchRadius + 2f;

        /// <summary>How long he holds the switch to queue its shots before letting the burst go regardless.</summary>
        public const float SwitchHold = 1.1f;
        /// <summary>
        /// The bot's own pause between bursts, beyond the switch's recovery: a burst that pulls a guest in nearly always ends
        /// in a hit (10 of 15 in a bot benchmark), and one every recovery won him every match.
        /// </summary>
        public const float SwitchRest = 30f;

        // ---------------------------------------------------------------- a guest up on something
        // A guest AI Diddy can see but no path leads to: up on a car bonnet or a table, out on a ledge. He goes to the ground
        // beside them and swings when the blade reaches from there; when it doesn't, he backs off to where the oil gun has a
        // line and pulls them down; and when nothing works he leaves them up there for a while (they have to come down to
        // do anything). He used to drop them after 1.2 s and stroll off with them in plain view.

        /// <summary>
        /// How far above or below him a guest can be and still be swung at: just inside what the blade itself reaches
        /// (MeleeAssistRules.MaxHeightGap). The bot used to refuse anything over .8 m, so a guest stood on a table a player's
        /// Diddy could hit was safe from the AI.
        /// </summary>
        public const float SwingHeightGap = MeleeAssistRules.MaxHeightGap - .15f;
        /// <summary>Stood on the ground this close (flat) to a perched guest, his swing takes them: his own reach, less the
        /// little way short of the spot he may stop.</summary>
        public const float PerchAxeReach = CombatAimRules.BotSwingDistance - .8f;

        public static bool AxeReachesPerch(Vector3 ground, Vector3 guest) =>
            Flat(ground, guest) < PerchAxeReach && Mathf.Abs(guest.y - ground.y) < SwingHeightGap;

        /// <summary>How close he stands to hose a guest off a perch, and the furthest out that is still well inside the gun's range.</summary>
        public const float StandOffNear = 6.5f, StandOffFar = OilArsenalRules.Range - 3f;
        /// <summary>The steepest the muzzle is asked to point up, a little inside what it can (CombatAimRules.MinPitch).</summary>
        public const float StandOffTilt = -CombatAimRules.MinPitch - 3f;

        /// <summary>
        /// How far out (flat) to stand to put a stream on a guest whose chest is <paramref name="rise"/> metres above the
        /// muzzle: the gun only tilts so far, so the higher the perch the further back. False when they are too high for it
        /// from anywhere in range.
        /// </summary>
        public static bool StandOffRadius(float rise, out float radius)
        {
            radius = Mathf.Max(StandOffNear, Mathf.Max(0f, rise) / Mathf.Tan(StandOffTilt * Mathf.Deg2Rad));
            return radius <= StandOffFar;
        }

        /// <summary>How long he works at a perched guest before leaving them: longest with the oil gun to pull them down,
        /// a few swings' worth with only the axe in reach, a look and no more with neither.</summary>
        public static float PerchPatience(bool gun, bool axeReaches) => gun ? 7f : axeReaches ? 4.5f : 2.5f;

        /// <summary>A guest left up there isn't worth another go for this long, unless they move this far.</summary>
        public const float OutOfReachSeconds = 20f, OutOfReachMoved = 2f;

        public static bool StillOutOfReach(Vector3 leftAt, Vector3 now, float sinceLeft) =>
            sinceLeft < OutOfReachSeconds && Flat(leftAt, now) < OutOfReachMoved && Mathf.Abs(now.y - leftAt.y) < 1f;

        // ---------------------------------------------------------------- the heartbeat, for guest bots
        // A player feels Diddy within StealthAudioRules.FeltRadius through walls, and hears the beat further out with a clear
        // line, but never which way he is. A bot gets the same: a rough distance (in steps, as the beat's pace tells it, with
        // its own error) at each place it passes, and from a few of those it works out where he must be.
        public const float BeatStep = 2.5f;
        /// <summary>Readings older than this are dropped: he has moved on since.</summary>
        public const float BeatMemory = 3f;
        public const int BeatReadings = 8;
        /// <summary>A guest has to have moved this far between readings for them to say anything about direction.</summary>
        public const float LocateBaseline = 3f;
        /// <summary>The worst average miss (metres) a fix may have; beyond it he has moved too much to pin down.</summary>
        public const float LocateFit = 2.6f;

        /// <summary>
        /// The distance a guest can tell from the beat: nothing when it can't be felt or heard, otherwise rounded to a step,
        /// off by up to half a step either way. <paramref name="awareness"/> scales the radii (1 on Normal).
        /// </summary>
        public static bool BeatDistance(float distance, bool clearLine, float awareness, float noise01, out float sensed)
        {
            sensed = 0f;
            bool felt = distance <= StealthAudioRules.FeltRadius * awareness;
            bool heard = clearLine && distance < StealthAudioRules.HeartbeatRadius * awareness;
            if (!felt && !heard) return false;
            sensed = Mathf.Max(1f, Mathf.Round(distance / BeatStep) * BeatStep + (Mathf.Clamp01(noise01) - .5f) * BeatStep);
            return true;
        }

        /// <summary>
        /// Where Diddy must be, from the distances felt at the places the guest has just been (oldest first): the point on the
        /// newest circle that best fits the others, leaving out spots the guest would plainly see him at. When the readings fit
        /// two places equally (the guest walked in a straight line past him), it is between them, which still says which way
        /// not to go. False until the guest has moved far enough for the readings to disagree, or when nothing fits.
        /// </summary>
        public static bool LocateByBeat(IReadOnlyList<Vector3> at, IReadOnlyList<float> sensed, System.Func<Vector3, bool> inPlainView, out Vector3 guess)
        {
            guess = default;
            int n = Mathf.Min(at.Count, sensed.Count);
            if (n < 3) return false;
            Vector3 last = at[n - 1];
            float baseline = 0f;
            for (int i = 0; i < n - 1; i++) baseline = Mathf.Max(baseline, Flat(at[i], last));
            if (baseline < LocateBaseline) return false;
            const int Ring = 36;
            var errors = new float[Ring];
            int best = -1;
            for (int k = 0; k < Ring; k++)
            {
                Vector3 c = RingPoint(last, sensed[n - 1], k, Ring);
                if (inPlainView != null && inPlainView(c)) { errors[k] = float.PositiveInfinity; continue; }
                float error = 0f;
                for (int i = 0; i < n; i++) { float e = Flat(c, at[i]) - sensed[i]; error += e * e; }
                errors[k] = error / n;
                if (best < 0 || errors[k] < errors[best]) best = k;
            }
            if (best < 0 || errors[best] > LocateFit * LocateFit) return false;
            guess = RingPoint(last, sensed[n - 1], best, Ring);
            // A second, separate place (a quarter of the way round or more) that fits about as well: the mirror image.
            int other = -1;
            for (int k = 0; k < Ring; k++)
            {
                int apart = Mathf.Abs(k - best); apart = Mathf.Min(apart, Ring - apart);
                if (apart < Ring / 4 || float.IsInfinity(errors[k])) continue;
                if (other < 0 || errors[k] < errors[other]) other = k;
            }
            if (other >= 0 && errors[other] <= errors[best] * 1.5f + .5f)
                guess = Vector3.Lerp(guess, RingPoint(last, sensed[n - 1], other, Ring), .5f);
            return true;
        }

        private static Vector3 RingPoint(Vector3 centre, float radius, int k, int ring)
        {
            float a = k * Mathf.PI * 2f / ring;
            return centre + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radius;
        }

        public const float UploadHoldOff = 12f;

        /// <summary>
        /// Start an upload or a photo with the beat this close? Not while he's felt within UploadHoldOff metres, and not while
        /// the beat is quickening (he's nearer than a moment ago by more than a step).
        /// </summary>
        public static bool BeatAllowsUpload(bool felt, float sensedNow, float sensedBefore) =>
            !felt || (sensedNow >= UploadHoldOff && sensedNow > sensedBefore - BeatStep * 1.5f);

        // ---------------------------------------------------------------- guests saving a teammate
        // Diddy right on top of a teammate, and not coming for us: a found ray, a gadget or a bat in his back can still save
        // them. A guest with a receipt to leak leaves it to the others.
        public const float SaveMateGap = 4.5f, SaveReach = 14f, SaveBatReach = 12f;

        public static bool ShouldSaveMate(float hunterToMate, float hunterToUs, bool hunterFacingUs, bool carryingReceipt) =>
            !carryingReceipt && !hunterFacingUs && hunterToMate <= SaveMateGap && hunterToUs <= SaveReach && hunterToMate < hunterToUs;

        public static float Flat(Vector3 a, Vector3 b) { a.y = b.y = 0f; return Vector3.Distance(a, b); }
    }
}
