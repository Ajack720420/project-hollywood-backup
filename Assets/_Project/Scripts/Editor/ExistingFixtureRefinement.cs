#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using ProjectHollywood.Editor.FreakwoodHills;
using ProjectHollywood.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor
{
    /// <summary>Replaces selected existing equipment geometry inside its original material batches.</summary>
    public static class ExistingFixtureRefinement
    {
        const string Output = "Recordings/ExistingFixtures_2026-11-09";
        const string ScenePath = "Assets/_Project/Scenes/FreakwoodHills.unity";
        static readonly Vector3 Top = new Vector3(47.45f, 1, 19.3f);
        internal sealed class Island { public Bounds bounds; public readonly List<int> triangles = new List<int>(); }
        internal sealed class Plan
        {
            public string label; public MeshFilter filter; public Bounds oldBounds; public Mesh replacement; public bool counterClearance;
            public HashSet<int> removed;
        }
        internal static T[] All<T>(Scene scene) where T : Component => scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<T>(true)).ToArray();
        static bool Inside(Bounds outer, Bounds inner, float tolerance = .0003f)
        {
            outer.Expand(tolerance * 2); return outer.Contains(inner.min) && outer.Contains(inner.max);
        }

        internal static List<Island> Islands(MeshFilter filter)
        {
            var mesh = filter.sharedMesh; var vertices = mesh.vertices; var triangles = mesh.triangles;
            var parent = Enumerable.Range(0, vertices.Length).ToArray();
            int Root(int i) { while (parent[i] != i) { parent[i] = parent[parent[i]]; i = parent[i]; } return i; }
            void Join(int a, int b) { a = Root(a); b = Root(b); if (a != b) parent[b] = a; }
            var welded = new Dictionary<Vector3Int, int>();
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3 p = vertices[i] * 10000;
                var key = new Vector3Int(Mathf.RoundToInt(p.x), Mathf.RoundToInt(p.y), Mathf.RoundToInt(p.z));
                if (welded.TryGetValue(key, out int other)) Join(i, other); else welded.Add(key, i);
            }
            for (int i = 0; i < triangles.Length; i += 3) { Join(triangles[i], triangles[i + 1]); Join(triangles[i], triangles[i + 2]); }
            var result = new Dictionary<int, Island>();
            for (int i = 0; i < triangles.Length; i += 3)
            {
                int key = Root(triangles[i]);
                if (!result.TryGetValue(key, out var island))
                {
                    island = new Island { bounds = new Bounds(filter.transform.TransformPoint(vertices[triangles[i]]), Vector3.zero) };
                    result.Add(key, island);
                }
                island.triangles.Add(i);
                for (int j = 0; j < 3; j++) island.bounds.Encapsulate(filter.transform.TransformPoint(vertices[triangles[i + j]]));
            }
            return result.Values.ToList();
        }

        internal static Plan Locate(Scene scene, string label, string material, Bounds expected, Mesh replacement,
            Dictionary<MeshFilter, List<Island>> cache, bool exact = true, Bounds? allowedReplacement = null)
        {
            var matches = new List<Plan>();
            foreach (var filter in All<MeshFilter>(scene))
            {
                var renderer = filter.GetComponent<MeshRenderer>();
                if (!renderer || !renderer.enabled || !renderer.gameObject.activeInHierarchy || !filter.sharedMesh ||
                    renderer.sharedMaterials.Length != 1 || !renderer.sharedMaterial || renderer.sharedMaterial.name != material || !renderer.bounds.Intersects(expected)) continue;
                if (!cache.TryGetValue(filter, out var islands)) { islands = Islands(filter); cache.Add(filter, islands); }
                var selected = islands.Where(i => Inside(expected, i.bounds)).ToArray();
                if (selected.Length == 0) continue;
                var bounds = selected[0].bounds; foreach (var island in selected.Skip(1)) bounds.Encapsulate(island.bounds);
                if (exact && (Vector3.Distance(bounds.center, expected.center) > .0005f || Vector3.Distance(bounds.size, expected.size) > .0005f)) continue;
                matches.Add(new Plan { label = label, filter = filter, oldBounds = expected, replacement = replacement, counterClearance = allowedReplacement.HasValue, removed = new HashSet<int>(selected.SelectMany(i => i.triangles)) });
            }
            if (matches.Count != 1) throw new InvalidOperationException($"Expected one existing {label}, found {matches.Count}");
            if (!Inside(allowedReplacement ?? expected, replacement.bounds)) throw new InvalidOperationException("Refinement extends outside fixture clearance: " + label);
            return matches[0];
        }

        static string Digest(Mesh mesh, IEnumerable<int> starts)
        {
            var v = mesh.vertices; var n = mesh.normals; var uv = mesh.uv; var tangent = mesh.tangents; var triangles = mesh.triangles;
            using (var bytes = new MemoryStream())
            {
                using (var writer = new BinaryWriter(bytes, Encoding.UTF8, true))
                    foreach (int start in starts) for (int j = 0; j < 3; j++)
                    {
                        int i = triangles[start + j];
                        foreach (float value in new[] { v[i].x,v[i].y,v[i].z,n[i].x,n[i].y,n[i].z,uv[i].x,uv[i].y,tangent[i].x,tangent[i].y,tangent[i].z,tangent[i].w }) writer.Write(value);
                    }
                using (var hash = SHA256.Create()) return Convert.ToBase64String(hash.ComputeHash(bytes.ToArray()));
            }
        }

        internal static Mesh Rebuild(MeshFilter filter, Plan[] changes, StringBuilder log)
        {
            var source = filter.sharedMesh;
            if (source.subMeshCount != 1 || source.colors32.Length != 0 || source.HasVertexAttribute(VertexAttribute.TexCoord1) || source.blendShapeCount != 0 || source.bindposes.Length != 0)
                throw new InvalidOperationException("Unsupported combined mesh attributes: " + source.name);
            var sv = source.vertices; var sn = source.normals; var su = source.uv; var st = source.tangents; var si = source.triangles;
            if (sn.Length != sv.Length || su.Length != sv.Length || st.Length != sv.Length) throw new InvalidOperationException("Incomplete source vertex attributes");
            var removed = new HashSet<int>(changes.SelectMany(p => p.removed));
            var kept = Enumerable.Range(0, si.Length / 3).Select(i => i * 3).Where(i => !removed.Contains(i)).ToArray();
            string untouched = Digest(source, kept);
            var vertices = new List<Vector3>(); var normals = new List<Vector3>(); var uv = new List<Vector2>(); var tangents = new List<Vector4>(); var indices = new List<int>();
            var remap = new Dictionary<int, int>();
            foreach (int start in kept) for (int j = 0; j < 3; j++)
            {
                int old = si[start + j];
                if (!remap.TryGetValue(old, out int index))
                {
                    index = vertices.Count; remap.Add(old, index);
                    vertices.Add(sv[old]); normals.Add(sn[old]); uv.Add(su[old]); tangents.Add(st[old]);
                }
                indices.Add(index);
            }
            int keptIndexCount = indices.Count;
            foreach (var plan in changes)
            {
                var mesh = plan.replacement; var v = mesh.vertices; var n = mesh.normals; var u = mesh.uv; var t = mesh.tangents; var triangles = mesh.triangles;
                var map = new Dictionary<int, int>();
                for (int start = 0; start < triangles.Length; start += 3)
                {
                    int a = triangles[start], b = triangles[start + 1], c = triangles[start + 2];
                    if (Vector3.Cross(v[b] - v[a], v[c] - v[a]).sqrMagnitude < 1e-16f) continue;
                    for (int j = 0; j < 3; j++)
                    {
                        int old = triangles[start + j];
                        if (!map.TryGetValue(old, out int index))
                        {
                            index = vertices.Count; map.Add(old, index);
                            var normal = filter.transform.localToWorldMatrix.transpose.MultiplyVector(n[old]).normalized;
                            if (!float.IsFinite(normal.x) || !float.IsFinite(normal.y) || !float.IsFinite(normal.z) || normal.sqrMagnitude < .99f)
                                throw new InvalidOperationException("Invalid replacement normal: " + plan.label);
                            Vector3 tangent = filter.transform.InverseTransformVector(new Vector3(t[old].x,t[old].y,t[old].z)).normalized;
                            vertices.Add(filter.transform.InverseTransformPoint(v[old])); normals.Add(normal); uv.Add(u[old]); tangents.Add(new Vector4(tangent.x,tangent.y,tangent.z,t[old].w));
                        }
                        indices.Add(index);
                    }
                }
                log.AppendLine($"{plan.label}: refined within {(plan.counterClearance ? "verified fixture clearance" : "original bounds " + plan.oldBounds)}; original material and renderer retained.");
            }
            var result = new Mesh { name = source.name, indexFormat = vertices.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            result.SetVertices(vertices); result.SetNormals(normals); result.SetUVs(0,uv); result.SetTangents(tangents); result.SetTriangles(indices,0); result.RecalculateBounds();
            if (Digest(result, Enumerable.Range(0, keptIndexCount / 3).Select(i => i * 3)) != untouched)
                throw new InvalidOperationException("Unrelated triangle data changed: " + source.name);
            log.AppendLine(source.name + ": all unrelated triangle positions, normals, UVs and tangents preserved byte for byte.");
            return result;
        }

        public static void Apply()
        {
            Directory.CreateDirectory(Output + "/Backups"); ShaderUtil.allowAsyncCompilation = false;
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            string backup = Output + "/Backups/FreakwoodHills.unity"; if (!File.Exists(backup)) File.Copy(ScenePath, backup);
            string structure = ExistingArtRefinement.Structure(scene), gameplay = ExistingArtRefinement.Gameplay(scene);
            var cache = new Dictionary<MeshFilter,List<Island>>(); var plans = new List<Plan>(); var originals = new Dictionary<Mesh,Mesh>(); var results = new Dictionary<Mesh,Mesh>();
            var log = new StringBuilder();
            try
            {
                plans.Add(Locate(scene,"Espresso housing","FH_Chrome",new Bounds(Top+Vector3.up*.25f,new Vector3(.5f,.4f,.6f)),CafeFixtureShapes.Machine(Top),cache));
                plans.Add(Locate(scene,"Warming tray","FH_BlackEnamel",new Bounds(Top+Vector3.up*.5f,new Vector3(.4f,.1f,.5f)),CafeFixtureShapes.WarmingTray(Top),cache));
                plans.Add(Locate(scene,"Three espresso cups","FH_Porcelain",new Bounds(Top+new Vector3(-.12f,.03f,-.42f),new Vector3(.12f,.06f,.32f)),CafeFixtureShapes.Cups(Top),cache));
                plans.Add(Locate(scene,"Milk jug","FH_Chrome",new Bounds(Top+new Vector3(-.05f,.08f,.85f),new Vector3(.15f,.16f,.15f)),CafeFixtureShapes.Jug(Top),cache,true,JugClearance()));
                plans.Add(Locate(scene,"Café cupboard","FH_WhitePaint",new Bounds(Top-Vector3.up*.5f,new Vector3(.8f,1,2.2f)),CafeFixtureShapes.Cabinet(Top),cache));
                Capture("before");
                foreach (var group in plans.GroupBy(p => p.filter))
                {
                    var source = group.Key.sharedMesh;
                    if (All<MeshFilter>(scene).Count(f => f.sharedMesh == source) != 1 || All<MeshCollider>(scene).Any(c => c.sharedMesh == source))
                        throw new InvalidOperationException("Fixture mesh is shared with other scene/physics geometry");
                    string path = AssetDatabase.GetAssetPath(source);
                    if (string.IsNullOrEmpty(path)) throw new InvalidOperationException("Fixture mesh is not persisted");
                    string meshBackup = Output+"/Backups/"+AssetDatabase.AssetPathToGUID(path)+"_"+Path.GetFileName(path);
                    if (!File.Exists(meshBackup)) File.Copy(path,meshBackup);
                    var original=Object.Instantiate(source); original.name=source.name;
                    originals.Add(source,original); results.Add(source,Rebuild(group.Key,group.ToArray(),log));
                }
                foreach (var pair in results) { EditorUtility.CopySerialized(pair.Value,pair.Key); EditorUtility.SetDirty(pair.Key); }
                if (ExistingArtRefinement.Structure(scene)!=structure || ExistingArtRefinement.Gameplay(scene)!=gameplay)
                    throw new InvalidOperationException("Scene/gameplay components changed");
                AssetDatabase.SaveAssets();
                log.AppendLine($"PASS: {results.Count} existing mesh assets updated in place. Zero added scene objects, renderers, materials, lights, colliders or network components. Scene-file content is not saved or rewritten.");
                File.WriteAllText(Output+"/verification.txt",log.ToString());
            }
            catch
            {
                foreach (var pair in originals) { EditorUtility.CopySerialized(pair.Value,pair.Key); EditorUtility.SetDirty(pair.Key); }
                AssetDatabase.SaveAssets(); throw;
            }
            finally
            {
                foreach (var p in plans) if (p.replacement) Object.DestroyImmediate(p.replacement);
                foreach (var m in originals.Values.Concat(results.Values)) Object.DestroyImmediate(m);
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            }
        }

        public static void VerifySaved()
        {
            ShaderUtil.allowAsyncCompilation=false;
            var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            string structure=ExistingArtRefinement.Structure(scene),gameplay=ExistingArtRefinement.Gameplay(scene);
            Capture("saved");
            if (ExistingArtRefinement.Structure(scene)!=structure || ExistingArtRefinement.Gameplay(scene)!=gameplay) throw new InvalidOperationException("Review changed scene data");
            File.AppendAllText(Output+"/verification.txt","Fresh-process saved-scene review and unchanged component checks PASS.\n");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        }

        public static void FinishCounter()
        {
            ShaderUtil.allowAsyncCompilation=false;
            var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            string structure=ExistingArtRefinement.Structure(scene),gameplay=ExistingArtRefinement.Gameplay(scene);
            var plan=Locate(scene,"Café cupboard","FH_WhitePaint",new Bounds(Top-Vector3.up*.5f,new Vector3(.8f,1,2.2f)),CafeFixtureShapes.Cabinet(Top),new Dictionary<MeshFilter,List<Island>>());
            var source=plan.filter.sharedMesh;
            if(All<MeshFilter>(scene).Count(f=>f.sharedMesh==source)!=1 || All<MeshCollider>(scene).Any(c=>c.sharedMesh==source))
                throw new InvalidOperationException("Cabinet mesh shared with other scene/physics geometry");
            var original=Object.Instantiate(source); original.name=source.name; Mesh result=null; var log=new StringBuilder();
            try
            {
                string path=AssetDatabase.GetAssetPath(source),backup=Output+"/Backups/"+AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(source))+"_"+Path.GetFileName(AssetDatabase.GetAssetPath(source));
                if(!File.Exists(backup))File.Copy(path,backup);
                Capture("counter_before");
                result=Rebuild(plan.filter,new[]{plan},log);
                EditorUtility.CopySerialized(result,source);EditorUtility.SetDirty(source);
                if(ExistingArtRefinement.Structure(scene)!=structure || ExistingArtRefinement.Gameplay(scene)!=gameplay)
                    throw new InvalidOperationException("Cabinet refinement changed scene/gameplay data");
                AssetDatabase.SaveAssets();
                File.AppendAllText(Output+"/verification.txt",log+"Cupboard pass PASS: original mesh identity, renderer, material, collision and scene file retained.\n");
            }
            catch { EditorUtility.CopySerialized(original,source);EditorUtility.SetDirty(source);AssetDatabase.SaveAssets();throw; }
            finally
            {
                Object.DestroyImmediate(original);if(result)Object.DestroyImmediate(result);Object.DestroyImmediate(plan.replacement);
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            }
        }

        static Bounds JugClearance() => new Bounds(Top+new Vector3(-.025f,.08f,.85f),new Vector3(.23f,.16f,.16f));

        public static void FinishSmallware()
        {
            ShaderUtil.allowAsyncCompilation=false;
            var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            string structure=ExistingArtRefinement.Structure(scene),gameplay=ExistingArtRefinement.Gameplay(scene);
            var cache=new Dictionary<MeshFilter,List<Island>>();var plans=new List<Plan>();var originals=new Dictionary<Mesh,Mesh>();var results=new Dictionary<Mesh,Mesh>();var log=new StringBuilder();
            try
            {
                plans.Add(Locate(scene,"Milk jug handle","FH_Chrome",new Bounds(Top+new Vector3(-.05f,.08f,.85f),new Vector3(.15f,.16f,.15f)),CafeFixtureShapes.Jug(Top),cache,false,JugClearance()));
                plans.Add(Locate(scene,"Espresso cup clearances","FH_Porcelain",new Bounds(Top+new Vector3(-.12f,.03f,-.42f),new Vector3(.12f,.06f,.32f)),CafeFixtureShapes.Cups(Top),cache,false));
                foreach(var group in plans.GroupBy(p=>p.filter))
                {
                    var source=group.Key.sharedMesh;
                    if(All<MeshFilter>(scene).Count(f=>f.sharedMesh==source)!=1 || All<MeshCollider>(scene).Any(c=>c.sharedMesh==source))throw new InvalidOperationException("Smallware mesh is shared with scene/physics geometry");
                    var original=Object.Instantiate(source);original.name=source.name;originals.Add(source,original);
                    results.Add(source,Rebuild(group.Key,group.ToArray(),log));
                }
                foreach(var pair in results){EditorUtility.CopySerialized(pair.Value,pair.Key);EditorUtility.SetDirty(pair.Key);}
                if(ExistingArtRefinement.Structure(scene)!=structure || ExistingArtRefinement.Gameplay(scene)!=gameplay)throw new InvalidOperationException("Smallware changed scene/gameplay data");
                AssetDatabase.SaveAssets();
                File.AppendAllText(Output+"/verification.txt",log+"Smallware finish PASS: handle opening and cup spacing refined inside existing counter space. No component or scene-file changes.\n");
            }
            catch{foreach(var pair in originals){EditorUtility.CopySerialized(pair.Value,pair.Key);EditorUtility.SetDirty(pair.Key);}AssetDatabase.SaveAssets();throw;}
            finally
            {
                foreach(var plan in plans)Object.DestroyImmediate(plan.replacement);
                foreach(var mesh in originals.Values.Concat(results.Values))Object.DestroyImmediate(mesh);
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            }
        }

        static void Capture(string phase)
        {
            // Same daylit indoor palette and default brightness as this map's established review tool.
            Color sky=RenderSettings.ambientSkyColor,eq=RenderSettings.ambientEquatorColor,ground=RenderSettings.ambientGroundColor,fog=RenderSettings.fogColor;
            float reflection=RenderSettings.reflectionIntensity,density=RenderSettings.fogDensity;
            try
            {
                var indoor=NightLightingRules.DayIndoor;
                RenderSettings.ambientSkyColor=indoor.sky*2.5f; RenderSettings.ambientEquatorColor=indoor.equator*2.5f;
                RenderSettings.ambientGroundColor=indoor.ground*2.5f; RenderSettings.reflectionIntensity=Mathf.Clamp01(reflection*2.5f);
                RenderSettings.fogColor=indoor.fogColor; RenderSettings.fogDensity=indoor.fogDensity; DynamicGI.UpdateEnvironment();
                ExistingArtRefinement.CaptureTo(new Vector3(45.55f,1.95f,19),new Vector3(47.4f,1.3f,19.3f),Output+"/Coffee_counter_"+phase+".png");
                ExistingArtRefinement.CaptureTo(new Vector3(46.23f,1.65f,18.72f),new Vector3(47.43f,1.26f,19.3f),Output+"/Espresso_machine_"+phase+".png");
                ExistingArtRefinement.CaptureTo(new Vector3(46.95f,1.45f,19.75f),new Vector3(47.4f,1.08f,20.15f),Output+"/Milk_jug_"+phase+".png");
                if(phase=="saved") ExistingArtRefinement.CaptureTo(new Vector3(47.78f,1.45f,20.55f),new Vector3(47.4f,1.08f,20.15f),Output+"/Milk_jug_handle_saved.png");
            }
            finally
            {
                RenderSettings.ambientSkyColor=sky; RenderSettings.ambientEquatorColor=eq; RenderSettings.ambientGroundColor=ground;
                RenderSettings.reflectionIntensity=reflection; RenderSettings.fogColor=fog; RenderSettings.fogDensity=density;
            }
        }
    }
}
#endif
