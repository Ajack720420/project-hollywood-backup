#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ProjectHollywood.Editor.FreakwoodHills;
using ProjectHollywood.Editor.Expansion;
using ProjectHollywood.Gameplay;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using W = ProjectHollywood.Gameplay.HangoutWorldLayout;

namespace ProjectHollywood.Editor.HangoutWorld
{
    // The lands along the roads (plan section 8): trees by the tens of thousands from the project's own imported tree models
    // (drawn by WorldScatter with instancing: near, the model; far, a species-matched stand-in silhouette; trunk colliders on
    // every peer), street trees in the towns, the orange groves in rows, the swamp's pools, and a few set pieces per road:
    // the rail yard and its factory, the farms with silos, fences and power lines, billboards, boulders in the desert and hills.
    public static partial class HangoutWorldBuilder
    {
        const string Veg = "Assets/_Project/Models/Mansion/StaticMeshes/Veg/";

        // Tree & living undergrowth kinds: index into WorldScatter.kinds (undergrowth uses trunkRadius = 0 -> zero colliders).
        enum TreeKind { Fir1, Fir2, SnowFir, Oak1, Oak2, Oak3, Maple, Palm1, Palm2, Palm3, Cypress, Orange, Dead, Bush, Fern, TallGrass, PalmScrub, DesertBrush }
        enum FarShape { Conifer, Cypress, Broadleaf, Palm, Dead, None }
        static readonly List<(int kind, Vector3 at, float yaw, float scale)> trees = new List<(int, Vector3, float, float)>();
        static float[] kindBaseScale;

        static void Lands()
        {
            trees.Clear();
            wildGrassTex = null;
            var kinds = TreeKinds();
            File.WriteAllLines(Output + "/trees.txt", treeReport);
            HubFeatures();
            StuntPlaygrounds();
            CombatPlaygrounds();
            Scatter();
            Undergrowth();
            foreach (var (at, roll) in hillTrees)
            {
                Tree(roll < .6f ? TreeKind.Oak3 : TreeKind.Cypress, at, roll * 360f, roll);
                if (roll > .35f) Tree(roll < .72f ? TreeKind.Bush : TreeKind.PalmScrub, at + new Vector3((roll - .5f) * 4f, -.05f, (.6f - roll) * 4f), roll * 720f, roll);
            }
            StreetTrees();
            Groves();
            SetPieces();
            SwampWater();
            // The placements as a small binary file, and the renderer that draws them.
            string path = DataDir + "/HW_Trees.bytes";
            File.WriteAllBytes(path, WorldScatter.Write(trees));
            AssetDatabase.ImportAsset(path);
            var scatter = treesRoot.gameObject.AddComponent<WorldScatter>();
            scatter.kinds = kinds; scatter.placements = AssetDatabase.LoadAssetAtPath<TextAsset>(path);
            treeTotal = trees.Count;
            log.Add($"trees: {trees.Count:N0} ({string.Join(", ", trees.GroupBy(t => t.kind).OrderBy(g => g.Key).Select(g => (TreeKind)g.Key + " " + g.Count()))}), data {new FileInfo(path).Length / 1024} KB");
        }

        // ---------------------------------------------------------------- the tree & undergrowth models
        // What a kind's foliage is drawn with: the leaf, needle, frond, bush, fern and grass cards of the models' own pack
        // (Recovered/Textures), cut out by their alpha, paired with the pack's own normal maps.
        enum Foliage { Fir, Leaf, Leaf2, Palm, Branch, Bush, Fern, Grass }
        const string VegTex = "Assets/_Project/Recovered/Textures/Millionaire_Mansions/Textures/";

        static WorldScatter.Kind[] TreeKinds()
        {
            var list = new List<WorldScatter.Kind>();
            kindBaseScale = new float[System.Enum.GetValues(typeof(TreeKind)).Length];
            treeReport.Clear();
            void Add(TreeKind kind, string file, float targetHeight, FarShape shape, Color farColor, Foliage foliage, Color? tint = null, float trunk = .035f,
                bool bare = false, bool allFoliage = false, float maxDistance = 0f, bool castShadows = true)
            {
                var k = ImportKind(kind.ToString(), Veg + file, targetHeight, shape, farColor, foliage, tint, trunk, bare, allFoliage, maxDistance, castShadows, out float baseScale);
                kindBaseScale[(int)kind] = baseScale;
                list.Add(k);
            }
            Add(TreeKind.Fir1, "SM_Veg_Tree_Fir_01.FBX", 16f, FarShape.Conifer, new Color(.05f, .085f, .06f), Foliage.Fir, new Color(.78f, .90f, .82f));
            Add(TreeKind.Fir2, "SM_Veg_Tree_Fir_02.FBX", 14f, FarShape.Conifer, new Color(.05f, .08f, .06f), Foliage.Fir, new Color(.76f, .88f, .82f));
            // Crisp silver-frosted winter fir.
            Add(TreeKind.SnowFir, "SM_Veg_Tree_Fir_01.FBX", 15f, FarShape.Conifer, new Color(.19f, .24f, .26f), Foliage.Fir, new Color(.92f, 1.00f, 1.06f));
            Add(TreeKind.Oak1, "SM_Veg_Tree_A_01.FBX", 12f, FarShape.Broadleaf, new Color(.09f, .14f, .09f), Foliage.Leaf2, new Color(.78f, .90f, .78f));
            Add(TreeKind.Oak2, "SM_Veg_Tree_A_02.FBX", 11f, FarShape.Broadleaf, new Color(.09f, .15f, .09f), Foliage.Leaf2, new Color(.78f, .90f, .78f));
            Add(TreeKind.Oak3, "SM_Veg_Tree_A_03.FBX", 13f, FarShape.Broadleaf, new Color(.08f, .14f, .09f), Foliage.Leaf, new Color(.76f, .88f, .78f));
            Add(TreeKind.Maple, "SM_Veg_Tree_Maple_01.FBX", 12f, FarShape.Broadleaf, new Color(.10f, .15f, .09f), Foliage.Leaf, new Color(.80f, .88f, .76f));
            Add(TreeKind.Palm1, "SM_Veg_PalmTree_01.FBX", 11f, FarShape.Palm, new Color(.11f, .17f, .10f), Foliage.Palm, new Color(.80f, .90f, .78f), .025f);
            Add(TreeKind.Palm2, "SM_Veg_PalmTree_02.FBX", 13f, FarShape.Palm, new Color(.11f, .17f, .10f), Foliage.Palm, new Color(.80f, .90f, .78f), .025f);
            Add(TreeKind.Palm3, "SM_Veg_PalmTree_03.FBX", 9f, FarShape.Palm, new Color(.11f, .16f, .10f), Foliage.Palm, new Color(.80f, .90f, .78f), .025f);
            Add(TreeKind.Cypress, "SM_Veg_Tree_Cypress.FBX", 11f, FarShape.Cypress, new Color(.05f, .085f, .06f), Foliage.Fir, new Color(.76f, .88f, .80f));
            Add(TreeKind.Orange, "SM_Veg_Tree_A_04.FBX", 4.6f, FarShape.Broadleaf, new Color(.09f, .14f, .08f), Foliage.Leaf2, new Color(.68f, .84f, .62f), .06f);
            // A dead snag: the second fir's trunk and branches without its needles (the pack's broken fir is a fallen log).
            Add(TreeKind.Dead, "SM_Veg_Tree_Fir_02.FBX", 10f, FarShape.Dead, new Color(.15f, .15f, .16f), Foliage.Branch, new Color(.50f, .51f, .52f), .035f, bare: true);
            // Living ground undergrowth (zero colliders, GPU-instanced, true alpha-cutout leaves & flowerless wild grass blades).
            Add(TreeKind.Bush, "SM_Veg_Bush_01.FBX", 1.05f, FarShape.None, new Color(.12f, .18f, .12f), Foliage.Leaf2, new Color(.66f, .78f, .66f), 0f, allFoliage: true, maxDistance: 130f, castShadows: true);
            Add(TreeKind.Fern, "SM_Veg_Plant_Fern_01.FBX", 0.82f, FarShape.None, new Color(.12f, .18f, .12f), Foliage.Fern, new Color(.64f, .78f, .64f), 0f, allFoliage: true, maxDistance: 95f, castShadows: false);
            Add(TreeKind.TallGrass, "SM_Veg_Plant_GrassTall_01.FBX", 0.80f, FarShape.None, new Color(.13f, .20f, .12f), Foliage.Grass, new Color(.68f, .78f, .64f), 0f, allFoliage: true, maxDistance: 90f, castShadows: false);
            Add(TreeKind.PalmScrub, "SM_Veg_Plant_Palm_01.FBX", 1.30f, FarShape.None, new Color(.14f, .20f, .13f), Foliage.Palm, new Color(.66f, .75f, .62f), 0f, allFoliage: true, maxDistance: 120f, castShadows: true);
            Add(TreeKind.DesertBrush, "SM_Veg_Bush_01.FBX", 0.88f, FarShape.None, new Color(.18f, .21f, .18f), Foliage.Leaf2, new Color(.48f, .55f, .44f), 0f, allFoliage: true, maxDistance: 120f, castShadows: true);
            return list.ToArray();
        }

        static readonly List<string> treeReport = new List<string>();

        static Material TreeBark(bool palm, Color? tint, string kind)
        {
            var tex = Tex(VegTex + (palm ? "T_Veg_Palm_Trunk_01.png" : "T_Veg_Tree_Bark.png"));
            var norm = Normal(VegTex + (palm ? "T_Veg_Palm_Trunk_01_n.png" : "T_Veg_Tree_Bark_n.png"));
            var defTint = palm ? new Color(.68f, .67f, .64f) : new Color(.58f, .57f, .55f);
            return Mat((palm ? "TreePalmTrunk" : "TreeBark") + (tint.HasValue ? "_" + kind : ""), tint ?? defTint, .08f, 0f, tex, norm, normalScale: .85f);
        }

