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

        // ---------------------------------------------------------------- TAG
        // A party game anyone can start from Pause > HANGOUT > PARTY GAMES. One guest is IT; IT's slap that lands passes it
        // on. Whoever spent the least time IT when the clock runs out wins. Chilling guests sit it out (a slap can't reach
        // them anyway), and someone who just passed it on can't be tagged straight back.

        /// <summary>No game of tag is running (HangoutTagIt holds this).</summary>
        public const ulong NoTag = ulong.MaxValue;
        public const float TagSeconds = 180f, TagBackSeconds = 3f;
        public const int TagMinPlayers = 2;

        public static bool CanStartTag(bool running, int players) => !running && players >= TagMinPlayers;

        /// <summary>Who starts IT, from a random roll: any index in range, even for a negative roll.</summary>
        public static int PickIt(int players, int roll) => players <= 0 ? -1 : (roll % players + players) % players;

        /// <summary>
        /// A landed slap passes IT when the slapper is IT and the friend isn't the one who just handed it over.
        /// </summary>
        public static bool PassesTag(ulong it, ulong slapper, ulong target, ulong lastIt, float now, float tagBackUntil) =>
            it != NoTag && slapper == it && target != slapper && target != NoTag && !(target == lastIt && now < tagBackUntil);

        /// <summary>The line under the chill indicator while tag runs, for the one who's IT and for everyone else.</summary>
        public static string TagStatus(bool youreIt, string itName, float metres, float secondsLeft)
        {
            string clock = Elapsed(Mathf.Ceil(Mathf.Max(0f, secondsLeft)));
            if (youreIt) return $"YOU'RE IT · SLAP SOMEONE · {clock}";
            string distance = metres >= 0f ? $" · {Mathf.RoundToInt(metres)} m" : "";
            return $"TAG · {Clean(itName)} IS IT{distance} · {clock}";
        }

        public static string TagStarted(string itName) => $"TAG! {Clean(itName)} IS IT · LEAST TIME IT IN {Elapsed(TagSeconds)} WINS";
        public static string Tagged(string itName) => $"{Clean(itName)} IS IT";

        /// <summary>
        /// Who won tag: the least time IT; a tie goes to whoever was in the game first (the earlier index). -1 for nobody.
        /// </summary>
        public static int TagWinner(float[] secondsIt)
        {
            if (secondsIt == null) return -1;
            int best = -1;
            for (int i = 0; i < secondsIt.Length; i++)
                if (best < 0 || secondsIt[i] < secondsIt[best]) best = i;
            return best;
        }

        /// <summary>The announcement when the clock runs out: the winner, and who was stuck being IT the longest.</summary>
        public static string TagResults(string[] names, float[] secondsIt)
        {
            int winner = TagWinner(secondsIt);
            if (winner < 0 || names == null || names.Length != secondsIt.Length) return "TAG'S OVER";
            int longest = winner;
            for (int i = 0; i < secondsIt.Length; i++) if (secondsIt[i] > secondsIt[longest]) longest = i;
            string line = $"TAG'S OVER · {Clean(names[winner])} WINS ({Elapsed(secondsIt[winner])} IT)";
            return longest == winner ? line : line + $" · {Clean(names[longest])} WAS IT {Elapsed(secondsIt[longest])}";
        }

        // ---------------------------------------------------------------- GATHER (host)
        /// <summary>Gather rings: guests land in up to this many spots around the host, nearest ring first.</summary>
        public const int GatherSlots = 24, GatherSlotsPerRing = 8;
        public const float GatherFirstRing = 2f, GatherRingStep = 1.4f, GatherSpacing = .9f;
        public const float HostToolCooldown = 3f;

        /// <summary>
        /// Spot <paramref name="slot"/> around the host: eight to a ring, starting in front of them (a group-photo line-up),
        /// with each outer ring turned half a step so nobody stands right behind someone else.
        /// </summary>
        public static Vector3 GatherSpot(Vector3 host, float hostYaw, int slot)
        {
            slot = Mathf.Clamp(slot, 0, GatherSlots - 1);
            int ring = slot / GatherSlotsPerRing, index = slot % GatherSlotsPerRing;
            // In front first, then alternating right and left around toward the back.
            int side = (index + 1) / 2;
            float step = 360f / GatherSlotsPerRing;
            float angle = (index % 2 == 1 ? side : -side) * step + (ring % 2 == 1 ? step * .5f : 0f);
            return host + Quaternion.Euler(0f, hostYaw + angle, 0f) * Vector3.forward * (GatherFirstRing + ring * GatherRingStep);
        }

        public static string Gathered(string host, int moved, int stayed)
        {
            string who = Clean(host);
            if (moved == 0) return $"{who} CALLED EVERYONE OVER · NOBODY COULD MAKE IT";
            return stayed > 0 ? $"{who} CALLED EVERYONE OVER · {stayed} COULDN'T MAKE IT" : $"{who} CALLED EVERYONE OVER";
        }
    }

    /// <summary>The hangout this PC is about to host (set by SessionController before it starts listening).</summary>
    public static class HangoutSession
    {
        /// <summary>True while hosting, or about to host, a hangout. Any other host or join clears it.</summary>
        public static bool Hosting { get; set; }

        /// <summary>
        /// The host's hangout started in the OPEN WORLD (HangoutWorldLayout): trips run, and a map reached from it opens its
        /// exit gate. Lives for the whole session (a trip changes scene; this stays). START A REAL MATCH clears it.
        /// </summary>
        public static bool World { get; set; }

        /// <summary>The trip under way on this host, from the party leaving one scene until it stands in the next.</summary>
        public static PendingTrip Trip;

        /// <summary>The open world's speed trap board (record and last car) on this host, kept across trips; a new session clears it.</summary>
        public static SpeedTrapState SpeedRecord;

        // Statics survive entering play mode when domain reload is off.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetForPlayMode() { Hosting = false; World = false; Trip = default; SpeedRecord = default; }
    }

    /// <summary>What the host carries across a trip's scene change (the scene's own MatchStateNetwork goes with the scene).</summary>
    public struct PendingTrip
    {
        public bool active;
        /// <summary>The road the trip belongs to, and whether it goes back out to the open world (to that road's end).</summary>
        public int road;
        public bool toWorld;
        /// <summary>The voice channel, so the party stays on one line across the trip.</summary>
        public string voiceChannel;
        /// <summary>The models of the cars that had drivers: the same ones are waiting at the other end.</summary>
        public int[] carModels;
        /// <summary>Realtime the party left, for the trip's telemetry.</summary>
        public float leftAt;
    }
}
