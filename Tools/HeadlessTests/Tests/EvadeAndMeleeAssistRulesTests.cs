using NUnit.Framework;
using ProjectHollywood.Gameplay;
using UnityEngine;

namespace ProjectHollywood.Headless.Tests
{
    /// <summary>The guests' evade bursts out at once, goes where the stick points, beats a swing while committed and recovers early.</summary>
    public sealed class EvadeRulesTests
    {
        [Test]
        public void TheDodgeBurstsOutFasterThanARunThenEases()
        {
            foreach (var envelope in new[] { EvadeRules.Roll, EvadeRules.Side })
            {
                Assert.AreEqual(0f, EvadeRules.Progress(envelope, 0f), 1e-4f);
                Assert.AreEqual(1f, EvadeRules.Progress(envelope, 1f), 1e-4f);
                float last = 0f;
                for (int i = 1; i <= 100; i++)
                {
                    float p = EvadeRules.Progress(envelope, i / 100f);
                    Assert.GreaterOrEqual(p, last - 1e-5f, "travel never goes backwards");
                    last = p;
                }
                // The first tenth of the dodge already moves faster than a guest runs (6 m/s): no wind-up before it goes.
                float early = EvadeRules.Progress(envelope, .1f) * envelope.distance / (envelope.seconds * .1f);
                Assert.Greater(early, 7f, $"burst speed {early:F1} m/s");
                // ...and it ends slower than it starts (the recovery).
                float late = (1f - EvadeRules.Progress(envelope, .9f)) * envelope.distance / (envelope.seconds * .1f);
                Assert.Less(late, early * .6f);
                Assert.Less(envelope.evadeSeconds, envelope.cancelSeconds, "the recovery is never invulnerable");
                Assert.Less(envelope.cancelSeconds, envelope.seconds);
                Assert.Greater(EvadeRules.ClipPhase(envelope, 0f), 0f, "the clip's own wind-up is skipped");
                Assert.AreEqual(1f, EvadeRules.ClipPhase(envelope, 1f), 1e-4f);
            }
            Assert.Greater(EvadeRules.Roll.distance, EvadeRules.Side.distance * 1.5f, "the roll covers more ground");
            Assert.Less(EvadeRules.Roll.seconds, 1f, "a roll is quick (the old one took 1.35 s)");
            Assert.Less(EvadeRules.Side.seconds, .6f);
        }

        [Test]
        public void TheStickPicksTheDodgeRelativeToTheCamera()
        {
            var right = EvadeRules.Plan(new Vector2(1f, 0f), 0f);
            Assert.AreEqual(DodgeDirection.Right, right.kind);
            Assert.AreEqual(90f, right.travelYaw, .01f);
            Assert.AreEqual(0f, Mathf.DeltaAngle(0f, right.bodyYaw), .01f, "a straight side evade keeps facing the camera");

            var left = EvadeRules.Plan(new Vector2(-1f, .2f), 30f);
            Assert.AreEqual(DodgeDirection.Left, left.kind);
            Assert.AreEqual(0f, Mathf.DeltaAngle(left.travelYaw, Mathf.Repeat(30f + Mathf.Atan2(-1f, .2f) * Mathf.Rad2Deg, 360f)), .01f, "travels where the stick points");
            Assert.AreEqual(0f, Mathf.DeltaAngle(left.bodyYaw + -90f, left.travelYaw), .01f, "the body turns so the sideways hop lines up with it");

            var forward = EvadeRules.Plan(new Vector2(.2f, 1f), 0f);
            Assert.AreEqual(DodgeDirection.Forward, forward.kind);
            Assert.AreEqual(forward.travelYaw, forward.bodyYaw, .01f, "the roll faces where it goes");

            var back = EvadeRules.Plan(new Vector2(0f, -1f), 0f);
            Assert.AreEqual(DodgeDirection.Forward, back.kind, "backwards is a roll away, not a roll into him");
            Assert.AreEqual(180f, back.travelYaw, .01f);

            var resting = EvadeRules.Plan(Vector2.zero, 45f);
            Assert.AreEqual(DodgeDirection.Forward, resting.kind);
            Assert.AreEqual(45f, resting.travelYaw, .01f);

            Assert.AreEqual(DodgeDirection.Right, EvadeRules.Plan(new Vector2(.9f, -.3f), 0f).kind, "back-diagonal is still a side evade");
        }

