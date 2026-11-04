#if UNITY_EDITOR
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using UnityEngine;

namespace ProjectHollywood.Editor.Tests
{
    public sealed class HangoutTvRulesTests
    {
        [TestCase("youtube.com", "https://youtube.com")]
        [TestCase("  https://m.youtube.com/watch?v=abc123  ", "https://m.youtube.com/watch?v=abc123")]
        [TestCase("http://example.com/page", "https://example.com/page")]
        [TestCase("HTTPS://Twitch.tv/somebody", "https://Twitch.tv/somebody")]
        [TestCase("example.com:8443/live", "https://example.com:8443/live")]
        [TestCase("funny cat videos", "https://m.youtube.com/results?search_query=funny%20cat%20videos")]
        [TestCase("lofi", "https://m.youtube.com/results?search_query=lofi")]
        public void TypedAddressesAndSearchesBecomeSafePages(string typed, string expected)
        {
            Assert.IsTrue(HangoutTvRules.CleanUrl(typed, out var url), typed);
            Assert.AreEqual(expected, url);
            Assert.IsTrue(HangoutTvRules.CleanUrl(url, out var again), "a cleaned address stays valid");
            Assert.AreEqual(url, again, "cleaning is stable, so a page never reloads itself on the phone that picked it");
        }

        [TestCase("")]
        [TestCase("   ")]
        [TestCase("javascript:alert(1)")]
        [TestCase("JavaScript:alert(document.cookie)")]
        [TestCase("data:text/html,<b>hi</b>")]
        [TestCase("file:///sdcard/secret.txt")]
        [TestCase("file://localhost/etc/hosts")]
        [TestCase("intent://scan/#Intent;scheme=zxing;end")]
        [TestCase("market://details?id=com.example")]
        [TestCase("ftp://example.com/file")]
        [TestCase("about:blank")]
        [TestCase("https://localhost:8080/")]
        [TestCase("http://127.0.0.1/")]
        [TestCase("192.168.1.1")]
        [TestCase("https://10.0.0.8/admin")]
        [TestCase("https://172.20.4.1/")]
        [TestCase("https://169.254.169.254/latest/meta-data")]
        [TestCase("https://printer.local/")]
        [TestCase("https://[::1]/")]
        [TestCase("https://user:pass@example.com/")]
        [TestCase("https://exa mple.com/")]
        [TestCase("https://example.com/\nnext")]
        public void UnsafeOrLocalAddressesAreRefused(string typed)
        {
            Assert.IsFalse(HangoutTvRules.CleanUrl(typed, out var url), typed);
            Assert.IsNull(url);
        }

        [Test]
        public void AddressesFitTheReplicatedString()
        {
            Assert.IsFalse(HangoutTvRules.CleanUrl("https://example.com/" + new string('a', 490), out _));
            Assert.IsTrue(HangoutTvRules.CleanUrl("https://example.com/" + new string('a', 400), out var url));
            Assert.LessOrEqual(System.Text.Encoding.UTF8.GetByteCount(url), HangoutTvRules.MaxUrlBytes);
            // Searches are escaped, so even emoji fit the byte budget or are refused, never cut off.
            if (HangoutTvRules.CleanUrl(new string('é', 120) + " x", out var search))
                Assert.LessOrEqual(System.Text.Encoding.UTF8.GetByteCount(search), HangoutTvRules.MaxUrlBytes);
            foreach (var site in HangoutTvRules.QuickSites) Assert.IsTrue(HangoutTvRules.CleanUrl(site, out _), site);
            Assert.AreEqual(HangoutTvRules.QuickSites.Length, HangoutTvRules.QuickSiteNames.Length);
        }

        [TestCase("https://m.youtube.com/watch?v=x", "youtube.com")]
        [TestCase("https://www.twitch.tv/somebody", "twitch.tv")]
        [TestCase("https://m.co/", "m.co")]
        [TestCase("not a url", "")]
        public void TheScreenNamesTheSite(string url, string site) => Assert.AreEqual(site, HangoutTvRules.SiteName(url));

