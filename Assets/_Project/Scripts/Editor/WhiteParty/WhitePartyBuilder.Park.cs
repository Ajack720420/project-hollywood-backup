#if UNITY_EDITOR
using System.Collections.Generic;
using ProjectHollywood.Editor.Expansion;
using ProjectHollywood.Gameplay;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using L = ProjectHollywood.Gameplay.WhitePartyLayout;

namespace ProjectHollywood.Editor.WhiteParty
{
    // The open ground: St. Nick Park (the south-east block: the rink and its tree, the skate hut, the playground, the
    // bandstand, the sledding hill, trees, hedges and snowmen to break the sight lines), the Cage (the fenced courts north
    // of the brownstones' lane) and the construction site (south of the shops' lane: a half-built frame with a scaffold
    // stair, containers, the site trailer, porta-johns).
    public static partial class WhitePartyBuilder
    {
        static void Park()
        {
            var root = parkRoot; var col = Group(root, "Collision");
            var p = L.Park;
            BlockAroundExits(root, "Park snow", p.minX, p.minZ, p.maxX, p.maxZ, .07f, .14f, snow, 3f);
            // The low wall and railings along both streets, with entrances.
            var wall = new Mb(1f); var rail = new Mb(1f);
            void Edge(Vector3 a, Vector3 b)
            {
                var c = (a + b) * .5f; var len = (b - a).magnitude; var rot = Quaternion.LookRotation((b - a).normalized);
                wall.Box(c + Vector3.up * .3f, new Vector3(.45f, .6f, len), rot);
                Railing(rail, a + Vector3.up * .6f, b + Vector3.up * .6f, .9f, 1.5f, .025f, true);
                Solid(col, "Park railing", c + Vector3.up * .75f, new Vector3(.45f, 1.5f, len), rot);
            }
            float zs = -L.StreetFront - .25f, xs = L.BlvdFront + .25f;
            // East of the corner entrance the wall breaks for PARTY PL's back entrance and the way past it (x 58.4..63.65).
            Edge(new Vector3(18f, 0, zs), new Vector3(44f, 0, zs)); Edge(new Vector3(48f, 0, zs), new Vector3(58.4f, 0, zs)); Edge(new Vector3(63.65f, 0, zs), new Vector3(L.Fence, 0, zs));
            Edge(new Vector3(xs, 0, -22f), new Vector3(xs, 0, -40f)); Edge(new Vector3(xs, 0, -44f), new Vector3(xs, 0, -62f)); Edge(new Vector3(xs, 0, -66f), new Vector3(xs, 0, -L.Fence));
            Merged(root, "Park wall", Mat("ParkStone", new Color(.55f, .53f, .5f), .2f, 0, limestone.GetTexture("_BaseMap")), wall);
            Merged(root, "Park railings", iron, rail);
            var wallSnow = new Mb(1f);
            wallSnow.Span(new Vector3(18f, .6f, zs - .25f), new Vector3(44f, .66f, zs + .25f)); wallSnow.Span(new Vector3(48f, .6f, zs - .25f), new Vector3(58.4f, .66f, zs + .25f)); wallSnow.Span(new Vector3(63.65f, .6f, zs - .25f), new Vector3(L.Fence, .66f, zs + .25f));
            wallSnow.Span(new Vector3(xs - .25f, .6f, -40f), new Vector3(xs + .25f, .66f, -22f)); wallSnow.Span(new Vector3(xs - .25f, .6f, -62f), new Vector3(xs + .25f, .66f, -44f));
            Merged(snowRoot, "Park wall snow", snow, wallSnow, false);
            // The corner plaza and the paths, shovelled.
            var paths = new Mb(2f);
            paths.Span(new Vector3(L.BlvdFront, .14f, -22f), new Vector3(24f, .16f, -L.StreetFront));
            void Path(Vector3 a, Vector3 b, float w = 2.4f)
            {
                var d = b - a; paths.Box((a + b) * .5f + Vector3.up * .15f, new Vector3(w, .02f, d.magnitude + w), Quaternion.LookRotation(d.normalized));
            }
            Path(new Vector3(22f, 0, -20f), new Vector3(29f, 0, -31f)); Path(new Vector3(46f, 0, -10f), new Vector3(46f, 0, -30.5f));
            Path(new Vector3(28.5f, 0, -30.5f), new Vector3(54f, 0, -30.5f)); Path(new Vector3(28.5f, 0, -30.5f), new Vector3(28.5f, 0, -48f));
            Path(new Vector3(28.5f, 0, -48f), new Vector3(56f, 0, -48f)); Path(new Vector3(54f, 0, -30.5f), new Vector3(54f, 0, -48f));
            Path(new Vector3(12f, 0, -42f), new Vector3(28.5f, 0, -42f)); Path(new Vector3(54f, 0, -48f), new Vector3(58f, 0, -55f));
            Path(new Vector3(54f, 0, -30.5f), new Vector3(60f, 0, -24f)); Path(new Vector3(12f, 0, -64f), new Vector3(52f, 0, -64f));
            Merged(root, "Park paths", snowPacked, paths, false);

            Rink(root, col);
            SkateHut(root, col);
            ChristmasTree(root, col, new Vector3(41f, .14f, -25.5f), 9.5f);
            Statue(root, col, new Vector3(19f, .16f, -16.5f));
            Playground(root, col);
            Bandstand(root, col, new Vector3(58f, .14f, -60f));
            SleddingHill(root);
            // Trees: bare ones along the paths, a few spruces; hedges and snowmen to hide behind.
            foreach (var at in new[] { new Vector3(16f, 0, -28f), new Vector3(20f, 0, -36f), new Vector3(24f, 0, -50f), new Vector3(36f, 0, -54f), new Vector3(44f, 0, -56f), new Vector3(50f, 0, -20f),
                                       new Vector3(34f, 0, -18f), new Vector3(26f, 0, -24f), new Vector3(64f, 0, -36f), new Vector3(68f, 0, -46f), new Vector3(66f, 0, -12.5f), new Vector3(15f, 0, -55f) })
                BareTree(root, at + Vector3.up * .14f, Rand(6f, 8.5f));
            foreach (var at in new[] { new Vector3(62f, 0, -42f), new Vector3(20f, 0, -45f), new Vector3(48f, 0, -58f), new Vector3(68f, 0, -66f), new Vector3(36f, 0, -13.5f) })
                kit.Spawn("DHB_Tree_Spruce", root, at + Vector3.up * .14f, Quaternion.Euler(0, Rand(0, 360), 0), Vector3.one * Rand(.9f, 1.2f), null, null, true);
            foreach (var (a, b) in new[] { (new Vector3(32f, 0, -14f), new Vector3(42f, 0, -14f)), (new Vector3(14f, 0, -32f), new Vector3(14f, 0, -38f)), (new Vector3(60f, 0, -32f), new Vector3(60f, 0, -46f)), (new Vector3(32f, 0, -52f), new Vector3(42f, 0, -52f)) })
                Hedge(root, col, a, b);
            foreach (var at in new[] { new Vector3(24f, 0, -27f), new Vector3(57f, 0, -51f), new Vector3(34f, 0, -58f), new Vector3(66f, 0, -30f) })
                Snowman(root, col, at + Vector3.up * .14f);
            foreach (var (at, yaw) in new[] { (new Vector3(23f, 0, -13f), 180f), (new Vector3(31f, 0, -29f), 0f), (new Vector3(40f, 0, -49.5f), 180f), (new Vector3(52f, 0, -29f), 0f), (new Vector3(14f, 0, -46f), 90f) })
            {
                Flintprop("street-bench", root, at + Vector3.up * .14f, yaw, 1f, true);
                var s = new Mb(1f); s.Span(at + new Vector3(-.8f, .6f, -.25f), at + new Vector3(.8f, .66f, .25f)); Merged(snowRoot, "Bench snow", snow, s, false);
            }
            foreach (var at in new[] { new Vector3(22f, 0, -21f), new Vector3(46f, 0, -21f), new Vector3(28.5f, 0, -45f), new Vector3(54f, 0, -45f), new Vector3(56f, 0, -64f), new Vector3(26f, 0, -64f) })
                ParkLamp(root, at + Vector3.up * .14f);
            Flintprop("trash-can", root, new Vector3(25f, .14f, -16f), 0); Flintprop("trash-can", root, new Vector3(47.4f, .14f, -30f), 0);
            YardMarker(new Vector3(36f, .16f, -21f)); YardMarker(new Vector3(62f, .16f, -40f)); YardMarker(new Vector3(30f, .16f, -60f));
            Pickup("Park_Medkit", PickupItemType.Medkit, new Vector3(55f, 1.2f, -38.5f));
            Pickup("Park_Bat", PickupItemType.BaseballBat, new Vector3(62.5f, .9f, -22f));
            foreach (var (name, at) in new[] { ("Park_corner", new Vector3(16f, .2f, -14f)), ("Park_rink", new Vector3(29f, .2f, -39f)), ("Park_east", new Vector3(66f, .2f, -40f)), ("Park_south", new Vector3(40f, .2f, -66f)), ("Park_bandstand", new Vector3(58f, .2f, -54f)) })
                Marker(name, at);
            log.Add("Park built");
        }

