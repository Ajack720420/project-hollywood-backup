#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ProjectHollywood.Audio;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using UnityEditor;
using UnityEngine;
using static ProjectHollywood.Editor.Expansion.ExpansionKit;

namespace ProjectHollywood.Editor.Expansion
{
    // Compact Wal-Debt (32 x 28 m) built at original fixture scale. Store frame: front glazing at local z=0,
    // local +z into the store, x -16..16. Sales floor z 0..20, rear band z 20..28 (stockroom west, staff
    // passage/security nook east). Fixtures and their stock are transplanted from the furnished 120 x 96 m
    // reference with the pack's own prefabs and material bindings, keeping each authored relationship.
    public static class ExpansionStore
    {
        public const string RootName = "12 Wal-Debt — compact supercenter";
        public static readonly Vector3 Origin = new Vector3(61, .02f, -30);
        public const float Yaw = 90;
        public static readonly List<string> Log = new List<string>();
        const string SuperPrefabs = ExpansionPackSetup.SuperstoreRoot + "/Prefabs/";
        const string RetailPrefabs = ExpansionPackSetup.RetailRoot + "/Prefabs/";
        const float Ceiling = 6.0f, BackCeiling = 3.2f;

        [Serializable] sealed class LayoutJson { public PlacementJson[] placements; }
        [Serializable] sealed class PlacementJson { public string node, asset, role; public float[] position; }
        [Serializable] sealed class BindingJson { public string source_name, key; }
        [Serializable] sealed class ShopJson { public BindingJson[] materials; }
        [Serializable] sealed class CatalogJson { public ShopJson[] shops; }

        static Transform _reference, _root;
        static Dictionary<string, Transform> _nodes;
        static Dictionary<string, PlacementJson> _placements;
        static Dictionary<string, Material> _bindings;
        static Material M(string sourceName) => _bindings.TryGetValue(sourceName, out var m) ? m : throw new InvalidOperationException("No superstore binding for " + sourceName);

        public static Transform Build(Transform gameplay)
        {
            LoadReference();
            try
            {
                _root = new GameObject(RootName).transform;
                _root.SetPositionAndRotation(Origin, Quaternion.Euler(0, Yaw, 0));
                _root.gameObject.AddComponent<IndoorShelter>();
                Shell(gameplay);
                SalesFloor();
                Apparel(gameplay);
                RearBand(gameplay);
                Lighting();
                return _root;
            }
            finally { if (_reference) UnityEngine.Object.DestroyImmediate(_reference.gameObject); }
        }

        static void LoadReference()
        {
            var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(ExpansionPackSetup.SuperstoreRoot + "/ReferenceModels/Wal_Debt_Supercenter.fbx");
            _reference = ((GameObject)PrefabUtility.InstantiatePrefab(fbx)).transform;
            _nodes = new Dictionary<string, Transform>();
            foreach (Transform t in _reference.GetComponentsInChildren<Transform>(true)) _nodes[t.name] = t;
            var layout = JsonUtility.FromJson<LayoutJson>(File.ReadAllText(ExpansionPackSetup.SuperstoreRoot + "/Documentation/SuperstoreLayout.json"));
            _placements = layout.placements.ToDictionary(p => p.node, p => p);
            var catalog = JsonUtility.FromJson<CatalogJson>(File.ReadAllText(ExpansionPackSetup.SuperstoreRoot + "/Data/RetailUnityCatalog.json"));
            _bindings = new Dictionary<string, Material>();
            foreach (var b in catalog.shops[0].materials)
                _bindings[b.source_name] = AssetDatabase.LoadAssetAtPath<Material>(ExpansionPackSetup.SuperstoreRoot + "/Materials/" + b.key + ".mat");
        }

        static Vector3 PlanCentre(Transform node)
        {
            var r = node.GetComponent<Renderer>();
            return r ? r.bounds.center : node.position;
        }

        // Re-creates reference nodes relative to a new anchor frame given in store-local coordinates.
        // Placement nodes become the pack's LOD prefab (aligned to its Visual_LOD0 template exactly as the pack's
        // builder does); unique nodes (batched shelf stock, lane lights) are copied with bound materials.
        static int Transplant(Transform parent, Matrix4x4 refAnchor, Vector3 localPos, float localYaw, IEnumerable<Transform> members, bool cullStock = true)
        {
            var newAnchor = _root.localToWorldMatrix * Matrix4x4.TRS(localPos, Quaternion.Euler(0, localYaw, 0), Vector3.one) * Matrix4x4.Rotate(refAnchor.rotation);
            var refInverse = Matrix4x4.TRS(refAnchor.GetColumn(3), refAnchor.rotation, Vector3.one).inverse;
            int count = 0;
            foreach (var node in members)
            {
                var m = newAnchor * refInverse * node.localToWorldMatrix;
                _placements.TryGetValue(node.name, out var p);
                if (p != null && !string.IsNullOrEmpty(p.asset))
                {
                    string path = SuperPrefabs + p.asset + ".prefab";
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                    if (!prefab) { Log.Add("Missing superstore prefab " + p.asset); continue; }
                    var template = prefab.transform.Find("Visual_LOD0").GetComponentsInChildren<MeshFilter>(true).First().transform;
                    var placement = m * template.localToWorldMatrix.inverse;
                    var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
                    go.name = node.name;
                    go.transform.SetPositionAndRotation(placement.GetColumn(3), placement.rotation);
                    go.transform.localScale = Vector3.one;
                    foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.isStatic = true;
                }
                else
                {
                    var f = node.GetComponent<MeshFilter>(); var r = node.GetComponent<MeshRenderer>();
                    if (!f || !r) continue;
                    var go = new GameObject(node.name); go.transform.SetParent(parent, false);
                    go.transform.SetPositionAndRotation(m.GetColumn(3), m.rotation); go.transform.localScale = m.lossyScale;
                    go.AddComponent<MeshFilter>().sharedMesh = f.sharedMesh;
                    var nr = go.AddComponent<MeshRenderer>();
                    nr.sharedMaterials = r.sharedMaterials.Select(x => M(x.name.Replace(" (Instance)", ""))).ToArray();
                    go.isStatic = true;
                    if (cullStock)
                    {
                        // Batched merchandise has no authored LODs; cull it when it is a few pixels tall.
                        var lod = go.AddComponent<LODGroup>(); lod.SetLODs(new[] { new LOD(.02f, new Renderer[] { nr }) }); lod.RecalculateBounds();
                        nr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    }
                }
                count++;
            }
            return count;
        }

