#if UNITY_EDITOR
using System.Collections.Generic;
using ProjectHollywood.Editor.Expansion;
using ProjectHollywood.Gameplay;
using UnityEditor;
using UnityEngine;
using L = ProjectHollywood.Gameplay.WhitePartyLayout;

namespace ProjectHollywood.Editor.WhiteParty
{
    // Behind the townhouse: the winter garden (x 22..52, z 31..52) where the party spills out into the snow - the heated
    // pool steaming, ice sculptures, the white marquee, the outdoor bar, fire pits and fairy lights, and the pool house.
    // North of it the cobbled mews with Diddy's garage; west of it the alley off the Blvd; east the side passage from
    // 360th St under the fire escape. Every way in is a way out.
    public static partial class WhitePartyBuilder
    {
        static void WinterGarden()
        {
            var g = Group(townhouseRoot, "Winter garden");
            var p = L.WinterGarden;
            Block(g, "Garden snow", new Vector3(p.Centre.x, .07f, p.Centre.z), new Vector3(p.Size.x, .14f, p.Size.z), snow, true, 3f);
            // Shovelled stone paths: from the garden doors to the pool, round it, to the gates.
            var path = new Mb(2f);
            path.Span(new Vector3(33.6f, .14f, 31f), new Vector3(36.4f, .16f, 36f));
            path.Span(new Vector3(30f, .14f, 35f), new Vector3(46f, .16f, 36.6f));
            path.Span(new Vector3(30f, .14f, 41.6f), new Vector3(46f, .16f, 43.2f));
            path.Span(new Vector3(30f, .14f, 35f), new Vector3(31.6f, .16f, 43.2f));
            path.Span(new Vector3(44.4f, .14f, 35f), new Vector3(46f, .16f, 43.2f));
            path.Span(new Vector3(36f, .14f, 43.2f), new Vector3(38f, .16f, 52f));
            path.Span(new Vector3(22f, .14f, 39.8f), new Vector3(30f, .16f, 41.8f));
            path.Span(new Vector3(46f, .14f, 31f), new Vector3(52f, .16f, 36.6f));
            Merged(g, "Garden paths", Pbr("GardenPavers", "PavingStones122", new Color(.62f, .6f, .58f), .35f), path, false);
            // Walls: west (gate to the alley at z 40..41.6), north (gate to the mews at x 36..38). East is the Albemarle.
            var walls = new Mb(1.2f); var col = Group(g, "Collision");
            // Stepped limestone stoops outside the 4 rear townhouse doors (salon, double garden, kitchen) from G=0.90 down to patio ~0.15.
            var stepsMb = new Mb(1.6f);
            foreach (var (sx0, sx1) in new[] { (24.1f, 26.1f), (33.5f, 36.5f), (40.2f, 42.0f) })
            {
                var tiers = new[] { (31.00f, 31.28f, .90f), (31.28f, 31.54f, .64f), (31.54f, 31.80f, .39f) };
                foreach (var (za, zb, topY) in tiers)
                {
                    stepsMb.Bevel(new Vector3((sx0 + sx1) * .5f, (.14f + topY) * .5f, (za + zb) * .5f), new Vector3(sx1 - sx0, topY - .14f, zb - za), .015f);
                    Solid(col, "Garden step", new Vector3((sx0 + sx1) * .5f, (.14f + topY) * .5f, (za + zb) * .5f), new Vector3(sx1 - sx0, topY - .14f, zb - za));
                }
            }
            Merged(g, "Garden steps", limestone, stepsMb);
            void W(Vector3 a, Vector3 b)
            {
                var c = (a + b) * .5f + Vector3.up * 1.3f; var size = new Vector3(Mathf.Max(.4f, Mathf.Abs(b.x - a.x)), 2.6f, Mathf.Max(.4f, Mathf.Abs(b.z - a.z)));
                walls.Box(c, size); Solid(col, "Garden wall", c, size);
            }
            W(new Vector3(22f, 0, 31f), new Vector3(22f, 0, 40f)); W(new Vector3(22f, 0, 41.6f), new Vector3(22f, 0, 52f));
            W(new Vector3(22f, 0, 52f), new Vector3(36f, 0, 52f)); W(new Vector3(38f, 0, 52f), new Vector3(52f, 0, 52f));
            Merged(g, "Garden walls", brick, walls);
            var caps = new Mb(1f);
            caps.Span(new Vector3(21.75f, 2.6f, 31f), new Vector3(22.25f, 2.7f, 52f)); caps.Span(new Vector3(22f, 2.6f, 51.75f), new Vector3(52f, 2.7f, 52.25f));
            Merged(snowRoot, "Garden wall snow", snow, caps, false);
            // The gate posts with lanterns.
            var gates = new Mb(1f);
            foreach (var at in new[] { new Vector3(22f, 0, 39.8f), new Vector3(22f, 0, 41.8f), new Vector3(35.8f, 0, 52f), new Vector3(38.2f, 0, 52f) })
                gates.Box(at + Vector3.up * 1.5f, new Vector3(.55f, 3f, .55f));
            Merged(g, "Gate piers", limestone, gates);

            // The heated pool: stone coping, glowing water, steam; nobody walks on the water.
            var coping = new Mb(1f);
            coping.Span(new Vector3(32.4f, .14f, 37.2f), new Vector3(43.6f, .6f, 37.8f)); coping.Span(new Vector3(32.4f, .14f, 40.6f), new Vector3(43.6f, .6f, 41.2f));
            coping.Span(new Vector3(32.4f, .14f, 37.2f), new Vector3(33f, .6f, 41.2f)); coping.Span(new Vector3(43f, .14f, 37.2f), new Vector3(43.6f, .6f, 41.2f));
            Merged(g, "Pool coping", limestone, coping);
            Solid(col, "Pool (blocked)", new Vector3(38f, .9f, 39.2f), new Vector3(11.2f, 1.6f, 4f));
            var water = new Mb(1f); water.Span(new Vector3(33f, .42f, 37.8f), new Vector3(43f, .44f, 40.6f));
            Merged(g, "Pool water", Mat("PoolWater", new Color(.15f, .55f, .85f, .82f), .96f, 0, null, null, new Color(.15f, .8f, 1.5f)), water, false);
            PointLight(g, "Pool glow", new Vector3(38f, .8f, 39.2f), new Color(.35f, .8f, 1f), 2.4f, 9f);
            Steam(g, new Vector3(38f, .45f, 39.2f), new Vector3(9.4f, .1f, 2.6f), 16f, .8f, 1.6f);
            // Ice sculptures: the swan by the pool, a bust of the host by the doors.
            IceSculpture(g, new Vector3(31f, .14f, 33.2f), 1.5f);
            IceBust(g, new Vector3(41f, .14f, 33.2f));
            // The white marquee (cover from the windows) with tables and heaters inside.
            Marquee(g, col, new Rect(23.5f, 32f, 6.5f, 7f));
            // The outdoor bar against the east wall, and fire pits.
            var bar = new Mb(1f); bar.Span(new Vector3(46.5f, .14f, 43.5f), new Vector3(51.6f, 1.25f, 44.5f)); bar.Span(new Vector3(51f, .14f, 43.5f), new Vector3(51.6f, 2.6f, 48.5f));
            Merged(g, "Outdoor bar", darkWood, bar);
            Solid(col, "Outdoor bar", new Vector3(49.05f, .7f, 44f), new Vector3(5.1f, 1.1f, 1f));
            var top = new Mb(1f); top.Span(new Vector3(46.4f, 1.25f, 43.4f), new Vector3(51.7f, 1.32f, 44.6f));
            Merged(g, "Bar top snow", snow, top, false);
            for (int i = 0; i < 6; i++) { var b = new Mb(1f); b.Cylinder(new Vector3(51.2f, .9f + (i / 3) * .6f, 45f + (i % 3) * 1.1f), .05f, .32f, 8); Merged(g, "Bottle", Mat("CiroqueBottle", new Color(.75f, .85f, 1f, .7f), .95f, 0, null, null, new Color(.1f, .2f, .5f)), b, false); }
            PointLight(g, "Garden bar light source", new Vector3(49f, 2.6f, 44.8f), new Color(1f, .78f, .5f), 1.6f, 7f);
            foreach (var at in new[] { new Vector3(46.5f, .14f, 38.5f), new Vector3(28f, .14f, 44.5f) }) FirePit(g, col, at);
            // Fairy lights across the garden on taller posts with dark festoon cables, clear of the rear doorways.
            var bulbs = new Mb(1f); var posts = new Mb(1f); var cables = new Mb(1f);
            foreach (float z in new[] { 35.5f, 40.0f, 44.5f, 49.0f })
            {
                posts.Cylinder(new Vector3(23f, .14f, z), .05f, 3.71f, 8); posts.Cylinder(new Vector3(51f, .14f, z), .05f, 3.71f, 8);
                Vector3? prev = null;
                for (int i = 0; i <= 40; i++)
                {
                    float t = i / 40f;
                    var pt = Vector3.Lerp(new Vector3(23f, 3.85f, z), new Vector3(51f, 3.85f, z), t) + Vector3.down * Mathf.Sin(t * Mathf.PI) * .45f;
                    if (prev.HasValue) cables.Box((prev.Value + pt) * .5f, new Vector3(.014f, .014f, Vector3.Distance(prev.Value, pt)), Quaternion.LookRotation(pt - prev.Value));
                    bulbs.Blob(pt - Vector3.up * .028f, Vector3.one * .038f, 6, 10);
                    prev = pt;
                }
            }
            Merged(g, "Fairy lights", warmWindow, bulbs, false);
            Merged(g, "Light cables", iron, cables);
            Merged(g, "Light posts", iron, posts);
            PointLight(g, "Garden light source", new Vector3(37f, 3.2f, 46f), new Color(1f, .8f, .55f), 2.2f, 14f, true);
            PointLight(g, "Garden light source", new Vector3(30f, 3.2f, 36f), new Color(1f, .8f, .55f), 1.6f, 10f);
            // Snow-capped topiary balls along the walls.
            var topiary = new Mb(1f); var capsMb = new Mb(1f);
            foreach (var at in new[] { new Vector3(23.2f, .14f, 45f), new Vector3(23.2f, .14f, 49f), new Vector3(33f, .14f, 50.8f), new Vector3(41f, .14f, 50.8f), new Vector3(46f, .14f, 50.8f) })
            {
                topiary.Blob(at + Vector3.up * .7f, Vector3.one * .65f, 6, 10);
                capsMb.Blob(at + Vector3.up * 1.15f, new Vector3(.55f, .25f, .55f), 4, 10);
                Solid(col, "Topiary", at + Vector3.up * .7f, Vector3.one * 1.2f);
            }
            Merged(g, "Topiary", Mat("Boxwood", new Color(.12f, .22f, .12f), .15f), topiary);
            Merged(g, "Topiary snow", snow, capsMb, false);
            PoolHouse(g, col);
            YardMarker(new Vector3(45f, .16f, 47f)); YardMarker(new Vector3(27f, .16f, 41f));
            Pickup("Garden_Baby_Oil", PickupItemType.BabyOil, new Vector3(49f, 1.45f, 44f));
            Marker("Garden_pool", new Vector3(38f, .2f, 42.4f));
            Marker("Garden_gate_mews", new Vector3(37f, .2f, 50.5f));
            Marker("Garden_gate_alley", new Vector3(23.5f, .2f, 40.8f));
        }

