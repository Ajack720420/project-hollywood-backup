#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using ProjectHollywood.Editor.FreakwoodHills;
using UnityEngine;
using UnityEngine.Rendering;
using W = ProjectHollywood.Gameplay.HangoutWorldLayout;

namespace ProjectHollywood.Editor.HangoutWorld
{
    // New York houses along the towns and the hub's avenues. Each kind of house is one shared mesh (built once, placed many
    // times, never static-batched) with an LOD box behind it, so hundreds of houses cost little memory. The walls carry the
    // White Party's painted-window facades (12 m tiles: six 2 m bays, four 3 m storeys, lit windows in the emission map), read
    // only, never changed; the modelled parts are lined up with the painted bays: sills and lintels, string courses, a
    // cornice, a stone base, stoops with iron railings, panelled doors under a lit transom, chimneys. The colours are the
    // eight variants of the plan's kit (brownstone, chocolate, rose, red brick, limestone, painted white, sage, buff brick);
    // apartment blocks with water towers and walk-ups over shops fill the hub's corners and the snowy outskirts.
    public static partial class HangoutWorldBuilder
    {
        const float HouseDepth = 11f, Storey = 3f, Setback = 1.6f;
        static Material facadeSlot;
        static readonly Dictionary<string, (Mesh mesh, Material[] materials)> houseMeshes = new Dictionary<string, (Mesh, Material[])>();
        static readonly List<(Vector3 centre, float radius)> keepClear = new List<(Vector3, float)>();

        enum Facade { Brownstone, Chocolate, Rose, RedBrick, Limestone, PaintedWhite, Sage, BuffBrick }

        static void HouseMaterials()
        {
            string F = WpTex + "Facades/";
            var brickNorm = Normal(WpTex + "Bricks002/Bricks002_1K-JPG_NormalGL.jpg");
            var stoneNorm = Normal(WpTex + "Concrete035/Concrete035_1K-JPG_NormalGL.jpg");
            Material Make(string name, string set, Color tint, bool isBrick) =>
                Mat("Facade" + name, tint, .18f, 0f, Tex(F + set + "_albedo.png"), isBrick ? brickNorm : stoneNorm,
                    new Color(1.45f, 1.25f, 1.05f), Tex(F + set + "_lit.png"), normalScale: isBrick ? .45f : .35f);
            facades = new[]
            {
                Make("Brownstone", "prewar_stone", new Color(.62f, .46f, .37f), false),
                Make("Chocolate", "dark_brick", new Color(.82f, .78f, .76f), true),
                Make("Rose", "prewar_stone", new Color(.84f, .63f, .57f), false),
                Make("RedBrick", "tenement_brick", new Color(.94f, .90f, .88f), true),
                Make("Limestone", "prewar_stone", new Color(.98f, .96f, .92f), false),
                Make("PaintedWhite", "prewar_stone", new Color(1.06f, 1.06f, 1.04f), false),
                Make("Sage", "prewar_stone", new Color(.70f, .78f, .66f), false),
                Make("BuffBrick", "tenement_brick", new Color(1.18f, .98f, .72f), true),
            };
            facadeSlot = facades[0];
        }

        // ---------------------------------------------------------------- the kit's meshes

