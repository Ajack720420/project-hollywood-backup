#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;
using L = ProjectHollywood.Gameplay.WhitePartyLayout;

namespace ProjectHollywood.Editor.WhiteParty
{
    public static partial class WhitePartyVisualPolish
    {
        static void CivicSignalRoom()
        {
            Replace("Relay racks and desk", "Relay lamps", "Locker");
            float p = L.PlatformY; var casework = new PropMesh(); var panels = new PropMesh(); var black = new PropMesh(); var brass = new PropMesh();
            var glass = new PropMesh(); var green = new PropMesh(); var red = new PropMesh(); var cable = new PropMesh(); var ceramic = new PropMesh();
            Vector3 rack = V(-1.25f, p, 9.375f);
            casework.SoftBox(rack + Vector3.up * .09f, V(1.3f, .18f, .55f), .018f);
            casework.SoftBox(rack + V(0, 1.96f, 0), V(1.3f, .08f, .55f), .015f);
            casework.SoftBox(rack + V(0, 1.04f, .245f), V(1.3f, 1.84f, .06f), .012f);
            foreach (float x in new[] { -.625f, .625f }) casework.SoftBox(rack + V(x, 1.03f, 0), V(.05f, 1.89f, .55f), .012f);
            for (int row = 0; row < 3; row++)
            {
                float y = .39f + row * .48f;
                panels.SoftBox(rack + V(0, y, -.258f), V(1.19f, .42f, .045f), .008f);
                for (int unit = 0; unit < 6; unit++)
                {
                    float x = -.5f + unit * .2f; Vector3 c = rack + V(x, y, -.29f);
                    black.SoftBox(c, V(.176f, .345f, .05f), .014f);
                    glass.SoftBox(c + Vector3.back * .04f, V(.145f, .235f, .015f), .008f);
                    brass.Lathe(c + V(0, -.015f, -.057f), new[] { P(.031f, 0), P(.031f, .012f), P(.018f, .024f), P(.018f, .034f) }, 12, Quaternion.Euler(-90, 0, 0));
                    for (int wire = 0; wire < 3; wire++) brass.Rod(c + V(-.05f + wire * .05f, -.1f, -.052f), c + V(-.05f + wire * .05f, .08f, -.052f), .003f, .003f, 5);
                    (unit % 4 == 0 ? red : green).Ellipsoid(c + V(.045f, .139f, -.031f), V(.012f, .012f, .006f), 5, 8);
                    ceramic.SoftBox(c + V(-.015f, -.144f, -.03f), V(.096f, .028f, .006f), .003f);
                    Sign((row * 6 + unit + 1).ToString("00"), c + V(-.015f, -.143f, -.035f), Vector3.back, .0038f, new Color(.15f, .17f, .14f));
                }
                foreach (float x in new[] { -.6f, .6f }) brass.Rod(rack + V(x, y - .18f, -.29f), rack + V(x, y - .18f, -.302f), .009f, .009f, 6);
            }
            ceramic.SoftBox(rack + V(0, 1.84f, -.29f), V(.91f, .09f, .015f), .008f);
            Sign("360 ST / INTERLOCKING", rack + V(0, 1.84f, -.305f), Vector3.back, .0065f, new Color(.16f, .19f, .17f));
            for (int i = 0; i < 5; i++)
            {
                float x = -1.7f + i * .15f;
                cable.Tube(new[] { V(x, p + 1.98f, 9.46f), V(x, p + 2.27f, 9.46f), V(x + .2f, p + 2.43f, 9.46f), V(.7f, p + 2.43f, 9.46f) }, new[] { .009f, .009f, .009f, .009f }, 6);
            }
            // Standing control desk faces into the room, within its existing one-metre collider.
            Quaternion desk = Quaternion.Euler(0, 270, 0), slope = desk * Quaternion.Euler(12, 0, 0);
            Vector3 top = V(1.4f, p + .78f, 7.2f);
            Vector3 A(float x, float y, float z) => top + slope * V(x, y, z);
            casework.SoftBox(top, V(.98f, .065f, .78f), .02f, slope);
            foreach (float z in new[] { 6.88f, 7.52f }) casework.SoftBox(V(1.4f, p + .37f, z), V(.65f, .73f, .06f), .012f);
            panels.SoftBox(A(0, .044f, -.09f), V(.91f, .022f, .49f), .01f, slope);
            foreach (float z in new[] { -.22f, -.08f })
            {
                ceramic.Rod(A(-.38f, .06f, z), A(.38f, .06f, z), .004f, .004f, 5);
                ceramic.Rod(A(-.15f, .061f, z), A(.01f, .061f, z + .14f), .004f, .004f, 5);
                for (int section = 0; section < 7; section++) (section % 4 == 0 ? red : green).SoftBox(A(-.33f + section * .11f, .068f, z), V(.036f, .006f, .012f), .002f, slope);
            }
            for (int toggle = 0; toggle < 5; toggle++)
            {
                Vector3 c = A(-.33f + toggle * .16f, .065f, .23f);
                brass.Lathe(c, new[] { P(.026f, 0), P(.026f, .012f), P(.014f, .016f) }, 12, slope);
                black.Rod(c + slope * V(0, .012f, 0), c + slope * V(.015f, .05f, 0), .007f, .009f, 8);
            }
            // A recognisable handset, cradle and coiled cord replace another potential solid block.
            black.SoftBox(A(.29f, .075f, .09f), V(.22f, .055f, .15f), .02f, slope);
            black.Tube(new[] { A(.19f, .13f, .09f), A(.21f, .16f, .09f), A(.37f, .16f, .09f), A(.39f, .13f, .09f) }, new[] { .023f, .016f, .016f, .023f }, 10);
            var cord = new List<Vector3>(); var radii = new List<float>();
            for (int i = 0; i <= 64; i++) { float u = i / 64f, a = u * Mathf.PI * 16; cord.Add(A(.4f + Mathf.Cos(a) * .012f, .06f - u * .18f, .1f + Mathf.Sin(a) * .012f)); radii.Add(.0028f); }
            cable.Tube(cord, radii, 5);

            // Existing hiding locker: fielded door, vents, pulls and feet, with its transform/collider untouched.
            Vector3 locker = V(1.55f, p, 9.3f);
            casework.SoftBox(locker + V(0, 1, 0), V(.89f, 2, .59f), .025f);
            black.SoftBox(locker + V(0, 1.04f, -.31f), V(.79f, 1.84f, .018f), .02f);
            panels.SoftBox(locker + V(0, 1.04f, -.326f), V(.74f, 1.79f, .032f), .018f);
            for (int vent = 0; vent < 8; vent++) black.SoftBox(locker + V(0, 1.63f + vent * .028f, -.345f), V(.45f, .009f, .004f), .002f);
            brass.Rod(locker + V(.26f, .9f, -.36f), locker + V(.26f, 1.13f, -.36f), .009f, .009f, 8);
            ceramic.SoftBox(locker + V(0, 1.37f, -.345f), V(.21f, .075f, .008f), .006f);
            Sign("CREW 04", locker + V(0, 1.37f, -.353f), Vector3.back, .005f, new Color(.2f, .22f, .17f));
            foreach (float x in new[] { -.31f, .31f }) foreach (float z in new[] { -.21f, .21f }) black.Rod(locker + V(x, .015f, z), locker + V(x, .08f, z), .026f, .026f, 10);
            casework.SoftBox(V(0, p + 2.64f, 8.1f), V(.8f, .08f, .24f), .02f);
            ceramic.SoftBox(V(0, p + 2.59f, 8.1f), V(.69f, .035f, .17f), .012f);
            Emit("CV_SignalRoom_fitted_rack_desk_locker", casework, Mat("CivicEquipmentGray", new Color(.28f, .33f, .3f), .35f, .35f));
            Emit("CV_SignalRoom_fielded_equipment_panels", panels, Mat("CivicEquipmentEnamel", new Color(.36f, .42f, .32f), .37f, .3f));
            Emit("CV_SignalRoom_recesses_toggles_and_telephone", black, Mat("CivicEquipmentBlack", new Color(.035f, .045f, .043f), .35f));
            Emit("CV_SignalRoom_relay_contacts_and_fittings", brass, Mat("CivicRelayContacts", new Color(.54f, .41f, .2f), .55f, .65f));
            Emit("CV_SignalRoom_relay_glass", glass, Mat("CivicRelayGlass", new Color(.3f, .43f, .38f, .35f), .85f), false);
            Emit("CV_SignalRoom_green_indicators", green, Mat("CivicRelayGreen", new Color(.14f, .55f, .24f), .4f, 0, new Color(.12f, .6f, .2f)), false);
            Emit("CV_SignalRoom_red_indicators", red, Mat("CivicRelayRed", new Color(.65f, .09f, .025f), .4f, 0, new Color(.7f, .08f, .015f)), false);
            Emit("CV_SignalRoom_labels_track_diagram_and_diffuser", ceramic, Mat("CivicEquipmentIvory", new Color(.71f, .69f, .56f), .28f));
            Emit("CV_SignalRoom_conduits_and_coiled_cord", cable, Mat("CivicEquipmentCable", new Color(.07f, .08f, .07f), .25f));
            foreach (var light in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (light.name == "Signal room bulb") { light.intensity = 4.5f; light.color = new Color(1, .91f, .73f); }
            report.Add("Signal room: fitted 18-cartridge relay rack, individual glazed relays/contacts/status lamps, sloping track-diagram control desk, toggles, telephone with coiled cord, conduit and vented hiding locker with labels/hardware.");
        }
    }
}
#endif
