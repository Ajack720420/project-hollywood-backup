using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using NUnit.Framework;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;

namespace ProjectHollywood.Headless.Tests
{
    /// <summary>The on-screen controls' rules: the move stick, look drags, one-frame presses and the HUD cells' buttons.</summary>
    public sealed class TouchControlRulesTests
    {
        private const float Radius = 96f;

        [Test]
        public void PhoneMorePreservesAllContextActionsAndKeepsDodgeAndSpectatingDirect()
        {
            foreach (TouchButton button in System.Enum.GetValues(typeof(TouchButton)))
                Assert.IsTrue(TouchControlRules.ShowPhoneContext(button, true));
            Assert.IsTrue(TouchControlRules.ShowPhoneContext(TouchButton.Dodge, false));
            Assert.IsTrue(TouchControlRules.ShowPhoneContext(TouchButton.Spectate, false));
            Assert.IsFalse(TouchControlRules.ShowPhoneContext(TouchButton.Emote, false));
            // The light is always one tap away: a dark house is no place to dig through MORE.
            Assert.IsTrue(TouchControlRules.ShowPhoneContext(TouchButton.Flashlight, false));
        }

        [Test]
        public void TheGuestsLightHasASpotOfItsOwn()
        {
            // A guest's soda has Diddy's light spot, so the guest's light sits apart from every other guest button.
            Assert.AreNotEqual(TouchControlRules.FlashlightButtonAt(PlayerRole.Survivor), TouchControlRules.FlashlightButtonAt(PlayerRole.Hunter));
            Assert.AreEqual(new UnityEngine.Vector2(-396f, 252f), TouchControlRules.FlashlightButtonAt(PlayerRole.Hunter));
        }

        // ------------------------------------------------------------------ move stick

        [Test]
        public void StickStandsStillInsideTheDeadzone()
        {
            Assert.AreEqual(Vector2.zero, TouchControlRules.Stick(new Vector2(Radius * TouchControlRules.StickDeadzone * .9f, 0f), Radius));
            Assert.AreEqual(Vector2.zero, TouchControlRules.Stick(Vector2.zero, Radius));
        }

        [Test]
        public void StickIsFullSpeedAtTheRimAndNeverMore([Values(0f, 37f, 90f, 135f, 270f)] float degrees, [Values(1f, 1.6f, 5f)] float pushed)
        {
            float rad = degrees * Mathf.Deg2Rad;
            var direction = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
            var move = TouchControlRules.Stick(direction * (Radius * pushed), Radius);
            Assert.AreEqual(1f, move.magnitude, 1e-4f);
            Assert.AreEqual(direction.x, move.x, 1e-4f);
            Assert.AreEqual(direction.y, move.y, 1e-4f);
        }

        [Test]
        public void StickSpeedGrowsSteadilyFromTheDeadzoneToTheRim()
        {
            float previous = 0f;
            for (int i = 1; i <= 50; i++)
            {
                float speed = TouchControlRules.Stick(new Vector2(0f, Radius * i / 50f), Radius).magnitude;
                Assert.GreaterOrEqual(speed, previous);
                Assert.LessOrEqual(speed, 1f);
                previous = speed;
            }
        }

        [Test]
        public void StickIgnoresBadInput()
        {
            Assert.AreEqual(Vector2.zero, TouchControlRules.Stick(new Vector2(40f, 0f), 0f));
            Assert.AreEqual(Vector2.zero, TouchControlRules.Stick(new Vector2(float.NaN, 0f), Radius));
            Assert.AreEqual(Vector2.zero, TouchControlRules.Stick(new Vector2(float.PositiveInfinity, 1f), Radius));
        }