        static Material TreeLeaves(Foliage foliage, Color? tint, string kind)
        {
            if (foliage == Foliage.Grass)
                return Mat("TreeLeaves_Grass" + (tint.HasValue ? "_" + kind : ""), tint ?? new Color(.72f, .82f, .68f), .08f, 0f, WildGrassTexture(), null, cutout: .42f);
            var (path, normPath) = foliage switch
            {
                Foliage.Fir => (VegTex + "T_Veg_Tree_Fir_01.png", VegTex + "T_Veg_Tree_Fir_01_n.png"),
                Foliage.Leaf => (VegTex + "T_Veg_Tree_Leaf.png", VegTex + "T_Veg_Tree_Leaf_02_n.png"),
                Foliage.Leaf2 => (VegTex + "T_Veg_Tree_Leaf_02.png", VegTex + "T_Veg_Tree_Leaf_02_n.png"),
                Foliage.Palm => (VegTex + "T_Veg_Palm_Leaf_01.png", VegTex + "T_Veg_Palm_Leaf_02_n.png"),
                Foliage.Bush => (VegTex + "T_Veg_Tree_Leaf_02.png", VegTex + "T_Veg_Tree_Leaf_02_n.png"),
                Foliage.Fern => (VegTex + "T_Veg_Fern.png", VegTex + "T_Veg_Fern_n.png"),
                _ => ("Assets/_Project/Recovered/Textures/Packed/MI_Veg_Tree_Branch.png", null),
            };
            var norm = normPath != null ? Normal(normPath) : null;
            return Mat("TreeLeaves_" + foliage + (tint.HasValue ? "_" + kind : ""), tint ?? new Color(.80f, .90f, .78f), .08f, 0f, Tex(path), norm, normalScale: .7f, cutout: .38f);
        }

        // Crisp alpha-cutout wild grass & marsh sedge blade card (replaces T_Veg_Grass_Blades_Flower which had pink azalea blooms).
        // RGB background is filled with deep moss green so mipmaps never bleed white edges around cutout grass tips.
        static Texture2D wildGrassTex;
        static Texture2D WildGrassTexture()
        {
            if (wildGrassTex) return wildGrassTex;
            string path = Mats + "/HW_WildGrass.png";
            const int Wp = 512, Hp = 512;
            var pixels = new Color[Wp * Hp];
            var bg = new Color(.14f, .24f, .13f, 0f);
            for (int i = 0; i < pixels.Length; i++) pixels[i] = bg;
            const int blades = 44;
            for (int b = 0; b < blades; b++)
            {
                // Three loose airy clusters across the card so air & light show between wispy blades instead of a dark square clump.
                int cluster = b % 3;
                float uCluster = .18f + cluster * .32f;
                float u0 = Mathf.Clamp(uCluster + (W.Hash01(b, 1, 701) - .5f) * .18f, .05f, .95f);
                float h = Mathf.Lerp(.32f, .84f, W.Hash01(b, 2, 702));
                // Graceful outward fountain arch per cluster.
                float fan = (u0 - uCluster) * 1.4f + (u0 - .5f) * .22f;
                float bend = fan + (W.Hash01(b, 3, 703) - .5f) * .18f;
                float baseHalfW = Mathf.Lerp(.0055f, .0105f, W.Hash01(b, 4, 704));
                float shade = Mathf.Lerp(.74f, 1.18f, W.Hash01(b, 5, 705));
                int yMax = Mathf.Min(Hp - 1, Mathf.CeilToInt(h * Hp));
                for (int y = 0; y <= yMax; y++)
                {
                    float v = y / (float)(Hp - 1);
                    float t = Mathf.Clamp01(v / h);
                    float centerU = u0 + bend * Mathf.Pow(t, 1.65f);
                    float halfW = baseHalfW * Mathf.Pow(1f - t, .85f) + .001f;
                    int xMin = Mathf.Max(0, Mathf.FloorToInt((centerU - halfW * 1.4f) * Wp));
                    int xMax = Mathf.Min(Wp - 1, Mathf.CeilToInt((centerU + halfW * 1.4f) * Wp));
                    var rootCol = new Color(.12f, .22f, .11f, 1f);
                    var tipCol = new Color(.28f, .44f, .22f, 1f);
                    var bladeCol = Color.Lerp(rootCol, tipCol, Mathf.Pow(t, .85f)) * shade;
                    for (int x = xMin; x <= xMax; x++)
                    {
                        float du = Mathf.Abs((x + .5f) / Wp - centerU);
                        float edge = 1f - Mathf.SmoothStep(halfW * .55f, halfW, du);
                        if (edge <= .01f) continue;
                        int idx = y * Wp + x;
                        float rib = 1f - .16f * Mathf.Clamp01(du / Mathf.Max(halfW, 1e-4f));
                        float a = Mathf.Max(pixels[idx].a, edge);
                        var c = new Color(Mathf.Clamp01(bladeCol.r * rib), Mathf.Clamp01(bladeCol.g * rib), Mathf.Clamp01(bladeCol.b * rib), a);
                        pixels[idx] = edge >= pixels[idx].a ? c : new Color(pixels[idx].r, pixels[idx].g, pixels[idx].b, a);
                    }
                }
            }
            var tex = new Texture2D(Wp, Hp, TextureFormat.RGBA32, true);
            tex.SetPixels(pixels);
            tex.Apply(true);
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path);
            if (AssetImporter.GetAtPath(path) is TextureImporter ti)
            {
                ti.alphaIsTransparency = true;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.SaveAndReimport();
            }
            return wildGrassTex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // One kind from an imported model: its parts (LOD0 only) with their offsets from the model's root (the root's own
        // rotation and scale kept: the models stand Z-up in their files), bark and foliage materials, a species-matched
        // stand-in silhouette for far away (or none for low undergrowth), and its trunk collider.
        static WorldScatter.Kind ImportKind(string name, string path, float targetHeight, FarShape shape, Color farColor, Foliage foliage, Color? tint, float trunk,
            bool bare, bool allFoliage, float maxDistance, bool castShadows, out float baseScale)
        {
            var kind = new WorldScatter.Kind { name = name, maxDistance = maxDistance };
            baseScale = 1f;
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!model) { log.Add("WARN tree model missing " + path); return kind; }
            var renderers = model.GetComponentsInChildren<MeshRenderer>(true).ToList();
            var lod = model.GetComponentInChildren<LODGroup>();
            if (lod != null && lod.GetLODs().Length > 0) renderers = lod.GetLODs()[0].renderers.OfType<MeshRenderer>().ToList();
            var bark = TreeBark(foliage == Foliage.Palm, bare ? tint : null, name);
            var leaves = TreeLeaves(foliage, tint, name);
            var parts = new List<WorldScatter.Part>();
            var t = model.transform;
            treeReport.Add($"{name} <- {Path.GetFileName(path)}: root at {t.localPosition}, rotation {t.localEulerAngles}, scale {t.localScale}, {renderers.Count} renderer(s)");
            var boxes = new List<(int part, int sub, Bounds box)>();
            var rootOffset = Matrix4x4.Translate(-t.position);
            foreach (var r in renderers)
            {
                var mf = r.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                var local = rootOffset * r.transform.localToWorldMatrix;
                var mesh = mf.sharedMesh;
                for (int s = 0; s < mesh.subMeshCount; s++)
                {
                    bool first = true; Bounds box = default;
                    foreach (var corner in Corners(mesh.GetSubMesh(s).bounds))
                    {
                        var p = local.MultiplyPoint3x4(corner);
                        if (first) { box = new Bounds(p, Vector3.zero); first = false; } else box.Encapsulate(p);
                    }
                    boxes.Add((parts.Count, s, box));
                }
                parts.Add(new WorldScatter.Part { mesh = mesh, materials = new Material[mesh.subMeshCount], local = local, castShadows = castShadows });
            }
            int trunkPart = -1, trunkSub = -1; float best = -1f;
            foreach (var (part, sub, box) in boxes)
            {
                float ratio = box.size.y / Mathf.Max(.01f, Mathf.Max(box.size.x, box.size.z));
                if (ratio > best) { best = ratio; trunkPart = part; trunkSub = sub; }
            }
            bool split = !allFoliage && boxes.Count > 1;
            Bounds bounds = default; bool any = false; Bounds trunkBox = default;
            Bounds leafBox = default; bool anyLeaf = false;
            foreach (var (part, sub, box) in boxes)
            {
                bool isTrunk = split && part == trunkPart && sub == trunkSub;
                parts[part].materials[sub] = isTrunk ? bark : bare ? null : leaves;
                if (isTrunk) trunkBox = box;
                else if (!anyLeaf) { leafBox = box; anyLeaf = true; } else leafBox.Encapsulate(box);
                if (!any) { bounds = box; any = true; } else bounds.Encapsulate(box);
                treeReport.Add($"   part {part} sub {sub}: {(isTrunk ? "BARK" : "foliage")}, box min {box.min} max {box.max}, height/width {box.size.y / Mathf.Max(.01f, Mathf.Max(box.size.x, box.size.z)):0.00}");
            }
            if (any)
            {
                Vector3 foot = split ? new Vector3(trunkBox.center.x, bounds.min.y, trunkBox.center.z) : new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
                foot.y += bounds.size.y * .01f;
                if (foot.sqrMagnitude > 1e-6f)
                {
                    var shift = Matrix4x4.Translate(-foot);
                    foreach (var p in parts) p.local = shift * p.local;
                    bounds.center -= foot; leafBox.center -= foot;
                }
                treeReport.Add($"   foot moved by {-foot}; size {bounds.size}");
            }
            kind.near = parts.ToArray();
            float height = any ? Mathf.Max(.2f, bounds.max.y - Mathf.Min(0f, bounds.min.y)) : 10f;
            baseScale = targetHeight / height;
            float crown = any ? Mathf.Max(bounds.size.x, bounds.size.z) * .5f : height * .3f;
            kind.trunkRadius = trunk <= 0f ? 0f : Mathf.Clamp(height * trunk, .03f * height, .1f * height);
            kind.trunkHeight = height * .6f;

            if (shape == FarShape.None)
            {
                kind.far = new WorldScatter.Part[0];
                return kind;
            }