        static void IceBust(Transform parent, Vector3 foot)
        {
            var mb = new Mb(1f); var plinth = new Mb(1f);
            plinth.Span(foot + new Vector3(-.6f, 0, -.6f), foot + new Vector3(.6f, 1f, .6f));
            var b = foot + Vector3.up * 1f;
            mb.Blob(b + new Vector3(0, .45f, 0), new Vector3(.75f, .45f, .42f));           // shoulders
            mb.Box(b + new Vector3(0, .95f, 0), new Vector3(.22f, .3f, .22f));             // neck
            mb.Blob(b + new Vector3(0, 1.38f, 0), new Vector3(.3f, .38f, .32f));           // head
            mb.Box(b + new Vector3(0, 1.62f, .02f), new Vector3(.48f, .06f, .44f));        // shades
            mb.Blob(b + new Vector3(.18f, .7f, .32f), new Vector3(.08f, .3f, .08f));      // a raised glass
            Merged(parent, "Ice bust of the host", iceMat, mb, false);
            Merged(parent, "Bust plinth", whiteLeather, plinth);
            Solid(parent, "Ice bust", foot + Vector3.up * 1.4f, new Vector3(1.3f, 2.8f, 1.3f));
            SignText(parent, "OUR HOST", foot + new Vector3(0, .7f, -.62f), 0, .025f, new Color(.95f, .8f, .4f));
            PointLight(parent, "Ice bust uplight", foot + new Vector3(0, .5f, -1f), new Color(.55f, .75f, 1f), 2f, 5f);
        }

