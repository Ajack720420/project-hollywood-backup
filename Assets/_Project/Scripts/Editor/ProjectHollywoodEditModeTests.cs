#if UNITY_EDITOR
using System.IO;
using System.Text;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;

namespace ProjectHollywood.Editor.Tests
{
    public class ProjectHollywoodEditModeTests
    {
        [Test]
        public void GameConfig_MatchesRecoveredUnrealParameters()
        {
            var cfg = AssetDatabase.LoadAssetAtPath<GameConfig>("Assets/Resources/GameConfig.asset");
            Assert.IsNotNull(cfg, "Assets/Resources/GameConfig.asset must exist.");

            Assert.AreEqual(5, cfg.maxPlayers);
            Assert.AreEqual(1, cfg.hunterCount);
            Assert.AreEqual(10f, cfg.countdownSeconds, 0.01f);
            Assert.AreEqual(25f, cfg.aiSpawnWaitSeconds, 0.01f);
            Assert.AreEqual(240f, cfg.round1DurationSeconds, 0.01f);
            Assert.AreEqual(240f, cfg.round2DurationSeconds, 0.01f);
            Assert.AreEqual(240f, cfg.round3DurationSeconds, 0.01f);

            Assert.AreEqual(2.16f, cfg.hunterWalkSpeed, 0.01f);
            Assert.AreEqual(5.25f, cfg.hunterSprintSpeed, 0.01f);
            Assert.AreEqual(6.0f, cfg.survivorMoveSpeed, 0.01f);
            Assert.AreEqual(2.6f, cfg.survivorCrouchSpeed, 0.01f, "crouching is worth doing");
            Assert.AreEqual(2.0f, cfg.survivorOilSlowSpeed, 0.01f);

            Assert.AreEqual(100, cfg.survivorMaxHealth);
            Assert.AreEqual(50, cfg.hunterMeleeDamage, "two axe hits down a guest");
            Assert.AreEqual(50, cfg.medkitHealAmount, "a medkit undoes one axe hit");

            Assert.AreEqual(3, cfg.maxBabyOilCarry);
            Assert.AreEqual(20f, cfg.babyOilSlowDuration, 0.01f);
            Assert.AreEqual(1, cfg.baseballBatMaxDurability, "a bat is good for one hit");
            Assert.AreEqual(8f, cfg.baseballBatStunDuration, 0.01f);

            Assert.AreEqual(45f, cfg.hidingNoiseIntervalSeconds, 0.01f, "closets give a hidden guest longer between rustles");
            Assert.AreEqual(15f, cfg.seeAbilityDurationSeconds, 0.01f);
            Assert.AreEqual(15f, cfg.hunterCloakDurationSeconds, 0.01f);
        }

        [Test]
        public void CharacterDefinitions_ExistAndMatchPersonas()
        {
            var hunterDef = AssetDatabase.LoadAssetAtPath<CharacterDefinition>("Assets/_Project/Config/Hunter_PDiddy.asset");
            var survivorDef = AssetDatabase.LoadAssetAtPath<CharacterDefinition>("Assets/_Project/Config/Survivor_Guest.asset");

            Assert.IsNotNull(hunterDef, "Hunter_PDiddy.asset must exist.");
            Assert.IsNotNull(survivorDef, "Survivor_Guest.asset must exist.");

            Assert.AreEqual(PlayerRole.Hunter, hunterDef.role);
            StringAssert.Contains("P. Diddy", hunterDef.displayName);
            Assert.AreEqual(PlayerRole.Survivor, survivorDef.role);
        }

        [Test]
        public void ConnectionPayload_DecodesNameAndPreferredRole()
        {
            byte[] payload = Encoding.UTF8.GetBytes("HostDiddy|2");
            SessionController.DecodeConnectionPayload(payload, out string name, out PlayerRole role);
            Assert.AreEqual("HostDiddy", name);
            Assert.AreEqual(PlayerRole.Hunter, role);
        }

        [Test]
        public void PlayerSessionData_EqualityWorks()
        {
            var a = new PlayerSessionData
            {
                clientId = 1,
                playerName = "Guest_1",
                role = PlayerRole.Survivor,
                preferredRole = PlayerRole.Survivor,
                health = 100,
                isAlive = true,
                isHidden = false,
                isBot = false,
                medkitCount = 1,
                babyOilCount = 0,
                batDurability = 2
            };
            var b = a;
            Assert.IsTrue(a.Equals(b));
            b.health = 75;
            Assert.IsFalse(a.Equals(b));
        }

