#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using Detroit.ModularHomes;
using DetroitHouseBuilder;
using DetroitHouseBuilder.Editor;
using ProjectHollywood.Editor.Expansion;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using UnityEditor;
using UnityEngine;
using L = ProjectHollywood.Gameplay.AfterPartyLayout;

namespace ProjectHollywood.Editor.AfterParty
{
    // Freak St: three homes a side. Each is a Detroit House Builder property (exterior, yard, garage on the alley) whose
    // ground floor is made playable like Detroit's (two-sided wall collision, solid glazing, a second exit at the back),
    // then partitioned into rooms and furnished from the neighbourhood furniture library. The ground floor plan, in the
    // house's frame (x 0..9 along the front, z 0..10 front to back):
    //   living room front-left, dining front-right, kitchen along the left wall, bathroom rear-left (x < 3.6, z > 7.75),
    //   bedroom rear-right (x > 5.35, z > 5.9) with the hiding wardrobe, and a hall between them to the back door (x 4.5).
    public static partial class AfterPartyBuilder
    {
        static readonly StoryStyle[] HouseStyles =
        {
            StoryStyle.Foursquare, StoryStyle.CraftsmanFrame, StoryStyle.WorkerCottage,
            StoryStyle.TwoFlat, StoryStyle.Colonial, StoryStyle.BrickAndSiding,
        };
        static readonly string[] HouseNames = { "Casa Rosa", "The mid-century ranch", "The casita", "THE PARTY VILLA", "Casa Azul", "The peach stucco ranch" };
        /// <summary>Index of the party house (east side, by the Ave): music, lights, and the best loot.</summary>
        const int PartyHouse = 3;

        static HomeKitCatalog homes;
        static Transform frame;
        static string furniturePalette;
        static readonly Dictionary<GameObject, FurnitureOption> placedFurniture = new Dictionary<GameObject, FurnitureOption>();
        static readonly List<Vector3> reserved = new List<Vector3>();
        static readonly HashSet<string> Solid = new HashSet<string>
        {
            "sofa", "armchair", "ottoman", "coffee_table", "side_table", "tv_console", "refrigerator", "range_stove", "base_cabinet", "sink_cabinet",
            "dining_table", "dining_chair", "bed", "nightstand", "dresser", "vanity", "toilet", "bathtub", "washer", "dryer", "desk", "bookshelf",
            "storage_box", "plant", "floor_lamp", "television", "shoe_rack", "coat_stand",
        };

