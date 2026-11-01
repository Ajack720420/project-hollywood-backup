#if UNITY_EDITOR
using System.Collections;
using NUnit.Framework;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ProjectHollywood.Editor.Tests
{
    public sealed partial class ControllerMenuPlayTests
    {
        // Diddy's combat pass in a real hosted match: the axe lunge reaches past the plain reach, a near-miss oil shot is
        // forgiven, an aimed bottle lands on its mark, and an oil rush into a guest knocks them flat.
        [UnityTest]
        public IEnumerator CombatPassLungeOilAssistAimedBottleAndRushRamLand()
        {
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor; SessionController.Instance.preferredRole = PlayerRole.Hunter;
            var host = SessionController.Instance.StartLocalHostAsync("127.0.0.1", 7897, "NetworkTest");
            yield return Until(() => host.IsCompleted, "Host startup timed out"); Assert.IsTrue(host.Result.success, host.Result.errorMessage);
            yield return Until(() => NetworkPlayerCharacter.LocalPlayer && MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned, "Lobby did not load");
            var hunter = NetworkPlayerCharacter.LocalPlayer; var match = MatchStateNetwork.Instance; hunter.SetLobbyReadyRpc(true);
            var guest = match.SpawnBotSurvivorServer(); guest.GetComponent<SurvivorTactics>().enabled = false;
            match.RequestAdvanceRoundOrEndServerRpc(); yield return null; match.RequestAdvanceRoundOrEndServerRpc(); yield return null;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Match did not start");
            hunter.IsBot.Value = true; hunter.GetComponent<HunterBotController>().enabled = false;
            var spot = FindOpenSpot(hunter.transform.position, out _);
            var cfg = GameConfig.Instance;
            IEnumerator Place(float distance, float side = 0)
            {
                yield return Until(() => !hunter.ActionBusy && !guest.IsOilSliding.Value && !guest.IsKnockedDown, "Previous action did not finish", 6);
                hunter.TeleportServer(spot + Vector3.up * .06f, 0); guest.TeleportServer(spot + new Vector3(side, .06f, distance), 180);
                // A bot's input carries its travel allowance: unlimited and still, so only the lunge moves him.
                hunter.SetBotInputServer(Vector2.zero, 0, false);
                Physics.SyncTransforms(); yield return null;
            }

            // Axe: a guest standing 3.6 m away is past the 2.4 m reach, but inside the lunge.
            yield return Place(cfg.hunterMeleeRange + 1.2f);
            int hp = guest.Health.Value;
            hunter.PerformPrimaryAttackServer();
            yield return Until(() => guest.Health.Value < hp || !hunter.ActionBusy, "The swing did not finish", 3);
            Assert.AreEqual(hp - cfg.hunterMeleeDamage, guest.Health.Value, "The lunge should carry the axe onto the guest");
            Assert.Greater(Vector3.Distance(hunter.transform.position, spot), 1f, "Diddy should have lunged forward");

            // Oil gun: aimed 0.4 m to the side of the guest at 9 m, the assist still lands the pull.
            yield return Place(9f);
            hunter.OilGunPressure.Value = hunter.OilGunCapacity; hunter.OilFireCooldown.Value = 0;
            Vector3 beside = guest.transform.position + Vector3.up + hunter.transform.right * .4f;
            hunter.PerformOilGunAtServer(beside, false);
            yield return Until(() => guest.IsOilSliding.Value, "A near-miss oil shot should be forgiven", 3);
            // ...but a shot a couple of metres wide misses.
            yield return Place(9f);
            hunter.OilFireCooldown.Value = 0; int pressure = hunter.OilGunPressure.Value;
            hunter.PerformOilGunAtServer(guest.transform.position + Vector3.up + hunter.transform.right * 2.2f, false);
            yield return Until(() => hunter.OilGunPressure.Value < pressure && !hunter.ActionBusy, "The wide shot did not fire", 3);
            yield return null;
            Assert.IsFalse(guest.IsOilSliding.Value, "A wide shot must miss");

            // Bottle: thrown at the guest's feet 8 m away, it lands on them.
            yield return Place(8f);
            hunter.BabyOilCount.Value = 2;
            hunter.PerformThrowBabyOilAtServer(guest.transform.position);
            yield return Until(() => guest.IsOilSlowed.Value, "The aimed bottle should splash the guest it was thrown at", 4);

            // Oil rush (given here: DiddyPowerSetRules deals it at random); ramming the guest knocks them flat and ends the rush.
            // The bottle landed on a guest the oil gun had already coated, which knocks them flat (NoteDirectSplashServer):
            // let that knockdown's immunity run out first, or no ram could floor them again so soon.
            yield return GameSeconds(MechanicsTuning.Instance.knockdownImmunity);
            yield return Place(3f);
            hunter.DiddyPowers.Value = DiddyPower.All; hunter.OilGunPressure.Value = hunter.OilGunCapacity; hunter.OilRushCooldown.Value = 0;
            hunter.PerformOilRushServer();
            yield return Until(() => guest.IsKnockedDown || hunter.OilRushRemaining.Value <= 0, "The rush did not finish", 3);
            Assert.IsTrue(guest.IsKnockedDown, "Rushing into a guest should knock them flat");
            Assert.AreEqual(0f, hunter.OilRushRemaining.Value, "The ram ends the rush");
        }

        // Review shot from Diddy's own camera: the oil bottle's arc and splash ring on a guest 9 m away.
        [UnityTest, Explicit]
        public IEnumerator CaptureOilBottleAimPreview()
        {
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor; SessionController.Instance.preferredRole = PlayerRole.Hunter;
            var host = SessionController.Instance.StartLocalHostAsync("127.0.0.1", 7898, "NetworkTest");
            yield return Until(() => host.IsCompleted, "Host startup timed out"); Assert.IsTrue(host.Result.success, host.Result.errorMessage);
            yield return Until(() => NetworkPlayerCharacter.LocalPlayer && MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned, "Lobby did not load");
            var hunter = NetworkPlayerCharacter.LocalPlayer; var match = MatchStateNetwork.Instance; hunter.SetLobbyReadyRpc(true);
            var guest = match.SpawnBotSurvivorServer(); guest.GetComponent<SurvivorTactics>().enabled = false;
            match.RequestAdvanceRoundOrEndServerRpc(); yield return null; match.RequestAdvanceRoundOrEndServerRpc(); yield return null;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Match did not start");
            hunter.GetComponent<HunterBotController>().enabled = false;
            var spot = FindOpenSpot(hunter.transform.position, out _);
            hunter.TeleportServer(spot + Vector3.up * .06f, 0); guest.TeleportServer(spot + new Vector3(0, .06f, 9f), 180);
            hunter.BabyOilCount.Value = 2; hunter.SelectHunterEquipmentServer(HunterEquipment.Throwable);
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            typeof(NetworkPlayerCharacter).GetField("_localCameraYaw", flags).SetValue(hunter, 0f);
            typeof(NetworkPlayerCharacter).GetField("_localCameraPitch", flags).SetValue(hunter, 13f);
            float settle = Time.realtimeSinceStartup + 1.2f; while (Time.realtimeSinceStartup < settle) yield return null;
            var preview = hunter.GetComponentInChildren<OilBottleAimPreview>();
            Assert.IsNotNull(preview, "Diddy's own view carries the bottle preview");
            Assert.IsTrue(preview.GetComponentInChildren<LineRenderer>().enabled, "The arc shows while the bottle is in hand");
            var cam = Camera.main; Assert.IsNotNull(cam);
            var rt = new RenderTexture(1600, 900, 24) { antiAliasing = 4 }; var previous = cam.targetTexture;
            cam.targetTexture = rt; cam.Render(); cam.targetTexture = previous; RenderTexture.active = rt;
            var png = new Texture2D(1600, 900, TextureFormat.RGB24, false); png.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); png.Apply();
            System.IO.Directory.CreateDirectory("Recordings/CombatPass_2026-10-20");
            System.IO.File.WriteAllBytes("Recordings/CombatPass_2026-10-20/bottle_arc_preview.png", png.EncodeToPNG());
            RenderTexture.active = null; Object.Destroy(rt); Object.Destroy(png);
        }
    }
}
#endif