        static void Rink(Transform root, Transform col)
        {
            var r = L.Rink;
            Block(root, "The rink", new Vector3(r.Centre.x, .16f, r.Centre.z), new Vector3(r.Size.x, .04f, r.Size.z), ice, true, 6f);
            var boards = new Mb(1f); var caps = new Mb(1f);
            void Board(Vector3 a, Vector3 b)
            {
                var c = (a + b) * .5f; var len = (b - a).magnitude; var rot = Quaternion.LookRotation((b - a).normalized);
                boards.Box(c + Vector3.up * .67f, new Vector3(.12f, 1.05f, len), rot);
                caps.Box(c + Vector3.up * 1.22f, new Vector3(.2f, .06f, len), rot);
                Solid(col, "Rink boards", c + Vector3.up * .67f, new Vector3(.12f, 1.05f, len), rot);
            }
            Board(new Vector3(r.minX, 0, r.minZ), new Vector3(r.maxX, 0, r.minZ)); Board(new Vector3(r.minX, 0, r.maxZ), new Vector3(r.maxX, 0, r.maxZ));
            Board(new Vector3(r.minX, 0, r.minZ), new Vector3(r.minX, 0, -40f)); Board(new Vector3(r.minX, 0, -38f), new Vector3(r.minX, 0, r.maxZ));
            Board(new Vector3(r.maxX, 0, r.minZ), new Vector3(r.maxX, 0, -40f)); Board(new Vector3(r.maxX, 0, -38f), new Vector3(r.maxX, 0, r.maxZ));
            Merged(root, "Rink boards", white, boards);
            Merged(root, "Rink caps", Mat("RinkBlue", new Color(.1f, .25f, .7f), .4f), caps);
            var rinkSnow = new Mb(1f);
            rinkSnow.Span(new Vector3(r.minX + .1f, .18f, r.minZ + .1f), new Vector3(r.maxX - .1f, .26f, r.minZ + .9f));
            rinkSnow.Span(new Vector3(r.minX + .1f, .18f, r.maxZ - .9f), new Vector3(r.maxX - .1f, .26f, r.maxZ - .1f));
            Merged(snowRoot, "Rink edge snow", snowDirty, rinkSnow, false);
            foreach (var at in new[] { new Vector3(r.minX - 1f, .14f, r.minZ - 1f), new Vector3(r.maxX + 1f, .14f, r.minZ - 1f), new Vector3(r.minX - 1f, .14f, r.maxZ + 1f), new Vector3(r.maxX + 1f, .14f, r.maxZ + 1f) })
            {
                var pole = new Mb(1f); pole.Cylinder(at, .12f, 8f, 8); pole.Span(at + new Vector3(-.5f, 7.8f, -.2f), at + new Vector3(.5f, 8.2f, .2f));
                Merged(root, "Rink light pole", steel, pole);
                Solid(col, "Rink light pole", at + Vector3.up * 4f, new Vector3(.25f, 8f, .25f));
                var toward = (new Vector3(r.Centre.x, 0, r.Centre.z) - at); toward.y = 0;
                SpotLight(root, "Rink floodlight", at + Vector3.up * 7.9f, Quaternion.LookRotation(toward.normalized + Vector3.down * .9f).eulerAngles, new Color(.92f, .95f, 1f), 7f, 26f, 70f, at.x < r.Centre.x && at.z < r.Centre.z);
            }
            Marker("Rink_ice", new Vector3(r.Centre.x, .22f, r.Centre.z));
        }

