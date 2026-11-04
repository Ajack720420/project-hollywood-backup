#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using ProjectHollywood.Gameplay;
using UnityEngine;
using UnityEngine.Rendering;
using L = ProjectHollywood.Gameplay.FreakwoodHillsLayout;

namespace ProjectHollywood.Editor.FreakwoodHills
{
    // Bel Air Ln, west of the estate: the lane from the west gate to a cul-de-sac with a palm on a planted island (a loop to
    // run round), and its two houses, both playable on the ground floor with back windows to dive out of:
    //   - Casa Freakwood (north): Spanish Colonial Revival, white stucco under a clay-tile roof, an arcaded loggia across the
    //     front, iron balconies upstairs, a courtyard fountain; a pool behind;
    //   - The Glass House (south): white modern boxes, flat roofs with thin slabs, the upper floor cantilevered over the
    //     terrace, glass walls to the garden; an infinity-edge pool behind.
    // Both share one plan, drawn in the house's own frame (x along the front from the left as seen from the lane, z from the
    // front wall to the back): living room and kitchen across the front, a hall, the bedroom (a wardrobe to hide in), the den
    // (the back door) and the bathroom across the back.
    public static partial class FreakwoodHillsBuilder
    {
        const float VillaW = 20f, VillaD = 14f, VillaFloor = .45f, VillaWall = 3.6f, VillaUpper = 7.2f;

        static void Villas()
        {
            Lane();
            Villa(false);
            Villa(true);
        }

        // ---------------------------------------------------------------- the lane

        static void Lane()
        {
            var set = new GeoSet(4f); var boxes = new List<(Vector3, Vector3, Quaternion)>();
            float x0 = -L.Fence - 3f, xc = L.CulDeSac.x, half = L.LaneHalf, walk = L.LaneWalk;
            Surface(set, asphalt, x0, -half, xc, half, .01f);
            set[asphalt].Disc(new Vector3(xc, .011f, 0), L.CulDeSacRadius, 40, Vector3.up);
            // Raised sidewalks with curbs along both sides, round the cul-de-sac as a ring.
            foreach (int s in new[] { -1, 1 })
            {
                set[concrete].Span(new Vector3(x0, 0, s > 0 ? half : -half - walk), new Vector3(xc - 2f, .12f, s > 0 ? half + walk : -half), true, false);
                set[curb].Box(new Vector3((x0 + xc - 2f) * .5f, .065f, s * (half + .06f)), new Vector3(xc - 2f - x0, .13f, .12f));
                boxes.Add((new Vector3((x0 + xc - 2f) * .5f, .06f, s * (half + walk * .5f)), new Vector3(xc - 2f - x0, .12f, walk), Quaternion.identity));
                for (float x = -74f; x < xc - 4f; x += 9f) Palm(villasRoot, new Vector3(x, .12f, s * (half + 1.1f)), Rand(14f, 18f), true);
            }
            set[concrete].Annulus(new Vector3(xc, .013f, 0), L.CulDeSacRadius, L.CulDeSacRadius + walk, 48);
            // The island: a planted circle with a palm and a low stone kerb, collision as a two-box octagon.
            set[trim].Lathe(new Vector3(xc, 0, 0), new[] { new Vector2(3.1f, 0f), new Vector2(3.1f, .4f), new Vector2(2.95f, .45f), new Vector2(2.95f, .3f) }, 32, false, false);
            set[mulch].Disc(new Vector3(xc, .35f, 0), 2.95f, 32, Vector3.up);
            FlowerShrub(set, new Vector3(xc + 1.4f, .7f, .6f), new Vector3(1.1f, .5f, 1f), flowerPink);
            set[chaparral].Blob(new Vector3(xc - 1.2f, .7f, -.8f), new Vector3(1f, .55f, 1.1f), 5, 9);
            Palm(villasRoot, new Vector3(xc, .35f, 0), 16f, true);
            boxes.Add((new Vector3(xc, .3f, 0), new Vector3(5.6f, .6f, 5.6f), Quaternion.identity));
            boxes.Add((new Vector3(xc, .3f, 0), new Vector3(5.6f, .6f, 5.6f), Quaternion.Euler(0, 45f, 0)));
            // A path from the cul-de-sac to the gap in the estate's hedge.
            Surface(set, gravel, xc + L.CulDeSacRadius, 4f, L.EstateWest + 1f, 8f, .014f);
            // Street blades on a post at the lane's mouth, a stop sign.
            set[blackPaint].Cylinder(new Vector3(-72f, .12f, half + 1.6f), .05f, 3f, 8);
            YardMarker(new Vector3(xc + 4f, 0, -6f));
            Marker("Cul_de_sac", new Vector3(xc - 5f, .1f, 4f));
            Emit(set, villasRoot, "Bel Air Ln");
            Colliders(villasRoot, "Bel Air Ln", boxes);
        }

