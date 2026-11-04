using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Player;

namespace ProjectHollywood.Headless.Tests
{
    /// <summary>Controllers on Android: a B that Android echoes as Back, and triggers Unity's layouts don't read.</summary>
    public sealed class ControllerRulesTests
    {
        // The Input System's Android constants (AndroidGameControllerState.MaxButtons, AndroidAxis, AndroidKeyCode).
        private const int MaxButtons = 220, Ltrigger = 17, Rtrigger = 18, Gas = 22, Brake = 23, ButtonL2 = 104, ButtonR2 = 105;

        // ------------------------------------------------------------------ plugging a controller in

        [Test]
        public void AControllerTakesOverATouchScreenAsSoonAsItConnects()
        {
            Assert.IsTrue(ControllerRules.TakeOverOnConnect(touchScreen: true, hadPad: false, hasPad: true));
            Assert.IsFalse(ControllerRules.TakeOverOnConnect(touchScreen: false, hadPad: false, hasPad: true), "desktop waits for a press");
            Assert.IsFalse(ControllerRules.TakeOverOnConnect(true, hadPad: true, hasPad: false), "unplugging is not a takeover");
            Assert.IsFalse(ControllerRules.TakeOverOnConnect(true, hadPad: true, hasPad: true), "swapping pads leaves the choice alone");
        }

        // ------------------------------------------------------------------ PlayStation button names

        [TestCase("DualShock4GamepadAndroid", "", "", "")]
        [TestCase("DualSenseGamepadHID", "", "", "")]
        // A DualSense Unity's Android check missed: a generic layout, but Sony's name or vendor id.
        [TestCase("AndroidGamepadWithDpadAxes", "DualSense Wireless Controller", "", "")]
        [TestCase("AndroidGamepadWithDpadAxes", "Wireless Controller", "Sony Interactive Entertainment", "")]
        [TestCase("AndroidGamepadWithDpadButtons", "Wireless Controller", "", "{\"deviceDescriptor\":\"x\",\"productId\":3302,\"vendorId\":1356,\"isVirtual\":false}")]
        [TestCase("AndroidGamepad", "", "", "{\"vendorId\" : 1356}")]
        public void SonyPadsGetPlayStationNames(string layout, string product, string maker, string caps)
        {
            Assert.IsTrue(ControllerRules.IsPlayStation(layout, product, maker, caps));
        }

        [TestCase("XboxOneGamepadAndroid", "Xbox Wireless Controller", "Microsoft", "{\"vendorId\":1118}")]
        [TestCase("AndroidGamepadWithDpadAxes", "Wireless Controller", "", "{\"vendorId\":11720}")]   // 8BitDo's generic name
        [TestCase("AndroidGamepad", "", "", "{\"vendorId\":13560}")]
        [TestCase("XInputControllerWindows", null, null, null)]
        public void OtherPadsKeepXboxNames(string layout, string product, string maker, string caps)
        {
            Assert.IsFalse(ControllerRules.IsPlayStation(layout, product, maker, caps));
        }

        // ------------------------------------------------------------------ B echoed as Back

        [Test]
        public void DesktopKeepsEveryEscape()
        {
            Assert.IsTrue(ControllerRules.IsSystemBack(true, phone: false, eastPressedThisFrame: true, 0f));
            Assert.IsTrue(ControllerRules.IsSystemBack(true, phone: false, eastPressedThisFrame: false, .01f));
            Assert.IsFalse(ControllerRules.IsSystemBack(false, phone: false, false, 99f));
        }

        [TestCase(true, 0f, false)]       // B and the echo in the same frame
        [TestCase(false, .016f, false)]   // the echo a frame later
        [TestCase(false, .29f, false)]
        [TestCase(false, .31f, true)]     // long enough after B: the player pressed Back
        [TestCase(false, float.PositiveInfinity, true)]
        public void APhoneTreatsAnEscapeRightAfterBAsTheControllers(bool eastNow, float sinceEast, bool systemBack) =>
            Assert.AreEqual(systemBack, ControllerRules.IsSystemBack(true, phone: true, eastNow, sinceEast));

