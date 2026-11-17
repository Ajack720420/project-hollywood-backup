#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.ExteriorFinish
{
    /// <summary>
    /// 2026-11-16 exterior finish: house exteriors that read as built, aged and grounded, for the same draw calls.
    /// For each map it bakes into the vertex colours of the houses' outside surfaces how open each point is to the sky
    /// and the air round it (ambient occlusion), where rain runs off a ledge onto it, where rain splashes grime up from
    /// the ground, and how tight a corner it sits in. Exterior Lit (URP Lit plus three reads of a 256 px noise sheet)
    /// turns that into contact shadow, run-off streaks, splash grime, corner dirt and, on the damp maps, growth and a damp
    /// sheen. Meshes are refined only where a gradient needs vertices (Refine). Render only: colliders, lights and
    /// gameplay are untouched (checked before saving), and the originals are recorded so a re-run, or RestoreAll, puts
    /// them back first.
    ///   Batch: -executeMethod ProjectHollywood.Editor.ExteriorFinish.ExteriorFinishBaker.Run   (env EF_MAPS=FreakwoodHills,WhiteParty limits it)
    ///          -executeMethod ProjectHollywood.Editor.ExteriorFinish.ExteriorFinishBaker.RestoreAll
    /// Re-run it after anything that rebuilds what it baked: a map's builder, the White Party phone pass.
    /// </summary>
    public static partial class ExteriorFinishBaker
    {
        public const string Folder = "Assets/_Project/ExteriorFinish";
        public const string ShaderName = "Universal Render Pipeline/Project Hollywood/Exterior Lit";
        public const string NoisePath = Folder + "/Textures/ExteriorFinishNoise.png";
        const float Cell = .25f;
        // Voxels (25 cm): an opening under about a metre is closed; the flood reaches 2 m back into reveals, niches and
        // corners; covered air up to 8 m from the open sky (a porch, a loggia, the chateau's porte-cochere) is still outdoors.
        const int Seal = 2, GrowBack = 8, CoverReach = 32;

        public enum Kind { Stone, Stucco, Brick, Paint, Wood, Logs, Roof, MetalRoof, Paving, Dark, Mixed }

        public sealed class MapConfig
        {
            public string map, scene;
            /// <summary>0 for a dry map (LA), up to 1 for a wet one (the lake woods): growth and the damp sheen.</summary>
            public float damp;
            public bool daylight;
            /// <summary>How much run-off and splash grime the map's houses carry (1 = a city house; a kept-up estate in the LA sun less).</summary>
            public float weathering = 1f;
            /// <summary>Triangles the refinement may add to the map.</summary>
            public long budget;
            /// <summary>Scene paths ("root" or "root / child") whose finished architecture is one more house (HouseLayout lists only the lots).</summary>
            public string[] extraHouses = new string[0];
            /// <summary>Scene paths that are rooms' contents: never finished, never in the grid, never an occluder.</summary>
            public string[] interiors = new string[0];
            /// <summary>Scene paths never finished (but still solid to the grid and the rays).</summary>
            public string[] noBake = new string[0];
            /// <summary>Material names (a trailing * matches a prefix) and the finish each takes. Anything else is left alone.</summary>
            public (string pattern, Kind kind)[] materials = new (string, Kind)[0];
        }

        public static readonly MapConfig[] Configs =
        {
            new MapConfig
            {
                map = "FreakwoodHills", scene = "Assets/_Project/Scenes/FreakwoodHills.unity", damp = 0f, daylight = true, weathering = .5f, budget = 200000,
                interiors = new[] { "12 Interiors" },
                noBake = new[] { "03 Networked gameplay", "04 Traversal checkpoints" },
                materials = new[]
                {
                    ("FH_LimestoneTrim", Kind.Stone), ("FH_Limestone", Kind.Stone), ("FH_RusticatedBase", Kind.Stone),
                    ("FH_ChimneyPotTerracotta", Kind.Stone), ("FH_PlanterTerracotta", Kind.Stone),
                    ("FH_WhiteStucco", Kind.Stucco), ("FH_WhiteRender", Kind.Stucco), ("FH_InteriorPlaster", Kind.Stucco), ("FH_WhitePaint", Kind.Paint),
                    ("FH_ClayTile", Kind.Roof), ("FH_Slate", Kind.Roof),
                    ("FH_Travertine", Kind.Paving), ("FH_Sidewalk", Kind.Paving),
                    ("FH_Teak", Kind.Wood), ("FH_CedarSlats", Kind.Wood), ("FH_Walnut", Kind.Wood), ("FH_WalnutDoor", Kind.Wood),
                    ("FH_WindowFrameBronze", Kind.Dark), ("FH_BlackEnamel", Kind.Dark),
                },
            },
            new MapConfig
            {
                map = "WhiteParty", scene = "Assets/_Project/Scenes/WhiteParty.unity", damp = .6f, weathering = .75f, budget = 160000,
                extraHouses = new[] { "07 Diddy's townhouse" },
                interiors = new[] { "11 Brownstone interiors" },
                noBake = new[] { "03 Networked gameplay", "04 Traversal checkpoints", "14 Snow" },
                materials = new[]
                {
                    ("WP_CastStone", Kind.Stone), ("WP_HonedLimestone", Kind.Stone), ("WP_RusticatedBase", Kind.Stone), ("WP_BrownstoneDark", Kind.Stone),
                    ("WP_LimestoneTrim", Kind.Stone), ("TownhouseCarvedIvory", Kind.Stone), ("WP_Terracotta", Kind.Stone),
                    ("DressedStone_*", Kind.Stone), ("CarvedStone_*", Kind.Stone), ("Facade_*", Kind.Stone), ("ShopGlazedTerracotta", Kind.Stone), ("ClayFlue", Kind.Stone),
                    ("WP_Cream", Kind.Stucco),
                    ("WP_Brick", Kind.Brick), ("WP_CityBrick*", Kind.Brick), ("WP_BrickAlley", Kind.Brick),
                    ("IvoryPaint", Kind.Paint), ("WP_FenceBoards", Kind.Wood),
                    ("WP_DarkTimber", Kind.Dark), ("WalnutSash", Kind.Dark), ("BottleGreenSash", Kind.Dark), ("WP_CorniceIron", Kind.Dark), ("WP_SashBlack", Kind.Dark),
                    ("WP_Rooftop", Kind.Roof),
                    ("Paint_White", Kind.Paint), ("Paint_Red", Kind.Paint),
                    ("Palette_0", Kind.Mixed),
                },
            },
            new MapConfig
            {
                map = "CristalLake", scene = "Assets/_Project/Scenes/CristalLake.unity", damp = .85f, budget = 130000,
                noBake = new[] { "03 Networked gameplay", "04 Traversal checkpoints" },
                materials = new[]
                {
                    ("CL_LogEnds", Kind.Logs), ("CL_LogWall", Kind.Logs), ("CL_LogRound", Kind.Logs), ("CL_LogBark", Kind.Logs),
                    ("CL_StumpRings", Kind.Logs), ("CL_StumpHeart", Kind.Logs), ("CL_StumpMid", Kind.Logs),
                    ("CL_WeatheredPlanks", Kind.Wood), ("CL_ShutterGreen", Kind.Wood), ("CL_Walnut", Kind.Wood),
                    ("CL_CedarShingles", Kind.Roof), ("CL_GalvanisedSteel", Kind.MetalRoof),
                    ("CL_FieldStone", Kind.Stone),
                    ("CL_CreamPaint", Kind.Paint), ("CL_WhitePaint", Kind.Paint),
                    ("CL_BlackFrame", Kind.Dark), ("CL_BlackEnamel", Kind.Dark),
                },
            },
            new MapConfig
            {
                map = "DetroitNeighborhood", scene = "Assets/_Project/Scenes/DetroitNeighborhood.unity", damp = .55f, budget = 170000,
                extraHouses = new[] { "10 Original mansion — recovered architecture and interior / Recovered mansion pieces (source frame)" },
                interiors = new[]
                {
                    "07 Furnished households and daily life", "08 Flint interior finishes and lighting", "09 Enclosed bedrooms and bathrooms",
                    "14 Interior polish 2026-10-20 — modelled props and lower level", "15 Commercial interior items — Combover and Wal-Debt",
                    "16 Commercial interiors — cookline and retail products", "19 Mansion club — underground",
                    "21 Room dressing 2026-10-23 — furnished halls and club lighting", "26 Mansion interior 2026-10-28 — wall vignettes and rehung paintings",
                    "10 Original mansion — recovered architecture and interior / Mansion collected interiors — Detroit household collection",
                    "10 Original mansion — recovered architecture and interior / Main floor redesign — arrival, living, dining and family rooms",
                    "10 Original mansion — recovered architecture and interior / Mansion room polish — tailored dining, library and soft furnishings",
                    "10 Original mansion — recovered architecture and interior / Renovated mansion interior — oak, library and gallery",
                    "10 Original mansion — recovered architecture and interior / Mansion playable closets — bedrooms and storage",
                    "10 Original mansion — recovered architecture and interior / Mansion modern luxury — tailored interiors and lighting",
                    "10 Original mansion — recovered architecture and interior / Mansion luxury detail — spa, joinery and flush doors",
                    "10 Original mansion — recovered architecture and interior / Mansion signature polish — stair hall, walk-in and lounges",
                },
                noBake = new[] { "Detroit Neighborhood — Eight Mile Court / 03 Networked gameplay", "04 Traversal checkpoints", "23 Draw merge 2026-10-23 — small static pieces combined" },
                materials = new[]
                {
                    ("Brick_*", Kind.Brick), ("Siding_*", Kind.Paint), ("Shingle_*", Kind.Roof),
                    ("Stone_Accent*", Kind.Stone), ("Limestone_Light*", Kind.Stone), ("Concrete_Aged*", Kind.Stone), ("Concrete_Parged*", Kind.Stone),
                    ("Cast concrete stoop*", Kind.Stone),
                    ("Paint_White", Kind.Paint), ("Paint_Almond", Kind.Paint), ("Paint_Mint", Kind.Paint), ("Paint_Red", Kind.Paint),
                    ("Aluminum_White", Kind.Paint), ("Aluminum_Almond", Kind.Paint),
                    ("Paint_Bronze", Kind.Dark), ("Paint_Black", Kind.Dark), ("Metal_BlackPaint", Kind.Dark),
                    ("Wood_StainedOak", Kind.Wood), ("Wood_StainedDark", Kind.Wood), ("Wood_Cedar", Kind.Wood), ("Weathered cedar*", Kind.Wood), ("Faded cedar end grain", Kind.Wood),
                    ("Mansion exterior render", Kind.Stucco), ("Mansion coping dark bronze", Kind.Dark),
                    ("Detroit facade brick*", Kind.Brick), ("Detroit estate brick*", Kind.Brick), ("Honed limestone*", Kind.Stone), ("Ledgestone feature cladding*", Kind.Stone),
                    ("Charcoal standing seam*", Kind.MetalRoof), ("Facade teak*", Kind.Wood), ("Honed black granite*", Kind.Dark), ("Powder-coated graphite", Kind.Dark),
                    ("Limestone garden walk*", Kind.Paving), ("Detroit brick pavers*", Kind.Paving), ("Travertine pool deck*", Kind.Paving),
                },
            },
        };

        // ------------------------------------------------------------------ entry points

        public static void Run()
        {
            string only = Environment.GetEnvironmentVariable("EF_MAPS");
            var failures = new List<string>();
            bool asyncShaders = ShaderUtil.allowAsyncCompilation; ShaderUtil.allowAsyncCompilation = false;
            try
            {
                foreach (var cfg in Configs)
                {
                    if (!string.IsNullOrEmpty(only) && !only.Split(',').Contains(cfg.map)) continue;
                    var report = new List<string>();
                    try { BakeMap(cfg, report); }
                    catch (Exception e) { report.Add("FAILED: " + e); failures.Add(cfg.map); }
                    Directory.CreateDirectory(ExteriorFinishSurvey.Output);
                    File.WriteAllLines($"{ExteriorFinishSurvey.Output}/bake_{cfg.map}.txt", report);
                    Debug.Log("[ExteriorFinish] " + cfg.map + "\n" + string.Join("\n", report));
                }
            }
            finally { ShaderUtil.allowAsyncCompilation = asyncShaders; }
            if (failures.Count > 0) throw new InvalidOperationException("Exterior finish failed on " + string.Join(", ", failures));
        }

        /// <summary>Puts every map's houses back as they were before any exterior finish, and saves.</summary>
        public static void RestoreAll()
        {
            string only = Environment.GetEnvironmentVariable("EF_MAPS");
            foreach (var cfg in Configs)
            {
                if (!string.IsNullOrEmpty(only) && !only.Split(',').Contains(cfg.map)) continue;
                var report = new List<string>();
                var scene = EditorSceneManager.OpenScene(cfg.scene, OpenSceneMode.Single);
                RestoreInMemory(cfg, report);
                EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
                KeepNavigationCurrent(scene.name);
                foreach (var dir in Directory.Exists(MeshRoot(cfg)) ? Directory.GetDirectories(MeshRoot(cfg)) : new string[0]) AssetDatabase.DeleteAsset(dir.Replace('\\', '/'));
                AssetDatabase.DeleteAsset(RecordPath(cfg));
                AssetDatabase.SaveAssets();
                Debug.Log("[ExteriorFinish] restored " + cfg.map + ": " + string.Join(" | ", report));
            }
        }

        // ------------------------------------------------------------------ the bake

        sealed class Piece
        {
            public MeshRenderer renderer; public Mesh mesh; public string path; public Bounds bounds;
            public bool grid, occluder, bake, architecture, ledge;
            public Kind?[] kinds;
            Vector3[] world; int[] triangles;

            public Vector3[] World(out int[] tris)
            {
                if (world == null)
                {
                    var local = mesh.vertices; var m = renderer.localToWorldMatrix;
                    world = new Vector3[local.Length];
                    for (int i = 0; i < local.Length; i++) world[i] = m.MultiplyPoint3x4(local[i]);
                    var list = new List<int>();
                    for (int s = 0; s < mesh.subMeshCount; s++) if (mesh.GetTopology(s) == MeshTopology.Triangles) list.AddRange(mesh.GetTriangles(s));
                    triangles = list.ToArray();
                }
                tris = triangles; return world;
            }

            public void Release() { world = null; triangles = null; }
        }

        static void BakeMap(MapConfig cfg, List<string> report)
        {
            var clock = Stopwatch.StartNew();
            Directory.CreateDirectory(ExteriorFinishSurvey.Output);
            void Phase(string what)
            {
                report.Add($"[{clock.Elapsed.TotalSeconds,6:F0} s] {what}");
                File.WriteAllLines($"{ExteriorFinishSurvey.Output}/bake_{cfg.map}.txt", report);   // a crash still leaves the last phase on disk
            }
            var scene = EditorSceneManager.OpenScene(cfg.scene, OpenSceneMode.Single);
            Phase($"{cfg.map}: scene open");
            var shader = Shader.Find(ShaderName) ?? throw new InvalidOperationException("The Exterior Lit shader is missing.");
            if (ShaderUtil.ShaderHasError(shader))
                throw new InvalidOperationException("Exterior Lit has errors: " + string.Join(" | ", ShaderUtil.GetShaderMessages(shader).Select(m => m.message + " (" + m.file + ":" + m.line + ")")));
            var noise = EnsureNoise();
            int restored = RestoreInMemory(cfg, report);
            string signature = ColliderSignature();
            int lights = Object.FindObjectsByType<Light>(FindObjectsInactive.Include).Length;
            long trianglesBefore = VisibleTriangles();
            Phase($"restored {restored} renderers from the last bake; colliders {signature}; {lights} lights; {trianglesBefore:N0} visible triangles");

            // Every drawn mesh, sorted into what it is to the bake.
            var pieces = new List<Piece>();
            int orphans = 0;
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
            {
                if (!r.enabled || !r.TryGetComponent<MeshFilter>(out var f) || !f.sharedMesh) continue;
                string path = ExteriorFinishSurvey.PathOf(r.transform);
                if (Under(path, cfg.interiors)) continue;
                var mats = r.sharedMaterials;
                if (mats.Any(m => m && m.shader && m.shader.name == ShaderName)) { orphans++; continue; }   // a finish no record knows: leave it be
                var p = new Piece { renderer = r, mesh = f.sharedMesh, path = path, bounds = r.bounds };
                bool complete = mats.Length > 0 && mats.All(m => m && m.shader);
                bool moves = OcclusionCullingBake.Moves(r.transform);
                bool lawn = complete && mats.Any(m => m.shader.name.Contains("Lawn") || m.shader.name.Contains("Grass"));
                bool cutout = complete && mats.Any(m => m.renderQueue >= 2450 && m.renderQueue < 3000);
                bool transparent = complete && mats.All(m => m.renderQueue >= 3000);
                bool glass = transparent && mats.All(m => m.shader.name.StartsWith("Universal Render Pipeline/", StringComparison.Ordinal));
                p.grid = complete && !lawn && !cutout && (!transparent || glass);
                p.occluder = complete && !lawn && !moves && !transparent;
                p.kinds = new Kind?[Mathf.Min(mats.Length, f.sharedMesh.subMeshCount)];
                for (int s = 0; s < p.kinds.Length; s++) p.kinds[s] = KindOf(mats[s], cfg);
                p.architecture = p.kinds.Any(k => k.HasValue);
                p.ledge = p.kinds.Any(k => k.HasValue && k.Value != Kind.Paving);   // what rain runs off; paving is ground the rain splashes from
                p.bake = p.architecture && complete && !moves && !Under(path, cfg.noBake) && mats.Length <= f.sharedMesh.subMeshCount;
                pieces.Add(p);
            }
            Phase($"{pieces.Count} drawn pieces outside interiors: {pieces.Count(p => p.bake)} could take the finish, {pieces.Count(p => p.grid)} close space, {pieces.Count(p => p.occluder)} block rays; {orphans} carry a finish no record knows (left alone)");

            // The houses and the zones round them.
            var houses = ExteriorFinishSurvey.Houses();
            foreach (var extra in cfg.extraHouses)
            {
                var parts = pieces.Where(p => p.bake && Under(p.path, new[] { extra }) && p.bounds.size.x < 150f && p.bounds.size.z < 150f).ToList();
                if (parts.Count == 0) { report.Add($"   extra house '{extra}': nothing under it takes the finish"); continue; }
                var b = parts[0].bounds; foreach (var p in parts) b.Encapsulate(p.bounds);
                houses.Add((extra, b));
            }
            if (houses.Count == 0) throw new InvalidOperationException("No houses found.");
            var zones = new List<Bounds>();
            foreach (var (name, walls) in houses)
            {
                var zone = new Bounds(); zone.SetMinMax(walls.min - new Vector3(5f, 1.5f, 5f), walls.max + new Vector3(5f, 2f, 5f));
                var near = walls; near.Expand(2f);
                foreach (var p in pieces)
                    if (p.bake && p.bounds.Intersects(near) && p.bounds.size.x <= walls.size.x * 3f + 20f && p.bounds.size.z <= walls.size.z * 3f + 20f)
                    { var b = p.bounds; b.Expand(new Vector3(6f, 0f, 6f)); zone.Encapsulate(b); }
                zones.Add(zone);
                report.Add($"   house {name}: walls {walls.center:F1} size {walls.size:F1}; zone {zone.min:F0}..{zone.max:F0}");
            }
            for (bool merged = true; merged;)
            {
                merged = false;
                for (int i = 0; i < zones.Count && !merged; i++)
                    for (int j = i + 1; j < zones.Count; j++)
                        if (zones[i].Intersects(zones[j])) { var u = zones[i]; u.Encapsulate(zones[j]); zones[i] = u; zones.RemoveAt(j); merged = true; break; }
            }

            // The outdoor air of each zone.
            var grids = new List<OutdoorGrid>();
            foreach (var zone in zones)
            {
                float top = zone.max.y;
                foreach (var p in pieces)
                {
                    if (!p.grid || !OverlapsXZ(p.bounds, zone) || p.bounds.min.y > zone.max.y + 40f) continue;
                    if (p.bounds.size.x < 120f && p.bounds.size.z < 120f) { top = Mathf.Max(top, p.bounds.max.y); continue; }
                    // A piece the size of the map (the ground, a merged cell row): only its vertices over the zone count.
                    var w = p.World(out _);
                    foreach (var v in w) if (v.x >= zone.min.x && v.x <= zone.max.x && v.z >= zone.min.z && v.z <= zone.max.z) top = Mathf.Max(top, v.y);
                }
                top = Mathf.Min(top + 1f, zone.min.y + 45f);
                var gb = new Bounds(); gb.SetMinMax(zone.min, new Vector3(zone.max.x, top, zone.max.z));
                var grid = new OutdoorGrid(gb, Cell);
                long rasterised = 0;
                foreach (var p in pieces)
                {
                    if (!p.grid || !p.bounds.Intersects(grid.bounds)) continue;
                    var w = p.World(out var t);
                    for (int k = 0; k + 2 < t.Length; k += 3) grid.AddTriangle(w[t[k]], w[t[k + 1]], w[t[k + 2]]);
                    rasterised += t.Length / 3;
                }
                grid.Solve(Seal, GrowBack, CoverReach);
                grids.Add(grid);
                // EF_SLICES="2,6.5": level slices of the grid as pictures (black solid, white outdoor, purple indoor, orange covered far).
                foreach (var level in (Environment.GetEnvironmentVariable("EF_SLICES") ?? "").Split(','))
                {
                    if (!float.TryParse(level, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float sliceY)) continue;
                    var pixels = grid.Slice(sliceY, out int sw, out int sh);
                    var picture = new Texture2D(sw, sh, TextureFormat.RGBA32, false); picture.SetPixels32(pixels); picture.Apply();
                    string file = $"{ExteriorFinishSurvey.Output}/slice_{cfg.map}_{grids.Count}_y{sliceY:F1}.png";
                    File.WriteAllBytes(file, picture.EncodeToPNG()); Object.DestroyImmediate(picture);
                    report.Add($"   slice y {sliceY:F1}: {file} ({sw}x{sh} px, 1 px = {Cell} m, x {grid.bounds.min.x:F1}.., z {grid.bounds.min.z:F1}.. from the bottom row)");
                }
                // EF_PROBE="x,z;x,z": the voxel column there, and every piece with a triangle in it (and how high).
                foreach (var probe in (Environment.GetEnvironmentVariable("EF_PROBE") ?? "").Split(';'))
                {
                    var xz = probe.Split(',');
                    if (xz.Length != 2 || !float.TryParse(xz[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float px)
                        || !float.TryParse(xz[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float pz)) continue;
                    if (px < grid.bounds.min.x || px > grid.bounds.max.x || pz < grid.bounds.min.z || pz > grid.bounds.max.z) continue;
                    ProbeColumn(grid, px, pz);
                }
                report.Add($"   grid {grid.bounds.min:F0}..{grid.bounds.max:F0}: {grid.nx}x{grid.ny}x{grid.nz} voxels, {rasterised:N0} triangles in, {grid.SolidCount:N0} solid, {grid.OutdoorCount:N0} outdoor air, {grid.CoveredIndoor:N0} covered air too far from the sky");
            }
            Phase($"{zones.Count} zones from {houses.Count} houses");

            // The voxel column over (px, pz) and every piece with a triangle in it, and how high.
            void ProbeColumn(OutdoorGrid grid, float px, float pz)
            {
                    report.Add($"   probe ({px:F1}, {pz:F1}) column, top down: {grid.Column(px, pz)}");
                    var column = new Bounds(new Vector3(px, grid.bounds.center.y, pz), new Vector3(Cell, grid.bounds.size.y, Cell));
                    foreach (var p in pieces)
                    {
                        if (!p.grid || !p.bounds.Intersects(column)) continue;
                        var w = p.World(out var t); float lo = float.MaxValue, hi = float.MinValue;
                        for (int k = 0; k + 2 < t.Length; k += 3)
                        {
                            Vector3 a = w[t[k]], b = w[t[k + 1]], c = w[t[k + 2]];
                            if (Mathf.Max(a.x, Mathf.Max(b.x, c.x)) < px - Cell || Mathf.Min(a.x, Mathf.Min(b.x, c.x)) > px + Cell || Mathf.Max(a.z, Mathf.Max(b.z, c.z)) < pz - Cell || Mathf.Min(a.z, Mathf.Min(b.z, c.z)) > pz + Cell) continue;
                            for (float y = grid.bounds.min.y + Cell * .5f; y < grid.bounds.max.y; y += Cell)
                                if (OutdoorGrid.TriangleTouchesBox(new Vector3(px, y, pz), Cell * .5f, a, b, c)) { lo = Mathf.Min(lo, y); hi = Mathf.Max(hi, y); }
                        }
                        if (lo <= hi) report.Add($"      {lo:F2}..{hi:F2}  {p.path}");
                    }
            }

            // What still counts as weathering, for the record: materials in the zones that the lists leave alone.
            var unlisted = new Dictionary<string, long>();
            foreach (var p in pieces)
            {
                if (p.architecture || !grids.Any(g => g.bounds.Intersects(p.bounds))) continue;
                var mats = p.renderer.sharedMaterials;
                for (int s = 0; s < Mathf.Min(mats.Length, p.mesh.subMeshCount); s++)
                {
                    var m = mats[s];
                    if (!m || !m.shader || m.renderQueue >= 2450 || m.shader.name != "Universal Render Pipeline/Lit") continue;
                    unlisted[m.name] = (unlisted.TryGetValue(m.name, out var n) ? n : 0) + p.mesh.GetIndexCount(s) / 3;
                }
            }

            var occluderBoxes = zones.Select(z => { var b = z; b.Expand(new Vector3(16f, 16f, 16f)); return b; }).ToList();
            bool Heavy(Piece p) => !p.architecture && p.mesh.vertexCount >= 20000 && Mathf.Max(p.bounds.size.x, Mathf.Max(p.bounds.size.y, p.bounds.size.z)) <= 12f;
            var occluders = pieces.Where(p => p.occluder && !Heavy(p) && occluderBoxes.Any(b => b.Intersects(p.bounds))).ToList();
            int dropped = pieces.Count(p => p.occluder && Heavy(p) && occluderBoxes.Any(b => b.Intersects(p.bounds)));
            var stats = new MeasureStats();
            var work = new List<WorkMesh>();
            long added;
            using (var tracer = new Tracer(occluders.Select(p => { var w = p.World(out var t); return (w, t, p.ledge, p.path.Length > 140 ? p.path.Substring(p.path.Length - 140) : p.path); })))
            {
                foreach (var p in pieces) p.Release();
                Phase($"{tracer.ColliderCount} occluders ({tracer.ColliderTriangles:N0} triangles) cooked; {dropped} heavy small props left out");
                foreach (var p in pieces)
                {
                    if (!p.bake || !grids.Any(g => g.bounds.Intersects(p.bounds))) continue;
                    var w = WorkMesh.Load(p.renderer, p.mesh, p.kinds, p.path, out var problem);
                    if (w == null) { report.Add($"   skipped {p.path}: {problem}"); continue; }
                    work.Add(w);
                }
                MeasureVertices(work, grids, tracer, stats);
                Phase($"{work.Count} meshes, {work.Sum(w => w.usedAtStart):N0} vertices measured, {work.Sum(w => w.finishedAtStart):N0} outdoors");
                var notes = new List<string>();
                report.Add("   why vertices stayed plain, biggest meshes first (used: outdoors / indoor air / covered too far / no air / closed in by the rays / outside the zones):");
                foreach (var w in work.OrderByDescending(w => w.usedAtStart).Take(30))
                    report.Add($"      {w.usedAtStart,7:N0}: {w.finishedAtStart,7:N0} / {w.indoorAir,6:N0} / {w.coveredFar,6:N0} / {w.noAir,6:N0} / {w.raysIndoor,6:N0} / {w.outsideGrids,6:N0}  {w.path}");
                if (Environment.GetEnvironmentVariable("EF_CLUSTERS") == "1")
                {
                    // Plain vertices of the biggest meshes that face up or out (not the rooms' sides, which face in) in 2 m
                    // cells; the fullest cells with the voxel column just in front of them.
                    var cells = new Dictionary<(int, int, int), (int count, Vector3 sum, Vector3 normal, string mesh)>();
                    foreach (var w in work.OrderByDescending(w => w.usedAtStart).Take(4))
                    {
                        var used = new bool[w.pos.Count];
                        for (int s = 0; s < w.tris.Length; s++) if (w.finishSub[s]) foreach (int v in w.tris[s]) used[v] = true;
                        var centre = Vector3.zero; foreach (var v in w.wpos) centre += v; centre /= Mathf.Max(1, w.wpos.Count);
                        for (int v = 0; v < w.pos.Count; v++)
                        {
                            if (!used[v] || w.finished[v] != 0) continue;
                            var flat = w.wpos[v] - centre; flat.y = 0f;
                            if (w.wnrm[v].y < .7f && Vector3.Dot(new Vector3(w.wnrm[v].x, 0f, w.wnrm[v].z), flat) <= 0f) continue;   // faces inward: a room's side
                            var q = w.wpos[v]; var key = (Mathf.FloorToInt(q.x / 2f), Mathf.FloorToInt(q.y / 2f), Mathf.FloorToInt(q.z / 2f));
                            cells.TryGetValue(key, out var c);
                            cells[key] = (c.count + 1, c.sum + q, c.normal + w.wnrm[v], w.path);
                        }
                    }
                    foreach (var kv in cells.OrderByDescending(k => k.Value.count).Take(8))
                    {
                        var at = kv.Value.sum / kv.Value.count; var n = kv.Value.normal.normalized;
                        report.Add($"   plain cluster: {kv.Value.count} vertices round {at:F1}, mean normal {n:F2}, in {kv.Value.mesh}");
                        var g = grids.FirstOrDefault(x => x.Contains(at));
                        if (g != null) ProbeColumn(g, at.x + n.x * .3f, at.z + n.z * .3f);
                    }
                }
                added = Refine(work, grids, tracer, cfg.budget, stats, notes);
                FinalMeasure(work, grids, tracer, stats, notes);
                report.AddRange(notes);
                Phase($"refined: {added:N0} triangles added; {tracer.RaysCast:N0} rays in all; samples {stats.samples:N0} = {stats.outdoor:N0} outdoors, {stats.indoorByGrid:N0} indoors by the grid, {stats.indoorByRays:N0} indoors by the rays, {stats.outsideGrids:N0} outside the zones");
            }

            // Write the finished meshes and the materials, record the originals, then save.
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            string meshFolder = $"{MeshRoot(cfg)}/{stamp}";
            EnsureFolder(meshFolder); EnsureFolder($"{Folder}/{cfg.map}/Materials"); EnsureFolder($"{Folder}/{cfg.map}/Originals");
            int kept = 0;
            // An original that lives only inside the scene file (a mesh or material an editor script never saved as an
            // asset) is dropped by Unity when the scene saves without a reference to it, and could then never be put back:
            // it is kept as an asset of its own first (once: a re-run restores the kept copy, which is an asset).
            T Keep<T>(T original, string name) where T : Object
            {
                if (!original || AssetDatabase.Contains(original)) return original;
                var copy = Object.Instantiate(original); copy.name = original.name;
                AssetDatabase.CreateAsset(copy, $"{Folder}/{cfg.map}/Originals/{Sanitize(name)} {stamp} {kept++:0000}.{(copy is Material ? "mat" : "asset")}");
                return copy;
            }
            var variants = new Dictionary<Material, Material>();
            var record = new List<string>();
            var perKind = new Dictionary<Kind, long>();
            int baked = 0; long verticesBefore = 0, verticesAfter = 0;
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var w in work)
                {
                    var finishedPerSub = w.FinishedPerSubmesh();
                    if (finishedPerSub.Sum() == 0) continue;
                    var mesh = w.Build();
                    MeshUtility.SetMeshCompression(mesh, ModelImporterMeshCompression.Low);
                    AssetDatabase.CreateAsset(mesh, $"{meshFolder}/{baked:0000} {Sanitize(w.renderer.name)}.asset");
                    var so = new SerializedObject(mesh); so.FindProperty("m_IsReadable").boolValue = false; so.ApplyModifiedPropertiesWithoutUndo();
                    var mats = (Material[])w.materials.Clone();
                    for (int s = 0; s < mats.Length && s < w.kinds.Length; s++)
                    {
                        if (!w.kinds[s].HasValue || finishedPerSub[s] == 0) continue;
                        var kind = w.kinds[s].Value;
                        mats[s] = Variant(w.materials[s], kind, cfg, shader, noise, variants);
                        perKind[kind] = (perKind.TryGetValue(kind, out var n) ? n : 0) + w.tris[s].Count / 3;
                    }
                    var keptMesh = Keep(w.source, w.renderer.name); var keptMaterials = w.materials.Select(m => Keep(m, m.name)).ToArray();
                    record.Add(GlobalObjectId.GetGlobalObjectIdSlow(w.renderer) + "\t" + GlobalObjectId.GetGlobalObjectIdSlow(keptMesh) + "\t" +
                        string.Join(";", keptMaterials.Select(m => GlobalObjectId.GetGlobalObjectIdSlow(m).ToString())) + "\t" + w.path);
                    w.filter.sharedMesh = mesh; w.renderer.sharedMaterials = mats;
                    verticesBefore += w.sourceVertices; verticesAfter += w.pos.Count;
                    baked++;
                }
            }
            finally { AssetDatabase.StopAssetEditing(); }
            if (kept > 0) report.Add($"   kept {kept} originals that lived only in the scene file as assets of their own");
            Phase($"{baked} renderers finished ({verticesBefore:N0} -> {verticesAfter:N0} vertices), {variants.Count} materials: " +
                string.Join(", ", perKind.OrderByDescending(k => k.Value).Select(k => $"{k.Key} {k.Value:N0} tris")));

            if (ColliderSignature() != signature) throw new InvalidOperationException("The finish changed the colliders.");
            if (Object.FindObjectsByType<Light>(FindObjectsInactive.Include).Length != lights) throw new InvalidOperationException("The finish changed the lights.");
            long trianglesAfter = VisibleTriangles();

            // The record goes first: if the save then fails, a re-run restores renderers that already hold their originals.
            File.WriteAllLines(RecordPath(cfg), record);
            AssetDatabase.ImportAsset(RecordPath(cfg));
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("The scene did not save.");
            KeepNavigationCurrent(scene.name);
            var inUse = new HashSet<string>();
            foreach (var f in Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include))
            {
                string at = f.sharedMesh ? AssetDatabase.GetAssetPath(f.sharedMesh) : "";
                if (at.StartsWith(MeshRoot(cfg) + "/", StringComparison.Ordinal)) inUse.Add(at.Substring(0, at.LastIndexOf('/')));
            }
            foreach (var dir in Directory.Exists(MeshRoot(cfg)) ? Directory.GetDirectories(MeshRoot(cfg)) : new string[0])
            {
                string folder = dir.Replace('\\', '/');
                if (Path.GetFileName(dir) == stamp) continue;
                if (inUse.Contains(folder)) { report.Add($"   kept {folder}: something in the scene still draws from it"); continue; }
                AssetDatabase.DeleteAsset(folder);
            }
            AssetDatabase.SaveAssets();
            Phase($"saved: visible triangles {trianglesBefore:N0} -> {trianglesAfter:N0} ({trianglesAfter - trianglesBefore:+#,0;-#,0;0}, {(trianglesAfter - trianglesBefore) * 100.0 / Math.Max(1, trianglesBefore):F1}%)");

            // Read it back from disk.
            EditorSceneManager.OpenScene(cfg.scene, OpenSceneMode.Single);
            int broken = 0, finished = 0;
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include))
            {
                if (!r.sharedMaterials.Any(m => m && m.shader && m.shader.name == ShaderName)) continue;
                finished++;
                if (!r.GetComponent<MeshFilter>().sharedMesh || r.sharedMaterials.Any(m => !m)) broken++;
            }
            if (broken > 0 || finished != baked) throw new InvalidOperationException($"Saved scene check: {finished} finished renderers ({baked} expected), {broken} with a missing mesh or material.");
            if (ColliderSignature() != signature) throw new InvalidOperationException("The saved scene's colliders differ.");
            Phase($"saved scene checked: {finished} finished renderers, colliders unchanged ({signature})");
            report.Add("Materials the lists leave alone in the zones (URP Lit, opaque): " + string.Join(", ", unlisted.OrderByDescending(k => k.Value).Take(40).Select(k => $"{k.Key} {k.Value:N0}")));
        }

        // ------------------------------------------------------------------ materials

        static Kind? KindOf(Material m, MapConfig cfg)
        {
            if (!m || !m.shader || m.shader.name != "Universal Render Pipeline/Lit") return null;
            if (m.renderQueue >= 2450) return null;
            if (m.HasProperty("_Surface") && m.GetFloat("_Surface") > .5f) return null;
            if (m.IsKeywordEnabled("_EMISSION") && m.HasProperty("_EmissionColor") && m.GetColor("_EmissionColor").maxColorComponent > .01f) return null;
            if (!m.IsKeywordEnabled("_METALLICSPECGLOSSMAP") && m.HasProperty("_Metallic") && m.GetFloat("_Metallic") > .5f) return null;
            foreach (var (pattern, kind) in cfg.materials)
                if (pattern.EndsWith("*", StringComparison.Ordinal) ? m.name.StartsWith(pattern.Substring(0, pattern.Length - 1), StringComparison.Ordinal) : m.name == pattern) return kind;
            return null;
        }

        static Material Variant(Material original, Kind kind, MapConfig cfg, Shader shader, Texture2D noise, Dictionary<Material, Material> made)
        {
            if (made.TryGetValue(original, out var v)) return v;
            string guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(original));
            string path = $"{Folder}/{cfg.map}/Materials/{Sanitize(original.name)} {(guid.Length >= 8 ? guid.Substring(0, 8) : "scene" + made.Count)}.mat";
            v = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool fresh = !v;
            if (fresh) v = new Material(original);
            else v.CopyPropertiesFromMaterial(original);
            v.shader = shader;
            CopyPassStates(original, v);
            v.shaderKeywords = original.shaderKeywords;
            v.renderQueue = original.renderQueue;
            v.enableInstancing = original.enableInstancing;
            v.doubleSidedGI = original.doubleSidedGI;
            v.globalIlluminationFlags = original.globalIlluminationFlags;
            ApplyPreset(v, kind, cfg, noise);
            v.name = Path.GetFileNameWithoutExtension(path);
            if (fresh) AssetDatabase.CreateAsset(v, path); else EditorUtility.SetDirty(v);
            made[original] = v;
            return v;
        }

        // Changing a material's shader clears its list of switched-off passes, and URP keeps MotionVectors off on static
        // opaque Lit materials: left on, every finished house drew a per-object motion-vector pass it never needs (camera
        // motion covers what doesn't move), which measured +1 ms on the PC's iGPU. Each pass's state follows the original.
        static readonly string[] Passes = { "UniversalForward", "ShadowCaster", "DepthOnly", "DepthNormals", "Meta", "MotionVectors" };
        static void CopyPassStates(Material from, Material to) { foreach (var pass in Passes) to.SetShaderPassEnabled(pass, from.GetShaderPassEnabled(pass)); }

        /// <summary>
        /// Repairs finish materials already made: each takes its original's pass states again. The original is found from the
        /// variant's own file name ("{original name} {first 8 of its GUID}.mat"), so no scene needs opening.
        ///   Batch: -executeMethod ProjectHollywood.Editor.ExteriorFinish.ExteriorFinishBaker.FixVariantPasses
        /// </summary>
        public static void FixVariantPasses()
        {
            var byPrefix = new Dictionary<string, List<string>>();
            foreach (var guid in AssetDatabase.FindAssets("t:Material"))
            {
                if (guid.Length < 8) continue;
                string prefix = guid.Substring(0, 8);
                if (!byPrefix.TryGetValue(prefix, out var list)) byPrefix[prefix] = list = new List<string>();
                list.Add(guid);
            }
            var report = new List<string>(); int fixedCount = 0, missing = 0;
            foreach (var cfg in Configs)
            {
                string folder = $"{Folder}/{cfg.map}/Materials";
                if (!AssetDatabase.IsValidFolder(folder)) continue;
                foreach (var guid in AssetDatabase.FindAssets("t:Material", new[] { folder }))
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    var variant = AssetDatabase.LoadAssetAtPath<Material>(path);
                    string file = Path.GetFileNameWithoutExtension(path); int space = file.LastIndexOf(' ');
                    if (!variant || space < 0) continue;
                    string name = file.Substring(0, space), prefix = file.Substring(space + 1);
                    Material original = null;
                    if (byPrefix.TryGetValue(prefix, out var candidates))
                        foreach (var g in candidates)
                        {
                            var m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(g));
                            if (m && m != variant && Sanitize(m.name) == name) { original = m; break; }
                        }
                    if (!original) { missing++; report.Add($"   no original found for {path}"); continue; }
                    bool before = variant.GetShaderPassEnabled("MotionVectors");
                    CopyPassStates(original, variant); EditorUtility.SetDirty(variant);
                    if (before != variant.GetShaderPassEnabled("MotionVectors")) fixedCount++;
                }
            }
            AssetDatabase.SaveAssets();
            report.Insert(0, $"[ExteriorFinish] pass states copied from the originals: motion vectors switched off on {fixedCount} finish materials; {missing} without a found original");
            Directory.CreateDirectory(ExteriorFinishSurvey.Output);
            File.WriteAllLines($"{ExteriorFinishSurvey.Output}/fix_passes.txt", report);
            Debug.Log(string.Join(System.Environment.NewLine, report));
            if (missing > 0) throw new InvalidOperationException($"{missing} finish materials have no original to copy from (see fix_passes.txt).");
        }

        // Tints are sRGB, read as "how bright it leaves the surface". Dark trims and floors take the occlusion only.
        static void ApplyPreset(Material m, Kind kind, MapConfig cfg, Texture2D noise)
        {
            float damp = cfg.damp;
            Color grime, streak; float grimeAmount, streakAmount, growth, dirt, drift, skyOnColour = cfg.daylight ? .45f : .3f;
            switch (kind)
            {
                case Kind.Stone: grime = new Color(.70f, .64f, .56f); grimeAmount = .55f; streak = new Color(.64f, .62f, .59f); streakAmount = .5f; growth = .45f; dirt = .35f; drift = .06f; break;
                case Kind.Stucco: grime = new Color(.72f, .66f, .58f); grimeAmount = .6f; streak = new Color(.66f, .64f, .62f); streakAmount = .55f; growth = .35f; dirt = .35f; drift = .05f; break;
                case Kind.Brick: grime = new Color(.74f, .68f, .62f); grimeAmount = .45f; streak = new Color(.70f, .68f, .66f); streakAmount = .35f; growth = .3f; dirt = .3f; drift = .04f; break;
                case Kind.Paint: grime = new Color(.74f, .70f, .64f); grimeAmount = .45f; streak = new Color(.70f, .68f, .65f); streakAmount = .45f; growth = .25f; dirt = .3f; drift = .03f; break;
                case Kind.Wood: grime = new Color(.62f, .56f, .48f); grimeAmount = .5f; streak = new Color(.66f, .64f, .62f); streakAmount = .4f; growth = .4f; dirt = .4f; drift = .06f; break;
                case Kind.Logs: grime = new Color(.60f, .54f, .46f); grimeAmount = .55f; streak = new Color(.64f, .62f, .60f); streakAmount = .35f; growth = .6f; dirt = .45f; drift = .08f; break;
                case Kind.Roof: grime = new Color(.70f, .66f, .60f); grimeAmount = .3f; streak = new Color(.62f, .60f, .57f); streakAmount = .45f; growth = .55f; dirt = .25f; drift = .08f; break;
                case Kind.MetalRoof: grime = new Color(.72f, .66f, .58f); grimeAmount = .3f; streak = new Color(.66f, .58f, .48f); streakAmount = .4f; growth = 0f; dirt = .2f; drift = .04f; break;
                case Kind.Paving: grime = Color.white; grimeAmount = 0f; streak = Color.white; streakAmount = 0f; growth = 0f; dirt = .45f; drift = .05f; break;
                case Kind.Dark: grime = Color.white; grimeAmount = 0f; streak = Color.white; streakAmount = 0f; growth = 0f; dirt = .2f; drift = 0f; skyOnColour = .2f; break;
                default: grime = new Color(.75f, .70f, .65f); grimeAmount = .3f; streak = new Color(.72f, .70f, .68f); streakAmount = .25f; growth = 0f; dirt = .3f; drift = .02f; break;
            }
            m.SetTexture("_FinishNoise", noise);
            m.SetVector("_FinishScale", new Vector4(.125f, .5f, .25f, 0f));
            m.SetColor("_FinishGrime", new Color(grime.r, grime.g, grime.b, grimeAmount * cfg.weathering));
            m.SetColor("_FinishStreak", new Color(streak.r, streak.g, streak.b, streakAmount * cfg.weathering));
            m.SetColor("_FinishGrowth", new Color(.2f, .25f, .11f, growth * damp));
            m.SetVector("_FinishLevels", new Vector4(1f, skyOnColour, dirt, drift));
            m.SetVector("_FinishWetness", new Vector4(.6f * damp, .55f, 0f, 0f));
        }

        // ------------------------------------------------------------------ the noise sheet

        /// <summary>
        /// The 256 px tiling sheet the finish reads: R a slow cloud (tonal drift), G thin runs (read stretched down a wall),
        /// B a fine speckle (breaks up dirt and growth), A blotches (the ragged top of splash grime, where growth takes).
        /// Linear, uncompressed, mipmapped: 341 KB for the whole game.
        /// </summary>
        static Texture2D EnsureNoise()
        {
            if (!File.Exists(NoisePath))
            {
                EnsureFolder(Folder + "/Textures");
                var texture = new Texture2D(256, 256, TextureFormat.RGBA32, false, true);
                texture.SetPixels32(NoisePixels(256));
                File.WriteAllBytes(NoisePath, texture.EncodeToPNG());
                Object.DestroyImmediate(texture);
                AssetDatabase.ImportAsset(NoisePath, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            }
            var importer = (TextureImporter)AssetImporter.GetAtPath(NoisePath);
            if (importer.sRGBTexture || importer.textureCompression != TextureImporterCompression.Uncompressed || !importer.mipmapEnabled || importer.wrapMode != TextureWrapMode.Repeat || importer.maxTextureSize != 256)
            {
                importer.textureType = TextureImporterType.Default; importer.sRGBTexture = false; importer.mipmapEnabled = true;
                importer.wrapMode = TextureWrapMode.Repeat; importer.filterMode = FilterMode.Bilinear; importer.anisoLevel = 4;
                importer.textureCompression = TextureImporterCompression.Uncompressed; importer.maxTextureSize = 256;
                importer.alphaSource = TextureImporterAlphaSource.FromInput; importer.alphaIsTransparency = false;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(NoisePath) ?? throw new InvalidOperationException("The finish noise sheet did not import.");
        }

        static Color32[] NoisePixels(int size)
        {
            var rng = new System.Random(20261116);
            float[] Lattice(int f) { var l = new float[f * f]; for (int i = 0; i < l.Length; i++) l[i] = (float)rng.NextDouble(); return l; }
            float Value(float[] lat, int f, float u, float v)
            {
                float x = u * f, y = v * f; int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
                float fx = x - x0, fy = y - y0; fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
                int X0 = ((x0 % f) + f) % f, Y0 = ((y0 % f) + f) % f, X1 = (X0 + 1) % f, Y1 = (Y0 + 1) % f;
                return Mathf.Lerp(Mathf.Lerp(lat[X0 + Y0 * f], lat[X1 + Y0 * f], fx), Mathf.Lerp(lat[X0 + Y1 * f], lat[X1 + Y1 * f], fx), fy);
            }
            float[] Fbm(int baseFrequency, int octaves, float gain)
            {
                var lats = Enumerable.Range(0, octaves).Select(o => Lattice(baseFrequency << o)).ToArray();
                var field = new float[size * size];
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        float u = (float)x / size, v = (float)y / size, sum = 0f, amp = 1f, norm = 0f;
                        for (int o = 0; o < octaves; o++) { sum += amp * Value(lats[o], baseFrequency << o, u, v); norm += amp; amp *= gain; }
                        field[x + y * size] = sum / norm;
                    }
                return Normalise(field);
            }
            float[] cloud = Fbm(2, 4, .5f), blotch = Fbm(8, 4, .55f), speckle = Fbm(64, 2, .6f);
            for (int i = 0; i < blotch.Length; i++) blotch[i] = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.2f, .8f, blotch[i]));

            // Runs: soft vertical lines of random width, strength and length, wandering a little, wrapping both ways.
            var runs = new float[size * size];
            for (int k = 0; k < 110; k++)
            {
                float u0 = (float)rng.NextDouble(), width = Mathf.Lerp(.8f, 3.2f, (float)rng.NextDouble());
                float strength = Mathf.Lerp(.35f, 1f, Mathf.Pow((float)rng.NextDouble(), .7f));
                float start = (float)rng.NextDouble(), length = Mathf.Lerp(.3f, 1f, (float)rng.NextDouble());
                int wobbleCycles = rng.Next(1, 4); float wobblePhase = (float)rng.NextDouble(), wobble = Mathf.Lerp(.5f, 2.5f, (float)rng.NextDouble());
                for (int y = 0; y < size; y++)
                {
                    float v = (float)y / size, along = Mathf.Repeat(start - v, 1f) / length;   // runs grow downward from their start
                    if (along >= 1f) continue;
                    float fade = Mathf.SmoothStep(0f, 1f, along / .08f) * (1f - Mathf.SmoothStep(0f, 1f, (along - .6f) / .4f));
                    float centre = u0 * size + wobble * Mathf.Sin(2f * Mathf.PI * (wobbleCycles * v + wobblePhase));
                    for (int dx = -Mathf.CeilToInt(width * 3f); dx <= Mathf.CeilToInt(width * 3f); dx++)
                    {
                        int x = Mathf.RoundToInt(centre) + dx;
                        float d = (x - centre) / width, value = strength * fade * Mathf.Exp(-d * d);
                        int wx = ((x % size) + size) % size;
                        if (value > runs[wx + y * size]) runs[wx + y * size] = value;
                    }
                }
            }
            var pixels = new Color32[size * size];
            for (int i = 0; i < pixels.Length; i++)
                pixels[i] = new Color32(Byte(cloud[i]), Byte(Mathf.Clamp01(runs[i])), Byte(speckle[i]), Byte(blotch[i]));
            return pixels;

            static byte Byte(float v) => (byte)Mathf.Clamp(Mathf.RoundToInt(v * 255f), 0, 255);
            static float[] Normalise(float[] f)
            {
                var sorted = (float[])f.Clone(); Array.Sort(sorted);
                float lo = sorted[sorted.Length / 100], hi = sorted[sorted.Length - 1 - sorted.Length / 100];
                for (int i = 0; i < f.Length; i++) f[i] = Mathf.Clamp01((f[i] - lo) / Mathf.Max(1e-5f, hi - lo));
                return f;
            }
        }

        // ------------------------------------------------------------------ records and checks

        static string RecordPath(MapConfig cfg) => $"{Folder}/{cfg.map}/originals.txt";
        static string MeshRoot(MapConfig cfg) => $"{Folder}/{cfg.map}/Meshes";

        /// <summary>Puts the recorded original meshes and materials back on the open scene's renderers (not saved).</summary>
        static int RestoreInMemory(MapConfig cfg, List<string> report)
        {
            var swaps = RecordedSwaps(cfg, out int missing);
            foreach (var (renderer, mesh, materials) in swaps) { renderer.GetComponent<MeshFilter>().sharedMesh = mesh; renderer.sharedMaterials = materials; }
            if (swaps.Count > 0 || missing > 0) report.Add($"   restored {swaps.Count} recorded renderers ({missing} in the record no longer resolve)");
            return swaps.Count;
        }

        /// <summary>The recorded originals for the open scene: each finished renderer with its original mesh and materials.</summary>
        public static List<(MeshRenderer renderer, Mesh mesh, Material[] materials)> RecordedSwaps(MapConfig cfg, out int missing)
        {
            var result = new List<(MeshRenderer, Mesh, Material[])>(); missing = 0;
            if (!File.Exists(RecordPath(cfg))) return result;
            var rows = File.ReadAllLines(RecordPath(cfg)).Select(l => l.Split('\t')).Where(p => p.Length >= 3).ToList();
            var ids = new List<GlobalObjectId>();
            foreach (var row in rows)
                foreach (var id in new[] { row[0], row[1] }.Concat(row[2].Split(';')))
                    ids.Add(GlobalObjectId.TryParse(id, out var g) ? g : default);
            var found = new Object[ids.Count];
            GlobalObjectId.GlobalObjectIdentifiersToObjectsSlow(ids.ToArray(), found);
            int at = 0;
            foreach (var row in rows)
            {
                var renderer = found[at++] as MeshRenderer; var mesh = found[at++] as Mesh;
                int count = row[2].Split(';').Length;
                var materials = new Material[count];
                for (int i = 0; i < count; i++) materials[i] = found[at++] as Material;
                if (!renderer || !mesh || materials.Any(m => !m)) { missing++; continue; }
                result.Add((renderer, mesh, materials));
            }
            return result;
        }

        /// <summary>The recorded originals by scene path, assets resolved: what play-mode probes swap back in.</summary>
        public static List<(string path, Mesh mesh, Material[] materials)> RecordedOriginals(MapConfig cfg)
        {
            var result = new List<(string, Mesh, Material[])>();
            if (!File.Exists(RecordPath(cfg))) return result;
            foreach (var row in File.ReadAllLines(RecordPath(cfg)).Select(l => l.Split('\t')).Where(p => p.Length >= 4))
            {
                var mesh = GlobalObjectId.TryParse(row[1], out var m) ? GlobalObjectId.GlobalObjectIdentifierToObjectSlow(m) as Mesh : null;
                var materials = row[2].Split(';').Select(id => GlobalObjectId.TryParse(id, out var g) ? GlobalObjectId.GlobalObjectIdentifierToObjectSlow(g) as Material : null).ToArray();
                if (mesh && materials.All(x => x)) result.Add((row[3], mesh, materials));
            }
            return result;
        }

        static string ColliderSignature()
        {
            var rows = new List<string>();
            foreach (var c in Object.FindObjectsByType<Collider>(FindObjectsInactive.Include))
            {
                var b = c.enabled && c.gameObject.activeInHierarchy ? c.bounds : default;
                rows.Add($"{ExteriorFinishSurvey.PathOf(c.transform)}|{c.GetType().Name}|{c.enabled}|{c.isTrigger}|{Mm(b.center)}|{Mm(b.size)}");
            }
            rows.Sort(StringComparer.Ordinal);
            using var sha = SHA256.Create();
            return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(string.Join("\n", rows)))).Substring(0, 12) + " over " + rows.Count;
            static string Mm(Vector3 v) => $"{Mathf.RoundToInt(v.x * 1000)},{Mathf.RoundToInt(v.y * 1000)},{Mathf.RoundToInt(v.z * 1000)}";
        }

        static long VisibleTriangles()
        {
            long n = 0;
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
            {
                if (!r.enabled || !r.TryGetComponent<MeshFilter>(out var f) || !f.sharedMesh) continue;
                var mesh = f.sharedMesh; int subs = Mathf.Min(mesh.subMeshCount, r.sharedMaterials.Length);
                for (int s = 0; s < subs; s++) n += mesh.GetIndexCount(s) / 3;
            }
            return n;
        }

        // Saving the scene leaves the bots' saved navigation older than the scene, and editor play would rebuild it from
        // collision on every load (BotNavigationWorld compares the file times). No collider changed (checked), so the saved
        // navigation still fits: it is marked current again, as the occlusion bake does.
        static void KeepNavigationCurrent(string sceneName)
        {
            string asset = "Assets/_Project/Resources/Navigation/" + sceneName + ".asset";
            if (File.Exists(asset)) File.SetLastWriteTimeUtc(asset, DateTime.UtcNow);
        }

        static bool Under(string path, string[] prefixes)
        {
            foreach (var p in prefixes)
                if (path == p || path.StartsWith(p + " / ", StringComparison.Ordinal)) return true;
            return false;
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        static bool OverlapsXZ(Bounds a, Bounds b) => a.min.x <= b.max.x && a.max.x >= b.min.x && a.min.z <= b.max.z && a.max.z >= b.min.z;

        static string Sanitize(string name)
        {
            var bad = Path.GetInvalidFileNameChars();
            var clean = new string(name.Select(c => bad.Contains(c) ? '_' : c).ToArray()).Trim();
            return clean.Length > 60 ? clean.Substring(0, 60) : clean;
        }
    }
}
#endif