        /// <summary>A row house: <paramref name="bays"/> 2 m bays wide, <paramref name="storeys"/> high, a stoop at the left (-1),
        /// right (1) or none (0). Front at z = 0 facing +Z, x from 0 to the width, back at -HouseDepth.</summary>
        static (Mesh mesh, Material[] materials) RowHouse(int bays, int storeys, int stoop, bool lod)
        {
            string key = $"Row_{bays}_{storeys}_{stoop}_{(lod ? 1 : 0)}";
            if (houseMeshes.TryGetValue(key, out var made)) return made;
            float w = bays * 2f, h = storeys * Storey, d = HouseDepth;
            var body = new Geo(12f); var trimG = new Geo(2f); var roof = new Geo(4f); var railG = new Geo(1f); var doorG = new Geo(1f); var glowG = new Geo(1f); var baseG = new Geo(2f);
            body.Box(new Vector3(w * .5f, h * .5f, -d * .5f), new Vector3(w, h, d), Quaternion.identity, false, false);
            roof.Box(new Vector3(w * .5f, h + .05f, -d * .5f), new Vector3(w + .02f, .1f, d + .02f));
            if (!lod)
            {
                int doorBay = stoop < 0 ? 0 : stoop > 0 ? bays - 1 : bays / 2;
                float doorX = doorBay * 2f + 1f;
                float doorSill = stoop != 0 ? 1.2f : .15f;
                // Stone base course and the cornice.
                baseG.Box(new Vector3(w * .5f, .28f, -d * .5f + .04f), new Vector3(w + .1f, .56f, d + .1f));
                trimG.Box(new Vector3(w * .5f, h - .14f, .12f), new Vector3(w + .1f, .28f, .26f));
                trimG.Box(new Vector3(w * .5f, h + .28f, .26f), new Vector3(w + .3f, .5f, .55f));
                trimG.Box(new Vector3(w * .5f, h + .6f, .32f), new Vector3(w + .4f, .14f, .66f));
                for (int k = 0; k < bays * 2; k++) trimG.Box(new Vector3(.5f + k, h + .02f, .3f), new Vector3(.18f, .2f, .2f));   // brackets
                // String courses between storeys.
                for (int f = 1; f < storeys; f++) trimG.Box(new Vector3(w * .5f, f * Storey - .02f, .04f), new Vector3(w + .04f, .1f, .1f));
                // Sills, lintels, and central stone keystones on the painted windows (bays centred on odd metres; windows .66-2.3 m above each floor line).
                for (int f = 0; f < storeys; f++)
                    for (int b = 0; b < bays; b++)
                    {
                        if (f == 0 && b == doorBay) continue;
                        float x = b * 2f + 1f, y = f * Storey;
                        trimG.Box(new Vector3(x, y + .62f, .07f), new Vector3(1.14f, .09f, .16f));
                        trimG.Box(new Vector3(x, y + 2.38f, .06f), new Vector3(1.20f, .18f, .13f));
                        trimG.Box(new Vector3(x, y + 2.40f, .09f), new Vector3(.22f, .26f, .14f));
                    }
                // The door: a panelled leaf under a lit transom, stone surround, and hooded wrought-iron porch lantern.
                doorG.Box(new Vector3(doorX, doorSill + 1.15f, .06f), new Vector3(1.1f, 2.3f, .1f));
                doorG.Box(new Vector3(doorX - .28f, doorSill + 1.6f, .12f), new Vector3(.36f, .7f, .03f));
                doorG.Box(new Vector3(doorX + .28f, doorSill + 1.6f, .12f), new Vector3(.36f, .7f, .03f));
                doorG.Box(new Vector3(doorX - .28f, doorSill + .65f, .12f), new Vector3(.36f, .7f, .03f));
                doorG.Box(new Vector3(doorX + .28f, doorSill + .65f, .12f), new Vector3(.36f, .7f, .03f));
                glowG.Box(new Vector3(doorX, doorSill + 2.52f, .06f), new Vector3(1f, .32f, .08f));
                trimG.Box(new Vector3(doorX - .66f, doorSill + 1.4f, .1f), new Vector3(.2f, 2.8f, .2f));
                trimG.Box(new Vector3(doorX + .66f, doorSill + 1.4f, .1f), new Vector3(.2f, 2.8f, .2f));
                trimG.Box(new Vector3(doorX, doorSill + 2.86f, .16f), new Vector3(1.66f, .22f, .34f));
                trimG.Box(new Vector3(doorX, doorSill + 3.00f, .20f), new Vector3(1.76f, .08f, .40f));
                // Hooded iron porch lantern bracket instead of a bare floating glow cube.
                railG.Box(new Vector3(doorX + .95f, doorSill + 2.06f, .14f), new Vector3(.24f, .07f, .24f));
                railG.Box(new Vector3(doorX + .95f, doorSill + 1.74f, .14f), new Vector3(.20f, .05f, .20f));
                railG.Box(new Vector3(doorX + .95f, doorSill + 2.12f, .07f), new Vector3(.06f, .16f, .14f));
                glowG.Box(new Vector3(doorX + .95f, doorSill + 1.90f, .14f), new Vector3(.14f, .24f, .14f));
                if (stoop != 0)
                {
                    // Stoop: a landing at the parlour floor and six steps down toward the street, stone cheek walls, iron rails & newel caps.
                    baseG.Box(new Vector3(doorX, .6f, .55f), new Vector3(1.9f, 1.2f, 1.1f));
                    for (int k = 0; k < 6; k++)
                    {
                        float top = 1.2f - k * .2f, z0 = 1.1f + k * .34f;
                        baseG.Box(new Vector3(doorX, top * .5f - .1f, z0 + .17f), new Vector3(1.6f, top - .2f + .2f, .34f));
                    }
                    foreach (int side in new[] { -1, 1 })
                    {
                        float x = doorX + side * .9f;
                        baseG.Box(new Vector3(x, .5f, 1.9f), new Vector3(.22f, 1f, 1.8f));
                        var tilt = Quaternion.Euler(Mathf.Atan2(1.2f, 2.1f) * Mathf.Rad2Deg, 0f, 0f);
                        railG.Box(new Vector3(x, 1.95f, 1.75f), new Vector3(.05f, .05f, 2.5f), tilt, true, true);
                        for (int p = 0; p < 4; p++) railG.Box(new Vector3(x, 1.3f + (3 - p) * .3f - .25f, 1.0f + p * .6f), new Vector3(.03f, .9f, .03f));
                        railG.Box(new Vector3(x, 1.18f, 2.75f), new Vector3(.11f, .11f, .11f));
                    }
                }
                else baseG.Box(new Vector3(doorX, .08f, .4f), new Vector3(1.6f, .16f, .8f));
                // An iron area railing along the front, either side of the stoop.
                float fenceZ = 2.6f;
                for (float x = .1f; x < w - .05f; x += .5f)
                {
                    if (stoop != 0 && Mathf.Abs(x - doorX) < 1.1f) continue;
                    railG.Box(new Vector3(x, .5f, fenceZ), new Vector3(.03f, 1f, .03f));
                }
                for (int seg = 0; seg < 2; seg++)
                {
                    float x0 = seg == 0 ? 0f : (stoop != 0 ? doorX + 1.1f : w * .5f), x1 = seg == 0 ? (stoop != 0 ? doorX - 1.1f : w * .5f) : w;
                    if (x1 - x0 < .2f) continue;
                    railG.Box(new Vector3((x0 + x1) * .5f, .98f, fenceZ), new Vector3(x1 - x0, .05f, .05f));
                    railG.Box(new Vector3((x0 + x1) * .5f, .2f, fenceZ), new Vector3(x1 - x0, .04f, .04f));
                }
                // Corbelled chimney stack with stone cap & twin flue pots, plus rear parapet lip.
                baseG.Box(new Vector3(w - 1.2f, h + 1f, -d + 1.4f), new Vector3(.9f, 2f, 1.2f));
                trimG.Box(new Vector3(w - 1.2f, h + 2.08f, -d + 1.4f), new Vector3(1.08f, .18f, 1.38f));
                foreach (float fz in new[] { -.26f, .26f })
                    baseG.Cylinder(new Vector3(w - 1.2f, h + 2.16f, -d + 1.4f + fz), .14f, .34f, 6, true, false);
                trimG.Box(new Vector3(w * .5f, h + .3f, -d + .1f), new Vector3(w, .6f, .2f));
            }
            var parts = new List<(Material, Geo)> { (facadeSlot, body), (roofTar, roof) };
            if (!lod) parts.AddRange(new[] { (trim, trimG), (darkStone, baseG), (ironRail, railG), (doorPaint, doorG), (glowWarm, glowG) });
            made = Combine("HouseKit", key, parts);
            houseMeshes[key] = made;
            return made;
        }

