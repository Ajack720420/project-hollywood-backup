#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using ProjectHollywood.UI;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.TestTools;

namespace ProjectHollywood.Editor.Tests
{
    public sealed class HangoutTouchRulesTests
    {
        private static TouchPlayerState Hangout(HangoutGun gun = HangoutGun.Fists, bool riding = false, bool driver = false) =>
            new TouchPlayerState { role = PlayerRole.Survivor, hangout = true, gun = gun, riding = riding, driver = driver };

        [Test]
        public void TheGunButtonShowsTheGunInHand()
        {
            var smg = TouchControlRules.Look(TouchButton.Gun, Hangout(HangoutGun.Smg));
            Assert.AreEqual("GUN", smg.Label); Assert.AreEqual("SMG", smg.Detail); Assert.IsTrue(smg.Lit);
            var fists = TouchControlRules.Look(TouchButton.Gun, Hangout());
            Assert.AreEqual("FISTS", fists.Detail); Assert.IsFalse(fists.Lit, "lit only with a gun out");
            // Cached strings: the HUD compares them by reference to avoid rebuilding text every frame.
            Assert.AreSame(TouchControlRules.Look(TouchButton.Gun, Hangout(HangoutGun.Smg)).Detail, smg.Detail);
        }

        [Test]
        public void AttackNamesTheGunTheSlapOrTheHorn()
        {
            Assert.AreEqual("SLAP", TouchControlRules.Look(TouchButton.Attack, Hangout()).Label);
            Assert.AreEqual("PISTOL", TouchControlRules.Look(TouchButton.Attack, Hangout(HangoutGun.Pistol)).Label);
            Assert.AreEqual("SHOTGUN", TouchControlRules.Look(TouchButton.Attack, Hangout(HangoutGun.Shotgun)).Label);
            Assert.AreEqual("HORN", TouchControlRules.Look(TouchButton.Attack, Hangout(riding: true, driver: true)).Label);
            Assert.IsFalse(TouchControlRules.Look(TouchButton.Attack, Hangout(riding: true)).Usable, "a passenger has no horn");
            var slap = TouchControlRules.Look(TouchButton.Attack, new TouchPlayerState { role = PlayerRole.Survivor, hangout = true });
            Assert.IsTrue(slap.Usable, "empty hands can always slap at a hangout (a match's bat slot dims without a bat)");
        }

        [Test]
        public void JumpAndUseChangeWhileDrivingAndAMatchIsUntouched()
        {
            Assert.AreEqual("DRIFT", TouchControlRules.Look(TouchButton.Jump, Hangout(riding: true, driver: true)).Label);
            Assert.AreEqual("JUMP", TouchControlRules.Look(TouchButton.Jump, Hangout()).Label);
            Assert.AreEqual("JUMP", TouchControlRules.Look(TouchButton.Jump, Hangout(riding: true)).Label, "a passenger's JUMP is hidden, never relabelled");
            Assert.AreEqual("GET OUT", TouchControlRules.Look(TouchButton.Interact, Hangout(riding: true)).Label);
            Assert.AreEqual("USE", TouchControlRules.Look(TouchButton.Interact, Hangout()).Label);
            var match = new TouchPlayerState { role = PlayerRole.Survivor, hasMeleeWeapon = true };
            Assert.AreEqual("BAT", TouchControlRules.Look(TouchButton.Attack, match).Label, "outside a hangout nothing changed");
            Assert.AreEqual("GUN", TouchControlRules.Look(TouchButton.Gun, match).Label);
            Assert.AreEqual("GAS", TouchControlRules.Look(TouchButton.Gas, match).Label);
        }