        static Transform N(string name) => _nodes.TryGetValue(name, out var t) ? t : throw new InvalidOperationException("Reference node missing " + name);
        static string Bay(int i) => $"{i:0000}";

        // One stocked gondola bay = the gondola placement plus its batched stock node.
        static void Bays(Transform parent, int first, int count, Vector3 localStart, float localYaw, Vector3 localStep)
        {
            var anchor = N("DSS_Blue_Trim_Gondola_Placed_" + Bay(first)).localToWorldMatrix;
            for (int i = 0; i < count; i++)
            {
                var gondola = N("DSS_Blue_Trim_Gondola_Placed_" + Bay(first + i));
                var stock = _nodes.TryGetValue("DSS_STOCK_Bay_" + Bay(first + i), out var s) ? s : null;
                var refFrame = gondola.localToWorldMatrix;
                var members = stock ? new[] { gondola, stock } : new[] { gondola };
                Transplant(parent, refFrame, localStart + localStep * i, localYaw, members);
            }
        }

        static IEnumerable<Transform> Near(Vector3 refCentre, float radius, params string[] roles) =>
            _placements.Values.Where(p => roles.Contains(p.role) && _nodes.ContainsKey(p.node))
                .Select(p => _nodes[p.node]).Where(t => { var c = PlanCentre(t); c.y = 0; var a = refCentre; a.y = 0; return (c - a).magnitude <= radius; });

        // ---------- Shell ----------

