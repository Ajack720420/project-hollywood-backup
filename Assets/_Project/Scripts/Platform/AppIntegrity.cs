using UnityEngine;

namespace ProjectHollywood.Platform
{
    /// <summary>
    /// Checks once per run whether this copy is the build the owner shipped (AppIntegrityRules, AppIntegritySettings), and
    /// says whether internet play is allowed. It never quits, never blocks solo or LAN play, never touches saves and never
    /// sends anything anywhere: the facts stay in the local log and bug reports. Desktop and development builds aren't
    /// checked.
    /// </summary>
    public static class AppIntegrity
    {
        private static IntegrityVerdict? _verdict;

        /// <summary>The verdict for this run, worked out the first time it's asked (cheap: a PackageManager query on Android).</summary>
        public static IntegrityVerdict Verdict => _verdict ??= Check();

        /// <summary>False only for a Modified copy when the owner turned on RestrictInternetPlay.</summary>
        public static bool AllowsInternetPlay => AppIntegrityRules.AllowsInternetPlay(Verdict, AppIntegritySettings.Current);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetForPlayMode() => _verdict = null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void CheckAtStart()
        {
            if (MobilePlatformRules.Current == DeviceOs.Desktop || MobilePlatformRules.DevelopmentBuild) return;
            var verdict = Verdict;
            if (verdict.Status == IntegrityStatus.Modified) Debug.LogWarning("[Integrity] " + verdict.Summary);
            else Debug.Log("[Integrity] " + verdict.Summary);
            foreach (string problem in AppIntegrityRules.SettingsProblems(AppIntegritySettings.Current))
                Debug.LogWarning("[Integrity] Settings: " + problem);
        }

        private static IntegrityVerdict Check()
        {
            var settings = AppIntegritySettings.Current;
            var evidence = new IntegrityEvidence
            {
                Os = MobilePlatformRules.Current,
                ReleaseBuild = !MobilePlatformRules.DevelopmentBuild,
                PackageId = Application.identifier,
            };
            if (evidence.Os == DeviceOs.Desktop || !evidence.ReleaseBuild) return AppIntegrityRules.Evaluate(evidence, settings);
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                var activity = UnityEngine.Android.AndroidApplication.currentActivity;
                using var probe = new AndroidJavaClass("com.projecthollywood.integrity.AppIntegrityProbe");
                evidence.SigningSha256 = AppIntegrityRules.FingerprintsFromCertificates(probe.CallStatic<string>("signingCertificates", activity));
                evidence.Debuggable = probe.CallStatic<bool>("isDebuggable", activity);
            }
            catch (System.Exception ex)
            {
                // Unreadable facts never count against the player (the verdict stays Unverified).
                Debug.LogWarning("[Integrity] Android checks unavailable: " + ex.Message);
            }
#endif
            if (settings.UseUnityGenuineCheck)
            {
                try { if (Application.genuineCheckAvailable) evidence.UnityGenuine = Application.genuine; }
                catch (System.Exception ex) { Debug.LogWarning("[Integrity] Unity's genuine check failed: " + ex.Message); }
            }
            return AppIntegrityRules.Evaluate(evidence, settings);
        }
    }
}
