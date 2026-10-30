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
        public const string FinishOutput = "Recordings/WhiteParty_FinishPass_2026-10-29";

        [MenuItem("ProjectHollywood/White Party/Improve interiors and trains and verify")]
        public static void ApplyFinishAndVerify()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Directory.CreateDirectory(FinishOutput);
            var scene = EditorSceneManager.OpenScene(WhitePartyBuilder.ScenePath, OpenSceneMode.Single);
            if (!File.Exists(FinishOutput + "/WhiteParty.before.unity")) File.Copy(WhitePartyBuilder.ScenePath, FinishOutput + "/WhiteParty.before.unity");
            if (!Directory.Exists(FinishOutput + "/before")) CaptureFinish("before");
            string originalSignature = WhitePartyBuildingPolish.GameplaySignature();
            FinishStudioSeating();
            string signature = WhitePartyBuildingPolish.GameplaySignature(); long before = VisibleTriangles();
            int lights = Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Length;
            ApplyToOpenScene(); long first = VisibleTriangles(); int moving = MovingRendererCount();
            ApplyToOpenScene();
            if (first != VisibleTriangles() || moving != MovingRendererCount()) throw new InvalidOperationException("Finish pass geometry accumulates on reapplication.");
            WhitePartyBuilder.RebuildSnowCapsForOpenScene();
            if (lights != Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Length) throw new InvalidOperationException("Finish pass added lights.");
            if (signature != WhitePartyBuildingPolish.GameplaySignature()) throw new InvalidOperationException("Finish pass changed gameplay/collision or train identity.");
            report.Add($"PASS stable repeat application, including {moving} moving train renderers. Scene triangles {VisibleTriangles():N0}, change {VisibleTriangles() - before:+#,0;-#,0;0}.");
            report.Add("PASS collision/gameplay/checkpoint/network identity preserved after the sole intended layout correction (the studio sofa and its collision move clear of the console): " + signature);
            report.Add("Input gameplay signature: " + originalSignature + $"; light count remains {lights}.");
            AssetDatabase.SaveAssets(); EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
            int failures = WhitePartyValidation.Run();
            File.Copy(WhitePartyBuilder.Output + "/validation.txt", FinishOutput + "/validation.txt", true);
            if (failures > 0) throw new InvalidOperationException("Saved finish-pass validation failures: " + failures);
            // This pass deliberately relocates one sofa/collider; the saved player navmesh must follow it.
            WhitePartyValidation.BakeNavigation();
            OcclusionCullingBake.BakeWhiteParty();
            EditorSceneManager.OpenScene(WhitePartyBuilder.ScenePath, OpenSceneMode.Single);
            if (signature != WhitePartyBuildingPolish.GameplaySignature()) throw new InvalidOperationException("Saved finish pass changed gameplay identity.");
            VerifyFinishRenderers();
            CaptureFinish("after");
            if (signature != WhitePartyBuildingPolish.GameplaySignature()) throw new InvalidOperationException("Review moved train gameplay transforms permanently.");
            report.Add("PASS saved-scene traversal/assets, occlusion and restored review transforms.");
            File.WriteAllLines(FinishOutput + "/report.txt", report);
            Debug.Log("[WhitePartyFinish] Complete. " + string.Join(" | ", report));
        }

        static int MovingRendererCount() => Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None).Count(r => r.name.StartsWith("FP_Train", StringComparison.Ordinal));
        static void VerifyFinishRenderers()
        {
            var presenter = Object.FindFirstObjectByType<SubwayTrainPresenter>();
            var renderers = Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var r in renderers.Where(r => r.name.StartsWith("FP_Train", StringComparison.Ordinal)))
            {
                if (!presenter.cars.Any(car => r.transform.IsChildOf(car))) throw new InvalidOperationException("Detached moving train detail: " + r.name);
                if (GameObjectUtility.GetStaticEditorFlags(r.gameObject) != 0) throw new InvalidOperationException("Static train detail: " + r.name);
                if (r.sharedMaterials.Any(m => !m)) throw new InvalidOperationException("Missing train material: " + r.name);
                if (!r.GetComponent<TextMesh>() && (!r.GetComponent<MeshFilter>() || !r.GetComponent<MeshFilter>().sharedMesh))
                    throw new InvalidOperationException("Missing train mesh: " + r.name);
            }
            foreach (string name in new[] { "Pool table", "Mixing desk", "Faders", "Vocal booth", "Platinum plaques", "Dining table", "Tiered cake", "Kitchen counter", "NDA desk", "Stacks of NDAs", "Safe", "Portrait", "Wardrobe of white suits", "Coat check closet", "Banquettes", "Rope stanchions", "Site trailer", "Plans table" })
            {
                var replaced = renderers.Where(r => r.name == name).ToArray();
                if (replaced.Length == 0 || replaced.Any(r => r.enabled)) throw new InvalidOperationException("Unreplaced finish-pass placeholder: " + name);
            }
            File.WriteAllLines(FinishOutput + "/scene-audit.txt", new[] {
                "Visible mesh triangles: " + VisibleTriangles(),
                "Lights: " + Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Length,
                "Moving train renderers: " + MovingRendererCount(),
                "Car / original door counts: " + presenter.cars.Length + " / " + presenter.doorLeaves.Length,
                "PASS all moving details parented to original car/door transforms with zero static flags, valid meshes and materials.",
                "PASS targeted original placeholder renderers disabled.",
                "Gameplay identity after the documented studio-sofa relocation: " + WhitePartyBuildingPolish.GameplaySignature()
            });
            report.Add("PASS train attachment/static-flag/material/mesh audit and disabled-placeholder audit.");
        }
        static void FinishRemoveMovingVisuals()
        {
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (r && (r.name.StartsWith("FP_Train", StringComparison.Ordinal) || r.name.StartsWith("CV_Moving", StringComparison.Ordinal))) Object.DestroyImmediate(r.gameObject);
        }

        [MenuItem("ProjectHollywood/White Party/Capture interiors and train views")]
        public static void CaptureSavedFinish()
        { EditorSceneManager.OpenScene(WhitePartyBuilder.ScenePath, OpenSceneMode.Single); CaptureFinish("after"); }

        static void CaptureFinish(string label)
        {
            string dir = FinishOutput + "/" + label; Directory.CreateDirectory(dir);
            var presenter = Object.FindFirstObjectByType<SubwayTrainPresenter>();
            var cars = presenter.cars.Select(t => (t, p: t.position, q: t.rotation)).ToArray();
            var doors = presenter.doorLeaves.Select(t => (t, p: t.localPosition)).ToArray();
            var go = new GameObject("Temporary finish-pass camera"); var cam = go.AddComponent<Camera>();
            cam.fieldOfView = 59; cam.nearClipPlane = .06f; cam.farClipPlane = 220; cam.allowHDR = true; cam.useOcclusionCulling = false;
            cam.clearFlags = CameraClearFlags.Skybox;
            var data = go.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>(); data.renderPostProcessing = true;
            data.antialiasing = UnityEngine.Rendering.Universal.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            float ambient = RenderSettings.ambientIntensity; RenderSettings.ambientIntensity = ambient * 2.5f;
            var shots = new (string name, Vector3 p, Vector3 look)[]
            {
                ("01_vip_pool_table", V(30.2f, 6.95f, 20.4f), V(33, 6.2f, 18.2f)),
                ("02_studio_console", V(40.1f, 7, 18.3f), V(42.5f, 6.3f, 14.8f)),
                ("03_vocal_booth_and_records", V(42.2f, 7, 21.2f), V(45.4f, 6.6f, 23.4f)),
                ("04_dining", V(40.1f, 2.55f, 20.85f), V(44.5f, 1.8f, 22.5f)),
                ("05_catering_kitchen", V(44.4f, 2.5f, 27.7f), V(42.1f, 1.7f, 25.2f)),
                ("06_arrival_console", V(33.4f, 2.3f, 17.8f), V(31.8f, 1.7f, 15.5f)),
                ("07_salon_bar", V(27.2f, 2.6f, 18.3f), V(22.9f, 2, 16.3f)),
                ("08_study_safe", V(42.8f, 2.25f, 18.3f), V(39.8f, 1.7f, 19.6f)),
                ("09_suite_wardrobe", V(26, 6.9f, 25), V(23.1f, 6.5f, 25.4f)),
                ("10_champagne_banquette", V(35.2f, 7, 25.6f), V(39.2f, 6.1f, 30)),
                ("11_gallery_art_and_panels", V(34.3f, 2.6f, 18), V(38.3f, 3.5f, 21.1f)),
                ("12_site_office", V(-26.8f, 1.9f, -56.9f), V(-29.5f, 2, -61.5f)),
                ("13_site_office_interior", V(-25, 1.9f, -59.7f), V(-28, 1.2f, -61.2f)),
                ("14_train_cab", V(65, -4.15f, -5.8f), V(64, -4.6f, -2.6f)),
                ("15_train_platform_doors", V(54, -4.2f, -5.7f), V(50.7f, -4.7f, -3.9f)),
                ("16_train_interior", V(50, -4.35f, -2.6f), V(41, -4.4f, -2.6f)),
                ("17_leading_cab_detail", V(69.9f, -4.35f, -3.5f), V(66.8f, -4.65f, -2.6f)),
                ("18_site_office_wide", V(-25, 2.25f, -53.4f), V(-26.6f, 1.7f, -58.8f)),
                ("19_safe_dial_and_hinges", V(39.1f, 2.3f, 17.5f), V(39.8f, 1.7f, 19.6f)),
                ("20_stair_gallery_canvas", V(36.2f, 5.9f, 23.4f), V(38.75f, 4.5f, 21.2f)),
                ("21_closed_train_doors", V(55, -4.35f, -6.2f), V(55.4f, -4.9f, -4.05f)),
                ("22_train_bogie_inspection", V(53, -6.65f, -4.03f), V(55, -6.67f, -3.4f)),
            };
            try
            {
                for (int i = 0; i < cars.Length; i++)
                {
                    int side = i < 3 ? 1 : -1, car = i % 3;
                    cars[i].t.SetPositionAndRotation(V(side * (59.8f - car * 14.8f), L.TrackY, -side * L.TrackZ), Quaternion.Euler(0, side > 0 ? 90 : 270, 0));
                }
                for (int i = 0; i < doors.Length; i++) doors[i].t.localPosition = presenter.doorRest[i] + presenter.doorSlides[i] * .95f;
                foreach (var shot in shots)
                {
                    if (shot.name.StartsWith("21_", StringComparison.Ordinal))
                        for (int i = 0; i < doors.Length; i++) doors[i].t.localPosition = presenter.doorRest[i];
                    cam.transform.position = shot.p; cam.transform.LookAt(shot.look);
                    // The undercarriage is normally in deep shadow. This inspection light exists only for shot 22.
                    GameObject worklight = null;
                    if (shot.name.StartsWith("22_", StringComparison.Ordinal))
                    {
                        worklight = new GameObject("Temporary bogie inspection light"); var light = worklight.AddComponent<Light>();
                        worklight.transform.position = shot.p + V(0, .1f, .1f); light.type = LightType.Point; light.intensity = 1; light.range = 5;
                    }
                    var hdr = new RenderTexture(1600, 900, 24, RenderTextureFormat.DefaultHDR);
                    var ldr = RenderTexture.GetTemporary(1600, 900, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                    var previous = RenderTexture.active; cam.targetTexture = hdr; var picture = new Texture2D(1600, 900, TextureFormat.RGB24, false);
                    try
                    {
                        for (int i = 0; i < 3; i++) RenderPipeline.SubmitRenderRequest(cam, new RenderPipeline.StandardRequest { destination = hdr });
                        Graphics.Blit(hdr, ldr); RenderTexture.active = ldr;
                        picture.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); picture.Apply(); File.WriteAllBytes(dir + "/" + shot.name + ".png", picture.EncodeToPNG());
                    }
                    finally { RenderTexture.active = previous; cam.targetTexture = null; RenderTexture.ReleaseTemporary(ldr); hdr.Release(); Object.DestroyImmediate(hdr); Object.DestroyImmediate(picture); if (worklight) Object.DestroyImmediate(worklight); }
                }
            }
            finally
            {
                foreach (var c in cars) c.t.SetPositionAndRotation(c.p, c.q);
                foreach (var d in doors) d.t.localPosition = d.p;
                RenderSettings.ambientIntensity = ambient; Object.DestroyImmediate(go);
            }
            Debug.Log("[WhitePartyFinish] Captured " + label);
        }
    }
}
#endif