        [Test]
        public void PushingToTheRimSprints()
        {
            Assert.IsFalse(TouchControlRules.Sprinting(new Vector2(Radius * .5f, 0f), Radius));
            Assert.IsFalse(TouchControlRules.Sprinting(new Vector2(0f, Radius * (TouchControlRules.SprintFraction - .01f)), Radius));
            Assert.IsTrue(TouchControlRules.Sprinting(new Vector2(0f, Radius * TouchControlRules.SprintFraction), Radius));
            Assert.IsTrue(TouchControlRules.Sprinting(new Vector2(-Radius * 3f, 0f), Radius));
            Assert.IsFalse(TouchControlRules.Sprinting(new Vector2(Radius, 0f), 0f));
        }

        // ------------------------------------------------------------------ look drags

        [Test]
        public void InvalidStickInputCannotEngageOrKeepSprint()
        {
            foreach (bool wasSprinting in new[] { false, true })
            {
                Assert.IsFalse(TouchControlRules.Sprinting(new Vector2(float.PositiveInfinity, 0), Radius, wasSprinting));
                Assert.IsFalse(TouchControlRules.Sprinting(new Vector2(float.NaN, 0), Radius, wasSprinting));
                Assert.IsFalse(TouchControlRules.Sprinting(new Vector2(0, Radius), 0, wasSprinting));
                Assert.IsFalse(TouchControlRules.Sprinting(new Vector2(0, Radius), float.PositiveInfinity, wasSprinting));
            }
        }

        [Test]
        public void CameraDragBelongsToCombatAndMovementActions()
        {
            foreach (var action in new[] { TouchButton.Attack, TouchButton.Jump, TouchButton.Dodge, TouchButton.OilGun, TouchButton.Spray })
                Assert.IsTrue(TouchControlRules.DragLooks(action));
            foreach (var action in new[] { TouchButton.Pause, TouchButton.Talk, TouchButton.Emote, TouchButton.Interact, TouchButton.OilBottle })
                Assert.IsFalse(TouchControlRules.DragLooks(action));
        }

        [Test]
        public void CrouchShowsTheReplicatedStanceAndOnlyOffersItToSurvivors()
        {
            var survivor = new TouchPlayerState { role = PlayerRole.Survivor };
            Assert.AreEqual("CROUCH", TouchControlRules.Look(TouchButton.Crouch, survivor).Label);
            Assert.IsFalse(TouchControlRules.Look(TouchButton.Crouch, survivor).Lit);
            survivor.crouching = true;
            var stand = TouchControlRules.Look(TouchButton.Crouch, survivor);
            Assert.AreEqual("STAND", stand.Label);
            Assert.IsTrue(stand.Usable && stand.Lit);
            Assert.IsFalse(TouchControlRules.Look(TouchButton.Crouch, new TouchPlayerState { role = PlayerRole.Hunter }).Usable);
        }

        [Test]
        public void LookTurnsTheSameForTheSameShareOfAnyScreen([Values(720f, 1080f, 1440f)] float screenHeight)
        {
            // A drag across a tenth of the screen height turns the camera the same on a small phone and a large tablet.
            var turn = TouchControlRules.LookDegrees(new Vector2(screenHeight * .1f, screenHeight * .1f), screenHeight, 180f, false);
            float expected = .1f * 180f * TouchControlRules.LookScale;
            Assert.AreEqual(expected, turn.x, 1e-3f);
            Assert.AreEqual(expected, turn.y, 1e-3f);
        }

        [Test]
        public void LookFollowsSensitivityAndInvert()
        {
            var slow = TouchControlRules.LookDegrees(new Vector2(100f, 50f), 1080f, 60f, false);
            var fast = TouchControlRules.LookDegrees(new Vector2(100f, 50f), 1080f, 300f, false);
            Assert.AreEqual(5f, fast.x / slow.x, 1e-3f);
            var inverted = TouchControlRules.LookDegrees(new Vector2(100f, 50f), 1080f, 60f, true);
            Assert.AreEqual(slow.x, inverted.x, 1e-5f);
            Assert.AreEqual(-slow.y, inverted.y, 1e-5f);
        }