        // ------------------------------------------------------------------ stick drift

        [Test]
        public void ADriftingStickDoesNotTakeThePhoneBack()
        {
            var drift = new UnityEngine.Vector2(.3f, -.1f);
            Assert.IsFalse(ControllerRules.StickMovedFrom(drift, drift), "resting where it rested");
            Assert.IsFalse(ControllerRules.StickMovedFrom(drift + new UnityEngine.Vector2(.05f, .05f), drift), "a little more drift");
            Assert.IsTrue(ControllerRules.StickMovedFrom(new UnityEngine.Vector2(.9f, 0f), drift), "pushed");
            Assert.IsTrue(ControllerRules.StickMovedFrom(UnityEngine.Vector2.zero, new UnityEngine.Vector2(.8f, 0f)), "let go after holding it");
        }

        // ------------------------------------------------------------------ trigger fallbacks

        [TestCase(0f)] [TestCase(45f)] [TestCase(90f)] [TestCase(135f)]
        [TestCase(180f)] [TestCase(225f)] [TestCase(270f)] [TestCase(315f)]
        public void ANormalStickPushReachesFullMovementInEveryDirection(float degrees)
        {
            float radians = degrees * UnityEngine.Mathf.Deg2Rad;
            var direction = new UnityEngine.Vector2(UnityEngine.Mathf.Sin(radians), UnityEngine.Mathf.Cos(radians));
            var move = ControllerRules.MoveStick(direction * .75f, .15f);
            Assert.That(move.magnitude, Is.EqualTo(1f).Within(.0001f));
            Assert.Less(UnityEngine.Vector2.Distance(direction, move), .0001f);
        }

        [Test]
        public void ComfortableMovementSurvivesSmallPressureChangesAndStopsOnRelease()
        {
            for (int i = 0; i < 3600; i++)
            {
                float pressure = .75f + .025f * UnityEngine.Mathf.Sin(i * .3f);
                var move = ControllerRules.MoveStick(new UnityEngine.Vector2(0f, pressure), .15f);
                Assert.Greater(move.y, .95f, "a relaxed held stick keeps you moving at running speed");
                Assert.LessOrEqual(move.magnitude, 1.0001f);
            }
            Assert.AreEqual(UnityEngine.Vector2.zero, ControllerRules.MoveStick(UnityEngine.Vector2.zero, .15f));
            Assert.AreEqual(UnityEngine.Vector2.zero, ControllerRules.MoveStick(new UnityEngine.Vector2(.05f, .05f), .15f));
        }

        [Test]
        public void AnalogWalkingAndLookPrecisionRemainAvailable()
        {
            var walk = ControllerRules.MoveStick(new UnityEngine.Vector2(0f, .3f), .15f);
            Assert.Greater(walk.y, 0f); Assert.Less(walk.y, .5f);
            Assert.That(ControllerRules.Stick(new UnityEngine.Vector2(0f, .575f), .15f).y, Is.EqualTo(.5f).Within(.0001f));
            Assert.Less(ControllerRules.Stick(new UnityEngine.Vector2(0f, .575f), .15f, precision: true).y, .5f);
            Assert.AreEqual(UnityEngine.Vector2.zero, ControllerRules.MoveStick(new UnityEngine.Vector2(float.NaN, 1f), .15f));
        }

        [Test]
        public void ControllerSprintDefaultsToTapAndSavesIndependentlyOfKeyboard()
        {
            string key = GameplayAssistPreferences.ControllerSprintKey;
            int? saved = UnityEngine.PlayerPrefs.HasKey(key) ? UnityEngine.PlayerPrefs.GetInt(key) : (int?)null;
            bool keyboard = GameplayAssistPreferences.ToggleSprint;
            try
            {
                UnityEngine.PlayerPrefs.DeleteKey(key); GameplayAssistPreferences.Reload();
                Assert.IsTrue(GameplayAssistPreferences.ToggleControllerSprint);
                GameplayAssistPreferences.ToggleControllerSprint = false; GameplayAssistPreferences.Reload();
                Assert.IsFalse(GameplayAssistPreferences.ToggleControllerSprint);
                Assert.AreEqual(keyboard, GameplayAssistPreferences.ToggleSprint);
            }
            finally
            {
                if (saved.HasValue) UnityEngine.PlayerPrefs.SetInt(key, saved.Value); else UnityEngine.PlayerPrefs.DeleteKey(key);
                GameplayAssistPreferences.Reload();
            }
        }

