#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using ProjectHollywood.Editor.CristalLake;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Platform;
using ProjectHollywood.Progression;
using Unity.Collections;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.Tests
{
    public sealed class BugReportRegressionTests
    {
        internal static object Call(object instance, string method, params object[] args) =>
            instance.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(instance, args);
        internal static void Set(object instance, string field, object value) =>
            instance.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(instance, value);
        private static object BuildCall(string method, params object[] args) =>
            typeof(CristalLakeBuilder).GetMethod(method, BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, args);

        [Test]
        public void SwimmingIncludesSharedEdgesAndCornersWithoutExpandingOntoTheDeck()
        {
            var a = new Bounds(new Vector3(0, -3.02f, -.5400009f), new Vector3(115.365f, 4.8f, 1.5f));
            var b = new Bounds(new Vector3(0, -3.02f, .9599991f), new Vector3(115.32333f, 4.8f, 1.5f));
            Assert.AreEqual(a.max.z, b.min.z, "the two saved lake strips touch exactly");
            var feet = new Vector3(0, a.max.y, a.max.z);
            Assert.IsTrue(SwimRules.Inside(a, feet));
            Assert.IsTrue(SwimRules.Inside(b, feet));
            feet.x = b.max.x;
            Assert.IsTrue(SwimRules.Inside(b, feet), "the corner is covered too");
            feet.x += .001f;
            Assert.IsFalse(SwimRules.Inside(b, feet), "do not extend water beyond its authored edge");
            feet = new Vector3(0, a.max.y + SwimRules.AboveSurface + .01f, a.max.z);
            Assert.IsFalse(SwimRules.Inside(a, feet), "jumping above water remains dry");
        }

        [Test]
        public void SavedTrailBenchesSupportFeetOnTheirActualSlats()
        {
            var previous = EditorSceneManager.GetSceneManagerSetup();
            try
            {
                EditorSceneManager.OpenScene("Assets/_Project/Scenes/CristalLake.unity", OpenSceneMode.Single);
                var filter = GameObject.Find("Loop trail - BenchSlats").GetComponent<MeshFilter>();
                var collision = filter.GetComponent<MeshCollider>();
                Assert.IsNotNull(collision);
                Assert.AreSame(filter.sharedMesh, collision.sharedMesh);
                Assert.IsFalse(Object.FindObjectsByType<BoxCollider>(FindObjectsSortMode.None).Any(c =>
                    c.name.StartsWith("Loop trail collision", StringComparison.Ordinal) &&
                    Vector3.Distance(c.size, new Vector3(1.8f, .8f, .9f)) < .001f), "no old floating support boxes");
                Physics.SyncTransforms();
                foreach (float degree in new[] { 30f, 150f, 205f, 320f })
                {
                    var foot = (Vector3)BuildCall("TrailBenchFoot", degree);
                    var normal = (Vector3)BuildCall("TrailNormal", degree);
                    var rotation = Quaternion.LookRotation(-normal);
                    for (int row = 0; row < 5; row++)
                    {
                        var ray = new Ray(foot + rotation * new Vector3(0, 2, .3f - row * .15f), Vector3.down);
                        Assert.IsTrue(collision.Raycast(ray, out var hit, 3f));
                        float top = (float)BuildCall("BenchSeatTop", row);
                        Assert.AreEqual(foot.y + top, hit.point.y, .003f, $"bench {degree}, seat row {row}");
                    }
                    var empty = new Ray(foot + rotation * new Vector3(0, 2, .42f), Vector3.down);
                    Assert.IsFalse(collision.Raycast(empty, out _, 3f), "air in front of the seat is not solid");
                }
            }
            finally { EditorSceneManager.RestoreSceneManagerSetup(previous); }
        }

        [Test]
        public void ReusingAMaterialAcrossTwoBuilderResetsRestoresAllPbrMaps()
        {
            string name = "BugReportRegression_" + Guid.NewGuid().ToString("N");
            string path = null;
            try
            {
                Material Make()
                {
                    BuildCall("ResetState");
                    var m = (Material)BuildCall("Mat", name, Color.gray, .3f, 0f, null, null, null, 1f, 0f);
                    path = AssetDatabase.GetAssetPath(m);
                    return (Material)BuildCall("Flint", m, "Wood095", true, 2f, .28f, .35f, .2f);
                }
                var first = Make();
                var properties = new[] { "_BaseMap", "_BumpMap", "_MetallicGlossMap", "_OcclusionMap" };
                var textures = properties.Select(p => first.GetTexture(p)).ToArray();
                Assert.IsTrue(textures.All(t => t != null), "test texture set must include all four maps");
                var second = Make();
                Assert.AreSame(first, second, "the same saved material is reused on a second build");
                for (int i = 0; i < properties.Length; i++) Assert.AreSame(textures[i], second.GetTexture(properties[i]), properties[i]);
                foreach (string keyword in new[] { "_NORMALMAP", "_METALLICSPECGLOSSMAP", "_OCCLUSIONMAP" })
                    Assert.IsTrue(second.IsKeywordEnabled(keyword), keyword);
            }
            finally
            {
                if (!string.IsNullOrEmpty(path)) AssetDatabase.DeleteAsset(path);
                BuildCall("ResetState");
            }
        }

        [Test]
        public void ReplayedMatchResultsGiveCreditOnceEvenAfterReloadingTheSave()
        {
            var store = new MemoryProgressStore();
            PlayerProgress.UseStore(store);
            PlatformServices.Install(new PcPlatformServices(_ => { }));
            try
            {
                string id = Guid.NewGuid().ToString("N");
                var result = new MatchResultSummary { role = PlayerRole.Survivor, reason = MatchWinReason.SurvivorsEscaped,
                    alive = true, escaped = true, leaks = 2, stuns = 1, guests = 3 };
                Assert.IsTrue(PlayerProgress.RecordMatchOnce(id, result, true));
                Assert.IsFalse(PlayerProgress.RecordMatchOnce(id, result, true));
                PlayerProgress.UseStore(store);
                Assert.IsFalse(PlayerProgress.RecordMatchOnce(id, result, true), "a reconnect after relaunch cannot double-count");
                Assert.AreEqual(1, PlayerProgress.Stats.matchesPlayed);
                Assert.AreEqual(1, PlayerProgress.Stats.matchesWithOthers);
                Assert.AreEqual(2, PlayerProgress.Stats.receiptsLeaked);
                Assert.IsTrue(PlayerProgress.RecordMatchOnce(Guid.NewGuid().ToString("N"), result, false));
                Assert.AreEqual(2, PlayerProgress.Stats.matchesPlayed, "a different completed match still counts");
            }
            finally { PlayerProgress.UseStore(null); PlatformServices.Install(null); }
        }

        [Test]
        public void OilSpillSnapshotPreservesTypeOwnerPositionAndExpiry()
        {
            var original = new OilSpillState { id = 42, position = new Vector3(11, -.2f, -5),
                spiller = 92, forGuests = true, expiresAt = 165.75 };
            using (var writer = new FastBufferWriter(256, Allocator.Temp))
            {
                writer.WriteNetworkSerializable(original);
                using (var reader = new FastBufferReader(writer, Allocator.Temp))
                {
                    reader.ReadNetworkSerializable(out OilSpillState restored);
                    Assert.IsTrue(original.Equals(restored));
                    restored.expiresAt += .5;
                    Assert.IsFalse(original.Equals(restored), "a changed expiry must replicate");
                }
            }
        }

        public sealed class VoiceParticipant
        {
            public bool IsSelf => false;
            public string DisplayName => "RegressionVoicePeer";
            public string PlayerId => "RegressionVoicePeerId";
            public bool Muted;
            public void MutePlayerLocally() => Muted = true;
            public void UnmutePlayerLocally() => Muted = false;
            public void SetLocalVolume(int volume) { }
        }

        public sealed class VoiceService
        {
            public Dictionary<string, List<VoiceParticipant>> ActiveChannels { get; } = new Dictionary<string, List<VoiceParticipant>>();
        }

        [Test]
        public void ProximityFailureUnmutesTheGroupFallbackAndRecoveryRestoresRouting()
        {
            var peer = new VoiceParticipant();
            var fake = new VoiceService(); fake.ActiveChannels["regression-room"] = new List<VoiceParticipant> { peer };
            var voice = new NetVivoxVoiceService(null);
            Set(voice, "vivox", fake); Set(voice, "connected", true); Set(voice, "activeChannelName", "regression-room");
            Set(voice, "proximityJoined", true);
            voice.SetRouting(true, true, null);
            Assert.IsTrue(peer.Muted, "normal living-player proximity isolates the group");
            Set(voice, "proximityJoined", false);
            voice.SetRouting(true, true, null);
            Assert.IsFalse(voice.RoutingProximity);
            Assert.IsFalse(peer.Muted, "fallback speakers remain audible");
            Set(voice, "proximityJoined", true);
            voice.SetRouting(true, true, null);
            Assert.IsTrue(voice.RoutingProximity);
            Assert.IsTrue(peer.Muted, "healthy proximity routing returns");
            voice.SetRouting(false, false, null);
            Assert.IsFalse(peer.Muted, "healthy peers can also switch to the room fallback");
        }
    }
}
#endif
