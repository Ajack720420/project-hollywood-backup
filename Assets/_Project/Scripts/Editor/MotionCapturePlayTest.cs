#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ProjectHollywood.Editor.Tests
{
    public sealed partial class ControllerMenuPlayTests
    {
        // Opt-in: renders the real in-game characters (real materials, skin weights, weapons) in each animated state
        // and writes contact sheets to $MOTION_CAPTURE_DIR (default <project>/Logs/MotionCaptures). Run it from the Test Runner when reviewing animation.
        [Explicit("Writes review images; not part of the regular suite")]
        [UnityTest]
        public IEnumerator MotionContactSheetsFromTheRealGame()
        {
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            SessionController.Instance.preferredRole = PlayerRole.Hunter;
            var host = SessionController.Instance.StartLocalHostAsync("127.0.0.1", 7887, "NetworkTest");
            yield return Until(() => host.IsCompleted, "Host startup timed out");
            Assert.IsTrue(host.Result.success, host.Result.errorMessage);
            yield return Until(() => NetworkPlayerCharacter.LocalPlayer && MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned, "Lobby did not load");
            var hunter = NetworkPlayerCharacter.LocalPlayer; var match = MatchStateNetwork.Instance;
            hunter.SetLobbyReadyRpc(true);
            var survivor = match.SpawnBotSurvivorServer();
            survivor.GetComponent<SurvivorTactics>().enabled = false;
            match.RequestAdvanceRoundOrEndServerRpc(); yield return null;
            match.RequestAdvanceRoundOrEndServerRpc(); yield return null;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Match did not start");
            hunter.IsBot.Value = true; hunter.GetComponent<HunterBotController>().enabled = false;
            // Stage both characters in the biggest open patch of floor so the camera never looks through level geometry.
            Vector3 spot = FindOpenSpot(hunter.transform.position, out float openness);
            Debug.Log($"[MotionCapture] open spot {spot} half-size {openness}");
            IEnumerator Place()
            {
                survivor.TeleportServer(spot + Vector3.up * 0.05f, 0f);
                hunter.TeleportServer(spot + new Vector3(0, 0.05f, -5f), 0f);
                yield return Frames(8);
                float deadline = Time.time + 3;
                while (Time.time < deadline && !(survivor.GetComponent<CharacterController>().isGrounded && hunter.GetComponent<CharacterController>().isGrounded)) yield return null;
                yield return Frames(25);
            }
            yield return Place();

            string folder = System.Environment.GetEnvironmentVariable("MOTION_CAPTURE_DIR");
            if (string.IsNullOrEmpty(folder)) folder = Path.Combine(Application.dataPath, "../Logs/MotionCaptures");
            folder = Path.GetFullPath(folder); Directory.CreateDirectory(folder);
            var camGo = new GameObject("Motion capture camera"); var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 38; cam.nearClipPlane = 0.1f; cam.clearFlags = CameraClearFlags.Skybox; cam.depth = 50;
            var rt = new RenderTexture(300, 440, 24); cam.targetTexture = rt;
            var grabber = camGo.AddComponent<FrameGrabber>(); grabber.cam = cam; grabber.rt = rt;

            var rows = new List<List<Texture2D>>(); var labels = new List<string>();
            IEnumerator Row(string label, NetworkPlayerCharacter actor, float[] times, System.Action stage = null)
            {
                var row = new List<Texture2D>(); rows.Add(row); labels.Add(label);
                stage?.Invoke();
                float start = Time.time;
                foreach (float t in times)
                {
                    while (Time.time < start + t) yield return null;
                    Vector3 focus = actor.transform.position + Vector3.up * 0.95f;
                    camGo.transform.position = actor.transform.position + actor.transform.forward * 3.1f + actor.transform.right * 1.1f + Vector3.up * 1.35f;
                    camGo.transform.LookAt(focus);
                    grabber.done = false; grabber.requested = true;
                    while (!grabber.done) yield return null;
                    row.Add(grabber.result);
                }
            }
            IEnumerator Reset(NetworkPlayerCharacter actor)
            {
                actor.IsCrouching.Value = false; actor.Health.Value = actor.Role.Value == PlayerRole.Survivor ? GameConfig.Instance.survivorMaxHealth : actor.Health.Value;
                var mover = actor.GetComponent<ScriptedMover>(); if (mover) mover.speed = 0;
                yield return Frames(5);
                yield return Place();
            }

            // ------------------------------------------------------------ survivor
            yield return Row("S idle", survivor, new[] { 0.2f, 0.7f, 1.2f });
            yield return Row("S run forward", survivor, new[] { 0.5f, 0.62f, 0.74f, 0.86f }, () => Move(survivor, Vector3.forward, 5.8f));
            yield return Reset(survivor);
            yield return Row("S strafe right", survivor, new[] { 0.5f, 0.62f, 0.74f, 0.86f }, () => Move(survivor, Vector3.right, 5.8f));
            yield return Reset(survivor);
            yield return Row("S backpedal", survivor, new[] { 0.5f, 0.62f, 0.74f, 0.86f }, () => Move(survivor, Vector3.back, 5.8f));
            yield return Reset(survivor);
            yield return Row("S crouch idle", survivor, new[] { 0.6f, 1.0f, 1.4f }, () => survivor.IsCrouching.Value = true);
            yield return Row("S crouch walk", survivor, new[] { 0.5f, 0.62f, 0.74f, 0.86f }, () => Move(survivor, Vector3.forward, 2.0f));
            yield return Reset(survivor);
            yield return Row("S injured idle", survivor, new[] { 0.6f, 1.2f, 1.8f }, () => survivor.Health.Value = 30);
            yield return Row("S injured run", survivor, new[] { 0.5f, 0.62f, 0.74f, 0.86f }, () => Move(survivor, Vector3.forward, 2.6f));
            yield return Reset(survivor);
            yield return Row("S stunned", survivor, new[] { 0.3f, 0.8f, 1.3f }, () => survivor.ApplyStunServer(2f));
            yield return Until(() => !survivor.IsStunned.Value, "Stun did not expire");
            yield return Row("S hit reaction", survivor, new[] { 0.05f, 0.15f, 0.3f, 0.5f }, () => survivor.ApplyDamageServer(10, hunter.OwnerClientId));
            yield return Reset(survivor);
            survivor.EquippedSurvivorWeapon.Value = SurvivorWeapon.Bat; survivor.BatDurability.Value = 2; yield return Frames(10);
            yield return Row("S bat swing", survivor, new[] { 0.05f, 0.2f, 0.32f, 0.5f, 0.7f }, () => survivor.PerformPrimaryAttackServer());
            yield return Frames(40);
            yield return Row("S open door", survivor, new[] { 0.1f, 0.3f, 0.5f, 0.7f }, () => survivor.PresentInteractionServer(InteractionKind.Door));
            yield return Frames(30);
            yield return Row("S pick up item", survivor, new[] { 0.1f, 0.3f, 0.5f, 0.7f, 0.9f }, () => survivor.PresentInteractionServer(InteractionKind.Pickup));
            yield return Frames(30);
            yield return Row("S heal", survivor, new[] { 0.2f, 0.5f, 0.8f, 1.1f, 1.4f }, () => { survivor.Health.Value = 50; survivor.MedkitCount.Value = 1; survivor.PerformHealServer(); });
            yield return Frames(30);
            yield return Row("S payphone leak", survivor, new[] { 0.3f, 0.6f, 0.9f, 1.2f }, () => survivor.UploadProgress.Value = 0.4f);
            survivor.UploadProgress.Value = 0f; yield return Frames(30);
            // Dragged along the floor by the oil gun.
            bool slid = false;
            yield return Place();
            slid = survivor.BeginOilSlideServer(hunter);
            Debug.Log("[MotionCapture] oil slide started: " + slid);
            yield return Row("S oil slide", survivor, new[] { 0.1f, 0.3f, 0.5f, 0.7f });
            yield return Frames(120);
            // A vault over open ground (the clip is driven by the replicated vault flag).
            yield return Place();
            yield return Row("S vault", survivor, new[] { 0.05f, 0.15f, 0.25f, 0.35f, 0.5f }, () => survivor.PerformVaultServer(survivor.transform.position + survivor.transform.forward * 2.2f));
            yield return Frames(40);

            // ------------------------------------------------------------ hunter
            yield return Row("H idle (original)", hunter, new[] { 0.2f, 0.7f, 1.2f });
            yield return Row("H walk forward (original)", hunter, new[] { 0.5f, 0.62f, 0.74f, 0.86f }, () => Move(hunter, Vector3.forward, 2.2f));
            yield return Reset(hunter);
            yield return Row("H strafe left", hunter, new[] { 0.5f, 0.62f, 0.74f, 0.86f }, () => Move(hunter, Vector3.left, 2.2f));
            yield return Reset(hunter);
            yield return Row("H backpedal", hunter, new[] { 0.5f, 0.62f, 0.74f, 0.86f }, () => Move(hunter, Vector3.back, 2.2f));
            yield return Reset(hunter);
            yield return Row("H crouch walk", hunter, new[] { 0.5f, 0.62f, 0.74f, 0.86f }, () => { hunter.IsCrouching.Value = true; Move(hunter, Vector3.forward, 2.0f); });
            yield return Reset(hunter);
            yield return Row("H axe swing", hunter, new[] { 0.05f, 0.18f, 0.28f, 0.42f, 0.6f }, () => hunter.PerformPrimaryAttackServer());
            yield return Frames(60);
            yield return Row("H throw bottle", hunter, new[] { 0.05f, 0.2f, 0.32f, 0.45f, 0.6f }, () => hunter.PerformThrowBabyOilServer(10f));
            yield return Frames(60);
            yield return Row("H shout", hunter, new[] { 0.1f, 0.4f, 0.7f, 1.0f, 1.4f }, () => { hunter.ShoutCooldown.Value = 0; hunter.PerformShoutServer(); });
            yield return Frames(40);
            yield return Row("H open door", hunter, new[] { 0.1f, 0.3f, 0.5f, 0.7f }, () => hunter.PresentInteractionServer(InteractionKind.Door));
            yield return Frames(30);
            yield return Row("H stunned", hunter, new[] { 0.3f, 0.8f, 1.3f }, () => hunter.ApplyStunServer(2f));
            yield return Until(() => !hunter.IsStunned.Value, "Hunter stun did not expire");
            yield return Place();
            // Last: an elimination ends the match, after which nobody can act.
            yield return Row("S death", survivor, new[] { 0.05f, 0.3f, 0.6f, 0.9f, 1.3f }, () => survivor.ApplyDamageServer(1000, hunter.OwnerClientId));

            // ------------------------------------------------------------ write sheets (survivor rows, then hunter rows)
            int width = 300, height = 440;
            void Save(string file, int from, int to)
            {
                int maxCols = 0; for (int r = from; r < to; r++) maxCols = Mathf.Max(maxCols, rows[r].Count);
                var sheet = new Texture2D(width * maxCols, height * (to - from), TextureFormat.RGB24, false);
                for (int r = from; r < to; r++)
                    for (int c = 0; c < rows[r].Count; c++)
                        sheet.SetPixels(c * width, (to - 1 - r) * height, width, height, rows[r][c].GetPixels());
                sheet.Apply(); File.WriteAllBytes(Path.Combine(folder, file), sheet.EncodeToPNG());
                File.WriteAllLines(Path.Combine(folder, file + ".txt"), labels.GetRange(from, to - from));
                Debug.Log("[MotionCapture] " + Path.Combine(folder, file));
            }
            int split = labels.FindIndex(l => l.StartsWith("H "));
            // Chunks of six rows keep each image a readable size.
            for (int from = 0, n = 0; from < split; from += 6, n++) Save("survivor_" + n + ".png", from, Mathf.Min(split, from + 6));
            for (int from = split, n = 0; from < rows.Count; from += 6, n++) Save("hunter_" + n + ".png", from, Mathf.Min(rows.Count, from + 6));
            Object.Destroy(camGo); Object.Destroy(rt);
        }

        // Finds a patch of floor with no level geometry in a box around it; larger patches are preferred.
        private static Vector3 FindOpenSpot(Vector3 around, out float halfSize)
        {
            var buffer = new Collider[64];
            foreach (float half in new[] { 6f, 4.5f, 3.2f })
                for (float radius = 0; radius <= 60; radius += 3)
                    for (int step = 0; step < Mathf.Max(1, Mathf.RoundToInt(radius / 3 * 6)); step++)
                    {
                        float angle = step * Mathf.PI * 2 / Mathf.Max(1, Mathf.RoundToInt(radius / 3 * 6));
                        Vector3 p = around + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * radius;
                        if (!Physics.Raycast(new Vector3(p.x, around.y + 0.6f, p.z), Vector3.down, out var floor, 1.5f, ~0, QueryTriggerInteraction.Ignore)) continue;
                        p = floor.point;
                        int count = Physics.OverlapBoxNonAlloc(p + new Vector3(0, 1.4f, 3f), new Vector3(half, 0.9f, half + 3f), buffer, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
                        bool clear = true;
                        for (int i = 0; i < count && clear; i++) if (!buffer[i].GetComponentInParent<NetworkPlayerCharacter>()) clear = false;
                        if (clear) { halfSize = half; return p; }
                    }
            halfSize = 0; return around;
        }

        private static IEnumerator Frames(int count)
        {
            int target = Time.frameCount + count;
            while (Time.frameCount < target) yield return null;
        }

        private static void Move(NetworkPlayerCharacter actor, Vector3 localDirection, float speed)
        {
            var mover = actor.GetComponent<ScriptedMover>() ?? actor.gameObject.AddComponent<ScriptedMover>();
            mover.local = localDirection; mover.speed = speed;
        }

        // Steps an actor along a direction in game time with its CharacterController parked, standing in for network movement.
        private sealed class ScriptedMover : MonoBehaviour
        {
            public Vector3 local; public float speed;
            private CharacterController _controller; private bool _wasEnabled;
            private void Update()
            {
                if (_controller == null) { _controller = GetComponent<CharacterController>(); _wasEnabled = _controller && _controller.enabled; }
                if (speed > 0) { if (_controller) _controller.enabled = false; transform.position += transform.rotation * local * speed * Time.deltaTime; }
                else if (_controller && _wasEnabled && !_controller.enabled) _controller.enabled = true;
            }
        }

        [DefaultExecutionOrder(1000)]
        private sealed class FrameGrabber : MonoBehaviour
        {
            public Camera cam; public RenderTexture rt; public Texture2D result; public bool requested, done;
            private void LateUpdate()
            {
                if (!requested) return;
                requested = false;
                cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply();
                RenderTexture.active = null;
                result = tex; done = true;
            }
        }
    }
}
#endif
