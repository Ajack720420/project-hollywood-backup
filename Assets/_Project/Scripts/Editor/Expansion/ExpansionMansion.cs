#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using ProjectHollywood.Audio;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using ProjectHollywood.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using static ProjectHollywood.Editor.Expansion.ExpansionKit;
using static ProjectHollywood.Editor.Expansion.ExpansionLayout;

namespace ProjectHollywood.Editor.Expansion
{
    // Brings the game's original recovered mansion (building + interior) from Mansion.unity into Detroit at 1:1.
    // Excluded: estate terrace/garden/hedges/gate, the underground club, the standalone gym compound, landscape,
    // sky, cameras, lights, match/HUD objects and the placeholder hiding cubes.
    public static class ExpansionMansion
    {
        public const string RootName = "10 Original mansion — recovered architecture and interior";
        public static readonly List<string> Log = new List<string>();
        static readonly string[] IncludedPackages = { "Millionaire_Mansions", "RetroArcade", "Fitness" };
        static readonly string[] ExcludedMeshes = { "SM_Veg_Hedge", "SM_Garden_", "SM_Structure_Wall", "SM_Structure_Stairs", "SM_Mansion_01_Gate", "SM_Veg_PalmTree" };
        static readonly string[] DoorMeshes = { "SM_Mansion_02_B_Door", "SM_Mansion_02_B_Door_Glass", "SM_Mansion_01_Int_Door_01", "SM_FrontDoor", "SM_OfficeDoor" };

        public static Transform Build(Transform gameplay)
        {
            var source = EditorSceneManager.OpenScene("Assets/_Project/Scenes/Mansion.unity", OpenSceneMode.Additive);
            Transform root;
            try
            {
                var env = source.GetRootGameObjects().First(g => g.name == "Original_Mansion_Environment").transform;
                root = new GameObject(RootName).transform;
                root.SetPositionAndRotation(MansionOffset, Quaternion.Euler(0, MansionYaw, 0));
                root.gameObject.AddComponent<IndoorShelter>();
                var architecture = Group(root, "Recovered mansion pieces (source frame)");
                int copied = 0, skipped = 0;
                foreach (Transform piece in env)
                {
                    // Door leaves already sit inside the project's networked RecoveredDoor_* wrappers.
                    var info = piece.GetComponentInChildren<RecoveredPlacementInfo>(true);
                    var filter = info ? info.GetComponent<MeshFilter>() : null;
                    if (!info || !filter || !filter.sharedMesh || !Include(info, filter.sharedMesh.name, info.transform)) { skipped++; continue; }
                    var copy = UnityEngine.Object.Instantiate(piece.gameObject, architecture, false);
                    copy.name = piece.name; copied++;
                }
                Log.Add($"Mansion: copied {copied} recovered pieces at 1:1 (yaw {MansionYaw}, offset {MansionOffset}); left out {skipped} estate/club/gym/landscape pieces");
            }
            finally { EditorSceneManager.CloseScene(source, true); }
            // Tiny loose props (pool and basket balls, glasses, bottles) keep their looks but lose collision:
            // they snag the character controller and block doorways in the arcade.
            int loose = 0;
            foreach (var c in root.GetComponentsInChildren<MeshCollider>(true))
            {
                var rr = c.GetComponent<Renderer>(); if (!rr || c.GetComponentInParent<DoorInteractable>()) continue;
                var size = rr.bounds.size;
                // Rugs are flat floor decor: their raised edges catch the controller's step-up under low headers.
                bool rug = c.sharedMesh && c.sharedMesh.name.Contains("Rug") && size.y < .1f;
                if (Mathf.Max(size.x, size.y, size.z) < .45f || rug) { UnityEngine.Object.DestroyImmediate(c); loose++; }
            }
            Log.Add($"Mansion: removed collision from {loose} small loose props and flat rugs");
            Physics.SyncTransforms();
            SealClubCorridor(root);
            Doors(root);
            Furnish(root, gameplay);
            return root;
        }

