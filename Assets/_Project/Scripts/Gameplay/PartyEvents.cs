using System.Collections.Generic;

namespace ProjectHollywood.Gameplay
{
    public enum PartyEvent : byte { None = 0, Blackout = 1, BassDrop = 2, Paparazzi = 3, SecuritySweep = 4, HypeMan = 5 }

    /// <summary>
    /// Party events: every couple of minutes something happens at the party that shakes the match up for a few seconds.
    /// They come out of a shuffled bag, so a match sees each one before any repeats, and none starts once the raid is on.
    /// - Blackout: the estate's power cuts out. Lights die, AI Diddy sees less (a lit flashlight still carries).
    /// - Bass drop: the DJ cranks it. The music drowns out burner rings and footsteps.
    /// - Paparazzi: the press is at the gates, and their flashes give away where Diddy is.
    /// - Security sweep: Diddy's cameras sweep the estate and show him every guest out in the open (closets hide you).
    /// - Hype man: Diddy's boy gasses him up, and he moves a quarter faster for a few seconds.
    /// </summary>
    public static class PartyEventRules
    {
        public const float FirstAfterSeconds = 75f, FirstJitterSeconds = 30f;
        public const float GapSeconds = 105f, GapJitterSeconds = 40f;
        /// <summary>AI Diddy's sight in the blackout (a lit flashlight is unaffected); human Diddy sees what the dark shows.</summary>
        public const float BlackoutSightFactor = .55f;
        public const float BassDropHearingFactor = .5f;
        public const float FlashEverySeconds = 4f, FlashShownSeconds = 2.5f;
        public const float SweepEverySeconds = 5f, SweepShownSeconds = 2.5f;
        public const float HypeSpeedFactor = 1.25f, MaxSpeedFactor = 2f;

        public static readonly PartyEvent[] All = { PartyEvent.Blackout, PartyEvent.BassDrop, PartyEvent.Paparazzi, PartyEvent.SecuritySweep, PartyEvent.HypeMan };

        public static float Duration(PartyEvent e) => e switch
        {
            PartyEvent.Blackout => 25f,
            PartyEvent.BassDrop => 25f,
            PartyEvent.Paparazzi => 20f,
            PartyEvent.SecuritySweep => 16f,
            PartyEvent.HypeMan => 15f,
            _ => 0f
        };

        public static string Title(PartyEvent e) => e switch
        {
            PartyEvent.Blackout => "BLACKOUT",
            PartyEvent.BassDrop => "BASS DROP",
            PartyEvent.Paparazzi => "PAPARAZZI",
            PartyEvent.SecuritySweep => "SECURITY SWEEP",
            PartyEvent.HypeMan => "HYPE MAN",
            _ => ""
        };

        /// <summary>The line everybody gets when it starts.</summary>
        public static string Announcement(PartyEvent e) => e switch
        {
            PartyEvent.Blackout => $"BLACKOUT! THE POWER'S OUT FOR {Duration(e):0} SECONDS. MOVE IN THE DARK.",
            PartyEvent.BassDrop => $"BASS DROP! THE DJ IS DROWNING OUT EVERY BUZZING PHONE AND FOOTSTEP FOR {Duration(e):0}s.",
            PartyEvent.Paparazzi => $"PAPARAZZI! THE PRESS IS FLASHING DIDDY EVERYWHERE HE GOES FOR {Duration(e):0}s.",
            PartyEvent.SecuritySweep => $"SECURITY SWEEP! DIDDY'S CAMERAS SEE EVERY GUEST IN THE OPEN. GET IN A CLOSET.",
            PartyEvent.HypeMan => $"HYPE MAN! DIDDY'S BOY IS GASSING HIM UP. HE'S FASTER FOR {Duration(e):0} SECONDS.",
            _ => ""
        };

        /// <summary>The HUD chip's second line, for the local player's side.</summary>
        public static string Hint(PartyEvent e, bool diddy) => e switch
        {
            PartyEvent.Blackout => diddy ? "THEY CAN'T SEE YOU EITHER" : "SNEAK PAST HIM",
            PartyEvent.BassDrop => diddy ? "YOU CAN'T HEAR THEIR PHONES" : "YOUR PHONE IS DROWNED OUT",
            PartyEvent.Paparazzi => diddy ? "THE FLASHES GIVE YOU AWAY" : "WATCH FOR THE FLASHES",
            PartyEvent.SecuritySweep => diddy ? "EVERY GUEST IN THE OPEN IS YOURS" : "HIDE OR BE SEEN",
            PartyEvent.HypeMan => diddy ? "YOU'RE FASTER. GO GET THEM" : "HE'S FASTER. DON'T BE SEEN",
            _ => ""
        };

        /// <summary>Guests are helped by it (true) or Diddy is (false). The blackout cuts both ways, but sneaking wins.</summary>
        public static bool HelpsGuests(PartyEvent e) => e != PartyEvent.SecuritySweep && e != PartyEvent.HypeMan;

