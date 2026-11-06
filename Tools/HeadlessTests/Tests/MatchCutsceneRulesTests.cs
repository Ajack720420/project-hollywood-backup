using System;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using UnityEngine;

namespace ProjectHollywood.Headless.Tests
{
    /// <summary>The pre-match scene's clock, framing and words.</summary>
    public sealed class MatchCutsceneRulesTests
    {
        [Test]
        public void TheSceneIsCountedBackFromTheEndOfTheCountdown()
        {
            const float length = 10f;
            Assert.AreEqual(length, MatchCutsceneRules.SceneTime(MatchCutsceneRules.EndsAtTimer, length), 1e-4f, "it's over as the 3-2-1 starts");
            Assert.AreEqual(0f, MatchCutsceneRules.SceneTime(MatchCutsceneRules.EndsAtTimer + length, length), 1e-4f);
            Assert.Less(MatchCutsceneRules.SceneTime(MatchBriefingRules.CountdownSeconds, length), 0f, "the countdown is longer than the scene: it starts a little in");
        }

        [Test]
        public void TheLongestSceneStillEndsBeforeTheBigNumbers()
        {
            Assert.AreEqual(MatchBriefingRules.CountdownSeconds - MatchBriefingRules.EndsAtTimer, MatchCutsceneRules.MaxSeconds, 1e-4f);
            Assert.GreaterOrEqual(MatchCutsceneRules.MaxSeconds, 10f, "room for the 8 to 10 seconds that were asked for");
        }

        [Test]
        public void TheClockRunsOnFramesAndLeansTowardTheMatch()
        {
            float clock = 2f;
            float next = MatchCutsceneRules.StepClock(clock, 2f + 1f / 60f, 1f / 60f);
            Assert.AreEqual(2f + 1f / 60f, next, .002f, "in step, it just runs");
            next = MatchCutsceneRules.StepClock(clock, 2.2f, 1f / 60f);
            Assert.Greater(next, 2f + 1f / 60f, "behind the match, it catches up");
            Assert.Less(next, 2.2f, "gently");
        }

        [Test]
        public void TheClockNeverRunsBackwards()
        {
            float clock = 5f;
            for (int i = 0; i < 60; i++)
            {
                float next = MatchCutsceneRules.StepClock(clock, 4.8f, 1f / 60f);
                Assert.GreaterOrEqual(next, clock);
                clock = next;
            }
            Assert.AreEqual(5f, MatchCutsceneRules.StepClock(5f, 1f, 1f / 60f), 1e-4f, "far ahead of the match, it waits");
        }

        [Test]
        public void ABigGapJumpsStraightThere()
        {
            Assert.AreEqual(7f, MatchCutsceneRules.StepClock(5f, 7f, 1f / 60f), 1e-4f, "after a long hitch, or joining part-way");
        }

        [Test]
        public void TheClockSurvivesAPause()
        {
            float clock = 5f;
            for (int i = 0; i < 600; i++) clock = MatchCutsceneRules.StepClock(clock, 5f, 1f / 60f);
            Assert.Less(clock, 5f + MatchCutsceneRules.SnapGap + .05f, "a paused match stops the scene within a beat");
        }

        [TestCase(16f / 9f)] [TestCase(4f / 3f)]
        public void ANarrowerScreenGetsBars(float aspect)
        {
            float height = MatchCutsceneRules.PictureHeight(aspect);
            Assert.Less(height, 1f);
            Assert.AreEqual(aspect / MatchCutsceneRules.PlanAspect, height, 1e-4f);
        }

        [TestCase(2.39f)] [TestCase(3f)]
        public void AWideScreenFillsWithThePicture(float aspect) => Assert.AreEqual(1f, MatchCutsceneRules.PictureHeight(aspect), 1e-4f);

        [Test]
        public void TheCameraWidensSoThePlannedViewFillsTheBand()
        {
            const float fov = 30f, height = .75f;
            float wide = MatchCutsceneRules.WidenedFov(fov, height);
            Assert.Greater(wide, fov);
            // The planned view's height, as a share of the whole screen's, is the band.
            Assert.AreEqual(height, Mathf.Tan(fov * Mathf.Deg2Rad * .5f) / Mathf.Tan(wide * Mathf.Deg2Rad * .5f), 1e-3f);
            Assert.AreEqual(fov, MatchCutsceneRules.WidenedFov(fov, 1f), 1e-4f, "no bars, nothing to do");
        }