        static bool Include(RecoveredPlacementInfo info, string mesh, Transform piece)
        {
            if (info.sourceHidden || info.sourceEditorOnly || info.sourceClass != "StaticMeshComponent") return false;
            string package = info.sourcePackage ?? "";
            if (!IncludedPackages.Any(p => package.Contains(p))) return false;
            if (ExcludedMeshes.Any(m => mesh.StartsWith(m))) return false;
            var r = piece.GetComponent<Renderer>(); if (!r) return false;
            var c = r.bounds.center;
            // Large estate pieces outside the building envelope are excluded by their centre.
            return MansionSourceEnvelope.Contains(c) && r.bounds.size.x < 40 && r.bounds.size.z < 40;
        }

        // The mansion's lower-level H room originally opened into the club corridor (club excluded). Close it
        // with a wall in the mansion's own interior finish.
        static void SealClubCorridor(Transform root)
        {
            var wall = root.GetComponentsInChildren<MeshRenderer>().FirstOrDefault(r => r.name.Contains("SM_Mansion_Wall_Int_01"));
            var material = wall ? wall.sharedMaterial : Lib("Stucco_White_V0");
            var seal = Block(root, "Lower level seal where the excluded club corridor joined", new Vector3(-46.05f, -7.1f, 22.5f), new Vector3(.3f, 6.4f, 13f), material, true, 2);
            seal.transform.localRotation = Quaternion.identity;
            Log.Add("Mansion: sealed the lower-level club corridor opening (source x=-46, z 16-29)");
        }

        // ---------- Doors ----------

