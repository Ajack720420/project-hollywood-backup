using NUnit.Framework;
using ProjectHollywood.Config;
using ProjectHollywood.Player;
using UnityEngine;

namespace ProjectHollywood.Headless.Tests
{
    [NonParallelizable]
    public sealed class TouchInputStateTests
    {
        private bool _mobile, _controller;
        private int _frame;

        [SetUp]
        public void Start()
        {
            _mobile = Application.isMobilePlatform; _controller = GameControls.UsingController; _frame = Time.frameCount;
            Application.isMobilePlatform = true; GameControls.UsingController = false; Time.frameCount = 100;
            TouchControls.Reset();
        }

        [TearDown]
        public void Finish()
        {
            TouchControls.Reset();
            Application.isMobilePlatform = _mobile; GameControls.UsingController = _controller; Time.frameCount = _frame;
        }

        private static GameplayInput Read()
        {
            var input = new GameplayInput();
            TouchControls.Apply(ref input, new PlayerSettingsData());
            return input;
        }

        [Test]
        public void BottlePressStartsOnceButTheHoldSurvivesUntilRelease()
        {
            TouchControls.Press(TouchButton.OilBottle); TouchControls.SetHeld(TouchButton.OilBottle, true);
            var first = Read();
            Assert.IsTrue(first.oilBottle && first.oilBottleHeld);
            Time.frameCount++;
            var held = Read();
            Assert.IsFalse(held.oilBottle, "holding must not restart the pour timer");
            Assert.IsTrue(held.oilBottleHeld, "holding across frames allows the pour threshold to be reached");
            TouchControls.SetHeld(TouchButton.OilBottle, false);
            Assert.IsFalse(Read().oilBottleHeld);
        }

        [Test]
        public void InterruptionClearsMovementLookPendingActionsAndLatchedMicAndEmote()
        {
            TouchControls.SetStick(new Vector2(100, 0), 64);
            TouchControls.AddLook(new Vector2(40, 20));
            TouchControls.Press(TouchButton.Attack); TouchControls.Press(TouchButton.Talk);
            TouchControls.SetHeld(TouchButton.OilBottle, true); TouchControls.LatchEmote(true);
            TouchControls.Reset();
            var input = Read();
            Assert.AreEqual(Vector2.zero, input.move); Assert.AreEqual(Vector2.zero, input.look);
            Assert.IsFalse(input.attack || input.oilBottleHeld || input.emote || TouchControls.TalkHeld);
        }

        [Test]
        public void CancellationReleasesPointerOwnersSoFreshTouchesWork()
        {
            var pointer = new TouchPointerCapture();
            Assert.IsTrue(pointer.TryCapture(37));
            System.Action release = () => pointer.Cancel();
            TouchControls.Cancelled += release;
            try
            {
                TouchControls.Reset();
                Assert.IsTrue(pointer.TryCapture(82));
                Assert.IsFalse(pointer.Release(37), "a late release from the cancelled gesture cannot end the new one");
                Assert.IsTrue(pointer.Owns(82));
            }
            finally { TouchControls.Cancelled -= release; }
        }

        [TestCase(-1)] // Simulator mouse pointer IDs are negative.
        [TestCase(21)]
        public void AnotherFingerCannotStealOrReleaseAnActiveControl(int first)
        {
            var pointer = new TouchPointerCapture();
            Assert.IsTrue(pointer.TryCapture(first));
            Assert.IsFalse(pointer.TryCapture(first), "duplicate down must not trigger an action twice");
            Assert.IsFalse(pointer.TryCapture(99));
            Assert.IsFalse(pointer.Release(99));
            Assert.IsTrue(pointer.Owns(first));
            Assert.IsTrue(pointer.Release(first));
            Assert.IsTrue(pointer.TryCapture(99));
        }

        [Test]
        public void TouchHoldsDoNotLeakIntoControllerInput()
        {
            TouchControls.SetHeld(TouchButton.OilBottle, true); TouchControls.Press(TouchButton.Attack);
            GameControls.UsingController = true;
            Assert.IsFalse(Read().oilBottleHeld); Assert.IsFalse(Read().attack);
        }

        [Test]
        public void SwipesUseTouchSettingsEvenWhenControllerSettingsDiffer()
        {
            var settings = new PlayerSettingsData { lookSensitivity = 60, invertLookY = false, touchSensitivity = 240, invertTouchY = true };
            var pixels = new Vector2(40, 20);
            TouchControls.AddLook(pixels);
            var input = new GameplayInput();
            TouchControls.Apply(ref input, settings);
            Assert.AreEqual(TouchControlRules.LookDegrees(pixels, Screen.height, 240, true), input.look);
            settings.lookSensitivity = 300; settings.invertLookY = true;
            TouchControls.AddLook(pixels);
            input = new GameplayInput();
            TouchControls.Apply(ref input, settings);
            Assert.AreEqual(TouchControlRules.LookDegrees(pixels, Screen.height, 240, true), input.look);
        }