        static void SkateHut(Transform root, Transform col)
        {
            float x0 = 53.5f, x1 = 57.5f, z0 = -42f, z1 = -35f, h = 3f;
            var shell = new Mb(1f);
            shell.Span(new Vector3(x1 - .2f, .14f, z0), new Vector3(x1, h, z1));
            shell.Span(new Vector3(x0, .14f, z0), new Vector3(x1, h, z0 + .2f)); shell.Span(new Vector3(x0, .14f, z1 - .2f), new Vector3(x1, h, z1));
            shell.Span(new Vector3(x0, .14f, z0), new Vector3(x0 + .2f, 1.1f, -39.6f)); shell.Span(new Vector3(x0, .14f, -37.4f), new Vector3(x0 + .2f, 1.1f, z1));
            shell.Span(new Vector3(x0, 2.3f, z0), new Vector3(x0 + .2f, h, z1));
            shell.Span(new Vector3(x0 - .3f, h, z0 - .3f), new Vector3(x1 + .3f, h + .2f, z1 + .3f));
            Merged(root, "Skate hut", Mat("HutRed", new Color(.5f, .12f, .1f), .3f), shell);
            Solid(col, "Skate hut", new Vector3(x1 - .1f, h * .5f, (z0 + z1) * .5f), new Vector3(.2f, h, z1 - z0));
            Solid(col, "Skate hut", new Vector3((x0 + x1) * .5f, h * .5f, z0 + .1f), new Vector3(x1 - x0, h, .2f));
            Solid(col, "Skate hut", new Vector3((x0 + x1) * .5f, h * .5f, z1 - .1f), new Vector3(x1 - x0, h, .2f));
            Solid(col, "Skate hut counter", new Vector3(x0 + .1f, .6f, (z0 + -39.6f) * .5f), new Vector3(.2f, 1f, -39.6f - z0));
            Solid(col, "Skate hut counter", new Vector3(x0 + .1f, .6f, (-37.4f + z1) * .5f), new Vector3(.2f, 1f, z1 - -37.4f));
            Solid(col, "Skate hut roof", new Vector3((x0 + x1) * .5f, h + .1f, (z0 + z1) * .5f), new Vector3(x1 - x0 + .6f, .2f, z1 - z0 + .6f));
            Block(snowRoot, "Hut roof snow", new Vector3((x0 + x1) * .5f, h + .28f, (z0 + z1) * .5f), new Vector3(x1 - x0 + .5f, .14f, z1 - z0 + .5f), snow, false, 2f, 0, false);
            SignText(root, "SKATE RENTAL", new Vector3(x0 - .02f, 2.65f, (z0 + z1) * .5f), 90, .035f, Color.white);
            var racks = new Mb(1f); racks.Span(new Vector3(x1 - .7f, .14f, z0 + .3f), new Vector3(x1 - .25f, 2f, z0 + 2.8f));
            Merged(root, "Skate racks", steel, racks);
            Solid(col, "Skate racks", new Vector3(x1 - .47f, 1f, z0 + 1.55f), new Vector3(.45f, 2f, 2.5f));
            var locker = ExpansionKit.Hide(gameplay, "Skate hut lockers", new Vector3(x1 - .5f, .14f, z1 - 1.4f), 270f, new Vector3(0, .08f, 1.1f), new Vector3(0, .08f, 0), new Vector3(0, 1.1f, .6f), new Vector3(1.4f, 2.1f, 1f));
            var lb = new Mb(1f); lb.Span(locker.transform.position + new Vector3(-.3f, 0, -.65f), locker.transform.position + new Vector3(.3f, 2f, .65f));
            Merged(root, "Lockers", Mat("LockerGreen", new Color(.25f, .35f, .3f), .4f, .5f), lb);
            var lcol = locker.gameObject.AddComponent<BoxCollider>(); lcol.center = new Vector3(0, 1f, 0); lcol.size = new Vector3(1.3f, 2f, .6f);
            Marker("LockerExit_" + locker.name, locker.entryPoint.position);
            PointLight(root, "Skate hut light source", new Vector3(x0 - .6f, 2.5f, -38.5f), new Color(1f, .8f, .55f), 1.6f, 6f);
            PointLight(root, "Skate hut bulb", new Vector3((x0 + x1) * .5f, 2.6f, -38.5f), new Color(1f, .82f, .6f), 1.4f, 5f);
            InteriorMarker(new Vector3(55f, .16f, -40f));
        }

        static void ChristmasTree(Transform root, Transform col, Vector3 foot, float height)
        {
            var green_ = new Mb(1f); var bulbs = new Mb(1f); var bulbs2 = new Mb(1f); var trunk = new Mb(1f);
            trunk.Cylinder(foot, .35f, 1.2f, 10);
            int tiers = 7;
            for (int t = 0; t < tiers; t++)
            {
                float y0 = 1f + t * (height - 1.5f) / tiers, r = Mathf.Lerp(3.2f, .45f, t / (float)(tiers - 1));
                green_.Blob(foot + Vector3.up * (y0 + .55f), new Vector3(r, .95f, r), 5, 12);
                for (int i = 0; i < 14 - t; i++)
                {
                    float a = i / (14f - t) * Mathf.PI * 2f + t * .7f;
                    var b = foot + new Vector3(Mathf.Cos(a) * r * .92f, y0 + .3f + (i % 2) * .4f, Mathf.Sin(a) * r * .92f);
                    (i % 3 == 0 ? bulbs2 : bulbs).Blob(b, Vector3.one * .12f, 3, 6);
                }
            }
            Merged(root, "Christmas tree", Mat("SpruceGreen", new Color(.06f, .2f, .1f), .15f), green_);
            Merged(root, "Tree lights (gold)", warmWindow, bulbs, false);
            Merged(root, "Tree lights (red)", Mat("TreeRed", new Color(1f, .15f, .15f), .6f, 0, null, null, new Color(4f, .4f, .4f)), bulbs2, false);
            Merged(root, "Tree trunk", darkWood, trunk);
            var star = new Mb(1f); star.Blob(foot + Vector3.up * (height + .4f), new Vector3(.45f, .45f, .12f), 3, 6);
            Merged(root, "Star", Mat("StarGold", new Color(1f, .85f, .4f), .8f, .8f, null, null, new Color(5f, 4f, 1.5f)), star, false);
            Solid(col, "Christmas tree", foot + Vector3.up * 2f, new Vector3(3.6f, 4f, 3.6f));
            PointLight(root, "Christmas tree glow", foot + Vector3.up * 4f, new Color(1f, .75f, .45f), 3.2f, 14f);
            PointLight(root, "Christmas tree star", foot + Vector3.up * (height + .4f), new Color(1f, .85f, .5f), 2f, 8f);
        }

        // "The Bad Boy of Harlem": a bronze in a long coat raising a bottle, on a granite plinth (the statue stash).
        static void Statue(Transform root, Transform col, Vector3 foot)
        {
            var plinth = new Mb(1f); var bronze = new Mb(1f);
            plinth.Span(foot + new Vector3(-1.1f, 0, -1.1f), foot + new Vector3(1.1f, 1.6f, 1.1f));
            plinth.Span(foot + new Vector3(-1.3f, 0, -1.3f), foot + new Vector3(1.3f, .4f, 1.3f));
            var b = foot + Vector3.up * 1.6f;
            bronze.Box(b + new Vector3(-.2f, .5f, 0), new Vector3(.22f, 1f, .26f)); bronze.Box(b + new Vector3(.2f, .5f, 0), new Vector3(.22f, 1f, .26f));
            bronze.Box(b + new Vector3(0, 1.45f, 0), new Vector3(.8f, 1.1f, .42f));
            bronze.Box(b + new Vector3(0, .95f, 0), new Vector3(.86f, .6f, .46f));
            bronze.Blob(b + new Vector3(0, 2.25f, 0), new Vector3(.2f, .25f, .22f));
            bronze.Box(b + new Vector3(0, 2.32f, .1f), new Vector3(.36f, .07f, .2f));
            bronze.Box(b + new Vector3(-.5f, 1.6f, 0), new Vector3(.16f, .85f, .18f), Quaternion.Euler(0, 0, -12));
            bronze.Box(b + new Vector3(.52f, 2.15f, 0), new Vector3(.16f, .8f, .18f), Quaternion.Euler(0, 0, 25));
            bronze.Cylinder(b + new Vector3(.68f, 2.55f, 0), .06f, .38f, 8);
            Merged(root, "Statue plinth", Mat("Granite", new Color(.3f, .3f, .32f), .5f), plinth);
            Merged(root, "Statue", Mat("Bronze", new Color(.35f, .25f, .15f), .55f, .8f), bronze);
            var snowCap = new Mb(1f); snowCap.Span(foot + new Vector3(-1.05f, 1.6f, -1.05f), foot + new Vector3(1.05f, 1.68f, 1.05f)); snowCap.Blob(b + new Vector3(0, 2.4f, 0), new Vector3(.22f, .06f, .18f));
            Merged(snowRoot, "Statue snow", snow, snowCap, false);
            Solid(col, "Statue", foot + Vector3.up * 1.5f, new Vector3(2.2f, 3f, 2.2f));
            SignText(root, "THE BAD BOY\nOF HARLEM", foot + new Vector3(0, 1f, -1.12f), 0, .03f, new Color(.85f, .75f, .5f));
            SpotLight(root, "Statue uplight", foot + new Vector3(0, .3f, -3f), new Vector3(-55, 0, 0), new Color(1f, .85f, .6f), 4f, 9f, 40f);
        }

