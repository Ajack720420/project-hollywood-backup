using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// In a map the party drove to from the OPEN WORLD (HangoutWorldLayout), the gate they arrived by stands open with an
    /// OPEN WORLD sign over it. Walking (or driving) out through it starts the trip back (MatchStateNetwork.World). Added
    /// at runtime on every peer, and only in hangouts hosted as the open world: matches and single-map hangouts never get
    /// one, and the map scene itself is never changed. Destroying it locks the gate again.
    /// </summary>
    public sealed class WorldExitGate : MonoBehaviour
    {
        public static WorldExitGate Active { get; private set; }

        public string mapScene;
        public int road;
        /// <summary>The gate's centre on the fence line (y = 0, as the frames give it) and the way into the map.</summary>
        public Vector3 gate, inward;
        private PerimeterGates.Opening _opening;
        private Vector3 _arrival; private bool _arrivalFound;

        /// <summary>
        /// The trigger in the opened doorway (from a metre inside the fence line to a few metres out): centre, yaw (facing out
        /// of the map) and half size. The doorway is the one place every map keeps walkable; what lies further out (walls,
        /// woods, banks) differs from map to map. Its floor is the doorway's.
        /// </summary>
        public Vector3 TriggerCentre
        {
            get
            {
                var at = gate - inward * HangoutWorldLayout.ExitTriggerOut;
                return new Vector3(at.x, DoorwayFloor + HangoutWorldLayout.ExitTriggerHalf.y, at.z);
            }
        }
        public float TriggerYaw => Mathf.Atan2(-inward.x, -inward.z) * Mathf.Rad2Deg;
        public Vector3 TriggerHalf => HangoutWorldLayout.ExitTriggerHalf;
        /// <summary>Where arrivals stand: inside the gate, facing into the map.</summary>
        public float ArrivalYaw => Mathf.Atan2(inward.x, inward.z) * Mathf.Rad2Deg;

        public bool Contains(Vector3 point) => WorldTripRules.InBox(point, TriggerCentre, TriggerYaw, TriggerHalf);

        /// <summary>The map's exit gate (the one nearest HangoutWorldLayout.MapExit), opened. Null when the map has no gate there.</summary>
        public static WorldExitGate Create(string scene)
        {
            var road = HangoutWorldLayout.RoadTo(scene);
            if (road == null) return null;
            if (!PerimeterGates.Nearest(HangoutWorldLayout.MapExit(scene), 40f, out var gate))
            {
                Debug.LogWarning($"[OpenWorld] {scene}: no perimeter gate near {HangoutWorldLayout.MapExit(scene)}; no way back out");
                return null;
            }
            var go = new GameObject("Open world exit gate");
            var exit = go.AddComponent<WorldExitGate>();
            exit.mapScene = scene; exit.road = road.index; exit.gate = gate; exit.inward = PerimeterGates.Inward(gate);
            exit.Open();
            return exit;
        }

        private void Awake() => Active = this;

        private void OnDestroy()
        {
            PerimeterGates.Restore(_opening);
            _opening = null;
            if (Active == this) Active = null;
        }

        private void Open()
        {
            _opening = PerimeterGates.Open(gate, transform);
            BuildSign();
        }

        /// <summary>Where the arrivals' ring is centred: open floor inside the gate (searched outward in rings), facing in.</summary>
        public Vector3 ArrivalPoint
        {
            get
            {
                if (_arrivalFound) return _arrival;
                _arrivalFound = true;
                var centre = gate + inward * HangoutWorldLayout.ArrivalInside;
                _arrival = GroundAt(centre);
                for (int ring = 0; ring < 6; ring++)
                {
                    int around = ring == 0 ? 1 : 8;
                    for (int k = 0; k < around; k++)
                    {
                        var probe = centre + Quaternion.Euler(0f, k * 45f, 0f) * Vector3.forward * (ring * 2.5f);
                        var at = GroundAt(probe);
                        if (GameplayPhysics.CanOccupy(at + Vector3.up * .05f, 1.8f, .4f, null)) { _arrival = at; return _arrival; }
                    }
                }
                return _arrival;
            }
        }

        // The floor in the doorway: the lowest surface under the gate's centre, so a tree crown, an arch or the top of a wall
        // over it never counts.
        private float DoorwayFloor
        {
            get
            {
                if (_floorFound) return _floor;
                _floorFound = true; _floor = .05f;
                var hits = Physics.RaycastAll(new Vector3(gate.x, gate.y + 30f, gate.z), Vector3.down, 80f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                bool any = false;
                foreach (var hit in hits)
                {
                    if (hit.collider.transform.IsChildOf(transform)) continue;
                    if (!any || hit.point.y < _floor) { _floor = hit.point.y; any = true; }
                }
                _floor += .05f;
                return _floor;
            }
        }
        private float _floor; private bool _floorFound;

        private static Vector3 GroundAt(Vector3 p)
        {
            if (Physics.Raycast(new Vector3(p.x, p.y + 30f, p.z), Vector3.down, out var hit, 60f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                return hit.point + Vector3.up * .05f;
            return new Vector3(p.x, .05f, p.z);
        }

        // An OPEN WORLD board over the gate, lit, readable from inside the map, and a glow in the doorway.
        private void BuildSign()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            var road = HangoutWorldLayout.Roads[this.road];
            var root = new GameObject("Open world sign");
            root.transform.SetParent(transform, false);
            float ground = DoorwayFloor;
            root.transform.SetPositionAndRotation(new Vector3(gate.x, ground + 6.6f, gate.z) + inward * .4f, Quaternion.LookRotation(-inward));
            var board = ReceiptWorldPresenter.Mat("OpenWorldBoard", new Color(.06f, .07f, .06f));
            var trim = ReceiptWorldPresenter.Mat("OpenWorldTrim", new Color(.85f, .7f, .3f));
            ReceiptWorldPresenter.Part(root.transform, "Board", PrimitiveType.Cube, new Vector3(0f, 0f, .05f), new Vector3(6.2f, 1.5f, .08f), board);
            ReceiptWorldPresenter.Part(root.transform, "Trim", PrimitiveType.Cube, new Vector3(0f, -.78f, .04f), new Vector3(6.3f, .07f, .1f), trim);
            ReceiptWorldPresenter.Part(root.transform, "Trim", PrimitiveType.Cube, new Vector3(0f, .78f, .04f), new Vector3(6.3f, .07f, .1f), trim);
            ReceiptWorldPresenter.Sign(root.transform, "OPEN WORLD  →", new Vector3(0f, .22f, 0f), .085f, new Color(.98f, .86f, .42f));
            ReceiptWorldPresenter.Sign(root.transform, road.name + " · FOUR CORNERS", new Vector3(0f, -.32f, 0f), .042f, new Color(.92f, .92f, .9f));
            // Lit from below so it reads at night, and a warm glow in the doorway to draw people to it.
            var lamp = new GameObject("Open world sign light").AddComponent<Light>();
            lamp.transform.SetParent(root.transform, false);
            lamp.transform.localPosition = new Vector3(0f, -1.6f, -1.4f);
            lamp.type = LightType.Point; lamp.range = 9f; lamp.intensity = 2.4f; lamp.color = new Color(1f, .86f, .6f); lamp.shadows = LightShadows.None;
            var glow = new GameObject("Open world doorway glow").AddComponent<Light>();
            glow.transform.SetParent(transform, false);
            glow.transform.position = new Vector3(gate.x, ground + 2.5f, gate.z) - inward * 4f;
            glow.type = LightType.Point; glow.range = 12f; glow.intensity = 1.6f; glow.color = new Color(1f, .9f, .7f); glow.shadows = LightShadows.None;
        }
    }
}
