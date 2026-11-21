#if UNITY_EDITOR
using System.IO;
using ProjectHollywood.Gameplay;
using UnityEditor;
using UnityEngine;

namespace ProjectHollywood.Editor
{
    /// <summary>
    /// Builds the runtime visual prefab for the Blender-authored Rental Electric Scooter
    /// (Assets/Resources/Vehicles/RentalElectricScooter.prefab) from the imported GLB,
    /// verified at real-world scale (~1.18 m long), grounded at y = 0, facing +Z forward.
    ///   Unity -batchmode -executeMethod ProjectHollywood.Editor.ElectricScooterAssetBuilder.Build -quit
    /// </summary>
    public static class ElectricScooterAssetBuilder
    {
        public const string GlbPath = "Assets/_Project/Art/Vehicles/ElectricScooter/RentalElectricScooter.glb";
        public const string PrefabPath = "Assets/Resources/" + ElectricScooterRules.VisualResourcePath + ".prefab";
        private const float ExpectedLengthMetres = 1.18f;

        [MenuItem("ProjectHollywood/Vehicles/Build Electric Scooter Prefab")]
        public static void Build()
        {
            AssetDatabase.ImportAsset(GlbPath, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ImportRecursive);
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(GlbPath);
            if (asset == null)
            {
                Debug.LogError($"[ElectricScooterAssetBuilder] Failed to load GLB at {GlbPath}");
                return;
            }

            var root = new GameObject("RentalElectricScooter");
            var holder = new GameObject("FittedVisual");
            holder.transform.SetParent(root.transform, false);

            var instance = (GameObject)PrefabUtility.InstantiatePrefab(asset, holder.transform);
            instance.name = "Model";
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.identity;
            instance.transform.localScale = Vector3.one;

            // Never leave solid colliders on the visual model — physics/doors use the rider's CharacterController
            // and the presenter's lightweight trigger collider.
            foreach (var col in instance.GetComponentsInChildren<Collider>(true))
            {
                Object.DestroyImmediate(col);
            }

            foreach (var renderer in instance.GetComponentsInChildren<Renderer>(true))
            {
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                renderer.receiveShadows = true;
            }

            // Verify orientation, scale and ground contact cleanly from local mesh bounds.
            var bounds = ComputeLocalBounds(root.transform, holder.transform);
            // If length is along X instead of Z, rotate 90 degrees so length runs along +Z.
            if (bounds.size.x > bounds.size.z * 1.15f)
            {
                holder.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
                bounds = ComputeLocalBounds(root.transform, holder.transform);
            }

            // Ensure real-world ~1.18 m length if an importer changed unit scale.
            float length = Mathf.Max(0.01f, bounds.size.z);
            if (length < 0.8f || length > 1.7f)
            {
                float scale = ExpectedLengthMetres / length;
                holder.transform.localScale = Vector3.one * scale;
                bounds = ComputeLocalBounds(root.transform, holder.transform);
            }

            // Check that the front (tall stem/handlebar end) is toward +Z.
            // Measure upper half (y > 0.75m) center Z vs overall center Z; handlebars sit near front (+Z).
            float upperZ = ComputeUpperMeanZ(root.transform, holder.transform, bounds.min.y + bounds.size.y * 0.70f);
            if (upperZ < bounds.center.z - 0.02f)
            {
                holder.transform.localRotation *= Quaternion.Euler(0f, 180f, 0f);
                bounds = ComputeLocalBounds(root.transform, holder.transform);
            }

            // Ground cleanly on y = 0 and center laterally (x = 0, z = 0).
            holder.transform.localPosition -= new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            bounds = ComputeLocalBounds(root.transform, holder.transform);

            Directory.CreateDirectory(Path.GetDirectoryName(PrefabPath));
            var saved = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log($"[ElectricScooterAssetBuilder] Built {PrefabPath} | size=({bounds.size.x:F2}, {bounds.size.y:F2}, {bounds.size.z:F2}) minY={bounds.min.y:F3} saved={saved != null}");
        }

        public static void BuildAndDump()
        {
            Build();
            DumpRiderRig();
        }