        static void Playground(Transform root, Transform col)
        {
            var steelMb = new Mb(1f); var red = new Mb(1f); var snowy = new Mb(1f);
            var o = new Vector3(56f, .14f, -28f);
            // Swings frame, slide, a climbing frame; snow on the top bars.
            foreach (float x in new[] { 0f, 4f })
            {
                steelMb.Box(o + new Vector3(x, 1.2f, -.8f), new Vector3(.08f, 2.5f, .08f), Quaternion.Euler(18, 0, 0));
                steelMb.Box(o + new Vector3(x, 1.2f, .8f), new Vector3(.08f, 2.5f, .08f), Quaternion.Euler(-18, 0, 0));
            }
            steelMb.Box(o + new Vector3(2f, 2.4f, 0), new Vector3(4.1f, .1f, .1f));
            snowy.Box(o + new Vector3(2f, 2.47f, 0), new Vector3(4f, .05f, .12f));
            foreach (float x in new[] { 1.2f, 2.8f }) { steelMb.Box(o + new Vector3(x - .25f, 1.6f, 0), new Vector3(.02f, 1.5f, .02f)); steelMb.Box(o + new Vector3(x + .25f, 1.6f, 0), new Vector3(.02f, 1.5f, .02f)); red.Box(o + new Vector3(x, .8f, 0), new Vector3(.6f, .05f, .25f)); }
            Solid(col, "Swings", o + new Vector3(2f, 1.2f, 0), new Vector3(4.4f, 2.4f, 1.8f));
            var s = o + new Vector3(8f, 0, 2f);
            steelMb.Span(s + new Vector3(-.6f, 0, -.6f), s + new Vector3(.6f, 1.6f, .6f));
            red.Box(s + new Vector3(0, .85f, 1.8f), new Vector3(.8f, .06f, 3.2f), Quaternion.Euler(28, 0, 0));
            snowy.Span(s + new Vector3(-.55f, 1.6f, -.55f), s + new Vector3(.55f, 1.68f, .55f));
            Solid(col, "Slide", s + new Vector3(0, .8f, 1f), new Vector3(1.4f, 1.6f, 3.2f));
            var dome = o + new Vector3(4f, 0, 8f);
            for (int i = 0; i < 8; i++) { float a = i / 8f * 360f; steelMb.Box(dome + Quaternion.Euler(0, a, 0) * new Vector3(0, 1f, 1.4f), new Vector3(.05f, 2.2f, .05f), Quaternion.Euler(0, a, 0) * Quaternion.Euler(-30, 0, 0)); }
            snowy.Blob(dome + Vector3.up * 1.95f, new Vector3(.5f, .12f, .5f), 3, 8);
            Solid(col, "Climbing dome", dome + Vector3.up * 1f, new Vector3(3f, 2f, 3f));
            Merged(root, "Playground steel", Mat("PlaygroundYellow", new Color(.9f, .7f, .1f), .4f, .3f), steelMb);
            Merged(root, "Playground red", Mat("PlaygroundRed", new Color(.75f, .12f, .1f), .4f), red);
            Merged(snowRoot, "Playground snow", snow, snowy, false);
        }

        static void Bandstand(Transform root, Transform col, Vector3 centre)
        {
            const float platform = .46f, half = 4f;
            var deck = new Mb(1f); var cols = new Mb(1f); var roof = new Mb(1f);
            deck.Span(centre + new Vector3(-half, 0, -half), centre + new Vector3(half, platform, half));
            Solid(col, "Bandstand deck", centre + Vector3.up * platform * .5f, new Vector3(half * 2, platform, half * 2));
            var steps = new Mb(1f);
            Flight(steps, col, centre + new Vector3(0, 0, half + .76f), Vector3.back, 2.4f, platform, 3, .38f);
            for (int i = 0; i < 8; i++)
            {
                var c = centre + new Vector3((i % 3 - 1) * (half - .3f), 0, (i / 3 - 1) * (half - .3f));
                if (i == 4) c = centre + new Vector3(half - .3f, 0, half - .3f);
                if (i == 7) c = centre + new Vector3(-(half - .3f), 0, half - .3f);
                cols.Cylinder(c + Vector3.up * platform, .12f, 3.2f, 10);
                Solid(col, "Bandstand column", c + Vector3.up * (platform + 1.6f), new Vector3(.24f, 3.2f, .24f));
            }
            // A low balustrade round the deck except the step side.
            Railing(cols, centre + new Vector3(-half, platform, -half), centre + new Vector3(half, platform, -half), .85f, 1f, .04f, true);
            Railing(cols, centre + new Vector3(-half, platform, -half), centre + new Vector3(-half, platform, half), .85f, 1f, .04f, true);
            Railing(cols, centre + new Vector3(half, platform, -half), centre + new Vector3(half, platform, half), .85f, 1f, .04f, true);
            Solid(col, "Bandstand rail", centre + new Vector3(0, platform + .45f, -half), new Vector3(half * 2, .9f, .1f));
            Solid(col, "Bandstand rail", centre + new Vector3(-half, platform + .45f, 0), new Vector3(.1f, .9f, half * 2));
            Solid(col, "Bandstand rail", centre + new Vector3(half, platform + .45f, 0), new Vector3(.1f, .9f, half * 2));
            roof.Span(centre + new Vector3(-half - .4f, platform + 3.2f, -half - .4f), centre + new Vector3(half + .4f, platform + 3.45f, half + .4f));
            roof.Blob(centre + Vector3.up * (platform + 3.45f), new Vector3(half + .2f, 1.4f, half + .2f), 4, 4);
            Merged(root, "Bandstand deck", Pbr("BandstandWood", "WoodFloor054", new Color(.6f, .5f, .4f), .3f), deck);
            Merged(root, "Bandstand steps", Pbr("BandstandWood", "WoodFloor054", new Color(.6f, .5f, .4f), .3f), steps);
            Merged(root, "Bandstand columns", white, cols);
            Merged(root, "Bandstand roof", Mat("BandstandRoof", new Color(.18f, .3f, .22f), .3f, .2f), roof);
            var cap = new Mb(1f); cap.Blob(centre + Vector3.up * (platform + 4.1f), new Vector3(half * .75f, .7f, half * .75f), 4, 4);
            Merged(snowRoot, "Bandstand snow", snow, cap, false);
            PointLight(root, "Bandstand light source", centre + Vector3.up * (platform + 3f), new Color(1f, .8f, .55f), 2f, 9f, true);
        }

