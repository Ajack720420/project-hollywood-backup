#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using ProjectHollywood.Editor.Expansion;
using ProjectHollywood.Gameplay;
using UnityEditor;
using UnityEngine;
using L = ProjectHollywood.Gameplay.WhitePartyLayout;

namespace ProjectHollywood.Editor.WhiteParty
{
    // The shops on the west side of the Blvd: the corner bodega (north of 360th), Not-Ray's Pizza on the opposite corner and
    // the Suds & NDAs laundromat beside it. Each is a pre-war walk-up: a storefront on the ground floor (glass, a sign band,
    // an awning, the roll-down gate housings), four floors of lit apartments above, fire escapes on the side street, a
    // back room and a back door to the yard behind.
    public static partial class WhitePartyBuilder
    {
        const float ShopFloor = .11f, ShopCeiling = 4.2f, ShopTop = 17f;
        static Material facadeBrick, facadeStone, facadeDark, storefrontFrame, awningRed, awningGreen, awningBlue, linoleum, shopPaint;

        static void ShopMaterials()
        {
            facadeBrick = Mat("FacadeTenement", Color.white, .18f, 0, Tex("Facades/tenement_brick_albedo.png"), null, new Color(1.5f, 1.3f, 1.1f), Tex("Facades/tenement_brick_lit.png"));
            facadeStone = Mat("FacadePrewar", Color.white, .2f, 0, Tex("Facades/prewar_stone_albedo.png"), null, new Color(1.5f, 1.3f, 1.1f), Tex("Facades/prewar_stone_lit.png"));
            facadeDark = Mat("FacadeDarkBrick", Color.white, .18f, 0, Tex("Facades/dark_brick_albedo.png"), null, new Color(1.5f, 1.3f, 1.1f), Tex("Facades/dark_brick_lit.png"));
            storefrontFrame = Mat("StorefrontFrame", new Color(.12f, .12f, .13f), .5f, .6f);
            awningRed = Mat("AwningRed", new Color(.55f, .06f, .06f), .25f);
            awningGreen = Mat("AwningGreen", new Color(.05f, .3f, .14f), .25f);
            awningBlue = Mat("AwningBlue", new Color(.08f, .18f, .5f), .25f);
            linoleum = Pbr("Linoleum", "Tiles141", new Color(.85f, .82f, .76f), .45f);
            shopPaint = Mat("ShopPaint", new Color(.86f, .84f, .78f), .2f);
        }

        static void Shops()
        {
            ShopMaterials();
            Bodega();
            Pizza();
            Laundromat();
            ShopYards();
        }

        // A walk-up shell over a patch: walls 0.3 thick, storefront openings on the street faces at the ground floor, the
        // upper floors' facade texture (lit windows), a flat roof with a parapet, a ceiling over the shop. Openings are given
        // per face as (u0, u1, y0, y1) with u running east (south/north faces) or north (west/east faces).
        sealed class Faces { public List<Rect> south = new List<Rect>(), north = new List<Rect>(), west = new List<Rect>(), east = new List<Rect>(); }

        static Transform Walkup(string name, L.Patch p, Faces holes, Material upper, Transform parent)
        {
            var root = Group(parent, name);
            var col = Group(root, "Collision");
            var ground = new Mb(2f); var top = new Mb(12f);
            void Face(List<Rect> h, Vector3 start, Vector3 along, float length)
            {
                // Storefront level in the frame colour around the openings; the upper floors are modelled (WalkupFacades),
                // so only their collision is built here.
                WallBoxes(ground, col, start, along, length, .3f, 0, ShopCeiling + .4f, h.Select(r => new Rect(r.x, r.y, r.width, r.height)).ToList(), true);
                WallBoxes(top, col, start + Vector3.up * 0, along, length, .3f, ShopCeiling + .4f, ShopTop, new List<Rect>(), true);
            }
            // WallBoxes builds into +z of the start for along +x; the south face starts at (minX, minZ) going east, the north
            // face at (maxX, maxZ) going west; the side faces are built with a turned frame below.
            Face(holes.south, new Vector3(p.minX, 0, p.minZ), Vector3.right, p.maxX - p.minX);
            Face(holes.north, new Vector3(p.maxX, 0, p.maxZ), Vector3.left, p.maxX - p.minX);
            SideFace(ground, top, col, holes.west, p.minX, p.minZ, p.maxZ, true);
            SideFace(ground, top, col, holes.east, p.maxX, p.minZ, p.maxZ, false);
            Merged(root, "Storefront masonry", brickDark, ground);
            WalkupFacades(root, name, p, upper);
            // Roof, parapet coping, a water tower on some.
            Block(root, "Roof", new Vector3(p.Centre.x, ShopTop + .1f, p.Centre.z), new Vector3(p.Size.x, .2f, p.Size.z), rooftop, true, 3f);
            Block(snowRoot, "Roof snow", new Vector3(p.Centre.x, ShopTop + .26f, p.Centre.z), new Vector3(p.Size.x - .6f, .12f, p.Size.z - .6f), snow, false, 3f, 0, false);
            var coping = new Mb(1f);
            coping.Span(new Vector3(p.minX - .1f, ShopTop, p.minZ - .1f), new Vector3(p.maxX + .1f, ShopTop + .8f, p.minZ + .2f));
            coping.Span(new Vector3(p.minX - .1f, ShopTop, p.maxZ - .2f), new Vector3(p.maxX + .1f, ShopTop + .8f, p.maxZ + .1f));
            coping.Span(new Vector3(p.minX - .1f, ShopTop, p.minZ), new Vector3(p.minX + .2f, ShopTop + .8f, p.maxZ));
            coping.Span(new Vector3(p.maxX - .2f, ShopTop, p.minZ), new Vector3(p.maxX + .1f, ShopTop + .8f, p.maxZ));
            Merged(root, "Parapet", brick, coping);
            // The shop floor and ceiling.
            Block(root, "Shop floor", new Vector3(p.Centre.x, ShopFloor - .06f, p.Centre.z), new Vector3(p.Size.x - .6f, .12f, p.Size.z - .6f), linoleum, true, 2f);
            Block(root, "Shop ceiling", new Vector3(p.Centre.x, ShopCeiling + .05f, p.Centre.z), new Vector3(p.Size.x - .6f, .1f, p.Size.z - .6f), Mat("CeilingTile", new Color(.9f, .9f, .88f), .2f), true, 1.2f, 0, false);
            Block(root, "Upper floors (closed)", new Vector3(p.Centre.x, (ShopCeiling + ShopTop) * .5f + .2f, p.Centre.z), new Vector3(p.Size.x - .7f, ShopTop - ShopCeiling - .6f, p.Size.z - .7f), black, false, 2f, 0, false);
            return root;
        }

