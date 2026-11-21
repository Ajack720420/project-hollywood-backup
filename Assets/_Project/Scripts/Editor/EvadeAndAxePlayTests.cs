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
        // The evade and the axe together in a hosted match (EvadeRules, MeleeAssistRules): the swing picks a guest standing
        // off to the side and lunges onto them, stopping short of a collision; a dodge started into the swing passes through
        // it (no damage, stamina back); the stick picks the dodge relative to the camera (back is a roll away); a press made
        // mid-roll is kept and goes at the recovery; and pushing the stick runs out of a recovery early.
        [UnityTest, Timeout(600000)]
        public IEnumerator AxeAimAssistLandsAndADodgeThroughTheSwingEvadesIt()
        {
            var log = new List<string>();
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor; SessionController.Instance.preferredRole = PlayerRole.Hunter;
            var host = SessionController.Instance.StartLocalHostAsync("127.0.0.1", 7958, "NetworkTest");
            yield return Until(() => host.IsCompleted, "Host startup timed out"); Assert.IsTrue(host.Result.success, host.Result.errorMessage);
            yield return Until(() => NetworkPlayerCharacter.LocalPlayer && MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned, "Lobby did not load");
            var hunter = NetworkPlayerCharacter.LocalPlayer; var match = MatchStateNetwork.Instance; hunter.SetLobbyReadyRpc(true);
            var guest = match.SpawnBotSurvivorServer(); guest.GetComponent<SurvivorTactics>().enabled = false;
            match.RequestAdvanceRoundOrEndServerRpc(); yield return null; match.RequestAdvanceRoundOrEndServerRpc(); yield return null;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Match did not start");
            hunter.IsBot.Value = true; hunter.GetComponent<HunterBotController>().enabled = false;
            var spot = FindOpenSpot(hunter.transform.position, out float half);
            Assert.GreaterOrEqual(half, 4.5f, "an open floor for the swings and the dodges");
            int maxHealth = guest.Health.Value;
            var meleeCooldown = typeof(NetworkPlayerCharacter).GetField("_meleeCooldownTimer", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            Assert.IsNotNull(meleeCooldown, "NetworkPlayerCharacter._meleeCooldownTimer");

            IEnumerator Place(Vector3 guestOffset, float guestYaw)
            {
                yield return Until(() => !hunter.ActionBusy && !guest.IsDodging && !guest.IsKnockedDown && !guest.IsLaunchProtected, "The last swing or dodge did not finish", 8);
                yield return WaitGameSeconds(.25f);   // the axe's cooldown outlasts the swing by a hair
                // It counts down in game frame time and the swing ends on network time, so after a hitch it can still be running.
                yield return Until(() => (float)meleeCooldown.GetValue(hunter) <= 0f, "The axe's cooldown did not run out", 3);
                hunter.TeleportServer(spot + Vector3.up * .06f, 0); guest.TeleportServer(spot + guestOffset + Vector3.up * .06f, guestYaw);
                // A bot's input carries its travel allowance: unlimited and still, so only the lunge or the dodge moves them.
                hunter.SetBotInputServer(Vector2.zero, 0, false); guest.SetBotInputServer(Vector2.zero, guestYaw, false);
                guest.Health.Value = maxHealth;
                Physics.SyncTransforms(); yield return null;
                yield return Until(() => guest.StaminaPercent.Value >= 99, "Stamina did not refill", 10);
            }
            float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));

            // ---- Aim assist: 40 degrees off to the side and 2.8 m out. The old straight lunge carried the axe past them.
            yield return Place(Quaternion.Euler(0, 40, 0) * Vector3.forward * 2.8f, 180);
            double hitBefore = guest.HitReactionAt.Value;
            hunter.PerformPrimaryAttackServer();
            Assert.IsTrue(hunter.ActionBusy && hunter.ActionState.Value.kind == CharacterAction.Axe, "the swing started");
            Assert.AreEqual(guest.NetworkObjectId, hunter.ActionState.Value.target, "the swing went for the guest off to the side");
            float closest = float.MaxValue;
            string swingClip = "none";
            var hunterMotion = hunter.GetComponent<SkeletalActionPresentation>()?.Motion;
            while (hunter.ActionBusy && hunter.ActionElapsed < CombatTimeline.AxeContact)
            {
                closest = Mathf.Min(closest, Flat(hunter.transform.position, guest.transform.position));
                if (hunterMotion != null && hunterMotion.ActionLayerKey != "none") swingClip = hunterMotion.ActionLayerKey;
                yield return null;
            }
            if (hunterMotion != null && !ProjectHollywood.Motion.MotionDriver.LegacyLocomotion)
                Assert.AreEqual("k_axe", swingClip, "Diddy's swing is his own recovered clip, played from his pack by the motion driver");
            yield return Until(() => guest.HitReactionAt.Value > hitBefore || !hunter.ActionBusy, "The swing did not finish", 3);
            Assert.Greater(guest.HitReactionAt.Value, hitBefore, "the axe found the guest off-centre");
            Assert.Greater(closest, MeleeAssistRules.StrikeDistance - .25f, "the lunge stopped short of running into them");
            log.Add($"aim assist: hit a guest 40 deg off at 2.8 m; closest approach during the lunge {closest:F2} m");

            // ---- Nobody in front: a plain swing, no target.
            yield return Place(new Vector3(0, 0, -4f), 0);
            hunter.PerformPrimaryAttackServer();
            Assert.AreEqual(0UL, hunter.ActionState.Value.target, "nobody behind him is picked");

            // ---- A dodge started into the swing passes through it.
            yield return Place(new Vector3(0, 0, 1.4f), 180);
            int hp = guest.Health.Value; hitBefore = guest.HitReactionAt.Value;
            hunter.PerformPrimaryAttackServer();
            Assert.IsTrue(hunter.ActionBusy && hunter.ActionState.Value.kind == CharacterAction.Axe, "the swing started");
            yield return Until(() => hunter.ActionElapsed >= .12f, "The wind-up did not start", 2);
            Assert.IsTrue(guest.PerformDodgeServer(DodgeDirection.Left), "the guest dodges into the swing");
            yield return Until(() => !hunter.ActionBusy, "The swing did not finish", 3);
            Assert.AreEqual(hp, guest.Health.Value, "the blade went through the dodge");
            Assert.AreEqual(hitBefore, guest.HitReactionAt.Value, "no hit at all");
            Assert.IsTrue(guest.HasEvadedSwing(hunter), "it counted as dodging the swing, not as being out of reach");
            Assert.GreaterOrEqual(guest.StaminaPercent.Value, 80, "a dodged swing gives stamina back");
            log.Add($"dodge through the swing: no damage, stamina {guest.StaminaPercent.Value}%");

            // ---- The same swing on a guest who doesn't dodge lands.
            yield return Place(new Vector3(0, 0, 1.4f), 180);
            hitBefore = guest.HitReactionAt.Value;
            hunter.PerformPrimaryAttackServer();
            yield return Until(() => guest.HitReactionAt.Value > hitBefore || !hunter.ActionBusy, "The swing did not finish", 3);
            Assert.Greater(guest.HitReactionAt.Value, hitBefore, "standing still, the guest is hit");

            // ---- The stick picks the dodge relative to the camera: back is a roll away, the body turning into it.
            yield return Place(new Vector3(0, 0, 7f), 0);
            Vector3 start = guest.transform.position;
            Assert.IsTrue(guest.PerformDodgeServer(new Vector2(0, -1), 0f));
            Assert.AreEqual((byte)DodgeDirection.Forward, guest.BodyAction.Value.variant, "stick back is the roll");
            Assert.AreEqual(0f, Mathf.DeltaAngle(guest.transform.eulerAngles.y, 180f), 1f, "the body turned to roll away");
            yield return UntilKey(() => DriverOf(guest).CurrentKey, "dodge_forward", "the roll plays", 2);
            // A press just before the roll's recovery is kept and goes the moment the recovery starts.
            uint roll = guest.BodyAction.Value.sequence;
            yield return Until(() => guest.BodyActionElapsed >= EvadeRules.Roll.cancelSeconds - EvadeRules.BufferSeconds * .6f, "The roll did not get near its recovery", 2);
            float pressedAt = Time.time;
            guest.RequestDodgeServer(new Vector2(1, 0), 0f, double.NaN);
            Assert.AreEqual(roll, guest.BodyAction.Value.sequence, "not while the roll is committed");
            yield return Until(() => guest.BodyAction.Value.sequence != roll, "The kept press never went", 2);
            float chained = Time.time - pressedAt;
            Assert.AreEqual((byte)DodgeDirection.Right, guest.BodyAction.Value.variant);
            Assert.Greater(Vector3.Dot(guest.transform.position - start, Vector3.back), 2.5f, "the roll covered ground backwards");
            Assert.Less(chained, EvadeRules.BufferSeconds, "it went at the recovery, not after the whole roll");
            // Pushing the stick runs out of the side evade's recovery into a run.
            float sideAt = Time.time;
            yield return Until(() => guest.BodyActionElapsed >= EvadeRules.Side.cancelSeconds, "The side evade did not reach its recovery", 2);
            guest.SetBotInputServer(Vector2.up, 0f, false);
            yield return Until(() => !guest.IsDodging, "Moving did not end the recovery", 1);
            Assert.Less(Time.time - sideAt, EvadeRules.Side.seconds, "before the clip ran out");
            guest.SetBotInputServer(Vector2.zero, 0f, false);
            log.Add($"back roll then a kept side evade {chained:F2} s after the press; moving ended the side evade after {Time.time - sideAt:F2} s");

            Directory.CreateDirectory(MechanicsReport);
            File.WriteAllLines(MechanicsReport + "/play_evade_and_axe.txt", log);
        }
    }
}
#endif
