using System;

namespace ProjectHollywood.Audio
{
    /// <summary>Who is talking: Diddy (any hunter) or a guest (any survivor).</summary>
    public enum VoiceSpeaker : byte { Diddy = 0, Guest = 1 }

    /// <summary>
    /// Something a character says after something happens to them (the host decides, every peer hears the same take).
    /// The names are the folder names under Resources/Audio/Voice, so never rename one without moving its folder, and
    /// keep the numbers: they go over the network. A line some speaker never says has no folder for them.
    /// </summary>
    public enum VoiceLine : byte
    {
        None = 0,
        // Diddy
        Spotted = 1,     // a chase starts: he has a guest in sight
        LostThem = 2,    // a chase ended and the guest got away (he says something half the time)
        Kill = 3,        // a guest he got is out of the game
        DownGuest = 4,   // 360 Deal: he put a guest on the floor (uses the Kill takes until it has its own)
        HitGuest = 5,    // his axe landed and they're still up
        Stunned = 6,     // Diddy: a bat, spatula, oil, gadget or anything else stunned him. Guests: a flash, a train, a barricade
        TrapSprung = 7,  // a guest went flying on one of his baby-oil traps
        PickUp = 8,      // 360 Deal: picked a downed guest up
        Table = 9,       // 360 Deal: sat them down at a deal table
        Swing = 10,      // effort: Diddy's axe, a guest's bat or spatula
        Prowl = 11,      // Diddy muttering while he hunts with nobody in sight
        Shout = 12,      // his SHOUT power (once it has takes they replace the built-in shout sound)
        Vault = 13,      // effort: over a fence, through a window, out of a pool
        // Guests
        Hurt = 20,       // hit and still standing
        Death = 21,      // out of the game
        Downed = 22,     // 360 Deal: knocked to the floor
        Trip = 23,       // slipped on baby oil or a trap, knocked flat
        Stumble = 24,    // staggered by a fresh coat of oil
        Thrown = 25,     // launched through the air (his rush, a hangout slap)
        Scared = 26,     // he just spotted them, or he stepped into view close by
        GotAway = 27,    // broke off a chase
        Carried = 28,    // over his shoulder, struggling (now and again while it lasts)
        HitDiddy = 29,   // stunned Diddy
        Thanks = 30,     // helped up, or freed from the deal table
        Escaped = 31,    // out through the exit gate
    }

    /// <summary>How one line behaves for one speaker.</summary>
    public readonly struct VoiceLineSpec
    {
        /// <summary>Odds it is said when it comes up (0-1).</summary>
        public readonly float Chance;
        /// <summary>Seconds before this speaker says this line again.</summary>
        public readonly float Cooldown;
        /// <summary>A higher number wins; one that interrupts cuts off a lower line mid-sentence.</summary>
        public readonly byte Priority;
        public readonly bool Interrupts;
        /// <summary>How far away it can be heard (m).</summary>
        public readonly float Range;
        /// <summary>Source gain before the player's Character voices volume.</summary>
        public readonly float Gain;
        /// <summary>Takes to use while this line has none of its own (None = stay quiet).</summary>
        public readonly VoiceLine Fallback;
        /// <summary>What it is for, written into the coverage report and the recording script.</summary>
        public readonly string When;

        public VoiceLineSpec(float chance, float cooldown, byte priority, bool interrupts, float range, float gain, string when,
            VoiceLine fallback = VoiceLine.None)
        {
            Chance = chance; Cooldown = cooldown; Priority = priority; Interrupts = interrupts;
            Range = range; Gain = gain; When = when; Fallback = fallback;
        }

        public bool Valid => When != null;
    }