        static void Marquee(Transform parent, Transform col, Rect area)
        {
            var poles = new Mb(1f); var canvas = new Mb(1f); var tables = new Mb(1f);
            float h = 3f, peak = 4.4f;
            var c = new Vector3(area.center.x, .14f, area.center.y);
            foreach (var corner in new[] { new Vector2(area.x, area.y), new Vector2(area.xMax, area.y), new Vector2(area.x, area.yMax), new Vector2(area.xMax, area.yMax) })
            {
                poles.Cylinder(new Vector3(corner.x, .14f, corner.y), .07f, h, 8);
                Solid(col, "Marquee pole", new Vector3(corner.x, 1.6f, corner.y), new Vector3(.15f, 3f, .15f));
            }
            // A four-sided pyramid roof from slabs, and the scalloped valance.
            float w = area.width, d = area.height;
            var top = c + Vector3.up * peak;
            foreach (int s in new[] { -1, 1 })
            {
                var edgeMid = c + new Vector3(0, h, s * d * .5f);
                var slope = top - edgeMid;
                canvas.Box((top + edgeMid) * .5f, new Vector3(w, .03f, slope.magnitude), Quaternion.LookRotation(slope.normalized, Vector3.up));
                var edgeMidX = c + new Vector3(s * w * .5f, h, 0);
                var slopeX = top - edgeMidX;
                canvas.Box((top + edgeMidX) * .5f, new Vector3(d, .03f, slopeX.magnitude), Quaternion.LookRotation(slopeX.normalized, Vector3.up));
            }
            canvas.Span(new Vector3(area.x, h - .35f, area.y - .02f), new Vector3(area.xMax, h, area.y + .02f));
            canvas.Span(new Vector3(area.x, h - .35f, area.yMax - .02f), new Vector3(area.xMax, h, area.yMax + .02f));
            canvas.Span(new Vector3(area.x - .02f, h - .35f, area.y), new Vector3(area.x + .02f, h, area.yMax));
            canvas.Span(new Vector3(area.xMax - .02f, h - .35f, area.y), new Vector3(area.xMax + .02f, h, area.yMax));
            // A side wall on the windward side gives cover.
            canvas.Span(new Vector3(area.x - .02f, .14f, area.y), new Vector3(area.x + .02f, h - .35f, area.yMax));
            Solid(col, "Marquee wall", new Vector3(area.x, 1.6f, area.center.y), new Vector3(.1f, 3f, area.height));
            Merged(parent, "Marquee canvas", whiteCloth, canvas);
            Merged(parent, "Marquee poles", white, poles);
            foreach (var at in new[] { new Vector3(area.x + 2f, .14f, area.y + 2f), new Vector3(area.xMax - 2f, .14f, area.y + 2.4f), new Vector3(area.center.x, .14f, area.yMax - 2f) })
            {
                tables.Cylinder(at, .06f, .75f, 8); tables.Cylinder(at + Vector3.up * .75f, .6f, .04f, 16);
                Solid(col, "Party table", at + Vector3.up * .4f, new Vector3(1.2f, .8f, 1.2f));
            }
            Merged(parent, "Party tables", whiteCloth, tables);
            var roofSnow = new Mb(1f);
            foreach (int s in new[] { -1, 1 })
            {
                var edgeMid = c + new Vector3(0, h, s * d * .5f); var slope = top - edgeMid; var rot = Quaternion.LookRotation(slope.normalized, Vector3.up);
                roofSnow.Box((top + edgeMid) * .5f + rot * Vector3.up * .05f, new Vector3(w * .7f, .05f, slope.magnitude * .8f), rot);
            }
            Merged(snowRoot, "Marquee snow", snow, roofSnow, false);
            PointLight(parent, "Marquee lamp", c + Vector3.up * 2.7f, new Color(1f, .82f, .6f), 2f, 7f);
        }