        [Test]
        public void ALensTurnsIntoAFieldOfViewAtThePlansShape()
        {
            Assert.Less(MatchCutsceneRules.LensToFov(85f), MatchCutsceneRules.LensToFov(24f), "a longer lens sees less");
            Assert.That(MatchCutsceneRules.LensToFov(35f), Is.InRange(20f, 30f));
        }

        [Test]
        public void ALineFadesInAndOutAcrossItsTime()
        {
            Assert.AreEqual(0f, MatchCutsceneRules.Appear(.9f, 1f, 3f), 1e-4f);
            Assert.AreEqual(1f, MatchCutsceneRules.Appear(2f, 1f, 3f), 1e-4f);
            Assert.AreEqual(0f, MatchCutsceneRules.Appear(3.1f, 1f, 3f), 1e-4f);
            Assert.That(MatchCutsceneRules.Appear(1.1f, 1f, 3f), Is.InRange(.01f, .99f));
        }

        [Test]
        public void TheGuestsWordsAreTheBriefingsWithTheirOwnButton()
        {
            var words = MatchCutsceneRules.ForGuest(CutsceneStages.Freakwood, "Triangle");
            var briefing = MatchBriefingRules.ForGuest("Triangle");
            Assert.AreEqual(briefing.title, words.role);
            Assert.AreEqual(briefing.closer, words.closer);
            Assert.AreEqual(3, words.steps.Length);
            for (int i = 0; i < 3; i++) Assert.AreEqual(briefing.steps[i].title, words.steps[i].title);
            StringAssert.Contains("[Triangle]", words.steps[0].line);
            StringAssert.Contains("[Triangle]", words.steps[1].line);
            StringAssert.Contains("gate", words.steps[2].line);
        }

        [Test]
        public void DiddysWordsAreTheBriefingsWithHisOwnButtons()
        {
            var words = MatchCutsceneRules.ForDiddy(CutsceneStages.Detroit, "D-pad up", "Square", "R2", "Hold L2", MatchCutsceneRules.PadStrikes("Square", "R2", "Hold L2"));
            var briefing = MatchBriefingRules.ForDiddy("", "");
            Assert.AreEqual(briefing.title, words.role);
            Assert.AreEqual(briefing.closer, words.closer);
            for (int i = 0; i < 3; i++) Assert.AreEqual(briefing.steps[i].title, words.steps[i].title);
            StringAssert.Contains("[D-pad up]", words.steps[0].line);
            StringAssert.Contains("[Square]", words.steps[1].line);
            StringAssert.Contains("[R2]", words.steps[1].line);
            StringAssert.Contains("[Hold L2]", words.steps[1].line);
            StringAssert.Contains("[Square]", words.steps[2].line);
        }

        [Test]
        public void TheLinesAreShortEnoughToReadInAShot()
        {
            foreach (var stage in CutsceneStages.All)
                foreach (var words in new[]
                {
                    MatchCutsceneRules.ForGuest(stage, "Triangle"),
                    MatchCutsceneRules.ForDiddy(stage, "D-pad up", "Square", "R2", "Hold L2", MatchCutsceneRules.PadStrikes("Square", "R2", "Hold L2")),
                    MatchCutsceneRules.ForDiddy(stage, "Enter", "Click", "Click", "", MatchCutsceneRules.OtherStrikes("Click")),
                })
                    foreach (var step in words.steps)
                    {
                        // About 2.2 seconds a shot, at the reading speed of about 2.5 words a second (Flint's own rule of thumb), plus the title.
                        int count = step.line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Count(w => w.Any(char.IsLetterOrDigit));
                        Assert.LessOrEqual(count, 9, step.line);
                        Assert.LessOrEqual(step.line.Length, 56, step.line + " fits the card");
                    }
        }