        [Test]
        public void WithTheStickAtRestItCrossesTheThreatsLine()
        {
            // Diddy straight ahead: a side-step either way, never toward or away from him.
            EvadeRules.EvadeThreat(Vector3.zero, 0f, new Vector3(0f, 0f, 3f), out var first, out var second);
            Assert.AreEqual(DodgeDirection.Right, first.kind);
            Assert.AreEqual(DodgeDirection.Left, second.kind);
            Assert.AreEqual(0f, first.bodyYaw, .01f, "no turning round");
            // Diddy off to the right: roll past him, forward first.
            EvadeRules.EvadeThreat(Vector3.zero, 0f, new Vector3(3f, 0f, 0f), out first, out second);
            Assert.AreEqual(DodgeDirection.Forward, first.kind);
            Assert.AreEqual(0f, first.travelYaw, .01f);
            Assert.AreEqual(180f, second.travelYaw, .01f);
        }

        [Test]
        public void TheEvadeWindowAndTheRecovery()
        {
            var roll = EvadeRules.Roll;
            Assert.IsTrue(EvadeRules.Evading(roll, 0f), "invulnerable from the first frame");
            Assert.IsTrue(EvadeRules.Evading(roll, roll.evadeSeconds - .01f));
            Assert.IsFalse(EvadeRules.Evading(roll, roll.evadeSeconds + .01f));
            Assert.IsFalse(EvadeRules.Recovering(roll, roll.cancelSeconds - .01f));
            Assert.IsTrue(EvadeRules.Recovering(roll, roll.cancelSeconds));
            // The window covers the axe's blow and its live window from a dodge started just before contact.
            Assert.Greater(EvadeRules.Side.evadeSeconds, CombatAimRules.MeleeActiveWindow + .1f);
        }

        [Test]
        public void TheHostDatesAGuestsPressBackALittle()
        {
            Assert.AreEqual(10.0, EvadeRules.StartTime(10.0, double.NaN), 1e-9);
            Assert.AreEqual(9.95, EvadeRules.StartTime(10.0, 9.95), 1e-9, "where they pressed it");
            Assert.AreEqual(10.0 - EvadeRules.MaxRewind, EvadeRules.StartTime(10.0, 9.0), 1e-6, "never far back");
            Assert.AreEqual(10.0, EvadeRules.StartTime(10.0, 10.4), 1e-9, "never in the future");
        }

        [Test]
        public void ACommandSteppedDodgeEndsOnTheSameCommandWhoeverStepsIt()
        {
            const float dt = .02f;
            foreach (var envelope in new[] { EvadeRules.Roll, EvadeRules.Side })
            {
                // Still stick: every command of the clip is a dodge step, and the last one reaches the full distance.
                int steps = 0; float last = 0f;
                for (int tick = 1; EvadeRules.DodgeTick(envelope, tick, dt, Vector2.zero, out float p); tick++)
                {
                    Assert.GreaterOrEqual(p, last - 1e-5f); last = p; steps++;
                    Assert.Less(tick, 1000);
                }
                Assert.AreEqual(Mathf.CeilToInt(envelope.seconds / dt - 1e-3f), steps);
                Assert.AreEqual(1f, last, 1e-4f);
                // A pushed stick runs out of it on the first command of the recovery, never before it.
                int cancelled = 0;
                for (int tick = 1; EvadeRules.DodgeTick(envelope, tick, dt, Vector2.up, out _); tick++) cancelled = tick;
                Assert.AreEqual(Mathf.CeilToInt(envelope.cancelSeconds / dt - 1e-3f), cancelled, "the recovery's first command is on foot");
                Assert.IsFalse(EvadeRules.DodgeTick(envelope, 0, dt, Vector2.zero, out _), "no command before the first");
                // The next dodge may start from the command after the recovery opens (plus the small gap), not before.
                Assert.IsFalse(EvadeRules.ReadyAfter(envelope, cancelled - 1, dt, .05f));
                Assert.IsTrue(EvadeRules.ReadyAfter(envelope, Mathf.CeilToInt((envelope.cancelSeconds + .05f) / dt), dt, .05f));
            }
        }

