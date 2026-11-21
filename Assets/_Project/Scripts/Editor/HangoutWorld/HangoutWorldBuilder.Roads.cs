#if UNITY_EDITOR
using System.Collections.Generic;
using ProjectHollywood.Editor.FreakwoodHills;
using UnityEngine;
using UnityEngine.Rendering;
using W = ProjectHollywood.Gameplay.HangoutWorldLayout;

namespace ProjectHollywood.Editor.HangoutWorld
{
    // The paved world: the four roads (carriageway, shoulders out of town, kerbs and sidewalks in town, lane lines), the Loop
    // (four lanes), the avenues from Four Corners out to it, reflector posts along the open road, street lamps in the towns,
    // and a distance board every kilometre. Collision is one flat mesh per 200 m piece of carriageway (sphere wheels roll
    // over its seams), plus the sidewalks' own. Paved colliders are named "asphalt" or "concrete" so hangout cars find them.
    public static partial class HangoutWorldBuilder
    {
        const float KerbHeight = .15f, LineLift = .022f, PieceLength = 200f;

        /// <summary>A cross-section along a street: centre, right (level, unit), how far along, and the paved shape there.</summary>
        struct Frame
        {
            public Vector3 c, right; public float s, width; public bool town, snow, bridge; public float edge;   // edge: shoulder or sidewalk width
        }

        static void Roads()
        {
            foreach (var road in W.Roads)
            {
                var frames = new List<Frame>();
                float from = W.LoopWidth * .5f + W.LoopShoulder;
                for (float s = from; s <= road.length + .01f; s += W.SampleStep)
                {
                    float at = Mathf.Min(s, road.length);
                    var land = road.LandAt(at);
                    bool town = W.Info(land).town;
                    bool snow = W.Info(land).snow;
                    bool onBridge = Mathf.Abs(at - road.bridge.s) < road.bridge.span * .5f + 8f;
                    frames.Add(new Frame { c = road.PointAt(at), right = road.Right(at), s = at, width = road.WidthAt(at), town = town, snow = snow, bridge = onBridge, edge = town ? W.Sidewalk : W.Shoulder });
                }
                Street(frames, road.destinationLabel.Replace(" ", ""), true, true);
                RoadFurniture(road);
            }
            // The avenues: Four Corners' sides out to the Loop's inner edge.
            float loopIn = W.LoopRadius - W.LoopWidth * .5f - W.LoopShoulder;
            Avenue("North avenue", new Vector3(0f, 0f, W.SquareHalf), new Vector3(0f, 0f, loopIn));
            Avenue("South avenue", new Vector3(0f, 0f, -W.SquareHalf), new Vector3(0f, 0f, -loopIn));
            Avenue("East avenue", new Vector3(W.SquareHalf, 0f, 0f), new Vector3(W.LoopRadius * 2f - W.LoopWidth * .5f - W.LoopShoulder, 0f, 0f));
            Avenue("West avenue", new Vector3(-W.SquareHalf, 0f, 0f), new Vector3(-(W.LoopRadius * 2f - W.LoopWidth * .5f - W.LoopShoulder), 0f, 0f));
            Loop();
            SpeedTrap();
            FlushLamps("Roads");
        }

        static void Avenue(string name, Vector3 a, Vector3 b)
        {
            var frames = new List<Frame>();
            var dir = (b - a).normalized; var right = new Vector3(dir.z, 0f, -dir.x);
            float length = Vector3.Distance(a, b);
            for (float s = 0f; s <= length + .01f; s += W.SampleStep)
                frames.Add(new Frame { c = a + dir * Mathf.Min(s, length), right = right, s = s, width = W.AvenueWidth, town = true, edge = W.Sidewalk });
            Street(frames, "Hub", false, false);
            // Lamps both sides, every 30 m, all real (the hub is where people gather).
            for (float s = 10f; s < length - 6f; s += 30f)
                foreach (int side in new[] { -1, 1 })
                {
                    var foot = a + dir * (s + (side > 0 ? 15f : 0f)) + right * side * (W.AvenueWidth * .5f + W.Sidewalk - .7f);
                    Lamp(lampsRoot, foot, YawOf(-right * side), true);
                }
        }

