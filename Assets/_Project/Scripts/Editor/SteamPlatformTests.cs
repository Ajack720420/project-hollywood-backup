#if UNITY_EDITOR
using System;
using NUnit.Framework;
using ProjectHollywood.Platform;
using UnityEngine;

namespace ProjectHollywood.Editor.Tests
{
    // Steam layer pieces that run without Steam: connect strings, start-up rules, the PC fallback and invite joining.
    public sealed class SteamPlatformTests
    {
        [Test]
        public void ConnectStringsRoundTripJoinCodesAndLanAddresses()
        {
            Assert.IsTrue(SteamConnectString.TryBuild(new PlatformInvite(" abc123 ", true), out string internet));
            Assert.AreEqual("+ph_join ABC123", internet);
            Assert.IsTrue(SteamConnectString.TryParse(internet, out var back));
            Assert.AreEqual("ABC123", back.JoinCode);
            Assert.IsTrue(back.InternetSession);

            Assert.IsTrue(SteamConnectString.TryBuild(new PlatformInvite("192.168.1.20:7777", false), out string lan));
            Assert.AreEqual("+ph_lan 192.168.1.20:7777", lan);
            Assert.IsTrue(SteamConnectString.TryParse(lan, out back));
            Assert.AreEqual("192.168.1.20:7777", back.JoinCode);
            Assert.IsFalse(back.InternetSession);
            Assert.IsTrue(SteamConnectString.TrySplitLanEndpoint(back.JoinCode, out string address, out ushort port));
            Assert.AreEqual("192.168.1.20", address);
            Assert.AreEqual(7777, port);

            Assert.IsTrue(SteamConnectString.TryParse("  +PH_JOIN   xyz789\n", out back), "case and spacing do not matter");
            Assert.AreEqual("XYZ789", back.JoinCode);
        }

        [Test]
        public void ConnectStringsFromOtherPlayersOnlyAcceptACodeOrLanAddress()
        {
            foreach (string connect in new[]
            {
                null, "", "   ", "+ph_join", "+ph_join AB", "+ph_join ABC-123", "+ph_join ABC123;quit",
                "+ph_join " + new string('A', SteamConnectString.MaxJoinCodeLength + 1), "+connect 1.2.3.4:27015",
                "+ph_lan", "+ph_lan 192.168.1.20", "+ph_lan 192.168.1:7777", "+ph_lan 192.168.1.256:7777",
                "+ph_lan 192.168.1.20:0", "+ph_lan 192.168.1.20:70000", "+ph_lan 127.0.0.1:7777", "+ph_lan 0.0.0.0:7777",
                "+ph_lan host.example.com:7777", "+ph_lan [::1]:7777", "+ph_lan 192.168.1.20:7777:1",
                "+ph_join " + new string('A', 300),
            })
                Assert.IsFalse(SteamConnectString.TryParse(connect, out _), connect ?? "<null>");

            Assert.IsFalse(SteamConnectString.TryBuild(new PlatformInvite("", true), out _), "no code yet");
            Assert.IsFalse(SteamConnectString.TryBuild(new PlatformInvite("127.0.0.1:7777", false), out _), "a friend cannot reach loopback");
            Assert.IsFalse(SteamConnectString.TryBuild(new PlatformInvite(null, false), out _));
        }

        [Test]
        public void LaunchCommandLineFindsTheInviteSteamAppended()
        {
            Assert.IsTrue(SteamConnectString.TryParseArgs(
                new[] { "ProjectHollywood.exe", "-screen-fullscreen", "0", "+ph_join", "abc123" }, out var invite));
            Assert.AreEqual("ABC123", invite.JoinCode);
            Assert.IsTrue(invite.InternetSession);
            Assert.IsTrue(SteamConnectString.TryParseArgs(new[] { "Game.exe", "+ph_lan 10.0.0.5:7790" }, out invite), "one quoted argument");
            Assert.AreEqual("10.0.0.5:7790", invite.JoinCode);
            Assert.IsFalse(invite.InternetSession);
            Assert.IsFalse(SteamConnectString.TryParseArgs(new[] { "Game.exe", "-autoHost", "-port", "7777" }, out _));
            Assert.IsFalse(SteamConnectString.TryParseArgs(new[] { "Game.exe", "+ph_join" }, out _), "verb with no value");
            Assert.IsFalse(SteamConnectString.TryParseArgs(null, out _));
        }

        [Test]
        public void SteamOnlyStartsOnWindowsOutsideBatchModeWithoutNoSteam()
        {
            var none = Array.Empty<string>();
            Assert.IsTrue(SteamStartupRules.ShouldStart(false, RuntimePlatform.WindowsPlayer, none));
            Assert.IsTrue(SteamStartupRules.ShouldStart(false, RuntimePlatform.WindowsEditor, null));
            Assert.IsFalse(SteamStartupRules.ShouldStart(true, RuntimePlatform.WindowsEditor, none), "tests and build scripts");
            Assert.IsFalse(SteamStartupRules.ShouldStart(true, RuntimePlatform.WindowsPlayer, none));
            Assert.IsFalse(SteamStartupRules.ShouldStart(false, RuntimePlatform.Android, none));
            Assert.IsFalse(SteamStartupRules.ShouldStart(false, RuntimePlatform.IPhonePlayer, none));
            Assert.IsFalse(SteamStartupRules.ShouldStart(false, RuntimePlatform.OSXPlayer, none));
            Assert.IsFalse(SteamStartupRules.ShouldStart(false, RuntimePlatform.WindowsPlayer, new[] { "Game.exe", "-NoSteam" }));
            Assert.AreEqual(480u, SteamAppConfig.SpacewarTestAppId);
        }