        [Test]
        public void LookIgnoresBadInput()
        {
            Assert.AreEqual(Vector2.zero, TouchControlRules.LookDegrees(new Vector2(10f, 10f), 0f, 180f, false));
            Assert.AreEqual(Vector2.zero, TouchControlRules.LookDegrees(new Vector2(float.NaN, 10f), 1080f, 180f, false));
        }

        // ------------------------------------------------------------------ one-frame presses

        [Test]
        public void APressCountsThisFrameOrTheNextOnly()
        {
            Assert.IsTrue(TouchControlRules.IsFresh(100, 100));
            Assert.IsTrue(TouchControlRules.IsFresh(100, 101));
            Assert.IsFalse(TouchControlRules.IsFresh(100, 102), "a tap made while a menu was open must not fire later");
            Assert.IsFalse(TouchControlRules.IsFresh(-1, 100), "never pressed");
            Assert.IsFalse(TouchControlRules.IsFresh(101, 100), "a press from the future (frame counter reset)");
        }

        // ------------------------------------------------------------------ buttons

        [Test]
        public void EveryHudAbilityCellHasAButton()
        {
            // The ability tray's cells are the touch ability buttons, matched by the names GameplayHudUI shows.
            string source = File.ReadAllText(Path.Combine(ScriptsRoot(), "UI", "GameplayHudUI.RoleHud.cs"));
            foreach (string array in new[] { "hunterNames", "survivorNames" })
            {
                var match = Regex.Match(source, array + @"\s*=\s*\{(?<body>[^}]*)\}");
                Assert.IsTrue(match.Success, $"could not find {array} in GameplayHudUI.RoleHud.cs");
                var names = Regex.Matches(match.Groups["body"].Value, "\"([^\"]+)\"").Cast<Match>().Select(m => m.Groups[1].Value).ToArray();
                Assert.IsNotEmpty(names);
                foreach (string name in names)
                    Assert.AreNotEqual(TouchButton.None, TouchControlRules.ForAbility(name), $"HUD cell \"{name}\" has no touch button");
            }
            Assert.AreEqual(TouchButton.None, TouchControlRules.ForAbility("SOMETHING NEW"));
        }

        [Test]
        public void ContextButtonsFollowTheRoleAndWhatThePlayerHas()
        {
            var shown = new System.Collections.Generic.List<TouchButton>();
            TouchControlRules.ContextButtons(PlayerRole.Hunter, true, canDodge: false, hasSoda: false, hasOilBottle: false, shown);
            CollectionAssert.AreEqual(new[] { TouchButton.OilGun, TouchButton.Trap, TouchButton.Boost, TouchButton.Flashlight, TouchButton.Reveal, TouchButton.LockOn, TouchButton.Emote }, shown);
            TouchControlRules.ContextButtons(PlayerRole.Hunter, true, canDodge: true, hasSoda: true, hasOilBottle: true, shown);
            CollectionAssert.AreEqual(new[] { TouchButton.OilGun, TouchButton.Trap, TouchButton.Boost, TouchButton.Flashlight, TouchButton.OilBottle, TouchButton.Reveal, TouchButton.Dodge, TouchButton.LockOn, TouchButton.Emote }, shown,
                "a soda is a guest's; Diddy never gets the button");

            TouchControlRules.ContextButtons(PlayerRole.Survivor, true, canDodge: false, hasSoda: false, hasOilBottle: true, shown);
            CollectionAssert.AreEqual(new[] { TouchButton.Flashlight, TouchButton.Decoy, TouchButton.Ping, TouchButton.Reveal, TouchButton.LockOn, TouchButton.Emote }, shown, "the oil bottle is Diddy's");
            TouchControlRules.ContextButtons(PlayerRole.Survivor, true, canDodge: true, hasSoda: true, hasOilBottle: false, shown);
            CollectionAssert.AreEqual(new[] { TouchButton.Flashlight, TouchButton.Decoy, TouchButton.Drink, TouchButton.Ping, TouchButton.Reveal, TouchButton.Dodge, TouchButton.LockOn, TouchButton.Emote }, shown);

            foreach (var role in new[] { PlayerRole.Hunter, PlayerRole.Survivor, PlayerRole.None })
            {
                TouchControlRules.ContextButtons(role, false, true, true, true, shown);
                CollectionAssert.AreEqual(new[] { TouchButton.Spectate }, shown, "out of the match: only the camera cycle");
            }
            TouchControlRules.ContextButtons(PlayerRole.Spectator, true, true, true, true, shown);
            CollectionAssert.AreEqual(new[] { TouchButton.Spectate }, shown);
            TouchControlRules.ContextButtons(PlayerRole.None, true, true, true, true, shown);
            CollectionAssert.IsEmpty(shown);
        }