        [Test]
        public void RequiredScenesAndPrefabs_ExistInProject()
        {
            Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<SceneAsset>("Assets/_Project/Scenes/Bootstrap.unity"));
            Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<SceneAsset>("Assets/_Project/Scenes/MainMenu.unity"));
            Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<SceneAsset>("Assets/_Project/Scenes/NetworkTest.unity"));
            Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<SceneAsset>("Assets/_Project/Scenes/Mansion.unity"));
            Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<SceneAsset>("Assets/_Project/Scenes/MansionCatalog.unity"));
            Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/NetworkPlayer.prefab"));
        }

        [Test]
        public void MansionCatalogAndManifest_ContainAll144Models()
        {
            string[] modelGuids = AssetDatabase.FindAssets("t:Model", new[] { "Assets/_Project/Models/Mansion" });
            Assert.AreEqual(144, modelGuids.Length, "All 144 Mansion FBX models must be imported in Assets/_Project/Models/Mansion.");

            string manifestPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "Porting", "mansion_fbx_manifest.json"));
            string catalogPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "Porting", "mansion_mesh_catalog.json"));
            Assert.IsTrue(File.Exists(manifestPath), "Porting/mansion_fbx_manifest.json must exist.");
            Assert.IsTrue(File.Exists(catalogPath), "Porting/mansion_mesh_catalog.json must exist.");
        }

        [Test]
        public void MansionRecoveryReport_DocumentsActorsAndDiagnostics()
        {
            string reportPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "Porting", "mansion_recovery_report.json"));
            Assert.IsTrue(File.Exists(reportPath), "Porting/mansion_recovery_report.json must exist.");
            string content = File.ReadAllText(reportPath);
            StringAssert.Contains("Bp_KillerStart", content);
            StringAssert.Contains("Bp_BaseballLocation", content);
        }

        [Test]
        public void PrototypeMansionScene_KeepsOriginalPlayableFallback()
        {
            var scene = EditorSceneManager.OpenScene("Assets/_Project/Scenes/PrototypeMansion.unity", OpenSceneMode.Single);
            Assert.IsTrue(scene.IsValid());

            var doors = Object.FindObjectsByType<DoorInteractable>(FindObjectsSortMode.None);
            var hidingSpots = Object.FindObjectsByType<HidingSpotInteractable>(FindObjectsSortMode.None);
            var vaults = Object.FindObjectsByType<VaultObstacle>(FindObjectsSortMode.None);
            var pickups = Object.FindObjectsByType<WorldItemPickup>(FindObjectsSortMode.None);
            var matchState = Object.FindFirstObjectByType<MatchStateNetwork>();

            Assert.GreaterOrEqual(doors.Length, 8, "Mansion must have at least 8 working doors.");
            Assert.GreaterOrEqual(hidingSpots.Length, 6, "Mansion must have at least 6 usable hiding spots.");
            Assert.GreaterOrEqual(vaults.Length, 4, "Mansion must have at least 4 vault obstacles.");
            Assert.GreaterOrEqual(pickups.Length, 12, "Mansion must have item pickups placed across both floors.");
            Assert.IsNotNull(matchState, "Mansion must have MatchStateNetwork.");
            Assert.GreaterOrEqual(matchState.hunterSpawnPoints.Length, 3);
            Assert.GreaterOrEqual(matchState.survivorSpawnPoints.Length, 6);
        }

        [Test]
        public void HidingSpotInteractable_OccupantDefaultsAreClean()
        {
            GameObject go = new GameObject("TempHidingSpot");
            var spot = go.AddComponent<HidingSpotInteractable>();
            Assert.IsFalse(spot.IsOccupied.Value);
            Assert.AreEqual(HidingSpotInteractable.NoOccupantId, spot.OccupantClientId.Value);
            Object.DestroyImmediate(go);
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase(" \t")]
        public void MpsSessionService_ReportsClearErrorWhenCloudProjectUnlinked(string projectId)
        {
            var mps = new MpsSessionService(() => projectId);
            var task = mps.HostSessionAsync("", 0, 5);
            task.Wait();
            Assert.IsFalse(task.Result.success);
            StringAssert.Contains("Unity Cloud Project ID", task.Result.errorMessage);
        }
    }
}
#endif