        static void Shell(Transform gameplay)
        {
            var g = Group(_root, "Shell — floor, walls, roof and storefront");
            var concrete = M("WDS_Polished_Retail_Concrete"); var paint = M("DRI_room_paint"); var blue = M("WDS_blue"); var white = M("WDS_white");
            var parged = Lib("Concrete_Parged_V1"); var eifs = Lib("Stucco_White_V0"); var membrane = Mat("Expansion_RoofMembrane", new Color(.11f, .11f, .12f), .15f);
            // Floor and ceilings are 4 m tiles: URP Forward lights each object with at most four additional lights.
            for (float x = -16f; x < 16f; x += 4) for (float z = 0; z < 28f; z += 4)
                Block(g, "Polished concrete floor tile", new Vector3(x + 2, -.1f, z + 2), new Vector3(4f, .2f, 4f), concrete, true, 4);
            // Side and rear walls: parged block outside, store paint inside.
            Wall(g, "West wall", new Vector3(-16, 0, 14), new Vector3(.3f, 6.6f, 28.3f), parged, paint, Vector3.right);
            Wall(g, "East wall", new Vector3(16, 0, 14), new Vector3(.3f, 6.6f, 28.3f), parged, paint, Vector3.left);
            // Rear wall with the personnel loading door (x -1) and the closed loading shutter (x 3).
            float zr = 28;
            Wall(g, "Rear wall (west run)", new Vector3((-16.15f - 1.7f) * .5f, 0, zr), new Vector3(14.45f, 6.6f, .3f), parged, paint, Vector3.back);
            Wall(g, "Rear wall (door to shutter)", new Vector3((-.3f + 1.4f) * .5f, 0, zr), new Vector3(1.7f, 6.6f, .3f), parged, paint, Vector3.back);
            Wall(g, "Rear wall (east run)", new Vector3((4.6f + 16.15f) * .5f, 0, zr), new Vector3(11.55f, 6.6f, .3f), parged, paint, Vector3.back);
            Block(g, "Rear wall over loading door", new Vector3(-1f, (2.25f + 6.6f) * .5f, zr), new Vector3(1.4f, 4.35f, .3f), parged, true, 2);
            Block(g, "Rear wall over shutter", new Vector3(3f, (3.3f + 6.6f) * .5f, zr), new Vector3(3.2f, 3.3f, .3f), parged, true, 2);
            Shutter(g, new Vector3(3f, 0, zr));
            // Storefront: retail pack glazing and doorway modules (2 x 3 m) with a blue/white EIFS band above.
            for (int i = 0; i < 16; i++)
            {
                float x = -15 + i * 2;
                bool door = i == 2 || i == 11;
                Prefab(RetailPrefabs + (door ? "DRI_Shop_Doorway_Wall_2m.prefab" : "DRI_Storefront_Window_Wall_2m.prefab"), g, new Vector3(x, 0, 0), 0);
                if (door)
                {
                    Prefab(RetailPrefabs + "DRI_Shop_Door_Frame.prefab", g, new Vector3(x, 0, 0), 0);
                    ShopDoor(gameplay, x, i == 2 ? "Wal-Debt entrance door" : "Wal-Debt exit door");
                }
            }
            Block(g, "Storefront fascia band", new Vector3(0, 4.85f, 0), new Vector3(32.3f, 3.7f, .3f), eifs, true, 2);
            Block(g, "Storefront blue stripe", new Vector3(0, 3.35f, -.16f), new Vector3(32.3f, .5f, .04f), blue, false, 2);
            Block(g, "Storefront parapet blue cap", new Vector3(0, 6.75f, -.02f), new Vector3(32.5f, .3f, .4f), blue, false, 2);
            var sign = Prefab(SuperPrefabs + "DSS_Wal_Debt_Sign.prefab", g, new Vector3(-2, 4.05f, -.2f), 180, new Vector3(1.7f, 1.7f, 1.7f), "Wal-Debt identity sign (exterior)");
            foreach (var x in new[] { -11f, 7f })
            {
                Block(g, "Entrance canopy", new Vector3(x, 3.05f, -1.0f), new Vector3(3.4f, .16f, 2f), blue, true, 1);
                Light(g, "Entrance canopy downlight", new Vector3(x, 2.9f, -1.3f), new Color(.85f, .92f, 1f), 1.2f, 6, LightType.Spot, false, 110);
            }
            // Ceilings and roof.
            for (float x = -16f; x < 16f; x += 4) for (float z = 0; z < 20f; z += 4)
                Block(g, "Sales floor ceiling tile", new Vector3(x + 2, Ceiling + .05f, z + 2), new Vector3(4f, .1f, 4f), white, true, 4);
            for (float x = -16f; x < 16f; x += 4)
                Block(g, "Rear band ceiling tile (acoustic)", new Vector3(x + 2, BackCeiling + .05f, 24), new Vector3(4f, .1f, 7.7f), white, true, 1.2f);
            Block(g, "Roof deck", new Vector3(0, 6.7f, 14), new Vector3(32.6f, .2f, 28.6f), membrane, true, 4);
            foreach (var (c, s) in new[] { (new Vector3(0, 7.15f, 28.2f), new Vector3(32.6f, .7f, .25f)), (new Vector3(-16.2f, 7.15f, 14), new Vector3(.25f, .7f, 28.6f)), (new Vector3(16.2f, 7.15f, 14), new Vector3(.25f, .7f, 28.6f)) })
                Block(g, "Roof parapet", c, s, parged, true, 2);
            Block(g, "Rooftop unit", new Vector3(-6, 7.4f, 12), new Vector3(2.4f, 1.2f, 3.2f), Lib("Metal_Galvanized_V0"), true, 1);
            Block(g, "Rooftop unit", new Vector3(8, 7.4f, 18), new Vector3(2.4f, 1.2f, 3.2f), Lib("Metal_Galvanized_V0"), true, 1);
            // Rear band partitions: two separated sales-floor connections (stockroom door at x -11, open staff
            // doorway into the nook at x 10) and a stockroom/nook opening at z 24.
            Partition(g, paint, gameplay);
            Log.Add("Wal-Debt shell: 32 x 28 m, 6 m sales floor, 3.2 m rear band, two storefront doors, loading door and closed shutter");
        }

        static void Wall(Transform g, string name, Vector3 baseCentre, Vector3 size, Material outside, Material inside, Vector3 inward)
        {
            Block(g, name, baseCentre + Vector3.up * size.y * .5f, size, outside, true, 2);
            var lining = new Vector3(Mathf.Abs(inward.x) > 0 ? .02f : size.x - .6f, size.y - .4f, Mathf.Abs(inward.z) > 0 ? .02f : size.z - .6f);
            Block(g, name + " — interior paint", baseCentre + Vector3.up * (size.y * .5f - .2f) + inward * (Mathf.Abs(inward.x) > 0 ? size.x : size.z) * .5f + inward * .011f, lining, inside, false, 2);
        }

        static void Partition(Transform g, Material paint, Transform gameplay)
        {
            float z = 20, t = .2f;
            // Sales/rear partition: x -15.85..15.85 with openings at -11.55..-10.45 (door) and 9.2..10.8 (open).
            void Run(float x0, float x1, float y0 = 0, float y1 = Ceiling) => Block(g, "Sales floor rear partition", new Vector3((x0 + x1) * .5f, (y0 + y1) * .5f, z), new Vector3(x1 - x0, y1 - y0, t), paint, true, 2);
            Run(-15.85f, -11.7f); Run(-11.7f, -10.3f, 2.25f); Run(-10.3f, 9.2f); Run(9.2f, 10.8f, 2.45f); Run(10.8f, 15.85f);
            Prefab(RetailPrefabs + "DRI_Staff_Door_Frame.prefab", g, new Vector3(-11, 0, z), 0, new Vector3(1.3f, 1.04f, 1));
            StaffDoor(gameplay, new Vector3(-11, 0, z), "Wal-Debt stockroom door", 0, -90);
            // Stockroom / nook wall at x 6 with a 1.6 m opening.
            void Side(float z0, float z1, float y0 = 0, float y1 = BackCeiling) => Block(g, "Stockroom / security nook wall", new Vector3(6, (y0 + y1) * .5f, (z0 + z1) * .5f), new Vector3(t, y1 - y0, z1 - z0), paint, true, 2);
            Side(20.1f, 23.2f); Side(23.2f, 24.8f, 2.3f); Side(24.8f, 27.85f);
            Block(g, "EMPLOYEES ONLY plate", new Vector3(10, 2.65f, z - .12f), new Vector3(1.4f, .22f, .02f), Mat("Expansion_StaffPlate", new Color(.9f, .9f, .86f), .3f, new Color(.25f, .25f, .22f)), false, 1);
        }