        // The copied RecoveredDoor_* wrappers keep the original leaves, hinge pivots and network identity.
        // Correct the one leaf that was saved ajar into its closed pose and choose a clear swing side.
        static void Doors(Transform root)
        {
            Vector3 centre = root.TransformPoint(new Vector3(-48, -3.6f, 15));
            int count = 0, decorative = 0, cleared = 0;
            var capsule = SweepCapsule();
            bool Pass(Vector3 mid, Vector3 dir) => Sweep(capsule, mid, dir) >= 1.75f; // at least 0.5 m past the door plane
            try
            {
            foreach (var door in root.GetComponentsInChildren<DoorInteractable>(true).ToArray())
            {
                var mf = door.hingePivot.GetComponentInChildren<MeshFilter>(); var lb = mf.sharedMesh.bounds;
                var hinge = door.hingePivot.position;
                var leafCentre = mf.transform.TransformPoint(lb.center);
                var along = leafCentre - hinge; along.y = 0;
                float width = along.magnitude * 2; along.Normalize();
                float height = lb.size.y * mf.transform.lossyScale.y;
                var closed = ClosedDirection(root, door.blockingCollider, hinge, along, width);
                if (Vector3.Angle(along, closed) > .5f)
                {
                    var turn = Quaternion.FromToRotation(along, closed);
                    door.transform.SetPositionAndRotation(hinge + turn * (door.transform.position - hinge), turn * door.transform.rotation);
                    Log.Add($"Mansion door {door.name}: closed from {Vector3.SignedAngle(closed, along, Vector3.up):F0} deg ajar into its opening");
                    Physics.SyncTransforms();
                }
                door.openAngleYaw = SwingSide(hinge, closed, width, height, centre, door.blockingCollider);
                // Some converted "doors" are leaves mounted against solid walls (arcade decor, fixed glass bays).
                // A player capsule must pass the doorway with the leaf removed; otherwise the leaf stays decorative.
                var normal = Vector3.Cross(Vector3.up, closed).normalized;
                var leafCentre2 = door.blockingCollider.bounds.center;
                float floorA = ExpansionBuilder.FloorBelow(leafCentre2 + normal * .7f + Vector3.up * .2f).y;
                float floorB = ExpansionBuilder.FloorBelow(leafCentre2 - normal * .7f + Vector3.up * .2f).y;
                var mid = new Vector3(leafCentre2.x, Mathf.Max(floorA, floorB) + .06f, leafCentre2.z);
                // A shallow saddle where the two floors differ (e.g. the arcade's raised floor) so the threshold is a
                // ramp: the controller's step-up over a lip would otherwise hit low door headers.
                GameObject saddle = null; string saddleNote = null;
                if (Mathf.Abs(floorA - floorB) > .04f && Mathf.Abs(floorA - floorB) < .4f)
                {
                    float low = Mathf.Min(floorA, floorB), high = Mathf.Max(floorA, floorB);
                    var up = floorA > floorB ? normal : -normal;
                    float run = .8f, angle = Mathf.Atan2(high - low, run) * Mathf.Rad2Deg;
                    saddle = Block(door.transform.parent, door.name + " threshold saddle", Vector3.zero, new Vector3(width + .2f, .06f, run + .1f), wood ?? Lib("Wood_StainedDark_V0"), true, 1);
                    saddle.transform.SetPositionAndRotation(new Vector3(leafCentre2.x, (low + high) * .5f - .03f, leafCentre2.z) - up * (run * .5f - .1f),
                        Quaternion.LookRotation(up) * Quaternion.Euler(-angle, 0, 0));
                    saddleNote = $"Mansion door {door.name}: {high - low:F2} m threshold eased with a saddle";
                }
                Physics.SyncTransforms();
                var leafColliders = door.GetComponentsInChildren<Collider>().Where(c => c.enabled).ToArray();
                foreach (var c in leafColliders) c.enabled = false;
                // Loose props (arcade balls, gym gear) standing in a real doorway lose collision; architecture stays.
                foreach (var c in Physics.OverlapBox(mid + Vector3.up * 1f, new Vector3(width * .5f + .5f, .9f, 1.3f), Quaternion.LookRotation(normal), ~0, QueryTriggerInteraction.Ignore))
                {
                    var mesh = c.GetComponent<MeshFilter>() ? c.GetComponent<MeshFilter>().sharedMesh : null;
                    string m = mesh ? mesh.name : c.name;
                    bool architecture = m.Contains("SM_Mansion") || m.Contains("Floor") || m.Contains("Wall") || m.Contains("Stairs") || m.Contains("Rug") || c.GetComponentInParent<DoorInteractable>();
                    if (!architecture && c.bounds.size.magnitude < 3f && c.transform.IsChildOf(root)) { UnityEngine.Object.DestroyImmediate(c); cleared++; }
                }
                bool open = Pass(mid, normal) && Pass(mid, -normal);
                foreach (var c in leafColliders) c.enabled = true;
                if (!open && saddle) { UnityEngine.Object.DestroyImmediate(saddle); Physics.SyncTransforms(); }
                else if (saddle) Log.Add(saddleNote);
                if (!open)
                {
                    var network = door.GetComponent<Unity.Netcode.NetworkObject>(); string doorName = door.name;
                    foreach (var t in door.GetComponentsInChildren<Transform>(true)) t.gameObject.isStatic = true;
                    UnityEngine.Object.DestroyImmediate(door); if (network) UnityEngine.Object.DestroyImmediate(network);
                    decorative++; Log.Add($"Mansion door {doorName}: no walkable opening behind the leaf, kept as static decor");
                    continue;
                }
                // The closed leaf must actually fill its opening; a leaf hung beside a passage is decor.
                bool closes = !Pass(mid, normal) && !Pass(mid, -normal);
                var closedRot = door.hingePivot.localRotation; bool swingClear = false;
                foreach (float yaw in new[] { door.openAngleYaw, -door.openAngleYaw })
                {
                    door.hingePivot.localRotation = closedRot * Quaternion.Euler(0, yaw, 0); Physics.SyncTransforms();
                    if (Pass(mid, normal) && Pass(mid, -normal)) { door.openAngleYaw = yaw; swingClear = true; break; }
                }
                door.hingePivot.localRotation = closedRot; Physics.SyncTransforms();
                if (!closes || !swingClear)
                {
                    var network = door.GetComponent<Unity.Netcode.NetworkObject>(); string doorName = door.name;
                    foreach (var t in door.GetComponentsInChildren<Transform>(true)) t.gameObject.isStatic = true;
                    if (!closes) foreach (var c in door.GetComponentsInChildren<Collider>()) c.enabled = true;
                    UnityEngine.Object.DestroyImmediate(door); if (network) UnityEngine.Object.DestroyImmediate(network);
                    decorative++; Log.Add($"Mansion door {doorName}: {(closes ? "open leaf would obstruct its doorway" : "leaf does not cover a walkable opening")}, kept as static decor");
                    continue;
                }
                foreach (var t in door.GetComponentsInChildren<Transform>(true)) t.gameObject.isStatic = false;
                count++;
            }
            }
            finally { UnityEngine.Object.DestroyImmediate(capsule.gameObject); }
            Log.Add($"Mansion: {count} original door leaves kept as networked DoorInteractables (opening and swing checked with a player capsule); {decorative} wall-backed leaves left as static decor; {cleared} loose props cleared from doorways");
        }