        [Test]
        public void DiddysOilGunAndTrapAreThumbButtonsEvenOnAPhone()
        {
            var shown = new System.Collections.Generic.List<TouchButton>();
            TouchControlRules.ContextButtons(PlayerRole.Hunter, true, canDodge: false, hasSoda: false, hasOilBottle: false, shown);
            Assert.Contains(TouchButton.Trap, shown, "the trap must not hide with the bottle");
            Assert.IsTrue(TouchControlRules.ShowPhoneContext(TouchButton.OilGun, false));
            Assert.IsTrue(TouchControlRules.ShowPhoneContext(TouchButton.Trap, false));
            Assert.IsTrue(TouchControlRules.DragLooks(TouchButton.OilGun), "the gun's finger can keep steering");
            TouchControlRules.ContextButtons(PlayerRole.Survivor, true, true, true, true, shown);
            Assert.IsFalse(shown.Contains(TouchButton.Trap) || shown.Contains(TouchButton.OilGun), "guests fire from the tray");

            var look = TouchControlRules.Look(TouchButton.Trap, new TouchPlayerState { role = PlayerRole.Hunter, oilTraps = 3 });
            Assert.AreEqual("TRAP", look.Label); Assert.AreEqual("×3", look.Detail); Assert.IsTrue(look.Usable);
            Assert.IsFalse(TouchControlRules.Look(TouchButton.Trap, new TouchPlayerState { role = PlayerRole.Hunter }).Usable, "dim with none ready");
            Assert.AreEqual("OIL GUN", TouchControlRules.Look(TouchButton.OilGun, new TouchPlayerState { role = PlayerRole.Hunter }).Label);
        }

        [Test]
        public void SharedSpotsNeverShowTogether()
        {
            // Pink and decoy share a spot, and so do Diddy's light and a guest's soda, and his bottle and their ping (TouchControlsHud.Build).
            var shown = new System.Collections.Generic.List<TouchButton>();
            foreach (var role in new[] { PlayerRole.Hunter, PlayerRole.Survivor })
            {
                TouchControlRules.ContextButtons(role, true, true, true, true, shown);
                Assert.IsFalse(shown.Contains(TouchButton.Boost) && shown.Contains(TouchButton.Decoy));
                // Diddy's light shares the soda's spot; a guest's light has its own (FlashlightButtonAt).
                Assert.IsFalse(role == PlayerRole.Hunter && shown.Contains(TouchButton.Flashlight) && shown.Contains(TouchButton.Drink));
                Assert.IsFalse(shown.Contains(TouchButton.Trap) && shown.Contains(TouchButton.Ping), "a guest's ping has Diddy's trap spot");
            }
        }

        [Test]
        public void TheEmoteWheelFollowsTheSlideAtAnyResolution([Values(720f, 1440f)] float screenHeight)
        {
            // An eighth of the screen is enough to pick (the wheel picks past .35).
            var cursor = TouchControlRules.WheelDelta(new Vector2(0f, screenHeight / 8f), screenHeight);
            Assert.AreEqual(TouchControlRules.WheelPerScreen / 8f, cursor.y, 1e-5f);
            Assert.Greater(cursor.magnitude, .35f);
            Assert.AreEqual(Vector2.zero, TouchControlRules.WheelDelta(new Vector2(10f, 10f), 0f));
            Assert.AreEqual(Vector2.zero, TouchControlRules.WheelDelta(new Vector2(float.NaN, 1f), screenHeight));
        }

