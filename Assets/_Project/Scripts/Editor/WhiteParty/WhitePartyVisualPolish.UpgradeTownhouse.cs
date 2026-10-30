#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.WhiteParty
{
    // 2026-10-29 model upgrade, round 2: the party townhouse's back and sides (the winter garden, the fire escape, the
    // west lane). The shell's "TownhousePortlandStone" borrowed the brownstone concrete (Concrete035) tinted cream, so
    // every undressed face read as dark camouflage with bare punched holes, while the street front is fully dressed.
    //   - PortlandAshlar: a generated 2.4 m tile (the shell's Mb UV tile) of pale limestone blocks in 0.6 m courses,
    //     1.2 m long and staggered, with recessed lime joints, from the Marble012 set; plus its normal map.
    //   - Rear dressing: openings are found by rasterising the shell's own coplanar faces (no hand-kept coordinates);
    //     each gets a limestone architrave, a sill (windows) and a capped head, all carrying snow; string courses at
    //     the floor lines break round the openings; a stepped cornice and long-and-short quoins finish each face.
    public static partial class WhitePartyVisualPolish
    {
        const string AshlarFolder = WhitePartyBuilder.AssetRoot + "/ModelUpgrade/Textures";
        const string AshlarColor = AshlarFolder + "/PortlandAshlar_Color.png", AshlarNormal = AshlarFolder + "/PortlandAshlar_NormalGL.png";

        /// <summary>Gives the townhouse shell stone its ashlar maps (called by the building pass too, which rebuilds
        /// this material from CastStone on every run).</summary>
        public static Material PortlandAshlar(Material m) => PortlandAshlar(m, 2.4f, new Color(.97f, .95f, .92f));

        /// <summary><paramref name="uvTile"/>: metres per UV unit on the meshes using <paramref name="m"/> (the texture is 2.4 m).</summary>
        public static Material PortlandAshlar(Material m, float uvTile, Color tint)
        {
            if (!File.Exists(AshlarColor) || !File.Exists(AshlarNormal)) GenerateAshlar();
            var color = AssetDatabase.LoadAssetAtPath<Texture2D>(AshlarColor); var normal = AssetDatabase.LoadAssetAtPath<Texture2D>(AshlarNormal);
            if (!color || !normal) throw new InvalidOperationException("Portland ashlar textures did not import.");
            m.SetTexture("_BaseMap", color); m.SetTextureScale("_BaseMap", Vector2.one * (uvTile / 2.4f)); m.SetColor("_BaseColor", tint);
            m.SetTexture("_BumpMap", normal); m.SetFloat("_BumpScale", 1f); m.EnableKeyword("_NORMALMAP");
            m.SetTexture("_MetallicGlossMap", null); m.DisableKeyword("_METALLICSPECGLOSSMAP"); m.SetFloat("_Smoothness", .24f); m.SetFloat("_Metallic", 0);
            m.SetTexture("_OcclusionMap", null); m.DisableKeyword("_OCCLUSIONMAP");
            EditorUtility.SetDirty(m); return m;
        }

        static void GenerateAshlar()
        {
            Ensure(AshlarFolder);
            string marble = WhitePartyBuilder.TextureRoot + "/Marble012/";
            var src = new Texture2D(2, 2); src.LoadImage(File.ReadAllBytes(marble + "Marble012_1K-JPG_Color.jpg"));
            var srcN = new Texture2D(2, 2); srcN.LoadImage(File.ReadAllBytes(marble + "Marble012_1K-JPG_NormalGL.jpg"));
            int sw = src.width, sh = src.height; var sp = src.GetPixels32(); var spn = srcN.GetPixels32();
            const int N = 1024, Course = 256, Block = 512, Joint = 2;   // 1024 px = 2.4 m: courses 0.6 m, blocks 1.2 m, joints ~6 mm
            var height = new float[N * N]; var albedo = new Color[N * N]; var detail = new Vector2[N * N];
            for (int y = 0; y < N; y++)
            {
                int course = y / Course, ly = y % Course;
                for (int x = 0; x < N; x++)
                {
                    int xo = (x + (course % 2) * Block / 2) % N, block = xo / Block, lx = xo % Block;
                    int id = course * 7 + block * 13 + 5;
                    float r1 = SdfMesher.Hash(id, 1, 3), r2 = SdfMesher.Hash(id, 9, 4), r3 = SdfMesher.Hash(id, 2, 8);
                    int sx = ((int)(r1 * sw) + lx) % sw, sy = ((int)(r2 * sh) + ly) % sh;
                    Color c = sp[sy * sw + sx];
                    // Warm the cool marble towards Portland stone; each block a slightly different bed; a little dirt at each bed's foot.
                    float tone = .9f + .14f * r3 - .05f * (1f - ly / (float)Course) * (1f - ly / (float)Course);
                    c = new Color(c.r * 1.08f * tone, c.g * 1.0f * tone, c.b * .84f * tone);
                    float d = Mathf.Min(Mathf.Min(lx, Block - 1 - lx), Mathf.Min(ly, Course - 1 - ly));
                    float h = d < Joint ? 0f : Mathf.Clamp01((d - Joint) / 5f);
                    if (d < Joint) c = new Color(.56f, .53f, .48f);
                    else if (h < 1f) c *= .86f + .14f * h;
                    albedo[y * N + x] = c; height[y * N + x] = h;
                    var n = spn[sy * sw + sx]; detail[y * N + x] = new Vector2(n.r / 255f * 2f - 1f, n.g / 255f * 2f - 1f) * .45f;
                }
            }
            var color = new Texture2D(N, N, TextureFormat.RGB24, true); color.SetPixels(albedo); color.Apply();
            var normals = new Color[N * N];
            for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
            {
                float dx = height[y * N + (x + 1) % N] - height[y * N + (x + N - 1) % N], dy = height[((y + 1) % N) * N + x] - height[((y + N - 1) % N) * N + x];
                var n = new Vector3(-dx * 2.2f + detail[y * N + x].x, -dy * 2.2f + detail[y * N + x].y, 1f).normalized;
                normals[y * N + x] = new Color(n.x * .5f + .5f, n.y * .5f + .5f, n.z * .5f + .5f);
            }
            var normal = new Texture2D(N, N, TextureFormat.RGB24, true); normal.SetPixels(normals); normal.Apply();
            File.WriteAllBytes(AshlarColor, color.EncodeToPNG()); File.WriteAllBytes(AshlarNormal, normal.EncodeToPNG());
            Object.DestroyImmediate(color); Object.DestroyImmediate(normal); Object.DestroyImmediate(src); Object.DestroyImmediate(srcN);
            AssetDatabase.ImportAsset(AshlarColor); AssetDatabase.ImportAsset(AshlarNormal);
            foreach (var (path, isNormal) in new[] { (AshlarColor, false), (AshlarNormal, true) })
            {
                var ti = (TextureImporter)AssetImporter.GetAtPath(path);
                ti.textureType = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default; ti.sRGBTexture = !isNormal;
                ti.wrapMode = TextureWrapMode.Repeat; ti.anisoLevel = 4; ti.maxTextureSize = 1024; ti.SaveAndReimport();
            }
        }

        static void UpgradeTownhouseRear()
        {
            var shell = sources.FirstOrDefault(r => r.name == "Limestone facade" && r.transform.parent && r.transform.parent.name == "07 Diddy's townhouse")
                ?? throw new InvalidOperationException("Townhouse shell not found.");
            PortlandAshlar(shell.sharedMaterial);
            var trim = Original("LimestoneTrim"); var snow = Original("Snow");
            var stone = new PropMesh(); var snowed = new PropMesh();
            var mesh = shell.GetComponent<MeshFilter>().sharedMesh; var T = shell.transform.localToWorldMatrix;
            var verts = mesh.vertices.Select(p => T.MultiplyPoint3x4(p)).ToArray(); var tris = mesh.triangles;
            var bounds = shell.bounds; int openings = 0;
            foreach (var outward in new[] { Vector3.forward, Vector3.right, Vector3.left })
            {
                var u = Vector3.Cross(Vector3.up, outward);   // to the right, seen from outside
                float extreme = outward.x + outward.z > 0 ? Vector3.Dot(bounds.max, outward) : Vector3.Dot(bounds.min, outward);
                // The face plane: the outward-facing coplanar group with the most area within 0.6 m of the extreme.
                var faces = new List<(Vector3 a, Vector3 b, Vector3 c, float plane, float area)>();
                for (int i = 0; i < tris.Length; i += 3)
                {
                    Vector3 a = verts[tris[i]], b = verts[tris[i + 1]], c = verts[tris[i + 2]]; var cross = Vector3.Cross(b - a, c - a);
                    if (cross.sqrMagnitude < 1e-10f || Vector3.Dot(cross.normalized, outward) < .98f) continue;
                    faces.Add((a, b, c, Vector3.Dot(a, outward), cross.magnitude * .5f));
                }
                var best = faces.Where(f => extreme - f.plane < .6f).GroupBy(f => Mathf.Round(f.plane * 50f)).OrderByDescending(g => g.Sum(f => f.area)).FirstOrDefault();
                if (best == null || best.Sum(f => f.area) < 20f) continue;
                float plane = best.Average(f => f.plane); var wall = best.ToList();
                float u0 = wall.Min(f => Mathf.Min(Vector3.Dot(f.a, u), Mathf.Min(Vector3.Dot(f.b, u), Vector3.Dot(f.c, u))));
                float u1 = wall.Max(f => Mathf.Max(Vector3.Dot(f.a, u), Mathf.Max(Vector3.Dot(f.b, u), Vector3.Dot(f.c, u))));
                float y0 = wall.Min(f => Mathf.Min(f.a.y, Mathf.Min(f.b.y, f.c.y))), y1 = wall.Max(f => Mathf.Max(f.a.y, Mathf.Max(f.b.y, f.c.y)));
                const float cell = .04f; int nu = Mathf.CeilToInt((u1 - u0) / cell), nv = Mathf.CeilToInt((y1 - y0) / cell);
                var covered = new bool[nu, nv];
                foreach (var f in wall)
                {
                    Vector2 A = new Vector2(Vector3.Dot(f.a, u), f.a.y), B = new Vector2(Vector3.Dot(f.b, u), f.b.y), C = new Vector2(Vector3.Dot(f.c, u), f.c.y);
                    int i0 = Mathf.Max(0, (int)((Mathf.Min(A.x, Mathf.Min(B.x, C.x)) - u0) / cell)), i1 = Mathf.Min(nu - 1, (int)((Mathf.Max(A.x, Mathf.Max(B.x, C.x)) - u0) / cell));
                    int j0 = Mathf.Max(0, (int)((Mathf.Min(A.y, Mathf.Min(B.y, C.y)) - y0) / cell)), j1 = Mathf.Min(nv - 1, (int)((Mathf.Max(A.y, Mathf.Max(B.y, C.y)) - y0) / cell));
                    for (int i = i0; i <= i1; i++) for (int j = j0; j <= j1; j++)
                        if (Inside(new Vector2(u0 + (i + .5f) * cell, y0 + (j + .5f) * cell), A, B, C)) covered[i, j] = true;
                }
                // Interior holes only (a gap touching the face's edge is a setback, not an opening).
                var seen = new bool[nu, nv]; var holes = new List<Rect>();
                for (int i = 0; i < nu; i++) for (int j = 0; j < nv; j++)
                {
                    if (covered[i, j] || seen[i, j]) continue;
                    var stack = new Stack<(int, int)>(); stack.Push((i, j)); seen[i, j] = true;
                    int count = 0, mi = i, ma = i, mj = j, mb = j; bool edge = false;
                    while (stack.Count > 0)
                    {
                        var (a, b) = stack.Pop(); count++; mi = Mathf.Min(mi, a); ma = Mathf.Max(ma, a); mj = Mathf.Min(mj, b); mb = Mathf.Max(mb, b);
                        if (a == 0 || b == 0 || a == nu - 1 || b == nv - 1) edge = true;
                        foreach (var (da, db) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                        {
                            int x = a + da, z = b + db;
                            if (x < 0 || z < 0 || x >= nu || z >= nv || covered[x, z] || seen[x, z]) continue;
                            seen[x, z] = true; stack.Push((x, z));
                        }
                    }
                    var r = new Rect(u0 + mi * cell, y0 + mj * cell, (ma - mi + 1) * cell, (mb - mj + 1) * cell);
                    if (edge || r.width < .4f || r.width > 4.5f || r.height < .6f || r.height > 4.2f || count < .8f * (ma - mi + 1) * (mb - mj + 1)) continue;
                    holes.Add(r);
                }
                Vector3 W(float uu, float yy, float out_) => u * uu + Vector3.up * yy + outward * (plane + out_);
                var q = Quaternion.LookRotation(outward);
                void Piece(PropMesh pm, float ua, float ub, float ya, float yb, float depth, float bevel, float lift = 0f) =>
                    pm.SoftBox(W((ua + ub) * .5f, (ya + yb) * .5f, depth * .5f - .01f + lift), new Vector3(ub - ua, yb - ya, depth + .02f), bevel, q);
                foreach (var h in holes)
                {
                    bool door = h.yMin < y0 + 1.2f && h.height > 2f;
                    const float band = .15f, proud = .06f;
                    Piece(stone, h.xMin - band, h.xMin, door ? h.yMin : h.yMin - .02f, h.yMax + band, proud, .014f);
                    Piece(stone, h.xMax, h.xMax + band, door ? h.yMin : h.yMin - .02f, h.yMax + band, proud, .014f);
                    Piece(stone, h.xMin - band, h.xMax + band, h.yMax, h.yMax + band, proud, .014f);
                    // Capped head: a projecting cymatium over the architrave, with its snow.
                    Piece(stone, h.xMin - band - .08f, h.xMax + band + .08f, h.yMax + band, h.yMax + band + .09f, .14f, .02f);
                    snowed.SoftBox(W(h.center.x, h.yMax + band + .105f, .07f), new Vector3(h.width + band * 2 + .1f, .035f, .12f), .015f, q);
                    if (!door)
                    {
                        Piece(stone, h.xMin - band - .06f, h.xMax + band + .06f, h.yMin - .11f, h.yMin - .02f, .15f, .02f);
                        snowed.SoftBox(W(h.center.x, h.yMin - .005f, .08f), new Vector3(h.width + band * 2 + .02f, .035f, .13f), .015f, q);
                    }
                    openings++;
                }
                // String courses at the upper floor lines, broken round any opening they would cross.
                foreach (float level in new[] { 5.3f, 9.7f })
                {
                    float ya = level - .28f, yb = level - .1f; if (yb > y1 - .5f) continue;
                    float start = u0;
                    foreach (var h in holes.Where(o => o.yMin - .12f < yb && o.yMax + .3f > ya).OrderBy(o => o.xMin))
                    { if (h.xMin - .2f > start) Piece(stone, start, h.xMin - .2f, ya, yb, .08f, .018f); start = h.xMax + .2f; }
                    if (u1 > start) Piece(stone, start, u1, ya, yb, .08f, .018f);
                }
                // Cornice: fascia, corona and cyma stepping out, snow on top.
                Piece(stone, u0, u1, y1 - .42f, y1 - .26f, .07f, .015f);
                Piece(stone, u0, u1, y1 - .26f, y1 - .14f, .18f, .02f);
                Piece(stone, u0, u1, y1 - .14f, y1, .3f, .025f);
                snowed.SoftBox(W((u0 + u1) * .5f, y1 + .02f, .16f), new Vector3(u1 - u0, .04f, .28f), .02f, q);
                // Long-and-short quoins at both corners.
                for (float y = y0 + .1f; y < y1 - .5f; y += .62f)
                {
                    bool longBlock = Mathf.RoundToInt((y - y0) / .62f) % 2 == 0; float len = longBlock ? .62f : .38f;
                    Piece(stone, u0, u0 + len, y, y + .56f, .04f, .02f);
                    Piece(stone, u1 - len, u1, y, y + .56f, .04f, .02f);
                }
            }
            if (openings == 0) throw new InvalidOperationException("No townhouse rear openings found.");
            Emit("UP_Townhouse_rear_dressing", stone, trim);
            Emit("UP_Townhouse_rear_dressing_snow", snowed, snow, false);
            report.Add($"Townhouse back and sides: Portland ashlar shell texture; {openings} openings dressed (architraves, sills, heads), string courses, cornice and quoins.");

            static bool Inside(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
            {
                float d1 = (p.x - b.x) * (a.y - b.y) - (a.x - b.x) * (p.y - b.y), d2 = (p.x - c.x) * (b.y - c.y) - (b.x - c.x) * (p.y - c.y), d3 = (p.x - a.x) * (c.y - a.y) - (c.x - a.x) * (p.y - a.y);
                return !((d1 < 0 || d2 < 0 || d3 < 0) && (d1 > 0 || d2 > 0 || d3 > 0));
            }
        }
    }
}
#endif