        static void SideFace(Mb ground, Mb top, Transform col, List<Rect> holes, float x, float z0, float z1, bool west)
        {
            // A wall along z: build it as a south-style wall in a turned frame by swapping axes on the boxes.
            var tmpGround = new Mb(2f); var tmpTop = new Mb(12f);
            var tmpCol = new List<(Vector3 c, Vector3 s)>();
            var cuts = new SortedSet<float> { 0f, z1 - z0 };
            foreach (var h in holes) { cuts.Add(Mathf.Clamp(h.x, 0, z1 - z0)); cuts.Add(Mathf.Clamp(h.xMax, 0, z1 - z0)); }
            var list = cuts.ToList();
            float xc = west ? x + .15f : x - .15f;
            for (int i = 0; i + 1 < list.Count; i++)
            {
                float u0 = list[i], u1 = list[i + 1], um = (u0 + u1) * .5f;
                var spans = new List<(float a, float b)> { (0, ShopCeiling + .4f) };
                foreach (var h in holes.Where(h => um > h.x && um < h.xMax))
                {
                    var next = new List<(float, float)>();
                    foreach (var (a, b) in spans)
                    {
                        if (h.yMax <= a || h.y >= b) { next.Add((a, b)); continue; }
                        if (h.y > a) next.Add((a, h.y));
                        if (h.yMax < b) next.Add((h.yMax, b));
                    }
                    spans = next;
                }
                foreach (var (a, b) in spans)
                {
                    if (b - a < .01f) continue;
                    var c = new Vector3(xc, (a + b) * .5f, z0 + um); var size = new Vector3(.3f, b - a, u1 - u0);
                    ground.Box(c, size); Solid(col, "Wall", c, size);
                }
            }
            var upperC = new Vector3(xc, (ShopCeiling + .4f + ShopTop) * .5f, (z0 + z1) * .5f); var upperS = new Vector3(.3f, ShopTop - ShopCeiling - .4f, z1 - z0);
            top.Box(upperC, upperS); Solid(col, "Wall", upperC, upperS);
        }

        /// <summary>Glazing for a storefront opening (glass, mullions, a kick panel), with collision.</summary>
        static void Storefront(Transform root, Vector3 a, Vector3 b, float y0, float y1, bool collide = true)
        {
            var g = new Mb(1f); var f = new Mb(1f);
            var d = b - a; float len = d.magnitude; var dir = d / len; var rot = Quaternion.LookRotation(Vector3.Cross(dir, Vector3.up));
            var mid = (a + b) * .5f;
            g.Box(mid + Vector3.up * ((y0 + .45f + y1) * .5f), new Vector3(len, y1 - y0 - .45f, .02f), rot);
            f.Box(mid + Vector3.up * (y0 + .22f), new Vector3(len, .45f, .12f), rot);
            f.Box(mid + Vector3.up * (y1 - .04f), new Vector3(len, .08f, .12f), rot);
            int bays = Mathf.Max(1, Mathf.RoundToInt(len / 1.6f));
            for (int i = 0; i <= bays; i++) f.Box(a + dir * (len * i / bays) + Vector3.up * ((y0 + y1) * .5f), new Vector3(.07f, y1 - y0, .12f), rot);
            Merged(root, "Storefront glass", glass, g, false);
            Merged(root, "Storefront frames", storefrontFrame, f);
            if (collide) Solid(root, "Storefront collision", mid + Vector3.up * ((y0 + y1) * .5f), new Vector3(len, y1 - y0, .14f), rot);
        }

        static void ShopDoor(Vector3 hinge, Quaternion rotation, float width, string piece = "DHB_Door_Front_Lite9", float height = 2.3f)
        {
            var door = ProjectSetup.CreateSceneDoor(hinge, rotation, storefrontFrame); door.transform.SetParent(gameplay, true);
            var leaf = door.hingePivot.GetChild(0); leaf.localPosition = new Vector3(width * .5f, height * .5f, 0); leaf.localScale = new Vector3(width - .06f, height - .04f, .08f);
            try { DetroitHorrorPresentation.RestoreDoor(door, piece, doorPalette, width, height); }
            catch (System.Exception e) { log.Add("WARN door dressing " + piece + ": " + e.Message); }
        }

        /// <summary>A sign band with lettering over a storefront (and a glow light), facing out along <paramref name="outward"/>.</summary>
        static void SignBand(Transform root, string text, Vector3 centre, Vector3 outward, float length, Material band, Color letters, float size = .07f)
        {
            var rot = Quaternion.LookRotation(-outward);
            var mb = new Mb(1f); mb.Box(centre, new Vector3(length, .75f, .14f), rot);
            Merged(root, "Sign band", band, mb);
            SignText(root, text, centre + outward * .09f, rot.eulerAngles.y, size, letters);
            PointLight(root, "Sign light source", centre + outward * .9f + Vector3.down * .3f, new Color(1f, .85f, .65f), 1.1f, 6f);
        }

        /// <summary>A sloped fabric awning out from a facade (with snow on it).</summary>
        static void Awning(Transform root, Vector3 centre, Vector3 outward, float length, Material cloth, float depth = 1.4f)
        {
            var rot = Quaternion.LookRotation(outward);
            var slope = Quaternion.LookRotation(outward) * Quaternion.Euler(-22, 0, 0);
            var mb = new Mb(1f);
            mb.Box(centre + outward * depth * .5f, new Vector3(length, .04f, depth * 1.08f), slope);
            mb.Box(centre + outward * depth + Vector3.down * .55f, new Vector3(length, .32f, .03f), rot);
            Merged(root, "Awning", cloth, mb);
            var s = new Mb(1f); s.Box(centre + outward * depth * .5f + Vector3.up * .06f, new Vector3(length - .1f, .06f, depth), slope);
            Merged(root, "Awning snow", snow, s, false);
        }

