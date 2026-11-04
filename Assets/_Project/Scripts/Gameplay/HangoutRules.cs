using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// HANGOUT: friends on a map with no Diddy, no clock and nothing to win. Everyone is a guest who can roam, emote,
    /// swim, ride the train and smack each other around (no damage, just ragdolls), on one voice channel. Friends join
    /// by code at any time, and the host can turn the room into a real match. Pure rules live here so they can be tested
    /// without a session.
    /// </summary>
    public static class HangoutRules
    {
        /// <summary>A guest who went down anyway (a train, a fall) is back on their feet at a spawn after this long.</summary>
        public const float RespawnSeconds = 4f;
        /// <summary>A bare-handed slap throws a friend; a bat (or the spatula) throws them further. Neither does damage.</summary>
        public const float SlapSpeed = 7.5f, SlapUp = 3.2f, BatSpeed = 11.5f, BatUp = 4.6f;
        /// <summary>How far a slap reaches and how long the swing takes to land.</summary>
        public const float SlapRange = 1.9f, SlapCooldown = .55f;
        /// <summary>Warping to a friend puts you this far from them, trying behind, then beside, then in front.</summary>
        public const float WarpDistance = 1.6f;
        public const float WarpFloorTolerance = .75f, WarpMinGroundNormal = .7f;
        public const float TeleportCooldown = 1f;
        public const string SlapNotice = "GOT SLAPPED", BatNotice = "GOT BATTED";

        /// <summary>Hangouts are friends-only: they never show in the public lobby list or catch FIND A MATCH players.</summary>
        public static bool PrivateSession(bool hangout) => hangout;

        public static string SessionName(string host) => "Hangout · " + (string.IsNullOrWhiteSpace(host) ? "Host" : host.Trim());

        /// <summary>Anyone with the code walks into a hangout at any time; a real match only takes people before it starts.</summary>
        public static bool AcceptsFreshPlayers(bool lobbyOrCountdown, bool hangout) => lobbyOrCountdown || hangout;

        /// <summary>A person arriving mid-match watches; arriving at a hangout, they're straight in as a guest.</summary>
        public static bool ArrivesAsSpectator(bool playing, bool hangout, bool bot) => playing && !hangout && !bot;

        /// <summary>
        /// Voice in a hangout is one party line: everyone hears everyone wherever they are on the map. A real round keeps
        /// proximity voice for the living, so the dead can't call out Diddy.
        /// </summary>
        public static bool RoundVoice(bool playing, bool hangout) => playing && !hangout;

        /// <summary>The marquee: how long you've been hanging out, as h:mm:ss once it passes an hour.</summary>
        public static string Elapsed(float seconds)
        {
            int s = Mathf.Max(0, Mathf.FloorToInt(seconds));
            return s >= 3600 ? $"{s / 3600}:{s / 60 % 60:00}:{s % 60:00}" : $"{s / 60:00}:{s % 60:00}";
        }

        /// <summary>
        /// The role card's line at a hangout, in the player's own controls: the keyboard's number keys, the pad's cycle button
        /// or the on-screen GUN button, and the interact key (a pad's button, USE on a touch screen) for cars.
        /// </summary>
        public static string Objective(bool controller, bool touch, string interactKey, string cycleKey)
        {
            if (touch) return "No Diddy · GUN switches guns · USE for cars";
            if (controller) return $"No Diddy · {cycleKey} switches guns · {interactKey} for cars";
            return $"No Diddy · guns on 1-4 · cars on {interactKey}";
        }

        public static string Arrived(string name) => $"{Clean(name)} PULLED UP";
        public static string Left(string name) => $"{Clean(name)} DIPPED";

        private static string Clean(string name) => string.IsNullOrWhiteSpace(name) ? "SOMEBODY" : name.Trim().ToUpperInvariant();

        /// <summary>
        /// The spots tried when warping next to a friend, in order: behind them, to their right, to their left, in front.
        /// The first grounded spot with room and a clear line from the friend wins. A blocked destination refuses the warp.
        /// </summary>
        public static Vector3 WarpSpot(Vector3 friend, float friendYaw, int attempt)
        {
            float yaw = friendYaw + (attempt switch { 0 => 180f, 1 => 90f, 2 => -90f, _ => 0f });
            return friend + Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * WarpDistance;
        }

        public const int WarpAttempts = 4;

        /// <summary>Pranks are mutual: a chilling guest neither throws others nor gets thrown by them.</summary>
        public static bool PranksAllowed(bool actorChilling, bool targetChilling) => !actorChilling && !targetChilling;

        /// <summary>The next friend in the cycle after the one warped to last (ids in join order), skipping yourself.</summary>
        public static int NextFriend(ulong[] friends, ulong me, ulong last)
        {
            if (friends == null || friends.Length == 0) return -1;
            int start = System.Array.IndexOf(friends, last);
            for (int step = 1; step <= friends.Length; step++)
            {
                int index = (start + step) % friends.Length;
                if (friends[index] != me) return index;
            }
            return -1;
        }
    }

    /// <summary>The hangout this PC is about to host (set by SessionController before it starts listening).</summary>
    public static class HangoutSession
    {
        /// <summary>True while hosting, or about to host, a hangout. Any other host or join clears it.</summary>
        public static bool Hosting { get; set; }

        // Statics survive entering play mode when domain reload is off.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetForPlayMode() => Hosting = false;
    }
}
