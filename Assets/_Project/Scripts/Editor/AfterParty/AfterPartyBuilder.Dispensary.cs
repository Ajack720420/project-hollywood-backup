#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using ProjectHollywood.Audio;
using ProjectHollywood.Editor.Expansion;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using UnityEditor;
using UnityEngine;
using L = ProjectHollywood.Gameplay.AfterPartyLayout;

namespace ProjectHollywood.Editor.AfterParty
{
    // HexLeaf, the dispensary on the Ave: the imported Dispensary_A_HexLeaf interior (shell, sales floor, lobby, clone
    // room, vault, stock room, office, break room) made into a level piece. The model has no collision and its doors are
    // baked-in leaves, so: walls, glass and floors get mesh collision; fixtures get boxes (or mesh collision when they are
    // big and hollow); every door leaf becomes a networked door swinging on its own hinge; and the storefront's fixed glass
    // doors are cut out of the glazing and replaced by a working pair. Model frame: x -26..0, z -24..0, storefront at z = 0.
    public static partial class AfterPartyBuilder
    {
        static Transform model;

        static void Dispensary()
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(AfterPartyAssets.DispensaryModel) ?? throw new InvalidOperationException("Dispensary model missing");
            var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, dispensaryRoot);
            PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.OutermostRoot, InteractionMode.AutomatedAction);
            go.name = "HexLeaf interior (Dispensary_A_HexLeaf)";
            model = go.transform;
            model.SetPositionAndRotation(L.DispensaryOrigin, Quaternion.Euler(0, L.DispensaryYaw, 0));
            dispensaryRoot.gameObject.AddComponent<IndoorShelter>();
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.isStatic = true;

            var leaves = new List<Transform>();
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
            {
                var t = mf.transform; string group = t.parent ? t.parent.name : "";
                if (IsDoorLeaf(t.name)) { leaves.Add(t); continue; }
                if (t.name == "Walls") continue;                         // WallCollision: boxes with bot-width doorways
                if (group == "ARCH_Walls" || group == "ARCH_Floors" || group == "ARCH_Glass") { t.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh; continue; }
                if (group.StartsWith("ARCH_")) continue;                 // ceilings, baffles, lights, wall finish
                if (!group.StartsWith("FIX_") && !group.StartsWith("LAY_")) continue;
                var b = mf.sharedMesh.bounds; var size = Vector3.Scale(b.size, t.lossyScale);
                var world = t.GetComponent<Renderer>().bounds;
                if (world.min.y > 1.9f || size.y < .25f || (size.x < .2f && size.z < .2f)) continue;   // signs, cameras, tape, small stock
                if (world.min.y > .9f && size.y < 1.4f) continue;                                       // stock on counters, wall-hung dressing
                // Frames, cages and long combined dressing runs keep their real shape (a box would fill doorways and aisles).
                // The lobby's orange security portals are walk-through gates (pedestals with the lanes between them), and its
                // ID-check sign and podium stand in the only way from the doors to the sales-floor lane: they stay visual.
                if (t.name.Contains("Portal") || t.name.StartsWith("Lobby_ID_Sign") || t.name.StartsWith("Lobby_SecurityPodium")) continue;
                // The steel door frames trim the 1 m wall openings to 0.92 m, under a bot's 0.84 m plus clearance: the wall
                // openings themselves are the collision (as Detroit's staff doors had to be widened).
                if (t.name.StartsWith("DoorFrame") || t.name == "VaultFrame") continue;
                // The sales counter gets its own collision, cut back at both ends so the space behind it opens onto the floor.
                if (t.name == "Counter_Body") continue;
                if (size.x * size.z < .2f && size.y < 1.3f) continue;                                  // trash cans, sign stands, small stock
                bool hollow = t.name.Contains("Frame") || t.name.Contains("Columns") || t.name.Contains("Cage") ||
                              t.name.Contains("Container") || Mathf.Max(size.x, size.z) > 3.5f;
                if (hollow) t.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
                else { var box = t.gameObject.AddComponent<BoxCollider>(); box.center = b.center; box.size = b.size; }
            }
            Storefront();
            WallCollision();
            var counter = new GameObject("Sales counter collision (ends open)").transform; counter.SetParent(model, false);
            var counterBox = counter.gameObject.AddComponent<BoxCollider>();
            counterBox.center = new Vector3(-12.15f, .54f, -14.77f); counterBox.size = new Vector3(15.1f, 1.07f, .84f);   // model x -19.7..-4.6
            Physics.SyncTransforms();
            foreach (var leaf in leaves) DispensaryDoor(leaf);

            // Receipt markers in every room, hiding spots, the CCTV, supplies.
            foreach (var (x, z) in new[] { (-4.6f, -3.6f), (-18f, -6.6f), (-14f, -9.3f), (-23.5f, -9.5f), (-21.6f, -21.1f), (-5.3f, -19.3f), (-4.8f, -22.5f), (-12.6f, -20.4f) })
                InteriorMarker(FreeFloor(L.Dispensary(x, .02f, z)));
            var lockers = model.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "StaffLockers");
            if (lockers)
            {
                // The staff lockers (stock room): their fronts face the sales-floor wall's back, into the stock room.
                var front = FreeFloor(L.Dispensary(-9.25f, 0f, -18.5f));
                var spot = ExpansionKit.Hide(gameplay, "HexLeaf staff lockers", L.Dispensary(-9.25f, 0f, -17.47f), 0f, Vector3.zero, Vector3.zero,
                    new Vector3(0, 1f, 0), new Vector3(2f, 2f, 1.4f));
                spot.transform.rotation = Quaternion.LookRotation(front - spot.transform.position);
                spot.entryPoint.position = front + Vector3.up * .08f; spot.hiddenPoint.position = spot.transform.position + Vector3.up * .08f;
                Marker("LockerExit_" + spot.name, spot.entryPoint.position);
            }
            // Against the office wall in the break room, doors facing the kitchenette.
            JanitorCloset(L.Dispensary(-6.0f, 0, -21.38f), L.Dispensary(-6.0f, 0, -22.5f));
            var cctv = ExpansionKit.Station(gameplay, "HexLeaf CCTV", L.Dispensary(-.75f, 0, -18.9f), YawToward(L.Dispensary(-.75f, 0, -18.9f), L.Dispensary(0, 0, -18.9f)), HunterStation.SecurityMonitors);
            Pickup("HexLeaf_Medkit", PickupItemType.Medkit, L.Dispensary(-2.6f, .82f, -22.6f));
            Pickup("HexLeaf_Helmet", PickupItemType.Helmet, L.Dispensary(-13.6f, .9f, -21.4f));
            Pickup("HexLeaf_BabyOil", PickupItemType.BabyOil, L.Dispensary(-6.2f, .9f, -10.5f));
            // Diddy holds court on the sales floor, by the counter.
            hunterSpawns.Add((FreeFloor(L.Dispensary(-12f, .02f, -12.6f)) + Vector3.up * .1f, L.DispensaryYaw));

            DispensaryLights();
            DispensaryExterior();
            log.Add($"Dispensary: {leaves.Count} working doors from the model, {interiorCount} interior markers so far");
        }

        static float YawToward(Vector3 from, Vector3 to) { var d = to - from; d.y = 0; return Quaternion.LookRotation(d).eulerAngles.y; }

        static bool IsDoorLeaf(string name) =>
            name == "DoorSteel" || name == "DoorOffice" || name == "DoorBreak" || name == "DoorExit" || name == "VaultDoor" || name == "CloneRoom_Door" || name == "Vault_QuarantineCage_Gate" || name == "Counter_Gate";

        // A baked leaf becomes a door: its hinge is the end of the leaf at its pivot, it swings toward the side with room.
        static void DispensaryDoor(Transform leaf)
        {
            var mesh = leaf.GetComponent<MeshFilter>().sharedMesh; var b = mesh.bounds;
            // The leaf runs along its local x from the pivot (centred pivots hinge at the min end).
            float dir = b.center.x < -.05f ? -1f : 1f;
            float hingeX = dir < 0 ? b.max.x : b.min.x;
            var hinge = leaf.TransformPoint(new Vector3(hingeX, b.min.y, b.center.z));
            var along = leaf.TransformDirection(Vector3.right * dir); along.y = 0; along.Normalize();
            float width = b.size.x * leaf.lossyScale.x, height = b.size.y * leaf.lossyScale.y;
            if (leaf.name == "Counter_Gate" || leaf.name == "Vault_QuarantineCage_Gate")
            {
                // The counter's waist-high gate and the vault's quarantine cage gate are narrower than a bot: left standing open.
                leaf.RotateAround(hinge, Vector3.up, 90f);
                foreach (var c in leaf.GetComponents<Collider>()) UnityEngine.Object.DestroyImmediate(c);
                return;
            }
            var rot = Quaternion.LookRotation(Vector3.Cross(along, Vector3.up), Vector3.up);
            float yaw = OpenYaw(hinge, rot, width, height);
            // Hinge on the face away from the swing, so the open leaf's thickness (0.44 m on the vault door) stands beside
            // the opening rather than in it. Yaw -90 swings toward the door's +forward and turns the leaf's +forward face
            // to -x, out of the opening: the leaf sits half a thickness on that side of its hinge.
            float thick = b.size.z * leaf.lossyScale.z, side = yaw < 0 ? 1f : -1f;
            hinge -= rot * Vector3.forward * (side * thick * .5f);
            // The wall openings are cut wider than the leaves (WallCollision): the leaf's collision fills the opening.
            float fill = leaf.name == "VaultDoor" ? .12f : leaf.name == "CloneRoom_Door" ? 0f : .32f;
            var door = ExpansionKit.Door(gameplay, "HexLeaf door — " + leaf.name, hinge, rot, leaf.gameObject,
                new Vector3(width * .5f, height * .5f + .01f, side * thick * .5f), new Vector3(width - .04f + fill, height - .02f, Mathf.Min(.12f, thick)), yaw);
            reservedDoors.Add(door.transform.position + rot * new Vector3(width * .5f, 0, 0));
        }

        static readonly List<Vector3> reservedDoors = new List<Vector3>();

        // The model's walls are six 0.2 m pieces (shell, sales/back-of-house partition, vault wall, lobby L, office wall,
        // break-room wall; measured from its mesh in AfterPartySurvey.ExportWalls). Their staff doorways are 0.92 m, too
        // narrow for the bots' navmesh (0.84 m plus clearance, as Detroit's staff doors were): the collision is these
        // boxes with the doorways 1.24 m (the vault's 1.3 m), the extra hidden behind the steel frame trims.
        static void WallCollision()
        {
            var root = new GameObject("Wall collision (doorways widened)").transform; root.SetParent(model, false);
            void Wall(float x0, float x1, float z0, float z1, float h)
            {
                var c = root.gameObject.AddComponent<BoxCollider>();
                c.center = new Vector3((x0 + x1) * .5f, h * .5f, (z0 + z1) * .5f); c.size = new Vector3(x1 - x0, h, z1 - z0);
            }
            // Shell: front (entry -6.02..-3.0), rear (exit at -12.46), west, east.
            Wall(-26.35f, -6.02f, 0f, .35f, 5.7f); Wall(-3.0f, .35f, 0f, .35f, 5.7f);
            Wall(-26.35f, -13.08f, -24.35f, -24f, 5.7f); Wall(-11.84f, .35f, -24.35f, -24f, 5.7f);
            Wall(-26.35f, -26f, -24.35f, .35f, 5.7f); Wall(0f, .35f, -24.35f, .35f, 5.7f);
            // Sales / back of house (the door at -11.96).
            Wall(-26f, -12.58f, -17.2f, -17f, 5.7f); Wall(-11.34f, 0f, -17.2f, -17f, 5.7f);
            // Vault (the door at -20.14).
            Wall(-17.2f, -17f, -24f, -20.79f, 3.6f); Wall(-17.2f, -17f, -19.49f, -17.2f, 3.6f);
            // Lobby: west wall with the two security lanes, back wall.
            Wall(-9.2f, -9f, -7.7f, -6.42f, 5.7f); Wall(-9.2f, -9f, -4.6f, -2.82f, 5.7f); Wall(-9.2f, -9f, -1f, 0f, 5.7f);
            Wall(-9.2f, 0f, -7.7f, -7.5f, 5.7f);
            // Office wall (break-room door at -21.76, office door at -18.46) and the break-room wall.
            Wall(-8f, -7.8f, -24f, -22.38f, 3.6f); Wall(-8f, -7.8f, -21.14f, -19.08f, 3.6f); Wall(-8f, -7.8f, -17.84f, -17.2f, 3.6f);
            Wall(-7.8f, 0f, -21.1f, -20.9f, 3.6f);
        }

        // The swing with the most open floor: test the open leaf's box on both sides.
        static float OpenYaw(Vector3 hinge, Quaternion rot, float width, float height)
        {
            float best = -90f, bestFree = -1f;
            foreach (float yaw in new[] { -90f, 90f })
            {
                var r = rot * Quaternion.Euler(0, yaw, 0);
                int free = 0;
                for (int i = 1; i <= 4; i++)
                {
                    var c = hinge + r * new Vector3(width * i / 4.5f, height * .5f, 0);
                    if (!Physics.CheckBox(c, new Vector3(.08f, height * .4f, .08f), r, ~0, QueryTriggerInteraction.Ignore)) free++;
                }
                if (free > bestFree) { bestFree = free; best = yaw; }
            }
            return best;
        }

        // The storefront entry: find the gap in the front wall, cut the fixed glass doors out of the glazing and its frame
        // (above the transom stays), and hang two working glass doors that swing out onto the plaza.
        static void Storefront()
        {
            var walls = model.Find("ARCH_Walls/Walls"); var glass = model.Find("ARCH_Glass/Storefront_Glass"); var frames = model.Find("ARCH_Walls/Storefront_Frames");
            Physics.SyncTransforms();
            // The entry's jambs in the front wall, from the collision plan (AfterPartySurvey.Plan: the outer face is open
            // from -5.85 to -3.35 in 0.25 m cells, the glass door assembly runs -6.1 to -3.1 between the block jambs).
            const float x0 = -6.02f, x1 = -3.0f;
            log.Add($"Storefront entry gap x {x0:F2}..{x1:F2}");
            CutOpening(glass, x0 + .03f, x1 - .03f, 2.55f, "AP_StorefrontGlass_Cut");
            CutOpening(frames, x0 + .03f, x1 - .03f, 2.3f, "AP_StorefrontFrames_Cut");
            if (frames.GetComponent<MeshCollider>() == null) frames.gameObject.AddComponent<MeshCollider>().sharedMesh = frames.GetComponent<MeshFilter>().sharedMesh;

            var glassMat = Mat("StorefrontDoorGlass", new Color(.55f, .7f, .65f, .32f), .92f);
            var frameMat = Mat("StorefrontDoorFrame", new Color(.05f, .05f, .055f), .5f, .6f);
            float width = (x1 - x0) * .5f - .02f, height = 2.2f;
            foreach (int side in new[] { 0, 1 })
            {
                // Hinges at the jambs; each leaf runs to the middle. Outward = -z in the model = toward the Ave.
                var hinge = L.Dispensary(side == 0 ? x0 + .01f : x1 - .01f, 0f, .16f);
                var along = (L.Dispensary(side == 0 ? x1 : x0, 0, .16f) - hinge).normalized;
                var rot = Quaternion.LookRotation(Vector3.Cross(along, Vector3.up), Vector3.up);
                var leaf = new GameObject("Storefront glass door").transform; leaf.SetPositionAndRotation(hinge, rot);
                Block(leaf, "Glass", new Vector3(width * .5f, height * .5f, 0), new Vector3(width - .1f, height - .12f, .02f), glassMat, false, 1f, 0, false);
                Block(leaf, "Stile hinge", new Vector3(.035f, height * .5f, 0), new Vector3(.07f, height, .06f), frameMat, false, 1f);
                Block(leaf, "Stile latch", new Vector3(width - .035f, height * .5f, 0), new Vector3(.07f, height, .06f), frameMat, false, 1f);
                Block(leaf, "Rail top", new Vector3(width * .5f, height - .04f, 0), new Vector3(width, .08f, .06f), frameMat, false, 1f);
                Block(leaf, "Rail bottom", new Vector3(width * .5f, .08f, 0), new Vector3(width, .16f, .06f), frameMat, false, 1f);
                Block(leaf, "Pull bar", new Vector3(width - .16f, 1.05f, side == 0 ? -.07f : -.07f), new Vector3(.03f, .9f, .03f), frameMat, false, 1f);
                // Which yaw opens outward (away from the building's inside, model +z... world toward the Ave).
                var outward = (L.Dispensary(0, 0, 1f) - L.Dispensary(0, 0, 0f)).normalized;
                float yaw = Vector3.Dot(rot * Quaternion.Euler(0, -90, 0) * Vector3.right, outward) > 0 ? -90f : 90f;
                var door = ExpansionKit.Door(gameplay, "HexLeaf storefront door " + (side + 1), hinge, rot, leaf.gameObject,
                    new Vector3(width * .5f, height * .5f, 0), new Vector3(width - .02f, height - .02f, .1f), yaw);
                leaf.SetParent(door.hingePivot, true);
            }
            Marker("DoorOutside_HexLeaf_front", L.Dispensary((x0 + x1) * .5f, .1f, 1.2f));
            Marker("DoorInside_HexLeaf_front", L.Dispensary((x0 + x1) * .5f, .1f, -1.0f));
        }

        // Removes the triangles whose centre lies in the opening (model x0..x1, below top), saving the result as a mesh.
        static void CutOpening(Transform part, float x0, float x1, float top, string assetName)
        {
            if (!part) return;
            var mf = part.GetComponent<MeshFilter>(); var src = mf.sharedMesh;
            var mesh = UnityEngine.Object.Instantiate(src); mesh.name = assetName;
            var verts = src.vertices; int removed = 0;
            for (int sub = 0; sub < src.subMeshCount; sub++)
            {
                var tris = src.GetTriangles(sub); var keep = new List<int>(tris.Length);
                for (int i = 0; i < tris.Length; i += 3)
                {
                    // Into the model frame (the part's own transform under the model root).
                    var c = (verts[tris[i]] + verts[tris[i + 1]] + verts[tris[i + 2]]) / 3f;
                    var m = model.InverseTransformPoint(part.TransformPoint(c));
                    if (m.x > x0 && m.x < x1 && m.y < top && m.z > -.4f) { removed++; continue; }
                    keep.Add(tris[i]); keep.Add(tris[i + 1]); keep.Add(tris[i + 2]);
                }
                mesh.SetTriangles(keep, sub);
            }
            mesh.RecalculateBounds();
            mesh = SaveMesh(mesh, assetName);
            mf.sharedMesh = mesh;
            var mc = part.GetComponent<MeshCollider>(); if (mc) mc.sharedMesh = mesh;
            log.Add($"{part.name}: cut {removed} triangles for the entry");
        }

        static void JanitorCloset(Vector3 world, Vector3 entry)
        {
            var steelMat = Mat("ClosetSteel", new Color(.48f, .5f, .5f), .45f, .5f);
            var spot = ExpansionKit.Hide(gameplay, "HexLeaf janitor closet", world, YawToward(world, entry), new Vector3(0, .08f, 1.1f), new Vector3(0, .08f, 0),
                new Vector3(0, 1.05f, .5f), new Vector3(1.1f, 2.1f, 1.1f));
            var body = ModelKit.Part(spot.transform, "Closet body", ModelKit.RoundedBox("AP_ClosetBody", new Vector3(.95f, 2.05f, .6f), .02f), steelMat, new Vector3(0, 1.03f, 0));
            body.AddComponent<BoxCollider>();
            ModelKit.Part(spot.transform, "Closet door", ModelKit.RoundedBox("AP_ClosetDoor", new Vector3(.88f, 1.95f, .025f), .008f), steelMat, new Vector3(0, 1.03f, .31f));
            ModelKit.Part(spot.transform, "Closet handle", ModelKit.Rod("AP_ClosetHandle", .012f, .2f), black, new Vector3(.32f, 1.05f, .34f));
            for (int i = 0; i < 4; i++) Block(spot.transform, "Vent slat", new Vector3(0, 1.75f + i * .05f, .325f), new Vector3(.5f, .015f, .01f), black, false, 1f, 0, false);
            Marker("LockerExit_" + spot.name, spot.entryPoint.position);
        }

        static void DispensaryLights()
        {
            var lights = Group(dispensaryRoot, "Night lighting (closed for the party)");
            var cool = new Color(.75f, .88f, 1f); var leaf = new Color(.35f, 1f, .45f);
            PointLight(lights, "Interior downward light sales", L.Dispensary(-14f, 3.8f, -8f), cool, 4f, 15f, true);
            PointLight(lights, "Interior downward light sales west", L.Dispensary(-22f, 3.6f, -6f), cool, 2.4f, 10f);
            PointLight(lights, "HexLeaf neon wash", L.Dispensary(-4.5f, 2.9f, -4.8f), leaf, 3f, 8f);
            PointLight(lights, "Clone room grow light", L.Dispensary(-23.5f, 2.6f, -14.5f), new Color(1f, .35f, .9f), 2.6f, 5f);
            PointLight(lights, "Interior downward light stock room", L.Dispensary(-12.5f, 2.7f, -20.5f), new Color(1f, .93f, .8f), 2.4f, 8f, true);
            PointLight(lights, "Interior downward light office", L.Dispensary(-4f, 2.7f, -19f), new Color(1f, .9f, .75f), 1.8f, 5f);
            PointLight(lights, "Interior downward light break room", L.Dispensary(-3.5f, 2.7f, -22.6f), new Color(1f, .9f, .75f), 1.6f, 5f);
            PointLight(lights, "Vault emergency light", L.Dispensary(-21.5f, 2.6f, -20.5f), new Color(1f, .15f, .1f), 2.6f, 7f);
        }

        // Outside: brick skin on the plain block walls' street faces, the HEXLEAF sign, a canopy, the plaza and the
        // parking lot (with the loading dock behind).
        static void DispensaryExterior()
        {
            var ext = Group(dispensaryRoot, "Exterior");
            var green = Mat("HexLeafGreen", new Color(.1f, .55f, .25f), .4f, 0f, null, null, null, new Color(.3f, 2.2f, .7f));
            var signBack = Mat("HexLeafSignBack", new Color(.05f, .06f, .055f), .5f, .3f);
            // Sign over the entry, on the parapet.
            var signAt = L.Dispensary(-13f, 4.55f, .5f);
            var sign = Group(ext, "HEXLEAF sign"); sign.SetPositionAndRotation(signAt, Quaternion.Euler(0, L.DispensaryYaw, 0));
            Block(sign, "Sign cabinet", Vector3.zero, new Vector3(9.5f, 1.25f, .3f), signBack, false, 1f);
            var hex = ModelKit.Lathe("AP_HexBadge", new[] { new Vector2(0, -.08f), new Vector2(.62f, -.08f), new Vector2(.62f, .08f), new Vector2(0, .08f) }, 6);
            ModelKit.Part(sign, "Hex badge", hex, green, new Vector3(-3.8f, 0, .2f), new Vector3(90, 0, 0));
            SignText(sign, "HEXLEAF", new Vector3(.6f, 0, .17f), 180f, .1f, new Color(.55f, 1f, .6f));
            SignText(sign, "CANNABIS  ·  EST. 2024  ·  OPEN LATE", new Vector3(.6f, -.47f, .17f), 180f, .022f, new Color(.85f, .95f, .85f));
            PointLight(sign, "HexLeaf sign glow", signAt + (L.Dispensary(0, 0, 2f) - L.Dispensary(0, 0, 0)), new Color(.4f, 1f, .5f), 1.4f, 9f);
            // Canopy over the doors.
            var canopy = Block(ext, "Entry canopy", L.Dispensary(-4.15f, 3.2f, .9f), new Vector3(4.2f, .12f, 1.6f), signBack, false, 1f);
            canopy.transform.rotation = Quaternion.Euler(0, L.DispensaryYaw, 0);
            PointLight(ext, "Entry canopy downlight", L.Dispensary(-4.15f, 3.0f, 1f), new Color(1f, .85f, .6f), 1.1f, 6f);

            // Plaza between the Ave sidewalk and the storefront, the parking lot east of the building, the dock behind.
            var lot = Group(ext, "Plaza and parking");
            float plazaZ0 = L.AveHalfWidth + L.Sidewalk, plazaZ1 = L.DispensaryOrigin.z;
            Block(lot, "Storefront plaza", new Vector3(L.DispensaryOrigin.x + 13f, .055f, (plazaZ0 + plazaZ1) * .5f), new Vector3(28f, .11f, plazaZ1 - plazaZ0), sidewalk, true, 4f);
            float px0 = L.DispensaryOrigin.x + 26.5f, px1 = L.Woods - 1f;
            Block(lot, "HexLeaf parking lot", new Vector3((px0 + px1) * .5f, -.03f, 26f), new Vector3(px1 - px0, .1f, 36f), asphalt, true, 4f);
            for (int i = 0; i < 6; i++)
            {
                float z = 13f + i * 4.6f;
                Block(lot, "Bay line", new Vector3((px0 + px1) * .5f, .022f, z), new Vector3(px1 - px0 - 4f, .01f, .12f), paint, false, 1f, 0, false);
                if (i < 5) Flintprop("parking-block-01a", lot, new Vector3(px1 - 1.6f, .02f, z + 2.3f), 90, 1f, false);
            }
            var carModels = new[] { "benz", "greensuv", "orangemusclecar", "jeep", "vette" };
            for (int i = 0; i < 4; i++) Car(lot, carModels[i], new Vector3(px1 - 4.2f, 0, 15.3f + i * 4.6f + (i == 2 ? 4.6f : 0)), 90 + (i % 2) * 180, 4.6f);
            // Loading dock behind: a dock slab, dumpsters and pallets, the rear door's light.
            float back = L.DispensaryOrigin.z + 24.4f;
            Block(lot, "Loading court", new Vector3(L.DispensaryOrigin.x + 13f, -.03f, back + 8f), new Vector3(30f, .1f, 16f), concrete, true, 3f);
            Flintprop("dumpster", lot, new Vector3(L.DispensaryOrigin.x + 18f, 0, back + 2.2f), 0);
            Flintprop("dumpster", lot, new Vector3(L.DispensaryOrigin.x + 20.4f, 0, back + 2.2f), 0);
            Prop(AfterPartyAssets.DispensaryProp("PalletCases"), lot, new Vector3(L.DispensaryOrigin.x + 8f, 0, back + 3f), 15f);
            Prop(AfterPartyAssets.DispensaryProp("PalletCases"), lot, new Vector3(L.DispensaryOrigin.x + 6.4f, 0, back + 4.4f), -20f);
            Prop(AfterPartyAssets.DispensaryProp("SafeTall"), lot, new Vector3(L.DispensaryOrigin.x + 4.5f, 0, back + 1.4f), 180f);
            PointLight(lot, "Loading dock lamp", L.Dispensary(-12.5f, 3.1f, -25.2f), new Color(1f, .75f, .45f), 1.3f, 9f, true);
            Flintprop("utility-box", lot, new Vector3(L.DispensaryOrigin.x + 25f, 0, back + 1f), 180);
            YardMarker(new Vector3(L.DispensaryOrigin.x + 10f, .05f, back + 6f));
            YardMarker(new Vector3(px0 + 4f, .05f, 38f));
            Marker("Dock_back", new Vector3(L.DispensaryOrigin.x + 13f, .1f, back + 2f));
        }

        static Transform Car(Transform parent, string model, Vector3 at, float yaw, float length)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Art/Vehicles/TrafficCars/" + model + ".glb");
            if (!asset) { log.Add("WARN car model missing " + model); return null; }
            var root = new GameObject("Parked car — " + model).transform; root.SetParent(parent, false);
            root.SetPositionAndRotation(at, Quaternion.Euler(0, yaw, 0));
            var visual = ((GameObject)PrefabUtility.InstantiatePrefab(asset, root)).transform;
            visual.localPosition = Vector3.zero; visual.localRotation = Quaternion.identity;
            var b = LocalBounds(root);
            if (b.size.x > b.size.z) { visual.localRotation = Quaternion.Euler(0, 90, 0); b = LocalBounds(root); }
            // The GLBs' root node carries the import's own scale (100): scale on top of it, never over it (setting it
            // outright left every car 1/100 size, invisible and no cover).
            float s = length / Mathf.Max(.01f, b.size.z); visual.localScale *= s; b = LocalBounds(root);
            visual.localPosition -= new Vector3(b.center.x, b.min.y, b.center.z);
            foreach (var c in visual.GetComponentsInChildren<Collider>(true)) UnityEngine.Object.DestroyImmediate(c);
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.isStatic = true;
            b = LocalBounds(root);
            var box = root.gameObject.AddComponent<BoxCollider>(); box.center = b.center; box.size = b.size;
            return root;
        }
    }
}
#endif
