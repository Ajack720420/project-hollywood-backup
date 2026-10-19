using System;
using System.Collections.Generic;
using UnityEngine;

namespace DetroitHouseBuilder
{
    /// <summary>
    /// The complete, serializable result of planning. Stored on the DetroitProperty so locked
    /// sections can be rebuilt/planned around exactly as they were. All positions are in lot
    /// space (origin: front-left property corner, +X along the frontage, +Z into the lot).
    /// </summary>
    [Serializable]
    public class PropertyPlan
    {
        public int version = 1;
        public LotPlan lot = new LotPlan();
        public MaterialPalette palette = new MaterialPalette();
        public HousePlan house = new HousePlan();
        public GaragePlan garage = new GaragePlan();
        public DrivewayPlan driveway = new DrivewayPlan();
        public FrontYardPlan frontYard = new FrontYardPlan();
        public FencePlan fences = new FencePlan();
        public BackyardPlan backyard = new BackyardPlan();
        public bool valid;
    }

    /// <summary>Axis-aligned rectangle in lot XZ.</summary>
    [Serializable]
    public struct LotRect
    {
        public float xMin, zMin, xMax, zMax;
        public LotRect(float x0, float z0, float x1, float z1)
        {
            xMin = Mathf.Min(x0, x1); xMax = Mathf.Max(x0, x1);
            zMin = Mathf.Min(z0, z1); zMax = Mathf.Max(z0, z1);
        }
        public float Width => xMax - xMin;
        public float Depth => zMax - zMin;
        public Vector2 Center => new Vector2((xMin + xMax) * 0.5f, (zMin + zMax) * 0.5f);
        public bool IsEmpty => Width <= 0f || Depth <= 0f;
        public bool Contains(float x, float z) => x >= xMin && x <= xMax && z >= zMin && z <= zMax;
        public bool Overlaps(LotRect o, float margin = 0f) =>
            xMin < o.xMax + margin && xMax > o.xMin - margin && zMin < o.zMax + margin && zMax > o.zMin - margin;
        public LotRect Inflate(float d) => new LotRect(xMin - d, zMin - d, xMax + d, zMax + d);
        public override string ToString() => $"[{xMin:F2},{zMin:F2} .. {xMax:F2},{zMax:F2}]";
    }

    [Serializable]
    public class LotPlan
    {
        public float width, depth;
        public float sidewalkWidth = DetroitDims.SidewalkWidth;
        public float treeLawn = DetroitDims.TreeLawnDefault;
        public bool rightOfWay = true;
        public bool alley = true;
        public DrivewaySide drivewaySide;
        public float CurbZ => -(sidewalkWidth + treeLawn);
    }

    [Serializable]
    public class MaterialPick
    {
        public string id;
        public int variant;
        public MaterialPick() { }
        public MaterialPick(string id, int variant) { this.id = id; this.variant = variant; }
    }

    /// <summary>Which library material fills each role (see kit_manifest roles).</summary>
    [Serializable]
    public class MaterialPalette
    {
        public List<string> roles = new List<string>();
        public List<MaterialPick> picks = new List<MaterialPick>();

        public void Set(string role, string id, int variant)
        {
            int i = roles.IndexOf(role);
            if (i >= 0) picks[i] = new MaterialPick(id, variant);
            else { roles.Add(role); picks.Add(new MaterialPick(id, variant)); }
        }

        public MaterialPick Get(string role)
        {
            int i = roles.IndexOf(role);
            return i >= 0 ? picks[i] : null;
        }

        public MaterialPalette Clone()
        {
            var c = new MaterialPalette();
            c.roles.AddRange(roles);
            foreach (var p in picks) c.picks.Add(new MaterialPick(p.id, p.variant));
            return c;
        }
    }

