using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;

namespace ProjectHollywood.Headless.Tests
{
    public sealed class JumpRulesTests
    {
        private const float Tick = .02f;

        [Test]
        public void GroundedPressLaunchesOnceWithoutRepeatingInTheAirOrOnLanding()
        {
            var state = new JumpWindowState();
            Assert.IsTrue(JumpRules.Step(ref state, true, true, true, Tick));
            for (int i = 0; i < 30; i++) Assert.IsFalse(JumpRules.Step(ref state, false, false, true, Tick));
            Assert.IsFalse(JumpRules.Step(ref state, true, false, true, Tick));
        }

        [TestCase(.02f)] [TestCase(.016666667f)] [TestCase(.008333333f)]
        public void PressJustBeforeLandingSurvivesUntilContact(float dt)
        {
            var state = new JumpWindowState();
            Assert.IsFalse(JumpRules.Step(ref state, false, true, true, dt));
            for (int i = 0; i < (int)(.06f / dt); i++) Assert.IsFalse(JumpRules.Step(ref state, false, false, true, dt));
            Assert.IsTrue(JumpRules.Step(ref state, true, false, true, dt));
            Assert.IsFalse(JumpRules.Step(ref state, true, false, true, dt), "one press must not bounce twice");
        }

        [Test]
        public void AnOldAirbornePressExpiresInsteadOfJumpingMuchLater()
        {
            var state = new JumpWindowState();
            JumpRules.Step(ref state, false, true, true, Tick);
            for (int i = 0; i < 10; i++) JumpRules.Step(ref state, false, false, true, Tick);
            Assert.IsFalse(JumpRules.Step(ref state, true, false, true, Tick));
        }

        [TestCase(.02f)] [TestCase(.016666667f)] [TestCase(.008333333f)]
        public void SteppingOffAnEdgeKeepsABriefJumpOpportunity(float dt)
        {
            var state = new JumpWindowState();
            JumpRules.Step(ref state, true, false, true, dt);
            for (int i = 0; i < (int)(.04f / dt); i++) JumpRules.Step(ref state, false, false, true, dt);
            Assert.IsTrue(JumpRules.Step(ref state, false, true, true, dt));
            Assert.IsFalse(JumpRules.Step(ref state, false, true, true, dt), "grace cannot grant a second air jump");
        }

        [Test]
        public void FallingForTooLongDoesNotGrantAnAirJump()
        {
            var state = new JumpWindowState();
            JumpRules.Step(ref state, true, false, true, Tick);
            for (int i = 0; i < 10; i++) JumpRules.Step(ref state, false, false, true, Tick);
            Assert.IsFalse(JumpRules.Step(ref state, false, true, true, Tick));
        }

        [Test]
        public void DisablingJumpClearsBothBufferedInputAndEdgeGrace()
        {
            var state = new JumpWindowState { buffered = .1f, grounded = .08f };
            Assert.IsFalse(JumpRules.Step(ref state, true, true, false, Tick));
            Assert.IsTrue(JumpRules.SameState(default, state));
            Assert.IsFalse(JumpRules.Step(ref state, false, false, true, Tick));
            Assert.IsFalse(JumpRules.Step(ref state, true, false, true, Tick));
        }

        [Test]
        public void SnapshotRestoresThePendingJumpForMovementReplay()
        {
            var state = new JumpWindowState();
            var press = new MovementCommand { sequence = 1, jump = true };
            Assert.IsFalse(JumpRules.Step(ref state, false, press.jump, !press.cancelJump, Tick));
            var snapshot = new MovementSnapshot { sequence = 1, jumpState = state };
            JumpRules.Step(ref state, false, false, true, Tick);
            var replay = snapshot.jumpState;
            JumpRules.Step(ref replay, false, false, true, Tick);
            Assert.IsTrue(JumpRules.SameState(state, replay));
            Assert.IsTrue(JumpRules.Step(ref state, true, false, true, Tick));
            Assert.IsTrue(JumpRules.Step(ref replay, true, false, true, Tick));
        }

        [Test]
        public void MenuCancellationTravelsWithTheMovementCommand()
        {
            var state = new JumpWindowState { buffered = .1f };
            var menu = new MovementCommand { sequence = 2, jump = true, cancelJump = true };
            Assert.IsFalse(JumpRules.Step(ref state, true, menu.jump, !menu.cancelJump, Tick));
            Assert.IsFalse(JumpRules.Step(ref state, true, false, true, Tick));
        }
    }
}