        // ---------------------------------------------------------------- the villas

        // How deep the villa's back garden runs behind the house, and its pool in the lot's own frame (x along the house, z
        // away from it); the same rectangle in the world, for the hole in the ground (the lots turn by 0 or 180 degrees only).
        static float VillaBack(bool modern) => modern ? (L.SouthVilla.minZ - L.SouthVillaLot.minZ) : (L.NorthVillaLot.maxZ - L.NorthVilla.maxZ);

        static (float px0, float px1, float pz0, float pz1) VillaPoolLocal(bool modern) =>
            (3f, modern ? 17f : 13f, VillaD + 3f, VillaD + Mathf.Min(VillaBack(modern) - 4f, 11f));

        static L.Patch VillaPoolWorld(bool modern)
        {
            var (px0, px1, pz0, pz1) = VillaPoolLocal(modern);
            var foot = modern ? L.SouthVilla : L.NorthVilla;
            return modern ? new L.Patch(foot.maxX - px1, foot.maxZ - pz1, foot.maxX - px0, foot.maxZ - pz0)
                          : new L.Patch(foot.minX + px0, foot.minZ + pz0, foot.minX + px1, foot.minZ + pz1);
        }

        static void Villa(bool modern)
        {
            var foot = modern ? L.SouthVilla : L.NorthVilla;
            // The lot's frame: the north villa faces south (yaw 0, front at its min z), the south villa north (yaw 180).
            var origin = modern ? new Vector3(foot.maxX, 0, foot.maxZ) : new Vector3(foot.minX, 0, foot.minZ);
            var lot = Group(lots, modern ? "FH_Lot_GlassHouse" : "FH_Lot_CasaFreakwood");
            lot.SetPositionAndRotation(origin, Quaternion.Euler(0, modern ? 180f : 0f, 0));
            var house = Group(lot, "HOUSE");
            Vector3 W(float x, float y, float z) => lot.TransformPoint(new Vector3(x, y, z));
            Vector3 Dir(Vector3 local) => lot.TransformDirection(local);
            var set = new GeoSet(2.4f); var walls = new GeoSet(2.4f);
            var boxes = new List<(Vector3, Vector3, Quaternion)>();
            var skin = modern ? Mat("WhiteRender", new Color(.96f, .96f, .95f), .25f) : stucco;
            float f = VillaFloor, h = VillaWall, t = .35f;

            // The plinth the house stands on, steps at the front door and the back door.
            set[modern ? concrete : trim].Span(new Vector3(-.3f, 0, -.3f), new Vector3(VillaW + .3f, f, VillaD + .3f), true, false);
            boxes.Add((new Vector3(VillaW * .5f, f * .5f, VillaD * .5f), new Vector3(VillaW + .6f, f, VillaD + .6f), Quaternion.identity));
            // Two steps up to each door (the plinth is higher than a stride), with collision.
            foreach (var (x, z, dz) in new[] { (6.7f, -.3f, -1f), (10.9f, VillaD + .3f, 1f) })
                for (int i = 0; i < 2; i++)
                {
                    float top = f - (i + 1) * f / 3f;
                    var c = new Vector3(x, top * .5f, z + dz * (.275f + i * .55f));
                    set[modern ? concrete : trim].Box(c, new Vector3(2.2f, top, .55f));
                    boxes.Add((c, new Vector3(2.2f, top, .55f), Quaternion.identity));
                }

            // Ground floor walls, walked counter-clockwise in the house frame: front (z 0), right end, back (z 14), left end.
            var front = new[] { Geo.Opening.Square(1f, 5.6f, f + .15f, f + 3f), Geo.Opening.Square(6f, 7.4f, f, f + 2.4f), Geo.Opening.Square(8.2f, 11.8f, f + .15f, f + 3f), Geo.Opening.Square(14.4f, 18.8f, f + .9f, f + 2.6f) };
            var back = new[] { Geo.Opening.Square(2.4f, 3.6f, f + 1f, f + 2.3f), Geo.Opening.Square(8.4f, 9.8f, f, f + 2.3f), Geo.Opening.Square(12.4f, 14.4f, f + .2f, f + 2.4f), Geo.Opening.Square(16.6f, 17.6f, f + 1f, f + 2.3f) };
            if (!modern)
                front = new[] { Geo.Opening.Arch(2.2f, 3.8f, f + .7f, f + 1.9f), Geo.Opening.Arch(6f, 7.4f, f, f + 2.3f), Geo.Opening.Arch(9.7f, 11.3f, f + .7f, f + 1.9f), Geo.Opening.Arch(15.2f, 16.8f, f + .8f, f + 1.9f) };
            var sides = new[] { Geo.Opening.Square(3f, 4.4f, f + .9f, f + 2.3f), Geo.Opening.Square(9.6f, 11f, f + .9f, f + 2.3f) };
            Geo.Wall(walls[skin], walls[plaster], new Vector3(0, 0, t * .5f), new Vector3(VillaW, 0, t * .5f), f, h + f, t, front, boxes, 10, true);
            Geo.Wall(walls[skin], walls[plaster], new Vector3(VillaW - t * .5f, 0, 0), new Vector3(VillaW - t * .5f, 0, VillaD), f, h + f, t, sides, boxes, 10, true);
            Geo.Wall(walls[skin], walls[plaster], new Vector3(VillaW, 0, VillaD - t * .5f), new Vector3(0, 0, VillaD - t * .5f), f, h + f, t, back, boxes, 10, true);
            Geo.Wall(walls[skin], walls[plaster], new Vector3(t * .5f, 0, VillaD), new Vector3(t * .5f, 0, 0), f, h + f, t, sides, boxes, 10, true);
            // The upper floor's shell (not entered): its own walls with windows on dark glass, standing on the ground floor.
            float u0 = h + f, u1 = VillaUpper + f;
            var upperOpenings = modern ? new[] { Geo.Opening.Square(1f, 19f, u0 + .7f, u0 + 2.9f) }
                : new[] { Geo.Opening.Square(2.2f, 3.8f, u0 + .9f, u0 + 2.6f), Geo.Opening.Square(9.2f, 10.8f, u0 + .9f, u0 + 2.6f), Geo.Opening.Square(15.2f, 16.8f, u0 + .9f, u0 + 2.6f) };
            float uz0 = modern ? -3f : 0f, uz1 = modern ? 11f : VillaD;
            Geo.Wall(set[skin], null, new Vector3(0f, 0, uz0 + .2f), new Vector3(VillaW, 0, uz0 + .2f), u0, u1, .4f, upperOpenings, null, 10, true);
            Geo.Wall(set[skin], null, new Vector3(VillaW - .2f, 0, uz0), new Vector3(VillaW - .2f, 0, uz1), u0, u1, .4f, new Geo.Opening[0], null, 10, true);
            Geo.Wall(set[skin], null, new Vector3(VillaW, 0, uz1 - .2f), new Vector3(0f, 0, uz1 - .2f), u0, u1, .4f, upperOpenings, null, 10, true);
            Geo.Wall(set[skin], null, new Vector3(.2f, 0, uz1), new Vector3(.2f, 0, uz0), u0, u1, .4f, new Geo.Opening[0], null, 10, true);
            set[skin].Span(new Vector3(0f, u0 - .25f, uz0), new Vector3(VillaW, u0, uz1), false, true);
            foreach (var o in upperOpenings)
                foreach (float z in new[] { uz0, uz1 })
                {
                    float cu = (o.u0 + o.u1) * .5f; bool rear = z > uz0 + .1f;
                    set[darkGlass].Box(new Vector3(cu, (o.sill + o.head) * .5f, z + (rear ? -.3f : .3f)), new Vector3(o.u1 - o.u0, o.head - o.sill, .04f));
                    // Mullions: one in the middle of a window, every 1.5 m along the modern ribbon.
                    int bars = modern ? Mathf.RoundToInt((o.u1 - o.u0) / 1.5f) : 2;
                    for (int k = 1; k < bars; k++)
                        set[modern ? blackPaint : frame].Box(new Vector3(o.u0 + (o.u1 - o.u0) * k / bars, (o.sill + o.head) * .5f, z + (rear ? -.28f : .28f)), new Vector3(.05f, o.head - o.sill, .06f));
                }

            // Partitions: the front rooms from the hall (z 8), the hall from the back rooms (z 10), between the front rooms (x 12)
            // and the back rooms (x 8, x 14).
            Geo.Wall(set[plaster], set[plaster], new Vector3(0f, 0, 8f), new Vector3(VillaW, 0, 8f), f, h + f, .15f, new[] { Geo.Opening.Square(2.7f, 4.3f, f, f + 2.2f), Geo.Opening.Square(14.7f, 16.3f, f, f + 2.2f) }, boxes, 8);
            Geo.Wall(set[plaster], set[plaster], new Vector3(0f, 0, 10f), new Vector3(VillaW, 0, 10f), f, h + f, .15f, new[] { Geo.Opening.Square(2.6f, 4f, f, f + 2.2f), Geo.Opening.Square(9.6f, 11f, f, f + 2.2f), Geo.Opening.Square(15.6f, 17f, f, f + 2.2f) }, boxes, 8);
            Geo.Wall(set[plaster], set[plaster], new Vector3(12f, 0, 0f), new Vector3(12f, 0, 8f), f, h + f, .15f, new[] { Geo.Opening.Arch(2f, 4.4f, f, f + 2f) }, boxes, 8);
            Geo.Wall(set[plaster], set[plaster], new Vector3(8f, 0, 10f), new Vector3(8f, 0, VillaD - t), f, h + f, .15f, new Geo.Opening[0], boxes, 8);
            Geo.Wall(set[plaster], set[plaster], new Vector3(14f, 0, 10f), new Vector3(14f, 0, VillaD - t), f, h + f, .15f, new Geo.Opening[0], boxes, 8);
            // Casa's floor: square Saltillo tiles (the marble's tile pattern in terracotta; Terracotta001 is a roof-tile texture and
            // made the floor look like a roof).
            Surface(set, modern ? marbleFloor : Mat("SaltilloFloor", new Color(.86f, .52f, .36f), .3f, 0f, marbleFloor.GetTexture("_BaseMap"), marbleFloor.GetTexture("_BumpMap")), t, t, VillaW - t, VillaD - t, f + .012f);
            set[ceiling].Quad(new Vector3(0, h + f - .02f, 0), new Vector3(VillaW, h + f - .02f, 0), new Vector3(VillaW, h + f - .02f, VillaD), new Vector3(0, h + f - .02f, VillaD), Vector3.down);
            boxes.Add((new Vector3(VillaW * .5f, h + f + .1f, VillaD * .5f), new Vector3(VillaW, .2f, VillaD), Quaternion.identity));

            // Joinery: the front and side windows fixed; the back windows of the bedroom and the bathroom are units the escape
            // planner can open; the back's big window by the den is fixed glass, the den's door is the back door.
            var frontFace = new Face { origin = new Vector3(0, 0, 0), along = Vector3.right, outward = Vector3.back };
            var backFace = new Face { origin = new Vector3(VillaW, 0, VillaD), along = Vector3.left, outward = Vector3.forward };
            var rightFace = new Face { origin = new Vector3(VillaW, 0, 0), along = Vector3.forward, outward = Vector3.right };
            var leftFace = new Face { origin = new Vector3(0, 0, VillaD), along = Vector3.back, outward = Vector3.left };
            foreach (var o in front.Where(o => o.sill > f + .1f))
            {
                Joinery(set, frontFace, o.u0, o.u1, o.sill, o.head, o.arched, .12f, 2);
                boxes.Add((frontFace.At((o.u0 + o.u1) * .5f, (o.sill + o.head) * .5f, -.17f), new Vector3(o.u1 - o.u0, o.head - o.sill, .25f), frontFace.Rot));
                if (!modern) IronGrille(set, frontFace, o);
            }
            foreach (var face in new[] { rightFace, leftFace })
                foreach (var o in sides)
                {
                    Joinery(set, face, o.u0, o.u1, o.sill, o.head, false, .12f, 2);
                    boxes.Add((face.At((o.u0 + o.u1) * .5f, (o.sill + o.head) * .5f, -.17f), new Vector3(o.u1 - o.u0, o.head - o.sill, .25f), face.Rot));
                }
            var windowsRoot = Group(house, "WINDOWS");
            int unit = 0;
            foreach (var o in back)
            {
                bool door = o.sill <= f + .01f, picture = o.u1 - o.u0 > 1.9f;
                if (door) continue;
                if (picture)
                {
                    Joinery(set, backFace, o.u0, o.u1, o.sill, o.head, false, .12f, 1);
                    boxes.Add((backFace.At((o.u0 + o.u1) * .5f, (o.sill + o.head) * .5f, -.17f), new Vector3(o.u1 - o.u0, o.head - o.sill, .25f), backFace.Rot));
                    continue;
                }
                var g = new GeoSet(1f);
                Joinery(g, backFace, o.u0, o.u1, o.sill, o.head, false, .12f, 2);
                Emit(g, Group(Group(windowsRoot, "Window " + ++unit), "LOD0"), (modern ? "Glass house" : "Casa") + " back window " + unit);
                boxes.Add((backFace.At((o.u0 + o.u1) * .5f, (o.sill + o.head) * .5f, -.17f), new Vector3(o.u1 - o.u0, o.head - o.sill, .25f), backFace.Rot));
            }
            // Doors: front (into the living room), back (the den to the garden), the bedroom's.
            Door((modern ? "Glass house" : "Casa Freakwood") + " front door", W(6f, f, .2f), Dir(Vector3.right), 1.4f, 2.35f, Dir(Vector3.forward), modern, modern ? "glass_front" : "casa_front", Dir(Vector3.back));
            Door((modern ? "Glass house" : "Casa Freakwood") + " back door", W(11.6f, f, VillaD - .2f), Dir(Vector3.left), 1.4f, 2.25f, Dir(Vector3.back), true, modern ? "glass_back" : "casa_back", Dir(Vector3.forward));
            Door((modern ? "Glass house" : "Casa Freakwood") + " bedroom door", W(2.6f, f, 10f), Dir(Vector3.right), 1.4f, 2.2f, Dir(Vector3.forward), false);

            // Furniture (cover; modelled in FreakwoodHillsBuilder.Interiors, same collision as the old blocks) and the wardrobe.
            VillaInterior(set, boxes, modern, f, h);
            void Solid(Material m, Vector3 c, Vector3 size, float ch = .04f) { set[m].Bevel(c, size, Quaternion.identity, ch); boxes.Add((c, size, Quaternion.identity)); }
            var wardrobe = Hide((modern ? "Glass house" : "Casa Freakwood") + " wardrobe", W(7.55f, f, 12.2f), lot.eulerAngles.y + 270f, 1.05f, new Vector3(1.3f, 2.1f, 1.1f));
            Solid(modern ? whitePaint : doorWood, new Vector3(7.55f, f + 1.1f, 12.2f), new Vector3(.6f, 2.2f, 1.4f), .02f);
            set[blackPaint].Box(new Vector3(7.24f, f + 1.1f, 12.2f), new Vector3(.01f, 2.1f, .008f));
            foreach (float dz in new[] { -.08f, .08f }) set[gold].Box(new Vector3(7.22f, f + 1.15f, 12.2f + dz), new Vector3(.03f, .32f, .025f));

            // Roof and dressing in the style of each house.
            if (modern) GlassHouseDressing(set, boxes, u1, uz0, uz1);
            else CasaDressing(set, boxes, u1);

            // The yards: lawn in front with a walk, the pool garden behind with a hedge round it.
            Yards(lot, set, boxes, modern);

            // Receipts, a spawn, supplies.
            InteriorMarker(W(4.5f, f, 9f));
            guestSpawns.Add(W(10.5f, f + .08f, 5f));
            Pickup((modern ? "GlassHouse" : "Casa") + "_Supply", modern ? PickupItemType.Medkit : PickupItemType.BaseballBat, W(16f, f + 1.05f, 4f));
            PointLight(house, "Villa living light", W(6f, f + h - .4f, 4.5f), new Color(1f, .88f, .7f), 1.5f, 9f);
            PointLight(house, "Villa back light", W(11f, f + h - .4f, 12f), new Color(1f, .88f, .7f), 1.2f, 8f);
            EmitHouse(walls, house, modern ? "Glass house walls" : "Casa walls");
            Emit(set, house, modern ? "Glass house" : "Casa Freakwood");
            Colliders(house, modern ? "Glass house" : "Casa Freakwood", boxes);
            house.gameObject.AddComponent<ProjectHollywood.Audio.IndoorShelter>();
        }