        /// <summary>An apartment block or walk-up: a box of painted facade, cornice and parapet, a bulkhead, maybe a water
        /// tower; with a shopfront (framed warm glass, mullions, soft sign band, awning) along the ground floor when <paramref name="shops"/>,
        /// and snow caps on roofs, cornices and awnings when <paramref name="snow"/>.</summary>
        static (Mesh mesh, Material[] materials) Block(int bays, int storeys, int depthBays, bool tower, bool shops, bool lod, bool snow = false, Material awningMat = null)
        {
            var aw = awningMat ?? redBarn;
            string key = $"Block_{bays}_{storeys}_{depthBays}_{tower}_{shops}_{snow}_{(shops && !lod ? aw.name : "0")}_{(lod ? 1 : 0)}";
            if (houseMeshes.TryGetValue(key, out var made)) return made;
            float w = bays * 2f, h = storeys * Storey, d = depthBays * 2f;
            var body = new Geo(12f); var trimG = new Geo(2f); var roof = new Geo(4f); var steelG = new Geo(1f); var glassG = new Geo(1f); var glowG = new Geo(1f); var timberG = new Geo(1f); var awning = new Geo(1f); var snowG = new Geo(3f);
            body.Box(new Vector3(w * .5f, h * .5f, -d * .5f), new Vector3(w, h, d), Quaternion.identity, false, false);
            roof.Box(new Vector3(w * .5f, h + .05f, -d * .5f), new Vector3(w, .1f, d));
            if (snow) snowG.Box(new Vector3(w * .5f, h + .14f, -d * .5f), new Vector3(w - .25f, .14f, d - .25f));
            if (!lod)
            {
                trimG.Box(new Vector3(w * .5f, h + .35f, .2f), new Vector3(w + .4f, .7f, .5f));
                trimG.Box(new Vector3(w * .5f, h + .8f, -d * .5f), new Vector3(w, .2f, d));   // parapet cap (reads as a lip from below)
                trimG.Box(new Vector3(w * .5f, h + .55f, -d + .15f), new Vector3(w, 1.1f, .3f));
                trimG.Box(new Vector3(.15f, h + .55f, -d * .5f), new Vector3(.3f, 1.1f, d));
                trimG.Box(new Vector3(w - .15f, h + .55f, -d * .5f), new Vector3(.3f, 1.1f, d));
                if (snow)
                {
                    snowG.Box(new Vector3(w * .5f, h + .76f, .22f), new Vector3(w + .38f, .14f, .52f));
                    snowG.Box(new Vector3(w * .5f, h + .96f, -d * .5f), new Vector3(w - .05f, .14f, d - .05f));
                }
                for (int f = 1; f < storeys; f += 2)
                {
                    trimG.Box(new Vector3(w * .5f, f * Storey - .02f, .04f), new Vector3(w + .04f, .1f, .1f));
                    if (snow) snowG.Box(new Vector3(w * .5f, f * Storey + .06f, .06f), new Vector3(w, .07f, .10f));
                }
                var bulk = new Vector3(Mathf.Min(w - 3f, 4f), h, -d * .5f);
                trimG.Box(bulk + new Vector3(0f, 1.4f, 0f), new Vector3(3.2f, 2.8f, 3f));
                if (snow) snowG.Box(bulk + new Vector3(0f, 2.86f, 0f), new Vector3(3.25f, .14f, 3.05f));
                if (tower)
                {
                    var t = new Vector3(w * .65f, h, -d * .55f);
                    var legs = new[] { new Vector3(-1.3f, 0, -1.3f), new Vector3(1.3f, 0, -1.3f), new Vector3(1.3f, 0, 1.3f), new Vector3(-1.3f, 0, 1.3f) };
                    foreach (var o in legs)
                        steelG.Box(t + o + Vector3.up * 1.6f, new Vector3(.18f, 3.2f, .18f));
                    // Diagonal steel X-bracing between water tower trestle legs + platform frame.
                    for (int li = 0; li < 4; li++)
                    {
                        var a = t + legs[li] + Vector3.up * .3f;
                        var b = t + legs[(li + 1) % 4] + Vector3.up * 2.9f;
                        var c = t + legs[li] + Vector3.up * 2.9f;
                        var dd = t + legs[(li + 1) % 4] + Vector3.up * .3f;
                        var d1 = b - a; var d2 = dd - c;
                        steelG.Box((a + b) * .5f, new Vector3(.08f, .08f, d1.magnitude), Quaternion.LookRotation(d1.normalized), true, true);
                        steelG.Box((c + dd) * .5f, new Vector3(.08f, .08f, d2.magnitude), Quaternion.LookRotation(d2.normalized), true, true);
                    }
                    steelG.Box(t + Vector3.up * 3.15f, new Vector3(3.1f, .18f, 3.1f));
                    timberG.Cylinder(t + Vector3.up * 3.24f, 1.9f, 3.4f, 14, false, true);
                    // Iron tension hoops tightening the wooden stave barrel (tighter spaced at bottom where water pressure is highest).
                    foreach (float hy in new[] { 3.55f, 4.0f, 4.55f, 5.2f, 5.95f, 6.45f })
                        steelG.Lathe(t + Vector3.up * hy, new[] { new Vector2(1.95f, 0f), new Vector2(1.95f, .08f) }, 14, false, false);
                    timberG.Lathe(t + Vector3.up * 6.64f, new[] { new Vector2(2.08f, 0f), new Vector2(.15f, 1.5f), new Vector2(0f, 1.6f) }, 14);
                    steelG.Cylinder(t + Vector3.up * 8.15f, .04f, .65f, 6, true, false);
                }
                if (shops)
                {
                    // Shopfronts: stepped stone stallriser plinth, framed reflective display bays, storefront entry doors with transoms,
                    // profiled sign cornice frieze, and pitched fabric awnings with hanging valance drop skirts & iron tie-rods.
                    glassG.Box(new Vector3(w * .5f, 1.72f, .11f), new Vector3(w - .5f, 2.55f, .05f));
                    trimG.Box(new Vector3(w * .5f, .28f, .18f), new Vector3(w + .04f, .56f, .28f));   // stone stallriser plinth
                    steelG.Box(new Vector3(w * .5f, .60f, .20f), new Vector3(w + .08f, .10f, .30f));   // sill lip
                    // Transom rail bar across all shop windows.
                    steelG.Box(new Vector3(w * .5f, 2.56f, .16f), new Vector3(w - .2f, .09f, .10f));
                    for (int b = 0; b <= bays; b += 2)
                    {
                        float px = Mathf.Min(w - .15f, b * 2f + .15f);
                        steelG.Box(new Vector3(px, 1.82f, .17f), new Vector3(.26f, 3.64f, .24f));
                        trimG.Box(new Vector3(px, 3.00f, .20f), new Vector3(.34f, .18f, .28f));   // pilaster capital
                    }
                    for (int b = 1; b < bays; b += 2)
                    {
                        float mx = b * 2f + .1f;
                        if (b % 4 == 1)
                        {
                            // Framed storefront entrance bay with vertical door stiles, kickplate & warm glowing door transom.
                            steelG.Box(new Vector3(mx - .52f, 1.48f, .16f), new Vector3(.09f, 2.96f, .12f));
                            steelG.Box(new Vector3(mx + .52f, 1.48f, .16f), new Vector3(.09f, 2.96f, .12f));
                            steelG.Box(new Vector3(mx, 2.32f, .16f), new Vector3(1.06f, .08f, .10f));
                            steelG.Box(new Vector3(mx, .34f, .17f), new Vector3(1.02f, .44f, .10f));
                            glowG.Box(new Vector3(mx, 2.74f, .16f), new Vector3(.94f, .28f, .05f));
                        }
                        else
                            steelG.Box(new Vector3(mx, 1.72f, .15f), new Vector3(.08f, 2.55f, .08f));   // display glass mullion
                    }
                    // Fascia sign board + profiled stone upper cornice moulding.
                    steelG.Box(new Vector3(w * .5f, 3.30f, .20f), new Vector3(w + .04f, .66f, .28f));
                    trimG.Box(new Vector3(w * .5f, 3.68f, .26f), new Vector3(w + .26f, .16f, .40f));
                    glowG.Box(new Vector3(w * .5f, 3.30f, .35f), new Vector3(w * .58f, .32f, .04f));
                    // Pitched fabric awning with vertical front valance drop skirt and diagonal iron tie-rods.
                    var tilt = Quaternion.Euler(-24f, 0f, 0f);
                    awning.Box(new Vector3(w * .5f, 2.86f, .88f), new Vector3(w - .45f, .08f, 1.55f), tilt, true, true);
                    awning.Box(new Vector3(w * .5f, 2.42f, 1.59f), new Vector3(w - .45f, .26f, .06f));   // valance skirt
                    for (float rx = 1.2f; rx <= w - 1.1f; rx += 4f)
                    {
                        var rA = new Vector3(rx, 3.55f, .26f);
                        var rB = new Vector3(rx, 2.58f, 1.54f);
                        var rod = rB - rA;
                        steelG.Box((rA + rB) * .5f, new Vector3(.04f, .04f, rod.magnitude), Quaternion.LookRotation(rod.normalized), true, true);
                    }
                    if (snow) snowG.Box(new Vector3(w * .5f, 2.93f, .88f), new Vector3(w - .5f, .08f, 1.45f), tilt, true, true);
                }
            }
            var parts = new List<(Material, Geo)> { (facadeSlot, body), (roofTar, roof) };
            if (!lod) parts.AddRange(new[] { (trim, trimG), (steel, steelG), (shopGlass, glassG), (glowSignSoft, glowG), (timber, timberG), (aw, awning) });
            if (snow) parts.Add((snowMat, snowG));
            made = Combine("HouseKit", key, parts);
            houseMeshes[key] = made;
            return made;
        }

