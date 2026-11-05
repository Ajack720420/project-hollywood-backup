using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using NUnit.Framework;
using ProjectHollywood.Ads;
using ProjectHollywood.Platform;

namespace ProjectHollywood.Headless.Tests
{
    /// <summary>
    /// The free, ad-supported mobile edition: which builds may show ads and with which ids (AdEditionRules), when a
    /// between-match opportunity exists and is used (AdOpportunityLedger), and the interstitial flow's guarantee that the
    /// game always carries on exactly once (InterstitialFlow), driven by deterministic fakes. No SDK or network is used;
    /// a real AdMob load, show and consent form need a device (MOBILE_ADS.md).
    /// </summary>
    public sealed class MobileAdsTests
    {
        private static string Root([CallerFilePath] string here = "") =>
            Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here), "..", "..", ".."));
        private static string Read(string relative) => File.ReadAllText(Path.Combine(Root(), relative));

        private static AdProductionConfig RealConfig() => new AdProductionConfig
        {
            AndroidAppId = "ca-app-pub-1234567890123456~1111111111",
            IosAppId = "ca-app-pub-1234567890123456~2222222222",
            AndroidInterstitialUnitId = "ca-app-pub-1234567890123456/3333333333",
            IosInterstitialUnitId = "ca-app-pub-1234567890123456/4444444444",
            PrivacyMessagesPublished = true,
        };

        // ================================================================== editions and ids

        [Test]
        public void ThisHarnessIsAnAdFreeBuildWithoutTheSdk()
        {
            Assert.AreEqual(AdEdition.AdFree, AdEditionRules.Current, "no build gets PH_FREE_ADS unless MobileEditionBuilds sets it");
            Assert.IsFalse(AdEditionRules.AdMobCompiledIn);
        }

        [Test]
        public void AdFreeBuildsNeverPlanAds([Values(DeviceOs.Android, DeviceOs.Ios, DeviceOs.Desktop)] DeviceOs os, [Values] bool development)
        {
            var plan = AdEditionRules.Plan(AdEdition.AdFree, os, development, true, RealConfig());
            Assert.IsFalse(plan.Enabled);
            Assert.AreEqual("", plan.InterstitialUnitId);
        }

        [Test]
        public void DesktopAndSdkLessFreeBuildsShowNothing()
        {
            Assert.IsFalse(AdEditionRules.Plan(AdEdition.FreeAds, DeviceOs.Desktop, true, true, RealConfig()).Enabled);
            var noSdk = AdEditionRules.Plan(AdEdition.FreeAds, DeviceOs.Android, true, false, RealConfig());
            Assert.IsFalse(noSdk.Enabled);
            StringAssert.Contains("not installed", noSdk.Reason);
        }

        [Test]
        public void DevelopmentFreeBuildsUseGoogleTestIdsOnlyEvenWithRealConfig()
        {
            var android = AdEditionRules.Plan(AdEdition.FreeAds, DeviceOs.Android, true, true, RealConfig());
            var ios = AdEditionRules.Plan(AdEdition.FreeAds, DeviceOs.Ios, true, true, RealConfig());
            Assert.IsTrue(android.Enabled && android.UsesTestIds && ios.Enabled && ios.UsesTestIds);
            Assert.AreEqual(AdEditionRules.TestAndroidAppId, android.AppId);
            Assert.AreEqual(AdEditionRules.TestAndroidInterstitial, android.InterstitialUnitId);
            Assert.AreEqual(AdEditionRules.TestIosAppId, ios.AppId);
            Assert.AreEqual(AdEditionRules.TestIosInterstitial, ios.InterstitialUnitId);
            foreach (var id in new[] { android.AppId, android.InterstitialUnitId, ios.AppId, ios.InterstitialUnitId })
                Assert.IsTrue(AdEditionRules.IsTestId(id));
        }

        [Test]
        public void ReleaseFreeBuildsFailClosedOnMissingPlaceholderOrTestIds()
        {
            Assert.IsFalse(AdEditionRules.Plan(AdEdition.FreeAds, DeviceOs.Android, false, true, null).Enabled);
            Assert.IsFalse(AdEditionRules.Plan(AdEdition.FreeAds, DeviceOs.Ios, false, true, new AdProductionConfig()).Enabled);
            foreach (string bad in new[] { "", "REPLACE_ME", "ca-app-pub-XXXXXXXXXXXXXXXX~YYYYYYYYYY", AdEditionRules.TestAndroidAppId })
            {
                var config = RealConfig(); config.AndroidAppId = bad;
                Assert.IsFalse(AdEditionRules.Plan(AdEdition.FreeAds, DeviceOs.Android, false, true, config).Enabled, bad);
            }
            var testUnit = RealConfig(); testUnit.IosInterstitialUnitId = AdEditionRules.TestIosInterstitial;
            Assert.IsFalse(AdEditionRules.Plan(AdEdition.FreeAds, DeviceOs.Ios, false, true, testUnit).Enabled, "test unit in a release build");
            var otherAccount = RealConfig(); otherAccount.AndroidInterstitialUnitId = "ca-app-pub-9999999999999999/3333333333";
            Assert.IsFalse(AdEditionRules.Plan(AdEdition.FreeAds, DeviceOs.Android, false, true, otherAccount).Enabled);
            var noPrivacy = RealConfig(); noPrivacy.PrivacyMessagesPublished = false;
            StringAssert.Contains("privacy", AdEditionRules.Plan(AdEdition.FreeAds, DeviceOs.Android, false, true, noPrivacy).Reason);
        }

        [Test]
        public void ReleaseFreeBuildsUseTheOwnersIdsOnceComplete()
        {
            var plan = AdEditionRules.Plan(AdEdition.FreeAds, DeviceOs.Ios, false, true, RealConfig());
            Assert.IsTrue(plan.Enabled);
            Assert.IsFalse(plan.UsesTestIds);
            Assert.AreEqual("ca-app-pub-1234567890123456/4444444444", plan.InterstitialUnitId);
        }

        [Test]
        public void TheCommittedProductionSettingsAreEmptySoReleaseShowsNoAds()
        {
            foreach (var os in new[] { DeviceOs.Android, DeviceOs.Ios })
                Assert.IsFalse(AdEditionRules.Plan(AdEdition.FreeAds, os, false, true, AdsProductionSettings.Current).Enabled);
            Assert.IsFalse(AdsProductionSettings.Current.PrivacyMessagesPublished);
        }

        [Test]
        public void EditionDefinesAreAddedAndRemovedCleanly()
        {
            Assert.AreEqual("A;B;PH_FREE_ADS;PH_ADMOB", AdEditionRules.DefinesFor("A;B", AdEdition.FreeAds, true));
            Assert.AreEqual("A;PH_FREE_ADS", AdEditionRules.DefinesFor("A;PH_ADMOB", AdEdition.FreeAds, false), "no SDK, no adapter define");
            Assert.AreEqual("A;B", AdEditionRules.DefinesFor("A;PH_FREE_ADS;B;PH_ADMOB;A", AdEdition.AdFree, true));
            Assert.AreEqual("", AdEditionRules.DefinesFor(null, AdEdition.AdFree, false));
        }

        // ================================================================== one opportunity per completed match

        private static AdCadence Cadence() => new AdCadence { MinMatchSeconds = 120, MatchesPerAd = 1, CooldownSeconds = 0, MaxPerSession = 100, MenuArrivalSeconds = 30 };

        [Test]
        public void ACompletedMatchEarnsOneOpportunityUsedOnce()
        {
            var ledger = new AdOpportunityLedger(Cadence());
            Assert.AreEqual(AdSkip.None, ledger.RecordCompletedMatch(1, 300, false, true));
            Assert.AreEqual(AdSkip.Stale, ledger.RecordCompletedMatch(1, 300, false, true), "a repeated result for the same match");
            Assert.AreEqual(AdSkip.None, ledger.TryConsume(AdMoment.SoloPlayAgain, 10, 0, out long token));
            Assert.AreEqual(1, token);
            Assert.AreEqual(AdSkip.NoOpportunity, ledger.TryConsume(AdMoment.SoloPlayAgain, 11, 0, out _), "a second tap");
            Assert.AreEqual(AdSkip.Stale, ledger.RecordCompletedMatch(1, 300, false, true), "the same match can't come back");
            Assert.AreEqual(AdSkip.NoOpportunity, ledger.TryConsume(AdMoment.SoloPlayAgain, 12, 0, out _));
        }

        [Test]
        public void ShortMatchesHangoutsAndCadenceEarnNothing()
        {
            var cadence = Cadence(); cadence.MatchesPerAd = 2;
            var ledger = new AdOpportunityLedger(cadence);
            Assert.AreEqual(AdSkip.TooShort, ledger.RecordCompletedMatch(1, 45, false, true));
            Assert.AreEqual(AdSkip.Hangout, ledger.RecordCompletedMatch(2, 900, true, false));
            Assert.AreEqual(AdSkip.Cadence, ledger.RecordCompletedMatch(3, 300, false, true), "first qualifying of every two");
            Assert.IsFalse(ledger.HasPending);
            Assert.AreEqual(AdSkip.None, ledger.RecordCompletedMatch(4, 300, false, true));
        }

        [Test]
        public void CooldownAndSessionCapStopRapidMatchesFromSpamming()
        {
            var cadence = Cadence(); cadence.CooldownSeconds = 240; cadence.MaxPerSession = 2;
            var ledger = new AdOpportunityLedger(cadence);
            ledger.RecordCompletedMatch(1, 300, false, true);
            Assert.AreEqual(AdSkip.None, ledger.TryConsume(AdMoment.SoloPlayAgain, 1000, 0, out _));
            ledger.AdShown(1000);
            ledger.RecordCompletedMatch(2, 300, false, true);
            Assert.AreEqual(AdSkip.Cooldown, ledger.TryConsume(AdMoment.SoloPlayAgain, 1100, 0, out _));
            Assert.IsFalse(ledger.HasPending, "a skipped opportunity isn't saved for later");
            ledger.RecordCompletedMatch(3, 300, false, true);
            Assert.AreEqual(AdSkip.None, ledger.TryConsume(AdMoment.SoloPlayAgain, 1300, 0, out _));
            ledger.AdShown(1300);
            ledger.RecordCompletedMatch(4, 300, false, true);
            Assert.AreEqual(AdSkip.SessionCap, ledger.TryConsume(AdMoment.SoloPlayAgain, 9000, 0, out _));
        }

        [Test]
        public void NoFillDoesNotCountAgainstTheCapOrCooldown()
        {
            var cadence = Cadence(); cadence.CooldownSeconds = 240;
            var ledger = new AdOpportunityLedger(cadence);
            ledger.RecordCompletedMatch(1, 300, false, true);
            ledger.TryConsume(AdMoment.SoloPlayAgain, 1000, 0, out _);   // consumed, but the ad never opened (no AdShown)
            ledger.RecordCompletedMatch(2, 300, false, true);
            Assert.AreEqual(AdSkip.None, ledger.TryConsume(AdMoment.SoloPlayAgain, 1010, 0, out _));
            Assert.AreEqual(0, ledger.ShownThisSession);
        }

        // ================================================================== multiplayer safety

        [Test]
        public void OnlineResultsNeverShowAnAdForHostOrClient()
        {
            var ledger = new AdOpportunityLedger(Cadence());
            ledger.RecordCompletedMatch(1, 300, false, false);
            Assert.AreEqual(AdSkip.OnlineMatch, ledger.TryConsume(AdMoment.OnlineResults, 1, 3, out _));
            Assert.AreEqual(AdSkip.OnlineMatch, ledger.TryConsume(AdMoment.SoloPlayAgain, 1, 0, out _), "an online match's PLAY REMATCH");
            Assert.IsTrue(ledger.HasPending, "still usable at the menu after leaving");
        }

        [Test]
        public void ASoloMatchWithAPeerAttachedShowsNothing()
        {
            var ledger = new AdOpportunityLedger(Cadence());
            ledger.RecordCompletedMatch(1, 300, false, true);
            Assert.AreEqual(AdSkip.PeersConnected, ledger.TryConsume(AdMoment.SoloPlayAgain, 1, 1, out _));
        }

        [Test]
        public void LeavingResultsShowsAtTheMenuOnce()
        {
            var ledger = new AdOpportunityLedger(Cadence());
            ledger.RecordCompletedMatch(7, 300, false, false);
            Assert.AreEqual(AdSkip.NoOpportunity, ledger.TryConsume(AdMoment.MenuAfterLeavingResults, 5, 0, out _), "menu without leaving results");
            ledger.LeftResultsVoluntarily(10);
            Assert.AreEqual(AdSkip.None, ledger.TryConsume(AdMoment.MenuAfterLeavingResults, 14, 0, out long token));
            Assert.AreEqual(7, token);
            Assert.AreEqual(AdSkip.NoOpportunity, ledger.TryConsume(AdMoment.MenuAfterLeavingResults, 15, 0, out _));
        }

        [Test]
        public void AGuestsSlowLeaveStillGetsItsMenuAd()
        {
            // Bug fixed in the sweep: a guest's menu loads as soon as its connection closes, but leaving the internet session
            // (a round trip to the lobby service) can keep SessionController busy for seconds. The menu used to look once at
            // +0.75 s, see "busy" and drop the opportunity; it now waits for an idle menu inside MenuArrivalSeconds.
            var ledger = new AdOpportunityLedger(Cadence());
            ledger.RecordCompletedMatch(3, 300, false, false);
            ledger.LeftResultsVoluntarily(100);
            Assert.IsTrue(ledger.AwaitingMenu(100.75), "worth waiting while the leave finishes");
            Assert.IsTrue(ledger.AwaitingMenu(104));
            Assert.AreEqual(AdSkip.None, ledger.TryConsume(AdMoment.MenuAfterLeavingResults, 104.2, 0, out long token), "idle 4 s later: shown");
            Assert.AreEqual(3, token);
            Assert.IsFalse(ledger.AwaitingMenu(104.3), "consumed: nothing left to wait for");
        }

        [Test]
        public void TheMenuWaitIsBoundedAndCancelledByAnythingElse()
        {
            var ledger = new AdOpportunityLedger(Cadence());
            Assert.IsFalse(ledger.AwaitingMenu(0), "nothing pending");
            ledger.RecordCompletedMatch(1, 300, false, false);
            Assert.IsFalse(ledger.AwaitingMenu(0), "results not left yet");
            ledger.LeftResultsVoluntarily(10);
            Assert.IsFalse(ledger.AwaitingMenu(10 + Cadence().MenuArrivalSeconds + 1), "past the window");
            ledger.ReachedMenuOtherwise();
            Assert.IsFalse(ledger.AwaitingMenu(11));
            ledger.RecordCompletedMatch(2, 300, false, false);
            ledger.LeftResultsVoluntarily(20);
            ledger.GameplayResumed();
            Assert.IsFalse(ledger.AwaitingMenu(21), "a new match started instead");
        }

        [Test]
        public void DisconnectsAndHostEndingTheSessionShowNothing()
        {
            var ledger = new AdOpportunityLedger(Cadence());
            ledger.RecordCompletedMatch(1, 300, false, false);
            ledger.ReachedMenuOtherwise();   // host left / connection lost: the menu came up without RETURN TO MAIN MENU
            Assert.AreEqual(AdSkip.NoOpportunity, ledger.TryConsume(AdMoment.MenuAfterLeavingResults, 2, 0, out _));
        }

        [Test]
        public void ASlowMenuArrivalIsDropped()
        {
            var ledger = new AdOpportunityLedger(Cadence());
            ledger.RecordCompletedMatch(1, 300, false, false);
            ledger.LeftResultsVoluntarily(10);
            Assert.AreEqual(AdSkip.Stale, ledger.TryConsume(AdMoment.MenuAfterLeavingResults, 100, 0, out _));
            Assert.IsFalse(ledger.HasPending);
        }

        [Test]
        public void ARematchRaceDropsTheOpportunity()
        {
            // A client is on results; the host starts the rematch countdown before they leave. Their old opportunity must
            // not surface later (no delayed ad after play resumed), even if they then leave to the menu.
            var ledger = new AdOpportunityLedger(Cadence());
            ledger.RecordCompletedMatch(1, 300, false, false);
            ledger.GameplayResumed();
            ledger.LeftResultsVoluntarily(5);
            Assert.AreEqual(AdSkip.NoOpportunity, ledger.TryConsume(AdMoment.MenuAfterLeavingResults, 6, 0, out _));
            Assert.AreEqual(AdSkip.NoOpportunity, ledger.TryConsume(AdMoment.SoloPlayAgain, 6, 0, out _));
        }

        [Test]
        public void AdsAreLocalUiOnly()
        {
            // No RPC, network variable or server rule may depend on an ad; the only networking touch is a local call after
            // this player's own result was recorded (inside a client-side RPC body, adding nothing to the protocol).
            foreach (string file in Directory.GetFiles(Path.Combine(Root(), "Assets/_Project/Scripts/Ads"), "*.cs"))
            {
                string text = File.ReadAllText(file);
                StringAssert.DoesNotContain("[Rpc", text, file);
                StringAssert.DoesNotContain("NetworkVariable", text, file);
                StringAssert.DoesNotContain("ServerRpc", text, file);
                StringAssert.DoesNotContain("SoloMatch.SetPaused", text, file);
                StringAssert.DoesNotContain("DisconnectClient", text, file);
                StringAssert.DoesNotContain("Time.timeScale", text, file);
            }
            // Only these local calls, none of which sends anything.
            var referencing = new System.Collections.Generic.List<string>();
            foreach (string file in Directory.GetFiles(Path.Combine(Root(), "Assets/_Project/Scripts/Networking"), "*.cs"))
            {
                string text = File.ReadAllText(file);
                if (!text.Contains("ProjectHollywood.Ads")) continue;
                referencing.Add(Path.GetFileName(file));
                // Progression: the result hook. Recovery: refusing to start beneath native UI, and cancelling pending ads.
                Assert.AreEqual(file.EndsWith("SessionController.Recovery.cs") ? 2 : 1, Regex.Matches(text, @"ProjectHollywood\.Ads\.").Count, file);
            }
            referencing.Sort(StringComparer.Ordinal);
            CollectionAssert.AreEqual(new[] { "MatchStateNetwork.Progression.cs", "SessionController.Recovery.cs" }, referencing);
            StringAssert.Contains("ProjectHollywood.Ads.PostMatchAds.SessionStarting();", Read("Assets/_Project/Scripts/Networking/SessionController.Recovery.cs"));
            string progression = Read("Assets/_Project/Scripts/Networking/MatchStateNetwork.Progression.cs");
            Assert.Less(progression.IndexOf("PlayerProgress.RecordMatch(summary);", StringComparison.Ordinal),
                progression.IndexOf("PostMatchAds.ResultRecorded();", StringComparison.Ordinal), "after progression is recorded");
        }

        [Test]
        public void ResultsButtonsAndThePauseMenuAreWired()
        {
            string results = Read("Assets/_Project/Scripts/UI/GameplayHudUI.Results.cs");
            StringAssert.Contains("PostMatchAds.PlayAgain(() => MatchStateNetwork.Instance?.RequestRematchServerRpc())", results);
            StringAssert.Contains("PostMatchAds.LeavingResults(); SessionController.Instance?.LeaveSessionAndReturnToMenu();", results);
            StringAssert.Contains("&& !ProjectHollywood.Ads.PostMatchAds.Busy", results);
            Assert.AreEqual(2, Regex.Matches(Read("Assets/_Project/Scripts/UI/PlayerMenuUI.cs"), @"PostMatchAds\.Showing\) return;").Count,
                "the pause menu stays shut behind an ad on focus loss and on app pause");
            string glue = Read("Assets/_Project/Scripts/Ads/PostMatchAds.cs");
            StringAssert.Contains("if (!plan.Enabled) return false;", glue, "a build with no ad plan never installs (ad-free never initialises)");
        }

        // ================================================================== the interstitial flow

        private sealed class Rig
        {
            public double Now;
            public readonly FakeAdConsent Consent = new FakeAdConsent();
            public readonly FakeInterstitialBackend Backend = new FakeInterstitialBackend();
            public readonly RecordingAdPresentation Presentation = new RecordingAdPresentation();
            public readonly AdCadence Cadence = new AdCadence { LoadTimeoutSeconds = 6, MaxLoadAttempts = 2, MaxShowSeconds = 150 };
            public InterstitialFlow Flow;
            public int Continued, OpenedCount;

            public Rig()
            {
                Flow = new InterstitialFlow(Consent, Backend, Presentation, Cadence, () => Now, "unit");
                Flow.Opened += () => OpenedCount++;
            }

            public void Continue() => Continued++;
            public void Advance(double seconds) { Now += seconds; Flow.Tick(); }
        }

        [Test]
        public void AFilledAdShowsThenTheGameCarriesOnOnce()
        {
            var rig = new Rig();
            Assert.IsTrue(rig.Flow.Run(rig.Continue));
            Assert.AreEqual(1, rig.Continued);
            Assert.AreEqual(1, rig.OpenedCount);
            Assert.AreEqual(FlowEnd.Shown, rig.Flow.LastEnd);
            Assert.AreEqual(1, rig.Presentation.Covered);
            Assert.AreEqual(1, rig.Presentation.Restored, "audio and input come back exactly once");
            Assert.AreEqual("unit", rig.Backend.LastUnit);
            Assert.IsFalse(rig.Flow.Busy);
        }

        [Test]
        public void NoConsentMeansNoRequestAndTheGameCarriesOn()
        {
            var rig = new Rig();
            rig.Consent.Allow = false;
            rig.Flow.Run(rig.Continue);
            Assert.AreEqual(1, rig.Continued);
            Assert.AreEqual(FlowEnd.NoConsent, rig.Flow.LastEnd);
            Assert.AreEqual(0, rig.Backend.InitCalls + rig.Backend.LoadCalls + rig.Backend.ShowCalls, "nothing initialised or requested");
            Assert.AreEqual(0, rig.Presentation.Covered);
        }

        [Test]
        public void UnresolvedConsentTimesOutAndALateAnswerChangesNothing()
        {
            var rig = new Rig();
            rig.Consent.Respond = false;
            rig.Flow.Run(rig.Continue);
            rig.Advance(5.9);
            Assert.AreEqual(0, rig.Continued);
            rig.Advance(0.2);
            Assert.AreEqual(1, rig.Continued);
            Assert.AreEqual(FlowEnd.Timeout, rig.Flow.LastEnd);
            rig.Consent.Complete();
            rig.Consent.Complete();
            rig.Advance(10);
            Assert.AreEqual(1, rig.Continued);
            Assert.AreEqual(0, rig.Backend.LoadCalls, "a stale consent answer doesn't start a load");
        }

        [Test]
        public void ConsentIsAskedLiveNotCached()
        {
            var rig = new Rig();
            rig.Flow.GatherConsent();
            rig.Flow.Prepare();
            Assert.IsTrue(rig.Backend.Ready);
            rig.Consent.Allow = false;   // the player withdrew consent in the privacy options form
            rig.Flow.Run(rig.Continue);
            Assert.AreEqual(1, rig.Continued);
            Assert.AreEqual(0, rig.Backend.ShowCalls);
            Assert.AreEqual(1, rig.Consent.GatherCalls, "gathered once per run of the app");
        }

        [Test]
        public void OfflineAndNoFillRetryABoundedNumberOfTimes([Values(FakeLoad.NoFill, FakeLoad.Offline)] FakeLoad failure)
        {
            var rig = new Rig();
            for (int i = 0; i < 5; i++) rig.Backend.Loads.Enqueue(failure);
            rig.Flow.Run(rig.Continue);
            Assert.AreEqual(2, rig.Backend.LoadCalls, "MaxLoadAttempts");
            Assert.AreEqual(1, rig.Continued);
            Assert.AreEqual(FlowEnd.LoadFailed, rig.Flow.LastEnd);
            Assert.AreEqual(0, rig.Presentation.Covered);
        }

        [Test]
        public void ARetryCanStillFill()
        {
            var rig = new Rig();
            rig.Backend.Loads.Enqueue(FakeLoad.NoFill);
            rig.Flow.Run(rig.Continue);
            Assert.AreEqual(FlowEnd.Shown, rig.Flow.LastEnd);
            Assert.AreEqual(1, rig.Continued);
        }

        [Test]
        public void InitialisationFailureCarriesOn()
        {
            var rig = new Rig();
            rig.Backend.InitOk = false;
            rig.Flow.Run(rig.Continue);
            Assert.AreEqual(FlowEnd.InitFailed, rig.Flow.LastEnd);
            Assert.AreEqual(1, rig.Continued);
            Assert.AreEqual(0, rig.Backend.LoadCalls);
        }

        [Test]
        public void InitialisationThatNeverAnswersTimesOut()
        {
            var rig = new Rig();
            rig.Backend.InitResponds = false;
            rig.Flow.Run(rig.Continue);
            rig.Advance(7);
            Assert.AreEqual(FlowEnd.Timeout, rig.Flow.LastEnd);
            rig.Backend.CompleteInit(true);
            Assert.AreEqual(1, rig.Continued);
            Assert.AreEqual(0, rig.Backend.LoadCalls, "a late init doesn't start a load");
        }

        [Test]
        public void ALoadTimeoutIgnoresTheLateAdAndNeverShowsItLater()
        {
            var rig = new Rig();
            rig.Backend.Loads.Enqueue(FakeLoad.Hold);
            rig.Flow.Run(rig.Continue);
            rig.Advance(6.5);
            Assert.AreEqual(1, rig.Continued);
            Assert.AreEqual(FlowEnd.Timeout, rig.Flow.LastEnd);
            rig.Backend.CompleteLoad(true);   // the network finally answers
            Assert.IsFalse(rig.Backend.Ready, "a stale ad is thrown away");
            Assert.AreEqual(0, rig.Backend.ShowCalls);
            Assert.AreEqual(0, rig.Presentation.Covered, "no delayed ad after the player moved on");
        }

        [Test]
        public void AStaleLoadAnswerCantHijackTheNextTransition()
        {
            var rig = new Rig();
            rig.Backend.Loads.Enqueue(FakeLoad.Hold);
            rig.Backend.Loads.Enqueue(FakeLoad.Hold);
            int second = 0;
            rig.Flow.Run(rig.Continue);
            rig.Advance(7);                       // first transition times out and carries on
            Assert.AreEqual(1, rig.Continued);
            rig.Flow.Run(() => second++);         // the next one starts its own load
            rig.Backend.CompleteLoad(true, 0);    // the first load's answer arrives now
            Assert.AreEqual(0, second, "the stale answer is ignored");
            Assert.AreEqual(0, rig.Backend.ShowCalls);
            rig.Backend.CompleteLoad(true, 0);    // the current load's answer
            Assert.AreEqual(1, second);
            Assert.AreEqual(FlowEnd.Shown, rig.Flow.LastEnd);
        }

        [Test]
        public void AShowFailureRestoresAndCarriesOn()
        {
            var rig = new Rig();
            rig.Backend.ShowResult = FakeShow.Fail;
            rig.Flow.Run(rig.Continue);
            Assert.AreEqual(FlowEnd.ShowFailed, rig.Flow.LastEnd);
            Assert.AreEqual(1, rig.Continued);
            Assert.AreEqual(rig.Presentation.Covered, rig.Presentation.Restored);
            Assert.AreEqual(0, rig.OpenedCount, "a failed show doesn't count as shown");
        }

        [Test]
        public void AnAdThatNeverClosesIsTakenBackAndLateOrRepeatedCallbacksAreIgnored()
        {
            var rig = new Rig();
            rig.Backend.ShowResult = FakeShow.OpenAndHold;
            rig.Flow.Run(rig.Continue);
            Assert.IsTrue(rig.Flow.Showing);
            rig.Backend.RepeatOpened();
            Assert.AreEqual(1, rig.OpenedCount, "a duplicate opened callback counts once");
            Assert.IsFalse(rig.Flow.Run(rig.Continue), "no second flow under the ad");
            rig.Advance(149);
            Assert.AreEqual(0, rig.Continued);
            rig.Advance(2);
            Assert.AreEqual(1, rig.Continued);
            Assert.AreEqual(FlowEnd.Timeout, rig.Flow.LastEnd);
            Assert.AreEqual(1, rig.Presentation.Restored);
            rig.Backend.CompleteShow(true);
            rig.Backend.CompleteShow(true);
            Assert.AreEqual(1, rig.Continued, "late and duplicate close callbacks don't continue twice");
            Assert.AreEqual(1, rig.Presentation.Restored);
        }

        [Test]
        public void ADoubleTapRunsTheTransitionOnce()
        {
            var rig = new Rig();
            rig.Backend.Loads.Enqueue(FakeLoad.Hold);
            int second = 0;
            Assert.IsTrue(rig.Flow.Run(rig.Continue));
            Assert.IsFalse(rig.Flow.Run(() => second++));
            rig.Backend.CompleteLoad(true);
            Assert.AreEqual(1, rig.Continued);
            Assert.AreEqual(0, second);
        }

        [Test]
        public void AbandoningDropsTheContinuationAndRestores()
        {
            var rig = new Rig();
            rig.Backend.ShowResult = FakeShow.OpenAndHold;
            int ended = 0;
            rig.Flow.Ended += _ => ended++;
            rig.Flow.Run(rig.Continue);
            rig.Flow.Abandon();   // a disconnect or scene change while the ad is up
            Assert.AreEqual(0, rig.Continued);
            Assert.AreEqual(1, rig.Presentation.Restored);
            Assert.AreEqual(1, ended);
            rig.Backend.CompleteShow(true);
            Assert.AreEqual(0, rig.Continued);
            Assert.IsFalse(rig.Flow.Busy);
            Assert.IsTrue(rig.Flow.Run(rig.Continue), "usable again afterwards");
        }

        [Test]
        public void AbandoningABackgroundPreloadReportsNoRun()
        {
            var rig = new Rig();
            rig.Backend.Loads.Enqueue(FakeLoad.Hold);
            int ended = 0;
            rig.Flow.Ended += _ => ended++;
            rig.Flow.GatherConsent();
            rig.Flow.Prepare();
            rig.Flow.Abandon();
            Assert.AreEqual(0, ended);
            rig.Backend.CompleteLoad(true);
            Assert.IsFalse(rig.Backend.Ready);
        }

        [Test]
        public void PreparedAdsShowWithoutWaiting()
        {
            var rig = new Rig();
            rig.Flow.GatherConsent();
            rig.Flow.Prepare();
            Assert.AreEqual(1, rig.Backend.LoadCalls);
            rig.Flow.Run(rig.Continue);
            Assert.AreEqual(1, rig.Backend.LoadCalls, "used the preloaded ad");
            Assert.AreEqual(FlowEnd.Shown, rig.Flow.LastEnd);
        }

        [Test]
        public void ARunJoinsAPreloadStillInFlight()
        {
            var rig = new Rig();
            rig.Backend.Loads.Enqueue(FakeLoad.Hold);
            rig.Flow.GatherConsent();
            rig.Flow.Prepare();
            rig.Flow.Run(rig.Continue);
            Assert.AreEqual(0, rig.Continued);
            rig.Backend.CompleteLoad(true);
            Assert.AreEqual(1, rig.Continued);
            Assert.AreEqual(1, rig.Backend.LoadCalls);
        }

        // ------------------------------------------------------------------ review follow-up: native UI only when safe

        [Test]
        public void ALoadThatFinishesAfterThePlayerStartsHostingNeverShows()
        {
            // RETURN TO MAIN MENU queued an ad; while it loads (up to LoadTimeoutSeconds) the menu stays usable and the
            // player presses HOST. The late fill must not put a native ad over the new live host.
            var rig = new Rig();
            rig.Backend.Loads.Enqueue(FakeLoad.Hold);
            bool sessionLive = false;
            Assert.IsTrue(rig.Flow.Run(rig.Continue, () => !sessionLive));
            sessionLive = true;                    // HOST / JOIN / SOLO started before any phase or scene change
            rig.Backend.CompleteLoad(true);        // the network answers with an ad
            Assert.AreEqual(0, rig.Backend.ShowCalls, "no ad over the new session");
            Assert.AreEqual(0, rig.Presentation.Covered);
            Assert.IsFalse(rig.Backend.Ready, "the late ad is thrown away, not kept for later");
            Assert.AreEqual(FlowEnd.NotEligible, rig.Flow.LastEnd);
            Assert.AreEqual(1, rig.Continued);
            rig.Advance(30);
            Assert.AreEqual(0, rig.Backend.ShowCalls);
        }

        [Test]
        public void LosingEligibilityWhileWaitingEndsTheRunOnTheNextTick()
        {
            var rig = new Rig();
            rig.Backend.Loads.Enqueue(FakeLoad.Hold);
            bool safe = true;
            rig.Flow.Run(rig.Continue, () => safe);
            safe = false;
            rig.Advance(0.016);
            Assert.AreEqual(1, rig.Continued, "released at once, not after the 6 s load timeout");
            Assert.AreEqual(FlowEnd.NotEligible, rig.Flow.LastEnd);
            Assert.IsFalse(rig.Flow.Busy);
            rig.Backend.CompleteLoad(true);
            Assert.AreEqual(0, rig.Backend.ShowCalls);
        }

        [Test]
        public void TheEligibilityCheckIsTheLastStepBeforeShowEvenWithAPreloadedAd()
        {
            var rig = new Rig();
            rig.Flow.GatherConsent();
            rig.Flow.Prepare();
            Assert.IsTrue(rig.Backend.Ready);
            int asks = 0;
            rig.Flow.Run(rig.Continue, () => ++asks < 2);   // safe when asked at Run, not when asked right before Show
            Assert.AreEqual(0, rig.Backend.ShowCalls);
            Assert.AreEqual(FlowEnd.NotEligible, rig.Flow.LastEnd);
            Assert.AreEqual(1, rig.Continued);
        }

        [Test]
        public void ASessionStartingAbandonsAPendingMenuAd()
        {
            var rig = new Rig();
            rig.Backend.Loads.Enqueue(FakeLoad.Hold);
            rig.Flow.Run(rig.Continue, () => true);
            rig.Flow.Abandon();                    // PostMatchAds.SessionStarting from SessionController.BeginSessionOperation
            rig.Backend.CompleteLoad(true);
            Assert.AreEqual(0, rig.Backend.ShowCalls);
            Assert.AreEqual(0, rig.Continued, "the menu transition was cancelled; the new session carries on by itself");
            Assert.IsFalse(rig.Flow.Busy);
        }

        [Test]
        public void IneligibleAtTheStartOrAThrowingCheckMeansNoRequestAtAll()
        {
            var rig = new Rig();
            rig.Flow.Run(rig.Continue, () => false);
            Assert.AreEqual(1, rig.Continued);
            Assert.AreEqual(0, rig.Backend.LoadCalls + rig.Backend.InitCalls);
            rig.Flow.Run(rig.Continue, () => throw new InvalidOperationException("scene gone"));
            Assert.AreEqual(2, rig.Continued);
            Assert.AreEqual(FlowEnd.NotEligible, rig.Flow.LastEnd);
            Assert.AreEqual(0, rig.Backend.ShowCalls);
        }

        private static InterstitialFlow ConsentFlow(Rig rig, Func<bool> formAllowed) =>
            new InterstitialFlow(rig.Consent, rig.Backend, rig.Presentation, rig.Cadence, () => rig.Now, "unit", formAllowed);

        [Test]
        public void ALateConsentAnswerAfterASessionStartedNeverShowsTheForm()
        {
            var rig = new Rig();
            rig.Consent.Respond = false; rig.Consent.NeedsForm = true;
            bool menuIdle = true;
            var flow = ConsentFlow(rig, () => menuIdle);
            flow.GatherConsent();                  // start-up: Update in flight, no UI
            menuIdle = false;                      // the player hosts before UMP answers
            rig.Consent.Complete();                // the late answer: a form is required
            Assert.AreEqual(0, rig.Consent.FormsShown, "no consent form over a live session");
            Assert.IsFalse(flow.NativeConsentUiUp);
            flow.TryPresentConsentForm();
            Assert.AreEqual(0, rig.Consent.FormsShown, "still not while the session runs");
            menuIdle = true;                       // back at an idle main menu
            flow.TryPresentConsentForm();
            Assert.AreEqual(1, rig.Consent.FormsShown);
            flow.TryPresentConsentForm();
            Assert.AreEqual(1, rig.Consent.FormsShown, "shown once");
        }

        [Test]
        public void WithoutASafeMenuPredicateTheFormNeverAppears()
        {
            var rig = new Rig();
            rig.Consent.NeedsForm = true;
            rig.Flow.GatherConsent();
            rig.Flow.TryPresentConsentForm();
            Assert.AreEqual(0, rig.Consent.FormsShown);
        }

        [Test]
        public void ConsentThatNeverAnswersStaysOnTheNoAdPathWithoutBlockingPlay()
        {
            var rig = new Rig();
            rig.Consent.Respond = false;
            rig.Consent.Allow = false;            // a fresh install: nothing allows ads yet
            rig.Flow.GatherConsent();
            rig.Advance(rig.Cadence.ConsentTimeoutSeconds + 1);   // the start-up refresh times out
            rig.Flow.Run(rig.Continue);
            rig.Advance(rig.Cadence.LoadTimeoutSeconds + 1);
            Assert.AreEqual(1, rig.Continued, "the transition carried on");
            Assert.AreEqual(0, rig.Backend.LoadCalls + rig.Backend.InitCalls, "nothing requested without consent");
            for (int i = 0; i < 6; i++) { rig.Flow.Run(rig.Continue); rig.Advance(rig.Cadence.ConsentTimeoutSeconds + 1); }
            Assert.AreEqual(7, rig.Continued);
            Assert.LessOrEqual(rig.Consent.RefreshCalls, rig.Cadence.MaxConsentRefreshes, "bounded consent retries");
        }

        [Test]
        public void NoAdWhileTheConsentFormIsUp()
        {
            var rig = new Rig();
            rig.Consent.NeedsForm = true; rig.Consent.FormResponds = false;
            var flow = ConsentFlow(rig, () => true);
            int continued = 0;
            flow.GatherConsent();
            Assert.IsTrue(flow.NativeConsentUiUp);
            flow.Run(() => continued++);
            Assert.AreEqual(0, rig.Backend.ShowCalls);
            Assert.AreEqual(1, continued);
            rig.Consent.CompleteForm();
            Assert.IsFalse(flow.NativeConsentUiUp);
        }

        [Test]
        public void DecliningInTheFormMeansNoRequests()
        {
            var rig = new Rig();
            rig.Consent.NeedsForm = true; rig.Consent.AllowAfterForm = false;
            var flow = ConsentFlow(rig, () => true);
            int continued = 0;
            flow.GatherConsent();
            Assert.AreEqual(1, rig.Consent.FormsShown);
            flow.Run(() => continued++);
            Assert.AreEqual(1, continued);
            Assert.AreEqual(FlowEnd.NoConsent, flow.LastEnd);
            Assert.AreEqual(0, rig.Backend.LoadCalls);
        }

        [Test]
        public void MenuAdsAndFormsAreGatedOnTheLiveMenuState()
        {
            string glue = Read("Assets/_Project/Scripts/Ads/PostMatchAds.cs");
            StringAssert.Contains("_flow.Run(() => { }, () => asked == _moment && MenuIdle());", glue, "menu ad re-checked until Show");
            StringAssert.Contains("_instance._flow.Run(rematch, StillSafe)", glue, "solo PLAY AGAIN re-checked until Show");
            StringAssert.Contains("new InterstitialFlow(consent, backend, this, cadence, () => Now, unit, MenuIdle)", glue, "consent form only at an idle menu");
            StringAssert.Contains("network.IsListening || network.ShutdownInProgress", glue);
            StringAssert.Contains("!session.IsSessionBusy && !session.IsReconnecting", glue);
            StringAssert.Contains("ProjectHollywood.Ads.PostMatchAds.SessionStarting();", Read("Assets/_Project/Scripts/Networking/SessionController.Recovery.cs"));
            StringAssert.Contains("ProjectHollywood.Ads.PostMatchAds.MenuIntent();", Read("Assets/_Project/Scripts/UI/MainMenuPresentation.cs"));
            string adapter = Read("Assets/_Project/Scripts/Ads/AdMobBackend.cs");
            int refresh = adapter.IndexOf("public void Refresh(", StringComparison.Ordinal);
            int next = adapter.IndexOf("public bool FormRequired", StringComparison.Ordinal);
            Assert.Greater(next, refresh);
            StringAssert.DoesNotContain("ConsentForm.", adapter.Substring(refresh, next - refresh), "the UMP update callback never opens a form itself");
            StringAssert.DoesNotContain("LoadAndShowConsentFormIfRequired", adapter, "no presentation without the game's last check");
            StringAssert.Contains("ConsentForm.Load((form, loadError) =>", adapter, "separate load (v11.6.0 ConsentForm.Load)");
            StringAssert.Contains("_form.Show(showError =>", adapter, "and the loaded instance's Show");
            string session = Read("Assets/_Project/Scripts/Networking/SessionController.Recovery.cs");
            int busy = session.IndexOf("IsSessionBusy = true;", session.IndexOf("private bool BeginSessionOperation()", StringComparison.Ordinal), StringComparison.Ordinal);
            int guard = session.IndexOf("ProjectHollywood.Ads.PostMatchAds.BlocksSessionStart", StringComparison.Ordinal);
            Assert.That(guard > 0 && guard < busy, "no session starts beneath native ad or consent UI");
        }

        // ------------------------------------------------------------------ second review follow-up: consent form stages

        [Test]
        public void AConsentFormThatFinishesLoadingAfterHostStartsIsNeverShown()
        {
            // Refresh completes at a safe menu, so the form starts loading; the player presses HOST while it loads.
            var rig = new Rig();
            rig.Consent.NeedsForm = true; rig.Consent.FormLoadResponds = false;
            bool menuIdle = true;
            var flow = ConsentFlow(rig, () => menuIdle);
            flow.GatherConsent();
            Assert.AreEqual(1, rig.Consent.FormLoads, "the form is loading (no UI yet)");
            Assert.IsFalse(flow.NativeConsentUiUp, "loading isn't on screen, so it doesn't block HOST");
            menuIdle = false;
            flow.CancelConsentUi();                  // PostMatchAds.SessionStarting from BeginSessionOperation
            rig.Consent.CompleteFormLoad();          // the late load lands
            rig.Consent.CompleteFormLoad();          // and again (a duplicate callback)
            Assert.AreEqual(0, rig.Consent.FormsShown, "zero native Show calls");
            for (int i = 0; i < 20; i++) { rig.Advance(10); flow.Tick(); flow.TryPresentConsentForm(); }
            Assert.AreEqual(0, rig.Consent.FormsShown, "no later surprise prompt while the session runs");
            Assert.AreEqual(1, rig.Consent.FormLoads, "nothing reloads while it isn't safe");
            Assert.IsFalse(flow.NativeConsentUiUp);
        }

        [Test]
        public void AMenuChoiceDropsALoadingFormEvenThoughTheMenuIsStillIdle()
        {
            // MenuIntent (a page opened) cancels the load; the menu itself stays idle, so only the cancel can stop it.
            var rig = new Rig();
            rig.Consent.NeedsForm = true; rig.Consent.FormLoadResponds = false;
            var flow = ConsentFlow(rig, () => true);
            flow.GatherConsent();
            flow.CancelConsentUi();
            rig.Consent.CompleteFormLoad();
            Assert.AreEqual(0, rig.Consent.FormsShown);
        }

        [Test]
        public void EvenWithoutTheCancelTheLastCheckStopsALateForm()
        {
            var rig = new Rig();
            rig.Consent.NeedsForm = true; rig.Consent.FormLoadResponds = false;
            bool menuIdle = true;
            var flow = ConsentFlow(rig, () => menuIdle);
            flow.GatherConsent();
            menuIdle = false;                        // e.g. a scene change the cancel didn't see
            rig.Consent.CompleteFormLoad();
            Assert.AreEqual(0, rig.Consent.FormsShown, "checked again immediately before Show");
        }

        [Test]
        public void AFormLoadThatNeverAnswersIsDroppedAndNeverShownLate()
        {
            var rig = new Rig();
            rig.Consent.NeedsForm = true; rig.Consent.FormLoadResponds = false;
            var flow = ConsentFlow(rig, () => true);
            flow.GatherConsent();
            rig.Now += rig.Cadence.ConsentFormLoadSeconds + 1; flow.Tick();
            rig.Consent.CompleteFormLoad();          // long after its timeout
            Assert.AreEqual(0, rig.Consent.FormsShown, "the stale load is discarded");
            int continued = 0;
            flow.Run(() => continued++);
            Assert.AreEqual(1, continued, "play was never blocked by the missing form");
        }

        [Test]
        public void ADroppedFormIsOfferedAgainOnlyAsAFreshLoadAtTheNextIdleMenu()
        {
            var rig = new Rig();
            rig.Consent.NeedsForm = true; rig.Consent.FormLoadResponds = false;
            bool menuIdle = true;
            var flow = ConsentFlow(rig, () => menuIdle);
            flow.GatherConsent();
            menuIdle = false; flow.CancelConsentUi();
            rig.Consent.CompleteFormLoad();
            menuIdle = true;                         // the player is back at an idle main menu later
            rig.Consent.FormLoadResponds = true;
            flow.TryPresentConsentForm();
            Assert.AreEqual(2, rig.Consent.FormLoads, "a new load, not the stale one");
            Assert.AreEqual(1, rig.Consent.FormsShown);
            for (int i = 0; i < 5; i++) flow.TryPresentConsentForm();
            Assert.AreEqual(1, rig.Consent.FormsShown, "answered once, never again this run");
        }

        [Test]
        public void TheMenuWaitsForASettledMenuOnlyWhileTheConsentFormIsStillWanted()
        {
            var rig = new Rig();
            rig.Consent.NeedsForm = true; rig.Consent.FormResponds = false;
            bool idle = false;
            var flow = ConsentFlow(rig, () => idle);
            Assert.IsFalse(flow.ConsentFormWanted, "not refreshed yet");
            flow.GatherConsent();
            Assert.IsTrue(flow.ConsentFormWanted, "needed, but the menu isn't idle: PostMatchAds keeps checking");
            idle = true;
            flow.TryPresentConsentForm();
            Assert.IsFalse(flow.ConsentFormWanted, "on screen now");
            rig.Consent.CompleteForm();
            Assert.IsFalse(flow.ConsentFormWanted, "answered");
            string glue = Read("Assets/_Project/Scripts/Ads/PostMatchAds.cs");
            StringAssert.Contains("_ledger.AwaitingMenu(Now) || (_flow.ConsentFormWanted && Time.unscaledTime - _menuArrivedAt <= MenuSettleSeconds)", glue);
            StringAssert.Contains("if (!MenuIdle() && worthWaiting) _menuCheckAt = Time.unscaledTime + .25f;", glue);
        }

        [Test]
        public void ConsentFormLoadsAreBoundedPerRun()
        {
            var rig = new Rig();
            rig.Consent.NeedsForm = true; rig.Consent.FormLoadOk = false;
            var flow = ConsentFlow(rig, () => true);
            flow.GatherConsent();
            for (int i = 0; i < 10; i++) flow.TryPresentConsentForm();
            Assert.AreEqual(rig.Cadence.MaxConsentFormLoads, rig.Consent.FormLoads);
            Assert.AreEqual(0, rig.Consent.FormsShown);
        }

        [Test]
        public void TheShownFormBlocksSessionsAndAdsUntilDismissedOrTheBound()
        {
            var rig = new Rig();
            rig.Consent.NeedsForm = true; rig.Consent.FormResponds = false;
            var flow = ConsentFlow(rig, () => true);
            flow.GatherConsent();
            Assert.IsTrue(flow.NativeConsentUiUp, "on screen: SessionController refuses to start a session beneath it");
            int continued = 0;
            flow.Run(() => continued++);
            Assert.AreEqual(0, rig.Backend.ShowCalls, "no ad over the form");
            Assert.AreEqual(1, continued);
            rig.Consent.CompleteForm();
            Assert.IsFalse(flow.NativeConsentUiUp);
            // A form that never reports closing stops blocking after the bound.
            var stuck = new Rig();
            stuck.Consent.NeedsForm = true; stuck.Consent.FormResponds = false;
            var stuckFlow = ConsentFlow(stuck, () => true);
            stuckFlow.GatherConsent();
            stuck.Now += stuck.Cadence.ConsentUiMaxSeconds + 1; stuckFlow.Tick();
            Assert.IsFalse(stuckFlow.NativeConsentUiUp, "never blocks sessions indefinitely");
        }

        [Test]
        public void PrivacyOptionsAreTrackedFromTheCallUntilDismissed()
        {
            var rig = new Rig();
            rig.Consent.OptionsResponds = false;
            bool menuIdle = true;
            var flow = ConsentFlow(rig, () => menuIdle);
            flow.GatherConsent();
            Assert.IsTrue(flow.TryShowPrivacyOptions());
            Assert.IsTrue(flow.NativeConsentUiUp, "UMP loads and shows in one call, so it counts as up at once");
            Assert.IsFalse(flow.TryShowPrivacyOptions(), "no second form");
            int continued = 0;
            flow.Run(() => continued++);
            Assert.AreEqual(0, rig.Backend.ShowCalls, "no ad beneath it");
            Assert.AreEqual(1, continued);
            rig.Consent.CompleteOptions();
            Assert.IsFalse(flow.NativeConsentUiUp);
            menuIdle = false;
            Assert.IsFalse(flow.TryShowPrivacyOptions(), "only at an idle menu");
            Assert.AreEqual(1, rig.Consent.OptionsShown);
            rig.Consent.OptionsResponds = false;
            menuIdle = true;
            flow.TryShowPrivacyOptions();
            rig.Now += rig.Cadence.ConsentUiMaxSeconds + 1; flow.Tick();
            Assert.IsFalse(flow.NativeConsentUiUp, "bounded");
        }

        // ------------------------------------------------------------------ SDK callbacks onto the main thread (sweep fix)

        [Test]
        public void SdkCallbacksFromOtherThreadsRunOnlyWhenTheMainThreadDrains()
        {
            var queue = new MainThreadQueue();
            int mainThread = System.Threading.Thread.CurrentThread.ManagedThreadId;
            var ranOn = new System.Collections.Concurrent.ConcurrentBag<int>();
            var order = new System.Collections.Generic.List<int>();
            var workers = new System.Threading.Tasks.Task[4];
            for (int i = 0; i < workers.Length; i++)
            {
                int n = i;
                workers[i] = System.Threading.Tasks.Task.Run(() => queue.Post(() => { ranOn.Add(System.Threading.Thread.CurrentThread.ManagedThreadId); lock (order) order.Add(n); }));
            }
            System.Threading.Tasks.Task.WaitAll(workers);
            Assert.AreEqual(0, ranOn.Count, "nothing runs on the SDK's threads");
            Assert.AreEqual(4, queue.Pending);
            Assert.AreEqual(4, queue.Drain());
            Assert.AreEqual(4, ranOn.Count);
            foreach (int id in ranOn) Assert.AreEqual(mainThread, id, "everything ran on the draining (main) thread");
        }

        [Test]
        public void TheQueueKeepsOrderSurvivesAThrowingCallbackAndIsBounded()
        {
            var queue = new MainThreadQueue();
            var seen = new System.Collections.Generic.List<string>();
            Exception reported = null;
            queue.Failed += ex => reported = ex;
            queue.Post(() => seen.Add("a"));
            queue.Post(() => throw new InvalidOperationException("sdk callback threw"));
            queue.Post(() => seen.Add("c"));
            Assert.AreEqual(3, queue.Drain());
            CollectionAssert.AreEqual(new[] { "a", "c" }, seen);
            Assert.IsInstanceOf<InvalidOperationException>(reported);
            void Again() => queue.Post(Again);   // a callback that keeps posting can't hang a frame
            queue.Post(Again);
            Assert.AreEqual(64, queue.Drain());
            queue.Clear();
            Assert.AreEqual(0, queue.Pending);
        }

        [Test]
        public void EveryAdMobCallbackGoesThroughTheMainThreadQueue()
        {
            string adapter = Read("Assets/_Project/Scripts/Ads/AdMobBackend.cs");
            foreach (string api in new[] { "ConsentInformation.Update(request, updateError => SdkMainThread.Run(", "ConsentForm.Load((form, loadError) => SdkMainThread.Run(",
                         "_form.Show(showError => SdkMainThread.Run(", "ConsentForm.ShowPrivacyOptionsForm(error => SdkMainThread.Run(",
                         "MobileAds.Initialize(status => SdkMainThread.Run(", "InterstitialAd.Load(unitId, new AdRequest(), (ad, error) => SdkMainThread.Run(" })
                StringAssert.Contains(api, adapter);
            Assert.AreEqual(4, Regex.Matches(adapter, @"SdkMainThread\.Run\(\(\) =>\s*\{?\s*(if \(generation)").Count, "the load and the three full-screen events, generation-checked");
            StringAssert.DoesNotContain("RaiseAdEventsOnUnityMainThread =", adapter, "obsolete in v11.6.0");
            StringAssert.DoesNotContain("configuration.TagForUnderAgeOfConsent", adapter, "obsolete in v11.6.0: AgeRestrictedTreatment");
            StringAssert.Contains("AdsMainThread.Queue.Drain();", Read("Assets/_Project/Scripts/Ads/PostMatchAds.cs"));
        }

        private sealed class ThrowingBackend : IInterstitialBackend
        {
            public bool Ready => false;
            public void Initialize(Action<bool> done) => throw new InvalidOperationException("native crash");
            public void Load(string unitId, Action<bool, string> done) => throw new InvalidOperationException();
            public void Show(Action opened, Action<bool, string> closed) => throw new InvalidOperationException();
            public void Discard() { }
        }

        [Test]
        public void AnAdapterThatThrowsStillLetsTheGameCarryOn()
        {
            int continued = 0;
            var flow = new InterstitialFlow(new FakeAdConsent(), new ThrowingBackend(), null, new AdCadence(), () => 0, "u");
            Assert.DoesNotThrow(() => flow.Run(() => continued++));
            Assert.AreEqual(1, continued);
            Assert.AreEqual(FlowEnd.InitFailed, flow.LastEnd);
        }

        [Test]
        public void AContinuationMayStartTheNextTransition()
        {
            var rig = new Rig();
            int nested = 0;
            rig.Flow.Run(() => { rig.Continued++; Assert.IsTrue(rig.Flow.Run(() => nested++)); });
            Assert.AreEqual(1, rig.Continued);
            Assert.AreEqual(1, nested);
        }
    }
}
