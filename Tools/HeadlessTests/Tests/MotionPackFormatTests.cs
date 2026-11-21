using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Motion;
using UnityEngine;

namespace ProjectHollywood.Headless.Tests
{
    // Motion pack format 2 (quantized rotations, one key for a bone that stands still) must read back as the clips
    // that were written, and format 1 must still load.
    public sealed class MotionPackFormatTests
    {
        private static MotionPack Synthetic()
        {
            var pack = new MotionPack { rig = "Test", bones = new[] { "pelvis", "spine_01", "head" } };
            pack.Finish();
            var rng = new System.Random(7);
            foreach (var (key, frames, loop) in new[] { ("walk", 31, true), ("swing", 24, false) })
            {
                var clip = new MotionClipData { key = key, fps = 30f, frames = frames, duration = frames / 30f, loop = loop, nominalSpeed = loop ? 1.7f : 0f, contact = loop ? -1f : .4f };
                clip.rotations = new Quaternion[3][];
                clip.pelvis = new Vector3[frames];
                for (int b = 0; b < 3; b++)
                {
                    clip.rotations[b] = new Quaternion[frames];
                    for (int f = 0; f < frames; f++)
                    {
                        // Bone 1 never moves; bone 0 swings through more than a half turn (w crosses zero); bone 2 wanders.
                        Quaternion q = b == 1 ? Quaternion.Euler(10, 20, 30)
                            : b == 0 ? Quaternion.AngleAxis(f * 190f / frames, new Vector3(0.3f, 1f, 0.2f).normalized)
                            : Quaternion.Euler((float)rng.NextDouble() * 40, (float)rng.NextDouble() * 40, (float)rng.NextDouble() * 40);
                        if (f > 0 && Quaternion.Dot(clip.rotations[b][f - 1], q) < 0) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
                        clip.rotations[b][f] = q;
                    }
                }
                for (int f = 0; f < frames; f++) clip.pelvis[f] = new Vector3(0f, 1f + f * .001f, f * .01f);
                pack.clips[key] = clip;
            }
            return pack;
        }

        private static float Worst(MotionPack a, MotionPack b)
        {
            Assert.AreEqual(a.rig, b.rig); CollectionAssert.AreEqual(a.bones, b.bones);
            CollectionAssert.AreEquivalent(a.clips.Keys.ToList(), b.clips.Keys.ToList());
            float worst = 0f;
            foreach (var pair in a.clips)
            {
                var x = pair.Value; var y = b.clips[pair.Key];
                Assert.AreEqual(x.frames, y.frames, pair.Key); Assert.AreEqual(x.loop, y.loop, pair.Key);
                Assert.AreEqual(x.fps, y.fps, 1e-6f); Assert.AreEqual(x.duration, y.duration, 1e-6f);
                Assert.AreEqual(x.nominalSpeed, y.nominalSpeed, 1e-6f); Assert.AreEqual(x.contact, y.contact, 1e-6f);
                for (int t = 0; t < x.rotations.Length; t++)
                    for (int f = 0; f < x.frames; f++)
                    {
                        worst = Mathf.Max(worst, Quaternion.Angle(x.rotations[t][f], y.rotations[t][f]));
                        // Neighbouring frames stay in one hemisphere (the slerp between them takes the short way).
                        if (f > 0) Assert.GreaterOrEqual(Quaternion.Dot(y.rotations[t][f - 1], y.rotations[t][f]), 0f, pair.Key + " bone " + t + " frame " + f);
                    }
                for (int f = 0; f < x.frames; f++) Assert.AreEqual(0f, (x.pelvis[f] - y.pelvis[f]).magnitude, 1e-6f);
            }
            return worst;
        }

