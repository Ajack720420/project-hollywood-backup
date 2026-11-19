#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace ProjectHollywood.Editor.Tests
{
    public sealed class CarRadioClipTests
    {
        // The broadcast maths runs on the lengths written in CarRadioRules: each one must match its clip, or the stations drift
        // out of step between peers at the end of every song.
        [Test]
        public void EveryStationsSongsAreShippedAtTheLengthTheRulesSay()
        {
            Assert.GreaterOrEqual(CarRadioRules.Count, 3, "a few presets to flick through");
            foreach (var station in CarRadioRules.Stations)
            {
                Assert.IsNotEmpty(station.tracks, station.name + " plays nothing");
                foreach (var track in station.tracks)
                {
                    var clip = Resources.Load<AudioClip>(track.resource);
                    Assert.IsNotNull(clip, $"{station.name}: {track.resource} is not in Resources");
                    Assert.AreEqual(clip.length, track.seconds, .02f, $"{station.name}: {track.title} is {clip.length:0.000} s long, the rules say {track.seconds:0.000} s");
                    Assert.IsFalse(string.IsNullOrEmpty(track.title));
                    Assert.That(track.gain, Is.InRange(.3f, 1.5f));
                    if (track.resource.StartsWith("Audio/Radio/"))
                        Assert.AreEqual(AudioClipLoadType.Streaming, clip.loadType, track.title + " should stream from disk, not sit in memory");
                }
            }
        }

        [Test]
        public void TheTunerAndTheKnobAreShortAndNeverClip()
        {
            foreach (var clip in new[] { CarRadio.Static(), CarRadio.Click() })
            {
                Assert.Less(clip.length, .5f, clip.name + " is a blip, not a sound effect to sit through");
                var data = new float[clip.samples];
                clip.GetData(data, 0);
                float peak = data.Max(Mathf.Abs);
                Assert.Greater(peak, .05f, clip.name + " is silent");
                Assert.LessOrEqual(peak, 1f, clip.name + " clips");
                Assert.Less(Mathf.Abs(data[data.Length - 1]), .02f, clip.name + " ends on a click");
            }
        }
    }

    public sealed partial class ControllerMenuPlayTests
    {
        // The car radio: on in a parked car only once someone sits in it, in step with the broadcast clock, through the car's
        // speakers for riders and muffled from outside, any rider can turn the dial (rate-limited), OFF silences it, and an
        // empty car goes quiet.
        [UnityTest, Timeout(300000)]
        public IEnumerator HangoutCarRadioPlaysForEveryoneAboard()
        {
            yield return StartHangoutForTest(18818);
            var match = MatchStateNetwork.Instance; var local = NetworkPlayerCharacter.LocalPlayer;
            Assert.IsTrue(FindOpenLine(local.transform.position + local.transform.forward * 3f, 12f, out float yaw), "no clear spot in the test arena");
            Vector3 at = local.transform.position + local.transform.forward * 3f + Quaternion.Euler(0, yaw, 0) * Vector3.forward * 3f;
            var car = HangoutVehicles.SpawnServer(0, at, yaw);
            yield return Until(() => car.IsSpawned && car.Radio != null, "the car or its radio never came up", 5);
            Assert.IsTrue(CarRadioRules.Valid(car.Station.Value), "a parked car's radio was left on a station");
            yield return WaitGame(1f);
            Assert.IsFalse(car.Radio.Audible, "an empty car plays nothing");

            // In: the station comes on, through the car's speakers, at the broadcast's place in the song.
            local.TeleportServer(car.transform.position - car.transform.right * 2.3f, yaw + 90f);
            yield return WaitGame(.3f);
            Assert.IsTrue(car.TryEnterServer(local));
            yield return Until(() => car.Radio.Audible, "getting in did not bring the radio on", 8);
            var station = CarRadioRules.Station(car.Station.Value);
            CarRadioRules.Locate(station, CarRadio.Now, out int track, out float expected);
            Assert.AreEqual(Resources.Load<AudioClip>(station.tracks[track].resource), car.Radio.Clip, "the station's own song");
            float gap = Mathf.Abs(car.Radio.PlayingSeconds - expected);
            if (station.tracks.Length == 1) gap = Mathf.Min(gap, station.tracks[track].seconds - gap);
            Assert.Less(gap, 1.5f, $"playing at {car.Radio.PlayingSeconds:0.00} s, the broadcast is at {expected:0.00} s");
            yield return WaitGame(.5f);
            Assert.Less(car.Radio.SpatialBlend, .05f, "a rider hears it through the speakers, not from a point in the world");
            Assert.Greater(car.Radio.Cutoff, 5000f, "and clearly");

            // The HUD names it.
            var line = local.GetComponentsInChildren<Text>(true).FirstOrDefault(t => t.name == "Car radio");
            Assert.IsNotNull(line, "the hangout HUD has a radio line");
            yield return WaitGame(.6f);
            StringAssert.Contains(station.name, line.text);

            // Turning the dial: next preset; a second turn straight after is ignored, one a moment later counts.
            byte before = car.Station.Value;
            Assert.IsTrue(car.TuneServer(local, 1));
            Assert.AreEqual(CarRadioRules.Step(before, 1), car.Station.Value);
            Assert.IsFalse(car.TuneServer(local, 1), "a mashed button is one turn");
            yield return WaitGame(CarRadioRules.TuneCooldownSeconds + .1f);

            // A friend in the back has the dial too; someone outside doesn't.
            var friend = match.SpawnBotSurvivorServer();
            Still(friend);
            yield return null;
            friend.TeleportServer(car.transform.position + car.transform.right * 2.3f, yaw - 90f);
            yield return WaitGame(.3f);
            var stranger = match.SpawnBotSurvivorServer();
            Still(stranger);
            yield return null;
            Assert.IsFalse(car.TuneServer(stranger, 1), "only riders change the station");
            Assert.IsTrue(car.TryEnterServer(friend));
            // Round to a station that is on, whatever the friend's turn landed on.
            yield return Until(() => car.Radio.Audible, "the radio should be playing before the friend turns it", 8);
            var oldClip = car.Radio.Clip;
            Assert.IsTrue(car.TuneServer(friend, -1), "a passenger can change it");
            for (int i = 0; i < 6 && !CarRadioRules.Valid(car.Station.Value); i++) { yield return WaitGame(CarRadioRules.TuneCooldownSeconds + .05f); car.TuneServer(friend, 1); }
            Assert.IsTrue(CarRadioRules.Valid(car.Station.Value));
            var tuned = CarRadioRules.Station(car.Station.Value);
            int framesAfterTurn = Time.frameCount + 3;
            yield return new WaitUntil(() => Time.frameCount >= framesAfterTurn);
            if (oldClip != null && tuned.tracks.All(t => Resources.Load<AudioClip>(t.resource) != oldClip))
                Assert.IsFalse(car.Radio.Audible && car.Radio.Clip == oldClip, "the old station is cut the moment the dial moves");
            AudioClip Expected() { CarRadioRules.Locate(tuned, CarRadio.Now, out int k, out _); return Resources.Load<AudioClip>(tuned.tracks[k].resource); }
            yield return Until(() => car.Radio.Audible && car.Radio.Clip == Expected(), "the new station's song never came in", 8);

            // Out with the friend still aboard: it keeps playing, now from the car, muffled through its doors.
            local.PerformInteractServer();
            Assert.IsFalse(local.IsRidingVehicle);
            yield return WaitGame(.6f);
            Assert.IsTrue(car.Radio.Audible, "a friend is still in the car");
            Assert.Greater(car.Radio.SpatialBlend, .95f, "from outside it comes from the car");
            Assert.Less(car.Radio.Cutoff, 1500f, "through the doors");
            Assert.AreEqual("", line.text, "no radio line on foot");

            // OFF is a station on the dial too.
            yield return WaitGame(CarRadioRules.TuneCooldownSeconds + .05f);
            for (int i = 0; i < CarRadioRules.Count + 1 && CarRadioRules.Valid(car.Station.Value); i++) { car.TuneServer(friend, 1); yield return WaitGame(CarRadioRules.TuneCooldownSeconds + .05f); }
            Assert.AreEqual(CarRadioRules.Off, car.Station.Value);
            yield return Until(() => !car.Radio.Audible, "OFF did not silence it", 3);

            // Back on, then everyone out: an empty car goes quiet.
            car.TuneServer(friend, 1);
            yield return Until(() => car.Radio.Audible, "back on, it never came back", 8);
            Assert.IsTrue(car.ExitServer(friend));
            yield return Until(() => !car.Radio.Audible, "an empty car kept playing", 3);
        }
    }
}
#endif