        /// <summary>A wrought-iron window grille (Spanish Colonial), proud of the wall in front of an opening.</summary>
        static void IronGrille(GeoSet set, Face f, Geo.Opening o)
        {
            float w = o.u1 - o.u0, cu = (o.u0 + o.u1) * .5f;
            var ir = set[iron];
            int bars = Mathf.Max(3, Mathf.RoundToInt(w / .14f));
            float top = o.arched ? o.spring + w * .35f : o.head;
            for (int i = 1; i < bars; i++)
            {
                float u = o.u0 + w * i / bars;
                float hTop = o.arched ? o.spring + Mathf.Sqrt(Mathf.Max(0f, w * w * .25f - (u - cu) * (u - cu))) - .04f : o.head;
                ir.Box(f.At(u, (o.sill - .1f + hTop) * .5f, .14f), new Vector3(.02f, hTop - o.sill + .1f, .02f), f.Rot);
            }
            ir.Box(f.At(cu, o.sill + .02f, .14f), new Vector3(w + .1f, .04f, .03f), f.Rot);
            ir.Box(f.At(cu, (o.sill + o.spring) * .5f, .14f), new Vector3(w + .06f, .03f, .03f), f.Rot);
            set[clayTile].Box(f.At(cu, o.sill - .05f, .1f), new Vector3(w + .3f, .1f, .25f), f.Rot);
        }

