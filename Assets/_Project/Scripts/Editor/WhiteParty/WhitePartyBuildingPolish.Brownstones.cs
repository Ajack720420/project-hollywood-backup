#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEngine;
using L = ProjectHollywood.Gameplay.WhitePartyLayout;

namespace ProjectHollywood.Editor.WhiteParty
{
    public static partial class WhitePartyBuildingPolish
    {
        static void Brownstones()
        {
            var lots = UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsSortMode.None)
                .Where(t => t.name.StartsWith("WhiteParty_Lot_", StringComparison.Ordinal)).OrderBy(t => t.name).ToArray();
            var palette = new[] { new Color(.68f, .43f, .29f), new Color(.39f, .25f, .23f), new Color(.81f, .63f, .48f),
                new Color(.59f, .35f, .27f), new Color(.7f, .4f, .3f), new Color(.54f, .53f, .47f) };
            var iron = Mat("PatinatedIron", new Color(.075f, .1f, .105f), "FireEscapeIron", .36f, .58f);
            var brass = Mat("AgedBrass", new Color(.58f, .4f, .19f), null, .48f, .72f);
            var cream = Mat("IvoryPaint", new Color(.75f, .72f, .62f), null, .32f);
            var walnut = Mat("WalnutSash", new Color(.16f, .095f, .065f), null, .36f);
            var evergreen = Mat("BottleGreenSash", new Color(.065f, .16f, .135f), null, .38f);
            var curtain = Mat("LinenCurtains", new Color(.58f, .49f, .36f), null, .16f, 0, new Color(.095f, .065f, .035f));
            var curtainBlue = Mat("SlateCurtains", new Color(.19f, .28f, .32f), null, .15f, 0, new Color(.025f, .045f, .06f));
            var roomWarm = Mat("ApartmentWarm", new Color(.85f, .61f, .32f), null, .3f, 0, new Color(.78f, .46f, .19f));
            var roomAmber = Mat("ApartmentAmber", new Color(.61f, .36f, .16f), null, .3f, 0, new Color(.36f, .19f, .07f));
            var roomCool = Mat("ApartmentTelevision", new Color(.24f, .38f, .51f), null, .3f, 0, new Color(.11f, .22f, .36f));
            var roomDark = Mat("ApartmentUnlit", new Color(.075f, .105f, .14f), null, .44f);
            var sillSnow = Original("Snow");
            int index = 0, windows = 0;
            foreach (var lot in lots)
            {
                int i = index++;
                var house = lot.Find("HOUSE");
                if (!house) throw new InvalidOperationException("Brownstone shell missing: " + lot.name);
                var b = new Batch("Brownstone_" + (i + 1).ToString("00"));
                var wall = Mat("Facade_" + i, palette[i], i == 4 ? "CityBrickRed" : "Brownstone", .22f);
                var stone = Mat("CarvedStone_" + i, palette[i] * .84f + new Color(.08f, .07f, .055f, 0), "CastStone", .22f);
                var lightStone = Mat("DressedStone_" + i, palette[i] * .72f + new Color(.22f, .2f, .17f, 0), "CastStone", .27f);
                Assign(house, "Walls", wall); Assign(house, "Party pilasters", wall);
                Assign(house, "Carved stone", stone); Assign(house, "Rusticated base", stone);
                Material sash = i % 3 == 0 ? cream : i % 3 == 1 ? evergreen : walnut;
                Assign(house, "Frame", sash); Assign(house, "Sill and lintel", lightStone);
                var f = new Face(lot.position, lot.right);

                // Tall panelled party piers and alternating quoins give each house its own readable boundary.
                foreach (float x in new[] { .2f, 9.3f })
                {
                    b.Box(stone, f, x, 6.3f, .075f, .32f, 9.8f, .15f, .018f);
                    foreach (float y in new[] { 1.55f, 4.45f, 7.75f, 10.85f })
                        b.Box(lightStone, f, x, y, .12f, .45f, .2f, .25f, .022f);
                    if (i % 2 == 0)
                        for (float y = 1.9f; y < 10.7f; y += .53f)
                            b.Box(lightStone, f, x, y, .11f, ((int)(y * 2) % 2 == 0 ? .52f : .38f), .25f, .09f, .01f);
                }
                // Panel reliefs occupy spandrels between windows, not their openings.
                foreach (float y in new[] { 4.85f, 8.05f })
                    foreach (float x in new[] { 1.6f, 4.75f, 7.9f })
                    {
                        b.Box(stone, f, x, y, .055f, 1.24f, .36f, .1f, .018f);
                        b.Box(lightStone, f, x, y, .115f, .97f, .17f, .04f, .008f);
                        if (i % 2 == 0) b.Curves(lightStone).Ellipsoid(f.P(x, y, .145f), V(.11f, .11f, .025f), 5, 8, f.rotation);
                    }
                // Entrance surround: fluted pilasters, fanlight, address plaque and a shallow overdoor pediment.
                foreach (float x in new[] { .44f, 2.26f })
                {
                    b.Box(lightStone, f, x, 2.69f, .16f, .22f, 2.93f, .22f, .02f);
                    for (int flute = -1; flute <= 1; flute++)
                        b.Rod(stone, f.P(x + flute * .045f, 1.58f, .28f), f.P(x + flute * .045f, 3.9f, .28f), .014f);
                    b.Box(lightStone, f, x, 1.36f, .2f, .35f, .3f, .3f, .02f);
                    b.Box(lightStone, f, x, 4.1f, .21f, .36f, .18f, .32f, .02f);
                }
                Arch(b, lightStone, f, 1.35f, 4.49f, .74f, .105f, .21f, .18f);
                Arch(b, stone, f, 1.35f, 4.49f, .87f, .09f, .12f, .12f);
                b.Box(lightStone, f, 1.35f, 4.51f, .2f, 1.8f, .1f, .27f, .018f);
                b.Box(lightStone, f, 1.35f, 5.26f, .23f, .18f, .25f, .24f, .015f);
                for (int ray = 1; ray < 6; ray++)
                {
                    float a = ray * Mathf.PI / 6;
                    b.Rod(brass, f.P(1.35f, 4.52f, .18f), f.P(1.35f + Mathf.Cos(a) * .64f, 4.52f + Mathf.Sin(a) * .64f, .18f), .009f);
                }
                b.Box(iron, f, 2.88f, 2.49f, .065f, .46f, .23f, .09f, .025f);
                Text(b, (360 + i * 2).ToString(), f, 2.88f, 2.49f, .115f, .018f, new Color(.86f, .73f, .43f));
                b.Box(brass, f, 2.67f, 1.82f, .09f, .09f, .22f, .07f, .012f);
                b.Curves(iron).Ellipsoid(f.P(2.67f, 1.82f, .135f), V(.025f, .025f, .012f), 4, 7, f.rotation);

                // Newel finials replace the square-cut silhouette without narrowing the seven-step chase route.
                foreach (float x in new[] { .29f, 2.41f })
                {
                    Vector3 foot = f.P(x, .17f, 3.38f);
                    b.Curves(iron).Lathe(foot, new[] { new Vector2(.11f, 0), new Vector2(.11f, .12f), new Vector2(.065f, .15f),
                        new Vector2(.055f, .67f), new Vector2(.1f, .72f), new Vector2(.07f, .8f), new Vector2(.015f, .92f) }, 10);
                    b.Curves(sillSnow).Ellipsoid(foot + Vector3.up * .8f, V(.075f, .025f, .075f), 4, 8);
                }

                foreach (var unit in house.GetComponentsInChildren<Transform>(true).Where(t => t.parent == house && t.name.StartsWith("Window ", StringComparison.Ordinal)))
                {
                    var frame = unit.Find("LOD0/Frame");
                    if (!frame) continue;
                    var bounds = frame.GetComponent<MeshFilter>().sharedMesh.bounds;
                    float width = bounds.size.x, height = bounds.size.y;
                    var wf = new Face(unit.position, unit.right);
                    int window = windows++; int variant = (i * 13 + window * 7) % 11;
                    Material room = variant < 5 ? roomWarm : variant < 7 ? roomAmber : variant == 7 ? roomCool : roomDark;
                    // Original lit-room cards were 0.9 m inside a solid black upper-floor block. Put these behind the
                    // sash/glass but in front of that closed-floor fill, so a lit apartment actually appears lit.
                    foreach (var old in unit.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.name == "Lit room" || r.name == "Dark room")) old.enabled = false;
                    b.Box(room, wf, 0, height * .5f, -.275f, width - .12f, height - .11f, .012f);
                    var cloth = variant == 7 ? curtainBlue : curtain;
                    float curtainWidth = variant % 3 == 0 ? width * .27f : width * .17f;
                    foreach (int side in new[] { -1, 1 })
                    {
                        float x = side * (width * .5f - .08f - curtainWidth * .5f);
                        for (int pleat = 0; pleat < 4; pleat++)
                            b.Box(cloth, wf, x + (pleat - 1.5f) * curtainWidth / 4, height * .51f, -.245f + (pleat % 2) * .008f,
                                curtainWidth / 4, height - .17f, .018f);
                    }
                    if (variant % 4 == 0)
                    {
                        float hem = height * (.48f + (variant % 3) * .11f);
                        b.Box(curtain, wf, 0, (hem + height - .08f) * .5f, -.228f, width - .16f, height - .08f - hem, .014f);
                        for (float y = hem; y < height - .08f; y += .075f)
                            b.Box(sash, wf, 0, y, -.216f, width - .16f, .008f, .008f);
                    }
                    // Moulded sill brackets and differentiated arched/flat hoods on the top storey.
                    foreach (float x in new[] { -width * .42f, width * .42f })
                        b.Box(lightStone, wf, x, -.2f, .09f, .13f, .25f, .23f, .015f);
                    if (unit.position.y > 8 && i % 2 == 0)
                        Arch(b, lightStone, wf, 0, height + .28f, width * .5f + .18f, .08f, .1f, .12f);
                    if (variant < 7)
                    {
                        // A low sill plant and lamp silhouette suggest a room rather than a uniformly glowing rectangle.
                        b.Box(walnut, wf, width * .18f, .22f, -.239f, .15f, .21f, .027f, .012f);
                        b.Curves(evergreen).Ellipsoid(wf.P(width * .18f, .4f, -.23f), V(.13f, .16f, .018f), 5, 8, wf.rotation);
                    }
                }