        static void ShopDoor(Transform gameplay, float x, string name)
        {
            var hinge = _root.TransformPoint(new Vector3(x - .59f, 0, 0));
            var leaf = Prefab(RetailPrefabs + "DRI_Shop_Glass_Door_Leaf.prefab", _root, Vector3.zero, 0);
            leaf.transform.SetPositionAndRotation(hinge, _root.rotation);
            Door(gameplay, name, hinge, _root.rotation, leaf, new Vector3(.59f, 1.15f, .03f), new Vector3(1.18f, 2.3f, .1f), 90);
        }

        static void StaffDoor(Transform gameplay, Vector3 local, string name, float yaw, float open)
        {
            var rot = _root.rotation * Quaternion.Euler(0, yaw, 0);
            // Staff leaves scaled to 1.2 m commercial doors so bots (0.42 m radius) fit through.
            var hinge = _root.TransformPoint(local) + rot * new Vector3(-.62f, 0, 0);
            var leaf = Prefab(RetailPrefabs + "DRI_Staff_Steel_Door_Leaf.prefab", _root, Vector3.zero, 0, new Vector3(1.25f, 1.04f, 1));
            leaf.transform.SetPositionAndRotation(hinge, rot);
            Door(gameplay, name, hinge, rot, leaf, new Vector3(.6f, 1.09f, 0), new Vector3(1.2f, 2.18f, .08f), open);
        }

        static void Shutter(Transform g, Vector3 c)
        {
            var steel = Lib("Metal_Galvanized_V0"); var dark = Lib("Metal_BlackPaint_V0");
            for (int i = 0; i < 22; i++)
                Block(g, "Loading shutter slat", c + new Vector3(0, .08f + i * .15f, 0), new Vector3(3.0f, .13f, .1f), steel, i == 0, 1);
            Block(g, "Loading shutter (closed) collision", c + new Vector3(0, 1.65f, 0), new Vector3(3.0f, 3.3f, .14f), steel, true, 1).GetComponent<Renderer>().enabled = false;
            Block(g, "Shutter guide rail", c + new Vector3(-1.56f, 1.65f, 0), new Vector3(.1f, 3.3f, .2f), dark, false, 1);
            Block(g, "Shutter guide rail", c + new Vector3(1.56f, 1.65f, 0), new Vector3(.1f, 3.3f, .2f), dark, false, 1);
            Block(g, "Shutter hood", c + new Vector3(0, 3.45f, .25f), new Vector3(3.3f, .4f, .45f), dark, true, 1);
            foreach (var x in new[] { -1.3f, 1.3f }) Block(g, "Dock bumper", c + new Vector3(x, .9f, .3f), new Vector3(.25f, .45f, .2f), Lib("Rubber_V0"), true, 1);
        }

        // ---------- Sales floor ----------

