namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// The third-person camera's rig: close over the shoulder at head height, the way GTA V and God of War (2018) frame
    /// their heroes, instead of the old high chase camera 3.8 m back. The character sits in the left third of the screen
    /// with the crosshair past their right shoulder. Plain numbers, so the rig is checked without Unity.
    /// </summary>
    public static class CameraRigRules
    {
        /// <summary>Pivot heights above the feet (eye level), standing and crouched.</summary>
        public const float StandingPivot = 1.62f, CrouchingPivot = 1.12f;
        /// <summary>How far to the side of the head the lens sits (the shoulder line).</summary>
        public const float ShoulderOffset = .58f;
        /// <summary>Boom behind the shoulder at rest; extra while sprinting (the street ahead opens up, speed reads) and when
        /// looking well down (to see the ground round you).</summary>
        public const float Boom = 2.1f, SprintBoom = .45f, LookDownBoom = .5f;
        /// <summary>Right-shoulder room (m along the shoulder line) under which the camera goes over the left shoulder, and
        /// the room it needs again to come back: apart, so it never flickers against a wall edge.</summary>
        public const float SwapRoom = .32f, SwapBackRoom = .5f;
        /// <summary>Seconds the lens takes to slide across to the other shoulder.</summary>
        public const float SwapSeconds = .28f;

        public static float PivotHeight(bool crouching) => crouching ? CrouchingPivot : StandingPivot;

        // ---------------------------------------------------------------- the Camera distance setting (Gameplay settings)
        /// <summary>Close is the over-the-shoulder rig above (the default). Standard and Far step back and up for players who
        /// want to see more round them: higher, nearer the middle of the screen and further back.</summary>
        public static readonly string[] DistanceNames = { "Close", "Standard", "Far" };
        private static readonly float[] DistanceBoom = { Boom, 2.85f, 3.7f }, DistanceShoulder = { ShoulderOffset, .48f, .38f },
            DistanceLift = { 0f, .08f, .2f };

        public static int ClampDistance(int distance) => distance < 0 ? 0 : distance >= DistanceNames.Length ? DistanceNames.Length - 1 : distance;
        public static int SpectatorDistance(int preferred) => preferred < 1 ? 1 : ClampDistance(preferred);
        public static float PivotHeight(bool crouching, int distance) => PivotHeight(crouching) + DistanceLift[ClampDistance(distance)];
        public static float ShoulderFor(int distance) => DistanceShoulder[ClampDistance(distance)];

        /// <summary>How far behind the shoulder the camera wants to be. Pitch in degrees, positive looking down (Unity's
        /// convention); sprint is how far into a sprint the blend is (0-1).</summary>
        public static float BoomLength(float pitchDegrees, float sprint) => BoomLength(pitchDegrees, sprint, 0);

        public static float BoomLength(float pitchDegrees, float sprint, int distance)
        {
            float down = Clamp01((pitchDegrees - 10f) / 40f);
            return DistanceBoom[ClampDistance(distance)] + SprintBoom * Clamp01(sprint) + LookDownBoom * down;
        }

        /// <summary>
        /// Which shoulder the camera goes over: +1 right (the default), -1 left. Hugging a wall on the right leaves no room
        /// for the lens there, so it crosses to the left, and comes back once the right side opens up again.
        /// </summary>
        public static float Shoulder(float current, float rightRoom, float leftRoom)
        {
            if (current > 0f) return rightRoom < SwapRoom && leftRoom > rightRoom + .15f ? -1f : 1f;
            return rightRoom >= SwapBackRoom || (leftRoom < SwapRoom && rightRoom > leftRoom + .15f) ? 1f : -1f;
        }

        /// <summary>The same with a preferred side (+1 right, -1 left, from the Shoulder setting): the camera rests over that
        /// shoulder and crosses to the other only while a wall leaves the lens no room.</summary>
        public static float Shoulder(float current, float rightRoom, float leftRoom, float preferred) =>
            preferred >= 0f ? Shoulder(current, rightRoom, leftRoom) : -Shoulder(-current, leftRoom, rightRoom);

        // ---------------------------------------------------------------- watching someone else (after being caught)
        /// <summary>Seconds without any look input before the spectator's view starts swinging in behind the player being watched.</summary>
        public const float SpectatorFollowDelay = 1.5f;
        /// <summary>The player being watched must be moving at least this fast (m/s) for the view to follow: a hider standing
        /// still keeps whatever view the spectator chose.</summary>
        public const float SpectatorFollowSpeed = 1f;
        /// <summary>The swing's pace, degrees a second: proportional to how far round the view is, so it settles gently, between
        /// a floor (it always arrives) and a ceiling (it never whips).</summary>
        public const float SpectatorFollowGain = 1.6f, SpectatorFollowMinRate = 20f, SpectatorFollowMaxRate = 140f;

        /// <summary>
        /// The spectator's view yaw for this frame. A view that was set behind the watched player on the switch used to stay
        /// wherever it was, so a runner turned a corner and the spectator stared at a wall. Now, once the viewer has left the look
        /// stick or mouse alone for <see cref="SpectatorFollowDelay"/> and the watched player is on the move, the view drifts
        /// round behind them the short way. Any look input holds the view where the viewer put it.
        /// </summary>
        public static float SpectatorFollowYaw(float viewYaw, float targetYaw, float idleSeconds, float targetSpeed, float dt)
        {
            if (dt <= 0f || idleSeconds < SpectatorFollowDelay || targetSpeed < SpectatorFollowSpeed) return viewYaw;
            float gap = DeltaAngle(viewYaw, targetYaw), size = gap < 0f ? -gap : gap;
            if (size < .01f) return viewYaw;
            float rate = size * SpectatorFollowGain;
            rate = rate < SpectatorFollowMinRate ? SpectatorFollowMinRate : rate > SpectatorFollowMaxRate ? SpectatorFollowMaxRate : rate;
            float step = rate * dt;
            return step >= size ? Repeat(targetYaw, 360f) : Repeat(viewYaw + (gap < 0f ? -step : step), 360f);
        }

        /// <summary>The signed short way round from one heading to another, -180 to 180 degrees.</summary>
        public static float DeltaAngle(float from, float to)
        {
            float d = Repeat(to - from, 360f);
            return d > 180f ? d - 360f : d;
        }

        private static float Repeat(float value, float length) => value - (float)System.Math.Floor(value / length) * length;

        private static float Clamp01(float value) => value < 0f ? 0f : value > 1f ? 1f : value;
    }
}
