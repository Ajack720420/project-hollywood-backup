#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using L = ProjectHollywood.Gameplay.WhitePartyLayout;

namespace ProjectHollywood.Editor.WhiteParty
{
    // The stations' back entrances. Each footbridge deck carries straight on through the station wall into a short stair
    // up to street level beside the police line: BABY OIL AV comes up in both side alleys by the west gate, PARTY PL in
    // the corner of St. Nick Park by the east gate (north of PARTY PL is the Albemarle). With Diddy standing in the
    // street between the crossing and a gate, they are the way round him underground.
    public static partial class WhitePartyBuilder
    {
        /// <summary>Station 0/1 and platform side +1 north / -1 south of each back entrance.</summary>
        static (int station, int side)[] SubwayExits => L.BackEntrances;

        static bool HasStreetExit(int station, int side) => SubwayExits.Contains((station, side));

        // The stair's foot sits out past the building line, where the opening in the street starts: a landing runs through
        // the doorway under the sidewalk, and the climb begins under open sky (climbing from under the deck's edge, heads
        // met it).
        const float ExitFootZ = L.BackEntranceFootZ, ExitTopY = .1f;
        const int ExitRisers = L.BackEntranceRisers;
        static float ExitTopZ => L.BackEntranceTopZ;

        /// <summary>The openings in the street (x, z), including the tiled walls either side of each stair.</summary>
        static List<Rect> SubwayExitHoles()
        {
            var holes = new List<Rect>();
            foreach (var (station, side) in SubwayExits)
            {
                float a = SX(station, L.BridgeX - L.BridgeHalf), b = SX(station, L.BridgeX + L.BridgeHalf);
                float x0 = Mathf.Min(a, b) - .2f, x1 = Mathf.Max(a, b) + .2f;
                float z0 = side > 0 ? L.StreetFront : -ExitTopZ, z1 = side > 0 ? ExitTopZ : -L.StreetFront;
                holes.Add(new Rect(x0, z0, x1 - x0, z1 - z0));
            }
            return holes;
        }

        /// <summary>A flat block (x0..x1, z0..z1, top at y + h/2) laid round the subway exits' openings.</summary>
        static void BlockAroundExits(Transform parent, string name, float x0, float z0, float x1, float z1, float y, float h, Material mat, float uv, bool collide = true)
        {
            foreach (var r in Rects(new Rect(x0, z0, x1 - x0, z1 - z0), SubwayExitHoles()))
                Block(parent, name, new Vector3(r.center.x, y, r.center.y), new Vector3(r.width, h, r.height), mat, collide, uv, 0, false);
        }

        static void StreetExit(int station, int side, Mb tiles, Mb stairsMb, Transform col, Transform root)
        {
            float deck = L.BridgeDeck;
            float a = SX(station, L.BridgeX - L.BridgeHalf), b = SX(station, L.BridgeX + L.BridgeHalf);
            float minX = Mathf.Min(a, b), maxX = Mathf.Max(a, b), cx = (minX + maxX) * .5f, width = maxX - minX;
            float zWall = side * L.StationWall, zFoot = side * ExitFootZ, zTop = side * ExitTopZ, zStreet = side * L.StreetFront;
            // The landing through the doorway, level with the footbridge deck.
            stairsMb.Span(new Vector3(minX, deck - .22f, Mathf.Min(zWall, zFoot)), new Vector3(maxX, deck, Mathf.Max(zWall, zFoot)));
            Solid(col, "Exit landing", new Vector3(cx, deck - .11f, (zWall + zFoot) * .5f), new Vector3(width, .22f, Mathf.Abs(zFoot - zWall)));
            Flight(stairsMb, col, new Vector3(cx, deck, zFoot), new Vector3(0, 0, side), width, ExitTopY - deck, ExitRisers);
            // Tiled walls either side from below the stair to the street, framing the doorway.
            foreach (float x in new[] { minX - .2f, maxX })
            {
                tiles.Span(new Vector3(x, deck - .45f, Mathf.Min(zWall, zTop)), new Vector3(x + .2f, -.05f, Mathf.Max(zWall, zTop)));
                Solid(col, "Exit stair wall", new Vector3(x + .1f, (deck - .45f - .05f) * .5f, (zWall + zTop) * .5f), new Vector3(.2f, -.05f - (deck - .45f), Mathf.Abs(zTop - zWall)));
            }
            // At street level: green railings round three sides of the opening, the globes and the sign facing the street.
            var rail = new Mb(1f); float top = L.SidewalkTop;
            Railing(rail, new Vector3(minX - .1f, top, zStreet), new Vector3(maxX + .1f, top, zStreet), 1.05f, 1.1f, .05f, true);
            foreach (float x in new[] { minX - .1f, maxX + .1f })
            {
                Railing(rail, new Vector3(x, top, zStreet), new Vector3(x, top, zTop), 1.05f, 1.1f, .05f, true);
                Solid(col, "Exit railing", new Vector3(x, top + .6f, (zStreet + zTop) * .5f), new Vector3(.12f, 1.2f, Mathf.Abs(zTop - zStreet)));
            }
            Solid(col, "Exit railing", new Vector3(cx, top + .6f, zStreet), new Vector3(width + .2f, 1.2f, .12f));
            Merged(root, "Back entrance railings", green, rail);
            var posts = new Mb(1f); var globes = new Mb(1f);
            foreach (float x in new[] { minX - .1f, maxX + .1f })
            {
                posts.Cylinder(new Vector3(x, top, zStreet), .045f, 2.2f, 8);
                globes.Blob(new Vector3(x, top + 2.42f, zStreet), Vector3.one * .2f);
            }
            Merged(root, "Back entrance lamp posts", green, posts);
            Merged(root, "Back entrance globes", Mat("GlobeGreen", new Color(.3f, 1f, .45f), .7f, 0, null, null, new Color(1.2f, 3.2f, 1.5f)), globes, false);
            PointLight(root, "Subway globe practical", new Vector3(cx, top + 2.4f, zStreet), new Color(.5f, 1f, .6f), 1.3f, 6f);
            var board = new Mb(1f); board.Span(new Vector3(minX - .05f, top + 1.15f, zStreet - .03f), new Vector3(maxX + .05f, top + 1.55f, zStreet + .03f));
            Merged(root, "Back entrance sign", black, board);
            // Read from the street: a north sign is seen looking north (+z), a south one looking south.
            SignText(root, "D  " + L.StationNames[station], new Vector3(cx, top + 1.35f, zStreet - side * .04f), side > 0 ? 0f : 180f, .018f, Color.white);
            // Lit inside: a tube over the landing and a lamp halfway up.
            var tube = new Mb(1f); tube.Box(new Vector3(cx, L.DeckY - .08f, side * (L.StationWall + .45f)), new Vector3(.14f, .06f, .9f));
            Merged(root, "Back entrance tube", Mat("Fluorescent", new Color(.95f, .97f, 1f), .6f, 0, null, null, new Color(2.6f, 2.7f, 2.8f)), tube, false);
            PointLight(root, "Back entrance light", new Vector3(cx, -1.2f, side * 10.2f), new Color(.86f, .93f, 1f), 2.2f, 7f);
            Marker($"SubwayExit_{station}_{(side > 0 ? "N" : "S")}_street", new Vector3(cx, top + .1f, zTop + side * 1.2f));
            Marker($"SubwayExit_{station}_{(side > 0 ? "N" : "S")}_landing", new Vector3(cx, deck + .05f, (zWall + zFoot) * .5f));
        }
    }
}
#endif
