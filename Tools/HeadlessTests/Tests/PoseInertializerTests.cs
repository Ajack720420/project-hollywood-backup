using System;
using NUnit.Framework;
using ProjectHollywood.Motion;
using UnityEngine;

namespace ProjectHollywood.Headless.Tests
{
    // The base pose's transitions (PoseInertializer) and where a new gait starts (GaitMatchRules). The pop numbers use the
    // locomotion gym's measure: how far (degrees) a bone lands from where its last two frames were taking it, at 60 fps.
    public sealed class PoseInertializerTests
    {
        private const float Dt = 1f / 60f, GymPop = 12f;

        private static Quaternion Axis(Vector3 axis, float degrees) => Quaternion.AngleAxis(degrees, axis);

        // Angle between two rotations (degrees), from the rotation taking one to the other: atan2 stays exact for tiny angles,
        // where acos of a dot product near 1 cannot see below about 0.04 degrees in floats.
        private static float Angle(Quaternion a, Quaternion b)
        {
            var d = a * Inverse(b);
            float s = Mathf.Sqrt(d.x * d.x + d.y * d.y + d.z * d.z);
            return 2f * Mathf.Atan2(s, Math.Abs(d.w)) * Mathf.Rad2Deg;
        }

        private static Quaternion Inverse(Quaternion q) => new Quaternion(-q.x, -q.y, -q.z, q.w);

        // Where the last two frames were taking the bone, against where it is.
        private static float Pop(Quaternion before, Quaternion last, Quaternion now) => Angle(last * Inverse(before) * last, now);

        private static Quaternion[] Pose(params Quaternion[] bones) => bones;

        private static Quaternion Show(PoseInertializer inertia, Quaternion target)
        {
            var pose = Pose(target); var pelvis = Vector3.zero;
            inertia.Apply(pose, ref pelvis, Dt);
            inertia.Record(pose, pelvis, Dt);
            return pose[0];
        }

        [Test]
        public void LogAndExpUndoEachOther()
        {
            var random = new System.Random(7);
            for (int i = 0; i < 200; i++)
            {
                var axis = new Vector3((float)random.NextDouble() - .5f, (float)random.NextDouble() - .5f, (float)random.NextDouble() - .5f);
                if (axis.magnitude < .01f) continue;
                var q = Axis(axis, (float)random.NextDouble() * 359f);
                Assert.Less(Angle(PoseInertializer.Exp(PoseInertializer.Log(q)), q), .01f, $"round trip {i}");
            }
            Assert.Less(Angle(PoseInertializer.Exp(PoseInertializer.Log(Quaternion.identity)), Quaternion.identity), 1e-3f);
        }

        [Test]
        public void WithNothingShownYetTheNewPoseAppearsAsItIs()
        {
            var inertia = new PoseInertializer(1);
            var target = Axis(Vector3.right, 70f);
            inertia.Begin(Pose(target), Vector3.zero, Pose(target), Vector3.zero, Dt, .072f);
            Assert.IsFalse(inertia.Active, "no history, so no transition");
            Assert.Less(Angle(Show(inertia, target), target), 1e-3f);
        }

        [Test]
        public void ASwitchStartsFromWhatWasOnScreenAndSettlesOnTheNewPose()
        {
            var inertia = new PoseInertializer(1);
            Quaternion a = Axis(Vector3.right, -45f), b = Axis(Vector3.right, 60f);
            Show(inertia, a); Show(inertia, a);
            inertia.Begin(Pose(b), Vector3.zero, Pose(b), Vector3.zero, Dt, .072f);
            Assert.IsTrue(inertia.Active);
            Assert.Less(Angle(Show(inertia, b), a), .01f, "the switch frame still shows the old pose");

            float last = Angle(a, b);
            for (int frame = 1; frame <= 60; frame++)
            {
                float left = Angle(Show(inertia, b), b);
                Assert.LessOrEqual(left, last + 1e-3f, $"frame {frame}: the gap only closes");
                last = left;
            }
            Assert.Less(last, .5f, "settled on the new pose within a second");
            Assert.IsFalse(inertia.Active, "and stopped working");
        }

        [Test]
        public void ABigSwitchIsSmoothNotAPop()
        {
            var inertia = new PoseInertializer(1);
            Quaternion a = Axis(Vector3.right, -80f), b = Axis(Vector3.right, 80f);
            Show(inertia, a); Show(inertia, a);
            inertia.Begin(Pose(b), Vector3.zero, Pose(b), Vector3.zero, Dt, .072f);
            Quaternion before = a, last = a; float worst = 0f;
            for (int frame = 0; frame < 40; frame++)
            {
                var now = Show(inertia, b);
                worst = Mathf.Max(worst, Pop(before, last, now));
                before = last; last = now;
            }
            Assert.Less(worst, GymPop, "a 160 degree switch never jumps like a pop");
            // The same switch as a hard cut: one frame.
            Assert.Greater(Pop(a, a, b), GymPop);
        }

