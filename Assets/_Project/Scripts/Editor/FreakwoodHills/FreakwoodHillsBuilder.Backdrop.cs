#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using L = ProjectHollywood.Gameplay.FreakwoodHillsLayout;

namespace ProjectHollywood.Editor.FreakwoodHills
{
    // Everything past the hedge (render only, no collision, no shadows from the far parts): the hills, rising highest to the
    // north-east where the FREAKWOOD sign stands on the slope with the radio tower on the peak behind it, hillside villas dotted
    // over them, the Bel Air hills lower to the west and a low ridge far off south and east; palms lining the streets outside;
    // the roads running on out of the four gates; low city blocks east and south and a far cluster of towers.
    public static partial class FreakwoodHillsBuilder
    {
        /// <summary>The sign's middle (its letters run along x), and its letters' height.</summary>
        static readonly Vector3 SignCentre = new Vector3(118f, 0f, 198f);
        const float SignLetter = 14f;

        static float HillHeight(float x, float z)
        {
            float r = Mathf.Max(Mathf.Abs(x), Mathf.Abs(z));
            if (r < L.Fence + 6f) return -.05f;
            float n = Mathf.PerlinNoise(x * .009f + 13f, z * .009f + 7f), n2 = Mathf.PerlinNoise(x * .035f + 3f, z * .035f + 41f);
            float rise = Mathf.SmoothStep(0f, 1f, (r - L.Fence - 6f) / 40f);
            // North: the hills start past the streets beyond the hedge and climb gently to a ridge, which rises to Mount
            // Freakwood in the north-east: the sign on its south face, the tower on top.
            float north = Mathf.SmoothStep(0f, 1f, (z - 120f) / 180f) * (35f + n * 25f);
            float dx = (x - 150f) / 100f, dz = (z - 252f) / 80f;
            float peak = 82f * Mathf.Exp(-(dx * dx + dz * dz) * .5f);
            // West: the Bel Air hills, low and rounded, well back.
            float west = Mathf.SmoothStep(0f, 1f, (-x - 150f) / 170f) * (22f + n * 20f);
            // Far south and east: a low ridge on the horizon.
            float far = Mathf.SmoothStep(0f, 1f, (r - 320f) / 100f) * (14f + n * 18f);
            float h = Mathf.Max(Mathf.Max(north + peak * Mathf.SmoothStep(0f, 1f, (z - 110f) / 60f), west), far);
            h += n2 * 2.5f * Mathf.SmoothStep(0f, 1f, h / 8f);
            // The roads out of the gates run out on the flat for their first stretch.
            float road = Mathf.Min(Mathf.Min(z < -L.Fence ? Mathf.Abs(x - L.ChateauX) : 999f, x < -L.Fence ? Mathf.Abs(z) : 999f),
                                   Mathf.Min(x > L.Fence ? Mathf.Abs(z) : 999f, z > L.Fence ? Mathf.Abs(x - L.ChateauX) : 999f));
            if (r < L.Fence + 70f) h *= Mathf.SmoothStep(0f, 1f, (road - 7f) / 10f);
            return -.05f + h * rise;
        }

        static void Backdrop()
        {
            Hills();
            FreakwoodSign();
            RadioTower();
            HillsideVillas();
            OutsideStreets();
            Skyline();
        }

