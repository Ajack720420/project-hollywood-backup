#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectHollywood.Editor.WhiteParty
{
    public static partial class WhitePartyVisualPolish
    {
        public static void SurveyGondolas()
        {
            EditorSceneManager.OpenScene(WhitePartyBuilder.ScenePath, OpenSceneMode.Single);
            var lines = new List<string>();
            foreach (var mf in UnityEngine.Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None).Where(m => m.name.EndsWith("Gondola_LOD0")))
            {
                lines.Add(ScenePath(mf.transform) + " renderer " + mf.GetComponent<Renderer>().bounds);
                var levels = new Dictionary<float, List<Vector3>>();
                using (var data = MeshUtility.AcquireReadOnlyMeshData(mf.sharedMesh))
                using (var positions = new Unity.Collections.NativeArray<Vector3>(data[0].vertexCount, Unity.Collections.Allocator.Temp))
                using (var normals = new Unity.Collections.NativeArray<Vector3>(data[0].vertexCount, Unity.Collections.Allocator.Temp))
                {
                    data[0].GetVertices(positions); data[0].GetNormals(normals);
                    for (int i = 0; i < positions.Length; i++)
                    {
                        Vector3 p = mf.transform.TransformPoint(positions[i]), n = mf.transform.TransformDirection(normals[i]);
                        if (n.y < .94f) continue;
                        float y = Mathf.Round(p.y * 100) / 100;
                        if (!levels.TryGetValue(y, out var points)) levels[y] = points = new List<Vector3>();
                        points.Add(p);
                    }
                }
                foreach (var pair in levels.OrderBy(p => p.Key))
                {
                    var b = new Bounds(pair.Value[0], Vector3.zero); foreach (var p in pair.Value) b.Encapsulate(p);
                    if (b.size.x * b.size.z > .015f) lines.Add($"y {pair.Key:F3}, points {pair.Value.Count}, {b}");
                }
            }
            Directory.CreateDirectory(Output); File.WriteAllLines(Output + "/shelf-survey.txt", lines);
            Debug.Log("[WhitePartyPolish] Shelf surface survey saved.");
        }

        static void Groceries()
        {
            foreach (var r in sources.Where(s => s.name.StartsWith("Shelf stock "))) r.enabled = false;
            var brands = Enumerable.Range(0, 4).Select(_ => new PropMesh()).ToArray();
            var glass = new PropMesh(); var metal = new PropMesh(); var paper = new PropMesh(); var ink = new PropMesh(); var wheat = new PropMesh();
            // Measured from the imported LOD0's upward-facing shelf surfaces, including its scene floor offset.
            // This is a one-metre modular bay, not the 3.4-metre shelf assumed by the original block stock.
            var shelfTops = new[] { .265f, .635f, 1.015f, 1.385f, 1.765f };
            int count = 0;
            foreach (float x in new[] { -19.4f, -17.2f }) foreach (int side in new[] { -1, 1 })
                for (int tier = 0; tier < shelfTops.Length; tier++)
                    for (int slot = 0; slot < 5; slot++)
                    {
                        Vector3 p = V(x + side * .28f, shelfTops[tier], 14.8f + slot * .2f);
                        Quaternion q = Quaternion.LookRotation(Vector3.right * side);
                        var brand = brands[(slot / 3 + tier) % brands.Length]; count++;
                        if (tier == 0)
                        {
                            // Tinned food: rolled rims, a coloured sleeve and a stamped pull tab.
                            metal.Lathe(p, new[] { P(0, 0), P(.06f, 0), P(.064f, .012f), P(.064f, .181f), P(.06f, .193f), P(0, .193f) }, 12);
                            brand.Lathe(p, new[] { P(.0645f, .024f), P(.0645f, .168f) }, 12);
                            metal.Ring(p + Vector3.up * .185f, Vector3.up, .059f, .004f, 14, 4);
                            metal.Ring(p + V(0, .197f, .012f), Vector3.up, .015f, .003f, 10, 4);
                            paper.SoftBox(p + q * V(0, .095f, .065f), V(.075f, .055f, .002f), .001f, q);
                        }
                        else if (tier == 1)
                        {
                            // Narrow-neck glass drinks; labels and caps remain separate from the bottle material.
                            glass.Lathe(p, new[] { P(0, 0), P(.047f, 0), P(.055f, .014f), P(.055f, .18f), P(.049f, .205f), P(.025f, .228f), P(.023f, .27f), P(0, .27f) }, 12);
                            brand.Lathe(p, new[] { P(.0557f, .048f), P(.0557f, .144f) }, 12);
                            brand.Lathe(p, new[] { P(0, .27f), P(.028f, .27f), P(.028f, .285f), P(0, .285f) }, 12);
                            paper.SoftBox(p + q * V(0, .096f, .056f), V(.065f, .045f, .002f), .001f, q);
                        }
                        else if (tier == 2)
                        {
                            // Soft snack packets with crimped seams, instead of another row of cubes.
                            brand.SoftBox(p + Vector3.up * .12f, V(.145f, .24f, .09f), .038f, q);
                            metal.SoftBox(p + Vector3.up * .237f, V(.145f, .014f, .035f), .004f, q);
                            metal.SoftBox(p + Vector3.up * .008f, V(.145f, .014f, .035f), .004f, q);
                            paper.SoftBox(p + q * V(0, .16f, .048f), V(.11f, .06f, .002f), .001f, q);
                            wheat.Ellipsoid(p + q * V(0, .085f, .05f), V(.03f, .0015f, .035f), 4, 8, Quaternion.FromToRotation(Vector3.up, Vector3.right * side));
                        }
                        else
                        {
                            // Printed cereal cartons: title panel, grain emblem and fine print blocks.
                            brand.SoftBox(p + Vector3.up * .14f, V(.155f, .28f, .08f), .004f, q);
                            paper.SoftBox(p + q * V(0, .198f, .041f), V(.13f, .092f, .002f), .001f, q);
                            wheat.Rod(p + q * V(0, .045f, .043f), p + q * V(0, .13f, .043f), .002f, .002f, 4);
                            for (int j = 0; j < 3; j++) foreach (int s in new[] { -1, 1 })
                                wheat.Rod(p + q * V(0, .064f + j * .025f, .044f), p + q * V(s * .024f, .083f + j * .025f, .044f), .007f, .002f, 5);
                        }
                        // Printed label graphics remain geometry, so no extra texture memory is needed.
                        if (tier != 2)
                        {
                            float y = tier >= 3 ? .211f : .102f, depth = tier == 0 ? .067f : tier == 1 ? .058f : .043f;
                            ink.SoftBox(p + q * V(0, y, depth), V(tier >= 3 ? .095f : .042f, .009f, .001f), .0005f, q);
                            ink.SoftBox(p + q * V(0, y - .02f, depth), V(tier >= 3 ? .07f : .035f, .005f, .001f), .0005f, q);
                        }
                    }
            var colours = new[] { new Color(.65f, .12f, .075f), new Color(.08f, .25f, .48f), new Color(.77f, .51f, .1f), new Color(.12f, .37f, .22f) };
            for (int i = 0; i < brands.Length; i++) Emit("Bodega_packaging_" + i, brands[i], Mat("GroceryBrand" + i, colours[i], .3f));
            Emit("Bodega_bottle_glass", glass, Mat("BottleGreen", new Color(.09f, .22f, .12f), .7f, .05f));
            Emit("Bodega_tin_lids_and_packet_seams", metal, Mat("PackagingFoil", new Color(.57f, .61f, .6f), .5f, .55f));
            Emit("Bodega_printed_label_panels", paper, Mat("LabelPaper", new Color(.82f, .78f, .65f), .2f));
            Emit("Bodega_label_lettering_blocks", ink, Mat("LabelInk", new Color(.12f, .15f, .16f), .2f));
            Emit("Bodega_packaging_food_emblems", wheat, Mat("GrainGold", new Color(.83f, .6f, .17f), .24f));
            report.Add($"Bodega shelves: {count} cans, capped bottles, crimped snack bags and cereal cartons with printed label panels replace the coloured blocks.");
        }

        static void Hedges()
        {
            var hedges = Replace("Hedge"); Replace("Hedge snow");
            var core = new PropMesh(); var leaves = new PropMesh(); var tips = new PropMesh(); var snow = new PropMesh();
            foreach (var hedge in hedges)
            {
                Bounds b = hedge.bounds; bool alongZ = b.size.z > b.size.x;
                float length = alongZ ? b.size.z : b.size.x;
                Vector3 along = alongZ ? Vector3.forward : Vector3.right, across = alongZ ? Vector3.right : Vector3.forward;
                Vector3 size = b.size; size.y *= .9f;
                core.SoftBox(b.center, size, .22f);
                int clumps = Mathf.CeilToInt(length / .44f);
                for (int j = 0; j < clumps; j++)
                {
                    Vector3 at = b.center + along * ((j + .5f) / clumps - .5f) * length;
                    foreach (int side in new[] { -1, 1 })
                    {
                        Vector3 p = at + across * (side * .32f) + Vector3.up * R(.12f, .3f);
                        (j % 3 == 0 ? tips : leaves).Ellipsoid(p, V(.19f, .22f, .22f), 4, 8);
                    }
                    snow.Ellipsoid(at + Vector3.up * (b.extents.y - .03f + R(-.02f, .015f)), alongZ ? V(.43f, .075f, .28f) : V(.28f, .075f, .43f), 4, 10);
                }
            }
            Emit("Hedges_rounded_boxwood", core, Mat("ClippedBoxwood", new Color(.07f, .15f, .085f), .15f));
            Emit("Hedges_leaf_clusters", leaves, Mat("BoxwoodLeaves", new Color(.1f, .23f, .14f), .26f));
            Emit("Hedges_leaf_tips", tips, Mat("BoxwoodNewGrowth", new Color(.16f, .3f, .17f), .23f));
            Emit("Hedges_soft_snow_caps", snow, Original("Snow"));
            report.Add($"{hedges.Length} clipped hedges: rounded living foliage, varied leaf clusters and uneven snow caps.");
        }
    }
}
#endif
