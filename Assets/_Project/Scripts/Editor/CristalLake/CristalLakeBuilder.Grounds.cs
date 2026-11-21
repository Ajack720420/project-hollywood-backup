#if UNITY_EDITOR
using System.Collections.Generic;
using ProjectHollywood.Editor.FreakwoodHills;
using UnityEngine;
using L = ProjectHollywood.Gameplay.CristalLakeLayout;
using Box = System.ValueTuple<UnityEngine.Vector3, UnityEngine.Vector3, UnityEngine.Quaternion>;

namespace ProjectHollywood.Editor.CristalLake
{
    // Grounds pass (2026-11-07, user: "keep improving the level"): the VIP clearing becomes an outdoor lounge (a draped log pergola
    // strung with fairy lights over the white couch, a glass coffee table, armchairs, a champagne tower, a brass bar cart, an iron
    // fire bowl with poufs, a roped entrance and its VIP easel); the old camp arch gets fieldstone piers, a framed sign and hanging
    // lanterns; the production base camp gets a craft-services pop-up, a monitor cart for video village, road cases, cable runs
    // to a distro box, and a BASE CAMP A-board.
    public static partial class CristalLakeBuilder
    {
        // ---------------------------------------------------------------- shared props

        /// <summary>A champagne coupe on its foot (the bowl filled when <paramref name="full"/>).</summary>
        static void Coupe(GeoSet set, Vector3 foot, bool full = true)
        {
            var glassy = Mat("CoupeGlass", new Color(.8f, .84f, .82f), .95f, .1f);
            set[glassy].RLathe(foot, new[] { new Vector2(.034f, 0f), new Vector2(.03f, .006f), new Vector2(.006f, .012f), new Vector2(.006f, .1f), new Vector2(.02f, .105f), new Vector2(.055f, .125f), new Vector2(.068f, .15f) }, 10, false);
            if (full) set[Mat("ChampagneGold", new Color(.85f, .7f, .35f), .8f, .6f)].FaceDisc(foot + Vector3.up * .14f, .062f, 10, Vector3.up);
        }

        /// <summary>A caged iron lantern hanging from <paramref name="top"/> (mains bulb unless given a flame).</summary>
        static void HangingLantern(GeoSet set, Vector3 top, Material flame = null)
        {
            set[iron].RLathe(top + Vector3.down * .1f, new[] { new Vector2(.14f, 0f), new Vector2(0f, .1f) }, 4, false, false, false, Mathf.PI * .25f);
            set[iron].RBox(top + Vector3.down * .12f, new Vector3(.2f, .03f, .2f));
            foreach (int sx in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 }) set[iron].RBox(top + new Vector3(sx * .085f, -.3f, sz * .085f), new Vector3(.02f, .36f, .02f));
            set[flame ? flame : glowWarm].RBox(top + Vector3.down * .3f, new Vector3(.11f, .26f, .11f));
            set[iron].RBox(top + Vector3.down * .49f, new Vector3(.2f, .03f, .2f));
        }

