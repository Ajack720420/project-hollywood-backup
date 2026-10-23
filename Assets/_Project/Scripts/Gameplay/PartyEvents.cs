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
            PartyEvent.BassDrop => $"BASS DROP! THE DJ IS DROWNING OUT EVERY RING AND FOOTSTEP FOR {Duration(e):0}s.",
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

        /// <summary>Draw the next event from the bag, refilling it (shuffled) when empty, never the same one twice running.</summary>
        public static PartyEvent Draw(List<PartyEvent> bag, PartyEvent last, System.Random rng)
        {
            if (bag.Count == 0)
            {
                bag.AddRange(All);
                for (int i = bag.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); (bag[i], bag[j]) = (bag[j], bag[i]); }
                if (bag.Count > 1 && bag[bag.Count - 1] == last) (bag[0], bag[bag.Count - 1]) = (bag[bag.Count - 1], bag[0]);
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