        static Material wood;

        // Player-sized capsule cast through a doorway (radius 0.36, 1.8 m tall, feet just above the higher floor).
        static bool Clear(Vector3 mid, Vector3 dir, Collider ignore = null)
        {
            var start = mid - dir * 1.3f;
            return !Physics.CapsuleCastAll(start + Vector3.up * .38f, start + Vector3.up * 1.42f, .36f, dir, 2.6f, ~0, QueryTriggerInteraction.Ignore)
                .Any(h => h.collider != ignore && h.distance > 0);
        }

        static Vector3 ClosedDirection(Transform root, Collider own, Vector3 hinge, Vector3 along, float width)
        {
            var axes = new[] { root.forward, -root.forward, root.right, -root.right };
            var best = axes.OrderBy(a => Vector3.Angle(a, along)).First();
            if (Vector3.Angle(best, along) < 5) return best;
            foreach (var axis in axes.OrderBy(a => Vector3.Angle(a, along)))
            {
                if (Vector3.Angle(axis, along) > 100) continue;
                var origin = hinge + Vector3.up * 1.2f;
                bool clear = !Physics.RaycastAll(origin + axis * .1f, axis, width - .25f, ~0, QueryTriggerInteraction.Ignore).Any(h => h.collider != own);
                if (clear) return axis;
            }
            return best;
        }

        // Prefer a swing that is physically clear; when both are clear swing into the building.
        static float SwingSide(Vector3 hinge, Vector3 closed, float width, float height, Vector3 centre, Collider own)
        {
            float best = 90; int bestHits = int.MaxValue; float bestInward = float.NegativeInfinity;
            foreach (float yaw in new[] { 90f, -90f })
            {
                var o = Quaternion.Euler(0, yaw, 0) * closed;
                var c = hinge + o * (width * .5f + .08f) + Vector3.up * (height * .5f + .1f);
                var hits = Physics.OverlapBox(c, new Vector3(Mathf.Max(.05f, width * .5f - .2f), Mathf.Max(.2f, height * .5f - .35f), .05f), Quaternion.LookRotation(Vector3.Cross(o, Vector3.up)), ~0, QueryTriggerInteraction.Ignore)
                    .Count(h => h != own);
                float inward = Vector3.Dot(o, (centre - hinge).normalized);
                if (hits < bestHits || hits == bestHits && inward > bestInward) { best = yaw; bestHits = hits; bestInward = inward; }
            }
            return best;
        }

        // ---------- Hiding spots, supplies, lights and markers ----------

