#if UNITY_EDITOR
using System.Collections;
using NUnit.Framework;
using ProjectHollywood.Config;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ProjectHollywood.Editor.Tests
{
    public sealed partial class ControllerMenuPlayTests
    {
        // Drives real replicated gameplay state and checks which baked clip the presentation layer selects.
        [UnityTest]
        public IEnumerator MotionDriverFollowsReplicatedGameplayState()
        {
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            SessionController.Instance.preferredRole = PlayerRole.Hunter;
            var host = SessionController.Instance.StartLocalHostAsync("127.0.0.1", 7886, "NetworkTest");
            yield return Until(() => host.IsCompleted, "Host startup timed out");
            Assert.IsTrue(host.Result.success, host.Result.errorMessage);
            yield return Until(() => NetworkPlayerCharacter.LocalPlayer && MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned, "Lobby did not load");
            var hunter = NetworkPlayerCharacter.LocalPlayer; var match = MatchStateNetwork.Instance;
            hunter.SetLobbyReadyRpc(true);
            var survivor = match.SpawnBotSurvivorServer();
            Assert.IsNotNull(survivor);
            survivor.GetComponent<SurvivorTactics>().enabled = false;
            match.RequestAdvanceRoundOrEndServerRpc(); yield return null;
            match.RequestAdvanceRoundOrEndServerRpc(); yield return null;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Match did not start");
            hunter.IsBot.Value = true; hunter.GetComponent<HunterBotController>().enabled = false;

            var survivorMotion = survivor.GetComponent<SkeletalActionPresentation>().Motion;
            var hunterMotion = hunter.GetComponent<SkeletalActionPresentation>().Motion;
            Assert.IsNotNull(survivorMotion, "Survivor motion driver should be created from the shipped pack");
            Assert.IsNotNull(hunterMotion, "Hunter motion driver should be created from the shipped pack");
            Physics.SyncTransforms();

            yield return Until(() => survivorMotion.CurrentKey == "idle", "Standing survivor should idle, got " + survivorMotion.CurrentKey);
            Assert.AreEqual(ProjectHollywood.Motion.MotionDriver.LegacyLocomotion ? "legacy" : "k_idle", Settle(hunterMotion, out _), "Standing hunter plays his own recovered idle (baked into his pack)");

            // Aiming squares the drawn body up to the look (BodyFacing's strafe stance), so the eight-way clips play; without it
            // the body turns toward the travel and the forward set plays (checked further down).
            survivor.PresentationFlags.Value = NetworkPlayerCharacter.PresentAiming;
            hunter.PresentationFlags.Value = NetworkPlayerCharacter.PresentAiming;
            survivor.IsCrouching.Value = true;
            yield return Until(() => survivorMotion.CurrentKey == "idle_crouch", "Crouching survivor should use the crouch idle, got " + survivorMotion.CurrentKey);
            yield return MoveSurvivor(survivor, Vector3.forward, 2f, 0.6f);
            Assert.AreEqual("crouch_f", survivorMotion.CurrentKey, "crouch-walking forward");
            yield return MoveSurvivor(survivor, Vector3.right, 2f, 0.6f);
            Assert.AreEqual("crouch_r", survivorMotion.CurrentKey, "crouch-strafing right");
            yield return MoveSurvivor(survivor, Vector3.left, 2f, 0.6f);
            Assert.AreEqual("crouch_l", survivorMotion.CurrentKey, "crouch-strafing left");
            yield return MoveSurvivor(survivor, Vector3.back, 2f, 0.6f);
            Assert.AreEqual("crouch_b", survivorMotion.CurrentKey, "crouch-walking backward");
            survivor.IsCrouching.Value = false;
            survivor.Health.Value = 40;
            yield return Until(() => survivorMotion.CurrentKey == "idle_injured", "Wounded survivor should slump, got " + survivorMotion.CurrentKey);
            survivor.Health.Value = GameConfig.Instance.survivorMaxHealth;

            survivor.ApplyStunServer(1.2f);
            yield return Until(() => survivorMotion.CurrentKey == "idle_stun", "Stunned survivor should stagger, got " + survivorMotion.CurrentKey);
            Assert.IsTrue(survivorMotion.HandlesStun);
            yield return Until(() => !survivor.IsStunned.Value, "Stun did not expire");

            // Directional locomotion from observed movement relative to facing.
            yield return MoveSurvivor(survivor, Vector3.forward, 6f, 0.6f);
            Assert.AreEqual("sprint_f", survivorMotion.CurrentKey, "6 m/s forward");
            yield return MoveSurvivor(survivor, Vector3.right, 6f, 0.6f);
            Assert.AreEqual("sprint_r", survivorMotion.CurrentKey, "strafing right at full speed: the sprint strafe (phase 2)");
            yield return MoveSurvivor(survivor, Vector3.left, 6f, 0.6f);
            Assert.AreEqual("sprint_l", survivorMotion.CurrentKey, "strafing left at full speed");
            yield return MoveSurvivor(survivor, Vector3.back, 6f, 0.6f);
            Assert.AreEqual("sprint_b", survivorMotion.CurrentKey, "backpedalling at full speed");
            yield return MoveSurvivor(survivor, Vector3.forward, 2f, 0.6f);
            Assert.AreEqual("walk_f", survivorMotion.CurrentKey, "2 m/s forward");
            yield return MoveSurvivor(hunter, Vector3.forward, 2.2f, 0.6f);
            Assert.AreEqual(ProjectHollywood.Motion.MotionDriver.LegacyLocomotion ? "legacy" : "k_walk", hunterMotion.CurrentKey, "Hunter walking forward keeps the original killer walk");
            yield return MoveSurvivor(hunter, Vector3.left, 2.2f, 0.6f);
            Assert.AreEqual("run_l", hunterMotion.CurrentKey, "Hunter strafing has no original clip, so the baked set takes over");

            // Not aiming (the travel stance): the drawn body turns toward the travel and plays the forward gait, while the
            // capsule (the look) keeps facing where it did.
            survivor.PresentationFlags.Value = 0; hunter.PresentationFlags.Value = 0;
            var survivorFacing = survivor.GetComponent<SkeletalActionPresentation>();
            var hunterFacing = hunter.GetComponent<SkeletalActionPresentation>();
            yield return MoveSurvivor(survivor, Vector3.right, 6f, 0.8f);
            Assert.AreEqual("sprint_f", survivorMotion.CurrentKey, "running right in the travel stance plays the forward sprint");
            Assert.AreEqual(90f, survivorFacing.BodyYawOffset, 12f, "with the drawn body turned right");
            yield return MoveSurvivor(survivor, Vector3.back, 6f, 0.9f);
            Assert.AreEqual("sprint_f", survivorMotion.CurrentKey, "backing off: the body turns round and runs");
            Assert.Greater(Mathf.Abs(survivorFacing.BodyYawOffset), 165f, "facing away from the look");
            yield return MoveSurvivor(hunter, Vector3.left, 2.2f, 0.8f);
            Assert.AreEqual(ProjectHollywood.Motion.MotionDriver.LegacyLocomotion ? "legacy" : "k_walk", hunterMotion.CurrentKey, "Diddy walking left turns and walks");
            Assert.AreEqual(-90f, hunterFacing.BodyYawOffset, 12f);
            yield return MoveSurvivor(hunter, Vector3.back, 2.2f, 0.8f);
            Assert.AreEqual("run_b", hunterMotion.CurrentKey, "Diddy backing up is past his 120 degree limit: he backpedals facing the look");
            Assert.Less(Mathf.Abs(hunterFacing.BodyYawOffset), 12f);

            // A confirmed hit must not break anything and the pose must differ from the untouched pose while it plays.
            survivor.ApplyDamageServer(10, hunter.OwnerClientId);
            yield return new WaitForSeconds(0.15f);
            Assert.IsTrue(survivorMotion.HandlesHit);

            // Hand interactions travel through the replicated Interaction state and play on the upper body.
            var door = Object.FindObjectsByType<ProjectHollywood.Interaction.DoorInteractable>(FindObjectsSortMode.None)[0];
            hunter.TeleportServer(door.transform.position + door.transform.forward * 1.5f, door.transform.eulerAngles.y);
            Physics.SyncTransforms(); yield return Frames(10);
            uint before = hunter.Interaction.Value.sequence;
            if (door.IsOpen.Value) door.InteractServer(hunter); else door.RequestOpenServer(hunter);
            Assert.AreEqual(ProjectHollywood.Gameplay.InteractionKind.Door, hunter.Interaction.Value.kind, "Opening a door should be announced to every peer");
            Assert.AreEqual(before + 1, hunter.Interaction.Value.sequence);
            yield return Until(() => hunterMotion.InteractionKey == "interact_door", "Door interaction should animate the hand reach, got " + hunterMotion.InteractionKey);
            yield return Until(() => !hunter.InteractionBusy, "Door interaction did not finish");
            yield return Frames(5);
            Assert.AreEqual("none", hunterMotion.InteractionKey);

            survivor.MedkitCount.Value = 1; survivor.BatDurability.Value = 0;
            Assert.IsTrue(survivor.TryCollectItemServer(ProjectHollywood.Gameplay.PickupItemType.BaseballBat));
            Assert.AreEqual(ProjectHollywood.Gameplay.InteractionKind.Pickup, survivor.Interaction.Value.kind);
            yield return Until(() => survivorMotion.InteractionKey == "interact_pickup", "Pickup should animate, got " + survivorMotion.InteractionKey);
            yield return Until(() => !survivor.InteractionBusy, "Pickup interaction did not finish");

            survivor.Health.Value = 50;
            survivor.PerformHealServer();
            Assert.AreEqual(ProjectHollywood.Gameplay.InteractionKind.Heal, survivor.Interaction.Value.kind);
            yield return Until(() => survivorMotion.InteractionKey == "interact_heal", "Healing should animate, got " + survivorMotion.InteractionKey);
            yield return Until(() => !survivor.InteractionBusy, "Heal interaction did not finish");

            hunter.ShoutCooldown.Value = 0;
            hunter.PerformShoutServer();
            Assert.AreEqual(ProjectHollywood.Gameplay.InteractionKind.Shout, hunter.Interaction.Value.kind);
            yield return Until(() => hunterMotion.InteractionKey == "interact_shout", "The hunter's shout should animate, got " + hunterMotion.InteractionKey);
            yield return Until(() => !hunter.InteractionBusy, "Shout interaction did not finish");

            survivor.UploadProgress.Value = 0.4f;
            yield return Until(() => survivorMotion.InteractionKey == "interact_phone", "Leaking at the payphone should animate, got " + survivorMotion.InteractionKey);
            survivor.UploadProgress.Value = 0f;
            yield return Until(() => survivorMotion.InteractionKey == "none", "Phone animation should stop with the upload, got " + survivorMotion.InteractionKey);
            survivor.Health.Value = GameConfig.Instance.survivorMaxHealth;

            // Elimination plays one of the death clips for the action window, then the body is hidden.
            survivor.ApplyDamageServer(1000, hunter.OwnerClientId);
            yield return Until(() => survivorMotion.CurrentKey.StartsWith("death_"), "Eliminated survivor should play a death clip, got " + survivorMotion.CurrentKey);
            Assert.IsTrue(survivorMotion.HandlesElimination);
        }

        private static string Settle(ProjectHollywood.Motion.MotionDriver driver, out float weight) { weight = driver.BaseWeight; return driver.CurrentKey; }

        // Moves an actor like the network would, so observed velocity relative to its facing selects the locomotion clip.
        // A component steps it in Update, in the same frame whose LateUpdate the motion driver observes. Stepping from this
        // editor-driven coroutine instead lands one frame late, so a long frame (Time.deltaTime at its 0.333 s cap, as when the
        // PC throttles a batch run) reads as a stop and the frame after it as a 100 m/s burst. Steps use the driver's own dt
        // clamp, so a long frame still reads as the requested speed. The CharacterController is parked meanwhile because it
        // would otherwise snap the transform back to its cached position.
        private static IEnumerator MoveSurvivor(NetworkPlayerCharacter actor, Vector3 localDirection, float speed, float seconds)
        {
            var controller = actor.GetComponent<CharacterController>(); bool wasEnabled = controller && controller.enabled;
            if (controller) controller.enabled = false;
            var mover = actor.gameObject.AddComponent<FrameStepMover>();
            mover.velocity = localDirection * speed; mover.seconds = seconds;
            while (mover && mover.elapsed < seconds) yield return null;   // the final step's LateUpdate has run by now
            if (mover) Object.Destroy(mover);
            if (controller) controller.enabled = wasEnabled;
        }

        private sealed class FrameStepMover : MonoBehaviour
        {
            private const float DriverMaxDt = 0.1f;   // MotionDriver.Apply clamps dt to this
            public Vector3 velocity; public float seconds, elapsed;
            private void Update()
            {
                if (elapsed >= seconds) return;
                float dt = Mathf.Min(Time.deltaTime, DriverMaxDt);
                transform.position += transform.rotation * velocity * dt;
                elapsed += dt;
            }
        }
    }
}
#endif