                // Chimney caps, individual clay flues, zinc flashing and a ridge skylight. One cap per stack: the builder
                // merges a house's stacks into one "Chimney" mesh, and capping its bounds floated a 7.9 m slab between two.
                foreach (var cb in house.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.name == "Chimney").SelectMany(ChimneyStacks))
                {
                    float y = cb.max.y;
                    var p = new Face(V(cb.center.x, 0, cb.center.z), lot.right);
                    b.Box(lightStone, p, 0, y + .04f, 0, cb.size.x + .18f, .12f, cb.size.z + .18f, .018f);
                    foreach (float x in new[] { -.22f, .22f })
                    {
                        var flue = Mat("ClayFlue", new Color(.47f, .21f, .12f), "Terracotta", .19f);
                        b.Curves(flue).Lathe(p.P(x, y + .1f, 0), new[] { new Vector2(.105f, 0), new Vector2(.105f, .38f),
                            new Vector2(.14f, .4f), new Vector2(.14f, .48f), new Vector2(.078f, .48f), new Vector2(.078f, .12f) }, 10);
                    }
                }
                RoofSkylight(b, new Face(lot.TransformPoint(V(5.4f, 11.34f, 6.5f)), lot.right), 1.5f, 2.2f);
                b.Emit();
            }
            report.Add($"Six distinct brownstones: carved stone piers, fanlight surrounds, fluting, address plates, newels, chimney pots, skylights and {windows} visible recessed apartment interiors.");
        }

        // World bounds of each stack in a merged chimney mesh: its connected pieces (triangles joined by shared or
        // coincident vertices), with pieces whose boxes touch counted as one stack.
        static System.Collections.Generic.List<Bounds> ChimneyStacks(MeshRenderer chimney)
        {
            var stacks = new System.Collections.Generic.List<Bounds>();
            var mesh = chimney.GetComponent<MeshFilter>().sharedMesh;
            if (!mesh) return stacks;
            var verts = mesh.vertices; var tris = mesh.triangles; var parent = Enumerable.Range(0, verts.Length).ToArray();
            int Find(int i) { while (parent[i] != i) { parent[i] = parent[parent[i]]; i = parent[i]; } return i; }
            var weld = new System.Collections.Generic.Dictionary<Vector3Int, int>();
            for (int i = 0; i < verts.Length; i++)
            {
                var key = Vector3Int.RoundToInt(verts[i] * 1000f);
                if (weld.TryGetValue(key, out var other)) parent[Find(i)] = Find(other); else weld[key] = i;
            }
            for (int k = 0; k < tris.Length; k += 3) { parent[Find(tris[k + 1])] = Find(tris[k]); parent[Find(tris[k + 2])] = Find(tris[k]); }
            var toWorld = chimney.transform.localToWorldMatrix;
            foreach (var piece in Enumerable.Range(0, verts.Length).GroupBy(Find))
            {
                var b = new Bounds(toWorld.MultiplyPoint3x4(verts[piece.First()]), Vector3.zero);
                foreach (int i in piece) b.Encapsulate(toWorld.MultiplyPoint3x4(verts[i]));
                stacks.Add(b);
            }
            for (bool merged = true; merged;)
            {
                merged = false;
                for (int i = 0; i < stacks.Count && !merged; i++)
                    for (int j = i + 1; j < stacks.Count && !merged; j++)
                    {
                        var e = stacks[i]; e.Expand(.02f);
                        if (!e.Intersects(stacks[j])) continue;
                        var u = stacks[i]; u.Encapsulate(stacks[j]); stacks[i] = u; stacks.RemoveAt(j); merged = true;
                    }
            }
            return stacks;
        }

        static void RoofSkylight(Batch b, Face f, float width, float length)
        {
            var zinc = Mat("WeatheredZinc", new Color(.31f, .38f, .39f), "CorniceIron", .46f, .6f);
            var glass = Mat("SkylightGlass", new Color(.1f, .2f, .26f), null, .88f, .3f);
            b.Box(zinc, f, 0, .16f, 0, width + .15f, .32f, length + .15f, .025f);
            foreach (int side in new[] { -1, 1 })
            {
                var rot = f.rotation * Quaternion.Euler(0, 0, -side * 22);
                Vector3 centre = f.P(side * width * .25f, .46f, 0);
                b.Mesh(glass).Box(centre, V(width * .55f, .03f, length), rot);
                foreach (float z in new[] { -length * .5f, 0, length * .5f })
                    b.Mesh(zinc).Box(centre + f.normal * z, V(width * .55f, .055f, .055f), rot);
            }
            b.Rod(zinc, f.P(0, .63f, -length * .5f), f.P(0, .63f, length * .5f), .035f, 8);
            b.Box(Original("Snow"), f, 0, .34f, length * .5f + .05f, width + .18f, .05f, .12f, .01f);
        }
    }
}
#endif
