using System;

namespace ProjectHollywood.Networking
{
    /// <summary>What a guest does once its own connection to the host has ended.</summary>
    public enum GuestDisconnectOutcome
    {
        /// <summary>LeaveSessionAndReturnToMenu is already closing everything.</summary>
        LeftOnPurpose,
        /// <summary>ReconnectRoutine is running and owns the internet session while it retries.</summary>
        Reconnecting,
        /// <summary>A dropped guest that may come back: ReconnectRoutine takes over.</summary>
        StartReconnect,
        /// <summary>The host removed this guest. Final, and no RECONNECT is offered.</summary>
        Kicked,
        /// <summary>The host closed the session. Final, and no RECONNECT is offered.</summary>
        HostEnded,
        /// <summary>The host refused the connection for a reason retrying cannot fix (full, started, other build, expired credentials).</summary>
        Refused,
        /// <summary>Dropped with nothing to reconnect to (never got in, or no join target).</summary>
        Ended
    }

    /// <summary>
    /// Sorts a guest's disconnect into reconnect or final. MPS keeps lobby membership after NGO drops a client,
    /// so every final outcome also means the guest leaves the internet session itself.
    /// </summary>
    public static class NetDisconnectRules
    {
        // Refusals the host sends at approval (SessionController.HandleConnectionApproval and ApproveIdentity).
        public const string RateLimitedReason = "Too many connection attempts. Wait a moment and try again.";
        public const string MatchStartedReason = "This match has already started. Join the next lobby.";
        public const string CredentialsRejectedReason = "Reconnect credentials expired or were rejected.";
        public const string AlreadyConnectedReason = "That player is already connected. Wait for the previous connection to close.";
        public static string SessionFullReason(int capacity) => $"Mansion session is full ({capacity}/{capacity} players).";

        // A host's own lobby ending because its connection died (SessionController.HandleTransportFailure). A phone
        // stops running whenever the game is in the background, which is by far the usual cause there.
        public static string HostConnectionLostReason(bool phone) => phone
            ? "Your lobby closed: the game lost its connection while it was in the background. Host again for a new code."
            : "Your lobby closed: the connection to the internet was lost. Host again for a new code.";
        public const string PhoneHostWarning = "Hosting on a phone: keep the game open, or the lobby closes for everyone.";

        /// <summary>A guest hears from the host many times a second (ConnectionDiagnostics); this long without a word is news.</summary>
        public const float HostSilentNoticeSeconds = 2.5f;

        /// <summary>
        /// What a guest is told while the host has gone quiet: the game stands still until the host is back or the
        /// connection times out, and a phone host has usually just switched apps. Null while the host is talking.
        /// </summary>
        public static string HostSilentNotice(double silentSeconds, bool phoneHost)
        {
            if (!(silentSeconds >= HostSilentNoticeSeconds)) return null;
            int seconds = (int)Math.Min(999, Math.Floor(silentSeconds));
            return phoneHost
                ? $"No reply from the host for {seconds} s: their phone may have the game in the background. Waiting for them…"
                : $"No reply from the host for {seconds} s. Waiting for the connection to come back…";
        }

        // Matched loosely and case-blind: the host may run another build with other wording. NGO's own timeout
        // and transport reasons ("[ProtocolTimeout] Connection closed due to timed out.") contain none of these.
        private static readonly string[] FinalRefusalMarkers =
        {
            "version", "build", "malformed", "invalid connection request", "credentials", "already started", "is full"
        };

        public static GuestDisconnectOutcome Classify(string reason, bool intentionalLeave, bool hostEndedSession,
            bool everConnected, bool hasJoinTarget, bool reconnecting)
        {
            if (NetKickRules.IsKickReason(reason)) return GuestDisconnectOutcome.Kicked;
            if (IsHostEndedReason(reason)) return GuestDisconnectOutcome.HostEnded;
            if (intentionalLeave) return GuestDisconnectOutcome.LeftOnPurpose;
            if (hostEndedSession) return GuestDisconnectOutcome.HostEnded;
            if (IsFinalRefusal(reason)) return GuestDisconnectOutcome.Refused;
            if (reconnecting) return GuestDisconnectOutcome.Reconnecting;
            if (!everConnected || !hasJoinTarget) return GuestDisconnectOutcome.Ended;
            return GuestDisconnectOutcome.StartReconnect;
        }

        public static bool IsHostEndedReason(string reason)
            => !string.IsNullOrEmpty(reason) && reason.IndexOf("host ended", StringComparison.OrdinalIgnoreCase) >= 0;

