#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using ProjectHollywood.Gameplay;
using UnityEngine;
using UnityEngine.Rendering;
using L = ProjectHollywood.Gameplay.FreakwoodHillsLayout;

namespace ProjectHollywood.Editor.FreakwoodHills
{
    // South of the château, the reference picture's foreground and what lies past it, all at ground level:
    //   - the pool garden: the pool (24 x 12 m, swimmable, deep at the house end) in travertine, loungers and umbrellas on the
    //     deck, lawn parterres either side framed by clipped hedges and cypress (the sightlines break up), white hydrangeas;
    //     the pool house west (a house: changing room, lounge, back windows) and the open pool bar east (a loop round its
    //     counter);
    //   - the estate's edges: a hedge along the south of the pool garden, a low wall and hedge with bollards along the Walk
    //     of Fame, tall hedges elsewhere, each with gaps where the routes go;
    //   - the hedge maze (braided: loops, few dead ends, four ways in, a gazebo in the middle);
    //   - the party tent (four peaks over the dance floor, the DJ stage, two bars);
    //   - the garden walk with its fountain down the axis to the valet drop-off, Palm Dr to the south gate, the valet lot and
    //     the catering trucks.
    public static partial class FreakwoodHillsBuilder
    {
        static void Gardens()
        {
            var set = new GeoSet(2.4f);
            var boxes = new List<(Vector3, Vector3, Quaternion)>();
            Pool(set, boxes);
            PoolDeck(set, boxes);
            PoolBar(set, boxes);
            EstateEdges(set, boxes);
            SouthWalk(set, boxes);
            Emit(set, gardensRoot, "Pool garden");
            Colliders(gardensRoot, "Pool garden", boxes);
            PoolHouse();
            Maze();
            Tent();
            DriveAndLots();
        }

        // ---------------------------------------------------------------- the pool

        static void Pool(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes)
        {
            var p = L.Pool;
            float shallow = PoolShallowFloor, deep = L.PoolDeep;
            float Floor(float z) => Mathf.Lerp(shallow, deep, Mathf.InverseLerp(p.minZ, p.maxZ, z));
            // Walls (mosaic) and the waterline band, facing into the water; the sloping floor.
            var corners = new[] { new Vector3(p.minX, 0, p.minZ), new Vector3(p.maxX, 0, p.minZ), new Vector3(p.maxX, 0, p.maxZ), new Vector3(p.minX, 0, p.maxZ) };
            for (int i = 0; i < 4; i++)
            {
                var a = corners[i]; var b = corners[(i + 1) % 4];
                var inward = Vector3.Cross(Vector3.up, (b - a).normalized) * -1f;
                set[poolTile].Quad(a + Vector3.up * -.3f, b + Vector3.up * -.3f, new Vector3(b.x, Floor(b.z), b.z), new Vector3(a.x, Floor(a.z), a.z), inward);
                set[waterline].Quad(a + inward * .005f, b + inward * .005f, b + inward * .005f + Vector3.up * -.3f, a + inward * .005f + Vector3.up * -.3f, inward);
            }
            set[poolFloor].Quad(new Vector3(p.minX, shallow, p.minZ), new Vector3(p.maxX, shallow, p.minZ), new Vector3(p.maxX, deep, p.maxZ), new Vector3(p.minX, deep, p.maxZ), Vector3.up);
            // Roman steps across the shallow end's middle.
            for (int i = 0; i < 3; i++)
                set[poolTile].Box(new Vector3((p.minX + p.maxX) * .5f, shallow + (3 - i) * .25f * .5f, p.minZ + .45f + i * .45f), new Vector3(5.5f - i * .8f, (3 - i) * .25f, .45f));
            // The water: drawn a little under the coping; swum on a solid surface a quarter metre further down.
            set[water].Quad(new Vector3(p.minX, -.07f, p.minZ), new Vector3(p.maxX, -.07f, p.minZ), new Vector3(p.maxX, -.07f, p.maxZ), new Vector3(p.minX, -.07f, p.maxZ), Vector3.up);
            var surface = new GameObject("Pool swim surface"); surface.transform.SetParent(gardensRoot, false);
            surface.transform.position = new Vector3((p.minX + p.maxX) * .5f, L.WaterTop - .5f, (p.minZ + p.maxZ) * .5f);
            surface.AddComponent<BoxCollider>().size = new Vector3(p.maxX - p.minX, 1f, p.maxZ - p.minZ);
            var swim = surface.AddComponent<SwimWater>(); swim.waterline = -.07f; swim.shallowFloor = shallow; swim.deepFloor = deep;
            surface.isStatic = true;
            // Coping: bullnosed travertine slabs round the rim, lipped over the water.
            var rim = new[] { new Vector3(p.minX, 0, p.minZ), new Vector3(p.maxX, 0, p.minZ), new Vector3(p.maxX, 0, p.maxZ), new Vector3(p.minX, 0, p.maxZ) };
            // (Profiles keep the solid on the left of their travel: out the far edge, back across the top, round the bullnose.)
            set[travertine].Extrude(rim.Select(v => v + Vector3.up * -.02f).ToArray(), new[] { new Vector2(.5f, 0f), new Vector2(.5f, .07f), new Vector2(-.06f, .07f), new Vector2(-.08f, .035f), new Vector2(-.06f, 0f), new Vector2(-.06f, -.25f) }, true);
            // Underwater lights.
            for (int i = 0; i < 3; i++) set[lanternGlow].Box(new Vector3(p.minX + 6f + i * 6f, -.7f, p.maxZ - .02f), new Vector3(.3f, .3f, .03f));
            PointLight(gardensRoot, "Pool glow", new Vector3((p.minX + p.maxX) * .5f, -.4f, (p.minZ + p.maxZ) * .5f), new Color(.4f, .85f, 1f), .9f, 14f);
            YardMarker(new Vector3(p.minX - 2.5f, 0f, p.maxZ + 1.5f));
            YardMarker(new Vector3(p.maxX + 2.5f, 0f, p.minZ - 2f));
        }

        // ---------------------------------------------------------------- the deck, lawns and planting

