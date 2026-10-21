#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.Expansion
{
    // Adds the animation-mechanics layer to DetroitNeighborhood without touching existing art or collision: seat anchors on
    // the Combover chairs (two reserved for ambient customers), the soda fountain, a pushable Wal-Debt cart, three supply
    // cartons, four searchable shelves, ambient staff/customer anchors and the world director. Everything lives under one
    // replaceable root; existing colliders and network identities are fingerprinted and must not change, and the scene
    // is only saved if nobody else saved it on disk meanwhile.
    //   Unity -batchmode -executeMethod ProjectHollywood.Editor.Expansion.AnimationMechanicsPass.ApplyAndVerify -quit
    public static class AnimationMechanicsPass
    {
        public const string RootName = "16 Animation mechanics — seats, sodas, Wal-Debt props and staff";
        public const string Output = "Recordings/AnimationMechanics_2026-10-20";
        const string SuperPrefabs = "Assets/DetroitSuperstore2026/Prefabs/";
        const string SurvivorVisualPath = "Assets/_Project/Prefabs/SurvivorVisual.prefab";
        const float Radius = .38f;
        static readonly List<string> Log = new List<string>();
        static readonly List<string> Failures = new List<string>();

        [MenuItem("ProjectHollywood/Detroit expansion/Add animation mechanics (seats, sodas, store props, staff)")]
        public static void ApplyAndVerify()
        {
            Log.Clear(); Failures.Clear(); Directory.CreateDirectory(Output);
            // Designer-editable tuning (dodge stamina/cooldown/roles, soda benefit, cart speed...): defaults if missing.
            const string tuningPath = "Assets/_Project/Resources/MechanicsTuning.asset";
            if (AssetDatabase.LoadAssetAtPath<MechanicsTuning>(tuningPath) == null)
            { AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<MechanicsTuning>(), tuningPath); AssetDatabase.SaveAssets(); Log.Add("Created " + tuningPath); }
            string path = ExpansionBuilder.ScenePath;
            var diskTime = File.GetLastWriteTimeUtc(path); string diskHash = FileHash(path);
            string backup = Output + "/DetroitNeighborhood.before-mechanics.unity";
            if (!File.Exists(backup)) File.Copy(path, backup);
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            foreach (var old in scene.GetRootGameObjects().Where(g => g.name == RootName).ToArray()) Object.DestroyImmediate(old);
            Physics.SyncTransforms();
            string collisionBefore = CollisionSignature(scene, null);
            int networks = All(scene).Sum(t => t.GetComponents<NetworkObject>().Length);
            var restaurant = scene.GetRootGameObjects().Single(g => g.name == ExpansionRestaurant.RootName).transform;
            var store = scene.GetRootGameObjects().Single(g => g.name == ExpansionStore.RootName).transform;

            var root = new GameObject(RootName).transform;
            var seats = Seats(root, restaurant);
            var fountain = Fountain(root, restaurant);
            var cart = Cart(root, store);
            var cartons = Cartons(root, store);
            var shelves = Shelves(root, store);
            var director = new GameObject("Mechanics world director").AddComponent<MechanicsWorldDirector>();
            director.transform.SetParent(root, false);
            director.carts = cart != null ? new[] { cart } : new ShoppingCartProp[0];
            director.cartons = cartons.ToArray(); director.shelves = shelves.ToArray();
            Staff(root, restaurant, store, seats);
            Physics.SyncTransforms();
            Validate(scene, root, seats);

            if (CollisionSignature(scene, root) != collisionBefore) Failures.Add("Existing collision changed");
            if (All(scene).Sum(t => t.GetComponents<NetworkObject>().Length) != networks) Failures.Add("Network identities changed");
            if (root.GetComponentsInChildren<NetworkObject>(true).Length > 0) Failures.Add("The mechanics layer must not add network objects");
            File.WriteAllLines(Output + "/verification.txt", Log.Concat(Failures.Select(f => "FAIL: " + f)));
            if (Failures.Count > 0) throw new InvalidOperationException("Animation mechanics pass failed; scene not saved:\n" + string.Join("\n", Failures));
            if (File.GetLastWriteTimeUtc(path) != diskTime || FileHash(path) != diskHash)
                throw new InvalidOperationException("DetroitNeighborhood.unity changed on disk during this pass (another session saved it); nothing was saved. Re-run against the latest scene.");
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Log.Add($"PASS: saved. Existing collision SHA256 {collisionBefore} unchanged; network objects {networks} unchanged.");
            File.WriteAllLines(Output + "/verification.txt", Log);
            Capture(restaurant, store);
            Debug.Log("[AnimationMechanicsPass]\n" + string.Join("\n", Log));
        }

        // ---------------------------------------------------------------- Combover seats
        static List<SeatInteractable> Seats(Transform root, Transform restaurant)
        {
            var g = Group(root, "Combover seats");
            var room = restaurant.GetComponentsInChildren<Transform>(true).First(t => t.name.StartsWith("Combover_Burger ("));
            var chairs = room.Cast<Transform>().Where(t => t.name.EndsWith("_Fast_Chair")).OrderBy(t => t.name).ToList();
            var result = new List<SeatInteractable>();
            int id = 1;
            foreach (var chair in chairs)
            {
                Vector3 local = restaurant.InverseTransformPoint(chair.position);
                // The window table nearest the drink station is the ambient customers' table.
                bool npc = Mathf.Abs(local.x + 6.8f) < .3f && Mathf.Abs(local.z + 4f) < 1.1f;
                var seat = Seat(g, chair, id, npc);
                if (seat != null) { result.Add(seat); id++; }
            }
            Log.Add($"Combover: {result.Count(s => !s.npcOnly)} player seats and {result.Count(s => s.npcOnly)} customer-only seats on {chairs.Count} chairs");
            return result;
        }

        static SeatInteractable Seat(Transform parent, Transform chair, int id, bool npcOnly)
        {
            Vector3 fwd = Vector3.ProjectOnPlane(chair.forward, Vector3.up).normalized, right = Vector3.Cross(Vector3.up, fwd);
            float floor = chair.position.y;
            // Seat height: the highest chair surface under the cushion centre, ignoring the backrest.
            float seatTop = floor + .46f;
            var colliders = chair.GetComponentsInChildren<Collider>(true);
            var probe = new Ray(chair.position + fwd * .06f + Vector3.up * 1.4f, Vector3.down);
            float best = float.MaxValue; string kinds = string.Join("+", colliders.Select(c => c.GetType().Name));
            foreach (var c in colliders) if (c.Raycast(probe, out var hit, 2f)) best = Mathf.Min(best, hit.distance);
            if (best < float.MaxValue)
            {
                float measured = probe.origin.y - best;
                if (measured > floor + .3f && measured < floor + .62f) seatTop = measured;
            }
            Vector3 pelvis = new Vector3(chair.position.x, seatTop + .09f, chair.position.z) + fwd * .03f;
            Vector3 seatFloor = new Vector3(pelvis.x, floor, pelvis.z);
            var candidates = new[] { right * .66f - fwd * .12f, -right * .66f - fwd * .12f, right * .66f + fwd * .15f, -right * .66f + fwd * .15f, -fwd * .8f }
                .Select(o => seatFloor + o).Where(p => Floor(p) && GameplayPhysics.CanOccupy(p, 1.8f, Radius, null) &&
                    GameplayPhysics.HasLineOfSight(p + Vector3.up * 1.1f, pelvis + Vector3.up * .4f, null, chair)).ToList();
            if (candidates.Count == 0) { Log.Add($"  chair {chair.name}: no clear approach, skipped"); return null; }
            var go = new GameObject(npcOnly ? $"Combover customer seat {id}" : $"Combover seat {id}");
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(candidates[0], Quaternion.LookRotation(fwd));
            var seat = go.AddComponent<SeatInteractable>();
            seat.seatId = id; seat.npcOnly = npcOnly; seat.displayName = "Combover chair";
            seat.seatPoint = Point(go.transform, "Seat (pelvis target)", pelvis, fwd);
            seat.approachPoint = Point(go.transform, "Approach", candidates[0], fwd);
            seat.exitPoints = candidates.Skip(1).Take(3).Select((p, i) => Point(go.transform, "Exit " + (i + 1), p, fwd)).ToArray();
            if (!npcOnly)
            {
                // Trigger only: lets the interact query find the chair; never blocks movement or navigation.
                var volume = new GameObject("Seat interaction volume"); volume.transform.SetParent(go.transform, false);
                volume.transform.SetPositionAndRotation(seatFloor + Vector3.up * .5f, Quaternion.LookRotation(fwd));
                var box = volume.AddComponent<BoxCollider>(); box.isTrigger = true; box.size = new Vector3(.62f, 1f, .62f);
            }
            Log.Add($"  {go.name}: chair {chair.name} colliders [{kinds}] seat top {seatTop - floor:F2} m, approach + {seat.exitPoints.Length} exits");
            return seat;
        }

        // ---------------------------------------------------------------- Combover soda fountain
        static SodaFountainInteractable Fountain(Transform root, Transform restaurant)
        {
            Vector3 at = restaurant.TransformPoint(new Vector3(-7.8f, 1.014f, -2.6f));
            var go = new GameObject("Combover soda fountain (pour a soda)");
            go.transform.SetParent(root, false); go.transform.SetPositionAndRotation(at, restaurant.rotation);
            var fountain = go.AddComponent<SodaFountainInteractable>();
            var box = go.AddComponent<BoxCollider>(); box.isTrigger = true; box.center = new Vector3(0, .35f, .1f); box.size = new Vector3(1.1f, .8f, .9f);
            Vector3 stand = restaurant.TransformPoint(new Vector3(-7.8f, 0, -1.55f));
            if (!GameplayPhysics.CanOccupy(stand, 1.8f, Radius, null)) Failures.Add("No clear floor in front of the soda fountain");
            Log.Add($"Combover soda fountain at {at:F2}; pour from {stand:F2}");
            return fountain;
        }

        // ---------------------------------------------------------------- Wal-Debt cart
        static ShoppingCartProp Cart(Transform root, Transform store)
        {
            var g = Group(root, "Wal-Debt shopping cart");
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(SuperPrefabs + "DSS_Shopping_Cart.prefab");
            if (asset == null) { Failures.Add("Missing DSS_Shopping_Cart prefab"); return null; }
            var holder = new GameObject("Pushable shopping cart");
            holder.transform.SetParent(g, false);
            var visual = (GameObject)PrefabUtility.InstantiatePrefab(asset, holder.transform);
            PrefabUtility.UnpackPrefabInstance(visual, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            visual.name = "Cart (Wal-Debt pack model)";
            foreach (var t in holder.GetComponentsInChildren<Transform>(true)) t.gameObject.isStatic = false;
            foreach (var c in visual.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
            foreach (var l in visual.GetComponentsInChildren<LODGroup>(true)) if (l.gameObject != visual) Object.DestroyImmediate(l);
            // Push away from the handle: find which end the handle bar (the highest vertices) is on.
            var bounds = LocalRenderBounds(holder.transform, visual);
            float handleZ = HandleSide(holder.transform, visual, bounds);
            if (handleZ > bounds.center.z) { visual.transform.localRotation = Quaternion.Euler(0, 180, 0); bounds = LocalRenderBounds(holder.transform, visual); }
            visual.transform.localPosition = new Vector3(-bounds.center.x, -bounds.min.y, -bounds.center.z);
            bounds = LocalRenderBounds(holder.transform, visual);
            var box = holder.AddComponent<BoxCollider>(); box.center = bounds.center; box.size = bounds.size;
            var prop = holder.AddComponent<ShoppingCartProp>();
            prop.propIndex = 0;
            prop.pushDistance = -bounds.min.z + .52f;
            var obstacle = holder.AddComponent<NavMeshObstacle>();
            obstacle.shape = NavMeshObstacleShape.Box; obstacle.center = box.center; obstacle.size = box.size;
            obstacle.carving = true; obstacle.carveOnlyStationary = true;
            // The store interior (sales floor and stockroom), minus the entry vestibule.
            var zone = new Bounds(store.TransformPoint(new Vector3(0, 1, 14)), Vector3.zero);
            foreach (var c in new[] { new Vector3(-15.1f, 0, .9f), new Vector3(15.1f, 2, .9f), new Vector3(-15.1f, 0, 27.6f), new Vector3(15.1f, 2, 27.6f) })
                zone.Encapsulate(store.TransformPoint(c));
            prop.zone = zone;
            foreach (var (x, z) in new[] { (-12.4f, 2.6f), (-11.4f, 2.6f), (-12.6f, 6.6f), (-9.2f, 6.8f), (-8.6f, 2.8f), (2.5f, 7f) })
            {
                Vector3 p = store.TransformPoint(new Vector3(x, 0, z)); p.y = FloorY(p);
                holder.transform.SetPositionAndRotation(p, store.rotation);
                Physics.SyncTransforms();
                if (prop.PoseClear(p, holder.transform.eulerAngles.y, null) && GameplayPhysics.CanOccupy(prop.StandPoint(p, holder.transform.eulerAngles.y), 1.8f, Radius, null, holder.transform) &&
                    prop.InZone(p) && FarFromDoorsAndHiding(p, 2.2f))
                {
                    Log.Add($"Wal-Debt cart home {p:F2} (store-local {x},{z}); box {bounds.size:F2}; push distance {prop.pushDistance:F2} m; zone {zone.min:F1}..{zone.max:F1}");
                    return prop;
                }
            }
            Failures.Add("No clear home for the shopping cart");
            return prop;
        }

        // ---------------------------------------------------------------- Wal-Debt supply cartons
        static List<SupplyCartonProp> Cartons(Transform root, Transform store)
        {
            var g = Group(root, "Wal-Debt supply cartons");
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(SuperPrefabs + "DRI_Stock_Carton.prefab");
            var result = new List<SupplyCartonProp>();
            if (asset == null) { Failures.Add("Missing DRI_Stock_Carton prefab"); return result; }
            var taken = new List<Vector3>();
            for (float z = 22.6f; z >= 20.4f && result.Count < 3; z -= .5f)
                for (float x = -6f; x <= 6f && result.Count < 3; x += .6f)
                {
                    Vector3 p = store.TransformPoint(new Vector3(x, 0, z)); p.y = FloorY(p);
                    if (taken.Any(t => (t - p).sqrMagnitude < 1.3f * 1.3f) || !FarFromDoorsAndHiding(p, 1.6f)) continue;
                    var carton = (GameObject)PrefabUtility.InstantiatePrefab(asset, g);
                    PrefabUtility.UnpackPrefabInstance(carton, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                    foreach (var c in carton.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
                    foreach (var t in carton.GetComponentsInChildren<Transform>(true)) t.gameObject.isStatic = false;
                    carton.transform.SetPositionAndRotation(p, store.rotation * Quaternion.Euler(0, 8 * result.Count - 8, 0));
                    var b = LocalRenderBounds(carton.transform, carton);
                    Vector3 half = b.extents; Physics.SyncTransforms();
                    bool clear = !Physics.CheckBox(carton.transform.TransformPoint(b.center) + Vector3.up * .02f, half * .95f, carton.transform.rotation, ~0, QueryTriggerInteraction.Ignore);
                    Vector3 stand = p - store.forward * .9f;
                    if (!clear || !GameplayPhysics.CanOccupy(stand, 1.8f, Radius, null)) { Object.DestroyImmediate(carton); continue; }
                    carton.name = $"Supply carton {result.Count + 1} (carry to a picked-clean shelf)";
                    var box = carton.AddComponent<BoxCollider>(); box.isTrigger = true; box.center = b.center; box.size = b.size + Vector3.one * .1f;
                    var prop = carton.AddComponent<SupplyCartonProp>();
                    prop.propIndex = 1 + result.Count; prop.halfExtents = half;
                    result.Add(prop); taken.Add(p);
                    Log.Add($"  {carton.name} at store-local ({x:F1}, {z:F1}), size {b.size:F2}");
                }
            if (result.Count < 3) Failures.Add($"Only {result.Count} supply cartons found clear floor");
            Log.Add($"Wal-Debt: {result.Count} supply cartons in the stockroom (trigger only, no blocking collision)");
            return result;
        }

        // ---------------------------------------------------------------- Wal-Debt shelves
        static List<ShelfSearchSpot> Shelves(Transform root, Transform store)
        {
            var g = Group(root, "Wal-Debt searchable shelves");
            var nodes = store.GetComponentsInChildren<Transform>(true);
            var specs = new (string fixture, PickupItemType reward, string label)[]
            {
                ("DSS_Blue_Trim_Gondola_Placed_0513", PickupItemType.Medkit, "pharmacy top shelf"),
                ("DSS_Blue_Trim_Cooler_Placed_0032", PickupItemType.EnergyDrink, "drinks cooler"),
                ("DSS_Blue_Trim_Gondola_Placed_0006", PickupItemType.CookingOil, "cooking-oil top shelf"),
                ("DSS_Blue_Trim_Gondola_Placed_0484", PickupItemType.BaseballBat, "backstock top shelf"),
            };
            var result = new List<ShelfSearchSpot>();
            foreach (var (fixtureName, reward, label) in specs)
            {
                var fixture = nodes.FirstOrDefault(t => t.name == fixtureName);
                if (fixture == null) { Failures.Add("Missing shelf fixture " + fixtureName); continue; }
                var b = StorefrontBrandingAudit.LocalBounds(store, fixture);
                Vector3 centre = store.TransformPoint(new Vector3(b.center.x, 0, b.center.z));
                // Stand in the open aisle beside whichever face of the fixture has clear floor.
                var faces = new List<(Vector3 dir, float extent, Vector3 stand)>();
                foreach (var d in new[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back })
                {
                    float extent = d.x != 0 ? b.extents.x : b.extents.z;
                    Vector3 dir = store.TransformDirection(d), stand = centre + dir * (extent + .65f);
                    stand.y = FloorY(stand);
                    if (GameplayPhysics.CanOccupy(stand, 1.8f, Radius, null) && Floor(stand)) faces.Add((dir, extent, stand));
                }
                if (faces.Count == 0) { Failures.Add("No clear aisle beside " + fixtureName); continue; }
                var face = faces[0];
                var go = new GameObject($"Searchable {label} ({reward})");
                go.transform.SetParent(g, false);
                go.transform.SetPositionAndRotation(centre + face.dir * (face.extent - .05f) + Vector3.up * 1.2f, Quaternion.LookRotation(-face.dir));
                var spot = go.AddComponent<ShelfSearchSpot>();
                spot.spotIndex = result.Count; spot.reward = reward; spot.label = label;
                spot.standPoint = Point(go.transform, "Stand point", face.stand, -face.dir);
                var box = go.AddComponent<BoxCollider>(); box.isTrigger = true; box.size = new Vector3(1f, 1.6f, .5f);
                result.Add(spot);
                Log.Add($"  {go.name}: {fixtureName}, stand {face.stand:F2}");
            }
            Log.Add($"Wal-Debt: {result.Count} searchable shelves");
            return result;
        }

        // ---------------------------------------------------------------- ambient staff and customers
        static void Staff(Transform root, Transform restaurant, Transform store, List<SeatInteractable> seats)
        {
            var g = Group(root, "Ambient staff and customers (local presentation, no collision)");
            var visual = AssetDatabase.LoadAssetAtPath<GameObject>(SurvivorVisualPath);
            if (visual == null) { Failures.Add("Missing SurvivorVisual prefab"); return; }
            void Npc(string name, Vector3 world, float yaw, NpcActivity[] activities, Color top, Color trousers, Color skin, int seed, SeatInteractable seat = null)
            {
                var go = new GameObject(name); go.transform.SetParent(g, false);
                go.transform.SetPositionAndRotation(world, Quaternion.Euler(0, yaw, 0));
                var npc = go.AddComponent<AmbientNpc>();
                npc.visualPrefab = visual; npc.activities = activities; npc.top = top; npc.trousers = trousers; npc.skin = skin; npc.seed = seed; npc.seat = seat;
                npc.segmentSeconds = 9f + seed % 5;
                Log.Add($"  {name} at {world:F2}" + (seat ? $" on {seat.name}" : ""));
            }
            float ry = restaurant.eulerAngles.y, sy = store.eulerAngles.y;
            Npc("Combover cashier (ambient)", restaurant.TransformPoint(new Vector3(1.2f, 0, -11.25f)), ry, new[] { NpcActivity.Talk, NpcActivity.Idle, NpcActivity.Phone },
                new Color(.55f, .08f, .06f), new Color(.08f, .08f, .09f), new Color(.45f, .3f, .21f), 11);
            int n = 0;
            foreach (var seat in seats.Where(s => s.npcOnly))
            {
                Npc($"Combover customer {++n} (ambient, seated)", seat.SeatFeet, seat.FacingYaw, new[] { NpcActivity.SeatedTalk },
                    n == 1 ? new Color(.18f, .35f, .3f) : new Color(.6f, .5f, .2f), new Color(.15f, .17f, .25f), n == 1 ? new Color(.76f, .58f, .45f) : new Color(.36f, .24f, .17f), 20 + n, seat);
            }
            Npc("Wal-Debt cashier (ambient)", store.TransformPoint(new Vector3(-6.75f, 0, 6.1f)), sy + 90, new[] { NpcActivity.Talk, NpcActivity.Idle },
                new Color(.12f, .25f, .55f), new Color(.2f, .2f, .22f), new Color(.6f, .44f, .32f), 31);
            Npc("Wal-Debt shopper on the phone (ambient)", store.TransformPoint(new Vector3(-12.7f, 0, 13.6f)), sy - 90, new[] { NpcActivity.Phone, NpcActivity.Phone, NpcActivity.Idle },
                new Color(.42f, .12f, .38f), new Color(.24f, .22f, .2f), new Color(.5f, .35f, .25f), 42);
        }

        // ---------------------------------------------------------------- validation
        static void Validate(UnityEngine.SceneManagement.Scene scene, Transform root, List<SeatInteractable> seats)
        {
            var match = Object.FindAnyObjectByType<MatchStateNetwork>();
            var spawns = match != null ? (match.hunterSpawnPoints ?? new Transform[0]).Concat(match.survivorSpawnPoints ?? new Transform[0]).Where(t => t).Select(t => t.position).ToList() : new List<Vector3>();
            foreach (var npc in root.GetComponentsInChildren<AmbientNpc>(true))
            {
                Vector3 p = npc.transform.position;
                if (npc.seat == null && !GameplayPhysics.CanOccupy(p, 1.7f, .25f, null)) Failures.Add(npc.name + " stands inside furniture");
                if (!FarFromDoorsAndHiding(p, 1.5f)) Failures.Add(npc.name + " is too close to a door or hiding spot");
                if (spawns.Any(s => (s - p).sqrMagnitude < 2.5f * 2.5f)) Failures.Add(npc.name + " is on a player spawn");
                if (npc.seat != null && !npc.seat.npcOnly) Failures.Add(npc.name + " uses a player seat");
                if (npc.GetComponentsInChildren<Collider>(true).Length > 0) Failures.Add(npc.name + " has collision");
            }
            foreach (var seat in seats)
                if (!FarFromDoorsAndHiding(seat.ApproachPoint, 1.0f)) Failures.Add(seat.name + " approach is beside a door or hiding spot");
            int ids = seats.Select(s => s.seatId).Distinct().Count();
            if (ids != seats.Count) Failures.Add("Seat ids are not unique");
            if (root.GetComponentsInChildren<Collider>(true).Any(c => !c.isTrigger && c.GetComponentInParent<ShoppingCartProp>() == null))
                Failures.Add("Only the cart may add blocking collision");
            Log.Add($"Validated: {root.GetComponentsInChildren<AmbientNpc>(true).Length} ambient characters clear of doors, hiding spots, spawns and player seats; blocking collision only on the cart.");
        }

        static bool FarFromDoorsAndHiding(Vector3 p, float distance)
        {
            foreach (var spot in Object.FindObjectsByType<HidingSpotInteractable>(FindObjectsInactive.Include))
            {
                if (Flat(spot.transform.position - p) < distance) return false;
                if (spot.entryPoint && Flat(spot.entryPoint.position - p) < distance) return false;
            }
            foreach (var door in Object.FindObjectsByType<DoorInteractable>(FindObjectsInactive.Include))
                if (Flat(door.transform.position - p) < distance + .6f && Mathf.Abs(door.transform.position.y - p.y) < 2f) return false;
            return true;
        }
        static float Flat(Vector3 d) { d.y = 0; return d.magnitude; }

        // ---------------------------------------------------------------- helpers
        static Transform Group(Transform parent, string name) { var t = new GameObject(name).transform; t.SetParent(parent, false); return t; }
        static Transform Point(Transform parent, string name, Vector3 world, Vector3 forward)
        {
            var t = new GameObject(name).transform; t.SetParent(parent, false);
            t.SetPositionAndRotation(world, Quaternion.LookRotation(forward.sqrMagnitude > .0001f ? forward : Vector3.forward)); return t;
        }
        static bool Floor(Vector3 p) => Physics.Raycast(p + Vector3.up * .5f, Vector3.down, out var hit, 1f, ~0, QueryTriggerInteraction.Ignore) && hit.normal.y > .8f;
        static float FloorY(Vector3 p) => Physics.Raycast(p + Vector3.up * 1f, Vector3.down, out var hit, 3f, ~0, QueryTriggerInteraction.Ignore) ? hit.point.y : p.y;

        static Bounds LocalRenderBounds(Transform frame, GameObject go)
        {
            var b = new Bounds(); bool first = true;
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                if (r.name.Contains("LOD") && !r.name.Contains("LOD0")) continue;
                var w = r.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var p = frame.InverseTransformPoint(w.center + Vector3.Scale(w.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
                    if (first) { b = new Bounds(p, Vector3.zero); first = false; } else b.Encapsulate(p);
                }
            }
            return b;
        }

        // Mean local z of the highest vertices (the handle bar sits on top at one end of a shopping cart).
        static float HandleSide(Transform frame, GameObject go, Bounds bounds)
        {
            float sum = 0; int count = 0, step = 1;
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!mf.sharedMesh || mf.name.Contains("LOD1") || mf.name.Contains("LOD2")) continue;
                using (var data = MeshUtility.AcquireReadOnlyMeshData(mf.sharedMesh))
                using (var vertices = new Unity.Collections.NativeArray<Vector3>(data[0].vertexCount, Unity.Collections.Allocator.Temp))
                {
                    data[0].GetVertices(vertices);
                    for (int i = 0; i < vertices.Length; i += step)
                    {
                        var p = frame.InverseTransformPoint(mf.transform.TransformPoint(vertices[i]));
                        if (p.y > bounds.max.y - .06f) { sum += p.z; count++; }
                    }
                }
            }
            return count > 0 ? sum / count : bounds.center.z;
        }

        static IEnumerable<Transform> All(UnityEngine.SceneManagement.Scene scene) => scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true));

        static string CollisionSignature(UnityEngine.SceneManagement.Scene scene, Transform exclude)
        {
            string V(Vector3 v) => $"{v.x:F5},{v.y:F5},{v.z:F5}";
            string PathOf(Transform t) { string p = t.name; while (t.parent) { t = t.parent; p = t.name + "/" + p; } return p; }
            var lines = All(scene).Where(t => exclude == null || !t.IsChildOf(exclude)).SelectMany(t => t.GetComponents<Collider>())
                .Select(c => PathOf(c.transform) + "|" + c.GetType().Name + "|" + c.enabled + "|" + c.isTrigger + "|" + V(c.transform.position) + "|" + V(c.transform.eulerAngles) + "|" + V(c.bounds.center) + "|" + V(c.bounds.size))
                .OrderBy(s => s, StringComparer.Ordinal);
            using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(string.Join("\n", lines)))).Replace("-", "");
        }

        static string FileHash(string path) { using (var sha = SHA256.Create()) using (var f = File.OpenRead(path)) return BitConverter.ToString(sha.ComputeHash(f)).Replace("-", ""); }

        // Edit-mode review shots of the placed anchors (players and staff are runtime-only; play captures show them).
        static void Capture(Transform restaurant, Transform store)
        {
            string Shot(string name) => "../../../" + Output + "/" + name + ".png";
            ExpansionCapture.View(Shot("combover_seats"), restaurant.TransformPoint(new Vector3(-1.5f, 2.2f, -1.2f)), restaurant.TransformPoint(new Vector3(-5.6f, .6f, -5.5f)), 70);
            ExpansionCapture.View(Shot("combover_fountain"), restaurant.TransformPoint(new Vector3(-6.2f, 1.7f, -.6f)), restaurant.TransformPoint(new Vector3(-7.8f, 1.2f, -2.6f)), 60);
            ExpansionCapture.View(Shot("waldebt_cart"), store.TransformPoint(new Vector3(-9f, 2f, .8f)), store.TransformPoint(new Vector3(-12.4f, .6f, 3.4f)), 65);
            ExpansionCapture.View(Shot("waldebt_cartons"), store.TransformPoint(new Vector3(0f, 2.2f, 19.3f)), store.TransformPoint(new Vector3(-2f, .3f, 22f)), 70);
        }
    }
}
#endif