        [Test]
        public void AMovingBoneKeepsItsSpeedThroughTheSwitch()
        {
            var inertia = new PoseInertializer(1);
            const float speed = 300f;   // degrees a second, an arm swing
            Quaternion At(int frame) => Axis(Vector3.right, frame * speed * Dt);
            Quaternion before = Show(inertia, At(0)), last = Show(inertia, At(1));
            var target = Axis(Vector3.right, -40f);
            inertia.Begin(Pose(target), Vector3.zero, Pose(target), Vector3.zero, Dt, .072f);
            var now = Show(inertia, target);
            Assert.Less(Pop(before, last, now), .05f, "the switch frame carries on at the speed the bone had");
            Assert.Less(Angle(now, At(2)), .05f);
        }

        [Test]
        public void SwitchesStackedFramesApartNeverPop()
        {
            // A player setting off: idle, walk, run and sprint asked for inside a few frames, then a stop, then a turn back.
            Quaternion[] poses = { Axis(Vector3.right, 0f), Axis(Vector3.right, 50f), Axis(Vector3.right, -40f), Axis(Vector3.up, 90f), Axis(Vector3.forward, -70f) };
            int[] switchAt = { 2, 4, 6, 20, 22, 40 };
            var inertia = new PoseInertializer(1);
            int current = 0, next = 0; float worst = 0f;
            Quaternion before = poses[0], last = poses[0];
            for (int frame = 0; frame < 90; frame++)
            {
                if (next < switchAt.Length && frame == switchAt[next])
                {
                    current = (current + 1 + next) % poses.Length; next++;
                    inertia.Begin(Pose(poses[current]), Vector3.zero, Pose(poses[current]), Vector3.zero, Dt, .072f);
                }
                var now = Show(inertia, poses[current]);
                if (frame >= 2) worst = Mathf.Max(worst, Pop(before, last, now));
                before = last; last = now;
            }
            Assert.Less(worst, GymPop, "no frame lands far from where the pose was heading");
            Assert.Less(Angle(last, poses[current]), .5f, "and it ends on the last pose asked for");
        }

        [Test]
        public void ThePelvisGlidesToo()
        {
            var inertia = new PoseInertializer(1);
            var pose = Pose(Quaternion.identity);
            Vector3 low = new Vector3(0f, .6f, 0f), high = new Vector3(0f, .95f, .05f);
            for (int i = 0; i < 2; i++) { pose[0] = Quaternion.identity; inertia.Record(pose, low, Dt); }
            inertia.Begin(Pose(Quaternion.identity), high, Pose(Quaternion.identity), high, Dt, .072f);
            var shown = high; pose[0] = Quaternion.identity; inertia.Apply(pose, ref shown, Dt); inertia.Record(pose, shown, Dt);
            Assert.Less((shown - low).magnitude, 1e-4f, "the switch frame keeps the old hips");
            for (int frame = 0; frame < 60; frame++) { shown = high; pose[0] = Quaternion.identity; inertia.Apply(pose, ref shown, Dt); inertia.Record(pose, shown, Dt); }
            Assert.Less((shown - high).magnitude, .002f, "and they reach the new height");
        }

        [Test]
        public void WithNoGapOpenThePoseIsLeftAlone()
        {
            var inertia = new PoseInertializer(1);
            var pose = Pose(Axis(Vector3.up, 33f)); var pelvis = new Vector3(0f, .9f, 0f);
            Assert.IsFalse(inertia.Apply(pose, ref pelvis, Dt));
            Assert.Less(Angle(pose[0], Axis(Vector3.up, 33f)), 1e-4f);
            Assert.AreEqual(.9f, pelvis.y, 1e-6f);
        }

        [Test]
        public void ResetForgetsWhatWasShown()
        {
            var inertia = new PoseInertializer(1);
            Quaternion a = Axis(Vector3.right, -45f), b = Axis(Vector3.right, 60f);
            Show(inertia, a); Show(inertia, a);
            inertia.Reset();
            Assert.IsFalse(inertia.HasHistory);
            inertia.Begin(Pose(b), Vector3.zero, Pose(b), Vector3.zero, Dt, .072f);
            Assert.Less(Angle(Show(inertia, b), b), 1e-3f, "after a reset the new pose shows at once");
        }

        [Test]
        public void ANoisyHistoryCannotFlingABone()
        {
            var inertia = new PoseInertializer(1);
            // Two shown frames a hair of a second apart but far apart in angle: a broken history, not a real speed.
            var pose = Pose(Axis(Vector3.right, 0f));
            inertia.Record(pose, Vector3.zero, Dt);
            pose[0] = Axis(Vector3.right, 90f); inertia.Record(pose, Vector3.zero, 1e-4f);
            var target = Axis(Vector3.right, 90f);
            inertia.Begin(Pose(target), Vector3.zero, Pose(target), Vector3.zero, Dt, .072f);
            var now = Show(inertia, target);
            Assert.Less(Angle(now, target), PoseInertializer.MaxTurnSpeed * Dt * Mathf.Rad2Deg + .1f, "the carried speed is capped");
        }