        // Casa Freakwood: a hipped clay-tile roof on deep eaves with timber rafter tails, an arcaded loggia along the front on
        // square piers under a tile lean-to, iron balconies at the upper windows, a stout chimney with a tiled cap.
        static void CasaDressing(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes, float top)
        {
            float ridge = set[clayTile].HipRoof(0f, 0f, VillaW, VillaD, top, .75f, .42f, set[Mat("RafterWood", new Color(.32f, .2f, .12f), .3f)]);
            for (float x = .4f; x < VillaW; x += .7f) foreach (float z in new[] { -.4f, VillaD + .4f }) set[doorWood].Box(new Vector3(x, top - .1f, z), new Vector3(.12f, .14f, .8f));
            set[clayTile].Bevel(new Vector3(VillaW * .5f, ridge + .05f, VillaD * .5f), new Vector3(VillaW - VillaD + .6f, .16f, .3f), Quaternion.identity, .06f);
            // The loggia: five arches on square piers in front of the living room and the door, a tile lean-to over it.
            float lz = -3f, lh = 3.4f;
            Surface(set, Mat("Saltillo", new Color(.82f, .5f, .34f), .3f), 1f, lz, 13f, 0f, VillaFloor + .01f);
            set[trim].Span(new Vector3(1f, 0f, lz), new Vector3(13f, VillaFloor, 0f), true, false);
            boxes.Add((new Vector3(7f, VillaFloor * .5f, lz * .5f), new Vector3(12f, VillaFloor, -lz), Quaternion.identity));
            var arcade = new Face { origin = new Vector3(1f, 0, lz), along = Vector3.right, outward = Vector3.back };
            var openings = Enumerable.Range(0, 5).Select(i => Geo.Opening.Arch(.6f + i * 2.25f, .6f + i * 2.25f + 1.65f, VillaFloor, VillaFloor + 2.2f)).ToList();
            var loggiaWall = new List<(Vector3, Vector3, Quaternion)>();
            Geo.Wall(set[stucco], set[stucco], new Vector3(1f, 0, lz + .2f), new Vector3(13f, 0, lz + .2f), VillaFloor, lh, .4f, openings, loggiaWall, 12, true);
            // Only the piers collide (the arches are the way in).
            boxes.AddRange(loggiaWall.Where(b => b.Item2.y > 1.5f && b.Item2.x < 1f));
            set[clayTile].HipRoof(1f, lz, 13f, 0f, lh, .45f, .35f, set[Mat("RafterWood", new Color(.32f, .2f, .12f), .3f)]);
            // Iron balconies at the upper front windows.
            var upper = new Face { origin = new Vector3(0, 0, 0), along = Vector3.right, outward = Vector3.back };
            foreach (float u in new[] { 3f, 10f, 16f }) JulietBalcony(set, upper, u - .8f, u + .8f, VillaWall + VillaFloor + .9f, .5f);
            // The chimney.
            set[stucco].Box(new Vector3(VillaW - 2f, top + 1.2f, VillaD - 3f), new Vector3(1.2f, 4.5f, 1.2f));
            set[clayTile].HipRoof(VillaW - 2.7f, VillaD - 3.7f, VillaW - 1.3f, VillaD - 2.3f, top + 3.5f, .1f, .5f);
            // Pink bougainvillea up the loggia's end piers.
            foreach (float x in new[] { 1.4f, 12.6f }) FlowerShrub(set, new Vector3(x, 2.4f, lz + .5f), new Vector3(.9f, 1.6f, .7f), flowerPink, 9);
        }

