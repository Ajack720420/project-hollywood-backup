#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
using L = ProjectHollywood.Gameplay.WhitePartyLayout;

namespace ProjectHollywood.Editor.WhiteParty
{
    /// <summary>Saved architectural detail with no runtime behaviours or collision. Reapplying updates stable assets.</summary>
    public static partial class WhitePartyBuildingPolish
    {
        public const string RootName = "16 Building architecture polish";
        public const string Output = "Recordings/WhiteParty_Buildings_2026-10-28";
        const string AssetRoot = WhitePartyBuilder.AssetRoot + "/BuildingPolish";
        static Transform root;
        static readonly Dictionary<string, Material> materials = new Dictionary<string, Material>();
        static readonly List<string> report = new List<string>();
        static readonly List<(Mesh mesh, string path)> pending = new List<(Mesh, string)>();
        static int generatedMeshes, generatedTriangles;
        static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);

        [MenuItem("ProjectHollywood/White Party/Improve buildings and verify")]
        public static void ApplyAndVerify()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Directory.CreateDirectory(Output);
            var scene = EditorSceneManager.OpenScene(WhitePartyBuilder.ScenePath, OpenSceneMode.Single);
            string backup = Output + "/WhiteParty.before.unity";
            if (!File.Exists(backup)) File.Copy(WhitePartyBuilder.ScenePath, backup);
            if (!Directory.Exists(Output + "/before")) Capture("before");
            string before = GameplaySignature();
            ApplyToOpenScene();
            if (before != GameplaySignature()) throw new InvalidOperationException("Building pass changed collision, gameplay components or checkpoints.");
            int firstTriangles = generatedTriangles, firstMeshes = generatedMeshes;
            // A second application proves that replacements do not accumulate and persisted meshes can be updated safely.
            ApplyToOpenScene();
            if (before != GameplaySignature() || generatedTriangles != firstTriangles || generatedMeshes != firstMeshes)
                throw new InvalidOperationException("Building pass is not repeatable.");
            report.Add("PASS: repeated application has identical geometry counts and unchanged gameplay signature.");
            report.Add("Gameplay SHA256: " + before);
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
            int failures = WhitePartyValidation.Run();
            File.Copy(WhitePartyBuilder.Output + "/validation.txt", Output + "/validation.txt", true);
            if (failures != 0) throw new InvalidOperationException("Saved White Party validation failed: " + failures);
            report.Add("PASS: saved-scene navigation, door traversal, checkpoints, landmarks, subway and asset validation.");
            OcclusionCullingBake.BakeWhiteParty();
            EditorSceneManager.OpenScene(WhitePartyBuilder.ScenePath, OpenSceneMode.Single);
            if (before != GameplaySignature()) throw new InvalidOperationException("Saved scene or occlusion bake changed gameplay identity.");
            report.Add("PASS: gameplay signature survives saving, reopening and occlusion bake.");
            Capture("after");
            File.WriteAllLines(Output + "/report.txt", report);
            Debug.Log("[WhitePartyBuildings] Complete. " + string.Join(" | ", report));
        }

        public static void ApplyToOpenScene()
        {
            if (!GameObject.Find("07 Diddy's townhouse")) throw new InvalidOperationException("Open the White Party scene first.");
            EnsureFolder(AssetRoot + "/Meshes"); EnsureFolder(AssetRoot + "/Materials");
            var previous = GameObject.Find(RootName); if (previous) Object.DestroyImmediate(previous);
            root = new GameObject(RootName).transform;
            materials.Clear(); report.Clear(); pending.Clear(); generatedMeshes = generatedTriangles = 0;
            Brownstones(); Townhouse(); ShopBuildings(); CityRooflines();
            AssetDatabase.StartAssetEditing();
            try { foreach (var item in pending) AssetDatabase.CreateAsset(item.mesh, item.path); }
            finally { AssetDatabase.StopAssetEditing(); pending.Clear(); }
            report.Add($"Generated {generatedMeshes} material batches / {generatedTriangles:N0} triangles. No added colliders, gameplay components or lights.");
            Debug.Log("[WhitePartyBuildings] " + string.Join(" | ", report));
            WhitePartyPhonePass.ApplyToOpenScene();   // re-cut into 24 m cells for phones (render only)
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            EnsureFolder(Path.GetDirectoryName(path).Replace('\\', '/'));
            AssetDatabase.CreateFolder(Path.GetDirectoryName(path).Replace('\\', '/'), Path.GetFileName(path));
        }

        static Material Original(string name) => AssetDatabase.LoadAssetAtPath<Material>(WhitePartyBuilder.AssetRoot + "/Generated/Materials/WP_" + name + ".mat")
            ?? throw new InvalidOperationException("Missing architecture material " + name);

        static Material Mat(string name, Color color, string source = null, float smooth = .26f, float metal = 0, Color? emission = null)
        {
            if (materials.TryGetValue(name, out var cached)) return cached;
            string path = AssetRoot + "/Materials/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
            if (source != null) m.CopyPropertiesFromMaterial(Original(source));
            m.name = name; m.SetColor("_BaseColor", color); m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", metal);
            m.SetFloat("_Surface", 0); m.SetFloat("_ZWrite", 1);
            m.SetFloat("_SrcBlend", (float)BlendMode.One); m.SetFloat("_DstBlend", (float)BlendMode.Zero);
            m.DisableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.renderQueue = -1; m.SetOverrideTag("RenderType", "Opaque");
            m.SetColor("_EmissionColor", emission ?? Color.black);
            m.globalIlluminationFlags = emission.HasValue ? MaterialGlobalIlluminationFlags.RealtimeEmissive : MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            if (emission.HasValue) m.EnableKeyword("_EMISSION"); else m.DisableKeyword("_EMISSION");
            m.SetShaderPassEnabled("ShadowCaster", true); m.enableInstancing = true;
            EditorUtility.SetDirty(m); return materials[name] = m;
        }

        readonly struct Face
        {
            public readonly Vector3 origin, along, normal;
            public readonly Quaternion rotation;
            public Face(Vector3 o, Vector3 a)
            { origin = o; along = a.normalized; normal = Vector3.Cross(Vector3.up, along); rotation = Quaternion.LookRotation(-normal); }
            public Vector3 P(float x, float y, float depth) => origin + along * x + Vector3.up * y + normal * depth;
        }

        sealed class Batch
        {
            readonly string name;
            readonly Dictionary<Material, Mb> boxes = new Dictionary<Material, Mb>();
            readonly Dictionary<Material, PropMesh> curves = new Dictionary<Material, PropMesh>();
            public Batch(string name) { this.name = name; }
            public Mb Mesh(Material m) { if (!boxes.TryGetValue(m, out var b)) boxes[m] = b = new Mb(1.6f); return b; }
            public PropMesh Curves(Material m) { if (!curves.TryGetValue(m, out var b)) curves[m] = b = new PropMesh(); return b; }
            public void Box(Material m, Face f, float x, float y, float d, float w, float h, float depth, float bevel = 0)
            {
                if (bevel > 0) Mesh(m).Bevel(f.P(x, y, d), V(w, h, depth), f.rotation, bevel);
                else Mesh(m).Box(f.P(x, y, d), V(w, h, depth), f.rotation);
            }
            public void Rod(Material m, Vector3 a, Vector3 b, float r = .014f, int sides = 6) => Curves(m).Rod(a, b, r, r, sides);
            public void Emit()
            {
                var owner = new GameObject(name).transform; owner.SetParent(root, false);
                foreach (var p in boxes) if (!p.Value.Empty) SaveMesh(owner, name + "_" + p.Key.name, p.Value.ToMesh(name), p.Key);
                foreach (var p in curves) if (!p.Value.Empty) SaveMesh(owner, name + "_" + p.Key.name + "_profiles", p.Value.ToMesh(name), p.Key);
            }
        }

        static void SaveMesh(Transform owner, string key, Mesh fresh, Material material)
        {
            foreach (var v in fresh.vertices)
                if (float.IsNaN(v.x) || float.IsInfinity(v.x) || float.IsNaN(v.y) || float.IsInfinity(v.y) || float.IsNaN(v.z) || float.IsInfinity(v.z))
                    throw new InvalidOperationException("Invalid building geometry " + key);
            generatedTriangles += (int)fresh.GetIndexCount(0) / 3; generatedMeshes++;
            string path = AssetRoot + "/Meshes/" + key + ".asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh)
            {
                mesh.Clear(); mesh.indexFormat = fresh.indexFormat;
                mesh.SetVertices(fresh.vertices); mesh.SetNormals(fresh.normals); mesh.SetUVs(0, fresh.uv);
                mesh.SetTangents(fresh.tangents); mesh.SetTriangles(fresh.triangles, 0); mesh.bounds = fresh.bounds;
                EditorUtility.SetDirty(mesh); Object.DestroyImmediate(fresh);
            }
            else { mesh = fresh; pending.Add((mesh, path)); }
            var go = new GameObject(key); go.transform.SetParent(owner, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = material;
            r.shadowCastingMode = material.IsKeywordEnabled("_EMISSION") ? ShadowCastingMode.Off : ShadowCastingMode.On;
            // Disconnected details can be hidden by walls, but their combined bounds must never hide the street.
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
        }

        static void Assign(Transform owner, string name, Material m)
        {
            foreach (var r in owner.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.name == name))
            { r.sharedMaterial = m; EditorUtility.SetDirty(r); }
        }

        static void Arch(Batch b, Material m, Face f, float x, float y, float radius, float thickness, float d, float depth, float start = 0, float end = Mathf.PI)
        {
            int count = Mathf.Max(8, Mathf.CeilToInt((end - start) * 12));
            for (int i = 0; i < count; i++)
            {
                float a = Mathf.Lerp(start, end, i / (float)count), c = Mathf.Lerp(start, end, (i + 1) / (float)count);
                Vector3 p = f.P(x + Mathf.Cos(a) * radius, y + Mathf.Sin(a) * radius, d);
                Vector3 q = f.P(x + Mathf.Cos(c) * radius, y + Mathf.Sin(c) * radius, d);
                Vector3 tangent = (q - p).normalized;
                b.Mesh(m).Bevel((p + q) * .5f, V(Vector3.Distance(p, q) + .006f, thickness, depth), Quaternion.LookRotation(-f.normal, Vector3.Cross(-f.normal, tangent)), .008f);
            }
        }

        static void Text(Batch b, string text, Face f, float x, float y, float d, float scale, Color color)
        {
            var go = new GameObject("Inscription " + text); go.transform.SetParent(root, false);
            go.transform.position = f.P(x, y, d); go.transform.rotation = f.rotation;
            var t = go.AddComponent<TextMesh>(); t.text = text; t.fontSize = 64; t.characterSize = scale;
            t.anchor = TextAnchor.MiddleCenter; t.alignment = TextAlignment.Center; t.color = color;
            t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var renderer = go.GetComponent<MeshRenderer>(); renderer.sharedMaterial = Original("SignText");
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
        }

        static string PathOf(Transform t) => t.parent ? PathOf(t.parent) + "/" + t.name : t.name;
        internal static string GameplaySignature()
        {
            var lines = new List<string>();
            foreach (var c in Object.FindObjectsByType<Collider>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                lines.Add(PathOf(c.transform) + "|" + c.transform.localToWorldMatrix.ToString("F6", CultureInfo.InvariantCulture) + "|" + EditorJsonUtility.ToJson(c));
            foreach (var n in Object.FindObjectsByType<NetworkObject>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                lines.Add(PathOf(n.transform) + "|" + EditorJsonUtility.ToJson(n));
            foreach (var c in Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (c && c.gameObject.scene.IsValid()) lines.Add(PathOf(c.transform) + "|" + c.GetType().FullName + "|" + EditorJsonUtility.ToJson(c));
            var markers = GameObject.Find("04 Traversal checkpoints");
            foreach (Transform t in markers.transform) lines.Add(PathOf(t) + "|" + t.position.ToString("F6"));
            lines.Sort(StringComparer.Ordinal);
            using (var sha = SHA256.Create()) return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(string.Join("\n", lines))));
        }
    }
}
#endif
