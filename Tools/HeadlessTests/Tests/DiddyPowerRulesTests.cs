using System;
using System.Collections.Generic;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;

namespace ProjectHollywood.Headless.Tests
{
    // 2026-11-01: Diddy's powers no longer wait on eliminations (DiddyPowerSetRules), and his Reveal is an X-ray (XRayRules).
    public sealed class DiddyPowerSetRulesTests
    {
        [Test]
        public void HeStartsWithTwoDifferentPowersAndEveryPairTurnsUp()
        {
            var rng = new System.Random(7);
            var seen = new HashSet<DiddyPower>();
            for (int i = 0; i < 300; i++)
            {
                var set = DiddyPowerSetRules.Draw(rng);
                int count = 0;
                foreach (var power in DiddyPowerSetRules.Each) if (DiddyPowerSetRules.Has(set, power)) count++;
                Assert.AreEqual(DiddyPowerSetRules.StartingCount, count, set.ToString());
                seen.Add(set);
            }
            Assert.AreEqual(3, seen.Count, "every pair of the three comes up");
            Assert.AreEqual(DiddyPower.All, DiddyPowerSetRules.Draw(rng, 3));
            Assert.AreEqual(DiddyPower.None, DiddyPowerSetRules.Draw(rng, 0));
        }

        [Test]
        public void TheCaseHoldsWhatHeIsMissing()
        {
            Assert.AreEqual(DiddyPower.Rush, DiddyPowerSetRules.FirstMissing(DiddyPower.Switch | DiddyPower.Spray));
            Assert.AreEqual(DiddyPower.Switch, DiddyPowerSetRules.FirstMissing(DiddyPower.Spray | DiddyPower.Rush));
            Assert.AreEqual(DiddyPower.None, DiddyPowerSetRules.FirstMissing(DiddyPower.All), "nothing to find with the whole arsenal");
            Assert.IsFalse(DiddyPowerSetRules.Has(DiddyPower.All, DiddyPower.None));
        }

        [Test]
        public void HeIsToldWhatHeHasAndWhereTheRestIs()
        {
            Assert.AreEqual("YOUR POWERS: SWITCH + OIL RUSH · WIDE SPRAY IS IN A CASE ON THE MAP",
                DiddyPowerSetRules.StartNotice(DiddyPower.Switch | DiddyPower.Rush));
            Assert.AreEqual("YOUR POWERS: SWITCH + WIDE SPRAY + OIL RUSH", DiddyPowerSetRules.StartNotice(DiddyPower.All));
            Assert.IsTrue(DiddyPowerSetRules.IsLockedStatus(DiddyPowerSetRules.LockedStatus), "the HUD dims a ticket that isn't his yet");
            Assert.IsTrue(DiddyPowerSetRules.IsLockedStatus("UNLOCK AT 2 ELIMINATIONS"));
            Assert.IsFalse(DiddyPowerSetRules.IsLockedStatus("READY"));
            Assert.LessOrEqual(DiddyPowerSetRules.LockedStatus.Length, 10, "short enough for a ticket (\"LOCKED · FIND CASE\" spilled over)");
        }
    }

    public sealed class XRayRulesTests
    {
        [Test]
        public void OnBrieflyThenALongRechargeFirstAfterForty()
        {
            // The on-time is a balance knob (6 s at first, 12 s after playtests): it stays a short look against the recharge.
            Assert.Greater(XRayRules.Seconds, 0f);
            Assert.Less(XRayRules.Seconds * 4f, XRayRules.Cooldown, "a look, not a mode");
            Assert.AreEqual(80f, XRayRules.Cooldown);
            Assert.Less(XRayRules.FirstUseSeconds, XRayRules.Cooldown);
            Assert.Greater(XRayRules.FirstUseSeconds, 0f, "the opening scatter is never X-rayed");
            Assert.IsTrue(XRayRules.Ready(0f, 0f));
            Assert.IsFalse(XRayRules.Ready(2f, 0f), "already on");
            Assert.IsFalse(XRayRules.Ready(0f, 12f), "recharging");
            Assert.AreEqual("X-RAY RECHARGING (13s)", XRayRules.RechargingNotice(12.2f));
        }

        [Test]
        public void ItShowsLivingGuestsInRangeOnly()
        {
            var diddy = new Vector3(0f, 0f, 0f);
            Assert.IsTrue(XRayRules.Shows(true, false, false, diddy, new Vector3(12f, 3f, 12f)), "upstairs in the next room");
            Assert.IsFalse(XRayRules.Shows(true, false, false, diddy, new Vector3(XRayRules.Range + .5f, 0f, 0f)), "past the range");
            Assert.IsFalse(XRayRules.Shows(false, false, false, diddy, Vector3.forward), "eliminated");
            Assert.IsFalse(XRayRules.Shows(true, true, false, diddy, Vector3.forward), "escaped");
            Assert.IsFalse(XRayRules.Shows(true, false, true, diddy, Vector3.forward), "on a signing table");
            Assert.Greater(XRayRules.Range, 18f, "a little past his sight, not the whole block");
            Assert.AreEqual(40f, XRayRules.Range);
            Assert.AreEqual(17f, XRayRules.Seconds);
        }

        [Test]
        public void DiddysRevealButtonIsTheXRay()
        {
            var on = TouchControlRules.Look(TouchButton.Reveal, new TouchPlayerState { role = PlayerRole.Hunter, revealActive = true });
            Assert.AreEqual("X-RAY", on.Label); Assert.IsTrue(on.Lit);
            var charging = TouchControlRules.Look(TouchButton.Reveal, new TouchPlayerState { role = PlayerRole.Hunter, xrayCooldown = 30f });
            Assert.IsFalse(charging.Usable, "dim while it recharges");
            Assert.IsTrue(TouchControlRules.Look(TouchButton.Reveal, new TouchPlayerState { role = PlayerRole.Hunter }).Usable);
            Assert.AreEqual("REVEAL", TouchControlRules.Look(TouchButton.Reveal, new TouchPlayerState { role = PlayerRole.Survivor }).Label);
            Assert.AreEqual(TouchButton.Reveal, TouchControlRules.ForAbility("X-RAY"));
        }
    }
}
