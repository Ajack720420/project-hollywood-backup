namespace ProjectHollywood.Platform
{
    /// <summary>
    /// The owner's tamper-check configuration (APP_SECURITY.md). Deliberately empty and report-only: Google Play re-signs
    /// every install with its own app signing key, so pinning only your upload key and then restricting would cut real
    /// players off internet play. Steps:
    /// 1. Fill in the official ids (paid and free, Android and iOS) and the Play Console "App signing key certificate"
    ///    SHA-256 (Play Console, the app's App integrity / App signing page).
    /// 2. Install a build from the Play internal testing track and TestFlight, file a bug report (Pause > REPORT BUG), and
    ///    check its "Integrity:" line says Official.
    /// 3. Only then set Response = RestrictInternetPlay.
    /// None of these values is a secret (they're public facts about the published app).
    /// </summary>
    public static class AppIntegritySettings
    {
        public static readonly IntegritySettings Current = new IntegritySettings
        {
            AndroidSigningSha256 = new string[0],
            OfficialIds = new string[0],
            UseUnityGenuineCheck = false,
            Response = IntegrityResponse.ReportOnly,
        };
    }
}
