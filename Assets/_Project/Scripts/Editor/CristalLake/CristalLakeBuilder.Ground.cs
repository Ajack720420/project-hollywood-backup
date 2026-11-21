#if UNITY_EDITOR
using System.Collections.Generic;
using ProjectHollywood.Editor.FreakwoodHills;
using ProjectHollywood.Gameplay;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using L = ProjectHollywood.Gameplay.CristalLakeLayout;

namespace ProjectHollywood.Editor.CristalLake
{
    // The ground: one heightfield over the whole site and a little past the fence. Flat wherever people walk fast (the trail,
    // the roads and paths, the clearings, the building pads), gently heaving in the woods; the lake sunk into the middle (a
    // walkable beach down to the waterline, then a drop under the swim surface to the deep), the creek cut out to the
    // south-east corner. Drawn with one colour map (the trail's packed dirt, roads, mud at the water, moss and needles under
    // the pines, mown grass on the party lawn) and a tiled detail over it. Collision is the same mesh, in chunks.
    public static partial class CristalLakeBuilder
    {
        const float GroundHalf = 120f, GroundStep = 1.25f;
        const int MacroSize = 1024, ChunkCells = 48;

        static float Smooth(float a, float b, float x) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, x));

        static float SegDistance(float x, float z, Vector3 a, Vector3 b)
        {
            float dx = b.x - a.x, dz = b.z - a.z, len2 = dx * dx + dz * dz;
            float t = len2 < 1e-6f ? 0f : Mathf.Clamp01(((x - a.x) * dx + (z - a.z) * dz) / len2);
            float ex = x - (a.x + dx * t), ez = z - (a.z + dz * t);
            return Mathf.Sqrt(ex * ex + ez * ez);
        }

        static float PatchDistance(float x, float z, L.Patch p)
        {
            float dx = Mathf.Max(0f, Mathf.Max(p.minX - x, x - p.maxX)), dz = Mathf.Max(0f, Mathf.Max(p.minZ - z, z - p.maxZ));
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        static readonly L.Patch CabinRow = new L.Patch(L.CabinWest - 1f, -32f, L.CabinEast + 2f, 32f);

        /// <summary>How far a point is from the nearest flat ground (the trail's edge, a road's, a clearing's, a pad's): 0 on it.</summary>
        static float FlatDistance(float x, float z)
        {
            var p = new Vector3(x, 0f, z);
            float d = Mathf.Max(0f, L.TrailDistance(p) - L.TrailHalf);
            foreach (var r in L.Roads) d = Mathf.Min(d, Mathf.Max(0f, SegDistance(x, z, r.a, r.b) - r.half));
            foreach (var c in L.Clearings) d = Mathf.Min(d, Mathf.Max(0f, Vector2.Distance(new Vector2(x, z), new Vector2(c.centre.x, c.centre.z)) - c.radius));
            foreach (var pad in Pads) d = Mathf.Min(d, PatchDistance(x, z, pad));
            return d;
        }

        static readonly L.Patch[] Pads =
        {
            new L.Patch(L.Lodge.minX - 3f, L.LodgePorch.minZ - 1f, L.Lodge.maxX + 3f, L.Lodge.maxZ + 1f), L.PartyLawn, L.Forecourt, L.Production, L.CampGreen, CabinRow,
            new L.Patch(L.Boathouse.minX - 3f, L.Boathouse.minZ - 3f, L.Boathouse.maxX + 3f, L.Boathouse.maxZ), new L.Patch(L.RangerStation.minX - 3f, L.RangerStation.minZ - 3f, L.RangerStation.maxX + 3f, L.RangerStation.maxZ + 3f),
        };

        /// <summary>The ground's height at a point (the collision matches it to within the grid).</summary>
        internal static float Height(float x, float z)
        {
            var p = new Vector3(x, 0f, z);
            float ring = x * x / (L.TrailA * L.TrailA) + z * z / (L.TrailB * L.TrailB);
            // The woods heave a little (mounds under a metre, never steep); the shore inside the trail barely.
            float heave = (Mathf.PerlinNoise(x * .031f + 3.1f, z * .031f + 7.7f) - .5f) * 1.5f + (Mathf.PerlinNoise(x * .09f + 11f, z * .09f + 2f) - .5f) * .45f;
            float woods = Smooth(.5f, 6f, FlatDistance(x, z));
            float h = heave * woods * (ring < 1f ? .15f : 1f);
            // Outside the fence the ground rises a little into the trees.
            float r = Mathf.Max(Mathf.Abs(x), Mathf.Abs(z));
            h += Smooth(L.Fence + 2f, L.Fence + 16f, r) * 1.6f;
            // The lake: a beach falling to the waterline, a short drop under the swim surface, the deep.
            float e = L.LakeE(p);
            if (e < L.BeachStart)
            {
                float lake;
                if (e >= 1f) lake = Mathf.Lerp(L.WaterY, 0f, (e - 1f) / (L.BeachStart - 1f));
                else if (e >= .94f) lake = Mathf.Lerp(L.SwimTop - .25f, L.WaterY, (e - .94f) / .06f);
                else lake = Mathf.Lerp(L.LakeDeep, L.SwimTop - .25f, Smooth(.55f, .94f, e));
                h = Mathf.Min(h * Smooth(1f, L.BeachStart, e), lake);
            }
            // The creek: a shallow channel with sloping banks you can wade.
            float c = L.CreekDistance(p);
            if (c < L.CreekHalf + 2.6f) h = Mathf.Lerp(L.CreekBed, h, Smooth(L.CreekHalf * .45f, L.CreekHalf + 2.6f, c));
            return h;
        }

        static void Ground()
        {
            var terrain = TerrainMaterial();
            int cells = Mathf.RoundToInt(GroundHalf * 2f / GroundStep);
            var root = Group(groundRoot, "Ground");
            for (int cz = 0; cz < cells; cz += ChunkCells)
                for (int cx = 0; cx < cells; cx += ChunkCells)
                {
                    int nx = Mathf.Min(ChunkCells, cells - cx), nz = Mathf.Min(ChunkCells, cells - cz);
                    var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
                    for (int j = 0; j <= nz; j++)
                        for (int i = 0; i <= nx; i++)
                        {
                            float x = -GroundHalf + (cx + i) * GroundStep, z = -GroundHalf + (cz + j) * GroundStep;
                            v.Add(new Vector3(x, Height(x, z), z));
                            uv.Add(new Vector2((x + GroundHalf) / (GroundHalf * 2f), (z + GroundHalf) / (GroundHalf * 2f)));
                        }
                    for (int j = 0; j < nz; j++)
                        for (int i = 0; i < nx; i++)
                        {
                            int a = j * (nx + 1) + i, b = a + 1, c = a + nx + 1, d = c + 1;
                            // Split each cell along the diagonal that follows the ground (fewer creases on the beach).
                            if (Mathf.Abs(v[a].y - v[d].y) <= Mathf.Abs(v[b].y - v[c].y)) { t.Add(a); t.Add(c); t.Add(d); t.Add(a); t.Add(d); t.Add(b); }
                            else { t.Add(a); t.Add(c); t.Add(b); t.Add(b); t.Add(c); t.Add(d); }
                        }
                    var mesh = new Mesh { name = "Ground" };
                    mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetTriangles(t, 0);
                    mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
                    var go = new GameObject($"Ground {cx / ChunkCells}-{cz / ChunkCells}");
                    go.transform.SetParent(root, false);
                    go.AddComponent<MeshFilter>().sharedMesh = Queue(mesh, $"Ground_{cx}_{cz}");
                    var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = terrain; r.shadowCastingMode = ShadowCastingMode.Off;
                    go.AddComponent<MeshCollider>().sharedMesh = mesh;
                    go.isStatic = true;
                }
            // Past the ground, a dark floor out under the backdrop pines (no collision: the fence keeps everyone in).
            var far = new GeoSet(16f);
            var farMat = Mat("FarForestFloor", new Color(.05f, .045f, .035f), .05f);
            foreach (var (x0, z0, x1, z1) in new[] { (-300f, GroundHalf, 300f, 300f), (-300f, -300f, 300f, -GroundHalf), (-300f, -GroundHalf, -GroundHalf, GroundHalf), (GroundHalf, -GroundHalf, 300f, GroundHalf) })
                far[farMat].Quad(new Vector3(x0, 1.55f, z0), new Vector3(x1, 1.55f, z0), new Vector3(x1, 1.55f, z1), new Vector3(x0, 1.55f, z1), Vector3.up);
            Emit(far, groundRoot, "Far forest floor", ShadowCastingMode.Off, false);
            MudRing();
            log.Add($"ground {cells}x{cells} cells of {GroundStep} m");
        }

        static Material TerrainMaterial()
        {
            var m = Mat("GroundMacro", Color.white, .14f, 0f, Sheet("GroundMacro_v3", MacroSize, MacroSize, GroundMacro, false));
            m.SetTexture("_DetailAlbedoMap", Sheet("GroundDetail_v1", 512, 512, GroundDetail, true));
            m.SetTextureScale("_DetailAlbedoMap", Vector2.one * (GroundHalf * 2f / 5f));
            m.SetFloat("_DetailAlbedoMapScale", 1f);
            m.EnableKeyword("_DETAIL_MULX2");
            // Flint's forest-floor relief (Ground108) as the detail normal: lamp and moonlight pick out grit, roots and ruts.
            m.SetTexture("_DetailNormalMap", FlintMap("Ground108", "Normal")); m.SetFloat("_DetailNormalMapScale", .9f);
            return m;
        }

        // The colour map: forest floor (needles, moss) under the trees, the trail's packed dirt with a worn middle, the roads'
        // ruts, mown grass on the party lawn and the green, sedge on the open shore, black mud at the water, the creek bed.
        static Color[] GroundMacro()
        {
            const int n = MacroSize; float step = GroundHalf * 2f / n;
            var px = new Color[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float wx = -GroundHalf + (x + .5f) * step, wz = -GroundHalf + (y + .5f) * step;
                    var p = new Vector3(wx, 0f, wz);
                    float n1 = Mathf.PerlinNoise(wx * .05f + 5f, wz * .05f + 9f), n2 = Mathf.PerlinNoise(wx * .21f + 31f, wz * .21f + 17f), n3 = Mathf.PerlinNoise(wx * .9f + 3f, wz * .9f + 71f);
                    // (v3, 2026-11-07: the needle bed and moss a third lighter. Under the canopy the floor gets only ambient, and at .15-.2 the
                    // night grade crushed it to flat black in every woods shot; now the litter and moss read without a torch.)
                    var needlesC = Color.Lerp(new Color(.27f, .2f, .135f), new Color(.21f, .16f, .11f), n2) * (.85f + .3f * n3);
                    var mossC = Color.Lerp(new Color(.15f, .19f, .09f), new Color(.21f, .24f, .12f), n3);
                    var c = Color.Lerp(needlesC, mossC, Smooth(.48f, .7f, n1));
                    float ring = wx * wx / (L.TrailA * L.TrailA) + wz * wz / (L.TrailB * L.TrailB);
                    if (ring < 1f) c = Color.Lerp(new Color(.14f, .16f, .09f), new Color(.19f, .18f, .11f), n2) * (.85f + .3f * n3);   // sedge on the shore
                    // Grass on the party lawn, the camp green and the clearings.
                    float lawn = 0f;
                    if (L.PartyLawn.Contains(p) || L.CampGreen.Contains(p)) lawn = 1f;
                    foreach (var cl in L.Clearings) lawn = Mathf.Max(lawn, 1f - Smooth(cl.radius - 2.5f, cl.radius + 1f, Vector2.Distance(new Vector2(wx, wz), new Vector2(cl.centre.x, cl.centre.z))));
                    if (lawn > 0f) c = Color.Lerp(c, Color.Lerp(new Color(.15f, .2f, .09f), new Color(.2f, .23f, .12f), n2) * (.9f + .2f * n3), lawn * .9f);
                    // Roads and paths: dirt and gravel with two darker ruts on the roads wide enough for a truck.
                    foreach (var r in L.Roads)
                    {
                        float d = SegDistance(wx, wz, r.a, r.b);
                        float edge = 1f - Smooth(r.half - .4f, r.half + .3f + n3 * .4f, d);
                        if (edge <= 0f) continue;
                        var dirt = Color.Lerp(new Color(.3f, .26f, .21f), new Color(.26f, .22f, .17f), n2) * (.88f + .24f * n3);
                        if (r.half > 2f && Mathf.Abs(d - r.half * .5f) < .35f) dirt *= .7f;
                        c = Color.Lerp(c, dirt, edge);
                    }
                    // The trail: packed dirt, paler and smoother down the worn middle.
                    {
                        float d = L.TrailDistance(p);
                        float edge = 1f - Smooth(L.TrailHalf - .5f, L.TrailHalf + .35f + n3 * .45f, d);
                        if (edge > 0f)
                        {
                            var dirt = Color.Lerp(new Color(.36f, .29f, .21f), new Color(.29f, .23f, .17f), n2) * (.9f + .2f * n3);
                            dirt = Color.Lerp(dirt, dirt * 1.12f, 1f - Smooth(0f, L.TrailHalf * .6f, d));
                            c = Color.Lerp(c, dirt, edge);
                        }
                    }
                    // Pads round the buildings: trampled dirt.
                    foreach (var pad in Pads)
                    {
                        if (pad.minX == L.PartyLawn.minX && pad.maxZ == L.PartyLawn.maxZ) continue;
                        if (pad.minX == L.CampGreen.minX && pad.maxX == L.CampGreen.maxX) continue;
                        float d = PatchDistance(wx, wz, pad);
                        if (d < 1.5f) c = Color.Lerp(c, new Color(.24f, .2f, .15f) * (.85f + .3f * n3), (1f - d / 1.5f) * .7f);
                    }
                    // Mud at the water's edge and on the lake bed; the creek bed.
                    float e = L.LakeE(p);
                    if (e < 1.14f) c = Color.Lerp(c, new Color(.1f, .085f, .065f) * (.85f + .3f * n3), 1f - Smooth(1.04f, 1.14f, e));
                    if (e < .97f) c = new Color(.05f, .05f, .045f);
                    float creek = L.CreekDistance(p);
                    if (creek < L.CreekHalf + 1.4f) c = Color.Lerp(c, new Color(.08f, .075f, .06f), 1f - Smooth(L.CreekHalf * .6f, L.CreekHalf + 1.4f, creek));
                    c *= 1.35f;   // a moonlit night with no streetlights: the ground has to read
                    c.a = 1f;
                    px[y * n + x] = c;
                }
            return px;
        }

        /// <summary>Grey around the middle (the detail multiplies x2): needles, twigs and grit, tiling.</summary>
        static Color[] GroundDetail()
        {
            const int n = 512; var px = new Color[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = x / (float)n, v = y / (float)n;
                    float clumps = Mathf.PerlinNoise(u * 6f, v * 6f) - .5f, fine = Mathf.PerlinNoise(u * 48f + 3f, v * 48f + 9f) - .5f, speck = Hash(x, y, 413) - .5f;
                    // Needles: short dark strokes in every direction.
                    float strokes = 0f;
                    for (int k = 0; k < 3; k++)
                    {
                        float a = Hash(x / 6, y / 6, 500 + k) * Mathf.PI;
                        float s = Mathf.Abs(Mathf.Sin((u * Mathf.Cos(a) + v * Mathf.Sin(a)) * 420f + k));
                        strokes += s > .96f ? .5f : 0f;
                    }
                    float g = .5f + clumps * .22f + fine * .18f + speck * .08f - strokes * .12f;
                    px[y * n + x] = new Color(g, g, g * .97f);
                }
            return px;
        }

        // Black wet mud round the shore (only the mud, the carpet and the dock are wet), following the beach just above the ground.
        static void MudRing()
        {
            var g = new Geo(3f);
            const int seg = 160; float[] es = { .985f, 1.02f, 1.06f, 1.1f };
            var rings = new List<Vector3[]>();
            foreach (float e in es)
            {
                var ring = new Vector3[seg];
                for (int i = 0; i < seg; i++)
                {
                    float a = i / (float)seg * Mathf.PI * 2f;
                    float ee = e + (e > 1.08f ? (Mathf.PerlinNoise(a * 3f, 1.7f) - .5f) * .05f : 0f);
                    float x = Mathf.Cos(a) * L.LakeA * ee, z = Mathf.Sin(a) * L.LakeB * ee;
                    ring[i] = new Vector3(x, Height(x, z) + .025f, z);
                }
                rings.Add(ring);
            }
            for (int k = 0; k + 1 < rings.Count; k++)
                for (int i = 0; i < seg; i++)
                {
                    int j = (i + 1) % seg;
                    var a = rings[k][i]; var b = rings[k][j]; var c = rings[k + 1][j]; var d = rings[k + 1][i];
                    if (InDockOrBoathouse(a) || InDockOrBoathouse(c)) continue;
                    g.Quad(a, b, c, d, Vector3.up);
                }
            var set = new GeoSet(3f); set.parts[wetMud] = g;
            Emit(set, groundRoot, "Shore mud", ShadowCastingMode.Off);
        }

        static bool InDockOrBoathouse(Vector3 p) => L.Boathouse.Contains(p, .5f) || L.DockWalk.Contains(p, .5f);

        // ---------------------------------------------------------------- the lake

        static void Lake()
        {
            var water = LakeWaterMaterial();
            var g = new Geo(8f);
            const int seg = 128;
            var centre = new Vector3(0f, L.WaterY, 0f);
            // Rings out to just past the shore (where the beach rises over the water and hides its edge).
            float[] es = { 0f, .35f, .7f, .9f, 1f, 1.035f };
            for (int k = 0; k + 1 < es.Length; k++)
                for (int i = 0; i < seg; i++)
                {
                    float a0 = i / (float)seg * Mathf.PI * 2f, a1 = (i + 1) / (float)seg * Mathf.PI * 2f;
                    Vector3 P(float e, float a) => new Vector3(Mathf.Cos(a) * L.LakeA * e, L.WaterY, Mathf.Sin(a) * L.LakeB * e);
                    if (k == 0) g.Tri(centre, P(es[1], a0), P(es[1], a1), Vector3.up);
                    else g.Quad(P(es[k], a0), P(es[k], a1), P(es[k + 1], a1), P(es[k + 1], a0), Vector3.up);
                }
            var go = new GameObject("Lake water");
            go.transform.SetParent(lakeRoot, false);
            go.AddComponent<MeshFilter>().sharedMesh = Queue(g.ToMesh("Lake water"), "Lake_water");
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = water; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            go.isStatic = true;

            // The swim surface: strips of solid box whose tops sit under the waterline (swimmers stand on them), inscribed in the
            // shoreline. Bots treat it as slow ground.
            var swim = Group(lakeRoot, "Swim surface (SwimWater strips)");
            const float strip = 1.5f; float bz = L.LakeB * .995f, ax = L.LakeA * .995f;
            int strips = 0;
            for (float z0 = -bz; z0 < bz - .01f; z0 += strip)
            {
                float z1 = Mathf.Min(bz, z0 + strip);
                float zm = Mathf.Max(Mathf.Abs(z0), Mathf.Abs(z1));
                float half = ax * Mathf.Sqrt(Mathf.Max(0f, 1f - zm * zm / (bz * bz)));
                if (half < 1.5f) continue;
                var s = new GameObject("Swim strip " + ++strips);
                s.transform.SetParent(swim, false);
                // Solid down to below the lake bed, so the bed under the water never bakes as walkable ground.
                const float depth = 4.8f;
                s.transform.position = new Vector3(0f, L.SwimTop - depth * .5f, (z0 + z1) * .5f);
                var box = s.AddComponent<BoxCollider>(); box.size = new Vector3(half * 2f, depth, z1 - z0);
                var w = s.AddComponent<SwimWater>(); w.waterline = L.WaterY; w.shallowFloor = L.WaterY - 2.2f; w.deepFloor = L.WaterY - 2.2f; w.slowForBots = true;
                // (The floor was SwimTop - .3, half a metre under the waterline: the body could only sink that far, so swimmers rode hip-high.)
                s.isStatic = true;
            }
            log.Add($"lake swim strips {strips}");

            // The creek's water, a dark ribbon down the channel (wading depth: no swimming).
            var creek = new Geo(4f);
            var cw = CreekWaterMaterial();
            for (int i = 0; i + 1 < L.Creek.Length; i++)
            {
                var a = L.Creek[i]; var b = L.Creek[i + 1];
                var dir = (b - a).normalized; var side = Vector3.Cross(Vector3.up, dir) * (L.CreekHalf * .85f);
                var y = Vector3.up * L.CreekWater;
                var a0 = a + y - side; var a1 = a + y + side; var b0 = b + y - side; var b1 = b + y + side;
                // Overlap the joints so the ribbon has no gaps at the bends.
                creek.Quad(a0 - dir * 1.2f, a1 - dir * 1.2f, b1 + dir * 1.2f, b0 + dir * 1.2f, Vector3.up);
            }
            var cgo = new GameObject("Creek water"); cgo.transform.SetParent(lakeRoot, false);
            cgo.AddComponent<MeshFilter>().sharedMesh = Queue(creek.ToMesh("Creek water"), "Creek_water");
            var cr = cgo.AddComponent<MeshRenderer>(); cr.sharedMaterial = cw; cr.shadowCastingMode = ShadowCastingMode.Off; cgo.isStatic = true;
            // Reeds along the shore and the creek.
            var reeds = new GeoSet(1f); var reed = Mat("Reeds", new Color(.2f, .22f, .12f), .1f);
            for (int i = 0; i < 520; i++)
            {
                float a = Rand(0f, Mathf.PI * 2f), e = Rand(.99f, 1.06f);
                var p = new Vector3(Mathf.Cos(a) * L.LakeA * e, 0f, Mathf.Sin(a) * L.LakeB * e);
                if (InDockOrBoathouse(p) || L.PartyLawn.Contains(p, -2f) || L.TrailDistance(p) < L.TrailHalf + 1f || Mathf.PerlinNoise(a * 4f, 3.3f) < .42f) continue;
                p.y = Height(p.x, p.z);
                for (int k = 0; k < 3; k++)
                {
                    var foot = p + new Vector3(Rand(-.3f, .3f), 0f, Rand(-.3f, .3f));
                    var tip = foot + new Vector3(Rand(-.15f, .15f), Rand(.8f, 1.5f), Rand(-.15f, .15f));
                    reeds[reed].Tri(foot + Vector3.right * .03f, foot - Vector3.right * .03f, tip, Vector3.forward);
                    reeds[reed].Tri(foot + Vector3.forward * .03f, foot - Vector3.forward * .03f, tip, Vector3.right);
                }
            }
            Emit(reeds, lakeRoot, "Shore reeds", ShadowCastingMode.Off);
        }

        static Material LakeWaterMaterial()
        {
            // The lake gets its own shader: the far treeline and the moon reflected in it (Shaders/LakeWater.shader).
            var m = WaterMaterial("CL_LakeWater", new Vector4(0f, 0f, 3.2f, 0f), 1.1f,
                new Color(.02f, .035f, .05f), new Color(.004f, .012f, .022f), new Color(.03f, .05f, .08f), new Color(.07f, .09f, .13f));
            var lake = Shader.Find("ProjectHollywood/Lake water");
            if (!lake) { log.Add("WARN no lake water shader"); return m; }
            m.shader = lake;
            m.SetVector("_Shore", new Vector4(L.TrailA + 6f, L.TrailB + 6f, 15f, 0f)); m.SetColor("_TreeColor", new Color(.004f, .006f, .008f)); m.SetFloat("_MoonGlow", .35f);
            m.SetFloat("_RippleScale", .95f); m.SetFloat("_RippleStrength", .16f);
            ConfigureRowboatWaterMask(m);
            EditorUtility.SetDirty(m);
            return m;
        }
        static Material CreekWaterMaterial() => WaterMaterial("CL_CreekWater", new Vector4(0f, 0f, .25f, 0f), 2.2f,
            new Color(.05f, .06f, .05f), new Color(.01f, .015f, .015f), new Color(.03f, .05f, .08f), new Color(.07f, .09f, .13f));

        static Material WaterMaterial(string name, Vector4 depthPlane, float murk, Color shallow, Color body, Color zenith, Color horizon)
        {
            string path = Mats + "/" + name + ".mat";
            var shader = Shader.Find("ProjectHollywood/Pool water") ?? throw new System.InvalidOperationException("Pool water shader missing");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
            m.shader = shader; m.shaderKeywords = new string[0]; m.renderQueue = -1;
            var ripples = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Project/FreakwoodHills/Generated/Textures/FH_WaterRipples_v1_Normal.png");
            if (ripples) m.SetTexture("_Ripples", ripples); else log.Add("WARN no ripple normals for the water");
            m.SetColor("_Zenith", zenith); m.SetColor("_Horizon", horizon);
            m.SetVector("_DepthPlane", depthPlane);
            m.SetFloat("_Murk", murk); m.SetColor("_Shallow", shallow); m.SetColor("_Body", body);
            EditorUtility.SetDirty(m);
            return m;
        }
    }
}
#endif
