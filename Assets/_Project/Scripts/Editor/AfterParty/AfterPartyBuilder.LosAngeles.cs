#if UNITY_EDITOR
using ProjectHollywood.Editor.Expansion;
using UnityEngine;
using L = ProjectHollywood.Gameplay.AfterPartyLayout;

namespace ProjectHollywood.Editor.AfterParty
{
    // The LA finish on top of the California restyle: the things that say "Los Angeles at night" at a glance. A lit
    // FREAKWOOD sign on the hills north of the fence (with the hills themselves in the sky: CaliforniaSky), uplit palms
    // along the streets, a pair of satirical billboards, green street-name blades and a stop sign at the T, the taco
    // truck's menu, and the party villa's pool dressed for a pool party. Nothing here changes the play space: every
    // collider is a thin pole placed where a check finds room.
    public static partial class AfterPartyBuilder
    {
        /// <summary>The FREAKWOOD sign: centred on the north gate road (the woods leave it a clear corridor) past the fence.</summary>
        const float SignX = 4f, SignZ = 100f;

        static void LosAngelesFinish()
        {
            var root = Group(outdoorRoot, "Los Angeles finish");
            FreakwoodSign(root);
            Billboard(root, new Vector3(-10.5f, 0, 12.6f), 0f, "BABY OIL OUTLET", "BUY 1,000 BOTTLES · GET 1,000 FREE",
                "WHOLESALE  ·  CASH ONLY  ·  OPEN ALL NIGHT", new Color(.95f, .32f, .62f), new Color(2.2f, .55f, 1.3f), Color.white);
            Billboard(root, new Vector3(61.8f, 0, 14f), 90f, "INDICTED?", "DEWEY, CHEATEM & HOWE",
                "1-800-NOT-GUILTY  ·  WE SPEAK FEDERAL", new Color(.98f, .8f, .12f), new Color(1.6f, 1.2f, .15f), new Color(.05f, .04f, .03f));
            CornerSigns(root, new Vector3(L.FreakHalfWidth + .9f, .11f, -L.AveHalfWidth - .95f));
        }

        // ---------------------------------------------------------------- the hills sign

        // Nine free-standing letters on the slope past the north fence, a little uneven like the real thing. The world
        // sign shader takes no fog, so they stay lit through the mist that swallows everything else out there; they sit
        // inside the night camera's 120 m draw distance from the party lot and the Ave, and low enough to read under the
        // woods' palm canopies through the gate road's gap.
        static void FreakwoodSign(Transform parent)
        {
            var sign = Group(parent, "FREAKWOOD sign");
            const string word = "FREAKWOOD"; const float height = 4.4f, pitch = 5.1f;
            for (int i = 0; i < word.Length; i++)
            {
                float x = SignX + (i - (word.Length - 1) * .5f) * pitch;
                float y = 12.4f + Mathf.Sin(i * 1.7f) * .35f + i * .12f;
                var letter = SignText(sign, word[i].ToString(), Vector3.zero, 0, .5f, new Color(1f, .96f, .88f));
                // The signs' shared font size (a bigger or bold size adds glyphs to the font atlas mid-build and garbled
                // some); legacy-font capitals stand about 0.0716 x fontSize x characterSize tall.
                letter.anchor = TextAnchor.LowerCenter;
                letter.characterSize = height / (.0716f * letter.fontSize);
                letter.transform.SetPositionAndRotation(new Vector3(x, y, SignZ + Mathf.Abs(i - 4) * .4f), Quaternion.Euler(0, Rand(-4f, 4f), 0));
                letter.gameObject.name = "Hills letter " + word[i];
            }
            log.Add($"FREAKWOOD sign at z {SignZ} across x {SignX - 4 * pitch:0}..{SignX + 4 * pitch:0}");
        }

        /// <summary>Trees past the fence that would stand in front of the hills sign.</summary>
        static bool InSignView(float x, float z) => z > L.Fence + 2f && Mathf.Abs(x - SignX) < 34f;

        // ---------------------------------------------------------------- uplit palms

        /// <summary>A ground spot at a palm's foot, aimed up its trunk (LA's palm-lined streets at night).</summary>
        static void PalmUplight(Transform parent, GameObject palm, Vector3 side)
        {
            if (!palm) return;
            var trunk = palm.transform.position;
            var at = new Vector3(trunk.x, trunk.y + .03f, trunk.z) + side.normalized * .7f;
            Block(parent, "Palm uplight fixture", at + Vector3.up * .05f, new Vector3(.16f, .1f, .16f), black, false, 1f, 0, false);
            var light = ExpansionKit.Light(night, "Palm uplight", Vector3.zero, new Color(1f, .86f, .66f), 14f, 13f, LightType.Spot, false, 30f);
            light.transform.position = at + Vector3.up * .12f;
            light.transform.rotation = Quaternion.LookRotation(trunk + Vector3.up * 7f - light.transform.position);
        }