        [Test]
        public void AxisOffsetsMatchUnitysOwnTriggers()
        {
            // Unity's leftTrigger / rightTrigger sit at Brake / Gas * 4 + kAxisOffset (4 * ceil(220 / 32) = 28).
            Assert.AreEqual(28 + 4 * Brake, ControllerRules.AndroidAxisOffset(MaxButtons, Brake));
            Assert.AreEqual(28 + 4 * Gas, ControllerRules.AndroidAxisOffset(MaxButtons, Gas));
            Assert.AreEqual(96, ControllerRules.AndroidAxisOffset(MaxButtons, Ltrigger));
            Assert.AreEqual(100, ControllerRules.AndroidAxisOffset(MaxButtons, Rtrigger));
        }

        [Test]
        public void TheOverrideAddsBothOtherTriggerReadingsToEveryAndroidGamepad()
        {
            using var doc = JsonDocument.Parse(ControllerRules.AndroidTriggerOverride(MaxButtons, Ltrigger, Rtrigger, ButtonL2, ButtonR2));
            var root = doc.RootElement;
            Assert.IsNotEmpty(root.GetProperty("name").GetString());
            CollectionAssert.AreEquivalent(ControllerRules.AndroidGamepadLayouts,
                root.GetProperty("extendMultiple").EnumerateArray().Select(e => e.GetString()).ToArray());
            var controls = root.GetProperty("controls").EnumerateArray().ToDictionary(c => c.GetProperty("name").GetString());
            Assert.AreEqual(4, controls.Count);
            foreach (var control in controls.Values) Assert.AreEqual("Button", control.GetProperty("layout").GetString());

            var left = controls[ControllerRules.LeftTriggerAxis];
            Assert.AreEqual("FLT", left.GetProperty("format").GetString());
            Assert.AreEqual(96, left.GetProperty("offset").GetInt32());
            StringAssert.Contains("clampMin=0", left.GetProperty("parameters").GetString());
            Assert.AreEqual(100, controls[ControllerRules.RightTriggerAxis].GetProperty("offset").GetInt32());

            var l2 = controls[ControllerRules.LeftTriggerButton];
            Assert.AreEqual("BIT", l2.GetProperty("format").GetString());
            Assert.AreEqual(0, l2.GetProperty("offset").GetInt32());
            Assert.AreEqual(ButtonL2, l2.GetProperty("bit").GetInt32());
            Assert.AreEqual(ButtonR2, controls[ControllerRules.RightTriggerButton].GetProperty("bit").GetInt32());
        }

        [Test]
        public void OnlyGameControlsReadsTheTriggersDirectly()
        {
            // Everything else goes through GameControls.TriggerPressed / TriggerHeld, so the fallbacks reach every action.
            var direct = new Regex(@"\.(left|right)Trigger\b");
            foreach (var file in Directory.EnumerateFiles(ScriptsRoot(), "*.cs", SearchOption.AllDirectories))
            {
                string relative = Path.GetRelativePath(ScriptsRoot(), file).Replace('\\', '/');
                if (relative.StartsWith("Editor/") || relative.Contains("ReviewProbe") || relative == "Player/GameControls.cs") continue;
                Assert.IsFalse(direct.IsMatch(File.ReadAllText(file)), $"{relative} reads a trigger directly");
            }
        }

        private static string ScriptsRoot([CallerFilePath] string here = "") =>
            Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here), "..", "..", "..", "Assets", "_Project", "Scripts"));
    }
}
