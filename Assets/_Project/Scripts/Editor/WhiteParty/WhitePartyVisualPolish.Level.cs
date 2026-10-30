#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.WhiteParty
{
    public static partial class WhitePartyVisualPolish
    {
        public const string LevelOutput = "Recordings/WhiteParty_LevelPolish_2026-10-28";

        [MenuItem("ProjectHollywood/White Party/Improve whole level and verify")]
        public static void ApplyWholeLevelAndVerify()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Directory.CreateDirectory(LevelOutput);
            var scene = EditorSceneManager.OpenScene(WhitePartyBuilder.ScenePath, OpenSceneMode.Single);
            if (!File.Exists(LevelOutput + "/WhiteParty.before.unity")) File.Copy(WhitePartyBuilder.ScenePath, LevelOutput + "/WhiteParty.before.unity");
            if (!Directory.Exists(LevelOutput + "/before")) CaptureLevel("before");
            bool studioSeatingMoved = FinishStudioSeating();
            string signature = WhitePartyBuildingPolish.GameplaySignature();
            long before = VisibleTriangles();
            ApplyToOpenScene();
            long first = VisibleTriangles(); int firstCount = root.GetComponentsInChildren<MeshRenderer>().Length;
            ApplyToOpenScene();
            if (signature != WhitePartyBuildingPolish.GameplaySignature()) throw new InvalidOperationException("Level polish changed gameplay, collision or checkpoints.");
            if (first != VisibleTriangles() || firstCount != root.GetComponentsInChildren<MeshRenderer>().Length)
                throw new InvalidOperationException("Whole-level polish did not reproduce identical mesh counts.");
            WhitePartyBuilder.RebuildSnowCapsForOpenScene();
            first = VisibleTriangles();
            WhitePartyBuilder.RebuildSnowCapsForOpenScene();
            if (first != VisibleTriangles()) throw new InvalidOperationException("Snow-cap refresh is not repeatable.");
            report.Add($"PASS repeated application: {firstCount} total prop batches, {first:N0} visible scene triangles ({first - before:+#,0;-#,0;0} this pass).");
            report.Add("PASS unchanged collision, serialized gameplay, checkpoints and network identity: " + signature);
            AssetDatabase.SaveAssets(); EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
            int failures = WhitePartyValidation.Run();
            File.Copy(WhitePartyBuilder.Output + "/validation.txt", LevelOutput + "/validation.txt", true);
            if (failures > 0) throw new InvalidOperationException("Whole-level validation failures: " + failures);
            if (studioSeatingMoved) WhitePartyValidation.BakeNavigation();
            OcclusionCullingBake.BakeWhiteParty();
            EditorSceneManager.OpenScene(WhitePartyBuilder.ScenePath, OpenSceneMode.Single);
            if (signature != WhitePartyBuildingPolish.GameplaySignature()) throw new InvalidOperationException("Saved gameplay signature changed.");
            report.Add("PASS saved-scene navigation, doors, assets and occlusion bake; signature survives reopening.");
            CaptureLevel("after");
            File.WriteAllLines(LevelOutput + "/report.txt", report);
            Debug.Log("[WhitePartyLevel] Complete. " + string.Join(" | ", report));
        }

        [MenuItem("ProjectHollywood/White Party/Capture whole-level views")]
        public static void CaptureWholeLevel()
        {
            EditorSceneManager.OpenScene(WhitePartyBuilder.ScenePath, OpenSceneMode.Single); CaptureLevel("after");
        }

        static void CaptureLevel(string label)
        {
            string dir = LevelOutput + "/" + label; Directory.CreateDirectory(dir);
            var go = new GameObject("Temporary whole-level review camera"); var cam = go.AddComponent<Camera>();
            cam.fieldOfView = 58; cam.nearClipPlane = .07f; cam.farClipPlane = 280;
            cam.clearFlags = CameraClearFlags.Skybox; cam.allowHDR = true; cam.useOcclusionCulling = false;
            var data = go.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            data.renderPostProcessing = true; data.antialiasing = UnityEngine.Rendering.Universal.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            float ambient = RenderSettings.ambientIntensity; RenderSettings.ambientIntensity = ambient * 2.5f;
            var shots = new (string name, Vector3 position, Vector3 look)[]
            {
                ("01_park_and_rink", V(23, 2.2f, -24), V(43, 1.4f, -37)),
                ("02_rink_boards_and_ice", V(31.2f, 1.8f, -38.5f), V(48, .8f, -42)),
                ("03_skate_rental", V(49.5f, 1.8f, -32.7f), V(54.4f, 1.5f, -38.3f)),
                ("04_rental_interior", V(53, 1.7f, -38.5f), V(56.6f, 1.4f, -39.7f)),
                ("05_playground", V(51, 2, -29.8f), V(61, 1.4f, -24)),
                ("06_monument", V(15.5f, 1.9f, -21.5f), V(19, 2.4f, -16.5f)),
                ("07_construction", V(-33, 2.2f, -49), V(-48, 4, -61)),
                ("08_construction_hoarding", V(-19, 1.8f, -43.8f), V(-34, 1.7f, -47)),
                ("09_platform", V(-27.2f, -4.3f, 6.2f), V(-50, -3.5f, 6.6f)),
                ("10_token_booth", V(-23.7f, -4.45f, 5.3f), V(-26.4f, -4.5f, 7.7f)),
                ("11_garden_sheds", V(-35, 1.9f, 38.7f), V(-41, 1.6f, 34)),
                ("12_snowbanks_and_refuse", V(-36.5f, 1.4f, 3.8f), V(-37.5f, .7f, 6.1f)),
                ("13_gallery_chandeliers", V(33.2f, 2.5f, 14.8f), V(35, 4.1f, 23)),
                ("14_pool_house", V(31.1f, 1.8f, 44.2f), V(26.5f, 1.6f, 49.8f)),
                ("15_garden_bar", V(43, 1.9f, 42.2f), V(50.2f, 1.3f, 45.5f)),
                ("16_overview", V(-60, 55, -73), V(0, 0, 2)),
                ("17_street", V(-58, 1.8f, -2.5f), V(-10, 5, 3)),
                ("18_court", V(-35, 1.9f, 49.3f), V(-36, 1.3f, 61)),
                ("19_garden_shed_detail", V(-38.5f, 1.7f, 35.5f), V(-34, 1.3f, 35.4f)),
                ("20_pool_pavilion_front", V(23.6f, 1.8f, 43.7f), V(26.5f, 1.6f, 49)),
            };
            try
            {
                foreach (var shot in shots)
                {
                    cam.transform.position = shot.position; cam.transform.LookAt(shot.look);
                    var hdr = new RenderTexture(1600, 900, 24, RenderTextureFormat.DefaultHDR);
                    var ldr = RenderTexture.GetTemporary(1600, 900, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                    var previous = RenderTexture.active; cam.targetTexture = hdr;
                    var picture = new Texture2D(1600, 900, TextureFormat.RGB24, false);
                    try
                    {
                        for (int i = 0; i < 3; i++) RenderPipeline.SubmitRenderRequest(cam, new RenderPipeline.StandardRequest { destination = hdr });
                        Graphics.Blit(hdr, ldr); RenderTexture.active = ldr;
                        picture.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); picture.Apply();
                        File.WriteAllBytes(dir + "/" + shot.name + ".png", picture.EncodeToPNG());
                    }
                    finally
                    {
                        RenderTexture.active = previous; cam.targetTexture = null; RenderTexture.ReleaseTemporary(ldr); hdr.Release();
                        Object.DestroyImmediate(hdr); Object.DestroyImmediate(picture);
                    }
                }
            }
            finally { RenderSettings.ambientIntensity = ambient; Object.DestroyImmediate(go); }
            Debug.Log("[WhitePartyLevel] Captured " + dir);
        }

        // The original sphere-based props share ring vertices. Find their connected pieces to retain the authored
        // placement and dimensions, including when many separate props were baked into one source renderer.
        static List<Bounds> LevelPieces(MeshRenderer renderer)
        {
            var mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
            var verts = mesh.vertices; var indices = mesh.triangles; var parent = Enumerable.Range(0, verts.Length).ToArray();
            int Find(int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
            for (int i = 0; i < indices.Length; i += 3)
            { int p = Find(indices[i]); parent[Find(indices[i + 1])] = p; parent[Find(indices[i + 2])] = p; }
            var bounds = new Dictionary<int, Bounds>();
            for (int i = 0; i < verts.Length; i++)
            {
                int k = Find(i); Vector3 p = renderer.transform.TransformPoint(verts[i]);
                if (bounds.TryGetValue(k, out var b)) { b.Encapsulate(p); bounds[k] = b; } else bounds[k] = new Bounds(p, Vector3.zero);
            }
            return bounds.Values.Where(b => b.size.x > .005f && b.size.y > .005f && b.size.z > .005f).ToList();
        }

        static Vector3 LevelAt(Transform t, float x, float y, float z) => t.TransformPoint(V(x, y, z));
        static void LevelBox(PropMesh mesh, Transform t, Vector3 centre, Vector3 size, float bevel = .015f)
            => mesh.SoftBox(t.TransformPoint(centre), size, bevel, t.rotation);
    }
}
#endif
