using System;
using ProjectHollywood.Networking;
using ProjectHollywood.Progression;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Diddy's Dare: one secret, optional challenge the host deals to every human player when a match begins, picked for
    /// their role and for what the map has (receipts and the raid gate, the Combover and Wal-Debt shop items, the hunter
    /// stations). Pulling one off is shouted out to the whole lobby; in solo it is also worth points.
    /// </summary>
    public enum DiddyDare : byte
    {
        None = 0,
        // Guests
        Ghost, LightsOff, DoubleLeak, BatterUp, Untouched, ShoppingSpree, Served, GateCrasher,
        // Hunter
        Speedrun, Unshakeable, InTheDark, PaperShredder, ClosetRaid, BigBrother,
    }

    /// <summary>What the host has seen one player do this match.</summary>
    public struct DareProgress
    {
        public bool hid, lit, stunned, hurt, escaped, usedCctv, usedFryer;
        public int leaks, stuns, gadgetStuns, shopKinds, shreds, dragOuts;
    }

    /// <summary>What the current map offers, so nobody is dealt a dare they cannot do.</summary>
    public struct DareMap { public bool receipts, shops, stations; }

    public static class DiddyDareRules
    {
        public const int SoloBonus = 1000;
        public const float SpeedrunSeconds = 600f;   // doubled with the 8-minute rounds
        public const int LeaksNeeded = 2, StunsNeeded = 2, ShopKindsNeeded = 3, ShredsNeeded = 3, DragOutsNeeded = 2;

        private static readonly DiddyDare[] GuestDares =
            { DiddyDare.Ghost, DiddyDare.LightsOff, DiddyDare.DoubleLeak, DiddyDare.BatterUp, DiddyDare.Untouched, DiddyDare.ShoppingSpree, DiddyDare.Served, DiddyDare.GateCrasher };
        private static readonly DiddyDare[] HunterDares =
            { DiddyDare.Speedrun, DiddyDare.Unshakeable, DiddyDare.InTheDark, DiddyDare.PaperShredder, DiddyDare.ClosetRaid, DiddyDare.BigBrother };

        public static bool IsGuestDare(DiddyDare dare) => Array.IndexOf(GuestDares, dare) >= 0;
        public static bool IsHunterDare(DiddyDare dare) => Array.IndexOf(HunterDares, dare) >= 0;

        public static bool Available(DiddyDare dare, DareMap map) => dare switch
        {
            DiddyDare.DoubleLeak or DiddyDare.GateCrasher or DiddyDare.PaperShredder => map.receipts,
            DiddyDare.ShoppingSpree => map.shops,
            DiddyDare.BigBrother => map.stations,
            DiddyDare.None => false,
            _ => true,
        };

        /// <summary>A dare for this role on this map; spectators get none.</summary>
        public static DiddyDare Pick(PlayerRole role, DareMap map, float roll)
        {
            if (role != PlayerRole.Survivor && role != PlayerRole.Hunter) return DiddyDare.None;
            var usable = Array.FindAll(role == PlayerRole.Hunter ? HunterDares : GuestDares, d => Available(d, map));
            return usable.Length == 0 ? DiddyDare.None : usable[Mathf.Clamp((int)(roll * usable.Length), 0, usable.Length - 1)];
        }

        public static string Title(DiddyDare dare) => dare switch
        {
            DiddyDare.Ghost => "Ghost",
            DiddyDare.LightsOff => "Lights Off",
            DiddyDare.DoubleLeak => "Double Upload",
            DiddyDare.BatterUp => "Batter Up",
            DiddyDare.Untouched => "Untouched",
            DiddyDare.ShoppingSpree => "Shopping Spree",
            DiddyDare.Served => "Served",
            DiddyDare.GateCrasher => "Gate Crasher",
            DiddyDare.Speedrun => "Speedrun",
            DiddyDare.Unshakeable => "Unshakeable",
            DiddyDare.InTheDark => "In the Dark",
            DiddyDare.PaperShredder => "Paper Shredder",
            DiddyDare.ClosetRaid => "Closet Raid",
            DiddyDare.BigBrother => "Big Brother",
            _ => "",
        };

        public static string Goal(DiddyDare dare) => dare switch
        {
            DiddyDare.Ghost => "never use a hiding spot and still be standing at the end",
            DiddyDare.LightsOff => "never turn on your flashlight and make it to the end",
            DiddyDare.DoubleLeak => $"upload {LeaksNeeded} photos of the evidence yourself",
            DiddyDare.BatterUp => $"stun Diddy {StunsNeeded} times",
            DiddyDare.Untouched => "make it to the end without taking a single hit",
            DiddyDare.ShoppingSpree => $"grab {ShopKindsNeeded} different things from Combover and Wal-Debt (spatula, cooking oil, energy drink, hockey helmet)",
            DiddyDare.Served => "stun Diddy with a gadget: air horn, paparazzi camera or subpoena",
            DiddyDare.GateCrasher => "get out through the raided gate",
            DiddyDare.Speedrun => $"sign every guest within {SoloRules.FormatTime(SpeedrunSeconds)}",
            DiddyDare.Unshakeable => "win without ever getting stunned",
            DiddyDare.InTheDark => "win without turning on your flashlight",
            DiddyDare.PaperShredder => $"destroy {ShredsNeeded} pieces of evidence",
            DiddyDare.ClosetRaid => $"drag {DragOutsNeeded} guests out of their hiding spots",
            DiddyDare.BigBrother => "use the Wal-Debt CCTV and the Combover deep fryer, then win",
            _ => "",
        };

        /// <summary>Dares that are done the moment the count is reached, mid-match (and so can be shouted out live).</summary>
        public static bool AchievedEarly(DiddyDare dare, DareProgress progress) => dare switch
        {
            DiddyDare.DoubleLeak => progress.leaks >= LeaksNeeded,
            DiddyDare.BatterUp => progress.stuns >= StunsNeeded,
            DiddyDare.ShoppingSpree => progress.shopKinds >= ShopKindsNeeded,
            DiddyDare.Served => progress.gadgetStuns >= 1,
            DiddyDare.GateCrasher => progress.escaped,
            DiddyDare.PaperShredder => progress.shreds >= ShredsNeeded,
            DiddyDare.ClosetRaid => progress.dragOuts >= DragOutsNeeded,
            _ => false,
        };

        /// <summary>The verdict once the match is over.</summary>
        public static bool Met(DiddyDare dare, MatchResultSummary match, float matchSeconds, DareProgress progress)
        {
            if (AchievedEarly(dare, progress)) return true;
            bool standing = match.alive || match.escaped || progress.escaped;
            bool won = ProgressionRules.Won(match.role, match.reason);
            return dare switch
            {
                DiddyDare.Ghost => standing && !progress.hid,
                DiddyDare.LightsOff => standing && !progress.lit,
                DiddyDare.Untouched => standing && !progress.hurt,
                DiddyDare.Speedrun => match.reason == MatchWinReason.HunterEliminatedAll && matchSeconds <= SpeedrunSeconds,
                DiddyDare.Unshakeable => won && !progress.stunned,
                DiddyDare.InTheDark => won && !progress.lit,
                DiddyDare.BigBrother => won && progress.usedCctv && progress.usedFryer,
                _ => false,
            };
        }

        public static string Dealt(DiddyDare dare) => $"YOUR SECRET DARE: {Title(dare).ToUpperInvariant()} · {Goal(dare).ToUpperInvariant()}";

        public static string PulledOff(string player, DiddyDare dare) => $"{player.ToUpperInvariant()} PULLED OFF DIDDY'S DARE: {Title(dare).ToUpperInvariant()}!";
    }

    /// <summary>This machine's player's dare for the current match, as the host dealt and judged it.</summary>
    public static class DiddyDares
    {
        public static DiddyDare Mine { get; private set; }
        public static bool MineDone { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void Reset() { Mine = DiddyDare.None; MineDone = false; }

        public static void Dealt(DiddyDare dare) { Mine = dare; MineDone = false; }
        public static void Completed(DiddyDare dare) { if (dare == Mine && dare != DiddyDare.None) MineDone = true; }
        public static void Judged(DiddyDare dare, bool done) { Mine = dare; MineDone = done && dare != DiddyDare.None; }

        public static string Status => Mine == DiddyDare.None ? ""
            : $"DIDDY'S DARE: {DiddyDareRules.Title(Mine)} · {DiddyDareRules.Goal(Mine)}{(MineDone ? " · DONE!" : "")}";
    }
}