        [Test]
        public void EveryStageSaysWhereItIsAndHasADifferentJokeForEachSide()
        {
            foreach (var stage in CutsceneStages.All)
            {
                Assert.IsNotEmpty(stage.slate, stage.scene);
                Assert.IsNotEmpty(stage.place, stage.scene);
                Assert.IsNotEmpty(stage.guestQuip, stage.scene);
                Assert.IsNotEmpty(stage.diddyQuip, stage.scene);
                Assert.AreNotEqual(stage.guestQuip, stage.diddyQuip);
            }
            Assert.AreEqual(CutsceneStages.All.Length, CutsceneStages.All.Select(s => s.scene).Distinct().Count());
            Assert.AreEqual(CutsceneStages.All.Length, CutsceneStages.All.Select(s => s.slate).Distinct().Count());
        }

        [Test]
        public void TheStoryStaysPutInEachMapsOwnPlaces()
        {
            foreach (var stage in CutsceneStages.All)
            {
                var marks = new[] { stage.evidence, stage.starlink, stage.gate, stage.party };
                Assert.AreEqual(4, marks.Select(m => m.at).Distinct().Count(), stage.scene + " has four different places");
                foreach (int item in new[] { stage.guestItem, stage.diddyItem }) Assert.That(item, Is.InRange(0, ReceiptRules.ItemNames.Length - 1));
                Assert.AreNotEqual(stage.guestItem, stage.diddyItem, stage.scene + " shows each side different evidence");
            }
        }

        [Test]
        public void ADarkPlaceOnAMapCanHaveItsOwnGrade()
        {
            var stage = new CutsceneStage { exposure = .5f, craneExposure = 1f, partyExposure = 1.5f };
            Assert.AreEqual(1f, stage.ExposureFor("opening"), 1e-4f);
            Assert.AreEqual(1.5f, stage.ExposureFor("find"), 1e-4f);
            Assert.AreEqual(1.5f, stage.ExposureFor("reveal"), 1e-4f);
            Assert.AreEqual(.5f, stage.ExposureFor("gate"), 1e-4f, "none of its own: it follows the map's");
            Assert.AreEqual(.5f, stage.ExposureFor("photo"), 1e-4f);
        }

        [Test]
        public void DiddyXraysFromTheWalkUnlessAMapSaysOtherwise()
        {
            var party = new StageMark(1f, 0f, 2f, 0f);
            var stage = new CutsceneStage { party = party };
            Assert.AreEqual(party.at, stage.Find.at);
            stage.findMark = new StageMark(5f, 0f, 6f, 90f);
            Assert.AreEqual(new Vector3(5f, 0f, 6f), stage.Find.at);
        }

        [Test]
        public void HowFarSomeoneIsFromTheLensPathIsMeasuredOnTheGround()
        {
            var a = new Vector3(0f, 1f, 0f);
            var b = new Vector3(10f, 5f, 0f);
            Assert.AreEqual(3f, MatchCutsceneRules.GroundDistanceToPath(new Vector3(5f, 0f, 3f), a, b), 1e-4f, "beside it");
            Assert.AreEqual(5f, MatchCutsceneRules.GroundDistanceToPath(new Vector3(15f, 0f, 0f), a, b), 1e-4f, "past its end");
            Assert.AreEqual(2f, MatchCutsceneRules.GroundDistanceToPath(new Vector3(0f, 0f, 2f), a, a), 1e-4f, "a camera that stays put");
        }

        [Test]
        public void AMarksSpaceRunsAwayFromTheCamera()
        {
            var north = new StageMark(10f, 0f, 20f, 0f);
            Assert.AreEqual(new Vector3(10f, 1f, 23f), north.World(0f, 1f, 3f));
            Assert.AreEqual(new Vector3(12f, 0f, 20f), north.World(2f, 0f, 0f), "and +X is the right of the picture");
            var east = new StageMark(0f, 0f, 0f, 90f);
            Vector3 away = east.World(0f, 0f, 5f);
            Assert.AreEqual(5f, away.x, 1e-3f);
            Assert.AreEqual(0f, away.z, 1e-3f);
        }
    }
}
