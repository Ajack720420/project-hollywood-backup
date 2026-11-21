#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using W = ProjectHollywood.Gameplay.HangoutWorldLayout;

namespace ProjectHollywood.Editor.HangoutWorld
{
    // The ground: 128 m chunks along every corridor and round the hub, each one mesh and one mesh collider, heights from
    // HangoutWorldLayout.GroundHeight. Chunks near a road are an 8 m grid, the rest 16 m; a fine chunk's edge vertices next to a
    // coarse neighbour are pinned to the coarse line so there are no cracks. Normals come from the height grid with a border,
    // so lighting runs on unbroken across chunk edges. The surface blend (grass, dirt, snow, sand) and the dryness ride in
    // the vertex colour and UV1 for the World Ground shader, smoothed along the road so lands fade into each other.
    public static partial class HangoutWorldBuilder
    {
        const float ChunkSize = 128f, FineStep = 8f, CoarseStep = 16f;
        static Material groundMat;

        static void GroundMaterial()
        {
            string path = Mats + "/HW_Ground.mat";
            var shader = Shader.Find("ProjectHollywood/World Ground");
            if (!shader) { log.Add("WARN World Ground shader missing: plain lit ground"); groundMat = Mat("GroundFallback", new Color(.3f, .34f, .26f), .1f); return; }
            groundMat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!groundMat) { groundMat = new Material(shader); AssetDatabase.CreateAsset(groundMat, path); }
            groundMat.shader = shader;
            groundMat.SetTexture("_GrassMap", Tex(EnvTex + "LivingLawn/LivingLawn_BaseColor.png"));
            groundMat.SetTexture("_GrassNormal", Normal(EnvTex + "LivingLawn/Grass001_1K-JPG_NormalGL.jpg"));
            // Fine crushed slate gravel/loam instead of chunky boulder cobbles or bright orange leaf-litter mud.
            groundMat.SetTexture("_DirtMap", Tex(WpTex + "Rock022/Rock022_1K-JPG_Color.jpg"));
            groundMat.SetTexture("_DirtNormal", Normal(FlintTex + "Flint_Ground068_Normal.jpg"));
            groundMat.SetTexture("_SnowMap", Tex(WpTex + "Snow010A/Snow010A_1K-JPG_Color.jpg"));
            groundMat.SetTexture("_SnowNormal", Normal(WpTex + "Snow010A/Snow010A_1K-JPG_NormalGL.jpg"));
            groundMat.SetTexture("_SandMap", Tex(FlintTex + "Flint_Ground068_Color.jpg"));
            groundMat.SetTexture("_SandNormal", Normal(FlintTex + "Flint_Ground068_Normal.jpg"));
            groundMat.SetTexture("_RockMap", Tex(WpTex + "Rock022/Rock022_1K-JPG_Color.jpg"));
            groundMat.SetTexture("_RockNormal", Normal(WpTex + "Rock022/Rock022_1K-JPG_NormalGL.jpg"));
            groundMat.SetColor("_GrassTint", new Color(.46f, .49f, .52f)); groundMat.SetColor("_DryTint", new Color(.54f, .52f, .50f));
            groundMat.SetColor("_DirtTint", new Color(.42f, .44f, .45f)); groundMat.SetColor("_SnowTint", new Color(.86f, .89f, .92f));
            groundMat.SetColor("_SandTint", new Color(.68f, .69f, .67f)); groundMat.SetColor("_RockTint", new Color(.52f, .54f, .57f));
            groundMat.SetFloat("_Tiling", 4.5f); groundMat.SetFloat("_BumpScale", .84f);
            groundMat.SetFloat("_Smoothness", .14f); groundMat.SetFloat("_SnowSmoothness", .44f);
            groundMat.enableInstancing = true;
            EditorUtility.SetDirty(groundMat);
        }

        static long ChunkKey(int x, int z) => ((long)x << 32) ^ (uint)z;