        static void Houses()
        {
            homes = AssetDatabase.LoadAssetAtPath<HomeKitCatalog>(DetroitHouseholdLibraryBuilder.LibraryPath)
                ?? throw new InvalidOperationException("Neighbourhood furniture library missing: " + DetroitHouseholdLibraryBuilder.LibraryPath);
            var floorOak = AssetDatabase.LoadAssetAtPath<Material>("Assets/DetroitModularHomes2026/Generated/Materials/DHI_oak.mat") ?? wood;
            var floorTile = AssetDatabase.LoadAssetAtPath<Material>("Assets/DetroitModularHomes2026/Generated/Materials/DHI_tile.mat") ?? plaster;
            var bathTile = AssetDatabase.LoadAssetAtPath<Material>("Assets/DetroitModularHomes2026/Generated/Materials/DHI_bath_tile.mat") ?? plaster;
            var wallPaint = Mat("HouseWallPaint", new Color(.66f, .62f, .54f), .1f);
            var partyPaint = Mat("PartyHouseWallPaint", new Color(.36f, .2f, .42f), .15f);
            var lockerSteel = Mat("ShedSteel", new Color(.34f, .38f, .36f), .35f, .4f);

            for (int index = 0; index < 6; index++)
            {
                bool west = index < 3; int row = index % 3;
                float zSouth = L.LotSouth[row];
                var origin = west ? new Vector3(-L.LotFrontX, 0, zSouth) : new Vector3(L.LotFrontX, 0, zSouth + L.LotWidth);
                var rotation = Quaternion.Euler(0, west ? -90 : 90, 0);
                var go = new GameObject($"AfterParty_Lot_{index + 1:00}_{CaliforniaHouses[index].label}");
                go.transform.SetParent(lots, false);
                go.transform.SetPositionAndRotation(origin, rotation);
                var p = go.AddComponent<DetroitProperty>();
                DhbEditor.EnsureData(p);
                p.seeds.master = 52031 + index * 173;
                p.spec = new PropertySpec
                {
                    style = HouseStyles[index], lotWidth = L.LotWidth, lotDepth = L.LotDepth, houseWidth = 9, houseDepth = 10,
                    frontSetback = 7, sideSetback = 3, garage = index == PartyHouse ? GarageType.TwoCar : GarageType.OneCar, garageAccess = GarageAccess.Alley,
                    fenceCoverage = FenceCoverage.None, frontHedge = HedgeChoice.None, vegetation = VegetationDensity.Medium,
                    condition = index % 3 == 0 ? PropertyCondition.Aged : index == PartyHouse ? PropertyCondition.WellMaintained : PropertyCondition.Average,
                    backyard = index == PartyHouse ? BackyardPreset.Family : BackyardPreset.Average, security = SecurityChoice.None, chimney = ChimneyChoice.None,
                };
                CaliforniaSpec(p.spec, index);
                p.Generate();
                if (!p.plan.valid || p.ErrorCount > 0 || p.missingPieces.Count > 0)
                    throw new InvalidOperationException(go.name + ": " + string.Join(";", p.issues.Select(i => i.message)));
                CaliforniaPalette(p.plan.palette, index);
                p.RebuildKeepingPlans();
                var h = p.plan.house;
                foreach (var entrance in h.openings.Where(o => o.kind == OpeningKind.Door && o.level == 0)) entrance.width = Mathf.Max(1.2f, entrance.width);
                // A real back door from the hall (the plan's own rear opening is replaced).
                h.openings.RemoveAll(o => o.facade == Facade.Rear && o.level == 0 && o.U1 > h.width * .5f - .8f && o.U0 < h.width * .5f + .8f);
                h.openings.Add(new Opening { facade = Facade.Rear, kind = OpeningKind.Door, family = "DOOR_REAR", u = h.width * .5f, sill = h.ffl, width = 1.35f, height = 2.2f, level = 0, room = "rear" });
                PropertyBuilder.DestroyWithMeshes(go.transform.Find("HOUSE").gameObject);
                var house = Group(go.transform, "HOUSE"); house.localPosition = new Vector3(h.x, 0, h.z);
                HouseBuilder.Build(house, h, new KitSpawner(p.catalog, new MaterialResolver(p.materials, p.plan.palette, p.catalog)), p.plan.palette);
                // The ranches' side stoops carry iron edge rails that stand on the landing outside the door: California
                // stoops go without.
                foreach (var rail in house.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("DHB_Rail_Iron")).ToArray())
                    if (rail) UnityEngine.Object.DestroyImmediate(rail.gameObject);
                PlayableGroundFloor(h, house);

                var inside = house.TransformPoint(new Vector3(h.width * .5f, h.ffl + .08f, h.depth * .5f));
                reserved.Clear(); reserved.Add(inside);
                var doors = new List<(Vector3 hinge, Quaternion rot, float width, float height, string piece, MaterialPalette palette)>();
                foreach (var op in h.openings.Where(o => o.kind == OpeningKind.Door && o.level == 0 && o.InMainWall))
                {
                    FacadePose(h, op, out var center, out var along, out var outward);
                    // A practical over every outside door (the night director gives these a halo).
                    PointLight(night, op.family == "DOOR_FRONT" ? $"Home {index + 1} porch practical" : "Rear entrance practical",
                        house.TransformPoint(center + outward * .45f + along * (op.width * .5f + .3f) + Vector3.up * (op.height + .1f)), new Color(1, .66f, .38f), 1.6f, 5.5f, op.family == "DOOR_FRONT");
                    string designed = op.family == "DOOR_FRONT" ? h.frontDoor : op.family == "DOOR_SIDE" ? h.sideDoor : h.rearDoor;
                    doors.Add((house.TransformPoint(center - along * op.width * .5f), house.rotation * Quaternion.LookRotation(Vector3.Cross(along, Vector3.up)), op.width, op.height, designed ?? "DHB_Door_Rear_Panel", p.plan.palette));
                    var inPoint = house.TransformPoint(center - outward * .8f + Vector3.up * .07f);
                    Marker($"DoorInside_{index + 1}_{op.family}", inPoint); reserved.Add(inPoint);
                    reserved.Add(house.TransformPoint(center - outward * 1.6f + Vector3.up * .07f));
                    Marker($"DoorOutside_{index + 1}_{op.family}", house.TransformPoint(center + outward * .8f + Vector3.up * .07f));
                }

                var kitHere = new KitSpawner(p.catalog, new MaterialResolver(p.materials, p.plan.palette, p.catalog));
                if (index != PartyHouse) kitHere.Spawn("DHB_Table_Picnic", go.transform, new Vector3(6, 0, 24), Quaternion.identity);
                if (index == PartyHouse) PartyBackyard(go.transform, kitHere);
                var lotPosition = go.transform.position; var lotRotation = go.transform.rotation;
                string path = PropertyBaker.Bake(p, false);
                UnityEngine.Object.DestroyImmediate(go);
                var baked = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(path), lots);
                baked.transform.SetPositionAndRotation(lotPosition, lotRotation);
                PrefabUtility.UnpackPrefabInstance(baked, PrefabUnpackMode.OutermostRoot, InteractionMode.AutomatedAction);
                var bakedHouse = baked.transform.Find("HOUSE");
                CaliforniaFinish(baked.transform, index);
                foreach (var d in doors)
                {
                    var door = ProjectSetup.CreateSceneDoor(d.hinge, d.rot, wood); door.transform.SetParent(gameplay, true);
                    var leaf = door.hingePivot.GetChild(0); leaf.localPosition = new Vector3(d.width * .5f, d.height * .5f, 0); leaf.localScale = new Vector3(d.width - .06f, d.height - .04f, .08f);
                    DetroitHorrorPresentation.RestoreDoor(door, d.piece, d.palette, d.width, d.height);
                }

