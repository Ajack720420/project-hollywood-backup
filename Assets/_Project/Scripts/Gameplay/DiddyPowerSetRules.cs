using System;

namespace ProjectHollywood.Gameplay
{
    /// <summary>Diddy's three arsenal powers, as a set (a byte on the wire).</summary>
    [Flags]
    public enum DiddyPower : byte { None = 0, Switch = 1, Spray = 2, Rush = 4, All = Switch | Spray | Rush }

    /// <summary>
    /// Diddy's powers no longer wait on eliminations (playtests: with friends he could never get going). Each match he starts
    /// with a random two of SWITCH, WIDE SPRAY and OIL RUSH, and the third is in a power case somewhere on the map, marked
    /// on his screen and minimap: walk over it to unlock it. The Entourage kit brings all three. Eliminations still grow
    /// the oil tank (OilArsenalRules.Capacity). Pure, for the headless tests.
    /// </summary>
    public static class DiddyPowerSetRules
    {
        public static readonly DiddyPower[] Each = { DiddyPower.Switch, DiddyPower.Spray, DiddyPower.Rush };

        /// <summary>How many of the three he starts with.</summary>
        public const int StartingCount = 2;
        /// <summary>How close (horizontally) he has to walk to the case to take it.</summary>
        public const float CasePickupRange = 1.6f;
        /// <summary>The case goes beside a signing table at least this far from the Blackout Shades, so the two finds differ.</summary>
        public const float CaseApartFromShades = 15f;

        public static bool Has(DiddyPower set, DiddyPower power) => power != DiddyPower.None && (set & power) == power;

        /// <summary>A random <paramref name="count"/> of the three, all different.</summary>
        public static DiddyPower Draw(Random rng, int count = StartingCount)
        {
            var order = (DiddyPower[])Each.Clone();
            for (int i = 0; i < order.Length; i++) { int j = rng.Next(i, order.Length); (order[i], order[j]) = (order[j], order[i]); }
            var set = DiddyPower.None;
            for (int i = 0; i < Math.Min(Math.Max(count, 0), order.Length); i++) set |= order[i];
            return set;
        }

        /// <summary>The powers a set is missing, one at a time (lowest first); None when it has them all.</summary>
        public static DiddyPower FirstMissing(DiddyPower set)
        {
            foreach (var power in Each) if (!Has(set, power)) return power;
            return DiddyPower.None;
        }

        public static string Name(DiddyPower power) => power switch
        {
            DiddyPower.Switch => "SWITCH", DiddyPower.Spray => "WIDE SPRAY", DiddyPower.Rush => "OIL RUSH", _ => "",
        };

        /// <summary>"SWITCH + OIL RUSH" for a set.</summary>
        public static string Names(DiddyPower set)
        {
            string names = "";
            foreach (var power in Each) if (Has(set, power)) names += (names.Length > 0 ? " + " : "") + Name(power);
            return names;
        }

        /// <summary>What he's told as the match starts.</summary>
        public static string StartNotice(DiddyPower set)
        {
            var missing = FirstMissing(set);
            return missing == DiddyPower.None ? $"YOUR POWERS: {Names(set)}"
                : $"YOUR POWERS: {Names(set)} · {Name(missing)} IS IN A CASE ON THE MAP";
        }

        /// <summary>The HUD status of a power he hasn't got yet (short: "LOCKED · FIND CASE" spilled off its ticket).</summary>
        public const string LockedStatus = "FIND CASE";

        /// <summary>Whether a HUD status means "not his yet": the HUD dims that ticket.</summary>
        public static bool IsLockedStatus(string status) => status == LockedStatus || status.Contains("LOCK");
    }
}