        static void SalesFloor()
        {
            var g = Group(_root, "Sales floor — checkouts, coolers and grocery runs");
            // Checkout block: two staffed conveyor lanes with registers, terminals, printers, impulse stock,
            // lane lights and the endcap gondolas between them, exactly as authored in the reference.
            var lane1 = N("DSS_Checkout_Conveyor_Placed_0001"); var lane2 = N("DSS_Checkout_Conveyor_Placed_0002");
            var refCentre = (lane1.position + lane2.position) * .5f;
            var checkout = _placements.Values.Where(p => _nodes.ContainsKey(p.node) && new[] { "checkout_lane", "checkout_register", "payment_terminal", "receipt_printer", "checkout_impulse", "checkout_detail", "gondola", "batched_shelf_stock" }.Contains(p.role))
                .Select(p => _nodes[p.node]).Where(t => { var b = t.GetComponent<Renderer>() ? t.GetComponent<Renderer>().bounds : new Bounds(t.position, Vector3.zero); return b.size.x < 4 && b.size.z < 4 && Mathf.Abs(b.center.x - refCentre.x) < 3.4f && Mathf.Abs(b.center.z - refCentre.z) < 2.6f; }).ToList();
            int n = Transplant(Group(g, "Checkout lanes 1-2 (reference block)"), Matrix4x4.TRS(refCentre, Quaternion.identity, Vector3.one), new Vector3(-3.5f, 0, 4.9f), 0, checkout);
            Log.Add($"Checkout block: {n} authored pieces transplanted");
            // Cooler wall along the west wall: six two-door coolers with their cold stock.
            var coolers = Group(g, "Cooler wall");
            for (int i = 0; i < 6; i++)
            {
                var cooler = N("DSS_Blue_Trim_Cooler_Placed_" + Bay(30 + i));
                var members = new List<Transform> { cooler }; members.AddRange(Near(cooler.position, .74f, "cold_stock"));
                Transplant(coolers, cooler.localToWorldMatrix, new Vector3(-14.86f, 0, 8.6f + i * 1.52f), 0, members);
            }
            // Four short stocked runs (4 + 3 bays) with a cross-aisle; different departments.
            var runs = Group(g, "Grocery and household runs");
            int[] firsts = { 1, 193, 510, 626 }; float[] xs = { -11f, -7f, -3f, 1f };
            for (int r = 0; r < 4; r++)
            {
                Bays(runs, firsts[r], 4, new Vector3(xs[r], 0, 9.2f), 0, new Vector3(0, 0, 1.045f));
                Bays(runs, firsts[r] + 4, 3, new Vector3(xs[r], 0, 15.32f), 0, new Vector3(0, 0, 1.045f));
            }
            // Fixtures, signs and carts.
            Prefab(SuperPrefabs + "DSS_Checkout_Sign.prefab", g, new Vector3(-3.5f, 3.9f, 4.9f), 180, null, "Checkout hanging sign");
            Prefab(SuperPrefabs + "DSS_Grocery_Sign.prefab", g, new Vector3(-5f, 4.2f, 13.85f), 180, null, "Grocery hanging sign");
            Prefab(SuperPrefabs + "DSS_Home_Essentials_Sign.prefab", g, new Vector3(-1f, 4.2f, 17f), 180, null, "Home essentials hanging sign");
            foreach (var x in new[] { -12.5f, 6.0f }) Prefab(SuperPrefabs + "DSS_Low_Price_Sign.prefab", g, new Vector3(x, .8f, .45f), 180, null, "Everyday Low Expectations panel");
            for (int i = 0; i < 2; i++)
            {
                Prefab(SuperPrefabs + "DSS_Exit_Security_Gate.prefab", g, new Vector3(-11 + (i == 0 ? -.85f : .85f), 0, 1.2f), 90);
                Prefab(SuperPrefabs + "DSS_Exit_Security_Gate.prefab", g, new Vector3(7 + (i == 0 ? -.85f : .85f), 0, 1.2f), 90);
            }
            for (int i = 0; i < 5; i++) Prefab(SuperPrefabs + "DSS_Shopping_Cart.prefab", g, new Vector3(-14.6f, 0, 1.4f + i * .56f), 0, null, "Nested shopping cart");
            Prefab(SuperPrefabs + "DSS_Shopping_Cart.prefab", g, new Vector3(-9.2f, 0, 13.6f), 63, null, "Abandoned shopping cart");
            Prefab(SuperPrefabs + "DSS_Shopping_Cart.prefab", g, new Vector3(-0.8f, 0, 18.9f), 205, null, "Abandoned shopping cart");
            Prefab(SuperPrefabs + "DSS_Electronics_Cabinet.prefab", g, new Vector3(4.3f, 0, 19.45f), 180, null, "Locked electronics cabinet");
            foreach (var p in new[] { new Vector3(-7, Ceiling, 6), new Vector3(3, Ceiling, 12), new Vector3(-12, Ceiling, 17) })
                Prefab(SuperPrefabs + "DRI_Security_Dome_Camera.prefab", g, p, 0);
            // Suspended LED bays (fixtures only; a few carry lights in Lighting()).
            var bays = Group(g, "Suspended LED bays");
            for (int ix = 0; ix < 5; ix++) for (int iz = 0; iz < 4; iz++)
            {
                var p = new Vector3(-12 + ix * 6, 4.6f, 5 + iz * 4);
                Prefab(SuperPrefabs + "DSS_Ceiling_LED_Bay.prefab", bays, p, 0);
                foreach (int s in new[] { -1, 1 }) Block(bays, "LED bay drop rod", p + new Vector3(s * .9f, (Ceiling - 4.6f) * .5f + .05f, 0), new Vector3(.02f, Ceiling - 4.6f, .02f), M("WDS_silver"), false, 1);
            }
        }

        // ---------- Apparel corner and fitting booths ----------

