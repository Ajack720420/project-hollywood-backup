using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using UnityEngine;

namespace ProjectHollywood.Headless.Tests
{
    /// <summary>
    /// Guards the harness itself: the stand-ins must behave like the engine, and the mirrored project types in
    /// Shims/ProjectStubs.cs must still match the game files they copy. If one of these fails, fix the shim or
    /// the mirror, not the game.
    /// </summary>
    public sealed class HarnessIntegrityTests
    {
        private static string ScriptsRoot([CallerFilePath] string here = "") =>
            Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here), "..", "..", "..", "Assets", "_Project", "Scripts"));

        private static string Squash(string code) => Regex.Replace(code, @"\s+", " ").Trim();

        private static string Source(string relative)
        {
            string path = Path.Combine(ScriptsRoot(), relative);
            Assert.IsTrue(File.Exists(path), $"{relative} moved; update Shims/ProjectStubs.cs and this test.");
            return File.ReadAllText(path);
        }

        // ------------------------------------------------------------------ mirrors of engine-bound declarations

        [Test]
        public void PickupItemTypeMirrorMatchesWorldItemPickup()
        {
            var match = Regex.Match(Source("Gameplay/WorldItemPickup.cs"), @"enum PickupItemType\s*:\s*byte\s*\{(?<body>[^}]*)\}");
            Assert.IsTrue(match.Success, "could not find enum PickupItemType");
            var members = Regex.Matches(Regex.Replace(match.Groups["body"].Value, @"//[^\n]*", ""), @"(\w+)\s*=\s*(\d+)")
                .Cast<Match>().ToDictionary(m => m.Groups[1].Value, m => int.Parse(m.Groups[2].Value));
            var mirrored = Enum.GetValues(typeof(PickupItemType)).Cast<PickupItemType>().ToDictionary(v => v.ToString(), v => (int)v);
            CollectionAssert.AreEquivalent(members, mirrored);
        }

        [Test]
        public void AutoDoorReachMirrorMatchesElectricScooterRules()
        {
            var match = Regex.Match(Source("Gameplay/ElectricScooterRules.cs"), @"AutoDoorReach\s*=\s*(?<value>[\d.]+)f");
            Assert.IsTrue(match.Success, "could not find ElectricScooterRules.AutoDoorReach");
            Assert.AreEqual(float.Parse(match.Groups["value"].Value, System.Globalization.CultureInfo.InvariantCulture), ElectricScooterRules.AutoDoorReach, 1e-6f);
        }

        [Test]
        public void SoloDifficultyMirrorMatchesSoloMatch()
        {
            var match = Regex.Match(Source("Gameplay/SoloMatch.cs"), @"enum SoloDifficulty\s*\{(?<body>[^}]*)\}");
            Assert.IsTrue(match.Success, "could not find enum SoloDifficulty");
            var members = Regex.Matches(match.Groups["body"].Value, @"(?<name>\w+)\s*=\s*(?<value>\d+)").Cast<Match>()
                .ToDictionary(m => m.Groups["name"].Value, m => int.Parse(m.Groups["value"].Value));
            var mirrored = Enum.GetValues(typeof(SoloDifficulty)).Cast<SoloDifficulty>().ToDictionary(v => v.ToString(), v => (int)v);
            CollectionAssert.AreEquivalent(members, mirrored);
        }

        [Test]
        public void DiddyDareMirrorMatchesDiddyDares()
        {
            // The members count up from None = 0, so their order is their value.
            var match = Regex.Match(Source("Gameplay/DiddyDares.cs"), @"enum DiddyDare\s*:\s*byte\s*\{(?<body>[^}]*)\}");
            Assert.IsTrue(match.Success, "could not find enum DiddyDare");
            var members = Regex.Matches(Regex.Replace(match.Groups["body"].Value, @"//[^\n]*|=\s*0", ""), @"\w+")
                .Cast<Match>().Select(m => m.Value).ToArray();
            CollectionAssert.AreEqual(members, Enum.GetNames(typeof(DiddyDare)));
            Assert.AreEqual(0, (int)DiddyDare.None);
        }

        [Test]
        public void AllowsFreshPlayersMirrorMatchesSessionController()
        {
            string source = Squash(Source("Networking/SessionController.cs"));
            StringAssert.Contains("public static bool AllowsFreshPlayers(MatchPhase phase) => phase == MatchPhase.WaitingForPlayers || phase == MatchPhase.Countdown;", source);
        }

        [Test]
        public void PlatformInviteInboxMirrorMatchesTheInviteDirector()
        {
            string source = Squash(Source("Platform/PlatformInviteDirector.cs"));
            foreach (string line in new[]
            {
                "public const double LifetimeSeconds = 300;",
                "public static void Accept(PlatformInvite invite, double now) { _pending = invite; _hasPending = true; _receivedAt = now; }",
                "if (_hasPending && now - _receivedAt > LifetimeSeconds) Clear(); invite = _pending; return _hasPending;",
                "public static void Clear() { _pending = default; _hasPending = false; }",
            })
                StringAssert.Contains(line, source);
        }

        // ------------------------------------------------------------------ shim fidelity (values from the engine)

        [Test]
        public void QuaternionEulerRotatesLikeUnity()
        {
            AssertVector(new Vector3(1, 0, 0), Quaternion.Euler(0, 90, 0) * Vector3.forward, "yaw right");
            AssertVector(new Vector3(0, -1, 0), Quaternion.Euler(90, 0, 0) * Vector3.forward, "positive pitch looks down");
            AssertVector(new Vector3(0, 1, 0), Quaternion.Euler(0, 0, 90) * Vector3.right, "roll");
            // Unity applies Z, then X, then Y.
            AssertVector(new Vector3(0, -1, 0), Quaternion.Euler(90, 90, 0) * Vector3.forward, "pitch then yaw");
            AssertVector(new Vector3(0, 0, -1), Quaternion.Euler(0, 90, 0) * Vector3.right);
        }

        [Test]
        public void MathfMatchesUnityEdgeBehaviour()
        {
            Assert.AreEqual(359f, Mathf.Repeat(-1, 360), 1e-4);
            Assert.AreEqual(.5f, Mathf.SmoothStep(0, 1, .5f), 1e-6);
            Assert.AreEqual(0f, Mathf.InverseLerp(5, 5, 7));
            Assert.AreEqual(1f, Mathf.Sign(0));
            Assert.AreEqual(10f, Mathf.Lerp(0, 10, 2), "Lerp clamps t");
            Assert.AreEqual(-170f, Mathf.DeltaAngle(10, 200), 1e-4);
            Assert.AreEqual(2, Mathf.RoundToInt(2.5f), "banker's rounding, like Unity");
            Assert.IsTrue(Mathf.Approximately(1f, 1f + 1e-7f));
            Assert.Throws<OverflowException>(() => Mathf.Abs(int.MinValue), "Unity forwards to Math.Abs");
        }

        [Test]
        public void VectorsMatchUnityEdgeBehaviour()
        {
            Assert.AreEqual(Vector3.zero, new Vector3(1e-6f, 0, 0).normalized, "tiny vectors normalize to zero");
            Assert.AreEqual(0f, Vector3.Angle(Vector3.zero, Vector3.up));
            Assert.AreEqual(90f, Vector3.SignedAngle(Vector3.forward, Vector3.right, Vector3.up), 1e-4);
            Assert.AreEqual(-90f, Vector3.SignedAngle(Vector3.forward, Vector3.left, Vector3.up), 1e-4);
            Assert.IsTrue(new Vector3(1, 2, 3) == new Vector3(1, 2, 3.000001f), "== is approximate");
            Assert.IsFalse(new Vector3(1, 2, 3).Equals(new Vector3(1, 2, 3.000001f)), "Equals is exact");
            Assert.AreEqual(5f, Vector3.ClampMagnitude(new Vector3(30, 40, 0), 5).magnitude, 1e-4);
            Assert.AreEqual("(1.00, 2.50, -3.00)", new Vector3(1, 2.5f, -3).ToString());
        }

        [Test]
        public void EngineOnlyApisFailLoudly()
        {
            Assert.Throws<NotSupportedException>(() => GameplayPhysics.HasLineOfSight(Vector3.zero, Vector3.one, null, null),
                "physics belongs in Unity's Test Runner");
            Assert.IsTrue(GameplayPhysics.HasLineOfSight(Vector3.zero, Vector3.zero, null, null), "zero-length sight needs no raycast");
        }

        private static void AssertVector(Vector3 expected, Vector3 actual, string message = "")
        {
            Assert.AreEqual(expected.x, actual.x, 1e-5, message + " x");
            Assert.AreEqual(expected.y, actual.y, 1e-5, message + " y");
            Assert.AreEqual(expected.z, actual.z, 1e-5, message + " z");
        }
    }
}