        [Test]
        public void TheRoomFollowsTheRemote()
        {
            var state = HangoutTvRules.NewPage(new HangoutTvState { placed = true }, 7, 100.0);
            Assert.IsFalse(state.synced, "a new page just plays on every phone");
            Assert.AreEqual(7UL, state.driver);

            // The first press uses the presser's own video position; without one (a PC), the time since the page opened.
            var paused = HangoutTvRules.Apply(state, HangoutTvCommand.PlayPause, 130.0, 27.5f, 100.0);
            Assert.IsTrue(paused.synced && paused.paused);
            Assert.AreEqual(27.5f, paused.mediaTime, .001f);
            Assert.AreEqual(27.5f, HangoutTvRules.Expected(paused, 500.0), .001f, "a paused room stays put");
            var fromPc = HangoutTvRules.Apply(state, HangoutTvCommand.PlayPause, 130.0, -1f, 100.0);
            Assert.AreEqual(30f, fromPc.mediaTime, .001f);

            var playing = HangoutTvRules.Apply(paused, HangoutTvCommand.PlayPause, 140.0, 999f, 100.0);
            Assert.IsFalse(playing.paused);
            Assert.AreEqual(27.5f, playing.mediaTime, .001f, "once synced, the room's own position wins over the presser's");
            Assert.AreEqual(33.5f, HangoutTvRules.Expected(playing, 146.0), .001f);

            var skipped = HangoutTvRules.Apply(playing, HangoutTvCommand.Forward, 146.0, -1f, 100.0);
            Assert.AreEqual(43.5f, skipped.mediaTime, .001f);
            var back = HangoutTvRules.Apply(skipped, HangoutTvCommand.Back, 146.0, -1f, 100.0);
            Assert.AreEqual(33.5f, back.mediaTime, .001f);
            var start = back;
            for (int i = 0; i < 4; i++) start = HangoutTvRules.Apply(start, HangoutTvCommand.Back, 146.0, -1f, 100.0);
            Assert.AreEqual(0f, start.mediaTime, "never before the start");
            var restart = HangoutTvRules.Apply(paused, HangoutTvCommand.Restart, 150.0, -1f, 100.0);
            Assert.IsFalse(restart.paused); Assert.AreEqual(0f, restart.mediaTime);
            Assert.AreEqual(state, HangoutTvRules.Apply(state, HangoutTvCommand.None, 150.0, 3f, 100.0));
            Assert.AreEqual(0f, HangoutTvRules.Expected(new HangoutTvState { serverTime = 50.0 }, 10.0), "a clock behind the room never goes negative");
        }

        [Test]
        public void VolumeFadesWithDistance()
        {
            Assert.AreEqual(1f, HangoutTvRules.VolumeAt(0f));
            Assert.AreEqual(1f, HangoutTvRules.VolumeAt(HangoutTvRules.FullVolumeDistance));
            Assert.AreEqual(.5f, HangoutTvRules.VolumeAt((HangoutTvRules.FullVolumeDistance + HangoutTvRules.SilentDistance) * .5f), .001f);
            Assert.AreEqual(0f, HangoutTvRules.VolumeAt(HangoutTvRules.SilentDistance + 10f));
        }

        [Test]
        public void TheSyncScriptIsValidJavaScriptInEveryLanguage()
        {
            var culture = System.Threading.Thread.CurrentThread.CurrentCulture;
            try
            {
                // A comma decimal separator would turn 12.5 into "12,5" and break the script on phones set to German.
                System.Threading.Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
                string synced = HangoutTvRules.SyncScript(true, 12.5f, false, .25f, false);
                StringAssert.Contains("m.currentTime=12.5;", synced);
                StringAssert.Contains("m.volume=0.25;", synced);
                StringAssert.Contains("m.play()", synced);
                StringAssert.DoesNotContain(",5", synced);
                string paused = HangoutTvRules.SyncScript(true, 3f, true, 2f, true);
                StringAssert.Contains("m.pause()", paused);
                StringAssert.Contains("m.muted=true;", paused);
                StringAssert.Contains("m.volume=1;", paused, "volume is clamped");
                string loose = HangoutTvRules.SyncScript(false, 3f, true, .5f, false);
                StringAssert.DoesNotContain("m.currentTime=3", loose, "an unsynced room never seeks anyone to the room's clock");
                StringAssert.DoesNotContain("pause()", loose);
                foreach (var script in new[] { synced, paused, loose })
                {
                    Assert.AreEqual(script.Split('(').Length, script.Split(')').Length, script);
                    Assert.AreEqual(script.Split('{').Length, script.Split('}').Length, script);
                    StringAssert.EndsWith("return m.currentTime;})()", script);
                }
            }
            finally { System.Threading.Thread.CurrentThread.CurrentCulture = culture; }
        }