        /// <summary>Zig-zag fire escape landings and stairs up a facade (visual: nobody climbs these).</summary>
        static void FireEscape(Transform root, Vector3 baseCentre, Vector3 outward, float width, float from, float to)
        {
            var mb = new Mb(1f); var s = new Mb(1f);
            var along = Vector3.Cross(Vector3.up, outward);
            for (float y = from; y < to; y += 3.2f)
            {
                var deck = baseCentre + Vector3.up * y + outward * .6f;
                mb.Box(deck, new Vector3(width, .06f, 1.2f), Quaternion.LookRotation(outward));
                s.Box(deck + Vector3.up * .05f, new Vector3(width - .1f, .05f, 1.1f), Quaternion.LookRotation(outward));
                Railing(mb, deck - along * width * .5f + outward * .6f, deck + along * width * .5f + outward * .6f, .95f, .5f, .025f, true);
                // The ladder-stair to the next landing.
                var a = deck - along * (width * .5f - .5f) + outward * .3f; var b = deck + along * (width * .5f - .5f) + outward * .3f + Vector3.up * 3.2f;
                var d = b - a; mb.Box((a + b) * .5f, new Vector3(.6f, .05f, d.magnitude), Quaternion.LookRotation(d.normalized, outward));
            }
            ArchitectureMaterials();
            Merged(root, "Fire escape", archIron, mb);   // black paint over rust (Flint Rust001)
            Merged(root, "Fire escape snow", snow, s, false);
        }

        // ---------------------------------------------------------------- the bodega