            // Species-matched far stand-in silhouette (at the model's own size): tiered boughs for conifers, radial drooping
            // palm fronds for palms (never lollipops), multi-lobe organic clusters for oaks/maples, slender flame for cypresses.
            var far = new Geo(1f);
            var farTex = Tex(ExtTex + "Foliage001/Foliage001_1K-JPG_Color.jpg");
            var farMat = Mat("TreeFar_" + name, farColor, .06f, 0f, farTex, null, tiling: .45f);
            var trunkMat = Mat("TreeFarTrunk", new Color(.16f, .14f, .12f), .06f);
            var trunkGeo = new Geo(1f);
            if (!anyLeaf) leafBox = new Bounds(new Vector3(0f, height * .62f, 0f), new Vector3(crown * 1.8f, height * .72f, crown * 1.8f));
            float leafRadius = Mathf.Max(leafBox.extents.x, leafBox.extents.z);
            float trunkTop = bare ? height * .86f : shape == FarShape.Palm ? leafBox.center.y : Mathf.Clamp(leafBox.min.y + leafBox.size.y * .32f, height * .2f, height * .9f);
            float baseR = height * (shape == FarShape.Palm ? .020f : .026f);
            trunkGeo.Lathe(Vector3.zero, new[] { new Vector2(baseR * 1.25f, 0f), new Vector2(baseR * .85f, trunkTop * .45f), new Vector2(baseR * .55f, trunkTop) }, 6, false, false);
            var leafFoot = new Vector3(leafBox.center.x, leafBox.min.y, leafBox.center.z);

            switch (shape)
            {
                case FarShape.Dead:
                    // Snag with three angled broken branch limbs.
                    for (int b = 0; b < 3; b++)
                    {
                        float by = height * (.46f + b * .16f);
                        float ang = b * 2.15f + .5f;
                        var dir = new Vector3(Mathf.Cos(ang), .45f + b * .1f, Mathf.Sin(ang)).normalized;
                        float blen = height * (.19f - b * .03f);
                        var p0 = new Vector3(0f, by, 0f);
                        trunkGeo.Box(p0 + dir * (blen * .5f), new Vector3(baseR * .7f, baseR * .7f, blen), Quaternion.LookRotation(dir), true, true);
                    }
                    break;

                case FarShape.Conifer:
                    // Three overlapping tiered conifer bough whorls for an unmistakable layered pine silhouette.
                    float ch = leafBox.size.y;
                    far.Lathe(leafFoot, new[]
                    {
                        new Vector2(leafRadius * .42f, 0f), new Vector2(leafRadius * .86f, ch * .08f), new Vector2(leafRadius * .40f, ch * .42f),
                        new Vector2(leafRadius * .68f, ch * .36f), new Vector2(leafRadius * .28f, ch * .70f),
                        new Vector2(leafRadius * .48f, ch * .64f), new Vector2(0f, ch),
                    }, 7);
                    break;

                case FarShape.Cypress:
                    // Tall slender flame/columnar silhouette.
                    float cyH = leafBox.size.y;
                    far.Lathe(leafFoot, new[]
                    {
                        new Vector2(leafRadius * .35f, 0f), new Vector2(leafRadius * .78f, cyH * .22f),
                        new Vector2(leafRadius * .66f, cyH * .56f), new Vector2(leafRadius * .32f, cyH * .84f), new Vector2(0f, cyH),
                    }, 7);
                    break;

                case FarShape.Palm:
                    // Radial crown of 6 arched palm fronds fanning outward & drooping cleanly (never a sphere/lollipop).
                    var crownAt = new Vector3(leafBox.center.x, leafBox.center.y + leafBox.extents.y * .15f, leafBox.center.z);
                    float frondLen = Mathf.Max(leafRadius * 1.15f, height * .28f);
                    float frondW = frondLen * .34f;
                    for (int k = 0; k < 6; k++)
                    {
                        float ang = k * (Mathf.PI * 2f / 6f) + .25f;
                        var outDir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                        var side = new Vector3(-outDir.z, 0f, outDir.x);
                        float lift = (k % 2 == 0 ? .24f : .10f) * frondLen;
                        float droop = (k % 2 == 0 ? -.18f : -.32f) * frondLen;
                        var p0 = crownAt;
                        var pMid = crownAt + outDir * (frondLen * .52f) + Vector3.up * lift;
                        var pTip = crownAt + outDir * frondLen + Vector3.up * droop;
                        var pL = pMid - side * frondW;
                        var pR = pMid + side * frondW;
                        // Double-sided arched frond blade (2 triangles upper, 2 lower so it catches moonlight from all sides).
                        far.Tri(p0, pL, pMid + Vector3.up * (frondW * .2f), Vector3.up);
                        far.Tri(p0, pMid + Vector3.up * (frondW * .2f), pR, Vector3.up);
                        far.Tri(pMid + Vector3.up * (frondW * .2f), pL, pTip, (outDir * .4f + Vector3.up).normalized);
                        far.Tri(pMid + Vector3.up * (frondW * .2f), pTip, pR, (outDir * .4f + Vector3.up).normalized);
                        far.Tri(p0, pMid + Vector3.up * (frondW * .2f), pL, Vector3.down);
                        far.Tri(p0, pR, pMid + Vector3.up * (frondW * .2f), Vector3.down);
                        far.Tri(pMid + Vector3.up * (frondW * .2f), pTip, pL, Vector3.down);
                        far.Tri(pMid + Vector3.up * (frondW * .2f), pR, pTip, Vector3.down);
                    }
                    break;

                default:
                    // Broadleaf: 3 overlapping offset canopy lobes so distant trees read as organic leafy crowns, not spheres.
                    var ext = leafBox.extents;
                    far.Blob(leafBox.center + new Vector3(ext.x * .16f, ext.y * .14f, ext.z * .10f), new Vector3(ext.x * .72f, ext.y * .64f, ext.z * .70f), 3, 6);
                    far.Blob(leafBox.center + new Vector3(-ext.x * .26f, -ext.y * .06f, ext.z * .18f), new Vector3(ext.x * .58f, ext.y * .54f, ext.z * .58f), 3, 6);
                    far.Blob(leafBox.center + new Vector3(ext.x * .08f, -ext.y * .10f, -ext.z * .26f), new Vector3(ext.x * .60f, ext.y * .52f, ext.z * .56f), 3, 6);
                    break;
            }

            var farTrunk = new WorldScatter.Part { mesh = Queue(trunkGeo.ToMesh(name + " far trunk"), "Trees", name + "_far_trunk"), materials = new[] { trunkMat }, castShadows = false };
            kind.far = bare ? new[] { farTrunk } : new[]
            {
                new WorldScatter.Part { mesh = Queue(far.ToMesh(name + " far"), "Trees", name + "_far"), materials = new[] { farMat }, castShadows = false },
                farTrunk,
            };
            return kind;
        }

        static IEnumerable<Vector3> Corners(Bounds b)
        {
            for (int i = 0; i < 8; i++) yield return new Vector3(i % 2 == 0 ? b.min.x : b.max.x, (i / 2) % 2 == 0 ? b.min.y : b.max.y, i / 4 == 0 ? b.min.z : b.max.z);
        }

        static void Tree(TreeKind kind, Vector3 at, float yaw, float jitter, float scaleMul = 1f)
        {
            float scale = kindBaseScale[(int)kind] * Mathf.Lerp(.82f, 1.22f, jitter) * scaleMul;
            trees.Add(((int)kind, at, yaw, scale));
        }

        static TreeKind PickTree(W.Trees mix, float roll, bool snowy)
        {
            switch (mix)
            {
                case W.Trees.Pine: return snowy ? (roll < .75f ? TreeKind.SnowFir : TreeKind.Fir2) : roll < .5f ? TreeKind.Fir1 : TreeKind.Fir2;
                case W.Trees.Oak: return roll < .3f ? TreeKind.Oak1 : roll < .6f ? TreeKind.Oak2 : roll < .85f ? TreeKind.Oak3 : TreeKind.Maple;
                case W.Trees.Palm: return roll < .4f ? TreeKind.Palm1 : roll < .75f ? TreeKind.Palm2 : TreeKind.Palm3;
                case W.Trees.Orange: return TreeKind.Orange;
                case W.Trees.Cypress: return roll < .8f ? TreeKind.Cypress : TreeKind.Dead;
                case W.Trees.Swamp: return roll < .35f ? TreeKind.Dead : roll < .7f ? TreeKind.Oak3 : TreeKind.Fir2;
                default: return roll < .3f ? TreeKind.Fir1 : roll < .55f ? TreeKind.Oak1 : roll < .8f ? TreeKind.Oak2 : TreeKind.Maple;
            }
        }

        static bool Clear(Vector3 p)
        {
            foreach (var (c, r) in keepClear) { float dx = p.x - c.x, dz = p.z - c.z; if (dx * dx + dz * dz < r * r) return false; }
            return true;
        }

        // Random trees over every chunk, thinning out away from the road; none on paving, in the towns' building strips, in
        // the rivers under the bridges, round the gates and lots, or where the orange groves stand in rows.
        static void Scatter()
        {
            foreach (var road in W.Roads)
            {
                // Tight per-gate keep-clear so dark woods frame the Covered Bridge closely instead of leaving a 140 m bald circle.
                var fwd = road.Forward(road.length);
                var right = road.Right(road.length);
                switch (road.gate)
                {
                    case W.GateKind.CoveredBridge:
                        keepClear.Add((road.End, 22f));
                        keepClear.Add((road.End - fwd * 18f, 16f));
                        break;
                    case W.GateKind.Viaduct:
                        keepClear.Add((road.End, 34f));
                        for (float u = -66f; u <= 66f; u += 12f) keepClear.Add((road.End - fwd * 16f + right * u, 11f));
                        break;
                    case W.GateKind.Underpass:
                        keepClear.Add((road.End, 34f));
                        for (float u = -46f; u <= 46f; u += 14f) keepClear.Add((road.End - fwd * 19f + right * u, 11f));
                        break;
                    default: // Tunnel (TunnelHill plants its own calibrated oaks/cypresses on top)
                        keepClear.Add((road.End, 56f));
                        break;
                }
                keepClear.Add((road.LotCentre, 34f));
            }
            var plan = ChunkPlan();
            const float cell = 7f;
            int n = (int)(ChunkSize / cell);
            foreach (var key in plan.Keys)
            {
                int cx = (int)(key >> 32), cz = (int)(uint)key;
                for (int i = 0; i < n; i++)
                    for (int j = 0; j < n; j++)
                    {
                        int gx = cx * n + i, gz = cz * n + j;
                        float x = (gx + .15f + .7f * W.Hash01(gx, gz, 901)) * cell, z = (gz + .15f + .7f * W.Hash01(gx, gz, 902)) * cell;
                        var near = W.Nearest(x, z);
                        if (near.road < -1) continue;
                        bool hub = W.InHubZone(x, z);
                        var info = W.Info(hub ? W.Land.Hub : near.land);
                        if (info.trees == W.Trees.Orange) continue;   // the groves are planted in rows (Groves)
                        float d = near.distance;
                        if (d < near.halfPaved + 6f) continue;
                        if (info.town && d < near.halfPaved + 30f) continue;
                        if (hub && d < near.halfPaved + 26f) continue;
                        if (near.road >= 0 && W.Roads[near.road].bridge.water && W.ValleyDepth(W.Roads[near.road], near.s) > 2f) continue;
                        float falloff = d < 110f ? 1f : d < 260f ? Mathf.Lerp(1f, .4f, (d - 110f) / 150f) : .22f;
                        float p = info.treeDensity * falloff * cell * cell / 10000f;
                        if (W.Hash01(gx, gz, 903) > p) continue;
                        var at = new Vector3(x, 0f, z);
                        if (!Clear(at)) continue;
                        at.y = W.GroundHeight(x, z, near) - .18f;
                        var kind = PickTree(info.trees, W.Hash01(gx, gz, 904), info.snow);
                        Tree(kind, at, W.Hash01(gx, gz, 905) * 360f, W.Hash01(gx, gz, 906));
                    }
            }
        }