        static void Hills()
        {
            var root = Group(backdropRoot, "The hills");
            // One smooth heightfield (shared vertices, so the slopes shade softly), cut out inside the fence; chaparral in
            // the gullies and on the steeper faces, dry golden grass elsewhere (two submeshes).
            const float spacing = 8f, half = 460f; int cells = Mathf.RoundToInt(half * 2 / spacing);
            var verts = new Vector3[(cells + 1) * (cells + 1)]; var uvs = new Vector2[verts.Length];
            for (int zi = 0; zi <= cells; zi++) for (int xi = 0; xi <= cells; xi++)
                {
                    float x = xi * spacing - half, z = zi * spacing - half;
                    verts[zi * (cells + 1) + xi] = new Vector3(x, HillHeight(x, z), z); uvs[zi * (cells + 1) + xi] = new Vector2(x, z) / 16f;
                }
            var grass = new List<int>(); var scrub = new List<int>();
            for (int zi = 0; zi < cells; zi++) for (int xi = 0; xi < cells; xi++)
                {
                    float cx = (xi + .5f) * spacing - half, cz = (zi + .5f) * spacing - half;
                    if (Mathf.Max(Mathf.Abs(cx), Mathf.Abs(cz)) < L.Fence + 2f) continue;
                    int a = zi * (cells + 1) + xi, b = a + 1, d = a + cells + 1, c = d + 1;
                    float slope = Mathf.Abs(verts[c].y - verts[a].y) + Mathf.Abs(verts[b].y - verts[d].y);
                    var list = Mathf.PerlinNoise(cx * .03f, cz * .03f) + slope * .08f > .75f ? scrub : grass;
                    list.AddRange(new[] { a, d, b, b, d, c });
                }
            var mesh = new Mesh { indexFormat = IndexFormat.UInt32 };
            mesh.vertices = verts; mesh.uv = uvs; mesh.subMeshCount = 2; mesh.SetTriangles(grass, 0); mesh.SetTriangles(scrub, 1);
            mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
            var go = new GameObject("Hills"); go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = Queue(mesh, "Hills");
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterials = new[] { hill, chaparral };
            mr.shadowCastingMode = ShadowCastingMode.Off; go.isStatic = true;
            // Clumps of scrub and trees on the slopes in view (shapes, no collision).
            var clumps = new GeoSet(8f);
            for (int i = 0; i < 1400; i++)
            {
                float a = Rand(-Mathf.PI, Mathf.PI), r = Rand(95f, 340f);
                var p = new Vector3(Mathf.Sin(a) * r, 0, Mathf.Cos(a) * r);
                if (Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.z)) < L.Fence + 12f) continue;
                p.y = HillHeight(p.x, p.z);
                if (p.y < 3f) continue;
                if (Mathf.Abs(p.x - SignCentre.x) < 58f && p.z > SignCentre.z - 45f && p.z < SignCentre.z + 10f) continue;   // the sign's face
                // Oaks and scrub gather in clusters (a second noise picks where).
                if (Mathf.PerlinNoise(p.x * .02f + 70f, p.z * .02f + 11f) < .42f) continue;
                float s = Rand(3f, 7.5f);
                clumps[chaparral].Blob(p + Vector3.up * s * .4f, new Vector3(s, s * .7f, s * .9f), 4, 7);
            }
            Emit(clumps, root, "Hill scrub", ShadowCastingMode.Off, false);
        }

        // ---------------------------------------------------------------- the sign

        // Nine free-standing letters of white sheet panels on the slope, each leaning back a little, on a lattice of scaffold
        // behind it (as the real one stands), slightly uneven in height. Letters drawn as strokes on a 5 x 7 grid.
        static readonly Dictionary<char, (float x0, float y0, float x1, float y1)[]> Strokes = new Dictionary<char, (float, float, float, float)[]>
        {
            ['F'] = new[] { (0f, 0f, 0f, 7f), (0f, 7f, 5f, 7f), (0f, 4f, 3.8f, 4f) },
            ['R'] = new[] { (0f, 0f, 0f, 7f), (0f, 7f, 4f, 7f), (4f, 7f, 5f, 6f), (5f, 6f, 5f, 4.5f), (5f, 4.5f, 4f, 3.6f), (4f, 3.6f, 0f, 3.6f), (2f, 3.6f, 5f, 0f) },
            ['E'] = new[] { (0f, 0f, 0f, 7f), (0f, 7f, 5f, 7f), (0f, 3.6f, 4f, 3.6f), (0f, 0f, 5f, 0f) },
            ['A'] = new[] { (0f, 0f, 2.5f, 7f), (2.5f, 7f, 5f, 0f), (1.1f, 2.6f, 3.9f, 2.6f) },
            ['K'] = new[] { (0f, 0f, 0f, 7f), (0f, 3f, 5f, 7f), (1.6f, 4.1f, 5f, 0f) },
            ['W'] = new[] { (0f, 7f, 1.2f, 0f), (1.2f, 0f, 2.5f, 4.6f), (2.5f, 4.6f, 3.8f, 0f), (3.8f, 0f, 5f, 7f) },
            ['O'] = new[] { (1f, 0f, 4f, 0f), (4f, 0f, 5f, 1f), (5f, 1f, 5f, 6f), (5f, 6f, 4f, 7f), (4f, 7f, 1f, 7f), (1f, 7f, 0f, 6f), (0f, 6f, 0f, 1f), (0f, 1f, 1f, 0f) },
            ['D'] = new[] { (0f, 0f, 0f, 7f), (0f, 7f, 3.4f, 7f), (3.4f, 7f, 5f, 5.4f), (5f, 5.4f, 5f, 1.6f), (5f, 1.6f, 3.4f, 0f), (3.4f, 0f, 0f, 0f) },
        };

        static void FreakwoodSign()
        {
            var root = Group(backdropRoot, "FREAKWOOD sign");
            var set = new GeoSet(4f);
            var white = Mat("SignWhite", new Color(.97f, .97f, .95f), .35f, 0f, null, null, new Color(.12f, .12f, .11f));
            var scaffold = Mat("SignScaffold", new Color(.35f, .36f, .38f), .3f, .5f);
            const string word = "FREAKWOOD";
            float unit = SignLetter / 7f, stroke = unit * 1.15f, pitch = unit * 7.6f;
            for (int i = 0; i < word.Length; i++)
            {
                float lx = SignCentre.x + (i - (word.Length - 1) * .5f) * pitch;
                float lz = SignCentre.z + Mathf.Abs(i - 4) * 2.2f + Mathf.Sin(i * 1.3f) * 1.5f;
                float ground = HillHeight(lx, lz) + SignLift(lx, lz, HillHeight(lx, lz));
                float scale = 1f + Mathf.Sin(i * 2.1f) * .04f;
                // The letter's frame: facing the map (south), leaning back 8 degrees, standing on the slope.
                var basePoint = new Vector3(lx, ground + .5f, lz);
                var rot = Quaternion.Euler(8f + Mathf.Sin(i) * 2f, Mathf.Sin(i * 3.1f) * 3f, 0f);   // top leaning back (north)
                Vector3 P(float gx, float gy, float depth = 0f) => basePoint + rot * new Vector3((gx - 2.5f) * unit * scale, gy * unit * scale, depth);
                foreach (var (x0, y0, x1, y1) in Strokes[word[i]])
                {
                    var a = P(x0, y0); var b = P(x1, y1);
                    var d = b - a; float len = d.magnitude;
                    var r = Quaternion.LookRotation(rot * Vector3.back, d / len) ;
                    set[white].Box((a + b) * .5f, new Vector3(stroke, len + stroke, .45f), r);
                }
                // Scaffold behind: posts down to the hill and two braces.
                foreach (float gx in new[] { .5f, 2.5f, 4.5f })
                {
                    var top = P(gx, 6.5f, 1.4f); var foot = new Vector3(top.x, HillHeight(top.x, top.z) - .5f, top.z + 2f);
                    var d = top - foot;
                    set[scaffold].Box((top + foot) * .5f, new Vector3(.25f, d.magnitude, .25f), Quaternion.FromToRotation(Vector3.up, d.normalized));
                }
                var brace0 = P(0f, 2f, 1.2f); var brace1 = P(5f, 2f, 1.2f);
                set[scaffold].Box((brace0 + brace1) * .5f, new Vector3((brace1 - brace0).magnitude, .2f, .2f), Quaternion.LookRotation(rot * Vector3.forward));
                var brace2 = P(0f, 5f, 1.2f); var brace3 = P(5f, 5f, 1.2f);
                set[scaffold].Box((brace2 + brace3) * .5f, new Vector3((brace3 - brace2).magnitude, .2f, .2f), Quaternion.LookRotation(rot * Vector3.forward));
            }
            Emit(set, root, "FREAKWOOD letters", ShadowCastingMode.Off, true);
            log.Add($"FREAKWOOD sign centred at {SignCentre} ({word.Length} letters {SignLetter} m tall)");
        }

        /// <summary>How far to stand a letter up on its scaffold so the hill in front never hides it from the pool, the Walk of
        /// Fame or the motor court (the terrain is sampled along the sightlines; buildings don't count).</summary>
        static float SignLift(float x, float z, float ground)
        {
            float lift = 0f;
            var views = new[] { new Vector3(L.ChateauX, 2f, 2f), new Vector3(28f, 1.8f, 10f), new Vector3(L.ChateauX, 2f, 68f), new Vector3(60f, 1.8f, 0f),
                new Vector3(-22f, 2.6f, -10.5f), new Vector3(8f, 1.8f, 6f) };
            for (int pass = 0; pass < 3; pass++)
                foreach (var v in views)
                {
                    var target = new Vector3(x, ground + lift + SignLetter * .6f, z);
                    for (int k = 1; k < 40; k++)
                    {
                        float t = k / 40f; var p = Vector3.Lerp(v, target, t);
                        float over = HillHeight(p.x, p.z) + 1f - p.y;
                        if (over > 0f) lift += over / t;
                    }
                }
            return Mathf.Min(lift, 25f);
        }

        static void RadioTower()
        {
            var set = new GeoSet(4f);
            var red = Mat("TowerRed", new Color(.8f, .12f, .1f), .35f); var whiteT = Mat("TowerWhite", new Color(.95f, .95f, .93f), .35f);
            var foot = new Vector3(162f, 0, 250f); foot.y = HillHeight(foot.x, foot.z) - .5f;
            const float height = 52f, baseHalf = 3.2f, topHalf = .7f;
            int bands = 7;
            for (int b = 0; b < bands; b++)
            {
                float y0 = height * b / bands, y1 = height * (b + 1) / bands;
                float h0 = Mathf.Lerp(baseHalf, topHalf, y0 / height), h1 = Mathf.Lerp(baseHalf, topHalf, y1 / height);
                var m = b % 2 == 0 ? red : whiteT;
                foreach (int sx in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 })
                    {
                        var a = foot + new Vector3(sx * h0, y0, sz * h0); var c = foot + new Vector3(sx * h1, y1, sz * h1);
                        var d = c - a;
                        set[m].Box((a + c) * .5f, new Vector3(.35f, d.magnitude, .35f), Quaternion.FromToRotation(Vector3.up, d.normalized));
                    }
                // Cross bracing on each face.
                for (int f = 0; f < 4; f++)
                {
                    var dirA = Quaternion.Euler(0, f * 90f, 0) * new Vector3(1, 0, 1); var dirB = Quaternion.Euler(0, f * 90f, 0) * new Vector3(-1, 0, 1);
                    var a = foot + dirA * h0 + Vector3.up * y0; var c = foot + dirB * h1 + Vector3.up * y1;
                    var d = c - a;
                    set[m].Box((a + c) * .5f, new Vector3(.18f, d.magnitude, .18f), Quaternion.FromToRotation(Vector3.up, d.normalized));
                }
            }
            set[red].Cylinder(foot + Vector3.up * height, .15f, 8f, 6);
            set[Mat("BeaconRed", new Color(1f, .1f, .08f), .5f, 0f, null, null, new Color(3f, .2f, .15f))].Blob(foot + Vector3.up * (height + 8.2f), Vector3.one * .45f, 4, 6);
            Emit(set, backdropRoot, "Radio tower", ShadowCastingMode.Off, true);
        }

        /// <summary>
        /// The neighbours up the hill, stepped into the slope and facing down toward the city: a main block on a terrace
        /// (a platform out front on its retaining wall, with a parapet), separate windows and a door, and a second volume -
        /// on the modern ones a smaller upper storey set back under a thin overhanging slab, with a pool on the terrace; on the
        /// Spanish ones a lower side wing, clay hip roofs and a chimney.
        /// </summary>
        static void HillsideVillas()
        {
            var set = new GeoSet(4f);
            var walls = new[] { stucco, stuccoPink, Mat("HillStuccoCream", new Color(.98f, .92f, .8f), .1f) };
            int placed = 0;
            for (int i = 0; i < 400 && placed < 46; i++)
            {
                float a = Rand(-Mathf.PI * .62f, Mathf.PI * .45f), r = Rand(120f, 300f);
                var p = new Vector3(Mathf.Sin(a) * r, 0, Mathf.Cos(a) * r);
                p.y = HillHeight(p.x, p.z);
                if (p.y < 10f) continue;
                if (Mathf.Abs(p.x - SignCentre.x) < 60f && Mathf.Abs(p.z - SignCentre.z) < 30f) continue;
                if (Vector3.Distance(new Vector3(p.x, 0, p.z), new Vector3(162f, 0, 250f)) < 25f) continue;
                // Square to the nearest of the four ways (the hip roofs are drawn axis-aligned), local -z toward the city.
                float yaw = Mathf.Round((Mathf.Atan2(p.x, p.z) * Mathf.Rad2Deg + 180f) / 90f) * 90f;
                var rot = Quaternion.Euler(0, yaw, 0);
                bool across = Mathf.Abs(Mathf.Sin(yaw * Mathf.Deg2Rad)) > .5f, modern = placed % 3 == 0;
                var flat = new Vector3(p.x, 0, p.z);
                Vector3 W(float x, float y, float z) => flat + rot * new Vector3(x, 0, z) + Vector3.up * y;
                void Block(Material m, float x, float y0, float y1, float z, float sx, float sz) => set[m].Box(W(x, (y0 + y1) * .5f, z), new Vector3(sx, y1 - y0, sz), rot);
                void Hip(float x, float z, float sx, float sz, float eave)
                {
                    var c = W(x, 0, z); float ex = across ? sz : sx, ez = across ? sx : sz;
                    set[clayTile].HipRoof(c.x - ex * .5f, c.z - ez * .5f, c.x + ex * .5f, c.z + ez * .5f, eave, .55f, .45f);
                }
                var skin = modern ? walls[0] : walls[placed % walls.Length];
                float w = Rand(10f, 15f), d = Rand(7.5f, 10f), floorY = p.y, storey = 3.3f;
                int storeys = modern ? 1 : 2;
                float top = floorY + storey * storeys;
                Block(skin, 0f, floorY - 3f, top, 0f, w, d);
                // The terrace out front on its retaining wall, and its parapet.
                float tz = -d * .5f - 2.4f;
                Block(skin, 0f, floorY - 6.5f, floorY - .05f, tz, w + 1.2f, 4.8f);
                Block(modern ? whitePaint : skin, 0f, floorY - .05f, floorY + .55f, tz - 2.3f, w + 1.2f, .2f);
                if (modern) Block(water, w * .12f, floorY - .12f, floorY - .02f, tz + .2f, w * .5f, 2.6f);
                // Windows and the door on the front, a row per storey.
                int bays = Mathf.Max(2, Mathf.FloorToInt(w / 3.2f));
                for (int s = 0; s < storeys; s++)
                    for (int b = 0; b < bays; b++)
                    {
                        float x = -w * .5f + w * (b + .5f) / bays;
                        bool door = s == 0 && b == bays / 2;
                        float sill = floorY + s * storey + (door ? 0f : modern ? .2f : .9f), head = floorY + s * storey + (modern ? 2.8f : 2.4f);
                        float ww = door ? 1.2f : modern ? w / bays - .5f : 1.15f;
                        Block(door ? doorWood : darkGlass, x, sill, head, -d * .5f - .03f, ww, .08f);
                        if (!modern && !door) Block(trim, x, sill - .12f, sill, -d * .5f - .08f, ww + .2f, .14f);
                    }
                if (modern)
                {
                    // The upper storey set back and to one side, its glass band, and the thin slabs over both.
                    float ux = (placed % 2 == 0 ? -1f : 1f) * w * .16f, uw = w * .6f, ud = d * .72f, uz = d * .12f;
                    Block(skin, ux, top, top + 3.1f, uz, uw, ud);
                    Block(darkGlass, ux, top + .5f, top + 2.6f, uz - ud * .5f - .03f, uw * .82f, .08f);
                    Block(whitePaint, 0f, top, top + .25f, 0f, w + .9f, d + .9f);
                    Block(whitePaint, ux, top + 3.1f, top + 3.35f, uz, uw + .9f, ud + .9f);
                }
                else
                {
                    // A lower wing to one side under its own roof, the main roof, a chimney.
                    float side = placed % 2 == 0 ? -1f : 1f, ww = w * .42f, wd = d * .8f, wx = side * (w * .5f + ww * .5f);
                    Block(skin, wx, floorY - 3f, floorY + storey, d * .1f, ww, wd);
                    Block(darkGlass, wx, floorY + .9f, floorY + 2.4f, d * .1f - wd * .5f - .03f, ww * .5f, .08f);
                    Hip(wx, d * .1f, ww, wd, floorY + storey);
                    Hip(0f, 0f, w, d, top);
                    Block(skin, -side * w * .3f, top - .5f, top + 2.2f, d * .2f, .8f, .8f);
                }
                placed++;
            }
            Emit(set, backdropRoot, "Hillside villas", ShadowCastingMode.Off, true);
        }

        /// <summary>
        /// A palm as a shape only (beyond the hedge): a slender trunk flaring at the foot and swelling under the crown, and
        /// fourteen feathery fronds, each a rachis that rises, arches and droops with leaflets hanging off both sides in a V so
        /// the edge is serrated (one face each; the crown material draws both sides).
        /// </summary>
        static void PalmShape(GeoSet set, Vector3 foot, float height, Material trunk, Material crown)
        {
            set[trunk].Lathe(foot, new[] { new Vector2(.42f, 0f), new Vector2(.3f, .6f), new Vector2(.24f, height * .45f), new Vector2(.21f, height - 1.1f), new Vector2(.28f, height - .5f), new Vector2(.2f, height - .05f) }, 7, false, false);
            var top = foot + Vector3.up * height;
            set[crown].Blob(top + Vector3.down * .1f, new Vector3(.42f, .45f, .42f), 3, 6);
            const int fronds = 14, n = 6;
            float spin = Rand(0f, 360f);
            var spine = new Vector3[n + 1];
            for (int i = 0; i < fronds; i++)
            {
                float a = (spin + i * 360f / fronds + Rand(-8f, 8f)) * Mathf.Deg2Rad;
                var out_ = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)); var side = Vector3.Cross(Vector3.up, out_);
                // Alternate fronds rise before they droop (the crown's upper ring); the rest fall away almost at once.
                float len = Rand(3f, 4.2f), rise = i % 2 == 0 ? Rand(.6f, 1.1f) : Rand(-.2f, .3f), droop = Rand(1.4f, 2.4f);
                for (int k = 0; k <= n; k++)
                {
                    float t = k / (float)n;
                    spine[k] = top + out_ * (len * t) + Vector3.up * (rise * 4.8f * t * (1f - t) - droop * t * t);
                }
                for (int k = 0; k < n; k++)
                {
                    float t = (k + .5f) / n, w = .6f * Mathf.Sin(Mathf.PI * Mathf.Lerp(.15f, 1f, t)) + .05f;
                    var along = spine[k + 1] - spine[k];
                    foreach (int s in new[] { -1, 1 })
                    {
                        var tip = (spine[k] + spine[k + 1]) * .5f + along * .35f + side * (s * w) + Vector3.down * (w * .45f);
                        var nrm = Vector3.Cross(along, tip - spine[k]); if (nrm.y < 0f) nrm = -nrm;
                        set[crown].Tri(spine[k], spine[k + 1], tip, nrm);
                    }
                }
            }
        }

        static void OutsideStreets()
        {
            var set = new GeoSet(4f);
            var trunk = Mat("PalmShapeTrunk", new Color(.45f, .38f, .3f), .2f);
            var crown = Mat("PalmShapeCrown", new Color(.34f, .5f, .22f), .2f, 0f, Tex(ExtTex + "Foliage001", "_Color"), null);
            crown.SetFloat("_Cull", 0f); crown.doubleSidedGI = true;
            float F = L.Fence + 3f;
            // The roads out of the gates and the promenade's continuation, a few hundred metres each, with palms.
            Surface(set, asphalt, L.ChateauX - 5f, -F - 160f, L.ChateauX + 5f, -F, .01f);       // Palm Dr south
            Surface(set, asphalt, L.ChateauX - 4f, F, L.ChateauX + 4f, F + 30f, .01f);           // the estate drive north
            Surface(set, asphalt, -F - 160f, -L.LaneHalf, -F, L.LaneHalf, .01f);                  // Bel Air Ln west
            Surface(set, asphalt, F, -L.CrossRoadHalf, F + 160f, L.CrossRoadHalf, .01f);          // Rodeo Drip east
            Surface(set, terrazzo, L.WalkWest, F, L.WalkEast, F + 25f, .012f); Surface(set, terrazzo, L.WalkWest, -F - 25f, L.WalkEast, -F, .012f);
            for (float d = 12f; d < 160f; d += 13f)
                foreach (int s in new[] { -1, 1 })
                {
                    PalmShape(set, new Vector3(L.ChateauX + s * 7f, 0, -F - d), Rand(13f, 18f), trunk, crown);
                    PalmShape(set, new Vector3(-F - d, 0, s * 7f), Rand(13f, 18f), trunk, crown);
                    PalmShape(set, new Vector3(F + d, 0, s * 7f), Rand(13f, 18f), trunk, crown);
                }
            // A ring of the neighbours' palms and cypress all round, just past the hedge, so the edge is never bare.
            for (int i = 0; i < 160; i++)
            {
                float u = i / 160f * 4f; int side = (int)u; float t = u - side;
                var corners = new[] { new Vector3(-F, 0, -F), new Vector3(F, 0, -F), new Vector3(F, 0, F), new Vector3(-F, 0, F) };
                var a = corners[side]; var b = corners[(side + 1) % 4];
                var outward = Vector3.Cross(b - a, Vector3.up).normalized * -1f;
                var p = Vector3.Lerp(a, b, t) + outward * Rand(6f, 22f);
                if (L.Gates.Any(g => Vector3.Distance(new Vector3(g.x, 0, g.z), new Vector3(p.x, 0, p.z)) < 14f)) continue;
                if (Chance(.55)) PalmShape(set, p, Rand(12f, 19f), trunk, crown); else CypressShape(set, p, Rand(7f, 11f));
            }
            Emit(set, backdropRoot, "Streets outside", ShadowCastingMode.Off, true);
        }

        static void Skyline()
        {
            var set = new GeoSet(8f);
            var pastel = new[] { stucco, stuccoPink, Mat("CityTan", new Color(.86f, .78f, .64f), .1f), Mat("CityGrey", new Color(.75f, .76f, .78f), .2f) };
            // Low city blocks east and south (two to four storeys), along the streets out of the gates.
            for (int i = 0; i < 70; i++)
            {
                bool east = i % 2 == 0;
                float along = Rand(-140f, 140f), out_ = Rand(105f, 230f);
                var p = east ? new Vector3(out_, 0, along) : new Vector3(along, 0, -out_);
                if (east && Mathf.Abs(p.z) < 12f) continue;
                if (!east && Mathf.Abs(p.x - L.ChateauX) < 14f) continue;
                float w = Rand(12f, 28f), d = Rand(12f, 24f), h = Rand(7f, 15f);
                set[pastel[i % pastel.Length]].Box(p + Vector3.up * h * .5f, new Vector3(w, h, d), Quaternion.identity);
                set[darkGlass].Box(p + Vector3.up * h * .55f, new Vector3(w + .05f, h * .5f, d * .6f), Quaternion.identity);
            }
            // Far towers to the south-east (a Century City), hazy in the distance.
            var glassTower = Mat("TowerGlass", new Color(.42f, .55f, .66f), .9f, .4f);
            foreach (var (x, z, w, h) in new[] { (430f, -260f, 26f, 150f), (465f, -230f, 22f, 125f), (400f, -300f, 30f, 110f), (500f, -280f, 24f, 165f), (445f, -320f, 28f, 95f) })
                set[glassTower].Box(new Vector3(x, h * .5f, z), new Vector3(w, h, w), Quaternion.Euler(0, 20f, 0));
            Emit(set, backdropRoot, "City", ShadowCastingMode.Off, false);
        }
    }
}
#endif
