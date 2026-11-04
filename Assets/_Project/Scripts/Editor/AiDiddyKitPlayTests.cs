#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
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
        // AI Diddy's kit in a hosted match (BotKitRules), each with only that power: a guest out at 10 m gets the wide spray
        // and is pulled in; a guest walking off while he's slowed, the oil gun empty, gets a baby-oil bottle lobbed on them
        // and is oiled; a guest stood 4.5 m straight ahead gets the oil rush and is floored. The brain is the real one, run
        // as a bot; it is switched off between the cases so the follow-up swings don't end the guest.
        [UnityTest, Timeout(600000)]
        public IEnumerator AiDiddyUsesHisBottleRushAndSpray()
        {
            var log = new List<string>();
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor; SessionController.Instance.preferredRole = PlayerRole.Hunter;
            var host = SessionController.Instance.StartLocalHostAsync("127.0.0.1", 7972, "NetworkTest");
            yield return Until(() => host.IsCompleted, "Host startup timed out"); Assert.IsTrue(host.Result.success, host.Result.errorMessage);
            yield return Until(() => NetworkPlayerCharacter.LocalPlayer && MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned, "Lobby did not load");
            var hunter = NetworkPlayerCharacter.LocalPlayer; var match = MatchStateNetwork.Instance; hunter.SetLobbyReadyRpc(true);
            var guest = match.SpawnBotSurvivorServer(); guest.GetComponent<SurvivorTactics>().enabled = false;
            match.RequestAdvanceRoundOrEndServerRpc(); yield return null; match.RequestAdvanceRoundOrEndServerRpc(); yield return null;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Match did not start");
            var brain = hunter.GetComponent<HunterBotController>();
            brain.enabled = false; hunter.IsBot.Value = true;
            var spot = FindOpenSpot(hunter.transform.position, out float half);
            Assert.GreaterOrEqual(half, 4.5f, "an open floor for the kit");
            int maxHealth = guest.Health.Value;

            // Diddy at the back of the open floor facing +z, the guest ahead of him; only this power, a full tank.
            IEnumerator Place(float ahead, DiddyPower powers)
            {
                brain.enabled = false;
                yield return Until(() => !hunter.ActionBusy && !guest.IsOilSliding.Value && !guest.IsKnockedDown && hunter.OilRushRemaining.Value <= 0f, "The last move did not finish", 8);
                Vector3 back = spot + Vector3.back * 4f;
                hunter.TeleportServer(back + Vector3.up * .06f, 0f); guest.TeleportServer(back + Vector3.forward * ahead + Vector3.up * .06f, 0f);
                hunter.SetBotInputServer(Vector2.zero, 0f, false); guest.SetBotInputServer(Vector2.zero, 0f, false); guest.SetCrouchServer(false);
                hunter.DiddyPowers.Value = powers; hunter.OilGunPressure.Value = 6; hunter.OilFireCooldown.Value = 0f; hunter.OilSprayCooldown.Value = 0f;
                // No shout: it shakes the guest to a crawl and changes every distance below.
                hunter.TimeSlowRemaining.Value = 0f; hunter.ShoutCooldown.Value = 120f;
                guest.Health.Value = maxHealth; guest.IsOilSlowed.Value = false; guest.OilSlowRemaining.Value = 0f;
                // Each case is its own moment: clear the pause between kit moves (BotTuning.hunterKitRest) and the one
                // between oil-gun shots (hunterOilRest: the stream case's shot otherwise holds the spray case back).
                typeof(HunterBotController).GetField("_kitAt", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(brain, -100f);
                typeof(HunterBotController).GetField("_streamAt", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(brain, -100f);
                // ...and the guest's moment of immunity after the last pull (OilArsenalRules.SlideImmunity).
                typeof(NetworkPlayerCharacter).GetField("_oilImmunity", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(guest, 0f);
                Physics.SyncTransforms(); yield return null;
                brain.enabled = true;
            }

            // ---- The plain stream at a guest well off his aim: he turns, fires and pulls them in. (Tested along his facing, the
            // line was only ever clear with the guest dead ahead, and he hardly fired at all.)
            yield return Place(8f, DiddyPower.None);
            brain.enabled = false;
            guest.TeleportServer(spot + Vector3.back * 4f + Quaternion.Euler(0f, 35f, 0f) * Vector3.forward * 7f + Vector3.up * .06f, 0f);
            Physics.SyncTransforms(); yield return null;
            int streamsWere = brain.Streams;
            brain.enabled = true;
            yield return Until(() => brain.Streams > streamsWere, "He never fired on a guest 35 degrees off his aim", 6);
            brain.enabled = false;
            yield return Until(() => guest.IsOilSliding.Value, "The stream didn't pull the guest in", 2);
            log.Add($"stream 35 degrees off aim: pulled in (pressure left {hunter.OilGunPressure.Value})");

            // ---- The wide spray at 10 m (a single stream would likely miss that far out): the guest is pulled in.
            yield return Place(10f, DiddyPower.Spray);
            yield return Until(() => brain.Sprays > 0, "He never fanned the spray at a guest 10 m out", 6);
            brain.enabled = false;
            yield return Until(() => guest.IsOilSliding.Value, "The spray didn't pull the guest in", 2);
            log.Add($"spray at 10 m: pulled in (pressure left {hunter.OilGunPressure.Value})");

            // ---- The bottle: he's slowed (a time gun) and the gun's empty, the guest is creeping away. It lands on them.
            yield return Place(7f, DiddyPower.None);
            hunter.OilGunPressure.Value = 0; hunter.BabyOilCount.Value = 1; hunter.TimeSlowRemaining.Value = 30f;
            guest.SetCrouchServer(true); guest.SetBotInputServer(Vector2.up, 0f, false);
            yield return Until(() => brain.BottlesThrown > 0, "He never lobbed the bottle at a guest getting away", 6);
            float thrownAt = Time.time; Vector3 guestAtThrow = guest.transform.position;
            yield return Until(() => guest.IsOilSlowed.Value, "The bottle didn't land on the guest", 3);
            brain.enabled = false; guest.SetBotInputServer(Vector2.zero, 0f, false);
            Assert.AreEqual(0, hunter.BabyOilCount.Value, "the bottle was spent");
            log.Add($"bottle: thrown {Vector3.Distance(hunter.transform.position, guestAtThrow):F1} m out, guest oiled {Time.time - thrownAt:F2} s later");

            // ---- The rush on a guest stood 4.5 m straight ahead: out of a swing, inside the charge. Floored.
            yield return Place(4.5f, DiddyPower.Rush);
            yield return Until(() => brain.Rushes > 0, "He never rushed a guest stood 4.5 m ahead", 6);
            yield return Until(() => guest.IsKnockedDown, "The rush didn't floor the guest", 2);
            brain.enabled = false;
            log.Add($"rush at 4.5 m: floored");

            Directory.CreateDirectory(MechanicsReport);
            File.WriteAllLines(MechanicsReport + "/play_ai_diddy_kit.txt", log);
        }
    }
}
#endif
