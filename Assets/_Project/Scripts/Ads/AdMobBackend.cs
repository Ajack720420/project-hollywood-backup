// Compiled only into FreeAds builds that have the Google Mobile Ads Unity plugin installed (PH_ADMOB, set by
// MobileEditionBuilds when the plugin is present). Written against googleads-mobile-unity v11.6.0; see MOBILE_ADS.md.
#if PH_ADMOB
using System;
using GoogleMobileAds.Api;
using GoogleMobileAds.Ump.Api;
using UnityEngine;

namespace ProjectHollywood.Ads
{
    /// <summary>
    /// Every SDK callback onto Unity's main thread (AdsMainThread, drained by PostMatchAds.Update). On Android the SDKs call
    /// back on Android's own threads, and the flow, the menus and the Unity APIs they use are main-thread only. The plugin's
    /// RaiseAdEventsOnUnityMainThread switch is obsolete in v11.6.0 and wouldn't cover consent, which runs before ads start.
    /// </summary>
    internal static class SdkMainThread
    {
        public static void Run(Action action) => AdsMainThread.Queue.Post(action);
    }

    /// <summary>Google's User Messaging Platform: the consent form where the law needs one, and the privacy options form.</summary>
    public sealed class UmpConsent : IAdConsent
    {
        private readonly bool _underAgeOfConsent;

        public UmpConsent(bool underAgeOfConsent) { _underAgeOfConsent = underAgeOfConsent; }

        // Google: update every launch, then load and show the form if required. The two steps are separate so the game
        // loads and shows the form only at a safe menu (InterstitialFlow.TryPresentConsentForm), never over a session that started
        // while the update was in flight. Even when the update fails, consent from an earlier run may still allow ads,
        // which CanRequestAds answers.
        public void Refresh(Action<ConsentOutcome> done)
        {
            var request = new ConsentRequestParameters { TagForUnderAgeOfConsent = _underAgeOfConsent };
            ConsentInformation.Update(request, updateError => SdkMainThread.Run(() =>
            {
                if (updateError != null) Debug.LogWarning("[Ads] Consent info update failed: " + updateError.Message);
                done(updateError == null ? ConsentOutcome.Gathered : ConsentOutcome.Error);
            }));
        }

        public bool FormRequired
        {
            get { try { return ConsentInformation.ConsentStatus == ConsentStatus.Required; } catch (Exception) { return false; } }
        }

        // Separate load and show (ConsentForm.Load, then the instance's Show, v11.6.0), so InterstitialFlow checks the menu
        // is still safe at the moment of presentation; a form loaded after the player started a session is never shown.
        // The plugin's combined load-and-show call is not used: it presents with no last check.
        public void LoadForm(Action<IConsentFormHandle> done)
        {
            ConsentForm.Load((form, loadError) => SdkMainThread.Run(() =>
            {
                if (loadError != null) Debug.LogWarning("[Ads] Consent form load: " + loadError.Message);
                done(loadError == null && form != null ? new FormHandle(form) : null);
            }));
        }

        private sealed class FormHandle : IConsentFormHandle
        {
            private readonly ConsentForm _form;
            public FormHandle(ConsentForm form) { _form = form; }

            public void Show(Action done)
            {
                _form.Show(showError => SdkMainThread.Run(() =>
                {
                    if (showError != null) Debug.LogWarning("[Ads] Consent form: " + showError.Message);
                    done?.Invoke();
                }));
            }
        }

        public bool CanRequestAds
        {
            get { try { return ConsentInformation.CanRequestAds(); } catch (Exception) { return false; } }
        }

        public bool PrivacyOptionsRequired
        {
            get
            {
                try { return ConsentInformation.PrivacyOptionsRequirementStatus == PrivacyOptionsRequirementStatus.Required; }
                catch (Exception) { return false; }
            }
        }