        static void Apparel(Transform gameplay)
        {
            var g = Group(_root, "Apparel corner");
            var floor = Lib("Wood_StainedOak_V0");
            Block(g, "Apparel vinyl plank floor", new Vector3(9.4f, .003f, 13.3f), new Vector3(12.6f, .01f, 12.4f), floor, false, 2);
            string[] rails = { "0001", "0002", "0003", "0004", "0001", "0003" };
            Vector3[] spots = { new Vector3(5.2f, 0, 8.6f), new Vector3(9.0f, 0, 8.6f), new Vector3(5.2f, 0, 11.6f), new Vector3(9.0f, 0, 11.6f), new Vector3(5.2f, 0, 16.6f), new Vector3(9.0f, 0, 16.6f) };
            for (int i = 0; i < rails.Length; i++)
            {
                var rail = N("DRI_Clothing_Rail_Placed_" + rails[i]);
                var members = new List<Transform> { rail }; members.AddRange(Near(rail.position, .95f, "apparel_stock"));
                Transplant(g, rail.localToWorldMatrix, spots[i], 0, members);
            }
            var pants = N("DRI_Two_Tier_Pants_Rack_Placed_0001");
            var pm = new List<Transform> { pants }; pm.AddRange(Near(pants.position, 1.1f, "apparel_stock"));
            Transplant(g, pants.localToWorldMatrix, new Vector3(12.6f, 0, 9.4f), 90, pm);
            var tees = _placements.Values.FirstOrDefault(p => p.asset == "DSSX_Folded_Tees" && _nodes.ContainsKey(p.node));
            if (tees != null)
            {
                var table = _placements.Values.Where(p => p.asset == "DRI_Display_Table" && _nodes.ContainsKey(p.node)).OrderBy(p => (PlanCentre(_nodes[p.node]) - PlanCentre(_nodes[tees.node])).sqrMagnitude).First();
                var tm = new List<Transform> { _nodes[table.node] }; tm.AddRange(Near(_nodes[table.node].position, .8f, "display_product", "expansion_stock"));
                Transplant(g, _nodes[table.node].localToWorldMatrix, new Vector3(7.1f, 0, 14.1f), 0, tm);
            }
            Prefab(RetailPrefabs + "DRI_Retail_Mannequin.prefab", g, new Vector3(4.2f, 0, 6.9f), 180);
            Prefab(RetailPrefabs + "DRI_Retail_Mannequin.prefab", g, new Vector3(12.4f, 0, 6.9f), 200);
            Prefab(RetailPrefabs + "DRI_Full_Length_Mirror.prefab", g, new Vector3(15.8f, 0, 13.4f), -90);
            Prefab(SuperPrefabs + "DRI_Accessory_Shelf.prefab", g, new Vector3(15.6f, 0, 11.4f), -90);
            // Two fitting booths against the east wall: functional hiding spots behind their curtains.
            var hides = Group(gameplay, "Wal-Debt hiding spots");
            for (int i = 0; i < 2; i++) FittingBooth(g, hides, new Vector3(14.88f, 0, 15.3f + i * 2.14f), i + 1);
        }

        static void FittingBooth(Transform g, Transform hides, Vector3 local, int number)
        {
            // The booth's open front faces into the store (-x). Determine which local side of the shell is open.
            var shell = Prefab(RetailPrefabs + "DRI_Fitting_Room_Shell.prefab", g, local, -90, null, "Fitting booth " + number);
            Physics.SyncTransforms();
            float openSign = OpenSide(shell);
            if (openSign < 0) { shell.transform.localRotation = Quaternion.Euler(0, 90, 0); Physics.SyncTransforms(); }
            var centre = _root.TransformPoint(local);
            var curtain = Prefab(RetailPrefabs + "DRI_Fitting_Curtain.prefab", g, local + new Vector3(-.95f, 0, .5f), -90, null, "Fitting curtain " + number);
            float yaw = _root.eulerAngles.y - 90; // spot +z = store -x (out of the booth)
            var spot = Hide(hides, $"Wal-Debt fitting booth {number}", centre, yaw, new Vector3(0, .1f, 1.6f), new Vector3(0, .1f, -.1f), new Vector3(0, 1.0f, .4f), new Vector3(1.9f, 2.0f, 1.6f));
            // The curtain closes the booth for occupants: a thin solid sheet across the opening.
            var sheet = new GameObject("Booth curtain collision"); sheet.transform.SetParent(spot.transform, false);
            sheet.transform.localPosition = new Vector3(0, 1.0f, .93f);
            sheet.AddComponent<BoxCollider>().size = new Vector3(1.9f, 1.9f, .04f);
        }

        // +1 when the shell's local +z face is open (a ray from local +z reaches deep inside), else -1.
        static float OpenSide(GameObject shell)
        {
            var t = shell.transform;
            float Depth(float sign)
            {
                var o = t.TransformPoint(new Vector3(0, 1.0f, sign * 2.5f)); var d = t.TransformDirection(new Vector3(0, 0, -sign));
                var hits = Physics.RaycastAll(o, d, 5f, ~0, QueryTriggerInteraction.Ignore).Where(h => h.collider.transform.IsChildOf(t)).OrderBy(h => h.distance).ToArray();
                return hits.Length > 0 ? hits[0].distance : 5f;
            }
            return Depth(1) >= Depth(-1) ? 1 : -1;
        }

        // ---------- Rear band: stockroom and security nook ----------

