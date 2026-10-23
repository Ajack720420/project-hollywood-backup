#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Audio;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using ProjectHollywood.UI;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectHollywood.Editor.Tests
{
    // Party events (PartyEventRules): the bag, the timing and the beats.
    public sealed class PartyEventRulesTests
    {
        [Test]
        public void TheBagDealsEveryEventBeforeARepeatAndNeverTheSameTwiceRunning()
        {
            var rng = new System.Random(7);
            var bag = new List<PartyEvent>();
            var last = PartyEvent.None;
            var firstRound = new HashSet<PartyEvent>();
            for (int i = 0; i < 200; i++)
            {
                var next = PartyEventRules.Draw(bag, last, rng);
                Assert.AreNotEqual(PartyEvent.None, next);
                Assert.AreNotEqual(last, next, $"draw {i} repeated {next}");
                if (i < PartyEventRules.All.Length) firstRound.Add(next);
                last = next;
            }
            Assert.AreEqual(PartyEventRules.All.Length, firstRound.Count, "a match sees every event before any repeats");
        }

        [Test]
        public void EventsAreSpacedAndBeatsLandOnTheirClock()
        {
            var rng = new System.Random(3);
            for (int i = 0; i < 50; i++)
            {
                Assert.That(PartyEventRules.FirstDelay(rng), Is.InRange(PartyEventRules.FirstAfterSeconds, PartyEventRules.FirstAfterSeconds + PartyEventRules.FirstJitterSeconds));
                Assert.That(PartyEventRules.NextDelay(rng), Is.InRange(PartyEventRules.GapSeconds, PartyEventRules.GapSeconds + PartyEventRules.GapJitterSeconds));
            }
            foreach (var e in PartyEventRules.All)
            {
                Assert.Greater(PartyEventRules.Duration(e), 10f);
                Assert.IsNotEmpty(PartyEventRules.Title(e)); Assert.IsNotEmpty(PartyEventRules.Announcement(e));
                Assert.IsNotEmpty(PartyEventRules.Hint(e, true)); Assert.IsNotEmpty(PartyEventRules.Hint(e, false));
            }
            // Ticking a 20 s event down at 30 fps: a beat right away, then one every 4 s.
            float duration = 20f, left = duration; int beats = 0;
            while (left > 0f) { float before = left; left = Mathf.Max(0f, left - 1f / 30f); if (PartyEventRules.Beat(before, left, duration, 4f)) beats++; }
            Assert.AreEqual(5, beats, "beats at 0, 4, 8, 12 and 16 s");
            Assert.IsFalse(PartyEventRules.HelpsGuests(PartyEvent.SecuritySweep));
            Assert.IsTrue(PartyEventRules.HelpsGuests(PartyEvent.BassDrop));
        }

        [Test]
        public void TheLoadingScreenHasTipsForTheNewMechanics()
        {
            Assert.GreaterOrEqual(LoadingScreen.Tips.Length, 12);
            foreach (var e in PartyEventRules.All)
                Assert.IsTrue(LoadingScreen.Tips.Any(t => t.Contains(PartyEventRules.Title(e))), $"a tip about {e}");
        }
    }

    // Party events in a hosted Detroit match: each one runs, does what it says and leaves the scene as it found it;
    // the party music plays from its speakers and swells on a bass drop; the loading screen gets out of the way.
    public sealed partial class ControllerMenuPlayTests
    {
        [UnityTest, Timeout(900000)]
        public IEnumerator PartyEventsPartyMusicAndTheLoadingScreen()
        {
            yield return StartExpandedMatch(7916);
            var match = MatchStateNetwork.Instance;
            var diddy = NetworkPlayerCharacter.LocalPlayer; var guest = BotSurvivor();
            diddy.GetComponent<HunterBotController>().enabled = false;
            guest.GetComponent<SurvivorTactics>().enabled = false;
            Vector3 court = FloorAt(new Vector3(103, 0, -14));
            diddy.TeleportServer(court, 0f); guest.TeleportServer(court + Vector3.forward * 20f, 0f);
            yield return GameFrames(3);
            Assert.AreEqual(PartyEvent.None, match.PartyEventNow.Value, "nothing happens in the first minute");
            var presenter = Object.FindFirstObjectByType<PartyEventPresenter>();
            Assert.IsNotNull(presenter, "the party event presenter is up");

            // The party music: three speakers, in the map.
            var music = AudioManager.Instance != null ? AudioManager.Instance.GetComponent<PartyMusicDirector>() : null;
            Assert.IsNotNull(music, "the music director rides along with the audio manager");
            yield return Within(() => music.PlayingSpeakers == 3, 3f);
            Assert.AreEqual(3, music.PlayingSpeakers, "club, lounge and pool bar speakers are playing");

            // Blackout: the lights go down and come back exactly as they were; AI Diddy sees less meanwhile.
            var lamp = Object.FindObjectsByType<Light>(FindObjectsSortMode.None)
                .First(l => l.enabled && l.type != LightType.Directional && l.intensity > 0f && presenter.RunsOnMains(l));
            float lampIntensity = lamp.intensity;
            match.StartPartyEventServer(PartyEvent.Blackout);
            yield return GameSeconds(1.5f);
            Assert.AreEqual(1f, presenter.Darkness, .01f, "the power is out");
            Assert.Less(lamp.intensity, lampIntensity * .2f, "the lamps are dark");
            Assert.AreEqual(PartyEventRules.BlackoutSightFactor, MatchStateNetwork.SightFactor, 1e-4f);
            CaptureMenu("party_event_chip", "Party event canvas");
            match.PartyEventLeft.Value = .05f;
            yield return Within(() => match.PartyEventNow.Value == PartyEvent.None, 1f);
            yield return Within(() => presenter.Darkness <= 0f, 2f);
            Assert.AreEqual(lampIntensity, lamp.intensity, 1e-4f, "the lamp is back exactly as it was");
            Assert.AreEqual(1f, MatchStateNetwork.SightFactor, "sight is back to normal");

            // Bass drop: rings carry half as far, and the music swells.
            var heard = new List<float>();
            System.Action<Vector3, float> onRing = (p, r) => heard.Add(r);
            MatchStateNetwork.RingHeard += onRing;
            try
            {
                match.StartPartyEventServer(PartyEvent.BassDrop);
                yield return GameFrames(2);
                match.RingAtServer(court);
                yield return Within(() => heard.Count > 0, 1f);
                Assert.AreEqual(ReceiptRules.RingHearingRange * PartyEventRules.BassDropHearingFactor, heard[0], 1e-3f, "the bass drowns the ring");
                yield return GameSeconds(1f);
                Assert.Greater(music.BassLevel, .5f, "the music swells");
                Debug.Log($"[PartyEvents] the bass drop light show drives {presenter.PartyLightCount} lights");
                Assert.Greater(presenter.PartyLightCount, 0, "the party lights pump with the bass");
            }
            finally { MatchStateNetwork.RingHeard -= onRing; }

            // Paparazzi: the flashes find Diddy and put a marker on him for the guests.
            var flashes = new List<Vector3>();
            System.Action<Vector3> onFlash = p => flashes.Add(p);
            MatchStateNetwork.PaparazziFlashed += onFlash;
            try
            {
                match.StartPartyEventServer(PartyEvent.Paparazzi);
                yield return Within(() => flashes.Count > 0, 1f);
                Assert.Less(Vector3.Distance(flashes[0], diddy.transform.position), 1.5f, "the flash went off on Diddy");
                Assert.IsTrue(PartyEventPresenter.Pings.Any(p => !p.forDiddy && p.label == "DIDDY"), "guests get a marker on him");
            }
            finally { MatchStateNetwork.PaparazziFlashed -= onFlash; }

            // Security sweep: a pass shows Diddy the guest out in the open.
            var passes = new List<Vector3[]>();
            System.Action<Vector3[]> onSweep = seen => passes.Add(seen);
            MatchStateNetwork.SweepSeen += onSweep;
            try
            {
                match.StartPartyEventServer(PartyEvent.SecuritySweep);
                yield return Within(() => passes.Count > 0, 1f);
                Assert.IsTrue(passes[0].Any(p => Vector3.Distance(p, guest.transform.position) < 1.5f), "the sweep saw the guest");
                Assert.IsTrue(PartyEventPresenter.Pings.Any(p => p.forDiddy && p.label == "SEEN"), "Diddy gets a marker on them");

                // A bot guest standing by a closet ducks into it while the cameras sweep.
                var closet = Object.FindObjectsByType<ProjectHollywood.Interaction.HidingSpotInteractable>(FindObjectsSortMode.None)
                    .First(s => s.IsSpawned && !s.IsOccupied.Value && SurvivorTactics.Approach(s) != null);
                guest.TeleportServer(SurvivorTactics.Approach(closet).position, 0f);
                yield return GameFrames(3);
                guest.GetComponent<SurvivorTactics>().enabled = true;
                yield return Within(() => guest.IsHidden.Value, 8f);
                guest.GetComponent<SurvivorTactics>().enabled = false;
                Assert.IsTrue(guest.IsHidden.Value, "the bot hid from the sweep");
            }
            finally { MatchStateNetwork.SweepSeen -= onSweep; }

            // Hype man: Diddy is a quarter faster while it's on.
            match.PartyEventLeft.Value = .05f;
            yield return Within(() => match.PartyEventNow.Value == PartyEvent.None, 1f);
            diddy.TeleportServer(court, 0f); yield return GameFrames(3);
            Vector3 from = diddy.transform.position;
            yield return Sprint(diddy, .8f);
            float plain = Vector3.Distance(from, diddy.transform.position);
            match.StartPartyEventServer(PartyEvent.HypeMan);
            diddy.TeleportServer(court, 0f); yield return GameFrames(3);
            from = diddy.transform.position;
            yield return Sprint(diddy, .8f);
            float hyped = Vector3.Distance(from, diddy.transform.position);
            Debug.Log($"[PartyEvents] 0.8 s sprint: {plain:F2} m plain, {hyped:F2} m hyped");
            Assert.Greater(hyped, plain * 1.12f, "the hype man speeds him up");

            // The raid stops whatever is on.
            match.Raid.Value = RaidStage.Incoming;
            yield return Within(() => match.PartyEventNow.Value == PartyEvent.None, 1f);
            Assert.AreEqual(PartyEvent.None, match.PartyEventNow.Value, "the raid is the finale");
            match.Raid.Value = RaidStage.None;

            // The loading screen goes away by itself once you're standing in the match.
            yield return LoadingScreenFades();
        }

        static IEnumerator LoadingScreenFades()
        {
            bool enabled = LoadingScreen.Enabled;
            LoadingScreen.Enabled = true;
            try
            {
                LoadingScreen.Show();
                Assert.IsTrue(LoadingScreen.Visible, "it comes up");
                CaptureMenu("loading_screen", "Loading canvas");
                float until = Time.realtimeSinceStartup + 3f;
                while (LoadingScreen.Visible && Time.realtimeSinceStartup < until) yield return null;
                Assert.IsFalse(LoadingScreen.Visible, "and fades once the player is spawned");
            }
            finally { LoadingScreen.Enabled = enabled; }
        }

        // Review sheet (opt in): the street and the club as they are, in the blackout, and on a bass drop's kick, written
        // to Recordings/PartyEvents_2026-10-22/events.png with each shot's mean brightness in the log.
        [UnityTest, Explicit, Timeout(900000)]
        public IEnumerator PartyEventsContactSheet()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) Assert.Ignore("Needs a graphics device.");
            yield return StartExpandedMatch(7918);
            var match = MatchStateNetwork.Instance;
            NetworkPlayerCharacter.LocalPlayer.GetComponent<HunterBotController>().enabled = false;
            yield return GameSeconds(2f);
            var views = new (string name, Vector3 at, Vector3 euler)[]
            {
                ("street", new Vector3(0f, 2.4f, -32f), new Vector3(6f, 20f, 0f)),
                ("club", new Vector3(0f, -4.9f, 148f), new Vector3(8f, 0f, 0f)),
            };
            const int width = 640, height = 360;
            var camGo = new GameObject("Party events capture camera"); var cam = camGo.AddComponent<Camera>();
            cam.allowHDR = true; UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(cam).renderPostProcessing = true;
            var rt = new RenderTexture(width, height, 24); cam.targetTexture = rt; cam.enabled = false; cam.fieldOfView = 60f;
            var grabber = camGo.AddComponent<FrameGrabber>(); grabber.cam = cam; grabber.rt = rt;
            var shots = new List<Texture2D>();
            IEnumerator Shoot(string label)
            {
                foreach (var view in views)
                {
                    camGo.transform.SetPositionAndRotation(view.at, Quaternion.Euler(view.euler));
                    grabber.done = false; grabber.requested = true;
                    while (!grabber.done) yield return null;
                    shots.Add(grabber.result);
                    float mean = grabber.result.GetPixels().Average(c => c.grayscale);
                    Debug.Log($"[PartyEvents] {label} / {view.name}: mean brightness {mean:F3}");
                }
            }
            yield return Shoot("normal");
            match.StartPartyEventServer(PartyEvent.Blackout);
            yield return GameSeconds(1.6f);
            yield return Shoot("blackout");
            match.PartyEventLeft.Value = .05f;
            yield return GameSeconds(1.5f);
            match.StartPartyEventServer(PartyEvent.BassDrop);
            yield return GameSeconds(1.2f);
            var presenter = Object.FindFirstObjectByType<PartyEventPresenter>();
            Debug.Log($"[PartyEvents] light show lights: {presenter.PartyLightCount}");
            yield return Shoot("bass drop");
            int rows = shots.Count / 2;
            var sheet = new Texture2D(width * 2, height * rows, TextureFormat.RGB24, false);
            for (int i = 0; i < shots.Count; i++)
                sheet.SetPixels(i % 2 * width, (rows - 1 - i / 2) * height, width, height, shots[i].GetPixels());
            sheet.Apply();
            string folder = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "../Recordings/PartyEvents_2026-10-22"));
            System.IO.Directory.CreateDirectory(folder);
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(folder, "events.png"), sheet.EncodeToPNG());
            Object.Destroy(camGo); Object.Destroy(rt);
        }
    }
}
#endif