        // A smooth mound in the park's south-west corner (sight-line cover, sleds left on it).
        static void SleddingHill(Transform root)
        {
            const int n = 28; float x0 = 14f, z0 = -71f, sx = 18f, sz = 18f;
            var v = new Vector3[(n + 1) * (n + 1)]; var uv = new Vector2[v.Length]; var tris = new List<int>();
            for (int j = 0; j <= n; j++) for (int i = 0; i <= n; i++)
            {
                float u = i / (float)n, w = j / (float)n;
                float px = x0 + u * sx, pz = z0 + w * sz;
                float d = new Vector2((u - .5f) * 2f, (w - .5f) * 2f).magnitude;
                float h = Mathf.Max(0f, 1f - d); h = h * h * (3f - 2f * h) * 2.6f + .06f;
                v[j * (n + 1) + i] = new Vector3(px, h, pz); uv[j * (n + 1) + i] = new Vector2(px / 3f, pz / 3f);
            }
            for (int j = 0; j < n; j++) for (int i = 0; i < n; i++)
            {
                int a = j * (n + 1) + i, b = a + 1, c = a + n + 1, d = c + 1;
                tris.AddRange(new[] { a, c, b, b, c, d });
            }
            var mesh = new Mesh { name = "WP_SleddingHill" }; mesh.vertices = v; mesh.uv = uv; mesh.triangles = tris.ToArray(); mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
            mesh = SaveMesh(mesh, "WP_SleddingHill");
            var go = new GameObject("Sledding hill"); go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh; go.AddComponent<MeshRenderer>().sharedMaterial = snow; go.AddComponent<MeshCollider>().sharedMesh = mesh; go.isStatic = true;
            var sleds = new Mb(1f);
            sleds.Box(new Vector3(21f, 1.5f, -60f), new Vector3(.5f, .08f, 1.1f), Quaternion.Euler(-18, 30, 0));
            sleds.Box(new Vector3(26.5f, 1.1f, -66f), new Vector3(.5f, .08f, 1.1f), Quaternion.Euler(12, 110, 0));
            Merged(root, "Sleds", Mat("SledRed", new Color(.8f, .1f, .08f), .5f), sleds);
            Marker("Hill_top", new Vector3(23f, 2.75f, -62f));
        }

        static void Hedge(Transform root, Transform col, Vector3 a, Vector3 b)
        {
            var d = b - a; var rot = Quaternion.LookRotation(d.normalized); float len = d.magnitude;
            var mb = new Mb(1f); mb.Box((a + b) * .5f + Vector3.up * .74f, new Vector3(.9f, 1.2f, len), rot);
            var s = new Mb(1f); s.Box((a + b) * .5f + Vector3.up * 1.36f, new Vector3(.95f, .1f, len + .05f), rot);
            Merged(root, "Hedge", Mat("Boxwood", new Color(.12f, .22f, .12f), .15f), mb);
            Merged(snowRoot, "Hedge snow", snow, s, false);
            Solid(col, "Hedge", (a + b) * .5f + Vector3.up * .74f, new Vector3(.9f, 1.2f, len), rot);
        }

        static void Snowman(Transform root, Transform col, Vector3 foot)
        {
            var body = new Mb(1f); var dark = new Mb(1f); var carrot = new Mb(1f);
            body.Blob(foot + Vector3.up * .45f, Vector3.one * .5f, 6, 10); body.Blob(foot + Vector3.up * 1.15f, Vector3.one * .36f, 6, 10); body.Blob(foot + Vector3.up * 1.62f, Vector3.one * .24f, 6, 10);
            dark.Cylinder(foot + Vector3.up * 1.82f, .26f, .04f, 12); dark.Cylinder(foot + Vector3.up * 1.84f, .17f, .32f, 12);
            for (int i = 0; i < 3; i++) dark.Blob(foot + new Vector3(0, 1f + i * .14f, -.34f), Vector3.one * .03f, 3, 5);
            carrot.Box(foot + new Vector3(0, 1.62f, -.3f), new Vector3(.05f, .05f, .2f));
            Merged(root, "Snowman", snow, body);
            Merged(root, "Snowman hat and buttons", black, dark);
            Merged(root, "Carrot", Mat("Carrot", new Color(.95f, .45f, .1f), .4f), carrot);
            Solid(col, "Snowman", foot + Vector3.up * .95f, new Vector3(1f, 1.9f, 1f));
        }

        static void ParkLamp(Transform root, Vector3 foot)
        {
            var mb = new Mb(1f); mb.Cylinder(foot, .07f, 3.6f, 8); mb.Span(foot + new Vector3(-.2f, 3.6f, -.2f), foot + new Vector3(.2f, 3.65f, .2f));
            Merged(root, "Park lamp post", iron, mb);
            var glow_ = new Mb(1f); glow_.Blob(foot + Vector3.up * 3.85f, new Vector3(.2f, .26f, .2f), 4, 8);
            Merged(root, "Park lamp globe", warmWindow, glow_, false);
            Solid(root, "Park lamp", foot + Vector3.up * 1.8f, new Vector3(.16f, 3.6f, .16f));
            PointLight(night, "Light source", foot + Vector3.up * 3.85f, new Color(1f, .76f, .45f), 2f, 10f);
        }

        // ---------------------------------------------------------------- the Cage

