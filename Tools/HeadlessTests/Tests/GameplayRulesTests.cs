using System;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Audio;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using UnityEngine;

namespace ProjectHollywood.Headless.Tests
{
    /// <summary>Balance and timing rules the host applies every frame. Property-style: ranges, monotonicity, edge input.</summary>
    public sealed class GameplayRulesTests
    {
        // ------------------------------------------------------------------ footstep cadence

        [Test]
        public void FootstepsMatchDistanceWalkedAtEveryFrameRateAndNetworkRate(
            [Values(1.2f, 3.5f, 6.5f)] float speed, [Values(30, 60, 144, 240)] int fps, [Values(0, 30)] int networkHz)
        {
            // Remote characters only move when a server position arrives, so 240 fps rendering of 30 Hz updates
            // must hear the same steps as smooth local motion.
            const float stride = 1.65f, seconds = 10f;
            var cadence = new StealthStepCadence();
            cadence.Reset(Vector3.zero, 0);
            int steps = 0;
            Vector3 received = Vector3.zero; double receivedAt = 0;
            for (int frame = 1; frame <= fps * seconds; frame++)
            {
                double now = (double)frame / fps;
                var actual = new Vector3((float)(speed * now), 0, 0);
                if (networkHz == 0 || now - receivedAt >= 1.0 / networkHz) { received = actual; receivedAt = now; }
                if (cadence.Sample(received, now, active: true, grounded: true, stride)) steps++;
            }
            float expected = speed * seconds / stride;
            Assert.That(steps, Is.InRange(Mathf.FloorToInt(expected * .9f), Mathf.CeilToInt(expected * 1.05f)));
        }

        [Test]
        public void TeleportsAndHitchesNeverSoundAsFootsteps()
        {
            var cadence = new StealthStepCadence();
            cadence.Reset(Vector3.zero, 0);
            Assert.IsFalse(cadence.Sample(new Vector3(30, 0, 0), .016, true, true, 1.2f), "spawn warp");
            Assert.IsFalse(cadence.Sample(new Vector3(30, 0, 1.4f), 1.0, true, true, 1.2f), "a 1 s frame hitch");
            Assert.IsFalse(cadence.Sample(new Vector3(float.NaN, 0, 0), 1.1, true, true, 1.2f), "non-finite position");
            Assert.IsFalse(cadence.Sample(new Vector3(31, 0, 0), double.PositiveInfinity, true, true, 1.2f), "non-finite clock");
        }

        [Test]
        public void StandingStillWithJitterIsSilent()
        {
            var cadence = new StealthStepCadence();
            cadence.Reset(Vector3.zero, 0);
            var random = new System.Random(7);
            for (int frame = 1; frame < 600; frame++)
            {
                var jitter = new Vector3((float)(random.NextDouble() - .5) * .015f, 0, (float)(random.NextDouble() - .5) * .015f);
                Assert.IsFalse(cadence.Sample(jitter, frame / 60.0, true, true, 1.2f), $"frame {frame}");
            }
        }

        [Test]
        public void CrouchingIsQuieterThanWalkingAndCloakMufflesTheHunter()
        {
            foreach (var role in new[] { PlayerRole.Survivor, PlayerRole.Hunter })
            {
                var walk = StealthAudioRules.StepProfile(role, false, false, false);
                var crouch = StealthAudioRules.StepProfile(role, true, false, false);
                Assert.Less(crouch.Range, walk.Range, role.ToString());
                Assert.Less(crouch.Gain, walk.Gain, role.ToString());
            }
            var hunterSprint = StealthAudioRules.StepProfile(PlayerRole.Hunter, false, true, false);
            var cloakedSprint = StealthAudioRules.StepProfile(PlayerRole.Hunter, false, true, true);
            Assert.Less(cloakedSprint.Range, hunterSprint.Range);
            Assert.Less(cloakedSprint.Gain, hunterSprint.Gain);
        }