        // Living ground undergrowth (bushes, ferns, wild tall grass/reeds, California fan-palm scrub) concentrated along
        // the visible 3..85 m corridor on each side of the roads so the lands feel alive without bloating far-off hills.
        static void Undergrowth()
        {
            var plan = ChunkPlan();
            const float cell = 5.5f;
            int n = Mathf.RoundToInt(ChunkSize / cell);
            foreach (var kv in plan)
            {
                if (kv.Value < 2) continue;   // fine road-corridor chunks only
                int cx = (int)(kv.Key >> 32), cz = (int)(uint)kv.Key;
                for (int i = 0; i < n; i++)
                    for (int j = 0; j < n; j++)
                    {
                        int gx = cx * n + i, gz = cz * n + j;
                        float x = (gx + .15f + .7f * W.Hash01(gx, gz, 1101)) * cell;
                        float z = (gz + .15f + .7f * W.Hash01(gx, gz, 1102)) * cell;
                        var near = W.Nearest(x, z);
                        if (near.road < 0 || W.InHubZone(x, z)) continue;
                        var info = W.Info(near.land);
                        if (info.town) continue;
                        float d = near.distance;
                        if (d < near.halfPaved + 2.6f || d > 82f) continue;
                        var road = W.Roads[near.road];
                        if (road.bridge.water && W.ValleyDepth(road, near.s) > 2.4f) continue;

                        // Per-biome undergrowth density & species mix.
                        float swampW = W.SwampWeight(road, near.s);
                        if (swampW > .4f && d > near.halfPaved + 13.5f) continue; // keep marsh reeds/ferns along swamp banks, not floating mid-pond

                        float density = near.land switch
                        {
                            W.Land.PineForest => .46f,
                            W.Land.OakWoods => .44f,
                            W.Land.Swamp => .72f,
                            W.Land.RiverFlats => .34f,
                            W.Land.Meadows => .28f,
                            W.Land.Farmland => .18f,
                            W.Land.RailYards => .22f,
                            W.Land.OrangeGroves => .26f,
                            W.Land.CoastalHills => .34f,
                            W.Land.DesertScrub => .26f,
                            W.Land.PineHills => .16f,
                            _ => .15f,
                        };
                        // In Desert Scrub, cluster sagebrush into organic pockets rather than uniform dots across the canyon floor.
                        if (near.land == W.Land.DesertScrub && W.Hash01(Mathf.FloorToInt(x / 18f), Mathf.FloorToInt(z / 18f), 1109) < .48f) continue;
                        // Denser near the roadside & banks where it frames the drive best, tapering outward.
                        float falloff = d < 36f ? 1f : Mathf.Lerp(1f, .35f, (d - 36f) / 46f);
                        if (W.Hash01(gx, gz, 1103) > density * falloff) continue;

                        var at = new Vector3(x, 0f, z);
                        if (!Clear(at)) continue;
                        float gy = W.GroundHeight(x, z, near);
                        if (swampW > .4f && d > near.halfPaved + 5.0f)
                        {
                            // Emergent marsh reeds & sedge rising cleanly out of the shallow swamp edge.
                            at.y = Mathf.Max(gy, road.PointAt(near.s).y - W.SwampWaterBelow - .22f);
                            Tree(TreeKind.TallGrass, at, W.Hash01(gx, gz, 1105) * 360f, W.Hash01(gx, gz, 1106), Mathf.Lerp(.95f, 1.45f, W.Hash01(gx, gz, 1107)));
                            continue;
                        }
                        at.y = gy - .08f;

                        float roll = W.Hash01(gx, gz, 1104);
                        TreeKind kind = near.land switch
                        {
                            W.Land.DesertScrub => TreeKind.DesertBrush,
                            W.Land.CoastalHills => roll < .42f ? TreeKind.PalmScrub : roll < .75f ? TreeKind.Bush : TreeKind.TallGrass,
                            W.Land.Swamp => roll < .54f ? TreeKind.TallGrass : roll < .82f ? TreeKind.Fern : TreeKind.Bush,
                            W.Land.PineForest => roll < .48f ? TreeKind.Fern : roll < .80f ? TreeKind.Bush : TreeKind.TallGrass,
                            W.Land.OakWoods => roll < .42f ? TreeKind.Fern : roll < .76f ? TreeKind.Bush : TreeKind.TallGrass,
                            W.Land.PineHills => TreeKind.Bush,
                            W.Land.RailYards => roll < .66f ? TreeKind.TallGrass : TreeKind.Bush,
                            _ => roll < .52f ? TreeKind.TallGrass : roll < .80f ? TreeKind.Bush : TreeKind.Fern,
                        };
                        float scaleMul = kind == TreeKind.TallGrass ? Mathf.Lerp(.75f, 1.28f, W.Hash01(gx, gz, 1107))
                            : kind == TreeKind.Bush || kind == TreeKind.DesertBrush ? Mathf.Lerp(.75f, 1.25f, W.Hash01(gx, gz, 1107))
                            : Mathf.Lerp(.80f, 1.25f, W.Hash01(gx, gz, 1107));
                        Tree(kind, at, W.Hash01(gx, gz, 1105) * 360f, W.Hash01(gx, gz, 1106), scaleMul);
                    }
            }
        }

        // Street trees: oaks & palms seated in kerbed dark-soil sidewalk tree pits so trunks never pierce bare concrete slabs.
        static void StreetTrees()
        {
            var pits = new GeoSet(2f);
            void TreePit(Vector3 p, float yaw)
            {
                var sw = p + Vector3.up * KerbHeight;
                pits[darkStone].Box(sw + Vector3.up * .018f, new Vector3(1.66f, .05f, 1.66f), yaw);
                pits[gravel].Box(sw + Vector3.up * .026f, new Vector3(1.36f, .052f, 1.36f), yaw);
            }
            foreach (var road in W.Roads)
                for (float s = 50f; s < road.length - 250f; s += 13f)
                {
                    var land = road.LandAt(s);
                    if (!W.Info(land).town || land == W.Land.SnowyOutskirts || land == W.Land.RunDownStrip) continue;
                    foreach (int side in new[] { -1, 1 })
                    {
                        float offset = land == W.Land.SunsetRow ? 1.85f : 2.15f;
                        float ss = s + side * 3f;
                        var baseP = road.PointAt(ss) + road.Right(ss) * side * (road.WidthAt(s) * .5f + offset);
                        var at = baseP + Vector3.up * (KerbHeight - .12f);
                        float roll = W.Hash01(Mathf.RoundToInt(s), side, 931);
                        var kind = land == W.Land.SunsetRow ? (roll < .5f ? TreeKind.Palm2 : TreeKind.Palm1) : roll < .5f ? TreeKind.Oak2 : TreeKind.Maple;
                        Tree(kind, at, roll * 360f, roll, land == W.Land.SunsetRow ? .96f : .80f);
                        TreePit(baseP, road.HeadingAt(ss));
                    }
                }
            // The avenues.
            void Avenue(Vector3 a, Vector3 b)
            {
                var dir = (b - a).normalized; var right = new Vector3(dir.z, 0f, -dir.x);
                float length = Vector3.Distance(a, b);
                float yaw = YawOf(dir);
                for (float s = 8f; s < length; s += 15f)
                    foreach (int side in new[] { -1, 1 })
                    {
                        float roll = W.Hash01(Mathf.RoundToInt(a.x + a.z + s), side, 932);
                        var baseP = a + dir * (s + side * 4f) + right * side * (W.AvenueWidth * .5f + 2.15f);
                        Tree(roll < .5f ? TreeKind.Oak2 : TreeKind.Maple, baseP + Vector3.up * (KerbHeight - .12f), roll * 360f, roll, .80f);
                        TreePit(baseP, yaw);
                    }
            }
            float far = W.LoopRadius - 12f, farX = W.LoopRadius * 2f - 12f, near = W.SquareHalf + 4f;
            Avenue(new Vector3(0f, 0f, near), new Vector3(0f, 0f, far)); Avenue(new Vector3(0f, 0f, -near), new Vector3(0f, 0f, -far));
            Avenue(new Vector3(near, 0f, 0f), new Vector3(farX, 0f, 0f)); Avenue(new Vector3(-near, 0f, 0f), new Vector3(-farX, 0f, 0f));
            Emit(pits, Group(landsRoot, "Street tree pits"), "Street tree pits", "Lands", ShadowCastingMode.Off);
        }

        // The orange groves: neat orchard rows parallel to the road with subtle natural growth variation.
        static void Groves()
        {
            foreach (var road in W.Roads)
                for (float s = 0f; s < road.length; s += 6f)
                {
                    if (road.LandAt(s) != W.Land.OrangeGroves) continue;
                    foreach (int side in new[] { -1, 1 })
                        for (float d = 22f; d < 130f; d += 8f)
                        {
                            int si = Mathf.RoundToInt(s), di = Mathf.RoundToInt(d * side);
                            if (W.Hash01(si, di, 941) < .06f) continue;   // the odd gap
                            float jS = (W.Hash01(si, di, 943) - .5f) * .9f;
                            float jD = (W.Hash01(si, di, 944) - .5f) * .8f;
                            var at = road.PointAt(s + jS) + road.Right(s + jS) * (side * (d + jD));
                            if (!Clear(at)) continue;
                            at.y = W.GroundHeight(at.x, at.z) - .14f;
                            float roll = W.Hash01(si, Mathf.RoundToInt(d), 942);
                            Tree(TreeKind.Orange, at, roll * 360f, roll);
                        }
                }
        }