        static void FirePit(Transform parent, Transform col, Vector3 at)
        {
            var ring = new Mb(1f); ring.Cylinder(at, .75f, .45f, 16);
            Merged(parent, "Fire pit", Mat("FirePitStone", new Color(.35f, .33f, .3f), .2f), ring);
            var embers = new Mb(1f); embers.Cylinder(at + Vector3.up * .45f, .6f, .02f, 16);
            Merged(parent, "Embers", Mat("Embers", new Color(1f, .4f, .1f), .4f, 0, null, null, new Color(4f, 1.2f, .25f)), embers, false);
            Solid(col, "Fire pit", at + Vector3.up * .25f, new Vector3(1.5f, .5f, 1.5f));
            PointLight(parent, "Fire pit glow", at + Vector3.up * .9f, new Color(1f, .5f, .2f), 2.6f, 6.5f, false);
            Steam(parent, at + Vector3.up * .5f, new Vector3(.8f, .05f, .8f), 6f, 1.4f, .7f);
        }

        // The pool house in the garden's north-west corner: open to the garden, a changing cabana to hide in.
        static void PoolHouse(Transform parent, Transform col)
        {
            float x0 = 22.3f, x1 = 30f, z0 = 46f, z1 = 51.7f, h = 3.2f;
            var shell = new Mb(1.2f);
            shell.Span(new Vector3(x0, .14f, z1 - .25f), new Vector3(x1, h, z1));
            shell.Span(new Vector3(x1 - .25f, .14f, z0), new Vector3(x1, h, z1));
            shell.Span(new Vector3(x0 - .1f, h, z0 - .6f), new Vector3(x1 + .3f, h + .25f, z1 + .1f));
            // The front is open between two piers.
            shell.Span(new Vector3(x0, .14f, z0), new Vector3(x0 + .4f, h, z0 + .4f));
            Merged(parent, "Pool house", limestone, shell);
            Solid(col, "Pool house wall", new Vector3((x0 + x1) * .5f, h * .5f, z1 - .125f), new Vector3(x1 - x0, h, .25f));
            Solid(col, "Pool house wall", new Vector3(x1 - .125f, h * .5f, (z0 + z1) * .5f), new Vector3(.25f, h, z1 - z0));
            Solid(col, "Pool house roof", new Vector3((x0 + x1) * .5f, h + .12f, (z0 + z1) * .5f - .25f), new Vector3(x1 - x0 + .4f, .25f, z1 - z0 + .7f));
            Solid(col, "Pool house pier", new Vector3(x0 + .2f, h * .5f, z0 + .2f), new Vector3(.4f, h, .4f));
            Block(parent, "Pool house floor", new Vector3((x0 + x1) * .5f, .16f, (z0 + z1) * .5f), new Vector3(x1 - x0, .06f, z1 - z0), Pbr("Teak", "WoodFloor054", new Color(.7f, .55f, .4f), .45f), false, 1.5f, 0, false);
            var roofSnow = new Mb(1f); roofSnow.Span(new Vector3(x0, h + .25f, z0 - .5f), new Vector3(x1 + .2f, h + .37f, z1));
            Merged(snowRoot, "Pool house snow", snow, roofSnow, false);
            var cabana = ExpansionKit.Hide(gameplay, "Pool house changing cabana", new Vector3(28.6f, .14f, 50.2f), 180f, new Vector3(0, .08f, 1.25f), new Vector3(0, .08f, 0), new Vector3(0, 1.1f, .7f), new Vector3(1.6f, 2.2f, 1.3f));
            var cb = new Mb(1f); cb.Span(cabana.transform.position + new Vector3(-.7f, 0, -.6f), cabana.transform.position + new Vector3(.7f, 2.3f, .6f));
            Merged(parent, "Changing cabana", Mat("CabanaStripes", new Color(.9f, .88f, .82f), .3f), cb);
            var cc = cabana.gameObject.AddComponent<BoxCollider>(); cc.center = new Vector3(0, 1.15f, 0); cc.size = new Vector3(1.4f, 2.3f, 1.2f);
            Marker("LockerExit_" + cabana.name, cabana.entryPoint.position);
            var loungers = new Mb(1f);
            for (int i = 0; i < 2; i++) loungers.Span(new Vector3(23.2f + i * 1.4f, .14f, 49.4f), new Vector3(24f + i * 1.4f, .55f, 51.3f));
            Merged(parent, "Loungers", whiteLeather, loungers);
            Solid(col, "Loungers", new Vector3(24.3f, .35f, 50.35f), new Vector3(2.2f, .45f, 1.9f));
            PointLight(parent, "Pool house lamp", new Vector3(26f, 2.9f, 49f), new Color(1f, .8f, .55f), 1.6f, 6f);
            InteriorMarker(new Vector3(26.5f, .2f, 48f));
        }