        // ---------------------------------------------------------------- placing them

        /// <summary>One building: LOD0 and LOD1 children, a box collider for its body (and its stoop), the facade colour swapped in.</summary>
        static void PlaceBuilding(Transform parent, string name, (Mesh mesh, Material[] materials) lod0, (Mesh mesh, Material[] materials) lod1,
            Material facade, Vector3 frontLeft, float yaw, float width, float height, float depth, bool stoop)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(frontLeft, Quaternion.Euler(0f, yaw, 0f));
            Material[] Swap(Material[] m) => m.Select(x => x == facadeSlot ? facade : x).ToArray();
            var a = Place(root.transform, "LOD0", lod0.mesh, Swap(lod0.materials), frontLeft, yaw);
            var b = Place(root.transform, "LOD1", lod1.mesh, Swap(lod1.materials), frontLeft, yaw, ShadowCastingMode.Off);
            var group = root.AddComponent<LODGroup>();
            group.SetLODs(new[] { new LOD(.12f, new Renderer[] { a.GetComponent<Renderer>() }), new LOD(.012f, new Renderer[] { b.GetComponent<Renderer>() }) });
            group.RecalculateBounds();
            var body = root.AddComponent<BoxCollider>();
            body.center = new Vector3(width * .5f, height * .5f, -depth * .5f); body.size = new Vector3(width, height, depth);
            if (stoop)
            {
                var steps = root.AddComponent<BoxCollider>();
                steps.center = new Vector3(width * .5f, .5f, 1.8f); steps.size = new Vector3(width, 1f, 1.2f);
            }
            Static(root);
            houseTotal++;
        }

