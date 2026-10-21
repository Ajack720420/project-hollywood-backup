#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.Expansion
{
    // Two fixes on DetroitNeighborhood, without touching collision or navigation:
    //  - the 13 parked street cars (DHB_Car_Sedan / DHB_Car_SUV) are drawn with the imported traffic-car models
    //    (Art/Vehicles/TrafficCars/*.glb, glTFast). Each old car keeps its collider and mesh filter (so collision and the
    //    baked bot navigation are unchanged); its renderer is switched off and the new model, fitted to the same
    //    footprint (long axis, length, centre, ground), is drawn instead.
    //  - the Hunter spawn points move from the open street into the mansion (main hall and foyer).
    // Re-runnable: earlier fitted models are replaced. Saves only if collision and network identities are unchanged and
    // nobody saved the scene on disk meanwhile.
    //   Unity -batchmode -executeMethod ProjectHollywood.Editor.Expansion.VehicleAndSpawnPass.ApplyAndVerify -quit
    public static class VehicleAndSpawnPass
    {
        public const string Output = "Recordings/VehiclesAndSpawn_2026-10-20";
        const string ModelFolder = "Assets/_Project/Art/Vehicles/TrafficCars/";
        const string ModelPrefix = "Traffic car model — ";
        static readonly string[] SedanModels = { "benz", "vette", "orangemusclecar" };
        static readonly string[] SuvModels = { "greensuv", "jeep", "truck" };
        static readonly List<string> Log = new List<string>();
        static readonly List<string> Failures = new List<string>();

        [MenuItem("ProjectHollywood/Detroit expansion/Traffic car models and mansion hunter spawn")]
        public static void ApplyAndVerify()
        {
            Log.Clear(); Failures.Clear(); Directory.CreateDirectory(Output);
            string path = ExpansionBuilder.ScenePath;
            var diskTime = File.GetLastWriteTimeUtc(path); string diskHash = FileHash(path);
            string backup = Output + "/DetroitNeighborhood.before-vehicles.unity";
            if (!File.Exists(backup)) File.Copy(path, backup);
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            Physics.SyncTransforms();
            string collisionBefore = CollisionSignature(scene);
            int networks = All(scene).Sum(t => t.GetComponents<NetworkObject>().Length);

            // The models are Draco-compressed: re-import them so files first seen before glTFast/Draco loaded decode now.
            foreach (var n in SedanModels.Concat(SuvModels)) AssetDatabase.ImportAsset(ModelFolder + n + ".glb", ImportAssetOptions.ForceUpdate);
            var models = SedanModels.Concat(SuvModels).ToDictionary(n => n, n => AssetDatabase.LoadAssetAtPath<GameObject>(ModelFolder + n + ".glb"));
            foreach (var missing in models.Where(m => m.Value == null)) Failures.Add("Model did not import: " + ModelFolder + missing.Key + ".glb");
            if (Failures.Count == 0) RestyleCars(scene, models);
            MoveHunterSpawns(scene);
            Physics.SyncTransforms();

            if (CollisionSignature(scene) != collisionBefore) Failures.Add("Existing collision changed");
            if (All(scene).Sum(t => t.GetComponents<NetworkObject>().Length) != networks) Failures.Add("Network identities changed");
            File.WriteAllLines(Output + "/verification.txt", Log.Concat(Failures.Select(f => "FAIL: " + f)));
            if (Failures.Count > 0) throw new InvalidOperationException("Vehicle/spawn pass failed; scene not saved:\n" + string.Join("\n", Failures));
            if (File.GetLastWriteTimeUtc(path) != diskTime || FileHash(path) != diskHash)
                throw new InvalidOperationException("DetroitNeighborhood.unity changed on disk during this pass (another session saved it); nothing was saved. Re-run against the latest scene.");
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Log.Add($"PASS: saved. Existing collision SHA256 {collisionBefore} unchanged; network objects {networks} unchanged.");
            File.WriteAllLines(Output + "/verification.txt", Log);
            Capture(scene);
        }

        // ---------------------------------------------------------------- cars
        static void RestyleCars(UnityEngine.SceneManagement.Scene scene, Dictionary<string, GameObject> models)
        {
            var cars = All(scene).Where(t => t.name == "DHB_Car_Sedan" || t.name == "DHB_Car_SUV")
                .OrderBy(t => t.name).ThenBy(t => t.position.x).ThenBy(t => t.position.z).ToList();
            int sedans = 0, suvs = 0;
            foreach (var car in cars)
            {
                var filter = car.GetComponent<MeshFilter>(); var renderer = car.GetComponent<MeshRenderer>();
                if (filter == null || filter.sharedMesh == null || renderer == null) { Failures.Add($"{car.name} at {car.position} has no mesh to fit to"); continue; }
                foreach (var old in car.Cast<Transform>().Where(c => c.name.StartsWith(ModelPrefix)).ToArray()) Object.DestroyImmediate(old.gameObject);
                string key = car.name == "DHB_Car_Sedan" ? SedanModels[sedans++ % SedanModels.Length] : SuvModels[suvs++ % SuvModels.Length];
                var visual = Fit(car, filter.sharedMesh.bounds, models[key]);
                renderer.enabled = false;   // the old body stays as collision/navigation source only
                Log.Add($"  {car.name} at {car.position:F1} -> {key}; scale {visual.localScale.x:F3}");
            }
            Log.Add($"Street cars restyled: {cars.Count} ({sedans} sedans, {suvs} SUVs/trucks)");
            if (cars.Count == 0) Failures.Add("No street cars found");
        }

        // Places the model in the car's local space over the old body's footprint: same long axis, same length, centred,
        // standing on the old body's lowest point. Colliders on the model are removed (the old body's collider stays).
        static Transform Fit(Transform car, Bounds old, GameObject model)
        {
            var visual = ((GameObject)PrefabUtility.InstantiatePrefab(model, car)).transform;
            visual.name = ModelPrefix + model.name;
            visual.localPosition = Vector3.zero; visual.localRotation = Quaternion.identity; visual.localScale = Vector3.one;
            var b = LocalBounds(car, visual);
            if ((old.size.x >= old.size.z) != (b.size.x >= b.size.z)) { visual.localRotation = Quaternion.Euler(0, 90, 0); b = LocalBounds(car, visual); }
            float scale = Mathf.Max(old.size.x, old.size.z) / Mathf.Max(.001f, Mathf.Max(b.size.x, b.size.z));
            visual.localScale = Vector3.one * scale; b = LocalBounds(car, visual);
            visual.localPosition += new Vector3(old.center.x - b.center.x, old.min.y - b.min.y, old.center.z - b.center.z);
            foreach (var c in visual.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
            foreach (var t in visual.GetComponentsInChildren<Transform>(true))
            {
                t.gameObject.layer = car.gameObject.layer;
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
            }
            foreach (var r in visual.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            var fitted = LocalBounds(car, visual);
            if (fitted.size.y > old.size.y * 2.2f || fitted.size.y < old.size.y * .4f)
                Log.Add($"    note: {model.name} height {fitted.size.y:F2} vs old body {old.size.y:F2}");
            return visual;
        }

        static Bounds LocalBounds(Transform frame, Transform root)
        {
            bool any = false; var bounds = new Bounds();
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                Bounds local; Transform owner = r.transform;
                if (r is MeshRenderer && r.GetComponent<MeshFilter>()?.sharedMesh is Mesh mesh) local = mesh.bounds;
                else if (r is SkinnedMeshRenderer skinned && skinned.sharedMesh != null) local = skinned.sharedMesh.bounds;
                else continue;
                for (int i = 0; i < 8; i++)
                {
                    var corner = local.center + Vector3.Scale(local.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var p = frame.InverseTransformPoint(owner.TransformPoint(corner));
                    if (!any) { bounds = new Bounds(p, Vector3.zero); any = true; } else bounds.Encapsulate(p);
                }
            }
            return bounds;
        }

        // ---------------------------------------------------------------- hunter spawn
        // Main hall and foyer, from the mansion's local frame (the same points the expansion route tests walk).
        static void MoveHunterSpawns(UnityEngine.SceneManagement.Scene scene)
        {
            var match = Object.FindObjectsByType<MatchStateNetwork>(FindObjectsInactive.Include).FirstOrDefault(m => m.gameObject.scene == scene);
            var mansion = scene.GetRootGameObjects().FirstOrDefault(g => g.name == ExpansionMansion.RootName)?.transform;
            if (match == null || mansion == null) { Failures.Add("MatchStateNetwork or the mansion root is missing"); return; }
            if (match.hunterSpawnPoints == null || match.hunterSpawnPoints.Length == 0) { Failures.Add("No hunter spawn points"); return; }
            var hall = mansion.TransformPoint(new Vector3(-20, -3.6f, 12)); var foyer = mansion.TransformPoint(new Vector3(-17, -3.6f, 28));
            var spots = new[] { (name: "mansion main hall", at: hall, look: foyer), (name: "mansion foyer", at: foyer, look: foyer + (foyer - hall)) };
            for (int i = 0; i < match.hunterSpawnPoints.Length; i++)
            {
                var spawn = match.hunterSpawnPoints[i]; var spot = spots[i % spots.Length];
                if (!Physics.Raycast(spot.at + Vector3.up * 1.2f, Vector3.down, out var hit, 4f, ~0, QueryTriggerInteraction.Ignore))
                { Failures.Add($"No floor under the {spot.name}"); continue; }
                Vector3 feet = hit.point + Vector3.up * .15f;
                if (!GameplayPhysics.CanOccupy(feet, 1.8f, .38f, null)) { Failures.Add($"The {spot.name} spawn at {feet:F2} is not clear for a standing character"); continue; }
                // Face the most open direction with room behind for the third-person camera (not into a wall).
                float best = -1, bestYaw = 0;
                for (int a = 0; a < 360; a += 15)
                {
                    var dir = Quaternion.Euler(0, a, 0) * Vector3.forward; var chest = feet + Vector3.up * 1.4f;
                    float ahead = Physics.SphereCast(chest, .3f, dir, out var h1, 10f, ~0, QueryTriggerInteraction.Ignore) ? h1.distance : 10f;
                    float behind = Physics.SphereCast(chest, .3f, -dir, out var h2, 4f, ~0, QueryTriggerInteraction.Ignore) ? h2.distance : 4f;
                    float score = Mathf.Min(ahead, behind * 2.5f) + ahead * .1f;
                    if (score > best) { best = score; bestYaw = a; }
                }
                Vector3 before = spawn.position;
                spawn.SetPositionAndRotation(feet, Quaternion.Euler(0, bestYaw, 0));
                Log.Add($"{spawn.name}: {before:F2} -> {spot.name} {feet:F2}, yaw {spawn.eulerAngles.y:F0}");
            }
        }

        // ---------------------------------------------------------------- review shots (after saving; lighting is temporary)
        static void Capture(UnityEngine.SceneManagement.Scene scene)
        {
            var oldMode = RenderSettings.ambientMode; var oldLight = RenderSettings.ambientLight; bool oldFog = RenderSettings.fog;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat; RenderSettings.ambientLight = new Color(.7f, .7f, .7f); RenderSettings.fog = false;
            var key = new GameObject("Review key").AddComponent<Light>(); key.type = LightType.Directional; key.intensity = 1.1f; key.transform.rotation = Quaternion.Euler(50, 30, 0);
            try
            {
                var cars = All(scene).Where(t => t.name == "DHB_Car_Sedan" || t.name == "DHB_Car_SUV").OrderBy(t => t.position.x).ToList();
                for (int i = 0; i < cars.Count; i += 3)
                {
                    var car = cars[i]; var visual = car.Cast<Transform>().FirstOrDefault(c => c.name.StartsWith(ModelPrefix));
                    var focus = car.position + Vector3.up * .8f;
                    Shot($"car_{i:D2}_{(visual ? visual.name.Substring(ModelPrefix.Length) : "none")}", focus, focus + car.right * 4.5f + car.forward * 3.5f + Vector3.up * 1.8f);
                }
                var street = cars.Count > 4 ? cars[cars.Count / 2] : null;
                if (street) Shot("street_row", street.position + Vector3.up, street.position + Vector3.up * 6 + street.forward * -14 + street.right * 6, 55);
                var match = Object.FindObjectsByType<MatchStateNetwork>(FindObjectsInactive.Include).First(m => m.gameObject.scene == scene);
                for (int i = 0; i < match.hunterSpawnPoints.Length; i++)
                {
                    var s = match.hunterSpawnPoints[i];
                    Shot($"hunter_spawn_{i + 1}", s.position + Vector3.up * 1.2f, s.position + Vector3.up * 2.2f - s.forward * 4f, 60);
                }
            }
            finally
            {
                Object.DestroyImmediate(key.gameObject);
                RenderSettings.ambientMode = oldMode; RenderSettings.ambientLight = oldLight; RenderSettings.fog = oldFog;
            }
        }

        static void Shot(string name, Vector3 focus, Vector3 from, float fov = 45)
        {
            var go = new GameObject("Review camera"); var cam = go.AddComponent<Camera>();
            cam.fieldOfView = fov; cam.nearClipPlane = .05f; cam.farClipPlane = 200; go.transform.position = from; go.transform.LookAt(focus);
            var rt = new RenderTexture(1280, 720, 24) { antiAliasing = 4 }; cam.targetTexture = rt; cam.Render();
            var prev = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply();
            RenderTexture.active = prev; cam.targetTexture = null;
            File.WriteAllBytes(Path.Combine(Output, name + ".png"), tex.EncodeToPNG());
            Object.DestroyImmediate(tex); rt.Release(); Object.DestroyImmediate(rt); Object.DestroyImmediate(go);
        }

        static IEnumerable<Transform> All(UnityEngine.SceneManagement.Scene scene) => scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true));

        static string CollisionSignature(UnityEngine.SceneManagement.Scene scene)
        {
            string V(Vector3 v) => $"{v.x:F5},{v.y:F5},{v.z:F5}";
            string PathOf(Transform t) { string p = t.name; while (t.parent) { t = t.parent; p = t.name + "/" + p; } return p; }
            var lines = All(scene).SelectMany(t => t.GetComponents<Collider>())
                .Select(c => PathOf(c.transform) + "|" + c.GetType().Name + "|" + c.enabled + "|" + c.isTrigger + "|" + V(c.transform.position) + "|" + V(c.transform.eulerAngles) + "|" + V(c.bounds.center) + "|" + V(c.bounds.size))
                .OrderBy(s => s, StringComparer.Ordinal);
            using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(string.Join("\n", lines)))).Replace("-", "");
        }

        static string FileHash(string path) { using (var sha = SHA256.Create()) using (var f = File.OpenRead(path)) return BitConverter.ToString(sha.ComputeHash(f)).Replace("-", ""); }
    }
}
#endif
