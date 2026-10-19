using System.Collections.Generic;
using NUnit.Framework;
using ProjectHollywood.Networking;

namespace ProjectHollywood.Editor.Tests
{
    /// <summary>
    /// Edit-mode coverage for the release-build multiplayer stamp rules: the content id must be
    /// deterministic across machines (input order, path separators, CRLF checkouts), must change
    /// when shipped content changes, and the generated file must round-trip its baked id so the
    /// post-build restore can detect and undo a stale bake.
    /// </summary>
    public sealed class NetBuildStampEditModeTests
    {
        private static List<NetBuildStampRules.StampInput> SampleInputs()
        {
            return new List<NetBuildStampRules.StampInput>
            {
                new NetBuildStampRules.StampInput("Assets/A/Alpha.cs", "class Alpha { }\n"),
                new NetBuildStampRules.StampInput("Assets/B/Beta.cs", "class Beta { }\n"),
                new NetBuildStampRules.StampInput("virtual:unityVersion", "6000.4.7f1"),
            };
        }

        [Test]
        public void ContentId_IsDeterministicAndPrefixed()
        {
            string a = NetBuildStampRules.ComputeContentId(SampleInputs());
            string b = NetBuildStampRules.ComputeContentId(SampleInputs());

            Assert.AreEqual(a, b);
            StringAssert.StartsWith(NetBuildStampRules.ContentIdPrefix, a);
            Assert.AreEqual(
                NetBuildStampRules.ContentIdPrefix.Length + NetBuildStampRules.ContentIdHexLength,
                a.Length);
        }

        [Test]
        public void ContentId_IgnoresInputOrderAndSeparatorStyle()
        {
            var reordered = SampleInputs();
            reordered.Reverse();
            // Windows-style separators must hash identically to the forward-slash form.
            reordered[reordered.Count - 1] = new NetBuildStampRules.StampInput(
                "Assets\\A\\Alpha.cs", "class Alpha { }\n");

            Assert.AreEqual(
                NetBuildStampRules.ComputeContentId(SampleInputs()),
                NetBuildStampRules.ComputeContentId(reordered));
        }

        [Test]
        public void ContentId_NormalizesCrlfCheckouts()
        {
            var crlf = new List<NetBuildStampRules.StampInput>
            {
                new NetBuildStampRules.StampInput("Assets/A/Alpha.cs", "class Alpha\r\n{\r\n}\r\n"),
            };
            var lf = new List<NetBuildStampRules.StampInput>
            {
                new NetBuildStampRules.StampInput("Assets/A/Alpha.cs", "class Alpha\n{\n}\n"),
            };

            Assert.AreEqual(
                NetBuildStampRules.ComputeContentId(lf),
                NetBuildStampRules.ComputeContentId(crlf));
        }

        [Test]
        public void ContentId_ChangesWhenContentOrPathChanges()
        {
            string baseline = NetBuildStampRules.ComputeContentId(SampleInputs());

            var editedText = SampleInputs();
            editedText[0] = new NetBuildStampRules.StampInput("Assets/A/Alpha.cs", "class Alpha { int x; }\n");
            Assert.AreNotEqual(baseline, NetBuildStampRules.ComputeContentId(editedText));

            var renamed = SampleInputs();
            renamed[0] = new NetBuildStampRules.StampInput("Assets/A/Renamed.cs", "class Alpha { }\n");
            Assert.AreNotEqual(baseline, NetBuildStampRules.ComputeContentId(renamed));
        }

        [Test]
        public void GeneratedFile_BakedIdRoundTrips()
        {
            string text = NetBuildStampRules.ComposeGeneratedFile("content:0123456789abcdef");

            Assert.IsTrue(NetBuildStampRules.TryExtractBakedId(text, out string extracted));
            Assert.AreEqual("content:0123456789abcdef", extracted);
        }

        [Test]
        public void GeneratedFile_PlaceholderExtractsNothing()
        {
            string placeholder = NetBuildStampRules.ComposeGeneratedFile(null);

            StringAssert.Contains("MultiplayerBuildId = null", placeholder);
            Assert.IsFalse(NetBuildStampRules.TryExtractBakedId(placeholder, out _));
        }

        [Test]
        public void GeneratedFile_EscapesQuotesInBakedId()
        {
            string tricky = "content:with\"quote";
            string text = NetBuildStampRules.ComposeGeneratedFile(tricky);

            Assert.IsTrue(NetBuildStampRules.TryExtractBakedId(text, out string extracted));
            Assert.AreEqual(tricky, extracted);
        }

        [Test]
        public void ShippedSourceFilter_ExcludesNonShippedCode()
        {
            Assert.IsTrue(NetBuildStampRules.IsShippedSourcePath("Assets/_Project/Scripts/Networking/SessionController.cs"));
            Assert.IsTrue(NetBuildStampRules.IsShippedSourcePath("Assets\\Mirror\\Core\\NetworkServer.cs"));

            Assert.IsFalse(NetBuildStampRules.IsShippedSourcePath("Assets/_Project/Scripts/Editor/MultiplayerBuildStamper.cs"));
            Assert.IsFalse(NetBuildStampRules.IsShippedSourcePath("Assets/_Project/Tests/Runtime/NetworkEditModeTests.cs"));
            Assert.IsFalse(NetBuildStampRules.IsShippedSourcePath("Assets/Mirror/Examples/Pong/Player.cs"));
            Assert.IsFalse(NetBuildStampRules.IsShippedSourcePath("Assets/Mirror/Hosting/Edgegap/EdgegapBuildUtils.cs"));
            Assert.IsFalse(NetBuildStampRules.IsShippedSourcePath("Assets/_Project/Scripts/Networking/readme.txt"));
            Assert.IsFalse(NetBuildStampRules.IsShippedSourcePath(null));
        }

        [Test]
        public void ResolveBuildId_PrefersBakedContentIdOverBuildGuid()
        {
            string resolved = NetBuildIdentity.ResolveBuildId(
                commandLineOverride: null,
                bakedBuildId: "content:0123456789abcdef",
                unityBuildGuid: "raw-guid",
                appVersion: "1.0",
                unityVersion: "6000.4.7f1");

            Assert.AreEqual("content:0123456789abcdef", resolved);
        }
    }
}