        [Test]
        public void TouchButtonSizesGrowInOrderAroundMedium()
        {
            Assert.AreEqual(1f, TouchControlRules.ButtonScale(TouchControlRules.DefaultButtonSize));
            Assert.Less(TouchControlRules.ButtonScale(0), 1f);
            Assert.Greater(TouchControlRules.ButtonScale(2), 1f);
            Assert.AreEqual(TouchControlRules.ButtonScale(0), TouchControlRules.ButtonScale(-5), "out of range clamps");
            Assert.AreEqual(TouchControlRules.ButtonScale(2), TouchControlRules.ButtonScale(9));
            Assert.AreEqual(3, TouchControlRules.ButtonSizeNames.Length);
        }

        // ------------------------------------------------------------------ what the buttons show

        [Test]
        public void AttackNamesTheWeaponInHand()
        {
            var hunter = new TouchPlayerState { role = PlayerRole.Hunter };
            Assert.AreEqual("AXE", TouchControlRules.Look(TouchButton.Attack, hunter).Label);
            hunter.hunterEquipment = ProjectHollywood.Gameplay.HunterEquipment.OilGun;
            Assert.AreEqual("OIL GUN", TouchControlRules.Look(TouchButton.Attack, hunter).Label);
            var guest = new TouchPlayerState { role = PlayerRole.Survivor, hasMeleeWeapon = true };
            Assert.AreEqual("BAT", TouchControlRules.Look(TouchButton.Attack, guest).Label);
            guest.holdingSpatula = true;
            Assert.AreEqual("SPATULA", TouchControlRules.Look(TouchButton.Attack, guest).Label);
            guest.survivorWeapon = ProjectHollywood.Gameplay.SurvivorWeapon.TimeGun;
            Assert.AreEqual("TIME", TouchControlRules.Look(TouchButton.Attack, guest).Label);
        }

        [Test]
        public void AGuestWithNothingToSwingHasNoBatToPress()
        {
            var guest = new TouchPlayerState { role = PlayerRole.Survivor, survivorWeapon = ProjectHollywood.Gameplay.SurvivorWeapon.Bat };
            var look = TouchControlRules.Look(TouchButton.Attack, guest);
            Assert.AreEqual("ATTACK", look.Label);
            Assert.IsFalse(look.Usable, "the server ignores a swing with no bat or spatula");
            guest.hasMeleeWeapon = true;
            Assert.AreEqual("BAT", TouchControlRules.Look(TouchButton.Attack, guest).Label);
            Assert.IsTrue(TouchControlRules.Look(TouchButton.Attack, guest).Usable);
            var traitor = new TouchPlayerState { role = PlayerRole.Survivor, traitor = true, survivorWeapon = ProjectHollywood.Gameplay.SurvivorWeapon.Bat };
            Assert.AreEqual("DIRTY WORK", TouchControlRules.Look(TouchButton.Attack, traitor).Label);
            Assert.IsTrue(TouchControlRules.Look(TouchButton.Attack, traitor).Usable);
            var ray = new TouchPlayerState { role = PlayerRole.Survivor, survivorWeapon = ProjectHollywood.Gameplay.SurvivorWeapon.FreezeRay };
            Assert.IsTrue(TouchControlRules.Look(TouchButton.Attack, ray).Usable, "the rays need no bat");
        }

