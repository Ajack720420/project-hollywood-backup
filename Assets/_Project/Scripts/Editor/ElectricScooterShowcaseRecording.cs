#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using ProjectHollywood.UI;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.Tests
{
    public sealed partial class ControllerMenuPlayTests
    {
        /// <summary>
        /// Fast headless survey of DetroitNeighborhood in Hangout Mode to verify Host mounting,
        /// unobstructed house porch/stair routes, front doors, Hangout car lanes, and pool SwimWater bounds.
        /// </summary>
        [UnityTest, Explicit, Timeout(600000)]
        public IEnumerator SurveyDetroitScooterRoutes()
        {
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            var start = SessionController.Instance.StartLocalHostAsync("127.0.0.1", 18824, "DetroitNeighborhood", hangout: true);
            yield return Until(() => start.IsCompleted, "Hangout host did not start");
            Assert.IsTrue(start.Result.success, start.Result.errorMessage);
            yield return Until(() => MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned && NetworkPlayerCharacter.LocalPlayer, "Hangout scene did not load", 240);
            var match = MatchStateNetwork.Instance;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Hangout did not open", 90);
            yield return GameSeconds(0.5f);

            Debug.Log($"[ScooterSurvey] Houses={HouseLayout.All.Count} ScooterActive={match.IsScooterActive} at={match.ElectricScooter.Value.position:F2}");

            foreach (var v in HangoutVehicle.All)
            {
                if (v && v.IsSpawned) Debug.Log($"[ScooterSurvey] CAR '{v.DisplayName}' at={v.transform.position:F2}");
            }

            foreach (var w in Object.FindObjectsByType<SwimWater>(FindObjectsSortMode.None))
            {
                Debug.Log($"[ScooterSurvey] POOL '{w.name}' min={w.Area.min:F2} max={w.Area.max:F2} center={w.Area.center:F2} waterline={w.waterline:F2}");
                Vector3[] deckProbes =
                {
                    new Vector3(w.Area.min.x - 2.2f, 2f, w.Area.center.z),
                    new Vector3(w.Area.max.x + 2.2f, 2f, w.Area.center.z),
                    new Vector3(w.Area.center.x, 2f, w.Area.min.z - 2.5f),
                    new Vector3(w.Area.center.x, 2f, w.Area.max.z + 2.5f),
                };
                string[] labels = { "WestDeck", "EastDeck", "SouthDeck", "NorthDeck" };
                for (int i = 0; i < deckProbes.Length; i++)
                {
                    Vector3 g = MatchStateNetwork.GroundBelowScooter(deckProbes[i]);
                    bool clear = GameplayPhysics.CanOccupy(g + Vector3.up * 0.1f, 1.5f, 0.38f, null);
                    Debug.Log($"[ScooterSurvey]   {labels[i]} ground={g:F2} clear={clear}");
                }
            }

            var doors = Object.FindObjectsByType<DoorInteractable>(FindObjectsSortMode.None);
            int idx = 0;
            foreach (var d in doors)
            {
                var h = d.OutsideHouse;
                if (h == null) continue;
                if (!d.EntryInward(out Vector3 inward)) continue;
                Vector3 c = d.TraversalCenter;
                var heights = new List<string>();
                for (float dist = -2.5f; dist <= 9.5f; dist += 1.5f)
                {
                    Vector3 p = new Vector3(c.x, c.y + 0.6f, c.z) - inward * dist;
                    Vector3 g = MatchStateNetwork.GroundBelowScooter(p);
                    heights.Add($"d={dist:F1}:y={g.y:F2}");
                }
                Vector3 pOut = new Vector3(c.x, c.y, c.z) - inward * 6.5f;
                Vector3 gOut = MatchStateNetwork.GroundBelowScooter(pOut + Vector3.up * 1.2f);

                // Check for any non-door collider blocking the porch approach between d=5.0m and d=0.4m
                string blocker = "CLEAR";
                Vector3 rayStart = new Vector3(c.x, c.y - 0.1f, c.z) - inward * 5.0f;
                if (Physics.Raycast(rayStart, inward, out var rhit, 4.7f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                {
                    if (rhit.collider.GetComponentInParent<DoorInteractable>() != d)
                        blocker = $"BLOCKED({rhit.collider.name}@{rhit.point:F2})";
                }
                Debug.Log($"[ScooterSurvey] HOUSE_DOOR[{idx++}] house={h.name} center={c:F2} inward={inward:F2} out6.5={gOut:F2} path={blocker} | {string.Join(" ", heights)}");
            }

            var local = NetworkPlayerCharacter.LocalPlayer;
            if (local != null)
            {
                local.TeleportServer(match.ElectricScooter.Value.position + Vector3.right * 0.4f, 0f);
                Physics.SyncTransforms();
                bool mounted = match.TryMountScooterServer(local);
                Debug.Log($"[ScooterSurvey] HostMountTest mounted={mounted} IsRidingScooter={local.IsRidingScooter} SessionClientId={local.SessionClientId} ridden={match.ElectricScooter.Value.ridden}");
                Assert.IsTrue(mounted && local.IsRidingScooter, "Host player (SessionClientId=0) must mount and ride scooter!");
                match.DismountScooterServer(local);
            }
        }

        /// <summary>
        /// Records a 1280x720 30 FPS H.264 MP4 showcase video of the polished Electric Scooter in
        /// DetroitNeighborhood Hangout Mode across real gameplay scenarios:
        ///   1. Mounting &amp; back-foot kick-push launch + street carving on Eight Mile Court
        ///   2. Riding UP porch stairs, auto-opening a closed Detroit house front door &amp; riding inside
        ///   3. Riding back OUT through the closed house door &amp; DOWN the porch stairs + braking
        ///   4. Tight close-up pass showcasing articulated finger grip &amp; wide-deck staggered stance
        ///   5. Estate Swimming Pool edge test — proving the scooter cannot drive into OR jump over the pool
        /// Output: Porting/ElectricScooter/Videos/Detroit_Hangout_ElectricScooter_Showcase.mp4
        /// </summary>
        [UnityTest, Explicit, Timeout(1800000)]
        public IEnumerator RecordDetroitHangoutScooterVideo()
        {
            const int W = 1280, H = 720, Fps = 30;
            string outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "Porting", "ElectricScooter", "Videos"));
            string framesDir = Path.Combine(outDir, "Frames");
            Directory.CreateDirectory(outDir);
            Directory.CreateDirectory(framesDir);
            string outMp4 = Path.Combine(outDir, "Detroit_Hangout_ElectricScooter_Showcase.mp4");

            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            var start = SessionController.Instance.StartLocalHostAsync("127.0.0.1", 18826, "DetroitNeighborhood", hangout: true);
            yield return Until(() => start.IsCompleted, "Hangout host did not start");
            Assert.IsTrue(start.Result.success, start.Result.errorMessage);
            yield return Until(() => MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned && NetworkPlayerCharacter.LocalPlayer, "Hangout scene did not load", 240);

            var match = MatchStateNetwork.Instance;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Hangout did not open", 90);
            yield return GameSeconds(0.8f);

            var local = NetworkPlayerCharacter.LocalPlayer;
            Assert.IsNotNull(local, "Local player missing");
            Assert.IsTrue(match.IsScooterActive, "Electric scooter must be active in Detroit Hangout mode");

            var settings = RuntimePlayerSettings.Data;
            settings.antiAliasing = 2;
            settings.shadows = 0;
            settings.textureLimit = 0;
            settings.renderScale = 1f;
            settings.frameLimit = 0;
            settings.vSync = false;
            settings.brightness = 4.0f;
            RuntimePlayerSettings.Apply();
            var pipeline = UniversalRenderPipeline.asset;
            if (pipeline != null) { pipeline.shadowDistance = 30f; pipeline.mainLightShadowmapResolution = 1024; }

            local.SurvivorLook.Value = 0;
            if (local.survivorVisualRoot && local.survivorVisualRoot.TryGetComponent<SurvivorLooks>(out var looks))
                looks.Apply(0, force: true);

            // Deterministically select the cleanest open-porch Detroit house front door (prefer Lot_05_Colonial's open steps).
            DoorInteractable houseDoor = null;
            Vector3 doorInward = Vector3.forward;
            var allDoors = new List<DoorInteractable>(Object.FindObjectsByType<DoorInteractable>(FindObjectsSortMode.None));
            allDoors.Sort((a, b) =>
            {
                bool aCol = a.OutsideHouse != null && a.OutsideHouse.name.Contains("Lot_05_Colonial");
                bool bCol = b.OutsideHouse != null && b.OutsideHouse.name.Contains("Lot_05_Colonial");
                if (aCol != bCol) return aCol ? -1 : 1;
                string an = a.OutsideHouse != null ? a.OutsideHouse.name : "";
                string bn = b.OutsideHouse != null ? b.OutsideHouse.name : "";
                return string.CompareOrdinal(an, bn);
            });
            foreach (var d in allDoors)
            {
                if (d.OutsideHouse == null || !d.EntryInward(out var inw)) continue;
                if (Mathf.Abs(inw.z) < 0.8f) continue; // Prefer North/South houses directly off Eight Mile Court
                Vector3 c = d.TraversalCenter;
                if (Mathf.Sign(c.z) != Mathf.Sign(inw.z)) continue;
                Vector3 rayStart = new Vector3(c.x, c.y - 0.1f, c.z) - inw.normalized * 5.0f;
                bool blocked = Physics.Raycast(rayStart, inw.normalized, out var rhit, 4.7f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                               && rhit.collider.GetComponentInParent<DoorInteractable>() != d;
                if (!blocked)
                {
                    houseDoor = d;
                    doorInward = inw.normalized;
                    break;
                }
            }
            Assert.IsNotNull(houseDoor, "Could not find an unobstructed Detroit street house front door.");

            var pool = Object.FindAnyObjectByType<SwimWater>();
            Assert.IsNotNull(pool, "Could not find Detroit swimming pool SwimWater.");

            var main = Camera.main;
            Assert.IsNotNull(main, "Main camera missing");
            bool prevMainEnabled = main.enabled;
            int prevMainMask = main.cullingMask;
            var camGo = new GameObject("ScooterShowcaseCamera");
            var cam = camGo.AddComponent<Camera>();
            cam.CopyFrom(main);
            cam.fieldOfView = 48f;
            cam.nearClipPlane = 0.08f;
            cam.enabled = false;
            var mainData = main.GetUniversalAdditionalCameraData();
            var camData = cam.GetUniversalAdditionalCameraData();
            camData.renderPostProcessing = true;
            camData.volumeLayerMask = mainData.volumeLayerMask;
            camData.volumeTrigger = camGo.transform;
            camData.renderShadows = true;
            // Disable the player's own camera so CloseCameraBodyVisibility never hides the rider in tight doorways.
            main.enabled = false;
            main.cullingMask = 0;

            var rt = new RenderTexture(W, H, 24) { antiAliasing = 4 };
            cam.targetTexture = rt;
            var pixels = new Texture2D(W, H, TextureFormat.RGB24, false);
            var overlay = new ShowcaseOverlay(cam);
            var encoder = new ShowcaseEncoder(outMp4, W, H, Fps);
            var clock = new ShowcaseClock();
            Assert.IsTrue(ShowcaseClock.Available, "ShowcaseClock unavailable");
            Unity.Netcode.NetworkUpdateLoop.RegisterNetworkUpdate(clock, Unity.Netcode.NetworkUpdateStage.Initialization);
            float prevFixedDeltaTime = Time.fixedDeltaTime;
            // Lock physics tick rate 1:1 with the 30 FPS capture clock so every rendered video frame executes
            // exactly one deterministic FixedUpdate step (eliminating 50 Hz vs 30 Hz 1-2-2-1 frame cadence stutter!).
            Time.fixedDeltaTime = 1f / Fps;
            Time.captureFramerate = Fps;
            bool prevAllowUnfocused = PlayerMenuUI.AllowUnfocusedReviewInput;
            PlayerMenuUI.AllowUnfocusedReviewInput = true;
            typeof(PortReviewProbe).GetProperty(nameof(PortReviewProbe.ControlsLocalInput))?.GetSetMethod(true)?.Invoke(null, new object[] { true });

            int frameCount = 0;
            Vector3 lastRiderPos = local.transform.position;
            float smoothedMph = 0f;
            float maxFrontWheelGap = 0f;
            float maxRearWheelGap = 0f;
            Vector3 camPosSmoothed = Vector3.zero;
            Vector3 camLookSmoothed = Vector3.zero;
            Vector3 camOffsetSmoothed = Vector3.zero;
            Vector3 camLookOffsetSmoothed = Vector3.zero;
            float anchorYSmoothed = 0f;
            bool camInitialized = false;
            bool followInitialized = false;

            Vector3 ScooterAnchor()
            {
                var pres = ElectricScooterPresenter.Active;
                Vector3 raw = (pres != null && pres.IsShown && local.IsRidingScooter)
                    ? pres.WorldPosition
                    : MatchStateNetwork.GroundBelowScooter(local.transform.position);
                if (!followInitialized || Mathf.Abs(raw.y - anchorYSmoothed) > 1.2f)
                {
                    anchorYSmoothed = raw.y;
                }
                else
                {
                    anchorYSmoothed = Mathf.Lerp(anchorYSmoothed, raw.y, 1f - Mathf.Exp(-18f * (1f / Fps)));
                }
                return new Vector3(raw.x, anchorYSmoothed, raw.z);
            }

            void PlaceScooter(Vector3 worldPos, float yaw)
            {
                Vector3 g = MatchStateNetwork.GroundBelowScooter(worldPos);
                var st = match.ElectricScooter.Value;
                st.active = true;
                st.ridden = false;
                st.riderId = 0;
                st.position = g;
                st.yaw = yaw;
                st.battery = 100f;
                match.ElectricScooter.Value = st;
            }

            void SetCameraImmediate(Vector3 pos, Vector3 look)
            {
                camPosSmoothed = pos;
                camLookSmoothed = look;
                camInitialized = true;
                followInitialized = false;
                camGo.transform.position = pos;
                camGo.transform.LookAt(look);
            }

            void SetFollowCameraImmediate(Vector3 offset, Vector3 lookOffset)
            {
                followInitialized = false;
                Vector3 a = ScooterAnchor();
                camOffsetSmoothed = offset;
                camLookOffsetSmoothed = lookOffset;
                followInitialized = true;
                camPosSmoothed = a + offset;
                camLookSmoothed = a + lookOffset;
                camInitialized = true;
                camGo.transform.position = camPosSmoothed;
                camGo.transform.LookAt(camLookSmoothed);
            }

            // Smooths only the relative offset around the grounded scooter anchor so the subject never jitters or oscillates in frame!
            void UpdateFollowCamera(Vector3 desiredOffset, Vector3 desiredLookOffset, float offsetLerp = 8f)
            {
                float dt = 1f / Fps;
                Vector3 a = ScooterAnchor();
                if (!followInitialized)
                {
                    camOffsetSmoothed = desiredOffset;
                    camLookOffsetSmoothed = desiredLookOffset;
                    followInitialized = true;
                }
                else
                {
                    float k = 1f - Mathf.Exp(-offsetLerp * dt);
                    camOffsetSmoothed = Vector3.Lerp(camOffsetSmoothed, desiredOffset, k);
                    camLookOffsetSmoothed = Vector3.Lerp(camLookOffsetSmoothed, desiredLookOffset, k);
                }
                camPosSmoothed = a + camOffsetSmoothed;
                camLookSmoothed = a + camLookOffsetSmoothed;
                camInitialized = true;
                camGo.transform.position = camPosSmoothed;
                camGo.transform.LookAt(camLookSmoothed);
            }

            void UpdateCamera(Vector3 desiredPos, Vector3 desiredLook, float posLerp = 8f, float lookLerp = 10f, bool collideWalls = false)
            {
                Vector3 safePos = desiredPos;
                if (collideWalls)
                {
                    Vector3 pivot = ScooterAnchor() + Vector3.up * 1.25f;
                    Vector3 toCam = desiredPos - pivot;
                    float dist = toCam.magnitude;
                    if (dist > 0.35f)
                    {
                        var hits = Physics.SphereCastAll(pivot, 0.18f, toCam / dist, dist, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                        float nearest = dist;
                        for (int i = 0; i < hits.Length; i++)
                        {
                            var h = hits[i];
                            if (h.collider == null || h.transform.IsChildOf(local.transform)) continue;
                            if (h.collider.GetComponentInParent<NetworkPlayerCharacter>() != null) continue;
                            if (h.collider.GetComponentInParent<DoorInteractable>() != null) continue;
                            if (h.distance > 0.35f && h.distance < nearest) nearest = h.distance;
                        }
                        if (nearest < dist) safePos = pivot + (toCam / dist) * Mathf.Max(0.95f, nearest - 0.16f);
                    }
                }

                float dt = 1f / Fps;
                if (!camInitialized)
                {
                    camPosSmoothed = safePos;
                    camLookSmoothed = desiredLook;
                    camInitialized = true;
                }
                else
                {
                    camPosSmoothed = Vector3.Lerp(camPosSmoothed, safePos, 1f - Mathf.Exp(-posLerp * dt));
                    camLookSmoothed = Vector3.Lerp(camLookSmoothed, desiredLook, 1f - Mathf.Exp(-lookLerp * dt));
                }
                camGo.transform.position = camPosSmoothed;
                camGo.transform.LookAt(camLookSmoothed);
            }

            void CaptureFrame(string saveKeyFrameName = null)
            {
                float dt = 1f / Fps;
                Vector3 delta = local.transform.position - lastRiderPos;
                delta.y = 0f;
                float instMph = delta.sqrMagnitude < 4f ? (delta.magnitude / dt) * 2.23694f : 0f;
                smoothedMph = Mathf.Lerp(smoothedMph, instMph, 0.22f);
                lastRiderPos = local.transform.position;

                var pres = ElectricScooterPresenter.Active;
                if (pres != null && pres.IsShown && local.IsRidingScooter)
                {
                    if (pres.FrontWheelGroundGap > maxFrontWheelGap) maxFrontWheelGap = pres.FrontWheelGroundGap;
                    if (pres.RearWheelGroundGap > maxRearWheelGap) maxRearWheelGap = pres.RearWheelGroundGap;
                }

                int bat = ElectricScooterRules.BatteryPercentInt(match.ScooterBatteryPercent);
                string speedHud = local.IsRidingScooter
                    ? $"ZAP SCOOTER  ·  {Mathf.RoundToInt(smoothedMph)} MPH  ·  BATTERY {bat}%"
                    : $"DETROIT HANGOUT  ·  SCOOTER {bat}%";
                overlay.SetScore(speedHud);
                overlay.Tick(dt);
                Canvas.ForceUpdateCanvases();

                cam.Render();
                RenderTexture.active = rt;
                pixels.ReadPixels(new Rect(0, 0, W, H), 0, 0);
                pixels.Apply();
                RenderTexture.active = null;
                encoder.Write(pixels.GetRawTextureData());
                if (!string.IsNullOrEmpty(saveKeyFrameName))
                {
                    File.WriteAllBytes(Path.Combine(framesDir, saveKeyFrameName + ".png"), pixels.EncodeToPNG());
                }
                frameCount++;
            }

            IEnumerator Drive(float seconds, Func<float, (Vector2 move, float yaw, bool jump)> inputFn, Action<float> camFn, string snapAtMid = null, float snapFraction = 0.5f)
            {
                int total = Mathf.Max(1, Mathf.RoundToInt(seconds * Fps));
                int snapIdx = Mathf.Clamp(Mathf.RoundToInt((total - 1) * snapFraction), 0, total - 1);
                for (int i = 0; i < total; i++)
                {
                    float t = i / (float)Mathf.Max(1, total - 1);
                    var (mv, yaw, jmp) = inputFn(t);
                    local.SetReviewPredictionInput(mv, yaw, false, jmp);
                    yield return null;
                    camFn(t);
                    CaptureFrame(i == snapIdx ? snapAtMid : null);
                }
            }

            try
            {
                // Pick an open street lane on Eight Mile Court where BOTH the scooter path AND camera sightline are free of parked cars/props.
                Vector3 streetStart = MatchStateNetwork.GroundBelowScooter(new Vector3(-9.5f, 0.5f, 0.2f));
                float streetZ = streetStart.z;
                bool SightAndLaneClear(Vector3 s)
                {
                    Vector3 camProbe = s + new Vector3(2.25f, 1.35f, -2.55f);
                    for (float dx = -1.5f; dx <= 8.5f; dx += 2.0f)
                    {
                        Vector3 pt = s + new Vector3(dx, 1.15f, 0f);
                        if (Physics.CheckSphere(pt, 0.72f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return false;
                    }
                    if (Physics.CheckSphere(camProbe, 0.75f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return false;
                    if (Physics.Linecast(camProbe, s + Vector3.up * 1.1f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return false;
                    return true;
                }
                foreach (float candZ in new[] { 0.4f, -0.6f, 1.4f, -1.6f })
                {
                    bool found = false;
                    foreach (float candX in new[] { -10.0f, -5.0f, 0.0f, -15.0f, 5.0f })
                    {
                        Vector3 cand = MatchStateNetwork.GroundBelowScooter(new Vector3(candX, 0.5f, candZ));
                        if (Mathf.Abs(cand.y) < 0.2f && SightAndLaneClear(cand))
                        {
                            streetStart = cand;
                            streetZ = cand.z;
                            found = true;
                            break;
                        }
                    }
                    if (found) break;
                }
                PlaceScooter(streetStart, 90f);
                local.TeleportServer(streetStart + new Vector3(-1.35f, 0.02f, -0.55f), 68f);
                Physics.SyncTransforms();
                lastRiderPos = local.transform.position;
                yield return null; yield return null;

                overlay.SetPlace("DETROIT HANGOUT  ·  EIGHT MILE COURT");
                overlay.Title("ZAP ELECTRIC SCOOTER", "DETROIT HANGOUT  ·  ANIMATIONS, PORCHES & POOL GUARD");
                SetCameraImmediate(streetStart + new Vector3(2.40f, 1.28f, -2.55f), streetStart + Vector3.up * 0.95f);

                yield return Drive(1.6f,
                    t => t > 0.45f ? (new Vector2(0f, 0.65f), 68f, false) : (Vector2.zero, 68f, false),
                    t => UpdateCamera(
                        streetStart + new Vector3(Mathf.Lerp(2.40f, 2.15f, t), 1.26f, Mathf.Lerp(-2.55f, -2.35f, t)),
                        local.transform.position + Vector3.up * 0.96f, 6f, 10f, false));
                overlay.Title("", "");

                Assert.IsTrue(match.TryMountScooterServer(local), "Failed to mount scooter in Scene 1");
                Assert.IsTrue(local.IsRidingScooter, "Host player must be riding scooter immediately after mount");
                yield return null;
                overlay.Say("MOUNT · KICK-PUSH LAUNCH & WIDE-DECK STANCE", new Color(0.45f, 1f, 0.55f), 3.4f, true);
                SetFollowCameraImmediate(new Vector3(2.25f, 1.25f, -2.35f), new Vector3(0.05f, 0.96f, 0f));
                yield return Drive(0.7f,
                    _ => (Vector2.zero, 90f, false),
                    _ => UpdateFollowCamera(
                        new Vector3(2.25f, 1.25f, -2.35f),
                        new Vector3(0.05f, 0.96f, 0f), 10f),
                    snapAtMid: "01_mounted_idle");

                // Kick-push takeoff + side-tracking shot locked cleanly to scooter anchor so motion is 100% butter-smooth!
                yield return Drive(2.4f,
                    t => (Vector2.up, 90f, false),
                    t => UpdateFollowCamera(
                        new Vector3(1.25f, 1.24f, -2.95f),
                        new Vector3(0.22f, 0.96f, 0f), 8f),
                    snapAtMid: "02_kickpush_and_cruise", snapFraction: 0.14f);

                // Smooth S-carve weave down Eight Mile Court showing body lean, active head look & handlebar steering!
                overlay.Say("CARVING TURNS · DYNAMIC BODY LEAN & HEAD LOOK", Color.white, 3.0f, true);
                yield return Drive(3.2f,
                    t =>
                    {
                        float yaw = 90f + Mathf.Sin(t * Mathf.PI * 2.0f) * 20f;
                        return (new Vector2(0f, 0.72f), yaw, false);
                    },
                    t =>
                    {
                        Vector3 fwd = local.transform.forward;
                        Vector3 side = local.transform.right;
                        UpdateFollowCamera(
                            -fwd * 3.15f - side * 0.95f + Vector3.up * 1.38f,
                            fwd * 0.85f + Vector3.up * 0.92f, 6f);
                    },
                    snapAtMid: "03_street_carving");

                // ============================================================================================
                // SCENE 2: RIDING UP PORCH STAIRS, AUTO-OPENING CLOSED FRONT DOOR & INTO A DETROIT HOUSE
                // ============================================================================================
                houseDoor.IsOpen.Value = false;
                yield return null;
                Vector3 doorCenter = houseDoor.TraversalCenter;
                float inYaw = Quaternion.LookRotation(doorInward, Vector3.up).eulerAngles.y;
                float outYaw = Quaternion.LookRotation(-doorInward, Vector3.up).eulerAngles.y;
                Vector3 sideVec = Vector3.Cross(Vector3.up, doorInward).normalized;

                Vector3 porchApproach = MatchStateNetwork.GroundBelowScooter(new Vector3(doorCenter.x, 1.0f, doorCenter.z) - doorInward * 11.5f);
                local.TeleportServer(porchApproach + Vector3.up * 0.02f, inYaw);
                Physics.SyncTransforms();
                lastRiderPos = local.transform.position;
                yield return null;

                overlay.SetPlace($"EIGHT MILE COURT  ·  {houseDoor.OutsideHouse.name.Replace('_', ' ').ToUpperInvariant()}");
                overlay.Say("RIDING UP PORCH STAIRS & THROUGH CLOSED FRONT DOOR", new Color(1f, 0.90f, 0.45f), 4.0f, true);
                SetFollowCameraImmediate(-doorInward * 3.1f + sideVec * 2.65f + Vector3.up * 1.55f, doorInward * 1.0f + Vector3.up * 1.0f);

                float peakPorchY = 0f;
                bool doorOpenedIn = false;
                Vector3 insideGoal = new Vector3(doorCenter.x, doorCenter.y, doorCenter.z) + doorInward * 2.8f;
                yield return Drive(3.6f,
                    t =>
                    {
                        Vector3 toGoal = insideGoal - local.transform.position;
                        toGoal.y = 0f;
                        if (Vector3.Dot(toGoal, doorInward) <= 0.35f) return (Vector2.zero, inYaw, false);
                        float aimYaw = Quaternion.LookRotation(toGoal.normalized, Vector3.up).eulerAngles.y;
                        float distToDoor = Vector3.Dot(new Vector3(doorCenter.x, 0f, doorCenter.z) - new Vector3(local.transform.position.x, 0f, local.transform.position.z), doorInward);
                        float thr = distToDoor < 6.0f && distToDoor > -1.5f ? 0.62f : 0.78f;
                        return (new Vector2(0f, thr), aimYaw, false);
                    },
                    t =>
                    {
                        if (local.transform.position.y > peakPorchY) peakPorchY = local.transform.position.y;
                        if (houseDoor.IsOpen.Value) doorOpenedIn = true;
                        float distToDoor = Vector3.Dot(new Vector3(doorCenter.x, 0f, doorCenter.z) - new Vector3(local.transform.position.x, 0f, local.transform.position.z), doorInward);
                        float doorBlend = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(3.2f, 0.4f, distToDoor));
                        Vector3 desiredOff = Vector3.Lerp(
                            -doorInward * 3.1f + sideVec * 2.65f + Vector3.up * 1.55f,
                            -doorInward * 2.35f + sideVec * 0.45f + Vector3.up * 1.48f,
                            doorBlend);
                        UpdateFollowCamera(desiredOff, doorInward * 1.0f + Vector3.up * 1.0f, 7f);
                    },
                    snapAtMid: "04_up_stairs_and_door", snapFraction: 0.42f);

                Debug.Log($"[ScooterVideo] Scene2 UP stairs ({houseDoor.OutsideHouse.name}): endPos={local.transform.position:F2} peakY={peakPorchY:F2} doorOpened={doorOpenedIn}");
                Assert.Greater(peakPorchY, 0.75f, "Rider should climb cleanly up the Detroit house porch stairs!");
                Assert.IsTrue(doorOpenedIn, "Closed house front door should auto-open when riding up the porch!");

                // Brief inside-house turn around so viewer sees rider inside the Detroit house living room.
                yield return Drive(1.1f,
                    t => (Vector2.zero, Mathf.LerpAngle(inYaw, outYaw, Mathf.SmoothStep(0f, 1f, t)), false),
                    _ => UpdateFollowCamera(
                        -doorInward * 2.05f - sideVec * 1.25f + Vector3.up * 1.42f,
                        Vector3.up * 0.95f, 6f),
                    snapAtMid: "05_inside_house");

                // ============================================================================================
                // SCENE 3: RIDING BACK OUT THE CLOSED HOUSE DOOR & DOWN THE PORCH STAIRS TO THE STREET
                // ============================================================================================
                houseDoor.IsOpen.Value = false;
                yield return null;
                Vector3 insideSpot = MatchStateNetwork.GroundBelowScooter(new Vector3(doorCenter.x, doorCenter.y + 0.2f, doorCenter.z) + doorInward * 2.8f);
                local.TeleportServer(insideSpot + Vector3.up * 0.02f, outYaw);
                Physics.SyncTransforms();
                lastRiderPos = local.transform.position;
                yield return null;

                overlay.Say("RIDING OUT CLOSED DOOR & DOWN PORCH STAIRS", new Color(0.55f, 0.95f, 1f), 4.0f, true);
                SetFollowCameraImmediate(-doorInward * 3.8f + sideVec * 3.1f + Vector3.up * 1.40f, Vector3.up * 0.88f);

                bool doorOpenedOut = false;
                // Stop cleanly on the concrete front sidewalk (~7.8m outside door) before the street grass/curb.
                Vector3 streetGoal = new Vector3(doorCenter.x, 0f, doorCenter.z) - doorInward * 7.8f;
                yield return Drive(2.8f,
                    t =>
                    {
                        Vector3 toOut = streetGoal - local.transform.position;
                        toOut.y = 0f;
                        if (Vector3.Dot(toOut, -doorInward) <= 0.35f) return (Vector2.zero, outYaw, false);
                        float aimYaw = Quaternion.LookRotation(toOut.normalized, Vector3.up).eulerAngles.y;
                        float distOutside = Vector3.Dot(new Vector3(local.transform.position.x, 0f, local.transform.position.z) - new Vector3(doorCenter.x, 0f, doorCenter.z), -doorInward);
                        float thr = distOutside < 5.5f ? 0.65f : 0.85f;
                        return (new Vector2(0f, thr), aimYaw, false);
                    },
                    t =>
                    {
                        if (houseDoor.IsOpen.Value) doorOpenedOut = true;
                        float s = Mathf.SmoothStep(0f, 1f, t);
                        Vector3 off = Vector3.Lerp(
                            -doorInward * 3.6f + sideVec * 3.1f + Vector3.up * 1.38f,
                            doorInward * 1.6f + sideVec * 2.85f + Vector3.up * 1.18f,
                            s);
                        UpdateFollowCamera(off, Vector3.up * 0.88f, 8f);
                    },
                    snapAtMid: "06_down_porch_stairs", snapFraction: 0.38f);

                yield return Drive(1.0f,
                    _ => (Vector2.zero, outYaw, false),
                    _ => UpdateFollowCamera(
                        doorInward * 1.8f + sideVec * 2.75f + Vector3.up * 1.18f,
                        Vector3.up * 0.88f, 8f));

                Debug.Log($"[ScooterVideo] Scene3 DOWN stairs: endPos={local.transform.position:F2} scooterPos={ElectricScooterPresenter.Active?.WorldPosition:F2} doorOpenedOut={doorOpenedOut}");
                Assert.IsTrue(doorOpenedOut, "Closed front door must auto-open when riding OUT from inside the house!");
                Assert.Less(local.transform.position.y, 0.25f, "Rider should descend cleanly down the porch stairs to street level!");

                // ============================================================================================
                // SCENE 4: CLOSE-UP DETAIL PASS (ARTICULATED FINGERS ON GRIPS + WIDE-DECK STAGGERED STANCE)
                // ============================================================================================
                Vector3 detailStart = MatchStateNetwork.GroundBelowScooter(new Vector3(streetStart.x + 2.5f, 0.5f, streetZ));
                local.TeleportServer(detailStart + Vector3.up * 0.02f, 90f);
                Physics.SyncTransforms();
                lastRiderPos = local.transform.position;
                yield return null;

                overlay.SetPlace("EIGHT MILE COURT  ·  DETAIL PASS");
                overlay.Say("ARTICULATED FINGER GRIP & WIDENED DECK STANCE", new Color(0.55f, 1f, 0.65f), 4.2f, true);
                SetFollowCameraImmediate(new Vector3(2.42f * 0.72f, 1.38f, -2.42f * 0.78f), new Vector3(0.18f, 1.06f, 0f));

                yield return Drive(4.0f,
                    t => (new Vector2(0f, 0.55f), 90f + Mathf.Sin(t * Mathf.PI * 1.5f) * 8f, false),
                    t =>
                    {
                        float height = Mathf.Lerp(1.38f, 1.12f, Mathf.SmoothStep(0f, 1f, t));
                        float dist = Mathf.Lerp(2.42f, 2.75f, Mathf.SmoothStep(0f, 1f, t));
                        float lookY = Mathf.Lerp(1.06f, 0.96f, Mathf.SmoothStep(0f, 1f, t));
                        Vector3 off = new Vector3(dist * 0.72f, height, -dist * 0.78f);
                        UpdateFollowCamera(off, new Vector3(0.18f, lookY, 0f), 10f);
                    },
                    snapAtMid: "07_closeup_grip_and_stance");

                // ============================================================================================
                // SCENE 5: SWIMMING POOL GUARD — CANNOT DRIVE INTO OR JUMP OVER THE DETROIT ESTATE POOL!
                // ============================================================================================
                // Find an unobstructed flat-stone coping apron along the West or East pool deck (free of chaise loungers & tables).
                Vector3 poolStart = MatchStateNetwork.GroundBelowScooter(new Vector3(pool.Area.min.x - 2.3f, 1.5f, pool.Area.min.z + 4.5f));
                float poolApproachYaw = 90f;
                float poolSlideYawStart = 35f;
                float poolSlideYawEnd = 5f;
                float poolCamSign = 1f; // +1 = camera across pool (East of West coping), -1 = West of East coping
                foreach (float zCand in new[] { pool.Area.min.z + 5.0f, pool.Area.center.z - 1.5f, pool.Area.min.z + 9.0f, pool.Area.min.z + 13.0f })
                {
                    Vector3 gW = MatchStateNetwork.GroundBelowScooter(new Vector3(pool.Area.min.x - 2.2f, 1.5f, zCand));
                    Vector3 gWEdge = MatchStateNetwork.GroundBelowScooter(new Vector3(pool.Area.min.x - 1.15f, 1.5f, zCand));
                    bool clearW = Mathf.Abs(gW.y) < 0.08f && Mathf.Abs(gWEdge.y) < 0.08f &&
                                  !Physics.CheckCapsule(gW + Vector3.up * 0.95f, gWEdge + Vector3.up * 0.95f, 0.42f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                    if (clearW)
                    {
                        poolStart = gW;
                        poolApproachYaw = 90f;
                        poolSlideYawStart = 35f;
                        poolSlideYawEnd = 4f;
                        poolCamSign = 1f;
                        break;
                    }
                    Vector3 gE = MatchStateNetwork.GroundBelowScooter(new Vector3(pool.Area.max.x + 2.2f, 1.5f, zCand));
                    Vector3 gEEdge = MatchStateNetwork.GroundBelowScooter(new Vector3(pool.Area.max.x + 1.15f, 1.5f, zCand));
                    bool clearE = Mathf.Abs(gE.y) < 0.08f && Mathf.Abs(gEEdge.y) < 0.08f &&
                                  !Physics.CheckCapsule(gE + Vector3.up * 0.95f, gEEdge + Vector3.up * 0.95f, 0.42f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                    if (clearE)
                    {
                        poolStart = gE;
                        poolApproachYaw = 270f;
                        poolSlideYawStart = 325f;
                        poolSlideYawEnd = 356f;
                        poolCamSign = -1f;
                        break;
                    }
                }
                float waterEdgeX = poolCamSign > 0f ? pool.Area.min.x : pool.Area.max.x;
                local.TeleportServer(poolStart + Vector3.up * 0.02f, poolApproachYaw);
                Physics.SyncTransforms();
                lastRiderPos = local.transform.position;
                yield return null;

                overlay.SetPlace("DETROIT ESTATE  ·  SWIMMING POOL");
                overlay.Say("SWIMMING POOL GUARD · CANNOT DRIVE INTO OR OVER POOL", new Color(0.45f, 0.90f, 1f), 4.5f, true);
                SetCameraImmediate(new Vector3(waterEdgeX + poolCamSign * 2.8f, 2.05f, poolStart.z - 4.4f),
                    new Vector3(waterEdgeX - poolCamSign * 0.8f, 0.55f, poolStart.z));

                bool everEnteredWater = false;

                yield return Drive(2.4f,
                    _ => (Vector2.up, poolApproachYaw, false),
                    _ =>
                    {
                        if (local.IsSwimming || SwimWater.OverAnyFootprint(local.transform.position, 0.20f, out SwimWater _)) everEnteredWater = true;
                        UpdateCamera(
                            new Vector3(waterEdgeX + poolCamSign * 2.8f, 2.05f, poolStart.z - 4.4f),
                            new Vector3(waterEdgeX - poolCamSign * 0.9f, 0.58f, poolStart.z), 5f, 9f, false);
                    },
                    snapAtMid: "08_pool_blocked_front");

                float frontTireX = local.transform.position.x + poolCamSign * 0.73f;
                float copingClearance = (waterEdgeX - frontTireX) * poolCamSign;
                Debug.Log($"[ScooterVideo] Scene5A pool={pool.Area.min:F2}..{pool.Area.max:F2} riderPos={local.transform.position:F2} frontTireX={frontTireX:F2} clearance={copingClearance:F2}m");
                Assert.Greater(copingClearance, 0.35f, "Front tire of stopped scooter must stay cleanly on dry patio coping!");

                overlay.Say("JUMP ATTEMPT BLOCKED AT COPING — NO RIDING OVER POOL", new Color(1f, 0.65f, 0.40f), 3.0f, true);
                float jumpBaseY = local.transform.position.y;
                float jumpPeakY = jumpBaseY;
                yield return Drive(1.6f,
                    t => (Vector2.up, poolApproachYaw, t > 0.12f && t < 0.32f),
                    _ =>
                    {
                        if (local.transform.position.y > jumpPeakY) jumpPeakY = local.transform.position.y;
                        if (local.IsSwimming || SwimWater.OverAnyFootprint(local.transform.position, 0.20f, out SwimWater _)) everEnteredWater = true;
                        UpdateCamera(
                            new Vector3(waterEdgeX + poolCamSign * 2.9f, 1.90f, poolStart.z + 3.6f),
                            new Vector3(waterEdgeX - poolCamSign * 0.9f, 0.60f, poolStart.z), 5f, 9f, false);
                    },
                    snapAtMid: "09_pool_jump_blocked");

                float jumpRise = jumpPeakY - jumpBaseY;
                Debug.Log($"[ScooterVideo] Scene5B baseY={jumpBaseY:F2} peakY={jumpPeakY:F2} rise={jumpRise:F3}m pos={local.transform.position:F2}");
                Assert.Less(jumpRise, 0.12f, "Scooter jump at pool coping must stay hard-blocked!");

                overlay.Say("SMOOTH SLIDE ALONG POOL COPING · RIDING PAST WATER", new Color(0.50f, 1f, 0.65f), 3.6f, true);
                yield return Drive(3.4f,
                    t =>
                    {
                        float yaw = t < 0.55f ? poolSlideYawStart : Mathf.LerpAngle(poolSlideYawStart, poolSlideYawEnd, Mathf.SmoothStep(0f, 1f, (t - 0.55f) / 0.35f));
                        return (new Vector2(0f, 0.72f), yaw, false);
                    },
                    _ =>
                    {
                        if (local.IsSwimming || SwimWater.OverAnyFootprint(local.transform.position, 0.20f, out SwimWater _)) everEnteredWater = true;
                        // Keep camera cleanly inside the pool water basin looking across toward the dry coping (zero perimeter fence!)
                        UpdateCamera(
                            new Vector3(pool.Area.center.x, 2.25f, local.transform.position.z - 4.2f),
                            new Vector3(waterEdgeX - poolCamSign * 0.8f, 0.58f, local.transform.position.z + 1.2f), 5f, 9f, false);
                    },
                    snapAtMid: "10_pool_edge_slide");

                match.DismountScooterServer(local);
                yield return Drive(1.5f,
                    _ => (Vector2.zero, 285f, false),
                    _ => UpdateCamera(
                        local.transform.position + new Vector3(2.8f, 1.55f, -2.8f),
                        local.transform.position + Vector3.up * 0.85f, 5f, 9f, false));

                Assert.IsFalse(everEnteredWater, "Scooter must NEVER enter or ride over the swimming pool!");
                Debug.Log($"[ScooterVideo] WheelGroundCheck maxFrontGap={maxFrontWheelGap:F4}m maxRearGap={maxRearWheelGap:F4}m");
                Assert.Less(maxFrontWheelGap, 0.015f, "Front scooter wheel must never float above the ground/sidewalk/stairs!");
                Assert.Less(maxRearWheelGap, 0.015f, "Rear scooter wheel must never float above the ground/sidewalk/stairs!");
                Debug.Log($"[ScooterVideo] COMPLETE! frames={frameCount} ({frameCount / (float)Fps:F1}s) file={outMp4}");
            }
            finally
            {
                Time.fixedDeltaTime = prevFixedDeltaTime;
                if (main)
                {
                    main.enabled = prevMainEnabled;
                    main.cullingMask = prevMainMask;
                }
                PlayerMenuUI.AllowUnfocusedReviewInput = prevAllowUnfocused;
                typeof(PortReviewProbe).GetProperty(nameof(PortReviewProbe.ControlsLocalInput))?.GetSetMethod(true)?.Invoke(null, new object[] { false });
                Time.captureFramerate = 0;
                Unity.Netcode.NetworkUpdateLoop.UnregisterNetworkUpdate(clock, Unity.Netcode.NetworkUpdateStage.Initialization);
                encoder.Dispose();
                Object.Destroy(pixels);
                Object.Destroy(rt);
                Object.Destroy(camGo);
                if (overlay.Root) Object.Destroy(overlay.Root);
            }

            Assert.IsTrue(File.Exists(outMp4) && new FileInfo(outMp4).Length > 100_000, $"Expected valid MP4 video at {outMp4}");
        }
    }
}
#endif