        [Test]
        public void AClientsPlanIsCheckedAndItsVariantCarriesTheFlag()
        {
            Assert.IsTrue(EvadeRules.Valid(EvadeRules.Plan(new Vector2(1f, 0f), 30f)));
            Assert.IsTrue(EvadeRules.Valid(EvadeRules.Plan(new Vector2(-.7f, -.7f), 300f)));
            Assert.IsTrue(EvadeRules.Valid(EvadeRules.Plan(new Vector2(0f, -1f), 10f)));
            Assert.IsFalse(EvadeRules.Valid(new DodgePlan { kind = DodgeDirection.Forward, travelYaw = 0f, bodyYaw = 90f }), "a roll faces where it goes");
            Assert.IsFalse(EvadeRules.Valid(new DodgePlan { kind = DodgeDirection.Left, travelYaw = 0f, bodyYaw = 0f }), "a side evade faces across it");
            Assert.IsFalse(EvadeRules.Valid(new DodgePlan { kind = (DodgeDirection)7, travelYaw = 0f, bodyYaw = 0f }));
            Assert.IsFalse(EvadeRules.Valid(new DodgePlan { kind = DodgeDirection.Forward, travelYaw = float.NaN, bodyYaw = float.NaN }));
            foreach (DodgeDirection kind in new[] { DodgeDirection.Forward, DodgeDirection.Left, DodgeDirection.Right })
            {
                Assert.AreEqual(kind, EvadeRules.KindOf((byte)kind));
                Assert.AreEqual(kind, EvadeRules.KindOf((byte)((byte)kind | EvadeRules.PredictedVariant)));
            }
        }

        [Test]
        public void TheBodyPivotsInsteadOfSnapping()
        {
            float shown = EvadeRules.EaseTurn(0f, 180f, 1f / 60f);
            Assert.Greater(Mathf.Abs(Mathf.DeltaAngle(shown, 180f)), 100f, "one frame turns only part of the way");
            for (int i = 0; i < 12; i++) shown = EvadeRules.EaseTurn(shown, 180f, 1f / 60f);
            Assert.Less(Mathf.Abs(Mathf.DeltaAngle(shown, 180f)), 10f, "and it is round within a fifth of a second");
        }
    }

    /// <summary>Melee lands where the player meant it: the nearest opponent in front is picked, lunged onto and swept.</summary>
    public sealed class MeleeAssistRulesTests
    {
        [Test]
        public void TheSwingPicksWhoeverIsNearestTheMiddleOfTheView()
        {
            Assert.IsTrue(MeleeAssistRules.Score(Vector3.zero, 0f, new Vector3(0f, 0f, 3f), MeleeAssistRules.MagnetRange, out float ahead));
            Assert.IsTrue(MeleeAssistRules.Score(Vector3.zero, 0f, new Vector3(2f, 0f, 2f), MeleeAssistRules.MagnetRange, out float aside));
            Assert.Less(ahead, aside, "straight ahead beats 45 degrees off, even a little further away");
            Assert.IsFalse(MeleeAssistRules.Score(Vector3.zero, 0f, new Vector3(0f, 0f, -3f), MeleeAssistRules.MagnetRange, out _), "not behind");
            Assert.IsFalse(MeleeAssistRules.Score(Vector3.zero, 0f, new Vector3(0f, 0f, 5f), MeleeAssistRules.MagnetRange, out _), "not out of the lunge's reach");
            Assert.IsFalse(MeleeAssistRules.Score(Vector3.zero, 0f, new Vector3(0f, 2f, 2f), MeleeAssistRules.MagnetRange, out _), "not up on a balcony");
            Assert.IsTrue(MeleeAssistRules.Score(Vector3.zero, 0f, new Vector3(.7f, 0f, .1f), MeleeAssistRules.MagnetRange, out _), "right beside him counts");
            Assert.IsFalse(MeleeAssistRules.Score(Vector3.zero, 0f, new Vector3(0f, 0f, 3.5f), MeleeAssistRules.BatMagnetRange, out _), "a bat has no lunge");
        }