        static void Loop()
        {
            var frames = new List<Frame>();
            int steps = Mathf.CeilToInt(1645f / W.SampleStep);
            for (int k = 0; k <= steps; k++)
            {
                float t = k / (float)steps * 4f;
                var p = WorldMapTextureLoop(t); var q = WorldMapTextureLoop(Mathf.Min(4f, t + .01f)); if (k == steps) q = WorldMapTextureLoop(.01f);
                var fwd = (q - p); fwd.y = 0f; fwd.Normalize();
                frames.Add(new Frame { c = p, right = new Vector3(fwd.z, 0f, -fwd.x), s = k * W.SampleStep, width = W.LoopWidth, town = false, edge = W.LoopShoulder });
            }
            Street(frames, "Loop", true, true, lanes: 4);
            // Lamps round the inside of the Loop, every 55 m; real lights on every other one.
            for (int k = 0; k < frames.Count; k += 11)
            {
                var f = frames[k];
                var inward = -f.right; if (Vector3.Dot(inward, -f.c) < 0f) inward = f.right;
                Lamp(lampsRoot, f.c + inward * (W.LoopWidth * .5f + W.LoopShoulder + .8f), YawOf(-inward), k % 22 == 0);
            }
        }

        static Vector3 WorldMapTextureLoop(float t) => ProjectHollywood.Gameplay.WorldMapTexture.LoopPoint(t);

        static float YawOf(Vector3 v) => Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg;

        // A street from its cross-sections: render pieces of PieceLength metres, a flat collider per piece.
        static void Street(List<Frame> frames, string container, bool markings, bool centreLine, int lanes = 2)
        {
            var parent = Group(roadsRoot, "Street " + container + " " + frames[0].c.ToString("0"));
            int per = Mathf.RoundToInt(PieceLength / W.SampleStep);
            for (int start = 0; start < frames.Count - 1; start += per)
            {
                int end = Mathf.Min(frames.Count - 1, start + per);
                var set = new GeoSet(4f);
                var collide = new List<Vector3>(); var collideTris = new List<int>();
                var walk = new List<Vector3>(); var walkTris = new List<int>();
                for (int i = start; i < end; i++)
                {
                    var a = frames[i]; var b = frames[i + 1];
                    StreetSection(set, a, b, collide, collideTris, walk, walkTris);
                    if (markings) Markings(set, a, b, i, centreLine, lanes);
                }
                var piece = Group(parent, $"Piece {start / per}");
                Emit(set, piece, $"{container} street {frames[start].c.x:0},{frames[start].c.z:0}", "Streets_" + container);
                AddCollider(piece, "Road asphalt", collide, collideTris, "Streets_" + container);
                if (walk.Count > 0) AddCollider(piece, "Sidewalk concrete", walk, walkTris, "Streets_" + container);
            }
        }

