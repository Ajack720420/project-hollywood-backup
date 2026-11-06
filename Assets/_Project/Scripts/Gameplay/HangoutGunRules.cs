using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>What a guest has in hand at a hangout: bare hands (the slap) or one of three guns.</summary>
    public enum HangoutGun : byte { Fists = 0, Pistol = 1, Smg = 2, Shotgun = 3 }

    /// <summary>
    /// Guns at a HANGOUT (HangoutRules): messing about with friends, so nothing here does damage. A bullet that finds a
    /// friend makes them flinch and stumble; enough of them in a row, or one shotgun blast, throws them as a ragdoll.
    /// Pure rules live here so they can be tested without a session.
    /// </summary>
    public static class HangoutGunRules
    {
        public const int Count = 4;
        /// <summary>A bullet fired this much early still counts (frame jitter between the owner's timer and the host's).</summary>
        public const double FireTolerance = .045;
        /// <summary>Bullets that land inside this window stack toward a launch; a quiet moment forgets them.</summary>
        public const float StaggerWindow = 1.4f;
        public const int HitsToLaunch = 6;
        public const float StackLaunchSpeed = 8.5f, StackLaunchUp = 3.4f;
        public const float ShotgunPointBlankSpeed = 12.5f, ShotgunFarSpeed = 5.5f, ShotgunLaunchUp = 4.2f;
        public const float BulletRadius = .06f;
        public const string StackNotice = "RIDDLED", ShotgunNotice = "BLASTED";

        public struct Spec
        {
            public string name;
            /// <summary>Seconds between shots, range in metres, spread (half-angle of the cone, degrees) and the shove a bullet gives.</summary>
            public float interval, range, spreadDegrees, knock;
            public int pellets;
            /// <summary>Holding the trigger keeps firing.</summary>
            public bool automatic;
            /// <summary>One shot that lands launches the target (the shotgun).</summary>
            public bool launches;
        }

        public static bool Valid(int id) => id >= 0 && id < Count;
        public static HangoutGun FromId(int id) => Valid(id) ? (HangoutGun)id : HangoutGun.Fists;
        public static HangoutGun Next(HangoutGun gun) => (HangoutGun)(((int)gun + 1) % Count);

        public static Spec Of(HangoutGun gun)
        {
            switch (gun)
            {
                case HangoutGun.Pistol:
                    return new Spec { name = "PISTOL", interval = .26f, range = 70f, spreadDegrees = .8f, knock = .3f, pellets = 1 };
                case HangoutGun.Smg:
                    return new Spec { name = "SMG", interval = .075f, range = 55f, spreadDegrees = 3f, knock = .12f, pellets = 1, automatic = true };
                case HangoutGun.Shotgun:
                    return new Spec { name = "SHOTGUN", interval = .85f, range = 32f, spreadDegrees = 6.5f, knock = .4f, pellets = 7, launches = true };
                default:
                    return new Spec { name = "FISTS", interval = .55f, range = 1.9f, spreadDegrees = 0f, knock = 0f, pellets = 0 };
            }
        }

        public static string Name(HangoutGun gun) => Of(gun).name;

        /// <summary>The host's check on a fire request: the owner may be a hair early, never well ahead of the gun's rate.</summary>
        public static bool CanFire(double now, double nextAllowed) => now + FireTolerance >= nextAllowed;

        /// <summary>When the next shot is allowed: the cadence is kept, but a long pause never banks a burst.</summary>
        public static double NextShotAt(double now, double previousNext, float interval) =>
            System.Math.Max(now, previousNext) + interval;

        /// <summary>Whether this hit throws the target: the shotgun always does, anything else once enough bullets have stacked.</summary>
        public static bool ShouldLaunch(HangoutGun gun, int stackedHits) => Of(gun).launches || stackedHits >= HitsToLaunch;

        /// <summary>The host's running count of bullets in the target's stagger window (reset when the window runs out).</summary>
        public static int Stack(int hits, double windowStart, double now, int added, out double newWindowStart)
        {
            if (now - windowStart > StaggerWindow) { hits = 0; windowStart = now; }
            newWindowStart = windowStart;
            return hits + Mathf.Max(0, added);
        }

        /// <summary>A shotgun blast throws harder the closer it lands.</summary>
        public static float ShotgunLaunchSpeed(float distance) =>
            Mathf.Lerp(ShotgunPointBlankSpeed, ShotgunFarSpeed, Mathf.Clamp01(distance / Of(HangoutGun.Shotgun).range));

        /// <summary>A point in the spread cone as (yaw, pitch) degrees: u and v in 0..1 pick the radius and angle.</summary>
        public static Vector2 SpreadOffset(float spreadDegrees, float u, float v)
        {
            float radius = spreadDegrees * Mathf.Sqrt(Mathf.Clamp01(u)), angle = Mathf.Clamp01(v) * Mathf.PI * 2f;
            return new Vector2(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius);
        }

        public static string Hint(HangoutGun gun, bool controller, bool touch, bool playStation = false)
        {
            string keys = controller ? $"{PadLayout.Name(PadLayout.Wheel, playStation)} cycle  ·  {PadLayout.Name(PadLayout.Focus, playStation)} aim  ·  {PadLayout.Name(PadLayout.Fire, playStation)} fire  ·  {PadLayout.Name(PadLayout.Swing, playStation)} slap" : touch ? "GUN button changes it" : "1 FISTS  2 PISTOL  3 SMG  4 SHOTGUN  ·  RIGHT CLICK aim";
            return Name(gun) + "  ·  " + keys;
        }
    }
}
