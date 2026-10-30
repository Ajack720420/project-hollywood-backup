#if UNITY_EDITOR
using UnityEngine;

namespace ProjectHollywood.Editor.WhiteParty
{
    public static partial class WhitePartyVisualPolish
    {
        static void LevelMonument()
        {
            Replace("Statue", "Statue plinth", "Statue snow", "Ice bust of the host", "Bust plinth");
            var bronze = new PropMesh(); var patina = new PropMesh(); var granite = new PropMesh(); var snow = new PropMesh();
            Vector3 foot = V(19, .16f, -16.5f), body = foot + Vector3.up * 1.64f;
            granite.SoftBox(foot + Vector3.up * .16f, V(2.6f, .32f, 2.6f), .07f);
            granite.SoftBox(foot + Vector3.up * .84f, V(2.13f, 1.08f, 2.13f), .045f);
            granite.SoftBox(foot + Vector3.up * 1.47f, V(2.35f, .18f, 2.35f), .04f);
            granite.SoftBox(foot + Vector3.up * 1.6f, V(2.25f, .08f, 2.25f), .025f);
            // A modelled overcoat, shaped legs, boots and bent arms replace the block-man silhouette.
            foreach (int side in new[] { -1, 1 })
            {
                Vector3 ankle = body + V(side * .18f, .16f, side * .055f);
                bronze.SoftBox(ankle + V(0, -.05f, -.1f), V(.27f, .19f, .44f), .07f);
                bronze.Tube(new[] { ankle, body + V(side * .18f, .57f, 0), body + V(side * .19f, 1.1f, 0) }, new[] { .105f, .12f, .14f }, 12);
            }
            bronze.Lathe(body + Vector3.up * .67f, new[] { P(.39f, 0), P(.43f, .08f), P(.38f, .37f), P(.31f, .75f), P(.33f, .93f), P(.27f, 1.05f), P(.13f, 1.1f) }, 24);
            bronze.Ellipsoid(body + V(0, 1.6f, 0), V(.42f, .23f, .23f), 9, 18);
            bronze.Lathe(body + Vector3.up * 1.68f, new[] { P(.12f, 0), P(.11f, .28f), P(.15f, .31f) }, 14);
            SculptHead(bronze, patina, body + V(0, 2.16f, -.015f), .82f);
            // Hat brim and crown are turned forms, with a narrow ribbon.
            bronze.Lathe(body + V(0, 2.32f, -.01f), new[] { P(.28f, 0), P(.3f, .035f), P(.21f, .07f), P(.2f, .22f), P(.17f, .27f), P(0, .27f) }, 24);
            patina.Ring(body + V(0, 2.42f, -.01f), Vector3.up, .205f, .016f, 22, 5);
            Vector3 leftShoulder = body + V(-.37f, 1.62f, 0), leftElbow = body + V(-.53f, 1.2f, -.04f), leftHand = body + V(-.44f, 1.03f, -.2f);
            bronze.Tube(new[] { leftShoulder, leftElbow, leftHand }, new[] { .14f, .12f, .09f }, 12);
            bronze.Ellipsoid(leftHand, V(.09f, .13f, .07f), 7, 12);
            Vector3 rightShoulder = body + V(.37f, 1.65f, 0), elbow = body + V(.66f, 1.96f, -.05f), hand = body + V(.68f, 2.47f, -.13f);
            bronze.Tube(new[] { rightShoulder, elbow, hand }, new[] { .14f, .115f, .08f }, 12);
            bronze.Ellipsoid(hand, V(.085f, .11f, .07f), 7, 12);
            bronze.Lathe(hand + V(0, .015f, 0), new[] { P(.06f, 0), P(.065f, .24f), P(.04f, .28f), P(.027f, .3f), P(.027f, .4f), P(.035f, .42f) }, 14);
            // Lapels, coat seams and buttons give the surface readable scale from the path.
            foreach (int side in new[] { -1, 1 })
            {
                patina.Triangle(body + V(side * .08f, 1.74f, -.215f), body + V(side * .26f, 1.59f, -.23f), body + V(side * .035f, 1.27f, -.31f));
                for (int fold = 0; fold < 3; fold++) bronze.Tube(new[] { body + V(side * (.14f + fold * .07f), .75f, -.31f),
                    body + V(side * (.12f + fold * .06f), 1, -.31f), body + V(side * (.08f + fold * .065f), 1.24f, -.28f) }, new[] { .012f, .018f, .006f }, 6);
            }
            for (int button = 0; button < 4; button++) patina.Ellipsoid(body + V(.05f, 1.1f + button * .13f, -.32f), V(.018f, .018f, .012f), 4, 7);
            snow.Drift(foot + V(-.33f, 1.66f, .45f), V(.7f, .04f, .5f), 42, 6, 18);
            snow.Drift(body + V(0, 2.61f, -.01f), V(.17f, .025f, .16f), 18, 6, 16);
            Emit("LP_Monument_sculpted_bronze_figure", bronze, Mat("MonumentBronze", new Color(.31f, .22f, .115f), .5f, .8f));
            Emit("LP_Monument_face_and_coat_relief", patina, Mat("MonumentPatina", new Color(.1f, .19f, .155f), .36f, .62f));
            Emit("LP_Monument_chamfered_granite", granite, Mat("MonumentGranite", new Color(.27f, .28f, .29f), .4f, 0, null, Original("Granite")));
            Emit("LP_Monument_selective_snow", snow, Original("Snow"));
            foreach (var light in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (light.name == "Statue uplight")
                {
                    light.transform.position = foot + V(-1.8f, .7f, -3.4f);
                    light.transform.rotation = Quaternion.LookRotation(foot + V(0, 3.2f, 0) - light.transform.position);
                    light.intensity = 8; light.range = 11; light.spotAngle = 65; light.shadows = LightShadows.None;
                }

            var ice = new PropMesh(); var iceDetail = new PropMesh(); var baseMesh = new PropMesh();
            Vector3 bust = V(41, .14f, 33.2f);
            baseMesh.SoftBox(bust + Vector3.up * .47f, V(1.14f, .94f, 1.14f), .06f);
            baseMesh.SoftBox(bust + Vector3.up * .98f, V(1.25f, .1f, 1.25f), .025f);
            ice.Lathe(bust + Vector3.up * 1.04f, new[] { P(.46f, 0), P(.4f, .15f), P(.2f, .4f), P(.13f, .55f) }, 24);
            ice.Ellipsoid(bust + Vector3.up * 1.49f, V(.61f, .25f, .29f), 12, 24);
            ice.Lathe(bust + Vector3.up * 1.57f, new[] { P(.17f, 0), P(.13f, .34f), P(.2f, .41f) }, 18);
            SculptHead(ice, iceDetail, bust + Vector3.up * 2.2f, 1.1f);
            Emit("LP_Garden_ice_portrait_bust", ice, Mat("PortraitIce", new Color(.55f, .78f, .89f), .92f, .05f, new Color(.035f, .09f, .12f)));
            Emit("LP_Garden_ice_portrait_features", iceDetail, Mat("PortraitIceCut", new Color(.3f, .55f, .68f), .94f, .05f));
            Emit("LP_Garden_ice_portrait_plinth", baseMesh, Original("LimestoneTrim"));
            report.Add("Sculptures: bronze monument with shaped anatomy, overcoat, facial relief, bent raised arm, bottle, hat and granite plinth; shaped ice portrait replaces the block-neck bust.");
        }

        static void SculptHead(PropMesh skin, PropMesh detail, Vector3 centre, float scale)
        {
            Vector3 A(float x, float y, float z) => centre + V(x, y, z) * scale;
            skin.Ellipsoid(centre, V(.23f, .31f, .235f) * scale, 14, 24);
            skin.Ellipsoid(A(0, -.19f, -.04f), V(.18f, .14f, .19f) * scale, 9, 16);
            skin.Ellipsoid(A(0, -.04f, -.235f), V(.055f, .115f, .085f) * scale, 8, 12);
            foreach (int side in new[] { -1, 1 })
            {
                skin.Ellipsoid(A(side * .235f, -.015f, 0), V(.045f, .09f, .045f) * scale, 7, 12);
                skin.Ellipsoid(A(side * .12f, -.08f, -.19f), V(.095f, .08f, .055f) * scale, 7, 12);
                detail.Rod(A(side * .055f, .075f, -.223f), A(side * .17f, .08f, -.19f), .018f * scale, .012f * scale, 8);
                detail.Ellipsoid(A(side * .1f, .027f, -.222f), V(.043f, .017f, .015f) * scale, 6, 10);
            }
            detail.Rod(A(-.07f, -.15f, -.214f), A(.07f, -.15f, -.214f), .013f * scale, .013f * scale, 8);
            skin.Ellipsoid(A(0, -.21f, -.18f), V(.09f, .055f, .045f) * scale, 6, 12);
        }
    }
}
#endif
