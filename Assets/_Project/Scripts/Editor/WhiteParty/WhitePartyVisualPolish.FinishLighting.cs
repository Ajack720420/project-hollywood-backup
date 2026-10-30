#if UNITY_EDITOR
using UnityEngine;
using L = ProjectHollywood.Gameplay.WhitePartyLayout;

namespace ProjectHollywood.Editor.WhiteParty
{
    public static partial class WhitePartyVisualPolish
    {
        static void FinishRoomLighting()
        {
            int count = 0;
            foreach (var light in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                bool changed = true;
                switch (light.name)
                {
                    case "VIP lounge light":
                        if (light.transform.position.x > 30)
                        { light.transform.position = V(32.9f, L.TownhouseUpper + 2.4f, 18.25f); light.intensity = 11; light.range = 6.5f; light.color = new Color(1, .84f, .63f); }
                        else { light.intensity = 5; light.color = new Color(.78f, .57f, 1); }
                        break;
                    case "Studio light":
                        light.transform.position = V(43.4f, L.TownhouseUpper + 2.65f, 18); light.intensity = 15; light.range = 9; light.color = new Color(.8f, .88f, 1); break;
                    case "Master suite light":
                        light.transform.position = V(24.7f, L.TownhouseUpper + 2.65f, 25.6f); light.intensity = 10; light.range = 6.5f; light.color = new Color(1, .84f, .65f); break;
                    case "Champagne room light":
                        light.transform.position = V(37.5f, L.TownhouseUpper + 2.8f, 28.5f); light.intensity = 13; light.color = new Color(1, .78f, .57f); break;
                    case "Landing light": light.intensity = 5; break;
                    case "Salon party light":
                        if (light.transform.position.z < 18)
                        { light.transform.position = V(24.6f, L.TownhouseGround + 2.5f, 16.1f); light.intensity = 10; light.range = 7; light.color = new Color(.93f, .84f, 1); }
                        else { light.intensity = 5; light.color = new Color(.88f, .48f, .72f); }
                        break;
                    case "Study lamp":
                        light.transform.position = V(41.1f, L.TownhouseGround + 2.5f, 18.3f); light.intensity = 11; light.color = new Color(1, .84f, .64f); break;
                    case "Dining light":
                        light.transform.position = V(43.4f, L.TownhouseGround + 2.7f, 22.4f); light.intensity = 9; light.color = new Color(1, .87f, .68f); break;
                    case "Kitchen light":
                        light.transform.position = V(42.1f, L.TownhouseGround + 2.6f, 26.2f); light.intensity = 11; light.color = new Color(.91f, .95f, 1); break;
                    case "Service stair light": light.intensity = 4; break;
                    case "Trailer strip light":
                        light.transform.position = V(-28.3f, 2.55f, -60.6f); light.intensity = 10; light.color = new Color(.91f, .95f, 1); break;
                    case "Trailer light source":
                        light.transform.position = V(-27.5f, 2.65f, -58.1f); light.intensity = 4.5f; light.range = 8; light.color = new Color(1, .85f, .63f); break;
                    default: changed = false; break;
                }
                if (changed) count++;
            }
            var metal = new PropMesh(); var glass = new PropMesh(); var cables = new PropMesh(); var diffuser = new PropMesh();
            float u = L.TownhouseUpper;
            foreach (float x in new[] { 31.9f, 32.9f, 33.9f })
            {
                Vector3 p = V(x, u + 2.25f, 18.25f);
                metal.Lathe(p, new[] { P(.23f, 0), P(.23f, .035f), P(.17f, .18f), P(.055f, .25f), P(.03f, .28f) }, 28);
                glass.Lathe(p - Vector3.up * .007f, new[] { P(0, 0), P(.209f, 0), P(.209f, .012f), P(0, .012f) }, 28);
                cables.Rod(p + Vector3.up * .27f, V(x, u + 4.02f, 18.25f), .008f, .008f, 8);
                metal.Lathe(V(x, u + 3.99f, 18.25f), new[] { P(.065f, 0), P(.065f, .055f), P(.03f, .07f) }, 16);
            }
            // Fitted diffusers make the room lights read as authored practical fixtures.
            foreach (var at in new[] { V(43.4f, u + 4.02f, 18), V(24.7f, u + 4.02f, 25.6f), V(37.5f, u + 4.02f, 28.5f),
                V(43.4f, L.TownhouseGround + 4.02f, 22.4f), V(42.1f, L.TownhouseGround + 4.02f, 26.2f) })
            {
                metal.SoftBox(at, V(1.18f, .07f, .55f), .045f);
                diffuser.SoftBox(at - Vector3.up * .04f, V(1.05f, .025f, .42f), .012f);
            }
            metal.SoftBox(V(-28.3f, 2.94f, -60.6f), V(1.4f, .07f, .27f), .02f);
            diffuser.SoftBox(V(-28.3f, 2.89f, -60.6f), V(1.27f, .035f, .19f), .012f);
            Emit("FP_Interior_fitted_practical_housings", metal, Mat("FinishLampBronze", new Color(.36f, .25f, .1f), .55f, .65f), false);
            Emit("FP_Interior_billiard_opal_shades", glass, Mat("FinishOpalShade", new Color(.85f, .76f, .55f), .35f, 0, new Color(.55f, .4f, .19f)), false);
            Emit("FP_Interior_practical_diffusers", diffuser, Mat("FinishWarmDiffusers", new Color(.84f, .82f, .73f), .3f, 0, new Color(.8f, .72f, .49f)), false);
            Emit("FP_Interior_billiard_pendant_cables", cables, Original("Iron"), false);
            report.Add($"Lighting: {count} existing room/office lights balanced and positioned for the furniture; fitted billiard pendants and ceiling diffusers added, with no additional lights.");
        }
    }
}
#endif