        static Facade[] PaletteFor(W.Land land) => land switch
        {
            W.Land.Uptown => new[] { Facade.Brownstone, Facade.Chocolate, Facade.Rose, Facade.RedBrick, Facade.Limestone, Facade.Brownstone },
            W.Land.Eastside => new[] { Facade.RedBrick, Facade.Chocolate, Facade.BuffBrick, Facade.RedBrick },
            W.Land.SnowyOutskirts => new[] { Facade.RedBrick, Facade.Limestone, Facade.Chocolate, Facade.BuffBrick },
            W.Land.Lakeside => new[] { Facade.PaintedWhite, Facade.Sage, Facade.BuffBrick, Facade.Rose, Facade.Limestone },
            W.Land.SunsetRow => new[] { Facade.PaintedWhite, Facade.Sage, Facade.BuffBrick, Facade.PaintedWhite },
            W.Land.RunDownStrip => new[] { Facade.RedBrick, Facade.Chocolate, Facade.BuffBrick },
            _ => new[] { Facade.Brownstone, Facade.RedBrick, Facade.Limestone, Facade.Rose, Facade.Chocolate, Facade.PaintedWhite, Facade.Sage, Facade.BuffBrick },
        };

        static void Towns()
        {
            foreach (var road in W.Roads)
            {
                var parent = Group(townsRoot, road.destinationLabel + " towns");
                for (int i = 0; i < road.lands.Length; i++)
                {
                    if (!W.Info(road.lands[i]).town) continue;
                    float from = Mathf.Max(road.landStarts[i], 45f), to = i + 1 < road.lands.Length ? road.landStarts[i + 1] : road.length - 230f;
                    foreach (int side in new[] { -1, 1 }) Row(parent, road, road.lands[i], from + 6f, to - 6f, side, road.index * 100 + i * 10 + (side + 1));
                }
            }
            HubBuildings();
        }

