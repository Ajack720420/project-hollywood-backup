using System.Text.RegularExpressions;
using ProjectHollywood.Platform;

namespace ProjectHollywood.Ads
{
    /// <summary>
    /// Which edition a player build is. Every build is ad-free unless it was built as FreeAds (the PH_FREE_ADS scripting
    /// define, set only by MobileEditionBuilds for Android and iOS). Both editions share every gameplay and networking file
    /// and the multiplayer build id (it hashes source text, not defines), so a free phone meets a paid phone or a PC.
    /// </summary>
    public enum AdEdition { AdFree, FreeAds }

    /// <summary>How AdMob should treat ad requests for age (RequestConfiguration.AgeRestrictedTreatment); the owner's call.</summary>
    public enum AdAgeRestriction { Unspecified, Child, Teen }

    /// <summary>What the interstitial setup decided for this build, and why.</summary>
    public readonly struct AdUnitPlan
    {
        public AdUnitPlan(bool enabled, string appId, string interstitialUnitId, bool testIds, string reason)
        {
            Enabled = enabled; AppId = appId; InterstitialUnitId = interstitialUnitId; UsesTestIds = testIds; Reason = reason;
        }

        public bool Enabled { get; }
        public string AppId { get; }
        public string InterstitialUnitId { get; }
        public bool UsesTestIds { get; }
        public string Reason { get; }

        public static AdUnitPlan Off(string reason) => new AdUnitPlan(false, "", "", false, reason);
    }

    /// <summary>
    /// The owner's AdMob setup for release FreeAds builds (AdsProductionSettings). Until every field for a platform is real
    /// and the privacy messages are published, that platform's release build shows no ads.
    /// </summary>
    public sealed class AdProductionConfig
    {
        public string AndroidAppId = "", IosAppId = "";
        public string AndroidInterstitialUnitId = "", IosInterstitialUnitId = "";
        /// <summary>Set only after the GDPR (and any US state) messages are published under AdMob > Privacy &amp; messaging.</summary>
        public bool PrivacyMessagesPublished;
        /// <summary>UMP's tag for users under the age of consent (the owner's call; the game isn't made for children).</summary>
        public bool TagForUnderAgeOfConsent;
        /// <summary>AdMob's age-restricted treatment for ad requests (Unspecified unless the owner decides otherwise).</summary>
        public AdAgeRestriction AgeRestriction = AdAgeRestriction.Unspecified;
        /// <summary>"G", "PG", "T", "MA", or empty for AdMob's default. The owner sets it to suit the game's audience.</summary>
        public string MaxAdContentRating = "";
    }

    public static class AdEditionRules
    {
        /// <summary>This build's edition, fixed at compile time.</summary>
        public static AdEdition Current =>
#if PH_FREE_ADS
            AdEdition.FreeAds;
#else
            AdEdition.AdFree;
#endif

        /// <summary>True when the Google Mobile Ads adapter was compiled in (the SDK was installed and PH_ADMOB set).</summary>
        public static bool AdMobCompiledIn =>
#if PH_ADMOB
            true;
#else
            false;
#endif

        public const string FreeAdsDefine = "PH_FREE_ADS", AdMobDefine = "PH_ADMOB";
        /// <summary>The free edition's bundle / package id: the paid one's plus this, so both can be installed side by side.</summary>
        public const string FreeIdSuffix = ".free";

        // Google's sample ids, which always serve test ads (googleads-mobile-unity v11.6.0 samples/HelloWorld).
        public const string TestPublisher = "ca-app-pub-3940256099942544";
        public const string TestAndroidAppId = "ca-app-pub-3940256099942544~3347511713";
        public const string TestIosAppId = "ca-app-pub-3940256099942544~1458002511";
        public const string TestAndroidInterstitial = "ca-app-pub-3940256099942544/1033173712";
        public const string TestIosInterstitial = "ca-app-pub-3940256099942544/4411468910";

        private static readonly Regex AppIdShape = new Regex(@"^ca-app-pub-\d{16}~\d{10}$");
        private static readonly Regex UnitIdShape = new Regex(@"^ca-app-pub-\d{16}/\d{10}$");

        public static bool IsTestId(string id) => id != null && id.Trim().StartsWith(TestPublisher, System.StringComparison.Ordinal);
        public static bool IsProductionAppId(string id) => id != null && AppIdShape.IsMatch(id.Trim()) && !IsTestId(id);
        public static bool IsProductionUnitId(string id) => id != null && UnitIdShape.IsMatch(id.Trim()) && !IsTestId(id);

        /// <summary>
        /// Which ids this build may use. Ad-free, desktop and SDK-less builds: none. FreeAds development builds: Google's test
        /// ids only, whatever production config exists. FreeAds release builds: the owner's ids, only when they are real
        /// (never a test or placeholder id) and the privacy messages are published; otherwise none (fail closed).
        /// </summary>
        public static AdUnitPlan Plan(AdEdition edition, DeviceOs os, bool development, bool sdkCompiledIn, AdProductionConfig production)
        {
            if (edition != AdEdition.FreeAds) return AdUnitPlan.Off("ad-free edition");
            if (os == DeviceOs.Desktop) return AdUnitPlan.Off("ads run only on Android and iOS");
            if (!sdkCompiledIn) return AdUnitPlan.Off("Google Mobile Ads SDK not installed in this build");
            bool android = os == DeviceOs.Android;
            if (development)
                return new AdUnitPlan(true, android ? TestAndroidAppId : TestIosAppId,
                    android ? TestAndroidInterstitial : TestIosInterstitial, true, "development build: Google test ads");
            if (production == null) return AdUnitPlan.Off("no production ad configuration");
            string app = (android ? production.AndroidAppId : production.IosAppId)?.Trim() ?? "";
            string unit = (android ? production.AndroidInterstitialUnitId : production.IosInterstitialUnitId)?.Trim() ?? "";
            if (!IsProductionAppId(app)) return AdUnitPlan.Off("production app id missing, placeholder or a test id");
            if (!IsProductionUnitId(unit)) return AdUnitPlan.Off("production interstitial unit id missing, placeholder or a test id");
            if (!unit.StartsWith(app.Substring(0, app.IndexOf('~')), System.StringComparison.Ordinal))
                return AdUnitPlan.Off("interstitial unit belongs to a different AdMob account than the app id");
            if (!production.PrivacyMessagesPublished) return AdUnitPlan.Off("privacy messages not published yet");
            return new AdUnitPlan(true, app, unit, false, "production ads");
        }

        /// <summary>The scripting defines a build gets: the target's own list plus the edition's, never duplicated.</summary>
        public static string DefinesFor(string existing, AdEdition edition, bool sdkInstalled)
        {
            var parts = new System.Collections.Generic.List<string>();
            foreach (string raw in (existing ?? "").Split(';'))
            {
                string d = raw.Trim();
                if (d.Length == 0 || d == FreeAdsDefine || d == AdMobDefine || parts.Contains(d)) continue;
                parts.Add(d);
            }
            if (edition == AdEdition.FreeAds)
            {
                parts.Add(FreeAdsDefine);
                if (sdkInstalled) parts.Add(AdMobDefine);
            }
            return string.Join(";", parts);
        }
    }
}