        // ---------------------------------------------------------------- GaitMatchRules
        [Test]
        public void TheGaitLoopsAreKnown()
        {
            foreach (var key in new[] { "walk_f", "walk_b", "run_r", "run_fa", "sprint_f", "crouch_l", "injured_run", "injured_walk", "drunk_walk" })
                Assert.IsTrue(GaitMatchRules.IsGait(key), key);
            foreach (var key in new[] { "idle", "idle_crouch", "idle_injured", "swim", "deal_crawl", "land", "air", "store_push_loop", "", null })
                Assert.IsFalse(GaitMatchRules.IsGait(key), key ?? "null");
        }

        // A loop of 30 frames where the left foot swings from 0.5 behind to 0.5 ahead of the right and back.
        private static Vector3[] Stride(int frames, float shift = 0f)
        {
            var feet = new Vector3[frames];
            for (int f = 0; f < frames; f++) feet[f] = new Vector3(.2f, .05f * Mathf.Cos(2f * Mathf.PI * (f / (float)frames + shift)), .5f * Mathf.Sin(2f * Mathf.PI * (f / (float)frames + shift)));
            return feet;
        }

        [Test]
        public void ANewGaitStartsOnTheSameStep()
        {
            var run = Stride(30); var runSpeed = GaitMatchRules.LoopSpeeds(run, 30f);
            // Left foot half-way forward and still coming forward: the rising quarter of the run (frames 0-7).
            int rising = GaitMatchRules.BestFrame(new Vector3(.2f, .035f, .35f), new Vector3(0f, 0f, 2.5f), true, run, runSpeed, 1f);
            Assert.That(rising, Is.InRange(2, 6), "coming forward");
            // The same placement with the foot going back: the falling quarter (frames 8-15).
            int falling = GaitMatchRules.BestFrame(new Vector3(.2f, -.035f, .35f), new Vector3(0f, 0f, -2.5f), true, run, runSpeed, 1f);
            Assert.That(falling, Is.InRange(9, 13), "going back");
        }

        [Test]
        public void FromStandingOnlyThePlacementCounts()
        {
            var walk = Stride(30); var walkSpeed = GaitMatchRules.LoopSpeeds(walk, 30f);
            // Feet side by side: one of the two passing frames, whatever speed is handed in.
            int frame = GaitMatchRules.BestFrame(new Vector3(.2f, .05f, 0f), new Vector3(0f, 0f, -9f), false, walk, walkSpeed, 1f);
            Assert.That(frame == 0 || frame == 29 || frame == 1, $"passing frame, got {frame}");
            Assert.AreEqual(-1, GaitMatchRules.BestFrame(Vector3.zero, Vector3.zero, false, new Vector3[0], new Vector3[0], 1f));
        }

        [Test]
        public void LoopSpeedsWrapRoundTheLoop()
        {
            var track = new[] { new Vector3(0f, 0f, 0f), new Vector3(1f, 0f, 0f), new Vector3(2f, 0f, 0f), new Vector3(1f, 0f, 0f) };
            var speeds = GaitMatchRules.LoopSpeeds(track, 10f);
            Assert.AreEqual(10f, speeds[1].x, 1e-4f);
            Assert.AreEqual(0f, speeds[2].x, 1e-4f);
            Assert.AreEqual(0f, speeds[0].x, 1e-4f, "frame 0 looks at the last frame for the one before it");
            Assert.AreEqual(-10f, speeds[3].x, 1e-4f, "the last frame looks at frame 0 for the one after it");
        }

        [Test]
        public void GaitBandsHoldNearAThreshold()
        {
            const float w = 2.3f, s = 4.3f, m = .15f;
            Assert.AreEqual(0, GaitMatchRules.GaitBand(1f, -1, w, s, m));
            Assert.AreEqual(1, GaitMatchRules.GaitBand(3f, -1, w, s, m));
            Assert.AreEqual(2, GaitMatchRules.GaitBand(6f, -1, w, s, m));
            Assert.AreEqual(0, GaitMatchRules.GaitBand(2.4f, 0, w, s, m), "a walk holds just past the line");
            Assert.AreEqual(1, GaitMatchRules.GaitBand(2.5f, 0, w, s, m), "and runs once clearly past it");
            Assert.AreEqual(1, GaitMatchRules.GaitBand(2.2f, 1, w, s, m), "a run holds just under the line");
            Assert.AreEqual(0, GaitMatchRules.GaitBand(2.1f, 1, w, s, m));
            Assert.AreEqual(2, GaitMatchRules.GaitBand(4.2f, 2, w, s, m), "a sprint holds just under its line");
            Assert.AreEqual(1, GaitMatchRules.GaitBand(4.1f, 2, w, s, m));
            Assert.AreEqual(2, GaitMatchRules.GaitBand(6f, 0, w, s, m), "a walk can go straight to a sprint");
            Assert.AreEqual(0, GaitMatchRules.GaitBand(.5f, 2, w, s, m), "and a sprint straight to a walk");
        }
    }
}