        [Test]
        public void ItemButtonsCountWhatIsLeftAndDimWhenOut()
        {
            var look = TouchControlRules.Look(TouchButton.Decoy, new TouchPlayerState { decoys = 2 });
            Assert.AreEqual("×2", look.Detail);
            Assert.IsTrue(look.Usable);
            look = TouchControlRules.Look(TouchButton.Decoy, new TouchPlayerState { decoys = 0 });
            Assert.AreEqual("×0", look.Detail);
            Assert.IsFalse(look.Usable);
            Assert.AreEqual("×45", TouchControlRules.Look(TouchButton.OilBottle, new TouchPlayerState { oilBottles = 45 }).Detail);
            Assert.AreSame(TouchControlRules.Look(TouchButton.Drink, new TouchPlayerState { sodas = 1 }).Detail,
                TouchControlRules.Look(TouchButton.Drink, new TouchPlayerState { sodas = 1 }).Detail, "small counts are cached, not rebuilt each frame");
        }

        [Test]
        public void PinkSaysWhenItOpensAndWhenItIsSpent()
        {
            var s = new TouchPlayerState { role = PlayerRole.Hunter };
            Assert.AreEqual("HALFTIME", TouchControlRules.Look(TouchButton.Boost, s).Detail);
            Assert.IsFalse(TouchControlRules.Look(TouchButton.Boost, s).Usable);
            s.pastHalfway = true;
            Assert.AreEqual("READY", TouchControlRules.Look(TouchButton.Boost, s).Detail);
            Assert.IsTrue(TouchControlRules.Look(TouchButton.Boost, s).Lit);
            s.pinkActive = true;
            Assert.AreEqual("ON", TouchControlRules.Look(TouchButton.Boost, s).Detail);
            s.pinkActive = false; s.pinkUsed = true;
            Assert.AreEqual("USED", TouchControlRules.Look(TouchButton.Boost, s).Detail);
            Assert.IsFalse(TouchControlRules.Look(TouchButton.Boost, s).Usable);
        }

        [Test]
        public void UseLightsUpOnlyWhenAPromptOffersIt()
        {
            Assert.IsTrue(TouchControlRules.PromptOffersUse("[USE] Open the door"));
            Assert.IsTrue(TouchControlRules.PromptOffersUse("[USE] Stand up   [SODA] Sip your soda"));
            Assert.IsFalse(TouchControlRules.PromptOffersUse("SLIPPED ON BABY OIL — getting up…"));
            Assert.IsFalse(TouchControlRules.PromptOffersUse("Searching… (move to stop)"));
            Assert.IsFalse(TouchControlRules.PromptOffersUse(null));
            var look = TouchControlRules.Look(TouchButton.Interact, new TouchPlayerState { canInteract = true });
            Assert.IsTrue(look.Lit && look.Usable);
            Assert.IsFalse(TouchControlRules.Look(TouchButton.Interact, new TouchPlayerState()).Usable);
        }

        [Test]
        public void LightRevealAndDodgeShowWhatTheyCanDo()
        {
            Assert.IsTrue(TouchControlRules.Look(TouchButton.Flashlight, new TouchPlayerState { flashlightOn = true }).Lit);
            Assert.IsFalse(TouchControlRules.Look(TouchButton.Flashlight, new TouchPlayerState()).Lit);
            var reveal = TouchControlRules.Look(TouchButton.Reveal, new TouchPlayerState { revealActive = true });
            Assert.IsTrue(reveal.Lit);
            Assert.IsFalse(reveal.Usable, "already revealing");
            Assert.IsFalse(TouchControlRules.Look(TouchButton.Dodge, new TouchPlayerState { staminaForDodge = false }).Usable);
            Assert.IsTrue(TouchControlRules.Look(TouchButton.Dodge, new TouchPlayerState { staminaForDodge = true }).Usable);
            Assert.IsTrue(TouchControlRules.Look(TouchButton.Talk, new TouchPlayerState { talkOn = true }).Lit, "the mic is on");
            Assert.IsFalse(TouchControlRules.Look(TouchButton.Talk, new TouchPlayerState()).Lit);
            Assert.IsTrue(TouchControlRules.Look(TouchButton.LockOn, new TouchPlayerState { lockedOn = true }).Lit);
            foreach (var b in new[] { TouchButton.Jump, TouchButton.Crouch, TouchButton.Spectate, TouchButton.Pause, TouchButton.Talk, TouchButton.Emote })
                Assert.IsNotEmpty(TouchControlRules.Look(b, new TouchPlayerState()).Label);
        }