        static void Bodega()
        {
            var p = L.Bodega;
            var holes = new Faces();
            // South face (on 360th): two shop windows. East face (on the Blvd): windows either side of the door (z 15.6-17.2).
            holes.south.Add(new Rect(1.2f, .6f, 4.4f, 2.6f)); holes.south.Add(new Rect(6.2f, .6f, 4.4f, 2.6f));
            holes.east.Add(new Rect(1.2f, .6f, 4.3f, 2.6f)); holes.east.Add(new Rect(6.1f, 0f, 1.6f, 2.4f)); holes.east.Add(new Rect(8.3f, .6f, 2.6f, 2.6f));
            holes.north.Add(new Rect(p.maxX + 16.8f, 0f, 1.2f, 2.3f));   // back door x -18..-16.8 (the north face runs west from maxX)
            var root = Walkup("The bodega", p, holes, facadeBrick, shopsRoot);
            Storefront(root, new Vector3(p.minX + 1.2f, 0, p.minZ + .15f), new Vector3(p.minX + 5.6f, 0, p.minZ + .15f), .6f, 3.2f);
            Storefront(root, new Vector3(p.minX + 6.2f, 0, p.minZ + .15f), new Vector3(p.minX + 10.6f, 0, p.minZ + .15f), .6f, 3.2f);
            Storefront(root, new Vector3(p.maxX - .15f, 0, p.minZ + 1.2f), new Vector3(p.maxX - .15f, 0, p.minZ + 5.5f), .6f, 3.2f);
            Storefront(root, new Vector3(p.maxX - .15f, 0, p.minZ + 8.3f), new Vector3(p.maxX - .15f, 0, p.minZ + 10.9f), .6f, 3.2f);
            ShopDoor(new Vector3(p.maxX - .15f, ShopFloor, p.minZ + 6.1f), Quaternion.LookRotation(Vector3.left), 1.6f);
            ShopDoor(new Vector3(-16.8f, ShopFloor, p.maxZ - .15f), Quaternion.LookRotation(Vector3.forward) * Quaternion.Euler(0, 180, 0), 1.2f, "DHB_Door_Service");
            SignBand(root, "DELI & GROCERY", new Vector3(p.Centre.x, 3.65f, p.minZ - .12f), Vector3.back, p.Size.x - .6f, awningRed, new Color(1f, .95f, .6f), .06f);
            SignBand(root, "24 HR  BODEGA", new Vector3(p.maxX + .12f, 3.65f, p.Centre.z - 1f), Vector3.right, p.Size.z - 3f, awningRed, new Color(1f, .95f, .6f), .06f);
            var neon = new Mb(1f); neon.Box(new Vector3(-13.2f, 2.6f, p.minZ + .32f), new Vector3(1.4f, .32f, .04f));
            Merged(root, "OPEN neon", neonPink, neon, false);
            SignText(root, "OPEN", new Vector3(-13.2f, 2.6f, p.minZ + .3f), 0, .03f, Color.white);
            PointLight(root, "Bodega neon glow", new Vector3(-13.2f, 2.5f, p.minZ - .6f), new Color(1f, .3f, .8f), 1.4f, 5f);
            FireEscape(root, new Vector3(p.maxX, 0, p.Centre.z + 1f), Vector3.right, 3.2f, ShopCeiling + 1.2f, ShopTop - 1f);

            // Back room: a partition across at z 20.6 with a doorway.
            var paint = shopPaint;
            Block(root, "Stock room partition", new Vector3((p.minX + .3f + -15.4f) * .5f, ShopCeiling * .5f, 20.6f), new Vector3(-15.4f - (p.minX + .3f), ShopCeiling, .12f), paint, true);
            Block(root, "Stock room partition", new Vector3((-13.9f + p.maxX - .3f) * .5f, ShopCeiling * .5f, 20.6f), new Vector3(p.maxX - .3f - -13.9f, ShopCeiling, .12f), paint, true);
            Block(root, "Stock room lintel", new Vector3(-14.65f, (2.4f + ShopCeiling) * .5f, 20.6f), new Vector3(1.5f, ShopCeiling - 2.4f, .12f), paint, true);
            var inside = Group(root, "Fit-out");
            // Aisles of shelving, coolers along the west wall, the counter by the door with its plexiglass.
            Prop("Assets/DetroitSuperstore2026/Prefabs/DSS_Blue_Trim_Gondola.prefab", inside, new Vector3(-19.4f, ShopFloor, 15.2f), 90, 1f, true);
            Prop("Assets/DetroitSuperstore2026/Prefabs/DSS_Blue_Trim_Gondola.prefab", inside, new Vector3(-17.2f, ShopFloor, 15.2f), 90, 1f, true);
            for (int i = 0; i < 3; i++) Prop("Assets/DetroitSuperstore2026/Prefabs/DSS_Blue_Trim_Cooler.prefab", inside, new Vector3(p.minX + .75f, ShopFloor, 12.6f + i * 2.4f), 90, 1f, true);
            var counter = new Mb(1f);
            counter.Span(new Vector3(-15.1f, ShopFloor, 11.2f), new Vector3(-14.3f, 1.05f, 14.6f));
            counter.Span(new Vector3(-15.1f, ShopFloor, 14.6f), new Vector3(-12.2f, 1.05f, 15.3f));
            Merged(inside, "Counter", Mat("CounterLaminate", new Color(.55f, .42f, .3f), .4f), counter);
            Solid(inside, "Counter", new Vector3(-14.7f, .55f, 12.9f), new Vector3(.8f, 1.1f, 3.4f));
            Solid(inside, "Counter", new Vector3(-13.65f, .55f, 14.95f), new Vector3(2.9f, 1.1f, .7f));
            var plexi = new Mb(1f); plexi.Span(new Vector3(-15.05f, 1.05f, 11.2f), new Vector3(-15f, 2.5f, 14.6f));
            Merged(inside, "Plexiglass", Mat("Plexi", new Color(.8f, .9f, .9f, .22f), .95f), plexi, false);
            Prop("Assets/DetroitSuperstore2026/Prefabs/DRI_Cash_Register.prefab", inside, new Vector3(-14.7f, 1.05f, 13.6f), 270, 1f, false);
            Prop("Assets/DetroitRetailInteriors2026/Prefabs/DRI_Lottery_Dispenser.prefab", inside, new Vector3(-14.7f, 1.05f, 12.2f), 270, 1f, false);
            Prop("Assets/DetroitRetailInteriors2026/Prefabs/DRI_Counter_Candy_Rack.prefab", inside, new Vector3(-13.4f, ShopFloor, 15.6f), 180, 1f, true);
            Prop("Assets/DetroitRetailInteriors2026/Prefabs/DRI_Roller_Grill.prefab", inside, new Vector3(-12.9f, 1.05f, 14.95f), 270, 1f, false);
            Prop("Assets/DetroitRetailInteriors2026/Prefabs/DRI_Coffee_Brewer.prefab", inside, new Vector3(-21.8f, ShopFloor, 19.7f), 90, 1f, true);
            BodegaCat(inside, new Vector3(-14.7f, 1.05f, 11.7f));
            // Deli case along the back.
            Prop("Assets/DetroitRestaurants2026/Prefabs/DRR_Dessert_Case.prefab", inside, new Vector3(-19.5f, ShopFloor, 19.7f), 180, 1f, true);
            Shelving(inside, new[] { new Vector3(-19.4f, ShopFloor, 15.2f), new Vector3(-17.2f, ShopFloor, 15.2f) });
            DrinkCoolers(inside, p.minX + 1.21f, new[] { ("ICE COLD", 11.7f), ("SODA • JUICE", 14.1f), ("ENERGY • WATER", 16.5f) });
            WalkInDoor(inside, new Vector3(-20.98f, ShopFloor, 22.4f), 90f);
            SignText(inside, "DELI", new Vector3(-19.5f, 2.9f, 20.5f), 180, .05f, new Color(1f, .3f, .25f));
            for (float x = p.minX + 1f; x < p.maxX - 1f; x += 2.6f)
            {
                var tube = new Mb(1f); tube.Box(new Vector3(x + 1f, ShopCeiling - .05f, 15.5f), new Vector3(1.8f, .05f, .2f));
                Merged(inside, "Fluorescent", Mat("Fluorescent", new Color(.95f, .97f, 1f), .6f, 0, null, null, new Color(2.6f, 2.7f, 2.8f)), tube, false);
            }
            PointLight(inside, "Bodega fluorescent", new Vector3(-19f, 3.6f, 14f), new Color(.9f, .96f, 1f), 3.2f, 9f, true);
            PointLight(inside, "Bodega fluorescent", new Vector3(-14f, 3.6f, 17.5f), new Color(.9f, .96f, 1f), 2.4f, 8f);
            PointLight(inside, "Stock room bulb", new Vector3(-18f, 3.4f, 22.3f), new Color(1f, .82f, .55f), 1.4f, 5.5f);
            // The walk-in cooler in the stock room (a hiding spot).
            var cooler = ExpansionKit.Hide(gameplay, "Bodega walk-in cooler", new Vector3(-21.6f, ShopFloor, 22.4f), 90f, new Vector3(0, .08f, 1.2f), new Vector3(0, .08f, 0), new Vector3(0, 1.1f, .7f), new Vector3(1.6f, 2.2f, 1.4f));
            var cb = new Mb(1f); cb.Span(cooler.transform.position + new Vector3(-.7f, 0, -1.2f), cooler.transform.position + new Vector3(.6f, 2.3f, 1.2f));
            Merged(inside, "Walk-in cooler", Mat("CoolerSteel", new Color(.75f, .77f, .78f), .55f, .6f), cb);
            var ccol = cooler.gameObject.AddComponent<BoxCollider>(); ccol.center = new Vector3(0, 1.15f, -.05f); ccol.size = new Vector3(2.4f, 2.3f, 1.3f);
            Marker("LockerExit_" + cooler.name, cooler.entryPoint.position);
            // Stock: boxes on pallets.
            for (int i = 0; i < 4; i++) Prop("Assets/DetroitRetailInteriors2026/Prefabs/DRI_Stock_Carton.prefab", inside, new Vector3(-13.2f, ShopFloor + i * .32f, 22.9f), Rand(-10, 10), 1.4f, i == 0);
            InteriorMarker(new Vector3(-19.5f, ShopFloor, 13.1f));
            InteriorMarker(new Vector3(-18f, ShopFloor, 22.2f));
            Pickup("Bodega_Energy_Drink", PickupItemType.EnergyDrink, new Vector3(-12.9f, 1.15f, 14.4f));
            Pickup("Bodega_Medkit", PickupItemType.Medkit, new Vector3(-21.6f, 1.2f, 18.6f));
            guestSpawns.Add(new Vector3(-17.2f, ShopFloor + .05f, 19.2f));
            Marker("Bodega_inside", new Vector3(-16f, ShopFloor + .05f, 17.4f));
        }

        /// <summary>Stock on both faces of each shelving run (chips, cans, cereal, detergent: blocks of colour).</summary>
        static void Shelving(Transform parent, Vector3[] gondolas)
        {
            var colours = new[] { new Color(.85f, .15f, .1f), new Color(.95f, .75f, .1f), new Color(.15f, .4f, .85f), new Color(.2f, .65f, .25f), new Color(.92f, .9f, .85f) };
            var mbs = colours.Select(_ => new Mb(1f)).ToArray();
            foreach (var g in gondolas)
                foreach (int side in new[] { -1, 1 })
                    foreach (float y in new[] { .32f, .74f, 1.16f, 1.58f })
                        for (float z = g.z - 1.7f; z < g.z + 1.7f; z += Rand(.16f, .3f))
                        {
                            float h = Rand(.14f, .3f);
                            mbs[rng.Next(colours.Length)].Box(new Vector3(g.x + side * Rand(.22f, .3f), g.y + y + h * .5f, z), new Vector3(Rand(.1f, .2f), h, Rand(.1f, .2f)));
                        }
            for (int i = 0; i < colours.Length; i++) Merged(parent, "Shelf stock " + i, Mat("Stock" + i, colours[i], .45f), mbs[i]);
        }

