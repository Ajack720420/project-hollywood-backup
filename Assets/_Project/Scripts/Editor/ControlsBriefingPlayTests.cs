#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using ProjectHollywood.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace ProjectHollywood.Editor.Tests
{
    /// <summary>What a playtester found confusing: the weapon wheel, the lock-on, the pre-match briefing and the evidence.</summary>
    public sealed partial class ControllerMenuPlayTests
    {
        private static bool CanCapture => SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null;

        // Game frames, not coroutine ticks: the test coroutine runs many times a frame here.
        private static IEnumerator PadFrames(Gamepad pad, GamepadState state, int frames)
        {
            int until = Time.frameCount + frames + 1;
            while (Time.frameCount < until) { InputSystem.QueueStateEvent(pad, state); yield return null; }
        }

        // The stick pointing at a slot of the wheel, clockwise from the top.
        private static Vector2 Point(int slot, int count)
        {
            float a = WeaponWheelRules.Angle(slot, count) * Mathf.Deg2Rad;
            return new Vector2(Mathf.Sin(a), Mathf.Cos(a));
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator PadWeaponWheelAndLockOnWorkForDiddy()
        {
            // Added once the match is up: entering play mode can reload the domain, which loses a local like this.
            Gamepad pad = null;
            var wheelButton = new GamepadState().WithButton(GamepadButton.LeftShoulder);
            GameObject floor = null;
            try
            {
                yield return StartExpandedMatch(18853);
                pad = InputSystem.AddDevice<Gamepad>();
                pad.MakeCurrent();
                var match = MatchStateNetwork.Instance;
                var diddy = NetworkPlayerCharacter.LocalPlayer;
                var guest = BotSurvivor();
                Assert.AreEqual(PlayerRole.Hunter, diddy.Role.Value);
                diddy.GetType().GetField("_lockOnReadyAt", BindingFlags.NonPublic | BindingFlags.Instance)?.SetValue(diddy, 0f);
                // Some open floor well away from the guest for now.
                Vector3 spot = OnFloor(new Vector3(-40f, 0f, -30f));
                yield return Place(diddy, spot, 0f);
                yield return Place(guest, spot + Vector3.forward * 60f, 0f);
                yield return PadFrames(pad, new GamepadState(), 3);
                Assert.IsTrue(GameControls.UsingController || pad != null);

                var hud = diddy.GetComponentInChildren<WeaponWheelHud>();
                Assert.IsNotNull(hud, "the local player has the wheel");

                // ---- A tap doesn't open it; a hold does, and the right stick then points instead of looking.
                float until = Time.unscaledTime + WeaponWheelRules.HoldSeconds + .1f;
                while (Time.unscaledTime < until) { InputSystem.QueueStateEvent(pad, wheelButton); yield return null; }
                Assert.IsTrue(diddy.WheelOpen, "held: the wheel opens");
                yield return PadFrames(pad, wheelButton, 2);
                Assert.IsTrue(hud.Showing, "and shows");
                var yawField = typeof(NetworkPlayerCharacter).GetField("_localCameraYaw", BindingFlags.NonPublic | BindingFlags.Instance);
                float yaw = (float)yawField.GetValue(diddy);

                var slots = diddy.WheelSlots;
                Assert.AreEqual(5, slots.Length);
                int trap = System.Array.IndexOf(slots, WeaponSlot.SlipTrap);
                var state = wheelButton; state.rightStick = Point(trap, slots.Length);
                // The left stick still walks with the wheel up: that's why it's on a finger.
                state.leftStick = Vector2.up;
                yield return PadFrames(pad, state, 3);
                Assert.AreEqual(trap, diddy.WheelIndex, "the stick points at SLIP TRAP");
                Assert.AreEqual(yaw, (float)yawField.GetValue(diddy), .01f, "and the camera stays put");
                yield return PadFrames(pad, wheelButton, 3);
                Assert.AreEqual(trap, diddy.WheelIndex, "letting the stick go keeps it lit");
                yield return new WaitForSecondsRealtime(.3f);
                Assert.AreEqual(WeaponWheelRules.Name(WeaponSlot.SlipTrap), hud.CentreName, "named in the middle");
                if (CanCapture) CaptureMenu("weapon_wheel_diddy", "Weapon wheel HUD");

                // ---- Letting go picks it, the fire button pours a trap, and then it's the oil gun again.
                yield return PadFrames(pad, new GamepadState(), 2);
                Assert.IsFalse(diddy.WheelOpen);
                Assert.AreEqual(WeaponSlot.SlipTrap, diddy.EquippedWeaponSlot);
                Assert.IsTrue(diddy.WheelUseSet);
                int before = match.OilTraps.Count;
                var trigger = new GamepadState { rightTrigger = 1f };
                yield return PadFrames(pad, trigger, 1);
                yield return PadFrames(pad, new GamepadState(), 1);
                yield return Until(() => match.OilTraps.Count > before, "the trigger didn't pour the trap", 3);
                Assert.IsFalse(diddy.WheelUseSet, "one pour, then the trigger is the oil gun again");

                // The fire button is the oil gun, and doesn't take the axe away from the swing button.
                yield return GameSeconds(1.2f);
                int pressure = diddy.OilGunPressure.Value;
                Assert.Greater(pressure, 0);
                yield return PadFrames(pad, trigger, 1);
                yield return PadFrames(pad, new GamepadState(), 1);
                yield return Until(() => diddy.OilGunPressure.Value < pressure, "the trigger fires the oil gun", 3);
                yield return GameSeconds(1.5f);
                yield return Until(() => !diddy.ActionBusy, "the shot finishes", 3);
                uint swingsBefore = diddy.ActionState.Value.sequence;
                yield return PadFrames(pad, new GamepadState().WithButton(GamepadButton.West), 1);
                yield return PadFrames(pad, new GamepadState(), 1);
                yield return Until(() => diddy.ActionState.Value.sequence != swingsBefore, "Square swings", 3);
                Assert.AreEqual(HunterEquipment.Axe, diddy.ActiveHunterEquipment.Value, "with the axe");

                // A controller's trimmed HUD still says what you're meant to be doing.
                yield return GameSeconds(.3f);
                var line = GameObject.Find("PadObjectiveLine");
                Assert.IsNotNull(line, "the objective is on screen on a pad");
                StringAssert.Contains("STOP THE GUESTS", line.GetComponent<Text>().text);
                StringAssert.Contains("UPLOADED", line.GetComponent<Text>().text);
                if (CanCapture) CaptureMenu("pad_hud_diddy", "GameplayHudCanvas");

                // The pause menu's button map.
                PlayerMenuUI.Instance.OpenPause();
                yield return null;
                Assert.IsNotNull(GameObject.Find("ControllerMapButton"), "a pad gets its button map on the pause menu");
                CheckHangoutMenuText();
                GameObject.Find("ControllerMapButton").GetComponent<Button>().onClick.Invoke();
                yield return GameSeconds(.3f);
                Assert.IsTrue(GameObject.Find("Pad " + PadControl.L2).GetComponent<Text>().text.Contains("LOCK ON"), "Diddy's page");
                if (CanCapture) CaptureMenu("controller_map_diddy");
                GameObject.Find("ControllerMapBackButton").GetComponent<Button>().onClick.Invoke();
                yield return null;
                Assert.IsNotNull(GameObject.Find("ControllerMapButton"), "back to the pause menu");
                PlayerMenuUI.Instance.Close();
                yield return new WaitForSecondsRealtime(.3f);

                // The first ticket names the button that swings, and the tickets the rest.
                yield return null;
                var ticket = GameObject.Find("Ability_ATTACK");
                Assert.IsNotNull(ticket);
                Assert.AreEqual(GameControls.AttackLabel, ticket.transform.Find("Input").GetComponent<Text>().text, "the ticket has to name the button that swings");

                // ---- His flashlight is on the stick press now, the same as a guest's.
                Assert.IsFalse(diddy.IsFlashlightOn.Value);
                var press = new GamepadState().WithButton(GamepadButton.RightStick);
                yield return PadFrames(pad, press, 1);
                yield return PadFrames(pad, new GamepadState(), 2);
                yield return Until(() => diddy.IsFlashlightOn.Value, "the stick press's flashlight", 2);
                diddy.ToggleFlashlightServerRpc();
                yield return Until(() => !diddy.IsFlashlightOn.Value, "flashlight off again", 2);

                // A slot he can't use (the pink before halftime, in a new match) says so and changes nothing.
                Assert.IsFalse(match.PinkOpen);
                diddy.WheelStatus(WeaponSlot.Pink, out bool pinkReady);
                Assert.IsFalse(pinkReady);

                // ---- Lock on: a guest in view, the left trigger holds the camera on them for as long as it's held.
                yield return GameSeconds(1f);
                floor = SocialFloor();
                yield return Place(diddy, SocialSpot(0f, -8f), 0f);
                yield return Place(guest, SocialSpot(3.5f, -2f), 180f);
                Still(guest);
                Aim(diddy, 0f, 8f);
                yield return PadFrames(pad, new GamepadState(), 2);
                Assert.AreEqual(guest, diddy.LockOnCandidate(), "the guest is what a press would lock on to");
                var focus = new GamepadState { leftTrigger = 1f };
                yield return PadFrames(pad, focus, 3);
                Assert.AreEqual(guest, diddy.LockOnTarget, "locked on");
                yield return PadFrames(pad, focus, 6);
                float settle = Time.unscaledTime + .3f;
                while (Time.unscaledTime < settle) { InputSystem.QueueStateEvent(pad, focus); yield return null; }
                var mark = GameObject.Find("Lock on mark").GetComponent<HudStrokes>();
                Assert.IsTrue(mark.enabled, "corners round the guest");
                Assert.Greater(mark.rectTransform.sizeDelta.y, 46f, "sized to them");
                if (CanCapture) CaptureMenu("lock_on_mark", "Oil Arsenal HUD");
                float wanted = LockOnRules.YawTo(diddy.transform.position, guest.transform.position);
                float turned = Time.unscaledTime + 2f;
                while (Time.unscaledTime < turned && Mathf.Abs(Mathf.DeltaAngle((float)yawField.GetValue(diddy), wanted)) >= 4f) { InputSystem.QueueStateEvent(pad, focus); yield return null; }
                Assert.Less(Mathf.Abs(Mathf.DeltaAngle((float)yawField.GetValue(diddy), wanted)), 4f, "the camera turned to them");
                Assert.AreEqual(guest, diddy.TouchOilTarget(), "the oil gun goes where the lock is");
                yield return PadFrames(pad, new GamepadState(), 2);
                Assert.IsNull(diddy.LockOnTarget, "letting go lets go");

                // ---- A guest's wheel is theirs.
                Assert.Contains(WeaponSlot.FreezeRay, WeaponWheelRules.Slots(false));
                guest.WheelStatus(WeaponSlot.FreezeRay, out bool freeze);
                Assert.IsFalse(freeze, "nothing to freeze with until they find one");
            }
            finally { if (pad != null) InputSystem.RemoveDevice(pad); if (floor != null) Object.Destroy(floor); }
        }

        // A guest's buttons, in a real solo match with a real (virtual) pad.
        [UnityTest, Timeout(600000)]
        public IEnumerator PadGuestButtonsDoWhatTheMapSays()
        {
            Gamepad pad = null;
            try
            {
                UnityEngine.SceneManagement.SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
                var host = SessionController.Instance.StartSoloAsync("DetroitNeighborhood", SoloRole.Survivor, SoloDifficulty.Easy, 1, 18859, practice: true);
                yield return Until(() => host.IsCompleted, "Host startup timed out");
                Assert.IsTrue(host.Result.success, host.Result.errorMessage);
                yield return UntilNeighborhoodLoaded();
                var match = MatchStateNetwork.Instance;
                yield return Until(() => match.Phase.Value == MatchPhase.Playing, "the practice match never started", 60);
                var guest = NetworkPlayerCharacter.LocalPlayer;
                Assert.AreEqual(PlayerRole.Survivor, guest.Role.Value);
                pad = InputSystem.AddDevice<Gamepad>();
                pad.MakeCurrent();
                yield return PadFrames(pad, new GamepadState(), 3);
                yield return GameSeconds(1f);

                // ---- The bumper dodges; the left stick's click does nothing for a guest.
                yield return PadFrames(pad, new GamepadState().WithButton(GamepadButton.LeftStick), 1);
                yield return PadFrames(pad, new GamepadState(), 3);
                Assert.IsFalse(guest.IsDodging, "a stick clicked by accident can't throw a guest around");
                yield return PadFrames(pad, new GamepadState { leftStick = Vector2.up }.WithButton(GamepadButton.RightShoulder), 1);
                yield return Until(() => guest.IsDodging, "the bumper dodges", 2);
                yield return Until(() => !guest.IsDodging, "the dodge ends", 4);
                yield return PadFrames(pad, new GamepadState(), 2);

                // ---- The left trigger aims: the view zooms and the crosshair comes up.
                var focus = new GamepadState { leftTrigger = 1f };
                float until = Time.unscaledTime + .6f;
                while (Time.unscaledTime < until) { InputSystem.QueueStateEvent(pad, focus); yield return null; }
                Assert.IsTrue(guest.HangoutAiming, "held: aiming");
                yield return PadFrames(pad, new GamepadState(), 2);

                // ---- The right trigger fires what's in hand, without a trip to the wheel first.
                guest.FreezeCharges.Value = 3;
                yield return GameSeconds(.5f);
                yield return Until(() => !guest.ActionBusy, "hands free", 3);
                yield return PadFrames(pad, new GamepadState { rightTrigger = 1f }, 1);
                yield return PadFrames(pad, new GamepadState(), 1);
                yield return Until(() => guest.FreezeCharges.Value < 3, "the trigger fires the freeze ray", 3);
                Assert.AreEqual(WeaponSlot.FreezeRay, guest.PadFireSlot);

                // ---- Square is the bat, whatever the wheel last picked.
                guest.BatDurability.Value = 3;
                yield return GameSeconds(.8f);
                yield return Until(() => !guest.ActionBusy, "hands free", 4);
                uint sequence = guest.ActionState.Value.sequence;
                yield return PadFrames(pad, new GamepadState().WithButton(GamepadButton.West), 1);
                yield return PadFrames(pad, new GamepadState(), 1);
                yield return Until(() => guest.ActionState.Value.sequence != sequence, "Square swings the bat", 3);
                Assert.AreEqual(SurvivorWeapon.Bat, guest.EquippedSurvivorWeapon.Value);

                // ---- The wheel picks what the trigger fires.
                guest.TimeCharges.Value = 2;
                guest.WheelStatus(WeaponSlot.TimeGun, out bool timeReady);
                yield return GameSeconds(.3f);
                var wheel = new GamepadState().WithButton(GamepadButton.LeftShoulder);
                var slots = guest.WheelSlots;
                int time = System.Array.IndexOf(slots, WeaponSlot.TimeGun);
                var pointed = wheel; pointed.rightStick = Point(time, slots.Length);
                until = Time.unscaledTime + WeaponWheelRules.HoldSeconds + .1f;
                while (Time.unscaledTime < until) { InputSystem.QueueStateEvent(pad, pointed); yield return null; }
                yield return PadFrames(pad, pointed, 2);
                if (CanCapture) CaptureMenu("weapon_wheel_guest", "Weapon wheel HUD");
                yield return PadFrames(pad, new GamepadState(), 2);
                Assert.AreEqual(WeaponSlot.TimeGun, guest.PadFireSlot, "fire is the time gun now");

                // ---- A tap of the map button is the map; holding it is the emotes.
                var share = new GamepadState().WithButton(GamepadButton.Select);
                yield return PadFrames(pad, share, 1);
                yield return PadFrames(pad, new GamepadState(), 2);
                Assert.IsTrue(PlayerMenuUI.IsOpen, "a tap opens the map");
                if (CanCapture) CaptureMenu("pad_map_guest");
                yield return PadFrames(pad, share, 1);
                yield return PadFrames(pad, new GamepadState(), 2);
                Assert.IsFalse(PlayerMenuUI.IsOpen, "and a tap shuts it");
                yield return new WaitForSecondsRealtime(.3f);
                until = Time.unscaledTime + PadLayout.MapTapSeconds + .15f;
                while (Time.unscaledTime < until) { InputSystem.QueueStateEvent(pad, share); yield return null; }
                Assert.IsTrue(guest.EmoteWheelOpen, "held: the emotes");
                yield return PadFrames(pad, new GamepadState(), 2);
                Assert.IsFalse(PlayerMenuUI.IsOpen, "and letting go of a hold doesn't also open the map");
            }
            finally { if (pad != null) InputSystem.RemoveDevice(pad); SoloMatch.End(); }
        }

        private IEnumerator Drill(Gamepad pad, PracticeHud hud)
        {
            int steps = hud.StepCount;
            for (int guard = 0; guard < steps + 2 && !hud.Finished; guard++)
            {
                int at = hud.Index;
                var step = hud.Current;
                var state = new GamepadState();
                switch (step.check)
                {
                    case PracticeCheck.Move: state.leftStick = Vector2.up; break;
                    case PracticeCheck.Look: state.rightStick = Vector2.right; break;
                    case PracticeCheck.Sprint: state.leftStick = Vector2.up; state = state.WithButton(GamepadButton.LeftStick); break;
                    case PracticeCheck.Jump: state = state.WithButton(GamepadButton.South); break;
                    case PracticeCheck.Crouch: state = state.WithButton(GamepadButton.East); break;
                    case PracticeCheck.Use: state = state.WithButton(GamepadButton.North); break;
                    case PracticeCheck.Swing: state = state.WithButton(GamepadButton.West); break;
                    case PracticeCheck.Fire: state.rightTrigger = 1f; break;
                    case PracticeCheck.Focus: state.leftTrigger = 1f; break;
                    case PracticeCheck.Item: state = state.WithButton(GamepadButton.RightShoulder); break;
                    case PracticeCheck.Vision: state = state.WithButton(GamepadButton.DpadUp); break;
                    case PracticeCheck.Wheel: state.rightStick = Vector2.up; state = state.WithButton(GamepadButton.LeftShoulder); break;
                    case PracticeCheck.Map: state = state.WithButton(GamepadButton.Select); break;
                }
                bool held = step.check == PracticeCheck.Move || step.check == PracticeCheck.Look || step.check == PracticeCheck.Focus || step.check == PracticeCheck.Wheel;
                float until = Time.unscaledTime + (held ? 1.5f : 0f);
                do { InputSystem.QueueStateEvent(pad, state); yield return null; } while (Time.unscaledTime < until);
                yield return PadFrames(pad, state, 1);
                yield return PadFrames(pad, new GamepadState(), 2);
                if (step.check == PracticeCheck.Map)
                {
                    Assert.IsTrue(PlayerMenuUI.IsOpen, "the map step opens the map");
                    yield return PadFrames(pad, new GamepadState().WithButton(GamepadButton.Select), 1);
                    yield return PadFrames(pad, new GamepadState(), 2);
                    Assert.IsFalse(PlayerMenuUI.IsOpen, "and shuts it");
                }
                float done = Time.unscaledTime + 3f;
                while ((hud.Index == at && !hud.Finished) && Time.unscaledTime < done) { InputSystem.QueueStateEvent(pad, new GamepadState()); yield return null; }
                Assert.IsTrue(hud.Index != at || hud.Finished, $"step {at} ({step.title}) never finished");
            }
        }

        private IEnumerator PracticeRunsFor(SoloRole role, ushort port, string suffix)
        {
            var pad = InputSystem.AddDevice<Gamepad>();
            pad.MakeCurrent();
            try
            {
                UnityEngine.SceneManagement.SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
                var host = SessionController.Instance.StartSoloAsync("DetroitNeighborhood", role, SoloDifficulty.Easy, 2, port, practice: true);
                yield return Until(() => host.IsCompleted, "Host startup timed out");
                Assert.IsTrue(host.Result.success, host.Result.errorMessage);
                yield return UntilNeighborhoodLoaded();
                Assert.IsTrue(SoloMatch.Practice);
                var match = MatchStateNetwork.Instance;
                yield return Until(() => match.Phase.Value == MatchPhase.Countdown, "no countdown", 30);
                Assert.Less(match.PhaseTimer.Value, MatchBriefingRules.MinimumCountdown, "no briefing to wait through");
                yield return Until(() => match.Phase.Value == MatchPhase.Playing, "the practice match never started", 30);
                var me = NetworkPlayerCharacter.LocalPlayer;
                yield return PadFrames(pad, new GamepadState(), 3);
                yield return GameSeconds(1f);
                var hud = me.GetComponentInChildren<PracticeHud>();
                Assert.IsNotNull(hud, "the drill card is up");
                Assert.AreEqual(PracticeRules.Steps(role == SoloRole.Hunter).Length, hud.StepCount, "for the right side");
                if (CanCapture) CaptureMenu("practice_card" + suffix, "Practice HUD");

                // The AI Diddy stands still, so a guest can take their time.
                if (role == SoloRole.Survivor)
                {
                    NetworkPlayerCharacter diddy = null;
                    foreach (var actor in NetworkPlayerCharacter.MechanicsActors) if (actor != null && actor.Role.Value == PlayerRole.Hunter) diddy = actor;
                    Assert.IsNotNull(diddy);
                    Vector3 from = diddy.transform.position;
                    yield return GameSeconds(2f);
                    Assert.Less(Vector3.Distance(from, diddy.transform.position), .5f, "practice's Diddy doesn't hunt");
                }

                yield return Drill(pad, hud);
                Assert.IsTrue(hud.Finished, "every step done");
                if (CanCapture) CaptureMenu("practice_done" + suffix, "Practice HUD");
            }
            finally { InputSystem.RemoveDevice(pad); SoloMatch.End(); }
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator PracticeYardWalksAGuestThroughTheButtons()
        {
            yield return PracticeRunsFor(SoloRole.Survivor, 18860, "_guest");
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator PracticeYardWalksDiddyThroughTheButtons()
        {
            yield return PracticeRunsFor(SoloRole.Hunter, 18861, "_diddy");
        }

        private static void CheckBriefingFits()
        {
            Canvas.ForceUpdateCanvases();
            foreach (var text in GameObject.Find("Match briefing canvas").GetComponentsInChildren<Text>())
                if (!string.IsNullOrEmpty(text.text) && text.horizontalOverflow == HorizontalWrapMode.Wrap)
                    Assert.LessOrEqual(text.preferredHeight, text.rectTransform.rect.height + 2f, $"Briefing text must fit: {text.text}");
        }

        private IEnumerator BriefingRunsFor(SoloRole role, string headline, string suffix, ushort port)
        {
            // The briefing screen is what a player gets with the pre-match scene switched off (or on a map without one).
            bool scene = MatchCutsceneDirector.EnabledPreference;
            MatchCutsceneDirector.EnabledPreference = false;
            try
            {
                UnityEngine.SceneManagement.SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
                var host = SessionController.Instance.StartSoloAsync("DetroitNeighborhood", role, SoloDifficulty.Normal, 1, port);
                yield return Until(() => host.IsCompleted, "Host startup timed out");
                Assert.IsTrue(host.Result.success, host.Result.errorMessage);
                yield return UntilNeighborhoodLoaded();
                var match = MatchStateNetwork.Instance;
                yield return Until(() => match.Phase.Value == MatchPhase.Countdown, "the solo lobby never started its countdown", 30);
                var hud = Object.FindFirstObjectByType<MatchBriefingHud>();
                Assert.IsNotNull(hud, "the briefing is on the presenter");
                Assert.GreaterOrEqual(match.PhaseTimer.Value, MatchBriefingRules.MinimumCountdown, "there's time to read it");
                yield return Until(() => hud.Showing, "the briefing never came up", 3);
                Assert.AreEqual(headline, hud.Title);
                yield return Until(() => hud.StepsIn >= 1, "the first step", 3);
                yield return Until(() => hud.StepsIn >= 3, "all three steps", 12);
                yield return Until(() => hud.Closer.Length > 0, "the send-off", 6);
                yield return new WaitForSecondsRealtime(.5f);
                CheckBriefingFits();
                if (CanCapture) CaptureMenu("match_briefing" + suffix, "Match briefing canvas");
                yield return Until(() => !hud.Showing, "the briefing gets out of the way of the 3-2-1", 12);
                Assert.Greater(match.PhaseTimer.Value, 0f, "before the match starts");
                yield return Until(() => match.Phase.Value == MatchPhase.Playing, "and the match starts on time", 6);
                Assert.AreEqual(role == SoloRole.Hunter ? PlayerRole.Hunter : PlayerRole.Survivor, NetworkPlayerCharacter.LocalPlayer.Role.Value, "the briefing told the truth");
            }
            finally { SoloMatch.End(); MatchCutsceneDirector.EnabledPreference = scene; }
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator BriefingTellsAGuestWhatTheyreDoing()
        {
            yield return BriefingRunsFor(SoloRole.Survivor, "YOU'RE A CIA OPERATIVE", "_guest", 18854);
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator BriefingFitsATouchScreen()
        {
            TouchControls.EditorForce = true;
            try { yield return BriefingRunsFor(SoloRole.Survivor, "YOU'RE A CIA OPERATIVE", "_guest_phone", 18858); }
            finally { TouchControls.EditorForce = false; TouchControls.Reset(); }
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator BriefingTellsDiddyWhatHesDoing()
        {
            yield return BriefingRunsFor(SoloRole.Hunter, "YOU'RE DIDDY", "_diddy", 18855);
        }

        // Every prop where receipts really turn up: how big the spots let it be, that it never sits on its own floor point, and that
        // somebody can still reach that point. Writes the numbers and a shot of each prop, a guest beside it for scale.
        [UnityTest, Timeout(900000)]
        public IEnumerator EvidenceStandsClearOfWhereGuestsWalkUp()
        {
            yield return StartExpandedMatch(18856);
            var hunter = NetworkPlayerCharacter.LocalPlayer;
            var stage = new GameObject("Evidence survey").transform;
            var spots = MapLandmarks.Stashes.Select(s => s.position).ToList();
            var lines = new List<string>();
            var scales = new List<float>();
            int spot = 0, bad = 0;
            Vector3 roomy = default;
            foreach (var position in spots)
            {
                if (!UnityEngine.AI.NavMesh.SamplePosition(position, out var hit, 2f, UnityEngine.AI.NavMesh.AllAreas)) continue;
                int item = spot++ % ReceiptRules.ItemNames.Length;
                bool solid = EvidenceStaging.FindSpot(item, hit.position, item, out Vector3 at, out float yaw, out float scale);
                if (solid && scale >= 1f) roomy = hit.position;
                scales.Add(solid ? scale : 0f);
                lines.Add($"{ReceiptRules.ItemName(item)} at {hit.position}: {(solid ? "scale " + scale : "NO ROOM (small, no collision)")} off the point by {Vector3.Distance(at, hit.position):0.0}");
                if (solid)
                {
                    var box = EvidenceModels.Solid(item);
                    var local = Quaternion.Inverse(Quaternion.Euler(0f, yaw, 0f)) * (hit.position - at);
                    if (Mathf.Abs(local.x - box.center.x * scale) < box.extents.x * scale && Mathf.Abs(local.z - box.center.z * scale) < box.extents.z * scale) bad++;
                }
            }
            string folder = "Recordings/ControlsBriefing_2026-11-05";
            Directory.CreateDirectory(folder);
            lines.Insert(0, $"{scales.Count} spots: full {scales.Count(s => s >= 1f)}, .85 {scales.Count(s => s == .85f)}, .7 {scales.Count(s => s == .7f)}, .55 {scales.Count(s => s == .55f)}, no room {scales.Count(s => s == 0f)}");
            File.WriteAllLines(Path.Combine(folder, "evidence_spots.txt"), lines);
            Assert.AreEqual(0, bad, "a prop's solid part must never cover the spot a guest walks up to");
            Assert.Greater(scales.Count(s => s >= .85f), scales.Count / 2, "most spots show it big: " + lines[0]);

            // The staged prop: solid where it says, and the reach for its prompt covers it.
            Assert.AreNotEqual(default(Vector3), roomy);
            yield return Place(hunter, roomy + Vector3.forward * 30f, 0f);
            var staged = EvidenceStaging.Stage(stage, 7, roomy, 7);
            yield return null;
            var body = staged.root.Find("Evidence body");
            Assert.IsNotNull(body, "stands solid where there's room");
            Assert.IsFalse(StaticScenery.IsStatic(body.GetComponent<Collider>()), "and doesn't count as scenery, or the next prop's spot would depend on what came out first");
            Assert.IsNotNull(body.GetComponent<UnityEngine.AI.NavMeshObstacle>(), "routes go round it");
            Assert.IsNotNull(staged.finder, "it has the viewfinder, which nothing you can pick up does");
            Object.Destroy(stage.gameObject);

            // Diddy smashes one that's really out: it comes down rather than blinking out.
            var match = MatchStateNetwork.Instance;
            yield return Until(() => Enumerable.Range(0, match.Receipts.Count).Any(i => match.Receipts[i].state == ReceiptState.Available), "a receipt is out", 10);
            int smash = Enumerable.Range(0, match.Receipts.Count).First(i => match.Receipts[i].state == ReceiptState.Available);
            yield return GameSeconds(.2f);
            yield return Place(hunter, OnFloor(match.Receipts[smash].position), 0f);
            Assert.IsTrue(match.CanGrabReceipt(hunter, smash), "Diddy can reach it from where a guest walks up");
            StringAssert.Contains("Destroy", GameObject.Find("Receipt_" + smash).GetComponent<ReceiptProp>().GetPromptText(hunter));
            match.InteractReceiptServer(hunter, smash);
            yield return Until(() => Object.FindFirstObjectByType<EvidenceCollapse>() != null, "the prop collapses", 2);
            yield return Until(() => Object.FindFirstObjectByType<EvidenceCollapse>() == null, "and the wreck clears", 8);
        }

        // Opt-in: every prop on a bare floor beside a guest for scale, then a Starlink. Recordings/ControlsBriefing_2026-11-05/*.png
        [Explicit("Writes review images; not part of the regular suite")]
        [UnityTest, Timeout(900000)]
        public IEnumerator EvidenceLineupReviewShots()
        {
            yield return StartExpandedMatch(18857);
            var guest = BotSurvivor();
            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.transform.position = new Vector3(600f, 20f, 600f); floor.transform.localScale = new Vector3(8f, 1f, 8f);
            Physics.SyncTransforms();
            var lamp = new GameObject("Review lamp").AddComponent<Light>();
            lamp.type = LightType.Directional; lamp.intensity = .55f; lamp.transform.rotation = Quaternion.Euler(50f, 200f, 0f);
            var darkFloor = new Material(floor.GetComponent<Renderer>().sharedMaterial); darkFloor.color = new Color(.2f, .2f, .22f); floor.GetComponent<Renderer>().sharedMaterial = darkFloor;
            var stage = new GameObject("Evidence lineup").transform;
            string folder = "Recordings/ControlsBriefing_2026-11-05";
            yield return Place(NetworkPlayerCharacter.LocalPlayer, new Vector3(620f, 20.54f, 620f), 0f);
            Vector3 point = new Vector3(600f, 20f, 600f);
            for (int item = 0; item < ReceiptRules.ItemNames.Length; item++)
            {
                var staged = EvidenceStaging.Stage(stage, item, point, item);
                Vector3 front = staged.root.rotation * Vector3.forward, centre = staged.centre;
                // Beside the prop, a little in front of it, so you can see how big it is.
                yield return Place(guest, staged.root.position + Vector3.up * .54f - staged.root.right * (EvidenceModels.Footprint(item).x + .55f) + front * .3f, staged.root.eulerAngles.y);
                yield return GameSeconds(.2f);
                float reach = Mathf.Max(EvidenceModels.Height(item), EvidenceModels.Footprint(item).x * 2f + 1.2f);
                Vector3 from = centre + (front * 1.9f - staged.root.right * .35f + Vector3.up * .3f).normalized * (reach * 1.35f + 1.3f);
                var view = new GameObject("Review view").transform; view.position = from;
                staged.Animate(Time.time, view);
                yield return EvidenceShot(folder, $"evidence_{item}_{ReceiptRules.ItemName(item).Replace(' ', '_')}", centre, from, 42);
                Object.Destroy(view.gameObject); Object.Destroy(staged.root.gameObject);
                yield return null;
            }
            var starlink = ReceiptWorldPresenter.BuildStarlink(stage);
            starlink.position = point; starlink.rotation = Quaternion.Euler(0f, 200f, 0f);
            yield return EvidenceShot(folder, "starlink", point + Vector3.up * 1.4f, point + new Vector3(1.6f, 1.9f, -4.4f), 42);
            Object.Destroy(stage.gameObject); Object.Destroy(floor); Object.Destroy(lamp.gameObject);
        }

        private static IEnumerator EvidenceShot(string folder, string name, Vector3 focus, Vector3 from, float fov)
        {
            Directory.CreateDirectory(folder);
            var go = new GameObject("Review camera"); var cam = go.AddComponent<Camera>();
            cam.fieldOfView = fov; cam.nearClipPlane = .05f; cam.farClipPlane = 120f;
            go.transform.position = from; go.transform.LookAt(focus);
            go.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>().renderPostProcessing = true;
            yield return null;
            foreach (var face in Object.FindObjectsByType<FaceCamera>(FindObjectsSortMode.None))
            {
                Vector3 away = face.transform.position - from; away.y = 0f;
                if (away.sqrMagnitude > .01f) face.transform.rotation = Quaternion.LookRotation(away);
            }
            var rt = new RenderTexture(960, 540, 24);
            cam.targetTexture = rt; cam.Render(); cam.Render();
            var prev = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(960, 540, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 960, 540), 0, 0); tex.Apply();
            RenderTexture.active = prev; cam.targetTexture = null;
            File.WriteAllBytes(Path.Combine(folder, name + ".jpg"), tex.EncodeToJPG(85));
            Object.Destroy(tex); rt.Release(); Object.Destroy(rt); Object.Destroy(go);
        }
    }
}
#endif
