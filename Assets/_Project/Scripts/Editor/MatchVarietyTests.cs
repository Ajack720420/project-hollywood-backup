#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using ProjectHollywood.UI;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ProjectHollywood.Editor.Tests
{
    // 2026-10-26: matches that don't repeat (MatchVarietyRules) in a real Detroit solo match: Diddy's random kit applied,
    // a fresh medkit set, round two's lockdown and spills, round three's sweeps with their HUD countdown. Writes
    // Recordings/MatchVariety_2026-10-26/variety.txt.
    public sealed partial class ControllerMenuPlayTests
    {
        static string VarietyFolder => Path.GetFullPath(Path.Combine(Application.dataPath, "../Recordings/MatchVariety_2026-10-26"));

        [UnityTest, Timeout(900000)]
        public IEnumerator MatchesVaryKitLockdownSpillsAndSweeps()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("Needs a graphics device.");
            bool hud = GameplayHudUI.IsGameplayHudVisible;
            GameplayHudUI.SetGameplayHudVisible(true);
            MatchStateNetwork.KitOverride = null;   // the real random draw
            var log = new System.Text.StringBuilder();
            try
            {
                SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
                var start = SessionController.Instance.StartSoloAsync("DetroitNeighborhood", SoloRole.Survivor, SoloDifficulty.Normal, 3, 18821);
                yield return Until(() => start.IsCompleted, "Solo host did not start");
                Assert.IsTrue(start.Result.success, start.Result.errorMessage);
                yield return UntilNeighborhoodLoaded();
                var match = MatchStateNetwork.Instance;
                yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Solo match did not start", 150);
                var guest = NetworkPlayerCharacter.LocalPlayer;
                var diddy = Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None).First(c => c.Role.Value == PlayerRole.Hunter);
                // Nobody leaks or catches anyone while the rounds are stepped through.
                diddy.GetComponent<HunterBotController>().enabled = false;
                diddy.TeleportServer(FloorAt(new Vector3(60f, 0f, 60f)), 0f);
                foreach (var bot in Object.FindObjectsByType<SurvivorTactics>(FindObjectsSortMode.None)) bot.enabled = false;

                // ---- Kit.
                var kit = match.Kit.Value;
                log.AppendLine($"kit {kit}: {MatchVarietyRules.Announcement(kit)}");
                Assert.AreNotEqual(DiddyKit.None, kit, "Diddy brings a kit");
                Assert.AreEqual(kit, MatchStateNetwork.KitNow);
                switch (kit)
                {
                    case DiddyKit.BlackoutShades: Assert.IsTrue(diddy.HasShades.Value, "shades on from the start"); Assert.IsFalse(match.ShadesOut.Value); break;
                    case DiddyKit.PressureWasher: Assert.AreEqual(8, diddy.OilGunCapacity); Assert.AreEqual(8, diddy.OilGunPressure.Value); break;
                    case DiddyKit.Entourage: Assert.IsTrue(diddy.SprayUnlocked && diddy.RushUnlocked); break;
                    case DiddyKit.BigEars: Assert.Greater(MatchStateNetwork.HearingFactor, 1f); break;
                    case DiddyKit.OpenBar: Assert.GreaterOrEqual(diddy.BabyOilCount.Value, MatchVarietyRules.OpenBarBottles + 1); break;
                    case DiddyKit.EarlyPink: Assert.IsTrue(match.PinkOpen, "pink from round one"); break;
                }
                if (kit != DiddyKit.EarlyPink) Assert.IsFalse(match.PinkOpen, "otherwise pink waits for halftime");

                // ---- Medkits.
                var medkits = Object.FindObjectsByType<WorldItemPickup>(FindObjectsSortMode.None).Where(p => p.itemType == PickupItemType.Medkit).ToArray();
                int live = medkits.Count(p => p.LiveThisMatch);
                log.AppendLine($"medkits live {live}/{medkits.Length}");
                Assert.AreEqual(Mathf.Min(MatchVarietyRules.MedkitsPerMatch, medkits.Length), live);
                // A guest whose random start is beside a live medkit collects it on the spot (automatic pickup), so a live
                // spot can already be empty; a spot that isn't live must never be out.
                int startKits = GameConfig.Instance != null ? GameConfig.Instance.initialMedkits : 1;
                int pocketed = Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None)
                    .Where(c => c.Role.Value == PlayerRole.Survivor).Sum(c => Mathf.Max(0, c.MedkitCount.Value - startKits));
                Assert.AreEqual(0, medkits.Count(p => !p.LiveThisMatch && p.IsAvailable.Value), "only the live ones are out");
                Assert.AreEqual(live, medkits.Count(p => p.IsAvailable.Value) + pocketed, "every live medkit is out or in a guest's pocket");

                // ---- Round two: a house locked down, spills on the block.
                match.RequestAdvanceRoundOrEndServerRpc();
                yield return Until(() => match.CurrentRound.Value == RoundStage.Round2, "no round two");
                yield return GameFrames(2);
                Assert.GreaterOrEqual(match.LockdownHouse.Value, 0, "a house is locked down");
                var house = HouseLayout.All[match.LockdownHouse.Value];
                var doors = Object.FindObjectsByType<DoorInteractable>(FindObjectsSortMode.None).Where(d => d.OutsideHouse == house).ToArray();
                log.AppendLine($"lockdown {house.name} ({MatchStateNetwork.HouseLabel(house)}), {doors.Length} doors");
                Assert.IsTrue(doors.Length > 0 && doors.All(d => d.LockedDown && d.Braced), "its outside doors are shut and locked");
                // A guest outside can't open it.
                var door = doors[0];
                Vector3 outside = door.TraversalCenter + (door.InsideHouse(door.TraversalCenter + door.TraversalNormal) ? -door.TraversalNormal : door.TraversalNormal) * 1.2f;
                guest.TeleportServer(FloorAt(outside), 0f);
                yield return GameFrames(3);
                door.InteractServer(guest);
                yield return GameFrames(2);
                Assert.IsFalse(door.IsOpen.Value, "a guest can't open a locked-down door");
                StringAssert.Contains("LOCKED DOWN", door.GetPromptText(guest));
                log.AppendLine($"spills {match.SpillsSpawned}, slicks on the ground {CookingOilSlick.All.Count}");
                Assert.GreaterOrEqual(match.SpillsSpawned, 4, "spills on the block");
                Assert.GreaterOrEqual(CookingOilSlick.All.Count, 4);

                // ---- Round three: sweeps on a clock, with a countdown on the HUD.
                match.RequestAdvanceRoundOrEndServerRpc();
                yield return Until(() => match.CurrentRound.Value == RoundStage.Round3, "no round three");
                Assert.Greater(match.SweepIn.Value, 0f, "the sweep clock starts");
                guest.TeleportServer(FloorAt(new Vector3(-20f, 0f, 3f)), 0f);
                yield return Until(() => match.SweepIn.Value > 0f && match.SweepIn.Value < MatchVarietyRules.SweepWarningSeconds - .5f, "no sweep warning", 60);
                yield return GameFrames(3);
                var condition = GameObject.Find("ConditionText")?.GetComponent<UnityEngine.UI.Text>();
                log.AppendLine($"warning chip: '{condition?.text}'");
                Assert.IsNotNull(condition);
                StringAssert.Contains("SWEEP IN", condition.text, "guests see the sweep coming");
                yield return Until(() => match.EscalationSweeps > 0, "no sweep", 20);
                Assert.AreEqual(MatchVarietyRules.SweepEverySeconds, match.SweepIn.Value, 1f, "the next one is queued");
                log.AppendLine($"sweeps {match.EscalationSweeps}");
            }
            finally
            {
                Directory.CreateDirectory(VarietyFolder);
                File.WriteAllText(Path.Combine(VarietyFolder, "variety.txt"), log.ToString());
                GameplayHudUI.SetGameplayHudVisible(hud);
            }
        }
    }
}
#endif