        /// <summary>The bodega cat, asleep on the counter.</summary>
        static void BodegaCat(Transform parent, Vector3 at)
        {
            var fur = Mat("CatFur", new Color(.42f, .36f, .3f), .15f);
            var mb = new Mb(1f);
            mb.Blob(at + new Vector3(0, .1f, 0), new Vector3(.13f, .1f, .22f));
            mb.Blob(at + new Vector3(0, .14f, .2f), new Vector3(.08f, .075f, .08f));
            mb.Box(at + new Vector3(-.04f, .22f, .21f), new Vector3(.03f, .05f, .02f), Quaternion.Euler(0, 0, 15));
            mb.Box(at + new Vector3(.04f, .22f, .21f), new Vector3(.03f, .05f, .02f), Quaternion.Euler(0, 0, -15));
            mb.Box(at + new Vector3(.12f, .05f, -.12f), new Vector3(.04f, .04f, .28f), Quaternion.Euler(0, 35, 0));
            Merged(parent, "Bodega cat", fur, mb);
        }

        // ---------------------------------------------------------------- Not-Ray's Pizza

        static void Pizza()
        {
            var p = L.Pizza;
            var holes = new Faces();
            // North face (on 360th, runs west from maxX): one long window. East face (on the Blvd, runs north from minZ):
            // the door near the corner (z -13.6..-12), windows either side.
            holes.north.Add(new Rect(1.2f, .7f, 9.2f, 2.5f));
            holes.east.Add(new Rect(2.8f, .6f, 4.8f, 2.6f)); holes.east.Add(new Rect(8.4f, 0f, 1.6f, 2.4f)); holes.east.Add(new Rect(10.6f, .6f, 1.2f, 2.6f));
            holes.south.Add(new Rect(-17.2f - p.minX, 0f, 1.2f, 2.3f));   // back door x -17.2..-16
            var root = Walkup("Not-Ray's Pizza", p, holes, facadeDark, shopsRoot);
            Storefront(root, new Vector3(p.maxX - 1.2f, 0, p.maxZ - .15f), new Vector3(p.maxX - 10.4f, 0, p.maxZ - .15f), .7f, 3.2f);
            Storefront(root, new Vector3(p.maxX - .15f, 0, p.minZ + 2.8f), new Vector3(p.maxX - .15f, 0, p.minZ + 7.6f), .6f, 3.2f);
            Storefront(root, new Vector3(p.maxX - .15f, 0, p.minZ + 10.6f), new Vector3(p.maxX - .15f, 0, p.minZ + 11.8f), .6f, 3.2f);
            ShopDoor(new Vector3(p.maxX - .15f, ShopFloor, p.minZ + 8.4f), Quaternion.LookRotation(Vector3.left), 1.6f);
            ShopDoor(new Vector3(-17.2f, ShopFloor, p.minZ + .15f), Quaternion.LookRotation(Vector3.forward), 1.2f, "DHB_Door_Service");
            SignBand(root, "FAMOUS ORIGINAL NOT-RAY'S PIZZA", new Vector3(p.Centre.x, 3.65f, p.maxZ + .12f), Vector3.forward, p.Size.x - .6f, awningGreen, new Color(1f, .9f, .4f), .045f);
            SignBand(root, "$1 SLICE", new Vector3(p.maxX + .12f, 3.65f, p.Centre.z - 2f), Vector3.right, 6f, awningGreen, new Color(1f, .9f, .4f), .07f);
            Awning(root, new Vector3(p.maxX + .15f, 3.25f, p.minZ + 9.2f), Vector3.right, 2.6f, awningGreen, 1.1f);
            FireEscape(root, new Vector3(p.maxX, 0, p.Centre.z - 1f), Vector3.right, 3.2f, ShopCeiling + 1.2f, ShopTop - 1f);
            var inside = Group(root, "Fit-out");
            // The counter across the back third, the deck ovens behind it, a kitchen door to the back room.
            Prop("Assets/DetroitRestaurants2026/Prefabs/DRR_Dessert_Case.prefab", inside, new Vector3(-15.2f, ShopFloor, -17.8f), 0, 1f, true);
            var counter = new Mb(1f);
            counter.Span(new Vector3(-21.9f, ShopFloor, -18.4f), new Vector3(-16.4f, 1.05f, -17.6f));
            Merged(inside, "Counter", Mat("CounterSteel", new Color(.7f, .72f, .74f), .6f, .7f), counter);
            Solid(inside, "Counter", new Vector3(-19.15f, .55f, -18f), new Vector3(5.5f, 1.1f, .8f));
            var ovens = new Mb(1f); var mouths = new Mb(1f);
            foreach (float x in new[] { -21f, -19.2f })
            {
                ovens.Span(new Vector3(x - .8f, ShopFloor, -21.65f), new Vector3(x + .8f, 1.9f, -20.3f));
                mouths.Span(new Vector3(x - .6f, .9f, -20.32f), new Vector3(x + .6f, 1.15f, -20.28f));
                mouths.Span(new Vector3(x - .6f, 1.4f, -20.32f), new Vector3(x + .6f, 1.65f, -20.28f));
            }
            Merged(inside, "Deck ovens", Mat("OvenSteel", new Color(.55f, .56f, .58f), .55f, .7f), ovens);
            Merged(inside, "Oven glow", Mat("OvenGlow", new Color(1f, .45f, .15f), .5f, 0, null, null, new Color(4f, 1.5f, .4f)), mouths, false);
            Solid(inside, "Ovens", new Vector3(-20.1f, 1f, -20.97f), new Vector3(3.4f, 1.9f, 1.4f));
            PointLight(inside, "Oven glow light", new Vector3(-20.1f, 1.2f, -19.8f), new Color(1f, .55f, .25f), 1.6f, 4.5f);
            // Tables and stools in the front.
            for (int i = 0; i < 3; i++)
            {
                Prop("Assets/DetroitRestaurants2026/Prefabs/DRR_Fast_Table.prefab", inside, new Vector3(-20.5f + i * 2.6f, ShopFloor, -13.6f), 0, 1f, true);
                Prop("Assets/DetroitRestaurants2026/Prefabs/DRR_Fast_Chair.prefab", inside, new Vector3(-20.5f + i * 2.6f, ShopFloor, -12.7f), 180, 1f, true);
                Prop("Assets/DetroitRestaurants2026/Prefabs/DRR_Fast_Chair.prefab", inside, new Vector3(-20.5f + i * 2.6f, ShopFloor, -14.5f), 0, 1f, true);
            }
            var ledge = new Mb(1f); ledge.Span(new Vector3(-22.2f, 1.05f, -10.2f), new Vector3(-12.5f, 1.1f, -9.85f));
            Merged(inside, "Window ledge", Mat("CounterLaminate", new Color(.55f, .42f, .3f), .4f), ledge);
            MenuBoard(inside, new Vector3(-19f, 2.6f, -21.55f));
            var pies = new Mb(1f); for (int i = 0; i < 4; i++) pies.Cylinder(new Vector3(-17.8f + i * .55f, 1.06f, -18f), .22f, .03f, 14);
            Merged(inside, "Pies under the lamps", Mat("PizzaPie", new Color(.95f, .62f, .25f), .35f), pies, false);
            PointLight(inside, "Pizza fluorescent", new Vector3(-18f, 3.6f, -14f), new Color(1f, .93f, .8f), 3f, 9f, true);
            PointLight(inside, "Pizza fluorescent", new Vector3(-18f, 3.6f, -19.5f), new Color(1f, .9f, .75f), 2f, 7f);
            // Behind the counter: the ovens in the open, the walk-in fridge in the back corner.
            var walkin = ExpansionKit.Hide(gameplay, "Pizza walk-in fridge", new Vector3(-13.2f, ShopFloor, -20.6f), 270f, new Vector3(0, .08f, 1.2f), new Vector3(0, .08f, 0), new Vector3(0, 1.1f, .7f), new Vector3(1.6f, 2.2f, 1.4f));
            var wb = new Mb(1f); wb.Span(walkin.transform.position + new Vector3(-.6f, 0, -1f), walkin.transform.position + new Vector3(.6f, 2.3f, 1f));
            Merged(inside, "Walk-in fridge", Mat("CoolerSteel", new Color(.75f, .77f, .78f), .55f, .6f), wb);
            WalkInDoor(inside, walkin.transform.position + new Vector3(-.62f, 0, 0), 270f);
            var wc = walkin.gameObject.AddComponent<BoxCollider>(); wc.center = new Vector3(0, 1.15f, 0); wc.size = new Vector3(2f, 2.3f, 1.2f);
            Marker("LockerExit_" + walkin.name, walkin.entryPoint.position);
            InteriorMarker(new Vector3(-16.5f, ShopFloor, -15.4f));
            InteriorMarker(new Vector3(-16.6f, ShopFloor, -20.4f));
            Pickup("Pizza_Spatula", PickupItemType.Spatula, new Vector3(-18.6f, 1.15f, -18f));
            Pickup("Pizza_Cooking_Oil", PickupItemType.CookingOil, new Vector3(-21.6f, ShopFloor + .1f, -19f));
            Marker("Pizza_inside", new Vector3(-16.5f, ShopFloor + .05f, -12.4f));
        }