        static void RearBand(Transform gameplay)
        {
            var g = Group(_root, "Stockroom — backstock shelving, cartons and loading door");
            // Back wall shelving (11 bays) and a broken central rack: entering never reveals the whole room.
            Bays(g, 481, 11, new Vector3(-14.9f, 0, 27.2f), 90, new Vector3(1.045f, 0, 0));
            Bays(g, 492, 4, new Vector3(-14.0f, 0, 23.5f), 90, new Vector3(1.045f, 0, 0));
            Bays(g, 496, 4, new Vector3(-7.2f, 0, 23.5f), 90, new Vector3(1.045f, 0, 0));
            var cartons = _placements.Values.Where(p => p.role == "stockroom_supply" && _nodes.ContainsKey(p.node)).Select(p => _nodes[p.node]).ToList();
            if (cartons.Count > 0)
            {
                var c0 = cartons[0].localToWorldMatrix;
                Transplant(g, c0, new Vector3(1.6f, 0, 25.3f), 0, cartons);
                Transplant(g, c0, new Vector3(1.0f, 0, 21.0f), 0, cartons.Take(18));
            }
            foreach (var (p, asset, yaw) in new[] { (new Vector3(-2.0f, 0, 20.9f), "DSS_Scamsung_TV65_Box", 10f), (new Vector3(-1.5f, 0, 21.3f), "DSS_Scamsung_TV55_Box", -5f),
                (new Vector3(-3.0f, 0, 21.0f), "DSSX_Microwave_Box", 0f), (new Vector3(-3.0f, .33f, 21.0f), "DSSX_Microwave_Box", 8f), (new Vector3(-2.4f, 0, 21.2f), "DSSX_Vacuum_Box", 30f) })
                Prefab(SuperPrefabs + asset + ".prefab", g, p, yaw);
            Prefab(SuperPrefabs + "DRI_Fire_Extinguisher.prefab", g, new Vector3(-.2f, 0, 27.7f), 180);
            StaffDoor(gameplay, new Vector3(-1, 0, 28), "Wal-Debt loading door", 180, 90);
            Prefab(RetailPrefabs + "DRI_Staff_Door_Frame.prefab", g, new Vector3(-1, 0, 28), 180, new Vector3(1.3f, 1.04f, 1));
            Block(g, "Exit sign (emergency)", new Vector3(-1, 2.45f, 27.82f), new Vector3(.36f, .14f, .03f), Mat("Expansion_ExitRed", new Color(.6f, .04f, .03f), .4f, new Color(2.2f, .12f, .08f)), false, 1);

            var hides = gameplay.Find("Wal-Debt hiding spots");
            if (!hides) hides = Group(gameplay, "Wal-Debt hiding spots");
            CartonFort(g, hides);
            var nook = Group(_root, "Staff passage and security nook");
            var desk = Lib("Wood_StainedDark_V0"); var metal = Lib("Paint_Gray_V0");
            Block(nook, "Security desk", new Vector3(11.5f, .38f, 27.25f), new Vector3(2.4f, .76f, .7f), desk, true, 1);
            Prefab(SuperPrefabs + "DRI_Eyes_Open_Quad_Monitor.prefab", nook, new Vector3(11.2f, .76f, 27.35f), 180);
            Prefab(SuperPrefabs + "DRI_Night_Drop_Undercounter_Safe.prefab", nook, new Vector3(12.3f, 0, 27.3f), 180);
            Prefab(SuperPrefabs + "DRI_Open_Trash_Bin.prefab", nook, new Vector3(13.2f, 0, 27.4f), 0);
            Prefab(SuperPrefabs + "DRI_Security_Dome_Camera.prefab", nook, new Vector3(9, BackCeiling, 24), 0);
            Prefab(SuperPrefabs + "DRI_Security_Dome_Camera.prefab", g, new Vector3(-6, BackCeiling, 25.5f), 0);
            Block(nook, "Time clock", new Vector3(6.13f, 1.45f, 21.2f), new Vector3(.05f, .3f, .25f), metal, false, 1);
            // Staff lockers along the east wall; the end locker is a hiding spot.
            for (int i = 0; i < 3; i++)
                Block(nook, "Staff locker", new Vector3(15.5f, 1.0f, 21.0f + i * .62f), new Vector3(.6f, 2.0f, .6f), metal, true, 1);
            var spot = Hide(hides, "Wal-Debt staff locker", _root.TransformPoint(new Vector3(15.5f, 0, 23.0f)), _root.eulerAngles.y - 90,
                new Vector3(0, .1f, 1.25f), new Vector3(0, .1f, 0), new Vector3(0, 1.0f, .3f), new Vector3(1.0f, 2.0f, 1.2f));
            Block(spot.transform, "Locker body", new Vector3(0, 1.0f, 0), new Vector3(.6f, 2.0f, .6f), metal, true, 1).isStatic = false;
            for (int i = 0; i < 5; i++) Block(spot.transform, "Locker louvre", new Vector3(0, 1.62f + i * .06f, .305f), new Vector3(.4f, .02f, .02f), Lib("Metal_BlackPaint_V0"), false, 1).isStatic = false;
            ProjectSetup.CreateSceneItemPickup("WalDebt_Stockroom_Bat", PickupItemType.BaseballBat, _root.TransformPoint(new Vector3(-9.0f, .7f, 21.4f))).transform.SetParent(gameplay, true);
            ProjectSetup.CreateSceneItemPickup("WalDebt_Pharmacy_Medkit", PickupItemType.Medkit, _root.TransformPoint(new Vector3(-5.0f, .7f, 13.8f))).transform.SetParent(gameplay, true);
            // Shop-only items: energy drinks at the cooler wall and by the checkouts; the hockey helmet sits in the
            // security nook at the back, so the best item is in the most dangerous room.
            ProjectSetup.CreateSceneItemPickup("WalDebt_Cooler_EnergyDrink", PickupItemType.EnergyDrink, _root.TransformPoint(new Vector3(-13.0f, .7f, 11.0f))).transform.SetParent(gameplay, true);
            ProjectSetup.CreateSceneItemPickup("WalDebt_Checkout_EnergyDrink", PickupItemType.EnergyDrink, _root.TransformPoint(new Vector3(-8.5f, .7f, 2.5f))).transform.SetParent(gameplay, true);
            ProjectSetup.CreateSceneItemPickup("WalDebt_SecurityNook_Helmet", PickupItemType.Helmet, _root.TransformPoint(new Vector3(10.55f, 1.04f, 27.25f))).transform.SetParent(gameplay, true);
            Log.Add("Wal-Debt rear band: 19 backstock bays in an offset layout, carton stacks, loading door, security nook, staff locker");
            Log.Add("Wal-Debt: shop items — energy drinks at the coolers and checkouts, hockey helmet in the security nook");
            Station(gameplay, "Wal-Debt security monitors (hunter CCTV)", _root.TransformPoint(new Vector3(11.2f, 0, 26.6f)), _root.eulerAngles.y + 180, HunterStation.SecurityMonitors);
            Log.Add("Wal-Debt: hunter station — security monitors reveal every guest");
        }

