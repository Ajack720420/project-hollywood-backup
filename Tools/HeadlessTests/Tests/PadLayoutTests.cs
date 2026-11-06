using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using NUnit.Framework;
using ProjectHollywood.Gameplay;

namespace ProjectHollywood.Headless.Tests
{
    /// <summary>
    /// The controller's one list of buttons: every job on its own button, and nothing else in the game spelling a button out. The axe's
    /// ticket once said R2 long after the axe had moved to Square; this is what stops that happening again.
    /// </summary>
    public sealed class PadLayoutTests
    {
        private static IEnumerable<(string name, PadBinding binding)> Bindings() =>
            typeof(PadLayout).GetFields(BindingFlags.Public | BindingFlags.Static)
                .Where(f => f.FieldType == typeof(PadBinding))
                .Select(f => (f.Name, (PadBinding)f.GetValue(null)));

        [Test]
        public void EveryJobHasItsOwnButton()
        {
            var all = Bindings().ToList();
            Assert.GreaterOrEqual(all.Count, 16);
            var clashes = all.GroupBy(b => (b.binding.control, b.binding.dir)).Where(g => g.Count() > 1).Select(g => string.Join("+", g.Select(x => x.name))).ToList();
            Assert.IsEmpty(clashes, "two jobs on one button");
        }

        [Test]
        public void EveryButtonOnThePadHasAJob()
        {
            var bound = Bindings().Select(b => b.binding.control).ToHashSet();
            foreach (PadControl control in Enum.GetValues(typeof(PadControl))) Assert.Contains(control, bound.ToList(), control + " does nothing");
        }

        [Test]
        public void TheFingersDoTheHoldingAndTheThumbsStayOnTheSticks()
        {
            // Point the right stick while holding: the same thumb can't do both, so the wheel has to be a finger.
            Assert.That(PadLayout.Wheel.control, Is.EqualTo(PadControl.L1).Or.EqualTo(PadControl.R1).Or.EqualTo(PadControl.L2).Or.EqualTo(PadControl.R2));
            // A guest's way out mid-chase: moving and looking at the same time.
            Assert.That(PadLayout.Item.control, Is.EqualTo(PadControl.R1));
            Assert.That(PadLayout.Fire.control, Is.EqualTo(PadControl.R2), "every shooter's fire button");
            Assert.That(PadLayout.Swing.control, Is.EqualTo(PadControl.West), "the user's call, 2026-11-04");
        }

        [TestCase(true, "Triangle", "R2", "L3", "Share")]
        [TestCase(false, "Y", "RT", "LS press", "View")]
        public void ButtonsAreNamedForThePadInHand(bool playStation, string use, string fire, string sprint, string map)
        {
            Assert.AreEqual(use, PadLayout.Name(PadLayout.Use, playStation));
            Assert.AreEqual(fire, PadLayout.Name(PadLayout.Fire, playStation));
            Assert.AreEqual(sprint, PadLayout.Name(PadLayout.Sprint, playStation));
            Assert.AreEqual(map, PadLayout.Name(PadLayout.MapEmote, playStation));
            Assert.AreEqual("D-pad left", PadLayout.Name(PadLayout.Left, playStation));
            StringAssert.StartsWith("Hold ", PadLayout.Hold(PadLayout.Wheel, playStation));
        }

        [Test]
        public void FireUsesWhatWasPickedWhileItWorks()
        {
            Assert.AreEqual(WeaponSlot.TimeGun, PadFireRules.Guest(WeaponSlot.TimeGun, true, true, true, true));
            Assert.AreEqual(WeaponSlot.Gadget, PadFireRules.Guest(WeaponSlot.Gadget, true, true, true, true));
        }

        [Test]
        public void FireFallsThroughToWhateverWorks()
        {
            Assert.AreEqual(WeaponSlot.FreezeRay, PadFireRules.Guest(WeaponSlot.TimeGun, true, false, false, true), "picked ran dry");
            Assert.AreEqual(WeaponSlot.TimeGun, PadFireRules.Guest(null, false, true, true, true));
            Assert.AreEqual(WeaponSlot.Gadget, PadFireRules.Guest(null, false, false, true, true));
            Assert.AreEqual(WeaponSlot.Bat, PadFireRules.Guest(null, false, false, false, true), "the trigger always does something");
            Assert.IsNull(PadFireRules.Guest(null, false, false, false, false), "unless there's truly nothing");
        }

