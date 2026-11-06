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

        // PARTY GAMES: tag starts from the menu without chilling guests, IT's real slap passes it on (never straight back),
        // IT chilling out ends a two-player game, the host's GATHER brings free guests (not chilling ones) into a ring
        // around them, BRING BACK THE CARS respawns the set, and a real match clears tag.
        [UnityTest, Timeout(300000)]
        public IEnumerator HangoutTagAndHostToolsWorkFromThePartyGamesMenu()
        {
            yield return StartHangoutForTest(18822);
            var match = MatchStateNetwork.Instance;
            var local = NetworkPlayerCharacter.LocalPlayer;
            var friend = match.SpawnBotSurvivorServer();
            var chiller = match.SpawnBotSurvivorServer();
            Assert.IsNotNull(friend); Assert.IsNotNull(chiller);
            Still(friend); Still(chiller);
            var floor = SocialFloor();
            try
            {
                local.TeleportServer(SocialSpot(0f, -4f), 0f);
                friend.TeleportServer(SocialSpot(), 180f);
                chiller.TeleportServer(SocialSpot(9f, 9f), 0f);
                Assert.IsTrue(chiller.SetHangoutChillServer(true));
                local.SelectHangoutGunServer((int)HangoutGun.Fists);

                PlayerMenuUI.Instance.OpenPause();
                GameObject.Find("HangoutButton").GetComponent<Button>().onClick.Invoke();
                GameObject.Find("HangoutGamesButton").GetComponent<Button>().onClick.Invoke();
                yield return WaitGame(.35f);
                CheckHangoutMenuText();
                if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                    CaptureMenu("hangout_party_games" + (PhoneHudLayout.Compact ? "_phone" : ""));
                var tagButton = GameObject.Find("HangoutTagButton").GetComponent<Button>();
                Assert.IsTrue(tagButton.interactable, "two guests out of chill mode can play");
                tagButton.onClick.Invoke();
                yield return Until(() => match.HangoutTagRunning, "START A GAME OF TAG never started tag on the host", 4);
                Assert.IsFalse(PlayerMenuUI.IsOpen, "starting tag sends you back to the game");
                Assert.AreNotEqual(chiller.SessionClientId, match.HangoutTagIt.Value, "chilling guests sit tag out");
                Assert.AreEqual(HangoutRules.TagSeconds, match.HangoutTagLeft.Value, .5f);
                Assert.IsFalse(match.StartHangoutTagServer(local), "one game at a time");

                // Make the owner IT, then land a real slap: the friend is IT now and can't tag straight back.
                match.HangoutTagIt.Value = local.SessionClientId;
                friend.TeleportServer(local.transform.position + local.transform.forward * 1.1f, 180f);
                yield return WaitGame(.1f);
                local.PerformPrimaryAttackServer();
                yield return Until(() => match.HangoutTagIt.Value == friend.SessionClientId, "IT's slap didn't pass tag on", 3);
                Assert.IsTrue(friend.IsKnockedDown, "a tag is still a slap");
                Assert.IsFalse(match.HangoutSlapLandedServer(friend, local), "no tag-backs");
                Assert.IsFalse(match.HangoutSlapLandedServer(chiller, local), "only IT tags");
                yield return Until(() => !friend.IsKnockedDown, "the friend never got back up", 12);

                // IT going chill leaves one player: the game ends instead of handing IT to somebody who can't play.
                Assert.IsTrue(friend.SetHangoutChillServer(true));
                yield return Until(() => !match.HangoutTagRunning, "tag kept running with one player", 3);
                Assert.IsTrue(friend.SetHangoutChillServer(false));

                // GATHER: the free friend lands in the ring in front of the host, facing them; the chilling guest stays put.
                friend.TeleportServer(SocialSpot(-10f, 10f), 0f);
                Vector3 chillerAt = chiller.transform.position;
                yield return WaitGame(.2f);
                Assert.AreEqual(1, match.GatherHangoutServer(local));
                Assert.Less(Vector3.Distance(friend.transform.position, local.transform.position), HangoutRules.GatherFirstRing + .3f);
                Assert.Greater(Vector3.Distance(friend.transform.position, local.transform.position), 1f, "guests need standing room");
                Assert.Less(Vector3.Distance(chillerAt, chiller.transform.position), .01f, "chilling guests are left alone");
                Assert.IsFalse(match.HangoutHostToolReady, "a double press can't gather twice");

                // BRING BACK THE CARS: the set is replaced and anyone driving is put on their feet first.
                yield return WaitGame(HangoutRules.HostToolCooldown + .1f);
                int before = HangoutVehicle.All.Count;
                int cars = match.BringBackHangoutCarsServer();
                Assert.Greater(cars, 0, "fresh cars park by the spawns");
                yield return WaitGame(.3f);
                Assert.AreEqual(cars, HangoutVehicle.All.Count(c => c != null && c.IsSpawned), $"the old set ({before}) was replaced, not added to");

                // A real match has no tag.
                Assert.IsTrue(match.StartHangoutTagServer(local));
                match.StartMatchFromHangoutServer();
                Assert.AreEqual(HangoutRules.NoTag, match.HangoutTagIt.Value);
                Assert.IsFalse(match.HangoutTagRunning);
            }
            finally { Object.Destroy(floor); }
        }

        // HANGOUT TV: the TV goes up switched off, the remote (from the menu) puts a site on for the room, unsafe addresses
        // and other people's browsing are refused, a playback press syncs the room and takes the remote, the host moves
        // the TV, and a real match takes it down. The picture itself is Android only; everything here runs on any peer.
        [UnityTest, Timeout(300000)]
        public IEnumerator HangoutTvRemoteIsSharedSafeAndClearedForARealMatch()
        {
            yield return StartHangoutForTest(18823);
            var match = MatchStateNetwork.Instance;
            var local = NetworkPlayerCharacter.LocalPlayer;
            var friend = match.SpawnBotSurvivorServer();
            Assert.IsNotNull(friend); Still(friend);
            var floor = SocialFloor();
            float cooldown = HangoutTvRules.RemoteCooldown + .05f;
            try
            {
                Assert.IsTrue(match.HangoutTv.Value.placed, "the TV goes up when the hangout opens");
                Assert.IsTrue(match.HangoutTvUrl.Value.IsEmpty, "switched off");
                yield return Until(() => GameObject.Find(HangoutTvPresenter.TvName) != null, "no TV in the world", 3);

                PlayerMenuUI.Instance.OpenPause();
                GameObject.Find("HangoutButton").GetComponent<Button>().onClick.Invoke();
                GameObject.Find("HangoutGamesButton").GetComponent<Button>().onClick.Invoke();
                GameObject.Find("HangoutTvButton").GetComponent<Button>().onClick.Invoke();
                yield return WaitGame(.35f);
                CheckHangoutMenuText();
                if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                    CaptureMenu("hangout_tv_remote" + (PhoneHudLayout.Compact ? "_phone" : ""));
                Assert.IsFalse(GameObject.Find("HangoutTvPlayButton").GetComponent<Button>().interactable, "nothing to play yet");
                GameObject.Find("HangoutTvSite0").GetComponent<Button>().onClick.Invoke();
                yield return Until(() => match.HangoutTvUrl.Value.ToString() == HangoutTvRules.QuickSites[0], "YOUTUBE never reached the host", 4);
                Assert.AreEqual(local.SessionClientId, match.HangoutTv.Value.driver, "the remote is with whoever put it on");
                Assert.IsFalse(match.HangoutTv.Value.synced, "a new page just plays");
                yield return Until(() => GameObject.Find("HangoutTvPlayButton").GetComponent<Button>().interactable, "PLAY / PAUSE stayed off", 3);
                CheckHangoutMenuText();

                // This phone's settings: the pop-up blocker is on by default, and both of its switches flip the same setting.
                bool blocker = HangoutTvPresenter.BlockPopups, picture = HangoutTvPresenter.CompatiblePicture;
                try
                {
                    HangoutTvPresenter.BlockPopups = true;
                    GameObject.Find("HangoutTvSettingsButton").GetComponent<Button>().onClick.Invoke();
                    yield return WaitGame(.35f);
                    CheckHangoutMenuText();
                    if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                        CaptureMenu("hangout_tv_settings" + (PhoneHudLayout.Compact ? "_phone" : ""));
                    var popup = GameObject.Find("HangoutTvPopupButton").GetComponent<Button>();
                    StringAssert.Contains("POP-UP BLOCKER: ON", popup.GetComponentInChildren<Text>().text);
                    popup.onClick.Invoke();
                    Assert.IsFalse(HangoutTvPresenter.BlockPopups);
                    StringAssert.Contains("POP-UP BLOCKER: OFF", popup.GetComponentInChildren<Text>().text);
                    GameObject.Find("HangoutTvPictureButton").GetComponent<Button>().onClick.Invoke();
                    Assert.AreNotEqual(picture, HangoutTvPresenter.CompatiblePicture);
                    popup.onClick.Invoke();
                    Assert.IsTrue(HangoutTvPresenter.BlockPopups, "and back on");
                    GameObject.Find("HangoutTvSettingsBackButton").GetComponent<Button>().onClick.Invoke();
                    Assert.IsNull(GameObject.Find("HangoutTvPopupButton"), "the switch lives in TV SETTINGS, not on the remote");
                }
                finally { HangoutTvPresenter.BlockPopups = blocker; HangoutTvPresenter.CompatiblePicture = picture; }
                PlayerMenuUI.Instance.Close();

                yield return WaitGame(cooldown);
                Assert.IsFalse(match.SetHangoutTvUrlServer(friend, "javascript:alert(1)", false));
                yield return WaitGame(cooldown);
                Assert.IsFalse(match.SetHangoutTvUrlServer(friend, "https://192.168.1.1/", false), "nothing on anyone's home network");
                yield return WaitGame(cooldown);
                Assert.IsFalse(match.SetHangoutTvUrlServer(friend, "https://example.com/next", true), "only the remote holder's browsing moves the room");
                Assert.AreEqual(HangoutTvRules.QuickSites[0], match.HangoutTvUrl.Value.ToString());
                Assert.IsTrue(match.SetHangoutTvUrlServer(local, "https://m.youtube.com/watch?v=abc", true));
                Assert.AreEqual("https://m.youtube.com/watch?v=abc", match.HangoutTvUrl.Value.ToString());
                yield return WaitGame(cooldown);
                Assert.IsFalse(match.SetHangoutTvUrlServer(local, "https://accounts.google.com/signin?continue=x", true), "a sign-in page stays on the phone that opened it");
                Assert.AreEqual("https://m.youtube.com/watch?v=abc", match.HangoutTvUrl.Value.ToString());

                yield return WaitGame(cooldown);
                Assert.IsTrue(match.HangoutTvCommandServer(friend, HangoutTvCommand.PlayPause, 42f));
                var state = match.HangoutTv.Value;
                Assert.IsTrue(state.synced && state.paused);
                Assert.AreEqual(42f, state.mediaTime, .01f, "the first press starts from the presser's own video");
                Assert.AreEqual(friend.SessionClientId, state.driver, "pressing a button takes the remote");
                Assert.IsFalse(match.HangoutTvCommandServer(friend, HangoutTvCommand.Forward, -1f), "a double press inside the cooldown is ignored");

                local.TeleportServer(SocialSpot(0f, -6f), 0f);
                yield return WaitGame(.2f);
                Assert.IsTrue(match.MoveHangoutTvServer(local));
                Vector3 expected = HangoutTvRules.PlaceAhead(local.transform.position, local.transform.eulerAngles.y, HangoutTvRules.MoveDistance);
                Assert.Less(Vector3.Distance(match.HangoutTv.Value.position, expected), .6f, "the TV stands on the floor ahead of the host");
                yield return Until(() => Vector3.Distance(GameObject.Find(HangoutTvPresenter.TvName).transform.position, match.HangoutTv.Value.position) < .01f,
                    "the TV in the world didn't move", 3);

                yield return WaitGame(cooldown);
                Assert.IsTrue(match.TurnOffHangoutTvServer(local));
                Assert.IsTrue(match.HangoutTvUrl.Value.IsEmpty);
                match.StartMatchFromHangoutServer();
                Assert.IsFalse(match.HangoutTv.Value.placed);
                Assert.IsTrue(match.HangoutTvUrl.Value.IsEmpty, "a real match has no TV");
                yield return Until(() => GameObject.Find(HangoutTvPresenter.TvName) == null, "the TV stayed up in a real match", 3);
            }
            finally { Object.Destroy(floor); }
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator HangoutTvScreenPageWorksWithTouch()
        {
            TouchControls.EditorForce = true;
            try { yield return HangoutTvScreenPageFitsGoesFullScreenAndTakesATypedAddress(); }
            finally { TouchControls.EditorForce = false; TouchControls.Reset(); }
        }

        // The screen page only stays open with a browser (Android), so its layout is built here without one and checked inside a
        // single frame: a frame later the page notices and goes back to the remote.
        [UnityTest, Timeout(300000)]
        public IEnumerator HangoutTvScreenPageFitsGoesFullScreenAndTakesATypedAddress()
        {
            yield return StartHangoutForTest(18852);
            var match = MatchStateNetwork.Instance;
            var local = NetworkPlayerCharacter.LocalPlayer;
            var floor = SocialFloor();
            var menu = PlayerMenuUI.Instance;
            const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Instance;
            var type = typeof(PlayerMenuUI);
            string suffix = PhoneHudLayout.Compact ? "_phone" : "";
            bool capture = SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null;
            void Press(string name) => GameObject.Find(name).GetComponent<Button>().onClick.Invoke();
            try
            {
                Assert.IsTrue(match.SetHangoutTvUrlServer(local, "https://www.espn.com/nba", false));
                menu.OpenPause();
                type.GetMethod("BuildTvScreen", hidden).Invoke(menu, new object[] { null });
                Assert.IsTrue(PlayerMenuUI.TvScreenOpen);
                Assert.IsFalse(PlayerMenuUI.TvScreenBig);

                // The longest things this page shows: the pad's legend and a long private address.
                var usingController = typeof(GameControls).GetProperty(nameof(GameControls.UsingController));
                usingController.SetValue(null, true);
                string legend = (string)type.GetMethod("TvLegendText", hidden).Invoke(menu, null);
                usingController.SetValue(null, false);
                ((Text)type.GetField("_tvLegend", hidden).GetValue(menu)).text = legend + " and the longer PlayStation names";
                ((Text)type.GetField("_tvAddress", hidden).GetValue(menu)).text = HangoutTvRules.AddressBarText("https://accounts.example.com/" + new string('x', 200));
                CheckHangoutMenuText();
                if (capture) CaptureMenu("hangout_tv_screen" + suffix);

                // FULL SCREEN: the picture fills the phone and everything else goes, and EXIT brings it all back.
                var area = GameObject.Find("HangoutTvScreenArea").GetComponent<RectTransform>();
                var panel = GameObject.Find("PlayerMenuPanel").GetComponent<RectTransform>();
                float panelWidth = panel.rect.width, areaHeight = area.rect.height;
                Press("HangoutTvPlayTool3");
                Assert.IsTrue(PlayerMenuUI.TvScreenBig);
                Assert.Greater(panel.rect.width, panelWidth, "the panel fills the screen");
                Assert.AreEqual(panel.rect.width, area.rect.width, 1f, "and the picture fills the panel");
                Assert.AreEqual(panel.rect.height, area.rect.height, 1f);
                Assert.IsNull(GameObject.Find("HangoutTvTool0"), "no toolbar over the picture");
                Assert.IsNull(GameObject.Find("HangoutTvAddressBar"), "no address bar over the picture");
                Assert.IsNotNull(GameObject.Find("HangoutTvExitFull"), "a finger needs a way out");
                if (capture) CaptureMenu("hangout_tv_screen_full" + suffix);
                Press("HangoutTvExitFull");
                Assert.IsFalse(PlayerMenuUI.TvScreenBig);
                Assert.AreEqual(panelWidth, panel.rect.width, 1f);
                Assert.AreEqual(areaHeight, area.rect.height, 1f);
                Assert.IsNotNull(GameObject.Find("HangoutTvTool0"));
                Assert.IsNotNull(GameObject.Find("HangoutTvAddressBar"));
                Assert.IsNull(GameObject.Find("HangoutTvExitFull"));

                Press("HangoutTvPlayTool3");
                type.GetMethod("Back", hidden).Invoke(menu, null);
                Assert.IsTrue(PlayerMenuUI.TvScreenOpen, "back leaves full screen first, not the page");
                Assert.IsFalse(PlayerMenuUI.TvScreenBig);

                // The address bar's keyboard: what you type goes straight to that address, with no search in between.
                Press("HangoutTvAddressBar");
                CheckHangoutMenuText();
                if (capture) CaptureMenu("hangout_tv_address_keyboard" + suffix);
                Press("TvKeyWww"); Press("TvKey_1_0"); Press("TvKeyCom");
                yield return WaitGame(HangoutTvRules.RemoteCooldown + .05f);
                Press("TvKeyGo");
                yield return Until(() => match.HangoutTvUrl.Value.ToString() == "https://www.q.com", "the typed address never reached the host", 4);

                // A selected address (as the bar opens with the current page): the first key replaces it, and DEL clears it.
                string typed = null;
                System.Action<string, bool> done = (text, go) => typed = text;
                var open = type.GetMethod("OpenTvKeyboard", hidden);
                open.Invoke(menu, new object[] { "T", "https://www.espn.com/nba", null, done, "", true });
                Press("TvKey_1_0"); Press("TvKeyDone");
                Assert.AreEqual("q", typed);
                open.Invoke(menu, new object[] { "T", "https://www.espn.com/nba", null, done, "", true });
                Press("TvKeyDelete"); Press("TvKeyDone");
                Assert.AreEqual("", typed);
                open.Invoke(menu, new object[] { "T", "abc", null, done, "", false });
                Press("TvKey_1_0"); Press("TvKeyDone");
                Assert.AreEqual("abcq", typed, "ordinary text is added to, not replaced");
                menu.Close();
            }
            finally { Object.Destroy(floor); }
        }
    }
}
#endif