    [Serializable]
    public class Opening
    {
        public Facade facade;
        public OpeningKind kind;
        public string family;      // DH2_16, PIC3_28, DOOR_FRONT, BSM_08 ...
        public string piece;       // kit id: DHB_Win_DH2_W160 ...
        public float u;            // center along the facade (m, left->right seen from outside)
        public float sill;         // bottom of the rough opening above grade
        public float width, height;
        public string room;        // living, bed, kitchen, bath, entry, side, rear, basement
        public bool bars, awning, boarded;
        public bool ac;            // window air conditioner in the lower sash
        public float acOffset;     // along u from the opening center (pair windows: one unit)
        public string interior;    // interior material id
        [Tooltip("0 first floor, 1 second floor, 2 attic (gable end or dormer).")]
        public int level;
        [Tooltip("Distance behind the facade plane (dormer windows sit on the dormer face).")]
        public float inset;
        [Tooltip("Vertical scale of the kit window (short attic windows reuse the double-hung pieces).")]
        public float scaleY = 1f;
        public bool casing;        // flat trim casing (frame houses)
        public bool shutters;      // pair of shutters beside the window
        public bool lintel;        // limestone lintel over the opening (brick houses)
        public bool soldier;       // soldier-course brick lintel (flat arch) over the opening
        public string grille = ""; // divided lites: "" (1-over-1) | M31 (Craftsman 3-over-1) | M66 (Colonial 6-over-6)
        public bool storm;         // aluminum triple-track storm window over the sashes
        public float U0 => u - width * 0.5f;
        public float U1 => u + width * 0.5f;
        /// <summary>In the facade wall plane (dormer windows are set back, or forward over a porch).</summary>
        public bool InMainWall => Mathf.Abs(inset) <= 0.001f;
    }

    /// <summary>
    /// Front porch of a bungalow / two-story / two-flat, in house-local coordinates: it spans
    /// x0..x1 along the front wall and projects `depth` toward the street (z from -depth to 0).
    /// </summary>
    [Serializable]
    public class PorchPlan
    {
        public bool enabled;
        public float x0, x1, depth;
        public float floorY;               // porch floor top above grade
        public float beamY;                // underside of the roof beam
        public string roof = "halfhip";    // engaged (main roof covers it) | halfhip | shed | gable | flat
        public float roofPitch = 0.25f;
        [Tooltip("How far the porch roof runs back past the front wall (z >= 0) so it dies into a low main roof.")]
        public float roofBack;
        public string support = "pierColumn";   // brickPier | pierColumn | pierSquare | round | square
        public List<float> posts = new List<float>();   // support centers along x (front edge)
        public float pierSize = 0.5f;
        public string rail = "knee";       // knee (brick knee wall) | balusters | iron | none
        public float railH = 0.85f;
        public string floorSlot = "R_Concrete";
        public string pediment = "R_Siding";    // gable porch roofs: pediment cladding
        // steps
        public float stepsX, stepsWidth;
        public int risers;
        public bool cheeks = true;          // brick cheek walls along the steps
        // double-decker (two-flat)
        public bool upper;
        public float upperFloorY, upperBeamY;
        public string upperSupport = "square";
        public string upperRail = "balusters";
        public string upperRoof = "halfhip";
        [Tooltip("Under the floor between the piers: brick | lattice (frame porches).")]
        public string skirt = "brick";
        public bool braces;                // Craftsman knee braces under a gable porch roof's rakes
        [Tooltip("Iron handrails up the steps: 0 none, 1 left, 2 right, 3 both.")]
        public int stairRails;
        [Tooltip("Enclosed (glazed) porch: windows between the supports above the knee wall, a door at the steps.")]
        public bool enclosed;
        public float Width => x1 - x0;
        public float StepsRun => Mathf.Max(0, risers - 1) * DetroitDims.Tread;
    }

    /// <summary>A dormer on one roof slope (facade = the slope's side; u along that facade).</summary>
    [Serializable]
    public class DormerPlan
    {
        public Facade facade = Facade.Front;
        public string kind = "gable";     // gable | hip | shed
        public float u, width;
        public float faceInset;           // dormer face behind the facade wall line (m)
        public float wallTop;             // dormer plate height above grade
        public float pitch = 0.75f;       // gable/hip dormer roof pitch (shed: rise/run)
        public string cladding = "R_Siding";
    }

    /// <summary>A loose kit prop in house-local space (porch furniture, planters, mats).</summary>
    [Serializable]
    public class PorchProp
    {
        public string piece;
        public Vector3 pos;        // house-local; y = the floor it stands on
        public float yaw;
        [Tooltip("Porch swings: height of the ceiling hooks the chains hang from.")]
        public float hangY;
    }

    /// <summary>A louvered attic vent in a gable end (triangle under the apex, or a rectangle).</summary>
    [Serializable]
    public class AtticVent
    {
        public Facade facade;
        public string shape = "tri";      // tri | rect
        public float u, sill;             // center along the facade, bottom above grade
        public float width, height;
    }

    [Serializable]
    public class StoopPlan
    {
        public bool enabled;
        public Facade facade;
        public float u;
        public string piece;       // DHB_Stoop_Concrete_W180_D140_R3
        public float width, depth, run;
        public int risers;
        public bool railLeft, railRight, stairRailLeft, stairRailRight;
        public string cover;       // none | canopy | awning
        public string coverPiece;
    }