        // Which chunks exist and how fine each is (0 = none, 1 = coarse, 2 = fine).
        static Dictionary<long, int> ChunkPlan()
        {
            var plan = new Dictionary<long, int>();
            W.MapBounds(out var min, out float span);
            int x0 = Mathf.FloorToInt(min.x / ChunkSize) - 1, x1 = Mathf.CeilToInt((min.x + span) / ChunkSize) + 1;
            int z0 = Mathf.FloorToInt(min.y / ChunkSize) - 1, z1 = Mathf.CeilToInt((min.y + span) / ChunkSize) + 1;
            float half = ChunkSize * .5f, corner = ChunkSize * .7072f;
            for (int cx = x0; cx <= x1; cx++)
                for (int cz = z0; cz <= z1; cz++)
                {
                    float x = (cx + .5f) * ChunkSize, z = (cz + .5f) * ChunkSize;
                    var near = W.Nearest(x, z, W.CorridorHalfWidth + 400f);
                    if (near.road < -1 || near.distance > W.CorridorHalfWidth + 90f + corner) continue;
                    plan[ChunkKey(cx, cz)] = near.distance < 170f + corner ? 2 : 1;
                }
            return plan;
        }

        static void Terrain()
        {
            var plan = ChunkPlan();
            var groups = new Dictionary<string, Transform>();
            int fine = 0, coarse = 0; long verts = 0;
            foreach (var kv in plan)
            {
                int cx = (int)(kv.Key >> 32), cz = (int)(uint)kv.Key;
                float ox = cx * ChunkSize, oz = cz * ChunkSize;
                bool isFine = kv.Value == 2;
                float step = isFine ? FineStep : CoarseStep;
                int n = Mathf.RoundToInt(ChunkSize / step);
                // Heights on the grid plus a one-vertex border (for normals).
                var h = new float[n + 3, n + 3];
                var nears = new W.Near[n + 1, n + 1];
                for (int i = -1; i <= n + 1; i++)
                    for (int j = -1; j <= n + 1; j++)
                    {
                        float x = ox + i * step, z = oz + j * step;
                        var near = W.Nearest(x, z);
                        h[i + 1, j + 1] = W.GroundHeight(x, z, near);
                        if (i >= 0 && i <= n && j >= 0 && j <= n) nears[i, j] = near;
                    }
                // A fine chunk next to a coarse one: pin its odd edge vertices to the coarse edge's straight line.
                if (isFine)
                {
                    bool Coarse(int dx, int dz) => plan.TryGetValue(ChunkKey(cx + dx, cz + dz), out int r) && r == 1;
                    if (Coarse(-1, 0)) for (int j = 1; j < n; j += 2) h[1, j + 1] = (h[1, j] + h[1, j + 2]) * .5f;
                    if (Coarse(1, 0)) for (int j = 1; j < n; j += 2) h[n + 1, j + 1] = (h[n + 1, j] + h[n + 1, j + 2]) * .5f;
                    if (Coarse(0, -1)) for (int i = 1; i < n; i += 2) h[i + 1, 1] = (h[i, 1] + h[i + 2, 1]) * .5f;
                    if (Coarse(0, 1)) for (int i = 1; i < n; i += 2) h[i + 1, n + 1] = (h[i, n + 1] + h[i + 2, n + 1]) * .5f;
                }
                var positions = new List<Vector3>((n + 1) * (n + 1));
                var normals = new List<Vector3>(positions.Capacity);
                var colors = new List<Color32>(positions.Capacity);
                var dry = new List<Vector2>(positions.Capacity);
                for (int j = 0; j <= n; j++)
                    for (int i = 0; i <= n; i++)
                    {
                        positions.Add(new Vector3(i * step, h[i + 1, j + 1], j * step));
                        float dx = h[i + 2, j + 1] - h[i, j + 1], dz = h[i + 1, j + 2] - h[i + 1, j];
                        normals.Add(new Vector3(-dx, 2f * step, -dz).normalized);
                        var (c, d, field) = GroundMix(ox + i * step, oz + j * step, nears[i, j], h[i + 1, j + 1]);
                        colors.Add(c); dry.Add(new Vector2(d, field));
                    }
                var tris = new List<int>(n * n * 6);
                for (int j = 0; j < n; j++)
                    for (int i = 0; i < n; i++)
                    {
                        int a = j * (n + 1) + i, b = a + 1, c = a + n + 1, d = c + 1;
                        // Split each cell along the diagonal that best follows the ground.
                        if (Mathf.Abs(positions[a].y - positions[d].y) < Mathf.Abs(positions[b].y - positions[c].y)) { tris.Add(a); tris.Add(c); tris.Add(d); tris.Add(a); tris.Add(d); tris.Add(b); }
                        else { tris.Add(a); tris.Add(c); tris.Add(b); tris.Add(b); tris.Add(c); tris.Add(d); }
                    }
                var mesh = new Mesh { indexFormat = IndexFormat.UInt16 };
                mesh.SetVertices(positions); mesh.SetNormals(normals); mesh.SetColors(colors); mesh.SetUVs(1, dry); mesh.SetTriangles(tris, 0);
                mesh.RecalculateBounds();
                // Tangents along +X for the normal maps (the shader projects its UVs from world X/Z).
                var tangents = new Vector4[positions.Count];
                // (Unity's bitangent is cross(normal, tangent) * w: w = -1 points it along +Z, the shader's V.)
                for (int k = 0; k < tangents.Length; k++) { var t = Vector3.Cross(normals[k], Vector3.forward).normalized; tangents[k] = new Vector4(t.x, t.y, t.z, -1f); }
                mesh.tangents = tangents;
                string region = RegionOf(ox + ChunkSize * .5f, oz + ChunkSize * .5f);
                if (!groups.TryGetValue(region, out var group)) groups[region] = group = Group(groundRoot, "Ground " + region);
                Queue(mesh, "Ground_" + region, $"Ground_{cx}_{cz}");
                var go = new GameObject($"Ground {cx},{cz}");
                go.transform.SetParent(group, false); go.transform.position = new Vector3(ox, 0f, oz);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = groundMat; r.shadowCastingMode = ShadowCastingMode.Off;
                go.AddComponent<MeshCollider>().sharedMesh = mesh;
                Static(go);
                if (isFine) fine++; else coarse++;
                verts += positions.Count;
            }
            log.Add($"ground: {fine} fine and {coarse} coarse chunks, {verts:N0} vertices");
        }

