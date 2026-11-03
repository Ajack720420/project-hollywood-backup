using System;
using System.Collections.Generic;

namespace ProjectHollywood.Gameplay
{
    /// <summary>What Diddy brought to this party: one perk drawn per match, told to everyone at the start.</summary>
    public enum DiddyKit : byte { None, BlackoutShades, PressureWasher, Entourage, BigEars, OpenBar, EarlyPink }

    /// <summary>
    /// Rules that keep matches from playing out the same way twice: Diddy's random starting kit, which pickup spots are
    /// live this match, and how rounds two and three escalate (a house locked down with spills on the street, then
    /// security sweeps on a clock). Pure rules; MatchStateNetwork.Variety runs them.
    /// </summary>
    public static class MatchVarietyRules
    {
        public static readonly DiddyKit[] Kits =
            { DiddyKit.BlackoutShades, DiddyKit.PressureWasher, DiddyKit.Entourage, DiddyKit.BigEars, DiddyKit.OpenBar, DiddyKit.EarlyPink };

        // Kit tuning.
        public const int PressureWasherBonus = 2;
        public const float PressureWasherRecharge = .7f;   // × the recharge time
        public const float BigEarsHearing = 1.5f;          // × how far a ringing burner carries
        public const int OpenBarBottles = 3;

        // Pickups: of the map's medkit spots, this many have a medkit each match.
        public const int MedkitsPerMatch = 4;

        // Round two: one house locked down, spills on the street.
        // (Doubled with the 8-minute rounds, so they last the same share of the round.)
        public const float LockdownSeconds = 120f;
        public const int SpillsEach = 3;                    // amber (trips Diddy) and pale (trips guests)
        public const float SpillSeconds = 150f;

        // Round three: a security sweep on a clock, with a warning first.
        public const float SweepEverySeconds = 30f, FirstSweepSeconds = 20f, SweepWarningSeconds = 5f;

        /// <summary>A kit for this match, never the same one twice running.</summary>
        public static DiddyKit Draw(Random rng, DiddyKit last)
        {
            var pool = new List<DiddyKit>(Kits);
            if (pool.Count > 1) pool.Remove(last);
            return pool[rng.Next(pool.Count)];
        }

        public static string Name(DiddyKit kit) => kit switch
        {
            DiddyKit.BlackoutShades => "BLACKOUT SHADES",
            DiddyKit.PressureWasher => "PRESSURE WASHER",
            DiddyKit.Entourage => "THE ENTOURAGE",
            DiddyKit.BigEars => "BIG EARS",
            DiddyKit.OpenBar => "OPEN BAR",
            DiddyKit.EarlyPink => "EARLY PINK",
            _ => ""
        };

        /// <summary>What it does, said to everyone (guests need to know what's coming).</summary>
        public static string Effect(DiddyKit kit) => kit switch
        {
            DiddyKit.BlackoutShades => "HE CAN GO INVISIBLE FROM THE START",
            DiddyKit.PressureWasher => $"HIS OIL GUN HOLDS {PressureWasherBonus} MORE AND REFILLS FASTER",
            DiddyKit.Entourage => "SWITCH, WIDE SPRAY AND OIL RUSH: HE HAS THE WHOLE ARSENAL",
            DiddyKit.BigEars => "HE HEARS BUZZING PHONES FROM FURTHER AWAY",
            DiddyKit.OpenBar => $"HE STARTS WITH {OpenBarBottles} EXTRA BOTTLES OF BABY OIL",
            DiddyKit.EarlyPink => "HIS PINK COCAINE IS READY FROM THE FIRST ROUND",
            _ => ""
        };

        public static string Announcement(DiddyKit kit) => $"DIDDY BROUGHT THE {Name(kit)}: {Effect(kit)}.";

        public static int CapacityBonus(DiddyKit kit) => kit == DiddyKit.PressureWasher ? PressureWasherBonus : 0;
        public static float RechargeFactor(DiddyKit kit) => kit == DiddyKit.PressureWasher ? PressureWasherRecharge : 1f;
        public static float HearingFactor(DiddyKit kit) => kit == DiddyKit.BigEars ? BigEarsHearing : 1f;
        public static bool ArsenalUnlocked(DiddyKit kit) => kit == DiddyKit.Entourage;
        public static bool PinkFromStart(DiddyKit kit) => kit == DiddyKit.EarlyPink;

        /// <summary>Which of <paramref name="spots"/> pickup spots are live: <paramref name="keep"/> of them, shuffled.</summary>
        public static bool[] LiveSpots(int spots, int keep, Random rng)
        {
            var order = new int[spots];
            for (int i = 0; i < spots; i++) order[i] = i;
            for (int i = 0; i < spots; i++) { int j = rng.Next(i, spots); (order[i], order[j]) = (order[j], order[i]); }
            var live = new bool[spots];
            for (int i = 0; i < Math.Min(keep, spots); i++) live[order[i]] = true;
            return live;
        }

        /// <summary>Round three: seconds until the next sweep, from the seconds into the round (-1 once none are left).</summary>
        public static float SweepIn(float secondsIntoRound)
        {
            if (secondsIntoRound < FirstSweepSeconds) return FirstSweepSeconds - secondsIntoRound;
            float since = (secondsIntoRound - FirstSweepSeconds) % SweepEverySeconds;
            return since < .0001f ? 0f : SweepEverySeconds - since;
        }

        /// <summary>A house named so a guest can find it: "THE 2ND HOUSE ON THE NORTH SIDE" (counted from the west).</summary>
        public static string HouseLabel(bool north, int fromWest) =>
            $"THE {Ordinal(fromWest + 1)} HOUSE ON THE {(north ? "NORTH" : "SOUTH")} SIDE";

        /// <summary>"THE 2ND HOUSE ON THE WEST SIDE OF FREAK ST" (counted from the top of the street).</summary>
        public static string StreetHouseLabel(string side, int fromTop, string street) =>
            $"THE {Ordinal(fromTop + 1)} HOUSE ON THE {side} SIDE OF {street}";

        public static string Ordinal(int n)
        {
            int teen = n % 100;
            string suffix = teen >= 11 && teen <= 13 ? "TH" : (n % 10) switch { 1 => "ST", 2 => "ND", 3 => "RD", _ => "TH" };
            return n + suffix;
        }
    }
}