        // A row of buildings along one side of a road between two distances.
        static void Row(Transform parent, W.Road road, W.Land land, float from, float to, int side, int seed)
        {
            var palette = PaletteFor(land);
            float s = from; int n = 0;
            while (s < to)
            {
                float roll = W.Hash01(n, 1, seed), roll2 = W.Hash01(n, 2, seed), roll3 = W.Hash01(n, 3, seed);
                // An alley now and then.
                if (n > 0 && roll3 < .14f) { s += 5f; n++; continue; }
                bool blocks = land == W.Land.SnowyOutskirts || (land == W.Land.Eastside && roll < .45f) || (land == W.Land.RunDownStrip && roll < .7f);
                int bays, storeys; bool stoop = false; int stoopSide = 0;
                if (blocks)
                {
                    bays = land == W.Land.SnowyOutskirts ? 9 + Mathf.FloorToInt(roll2 * 4f) : 6 + Mathf.FloorToInt(roll2 * 2f);
                    storeys = land == W.Land.SnowyOutskirts ? 5 + Mathf.FloorToInt(roll * 4f) : land == W.Land.RunDownStrip ? 2 + Mathf.FloorToInt(roll * 2f) : 4;
                }
                else
                {
                    bays = land == W.Land.SunsetRow ? 4 + Mathf.FloorToInt(roll2 * 2f) : 3 + Mathf.FloorToInt(roll2 * 3f);
                    storeys = land == W.Land.SunsetRow ? 2 + Mathf.FloorToInt(roll * 2f) : land == W.Land.Lakeside ? 3 + Mathf.FloorToInt(roll * 2f) : 3 + Mathf.FloorToInt(roll * 3f);
                    stoop = land == W.Land.Uptown || (land == W.Land.Lakeside && roll < .5f) || (land == W.Land.Eastside && roll < .3f);
                    stoopSide = stoop ? (roll3 < .57f ? -1 : 1) : 0;
                }
                float width = bays * 2f;
                if (s + width > to) break;
                float mid = s + width * .5f;
                var facade = facades[(int)palette[Mathf.FloorToInt(W.Hash01(n, 4, seed) * palette.Length) % palette.Length]];
                var centre = road.PointAt(mid); var right = road.Right(mid);
                // Row houses stand back behind a front yard and an area railing; blocks come up to the sidewalk.
                float half = road.WidthAt(mid) * .5f + W.Sidewalk + Setback + (blocks ? 0f : 2.4f);
                var front = -right * side;   // the house faces the road
                float yaw = YawOf(front);
                var localX = Quaternion.Euler(0f, yaw, 0f) * Vector3.right;
                var frontLeft = centre + right * side * half - localX * width * .5f;
                frontLeft.y = Mathf.Min(centre.y - .12f, W.GroundHeight(frontLeft.x, frontLeft.z)) - .08f;
                if (blocks)
                {
                    int depth = land == W.Land.SnowyOutskirts ? 9 : 7;
                    bool snowy = land == W.Land.SnowyOutskirts;
                    bool shops = !snowy || roll3 < .4f;
                    var awMat = (n % 3) switch { 0 => redBarn, 1 => awningGreen, _ => awningSlate };
                    PlaceBuilding(parent, "Block", Block(bays, storeys, depth, snowy && roll < .5f, shops, false, snowy, awMat), Block(bays, storeys, depth, false, false, true, snowy),
                        facade, frontLeft, yaw, width, storeys * Storey, depth * 2f, false);
                }
                else
                    PlaceBuilding(parent, "House", RowHouse(bays, storeys, stoopSide, false), RowHouse(bays, storeys, 0, true), facade, frontLeft, yaw, width, storeys * Storey, HouseDepth, stoop);
                s += width + (land == W.Land.SunsetRow ? 6f + roll * 4f : land == W.Land.Lakeside ? 2f : .02f);
                n++;
            }
        }

