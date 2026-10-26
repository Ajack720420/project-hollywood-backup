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
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ProjectHollywood.Editor.Tests
{
    // Review shots (opt in) of what a player actually sees: the game camera's frame with every HUD canvas composited on
    // top, at 1280x720, from a solo match as a guest and a hosted match as Diddy. Written to Recordings/AaaReview_<date>/ (or Recordings/$AAA_REVIEW_FOLDER).
    // The world is rendered by the main camera (with its post-processing); the HUD by a second camera that doesn't clear,
    // so post-processing doesn't touch the UI (as in the game, where the canvases are overlays).
    public sealed partial class ControllerMenuPlayTests
    {
        const int ShotWidth = 1280, ShotHeight = 720;
        static string ReviewFolder => Path.GetFullPath(Path.Combine(Application.dataPath, "../Recordings",
            System.Environment.GetEnvironmentVariable("AAA_REVIEW_FOLDER") is { Length: > 0 } folder ? folder : "AaaReview_2026-10-22"));

        // Runs after everything else in LateUpdate, so draws queued there (InteractionHighlight's Graphics.RenderMesh) are in the shot.
        [DefaultExecutionOrder(30000)]
        sealed class Compositor : MonoBehaviour
        {
            public string pending; public bool done;
            public Vector3? at; public Quaternion? facing;
            private void LateUpdate()
            {
                if (pending == null) return;
                Shoot(pending, at, facing);
                pending = null; done = true;
            }
        }

        // From the game camera, or from a set spot (close-ups).
        static IEnumerator Shot(string name, Vector3? at = null, Quaternion? facing = null)
        {
            var compositor = Object.FindFirstObjectByType<Compositor>() ?? new GameObject("Review compositor").AddComponent<Compositor>();
            compositor.done = false; compositor.pending = name; compositor.at = at; compositor.facing = facing;
            float until = Time.realtimeSinceStartup + 5f;
            while (!compositor.done && Time.realtimeSinceStartup < until) yield return null;
        }

        static void Shoot(string name, Vector3? at = null, Quaternion? facing = null)
        {
            var main = Camera.main;
            if (main == null) { Debug.LogWarning("[AaaReview] no main camera for " + name); return; }
            var rt = new RenderTexture(ShotWidth, ShotHeight, 24, RenderTextureFormat.ARGB32);
            // A stand-in for the game camera, drawing the HUD canvases too (a second camera for the UI cleared the frame
            // in URP). The HUD therefore gets the scene's post-processing here, slightly unlike the game's overlays.
            var worldGo = new GameObject("Review camera");
            var world = worldGo.AddComponent<Camera>();
            world.enabled = false; world.allowHDR = true;
            world.fieldOfView = main.fieldOfView; world.nearClipPlane = main.nearClipPlane; world.farClipPlane = main.farClipPlane;
            world.cullingMask = main.cullingMask; world.clearFlags = main.clearFlags; world.backgroundColor = main.backgroundColor;
            worldGo.transform.SetPositionAndRotation(at ?? main.transform.position, facing ?? main.transform.rotation);
            worldGo.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing = true;
            world.targetTexture = rt;
            var canvases = Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)
                .Where(c => c.isRootCanvas && c.enabled && c.gameObject.activeInHierarchy && c.renderMode == RenderMode.ScreenSpaceOverlay).ToList();
            var saved = canvases.Select(c => (c, c.renderMode, c.worldCamera, c.planeDistance)).ToList();
            var previous = RenderTexture.active;
            var texture = new Texture2D(ShotWidth, ShotHeight, TextureFormat.RGB24, false);
            try
            {
                foreach (var c in canvases) { c.renderMode = RenderMode.ScreenSpaceCamera; c.worldCamera = world; c.planeDistance = world.nearClipPlane + .05f; }
                Canvas.ForceUpdateCanvases();
                world.Render();
                RenderTexture.active = rt; texture.ReadPixels(new Rect(0, 0, ShotWidth, ShotHeight), 0, 0); texture.Apply();
                Directory.CreateDirectory(ReviewFolder);
                File.WriteAllBytes(Path.Combine(ReviewFolder, name + ".png"), texture.EncodeToPNG());
                Debug.Log($"[AaaReview] {name}: {canvases.Count} canvases");
            }
            finally
            {
                foreach (var (c, mode, cam, distance) in saved) if (c) { c.renderMode = mode; c.worldCamera = cam; c.planeDistance = distance; }
                RenderTexture.active = previous;
                Object.Destroy(texture); Object.Destroy(worldGo); rt.Release(); Object.Destroy(rt);
            }
        }

        // Turn the local camera's orbit to look along a heading (the orbit follows the mouse/stick, not the body).
        static void Aim(NetworkPlayerCharacter player, float yaw, float pitch = 8f)
        {
            var t = typeof(NetworkPlayerCharacter);
            t.GetField("_orbitYaw", BindingFlags.Instance | BindingFlags.NonPublic)?.SetValue(player, yaw);
            t.GetField("_orbitPitch", BindingFlags.Instance | BindingFlags.NonPublic)?.SetValue(player, pitch);
            // The look itself too: the orbit eases toward it every frame, so setting only the orbit swung straight back.
            t.GetField("_localCameraYaw", BindingFlags.Instance | BindingFlags.NonPublic)?.SetValue(player, yaw);
            t.GetField("_localCameraPitch", BindingFlags.Instance | BindingFlags.NonPublic)?.SetValue(player, pitch);
        }

        // Camera pass 2026-10-24: the close over-the-shoulder rig (CameraRigRules) from the player's own camera, standing,
        // sprinting, crouched, against a wall on the right (it should cross to the left shoulder), indoors and with Diddy close.
        [UnityTest, Explicit, Timeout(900000)]
        public IEnumerator OverShoulderCameraShots()
        {
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            var start = SessionController.Instance.StartSoloAsync("DetroitNeighborhood", SoloRole.Survivor, SoloDifficulty.Normal, 3, 18793);
            yield return Until(() => start.IsCompleted, "Solo host did not start");
            Assert.IsTrue(start.Result.success, start.Result.errorMessage);
            yield return Until(() => MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned && NetworkPlayerCharacter.LocalPlayer, "Solo scene did not load", 180);
            var match = MatchStateNetwork.Instance;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Solo match did not start", 150);
            var local = NetworkPlayerCharacter.LocalPlayer;
            var diddy = Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None).First(c => c.Role.Value == PlayerRole.Hunter);
            diddy.GetComponent<HunterBotController>().enabled = false;
            diddy.TeleportServer(FloorAt(new Vector3(60f, 0f, 60f)), 0f);
            var log = new System.Text.StringBuilder();
            void Note(string shot)
            {
                var cam = Camera.main.transform; Vector3 head = local.transform.position + Vector3.up * 1.6f;
                float across = Vector3.Dot(cam.position - head, Quaternion.Euler(0f, local.transform.eulerAngles.y, 0f) * Vector3.right);
                log.AppendLine($"{shot}: camera {Vector3.Distance(cam.position, head):F2} m from the head, {across:+0.00;-0.00} m across (+ right), height {cam.position.y - local.transform.position.y:F2}");
            }

            Vector3 street = FloorAt(new Vector3(-4f, 0f, -2f));
            local.TeleportServer(street, 0f); yield return GameFrames(3);
            Aim(local, 0f, 6f); yield return GameSeconds(1.5f);
            yield return Shot("ots_01_street"); Note("ots_01_street");

            // Sprinting is worked out from input every tick: drive it as a bot for this one.
            local.IsBot.Value = true;
            float sprintUntil = Time.time + 1.4f;
            while (Time.time < sprintUntil) { local.SetBotInputServer(Vector2.up, 0f, true); yield return null; }
            yield return Shot("ots_02_sprint"); Note($"ots_02_sprint (sprinting {local.IsSprinting.Value})");
            local.SetBotInputServer(Vector2.zero, 0f, false); local.IsBot.Value = false;
            local.TeleportServer(street, 0f); yield return GameFrames(3); Aim(local, 0f, 6f);

            local.IsCrouching.Value = true; yield return GameSeconds(1.2f);
            yield return Shot("ots_03_crouch"); Note("ots_03_crouch");
            local.IsCrouching.Value = false; yield return GameSeconds(.6f);

            Aim(local, 0f, 40f); yield return GameSeconds(1.2f);
            yield return Shot("ots_04_look_down"); Note("ots_04_look_down");

            // Indoors: the mansion foyer.
            Vector3 foyer = FloorAt(new Vector3(0f, 0f, 96f));
            local.TeleportServer(foyer, 0f); yield return GameFrames(3);
            Aim(local, 0f, 6f); yield return GameSeconds(1.5f);
            yield return Shot("ots_05_foyer"); Note("ots_05_foyer");

            // Shoulder to a wall on the right: the nearest wall round the foyer spot, 0.3 m off it, walking along it.
            Vector3 chest = foyer + Vector3.up * 1.5f; float nearest = float.MaxValue; Vector3 wallDir = Vector3.right;
            for (int i = 0; i < 16; i++)
            {
                Vector3 dir = Quaternion.Euler(0f, i * 22.5f, 0f) * Vector3.forward;
                if (Physics.Raycast(chest, dir, out var hit, 6f, ~0, QueryTriggerInteraction.Ignore) && !hit.transform.IsChildOf(local.transform) && hit.distance < nearest)
                { nearest = hit.distance; wallDir = dir; }
            }
            Vector3 byWall = FloorAt(foyer + wallDir * Mathf.Max(0f, nearest - .45f));
            float along = Mathf.Atan2(wallDir.x, wallDir.z) * Mathf.Rad2Deg - 90f;   // facing so the wall is on the right
            local.TeleportServer(byWall, along); yield return GameFrames(3);
            Aim(local, along, 6f); yield return GameSeconds(1.5f);
            yield return Shot("ots_06_wall_on_right"); Note("ots_06_wall_on_right (wall " + nearest.ToString("F2") + " m off at the start)");

            // Diddy close, coming at us over the shoulder.
            local.TeleportServer(street, 0f); yield return GameFrames(3);
            Vector3 front = street + Vector3.forward * 5.5f + Vector3.right * .8f;
            diddy.TeleportServer(FloorAt(front), 180f); yield return GameFrames(3);
            Aim(local, YawTo(street, front), 4f); yield return GameSeconds(1.5f);
            yield return Shot("ots_07_diddy_close"); Note("ots_07_diddy_close");

            Directory.CreateDirectory(ReviewFolder);
            File.WriteAllText(Path.Combine(ReviewFolder, "ots_camera.txt"), log.ToString());
            Debug.Log("[AaaReview] over-the-shoulder camera\n" + log);
        }

        static float YawTo(Vector3 from, Vector3 to) { Vector3 d = to - from; return Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg; }

        [UnityTest, Explicit, Timeout(900000)]
        public IEnumerator AaaReviewGuestShots()
        {
            GameplayHudUI.SetGameplayHudVisible(true);   // a test elsewhere may have left the HUD hidden
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            var start = SessionController.Instance.StartSoloAsync("DetroitNeighborhood", SoloRole.Survivor, SoloDifficulty.Normal, 3, 18793);
            yield return Until(() => start.IsCompleted, "Solo host did not start");
            Assert.IsTrue(start.Result.success, start.Result.errorMessage);
            yield return Until(() => MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned && NetworkPlayerCharacter.LocalPlayer, "Solo scene did not load", 180);
            var match = MatchStateNetwork.Instance;
            yield return Until(() => match.Phase.Value == MatchPhase.Countdown || match.Phase.Value == MatchPhase.Playing, "no countdown", 60);
            if (match.Phase.Value == MatchPhase.Countdown) { yield return Until(() => match.PhaseTimer.Value < 2.6f || match.Phase.Value == MatchPhase.Playing, "countdown", 30); yield return Shot("guest_00_countdown"); }
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Solo match did not start", 60);
            var local = NetworkPlayerCharacter.LocalPlayer;
            var diddy = Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None).First(c => c.Role.Value == PlayerRole.Hunter);
            diddy.GetComponent<HunterBotController>().enabled = false;
            yield return GameSeconds(1.5f);
            yield return Shot("guest_01_intro");
            yield return GameSeconds(11f);
            yield return Shot("guest_02_explore");

            // The mansion foyer, looking in.
            Vector3 foyer = FloorAt(new Vector3(0f, 0f, 96f));
            local.TeleportServer(foyer, 0f); yield return GameFrames(3);
            Aim(local, 0f, 6f);
            yield return GameSeconds(1.2f);
            yield return Shot("guest_03_mansion");

            // The street at night, a tip line in view.
            Vector3 street = FloorAt(new Vector3(-4f, 0f, -2f));
            local.TeleportServer(street, 0f); yield return GameFrames(3);
            Aim(local, YawTo(street, match.TipLine(0) == Vector3.zero ? street + Vector3.forward : match.TipLine(0)), 6f);
            yield return GameSeconds(1.2f);
            yield return Shot("guest_04_street");

            // Diddy close, coming at us.
            Vector3 front = local.transform.position + Quaternion.Euler(0f, local.transform.eulerAngles.y, 0f) * Vector3.forward * 6f;
            diddy.TeleportServer(FloorAt(front), YawTo(front, local.transform.position)); yield return GameFrames(3);
            Aim(local, YawTo(local.transform.position, diddy.transform.position), 4f);
            yield return GameSeconds(1f);
            yield return Shot("guest_05_diddy_close");

            // Hurt.
            local.ApplyDamageServer(30, diddy.OwnerClientId);
            yield return GameSeconds(.25f);
            yield return Shot("guest_06_hurt");

            // Results.
            match.EndMatchWithResultsServer(MatchWinReason.PartyNeverEnds);
            yield return GameSeconds(2f);
            yield return Shot("guest_07_results");
        }

        [UnityTest, Explicit, Timeout(900000)]
        public IEnumerator AaaReviewDiddyShots()
        {
            GameplayHudUI.SetGameplayHudVisible(true);   // a test elsewhere may have left the HUD hidden
            yield return StartExpandedMatch(7919);
            var match = MatchStateNetwork.Instance;
            var diddy = NetworkPlayerCharacter.LocalPlayer;
            diddy.GetComponent<HunterBotController>().enabled = false;
            var guest = BotSurvivor();
            yield return GameSeconds(1.5f);
            yield return Shot("diddy_01_intro");
            Vector3 street = FloorAt(new Vector3(0f, 0f, -10f));
            diddy.TeleportServer(street, 0f); yield return GameFrames(3);
            guest.TeleportServer(FloorAt(street + new Vector3(2f, 0f, 9f)), 180f); yield return GameFrames(3);
            Aim(diddy, 0f, 6f);
            yield return GameSeconds(1.2f);
            yield return Shot("diddy_02_hunt");
            // A close-up: the guest, a few metres ahead and side-on, turns to watch Diddy walk up.
            Vector3 meet = FloorAt(new Vector3(0f, 0f, -10f));
            diddy.TeleportServer(meet + Vector3.back * 30f, 0f);
            guest.GetComponent<SurvivorTactics>().enabled = false;
            guest.TeleportServer(meet, 90f); yield return GameSeconds(1f);
            Vector3 eye = meet + new Vector3(1.6f, 1.55f, -1.3f);
            yield return Shot("diddy_02b_closeup_before", eye, Quaternion.LookRotation(meet + Vector3.up * 1.5f - eye));
            // He stops past the camera, on the guest's front right and outside the 7 m fear radius (closer, the guest flinches
            // into a fear clip instead): the guest's head should come round to him.
            diddy.TeleportServer(FloorAt(meet + new Vector3(8.2f, 0f, -5.7f)), -55f); yield return GameSeconds(1.2f);
            yield return Shot("diddy_02c_closeup_watching", eye, Quaternion.LookRotation(meet + Vector3.up * 1.5f - eye));
            Vector3 club = FloorAt(new Vector3(0f, -6f, 150f));
            diddy.TeleportServer(club, 0f); yield return GameFrames(3);
            Aim(diddy, 0f, 4f);
            yield return GameSeconds(1.2f);
            yield return Shot("diddy_03_club");
            match.EndMatchWithResultsServer(MatchWinReason.SurvivorsEscaped);
            yield return GameSeconds(2f);
            yield return Shot("diddy_04_results");
        }
    }
}
#endif
