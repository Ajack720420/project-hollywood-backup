using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using NUnit.Framework;
using ProjectHollywood.Audio;
using ProjectHollywood.Gameplay;

namespace ProjectHollywood.Headless.Tests
{
    /// <summary>Character voice lines (Audio/VoiceLineRules): who says what, how often, and where the takes live.</summary>
    public sealed class VoiceLineRulesTests
    {
        private static readonly VoiceLine[] Lines = VoiceLineRules.All.Where(l => l != VoiceLine.None).ToArray();

        [Test]
        public void EveryLineHasASpeakerAndSaneNumbers()
        {
            foreach (var line in Lines)
            {
                Assert.IsTrue(VoiceLineRules.Says(VoiceSpeaker.Diddy, line) || VoiceLineRules.Says(VoiceSpeaker.Guest, line), $"{line} has nobody to say it");
                foreach (VoiceSpeaker speaker in Enum.GetValues(typeof(VoiceSpeaker)))
                {
                    var spec = VoiceLineRules.Spec(speaker, line);
                    if (!spec.Valid) continue;
                    Assert.That(spec.Chance, Is.InRange(.05f, 1f), $"{speaker} {line} odds");
                    Assert.That(spec.Cooldown, Is.GreaterThanOrEqualTo(0f), $"{speaker} {line} cooldown");
                    Assert.That(spec.Range, Is.InRange(8f, 60f), $"{speaker} {line} range");
                    Assert.That(spec.Gain, Is.InRange(.3f, 1f), $"{speaker} {line} gain");
                    Assert.IsFalse(string.IsNullOrWhiteSpace(spec.When), $"{speaker} {line} needs a description for the recording script");
                    if (spec.Fallback != VoiceLine.None)
                    {
                        Assert.AreNotEqual(line, spec.Fallback);
                        Assert.IsTrue(VoiceLineRules.Says(speaker, spec.Fallback), $"{speaker} {line} falls back to a line they never say");
                        Assert.AreEqual(VoiceLine.None, VoiceLineRules.Spec(speaker, spec.Fallback).Fallback, "fallbacks are one step");
                    }
                }
            }
            Assert.IsFalse(VoiceLineRules.Says(VoiceSpeaker.Diddy, VoiceLine.None));
            Assert.IsFalse(VoiceLineRules.Says(VoiceSpeaker.Guest, VoiceLine.None));
        }

        [Test]
        public void TheLinesAskedForBehaveAsAsked()
        {
            // "He has a list of quotes he might say" when he sees you; always something when he kills; half and half when he loses you.
            var spotted = VoiceLineRules.Spec(VoiceSpeaker.Diddy, VoiceLine.Spotted);
            Assert.That(spotted.Chance, Is.LessThan(1f).And.GreaterThan(.5f));
            Assert.AreEqual(1f, VoiceLineRules.Spec(VoiceSpeaker.Diddy, VoiceLine.Kill).Chance);
            Assert.AreEqual(.5f, VoiceLineRules.Spec(VoiceSpeaker.Diddy, VoiceLine.LostThem).Chance);
            // Guests make a sound every time they are hit or trip.
            Assert.AreEqual(1f, VoiceLineRules.Spec(VoiceSpeaker.Guest, VoiceLine.Hurt).Chance);
            Assert.AreEqual(1f, VoiceLineRules.Spec(VoiceSpeaker.Guest, VoiceLine.Trip).Chance);
            Assert.AreEqual(1f, VoiceLineRules.Spec(VoiceSpeaker.Guest, VoiceLine.Death).Chance);
            Assert.IsFalse(VoiceLineRules.Says(VoiceSpeaker.Guest, VoiceLine.Kill));
            Assert.IsFalse(VoiceLineRules.Says(VoiceSpeaker.Diddy, VoiceLine.Hurt));
        }

        [Test]
        public void LineNumbersAreFixedBecauseTheyGoOverTheNetwork()
        {
            Assert.AreEqual(1, (int)VoiceLine.Spotted);
            Assert.AreEqual(2, (int)VoiceLine.LostThem);
            Assert.AreEqual(3, (int)VoiceLine.Kill);
            Assert.AreEqual(13, (int)VoiceLine.Vault);
            Assert.AreEqual(20, (int)VoiceLine.Hurt);
            Assert.AreEqual(23, (int)VoiceLine.Trip);
            Assert.AreEqual(31, (int)VoiceLine.Escaped);
            Assert.AreEqual(typeof(byte), Enum.GetUnderlyingType(typeof(VoiceLine)));
            Assert.AreEqual(Lines.Length, Lines.Select(l => (int)l).Distinct().Count());
        }

