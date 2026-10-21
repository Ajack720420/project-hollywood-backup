#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ProjectHollywood.Interaction;
using Unity.Netcode;
using UnityEditor;
using UnityEngine;

namespace ProjectHollywood.Editor.Expansion
{
    // Shared construction helpers for the Detroit expansion builders.
    public static class ExpansionKit
    {
        public const string Root = "Assets/_Project/DetroitExpansion";
        public const string HouseMaterials = "Assets/DetroitHouseBuilder/Generated/Materials/";
        static readonly Dictionary<string, Mesh> Blocks = new Dictionary<string, Mesh>();

        public static void EnsureFolders()
        {
            foreach (var folder in new[] { Root, Root + "/Materials", Root + "/Meshes" })
                if (!AssetDatabase.IsValidFolder(folder))
                    AssetDatabase.CreateFolder(Path.GetDirectoryName(folder).Replace('\\', '/'), Path.GetFileName(folder));
        }

        public static Material Lib(string name) =>
            AssetDatabase.LoadAssetAtPath<Material>(HouseMaterials + name + ".mat") ?? throw new InvalidOperationException("Missing material " + name);

        public static Material PackMat(string path) =>
            AssetDatabase.LoadAssetAtPath<Material>(path) ?? throw new InvalidOperationException("Missing pack material " + path);

        public static Material Mat(string name, Color color, float smoothness = .3f, Color? emission = null, float metallic = 0)
        {
            EnsureFolders();
            string path = Root + "/Materials/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
            m.SetColor("_BaseColor", color); m.SetFloat("_Smoothness", smoothness); m.SetFloat("_Metallic", metallic);
            m.enableInstancing = true;
            if (emission.HasValue) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", emission.Value); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive; }
            else { m.DisableKeyword("_EMISSION"); m.SetColor("_EmissionColor", Color.black); }
            if (color.a < .99f)
            {
                m.SetFloat("_Surface", 1); m.SetFloat("_Blend", 0); m.SetFloat("_ZWrite", 0);
                m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.renderQueue = 3000; m.SetOverrideTag("RenderType", "Transparent");
                m.SetShaderPassEnabled("ShadowCaster", false);
            }
            EditorUtility.SetDirty(m);
            return m;
        }

        public static Transform Group(Transform parent, string name)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            return t;
        }

