#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor
{
    public static partial class DetroitMansionRefinement
    {
        public const string ScenePath = "Assets/_Project/Scenes/DetroitNeighborhood.unity";
        public const string MansionRootName = "10 Original mansion — recovered architecture and interior";
        public const string AuditDir = "Recordings/DetroitMansionAudit_2026-11-12";

        public static void AuditAndCaptureBefore()
        {
            Directory.CreateDirectory(AuditDir + "/before");
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            Physics.SyncTransforms();

            var sb = new StringBuilder();
            sb.AppendLine($"=== DetroitNeighborhood Scene Survey ({DateTime.Now:yyyy-MM-dd HH:mm:ss}) ===");
            sb.AppendLine("\n-- ROOT GAMEOBJECTS --");
            foreach (var go in scene.GetRootGameObjects())
            {
                var rs = go.GetComponentsInChildren<Renderer>(true);
                var b = rs.Length > 0 ? rs[0].bounds : new Bounds(go.transform.position, Vector3.zero);
                foreach (var r in rs) if (r.enabled) b.Encapsulate(r.bounds);
                sb.AppendLine($"  [{(go.activeSelf ? "ON " : "OFF")}] {go.name} | children={go.transform.childCount} | renderers={rs.Length} | bounds=({b.min:F1} .. {b.max:F1})");
            }

            var mansion = GameObject.Find(MansionRootName);
            if (!mansion) throw new InvalidOperationException("Mansion root not found");

            var mBounds = new Bounds(mansion.transform.position, Vector3.zero);
            foreach (var r in mansion.GetComponentsInChildren<MeshRenderer>(true))
                if (r.enabled && r.gameObject.activeInHierarchy) mBounds.Encapsulate(r.bounds);
            sb.AppendLine($"\n-- MANSION ROOT --");
            sb.AppendLine($"  pos={mansion.transform.position:F3}, rot={mansion.transform.eulerAngles:F2}, bounds={mBounds.min:F2} .. {mBounds.max:F2} (size {mBounds.size:F2})");
            foreach (Transform ch in mansion.transform)
                sb.AppendLine($"  child: {ch.name} (subchildren={ch.childCount})");

            // Check any other roots whose renderers overlap mansion bounds
            var expanded = mBounds; expanded.Expand(2f);
            sb.AppendLine("\n-- OVERLAPPING / MANSION-RELATED ROOTS & CHILDREN --");
            foreach (var root in scene.GetRootGameObjects())
            {
                if (root == mansion) continue;
                var hits = root.GetComponentsInChildren<Renderer>(true).Where(r => r.enabled && r.gameObject.activeInHierarchy && expanded.Intersects(r.bounds)).ToList();
                var lights = root.GetComponentsInChildren<Light>(true).Where(l => expanded.Contains(l.transform.position)).ToList();
                if (hits.Count > 0 || lights.Count > 0 || root.name.ToLowerInvariant().Contains("mansion"))
                {
                    sb.AppendLine($"  Root '{root.name}': {hits.Count} overlapping renderers, {lights.Count} lights");
                    foreach (Transform ch in root.transform)
                    {
                        var chR = ch.GetComponentsInChildren<Renderer>(true).Count(r => r.enabled && expanded.Intersects(r.bounds));
                        var chL = ch.GetComponentsInChildren<Light>(true).Count(l => expanded.Contains(l.transform.position));
                        if (chR > 0 || chL > 0)
                            sb.AppendLine($"     - {ch.name}: renderers={chR}, lights={chL}, pos={ch.position:F2}");
                    }
                }
            }

            // Gameplay elements inside mansion
            sb.AppendLine("\n-- GAMEPLAY ELEMENTS IN/NEAR MANSION --");
            var doors = Object.FindObjectsByType<DoorInteractable>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(d => expanded.Contains(d.transform.position)).OrderBy(d => d.transform.position.y).ThenBy(d => d.name).ToList();
            sb.AppendLine($"  Doors ({doors.Count}):");
            foreach (var d in doors)
            {
                var bc = d.blockingCollider ? d.blockingCollider.bounds : new Bounds(d.transform.position, Vector3.one * .5f);
                sb.AppendLine($"     {d.name} | pos={d.transform.position:F2} | bounds={bc.center:F2} size={bc.size:F2} | yaw={d.openAngleYaw:F0} | active={d.gameObject.activeInHierarchy} | net={(d.GetComponent<NetworkObject>() != null)}");
            }

            var hides = Object.FindObjectsByType<HidingSpotInteractable>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(h => expanded.Contains(h.transform.position)).OrderBy(h => h.transform.position.y).ThenBy(h => h.name).ToList();
            sb.AppendLine($"  HidingSpots ({hides.Count}):");
            foreach (var h in hides)
                sb.AppendLine($"     {h.name} | pos={h.transform.position:F2} | fwd={h.transform.forward:F2} | active={h.gameObject.activeInHierarchy}");

            var checkpoints = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(t => (t.name.StartsWith("Interior_") || t.name.StartsWith("Yard_") || t.name.Contains("Spawn") || t.name.Contains("Checkpoint")) && expanded.Contains(t.position))
                .OrderBy(t => t.name).ToList();
            sb.AppendLine($"  Markers/Spawns ({checkpoints.Count}):");
            foreach (var c in checkpoints)
                sb.AppendLine($"     {c.name} (parent={c.parent?.name}) | pos={c.position:F2}");

            var match = Object.FindFirstObjectByType<MatchStateNetwork>();
            if (match)
            {
                foreach (var t in match.hunterSpawnPoints.Concat(match.survivorSpawnPoints))
                    if (expanded.Contains(t.position))
                        sb.AppendLine($"     MatchSpawn: {t.name} | pos={t.position:F2}");
            }

            // Lights in/near mansion
            var allLights = Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(l => expanded.Contains(l.transform.position) && l.type != LightType.Directional)
                .OrderBy(l => l.transform.position.y).ThenBy(l => l.transform.position.x).ToList();
            sb.AppendLine($"\n-- LIGHTS IN MANSION ({allLights.Count}) --");
            foreach (var l in allLights)
                sb.AppendLine($"  {l.name} (parent={l.transform.parent?.name}) | {l.type} | pos={l.transform.position:F2} | col=({l.color.r:F2},{l.color.g:F2},{l.color.b:F2}) | int={l.intensity:F2} | rng={l.range:F1} | shd={l.shadows}");

            // Reflection probes
            var probes = Object.FindObjectsByType<ReflectionProbe>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(p => expanded.Contains(p.transform.position)).ToList();
            sb.AppendLine($"\n-- REFLECTION PROBES ({probes.Count}) --");
            foreach (var p in probes)
                sb.AppendLine($"  {p.name} | pos={p.transform.position:F2} | size={p.size:F1} | int={p.intensity:F2}");

            // Survey walls & wall-ceiling slits & materials across mansion
            float[] floors = { -4.75f, 0.25f, 5.5f };
            var walls = LayoutFixSurvey.MansionWalls(mansion.transform, floors);
            sb.AppendLine($"\n-- MANSION WALLS ({walls.Count}) --");
            foreach (var w in walls.OrderBy(w => w.floor).ThenBy(w => w.alongX ? w.b.center.z : w.b.center.x))
            {
                string mats = string.Join("+", w.r.sharedMaterials.Where(m => m).Select(m => m.name).Distinct());
                sb.AppendLine($"  fl={w.floor,5:F2} {(w.alongX ? "X" : "Z")} ({w.b.min.x:F2},{w.b.min.y:F2},{w.b.min.z:F2})..({w.b.max.x:F2},{w.b.max.y:F2},{w.b.max.z:F2}) | {w.r.name} | [{mats}]");
            }

            // Survey materials used inside mansion
            var matCounts = new Dictionary<string, int>();
            foreach (var r in mansion.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                foreach (var m in r.sharedMaterials)
                {
                    string mn = m ? $"{m.name} ({AssetDatabase.GetAssetPath(m)})" : "NULL";
                    matCounts[mn] = matCounts.TryGetValue(mn, out int c) ? c + 1 : 1;
                }
            }
            sb.AppendLine($"\n-- MANSION MATERIALS ({matCounts.Count}) --");
            foreach (var kv in matCounts.OrderByDescending(k => k.Value))
                sb.AppendLine($"  {kv.Value,4}x  {kv.Key}");

            // Survey suspicious floating or oddly tall/small objects & plants & curtains
            sb.AppendLine("\n-- MANSION PLANTS / ART / CLOSETS / STAIRS --");
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude)
                .Where(r => expanded.Contains(r.bounds.center)))
            {
                string n = r.name.ToLowerInvariant();
                if (n.Contains("plant") || n.Contains("fern") || n.Contains("palm") || n.Contains("hedge") || n.Contains("shrub") || n.Contains("ivy") || n.Contains("bush") || n.Contains("stair") || n.Contains("closet") || n.Contains("wardrobe") || n.Contains("cabinet") || n.Contains("chandeliers") || n.Contains("chandelier") || n.Contains("bath") || n.Contains("kitchen") || n.Contains("sofa") || n.Contains("bed") || n.Contains("table"))
                {
                    sb.AppendLine($"  {r.name} (root={r.transform.root.name}) | minY={r.bounds.min.y:F2} maxY={r.bounds.max.y:F2} | center={r.bounds.center:F2} | size={r.bounds.size:F2}");
                }
            }

            File.WriteAllText(AuditDir + "/scene_survey.txt", sb.ToString());

            // Capture BEFORE screenshots (both real scene lighting & flat plan cutaways)
            CaptureShots("before", mBounds);
            Debug.Log("[DetroitMansionRefinement] Audit & BEFORE captures written to " + AuditDir);
        }

        public static void CaptureShots(string phase, Bounds mBounds)
        {
            string dir = AuditDir + "/" + phase;
            Directory.CreateDirectory(dir);

            var views = new (string id, Vector3 pos, Vector3 look, float fov)[]
            {
                // Ground floor key views
                ("01_foyer_south_entry",    new Vector3(11.0f, 1.85f, 89.5f),   new Vector3(1.5f, 1.75f, 108.0f),  65f),
                ("02_south_central_hall",   new Vector3(14.5f, 1.85f, 94.5f),   new Vector3(-12.0f, 1.70f, 100.0f), 68f),
                ("03_sw_lounge_expanse",    new Vector3(-8.0f, 1.85f, 98.0f),   new Vector3(-24.0f, 1.70f, 96.0f),  68f),
                ("04_stair_hall_center",    new Vector3(12.0f, 1.85f, 113.0f),  new Vector3(-2.0f, 1.90f, 108.0f),  66f),
                ("05_great_room_living",    new Vector3(2.0f, 1.85f, 116.5f),   new Vector3(2.0f, 1.40f, 128.0f),   65f),
                ("06_north_corridor_east",  new Vector3(22.0f, 1.85f, 138.0f),  new Vector3(-15.0f, 1.85f, 138.0f), 66f),
                ("07_kitchen_and_dining",   new Vector3(28.2f, 1.85f, 106.5f),  new Vector3(28.5f, 1.35f, 116.0f),  64f),
                ("08_dining_room",          new Vector3(13.5f, 1.85f, 121.0f),  new Vector3(13.0f, 1.25f, 130.5f),  62f),
                ("09_arcade_room",          new Vector3(-19.5f, 1.85f, 117.5f), new Vector3(-26.5f, 1.40f, 111.0f), 65f),
                ("10_nw_bedroom_suite",     new Vector3(-15.0f, 1.85f, 139.5f), new Vector3(-24.5f, 1.40f, 138.5f), 65f),
                ("11_east_bedroom",         new Vector3(26.5f, 1.85f, 131.0f),  new Vector3(34.5f, 1.25f, 130.8f),  64f),
                ("12_north_lounge",         new Vector3(-2.5f, 1.85f, 146.5f),  new Vector3(-2.5f, 1.65f, 156.5f),  68f),
                // Upper floor views
                ("13_upper_landing_hall",   new Vector3(7.5f, 7.15f, 115.0f),   new Vector3(-4.0f, 6.95f, 115.0f),  66f),
                ("14_upper_master_suite",   new Vector3(1.0f, 7.15f, 110.0f),   new Vector3(-4.0f, 6.85f, 102.0f),  65f),
                ("15_upper_spa_bath",       new Vector3(12.2f, 7.15f, 120.5f),  new Vector3(15.8f, 6.15f, 123.5f),  62f),
                ("16_upper_library_study",  new Vector3(2.5f, 7.15f, 122.0f),   new Vector3(-4.5f, 6.85f, 125.0f),  65f),
                // Exterior facade
                ("17_exterior_forecourt",   new Vector3(6.0f, 3.20f, 64.0f),    new Vector3(6.0f, 3.20f, 92.0f),    60f),
            };

            var camGo = new GameObject("TempMansionReviewCam");
            var cam = camGo.AddComponent<Camera>();
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 200f;
            cam.allowHDR = true;
            cam.useOcclusionCulling = false;
            cam.clearFlags = CameraClearFlags.Skybox;
            var camData = camGo.AddComponent<UniversalAdditionalCameraData>();
            camData.renderPostProcessing = true;
            camData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;

            try
            {
                foreach (var v in views)
                {
                    cam.fieldOfView = v.fov;
                    cam.transform.position = v.pos;
                    cam.transform.LookAt(v.look);
                    RenderPerspective(cam, Path.Combine(dir, v.id + ".png"), 1280, 720);
                }

                // Also render lit cutaway floor plans (restoring render settings after)
                RenderPlans(dir, mBounds);
            }
            finally
            {
                Object.DestroyImmediate(camGo);
            }
        }

        static void RenderPlans(string dir, Bounds mBounds)
        {
            var prevMode = RenderSettings.ambientMode;
            var prevAmbient = RenderSettings.ambientLight;
            var prevFog = RenderSettings.fog;

            var camGo = new GameObject("TempMansionPlanCam");
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = Mathf.Max(mBounds.extents.x, mBounds.extents.z) + 1.5f;
            cam.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.12f, 0.13f, 0.15f);
            cam.useOcclusionCulling = false;

            try
            {
                RenderSettings.ambientMode = AmbientMode.Flat;
                RenderSettings.ambientLight = new Color(0.9f, 0.9f, 0.9f);
                RenderSettings.fog = false;

                // Ground floor cutaway (ceiling is ~4.5, ground floor is ~0.25)
                cam.transform.position = new Vector3(mBounds.center.x, 3.3f, mBounds.center.z);
                cam.nearClipPlane = 0.1f;
                cam.farClipPlane = 4.0f;
                RenderPerspective(cam, Path.Combine(dir, "plan_ground_floor.png"), 1600, 1600);

                // Upper floor cutaway (upper floor is ~5.5, ceiling ~9.0)
                cam.transform.position = new Vector3(mBounds.center.x, 8.3f, mBounds.center.z);
                cam.nearClipPlane = 0.1f;
                cam.farClipPlane = 3.5f;
                RenderPerspective(cam, Path.Combine(dir, "plan_upper_floor.png"), 1600, 1600);
            }
            finally
            {
                RenderSettings.ambientMode = prevMode;
                RenderSettings.ambientLight = prevAmbient;
                RenderSettings.fog = prevFog;
                Object.DestroyImmediate(camGo);
            }
        }

        static void RenderPerspective(Camera cam, string path, int w, int h)
        {
            var hdr = new RenderTexture(w, h, 24, RenderTextureFormat.DefaultHDR);
            var ldr = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var prev = RenderTexture.active;
            cam.targetTexture = hdr;
            var pic = new Texture2D(w, h, TextureFormat.RGB24, false);
            try
            {
                for (int i = 0; i < 2; i++)
                    RenderPipeline.SubmitRenderRequest(cam, new RenderPipeline.StandardRequest { destination = hdr });
                Graphics.Blit(hdr, ldr);
                RenderTexture.active = ldr;
                pic.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                pic.Apply();
                File.WriteAllBytes(path, pic.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = prev;
                cam.targetTexture = null;
                RenderTexture.ReleaseTemporary(ldr);
                hdr.Release();
                Object.DestroyImmediate(hdr);
                Object.DestroyImmediate(pic);
            }
        }
    }
}
#endif
