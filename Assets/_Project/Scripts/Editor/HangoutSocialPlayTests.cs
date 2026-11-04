#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using ProjectHollywood.UI;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.Tests
{
    public sealed partial class ControllerMenuPlayTests
    {
        private static Vector3 SocialSpot(float x = 0f, float z = 0f) => new Vector3(600f + x, 20.54f, 600f + z);

        private static GameObject SocialFloor()
        {
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "Hangout social test floor";
            floor.transform.position = new Vector3(600f, 20f, 600f);
            floor.transform.localScale = new Vector3(32f, 1f, 32f);
            Physics.SyncTransforms();
            return floor;
        }

        private static void CheckHangoutMenuText()
        {
            Canvas.ForceUpdateCanvases();
            foreach (var text in GameObject.Find("PlayerMenuPanel").GetComponentsInChildren<Text>())
                if (!string.IsNullOrEmpty(text.text))
                    Assert.LessOrEqual(text.preferredHeight, text.rectTransform.rect.height + 1f, $"Menu text must fit: {text.text}");
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator HangoutSocialMenusWorkWithTouch()
        {
            TouchControls.EditorForce = true;
            try { yield return HangoutMeetUpMenuFollowsFriendsAndWarpsToTheOneChosen(); }
            finally { TouchControls.EditorForce = false; TouchControls.Reset(); }
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator HangoutMeetUpMenuFollowsFriendsAndWarpsToTheOneChosen()
        {
            yield return StartHangoutForTest(18819);
            var match = MatchStateNetwork.Instance;
            var local = NetworkPlayerCharacter.LocalPlayer;
            var floor = SocialFloor();
            try
            {
                local.TeleportServer(SocialSpot(0f, -7f), 0f);
                PlayerMenuUI.Instance.OpenPause();
                GameObject.Find("HangoutButton").GetComponent<Button>().onClick.Invoke();
                GameObject.Find("HangoutChillButton").GetComponent<Button>().onClick.Invoke();
                yield return Until(() => local.HangoutChill.Value, "the owner's chill button never reached the host", 4);
                yield return WaitGame(.35f);
                CheckHangoutMenuText();
                string suffix = PhoneHudLayout.Compact ? "_phone" : "";
                if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null) CaptureMenu("hangout_social_hub" + suffix);
                GameObject.Find("WarpToFriendButton").GetComponent<Button>().onClick.Invoke();
                Assert.IsTrue(GameObject.Find("PlayerMenuPanel").GetComponentsInChildren<Text>().Any(t => t.text.Contains("Nobody else")));

                var first = match.SpawnBotSurvivorServer();
                var chosen = match.SpawnBotSurvivorServer();
                Assert.IsNotNull(first); Assert.IsNotNull(chosen);
                Still(first); Still(chosen);
                first.PlayerNameNet.Value = "KAI"; chosen.PlayerNameNet.Value = "MAYA";
                first.TeleportServer(SocialSpot(-6f, 3f), 0f);
                chosen.TeleportServer(SocialSpot(5f, 3f), 37f);
                chosen.SetHangoutChillServer(true);
                yield return Until(() => GameObject.Find("HangoutFriendButton1") != null &&
                    GameObject.Find("HangoutFriendButton1").GetComponentInChildren<Text>().text.Contains("MAYA"), "the open friend picker never noticed arrivals", 5);
                CheckHangoutMenuText();
                StringAssert.Contains("CHILLING", GameObject.Find("HangoutFriendButton1").GetComponentInChildren<Text>().text);
                if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null) CaptureMenu("hangout_friend_picker" + suffix);

                // Availability updates without rebuilding the page or stealing controller focus.
                chosen.IsHidden.Value = true;
                yield return Until(() => !GameObject.Find("HangoutFriendButton1").GetComponent<Button>().interactable, "a hidden friend remained warpable", 4);
                chosen.IsHidden.Value = false;
                yield return Until(() => GameObject.Find("HangoutFriendButton1").GetComponent<Button>().interactable, "the returning friend stayed disabled", 4);
                GameObject.Find("HangoutFriendButton1").GetComponent<Button>().onClick.Invoke();
                yield return Until(() => !PlayerMenuUI.IsOpen && Vector3.Distance(local.transform.position, chosen.transform.position) < 2f,
                    "choosing Maya did not bring the owner to Maya", 5);
                Assert.Greater(Vector3.Distance(local.transform.position, first.transform.position), 6f);
                Assert.Greater(Vector3.Distance(local.transform.position, chosen.transform.position), 1f, "guests need separate standing room");
                Assert.IsTrue(local.HangoutChill.Value, "meeting up preserves your chill setting");

                // Departure changes the existing list too.
                PlayerMenuUI.Instance.OpenPause();
                GameObject.Find("HangoutButton").GetComponent<Button>().onClick.Invoke();
                GameObject.Find("WarpToFriendButton").GetComponent<Button>().onClick.Invoke();
                first.NetworkObject.Despawn(true);
                yield return Until(() => GameObject.Find("HangoutFriendButton1") == null &&
                    GameObject.Find("HangoutFriendButton0").GetComponentInChildren<Text>().text.Contains("MAYA"), "the departing friend stayed in the picker", 5);
                PlayerMenuUI.Instance.Close();
            }
            finally { Object.Destroy(floor); }
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator HangoutWarpsRequireClearFloorAndRespawnReleasesYourCar()
        {
            yield return StartHangoutForTest(18820);
            var match = MatchStateNetwork.Instance;
            var local = NetworkPlayerCharacter.LocalPlayer;
            var friend = match.SpawnBotSurvivorServer();
            Assert.IsNotNull(friend); Still(friend);
            var floor = SocialFloor();
            var obstacles = new GameObject("Warp test blockers");
            try
            {
                local.TeleportServer(SocialSpot(0f, -7f), 0f);
                friend.TeleportServer(SocialSpot(), 37f);
                yield return WaitGame(.2f);
                Assert.IsTrue(local.TryFindHangoutWarpSpot(friend, out var clear));
                Assert.Less(Vector3.Distance(clear, HangoutRules.WarpSpot(friend.transform.position, 37f, 0)), .1f, "behind the rotated friend is tried first");
                for (int i = 0; i < HangoutRules.WarpAttempts; i++)
                {
                    var block = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    block.transform.SetParent(obstacles.transform);
                    block.transform.position = HangoutRules.WarpSpot(friend.transform.position, 37f, i) + Vector3.up;
                    block.transform.localScale = new Vector3(1f, 2f, 1f);
                }
                Physics.SyncTransforms();
                Assert.IsFalse(local.TryFindHangoutWarpSpot(friend, out _));
                Vector3 before = local.transform.position;
                Assert.IsNull(local.WarpToFriendServer(friend.SessionClientId));
                Assert.Less(Vector3.Distance(before, local.transform.position), .001f, "blocked warps leave you where you were");
                Object.Destroy(obstacles);
                yield return null;
                // There is ground under the friend but no ground beside them: never warp over a ledge.
                floor.transform.localScale = new Vector3(.8f, 1f, .8f);
                Physics.SyncTransforms();
                Assert.IsFalse(local.TryFindHangoutWarpSpot(friend, out _));
                floor.transform.localScale = new Vector3(32f, 1f, 32f);
                Physics.SyncTransforms();
                yield return WaitGame(HangoutRules.TeleportCooldown + .1f);
                Assert.IsNull(local.WarpToFriendServer(1234567), "stale or invented guest IDs are refused");

                // BACK TO SPAWN removes the seat immediately; it can't drag the guest back into the car next tick.
                var car = HangoutVehicles.SpawnServer(0, SocialSpot(8f, 0f), 0f);
                Assert.IsNotNull(car);
                yield return WaitGame(.6f);
                local.TeleportServer(car.transform.position - car.transform.right * 2.3f, 90f);
                yield return WaitGame(.2f);
                Assert.IsTrue(car.TryEnterServer(local));
                local.SetHangoutChillServer(true);
                yield return WaitGame(HangoutRules.TeleportCooldown + .1f);
                local.RequestHangoutRespawnRpc();
                Assert.AreEqual(-1, car.SeatOf(local));
                Assert.IsFalse(local.IsRidingVehicle || local.IsHidden.Value);
                Assert.IsTrue(local.HangoutChill.Value, "respawning keeps the guest's preference");

                match.StartMatchFromHangoutServer();
                Assert.IsFalse(local.HangoutChill.Value, "a real match clears hangout protection");
                Assert.IsFalse(local.SetHangoutChillServer(true));
                Assert.IsNull(local.WarpToFriendServer(friend.SessionClientId));
                match.Phase.Value = MatchPhase.Results;
                yield return WaitGame(HangoutRules.TeleportCooldown + .1f);
                Assert.IsTrue(local.PerformEmoteServer(EmoteId.Clap));
                var action = local.BodyAction.Value;
                local.RequestHangoutRespawnRpc();
                Assert.AreEqual(action.sequence, local.BodyAction.Value.sequence, "a hangout-only RPC cannot cancel a real match's actions");
            }
            finally { Object.Destroy(obstacles); Object.Destroy(floor); }
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator HangoutChillModeStopsGunsSlapsAndCarPranksInBothDirections()
        {
            yield return StartHangoutForTest(18821);
            var local = NetworkPlayerCharacter.LocalPlayer;
            var friend = MatchStateNetwork.Instance.SpawnBotSurvivorServer();
            Assert.IsNotNull(friend); Still(friend);
            var floor = SocialFloor();
            try
            {
                local.TeleportServer(SocialSpot(0f, -4f), 0f);
                friend.TeleportServer(SocialSpot(), 180f);
                Assert.IsTrue(local.SelectHangoutGunServer((int)HangoutGun.Shotgun));
                yield return WaitGame(.2f);
                int health = friend.Health.Value;
                foreach (bool actorChilling in new[] { false, true })
                {
                    local.SetHangoutChillServer(actorChilling);
                    friend.SetHangoutChillServer(!actorChilling);
                    double hitBefore = friend.HitReactionAt.Value;
                    Assert.IsTrue(local.PerformHangoutShotServer(friend.transform.position + Vector3.up * 1.1f), "chill guests can still fire at scenery");
                    yield return WaitGame(.9f);
                    Assert.AreEqual(hitBefore, friend.HitReactionAt.Value, "either chill setting stops bullet flinches and shoves");
                    Assert.IsFalse(friend.IsKnockedDown);
                    Assert.AreEqual(health, friend.Health.Value);
                    local.SelectHangoutGunServer((int)HangoutGun.Fists);
                    friend.TeleportServer(local.transform.position + local.transform.forward * 1.1f, 180f);
                    yield return WaitGame(.1f);
                    local.PerformPrimaryAttackServer();
                    yield return WaitGame(.8f);
                    Assert.IsFalse(friend.IsKnockedDown, "either chill setting stops slaps");
                    friend.TeleportServer(SocialSpot(), 180f);
                    local.SelectHangoutGunServer((int)HangoutGun.Shotgun);
                }

                // The real bumper sweep obeys both the driver's and the pedestrian's preference.
                var car = HangoutVehicles.SpawnServer(0, SocialSpot(7f, 0f), 0f);
                Assert.IsNotNull(car);
                yield return WaitGame(.6f);
                local.TeleportServer(car.transform.position - car.transform.right * 2.3f, 90f);
                yield return WaitGame(.2f);
                Assert.IsTrue(car.TryEnterServer(local));
                var ram = typeof(HangoutVehicle).GetMethod("Ram", BindingFlags.Instance | BindingFlags.NonPublic);
                var speed = typeof(HangoutVehicle).GetField("_speed", BindingFlags.Instance | BindingFlags.NonPublic);
                foreach (bool actorChilling in new[] { false, true })
                {
                    local.SetHangoutChillServer(actorChilling);
                    friend.SetHangoutChillServer(!actorChilling);
                    friend.TeleportServer(car.transform.position + car.transform.forward * (car.Info.size.z * .5f + .3f), 180f);
                    Physics.SyncTransforms();
                    speed.SetValue(car, 10f); ram.Invoke(car, null);
                    Assert.IsFalse(friend.IsKnockedDown, "either chill setting stops the bumper launch");
                }
                local.SetHangoutChillServer(false); friend.SetHangoutChillServer(false);
                speed.SetValue(car, 10f); ram.Invoke(car, null);
                Assert.IsTrue(friend.IsKnockedDown, "the identical bumper sweep works once both guests opt in");
                Assert.AreEqual(health, friend.Health.Value);
                car.ExitServer(local, true);
                yield return Until(() => !friend.IsKnockedDown, "friend never got back up", 12);

                local.TeleportServer(SocialSpot(0f, -4f), 0f);
                friend.TeleportServer(SocialSpot(), 180f);
                yield return WaitGame(.3f);
                Assert.IsTrue(local.PerformHangoutShotServer(friend.transform.position + Vector3.up * 1.1f));
                yield return Until(() => friend.IsKnockedDown, "pranks didn't resume after both guests turned chill off", 4);
            }
            finally { Object.Destroy(floor); }
        }
    }
}
#endif
