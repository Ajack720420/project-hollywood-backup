#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using ProjectHollywood.UI;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.Tests
{
    // A captioned tour of the chase-breaking and polish features, played on the real game in a Detroit solo match and
    // recorded frame by frame (the game's own camera and HUD, a caption layer on top, frames straight into ffmpeg).
    //   FEATURES_TAKE      output folder under Recordings/FeatureShowcase (default take1)
    //   FEATURES_SCENES    comma list to run (default all): title,hands,house,prints,map,settings,photo,end
    //   FEATURES_NOVIDEO=1 run the script without rendering (fast choreography check)
    public sealed partial class ControllerMenuPlayTests
    {
        [UnityTest, Explicit, Timeout(14400000)]
        public IEnumerator RecordFeatureShowcase()
        {
            string take = Environment.GetEnvironmentVariable("FEATURES_TAKE") ?? "take1";
            var only = (Environment.GetEnvironmentVariable("FEATURES_SCENES") ?? "").Split(',').Select(s => s.Trim()).Where(s => s.Length > 0).ToArray();
            bool video = Environment.GetEnvironmentVariable("FEATURES_NOVIDEO") != "1";
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../Recordings/FeatureShowcase", take)); Directory.CreateDirectory(dir);

            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            var start = SessionController.Instance.StartSoloAsync("DetroitNeighborhood", SoloRole.Survivor, SoloDifficulty.Normal, 4, 18911);
            yield return Until(() => start.IsCompleted, "Solo host did not start");
            Assert.IsTrue(start.Result.success, start.Result.errorMessage);
            yield return UntilNeighborhoodLoaded();

            var settings = RuntimePlayerSettings.Data;
            settings.antiAliasing = 2; settings.shadows = 0; settings.textureLimit = 0; settings.renderScale = 1f; settings.frameLimit = 0; settings.vSync = false; settings.brightness = 3.4f;
            RuntimePlayerSettings.Apply();
            var pipeline = UniversalRenderPipeline.asset;
            if (pipeline != null) { pipeline.renderScale = 1f; pipeline.shadowDistance = 30f; pipeline.mainLightShadowmapResolution = 1024; }

            var match = MatchStateNetwork.Instance;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Solo match did not start", 150);
            var show = new FeatureShow(match, dir, video, this);
            show.Setup(Camera.main);
            bool ok = false;
            try
            {
                yield return show.Run(only);
                ok = true;
            }
            finally { show.Finish(); }
            Assert.IsTrue(ok);
            Assert.Greater(show.FrameCount, FeatureShow.Fps * 10, "a video of some length");
        }

        // Helpers the recorder borrows from the test fixture (all private to it).
        internal Gamepad PadForShow => _pad;
        internal static void ShowAim(NetworkPlayerCharacter p, float yaw, float pitch) => Aim(p, yaw, pitch);
        internal static Vector3 ShowFloor(Vector3 p) => FloorAt(p);
    }

    sealed class FeatureShow
    {
        public const int Fps = 30, W = 1280, H = 720;
        public int FrameCount => _frame;

        private readonly MatchStateNetwork _match; private readonly string _dir; private readonly bool _video; private readonly ControllerMenuPlayTests _fixture;
        private NetworkPlayerCharacter _me, _diddy;
        private Camera _main, _rec; private RenderTexture _target; private Texture2D _pixels; private GameObject _recGo;
        private ShowcaseOverlay _overlay; private ShowcaseEncoder _encoder; private ShowcaseClock _clock;
        private int _frame, _lastFrameTime;
        private Func<(Vector3 position, Quaternion rotation, float fov)> _pose;
        private Action _eachFrame;
        private Keyboard _keys; private Mouse _mouse;
        private readonly List<string> _log = new List<string>();
        private static readonly FieldInfo LookYaw = typeof(NetworkPlayerCharacter).GetField("_localCameraYaw", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo LookPitch = typeof(NetworkPlayerCharacter).GetField("_localCameraPitch", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly Color Gold = new Color(1f, .86f, .4f), White = Color.white, Cyan = new Color(.5f, .9f, 1f), Red = new Color(1f, .42f, .38f);

        public FeatureShow(MatchStateNetwork match, string dir, bool video, ControllerMenuPlayTests fixture) { _match = match; _dir = dir; _video = video; _fixture = fixture; }

        private float Now() => _frame / (float)Fps;
        private static float Flat(Vector3 a, Vector3 b) { a.y = b.y = 0; return Vector3.Distance(a, b); }
        private void Note(string line) { _log.Add($"[{Now():F1}s] {line}"); Debug.Log("[Features] " + line); }

        // ------------------------------------------------------------------ setup, frames
        public void Setup(Camera main)
        {
            _main = main; Assert.IsNotNull(main);
            _me = NetworkPlayerCharacter.LocalPlayer;
            _diddy = Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None).Where(c => c.IsSpawned).Single(c => c.Role.Value == PlayerRole.Hunter);
            // Every other guest and Diddy's brain stay out of it; this is a scripted tour.
            foreach (var tactics in Object.FindObjectsByType<SurvivorTactics>(FindObjectsSortMode.None)) tactics.enabled = false;
            _diddy.GetComponent<HunterBotController>().enabled = false;
            int slot = 0;
            foreach (var guest in Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None).Where(c => c.IsSpawned && c.Role.Value == PlayerRole.Survivor && c != _me))
                guest.TeleportServer(ControllerMenuPlayTests.ShowFloor(new Vector3(-44f + slot++ * 2f, 0f, 135f)), 0f);
            _diddy.TeleportServer(ControllerMenuPlayTests.ShowFloor(new Vector3(60f, 0f, 60f)), 0f);

            _recGo = new GameObject("FeatureShowCamera"); _rec = _recGo.AddComponent<Camera>(); _rec.CopyFrom(main); _rec.enabled = false;
            _rec.nearClipPlane = .035f;
            var mainData = main.GetUniversalAdditionalCameraData(); var data = _rec.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true; data.volumeLayerMask = mainData.volumeLayerMask; data.volumeTrigger = _recGo.transform; data.renderShadows = true;
            _target = new RenderTexture(W, H, 24) { antiAliasing = 4 }; _rec.targetTexture = _target;
            _pixels = new Texture2D(W, H, TextureFormat.RGB24, false);
            main.cullingMask = 0;   // the live camera draws nothing; this one draws the video
            _overlay = new ShowcaseOverlay(_rec);
            _overlay.Root.GetComponent<Canvas>().planeDistance = _rec.nearClipPlane + .05f;
            // Captions sit above the game's prompt line instead of over its weapon bar.
            var caption = _overlay.Root.transform.Find("Caption") as RectTransform;
            if (caption != null) { caption.offsetMin = new Vector2(-470, 158); caption.offsetMax = new Vector2(470, 226); }
            if (_video) _encoder = new ShowcaseEncoder(Path.Combine(_dir, "silent.mp4"), W, H, Fps);
            Time.captureFramerate = Fps;
            Assert.IsTrue(ShowcaseClock.Available, "Netcode's time field moved: the clock fix needs updating");
            _clock = new ShowcaseClock(); Unity.Netcode.NetworkUpdateLoop.RegisterNetworkUpdate(_clock, Unity.Netcode.NetworkUpdateStage.Initialization);
            var night = NightLightingDirector.Instance; if (night) night.viewOverride = _recGo.transform;
            AmbientNpc.ViewOverride = _recGo.transform;
            _keys = Keyboard.current ?? InputSystem.AddDevice<Keyboard>(); _mouse = Mouse.current ?? InputSystem.AddDevice<Mouse>();
            PhotoMode.Folder = Path.Combine(_dir, "photos");
            _hudWas = GameplayHudUI.IsGameplayHudVisible; GameplayHudUI.SetGameplayHudVisible(true);
        }
        private bool _hudWas = true;
        private readonly bool _trace = Environment.GetEnvironmentVariable("FEATURES_TRACE") == "1";

        public void Finish()
        {
            if (_clock != null) Unity.Netcode.NetworkUpdateLoop.UnregisterNetworkUpdate(_clock, Unity.Netcode.NetworkUpdateStage.Initialization);
            _encoder?.Dispose();
            File.WriteAllLines(Path.Combine(_dir, "log.txt"), _log);
            var night = NightLightingDirector.Instance; if (night) night.viewOverride = null;
            AmbientNpc.ViewOverride = null;
            if (PhotoMode.Active) PhotoMode.Instance.Exit(false);
            if (PlayerMenuUI.IsOpen) PlayerMenuUI.Instance.Close();
            if (_target) Object.Destroy(_target);
            if (_pixels) Object.Destroy(_pixels);
            if (_recGo) Object.Destroy(_recGo);
            if (_overlay != null) Object.Destroy(_overlay.Root);
            if (_main) _main.cullingMask = -1;
            Time.captureFramerate = 0; Time.timeScale = 1f;
            if (_me) _me.IsBot.Value = false;
            GameplayHudUI.SetGameplayHudVisible(_hudWas);
            Debug.Log($"[Features] {_frame} frames ({Now():F0} s)");
        }

        // One video frame: the game advances, the pose is set, and (when recording) the frame is rendered and written.
        private IEnumerator Frame()
        {
            yield return null;
            if (_match.PhaseTimer.Value < 30f) _match.PhaseTimer.Value = 120f;   // the round clock never runs out mid-tour
            _eachFrame?.Invoke();
            Time.captureFramerate = _speed < 1f ? Mathf.RoundToInt(Fps / _speed) : Fps;   // slow motion: a frame covers less game time
            if (_trace && _watchDoor != null && _frame % Fps == 0)
            {
                var chair = GameObject.Find("Brace chair");
                Note($"door open {_watchDoor.IsOpen.Value} braced {_watchDoor.Braced} kicks {_watchDoor.BraceKicks.Value} hinge {_watchDoor.hingePivot.localEulerAngles.y:F0} chair {(chair ? chair.activeSelf + " at " + chair.transform.position.ToString("F1") : "none")}");
            }
            if (_trace && _frame % Fps == 0)
                Note($"trace me {_me.transform.position:F1} bot {_me.IsBot.Value} diddy {_diddy.transform.position:F1} prompt '{_me.CurrentInteractionPrompt}' target {(_me.CurrentInteractableTarget ? _me.CurrentInteractableTarget.name : "-")}");
            _overlay.Tick(1f / Fps);
            Shoot();
        }

        private IEnumerator Hold(float seconds, Func<bool> until = null)
        {
            float end = Now() + seconds;
            while (Now() < end && (until == null || !until())) yield return Frame();
        }

        private void Shoot()
        {
            if (_video)
            {
                if (_pose != null) { var p = _pose(); _rec.transform.SetPositionAndRotation(p.position, p.rotation); _rec.fieldOfView = p.fov; }
                else { _rec.transform.SetPositionAndRotation(_main.transform.position, _main.transform.rotation); _rec.fieldOfView = _main.fieldOfView; }
                // The game's own HUD canvases are drawn by this camera for the frame (as the review captures do).
                var canvases = Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)
                    .Where(c => c.isRootCanvas && c.enabled && c.gameObject.activeInHierarchy && c.renderMode == RenderMode.ScreenSpaceOverlay && c.gameObject != _overlay.Root).ToList();
                var saved = canvases.Select(c => (c, c.renderMode, c.worldCamera, c.planeDistance)).ToList();
                try
                {
                    foreach (var c in canvases) { c.renderMode = RenderMode.ScreenSpaceCamera; c.worldCamera = _rec; c.planeDistance = _rec.nearClipPlane + .05f; }
                    Canvas.ForceUpdateCanvases();
                    _rec.Render();
                    RenderTexture.active = _target; _pixels.ReadPixels(new Rect(0, 0, W, H), 0, 0); RenderTexture.active = null;
                    _encoder.Write(_pixels.GetRawTextureData());
                }
                finally { foreach (var (c, mode, cam, distance) in saved) if (c) { c.renderMode = mode; c.worldCamera = cam; c.planeDistance = distance; } }
            }
            _frame++;
        }

        // ------------------------------------------------------------------ small tools
        private void Say(string text, Color colour, float seconds = 3f, bool urgent = false) { _overlay.Say(text, colour, seconds, urgent); Note("caption: " + text); }
        private static void Look(NetworkPlayerCharacter p, float yaw, float pitch) { LookYaw?.SetValue(p, yaw); LookPitch?.SetValue(p, pitch); }
        private static float YawOf(Vector3 v) => Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg;

        private BotPathFollower Follower(NetworkPlayerCharacter who)
        {
            var f = who.GetComponent<BotPathFollower>();
            return f != null ? f : who.gameObject.AddComponent<BotPathFollower>();
        }

        // The player walks or runs there as a bot (the camera follows, turning to face the way they go).
        private IEnumerator Go(Vector3 dest, float arrive = 1.1f, float timeout = 14f, bool turnCamera = true)
        {
            _me.IsBot.Value = true;
            var f = Follower(_me); f.SetDestination(dest, true);
            float end = Now() + timeout; Vector3 last = _me.transform.position; float yaw = _me.transform.eulerAngles.y;
            while (Now() < end && Flat(_me.transform.position, dest) > arrive)
            {
                f.Tick(false);
                if (turnCamera)
                {
                    Vector3 d = _me.transform.position - last; d.y = 0f;
                    if (d.sqrMagnitude > .0004f) yaw = Mathf.LerpAngle(yaw, YawOf(d), .12f);
                    Look(_me, yaw, 9f);
                }
                last = _me.transform.position;
                yield return Frame();
            }
            f.Stop();
            // Never leave the scene stranded: a walk that did not arrive finishes with a short hop.
            if (Flat(_me.transform.position, dest) > arrive + 1.2f) { Note($"walk fell short ({Flat(_me.transform.position, dest):F1} m): hopping"); _me.TeleportServer(dest, _me.transform.eulerAngles.y); yield return Frame(); }
        }

        private void Stand() { _me.IsBot.Value = false; }

        private Action ChaseWith(NetworkPlayerCharacter chaser, Func<Vector3> target, bool sprint = true)
        {
            var f = Follower(chaser); float repath = 0f;
            return () =>
            {
                if (Time.time >= repath) { repath = Time.time + .3f; f.SetDestination(target()); }
                f.Tick(sprint);
            };
        }

        // ------------------------------------------------------------------ the tour
        public IEnumerator Run(string[] only)
        {
            bool Want(string scene) => only.Length == 0 || only.Contains(scene);
            Vector3 street = ControllerMenuPlayTests.ShowFloor(new Vector3(-36f, 0f, -1.5f));
            _me.TeleportServer(street, 90f);
            _me.IsBot.Value = false;
            yield return Hold(6f);   // the start-of-match card clears
            if (Want("title")) yield return Title(street);
            if (Want("hands")) yield return Hands(street);
            if (Want("house")) yield return House();
            if (only.Contains("door")) yield return DoorScene();
            if (Want("prints")) yield return Prints(street);
            if (Want("map")) yield return MapScene();
            if (Want("settings")) yield return Settings(street);
            if (Want("photo")) yield return Photo(street);
            if (Want("end")) yield return End(street);
        }

        private IEnumerator Title(Vector3 street)
        {
            _me.TeleportServer(street, 90f); Look(_me, 90f, 8f); yield return Hold(.5f);
            Vector3 centre = _me.transform.position + Vector3.up * 1.2f; float t0 = Now();
            _pose = () => { float a = (Now() - t0) * 14f + 200f; var offset = Quaternion.Euler(0f, a, 0f) * Vector3.forward * 8.5f + Vector3.up * 2.2f; Vector3 pos = centre + offset; return (pos, Quaternion.LookRotation(centre - pos), 55f); };
            _overlay.Title("PROJECT HOLLYWOOD", "WHAT'S NEW");
            yield return Hold(4.2f);
            _overlay.Title("", "");
            _pose = null;
            yield return Hold(.6f);
        }

        private IEnumerator Hands(Vector3 street)
        {
            // Run the same stretch twice, empty-handed and then with a spatula in one hand and an air horn in the other.
            IEnumerator Dash(Action<float> speed)
            {
                _me.TeleportServer(street, 90f); Look(_me, 90f, 9f); yield return Hold(.5f);
                _me.IsBot.Value = true;
                Vector3 from = _me.transform.position; float t0 = Now();
                while (Now() - t0 < 3.2f)
                {
                    _me.SetBotInputServer(Vector2.up, 90f, false); Look(_me, 90f, 9f);
                    yield return Frame();
                }
                _me.SetBotInputServer(Vector2.zero, 90f, false);
                Vector3 moved = _me.transform.position - from; moved.y = 0f;
                speed(moved.magnitude / (Now() - t0));
            }
            Say("ARMS FULL = SLOWER", Gold, 3.2f, true);
            _me.SpatulaDurability.Value = 0; _me.BatDurability.Value = 0; _me.HeldGadget.Value = Gadget.None; _me.GadgetCharges.Value = 0;
            yield return Hold(1.6f);
            float empty = 0f, full = 0f;
            yield return Dash(v => empty = v);
            Say($"EMPTY-HANDED   {empty:0.0} m/s", White, 2.4f, true);
            yield return Hold(2.0f);
            _me.SpatulaDurability.Value = UniqueItemRules.SpatulaHits; _me.HeldGadget.Value = Gadget.AirHorn; _me.GadgetCharges.Value = 1;
            Stand(); yield return Hold(1.2f);
            Say("SPATULA + AIR HORN", Gold, 2.2f, true);
            yield return Hold(1.6f);
            yield return Dash(v => full = v);
            Say($"HANDS FULL   {full:0.0} m/s   ·   DIDDY SPRINTS 5.3", Red, 3.6f, true);
            Note($"speeds: empty {empty:F2}, full {full:F2}");
            yield return Hold(3.4f);
            _me.SpatulaDurability.Value = 0; _me.HeldGadget.Value = Gadget.None; _me.GadgetCharges.Value = 0;
            Stand(); yield return Hold(.5f);
        }

        private float _speed = 1f;
        private DoorInteractable _watchDoor;
        private IEnumerator House()
        {
            // The first house on the block: in by the front door, brace it, out the back window while Diddy kicks and goes round.
            if (_match.EscapeWindows == null || _match.EscapeWindows.Count == 0) { Note("no escape windows"); yield break; }
            var slot = _match.EscapeWindows[0];
            var house = HouseLayout.All[slot.house];
            Vector3 back = new Vector3(0f, 0f, Mathf.Sign(house.walls.center.z));
            DoorInteractable door = Object.FindObjectsByType<DoorInteractable>(FindObjectsSortMode.None)
                .FirstOrDefault(d => d.IsSpawned && d.OutsideHouse == house && Vector3.Dot(d.TraversalCenter - house.walls.center, back) < 0f);
            Assert.IsNotNull(door, "the house has a front door");
            Vector3 normal = door.TraversalNormal; normal.y = 0; normal.Normalize();
            Vector3 inward = normal * Mathf.Sign(Vector3.Dot(house.walls.center - door.TraversalCenter, normal));
            Assert.IsTrue(EscapeWindowPlanner.FrontDoorStep(house, back, out var step));
            _watchDoor = door;
            if (!door.IsOpen.Value) door.IsOpen.Value = true;
            Vector3 inside = ControllerMenuPlayTests.ShowFloor(door.TraversalCenter + inward * 1.9f);
            if (NavMesh.SamplePosition(inside, out var walkable, 1.2f, NavMesh.AllAreas)) inside = walkable.position;

            Vector3 guestAt = ControllerMenuPlayTests.ShowFloor(step - back * 9f), diddyAt = ControllerMenuPlayTests.ShowFloor(step - back * 27f);
            _me.TeleportServer(guestAt, YawOf(back)); _diddy.TeleportServer(diddyAt, YawOf(back));
            Look(_me, YawOf(back), 9f);
            yield return Hold(.8f);
            Say("CHASED? RUN INTO A HOUSE", Gold, 3f, true);
            _eachFrame = ChaseWith(_diddy, () => _me.transform.position);
            yield return Go(inside, .5f, 8f);
            Stand();
            // Well inside the room, clear of the swing, so the door shuts without nudging anyone out.
            if (!door.InsideHouse(_me.transform.position) || Flat(_me.transform.position, inside) > .35f) _me.TeleportServer(inside, YawOf(-inward));
            Look(_me, YawOf(-inward), 6f);
            yield return Hold(.5f);   // the prompt and the outline come up
            Say("SHUT THE DOOR: IT BRACES", Gold, 2.4f, true);
            yield return Hold(1.7f);
            door.InteractServer(_me);
            Note($"braced={door.Braced} open={door.IsOpen.Value} inside={door.InsideHouse(_me.transform.position)}");
            // A fixed camera in the room, low and to the side: the door, the chair under the handle, and the kicks landing.
            Vector3 lateral = Vector3.Cross(Vector3.up, inward).normalized;
            Vector3 doorMid = door.TraversalCenter + Vector3.up * .15f;
            Vector3 braceCam = doorMid + inward * 2.3f + lateral * 1.5f + Vector3.up * .55f, braceAim = doorMid + inward * .3f + Vector3.up * .6f;
            _pose = () => (braceCam, Quaternion.LookRotation(braceAim - braceCam), 58f);
            Say("DIDDY HAS TO KICK IT IN", Red, 3f, true);
            // The guest is already running for the back window while the door takes the kicks.
            _eachFrame = ChaseWith(_diddy, () => _me.transform.position);
            yield return Hold(1.0f);
            _eachFrame = WalkHook(slot.inside, ChaseWith(_diddy, () => _me.transform.position), true);
            yield return Hold(1.5f);
            _pose = null;
            yield return Hold(7f, () => _match.CanDiveWindow(_me, 0, out bool fromInside) && fromInside);
            _eachFrame = ChaseWith(_diddy, () => _me.transform.position);
            _me.GetComponent<BotPathFollower>()?.Stop();
            Stand();
            Look(_me, YawOf(slot.outward), 8f);
            yield return Hold(.6f);
            Say("OUT THE BACK WINDOW", Gold, 2.4f, true);
            yield return Hold(1.0f);
            bool dived = _match.DiveWindowServer(_me, 0);
            Note($"dive={dived} door open now={door.IsOpen.Value}");
            // Diddy is let loose the long way round; the camera pulls out to show it.
            Vector3 centre = house.walls.center;
            var path = new NavMeshPath(); NavMesh.CalculatePath(_diddy.transform.position, slot.outside, NavMesh.AllAreas, path);
            float side = path.corners.Length > 0 ? Mathf.Sign(path.corners.Select(c => c.x - centre.x).OrderByDescending(Mathf.Abs).First()) : 1f;
            if (side == 0f) side = 1f;
            yield return Hold(1.1f);
            // From the back yard, up high: the landing in the foreground, the house, and the way round along the side.
            Vector3 aim = slot.face + slot.outward * 1.5f + Vector3.up * .4f, cam = slot.outside + slot.outward * 9f + Vector3.up * 3.6f;
            _pose = () => (cam, Quaternion.LookRotation(aim - cam), 72f);
            Say("DIDDY CAN'T FIT. HE HAS TO GO ROUND", Red, 3.6f, true);
            // The guest strolls off along the back yard while he comes.
            Vector3 away = ControllerMenuPlayTests.ShowFloor(slot.outside + new Vector3(-side * 9f, 0f, 0f));
            _eachFrame = WalkHook(away, ChaseWith(_diddy, () => _me.transform.position));
            yield return Hold(6.5f);
            _eachFrame = null;
            _diddy.GetComponent<BotPathFollower>()?.Stop();
            _pose = null;
            Stand();
            yield return Hold(.4f);
        }

        // The player walking somewhere on its own while the caller keeps holding frames (a per-frame hook).
        private Action WalkHook(Vector3 dest, Action also = null, bool turnCamera = false)
        {
            _me.IsBot.Value = true;
            var f = Follower(_me); f.SetDestination(dest, true);
            Vector3 last = _me.transform.position; float yaw = _me.transform.eulerAngles.y;
            return () =>
            {
                also?.Invoke();
                if (Flat(_me.transform.position, dest) > 1.2f) f.Tick(false); else f.Stop();
                if (turnCamera)
                {
                    Vector3 d = _me.transform.position - last; d.y = 0f;
                    if (d.sqrMagnitude > .0004f) yaw = Mathf.LerpAngle(yaw, YawOf(d), .12f);
                    Look(_me, yaw, 9f);
                }
                last = _me.transform.position;
            };
        }

        // The door on its own, close up: the guest shoves the chair under the handle, Diddy kicks (seen from inside and from
        // outside), and the last kick bursts it open in slow motion.
        private IEnumerator DoorScene()
        {
            var slot = _match.EscapeWindows[0];
            var house = HouseLayout.All[slot.house];
            Vector3 back = new Vector3(0f, 0f, Mathf.Sign(house.walls.center.z));
            var door = Object.FindObjectsByType<DoorInteractable>(FindObjectsSortMode.None)
                .First(d => d.IsSpawned && d.OutsideHouse == house && Vector3.Dot(d.TraversalCenter - house.walls.center, back) < 0f);
            _watchDoor = door;
            Vector3 normal = door.TraversalNormal; normal.y = 0; normal.Normalize();
            Vector3 inward = normal * Mathf.Sign(Vector3.Dot(house.walls.center - door.TraversalCenter, normal)), lateral = Vector3.Cross(Vector3.up, inward).normalized;
            Assert.IsTrue(EscapeWindowPlanner.FrontDoorStep(house, back, out var step));
            if (!door.IsOpen.Value) door.IsOpen.Value = true;
            Vector3 inside = ControllerMenuPlayTests.ShowFloor(door.TraversalCenter + inward * 1.9f);
            if (NavMesh.SamplePosition(inside, out var walkable, 1.2f, NavMesh.AllAreas)) inside = walkable.position;
            _me.TeleportServer(ControllerMenuPlayTests.ShowFloor(step - back * 6f), YawOf(back)); Look(_me, YawOf(back), 9f);
            _diddy.TeleportServer(ControllerMenuPlayTests.ShowFloor(step - back * 19f), YawOf(back));
            yield return Hold(.6f);
            _eachFrame = ChaseWith(_diddy, () => _me.transform.position);
            yield return Go(inside, .5f, 7f);
            Stand();
            if (!door.InsideHouse(_me.transform.position) || Flat(_me.transform.position, inside) > .35f) _me.TeleportServer(inside, YawOf(-inward));
            Look(_me, YawOf(-inward), 6f);
            yield return Hold(.6f);
            Vector3 doorMid = door.TraversalCenter + Vector3.up * .2f;
            // The shove: wide and to the side, the guest, the chair crossing the floor and the door together.
            Vector3 shoveAim = doorMid + inward * .9f + Vector3.up * .3f;
            Vector3 shoveCam = ClearCamera(shoveAim, doorMid + inward * 1.1f + Vector3.up * 1.15f, lateral, 2.6f, 1.4f);
            _pose = () => (shoveCam, Quaternion.LookRotation(shoveAim - shoveCam), 62f);
            door.InteractServer(_me);
            yield return Hold(1.7f);
            // Inside: low and to the side, the door and the chair under the handle.
            Vector3 inAim = doorMid + inward * .3f + Vector3.up * .55f;
            Vector3 inCam = ClearCamera(inAim, doorMid + inward * 1.9f + Vector3.up * .5f, lateral, 1.9f, 1.0f);
            // Outside: the kicker in profile, the door beside him.
            Vector3 outAim = doorMid - inward * .7f + Vector3.up * .45f;
            Vector3 outCam = ClearCamera(outAim, doorMid - inward * 3.0f + Vector3.up * .6f, lateral, 2.2f, 1.2f);
            Func<(Vector3, Quaternion, float)> inside_ = () => (inCam, Quaternion.LookRotation(inAim - inCam), 56f);
            Func<(Vector3, Quaternion, float)> outside_ = () => (outCam, Quaternion.LookRotation(outAim - outCam), 54f);
            _pose = outside_;
            float burstSeen = -1f; bool opened = false;
            float end = Now() + 14f;
            while (Now() < end)
            {
                int kicks = door.BraceKicks.Value;
                if (door.IsOpen.Value && !opened) { opened = true; burstSeen = Now(); }
                // First kick from outside, the second from inside, and the one that does it back outside, then the whole room.
                _pose = opened ? inside_ : kicks == 1 ? inside_ : outside_;
                _speed = (kicks >= 2 && !opened) || (opened && Now() - burstSeen < 1.6f) ? .3f : 1f;
                if (opened && Now() - burstSeen > 3.2f) break;
                yield return Frame();
            }
            _speed = 1f; _pose = null; _eachFrame = null;
            Note($"door scene: opened={opened}");
            yield return Hold(.5f);
        }

        // A camera spot that sees its subject: tries the base point shifted to either side (then nearer), and takes the first
        // with nothing solid in the way (a porch column, a wall, the door frame).
        private static Vector3 ClearCamera(Vector3 aim, Vector3 basePoint, Vector3 side, float reach, float nearer)
        {
            foreach (float scale in new[] { 1f, .7f, .45f })
                foreach (float sign in new[] { 1f, -1f })
                {
                    Vector3 point = basePoint + side * (sign * reach * scale);
                    if (!Physics.Linecast(aim, point, out var hit, ~0, QueryTriggerInteraction.Ignore) || hit.distance > Vector3.Distance(aim, point) - .25f) return point;
                }
            return basePoint + side * nearer;
        }

        private IEnumerator Prints(Vector3 street)
        {
            Vector3 at = ControllerMenuPlayTests.ShowFloor(street + new Vector3(10f, 0f, 0f));
            _me.TeleportServer(at, 90f); Look(_me, 90f, 12f);
            BloodDecals.Clear(); yield return Hold(.8f);
            BloodDecals.Pool(_me.transform.position + Vector3.up * .3f, 1.15f);
            Say("STEP IN BLOOD…", Red, 2.6f, true);
            yield return Hold(2.8f);
            Say("…AND YOU LEAVE PRINTS", Gold, 3f, true);
            _me.IsBot.Value = true;
            float t0 = Now();
            while (Now() - t0 < 3.6f) { _me.SetBotInputServer(Vector2.up, 90f, false); Look(_me, 90f, 9f); yield return Frame(); }
            _me.SetBotInputServer(Vector2.zero, 90f, false);
            // Look back along the trail from above.
            Vector3 mid = (at + _me.transform.position) * .5f; Vector3 camPos = mid + new Vector3(-1.5f, 4.6f, -3.4f);
            _pose = () => (camPos, Quaternion.LookRotation(mid - camPos), 52f);
            yield return Hold(3.4f);
            _pose = null; Stand();
        }

        private IEnumerator MapScene()
        {
            Stand(); Look(_me, 90f, 8f);
            yield return Hold(1f);
            Say("M · FULL MAP", Gold, 3.2f, true);
            yield return Hold(.6f);
            var wait = 0; while (!PlayerMenuUI.MapAvailable && wait++ < 600) yield return Frame();
            PlayerMenuUI.Instance.OpenMap();
            yield return Hold(4.4f);
            PlayerMenuUI.Instance.Close();
            yield return Hold(.8f);
        }

        private IEnumerator Settings(Vector3 street)
        {
            _me.TeleportServer(street + new Vector3(8f, 0f, 0f), 90f); Look(_me, 90f, 8f);
            GameplayPreferences.CameraDistance = 0;
            yield return Hold(1.2f);
            PlayerMenuUI.Instance.OpenPause();
            yield return Hold(1.2f);
            Click("GameplaySettingsButton");
            Say("NEW GAMEPLAY SETTINGS PAGE", Gold, 3f, true);
            yield return Hold(1.6f);
            var row = GameObject.Find("CameraDistanceSetting");
            if (row != null) UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(row);
            yield return Hold(1.3f);
            Say("CAMERA DISTANCE", Cyan, 2.6f, true);
            row?.GetComponent<OptionStepper>()?.adjust(1); yield return Hold(1.1f);
            row?.GetComponent<OptionStepper>()?.adjust(1); yield return Hold(1.1f);
            foreach (var name in new[] { "CameraShoulderSetting", "GoreSetting", "MinimapSetting", "HighlightSetting", "InterfaceSizeSetting" })
            {
                var go = GameObject.Find(name);
                if (go != null) UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(go);
                yield return Hold(.9f);
            }
            PlayerMenuUI.Instance.Close();
            Say("CAMERA: FAR", Cyan, 2.6f, true);
            yield return Hold(3.2f);
            GameplayPreferences.CameraDistance = 0;
            yield return Hold(1.6f);
        }

        private IEnumerator Photo(Vector3 street)
        {
            _me.TeleportServer(street + new Vector3(14f, 0f, 0f), 90f); Look(_me, 90f, 8f);
            _main.cullingMask = 0;
            yield return Hold(1f);
            PlayerMenuUI.Instance.OpenPause(); yield return Hold(1.2f);
            Say("PHOTO MODE", Gold, 2.6f, true);
            Click("PhotoModeButton");
            yield return Hold(1.4f);
            // The photo itself is rendered by the live camera: let it draw for that one frame.
            // Fly the camera, pick a filter, take the shot.
            void Hold_(params Key[] keys) => InputSystem.QueueStateEvent(_keys, new KeyboardState(keys));
            for (int i = 0; i < 36; i++) { Hold_(Key.W); InputSystem.QueueStateEvent(_mouse, new MouseState { delta = new Vector2(-3f, -.6f) }); yield return Frame(); }
            Hold_(); yield return Frame();
            Say("FILTERS · DEPTH OF FIELD · ROLL", Cyan, 3f, true);
            Hold_(Key.F); yield return Frame(); Hold_(); yield return Hold(1.1f);
            Hold_(Key.F); yield return Frame(); Hold_(); yield return Hold(1.1f);
            Hold_(Key.V); yield return Frame(); Hold_(); yield return Hold(1.2f);
            _main.cullingMask = -1;   // the photo is taken from the live camera
            Say("SAVED TO YOUR PICTURES FOLDER", Gold, 3f, true);
            Hold_(Key.Space); yield return Frame(); Hold_();
            yield return Hold(.3f);
            _main.cullingMask = 0;
            yield return Hold(3f);
            Hold_(Key.Escape); yield return Frame(); Hold_(); yield return Hold(1f);
            Note($"photo saved: {PhotoMode.LastSaved}");
            if (PlayerMenuUI.IsOpen) PlayerMenuUI.Instance.Close();
            yield return Hold(.8f);
        }

        private IEnumerator End(Vector3 street)
        {
            _me.TeleportServer(street + new Vector3(4f, 0f, 0f), 90f); Look(_me, 90f, 8f);
            yield return Hold(.6f);
            Vector3 centre = _me.transform.position + Vector3.up * 1.2f; float t0 = Now();
            _pose = () => { float a = (Now() - t0) * 10f + 40f; var offset = Quaternion.Euler(0f, a, 0f) * Vector3.forward * 9f + Vector3.up * 2.4f; Vector3 pos = centre + offset; return (pos, Quaternion.LookRotation(centre - pos), 55f); };
            _overlay.Title("PROJECT HOLLYWOOD", "gold outline on what you can use  ·  Diddy tracks blood trails");
            yield return Hold(5f);
            _overlay.Title("", "");
            _pose = null;
            yield return Hold(.8f);
        }

        private static void Click(string name)
        {
            var go = GameObject.Find(name);
            if (go != null && go.TryGetComponent<UnityEngine.UI.Button>(out var button)) button.onClick.Invoke();
        }
    }
}
#endif