        // ---------------------------------------------------------------- Suds & NDAs

        static void Laundromat()
        {
            var p = L.Laundromat;
            var holes = new Faces();
            // North face (on 360th, runs west from maxX): window, door (x -30.9..-29.3), window.
            holes.north.Add(new Rect(1f, .6f, 4.4f, 2.6f)); holes.north.Add(new Rect(5.9f, 0f, 1.6f, 2.4f)); holes.north.Add(new Rect(8f, .6f, 4.6f, 2.6f));
            holes.south.Add(new Rect(-25.4f - p.minX, 0f, 1.2f, 2.3f));   // back door x -25.4..-24.2
            var root = Walkup("Suds & NDAs laundromat", p, holes, facadeStone, shopsRoot);
            Storefront(root, new Vector3(p.maxX - 1f, 0, p.maxZ - .15f), new Vector3(p.maxX - 5.4f, 0, p.maxZ - .15f), .6f, 3.2f);
            Storefront(root, new Vector3(p.maxX - 8f, 0, p.maxZ - .15f), new Vector3(p.maxX - 12.6f, 0, p.maxZ - .15f), .6f, 3.2f);
            ShopDoor(new Vector3(p.maxX - 5.9f, ShopFloor, p.maxZ - .15f), Quaternion.LookRotation(Vector3.forward) * Quaternion.Euler(0, 180, 0), 1.6f);
            ShopDoor(new Vector3(-25.4f, ShopFloor, p.minZ + .15f), Quaternion.LookRotation(Vector3.forward), 1.2f, "DHB_Door_Service");
            SignBand(root, "SUDS & NDAs  LAUNDROMAT", new Vector3(p.Centre.x, 3.65f, p.maxZ + .12f), Vector3.forward, p.Size.x - .6f, awningBlue, Color.white, .05f);
            Awning(root, new Vector3(p.Centre.x, 3.2f, p.maxZ + .15f), Vector3.forward, p.Size.x - 1f, awningBlue, 1.2f);
            var inside = Group(root, "Fit-out");
            var washers = new Mb(1f); var doors = new Mb(1f);
            // Front-loaders along the east wall, stacked dryers along the west wall.
            for (float z = -17.6f; z < -11f; z += .85f)
            {
                washers.Span(new Vector3(p.maxX - 1.1f, ShopFloor, z - .38f), new Vector3(p.maxX - .3f, 1.05f, z + .38f));
                doors.Cylinder(new Vector3(p.maxX - 1.12f, .55f, z), .26f, .02f, 16, true);
                washers.Span(new Vector3(p.minX + .3f, ShopFloor, z - .38f), new Vector3(p.minX + 1.15f, 2.2f, z + .38f));
            }
            Merged(inside, "Machines", white, washers);
            Solid(inside, "Washers", new Vector3(p.maxX - .7f, .55f, -14.3f), new Vector3(.8f, 1.1f, 7.4f));
            Solid(inside, "Dryers", new Vector3(p.minX + .72f, 1.1f, -14.3f), new Vector3(.85f, 2.2f, 7.4f));
            var portholes = new Mb(1f);
            for (float z = -17.6f; z < -11f; z += .85f) { portholes.Box(new Vector3(p.minX + 1.17f, .65f, z), new Vector3(.02f, .42f, .42f)); portholes.Box(new Vector3(p.minX + 1.17f, 1.65f, z), new Vector3(.02f, .42f, .42f)); }
            Merged(inside, "Dryer doors", glassDark, portholes, false);
            // Folding tables down the middle, plastic chairs, the change machine.
            var tables = new Mb(1f);
            tables.Span(new Vector3(-30.6f, .85f, -17.4f), new Vector3(-29f, .92f, -12.5f));
            Merged(inside, "Folding tables", Mat("Laminate", new Color(.88f, .86f, .8f), .45f), tables);
            Solid(inside, "Folding tables", new Vector3(-29.8f, .46f, -14.95f), new Vector3(1.6f, .92f, 4.9f));
            var chairs = new Mb(1f);
            for (float z = -12f; z > -17.5f; z -= 1.2f) { chairs.Span(new Vector3(-32.2f, .42f, z - .22f), new Vector3(-31.8f, .47f, z + .22f)); chairs.Span(new Vector3(-32.25f, .47f, z - .22f), new Vector3(-32.2f, .9f, z + .22f)); }
            Merged(inside, "Plastic chairs", Mat("ChairOrange", new Color(.95f, .5f, .1f), .4f), chairs);
            Flintprop("vending-machine", inside, new Vector3(-24f, ShopFloor, -10.6f), 180, 1f, true);
            PointLight(inside, "Laundromat fluorescent", new Vector3(-29.8f, 3.6f, -13f), new Color(.92f, .97f, 1f), 3.2f, 9f, true);
            PointLight(inside, "Laundromat fluorescent", new Vector3(-29.8f, 3.6f, -18f), new Color(.92f, .97f, 1f), 2.4f, 8f);
            // The back room behind a partition at z -18.6 (doorway x -26.4..-25): the big dryer guests climb into.
            Block(root, "Back room partition", new Vector3((p.minX + .3f + -26.4f) * .5f, ShopCeiling * .5f, -18.6f), new Vector3(-26.4f - (p.minX + .3f), ShopCeiling, .12f), shopPaint, true);
            Block(root, "Back room partition", new Vector3((-25f + p.maxX - .3f) * .5f, ShopCeiling * .5f, -18.6f), new Vector3(p.maxX - .3f - -25f, ShopCeiling, .12f), shopPaint, true);
            var dryer = ExpansionKit.Hide(gameplay, "The big industrial dryer", new Vector3(-33.8f, ShopFloor, -19.8f), 90f, new Vector3(0, .08f, 1.15f), new Vector3(0, .08f, 0), new Vector3(0, 1.1f, .7f), new Vector3(1.6f, 2.2f, 1.3f));
            var db = new Mb(1f); db.Span(dryer.transform.position + new Vector3(-.75f, 0, -.6f), dryer.transform.position + new Vector3(.65f, 2.2f, .6f));
            Merged(inside, "Industrial dryer", Mat("DryerSteel", new Color(.82f, .83f, .84f), .55f, .65f), db);
            var dd = new Mb(1f); dd.Cylinder(dryer.transform.position + new Vector3(.66f, .4f, 0), .45f, .02f, 18);
            var ddGo = Merged(inside, "Dryer drum door", glassDark, dd, false);
            var dcol = dryer.gameObject.AddComponent<BoxCollider>(); dcol.center = new Vector3(0, 1.1f, -.05f); dcol.size = new Vector3(1.2f, 2.2f, 1.4f);
            Marker("LockerExit_" + dryer.name, dryer.entryPoint.position);
            InteriorMarker(new Vector3(-28.4f, ShopFloor, -15.5f));
            Pickup("Laundromat_Helmet", PickupItemType.Helmet, new Vector3(-30.15f, 1.02f, -13f));
            guestSpawns.Add(new Vector3(-28.2f, ShopFloor + .05f, -12f));
            Marker("Laundromat_inside", new Vector3(-28.2f, ShopFloor + .05f, -14f));
        }

