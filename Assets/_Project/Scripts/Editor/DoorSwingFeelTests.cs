#if UNITY_EDITOR
using NUnit.Framework;
using ProjectHollywood.Interaction;

namespace ProjectHollywood.Editor.Tests
{
    public sealed class DoorSwingFeelTests
    {
        [TestCase(true)]
        [TestCase(false)]
        public void SwingRunsFromStopToStopWithoutGoingBack(bool opening)
        {
            Assert.AreEqual(0f, DoorSwingFeel.Ease(0f, opening), 1e-5f);
            Assert.AreEqual(1f, DoorSwingFeel.Ease(1f, opening), 1e-5f);
            float last = 0f;
            for (float t = .02f; t <= 1f; t += .02f)
            {
                float share = DoorSwingFeel.Ease(t, opening);
                Assert.GreaterOrEqual(share, last, $"t={t}");
                last = share;
            }
        }

        [Test]
        public void OpeningSlowsIntoTheStopAndClosingSlamsIntoTheFrame()
        {
            const float step = .05f;
            float openStart = DoorSwingFeel.Ease(step, true), openEnd = 1f - DoorSwingFeel.Ease(1f - step, true);
            float closeStart = DoorSwingFeel.Ease(step, false), closeEnd = 1f - DoorSwingFeel.Ease(1f - step, false);
            Assert.Greater(openStart, openEnd * 2f, "a push opens fast and eases to the stop");
            Assert.Greater(closeEnd, closeStart * 2f, "a closing door is fastest as it meets the frame");
            Assert.AreEqual(90f / 280f, DoorSwingFeel.Duration(-90f, 280f), 1e-5f, "same total time as the old constant swing");
        }

        [Test]
        public void ReboundStaysOnTheInsideOfTheStopAndDiesOut()
        {
            float amplitude = DoorSwingFeel.ReboundDegrees(90f, true), peak = 0f;
            Assert.Greater(amplitude, 0f);
            Assert.AreEqual(0f, DoorSwingFeel.ReboundDegrees(10f, true), "small nudges don't bounce");
            for (float t = 0f; t < DoorSwingFeel.ReboundSeconds; t += .005f)
            {
                float rebound = DoorSwingFeel.Rebound(t, amplitude);
                Assert.GreaterOrEqual(rebound, 0f, "never past the stop");
                peak = UnityEngine.Mathf.Max(peak, rebound);
            }
            Assert.That(peak, Is.InRange(.5f, 12f - 1f), "visible, but well inside the bots' 12 degree open clearance");
            Assert.AreEqual(0f, DoorSwingFeel.Rebound(DoorSwingFeel.ReboundSeconds, amplitude));
            Assert.AreEqual(0f, DoorSwingFeel.Rebound(-1f, amplitude));
        }
    }
}
#endif