        // Four Corners: apartment blocks round the square (with water towers), walk-ups at its corners, row houses down the avenues.
        static void HubBuildings()
        {
            var parent = Group(townsRoot, "Four Corners buildings");
            float front = W.SquareHalf + Setback;   // the square's sidewalks run to its edge
            int n = 0;
            foreach (int sx in new[] { -1, 1 })
                foreach (int sz in new[] { -1, 1 })
                {
                    // Facing the square's north/south edge, beside the avenue.
                    {
                        int bays = 12, storeys = 7;
                        var faceDir = new Vector3(0f, 0f, -sz); float yaw = YawOf(faceDir);
                        var localX = Quaternion.Euler(0f, yaw, 0f) * Vector3.right;
                        var mid = new Vector3(sx * (W.AvenueWidth * .5f + W.Sidewalk + 1f + bays), 0f, sz * front);
                        var awMat = (n % 2 == 0) ? awningGreen : redBarn;
                        PlaceBuilding(parent, "Square block", Block(bays, storeys, 10, n % 2 == 0, true, false, false, awMat), Block(bays, storeys, 10, false, false, true),
                            facades[new[] { 3, 4, 1, 7 }[n % 4]], mid - localX * bays - Vector3.up * .05f, yaw, bays * 2f, storeys * Storey, 20f, false);
                    }
                    // Facing the square's east/west edge.
                    {
                        int bays = 12, storeys = 6;
                        var faceDir = new Vector3(-sx, 0f, 0f); float yaw = YawOf(faceDir);
                        var localX = Quaternion.Euler(0f, yaw, 0f) * Vector3.right;
                        var mid = new Vector3(sx * front, 0f, sz * (W.AvenueWidth * .5f + W.Sidewalk + 1f + bays));
                        var awMat = (n % 2 == 0) ? awningSlate : redBarn;
                        PlaceBuilding(parent, "Square block", Block(bays, storeys, 10, n % 2 == 1, true, false, false, awMat), Block(bays, storeys, 10, false, false, true),
                            facades[new[] { 4, 0, 7, 3 }[n % 4]], mid - localX * bays - Vector3.up * .05f, yaw, bays * 2f, storeys * Storey, 20f, false);
                    }
                    // The corner itself: a taller limestone block with a water tower.
                    {
                        int bays = 10, storeys = 9;
                        float yaw = YawOf(new Vector3(-sx, 0f, 0f));
                        var localX = Quaternion.Euler(0f, yaw, 0f) * Vector3.right;
                        var mid = new Vector3(sx * front, 0f, sz * (front + 10f));
                        PlaceBuilding(parent, "Corner block", Block(bays, storeys, 10, true, false, false), Block(bays, storeys, 10, false, false, true),
                            facades[4], mid - localX * bays - Vector3.up * .05f, yaw, bays * 2f, storeys * Storey, 20f, false);
                    }
                    n++;
                }
            // Row houses down both sides of each avenue, from past the square's blocks to short of the Loop.
            void AvenueRow(Vector3 a, Vector3 b, int seed)
            {
                var dir = (b - a).normalized; var right = new Vector3(dir.z, 0f, -dir.x);
                float length = Vector3.Distance(a, b);
                foreach (int side in new[] { -1, 1 })
                {
                    float s = 0f; int k = 0;
                    while (s < length)
                    {
                        int bays = 4 + Mathf.FloorToInt(W.Hash01(k, 1, seed + side) * 2f), storeys = 4 + Mathf.FloorToInt(W.Hash01(k, 2, seed + side) * 2f);
                        float width = bays * 2f;
                        if (s + width > length) break;
                        int stoopSide = W.Hash01(k, 3, seed + side) < .5f ? -1 : 1;
                        var front2 = -right * side; float yaw = YawOf(front2);
                        var localX = Quaternion.Euler(0f, yaw, 0f) * Vector3.right;
                        var mid = a + dir * (s + width * .5f) + right * side * (W.AvenueWidth * .5f + W.Sidewalk + Setback + 2.4f);
                        var pal = PaletteFor(W.Land.Uptown);
                        PlaceBuilding(parent, "Avenue house", RowHouse(bays, storeys, stoopSide, false), RowHouse(bays, storeys, 0, true),
                            facades[(int)pal[Mathf.FloorToInt(W.Hash01(k, 4, seed + side) * pal.Length) % pal.Length]], mid - localX * width * .5f - Vector3.up * .05f, yaw, width, storeys * Storey, HouseDepth, true);
                        s += width + (W.Hash01(k, 5, seed) < .12f ? 5f : .02f);
                        k++;
                    }
                }
            }
            float start = front + 22f, loopIn = W.LoopRadius - W.LoopWidth * .5f - W.LoopShoulder - 6f;
            AvenueRow(new Vector3(0f, 0f, start), new Vector3(0f, 0f, loopIn), 11);
            AvenueRow(new Vector3(0f, 0f, -start), new Vector3(0f, 0f, -loopIn), 12);
            AvenueRow(new Vector3(start, 0f, 0f), new Vector3(W.LoopRadius * 2f - W.LoopWidth * .5f - 8f, 0f, 0f), 13);
            AvenueRow(new Vector3(-start, 0f, 0f), new Vector3(-(W.LoopRadius * 2f - W.LoopWidth * .5f - 8f), 0f, 0f), 14);
        }
    }
}
#endif