        [Test]
        public void TheLungeStopsAtStrikingDistance()
        {
            Vector3 step = MeleeAssistRules.LungeStep(Vector3.zero, new Vector3(0f, 0f, 3f), Vector3.forward, 8f, .02f);
            Assert.AreEqual(.16f, step.magnitude, 1e-4f, "full speed while far");
            step = MeleeAssistRules.LungeStep(new Vector3(0f, 0f, 1.8f), new Vector3(0f, 0f, 3f), Vector3.forward, 8f, .1f);
            Assert.AreEqual(3f - MeleeAssistRules.StrikeDistance - 1.8f, step.magnitude, 1e-4f, "never closer than the sweet spot");
            Assert.AreEqual(0f, MeleeAssistRules.LungeStep(new Vector3(0f, 0f, 2.5f), new Vector3(0f, 0f, 3f), Vector3.forward, 8f, .1f).magnitude, 1e-5f,
                "already inside it: no push into them");
            // They dodged sideways: the lunge keeps its line and goes as far as where they were.
            step = MeleeAssistRules.LungeStep(Vector3.zero, new Vector3(2f, 0f, 3f), Vector3.forward, 8f, .02f);
            Assert.AreEqual(0f, Vector3.Angle(step, Vector3.forward), .01f);
        }

        [Test]
        public void TheBladeSweepsAWideArcAndFavoursItsTarget()
        {
            Assert.IsTrue(MeleeAssistRules.InSweep(Vector3.zero, Vector3.forward, new Vector3(0f, 0f, 2.3f), 2.4f, false));
            Assert.IsTrue(MeleeAssistRules.InSweep(Vector3.zero, Vector3.forward, new Vector3(1.4f, 0f, 1.4f), 2.4f, false), "45 degrees off is in the sweep");
            Assert.IsFalse(MeleeAssistRules.InSweep(Vector3.zero, Vector3.forward, new Vector3(2f, 0f, .2f), 2.4f, false), "beside him at arm's length is not");
            Assert.IsTrue(MeleeAssistRules.InSweep(Vector3.zero, Vector3.forward, new Vector3(.6f, 0f, -.1f), 2.4f, false), "right up close, a wider arc");
            Assert.IsFalse(MeleeAssistRules.InSweep(Vector3.zero, Vector3.forward, new Vector3(0f, 0f, 2.7f), 2.4f, false));
            Assert.IsTrue(MeleeAssistRules.InSweep(Vector3.zero, Vector3.forward, new Vector3(0f, 0f, 2.7f), 2.4f, true), "the target is caught a little further out");
            Assert.IsFalse(MeleeAssistRules.InSweep(Vector3.zero, Vector3.forward, new Vector3(0f, 1.6f, 1f), 2.4f, true), "not on another floor");
        }

        [Test]
        public void TheBodyTurnsIntoTheBlowAtACappedRate()
        {
            Assert.AreEqual(20f, MeleeAssistRules.Turn(0f, 20f, .1f), .01f);
            Assert.AreEqual(MeleeAssistRules.TurnDegreesPerSecond * .02f, MeleeAssistRules.Turn(0f, 90f, .02f), .01f);
        }
    }
}
