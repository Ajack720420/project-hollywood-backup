#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using ProjectHollywood.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor
{
    [InitializeOnLoad]
    public static class CameraInteriorReview
    {
        const string Key = "CameraInteriorReview.Armed";
        public const string Evidence = "Recordings/CameraRevision";
        static CameraInteriorReview()
        {
            EditorApplication.playModeStateChanged += state => {
                if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Key, false)) return;
                SessionState.SetBool(Key, false); new GameObject("Opt-in interior camera review").AddComponent<Review>();
            };
        }
        [MenuItem("ProjectHollywood/Review Interior Camera")]
        public static void StartReview()
        {
            if (EditorApplication.isPlaying) return;
            Directory.CreateDirectory(Evidence); EditorSceneManager.OpenScene("Assets/_Project/Scenes/Bootstrap.unity");
            var view = EditorWindow.GetWindow(typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView")); view.maximized = true; view.Focus();
            SessionState.SetBool(Key, true); EditorApplication.isPlaying = true;
        }
        [DefaultExecutionOrder(500)]
        private sealed class Review : MonoBehaviour
        {
            const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
            static readonly FieldInfo Visibility = typeof(NetworkPlayerCharacter).GetField("_cameraBodyVisibility", Private);
            readonly List<string> checks = new List<string>();
            readonly Collider[] overlaps = new Collider[64];
            int failures; bool bodyComparison; float originalFov; bool settingsSaved;
            NetworkPlayerCharacter player;
            void Awake() { DontDestroyOnLoad(gameObject); }
            void OnDestroy() { if (settingsSaved) RuntimePlayerSettings.Data.fieldOfView = originalFov; }
            void LateUpdate() { if (bodyComparison && player != null) Body?.Restore(); }
            CloseCameraBodyVisibility Body => player != null ? (CloseCameraBodyVisibility)Visibility.GetValue(player) : null;
            void Set(string field, object value) => typeof(NetworkPlayerCharacter).GetField(field, Private).SetValue(player, value);
            void Check(bool pass, string message)
            {
                checks.Add((pass ? "PASS: " : "FAIL: ") + message); if (!pass) failures++;
                File.WriteAllLines(Evidence + "/checks.txt", checks);
            }
            IEnumerator Start()
            {
                Application.runInBackground = true; PlayerMenuUI.AllowUnfocusedReviewInput = true;
                originalFov = RuntimePlayerSettings.Data.fieldOfView; settingsSaved = true;
                VerifyCastFixtures(); VerifyVisibilityFixture();
                yield return new WaitUntil(() => SessionController.Instance != null); yield return new WaitForSecondsRealtime(2);
                SessionController.Instance.preferredRole = PlayerRole.Hunter;
                var host = SessionController.Instance.StartLocalHostAsync("127.0.0.1", 7898, "DetroitNeighborhood");
                while (!host.IsCompleted) yield return null;
                Check(host.Result.success, "Real Detroit local host started"); if (!host.Result.success) yield break;
                yield return new WaitUntil(() => NetworkPlayerCharacter.LocalPlayer && MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned);
                player = NetworkPlayerCharacter.LocalPlayer; var match = MatchStateNetwork.Instance;
                var bot = match.SpawnBotSurvivorServer(); bot.GetComponent<SurvivorTactics>().enabled = false; bot.GetComponent<HunterBotController>().enabled = false;
                player.GetComponent<HunterBotController>().enabled = false;
                player.SetLobbyReadyRpc(true); match.RequestAdvanceRoundOrEndServerRpc(); yield return null; match.RequestAdvanceRoundOrEndServerRpc();
                yield return new WaitUntil(() => match.Phase.Value == MatchPhase.Playing);
                bot.TeleportServer(new Vector3(-65, .1f, -60), 0);
                player.TeleportServer(new Vector3(-37, .15f, 1), 90);
                yield return new WaitForSecondsRealtime(9);
                var camera = Camera.main; var lots = GameObject.Find("02 Modular Detroit lots").transform;
                Transform first = lots.GetChild(0).Find("HOUSE");
                Vector3 NearWestWall(Transform house)
                {
                    var p = house.TransformPoint(new Vector3(.55f, 0, 2)); p.y = house.Find("Ground floor").GetComponent<Collider>().bounds.max.y + .04f; return p;
                }
                player.TeleportServer(NearWestWall(first), first.eulerAngles.y + 90); Set("_localCameraPitch", 8f);
                yield return new WaitForSecondsRealtime(2);
                Check(Body != null && Body.IsHidden, "Camera retracting against a real interior wall conceals the local body");
                Check(player.GetComponent<CharacterController>().enabled && player.IsAlive.Value && !player.IsHidden.Value,
                    "Close camera leaves collision, alive state and gameplay hiding unchanged");
                bodyComparison = true; yield return new WaitForSecondsRealtime(.2f); yield return Capture("close_body_visible_comparison");
                bodyComparison = false; yield return new WaitForSecondsRealtime(.2f); yield return Capture("close_body_cleared");
                Check(CameraClear(camera, player.transform), "Retracted close camera clears actual wall geometry");
                player.Role.Value = PlayerRole.Survivor; yield return new WaitForSecondsRealtime(.3f);
                Check(Body.IsHidden, "Close-camera handling also covers the survivor rig"); yield return Capture("survivor_close");
                player.IsCrouching.Value = true; yield return new WaitForSecondsRealtime(.5f);
                Check(Body.IsHidden && CameraClear(camera, player.transform), "Crouched close view stays clear"); yield return Capture("survivor_crouched");
                player.IsCrouching.Value = false; player.Role.Value = PlayerRole.Hunter;
                player.TeleportServer(new Vector3(-37, .15f, 1), 90); Set("_localCameraPitch", 16f);
                yield return new WaitForSecondsRealtime(2);
                Check(!Body.IsHidden, "Model is restored after moving back into the open"); yield return Capture("open_street");
                for (int home = 0; home < lots.childCount; home++)
                {
                    var house = lots.GetChild(home).Find("HOUSE");
                    var position = house.TransformPoint(new Vector3(4.5f, 0, 4.5f)); position.y = house.Find("Ground floor").GetComponent<Collider>().bounds.max.y + .04f;
                    player.TeleportServer(position, house.eulerAngles.y); RuntimePlayerSettings.Data.fieldOfView = home % 2 == 0 ? 50 : 90;
                    yield return new WaitForSecondsRealtime(.4f);
                    for (int angle = 0; angle < 12; angle++)
                    {
                        Set("_localCameraYaw", house.eulerAngles.y + angle * 30f);
                        yield return new WaitForSecondsRealtime(.22f);
                        Check(CameraClear(camera, player.transform), "Home " + (home + 1) + ", orbit " + angle * 30 + ": camera sphere clears geometry at FOV " + camera.fieldOfView);
                        Check(GameplayPhysics.HasLineOfSight(player.transform.position + Vector3.up * 1.5f, camera.transform.position, player.transform, null),
                            "Home " + (home + 1) + ", orbit " + angle * 30 + ": no wall between avatar pivot and camera");
                    }
                }
                RuntimePlayerSettings.Data.fieldOfView = originalFov;
                // Walk a continuous route along an actual inside corner with camera lag enabled.
                var start = NearWestWall(first); player.TeleportServer(start, first.eulerAngles.y + 90); Set("_localCameraPitch", 16f);
                yield return new WaitForSecondsRealtime(.5f); bool cornerClear = true;
                for (int i = 0; i < 60; i++)
                {
                    Vector3 p = first.TransformPoint(new Vector3(.55f + Mathf.Max(0, i - 30) * .05f, 0, 2 + Mathf.Min(30, i) * .035f)); p.y = start.y;
                    player.GetComponent<CharacterController>().Move(p - player.transform.position);
                    player.SyncedPosition.Value = player.transform.position; Physics.SyncTransforms();
                    yield return null; cornerClear &= CameraClear(camera, player.transform);
                }
                Check(cornerClear, "Continuous movement beside an interior corner keeps the camera outside solid geometry");
                var door = Object.FindObjectsByType<DoorInteractable>().OrderBy(d => (d.transform.position - first.position).sqrMagnitude).First();
                player.TeleportServer(door.TraversalCenter + door.TraversalNormal * 1.1f - Vector3.up * .8f, door.transform.eulerAngles.y);
                yield return new WaitForSecondsRealtime(.5f); bool doorClear = true;
                for (int cycle = 0; cycle < 4; cycle++)
                {
                    door.IsOpen.Value = !door.IsOpen.Value;
                    float until = Time.unscaledTime + .5f;
                    while (Time.unscaledTime < until) { yield return null; doorClear &= CameraClear(camera, player.transform); }
                }
                Check(doorClear, "Camera clears a real swinging door through four open/close transitions");
                // Spectator follows a crouched actor at the correct lower height.
                player.Role.Value = PlayerRole.Spectator; bot.IsCrouching.Value = true;
                bot.TeleportServer(new Vector3(-37, .15f, 1), 0); yield return new WaitForSecondsRealtime(1);
                Vector3 spectatorPivot = (Vector3)typeof(NetworkPlayerCharacter).GetField("_orbitPivot", Private).GetValue(player);
                Check(Mathf.Abs(spectatorPivot.y - (bot.transform.position.y + CameraRigRules.PivotHeight(true, CameraRigRules.SpectatorDistance(GameplayPreferences.CameraDistance)))) < .08f, "Spectator pivot follows the target's crouch height");
                player.Role.Value = PlayerRole.Hunter; player.TeleportServer(new Vector3(-37, .15f, 1), 90);
                yield return new WaitForSecondsRealtime(1); Check(!Body.IsHidden, "Switching spectator targets restores the previous rig");
                var visibility = Body;
                SessionController.Instance.LeaveSessionAndReturnToMenu(); double deadline = Time.realtimeSinceStartupAsDouble + 10;
                while (SceneManager.GetActiveScene().name != "MainMenu" && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
                yield return null;
                Check(!visibility.IsHidden && visibility.RendererCount == 0, "Network despawn restores and releases cached renderer state");
                File.WriteAllText(Evidence + "/complete.txt", $"Interior camera review: {checks.Count - failures}/{checks.Count} checks passed. Real local host; controlled poses and orbit sweeps.\n");
                Debug.Log("[CameraInteriorReview] Finished " + (checks.Count - failures) + "/" + checks.Count); EditorApplication.isPlaying = false;
            }
            bool CameraClear(Camera camera, Transform actor)
            {
                int count = Physics.OverlapSphereNonAlloc(camera.transform.position, .12f, overlaps, ~0, QueryTriggerInteraction.Ignore);
                if (count == overlaps.Length) return false;
                for (int i = 0; i < count; i++)
                    if (!overlaps[i].transform.IsChildOf(actor) && overlaps[i].GetComponentInParent<NetworkPlayerCharacter>() == null) return false;
                return true;
            }
            IEnumerator Capture(string name)
            { yield return new WaitForEndOfFrame(); ScreenCapture.CaptureScreenshot(Evidence + "/" + name + ".png"); yield return new WaitForEndOfFrame(); }
            void VerifyVisibilityFixture()
            {
                var a = GameObject.CreatePrimitive(PrimitiveType.Cube); var b = GameObject.CreatePrimitive(PrimitiveType.Cube);
                a.transform.position = b.transform.position = new Vector3(1000, 1000, 1000);
                var ra = a.GetComponent<Renderer>(); var rb = b.GetComponent<Renderer>(); ra.shadowCastingMode = ShadowCastingMode.TwoSided; rb.shadowCastingMode = ShadowCastingMode.Off;
                var visibility = new CloseCameraBodyVisibility(); Vector3 pivot = a.transform.position;
                visibility.Present(a.transform, pivot + Vector3.back * .5f, pivot);
                Check(visibility.IsHidden && ra.shadowCastingMode == ShadowCastingMode.ShadowsOnly && !ra.forceRenderingOff && ra.enabled, "Close body preserves shadow casting and renderer enabled state");
                visibility.Present(a.transform, pivot + Vector3.back * .9f, pivot); Check(visibility.IsHidden, "Exit hysteresis prevents close-distance flicker");
                visibility.Present(a.transform, pivot + Vector3.back * 1.2f, pivot); Check(!visibility.IsHidden && ra.shadowCastingMode == ShadowCastingMode.TwoSided, "Original two-sided shadow mode is restored exactly");
                visibility.Present(a.transform, pivot + Vector3.back * .9f, pivot); Check(!visibility.IsHidden, "Entry hysteresis keeps a clear view stable");
                visibility.Present(a.transform, pivot + Vector3.back * .5f, pivot);
                visibility.Present(b.transform, pivot + Vector3.back * .5f, pivot);
                Check(ra.shadowCastingMode == ShadowCastingMode.TwoSided && rb.forceRenderingOff && rb.shadowCastingMode == ShadowCastingMode.Off, "Target switch restores the old rig and never invents a shadow for a shadowless mesh");
                visibility.Restore(); Check(!rb.forceRenderingOff && rb.shadowCastingMode == ShadowCastingMode.Off && visibility.RendererCount == 0, "Explicit cleanup restores all renderer flags");
                Object.Destroy(a); Object.Destroy(b);
            }
            void VerifyCastFixtures()
            {
                var origin = new Vector3(1100, 1100, 1100); var objects = new List<GameObject>();
                GameObject Box(string name, Vector3 position, Vector3 size, bool trigger = false)
                {
                    var go = new GameObject(name); go.transform.position = origin + position; go.transform.localScale = size;
                    go.AddComponent<BoxCollider>().isTrigger = trigger; objects.Add(go); return go;
                }
                var actor = Box("Own camera fixture body", new Vector3(0, 1, -.6f), Vector3.one * .6f);
                Box("Ignored trigger", new Vector3(0, 1, -.9f), Vector3.one * .2f, true); Physics.SyncTransforms();
                var from = origin + Vector3.up; var desired = from + Vector3.back * 4;
                Check(Vector3.Distance(GameplayPhysics.ResolveCameraPosition(from, desired, actor.transform), desired) < .01f, "Camera casts ignore own body and triggers");
                Box("Thin solid wall", new Vector3(0, 1, -2), new Vector3(3, 3, .1f)); Physics.SyncTransforms();
                float distance = Vector3.Distance(from, GameplayPhysics.ResolveCameraPosition(from, desired, actor.transform));
                Check(distance > 1.3f && distance < 1.8f, "Camera still stops before a thin wall behind the avatar");
                var crowded = from + Vector3.right * 10;
                for (int i = 0; i < 72; i++) Box("Dense query fixture", new Vector3(10, 1, -.3f - i * .045f), new Vector3(2, 2, .02f));
                Physics.SyncTransforms(); Check(Vector3.Distance(crowded, GameplayPhysics.ResolveCameraPosition(crowded, crowded + Vector3.back * 4, null)) < .1f, "Dense queries still stop before the nearest wall");
                var clear = from + Vector3.right * 20;
                for (int i = 0; i < 100; i++) GameplayPhysics.ResolveCameraPosition(clear, clear + Vector3.back * 4, null);
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 1000; i++) GameplayPhysics.ResolveCameraPosition(clear, clear + Vector3.back * 4, null);
                long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
                Check(bytes == 0, "1000 warm camera queries allocate zero managed bytes: " + bytes);
                foreach (var go in objects) Object.Destroy(go);
            }
        }
    }
}
#endif
