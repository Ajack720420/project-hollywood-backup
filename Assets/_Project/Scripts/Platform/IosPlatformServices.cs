// iOS players only. The editor's Device Simulator stays on plain PC.
#if UNITY_IOS && !UNITY_EDITOR
using UnityEngine;

namespace ProjectHollywood.Platform
{
    /// <summary>
    /// iPhones and iPads. As on Android there is no store account yet (Game Center would come later), so the typed name is
    /// used. INVITE copies the join code or LAN address to the clipboard (UIPasteboard, through Unity) and the lobby toast
    /// says to paste it into Messages or any chat; there is no native share sheet yet, because that needs an Objective-C
    /// plugin built and checked in Xcode (IOS_PORT.md). Matches run on Unity Relay, as on PC and Android, so all three meet in
    /// the same lobbies. Achievements and presence stay in memory, as on plain PC.
    /// </summary>
    public sealed class IosPlatformServices : IPlatformServices
    {
        private readonly PcPlatformServices _pc = new PcPlatformServices();

        public string PlatformName => "iOS";
        public string LocalDisplayName => string.Empty;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void StartWithTheGame() => PlatformServices.Install(new IosPlatformServices());

        public PlatformInviteResult InviteFriend(PlatformInvite invite)
        {
            var copied = _pc.InviteFriend(invite);
            if (!copied.Sent) return copied;
            string code = invite.JoinCode.Trim();
            return new PlatformInviteResult(true, MobilePlatformRules.InviteCopied(DeviceOs.Ios, code, invite.InternetSession));
        }

        public void UnlockAchievement(string achievementId) => _pc.UnlockAchievement(achievementId);

        public void SetRichPresence(string status) => _pc.SetRichPresence(status);
    }
}
#endif