        [Test]
        public void InterfaceSizeStaysWithinWhatTheLayoutFits()
        {
            Assert.AreEqual(1f, TouchControlRules.InterfaceScale(0));
            Assert.Greater(TouchControlRules.InterfaceScale(1), 1f);
            // Checked against every common phone and tablet shape at every button size: 1.2 lets a button meet the HUD.
            Assert.LessOrEqual(TouchControlRules.InterfaceScale(1), 1.15f);
            Assert.AreEqual(TouchControlRules.InterfaceScale(1), TouchControlRules.InterfaceScale(7));
        }

        [Test]
        public void DesktopInterfaceSizeGoesAStepFurther()
        {
            Assert.AreEqual(1f, TouchControlRules.DesktopInterfaceScale(0));
            Assert.AreEqual(TouchControlRules.InterfaceScale(1), TouchControlRules.DesktopInterfaceScale(1), "Large matches the phones' Large");
            Assert.Greater(TouchControlRules.DesktopInterfaceScale(2), TouchControlRules.DesktopInterfaceScale(1));
            Assert.LessOrEqual(TouchControlRules.DesktopInterfaceScale(9), 1.25f);
            Assert.AreEqual(3, TouchControlRules.DesktopInterfaceNames.Length);
        }

        // ------------------------------------------------------------------ frame rate

        [Test]
        public void UnlimitedNeverDropsAPhoneTo30()
        {
            // Android treats targetFrameRate -1 as 30 FPS, so unlimited there is the display's rate.
            Assert.AreEqual(-1, ProjectHollywood.Config.PlayerSettingsData.TargetFrameRate(0, mobile: false, 144));
            Assert.AreEqual(120, ProjectHollywood.Config.PlayerSettingsData.TargetFrameRate(0, mobile: true, 120.0));
            Assert.AreEqual(90, ProjectHollywood.Config.PlayerSettingsData.TargetFrameRate(0, mobile: true, 89.8));
            Assert.AreEqual(60, ProjectHollywood.Config.PlayerSettingsData.TargetFrameRate(0, mobile: true, 0), "unknown refresh rate");
            Assert.AreEqual(60, ProjectHollywood.Config.PlayerSettingsData.TargetFrameRate(0, mobile: true, double.NaN));
            foreach (bool mobile in new[] { false, true })
                Assert.AreEqual(30, ProjectHollywood.Config.PlayerSettingsData.TargetFrameRate(30, mobile, 120), "a chosen limit is kept");
        }

        // ------------------------------------------------------------------ safe area

        [Test]
        public void SafeAreaBecomesAnchorFractions()
        {
            TouchControlRules.SafeAnchors(0f, 0f, 2400f, 1080f, 2400f, 1080f, out var min, out var max);
            Assert.AreEqual(Vector2.zero, min);
            Assert.AreEqual(Vector2.one, max);

            // A landscape camera cutout on the left and a gesture bar along the bottom.
            TouchControlRules.SafeAnchors(120f, 54f, 2280f, 1026f, 2400f, 1080f, out min, out max);
            Assert.AreEqual(.05f, min.x, 1e-5f);
            Assert.AreEqual(.05f, min.y, 1e-5f);
            Assert.AreEqual(1f, max.x, 1e-5f);
            Assert.AreEqual(1f, max.y, 1e-5f);

            TouchControlRules.SafeAnchors(0f, 0f, 0f, 0f, 0f, 0f, out min, out max);
            Assert.AreEqual(Vector2.zero, min, "an unknown screen keeps the whole area");
            Assert.AreEqual(Vector2.one, max);
        }

        private static string ScriptsRoot([CallerFilePath] string here = "") =>
            Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here), "..", "..", "..", "Assets", "_Project", "Scripts"));
    }
}