        static void Cage()
        {
            var root = Group(parkRoot, "The Cage"); var col = Group(root, "Collision");
            var c = L.Cage;
            Block(root, "Cage snow surround", new Vector3((c.minX - 16f + -11.5f) * .5f, .07f, (L.LaneEnd + L.Fence) * .5f), new Vector3(-11.5f - (c.minX - 16f), .14f, L.Fence - L.LaneEnd), snow, true, 3f);
            Block(root, "Court", new Vector3(c.Centre.x, .16f, c.Centre.z), new Vector3(c.Size.x - 1f, .04f, c.Size.z - 1f), Mat("CourtAsphalt", new Color(.25f, .28f, .3f), .65f, 0, asphalt.GetTexture("_BaseMap"), asphalt.GetTexture("_BumpMap")), true, 4f);
            var lines = new Mb(1f);
            lines.Span(new Vector3(c.minX + 1.5f, .181f, c.minZ + 1.5f), new Vector3(c.maxX - 1.5f, .185f, c.minZ + 1.6f)); lines.Span(new Vector3(c.minX + 1.5f, .181f, c.maxZ - 1.6f), new Vector3(c.maxX - 1.5f, .185f, c.maxZ - 1.5f));
            lines.Span(new Vector3(c.Centre.x - .05f, .181f, c.minZ + 1.5f), new Vector3(c.Centre.x + .05f, .185f, c.maxZ - 1.5f));
            Merged(root, "Court lines", white, lines);
            var drifts = new Mb(2f);
            drifts.Blob(new Vector3(c.minX + 2f, .14f, c.Centre.z), new Vector3(1.6f, .5f, 8f), 4, 10); drifts.Blob(new Vector3(c.Centre.x + 6f, .14f, c.maxZ - 1.5f), new Vector3(6f, .45f, 1.2f), 4, 10);
            Merged(snowRoot, "Court drifts", snow, drifts, false);
            // The fence: two tiers of chain link on posts, with a gap from the lane (south) and from the Blvd (east).
            foreach (var (a, b) in new[]
            {
                (new Vector3(c.minX, 0, c.minZ), new Vector3(-36f, 0, c.minZ)), (new Vector3(-32f, 0, c.minZ), new Vector3(c.maxX, 0, c.minZ)),
                (new Vector3(c.minX, 0, c.maxZ), new Vector3(c.maxX, 0, c.maxZ)), (new Vector3(c.minX, 0, c.minZ), new Vector3(c.minX, 0, c.maxZ)),
                (new Vector3(c.maxX, 0, c.minZ), new Vector3(c.maxX, 0, 55f)), (new Vector3(c.maxX, 0, 59f), new Vector3(c.maxX, 0, c.maxZ)),
            })
                ChainFence(root, col, a, b, 3.66f);
            // Hoops at each end.
            foreach (int s in new[] { -1, 1 })
            {
                var at = new Vector3(s < 0 ? c.minX + 1f : c.maxX - 1f, .16f, c.Centre.z);
                var hoop = new Mb(1f); hoop.Cylinder(at, .1f, 3.4f, 8);
                hoop.Span(at + new Vector3(s < 0 ? .1f : -.3f, 2.9f, -.9f), at + new Vector3(s < 0 ? .3f : -.1f, 3.95f, .9f));
                Merged(root, "Hoop", steel, hoop);
                var rim = new Mb(1f); rim.Cylinder(at + new Vector3(-s * .55f, 3.05f, 0), .23f, .03f, 14, false);
                Merged(root, "Rim", Mat("RimOrange", new Color(.95f, .35f, .05f), .5f, .6f), rim);
                Solid(col, "Hoop post", at + Vector3.up * 1.7f, new Vector3(.2f, 3.4f, .2f));
            }
            // Bleachers along the north fence, a burn barrel, the graffiti wall behind.
            var bleach = new Mb(1f);
            for (int i = 0; i < 4; i++) bleach.Span(new Vector3(-28f, .16f + i * .42f, c.maxZ - 1f - (3 - i) * .7f - .7f), new Vector3(-16.8f, .16f + (i + 1) * .42f, c.maxZ - 1f - (3 - i) * .7f));
            Merged(root, "Bleachers", chrome, bleach);
            Solid(col, "Bleachers", new Vector3(-22.4f, .9f, c.maxZ - 2.4f), new Vector3(11.2f, 1.7f, 2.8f));
            var bs = new Mb(1f); for (int i = 0; i < 4; i++) bs.Span(new Vector3(-27.8f, .16f + (i + 1) * .42f, c.maxZ - 1.6f - (3 - i) * .7f), new Vector3(-17f, .2f + (i + 1) * .42f, c.maxZ - 1.1f - (3 - i) * .7f));
            Merged(snowRoot, "Bleacher snow", snow, bs, false);
            var barrel = new Mb(1f); barrel.Cylinder(new Vector3(-44f, .16f, 64f), .3f, .9f, 12);
            Merged(root, "Burn barrel", Mat("BarrelRust", new Color(.4f, .22f, .12f), .3f, .3f), barrel);
            var fire = new Mb(1f); fire.Blob(new Vector3(-44f, 1.05f, 64f), new Vector3(.25f, .3f, .25f), 4, 8);
            Merged(root, "Barrel fire", Mat("BarrelFire", new Color(1f, .5f, .1f), .4f, 0, null, null, new Color(6f, 2f, .4f)), fire, false);
            Solid(col, "Burn barrel", new Vector3(-44f, .6f, 64f), new Vector3(.6f, .9f, .6f));
            PointLight(root, "Barrel fire glow", new Vector3(-44f, 1.4f, 64f), new Color(1f, .5f, .2f), 2.6f, 7f, true);
            Steam(root, new Vector3(-44f, 1.1f, 64f), new Vector3(.4f, .05f, .4f), 5f, 1.6f, .8f);
            var mural = new Mb(8f); mural.Span(new Vector3(c.minX - 6f, 0, L.Fence - 1.2f), new Vector3(c.maxX + 2f, 7f, L.Fence - 1f));
            Merged(root, "Graffiti wall", graffiti, mural);
            foreach (var at in new[] { new Vector3(-48f, .14f, 46f), new Vector3(-20f, .14f, 46f) }) ParkLamp(root, at);
            YardMarker(new Vector3(-26f, .2f, 52f));
            Pickup("Cage_Bat", PickupItemType.BaseballBat, new Vector3(-17.5f, 1.9f, 64.5f));
            Marker("Cage_court", new Vector3(c.Centre.x, .22f, c.Centre.z)); Marker("Cage_gate_south", new Vector3(-34f, .2f, 45f)); Marker("Cage_gate_east", new Vector3(-14f, .2f, 57f));
        }

        static void ChainFence(Transform root, Transform col, Vector3 a, Vector3 b, float height)
        {
            var d = b - a; float len = d.magnitude; if (len < .2f) return;
            var dir = d / len; var rot = Quaternion.LookRotation(Vector3.Cross(dir, Vector3.up));
            int bays = Mathf.Max(1, Mathf.RoundToInt(len / 3f)); float bay = len / bays;
            var posts = new Mb(1f);
            for (int i = 0; i <= bays; i++) posts.Cylinder(a + dir * (i * bay), .05f, height, 8);
            posts.Box((a + b) * .5f + Vector3.up * height, new Vector3(.06f, .06f, len), Quaternion.LookRotation(dir));
            Merged(root, "Fence posts", steel, posts);
            for (int i = 0; i < bays; i++)
            {
                var c = a + dir * ((i + .5f) * bay);
                for (int tier = 0; tier < 2; tier++)
                {
                    var piece = kit.Spawn("DHB_Fence_Chain_Bay_H183", root, c + Vector3.up * (.12f + tier * 1.83f), rot, new Vector3(bay / 3f, 1f, 1f), null, "Chain link bay", false);
                    if (piece) foreach (var t in piece.GetComponentsInChildren<Transform>(true)) t.gameObject.isStatic = true;
                }
            }
            Solid(col, "Chain fence", (a + b) * .5f + Vector3.up * height * .5f, new Vector3(.1f, height, len), Quaternion.LookRotation(dir));
        }

        // ---------------------------------------------------------------- the construction site