        [Test]
        public void ContextButtonsAtAHangoutDropTheMatchOnlyOnesAndAddTheGun()
        {
            var list = new List<TouchButton>();
            TouchControlRules.ContextButtons(PlayerRole.Survivor, true, true, false, false, list);
            Assert.IsTrue(list.Contains(TouchButton.Decoy) && list.Contains(TouchButton.Ping) && list.Contains(TouchButton.Reveal), "a match has them");
            var match = new List<TouchButton>(list);
            HangoutTouchRules.FilterContext(match, false, false, false);
            CollectionAssert.AreEqual(list, match, "outside a hangout the list is as it was");
            HangoutTouchRules.FilterContext(list, true, false, false);
            Assert.AreEqual(TouchButton.Gun, list[0]);
            Assert.IsFalse(list.Contains(TouchButton.Decoy) || list.Contains(TouchButton.Ping) || list.Contains(TouchButton.Reveal), "no Diddy to ping, reveal or fool");
            Assert.IsTrue(list.Contains(TouchButton.Flashlight) && list.Contains(TouchButton.Dodge) && list.Contains(TouchButton.LockOn) && list.Contains(TouchButton.Emote), "the fun ones stay");
        }

        [Test]
        public void InACarTheDriverGetsThePedalsAndEveryoneAboardGetsTheRadio()
        {
            var list = new List<TouchButton> { TouchButton.Flashlight, TouchButton.Dodge, TouchButton.Emote };
            HangoutTouchRules.FilterContext(list, true, true, true);
            CollectionAssert.AreEqual(new[] { TouchButton.Gas, TouchButton.Reverse, TouchButton.Radio }, list);
            list = new List<TouchButton> { TouchButton.Flashlight, TouchButton.Emote };
            HangoutTouchRules.FilterContext(list, true, true, false);
            CollectionAssert.AreEqual(new[] { TouchButton.Radio }, list, "a passenger only has the radio");
            list = new List<TouchButton> { TouchButton.Flashlight, TouchButton.Emote };
            HangoutTouchRules.FilterContext(list, true, false, false);
            Assert.IsFalse(list.Contains(TouchButton.Radio), "no radio on foot");
            list = new List<TouchButton> { TouchButton.Spectate };
            HangoutTouchRules.FilterContext(list, true, false, false);
            CollectionAssert.AreEqual(new[] { TouchButton.Spectate }, list, "someone who is down keeps just the camera cycle");
        }

        [Test]
        public void PhonesAlwaysShowTheGunAndPedalsAndAbilityCellsMapToAttack()
        {
            foreach (var button in new[] { TouchButton.Gun, TouchButton.Gas, TouchButton.Reverse, TouchButton.Radio })
                Assert.IsTrue(TouchControlRules.ShowPhoneContext(button, false), button + " must not hide behind MORE");
            Assert.IsFalse(TouchControlRules.ShowPhoneContext(TouchButton.Decoy, false));
            Assert.AreEqual(TouchButton.Attack, TouchControlRules.ForAbility("GUN"));
            Assert.AreEqual(TouchButton.Attack, TouchControlRules.ForAbility("FISTS"));
            Assert.AreEqual(TouchButton.Attack, TouchControlRules.ForAbility("BAT"), "unchanged");
        }

        [Test]
        public void CoreButtonsInACar()
        {
            Assert.IsTrue(HangoutTouchRules.CoreButtonShown(TouchButton.Attack, false, false, false), "on foot, as ever");
            Assert.IsTrue(HangoutTouchRules.CoreButtonShown(TouchButton.Crouch, true, false, false));
            Assert.IsTrue(HangoutTouchRules.CoreButtonShown(TouchButton.Interact, true, true, false), "a passenger gets out with USE");
            Assert.IsFalse(HangoutTouchRules.CoreButtonShown(TouchButton.Attack, true, true, false));
            Assert.IsFalse(HangoutTouchRules.CoreButtonShown(TouchButton.Jump, true, true, false));
            Assert.IsTrue(HangoutTouchRules.CoreButtonShown(TouchButton.Attack, true, true, true), "the driver's horn");
            Assert.IsTrue(HangoutTouchRules.CoreButtonShown(TouchButton.Jump, true, true, true), "and handbrake");
            Assert.IsFalse(HangoutTouchRules.CoreButtonShown(TouchButton.Crouch, true, true, true));
            Assert.IsTrue(HangoutTouchRules.DrivingLayout(true, true, true)); Assert.IsFalse(HangoutTouchRules.DrivingLayout(true, true, false));
        }