        // Behind the shops: the yards, dumpsters, grease bins and the gates out to the Blvd.
        static void ShopYards()
        {
            var root = Group(dressing, "Shop yards");
            // North: behind the bodega, z 24..38, open to the Blvd through a gate gap at z 30.5..35.5.
            Block(root, "Bodega yard", new Vector3(-17.25f, .02f, 31f), new Vector3(11.5f, .14f, 14f), slush, true, 3f);
            Block(root, "Bodega yard fence", new Vector3(-11.7f, 1f, 27.2f), new Vector3(.12f, 2f, 6.4f), Mat("PlywoodFence", new Color(.45f, .36f, .26f), .2f), true);
            Block(root, "Bodega yard fence", new Vector3(-11.7f, 1f, 36.8f), new Vector3(.12f, 2f, 2.6f), Mat("PlywoodFence", new Color(.45f, .36f, .26f), .2f), true);
            Flintprop("dumpster", root, new Vector3(-21f, .14f, 27f), 90);
            Flintprop("dumpster", root, new Vector3(-21f, .14f, 30.2f), 90);
            YardMarker(new Vector3(-17f, .16f, 33f));
            // A delivery van in the yard (cover), backed up to the bodega's back door clear of the receipt spot.
            Car(root, "truck", new Vector3(-14.7f, .14f, 28f), 0, 6.2f);
            // South: behind the pizza and the laundromat, z -38..-22, open to the Blvd at z -30..-26.
            Block(root, "Shops' back yard", new Vector3(-24f, .02f, -30f), new Vector3(25f, .14f, 16f), slush, true, 3f);
            Block(root, "Back yard fence", new Vector3(-11.7f, 1f, -24f), new Vector3(.12f, 2f, 4f), Mat("PlywoodFence", new Color(.45f, .36f, .26f), .2f), true);
            Block(root, "Back yard fence", new Vector3(-11.7f, 1f, -34f), new Vector3(.12f, 2f, 8f), Mat("PlywoodFence", new Color(.45f, .36f, .26f), .2f), true);
            Flintprop("dumpster", root, new Vector3(-27f, .14f, -24.2f), 0);
            Flintprop("dumpster", root, new Vector3(-20f, .14f, -24.3f), 0);
            TrashBags(root, new Vector3(-33f, .14f, -23f), 6);
            TrashBags(root, new Vector3(-14f, .14f, -25f), 5);
            YardMarker(new Vector3(-22f, .16f, -31f));
        }

