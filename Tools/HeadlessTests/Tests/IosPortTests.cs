using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using NUnit.Framework;
using ProjectHollywood.Editor;
using ProjectHollywood.Platform;

namespace ProjectHollywood.Headless.Tests
{
    /// <summary>
    /// The iOS port: what differs from Android and desktop (MobilePlatformRules), the iOS export's rules (IosBuildRules),
    /// and drift guards on the committed player settings and platform guards. The Unity iOS export, the Xcode build and
    /// a device are out of reach here; IOS_PORT.md lists what they still need.
    /// </summary>
    public sealed class IosPortTests
    {
        private static string Root([CallerFilePath] string here = "") =>
            Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here), "..", "..", ".."));

        private static string Read(string relative) => File.ReadAllText(Path.Combine(Root(), relative));

        // ------------------------------------------------------------------ platform rules

        [Test]
        public void TheHarnessRunsAsDesktop() => Assert.AreEqual(DeviceOs.Desktop, MobilePlatformRules.Current);

        [Test]
        public void OnlyIosLosesExitAndTheUnpromptedClipboardRead()
        {
            Assert.IsTrue(MobilePlatformRules.HasExitButton(DeviceOs.Desktop));
            Assert.IsTrue(MobilePlatformRules.HasExitButton(DeviceOs.Android));
            Assert.IsFalse(MobilePlatformRules.HasExitButton(DeviceOs.Ios));
            Assert.IsTrue(MobilePlatformRules.ReadsClipboardUnprompted(DeviceOs.Desktop));
            Assert.IsTrue(MobilePlatformRules.ReadsClipboardUnprompted(DeviceOs.Android));
            Assert.IsFalse(MobilePlatformRules.ReadsClipboardUnprompted(DeviceOs.Ios));
        }

        [Test]
        public void OnlyAndroidPromisesATvPicture()
        {
            Assert.IsTrue(MobilePlatformRules.HasTvPicture(DeviceOs.Android));
            Assert.IsFalse(MobilePlatformRules.HasTvPicture(DeviceOs.Ios));
            Assert.IsFalse(MobilePlatformRules.HasTvPicture(DeviceOs.Desktop));
        }

        [Test]
        public void PhonesAskForTheMicAndNameTheirOwnSettings()
        {
            Assert.IsFalse(MobilePlatformRules.AsksForMicrophone(DeviceOs.Desktop));
            Assert.IsTrue(MobilePlatformRules.AsksForMicrophone(DeviceOs.Android));
            Assert.IsTrue(MobilePlatformRules.AsksForMicrophone(DeviceOs.Ios));
            StringAssert.Contains("Android settings", MobilePlatformRules.ListeningOnly(DeviceOs.Android));
            StringAssert.Contains("Settings app", MobilePlatformRules.ListeningOnly(DeviceOs.Ios));
            StringAssert.DoesNotContain("Android", MobilePlatformRules.ListeningOnly(DeviceOs.Ios));
        }

        [Test]
        public void DesktopInviteToastIsUnchanged()
        {
            var pc = new PcPlatformServices(_ => { });
            Assert.AreEqual("Code ABC123 copied. Send it to a friend: JOIN GAME > JOIN CODE.",
                pc.InviteFriend(new PlatformInvite("ABC123", true)).Message);
            Assert.AreEqual("Address 192.168.1.20:7777 copied. Friends on your network: JOIN GAME > JOIN LOCAL / LAN.",
                pc.InviteFriend(new PlatformInvite("192.168.1.20:7777", false)).Message);
        }

        [Test]
        public void IosInviteSaysWhereToPasteAndStillCarriesTheCode()
        {
            string internet = MobilePlatformRules.InviteCopied(DeviceOs.Ios, "ABC123", true);
            StringAssert.Contains("ABC123", internet);
            StringAssert.Contains("Paste", internet);
            StringAssert.Contains("come straight back", internet);
            string lan = MobilePlatformRules.InviteCopied(DeviceOs.Ios, "192.168.1.20:7777", false);
            StringAssert.Contains("JOIN LOCAL / LAN", lan);
        }

        [Test]
        public void TheSharedInviteNamesEveryPlatformAndStillParses()
        {
            string message = PlatformServices.InviteMessage("ab12cd", true);
            StringAssert.Contains("iPhone", message);
            Assert.AreEqual("AB12CD", PlatformServices.JoinCodeFrom(message));
            Assert.IsTrue(PlatformServices.TryInviteFromClipboard(message, out var invite));
            Assert.AreEqual("AB12CD", invite.JoinCode);
        }

        [Test]
        public void BugReportLocationPerPlatform()
        {
            Assert.AreEqual(@"C:\reports\1", MobilePlatformRules.BugReportLocation(DeviceOs.Desktop, false, @"C:\reports\1"));
            StringAssert.Contains("Android/data", MobilePlatformRules.BugReportLocation(DeviceOs.Android, true, "/x"));
            StringAssert.Contains("Files app", MobilePlatformRules.BugReportLocation(DeviceOs.Ios, true, "/x"));
        }

        // ------------------------------------------------------------------ the iOS export's rules

        [Test]
        public void BundleIdComesFromTheArgumentThenTheEnvironmentThenTheDevId()
        {
            var env = new Dictionary<string, string>();
            string Env(string name) => env.TryGetValue(name, out var v) ? v : null;
            Assert.AreEqual(IosBuildRules.DevBundleId, IosBuildRules.ResolveBundleId(new[] { "Unity", "-quit" }, Env));
            env[IosBuildRules.BundleIdVariable] = "com.example.fromenv";
            Assert.AreEqual("com.example.fromenv", IosBuildRules.ResolveBundleId(new string[0], Env));
            Assert.AreEqual("com.example.arg", IosBuildRules.ResolveBundleId(new[] { "-iosBundleId", "com.example.arg" }, Env));
            Assert.Throws<ArgumentException>(() => IosBuildRules.ResolveBundleId(new[] { "-iosBundleId", "not a bundle id" }, Env));
        }

        [Test]
        public void TheDevBundleIdMatchesAndroidsDevPackage()
        {
            StringAssert.Contains($"DevPackageId = \"{IosBuildRules.DevBundleId}\"", Read("Assets/_Project/Scripts/Editor/CrossplayDevBuilds.cs"));
        }

        [TestCase("com.redumbrellagames.projecthollywood", true)]
        [TestCase("com.example.my-game2", true)]
        [TestCase("game", false)]
        [TestCase("com..game", false)]
        [TestCase(".com.game", false)]
        [TestCase("com.game_x", false)]
        [TestCase("com.gäme", false)]
        [TestCase("", false)]
        public void BundleIdValidation(string id, bool valid) => Assert.AreEqual(valid, IosBuildRules.IsValidBundleId(id));

        [Test]
        public void TeamIdIsOptionalButMustBeWellFormed()
        {
            Assert.IsNull(IosBuildRules.ResolveTeamId(new string[0], _ => null));
            Assert.AreEqual("ABCDE12345", IosBuildRules.ResolveTeamId(new[] { "-iosTeamId", "ABCDE12345" }, _ => null));
            Assert.AreEqual("ZYXWV98765", IosBuildRules.ResolveTeamId(new string[0], n => n == IosBuildRules.TeamIdVariable ? "ZYXWV98765" : null));
            Assert.Throws<ArgumentException>(() => IosBuildRules.ResolveTeamId(new[] { "-iosTeamId", "abc" }, _ => null));
        }

        [TestCase("15.0", true)]
        [TestCase("15", true)]
        [TestCase("17.2", true)]
        [TestCase("14.0", false)]
        [TestCase("", false)]
        [TestCase(null, false)]
        public void MinimumOs(string version, bool ok) => Assert.AreEqual(ok, IosBuildRules.MeetsMinimumOs(version));

        [Test]
        public void OutputFoldersAreSeparatePerBuildKind()
        {
            Assert.AreEqual("Builds/iOS/Development/Xcode", IosBuildRules.OutputFolder(true));
            Assert.AreEqual("Builds/iOS/Release/Xcode", IosBuildRules.OutputFolder(false));
        }

        private const string UnityPlist =
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<!DOCTYPE plist PUBLIC \"-//Apple//DTD PLIST 1.0//EN\" \"http://www.apple.com/DTDs/PropertyList-1.0.dtd\">\n" +
            "<plist version=\"1.0\">\n<dict>\n\t<key>CFBundleName</key>\n\t<string>Game</string>\n\t<key>Nested</key>\n\t<dict>\n\t\t<key>A</key>\n\t\t<true/>\n\t</dict>\n</dict>\n</plist>\n";

        [Test]
        public void PlistKeysGoIntoTheTopLevelDictOnce()
        {
            string once = IosBuildRules.AddPlistString(UnityPlist, "NSLocalNetworkUsageDescription", "LAN & Wi-Fi <play>");
            StringAssert.Contains("<key>NSLocalNetworkUsageDescription</key>\n\t<string>LAN &amp; Wi-Fi &lt;play&gt;</string>\n</dict>\n</plist>", once);
            Assert.AreEqual(once, IosBuildRules.AddPlistString(once, "NSLocalNetworkUsageDescription", "other"), "an existing key is left as it is");
            string flag = IosBuildRules.AddPlistBool(once, "UIFileSharingEnabled", true);
            StringAssert.Contains("<key>UIFileSharingEnabled</key>\n\t<true/>\n</dict>\n</plist>", flag);
            Assert.AreEqual(1, Regex.Matches(flag, "<key>UIFileSharingEnabled</key>").Count);
            Assert.Throws<FormatException>(() => IosBuildRules.AddPlistString("<plist/>", "K", "V"));
        }

        [Test]
        public void UsageTextsAreHonestAndPresent()
        {
            StringAssert.Contains("Voice chat", IosBuildRules.MicrophoneUsage);
            StringAssert.Contains("still hear", IosBuildRules.MicrophoneUsage, "says what declining means");
            StringAssert.Contains("LAN", IosBuildRules.LocalNetworkUsage);
        }

        // ------------------------------------------------------------------ drift guards on committed settings and code

        [Test]
        public void CommittedIosPlayerSettings()
        {
            string settings = Read("ProjectSettings/ProjectSettings.asset");
            StringAssert.Contains("iPhoneSdkVersion: 988", settings, "device SDK (iOSSdkVersion.DeviceSDK)");
            var os = Regex.Match(settings, @"iOSTargetOSVersionString: ([0-9.]+)");
            Assert.IsTrue(os.Success && IosBuildRules.MeetsMinimumOs(os.Groups[1].Value), "iOS target at least " + IosBuildRules.MinimumOsVersion);
            StringAssert.Contains("targetDevice: 2", settings, "iPhone and iPad");
            StringAssert.Contains("allowedAutorotateToPortrait: 0", settings);
            StringAssert.Contains("allowedAutorotateToPortraitUpsideDown: 0", settings);
            StringAssert.Contains("allowedAutorotateToLandscapeRight: 1", settings);
            StringAssert.Contains("allowedAutorotateToLandscapeLeft: 1", settings);
            StringAssert.IsMatch(@"scriptingBackend:\n    Android: 1\n    iPhone: 1\n", settings, "IL2CPP on Android and iOS");
            StringAssert.IsMatch(@"platformArchitecture:\n    iPhone: 1\n", settings, "ARM64");
            StringAssert.IsMatch(@"managedStrippingLevel:\n    iPhone: 4\n", settings, "Minimal (ManagedStrippingLevel.Minimal = 4)");
            StringAssert.IsMatch(@"- m_BuildTarget: iPhone\n    m_StaticBatching: 0\n", settings);
            StringAssert.IsMatch(@"microphoneUsageDescription: '?Voice chat", settings);
            StringAssert.Contains("iOSBackgroundModes: 0", settings, "no background modes were added");
            StringAssert.Contains("cameraUsageDescription: \n", settings, "no camera use");
            StringAssert.Contains("locationUsageDescription: \n", settings, "no location use");
            StringAssert.Contains("bundleVersion: 0.2.0", settings, "game version unchanged");
            StringAssert.Contains("AndroidMinSdkVersion: 26", settings, "Android unchanged");
        }

        [Test]
        public void VivoxIsPreservedForIl2Cpp()
        {
            string link = Read("Assets/_Project/link.xml");
            foreach (string assembly in new[] { "Unity.Services.Vivox", "Unity.Services.Core", "Unity.Services.Authentication" })
                StringAssert.Contains($"<assembly fullname=\"{assembly}\" preserve=\"all\"", link);
        }

        [Test]
        public void TheIosMicPathUsesUnitysAuthorizationApi()
        {
            string voice = Read("Assets/_Project/Scripts/Networking/VoiceMicrophone.cs");
            int ios = voice.IndexOf("#elif UNITY_IOS && !UNITY_EDITOR", StringComparison.Ordinal);
            Assert.Greater(ios, 0, "AskIfNeeded has an iOS branch");
            StringAssert.Contains("Application.RequestUserAuthorization(UserAuthorization.Microphone)", voice.Substring(ios));
            StringAssert.Contains("Application.HasUserAuthorization(UserAuthorization.Microphone)", voice);
        }

        [Test]
        public void IosOnlyCodeIsGuardedSoDesktopAndAndroidNeverCompileIt()
        {
            StringAssert.StartsWith("// iOS players only", Read("Assets/_Project/Scripts/Platform/IosPlatformServices.cs"));
            StringAssert.Contains("#if UNITY_IOS && !UNITY_EDITOR", Read("Assets/_Project/Scripts/Platform/IosPlatformServices.cs"));
            StringAssert.Contains("report.summary.platform != BuildTarget.iOS) return;", Read("Assets/_Project/Scripts/Editor/IosBuilds.cs"),
                "the Info.plist step ignores every other build");
        }
    }
}
