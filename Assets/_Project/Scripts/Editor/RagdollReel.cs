#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.Tests
{
    // A short video of the ragdoll mechanics with the real attacks: a guest slipping on baby oil at a run, Diddy's axe
    // launching a guest, the oil gun dragging one in, and a bat hit throwing Diddy back. Close side-on camera, 720p 30 fps,
    // to Recordings/Ragdoll/reel/ragdoll_reel.mp4, with each fall's numbers in reel.txt.
    public sealed partial class ControllerMenuPlayTests
    {
        [UnityTest, Explicit, Timeout(3600000)]
        public IEnumerator RecordRagdollReel()
        {
            string dir = "Recordings/Ragdoll/reel"; Directory.CreateDirectory(dir);
            var notes = new List<string>();
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            var start = SessionController.Instance.StartSoloAsync("DetroitNeighborhood", SoloRole.Survivor, SoloDifficulty.Normal, 4, 5150);
            yield return Until(() => start.IsCompleted, "Solo host did not start");
            Assert.IsTrue(start.Result.success, start.Result.errorMessage);
            yield return Until(() => NetworkPlayerCharacter.LocalPlayer && MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned, "Neighborhood did not load", 900);
            var match = MatchStateNetwork.Instance;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Solo match did not start on its own", 300);

            var settings = RuntimePlayerSettings.Data;
            settings.antiAliasing = 2; settings.shadows = 0; settings.renderScale = 1f; settings.brightness = 3.8f;
            RuntimePlayerSettings.Apply();

            var all = Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None).Where(c => c.IsSpawned).ToList();
            var diddy = all.Single(c => c.Role.Value == PlayerRole.Hunter);
            diddy.GetComponent<HunterBotController>().enabled = false;
            var guests = all.Where(c => c.Role.Value == PlayerRole.Survivor).ToList();
            foreach (var g in guests) { var t = g.GetComponent<SurvivorTactics>(); if (t) t.enabled = false; }
            var guest = guests.First(c => c.IsBot.Value);
            Vector3 at = new Vector3(0f, .1f, -3f);
            if (UnityEngine.AI.NavMesh.SamplePosition(at, out var navHit, 3f, UnityEngine.AI.NavMesh.AllAreas)) at = navHit.position;
            float yaw = ShowcaseSpots.OpenFacing(at);
            Vector3 fwd = Quaternion.Euler(0, yaw, 0) * Vector3.forward, side = Vector3.Cross(Vector3.up, fwd);
            foreach (var g in guests.Where(g => g != guest)) g.TeleportServer(at + side * 40f, 0f);

            // Camera, overlay, encoder (frames are written once per game frame).
            var main = Camera.main;
            var camGo = new GameObject("RagdollReelCamera"); var cam = camGo.AddComponent<Camera>(); cam.CopyFrom(main); cam.enabled = false; cam.fieldOfView = 52f;
            var data = cam.GetUniversalAdditionalCameraData(); data.renderPostProcessing = true; data.volumeLayerMask = main.GetUniversalAdditionalCameraData().volumeLayerMask; data.volumeTrigger = camGo.transform;
            main.cullingMask = 0;
            var target = new RenderTexture(ShowW, ShowH, 24) { antiAliasing = 4 }; cam.targetTexture = target;
            var pixels = new Texture2D(ShowW, ShowH, TextureFormat.RGB24, false);
            var overlay = new ShowcaseOverlay(cam); overlay.HideHud();
            var encoder = new ShowcaseEncoder(Path.Combine(dir, "ragdoll_reel.mp4"), ShowW, ShowH, ShowFps);
            Time.captureFramerate = ShowFps;
            var clock = new ShowcaseClock(); Unity.Netcode.NetworkUpdateLoop.RegisterNetworkUpdate(clock, Unity.Netcode.NetworkUpdateStage.Initialization);
            int lastFrame = -1, written = 0;
            Vector3 camPos = Vector3.zero, look = Vector3.zero; bool camSnap = true;
            NetworkPlayerCharacter subject = guest; Vector3 camSide = side;

            Transform Pelvis(NetworkPlayerCharacter c) => (c.Role.Value == PlayerRole.Hunter ? c.hunterVisualRoot : c.survivorVisualRoot).GetComponentsInChildren<Transform>(true).First(t => t.name == "pelvis");
            void Shoot()
            {
                if (Time.frameCount == lastFrame) return;
                lastFrame = Time.frameCount;
                Vector3 p = Pelvis(subject).position, cap = subject.transform.position;
                Vector3 wantLook = Vector3.Lerp(cap + Vector3.up * .9f, p, .6f);
                Vector3 wantPos = cap + camSide * 5.2f + Vector3.up * 1.7f - fwd * .8f;
                float k = camSnap ? 1f : 1f - Mathf.Exp(-6f / ShowFps);
                camPos = Vector3.Lerp(camPos, wantPos, k); look = Vector3.Lerp(look, wantLook, camSnap ? 1f : 1f - Mathf.Exp(-10f / ShowFps)); camSnap = false;
                cam.transform.position = camPos; cam.transform.LookAt(look);
                overlay.Tick(1f / ShowFps); Canvas.ForceUpdateCanvases(); cam.Render();
                RenderTexture.active = target; pixels.ReadPixels(new Rect(0, 0, ShowW, ShowH), 0, 0); RenderTexture.active = null;
                encoder.Write(pixels.GetRawTextureData()); written++;
            }
            IEnumerator Film(float seconds)
            {
                float t0 = Time.time;
                while (Time.time - t0 < seconds) { yield return null; Time.timeScale = Mathf.Min(Time.timeScale, 1f); Shoot(); }
            }
            IEnumerator Reset(Vector3 guestAt, float guestYaw, Vector3 diddyAt, float diddyYaw)
            {
                yield return Until(() => !guest.IsKnockedDown && !guest.IsOilSliding.Value && !diddy.IsStunned.Value, "everyone back up", 30);
                diddy.IsStunned.Value = false; diddy.StunRemaining.Value = 0;
                guest.TeleportServer(guestAt, guestYaw); diddy.TeleportServer(diddyAt, diddyYaw);
                guest.Health.Value = GameConfig.Instance.survivorMaxHealth; camSnap = true;
                for (int i = 0; i < 6; i++) { guest.SetBotInputServer(Vector2.zero, guestYaw, false); diddy.SetBotInputServer(Vector2.zero, diddyYaw, false); yield return null; }
            }
            void Note(string what, BodyRagdoll r) =>
                notes.Add($"{what}: kind={r.LastKind} falls={r.Falls} maxFromCapsule={r.MaxFromCapsule:F2} pelvisHeight={r.MaxPelvisHeight:F2} maxBodySpeed={r.MaxBodySpeed:F1} pop={r.PopDistance:F2} travelled={r.Travelled:F2}");
            var gRagdoll = guest.GetComponent<SkeletalActionPresentation>().Ragdoll;
            var dRagdoll = diddy.GetComponent<SkeletalActionPresentation>().Ragdoll;

            // 1. A slip trap: Diddy pours baby oil on the street, a guest runs into it.
            yield return Reset(at - fwd * 7f, yaw, at + fwd * 2f, yaw + 180f);
            subject = guest; camSide = side;
            overlay.Title("SLIP TRAP", "Diddy plants baby oil where guests run"); yield return Film(1.2f);
            if (!MatchStateNetwork.Instance.PlaceOilTrapServer(diddy, at, out var poured)) notes.Add("trap not poured: " + poured);
            yield return Film(1f); overlay.Title("", "");
            diddy.TeleportServer(at + side * 25f, 0f);
            float run0 = Time.time;
            while (Time.time - run0 < 2.2f && !guest.IsKnockedDown) { guest.SetBotInputServer(Vector2.up, yaw, true); yield return null; Shoot(); }
            if (!guest.IsKnockedDown) { notes.Add("ran past the trap: slipped directly"); guest.TryKnockdownServer(MechanicsRules.SlipKnockdown); }
            yield return Film(4.2f); Note("slip trap", gRagdoll);
            MatchStateNetwork.Instance.OilTraps.Clear();

            // 2. Diddy's axe launches a guest.
            yield return Reset(at, yaw, at - fwd * 1.3f, yaw);
            overlay.Title("THE AXE", "a hit that doesn't kill throws them"); yield return Film(1.2f); overlay.Title("", "");
            int falls = gRagdoll.Falls, healthBefore = guest.Health.Value;
            diddy.PerformPrimaryAttackServer();
            yield return Film(.8f);
            if (gRagdoll.Falls == falls && guest.Health.Value == healthBefore) { notes.Add("axe swing missed: launched directly"); guest.TakeAxeHitServer(GameConfig.Instance.hunterMeleeDamage, diddy.OwnerClientId, fwd); }
            yield return Film(3.6f); Note("axe launch", gRagdoll);

            // 3. The oil gun drags a guest in.
            yield return Reset(at + fwd * 8f, yaw, at, yaw);
            overlay.Title("THE OIL GUN", "dragged in on their back"); yield return Film(1.2f); overlay.Title("", "");
            falls = gRagdoll.Falls; diddy.OilGunPressure.Value = 6;
            diddy.PerformOilGunAtServer(guest.transform.position + Vector3.up, false);
            yield return Film(1f);
            if (gRagdoll.Falls == falls) { notes.Add("oil shot missed: pulled directly"); guest.BeginOilSlideServer(diddy); }
            yield return Film(3.4f); Note("oil pull", gRagdoll);

            // 4. A bat throws Diddy back.
            yield return Reset(at - fwd * 1.2f, yaw, at, yaw + 180f);
            subject = diddy;
            guest.BatDurability.Value = 2; guest.EquippedSurvivorWeapon.Value = SurvivorWeapon.Bat;
            overlay.Title("THE BAT", "Diddy goes flying"); yield return Film(1.2f); overlay.Title("", "");
            falls = dRagdoll.Falls;
            guest.PerformPrimaryAttackServer();
            yield return Film(.8f);
            if (dRagdoll.Falls == falls) { notes.Add("bat swing missed: stunned directly"); diddy.ApplyStunServer(GameConfig.Instance.baseballBatStunDuration); }
            yield return Film(3.4f); Note("bat on Diddy", dRagdoll);

            Unity.Netcode.NetworkUpdateLoop.UnregisterNetworkUpdate(clock, Unity.Netcode.NetworkUpdateStage.Initialization);
            encoder.Dispose();
            notes.Insert(0, $"frames={written} seconds={written / (float)ShowFps:F1}");
            File.WriteAllLines(Path.Combine(dir, "reel.txt"), notes);
            Debug.Log("[RagdollReel] " + string.Join(" | ", notes));
            Object.Destroy(target); Object.Destroy(pixels); Object.Destroy(camGo); Object.Destroy(overlay.Root);
            main.cullingMask = -1; Time.captureFramerate = 0;
            Assert.Greater(written, ShowFps * 10, "the reel has some length");
        }
    }
}
#endif