        [Test]
        public void Format2ReadsBackWithinAFiftiethOfADegreeAndIsSmaller()
        {
            var pack = Synthetic();
            byte[] one = pack.ToBytes(1), two = pack.ToBytes(2);
            Assert.AreEqual("PHMOTN01", System.Text.Encoding.ASCII.GetString(one, 0, 8));
            Assert.AreEqual("PHMOTN02", System.Text.Encoding.ASCII.GetString(two, 0, 8));
            Assert.Less(two.Length, one.Length * .6f, "format 2 is far smaller");
            Assert.AreEqual(0f, Worst(pack, MotionPack.FromBytes(one)), 1e-4f, "format 1 reads back exactly");
            Assert.Less(Worst(pack, MotionPack.FromBytes(two)), .02f);
        }

        [Test]
        public void ABoneThatStandsStillTakesOneKeyAndComesBackConstant()
        {
            var read = MotionPack.FromBytes(Synthetic().ToBytes(2));
            var track = read.clips["walk"].rotations[1];
            for (int f = 1; f < track.Length; f++) Assert.AreEqual(track[0], track[f]);
            Assert.AreEqual(0f, Quaternion.Angle(Quaternion.Euler(10, 20, 30), track[0]), .02f);
        }

        [Test]
        public void Format3KeepsContactWindowsAndReadsEmptyAsNull()
        {
            var pack = Synthetic();
            pack.clips["walk"].leftContacts = new[] { 0f, .3f, .6f, .8f };
            pack.clips["walk"].rightContacts = new[] { .4f, 1.2f };
            byte[] three = pack.ToBytes();
            Assert.AreEqual("PHMOTN04", System.Text.Encoding.ASCII.GetString(three, 0, 8), "format 4 is the default");
            var read = MotionPack.FromBytes(three);
            CollectionAssert.AreEqual(pack.clips["walk"].leftContacts, read.clips["walk"].leftContacts);
            CollectionAssert.AreEqual(pack.clips["walk"].rightContacts, read.clips["walk"].rightContacts);
            Assert.IsNull(read.clips["swing"].leftContacts);
            Assert.Less(Worst(pack, read), .02f);
            Assert.IsNull(MotionPack.FromBytes(pack.ToBytes(2)).clips["walk"].leftContacts, "format 2 has no contacts");
        }

        [Test]
        public void ContactWindowsFollowTheToeAndWrapAcrossALoop()
        {
            // 10 frames at 10 fps: down at 0-2 and 8-9 (one window across the loop point), and 4-5.
            float[] h = { 0f, 0f, .01f, .2f, 0f, .02f, .3f, .3f, 0f, 0f };
            var loop = MotionContacts.Windows(h, true, 10f);
            CollectionAssert.AreEqual(new[] { .4f, .6f, .8f, 1.3f }, loop.Select(v => (float)Math.Round(v, 3)).ToArray());
            Assert.IsTrue(MotionContacts.IsDown(loop, .1f, 1f, true), "frame 1 is inside the window across the loop point");
            Assert.IsTrue(MotionContacts.IsDown(loop, .85f, 1f, true));
            Assert.IsFalse(MotionContacts.IsDown(loop, .35f, 1f, true));
            Assert.IsTrue(MotionContacts.IsDown(loop, 1.5f, 1f, true), "loops wrap");
            var once = MotionContacts.Windows(h, false, 10f);
            CollectionAssert.AreEqual(new[] { 0f, .3f, .4f, .6f, .8f, 1f }, once.Select(v => (float)Math.Round(v, 3)).ToArray());
            CollectionAssert.AreEqual(new[] { 0f, .3f }, MotionContacts.Windows(new[] { 0f, 0f, 0f }, true, 10f), "always down");
            // A sprint's plant can be one frame: kept when the foot has no longer one.
            CollectionAssert.AreEqual(new[] { .2f, .3f }, MotionContacts.Windows(new[] { .1f, .2f, 0f, .2f }, true, 10f).Select(v => (float)Math.Round(v, 3)).ToArray());
        }

        [Test]
        public void RewritingIsStable()
        {
            var once = MotionPack.FromBytes(Synthetic().ToBytes(2));
            var twice = MotionPack.FromBytes(once.ToBytes(2));
            Assert.Less(Worst(once, twice), .01f, "a second round trip does not drift");
        }

