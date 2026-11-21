#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ProjectHollywood.Editor.FreakwoodHills
{
    // 2026-11-04 furniture pass for the château's own rooms and the café. The older rooms were still blocks: sofas that were three
    // bevelled boxes, a piano that was a slab with a tilted board on it, chairs of a seat and a plank, a DJ booth that was a black
    // cuboid. Every piece here is modelled from turned, swept and outlined parts (rolled arms, a curved piano case, bentwood
    // backs, speaker cones) but keeps the collision box its block had, so cover, routes and the hiding spots play as before.
    // Positions are WORLD (the callers use C(x, y, z)); a "facing" is the way a seat looks or a front points, cardinal or not.
    public static partial class FreakwoodHillsBuilder
    {
        static Material PianoLacquer => Mat("PianoLacquer", new Color(.014f, .014f, .02f), .86f, .1f);
        static Material Cream => Mat("CreamLinen", new Color(.93f, .9f, .82f), .12f);
        static Material Leather => Mat("ClubLeather", new Color(.27f, .13f, .07f), .38f);
        static Material Speaker => Mat("SpeakerBlack", new Color(.03f, .03f, .035f), .25f);
        static Material Cone => Mat("SpeakerCone", new Color(.09f, .09f, .1f), .15f);
        static Material Silver => Mat("SilverTrim", new Color(.72f, .73f, .76f), .6f, .9f);

        /// <summary>A round rod (an arm roll, a rail, a bar) from a to b, both at the same height. A horizontal cylinder with end caps.</summary>
        static void Rod(GeoSet set, Material m, Vector3 a, Vector3 b, float radius, int sides = 10)
        {
            var profile = new List<Vector2>();
            for (int i = 0; i <= sides; i++)
            {
                float th = -Mathf.PI * .5f + i * Mathf.PI * 2f / sides;
                profile.Add(new Vector2(Mathf.Cos(th) * radius, Mathf.Sin(th) * radius));
            }
            set[m].Extrude(new[] { a, b }, profile, false, true);
        }

        /// <summary>A tall turned leg or post: a foot, a swelling and a taper, radius r at its fattest.</summary>
        static void TurnedLeg(GeoSet set, Material m, Vector3 foot, float height, float r)
        {
            set[m].Lathe(foot, new[]
            {
                new Vector2(r * .8f, 0f), new Vector2(r * .62f, height * .12f), new Vector2(r * .55f, height * .55f),
                new Vector2(r, height * .8f), new Vector2(r * .8f, height * .9f), new Vector2(r * 1.1f, height),
            }, 8, true, false);
        }

        // ---------------------------------------------------------------- seating

        /// <summary>
        /// A deep sofa (or, narrow, an armchair) standing at c with its seat looking along `facing`: a skirted base, thick rounded
        /// seat and back cushions, rolled arms, turned feet and throw pillows. The collision box is the whole sofa.
        /// </summary>
        static void PlushSofa(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes, Vector3 c, Vector3 facing, float w, float d,
            Material fabric, Material pillow, Material wood, bool collide = true)
        {
            var rot = Quaternion.LookRotation(facing); var right = Vector3.Cross(Vector3.up, facing).normalized;
            Vector3 P(float u, float y, float o) => c + right * u + Vector3.up * y + facing * o;
            float arm = Mathf.Min(.27f, w * .22f);
            int n = w > 2.4f ? 3 : w > 1.5f ? 2 : 1;
            float cw = (w - 2f * arm) / n;
            set[fabric].Bevel(P(0, .28f, 0), new Vector3(w - .03f, .22f, d - .05f), rot, .07f);
            foreach (int s in new[] { -1, 1 }) foreach (int o in new[] { -1, 1 })
                TurnedLeg(set, wood, P(s * (w * .5f - .11f), 0f, o * (d * .5f - .1f)), .16f, .035f);
            for (int i = 0; i < n; i++)
            {
                float u = -w * .5f + arm + cw * (i + .5f);
                set[fabric].Bevel(P(u, .49f, .08f), new Vector3(cw - .02f, .2f, d - .32f), rot, .095f);
                set[fabric].Bevel(P(u, .8f, -d * .5f + .25f), new Vector3(cw - .03f, .5f, .24f), rot * Quaternion.Euler(-12f, 0, 0), .095f);
            }
            set[fabric].Bevel(P(0, .72f, -d * .5f + .08f), new Vector3(w - .02f, .7f, .16f), rot, .06f);
            foreach (int s in new[] { -1, 1 })
            {
                float ax = s * (w * .5f - arm * .5f);
                set[fabric].Bevel(P(ax, .43f, 0f), new Vector3(arm - .02f, .36f, d - .02f), rot, .06f);
                // The roll along the top of the arm, a hair wider than the arm, with its end caps.
                Rod(set, fabric, P(ax, .62f, -d * .5f + .06f), P(ax, .62f, d * .5f - .04f), arm * .56f, 10);
            }
            if (n > 1)
                foreach (int s in new[] { -1, 1 })
                    set[pillow].Bevel(P(s * (w * .5f - arm - .3f), .72f, -d * .5f + .45f), new Vector3(.44f, .4f, .13f), rot * Quaternion.Euler(-16f, s * 14f, s * 7f), .06f);
            if (collide) boxes.Add((P(0, .38f, 0), new Vector3(w, .76f, d), rot));
        }

        /// <summary>A dining chair at foot looking along `facing`: turned front legs, raked back legs, an upholstered seat and a padded back in a wood frame.</summary>
        static void DiningChair(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes, Vector3 foot, Vector3 facing, Material fabric, Material wood, bool collide = true)
        {
            var rot = Quaternion.LookRotation(facing); var right = Vector3.Cross(Vector3.up, facing).normalized;
            Vector3 P(float u, float y, float o) => foot + right * u + Vector3.up * y + facing * o;
            foreach (int s in new[] { -1, 1 })
            {
                TurnedLeg(set, wood, P(s * .2f, 0f, .2f), .43f, .03f);
                set[wood].Bevel(P(s * .2f, .52f, -.23f), new Vector3(.045f, 1.04f, .045f), rot * Quaternion.Euler(-6f, 0, 0), .01f);
            }
            set[wood].Bevel(P(0, .43f, 0), new Vector3(.46f, .06f, .46f), rot, .014f);
            set[fabric].Bevel(P(0, .49f, .005f), new Vector3(.42f, .09f, .42f), rot, .04f);
            // The back: a padded panel between the stiles, a curved top rail above it.
            set[fabric].Bevel(P(0, .78f, -.235f), new Vector3(.34f, .38f, .05f), rot * Quaternion.Euler(-6f, 0, 0), .035f);
            set[wood].Bevel(P(0, 1.0f, -.255f), new Vector3(.46f, .07f, .05f), rot * Quaternion.Euler(-6f, 0, 0), .02f);
            set[wood].Bevel(P(0, .55f, -.225f), new Vector3(.4f, .04f, .04f), rot * Quaternion.Euler(-6f, 0, 0), .01f);
            if (collide) boxes.Add((foot + Vector3.up * .45f, new Vector3(.48f, .9f, .48f), rot));
        }

        /// <summary>A wingback armchair at foot looking along `facing`: side wings, a high curved back, a loose seat cushion, turned legs.</summary>
        static void Wingback(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes, Vector3 foot, Vector3 facing, Material fabric, Material wood)
        {
            var rot = Quaternion.LookRotation(facing); var right = Vector3.Cross(Vector3.up, facing).normalized;
            Vector3 P(float u, float y, float o) => foot + right * u + Vector3.up * y + facing * o;
            foreach (int s in new[] { -1, 1 }) foreach (int o in new[] { -1, 1 })
                TurnedLeg(set, wood, P(s * .3f, 0f, o * .3f), .17f, .035f);
            set[fabric].Bevel(P(0, .3f, 0), new Vector3(.8f, .26f, .8f), rot, .07f);
            set[fabric].Bevel(P(0, .5f, .06f), new Vector3(.58f, .15f, .6f), rot, .06f);
            set[fabric].Bevel(P(0, .95f, -.33f), new Vector3(.78f, 1.1f, .16f), rot, .08f);
            foreach (int s in new[] { -1, 1 })
            {
                set[fabric].Bevel(P(s * .37f, .62f, .02f), new Vector3(.16f, .56f, .76f), rot, .07f);                     // the arm
                set[fabric].Bevel(P(s * .36f, 1.05f, -.2f), new Vector3(.12f, .62f, .3f), rot * Quaternion.Euler(0, s * -14f, 0), .05f);   // the wing
            }
            set[wood].Box(P(0, .44f, .39f), new Vector3(.78f, .02f, .02f), rot);
            boxes.Add((foot + Vector3.up * .55f, new Vector3(.82f, 1.1f, .82f), rot));
        }

        /// <summary>A leather desk chair at foot looking along `facing`: a five-star base, a gas column, a padded seat and a tall curved back.</summary>
        static void DeskChair(GeoSet set, Vector3 foot, Vector3 facing, Material leather)
        {
            var rot = Quaternion.LookRotation(facing); var right = Vector3.Cross(Vector3.up, facing).normalized;
            Vector3 P(float u, float y, float o) => foot + right * u + Vector3.up * y + facing * o;
            for (int i = 0; i < 5; i++)
            {
                var spoke = Quaternion.Euler(0, i * 72f + 18f, 0);
                set[blackPaint].Bevel(foot + spoke * new Vector3(0, .05f, .16f), new Vector3(.045f, .03f, .32f), spoke, .008f);
                set[blackPaint].Lathe(foot + spoke * new Vector3(0, 0, .32f), new[] { new Vector2(.025f, 0f), new Vector2(.025f, .04f) }, 8, true, false);
            }
            set[chrome].Cylinder(foot + Vector3.up * .06f, .03f, .34f, 8);
            set[leather].Bevel(P(0, .46f, .02f), new Vector3(.54f, .1f, .52f), rot, .05f);
            set[leather].Bevel(P(0, .76f, -.26f), new Vector3(.5f, .62f, .1f), rot * Quaternion.Euler(-9f, 0, 0), .06f);
            set[blackPaint].Bevel(P(0, .4f, .02f), new Vector3(.5f, .05f, .48f), rot, .015f);
            foreach (int s in new[] { -1, 1 }) set[blackPaint].Bevel(P(s * .29f, .62f, -.02f), new Vector3(.04f, .04f, .36f), rot, .01f);
        }

        /// <summary>A recliner at foot looking along `facing`: a chunky base, a tilted back with a headrest, wide arms with a cup holder each, a footrest.</summary>
        static void Recliner(GeoSet set, Vector3 foot, Vector3 facing, Material fabric)
        {
            var rot = Quaternion.LookRotation(facing); var right = Vector3.Cross(Vector3.up, facing).normalized;
            Vector3 P(float u, float y, float o) => foot + right * u + Vector3.up * y + facing * o;
            set[blackPaint].Bevel(P(0, .07f, 0), new Vector3(.8f, .14f, .86f), rot, .03f);
            set[fabric].Bevel(P(0, .3f, 0), new Vector3(.8f, .3f, .86f), rot, .08f);
            set[fabric].Bevel(P(0, .55f, .08f), new Vector3(.62f, .16f, .6f), rot, .07f);
            set[fabric].Bevel(P(0, .88f, -.3f), new Vector3(.62f, .7f, .2f), rot * Quaternion.Euler(-16f, 0, 0), .08f);
            set[fabric].Bevel(P(0, 1.28f, -.4f), new Vector3(.4f, .2f, .14f), rot * Quaternion.Euler(-16f, 0, 0), .06f);
            set[fabric].Bevel(P(0, .24f, .6f), new Vector3(.58f, .1f, .36f), rot * Quaternion.Euler(-8f, 0, 0), .04f);
            foreach (int s in new[] { -1, 1 })
            {
                set[fabric].Bevel(P(s * .44f, .56f, -.02f), new Vector3(.17f, .34f, .88f), rot, .06f);
                set[blackPaint].Lathe(P(s * .44f, .73f, .16f), new[] { new Vector2(.04f, 0f), new Vector2(.04f, .02f) }, 8, true, false);
                set[Silver].Box(P(s * .44f, .735f, .16f), new Vector3(.075f, .006f, .075f), rot);
            }
        }

        /// <summary>A high-backed stool at a bar: a leather seat and a back on a chrome stem, a foot ring and a base plate.</summary>
        static void ClubStool(GeoSet set, Vector3 foot, Material seat)
        {
            set[chrome].Lathe(foot, new[] { new Vector2(.17f, 0f), new Vector2(.17f, .015f), new Vector2(.05f, .04f), new Vector2(.035f, .06f) }, 14, true, false);
            set[chrome].Cylinder(foot, .03f, .66f, 8);
            set[chrome].Annulus(foot + Vector3.up * .26f, .16f, .185f, 16);
            foreach (int k in new[] { 0, 1, 2, 3 }) set[chrome].Box(foot + Quaternion.Euler(0, k * 90f + 45f, 0) * new Vector3(0, .26f, .1f), new Vector3(.02f, .02f, .12f), Quaternion.Euler(0, k * 90f + 45f, 0));
            set[seat].Lathe(foot + Vector3.up * .66f, new[] { new Vector2(.06f, 0f), new Vector2(.2f, .015f), new Vector2(.225f, .06f), new Vector2(.2f, .11f), new Vector2(.1f, .13f), new Vector2(0f, .13f) }, 16, true, false);
        }

        // ---------------------------------------------------------------- the piano

        /// <summary>
        /// A grand piano with its keyboard end towards -z (rotated by `yaw`): a curved case from an outline, a lid hinged on the
        /// straight side and propped open, a keyboard of white and black keys, a music desk, three turned legs and a lyre of pedals.
        /// Collides as the old block did.
        /// </summary>
        static void GrandPiano(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes, Vector3 c, float yaw)
        {
            var rot = Quaternion.Euler(0, yaw, 0); Vector3 right = rot * Vector3.right, fwd = rot * Vector3.forward;
            Vector3 P(float x, float y, float z) => c + right * x + Vector3.up * y + fwd * z;
            var lacquer = PianoLacquer;
            var outline = new List<Vector2>
            {
                new Vector2(-.72f, -1f), new Vector2(.72f, -1f), new Vector2(.72f, -.05f), new Vector2(.68f, .25f), new Vector2(.55f, .55f),
                new Vector2(.36f, .82f), new Vector2(.1f, 1.02f), new Vector2(-.2f, 1.1f), new Vector2(-.72f, 1.1f),
            };
            set[lacquer].Slab(P(0, .66f, 0), right, fwd, Vector3.up, .3f, outline);
            // The lid: the same shape, hinged along the spine and lifted by its stick.
            const float lift = 34f;
            Vector3 hinge = P(-.72f, .965f, 0);
            Vector3 lu = (right * Mathf.Cos(lift * Mathf.Deg2Rad) + Vector3.up * Mathf.Sin(lift * Mathf.Deg2Rad)).normalized;
            Vector3 ln = (-right * Mathf.Sin(lift * Mathf.Deg2Rad) + Vector3.up * Mathf.Cos(lift * Mathf.Deg2Rad)).normalized;
            var lidOutline = new List<Vector2>();
            foreach (var p in outline) lidOutline.Add(new Vector2(p.x + .72f, p.y));
            set[lacquer].Slab(hinge, lu, fwd, ln, .035f, lidOutline);
            set[Brass].Box(P(.3f, 1.25f, .25f), new Vector3(.018f, .6f, .018f), rot * Quaternion.Euler(0, 0, 8f));
            // The keybed: white keys, the black ones on top, the key slip, a music desk.
            set[whitePaint].Box(P(0, .975f, -.86f), new Vector3(1.22f, .03f, .24f), rot);
            for (int k = 0; k < 21; k++)
                if (k % 7 != 2 && k % 7 != 6) set[blackPaint].Box(P((k - 9.8f) * .057f, .995f, -.8f), new Vector3(.032f, .02f, .12f), rot);
            set[lacquer].Bevel(P(0, .975f, -.995f), new Vector3(1.3f, .06f, .03f), rot, .008f);
            set[lacquer].Bevel(P(0, 1.2f, -.7f), new Vector3(1.0f, .34f, .02f), rot * Quaternion.Euler(14f, 0, 0), .006f);   // leans back towards the tail
            set[Brass].Box(P(0, 1.06f, -.8f), new Vector3(.3f, .008f, .008f), rot);
            // Legs, with a rounded foot cap each, and the pedal lyre under the keys.
            foreach (var (x, z) in new[] { (-.58f, -.86f), (.58f, -.86f), (-.38f, .98f) })
            {
                TurnedLeg(set, lacquer, P(x, 0f, z), .66f, .07f);
                set[Brass].Lathe(P(x, 0f, z), new[] { new Vector2(.05f, 0f), new Vector2(.05f, .02f), new Vector2(.03f, .03f) }, 8, true, true);
            }
            foreach (int s in new[] { -1, 0, 1 }) set[Brass].Bevel(P(s * .11f, .08f, -.9f), new Vector3(.07f, .02f, .16f), rot, .005f);
            set[lacquer].Box(P(-.12f, .34f, -.9f), new Vector3(.03f, .6f, .03f), rot);
            set[lacquer].Box(P(.12f, .34f, -.9f), new Vector3(.03f, .6f, .03f), rot);
            boxes.Add((c + fwd * .05f + Vector3.up * .5f, new Vector3(1.5f, 1f, 2.15f), rot));
            // The bench: a padded top on four turned legs, in front of the keys.
            Vector3 bench = P(0, 0, -1.58f);
            set[Leather].Bevel(bench + Vector3.up * .5f, new Vector3(.95f, .1f, .4f), rot, .04f);
            set[lacquer].Bevel(bench + Vector3.up * .44f, new Vector3(.98f, .05f, .42f), rot, .012f);
            foreach (int a in new[] { -1, 1 }) foreach (int b in new[] { -1, 1 })
                TurnedLeg(set, lacquer, bench + right * (a * .4f) + fwd * (b * .15f), .42f, .028f);
            boxes.Add((bench + Vector3.up * .26f, new Vector3(.95f, .52f, .4f), rot));
        }

        // ---------------------------------------------------------------- the dining room

        /// <summary>
        /// A long dining table at c (on the floor) running along x: a rounded top with a cloth runner, a pair of turned pedestals on
        /// plinths and a stretcher. Collides as a slab at table height (the pedestals are narrow and leave the legroom free).
        /// </summary>
        static void DiningTable(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes, Vector3 c, float length, float width, Material wood)
        {
            set[wood].Bevel(c + Vector3.up * .73f, new Vector3(length, .06f, width), Quaternion.identity, .02f);
            set[wood].Bevel(c + Vector3.up * .66f, new Vector3(length - .3f, .1f, width - .3f), Quaternion.identity, .015f);
            foreach (int s in new[] { -1, 1 })
            {
                var foot = c + Vector3.right * (s * (length * .5f - 1.05f));
                set[wood].Bevel(foot + Vector3.up * .05f, new Vector3(.34f, .1f, width * .78f), Quaternion.identity, .02f);
                set[wood].Lathe(foot + Vector3.up * .08f, new[]
                {
                    new Vector2(.14f, 0f), new Vector2(.1f, .08f), new Vector2(.08f, .18f), new Vector2(.14f, .26f), new Vector2(.15f, .3f),
                    new Vector2(.09f, .36f), new Vector2(.075f, .5f), new Vector2(.1f, .56f), new Vector2(.15f, .59f),
                }, 12, true, false);
            }
            set[wood].Bevel(c + Vector3.up * .13f, new Vector3(length - 2.1f, .06f, .08f), Quaternion.identity, .015f);
            set[rugBurgundy].Box(c + Vector3.up * .763f, new Vector3(length - .5f, .004f, width * .38f));
            set[gold].Box(c + Vector3.up * .766f + Vector3.forward * (width * .19f), new Vector3(length - .5f, .003f, .012f));
            set[gold].Box(c + Vector3.up * .766f - Vector3.forward * (width * .19f), new Vector3(length - .5f, .003f, .012f));
            boxes.Add((c + Vector3.up * .73f, new Vector3(length, .06f, width), Quaternion.identity));
        }

        /// <summary>A place setting at p (on the table top), the diner sitting towards `toward`: a plate with a rim, a napkin, a wine glass and a water glass.</summary>
        static void PlaceSetting(GeoSet set, Vector3 p, Vector3 toward)
        {
            var right = Vector3.Cross(Vector3.up, toward).normalized;
            set[Porcelain].Lathe(p, new[] { new Vector2(.075f, 0f), new Vector2(.13f, .012f), new Vector2(.135f, .02f), new Vector2(.115f, .016f), new Vector2(.0f, .01f) }, 18, false, false);
            set[Cream].Bevel(p + right * -.2f + Vector3.up * .006f, new Vector3(.09f, .008f, .16f), Quaternion.LookRotation(toward), .003f);
            set[Silver].Box(p + right * .2f + Vector3.up * .004f, new Vector3(.012f, .006f, .16f), Quaternion.LookRotation(toward));
            Vector3 glass = p + right * .14f - toward * -.2f;
            set[bottleClear].Lathe(glass, new[] { new Vector2(.03f, 0f), new Vector2(.03f, .006f), new Vector2(.007f, .014f), new Vector2(.007f, .09f), new Vector2(.04f, .13f), new Vector2(.042f, .2f), new Vector2(.036f, .2f) }, 10, false, false);
            set[bottleClear].Lathe(glass + right * .1f - toward * .04f, new[] { new Vector2(.032f, 0f), new Vector2(.036f, .1f), new Vector2(.03f, .1f) }, 10, false, true);
        }

        /// <summary>A three-armed candelabra at foot: a brass stem on a round base, three candles with small flames.</summary>
        static void Candelabra(GeoSet set, Vector3 foot)
        {
            set[Brass].Lathe(foot, new[] { new Vector2(.09f, 0f), new Vector2(.09f, .02f), new Vector2(.03f, .06f), new Vector2(.02f, .1f), new Vector2(.035f, .14f), new Vector2(.02f, .2f), new Vector2(.02f, .3f) }, 12, true, false);
            set[Brass].Box(foot + Vector3.up * .3f, new Vector3(.34f, .015f, .015f));
            foreach (int s in new[] { -1, 0, 1 })
            {
                Vector3 top = foot + new Vector3(s * .17f, s == 0 ? .38f : .33f, 0f);
                set[Brass].Cylinder(top - Vector3.up * .03f, .025f, .03f, 8);
                set[Cream].Cylinder(top, .016f, .13f, 8);
                set[pendantGlow].Lathe(top + Vector3.up * .13f, new[] { new Vector2(.01f, 0f), new Vector2(.012f, .02f), new Vector2(0f, .045f) }, 6, false, false);
            }
        }

        /// <summary>A sideboard against a wall at c (on the floor): a walnut carcase with four panelled doors and brass pulls, a stone top, a pair of lamps and a decanter on it.</summary>
        static void Sideboard(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes, Vector3 c, float length, float depth, Material wood)
        {
            set[blackPaint].Box(c + Vector3.up * .06f, new Vector3(length - .2f, .12f, depth - .1f));
            set[wood].Bevel(c + Vector3.up * .5f, new Vector3(length, .76f, depth), Quaternion.identity, .015f);
            set[trim].Bevel(c + Vector3.up * .91f, new Vector3(length + .06f, .05f, depth + .05f), Quaternion.identity, .01f);
            int doors = 4;
            float dw = (length - .2f) / doors;
            for (int i = 0; i < doors; i++)
            {
                float x = -length * .5f + .1f + dw * (i + .5f);
                set[Mat("SideboardPanel", new Color(.2f, .12f, .08f), .4f)].Bevel(c + new Vector3(x, .5f, -depth * .5f - .004f), new Vector3(dw - .06f, .62f, .014f), Quaternion.identity, .006f);
                set[Brass].Box(c + new Vector3(x + (i % 2 == 0 ? .1f : -.1f), .62f, -depth * .5f - .02f), new Vector3(.025f, .09f, .02f));
            }
            foreach (float x in new[] { -length * .5f + .5f, length * .5f - .5f })
            {
                set[Brass].Lathe(c + new Vector3(x, .94f, 0f), new[] { new Vector2(.07f, 0f), new Vector2(.03f, .06f), new Vector2(.04f, .16f), new Vector2(.02f, .28f) }, 10, true, false);
                set[pendantGlow].Lathe(c + new Vector3(x, 1.2f, 0f), new[] { new Vector2(.12f, 0f), new Vector2(.08f, .2f) }, 12, false, false);
            }
            set[bottleAmber].Lathe(c + new Vector3(.2f, .94f, 0f), new[] { new Vector2(.06f, 0f), new Vector2(.06f, .14f), new Vector2(.015f, .24f), new Vector2(.015f, .3f) }, 10, true, false);
            set[bottleAmber].Lathe(c + new Vector3(.2f, 1.24f, 0f), new[] { new Vector2(.03f, 0f), new Vector2(.02f, .05f) }, 8, true, false);
            boxes.Add((c + Vector3.up * .47f, new Vector3(length, .94f, depth), Quaternion.identity));
        }

        // ---------------------------------------------------------------- the library

        /// <summary>A globe on a walnut stand: a ring and a lathed pedestal, the sphere tilted on its axis.</summary>
        static void Globe(GeoSet set, Vector3 foot)
        {
            var ocean = Mat("GlobeOcean", new Color(.12f, .28f, .42f), .45f);
            set[Walnut].Lathe(foot, new[] { new Vector2(.2f, 0f), new Vector2(.2f, .03f), new Vector2(.06f, .08f), new Vector2(.04f, .2f), new Vector2(.05f, .78f) }, 12, true, false);
            set[Brass].Annulus(foot + Vector3.up * 1.0f, .27f, .285f, 20);
            set[ocean].Blob(foot + Vector3.up * 1.0f, Vector3.one * .26f, 8, 16);
            set[Mat("GlobeLand", new Color(.46f, .5f, .28f), .35f)].Blob(foot + new Vector3(.06f, 1.04f, .14f), new Vector3(.17f, .12f, .17f), 6, 10);
            set[Brass].Box(foot + Vector3.up * 1.0f, new Vector3(.012f, .62f, .012f), Quaternion.Euler(0, 0, 18f));
        }

        /// <summary>A rolling library ladder on a brass rail: two rails leaning on the shelves from `foot`, rungs between them. Visual only (it stands against the shelves).</summary>
        static void LibraryLadder(GeoSet set, Vector3 foot, float yawToWall)
        {
            var rot = Quaternion.Euler(0, yawToWall, 0); Vector3 fwd = rot * Vector3.forward, right = rot * Vector3.right;
            var lean = rot * Quaternion.Euler(11f, 0, 0);   // the tops lean towards the wall (+ forward)
            foreach (int s in new[] { -1, 1 })
            {
                    set[Walnut].Bevel(foot + right * (s * .22f) + Vector3.up * 1.45f + fwd * .27f, new Vector3(.05f, 3.0f, .05f), lean, .01f);
                set[Brass].Box(foot + right * (s * .22f) + Vector3.up * .06f + fwd * -.04f, new Vector3(.05f, .06f, .05f), rot);
            }
            for (int i = 0; i < 9; i++)
                set[Walnut].Bevel(foot + Vector3.up * (.28f + i * .3f) + fwd * (.02f + i * .057f), new Vector3(.44f, .035f, .09f), rot, .008f);
            set[Brass].Box(foot + Vector3.up * 3.05f + fwd * .55f, new Vector3(.58f, .02f, .02f), rot);
        }

        /// <summary>A banker's lamp on a desk: a brass base and arm, a green glass shade that glows.</summary>
        static void BankersLamp(GeoSet set, Vector3 foot, Vector3 facing)
        {
            var rot = Quaternion.LookRotation(facing);
            set[Brass].Lathe(foot, new[] { new Vector2(.08f, 0f), new Vector2(.08f, .02f), new Vector2(.02f, .05f), new Vector2(.015f, .3f) }, 10, true, false);
            set[Brass].Box(foot + Vector3.up * .32f + rot * new Vector3(0, 0, .05f), new Vector3(.02f, .02f, .12f), rot);
            set[Mat("BankerGreenGlass", new Color(.05f, .35f, .2f), .7f, 0f, null, null, new Color(.2f, .8f, .45f))].Bevel(foot + Vector3.up * .36f + rot * new Vector3(0, 0, .12f), new Vector3(.34f, .1f, .16f), rot, .04f);
        }

        // ---------------------------------------------------------------- the ballroom

        /// <summary>
        /// The DJ booth, its front looking along `facing` (towards the dance floor): a lacquer desk with a glowing front panel, two
        /// turntables and a mixer on top, a laptop, headphones. Collides as the old block did (size = its footprint and height).
        /// </summary>
        static void DjBooth(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes, Vector3 c, Vector3 facing, float length, float depth, float height)
        {
            var rot = Quaternion.LookRotation(facing); var right = Vector3.Cross(Vector3.up, facing).normalized;
            Vector3 P(float u, float y, float o) => c + right * u + Vector3.up * y + facing * o;
            var neon = Mat("DjNeon", new Color(.05f, .04f, .08f), .5f, 0f, null, null, new Color(1.6f, .25f, 1.4f));
            var cyan = Mat("DjCyan", new Color(.03f, .08f, .1f), .5f, 0f, null, null, new Color(.2f, 1.2f, 1.6f));
            set[PianoLacquer].Bevel(P(0, height * .5f - .06f, 0), new Vector3(length, height - .12f, depth), rot, .04f);
            set[Silver].Bevel(P(0, height - .03f, 0), new Vector3(length + .06f, .06f, depth + .06f), rot, .012f);
            set[neon].Box(P(0, height * .62f, depth * .5f + .004f), new Vector3(length - .3f, .05f, .01f), rot);
            set[cyan].Box(P(0, height * .22f, depth * .5f + .004f), new Vector3(length - .3f, .035f, .01f), rot);
            foreach (int s in new[] { -1, 1 })
            {
                var deck = P(s * length * .27f, height, 0f);
                set[blackPaint].Bevel(deck + Vector3.up * .025f, new Vector3(.5f, .05f, depth - .14f), rot, .012f);
                set[Silver].Lathe(deck + Vector3.up * .05f, new[] { new Vector2(.015f, 0f), new Vector2(.19f, 0f), new Vector2(.19f, .012f), new Vector2(.015f, .012f) }, 20, true, false);
                set[blackPaint].Lathe(deck + Vector3.up * .062f, new[] { new Vector2(.185f, 0f), new Vector2(.185f, .008f) }, 20, true, false);
                set[Silver].Box(deck + rot * new Vector3(.18f, .07f, -.1f) + Vector3.up * 0f, new Vector3(.015f, .012f, .22f), rot * Quaternion.Euler(0, 24f, 0));
                set[cyan].Box(deck + rot * new Vector3(-.2f, .052f, .0f), new Vector3(.016f, .004f, .22f), rot);
            }
            set[blackPaint].Bevel(P(0, height + .03f, 0), new Vector3(.34f, .06f, depth - .1f), rot, .01f);
            for (int k = 0; k < 4; k++)
            {
                set[Silver].Cylinder(P(-.1f + k * .067f, height + .06f, depth * .22f), .013f, .018f, 8);
                set[neon].Box(P(-.1f + k * .067f, height + .063f, -depth * .1f), new Vector3(.012f, .004f, .1f), rot);
            }
            set[Silver].Bevel(P(0, height + .012f, -depth * .3f + length * .0f) + right * (length * .43f), new Vector3(.32f, .02f, .22f), rot, .006f);
            set[screenGlow].Box(P(length * .43f, height + .13f, -depth * .3f - .1f), new Vector3(.3f, .19f, .008f), rot * Quaternion.Euler(-72f, 0, 0));
            boxes.Add((P(0, height * .5f, 0), new Vector3(Mathf.Abs(Vector3.Dot(facing, Vector3.right)) > .5f ? depth : length, height, Mathf.Abs(Vector3.Dot(facing, Vector3.right)) > .5f ? length : depth), Quaternion.identity));
        }

        /// <summary>A stage speaker at foot, its front looking along `facing`: a cabinet with a woofer cone and a horn tweeter on each of its two halves, a handle each side.</summary>
        static void StageSpeaker(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes, Vector3 foot, Vector3 facing, float w, float h, float d)
        {
            var rot = Quaternion.LookRotation(facing); var right = Vector3.Cross(Vector3.up, facing).normalized;
            Vector3 P(float u, float y, float o) => foot + right * u + Vector3.up * y + facing * o;
            set[Speaker].Bevel(P(0, h * .5f, 0), new Vector3(w, h, d), rot, .035f);
            // Each driver is a few short rods stacked towards the front (a flat Disc only faces up or down): the surround, the cone
            // and its dust cap, so the front reads as speakers and not as a black block.
            float rw = Mathf.Min(w, h * .4f) * .46f;
            foreach (float y in new[] { h * .27f, h * .74f })
            {
                Vector3 centre = P(0, y, d * .5f);
                Rod(set, Silver, centre, centre + facing * .014f, rw, 20);
                Rod(set, Cone, centre + facing * .014f, centre + facing * .03f, rw * .8f, 20);
                Rod(set, Silver, centre + facing * .03f, centre + facing * .042f, rw * .3f, 12);
            }
            Vector3 horn = P(0, h * .5f, d * .5f);
            Rod(set, Silver, horn, horn + facing * .02f, .06f, 14);
            Rod(set, Speaker, horn + facing * .02f, horn + facing * .034f, .035f, 12);
            foreach (int s in new[] { -1, 1 }) set[Silver].Box(P(s * (w * .5f + .004f), h * .55f, 0), new Vector3(.012f, .03f, .2f), rot);
            boxes.Add((P(0, h * .5f, 0), new Vector3(Mathf.Abs(Vector3.Dot(facing, Vector3.right)) > .5f ? d : w, h, Mathf.Abs(Vector3.Dot(facing, Vector3.right)) > .5f ? w : d), Quaternion.identity));
        }

        /// <summary>A lit dance floor: a grid of glowing tiles in four colours, over the black floor, in a diagonal pattern so it reads as a floor and not a screen.</summary>
        static void DanceFloor(GeoSet set, Vector3 centre, float size, int cells)
        {
            var glow = new[]
            {
                Mat("DanceTileA", new Color(.06f, .01f, .08f), .8f, 0f, null, null, new Color(.62f, .05f, .5f)),
                Mat("DanceTileB", new Color(.01f, .05f, .08f), .8f, 0f, null, null, new Color(.05f, .4f, .62f)),
                Mat("DanceTileC", new Color(.08f, .05f, .01f), .8f, 0f, null, null, new Color(.6f, .28f, .03f)),
                Mat("DanceTileD", new Color(.012f, .012f, .016f), .9f, .2f),
            };
            float step = size / cells, gap = .035f;
            for (int i = 0; i < cells; i++)
                for (int j = 0; j < cells; j++)
                {
                    var m = glow[((i + j) % 4 == 3 || (i * 2 + j) % 7 == 0) ? 3 : (i + 2 * j) % 3];
                    float x0 = -size * .5f + i * step + gap, x1 = x0 + step - 2 * gap, z0 = -size * .5f + j * step + gap, z1 = z0 + step - 2 * gap;
                    set[m].Quad(centre + new Vector3(x0, 0, z0), centre + new Vector3(x0, 0, z1), centre + new Vector3(x1, 0, z1), centre + new Vector3(x1, 0, z0), Vector3.up);
                }
        }

        // ---------------------------------------------------------------- bedrooms

        /// <summary>
        /// One of the château's beds at c (on the floor), its head towards -z: a proper bed (frame, mattress, folded duvet, pillows,
        /// tall headboard) with a nightstand on each side holding a lamp and a drawer pull. Replaces the old slab and headboard block.
        /// </summary>
        static void ChateauBed(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes, Vector3 c, float width, Material duvet, Material board, Material throwMat)
        {
            Bed(set, boxes, c, Vector3.back, width, 2.0f, duvet, board, throwMat);
            foreach (int s in new[] { -1, 1 })
            {
                var stand = c + new Vector3(s * (width * .5f + .45f), 0f, -.85f);
                set[Walnut].Bevel(stand + Vector3.up * .27f, new Vector3(.5f, .54f, .42f), Quaternion.identity, .02f);
                set[blackPaint].Box(stand + new Vector3(0f, .36f, .213f), new Vector3(.36f, .006f, .004f));
                set[blackPaint].Box(stand + new Vector3(0f, .18f, .213f), new Vector3(.36f, .006f, .004f));
                set[Brass].Box(stand + new Vector3(0f, .45f, .222f), new Vector3(.1f, .015f, .02f));
                set[Brass].Box(stand + new Vector3(0f, .27f, .222f), new Vector3(.1f, .015f, .02f));
                set[Brass].Cylinder(stand + Vector3.up * .54f, .05f, .02f, 10);
                set[Brass].Cylinder(stand + Vector3.up * .56f, .012f, .18f, 6);
                set[pendantGlow].Lathe(stand + Vector3.up * .72f, new[] { new Vector2(.09f, 0f), new Vector2(.15f, .17f) }, 12, false, false);
                boxes.Add((stand + Vector3.up * .27f, new Vector3(.5f, .54f, .42f), Quaternion.identity));
            }
        }

        // ---------------------------------------------------------------- walls and ceilings

        /// <summary>
        /// Panel moulding on both faces of a partition (a, b are its ends in château-local x, z; y0..y1 its height; t its thickness):
        /// raised frames with a lighter field above the dado, spaced between the openings, and a casing (jambs, a lintel and a cap)
        /// round every square doorway. Arched openings and short stretches of wall are left plain. All of it is a few centimetres
        /// proud of the wall, so nothing changes for collision or the nav mesh.
        /// </summary>
        static void WallPanels(GeoSet set, Vector2 a, Vector2 b, float y0, float y1, float t, Geo.Opening[] openings)
        {
            var dir = b - a; float len = dir.magnitude;
            if (len < .8f) return;
            dir /= len;
            var along = new Vector3(dir.x, 0, dir.y); var n = new Vector3(-dir.y, 0, dir.x); var rot = Quaternion.LookRotation(n);
            var origin = C(a.x, 0, a.y);
            float bottom = y0 + 1.38f, top = y1 - .55f, ph = top - bottom;
            var field = Mat("Wainscot", new Color(.86f, .84f, .79f), .35f);
            const float margin = .22f, strip = .05f, proj = .024f, gap = .16f;
            foreach (int s in new[] { -1, 1 })
            {
                float face = t * .5f;
                // The panels, between the floor-length openings.
                if (ph > .9f)
                {
                    float cursor = 0f;
                    foreach (var o in openings.Where(o => o.sill <= y0 + .05f).OrderBy(o => o.u0).Append(Geo.Opening.Square(len, len, y0, y0)))
                    {
                        float usable = o.u0 - cursor - 2f * margin;
                        if (usable >= .8f)
                        {
                            int count = Mathf.Max(1, Mathf.RoundToInt(usable / 1.35f));
                            float pw = (usable - gap * (count - 1)) / count;
                            for (int i = 0; i < count; i++)
                            {
                                float u = cursor + margin + pw * .5f + i * (pw + gap);
                                Vector3 mid = origin + along * u + Vector3.up * (bottom + ph * .5f) + n * (s * (face + proj * .5f));
                                set[whitePaint].Box(mid + Vector3.up * (ph * .5f - strip * .5f), new Vector3(pw, strip, proj), rot);
                                set[whitePaint].Box(mid - Vector3.up * (ph * .5f - strip * .5f), new Vector3(pw, strip, proj), rot);
                                foreach (int e in new[] { -1, 1 })
                                    set[whitePaint].Box(mid + along * (e * (pw * .5f - strip * .5f)), new Vector3(strip, ph - 2f * strip, proj), rot);
                                set[field].Box(origin + along * u + Vector3.up * (bottom + ph * .5f) + n * (s * (face + .004f)), new Vector3(pw - 2f * strip, ph - 2f * strip, .008f), rot);
                            }
                        }
                        cursor = o.u1;
                    }
                }
                // The casings round the square doorways.
                foreach (var o in openings)
                {
                    if (o.arched || o.sill > y0 + .05f) continue;
                    float h = o.head - y0;
                    if (h < 1.5f) continue;
                    foreach (float u in new[] { o.u0 - .045f, o.u1 + .045f })
                        set[whitePaint].Box(origin + along * u + Vector3.up * (y0 + h * .5f) + n * (s * (face + .016f)), new Vector3(.09f, h, .032f), rot);
                    float mid2 = (o.u0 + o.u1) * .5f, span = o.u1 - o.u0;
                    set[whitePaint].Box(origin + along * mid2 + Vector3.up * (y0 + h + .05f) + n * (s * (face + .022f)), new Vector3(span + .27f, .12f, .044f), rot);
                    set[whitePaint].Box(origin + along * mid2 + Vector3.up * (y0 + h + .135f) + n * (s * (face + .03f)), new Vector3(span + .36f, .05f, .06f), rot);
                }
            }
        }

        /// <summary>A plaster ceiling rose at ceilingPoint (on the ceiling): a wide moulded ring with a smaller one below it, for a chandelier to hang from.</summary>
        static void CeilingRose(GeoSet set, Vector3 ceilingPoint, float radius)
        {
            set[whitePaint].Lathe(ceilingPoint - Vector3.up * .13f, new[] { new Vector2(radius * .34f, 0f), new Vector2(radius * .9f, 0f), new Vector2(radius, .04f), new Vector2(radius, .13f) }, 28, false, false);
            set[whitePaint].Lathe(ceilingPoint - Vector3.up * .2f, new[] { new Vector2(.05f, 0f), new Vector2(radius * .45f, 0f), new Vector2(radius * .5f, .03f), new Vector2(radius * .5f, .08f) }, 24, false, false);
        }

        // ---------------------------------------------------------------- the café

        /// <summary>
        /// The espresso bar on the café's back counter (`top` is the counter top under the machine, the machine's front looks
        /// west): two group heads with portafilters, a steam wand, a drip tray, a grinder with a hopper, cups on saucers and a milk jug.
        /// </summary>
        static void EspressoBar(GeoSet set, Vector3 top)
        {
            foreach (int s in new[] { -1, 1 })
            {
                var head = top + new Vector3(-.26f, .14f, s * .15f);
                set[chrome].Cylinder(head, .042f, .06f, 10);
                set[blackPaint].Bevel(head + new Vector3(-.08f, -.012f, 0f), new Vector3(.17f, .025f, .03f), Quaternion.identity, .005f);
                set[blackPaint].Lathe(head + new Vector3(-.04f, -.07f, 0f), new[] { new Vector2(.036f, 0f), new Vector2(.036f, .05f) }, 8, true, false);
            }
            set[Silver].Box(top + new Vector3(-.2f, .07f, 0f), new Vector3(.12f, .012f, .5f));
            set[chrome].Cylinder(top + new Vector3(-.2f, .28f, -.26f), .008f, .2f, 6);
            Rod(set, Mat("EspressoGauge", new Color(.9f, .88f, .8f), .5f, 0f, null, null, new Color(.4f, .4f, .3f)), top + new Vector3(-.25f, .34f, 0f), top + new Vector3(-.264f, .34f, 0f), .035f, 12);
            // The grinder: a black body with a glass hopper and a silver chute.
            var grinder = top + new Vector3(0f, 0f, -.85f);
            set[blackPaint].Bevel(grinder + Vector3.up * .2f, new Vector3(.2f, .4f, .22f), Quaternion.identity, .03f);
            set[bottleClear].Lathe(grinder + Vector3.up * .4f, new[] { new Vector2(.06f, 0f), new Vector2(.09f, .18f), new Vector2(.1f, .22f) }, 12, false, false);
            set[Silver].Box(grinder + new Vector3(-.13f, .16f, 0f), new Vector3(.05f, .05f, .05f));
            // Cups on saucers by the machine, and a steel milk jug.
            CafeFixtureShapes.Append(set[Porcelain], CafeFixtureShapes.Cups(top));
            CafeFixtureShapes.Append(set[chrome], CafeFixtureShapes.Jug(top));
        }

        /// <summary>
        /// A café chair at `at` looking along `yaw` (the way Chair(...) takes it): a round cushioned seat, four splayed legs, a curved
        /// bentwood back rail on two posts, and a foot ring. Collides as the old chair did.
        /// </summary>
        static void CafeChair(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes, Vector3 at, float yaw, Material seat)
        {
            var rot = Quaternion.Euler(0, yaw, 0);
            var wood = Mat("CafeBentwood", new Color(.12f, .08f, .06f), .4f);
            set[seat].Lathe(at + Vector3.up * .44f, new[] { new Vector2(.05f, 0f), new Vector2(.22f, 0f), new Vector2(.235f, .025f), new Vector2(.22f, .05f), new Vector2(0f, .055f) }, 16, true, false);
            set[wood].Annulus(at + Vector3.up * .435f, .2f, .235f, 16);
            foreach (int a in new[] { -1, 1 }) foreach (int b in new[] { -1, 1 })
            {
                var splay = rot * Quaternion.Euler(b * -5f, 0, a * 5f);
                set[wood].Bevel(at + rot * new Vector3(a * .2f, .22f, b * .19f), new Vector3(.028f, .45f, .028f), splay, .006f);
            }
            set[wood].Annulus(at + Vector3.up * .2f, .17f, .185f, 14);
            // The back: two posts and a curved rail sweeping round behind the sitter.
            foreach (int a in new[] { -1, 1 }) set[wood].Bevel(at + rot * new Vector3(a * .19f, .68f, -.2f), new Vector3(.03f, .5f, .03f), rot * Quaternion.Euler(-5f, 0, 0), .006f);
            var arc = new List<Vector3>();
            for (int k = 0; k <= 8; k++)
            {
                float t = (k / 8f - .5f) * 84f * Mathf.Deg2Rad;
                arc.Add(at + rot * new Vector3(Mathf.Sin(t) * .22f, .88f, -Mathf.Cos(t) * .22f));
            }
            var rail = new List<Vector2> { new Vector2(-.014f, 0f), new Vector2(.014f, 0f), new Vector2(.014f, .06f), new Vector2(-.014f, .06f), new Vector2(-.014f, 0f) };
            // Travelling the arc left to right, "out" is to the right: the profile's thickness sits on the rail's outer face.
            set[wood].Extrude(arc, rail, false, true);
            boxes.Add((at + Vector3.up * .45f, new Vector3(.42f, .9f, .42f), rot));
        }

        /// <summary>
        /// Interior architectural trim along wall a→b (in the GeoSet's own coordinate space): skirting board, optional
        /// chair rail / wainscot panels, cove/crown cornice, and door casings around full-height square openings.
        /// faceSign: +1 trims the +n side (inward on a CCW perimeter), -1 the -n side, 0 both faces.
        /// </summary>
        static void TrimInteriorWall(GeoSet set, Vector3 a, Vector3 b, float y0, float y1, float t,
            Material trimMat, Material panelMat = null, Material crownMat = null,
            int faceSign = 0, bool withDado = false, bool withPanels = false, bool withCrown = true, params Geo.Opening[] openings)
        {
            Vector3 flat = b - a; flat.y = 0f; float len = flat.magnitude;
            if (len < .6f) return;
            Vector3 along = flat / len, n = new Vector3(-along.z, 0f, along.x);
            Quaternion rot = Quaternion.LookRotation(n);
            Vector3 origin = new Vector3(a.x, 0f, a.z);
            crownMat ??= trimMat;
            var faces = faceSign == 0 ? new[] { -1, 1 } : new[] { faceSign };
            var floorHoles = (openings ?? System.Array.Empty<Geo.Opening>()).Where(o => o.sill <= y0 + .16f).OrderBy(o => o.u0).ToArray();
            var dadoHoles = (openings ?? System.Array.Empty<Geo.Opening>()).Where(o => o.sill <= y0 + 1.08f).OrderBy(o => o.u0).ToArray();
            var allHoles = (openings ?? System.Array.Empty<Geo.Opening>()).OrderBy(o => o.u0).ToArray();

            foreach (int s in faces)
            {
                float half = t * .5f;
                // Skirting broken at floor-level doorways and full-height French windows.
                float cursor = 0f;
                foreach (var o in floorHoles.Append(Geo.Opening.Square(len, len, y0, y0)))
                {
                    float seg = o.u0 - cursor;
                    if (seg > .08f)
                    {
                        var mid = origin + along * ((cursor + o.u0) * .5f) + n * (s * (half + .014f));
                        set[trimMat].Box(mid + Vector3.up * (y0 + .065f), new Vector3(seg, .13f, .028f), rot);
                    }
                    cursor = Mathf.Max(cursor, o.u1);
                }
                // Dado panel & chair rail broken at any opening whose sill falls below chair-rail height.
                if (withDado)
                {
                    cursor = 0f;
                    foreach (var o in dadoHoles.Append(Geo.Opening.Square(len, len, y0, y0)))
                    {
                        float seg = o.u0 - cursor;
                        if (seg > .08f)
                        {
                            var mid = origin + along * ((cursor + o.u0) * .5f) + n * (s * (half + .014f));
                            if (panelMat != null)
                                set[panelMat].Box(origin + along * ((cursor + o.u0) * .5f) + n * (s * (half + .006f)) + Vector3.up * (y0 + .54f), new Vector3(seg, .92f, .012f), rot);
                            set[trimMat].Box(mid + Vector3.up * (y0 + 1.02f), new Vector3(seg, .048f, .034f), rot);
                        }
                        cursor = Mathf.Max(cursor, o.u1);
                    }
                }

                // Raised upper wainscot frames between full openings when requested.
                if (withPanels && y1 - y0 > 2.8f)
                {
                    float bottom = y0 + 1.38f, top = y1 - .55f, ph = top - bottom;
                    var field = panelMat ?? Mat("Wainscot", new Color(.86f, .84f, .79f), .35f);
                    const float margin = .22f, strip = .05f, proj = .024f, gap = .16f;
                    cursor = 0f;
                    foreach (var o in allHoles.Append(Geo.Opening.Square(len, len, y0, y0)))
                    {
                        float usable = o.u0 - cursor - 2f * margin;
                        if (usable >= .8f && ph > .85f)
                        {
                            int count = Mathf.Max(1, Mathf.RoundToInt(usable / 1.45f));
                            float pw = (usable - gap * (count - 1)) / count;
                            for (int i = 0; i < count; i++)
                            {
                                float u = cursor + margin + pw * .5f + i * (pw + gap);
                                Vector3 mid = origin + along * u + Vector3.up * (bottom + ph * .5f) + n * (s * (half + proj * .5f));
                                set[trimMat].Box(mid + Vector3.up * (ph * .5f - strip * .5f), new Vector3(pw, strip, proj), rot);
                                set[trimMat].Box(mid - Vector3.up * (ph * .5f - strip * .5f), new Vector3(pw, strip, proj), rot);
                                foreach (int e in new[] { -1, 1 })
                                    set[trimMat].Box(mid + along * (e * (pw * .5f - strip * .5f)), new Vector3(strip, ph - 2f * strip, proj), rot);
                                set[field].Box(origin + along * u + Vector3.up * (bottom + ph * .5f) + n * (s * (half + .004f)), new Vector3(pw - 2f * strip, ph - 2f * strip, .008f), rot);
                            }
                        }
                        cursor = Mathf.Max(cursor, o.u1);
                    }
                }

                // Stepped ceiling cornice running unbroken along y1.
                if (withCrown)
                    set[crownMat].Box(origin + along * (len * .5f) + Vector3.up * (y1 - .045f) + n * (s * (half + .02f)), new Vector3(len, .09f, .04f), rot);

                // Casings around square floor-level doorways.
                foreach (var o in floorHoles)
                {
                    if (o.arched) continue;
                    float h = o.head - y0;
                    if (h < 1.5f) continue;
                    foreach (float u in new[] { o.u0 - .045f, o.u1 + .045f })
                        set[trimMat].Box(origin + along * u + Vector3.up * (y0 + h * .5f) + n * (s * (half + .016f)), new Vector3(.09f, h, .032f), rot);
                    float midU = (o.u0 + o.u1) * .5f, span = o.u1 - o.u0;
                    set[trimMat].Box(origin + along * midU + Vector3.up * (y0 + h + .05f) + n * (s * (half + .022f)), new Vector3(span + .26f, .11f, .044f), rot);
                    set[trimMat].Box(origin + along * midU + Vector3.up * (y0 + h + .125f) + n * (s * (half + .028f)), new Vector3(span + .34f, .045f, .056f), rot);
                }
                // Interior architrave casings & projecting sills round square windows.
                foreach (var o in allHoles)
                {
                    if (o.arched || o.sill <= y0 + .16f) continue;
                    float h = o.head - o.sill;
                    if (h < .5f || o.sill < y0 || o.head > y1 + .05f) continue;
                    float midU = (o.u0 + o.u1) * .5f, span = o.u1 - o.u0;
                    foreach (float u in new[] { o.u0 - .04f, o.u1 + .04f })
                        set[trimMat].Box(origin + along * u + Vector3.up * (o.sill + h * .5f) + n * (s * (half + .015f)), new Vector3(.08f, h + .04f, .03f), rot);
                    set[trimMat].Box(origin + along * midU + Vector3.up * (o.head + .045f) + n * (s * (half + .02f)), new Vector3(span + .22f, .09f, .04f), rot);
                    set[trimMat].Box(origin + along * midU + Vector3.up * (o.sill - .025f) + n * (s * (half + .035f)), new Vector3(span + .24f, .05f, .07f), rot);
                }
            }
        }

        /// <summary>Render-only transverse beams across a ceiling slab so rooms read as coffered rather than flat planes.</summary>
        static void CeilingBeams(GeoSet set, Material m, Vector3 minCorner, Vector3 maxCorner, float ceilingY,
            int alongXBeams, int alongZBeams, float width = .16f, float drop = .14f, bool chateau = false)
        {
            Vector3 At(float x, float y, float z) => chateau ? C(x, y, z) : new Vector3(x, y, z);
            float sx = maxCorner.x - minCorner.x, sz = maxCorner.z - minCorner.z;
            for (int i = 1; i <= alongXBeams; i++)
            {
                float z = Mathf.Lerp(minCorner.z, maxCorner.z, i / (float)(alongXBeams + 1));
                set[m].Box(At((minCorner.x + maxCorner.x) * .5f, ceilingY - drop * .5f, z), new Vector3(sx, drop, width));
            }
            for (int i = 1; i <= alongZBeams; i++)
            {
                float x = Mathf.Lerp(minCorner.x, maxCorner.x, i / (float)(alongZBeams + 1));
                set[m].Box(At(x, ceilingY - drop * .5f, (minCorner.z + maxCorner.z) * .5f), new Vector3(width, drop, sz));
            }
        }

        /// <summary>A suspended pendant with a metal outer shade and recessed diffused interior lamp (no flat glowing white cone).</summary>
        static void FramedPendant(GeoSet set, Vector3 at, float ceilingY, float radius, float height, Material shadeMat)
        {
            float cordLen = Mathf.Max(.15f, ceilingY - (at.y + height));
            set[blackPaint].Box(at + Vector3.up * (height + cordLen * .5f), new Vector3(.014f, cordLen, .014f));
            set[shadeMat].Cylinder(new Vector3(at.x, ceilingY - .02f, at.z), .045f, .02f, 8);
            set[shadeMat].Lathe(at, new[] { new Vector2(radius, 0f), new Vector2(radius * .84f, height * .38f), new Vector2(radius * .22f, height), new Vector2(0f, height) }, 14, false, true);
            set[pendantGlow].Disc(at + Vector3.up * (height * .18f), radius * .78f, 12, Vector3.down);
        }
    }
}
#endif
