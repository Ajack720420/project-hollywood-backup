#if UNITY_EDITOR
using System.Collections.Generic;
using ProjectHollywood.Editor.FreakwoodHills;
using ProjectHollywood.Gameplay;
using UnityEngine;
using UnityEngine.Rendering;
using L = ProjectHollywood.Gameplay.CristalLakeLayout;
using Box = System.ValueTuple<UnityEngine.Vector3, UnityEngine.Vector3, UnityEngine.Quaternion>;

namespace ProjectHollywood.Editor.CristalLake
{
    // The loop trail round the lake: log posts on its outer edge carrying strings of bulbs (one stretch dead and dark, past the
    // generator side), a few real lamps among them; the wet red carpet laid along it west of the party with a velvet rope across
    // the trail (guests vault it, Diddy goes round) and a carpet that turns off into the trees and just stops; platinum and gold
    // plaques hung on chains from the trailside pines; the reality show's cameras strapped to trunks, red lights on; the bloody
    // axe in a stump beside the champagne flutes; signposts; benches looking out over the water.
    public static partial class CristalLakeBuilder
    {
        static Vector3 TrailNormal(float degrees)
        {
            float a = degrees * Mathf.Deg2Rad; var p = L.Trail(degrees);
            return new Vector3(p.x / (L.TrailA * L.TrailA), 0, p.z / (L.TrailB * L.TrailB)).normalized;
        }
        static Vector3 TrailTangent(float degrees)
        {
            float a = degrees * Mathf.Deg2Rad;
            return new Vector3(-L.TrailA * Mathf.Sin(a), 0, L.TrailB * Mathf.Cos(a)).normalized;
        }
        static Vector3 OnGround(Vector3 p, float above = 0f) => new Vector3(p.x, Height(p.x, p.z) + above, p.z);
        static bool InDead(float deg) { deg = Mathf.Repeat(deg, 360f); return deg >= L.DeadLightsFrom && deg <= L.DeadLightsTo; }

