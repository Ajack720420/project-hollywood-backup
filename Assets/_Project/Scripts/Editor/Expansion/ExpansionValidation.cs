#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using static ProjectHollywood.Editor.Expansion.ExpansionLayout;

namespace ProjectHollywood.Editor.Expansion
{
    // Edit-mode verification of the saved expanded district against its real collision.
    public static class ExpansionValidation
    {
        const float Sprint = 5.25f;
        static readonly StringBuilder Out = new StringBuilder();
        static readonly List<string> Failures = new List<string>();
        static Vector3 _start;

        [MenuItem("ProjectHollywood/Detroit expansion/Validate saved district")]
        public static void Run()
        {
            Out.Clear(); Failures.Clear();
            EditorSceneManager.OpenScene(ExpansionBuilder.ScenePath, OpenSceneMode.Single);
            Physics.SyncTransforms();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var data = BotNavigationWorld.BuildCollisionData() ?? throw new InvalidOperationException("No collision navigation");
            var registration = NavMesh.AddNavMeshData(data);
            Line($"Navigation built from saved collision in {watch.Elapsed.TotalSeconds:F0} s");
            try
            {
                var match = UnityEngine.Object.FindFirstObjectByType<MatchStateNetwork>();
                if (!NavMesh.SamplePosition(match.hunterSpawnPoints[0].position, out var s, .8f, NavMesh.AllAreas)) Fail("Hunter spawn 1 is off navigation");
                _start = s.position;
                Spawns(match);
                Destinations();
                Routes();
                Doors();
                Hiding();
                ShopItems();
                Objectives();
                PerimeterChecks();
                Stats();
            }
            finally { registration.Remove(); UnityEngine.Object.DestroyImmediate(data); }
            Out.Insert(0, $"Detroit expansion validation {DateTime.Now:u}\nFAILURES: {Failures.Count}\n" + string.Join("\n", Failures.Select(f => "  - " + f)) + "\n\n");
            Directory.CreateDirectory(ExpansionBuilder.Report);
            File.WriteAllText(ExpansionBuilder.Report + "/validation.txt", Out.ToString());
            Debug.Log($"[ExpansionValidation] {Failures.Count} failures\n" + string.Join("\n", Failures));
        }

        static void Line(string s) => Out.AppendLine(s);
        static void Fail(string s) { Failures.Add(s); Out.AppendLine("FAIL " + s); }