        [Test]
        public void ALineWaitsOutItsCooldown()
        {
            var memory = new VoiceMemory();
            Assert.IsTrue(memory.Allowed(VoiceSpeaker.Diddy, VoiceLine.Spotted, 0));
            memory.Said(VoiceSpeaker.Diddy, VoiceLine.Spotted, 0, 0, 1.5f);
            Assert.IsFalse(memory.Allowed(VoiceSpeaker.Diddy, VoiceLine.Spotted, 5), "spotting a second guest straight after says nothing");
            Assert.IsTrue(memory.Allowed(VoiceSpeaker.Diddy, VoiceLine.Spotted, 10.01));
            Assert.AreEqual(0, memory.LastTake(VoiceLine.Spotted));
            memory.Clear();
            Assert.IsTrue(memory.Allowed(VoiceSpeaker.Diddy, VoiceLine.Spotted, 1));
            Assert.AreEqual(-1, memory.LastTake(VoiceLine.Spotted));
        }

        [Test]
        public void AnImportantLineCutsInAndALesserOneWaits()
        {
            var memory = new VoiceMemory();
            memory.Said(VoiceSpeaker.Diddy, VoiceLine.Swing, 0, 0, 1f);
            Assert.IsTrue(memory.Allowed(VoiceSpeaker.Diddy, VoiceLine.Kill, .2), "a kill line cuts off the swing grunt");
            Assert.IsFalse(memory.Allowed(VoiceSpeaker.Diddy, VoiceLine.Prowl, .2), "muttering never talks over anything");
            Assert.IsFalse(memory.Allowed(VoiceSpeaker.Diddy, VoiceLine.LostThem, .5), "a line that doesn't interrupt waits");
            Assert.IsFalse(memory.Allowed(VoiceSpeaker.Diddy, VoiceLine.LostThem, 1.5), "and takes a breath after");
            Assert.IsTrue(memory.Allowed(VoiceSpeaker.Diddy, VoiceLine.LostThem, 1f + VoiceLineRules.DiddyGap + .01));

            memory.Said(VoiceSpeaker.Guest, VoiceLine.Hurt, 0, 10, 1f);
            Assert.IsFalse(memory.Allowed(VoiceSpeaker.Guest, VoiceLine.Thrown, 10.1), "the throw after an axe hit doesn't cut off the pain");
            Assert.IsTrue(memory.Allowed(VoiceSpeaker.Guest, VoiceLine.Death, 10.1), "a death scream cuts in");
            memory.Said(VoiceSpeaker.Guest, VoiceLine.Death, 0, 10.1, 2f);
            Assert.IsFalse(memory.Allowed(VoiceSpeaker.Guest, VoiceLine.Downed, 10.5), "nothing cuts off a death scream");
            Assert.IsTrue(memory.Allowed(VoiceSpeaker.Guest, VoiceLine.Trip, 12.11), "an interrupting line doesn't wait the gap");
        }

        [Test]
        public void TheOddsComeFromTheRoll()
        {
            var memory = new VoiceMemory();
            Assert.IsTrue(memory.ShouldSay(VoiceSpeaker.Diddy, VoiceLine.LostThem, 0, .49f));
            Assert.IsFalse(memory.ShouldSay(VoiceSpeaker.Diddy, VoiceLine.LostThem, 0, .5f), "half the time he's quiet");
            Assert.IsTrue(memory.ShouldSay(VoiceSpeaker.Diddy, VoiceLine.Kill, 0, .999f));
            Assert.IsFalse(memory.ShouldSay(VoiceSpeaker.Guest, VoiceLine.Kill, 0, 0f), "a guest never says a Diddy line");
        }

        [Test]
        public void TakesNeverRepeatBackToBackAndStayInRange()
        {
            Assert.AreEqual(-1, VoiceLineRules.PickTake(0, -1, 7));
            Assert.AreEqual(0, VoiceLineRules.PickTake(1, 0, 7));
            Assert.AreEqual(0, VoiceLineRules.PickTake(3, -1, int.MinValue));
            var random = new Random(4);
            for (int count = 2; count <= 9; count++)
            {
                int last = -1;
                var seen = new bool[count];
                for (int i = 0; i < 400; i++)
                {
                    int take = VoiceLineRules.PickTake(count, last, random.Next(int.MinValue, int.MaxValue));
                    Assert.That(take, Is.InRange(0, count - 1));
                    Assert.AreNotEqual(last, take, $"{count} takes repeated");
                    seen[take] = true; last = take;
                }
                Assert.IsTrue(seen.All(s => s), $"every one of {count} takes comes up");
            }
            Assert.AreEqual(1, VoiceLineRules.LocalTake(4, 3), "a peer with fewer files still plays one of its own");
            Assert.AreEqual(-1, VoiceLineRules.LocalTake(2, 0));
        }