        // A box whose UVs are in metres / uvMetres on every face, so tiled library textures keep their scale.
        public static Mesh BlockMesh(Vector3 size, float uvMetres)
        {
            string key = $"{size.x:F2}x{size.y:F2}x{size.z:F2}u{uvMetres:F1}";
            if (Blocks.TryGetValue(key, out var cached) && cached) return cached;
            string path = Root + "/Meshes/Block_" + key + ".asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (!mesh)
            {
                EnsureFolders();
                mesh = new Mesh { name = "Block_" + key };
                var h = size * .5f; var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
                void Face(Vector3 normal, Vector3 u, Vector3 w, float du, float dw)
                {
                    int b = v.Count; Vector3 c = Vector3.Scale(normal, h);
                    Vector3 hu = Vector3.Scale(u, h), hw = Vector3.Scale(w, h);
                    v.Add(c - hu - hw); v.Add(c + hu - hw); v.Add(c + hu + hw); v.Add(c - hu + hw);
                    for (int i = 0; i < 4; i++) n.Add(normal);
                    uv.Add(new Vector2(0, 0)); uv.Add(new Vector2(du / uvMetres, 0)); uv.Add(new Vector2(du / uvMetres, dw / uvMetres)); uv.Add(new Vector2(0, dw / uvMetres));
                    tri.AddRange(new[] { b, b + 2, b + 1, b, b + 3, b + 2 });
                }
                Face(Vector3.up, Vector3.right, Vector3.forward, size.x, size.z);
                Face(Vector3.down, Vector3.right, Vector3.back, size.x, size.z);
                Face(Vector3.forward, Vector3.left, Vector3.up, size.x, size.y);
                Face(Vector3.back, Vector3.right, Vector3.up, size.x, size.y);
                Face(Vector3.right, Vector3.forward, Vector3.up, size.z, size.y);
                Face(Vector3.left, Vector3.back, Vector3.up, size.z, size.y);
                mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv); mesh.SetTriangles(tri, 0);
                mesh.RecalculateTangents(); mesh.RecalculateBounds();
                AssetDatabase.CreateAsset(mesh, path);
            }
            Blocks[key] = mesh;
            return mesh;
        }

        public static GameObject Block(Transform parent, string name, Vector3 localCenter, Vector3 size, Material material,
            bool collide = true, float uvMetres = 2f, float yaw = 0, bool shadows = true)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localCenter; go.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            go.AddComponent<MeshFilter>().sharedMesh = BlockMesh(size, uvMetres);
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = material;
            if (!shadows) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (collide) go.AddComponent<BoxCollider>().size = size;
            go.isStatic = true;
            return go;
        }

        public static GameObject Prefab(string path, Transform parent, Vector3 localPosition, float yaw = 0, Vector3? scale = null, string name = null)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path) ?? throw new InvalidOperationException("Missing prefab " + path);
            var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, parent);
            go.transform.localPosition = localPosition; go.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            if (scale.HasValue) go.transform.localScale = scale.Value;
            if (name != null) go.name = name;
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.isStatic = true;
            return go;
        }

        public static Transform Marker(Transform parent, string name, Vector3 worldPosition)
        {
            var t = Group(parent, name); t.position = worldPosition; return t;
        }

        public static Light Light(Transform parent, string name, Vector3 localPosition, Color color, float intensity, float range,
            LightType type = LightType.Point, bool shadows = false, float spotAngle = 90, Vector3? euler = null)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition; go.transform.localRotation = Quaternion.Euler(euler ?? new Vector3(90, 0, 0));
            var l = go.AddComponent<Light>(); l.type = type; l.color = color; l.intensity = intensity; l.range = range;
            l.shadows = shadows ? LightShadows.Soft : LightShadows.None; if (type == LightType.Spot) { l.spotAngle = spotAngle; l.innerSpotAngle = spotAngle * .55f; }
            l.renderMode = LightRenderMode.Auto;
            return l;
        }

        // A networked door. The visual leaf runs along the hinge's +X; the blocking box is in the hinge frame.
        public static DoorInteractable Door(Transform parent, string name, Vector3 hingeWorld, Quaternion rotation, GameObject leafVisual,
            Vector3 blockingCenter, Vector3 blockingSize, float openYaw)
        {
            var root = new GameObject(name); root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(hingeWorld, rotation);
            root.AddComponent<NetworkObject>();
            var pivot = Group(root.transform, "HingePivot");
            if (leafVisual)
            {
                leafVisual.transform.SetParent(pivot, true);
                foreach (var c in leafVisual.GetComponentsInChildren<Collider>(true)) c.enabled = false;
            }
            var blocker = new GameObject("Door leaf collision"); blocker.transform.SetParent(pivot, false);
            var box = blocker.AddComponent<BoxCollider>(); box.center = blockingCenter; box.size = blockingSize;
            var door = root.AddComponent<DoorInteractable>();
            door.hingePivot = pivot; door.openAngleYaw = openYaw; door.blockingCollider = box;
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.isStatic = false;
            return door;
        }

        // A networked hiding spot. Visuals are parented; entry/hidden points are in the spot's local frame.
        public static HidingSpotInteractable Hide(Transform parent, string label, Vector3 world, float yaw, Vector3 entryLocal, Vector3 hiddenLocal,
            Vector3 interactCenter, Vector3 interactSize)
        {
            var root = new GameObject("HidingSpot_" + label.Replace(" ", "_")); root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(world, Quaternion.Euler(0, yaw, 0));
            root.AddComponent<NetworkObject>();
            var entry = Group(root.transform, "EntryPoint"); entry.localPosition = entryLocal;
            var hidden = Group(root.transform, "HiddenPoint"); hidden.localPosition = hiddenLocal;
            // Trigger-only interaction volume: detection uses overlap queries, movement stays on real geometry.
            var trigger = root.AddComponent<BoxCollider>(); trigger.isTrigger = true; trigger.center = interactCenter; trigger.size = interactSize;
            var spot = root.AddComponent<HidingSpotInteractable>();
            spot.spotDisplayName = label; spot.entryPoint = entry; spot.hiddenPoint = hidden;
            return spot;
        }

        // A networked hunter station (CCTV, deep fryer) sitting in front of the prop it represents.
        public static HunterStationInteractable Station(Transform parent, string name, Vector3 world, float yaw, HunterStation kind)
        {
            var root = new GameObject(name); root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(world, Quaternion.Euler(0, yaw, 0));
            root.AddComponent<NetworkObject>();
            var trigger = root.AddComponent<BoxCollider>(); trigger.isTrigger = true; trigger.center = new Vector3(0, .9f, 0); trigger.size = new Vector3(1.2f, 1.6f, 1.0f);
            var station = root.AddComponent<HunterStationInteractable>(); station.station = kind;
            return station;
        }

        // A player-sized capsule for edit-mode traversal sweeps (same size as the game's controller).
        public static CharacterController SweepCapsule()
        {
            var go = new GameObject("Traversal sweep capsule"); var cc = go.AddComponent<CharacterController>();
            cc.height = 1.8f; cc.radius = .38f; cc.center = Vector3.up * .9f; cc.stepOffset = .4f; cc.skinWidth = .08f;
            return cc;
        }

        // Distance the capsule actually travels when pushed 2*half metres through `mid` along `dir`.
        public static float Sweep(CharacterController cc, Vector3 mid, Vector3 dir, float half = 1.25f)
        {
            var start = mid - dir * half;
            cc.enabled = false; cc.transform.position = start; cc.enabled = true; Physics.SyncTransforms();
            for (int i = 0; i < 30; i++) cc.Move(dir * (2 * half / 30) + Vector3.down * .05f);
            return Vector3.Dot(cc.transform.position - start, dir);
        }

        public static void SetLayerRecursive(GameObject go, int layer) { foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer; }

        public static Bounds RenderBounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>(true);
            if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
            var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); return b;
        }
    }
}
#endif