                // Rooms and furniture, in the house's floor frame.
                frame = Group(interiorRoot, $"Home {index + 1:00} — {HouseNames[index]}");
                frame.SetPositionAndRotation(bakedHouse.TransformPoint(new Vector3(0, h.ffl, 0)), bakedHouse.rotation);
                furniturePalette = "palette_" + index;
                Physics.SyncTransforms();
                Floors(floorOak, floorTile, bathTile);
                Partitions(h, index == PartyHouse ? partyPaint : wallPaint);
                Physics.SyncTransforms();
                // The wardrobe first (a hiding spot is worth more than a dresser); the furniture then keeps clear of it.
                Wardrobe(index);
                Physics.SyncTransforms();
                Furnish(index);
                RoomLights(index);

                InteriorMarker(inside);
                if (index != PartyHouse && guestSpawns.Count < 4) guestSpawns.Add(inside + Vector3.up * .07f);
                // Supplies: medkits and bats in the homes, an energy drink at the party.
                var supply = frame.TransformPoint(new Vector3(6.6f, .9f, 2.25f));
                Pickup($"Home_{index + 1}_Supply", index == PartyHouse ? PickupItemType.EnergyDrink : index % 2 == 0 ? PickupItemType.Medkit : PickupItemType.BaseballBat, supply);