        // Circles in the thumb cluster (canvas units from the bottom-right corner): nothing the driver presses may sit on anything else.
        [Test]
        public void TheDrivingLayoutHasNoOverlapsAndStaysInThumbReach()
        {
            var spots = new List<(string name, Vector2 at, float size)>
            {
                ("GAS", HangoutTouchRules.GasSpot, HangoutTouchRules.GasSize), ("REVERSE", HangoutTouchRules.ReverseSpot, HangoutTouchRules.ReverseSize),
                ("USE", new Vector2(-132f, 338f), 84f), ("RADIO", HangoutTouchRules.RadioSpot, HangoutTouchRules.RadioSize),
            };
            HangoutTouchRules.CoreSpot(TouchButton.Attack, true, out var horn, out float hornSize); spots.Add(("HORN", horn, hornSize));
            HangoutTouchRules.CoreSpot(TouchButton.Jump, true, out var drift, out float driftSize); spots.Add(("DRIFT", drift, driftSize));
            for (int i = 0; i < spots.Count; i++)
            {
                Assert.GreaterOrEqual(spots[i].at.x - spots[i].size / 2, -TouchControlsHud.ClusterReach / TouchControls.ButtonScale - 1f, spots[i].name + " reaches too far in");
                Assert.LessOrEqual(spots[i].at.y + spots[i].size / 2, 470f, spots[i].name + " reaches too high");
                for (int j = 0; j < i; j++)
                    Assert.Greater(Vector2.Distance(spots[i].at, spots[j].at), (spots[i].size + spots[j].size) / 2 + 6f, $"{spots[i].name} sits on {spots[j].name}");
            }
            // On foot: the gun button clear of the buttons a hangout still shows.
            var onFoot = new List<(string name, Vector2 at, float size)>
            {
                ("GUN", HangoutTouchRules.GunSpot, HangoutTouchRules.GunSize), ("ATTACK", HangoutTouchRules.AttackSpot, HangoutTouchRules.AttackSize),
                ("JUMP", HangoutTouchRules.JumpSpot, HangoutTouchRules.JumpSize), ("CROUCH", new Vector2(-276f, 252f), 76f), ("USE", new Vector2(-132f, 338f), 84f),
                ("DODGE", new Vector2(-258f, 362f), 84f), ("LIGHT", TouchControlRules.FlashlightButtonAt(PlayerRole.Survivor), 64f), ("SODA", new Vector2(-396f, 252f), 64f),
                ("MORE", new Vector2(-48f, 140f), 64f),
            };
            for (int i = 0; i < onFoot.Count; i++)
                for (int j = 0; j < i; j++)
                    Assert.Greater(Vector2.Distance(onFoot[i].at, onFoot[j].at), (onFoot[i].size + onFoot[j].size) / 2, $"{onFoot[i].name} sits on {onFoot[j].name}");
        }