        static string RegionOf(float x, float z)
        {
            if (W.InHubZone(x, z)) return "Hub";
            var near = W.Nearest(x, z);
            return near.road >= 0 ? W.Roads[near.road].destinationLabel.Replace(" ", "") : "Hub";
        }

        // The surface at a ground point: land weights smoothed along the road, gravel/slush verges, valley mud, forest canopy
        // darkening, and field-furrow weights in farmland/orange groves. Returns vertex colour (R dirt, G snow, B sand, A shade),
        // dryness (UV1.x) and field furrow strength (UV1.y).
        static (Color32 color, float dry, float field) GroundMix(float x, float z, W.Near near, float height)
        {
            float dirt = 0f, snow = 0f, sandW = 0f, dry = 0f, field = 0f, denseWoods = 0f, swampW = 0f, coastalW = 0f, railW = 0f, weight = 0f;
            void AddLand(W.Land land, float w)
            {
                var info = W.Info(land);
                dirt += (info.ground == W.Ground.Dirt ? 1f : 0f) * w; snow += (info.ground == W.Ground.Snow ? 1f : 0f) * w;
                sandW += (info.ground == W.Ground.Sand ? 1f : 0f) * w; dry += info.dry * w;
                if (land == W.Land.Farmland || land == W.Land.OrangeGroves) field += w;
                if (info.treeDensity >= 50f) denseWoods += w;
                if (land == W.Land.Swamp) swampW += w;
                if (land == W.Land.CoastalHills) coastalW += w;
                if (land == W.Land.RailYards || land == W.Land.RunDownStrip) railW += w;
                weight += w;
            }
            if (near.road >= 0 && !W.InHubZone(x, z))
            {
                var road = W.Roads[near.road];
                for (int k = -3; k <= 3; k++) AddLand(road.LandAt(near.s + k * 45f), 1f - Mathf.Abs(k) * .2f);
            }
            else AddLand(W.Land.Hub, 1f);
            dirt /= weight; snow /= weight; sandW /= weight; dry /= weight; field /= weight;
            denseWoods /= weight; swampW /= weight; coastalW /= weight; railW /= weight;

            // Broad multi-cell organic noise for natural biome variation (eliminates flat monochrome carpets).
            float patch = W.Hash01(Mathf.FloorToInt(x / 23f), Mathf.FloorToInt(z / 23f), 77);
            float patch2 = W.Hash01(Mathf.FloorToInt(x / 47f), Mathf.FloorToInt(z / 47f), 79);
            float micro = W.Hash01(Mathf.FloorToInt(x / 11f), Mathf.FloorToInt(z / 11f), 78);

            // Overgrown wild grass breaks up Rail Yards & Run-Down Strip while keeping crushed cinder ballast directly beneath the 3 rail tracks.
            if (railW > .1f)
            {
                float ballast = near.distance > 41f && near.distance < 68f ? .82f : Mathf.Lerp(.34f, .68f, patch2);
                dirt *= Mathf.Lerp(1f, ballast, railW);
            }
            // Deep woods & swamp get patchy dark organic forest loam woven through lush mossy grass (never a solid brown floor).
            if (denseWoods > .2f && snow < .2f) dirt = Mathf.Max(dirt, denseWoods * Mathf.SmoothStep(.38f, .88f, patch) * .36f);
            // California Coastal Hills: sage-green chaparral hillsides with patchy pale limestone sand on sun-baked shoulders.
            if (coastalW > .1f) sandW = Mathf.Max(sandW, coastalW * Mathf.SmoothStep(.42f, .92f, patch2) * .42f);

            // Crisp narrow cool-gravel road verge right next to the paving (not a wide smear of brown mud).
            float verge = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(near.halfPaved + .3f, near.halfPaved + 2.8f, near.distance));
            float slushEdge = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(near.halfPaved + .2f, near.halfPaved + 2.8f, near.distance));
            dirt = Mathf.Max(dirt, verge * .54f * (1f - snow) * (1f - sandW * .6f));
            snow *= 1f - slushEdge * .48f;
            dirt = Mathf.Max(dirt, slushEdge * .38f * (1f - snow));

            // River valleys & swamp banks: wet dark silt/stone right down near the waterline, keeping lush grassy upper slopes.
            float valley = near.road >= 0 ? W.ValleyDepth(W.Roads[near.road], near.s) : 0f;
            if (valley > 2.2f) dirt = Mathf.Max(dirt, Mathf.Clamp01((valley - 2.2f) / 6.5f) * (1f - snow) * (1f - sandW * .75f) * .68f);
            if (swampW > .2f && near.distance > near.halfPaved + 3.5f)
                dirt = Mathf.Max(dirt, swampW * Mathf.Clamp01((near.distance - near.halfPaved - 3.5f) / 6f) * .52f);

            // Keep tilled furrows cleanly outside the road verge and fence line.
            field *= Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(near.halfPaved + 12f, near.halfPaved + 24f, near.distance));
            dirt = Mathf.Clamp01(dirt + (patch - .5f) * .18f * (1f - snow));

            // Ambient shading: natural ditch & canopy depth without crushing open meadows/forests dark.
            float bright = Mathf.Lerp(.86f, 1.02f, micro);
            if (near.distance < near.halfPaved + 2.2f) bright *= .86f;
            if (valley > 1.5f) bright *= Mathf.Lerp(1f, .78f, Mathf.Clamp01(valley / 12f));
            if (swampW > .1f && near.distance > near.halfPaved + 3f) bright *= Mathf.Lerp(1f, .78f, swampW);
            if (denseWoods > .2f && near.distance > near.halfPaved + 14f) bright *= Mathf.Lerp(1f, .86f, denseWoods * (1f - snow * .6f));
            return (new Color32((byte)(dirt * 255f), (byte)(snow * 255f), (byte)(sandW * 255f), (byte)(Mathf.Clamp01(bright) * 255f)),
                Mathf.Clamp01(dry + (patch - .5f) * .20f), Mathf.Clamp01(field));
        }
    }
}
#endif
