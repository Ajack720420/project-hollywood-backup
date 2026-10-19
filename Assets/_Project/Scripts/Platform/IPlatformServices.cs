namespace ProjectHollywood.Platform
{
    /// <summary>What an invite offers a friend: the code (internet) or address (LAN) they enter under JOIN GAME.</summary>
    public readonly struct PlatformInvite
    {
        public PlatformInvite(string joinCode, bool internetSession)
        {
            JoinCode = joinCode;
            InternetSession = internetSession;
        }

        public string JoinCode { get; }
        public bool InternetSession { get; }
    }

    public readonly struct PlatformInviteResult
    {
        public PlatformInviteResult(bool sent, string message)
        {
            Sent = sent;
            Message = message;
        }

        public bool Sent { get; }
        /// <summary>One line for the lobby toast.</summary>
        public string Message { get; }
    }

    /// <summary>
    /// Store layer: plain PC today; Steam, Google Play Games and Game Center adapters later. It covers names,
    /// invites, achievements and rich presence only. Matches always run on NGO + Unity Relay, never on a store's
    /// networking, so players from different stores can still meet. Gameplay and networking code never call this;
    /// only menus, the lobby HUD and PlatformPresenceDirector do.
    /// </summary>
    public interface IPlatformServices
    {
        string PlatformName { get; }

        /// <summary>The name the store knows the player by, or empty when there is no store account (plain PC).</summary>
        string LocalDisplayName { get; }

        /// <summary>Offer the current match to a friend. A store opens its overlay; plain PC copies the code.</summary>
        PlatformInviteResult InviteFriend(PlatformInvite invite);

        /// <summary>Ids use the store's API-name style: letters, digits and underscores (PlatformServices.IsValidAchievementId).</summary>
        void UnlockAchievement(string achievementId);

        /// <summary>The short line friends see next to the player's name, e.g. "In a lobby · Mansion (2/5)".</summary>
        void SetRichPresence(string status);
    }
}