        public static void DumpRiderRig()
        {
            UnityEditor.SceneManagement.EditorSceneManager.NewScene(
                UnityEditor.SceneManagement.NewSceneSetup.EmptyScene,
                UnityEditor.SceneManagement.NewSceneMode.Single);
            var survPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Characters/CC4/CC4SurvivorVisual.prefab");
            if (survPrefab == null) { Debug.LogError("[RiderDiag] Missing CC4SurvivorVisual.prefab"); return; }

            var rider = Object.Instantiate(survPrefab, Vector3.zero, Quaternion.identity);
            var looks = rider.GetComponent<ProjectHollywood.Player.SurvivorLooks>();
            if (looks != null) looks.Apply(0, force: true);
            string packName = looks != null ? looks.PackName : "Survivor";
            var pack = ProjectHollywood.Motion.MotionPack.Load(packName);
            var binding = pack != null ? ProjectHollywood.Motion.MotionRigBinding.Bind(rider, pack) : null;
            var idleClip = pack != null ? pack.Get("idle") : null;
            if (binding != null && idleClip != null)
            {
                var pose = new Quaternion[pack.bones.Length];
                pack.Sample(idleClip, 0f, pose, out var pelvisPos);
                binding.Apply(pose, pelvisPos, 1f);
            }

            float minMeshY = float.MaxValue;
            foreach (var smr in rider.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!smr.gameObject.activeInHierarchy) continue;
                var m = new Mesh();
                smr.BakeMesh(m);
                foreach (var v in m.vertices)
                {
                    float wy = smr.transform.TransformPoint(v).y;
                    if (wy < minMeshY) minMeshY = wy;
                }
                Object.DestroyImmediate(m);
            }
            Debug.Log($"[RiderDiag] Baked idle mesh minY={minMeshY:F4}");

            string[] keys =
            {
                "pelvis", "spine_01", "spine_02", "spine_03", "neck_01", "head",
                "thigh_l", "calf_l", "foot_l", "ball_l",
                "thigh_r", "calf_r", "foot_r", "ball_r",
                "upperarm_l", "lowerarm_l", "hand_l", "grip_l",
                "thumb_01_l", "thumb_02_l", "thumb_03_l",
                "index_01_l", "index_02_l", "index_03_l",
                "middle_01_l", "middle_02_l", "middle_03_l",
                "ring_01_l", "pinky_01_l",
                "upperarm_r", "lowerarm_r", "hand_r", "grip_r",
                "thumb_01_r", "thumb_02_r", "thumb_03_r",
                "index_01_r", "index_02_r", "index_03_r",
                "middle_01_r", "middle_02_r", "middle_03_r",
                "ring_01_r", "pinky_01_r"
            };
            var map = new System.Collections.Generic.Dictionary<string, Transform>();
            foreach (var t in rider.GetComponentsInChildren<Transform>(true))
            {
                if (!t.gameObject.activeInHierarchy) continue;
                string k = t.name.ToLowerInvariant();
                if (!map.ContainsKey(k)) map[k] = t;
            }
            foreach (var k in keys)
            {
                if (!map.TryGetValue(k, out var t)) continue;
                Debug.Log($"[RiderDiag] {k,-12} pos={t.position:F4} localPos={t.localPosition:F4} right={t.right:F2} up={t.up:F2} fwd={t.forward:F2}");
            }
            foreach (var s in new[] { "l", "r" })
            {
                if (map.TryGetValue("hand_" + s, out var h) && map.TryGetValue("grip_" + s, out var g))
                {
                    string Rel(string n) => map.TryGetValue(n, out var b) ? g.InverseTransformPoint(b.position).ToString("F4") : "missing";
                    Debug.Log($"[RiderDiag] grip_{s} space: hand={g.InverseTransformPoint(h.position):F4} idx1={Rel("index_01_" + s)} mid1={Rel("middle_01_" + s)} mid2={Rel("middle_02_" + s)} mid3={Rel("middle_03_" + s)} pnk1={Rel("pinky_01_" + s)} thm1={Rel("thumb_01_" + s)} thm2={Rel("thumb_02_" + s)} thm3={Rel("thumb_03_" + s)}");
                }
            }
        }