        [Test]
        public void BootstrapStaysOnPlainPcWhenSteamIsMissingFailsOrMustNotStart()
        {
            try
            {
                PlatformServices.Install(null);
                int calls = 0;
                Func<IPlatformServices> neverCalled = () => { calls++; return new RecordingPlatform(); };

                Assert.IsFalse(SteamPlatformBootstrap.TryInstall(true, RuntimePlatform.WindowsEditor, null, neverCalled), "batch mode");
                Assert.IsFalse(SteamPlatformBootstrap.TryInstall(false, RuntimePlatform.Android, null, neverCalled));
                Assert.AreEqual(0, calls, "Steam is never touched where it must not start");

                Assert.IsFalse(SteamPlatformBootstrap.TryInstall(false, RuntimePlatform.WindowsPlayer, null, () => null), "Steam not running");
                Assert.IsInstanceOf<PcPlatformServices>(PlatformServices.Current);

                UnityEngine.TestTools.LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex(@"\[Steam\] Not available.*DllNotFoundException"));
                Assert.IsFalse(SteamPlatformBootstrap.TryInstall(false, RuntimePlatform.WindowsPlayer, null,
                    () => throw new DllNotFoundException("steam_api64")), "a build without steam_api64.dll");
                Assert.IsInstanceOf<PcPlatformServices>(PlatformServices.Current);

                Assert.IsFalse(SteamPlatformBootstrap.TryInstall(false, RuntimePlatform.WindowsPlayer, null, null));
                Assert.IsInstanceOf<PcPlatformServices>(PlatformServices.Current);

                var store = new RecordingPlatform();
                Assert.IsTrue(SteamPlatformBootstrap.TryInstall(false, RuntimePlatform.WindowsPlayer, null, () => store));
                Assert.AreSame(store, PlatformServices.Current);
            }
            finally { PlatformServices.Install(null); }
        }

        [Test]
        public void SteamAdapterIsBuiltForWindowsAndTestsRunOnPlainPc()
        {
#if UNITY_STANDALONE_WIN && !DISABLESTEAMWORKS
            Assert.IsTrue(typeof(IPlatformServices).IsAssignableFrom(typeof(SteamPlatformServices)), "the adapter compiles for Windows");
#endif
            if (Application.isBatchMode)
                Assert.AreNotEqual("Steam", PlatformServices.Current.PlatformName, "batch mode never installs Steam");
        }

        [Test]
        public void AcceptedInvitesWaitForTheMenuAndExpire()
        {
            try
            {
                PlatformInviteInbox.Clear();
                Assert.IsFalse(PlatformInviteInbox.TryPeek(0, out _));
                Assert.IsTrue(SteamPlatformBootstrap.AcceptLaunchInvite(new[] { "Game.exe", "+ph_join", "abc123" }, 10));
                Assert.IsTrue(PlatformInviteInbox.TryPeek(10 + PlatformInviteInbox.LifetimeSeconds - 1, out var invite));
                Assert.AreEqual("ABC123", invite.JoinCode);
                PlatformInviteInbox.Accept(new PlatformInvite("NEWER1", true), 20);
                Assert.IsTrue(PlatformInviteInbox.TryPeek(21, out invite));
                Assert.AreEqual("NEWER1", invite.JoinCode, "a newer invite replaces the older one");
                Assert.IsFalse(PlatformInviteInbox.TryPeek(20 + PlatformInviteInbox.LifetimeSeconds + 1, out _), "expired");
                Assert.IsFalse(PlatformInviteInbox.HasPending);
                Assert.IsFalse(SteamPlatformBootstrap.AcceptLaunchInvite(new[] { "Game.exe" }, 30));
                Assert.IsFalse(PlatformInviteInbox.HasPending);
            }
            finally { PlatformInviteInbox.Clear(); }

            var code = new PlatformInvite("ABC123", true);
            Assert.AreEqual(PlatformInviteStep.Join, PlatformInviteRules.Decide(true, false, false, false, "", code));
            Assert.AreEqual(PlatformInviteStep.Wait, PlatformInviteRules.Decide(false, false, false, false, "", code), "still loading");
            Assert.AreEqual(PlatformInviteStep.Wait, PlatformInviteRules.Decide(true, true, false, false, "", code), "join or host in progress");
            Assert.AreEqual(PlatformInviteStep.Wait, PlatformInviteRules.Decide(true, false, true, false, "", code), "reconnecting");
            Assert.AreEqual(PlatformInviteStep.Wait, PlatformInviteRules.Decide(false, false, false, true, "ZZZ999", code),
                "never leaves a match (or ends a hosted one) on its own");
            Assert.AreEqual(PlatformInviteStep.AlreadyThere, PlatformInviteRules.Decide(false, false, false, true, "abc123", code));
            Assert.AreEqual(PlatformInviteStep.Wait, PlatformInviteRules.Decide(false, false, false, false, "abc123", code),
                "a stale code with no connection is not 'already there'");
        }
    }
}
#endif