        [Test]
        public void DiddyHearsOtherFootstepsFurtherLouderAndLessMuffled()
        {
            foreach (bool sprinting in new[] { false, true })
            {
                foreach (bool crouching in new[] { false, true })
                {
                    var step = StealthAudioRules.StepProfile(PlayerRole.Survivor, crouching, sprinting, false);
                    var heard = StealthAudioRules.HeardBy(step, true);
                    string label = $"crouching={crouching} sprinting={sprinting}";
                    Assert.GreaterOrEqual(heard.Range, step.Range * 1.13f, "at least 13% more reach: " + label);
                    Assert.Greater(heard.Gain, step.Gain, label);
                    Assert.AreEqual(step.Stride, heard.Stride, "the cadence is the walker's, not the listener's: " + label);
                    var guest = StealthAudioRules.HeardBy(step, false);
                    Assert.AreEqual(step.Range, guest.Range, label); Assert.AreEqual(step.Gain, guest.Gain, label);
                }
            }
            Assert.Greater(StealthAudioRules.WallGain(true), StealthAudioRules.WallGain(false));
            Assert.AreEqual(.28f, StealthAudioRules.WallGain(false), "guests hear through walls as before");

            // Crouching is still the way to slip past: even to sharper ears a crouched guest is quieter than a walking one.
            var walk = StealthAudioRules.StepProfile(PlayerRole.Survivor, false, false, false);
            var crouch = StealthAudioRules.HeardBy(StealthAudioRules.StepProfile(PlayerRole.Survivor, true, false, false), true);
            Assert.Less(crouch.Range, walk.Range / 2f);
            Assert.Less(crouch.Gain, walk.Gain / 2f);
        }

        [Test]
        public void HeartbeatRisesAsTheHunterClosesInAndIgnoresBadDistances()
        {
            float previous = -1;
            for (float distance = StealthAudioRules.HeartbeatRadius; distance >= 0; distance -= .5f)
            {
                float threat = StealthAudioRules.HeartbeatThreat(distance, true);
                Assert.That(threat, Is.InRange(0f, 1f));
                Assert.GreaterOrEqual(threat, previous, $"threat must not drop as the hunter gets closer ({distance} m)");
                Assert.LessOrEqual(StealthAudioRules.HeartbeatThreat(distance, false), threat, "walls muffle");
                previous = threat;
            }
            foreach (float bad in new[] { float.NaN, float.PositiveInfinity, -1f, 500f })
                Assert.AreEqual(0f, StealthAudioRules.HeartbeatThreat(bad, true), bad.ToString());
            Assert.Less(StealthAudioRules.HeartbeatInterval(1), StealthAudioRules.HeartbeatInterval(0), "faster heartbeat when closer");
        }

        // ------------------------------------------------------------------ baby oil slide

        [Test]
        public void OilSlideNeverPullsAVictimPastTheHunterInOneStep()
        {
            var random = new System.Random(11);
            for (int i = 0; i < 2000; i++)
            {
                var towards = new Vector3((float)random.NextDouble() * 20 - 10, (float)random.NextDouble() * 2, (float)random.NextDouble() * 20 - 10);
                var steering = new Vector3((float)random.NextDouble() * 4 - 2, 5, (float)random.NextDouble() * 4 - 2);
                float distance = new Vector3(towards.x, 0, towards.z).magnitude;
                float dt = (float)(random.NextDouble() * .1 + .001);
                Vector3 velocity = OilArsenalRules.SlideVelocity(towards, steering, distance, dt);

                Assert.AreEqual(0f, velocity.y, "the slide stays on the ground");
                if (distance <= OilArsenalRules.ReachDistance) { Assert.AreEqual(Vector3.zero, velocity); continue; }
                Vector3 direction = new Vector3(towards.x, 0, towards.z).normalized;
                float along = Vector3.Dot(velocity, direction);
                Assert.LessOrEqual(along, OilArsenalRules.SlideSpeed + 1e-4f);
                Assert.LessOrEqual(along * dt, distance - OilArsenalRules.ReachDistance + 1e-4f, "overshoot into the hunter");
                Assert.GreaterOrEqual(along, -1e-4f, "steering may curve the slide but never reverse it");
                Assert.LessOrEqual((velocity - direction * along).magnitude, 1.25f + 1e-4f, "lateral control is limited");
            }
            Assert.AreEqual(Vector3.zero, OilArsenalRules.SlideVelocity(Vector3.forward * 5, Vector3.zero, 5, 0));
            Assert.AreEqual(Vector3.zero, OilArsenalRules.SlideVelocity(Vector3.forward * 5, Vector3.zero, 5, -1));
        }

        [Test]
        public void OilTankGrowsAsTheHunterSignsGuests()
        {
            for (int kills = 0; kills < 6; kills++)
            {
                Assert.GreaterOrEqual(OilArsenalRules.Capacity(kills), OilArsenalRules.Capacity(0));
                Assert.LessOrEqual(OilArsenalRules.RechargeSeconds(kills), OilArsenalRules.RechargeSeconds(0));
            }
        }

        // ------------------------------------------------------------------ survivor arsenal

