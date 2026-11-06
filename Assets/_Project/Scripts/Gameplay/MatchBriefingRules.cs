namespace ProjectHollywood.Gameplay
{
    /// <summary>What a step of the briefing shows beside its words.</summary>
    public enum BriefingArt : byte { Evidence, Starlink, Gate, Eye, Weapons }

    public struct BriefingStep
    {
        public string title, body;
        public BriefingArt art;
    }

    public struct Briefing
    {
        public string eyebrow, title, subtitle, closer;
        public BriefingStep[] steps;
    }

    /// <summary>
    /// The short presentation before every match (a playtester didn't know what the objective was): who you are, then three steps
    /// and a line to send you off, in the player's own controls. It plays over the countdown, so nobody waits on anyone: the match
    /// starts when it would have, and a press skips it on your own screen. Presentation only.
    /// </summary>
    public static class MatchBriefingRules
    {
        /// <summary>The countdown before a match, long enough to read this. The last 3 seconds are the big 3-2-1 over the world.</summary>
        public const float CountdownSeconds = 14f, EndsAtTimer = 3f;
        /// <summary>A shorter countdown (an automated run) has no briefing.</summary>
        public const float MinimumCountdown = 6f;
        public const float FirstStepAt = .8f, StepEvery = 2.6f, FadeSeconds = .35f;

        public static int StepsShown(float elapsed, int steps)
        {
            if (elapsed < FirstStepAt) return 0;
            int shown = 1 + (int)((elapsed - FirstStepAt) / StepEvery);
            return shown < steps ? shown : steps;
        }

        /// <summary>When the send-off line lands: a beat after the last step.</summary>
        public static float CloserAt(int steps) => FirstStepAt + StepEvery * steps;

        /// <summary>A guest. <paramref name="use"/> names the interact button as this player's controls have it.</summary>
        public static Briefing ForGuest(string use) => new Briefing
        {
            eyebrow = "TOP SECRET  ·  CIA FIELD BRIEFING",
            title = "YOU'RE A CIA OPERATIVE",
            subtitle = "You're undercover at the Diddy party. Get the evidence out before Diddy finds out.",
            steps = new[]
            {
                new BriefingStep
                {
                    title = "PHOTOGRAPH THE EVIDENCE", art = BriefingArt.Evidence,
                    body = $"Evidence from the Freak Off is all over the map. It's huge and you can't miss it. Walk up and press [{use}]."
                },
                new BriefingStep
                {
                    title = "UPLOAD IT AT A STARLINK", art = BriefingArt.Starlink,
                    body = $"Find a Starlink dish on your map. Stand next to it and press [{use}] to send your photos."
                },
                new BriefingStep
                {
                    title = "GET OUT ALIVE", art = BriefingArt.Gate,
                    body = "Upload enough and the Feds blow open a gate. Half your team has to make it out."
                },
            },
            closer = "DO IT BEFORE DIDDY FINDS OUT.",
        };

        /// <summary>Diddy. <paramref name="find"/> and <paramref name="weapons"/> are the lines about this player's controls (DiddyControls).</summary>
        public static Briefing ForDiddy(string find, string weapons) => new Briefing
        {
            eyebrow = "VIP ONLY  ·  FOR DIDDY'S EYES ONLY",
            title = "YOU'RE DIDDY",
            subtitle = "There are CIA operatives at your party, photographing the evidence. Nobody leaves.",
            steps = new[]
            {
                new BriefingStep { title = "FIND THEM", art = BriefingArt.Eye, body = find },
                new BriefingStep { title = "TAKE THEM OUT", art = BriefingArt.Weapons, body = weapons },
                new BriefingStep
                {
                    title = "DESTROY THE EVIDENCE", art = BriefingArt.Evidence,
                    body = "Smash it before they photograph it, and watch the Starlinks. If a gate opens, stop them escaping."
                },
            },
            closer = "NOBODY LEAVES THE PARTY.",
        };

        /// <summary>
        /// During a countdown, may a controller's focus rest on the HUD's buttons? Only online (a solo match has nothing but PAUSE there),
        /// only once the player has asked for them with the D-pad, and never in the 3-2-1. Mashing the jump button does nothing.
        /// </summary>
        public static bool PadOnHudInCountdown(bool solo, bool padAsked, float timer) => !solo && padAsked && timer > EndsAtTimer;

        /// <summary>Diddy's lines for a controller: the wheel and the lock-on are the two things a new player has to be told.</summary>
        public static void DiddyControllerLines(string xray, string lockOn, string wheel, string swing, string fire, out string find, out string weapons)
        {
            find = $"Listen for buzzing phones and watch for camera flashes. [{xray}] X-rays the walls. Close guests auto-lock; [{lockOn}] reaches further.";
            weapons = $"[{swing}] swings the axe. [{fire}] fires the oil gun. [{wheel}] opens your weapon wheel for the rest.";
        }

        /// <summary>Diddy's lines for anything else (a touch screen has its buttons named on them, a keyboard its keys in HOW TO PLAY).</summary>
        public static void DiddyOtherLines(string xray, string attack, out string find, out string weapons)
        {
            find = $"Listen for buzzing phones and watch for camera flashes. [{xray}] X-rays the walls.";
            weapons = $"[{attack}] swings the axe. You've got an oil gun, oil bottles and slip traps too. Guests slip, you catch them.";
        }
    }
}
