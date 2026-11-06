#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using ProjectHollywood.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace ProjectHollywood.Editor.Tests
{
    public sealed partial class ControllerMenuPlayTests
    {
        [UnityTest, Timeout(300000)]
        public IEnumerator CoopKeepsTheHumanASurvivorAndSpectatorSwitchesResetTheCamera()
        {
            GameObject.Find("Nav_QUICK PLAY").GetComponent<Button>().onClick.Invoke();
            var opponent = GameObject.Find("OpponentModeBtn").GetComponent<Button>();
            StringAssert.Contains("PLAYER DIDDY", opponent.GetComponentInChildren<Text>().text);
            opponent.onClick.Invoke();
            StringAssert.Contains("AI DIDDY", GameObject.Find("OpponentModeBtn").GetComponent<Button>().GetComponentInChildren<Text>().text);
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            var session = SessionController.Instance;
            session.preferredRole = PlayerRole.Hunter; // co-op overrides even this explicit preference
            var start = session.StartLocalHostAsync("127.0.0.1", 18795, "NetworkTest", aiHunter: true);
            yield return Until(() => start.IsCompleted, "Co-op host did not start");
            Assert.IsTrue(start.Result.success, start.Result.errorMessage);
            yield return Until(() => MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned && NetworkPlayerCharacter.LocalPlayer,
                "Co-op scene did not load");
            var match = MatchStateNetwork.Instance;
            var local = NetworkPlayerCharacter.LocalPlayer;
            Assert.IsTrue(match.AiHunterMode.Value);
            bool HasBot() { foreach (var entry in match.Players) if (entry.isBot) return true; return false; }
            yield return Until(HasBot, "Co-op did not reserve an AI actor");
            Assert.AreEqual(MatchPhase.WaitingForPlayers, match.Phase.Value, "An AI must not bypass human ready checks");
            match.SpawnBotSurvivorServer(); match.SpawnBotSurvivorServer();
            local.SetLobbyReadyRpc(true);
            match.BeginPlayingMatchServer();
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Co-op did not start");
            var actors = Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None).Where(p => p.IsSpawned).ToArray();
            Assert.AreEqual(1, actors.Count(p => p.Role.Value == PlayerRole.Hunter));
            Assert.IsTrue(actors.Single(p => p.Role.Value == PlayerRole.Hunter).IsBot.Value);
            Assert.AreEqual(PlayerRole.Survivor, local.Role.Value);
            foreach (var actor in actors)
            {
                if (actor.TryGetComponent<HunterBotController>(out var hunter)) hunter.enabled = false;
                if (actor.TryGetComponent<SurvivorBotController>(out var guest)) guest.enabled = false;
                if (actor.TryGetComponent<SurvivorTactics>(out var tactics)) tactics.enabled = false;
            }

            var fixtures = new List<GameObject>();
            const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
            var type = typeof(NetworkPlayerCharacter);
            void Set(string field, object value) => type.GetField(field, hidden).SetValue(local, value);
            float Number(string field) => (float)type.GetField(field, hidden).GetValue(local);
            var positionCamera = type.GetMethod("PositionOrbitCamera", hidden);
            var bots = actors.Where(p => p.IsBot.Value).ToArray();
            try
            {
                // Controlled, empty space: a previous steep/wall-facing orbit must not follow the next target.
                bots[0].TeleportServer(new Vector3(1200, 20, 1200), 0f);
                bots[1].TeleportServer(new Vector3(1220, 20, 1200), 90f);
                bots[1].IsCrouching.Value = true;
                local.Role.Value = PlayerRole.Spectator;
                Set("_localCameraYaw", 180f); Set("_localCameraPitch", 60f);
                Set("_adsBlend", 1f); Set("_cameraSwim", 1f);
                var camera = Camera.main;
                positionCamera.Invoke(local, new object[] { camera, bots[0].transform });
                Set("_localCameraYaw", 270f); Set("_localCameraPitch", 60f);
                positionCamera.Invoke(local, new object[] { camera, bots[1].transform });
                Assert.AreEqual(12f, Number("_orbitPitch"), .01f);
                Assert.AreEqual(90f, Number("_orbitYaw"), .01f);
                Assert.AreEqual(0f, Number("_cameraSwim"), .01f);
                Assert.Greater(Number("_boomLength"), 2.7f, "Fresh spectator views must not start at close-up distance");
                var pivot = (Vector3)type.GetField("_orbitPivot", hidden).GetValue(local);
                Assert.AreEqual(bots[1].transform.position.y + CameraRigRules.PivotHeight(true,
                    CameraRigRules.SpectatorDistance(GameplayPreferences.CameraDistance)), pivot.y, .01f);
                type.GetMethod("UpdateLocalThirdPersonCamera", hidden).Invoke(local, null);
                Assert.AreEqual(RuntimePlayerSettings.Data.fieldOfView, camera.fieldOfView, .01f,
                    "The dead owner's ADS cannot zoom a spectator view");

                var backWall = new GameObject("Spectator switch wall", typeof(BoxCollider)); fixtures.Add(backWall);
                backWall.transform.position = bots[0].transform.position + Vector3.up * 1.7f + Vector3.back * .8f;
                backWall.GetComponent<BoxCollider>().size = new Vector3(6, 6, .1f);
                Physics.SyncTransforms();
                // Force the old target first so the next call really is a switch.
                positionCamera.Invoke(local, new object[] { camera, bots[1].transform });
                positionCamera.Invoke(local, new object[] { camera, bots[0].transform });
                Assert.Greater(Number("_boomLength"), 2.7f, "A target backed against a wall should open from a clear side");
                Assert.Greater(Mathf.Abs(Mathf.DeltaAngle(0f, Number("_orbitYaw"))), 45f);

                // More than the old 64-hit buffer, all ignored avatar colliders, plus one real wall behind them.
                var from = new Vector3(1400, 20, 1400);
                for (int i = 0; i < 96; i++)
                {
                    var item = new GameObject("Spectator collider regression", typeof(BoxCollider));
                    fixtures.Add(item); item.transform.SetParent(bots[0].transform);
                    item.transform.position = from + Vector3.back * (1f + i * .04f);
                    item.GetComponent<BoxCollider>().size = new Vector3(1, 1, .02f);
                }
                var wall = new GameObject("Spectator wall regression", typeof(BoxCollider)); fixtures.Add(wall);
                wall.transform.position = from + Vector3.back * 6f;
                wall.GetComponent<BoxCollider>().size = new Vector3(3, 3, .1f);
                Physics.SyncTransforms();
                float clearance = Vector3.Distance(from, GameplayPhysics.ResolveCameraPosition(from, from + Vector3.back * 8, bots[1].transform));
                Assert.That(clearance, Is.InRange(5.5f, 5.8f), "Crowded avatars must not collapse the camera or hide a wall");
                wall.SetActive(false); Physics.SyncTransforms();
                Assert.AreEqual(8f, Vector3.Distance(from, GameplayPhysics.ResolveCameraPosition(from, from + Vector3.back * 8, bots[1].transform)), .01f);

                local.Role.Value = PlayerRole.Survivor;
                match.WinReason.Value = MatchWinReason.HostEndedMatch; match.Phase.Value = MatchPhase.Results;
                match.TriggerRematchServer();
                match.BeginPlayingMatchServer();
                Assert.IsTrue(match.AiHunterMode.Value, "Co-op persists through rematch");
                Assert.AreEqual(PlayerRole.Survivor, local.Role.Value);
                Assert.AreEqual(1, actors.Count(p => p.Role.Value == PlayerRole.Hunter && p.IsBot.Value));
            }
            finally { foreach (var item in fixtures) Object.Destroy(item); }
        }
    }
}
#endif
