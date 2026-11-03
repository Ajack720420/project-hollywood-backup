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
    }
}