        // ---------------------------------------------------------------- billboards

        // A monopole billboard: the face on its local -z side, self-lit, with a catwalk and three lamp arms, and a soft
        // coloured spill on the street below.
        static void Billboard(Transform parent, Vector3 pole, float yaw, string headline, string line, string small, Color face, Color glowColour, Color ink)
        {
            Physics.SyncTransforms();
            if (Physics.CheckCapsule(pole + Vector3.up * .6f, pole + Vector3.up * 3f, .45f, ~0, QueryTriggerInteraction.Ignore))
            { log.Add("WARN billboard pole blocked at " + pole); return; }
            var g = Group(parent, "Billboard — " + headline); g.SetPositionAndRotation(pole, Quaternion.Euler(0, yaw, 0));
            var frame = Mat("BillboardFrame", new Color(.12f, .12f, .13f), .35f, .5f);
            var faceMat = Mat("BillboardFace_" + headline.Replace(" ", "").Replace("?", ""), face, .25f, 0, null, null, null, glowColour * .55f);
            Block(g, "Billboard pole", new Vector3(0, 4f, .3f), new Vector3(.6f, 8f, .6f), frame, true, 1f);
            Block(g, "Billboard back", new Vector3(0, 9.7f, .14f), new Vector3(10.6f, 4.1f, .3f), frame, false, 1f);
            Block(g, "Billboard face", new Vector3(0, 9.7f, -.03f), new Vector3(10.2f, 3.7f, .04f), faceMat, false, 1f, 0, false);
            Block(g, "Billboard catwalk", new Vector3(0, 7.62f, -.45f), new Vector3(10.6f, .06f, .8f), frame, false, 1f);
            for (int i = -1; i <= 1; i++)
            {
                Block(g, "Lamp arm", new Vector3(i * 3.6f, 7.8f, -.6f), new Vector3(.05f, .05f, 1f), frame, false, 1f);
                Block(g, "Lamp head", new Vector3(i * 3.6f, 7.95f, -1.12f), new Vector3(.32f, .14f, .2f), frame, false, 1f);
            }
            // Legacy-font caps run about 3.9 x characterSize metres a letter: fit each line to the face.
            float Fit(string text, float width, float most) => Mathf.Min(most, width / (text.Length * 3.9f));
            SignText(g, headline, new Vector3(0, 10.6f, -.06f), 0, Fit(headline, 9f, .2f), ink);
            SignText(g, line, new Vector3(0, 9.5f, -.06f), 0, Fit(line, 9.4f, .09f), ink);
            SignText(g, small, new Vector3(0, 8.55f, -.06f), 0, Fit(small, 9.4f, .05f), ink);
            var spill = PointLight(g, "Billboard spill", g.TransformPoint(new Vector3(0, 6.5f, -3f)), Color.Lerp(face, Color.white, .25f), 2.2f, 16f);
            spill.gameObject.isStatic = true;
            ProjectHollywood.Editor.WorldArtPolish.PolishBillboards(g.gameObject.scene);
        }

        // ---------------------------------------------------------------- the T

