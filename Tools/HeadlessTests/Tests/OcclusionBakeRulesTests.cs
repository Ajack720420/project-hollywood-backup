using System.IO;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using NUnit.Framework;
using ProjectHollywood.Editor;
using UnityEngine;

namespace ProjectHollywood.Headless.Tests
{
    /// <summary>
    /// The occlusion bake's sorting: a wrong occluder is a hole in the world (a door baked shut, a window that hides the
    /// street, a fence piece that keeps hiding an opened gate), so these are the cases that must never be occluders.
    /// </summary>
    public sealed class OcclusionBakeRulesTests
    {
        [Test]
        public void MovingPartsStayOutOfTheBake()
        {
            var reason = OcclusionBakeRules.Classify(moves: true, hidden: false, seeThrough: false, 1f, 2.2f, .05f);
            Assert.AreEqual(OcclusionReason.Moves, reason, "a door leaf");
            Assert.AreEqual(OcclusionRole.Neither, OcclusionBakeRules.Role(reason));
            Assert.AreEqual(OcclusionReason.Moves, OcclusionBakeRules.Classify(true, true, true, 0f, 0f, 0f), "moving wins over every other reason");
        }

        [Test]
        public void SkyDomesAndFarPlanesStayOutOfTheBake()
        {
            var sky = OcclusionBakeRules.Classify(false, false, false, 1.25e8f, 1.25e8f, 1.25e8f);
            Assert.AreEqual(OcclusionReason.Surrounds, sky, "the Mansion's recovered sky sphere");
            Assert.AreEqual(OcclusionRole.Neither, OcclusionBakeRules.Role(sky));
            Assert.AreEqual(OcclusionReason.Surrounds, OcclusionBakeRules.Classify(false, hidden: true, false, 9000f, 1f, 9000f), "a switched-off cloud disk");
            Assert.AreEqual(OcclusionReason.Solid, OcclusionBakeRules.Classify(false, false, false, 600f, .5f, 600f), "a ground slab under the whole map");
        }

        [TestCase(2000, false)]
        [TestCase(2449, false)]
        [TestCase(2450, true)]
        [TestCase(3000, true)]
        public void CutoutAndTransparentMaterialsAreSeeThrough(int renderQueue, bool seeThrough) =>
            Assert.AreEqual(seeThrough, OcclusionBakeRules.SeeThrough(renderQueue));

        [Test]
        public void GlassAndSwitchedOffPiecesAreHiddenButHideNothing()
        {
            var glass = OcclusionBakeRules.Classify(false, false, seeThrough: true, 1.2f, 1.5f, .02f);
            var fence = OcclusionBakeRules.Classify(false, hidden: true, false, 3f, 2f, .1f);
            Assert.AreEqual(OcclusionRole.Occludee, OcclusionBakeRules.Role(glass));
            Assert.AreEqual(OcclusionRole.Occludee, OcclusionBakeRules.Role(fence));
        }

        [TestCase(4f, 2.6f, .15f, OcclusionReason.Solid)]     // a wall
        [TestCase(12f, .2f, 9f, OcclusionReason.Solid)]       // a floor slab
        [TestCase(.5f, 3f, .5f, OcclusionReason.Small)]       // a post
        [TestCase(2f, .05f, .05f, OcclusionReason.Small)]     // a rail
        [TestCase(.3f, .4f, .3f, OcclusionReason.Small)]      // a vase
        public void OnlyBroadSolidPiecesOcclude(float x, float y, float z, OcclusionReason expected)
        {
            var reason = OcclusionBakeRules.Classify(false, false, false, x, y, z);
            Assert.AreEqual(expected, reason);
            Assert.AreEqual(expected == OcclusionReason.Solid ? OcclusionRole.Occluder : OcclusionRole.Occludee, OcclusionBakeRules.Role(reason));
        }

        [Test]
        public void TheMansionBakesFinerThanTheStreets()
        {
            OcclusionBakeRules.BakeSettings("Mansion", out float mansion, out float mansionHole, out _);
            OcclusionBakeRules.BakeSettings("DetroitNeighborhood", out float detroit, out float detroitHole, out float backface);
            Assert.Less(mansion, detroit);
            Assert.LessOrEqual(mansionHole, .25f, "door cracks, not doorways, count as closed");
            Assert.LessOrEqual(detroitHole, .25f);
            Assert.AreEqual(100f, backface, "keep every view cell, even inside one-sided art");
        }

        [Test]
        public void TheViewVolumeWrapsTheWalkableAreaAndTheCamera()
        {
            OcclusionBakeRules.ViewVolume(new Vector3(-50f, 0f, -80f), new Vector3(70f, 6f, 40f), out var center, out var size);
            Assert.AreEqual(120f + 2f * OcclusionBakeRules.ViewMargin, size.x, 1e-4f);
            Assert.AreEqual(120f + 2f * OcclusionBakeRules.ViewMargin, size.z, 1e-4f);
            Assert.AreEqual(6f + 1f + OcclusionBakeRules.ViewHeight, size.y, 1e-4f, "a metre under the lowest floor to the orbit height over the highest");
            Assert.AreEqual(10f, center.x, 1e-4f);
            Assert.AreEqual(-20f, center.z, 1e-4f);
            Assert.AreEqual((-1f + 6f + OcclusionBakeRules.ViewHeight) * .5f, center.y, 1e-4f);
        }

        // ------------------------------------------------------------------ drift guards

        [Test]
        public void TheBakeLeavesOutWhatTheBotsTreatAsMoving()
        {
            // BotNavigationWorld keeps door leaves, closet leaves and carts out of the navmesh because they move; the bake
            // must leave the same things out.
            string bots = File.ReadAllText(Path.Combine(ScriptsRoot(), "Player", "BotNavigationWorld.cs"));
            string bake = File.ReadAllText(Path.Combine(ScriptsRoot(), "Editor", "OcclusionCullingBake.cs"));
            foreach (Match m in Regex.Matches(bots, @"FindObjectsByType<(\w+)>[^\n]*\n[^\n]*ignoreFromBuild|foreach \(var \w+ in FindObjectsByType<(\w+)>"))
            {
                string type = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
                if (type == "NetworkPlayerCharacter") continue;
                StringAssert.Contains(type, bake, $"{type} moves for the bots, so the bake must know it moves too");
            }
            StringAssert.Contains("hingePivot", bake);
            StringAssert.Contains("leafPivots", bake);
        }

        [Test]
        public void TheBakeKnowsWhichFenceTheReceiptGatesOpen()
        {
            var constant = new Regex(@"PerimeterRoot\s*=\s*""([^""]+)""");
            string presenter = constant.Match(File.ReadAllText(Path.Combine(ScriptsRoot(), "Gameplay", "ReceiptWorldPresenter.cs"))).Groups[1].Value;
            string bake = constant.Match(File.ReadAllText(Path.Combine(ScriptsRoot(), "Editor", "OcclusionCullingBake.cs"))).Groups[1].Value;
            Assert.IsNotEmpty(presenter);
            Assert.AreEqual(presenter, bake);
        }

        private static string ScriptsRoot([CallerFilePath] string here = "") =>
            Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here), "..", "..", "..", "Assets", "_Project", "Scripts"));
    }
}
