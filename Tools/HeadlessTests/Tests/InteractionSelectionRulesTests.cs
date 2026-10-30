using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Player;

namespace ProjectHollywood.Headless.Tests
{
    public sealed class InteractionSelectionRulesTests
    {
        [Test]
        public void AnAvailableActionWinsOverANearerExplanation()
        {
            Assert.IsTrue(InteractionSelectionRules.Prefer(true, 2f, false, .1f));
            Assert.IsFalse(InteractionSelectionRules.Prefer(false, .1f, true, 2f));
        }

        [TestCase(true)] [TestCase(false)]
        public void DistanceAndFacingStillChooseWithinTheSameAvailabilityGroup(bool available)
        {
            Assert.IsTrue(InteractionSelectionRules.Prefer(available, .4f, available, .8f));
            Assert.IsFalse(InteractionSelectionRules.Prefer(available, .8f, available, .4f));
        }

        [TestCase("F", "Space", "[F] / [Space] Vault")]
        [TestCase("Square", "Cross", "[Square] / [Cross] Vault")]
        [TestCase("USE", "JUMP", "[USE] / [JUMP] Vault")]
        public void VaultPromptsUseTheCurrentBindings(string interact, string jump, string expected)
        {
            Assert.AreEqual(expected, InteractionSelectionRules.BindPrompt("[F / Space] Vault", interact, jump));
            Assert.AreEqual($"[{interact}] Open", InteractionSelectionRules.BindPrompt("[F] Open", interact, jump));
        }

        [Test]
        public void TouchVaultAndWindowPromptsActuallyOfferTheUseButton()
        {
            var prompt = InteractionSelectionRules.BindPrompt("[F / Space] Dive out the window", "USE", "JUMP");
            Assert.IsTrue(TouchControlRules.PromptOffersUse(prompt));
            Assert.IsFalse(TouchControlRules.PromptOffersUse(InteractionSelectionRules.BindPrompt("Seat taken", "USE", "JUMP")));
        }
    }
}