    /// <summary>
    /// The rules of character voice lines (Audio/CharacterVoice plays them, NetworkPlayerCharacter.Voice decides them).
    /// Pure so they run headless (Tools/HeadlessTests VoiceLineRulesTests).
    /// </summary>
    public static class VoiceLineRules
    {
        public const string Root = "Audio/Voice";
        public const string DiddyFolder = "Diddy", GuestsFolder = "Guests", DefaultGuest = "Default";
        /// <summary>A chase shorter than this was a glance, not a pursuit: nobody comments on losing it.</summary>
        public const float MinChaseSeconds = 3f;
        /// <summary>Seconds a line holds the speaker when it has no take to measure (the decision still runs).</summary>
        public const float NominalSeconds = 1.2f;
        /// <summary>Quiet after a line before the speaker starts another one that does not interrupt.</summary>
        public const float DiddyGap = 1.0f, GuestGap = .35f;
        /// <summary>Diddy mutters to himself now and again while nobody is in sight.</summary>
        public const float ProwlMinSeconds = 24f, ProwlMaxSeconds = 42f;
        /// <summary>A carried guest struggles out loud about this often.</summary>
        public const float CarriedMinSeconds = 4f, CarriedMaxSeconds = 6.5f;
        /// <summary>Diddy only takes credit for a kill this close (an elimination far from him was not his).</summary>
        public const float KillCreditRange = 25f;

        private const float DiddyRange = 34f, GuestRange = 24f, EffortRange = 14f, ScreamRange = 32f;

        public static readonly VoiceLine[] All = (VoiceLine[])Enum.GetValues(typeof(VoiceLine));

        public static VoiceLineSpec Spec(VoiceSpeaker speaker, VoiceLine line) =>
            speaker == VoiceSpeaker.Diddy ? DiddySpec(line) : GuestSpec(line);

        public static bool Says(VoiceSpeaker speaker, VoiceLine line) => Spec(speaker, line).Valid;

        private static VoiceLineSpec DiddySpec(VoiceLine line) => line switch
        {
            //                                 chance  cooldown prio  interrupt  range      gain
            VoiceLine.Spotted => new VoiceLineSpec(.8f, 10f, 50, true, DiddyRange, 1f, "A chase starts: he has a guest in sight."),
            VoiceLine.LostThem => new VoiceLineSpec(.5f, 8f, 40, false, DiddyRange, 1f, "A chase of 3 s or more ended and the guest got away (half the time he says nothing)."),
            VoiceLine.Kill => new VoiceLineSpec(1f, 0f, 90, true, DiddyRange, 1f, "A guest he got is out of the game."),
            VoiceLine.DownGuest => new VoiceLineSpec(1f, 0f, 85, true, DiddyRange, 1f, "360 Deal: he put a guest on the floor.", VoiceLine.Kill),
            VoiceLine.HitGuest => new VoiceLineSpec(.45f, 4f, 45, false, DiddyRange, 1f, "His axe landed and they're still standing."),
            VoiceLine.Stunned => new VoiceLineSpec(1f, 2.5f, 80, true, DiddyRange, 1f, "Something stunned him: a bat, a spatula, cooking oil, a gadget, a barricade."),
            VoiceLine.TrapSprung => new VoiceLineSpec(.7f, 6f, 55, false, DiddyRange, 1f, "A guest went flying on one of his baby-oil traps."),
            VoiceLine.PickUp => new VoiceLineSpec(.75f, 3f, 60, true, DiddyRange, 1f, "360 Deal: he picks a downed guest up."),
            VoiceLine.Table => new VoiceLineSpec(.9f, 3f, 65, true, DiddyRange, 1f, "360 Deal: he sits them down at a deal table."),
            VoiceLine.Swing => new VoiceLineSpec(.3f, 1.2f, 10, false, EffortRange, .85f, "Effort grunt as he swings the axe."),
            VoiceLine.Prowl => new VoiceLineSpec(.6f, ProwlMinSeconds, 5, false, DiddyRange, .9f, "Muttering while he hunts and nobody is in sight (every 24-42 s)."),
            VoiceLine.Shout => new VoiceLineSpec(1f, 0f, 95, true, 40f, 1f, "His SHOUT power (replaces the built-in shout sound)."),
            VoiceLine.Vault => new VoiceLineSpec(.35f, 3f, 10, false, EffortRange, .85f, "Effort grunt vaulting a fence or climbing through."),
            _ => default,
        };