        // The swamp's pools either side of the causeway: murky moonlit water planes a metre under the road.
        static void SwampWater()
        {
            foreach (var road in W.Roads)
            {
                var set = new GeoSet(8f);
                for (float s = 0f; s < road.length; s += 25f)
                {
                    if (W.SwampWeight(road, s) < .5f || W.SwampWeight(road, s + 25f) < .5f) continue;
                    foreach (int side in new[] { -1, 1 })
                    {
                        float y0 = road.PointAt(s).y - W.SwampWaterBelow, y1 = road.PointAt(s + 25f).y - W.SwampWaterBelow;
                        Vector3 A(float ss, float d, float y) => road.PointAt(ss) + road.Right(ss) * side * d + Vector3.up * (y - road.PointAt(ss).y);
                        float inner = road.WidthAt(s) * .5f + W.Shoulder + 4.5f, outer = 230f;
                        set[swampWater].Quad(A(s, inner, y0), A(s + 25f, inner, y1), A(s + 25f, outer, y1), A(s, outer, y0), Vector3.up);
                    }
                }
                if (set.Triangles > 0) Emit(set, Group(landsRoot, road.destinationLabel + " swamp"), road.destinationLabel + " swamp water", "Lands", ShadowCastingMode.Off);
            }
        }

        // ---------------------------------------------------------------- set pieces
        static void SetPieces()
        {
            foreach (var road in W.Roads)
            {
                var parent = Group(landsRoot, road.destinationLabel + " set pieces");
                for (int i = 0; i < road.lands.Length; i++)
                {
                    float a = road.landStarts[i], b = i + 1 < road.lands.Length ? road.landStarts[i + 1] : road.length - W.ApproachLength;
                    float mid = (a + b) * .5f;
                    switch (road.lands[i])
                    {
                        case W.Land.RailYards: RailYard(parent, road, a, b); break;
                        case W.Land.Farmland: Farm(parent, road, mid, 1); Fences(parent, road, a + 60f, b - 60f); PowerLine(parent, road, a, b, -1); break;
                        case W.Land.Meadows: Farm(parent, road, mid, -1); Fences(parent, road, a + 80f, mid + 200f); break;
                        case W.Land.DesertScrub: Boulders(parent, road, a, b, 160, 2.5f, 7f, sandstoneRock, false); break;
                        case W.Land.CoastalHills: Boulders(parent, road, a, b, 70, 1.5f, 4.5f, sandstoneRock, false); break;
                        case W.Land.PineHills: Boulders(parent, road, a, b, 60, 1.2f, 3.5f, graniteRock, true); break;
                        case W.Land.RunDownStrip: break;
                    }
                }
                // Two billboards on the open road.
                Billboard(parent, road, road.length * .38f, 1);
                Billboard(parent, road, road.length * .71f, -1);
            }
        }

        static readonly string[][] BillboardLines =
        {
            new[] { "COMBOVER BURGER", "NEXT EXIT · OPEN ALL NIGHT" },
            new[] { "WAL-DEBT", "EVERYTHING ON CREDIT" },
            new[] { "STARLINK", "UPLOAD YOUR PHOTOS ANYWHERE" },
            new[] { "BABY OIL OUTLET", "BULK SIZES · EXIT 4" },
            new[] { "FREAKWOOD HILLS", "STAY CLASSY" },
            new[] { "NOT-RAY'S PIZZA", "FAMOUS SINCE LAST WEEK" },
            new[] { "SUDS & NDAs", "WE CLEAN EVERYTHING" },
            new[] { "THE WHITE PARTY", "DRESS CODE ENFORCED" },
        };

        // Highway billboard: concrete footings, cross-braced steel legs, maintenance catwalk + railing, framed cream panel, lamp hoods.
        static void Billboard(Transform parent, W.Road road, float s, int side)
        {
            float d = road.WidthAt(s) * .5f + 26f;
            var at = road.PointAt(s) + road.Right(s) * side * d;
            at.y = W.GroundHeight(at.x, at.z) - .15f;
            // Angled to face oncoming traffic from the hub.
            float yaw = road.HeadingAt(s) + 180f - side * 18f;
            var f = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward; var r = new Vector3(f.z, 0f, -f.x);
            var set = new GeoSet(1f);
            foreach (int k in new[] { -1, 1 })
            {
                var leg = at + r * k * 3.5f;
                set[concrete].Box(leg + Vector3.up * .4f, new Vector3(1.1f, .9f, 1.1f), yaw);
                set[steel].Box(leg + Vector3.up * 4.4f, new Vector3(.42f, 8.8f, .42f), yaw);
            }
            // Diagonal steel X-bracing between support columns.
            var bl = at - r * 3.5f + Vector3.up * 1.1f; var br = at + r * 3.5f + Vector3.up * 1.1f;
            var tl = at - r * 3.5f + Vector3.up * 5.8f; var tr = at + r * 3.5f + Vector3.up * 5.8f;
            var d1 = tr - bl; var d2 = tl - br;
            set[steel].Box((bl + tr) * .5f, new Vector3(.12f, .14f, d1.magnitude), Quaternion.LookRotation(d1.normalized), true, true);
            set[steel].Box((br + tl) * .5f, new Vector3(.12f, .14f, d2.magnitude), Quaternion.LookRotation(d2.normalized), true, true);
            set[steel].Box(at + Vector3.up * 5.85f, new Vector3(11.6f, .28f, .32f), yaw);

            // Framed billboard backing, dark steel border trim, warm matte-cream illuminated panel.
            set[steel].Box(at + Vector3.up * 8.6f - f * .22f, new Vector3(12.6f, 5.4f, .30f), yaw);
            set[iron].Box(at + Vector3.up * 8.6f - f * .04f, new Vector3(12.45f, 5.25f, .10f), yaw);
            set[billboardFace].Box(at + Vector3.up * 8.6f + f * .02f, new Vector3(11.9f, 4.7f, .05f), yaw);

            // Maintenance catwalk platform with safety rail + 3 hooded sign floodlight fixtures.
            set[iron].Box(at + Vector3.up * 5.85f + f * .55f, new Vector3(12.2f, .10f, 1.0f), yaw);
            set[iron].Box(at + Vector3.up * 6.75f + f * 1.0f, new Vector3(12.2f, .06f, .06f), yaw);
            for (float lx = -5.6f; lx <= 5.61f; lx += 2.8f)
                set[iron].Box(at + r * lx + Vector3.up * 6.3f + f * 1.0f, new Vector3(.05f, .92f, .05f), yaw);
            foreach (float lx in new[] { -4.0f, 0f, 4.0f })
            {
                set[iron].Box(at + r * lx + Vector3.up * 5.95f + f * 1.35f, new Vector3(.10f, .10f, .9f), yaw);
                set[iron].Box(at + r * lx + Vector3.up * 6.08f + f * 1.72f, new Vector3(.52f, .24f, .36f), yaw);
                set[glowSignSoft].Box(at + r * lx + Vector3.up * 6.12f + f * 1.56f, new Vector3(.42f, .14f, .10f), yaw);
            }

            Emit(set, parent, "Billboard", "Lands", ShadowCastingMode.On);
            var lines = BillboardLines[(road.index * 2 + (side > 0 ? 0 : 1)) % BillboardLines.Length];
            SignText(parent, lines[0], at + Vector3.up * 9.35f + f * .08f, yaw + 180f, .155f, new Color(.06f, .06f, .06f));
            SignText(parent, lines[1], at + Vector3.up * 7.75f + f * .08f, yaw + 180f, .078f, new Color(.52f, .08f, .06f));
            if (lightCount < MaxLights)
            {
                var l = ExpansionKit.Light(parent, "Light source", Vector3.zero, new Color(1f, .9f, .75f), 3f, 14f, LightType.Spot, false, 80f, new Vector3(-30f, yaw + 180f, 0f));
                l.transform.position = at + Vector3.up * 5.6f + f * 2.2f;
                l.transform.rotation = Quaternion.LookRotation((at + Vector3.up * 8.6f) - l.transform.position);
                lightCount++;
            }
        }