        public void ShowPrivacyOptions(Action done)
        {
            ConsentForm.ShowPrivacyOptionsForm(error => SdkMainThread.Run(() =>
            {
                if (error != null) Debug.LogWarning("[Ads] Privacy options form: " + error.Message);
                done?.Invoke();
            }));
        }
    }

    /// <summary>One AdMob interstitial at a time. A load that lands after Discard is destroyed, never kept for later.</summary>
    public sealed class AdMobInterstitialBackend : IInterstitialBackend
    {
        private readonly AdProductionConfig _config;
        private InterstitialAd _ad;
        private int _generation;
        private Action _opened;
        private Action<bool, string> _closed;

        public AdMobInterstitialBackend(AdProductionConfig config) { _config = config; }

        public bool Ready => _ad != null && _ad.CanShowAd();

        public void Initialize(Action<bool> done)
        {
            // iOS: Unity's loop pauses while a full-screen ad is up (no game time, sound or input passes under it).
            MobileAds.SetiOSAppPauseOnBackground(true);
            var configuration = new RequestConfiguration();
            if (_config != null && !string.IsNullOrEmpty(_config.MaxAdContentRating))
                configuration.MaxAdContentRating = MaxAdContentRating.ToMaxAdContentRating(_config.MaxAdContentRating);
            // The owner's explicit choice (AdProductionConfig.AgeRestriction); v11.6.0 replaced the old child/under-age tags with it.
            if (_config != null && _config.AgeRestriction != AdAgeRestriction.Unspecified)
                configuration.AgeRestrictedTreatment = _config.AgeRestriction == AdAgeRestriction.Child ? AgeRestrictedTreatment.Child : AgeRestrictedTreatment.Teen;
            MobileAds.SetRequestConfiguration(configuration);
            MobileAds.Initialize(status => SdkMainThread.Run(() => done(status != null)));
        }

        public void Load(string unitId, Action<bool, string> done)
        {
            Discard();
            int generation = _generation;
            InterstitialAd.Load(unitId, new AdRequest(), (ad, error) => SdkMainThread.Run(() =>
            {
                if (generation != _generation)
                {
                    ad?.Destroy();   // stale: the flow gave up on this load
                    return;
                }
                if (error != null || ad == null)
                {
                    done(false, error != null ? error.GetMessage() : "No ad.");
                    return;
                }
                _ad = ad;
                _ad.OnAdFullScreenContentOpened += HandleOpened;
                _ad.OnAdFullScreenContentClosed += HandleClosed;
                _ad.OnAdFullScreenContentFailed += HandleFailed;
                done(true, null);
            }));
        }

        public void Show(Action opened, Action<bool, string> closed)
        {
            if (!Ready) { closed(false, "Ad not ready."); return; }
            _opened = opened; _closed = closed;
            _ad.Show();
        }

        public void Discard()
        {
            _generation++;
            _opened = null; _closed = null;
            if (_ad == null) return;
            _ad.OnAdFullScreenContentOpened -= HandleOpened;
            _ad.OnAdFullScreenContentClosed -= HandleClosed;
            _ad.OnAdFullScreenContentFailed -= HandleFailed;
            _ad.Destroy();
            _ad = null;
        }

        // The ad's events arrive on the SDK's thread; each is handed to the main thread with the generation it belongs to, so
        // one that lands after Discard (or after the next load) is dropped there.
        private void HandleOpened()
        {
            int generation = _generation;
            SdkMainThread.Run(() => { if (generation == _generation) _opened?.Invoke(); });
        }

        private void HandleClosed()
        {
            int generation = _generation;
            SdkMainThread.Run(() =>
            {
                if (generation != _generation) return;
                var closed = _closed; _closed = null;
                closed?.Invoke(true, null);
            });
        }

        private void HandleFailed(AdError error)
        {
            int generation = _generation;
            string message = error != null ? error.GetMessage() : "Show failed.";
            SdkMainThread.Run(() =>
            {
                if (generation != _generation) return;
                var closed = _closed; _closed = null;
                closed?.Invoke(false, message);
            });
        }
    }
}
#endif