        static void PoolDeck(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes)
        {
            var p = L.Pool; float y = .012f;
            // Travertine round the pool, lawn parterres either side, gravel paths; the strip along the podium's foot.
            void Pave(Material m, float x0, float z0, float x1, float z1, float h = .012f) => Surface(set, m, x0, z0, x1, z1, h);
            Pave(travertine, -30f, -9f, p.minX, 13.2f); Pave(travertine, p.maxX, -9f, 6f, 13.2f);
            Pave(travertine, p.minX, -9f, p.maxX, p.minZ); Pave(travertine, p.minX, p.maxZ, p.maxX, 13.2f);
            Pave(travertine, -41f, 13.2f, 17f, 18f);
            Pave(gravel, -46f, -12f, -30f, -9f, y); Pave(gravel, 6f, -12f, 22f, -9f, y); Pave(travertine, -30f, -12f, 6f, -9f, y + .002f);
            // Lawn panels (the base lawn shows) edged in low clipped box; parterre knots inside them.
            foreach (var (x0, x1) in new[] { (-30f, -46f), (6f, 22f) })
            {
                float a = Mathf.Min(x0, x1), b = Mathf.Max(x0, x1);
                foreach (var (z0, z1) in new[] { (-8.5f, 2f), (3f, 12.6f) })
                {
                    if (a < -40f && z0 < 2f) continue;   // the pool house stands there
                    if (a > 0f && z0 < 2f) continue;     // the pool bar stands there
                    float m = .45f;
                    // A ring of low box with gaps on the long sides, and a knot of four beds round a topiary in the middle.
                    void Low(Vector3 p0, Vector3 p1)
                    {
                        HedgeRun(set[hedge], p0, p1, .55f, .45f);
                        var d = p1 - p0; if (d.magnitude > .1f) boxes.Add(((p0 + p1) * .5f + Vector3.up * .3f, new Vector3(.45f, .6f, d.magnitude), Quaternion.LookRotation(d.normalized)));
                    }
                    Low(new Vector3(a + m, 0, z0 + m), new Vector3(b - m, 0, z0 + m));
                    Low(new Vector3(a + m, 0, z1 - m), new Vector3(b - m, 0, z1 - m));
                    float zm = (z0 + z1) * .5f;
                    foreach (int s in new[] { -1, 1 })
                    {
                        Low(new Vector3(s < 0 ? a + m : b - m, 0, z0 + m), new Vector3(s < 0 ? a + m : b - m, 0, zm - 1.4f));
                        Low(new Vector3(s < 0 ? a + m : b - m, 0, zm + 1.4f), new Vector3(s < 0 ? a + m : b - m, 0, z1 - m));
                    }
                    var c = new Vector3((a + b) * .5f, 0, zm);
                    Topiary(set, c, 1.3f, false);
                    boxes.Add((c + Vector3.up * .9f, new Vector3(1f, 1.8f, 1f), Quaternion.identity));
                    foreach (int sx in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 })
                        FlowerShrub(set, c + new Vector3(sx * (b - a) * .22f, .3f, sz * (z1 - z0) * .22f), new Vector3(1.1f, .55f, .8f), flowerWhite);
                }
            }
            // Cypress pairs framing the cross axes (tall, they break up the long views across the garden), with collision.
            foreach (var at in new[] { new Vector3(-31.5f, 0, 2.5f), new Vector3(-31.5f, 0, 12.6f), new Vector3(7.5f, 0, 2.5f), new Vector3(7.5f, 0, 12.6f),
                                       new Vector3(-31.5f, 0, -9.5f), new Vector3(7.5f, 0, -9.5f), new Vector3(-44.5f, 0, 12.8f), new Vector3(20.5f, 0, 12.8f) })
                Cypress(gardensRoot, at, Rand(7.5f, 9.5f));
            // Beds of hydrangeas along the podium's foot, between the flights.
            foreach (var (x0, x1) in new[] { (-40.5f, -39f), (-34f, -19.6f), (-4.4f, 10f), (15f, 16.6f) })
                if (x1 - x0 > .8f)
                {
                    set[mulch].Box(new Vector3((x0 + x1) * .5f, .06f, 17.4f), new Vector3(x1 - x0, .12f, 1.1f));
                    for (float x = x0 + .6f; x < x1 - .3f; x += 1.3f) FlowerShrub(set, new Vector3(x, .45f, 17.35f), new Vector3(.7f, .5f, .55f), flowerWhite, 5);
                }
            // Loungers along the west and south of the pool with umbrellas between, and big stone planters at the corners.
            var cushion = Mat("LoungerCushion", new Color(.97f, .96f, .93f), .15f);
            var teak = Mat("Teak", new Color(.5f, .33f, .2f), .4f);
            var pillow = Mat("PoolPillowBlue", new Color(.28f, .5f, .72f), .2f);
            void Lounger(Vector3 at, float yaw)
            {
                var r = Quaternion.Euler(0, yaw, 0);
                set[teak].Bevel(at + Vector3.up * .2f, new Vector3(.75f, .08f, 2f), r, .015f);
                foreach (int a in new[] { -1, 1 }) foreach (int b in new[] { -1, 1 }) set[teak].Box(at + r * new Vector3(a * .32f, .1f, b * .85f), new Vector3(.06f, .2f, .06f), r);
                set[cushion].Bevel(at + r * new Vector3(0, .3f, -.2f), new Vector3(.7f, .1f, 1.45f), r, .04f);
                set[cushion].Bevel(at + r * new Vector3(0, .5f, .72f), new Vector3(.7f, .1f, .7f), r * Quaternion.Euler(-48f, 0, 0), .04f);
                set[pillow].Bevel(at + r * new Vector3(0, .66f, .55f), new Vector3(.5f, .14f, .25f), r * Quaternion.Euler(-30f, 0, 0), .06f);
                boxes.Add((at + Vector3.up * .3f, new Vector3(.75f, .6f, 2f), r));
            }
            void Umbrella(Vector3 at)
            {
                set[teak].Cylinder(at, .04f, 2.5f, 8);
                set[cushion].Lathe(at + Vector3.up * 2.1f, new[] { new Vector2(1.5f, 0f), new Vector2(1.5f, .02f), new Vector2(1.45f, .2f), new Vector2(.05f, .55f), new Vector2(0f, .58f) }, 8, false, true, twist: Mathf.PI / 8f);
                set[teak].Cylinder(at + Vector3.up * 2.6f, .06f, .1f, 8);
                boxes.Add((at + Vector3.up * 1.2f, new Vector3(.12f, 2.4f, .12f), Quaternion.identity));
            }
            for (int i = 0; i < 4; i++) { Lounger(new Vector3(p.minX - 2.2f, 0, -.2f + i * 2.6f), 0f); if (i % 2 == 1) Umbrella(new Vector3(p.minX - 2.2f, 0, -.2f + i * 2.6f - 1.3f)); }
            for (int i = 0; i < 5; i++) { Lounger(new Vector3(p.minX + 4f + i * 3.6f, 0, p.minZ - 3.2f), 180f); if (i % 2 == 0) Umbrella(new Vector3(p.minX + 5.8f + i * 3.6f, 0, p.minZ - 3.4f)); }
            foreach (var at in new[] { new Vector3(-28f, 0, -7.6f), new Vector3(4f, 0, -7.6f), new Vector3(-28f, 0, 11.8f), new Vector3(4f, 0, 11.8f) })
            {
                Planter(set, at, 1.3f, .85f, flowerWhite, .65f);
                boxes.Add((at + Vector3.up * .45f, new Vector3(1.3f, .9f, 1.3f), Quaternion.identity));
            }
            Pickup("Pool_BabyOil", PickupItemType.BabyOil, new Vector3(p.minX - 2.2f, .9f, 9.6f));
            Pickup("Pool_Medkit", PickupItemType.Medkit, new Vector3(p.maxX + 3f, .5f, 11f));
        }

        // ---------------------------------------------------------------- the pool bar