        // ---------------------------------------------------------------- the mews, the alley, the side passage

        static void MewsAndAlleys()
        {
            var root = Group(dressing, "Mews and alleys");
            var cobbles = Pbr("Cobbles", "Cobblestone001", new Color(.6f, .58f, .56f), .45f);
            var m = L.Mews;
            Block(root, "The mews", new Vector3(m.Centre.x, .02f, m.Centre.z), new Vector3(m.Size.x, .14f, m.Size.z), cobbles, true, 2f);
            Block(snowRoot, "Mews drift", new Vector3(m.Centre.x + 6f, .1f, m.maxZ - .6f), new Vector3(m.Size.x - 14f, .3f, 1f), snow, true, 3f);
            // Garages along the north side; Diddy's (x 40..52) stands open.
            var garages = new Mb(12f); var doors = new Mb(1f); var col = Group(root, "Collision");
            foreach (var (x0, x1) in new[] { (11.5f, 40f), (52f, 66f) })
            {
                garages.Span(new Vector3(x0, 0, m.maxZ), new Vector3(x1, 9f, L.Fence + 4f));
                Solid(col, "Garage row", new Vector3((x0 + x1) * .5f, 4.5f, (m.maxZ + L.Fence + 4f) * .5f), new Vector3(x1 - x0, 9f, L.Fence + 4f - m.maxZ));
                for (float x = x0 + 1.2f; x + 3f < x1; x += 4.4f) doors.Span(new Vector3(x, .02f, m.maxZ - .05f), new Vector3(x + 3f, 2.6f, m.maxZ + .02f));
            }
            Merged(root, "Garage row", facadeDark, garages);
            Merged(root, "Garage doors", Mat("GarageDoor", new Color(.3f, .3f, .32f), .4f, .4f), doors);
            DiddysGarage(root, col);
            Block(root, "Mews end wall", new Vector3(m.maxX + .2f, 2f, m.Centre.z), new Vector3(.4f, 4f, m.Size.z), brick, true);
            var lamps = new Mb(1f);
            foreach (float x in new[] { 18f, 30f, 56f })
            {
                lamps.Cylinder(new Vector3(x, .14f, m.maxZ - .4f), .06f, 3.2f, 8);
                PointLight(night, "Mews light source", new Vector3(x, 3.3f, m.maxZ - .6f), new Color(1f, .78f, .5f), 1.8f, 9f);
            }
            Merged(root, "Carriage lamps", iron, lamps);
            Car(root, "benz", new Vector3(26f, .14f, 54.4f), 90, 4.6f);
            Flintprop("trash-can", root, new Vector3(14f, .14f, 58.8f), 0);
            YardMarker(new Vector3(60f, .16f, 55f));
            Marker("Mews_west", new Vector3(14f, .2f, 55f)); Marker("Mews_east", new Vector3(62f, .2f, 55f));

            // The alley off the Blvd behind the corner building (x 11.5..22, z 30..52).
            Block(root, "The alley", new Vector3(16.75f, .02f, 41f), new Vector3(10.5f, .14f, 22f), slush, true, 3f);
            Flintprop("dumpster", root, new Vector3(20.6f, .14f, 33f), 90);
            TrashBags(root, new Vector3(20.6f, .14f, 36.5f), 5);
            Car(root, "truck", new Vector3(15.5f, .14f, 45.5f), 180, 6.2f);
            YardMarker(new Vector3(17f, .16f, 39.5f));
            Marker("Alley_mid", new Vector3(14f, .2f, 41f));
            // The side passage up the townhouse's east side.
            Block(root, "Side passage", new Vector3(50f, .02f, (L.StreetFront + L.WinterGarden.minZ) * .5f), new Vector3(4f, .14f, L.WinterGarden.minZ - L.StreetFront), snowPacked, true, 2f);
            var gate = new Mb(1f); Railing(gate, new Vector3(48.1f, .11f, L.StreetFront + .1f), new Vector3(48.6f, .11f, L.StreetFront + .1f), 1.8f, .3f, .04f, true);
            Railing(gate, new Vector3(51.4f, .11f, L.StreetFront + .1f), new Vector3(51.9f, .11f, L.StreetFront + .1f), 1.8f, .3f, .04f, true);
            Merged(root, "Service gate", iron, gate);
            SignText(root, "SERVICE ENTRANCE", new Vector3(50f, 2.2f, L.StreetFront - .02f), 0, .022f, Color.white);
            Marker("Side_passage", new Vector3(50.8f, .2f, 16f));
        }