        static void Site()
        {
            var root = Group(parkRoot, "Construction site"); var col = Group(root, "Collision");
            var s = L.Site;
            Block(root, "Site ground", new Vector3(s.Centre.x, .07f, s.Centre.z), new Vector3(s.Size.x, .14f, s.Size.z), snowDirty, true, 3f);
            Block(root, "Site lane strip", new Vector3(-37.5f, .07f, (-L.LaneEnd + s.maxZ) * .5f), new Vector3(47f, .14f, -L.LaneEnd - s.maxZ), slush, true, 3f);
            Block(root, "Site east strip", new Vector3((s.maxX + -11.5f) * .5f, .07f, (s.minZ + -L.LaneEnd) * .5f), new Vector3(-11.5f - s.maxX, .14f, -L.LaneEnd - s.minZ), snow, true, 3f);
            // Plywood hoarding: a vehicle gate off the lane (x -30..-24) and a gap to the Blvd strip (z -60..-58).
            var ply = Mat("Hoarding", new Color(.8f, .72f, .55f), .2f);
            void Hoard(Vector3 a, Vector3 b)
            {
                var d = b - a; var len = d.magnitude; var rot = Quaternion.LookRotation(d.normalized);
                var mb = new Mb(2.4f); mb.Box((a + b) * .5f + Vector3.up * 1.22f, new Vector3(.05f, 2.44f, len), rot);
                Merged(root, "Site hoarding", ply, mb);
                Solid(col, "Site hoarding", (a + b) * .5f + Vector3.up * 1.22f, new Vector3(.1f, 2.44f, len), rot);
            }
            Hoard(new Vector3(s.minX, 0, s.maxZ), new Vector3(-30f, 0, s.maxZ)); Hoard(new Vector3(-24f, 0, s.maxZ), new Vector3(s.maxX, 0, s.maxZ));
            Hoard(new Vector3(s.maxX, 0, s.maxZ), new Vector3(s.maxX, 0, -58f)); Hoard(new Vector3(s.maxX, 0, -60f), new Vector3(s.maxX, 0, s.minZ));
            Hoard(new Vector3(s.minX, 0, s.minZ), new Vector3(s.minX, 0, s.maxZ));
            SignText(root, "POST NO BILLS", new Vector3(-40f, 1.6f, s.maxZ + .04f), 180, .05f, Color.black);
            SignText(root, "FUTURE HOME OF\n360 TOWER\nLUXURY CONDOS", new Vector3(-18f, 1.5f, s.maxZ + .04f), 180, .03f, new Color(.1f, .1f, .3f));
            // The frame: columns, a first-floor slab (with a hole) and a scaffold stair up its east side.
            float fx0 = -58f, fx1 = -40f, fz0 = -68f, fz1 = -52f, deck = 4.2f;
            var frameMb = new Mb(1f); var slab = new Mb(2f);
            for (float x = fx0; x <= fx1 + .1f; x += 6f) for (float z = fz0; z <= fz1 + .1f; z += 8f)
            {
                frameMb.Span(new Vector3(x - .2f, .14f, z - .2f), new Vector3(x + .2f, 8.4f, z + .2f));
                Solid(col, "Frame column", new Vector3(x, 4.25f, z), new Vector3(.4f, 8.2f, .4f));
            }
            foreach (var r in Rects(new Rect(fx0 - .3f, fz0 - .3f, fx1 - fx0 + .6f, fz1 - fz0 + .6f), new List<Rect> { new Rect(-50f, -63f, 4f, 5f) }))
            {
                slab.Span(new Vector3(r.x, deck - .25f, r.y), new Vector3(r.xMax, deck, r.yMax));
                Solid(col, "First floor slab", new Vector3(r.center.x, deck - .125f, r.center.y), new Vector3(r.width, .25f, r.height));
            }
            frameMb.Span(new Vector3(fx0 - .3f, 8.2f, fz0 - .3f), new Vector3(fx1 + .3f, 8.5f, fz0 + .1f)); frameMb.Span(new Vector3(fx0 - .3f, 8.2f, fz1 - .1f), new Vector3(fx1 + .3f, 8.5f, fz1 + .3f));
            Merged(root, "Steel frame", Mat("PrimerRed", new Color(.5f, .15f, .1f), .3f, .4f), frameMb);
            Merged(root, "Concrete deck", concrete, slab);
            Block(snowRoot, "Deck snow", new Vector3((fx0 + fx1) * .5f, deck + .05f, (fz0 + fz1) * .5f + 3f), new Vector3(fx1 - fx0 - 2f, .1f, 6f), snow, false, 3f, 0, false);
            var guard = new Mb(1f);
            Railing(guard, new Vector3(fx0 - .3f, deck, fz0 - .3f), new Vector3(fx1 + .3f, deck, fz0 - .3f), 1.05f, 2f, .04f, false);
            Railing(guard, new Vector3(fx0 - .3f, deck, fz1 + .3f), new Vector3(fx1 - 2.6f, deck, fz1 + .3f), 1.05f, 2f, .04f, false);
            Railing(guard, new Vector3(fx0 - .3f, deck, fz0 - .3f), new Vector3(fx0 - .3f, deck, fz1 + .3f), 1.05f, 2f, .04f, false);
            Merged(root, "Guard rails", Mat("SafetyYellow", new Color(.95f, .75f, .1f), .4f), guard);
            Solid(col, "Guard rail", new Vector3((fx0 + fx1) * .5f, deck + .55f, fz0 - .3f), new Vector3(fx1 - fx0 + .6f, 1.1f, .08f));
            Solid(col, "Guard rail", new Vector3((fx0 + fx1 - 2.9f) * .5f, deck + .55f, fz1 + .3f), new Vector3(fx1 - fx0 - 2.3f, 1.1f, .08f));
            Solid(col, "Guard rail", new Vector3(fx0 - .3f, deck + .55f, (fz0 + fz1) * .5f), new Vector3(.08f, 1.1f, fz1 - fz0 + .6f));
            // Scaffold stair: from the ground at x -36 up to the deck's east edge.
            var scaffold = new Mb(1f); var stairsMb = new Mb(1f);
            Flight(stairsMb, col, new Vector3(-37.2f + 7.82f, .14f, -57f), Vector3.left, 1.3f, deck - .14f, 24, .34f);
            stairsMb.Span(new Vector3(-40.3f, deck - .1f, -57.7f), new Vector3(-37.2f, deck, -56.3f));
            Solid(col, "Scaffold landing", new Vector3(-38.75f, deck - .05f, -57f), new Vector3(3.1f, .1f, 1.4f));
            for (float x = -37f; x < -29f; x += 2f) { scaffold.Span(new Vector3(x - .04f, .14f, -57.75f), new Vector3(x + .04f, deck + 1.1f, -57.67f)); scaffold.Span(new Vector3(x - .04f, .14f, -56.33f), new Vector3(x + .04f, deck + 1.1f, -56.25f)); }
            Merged(root, "Scaffold", steel, scaffold);
            Merged(root, "Scaffold stair", grate, stairsMb);
            // Containers, the site trailer, porta-johns, pallets, the light towers.
            var containers = new[] { (new Vector3(-30f, .14f, -66.5f), 0f, Mat("ContainerBlue", new Color(.1f, .2f, .45f), .35f, .3f)), (new Vector3(-21f, .14f, -66.5f), 0f, Mat("ContainerRust", new Color(.5f, .2f, .1f), .35f, .3f)),
                                     (new Vector3(-17f, .14f, -59f), 90f, Mat("ContainerGreen", new Color(.1f, .35f, .2f), .35f, .3f)), (new Vector3(-21f, 2.73f, -66.5f), 0f, Mat("ContainerBlue", new Color(.1f, .2f, .45f), .35f, .3f)) };
            foreach (var (at, yaw, mat) in containers)
            {
                var mb = new Mb(2f); var size = new Vector3(6.06f, 2.59f, 2.44f);
                mb.Box(at + Vector3.up * size.y * .5f, yaw == 0 ? size : new Vector3(size.z, size.y, size.x));
                Merged(root, "Shipping container", mat, mb);
                Solid(col, "Shipping container", at + Vector3.up * size.y * .5f, yaw == 0 ? size : new Vector3(size.z, size.y, size.x));
                var top = new Mb(1f); top.Box(at + Vector3.up * (size.y + .05f), yaw == 0 ? new Vector3(6f, .08f, 2.4f) : new Vector3(2.4f, .08f, 6f));
                Merged(snowRoot, "Container snow", snow, top, false);
            }
            SiteTrailer(root, col);
            foreach (float x in new[] { -18.2f, -16.8f }) PortaJohn(root, col, new Vector3(x, .14f, -50f));
            foreach (var at in new[] { new Vector3(-36f, .14f, -66f), new Vector3(-26f, .14f, -51f) })
            {
                var pallet = new Mb(1f); pallet.Span(at, at + new Vector3(1.2f, .15f, 1f)); pallet.Span(at + new Vector3(.05f, .15f, .05f), at + new Vector3(1.15f, 1f, .95f));
                Merged(root, "Cinder blocks", concrete, pallet);
                Solid(col, "Pallet", at + new Vector3(.6f, .5f, .5f), new Vector3(1.2f, 1f, 1f));
            }
            Flintprop("modular_pipes", root, new Vector3(-46f, .14f, -50f), 90, 1f, true);
            Flintprop("portable_generator", root, new Vector3(-33f, .14f, -55f), 30, 1f, true, Mat("GeneratorRed", new Color(.6f, .1f, .08f), .4f, .3f));
            Flintprop("dumpster", root, new Vector3(-58f, .14f, -49.5f), 0);
            foreach (var at in new[] { new Vector3(-56f, .14f, -50f), new Vector3(-16f, .14f, -68f) })
            {
                var tower = new Mb(1f); tower.Span(at + new Vector3(-.6f, 0, -.6f), at + new Vector3(.6f, 1.2f, .6f)); tower.Cylinder(at + Vector3.up * 1.2f, .08f, 5.5f, 8); tower.Span(at + new Vector3(-.7f, 6.6f, -.15f), at + new Vector3(.7f, 7.1f, .15f));
                Merged(root, "Light tower", Mat("SafetyYellow", new Color(.95f, .75f, .1f), .4f), tower);
                Solid(col, "Light tower", at + Vector3.up * .6f, new Vector3(1.2f, 1.2f, 1.2f));
                var toward = new Vector3(s.Centre.x, 0, s.Centre.z) - at; toward.y = 0;
                SpotLight(root, "Site floodlight", at + Vector3.up * 6.8f, Quaternion.LookRotation(toward.normalized + Vector3.down * .7f).eulerAngles, new Color(1f, .95f, .85f), 6f, 28f, 75f, at.x < -30f);
            }
            YardMarker(new Vector3(-46f, .2f, -58f)); YardMarker(new Vector3(-50f, deck + .08f, -55f));
            Pickup("Site_Bat", PickupItemType.BaseballBat, new Vector3(-36f, 1.2f, -65.5f));
            foreach (var (name, at) in new[] { ("Site_gate", new Vector3(-27f, .2f, -48f)), ("Site_deck", new Vector3(-45f, deck + .05f, -56f)), ("Site_containers", new Vector3(-25.5f, .2f, -63f)), ("Site_under_deck", new Vector3(-49f, .2f, -61f)) })
                Marker(name, at);
            log.Add("Site built");
        }

