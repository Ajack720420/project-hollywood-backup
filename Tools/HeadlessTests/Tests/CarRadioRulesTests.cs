using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Player;
using R = ProjectHollywood.Gameplay.CarRadioRules;

namespace ProjectHollywood.Headless.Tests
{
    // The hangout car radio (CarRadioRules): presets, the shared broadcast clock and how it reads on screen.
    public class CarRadioRulesTests
    {
        [Test]
        public void TheDialGoesRoundThroughOffBothWays()
        {
            Assert.GreaterOrEqual(R.Count, 3);
            byte s = R.Off;
            for (int i = 1; i <= R.Count; i++) { s = R.Step(s, 1); Assert.AreEqual(i, s); }
            Assert.AreEqual(R.Off, R.Step(s, 1), "past the last preset comes OFF");
            Assert.AreEqual(R.Count, R.Step(R.Off, -1), "back from OFF is the last preset");
            Assert.AreEqual(R.Off, R.Step(1, -1));
            Assert.AreEqual(1, R.Step(200, 1), "a number from a newer build counts as OFF");
            Assert.AreEqual(2, R.Step(1, 5), "one press is one step, however it's sent");
        }

        [Test]
        public void AParkedCarIsLeftOnARealStation()
        {
            foreach (float roll in new[] { 0f, .2f, .5f, .99f, 1f, -1f, 2f })
                Assert.IsTrue(R.Valid(R.StartStation(roll)), $"roll {roll}");
            Assert.AreEqual(1, R.StartStation(0f));
            Assert.AreEqual(R.Count, R.StartStation(1f));
        }

        [Test]
        public void ItPlaysOnlyWithSomeoneAboardAndNotWhenOff()
        {
            Assert.IsFalse(R.Plays(0, 1));
            Assert.IsTrue(R.Plays(1, 1));
            Assert.IsFalse(R.Plays(3, R.Off));
            Assert.IsFalse(R.Plays(2, 99));
            Assert.IsNull(R.Station(R.Off));
            Assert.IsNotNull(R.Station(1));
        }

        [Test]
        public void EveryStationIsAPlaylistAndNoSongIsOnTwo()
        {
            var seen = new System.Collections.Generic.HashSet<string>();
            foreach (var s in R.Stations)
            {
                Assert.GreaterOrEqual(s.tracks.Length, 3, s.name + " should rotate songs, not loop one");
                Assert.Greater(s.length, 240.0, s.name + " repeats too soon");
                Assert.That(s.offset, Is.InRange(0.0, s.length), s.name + "'s offset");
                foreach (var t in s.tracks) Assert.IsTrue(seen.Add(t.resource), t.title + " is on two stations");
            }
        }

        [Test]
        public void TheBroadcastIsTheSameEverywhereAndKeepsGoingWhileYouAreAway()
        {
            foreach (var real in R.Stations)
            {
                R.Locate(real, 1000.25, out int a, out float peerA);
                R.Locate(real, 1000.25, out int b, out float peerB);
                Assert.AreEqual(a, b); Assert.AreEqual(peerA, peerB, "two peers with the same clock hear the same moment");
            }
            var station = new RadioStation("90.0", "ONE SONG", 0d, new RadioTrack("x", "X", 54.07f, 1f));
            R.Locate(station, 1000.25, out _, out float atStart);
            R.Locate(station, 1010.25, out _, out float later);
            float moved = (later - atStart + (float)station.length) % (float)station.length;
            Assert.AreEqual(10f, moved, .01f, "ten seconds later it's ten seconds further on");
            R.Locate(station, station.length * 7 + 3.0 - station.offset, out _, out float wrapped);
            Assert.AreEqual(3f, wrapped, .01f, "a loop repeats exactly");
            R.Locate(station, -5.0 - station.offset, out _, out float early);
            Assert.That(early, Is.InRange(0f, (float)station.length), "a clock before zero still lands inside the song");
        }

