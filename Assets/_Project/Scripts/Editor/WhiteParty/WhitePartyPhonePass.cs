#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.WhiteParty
{
    // 2026-10-30, phone cost (render only). The object and building passes (roots 15 and 16) emit one mesh per prop kind and
    // material, and many of those span the map (the subway's rivets run 133 m, the street fixture collars 138 m): every view
    // drew all of them, and each one within reach of the moon's 24 m shadows went into both cascades whole. Run at the end of
    // both passes (so the level builder and their verify entry points run it too), this pass:
    //  1. re-cuts their static pieces into one mesh per 24 m cell, material and shadow mode, in a "Phone cells" group of the
    //     same root. A connected part goes to the cell its centre is in. The originals are removed: re-running the root's pass
    //     brings them back, and runs this again.
    //  2. puts the small parts (bolts, rivets, clips, dentils: connected parts under 25 cm) in meshes of their own whose
    //     LODGroup drops them where the nearest of them would be 2-3 px tall on a phone (Medium); parts under 8 cm cast no
    //     shadow. Pieces that only read as a mass of small parts (leaves, needles, balloons, snow) are left whole.
    //  3. switches off shadows for anything below the street with the deck over it: the moon can't reach it.
    //  4. gives parked cars and other heavy imported props (8k+ triangles) Unity's Mesh LODs, on copies of their meshes;
    //  5. switches off shadows for static pieces wholly in other casters' moon shadow (WhitePartyPhonePass.Moonlight.cs).
    // Gameplay is untouched: no colliders, network objects, scripts or checkpoints change (GameplaySignature checks it).
    // Batch: -executeMethod ProjectHollywood.Editor.WhiteParty.WhitePartyPhonePass.ApplyAndVerify
    public static partial class WhitePartyPhonePass
    {
        public const string Output = "Recordings/WhiteParty_PhonePass_2026-10-30";
        public const string CellsGroup = "Phone cells";
        const string Assets = WhitePartyBuilder.AssetRoot + "/PhonePass";
        const float Cell = 24f, Tiny = .08f, Small = .25f;
        // Screen-relative heights for an LODGroup of size 1 m at Medium's LOD bias (0.7) and the 60-degree camera: tiny parts go
        // beyond ~40 m, small ones beyond ~75 m (57 and 107 m at High). The nearest part of a 24 m cell is then 2-3 px tall.
        const float TinyCull = .7f / (2 * 40 * .57735f), SmallCull = .7f / (2 * 75 * .57735f);
        const int HeavyProp = 8000;
        // Word stems (of a piece's or its material's name) for things that only read as a mass of small parts.
        static readonly string[] Massed = { "leaf", "leaves", "needle", "hedge", "topiar", "boxwood", "evergreen", "growth", "ivy", "wreath", "garland",
            "balloon", "snow", "drift", "flower", "bough", "branch", "tinsel", "moss", "berr", "petal", "tree", "bush", "shrub", "confetti", "foliage",
            "pine", "spruce", "plant", "grass", "garnish" };
        static readonly List<string> report = new List<string>();

        [MenuItem("ProjectHollywood/White Party/Cut phone cost and verify")]
        public static void ApplyAndVerify()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Directory.CreateDirectory(Output);
            var scene = EditorSceneManager.OpenScene(WhitePartyBuilder.ScenePath, OpenSceneMode.Single);
            string backup = Output + "/WhiteParty.before.unity";
            if (!File.Exists(backup)) File.Copy(WhitePartyBuilder.ScenePath, backup);
            var lines = new List<string> { $"== {DateTime.Now:yyyy-MM-dd HH:mm}", "before: " + Totals() };
            string before = WhitePartyBuildingPolish.GameplaySignature();
            if (Done(WhitePartyVisualPolish.RootName) || Done(WhitePartyBuildingPolish.RootName))
            {
                // Already cut: the originals are only in the passes that made them. Each runs this pass at its end.
                WhitePartyVisualPolish.ApplyToOpenScene();
                WhitePartyBuilder.RebuildSnowCapsForOpenScene();
                WhitePartyBuildingPolish.ApplyToOpenScene();
            }
            else ApplyToOpenScene();
            lines.AddRange(report);
            string first = Totals();
            ApplyToOpenScene();
            if (Totals() != first) throw new InvalidOperationException("Phone pass is not repeatable: " + first + " then " + Totals());
            if (before != WhitePartyBuildingPolish.GameplaySignature()) throw new InvalidOperationException("Phone pass changed gameplay identity.");
            lines.Add("after: " + first);
            lines.Add("PASS: a second application changes nothing; gameplay signature unchanged: " + before);
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
            int failures = WhitePartyValidation.Run();
            File.Copy(WhitePartyBuilder.Output + "/validation.txt", Output + "/validation.txt", true);
            if (failures != 0) throw new InvalidOperationException("White Party validation failures: " + failures);
            lines.Add("PASS: WhitePartyValidation 0 failures.");
            OcclusionCullingBake.BakeWhiteParty();
            EditorSceneManager.OpenScene(WhitePartyBuilder.ScenePath, OpenSceneMode.Single);
            if (before != WhitePartyBuildingPolish.GameplaySignature()) throw new InvalidOperationException("Saving or the occlusion bake changed gameplay identity.");
            lines.Add("PASS: signature survives saving, reopening and the occlusion bake.");
            File.AppendAllLines(Output + "/report.txt", lines);
            Debug.Log("[WhitePartyPhonePass] Complete.\n" + string.Join("\n", lines));
        }

        static bool Done(string rootName) { var root = GameObject.Find(rootName); return root && root.transform.Find(CellsGroup); }

        // Enabled mesh renderers, their draws (submeshes) and triangles, shadow casters, LOD groups: the scene as a phone sees it.
        static string Totals()
        {
            var rs = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None).Where(r => r.enabled && r.gameObject.activeInHierarchy && r.TryGetComponent<MeshFilter>(out var f) && f.sharedMesh).ToList();
            long tris = 0; int draws = 0, casters = 0;
            foreach (var r in rs)
            {
                var m = r.GetComponent<MeshFilter>().sharedMesh; int n = Mathf.Min(m.subMeshCount, r.sharedMaterials.Length); draws += n;
                for (int s = 0; s < n; s++) tris += m.GetIndexCount(s) / 3;
                if (r.shadowCastingMode != ShadowCastingMode.Off) casters++;
            }
            return $"{rs.Count} renderers, {draws} draws, {tris:N0} triangles (all LOD levels), {casters} shadow casters, {Object.FindObjectsByType<LODGroup>(FindObjectsSortMode.None).Length} LOD groups";
        }

        public static void ApplyToOpenScene()
        {
            if (!GameObject.Find("07 Diddy's townhouse")) throw new InvalidOperationException("Open the White Party scene first.");
            Ensure(Assets + "/MeshLods");
            report.Clear(); shadowsOff.Clear();
            RestoreShadows();
            var referenced = ReferencedByScripts();
            foreach (var rootName in new[] { WhitePartyVisualPolish.RootName, WhitePartyBuildingPolish.RootName })
            {
                var root = GameObject.Find(rootName);
                if (!root) continue;
                if (root.transform.Find(CellsGroup)) { report.Add(rootName + ": already in cells."); continue; }
                CutIntoCells(root.transform, referenced);
            }
            UndergroundShadows();
            HeavyPropLods();
            MoonShadowedCasters(referenced);
            RecordShadows();
            Debug.Log("[WhitePartyPhonePass] " + string.Join(" | ", report));
        }

        // Shadows this pass switched off on pieces outside roots 15 and 16 (those roots' cells are rebuilt with them), so the
        // next run starts from the scene as the builders left it: GlobalObjectId, a space and the mode it had, one per line.
        const string ShadowRecord = Assets + "/shadows-off.txt";
        static readonly List<(MeshRenderer r, ShadowCastingMode was)> shadowsOff = new List<(MeshRenderer, ShadowCastingMode)>();

        static void ShadowOff(MeshRenderer r)
        {
            shadowsOff.Add((r, r.shadowCastingMode));
            r.shadowCastingMode = ShadowCastingMode.Off; EditorUtility.SetDirty(r);
        }

        static void RestoreShadows()
        {
            if (!File.Exists(ShadowRecord)) return;
            var lines = File.ReadAllLines(ShadowRecord).Select(l => l.Split(' ')).Where(p => p.Length == 2).ToArray();
            var ids = lines.Select(p => GlobalObjectId.TryParse(p[0], out var id) ? id : default).ToArray();
            var found = new Object[ids.Length];
            GlobalObjectId.GlobalObjectIdentifiersToObjectsSlow(ids, found);
            int restored = 0;
            for (int i = 0; i < found.Length; i++)
                if (found[i] is MeshRenderer r && r.shadowCastingMode == ShadowCastingMode.Off && int.TryParse(lines[i][1], out int mode))
                { r.shadowCastingMode = (ShadowCastingMode)mode; EditorUtility.SetDirty(r); restored++; }
            report.Add($"Shadows restored from the last run: {restored} of {lines.Length}.");
        }

        static void RecordShadows()
        {
            var lines = shadowsOff.Where(x => x.r && x.r.transform.root.name != WhitePartyVisualPolish.RootName && x.r.transform.root.name != WhitePartyBuildingPolish.RootName)
                .Select(x => GlobalObjectId.GetGlobalObjectIdSlow(x.r).ToString() + " " + (int)x.was).ToList();
            File.WriteAllLines(ShadowRecord, lines);
        }

        static void Ensure(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/'); Ensure(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        // Every scene object a script holds a reference to (and its GameObject): runtime code may switch or move it. Materials
        // scripts hold go to heldMaterials (runtime code may recolour them, so they keep their own draws).
        static readonly HashSet<Material> heldMaterials = new HashSet<Material>();
        static HashSet<GameObject> ReferencedByScripts()
        {
            var found = new HashSet<GameObject>(); heldMaterials.Clear();
            foreach (var c in Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (!c) continue;
                var it = new SerializedObject(c).GetIterator();
                while (it.Next(true))
                {
                    if (it.propertyType != SerializedPropertyType.ObjectReference) continue;
                    var o = it.objectReferenceValue;
                    if (o is GameObject g) found.Add(g); else if (o is Component k) found.Add(k.gameObject); else if (o is Material m) heldMaterials.Add(m);
                }
            }
            return found;
        }

        // By word ("Street_fixture_collars" is not a tree): words split at underscores, spaces and camel-case humps.
        static bool IsMassed(string name) =>
            System.Text.RegularExpressions.Regex.Split(name, "(?<=[a-z])(?=[A-Z])|[^A-Za-z]+")
                .Any(word => word.Length > 0 && Massed.Any(stem => word.ToLowerInvariant().StartsWith(stem, StringComparison.Ordinal)));

        // Glowing points (bulbs, signs, lit windows) read at any distance.
        static bool Glows(Material m) => m.IsKeywordEnabled("_EMISSION") && m.HasProperty("_EmissionColor") && m.GetColor("_EmissionColor").maxColorComponent > .01f;

        // ---- 1 and 2: cells and small parts ------------------------------------------------------------------------------

        static readonly string[] TextureSlots = { "_BaseMap", "_BumpMap", "_MetallicGlossMap", "_SpecGlossMap", "_OcclusionMap", "_EmissionMap", "_ParallaxMap", "_DetailAlbedoMap", "_DetailMask", "_DetailNormalMap" };

        // A flat-coloured URP Lit material (no textures, no glow, metallic workflow, opaque): its colour, metallic and
        // smoothness can come from a palette texel instead, so a cell draws all such pieces of one setup in one go.
        static bool Plain(Material m) =>
            m.shader.name == "Universal Render Pipeline/Lit" && m.renderQueue < OcclusionBakeRules.SeeThroughQueue && !heldMaterials.Contains(m)
            && TextureSlots.All(slot => !m.HasProperty(slot) || !m.GetTexture(slot)) && !Glows(m)
            && !m.IsKeywordEnabled("_SPECULAR_SETUP") && !m.IsKeywordEnabled("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A") && !m.IsKeywordEnabled("_ALPHATEST_ON");

        // Everything else that sets how a Lit material shades: plain materials that agree on it can share a palette.
        static string Setup(Material m)
        {
            string F(string p) => m.HasProperty(p) ? m.GetFloat(p).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) : "-";
            return string.Join(" ", m.shaderKeywords.Where(k => k != "_EMISSION" && k != "_NORMALMAP").OrderBy(k => k, StringComparer.Ordinal)) +
                $"|{m.renderQueue}|{F("_Cull")}|{F("_ReceiveShadows")}|{F("_SpecularHighlights")}|{F("_EnvironmentReflections")}|{F("_OcclusionStrength")}|{m.GetShaderPassEnabled("ShadowCaster")}";
        }

        // One palette material per setup: albedo texel = the material's base colour (sRGB, as the colour is), gloss texel =
        // (metallic, 0, 0, smoothness) read through _METALLICSPECGLOSSMAP with _Smoothness 1: Lit then shades as the original
        // did (to 8 bits). Point-sampled, no mipmaps, each vertex on its material's texel centre.
        static Dictionary<Material, (Material palette, Vector2 uv)> Palettes(IEnumerable<Material> plain, string folder, string tag)
        {
            var result = new Dictionary<Material, (Material, Vector2)>();
            int n = 0;
            foreach (var group in plain.Distinct().GroupBy(Setup).OrderBy(g => g.Key, StringComparer.Ordinal))
            {
                var mats = group.OrderBy(m => m.name, StringComparer.Ordinal).ThenBy(m => AssetDatabase.GetAssetPath(m), StringComparer.Ordinal).ToList();
                if (mats.Count < 2) continue;
                int w = 1; while (w * w < mats.Count) w *= 2;
                var albedo = new Texture2D(w, w, TextureFormat.RGBA32, false, false) { name = $"Palette {tag} {n} albedo", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                var gloss = new Texture2D(w, w, TextureFormat.RGBA32, false, true) { name = $"Palette {tag} {n} metallic smoothness", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                var palette = new Material(mats[0]) { name = $"Palette {tag} {n}" };
                for (int i = 0; i < mats.Count; i++)
                {
                    int x = i % w, y = i / w; var c = mats[i].GetColor("_BaseColor"); c.a = 1f;
                    albedo.SetPixel(x, y, c);
                    gloss.SetPixel(x, y, new Color(mats[i].GetFloat("_Metallic"), 0f, 0f, mats[i].GetFloat("_Smoothness")));
                    result[mats[i]] = (palette, new Vector2((x + .5f) / w, (y + .5f) / w));
                }
                albedo.Apply(false, false); gloss.Apply(false, false);
                AssetDatabase.CreateAsset(albedo, $"{folder}/Palette_{n}_albedo.asset");
                AssetDatabase.CreateAsset(gloss, $"{folder}/Palette_{n}_gloss.asset");
                palette.SetColor("_BaseColor", Color.white); palette.SetTexture("_BaseMap", albedo); palette.SetTextureScale("_BaseMap", Vector2.one); palette.SetTextureOffset("_BaseMap", Vector2.zero);
                palette.SetTexture("_MetallicGlossMap", gloss); palette.EnableKeyword("_METALLICSPECGLOSSMAP");
                palette.SetFloat("_Smoothness", 1f); palette.SetFloat("_Metallic", 1f);
                AssetDatabase.CreateAsset(palette, $"{folder}/Palette_{n}.mat");
                n++;
            }
            return result;
        }

        sealed class Part { public MeshRenderer r; public Mesh m; public int sub; public List<int> tris = new List<int>(); }

        static void CutIntoCells(Transform root, HashSet<GameObject> referenced)
        {
            string tag = root.name.Substring(0, 2);
            string folder = Assets + "/Cells" + tag;
            var lodMembers = new HashSet<Renderer>();
            foreach (var g in root.GetComponentsInChildren<LODGroup>(true)) foreach (var lod in g.GetLODs()) foreach (var r in lod.renderers) if (r) lodMembers.Add(r);
            var pieces = new List<MeshRenderer>(); var why = new Dictionary<string, int>();
            void Skip(string reason) => why[reason] = why.TryGetValue(reason, out var n) ? n + 1 : 1;
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(false))
            {
                if (!r.enabled) { Skip("disabled"); continue; }
                if (!r.TryGetComponent<MeshFilter>(out var f) || !f.sharedMesh) { Skip("no mesh"); continue; }
                if (r.GetComponent<TextMesh>()) { Skip("text"); continue; }
                if (GameObjectUtility.GetStaticEditorFlags(r.gameObject) == 0) { Skip("moving"); continue; }
                if (lodMembers.Contains(r)) { Skip("LOD group"); continue; }
                if (r.sharedMaterials.Length == 0 || r.sharedMaterials.Any(m => !m)) { Skip("no material"); continue; }
                if (r.GetComponents<Component>().Any(c => !(c is Transform || c is MeshFilter || c is MeshRenderer))) { Skip("other components"); continue; }
                bool held = false;
                for (var t = r.transform; t && t != root; t = t.parent)
                    if (referenced.Contains(t.gameObject) || t.GetComponents<Component>().Any(c => c is MonoBehaviour || c is Animator || c is Animation || c is Rigidbody || c is Collider || c is ParticleSystem))
                    { held = true; break; }
                if (held) { Skip("held by a script or moving parent"); continue; }
                pieces.Add(r);
            }

            // Fresh assets: one mesh file per cell, the palettes.
            if (AssetDatabase.IsValidFolder(folder))
            {
                var stale = Directory.GetFiles(folder).Where(f => f.EndsWith(".asset") || f.EndsWith(".mat")).Select(f => f.Replace('\\', '/')).ToArray();
                if (stale.Length > 0) AssetDatabase.DeleteAssets(stale, new List<string>());
            }
            Ensure(folder);
            var palettes = Palettes(pieces.SelectMany(r => r.sharedMaterials).Where(Plain), folder, tag);

            // (cell, material, shadow mode, receive, layer, class, see-through owner) -> parts
            var buckets = new Dictionary<(Vector3Int, Material, ShadowCastingMode, bool, int, int, MeshRenderer), List<Part>>();
            long inTris = 0; int inDraws = 0; var classTris = new long[3];
            foreach (var r in pieces)
            {
                var mesh = r.GetComponent<MeshFilter>().sharedMesh; var mats = r.sharedMaterials;
                var world = r.localToWorldMatrix; var verts = mesh.vertices;
                var wv = new Vector3[verts.Length]; for (int i = 0; i < verts.Length; i++) wv[i] = world.MultiplyPoint3x4(verts[i]);
                for (int s = 0; s < Mathf.Min(mesh.subMeshCount, mats.Length); s++)
                {
                    var mat = mats[s]; var idx = mesh.GetTriangles(s); inDraws++; inTris += idx.Length / 3;
                    bool seeThrough = OcclusionBakeRules.SeeThrough(mat.renderQueue);
                    bool massed = seeThrough || Glows(mat) || r.shadowCastingMode == ShadowCastingMode.ShadowsOnly || IsMassed(r.name) || IsMassed(mat.name);
                    var comp = Components(wv, idx, out var lo, out var hi);
                    var parts = new Dictionary<(Vector3Int, int), Part>();
                    for (int t = 0; t < idx.Length / 3; t++)
                    {
                        int c = comp[t]; var size = hi[c] - lo[c]; float extent = Mathf.Max(size.x, Mathf.Max(size.y, size.z));
                        int cls = massed ? 0 : extent < Tiny ? 2 : extent < Small ? 1 : 0;
                        // A part longer than a cell (a platform strip, a rail run) is cut along with it, triangle by triangle.
                        var centre = extent > Cell ? (wv[idx[t * 3]] + wv[idx[t * 3 + 1]] + wv[idx[t * 3 + 2]]) / 3f : (lo[c] + hi[c]) * .5f;
                        var cell = new Vector3Int(Mathf.FloorToInt(centre.x / Cell), Mathf.FloorToInt(centre.y / Cell), Mathf.FloorToInt(centre.z / Cell));
                        if (!parts.TryGetValue((cell, cls), out var part))
                        {
                            parts[(cell, cls)] = part = new Part { r = r, m = mesh, sub = s };
                            var cast = cls == 2 ? ShadowCastingMode.Off : r.shadowCastingMode;
                            var drawn = palettes.TryGetValue(mat, out var entry) ? entry.palette : mat;
                            var key = (cell, drawn, cast, r.receiveShadows, r.gameObject.layer, cls, seeThrough ? r : null);
                            if (!buckets.TryGetValue(key, out var list)) buckets[key] = list = new List<Part>();
                            list.Add(part);
                        }
                        part.tris.Add(idx[t * 3]); part.tris.Add(idx[t * 3 + 1]); part.tris.Add(idx[t * 3 + 2]);
                        classTris[cls]++;
                    }
                }
            }

            var group = new GameObject(CellsGroup).transform; group.SetParent(root, false);
            var byCell = new Dictionary<Vector3Int, List<Mesh>>();
            var made = new int[3]; long outVerts = 0;
            foreach (var kv in buckets.OrderBy(k => k.Key.Item1.x).ThenBy(k => k.Key.Item1.y).ThenBy(k => k.Key.Item1.z).ThenBy(k => k.Key.Item2.name, StringComparer.Ordinal).ThenBy(k => k.Key.Item6))
            {
                var (cell, material, cast, receive, layer, cls, _) = kv.Key;
                var origin = new Vector3((cell.x + .5f) * Cell, cell.y * Cell, (cell.z + .5f) * Cell);
                string label = $"{cell.x},{cell.y},{cell.z} {material.name}{(cls == 2 ? " tiny parts" : cls == 1 ? " small parts" : "")}";
                var mesh = Combine(kv.Value, origin, "Phone cell " + label, NeedsTangents(material), palettes);
                if (mesh == null) continue;
                var go = new GameObject("Cell " + label); go.transform.SetParent(group, false); go.transform.position = origin; go.layer = layer;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = material; mr.shadowCastingMode = cast; mr.receiveShadows = receive;
                var first = kv.Value[0].r; mr.lightProbeUsage = first.lightProbeUsage; mr.reflectionProbeUsage = first.reflectionProbeUsage;
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
                if (cls > 0)
                {
                    var lod = go.AddComponent<LODGroup>();
                    lod.SetLODs(new[] { new LOD(cls == 2 ? TinyCull : SmallCull, new Renderer[] { mr }) });
                    lod.fadeMode = LODFadeMode.None; lod.localReferencePoint = mesh.bounds.center; lod.size = 1f;
                }
                if (!byCell.TryGetValue(cell, out var list)) byCell[cell] = list = new List<Mesh>();
                list.Add(mesh); made[cls]++; outVerts += mesh.vertexCount;
            }
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var kv in byCell)
                {
                    string path = $"{folder}/Cell_{kv.Key.x}_{kv.Key.y}_{kv.Key.z}.asset";
                    foreach (var m in kv.Value) MeshUtility.SetMeshCompression(m, ModelImporterMeshCompression.Low);
                    AssetDatabase.CreateAsset(kv.Value[0], path);
                    for (int i = 1; i < kv.Value.Count; i++) AssetDatabase.AddObjectToAsset(kv.Value[i], path);
                }
            }
            finally { AssetDatabase.StopAssetEditing(); }
            // Only ever drawn: no CPU-side copy in the player.
            foreach (var m in byCell.Values.SelectMany(v => v)) { var so = new SerializedObject(m); so.FindProperty("m_IsReadable").boolValue = false; so.ApplyModifiedPropertiesWithoutUndo(); }

            foreach (var r in pieces)
            {
                var go = r.gameObject; var f = r.GetComponent<MeshFilter>();
                Object.DestroyImmediate(r); Object.DestroyImmediate(f);
                for (var t = go.transform; t && t != root; )
                {
                    var parent = t.parent;
                    if (t.childCount > 0 || t.GetComponents<Component>().Length > 1 || referenced.Contains(t.gameObject)) break;
                    Object.DestroyImmediate(t.gameObject); t = parent;
                }
            }
            report.Add($"{root.name}: {pieces.Count} static renderers ({inDraws} draws, {inTris:N0} triangles) cut into {made.Sum()} renderers in {byCell.Count} cells " +
                $"({made[0]} whole, {made[1]} small-part, {made[2]} tiny-part; triangles {classTris[0]:N0} / {classTris[1]:N0} / {classTris[2]:N0}; {outVerts:N0} vertices; " +
                $"{palettes.Count} flat-coloured materials drawn through {palettes.Values.Select(v => v.palette).Distinct().Count()} palettes). " +
                "Left as they were: " + (why.Count == 0 ? "none" : string.Join(", ", why.Select(k => $"{k.Key} {k.Value}"))));
        }

        // Connected parts of a submesh (positions welded to 0.5 mm, so hard-edged boxes stay one part): per-triangle part
        // ids, with each part's world bounds.
        static int[] Components(Vector3[] wv, int[] idx, out Vector3[] lo, out Vector3[] hi)
        {
            var weld = new Dictionary<Vector3Int, int>(); var vid = new int[wv.Length];
            for (int i = 0; i < wv.Length; i++)
            {
                var k = new Vector3Int(Mathf.RoundToInt(wv[i].x * 2000), Mathf.RoundToInt(wv[i].y * 2000), Mathf.RoundToInt(wv[i].z * 2000));
                if (!weld.TryGetValue(k, out int w)) weld[k] = w = weld.Count;
                vid[i] = w;
            }
            var parent = new int[weld.Count]; for (int i = 0; i < parent.Length; i++) parent[i] = i;
            int Find(int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
            for (int t = 0; t + 2 < idx.Length; t += 3)
            {
                int a = Find(vid[idx[t]]), b = Find(vid[idx[t + 1]]), c = Find(vid[idx[t + 2]]);
                parent[b] = a; parent[Find(c)] = a;
            }
            var ids = new Dictionary<int, int>(); var tri = new int[idx.Length / 3];
            var los = new List<Vector3>(); var his = new List<Vector3>();
            for (int t = 0; t < tri.Length; t++)
            {
                int rootId = Find(vid[idx[t * 3]]);
                if (!ids.TryGetValue(rootId, out int id)) { ids[rootId] = id = los.Count; los.Add(Vector3.positiveInfinity); his.Add(Vector3.negativeInfinity); }
                tri[t] = id;
                for (int j = 0; j < 3; j++) { var p = wv[idx[t * 3 + j]]; los[id] = Vector3.Min(los[id], p); his[id] = Vector3.Max(his[id], p); }
            }
            lo = los.ToArray(); hi = his.ToArray();
            return tri;
        }

        // URP Lit and Simple Lit read tangents only for a normal map (or Lit's parallax); other shaders keep them.
        static bool NeedsTangents(Material material)
        {
            if (!material.shader.name.StartsWith("Universal Render Pipeline/")) return true;
            return material.IsKeywordEnabled("_NORMALMAP") || material.IsKeywordEnabled("_PARALLAXMAP") ||
                (material.HasProperty("_BumpMap") && material.GetTexture("_BumpMap"));
        }

        // The parts' triangles moved into the cell's frame (positions, normals, tangents if the material uses them, first UVs or
        // the palette texel, colours).
        static Mesh Combine(List<Part> parts, Vector3 origin, string name, bool tangents, Dictionary<Material, (Material palette, Vector2 uv)> palettes)
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var t = new List<Vector4>(); var uv = new List<Vector2>(); var col = new List<Color32>();
            var tris = new List<int>();
            bool anyColour = parts.Any(p => p.m.colors32.Length > 0);
            var cache = new Dictionary<Mesh, (Vector3[] v, Vector3[] n, Vector4[] t, Vector2[] uv, Color32[] c)>();
            foreach (var p in parts)
            {
                if (!cache.TryGetValue(p.m, out var d)) cache[p.m] = d = (p.m.vertices, p.m.normals, p.m.tangents, p.m.uv, p.m.colors32);
                var matrix = Matrix4x4.Translate(-origin) * p.r.localToWorldMatrix;
                bool onPalette = palettes.TryGetValue(p.r.sharedMaterials[p.sub], out var texel);
                bool flip = matrix.determinant < 0f;
                var normalMatrix = matrix.inverse.transpose;
                var remap = new Dictionary<int, int>();
                int Map(int i)
                {
                    if (remap.TryGetValue(i, out int o)) return o;
                    o = v.Count; remap[i] = o;
                    v.Add(matrix.MultiplyPoint3x4(d.v[i]));
                    n.Add(d.n.Length > i ? normalMatrix.MultiplyVector(d.n[i]).normalized : Vector3.up);
                    if (tangents && d.t.Length > i) { var tw = matrix.MultiplyVector(d.t[i]).normalized; t.Add(new Vector4(tw.x, tw.y, tw.z, d.t[i].w * (flip ? -1f : 1f))); }
                    else if (tangents) t.Add(new Vector4(1, 0, 0, 1));
                    uv.Add(onPalette ? texel.uv : d.uv.Length > i ? d.uv[i] : Vector2.zero);
                    if (anyColour) col.Add(d.c.Length > i ? d.c[i] : new Color32(255, 255, 255, 255));
                    return o;
                }
                for (int i = 0; i + 2 < p.tris.Count; i += 3)
                {
                    int a = Map(p.tris[i]), b = Map(p.tris[i + 1]), c = Map(p.tris[i + 2]);
                    if (flip) { tris.Add(a); tris.Add(c); tris.Add(b); } else { tris.Add(a); tris.Add(b); tris.Add(c); }
                }
            }
            if (tris.Count == 0) return null;
            var mesh = new Mesh { name = name, indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv);
            if (tangents) mesh.SetTangents(t);
            if (anyColour) mesh.SetColors(col);
            mesh.SetTriangles(tris, 0); mesh.RecalculateBounds();
            return mesh;
        }

        // ---- 3: nothing the moon can't reach casts a shadow ---------------------------------------------------------------

        static void UndergroundShadows()
        {
            Physics.SyncTransforms();
            int count = 0; long tris = 0;
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                if (r.shadowCastingMode != ShadowCastingMode.On && r.shadowCastingMode != ShadowCastingMode.TwoSided) continue;
                var b = r.bounds;
                if (b.max.y > -.4f || !Covered(b)) continue;
                ShadowOff(r);
                count++;
                if (r.TryGetComponent<MeshFilter>(out var f) && f.sharedMesh) for (int s = 0; s < f.sharedMesh.subMeshCount; s++) tris += f.sharedMesh.GetIndexCount(s) / 3;
            }
            report.Add($"Below the street and under the deck: {count} renderers ({tris:N0} triangles) no longer cast moon shadows.");
        }

        // The deck (or anything solid) over the middle and all four corners of the box's top.
        static bool Covered(Bounds b)
        {
            foreach (var (u, w) in new[] { (.5f, .5f), (.1f, .1f), (.9f, .1f), (.1f, .9f), (.9f, .9f) })
            {
                var p = new Vector3(Mathf.Lerp(b.min.x, b.max.x, u), b.max.y + .05f, Mathf.Lerp(b.min.z, b.max.z, w));
                if (!Physics.Raycast(p, Vector3.up, 80f, ~0, QueryTriggerInteraction.Ignore)) return false;
            }
            return true;
        }

        // ---- 4: Mesh LODs on heavy imported props -------------------------------------------------------------------------

        static void HeavyPropLods()
        {
            var lodMembers = new HashSet<Renderer>();
            foreach (var g in Object.FindObjectsByType<LODGroup>(FindObjectsSortMode.None)) foreach (var lod in g.GetLODs()) foreach (var r in lod.renderers) if (r) lodMembers.Add(r);
            var made = new Dictionary<Mesh, Mesh>(); int swapped = 0, failed = 0; long tris = 0;
            var notes = new List<string>();
            foreach (var f in Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
            {
                var mesh = f.sharedMesh;
                if (!mesh || !f.TryGetComponent<MeshRenderer>(out var r) || lodMembers.Contains(r)) continue;
                string path = AssetDatabase.GetAssetPath(mesh);
                if (path.StartsWith(Assets + "/MeshLods/", StringComparison.Ordinal)) { swapped++; continue; }
                string ext = Path.GetExtension(path).ToLowerInvariant();
                if (ext != ".glb" && ext != ".gltf" && ext != ".fbx" && ext != ".obj") continue;
                long n = 0; for (int s = 0; s < mesh.subMeshCount; s++) n += mesh.GetIndexCount(s) / 3;
                if (n < HeavyProp) continue;
                if (!made.TryGetValue(mesh, out var copy))
                {
                    string target = $"{Assets}/MeshLods/{Path.GetFileNameWithoutExtension(path)}_{Sanitize(mesh.name)}.asset";
                    copy = AssetDatabase.LoadAssetAtPath<Mesh>(target);
                    if (!copy || copy.lodCount < 2)
                    {
                        try
                        {
                            var fresh = Object.Instantiate(mesh); fresh.name = mesh.name + " (Mesh LODs)";
                            MeshLodUtility.GenerateMeshLods(fresh, -1);
                            if (fresh.lodCount < 2) throw new InvalidOperationException("no LOD levels generated");
                            if (copy) AssetDatabase.DeleteAsset(target);
                            AssetDatabase.CreateAsset(fresh, target); copy = fresh;
                            var so = new SerializedObject(copy); so.FindProperty("m_IsReadable").boolValue = false; so.ApplyModifiedPropertiesWithoutUndo();
                            notes.Add($"{Path.GetFileName(path)}/{mesh.name}: {n:N0} triangles, {copy.lodCount} levels");
                        }
                        catch (Exception e) { failed++; notes.Add($"{Path.GetFileName(path)}/{mesh.name}: FAILED {e.Message}"); copy = null; }
                    }
                    made[mesh] = copy;
                }
                if (!copy) continue;
                f.sharedMesh = copy; EditorUtility.SetDirty(f);
                if (PrefabUtility.IsPartOfPrefabInstance(f)) PrefabUtility.RecordPrefabInstancePropertyModifications(f);
                swapped++; tris += n;
            }
            report.Add($"Mesh LODs: {swapped} heavy imported props ({tris:N0} triangles at full detail) draw from LOD'd copies; {failed} failed. " + string.Join("; ", notes));
        }

        static string Sanitize(string s) => new string(s.Select(c => char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : '_').ToArray());
    }
}
#endif