        // An open limestone pavilion east of the pool: six columns under a slate hip roof, an island bar in the middle you can
        // run round, stools. Its counter is solid; the bartender's well inside it is not reachable.
        static void PoolBar(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes)
        {
            var b = L.PoolBar;
            float x0 = b.minX, x1 = b.maxX, z0 = b.minZ, z1 = b.maxZ, top = 3.4f;
            Pave(set, travertine, x0 - .6f, z0 - .6f, x1 + .6f, z1 + .6f, .02f);
            foreach (float x in new[] { x0 + .4f, (x0 + x1) * .5f, x1 - .4f })
                foreach (float z in new[] { z0 + .4f, z1 - .4f })
                {
                    Column(set, new Vector3(x, 0, z), top, .2f);
                    boxes.Add((new Vector3(x, top * .5f, z), new Vector3(.45f, top, .45f), Quaternion.identity));
                }
            // Entablature round the top and the roof.
            set[trim].Span(new Vector3(x0, top, z0), new Vector3(x1, top + .55f, z1), true, true);
            set[trim].Extrude(new[] { new Vector3(x0, top + .55f, z0), new Vector3(x1, top + .55f, z0), new Vector3(x1, top + .55f, z1), new Vector3(x0, top + .55f, z1) }, HoodCornice, true);
            set[ceiling].Quad(new Vector3(x0, top - .01f, z0), new Vector3(x1, top - .01f, z0), new Vector3(x1, top - .01f, z1), new Vector3(x0, top - .01f, z1), Vector3.down);
            float ridge = set[slate].HipRoof(x0, z0, x1, z1, top + .78f, .35f, .55f, set[trim]);
            Ridge(set, new Vector3(x0 + 4.35f, ridge, (z0 + z1) * .5f), new Vector3(x1 - 4.35f, ridge, (z0 + z1) * .5f));
            // The island bar: a ring counter (solid), marble top, brass rail; stools round it.
            var blackLacquer = Mat("BlackLacquer", new Color(.02f, .02f, .025f), .65f, .1f);
            var c = b.Centre; var size = new Vector3(4.6f, 1.1f, 2.4f);
            set[blackLacquer].Bevel(c + Vector3.up * .55f, size, Quaternion.identity, .04f);
            set[marbleFloor].Bevel(c + Vector3.up * 1.13f, size + new Vector3(.3f, -1.05f, .3f), Quaternion.identity, .02f);
            set[gold].Box(c + Vector3.up * .18f, size + new Vector3(.12f, -1.06f, .12f));
            boxes.Add((c + Vector3.up * .55f, size, Quaternion.identity));
            for (int i = 0; i < 6; i++)
            {
                float u = -1.9f + i * .76f;
                foreach (int s in new[] { -1, 1 })
                    set[gold].Lathe(c + new Vector3(u, 0, s * 1.75f), new[] { new Vector2(.18f, 0f), new Vector2(.03f, .05f), new Vector2(.03f, .7f), new Vector2(.19f, .72f), new Vector2(.19f, .78f), new Vector2(0f, .78f) }, 10, false, false);
            }
            Pickup("PoolBar_EnergyDrink", PickupItemType.EnergyDrink, c + new Vector3(-1.4f, 1.22f, .9f));
            YardMarker(new Vector3(x1 + 1.5f, 0f, z0 + 1f));
        }

        static void Pave(GeoSet set, Material m, float x0, float z0, float x1, float z1, float y) => Surface(set, m, x0, z0, x1, z1, y);

        /// <summary>
        /// A low limestone wall 3 m long that guests vault and Diddy has to go round (a VaultObstacle; its own collider), drawn
        /// with a coping; <paramref name="yaw"/> 0 runs it along x (vaulted north-south).
        /// </summary>
        static void VaultWall(GeoSet set, string name, Vector3 foot, float yaw)
        {
            var rot = Quaternion.Euler(0, yaw, 0);
            set[limestone].Box(foot + Vector3.up * .45f, new Vector3(3f, .9f, .45f), yaw);
            set[trim].Bevel(foot + Vector3.up * .97f, new Vector3(3.1f, .14f, .55f), rot, .025f);
            Vault(name, foot + Vector3.up * .53f, yaw, new Vector3(3f, 1.05f, .5f), limestone);
        }

        // ---------------------------------------------------------------- the estate's edges

        static void EstateEdges(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes)
        {
            // Runs of hedge with gaps where routes cross, each a box of collision.
            void Hedge(Vector3 a, Vector3 b, float height, float thick, params (float from, float to)[] gaps)
            {
                var dir = b - a; float len = dir.magnitude; dir /= len;
                float cursor = 0f;
                foreach (var (g0, g1) in gaps.OrderBy(g => g.from).Append((len, len)))
                {
                    if (g0 - cursor > .3f)
                    {
                        var p0 = a + dir * cursor; var p1 = a + dir * g0;
                        HedgeRun(set[hedge], p0, p1, height, thick);
                        boxes.Add(((p0 + p1) * .5f + Vector3.up * height * .5f, new Vector3(thick, height, g0 - cursor), Quaternion.LookRotation(dir)));
                    }
                    cursor = g1;
                }
            }
            // The pool garden's south edge: a 1.6 m hedge (crouch behind it), gaps to the maze path, the garden walk and the tent.
            Hedge(new Vector3(-46f, 0, -12f), new Vector3(22f, 0, -12f), 1.6f, .8f, (8f, 12f), (18.5f, 21.5f), (30f, 38f), (47.5f, 50.5f), (60f, 64f));
            foreach (float x in new[] { -26f, 3f }) VaultWall(set, "pool_garden_" + (x < 0 ? "west" : "east"), new Vector3(x, 0, -12f), 0f);
            // Along the Walk of Fame, the pool garden's stretch: a low limestone wall with a hedge on it, and bollards outside.
            float wx = L.WalkWest - .45f;
            VaultWall(set, "walk_of_fame", new Vector3(wx, 0, -1f), 90f);
            foreach (var (z0, z1) in new[] { (-12f, -6f), (.5f, 8f), (12f, 18f) })
            {
                set[limestone].Box(new Vector3(wx, .3f, (z0 + z1) * .5f), new Vector3(.6f, .6f, z1 - z0));
                set[trim].Bevel(new Vector3(wx, .63f, (z0 + z1) * .5f), new Vector3(.7f, .08f, z1 - z0), Quaternion.identity, .02f);
                HedgeRun(set[hedge], new Vector3(wx, .67f, z0 + .1f), new Vector3(wx, .67f, z1 - .1f), 1.1f, .55f);
                boxes.Add((new Vector3(wx, .9f, (z0 + z1) * .5f), new Vector3(.7f, 1.8f, z1 - z0), Quaternion.identity));
            }
            foreach (var (z0, z1) in new[] { (-6f, -2.5f), (8f, 12f) })
                foreach (float z in new[] { z0, z1 })
                {
                    set[rustic].Bevel(new Vector3(wx, .7f, z), new Vector3(.8f, 1.4f, .8f), Quaternion.identity, .03f);
                    Urn(set[trim], new Vector3(wx, 1.4f, z), .55f);
                    boxes.Add((new Vector3(wx, .7f, z), new Vector3(.8f, 1.4f, .8f), Quaternion.identity));
                }
            for (float z = -11f; z < 18f; z += 2.2f)
                if (!(z > -6.5f && z < 1f) && !(z > 7.5f && z < 12.5f))
                    set[blackPaint].Lathe(new Vector3(L.WalkWest + .35f, 0, z), new[] { new Vector2(.11f, 0f), new Vector2(.09f, .08f), new Vector2(.08f, .8f), new Vector2(.1f, .84f), new Vector2(.06f, .95f), new Vector2(0f, .97f) }, 10, false, false);
            // The rest of the east side: tall hedges (gaps by the terrace's corner stair, the tent, the catering).
            Hedge(new Vector3(wx, 0, 18f), new Vector3(wx, 0, 78.4f), 3f, 1f, (28.5f, 33f));
            Hedge(new Vector3(wx, 0, -78.4f), new Vector3(wx, 0, -12f), 3f, 1f, (12.5f, 16.5f), (42f, 46f));
            // The west side against Bel Air: gaps at the cul-de-sac path, the north villa's garden, the tennis court, the maze and
            // the valet lot.
            float ex = L.EstateWest + .5f;
            Hedge(new Vector3(ex, 0, -78.4f), new Vector3(ex, 0, 78.4f), 2.8f, 1f, (16.4f, 20.4f), (46.4f, 50.4f), (82.4f, 86.4f), (102.4f, 106.4f), (122.4f, 126.4f));
        }

        // ---------------------------------------------------------------- the garden walk south