        private static VoiceLineSpec GuestSpec(VoiceLine line) => line switch
        {
            VoiceLine.Hurt => new VoiceLineSpec(1f, .6f, 70, true, GuestRange, 1f, "Hit and still standing (pain)."),
            VoiceLine.Death => new VoiceLineSpec(1f, 0f, 100, true, ScreamRange, 1f, "Out of the game (death scream)."),
            VoiceLine.Downed => new VoiceLineSpec(1f, 0f, 95, true, ScreamRange, 1f, "360 Deal: knocked to the floor."),
            VoiceLine.Trip => new VoiceLineSpec(1f, 1.5f, 60, true, GuestRange, 1f, "Slipped on baby oil or a trap, knocked flat."),
            VoiceLine.Stumble => new VoiceLineSpec(.5f, 3f, 30, false, GuestRange, .9f, "Staggered by a fresh coat of baby oil."),
            VoiceLine.Thrown => new VoiceLineSpec(1f, 1f, 65, true, GuestRange, 1f, "Launched through the air."),
            VoiceLine.Scared => new VoiceLineSpec(.55f, 8f, 40, false, GuestRange, 1f, "Diddy just spotted them, or stepped into view close by."),
            VoiceLine.GotAway => new VoiceLineSpec(.4f, 10f, 25, false, GuestRange, .8f, "Broke off a chase (relief)."),
            VoiceLine.Carried => new VoiceLineSpec(.8f, CarriedMinSeconds, 50, false, GuestRange, 1f, "Over Diddy's shoulder, struggling (now and again while it lasts)."),
            VoiceLine.HitDiddy => new VoiceLineSpec(.45f, 5f, 45, false, GuestRange, 1f, "Just stunned Diddy."),
            VoiceLine.Thanks => new VoiceLineSpec(.7f, 5f, 35, false, GuestRange, .9f, "Helped up, or freed from the deal table."),
            VoiceLine.Escaped => new VoiceLineSpec(1f, 0f, 50, true, GuestRange, 1f, "Out through the exit gate."),
            VoiceLine.Swing => new VoiceLineSpec(.45f, 1f, 10, false, EffortRange, .85f, "Effort grunt swinging a bat or spatula."),
            VoiceLine.Vault => new VoiceLineSpec(.3f, 3f, 10, false, EffortRange, .85f, "Effort grunt vaulting a fence or climbing through."),
            VoiceLine.Stunned => new VoiceLineSpec(1f, 2f, 60, true, GuestRange, 1f, "Stunned by a flash, a train or a barricade."),
            _ => default,
        };

        // ---------------------------------------------------------------- folders
        /// <summary>The Resources folder holding one speaker's takes of a line. Guests have a folder per character.</summary>
        public static string Folder(VoiceSpeaker speaker, string character, VoiceLine line) => speaker == VoiceSpeaker.Diddy
            ? $"{Root}/{DiddyFolder}/{line}"
            : $"{Root}/{GuestsFolder}/{(string.IsNullOrEmpty(character) ? DefaultGuest : character)}/{line}";

        /// <summary>
        /// Where to look for a line's takes, best first: the character's own folder, the shared guest voice, then the
        /// same for the line's fallback. Every peer walks the same list, so a take number means the same file everywhere.
        /// </summary>
        public static string[] SearchOrder(VoiceSpeaker speaker, string character, VoiceLine line)
        {
            var fallback = Spec(speaker, line).Fallback;
            bool own = speaker == VoiceSpeaker.Guest && !string.IsNullOrEmpty(character) && character != DefaultGuest;
            int count = (own ? 2 : 1) * (fallback != VoiceLine.None ? 2 : 1);
            var order = new string[count];
            int i = 0;
            foreach (var each in fallback != VoiceLine.None ? new[] { line, fallback } : new[] { line })
            {
                if (own) order[i++] = Folder(speaker, character, each);
                order[i++] = Folder(speaker, DefaultGuest, each);
            }
            return order;
        }

