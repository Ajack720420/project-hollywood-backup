using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    public enum AirPose { None, Jump, Fall }

    // Which airborne clip MotionDriver shows. Air time is counted while the ground probe (0.4 m below the feet) finds
    // no floor. With the game's jump (1.25 m, -22 gravity) that reads about 0.6 s for a flat jump, 0.8 s for a jump
    // down off a 1.5 m ledge, 0.38 s for stepping off 2 m and 0.57 s for stepping off 4 m.
    public static class AirMotionRules
    {
        // The take-off clip opens with a crouch. Nothing winds up on the ground, so skip it rather than crouch mid-air.
        public const float JumpClipStart = .14f;
        // A jump shows its take-off almost at once (a frame or two to ride out probe noise).
        public const float JumpShowsAfter = .03f;
        // Stepping off something keeps the walk or run going; only a drop of about a storey switches to the falling loop.
        public const float DropFallsAfter = .42f;
        // After a jump the take-off's last frame is held on the way down; the falling loop is for a jump off a roof.
        public const float JumpFallsAfter = 1.0f;
        // The deep landing crouch needs a real drop: metres from the highest point in the air to where the probe
        // finds the floor again (about 0.4 m short of the feet touching), so roughly a 3.6 m fall.
        public const float HardLandingDrop = 3.2f;

        public static AirPose Pose(float airTime, bool jumped)
        {
            if (jumped)
            {
                if (airTime >= JumpFallsAfter) return AirPose.Fall;
                return airTime > JumpShowsAfter ? AirPose.Jump : AirPose.None;
            }
            return airTime >= DropFallsAfter ? AirPose.Fall : AirPose.None;
        }

        // Clip time for the take-off: from the push-off onwards, then held on its last frame.
        public static float JumpClipTime(float airTime, float clipDuration) =>
            Mathf.Min(clipDuration, Mathf.Min(JumpClipStart, clipDuration) + Mathf.Max(0f, airTime));

        public static bool HardLanding(float dropMetres) => dropMetres >= HardLandingDrop;

        // ---------------------------------------------------------------- phase 5 (locomotion plan): jumps by vertical speed, landings

        /// <summary>The game's take-off speed (m/s) for a jump of this height under this gravity: sqrt(2 g h), 7.4 m/s as shipped.</summary>
        public static float LaunchSpeed(float jumpHeight, float gravity) => Mathf.Sqrt(2f * Mathf.Abs(gravity) * Mathf.Max(.01f, jumpHeight));

        /// <summary>
        /// How far through a jump's flight the body is, from its vertical speed alone (so every peer agrees, whatever its frame
        /// rate): 0 leaving the ground, 0.5 at the top, 1 back at the height it left from, past 1 falling below it.
        /// </summary>
        public static float FlightPhase(float verticalSpeed, float launchSpeed) =>
            launchSpeed > .01f ? (launchSpeed - verticalSpeed) / (2f * launchSpeed) : 1f;

        /// <summary>
        /// The same phase from the time in the air, which every peer reads smoothly whatever its frame and physics rates (the
        /// vertical speed is only known per physics step). A thrown body's phase is linear in time: the probe loses the floor
        /// 0.4 m up, so the air time is short by the time taken to rise that far.
        /// </summary>
        public static float TimedFlightPhase(float airTime, float launchSpeed, float gravity, float probe = .4f)
        {
            float g = Mathf.Abs(gravity);
            if (launchSpeed <= .01f || g <= .01f) return 1f;
            float rise = launchSpeed * launchSpeed - 2f * g * probe;
            float lead = rise > 0f ? (launchSpeed - Mathf.Sqrt(rise)) / g : launchSpeed / g;
            return (airTime + lead) / (2f * launchSpeed / g);
        }

        /// <summary>Faster than this share of the take-off speed on the way down, a jump has gone off an edge: the falling loop.</summary>
        public const float FallBeyondLaunch = 1.3f;

        /// <summary>The air pose with the vertical speed known: a jump that keeps falling past its own landing speed falls.</summary>
        public static AirPose Pose(float airTime, bool jumped, float verticalSpeed, float launchSpeed)
        {
            var pose = Pose(airTime, jumped);
            return pose == AirPose.Jump && verticalSpeed < -launchSpeed * FallBeyondLaunch ? AirPose.Fall : pose;
        }

        /// <summary>A jump taken at this speed or faster (m/s) is the running jump; slower, the standing one.</summary>
        public const float RunningJumpFrom = 2.5f;
        public static bool RunningJump(float planarSpeed) => planarSpeed >= RunningJumpFrom;

        /// <summary>
        /// Where each jump clip's own flight starts and ends (seconds into the baked clip: the source times measured from the
        /// toes, less the manifest's trim). jump_stand is the standing jump trimmed from 0.45 s (take-off 0.62, touch-down 1.42);
        /// jump_run is the running leap from 0 (take-off 0.04, touch-down 0.83).
        /// </summary>
        public const float StandTakeOff = .17f, StandTouchDown = .97f, RunTakeOff = .04f, RunTouchDown = .83f;

        public static bool FlightWindow(string key, out float takeOff, out float touchDown)
        {
            switch (key)
            {
                case "jump_stand": takeOff = StandTakeOff; touchDown = StandTouchDown; return true;
                case "jump_run": takeOff = RunTakeOff; touchDown = RunTouchDown; return true;
                default: takeOff = touchDown = 0f; return false;
            }
        }

        /// <summary>
        /// The clip time for a flight phase: the clip's own flight played at the body's, held a frame short of touch-down while it
        /// falls further than it rose, and never backwards (a lagging speed reading must not rewind the jump).
        /// </summary>
        public static float FlightClipTime(float phase, float takeOff, float touchDown, float shownBefore)
        {
            float end = Mathf.Max(takeOff, touchDown - 1f / 30f);
            return Mathf.Max(shownBefore, Mathf.Lerp(takeOff, end, Mathf.Clamp01(phase)));
        }

        public enum LandKind { None, Dip, Stand, Hard, Roll }

        /// <summary>A landing after at least this drop (metres, top of the flight to where the probe found the floor; a flat jump reads 0.85) reacts with a clip when standing.</summary>
        public const float LandReactDrop = .7f;
        /// <summary>Slower than this (m/s) a landing plays its clip; faster, the gait runs on through a dip.</summary>
        public const float StandLandBelow = 1.5f;
        /// <summary>Less than this drop is a stair or a kerb: no landing at all.</summary>
        public const float LandFrom = .25f;

        /// <summary>
        /// What a landing shows: a hard landing crouch standing, a roll at speed, a standing landing clip, or just a dip of
        /// the hips while the gait carries on.
        /// </summary>
        public static LandKind Landing(float dropMetres, float planarSpeed)
        {
            if (dropMetres < LandFrom) return LandKind.None;
            if (HardLanding(dropMetres)) return planarSpeed < 3.2f ? LandKind.Hard : LandKind.Roll;
            if (dropMetres >= LandReactDrop && planarSpeed < StandLandBelow) return LandKind.Stand;
            return LandKind.Dip;
        }

        /// <summary>The probe finds the floor before the feet touch: seconds left to fall that gap at this speed (never long).</summary>
        public static float SecondsToTouch(float gapMetres, float fallSpeed) =>
            Mathf.Clamp(Mathf.Max(0f, gapMetres) / Mathf.Max(2f, fallSpeed), 0f, .15f);

        /// <summary>How deep the hips dip (metres) for a landing at this downward speed: nothing from a hop, 16 cm at most.</summary>
        public const float DipFromSpeed = 2.5f, DipPerSpeed = .02f, DipMost = .16f, DipPeakSeconds = .07f;
        public static float DipDepth(float impactSpeed) => Mathf.Clamp((impactSpeed - DipFromSpeed) * DipPerSpeed, 0f, DipMost);

        /// <summary>
        /// The dip at a time after touch-down: down to its depth in 0.07 s and back with a long tail (t e^(1-t)), so the
        /// knees take the weight and the body springs up again; nothing before touch-down or after about 0.4 s.
        /// </summary>
        public static float Dip(float depth, float sinceTouch)
        {
            if (depth <= 0f || sinceTouch <= 0f) return 0f;
            float x = sinceTouch / DipPeakSeconds;
            return x > 8f ? 0f : depth * x * Mathf.Exp(1f - x);
        }
    }
}
