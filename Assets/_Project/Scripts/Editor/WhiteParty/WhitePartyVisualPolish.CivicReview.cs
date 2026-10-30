#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using ProjectHollywood.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
using L = ProjectHollywood.Gameplay.WhitePartyLayout;

namespace ProjectHollywood.Editor.WhiteParty
{
    public static partial class WhitePartyVisualPolish
    {
        public const string CivicOutput = "Recordings/WhiteParty_CivicPass_2026-10-29";

        [MenuItem("ProjectHollywood/White Party/Improve civic props and verify")]
        public static void ApplyCivicAndVerify()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Directory.CreateDirectory(CivicOutput);
            var scene = EditorSceneManager.OpenScene(WhitePartyBuilder.ScenePath, OpenSceneMode.Single);
            if (!File.Exists(CivicOutput + "/WhiteParty.before.unity")) File.Copy(WhitePartyBuilder.ScenePath, CivicOutput + "/WhiteParty.before.unity");
            if (!Directory.Exists(CivicOutput + "/before")) CaptureCivic("before");
            string signature = WhitePartyBuildingPolish.GameplaySignature(); long before = VisibleTriangles();
            int lights = Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Length;
            ApplyToOpenScene(); long first = VisibleTriangles(); int moving = CivicMovingCount(); int count = root.GetComponentsInChildren<MeshRenderer>().Length;
            ApplyToOpenScene();
            if (first != VisibleTriangles() || moving != CivicMovingCount() || count != root.GetComponentsInChildren<MeshRenderer>().Length)
                throw new InvalidOperationException("Civic geometry accumulates on reapplication.");
            WhitePartyBuilder.RebuildSnowCapsForOpenScene();
            first = VisibleTriangles(); WhitePartyBuilder.RebuildSnowCapsForOpenScene();
            if (first != VisibleTriangles()) throw new InvalidOperationException("Civic snow refresh changes on reapplication.");
            if (lights != Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Length) throw new InvalidOperationException("Civic pass added lights.");
            if (signature != WhitePartyBuildingPolish.GameplaySignature()) throw new InvalidOperationException("Civic pass changed gameplay/collision identity.");
            report.Add($"PASS stable repeated application and snow refresh. {count} static prop batches; {moving} generated moving renderers. Scene triangles {VisibleTriangles():N0}, change {VisibleTriangles() - before:+#,0;-#,0;0}; {lights} lights.");
            AssetDatabase.SaveAssets(); EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
            int failures = WhitePartyValidation.Run();
            File.Copy(WhitePartyBuilder.Output + "/validation.txt", CivicOutput + "/validation.txt", true);
            if (failures > 0) throw new InvalidOperationException("Civic level validation failures: " + failures);
            OcclusionCullingBake.BakeWhiteParty();
            EditorSceneManager.OpenScene(WhitePartyBuilder.ScenePath, OpenSceneMode.Single);
            if (signature != WhitePartyBuildingPolish.GameplaySignature()) throw new InvalidOperationException("Saved civic scene changed gameplay/collision identity.");
            CivicRendererAudit(); CaptureCivic("after");
            if (signature != WhitePartyBuildingPolish.GameplaySignature()) throw new InvalidOperationException("Civic review changed gameplay identity.");
            report.Add("PASS collision, serialized gameplay, checkpoint and network identity preserved: " + signature);
            report.Add("PASS saved-scene traversal/assets and occlusion; original train/sweep references and dynamic flags preserved.");
            File.WriteAllLines(CivicOutput + "/report.txt", report); Debug.Log("[WhitePartyCivic] Complete. " + string.Join(" | ", report));
        }