        static void Trail()
        {
            var set = new GeoSet(2f); var boxes = new List<Box>();
            var lamps = Group(trailRoot, "Trail lamps");
            // ---- the posts and their strings of bulbs
            const int posts = 44;
            var tops = new List<(Vector3 top, float deg, bool skip)>();
            for (int i = 0; i < posts; i++)
            {
                float deg = i * 360f / posts + 3f;
                var foot = L.Trail(deg) + TrailNormal(deg) * (L.TrailHalf + .7f);
                bool skip = !IsClear(foot, .6f) || L.PartyLawn.Contains(foot, -1f) || L.CreekDistance(foot) < L.CreekHalf + 1.5f;
                foot = OnGround(foot, -.1f);
                var top = foot + Vector3.up * 3f;
                tops.Add((top + TrailNormal(deg) * -.45f, deg, skip));
                if (skip) continue;
                set[logEnd].RCylinder(foot, .11f, 3.05f, 7);
                Tube(set[logEnd], foot + Vector3.up * 2.95f, top + TrailNormal(deg) * -.5f, .05f, 5);
                boxes.Add((foot + Vector3.up * 1.5f, new Vector3(.26f, 3f, .26f), Quaternion.identity));
                KeepClear(foot, 2.3f);
                // Also keep pine crowns clear of the wire span towards the next post.
                float midDeg = (i + .5f) * 360f / posts + 3f;
                KeepClear(L.Trail(midDeg) + TrailNormal(midDeg) * (L.TrailHalf + .4f), 2.1f);
                if (i % 2 == 0 && !InDead(deg)) PointLight(lamps, "Trail lamp " + i + " porch practical", top + TrailNormal(deg) * -.5f + Vector3.down * .3f, new Color(1f, .78f, .5f), 1.3f, 10f);
            }
            var wire = Mat("Wire", new Color(.02f, .02f, .02f), .3f);
            for (int i = 0; i < tops.Count; i++)
            {
                var a = tops[i]; var b = tops[(i + 1) % tops.Count];
                if (a.skip || b.skip) continue;
                var pts = Sag(a.top, b.top, .5f, 12);
                for (int k = 0; k + 1 < pts.Count; k++) Tube(set[wire], pts[k], pts[k + 1], .008f, 3, false);
                bool dead = InDead(a.deg) || InDead(b.deg);
                var bulbs = Sag(a.top + Vector3.down * .08f, b.top + Vector3.down * .08f, .5f, 12);
                for (int k = 1; k < bulbs.Count - 1; k++) Bulb(set, dead || (k * 7 + i) % 23 == 0 ? glowDead : glowWarm, bulbs[k] + Vector3.up * .04f);
            }
            // ---- the red carpet along the trail, west of the lawn
            var carpet = new Geo(1.6f);
            for (float d = L.CarpetFrom; d < L.CarpetTo; d += 1f)
            {
                Vector3 P(float deg, float s) => OnGround(L.Trail(deg) + TrailNormal(deg) * s, .035f);
                carpet.Quad(P(d, -.8f), P(d + 1f, -.8f), P(d + 1f, .8f), P(d, .8f), Vector3.up);
                foreach (float s in new[] { -.8f, .8f }) carpet.Quad(P(d, s), P(d + 1f, s), P(d + 1f, s) + Vector3.down * .05f, P(d, s) + Vector3.down * .05f, TrailNormal(d) * Mathf.Sign(s));
            }
            // ... and its branch into the woods that simply stops short of the clearing.
            var vipRoad = L.Roads[5];
            var along = (vipRoad.b - vipRoad.a); float roadLen = along.magnitude; along /= roadLen;
            var across = Vector3.Cross(Vector3.up, along);
            for (float u = 0f; u < roadLen * .62f; u += 1f)
            {
                Vector3 Q(float uu, float s) => OnGround(vipRoad.a + along * uu + across * s, .035f);
                carpet.Quad(Q(u, -.65f), Q(u + 1f, -.65f), Q(u + 1f, .65f), Q(u, .65f), Vector3.up);
                foreach (float s in new[] { -.65f, .65f }) carpet.Quad(Q(u, s), Q(u + 1f, s), Q(u + 1f, s) + Vector3.down * .05f, Q(u, s) + Vector3.down * .05f, across * Mathf.Sign(s));
            }
            set.parts[redCarpet] = carpet;
            // Brass stanchions along the carpet's edges with velvet rope swagged between them (dressing; no collision).
            for (float d = L.CarpetFrom + 2f; d < L.CarpetTo - 1f; d += 3f)
                foreach (int s in new[] { -1, 1 })
                {
                    var foot = OnGround(L.Trail(d) + TrailNormal(d) * (s * 1.05f));
                    var next = OnGround(L.Trail(d + 3f) + TrailNormal(d + 3f) * (s * 1.05f));
                    Stanchion(set, foot);
                    if (d + 3f < L.CarpetTo - 1f) { var sag = Sag(foot + Vector3.up * .92f, next + Vector3.up * .92f, .18f, 8); for (int k = 0; k + 1 < sag.Count; k++) Tube(set[velvet], sag[k], sag[k + 1], .025f, 5, false); }
                }
            // The velvet rope across the trail at the carpet's west end: guests vault it, Diddy has to go round.
            {
                float d = L.CarpetTo + 1.5f;
                var c = OnGround(L.Trail(d)); var n = TrailNormal(d);
                var e0 = c - n * (L.TrailHalf + .2f); var e1 = c + n * (L.TrailHalf + .2f);
                Stanchion(set, OnGround(e0)); Stanchion(set, OnGround(e1));
                var sag = Sag(OnGround(e0, .92f), OnGround(e1, .92f), .2f, 10);
                for (int k = 0; k + 1 < sag.Count; k++) Tube(set[velvet], sag[k], sag[k + 1], .03f, 5, false);
                float yaw = Quaternion.LookRotation(TrailTangent(d)).eulerAngles.y;
                Vault("Velvet rope", c + Vector3.up * .5f, yaw, new Vector3((L.TrailHalf + .2f) * 2f, 1f, .3f), velvet);
                KeepClear(e0, 2.6f); KeepClear(e1, 2.6f);
                var sign = OnGround(e1 + TrailTangent(d) * 1.2f);
                set[signBoard].RBox(sign + Vector3.up * 1.3f, new Vector3(.9f, .5f, .05f), Quaternion.LookRotation(-TrailTangent(d)));
                set[brass].RCylinder(sign, .025f, 1.1f, 5);
                SignText(trailRoot, "VIP ONLY\nPAST THIS POINT", sign + Vector3.up * 1.3f - TrailTangent(d) * .03f, Quaternion.LookRotation(TrailTangent(d)).eulerAngles.y + 180f, .025f, new Color(.95f, .82f, .5f));
            }
            // ---- plaques on chains from the trailside pines, and the show's cameras strapped to trunks
            int plaque = 0, camera = 0;
            for (float d = 12f; d < 372f; d += 23.5f)
            {
                float deg = Mathf.Repeat(d, 360f);
                if (deg > 62f && deg < 118f) continue;   // the party lawn
                var foot = L.Trail(deg) + TrailNormal(deg) * (L.TrailHalf + 4.1f);
                if (!IsClear(foot, 1.2f) || L.CreekDistance(foot) < L.CreekHalf + 3f) continue;
                foot = OnGround(foot, -.1f);
                Pine(set, foot, Rand(14f, 18f), Rand(3.2f, 4f), .34f, 1000 + plaque);
                boxes.Add((foot + Vector3.up * 1.5f, new Vector3(.7f, 3f, .7f), Quaternion.identity));
                KeepClear(foot, 2.2f); treeCount++;
                var toTrail = -TrailNormal(deg);
                var armOrigin = foot + Vector3.up * 3.4f + toTrail * .2f;
                var armDir = (toTrail * 2.0f + Vector3.up * .22f).normalized;
                var armEnd = foot + Vector3.up * 3.62f + toTrail * 2.2f;
                AxisLathe(set[bark], armOrigin, armDir, new[] { new Vector2(.085f, 0f), new Vector2(.065f, .7f), new Vector2(.048f, 1.55f), new Vector2(.038f, 2.02f) }, 7);
                set[iron].RLathe(armEnd + Vector3.down * .03f, new[] { new Vector2(.046f, 0f), new Vector2(.046f, .06f) }, 8);
                if (plaque % 3 != 2)
                {
                    float size = plaque == 4 ? .62f : .42f;
                    var hang = armEnd + Vector3.down * (1.25f + plaque % 2 * .3f);
                    var bail = hang + Vector3.up * (size * .56f);
                    set[brass].RLathe(bail, new[] { new Vector2(.035f, -.01f), new Vector2(.035f, .02f) }, 8);
                    for (int k = 0; k < 6; k++)
                    {
                        var lp = Vector3.Lerp(armEnd + Vector3.down * .03f, bail + Vector3.up * .02f, (k + .5f) / 6f);
                        set[iron].RBox(lp, new Vector3(.018f, .11f, .038f), Quaternion.Euler(0, k * 90f, 0));
                    }
                    SawPlaque(set, hang, Quaternion.LookRotation(Vector3.Cross(Vector3.up, toTrail)) * Quaternion.Euler(0, 90f, 0), size, plaque % 2 == 0);
                }
                else
                {
                    var r = Quaternion.LookRotation(toTrail);
                    var cam = foot + Vector3.up * 3f + toTrail * .38f;
                    Tube(set[blackPaint], cam - Vector3.up * .08f + r * Vector3.right * .4f, cam - Vector3.up * .08f - r * Vector3.right * .4f, .02f, 4);
                    set[blackPaint].Bevel(cam, new Vector3(.2f, .2f, .34f), r * Quaternion.Euler(14f, 0, 0), .02f);
                    set[glowScreen].RBox(cam + r * new Vector3(0, -.02f, .18f), new Vector3(.1f, .1f, .01f), r * Quaternion.Euler(14f, 0, 0));
                    set[glowRed].RBox(cam + r * new Vector3(.07f, .11f, .12f), Vector3.one * .035f, r);
                    camera++;
                }
                plaque++;
            }
            // ---- the bloody axe in a stump beside the champagne flutes
            {
                float deg = 58f;
                var p = OnGround(L.Trail(deg) + TrailNormal(deg) * (L.TrailHalf + 1.4f));
                ChoppingStump(set, p, .42f, .33f, .5f, bark, 17);
                boxes.Add((p + Vector3.up * .25f, new Vector3(.8f, .5f, .8f), Quaternion.identity));
                var blood = Mat("Blood", new Color(.22f, .01f, .02f), .7f);
                var tilt = Quaternion.LookRotation(TrailTangent(deg)) * Quaternion.Euler(-25f, 0, 0);
                var head = p + Vector3.up * .55f;
                ChoppingAxe(set, head + tilt * Vector3.up * .02f, tilt, .85f, true);
                set[blood].FaceDisc(p + Vector3.up * .5008f + TrailTangent(deg) * .12f, .1f, 8, Vector3.up);
                for (int k = 0; k < 4; k++) Flute(set, p + Vector3.up * .5f + Quaternion.Euler(0, k * 80f, 0) * Vector3.forward * .22f);
                KeepClear(p, 1.4f);
            }
            // ---- the cheesecake on a stump (somebody had to)
            {
                var p = OnGround(new Vector3(58f, 0f, 64f));
                ChoppingStump(set, p, .34f, .3f, .45f, bark, 23);
                boxes.Add((p + Vector3.up * .22f, new Vector3(.65f, .45f, .65f), Quaternion.identity));
                set[Mat("Cheesecake", new Color(.95f, .88f, .7f), .3f)].RLathe(p + Vector3.up * .45f, new[] { new Vector2(.14f, 0), new Vector2(.14f, .07f) }, 12);
                set[Mat("Strawberry", new Color(.6f, .05f, .08f), .6f)].FaceDisc(p + Vector3.up * .521f, .13f, 12, Vector3.up);
                set[cream].FaceDisc(p + Vector3.up * .452f, .2f, 12, Vector3.up);
                KeepClear(p, 1.2f);
            }
            // ---- signposts where the roads leave the trail, benches looking at the water
            foreach (var (deg, text) in new[] { (100f, "LODGE"), (5f, "CABINS  ·  SERVICE GATE"), (270f, "BOATHOUSE  ·  DOCK"), (186f, "FIRE TOWER  ·  FIRE ROAD"), (234f, "GENERATOR"), (132f, "VIP"), (250f, "RANGER STATION  ·  BOAT LAUNCH") })
            {
                var p = OnGround(L.Trail(deg) + TrailNormal(deg) * (L.TrailHalf + .5f));
                if (!IsClear(p, .3f)) p = OnGround(L.Trail(deg) - TrailNormal(deg) * (L.TrailHalf + .5f));
                set[logEnd].RCylinder(p, .07f, 2.15f, 8);
                set[logEnd].RLathe(p + Vector3.up * 2.12f, new[] { new Vector2(.1f, 0f), new Vector2(.08f, .05f), new Vector2(0f, .07f) }, 8);
                var yaw = Quaternion.LookRotation(TrailTangent(deg)).eulerAngles.y;
                var boardRot = Quaternion.Euler(0, yaw + 90f, 0);
                var boardDir = boardRot * Vector3.forward;
                float boardLen = Mathf.Clamp(.66f + text.Length * .045f, .86f, 2.02f);
                var off = boardDir * (boardLen * .5f + .06f);
                var boardMid = p + off + Vector3.up * 1.82f;
                set[signBoard].RBox(boardMid, new Vector3(.05f, .3f, boardLen), boardRot);
                foreach (int sy in new[] { -1, 1 }) set[brass].RBox(boardMid + Vector3.up * (sy * .152f), new Vector3(.058f, .022f, boardLen + .02f), boardRot);
                foreach (int sz in new[] { -1, 1 }) set[brass].RBox(boardMid + boardDir * (sz * boardLen * .5f), new Vector3(.058f, .32f, .022f), boardRot);
                foreach (int sy in new[] { -1, 1 }) set[iron].RBox(p + boardDir * .06f + Vector3.up * (1.82f + sy * .09f), new Vector3(.08f, .03f, .16f), boardRot);
                SignText(trailRoot, text, boardMid + Quaternion.Euler(0, yaw, 0) * Vector3.forward * .035f, yaw + 180f, .0235f, new Color(.94f, .87f, .68f));
                SignText(trailRoot, text, boardMid - Quaternion.Euler(0, yaw, 0) * Vector3.forward * .035f, yaw, .0235f, new Color(.94f, .87f, .68f));
                boxes.Add((p + Vector3.up * 1f, new Vector3(.18f, 2f, .18f), Quaternion.identity));
                KeepClear(p, .8f);
            }
            foreach (float deg in new[] { 30f, 150f, 205f, 320f })
            {
                var p = TrailBenchFoot(deg);
                var face = -TrailNormal(deg);
                var rotation = Quaternion.LookRotation(face);
                TrailBenchGeometry(set[TrailBenchWood()], p, rotation);
            }
            var yard = new[] { 20f, 160f, 215f, 300f, 340f };
            foreach (float deg in yard) YardMarker(L.Trail(deg) - TrailNormal(deg) * (L.TrailHalf + 3.2f));
            foreach (var go in Emit(set, trailRoot, "Loop trail"))
                if (go.name == "Loop trail - BenchSlats")
                    go.AddComponent<MeshCollider>().sharedMesh = go.GetComponent<MeshFilter>().sharedMesh;
            Colliders(trailRoot, "Loop trail", boxes);
            log.Add($"trail: {plaque} trailside pines, {camera} tree cameras");
        }