        // Detroit rail yard: three ballasted tracks (cleanly skipping the overpass valley so tracks never float or clip the bridge),
        // detailed parked freight boxcars, an authentic brick sawtooth-roof Detroit factory with loading dock, and tapered smokestack.
        static void RailYard(Transform parent, W.Road road, float from, float to)
        {
            float bridgeClear = road.bridge.span * .5f + 58f;
            bool InBridgeCut(float s) => Mathf.Abs(s - road.bridge.s) < bridgeClear || W.ValleyDepth(road, s) > .35f;

            var set = new GeoSet(2f);
            for (int track = 0; track < 3; track++)
            {
                float d = 46f + track * 5f;
                for (float s = from + 40f; s < to - 40f; s += 2f)
                {
                    if (InBridgeCut(s) || InBridgeCut(s + 2f)) continue;
                    var c = road.PointAt(s) + road.Right(s) * d; c.y = W.GroundHeight(c.x, c.z);
                    float yaw = road.HeadingAt(s);
                    var right = road.Right(s);
                    // Gravel ballast bed seated into the ground under every track segment.
                    set[gravel].Box(c + Vector3.up * .02f, new Vector3(3.8f, .34f, 2.15f), yaw);
                    set[timber].Box(c + Vector3.up * .20f, new Vector3(2.55f, .14f, .24f), yaw);
                    foreach (int k in new[] { -1, 1 }) set[rust].Box(c + right * k * .72f + Vector3.up * .34f, new Vector3(.09f, .15f, 2.08f), yaw);
                }
            }
            // Detailed parked boxcars standing on the ballasted tracks (skipping the overpass valley).
            for (int k = 0; k < 8; k++)
            {
                float s = Mathf.Lerp(from + 110f, to - 150f, k / 7f) + W.Hash01(k, 1, 961) * 35f;
                if (InBridgeCut(s - 10f) || InBridgeCut(s + 10f)) continue;
                var c = road.PointAt(s) + road.Right(s) * (46f + (k % 3) * 5f); c.y = W.GroundHeight(c.x, c.z) + .40f;
                float yaw = road.HeadingAt(s);
                FreightCar(set, parent, c, road.Forward(s), road.Right(s), yaw, k, true);
            }
            Emit(set, parent, "Rail yard", "Lands");

            // Empty industrial Detroit brick factory: pilasters, dark factory windows with sparse amber security lights,
            // sawtooth skylight roof, concrete loading dock + steel canopy, and a tapered brick smokestack with warning beacon.
            float fs = (from + to) * .5f;
            if (InBridgeCut(fs - 40f) || InBridgeCut(fs + 40f)) fs = Mathf.Lerp(from + 220f, road.bridge.s - bridgeClear - 60f, .5f);
            var right2 = road.Right(fs);
            var front = road.PointAt(fs) + right2 * 78f; front.y = W.GroundHeight(front.x, front.z) - .15f;
            float fy = YawOf(-right2);
            var ff = Quaternion.Euler(0f, fy, 0f) * Vector3.forward;
            var fr = new Vector3(ff.z, 0f, -ff.x);
            var qFy = Quaternion.Euler(0f, fy, 0f);

            const float fw = 56f, fh = 11.5f, fd = 30f;
            var fCenter = front - ff * (fd * .5f);
            var fac = new GeoSet(2f);
            // Concrete foundation plinth & brick main industrial hall.
            fac[concrete].Box(fCenter + Vector3.up * .75f, new Vector3(fw + .8f, 1.5f, fd + .8f), fy);
            fac[brick].Box(fCenter + Vector3.up * (fh * .5f + .4f), new Vector3(fw, fh - .8f, fd), fy);
            fac[roofTar].Box(fCenter + Vector3.up * (fh + .08f), new Vector3(fw + .2f, .16f, fd + .2f), fy);
            // Stone cornice & parapet walls.
            fac[darkStone].Box(fCenter + Vector3.up * (fh + .35f), new Vector3(fw + .7f, .55f, fd + .7f), fy);
            // Projecting vertical brick pilasters with corbelled stone parapet pier caps & tall industrial steel-sash factory windows.
            int fBays = 7;
            float bayW = fw / fBays;
            for (int i = 0; i <= fBays; i++)
            {
                float bx = -fw * .5f + i * bayW;
                fac[darkStone].Box(front + fr * bx + Vector3.up * (fh * .5f + .35f), new Vector3(.88f, fh + 1.1f, .68f), fy);
                fac[concrete].Box(front + fr * bx + Vector3.up * (fh + .98f), new Vector3(1.06f, .22f, .86f), fy);
                if (i == fBays) continue;
                float cx = bx + bayW * .5f;
                // Two tiers of multi-pane industrial windows (mostly dark; 2 sparse amber security bays lit).
                foreach (float wy in new[] { 4.2f, 8.2f })
                {
                    // On ground-floor bays 2, 3, 4 facing the loading dock, put ribbed steel roll-up freight doors instead of low windows.
                    if (wy < 5f && i >= 2 && i <= 4)
                    {
                        var dc = front + fr * cx + Vector3.up * 2.95f + ff * .06f;
                        fac[iron].Box(dc, new Vector3(3.8f, 3.4f, .18f), fy);
                        fac[siloMetal].Box(dc + ff * .06f, new Vector3(3.4f, 3.1f, .10f), fy);
                        fac[concrete].Box(dc + Vector3.up * 1.82f + ff * .08f, new Vector3(4.1f, .28f, .30f), fy);
                        continue;
                    }
                    bool dimLit = (i == 1 && wy < 5f) || (i == 4 && wy > 6f);
                    var wc = front + fr * cx + Vector3.up * wy + ff * .06f;
                    fac[iron].Box(wc, new Vector3(bayW - 1.9f, 2.75f, .16f), fy);
                    fac[dimLit ? shopGlass : glass].Box(wc + ff * .05f, new Vector3(bayW - 2.25f, 2.4f, .10f), fy);
                    fac[concrete].Box(wc - Vector3.up * 1.44f + ff * .08f, new Vector3(bayW - 1.7f, .20f, .32f), fy);
                    fac[iron].Box(wc + ff * .10f, new Vector3(bayW - 2.2f, .08f, .06f), fy);
                    foreach (float mx in new[] { -1.6f, 0f, 1.6f })
                        fac[iron].Box(wc + fr * mx + ff * .10f, new Vector3(.08f, 2.4f, .06f), fy);
                }
            }
            // Three clerestory monitor skylight ridges + twin cylindrical industrial roof exhaust ventilators.
            var qMon = Quaternion.Euler(0f, fy + 90f, 0f);
            for (int sIdx = -1; sIdx <= 1; sIdx++)
            {
                var mon = fCenter - ff * (sIdx * 8.5f) + Vector3.up * (fh + .15f);
                fac[roofTar].Gable(mon, 6.2f, 2.8f, fw - 3f, qMon);
                fac[glass].Box(mon + ff * 2.95f + Vector3.up * .75f, new Vector3(fw - 5f, 1.1f, .12f), fy);
            }
            foreach (float vx in new[] { -14f, 14f })
            {
                var vp = fCenter + fr * vx + ff * 4f + Vector3.up * (fh + .15f);
                fac[siloMetal].Cylinder(vp, .75f, 2.4f, 10, true, false);
                fac[iron].Lathe(vp + Vector3.up * 2.35f, new[] { new Vector2(1.05f, 0f), new Vector2(0f, .55f) }, 10);
            }
            // Concrete rail-side loading dock platform + cantilevered steel dock canopy + warm hooded sodium dock lamps.
            var dock = front + ff * 2.2f;
            fac[concrete].Box(dock + Vector3.up * .65f, new Vector3(fw - 4f, 1.3f, 4.2f), fy);
            fac[timber].Box(dock + ff * 2.15f + Vector3.up * 1.05f, new Vector3(fw - 4f, .28f, .18f), fy);
            fac[steel].Box(front + ff * 2.4f + Vector3.up * 4.5f, new Vector3(fw - 8f, .18f, 4.8f), Quaternion.Euler(8f, fy, 0f), true, true);
            for (int cIdx = -2; cIdx <= 2; cIdx++)
            {
                var a = front + fr * (cIdx * 10f) + Vector3.up * 5.9f;
                var b = front + fr * (cIdx * 10f) + ff * 4.2f + Vector3.up * 4.2f;
                var rod = b - a;
                fac[iron].Box((a + b) * .5f, new Vector3(.08f, .08f, rod.magnitude), Quaternion.LookRotation(rod.normalized), true, true);
                // Hooded sodium dock lamp mounted under the canopy edge (emissive only, 0 extra real lights).
                var dl = front + fr * (cIdx * 10f) + ff * 3.8f + Vector3.up * 4.02f;
                fac[iron].Box(dl + Vector3.up * .08f, new Vector3(.46f, .12f, .46f), fy);
                fac[glowSodium].Box(dl - Vector3.up * .02f, new Vector3(.32f, .08f, .32f), fy);
            }
            Emit(fac, parent, "Empty factory", "Lands");
            Box(parent, "Empty factory", fCenter + Vector3.up * (fh * .5f), new Vector3(fw, fh + 3f, fd), fy);

            // Tapered industrial brick smokestack: square pedestal base, tapered shaft, iron hoops, corbelled crown & warning beacon.
            var stack = new GeoSet(2f);
            var foot = front + right2 * 40f; foot.y = W.GroundHeight(foot.x, foot.z) - .3f;
            stack[darkStone].Box(foot + Vector3.up * 2.8f, new Vector3(5.6f, 5.6f, 5.6f), fy);
            stack[concrete].Box(foot + Vector3.up * 5.75f, new Vector3(6.0f, .45f, 6.0f), fy);
            stack[brick].Lathe(foot + Vector3.up * 5.6f, new[]
            {
                new Vector2(2.45f, 0f), new Vector2(1.95f, 14f), new Vector2(1.48f, 28f),
                new Vector2(1.75f, 28.6f), new Vector2(1.80f, 29.5f), new Vector2(1.45f, 29.8f),
            }, 16, true, false);
            foreach (float hy in new[] { 10f, 16f, 22f, 28f, 33f })
            {
                float rBand = Mathf.Lerp(2.48f, 1.50f, Mathf.InverseLerp(5.6f, 33.6f, hy));
                stack[iron].Lathe(foot + Vector3.up * hy, new[] { new Vector2(rBand, 0f), new Vector2(rBand, .26f) }, 16, false, false);
            }
            stack[glowRed].Box(foot + Vector3.up * 35.8f, new Vector3(.42f, .42f, .42f));
            Emit(stack, parent, "Smokestack", "Lands");
            Box(parent, "Smokestack", foot + Vector3.up * 17.5f, new Vector3(4.8f, 35f, 4.8f));
        }

