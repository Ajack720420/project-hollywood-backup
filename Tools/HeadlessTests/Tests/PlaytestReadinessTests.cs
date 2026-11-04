using System;
using System.Threading.Tasks;
using NUnit.Framework;
using ProjectHollywood.Config;
using ProjectHollywood.UI;

namespace ProjectHollywood.Headless.Tests
{
    // Before friends' playtests: first-run graphics from the graphics card, and the bug report's log ring and lines.
    public class PlaytestReadinessTests
    {
        [TestCase("NVIDIA GeForce RTX 3060", true)]
        [TestCase("NVIDIA GeForce GTX 1650", true)]
        [TestCase("NVIDIA GeForce RTX 4070 Laptop GPU", true)]
        [TestCase("AMD Radeon RX 6700 XT", true)]
        [TestCase("AMD Radeon RX 7900 XTX", true)]
        [TestCase("Intel(R) Arc(TM) A770 Graphics", true)]
        [TestCase("AMD Radeon(TM) Graphics", false)]
        [TestCase("AMD Radeon 780M Graphics", false)]
        [TestCase("AMD Radeon(TM) RX Vega 11 Graphics", false)]
        [TestCase("Intel(R) UHD Graphics 620", false)]
        [TestCase("Intel(R) Iris(R) Xe Graphics", false)]
        [TestCase("Intel(R) Arc(TM) Graphics", false)]
        [TestCase("", false)]
        public void OnlyACardOfItsOwnCountsAsDiscrete(string gpu, bool discrete) =>
            Assert.AreEqual(discrete, HardwareDefaultsRules.Discrete(gpu), gpu);

        [Test]
        public void AStrongCardStartsOnHighAtTheScreensOwnSizeAndTheDevLaptopKeepsTheOldDefault()
        {
            var strong = HardwareDefaultsRules.Classify("NVIDIA GeForce RTX 3070", 8031, 32000);
            Assert.AreEqual(HardwareDefaultsRules.GpuClass.Strong, strong);
            Assert.AreEqual(2, HardwareDefaultsRules.Preset(strong), "High");
            Assert.AreEqual((2560, 1440), HardwareDefaultsRules.Display(strong, 2560, 1440));
            Assert.AreEqual((1920, 1080), HardwareDefaultsRules.Display(strong, 1920, 1080));
            Assert.AreEqual((2560, 1440), HardwareDefaultsRules.Display(strong, 3840, 2160), "4K: its shape at 1440");
            Assert.AreEqual((3440, 1440), HardwareDefaultsRules.Display(strong, 3440, 1440), "ultrawide at its own size");

            var entry = HardwareDefaultsRules.Classify("NVIDIA GeForce GTX 1650", 4096, 16000);
            Assert.AreEqual(HardwareDefaultsRules.GpuClass.Entry, entry);
            Assert.AreEqual(PlayerSettingsData.MediumPreset, HardwareDefaultsRules.Preset(entry));
            Assert.AreEqual((1920, 1080), HardwareDefaultsRules.Display(entry, 1920, 1080));
            Assert.AreEqual((1920, 1080), HardwareDefaultsRules.Display(entry, 2560, 1440));
            Assert.AreEqual(HardwareDefaultsRules.GpuClass.Entry, HardwareDefaultsRules.Classify("NVIDIA GeForce RTX 3070", 8031, 8000),
                "8 GB of RAM holds a strong card back to Medium");

            // The ROG Ally / this laptop: an APU's Radeon. Unchanged: Medium at 1600x900 (720p on a small screen).
            var apu = HardwareDefaultsRules.Classify("AMD Radeon(TM) Graphics", 4096, 14000);
            Assert.AreEqual(HardwareDefaultsRules.GpuClass.Integrated, apu);
            Assert.AreEqual(PlayerSettingsData.MediumPreset, HardwareDefaultsRules.Preset(apu));
            Assert.AreEqual((1600, 900), HardwareDefaultsRules.Display(apu, 1920, 1080));
            Assert.AreEqual((1280, 720), HardwareDefaultsRules.Display(apu, 1366, 768));
            Assert.AreEqual(HardwareDefaultsRules.GpuClass.Integrated, HardwareDefaultsRules.Classify("NVIDIA GeForce GT 1030", 2048, 16000),
                "a small card keeps the old default");
            Assert.AreEqual((1280, 720), HardwareDefaultsRules.Display(strong, 0, 0), "no screen size: the old small-screen default");
        }