        static void SouthWalk(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes)
        {
            float x = L.ChateauX;
            Pave(set, gravel, x - 4f, -52f, x + 4f, -12f, .012f);
            Pave(set, travertine, x - 4.6f, -12.4f, x + 4.6f, -11f, .016f);
            // The fountain on the walk, between the maze and the tent: a raised basin with a two-tier fountain in it.
            var f = new Vector3(x, 0, -31f);
            set[trim].Lathe(f, new[] { new Vector2(3.6f, 0f), new Vector2(3.6f, .42f), new Vector2(3.75f, .47f), new Vector2(3.75f, .55f), new Vector2(3.3f, .55f), new Vector2(3.3f, .3f) }, 32, false, false);
            set[fountainWater].Disc(f + Vector3.up * .38f, 3.32f, 32, Vector3.up);
            set[trim].Lathe(f + Vector3.up * .3f, new[] { new Vector2(.5f, 0f), new Vector2(.3f, .3f), new Vector2(.25f, 1.2f), new Vector2(1.5f, 1.35f), new Vector2(1.5f, 1.45f), new Vector2(.2f, 1.5f),
                new Vector2(.15f, 2.2f), new Vector2(.75f, 2.35f), new Vector2(.75f, 2.42f), new Vector2(.1f, 2.48f), new Vector2(.08f, 2.9f), new Vector2(0f, 3f) }, 20, false, false);
            set[fountainWater].Disc(f + Vector3.up * 1.7f, 1.45f, 20, Vector3.up);
            boxes.Add((f + Vector3.up * .5f, new Vector3(7.2f, 1f, 7.2f), Quaternion.Euler(0, 45f, 0)));
            boxes.Add((f + Vector3.up * .5f, new Vector3(7.2f, 1f, 7.2f), Quaternion.identity));
            YardMarker(f + new Vector3(6.2f, 0, 0));
            // Cypress down both sides of the walk.
            for (float z = -16f; z > -50f; z -= 7f)
                if (Mathf.Abs(z + 31f) > 5f) foreach (int s in new[] { -1, 1 }) Cypress(gardensRoot, new Vector3(x + s * 5.2f, 0, z), Rand(6f, 7.5f));
        }

        // ---------------------------------------------------------------- the pool house (a house: back windows, braced doors)

        // A garden pavilion in the château's style: a lounge and a changing room behind a loggia of four columns facing the pool,
        // a slate hip roof. Its back (west) windows are the ones a guest can dive out of.
        static void PoolHouse()
        {
            var b = L.PoolHouse;
            float x0 = b.minX, x1 = b.maxX - 3f, z0 = b.minZ, z1 = b.maxZ, floor = .15f, wallTop = 4.2f;
            var lot = Group(lots, "FH_Lot_PoolHouse");
            var house = Group(lot, "HOUSE");
            var set = new GeoSet(2.4f);
            var walls = new GeoSet(2.4f);
            var boxes = new List<(Vector3, Vector3, Quaternion)>();
            // Floor slab and steps up from the deck.
            set[travertine].Span(new Vector3(x0 - .3f, 0, z0 - .3f), new Vector3(b.maxX, floor, z1 + .3f), true, false);
            boxes.Add((new Vector3((x0 - .3f + b.maxX) * .5f, floor * .5f, (z0 + z1) * .5f), new Vector3(b.maxX - x0 + .3f, floor, z1 - z0 + .6f), Quaternion.identity));
            // Outer walls (counter-clockwise): south, east (onto the loggia, two doors), north, west (two windows).
            var w = new List<(Vector3 a, Vector3 b, Geo.Opening[] o)>
            {
                (new Vector3(x0, 0, z0 + .2f), new Vector3(x1, 0, z0 + .2f), new[] { Geo.Opening.Square(3.2f, 4.6f, floor + .9f, floor + 2.3f) }),
                (new Vector3(x1 - .2f, 0, z0), new Vector3(x1 - .2f, 0, z1), new[] { Geo.Opening.Square(2.2f, 3.6f, floor, floor + 2.4f), Geo.Opening.Square(6.6f, 8f, floor, floor + 2.4f) }),
                (new Vector3(x1, 0, z1 - .2f), new Vector3(x0, 0, z1 - .2f), new[] { Geo.Opening.Square(2.4f, 3.8f, floor + .9f, floor + 2.3f) }),
                (new Vector3(x0 + .2f, 0, z1), new Vector3(x0 + .2f, 0, z0), new[] { Geo.Opening.Square(2.6f, 3.8f, floor + .9f, floor + 2.3f), Geo.Opening.Square(6.6f, 7.8f, floor + .9f, floor + 2.3f) }),
            };
            foreach (var (a, bb, o) in w) Geo.Wall(walls[limestone], walls[plaster], a, bb, floor, wallTop, .4f, o, boxes, 10, true);
            // The partition between the lounge (north) and the changing room (south), with a doorway.
            Geo.Wall(set[plaster], set[plaster], new Vector3(x0 + .4f, 0, -3.5f), new Vector3(x1 - .4f, 0, -3.5f), floor, wallTop, .15f, new[] { Geo.Opening.Square(1.2f, 2.6f, floor, floor + 2.3f) }, boxes, 8);
            set[oak].Quad(new Vector3(x0 + .4f, floor + .01f, z0 + .4f), new Vector3(x1 - .4f, floor + .01f, z0 + .4f), new Vector3(x1 - .4f, floor + .01f, z1 - .4f), new Vector3(x0 + .4f, floor + .01f, z1 - .4f), Vector3.up);
            set[ceiling].Quad(new Vector3(x0, wallTop - .02f, z0), new Vector3(b.maxX, wallTop - .02f, z0), new Vector3(b.maxX, wallTop - .02f, z1), new Vector3(x0, wallTop - .02f, z1), Vector3.down);
            boxes.Add((new Vector3((x0 + b.maxX) * .5f, wallTop + .1f, (z0 + z1) * .5f), new Vector3(b.maxX - x0, .2f, z1 - z0), Quaternion.identity));
            // The loggia: four columns along the east edge, the entablature, the roof over all of it.
            foreach (float z in new[] { z0 + .5f, z0 + 3.5f, z1 - 3.5f, z1 - .5f })
            {
                Column(set, new Vector3(b.maxX - .45f, floor, z), wallTop - floor, .19f);
                boxes.Add((new Vector3(b.maxX - .45f, wallTop * .5f, z), new Vector3(.42f, wallTop, .42f), Quaternion.identity));
            }
            set[trim].Span(new Vector3(x0 - .05f, wallTop, z0 - .05f), new Vector3(b.maxX + .05f, wallTop + .5f, z1 + .05f), false, false);
            set[trim].Extrude(new[] { new Vector3(x0, wallTop + .5f, z0), new Vector3(b.maxX, wallTop + .5f, z0), new Vector3(b.maxX, wallTop + .5f, z1), new Vector3(x0, wallTop + .5f, z1) }, HoodCornice, true);
            float ridge = set[slate].HipRoof(x0, z0, b.maxX, z1, wallTop + .72f, .3f, .7f, set[trim]);
            Ridge(set, new Vector3((x0 + b.maxX) * .5f, ridge, z0 + 5.3f), new Vector3((x0 + b.maxX) * .5f, ridge, z1 - 5.3f));
            Quoins(set, new Vector3(x0, 0, z0), Vector3.left, Vector3.back, floor, wallTop);
            Quoins(set, new Vector3(x0, 0, z1), Vector3.forward, Vector3.left, floor, wallTop);
            // Joinery in the windows (the west ones are units the escape planner can open), the doors.
            var windowsRoot = Group(house, "WINDOWS");
            var west = new Face { origin = new Vector3(x0, 0, z1), along = Vector3.back, outward = Vector3.left };
            int unit = 0;
            foreach (float u in new[] { 3.2f, 7.2f })
            {
                var g = new GeoSet(1f);
                Joinery(g, west, u - .6f, u + .6f, floor + .9f, floor + 2.3f, false, .12f, 2);
                SquareSurround(set, west, u - .6f, u + .6f, floor + .9f, floor + 2.3f, true, .2f, .05f);
                var unitRoot = Group(windowsRoot, "Window " + ++unit);
                var lod = Group(unitRoot, "LOD0");
                Emit(g, lod, "Pool house window " + unit);
                boxes.Add((west.At(u, floor + 1.6f, -.2f), new Vector3(1.2f, 1.4f, .3f), west.Rot));
            }
            var southFace = new Face { origin = new Vector3(x0, 0, z0), along = Vector3.right, outward = Vector3.back };
            Joinery(set, southFace, 3.2f, 4.6f, floor + .9f, floor + 2.3f, false); boxes.Add((southFace.At(3.9f, floor + 1.6f, -.2f), new Vector3(1.4f, 1.4f, .3f), southFace.Rot));
            var northFace = new Face { origin = new Vector3(x1, 0, z1), along = Vector3.left, outward = Vector3.forward };
            Joinery(set, northFace, 2.4f, 3.8f, floor + .9f, floor + 2.3f, false); boxes.Add((northFace.At(3.1f, floor + 1.6f, -.2f), new Vector3(1.4f, 1.4f, .3f), northFace.Rot));
            Door("Pool house lounge door", new Vector3(x1 - .2f, floor, z0 + 6.6f), Vector3.forward, 1.4f, 2.4f, Vector3.left, true, "poolhouse_lounge", Vector3.right);
            Door("Pool house changing room door", new Vector3(x1 - .2f, floor, z0 + 2.2f), Vector3.forward, 1.4f, 2.4f, Vector3.left, true, "poolhouse_changing", Vector3.right);
            // Inside: a sofa and a bar cart in the lounge; the changing room's shower cabin is a hiding spot.
            var ivory = Mat("IvoryUpholstery", new Color(.9f, .87f, .8f), .25f);
            Sofa(set, boxes, new Vector3(x0 + 1.2f, floor, -1f), Vector3.right, 2.6f, .9f, ivory, Fabric("PoolStripe", new Color(.2f, .52f, .62f)), Walnut);
            CoffeeTable(set, boxes, new Vector3(x0 + 2.45f, floor, -1f), new Vector2(.6f, 1.2f), Mat("Travertine counter", new Color(.86f, .8f, .7f), .45f));
            var cabin = Hide("Pool house shower cabin", new Vector3(x0 + 1f, floor, z0 + 2.3f), 90f, 1.05f, new Vector3(1.3f, 2.1f, 1.1f));
            set[Mat("FrostedGlass", new Color(.85f, .9f, .92f), .8f)].Bevel(new Vector3(x0 + .95f, floor + 1.1f, z0 + 2.3f), new Vector3(1.1f, 2.2f, 1.3f), Quaternion.identity, .02f);
            boxes.Add((new Vector3(x0 + .95f, floor + 1.1f, z0 + 2.3f), new Vector3(1.1f, 2.2f, 1.3f), Quaternion.identity));
            PoolHouseExtras(set, boxes, z0, z1, floor);
            InteriorMarker(new Vector3(x0 + 4f, floor, -.5f));
            guestSpawns.Add(new Vector3(x0 + 4.2f, floor + .08f, -1.5f));
            // On the changing room's towel cabinet (it used to hang in the air in front of the south window).
            Pickup("PoolHouse_Medkit", PickupItemType.Medkit, new Vector3(x0 + 4.5f, floor + .9f, z0 + .625f));
            PointLight(house, "Pool house light", new Vector3(x0 + 4f, wallTop - .5f, -2f), new Color(1f, .88f, .7f), 1.4f, 8f);
            // The house's outer walls renderer is HouseLayout's "Walls" (its box is the house); everything else is dressing.
            EmitHouse(walls, house, "Pool house walls");
            Emit(set, house, "Pool house");
            Colliders(house, "Pool house", boxes);
            house.gameObject.AddComponent<ProjectHollywood.Audio.IndoorShelter>();
        }