        /// <summary>A string of fairy lights sagging from a to b (bulbs on the mains).</summary>
        static void FairyLights(GeoSet set, Vector3 a, Vector3 b, float sag)
        {
            var pts = Sag(a, b, sag, Mathf.Max(4, Mathf.RoundToInt(Vector3.Distance(a, b) / .32f)));
            for (int k = 0; k + 1 < pts.Count; k++)
            {
                Tube(set[iron], pts[k], pts[k + 1], .006f, 3, false);
                if (k > 0) Bulb(set, glowWarm, pts[k], .5f);
            }
        }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v.normalized; }

        // ---------------------------------------------------------------- the VIP clearing

        /// <summary>The lounge round the white couch (at <paramref name="couch"/>, facing yaw <paramref name="yaw"/>).</summary>
        static void VipLounge(GeoSet set, List<Box> boxes, Transform root, Vector3 couch, float yaw, Vector3 chandelier)
        {
            var rot = Quaternion.Euler(0f, yaw, 0f); Vector3 f = rot * Vector3.forward, r = rot * Vector3.right;
            var centre = couch + f * 1.2f;
            // The pergola: four peeled-log posts on stone feet, a frame of beams, rafters, white drapes tied back at each post.
            const float hf = 2.6f, hr = 3f, clear = 2.9f;
            var posts = new List<Vector3>(); float baseY = float.MinValue;
            foreach (int a in new[] { -1, 1 }) foreach (int b in new[] { -1, 1 }) { var p = OnGround(centre + f * (a * hf) + r * (b * hr)); posts.Add(p); baseY = Mathf.Max(baseY, p.y); }
            float beamY = baseY + clear;
            Vector3 Top(int i) => new Vector3(posts[i].x, beamY, posts[i].z);
            foreach (var p in posts)
            {
                set[logEnd].RCylinder(p + Vector3.down * .1f, .11f, beamY - p.y + .1f, 8);
                set[fieldStone].Bevel(p + Vector3.up * .12f, new Vector3(.36f, .3f, .36f), rot, .04f);
                boxes.Add((p + Vector3.up * ((beamY - p.y) * .5f), new Vector3(.3f, beamY - p.y, .3f), rot));
                PoleDrape(set, p, beamY, Flat(p - centre));
            }
            foreach (var (i, j) in new[] { (0, 1), (2, 3) }) { var d = (Top(j) - Top(i)).normalized; Tube(set[logEnd], Top(i) - d * .4f, Top(j) + d * .4f, .1f, 8); }
            foreach (var (i, j) in new[] { (0, 2), (1, 3) }) { var d = (Top(j) - Top(i)).normalized; Tube(set[logEnd], Top(i) - d * .4f + Vector3.up * .18f, Top(j) + d * .4f + Vector3.up * .18f, .09f, 8); }
            float chandelierR = Vector3.Dot(chandelier - centre, r);
            for (int k = -2; k <= 2; k++)
            {
                if (Mathf.Abs(chandelierR - k * hr * .45f) < .95f) continue;   // (the chandelier hangs between the rafters)
                var mid = centre + r * (k * hr * .45f); mid.y = beamY + .33f;
                set[planks].RBox(mid, new Vector3(.07f, .14f, hf * 2f + .7f), rot);
            }
            // Center pergola king-rafter directly supporting the crystal chandelier rod.
            var kingPos = centre + r * chandelierR; kingPos.y = beamY + .33f;
            set[logEnd].RBox(kingPos, new Vector3(.14f, .16f, hf * 2f + .7f), rot);
            Tube(set[brass], chandelier + Vector3.up * .55f, new Vector3(chandelier.x, beamY + .33f, chandelier.z), .016f, 4, false);
            // Fairy lights: corner to corner, round the frame, and out to the big pine and the coat tree.
            FairyLights(set, Top(0), Top(3), .45f); FairyLights(set, Top(1), Top(2), .45f);
            foreach (var (i, j) in new[] { (0, 1), (2, 3), (0, 2), (1, 3) }) FairyLights(set, Top(i) + Vector3.down * .12f, Top(j) + Vector3.down * .12f, .22f);
            foreach (var tree in new[] { new Vector3(-70.3f, 0f, 68.6f), new Vector3(-57.8f, 0f, 70.3f) })
            {
                int near = 0; for (int i = 1; i < 4; i++) if ((posts[i] - tree).sqrMagnitude < (posts[near] - tree).sqrMagnitude) near = i;
                FairyLights(set, Top(near), OnGround(tree, 4.3f), .7f);
            }
            PointLight(root, "VIP pergola fairy lights", new Vector3(centre.x, beamY - .4f, centre.z), new Color(1f, .82f, .58f), 1.3f, 10f);
            // The glass coffee table on the fur rug: a bottle on ice, two coupes, a candle.
            var table = OnGround(couch + f * 1.6f);
            set[brass].RLathe(table, new[] { new Vector2(.24f, 0f), new Vector2(.22f, .03f), new Vector2(.05f, .06f), new Vector2(.04f, .36f), new Vector2(.1f, .39f) }, 12);
            set[glass].RCylinder(table + Vector3.up * .39f, .58f, .025f, 20);
            set[brass].RLathe(table + Vector3.up * .385f, new[] { new Vector2(.6f, 0f), new Vector2(.6f, .035f) }, 20, false);
            set[chrome()].RLathe(table + Vector3.up * .415f + r * .2f, new[] { new Vector2(.08f, 0f), new Vector2(.11f, .2f) }, 10);
            set[Mat("ChampagneGreen", new Color(.06f, .14f, .08f), .9f)].RCylinder(table + Vector3.up * .45f + r * .2f, .038f, .3f, 6);
            Coupe(set, table + Vector3.up * .415f - r * .15f + f * .12f); Coupe(set, table + Vector3.up * .415f - r * .28f - f * .1f);
            set[cream].RCylinder(table + Vector3.up * .415f + f * .25f, .04f, .09f, 8);
            set[lanternGlow].RBox(table + Vector3.up * .52f + f * .25f, new Vector3(.012f, .03f, .012f));
            boxes.Add((table + Vector3.up * .22f, new Vector3(1.2f, .44f, 1.2f), rot));
            // Two white leather armchairs either side of the table.
            foreach (int s in new[] { -1, 1 })
            {
                var chair = OnGround(table + r * (s * 1.95f));
                Sofa(set, boxes, chair, Flat(table - chair), 1.05f, whiteLeather);
            }
            // The champagne tower on a pleated, satin-sashed cocktail table: a 4-3-2-1 pyramid of coupes, a magnum beside it.
            var tower = OnGround(new Vector3(-71.2f, 0f, 60.4f));
            var linen = Mat("TableLinen", new Color(.82f, .8f, .76f), .22f);
            set[linen].RLathe(tower, new[] { new Vector2(.52f, 0f), new Vector2(.42f, .22f), new Vector2(.31f, .46f), new Vector2(.51f, .73f), new Vector2(.53f, .76f), new Vector2(0f, .76f) }, 22);
            for (int fIdx = 0; fIdx < 12; fIdx++)
            {
                float a = fIdx * (Mathf.PI * 2f / 12f); var fd = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Tube(set[linen], tower + fd * .5f + Vector3.up * .74f, tower + fd * .315f + Vector3.up * .46f, .026f, 5, false);
                Tube(set[linen], tower + fd * .315f + Vector3.up * .46f, tower + fd * .53f + Vector3.up * .02f, .032f, 5, false);
            }
            set[gold].RLathe(tower + Vector3.up * .438f, new[] { new Vector2(.35f, 0f), new Vector2(.35f, .055f) }, 24);
            set[blackPaint].RLathe(tower + Vector3.up * .76f, new[] { new Vector2(.54f, 0f), new Vector2(.54f, .022f), new Vector2(0f, .022f) }, 20);
            set[gold].RLathe(tower + Vector3.up * .758f, new[] { new Vector2(.548f, 0f), new Vector2(.548f, .016f) }, 20, false);
            for (int tier = 0; tier < 4; tier++)
            {
                int n = 4 - tier;
                for (int i = 0; i < n; i++)
                    for (int j = 0; j < n; j++)
                        Coupe(set, tower + new Vector3((i - (n - 1) * .5f) * .15f, .782f + tier * .152f, (j - (n - 1) * .5f) * .15f));
            }
            set[Mat("ChampagneGreen", new Color(.06f, .14f, .08f), .9f)].RCylinder(tower + new Vector3(.38f, .78f, .2f), .055f, .42f, 8);
            set[gold].RCylinder(tower + new Vector3(.38f, 1.2f, .2f), .025f, .1f, 6);
            boxes.Add((tower + Vector3.up * .55f, new Vector3(1.15f, 1.1f, 1.15f), Quaternion.identity));
            // The brass bar cart: glass shelves, bottles, a decanter, tumblers, an ice bucket.
            var cart = OnGround(new Vector3(-67.6f, 0f, 67.4f));
            var cr = Quaternion.LookRotation(Flat(centre - cart));
            Vector3 C(float x, float y, float z) => cart + cr * new Vector3(x, y, z);
            foreach (int sx in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 }) set[brass].RCylinder(C(sx * .42f, .06f, sz * .2f), .012f, .86f, 6);
            foreach (float y in new[] { .32f, .78f }) { set[glass].RBox(C(0f, y, 0f), new Vector3(.86f, .015f, .42f), cr); Tube(set[brass], C(-.43f, y + .06f, .21f), C(.43f, y + .06f, .21f), .008f, 4); Tube(set[brass], C(-.43f, y + .06f, -.21f), C(.43f, y + .06f, -.21f), .008f, 4); }
            Tube(set[brass], C(.48f, .8f, -.2f), C(.48f, .8f, .2f), .014f, 6);
            foreach (int sz in new[] { -1, 1 }) { set[blackPaint].FaceDisc(C(-.42f, .07f, sz * .26f), .07f, 10, cr * Vector3.right); set[blackPaint].FaceDisc(C(-.42f, .07f, sz * .26f), .07f, 10, cr * Vector3.left); }
            var bottles = new[] { Mat("Bottles", new Color(.15f, .35f, .2f), .85f), Mat("BottleAmber", new Color(.45f, .2f, .05f), .9f), Mat("ChampagneGreen", new Color(.06f, .14f, .08f), .9f) };
            for (int i = 0; i < 5; i++) { var b = C(-.32f + i * .16f, .79f, .08f * ((i % 2) * 2 - 1)); set[bottles[i % 3]].RCylinder(b, .035f, .24f, 6); set[bottles[i % 3]].RCylinder(b + Vector3.up * .24f, .013f, .09f, 5); }
            set[Mat("Crystal", new Color(1f, .95f, .85f), .95f, 0f, null, null, new Color(2.6f, 2.2f, 1.6f))].RLathe(C(.2f, .335f, 0f), new[] { new Vector2(.07f, 0f), new Vector2(.09f, .1f), new Vector2(.03f, .2f), new Vector2(.04f, .26f) }, 8);
            set[chrome()].RLathe(C(-.2f, .335f, 0f), new[] { new Vector2(.09f, 0f), new Vector2(.12f, .2f) }, 10);
            boxes.Add((cart + Vector3.up * .45f, new Vector3(.95f, .9f, .5f), cr));
            // The iron fire bowl on three legs, logs and embers in it, two white poufs to sit by it.
            var bowl = OnGround(new Vector3(-62.2f, 0f, 68.6f));
            set[iron].RLathe(bowl + Vector3.up * .36f, new[] { new Vector2(.08f, 0f), new Vector2(.45f, .12f), new Vector2(.6f, .3f), new Vector2(.63f, .33f) }, 16, false, true);
            for (int i = 0; i < 3; i++) { float a = i * 120f * Mathf.Deg2Rad; var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)); Tube(set[iron], bowl + d * .3f + Vector3.up * .42f, bowl + d * .55f, .025f, 5); }
            set[Mat("Embers", new Color(1f, .45f, .15f), .2f, 0f, null, null, new Color(3f, 1f, .25f))].RBlob(bowl + Vector3.up * .58f, new Vector3(.42f, .07f, .42f), 3, 7);
            for (int i = 0; i < 3; i++) { float a = (i * 60f + 15f) * Mathf.Deg2Rad; var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)); Tube(set[logBark], bowl + Vector3.up * .62f - d * .38f, bowl + Vector3.up * (.66f + i * .02f) + d * .38f, .06f, 6); }
            boxes.Add((bowl + Vector3.up * .35f, new Vector3(1.3f, .7f, 1.3f), Quaternion.identity));
            OffGrid(PointLight(root, "VIP fire bowl glow", bowl + Vector3.up * 1f, new Color(1f, .5f, .2f), 1.6f, 9f));
            var leatherWelt = Mat("LeatherWelt", new Color(.65f, .62f, .57f), .45f);
            foreach (var at in new[] { new Vector3(-60.8f, 0f, 68.6f), new Vector3(-63.5f, 0f, 69.4f) })
            {
                var pouf = OnGround(at);
                set[blackPaint].RLathe(pouf, new[] { new Vector2(.26f, 0f), new Vector2(.27f, .04f) }, 14);
                set[whiteLeather].RLathe(pouf, new[] { new Vector2(.27f, .04f), new Vector2(.33f, .19f), new Vector2(.3f, .38f), new Vector2(.14f, .42f), new Vector2(0f, .4f) }, 14);
                set[leatherWelt].RLathe(pouf + Vector3.up * .385f, new[] { new Vector2(.304f, -.008f), new Vector2(.304f, .008f) }, 16, false);
                set[leatherWelt].RLathe(pouf + Vector3.up * .045f, new[] { new Vector2(.274f, -.006f), new Vector2(.274f, .006f) }, 16, false);
                for (int rIdx = 0; rIdx < 10; rIdx++)
                {
                    float a = rIdx * (Mathf.PI * 2f / 10f); var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    Tube(set[leatherWelt], pouf + Vector3.up * .402f, pouf + d * .3f + Vector3.up * .382f, .007f, 4, false);
                    Tube(set[leatherWelt], pouf + d * .302f + Vector3.up * .38f, pouf + d * .275f + Vector3.up * .045f, .007f, 4, false);
                }
                set[brass].RLathe(pouf + Vector3.up * .398f, new[] { new Vector2(.022f, 0f), new Vector2(.018f, .016f), new Vector2(0f, .02f) }, 10);
                boxes.Add((pouf + Vector3.up * .21f, new Vector3(.66f, .42f, .66f), Quaternion.identity));
            }
            // The entrance where the carpet comes in: velvet ropes on brass stanchions, the VIP easel beside them.
            var dir = Flat(new Vector3(-40f, 0f, 47f) - L.VipClearing); var across = Vector3.Cross(Vector3.up, dir);
            var gate = OnGround(L.VipClearing + dir * 9.2f);
            foreach (int s in new[] { -1, 1 })
            {
                var a = OnGround(gate + across * (s * 1.5f)); var b = OnGround(gate + across * (s * 3.1f));
                Stanchion(set, a); Stanchion(set, b);
                var sag = Sag(a + Vector3.up * .92f, b + Vector3.up * .92f, .16f, 8);
                for (int k = 0; k + 1 < sag.Count; k++) Tube(set[velvet], sag[k], sag[k + 1], .025f, 5, false);
            }
            var easel = OnGround(gate + across * 4f - dir * .5f);
            var face = Quaternion.LookRotation(-dir); float faceYaw = face.eulerAngles.y;
            foreach (int s in new[] { -1, 1 }) Tube(set[brass], easel + across * (s * .32f) + dir * .12f, easel + Vector3.up * 1.62f + dir * .02f, .014f, 5);
            Tube(set[brass], easel - dir * .45f, easel + Vector3.up * 1.5f, .014f, 5);
            set[blackPaint].RBox(easel + Vector3.up * 1.12f + dir * .07f, new Vector3(.66f, .86f, .025f), face);
            foreach (int s in new[] { -1, 1 }) { set[gold].RBox(easel + Vector3.up * (1.12f + s * .44f) + dir * .085f, new Vector3(.72f, .04f, .03f), face); set[gold].RBox(easel + Vector3.up * 1.12f + across * (s * .34f) + dir * .085f, new Vector3(.04f, .9f, .03f), face); }
            set[brass].RBox(easel + Vector3.up * .67f + dir * .1f, new Vector3(.7f, .03f, .08f), face);
            SignText(root, "VIP", easel + Vector3.up * 1.27f + dir * .09f, faceYaw, .12f, new Color(.95f, .78f, .38f));
            SignText(root, "BY INVITATION\nONLY", easel + Vector3.up * .92f + dir * .09f, faceYaw, .026f, new Color(.9f, .86f, .78f));
            boxes.Add((easel + Vector3.up * .8f, new Vector3(.8f, 1.6f, .55f), face));
        }

        // ---------------------------------------------------------------- the old camp arch

        /// <summary>Fieldstone piers round the arch's posts, a split-log frame round its sign, an iron lantern from each beam end.</summary>
        static void ArchDressing(GeoSet set, List<Box> boxes, Transform root, float z, float half)
        {
            foreach (int s in new[] { -1, 1 })
            {
                var foot = new Vector3(s * half, Height(s * half, z), z);
                set[fieldStone].Bevel(foot + Vector3.up * .45f, new Vector3(1f, 1.1f, 1f), Quaternion.identity, .08f);
                set[fieldStone].Bevel(foot + Vector3.up * 1.03f, new Vector3(1.12f, .1f, 1.12f), Quaternion.identity, .03f);
                boxes.Add((foot + Vector3.up * .5f, new Vector3(1f, 1.1f, 1f), Quaternion.identity));
                var hook = new Vector3(s * (half + .4f), 5.25f, z);
                Tube(set[iron], hook, hook + Vector3.down * .4f, .01f, 4, false);
                HangingLantern(set, hook + Vector3.down * .4f);
                PointLight(root, "Arch lantern light", hook + Vector3.down * .7f, new Color(1f, .78f, .46f), .85f, 7.5f);
            }
            float w = half * 1.7f;
            foreach (int s in new[] { -1, 1 })
            {
                Tube(set[logBark], new Vector3(-w * .5f - .08f, 4.5f + s * .6f, z), new Vector3(w * .5f + .08f, 4.5f + s * .6f, z), .065f, 8, false);
                foreach (int e in new[] { -1, 1 }) EndGrain(set, new Vector3(e * (w * .5f + .08f), 4.5f + s * .6f, z), .065f, 8, new Vector3(e, 0f, 0f));
                Tube(set[bark], new Vector3(s * (w * .5f + .04f), 3.88f, z), new Vector3(s * (w * .5f + .04f), 5.12f, z), .065f, 8);
            }
        }

        // ---------------------------------------------------------------- the production base camp

        static void ProductionDressing(GeoSet set, List<Box> boxes, Transform root)
        {
            // Craft services: a white pop-up over the table, an urn, cups, pastry boxes.
            var craft = new Vector3(45f, 0f, 76f);
            const float ch = 2.3f, cp = 2.85f, cw = 1.5f;
            var canopy = Mat("PopUpCanopy", new Color(.82f, .82f, .8f), .2f);
            var corners = new List<Vector3>();
            foreach (int sx in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 })
            {
                var leg = OnGround(craft + new Vector3(sx * cw, 0f, sz * cw)); corners.Add(new Vector3(leg.x, ch, leg.z));
                set[steel].RCylinder(leg, .025f, ch - leg.y, 6);
                set[steel].RBox(leg + Vector3.up * .01f, new Vector3(.16f, .02f, .16f));
                boxes.Add((leg + Vector3.up * ((ch - leg.y) * .5f), new Vector3(.12f, ch - leg.y, .12f), Quaternion.identity));
            }
            var peak = new Vector3(craft.x, cp, craft.z);
            foreach (var (i, j) in new[] { (0, 1), (1, 3), (3, 2), (2, 0) })
            {
                var n = Vector3.Cross(corners[j] - corners[i], peak - corners[i]).normalized; if (n.y < 0f) n = -n;
                set[canopy].Tri(corners[i], corners[j], peak, n); set[canopy].Tri(corners[i], corners[j], peak, -n);
                var outward = Flat((corners[i] + corners[j]) * .5f - peak);
                set[canopy].Quad(corners[i], corners[j], corners[j] + Vector3.down * .22f, corners[i] + Vector3.down * .22f, outward);
                set[canopy].Quad(corners[i], corners[j], corners[j] + Vector3.down * .22f, corners[i] + Vector3.down * .22f, -outward);
                Tube(set[steel], corners[i] + Vector3.down * .25f, corners[j] + Vector3.down * .25f, .015f, 4);
            }
            Bulb(set, glowWarm, peak + Vector3.down * .45f);
            PointLight(root, "Craft canopy light", peak + Vector3.down * .62f, new Color(1f, .86f, .62f), .85f, 6.5f);
            var top = OnGround(craft, .78f);
            set[steel].RLathe(top + Vector3.forward * .55f, new[] { new Vector2(.14f, 0f), new Vector2(.14f, .42f), new Vector2(.06f, .48f), new Vector2(.03f, .52f) }, 12);
            set[blackPaint].RBox(top + Vector3.forward * .55f + new Vector3(-.14f, .1f, 0f), new Vector3(.06f, .03f, .03f));
            for (int i = 0; i < 4; i++) set[whitePaint].RLathe(top + new Vector3(.05f, i * .095f, .15f), new[] { new Vector2(.035f, 0f), new Vector2(.045f, .1f) }, 8, false, true);
            var card = Mat("Cardboard", new Color(.55f, .42f, .27f), .15f);
            set[card].RBox(top + new Vector3(0f, .05f, -.35f), new Vector3(.38f, .1f, .38f)); set[card].RBox(top + new Vector3(0f, .15f, -.4f), new Vector3(.38f, .1f, .38f), 8f);
            // Video village: a monitor cart facing the director's chairs.
            var cart = OnGround(new Vector3(39.6f, 0f, 77.6f));
            var mr = Quaternion.LookRotation(Flat(new Vector3(37.2f, 0f, 77.2f) - cart));
            Vector3 M(float x, float y, float z) => cart + mr * new Vector3(x, y, z);
            foreach (int sx in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 }) { set[steel].RCylinder(M(sx * .48f, .08f, sz * .26f), .016f, .82f, 6); set[blackPaint].FaceDisc(M(sx * .48f, .05f, sz * .26f), .05f, 8, mr * Vector3.right); }
            foreach (float y in new[] { .3f, .9f }) set[steel].RBox(M(0f, y, 0f), new Vector3(1.02f, .03f, .58f), mr);
            set[blackPaint].Bevel(M(0f, .55f, .02f), new Vector3(.5f, .4f, .4f), mr, .02f);
            var darkScreen = Mat("DarkScreen", new Color(.035f, .04f, .05f), .68f, .1f);
            var hudBlue = Mat("GlowBlue", new Color(.25f, .6f, 1f), .4f, 0f, null, null, new Color(.6f, 1.4f, 2.8f));
            foreach (int sx in new[] { -1, 1 })
            {
                set[blackPaint].Bevel(M(sx * .25f, 1.18f, 0f), new Vector3(.48f, .32f, .05f), mr, .015f);
                set[darkScreen].RBox(M(sx * .25f, 1.18f, .026f), new Vector3(.43f, .26f, .005f), mr);
                set[hudBlue].RBox(M(sx * .25f - .09f, 1.24f, .029f), new Vector3(.18f, .09f, .004f), mr);
                set[glowWarm].RBox(M(sx * .25f + .1f, 1.13f, .029f), new Vector3(.17f, .08f, .004f), mr);
                set[glowRed].RBox(M(sx * .25f + .17f, 1.32f, .015f), new Vector3(.04f, .02f, .02f), mr);
                set[blackPaint].RBox(M(sx * .25f, .97f, -.03f), new Vector3(.06f, .12f, .06f), mr);
            }
            set[iron].RBox(M(0f, 1.4f, -.05f), new Vector3(1.1f, .02f, .35f), mr);
            boxes.Add((cart + Vector3.up * .7f, new Vector3(1.05f, 1.4f, .62f), mr));
            // Road cases by the talent trailer: black ply, aluminium edges, a stencilled name.
            foreach (var (at, h, yaw) in new[] { (new Vector3(24.6f, 0f, 80.6f), 0f, 4f), (new Vector3(24.6f, 0f, 80.6f), .72f, -3f), (new Vector3(24.8f, 0f, 81.95f), 0f, 92f) })
            {
                var c = OnGround(at, h); var q = Quaternion.Euler(0f, yaw, 0f);
                set[blackPaint].RBox(c + Vector3.up * .36f, new Vector3(1.2f, .7f, .62f), q);
                foreach (int sy in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 }) set[steel].RBox(c + q * new Vector3(0f, .36f + sy * .34f, sz * .3f), new Vector3(1.22f, .035f, .035f), q);
                foreach (int sx in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 }) set[steel].RBox(c + q * new Vector3(sx * .6f, .36f, sz * .3f), new Vector3(.035f, .72f, .035f), q);
                foreach (int sx in new[] { -1, 1 }) set[steel].RBox(c + q * new Vector3(sx * .3f, .5f, -.315f), new Vector3(.1f, .06f, .02f), q);
                if (h == 0f) boxes.Add((c + Vector3.up * (yaw > 45f ? .36f : .72f), new Vector3(1.22f, yaw > 45f ? .72f : 1.44f, .64f), q));
            }
            SignText(root, "MTB  CAM", OnGround(new Vector3(24.6f, 0f, 80.6f), .5f) + Quaternion.Euler(0f, 4f, 0f) * new Vector3(0f, 0f, -.32f), 4f, .03f, new Color(.85f, .85f, .82f));
            // The distro box and its cables to the cart, the talent trailer and the craft-services pop-up.
            var distro = OnGround(new Vector3(31.8f, 0f, 79.3f));   // (clear of the landmark phone spot at 35, 78)
            set[Mat("GeneratorYellow", new Color(.75f, .55f, .1f), .45f, .2f)].Bevel(distro + Vector3.up * .3f, new Vector3(.5f, .6f, .32f), Quaternion.identity, .03f);
            set[blackPaint].RBox(distro + new Vector3(0f, .42f, -.17f), new Vector3(.36f, .2f, .02f));
            boxes.Add((distro + Vector3.up * .3f, new Vector3(.52f, .6f, .34f), Quaternion.identity));
            var cable = Mat("Cable", new Color(.02f, .02f, .02f), .3f);
            int seed = 0;
            foreach (var to in new[] { cart, new Vector3(33f, 0f, 81f), new Vector3(43.5f, 0f, 77.5f), new Vector3(37f, 0f, 66.8f) })
            {
                var from = distro + Vector3.down * .0f; var d = to - from; d.y = 0f; float len = d.magnitude; var side = Vector3.Cross(Vector3.up, d.normalized);
                Vector3 prev = OnGround(from, .02f); seed++;
                for (float u = .6f; u <= len; u += .6f)
                {
                    float t = u / len; var p = OnGround(from + d * t + side * (Mathf.Sin(t * 9f + seed) * .25f * Mathf.Sin(t * Mathf.PI)), .02f);
                    Tube(set[cable], prev, p, .014f, 4, false); prev = p;
                }
            }
            // The BASE CAMP A-board at the edge of the village, facing the drive.
            var board = OnGround(new Vector3(24.2f, 0f, 67.6f));
            var aboard = Mat("ABoardWhite", new Color(.85f, .84f, .8f), .3f);
            foreach (int s in new[] { -1, 1 })
            {
                var q = Quaternion.Euler(0f, 0f, s * 12f);
                set[aboard].RBox(board + new Vector3(s * .1f, .44f, 0f), new Vector3(.03f, .9f, .62f), q);
            }
            SignText(root, "BASE CAMP", board + new Vector3(-.081f, .62f, 0f), 90f, .035f, new Color(.08f, .08f, .08f), 12f);
            SignText(root, "MAKING THE BRAND\nCLOSED SET  ·  NO PHONES", board + new Vector3(-.137f, .35f, 0f), 90f, .016f, new Color(.6f, .05f, .05f), 12f);
            boxes.Add((board + Vector3.up * .45f, new Vector3(.45f, .9f, .66f), Quaternion.identity));
        }
    }
}
#endif
