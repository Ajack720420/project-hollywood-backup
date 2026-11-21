#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace ProjectHollywood.Editor.FreakwoodHills
{
    // The French classical kit the château, the gate piers, the terrace and the shops are built from: moulding profiles,
    // balusters and balustrades, columns and pilasters, urns, lanterns, stone surrounds with voussoirs and keystones, the
    // joinery that fills an opening (French doors, sash windows, fanlights) and the iron of a Juliet balcony. Everything is
    // drawn into a GeoSet in world space; the caller emits it.
    public static partial class FreakwoodHillsBuilder
    {
        // ---------------------------------------------------------------- moulding profiles (x out from the wall, y up)

        /// <summary>The main cornice under the roof: fascias, a bed mould, the deep corona with its drip, a cyma on top.</summary>
        static readonly Vector2[] MainCornice =
        {
            new Vector2(0f, 0f), new Vector2(.05f, 0f), new Vector2(.05f, .14f), new Vector2(.09f, .16f), new Vector2(.09f, .3f),
            new Vector2(.14f, .32f), new Vector2(.19f, .37f), new Vector2(.24f, .4f), new Vector2(.56f, .42f), new Vector2(.6f, .44f),
            new Vector2(.6f, .62f), new Vector2(.64f, .64f), new Vector2(.67f, .7f), new Vector2(.72f, .78f), new Vector2(.74f, .8f),
            new Vector2(.74f, .85f), new Vector2(0f, .9f),
        };
        /// <summary>A band course at a floor line.</summary>
        static readonly Vector2[] StringCourse =
        {
            new Vector2(0f, 0f), new Vector2(.04f, .015f), new Vector2(.08f, .05f), new Vector2(.08f, .22f), new Vector2(.11f, .24f),
            new Vector2(.11f, .29f), new Vector2(0f, .31f),
        };
        /// <summary>The plinth: a battered base course with a cavetto and a fillet to the wall.</summary>
        static readonly Vector2[] PlinthCourse =
        {
            new Vector2(.16f, 0f), new Vector2(.16f, .5f), new Vector2(.12f, .54f), new Vector2(.07f, .6f), new Vector2(.06f, .65f), new Vector2(0f, .67f),
        };
        /// <summary>A small cornice: window hoods, the shops' fascia, the terrace's coping edge.</summary>
        static readonly Vector2[] HoodCornice =
        {
            new Vector2(0f, 0f), new Vector2(.04f, 0f), new Vector2(.07f, .04f), new Vector2(.14f, .07f), new Vector2(.16f, .08f),
            new Vector2(.16f, .17f), new Vector2(.19f, .2f), new Vector2(.19f, .23f), new Vector2(0f, .25f),
        };

        // ---------------------------------------------------------------- turned pieces

        static readonly Vector2[] BalusterProfile =
        {
            new Vector2(.072f, 0f), new Vector2(.072f, .04f), new Vector2(.056f, .06f), new Vector2(.068f, .1f), new Vector2(.098f, .19f),
            new Vector2(.108f, .26f), new Vector2(.09f, .33f), new Vector2(.052f, .41f), new Vector2(.044f, .47f), new Vector2(.06f, .51f),
            new Vector2(.06f, .55f), new Vector2(.074f, .57f), new Vector2(.074f, .62f), new Vector2(0f, .62f),
        };

        static void Baluster(Geo g, Vector3 foot, float height)
        {
            float s = height / .62f;
            g.Lathe(foot, BalusterProfile.Select(p => new Vector2(p.x * Mathf.Lerp(1f, s, .5f), p.y * s)).ToArray(), 8, false, false);
        }

        /// <summary>A classical urn on a square foot (gate piers, terrace pedestals, parterre corners).</summary>
        static void Urn(Geo g, Vector3 foot, float height)
        {
            float s = height;
            g.Bevel(foot + Vector3.up * .05f * s, new Vector3(.36f, .1f, .36f) * s, Quaternion.identity, .01f * s);
            g.Lathe(foot + Vector3.up * .1f * s, new[]
            {
                new Vector2(.1f, 0f), new Vector2(.08f, .06f), new Vector2(.07f, .12f), new Vector2(.15f, .2f), new Vector2(.24f, .34f),
                new Vector2(.26f, .46f), new Vector2(.22f, .58f), new Vector2(.17f, .64f), new Vector2(.2f, .68f), new Vector2(.2f, .72f),
                new Vector2(.12f, .74f), new Vector2(.06f, .82f), new Vector2(.03f, .9f), new Vector2(0f, .92f),
            }.Select(p => p * s).ToArray(), 12, false, false);
        }

        /// <summary>
        /// A balustrade along a ground line from a to b standing on <paramref name="baseY"/>: a moulded plinth, turned balusters
        /// about 0.3 m apart, a coped handrail, and pedestals at both ends (and every few metres on long runs); collision as one
        /// box per run. Returns the pedestal tops (for urns).
        /// </summary>
        static List<Vector3> Balustrade(GeoSet set, Vector3 a, Vector3 b, float baseY, float height = 1.0f, List<(Vector3, Vector3, Quaternion)> boxes = null,
            float pedestalEvery = 4.2f, bool endPedestals = true)
        {
            var tops = new List<Vector3>();
            var dir = b - a; dir.y = 0; float len = dir.magnitude; if (len < .3f) return tops; dir /= len;
            var rot = Quaternion.LookRotation(dir);
            Vector3 P(float u, float y) => new Vector3(a.x, baseY + y, a.z) + dir * u;
            float plinth = .16f, rail = .14f, pedW = .5f;
            float balH = height - plinth - rail;
            set[trim].Bevel(P(len * .5f, plinth * .5f), new Vector3(.34f, plinth, len), rot, .02f);
            set[trim].Bevel(P(len * .5f, height - rail * .5f), new Vector3(.38f, rail, len), rot, .025f);
            set[trim].Box(P(len * .5f, height - rail - .02f), new Vector3(.26f, .04f, len), rot);
            // Pedestals.
            var pedestals = new List<float>();
            if (endPedestals) { pedestals.Add(pedW * .5f); pedestals.Add(len - pedW * .5f); }
            int inner = Mathf.FloorToInt((len - pedW) / pedestalEvery);
            for (int i = 1; i < inner + (endPedestals ? 0 : 1); i++) pedestals.Add(len * i / (inner + (endPedestals ? 0 : 1)));
            foreach (float u in pedestals)
            {
                set[trim].Bevel(P(u, (height + .06f) * .5f), new Vector3(pedW, height + .06f, pedW), rot, .02f);
                set[trim].Bevel(P(u, height + .09f), new Vector3(pedW + .08f, .06f, pedW + .08f), rot, .015f);
                tops.Add(P(u, height + .12f));
            }
            // Balusters between the pedestals.
            var stops = new List<float> { 0f }; stops.AddRange(pedestals.Select(p => p)); stops.Add(len); stops.Sort();
            for (int i = 0; i + 1 < stops.Count; i++)
            {
                float u0 = stops[i] + (pedestals.Contains(stops[i]) ? pedW * .5f : 0f), u1 = stops[i + 1] - (pedestals.Contains(stops[i + 1]) ? pedW * .5f : 0f);
                float span = u1 - u0; if (span < .25f) continue;
                int count = Mathf.Max(1, Mathf.RoundToInt(span / .3f));
                for (int k = 0; k < count; k++) Baluster(set[trim], P(u0 + span * (k + .5f) / count, plinth), balH);
            }
            boxes?.Add((P(len * .5f, height * .5f), new Vector3(.34f, height, len), rot));
            return tops;
        }

        /// <summary>A column: square plinth, torus base, a shaft with entasis, an echinus capital under a square abacus.</summary>
        static void Column(GeoSet set, Vector3 foot, float height, float radius, Material m = null)
        {
            var g = set[m ?? trim];
            float r = radius;
            g.Bevel(foot + Vector3.up * .09f, new Vector3(r * 2.5f, .18f, r * 2.5f), Quaternion.identity, .015f);
            g.Lathe(foot + Vector3.up * .18f, new[] { new Vector2(r * 1.18f, 0f), new Vector2(r * 1.24f, .06f), new Vector2(r * 1.18f, .13f), new Vector2(r * 1.06f, .16f), new Vector2(r * 1.06f, .2f), new Vector2(r, .22f) }, 20, false, false);
            float shaft = height - .18f - .22f - .5f;
            var prof = new List<Vector2>();
            for (int i = 0; i <= 6; i++)
            {
                float t = i / 6f;
                prof.Add(new Vector2(r * (1f - .13f * Mathf.Pow(Mathf.Max(0f, (t - .33f) / .67f), 1.5f)), t * shaft));
            }
            g.Lathe(foot + Vector3.up * .4f, prof.ToArray(), 20, false, false);
            float rt = r * .87f;
            g.Lathe(foot + Vector3.up * (.4f + shaft), new[] { new Vector2(rt, 0f), new Vector2(rt * 1.08f, .03f), new Vector2(rt * 1.08f, .07f), new Vector2(rt, .09f), new Vector2(rt * 1.02f, .16f), new Vector2(rt * 1.35f, .3f), new Vector2(rt * 1.42f, .36f), new Vector2(0f, .36f) }, 20, false, false);
            g.Bevel(foot + Vector3.up * (height - .07f), new Vector3(rt * 3.1f, .14f, rt * 3.1f), Quaternion.identity, .02f);
        }

        /// <summary>A flat pilaster on a wall (base, shaft, capital) standing proud by <paramref name="proud"/>.</summary>
        static void Pilaster(GeoSet set, Vector3 foot, Vector3 outward, float width, float height, float proud = .14f)
        {
            var rot = Quaternion.LookRotation(outward);
            Vector3 P(float y, float o) => foot + Vector3.up * y + outward * o;
            set[trim].Bevel(P(.15f, proud * .5f + .04f), new Vector3(width + .16f, .3f, proud + .08f), rot, .015f);
            set[trim].Box(P(height * .5f, proud * .5f), new Vector3(width, height - .5f, proud), rot);
            set[trim].Bevel(P(height - .18f, proud * .5f + .04f), new Vector3(width + .14f, .14f, proud + .08f), rot, .015f);
            set[trim].Bevel(P(height - .05f, proud * .5f + .06f), new Vector3(width + .22f, .1f, proud + .12f), rot, .015f);
        }

        /// <summary>Quoins: alternating long and short blocks up an outside corner, standing a little proud of both faces.</summary>
        static void Quoins(GeoSet set, Vector3 corner, Vector3 faceA, Vector3 faceB, float y0, float y1, float course = .6f)
        {
            int n = Mathf.FloorToInt((y1 - y0) / course);
            for (int i = 0; i < n; i++)
            {
                bool longA = i % 2 == 0;
                float y = y0 + (i + .5f) * course;
                float la = longA ? .9f : .5f, lb = longA ? .5f : .9f;
                // Along face A (its outward is faceA): runs along -faceB from the corner.
                set[trim].Bevel(corner + Vector3.up * y - faceB * (la * .5f) + faceA * .03f, new Vector3(.04f + la * Mathf.Abs(faceB.x) + .06f * Mathf.Abs(faceA.x), course - .03f, .04f + la * Mathf.Abs(faceB.z) + .06f * Mathf.Abs(faceA.z)), Quaternion.identity, .025f);
                set[trim].Bevel(corner + Vector3.up * y - faceA * (lb * .5f) + faceB * .03f, new Vector3(.04f + lb * Mathf.Abs(faceA.x) + .06f * Mathf.Abs(faceB.x), course - .03f, .04f + lb * Mathf.Abs(faceA.z) + .06f * Mathf.Abs(faceB.z)), Quaternion.identity, .025f);
            }
        }

        // ---------------------------------------------------------------- openings: surrounds and joinery

        /// <summary>Where an opening sits on a wall face: a point on the face plane, the direction along it, out of it.</summary>
        struct Face
        {
            public Vector3 origin, along, outward;
            public Vector3 At(float u, float y, float o = 0f) => new Vector3(origin.x, 0f, origin.z) + along * u + Vector3.up * y + outward * o;
            public Quaternion Rot => Quaternion.LookRotation(outward);
        }

        /// <summary>
        /// The stone round an arched opening: a ring of bevelled voussoirs with a deeper keystone at the crown, standing proud
        /// of the face, and plain jamb blocks below the springing (an "impost" band at the spring).
        /// </summary>
        static void ArchSurround(GeoSet set, Face f, float u0, float u1, float sill, float spring, float band = .32f, float proud = .07f, bool keystone = true)
        {
            float r = (u1 - u0) * .5f, cu = (u0 + u1) * .5f;
            int stones = Mathf.Clamp(Mathf.RoundToInt(r * Mathf.PI / .38f) | 1, 7, 15);
            for (int i = 0; i < stones; i++)
            {
                float a0 = Mathf.PI - i * Mathf.PI / stones, a1 = Mathf.PI - (i + 1) * Mathf.PI / stones, am = (a0 + a1) * .5f;
                bool key = keystone && i == stones / 2;
                float rIn = r, rOut = r + band * (key ? 1.35f : (i % 2 == 0 ? 1f : .85f));
                var dirM = new Vector2(Mathf.Cos(am), Mathf.Sin(am));
                float mid = (rIn + rOut) * .5f;
                var c = f.At(cu + dirM.x * mid, spring + dirM.y * mid, proud * .5f + (key ? .03f : 0f));
                float chord = 2f * rOut * Mathf.Sin((a0 - a1) * .5f) * (key ? 1.15f : 1f) - .025f;
                // Local y points out from the arch's centre, z out of the wall, x along the arch.
                var rot = Quaternion.LookRotation(f.outward, f.along * dirM.x + Vector3.up * dirM.y);
                set[trim].Bevel(c, new Vector3(chord, rOut - rIn, proud + (key ? .06f : 0f)), rot, .018f);
            }
            // Imposts at the spring and jamb blocks.
            foreach (float u in new[] { u0 - band * .5f, u1 + band * .5f })
            {
                set[trim].Bevel(f.At(u, spring - .09f, proud * .5f + .02f), new Vector3(band + .1f, .18f, proud + .04f), f.Rot, .015f);
                for (float y = sill; y < spring - .3f; y += .55f)
                {
                    float h = Mathf.Min(.53f, spring - .18f - y);
                    if (h > .1f) set[trim].Bevel(f.At(u, y + h * .5f, proud * .5f), new Vector3(band * (((int)((y - sill) / .55f)) % 2 == 0 ? 1f : .8f), h, proud), f.Rot, .015f);
                }
            }
        }

        /// <summary>A flat stone surround (architrave) round a square-headed opening, with a hood cornice over it and a sill below.</summary>
        static void SquareSurround(GeoSet set, Face f, float u0, float u1, float sill, float head, bool hood = true, float band = .24f, float proud = .06f)
        {
            foreach (float u in new[] { u0 - band * .5f, u1 + band * .5f })
                set[trim].Bevel(f.At(u, (sill + head) * .5f + band * .25f, proud * .5f), new Vector3(band, head - sill + band * .5f, proud), f.Rot, .012f);
            set[trim].Bevel(f.At((u0 + u1) * .5f, head + band * .5f, proud * .5f), new Vector3(u1 - u0 + band * 2f, band, proud), f.Rot, .012f);
            // Sill: a projecting slab on two little brackets.
            set[trim].Bevel(f.At((u0 + u1) * .5f, sill - .06f, .1f), new Vector3(u1 - u0 + band * 2f + .1f, .12f, .2f), f.Rot, .015f);
            if (hood)
            {
                var a = f.At(u0 - band - .12f, head + band); var b = f.At(u1 + band + .12f, head + band);
                // Walked so the hood stands out of the face: travel along "along" puts "out" on the right only if along x outward
                // is up; pick the order that does.
                bool rightIsOut = Vector3.Dot(Vector3.Cross(Vector3.up, f.along), f.outward) > 0f;
                set[trim].Extrude(rightIsOut ? new[] { a, b } : new[] { b, a }, HoodCornice, false);
            }
        }

        /// <summary>
        /// Glazed joinery filling an opening, set back <paramref name="setBack"/> into the reveal: a frame, a mullion and
        /// transoms with small glazing bars, glass; an arched head gets a fanlight with radial bars. Used for windows and for
        /// French doors that don't open (the ones that do get a real leaf from Door()).
        /// </summary>
        static void Joinery(GeoSet set, Face f, float u0, float u1, float sill, float head, bool arched, float setBack = .16f, int lites = 4, bool leaves = true)
        {
            float w = u1 - u0, cu = (u0 + u1) * .5f, o = -setBack;
            float spring = arched ? head - w * .5f : head;
            var rot = f.Rot;
            const float fw = .07f, fd = .1f;
            var fm = set[frame];
            // Frame: jambs, sill rail, and either a head rail or a ring of short pieces round the arch.
            fm.Box(f.At(u0 + fw * .5f, (sill + spring) * .5f, o), new Vector3(fw, spring - sill, fd), rot);
            fm.Box(f.At(u1 - fw * .5f, (sill + spring) * .5f, o), new Vector3(fw, spring - sill, fd), rot);
            fm.Box(f.At(cu, sill + fw * .5f, o), new Vector3(w, fw, fd), rot);
            float r = w * .5f;
            if (arched)
            {
                int segs = 12;
                for (int i = 0; i < segs; i++)
                {
                    float a0 = Mathf.PI * i / segs, a1 = Mathf.PI * (i + 1) / segs, am = (a0 + a1) * .5f;
                    var c = f.At(cu + Mathf.Cos(am) * (r - fw * .5f), spring + Mathf.Sin(am) * (r - fw * .5f), o);
                    float chord = 2f * r * Mathf.Sin((a1 - a0) * .5f) + .01f;
                    fm.Box(c, new Vector3(chord, fw, fd), Quaternion.LookRotation(f.outward, f.along * Mathf.Cos(am) + Vector3.up * Mathf.Sin(am)));
                }
                // The transom at the spring, and the fanlight's radial bars.
                fm.Box(f.At(cu, spring, o), new Vector3(w, fw, fd), rot);
                for (int k = 1; k < 4; k++)
                {
                    float a = Mathf.PI * k / 4f;
                    var c = f.At(cu + Mathf.Cos(a) * r * .5f, spring + Mathf.Sin(a) * r * .5f, o);
                    fm.Box(c, new Vector3(.03f, r - fw, .04f), Quaternion.LookRotation(f.outward, f.along * Mathf.Cos(a) + Vector3.up * Mathf.Sin(a)));
                }
            }
            else fm.Box(f.At(cu, head - fw * .5f, o), new Vector3(w, fw, fd), rot);
            // The leaves: a meeting stile up the middle and glazing bars across.
            if (leaves)
            {
                fm.Box(f.At(cu, (sill + spring) * .5f, o), new Vector3(.08f, spring - sill, fd), rot);
                for (int k = 1; k < lites; k++)
                    fm.Box(f.At(cu, sill + (spring - sill) * k / lites, o), new Vector3(w - fw * 2f, .028f, .05f), rot);
                foreach (int s in new[] { -1, 1 }) fm.Box(f.At(cu + s * w * .25f, (sill + spring) * .5f, o), new Vector3(.028f, spring - sill - fw, .05f), rot);
            }
            // Glass: the rectangle and the half disc.
            var pane = new List<Vector3> { f.At(u0, sill, o), f.At(u1, sill, o), f.At(u1, spring, o) };
            if (arched) for (int i = 1; i < 16; i++) { float a = Mathf.PI * i / 16f; pane.Add(f.At(cu + Mathf.Cos(a) * r, spring + Mathf.Sin(a) * r, o)); }
            pane.Add(f.At(u0, spring, o));
            set[glass].Poly(f.outward, pane);
        }

        /// <summary>A Juliet balcony: a wrought-iron railing on a stone shelf in front of a French window.</summary>
        static void JulietBalcony(GeoSet set, Face f, float u0, float u1, float floorY, float depth = .45f)
        {
            float w = u1 - u0 + .3f, cu = (u0 + u1) * .5f;
            set[trim].Bevel(f.At(cu, floorY - .08f, depth * .5f), new Vector3(w + .1f, .16f, depth), f.Rot, .02f);
            foreach (int s in new[] { -1, 1 }) set[trim].Bevel(f.At(cu + s * (w * .5f - .1f), floorY - .3f, .14f), new Vector3(.14f, .3f, .26f), f.Rot, .015f);
            var ir = set[iron];
            float h = .95f;
            ir.Box(f.At(cu, floorY + h, depth - .04f), new Vector3(w, .05f, .06f), f.Rot);
            ir.Box(f.At(cu, floorY + .08f, depth - .04f), new Vector3(w, .03f, .03f), f.Rot);
            foreach (int s in new[] { -1, 1 })
            {
                ir.Box(f.At(cu + s * w * .5f, floorY + h * .5f, depth * .5f), new Vector3(.03f, h, depth - .05f), f.Rot);
                ir.Box(f.At(cu + s * w * .5f, floorY + h, depth * .5f), new Vector3(.04f, .04f, depth - .05f), f.Rot);
            }
            int bars = Mathf.RoundToInt(w / .12f);
            for (int i = 1; i < bars; i++)
            {
                float u = cu - w * .5f + w * i / bars;
                ir.Box(f.At(u, floorY + h * .5f, depth - .04f), new Vector3(.018f, h, .018f), f.Rot);
            }
            // A second rail low down, under the scrollwork (the scrolls are a detail pass).
            ir.Box(f.At(cu, floorY + h * .62f, depth - .04f), new Vector3(w, .025f, .025f), f.Rot);
        }

        /// <summary>A wall lantern: a scrolled bracket and a tapered glazed box with a cap and finial (glass glows faintly).</summary>
        static void Lantern(GeoSet set, Vector3 at, float scale = 1f, Vector3? outward = null)
        {
            float s = scale;
            var o = outward ?? Vector3.zero;
            set[iron].Box(at - o * .16f * s + Vector3.up * .12f * s, new Vector3(.05f, .05f, .05f) * s + new Vector3(Mathf.Abs(o.x), 0, Mathf.Abs(o.z)) * .28f * s);
            set[iron].Lathe(at - Vector3.up * .26f * s, new[] { new Vector2(.03f, 0f), new Vector2(.09f, .06f), new Vector2(.12f, .1f), new Vector2(.12f, .13f) }.Select(p => p * s).ToArray(), 6, false, true, twist: Mathf.PI / 6f);
            set[lanternGlow].Lathe(at - Vector3.up * .13f * s, new[] { new Vector2(.11f, 0f), new Vector2(.14f, .34f) }.Select(p => p * s).ToArray(), 6, false, false, twist: Mathf.PI / 6f);
            foreach (int k in Enumerable.Range(0, 6))
            {
                float a = k * Mathf.PI / 3f;
                var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                set[iron].Box(at + d * .125f * s + Vector3.up * .04f * s, new Vector3(.018f, .36f, .018f) * s, Quaternion.LookRotation(d) * Quaternion.Euler(-5f, 0, 0));
            }
            set[iron].Lathe(at + Vector3.up * .21f * s, new[] { new Vector2(.17f, 0f), new Vector2(.17f, .03f), new Vector2(.09f, .13f), new Vector2(.03f, .2f), new Vector2(.035f, .26f), new Vector2(0f, .3f) }.Select(p => p * s).ToArray(), 6, false, true, twist: Mathf.PI / 6f);
        }

        /// <summary>A square stone planter with a moulded rim, soil and a mounded shrub or flowers in it.</summary>
        static void Planter(GeoSet set, Vector3 foot, float width, float height, Material plant, float mound = .55f)
        {
            set[trim].Bevel(foot + Vector3.up * height * .5f, new Vector3(width, height, width), Quaternion.identity, .03f);
            set[trim].Bevel(foot + Vector3.up * (height + .04f), new Vector3(width + .1f, .08f, width + .1f), Quaternion.identity, .02f);
            set[mulch].Box(foot + Vector3.up * (height + .06f), new Vector3(width - .12f, .04f, width - .12f));
            if (plant != null) FlowerShrub(set, foot + Vector3.up * (height + .1f + mound * .45f), new Vector3(width * .52f, mound, width * .52f), plant);
        }

        /// <summary>A clipped topiary ball or cone on a short trunk in a pot.</summary>
        static void Topiary(GeoSet set, Vector3 foot, float size, bool cone = false)
        {
            set[trim].Lathe(foot, new[] { new Vector2(.22f, 0f), new Vector2(.3f, .42f), new Vector2(.34f, .46f), new Vector2(.34f, .5f), new Vector2(0f, .5f) }.Select(p => p * Mathf.Max(1f, size)).ToArray(), 12, false, false);
            if (cone) set[hedge].Lathe(foot + Vector3.up * .5f, new[] { new Vector2(size * .5f, 0f), new Vector2(size * .45f, size * .4f), new Vector2(0f, size * 1.6f) }, 10, false, true);
            else set[hedge].Blob(foot + Vector3.up * (.5f + size * .5f), Vector3.one * size * .5f, 6, 10);
        }

        // ---------------------------------------------------------------- plants

        static readonly Dictionary<string, Material[]> palmMats = new Dictionary<string, Material[]>();
        static Material palmTrunk, palmFronds, cypressLeaves;

        /// <summary>
        /// A Mexican fan palm from the project's palm models (the bark-polished copies where they exist), trunk and fronds told
        /// apart by shape; a thin capsule collider when it stands in the play area.
        /// </summary>
        static GameObject Palm(Transform parent, Vector3 at, float height, bool collide)
        {
            palmTrunk ??= AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/OtherLevelTreeQuality/Materials/LA Palm bark PBR.mat")
                ?? AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Recovered/Materials/M_Veg_Palm_Trunk.mat");
            palmFronds ??= GreenFronds();
            string model = "SM_Veg_PalmTree_0" + (1 + rng.Next(4));
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Models/Mansion/StaticMeshes/Veg/" + model + ".FBX");
            if (!asset) return null;
            var go = PlantModel(parent, asset, "Palm", at, height);
            var mf = go.GetComponentInChildren<MeshFilter>(); var mr = go.GetComponentInChildren<MeshRenderer>();
            var polished = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/_Project/OtherLevelTreeQuality/Meshes/AfterParty_" + model + ".asset");
            if (polished && polished.subMeshCount == mf.sharedMesh.subMeshCount) mf.sharedMesh = polished;
            var mesh = mf.sharedMesh;
            if (!palmMats.TryGetValue(model, out var mats))
            {
                // The trunk is the submesh tallest against its width; everything else is fronds.
                mats = new Material[mesh.subMeshCount]; int trunk = 0; float best = 0;
                for (int i = 0; i < mesh.subMeshCount; i++)
                {
                    var b = mesh.GetSubMesh(i).bounds; Vector3 lo = Vector3.one * float.MaxValue, hi = Vector3.one * float.MinValue;
                    for (int k = 0; k < 8; k++)
                    {
                        var corner = mf.transform.TransformPoint(b.center + Vector3.Scale(b.extents, new Vector3((k & 1) == 0 ? -1 : 1, (k & 2) == 0 ? -1 : 1, (k & 4) == 0 ? -1 : 1)));
                        lo = Vector3.Min(lo, corner); hi = Vector3.Max(hi, corner);
                    }
                    var size = hi - lo; float ratio = size.y / Mathf.Max(.01f, Mathf.Max(size.x, size.z));
                    if (ratio > best) { best = ratio; trunk = i; }
                }
                for (int i = 0; i < mats.Length; i++) mats[i] = i == trunk ? palmTrunk : palmFronds;
                palmMats[model] = mats;
            }
            mr.sharedMaterials = mats;
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.isStatic = true;
            if (collide)
            {
                var col = new GameObject("Palm trunk collision"); col.transform.SetParent(parent, false); col.transform.position = at;
                var cap = col.AddComponent<CapsuleCollider>(); cap.radius = .26f; cap.height = 4f; cap.center = Vector3.up * 2f; col.isStatic = true;
            }
            return go;
        }

        /// <summary>The recovered palm fronds (alpha-clipped) in a greener copy: the shared ones read yellow in full sun.</summary>
        static Material GreenFronds()
        {
            var source = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Recovered/Materials/MI_Veg_Palm1.mat");
            if (!source) return null;
            string path = Mats + "/FH_PalmFronds.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(source); AssetDatabase.CreateAsset(m, path); }
            m.shader = source.shader;
            foreach (var tex in new[] { "_BaseMap", "_MainTex", "_BumpMap" }) if (source.HasProperty(tex) && m.HasProperty(tex)) m.SetTexture(tex, source.GetTexture(tex));
            m.SetFloat("_AlphaClip", 1f); m.SetFloat("_Cutoff", source.GetFloat("_Cutoff")); m.EnableKeyword("_ALPHATEST_ON");
            var green = new Color(.62f, .86f, .5f);
            m.SetColor("_BaseColor", green); if (m.HasProperty("_Color")) m.SetColor("_Color", green);
            m.enableInstancing = true; EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>
        /// A flowering shrub: a mound of clipped green with blossoms clustered over its top half (hydrangea white, bougainvillea
        /// pink, geranium red), so it reads as a plant in flower rather than a coloured ball.
        /// </summary>
        static void FlowerShrub(GeoSet set, Vector3 centre, Vector3 size, Material flower, int florets = 7)
        {
            set[hedge].Blob(centre, size, 5, 9);
            // Multi-floret blossom clusters tucked onto the foliage dome (finer clusters read floral instead of stony balls).
            int heads = florets * 4 + 4;
            for (int i = 0; i < heads; i++)
            {
                float t = (i + .5f) / heads;
                float a = i * 2.3999632f + centre.x * .37f, h = 1f - .68f * t, r = Mathf.Sqrt(1f - h * h);
                var p = centre + Vector3.Scale(new Vector3(Mathf.Cos(a) * r, h, Mathf.Sin(a) * r), size) * .96f;
                float s = Mathf.Min(size.x, size.z) * (.072f + (i % 3) * .018f);
                set[flower].Blob(p, new Vector3(s * 1.15f, s * .85f, s * 1.15f), 3, 6);
                set[flower].Blob(p + new Vector3(s * .55f, s * .22f, -s * .35f), Vector3.one * (s * .7f), 2, 5);
            }
        }

        // The plant FBX roots carry their own axis turn (-90 x) and non-uniform scale: keep those, and place, turn and size a
        // wrapper instead so the plant stands height metres tall with its lowest point on `at`.
        static GameObject PlantModel(Transform parent, GameObject asset, string name, Vector3 at, float height)
        {
            var wrapper = new GameObject(name); wrapper.transform.SetParent(parent, false);
            wrapper.transform.SetPositionAndRotation(at, Quaternion.Euler(0, Rand(0, 360), 0));
            var model = (GameObject)PrefabUtility.InstantiatePrefab(asset, wrapper.transform);
            model.transform.localPosition = Vector3.zero;
            var b = LocalBounds(wrapper.transform);
            wrapper.transform.localScale = Vector3.one * (height / Mathf.Max(.01f, b.size.y));
            wrapper.transform.position = at - Vector3.up * (b.min.y * wrapper.transform.localScale.y);
            return wrapper;
        }

        /// <summary>Italian cypress: a deep blue-green, darker than the clipped hedges (the shared boxwood read lime in the sun),
        /// from the boxwood's textures with more relief.</summary>
        static Material CypressLeaves()
        {
            var leaves = HedgeLeaves();
            return Mat("ItalianCypress", new Color(.56f, .72f, .6f), .08f, 0f, leaves.albedo, leaves.normal, null, 1f);
        }

        /// <summary>
        /// The boxwood leaf art remade as plain tiling foliage (hedges, cypress and the flowering shrubs' mounds tint it). The source
        /// is painted as big leaf rosettes on a dark ground, and on a long hedge they repeat as a scale pattern. So: dividing by a
        /// wide blur evens out their light and dark, then a couple of thousand small clumps cut from it, each turned at random, are
        /// scattered over a new tile, which leaves the leaves and no arrangement to repeat. The normal map comes from the same
        /// leaves, so they catch the sun one by one.
        /// </summary>
        static (Texture2D albedo, Texture2D normal) HedgeLeaves() => Generated("HedgeLeaves_v3", () =>
        {
            int n = TexSize;
            var source = ReadPixels(Existing("Assets/_Project/MansionExterior20261019/Materials/Clipped boxwood - Flint Foliage001.mat").GetTexture("_BaseMap"), n);
            var luma = new float[source.Length];
            for (int i = 0; i < source.Length; i++) luma[i] = source[i].r * .3f + source[i].g * .59f + source[i].b * .11f;
            var wide = WrappedBlur(luma, n, 72);
            var even = new float[source.Length];
            for (int i = 0; i < source.Length; i++)
            {
                even[i] = Mathf.Clamp(luma[i] / Mathf.Max(.04f, wide[i]), .35f, 1.6f);
                source[i] = Color.Lerp(new Color(luma[i], luma[i], luma[i]), source[i], .55f) * (even[i] * .4f / Mathf.Max(.02f, luma[i]));
            }
            var px = new Color[source.Length]; var leaves = new float[source.Length];
            var rnd = new System.Random(4242);
            for (int clump = 0; clump < 2600; clump++)
            {
                int cx = rnd.Next(n), cy = rnd.Next(n), sx = rnd.Next(n), sy = rnd.Next(n), r = 30 + rnd.Next(34);
                float angle = (float)rnd.NextDouble() * Mathf.PI * 2f, cos = Mathf.Cos(angle), sin = Mathf.Sin(angle), shade = .84f + .3f * (float)rnd.NextDouble();
                for (int dy = -r; dy <= r; dy++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        float d = Mathf.Sqrt(dx * dx + dy * dy) / r;
                        if (d >= 1f) continue;
                        float mask = d < .72f ? 1f : Mathf.SmoothStep(1f, 0f, (d - .72f) / .28f);
                        int ux = ((sx + Mathf.RoundToInt(cos * dx - sin * dy)) % n + n) % n, uy = ((sy + Mathf.RoundToInt(sin * dx + cos * dy)) % n + n) % n;
                        int to = ((cy + dy + n) % n) * n + (cx + dx + n) % n, from = uy * n + ux;
                        px[to] = Color.Lerp(px[to], source[from] * shade, mask);
                        leaves[to] = Mathf.Lerp(leaves[to], even[from] * shade, mask);
                    }
            }
            for (int i = 0; i < px.Length; i++) px[i].a = 1f;
            return (px, leaves, 1.2f);
        });

        // A box blur that wraps round the edges (two sweeps each way come out close to a gaussian); the texture must keep tiling.
        static float[] WrappedBlur(float[] source, int n, int radius)
        {
            var a = (float[])source.Clone(); var b = new float[a.Length];
            float width = radius * 2 + 1;
            for (int pass = 0; pass < 4; pass++)
            {
                bool rows = pass % 2 == 0;
                for (int line = 0; line < n; line++)
                {
                    float At(int k) { int w = (k % n + n) % n; return rows ? a[line * n + w] : a[w * n + line]; }
                    float sum = 0f;
                    for (int k = -radius; k <= radius; k++) sum += At(k);
                    for (int k = 0; k < n; k++)
                    {
                        if (rows) b[line * n + k] = sum / width; else b[k * n + line] = sum / width;
                        sum += At(k + radius + 1) - At(k - radius);
                    }
                }
                var swap = a; a = b; b = swap;
            }
            return a;
        }

        /// <summary>An Italian cypress from the estate's model, its crown in cypress green; a trunk collider in play.</summary>
        static void Cypress(Transform parent, Vector3 at, float height, bool collide = true)
        {
            cypressLeaves = CypressLeaves();
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Models/Mansion/StaticMeshes/Veg/SM_Veg_Tree_Cypress.FBX");
            if (!asset) return;
            var go = PlantModel(parent, asset, "Italian cypress", at, height);
            foreach (var r in go.GetComponentsInChildren<Renderer>()) r.sharedMaterials = Enumerable.Repeat(cypressLeaves, r.sharedMaterials.Length).ToArray();
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.isStatic = true;
            if (collide)
            {
                var col = new GameObject("Cypress collision"); col.transform.SetParent(parent, false); col.transform.position = at;
                var cap = col.AddComponent<CapsuleCollider>(); cap.radius = .5f; cap.height = 3f; cap.center = Vector3.up * 1.5f; col.isStatic = true;
            }
        }

        /// <summary>
        /// A cypress as a shape only (screens behind the hedge, the hills): a short bare trunk, then a dense column of foliage
        /// full almost from the ground, widest a third of the way up and drawn in to a soft point.
        /// </summary>
        static void CypressShape(GeoSet set, Vector3 foot, float height)
        {
            float r = height * .085f;
            set[mulch].Cylinder(foot, r * .22f, .5f, 6);
            set[CypressLeaves()].Lathe(foot + Vector3.up * .35f, new[] { new Vector2(r * .3f, 0f), new Vector2(r * .82f, height * .05f), new Vector2(r * 1.05f, height * .3f),
                new Vector2(r * .95f, height * .55f), new Vector2(r * .68f, height * .78f), new Vector2(r * .3f, height * .92f), new Vector2(0f, height * .97f) }, 10, false, false);
        }

        static Bounds LocalBounds(Transform root)
        {
            bool any = false; var b = new Bounds();
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                var mf = r.GetComponent<MeshFilter>(); if (!mf || !mf.sharedMesh) continue;
                var mb = mf.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var p = root.InverseTransformPoint(r.transform.TransformPoint(corner));
                    if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p);
                }
            }
            return b;
        }

        // ---------------------------------------------------------------- cars and props

        /// <summary>A parked car from the project's traffic GLBs, scaled to <paramref name="length"/>, with a box collider.</summary>
        static Transform Car(Transform parent, string model, Vector3 at, float yaw, float length)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Art/Vehicles/TrafficCars/" + model + ".glb");
            if (!asset) { log.Add("WARN car model missing " + model); return null; }
            var root = new GameObject("Parked car - " + model).transform; root.SetParent(parent, false);
            root.SetPositionAndRotation(at, Quaternion.Euler(0, yaw, 0));
            var visual = ((GameObject)PrefabUtility.InstantiatePrefab(asset, root)).transform;
            visual.localPosition = Vector3.zero; visual.localRotation = Quaternion.identity;
            var b = LocalBounds(root);
            if (b.size.x > b.size.z) { visual.localRotation = Quaternion.Euler(0, 90, 0); b = LocalBounds(root); }
            // The GLBs' root node carries the import's own scale (100): scale on top of it, never over it.
            float s = length / Mathf.Max(.01f, b.size.z); visual.localScale *= s; b = LocalBounds(root);
            visual.localPosition -= new Vector3(b.center.x, b.min.y, b.center.z);
            foreach (var c in visual.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.isStatic = true;
            b = LocalBounds(root);
            var box = root.gameObject.AddComponent<BoxCollider>(); box.center = b.center; box.size = b.size;
            return root;
        }

        static readonly string[] CarModels = { "benz", "vette", "greensuv", "orangemusclecar", "jeep" };
    }
}
#endif