        // The Glass House: flat roofs edged with thin white slabs, the upper box cantilevered 2.5 m past the ground floor at the
        // garden end, a timber slat screen over the front, black frames.
        // The Glass House: the upper box cantilevered 3 m out over the front door (no posts: it just hangs there), a thin roof
        // slab overhanging it all round, a cedar slat screen over the end of its ribbon window, and behind it the ground floor's
        // flat roof as a terrace with a glass rail.
        static void GlassHouseDressing(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes, float top, float uz0, float uz1)
        {
            set[whitePaint].Bevel(new Vector3(VillaW * .5f, top + .15f, (uz0 + uz1) * .5f), new Vector3(VillaW + 1.6f, .3f, uz1 - uz0 + 1.6f), Quaternion.identity, .02f);
            set[whitePaint].Bevel(new Vector3(VillaW * .5f, VillaWall + VillaFloor + .05f, VillaD * .5f), new Vector3(VillaW + 1.2f, .22f, VillaD + 1.2f), Quaternion.identity, .015f);
            var slats = Mat("CedarSlats", new Color(.62f, .42f, .26f), .35f);
            for (float x = 12.4f; x < 19.4f; x += .22f) set[slats].Box(new Vector3(x, VillaWall + VillaFloor + 1.7f, uz0 - .15f), new Vector3(.07f, 2.9f, .12f));
            set[slats].Box(new Vector3(15.9f, VillaWall + VillaFloor + 3.18f, uz0 - .15f), new Vector3(7.2f, .1f, .2f));
            // The terrace over the back of the ground floor, with its glass balustrade.
            var railGlass = Mat("RailGlass", new Color(.75f, .85f, .88f, .3f), .95f);
            set[railGlass].Box(new Vector3(VillaW * .5f, VillaWall + VillaFloor + .7f, VillaD + .45f), new Vector3(VillaW + .8f, 1f, .03f));
            set[chrome].Box(new Vector3(VillaW * .5f, VillaWall + VillaFloor + 1.22f, VillaD + .45f), new Vector3(VillaW + .8f, .05f, .06f));
            set[chrome].Cylinder(new Vector3(17f, top + .3f, 3f), .25f, 1.6f, 12);
        }