        // Stacked cartons forming a closed cubby in the stockroom corner; the survivor squeezes in behind them.
        static void CartonFort(Transform g, Transform hides)
        {
            var world = _root.TransformPoint(new Vector3(-15.0f, 0, 21.3f));
            float yaw = _root.eulerAngles.y + 90; // spot +z = store +x (out into the stockroom aisle)
            var spot = Hide(hides, "Wal-Debt stockroom carton fort", world, yaw, new Vector3(0, .1f, 1.5f), new Vector3(0, .1f, -.1f), new Vector3(0, 1.0f, .3f), new Vector3(1.6f, 2.0f, 1.6f));
            var t = spot.transform;
            var solid = new GameObject("Carton fort collision"); solid.transform.SetParent(t, false);
            solid.transform.localPosition = new Vector3(0, .85f, 0); solid.AddComponent<BoxCollider>().size = new Vector3(1.4f, 1.7f, 1.3f);
            int k = 0;
            for (int layer = 0; layer < 4; layer++)
                for (int a = 0; a < 3; a++)
                    for (int b = 0; b < 3; b++)
                    {
                        if (a == 1 && b == 1 && layer < 3) continue; // hollow core
                        var c = Prefab(SuperPrefabs + "DRI_Stock_Carton.prefab", t, new Vector3(-.47f + a * .47f, layer * .36f, -.34f + b * .34f), (k++ % 3) * 2f);
                        c.isStatic = false;
                    }
        }

        // ---------- Lighting ----------

        static void Lighting()
        {
            var g = Group(_root, "Night practical lights — Wal-Debt");
            var led = new Color(.82f, .9f, 1f); var warm = new Color(1f, .8f, .55f);
            // Patchy: only some LED bays are lit, a few at reduced output.
            (Vector3 p, float i, bool shadow)[] lit = { (new Vector3(-12, 4.4f, 9), 2.0f, false), (new Vector3(0, 4.4f, 5), 2.4f, true), (new Vector3(6, 4.4f, 13), 1.6f, false),
                (new Vector3(-6, 4.4f, 17), 1.2f, false), (new Vector3(12, 4.4f, 17), 1.8f, false), (new Vector3(-12, 4.4f, 17), .8f, false), (new Vector3(-4, 4.4f, 11), 1.5f, false) };
            foreach (var l in lit) Light(g, "Lit LED bay", l.p, led, l.i, 12, LightType.Point, l.shadow);
            // The two storefront doors and the east front corner were pitch black from inside: a dim bay over each
            // entrance keeps the way out readable without lighting the whole front.
            Light(g, "Entrance LED bay (dim)", new Vector3(-11, 4.4f, 3.5f), led, 1.1f, 9, LightType.Point, false);
            Light(g, "Exit LED bay (dim)", new Vector3(8, 4.4f, 4f), led, 1.1f, 9, LightType.Point, false);
            Light(g, "Security nook ceiling light (dim)", new Vector3(10.5f, 3.0f, 23.5f), led, .7f, 6, LightType.Point, false);
            Light(g, "Cooler glow", new Vector3(-14.2f, 1.6f, 12.4f), new Color(.75f, .9f, 1f), 1.6f, 6, LightType.Point, false);
            Light(g, "Checkout lane light", new Vector3(-3.5f, 2.6f, 4.9f), warm, 1.5f, 7, LightType.Point, false);
            Light(g, "Fitting booth bulb", new Vector3(14.2f, 2.4f, 16.4f), warm, 1.0f, 4.5f, LightType.Point, false);
            Light(g, "Stockroom fluorescent (dim)", new Vector3(-9, 3.0f, 22), led, 1.1f, 8, LightType.Point, false);
            Light(g, "Stockroom fluorescent (dim)", new Vector3(-3, 3.0f, 25.5f), led, .9f, 8, LightType.Point, false);
            Light(g, "Loading door emergency light", new Vector3(-1, 2.6f, 27.4f), new Color(1f, .18f, .12f), .9f, 5, LightType.Point, false);
            Light(g, "Security monitor glow", new Vector3(11.2f, 1.3f, 26.8f), new Color(.45f, .65f, 1f), 1.1f, 5, LightType.Point, false);
            Light(g, "Loading dock lamp (cold)", new Vector3(-1, 3.0f, 28.6f), new Color(.65f, .78f, 1f), 1.5f, 9, LightType.Point, false);
            Light(g, "Shutter flood (cold)", new Vector3(3, 3.9f, 28.7f), new Color(.65f, .78f, 1f), 1.2f, 9, LightType.Point, false);
        }

        public static Vector3 Local(float x, float z, float y = 0) => Origin + Quaternion.Euler(0, Yaw, 0) * new Vector3(x, y, z);
    }
}
#endif