        // Country farmstead: weathered barn-red siding barn with X-braced doors, hayloft, cupola & stone base; 3 ribbed metal
        // silos with tension hoops & chutes; and a proper 2-storey white clapboard country farmhouse with pitched shingle roof & porch.
        static void Farm(Transform parent, W.Road road, float s, int side)
        {
            var right = road.Right(s) * side;
            var c = road.PointAt(s) + right * 70f; c.y = W.GroundHeight(c.x, c.z) - .15f;
            float yaw = YawOf(-right);
            var f = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward; var r = new Vector3(f.z, 0f, -f.x);
            var qYaw = Quaternion.Euler(0f, yaw, 0f);
            var set = new GeoSet(2f);

            // The barn: stone base, weathered barn-red wood siding, overhanging shingle roof with white rake trim, X-braced doors, hayloft & cupola.
            var barn = c - f * 12f;
            set[stone].Box(barn + Vector3.up * .48f, new Vector3(16.4f, .96f, 22.4f), yaw);
            set[redBarn].Box(barn + Vector3.up * 4.45f, new Vector3(16f, 7.1f, 22f), yaw);
            // Corner white trim boards.
            foreach (int sx in new[] { -1, 1 })
                foreach (int sz in new[] { -1, 1 })
                    set[cream].Box(barn + r * sx * 8.04f + f * sz * 11.04f + Vector3.up * 4.45f, new Vector3(.26f, 7.2f, .26f), yaw);
            // Steep overhanging shingle gable roof + white gable fascia/ridge cap.
            set[shingle].Gable(barn + Vector3.up * 8.0f, 17.6f, 6.2f, 23.6f, qYaw);
            set[redBarn].Gable(barn + f * .05f + Vector3.up * 8.0f, 15.9f, 5.75f, 21.95f, qYaw);
            set[cream].Box(barn + Vector3.up * 14.22f, new Vector3(.32f, .22f, 23.8f), yaw);
            foreach (int end in new[] { -1, 1 })
                foreach (int sx in new[] { -1, 1 })
                {
                    var ga = barn + f * end * 11.75f + r * sx * 8.8f + Vector3.up * 8.0f;
                    var gb = barn + f * end * 11.75f + Vector3.up * 14.2f;
                    var sl = gb - ga;
                    set[cream].Box((ga + gb) * .5f, new Vector3(.18f, .28f, sl.magnitude + .15f), Quaternion.LookRotation(sl.normalized), true, true);
                }
            // Double sliding barn doors with white perimeter frames, X-bracing, and overhead steel slide track.
            var doorFace = barn + f * 11.08f;
            set[iron].Box(doorFace + Vector3.up * 5.45f, new Vector3(9.4f, .14f, .16f), yaw);
            set[cream].Box(doorFace + Vector3.up * 2.9f, new Vector3(6.3f, 4.9f, .12f), yaw);
            set[redBarn].Box(doorFace + f * .06f + Vector3.up * 2.9f, new Vector3(5.8f, 4.45f, .08f), yaw);
            set[cream].Box(doorFace + f * .11f + Vector3.up * 2.9f, new Vector3(.16f, 4.5f, .06f), yaw);
            foreach (int ds in new[] { -1, 1 })
            {
                var leaf = doorFace + r * ds * 1.48f + f * .11f + Vector3.up * 2.9f;
                var dA = leaf - r * 1.32f - Vector3.up * 2.15f; var dB = leaf + r * 1.32f + Vector3.up * 2.15f;
                var dC = leaf - r * 1.32f + Vector3.up * 2.15f; var dD = leaf + r * 1.32f - Vector3.up * 2.15f;
                set[cream].Box((dA + dB) * .5f, new Vector3(.14f, .06f, (dB - dA).magnitude), Quaternion.LookRotation((dB - dA).normalized), true, true);
                set[cream].Box((dC + dD) * .5f, new Vector3(.14f, .06f, (dD - dC).magnitude), Quaternion.LookRotation((dD - dC).normalized), true, true);
            }
            // Upper hayloft window with warm glow, projecting hay-hood peak beam, side barn windows & hooded barn lamp.
            set[cream].Box(doorFace + Vector3.up * 9.8f, new Vector3(2.5f, 2.7f, .18f), yaw);
            set[glowSignSoft].Box(doorFace + f * .06f + Vector3.up * 9.8f, new Vector3(2.1f, 2.3f, .10f), yaw);
            set[cream].Box(doorFace + f * .12f + Vector3.up * 9.8f, new Vector3(.10f, 2.3f, .06f), yaw);
            set[cream].Box(doorFace + f * .12f + Vector3.up * 9.8f, new Vector3(2.1f, .10f, .06f), yaw);
            // Projecting timber hay-fork hoist beam under the front gable peak.
            set[timber].Box(doorFace + f * 1.15f + Vector3.up * 13.55f, new Vector3(.26f, .28f, 2.5f), yaw);
            set[iron].Box(doorFace + f * .55f + Vector3.up * 6.4f, new Vector3(.12f, .12f, 1.1f), yaw);
            set[iron].Box(doorFace + f * .95f + Vector3.up * 6.36f, new Vector3(.46f, .08f, .46f), yaw);
            set[glowWarm].Box(doorFace + f * .95f + Vector3.up * 6.20f, new Vector3(.28f, .22f, .28f), yaw);
            // Framed barn side windows along both flanks.
            foreach (int bs in new[] { -1, 1 })
                for (float bu = -7f; bu <= 7.1f; bu += 7f)
                {
                    var sw = barn + r * bs * 8.06f + f * bu + Vector3.up * 4.2f;
                    set[cream].Box(sw, new Vector3(.14f, 1.55f, 1.35f), yaw);
                    set[glass].Box(sw + r * bs * .04f, new Vector3(.08f, 1.30f, 1.10f), yaw);
                    set[cream].Box(sw + r * bs * .08f, new Vector3(.05f, 1.32f, .07f), yaw);
                    set[cream].Box(sw + r * bs * .08f, new Vector3(.05f, .07f, 1.12f), yaw);
                }
            // Rooftop ventilator cupola with dark louvres & metal weathervane spire.
            set[cream].Box(barn + Vector3.up * 15.0f, new Vector3(2.2f, 1.8f, 2.2f), yaw);
            set[darkStone].Box(barn + Vector3.up * 15.1f, new Vector3(2.3f, .9f, 1.6f), yaw);
            set[shingle].Gable(barn + Vector3.up * 15.9f, 2.7f, 1.1f, 2.7f, qYaw);
            set[iron].Cylinder(barn + Vector3.up * 16.95f, .04f, .9f, 6, true, false);
            Box(parent, "Barn", barn + Vector3.up * 6f, new Vector3(16f, 12f, 22f), yaw);

            // Three ribbed galvanized silos with concrete footings, tension hoops, chutes, steel ladder rails & domed caps.
            for (int k = 0; k < 3; k++)
            {
                var foot = barn + r * (12f + k * 6.5f) - f * 4f; foot.y = W.GroundHeight(foot.x, foot.z) - .3f;
                float sh = 15f + k * 2f;
                set[concrete].Cylinder(foot, 3.05f, 1.1f, 16, true, false);
                set[siloMetal].Cylinder(foot + Vector3.up * .8f, 2.8f, sh, 16, false, false);
                for (float hy = 2.4f; hy < sh; hy += 2.2f)
                    set[iron].Lathe(foot + Vector3.up * hy, new[] { new Vector2(2.85f, 0f), new Vector2(2.85f, .12f) }, 16, false, false);
                // Vertical unloading chute housing + twin steel ladder rails up the side.
                set[siloMetal].Box(foot + f * 2.85f + Vector3.up * (sh * .5f + .6f), new Vector3(.95f, sh - .8f, .9f), yaw);
                foreach (float lx in new[] { -.24f, .24f })
                    set[iron].Box(foot + f * 3.34f + r * lx + Vector3.up * (sh * .5f + .6f), new Vector3(.05f, sh - 1.2f, .05f), yaw);
                // Domed conical metal cap + peak ventilator.
                set[siloMetal].Lathe(foot + Vector3.up * (sh + .8f), new[] { new Vector2(2.96f, 0f), new Vector2(2.35f, 1.15f), new Vector2(1.25f, 1.95f), new Vector2(.35f, 2.35f), new Vector2(0f, 2.55f) }, 16);
                Box(parent, "Silo", foot + Vector3.up * (sh * .5f), new Vector3(5.4f, sh + 1f, 5.4f), yaw);
            }

            // Proper 2-storey white clapboard country farmhouse with pitched shingle roof, chimney, shutters, and covered front porch.
            var house = c + r * -18f + f * 6f; house.y = W.GroundHeight(house.x, house.z) - .15f;
            const float hw = 10.6f, hh = 6.4f, hd = 9.2f;
            var hBody = house - f * (hd * .5f);
            set[stone].Box(hBody + Vector3.up * .38f, new Vector3(hw + .3f, .76f, hd + .3f), yaw);
            set[whiteSiding].Box(hBody + Vector3.up * (hh * .5f + .35f), new Vector3(hw, hh - .7f, hd), yaw);
            set[shingle].Gable(hBody + Vector3.up * hh, hw + 1.1f, 3.4f, hd + 1.1f, qYaw);
            set[whiteSiding].Gable(hBody + Vector3.up * hh, hw - .05f, 3.1f, hd - .05f, qYaw);
            set[cream].Box(hBody + Vector3.up * (hh + 3.42f), new Vector3(.26f, .18f, hd + 1.2f), yaw);
            set[brick].Box(hBody + r * 3.2f - f * 1.2f + Vector3.up * (hh + 2.6f), new Vector3(1.0f, 3.6f, 1.0f), yaw);
            // Windows with warm lit panes & dark shutters on ground and upper floors.
            foreach (float wy in new[] { 2.0f, 4.7f })
                foreach (float wx in new[] { -3.4f, 0f, 3.4f })
                {
                    if (wy < 3f && Mathf.Abs(wx) < .5f) continue;   // front door sits here
                    var wp = house + r * wx + Vector3.up * wy + f * .06f;
                    set[cream].Box(wp, new Vector3(1.38f, 1.66f, .14f), yaw);
                    set[glowSignSoft].Box(wp + f * .04f, new Vector3(1.12f, 1.40f, .08f), yaw);
                    set[cream].Box(wp + f * .08f, new Vector3(1.14f, .07f, .04f), yaw);
                    set[cream].Box(wp + f * .08f, new Vector3(.07f, 1.42f, .04f), yaw);
                    foreach (int shSide in new[] { -1, 1 })
                        set[awningGreen].Box(wp + r * shSide * .92f + f * .04f, new Vector3(.42f, 1.62f, .08f), yaw);
                }
            // Front door + covered timber front porch with columns, balustrade, steps & warm lantern.
            set[doorPaint].Box(house + f * .06f + Vector3.up * 1.75f, new Vector3(1.15f, 2.25f, .12f), yaw);
            set[glowWarm].Box(house + r * .88f + f * .14f + Vector3.up * 2.25f, new Vector3(.18f, .26f, .18f), yaw);
            set[timber].Box(house + f * 1.45f + Vector3.up * .48f, new Vector3(hw + .2f, .24f, 2.9f), yaw);
            set[stone].Box(house + f * 1.45f + Vector3.up * .20f, new Vector3(hw, .42f, 2.7f), yaw);
            for (int st = 0; st < 3; st++)
                set[timber].Box(house + f * (3.0f + st * .34f) + Vector3.up * (.42f - st * .14f), new Vector3(2.2f, .14f, .34f), yaw);
            foreach (float px in new[] { -5.0f, -1.6f, 1.6f, 5.0f })
            {
                set[cream].Box(house + r * px + f * 2.72f + Vector3.up * 1.85f, new Vector3(.18f, 2.6f, .18f), yaw);
                set[cream].Box(house + r * px + f * 2.72f + Vector3.up * 3.06f, new Vector3(.28f, .14f, .28f), yaw);
                set[cream].Box(house + r * px + f * 2.72f + Vector3.up * .62f, new Vector3(.26f, .14f, .26f), yaw);
            }
            foreach (float rx in new[] { -3.3f, 3.3f })
            {
                set[cream].Box(house + r * rx + f * 2.72f + Vector3.up * 1.38f, new Vector3(3.3f, .09f, .10f), yaw);
                set[cream].Box(house + r * rx + f * 2.72f + Vector3.up * .74f, new Vector3(3.3f, .07f, .08f), yaw);
                for (float bx = -1.35f; bx <= 1.36f; bx += .45f)
                    set[cream].Box(house + r * (rx + bx) + f * 2.72f + Vector3.up * 1.06f, new Vector3(.05f, .62f, .05f), yaw);
            }
            set[shingle].Box(house + f * 1.55f + Vector3.up * 3.35f, new Vector3(hw + .6f, .18f, 3.3f), Quaternion.Euler(14f, yaw, 0f), true, true);
            Box(parent, "Farmhouse", hBody + Vector3.up * (hh * .5f), new Vector3(hw, hh + 2f, hd), yaw);

            Emit(set, parent, "Farm", "Lands");
            keepClear.Add((c, 45f));
        }

