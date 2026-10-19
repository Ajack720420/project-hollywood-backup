#if UNITY_EDITOR
using NUnit.Framework;
using ProjectHollywood.Player;
using UnityEngine;

namespace ProjectHollywood.Editor.Tests
{
    // A bot input is applied on every 50 Hz physics step until the bot's next decision, which on a slow frame is up to
    // sixteen steps. These pin down that the travel allowance, not the frame length, decides how far one input goes.
    public sealed class BotTravelLimitTests
    {
        const float Step = .02f;

        static float Travel(Vector3 velocity, int steps, float allowance, out Vector3 last)
        {
            float remaining = allowance, travelled = 0; last = velocity;
            for (int i = 0; i < steps; i++)
            {
                last = BotTravelLimit.Step(velocity, Step, ref remaining);
                travelled += new Vector2(last.x, last.z).magnitude * Step;
            }
            return travelled;
        }

        [Test]
        public void AnUnlimitedInputMovesAtFullSpeedEveryStep()
        {
            float remaining = BotTravelLimit.Unlimited;
            var velocity = new Vector3(3, -2, 4);
            Assert.AreEqual(velocity, BotTravelLimit.Step(velocity, Step, ref remaining));
            Assert.IsTrue(float.IsPositiveInfinity(remaining));
            Assert.AreEqual(5 * Step * 16, Travel(velocity, 16, BotTravelLimit.Unlimited, out _), 1e-4f);
        }

        [Test]
        public void ASlowFrameStopsTheBotAtItsAllowanceInsteadOfCarryingItOn()
        {
            // A guest at 6 m/s held for a 0.333 s frame used to cover about 2 m on one input.
            float travelled = Travel(new Vector3(0, 0, 6), 16, .65f, out var last);
            Assert.AreEqual(.65f, travelled, 1e-4f);
            Assert.AreEqual(0, new Vector2(last.x, last.z).magnitude, 1e-6f, "the spent input stands still");
        }

        [Test]
        public void AFastFrameIsNotSlowedByTheAllowance()
        {
            Assert.AreEqual(6 * Step, Travel(new Vector3(0, 0, 6), 1, .65f, out _), 1e-5f);
            Assert.AreEqual(6 * Step * 3, Travel(new Vector3(0, 0, 6), 3, .65f, out _), 1e-5f);
        }

        [Test]
        public void ArrivalDoesNotDependOnHowManyPhysicsStepsAFrameHas()
        {
            // Aim at a point 0.37 m away: whatever the frame length, the bot ends on it rather than past it.
            foreach (int steps in new[] { 1, 2, 3, 7, 16 })
            {
                var position = Vector3.zero; var target = new Vector3(.37f, 0, 0);
                for (int frame = 0; frame < 40; frame++)
                {
                    Vector3 to = target - position; to.y = 0;
                    if (to.magnitude < .001f) break;
                    float remaining = to.magnitude;
                    for (int i = 0; i < steps; i++) position += BotTravelLimit.Step(to.normalized * 6, Step, ref remaining) * Step;
                }
                Assert.AreEqual(0, (target - position).magnitude, 1e-4f, steps + " physics steps per frame");
            }
        }

        [Test]
        public void GravityAndJumpsAreNeverLimited()
        {
            float remaining = 0;
            var result = BotTravelLimit.Step(new Vector3(4, -9.8f, 0), Step, ref remaining);
            Assert.AreEqual(new Vector3(0, -9.8f, 0), result);
        }

        [Test]
        public void BadAllowancesStopTheBotAndAZeroStepSpendsNothing()
        {
            Assert.AreEqual(0f, BotTravelLimit.Sanitize(float.NaN));
            Assert.AreEqual(0f, BotTravelLimit.Sanitize(-1));
            Assert.AreEqual(.4f, BotTravelLimit.Sanitize(.4f));
            float remaining = .5f;
            BotTravelLimit.Step(new Vector3(6, 0, 0), 0, ref remaining);
            Assert.AreEqual(.5f, remaining);
        }
    }
}
#endif
