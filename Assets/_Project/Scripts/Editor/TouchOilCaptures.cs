#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using ProjectHollywood.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ProjectHollywood.Editor.Tests
{
    // Review shots (opt in) of Diddy's touch controls: the OIL GUN and TRAP buttons, the oil gun's lock bracket, and the
    // camera following the locked guest after a shot. Touch controls are forced on in the editor (TouchControls.EditorForce).
    // Written to Recordings/AaaReview_<date>/ like the other review shots (set AAA_REVIEW_FOLDER).
    public sealed partial class ControllerMenuPlayTests
    {
        [UnityTest, Explicit, Timeout(900000)]
        public IEnumerator TouchOilGunShots()
        {
            TouchControls.EditorForce = true;
            try
            {
                GameplayHudUI.SetGameplayHudVisible(true);
                SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
                var start = SessionController.Instance.StartSoloAsync("DetroitNeighborhood", SoloRole.Hunter, SoloDifficulty.Normal, 3, 18795);
                yield return Until(() => start.IsCompleted, "Solo host did not start");
                Assert.IsTrue(start.Result.success, start.Result.errorMessage);
                yield return Until(() => MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned && NetworkPlayerCharacter.LocalPlayer, "Solo scene did not load", 240);
                var match = MatchStateNetwork.Instance;
                yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Solo match did not start", 150);
                var me = NetworkPlayerCharacter.LocalPlayer;
                Assert.AreEqual(PlayerRole.Hunter, me.Role.Value);
                Assert.IsTrue(me.GetComponentInChildren<TouchControlsHud>(), "the touch controls were not built");

                var guests = Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None).Where(c => c.Role.Value == PlayerRole.Survivor).ToList();
                foreach (var guest in guests)
                {
                    if (guest.TryGetComponent(out SurvivorTactics tactics)) tactics.enabled = false;
                    if (guest.TryGetComponent(out SurvivorBotController bot)) bot.enabled = false;
                    guest.TeleportServer(new Vector3(-200f, -50f, -200f), 0f);
                }
                Vector3 street = FloorAt(new Vector3(-4f, 0f, -2f));
                me.TeleportServer(street, 0f); yield return GameFrames(3);
                Aim(me, 0f, 8f); yield return GameSeconds(1.5f);
                yield return Shot("touch_01_diddy_controls");

                // A guest ahead and a little to the right: the lock bracket goes round them.
                var target = guests[0];
                Vector3 ahead = FloorAt(street + new Vector3(2.2f, 0f, 8f));
                target.TeleportServer(ahead, 180f); yield return GameFrames(3);
                Aim(me, 0f, 8f); yield return GameSeconds(1f);
                Assert.AreEqual(target, me.TouchOilTarget(), "the oil gun did not lock onto the guest in front");
                yield return Shot("touch_02_oil_lock");

                // Tap OIL GUN: the shot goes to them and the camera swings round and holds on them.
                TouchControls.Press(TouchButton.OilGun);
                yield return GameSeconds(.35f);
                Assert.AreEqual(target, me.LockOnTarget, "the camera did not lock onto the guest that was shot");
                yield return Shot("touch_03_fired_camera_locked");
                // They run off to the side; the camera follows.
                target.TeleportServer(FloorAt(street + new Vector3(7f, 0f, 6f)), 180f);
                yield return GameSeconds(.8f);
                yield return Shot("touch_04_camera_follows");
                // MORE open: the ability tray and the rest of his buttons.
                PhoneHudLayout.ActionsExpanded = true; yield return GameSeconds(.4f);
                yield return Shot("touch_05_more_open");
                PhoneHudLayout.ActionsExpanded = false;

                // A controller plugged in: no on-screen buttons and the PC match HUD; unplugged, the touch layout is back.
                var pad = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Gamepad>();
                try
                {
                    yield return GameSeconds(.6f);
                    Assert.IsTrue(GameControls.UsingController, "plugging a controller in did not hand it the game");
                    Assert.IsFalse(PhoneHudLayout.MatchHud, "the match HUD stayed in its touch layout");
                    Assert.IsNull(me.TouchOilTarget(), "a controller aims with the crosshair, like the PC");
                    var oilButton = me.GetComponentsInChildren<RectTransform>(true).FirstOrDefault(r => r.name == "OIL GUN button");
                    Assert.IsTrue(oilButton != null && !oilButton.gameObject.activeInHierarchy, "the touch buttons are still on screen");
                    yield return Shot("touch_06_controller_pc_hud");
                }
                finally { UnityEngine.InputSystem.InputSystem.RemoveDevice(pad); }
                yield return GameSeconds(.4f);
                // With another controller still connected (this PC may have one) the game rightly stays with it.
                if (UnityEngine.InputSystem.Gamepad.all.Count == 0)
                    Assert.IsTrue(PhoneHudLayout.MatchHud, "unplugging the controller did not bring the touch layout back");
                Debug.Log($"[AaaReview] touch oil: lock={me.LockOnActive} target={me.LockOnTarget?.name} yaw={me.transform.eulerAngles.y:F0}");
            }
            finally { TouchControls.EditorForce = false; }
        }
    }
}
#endif