        static int CivicMovingCount() => Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None)
            .Count(r => r.name.StartsWith("FP_Train", StringComparison.Ordinal) || r.name.StartsWith("CV_Moving", StringComparison.Ordinal));

        static void CivicRendererAudit()
        {
            var renderers = Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var r in renderers.Where(r => r.name.StartsWith("CV_Moving", StringComparison.Ordinal) || r.name.StartsWith("FP_Train", StringComparison.Ordinal)))
            {
                if (GameObjectUtility.GetStaticEditorFlags(r.gameObject) != 0) throw new InvalidOperationException("Static moving detail: " + r.name);
                if (r.name.StartsWith("CV_Moving", StringComparison.Ordinal) && !r.GetComponentInParent<SearchlightSweep>()) throw new InvalidOperationException("Detached searchlight detail.");
                if (r.name.StartsWith("FP_Train", StringComparison.Ordinal) && !r.GetComponentInParent<SubwayTrainPresenter>()) throw new InvalidOperationException("Detached train detail.");
            }
            foreach (string name in new[] { "Gilded railings", "Running rails", "Sleepers", "Third rail", "Signal post", "Signal aspect", "Arrival board", "Relay racks and desk", "Relay lamps", "Locker", "Canopy posts", "Canopy roof", "Canopy valance", "Canopy bulbs", "Canopy snow", "Step and repeat", "Step and repeat frame", "Press line stanchions", "Press line ropes", "Searchlight stand", "Searchlight drum", "Searchlight lens", "Police sawhorses", "Burn barrel", "Barrel fire" })
            {
                var old = renderers.Where(r => r.name == name).ToArray();
                if (old.Length == 0 || old.Any(r => r.enabled)) throw new InvalidOperationException("Unreplaced civic placeholder: " + name);
            }
            File.WriteAllLines(CivicOutput + "/scene-audit.txt", new[] {
                "Visible mesh triangles: " + VisibleTriangles(), "Lights: " + Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Length,
                "Generated moving renderers: " + CivicMovingCount(), "PASS original placeholders disabled and generated moving details retain their owners with zero static flags.",
                "Gameplay signature: " + WhitePartyBuildingPolish.GameplaySignature()
            });
            report.Add("PASS placeholder replacement and saved moving-detail attachment/static-flag audit.");
        }

        [MenuItem("ProjectHollywood/White Party/Capture civic prop views")]
        public static void CaptureSavedCivic()
        { EditorSceneManager.OpenScene(WhitePartyBuilder.ScenePath, OpenSceneMode.Single); CaptureCivic("after"); }

        static void CaptureCivic(string label)
        {
            string dir = CivicOutput + "/" + label; Directory.CreateDirectory(dir);
            var go = new GameObject("Temporary civic review camera"); var cam = go.AddComponent<Camera>();
            cam.fieldOfView = 59; cam.nearClipPlane = .055f; cam.farClipPlane = 250; cam.allowHDR = true; cam.useOcclusionCulling = false;
            cam.clearFlags = CameraClearFlags.Skybox;
            var data = go.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>(); data.renderPostProcessing = true;
            data.antialiasing = UnityEngine.Rendering.Universal.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            float ambient = RenderSettings.ambientIntensity; RenderSettings.ambientIntensity = ambient * 2.5f;
            var shots = new (string name, Vector3 p, Vector3 look)[] {
                ("01_townhouse_stair", V(34, 2.8f, 18), V(36.45f, 3.9f, 20.8f)),
                ("02_townhouse_landing", V(33.8f, 6.95f, 20.8f), V(36.4f, 6.1f, 18.1f)),
                ("03_subway_entrance", V(15, 2, -10), V(18, .4f, -7.3f)),
                ("04_subway_footbridge", V(58, -4.3f, -5.5f), V(62.4f, -2.6f, -2)),
                ("05_back_entrance", V(65, 2, -15), V(62.4f, 0, -11)),
                ("06_construction_guardrails", V(-46, 5.8f, -58), V(-55, 4.7f, -65)),
                ("07_platform_trackwork", V(49, -4.45f, -5.15f), V(53, -6.6f, -1)),
                ("08_track_fasteners", V(48.5f, -5.8f, -4), V(49.5f, -6.9f, -3.4f)),
                ("09_end_of_line_signal", V(65.4f, -4.3f, -3.7f), V(68.2f, -4.3f, -3.95f)),
                ("10_signal_room_relays", V(0, -4.35f, 6.65f), V(-.8f, -4.7f, 9.15f)),
                ("11_signal_control_desk", V(.15f, -4.35f, 8.6f), V(1.3f, -5.3f, 7.2f)),
                ("12_signal_hiding_locker", V(.3f, -4.35f, 7.35f), V(1.55f, -4.95f, 9.3f)),
                ("13_arrival_canopy", V(31.7f, 1.9f, 3.25f), V(35, 2.5f, 7)),
                ("14_canopy_underside", V(35, 1.8f, 5.6f), V(35, 3.1f, 8.5f)),
                ("15_photo_backdrop_and_press_line", V(25, 1.65f, 10.1f), V(28, 1.5f, 12.45f)),
                ("16_rooftop_searchlight", V(25.6f, 11.3f, 16.8f), V(23.7f, 10.45f, 14.35f)),
                ("17_court_burn_barrel", V(-42.7f, 1.6f, 62.2f), V(-44, .8f, 64)),
                ("18_east_police_line", V(67.7f, 2, 1.4f), V(74.2f, 1, 0)),
                ("19_west_barricade_detail", V(-75, 1.8f, -3.5f), V(-74.2f, 1, -1.4f)),
                ("20_arrival_information_board", V(29.1f, -3.25f, -4.8f), V(31, -1.9f, -5.1f)),
                ("21_rail_profile_inspection", V(48.3f, -6.45f, -3.9f), V(49.2f, -6.94f, -3.32f)),
                ("22_gate_lantern_detail", V(34.1f, 2.15f, 8.1f), V(33.2f, 2.05f, 9.65f)),
            };
            try
            {
                foreach (var shot in shots)
                {
                    cam.transform.position = shot.p; cam.transform.LookAt(shot.look);
                    // A temporary worklight makes the normally shadowed running gear inspectable in shot 21.
                    GameObject worklight = null;
                    if (shot.name.StartsWith("21_", StringComparison.Ordinal))
                    {
                        worklight = new GameObject("Temporary rail inspection light"); var lamp = worklight.AddComponent<Light>();
                        lamp.type = LightType.Point; lamp.intensity = 1.2f; lamp.range = 4; worklight.transform.position = V(49, -5.8f, -3.7f);
                    }
                    var hdr = new RenderTexture(1600, 900, 24, RenderTextureFormat.DefaultHDR);
                    var ldr = RenderTexture.GetTemporary(1600, 900, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                    var previous = RenderTexture.active; cam.targetTexture = hdr; var picture = new Texture2D(1600, 900, TextureFormat.RGB24, false);
                    try
                    {
                        for (int i = 0; i < 3; i++) RenderPipeline.SubmitRenderRequest(cam, new RenderPipeline.StandardRequest { destination = hdr });
                        Graphics.Blit(hdr, ldr); RenderTexture.active = ldr; picture.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); picture.Apply();
                        File.WriteAllBytes(dir + "/" + shot.name + ".png", picture.EncodeToPNG());
                    }
                    finally { RenderTexture.active = previous; cam.targetTexture = null; RenderTexture.ReleaseTemporary(ldr); hdr.Release(); Object.DestroyImmediate(hdr); Object.DestroyImmediate(picture); if (worklight) Object.DestroyImmediate(worklight); }
                }
            }
            finally { RenderSettings.ambientIntensity = ambient; Object.DestroyImmediate(go); }
            Debug.Log("[WhitePartyCivic] Captured " + label);
        }
    }
}
#endif
