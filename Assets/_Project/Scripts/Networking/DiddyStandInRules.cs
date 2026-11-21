namespace ProjectHollywood.Networking
{
    /// <summary>
    /// A human Diddy who leaves a match in progress no longer ends it. Before, quitting ended the match on the spot as
    /// "the guests outlasted the timer", and a dropped connection left an empty body standing for the whole reconnect
    /// grace (RecoveryLedger.GraceSeconds) while the guests had the run of the map. Now the AI takes the axe where he
    /// stood, with what he had (MatchStateNetwork.StandIn). A dropped Diddy who gets back inside the grace takes over
    /// from the AI again; one who quit, or stayed away, leaves the AI in charge for the rest of the match.
    /// Pure rules: the spawning and the hand-back are MatchStateNetwork's.
    /// </summary>
    public static class DiddyStandInRules
    {
        /// <summary>
        /// Does the AI take over for a player who has just gone? Only for the living hunter of a real match in play: a
        /// hangout has no Diddy, solo has no one to leave, and a host who is leaving ends the session for everyone.
        /// </summary>
        public static bool TakesOver(MatchPhase phase, bool hangout, bool solo, PlayerRole role, bool alive, bool hostLeaving)
            => phase == MatchPhase.Playing && !hangout && !solo && !hostLeaving && role == PlayerRole.Hunter && alive;

        /// <summary>
        /// While a dropped Diddy's place is held, his seat is counted once: the stand-in bot and his reservation are the
        /// same seat, so the bot is left out of the room's bot count until the reservation ends.
        /// </summary>
        public static int CountedBots(int bots, int botsReservedForJoins, int heldStandIns)
        {
            int counted = bots - botsReservedForJoins - heldStandIns;
            return counted < 0 ? 0 : counted;
        }

        /// <summary>What everyone is told as the AI takes over. <paramref name="mayReturn"/>: his place is held (a drop, not a quit).</summary>
        public static string TakeoverNotice(string name, bool mayReturn)
        {
            string who = string.IsNullOrWhiteSpace(name) ? "DIDDY" : name.Trim().ToUpperInvariant();
            return mayReturn
                ? who + " LOST CONNECTION. THE AI IS DIDDY UNTIL THEY'RE BACK."
                : who + " LEFT THE PARTY. THE AI IS DIDDY NOW.";
        }

        /// <summary>What everyone is told when the dropped Diddy takes the axe back from the AI.</summary>
        public static string ReturnNotice(string name)
            => (string.IsNullOrWhiteSpace(name) ? "DIDDY" : name.Trim().ToUpperInvariant()) + " IS BACK. THE AI HANDS THE AXE OVER.";
    }
}