        static bool Reach(Vector3 from, Vector3 to, out float length, out NavMeshPath path, float sample = .8f)
        {
            path = new NavMeshPath(); length = 0;
            if (!NavMesh.SamplePosition(from, out var a, sample, NavMesh.AllAreas) || !NavMesh.SamplePosition(to, out var b, sample, NavMesh.AllAreas)) return false;
            if (Mathf.Abs(b.position.y - to.y) > .6f) return false;
            if (!NavMesh.CalculatePath(a.position, b.position, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete) return false;
            length = BotNavigationWorld.Length(path); return true;
        }

        static Vector3 Floor(Vector3 p) => ExpansionBuilder.FloorBelow(p + Vector3.up * 1.0f) + Vector3.up * .05f;

        static void Check(string name, Vector3 point, bool required = true)
        {
            bool ok = Reach(_start, point, out float length, out _);
            Line($"  {(ok ? "ok  " : "MISS")} {name} at {point:F1}  path {length:F0} m ({length / Sprint:F0} s sprint)");
            if (!ok && required) Fail("Unreachable from hunter spawn: " + name);
        }

        static void Spawns(MatchStateNetwork match)
        {
            Line("SPAWNS");
            foreach (var t in match.hunterSpawnPoints.Concat(match.survivorSpawnPoints))
            {
                bool inside = InsidePerimeter(new Vector2(t.position.x, t.position.z));
                bool clear = GameplayPhysics.CanOccupy(t.position, 1.8f, .38f, null);
                Check(t.name + (inside ? "" : " OUTSIDE PERIMETER") + (clear ? "" : " OBSTRUCTED"), t.position);
                if (!inside) Fail(t.name + " outside perimeter"); if (!clear) Fail(t.name + " obstructed");
            }
        }

        static Transform Mansion => GameObject.Find(ExpansionMansion.RootName).transform;
        // Mansion floors are known exactly (ground -3.6, upper 1.4, lower -10.2 in source units).
        static Vector3 MS(float x, float y, float z) => Mansion.TransformPoint(new Vector3(x, y + .05f, z));
        static Vector3 RS(float x, float z) => Floor(ExpansionRestaurant.Local(x, z, 0));
        static Vector3 SS(float x, float z) => Floor(ExpansionStore.Local(x, z, 0));

        static void Destinations()
        {
            Line("DESTINATIONS (path from hunter spawn 1)");
            Check("Restaurant front sidewalk", Floor(new Vector3(59.5f, 0, 22)));
            Check("Restaurant dining room", RS(4.5f, -5.5f));
            Check("Restaurant behind counter", RS(0, -11.5f));
            Check("Restaurant kitchen", RS(-2f, -14.4f));
            Check("Restaurant rear yard", Floor(new Vector3(83, 0, 20)));
            Check("Restaurant side alley", Floor(new Vector3(70, 0, 12)));
            Check("Store front walk", Floor(new Vector3(59.6f, 0, -30)));
            Check("Store checkouts", SS(-3.5f, 7.2f));
            Check("Store cross aisle", SS(-5f, 13.8f));
            Check("Store cooler aisle", SS(-13f, 12f));
            Check("Store apparel corner", SS(9f, 14f));
            Check("Store stockroom (west)", SS(-12f, 25.5f));
            Check("Store stockroom (east, shutter)", SS(2.5f, 23.8f));
            Check("Store security nook", SS(10f, 24f));
            Check("Store loading court", Floor(new Vector3(94, 0, -31)));
            Check("Service court north", Floor(new Vector3(98, 0, 30)));
            Check("North service lane", Floor(new Vector3(70, 0, 36)));
            Check("Mansion forecourt", Floor(new Vector3(10, 0, 50)));
            Check("Mansion foyer", MS(-17, -3.6f, 28));
            Check("Mansion main hall", MS(-20, -3.6f, 12));
            Check("Mansion game room (arcade)", MS(-34, -3.6f, -11));
            Check("Mansion dining wing", MS(-56, -3.6f, 20));
            Check("Mansion home gym", MS(-75, -3.6f, 24));
            Check("Mansion kitchen", MS(-41, -3.6f, 38));
            Check("Mansion west wing", MS(-64, -3.6f, 10));
            Check("Mansion upstairs bedroom", MS(-44, 1.4f, 12));
            Check("Mansion upstairs bath", MS(-46, 1.4f, 26));
            Check("Mansion balcony", MS(-32, 1.4f, 9));
            Check("Mansion lower level", MS(-42, -10.2f, 28));
            Check("Mansion stair landing", MS(-30.5f, -6.2f, 24f));
            Check("Mansion east garden", Floor(new Vector3(48, 0, 96)));
            Check("Mansion west garden", Floor(new Vector3(-38, 0, 100)));
            Check("Mansion rear walk", Floor(new Vector3(10, 0, 135)));
            // ClubPass restores the basement venue. Its corridor and dance floor must be reachable.
            if (GameObject.Find(ClubPass.RootName))
            {
                Check("Mansion club corridor", MS(-50, -9.85f, 22));
                Check("Mansion club dance floor", MS(-92, -10.99f, 12.2f));
                Check("Mansion club north lounge", MS(-80, -10.04f, 32));
                Check("Mansion club south lounge", MS(-80, -10.04f, -7));
            }
        }

        static float PathLength(Vector3 a, Vector3 b) => Reach(a, b, out float l, out _) ? l : float.PositiveInfinity;

        static bool AvoidsRect(NavMeshPath path, Rect r)
        {
            var c = path.corners;
            for (int i = 1; i < c.Length; i++)
                for (int k = 0; k <= 10; k++)
                {
                    var p = Vector3.Lerp(c[i - 1], c[i], k / 10f);
                    if (r.Contains(new Vector2(p.x, p.z))) return false;
                }
            return true;
        }

        static void Routes()
        {
            Line("ROUTES AND ALTERNATES");
            Vector3 hub = Floor(new Vector3(0, 0, 0)), restFront = Floor(new Vector3(59.5f, 0, 22)), rest = RS(0, -6.5f), rear = Floor(new Vector3(83, 0, 20));
            Vector3 storeFront = Floor(new Vector3(59.6f, 0, -30)), stock = SS(-9f, 25.3f), loading = Floor(new Vector3(94, 0, -31)), mansionDoor = Floor(new Vector3(21.5f, 0, 54.5f));
            foreach (var (a, an, b, bn) in new[] { (hub, "hub street", restFront, "restaurant entrance"), (hub, "hub street", storeFront, "store entrance"), (hub, "hub street", mansionDoor, "mansion front door"),
                (restFront, "restaurant entrance", storeFront, "store entrance"), (rear, "restaurant rear door", MS(-41, -3.6f, 38), "mansion kitchen"), (loading, "store loading door", rear, "restaurant rear door"),
                (Floor(new Vector3(30, 0, 41.5f)), "north alley", mansionDoor, "mansion front door") })
            {
                float l = PathLength(a, b);
                Line($"  {an} -> {bn}: {l:F0} m ({l / Sprint:F0} s sprint)");
                if (float.IsInfinity(l)) Fail($"No route {an} -> {bn}");
            }
            // Restaurant: chase route through the building and the alternate outside loop.
            var restRect = R(61.1f, 14.1f, 77.0f, 31.9f); // the restaurant's built footprint
            if (Reach(rest, rear, out float through, out var p1)) Line($"  restaurant dining -> rear yard through kitchen: {through:F0} m");
            else Fail("Restaurant dining cannot reach the rear yard through the kitchen");
            float l1 = 0, l2 = 0;
            bool outside = Reach(restFront, Floor(new Vector3(70, 0, 12)), out l1, out var o1) && AvoidsRect(o1, restRect) &&
                Reach(Floor(new Vector3(70, 0, 12)), rear, out l2, out var o2) && AvoidsRect(o2, restRect);
            Line($"  restaurant front -> side alley -> rear yard outside the building: {(outside ? (l1 + l2).ToString("F0") + " m" : "MISSING")}");
            if (!outside) Fail("Restaurant has no outside alternate loop");
            // Stockroom: two separated sales-floor connections plus the loading door.
            foreach (var (a, b, name) in new[] { (SS(-11, 18.8f), SS(-11, 21.4f), "stockroom door (x -11)"), (SS(10, 18.8f), SS(10, 21.4f), "nook doorway (x 10)"),
                (SS(7.2f, 24f), SS(4.8f, 24f), "nook/stockroom opening"), (SS(-1, 26.6f), Floor(new Vector3(90.4f, 0, -29f)), "loading door (x -1)") })
            {
                bool ok = Reach(a, b, out float l, out _) && l < 4.5f;
                Line($"  stockroom connection {name}: {(ok ? "ok " + l.ToString("F1") + " m" : "FAILED " + l.ToString("F1"))}");
                if (!ok) Fail("Stockroom connection blocked: " + name);
            }
            float viaDoor = PathLength(SS(-5, 13.8f), SS(-11, 21.4f)), viaNook = PathLength(SS(8, 13.8f), SS(4.8f, 24f));
            Line($"  sales floor -> stockroom via door {viaDoor:F0} m, via nook {viaNook:F0} m");
        }

        // Closed leaves must block a capsule; open leaves must pass it and clear other geometry.
        static void Doors()
        {
            Line("DOORS");
            var doors = UnityEngine.Object.FindObjectsByType<DoorInteractable>().Where(d => d.GetComponentInParent<Transform>() &&
                (d.transform.IsChildOf(Mansion) || d.name.StartsWith("Combover") || d.name.StartsWith("Wal-Debt"))).ToList();
            Line($"  {doors.Count} expansion doors");
            var go = new GameObject("Door sweep capsule"); var cc = go.AddComponent<CharacterController>(); cc.height = 1.8f; cc.radius = .38f; cc.center = Vector3.up * .9f; cc.stepOffset = .4f; cc.skinWidth = .08f;
            try
            {
                foreach (var door in doors)
                {
                    var box = door.blockingCollider; var pivot = door.hingePivot; var closed = pivot.localRotation;
                    var centre = box.bounds.center; var normal = Vector3.Cross(Vector3.up, (centre - pivot.position).normalized); normal.y = 0; normal.Normalize();
                    float floorY = ExpansionBuilder.FloorBelow(centre + Vector3.up * .5f).y;
                    Vector3 Mid() { var c = centre; c.y = floorY + .05f; return c; }
                    float Sweep(Vector3 dir)
                    {
                        var start = Mid() - dir * 1.25f;
                        cc.enabled = false; go.transform.position = start; cc.enabled = true; Physics.SyncTransforms();
                        for (int i = 0; i < 30; i++) cc.Move(dir * (2.5f / 30) + Vector3.down * .05f);
                        return Vector3.Dot(go.transform.position - start, dir);
                    }
                    float closedTravel = Mathf.Max(Sweep(normal), Sweep(-normal));
                    pivot.localRotation = closed * Quaternion.Euler(0, door.openAngleYaw, 0); Physics.SyncTransforms();
                    float openTravel = Mathf.Min(Sweep(normal), Sweep(-normal));
                    var b = box.bounds; var overlaps = Physics.OverlapBox(b.center, b.extents * .8f, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore)
                        .Where(c => c != box && !c.transform.IsChildOf(door.transform) && c.bounds.size.y > .3f && c.bounds.max.y > floorY + .25f).Select(c => c.name).Distinct().ToArray();
                    pivot.localRotation = closed; Physics.SyncTransforms();
                    bool blocks = closedTravel < 1.1f, passes = openTravel >= 1.75f; // open: at least 0.5 m past the door plane
                    bool reach = Reach(_start, Mid() + normal * 1.0f, out _, out _) && Reach(_start, Mid() - normal * 1.0f, out _, out _);
                    Line($"  {(blocks && passes && reach ? "ok  " : "FAIL")} {door.name}: closed travel {closedTravel:F2} m, open travel {openTravel:F2} m, both sides reachable {reach}, open leaf overlaps [{string.Join(", ", overlaps)}]");
                    if (!blocks) Fail(door.name + " does not block when closed");
                    if (!passes) Fail(door.name + " does not pass a capsule when open");
                    if (!reach) Fail(door.name + " side unreachable");
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }

        static void Hiding()
        {
            Line("HIDING SPOTS");
            foreach (var spot in UnityEngine.Object.FindObjectsByType<HidingSpotInteractable>())
            {
                bool clear = GameplayPhysics.CanOccupy(spot.entryPoint.position, 1.8f, .38f, null);
                bool reach = Reach(_start, spot.entryPoint.position, out float l, out _);
                bool inReach = Vector3.Distance(spot.entryPoint.position, spot.transform.position) < 2.6f;
                int exits = 0;
                for (int ring = 0; ring <= 2; ring++) for (int i = 0; i < (ring == 0 ? 1 : 8); i++)
                {
                    float a = i * Mathf.PI / 4; var c = spot.entryPoint.position + (spot.transform.right * Mathf.Sin(a) + spot.transform.forward * Mathf.Cos(a)) * ring * .9f;
                    if (GameplayPhysics.CanOccupy(c, 1.8f, .38f, null)) exits++;
                }
                bool ok = clear && reach && inReach && exits > 0;
                Line($"  {(ok ? "ok  " : "FAIL")} {spot.spotDisplayName}: entry clear {clear}, hunter path {l:F0} m, interact range {inReach}, safe exits {exits}");
                if (!ok) Fail("Hiding spot problem: " + spot.spotDisplayName);
            }
        }

        // Restaurant and store items: reachable on navigation, within pickup range of that floor point, inside the fence.
        static void ShopItems()
        {
            Line("SHOP ITEMS");
            var items = UnityEngine.Object.FindObjectsByType<WorldItemPickup>().Where(p => UniqueItemRules.IsUnique(p.itemType)).OrderBy(p => p.name).ToList();
            foreach (var pickup in items)
            {
                var p = pickup.transform.position;
                var floor = ExpansionBuilder.FloorBelow(p + Vector3.up * .2f);
                float length = 0;
                bool onNav = NavMesh.SamplePosition(floor, out var hit, 1.2f, NavMesh.AllAreas) && Mathf.Abs(hit.position.y - floor.y) < .5f;
                bool reach = onNav && Reach(_start, hit.position, out length, out _);
                bool inRange = onNav && Vector3.Distance(hit.position, p) < 2.4f;
                bool inside = InsidePerimeter(new Vector2(p.x, p.z));
                bool ok = reach && inRange && inside && pickup.respawnSeconds >= UniqueItemRules.RespawnSeconds;
                Line($"  {(ok ? "ok  " : "FAIL")} {pickup.name} ({pickup.itemType}) at {p:F1}: hunter path {length:F0} m, pickup range {inRange}, inside {inside}, respawn {pickup.respawnSeconds:F0} s");
                if (!ok) Fail("Shop item problem: " + pickup.name);
            }
            if (items.Count != 5) Fail($"Expected 5 shop items (spatula, cooking oil, 2 energy drinks, helmet), found {items.Count}");
            var stations = UnityEngine.Object.FindObjectsByType<HunterStationInteractable>().OrderBy(s => s.name).ToList();
            foreach (var station in stations)
            {
                var p = station.transform.position; float length = 0;
                // The hunter must be able to stand within the 2.6 m use range on walkable floor.
                bool onNav = NavMesh.SamplePosition(p, out var hit, 1.8f, NavMesh.AllAreas) && Mathf.Abs(hit.position.y - p.y) < .5f;
                bool ok = onNav && Reach(_start, hit.position, out length, out _) && Vector3.Distance(hit.position, p) < 2.2f;
                Line($"  {(ok ? "ok  " : "FAIL")} {station.name} ({station.station}): hunter path {length:F0} m");
                if (!ok) Fail("Hunter station unreachable: " + station.name);
            }
            if (stations.Count != 2) Fail($"Expected 2 hunter stations (CCTV, deep fryer), found {stations.Count}");
        }

        static void Objectives()
        {
            Line("OBJECTIVE / GADGET CANDIDATES");
            for (int i = 1; i <= 16; i++)
                foreach (var prefix in new[] { "Interior_", "Yard_" })
                {
                    var m = GameObject.Find(prefix + i);
                    if (!m) { Fail("Missing marker " + prefix + i); continue; }
                    bool inside = InsidePerimeter(new Vector2(m.transform.position.x, m.transform.position.z));
                    bool on = NavMesh.SamplePosition(m.transform.position, out var hit, 1.5f, NavMesh.AllAreas) && Mathf.Abs(hit.position.y - m.transform.position.y) < .6f;
                    Check(m.name + (inside ? "" : " OUTSIDE") + (on ? "" : " OFF-NAV"), m.transform.position);
                    if (!inside || !on) Fail("Bad objective marker " + m.name);
                }
            var gates = ReceiptWorldPresenter.FindGates();
            Line($"  raid gates discovered: {string.Join(", ", gates.Select(g => g.ToString("F0")))}");
            if (gates.Count != 2 || !gates.Any(g => Mathf.Abs(g.x - 110) < 1)) Fail("Raid gates not discovered at west and new east fence");
            foreach (var g in gates)
            {
                var inward = -g; inward.y = 0; inward.Normalize();
                var escape = g + inward * 2.5f;
                Check("Escape point inside gate " + g.ToString("F0"), Floor(escape));
                var boundary = GameObject.Find(ExpansionSite.PerimeterRoot).GetComponentsInChildren<BoxCollider>().Where(b => b.name == "Solid continuous boundary")
                    .OrderBy(b => Vector3.Distance(b.transform.position, g + Vector3.up * b.transform.position.y)).First();
                float d = Vector3.Distance(boundary.transform.position, g + Vector3.up * boundary.transform.position.y);
                Line($"  gate {g:F0}: nearest continuous boundary centre {d:F1} m away (breach split needs < 6)");
                if (d >= 6) Fail("Gate boundary cannot be split at " + g);
            }
        }

        static void PerimeterChecks()
        {
            Line("PERIMETER");
            int probes = 0, leaks = 0;
            for (int i = 0; i < ExpansionLayout.Perimeter.Length; i++)
            {
                var a = ExpansionLayout.Perimeter[i]; var b = ExpansionLayout.Perimeter[(i + 1) % ExpansionLayout.Perimeter.Length];
                var dir = (b - a).normalized; var outward = new Vector2(dir.y, -dir.x); // inside is to the left of a CCW run
                for (float t = 1.5f; t < (b - a).magnitude; t += 3)
                {
                    var p2 = a + dir * t + outward * 2.2f; var p = new Vector3(p2.x, 0, p2.y);
                    if (!NavMesh.SamplePosition(p + Vector3.up * 2, out var hit, 3f, NavMesh.AllAreas)) continue;
                    if (InsidePerimeter(new Vector2(hit.position.x, hit.position.z))) continue;
                    probes++;
                    if (Reach(_start, hit.position, out _, out _, 1f)) { leaks++; Fail("Perimeter leak to " + hit.position.ToString("F1")); }
                }
            }
            Line($"  outside-fence navigation probes: {probes}, reachable from inside: {leaks}");
            // No retained boundary collider may cut a new parcel.
            foreach (var box in GameObject.Find(ExpansionSite.PerimeterRoot).GetComponentsInChildren<BoxCollider>().Where(b => b.name == "Solid continuous boundary"))
            {
                var bb = box.bounds; var r = Rect.MinMaxRect(bb.min.x, bb.min.z, bb.max.x, bb.max.z);
                foreach (var z in new[] { SpurRoad, Parking, ServiceCourt, StoreLot, RestaurantLot, NorthLane, SouthLane, MansionFootprint, MansionForecourt, GardenLink, RestaurantAlley })
                    if (z.Overlaps(Grow(r, -.5f))) Fail($"Boundary {box.transform.parent.name} cuts parcel {z}");
            }
            int segments = GameObject.Find(ExpansionSite.PerimeterRoot).GetComponentsInChildren<BoxCollider>().Count(b => b.name == "Solid continuous boundary");
            Line($"  continuous boundary segments: {segments}");
        }

        static void Stats()
        {
            var hashField = typeof(Unity.Netcode.NetworkObject).GetField("GlobalObjectIdHash", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            var ids = UnityEngine.Object.FindObjectsByType<Unity.Netcode.NetworkObject>(FindObjectsInactive.Include).Select(n => (uint)hashField.GetValue(n)).ToList();
            bool unique = ids.All(i => i != 0) && ids.Distinct().Count() == ids.Count;
            Line($"NETWORK IDS: {ids.Count} in-scene NetworkObjects, saved GlobalObjectIdHash values unique and non-zero: {unique}");
            if (!unique) Fail("Duplicate or zero in-scene NetworkObject ids in the saved scene");
            Line("SCENE STATS");
            var lights = UnityEngine.Object.FindObjectsByType<Light>();
            Line($"  lights {lights.Length} (shadowed {lights.Count(l => l.shadows != LightShadows.None)}), renderers {UnityEngine.Object.FindObjectsByType<Renderer>().Length}, LOD groups {UnityEngine.Object.FindObjectsByType<LODGroup>().Length}, colliders {UnityEngine.Object.FindObjectsByType<Collider>().Length}, network objects {UnityEngine.Object.FindObjectsByType<Unity.Netcode.NetworkObject>().Length}");
            foreach (var name in new[] { ExpansionMansion.RootName, ExpansionRestaurant.RootName, ExpansionStore.RootName, ExpansionBuilder.SiteRoot })
            {
                var root = GameObject.Find(name); if (!root) { Fail("Missing root " + name); continue; }
                long tris = 0; int rend = 0;
                foreach (var r in root.GetComponentsInChildren<MeshRenderer>())
                {
                    var lod = r.GetComponentInParent<LODGroup>();
                    if (lod) { var lods = lod.GetLODs(); if (lods.Length > 0 && !lods[0].renderers.Contains(r)) continue; }
                    var f = r.GetComponent<MeshFilter>(); if (!f || !f.sharedMesh) continue;
                    rend++; for (int s = 0; s < f.sharedMesh.subMeshCount; s++) tris += f.sharedMesh.GetIndexCount(s) / 3;
                }
                Line($"  {name}: {rend} near-LOD renderers, {tris / 1000} k triangles at full detail, lights {root.GetComponentsInChildren<Light>().Length}");
            }
        }
    }
}
#endif