        static void Furnish(Transform root, Transform gameplay)
        {
            var wood = Lib("Wood_StainedDark_V0"); var brass = Lib("Metal_Brass_V0");
            var hides = Group(gameplay, "Mansion hiding armoires");
            // The three original Bp_Hidden locations, now with furniture instead of placeholder cubes.
            Armoire(root, hides, "Mansion foyer armoire", new Vector3(-25.8f, -3.6f, 26.8f), wood, brass);
            Armoire(root, hides, "Mansion game room armoire", new Vector3(-26.7f, -3.6f, -0.1f), wood, brass);
            Armoire(root, hides, "Mansion west wing armoire", new Vector3(-65.3f, -3.6f, 20.6f), wood, brass);
            Armoire(root, hides, "Mansion upstairs bedroom armoire", new[] { new Vector3(-38.6f, 1.4f, 6.2f), new Vector3(-51.2f, 1.4f, 12.5f), new Vector3(-44f, 1.4f, 5.8f), new Vector3(-38.6f, 1.4f, 14f) }, wood, brass);

            var supplies = Group(gameplay, "Mansion supplies");
            Pickup(root, supplies, "Mansion_Bat_Gym", PickupItemType.BaseballBat, new Vector3(-74.7f, -3.6f, -6.0f));
            Pickup(root, supplies, "Mansion_Bat_Lounge", PickupItemType.BaseballBat, new Vector3(-48.4f, -3.6f, -9.2f));
            Pickup(root, supplies, "Mansion_Medkit_Kitchen", PickupItemType.Medkit, new Vector3(-40.5f, -3.6f, 33.5f));

            var lights = Group(root, "Night practical lights — mansion");
            var warm = new Color(1f, .74f, .46f); var cold = new Color(.55f, .66f, 1f); var neon = new Color(.9f, .3f, 1f);
            (string name, Vector3 p, Color c, float i, float range, bool shadow)[] plan =
            {
                ("Foyer chandelier glow", new Vector3(-16.5f, -3.6f, 30f), warm, 1.6f, 9, true),
                ("Great room lamp", new Vector3(-30f, -3.6f, 8f), warm, 1.1f, 8, false),
                ("Game room neon spill", new Vector3(-34f, -3.6f, -9f), neon, 1.4f, 8, false),
                ("Kitchen under-cabinet light", new Vector3(-41f, -3.6f, 40f), cold, 1.0f, 7, false),
                ("Home gym strip light", new Vector3(-75.5f, -3.6f, 25f), cold, .9f, 8, false),
                ("Stairwell landing light", new Vector3(-34.5f, -3.6f, 25f), warm, 1.0f, 7, false),
                ("West wing hall lamp", new Vector3(-64.7f, -3.6f, 10f), warm, .9f, 8, false),
                ("Upstairs hall lamp", new Vector3(-42f, 1.4f, 24f), warm, 1.0f, 8, true),
                ("Lower level cold light", new Vector3(-36.5f, -10.2f, 18f), cold, .8f, 9, false),
                ("East wing lamp", new Vector3(-20f, -3.6f, -10f), warm, .9f, 8, false),
                ("Rear lounge lamp", new Vector3(-55f, -3.6f, 38f), warm, .9f, 8, false),
                ("Great hall east lamp", new Vector3(-24f, -3.6f, 18f), warm, .9f, 8, false),
                ("Great hall centre lamp", new Vector3(-44f, -3.6f, 4f), warm, .9f, 8, false),
                ("Dining wing lamp", new Vector3(-56f, -3.6f, 20f), warm, .8f, 8, false),
                ("West corridor light", new Vector3(-70f, -3.6f, 34f), cold, .7f, 8, false),
            };
            foreach (var l in plan)
            {
                var floor = Floor(root, l.p);
                // Night practicals: about twice the authored warmth so rooms, exits and players stay readable.
                var light = Light(lights, l.name, root.InverseTransformPoint(floor + Vector3.up * 2.55f), l.c, l.i * 2.2f, l.range * 1.4f, LightType.Point, l.shadow);
                light.shadowStrength = .8f;
            }
            Log.Add($"Mansion: 4 hiding armoires, 3 supplies, {plan.Length} practical lights ({plan.Count(p => p.shadow)} shadowed)");
        }

        public static Vector3 Floor(Transform root, Vector3 sourcePoint)
        {
            var world = root.TransformPoint(sourcePoint + Vector3.up * 1.4f);
            var hits = Physics.RaycastAll(world, Vector3.down, 3.5f, ~0, QueryTriggerInteraction.Ignore).Where(h => h.normal.y > .7f).OrderBy(h => h.distance).ToArray();
            return hits.Length > 0 ? hits[0].point : root.TransformPoint(sourcePoint);
        }

        static void Pickup(Transform root, Transform parent, string name, PickupItemType type, Vector3 sourcePoint)
        {
            var p = ProjectSetup.CreateSceneItemPickup(name, type, Floor(root, sourcePoint) + Vector3.up * .7f);
            p.transform.SetParent(parent, true);
        }