        [Test]
        public void CameraHasOneOwnerAcrossActionButtonsAndLookZones()
        {
            Assert.IsTrue(TouchControls.BeginLook(10));
            Assert.IsFalse(TouchControls.BeginLook(11));
            TouchControls.DragLook(11, new Vector2(400, 400));
            TouchControls.EndLook(11);
            Assert.IsFalse(TouchControls.BeginLook(12), "another finger cannot release the camera owner");
            var pixels = new Vector2(24, -8);
            TouchControls.DragLook(10, pixels);
            var settings = new PlayerSettingsData();
            Assert.AreEqual(TouchControlRules.LookDegrees(pixels, Screen.height, settings.TouchSensitivity, settings.InvertTouchY), Read().look);
            TouchControls.EndLook(10);
            Assert.IsTrue(TouchControls.BeginLook(11));
        }

        [Test]
        public void AnAttackAndItsDragKeepMovementAndAimWithoutRepeatingTheAttack()
        {
            TouchControls.SetStick(new Vector2(0, 64), 64);
            TouchControls.Press(TouchButton.Attack);
            Assert.IsTrue(TouchControls.BeginLook(7));
            TouchControls.DragLook(7, new Vector2(10, 0));
            var first = Read();
            Assert.IsTrue(first.attack);
            Assert.Greater(first.look.x, 0);
            Assert.Greater(first.move.y, 0);
            Time.frameCount++;
            TouchControls.DragLook(7, new Vector2(10, 0));
            var next = Read();
            Assert.IsFalse(next.attack, "sliding the action finger must not fire again");
            Assert.Greater(next.look.x, 0);
            Assert.Greater(next.move.y, 0);
        }

        [Test]
        public void ReleasingLookPreservesTheFinalSwipeOnlyUntilItIsRead()
        {
            TouchControls.BeginLook(-1);
            TouchControls.DragLook(-1, new Vector2(10, 0));
            TouchControls.EndLook(-1);
            Assert.Greater(Read().look.x, 0, "a release in the UI frame must not drop the final delta");
            Assert.AreEqual(Vector2.zero, Read().look);
            TouchControls.DragLook(-1, new Vector2(10, 0));
            Assert.AreEqual(Vector2.zero, Read().look, "the released finger no longer steers");
        }

        [Test]
        public void InterruptedAimCannotSteerOrReleaseTheNextGesture()
        {
            TouchControls.BeginLook(4);
            TouchControls.DragLook(4, new Vector2(10, 0));
            TouchControls.SetStick(new Vector2(0, 64), 64);
            TouchControls.Reset();
            Assert.IsFalse(TouchControls.StickSprinting);
            Assert.IsTrue(TouchControls.BeginLook(5));
            TouchControls.DragLook(4, new Vector2(500, 0));
            TouchControls.EndLook(4);
            Assert.AreEqual(Vector2.zero, Read().look);
            Assert.IsFalse(TouchControls.BeginLook(6));
            TouchControls.DragLook(5, new Vector2(10, 0));
            Assert.Greater(Read().look.x, 0);
        }

        [Test]
        public void SprintSurvivesRimJitterButNeedsANewPushAfterEasingBackOrReleasing()
        {
            TouchControls.SetStick(new Vector2(0, 94), 100);
            Assert.IsTrue(Read().sprint);
            foreach (float push in new[] { 91f, 86f, 80f, 89f })
            {
                TouchControls.SetStick(new Vector2(0, push), 100);
                Assert.IsTrue(Read().sprint, "small adjustments should not drop a sprint");
            }
            TouchControls.SetStick(new Vector2(0, 77), 100);
            Assert.IsFalse(Read().sprint);
            TouchControls.SetStick(new Vector2(0, 86), 100);
            Assert.IsFalse(Read().sprint);
            TouchControls.SetStick(new Vector2(0, 94), 100);
            Assert.IsTrue(Read().sprint);
            TouchControls.ReleaseStick();
            Assert.IsFalse(Read().sprint);
            TouchControls.SetStick(new Vector2(0, 86), 100);
            Assert.IsFalse(Read().sprint, "a new gesture starts as a walk");
        }
    }
}