        [TestCase(true)] [TestCase(false)]
        public void PracticeWalksThroughRealButtonsOnce(bool diddy)
        {
            var steps = PracticeRules.Steps(diddy);
            Assert.AreEqual(steps.Length, steps.Select(s => s.check).Distinct().Count(), "no step twice");
            foreach (var step in steps)
            {
                Assert.IsNotEmpty(step.title);
                Assert.IsNotEmpty(step.line);
                Assert.IsNotEmpty(PadLayout.Name(step.binding, true));
                Assert.LessOrEqual(step.line.Length, 90, step.title + " fits the card");
                Assert.IsFalse(PracticeRules.Done(step.check, default), step.title + " waits for the player");
            }
            Assert.AreEqual(PracticeCheck.Move, steps[0].check, "start with walking");
            Assert.Contains(PracticeCheck.Wheel, steps.Select(s => s.check).ToList());
            Assert.Contains(PracticeCheck.Map, steps.Select(s => s.check).ToList());
        }

        [Test]
        public void PracticeTeachesEachSideItsOwnButtons()
        {
            Assert.IsTrue(PracticeRules.Steps(true).Any(s => s.check == PracticeCheck.Sprint), "only Diddy sprints");
            Assert.IsFalse(PracticeRules.Steps(false).Any(s => s.check == PracticeCheck.Sprint));
            StringAssert.Contains("DODGE", PracticeRules.Steps(false).First(s => s.check == PracticeCheck.Item).title);
            StringAssert.Contains("BOTTLE", PracticeRules.Steps(true).First(s => s.check == PracticeCheck.Item).title);
        }

        [Test]
        public void PracticeMovesOnWhenTheButtonIsPressed()
        {
            Assert.IsTrue(PracticeRules.Done(PracticeCheck.Swing, new PracticeSignal { swing = true }));
            Assert.IsFalse(PracticeRules.Done(PracticeCheck.Swing, new PracticeSignal { fire = true }), "the right button only");
            Assert.IsFalse(PracticeRules.Done(PracticeCheck.Move, new PracticeSignal { moveSeconds = PracticeRules.MoveSeconds * .5f }));
            Assert.IsTrue(PracticeRules.Done(PracticeCheck.Move, new PracticeSignal { moveSeconds = PracticeRules.MoveSeconds }));
        }

        private static string Scripts([CallerFilePath] string here = "") =>
            Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here), "..", "..", "..", "Assets", "_Project", "Scripts"));

        // Only string literals: a comment can say what it likes.
        private static readonly Regex Literal = new Regex("\"(?:[^\"\\\\\\n]|\\\\.)*\"", RegexOptions.Compiled);
        private static readonly Regex ButtonName = new Regex(@"\b(R1|R2|R3|L1|L2|L3|RT|LT|RB|LB|Triangle|RS PRESS|RS press|LS press|D-pad (up|down|left|right|Up|Down|Left|Right))\b", RegexOptions.Compiled);

        [Test]
        public void NothingOutsideTheLayoutSpellsOutAButton()
        {
            // The layout itself, the file that reads the pad, and the TV page (whose buttons are its own and mouse-like).
            var allowed = new HashSet<string> { "PadLayout.cs", "GameControls.cs", "ControllerRules.cs", "PlayerMenuUI.HangoutTv.cs" };
            var bad = new List<string>();
            foreach (var file in Directory.EnumerateFiles(Scripts(), "*.cs", SearchOption.AllDirectories))
            {
                if (file.Contains(Path.DirectorySeparatorChar + "Editor" + Path.DirectorySeparatorChar) || allowed.Contains(Path.GetFileName(file))) continue;
                int number = 0;
                foreach (var line in File.ReadLines(file))
                {
                    number++;
                    string code = line.TrimStart();
                    if (code.StartsWith("//") || code.StartsWith("///")) continue;
                    foreach (Match literal in Literal.Matches(line))
                        if (ButtonName.IsMatch(Regex.Replace(literal.Value, @"\{[^{}]*\}", ""))) bad.Add($"{Path.GetFileName(file)}:{number} {literal.Value}");
                }
            }
            Assert.IsEmpty(bad, "use GameControls.PadName(PadLayout.X) so the prompt can't drift from the button:\n" + string.Join("\n", bad));
        }
    }
}
