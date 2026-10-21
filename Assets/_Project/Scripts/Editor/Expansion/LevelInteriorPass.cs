#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using static ProjectHollywood.Editor.ModelKit;

namespace ProjectHollywood.Editor.Expansion
{
    // 2026-10-20 interior pass: replaces primitive stand-ins that players walk up to (pickups, the Wal-Debt
    // security nook) with modelled props, and finishes the mansion's lower level, which was an open shell
    // (no outer walls or ceiling: the sky showed through). Additions live under one root replaced on each run;
    // original placeholder blocks keep their colliders and only lose their renderers.
    public static partial class LevelInteriorPass
    {
        public const string RootName = "14 Interior polish 2026-10-20 — modelled props and lower level";
        const string LogFile = "Recordings/LevelPolish_2026-10-20/interior_pass_log.txt";
        static readonly List<string> Log = new List<string>();
        const string Homes = "Assets/DetroitModularHomes2026/Generated/Prefabs/";

        public static void Apply()
        {
            Log.Clear();
            var scene = EditorSceneManager.OpenScene(ExpansionBuilder.ScenePath, OpenSceneMode.Single);
            foreach (var old in scene.GetRootGameObjects().Where(g => g.name == RootName)) Object.DestroyImmediate(old);
            var root = new GameObject(RootName).transform;
            Physics.SyncTransforms();

            Log.Add($"pickups: {PickupModels.RebuildScenePickups()} rebuilt as modelled props");
            SecurityNook(scene, root);
            LowerLevel(scene, root);
            RestaurantCabinet(scene, root);
            YardLockers(scene, root);
            MansionFinish(scene, root);
            StreetLamps(scene, root);
            ParkFurniture(scene, root);
            MansionArt(scene, root);
            MansionStudio(scene, root);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            File.WriteAllLines(LogFile, Log);
            Debug.Log("[LevelInteriorPass]\n" + string.Join("\n", Log));
        }

        public static void ApplyAndShoot()
        {
            Apply();
            LevelInteriorSurvey.After();
            Closeups("Recordings/LevelPolish_2026-10-20/interior_closeups");
        }

        public static void ApplyAndVerify()
        {
            Apply();
            ExpansionBuilder.BakePlayerNavigation();
            ExpansionValidation.Run();
            LevelInteriorSurvey.After();
            Closeups("Recordings/LevelPolish_2026-10-20/interior_closeups");
        }