        [Test]
        public void LiveStreamsStayNearTheirNewestPartInsteadOfFollowingTheClock()
        {
            string script = HangoutTvRules.SyncScript(true, 500f, false, 1f, false);
            int live = script.IndexOf("if(!isFinite(m.duration)", System.StringComparison.Ordinal);
            int seek = script.IndexOf("m.currentTime=500", System.StringComparison.Ordinal);
            Assert.Greater(live, 0, "live streams are recognised");
            Assert.Greater(seek, live, "the room-clock seek only happens after the live check returned");
            StringAssert.Contains("return -2;}", script, "a live stream reports itself instead of a time");
            StringAssert.Contains("m.seekable.end(m.seekable.length-1)", script);
            StringAssert.Contains($"e-m.currentTime>{HangoutTvRules.LiveLag}", script);
            StringAssert.Contains($"e-{HangoutTvRules.LiveEdge}", script);
            StringAssert.Contains("if(m.paused)m.play()", script.Substring(live, seek - live), "the room's play / pause still applies live");
            string loose = HangoutTvRules.SyncScript(false, 0f, true, 1f, false);
            int looseLive = loose.IndexOf("if(!isFinite(m.duration)", System.StringComparison.Ordinal);
            StringAssert.DoesNotContain("m.pause()", loose.Substring(looseLive), "an unsynced room never pauses anyone");
            StringAssert.Contains("?-3:-1", script, "a page with only an embedded player says so");
        }

        [Test]
        public void TheaterFillsTheTvWithThePlayerAndUndoesItself()
        {
            string on = HangoutTvRules.SyncScript(false, 0f, false, 1f, false, theater: true);
            string off = HangoutTvRules.SyncScript(false, 0f, false, 1f, false, theater: false);
            StringAssert.Contains("data-hangout-tv", on);
            StringAssert.Contains("position:fixed!important", on);
            StringAssert.Contains("object-fit:contain", on);
            StringAssert.Contains("querySelectorAll('iframe')", on, "an embedded player can fill the TV too");
            StringAssert.Contains("removeAttribute('data-hangout-tv')", off);
            StringAssert.Contains("st.remove()", off);
            StringAssert.DoesNotContain("position:fixed", off);
            foreach (var script in new[] { on, off })
            {
                Assert.AreEqual(script.Split('(').Length, script.Split(')').Length, script);
                Assert.AreEqual(script.Split('{').Length, script.Split('}').Length, script);
                Assert.AreEqual(0, (script.Split('\'').Length - 1) % 2, "quotes are balanced");
            }
        }

        [Test]
        public void TheTvDrawsFasterWhileAVideoPlays()
        {
            Assert.AreEqual(HangoutTvRules.IdleFps, HangoutTvRules.FrameRateFor(HangoutTvRules.NoVideo));
            Assert.AreEqual(HangoutTvRules.VideoFps, HangoutTvRules.FrameRateFor(12.5f));
            Assert.AreEqual(HangoutTvRules.VideoFps, HangoutTvRules.FrameRateFor(HangoutTvRules.LiveVideo));
            Assert.AreEqual(HangoutTvRules.VideoFps, HangoutTvRules.FrameRateFor(HangoutTvRules.EmbeddedPlayer));
            StringAssert.StartsWith("LIVE", HangoutTvRules.PlayerNote(HangoutTvRules.LiveVideo));
            StringAssert.StartsWith("EMBEDDED", HangoutTvRules.PlayerNote(HangoutTvRules.EmbeddedPlayer));
            Assert.AreEqual("", HangoutTvRules.PlayerNote(30f));
            Assert.AreEqual("", HangoutTvRules.PlayerNote(HangoutTvRules.NoVideo));
        }