        [Test]
        public void SwitchQueueRejectsNonFiniteOrExhaustedState()
        {
            Assert.IsTrue(YNArsenalRules.CanQueue(1f, 0, 3));
            Assert.IsFalse(YNArsenalRules.CanQueue(float.NaN, 0, 3));
            Assert.IsFalse(YNArsenalRules.CanQueue(float.PositiveInfinity, 0, 3));
            Assert.IsFalse(YNArsenalRules.CanQueue(YNArsenalRules.SwitchQueueCost - .01f, 0, 3), "not enough charge");
            Assert.IsFalse(YNArsenalRules.CanQueue(1f, YNArsenalRules.MaxQueuedShots, 3), "queue full");
            Assert.IsFalse(YNArsenalRules.CanQueue(1f, -1, 3));
            Assert.IsFalse(YNArsenalRules.CanQueue(1f, 0, 0), "no oil pressure");
        }

        [Test]
        public void TimersRecoverTowardZeroAndShrugOffBadInput()
        {
            Assert.AreEqual(3f, YNArsenalRules.RecoverTimer(5f, 2f));
            Assert.AreEqual(0f, YNArsenalRules.RecoverTimer(1f, 5f));
            Assert.AreEqual(5f, YNArsenalRules.RecoverTimer(5f, -3f), "negative elapsed time must not add time");
            Assert.AreEqual(0f, YNArsenalRules.RecoverTimer(float.NaN, 1f));
            Assert.AreEqual(0f, YNArsenalRules.RecoverTimer(1f, float.NaN));
        }

        [Test]
        public void SpeedFactorsOnlyEverSlowDown()
        {
            foreach (bool hunter in new[] { true, false })
            foreach (bool active in new[] { true, false })
            foreach (float slow in new[] { 0f, 2f })
            foreach (float drag in new[] { 0f, .3f })
                Assert.That(YNArsenalRules.SpeedFactor(hunter, active, slow, drag), Is.InRange(.1f, 1f));
            Assert.AreEqual(1f, YNArsenalRules.SpeedFactor(true, false, 0, 0));
            Assert.AreEqual(1f, YNArsenalRules.SpeedFactor(false, false, 0, 0));
        }

        [Test]
        public void WeaponValidationAcceptsOnlyDefinedWeapons()
        {
            foreach (SurvivorWeapon weapon in Enum.GetValues(typeof(SurvivorWeapon))) Assert.IsTrue(YNArsenalRules.ValidWeapon(weapon));
            Assert.IsFalse(YNArsenalRules.ValidWeapon((SurvivorWeapon)3));
            Assert.IsFalse(YNArsenalRules.ValidWeapon((SurvivorWeapon)255));
        }

        // ------------------------------------------------------------------ gadgets and receipts

        [Test]
        public void EveryGadgetSlotHoldsARealGadgetWithChargesAndAStun()
        {
            var seen = Enumerable.Range(0, 9).Select(GadgetRules.ForSlot).Distinct().ToList();
            CollectionAssert.AreEquivalent(new[] { Gadget.PaparazziCamera, Gadget.Subpoena, Gadget.AirHorn }, seen);
            foreach (var gadget in seen)
            {
                Assert.Greater(GadgetRules.Charges(gadget), 0, gadget.ToString());
                Assert.Greater(GadgetRules.StunSeconds(gadget), 0, gadget.ToString());
                Assert.AreNotEqual("NOTHING", GadgetRules.Name(gadget));
                Assert.IsNotEmpty(GadgetRules.Hint(gadget));
            }
            Assert.AreEqual(0, GadgetRules.Charges(Gadget.None));
        }

        [Test]
        public void ReceiptCountsStayAchievableForEveryLobbySize()
        {
            for (int survivors = 0; survivors <= 8; survivors++)
            {
                int required = ReceiptRules.Required(survivors);
                Assert.That(required, Is.InRange(2, 5));
                int spawned = ReceiptRules.Spawned(required);
                Assert.GreaterOrEqual(spawned, required, "there must be at least as many receipts as the gate needs");
                Assert.LessOrEqual(spawned, ReceiptRules.MaxReceipts);
            }
            Assert.AreEqual(ReceiptRules.MaxReceipts, ReceiptRules.ItemNames.Length, "every receipt slot needs a distinct item name");
        }

