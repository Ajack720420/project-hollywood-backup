using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using NUnit.Framework;
using ProjectHollywood.Platform;

namespace ProjectHollywood.Headless.Tests
{
    /// <summary>
    /// Tamper evidence for the phone builds (AppIntegrityRules) and the hardening of the free edition: no setting, file or
    /// data flag can switch its ads off or swap in test ads, a modified copy can be kept off internet play, and nothing is
    /// ever locked, deleted or sent. Real devices still have to confirm the Android probe and store re-signing
    /// (APP_SECURITY.md).
    /// </summary>
    public sealed class AppSecurityTests
    {
        private static string Root([CallerFilePath] string here = "") =>
            Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here), "..", "..", ".."));
        private static string Read(string relative) => File.ReadAllText(Path.Combine(Root(), relative));

        // A throwaway self-signed certificate (public part only; its key was discarded). keytool -printcert printed:
        private const string KeytoolSha256 = "A9:70:C1:57:F5:BB:36:43:62:7A:38:64:59:4F:00:09:DC:79:12:B9:DE:65:A4:A5:7D:CA:EE:BF:91:7A:12:9A";
        private const string TestCertificateDerBase64 =
            "MIIDJzCCAg+gAwIBAgIIFMRUyJ1APRAwDQYJKoZIhvcNAQEMBQAwQjEXMBUGA1UEChMOTm90IGEgcmVhbCBrZXkxJzAlBgNVBAMT" +
            "HlByb2plY3QgSG9sbHl3b29kIHRlc3QgZml4dHVyZTAeFw0yNjExMDUwNjU1MzNaFw0zNjExMDIwNjU1MzNaMEIxFzAVBgNVBAoT" +
            "Dk5vdCBhIHJlYWwga2V5MScwJQYDVQQDEx5Qcm9qZWN0IEhvbGx5d29vZCB0ZXN0IGZpeHR1cmUwggEiMA0GCSqGSIb3DQEBAQUA" +
            "A4IBDwAwggEKAoIBAQDxg68ZRcqv/j437JfObiQdRdWM9GQ4EIf7cTBXCueT5NAV6MLgRoOWmauKOWBxLQNUBKuY4x9c7E/ULVwK" +
            "DUPNm4XTK9DAv9sSJde0YHfrLen32DqKBMu5a/gMt2CmnBUiyPp2/6h3nEwATcXAw74tvo6FYSoVITwOodiHXJs6+2VLj/ulXO+G" +
            "sOrr9e87J9/Js5bV4xpGRAjhK2sfL3B7tPcb/Ko7hpJR0jbVrjII+/852mrfamxR1q7JelT6fCFEBJCB0NFAl/RgZuUm+WRossgs" +
            "3g2Uqg3nPvv0V4ePOIq63qqjG75mouMfYVfQS55IMpXtNYEKiYQBYbTEAmsvAgMBAAGjITAfMB0GA1UdDgQWBBT0r5u2uJOiOHqM" +
            "kPE9JCzytoG1ozANBgkqhkiG9w0BAQwFAAOCAQEAd/FY/qzxytgG2AGtK710G9/5hKamVoBfzGOLnXEym+xPZJtJasmBg5rzdwYA" +
            "5m0jof4RNXqKiBzFXcmtiZmxjW6OxROmnPvsB0+vwXYhdf0NBde6uHKZV9yAMwSMC/R36O6JHMAUca7lUFY5FEqzIVoz+Hd1WPJJ" +
            "+TUrUGvdK33iE1jEf/fZLvy2v9drsHqxYNQgr/BmOEtu6Sv7zcwKj5OSWS4fhPOBSlew2hVvGAvOb+8lcycXxLWTwkxdWlYL66Du" +
            "QFNL/WidwHcFO9bXzHueSf1bS2bT6EDVXmh+cJ8Bv1l1q3/QnopR7YEzwl2W6/pBWsQQL6PqhuW3R2HpJA==";
        private const string OtherKey = "1111111111111111111111111111111111111111111111111111111111111111";

        // ================================================================== fingerprints

        [Test]
        public void TheProbesCertificatesHashToTheFingerprintKeytoolAndPlayConsoleShow()
        {
            var fingerprints = AppIntegrityRules.FingerprintsFromCertificates(TestCertificateDerBase64);
            Assert.AreEqual(1, fingerprints.Length);
            Assert.AreEqual(AppIntegrityRules.NormalizeFingerprint(KeytoolSha256), fingerprints[0]);
        }

        [Test]
        public void FingerprintsMayBePastedWithColonsSpacesOrLowerCase()
        {
            string expected = KeytoolSha256.Replace(":", "");
            Assert.AreEqual(expected, AppIntegrityRules.NormalizeFingerprint(KeytoolSha256));
            Assert.AreEqual(expected, AppIntegrityRules.NormalizeFingerprint(KeytoolSha256.ToLowerInvariant().Replace(":", " ")));
            Assert.IsNull(AppIntegrityRules.NormalizeFingerprint("A9:70:C1"), "too short");
            Assert.IsNull(AppIntegrityRules.NormalizeFingerprint(KeytoolSha256 + ":00"), "SHA-256 only, not longer digests");
            Assert.IsNull(AppIntegrityRules.NormalizeFingerprint(KeytoolSha256.Replace('A', 'G')), "not hex");
            Assert.IsNull(AppIntegrityRules.NormalizeFingerprint(null));
        }

        [Test]
        public void Sha256MatchesTheStandardVector()
            => Assert.AreEqual("BA7816BF8F01CFEA414140DE5DAE2223B00361A396177A9CB410FF61F20015AD", AppIntegrityRules.Sha256Hex(Encoding.ASCII.GetBytes("abc")));

        [Test]
        public void TheProbeListParsesSeveralSignersAndIgnoresJunk()
        {
            string abc = Convert.ToBase64String(Encoding.ASCII.GetBytes("abc"));
            var two = AppIntegrityRules.FingerprintsFromCertificates(TestCertificateDerBase64 + "," + abc + ",%%%not base64%%%,");
            Assert.AreEqual(2, two.Length);
            Assert.IsNull(AppIntegrityRules.FingerprintsFromCertificates(""), "unreadable is null, never a mismatch");
            Assert.IsNull(AppIntegrityRules.FingerprintsFromCertificates("%%%"));
        }

        // ================================================================== the verdict

        private static IntegritySettings Pinned(params string[] pins) => new IntegritySettings
        {
            AndroidSigningSha256 = pins.Length > 0 ? pins : new[] { KeytoolSha256 },
            OfficialIds = new[] { "com.example.hollywood", "com.example.hollywood.free" },
        };

        private static IntegrityEvidence Android(string id = "com.example.hollywood", string[] signers = null, bool debuggable = false, bool release = true)
            => new IntegrityEvidence
            {
                Os = DeviceOs.Android, ReleaseBuild = release, PackageId = id, Debuggable = debuggable,
                SigningSha256 = signers ?? AppIntegrityRules.FingerprintsFromCertificates(TestCertificateDerBase64),
            };

        [Test]
        public void TheOfficialBuildReadsOfficial()
        {
            var verdict = AppIntegrityRules.Evaluate(Android(), Pinned());
            Assert.AreEqual(IntegrityStatus.Official, verdict.Status, verdict.Summary);
            Assert.AreEqual(IntegrityStatus.Official, AppIntegrityRules.Evaluate(Android("com.example.hollywood.free"), Pinned()).Status);
        }

        [Test]
        public void ARepackagedApkSignedWithAnotherKeyReadsModified()
        {
            var verdict = AppIntegrityRules.Evaluate(Android(signers: new[] { OtherKey }), Pinned());
            Assert.AreEqual(IntegrityStatus.Modified, verdict.Status);
            StringAssert.Contains("certificate", verdict.Summary);
        }

        [Test]
        public void KeyRotationOrSeveralSignersPassIfAnyIsOfficial()
            => Assert.AreEqual(IntegrityStatus.Official,
                AppIntegrityRules.Evaluate(Android(signers: new[] { OtherKey, AppIntegrityRules.NormalizeFingerprint(KeytoolSha256) }), Pinned()).Status);

        [Test]
        public void ARenamedCloneReadsModified()
        {
            var verdict = AppIntegrityRules.Evaluate(Android("com.cloner.freeoff"), Pinned());
            Assert.AreEqual(IntegrityStatus.Modified, verdict.Status);
            StringAssert.Contains("com.cloner.freeoff", verdict.Summary);
        }

        [Test]
        public void AReleaseBuildMarkedDebuggableReadsModifiedEvenWithNothingConfigured()
            => Assert.AreEqual(IntegrityStatus.Modified, AppIntegrityRules.Evaluate(Android(debuggable: true), new IntegritySettings()).Status);

        [Test]
        public void DevelopmentBuildsAndDesktopAreNeverAccused()
        {
            var dev = AppIntegrityRules.Evaluate(Android("com.whatever", new[] { OtherKey }, debuggable: true, release: false), Pinned());
            Assert.AreEqual(IntegrityStatus.Unverified, dev.Status, "debug keystore, debuggable, dev ids: all normal for development");
            var desktop = AppIntegrityRules.Evaluate(new IntegrityEvidence { Os = DeviceOs.Desktop, ReleaseBuild = true, Debuggable = true }, Pinned());
            Assert.AreEqual(IntegrityStatus.Unverified, desktop.Status);
            Assert.AreEqual(IntegrityStatus.Unverified, AppIntegrityRules.Evaluate(null, Pinned()).Status);
        }

        [Test]
        public void UnreadableCertificatesNeverCountAgainstThePlayer()
        {
            var verdict = AppIntegrityRules.Evaluate(Android(signers: new string[0]), Pinned());
            Assert.AreEqual(IntegrityStatus.Unverified, verdict.Status);
            var none = Android(); none.SigningSha256 = null;
            Assert.AreEqual(IntegrityStatus.Unverified, AppIntegrityRules.Evaluate(none, Pinned()).Status);
        }

        [Test]
        public void NothingConfiguredMeansUnverifiedNotOfficial()
        {
            var verdict = AppIntegrityRules.Evaluate(Android(), new IntegritySettings());
            Assert.AreEqual(IntegrityStatus.Unverified, verdict.Status);
            StringAssert.Contains("configured", verdict.Summary);
        }

        [Test]
        public void IosChecksTheIdAndUnityGenuineOnly()
        {
            var ios = new IntegrityEvidence { Os = DeviceOs.Ios, ReleaseBuild = true, PackageId = "com.example.hollywood" };
            Assert.AreEqual(IntegrityStatus.Official, AppIntegrityRules.Evaluate(ios, Pinned()).Status, "Android pins don't apply to iOS");
            ios.PackageId = "com.cloner.app";
            Assert.AreEqual(IntegrityStatus.Modified, AppIntegrityRules.Evaluate(ios, Pinned()).Status);
        }

        [Test]
        public void UnitysGenuineCheckCountsOnlyWhenTheOwnerTurnsItOn()
        {
            var evidence = Android(); evidence.UnityGenuine = false;
            Assert.AreEqual(IntegrityStatus.Official, AppIntegrityRules.Evaluate(evidence, Pinned()).Status, "off by default");
            var settings = Pinned(); settings.UseUnityGenuineCheck = true;
            Assert.AreEqual(IntegrityStatus.Modified, AppIntegrityRules.Evaluate(evidence, settings).Status);
            evidence.UnityGenuine = null;   // unavailable on this device
            Assert.AreEqual(IntegrityStatus.Official, AppIntegrityRules.Evaluate(evidence, settings).Status);
        }

        // ================================================================== what a modified copy loses

        [Test]
        public void OnlyAModifiedCopyAndOnlyWhenRestrictedLosesInternetPlay()
        {
            var modified = AppIntegrityRules.Evaluate(Android(signers: new[] { OtherKey }), Pinned());
            var official = AppIntegrityRules.Evaluate(Android(), Pinned());
            var unverified = AppIntegrityRules.Evaluate(Android(), new IntegritySettings());
            var reportOnly = Pinned();
            var restrict = Pinned(); restrict.Response = IntegrityResponse.RestrictInternetPlay;
            Assert.IsTrue(AppIntegrityRules.AllowsInternetPlay(modified, reportOnly), "report-only never restricts");
            Assert.IsFalse(AppIntegrityRules.AllowsInternetPlay(modified, restrict));
            Assert.IsTrue(AppIntegrityRules.AllowsInternetPlay(official, restrict));
            Assert.IsTrue(AppIntegrityRules.AllowsInternetPlay(unverified, restrict), "no accusation without evidence");
            StringAssert.Contains("Solo and LAN still work", AppIntegrityRules.InternetPlayRefused);
        }

        [Test]
        public void SettingsMistakesAreReported()
        {
            Assert.IsEmpty(AppIntegrityRules.SettingsProblems(Pinned()));
            var typo = Pinned("A9:70:C1:57");
            Assert.AreEqual(1, AppIntegrityRules.SettingsProblems(typo).Count, "a typo'd fingerprint would silently disable the check");
            var badId = Pinned(); badId.OfficialIds = new[] { "not an id" };
            Assert.AreEqual(1, AppIntegrityRules.SettingsProblems(badId).Count);
            var empty = new IntegritySettings { Response = IntegrityResponse.RestrictInternetPlay };
            Assert.AreEqual(1, AppIntegrityRules.SettingsProblems(empty).Count);
        }

        [Test]
        public void TheCommittedSettingsAreSafeUntilTheOwnerValidatesStoreBuilds()
        {
            var current = AppIntegritySettings.Current;
            Assert.AreEqual(IntegrityResponse.ReportOnly, current.Response, "never restrict before a store build reads Official");
            Assert.IsFalse(current.UseUnityGenuineCheck);
            Assert.IsEmpty(AppIntegrityRules.SettingsProblems(current));
        }

        // ================================================================== wiring and promises

        private static string Body(string source, string signature)
        {
            int start = source.IndexOf(signature, StringComparison.Ordinal);
            Assert.Greater(start, -1, signature);
            int open = source.IndexOf('{', start);
            return source.Substring(open, Math.Min(400, source.Length - open));
        }

        [Test]
        public void EveryInternetEntryPointChecksAndLanAndSoloNever()
        {
            string session = Read("Assets/_Project/Scripts/Networking/SessionController.cs");
            string browser = Read("Assets/_Project/Scripts/Networking/MpsSessionService.Browser.cs");
            foreach (var (source, signature) in new[]
            {
                (session, "public async Task<SessionResult> StartRelayHostAsync("),
                (session, "public async Task<SessionResult> JoinRelayByCodeAsync("),
                (browser, "public async Task FindPublicSessionsAsync("),
                (browser, "public async Task<SessionResult> JoinPublicSessionAsync("),
                (browser, "public async Task<SessionResult> QuickPlayAsync("),
            })
            {
                string body = Body(source, signature);
                int gate = body.IndexOf("InternetPlayRefused(", StringComparison.Ordinal);
                Assert.That(gate > 0 && gate < body.IndexOf(';'), signature + " checks first");
            }
            StringAssert.DoesNotContain("InternetPlayRefused", Body(session, "public async Task<SessionResult> StartLocalHostAsync("));
            StringAssert.DoesNotContain("InternetPlayRefused", Body(session, "public async Task<SessionResult> JoinLocalAsync("));
            StringAssert.DoesNotContain("InternetPlayRefused", Read("Assets/_Project/Scripts/Networking/SessionController.Solo.cs"));
        }

        [Test]
        public void TheIntegrityCheckNeverSendsQuitsOrDeletesAnything()
        {
            foreach (string file in new[]
            {
                "Assets/_Project/Scripts/Platform/AppIntegrity.cs", "Assets/_Project/Scripts/Platform/AppIntegrityRules.cs",
                "Assets/_Project/Scripts/Platform/AppIntegritySettings.cs", "Assets/_Project/Scripts/Networking/SessionController.Integrity.cs",
                "Assets/Plugins/Android/AppIntegrityProbe.java",
            })
            {
                string text = Read(file);
                foreach (string forbidden in new[] { "UnityWebRequest", "HttpClient", "WebClient", "Socket", "java.net", "HttpURLConnection",
                             "Application.Quit", "System.exit", "File.Delete", "PlayerPrefs.Delete", "Directory.Delete" })
                    StringAssert.DoesNotContain(forbidden, text, file);
            }
            StringAssert.Contains("Integrity: {ProjectHollywood.Platform.AppIntegrity.Verdict.Summary}", Read("Assets/_Project/Scripts/UI/PlaytestReports.cs"),
                "the verdict goes into the local bug report, so the owner can validate store builds");
        }

        [Test]
        public void TheProbeIsAnAndroidOnlyPlugin()
        {
            string meta = Read("Assets/Plugins/Android/AppIntegrityProbe.java.meta");
            StringAssert.Contains("PluginImporter:", meta);
            StringAssert.IsMatch(@"first:\s*Android: Android\s*second:\s*enabled: 1", meta);
            StringAssert.IsMatch(@"first:\s*Any: \s*second:\s*enabled: 0", meta);
            StringAssert.IsMatch(@"first:\s*Editor: Editor\s*second:\s*enabled: 0", meta);
            StringAssert.Contains("new AndroidJavaClass(\"com.projecthollywood.integrity.AppIntegrityProbe\")", Read("Assets/_Project/Scripts/Platform/AppIntegrity.cs"));
            StringAssert.Contains("package com.projecthollywood.integrity;", Read("Assets/Plugins/Android/AppIntegrityProbe.java"));
        }

        [Test]
        public void NoSettingFileOrDataFlagCanSwitchTheFreeEditionsAdsOffOrToTestAds()
        {
            // The edition is a compile-time define (PH_FREE_ADS) and so is the development switch: there is nothing to edit
            // in saved settings, the command line, environment, files, resources or remote config.
            foreach (string file in Directory.GetFiles(Path.Combine(Root(), "Assets/_Project/Scripts/Ads"), "*.cs"))
            {
                string text = File.ReadAllText(file);
                foreach (string input in new[] { "PlayerPrefs", "GetCommandLineArgs", "GetEnvironmentVariable", "File.", "Resources.Load",
                             "JsonUtility", "RemoteConfig", "absoluteURL", "deepLink", "isDebugBuild", "Debug.isDebugBuild" })
                    StringAssert.DoesNotContain(input, text, $"{Path.GetFileName(file)} reads {input}");
                // The only stored switch is the editor demo, which exists only in the editor.
                foreach (Match prefs in Regex.Matches(text, "EditorPrefs"))
                    Assert.Greater(text.LastIndexOf("#if UNITY_EDITOR", prefs.Index, StringComparison.Ordinal), -1, file);
            }
            StringAssert.Contains("bool development = MobilePlatformRules.DevelopmentBuild;", Read("Assets/_Project/Scripts/Ads/PostMatchAds.cs"));
            StringAssert.Contains("#if DEVELOPMENT_BUILD || UNITY_EDITOR", Read("Assets/_Project/Scripts/Platform/MobilePlatformRules.cs"));
            StringAssert.Contains("ReleaseBuild = !MobilePlatformRules.DevelopmentBuild", Read("Assets/_Project/Scripts/Platform/AppIntegrity.cs"));
            string settings = Read("ProjectSettings/ProjectSettings.asset");
            StringAssert.DoesNotContain("PH_FREE_ADS", settings, "only MobileEditionBuilds sets the edition, per build");
            StringAssert.DoesNotContain("PH_ADMOB", settings);
        }
    }
}