        static void AddCollider(Transform parent, string name, List<Vector3> v, List<int> t, string container)
        {
            if (t.Count == 0) return;
            var mesh = new Mesh { indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(v); mesh.SetTriangles(t, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            Queue(mesh, container, name.Replace(" ", "_") + "_collision");
            MeshCollider(parent, name, mesh);
        }

        static void AddQuad(List<Vector3> v, List<int> t, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            // a,b on the near cross-section (left to right), d,c on the far one: two triangles facing up.
            int i = v.Count; v.Add(a); v.Add(b); v.Add(c); v.Add(d);
            t.Add(i); t.Add(i + 3); t.Add(i + 2); t.Add(i); t.Add(i + 2); t.Add(i + 1);
        }

        static void StreetSection(GeoSet set, Frame a, Frame b, List<Vector3> collide, List<int> collideTris, List<Vector3> walk, List<int> walkTris)
        {
            Vector3 up = Vector3.up;
            Vector3 L(Frame f, float x, float y = 0f) => f.c + f.right * x + Vector3.up * y;
            float ha = a.width * .5f, hb = b.width * .5f;
            // Carriageway.
            set[asphalt].Quad(L(a, -ha), L(b, -hb), L(b, hb), L(a, ha), up);
            if (!a.town || !b.town)
            {
                // Shoulders, a touch below the carriageway, and part of the same flat collider; plus a sloped gravel verge
                // skirt tucking into the ground off bridges so the road edge never floats on hills or causeways.
                float ea = ha + W.Shoulder, eb = hb + W.Shoulder;
                var shMat = (a.snow && b.snow) ? shoulderSnow : shoulder;
                set[shMat].Quad(L(a, -ea, -.02f), L(b, -eb, -.02f), L(b, -hb), L(a, -ha), up);
                set[shMat].Quad(L(a, ha), L(b, hb), L(b, eb, -.02f), L(a, ea, -.02f), up);
                if (!a.bridge && !b.bridge)
                {
                    float sa = ea + 1.35f, sb = eb + 1.35f;
                    var vergeMat = (a.snow && b.snow) ? snowMat : gravel;
                    var nL = (-a.right * .35f + up).normalized;
                    var nR = (a.right * .35f + up).normalized;
                    set[vergeMat].Quad(L(a, -sa, -.34f), L(b, -sb, -.34f), L(b, -eb, -.02f), L(a, -ea, -.02f), nL);
                    set[vergeMat].Quad(L(a, ea, -.02f), L(b, eb, -.02f), L(b, sb, -.34f), L(a, sa, -.34f), nR);
                }
                AddQuad(collide, collideTris, L(a, -ea, -.02f), L(a, ea, -.02f), L(b, eb, -.02f), L(b, -eb, -.02f));
                return;
            }
            AddQuad(collide, collideTris, L(a, -ha), L(a, ha), L(b, hb), L(b, -hb));
            // Town: kerbs and raised sidewalks either side (frosted winter concrete in snowy districts).
            var swMat = (a.snow && b.snow) ? sidewalkSnow : sidewalk;
            foreach (int side in new[] { -1, 1 })
            {
                float ka = ha * side, kb = hb * side, oa = (ha + a.edge) * side, ob = (hb + b.edge) * side;
                var outward = (a.right * side);
                // Kerb face.
                set[kerb].Quad(L(a, ka), L(a, ka, KerbHeight), L(b, kb, KerbHeight), L(b, kb), -outward);
                // Sidewalk top.
                if (side < 0) set[swMat].Quad(L(a, oa, KerbHeight), L(b, ob, KerbHeight), L(b, kb, KerbHeight), L(a, ka, KerbHeight), up);
                else set[swMat].Quad(L(a, ka, KerbHeight), L(b, kb, KerbHeight), L(b, ob, KerbHeight), L(a, oa, KerbHeight), up);
                // Outer face down into the ground.
                set[kerb].Quad(L(a, oa, KerbHeight), L(a, oa, -.3f), L(b, ob, -.3f), L(b, ob, KerbHeight), outward);
                if (side < 0) AddQuad(walk, walkTris, L(a, oa, KerbHeight), L(a, ka, KerbHeight), L(b, kb, KerbHeight), L(b, ob, KerbHeight));
                else AddQuad(walk, walkTris, L(a, ka, KerbHeight), L(a, oa, KerbHeight), L(b, ob, KerbHeight), L(b, kb, KerbHeight));
            }
        }

        // Lane lines: a double yellow down the middle (dashed white lane lines on the four-lane Loop), white edge lines.
        static void Markings(GeoSet set, Frame a, Frame b, int index, bool centre, int lanes)
        {
            Vector3 L(Frame f, float x) => f.c + f.right * x + Vector3.up * LineLift;
            void Line(Material m, float x, float w) => set[m].Quad(L(a, x - w * .5f), L(b, x - w * .5f), L(b, x + w * .5f), L(a, x + w * .5f), Vector3.up);
            if (centre) { Line(lineYellow, -.16f, .12f); Line(lineYellow, .16f, .12f); }
            float ha = a.width * .5f - .3f;
            Line(lineWhite, -ha, .14f); Line(lineWhite, ha, .14f);
            if (lanes == 4 && index % 4 < 2) { Line(lineWhite, -a.width * .25f, .12f); Line(lineWhite, a.width * .25f, .12f); }
        }

        // Along a road: reflector posts out of town, street lamps in town, a distance board every kilometre, and the gantry
        // where it leaves the Loop.
        static void RoadFurniture(W.Road road)
        {
            var posts = new GeoSet(1f);
            string label = road.destinationLabel;
            for (float s = 30f; s < road.length - W.ApproachLength; s += 50f)
            {
                if (road.TownAt(s)) continue;
                if (Mathf.Abs(s - road.bridge.s) < road.bridge.span * .5f + 10f) continue;
                foreach (int side in new[] { -1, 1 })
                {
                    var foot = road.PointAt(s) + road.Right(s) * side * (road.WidthAt(s) * .5f + W.Shoulder + .7f);
                    foot.y = Mathf.Min(road.PointAt(s).y - .04f, W.GroundHeight(foot.x, foot.z) + .05f);
                    float postYaw = road.HeadingAt(s);
                    var fwd = road.Forward(s);
                    posts[postMetal].Box(foot + Vector3.up * .48f, new Vector3(.08f, 1.16f, .055f), postYaw);
                    posts[iron].Box(foot + Vector3.up * 1.07f, new Vector3(.095f, .04f, .07f), postYaw);
                    var refl = side > 0 ? glowRed : glowWhite;
                    posts[refl].Box(foot + Vector3.up * .88f - fwd * .034f, new Vector3(.065f, .16f, .016f), postYaw);
                    posts[refl].Box(foot + Vector3.up * .88f + fwd * .034f, new Vector3(.065f, .16f, .016f), postYaw);
                }
            }
            Emit(posts, Group(landsRoot, road.destinationLabel + " reflector posts"), road.destinationLabel + " reflector posts", "Furniture_" + label.Replace(" ", ""), ShadowCastingMode.Off);

            // Town lamps: both sides, staggered, every 34 m; a real light on every third.
            int lamp = 0;
            for (float s = 20f; s < road.length; s += 17f)
            {
                if (!road.TownAt(s)) continue;
                int side = (lamp % 2 == 0) ? 1 : -1;
                var foot = road.PointAt(s) + road.Right(s) * side * (road.WidthAt(s) * .5f + W.Sidewalk - .7f);
                Lamp(lampsRoot, foot + Vector3.up * KerbHeight, YawOf(-road.Right(s) * side), lamp % 3 == 0);
                lamp++;
            }

            // Distance boards: right-hand side, every kilometre.
            for (float km = 1f; km * 1000f < road.RouteLength - 400f; km += 1f)
            {
                float s = km * 1000f - road.avenueLength;
                if (s < 60f || road.TownAt(s) && km < 2f) continue;
                float left = (road.RouteLength - km * 1000f) / 1000f;
                var right = road.Right(s);
                var foot = road.PointAt(s) + right * (road.WidthAt(s) * .5f + (road.TownAt(s) ? W.Sidewalk + 1f : W.Shoulder + 2.5f));
                Board(signsRoot, foot, road.HeadingAt(s) + 180f, $"{label}  {left:0} KM", road.mapName);
            }

            // The gantry where the road leaves the Loop: concrete footings, twin-chord steel truss, framed green sign.
            float g = 40f;
            var gc = road.PointAt(g); var gr = road.Right(g); var gf = road.Forward(g);
            float gYaw = road.HeadingAt(g);
            float span = road.WidthAt(g) * .5f + W.Sidewalk + 1f;
            var gantry = new GeoSet(1f);
            foreach (int side in new[] { -1, 1 })
            {
                var post = gc + gr * side * span;
                gantry[concrete].Box(post + Vector3.up * .35f, new Vector3(.95f, .7f, .95f), gYaw);
                gantry[steel].Box(post + Vector3.up * 4.0f, new Vector3(.36f, 7.6f, .36f), gYaw);
            }
            // Truss beam: lower and upper chords plus diagonal web struts across the carriageway.
            gantry[steel].Box(gc + Vector3.up * 6.75f, new Vector3(span * 2f + .5f, .24f, .32f), gYaw);
            gantry[steel].Box(gc + Vector3.up * 7.65f, new Vector3(span * 2f + .5f, .24f, .32f), gYaw);
            int gPanels = 8;
            for (int k = 0; k <= gPanels; k++)
            {
                float u = Mathf.Lerp(-span, span, k / (float)gPanels);
                gantry[steel].Box(gc + gr * u + Vector3.up * 7.2f, new Vector3(.12f, .92f, .18f), gYaw);
                if (k < gPanels)
                {
                    float u2 = Mathf.Lerp(-span, span, (k + 1) / (float)gPanels);
                    var pa = gc + gr * u + Vector3.up * (k % 2 == 0 ? 6.78f : 7.62f);
                    var pb = gc + gr * u2 + Vector3.up * (k % 2 == 0 ? 7.62f : 6.78f);
                    var along = pb - pa;
                    gantry[steel].Box((pa + pb) * .5f, new Vector3(.1f, .1f, along.magnitude), Quaternion.LookRotation(along.normalized), true, true);
                }
            }
            gantry[steel].Box(gc + Vector3.up * 7.9f - gf * .22f, new Vector3(9.35f, 2.5f, .14f), gYaw);
            gantry[signPaint].Box(gc + Vector3.up * 7.9f - gf * .29f, new Vector3(9.15f, 2.32f, .04f), gYaw);
            gantry[signGreen].Box(gc + Vector3.up * 7.9f - gf * .32f, new Vector3(8.92f, 2.1f, .04f), gYaw);
            // Catwalk & two sign down-lamp fixtures (emissive).
            gantry[iron].Box(gc + Vector3.up * 6.55f - gf * .85f, new Vector3(8.4f, .08f, .7f), gYaw);
            foreach (float lx in new[] { -2.6f, 2.6f })
            {
                gantry[iron].Box(gc + gr * lx + Vector3.up * 6.68f - gf * 1.15f, new Vector3(.42f, .16f, .3f), gYaw);
                gantry[glowSignSoft].Box(gc + gr * lx + Vector3.up * 6.74f - gf * 1.05f, new Vector3(.32f, .08f, .18f), gYaw);
            }
            Emit(gantry, signsRoot, road.name + " gantry", "Signs");
            // Read by traffic leaving the hub: the text's back faces the way they drive.
            float yaw = gYaw;
            var face = gc + Vector3.up * 8.25f - gf * .40f;
            SignText(signsRoot, road.name, face, yaw, .07f, Color.white);
            SignText(signsRoot, $"{road.mapName} · {road.RouteLength / 1000f:0.0} KM", face - Vector3.up * .8f, yaw, .05f, new Color(1f, .9f, .5f));
        }

        // The speed trap on the Loop's south straight (SpeedTrapRules): a checkered line across the road, a gantry over it with a
        // black board read both ways (SPEED TRAP, the record, the last car; SpeedTrapBoard keeps the lines current), a camera
        // over each direction's lanes facing the cars coming at it, and a warning board on the way in from the west bend.
        static void SpeedTrap()
        {
            var parent = Group(signsRoot, "Speed trap");
            float x = ProjectHollywood.Gameplay.SpeedTrapRules.LineX, z = ProjectHollywood.Gameplay.SpeedTrapRules.LineZ;
            var c = new Vector3(x, 0f, z);
            float roadHalf = W.LoopWidth * .5f + W.LoopShoulder;
            var set = new GeoSet(1f);
            // The line: two rows of half-metre black and white squares across the carriageway, just over the lane lines.
            const float sq = .5f, lift = LineLift + .012f;
            for (int row = 0; row < 2; row++)
                for (int k = 0; k * sq < W.LoopWidth - .01f; k++)
                {
                    float x0 = x - sq + row * sq, z0 = z - W.LoopWidth * .5f + k * sq;
                    var m = (k + row) % 2 == 0 ? lineWhite : black;
                    set[m].Quad(new Vector3(x0, lift, z0), new Vector3(x0, lift, z0 + sq), new Vector3(x0 + sq, lift, z0 + sq), new Vector3(x0 + sq, lift, z0), Vector3.up);
                }
            // The gantry: stepped concrete footings, paired steel truss columns, open twin-chord overhead steel truss with X-bracing, and framed board.
            float span = roadHalf + 2f;
            foreach (int side in new[] { -1, 1 })
            {
                var post = c + Vector3.forward * side * span;
                set[concrete].Box(post + Vector3.up * .35f, new Vector3(1.1f, .7f, 1.1f));
                set[darkStone].Box(post + Vector3.up * .74f, new Vector3(1.2f, .10f, 1.2f));
                set[steel].Box(post + Vector3.up * 4.1f, new Vector3(.42f, 7.6f, .42f));
                // Base gusset flange.
                set[iron].Box(post + Vector3.up * .92f, new Vector3(.62f, .26f, .62f));
            }
            // Twin-chord steel truss span across the Loop carriageway (running along Z).
            set[steel].Box(c + Vector3.up * 6.95f, new Vector3(.36f, .24f, span * 2f + .6f));
            set[steel].Box(c + Vector3.up * 7.80f, new Vector3(.36f, .24f, span * 2f + .6f));
            const int stPanels = 8;
            for (int k = 0; k <= stPanels; k++)
            {
                float z0 = Mathf.Lerp(-span, span, k / (float)stPanels);
                set[steel].Box(c + Vector3.forward * z0 + Vector3.up * 7.38f, new Vector3(.20f, .86f, .14f));
                if (k < stPanels)
                {
                    float z1 = Mathf.Lerp(-span, span, (k + 1) / (float)stPanels);
                    var pa = c + Vector3.forward * z0 + Vector3.up * (k % 2 == 0 ? 7.0f : 7.75f);
                    var pb = c + Vector3.forward * z1 + Vector3.up * (k % 2 == 0 ? 7.75f : 7.0f);
                    var along = pb - pa;
                    set[steel].Box((pa + pb) * .5f, new Vector3(.12f, .12f, along.magnitude), Quaternion.LookRotation(along.normalized), true, true);
                }
            }
            foreach (int side in new[] { -1, 1 })
                Box(parent, "Speed trap post", c + Vector3.forward * side * span + Vector3.up * 3.9f, new Vector3(.5f, 7.8f, .5f));
            var boardC = c + Vector3.up * 9.25f;
            set[steel].Box(boardC, new Vector3(.34f, 2.76f, 9.86f));
            set[signBoard].Box(boardC, new Vector3(.38f, 2.58f, 9.6f));
            foreach (int edge in new[] { -1, 1 }) set[lineYellow].Box(boardC + Vector3.up * edge * 1.36f, new Vector3(.42f, .09f, 9.88f));
            // Cameras: eastbound cars keep to the south lanes and meet the camera facing west; westbound the other way.
            var lensOff = new GeoSet(1f); var lensOn = new GeoSet(1f);
            foreach (int dir in new[] { 1, -1 })
            {
                var housing = c + Vector3.up * 6.55f + Vector3.forward * (-dir * W.LoopWidth * .25f);
                set[steel].Box(housing, new Vector3(1.06f, .52f, .58f));
                set[iron].Box(housing - Vector3.right * dir * .56f + Vector3.up * .24f, new Vector3(.22f, .06f, .62f));   // sun visor hood
                set[iron].Box(housing + Vector3.up * .46f, new Vector3(.14f, .46f, .14f));
                set[glowRed].Box(housing - Vector3.right * dir * .54f + Vector3.forward * .18f + Vector3.up * .14f, new Vector3(.04f, .07f, .07f));   // active status LED
                var face = housing - Vector3.right * dir * .54f;
                lensOff[glass].Box(face, new Vector3(.04f, .28f, .34f));
                lensOn[glowWhite].Box(face - Vector3.right * dir * .01f, new Vector3(.04f, .3f, .36f));
            }
            Emit(set, parent, "Speed trap", "Signs");
            var offs = Emit(lensOff, parent, "Speed trap lens", "Signs", ShadowCastingMode.Off);
            var ons = Emit(lensOn, parent, "Speed trap flash", "Signs", ShadowCastingMode.Off);
            // The lit lenses show only during a flash (SpeedTrapBoard).
            foreach (var on in ons) on.SetActive(false);
            // The board's lines, both faces: each read by the traffic coming at it (the text's back faces the way they drive).
            var records = new List<TextMesh>(); var lasts = new List<TextMesh>();
            foreach (int dir in new[] { 1, -1 })
            {
                float yaw = dir > 0 ? 90f : 270f;
                var face = boardC - Vector3.right * dir * .22f;
                SignText(parent, "SPEED TRAP", face + Vector3.up * .78f, yaw, .17f, new Color(1f, .82f, .3f));
                records.Add(SignText(parent, "RECORD  ---", face - Vector3.up * .02f, yaw, .105f, Color.white));
                lasts.Add(SignText(parent, "FLOOR IT DOWN THE STRAIGHT", face - Vector3.up * .78f, yaw, .088f, new Color(1f, .62f, .32f)));
            }
            var board = parent.gameObject.AddComponent<ProjectHollywood.Gameplay.SpeedTrapBoard>();
            board.recordLines = records.ToArray(); board.lastLines = lasts.ToArray();
            board.lensesOff = offs.ToArray(); board.lensesOn = ons.ToArray();
            board.flashPoint = c + Vector3.up * 6.5f;
            // Warning on the way in from the west bend, on the eastbound side.
            Board(parent, new Vector3(x - 200f, 0f, z - (roadHalf + 2.5f)), 270f, "SPEED TRAP  200 M", "FLOOR IT · BEAT THE RECORD");
            log.Add($"speed trap: line at x {x:0}, board and cameras over the Loop's south straight");
        }

        // A framed green highway board on two steel posts with concrete footings, rear stringers, and a hooded night light bar.
        static void Board(Transform parent, Vector3 foot, float facingYaw, string line1, string line2)
        {
            var set = new GeoSet(1f);
            var f = Quaternion.Euler(0f, facingYaw, 0f) * Vector3.forward; var r = new Vector3(f.z, 0f, -f.x);
            foreach (int side in new[] { -1, 1 })
            {
                var p = foot + r * side * 1.4f;
                set[concrete].Box(p + Vector3.up * .08f, new Vector3(.36f, .38f, .36f), facingYaw);
                set[postMetal].Box(p + Vector3.up * 1.72f, new Vector3(.12f, 3.64f, .12f), facingYaw);
            }
            // Rear horizontal mounting channels & framed reflective sign board.
            foreach (float ry in new[] { 2.68f, 3.52f })
                set[iron].Box(foot + Vector3.up * ry - f * .15f, new Vector3(3.3f, .10f, .08f), facingYaw);
            set[steel].Box(foot + Vector3.up * 3.1f - f * .09f, new Vector3(3.78f, 1.66f, .09f), facingYaw);
            set[signPaint].Box(foot + Vector3.up * 3.1f - f * .04f, new Vector3(3.60f, 1.48f, .02f), facingYaw);
            set[signGreen].Box(foot + Vector3.up * 3.1f - f * .018f, new Vector3(3.44f, 1.32f, .02f), facingYaw);
            // Overhead hooded sign-lamp bar illuminating the board softly at night.
            foreach (float lx in new[] { -1.1f, 1.1f })
                set[iron].Box(foot + r * lx + Vector3.up * 3.98f + f * .22f, new Vector3(.06f, .06f, .52f), facingYaw);
            set[iron].Box(foot + Vector3.up * 4.02f + f * .46f, new Vector3(2.8f, .10f, .18f), facingYaw);
            set[glowSignSoft].Box(foot + Vector3.up * 3.95f + f * .44f, new Vector3(2.5f, .05f, .10f), facingYaw);
            Emit(set, parent, "Distance board " + line1, "Signs", ShadowCastingMode.Off);
            SignText(parent, line1, foot + Vector3.up * 3.36f + f * .03f, facingYaw + 180f, .056f, Color.white);
            SignText(parent, line2, foot + Vector3.up * 2.78f + f * .03f, facingYaw + 180f, .048f, new Color(.88f, .92f, .88f));
        }
    }
}
#endif