        static void DiddysGarage(Transform root, Transform col)
        {
            float x0 = 40f, x1 = 52f, z0 = L.Mews.maxZ, z1 = 70f, h = 4f;
            var g = Group(root, "Diddy's garage");
            var shell = new Mb(1.5f);
            shell.Span(new Vector3(x0, 0, z0), new Vector3(x0 + .3f, h, z1)); shell.Span(new Vector3(x1 - .3f, 0, z0), new Vector3(x1, h, z1));
            shell.Span(new Vector3(x0, 0, z1 - .3f), new Vector3(x1, h, z1));
            shell.Span(new Vector3(x0, h, z0), new Vector3(x1, h + .3f, z1));
            shell.Span(new Vector3(x0, h - 1.1f, z0), new Vector3(x1, h, z0 + .3f));
            Merged(g, "Garage shell", brickDark, shell);
            Solid(col, "Garage wall", new Vector3(x0 + .15f, h * .5f, (z0 + z1) * .5f), new Vector3(.3f, h, z1 - z0));
            Solid(col, "Garage wall", new Vector3(x1 - .15f, h * .5f, (z0 + z1) * .5f), new Vector3(.3f, h, z1 - z0));
            Solid(col, "Garage wall", new Vector3((x0 + x1) * .5f, h * .5f, z1 - .15f), new Vector3(x1 - x0, h, .3f));
            Solid(col, "Garage lintel", new Vector3((x0 + x1) * .5f, h - .55f, z0 + .15f), new Vector3(x1 - x0, 1.1f, .3f));
            Block(g, "Garage floor", new Vector3((x0 + x1) * .5f, .1f, (z0 + z1) * .5f), new Vector3(x1 - x0 - .6f, .06f, z1 - z0 - .3f), Mat("EpoxyFloor", new Color(.25f, .25f, .27f), .8f), true, 2f);
            Car(g, "vette", new Vector3(43.4f, .13f, 65.2f), 0, 4.5f, false);
            Car(g, "orangemusclecar", new Vector3(49f, .13f, 65.2f), 0, 4.8f, false);
            var bench = new Mb(1f); bench.Span(new Vector3(x0 + .35f, .13f, 61f), new Vector3(x0 + 1.1f, 1f, 64f));
            Merged(g, "Workbench", steel, bench);
            Solid(col, "Workbench", new Vector3(x0 + .72f, .55f, 62.5f), new Vector3(.75f, .9f, 3f));
            SignText(g, "BAD BOY", new Vector3((x0 + x1) * .5f, h - .55f, z0 - .02f), 0, .06f, new Color(.95f, .78f, .35f));
            PointLight(g, "Garage strip light", new Vector3(46f, h - .3f, 65f), new Color(.95f, .97f, 1f), 2.6f, 10f, true);
            InteriorMarker(new Vector3(46.3f, .15f, 62.5f));
            Pickup("Garage_Bat", PickupItemType.BaseballBat, new Vector3(x0 + .75f, 1.1f, 62.4f));
            Marker("Garage_inside", new Vector3(46.3f, .2f, 61.5f));
        }
    }
}
#endif