        /// <summary>Refusals at approval that another attempt would only repeat. The rate limiter and "already connected" are not here: both clear on their own.</summary>
        public static bool IsFinalRefusal(string reason)
        {
            if (string.IsNullOrEmpty(reason)) return false;
            foreach (string marker in FinalRefusalMarkers)
                if (reason.IndexOf(marker, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        /// <summary>
        /// Does the host hold a dropped guest's place (RecoveryLedger, RecoveryLedger.GraceSeconds) so their reconnect puts
        /// them back? During a match, and also on its results: the next thing there is a rematch, and fresh joins are closed
        /// (SessionController.AllowsFreshPlayers), so a guest whose Wi-Fi blipped, or whose phone put the game in the
        /// background, would otherwise be refused as "already started" and miss the rematch. The lobby and the countdown
        /// take fresh joins, so a returning guest simply joins again there. A guest who chose to leave is never held.
        /// </summary>
        public static bool HoldsPlaceForReturn(MatchPhase phase, bool voluntary, bool hostLeaving)
            => !voluntary && !hostLeaving
            && (phase == MatchPhase.Playing || phase == MatchPhase.RoundTransition || phase == MatchPhase.Results);

        /// <summary>How long one reconnect attempt waits to be connected before the guest tries again (ReconnectRoutine).</summary>
        public const double ReconnectAttemptSeconds = 6;

        /// <summary>The guest's wait before reconnect attempt <paramref name="attempt"/> (0-based): 1, 2, 4, then every 8 s.</summary>
        public static float ReconnectDelaySeconds(int attempt) => attempt <= 0 ? 1f : Math.Min(8f, 1 << Math.Min(attempt, 3));

        // ---- Closing the game while online (SessionController.Quit) ----

        /// <summary>What the host tells every guest as it ends the session; IsHostEndedReason matches it on their side.</summary>
        public const string HostEndedReason = "The host ended the session.";

        /// <summary>
        /// How long quitting waits for the goodbye (the guests' "host ended", a guest's own leave, the internet lobby):
        /// well under what a player notices on the way out, and never longer.
        /// </summary>
        public const double QuitGoodbyeSeconds = 1.25;
        /// <summary>Of that, how long a guest waits for the host to confirm it left on purpose.</summary>
        public const double QuitConfirmSeconds = .5;
        /// <summary>A goodbye still running this long after it began no longer holds the quit (a second close always works).</summary>
        public const double QuitGoodbyeGiveUpSeconds = 3;

        /// <summary>
        /// Does closing the game need a goodbye first? Without one the others can't tell a quit from a dropped link: a
        /// host's guests retry a dead session for the whole reconnect grace, and a guest's place (and body) is held for
        /// them. A solo match, or a LAN host nobody has joined, has no one to tell; an internet host always has its
        /// public lobby to close.
        /// </summary>
        public static bool SaysGoodbyeOnQuit(bool online, bool solo, bool host, int remoteClients, bool internetSession)
            => online && !solo && (!host || remoteClients > 0 || internetSession);

        // ---- What a guest is told ----

        public const string LostConnectionNotice = "Lost connection to the host.";
        public const string SessionGoneNotice = "The host's session has closed.";

        /// <summary>
        /// Netcode's own transport report ("[Disconnect Event][Client-1][TransportClientId-1][ProtocolTimeout] ...") is for
        /// the log. It always starts with a bracket; nothing a host sends as a reason does.
        /// </summary>
        public static bool IsEngineDiagnostic(string reason)
            => !string.IsNullOrWhiteSpace(reason) && reason.TrimStart().StartsWith("[", StringComparison.Ordinal);

        /// <summary>The line a guest reads when its connection ends: the host's own words, or a plain one for a dropped link.</summary>
        public static string PlayerFacingDisconnect(string reason)
            => string.IsNullOrWhiteSpace(reason) || IsEngineDiagnostic(reason) ? LostConnectionNotice : "Disconnected: " + reason.Trim();

        private static readonly string[] SessionGoneMarkers = { "not found", "does not exist", "doesn't exist", "no longer exists", "has been deleted" };

        /// <summary>
        /// A reconnect that failed because the internet lobby itself is gone (the host closed it, or crashed out and the
        /// service removed it): retrying for the rest of the grace would only repeat it.
        /// </summary>
        public static bool SessionGone(string error)
        {
            if (string.IsNullOrEmpty(error)) return false;
            foreach (string marker in SessionGoneMarkers)
                if (error.IndexOf(marker, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        /// <summary>Final outcomes: no reconnect follows, so the guest must give up its internet lobby slot.</summary>
        public static bool LeavesInternetSession(GuestDisconnectOutcome outcome)
            => outcome == GuestDisconnectOutcome.Kicked || outcome == GuestDisconnectOutcome.HostEnded
            || outcome == GuestDisconnectOutcome.Refused || outcome == GuestDisconnectOutcome.Ended;
    }
}