                // Yard: the receipt marker, the shed you can hide in, the vaultable garden wall.
                YardMarker(baked.transform.TransformPoint(new Vector3(5, .02f, 22)));
                Physics.SyncTransforms();
                YardShed(baked.transform, index, lockerSteel);
                Physics.SyncTransforms();
                GardenWall(baked.transform, index);
                log.Add($"Home {index + 1} {CaliforniaHouses[index].label} at {baked.transform.position}: {doors.Count} doors, prefab {path}");
            }
            log.Add($"Furniture placed {placedFurniture.Count}, omitted {omitted}");
        }

        // ---------------------------------------------------------------- shell

        static void FacadePose(HousePlan h, Opening op, out Vector3 p, out Vector3 u, out Vector3 n)
        {
            switch (op.facade)
            {
                case Facade.Front: p = new Vector3(op.u, op.sill, 0); u = Vector3.right; n = Vector3.back; break;
                case Facade.Rear: p = new Vector3(h.width - op.u, op.sill, h.depth); u = Vector3.left; n = Vector3.forward; break;
                case Facade.Left: p = new Vector3(0, op.sill, h.depth - op.u); u = Vector3.back; n = Vector3.left; break;
                default: p = new Vector3(h.width, op.sill, op.u); u = Vector3.forward; n = Vector3.right; break;
            }
        }

        // Detroit's playable ground floor (DetroitNeighborhoodBuilder.AdaptGroundFloor) without its placeholder furniture.
        static void PlayableGroundFloor(HousePlan h, Transform house)
        {
            foreach (var c in house.Find("WALLS").GetComponents<Collider>()) UnityEngine.Object.DestroyImmediate(c);
            var walls = house.Find("WALLS/Walls");
            var src = walls.GetComponent<MeshFilter>().sharedMesh;
            var collision = UnityEngine.Object.Instantiate(src); collision.name = "DHBProc_PlayableWallCollision";
            var tris = src.triangles; var two = new int[tris.Length * 2]; Array.Copy(tris, two, tris.Length);
            for (int i = 0; i < tris.Length; i += 3) { two[tris.Length + i] = tris[i + 2]; two[tris.Length + i + 1] = tris[i + 1]; two[tris.Length + i + 2] = tris[i]; }
            collision.subMeshCount = 1; collision.triangles = two;
            walls.gameObject.AddComponent<MeshCollider>().sharedMesh = collision;
            var lining = Group(house, "Interior wall lining");
            var inner = UnityEngine.Object.Instantiate(src); inner.name = "DHBProc_InteriorWalls";
            for (int i = 0; i < tris.Length; i += 3) { int a = tris[i]; tris[i] = tris[i + 2]; tris[i + 2] = a; }
            inner.subMeshCount = 1; inner.triangles = tris; inner.RecalculateNormals();
            lining.gameObject.AddComponent<MeshFilter>().sharedMesh = inner;
            lining.gameObject.AddComponent<MeshRenderer>().sharedMaterial = plaster;
            var backdrops = house.Find("WINDOWS/Interiors"); if (backdrops != null) UnityEngine.Object.DestroyImmediate(backdrops.gameObject);
            foreach (Transform child in house.Find("DOORS").Cast<Transform>().ToArray())
                if (child.localPosition.y < h.ffl + 1) UnityEngine.Object.DestroyImmediate(child.gameObject);
            foreach (var op in h.openings.Where(o => o.level == 0 && o.kind != OpeningKind.Door && o.InMainWall))
            {
                FacadePose(h, op, out var center, out var along, out var outward);
                var panel = Group(house, "Window collision"); panel.localPosition = center + Vector3.up * (op.height * .5f);
                panel.localRotation = Quaternion.LookRotation(outward);
                panel.gameObject.AddComponent<BoxCollider>().size = new Vector3(op.width, op.height, .12f);
            }
            ProjectSetup.CreateStaticBox(house, "Ground floor", new Vector3(h.width * .5f, h.ffl - .12f, h.depth * .5f), new Vector3(h.width, .24f, h.depth), wood);
            ProjectSetup.CreateStaticBox(house, "Ground floor ceiling", new Vector3(h.width * .5f, h.ffl + 2.65f, h.depth * .5f), new Vector3(h.width, .16f, h.depth), plaster);
            foreach (var op in h.openings.Where(o => o.kind == OpeningKind.Door && o.level == 0 && o.InMainWall))
            {
                FacadePose(h, op, out var center, out var along, out var outward);
                for (int step = 0; step < Mathf.CeilToInt(op.sill / .16f); step++)
                {
                    float top = Mathf.Max(.06f, op.sill - step * .16f);
                    float distance = step == 0 ? .5f : .6f + step * .3f;
                    var stair = ProjectSetup.CreateStaticBox(house, "Accessible doorway tread", center + outward * distance, new Vector3(Mathf.Max(op.width + .4f, 1.4f), top, step == 0 ? 1f : .6f), concrete);
                    stair.transform.localPosition = new Vector3(stair.transform.localPosition.x, top * .5f, stair.transform.localPosition.z);
                    stair.transform.localRotation = Quaternion.LookRotation(outward);
                }
            }
        }

        // ---------------------------------------------------------------- rooms

        static void Floors(Material oak, Material tile, Material bath)
        {
            Surface("Timber floor finish", new Vector3(4.5f, .004f, 5f), new Vector2(8.8f, 9.8f), oak);
            Surface("Kitchen tile finish", new Vector3(1.0f, .008f, 5.95f), new Vector2(1.9f, 3.3f), tile);
            Surface("Bathroom tile finish", new Vector3(1.8f, .009f, 8.88f), new Vector2(3.5f, 2.2f), bath);
        }

        static void Surface(string name, Vector3 center, Vector2 size, Material mat)
        {
            var go = Block(frame, name, center, new Vector3(size.x, .008f, size.y), mat, false, 1f, 0, false);
            go.GetComponent<Renderer>().receiveShadows = true;
        }

        // Partitions from floor to ceiling, two-sided collision; openings stay at least 1.15 m (bots are 0.84 m wide).
        static void Partitions(HousePlan h, Material paint)
        {
            const float height = 2.62f, thick = .1f;
            var sideDoors = h.openings.Where(o => o.kind == OpeningKind.Door && o.level == 0 && (o.facade == Facade.Left || o.facade == Facade.Right)).ToList();
            bool DoorOn(Facade facade, float z0, float z1) => sideDoors.Any(o =>
            {
                FacadePose(h, o, out var c, out _, out _);
                return o.facade == facade && c.z + o.width * .5f + .5f > z0 && c.z - o.width * .5f - .5f < z1;
            });
            void Wall(string name, float x0, float z0, float x1, float z1)
            {
                var c = new Vector3((x0 + x1) * .5f, height * .5f, (z0 + z1) * .5f);
                var size = new Vector3(Mathf.Max(thick, Mathf.Abs(x1 - x0)), height, Mathf.Max(thick, Mathf.Abs(z1 - z0)));
                Block(frame, name, c, size, paint, true, 2f);
                // A skirting strip each side, so the partitions read as built in.
                Block(frame, name + " skirting", c + new Vector3(0, -height * .5f + .05f, 0), size + new Vector3(size.x > thick ? 0 : .03f, -height + .1f, size.z > thick ? 0 : .03f), darkWood, false, 1f, 0, false);
            }
            // Bathroom (rear-left): along z = 7.75 from the left wall, then x = 3.6 to the back wall.
            Wall("Bathroom partition", .1f, 7.75f, 2.35f, 7.75f);
            Wall("Bathroom side partition", 3.6f, 7.75f, 3.6f, 9.95f);
            // Bedroom (rear-right): z = 5.9 from x 6.55 to the right wall, and x = 5.35 from z 7.85 to the back wall.
            float bedEnd = DoorOn(Facade.Right, 5.4f, 6.4f) ? 7.6f : 8.95f;
            Wall("Bedroom partition", 6.55f, 5.9f, bedEnd, 5.9f);
            Wall("Bedroom side partition", 5.35f, 7.85f, 5.35f, 9.95f);
            // Door casings at the two openings.
            Block(frame, "Bathroom opening casing", new Vector3(2.98f, 2.2f, 7.75f), new Vector3(1.25f, .1f, .14f), darkWood, false, 1f);
            Block(frame, "Bedroom opening casing", new Vector3(5.95f, 2.2f, 5.9f), new Vector3(1.2f, .1f, .14f), darkWood, false, 1f);
        }

        static int omitted;

        static bool ReservedNear(Bounds b)
        {
            foreach (var p in reserved)
            {
                if (Mathf.Abs(p.y - b.min.y) > 2.3f) continue;
                var nearest = b.ClosestPoint(new Vector3(p.x, b.center.y, p.z)); var off = nearest - p; off.y = 0;
                if (off.sqrMagnitude < .72f * .72f) return true;
            }
            return false;
        }

        static GameObject Place(string category, Vector3 local, float yaw = 0, int variant = 0, bool check = true)
        {
            var options = homes.furniture.Where(x => x.category == category).ToArray();
            if (options.Length == 0) { log.Add("No furniture in category " + category); return null; }
            var item = options[Math.Abs(variant) % options.Length];
            var go = (GameObject)PrefabUtility.InstantiatePrefab(item.prefab, frame);
            go.name = category + " — " + item.name; go.transform.localPosition = local; go.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            homes.ApplyPalette(go, furniturePalette);
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.isStatic = true;
            var colliders = go.GetComponentsInChildren<Collider>(true); foreach (var c in colliders) c.enabled = false;
            Physics.SyncTransforms();
            var group = go.GetComponent<LODGroup>(); var renderers = group ? group.GetLODs()[0].renderers : go.GetComponentsInChildren<Renderer>();
            var b = renderers[0].bounds; foreach (var r in renderers) if (r) b.Encapsulate(r.bounds);
            bool solid = Solid.Contains(category);
            bool blocked = check && ReservedNear(b);
            if (check && solid && !blocked)
            {
                var half = Vector3.Max(b.extents - Vector3.one * .045f, Vector3.one * .025f);
                blocked = Physics.OverlapBox(b.center, half, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore).Any(c => !c.transform.IsChildOf(go.transform));
            }
            if (blocked) { omitted++; UnityEngine.Object.DestroyImmediate(go); return null; }
            foreach (var c in colliders) c.enabled = solid;
            if (solid && colliders.Length == 0)
            {
                var box = go.AddComponent<BoxCollider>(); var lb = LocalBounds(go.transform); box.center = lb.center; box.size = lb.size;
            }
            placedFurniture[go] = item;
            return go;
        }

        static GameObject TryPlace(string category, int variant, params Vector4[] poses)
        {
            foreach (var p in poses) { var go = Place(category, new Vector3(p.x, p.y, p.z), p.w, variant); if (go) return go; }
            return null;
        }

        static void OnTop(GameObject support, string category, Vector2 offset = default, int variant = 0)
        {
            if (!support || !placedFurniture.TryGetValue(support, out var item)) return;
            var local = frame.InverseTransformPoint(support.transform.TransformPoint(new Vector3(offset.x, item.SurfaceHeight + .008f, offset.y)));
            Place(category, local, support.transform.localEulerAngles.y, variant, false);
        }

        static void Furnish(int index)
        {
            // Living room (front-left).
            var sofa = TryPlace("sofa", index, new Vector4(2.1f, 0, 1.0f, 0), new Vector4(.85f, 0, 2.4f, 90), new Vector4(2.1f, 0, 3.6f, 180));
            float sofaYaw = sofa ? sofa.transform.localEulerAngles.y : 0;
            Place("rug", new Vector3(2.1f, .013f, 2.5f), index % 2 * 90, 0, false);
            var coffee = TryPlace("coffee_table", index, new Vector4(2.1f, 0, 2.35f, sofaYaw > 45 && sofaYaw < 135 ? 90 : 0), new Vector4(2.3f, 0, 2.6f, 90));
            OnTop(coffee, index % 2 == 0 ? "books" : "tableware", new Vector2(-.08f, .03f));
            var console = sofaYaw > 135 && sofaYaw < 225 ? TryPlace("tv_console", 0, new Vector4(2.15f, 0, .4f, 0), new Vector4(.4f, 0, 2.6f, 90))
                : sofaYaw > 45 && sofaYaw < 135 ? TryPlace("tv_console", 0, new Vector4(3.3f, 0, 2.4f, 270))
                : TryPlace("tv_console", 0, new Vector4(2.15f, 0, 3.75f, 180), new Vector4(.4f, 0, 2.6f, 90));
            OnTop(console, "television", Vector2.zero, index);
            if (index == PartyHouse) { OnTop(console, "speaker", new Vector2(-.7f, 0), 1); OnTop(console, "speaker", new Vector2(.7f, 0), 1); }
            Place("floor_lamp", new Vector3(.45f, 0, .55f));
            var side = TryPlace("side_table", 0, new Vector4(3.5f, 0, .6f, 0), new Vector4(.45f, 0, 3.4f, 0));
            OnTop(side, index == PartyHouse ? "turntable" : "table_lamp", Vector2.zero, index);
            if (index % 2 == 1) TryPlace("armchair", index, new Vector4(3.6f, 0, 1.6f, 300), new Vector4(.7f, 0, 3.4f, 120));

            // Dining (front-right).
            var table = TryPlace("dining_table", index, new Vector4(6.7f, 0, 2.25f, 0), new Vector4(6.9f, 0, 2.6f, 90));
            if (table)
            {
                Place("dining_chair", new Vector3(6.7f, 0, 1.3f), 0, index);
                Place("dining_chair", new Vector3(6.7f, 0, 3.2f), 180, index + 1);
                Place("dining_chair", new Vector3(7.95f, 0, 2.25f), 270, index);
                OnTop(table, "tableware", new Vector2(.36f, .04f));
                Place("pendant_light", new Vector3(6.7f, 1.78f, 2.25f), 0, 0, false);
            }
            TryPlace("bookshelf", 0, new Vector4(8.75f, 0, .9f, 270), new Vector4(5.4f, 0, .25f, 0));
            TryPlace("plant", index * 31, new Vector4(8.4f, 0, 4.6f, 0), new Vector4(5.2f, 0, 4.4f, 0));

            // Kitchen (left wall).
            TryPlace("refrigerator", index, new Vector4(.6f, 0, 4.7f, 90));
            var range = Place("range_stove", new Vector3(.62f, 0, 5.6f), 90);
            var sink = Place("sink_cabinet", new Vector3(.56f, 0, 6.4f), 90);
            var counter = Place("base_cabinet", new Vector3(.56f, 0, 7.05f), 90);
            OnTop(counter, index % 3 == 0 ? "coffee_maker" : index % 3 == 1 ? "kettle" : "toaster", new Vector2(-.08f, 0));
            OnTop(counter, "cereal", new Vector2(.19f, .07f)); OnTop(range, "cookware");
            Place("wall_cabinet", new Vector3(.23f, 1.93f, 6.7f), 90, 0, false);
            Place("range_hood", new Vector3(.3f, 1.85f, 5.6f), 90, 0, false);

            // Bathroom (rear-left).
            Place("toilet", new Vector3(2.1f, 0, 9.4f), 180);
            var vanity = Place("vanity", new Vector3(3.0f, 0, 9.5f), 180);
            OnTop(vanity, "toiletries", new Vector2(.18f, 0));
            Place("bathtub", new Vector3(.75f, 0, 8.95f), 90);
            Place("mirror", new Vector3(3.0f, 1.85f, 9.93f), 180, 0, false);

            // Bedroom (rear-right): the bed against the back wall, the wardrobe goes on the partition (Wardrobe).
            var bed = TryPlace("bed", index, new Vector4(7.15f, 0, 8.85f, 180), new Vector4(7.4f, 0, 8.85f, 180), new Vector4(7.85f, 0, 8.85f, 180));
            if (bed)
            {
                float halfWidth = placedFurniture[bed].width * .5f + .34f; var at = bed.transform.localPosition;
                var night = TryPlace("nightstand", index, new Vector4(at.x - halfWidth, 0, 9.6f, 180), new Vector4(at.x + halfWidth, 0, 9.6f, 180));
                OnTop(night, "table_lamp", Vector2.zero, index);
            }
            Place("wall_art", new Vector3(5.42f, 1.7f, 9.0f), 90, index, false);
            Place("wall_clock", new Vector3(.1f, 2.1f, 3.0f), 90, 0, false);
        }

        // The bedroom wardrobe guests hide in: modelled doors and handles over a solid body, entered from the bedroom.
        static void Wardrobe(int index)
        {
            var oak = Mat("WardrobeOak", new Color(.42f, .29f, .18f), .35f);
            var brass = Mat("WardrobeBrass", new Color(.75f, .58f, .3f), .7f, .9f);
            // Against the bedroom partition, doors facing the bed; a fallback in the hall if a side door is in the way.
            var poses = new[] { (new Vector3(8.2f, 0, 6.27f), 0f), (new Vector3(8.65f, 0, 7.2f), 270f), (new Vector3(3.97f, 0, 8.6f), 90f), (new Vector3(8.65f, 0, 4.5f), 270f), (new Vector3(.35f, 0, 3.4f), 90f), (new Vector3(2.1f, 0, 7.38f), 180f), (new Vector3(6.05f, 0, 9.62f), 180f) };
            foreach (var (local, yaw) in poses)
            {
                var world = frame.TransformPoint(local); var rot = frame.rotation * Quaternion.Euler(0, yaw, 0);
                var entry = world + rot * Vector3.forward * 1.05f;
                Physics.SyncTransforms();
                bool bodyClear = !Physics.CheckBox(world + Vector3.up * 1.1f, new Vector3(.58f, 1f, .3f), rot, ~0, QueryTriggerInteraction.Ignore);
                bool entryClear = GameplayPhysics.CanOccupy(entry + Vector3.up * .05f, 1.8f, .4f, null);
                // Never in front of a door (the ranches have side doors into the bedroom).
                var span = rot * new Vector3(1.4f, 2f, .8f);
                bool byDoor = ReservedNear(new Bounds(world + Vector3.up * 1f, new Vector3(Mathf.Abs(span.x) + .6f, 2f, Mathf.Abs(span.z) + .6f)));
                if (!bodyClear || !entryClear || byDoor)
                {
                    var hits = Physics.OverlapBox(world + Vector3.up * 1.1f, new Vector3(.58f, 1f, .3f), rot, ~0, QueryTriggerInteraction.Ignore).Select(c => c.name).Distinct();
                    log.Add($"  wardrobe home {index + 1} pose {local}: body {bodyClear} ({string.Join(",", hits)}) entry {entryClear} byDoor {byDoor}");
                    continue;
                }
                var spot = ExpansionKit.Hide(gameplay, $"{HouseNames[index]} bedroom wardrobe", world, rot.eulerAngles.y, new Vector3(0, .08f, 1.05f), new Vector3(0, .08f, 0),
                    new Vector3(0, 1.05f, .55f), new Vector3(1.3f, 2.1f, 1.1f));
                var body = ModelKit.Part(spot.transform, "Wardrobe body", ModelKit.RoundedBox("AP_WardrobeBody", new Vector3(1.22f, 2.12f, .6f), .025f), oak, new Vector3(0, 1.06f, 0));
                body.AddComponent<BoxCollider>();
                foreach (int s in new[] { -1, 1 })
                {
                    ModelKit.Part(spot.transform, "Wardrobe door", ModelKit.RoundedBox("AP_WardrobeDoor", new Vector3(.59f, 1.96f, .03f), .01f), oak, new Vector3(s * .3f, 1.08f, .31f));
                    ModelKit.Part(spot.transform, "Wardrobe handle", ModelKit.Rod("AP_WardrobeHandle", .012f, .22f), brass, new Vector3(s * .04f, 1.12f, .34f));
                }
                ModelKit.Part(spot.transform, "Crown", ModelKit.RoundedBox("AP_WardrobeCrown", new Vector3(1.3f, .07f, .66f), .02f), oak, new Vector3(0, 2.15f, 0));
                Marker("LockerExit_" + spot.name, spot.entryPoint.position);
                reserved.Add(spot.entryPoint.position);
                return;
            }
            log.Add($"WARN no clear wardrobe pose in home {index + 1}");
        }

        static void RoomLights(int index)
        {
            var warm = new Color(1f, .78f, .55f); var party = new Color(1f, .3f, .85f);
            bool partyHouse = index == PartyHouse;
            // URP point lights fall off with the square of distance: a ceiling light 2.3 m over the floor needs ~2-3.
            PointLight(frame, "Interior downward light living", frame.TransformPoint(new Vector3(2.2f, 2.35f, 2.4f)), partyHouse ? party : warm, partyHouse ? 3.4f : 2.4f, 7.5f, true);
            PointLight(frame, "Interior downward light dining", frame.TransformPoint(new Vector3(6.7f, 2.35f, 2.3f)), partyHouse ? new Color(.3f, .8f, 1f) : warm, partyHouse ? 2.6f : 1.8f, 6.5f);
            PointLight(frame, "Interior downward light kitchen", frame.TransformPoint(new Vector3(1.6f, 2.35f, 6f)), warm, 1.9f, 6f);
            PointLight(frame, "Interior downward light bedroom", frame.TransformPoint(new Vector3(7.2f, 2.35f, 7.9f)), partyHouse ? new Color(.45f, .3f, 1f) : warm, 1.6f, 5.5f);
            PointLight(frame, "Soft bathroom fill", frame.TransformPoint(new Vector3(1.9f, 2.3f, 8.8f)), new Color(1, .9f, .75f), .9f, 4f);
        }

        // ---------------------------------------------------------------- yards

        // The vaultable low garden wall across the backyard: the first spot (lot frame) where the wall and both landings
        // are clear of the kit's own yard clutter.
        static void GardenWall(Transform lot, int index)
        {
            foreach (var at in new[] { new Vector3(8, 0, 27f), new Vector3(5, 0, 27f), new Vector3(11, 0, 27f), new Vector3(8, 0, 24.5f), new Vector3(5, 0, 24.5f), new Vector3(12, 0, 24.5f) })
            {
                var c = lot.TransformPoint(at + Vector3.up * .53f);
                var near = lot.TransformPoint(at + new Vector3(0, .05f, -1.5f)); var far = lot.TransformPoint(at + new Vector3(0, .05f, 1.5f));
                if (Physics.CheckBox(c, new Vector3(1.6f, .5f, .3f), lot.rotation, ~0, QueryTriggerInteraction.Ignore)) continue;
                if (!GameplayPhysics.CanOccupy(near, 1.8f, .42f, null) || !GameplayPhysics.CanOccupy(far, 1.8f, .42f, null)) continue;
                var vault = ProjectSetup.CreateSceneVaultObstacle(c, lot.rotation, concrete);
                vault.transform.SetParent(gameplay, true);
                UnityEngine.Object.DestroyImmediate(vault.transform.GetChild(0).gameObject);
                Block(vault.transform, "Vaultable garden wall", Vector3.zero, new Vector3(3, 1.05f, .4f), brick);
                Marker($"VaultLanding_{index}_-1", near); Marker($"VaultLanding_{index}_1", far);
                return;
            }
            log.Add($"WARN no clear garden wall spot in lot {index + 1}");
        }

        // A steel garden shed: guests duck inside (a hiding spot), Diddy has to check it. Lots whose kit yard already has
        // a shed use that one; the others get one by the back fence where the yard is clear.
        static void YardShed(Transform lot, int index, Material steelMat)
        {
            var existing = lot.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name.StartsWith("DHB_Shed_Metal"));
            if (existing)
            {
                var b = existing.GetComponentsInChildren<Renderer>().Aggregate(new Bounds(existing.position, Vector3.zero), (acc, r) => { acc.Encapsulate(r.bounds); return acc; });
                // Enter from the side facing the house (toward the lot's front), else whichever side is clear.
                foreach (var dir in new[] { -lot.forward, lot.right, -lot.right, lot.forward })
                {
                    float reach = Mathf.Abs(Vector3.Dot(b.extents, new Vector3(Mathf.Abs(dir.x), 0, Mathf.Abs(dir.z)))) + .75f;
                    var entry = new Vector3(b.center.x, existing.position.y, b.center.z) + dir * reach;
                    if (!GameplayPhysics.CanOccupy(entry + Vector3.up * .05f, 1.8f, .42f, null)) continue;
                    var kitSpot = ExpansionKit.Hide(gameplay, $"{HouseNames[index]} garden shed", new Vector3(b.center.x, existing.position.y, b.center.z), Quaternion.LookRotation(dir).eulerAngles.y,
                        new Vector3(0, .08f, reach), new Vector3(0, .08f, 0), new Vector3(0, 1.1f, reach * .6f), new Vector3(b.size.x + .2f, 2.2f, reach + .3f));
                    Marker("LockerExit_" + kitSpot.name, kitSpot.entryPoint.position);
                    return;
                }
            }
            Vector3 world = default; float yaw = 0;
            bool found = false;
            foreach (var (local, turn) in new[] { (new Vector3(2.2f, 0, 20.5f), 90f), (new Vector3(15.8f, 0, 20.5f), 270f), (new Vector3(2.2f, 0, 16f), 90f), (new Vector3(15.8f, 0, 16f), 270f) })
            {
                world = lot.TransformPoint(local); yaw = lot.eulerAngles.y + turn;
                var rot = Quaternion.Euler(0, yaw, 0);
                if (Physics.CheckBox(world + Vector3.up * 1.1f, new Vector3(1f, 1f, .75f), rot, ~0, QueryTriggerInteraction.Ignore)) continue;
                if (!GameplayPhysics.CanOccupy(world + rot * new Vector3(0, .05f, 1.45f), 1.8f, .42f, null)) continue;
                found = true; break;
            }
            if (!found) { log.Add($"WARN no clear shed spot in lot {index + 1}"); return; }
            var spot = ExpansionKit.Hide(gameplay, $"{HouseNames[index]} garden shed", world, yaw, new Vector3(0, .08f, 1.45f), new Vector3(0, .08f, 0),
                new Vector3(0, 1.1f, .85f), new Vector3(1.9f, 2.2f, 1.4f));
            var shed = kit.Spawn("DHB_Shed_Metal", spot.transform, Vector3.zero, Quaternion.identity, null, null, "Garden shed", false);
            if (shed)
            {
                var b = LocalBounds(spot.transform);
                // Fit the kit shed to 1.8 x 1.3 m with its doors toward the entry.
                float s = Mathf.Min(1.8f / Mathf.Max(.01f, b.size.x), 1.3f / Mathf.Max(.01f, b.size.z));
                shed.transform.localScale = Vector3.one * Mathf.Clamp(s, .6f, 1.4f);
                var box = spot.gameObject.AddComponent<BoxCollider>(); box.center = new Vector3(0, 1f, 0); box.size = new Vector3(1.8f, 2f, 1.3f);
            }
            else
            {
                Block(spot.transform, "Shed body", new Vector3(0, 1f, 0), new Vector3(1.8f, 2f, 1.3f), corrugated, true, 1f);
                Block(spot.transform, "Shed door", new Vector3(0, .95f, .66f), new Vector3(1.1f, 1.8f, .04f), steelMat, false, 1f);
            }
            Marker("LockerExit_" + spot.name, spot.entryPoint.position);
        }

        // The party house's backyard: string lights, a speaker stack, coolers and the grill going.
        static void PartyBackyard(Transform lot, KitSpawner lotKit)
        {
            lotKit.Spawn("DHB_Grill_Kettle", lot, new Vector3(3, 0, 20), Quaternion.Euler(0, 30, 0));
            foreach (var p in new[] { new Vector3(3.5f, 0, 24.5f), new Vector3(4.8f, 0, 25.2f), new Vector3(2.4f, 0, 25.6f) })
                lotKit.Spawn("DHB_Chair_Plastic", lot, p, Quaternion.Euler(0, Rand(0, 360), 0));
        }
    }
}
#endif