        // Three-rail weathered timber farm fences with posts seated firmly into terrain slopes.
        static void Fences(Transform parent, W.Road road, float from, float to)
        {
            for (float start = from; start < to; start += 200f)
            {
                var set = new GeoSet(1f);
                float end = Mathf.Min(to, start + 200f);
                foreach (int side in new[] { -1, 1 })
                    for (float s = start; s < end; s += 4f)
                    {
                        float d = road.WidthAt(s) * .5f + 16f;
                        var p = road.PointAt(s) + road.Right(s) * side * d; p.y = W.GroundHeight(p.x, p.z);
                        var q = road.PointAt(s + 4f) + road.Right(s + 4f) * side * d; q.y = W.GroundHeight(q.x, q.z);
                        if (!Clear(p) || !Clear(q)) continue;
                        float yaw = road.HeadingAt(s);
                        // Seat post 0.25 m deep into slope so posts never float.
                        set[timber].Box(p + Vector3.up * .55f, new Vector3(.15f, 1.65f, .15f), yaw);
                        var mid = (p + q) * .5f; var along = q - p; float len = along.magnitude;
                        var rot = Quaternion.LookRotation(along.normalized);
                        set[timber].Box(mid + Vector3.up * 1.12f, new Vector3(.06f, .11f, len), rot, true, true);
                        set[timber].Box(mid + Vector3.up * .74f, new Vector3(.06f, .11f, len), rot, true, true);
                        set[timber].Box(mid + Vector3.up * .38f, new Vector3(.06f, .11f, len), rot, true, true);
                    }
                Emit(set, parent, "Farm fence", "Lands", ShadowCastingMode.Off);
            }
        }

        // Timber utility poles with crossarms, steel V-braces, insulators, and properly sagging 4-segment catenary power lines.
        static void PowerLine(Transform parent, W.Road road, float from, float to, int side)
        {
            var set = new GeoSet(1f);
            Vector3? last = null;
            Vector3 lastR = Vector3.right;
            for (float s = from + 20f; s < to; s += 55f)
            {
                var r = road.Right(s);
                var p = road.PointAt(s) + r * side * (road.WidthAt(s) * .5f + 9f); p.y = W.GroundHeight(p.x, p.z) - .35f;
                if (!Clear(p)) { last = null; continue; }
                float yaw = road.HeadingAt(s);
                set[timber].Lathe(p, new[] { new Vector2(.20f, 0f), new Vector2(.14f, 11.2f) }, 7, true, false);
                set[timber].Box(p + Vector3.up * 10.35f, new Vector3(2.8f, .18f, .18f), yaw);
                // Diagonal steel crossarm V-braces + ceramic insulators.
                foreach (int bSide in new[] { -1, 1 })
                {
                    var ba = p + Vector3.up * 9.35f;
                    var bb = p + r * (bSide * .95f) + Vector3.up * 10.30f;
                    var br = bb - ba;
                    set[steel].Box((ba + bb) * .5f, new Vector3(.05f, .05f, br.magnitude), Quaternion.LookRotation(br.normalized), true, true);
                }
                foreach (float k in new[] { -1.15f, 0f, 1.15f })
                    set[iron].Cylinder(p + r * k + Vector3.up * 10.42f, .07f, .18f, 6, true, false);

                if (last.HasValue)
                {
                    // Four-segment parabolic catenary sag cleanly anchored from insulator to insulator.
                    const int wireSegs = 4;
                    foreach (float k in new[] { -1.15f, 0f, 1.15f })
                    {
                        var a = last.Value + lastR * k + Vector3.up * 10.56f;
                        var b = p + r * k + Vector3.up * 10.56f;
                        for (int w = 0; w < wireSegs; w++)
                        {
                            float t0 = w / (float)wireSegs, t1 = (w + 1) / (float)wireSegs;
                            float sag0 = 4f * t0 * (1f - t0) * 1.15f;
                            float sag1 = 4f * t1 * (1f - t1) * 1.15f;
                            var w0 = Vector3.Lerp(a, b, t0) - Vector3.up * sag0;
                            var w1 = Vector3.Lerp(a, b, t1) - Vector3.up * sag1;
                            var along = w1 - w0;
                            set[iron].Box((w0 + w1) * .5f, new Vector3(.032f, .032f, along.magnitude + .05f), Quaternion.LookRotation(along.normalized), true, true);
                        }
                    }
                }
                last = p; lastR = r;
                Box(parent, "Power pole", p + Vector3.up * 5.5f, new Vector3(.34f, 11f, .34f), yaw);
            }
            Emit(set, parent, "Power line", "Lands", ShadowCastingMode.Off);
        }

        // Angular craggy boulders deeply embedded in the ground with clustered companion outcrops (sandstone in desert/hills, snow-capped granite in pine hills).
        static void Boulders(Transform parent, W.Road road, float from, float to, int count, float minSize, float maxSize, Material rockMat, bool snowCap)
        {
            var set = new GeoSet(3f);
            for (int k = 0; k < count; k++)
            {
                int seed = 971 + road.index * 31;
                float s = Mathf.Lerp(from, to, W.Hash01(k, 1, seed));
                int side = W.Hash01(k, 2, seed) < .5f ? -1 : 1;
                float d = road.WidthAt(s) * .5f + 14f + W.Hash01(k, 3, seed) * 190f;
                var p = road.PointAt(s) + road.Right(s) * side * d;
                if (!Clear(p)) continue;
                p.y = W.GroundHeight(p.x, p.z);
                float size = Mathf.Lerp(minSize, maxSize, W.Hash01(k, 4, seed));
                float yaw = W.Hash01(k, 6, seed) * 360f;
                var radii = new Vector3(size * (.85f + W.Hash01(k, 7, seed) * .35f), size * (.55f + W.Hash01(k, 8, seed) * .28f), size * (.70f + W.Hash01(k, 5, seed) * .45f));
                CraggyRock(set[rockMat], p + Vector3.up * (radii.y * .22f), radii, yaw, seed + k * 13);
                if (snowCap && size > 1.8f)
                    CraggyRock(set[snowMat], p + Vector3.up * (radii.y * .58f), new Vector3(radii.x * .68f, radii.y * .22f, radii.z * .66f), yaw + 22f, seed + k * 17);
                // Cluster 1-2 smaller companion rocks hugging the base of large boulders so outcrops look geological.
                if (size > 2.4f)
                {
                    int extras = size > 4.4f ? 2 : 1;
                    for (int e = 0; e < extras; e++)
                    {
                        float ang = W.Hash01(k, 10 + e, seed) * Mathf.PI * 2f;
                        float dist = size * (.62f + W.Hash01(k, 14 + e, seed) * .45f);
                        var cp = p + new Vector3(Mathf.Cos(ang) * dist, 0f, Mathf.Sin(ang) * dist);
                        cp.y = W.GroundHeight(cp.x, cp.z);
                        float cs = size * (.32f + W.Hash01(k, 18 + e, seed) * .24f);
                        CraggyRock(set[rockMat], cp + Vector3.up * (cs * .16f), new Vector3(cs, cs * .55f, cs * .82f), ang * Mathf.Rad2Deg, seed + k * 29 + e * 7);
                    }
                    Box(parent, "Boulder", p + Vector3.up * (radii.y * .4f), new Vector3(radii.x * 1.45f, radii.y * 1.15f, radii.z * 1.45f), yaw);
                }
            }
            Emit(set, parent, "Boulders", "Lands");
        }

        // Faceted angular rock mesh with deterministic fracture planes and flat embedded base (reads as real stone, never a smooth bun).
        static void CraggyRock(Geo geo, Vector3 centre, Vector3 radii, float yaw, int seed)
        {
            const int rings = 4, slices = 7;
            var q = Quaternion.Euler(0f, yaw, 0f);
            var grid = new Vector3[rings + 1, slices];
            for (int r = 0; r <= rings; r++)
            {
                float v = r / (float)rings;
                float phi = Mathf.Lerp(-.38f * Mathf.PI, .48f * Mathf.PI, v);
                float cosP = Mathf.Cos(phi), sinP = Mathf.Sin(phi);
                for (int s = 0; s < slices; s++)
                {
                    float theta = s / (float)slices * Mathf.PI * 2f + (r % 2) * .24f;
                    // Deterministic angular displacement per vertex for natural rocky facets.
                    float n = (r == 0 || r == rings) ? 1f : .76f + .44f * W.Hash01(r * 11 + s, seed, 419);
                    float yScale = r == 0 ? .55f : 1f;
                    var local = new Vector3(Mathf.Cos(theta) * cosP * radii.x * n, sinP * radii.y * n * yScale, Mathf.Sin(theta) * cosP * radii.z * n);
                    grid[r, s] = centre + q * local;
                }
            }
            for (int r = 0; r < rings; r++)
                for (int s = 0; s < slices; s++)
                {
                    int s1 = (s + 1) % slices;
                    Vector3 a = grid[r, s], b = grid[r, s1], c = grid[r + 1, s1], d = grid[r + 1, s];
                    // Flat-shaded fracture facets (using face normals) catch crisp moonlight highlights like real stone.
                    var n1 = Vector3.Cross(b - a, c - a);
                    if (Vector3.Dot(n1, (a + b + c) / 3f - centre) < 0f) n1 = -n1;
                    geo.Tri(a, b, c, n1);
                    var n2 = Vector3.Cross(c - a, d - a);
                    if (Vector3.Dot(n2, (a + c + d) / 3f - centre) < 0f) n2 = -n2;
                    geo.Tri(a, c, d, n2);
                }
        }
    }
}
#endif
