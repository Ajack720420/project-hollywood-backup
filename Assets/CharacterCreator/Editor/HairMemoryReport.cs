using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SlopCreator.CharacterCreator;
using UnityEditor;
using UnityEngine;
using UnityEngine.Profiling;
using Object = UnityEngine.Object;

namespace SlopCreator.Characters.Editor
{
    /// <summary>
    /// What a game holds in memory for creator characters (2026-12-04, hair memory pass; work/hair_memory/STATUS.md).
    /// In steps, each followed by a memory line (Unity's own allocations, the graphics driver's, and every loaded mesh, texture,
    /// material and clip grouped by folder, with how many hair / clothing model files they come from): start; the database loaded
    /// the way games load it (<see cref="SlopCharacters.Database"/>: Resources.Load); the mesh hairstyles listed (what
    /// <see cref="SlopNpcs"/> and the creator do); two random NPCs spawned (<see cref="SlopNpcs.Spawn"/>); both destroyed and the
    /// unused assets unloaded (what is left = what caches keep). Then what a PLAYER build loads with the database: in a player,
    /// Resources.Load brings the asset's whole dependency closure in at once, so the closure (AssetDatabase.GetDependencies) is
    /// listed grouped the same way with sizes on disk; and the runtime size of every hair and clothing model, loaded one at a time.
    /// <c>-executeMethod SlopCreator.Characters.Editor.HairMemoryReport.Batch -memOut &lt;report.txt&gt; [-memModels 0]</c>
    /// </summary>
    public static class HairMemoryReport
    {
        const string Root = "Assets/CharacterCreator/";