        static IEnumerable<Transform> All(UnityEngine.SceneManagement.Scene s) => s.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true));

        // World bounds from the mesh, so re-runs work after the renderer was disabled by an earlier run.
        static Bounds MeshBounds(Transform t)
        {
            var mf = t.GetComponent<MeshFilter>();
            if (!mf || !mf.sharedMesh) return t.GetComponent<Renderer>().bounds;
            var lb = mf.sharedMesh.bounds; var b = new Bounds(t.TransformPoint(lb.center), Vector3.zero);
            for (int i = 0; i < 8; i++)
                b.Encapsulate(t.TransformPoint(lb.center + Vector3.Scale(lb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1))));
            return b;
        }

        static void HideRenderers(Transform t)
        {
            foreach (var r in t.GetComponentsInChildren<MeshRenderer>(true)) r.enabled = false;
        }

        // ---------- Wal-Debt security nook ----------
        static void SecurityNook(UnityEngine.SceneManagement.Scene scene, Transform root)
        {
            var g = ExpansionKit.Group(root, "Wal-Debt security nook fit-out");
            var all = All(scene).ToList();
            var laminate = Mat("Prop desk laminate (dark walnut)", new Color(.42f, .32f, .25f), .38f, 0, LibraryTexture("Wood_StainedDark_V0"), new Vector2(2, 1));
            var steelGrey = Mat("Prop powder-coat grey", new Color(.33f, .35f, .37f), .42f, .35f);
            var lockerBlue = Mat("Prop locker steel (blue grey)", new Color(.36f, .45f, .54f), .42f, .12f);
            var dark = Mat("Pickup dark plastic", new Color(.08f, .08f, .09f), .35f);
            var chrome = Mat("Prop brushed steel", new Color(.72f, .73f, .74f), .6f, .85f);
            var cream = Mat("Prop card stock", new Color(.9f, .87f, .78f), .2f);

            // Desk: the old block keeps its collider; a console desk goes in its place (front faces the room, -x).
            var deskBlock = all.FirstOrDefault(t => t.name == "Security desk");
            if (deskBlock)
            {
                var b = MeshBounds(deskBlock);
                HideRenderers(deskBlock);
                var d = new GameObject("Security console desk").transform; d.SetParent(g, false);
                d.position = new Vector3(b.center.x, b.min.y, b.center.z); d.rotation = Quaternion.Euler(0, -90, 0); // local +z = toward the room (-x)
                float len = b.size.z, depth = b.size.x;
                Part(d, "Desk top", RoundedBox("Prop_ConsoleTop", new Vector3(len + .02f, .04f, depth + .02f), .012f), laminate, new Vector3(0, .74f, 0));
                Part(d, "Modesty panel", RoundedBox("Prop_ConsoleModesty", new Vector3(len - .1f, .56f, .02f), .006f), steelGrey, new Vector3(0, .44f, -depth * .5f + .04f));
                Part(d, "End panel", RoundedBox("Prop_ConsoleEnd", new Vector3(.03f, .72f, depth - .02f), .008f), steelGrey, new Vector3(len * .5f - .02f, .36f, 0));
                // Drawer pedestal at the end away from the floor safe.
                float px = -len * .5f + .26f;
                Part(d, "Drawer pedestal", RoundedBox("Prop_ConsolePedestal", new Vector3(.42f, .7f, depth - .06f), .01f), steelGrey, new Vector3(px, .35f, 0));
                for (int i = 0; i < 3; i++)
                {
                    float y = .14f + i * .22f;
                    Part(d, "Drawer front", RoundedBox("Prop_ConsoleDrawer", new Vector3(.38f, .2f, .018f), .006f), steelGrey, new Vector3(px, y, depth * .5f - .02f));
                    Part(d, "Drawer pull", Rod("Prop_DrawerPull", .006f, .14f), chrome, new Vector3(px, y + .05f, depth * .5f), new Vector3(0, 0, 90));
                }
                Part(d, "Keyboard", RoundedBox("Prop_Keyboard", new Vector3(.44f, .018f, .14f), .006f), dark, new Vector3(.2f, .77f, .14f), new Vector3(0, 4, 0));
                Part(d, "Mouse", RoundedBox("Prop_Mouse", new Vector3(.06f, .025f, .1f), .012f), dark, new Vector3(.52f, .772f, .15f));
                Part(d, "Incident log binder", RoundedBox("Prop_Binder", new Vector3(.24f, .05f, .3f), .006f), Mat("Prop binder red", new Color(.45f, .08f, .07f), .3f), new Vector3(-.75f, .785f, .05f), new Vector3(0, 12, 0));
                Part(d, "Desk phone", RoundedBox("Prop_DeskPhone", new Vector3(.2f, .06f, .18f), .02f), dark, new Vector3(-.35f, .79f, -.12f), new Vector3(0, -8, 0));
                Log.Add($"nook: console desk over the block at {b.center:F2}");
            }
            else Log.Add("nook: security desk not found");

            // Lockers: staff lockers and the locker hiding spot (its blocks keep their colliders and logic).
            var lockers = all.Where(t => t.name == "Staff locker").ToList();
            var hideLocker = all.FirstOrDefault(t => t.name == "Locker body");
            if (hideLocker) lockers.Add(hideLocker);
            int n = 0;
            foreach (var l in lockers)
            {
                if (!l.GetComponent<MeshFilter>()) continue;
                var b = MeshBounds(l);
                if (l == hideLocker) foreach (var lv in l.parent.GetComponentsInChildren<Transform>(true).Where(x => x.name == "Locker louvre")) HideRenderers(lv);
                HideRenderers(l);
                var h = new GameObject("Steel locker").transform; h.SetParent(g, false);
                h.position = new Vector3(b.center.x, b.min.y, b.center.z); h.rotation = Quaternion.identity; // fronts face +z (into the nook)
                Part(h, "Plinth", RoundedBox("Prop_LockerPlinth", new Vector3(.56f, .1f, .52f), .01f), dark, new Vector3(0, .05f, -.01f));
                Part(h, "Carcass", RoundedBox("Prop_LockerCarcass", new Vector3(.58f, 1.86f, .56f), .012f), lockerBlue, new Vector3(0, 1.03f, 0));
                Part(h, "Door", RoundedBox("Prop_LockerDoor", new Vector3(.5f, 1.74f, .02f), .008f), lockerBlue, new Vector3(0, 1.04f, .285f));
                for (int k = 0; k < 5; k++)
                {
                    Part(h, "Vent louvre", RoundedBox("Prop_LockerVent", new Vector3(.3f, .012f, .012f), .004f), dark, new Vector3(0, 1.66f + k * .04f, .298f));
                    Part(h, "Vent louvre", RoundedBox("Prop_LockerVent", new Vector3(.3f, .012f, .012f), .004f), dark, new Vector3(0, .28f + k * .04f, .298f));
                }
                Part(h, "Handle", RoundedBox("Prop_LockerHandle", new Vector3(.022f, .13f, .03f), .008f), chrome, new Vector3(.19f, 1.05f, .305f));
                Part(h, "Number plate", RoundedBox("Prop_LockerPlate", new Vector3(.08f, .035f, .004f), .002f), cream, new Vector3(0, 1.5f, .297f));
                n++;
            }
            Log.Add($"nook: {n} lockers modelled (including the hiding locker)");

            // A surface fluorescent over the lockers: the nook only had the monitor glow, so the hiding locker was a black slab.
            if (lockers.Count > 0)
            {
                var c = lockers.Select(l => MeshBounds(l).center).Aggregate((a, b) => a + b) / lockers.Count;
                var front = hideLocker ? hideLocker.parent.forward : Vector3.forward;
                var at = new Vector3(c.x, 0, c.z) + front * 1.2f;
                float ceil = Physics.Raycast(new Vector3(at.x, 1.6f, at.z), Vector3.up, out var hit, 6, ~0, QueryTriggerInteraction.Ignore) ? hit.point.y : 3.2f;
                ShopLight(g, "Nook ceiling fluorescent", new Vector3(at.x, ceil - .04f, at.z), Quaternion.LookRotation(front), 0, new Color(.85f, .92f, 1f), 7f);
                Log.Add($"nook: ceiling fluorescent at {at.x:F1},{ceil:F2},{at.z:F1}");
            }

            // Punch clock with a card rack, replacing the grey block.
            var clock = all.FirstOrDefault(t => t.name == "Time clock");
            if (clock)
            {
                var b = MeshBounds(clock); HideRenderers(clock);
                var h = new GameObject("Punch clock and card rack").transform; h.SetParent(g, false);
                h.position = new Vector3(b.center.x, b.center.y, b.max.z); h.rotation = Quaternion.Euler(0, 180, 0); // face -z, away from the wall
                Part(h, "Clock body", RoundedBox("Prop_PunchClockBody", new Vector3(.24f, .3f, .1f), .018f), Mat("Prop punch clock beige", new Color(.74f, .71f, .63f), .4f), new Vector3(0, 0, .05f));
                Part(h, "Dial", Lathe("Prop_PunchClockDial", new[] { new Vector2(0, 0), new Vector2(.055f, 0), new Vector2(.057f, .004f), new Vector2(0, .004f) }, 28), cream, new Vector3(0, .055f, .1f), new Vector3(90, 0, 0));
                Part(h, "Display", RoundedBox("Prop_PunchClockDisplay", new Vector3(.12f, .035f, .006f), .003f), Mat("Prop LCD glow", new Color(.1f, .2f, .12f), .6f, 0, null, null, new Color(.15f, .55f, .25f)), new Vector3(0, -.06f, .1f));
                Part(h, "Card slot", RoundedBox("Prop_PunchClockSlot", new Vector3(.1f, .01f, .03f), .003f), dark, new Vector3(0, .15f, .06f));
                Part(h, "Card rack", RoundedBox("Prop_CardRack", new Vector3(.14f, .32f, .035f), .006f), steelGrey, new Vector3(-.26f, 0, .02f));
                for (int k = 0; k < 4; k++)
                    Part(h, "Time card", RoundedBox("Prop_TimeCard", new Vector3(.09f, .14f, .003f), .001f), cream, new Vector3(-.26f + (k % 2) * .02f - .01f, .08f + (k - 2) * .02f, .04f + k * .002f));
                Log.Add($"nook: punch clock at {b.center:F2}");
            }
        }

        // ---------- Mansion lower level ----------
        static float FloorY(Vector3 p, float fallback)
        {
            return Physics.Raycast(p + Vector3.up * 1.5f, Vector3.down, out var h, 3, ~0, QueryTriggerInteraction.Ignore) ? h.point.y : fallback;
        }

        static void LowerLevel(UnityEngine.SceneManagement.Scene scene, Transform root)
        {
            var g = ExpansionKit.Group(root, "Mansion lower level — enclosure, lighting and basement fit-out");
            var all = All(scene).ToList();
            // The mansion's interior walls are multi-material (oak skirting, plaster): take each by name.
            var wallMats = all.Where(t => t.name.Contains("SM_Mansion_Wall_Int") && t.GetComponent<Renderer>() && t.position.y < -1)
                .SelectMany(t => t.GetComponent<Renderer>().sharedMaterials).Where(m => m).ToList();
            var plaster = wallMats.FirstOrDefault(m => m.name.StartsWith("Warm gallery plaster")) ?? ExpansionKit.Lib("Paint_Gray_V0");
            var oak = wallMats.FirstOrDefault(m => m.name.StartsWith("Smoked oak joinery")) ?? plaster;
            float north = FloorY(new Vector3(5, -6, 87), -6.2f);
            Log.Add($"lower: north room floor {north:F2}, wall material {plaster.name}");

            // Outer walls where the source mansion had none (it opened onto a hillside the Detroit site lacks).
            var walls = ExpansionKit.Group(g, "Enclosure walls");
            float top = .05f, bottom = north - .15f, h = top - bottom, cy = (top + bottom) * .5f;
            void Wall(string name, float x0, float x1, float z0, float z1)
            {
                var c = new Vector3((x0 + x1) * .5f, cy, (z0 + z1) * .5f);
                ExpansionKit.Block(walls, name, c, new Vector3(x1 - x0, h, z1 - z0), plaster, true, 2);
            }
            Wall("West wall", .25f, .45f, 82.6f, 91.25f);
            Wall("Raised-slab edge wall (closes the step down from the sealed south-west slab)", .25f, 9.3f, 82.6f, 82.8f);
            Wall("East wall", 18.2f, 18.4f, 81.4f, 91.25f);
            Wall("North wall west of the seal", .25f, 4.05f, 90.95f, 91.25f);
            Wall("North wall east of the seal", 16.95f, 18.4f, 90.95f, 91.25f);
            void Skirting(float x0, float x1, float z0, float z1) =>
                ExpansionKit.Block(walls, "Oak skirting", new Vector3((x0 + x1) * .5f, north + .06f, (z0 + z1) * .5f), new Vector3(x1 - x0, .12f, z1 - z0), oak, false, 1);
            Skirting(.45f, .468f, 82.8f, 90.95f);
            Skirting(.45f, 9.3f, 82.8f, 82.818f);
            Skirting(18.182f, 18.2f, 82.8f, 90.95f);
            Skirting(.45f, 4.05f, 90.932f, 90.95f);
            Skirting(16.95f, 18.2f, 90.932f, 90.95f);

            // Ceiling only where nothing covers the room within 1 m above head height.
            var ceiling = ExpansionKit.Group(g, "Ceiling where the main floor left it open");
            int tiles = 0;
            for (float x = .25f; x < 18.4f; x += 1.025f)
                for (float z = 82.6f; z < 91.25f; z += 1.0f)
                {
                    float w = Mathf.Min(1.025f, 18.4f - x), d = Mathf.Min(1.0f, 91.25f - z);
                    var c = new Vector3(x + w * .5f, -1.0f, z + d * .5f);
                    if (Physics.Raycast(c, Vector3.up, 1.2f, ~0, QueryTriggerInteraction.Ignore)) continue;
                    ExpansionKit.Block(ceiling, "Ceiling panel", new Vector3(c.x, -.1f, c.z), new Vector3(w, .1f, d), plaster, false, 2, 0, false);
                    tiles++;
                }
            Log.Add($"lower: 5 enclosure walls, {tiles} ceiling panels where the room was open above");

            // Industrial pendants: the room is ~6 m tall, so the lamps hang on drop rods.
            var lamps = ExpansionKit.Group(g, "Basement pendants");
            var black = Mat("Prop enamel black", new Color(.05f, .05f, .055f), .5f, .2f);
            var bulb = Mat("Prop warm bulb", new Color(1f, .9f, .7f), .6f, 0, null, null, new Color(3f, 2.1f, 1.1f));
            foreach (var p in new[] { new Vector3(3.5f, 0, 86.8f), new Vector3(8.6f, 0, 89.2f), new Vector3(15.2f, 0, 86.8f) })
            {
                float y = north + 3.2f;
                Part(lamps, "Drop rod", Rod("Prop_DropRod", .008f, -.15f - y), black, new Vector3(p.x, (y - .15f) * .5f, p.z));
                Part(lamps, "Pendant shade", Lathe("Prop_PendantShade", new[] {
                    new Vector2(.03f, .16f), new Vector2(.04f, .14f), new Vector2(.07f, .07f), new Vector2(.19f, -.02f), new Vector2(.2f, -.03f), new Vector2(.195f, -.03f),
                    new Vector2(.185f, -.02f), new Vector2(.065f, .06f), new Vector2(.035f, .13f) }, 28), black, new Vector3(p.x, y, p.z));
                Part(lamps, "Bulb", Lathe("Prop_PendantBulb", new[] { new Vector2(0, .06f), new Vector2(.02f, .055f), new Vector2(.035f, .02f), new Vector2(.03f, -.01f), new Vector2(0, -.025f) }, 16), bulb, new Vector3(p.x, y, p.z), null, null, false);
                ExpansionKit.Light(lamps, "Pendant light", new Vector3(p.x, y - .1f, p.z), new Color(1f, .82f, .58f), 16f, 10, LightType.Spot, false, 125);
            }

            // Basement fit-out along the walls; the stair foot (x 8.5-13.5) and the room centre stay clear.
            var fit = ExpansionKit.Group(g, "Basement fit-out");
            float wallN = 90.95f, wallW = .45f, wallE = 18.2f;
            Against(fit, Homes + "DHI_Water_Heater.prefab", new Vector3(1.0f, north, wallN), Vector3.back);
            Against(fit, Homes + "DHI_Clothes_Dryer.prefab", new Vector3(2.4f, north, wallN), Vector3.back);
            Against(fit, Homes + "DHI_Workbench.prefab", new Vector3(5.4f, north, wallN), Vector3.back);
            Against(fit, Homes + "DHI_Tool_Pegboard.prefab", new Vector3(5.4f, north + 1.05f, wallN), Vector3.back, false, true, false);
            Against(fit, Homes + "DMH_Bookshelf_V2.prefab", new Vector3(14.6f, north, wallN), Vector3.back);
            Against(fit, Homes + "DHI_Tool_Cabinet.prefab", new Vector3(wallW, north, 85.4f), Vector3.right);
            var tote = Against(fit, Homes + "DHI_Color_Block_Storage_Tote.prefab", new Vector3(wallW, north, 83.6f), Vector3.right);
            if (tote) Stack(fit, Homes + "DHI_Color_Block_Storage_Tote.prefab", tote, 2);
            var carton = Against(fit, Homes + "DHI_Storage_Carton.prefab", new Vector3(17.5f, north, wallN), Vector3.back);
            if (carton) Stack(fit, Homes + "DHI_Storage_Carton.prefab", carton, 2);
            Against(fit, Homes + "DHI_Storage_Carton.prefab", new Vector3(16.8f, north, wallN), Vector3.back);
            Against(fit, Homes + "DHI_Three_Seat_Sofa.prefab", new Vector3(wallE, north, 84.6f), Vector3.left);
            Against(fit, Homes + "DHI_Living_Rug.prefab", new Vector3(16.0f, north + .005f, 84.6f), Vector3.left, false, false, false);
            var floorLamp = Against(fit, Homes + "DHI_Floor_Lamp.prefab", new Vector3(wallE, north, 82.95f + .35f), Vector3.left);
            if (floorLamp)
            {
                var lb = Bounds(floorLamp);
                ExpansionKit.Light(lamps, "Floor lamp glow", new Vector3(lb.center.x, lb.max.y - .25f, lb.center.z), new Color(1f, .78f, .5f), 2.2f, 5, LightType.Point);
            }
            // Workshop strip light hung over the bench on chains.
            ShopLight(lamps, "Workbench shop light", new Vector3(5.4f, north + 2.45f, wallN - .45f), Quaternion.identity, .55f, new Color(.88f, .94f, 1f), 9f);
            Log.Add($"lower: {fit.childCount} fit-out props, 3 pendants, floor lamp glow, workbench shop light, oak skirting");
        }

        // Basement fit-out collision is off. The validation path from hunter spawn 1 to the upstairs bath (directly
        // above) is at the navmesh search-node limit: any fit-out collider, even three boxes or four wall-flush strips,
        // turns it PathPartial (Recordings/LevelPolish_2026-10-20/nav_experiment*.txt). Turn this on once long
        // paths have headroom; each prop then gets one oriented box (one per stack).
        const bool BasementCollision = false;

        // Instantiates a prefab with its front facing `facing`, back flush against the wall plane through `at`.
        // Pack props are authored facing +z. Their mesh colliders are replaced by one box, or by none.
        static GameObject Against(Transform parent, string path, Vector3 at, Vector3 facing, bool toFloor = true, bool flush = true, bool collide = true)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!asset) { Log.Add("missing prefab " + path); return null; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, parent);
            go.transform.rotation = Quaternion.LookRotation(facing, Vector3.up);
            go.transform.position = at;
            foreach (var lod in go.GetComponentsInChildren<LODGroup>(true).Where(l => l.gameObject != go)) Object.DestroyImmediate(lod); // nested pack LODGroups
            Physics.SyncTransforms();
            var b = Bounds(go);
            var shift = Vector3.zero;
            if (flush)
            {
                // Move along the facing axis so the back face touches the wall plane.
                float back = Vector3.Dot(b.center - at, facing) - Mathf.Abs(Vector3.Dot(b.extents, new Vector3(Mathf.Abs(facing.x), Mathf.Abs(facing.y), Mathf.Abs(facing.z))));
                shift += -facing * (back - .02f);
                // Centre on the requested point along the wall.
                var along = Vector3.Cross(Vector3.up, facing);
                shift += -along * Vector3.Dot(b.center - at, along);
            }
            else shift += new Vector3(at.x - b.center.x, 0, at.z - b.center.z);
            if (toFloor || !flush) shift.y = at.y - b.min.y;
            go.transform.position += shift;
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.isStatic = true;
            BoxCollision(go, collide && BasementCollision ? go : null);
            return go;
        }

        // Removes the prop's own colliders; when `box` is given, fits one BoxCollider on it around go (in box's frame).
        static void BoxCollision(GameObject go, GameObject box)
        {
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
            if (!box) return;
            var existing = box.GetComponent<BoxCollider>();
            var b = Bounds(go); var t = box.transform;
            var local = new Bounds(t.InverseTransformPoint(b.center), Vector3.zero);
            for (int i = 0; i < 8; i++)
                local.Encapsulate(t.InverseTransformPoint(b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1))));
            if (existing) local.Encapsulate(new Bounds(existing.center, existing.size));
            var col = existing ? existing : box.AddComponent<BoxCollider>();
            col.center = local.center; col.size = local.size;
        }

        // Surface or chain-hung twin-tube fluorescent (1.22 m), long axis along the local x of `rotation`.
        static void ShopLight(Transform parent, string name, Vector3 top, Quaternion rotation, float chainDrop, Color color, float intensity)
        {
            var enamel = Mat("Prop enamel white", new Color(.86f, .87f, .85f), .5f, .1f);
            var tube = Mat("Prop fluorescent tube", new Color(.95f, .97f, 1f), .6f, 0, null, null, new Color(2.6f, 2.8f, 3f));
            var steel = Mat("Prop brushed steel", new Color(.72f, .73f, .74f), .6f, .85f);
            var t = new GameObject(name).transform; t.SetParent(parent, false); t.position = top; t.rotation = rotation;
            if (chainDrop > 0)
                foreach (int s in new[] { -1, 1 })
                    Part(t, "Hanging chain", Rod("Prop_LightChain_" + chainDrop.ToString("F2"), .004f, chainDrop), steel, new Vector3(s * .45f, -chainDrop * .5f, 0), null, null, false);
            float y = -chainDrop - .035f;
            Part(t, "Housing", RoundedBox("Prop_ShopLightHousing", new Vector3(1.24f, .06f, .2f), .012f), enamel, new Vector3(0, y, 0));
            foreach (int s in new[] { -1, 1 })
            {
                Part(t, "Tube", Rod("Prop_FluorescentTube", .013f, 1.18f), tube, new Vector3(0, y - .045f, s * .045f), new Vector3(0, 0, 90), null, false);
                Part(t, "End cap", RoundedBox("Prop_ShopLightEndCap", new Vector3(.025f, .05f, .18f), .006f), enamel, new Vector3(s * .6f, y - .035f, 0));
            }
            ExpansionKit.Light(t, "Tube light", new Vector3(0, y - .1f, 0), color, intensity, 7, LightType.Spot, false, 130);
        }

        // ---------- Mansion: partition tops and untopped slabs ----------
        // The main-floor redesign's plaster partitions stop 4-37 cm under the slab above, leaving slots at the ceiling.
        // Over the dining wing the upstairs slab has no rendered top, so from the upstairs bath's glazed door the
        // partition tops below read as floating white boxes. Fillers close the slots; a roof membrane tops the slabs.
        static void MansionFinish(UnityEngine.SceneManagement.Scene scene, Transform root)
        {
            var g = ExpansionKit.Group(root, "Mansion finish — partition fillers and lower-roof membrane");
            var renderers = All(scene).Select(t => t.GetComponent<MeshRenderer>()).Where(r => r && r.enabled && r.gameObject.activeInHierarchy && !r.transform.IsChildOf(root)).ToList();
            int fillers = 0;
            foreach (var w in renderers.Where(r => r.name == "Plaster wall" && r.GetComponent<MeshFilter>()))
            {
                var b = w.bounds;
                var above = renderers.Where(r => r != w && r.bounds.size.x > 1.5f && r.bounds.size.z > 1.5f && r.bounds.min.y > b.max.y - .05f && r.bounds.min.y < b.max.y + 2 &&
                                                 r.bounds.min.x < b.center.x && r.bounds.max.x > b.center.x && r.bounds.min.z < b.center.z && r.bounds.max.z > b.center.z)
                                     .OrderBy(r => r.bounds.min.y).FirstOrDefault();
                if (!above) continue;
                float gap = above.bounds.min.y - b.max.y;
                if (gap < .03f || gap > 1f) continue;
                var t = w.transform; var lb = w.GetComponent<MeshFilter>().sharedMesh.bounds;
                var size = Vector3.Scale(lb.size, t.lossyScale);
                var f = ExpansionKit.Block(g, "Partition filler (" + w.transform.parent.name + ")", Vector3.zero, new Vector3(size.x, gap + .02f, size.z), w.sharedMaterial, false, 2, 0, false);
                f.transform.rotation = t.rotation;
                var c = t.TransformPoint(lb.center); f.transform.position = new Vector3(c.x, b.max.y + gap * .5f, c.z);
                fillers++;
            }
            Log.Add($"mansion: {fillers} partition fillers closing the slots under the slab");

            // Upstairs slabs (y 4.6-5.8) whose top faces don't render and that have no floor finish on them.
            var membrane = Mat("Prop roof membrane (charcoal)", new Color(.2f, .2f, .21f), .22f, 0, LibraryTexture("Concrete_Aged_V1"), new Vector2(6, 6));
            int decks = 0;
            foreach (var slab in renderers.Where(r => r.name.Contains("SM_Mansion_02_Floor_A") && r.bounds.center.y > 4.6f && r.bounds.center.y < 5.8f))
            {
                var b = slab.bounds;
                if (UpwardTopArea(slab) > .3f * b.size.x * b.size.z) continue;
                bool finished = renderers.Any(r => r != slab && r.bounds.min.y > b.max.y - .1f && r.bounds.min.y < b.max.y + .3f &&
                                                   r.bounds.size.x > 2 && r.bounds.size.z > 2 && r.bounds.Contains(new Vector3(b.center.x, r.bounds.center.y, b.center.z)));
                if (finished) continue;
                ExpansionKit.Block(g, "Lower-roof membrane over " + slab.name, new Vector3(b.center.x, b.max.y + .006f, b.center.z), new Vector3(b.size.x, .012f, b.size.z), membrane, false, 4, 0, false);
                decks++;
                Log.Add($"mansion: membrane on {slab.name} at {b.center:F1} size {b.size:F1}");
            }
            Log.Add($"mansion: {decks} untopped upstairs slabs given a roof membrane");
        }

        // World area of the renderer's up-facing triangles within 6 cm of its top.
        static float UpwardTopArea(MeshRenderer r)
        {
            var mf = r.GetComponent<MeshFilter>(); var mesh = mf ? mf.sharedMesh : null; if (!mesh) return 0;
            using var data = Mesh.AcquireReadOnlyMeshData(mesh);
            var md = data[0];
            using var v = new Unity.Collections.NativeArray<Vector3>(md.vertexCount, Unity.Collections.Allocator.Temp);
            md.GetVertices(v);
            var m = r.transform.localToWorldMatrix; float top = r.bounds.max.y, area = 0;
            for (int sub = 0; sub < md.subMeshCount; sub++)
            {
                using var idx = new Unity.Collections.NativeArray<int>(md.GetSubMesh(sub).indexCount, Unity.Collections.Allocator.Temp);
                md.GetIndices(idx, sub);
                for (int i = 0; i + 2 < idx.Length; i += 3)
                {
                    Vector3 a = m.MultiplyPoint3x4(v[idx[i]]), b = m.MultiplyPoint3x4(v[idx[i + 1]]), c = m.MultiplyPoint3x4(v[idx[i + 2]]);
                    var n = Vector3.Cross(b - a, c - a);
                    if (n.y > 0 && n.y > .9f * n.magnitude && Mathf.Min(a.y, b.y, c.y) > top - .06f) area += n.magnitude * .5f;
                }
            }
            return area;
        }

        // ---------- Street lamps ----------
        // Every street lamp was a 13 cm box pole with a flat slab head. They become post-top LED luminaires on a
        // tapered round pole; the pole box keeps its collider and the lights are untouched. Lamps in the mansion
        // grounds (already carriage lanterns) are skipped.
        static void StreetLamps(UnityEngine.SceneManagement.Scene scene, Transform root)
        {
            var g = ExpansionKit.Group(root, "Street lamps (modelled post-top luminaires)");
            var paint = Mat("Prop lamp pole paint (graphite)", new Color(.16f, .17f, .18f), .38f, .35f);
            var cast = Mat("Prop cast iron base", new Color(.11f, .11f, .12f), .3f, .4f);
            var shaft = Lathe("Prop_LampPoleShaft", new[] { new Vector2(.075f, 0), new Vector2(.072f, 1.2f), new Vector2(.06f, 3.6f), new Vector2(.052f, 4.62f), new Vector2(0, 4.62f) }, 18);
            var baseMesh = Lathe("Prop_LampPoleBase", new[] { new Vector2(0, 0), new Vector2(.2f, 0), new Vector2(.2f, .04f), new Vector2(.17f, .06f), new Vector2(.14f, .12f), new Vector2(.12f, .32f),
                new Vector2(.135f, .36f), new Vector2(.135f, .4f), new Vector2(.09f, .46f), new Vector2(.08f, .5f), new Vector2(0, .5f) }, 20);
            var canopy = Lathe("Prop_LampCanopy", new[] { new Vector2(0, 0), new Vector2(.33f, 0), new Vector2(.36f, 0), new Vector2(.36f, .03f), new Vector2(.34f, .05f),
                new Vector2(.2f, .1f), new Vector2(.06f, .16f), new Vector2(.05f, .2f), new Vector2(0, .2f) }, 32); // profiles run bottom-centre, out, up
            var neck = Lathe("Prop_LampNeck", new[] { new Vector2(0, 0), new Vector2(.055f, 0), new Vector2(.055f, .2f), new Vector2(0, .2f) }, 16);
            var diffuser = Lathe("Prop_LampDiffuser", new[] { new Vector2(0, -.035f), new Vector2(.2f, -.03f), new Vector2(.3f, -.012f), new Vector2(.32f, .002f), new Vector2(0, .002f) }, 32);
            int n = 0;
            foreach (var lamp in All(scene).Where(t => t.name == "Street lamp").ToList())
            {
                var head = lamp.Find("Lamp head"); var pole = lamp.Find("Pole");
                if (!head || !pole || !head.GetComponent<MeshRenderer>()) continue;
                // Same rule as MansionInteriorRenovation.GardenLamps: these became carriage lanterns.
                var p = lamp.position;
                if (lamp.parent && lamp.parent.name.StartsWith("Exterior lamps") && p.z > 44.5f && p.z < 142 && p.x > -44 && p.x < 66) continue;
                // The old slab head had no glow of its own (the light 12 cm under it lit it), so the diffuser gets an
                // emissive material in the lamp's own light colour.
                var light = lamp.GetComponentInChildren<Light>(true);
                var lc = light ? light.color : new Color(1, .72f, .38f);
                var lens = Mat("Prop lamp diffuser " + ColorUtility.ToHtmlStringRGB(lc), Color.Lerp(lc, Color.white, .25f), .6f, 0, null, null, lc * 2.2f);
                HideRenderers(head); HideRenderers(pole);
                var b = MeshBounds(pole);
                foreach (var lens0 in All(scene).Where(x => x.name == "Frosted streetlamp underside" && new Vector2(x.position.x - b.center.x, x.position.z - b.center.z).magnitude < .6f).ToList())
                    HideRenderers(lens0); // old lens slab from DetroitHorrorPolishBuilder, now inside the canopy
                var t = new GameObject("Post-top street lamp").transform; t.SetParent(g, false);
                t.position = new Vector3(b.center.x, b.min.y, b.center.z);
                Part(t, "Cast base", baseMesh, cast, Vector3.zero);
                Part(t, "Access door", RoundedBox("Prop_LampAccessDoor", new Vector3(.07f, .16f, .012f), .004f), cast, new Vector3(0, .24f, .118f), new Vector3(-4, 0, 0));
                Part(t, "Tapered pole", shaft, paint, Vector3.zero);
                // The existing light sits at 4.8 m, just under the diffuser.
                Part(t, "Neck", neck, paint, new Vector3(0, 4.62f, 0), null, new Vector3(1, 1.25f, 1));
                Part(t, "Canopy", canopy, paint, new Vector3(0, 4.865f, 0));
                Part(t, "Diffuser", diffuser, lens, new Vector3(0, 4.865f, 0), null, null, false);
                n++;
            }
            Log.Add($"street: {n} street lamps rebuilt as post-top luminaires");
        }

        // ---------- Park furniture: benches, wayfinding markers, half-court hoop upright ----------
        static void ParkFurniture(UnityEngine.SceneManagement.Scene scene, Transform root)
        {
            var g = ExpansionKit.Group(root, "Park furniture — benches, wayfinding markers, hoop upright");
            var iron = Mat("Prop cast iron (black)", new Color(.07f, .07f, .075f), .38f, .5f);
            var all = All(scene).ToList();

            // Benches: two box legs and box slats become cast-iron end frames with rounded timber slats.
            int benches = 0;
            foreach (var bench in all.Where(t => t.name == "Weathered park bench"))
            {
                var seats = bench.GetComponentsInChildren<Transform>(true).Where(t => t.name == "Seat board").ToList();
                var backs = bench.GetComponentsInChildren<Transform>(true).Where(t => t.name == "Backrest board").ToList();
                if (seats.Count == 0 || backs.Count == 0) continue;
                var wood = seats[0].GetComponent<MeshRenderer>().sharedMaterial;
                foreach (var c in bench.GetComponentsInChildren<Transform>(true).Where(t => t.name == "Seat board" || t.name == "Backrest board" || t.name == "Bench leg")) HideRenderers(c);
                // Local frame: x along the bench, +z towards the sitter (away from the backrest).
                var seatC = seats.Select(t => MeshBounds(t).center).Aggregate((a, b) => a + b) / seats.Count;
                var backC = backs.Select(t => MeshBounds(t).center).Aggregate((a, b) => a + b) / backs.Count;
                var away = seatC - backC; away.y = 0; away.Normalize();
                var along = Vector3.Cross(Vector3.up, away);
                float length = MeshBounds(seats[0]).size.magnitude > 0 ? Vector3.Scale(MeshBounds(seats[0]).size, new Vector3(Mathf.Abs(along.x), 0, Mathf.Abs(along.z))).magnitude : 1.8f;
                var h = new GameObject("Park bench (modelled)").transform; h.SetParent(g, false);
                h.SetPositionAndRotation(new Vector3(seatC.x, bench.position.y, seatC.z), Quaternion.LookRotation(away));
                foreach (float x in new[] { -length * .5f + .12f, length * .5f - .12f })
                {
                    Part(h, "Front leg", Rod("Prop_BenchLeg", .022f, .44f), iron, new Vector3(x, .22f, .2f), new Vector3(-6, 0, 0));
                    Part(h, "Rear leg and back support", Rod("Prop_BenchRearLeg", .022f, .98f), iron, new Vector3(x, .46f, -.28f), new Vector3(-14, 0, 0)); // leans back
                    Part(h, "Seat rail", RoundedBox("Prop_BenchSeatRail", new Vector3(.04f, .05f, .5f), .012f), iron, new Vector3(x, .405f, 0));
                    Part(h, "Arm rest", RoundedBox("Prop_BenchArm", new Vector3(.05f, .035f, .46f), .014f), iron, new Vector3(x, .66f, .03f));
                    Part(h, "Arm scroll", Arc("Prop_BenchArmScroll", .06f, .016f, -90, 120, 12, 8), iron, new Vector3(x, .6f, .26f), new Vector3(0, 90, 0));
                    Part(h, "Foot", RoundedBox("Prop_BenchFoot", new Vector3(.07f, .025f, .12f), .008f), iron, new Vector3(x, .012f, .21f));
                    Part(h, "Foot", RoundedBox("Prop_BenchFoot", new Vector3(.07f, .025f, .12f), .008f), iron, new Vector3(x, .012f, -.16f));
                }
                for (int k = 0; k < 4; k++)
                    Part(h, "Seat slat", RoundedBox("Prop_BenchSlat_" + length.ToString("F2"), new Vector3(length, .035f, .085f), .012f), wood, new Vector3(0, .45f, -.17f + k * .11f));
                for (int k = 0; k < 3; k++)
                {
                    float y = .6f + k * .11f; // on the back supports' 14 degree line, just in front of them
                    Part(h, "Back slat", RoundedBox("Prop_BenchSlat_" + length.ToString("F2"), new Vector3(length, .035f, .085f), .012f), wood,
                        new Vector3(0, y, -.28f - .249f * (y - .46f) + .035f), new Vector3(-104, 0, 0));
                }
                benches++;
            }

            // District wayfinding markers: square post + plain board become a capped post and a framed sign board.
            int markers = 0;
            foreach (var m in all.Where(t => t.name == "District wayfinding marker"))
            {
                var post = m.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Post");
                var board = m.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Color landmark board");
                if (!post || !board) continue;
                var postMat = post.GetComponent<MeshRenderer>().sharedMaterial; var boardMat = board.GetComponent<MeshRenderer>().sharedMaterial;
                HideRenderers(post); HideRenderers(board);
                var pb = MeshBounds(post); var bb = MeshBounds(board);
                // Board frame: local x along the board's long side, z through it.
                var bx = bb.size.x >= bb.size.z ? Vector3.right : Vector3.forward;
                float w = Mathf.Max(bb.size.x, bb.size.z), hgt = bb.size.y, thick = Mathf.Min(bb.size.x, bb.size.z);
                var t0 = new GameObject("Wayfinding marker (modelled)").transform; t0.SetParent(g, false);
                t0.SetPositionAndRotation(new Vector3(pb.center.x, pb.min.y, pb.center.z), Quaternion.LookRotation(Vector3.Cross(bx, Vector3.up)));
                Part(t0, "Routed post", RoundedBox("Prop_MarkerPost", new Vector3(.13f, pb.size.y - .05f, .13f), .018f), postMat, new Vector3(0, (pb.size.y - .05f) * .5f, 0));
                Part(t0, "Post cap", RoundedBox("Prop_MarkerCap", new Vector3(.17f, .05f, .17f), .015f), iron, new Vector3(0, pb.size.y - .025f, 0));
                var bc = t0.InverseTransformPoint(bb.center);
                Part(t0, "Sign board", RoundedBox("Prop_MarkerBoard_" + w.ToString("F2"), new Vector3(w, hgt, thick), .03f), boardMat, bc);
                foreach (int sy in new[] { -1, 1 })
                    Part(t0, "Board frame", RoundedBox("Prop_MarkerFrameH_" + w.ToString("F2"), new Vector3(w + .03f, .03f, thick + .012f), .01f), iron, bc + new Vector3(0, sy * hgt * .5f, 0));
                foreach (int sx in new[] { -1, 1 })
                    Part(t0, "Board frame", RoundedBox("Prop_MarkerFrameV_" + hgt.ToString("F2"), new Vector3(.03f, hgt + .03f, thick + .012f), .01f), iron, bc + new Vector3(sx * w * .5f, 0, 0));
                foreach (int sz in new[] { -1, 1 })
                    Part(t0, "Carriage bolt", Lathe("Prop_CarriageBolt", new[] { new Vector2(0, 0), new Vector2(.014f, 0), new Vector2(.012f, .006f), new Vector2(0, .009f) }, 10), iron,
                        new Vector3(0, bc.y + hgt * .32f, sz * (thick * .5f)), new Vector3(sz * 90, 0, 0));
                markers++;
            }

            // Half-court hoop upright: square box becomes a round padded pole on a base plate.
            int hoops = 0;
            foreach (var up in all.Where(t => t.name == "Hoop upright"))
            {
                var ub = MeshBounds(up); HideRenderers(up);
                var steel = Mat("Prop galvanised steel", new Color(.6f, .62f, .62f), .45f, .6f);
                var pad = Mat("Prop hoop pole padding (navy)", new Color(.08f, .12f, .25f), .25f);
                var t1 = new GameObject("Hoop pole (modelled)").transform; t1.SetParent(g, false); t1.position = new Vector3(ub.center.x, ub.min.y, ub.center.z);
                Part(t1, "Base plate", RoundedBox("Prop_HoopBasePlate", new Vector3(.36f, .025f, .36f), .006f), steel, new Vector3(0, .012f, 0));
                Part(t1, "Pole", Lathe("Prop_HoopPole", new[] { new Vector2(.065f, 0), new Vector2(.06f, ub.size.y), new Vector2(0, ub.size.y) }, 18), steel, Vector3.zero);
                Part(t1, "Safety padding", Lathe("Prop_HoopPad", new[] { new Vector2(0, .3f), new Vector2(.1f, .3f), new Vector2(.105f, .33f), new Vector2(.105f, 1.77f), new Vector2(.1f, 1.8f), new Vector2(0, 1.8f) }, 20), pad, Vector3.zero);
                hoops++;
            }
            Log.Add($"park: {benches} benches, {markers} wayfinding markers and {hoops} hoop upright modelled");
        }

        // ---------- Original mansion canvases: deterministic wall probes, render-only ----------
        const string ArtViewsFile = "Recordings/LevelPolish_2026-10-20/mansion_art_views.tsv";
        struct ArtWall
        {
            public string room;
            public Vector3 at, normal;
            public float width, span;
        }

        static void MansionArt(UnityEngine.SceneManagement.Scene scene, Transform root)
        {
            Physics.SyncTransforms();
            int colliderCount = All(scene).Count(t => t.GetComponent<Collider>());
            var rs = All(scene).Select(t => t.GetComponent<Renderer>()).Where(r => r && (r is MeshRenderer || r is SkinnedMeshRenderer) &&
                !r.name.StartsWith("Drifting ground mist") && r.enabled && r.gameObject.activeInHierarchy).ToArray();
            bool Plaster(Renderer r) => r && r.sharedMaterials.Any(m => m && m.name.StartsWith("Warm gallery plaster"));
            Renderer WallRenderer(Collider c) => c.GetComponent<Renderer>() ?? c.GetComponentInParent<Renderer>();
            bool ArtName(string name)
            {
                name = name.ToLowerInvariant();
                return name.Contains("canvas") || name.Contains("artwork") || name.Contains("wall_art") || name.Contains("painting") || name.Contains("framed art");
            }
            var existing = rs.Where(r => ArtName(r.name) || r.sharedMaterials.Any(m => m && ArtName(m.name)))
                .Select(r => r.bounds.center).ToList();
            var doors = All(scene).Where(t => t.GetComponent<ProjectHollywood.Interaction.DoorInteractable>()).ToArray();
            var doorBounds = doors.SelectMany(t => t.GetComponentsInChildren<Renderer>()).Where(r => r.enabled).Select(r => r.bounds).ToArray();
            var probes = new[] {
                ("foyer", new Vector3(16, .3f, 62)), ("main_hall", new Vector3(0, .3f, 65)),
                ("dining_wing", new Vector3(8, .3f, 101)), ("home_gym", new Vector3(12, .3f, 120)),
                ("kitchen", new Vector3(26, .3f, 86)), ("west_wing", new Vector3(-2, .3f, 109)),
                ("upstairs_bedroom", new Vector3(0, 5.3f, 89)), ("upstairs_bath", new Vector3(14, 5.3f, 91)),
                ("upstairs_gallery", new Vector3(8, 5.3f, 80)),
                ("foyer", new Vector3(18, .3f, 66)), ("main_hall", new Vector3(-2, .3f, 70)),
                ("upstairs_corridor", new Vector3(0, 5.3f, 84)), ("west_wing", new Vector3(-2, .3f, 104)),
                ("upstairs_gallery", new Vector3(8, 5.3f, 85)), ("upstairs_gallery", new Vector3(12, 5.3f, 80)),
                ("upstairs_gallery", new Vector3(8, 5.3f, 74)), ("upstairs_gallery", new Vector3(4, 5.3f, 80)),
                ("upstairs_gallery", new Vector3(14, 5.3f, 80)), ("upstairs_gallery", new Vector3(15, 5.3f, 77)),
                ("upstairs_gallery", new Vector3(14, 5.3f, 84)),
                ("dining_wing", new Vector3(8, .3f, 97)), ("dining_wing", new Vector3(12, .3f, 102)),
                ("upstairs_bedroom", new Vector3(-3, 5.3f, 90))
            };
            var candidates = new List<ArtWall>();
            var reject = new int[6];
            foreach (var (room, p) in probes)
            {
                var beforeReject = (int[])reject.Clone();
                var floor = ExpansionBuilder.FloorBelow(p + Vector3.up * 1.2f);
                // Extra gallery probes can fall over the stair void. Do not assign a stair landing's
                // lower floor height to an upstairs room (or hang an upstairs piece halfway down the stairs).
                if (Mathf.Abs(floor.y - p.y) > .7f) continue;
                var eye = floor + Vector3.up * 1.6f;
                for (int k = 0; k < 24; k++)
                {
                    var dir = Quaternion.Euler(0, k * 15, 0) * Vector3.forward;
                    if (!Physics.Raycast(eye, dir, out var hit, 7, ~0, QueryTriggerInteraction.Ignore) || hit.distance < 1.2f ||
                        Mathf.Abs(hit.normal.y) > .02f || !Plaster(WallRenderer(hit.collider))) { reject[0]++; continue; }
                    var normal = hit.normal; var along = Vector3.Cross(Vector3.up, normal).normalized;
                    var at = hit.point;
                    bool OnPlane(float x, float y)
                    {
                        var pos = at + along * x + Vector3.up * y;
                        return Physics.Raycast(pos + normal * .4f, -normal, out var h, .46f, ~0, QueryTriggerInteraction.Ignore) &&
                            Plaster(WallRenderer(h.collider)) && Vector3.Dot(h.normal, normal) > .999f && Mathf.Abs(Vector3.Dot(h.point - at, normal)) < .03f;
                    }
                    float width = room.Contains("corridor") || room.Contains("bedroom") || room.Contains("bath") || room == "foyer" ? 1.2f : 1.8f;
                    float height = width * .75f;
                    // Sample edges AND interior: a centre ray alone can miss a doorway in the footprint.
                    bool Fits()
                    {
                        for (int ix = -2; ix <= 2; ix++)
                            for (int iy = -1; iy <= 1; iy++)
                                if (!OnPlane(ix * (width * .5f + .2f) / 2, iy * (height * .5f + .15f))) return false;
                        return true;
                    }
                    if (!Fits())
                    {
                        width = 1.2f; height = .9f;
                        if (!Fits()) { reject[1]++; continue; }
                    }
                    // Measure from the opening's full rendered footprint, not its hinge pivot. A solid corner
                    // is allowed after the panel support margin; it is not automatically treated as a doorway.
                    if (doorBounds.Any(b => b.SqrDistance(at) < Mathf.Pow(width * .5f + 1, 2)))
                    { reject[2]++; continue; }
                    var rotation = Quaternion.LookRotation(normal);
                    var half = new Vector3(width * .5f + .08f, height * .5f + .08f, .1f);
                    var centre = at + normal * .15f;
                    if (Physics.OverlapBox(centre, half, rotation, ~0, QueryTriggerInteraction.Ignore).Any(c => c != hit.collider))
                    { reject[3]++; continue; }
                    // Walls are cardinal in this mansion, but transform the slab corners for safe AABB checks.
                    var slab = new Bounds(centre, Vector3.zero);
                    for (int i = 0; i < 8; i++) slab.Encapsulate(centre + rotation * Vector3.Scale(half, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
                    var obstruction = rs.FirstOrDefault(r => r != WallRenderer(hit.collider) && slab.Intersects(r.bounds) &&
                        (r.bounds.size.magnitude < 12 || ArtMeshIntersects(r, centre, half, rotation)));
                    if (obstruction)
                    {
                        if (reject[4] < 8) Log.Add($"art blocked: {room} {at:F2} by {obstruction.name}, bounds {obstruction.bounds}");
                        reject[4]++; continue;
                    }
                    if (existing.Any(c => Vector3.Distance(c, at) < 3)) { reject[5]++; continue; }
                    float span = 0;
                    foreach (int side in new[] { -1, 1 })
                        for (float x = .25f; x <= 5 && OnPlane(side * x, 0); x += .25f) span += .25f;
                    candidates.Add(new ArtWall { room = room, at = at, normal = normal, width = width, span = span });
                }
                if (room == "upstairs_gallery" || room == "foyer")
                    Log.Add($"art probe: {room} eye {eye:F2}, rejected " + string.Join("/", reject.Select((n, i) => n - beforeReject[i])));
            }
            var selected = new List<ArtWall>();
            // Give each room a turn before adding a second piece; longest supported walls win.
            var roomOrder = probes.Select(p => p.Item1).Distinct().ToArray();
            for (int round = 0; round < 2 && selected.Count < 14; round++)
                foreach (var room in roomOrder)
                {
                    if (selected.Count >= 14) break;
                    var options = candidates.Where(c => c.room == room && selected.All(s => Vector3.Distance(c.at, s.at) >= 3))
                        .OrderByDescending(c => c.span).ThenBy(c => c.at.x).ThenBy(c => c.at.z).ToArray();
                    if (options.Length > 0) selected.Add(options[0]);
                }
            var group = ExpansionKit.Group(root, "Mansion original framed art — render only");
            var bronze = rs.SelectMany(r => r.sharedMaterials).FirstOrDefault(m => m && m.name.StartsWith("Brushed champagne accents"))
                ?? Mat("Prop art champagne bronze", new Color(.48f, .34f, .17f), .48f, .75f);
            var edge = Mat("Prop art canvas edges", new Color(.68f, .64f, .55f), .15f);
            var black = Mat("Prop art shadow gap", new Color(.025f, .023f, .02f), .2f);
            string[] designs = { "Arcs", "ColorField", "Gesture", "Tide", "Grid", "Skyline" };
            AssetDatabase.Refresh();
            var views = new List<string>();
            for (int i = 0; i < selected.Count; i++)
            {
                var s = selected[i]; float w = s.width, h = w * .75f;
                var design = designs[i % designs.Length];
                string texturePath = "Assets/_Project/Art/PropModels/Textures/MansionArt_" + design + ".png";
                AssetDatabase.ImportAsset(texturePath, ImportAssetOptions.ForceUpdate);
                var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
                if (!texture) throw new System.InvalidOperationException("Missing mansion art texture: " + texturePath);
                var mat = Mat("Prop original canvas " + design, Color.white, .12f, 0, texture, Vector2.one, Color.white * .16f);
                mat.SetTexture("_EmissionMap", texture); EditorUtility.SetDirty(mat);
                var frame = ExpansionKit.Group(group, $"Original canvas {i + 1:00} — {s.room} — {design}");
                frame.SetPositionAndRotation(s.at, Quaternion.LookRotation(s.normal));
                string size = w.ToString("F1", System.Globalization.CultureInfo.InvariantCulture);
                Part(frame, "Canvas stretcher (25 mm)", RoundedBox("Prop_ArtStretcher_" + size, new Vector3(w, h, .025f), .003f), edge, new Vector3(0, 0, .023f));
                Part(frame, "Recessed shadow gap", RoundedBox("Prop_ArtShadow_" + size, new Vector3(w + .04f, h + .04f, .018f), .003f), black, new Vector3(0, 0, .018f));
                // A dedicated quad gives the whole painting 0..1 UVs (RoundedBox UVs are in metres).
                string facePath = MeshFolder + "/Prop_ArtFace_" + size + ".asset";
                var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(facePath); bool created = !mesh;
                if (created) mesh = new Mesh { name = "Prop_ArtFace_" + size };
                mesh.Clear(); mesh.vertices = new[] { new Vector3(-w/2, -h/2, 0), new Vector3(w/2, -h/2, 0), new Vector3(w/2, h/2, 0), new Vector3(-w/2, h/2, 0) };
                // Viewed from local +z, local +x is the viewer's left: reverse U for the authored composition.
                mesh.uv = new[] { Vector2.right, Vector2.zero, Vector2.up, Vector2.one };
                mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 }; mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
                if (created) AssetDatabase.CreateAsset(mesh, facePath); else EditorUtility.SetDirty(mesh);
                Part(frame, "Original painted canvas", mesh, mat, new Vector3(0, 0, .036f), null, null, false);
                foreach (int sign in new[] { -1, 1 })
                {
                    Part(frame, "Slim bronze frame rail", RoundedBox("Prop_ArtRailH_" + size, new Vector3(w + .084f, .022f, .044f), .004f), bronze, new Vector3(0, sign * (h/2 + .031f), .025f));
                    Part(frame, "Slim bronze frame stile", RoundedBox("Prop_ArtRailV_" + size, new Vector3(.022f, h + .04f, .044f), .004f), bronze, new Vector3(sign * (w/2 + .031f), 0, .025f));
                }
                string name = $"i{i + 20:00}_art_{s.room}_{design.ToLowerInvariant()}";
                float cameraDistance = Physics.Raycast(s.at + s.normal * .1f, s.normal, out var cameraHit, 2.5f, ~0, QueryTriggerInteraction.Ignore)
                    ? Mathf.Max(.6f, cameraHit.distance - .2f) : 2.5f;
                var from = s.at + s.normal * cameraDistance;
                var along = Vector3.Cross(Vector3.up, s.normal);
                var viewGeometry = rs.Select(r => (renderer: r, bounds: r.bounds)).Where(r => r.bounds.SqrDistance(s.at) < 36).ToArray();
                bool RenderClear(Vector3 camera, Vector3 target)
                {
                    var direction = target - camera; float length = direction.magnitude;
                    var ray = new Ray(camera, direction / length);
                    foreach (var r in viewGeometry)
                    {
                        if (!r.bounds.IntersectRay(ray, out float enter) || enter >= length) continue;
                        if (ArtMeshIntersects(r.renderer, (camera + target) * .5f, new Vector3(.002f, .002f, length * .5f - .01f), Quaternion.LookRotation(direction))) return false;
                    }
                    return true;
                }
                bool cameraFound = false;
                foreach (float distance in new[] { 2.5f, 2f, 1.5f, 1.15f, 1f })
                {
                    foreach (float side in new[] { 0f, .65f, -.65f, 1.2f, -1.2f })
                    {
                        if (Mathf.Abs(side) > distance || distance < h * 1.05f) continue;
                        var camera = s.at + s.normal * distance + along * side;
                        if (Physics.CheckSphere(camera, .12f, ~0, QueryTriggerInteraction.Ignore)) continue;
                        bool clear = true;
                        foreach (int x in new[] { -1, 0, 1 })
                            foreach (int y in new[] { -1, 0, 1 })
                            {
                                var target = s.at + s.normal * .06f + along * x * (w/2 + .045f) + Vector3.up * y * (h/2 + .045f);
                                if (Physics.Linecast(camera, target, ~0, QueryTriggerInteraction.Ignore) || !RenderClear(camera, target)) { clear = false; break; }
                            }
                        if (!clear) continue;
                        from = camera; cameraFound = true; break;
                    }
                    if (cameraFound) break;
                }
                if (!cameraFound) Log.Add($"art review: constrained close-up for {name}");
                views.Add(string.Join("\t", new[] { name, F(from.x), F(from.y), F(from.z), F(s.at.x), F(s.at.y), F(s.at.z) }));
                Log.Add($"art {i + 1:00}: {s.room} / {design}, centre {s.at:F2}, normal {s.normal:F0}, {w:F1} x {h:F2} m, blank span {s.span:F1} m");
            }
            File.WriteAllLines(ArtViewsFile, views);
            int added = All(scene).Count(t => t.GetComponent<Collider>()) - colliderCount;
            Log.Add($"mansion art: {selected.Count} framed original canvases, {candidates.Count} qualifying ray hits; rejected material/distance {reject[0]}, plane {reject[1]}, openings {reject[2]}, collider slab {reject[3]}, renderer slab {reject[4]}, existing art {reject[5]}; added colliders {added}; added lights 0");
            if (added != 0) throw new System.InvalidOperationException("Mansion art must not add colliders.");
        }

        static string F(float value) => value.ToString("R", System.Globalization.CultureInfo.InvariantCulture);

        // Source architecture can combine several walls into one renderer whose world bounds enclose an
        // entire room. Refine that broad-phase hit against its real triangles; fixture bounds stay conservative.
        static bool ArtMeshIntersects(Renderer renderer, Vector3 centre, Vector3 half, Quaternion rotation)
        {
            var mf = renderer.GetComponent<MeshFilter>();
            if (!mf || !mf.sharedMesh) return true;
            using var data = Mesh.AcquireReadOnlyMeshData(mf.sharedMesh);
            var md = data[0];
            using var sourceVertices = new Unity.Collections.NativeArray<Vector3>(md.vertexCount, Unity.Collections.Allocator.Temp);
            md.GetVertices(sourceVertices);
            var vertices = new Vector3[md.vertexCount];
            var matrix = Matrix4x4.TRS(centre, rotation, Vector3.one).inverse * renderer.transform.localToWorldMatrix;
            for (int i = 0; i < vertices.Length; i++) vertices[i] = matrix.MultiplyPoint3x4(sourceVertices[i]);
            bool Separates(Vector3 axis, Vector3 a, Vector3 b, Vector3 c)
            {
                float x = Vector3.Dot(axis, a), y = Vector3.Dot(axis, b), z = Vector3.Dot(axis, c);
                float radius = Mathf.Abs(axis.x) * half.x + Mathf.Abs(axis.y) * half.y + Mathf.Abs(axis.z) * half.z;
                return Mathf.Min(x, y, z) > radius || Mathf.Max(x, y, z) < -radius;
            }
            bool Intersects(Vector3 a, Vector3 b, Vector3 c)
            {
                if (Separates(Vector3.right, a, b, c) || Separates(Vector3.up, a, b, c) || Separates(Vector3.forward, a, b, c)) return false;
                var ab = b - a; var bc = c - b; var ca = a - c;
                if (Separates(Vector3.Cross(ab, bc), a, b, c)) return false;
                foreach (var edge in new[] { ab, bc, ca })
                    if (Separates(Vector3.Cross(edge, Vector3.right), a, b, c) || Separates(Vector3.Cross(edge, Vector3.up), a, b, c) ||
                        Separates(Vector3.Cross(edge, Vector3.forward), a, b, c)) return false;
                return true;
            }
            for (int sub = 0; sub < md.subMeshCount; sub++)
            {
                using var indices = new Unity.Collections.NativeArray<int>(md.GetSubMesh(sub).indexCount, Unity.Collections.Allocator.Temp);
                md.GetIndices(indices, sub);
                for (int i = 0; i + 2 < indices.Length; i += 3)
                    if (Intersects(vertices[indices[i]], vertices[indices[i + 1]], vertices[indices[i + 2]])) return true;
            }
            return false;
        }

        // ---------- Combover kitchen dry-storage cabinet (hiding spot) ----------
        static void RestaurantCabinet(UnityEngine.SceneManagement.Scene scene, Transform root)
        {
            var body = All(scene).FirstOrDefault(t => t.name == "Cabinet body" && t.parent && t.parent.name.StartsWith("HidingSpot_Combover"));
            if (!body) { Log.Add("restaurant: dry-storage cabinet not found"); return; }
            var spot = body.parent;
            foreach (Transform c in spot) if (c.name.StartsWith("Cabinet ")) HideRenderers(c);
            var g = ExpansionKit.Group(root, "Combover dry-storage cabinet (modelled)");
            g.SetPositionAndRotation(spot.position, spot.rotation); // local +z = cabinet front
            var stainless = Mat("Prop stainless (satin)", new Color(.7f, .72f, .74f), .55f, .45f);
            var dark = Mat("Pickup dark plastic", new Color(.08f, .08f, .09f), .35f);
            var cream = Mat("Prop card stock", new Color(.9f, .87f, .78f), .2f);
            Part(g, "Kick plinth", RoundedBox("Prop_CabinetPlinth", new Vector3(1.22f, .09f, .54f), .01f), dark, new Vector3(0, .045f, -.02f));
            Part(g, "Carcass", RoundedBox("Prop_CabinetCarcass", new Vector3(1.3f, 2.0f, .6f), .014f), stainless, new Vector3(0, 1.09f, 0));
            foreach (int s in new[] { -1, 1 })
            {
                Part(g, "Door", RoundedBox("Prop_CabinetDoor", new Vector3(.625f, 1.9f, .022f), .006f), stainless, new Vector3(s * .322f, 1.08f, .311f));
                Part(g, "Bar pull", Rod("Prop_CabinetPull", .011f, .38f), stainless, new Vector3(s * .05f, 1.12f, .352f));
                foreach (float y in new[] { .95f, 1.29f })
                    Part(g, "Pull standoff", RoundedBox("Prop_CabinetStandoff", new Vector3(.016f, .016f, .03f), .005f), stainless, new Vector3(s * .05f, y, .335f));
                foreach (float y in new[] { .3f, 1.08f, 1.86f })
                    Part(g, "Hinge knuckle", Rod("Prop_CabinetHinge", .009f, .08f), stainless, new Vector3(s * .638f, y, .318f));
                for (int k = 0; k < 5; k++)
                    Part(g, "Vent slot", RoundedBox("Prop_CabinetVent", new Vector3(.36f, .012f, .006f), .003f), dark, new Vector3(s * .322f, 1.74f + k * .035f, .323f));
            }
            Part(g, "Label holder", RoundedBox("Prop_CabinetLabel", new Vector3(.22f, .07f, .004f), .002f), cream, new Vector3(-.322f, 1.5f, .323f));
            Log.Add("restaurant: modelled stainless dry-storage cabinet over the hiding-spot blocks");
        }

        // ---------- Yard tool lockers (8 hiding spots) ----------
        static void YardLockers(UnityEngine.SceneManagement.Scene scene, Transform root)
        {
            var g = ExpansionKit.Group(root, "Yard tool lockers (modelled)");
            var paint = Mat("Prop yard cabinet olive paint", new Color(.3f, .36f, .28f), .32f, .15f);
            var dark = Mat("Pickup dark plastic", new Color(.08f, .08f, .09f), .35f);
            var galv = Mat("Prop galvanised steel", new Color(.6f, .62f, .62f), .45f, .6f);
            var brass = Mat("Prop padlock brass", new Color(.72f, .56f, .26f), .55f, .8f);
            var cream = Mat("Prop card stock", new Color(.9f, .87f, .78f), .2f);
            int n = 0;
            foreach (var spot in All(scene).Where(t => t.name.StartsWith("HidingSpot_Yard_") && t.Find("WardrobeBody")).ToList())
            {
                foreach (Transform c in spot) if (c.name == "WardrobeBody" || c.name == "Locker door" || c.name == "Handle" || c.name == "Louver") HideRenderers(c);
                var h = new GameObject("Yard tool locker " + spot.name.Substring("HidingSpot_".Length)).transform; h.SetParent(g, false);
                h.SetPositionAndRotation(spot.position, spot.rotation); // local +z = doors
                foreach (int s in new[] { -1, 1 })
                    Part(h, "Base skid", RoundedBox("Prop_YardLockerSkid", new Vector3(.08f, .08f, .96f), .01f), galv, new Vector3(s * .58f, .04f, 0));
                Part(h, "Carcass", RoundedBox("Prop_YardLockerCarcass", new Vector3(1.4f, 2.18f, .98f), .02f), paint, new Vector3(0, 1.17f, 0));
                Part(h, "Top cap", RoundedBox("Prop_YardLockerCap", new Vector3(1.46f, .05f, 1.06f), .015f), paint, new Vector3(0, 2.285f, .01f));
                foreach (int s in new[] { -1, 1 })
                {
                    Part(h, "Door", RoundedBox("Prop_YardLockerDoor", new Vector3(.67f, 2.02f, .026f), .008f), paint, new Vector3(s * .343f, 1.17f, .5f));
                    Part(h, "Door stiffener", RoundedBox("Prop_YardLockerRib", new Vector3(.5f, .035f, .014f), .006f), paint, new Vector3(s * .343f, 1.17f, .518f));
                    for (int k = 0; k < 5; k++)
                    {
                        Part(h, "Vent louvre", RoundedBox("Prop_YardLockerVent", new Vector3(.4f, .014f, .02f), .005f), dark, new Vector3(s * .343f, 1.86f + k * .045f, .52f));
                        Part(h, "Vent louvre", RoundedBox("Prop_YardLockerVent", new Vector3(.4f, .014f, .02f), .005f), dark, new Vector3(s * .343f, .3f + k * .045f, .52f));
                    }
                    foreach (float y in new[] { .4f, 1.17f, 1.94f })
                        Part(h, "Hinge knuckle", Rod("Prop_YardLockerHinge", .012f, .1f), galv, new Vector3(s * .7f, y, .51f));
                }
                Part(h, "T-handle plate", RoundedBox("Prop_YardLockerHandlePlate", new Vector3(.05f, .2f, .012f), .005f), galv, new Vector3(.06f, 1.15f, .52f));
                Part(h, "T-handle", RoundedBox("Prop_YardLockerTHandle", new Vector3(.12f, .025f, .03f), .01f), galv, new Vector3(.06f, 1.2f, .538f));
                Part(h, "Padlock body", RoundedBox("Prop_PadlockBody", new Vector3(.05f, .055f, .02f), .008f), brass, new Vector3(-.03f, 1.08f, .545f));
                Part(h, "Padlock shackle", Arc("Prop_PadlockShackle", .016f, .004f, 0, 180, 12, 8), galv, new Vector3(-.03f, 1.108f, .545f));
                Part(h, "Stencil plate", RoundedBox("Prop_YardLockerPlate", new Vector3(.24f, .08f, .004f), .002f), cream, new Vector3(-.343f, 1.62f, .52f));
                n++;
            }
            Log.Add($"yard: {n} tool lockers modelled over their hiding-spot blocks");
        }

        static void Stack(Transform parent, string path, GameObject on, int count)
        {
            var below = on;
            for (int i = 0; i < count - 1; i++)
            {
                var b = Bounds(below);
                var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(path), parent);
                go.transform.rotation = below.transform.rotation * Quaternion.Euler(0, (i % 2 == 0 ? 6 : -4), 0);
                go.transform.position = below.transform.position;
                foreach (var lod in go.GetComponentsInChildren<LODGroup>(true).Where(l => l.gameObject != go)) Object.DestroyImmediate(lod);
                Physics.SyncTransforms();
                go.transform.position += Vector3.up * (b.max.y - Bounds(go).min.y + .002f);
                foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.isStatic = true;
                BoxCollision(go, BasementCollision ? on : null); // the bottom item's box grows to cover the stack
                below = go;
            }
        }

        static Bounds Bounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>().Where(r => !(r.GetComponentInParent<LODGroup>() is LODGroup l) || IsLod0(l, r)).ToArray();
            if (rs.Length == 0) rs = go.GetComponentsInChildren<Renderer>();
            var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        static bool IsLod0(LODGroup g, Renderer r)
        {
            var lods = g.GetLODs();
            return lods.Length == 0 || lods[0].renderers.Contains(r);
        }

        // ---------- Review close-ups ----------
        static readonly (string name, Vector3 from, Vector3 to)[] BaseViews =
        {
            ("i01_nook_desk", new Vector3(85.2f, 1.6f, -40.0f), new Vector3(88.3f, .8f, -41.6f)),
            ("i02_nook_lockers", new Vector3(83.0f, 1.6f, -42.6f), new Vector3(83.0f, 1.0f, -45.5f)),
            ("i03_punch_clock", new Vector3(82.4f, 1.6f, -37.4f), new Vector3(82.2f, 1.45f, -36.1f)),
            ("i04_lower_level_north", new Vector3(8.0f, -4.6f, 84.0f), new Vector3(3, -5.6f, 90.5f)),
            ("i05_lower_level_east", new Vector3(8.0f, -4.4f, 86.5f), new Vector3(18, -5.6f, 85)),
            ("i06_lower_level_west", new Vector3(13.0f, -4.4f, 88.5f), new Vector3(1, -5.4f, 84.5f)),
            ("i07_helmet_pickup", new Vector3(85.6f, 1.1f, -40.2f), new Vector3(86.2f, .7f, -41f)),
            ("i08_energy_drink_pickup", new Vector3(71.0f, 1.2f, -17.6f), new Vector3(72.1f, .7f, -16.9f)),
            ("i09_spatula_and_oil_pickups", new Vector3(73.0f, 1.3f, 20.0f), new Vector3(75.4f, .7f, 21.4f)),
            ("i10_restaurant_cabinet", new Vector3(73.9f, 1.5f, 16.9f), new Vector3(76.2f, 1.1f, 16.9f)),
            ("i11_yard_tool_locker", new Vector3(-35.4f, 1.6f, 35.6f), new Vector3(-37f, 1.1f, 33.2f)),
            ("i12_lower_level_workbench", new Vector3(5.4f, -4.6f, 87.2f), new Vector3(5.4f, -5.3f, 90.9f)),
            ("i13_bath_doorway_view", new Vector3(14, 6.8f, 91), new Vector3(11, 4.5f, 101)),
            ("i14_dining_partitions_up", new Vector3(8, 1.6f, 98), new Vector3(10, 5.5f, 104)),
            ("i15_street_lamp", new Vector3(6.5f, 4.2f, 8.5f), new Vector3(4f, 4.6f, 5.8f)),
            ("i16_hub_street", new Vector3(-12f, 1.7f, 1.5f), new Vector3(14f, 2.6f, 0f)),
            ("i17_park_bench", new Vector3(-44.8f, 1.5f, 13.6f), new Vector3(-47f, .4f, 12f)),
            ("i18_wayfinding_marker", new Vector3(-46.8f, 1.6f, 5.6f), new Vector3(-48f, 1.4f, 3.4f)),
            ("i19_half_court_hoop", new Vector3(27.5f, 1.8f, -45.5f), new Vector3(27f, 2f, -50f)),
        };

        public static IEnumerable<(string name, Vector3 from, Vector3 to)> Views
        {
            get
            {
                foreach (var view in BaseViews) yield return view;
                if (!File.Exists(ArtViewsFile)) yield break;
                foreach (var line in File.ReadAllLines(ArtViewsFile))
                {
                    var p = line.Split('\t');
                    float V(int n) => float.Parse(p[n], System.Globalization.CultureInfo.InvariantCulture);
                    yield return (p[0], new Vector3(V(1), V(2), V(3)), new Vector3(V(4), V(5), V(6)));
                }
            }
        }

        // Same close-ups on the pre-polish backup scene (a temporary, unsaved copy), for before/after pairs.
        public static void BeforeCloseups()
        {
            const string temp = "Assets/_Project/Scenes/_InteriorBeforeTemp.unity";
            File.Copy("Recordings/PolishBackup_2026-10-20/DetroitNeighborhood.unity", temp, true);
            AssetDatabase.ImportAsset(temp, ImportAssetOptions.ForceUpdate);
            try { Closeups("Recordings/LevelPolish_2026-10-20/interior_closeups_before", temp); }
            finally
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                AssetDatabase.DeleteAsset(temp);
            }
        }

        // Night exteriors read as silhouettes; these views get a flashlight-like spot from the camera (in both sets).
        static readonly string[] FlashlightViews = { "i11_yard_tool_locker", "i17_park_bench", "i18_wayfinding_marker", "i19_half_court_hoop" };

        public static void Closeups(string folder, string scenePath = null)
        {
            EditorSceneManager.OpenScene(scenePath ?? ExpansionBuilder.ScenePath, OpenSceneMode.Single);
            Directory.CreateDirectory(folder);
            // Placement choices can change after a clearance fix; remove only this section's stale captures.
            foreach (var oldArtShot in Directory.GetFiles(folder, "i*_art_*.png")) File.Delete(oldArtShot);
            // Pickup close-ups: frame each pickup from 1.3 m.
            var views = Views.ToList();
            foreach (var p in Object.FindObjectsByType<ProjectHollywood.Gameplay.WorldItemPickup>().OrderBy(p => p.name).Take(40))
            {
                var c = p.transform.position;
                var from = c + new Vector3(.9f, .45f, .9f);
                views.Add(("p_" + p.name, from, c));
            }
            foreach (var (name, from, to) in views)
            {
                Light torch = null;
                if (FlashlightViews.Contains(name))
                {
                    torch = new GameObject("Review flashlight").AddComponent<Light>();
                    torch.type = LightType.Spot; torch.spotAngle = 50; torch.innerSpotAngle = 30; torch.range = 12; torch.intensity = 6;
                    torch.color = new Color(1f, .96f, .88f); torch.transform.position = from + Vector3.down * .2f; torch.transform.LookAt(to);
                }
                ExpansionCapture.View("../../../" + folder + "/" + name + ".png", from, to, 60, 960, 540, 120);
                if (torch) Object.DestroyImmediate(torch.gameObject);
            }
        }
    }
}
#endif