        // Green street-name blades on one pole at the corner of Hexleaf Ave and Freak St, with a stop sign for Freak St.
        static void CornerSigns(Transform parent, Vector3 at)
        {
            var g = Group(parent, "Hexleaf Ave / Freak St corner signs"); g.position = at;
            var post = Mat("SignPost", new Color(.55f, .57f, .58f), .4f, .7f);
            var green = Mat("StreetSignGreen", new Color(.04f, .32f, .16f), .45f);
            var red = Mat("StopSignRed", new Color(.72f, .05f, .05f), .45f);
            // The post stops under the blades; a slim bracket inside them carries both.
            Block(g, "Sign post", new Vector3(0, 1.31f, 0), new Vector3(.07f, 2.62f, .07f), post, true, 1f);
            Block(g, "Blade bracket", new Vector3(0, 2.82f, 0), new Vector3(.024f, .4f, .024f), post, false, 1f);
            var white = new Color(.95f, .95f, .92f);
            // HEXLEAF AVE runs along x, FREAK ST along z; each blade reads from both sides.
            Block(g, "Street blade HEXLEAF AVE", new Vector3(0, 3.0f, 0), new Vector3(1.3f, .22f, .025f), green, false, 1f);
            Block(g, "Street blade FREAK ST", new Vector3(0, 2.74f, 0), new Vector3(.025f, .22f, 1.1f), green, false, 1f);
            foreach (int s in new[] { -1, 1 })
            {
                SignText(g, "HEXLEAF AVE", new Vector3(0, 3.0f, s * .016f), s < 0 ? 0 : 180, .022f, white);
                SignText(g, "FREAK ST", new Vector3(s * .016f, 2.74f, 0), s < 0 ? 90 : 270, .022f, white);
            }
            // The stop sign faces north-bound traffic on Freak St (it looks south).
            var octagon = ModelKit.Lathe("AP_StopOctagon", new[] { new Vector2(0, -.01f), new Vector2(.38f, -.01f), new Vector2(.38f, .01f), new Vector2(0, .01f) }, 8);
            var stop = ModelKit.Part(g, "Stop sign", octagon, red, new Vector3(0, 2.25f, -.06f), null, null, false);
            stop.transform.localRotation = Quaternion.Euler(90, 0, 0) * Quaternion.Euler(0, 22.5f, 0);   // face south, flat top
            SignText(g, "STOP", new Vector3(0, 2.25f, -.075f), 0, .036f, white);
        }

        // ---------------------------------------------------------------- the taco truck, the villa's pool party

        /// <summary>A lit menu board and awning on the food truck's serving side (its +x, facing into the party lot).</summary>
        static void TacoTruck(Transform truck)
        {
            if (!truck) return;
            var b = LocalBounds(truck);
            var side = truck.TransformPoint(new Vector3(b.max.x, 0, b.center.z));
            var g = Group(partyRoot, "Taco truck dressing"); g.SetPositionAndRotation(side, truck.rotation * Quaternion.Euler(0, -90, 0));
            var menu = Mat("TacoMenu", new Color(.08f, .06f, .05f), .3f, 0, null, null, null, new Color(.25f, .12f, .04f));
            var awning = Mat("TacoAwning", new Color(.85f, .3f, .12f), .2f);
            Block(g, "Menu board", new Vector3(-1.1f, 1.95f, -.03f), new Vector3(1.5f, .8f, .04f), menu, false, 1f, 0, false);
            Block(g, "Serving awning", new Vector3(.6f, 2.55f, -.45f), new Vector3(2.6f, .05f, .9f), awning, false, 1f);
            SignText(g, "LATE NIGHT TACOS", new Vector3(-1.1f, 2.18f, -.06f), 0, .021f, new Color(1f, .78f, .3f));
            SignText(g, "AL PASTOR · CARNITAS · NO SNITCHES", new Vector3(-1.1f, 1.86f, -.06f), 0, .0095f, new Color(1f, .95f, .85f));
            SignText(g, "CASH OR BABY OIL", new Vector3(-1.1f, 1.68f, -.06f), 0, .011f, new Color(1f, .95f, .85f));
            PointLight(g, "Taco truck serving light", g.TransformPoint(new Vector3(.6f, 2.35f, -.8f)), new Color(1f, .78f, .5f), 1.6f, 6f);
        }