        [Test]
        public void TakesAreLookedForInTheCharactersFolderThenTheSharedVoiceThenTheFallback()
        {
            CollectionAssert.AreEqual(new[] { "Audio/Voice/Guests/Nia/Hurt", "Audio/Voice/Guests/Default/Hurt" },
                VoiceLineRules.SearchOrder(VoiceSpeaker.Guest, "Nia", VoiceLine.Hurt));
            CollectionAssert.AreEqual(new[] { "Audio/Voice/Guests/Default/Trip" }, VoiceLineRules.SearchOrder(VoiceSpeaker.Guest, null, VoiceLine.Trip));
            CollectionAssert.AreEqual(new[] { "Audio/Voice/Diddy/DownGuest", "Audio/Voice/Diddy/Kill" },
                VoiceLineRules.SearchOrder(VoiceSpeaker.Diddy, null, VoiceLine.DownGuest));
            CollectionAssert.AreEqual(new[] { "Audio/Voice/Diddy/Spotted" }, VoiceLineRules.SearchOrder(VoiceSpeaker.Diddy, "Nia", VoiceLine.Spotted));
        }

        [Test]
        public void OnlyARealChaseThatTheyEscapedCountsAsLost()
        {
            Assert.IsFalse(VoiceLineRules.ChaseLost(1.5, true), "a glance is not a pursuit");
            Assert.IsTrue(VoiceLineRules.ChaseLost(VoiceLineRules.MinChaseSeconds, true));
            Assert.IsFalse(VoiceLineRules.ChaseLost(20, false), "down, carried or out of the game is not getting away");
            Assert.AreEqual(24f, VoiceLineRules.Between(24f, 42f, -1f));
            Assert.AreEqual(42f, VoiceLineRules.Between(24f, 42f, 2f));
        }

        // ------------------------------------------------------------------ the folders the recordings go in
        private static string VoiceRoot([CallerFilePath] string here = "") =>
            Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here), "..", "..", "..", "Assets", "_Project", "Resources", "Audio", "Voice"));

        private static readonly string[] AudioExtensions = { ".wav", ".mp3", ".ogg", ".aif", ".aiff", ".flac" };

        [Test]
        public void EveryVoiceFolderIsALineThatSpeakerSays()
        {
            string root = VoiceRoot();
            Assert.IsTrue(Directory.Exists(root), "Resources/Audio/Voice is missing");
            CollectionAssert.IsSubsetOf(Directory.GetDirectories(root).Select(Path.GetFileName), new[] { VoiceLineRules.DiddyFolder, VoiceLineRules.GuestsFolder });
            CheckLineFolders(Path.Combine(root, VoiceLineRules.DiddyFolder), VoiceSpeaker.Diddy);
            string guests = Path.Combine(root, VoiceLineRules.GuestsFolder);
            Assert.IsTrue(Directory.Exists(Path.Combine(guests, VoiceLineRules.DefaultGuest)), "the shared guest voice folder is missing");
            foreach (string character in Directory.GetDirectories(guests))
            {
                string key = Path.GetFileName(character);
                Assert.IsTrue(key == VoiceLineRules.DefaultGuest || SurvivorCharacters.IndexOf(key) >= 0,
                    $"Guests/{key} is not a character (use one of: {VoiceLineRules.DefaultGuest}, {string.Join(", ", SurvivorCharacters.Keys)})");
                CheckLineFolders(character, VoiceSpeaker.Guest);
            }
        }

        private static void CheckLineFolders(string folder, VoiceSpeaker speaker)
        {
            if (!Directory.Exists(folder)) return;
            foreach (string file in Directory.GetFiles(folder).Where(f => !f.EndsWith(".meta") && !Path.GetFileName(f).StartsWith(".")))
                Assert.Fail($"{Path.GetFileName(file)} is loose in {folder}: put each take inside its line's folder");
            foreach (string lineFolder in Directory.GetDirectories(folder))
            {
                string name = Path.GetFileName(lineFolder);
                Assert.IsTrue(Enum.TryParse(name, false, out VoiceLine line) && VoiceLineRules.Says(speaker, line),
                    $"{folder}/{name} is not a {speaker} line (one of: {string.Join(", ", Lines.Where(l => VoiceLineRules.Says(speaker, l)))})");
                foreach (string take in Directory.GetFiles(lineFolder, "*", SearchOption.AllDirectories))
                {
                    string file = Path.GetFileName(take);
                    if (file.EndsWith(".meta") || file.StartsWith(".")) continue;
                    Assert.IsTrue(AudioExtensions.Contains(Path.GetExtension(file).ToLowerInvariant()), $"{name}/{file} is not an audio file");
                }
            }
        }
    }
}
