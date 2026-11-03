#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using ProjectHollywood.Gameplay;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor
{
    /// <summary>
    /// Builds the hangout car: a small networked prefab (Resources/Hangout/HangoutVehicle: the physics, seats and sound) and,
    /// beside it, one prefab per drivable model (Resources/Hangout/Models/*), each of the imported traffic-car GLBs fitted to a
    /// real-world length, standing on the ground and facing +z. The models are separate so they load only when a car of that
    /// model exists. Re-runnable. Also renders review pictures of each model with an arrow for its front.
    ///   Unity -batchmode -executeMethod ProjectHollywood.Editor.HangoutVehicleBuilder.BuildAndReview -quit
    /// </summary>
    public static class HangoutVehicleBuilder
    {
        public const string PrefabPath = "Assets/Resources/Hangout/HangoutVehicle.prefab";
        private const string ModelPrefabFolder = "Assets/Resources/Hangout/Models/";
        private const string ModelResourceFolder = "Hangout/Models/";
        private const string ModelFolder = "Assets/_Project/Art/Vehicles/TrafficCars/";
        public const string Output = "Recordings/HangoutVehicles_2026-11-02";

        // name, drive-able length in metres, extra yaw (0 or 180) so the model's front points along +z.
        private static readonly (string file, string display, float length, float yaw)[] Models =
        {
            ("benz", "Benz", 4.9f, 0f),
            ("vette", "Vette", 4.5f, 0f),
            ("orangemusclecar", "Muscle car", 4.8f, 0f),
            ("greensuv", "SUV", 4.8f, 0f),
            ("jeep", "Jeep", 4.3f, 0f),
            ("truck", "Pickup", 5.3f, 0f),
        };

        [MenuItem("ProjectHollywood/Hangout/Build car prefab and review shots")]
        public static void BuildAndReview()
        {
            Build();
            Review();
        }

        [MenuItem("ProjectHollywood/Hangout/Build car prefab")]
        public static void Build()
        {
            foreach (var m in Models) AssetDatabase.ImportAsset(ModelFolder + m.file + ".glb", ImportAssetOptions.ForceUpdate);
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var root = new GameObject("HangoutVehicle");
            root.AddComponent<NetworkObject>();
            var transform = root.AddComponent<NetworkTransform>();
            transform.SyncScaleX = transform.SyncScaleY = transform.SyncScaleZ = false;
            transform.SyncRotAngleX = transform.SyncRotAngleZ = false;
            transform.Interpolate = true;
            root.AddComponent<Rigidbody>();
            var vehicle = root.AddComponent<HangoutVehicle>();

            var infos = new List<VehicleModelInfo>();
            Directory.CreateDirectory(ModelPrefabFolder);
            foreach (var m in Models)
            {
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>(ModelFolder + m.file + ".glb");
                if (asset == null) { Debug.LogError("[HangoutVehicleBuilder] Model did not import: " + m.file); continue; }
                // Each model is its own prefab: an empty root with the fitted model under it.
                var wrapper = new GameObject("Hangout car — " + m.display);
                var holder = new GameObject("Fitted model");
                holder.transform.SetParent(wrapper.transform, false);
                var visual = ((GameObject)PrefabUtility.InstantiatePrefab(asset, holder.transform)).transform;
                foreach (var c in visual.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
                Fit(wrapper.transform, holder.transform, m.length, m.yaw);
                foreach (var r in holder.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                var size = LocalBounds(wrapper.transform, holder.transform).size;
                PrefabUtility.SaveAsPrefabAsset(wrapper, ModelPrefabFolder + m.file + ".prefab");
                Object.DestroyImmediate(wrapper);
                infos.Add(new VehicleModelInfo { name = m.display, size = size, resource = ModelResourceFolder + m.file });
            }
            vehicle.models = infos.ToArray();

            Directory.CreateDirectory(Path.GetDirectoryName(PrefabPath));
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            AssetDatabase.SaveAssets();
            EnsureNetworkHash(prefab);
            Debug.Log($"[HangoutVehicleBuilder] Built {PrefabPath} with {infos.Count} models.");
        }

        // The prefab's identity for Netcode is generated when the asset is validated; make sure it is there and saved.
        private static void EnsureNetworkHash(GameObject prefab)
        {
            var network = prefab.GetComponent<NetworkObject>();
            uint Hash() => new SerializedObject(network).FindProperty("GlobalObjectIdHash") is SerializedProperty p ? p.uintValue : 0u;
            if (Hash() == 0u)
            {
                network.GetType().GetMethod("OnValidate", BindingFlags.NonPublic | BindingFlags.Instance)?.Invoke(network, null);
                EditorUtility.SetDirty(prefab);
                AssetDatabase.SaveAssets();
                AssetDatabase.ImportAsset(PrefabPath, ImportAssetOptions.ForceUpdate);
            }
            Debug.Log("[HangoutVehicleBuilder] NetworkObject hash " + Hash());
        }

        // Long axis along z, the requested length, centred on x and z with the wheels on y = 0.
        private static void Fit(Transform frame, Transform holder, float length, float extraYaw)
        {
            holder.localPosition = Vector3.zero; holder.localRotation = Quaternion.identity; holder.localScale = Vector3.one;
            var b = LocalBounds(frame, holder);
            float yaw = (b.size.x > b.size.z ? 90f : 0f) + extraYaw;
            holder.localRotation = Quaternion.Euler(0f, yaw, 0f);
            b = LocalBounds(frame, holder);
            holder.localScale = Vector3.one * (length / Mathf.Max(.001f, b.size.z));
            b = LocalBounds(frame, holder);
            holder.localPosition = new Vector3(-b.center.x, -b.min.y, -b.center.z);
        }

        private static Bounds LocalBounds(Transform frame, Transform root)
        {
            bool any = false; var bounds = new Bounds();
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                Bounds local;
                if (r is MeshRenderer && r.GetComponent<MeshFilter>()?.sharedMesh is Mesh mesh) local = mesh.bounds;
                else if (r is SkinnedMeshRenderer skinned && skinned.sharedMesh != null) local = skinned.sharedMesh.bounds;
                else continue;
                for (int i = 0; i < 8; i++)
                {
                    var corner = local.center + Vector3.Scale(local.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var p = frame.InverseTransformPoint(r.transform.TransformPoint(corner));
                    if (!any) { bounds = new Bounds(p, Vector3.zero); any = true; } else bounds.Encapsulate(p);
                }
            }
            return bounds;
        }

        // ---------------------------------------------------------------- review pictures
        [MenuItem("ProjectHollywood/Hangout/Review car models")]
        public static void Review()
        {
            Directory.CreateDirectory(Output);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab == null) { Debug.LogError("[HangoutVehicleBuilder] Build the prefab first."); return; }
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var oldAmbient = RenderSettings.ambientMode; var oldColour = RenderSettings.ambientLight;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat; RenderSettings.ambientLight = new Color(.62f, .62f, .62f);
            var sun = new GameObject("Sun").AddComponent<Light>(); sun.type = LightType.Directional; sun.intensity = 1.2f; sun.transform.rotation = Quaternion.Euler(48, 35, 0);
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane); ground.transform.localScale = Vector3.one * 3f;
            Object.DestroyImmediate(ground.GetComponent<Collider>());
            var cam = new GameObject("Review camera").AddComponent<Camera>(); cam.fieldOfView = 35; cam.backgroundColor = new Color(.45f, .5f, .55f); cam.clearFlags = CameraClearFlags.SolidColor;
            try
            {
                var template = prefab.GetComponent<HangoutVehicle>();
                for (int i = 0; i < template.models.Length; i++)
                {
                    var model = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/" + template.models[i].resource + ".prefab");
                    if (model == null) { Debug.LogError("[HangoutVehicleBuilder] Missing model prefab " + template.models[i].resource); continue; }
                    var car = (GameObject)PrefabUtility.InstantiatePrefab(model);
                    var v = template;
                    var size = v.models[i].size;
                    // A tall arrow standing at the nose and a short one at the tail: the front is the long one.
                    Marker(car.transform, new Vector3(0, size.y + .35f, size.z * .5f), new Vector3(.18f, .7f, .18f), Color.red);
                    Marker(car.transform, new Vector3(0, size.y + .25f, -size.z * .5f), new Vector3(.18f, .25f, .18f), Color.blue);
                    Vector3 focus = car.transform.position + Vector3.up * size.y * .5f;
                    Shot(cam, $"{i}_{v.models[i].name}_front34", focus, focus + new Vector3(5.2f, 2.2f, 7f));
                    Shot(cam, $"{i}_{v.models[i].name}_side", focus, focus + new Vector3(8.5f, 1.2f, 0f));
                    Object.DestroyImmediate(car);
                }
            }
            finally
            {
                RenderSettings.ambientMode = oldAmbient; RenderSettings.ambientLight = oldColour;
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            }
        }

        private static void Marker(Transform parent, Vector3 at, Vector3 scale, Color colour)
        {
            var m = GameObject.CreatePrimitive(PrimitiveType.Cube); Object.DestroyImmediate(m.GetComponent<Collider>());
            m.transform.SetParent(parent, false); m.transform.localPosition = at; m.transform.localScale = scale;
            m.GetComponent<Renderer>().sharedMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color")) { color = colour };
        }

        private static void Shot(Camera cam, string name, Vector3 focus, Vector3 from)
        {
            cam.transform.position = from; cam.transform.LookAt(focus);
            var rt = new RenderTexture(960, 540, 24);
            var old = RenderTexture.active;
            try
            {
                cam.targetTexture = rt; cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(960, 540, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, 960, 540), 0, 0); tex.Apply();
                File.WriteAllBytes(Path.Combine(Output, name + ".png"), tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
            }
            finally { cam.targetTexture = null; RenderTexture.active = old; Object.DestroyImmediate(rt); }
        }
    }
}
#endif