        // The party villa's pool, dressed: festoon lights crossing from the back wall to two poles past the deck, loungers and an
        // umbrella on the lawn, and inflatable loungers on the water. Lot-local positions (x along the street, z back).
        static void PoolParty(Transform lot, Transform pool)
        {
            Physics.SyncTransforms();
            var g = Group(pool, "Pool party");
            bool Clear(Vector3 local, Vector3 half) =>
                !Physics.CheckBox(lot.TransformPoint(local), half, lot.rotation, ~0, QueryTriggerInteraction.Ignore);
            var bulb = Mat("StringBulb", new Color(1f, .85f, .55f), .3f, 0, null, null, null, new Color(2.2f, 1.5f, .7f));
            var bulbMesh = ModelKit.Lathe("AP_Bulb", new[] { new Vector2(0, -.05f), new Vector2(.035f, -.03f), new Vector2(.035f, .02f), new Vector2(0, .05f) }, 8);
            var poleMat = Mat("FestoonPole", new Color(.1f, .09f, .08f), .3f);
            int lines = 0;
            // Each pole tries the deck's far corner first, then spots further along the lawn.
            foreach (var spots in new[] { new[] { new Vector3(4f, 0, 23.7f), new Vector3(3.6f, 0, 22.6f) }, new[] { new Vector3(14f, 0, 23.7f), new Vector3(14.4f, 0, 22.4f), new Vector3(13.2f, 0, 24.3f), new Vector3(14.6f, 0, 21.2f) } })
            {
                var foot = System.Array.Find(spots, s => Clear(s + Vector3.up * 1.2f, new Vector3(.2f, 1f, .2f)));
                float x = spots[0].x;
                if (foot == default) { log.Add("WARN pool festoon pole blocked at lot x " + x); continue; }
                var pole = Block(g, "Festoon pole", Vector3.zero, new Vector3(.08f, 3.2f, .08f), poleMat, true, 1f);
                pole.transform.position = lot.TransformPoint(foot + Vector3.up * 1.6f);
                // Each line starts at the far corner of the back wall, so the two cross over the water.
                Vector3 a = lot.TransformPoint(new Vector3(x < 9 ? 13f : 5f, 2.85f, 17.15f)), b = lot.TransformPoint(foot + Vector3.up * 3.1f);
                int n = Mathf.RoundToInt((b - a).magnitude / .8f);
                for (int i = 1; i < n; i++)
                {
                    float t = i / (float)n;
                    var p = Vector3.Lerp(a, b, t) - Vector3.up * Mathf.Sin(t * Mathf.PI) * .45f;
                    var part = ModelKit.Part(g, "Bulb", bulbMesh, bulb, Vector3.zero, null, null, false); part.transform.position = p;
                }
                PointLight(g, "Pool festoon glow", Vector3.Lerp(a, b, .5f) - Vector3.up * .6f, new Color(1f, .78f, .5f), 3f, 8f);
                lines++;
            }
            // Loungers and the umbrella on the lawn east of the pool (the grill and chairs take the west side).
            var cushion = Mat("LoungerCushion", new Color(.95f, .93f, .88f), .15f);
            var loungerFrame = Mat("LoungerFrame", new Color(.75f, .76f, .78f), .5f, .6f);
            int loungers = 0;
            foreach (float x in new[] { 15.1f, 16.4f })
            {
                var c = new Vector3(x, .2f, 20.6f);
                if (!Clear(c + Vector3.up * .15f, new Vector3(.35f, .2f, .95f))) continue;
                var l = Group(g, "Pool lounger"); l.SetPositionAndRotation(lot.TransformPoint(c), lot.rotation);
                Block(l, "Lounger frame", new Vector3(0, .02f, 0), new Vector3(.66f, .06f, 1.9f), loungerFrame, true, 1f);
                Block(l, "Lounger cushion", new Vector3(0, .1f, -.2f), new Vector3(.62f, .08f, 1.3f), cushion, false, 1f);
                var back = Block(l, "Lounger back", new Vector3(0, .32f, .62f), new Vector3(.62f, .08f, .65f), cushion, false, 1f);
                back.transform.localRotation = Quaternion.Euler(-50f, 0, 0);
                loungers++;
            }
            var umbrellaAt = new Vector3(15.75f, 0, 18.9f);
            if (Clear(umbrellaAt + Vector3.up * 1.2f, new Vector3(.1f, 1f, .1f)))
            {
                var u = Group(g, "Pool umbrella"); u.SetPositionAndRotation(lot.TransformPoint(umbrellaAt), lot.rotation);
                Block(u, "Umbrella pole", new Vector3(0, 1.2f, 0), new Vector3(.05f, 2.4f, .05f), loungerFrame, true, 1f);
                var canopy = ModelKit.Lathe("AP_UmbrellaCanopy", new[] { new Vector2(1.35f, -.04f), new Vector2(1.35f, 0), new Vector2(0, .42f) }, 8);
                ModelKit.Part(u, "Umbrella canopy", canopy, Mat("UmbrellaCanvas", new Color(.12f, .55f, .62f), .15f), new Vector3(0, 2.05f, 0));
            }
            // Inflatables on the water (the water is walkable cover-level ground, so they don't collide).
            var pink = Mat("FloatPink", new Color(1f, .45f, .7f), .7f); var yellow = Mat("FloatYellow", new Color(1f, .85f, .25f), .7f);
            var floatMesh = ModelKit.RoundedBox("AP_PoolFloat", new Vector3(.8f, .14f, 1.7f), .07f);
            ModelKit.Part(g, "Pool float", floatMesh, pink, new Vector3(-1.6f, .1f, -.3f), new Vector3(0, 68f, 0));
            ModelKit.Part(g, "Pool float", floatMesh, yellow, new Vector3(1.4f, .1f, .5f), new Vector3(0, 112f, 0));
            log.Add($"Pool party: {lines} festoon lines, {loungers} loungers");
        }
    }
}
#endif
