#if UNITY_EDITOR
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectHollywood.Editor.Tests
{
    public class ReceiptsTests
    {
        [TestCase(1, 3)] [TestCase(2, 3)] [TestCase(3, 4)] [TestCase(4, 5)] [TestCase(9, 5)]
        public void RequiredReceiptsScaleWithGuests(int survivors, int required)
        {
            Assert.AreEqual(required, ReceiptRules.Required(survivors));
            Assert.Greater(ReceiptRules.Spawned(required), required, "Spares keep a shredded receipt from soft-locking the match.");
            Assert.LessOrEqual(ReceiptRules.Spawned(required), ReceiptRules.MaxReceipts);
        }

        [Test]
        public void JokeLinesFormatWithAName()
        {
            foreach (var line in ReceiptRules.EliminationLines) StringAssert.Contains("Guest", string.Format(line, "Guest"));
            foreach (var line in ReceiptRules.EscapeLines) StringAssert.Contains("Guest", string.Format(line, "Guest"));
            foreach (var line in ReceiptRules.LeakLines) StringAssert.Contains("TAPE", string.Format(line, "Guest", "TAPE"));
            Assert.AreEqual(ReceiptRules.ItemName(0), ReceiptRules.ItemName(ReceiptRules.ItemNames.Length));
        }

        [Test]
        public void ReceiptsTurnUpOverTimeSoDiddyIsInTheGame()
        {
            Assert.AreEqual(ReceiptRules.StartingReceipts, ReceiptRules.ReleasedBy(0f, 7));
            Assert.AreEqual(ReceiptRules.StartingReceipts, ReceiptRules.ReleasedBy(ReceiptRules.ReleaseIntervalSeconds - .1f, 7));
            Assert.AreEqual(ReceiptRules.StartingReceipts + 1, ReceiptRules.ReleasedBy(ReceiptRules.ReleaseIntervalSeconds, 7));
            Assert.AreEqual(7, ReceiptRules.ReleasedBy(999f, 7), "all of them come out eventually");
            Assert.AreEqual(2, ReceiptRules.ReleasedBy(-5f, 2));
            // The required count is never out before the guests have had two minutes: Diddy reaches the street long before.
            int required = ReceiptRules.Required(4), spawned = ReceiptRules.Spawned(required);
            float allNeeded = 0f;
            while (ReceiptRules.ReleasedBy(allNeeded, spawned) < required) allNeeded += 1f;
            Assert.GreaterOrEqual(allNeeded, 100f);
            float firstRound = global::ProjectHollywood.Config.GameConfig.Instance.round1DurationSeconds;
            Assert.Less(allNeeded, firstRound * .5f, "and they are all out well inside the first round");
        }

        [Test]
        public void ReceiptsStayAwayFromGuestSpawnsAndPayphones()
        {
            var spawns = new[] { new Vector3(-13, 0, 21), new Vector3(30, 0, 21) };
            Vector3 tipA = new Vector3(-13, 0, 7), tipB = new Vector3(13, 0, -6);
            Assert.IsFalse(ReceiptRules.FarEnough(new Vector3(-13, 0, 31), spawns, tipA, tipB), "on a guest's doorstep");
            Assert.IsFalse(ReceiptRules.FarEnough(new Vector3(20, 0, -20), spawns, tipA, tipB), "next to a payphone");
            Assert.IsTrue(ReceiptRules.FarEnough(new Vector3(-36, 0, 128), spawns, tipA, tipB), "out by the mansion");
            Assert.IsTrue(ReceiptRules.FarEnough(new Vector3(-13, 0, 31), spawns, tipA, tipB, .4f), "a small map relaxes the gaps");
        }

        [Test]
        public void TuningKeepsEscapeAndShoutFair()
        {
            Assert.Less(ReceiptRules.ShookSeconds, ReceiptRules.ShoutCooldown);
            Assert.Less(ReceiptRules.UploadRange, ReceiptRules.RingHearingRange);
            Assert.Greater(ReceiptRules.FrenzySpeedFactor, 1f);
            var cfg = ScriptableObject.CreateInstance<ProjectHollywood.Config.GameConfig>();
            Assert.Less(cfg.hunterSprintSpeed * ReceiptRules.FrenzySpeedFactor, cfg.survivorMoveSpeed,
                "Frenzy closes the gap but must not outrun a healthy guest in a straight line.");
            Object.DestroyImmediate(cfg);
        }

        [Test]
        public void GadgetsEachHaveARoleAndCannotStunLock()
        {
            var cfg = ScriptableObject.CreateInstance<ProjectHollywood.Config.GameConfig>();
            foreach (var gadget in new[] { Gadget.PaparazziCamera, Gadget.Subpoena, Gadget.AirHorn })
            {
                Assert.Greater(GadgetRules.Charges(gadget), 0);
                Assert.Greater(GadgetRules.StunSeconds(gadget), 0f);
                Assert.Less(GadgetRules.StunSeconds(gadget), cfg.baseballBatStunDuration, "The bat stays the premium stun.");
                Assert.AreNotEqual("NOTHING", GadgetRules.Name(gadget));
            }
            Assert.Less(GadgetRules.HornRadius, GadgetRules.CameraRange);
            Assert.Less(GadgetRules.CameraRange, GadgetRules.SubpoenaRange);
            Assert.Greater(GadgetRules.StunImmunitySeconds, GadgetRules.UseCooldown);
            for (int slot = 0; slot < 6; slot++) Assert.AreNotEqual(Gadget.None, GadgetRules.ForSlot(slot));
            Object.DestroyImmediate(cfg);
        }

        [Test]
        public void NeighborhoodHasTwoLockedGatesAndReceiptSpots()
        {
            var scene = EditorSceneManager.OpenScene("Assets/_Project/Scenes/DetroitNeighborhood.unity", OpenSceneMode.Additive);
            try
            {
                var gates = ReceiptWorldPresenter.FindGates();
                Assert.AreEqual(2, gates.Count, "Expected the east and west road-end gates.");
                foreach (var gate in gates) Assert.Greater(Mathf.Abs(gate.x), 60f);
                int spots = 0;
                for (int i = 1; i <= 8; i++)
                {
                    if (GameObject.Find("Interior_" + i) != null) spots++;
                    if (GameObject.Find("Yard_" + i) != null) spots++;
                }
                Assert.GreaterOrEqual(spots, 8);
            }
            finally { EditorSceneManager.CloseScene(scene, true); }
        }
    }
}
#endif