        // The site office trailer: the signing table stands outside it, the arsenal cache and a stash inside.
        static void SiteTrailer(Transform root, Transform col)
        {
            float x0 = -31f, x1 = -21f, z0 = -62.5f, z1 = -58.5f, floor = .38f, h = 3f;
            var shell = new Mb(2f);
            shell.Span(new Vector3(x0, floor - .3f, z0), new Vector3(x1, floor, z1));
            shell.Span(new Vector3(x0, floor, z0), new Vector3(x1, h, z0 + .12f));
            shell.Span(new Vector3(x0, floor, z0), new Vector3(x0 + .12f, h, z1)); shell.Span(new Vector3(x1 - .12f, floor, z0), new Vector3(x1, h, z1));
            shell.Span(new Vector3(x0, floor, z1 - .12f), new Vector3(-25.6f, h, z1)); shell.Span(new Vector3(-24.2f, floor, z1 - .12f), new Vector3(x1, h, z1));
            shell.Span(new Vector3(-25.6f, 2.4f, z1 - .12f), new Vector3(-24.2f, h, z1));
            shell.Span(new Vector3(x0 - .1f, h, z0 - .1f), new Vector3(x1 + .1f, h + .12f, z1 + .1f));
            Merged(root, "Site trailer", Mat("TrailerWhite", new Color(.85f, .85f, .82f), .3f, .2f), shell);
            Solid(col, "Trailer floor", new Vector3((x0 + x1) * .5f, floor - .15f, (z0 + z1) * .5f), new Vector3(x1 - x0, .3f, z1 - z0));
            Solid(col, "Trailer wall", new Vector3((x0 + x1) * .5f, (floor + h) * .5f, z0 + .06f), new Vector3(x1 - x0, h - floor, .12f));
            Solid(col, "Trailer wall", new Vector3(x0 + .06f, (floor + h) * .5f, (z0 + z1) * .5f), new Vector3(.12f, h - floor, z1 - z0));
            Solid(col, "Trailer wall", new Vector3(x1 - .06f, (floor + h) * .5f, (z0 + z1) * .5f), new Vector3(.12f, h - floor, z1 - z0));
            Solid(col, "Trailer wall", new Vector3((x0 + -25.6f) * .5f, (floor + h) * .5f, z1 - .06f), new Vector3(-25.6f - x0, h - floor, .12f));
            Solid(col, "Trailer wall", new Vector3((-24.2f + x1) * .5f, (floor + h) * .5f, z1 - .06f), new Vector3(x1 - -24.2f, h - floor, .12f));
            Solid(col, "Trailer roof", new Vector3((x0 + x1) * .5f, h + .06f, (z0 + z1) * .5f), new Vector3(x1 - x0 + .2f, .12f, z1 - z0 + .2f));
            Block(snowRoot, "Trailer roof snow", new Vector3((x0 + x1) * .5f, h + .2f, (z0 + z1) * .5f), new Vector3(x1 - x0, .14f, z1 - z0), snow, false, 2f, 0, false);
            var plans = new Mb(1f); plans.Span(new Vector3(x0 + .3f, floor, z0 + .3f), new Vector3(x0 + 2.4f, floor + .9f, z0 + 1.2f));
            Merged(root, "Plans table", darkWood, plans);
            Solid(col, "Plans table", new Vector3(x0 + 1.35f, floor + .45f, z0 + .75f), new Vector3(2.1f, .9f, .9f));
            SignText(root, "SITE OFFICE", new Vector3(-24.9f, 2.7f, z1 + .02f), 180, .03f, Color.black);
            PointLight(root, "Trailer light source", new Vector3(-24.9f, 2.8f, z1 + .5f), new Color(1f, .85f, .6f), 1.4f, 6f);
            PointLight(root, "Trailer strip light", new Vector3(-26f, h - .3f, -60.5f), new Color(.95f, .97f, 1f), 1.8f, 7f);
            InteriorMarker(new Vector3(-23f, floor, -60.5f));
        }

        static void PortaJohn(Transform root, Transform col, Vector3 at)
        {
            var spot = ExpansionKit.Hide(gameplay, "Site porta-john", at, 0f, new Vector3(0, .08f, 1.15f), new Vector3(0, .08f, 0), new Vector3(0, 1.1f, .7f), new Vector3(1.2f, 2.2f, 1.2f));
            var mb = new Mb(1f); mb.Span(at + new Vector3(-.6f, 0, -.6f), at + new Vector3(.6f, 2.3f, .6f));
            Merged(root, "Porta-john", Mat("PortaBlue", new Color(.1f, .3f, .7f), .5f), mb);
            var box = spot.gameObject.AddComponent<BoxCollider>(); box.center = new Vector3(0, 1.15f, 0); box.size = new Vector3(1.2f, 2.3f, 1.2f);
            var top = new Mb(1f); top.Span(at + new Vector3(-.6f, 2.3f, -.6f), at + new Vector3(.6f, 2.4f, .6f));
            Merged(snowRoot, "Porta-john snow", snow, top, false);
            Marker("LockerExit_" + spot.name, spot.entryPoint.position);
        }
    }
}
#endif