        [Test]
        public void NotAPackAndTrailingBytesAreRefused()
        {
            Assert.Throws<InvalidDataException>(() => MotionPack.FromBytes(new byte[40]));
            var bytes = Synthetic().ToBytes(2).Concat(new byte[] { 1 }).ToArray();
            Assert.Throws<InvalidDataException>(() => MotionPack.FromBytes(bytes));
        }

        private static string PackFolder()
        {
            string folder = Environment.GetEnvironmentVariable("PH_MOTION_PACKS");
            if (folder != null && !Directory.Exists(folder)) folder = null;
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null && folder == null; dir = dir.Parent)
            {
                string candidate = Path.Combine(dir.FullName, "Assets", "_Project", "Resources", "Motion");
                if (Directory.Exists(candidate)) folder = candidate;
            }
            return folder;
        }

        // The roster: every pack on disk loads, is in format 2, binds the same 52 bones, and (unless it is one of the two
        // packs made for one job) has the locomotion, air and reaction clips MotionDriver asks for.
        [Test]
        public void EveryShippedPackLoadsInFormat2AndFullPacksHaveTheLocomotionSet()
        {
            string folder = PackFolder();
            if (folder == null) Assert.Ignore("no packs folder here");
            string[] oneJob = { "HunterMenuDancePack.bytes", "ZombiePack.bytes" };
            string[] required = { "idle", "walk_f", "walk_b", "walk_l", "walk_r", "run_f", "run_b", "run_l", "run_r", "sprint_f", "crouch_f", "crouch_b",
                "idle_crouch", "jump", "air", "land", "vault", "dodge_forward", "hit_a", "death_back", "idle_stun", "oil_slip", "oil_get_up" };
            var files = Directory.GetFiles(folder, "*Pack.bytes");
            Assert.GreaterOrEqual(files.Length, 30, "the shipped roster");
            string[] bones = null;
            foreach (var file in files)
            {
                string name = Path.GetFileName(file);
                byte[] bytes = File.ReadAllBytes(file);
                string magic = System.Text.Encoding.ASCII.GetString(bytes, 0, 8);
                Assert.IsTrue(magic == "PHMOTN02" || magic == "PHMOTN03" || magic == "PHMOTN04", name + " is in an old format (" + magic + "): bake it again");
                var pack = MotionPack.FromBytes(bytes);
                Assert.GreaterOrEqual(pack.PelvisIndex, 0, name);
                if (oneJob.Contains(name)) continue;
                if (bones == null) bones = pack.bones;
                CollectionAssert.AreEqual(bones, pack.bones, name + " binds different bones");
                foreach (string key in required) Assert.IsNotNull(pack.Get(key), name + " lacks " + key);
                if (magic != "PHMOTN03" && magic != "PHMOTN04") continue;
                // Baked with contacts: each gait loop has a step for each foot and starts on the left foot's plant.
                foreach (string key in new[] { "walk_f", "run_f", "sprint_f", "run_l", "run_r", "run_b" })
                {
                    var clip = pack.Get(key);
                    Assert.IsNotNull(clip.leftContacts, name + " " + key + " has no left contacts");
                    Assert.IsNotNull(clip.rightContacts, name + " " + key + " has no right contacts");
                    Assert.AreEqual(0f, clip.leftContacts[0], 1.5f / clip.fps, name + " " + key + " starts on the left plant");
                }
            }
        }

        // The shipped packs, whichever format they are in now: every clip survives a trip through format 2.
        [Test]
        public void ShippedPacksSurviveFormat2()
        {
            string folder = PackFolder();
            if (folder == null) Assert.Ignore("no packs folder here");
            foreach (var file in new[] { "HunterPack.bytes", "CC4NiaPack.bytes" })
            {
                string path = Path.Combine(folder, file);
                if (!File.Exists(path)) continue;
                var original = MotionPack.FromBytes(File.ReadAllBytes(path));
                var again = MotionPack.FromBytes(original.ToBytes(2));
                Assert.Less(Worst(original, again), .05f, file);
            }
        }
    }
}