        [Test]
        public void TheRemoteSaysWhatsOnAndWhoHasIt()
        {
            StringAssert.StartsWith("THE TV IS OFF", HangoutTvRules.Status("", "", "", default, 0));
            var state = new HangoutTvState { synced = true, paused = true, mediaTime = 75f };
            Assert.AreEqual("ON THE TV: YOUTUBE.COM · Lofi beats\nPAUSED AT 01:15 · REMOTE: KAI",
                HangoutTvRules.Status("https://m.youtube.com/watch?v=1", "Lofi beats", "Kai", state, 0));
            string longTitle = HangoutTvRules.Status("https://twitch.tv/x", new string('w', 200), "", default, 0);
            Assert.Less(longTitle.Length, 100, "long page titles are trimmed");
        }

        [TestCase("https://twitch.tv", "https://twitch.tv/", true)]
        [TestCase("HTTPS://m.youtube.com/", "https://m.youtube.com", true)]
        [TestCase("https://m.youtube.com/watch?v=a", "https://m.youtube.com/watch?v=b", false)]
        [TestCase("https://Example.com/", "https://example.com/", false)]
        [TestCase("", "", true)]
        [TestCase("", "https://a.com", false)]
        public void ASlashNeverSendsThePageRoundAgain(string a, string b, bool same)
        {
            Assert.AreEqual(same, HangoutTvRules.SamePage(a, b));
            Assert.AreEqual(same, HangoutTvRules.SamePage(b, a));
        }

        [Test]
        public void ThePhoneReportSaysHowTheTvIsDrawingAndWhatWasBlocked()
        {
            StringAssert.Contains("Android", HangoutTvRules.PhoneReport(false, false, false, 0, 0, ""));
            StringAssert.StartsWith("PICTURE: WAITING", HangoutTvRules.PhoneReport(true, false, false, 0, 0, ""));
            Assert.AreEqual("PICTURE: GPU · 24 FPS\nPOP-UPS BLOCKED: 0", HangoutTvRules.PhoneReport(true, true, true, 24, 0, "pop-up"));
            Assert.AreEqual("PICTURE: COMPATIBLE · 9 FPS\nPOP-UPS BLOCKED: 3 (LAST: JUMP TO ANOTHER SITE)",
                HangoutTvRules.PhoneReport(true, true, false, 9, 3, "jump to another site"));
        }

        [Test]
        public void TheRemoteSpeaksLiveAndSaysWhatItsButtonsWillDo()
        {
            var playing = new HangoutTvState { synced = true, mediaTime = 10f, serverTime = 0 };
            var paused = new HangoutTvState { synced = true, paused = true, mediaTime = 10f };
            StringAssert.Contains("\nLIVE", HangoutTvRules.Status("https://twitch.tv/x", "", "", playing, 50, HangoutTvRules.LiveVideo));
            StringAssert.Contains("PAUSED · LIVE", HangoutTvRules.Status("https://twitch.tv/x", "", "", paused, 50, HangoutTvRules.LiveVideo));
            StringAssert.Contains("PLAYING · 01:00", HangoutTvRules.Status("https://a.com/v", "", "", playing, 50, 60f), "a recorded video keeps its clock");
            Assert.AreEqual("PAUSE", HangoutTvRules.PlayLabel(default), "an unsynced page is playing");
            Assert.AreEqual("PAUSE", HangoutTvRules.PlayLabel(playing));
            Assert.AreEqual("PLAY", HangoutTvRules.PlayLabel(paused));
            Assert.IsFalse(HangoutTvRules.CanSkip(HangoutTvRules.LiveVideo));
            Assert.IsTrue(HangoutTvRules.CanSkip(12f));
            Assert.AreEqual("LOADING TWITCH.TV…", HangoutTvRules.Loading("https://m.twitch.tv/"));
        }

        [Test]
        public void TheTvGoesAheadOfWhoeverPlacesIt()
        {
            Vector3 at = HangoutTvRules.PlaceAhead(new Vector3(1f, 0f, 1f), 90f, 5f);
            Assert.Less(Vector3.Distance(at, new Vector3(6f, 0f, 1f)), .0001f);
        }
    }
}
#endif