        [Test]
        public void TheAimAssistPicksTheFriendNearestTheCrosshairWithinTheCone()
        {
            Vector3 eye = new Vector3(0, 1.35f, 0), aim = new Vector3(0, 1.35f, 20f);
            var chests = new List<Vector3> { new Vector3(1.2f, 1.1f, 10f), new Vector3(.3f, 1.1f, 15f), new Vector3(-6f, 1.1f, 10f) };
            Assert.AreEqual(1, HangoutTouchRules.AssistAim(eye, aim, chests, HangoutTouchRules.TouchAssistDegrees, 60f), "the nearer to the line wins, not the nearer to you");
            Assert.AreEqual(-1, HangoutTouchRules.AssistAim(eye, aim, new List<Vector3> { chests[2] }, HangoutTouchRules.TouchAssistDegrees, 60f), "too far off the line");
            Assert.AreEqual(-1, HangoutTouchRules.AssistAim(eye, aim, new List<Vector3> { chests[1] }, HangoutTouchRules.TouchAssistDegrees, 10f), "out of the gun's range");
            Assert.AreEqual(-1, HangoutTouchRules.AssistAim(eye, aim, new List<Vector3> { new Vector3(0, 1.1f, -5f) }, HangoutTouchRules.TouchAssistDegrees, 60f), "never behind");
            Assert.AreEqual(-1, HangoutTouchRules.AssistAim(eye, new Vector3(float.NaN, 0, 0), chests, 7f, 60f));
            Assert.AreEqual(-1, HangoutTouchRules.AssistAim(eye, aim, null, 7f, 60f));
            Assert.Less(HangoutTouchRules.TouchAssistDegrees, 12f, "a nudge, not a lock");
        }

        [Test]
        public void ThrottleBlendsTheStickAndThePedals()
        {
            Assert.AreEqual(1f, VehicleRules.Throttle(0f, true, false));
            Assert.AreEqual(-1f, VehicleRules.Throttle(0f, false, true));
            Assert.AreEqual(0f, VehicleRules.Throttle(0f, true, true), "both pedals cancel");
            Assert.AreEqual(.6f, VehicleRules.Throttle(.6f, false, false), 1e-6f, "the stick still drives");
            Assert.AreEqual(1f, VehicleRules.Throttle(.7f, true, false), "clamped");
            Assert.AreEqual(0f, VehicleRules.Throttle(float.NaN, false, false));
        }

        [Test]
        public void TheObjectiveLineSpeaksTheirControls()
        {
            Assert.AreEqual("No Diddy · guns on 1-4 · cars on F", HangoutRules.Objective(false, false, "F", "Y"));
            Assert.AreEqual("No Diddy · Triangle switches guns · Square for cars", HangoutRules.Objective(true, false, "Square", "Triangle"));
            Assert.AreEqual("No Diddy · GUN switches guns · USE for cars", HangoutRules.Objective(false, true, "USE", "Y"));
            StringAssert.Contains("GUN button", HangoutGunRules.Hint(HangoutGun.Pistol, false, true));
        }

        [Test]
        public void PhonesAndTabletsHostFewerCars()
        {
            Assert.AreEqual(VehicleRules.CarsFor(1), VehicleRules.CarsFor(1, false));
            Assert.AreEqual(2, VehicleRules.CarsFor(1, true));
            Assert.LessOrEqual(VehicleRules.CarsFor(5, true), 3);
            for (int players = 1; players <= 8; players++) Assert.LessOrEqual(VehicleRules.CarsFor(players, true), VehicleRules.CarsFor(players, false));
        }
    }

    public sealed partial class ControllerMenuPlayTests
    {
        private static RectTransform TouchButtonNamed(NetworkPlayerCharacter player, string name) =>
            player.GetComponentsInChildren<RectTransform>(true).FirstOrDefault(r => r.name == name);

        private static string TouchLabel(NetworkPlayerCharacter player, string buttonName)
        {
            var rect = TouchButtonNamed(player, buttonName);
            var text = rect != null ? rect.GetComponentInChildren<Text>(true) : null;
            return text != null ? text.text : null;
        }

