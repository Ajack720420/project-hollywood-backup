#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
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
    /// <summary>
    /// The close-range automatic lock (LockOnRules) in a real solo match, driven by a virtual controller through the real input path:
    /// when it comes on, what stops it (range, cover from the camera or from Diddy's eyes, a sliver, hiding; X-ray is no help), and how
    /// the player gets the camera back. The numbers it measures go to the log as [AutoLock] lines.
    /// </summary>
    public sealed partial class ControllerMenuPlayTests
    {
        private const float AutoLockDiddyZ = -8f;
        private static readonly GamepadState PadRest = new GamepadState();
        private static readonly GamepadState PadFocus = new GamepadState { leftTrigger = 1f };

        // A spot on the social test floor, measured from where Diddy stands looking up it (+Z).
        private static Vector3 Ahead(float forward, float side = 0f) => SocialSpot(side, AutoLockDiddyZ + forward);

        private static float CameraYawOf(NetworkPlayerCharacter player) =>
            (float)typeof(NetworkPlayerCharacter).GetField("_localCameraYaw", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(player);

        private static float YawOffTarget(NetworkPlayerCharacter diddy, NetworkPlayerCharacter guest) =>
            Mathf.Abs(Mathf.DeltaAngle(CameraYawOf(diddy), LockOnRules.YawTo(diddy.transform.position, guest.transform.position)));

        private static void Put(NetworkPlayerCharacter guest, Vector3 spot)
        {
            guest.TeleportServer(spot, 180f);
            guest.SetBotInputServer(Vector2.zero, 180f, false);
            Physics.SyncTransforms();
        }

        // A wait on game time fails with the state rather than hanging if game time has stopped.
        private static void GameTimeStillRuns(float giveUpAt)
        {
            if (Time.realtimeSinceStartup < giveUpAt) return;
            Assert.Fail($"game time has stopped: time scale {Time.timeScale}, solo paused {SoloMatch.Paused}, menu {PlayerMenuUI.IsOpen}, photo mode {PhotoMode.Active}, frame {Time.frameCount}, phase {MatchStateNetwork.Instance?.Phase.Value}");
        }

        // Game time with the pad held like this.
        private static IEnumerator PadFor(Gamepad pad, GamepadState state, float seconds)
        {
            float until = Time.time + seconds, giveUpAt = Time.realtimeSinceStartup + seconds + 30f;
            int frames = Time.frameCount + 2;
            while (Time.time < until || Time.frameCount < frames) { GameTimeStillRuns(giveUpAt); InputSystem.QueueStateEvent(pad, state); yield return null; }
        }

        private static IEnumerator NeverLocks(Gamepad pad, NetworkPlayerCharacter diddy, GamepadState state, float seconds, string why)
        {
            float until = Time.time + seconds, giveUpAt = Time.realtimeSinceStartup + seconds + 30f;
            int frames = Time.frameCount + 3;
            while (Time.time < until || Time.frameCount < frames)
            {
                GameTimeStillRuns(giveUpAt);
                InputSystem.QueueStateEvent(pad, state);
                Assert.IsNull(diddy.LockOnTarget, why);
                yield return null;
            }
        }

        private static GameObject Solid(List<GameObject> scenery, string name, Vector3 centre, Vector3 size)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name; go.transform.position = centre; go.transform.localScale = size;
            Physics.SyncTransforms();
            scenery.Add(go);
            return go;
        }

        // A wall across the floor, between these X positions, at this Z.
        private static GameObject WallAcross(List<GameObject> scenery, string name, float x0, float x1, float z) =>
            Solid(scenery, name, new Vector3((x0 + x1) * .5f, 22.5f, z), new Vector3(x1 - x0, 4f, .1f));

        private static void RemoveCover(List<GameObject> scenery)
        {
            foreach (var go in scenery) if (go != null && go.name != "Hangout social test floor") { go.SetActive(false); Object.Destroy(go); }
            scenery.RemoveAll(go => go == null || go.name != "Hangout social test floor");
            Physics.SyncTransforms();
        }

        // Where the line from a viewpoint to a point crosses the plane at this Z.
        private static float CrossX(Vector3 from, Vector3 to, float z) => from.x + (to.x - from.x) * (z - from.z) / (to.z - from.z);

        private static bool LineClear(Vector3 from, Vector3 to, NetworkPlayerCharacter diddy, NetworkPlayerCharacter guest) =>
            GameplayPhysics.HasLineOfSight(from, to, diddy.transform, guest.transform);

        private static Vector3 Eye(NetworkPlayerCharacter diddy) => diddy.transform.position + Vector3.up * LockOnRules.EyeHeight;

        private IEnumerator StartAutoLockMatch(ushort port, int guests, SoloRole role, bool practice = true)
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            var host = SessionController.Instance.StartSoloAsync("DetroitNeighborhood", role, SoloDifficulty.Easy, guests, port, practice: practice);
            yield return Until(() => host.IsCompleted, "Host startup timed out");
            Assert.IsTrue(host.Result.success, host.Result.errorMessage);
            yield return UntilNeighborhoodLoaded();
            var match = MatchStateNetwork.Instance;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "the match never started", 90);
        }

        // A press that does nothing to Diddy, so the pad is what's in use.
        private static IEnumerator UsePad(Gamepad pad)
        {
            yield return PadFrames(pad, PadRest.WithButton(GamepadButton.East), 1);
            yield return PadFrames(pad, PadRest, 2);
            Assert.IsTrue(GameControls.UsingController, "the pad is what's in use");
        }

        private static List<NetworkPlayerCharacter> StillGuests(int least)
        {
            var guests = NetworkPlayerCharacter.MechanicsActors.Where(a => a != null && a.Role.Value == PlayerRole.Survivor).ToList();
            Assert.GreaterOrEqual(guests.Count, least, "guests in the match");
            foreach (var guest in guests) { Still(guest); guest.SetBotInputServer(Vector2.zero, 0f, false); }
            return guests;
        }

        // Diddy at the near end of the floor looking up it, every guest far off, nothing locked or remembered.
        private static IEnumerator AutoLockStage(Gamepad pad, NetworkPlayerCharacter diddy, List<NetworkPlayerCharacter> guests)
        {
            yield return PadFrames(pad, PadRest, 1);
            for (int i = 0; i < guests.Count; i++) Put(guests[i], SocialSpot(-14f + i * 2f, 15f));
            yield return Place(diddy, Ahead(0f), 0f);
            Aim(diddy, 0f, 8f);
            yield return PadFor(pad, PadRest, LockOnRules.AutoRefusalSeconds + LockOnRules.AutoRelockSeconds + .1f);
            Assert.IsNull(diddy.LockOnTarget, "nobody in reach to lock on to");
        }

        private static IEnumerator LocksOnto(Gamepad pad, NetworkPlayerCharacter diddy, NetworkPlayerCharacter guest, string why)
        {
            float start = Time.realtimeSinceStartup;
            while (diddy.LockOnTarget != guest && Time.realtimeSinceStartup < start + 6f) { InputSystem.QueueStateEvent(pad, PadRest); yield return null; }
            Assert.AreEqual(guest, diddy.LockOnTarget, why);
            Assert.IsTrue(diddy.LockOnIsAuto, "with nothing pressed: " + why);
        }

        private static IEnumerator LetsGo(Gamepad pad, NetworkPlayerCharacter diddy, GamepadState state, string why, float seconds = 6f)
        {
            float start = Time.realtimeSinceStartup;
            while (diddy.LockOnTarget != null && Time.realtimeSinceStartup < start + seconds) { InputSystem.QueueStateEvent(pad, state); yield return null; }
            Assert.IsNull(diddy.LockOnTarget, why);
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator AutoLockComesOnInPlainSightAndGivesTheCameraBack()
        {
            Gamepad pad = null;
            var scenery = new List<GameObject>();
            try
            {
                yield return StartAutoLockMatch(18871, 2, SoloRole.Hunter);
                pad = InputSystem.AddDevice<Gamepad>();
                pad.MakeCurrent();
                var diddy = NetworkPlayerCharacter.LocalPlayer;
                Assert.AreEqual(PlayerRole.Hunter, diddy.Role.Value);
                var guests = StillGuests(2);
                var guest = guests[0]; var other = guests[1];
                scenery.Add(SocialFloor());
                typeof(ControlHints).GetField("_free", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, 0);
                yield return UsePad(pad);
                yield return AutoLockStage(pad, diddy, guests);

                // ---- Past its reach but in the trigger's: nothing happens by itself.
                Put(guest, Ahead(LockOnRules.AutoRange + 1f));
                yield return NeverLocks(pad, diddy, PadRest, .6f, "too far to lock on by itself");
                Assert.AreEqual(guest, diddy.LockOnCandidate(), "the trigger could reach them");

                // ---- Right in front, a step closer: it comes on after a moment, with nothing pressed.
                Put(guest, Ahead(LockOnRules.AutoRange - .5f));
                float placed = Time.time;
                yield return LocksOnto(pad, diddy, guest, "a guest right in front, in plain sight");
                float took = Time.time - placed;
                Debug.Log($"[AutoLock] directly in front at {LockOnRules.AutoRange - .5f:0.0} m: locked {took:0.00} s after coming into view");
                Assert.GreaterOrEqual(took, LockOnRules.AutoAcquireSeconds - .001f, "not before a moment's clear view");

                // The red brackets and the name are the trigger's, and the hint says how to get the camera back.
                yield return PadFor(pad, PadRest, .2f);
                var mark = GameObject.Find("Lock on mark").GetComponent<HudStrokes>();
                Assert.IsTrue(mark.enabled, "brackets round the guest");
                Assert.Greater(mark.rectTransform.sizeDelta.y, 46f, "sized to them");
                var hint = GameObject.Find("Lock on hint").GetComponent<Text>();
                Assert.IsTrue(hint.enabled, "the first few times it says what's going on");
                Assert.AreEqual(ControlHints.AutoLockLine, hint.text);
                if (CanCapture) CaptureMenu("auto_lock_mark", "Oil Arsenal HUD");

                // The line over the ability tray teaches it too, and fits. So does the guide, and a pause doesn't lose the lock.
                foreach (string count in new[] { "_lock", "_wheel" })
                    typeof(ControlHints).GetField(count, BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, 0);
                yield return PadFor(pad, PadRest, .2f);
                var tray = GameObject.Find("Weapon wheel hint").GetComponent<Text>();
                StringAssert.Contains("AUTO-LOCK", tray.text);
                Assert.LessOrEqual(tray.preferredWidth, tray.rectTransform.rect.width, "the line over the tray fits: " + tray.text);
                PlayerMenuUI.Instance.OpenPause();
                yield return null;
                GameObject.Find("HowToPlayButton").GetComponent<Button>().onClick.Invoke();
                yield return null;
                yield return null;
                if (CanCapture) CaptureMenu("how_to_play_diddy_pad");
                PlayerMenuUI.Instance.Close();
                yield return new WaitForSecondsRealtime(.3f);
                Assert.AreEqual(guest, diddy.LockOnTarget, "a pause doesn't lose the lock");

                // The camera follows them, and the oil gun goes where the lock is.
                Put(guest, Ahead(5f, 3f));
                yield return Until(() => YawOffTarget(diddy, guest) < 4f, "the camera turned to them", 4);
                Assert.AreEqual(guest, diddy.LockOnTarget, "and it stayed on them");
                yield return Until(() => diddy.TouchOilTarget() == guest, "the oil gun goes where the lock is", 4);

                // ---- A small step back doesn't flicker it; too far does lose it, and it stays lost until they're properly close again.
                yield return AutoLockStage(pad, diddy, guests);
                Put(guest, Ahead(8f));
                yield return LocksOnto(pad, diddy, guest, "back in reach");
                Put(guest, Ahead(LockOnRules.AutoHoldRange - .5f));
                float held = Time.time + .6f;
                while (Time.time < held) { Assert.AreEqual(guest, diddy.LockOnTarget, "a step back holds it"); InputSystem.QueueStateEvent(pad, PadRest); yield return null; }
                Put(guest, Ahead(LockOnRules.AutoHoldRange + .6f));
                yield return LetsGo(pad, diddy, PadRest, "too far away loses it", 1.5f);
                yield return NeverLocks(pad, diddy, PadRest, .5f, "and it doesn't come back out there");
                Put(guest, Ahead(LockOnRules.AutoRange + 1f));
                yield return NeverLocks(pad, diddy, PadRest, .6f, "nor between the two ranges");
                Put(guest, Ahead(LockOnRules.AutoRange - 1f));
                yield return LocksOnto(pad, diddy, guest, "and it was never refused: close again locks again");

                // ---- Moving the right stick gives the camera back that very frame, even a touch of it.
                Put(guest, Ahead(6f));
                yield return Until(() => YawOffTarget(diddy, guest) < 2f, "settled on them", 4);
                float yawBefore = CameraYawOf(diddy);
                yield return PadFrames(pad, new GamepadState { rightStick = Vector2.right }, 1);
                Assert.IsNull(diddy.LockOnTarget, "the right stick gives the camera back");
                Assert.Greater(Mathf.DeltaAngle(yawBefore, CameraYawOf(diddy)), 0f, "and the stick is what's turning it now");

                // The same guest, still in view, doesn't grab it straight back.
                yield return NeverLocks(pad, diddy, PadRest, 1f, "not grabbed straight back while they're still in view");
                Assert.IsTrue(ControlHints.AutoLockFrees > 0, "that counts toward the hint having done its job");

                // A real look away and back, and they can lock again.
                float wanted = LockOnRules.YawTo(diddy.transform.position, guest.transform.position);
                float awaySince = Time.realtimeSinceStartup;
                while (Mathf.DeltaAngle(wanted, CameraYawOf(diddy)) < 100f && Time.realtimeSinceStartup < awaySince + 8f)
                { InputSystem.QueueStateEvent(pad, new GamepadState { rightStick = Vector2.right }); yield return null; }
                Assert.GreaterOrEqual(Mathf.DeltaAngle(wanted, CameraYawOf(diddy)), 100f, "the stick turns the camera freely");
                Assert.IsNull(diddy.LockOnTarget);
                awaySince = Time.realtimeSinceStartup;
                while (Mathf.DeltaAngle(wanted, CameraYawOf(diddy)) > 8f && Time.realtimeSinceStartup < awaySince + 8f)
                { Assert.IsNull(diddy.LockOnTarget, "no lock while the stick is moving"); InputSystem.QueueStateEvent(pad, new GamepadState { rightStick = Vector2.left }); yield return null; }
                yield return LocksOnto(pad, diddy, guest, "looked away and brought them back into view");

                // Up or down counts too.
                yield return PadFrames(pad, new GamepadState { rightStick = Vector2.up }, 1);
                Assert.IsNull(diddy.LockOnTarget, "any way the stick moves");

                // ---- The trigger takes an automatic lock over, and letting go gives the camera straight back.
                yield return AutoLockStage(pad, diddy, guests);
                Put(guest, Ahead(7f));
                yield return LocksOnto(pad, diddy, guest, "for the trigger to take over");
                yield return PadFrames(pad, PadFocus, 2);
                Assert.AreEqual(guest, diddy.LockOnTarget, "the same guest");
                Assert.IsFalse(diddy.LockOnIsAuto, "now it's the trigger's");
                Put(guest, Ahead(LockOnRules.AutoHoldRange + 2f));
                yield return PadFor(pad, PadFocus, .4f);
                Assert.AreEqual(guest, diddy.LockOnTarget, "with the trigger's reach");
                Put(guest, Ahead(6f));
                yield return PadFor(pad, PadFocus, .3f);
                yield return PadFrames(pad, PadRest, 2);
                Assert.IsNull(diddy.LockOnTarget, "letting go lets go");
                yield return NeverLocks(pad, diddy, PadRest, 1f, "and auto-lock doesn't take the same guest straight back");

                // The trigger on its own still locks from further than auto-lock reaches.
                yield return AutoLockStage(pad, diddy, guests);
                Put(guest, Ahead(13f));
                yield return PadFor(pad, PadFocus, .6f);
                Assert.AreEqual(guest, diddy.LockOnTarget, "the trigger's own range");
                Assert.IsFalse(diddy.LockOnIsAuto);
                yield return PadFrames(pad, PadRest, 2);

                // ---- A wall sliding across a held lock drops it promptly; gone again, it comes back with nobody touching anything.
                yield return AutoLockStage(pad, diddy, guests);
                Put(guest, Ahead(6f));
                yield return LocksOnto(pad, diddy, guest, "for the wall to break");
                float frame = Time.smoothDeltaTime;
                Solid(scenery, "Wall sliding in", Ahead(3f) + Vector3.up * 2f, new Vector3(12f, 4f, .3f));
                float covered = Time.time;
                yield return LetsGo(pad, diddy, PadRest, "a wall between them loses the lock");
                float dropped = Time.time - covered;
                Debug.Log($"[AutoLock] wall across a held lock: dropped {dropped:0.00} s later (frame {frame:0.000} s)");
                Assert.Less(dropped, LockOnRules.SightCheckSeconds + LockOnRules.BlockedSeconds + .1f + frame * 3f, "promptly");
                yield return NeverLocks(pad, diddy, PadRest, .6f, "nor can it come back through the wall");
                Assert.IsNull(diddy.LockOnCandidate(), "nor can the trigger pick them through it");
                yield return NeverLocks(pad, diddy, PadFocus, .6f, "holding the trigger gets nothing through a wall");
                yield return PadFrames(pad, PadRest, 2);

                // X-ray shows them through it; a lock still wants them in plain sight.
                diddy.XRayCooldown.Value = 0f;
                Assert.IsTrue(diddy.TryXRayServer(), "the X-ray goes on");
                Assert.IsTrue(diddy.XRayOn && diddy.XRayShows(guest), "and shows the guest behind the wall");
                yield return NeverLocks(pad, diddy, PadRest, .6f, "X-ray doesn't lock through a wall");
                Assert.IsNull(diddy.LockOnCandidate(), "nor does it help the trigger");
                RemoveCover(scenery);
                yield return LocksOnto(pad, diddy, guest, "the wall's gone, and they were never refused");

                // ---- Only his eyes blocked (the camera could see them): round a corner he can't see past, it stays off.
                yield return AutoLockStage(pad, diddy, guests);
                Vector3 torso = Ahead(6f) + Vector3.up * LockOnRules.TorsoHeight, eye = Eye(diddy), lens = Camera.main.transform.position;
                Solid(scenery, "Post on his eye line", Vector3.Lerp(eye, torso, .35f), Vector3.one * .2f);
                Assert.IsFalse(LineClear(eye, torso, diddy, guest), "the post is in his way");
                Assert.IsTrue(LineClear(lens, torso, diddy, guest), "and not the camera's");
                Put(guest, Ahead(6f));
                yield return NeverLocks(pad, diddy, PadRest, .6f, "the camera sees them but he can't");
                Assert.IsNull(diddy.LockOnCandidate());
                RemoveCover(scenery);
                yield return LocksOnto(pad, diddy, guest, "post gone");

                // ---- Only the camera's line blocked (he could see them): it stays off.
                yield return AutoLockStage(pad, diddy, guests);
                eye = Eye(diddy); lens = Camera.main.transform.position;
                Solid(scenery, "Post on the camera's line", Vector3.Lerp(lens, torso, .45f), Vector3.one * .2f);
                Assert.IsTrue(LineClear(eye, torso, diddy, guest), "he could see them");
                Assert.IsFalse(LineClear(lens, torso, diddy, guest), "the camera can't");
                Put(guest, Ahead(6f));
                yield return NeverLocks(pad, diddy, PadRest, .6f, "he sees them but the player can't");
                Assert.IsNull(diddy.LockOnCandidate());
                RemoveCover(scenery);
                yield return LocksOnto(pad, diddy, guest, "post gone");

                // ---- A sliver at the edge of cover: their shoulder shows, the middle of them doesn't.
                yield return AutoLockStage(pad, diddy, guests);
                eye = Eye(diddy); lens = Camera.main.transform.position;
                float plane = torso.z - .7f, eyeX = CrossX(eye, torso, plane), lensX = CrossX(lens, torso, plane);
                Vector3 shoulder = LockOnRules.ShoulderFrom(eye, torso);
                float far = torso.x - 12f;
                WallAcross(scenery, "Cover up to their middle", far, Mathf.Max(eyeX, lensX) + .03f, plane);
                Assert.IsFalse(LineClear(eye, torso, diddy, guest) || LineClear(lens, torso, diddy, guest), "the middle of them is covered");
                Assert.IsTrue(LineClear(eye, torso + shoulder, diddy, guest), "a shoulder is showing");
                Put(guest, Ahead(6f));
                yield return NeverLocks(pad, diddy, PadRest, .6f, "a sliver isn't enough");
                Assert.IsNull(diddy.LockOnCandidate(), "nor for the trigger");
                RemoveCover(scenery);

                // Half of them showing is plenty (and proves it's the cover stopping those).
                yield return AutoLockStage(pad, diddy, guests);
                WallAcross(scenery, "Cover short of their middle", far, Mathf.Min(eyeX, lensX) - .03f, plane);
                Assert.IsTrue(LineClear(eye, torso, diddy, guest) && LineClear(lens, torso, diddy, guest), "the middle of them shows");
                Put(guest, Ahead(6f));
                yield return LocksOnto(pad, diddy, guest, "half a guest in plain sight");
                RemoveCover(scenery);

                // A crack: the middle of them lines up through it, nothing else does.
                yield return AutoLockStage(pad, diddy, guests);
                WallAcross(scenery, "Wall left of a crack", far, Mathf.Min(eyeX, lensX) - .02f, plane);
                WallAcross(scenery, "Wall right of a crack", Mathf.Max(eyeX, lensX) + .02f, torso.x + 12f, plane);
                Assert.IsTrue(LineClear(eye, torso, diddy, guest) && LineClear(lens, torso, diddy, guest), "the crack lines up with the middle of them");
                Assert.IsFalse(LineClear(eye, torso + shoulder, diddy, guest) || LineClear(eye, torso - shoulder, diddy, guest), "and shows no shoulder");
                Put(guest, Ahead(6f));
                yield return NeverLocks(pad, diddy, PadRest, .6f, "not through a crack");
                Assert.IsNull(diddy.LockOnCandidate());
                RemoveCover(scenery);

                // ---- Crouched behind something low, the line goes to where their torso really is.
                yield return AutoLockStage(pad, diddy, guests);
                Solid(scenery, "Counter", Ahead(5.3f) + new Vector3(0f, .46f, 0f), new Vector3(8f, 1f, .3f));
                Put(guest, Ahead(6f));
                guest.SetCrouchServer(true);
                Assert.IsTrue(guest.IsCrouching.Value, "crouching");
                yield return NeverLocks(pad, diddy, PadRest, .6f, "crouched down behind a counter");
                guest.SetCrouchServer(false);
                yield return LocksOnto(pad, diddy, guest, "stood up behind it, they show over the top");
                RemoveCover(scenery);

                // ---- Crouched in cover with no light on, they only show right up close. A lit flashlight gives them away.
                yield return AutoLockStage(pad, diddy, guests);
                Solid(scenery, "Desk", Ahead(6f) + Vector3.up, new Vector3(1.4f, .06f, .8f));
                Put(guest, Ahead(6f));
                guest.SetCrouchServer(true);
                yield return Until(() => guest.InCover.Value, "crouched under the desk is cover", 5);
                yield return LetsGo(pad, diddy, PadRest, "going into cover loses the lock", 1f);
                yield return NeverLocks(pad, diddy, PadRest, .6f, "nothing locks on someone in cover from across the room");
                Assert.IsNull(diddy.LockOnCandidate(), "nor can the trigger pick them out");
                guest.IsFlashlightOn.Value = true;
                yield return LocksOnto(pad, diddy, guest, "their own flashlight gives them away");
                guest.IsFlashlightOn.Value = false;
                yield return LetsGo(pad, diddy, PadRest, "light off, gone again", 1f);
                yield return Place(diddy, Ahead(3.5f), 0f);
                Aim(diddy, 0f, 8f);
                yield return LocksOnto(pad, diddy, guest, "right on top of them, cover doesn't help");
                yield return AutoLockStage(pad, diddy, guests);
                RemoveCover(scenery);
                guest.SetCrouchServer(false);
                yield return Until(() => !guest.InCover.Value && !guest.IsCrouching.Value, "back on their feet", 5);

                // ---- A party blackout shortens how far off it works, for the lock on or a new one. A lit flashlight still shows.
                var match = MatchStateNetwork.Instance;
                match.StartPartyEventServer(PartyEvent.Blackout);
                yield return Until(() => MatchStateNetwork.SightFactor < 1f, "the power is out", 3);
                float dark = LockOnRules.AutoRange * MatchStateNetwork.SightFactor, darkHold = LockOnRules.AutoHoldRange * MatchStateNetwork.SightFactor;
                Put(guest, Ahead(dark + .6f));
                yield return NeverLocks(pad, diddy, PadRest, .6f, "too far to make out in a blackout");
                Put(guest, Ahead(dark - .5f));
                yield return LocksOnto(pad, diddy, guest, "close enough even in a blackout");
                Put(guest, Ahead(darkHold + .6f));
                yield return LetsGo(pad, diddy, PadRest, "lost in the dark", 1f);
                guest.IsFlashlightOn.Value = true;
                yield return LocksOnto(pad, diddy, guest, "a lit flashlight still shows");
                guest.IsFlashlightOn.Value = false;
                match.PartyEventLeft.Value = .05f;
                yield return Until(() => match.PartyEventNow.Value == PartyEvent.None, "the lights come back", 5);

                // ---- The Feds' smoke has no collider, but it hides anyone in it or behind it.
                yield return AutoLockStage(pad, diddy, guests);
                match.FedsSmokes.Add(new FedsSmokeSlot { position = Ahead(6f), from = Ahead(6f), thrownAt = MatchClock.Now(match.NetworkManager) - FedsSmokeRules.FlightSeconds - .01d });
                Assert.IsTrue(match.SmokeBlocks(Eye(diddy), Ahead(6f) + Vector3.up), "the cloud is up");
                Put(guest, Ahead(6f));
                yield return NeverLocks(pad, diddy, PadRest, .6f, "no lock through the smoke");
                Assert.IsNull(diddy.LockOnCandidate(), "nor for the trigger");
                match.FedsSmokes.Clear();
                yield return LocksOnto(pad, diddy, guest, "the smoke's gone");

                // ---- Off the menu: a hiding guest and one who signed for him. (The real closet is in the next test.)
                guest.IsHidden.Value = true;
                yield return LetsGo(pad, diddy, PadRest, "hiding loses the lock at once", 1f);
                yield return NeverLocks(pad, diddy, PadRest, .5f, "and a hidden guest doesn't lock");
                guest.IsHidden.Value = false;
                yield return LocksOnto(pad, diddy, guest, "out again");
                guest.IsTraitor.Value = true;
                yield return LetsGo(pad, diddy, PadRest, "his axe won't touch a traitor, so no lock either", 1f);
                yield return NeverLocks(pad, diddy, PadRest, .5f, "nor a new one");
                guest.IsTraitor.Value = false;
                yield return LocksOnto(pad, diddy, guest, "back on the guest list");

                // ---- The weapon wheel borrows the stick: pointing at a slot, and still leaning when it shuts, isn't looking away.
                var pointing = new GamepadState { rightStick = Vector2.up }.WithButton(GamepadButton.LeftShoulder);
                yield return PadFor(pad, pointing, WeaponWheelRules.HoldSeconds + .15f);
                Assert.IsTrue(diddy.WheelOpen, "the wheel is up");
                Assert.AreEqual(guest, diddy.LockOnTarget, "pointing at a slot keeps the lock");
                yield return PadFrames(pad, new GamepadState { rightStick = Vector2.up }, 3);
                Assert.IsFalse(diddy.WheelOpen, "picked");
                Assert.AreEqual(guest, diddy.LockOnTarget, "the stick still coming back to centre keeps it too");
                Assert.IsTrue(diddy.LockOnIsAuto);
                yield return PadFrames(pad, PadRest, 2);
                yield return PadFrames(pad, new GamepadState { rightStick = Vector2.left }, 1);
                Assert.IsNull(diddy.LockOnTarget, "after that the stick is the camera again");

                // ---- A keyboard or mouse in use: not his. It comes back with the pad.
                yield return AutoLockStage(pad, diddy, guests);
                GameControls.ResetDevice();
                yield return PadFrames(pad, PadRest, 2);
                Assert.IsFalse(GameControls.UsingController);
                Put(guest, Ahead(6f));
                yield return NeverLocks(pad, diddy, PadRest, .6f, "controller only");
                yield return UsePad(pad);
                yield return LocksOnto(pad, diddy, guest, "the pad's back");
                GameControls.ResetDevice();
                yield return LetsGo(pad, diddy, PadRest, "off the pad it lets go", 1f);
                yield return UsePad(pad);

                // ---- Stunned he can't do anything about it, so it stays off until he can.
                yield return AutoLockStage(pad, diddy, guests);
                diddy.StunRemaining.Value = 30f; diddy.IsStunned.Value = true;
                Put(guest, Ahead(6f));
                yield return NeverLocks(pad, diddy, PadRest, .6f, "stunned");
                diddy.StunRemaining.Value = 0f; diddy.IsStunned.Value = false;
                yield return LocksOnto(pad, diddy, guest, "recovered");

                // ---- Two in view: the one nearer the middle of the view, whichever is nearer to him.
                yield return AutoLockStage(pad, diddy, guests);
                Put(guest, Ahead(5f, -2.2f));
                Put(other, Ahead(8f, .3f));
                yield return LocksOnto(pad, diddy, other, "the guest nearest the middle of the view, not the nearest guest");
                yield return Until(() => YawOffTarget(diddy, other) < 3f, "settled on them", 4);

                // The trigger, then a flick to the other one and back. A stick pushed while it's held doesn't let go.
                yield return PadFrames(pad, PadFocus, 2);
                Assert.IsFalse(diddy.LockOnIsAuto);
                var flickLeft = PadFocus; flickLeft.rightStick = Vector2.left;
                var flickRight = PadFocus; flickRight.rightStick = Vector2.right;
                yield return PadFrames(pad, flickLeft, 2);
                Assert.AreEqual(guest, diddy.LockOnTarget, "a flick moves the lock to the guest that way");
                yield return PadFrames(pad, PadFocus, 2);
                yield return PadFrames(pad, flickRight, 2);
                Assert.AreEqual(other, diddy.LockOnTarget, "and back");
                yield return PadFrames(pad, PadFocus, 2);

                // A flick won't pick a guest behind cover or in hiding.
                Vector3 toGuest = guest.transform.position - diddy.transform.position;
                Solid(scenery, "Cover in front of the other guest", diddy.transform.position + toGuest * .6f + Vector3.up * 1.6f, Vector3.one * 1.6f);
                yield return PadFrames(pad, flickLeft, 2);
                Assert.AreEqual(other, diddy.LockOnTarget, "no switching to a guest behind cover");
                yield return PadFrames(pad, PadFocus, 2);
                RemoveCover(scenery);
                guest.IsHidden.Value = true;
                yield return PadFrames(pad, flickLeft, 2);
                Assert.AreEqual(other, diddy.LockOnTarget, "nor one who's hiding");
                yield return PadFrames(pad, PadFocus, 2);
                guest.IsHidden.Value = false;
                yield return PadFrames(pad, flickLeft, 2);
                Assert.AreEqual(guest, diddy.LockOnTarget, "out in the open again, they're fair game");
                yield return PadFrames(pad, PadFocus, 2);

                // Let go with both in view: neither snatches the camera straight back.
                yield return PadFrames(pad, PadRest, 2);
                Assert.IsNull(diddy.LockOnTarget, "letting go lets go");
                yield return NeverLocks(pad, diddy, PadRest, 1f, "neither guest grabs it straight back");

                // ---- Running across his view: it picks them up on the way past, follows, and lets go past the hold range.
                yield return AutoLockStage(pad, diddy, guests);
                Put(guest, Ahead(5f, -12f));
                guest.SetBotInputServer(Vector2.up, 90f, false);
                float crossing = Time.realtimeSinceStartup;
                while (diddy.LockOnTarget != guest && Time.realtimeSinceStartup < crossing + 15f) { InputSystem.QueueStateEvent(pad, PadRest); yield return null; }
                Assert.AreEqual(guest, diddy.LockOnTarget, "a guest running across his view");
                Assert.IsTrue(diddy.LockOnIsAuto);
                Debug.Log($"[AutoLock] guest running across at 5 m: locked with them {guest.transform.position.x - 600f:0.0} m off centre");
                yield return Until(() => guest.transform.position.x > 601f, "they keep running", 8);
                Assert.AreEqual(guest, diddy.LockOnTarget, "and it stays on them past the middle");
                Assert.Less(YawOffTarget(diddy, guest), 25f, "with the camera following");
                yield return LetsGo(pad, diddy, PadRest, "running out of hold range loses it", 12f);
                float gone = Vector3.Distance(diddy.transform.position, guest.transform.position);
                guest.SetBotInputServer(Vector2.zero, 90f, false);
                Debug.Log($"[AutoLock] guest running across: lost the lock at {gone:0.0} m");
                Assert.Greater(gone, LockOnRules.AutoHoldRange - .5f, "at the hold range, not before");

                // ---- Caught: down on the floor they're not a target. (Carrying one is the test after next: practice has no signing tables.)
                yield return AutoLockStage(pad, diddy, guests);
                Put(other, Ahead(2f));
                yield return LocksOnto(pad, diddy, other, "before they go down");
                other.DownServer(diddy.OwnerClientId);
                Assert.IsTrue(other.IsDealt, "down");
                yield return LetsGo(pad, diddy, PadRest, "a caught guest loses the lock", 1f);
                yield return NeverLocks(pad, diddy, PadRest, .6f, "and doesn't get a new one");
            }
            finally
            {
                if (pad != null) InputSystem.RemoveDevice(pad);
                foreach (var go in scenery) if (go != null) Object.Destroy(go);
                SoloMatch.End();
            }
        }

        // The map's own walls, doors, closets and props, not test blocks.
        [UnityTest, Timeout(900000)]
        public IEnumerator AutoLockGoesByTheRealDoorsWallsClosetsAndProps()
        {
            Gamepad pad = null;
            var scenery = new List<GameObject>();
            GameObject stage = null;
            DoorInteractable openedDoor = null;
            try
            {
                yield return StartAutoLockMatch(18872, 1, SoloRole.Hunter);
                pad = InputSystem.AddDevice<Gamepad>();
                pad.MakeCurrent();
                var diddy = NetworkPlayerCharacter.LocalPlayer;
                var guests = StillGuests(1);
                var guest = guests[0];
                yield return UsePad(pad);

                // ---- A real closet: locked on the guest in front of it, they step in and the lock goes. X-ray shows them; nothing locks.
                bool closetDone = false;
                foreach (var spot in Object.FindObjectsByType<HidingSpotInteractable>().Where(s => s.IsSpawned && s.accessVolume == null && s.entryPoint != null && s.hiddenPoint != null))
                {
                    if (spot.IsOccupied.Value) continue;
                    Vector3 entry = spot.entryPoint.position + Vector3.up * .05f;
                    Vector3 away = entry - spot.hiddenPoint.position; away.y = 0f;
                    if (away.sqrMagnitude < .01f) continue;
                    Vector3 stand = entry + away.normalized * 4f;
                    if (!Physics.Raycast(stand + Vector3.up * 1.5f, Vector3.down, out var ground, 3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                    stand = ground.point + Vector3.up * .05f;
                    if (!GameplayPhysics.CanOccupy(stand, 1.8f, .4f, diddy.transform)) continue;
                    if (!GameplayPhysics.HasLineOfSight(stand + Vector3.up * LockOnRules.EyeHeight, entry + Vector3.up * LockOnRules.TorsoHeight, null, null)) continue;
                    Put(guest, entry);
                    yield return Place(diddy, stand, 0f);
                    Aim(diddy, LockOnRules.YawTo(stand, entry), 8f);
                    Assert.IsTrue(spot.CanInteract(guest), $"{spot.spotDisplayName}: the guest can hide from the entry point");
                    float until = Time.realtimeSinceStartup + 2.5f;
                    while (diddy.LockOnTarget != guest && Time.realtimeSinceStartup < until) { InputSystem.QueueStateEvent(pad, PadRest); yield return null; }
                    if (diddy.LockOnTarget != guest) continue;   // furniture or the camera's in the way in this room: try another

                    Assert.IsTrue(diddy.LockOnIsAuto);
                    spot.InteractServer(guest);
                    Assert.IsTrue(guest.IsHidden.Value, "in the closet");
                    yield return LetsGo(pad, diddy, PadRest, $"{spot.spotDisplayName}: going into a closet loses the lock", 1f);
                    yield return NeverLocks(pad, diddy, PadRest, .6f, "nothing locks on someone in a closet");
                    Assert.IsNull(diddy.LockOnCandidate(), "nor could the trigger");
                    yield return NeverLocks(pad, diddy, PadFocus, .6f, "and holding the trigger gets nothing");
                    yield return PadFrames(pad, PadRest, 2);
                    diddy.XRayCooldown.Value = 0f;
                    Assert.IsTrue(diddy.TryXRayServer(), "the X-ray goes on");
                    Assert.IsTrue(diddy.XRayShows(guest), "and shows them in the closet");
                    yield return NeverLocks(pad, diddy, PadRest, .8f, "X-ray shows where they are; a lock still wants them in plain sight");
                    Debug.Log($"[AutoLock] closet: {spot.spotDisplayName} at {spot.transform.position}");
                    spot.InteractServer(guest);
                    Assert.IsFalse(guest.IsHidden.Value, "and out again");
                    closetDone = true;
                    break;
                }
                Assert.IsTrue(closetDone, "found a closet with a clear view of it");
                diddy.XRayRemaining.Value = 0f;

                // ---- A real door: shut, nothing gets through it. Open, the guest beyond locks; shut again, the lock goes. A guest beside the doorway is behind real wall.
                bool doorDone = false;
                int tried = 0;
                foreach (var door in Object.FindObjectsByType<DoorInteractable>().Where(d => d.IsSpawned && d.blockingCollider != null && d.hingePivot != null))
                {
                    if (doorDone || tried >= 12) break;
                    Vector3 centre = door.blockingCollider.bounds.center;
                    Vector3 across = centre - door.hingePivot.position; across.y = 0f;
                    if (across.sqrMagnitude < .01f) continue;
                    Vector3 along = across.normalized, normal = Vector3.Cross(Vector3.up, along).normalized;
                    foreach (float side in new[] { 1f, -1f })
                    {
                        if (doorDone) break;
                        Vector3 near = centre + normal * side * 3.6f, beyond = centre - normal * side * 1.6f;
                        if (!Physics.Raycast(near, Vector3.down, out var nearFloor, 3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                        if (!Physics.Raycast(beyond, Vector3.down, out var beyondFloor, 3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                        if (Mathf.Abs(nearFloor.point.y - beyondFloor.point.y) > .4f) continue;
                        Vector3 stand = nearFloor.point + Vector3.up * .05f, far = beyondFloor.point + Vector3.up * .05f;
                        if (!GameplayPhysics.CanOccupy(stand, 1.8f, .4f, diddy.transform) || !GameplayPhysics.CanOccupy(far, 1.8f, .4f, guest.transform)) continue;
                        Vector3 eye = stand + Vector3.up * LockOnRules.EyeHeight, torso = far + Vector3.up * LockOnRules.TorsoHeight;
                        // Nothing but this door on the line, and room behind him for the camera.
                        if (Physics.Raycast(eye, normal * side, 2.4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                        var between = Physics.RaycastAll(eye, (torso - eye).normalized, (torso - eye).magnitude, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                        if (between.Length == 0 || between.Any(hit => !hit.transform.IsChildOf(door.transform) && hit.collider.GetComponentInParent<NetworkPlayerCharacter>() == null)) continue;
                        tried++;

                        door.IsOpen.Value = false;
                        Put(guest, far);
                        yield return Place(diddy, stand, 0f);
                        Aim(diddy, LockOnRules.YawTo(stand, far), 8f);
                        yield return NeverLocks(pad, diddy, PadRest, .7f, $"{door.name}: a shut door hides them");
                        Assert.IsNull(diddy.LockOnCandidate(), $"{door.name}: nor can the trigger pick them through it");
                        openedDoor = door;
                        door.IsOpen.Value = true;
                        yield return Until(() => door.HasTraversalClearance, $"{door.name}: it opens", 5);
                        float until = Time.realtimeSinceStartup + 3f;
                        while (diddy.LockOnTarget != guest && Time.realtimeSinceStartup < until) { InputSystem.QueueStateEvent(pad, PadRest); yield return null; }
                        if (diddy.LockOnTarget != guest) { door.IsOpen.Value = false; openedDoor = null; yield return PadFor(pad, PadRest, .6f); continue; }   // the frame or the leaf cuts the camera's line here

                        Assert.IsTrue(diddy.LockOnIsAuto);
                        Debug.Log($"[AutoLock] door: {door.name} at {centre}");
                        door.IsOpen.Value = false;
                        openedDoor = null;
                        yield return LetsGo(pad, diddy, PadRest, $"{door.name}: shutting the door loses the lock", 3f);
                        yield return NeverLocks(pad, diddy, PadRest, .6f, "and it stays lost");

                        // The doorway open again, but the guest off to the side of it: real wall between them.
                        door.IsOpen.Value = true;
                        openedDoor = door;
                        yield return Until(() => door.HasTraversalClearance, $"{door.name}: it opens again", 5);
                        Vector3 aside = far + along * 2.4f;
                        if (!Physics.Raycast(aside + Vector3.up * 1f, Vector3.down, out var asideFloor, 3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) aside = far - along * 2.4f;
                        else aside = asideFloor.point + Vector3.up * .05f;
                        Vector3 asideTorso = aside + Vector3.up * LockOnRules.TorsoHeight;
                        if (!LineClear(eye, asideTorso, diddy, guest))
                        {
                            Put(guest, aside);
                            yield return NeverLocks(pad, diddy, PadRest, .7f, $"{door.name}: behind the wall beside the doorway");
                            Assert.IsNull(diddy.LockOnCandidate(), $"{door.name}: the trigger can't see through the wall either");
                            Debug.Log($"[AutoLock] real wall beside {door.name}: no lock, guest at {aside}");
                        }
                        else Debug.Log($"[AutoLock] {door.name} had no wall in the way beside it, so that step didn't run");
                        door.IsOpen.Value = false;
                        openedDoor = null;
                        doorDone = true;
                    }
                }
                Assert.IsTrue(doorDone, $"found a door with a clear line through it ({tried} tried)");

                // ---- A real solid prop: a guest behind the biggest piece of evidence.
                scenery.Add(SocialFloor());
                stage = new GameObject("Auto lock evidence");
                int tallest = 0;
                for (int item = 1; item < ReceiptRules.ItemNames.Length; item++) if (EvidenceModels.Height(item) > EvidenceModels.Height(tallest)) tallest = item;
                var staged = EvidenceStaging.Stage(stage.transform, tallest, new Vector3(600f, 20.5f, 600f), tallest);
                yield return null;
                var body = staged.root.Find("Evidence body");
                Assert.IsNotNull(body, "it stands solid on an open floor");
                Bounds solid = body.GetComponent<Collider>().bounds;
                Vector3 behind = new Vector3(solid.center.x, 20.54f, solid.max.z + .7f);
                Vector3 before = new Vector3(solid.center.x, 20.54f, solid.min.z - 3.5f);
                Put(guest, behind);
                yield return Place(diddy, before, 0f);
                Aim(diddy, 0f, 8f);
                yield return PadFor(pad, PadRest, .1f);
                Assert.IsFalse(LineClear(Eye(diddy), behind + Vector3.up * LockOnRules.TorsoHeight, diddy, guest), $"{ReceiptRules.ItemName(tallest)} is in the way");
                yield return NeverLocks(pad, diddy, PadRest, .7f, "a guest behind a solid prop");
                Assert.IsNull(diddy.LockOnCandidate(), "nor for the trigger");
                Debug.Log($"[AutoLock] prop: {ReceiptRules.ItemName(tallest)}, {EvidenceModels.Height(tallest):0.0} m tall");
            }
            finally
            {
                if (openedDoor != null) openedDoor.IsOpen.Value = false;
                if (pad != null) InputSystem.RemoveDevice(pad);
                foreach (var go in scenery) if (go != null) Object.Destroy(go);
                if (stage != null) Object.Destroy(stage);
                SoloMatch.End();
            }
        }

        // The briefing's controller lines, which name the auto-lock and the trigger, fit their cards.
        [UnityTest, Timeout(300000)]
        public IEnumerator BriefingFitsAControllersLines()
        {
            yield return Send(new GamepadState().WithButton(GamepadButton.East));
            yield return Send(new GamepadState());
            Assert.IsTrue(GameControls.UsingController, "the pad is what's in use");
            yield return BriefingRunsFor(SoloRole.Hunter, "YOU'RE DIDDY", "_diddy_pad", 18875);
            StringAssert.Contains("auto-lock", Object.FindFirstObjectByType<MatchBriefingHud>().Current.steps[0].body, "it was the controller's lines");
        }

        // Carrying someone he's steering for a table: a lock already on lets go, and a guest running past doesn't take the camera.
        [UnityTest, Timeout(300000)]
        public IEnumerator AutoLockLeavesDiddyAloneWithHisHandsFull()
        {
            Gamepad pad = null;
            var scenery = new List<GameObject>();
            bool scene = MatchCutsceneDirector.EnabledPreference;
            MatchCutsceneDirector.EnabledPreference = false;
            try
            {
                yield return StartAutoLockMatch(18874, 2, SoloRole.Hunter, practice: false);
                pad = InputSystem.AddDevice<Gamepad>();
                pad.MakeCurrent();
                var diddy = NetworkPlayerCharacter.LocalPlayer;
                Assert.AreEqual(PlayerRole.Hunter, diddy.Role.Value);
                var guests = StillGuests(2);
                var guest = guests[0]; var other = guests[1];
                scenery.Add(SocialFloor());
                yield return UsePad(pad);
                yield return AutoLockStage(pad, diddy, guests);
                Put(other, Ahead(1.6f));
                other.DownServer(diddy.OwnerClientId);
                yield return Until(() => !other.IsFalling, "they finish falling", 5);
                Put(guest, Ahead(6f));
                yield return LocksOnto(pad, diddy, guest, "the guest still on their feet");
                Assert.IsTrue(MatchStateNetwork.Instance.CanOfferDeal, "a match with signing tables out");
                Assert.IsTrue(diddy.TryPickUpGuestServer(other), "he picks up the one on the floor");
                yield return LetsGo(pad, diddy, PadRest, "picking someone up lets go of the lock", 2f);
                yield return NeverLocks(pad, diddy, PadRest, .8f, "his hands are full and he's steering for a table");
            }
            finally
            {
                MatchCutsceneDirector.EnabledPreference = scene;
                if (pad != null) InputSystem.RemoveDevice(pad);
                foreach (var go in scenery) if (go != null) Object.Destroy(go);
                SoloMatch.End();
            }
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator AutoLockIsOnlyDiddys()
        {
            Gamepad pad = null;
            var scenery = new List<GameObject>();
            try
            {
                yield return StartAutoLockMatch(18873, 1, SoloRole.Survivor);
                pad = InputSystem.AddDevice<Gamepad>();
                pad.MakeCurrent();
                var guest = NetworkPlayerCharacter.LocalPlayer;
                Assert.AreEqual(PlayerRole.Survivor, guest.Role.Value);
                var diddy = NetworkPlayerCharacter.MechanicsActors.First(a => a != null && a.Role.Value == PlayerRole.Hunter);
                scenery.Add(SocialFloor());
                yield return PadFrames(pad, PadRest.WithButton(GamepadButton.South), 1);
                yield return PadFrames(pad, PadRest, 2);
                Assert.IsTrue(GameControls.UsingController);
                yield return Place(guest, Ahead(0f), 0f);
                Aim(guest, 0f, 8f);
                Put(diddy, Ahead(5f));
                yield return NeverLocks(pad, guest, PadRest, .8f, "a guest doesn't auto-lock on Diddy");
                yield return NeverLocks(pad, guest, PadFocus, .5f, "and their trigger aims rather than locks");
                yield return PadFrames(pad, PadRest, 2);
            }
            finally
            {
                if (pad != null) InputSystem.RemoveDevice(pad);
                foreach (var go in scenery) if (go != null) Object.Destroy(go);
                SoloMatch.End();
            }
        }
    }
}
#endif