        [Test]
        public void StationsDontStartTheirSongsTogether()
        {
            for (int i = 0; i < R.Count; i++)
                for (int j = i + 1; j < R.Count; j++)
                {
                    R.Locate(R.Stations[i], 0.0, out _, out float x);
                    R.Locate(R.Stations[j], 0.0, out _, out float y);
                    Assert.IsFalse(x < .5f && y < .5f, $"{R.Stations[i].name} and {R.Stations[j].name} both begin a song at the same moment");
                }
        }

        [Test]
        public void APlaylistWalksSongBySong()
        {
            var playlist = new RadioStation("90.0", "TEST", 0d,
                new RadioTrack("a", "A", 10f, 1f), new RadioTrack("b", "B", 20f, 1f), new RadioTrack("c", "C", 5f, 1f));
            Assert.AreEqual(35.0, playlist.length, 1e-6);
            R.Locate(playlist, 4.0, out int t, out float s); Assert.AreEqual(0, t); Assert.AreEqual(4f, s, 1e-4f);
            R.Locate(playlist, 12.5, out t, out s); Assert.AreEqual(1, t); Assert.AreEqual(2.5f, s, 1e-4f);
            R.Locate(playlist, 33.0, out t, out s); Assert.AreEqual(2, t); Assert.AreEqual(3f, s, 1e-4f);
            R.Locate(playlist, 36.0, out t, out s); Assert.AreEqual(0, t); Assert.AreEqual(1f, s, 1e-4f, "after the last song, the first again");
        }

        [Test]
        public void ASpeakerIsOnlyMovedWhenItHasReallyDrifted()
        {
            Assert.IsFalse(R.NeedsSeek(10f, 10.2f, 54f, true));
            Assert.IsTrue(R.NeedsSeek(10f, 11f, 54f, true));
            Assert.IsFalse(R.NeedsSeek(53.9f, .05f, 54f, true), "across a loop's join the short way round counts");
            Assert.IsTrue(R.NeedsSeek(53.9f, .05f, 54f, false), "a song that doesn't loop has no short way round");
        }

        [Test]
        public void TheScreenNamesTheStationAndTheSong()
        {
            var first = R.Stations[0];
            string line = R.NowPlaying(1, 0.0);
            StringAssert.Contains(first.dial, line);
            StringAssert.Contains(first.name, line);
            StringAssert.Contains(first.tracks[0].title, line);
            Assert.AreEqual("RADIO OFF", R.NowPlaying(R.Off, 0.0));
            Assert.AreSame(first.dial, R.ButtonDetail(1), "the touch button compares its detail by reference");
            Assert.AreSame(R.ButtonDetail(R.Off), R.ButtonDetail(R.Off));
        }

        [Test]
        public void EveryoneInACarHasTheRadioButtonAndItSaysWhatsOn()
        {
            var list = new System.Collections.Generic.List<TouchButton>();
            HangoutTouchRules.FilterContext(list, true, true, false);
            CollectionAssert.AreEqual(new[] { TouchButton.Radio }, list, "a passenger");
            list.Clear();
            HangoutTouchRules.FilterContext(list, true, true, true);
            Assert.AreEqual(TouchButton.Radio, list[list.Count - 1], "the driver too");
            Assert.IsTrue(TouchControlRules.ShowPhoneContext(TouchButton.Radio, false), "never behind MORE");
            var on = TouchControlRules.Look(TouchButton.Radio, new TouchPlayerState { hangout = true, riding = true, radio = 2 });
            Assert.AreEqual("RADIO", on.Label); Assert.AreEqual(R.Stations[1].dial, on.Detail); Assert.IsTrue(on.Lit);
            var off = TouchControlRules.Look(TouchButton.Radio, new TouchPlayerState { hangout = true, riding = true, radio = R.Off });
            Assert.AreEqual("OFF", off.Detail); Assert.IsFalse(off.Lit); Assert.IsTrue(off.Usable);
        }

        [Test]
        public void ItsTheThumpThroughTheDoorsFromOutside()
        {
            Assert.Less(R.OutsideCutoff, 1500f);
            Assert.Greater(R.InsideCutoff, 8000f);
            Assert.Greater(R.CullDistance, R.OutsideMaxDistance, "nothing is cut while it can still be heard");
            Assert.Less(R.TuningGapSeconds, .3f);
        }
    }
}