        // The touch HUD at a hangout, through the real input path: the GUN button changes the gun, a held ATTACK keeps the SMG
        // firing (with the aim assist's help), GAS and the handbrake drive the car from the owner's input, and the buttons
        // change names and places in the car and come back out of it.
        [UnityTest, Timeout(300000)]
        public IEnumerator HangoutTouchControlsFireDriveAndRelabel()
        {
            TouchControls.EditorForce = true;
            try
            {
                yield return StartHangoutForTest(18817);
                var match = MatchStateNetwork.Instance; var local = NetworkPlayerCharacter.LocalPlayer;
                Assert.IsNotNull(local.GetComponentInChildren<TouchControlsHud>(), "the touch controls were not built");
                GameplayHudUI.SetGameplayHudVisible(true);
                PhoneHudLayout.ActionsExpanded = true;
                yield return GameSeconds(1f);

                Assert.IsTrue(TouchButtonNamed(local, "GUN button").gameObject.activeInHierarchy, "the GUN button shows at a hangout");
                Assert.IsTrue(TouchButtonNamed(local, "LIGHT button").gameObject.activeInHierarchy);
                Assert.IsFalse(TouchButtonNamed(local, "DECOY button").gameObject.activeInHierarchy, "no decoys at a hangout");
                Assert.IsFalse(TouchButtonNamed(local, "REVEAL button").gameObject.activeInHierarchy, "nor a reveal: there's no Diddy");
                Assert.IsFalse(TouchButtonNamed(local, "GAS button").gameObject.activeInHierarchy, "pedals only in a car");
                StringAssert.StartsWith("SLAP", TouchLabel(local, "ATTACK button"));

                // GUN changes the gun, ATTACK says which.
                TouchControls.Press(TouchButton.Gun);
                yield return Until(() => local.HangoutGunHeld == HangoutGun.Pistol, "the GUN button did not draw the pistol", 3);
                yield return GameSeconds(.3f);
                StringAssert.StartsWith("PISTOL", TouchLabel(local, "ATTACK button"));
                StringAssert.Contains("PISTOL", TouchLabel(local, "GUN button"));
                TouchControls.Press(TouchButton.Gun);
                yield return Until(() => local.HangoutGunHeld == HangoutGun.Smg, "the GUN button did not move on to the SMG", 3);

                // Held ATTACK keeps the SMG firing; the camera is only roughly on the friend (the aim assist does the rest).
                Assert.IsTrue(FindOpenLine(local.transform.position, 9f, out float yaw), "no open line to shoot along");
                var friend = match.SpawnBotSurvivorServer(); Still(friend);
                yield return null;
                local.TeleportServer(local.transform.position, yaw);
                friend.TeleportServer(local.transform.position + Quaternion.Euler(0, yaw, 0) * Vector3.forward * 7f, yaw + 180f);
                Aim(local, yaw + 3f, 4f);   // a few degrees off, as a thumb leaves it
                yield return GameSeconds(.5f);
                int fullHealth = GameConfig.Instance.survivorMaxHealth;
                TouchControls.SetHeld(TouchButton.Attack, true);
                yield return Until(() => friend.IsKnockedDown, "holding ATTACK should keep the SMG firing until the friend is thrown", 6);
                TouchControls.SetHeld(TouchButton.Attack, false);
                Assert.AreEqual(fullHealth, friend.Health.Value, "thrown, not hurt");
                yield return Until(() => !friend.IsKnockedDown, "the friend never got back up", 12);

                // Into a car: the pedals appear, ATTACK is the horn and JUMP the handbrake, moved clear of the pedals.
                Assert.IsTrue(FindOpenLine(local.transform.position, 18f, out float runYaw), "no clear road for the car");
                var car = HangoutVehicles.SpawnServer(0, local.transform.position + Quaternion.Euler(0, runYaw, 0) * Vector3.forward * 3f, runYaw);
                yield return GameSeconds(.8f);
                local.TeleportServer(car.transform.position - car.transform.right * 2.3f, runYaw + 90f);
                yield return GameSeconds(.4f);
                Assert.IsTrue(car.TryEnterServer(local));
                Aim(local, runYaw, 12f);
                yield return GameSeconds(.6f);
                Assert.IsTrue(TouchButtonNamed(local, "GAS button").gameObject.activeInHierarchy, "GAS shows for the driver");
                Assert.IsTrue(TouchButtonNamed(local, "REVERSE button").gameObject.activeInHierarchy);
                Assert.IsFalse(TouchButtonNamed(local, "GUN button").gameObject.activeInHierarchy, "no gun in a car");
                StringAssert.StartsWith("HORN", TouchLabel(local, "ATTACK button"));
                StringAssert.StartsWith("DRIFT", TouchLabel(local, "JUMP button"));
                Assert.IsFalse(TouchButtonNamed(local, "CROUCH button").gameObject.activeInHierarchy);
                Assert.AreEqual(HangoutTouchRules.HornSpot, TouchButtonNamed(local, "ATTACK button").anchoredPosition, "the horn moved off GAS's spot");
                Assert.AreEqual(HangoutTouchRules.GasSpot, TouchButtonNamed(local, "GAS button").anchoredPosition);
                StringAssert.StartsWith("GET OUT", TouchLabel(local, "USE button"));

                // RADIO turns the dial through the owner's own input: each tap is the next preset (OFF is on the dial too).
                Assert.IsTrue(TouchButtonNamed(local, "RADIO button").gameObject.activeInHierarchy, "RADIO shows for anyone in a car");
                StringAssert.StartsWith("RADIO", TouchLabel(local, "RADIO button"));
                byte tunedFrom = car.Station.Value;
                TouchControls.Press(TouchButton.Radio);
                yield return Until(() => car.Station.Value == CarRadioRules.Step(tunedFrom, 1), "a tap on RADIO did not change the station", 3);
                yield return GameSeconds(.3f);
                StringAssert.Contains(CarRadioRules.ButtonDetail(car.Station.Value), TouchLabel(local, "RADIO button"), "the button names the new station");

                // GAS held drives the car through the owner's real input; JUMP held (the handbrake) stops it.
                Vector3 from = car.transform.position;
                TouchControls.SetHeld(TouchButton.Gas, true);
                yield return Until(() => car.SpeedMetresPerSecond > 5f && Vector3.Distance(car.transform.position, from) > 2f,
                    "holding GAS should move the car more than two metres and get it up to speed", 6);
                TouchControls.SetHeld(TouchButton.Gas, false);
                Assert.Greater(Vector3.Distance(car.transform.position, from), 2f);
                TouchControls.SetHeld(TouchButton.Jump, true);
                yield return Until(() => Mathf.Abs(car.SpeedMetresPerSecond) < 1.5f, "the DRIFT handbrake should have stopped the car", 6);
                TouchControls.SetHeld(TouchButton.Jump, false);
                // REVERSE backs it up.
                TouchControls.SetHeld(TouchButton.Reverse, true);
                yield return Until(() => car.SpeedMetresPerSecond < -2f, "holding REVERSE should have backed the car up", 6);
                TouchControls.SetHeld(TouchButton.Reverse, false);

                // USE gets out; the buttons are back where they were.
                TouchControls.Press(TouchButton.Interact);
                yield return Until(() => !local.IsRidingVehicle, "USE did not get the driver out", 4);
                yield return GameSeconds(.5f);
                Assert.IsFalse(TouchButtonNamed(local, "GAS button").gameObject.activeInHierarchy);
                Assert.IsFalse(TouchButtonNamed(local, "RADIO button").gameObject.activeInHierarchy, "no radio on foot");
                Assert.IsTrue(TouchButtonNamed(local, "GUN button").gameObject.activeInHierarchy);
                StringAssert.StartsWith("SMG", TouchLabel(local, "ATTACK button"));
                Assert.AreEqual(HangoutTouchRules.AttackSpot, TouchButtonNamed(local, "ATTACK button").anchoredPosition, "ATTACK is back on its big spot");
                StringAssert.StartsWith("JUMP", TouchLabel(local, "JUMP button"));
            }
            finally
            {
                TouchControls.SetHeld(TouchButton.Attack, false); TouchControls.SetHeld(TouchButton.Gas, false);
                TouchControls.SetHeld(TouchButton.Reverse, false); TouchControls.SetHeld(TouchButton.Jump, false);
                PhoneHudLayout.ActionsExpanded = false;
                TouchControls.EditorForce = false;
            }
        }
    }
}
#endif