        static void Stanchion(GeoSet set, Vector3 foot)
        {
            set[brass].RLathe(foot, new[] { new Vector2(.16f, 0), new Vector2(.16f, .03f), new Vector2(.03f, .06f), new Vector2(.025f, .9f), new Vector2(.05f, .93f), new Vector2(.04f, .98f) }, 10);
        }

        /// <summary>A record plaque hung on a chain: a shadowbox-framed notched saw-blade disc with center vinyl label and lower brass nameplate.</summary>
        static void SawPlaque(GeoSet set, Vector3 centre, Quaternion facing, float size, bool platinumDisc)
        {
            var right = facing * Vector3.right; var up = facing * Vector3.up; var outward = facing * Vector3.forward;
            var discMat = platinumDisc ? platinum : gold;
            var labelMat = Mat("SawLabel", new Color(.48f, .06f, .07f), .35f);
            // Shadowbox backing frame behind both faces + brass corner bezel pins so it reads cleanly in moonlight.
            set[blackPaint].Bevel(centre - up * (size * .07f), new Vector3(size * 1.18f, size * 1.32f, .022f), facing, .012f);
            foreach (int sx in new[] { -1, 1 })
                foreach (int sy in new[] { -1, 1 })
                    set[brass].RBox(centre + right * (sx * size * .52f) + up * (sy * size * .56f - size * .07f), new Vector3(.022f, .022f, .032f), facing);
            var g = set[discMat];
            const int teeth = 18;
            for (int i = 0; i < teeth; i++)
            {
                float a0 = i / (float)teeth * Mathf.PI * 2f, a1 = (i + .55f) / teeth * Mathf.PI * 2f, a2 = (i + 1f) / teeth * Mathf.PI * 2f;
                Vector3 R(float a, float r) => centre + (right * Mathf.Cos(a) + up * Mathf.Sin(a)) * r;
                foreach (var n in new[] { outward, -outward })
                {
                    var off = n * .018f;
                    g.Tri(centre + off, R(a0, size * .44f) + off, R(a1, size * .5f) + off, n);
                    g.Tri(centre + off, R(a1, size * .5f) + off, R(a2, size * .44f) + off, n);
                }
            }
            foreach (var n in new[] { outward, -outward })
            {
                set[labelMat].FaceDisc(centre + n * .022f, size * .14f, 14, n);
                set[brass].FaceDisc(centre + n * .024f, size * .024f, 8, n);
            }
            // Lower engraved brass nameplate cleanly below the disc.
            set[brass].RBox(centre - up * (size * .59f), new Vector3(size * .54f, size * .11f, .034f), facing);
            set[cream].RBox(centre - up * (size * .59f), new Vector3(size * .46f, size * .065f, .038f), facing);
        }
    }
}
#endif