        // ---------------------------------------------------------------- yards

        static void Yards(Transform lot, GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes, bool modern)
        {
            // In the house's frame: the front yard runs from the house back to the sidewalk (z 0 to -9.5); the garden from the
            // back wall to the lot's far end, round a pool.
            float frontEnd = -(modern ? -(L.SouthVilla.maxZ) - (L.LaneHalf + L.LaneWalk) : L.NorthVilla.minZ - (L.LaneHalf + L.LaneWalk));
            Surface(set, travertine, 6f, frontEnd, 7.4f, 0f, .014f);
            Surface(set, paver, 14f, frontEnd, 19f, -.3f, .013f);
            // A low stucco garden wall along the sidewalk with a gate gap at the walk and the drive.
            var vaultAt = lot.TransformPoint(new Vector3(11.8f, 0, frontEnd + .3f));
            Vault(modern ? "glass_house_front" : "casa_front", vaultAt + Vector3.up * .53f, lot.eulerAngles.y, new Vector3(3f, 1.05f, .45f), stucco);
            set[stucco].Bevel(new Vector3(11.8f, .45f, frontEnd + .3f), new Vector3(3f, .9f, .35f), Quaternion.identity, .03f);
            set[modern ? whitePaint : clayTile].Box(new Vector3(11.8f, .93f, frontEnd + .3f), new Vector3(3.05f, .07f, .45f));
            foreach (var (x0, x1) in new[] { (-6f, 5.4f), (8f, 10.3f), (13.3f, 13.4f), (19.6f, 26f) })
            {
                set[stucco].Bevel(new Vector3((x0 + x1) * .5f, .45f, frontEnd + .3f), new Vector3(x1 - x0, .9f, .35f), Quaternion.identity, .03f);
                set[modern ? whitePaint : clayTile].Box(new Vector3((x0 + x1) * .5f, .93f, frontEnd + .3f), new Vector3(x1 - x0 + .05f, .07f, .45f));
                boxes.Add((new Vector3((x0 + x1) * .5f, .45f, frontEnd + .3f), new Vector3(x1 - x0, .9f, .35f), Quaternion.identity));
            }
            // A car on the drive (cover).
            Car(lot, modern ? "benz" : "jeep", lot.TransformPoint(new Vector3(16.5f, 0, frontEnd + 3.5f)), lot.eulerAngles.y + 180f, 4.6f);
            foreach (float x in new[] { -2f, 22f }) Cypress(lot, lot.TransformPoint(new Vector3(x, 0, -1.5f)), Rand(6.5f, 8f));
            // The garden: an in-ground pool you can swim in (it was a 25 cm raised tray that read as an inch of water), a deck
            // round it, loungers, a hedge round the lot's sides and back. The ground has a hole under it (Ground, VillaPoolWorld).
            float back = VillaBack(modern);
            var (px0, px1, pz0, pz1) = VillaPoolLocal(modern);
            var deck = modern ? concrete : travertine;
            Surface(set, deck, px0 - 1.5f, VillaD + .3f, px1 + 1.5f, pz0, .012f);
            Surface(set, deck, px0 - 1.5f, pz1, px1 + 1.5f, pz1 + 1.5f, .012f);
            Surface(set, deck, px0 - 1.5f, pz0, px0, pz1, .012f);
            Surface(set, deck, px1, pz0, px1 + 1.5f, pz1, .012f);
            {
                float floor = VillaPoolFloor;
                var corners = new[] { new Vector3(px0, 0, pz0), new Vector3(px1, 0, pz0), new Vector3(px1, 0, pz1), new Vector3(px0, 0, pz1) };
                for (int i = 0; i < 4; i++)
                {
                    var a = corners[i]; var b = corners[(i + 1) % 4];
                    var inward = Vector3.Cross(Vector3.up, (b - a).normalized) * -1f;
                    set[poolTile].Quad(a + Vector3.up * -.3f, b + Vector3.up * -.3f, new Vector3(b.x, floor, b.z), new Vector3(a.x, floor, a.z), inward);
                    set[waterline].Quad(a + inward * .005f, b + inward * .005f, b + inward * .005f + Vector3.up * -.3f, a + inward * .005f + Vector3.up * -.3f, inward);
                }
                set[poolFloor].Quad(new Vector3(px0, floor, pz0), new Vector3(px1, floor, pz0), new Vector3(px1, floor, pz1), new Vector3(px0, floor, pz1), Vector3.up);
                // Steps down at the house end, a bench along the far end.
                for (int i = 0; i < 3; i++)
                    set[poolTile].Box(new Vector3((px0 + px1) * .5f, floor + (3 - i) * .32f * .5f, pz0 + .4f + i * .4f), new Vector3(3.2f - i * .5f, (3 - i) * .32f, .4f));
                set[poolTile].Box(new Vector3((px0 + px1) * .5f, floor + .5f, pz1 - .25f), new Vector3(px1 - px0 - 1f, 1f, .5f));
                set[villaWater].Quad(new Vector3(px0, -.07f, pz0), new Vector3(px1, -.07f, pz0), new Vector3(px1, -.07f, pz1), new Vector3(px0, -.07f, pz1), Vector3.up);
                // Coping, lipped over the water, as round the main pool.
                set[modern ? whitePaint : travertine].Extrude(corners.Select(c => c + Vector3.up * -.02f).ToArray(),
                    new[] { new Vector2(.45f, 0f), new Vector2(.45f, .06f), new Vector2(-.05f, .06f), new Vector2(-.07f, .03f), new Vector2(-.05f, 0f), new Vector2(-.05f, -.22f) }, true);
                for (int i = 0; i < 2; i++) set[lanternGlow].Box(new Vector3(px0 + (px1 - px0) * (i + 1) / 3f, -.65f, pz1 - .02f), new Vector3(.25f, .25f, .03f));
                // Swum on a solid surface a quarter metre under the drawn water, like the main pool (SwimWater).
                var surface = new GameObject("Pool swim surface"); surface.transform.SetParent(lot, false);
                surface.transform.localPosition = new Vector3((px0 + px1) * .5f, L.WaterTop - .5f, (pz0 + pz1) * .5f);
                surface.AddComponent<BoxCollider>().size = new Vector3(px1 - px0, 1f, pz1 - pz0);
                var swim = surface.AddComponent<SwimWater>(); swim.waterline = -.07f; swim.shallowFloor = floor; swim.deepFloor = floor;
                surface.isStatic = true;
            }
            var cushion = Mat("LoungerCushion", new Color(.97f, .96f, .93f), .15f);
            for (int i = 0; i < 3; i++)
            {
                var c = new Vector3(px1 + 2.2f, .25f, pz0 + 1f + i * 1.8f);
                set[cushion].Bevel(c, new Vector3(1.9f, .3f, .75f), Quaternion.identity, .05f);
                boxes.Add((c, new Vector3(1.9f, .5f, .75f), Quaternion.identity));
            }
            // Hedges round the garden (the lot's sides and back), with a gap on the estate side and one at the back corner.
            float hb = VillaD + back - .8f;
            HedgeRun(set[hedge], new Vector3(-5.5f, 0, VillaD + .5f), new Vector3(-5.5f, 0, hb), 2.6f, .9f);
            boxes.Add((new Vector3(-5.5f, 1.3f, (VillaD + .5f + hb) * .5f), new Vector3(.9f, 2.6f, hb - VillaD - .5f), Quaternion.identity));
            HedgeRun(set[hedge], new Vector3(-5.5f, 0, hb), new Vector3(VillaW - 4f, 0, hb), 2.6f, .9f);
            boxes.Add((new Vector3((VillaW - 4f - 5.5f) * .5f, 1.3f, hb), new Vector3(VillaW - 4f + 5.5f, 2.6f, .9f), Quaternion.identity));
            YardMarker(lot.TransformPoint(new Vector3(px1 + 3f, 0, pz1 + 1f)));
        }
    }
}
#endif