        /// <summary>
        /// Inspects exact GLB-imported local axes & bounds of all scooter rig nodes and renders live URP
        /// verification screenshots of the scooter both parked and with a real SurvivorVisual riding it.
        /// </summary>
        [MenuItem("ProjectHollywood/Vehicles/Inspect & Capture Scooter Review")]
        public static void InspectAndCapture()
        {
            var prefab = Resources.Load<GameObject>(ElectricScooterRules.VisualResourcePath);
            if (prefab == null) { Debug.LogError("[ScooterInspect] Prefab missing."); return; }

            var scene = UnityEditor.SceneManagement.EditorSceneManager.NewScene(
                UnityEditor.SceneManagement.NewSceneSetup.EmptyScene,
                UnityEditor.SceneManagement.NewSceneMode.Single);

            var scooter = Object.Instantiate(prefab, Vector3.zero, Quaternion.identity);
            scooter.name = "ScooterInspect";

            string[] watch =
            {
                "FittedVisual", "Model", "RentalElectricScooter",
                "Steering_Assembly", "Wheel_Front", "Wheel_Rear", "Kickstand_Assembly",
                "Cockpit_Grip_Left", "Cockpit_Grip_Right", "Chassis_DeckGripMat",
                "Cockpit_OLED_Display", "Cockpit_HeadlightLED", "Rear_Taillight_LED"
            };
            foreach (var t in scooter.GetComponentsInChildren<Transform>(true))
            {
                if (System.Array.IndexOf(watch, t.name) < 0) continue;
                var r = t.GetComponent<Renderer>();
                string bStr = r != null ? $" boundsCenter={r.bounds.center:F3} boundsSize={r.bounds.size:F3}" : "";
                Debug.Log($"[ScooterRig] {t.name}: worldPos={t.position:F3} localRot={t.localRotation.eulerAngles:F1} " +
                          $"right={t.right:F2} up={t.up:F2} fwd={t.forward:F2}{bStr}");
            }

            // Capture real URP screenshots (parked + rider pose check) if graphics are available.
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                string outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "Porting", "ElectricScooter", "UnityCaptures"));
                Directory.CreateDirectory(outDir);

                // Studio lighting & floor
                var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
                floor.transform.position = Vector3.zero;
                floor.transform.localScale = Vector3.one * 3f;
                var urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                if (urpLit != null)
                {
                    var fm = new Material(urpLit);
                    fm.SetColor("_BaseColor", new Color(0.22f, 0.24f, 0.27f));
                    floor.GetComponent<Renderer>().sharedMaterial = fm;
                }

                var sun = new GameObject("KeyLight").AddComponent<Light>();
                sun.type = LightType.Directional;
                sun.intensity = 2.2f;
                sun.transform.rotation = Quaternion.Euler(42f, -35f, 0f);
                var fill = new GameObject("FillLight").AddComponent<Light>();
                fill.type = LightType.Directional;
                fill.intensity = 0.85f;
                fill.color = new Color(0.85f, 0.92f, 1f);
                fill.transform.rotation = Quaternion.Euler(25f, 145f, 0f);

                var camGo = new GameObject("ReviewCam");
                var cam = camGo.AddComponent<Camera>();
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.14f, 0.16f, 0.20f, 1f);
                cam.fieldOfView = 36f;

                void Shot(string file, Vector3 pos, Vector3 look)
                {
                    cam.transform.position = pos;
                    cam.transform.LookAt(look);
                    var rt = new RenderTexture(1024, 768, 24, RenderTextureFormat.ARGB32);
                    cam.targetTexture = rt;
                    // Warm render pass so URP/glTFast material textures settle cleanly on frame 1.
                    cam.Render();
                    cam.Render();
                    RenderTexture.active = rt;
                    var tex = new Texture2D(1024, 768, TextureFormat.RGB24, false);
                    tex.ReadPixels(new Rect(0, 0, 1024, 768), 0, 0);
                    tex.Apply();
                    File.WriteAllBytes(Path.Combine(outDir, file), tex.EncodeToPNG());
                    cam.targetTexture = null;
                    RenderTexture.active = null;
                    Object.DestroyImmediate(rt);
                    Object.DestroyImmediate(tex);
                    Debug.Log($"[ScooterInspect] Captured {file}");
                }

                // 1. Parked scooter in URP
                Shot("01_unity_urp_parked_front34.png", new Vector3(1.55f, 1.05f, 1.55f), new Vector3(0f, 0.58f, 0f));
                Shot("02_unity_urp_parked_side.png", new Vector3(2.25f, 0.68f, 0.0f), new Vector3(0f, 0.58f, 0f));

                // 2. Spawn actual playable CC4 SurvivorVisual prefab standing on scooter deck with full physical riding pose!
                var survPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Characters/CC4/CC4SurvivorVisual.prefab")
                    ?? AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/SurvivorVisual.prefab");
                if (survPrefab != null)
                {
                    scooter.transform.position = new Vector3(0f, 0f, ElectricScooterRules.RiderForwardOffset);
                    // Match live runtime identically: rider root at ground y = 0, pelvis lifted by DeckTopHeight.
                    var rider = Object.Instantiate(survPrefab, Vector3.zero, Quaternion.identity);
                    rider.name = "RiderPreview";
                    var looks = rider.GetComponent<ProjectHollywood.Player.SurvivorLooks>();
                    if (looks != null) looks.Apply(0, force: true);
                    foreach (var smr in rider.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    {
                        smr.updateWhenOffscreen = true;
                        if (smr.gameObject.activeInHierarchy) smr.enabled = true;
                    }
                    // Pose the survivor in their actual baked idle animation + runtime deck lift!
                    string packName = looks != null ? looks.PackName : "Survivor";
                    var pack = ProjectHollywood.Motion.MotionPack.Load(packName);
                    var binding = pack != null ? ProjectHollywood.Motion.MotionRigBinding.Bind(rider, pack) : null;
                    var idleClip = pack != null ? pack.Get("idle") : null;
                    if (binding != null && idleClip != null)
                    {
                        var pose = new Quaternion[pack.bones.Length];
                        pack.Sample(idleClip, 0f, pose, out var pelvisPos);
                        binding.Apply(pose, pelvisPos, 1f);
                        if (binding.pelvis != null)
                            binding.pelvis.position += Vector3.up * ElectricScooterRules.DeckTopHeight;
                    }

                    // Bind grip targets BEFORE steering turn (identical to ElectricScooterPresenter.BindRigNodes!)
                    Transform steer = null, fw = null, rw = null, ks = null;
                    Vector3 gA = Vector3.zero, gB = Vector3.zero;
                    bool hasGA = false, hasGB = false;
                    foreach (var t in scooter.GetComponentsInChildren<Transform>(true))
                    {
                        if (t.name == "Steering_Assembly") steer = t;
                        else if (t.name == "Wheel_Front") fw = t;
                        else if (t.name == "Wheel_Rear") rw = t;
                        else if (t.name == "Kickstand_Assembly") ks = t;
                        else if (t.name == "Cockpit_Grip_Left") { var r = t.GetComponent<Renderer>(); if (r != null) { gA = r.bounds.center; hasGA = true; } }
                        else if (t.name == "Cockpit_Grip_Right") { var r = t.GetComponent<Renderer>(); if (r != null) { gB = r.bounds.center; hasGB = true; } }
                    }

                    Vector3 localL = new Vector3(-0.238f, 1.180f, 0.132f);
                    Vector3 localR = new Vector3(0.238f, 1.180f, 0.132f);
                    if (hasGA && hasGB)
                    {
                        Vector3 aLocal = scooter.transform.InverseTransformPoint(gA);
                        Vector3 bLocal = scooter.transform.InverseTransformPoint(gB);
                        localL = aLocal.x < bLocal.x ? aLocal : bLocal;
                        localR = aLocal.x < bLocal.x ? bLocal : aLocal;
                    }
                    ElectricScooterPose.ConfigureGripTargets(scooter.transform, steer != null ? steer : scooter.transform,
                        localL, localR, out Transform gripL, out Transform gripR);

                    // Fold kickstand backward (+78°), slight dynamic right turn (+10°), spin wheels!
                    if (ks != null) ks.localRotation = ks.localRotation * Quaternion.Euler(78f, 0f, 0f);
                    if (steer != null) steer.localRotation = steer.localRotation * Quaternion.Euler(0f, 10f, 0f);
                    if (fw != null) fw.localRotation = fw.localRotation * Quaternion.Euler(55f, 0f, 0f);
                    if (rw != null) rw.localRotation = rw.localRotation * Quaternion.Euler(55f, 0f, 0f);

                    // Apply exact single-source-of-truth runtime riding pose (staggered feet + pronated hands + curled fingers)!
                    ElectricScooterPose.Apply(rider, rider.transform, scooter.transform, gripL, gripR, normalizedSpeed: 0.65f, weight: 1f);
                    Debug.Log($"[ScooterInspect] Applied ElectricScooterPose gripL={gripL.position:F3} gripR={gripR.position:F3}");

                    Shot("03_unity_urp_rider_side.png", new Vector3(3.15f, 1.05f, 0.18f), new Vector3(0f, 0.96f, 0.10f));
                    Shot("04_unity_urp_rider_front34.png", new Vector3(2.25f, 1.38f, 2.55f), new Vector3(0f, 0.96f, 0.10f));
                    Shot("05_unity_urp_rider_rear34.png", new Vector3(-1.65f, 1.65f, -2.35f), new Vector3(0f, 1.02f, 0.15f));

                    // Dedicated macro close-ups to inspect finger wrapping on BOTH grips and staggered sneakers on wide deck!
                    Vector3 midGrips = (gripL.position + gripR.position) * 0.5f;
                    Shot("06_unity_urp_hands_both_closeup.png", midGrips + new Vector3(0.0f, 0.26f, 0.72f), midGrips + new Vector3(0f, -0.02f, 0.0f));
                    Shot("07_unity_urp_hand_right_macro.png", gripR.position + new Vector3(0.24f, 0.12f, 0.32f), gripR.position + new Vector3(-0.01f, -0.01f, 0.0f));
                    Shot("07b_unity_urp_hand_left_macro.png", gripL.position + new Vector3(-0.24f, 0.12f, 0.32f), gripL.position + new Vector3(0.01f, -0.01f, 0.0f));
                    Shot("07c_unity_urp_hand_right_under.png", gripR.position + new Vector3(0.32f, -0.14f, -0.12f), gripR.position + new Vector3(-0.02f, -0.01f, 0.0f));
                    Shot("08_unity_urp_feet_deck_closeup.png", new Vector3(0.95f, 0.52f, 0.55f), new Vector3(0f, 0.20f, 0.04f));
                }
            }
        }

        private static Bounds ComputeLocalBounds(Transform root, Transform target)
        {
            var renderers = target.GetComponentsInChildren<Renderer>(true);
            Bounds b = default;
            bool any = false;
            var toRoot = root.worldToLocalMatrix;
            foreach (var r in renderers)
            {
                var wb = r.bounds;
                for (int ix = -1; ix <= 1; ix += 2)
                for (int iy = -1; iy <= 1; iy += 2)
                for (int iz = -1; iz <= 1; iz += 2)
                {
                    Vector3 corner = wb.center + Vector3.Scale(wb.extents, new Vector3(ix, iy, iz));
                    Vector3 local = toRoot.MultiplyPoint3x4(corner);
                    if (!any) { b = new Bounds(local, Vector3.zero); any = true; }
                    else b.Encapsulate(local);
                }
            }
            return b;
        }

        private static float ComputeUpperMeanZ(Transform root, Transform target, float minY)
        {
            var renderers = target.GetComponentsInChildren<Renderer>(true);
            var toRoot = root.worldToLocalMatrix;
            float sum = 0f;
            int count = 0;
            foreach (var r in renderers)
            {
                Vector3 localCenter = toRoot.MultiplyPoint3x4(r.bounds.center);
                if (localCenter.y >= minY)
                {
                    sum += localCenter.z;
                    count++;
                }
            }
            return count > 0 ? sum / count : 0f;
        }
    }
}
#endif