        /// <summary>Emits a house's outer walls with the outside renderer named "Walls" under HOUSE/WALLS (HouseLayout's box).</summary>
        static void EmitHouse(GeoSet walls, Transform house, string name)
        {
            var wallsRoot = Group(house, "WALLS");
            Material outer = walls.parts.Keys.FirstOrDefault(m => m != plaster);
            foreach (var go in Emit(walls, wallsRoot, name))
                if (go.GetComponent<MeshRenderer>().sharedMaterial == outer) go.name = "Walls";
        }

        // ---------------------------------------------------------------- the hedge maze

        // 8 x 9 cells of about 3.3 m (paths 2.5 m between 0.8 m hedges 2.6 m tall), carved as a perfect maze from a fixed seed and
        // then braided (a third of the remaining inner walls knocked through) so it has loops and few dead ends; four ways in
        // and a gazebo on a clearing of four cells in the middle.
        static void Maze()
        {
            var m = L.Maze; const int cols = 8, rows = 9; const float height = 2.6f, thick = .8f;
            float cw = (m.maxX - m.minX) / cols, ch = (m.maxZ - m.minZ) / rows;
            var root = Group(gardensRoot, "Hedge maze");
            var set = new GeoSet(2.4f); var boxes = new List<(Vector3, Vector3, Quaternion)>();
            var mazeRng = new System.Random(4127);
            // Walls: east[c, r] between (c, r) and (c+1, r); north[c, r] between (c, r) and (c, r+1).
            var east = new bool[cols, rows]; var north = new bool[cols, rows];
            for (int c = 0; c < cols; c++) for (int r = 0; r < rows; r++) { east[c, r] = c < cols - 1; north[c, r] = r < rows - 1; }
            var seen = new bool[cols, rows]; var stack = new Stack<(int, int)>();
            stack.Push((0, 0)); seen[0, 0] = true;
            while (stack.Count > 0)
            {
                var (c, r) = stack.Peek();
                var options = new List<(int, int)>();
                if (c > 0 && !seen[c - 1, r]) options.Add((c - 1, r)); if (c < cols - 1 && !seen[c + 1, r]) options.Add((c + 1, r));
                if (r > 0 && !seen[c, r - 1]) options.Add((c, r - 1)); if (r < rows - 1 && !seen[c, r + 1]) options.Add((c, r + 1));
                if (options.Count == 0) { stack.Pop(); continue; }
                var (nc, nr) = options[mazeRng.Next(options.Count)];
                if (nc != c) east[Mathf.Min(c, nc), r] = false; else north[c, Mathf.Min(r, nr)] = false;
                seen[nc, nr] = true; stack.Push((nc, nr));
            }
            // Braid: knock through a third of what's left inside.
            for (int c = 0; c < cols; c++) for (int r = 0; r < rows; r++)
                {
                    if (east[c, r] && mazeRng.NextDouble() < .33) east[c, r] = false;
                    if (north[c, r] && mazeRng.NextDouble() < .33) north[c, r] = false;
                }
            // The clearing: cells (3..4, 4..5) open.
            for (int c = 3; c <= 4; c++) for (int r = 4; r <= 5; r++) { if (c < 4) east[c, r] = false; if (r < 5) north[c, r] = false; }
            void Wall(Vector3 a, Vector3 b)
            {
                var dir = b - a; float len = dir.magnitude; if (len < .1f) return;
                HedgeRun(set[hedge], a, b, height, thick);
                boxes.Add(((a + b) * .5f + Vector3.up * height * .5f, new Vector3(thick, height, len), Quaternion.LookRotation(dir / len)));
            }
            Vector3 P(float c, float r) => new Vector3(m.minX + c * cw, 0, m.minZ + r * ch);
            for (int c = 0; c < cols; c++) for (int r = 0; r < rows; r++)
                {
                    if (east[c, r]) Wall(P(c + 1, r) + Vector3.back * thick * .5f, P(c + 1, r + 1) + Vector3.forward * thick * .5f);
                    if (north[c, r]) Wall(P(c, r + 1) + Vector3.left * thick * .5f, P(c + 1, r + 1) + Vector3.right * thick * .5f);
                }
            // The outside, with the four ways in: north (col 2), east (row 4), south (col 5), west (row 6).
            for (int c = 0; c < cols; c++)
            {
                if (c != 5) Wall(P(c, 0) + Vector3.left * thick * .5f, P(c + 1, 0) + Vector3.right * thick * .5f);
                if (c != 2) Wall(P(c, rows) + Vector3.left * thick * .5f, P(c + 1, rows) + Vector3.right * thick * .5f);
            }
            for (int r = 0; r < rows; r++)
            {
                if (r != 6) Wall(P(0, r) + Vector3.back * thick * .5f, P(0, r + 1) + Vector3.forward * thick * .5f);
                if (r != 4) Wall(P(cols, r) + Vector3.back * thick * .5f, P(cols, r + 1) + Vector3.forward * thick * .5f);
            }
            Pave(set, gravel, m.minX, m.minZ, m.maxX, m.maxZ, .012f);
            // The gazebo: eight slender columns round a clearing, a lead dome with a gilded finial.
            var g = new Vector3(m.minX + 4f * cw, 0, m.minZ + 5f * ch);
            Pave(set, travertine, g.x - 3f, g.z - 3f, g.x + 3f, g.z + 3f, .02f);
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.PI / 4f + Mathf.PI / 8f;
                var foot = g + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 2.3f;
                Column(set, foot, 2.9f, .12f, whitePaint);
                boxes.Add((foot + Vector3.up * 1.45f, new Vector3(.3f, 2.9f, .3f), Quaternion.identity));
            }
            set[whitePaint].Lathe(g + Vector3.up * 2.9f, new[] { new Vector2(2.55f, 0f), new Vector2(2.6f, .12f), new Vector2(2.55f, .3f), new Vector2(0f, .3f) }, 16, false, true, twist: Mathf.PI / 8f);
            set[lead].Lathe(g + Vector3.up * 3.2f, new[] { new Vector2(2.5f, 0f), new Vector2(2.3f, .5f), new Vector2(1.8f, 1.1f), new Vector2(1f, 1.55f), new Vector2(.3f, 1.75f), new Vector2(0f, 1.78f) }, 16, false, false);
            set[gold].Lathe(g + Vector3.up * 4.95f, new[] { new Vector2(.1f, 0f), new Vector2(.16f, .15f), new Vector2(.05f, .35f), new Vector2(0f, .6f) }, 8, false, false);
            YardMarker(g + new Vector3(-3.6f, 0, -1.5f));
            YardMarker(new Vector3(m.minX + 1.5f * cw, 0, m.minZ + 1.5f * ch));
            Marker("Maze_north_gate", new Vector3(m.minX + 2.5f * cw, .1f, m.maxZ + 1.2f)); Marker("Maze_south_gate", new Vector3(m.minX + 5.5f * cw, .1f, m.minZ - 1.2f));
            Pickup("Maze_Bat", PickupItemType.BaseballBat, new Vector3(m.minX + 6.5f * cw, .78f, m.minZ + 7.5f * ch));
            Emit(set, root, "Hedge maze");
            Colliders(root, "Hedge maze", boxes);
        }

        // ---------------------------------------------------------------- the party tent

        // A white frame marquee of four peaks over 24 x 24 m: the dance floor in the middle, the DJ stage at the south end under
        // the speaker stacks, a bar each side, cocktail tables. The north and east sides are open; canvas walls close the south
        // and part of the west (behind the stage, along the maze side).
        // The LED dance floor: four 60 cm panels to the 2.4 m tile, each lit one colour of the party's palette with a dark joint.
        static Texture2D DanceFloorTiles() => Sheet("DanceFloorTiles_v1", 512, 512, () =>
        {
            const int n = 512, panels = 4, joint = 5;
            var palette = new[] { new Color(1f, .1f, .62f), new Color(.1f, .75f, 1f), new Color(.5f, .15f, 1f), new Color(1f, .68f, .12f), new Color(.1f, .1f, .14f) };
            var px = new Color[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    int cell = n / panels, cx = x / cell, cy = y / cell, dx = x % cell, dy = y % cell;
                    bool seam = dx < joint || dy < joint || dx >= cell - joint || dy >= cell - joint;
                    var c = palette[Mathf.FloorToInt(Hash(cx, cy, 907) * palette.Length) % palette.Length];
                    // Brightest in the panel's middle, the way a backlit tile falls off to its edges.
                    float rim = Mathf.Min(Mathf.Min(dx, cell - dx), Mathf.Min(dy, cell - dy)) / (cell * .5f);
                    px[y * n + x] = seam ? Color.black : c * (.55f + .45f * rim);
                }
            return px;
        }, true);

        static void Tent()
        {
            var t = L.Tent; var root = Group(gardensRoot, "Party tent");
            var set = new GeoSet(2.4f); var boxes = new List<(Vector3, Vector3, Quaternion)>();
            float eave = 3.1f;
            var alu = Mat("TentFrame", new Color(.86f, .87f, .88f), .6f, .7f);
            var danceFloor = Mat("DanceFloor", new Color(.08f, .08f, .1f), .75f, 0f, null, null, new Color(.9f, .9f, .9f));
            danceFloor.SetTexture("_EmissionMap", DanceFloorTiles());
            Pave(set, danceFloor, t.minX + 6f, t.minZ + 6f, t.maxX - 6f, t.maxZ - 5f, .03f);
            Pave(set, Mat("TentDeck", new Color(.72f, .62f, .5f), .35f, 0f, Tex(WpTex + "WoodFloor054", "_Color"), Tex(WpTex + "WoodFloor054", "_NormalGL"), null, .6f), t.minX, t.minZ, t.maxX, t.maxZ, .02f);
            for (float x = t.minX; x <= t.maxX + .01f; x += 4f)
                foreach (float z in new[] { t.minZ, t.maxZ }) { set[alu].Box(new Vector3(x, eave * .5f, z), new Vector3(.12f, eave, .12f)); boxes.Add((new Vector3(x, eave * .5f, z), new Vector3(.2f, eave, .2f), Quaternion.identity)); }
            for (float z = t.minZ + 4f; z < t.maxZ - .01f; z += 4f)
                foreach (float x in new[] { t.minX, t.maxX }) { set[alu].Box(new Vector3(x, eave * .5f, z), new Vector3(.12f, eave, .12f)); boxes.Add((new Vector3(x, eave * .5f, z), new Vector3(.2f, eave, .2f), Quaternion.identity)); }
            // Four pyramid roofs over the 12 m modules, a valance round the eave, the king poles.
            foreach (float x in new[] { t.minX, t.minX + 12f }) foreach (float z in new[] { t.minZ, t.minZ + 12f })
                {
                    float peak = set[canvas].HipRoof(x, z, x + 12f, z + 12f, eave, .1f, .62f);
                    set[alu].Cylinder(new Vector3(x + 6f, 0, z + 6f), .09f, peak - .1f, 8);
                    boxes.Add((new Vector3(x + 6f, peak * .5f, z + 6f), new Vector3(.22f, peak, .22f), Quaternion.identity));
                    set[gold].Lathe(new Vector3(x + 6f, peak - .05f, z + 6f), new[] { new Vector2(.12f, 0f), new Vector2(.06f, .3f), new Vector2(0f, .6f) }, 6, false, false);
                }
            var valance = new[] { new Vector3(t.minX, eave, t.minZ), new Vector3(t.maxX, eave, t.minZ), new Vector3(t.maxX, eave, t.maxZ), new Vector3(t.minX, eave, t.maxZ) };
            set[canvas].Extrude(valance.Select(v => v + Vector3.down * .45f).ToArray(), new[] { new Vector2(.12f, 0f), new Vector2(.12f, .45f), new Vector2(0f, .45f) }, true);
            // Canvas walls: the south side, and the west side's southern half.
            foreach (var (a, b) in new[] { (new Vector3(t.minX, 0, t.minZ), new Vector3(t.maxX, 0, t.minZ)), (new Vector3(t.minX, 0, t.minZ), new Vector3(t.minX, 0, t.minZ + 12f)) })
            {
                var d = b - a; float len = d.magnitude;
                set[canvas].Box((a + b) * .5f + Vector3.up * (eave - .4f) * .5f, new Vector3(.05f, eave - .4f, len), Quaternion.LookRotation(d / len));
                boxes.Add(((a + b) * .5f + Vector3.up * eave * .5f, new Vector3(.15f, eave, len), Quaternion.LookRotation(d / len)));
            }
            // The DJ stage (a low deck reached by two steps) under the speakers.
            var blackLacquer = Mat("BlackLacquer", new Color(.02f, .02f, .025f), .65f, .1f);
            var stage = new Vector3((t.minX + t.maxX) * .5f, 0, t.minZ + 2.4f);
            set[blackLacquer].Bevel(stage + Vector3.up * .3f, new Vector3(8f, .6f, 3.6f), Quaternion.identity, .03f);
            boxes.Add((stage + Vector3.up * .3f, new Vector3(8f, .6f, 3.6f), Quaternion.identity));
            foreach (int s in new[] { -1, 1 })
            {
                set[blackLacquer].Box(stage + new Vector3(s * 4.45f, .15f, .9f), new Vector3(.9f, .3f, 1.6f));
                boxes.Add((stage + new Vector3(s * 4.45f, .15f, .9f), new Vector3(.9f, .3f, 1.6f), Quaternion.identity));
                foreach (int k in new[] { 0, 1 }) { set[blackLacquer].Bevel(stage + new Vector3(s * 3.3f, .6f + .55f + k * 1.1f, -1.1f), new Vector3(1f, 1.08f, .8f), Quaternion.identity, .03f); }
            }
            set[blackLacquer].Bevel(stage + new Vector3(0, 1.1f, -.2f), new Vector3(2.6f, 1f, .9f), Quaternion.identity, .03f);
            boxes.Add((stage + new Vector3(0, 1.1f, -.2f), new Vector3(2.6f, 1f, .9f), Quaternion.identity));
            set[Mat("DJGlow", new Color(1f, .3f, .85f), .5f, 0f, null, null, new Color(2.4f, .5f, 2f))].Box(stage + new Vector3(0, 1.45f, .27f), new Vector3(2.5f, .06f, .02f));
            hunterSpawns.Add((stage + new Vector3(0, .68f, 1.25f), 0f));
            // Bars along both sides and high tables round the dance floor.
            foreach (float x in new[] { t.minX + 1.6f, t.maxX - 1.6f })
            {
                set[whitePaint].Bevel(new Vector3(x, .55f, (t.minZ + t.maxZ) * .5f + 2f), new Vector3(.8f, 1.1f, 6f), Quaternion.identity, .03f);
                boxes.Add((new Vector3(x, .55f, (t.minZ + t.maxZ) * .5f + 2f), new Vector3(.8f, 1.1f, 6f), Quaternion.identity));
                // A black lacquer top with an overhang, and a gold band under it.
                set[blackLacquer].Bevel(new Vector3(x, 1.125f, (t.minZ + t.maxZ) * .5f + 2f), new Vector3(.96f, .05f, 6.16f), Quaternion.identity, .012f);
                set[gold].Box(new Vector3(x, .96f, (t.minZ + t.maxZ) * .5f + 2f), new Vector3(.82f, .05f, 6.02f));
            }
            foreach (var p in new[] { new Vector2(3f, -26f), new Vector2(13f, -26f), new Vector2(1f, -32f), new Vector2(15.5f, -32f), new Vector2(8f, -24.5f) })
            {
                set[whitePaint].Lathe(new Vector3(p.x, 0, p.y), new[] { new Vector2(.3f, 0f), new Vector2(.04f, .05f), new Vector2(.04f, 1.05f), new Vector2(.36f, 1.07f), new Vector2(.36f, 1.12f), new Vector2(0f, 1.12f) }, 12, false, false);
                boxes.Add((new Vector3(p.x, .55f, p.y), new Vector3(.5f, 1.1f, .5f), Quaternion.identity));
            }
            // Festoon lights strung across under the canopy, sagging from side to side (render only, above head height).
            var bulb = Mat("FestoonBulb", new Color(1f, .9f, .7f), .4f, 0f, null, null, new Color(2.2f, 1.6f, .9f));
            for (float x = t.minX + 4f; x < t.maxX - 1f; x += 4f)
            {
                Vector3 a0 = new Vector3(x, eave - .25f, t.minZ + .3f), a1 = new Vector3(x, eave - .25f, t.maxZ - .3f), prev = a0;
                const int steps = 36;
                for (int k = 1; k <= steps; k++)
                {
                    float u = k / (float)steps;
                    var p = Vector3.Lerp(a0, a1, u) + Vector3.down * (Mathf.Sin(Mathf.PI * u) * .7f);
                    var d = p - prev;
                    set[blackPaint].Box((p + prev) * .5f, new Vector3(.015f, .015f, d.magnitude), Quaternion.LookRotation(d));
                    if (k < steps) set[bulb].Blob(p + Vector3.down * .06f, Vector3.one * .045f, 2, 4);
                    prev = p;
                }
            }
            PointLight(root, "Tent party wash pink", new Vector3(4f, 2.8f, -34f), new Color(1f, .3f, .8f), 2.2f, 12f);
            PointLight(root, "Tent party wash blue", new Vector3(12f, 2.8f, -34f), new Color(.3f, .6f, 1f), 2.2f, 12f);
            YardMarker(new Vector3(t.maxX - 2f, 0, t.maxZ - 3f));
            Pickup("Tent_EnergyDrink", PickupItemType.EnergyDrink, new Vector3(t.minX + 1.6f, 1.2f, -28f));
            Emit(set, root, "Party tent");
            Colliders(root, "Party tent", boxes);
        }

        // ---------------------------------------------------------------- Palm Dr, the drop-off, the valet lot, the catering

        static void DriveAndLots()
        {
            var root = Group(gardensRoot, "Palm Dr and the lots");
            var set = new GeoSet(4f); var boxes = new List<(Vector3, Vector3, Quaternion)>();
            float x = L.ChateauX;
            // The drive: asphalt from the gate to a turning circle at the walk's foot; sidewalks with a curb; palms both sides.
            Pave(set, asphalt, x - 5f, -L.Fence - 2f, x + 5f, -56f, .01f);
            set[asphalt].Disc(new Vector3(x, .011f, -56f), 9f, 32, Vector3.up);
            set[gravel].Disc(new Vector3(x, .3f, -56f), 3.2f, 24, Vector3.up);
            set[trim].Lathe(new Vector3(x, 0, -56f), new[] { new Vector2(3.4f, 0f), new Vector2(3.4f, .32f), new Vector2(3.2f, .34f) }, 24, false, false);
            boxes.Add((new Vector3(x, .17f, -56f), new Vector3(6.6f, .34f, 6.6f), Quaternion.identity));
            Palm(root, new Vector3(x, .3f, -56f), 15f, true);
            foreach (int s in new[] { -1, 1 })
            {
                Pave(set, concrete, x + s * 5f - (s > 0 ? 0 : 2.5f), -L.Fence - 2f, x + s * 5f + (s > 0 ? 2.5f : 0), -64.5f, .014f);
                for (float z = -76f; z < -64f; z += 7f) Palm(root, new Vector3(x + s * 6.2f, .12f, z), Rand(14f, 18f), true);
            }
            // Red carpet from the drop-off up the walk, velvet ropes beside it.
            var red = Mat("RedCarpet", new Color(.62f, .05f, .07f), .08f, 0f, Desaturated(Tex(WpTex + "Carpet001", "_Color"), "CarpetWeave_v1", 0f, .78f, .45f), Tex(WpTex + "Carpet001", "_NormalGL"), null, .5f);
            Pave(set, red, x - 1.2f, -48f, x + 1.2f, -36f, .03f);
            for (float z = -47.5f; z <= -36.5f; z += 1.6f)
                foreach (int s in new[] { -1, 1 }) set[gold].Lathe(new Vector3(x + s * 1.6f, 0, z), new[] { new Vector2(.14f, 0f), new Vector2(.03f, .04f), new Vector2(.03f, .9f), new Vector2(.06f, .95f), new Vector2(0f, 1f) }, 8, false, false);
            // The valet lot: asphalt with bays and rows of the guests' cars (cover), the valet kiosk.
            var v = L.ValetLot;
            Pave(set, asphalt, v.minX, v.minZ, v.maxX, v.maxZ, .01f);
            for (int i = 0; i < 7; i++)
            {
                float bx = v.minX + 1.5f + i * 3.4f;
                set[roadPaint].Box(new Vector3(bx, .02f, v.minZ + 3f), new Vector3(.1f, .01f, 5f)); set[roadPaint].Box(new Vector3(bx, .02f, v.maxZ - 3f), new Vector3(.1f, .01f, 5f));
            }
            int m = 0;
            for (int i = 0; i < 6; i++)
            {
                if (i % 3 != 1) Car(root, CarModels[m++ % CarModels.Length], new Vector3(v.minX + 3.2f + i * 3.4f, 0, v.minZ + 3f), 0f, 4.6f);
                if (i % 2 == 0) Car(root, CarModels[m++ % CarModels.Length], new Vector3(v.minX + 3.2f + i * 3.4f, 0, v.maxZ - 3f), 180f, 4.6f);
            }
            // The kiosk: a walnut podium with a brass band and a tray of keys, under a canvas roof on four thin posts.
            var kiosk = new Vector3(v.maxX - 1.5f, 0f, (v.minZ + v.maxZ) * .5f);
            set[doorWood].Bevel(kiosk + Vector3.up * .55f, new Vector3(1.1f, 1.1f, 1.5f), Quaternion.identity, .03f);
            set[brass].Box(kiosk + Vector3.up * .98f, new Vector3(1.13f, .04f, 1.53f));
            set[blackPaint].Bevel(kiosk + Vector3.up * 1.13f, new Vector3(1.24f, .05f, 1.64f), Quaternion.identity, .01f);
            set[brass].Box(kiosk + Vector3.up * 1.17f, new Vector3(.5f, .03f, .7f));
            foreach (int a in new[] { -1, 1 })
                foreach (int b in new[] { -1, 1 }) set[blackPaint].Box(kiosk + new Vector3(a * .72f, 1.25f, b * .92f), new Vector3(.05f, 2.5f, .05f));
            set[canvas].Bevel(kiosk + Vector3.up * 2.53f, new Vector3(1.9f, .08f, 2.3f), Quaternion.identity, .02f);
            boxes.Add((kiosk + Vector3.up * .6f, new Vector3(1.2f, 1.2f, 1.6f), Quaternion.identity));
            YardMarker(new Vector3(v.minX + 8f, 0, (v.minZ + v.maxZ) * .5f));
            // The catering corner: two food trucks, a restroom trailer, crates.
            var c = L.Catering;
            Pave(set, gravel, c.minX, c.minZ, c.maxX, c.maxZ, .01f);
            Car(root, "truck", new Vector3(c.minX + 4f, 0, c.minZ + 8f), 90f, 7f);
            Car(root, "truck", new Vector3(c.maxX - 5f, 0, c.maxZ - 6f), 0f, 7f);
            var trailer = Mat("RestroomTrailer", new Color(.94f, .94f, .92f), .35f);
            set[trailer].Bevel(new Vector3(c.minX + 13f, 1.4f, c.minZ + 4f), new Vector3(7f, 2.6f, 2.6f), Quaternion.identity, .1f);
            boxes.Add((new Vector3(c.minX + 13f, 1.4f, c.minZ + 4f), new Vector3(7f, 2.8f, 2.6f), Quaternion.identity));
            // The trailer's dressing: a dark skirt, a navy stripe, three doors with their step along the yard side, roof vents.
            var trailerAt = new Vector3(c.minX + 13f, 0f, c.minZ + 4f);
            var trailerNavy = Mat("TrailerNavy", new Color(.07f, .1f, .2f), .4f);
            set[blackPaint].Box(trailerAt + Vector3.up * .2f, new Vector3(6.9f, .4f, 2.5f));
            set[trailerNavy].Box(trailerAt + Vector3.up * 2.35f, new Vector3(7.02f, .14f, 2.62f));
            foreach (float dx in new[] { -2.2f, 0f, 2.2f })
            {
                var door = trailerAt + new Vector3(dx, 1.5f, 1.31f);
                set[trailerNavy].Box(door, new Vector3(.86f, 1.9f, .03f));
                set[whitePaint].Box(door + new Vector3(0f, .62f, .02f), new Vector3(.26f, .26f, .01f));
                set[chrome].Box(door + new Vector3(.32f, -.05f, .03f), new Vector3(.03f, .16f, .03f));
                set[chrome].Cylinder(trailerAt + new Vector3(dx + 1.05f, 2.7f, 0f), .09f, .22f, 8);
            }
            set[iron].Box(trailerAt + new Vector3(0f, .46f, 1.82f), new Vector3(6.6f, .08f, 1f));
            set[iron].Box(trailerAt + new Vector3(0f, .22f, 2.42f), new Vector3(1.6f, .06f, .36f));
            boxes.Add((trailerAt + new Vector3(0f, .25f, 1.82f), new Vector3(6.6f, .5f, 1f), Quaternion.identity));
            var crate = Mat("Crate", new Color(.55f, .42f, .28f), .3f);
            foreach (var p in new[] { new Vector3(c.minX + 9f, 0, c.maxZ - 4f), new Vector3(c.minX + 10.3f, 0, c.maxZ - 4.3f), new Vector3(c.minX + 9.6f, 1f, c.maxZ - 4.1f), new Vector3(c.maxX - 3f, 0, c.minZ + 13f) })
            {
                set[crate].Bevel(p + Vector3.up * .5f, new Vector3(1.1f, 1f, 1.1f), Quaternion.Euler(0, Rand(-12f, 12f), 0), .03f);
                boxes.Add((p + Vector3.up * .5f, new Vector3(1.1f, 1f, 1.1f), Quaternion.identity));
            }
            YardMarker(new Vector3(c.minX + 8f, 0, c.minZ + 12f));
            Pickup("Catering_Bat", PickupItemType.BaseballBat, new Vector3(c.minX + 10f, .78f, c.minZ + 12f));
            Emit(set, root, "Palm Dr and the lots");
            Colliders(root, "Palm Dr and the lots", boxes);
        }
    }
}
#endif
