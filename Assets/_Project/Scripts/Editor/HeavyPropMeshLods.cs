#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor
{
    /// <summary>
    /// Mesh LODs for heavy imported props in Detroit and the After-Party (the White Party's phone pass does its own). The
    /// parked cars are 50,000 triangles each and a street view holds ten to fourteen of them; with Mesh LODs a car further
    /// off draws a simplified copy (Unity picks the level by its size on screen; up close it is the original). Generate makes
    /// the copies (Generated/MeshLods, or reuses the White Party's own copy of the same mesh), and HeavyPropMeshLodsProcessor
    /// swaps them in as the scene is built or loaded in Play mode, so the scene files are not edited.
    /// </summary>
    public static class HeavyPropMeshLods
    {
        public const string Folder = "Assets/_Project/Generated/MeshLods";
        const string WhitePartyFolder = "Assets/_Project/WhiteParty/PhonePass/MeshLods";
        public static readonly string[] Maps = { "DetroitNeighborhood", "AfterParty", ProjectHollywood.Gameplay.FreakwoodHillsLayout.Scene };
        public const int HeavyProp = 8000;

        static string Sanitize(string s) => new string(s.Select(c => char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : '_').ToArray());
        static string Name(string path, Mesh mesh) => $"{Path.GetFileNameWithoutExtension(path)}_{Sanitize(mesh.name)}.asset";

        /// <summary>The copy with Mesh LODs for an imported mesh, if one was made.</summary>
        public static Mesh CopyFor(Mesh mesh)
        {
            string path = AssetDatabase.GetAssetPath(mesh);
            if (string.IsNullOrEmpty(path)) return null;
            foreach (var folder in new[] { Folder, WhitePartyFolder })
            {
                var copy = AssetDatabase.LoadAssetAtPath<Mesh>(folder + "/" + Name(path, mesh));
                if (copy && copy.lodCount >= 2) return copy;
            }
            return null;
        }

        static readonly Dictionary<Mesh, bool> HeavyCache = new Dictionary<Mesh, bool>();

        /// <summary>Is this a heavy imported prop's own mesh (not already a copy)?</summary>
        public static bool Heavy(Mesh mesh)
        {
            if (!mesh) return false;
            if (HeavyCache.TryGetValue(mesh, out bool known)) return known;
            string path = AssetDatabase.GetAssetPath(mesh);
            string ext = Path.GetExtension(path).ToLowerInvariant();
            bool heavy = false;
            // Walls, floors and ceilings (ARCH_) stay whole: they are seen up close, and a simplified one could open a crack.
            if ((ext == ".glb" || ext == ".gltf" || ext == ".fbx" || ext == ".obj") && !mesh.name.StartsWith("ARCH_", StringComparison.Ordinal))
            {
                long n = 0; for (int s = 0; s < mesh.subMeshCount; s++) n += mesh.GetIndexCount(s) / 3;
                heavy = n >= HeavyProp;
            }
            return HeavyCache[mesh] = heavy;
        }

        /// <summary>The mesh filters a map's scene may swap: heavy imported props outside LOD groups.</summary>
        public static IEnumerable<MeshFilter> Candidates(Scene scene)
        {
            var roots = scene.GetRootGameObjects();
            var lodMembers = new HashSet<Renderer>();
            foreach (var g in roots.SelectMany(r => r.GetComponentsInChildren<LODGroup>(true))) foreach (var lod in g.GetLODs()) foreach (var r in lod.renderers) if (r) lodMembers.Add(r);
            foreach (var f in roots.SelectMany(r => r.GetComponentsInChildren<MeshFilter>(true)))
                if (f.TryGetComponent<MeshRenderer>(out var r) && !lodMembers.Contains(r) && Heavy(f.sharedMesh)) yield return f;
        }

        [MenuItem("ProjectHollywood/Performance/Make Mesh LODs for heavy props (Detroit + After-Party)")]
        public static void Generate()
        {
            var setup = EditorSceneManager.GetSceneManagerSetup();
            var report = new StringBuilder();
            try
            {
                Directory.CreateDirectory(Folder);
                foreach (var map in Maps)
                {
                    var scene = EditorSceneManager.OpenScene($"Assets/_Project/Scenes/{map}.unity", OpenSceneMode.Single);
                    var meshes = Candidates(scene).Select(f => f.sharedMesh).Distinct().ToList();
                    int made = 0, reused = 0, failed = 0;
                    foreach (var mesh in meshes)
                    {
                        if (CopyFor(mesh)) { reused++; continue; }
                        string path = AssetDatabase.GetAssetPath(mesh), target = Folder + "/" + Name(path, mesh);
                        try
                        {
                            var fresh = Object.Instantiate(mesh); fresh.name = mesh.name + " (Mesh LODs)";
                            MeshLodUtility.GenerateMeshLods(fresh, -1);
                            if (fresh.lodCount < 2) throw new InvalidOperationException("no LOD levels generated");
                            if (AssetDatabase.LoadAssetAtPath<Mesh>(target)) AssetDatabase.DeleteAsset(target);
                            // Low compression, as the draw merge's meshes: about half the asset size, no visible change.
                            MeshUtility.SetMeshCompression(fresh, ModelImporterMeshCompression.Low);
                            AssetDatabase.CreateAsset(fresh, target);
                            var so = new SerializedObject(fresh); so.FindProperty("m_IsReadable").boolValue = false; so.ApplyModifiedPropertiesWithoutUndo();
                            made++;
                            report.AppendLine($"  {map}: {Path.GetFileName(path)}/{mesh.name} {fresh.lodCount} levels");
                        }
                        catch (Exception e) { failed++; report.AppendLine($"  {map}: {Path.GetFileName(path)}/{mesh.name} FAILED {e.Message}"); }
                    }
                    report.AppendLine($"{map}: {meshes.Count} heavy meshes, {made} copies made, {reused} reused, {failed} failed");
                }
                AssetDatabase.SaveAssets();
            }
            finally
            {
                if (setup.Length > 0 && Array.TrueForAll(setup, s => !string.IsNullOrEmpty(s.path))) EditorSceneManager.RestoreSceneManagerSetup(setup);
            }
            Debug.Log("[HeavyPropMeshLods]\n" + report);
        }
    }

    /// <summary>Swaps heavy props onto their Mesh LOD copies as Detroit or the After-Party is built or loaded in Play mode.</summary>
    public sealed class HeavyPropMeshLodsProcessor : IProcessSceneWithReport
    {
        public int callbackOrder => 120;

        /// <summary>Last processing per map: mesh filters swapped (tests).</summary>
        public static readonly Dictionary<string, int> LastRun = new Dictionary<string, int>();

        public void OnProcessScene(Scene scene, BuildReport report)
        {
            if (Array.IndexOf(HeavyPropMeshLods.Maps, scene.name) < 0) return;
            var copies = new Dictionary<Mesh, Mesh>();
            int swapped = 0;
            foreach (var f in HeavyPropMeshLods.Candidates(scene).ToList())
            {
                var mesh = f.sharedMesh;
                if (!copies.TryGetValue(mesh, out var copy)) copies[mesh] = copy = HeavyPropMeshLods.CopyFor(mesh);
                if (!copy) continue;
                f.sharedMesh = copy; swapped++;
            }
            LastRun[scene.name] = swapped;
            if (report != null) Debug.Log($"[HeavyPropMeshLods] {scene.name}: {swapped} heavy props draw from Mesh LOD copies");
        }
    }
}
#endif