        // A carved walnut armoire with its back to the nearest wall; the survivor hides inside it.
        static void Armoire(Transform root, Transform parent, string label, Vector3 sourcePoint, Material wood, Material brass) =>
            Armoire(root, parent, label, new[] { sourcePoint }, wood, brass);

        // Tries each candidate until the carcass footprint is free of furniture and the exit is standable.
        static void Armoire(Transform root, Transform parent, string label, Vector3[] candidates, Material wood, Material brass)
        {
            foreach (var candidate in candidates)
            {
                var spot = PlaceArmoire(root, parent, label, candidate, wood, brass);
                Physics.SyncTransforms();
                var body = spot.transform.TransformPoint(new Vector3(0, 1.12f, 0));
                var blockers = Physics.OverlapBox(body, new Vector3(.62f, .95f, .28f), spot.transform.rotation, ~0, QueryTriggerInteraction.Ignore)
                    .Where(c => !c.transform.IsChildOf(spot.transform) && c.bounds.size.y < 4.5f && c.bounds.max.y > spot.transform.position.y + .15f).ToArray();
                bool exit = ProjectHollywood.Gameplay.GameplayPhysics.CanOccupy(spot.entryPoint.position, 1.8f, .38f, null);
                if (blockers.Length == 0 && exit || candidate == candidates[candidates.Length - 1])
                {
                    if (blockers.Length > 0 || !exit) Log.Add($"WARNING {label}: placed with blockers [{string.Join(", ", blockers.Select(b => b.name))}] exit clear {exit}");
                    return;
                }
                UnityEngine.Object.DestroyImmediate(spot.gameObject);
            }
        }

        static HidingSpotInteractable PlaceArmoire(Transform root, Transform parent, string label, Vector3 sourcePoint, Material wood, Material brass)
        {
            var floor = Floor(root, sourcePoint);
            float yaw = root.eulerAngles.y; float bestDistance = 9;
            for (int i = 0; i < 4; i++)
            {
                var dir = Quaternion.Euler(0, root.eulerAngles.y + i * 90, 0) * Vector3.back;
                if (Physics.Raycast(floor + Vector3.up * 1.1f, dir, out var hit, 2.4f, ~0, QueryTriggerInteraction.Ignore) && hit.distance < bestDistance)
                { bestDistance = hit.distance; yaw = root.eulerAngles.y + i * 90; }
            }
            var back = Quaternion.Euler(0, yaw, 0) * Vector3.back;
            var position = bestDistance < 2.4f ? floor + back * (bestDistance - .38f) : floor;
            var spot = Hide(parent, label, position, yaw, new Vector3(0, .1f, 1.25f), new Vector3(0, .1f, 0), new Vector3(0, 1.1f, .25f), new Vector3(1.5f, 2.2f, 1.3f));
            var t = spot.transform;
            Block(t, "Armoire carcass", new Vector3(0, 1.12f, 0), new Vector3(1.36f, 2.1f, .66f), wood, true, 1).isStatic = false;
            Block(t, "Armoire crown", new Vector3(0, 2.23f, .0f), new Vector3(1.48f, .12f, .74f), wood, false, 1).isStatic = false;
            Block(t, "Armoire plinth", new Vector3(0, .05f, .02f), new Vector3(1.42f, .1f, .7f), wood, false, 1).isStatic = false;
            for (int s = -1; s <= 1; s += 2)
            {
                Block(t, "Armoire door panel", new Vector3(s * .335f, 1.15f, .338f), new Vector3(.64f, 1.86f, .02f), wood, false, 1).isStatic = false;
                Block(t, "Armoire raised panel", new Vector3(s * .335f, 1.55f, .352f), new Vector3(.46f, .7f, .015f), wood, false, 1).isStatic = false;
                Block(t, "Armoire raised panel", new Vector3(s * .335f, .72f, .352f), new Vector3(.46f, .7f, .015f), wood, false, 1).isStatic = false;
                Block(t, "Armoire brass pull", new Vector3(s * .05f, 1.15f, .37f), new Vector3(.03f, .18f, .03f), brass, false, 1).isStatic = false;
            }
            return spot;
        }
    }
}
#endif
