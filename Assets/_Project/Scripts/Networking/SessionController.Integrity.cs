using ProjectHollywood.Platform;

namespace ProjectHollywood.Networking
{
    public partial class SessionController
    {
        /// <summary>
        /// Internet play (Unity Relay, the lobby browser, quick play) is refused for a copy the tamper check found modified,
        /// once the owner turned that on (AppIntegritySettings, APP_SECURITY.md). Solo and LAN never ask. An unmodified copy
        /// is never refused, wherever it was installed from: this is tamper evidence, not DRM.
        /// </summary>
        private bool InternetPlayRefused(out SessionResult refusal)
        {
            refusal = default;
            if (AppIntegrity.AllowsInternetPlay) return false;
            LogStatus(AppIntegrityRules.InternetPlayRefused);
            refusal = SessionResult.Fail(AppIntegrityRules.InternetPlayRefused);
            return true;
        }
    }
}