    [Serializable]
    public class DetailPlacement
    {
        public string piece;
        public Facade facade;
        public float u;
        public float height;       // above grade
        public float yaw;
    }

    [Serializable]
    public class RoofPlan
    {
        public string type = "hip";   // hip | gable | pyramid | flat
        public string pitchId = "P4";
        public float pitch = 4f / 12f;
        public float overhang = 0.45f;
        public float rake = 0.25f;
        public bool ridgeAlongX = true;
        public string gableCladding = "brick";
        [Tooltip("Flat roofs: parapet height above the plate at the front (sides step down).")]
        public float parapet = 0.8f;
        public float EaveTop(float plate) => plate + DetroitDims.FasciaHeight;
    }

    [Serializable]
    public class HousePlan
    {
        public HouseType type;
        public RanchVariant variant;
        public float x, z;             // front-left exterior corner in lot space
        public float width, depth;     // footprint
        public float ffl, plate, foundationTop;
        public RoofPlan roof = new RoofPlan();
        public List<Opening> openings = new List<Opening>();
        public StoopPlan frontStoop = new StoopPlan();
        public StoopPlan sideStoop = new StoopPlan();
        public StoopPlan rearStoop = new StoopPlan();
        public string frontDoor, stormDoor, sideDoor, rearDoor;
        public string sillType = "lime";          // lime | brick
        public string accent = "none";            // none | wainscot | entry | watertable
        public string chimney = "none";           // none | interior | exterior
        public Vector3 chimneyPos;                // house-local (x, top y, z)
        public Facade chimneyFacade;
        public float chimneyU;
        public List<DetailPlacement> details = new List<DetailPlacement>();
        public List<Vector2> downspoutCorners = new List<Vector2>();
        public List<Vector3> roofVents = new List<Vector3>();
        public bool dish;
        public int houseNumber;
        public bool boarded;

        // ---- multi-story houses (bungalows, two-stories, two-flats, cottages)
        public string style = "Ranch";            // StoryStyle name, or Ranch
        public int stories = 1;                   // wall stories (1.5-story houses are 1 + attic)
        public bool halfStory;                    // attic rooms lit by dormers / gable windows
        public float floor2;                      // second floor level above grade (stories == 2)
        public string cladding = "brick";         // brick | siding (walls below floor2, or all)
        public string upperCladding = "";         // "" = same as cladding; siding above floor2
        public string beltCourse = "none";        // none | lime | trim (band at floor2)
        public bool cornerBoards;                 // frame houses: trim boards at the corners
        public float roofZ0;                      // roof front edge extension (< 0: roof sweeps over the porch)
        public bool procChimney;                  // brick chimney built procedurally to any height
        public PorchPlan porch = new PorchPlan();
        public List<DormerPlan> dormers = new List<DormerPlan>();

        // ---- period detailing (older houses)
        [Tooltip("Vertical shift of the brick coursing so bed joints line up with the window heads.")]
        public float courseOffset;
        public bool halfTimber;                   // stucco gables: dark half-timber boards
        public bool kneeBraces;                   // Craftsman brackets under the gable rakes
        public bool eaveReturns;                  // cornice returns at the foot of each gable
        public bool frieze;                       // frieze board under the eaves
        public string cornice = "";               // flat roofs: "" (stone band) | bracketed
        public List<AtticVent> vents = new List<AtticVent>();
        public List<PorchProp> porchProps = new List<PorchProp>();
        [Tooltip("0..1: dirt streaks under sills and splash-back at grade.")]
        public float grime;

        public LotRect Footprint => new LotRect(x, z, x + width, z + depth);
        public bool IsRanch => style == "Ranch";
        /// <summary>Front of the house including the porch (lot space z).</summary>
        public float FrontZ => porch.enabled ? z - porch.depth : z;
        public float FacadeLength(Facade f) => (f == Facade.Front || f == Facade.Rear) ? width : depth;
        public Vector3 Origin => new Vector3(x, 0f, z);

        /// <summary>Outward normal of a facade (lot space).</summary>
        public static Vector3 Normal(Facade f)
        {
            switch (f)
            {
                case Facade.Front: return Vector3.back;
                case Facade.Right: return Vector3.right;
                case Facade.Rear: return Vector3.forward;
                default: return Vector3.left;
            }
        }

        /// <summary>u direction (viewer-right seen from outside) = Cross(n, up).</summary>
        public static Vector3 UDir(Facade f) => Vector3.Cross(Normal(f), Vector3.up);

