using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// The lock-on: holds the camera on whoever is in front of you, so a thumb swinging the axe doesn't have to aim and move at
    /// once. LOCK on touch and holding the left trigger on a pad are the deliberate kind. Diddy on a controller also gets the
    /// automatic kind: a guest close in front of him, in plain sight, takes the lock without the trigger. Every kind picks only what
    /// the player can really see (in range, in front, in the clear from his eyes and from the camera) and lets go when that stops
    /// being true, so it never tracks through walls.
    /// </summary>
    public static class LockOnRules
    {
        public const float Range = 16f, HalfAngle = 60f, Seconds = 6f, Cooldown = 2.5f, TurnDegreesPerSecond = 540f;
        /// <summary>A pad's lock stays until it's let go or the guest gets away: the right stick is free to look again any time.</summary>
        public const float PadSeconds = 30f;
        /// <summary>A flick of the right stick past this moves the lock to the next guest that way; it has to come back under Rearm first.</summary>
        public const float Flick = .75f, FlickRearm = .35f;
        /// <summary>The furthest round from where the camera looks that a flick will go.</summary>
        public const float FlickReach = 120f;

        // ---------------------------------------------------------------- what counts as seeing someone, for every kind of lock
        /// <summary>Where the sight lines run, in metres above the feet: from Diddy's eyes to the target's upper torso (lower when they crouch).</summary>
        public const float EyeHeight = 1.4f, TorsoHeight = 1.2f, CrouchedTorsoHeight = .8f;
        /// <summary>Middle of the torso out to a shoulder. Taking a lock wants a shoulder clear as well as the middle, so a sliver at the edge of cover or a crack in a door isn't enough.</summary>
        public const float ShoulderReach = .18f;
        /// <summary>How often a held lock rechecks its sight lines, and how long they must stay blocked to drop it (a blip past a lamp post doesn't).</summary>
        public const float SightCheckSeconds = .1f, BlockedSeconds = .1f;

        // ---------------------------------------------------------------- the automatic lock: all of its tuning
        /// <summary>A guest within AutoRange can take the lock; once locked they keep it out to AutoHoldRange, so a step back doesn't flicker it.</summary>
        public const float AutoRange = 9f, AutoHoldRange = 11f;
        /// <summary>How near the middle of the view the upper torso has to be to take the lock, as fractions of the screen either side of centre.</summary>
        public const float AutoViewWidth = .25f, AutoViewHeight = .32f;
        /// <summary>Seconds of unbroken clear view before it locks.</summary>
        public const float AutoAcquireSeconds = .15f;
        /// <summary>How often it looks for a guest (only one passing the distance and view checks costs a raycast). Scans this far overdue mean something stopped them, a menu say: a break in the view.</summary>
        public const float AutoScanSeconds = .05f, AutoScanGapSeconds = .3f;
        /// <summary>After a lock drops on its own (cover, hiding, range), how long before another can come on.</summary>
        public const float AutoRelockSeconds = .35f;
        /// <summary>The right stick past this (or the player's deadzone if that's bigger) is looking, which gives the camera back; it has to rest this long before a lock can come on.</summary>
        public const float AutoStickFloor = .2f, AutoStickCalmSeconds = .15f;
        /// <summary>Let go of a guest and they can't lock again until they've been out of view this long. Out of view: past this score (1 is the edge of the zone a lock starts in), out of hold range, behind cover or untargetable.</summary>
        public const float AutoRefusalSeconds = .35f, AutoRefusedViewScore = 1.3f;

        /// <summary>
        /// How far a flick has to turn to reach a target, from the current one's bearing toward <paramref name="bearing"/>
        /// (bearings are degrees off the camera, right positive); infinity if it's the other way or too far round.
        /// </summary>
        public static float FlickGap(float fromBearing, float bearing, bool right)
        {
            if (Mathf.Abs(bearing) > FlickReach) return float.PositiveInfinity;
            float turn = right ? bearing - fromBearing : fromBearing - bearing;
            return turn > 0f ? turn : float.PositiveInfinity;
        }

        /// <summary>Yaw in degrees (0 = +Z) from one point to another.</summary>
        public static float YawTo(Vector3 from, Vector3 to) => Mathf.Atan2(to.x - from.x, to.z - from.z) * Mathf.Rad2Deg;

        /// <summary>Does a target at this spot count as in front: within range and within the cone around where the player faces?</summary>
        public static bool InView(Vector3 from, float facingYaw, Vector3 target, out float angle)
        {
            Vector3 flat = new Vector3(target.x - from.x, 0f, target.z - from.z);
            angle = 180f;
            if (flat.sqrMagnitude < .01f || flat.sqrMagnitude > Range * Range) return false;
            angle = Mathf.Abs(Mathf.DeltaAngle(facingYaw, YawTo(from, target)));
            return angle <= HalfAngle;
        }

        /// <summary>Still worth holding: a little past the pick range, so stepping back doesn't drop it at the edge.</summary>
        public static bool Holds(Vector3 from, Vector3 target) =>
            (new Vector3(target.x - from.x, 0f, target.z - from.z)).sqrMagnitude <= (Range + 4f) * (Range + 4f);

        /// <summary>The yaw to turn to this frame, moving toward the target no faster than the turn rate.</summary>
        public static float Steer(float currentYaw, float targetYaw, float deltaTime)
        {
            float gap = Mathf.DeltaAngle(currentYaw, targetYaw), step = TurnDegreesPerSecond * deltaTime;
            return currentYaw + Mathf.Clamp(gap, -step, step);
        }

        /// <summary>How high the sight lines end on a target.</summary>
        public static float TorsoAbove(bool crouching) => crouching ? CrouchedTorsoHeight : TorsoHeight;

        /// <summary>From the middle of the torso out to a shoulder, square on to someone looking from <paramref name="from"/>.</summary>
        public static Vector3 ShoulderFrom(Vector3 from, Vector3 torso)
        {
            float x = torso.x - from.x, z = torso.z - from.z, flat = Mathf.Sqrt(x * x + z * z);
            return flat < .01f ? new Vector3(ShoulderReach, 0f, 0f) : new Vector3(z, 0f, -x) * (ShoulderReach / flat);
        }

        /// <summary>
        /// Close enough to take the automatic lock: true distance, so a balcony overhead doesn't count as close.
        /// <paramref name="sight"/> under 1 shortens it for a guest who's hard to make out (a party blackout: MatchStateNetwork.SightFactor).
        /// </summary>
        public static bool InAutoRange(Vector3 from, Vector3 target, float sight = 1f) => (target - from).sqrMagnitude <= AutoRange * AutoRange * sight * sight;

        /// <summary>Close enough to keep the automatic lock.</summary>
        public static bool AutoHolds(Vector3 from, Vector3 target, float sight = 1f) => (target - from).sqrMagnitude <= AutoHoldRange * AutoHoldRange * sight * sight;

        /// <summary>
        /// How far a viewport point (Camera.WorldToViewportPoint) is from the middle of the view: 0 dead centre, 1 the edge of the
        /// zone a lock can start in, infinity behind the camera. Lower wins when several guests qualify.
        /// </summary>
        public static float AutoViewScore(Vector3 viewport)
        {
            if (viewport.z <= 0f) return float.PositiveInfinity;
            float x = (viewport.x - .5f) / AutoViewWidth, y = (viewport.y - .5f) / AutoViewHeight;
            return Mathf.Sqrt(x * x + y * y);
        }

        public static bool OnScreen(Vector3 viewport) => viewport.z > 0f && viewport.x >= 0f && viewport.x <= 1f && viewport.y >= 0f && viewport.y <= 1f;

        /// <summary>Is the right stick (raw, before its deadzone) being moved rather than resting or drifting?</summary>
        public static bool LookStickMoved(Vector2 stick, float deadzone)
        {
            float needed = Mathf.Max(deadzone, AutoStickFloor);
            return stick.sqrMagnitude > needed * needed;
        }

        /// <summary>Has the view been clear long enough to lock?</summary>
        public static bool AutoAcquired(float clearSince, float now) => now - clearSince >= AutoAcquireSeconds;

        /// <summary>Has a guest the player let go of been out of view long enough to lock again?</summary>
        public static bool AutoRefusalOver(float lastInView, float now) => now - lastInView >= AutoRefusalSeconds;
    }
}