        /// <summary>Black trash bags heaped in the snow (very New York), with a bit of cover.</summary>
        static void TrashBags(Transform parent, Vector3 at, int count)
        {
            var mb = new Mb(1f);
            for (int i = 0; i < count; i++)
            {
                var c = at + new Vector3(Rand(-.9f, .9f), .25f + (i > 3 ? .3f : 0), Rand(-.6f, .6f));
                mb.Blob(c, new Vector3(Rand(.3f, .42f), Rand(.24f, .32f), Rand(.3f, .4f)), 5, 8);
            }
            Merged(parent, "Trash bags", Mat("TrashBag", new Color(.03f, .03f, .035f), .75f), mb);
            Solid(parent, "Trash bags", at + Vector3.up * .35f, new Vector3(2f, .7f, 1.4f));
        }

        static Transform Car(Transform parent, string model, Vector3 at, float yaw, float length, bool addSnow = true)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Art/Vehicles/TrafficCars/" + model + ".glb");
            if (!asset) { log.Add("WARN car model missing " + model); return null; }
            var root = new GameObject("Parked car — " + model).transform; root.SetParent(parent, false);
            root.SetPositionAndRotation(at, Quaternion.Euler(0, yaw, 0));
            var visual = ((GameObject)PrefabUtility.InstantiatePrefab(asset, root)).transform;
            visual.localPosition = Vector3.zero; visual.localRotation = Quaternion.identity;
            var b = LocalBounds(root);
            if (b.size.x > b.size.z) { visual.localRotation = Quaternion.Euler(0, 90, 0); b = LocalBounds(root); }
            // The GLBs' root node carries the import's own scale (100): scale on top of it, never over it (setting it
            // outright left every car 1/100 size, invisible and no cover).
            float s = length / Mathf.Max(.01f, b.size.z); visual.localScale *= s; b = LocalBounds(root);
            visual.localPosition -= new Vector3(b.center.x, b.min.y, b.center.z);
            foreach (var c in visual.GetComponentsInChildren<Collider>(true)) UnityEngine.Object.DestroyImmediate(c);
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.isStatic = true;
            b = LocalBounds(root);
            var box = root.gameObject.AddComponent<BoxCollider>(); box.center = b.center; box.size = b.size;
            if (addSnow) CarSnow(root, visual, b);
            return root;
        }

        /// <summary>
        /// A cap of snow draped over a parked car's roof, hood and trunk: the body is sampled from above on a fine grid
        /// (temporary mesh colliders), the flat-enough samples become a height field 4-5 cm thick that thins to nothing at
        /// its edges, so it lies on the car whatever its shape.
        /// </summary>
        static void CarSnow(Transform root, Transform visual, Bounds b)
        {
            var probes = new List<MeshCollider>();
            foreach (var mf in visual.GetComponentsInChildren<MeshFilter>(true))
                if (mf.sharedMesh) { var mc = mf.gameObject.AddComponent<MeshCollider>(); mc.sharedMesh = mf.sharedMesh; probes.Add(mc); }
            Physics.SyncTransforms();
            const int nx = 10, nz = 26;
            var at = new Vector3[nx, nz]; var ok = new bool[nx, nz];
            for (int i = 0; i < nx; i++)
                for (int j = 0; j < nz; j++)
                {
                    var from = root.TransformPoint(new Vector3(b.min.x + b.size.x * (.1f + .8f * i / (nx - 1)), b.max.y + 1f, b.min.z + b.size.z * (.04f + .92f * j / (nz - 1))));
                    var hit = Physics.RaycastAll(from, Vector3.down, b.size.y + 1.2f, ~0, QueryTriggerInteraction.Ignore)
                        .Where(h => h.collider is MeshCollider m && probes.Contains(m)).OrderBy(h => h.distance).FirstOrDefault();
                    ok[i, j] = hit.collider && hit.normal.y > .72f && hit.point.y > root.position.y + b.size.y * .45f;
                    at[i, j] = hit.point;
                }
            foreach (var mc in probes) UnityEngine.Object.DestroyImmediate(mc);
            bool Ok(int i, int j) => i >= 0 && j >= 0 && i < nx && j < nz && ok[i, j];
            var verts = new List<Vector3>(); var uv = new List<Vector2>(); var tris = new List<int>(); var index = new int[nx, nz];
            for (int i = 0; i < nx; i++)
                for (int j = 0; j < nz; j++)
                {
                    index[i, j] = -1; if (!ok[i, j]) continue;
                    bool edge = false; for (int di = -1; di <= 1; di++) for (int dj = -1; dj <= 1; dj++) edge |= !Ok(i + di, j + dj);
                    // Lumpy by position, not by rng (the street's car/mound pattern draws from rng round these calls).
                    var p = at[i, j] + Vector3.up * (edge ? .006f : .04f + Mathf.PerlinNoise(at[i, j].x * 3.1f, at[i, j].z * 3.1f) * .02f);
                    index[i, j] = verts.Count; verts.Add(p); uv.Add(new Vector2(p.x, p.z) / 2f);
                }
            for (int i = 0; i + 1 < nx; i++)
                for (int j = 0; j + 1 < nz; j++)
                {
                    int a = index[i, j], c = index[i + 1, j], d = index[i, j + 1], e = index[i + 1, j + 1];
                    if (a < 0 || c < 0 || d < 0 || e < 0) continue;
                    float lo = Mathf.Min(Mathf.Min(verts[a].y, verts[c].y), Mathf.Min(verts[d].y, verts[e].y));
                    float hi = Mathf.Max(Mathf.Max(verts[a].y, verts[c].y), Mathf.Max(verts[d].y, verts[e].y));
                    if (hi - lo > .14f) continue;   // the windscreen's slope between roof and hood: no snow bridging it
                    tris.AddRange(new[] { a, d, c, c, d, e });
                }
            if (tris.Count == 0) return;
            var mesh = new Mesh(); mesh.SetVertices(verts); mesh.SetUVs(0, uv); mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
            var go = new GameObject("Car snow"); go.transform.SetParent(snowRoot, false);
            go.AddComponent<MeshFilter>().sharedMesh = SaveMesh(mesh, "WP_Car_snow");
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = snow; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            go.isStatic = true;
        }
    }
}
#endif
