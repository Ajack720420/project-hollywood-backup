#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using ProjectHollywood.Audio;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using ProjectHollywood.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace ProjectHollywood.Editor.Tests
{
    public sealed class ChaseTests
    {
        [Test]
        public void TheHunterSeesWhatIsInFrontAndCloseButNotBehindOrFar()
        {
            Vector3 eye = Vector3.up * 1.6f, forward = Vector3.forward;
            Assert.IsTrue(ChaseRules.InView(eye, forward, new Vector3(2, 1, 12), false));
            Assert.IsFalse(ChaseRules.InView(eye, forward, new Vector3(0, 1, -10), false), "Behind him");
            Assert.IsTrue(ChaseRules.InView(eye, forward, new Vector3(0, 1, -2), false), "Too close to slip past");
            Assert.IsFalse(ChaseRules.InView(eye, forward, new Vector3(0, 1, 25), false), "Past his view range in the dark");
            Assert.IsTrue(ChaseRules.InView(eye, forward, new Vector3(0, 1, 25), true), "A lit flashlight carries further");
        }

        [Test]
        public void HeatClimbsFasterUpCloseAndCoolsOverAFewSeconds()
        {
            float SecondsToChase(float distance)
            {
                float heat = 0, t = 0;
                while (!ChaseRules.Chasing(false, heat) && t < 10) { heat = ChaseRules.Step(heat, true, distance, .02f); t += .02f; }
                return t;
            }
            Assert.Less(SecondsToChase(2), .4f, "Point blank is an instant chase");
            Assert.That(SecondsToChase(19), Is.InRange(.6f, 1.6f), "At the edge of view a glimpse is not yet a chase");
            float cool = 1f, seconds = 0;
            while (ChaseRules.Chasing(true, cool) && seconds < 20) { cool = ChaseRules.Step(cool, false, 0, .02f); seconds += .02f; }
            Assert.That(seconds, Is.InRange(3f, 5f), "Breaking sight for about four seconds loses him");
        }

        [Test]
        public void ChaseStateHasHysteresisAndMusicFollowsIt()
        {
            Assert.IsFalse(ChaseRules.Chasing(false, .4f));
            Assert.IsTrue(ChaseRules.Chasing(false, .6f));
            Assert.IsTrue(ChaseRules.Chasing(true, .2f), "Once on, a dip in heat keeps the chase");
            Assert.IsFalse(ChaseRules.Chasing(true, .02f));
            Assert.AreEqual(0f, ChaseRules.MusicLevel(.9f, false));
            Assert.Greater(ChaseRules.MusicLevel(1f, true), ChaseRules.MusicLevel(.3f, true));
            Assert.AreEqual(100, ChaseRules.Publish(5f)); Assert.AreEqual(0, ChaseRules.Publish(-1f));
        }

        [Test]
        public void ANearMissIsCloseAndInFront()
        {
            Assert.IsTrue(ChaseRules.NearMiss(Vector3.zero, Vector3.forward, new Vector3(0, 0, 2.8f), 2f));
            Assert.IsFalse(ChaseRules.NearMiss(Vector3.zero, Vector3.forward, new Vector3(0, 0, 4f), 2f), "Too far to feel it");
            Assert.IsFalse(ChaseRules.NearMiss(Vector3.zero, Vector3.forward, new Vector3(0, 0, -2f), 2f), "Behind the swing");
        }

        [Test]
        public void ChaseThemePicksUpWhereTheLastChaseLeftOff()
        {
            const float length = 193.17f;
            Assert.AreEqual(0f, ChaseRules.ThemeStart(0f, length), "the first chase starts at the top");
            Assert.AreEqual(0f, ChaseRules.ThemeStart(1f, length), "never before the start");
            Assert.AreEqual(28.5f, ChaseRules.ThemeStart(30f, length), .001f, "a beat or two back, so the entry has something under it");
            Assert.AreEqual(0f, ChaseRules.ThemeStart(length - 5f, length), "past the fade-out it starts over");
            Assert.AreEqual(0f, ChaseRules.ThemeStart(float.NaN, length));
            Assert.AreEqual(0f, ChaseRules.ThemeStart(30f, 10f), "a clip too short to have a middle always starts at the top");
        }

        [Test]
        public void TheMenuAndChaseThemesShipWithTheirLoopPoints()
        {
            var menu = Resources.Load<AudioClip>("Audio/Music/MenuTheme");
            Assert.IsNotNull(menu, "Bouncy Trap Run is the menu music"); Assert.AreEqual(2, menu.channels);
            Assert.AreEqual(ProjectHollywood.Audio.PartyMusicDirector.MenuLoopSeconds, menu.length, .01f, "cut at its loop point");
            Assert.AreEqual(64f, ProjectHollywood.Audio.PartyMusicDirector.MenuBpm * menu.length / 60f, .01f, "64 beats, so the menu stage pulses on them");
            Assert.AreEqual(AudioClipLoadType.CompressedInMemory, ((AudioImporter)AssetImporter.GetAtPath("Assets/_Project/Resources/Audio/Music/MenuTheme.ogg")).defaultSampleSettings.loadType);

            var chase = Resources.Load<AudioClip>("Audio/Music/ChaseTheme");
            Assert.IsNotNull(chase, "Sombras que caminhan is the chase music"); Assert.AreEqual(2, chase.channels);
            Assert.AreEqual(193.17f, chase.length, .05f);
            var importer = (AudioImporter)AssetImporter.GetAtPath("Assets/_Project/Resources/Audio/Music/ChaseTheme.ogg");
            Assert.AreEqual(AudioClipLoadType.CompressedInMemory, importer.defaultSampleSettings.loadType, "3 minutes of PCM would be 37 MB");
            Assert.IsTrue(importer.defaultSampleSettings.preloadAudioData, "loaded with the match, so the first chase never waits for it");
        }

        [Test]
        public void ChaseMusicShipsAsASeamlessStereoLoopWithItsCues()
        {
            var loop = Resources.Load<AudioClip>("Audio/Music/ChaseLoop");
            Assert.IsNotNull(loop); Assert.AreEqual(2, loop.channels); Assert.AreEqual(8f, loop.length, .02f);
            var data = new float[loop.samples * 2];
            Assert.IsTrue(loop.GetData(data, 0), "PCM, decompressed on load");
            float maxStep = 0;
            for (int i = 2; i < data.Length; i++) maxStep = Mathf.Max(maxStep, Mathf.Abs(data[i] - data[i - 2]));
            float seam = Mathf.Max(Mathf.Abs(data[0] - data[data.Length - 2]), Mathf.Abs(data[1] - data[data.Length - 1]));
            Assert.LessOrEqual(seam, maxStep, "The loop point must be no harder than an ordinary sample step");
            Assert.IsNotNull(Resources.Load<AudioClip>("Audio/Music/ChaseStinger"));
            Assert.IsNotNull(Resources.Load<AudioClip>("Audio/Music/ChaseEscape"));
        }
    }

    public sealed partial class ControllerMenuPlayTests
    {
        [UnityTest]
        public IEnumerator ChasesStartWithAStingerEndWhenSightIsBrokenAndCloseCallsSpikeThem()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("Needs a graphics device.");
            yield return StartCloudValidationMatch(1);
            var hunter = NetworkPlayerCharacter.LocalPlayer;
            var survivor = Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None)
                .Single(p => p.IsSpawned && p.Role.Value == PlayerRole.Survivor);
            var chase = hunter.GetComponentInChildren<ChasePresentation>();
            Assert.IsNotNull(chase, "The local player should carry the chase presentation");
            Vector3 open = FindOpenSpot(hunter.transform.position, out _);

            // Out of sight: no chase.
            hunter.TeleportServer(open + new Vector3(0, .05f, 0), 0);
            survivor.TeleportServer(open + new Vector3(0, .05f, -5f), 0);
            yield return Frames(30);
            Assert.AreEqual(0, survivor.ChaseHeat.Value, "A survivor behind the hunter is not being chased");

            // In view: the chase starts on both sides, with the stinger, banner and music.
            survivor.TeleportServer(open + new Vector3(0, .05f, 8f), 180);
            yield return Until(() => survivor.ChaseHeat.Value >= 60, "Being in front of the hunter should start a chase", 4);
            yield return Until(() => chase.Chasing, "The hunter's side should see the chase start", 3);
            Assert.AreEqual(1, chase.StingersPlayed);
            Assert.AreEqual("TARGET SPOTTED", chase.Banner);
            yield return Until(() => chase.MusicLevel > .2f, "Chase music should come up", 3);
            yield return Until(() => chase.MusicPlaying, "The chase theme should be playing", 5);
            Assert.AreEqual("ChaseTheme", chase.MusicClipName, "The chase plays Sombras que caminhan");

            // Breaking sight: the heat cools and the chase is lost.
            yield return new WaitForSecondsRealtime(2.1f);
            survivor.TeleportServer(open + new Vector3(0, .05f, -5f), 0);
            yield return Until(() => survivor.ChaseHeat.Value == 0, "Out of sight, the chase should cool off", 8);
            yield return Until(() => !chase.Chasing && chase.EscapesPlayed == 1, "The hunter should be told he lost them", 3);
            Assert.AreEqual("LOST THEM", chase.Banner);

            // Close call: an axe that just misses spikes the survivor's chase without hurting them.
            float reach = GameConfig.Instance.hunterMeleeRange;
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            yield return new WaitForSecondsRealtime(.5f);
            survivor.TeleportServer(open + new Vector3(0, .05f, reach + CombatAimRules.AxeLungeReach + .8f), 180);
            Physics.SyncTransforms();
            typeof(NetworkPlayerCharacter).GetField("_chaseSightAt", flags).SetValue(survivor, Time.time + 100f); // isolate from sight
            typeof(NetworkPlayerCharacter).GetField("_chaseHeat", flags).SetValue(survivor, 0f);
            typeof(NetworkPlayerCharacter).GetField("_chaseSeen", flags).SetValue(survivor, false);
            int health = survivor.Health.Value;
            hunter.PerformPrimaryAttackServer();
            yield return Until(() => hunter.ActionElapsed >= CombatTimeline.AxeContact + CombatAimRules.MeleeActiveWindow + .03f || !hunter.ActionBusy, "The swing did not finish its active window", 3);
            Assert.AreEqual(health, survivor.Health.Value, "The axe should have missed");
            Assert.GreaterOrEqual(survivor.ChaseHeatServer, ChaseRules.NearMissHeat - .05f, "A close call should spike the chase");

            // Death cam fix: a seeded spectator target survives the rescan instead of falling to the lowest id.
            typeof(NetworkPlayerCharacter).GetField("_spectatedId", flags).SetValue(hunter, survivor.NetworkObjectId);
            typeof(NetworkPlayerCharacter).GetField("_nextSpectateScan", flags).SetValue(hunter, 0f);
            Assert.AreSame(survivor, hunter.SpectatorTarget(), "The seeded spectator target should be kept");
        }

        [UnityTest]
        public IEnumerator DiddyHearsAGuestWalkingJustBeyondTheGuestsOwnHearingRange()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("Needs a graphics device.");
            yield return StartCloudValidationMatch(1);
            var hunter = NetworkPlayerCharacter.LocalPlayer;
            var survivor = Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None)
                .Single(p => p.IsSpawned && p.Role.Value == PlayerRole.Survivor);
            var director = StealthAudioDirector.Instance;
            Assert.IsNotNull(director, "Diddy's footstep ears are up");
            if (hunter.GetComponent<HunterBotController>() != null) hunter.GetComponent<HunterBotController>().enabled = false;
            if (survivor.GetComponent<SurvivorTactics>() != null) survivor.GetComponent<SurvivorTactics>().enabled = false;

            // A guest walking away, starting a little beyond the 14 m a guest would hear a walker.
            var walk = StealthAudioRules.StepProfile(PlayerRole.Survivor, false, false, false);
            float start = walk.Range + 1.5f;
            Vector3 open = FindOpenSpot(hunter.transform.position, out _);
            bool Floor(Vector3 at, out Vector3 point)
            {
                bool hit = Physics.Raycast(new Vector3(at.x, open.y + .6f, at.z), Vector3.down, out var floor, 1.5f, ~0, QueryTriggerInteraction.Ignore);
                point = hit ? floor.point : at; return hit;
            }
            Vector3 from = default, away = default; bool found = false;
            for (int angle = 0; angle < 360 && !found; angle += 15)
            {
                Vector3 direction = Quaternion.Euler(0, angle, 0) * Vector3.forward;
                if (Floor(open + direction * start, out from) && Floor(open + direction * (start + 3f), out _)) { away = direction; found = true; }
            }
            Assert.IsTrue(found, "The validation map needs a straight run of floor 17 m from an open spot");
            float yaw = Quaternion.LookRotation(away).eulerAngles.y;
            hunter.TeleportServer(open + Vector3.up * .05f, 0f);
            survivor.TeleportServer(from + Vector3.up * .05f, yaw);
            yield return Frames(30);
            Assert.Greater(Vector3.Distance(hunter.transform.position, survivor.transform.position), walk.Range, "beyond what a guest's ears reach");
            int before = director.RemoteFootstepDecisions;
            survivor.SetBotInputServer(Vector2.up, yaw, false);
            yield return Until(() => director.RemoteFootstepDecisions > before, "Diddy should hear a guest walking past the guests' own range", 4);
            survivor.SetBotInputServer(Vector2.zero, yaw, false);
            Assert.AreEqual(walk.Range * StealthAudioRules.HunterEarsRange, director.LastStepRange, .01f, "the step carries 30% further to Diddy");
        }
    }
}
#endif