        [Test]
        public void TheLogRingKeepsTheNewestLinesInOrderAndCountsEverything()
        {
            var ring = new LogRing(3);
            ring.Add("a"); ring.Add("b", error: true); ring.Add("c", warning: true); ring.Add("d"); ring.Add("e", error: true);
            CollectionAssert.AreEqual(new[] { "c", "d", "e" }, ring.Snapshot());
            Assert.AreEqual(2, ring.Errors);
            Assert.AreEqual(1, ring.Warnings);
            Assert.AreEqual(5, ring.Added, "every line counts, kept or not");
            ring.Clear();
            Assert.IsEmpty(ring.Snapshot());
            Assert.AreEqual(0, ring.Errors);

            // Unity's threaded log callback writes from any thread.
            var busy = new LogRing(500);
            Parallel.For(0, 4000, i => busy.Add("line " + i, error: i % 4 == 0));
            Assert.AreEqual(500, busy.Snapshot().Count);
            Assert.AreEqual(1000, busy.Errors);
        }

        [Test]
        public void ASessionMarkerNamesItsGameAndReadsBack()
        {
            var at = new DateTime(2026, 11, 4, 21, 30, 0);
            string file = PlaytestReportRules.MarkerFile(4242, at);
            Assert.AreEqual("PlaytestSession_4242_20261104-213000.txt", file);
            StringAssert.StartsWith(PlaytestReportRules.MarkerPattern.Replace("*.txt", ""), file);
            string text = PlaytestReportRules.MarkerText(4242, "v0.2.0 · 18d4bef2", at, "FreakwoodHills", 754f);
            var marker = PlaytestReportRules.ParseMarker(text);
            Assert.AreEqual(4242, marker.pid);
            Assert.AreEqual("v0.2.0 · 18d4bef2", marker.build);
            Assert.AreEqual("FreakwoodHills", marker.scene);
            StringAssert.Contains("minutes running=12.6", text);
            Assert.AreEqual(0, PlaytestReportRules.ParseMarker("garbage\r\n=x\r\npid=nope").pid, "a broken marker reads as no game");
            Assert.AreEqual(0, PlaytestReportRules.ParseMarker(null).pid);
        }

        [Test]
        public void AReportLineIsOneLineUnlessItIsAnErrorWithAStack()
        {
            var at = new DateTime(2026, 11, 4, 13, 5, 9, 400);
            Assert.AreEqual("13:05:09.4 log  hello ⏎ world", PlaytestReportRules.Line(at, "log", "hello\r\nworld", "frame", false));
            string error = PlaytestReportRules.Line(at, "ERROR", "boom", string.Join("\n", "a()", "", "b()", "c()", "d()", "e()", "f()", "g()", "h()", "i()", "j()"), true);
            StringAssert.StartsWith("13:05:09.4 ERROR  boom\n      a()\n      b()", error);
            StringAssert.EndsWith("\n      …", error, "only the first stack lines");
            Assert.LessOrEqual(PlaytestReportRules.Line(at, "log", new string('x', 5000), null, false).Length, PlaytestReportRules.MessageChars + 20);
            Assert.AreEqual("2026-11-04_13-05-09", PlaytestReportRules.FolderName(at));
            var (fps, worst) = PlaytestReportRules.FrameStats(new[] { .016f, .016f, .05f, .018f });
            Assert.AreEqual(4f / .1f, fps, .01f);
            Assert.AreEqual(50f, worst, .01f);
            Assert.AreEqual((0f, 0f), PlaytestReportRules.FrameStats(new float[0]));
        }
    }
}