        [Test]
        public void AnnouncementsWithTheLongestAllowedNamesAreNeverTruncated()
        {
            // MatchStateNetwork.Announce cuts text at 200 characters; a real line must never reach that.
            string name = new string('W', 24);
            string longestItem = ReceiptRules.ItemNames.OrderByDescending(n => n.Length).First();
            string longestGadget = new[] { Gadget.PaparazziCamera, Gadget.Subpoena, Gadget.AirHorn }
                .Select(GadgetRules.Name).OrderByDescending(n => n.Length).First();
            foreach (var line in ReceiptRules.EliminationLines.Concat(ReceiptRules.EscapeLines))
                Assert.Less(string.Format(line, name).Length, 200, line);
            foreach (var line in ReceiptRules.LeakLines)
                Assert.Less(string.Format(line, name, longestItem).Length, 200, line);
            foreach (var line in GadgetRules.StunAnnouncements)
                Assert.Less(string.Format(line, name, longestGadget).Length, 200, line);
        }

        [Test]
        public void LinePickersCoverEveryLineForOrdinarySeeds()
        {
            var picked = Enumerable.Range(0, 100).Select(seed => ReceiptRules.Pick(ReceiptRules.EliminationLines, seed)).Distinct().Count();
            Assert.AreEqual(ReceiptRules.EliminationLines.Length, picked);
            Assert.AreEqual(ReceiptRules.Pick(ReceiptRules.ShoutLines, 3), ReceiptRules.Pick(ReceiptRules.ShoutLines, -3));
            for (int i = 0; i < 20; i++) Assert.IsNotEmpty(ReceiptRules.ItemName(i));
        }

        // ------------------------------------------------------------------ combat feedback

        [Test]
        public void CombatFeedbackCurvesStayInRangeAndSettle()
        {
            foreach (CombatFeedbackKind kind in Enum.GetValues(typeof(CombatFeedbackKind)))
                foreach (int amount in new[] { -50, 0, 25, 50, 1000 })
                    Assert.That(CombatFeedbackRules.ShakeTrauma(kind, amount), Is.InRange(0f, 1f), $"{kind} {amount}");
            Assert.Greater(CombatFeedbackRules.ShakeTrauma(CombatFeedbackKind.Damage, 50), CombatFeedbackRules.ShakeTrauma(CombatFeedbackKind.Hit, 50),
                "taking damage shakes harder than landing a hit");

            Assert.AreEqual(1.6f, CombatFeedbackRules.MarkerPunch(0), 1e-5);
            Assert.AreEqual(1f, CombatFeedbackRules.MarkerPunch(.12f), 1e-5);
            Assert.AreEqual(1f, CombatFeedbackRules.Punch(5, .6f, 0), 1e-5, "zero duration must not divide by zero");

            for (float age = -1; age < 2; age += .05f)
                Assert.That(CombatFeedbackRules.FlashAlpha(age, .7f, 1f), Is.InRange(0f, .7f));
            Assert.AreEqual(0f, CombatFeedbackRules.FlashAlpha(1f, .7f, 1f));

            for (int health = 0; health <= 100; health += 5)
                for (float since = 0; since < 10; since += 1.5f)
                    Assert.That(CombatFeedbackRules.LowHealthAlpha(health, 100, since, since * 3), Is.InRange(0f, .5f));
            Assert.AreEqual(0f, CombatFeedbackRules.LowHealthAlpha(100, 100, 0, 0), "no vignette at full health");
            Assert.AreEqual(0f, CombatFeedbackRules.LowHealthAlpha(10, 0, 0, 0), "guard against a zero maximum");
        }

        [Test]
        public void ThreatBearingPointsTowardTheAttacker()
        {
            Assert.AreEqual(90f, CombatFeedbackRules.ThreatBearing(Vector3.forward, Vector3.forward, Vector3.right), .01f);
            Assert.AreEqual(-90f, CombatFeedbackRules.ThreatBearing(Vector3.forward, Vector3.forward, Vector3.left), .01f);
            Assert.AreEqual(0f, CombatFeedbackRules.ThreatBearing(Vector3.forward, Vector3.forward, Vector3.zero));
            Assert.AreEqual(90f, CombatFeedbackRules.ThreatBearing(Vector3.up, Vector3.forward, Vector3.right), .01f,
                "a camera looking straight down falls back to the player's facing");
        }

        // ------------------------------------------------------------------ shop items

        [Test]
        public void UniqueItemsAreExactlyTheShopItems()
        {
            foreach (PickupItemType type in Enum.GetValues(typeof(PickupItemType)))
            {
                bool shop = type >= PickupItemType.Spatula;
                Assert.AreEqual(shop, UniqueItemRules.IsUnique(type), type.ToString());
                if (shop) Assert.AreNotEqual(type.ToString(), UniqueItemRules.Name(type), "shop items need a display name");
            }
            Assert.AreEqual(1f, UniqueItemRules.SpeedFactor(0));
            Assert.Greater(UniqueItemRules.SpeedFactor(1), 1f);
        }
    }
}
