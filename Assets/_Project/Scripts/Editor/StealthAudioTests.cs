#if UNITY_EDITOR
using NUnit.Framework;
using System;
using System.Reflection;
using System.Collections.Generic;
using System.Linq;
using System.Collections;
using ProjectHollywood.Audio;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectHollywood.Editor
{
    public class StealthAudioTests
    {
        [Test]
        public void CrouchingShortensHearingRangeAndLowersFootstepLevel()
        {
            var walk = StealthAudioRules.StepProfile(PlayerRole.Survivor, false, false, false);
            var crouch = StealthAudioRules.StepProfile(PlayerRole.Survivor, true, false, false);
            Assert.That(crouch.Range, Is.LessThan(walk.Range / 3f));
            Assert.That(crouch.Gain, Is.LessThan(walk.Gain / 3f));
        }

        [Test]
        public void SprintingHunterIsMoreAudibleAndCloakDampensSteps()
        {
            var walk = StealthAudioRules.StepProfile(PlayerRole.Hunter, false, false, false);
            var sprint = StealthAudioRules.StepProfile(PlayerRole.Hunter, false, true, false);
            var cloak = StealthAudioRules.StepProfile(PlayerRole.Hunter, false, false, true);
            Assert.That(sprint.Range, Is.GreaterThan(walk.Range));
            Assert.That(sprint.Gain, Is.GreaterThan(walk.Gain));
            Assert.That(cloak.Range, Is.LessThan(walk.Range));
            Assert.That(cloak.Gain, Is.LessThan(walk.Gain));
        }

        [Test]
        public void SprintingSurvivorHasGreaterRangeAndGainThanWalking()
        {
            var walk = StealthAudioRules.StepProfile(PlayerRole.Survivor, false, false, false);
            var sprint = StealthAudioRules.StepProfile(PlayerRole.Survivor, false, true, false);
            Assert.That(sprint.Range, Is.GreaterThan(walk.Range));
            Assert.That(sprint.Gain, Is.GreaterThan(walk.Gain));
        }

        [Test]
        public void SteepStairMovementDoesNotTriggerTeleportReset()
        {
            var cadence = new StealthStepCadence();
            Assert.IsFalse(cadence.Sample(Vector3.zero, 0, true, true, 1.5f));
            // 4.5 Hz coarse snapshots down a steep staircase (1.2m horizontal + -1.0m vertical across .22s batches has
            // 3D delta > 1.5m but valid horizontal and vertical stair deltas).
            int steps = 0;
            for (int i = 1; i <= 10; i++)
                if (cadence.Sample(new Vector3(i * 1.2f, i * -1.0f, 0), i * .22, true, true, 1.5f)) steps++;
            Assert.That(steps, Is.GreaterThanOrEqualTo(5));
        }

        [Test]
        public void FootstepPoolStealsQuietestVoiceWhenSaturated()
        {
            var singleton = typeof(AudioManager).GetProperty("Instance", BindingFlags.Public | BindingFlags.Static);
            var previous = AudioManager.Instance;
            var go = new GameObject("FootstepVoiceStealingTest");
            try
            {
                singleton.SetValue(null, null);
                var manager = go.AddComponent<AudioManager>();
                manager.masterVolume = 1f;
                manager.footstepVolume = 1f;
                manager.WarmStealthAudio();
                var sources = (AudioSource[])typeof(AudioManager)
                    .GetField("_footstepVoices", BindingFlags.Instance | BindingFlags.NonPublic)
                    .GetValue(manager);
                Assert.That(sources.Length, Is.EqualTo(12));

                for (int i = 0; i < sources.Length; i++)
                    Assert.IsTrue(manager.PlayStealthFootstep(Vector3.zero, 14f, .1f + i * .01f, i));
                foreach (var src in sources)
                    Assert.That(src.volume, Is.LessThan(.3f));

                Assert.IsTrue(manager.PlayStealthFootstep(Vector3.zero, 14f, .85f, 99));
                Assert.That(sources.Max(s => s.volume), Is.EqualTo(.85f).Within(.001f));

                // A step quieter than every playing voice must not steal any slot.
                Assert.IsFalse(manager.PlayStealthFootstep(Vector3.zero, 14f, .02f, 100));
                Assert.That(sources.Min(s => s.volume), Is.GreaterThanOrEqualTo(.109f));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
                singleton.SetValue(null, previous);
            }
        }

        [TestCase(22f)]
        [TestCase(1000f)]
        [TestCase(-1f)]
        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        public void HeartbeatCannotRevealDistantOrInvalidPositions(float distance)
        {
            Assert.That(StealthAudioRules.HeartbeatThreat(distance, true), Is.Zero);
        }

        [Test]
        public void WallReducesTensionAndCloserHunterIncreasesBeatRate()
        {
            float close = StealthAudioRules.HeartbeatThreat(5f, true);
            float distant = StealthAudioRules.HeartbeatThreat(18f, true);
            Assert.That(close, Is.GreaterThan(distant));
            Assert.That(StealthAudioRules.HeartbeatThreat(5f, false), Is.LessThan(close / 2f));
            Assert.That(StealthAudioRules.HeartbeatInterval(close), Is.LessThan(StealthAudioRules.HeartbeatInterval(distant)));
        }

        [Test]
        public void PhotoNervesLeaveQuietBetweenBeatsUntilTheHunterIsNear()
        {
            float onePhoto = ReceiptRules.NervesHeartbeat(1);
            float fullPhone = ReceiptRules.NervesHeartbeat(ReceiptRules.MaxPhotos);
            Assert.Greater(StealthAudioRules.NervesHeartbeatInterval(onePhoto), StealthAudioRules.NervesHeartbeatInterval(fullPhone));
            Assert.GreaterOrEqual(StealthAudioRules.NervesHeartbeatInterval(fullPhone), 2.5f);
            Assert.Less(StealthAudioRules.HeartbeatInterval(.55f), 1f);
        }

        [Test]
        public void SpawnAndStationaryNetworkJitterProduceNoSteps()
        {
            var cadence = new StealthStepCadence();
            Assert.That(cadence.Sample(new Vector3(10, 0, 10), 0, true, true, 1.2f), Is.False);
            for (int i = 1; i <= 500; i++)
                Assert.That(cadence.Sample(new Vector3(10 + (i % 2 == 0 ? .002f : -.002f), 0, 10), i * .02, true, true, 1.2f), Is.False);
        }

        [Test]
        public void WalkingProducesDistanceCadenceWithoutBursting()
        {
            var cadence = new StealthStepCadence();
            int steps = 0;
            for (int i = 0; i <= 100; i++)
                if (cadence.Sample(new Vector3(i * .06f, 0, 0), i * .02, true, true, 1.2f)) steps++;
            Assert.That(steps, Is.InRange(4, 5));
        }

        [Test]
        public void SparseServerUpdatesStillProduceWalkingCadence()
        {
            var cadence = new StealthStepCadence(); int steps = 0;
            for (int frame = 0; frame <= 100; frame++)
            {
                float x = (frame / 5) * .6f;
                if (cadence.Sample(new Vector3(x, 0, 0), frame * .02, true, true, 1.65f)) steps++;
            }
            Assert.That(steps, Is.InRange(5, 7));
        }

        [TestCase(.3f, 4f)]
        [TestCase(1f, 6f)]
        [TestCase(2f, 6f)]
        public void SlowCrouchedRouteHasConsistentCadenceAcrossFrameRates(float speed, float length)
        {
            var counts = new List<int>();
            foreach (int fps in new[] { 30, 60, 144, 240 })
            {
                var cadence = new StealthStepCadence(); int steps = 0;
                int frames = Mathf.CeilToInt(length / speed * fps);
                for (int i = 0; i <= frames; i++)
                    if (cadence.Sample(new Vector3(i * speed / fps, 0, 0), (double)i / fps, true, true, .95f)) steps++;
                counts.Add(steps);
                Assert.That(steps, Is.InRange(Mathf.FloorToInt(length / .95f) - 1, Mathf.FloorToInt(length / .95f) + 1), "fps=" + fps);
            }
            Assert.That(counts.Max() - counts.Min(), Is.LessThanOrEqualTo(1));
        }

        [TestCase(30)]
        [TestCase(60)]
        [TestCase(144)]
        [TestCase(240)]
        public void OscillatingStationaryJitterRemainsSilentAtEveryFrameRate(int fps)
        {
            var cadence = new StealthStepCadence(); cadence.Reset(Vector3.zero, 0);
            for (int i = 1; i < fps * 10; i++)
                Assert.That(cadence.Sample(new Vector3(Mathf.Sin(i) * .006f, 0, Mathf.Cos(i) * .006f), (double)i / fps,
                    true, true, .95f), Is.False);
        }

        [Test]
        public void TeleportsAndLongFrameHitchesDoNotCreateFootsteps()
        {
            var cadence = new StealthStepCadence();
            cadence.Reset(Vector3.zero, 0);
            Assert.That(cadence.Sample(new Vector3(80, 0, 0), .02, true, true, 1.2f), Is.False);
            Assert.That(cadence.Sample(new Vector3(80, 0, 0), .04, true, true, 1.2f), Is.False);
            Assert.That(cadence.Sample(new Vector3(82, 0, 0), 1, true, true, 1.2f), Is.False);
            Assert.That(cadence.Sample(new Vector3(82, 0, 0), 1.02, true, true, 1.2f), Is.False);
            Assert.That(cadence.Sample(new Vector3(84, 0, 0), 1.04, true, true, 1.2f), Is.False);
        }

        [TestCase(false, true)]
        [TestCase(true, false)]
        public void InactiveAndAirborneMovementDoNotAccumulateSteps(bool active, bool grounded)
        {
            var cadence = new StealthStepCadence();
            for (int i = 0; i < 50; i++)
                Assert.That(cadence.Sample(new Vector3(i * .1f, 0, 0), i * .02, active, grounded, 1.2f), Is.False);
            Assert.That(cadence.Sample(new Vector3(4.9f, 0, 0), 1, true, true, 1.2f), Is.False);
        }

        [Test]
        public void InvalidMovementSamplesCannotPoisonLaterCadence()
        {
            var cadence = new StealthStepCadence();
            Assert.That(cadence.Sample(new Vector3(float.NaN, 0, 0), .1, true, true, 1.2f), Is.False);
            Assert.That(cadence.Sample(Vector3.zero, .2, true, true, 1.2f), Is.False);
            Assert.That(cadence.Sample(Vector3.zero, double.PositiveInfinity, true, true, 1.2f), Is.False);
            Assert.That(cadence.Sample(Vector3.zero, .3, true, true, 1.2f), Is.False);
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        [TestCase(-1)]
        public void GeneratedStealthClipsHaveAudibleFiniteUnclippedSamples(int variation)
        {
            var method = typeof(AudioManager).GetMethod(variation < 0 ? "CreateHeartbeatClip" : "CreateFootstepClip", BindingFlags.Static | BindingFlags.NonPublic);
            var clip = (AudioClip)method.Invoke(null, variation < 0 ? null : new object[] { variation });
            try
            {
                var samples = new float[clip.samples];
                Assert.That(clip.GetData(samples, 0), Is.True);
                double energy = 0; float peak = 0;
                foreach (float value in samples)
                {
                    Assert.That(float.IsNaN(value) || float.IsInfinity(value), Is.False);
                    peak = Mathf.Max(peak, Mathf.Abs(value)); energy += value * value;
                }
                Assert.That(peak, Is.LessThan(.95f));
                Assert.That(Math.Sqrt(energy / samples.Length), Is.GreaterThan(.01));
                Assert.That(clip.channels, Is.EqualTo(1), "Unity spatializes mono footsteps; heartbeat uses a non-spatial voice.");
            }
            finally { UnityEngine.Object.DestroyImmediate(clip); }
        }

        [Test]
        public void MovementCadenceSteadyStateDoesNotAllocateManagedMemory()
        {
            var cadence = new StealthStepCadence();
            for (int i = 0; i < 100; i++) cadence.Sample(new Vector3(i * .06f, 0, 0), i * .02, true, true, 1.2f);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 100; i < 10100; i++)
                cadence.Sample(new Vector3(i * .06f, 0, 0), i * .02, true, true, 1.2f);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.That(allocated, Is.Zero);
        }

        private bool _enteredLifecyclePlayMode;

        [UnityTearDown]
        public IEnumerator LeaveLifecyclePlayMode()
        {
            if (_enteredLifecyclePlayMode && Application.isPlaying) yield return new ExitPlayMode();
            _enteredLifecyclePlayMode = false;
        }

        [UnityTest]
        public IEnumerator ManagerTeardownAndRecreationReleaseEveryOwnedClipAndPreserveOtherInstance()
        {
            yield return new EnterPlayMode();
            _enteredLifecyclePlayMode = true;
            var singleton = typeof(AudioManager).GetProperty("Instance", BindingFlags.Public | BindingFlags.Static);
            var previous = AudioManager.Instance;
            var managers = new List<GameObject>();
            const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
            AudioClip[] Owned(AudioManager manager) => ((HashSet<AudioClip>)typeof(AudioManager)
                .GetField("_generatedClips", instance).GetValue(manager)).ToArray();
            AudioManager Create(bool primary)
            {
                var current = AudioManager.Instance;
                singleton.SetValue(null, null);
                var go = new GameObject("StealthAudioLifecycleFixture"); managers.Add(go);
                var manager = go.AddComponent<AudioManager>();
                // Exercise Unity's actual Awake/OnDestroy callbacks. A second fully
                // initialized manager is temporarily installed, then made non-primary.
                if (!primary) singleton.SetValue(null, current);
                manager.WarmStealthAudio(); return manager;
            }
            try
            {
                singleton.SetValue(null, null);
                var primary = Create(true); var primaryClips = Owned(primary);
                var secondary = Create(false); var secondaryClips = Owned(secondary);
                // The set grows whenever a cue gains generated clips (receipts added nine), so pin
                // consistency between instances rather than an absolute total.
                Assert.That(primaryClips.Length, Is.GreaterThanOrEqualTo(19));
                Assert.That(secondaryClips.Length, Is.EqualTo(primaryClips.Length));
                int secondaryStartFrame = Time.frameCount;
                UnityEngine.Object.Destroy(secondary.gameObject);
                double secondaryDeadline = Time.realtimeSinceStartupAsDouble + 2;
                while ((secondary != null || secondaryClips.Any(c => c != null)) && Time.realtimeSinceStartupAsDouble < secondaryDeadline)
                    yield return null;
                Assert.That(secondaryClips.All(c => c == null), Is.True);
                Assert.Greater(Time.frameCount, secondaryStartFrame, "Teardown must advance the real PlayerLoop.");
                TestContext.WriteLine("Secondary teardown frames: " + (Time.frameCount - secondaryStartFrame));
                Assert.That(AudioManager.Instance, Is.SameAs(primary));
                Assert.That(primaryClips.All(c => c != null), Is.True);
                int primaryStartFrame = Time.frameCount;
                UnityEngine.Object.Destroy(primary.gameObject);
                double primaryDeadline = Time.realtimeSinceStartupAsDouble + 2;
                while ((primary != null || primaryClips.Any(c => c != null)) && Time.realtimeSinceStartupAsDouble < primaryDeadline)
                    yield return null;
                Assert.That(primary == null, Is.True, "Primary GameObject must have completed actual destruction.");
                Assert.That(primaryClips.All(c => c == null), Is.True, "Surviving primary clips: " +
                    string.Join(", ", primaryClips.Where(c => c != null).Select(c => c.name)));
                Assert.Greater(Time.frameCount, primaryStartFrame, "Teardown must advance the real PlayerLoop.");
                TestContext.WriteLine("Primary teardown frames: " + (Time.frameCount - primaryStartFrame));
                Assert.That(AudioManager.Instance, Is.Null);
                var replacement = Create(true);
                Assert.That(Owned(replacement).Length, Is.EqualTo(primaryClips.Length));
                Assert.That(Owned(replacement).All(c => c != null), Is.True);
            }
            finally
            {
                foreach (var go in managers) if (go != null) UnityEngine.Object.Destroy(go);
                singleton.SetValue(null, previous);
            }
            yield return null;
        }
    }
}
#endif