        public static void Batch()
        {
            int code = 0;
            var sb = new StringBuilder();
            sb.AppendLine($"HairMemoryReport {DateTime.Now:s}");
            try { Run(sb); }
            catch (Exception e)
            {
                sb.AppendLine("FAILED: " + e);
                code = 1;
            }
            var outPath = Arg("-memOut") ?? "../work/hair_memory/report.txt";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath))!);
                File.WriteAllText(outPath, sb.ToString());
            }
            catch (Exception e)
            {
                Debug.LogError("[HairMemory] could not write " + outPath + ": " + e.Message);
                code = 1;
            }
            Debug.Log("[HairMemory]\n" + sb);
            EditorApplication.Exit(code); // without it the batch never quits
        }

        static void Run(StringBuilder sb)
        {
            EditorUtility.UnloadUnusedAssetsImmediate();
            Line(sb, "start");

            var db = SlopCharacters.Database;
            sb.AppendLine($"  database: {(db != null ? AssetDatabase.GetAssetPath(db) : "NONE")}, hair library {(db != null && db.hairLibrary != null ? "yes" : "no")}");
            Line(sb, "database loaded (SlopCharacters.Database = Resources.Load)");
            if (db == null || db.hairLibrary == null) return;

            int listed = 0;
            foreach (var body in new[] { "Male", "Female" })
                listed += db.hairLibrary.entries.Count(e => e.bodyType == body && HasModel(e));
            Line(sb, $"mesh hairstyles listed ({listed} styles, both bodies)");

            var spawned = new List<GameObject>();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            foreach (var (body, seed) in new[] { ("Female", 11), ("Male", 12) })
            {
                var r = SlopNpcs.Random(body, seed);
                var go = SlopCharacters.Spawn(r, new Vector3(spawned.Count, 0, 0), Quaternion.identity);
                if (go == null) continue;
                spawned.Add(go);
                sb.AppendLine($"  NPC {body} seed {seed}: hair {r.hair?.style} {r.hair?.drape}, outfit {(r.outfit != null ? r.outfit.Count : 0)} pieces");
            }
            sb.AppendLine($"  {spawned.Count} spawns, nothing read ahead: {clock.ElapsedMilliseconds} ms (first spawns: one-time warm-ups included)");
            Line(sb, $"{spawned.Count} NPCs spawned (SlopNpcs.Random + SlopCharacters.Spawn)");

            foreach (var go in spawned) Object.DestroyImmediate(go);
            EditorUtility.UnloadUnusedAssetsImmediate();
            Line(sb, "NPCs destroyed, unused assets unloaded (the database still held)");

            // two other people read ahead (SlopCharacters.Preload, 2026-12-04), then spawned: how much of a spawn is loading. In a game the
            // read runs in the background; in the editor it is finished at once here (Finish), so the two times add up
            var ahead = new[] { ("Female", 21), ("Male", 22) }.Select(x => SlopNpcs.Random(x.Item1, x.Item2)).ToList();
            clock.Restart();
            var preload = SlopCharacters.Preload(ahead);
            preload.Finish();
            long readMs = clock.ElapsedMilliseconds;
            clock.Restart();
            spawned.Clear();
            foreach (var r in ahead)
            {
                var go = SlopCharacters.Spawn(r, new Vector3(spawned.Count, 0, 0), Quaternion.identity);
                if (go != null) spawned.Add(go);
                sb.AppendLine($"  NPC {r.bodyType}: hair {r.hair?.style} {r.hair?.drape}, outfit {(r.outfit != null ? r.outfit.Count : 0)} pieces");
            }
            long spawnMs = clock.ElapsedMilliseconds;
            sb.AppendLine($"  read ahead: {preload.Paths.Count} models ({preload.Models.Count} read) in {readMs} ms; then {spawned.Count} spawns in {spawnMs} ms " +
                          $"(loading = {100.0 * readMs / Math.Max(1, readMs + spawnMs):0}% of read + spawn)");
            Line(sb, $"{spawned.Count} more NPCs read ahead (SlopCharacters.Preload) and spawned");
            preload.Release();
            foreach (var go in spawned) Object.DestroyImmediate(go);
            EditorUtility.UnloadUnusedAssetsImmediate();
            Line(sb, "those destroyed too, the preload released, unused assets unloaded");

            SpawnSteps(sb, db);

            Closure(sb, PackageExport.DatabasePath);
            if (Arg("-memModels") != "0")
            {
                Models(sb, "Hair");
                Models(sb, "Clothing");
            }
        }

        /// <summary>Where a spawn's time goes (2026-12-04): two more people, their models read ahead (no loading in these times), and
        /// SlopCharacters.Spawn's steps run one by one in CharacterRecipeApplier.Apply's order, each timed. "first" = nothing of the
        /// person built in this process yet (measurements of new combinations included), "again" = the same person once more (what the
        /// caches keep). Edit mode: only what Spawn itself runs (OnEnable of ExecuteAlways parts included); work a component defers to its
        /// first Update / LateUpdate in a game is not in these numbers.</summary>
        static void SpawnSteps(StringBuilder sb, CharacterDatabase db)
        {
            var people = new[] { ("Female", 31), ("Male", 32) }.Select(x => SlopNpcs.Random(x.Item1, x.Item2)).ToList();
            var preload = SlopCharacters.Preload(people); // also tidies the recipes the way Spawn does
            preload.Finish();
            sb.AppendLine($"[spawn steps (ms; {preload.Paths.Count} models read ahead first, so no loading in these)]");
            foreach (var r in people)
            {
                sb.AppendLine($"  {r.bodyType}: hair {r.hair?.style} {r.hair?.drape}, beard {r.beard?.style}, outfit {(r.outfit != null ? r.outfit.Count : 0)} pieces " +
                              $"({string.Join(", ", (r.outfit ?? new List<OutfitSetting>()).Select(o => o.id))}), decals {(r.decals != null ? r.decals.Count : 0)}");
                for (int pass = 0; pass < 2; pass++)
                {
                    var steps = new List<(string name, long ms)>();
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    void Step(string name)
                    {
                        steps.Add((name, clock.ElapsedMilliseconds));
                        clock.Restart();
                    }
                    var go = Object.Instantiate(db.PrefabFor(r.bodyType), new Vector3(4, 0, 0), Quaternion.identity);
                    if (!go.TryGetComponent<CharacterBlendshapes>(out _)) go.AddComponent<CharacterBlendshapes>();
                    Step("instantiate");
                    var hairStyle = CharacterRecipeApplier.ApplyHairStyle(go, r, db.hairLibrary); Step("hair");
                    CharacterRecipeApplier.ApplyBeardStyle(go, r, db.hairLibrary); Step("beard");
                    CharacterRecipeApplier.ApplyPersonalFace(go, r); Step("personal face");
                    CharacterRecipeApplier.ApplyShapes(go, r); Step("shapes");
                    CharacterRecipeApplier.ApplyHeight(go, r); Step("height");
                    CharacterRecipeApplier.ApplyLook(go, r, hairStyle); Step("look");
                    CharacterRecipeApplier.ApplyDecals(go, r); Step("decals");
                    CharacterRecipeApplier.ApplyOutfit(go, r); Step("outfit");
                    CharacterRecipeApplier.ApplyStyle(go, r); Step("style");
                    CharacterRecipeApplier.ApplyHairStrands(go, r); Step("strands");
                    sb.AppendLine($"    {(pass == 0 ? "first" : "again")}: {steps.Sum(s => s.ms)} ms = " +
                                  string.Join(", ", steps.Select(s => $"{s.name} {s.ms}")));
                    if (go.TryGetComponent<CharacterOutfit>(out var outfit) && outfit.LastApplySteps.Count > 0)
                        sb.AppendLine("      outfit: " + string.Join(", ", outfit.LastApplySteps.Select(s => $"{s.step} {s.ms}")));
                    Object.DestroyImmediate(go);
                }
            }
            preload.Release();
            EditorUtility.UnloadUnusedAssetsImmediate();
        }

        /// <summary>The library's own test for "this style has a model" (no load where the library can tell without one).</summary>
        static bool HasModel(HairLibrary.Entry e) => e.HasModel;

        // ---------- memory lines ----------

        static void Line(StringBuilder sb, string label)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            var groups = new Dictionary<string, (long bytes, int n)>();
            var hairFiles = new HashSet<string>();
            var clothFiles = new HashSet<string>();
            void Add(Object o)
            {
                if (o == null) return;
                long s = Profiler.GetRuntimeMemorySizeLong(o);
                var g = GroupOf(o, out var path);
                groups.TryGetValue(g, out var v);
                groups[g] = (v.bytes + s, v.n + 1);
                if (o is Mesh && path != null && path.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase))
                {
                    if (path.Contains("/Hair/")) hairFiles.Add(path);
                    else if (path.Contains("/Clothing/")) clothFiles.Add(path);
                }
            }
            foreach (var o in Resources.FindObjectsOfTypeAll<Mesh>()) Add(o);
            foreach (var o in Resources.FindObjectsOfTypeAll<Texture>()) Add(o);
            foreach (var o in Resources.FindObjectsOfTypeAll<Material>()) Add(o);
            foreach (var o in Resources.FindObjectsOfTypeAll<AnimationClip>()) Add(o);
            long total = groups.Values.Sum(v => v.bytes);
            var p = System.Diagnostics.Process.GetCurrentProcess();
            p.Refresh();
            sb.AppendLine($"[{label}]");
            sb.AppendLine($"  unity allocated {GB(Profiler.GetTotalAllocatedMemoryLong())} (reserved {GB(Profiler.GetTotalReservedMemoryLong())}), " +
                          $"mono {GB(Profiler.GetMonoUsedSizeLong())}, graphics driver {GB(Profiler.GetAllocatedMemoryForGraphicsDriver())}, " +
                          $"process working set {GB(p.WorkingSet64)}");
            sb.AppendLine($"  loaded meshes + textures + materials + clips: {GB(total)}; hair model files {hairFiles.Count}, clothing model files {clothFiles.Count}");
            foreach (var kv in groups.OrderByDescending(kv => kv.Value.bytes).Take(14))
                sb.AppendLine($"    {GB(kv.Value.bytes),9}  {kv.Value.n,5}  {kv.Key}");
            // meshes made at runtime (character copies, caches): by name, to tell what is still held
            var made = Resources.FindObjectsOfTypeAll<Mesh>().Where(m => m != null && !EditorUtility.IsPersistent(m))
                .Select(m => (bytes: Profiler.GetRuntimeMemorySizeLong(m), m.name)).OrderByDescending(x => x.bytes).Take(6).ToList();
            if (made.Count > 0)
                sb.AppendLine("  runtime meshes: " + string.Join(", ", made.Select(x => $"'{x.name}' {GB(x.bytes)}")));
            Debug.Log($"[HairMemory] {label}: unity {GB(Profiler.GetTotalAllocatedMemoryLong())}, loaded {GB(total)}, hair files {hairFiles.Count}, clothing files {clothFiles.Count}");
        }

        static string GroupOf(Object o, out string path)
        {
            path = null;
            if (!EditorUtility.IsPersistent(o)) return "(made at runtime: " + o.GetType().Name + ")";
            path = AssetDatabase.GetAssetPath(o);
            return GroupOfPath(path);
        }

        static string GroupOfPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return "(built-in)";
            if (!path.StartsWith(Root, StringComparison.Ordinal)) return path.StartsWith("Packages/") ? "(packages)" : "(other: " + path.Split('/').Take(2).Last() + ")";
            var parts = path.Substring(Root.Length).Split('/');
            int keep = parts[0] == "Characters" ? 3 : 2;
            return string.Join("/", parts.Take(Math.Min(keep, Math.Max(1, parts.Length - 1))));
        }

        // ---------- what a player build loads with the database ----------

        static void Closure(StringBuilder sb, string rootAsset)
        {
            var deps = AssetDatabase.GetDependencies(rootAsset, true);
            long Size(string path)
            {
                try { return new FileInfo(path).Length; }
                catch { return 0; }
            }
            var groups = deps.GroupBy(GroupOfPath)
                .Select(g => (group: g.Key, n: g.Count(), bytes: g.Sum(Size)))
                .OrderByDescending(x => x.bytes).ToList();
            int hair = deps.Count(d => d.Contains("/Hair/") && d.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase));
            int cloth = deps.Count(d => d.Contains("/Clothing/") && d.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase));
            sb.AppendLine($"[player build: everything Resources.Load(\"{CharacterDatabase.ResourceName}\") loads at once]");
            sb.AppendLine($"  {deps.Length} files, {GB(groups.Sum(g => g.bytes))} on disk; hair models {hair}, clothing models {cloth}");
            foreach (var g in groups.Take(16))
                sb.AppendLine($"    {GB(g.bytes),9}  {g.n,5}  {g.group}");
        }

        /// <summary>Every model of a kind (Characters/&lt;Body&gt;/&lt;kind&gt;/*.fbx) loaded one at a time: what they take in memory
        /// once loaded (meshes; textures and materials are shared and counted in the memory lines).</summary>
        static void Models(StringBuilder sb, string kind)
        {
            var rows = new List<(string path, long bytes, int verts, int shapes, bool readable)>();
            int looked = 0;
            foreach (var body in new[] { "Male", "Female" })
            {
                var dir = Root + "Characters/" + body + "/" + kind;
                if (!AssetDatabase.IsValidFolder(dir)) continue;
                foreach (var path in AssetDatabase.FindAssets("t:Model", new[] { dir }).Select(AssetDatabase.GUIDToAssetPath).Distinct())
                {
                    long bytes = 0;
                    int verts = 0, shapes = 0;
                    bool readable = true;
                    foreach (var m in AssetDatabase.LoadAllAssetsAtPath(path).OfType<Mesh>())
                    {
                        bytes += Profiler.GetRuntimeMemorySizeLong(m);
                        verts += m.vertexCount;
                        shapes = Math.Max(shapes, m.blendShapeCount);
                        readable &= m.isReadable;
                    }
                    rows.Add((path, bytes, verts, shapes, readable));
                    if (++looked % 8 == 0) EditorUtility.UnloadUnusedAssetsImmediate();
                }
            }
            EditorUtility.UnloadUnusedAssetsImmediate();
            sb.AppendLine($"[{kind} models, loaded one at a time: {rows.Count} files, meshes {GB(rows.Sum(r => r.bytes))} in memory " +
                          $"({rows.Count(r => r.readable)} readable: a player keeps their CPU copy as well as the GPU's)]");
            foreach (var body in new[] { "Male", "Female" })
            {
                var mine = rows.Where(r => r.path.Contains("/" + body + "/")).ToList();
                if (mine.Count > 0)
                    sb.AppendLine($"  {body}: {mine.Count} files, {GB(mine.Sum(r => r.bytes))}, median {GB(Median(mine.Select(r => r.bytes)))}");
            }
            foreach (var r in rows.OrderByDescending(r => r.bytes).Take(8))
                sb.AppendLine($"    {GB(r.bytes),9}  {r.verts,7} verts  {r.shapes,3} shapes  {r.path.Substring(Root.Length)}");
        }

        static long Median(IEnumerable<long> xs)
        {
            var a = xs.OrderBy(x => x).ToList();
            return a.Count == 0 ? 0 : a[a.Count / 2];
        }

        static string GB(long b) => b >= 1L << 30 ? $"{b / (double)(1L << 30):0.00} GB" : $"{b / (double)(1L << 20):0.0} MB";

        static string Arg(string name)
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }
    }
}
