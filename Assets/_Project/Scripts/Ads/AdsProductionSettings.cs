namespace ProjectHollywood.Ads
{
    /// <summary>
    /// The owner's AdMob ids for release FreeAds builds. Deliberately empty: with empty or placeholder ids, release FreeAds
    /// builds show no ads at all (AdEditionRules.Plan), and development FreeAds builds always use Google's test ids instead.
    /// To go live (see MOBILE_ADS.md): create the Android and iOS apps and one interstitial unit each in the owner's AdMob
    /// account, publish the privacy messages, then fill these in and set PrivacyMessagesPublished. These ids are not
    /// secrets (they ship inside the app), but they belong to the owner's account, so nobody else should invent them.
    /// </summary>
    public static class AdsProductionSettings
    {
        public static readonly AdProductionConfig Current = new AdProductionConfig
        {
            AndroidAppId = "",
            IosAppId = "",
            AndroidInterstitialUnitId = "",
            IosInterstitialUnitId = "",
            PrivacyMessagesPublished = false,
            TagForUnderAgeOfConsent = false,
            AgeRestriction = AdAgeRestriction.Unspecified,
            MaxAdContentRating = "",
        };
    }
}