        /// <summary>Lot-space point on the facade exterior face at (u, height).</summary>
        public Vector3 FacadePoint(Facade f, float u, float height)
        {
            Vector3 start;
            switch (f)
            {
                case Facade.Front: start = new Vector3(x, 0f, z); break;
                case Facade.Right: start = new Vector3(x + width, 0f, z); break;
                case Facade.Rear: start = new Vector3(x + width, 0f, z + depth); break;
                default: start = new Vector3(x, 0f, z + depth); break;
            }
            return start + UDir(f) * u + Vector3.up * height;
        }
    }

    [Serializable]
    public class GaragePlan
    {
        public bool enabled;
        public int cars = 1;
        public string roof = "gable";
        public string wall = "siding";
        public string serviceSide = "L";
        public string piece;            // DHB_Garage_1_Gable_Siding_L
        public string doorPiece;        // DHB_GDoor_1_Panel
        public bool doorFacesStreet = true;
        public float x, z;              // door-wall bottom center (lot space)
        public float width, depth;
        public bool hoop, light = true;
        public LotRect Footprint => doorFacesStreet
            ? new LotRect(x - width / 2f, z, x + width / 2f, z + depth)
            : new LotRect(x - width / 2f, z - depth, x + width / 2f, z);
    }

    [Serializable]
    public class DrivewayPlan
    {
        public bool enabled;
        public DrivewaySide side;
        public float x0, x1;            // lane
        public float zStart, zEnd;      // property line -> end of drive (garage apron / pad)
        public string material = "Concrete";   // Concrete | Asphalt | TwoStrip
        public LotRect pad;             // garage approach / parking pad
        public List<PropPlacement> cars = new List<PropPlacement>();   // parked vehicles (material = body paint)
        public float Center => (x0 + x1) * 0.5f;
        public float Width => x1 - x0;
        public LotRect Lane => new LotRect(x0, zStart, x1, zEnd);
    }

    [Serializable]
    public class WalkPlan
    {
        public List<Vector2> path = new List<Vector2>();   // centerline points (lot XZ)
        public float width = 1.2f;
    }

    [Serializable]
    public class PlantPlacement
    {
        public string piece;
        public Vector2 pos;
        public float yaw, scale = 1f;
        public string leafMaterial;
        [Tooltip("Hedge modules: run length along local X (0 = uniform scale).")]
        public float length;
    }

    [Serializable]
    public class FrontYardPlan
    {
        public string lawn = "Lawn_Maintained";
        public List<WalkPlan> walks = new List<WalkPlan>();
        public List<LotRect> beds = new List<LotRect>();
        public List<PlantPlacement> plants = new List<PlantPlacement>();
        public List<PlantPlacement> trees = new List<PlantPlacement>();
        public List<PlantPlacement> edge = new List<PlantPlacement>();   // grass tufts along edges
    }

    [Serializable]
    public class GatePlan
    {
        public float t;            // distance along the run to the gate center
        public float width;
        public bool drive;
    }

    [Serializable]
    public class FenceRun
    {
        public List<Vector2> points = new List<Vector2>();
        public FenceStyle style;
        public float height = 1.22f;
        public List<GatePlan> gates = new List<GatePlan>();
        public string zone;        // front | side | rear
    }

    [Serializable]
    public class FencePlan
    {
        public List<FenceRun> runs = new List<FenceRun>();
    }

    [Serializable]
    public class PropPlacement
    {
        public string piece;
        public Vector2 pos;
        public float yaw;
        public string material;    // optional override for a role (e.g. cart lid)
    }

    [Serializable]
    public class BackyardPlan
    {
        public string lawn = "Lawn_Worn";
        public LotRect patio;
        public bool hasPatio;
        public List<PropPlacement> props = new List<PropPlacement>();
        public List<PlantPlacement> plants = new List<PlantPlacement>();
        public List<Vector2> clothesline = new List<Vector2>();
        public List<PlantPlacement> edge = new List<PlantPlacement>();
    }

    [Serializable]
    public class ValidationIssue
    {
        public IssueSeverity severity;
        public string rule;
        public string message;
        [Tooltip("Where the problem is (lot space), so the editor can frame it.")]
        public bool hasLocation;
        public Vector3 location;
        public float radius = 2f;

        public ValidationIssue(IssueSeverity s, string rule, string msg) { severity = s; this.rule = rule; message = msg; }

        /// <summary>Attach a lot-space location (and framing radius) to the issue.</summary>
        public ValidationIssue At(Vector3 lotPos, float frameRadius = 2f)
        {
            hasLocation = true;
            location = lotPos;
            radius = frameRadius;
            return this;
        }

        public override string ToString() => $"[{severity}] {rule}: {message}";
    }
}