        public static float FirstDelay(System.Random rng) => FirstAfterSeconds + (float)rng.NextDouble() * FirstJitterSeconds;
        public static float NextDelay(System.Random rng) => GapSeconds + (float)rng.NextDouble() * GapJitterSeconds;

        // ------------------------------------------------------------ pacing
        // The party reads the room. Nobody in Diddy's sight for a long while is a lull: the next event leans his way (the
        // security sweep first) and a long lull brings the sweep forward. A guest down, carried or tabled, or a chase on, is
        // the heat of the match: the next event leans the guests' way (cover for a rescue or a getaway). Same events, same
        // bag, so every match still sees each one before any repeats; only the order and a lull's timing change.

        /// <summary>Seconds with nobody in Diddy's sight before the party counts it as a lull.</summary>
        public const float QuietSeconds = 50f;
        /// <summary>A lull this long brings the next event forward to <see cref="PulledDelay"/>, if a sweep is left in the bag.</summary>
        public const float LullPullSeconds = 70f, PulledDelay = 6f;
        /// <summary>Never pull an event closer than this to the end of the last one.</summary>
        public const float MinGapAfterEvent = 40f;
        /// <summary>No event starts during a power cut (Cristal Lake's generator); the next waits at least this long after it.</summary>
        public const float AfterPowerCutSeconds = 20f;

        public enum Mood : byte { Even, Quiet, Heated }

        /// <summary>The room right now: heated (a guest in trouble or a chase on) beats quiet (no sighting for a while).</summary>
        public static Mood Read(float quietFor, bool guestInTrouble, bool chaseOn) =>
            guestInTrouble || chaseOn ? Mood.Heated : quietFor >= QuietSeconds ? Mood.Quiet : Mood.Even;

        /// <summary>The event a mood wants most, then second (None = anything goes).</summary>
        private static PartyEvent Wanted(Mood mood, int rank) => mood switch
        {
            // A lull wants the guests found; the hype man is only worth it once they are.
            Mood.Quiet => rank == 0 ? PartyEvent.SecuritySweep : PartyEvent.HypeMan,
            // In the heat of it the dark covers a rescue best, then the bass (no rings, no footsteps), then the flashes.
            Mood.Heated => rank == 0 ? PartyEvent.Blackout : rank == 1 ? PartyEvent.BassDrop : PartyEvent.Paparazzi,
            _ => PartyEvent.None
        };

        /// <summary>Is a sweep still to come before the bag refills (an empty bag refills with one)?</summary>
        public static bool SweepLeft(List<PartyEvent> bag, PartyEvent last) =>
            bag.Count == 0 ? last != PartyEvent.SecuritySweep : bag.Contains(PartyEvent.SecuritySweep);

        /// <summary>A schedule at or past this is switched off (the host and tools park it at float.MaxValue); pacing leaves it alone.</summary>
        public const float ScheduleOff = 1e6f;

        /// <summary>How long until the next event, given the lull: a long one brings it forward when a sweep is still to come.</summary>
        public static float Pace(float nextIn, float quietFor, float sinceLastEnded, bool sweepLeft) =>
            quietFor >= LullPullSeconds && sinceLastEnded >= MinGapAfterEvent && sweepLeft && nextIn > PulledDelay && nextIn < ScheduleOff ? PulledDelay : nextIn;

        /// <summary>Draw the next event from the bag, refilling it (shuffled) when empty, never the same one twice running.</summary>
        public static PartyEvent Draw(List<PartyEvent> bag, PartyEvent last, System.Random rng) => Draw(bag, last, rng, Mood.Even);

        /// <summary>The same draw, but the mood's favourite still in the bag comes out first.</summary>
        public static PartyEvent Draw(List<PartyEvent> bag, PartyEvent last, System.Random rng, Mood mood)
        {
            if (bag.Count == 0)
            {
                bag.AddRange(All);
                for (int i = bag.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); (bag[i], bag[j]) = (bag[j], bag[i]); }
                if (bag.Count > 1 && bag[bag.Count - 1] == last) (bag[0], bag[bag.Count - 1]) = (bag[bag.Count - 1], bag[0]);
            }
            for (int rank = 0; rank < 3; rank++)
            {
                var wanted = Wanted(mood, rank);
                if (wanted == PartyEvent.None) break;
                int at = bag.IndexOf(wanted);
                if (at < 0 || wanted == last) continue;
                (bag[at], bag[bag.Count - 1]) = (bag[bag.Count - 1], bag[at]);
                break;
            }
            var next = bag[bag.Count - 1];
            bag.RemoveAt(bag.Count - 1);
            return next;
        }

        /// <summary>Did a periodic beat (every <paramref name="every"/> seconds of the event) fall between these two moments?</summary>
        public static bool Beat(float leftBefore, float leftNow, float duration, float every)
        {
            if (every <= 0f || leftNow >= leftBefore || leftNow <= 0f) return false;
            float before = duration - leftBefore, now = duration - leftNow;
            return UnityEngine.Mathf.FloorToInt(now / every) > UnityEngine.Mathf.FloorToInt(before / every) || before <= 0f && now > 0f;
        }
    }
}