        // ---------------------------------------------------------------- takes
        /// <summary>A take out of <paramref name="count"/>, never the one said last time when there is a choice.</summary>
        public static int PickTake(int count, int last, int roll)
        {
            if (count <= 0) return -1;
            roll = roll == int.MinValue ? 0 : Math.Abs(roll);
            if (count == 1) return 0;
            if (last < 0 || last >= count) return roll % count;
            int pick = roll % (count - 1);
            return pick >= last ? pick + 1 : pick;
        }

        /// <summary>The take a peer plays for the host's number (a peer with fewer files still plays one of its own).</summary>
        public static int LocalTake(int hostTake, int localCount) => localCount <= 0 ? -1 : Math.Abs(hostTake) % localCount;

        // ---------------------------------------------------------------- chases
        /// <summary>A chase that just ended counts as lost (not won, not a glance): long enough, and the guest is still out there.</summary>
        public static bool ChaseLost(double chaseSeconds, bool guestFree) => guestFree && chaseSeconds >= MinChaseSeconds;

        public static float Gap(VoiceSpeaker speaker) => speaker == VoiceSpeaker.Diddy ? DiddyGap : GuestGap;

        public static float Between(float min, float max, float roll01) => min + (max - min) * Math.Max(0f, Math.Min(1f, roll01));
    }

    /// <summary>
    /// One speaker's recent lines, kept by the host: what they are saying now (until when, how important), and when each
    /// line may come up again. Gates a line before it goes out so nobody talks over themselves or repeats too often.
    /// </summary>
    public sealed class VoiceMemory
    {
        private readonly double[] _readyAt = new double[256];
        public double BusyUntil { get; private set; } = double.MinValue;
        public byte BusyPriority { get; private set; }
        public VoiceLine Current { get; private set; }
        public int LastTake(VoiceLine line) => _lastTake[(byte)line];
        private readonly int[] _lastTake = NewTakes();

        private static int[] NewTakes() { var t = new int[256]; for (int i = 0; i < t.Length; i++) t[i] = -1; return t; }

        /// <summary>Is this line allowed right now (cooldown, and not talking over something that matters more)? Ignores the odds.</summary>
        public bool Allowed(VoiceSpeaker speaker, VoiceLine line, double now)
        {
            var spec = VoiceLineRules.Spec(speaker, line);
            if (!spec.Valid || now < _readyAt[(byte)line]) return false;
            bool talking = now < BusyUntil;
            if (talking) return spec.Interrupts && spec.Priority > BusyPriority;
            // Just finished: a short breath before the next line, unless this one interrupts (a scream doesn't wait).
            return spec.Interrupts || now >= BusyUntil + VoiceLineRules.Gap(speaker);
        }

        /// <summary>Allowed, and the odds came up (<paramref name="roll01"/> is a fresh 0-1 roll).</summary>
        public bool ShouldSay(VoiceSpeaker speaker, VoiceLine line, double now, float roll01) =>
            Allowed(speaker, line, now) && roll01 < VoiceLineRules.Spec(speaker, line).Chance;

        /// <summary>The line went out: it holds the speaker for its length and starts its cooldown.</summary>
        public void Said(VoiceSpeaker speaker, VoiceLine line, int take, double now, float seconds)
        {
            var spec = VoiceLineRules.Spec(speaker, line);
            BusyUntil = now + Math.Max(.1f, seconds);
            BusyPriority = spec.Priority;
            Current = line;
            _readyAt[(byte)line] = now + spec.Cooldown;
            if (take >= 0) _lastTake[(byte)line] = take;
        }

        /// <summary>Everything forgotten (a new match, a role change).</summary>
        public void Clear()
        {
            Array.Clear(_readyAt, 0, _readyAt.Length);
            for (int i = 0; i < _lastTake.Length; i++) _lastTake[i] = -1;
            BusyUntil = double.MinValue; BusyPriority = 0; Current = VoiceLine.None;
        }
    }
}
