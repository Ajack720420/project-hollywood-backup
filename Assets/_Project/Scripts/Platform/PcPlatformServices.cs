using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectHollywood.Platform
{
    /// <summary>
    /// Plain PC (direct download, editor): no store account, so the typed name is used, an invite copies the
    /// join code for the player to send however they like, and achievements and presence stay in memory.
    /// </summary>
    public sealed class PcPlatformServices : IPlatformServices
    {
        private readonly Action<string> _copyToClipboard;
        private readonly HashSet<string> _achievements = new HashSet<string>(StringComparer.Ordinal);

        public PcPlatformServices() : this(text => GUIUtility.systemCopyBuffer = text) { }

        public PcPlatformServices(Action<string> copyToClipboard)
        {
            _copyToClipboard = copyToClipboard ?? throw new ArgumentNullException(nameof(copyToClipboard));
        }

        public string PlatformName => "PC";
        public string LocalDisplayName => string.Empty;
        public string RichPresence { get; private set; } = string.Empty;
        public IReadOnlyCollection<string> UnlockedAchievements => _achievements;

        public PlatformInviteResult InviteFriend(PlatformInvite invite)
        {
            string code = invite.JoinCode?.Trim();
            if (string.IsNullOrEmpty(code)) return new PlatformInviteResult(false, "No join code yet. Wait for the lobby to finish opening.");
            _copyToClipboard(code);
            return new PlatformInviteResult(true, invite.InternetSession
                ? $"Code {code} copied. Send it to a friend: JOIN GAME > JOIN CODE."
                : $"Address {code} copied. Friends on your network: JOIN GAME > JOIN LOCAL / LAN.");
        }

        public void UnlockAchievement(string achievementId)
        {
            if (PlatformServices.IsValidAchievementId(achievementId) && _achievements.Add(achievementId))
                Debug.Log($"[Platform] Achievement unlocked (PC, this session only): {achievementId}");
        }

        public void SetRichPresence(string status) => RichPresence = PlatformServices.CleanPresence(status);
    }
}
