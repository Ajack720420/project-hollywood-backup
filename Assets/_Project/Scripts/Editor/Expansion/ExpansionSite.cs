#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using static ProjectHollywood.Editor.Expansion.ExpansionKit;
using static ProjectHollywood.Editor.Expansion.ExpansionLayout;

namespace ProjectHollywood.Editor.Expansion
{
    // Ground, woodland, perimeter fence, streets/court paving and exterior lighting for the expansion.
    public static class ExpansionSite
    {
        public const string PerimeterRoot = "05 Woodland buffer and security perimeter";
        const float Datum = -.035f;
        const float Spacing = 2, MinX = -130, MaxX = 170, MinZ = -130, MaxZ = 200;
        public static readonly List<string> Log = new List<string>();

        static Mesh _oldGround; static Vector3[] _oldVertices;

        // ---------- Ground ----------

        static float OldHeight(float x, float z)
        {
            // The original woodland ground: 121 x 121 vertices, 2 m spacing, +/-120 m (DetroitWildernessBuilder).
            if (Mathf.Abs(x) <= 120 && Mathf.Abs(z) <= 120)
            {
                float gx = (x + 120) / 2, gz = (z + 120) / 2;
                int x0 = Mathf.Clamp(Mathf.FloorToInt(gx), 0, 119), z0 = Mathf.Clamp(Mathf.FloorToInt(gz), 0, 119);
                float u = gx - x0, v = gz - z0;
                float a = _oldVertices[z0 * 121 + x0].y, b = _oldVertices[z0 * 121 + x0 + 1].y, c = _oldVertices[(z0 + 1) * 121 + x0].y, d = _oldVertices[(z0 + 1) * 121 + x0 + 1].y;
                return u + v <= 1 ? a + (b - a) * u + (c - a) * v : d + (c - d) * (1 - u) + (b - d) * (1 - v);
            }
            return FarHill(x, z, Mathf.Max(Mathf.Abs(x), Mathf.Abs(z)) - 72);
        }

        static float FarHill(float x, float z, float outside)
        {
            float n = Mathf.PerlinNoise(x * .038f + 17, z * .038f + 41);
            return Datum + Mathf.SmoothStep(0, 1, (outside - 4) / 20) * (2 + n * 7);
        }

        static bool InOldSquare(float x, float z) => Mathf.Abs(x) < 72 && Mathf.Abs(z) < 72;

        public static float NewHeight(float x, float z)
        {
            var p = new Vector2(x, z);
            float h;
            float signed = SignedPerimeterDistance(p);
            if (InOldSquare(x, z)) h = signed > 0 ? Mathf.Max(OldHeight(x, z), FarHill(x, z, signed)) : OldHeight(x, z);
            else h = signed <= 0 ? Datum : FarHill(x, z, signed);
            float w = 0;
            foreach (var r in FlatZones()) w = Mathf.Max(w, 1 - Mathf.SmoothStep(0, 1, RectDistance(r, p) / 5f));
            return Mathf.Lerp(h, Datum, w);
        }

        static float TrailDistance(float x, float z)
        {
            var q = new Vector2(Mathf.Abs(x) - 52, Mathf.Abs(z) - 52);
            float rounded = new Vector2(Mathf.Max(q.x, 0), Mathf.Max(q.y, 0)).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0) - 6;
            float ring = Mathf.Abs(rounded + Mathf.Sin(x * .16f + z * .13f) * .7f);
            float spoke = Mathf.Min(Mathf.Abs(x), Mathf.Abs(z));
            return Mathf.Min(ring, spoke);
        }

        // Rebuilds the woodland ground as a new mesh asset. Cells under the mansion's own floors are removed
        // so the basement stairwell is not capped by terrain.
        public static void Ground(Transform mansionRoot)
        {
            var groundGo = GameObject.Find(PerimeterRoot + "/Rolling forest ground with dirt loop") ?? throw new InvalidOperationException("Woodland ground missing");
            var filter = groundGo.GetComponent<MeshFilter>();
            // First pass caches the original woodland heights; the second pass (after the mansion) reuses them.
            if (_oldVertices == null || filter.sharedMesh.vertexCount == 121 * 121) { _oldGround = filter.sharedMesh; _oldVertices = _oldGround.vertices; }
            if (_oldVertices.Length != 121 * 121) throw new InvalidOperationException("Unexpected woodland ground layout " + _oldVertices.Length);

            var mansionFloors = mansionRoot ? mansionRoot.GetComponentsInChildren<Collider>().Where(c => c.name.Contains("Floor") || c.name.Contains("Stairs")).ToArray() : new Collider[0];
            Physics.SyncTransforms();
            int nx = Mathf.RoundToInt((MaxX - MinX) / Spacing), nz = Mathf.RoundToInt((MaxZ - MinZ) / Spacing);
            var vertices = new Vector3[(nx + 1) * (nz + 1)]; var uv = new Vector2[vertices.Length];
            for (int z = 0; z <= nz; z++) for (int x = 0; x <= nx; x++)
            {
                float px = MinX + x * Spacing, pz = MinZ + z * Spacing;
                vertices[z * (nx + 1) + x] = new Vector3(px, NewHeight(px, pz), pz); uv[z * (nx + 1) + x] = new Vector2(px / 4, pz / 4);
            }
            var green = new List<int>(); var dirt = new List<int>(); int holes = 0;
            for (int z = 0; z < nz; z++) for (int x = 0; x < nx; x++)
            {
                float cx = MinX + (x + .5f) * Spacing, cz = MinZ + (z + .5f) * Spacing;
                if (Mathf.Abs(cx) < 49 && Mathf.Abs(cz) < 49) continue; // the neighborhood keeps its own ground slab
                if (MansionFootprint.Contains(new Vector2(cx, cz)) && UnderMansionFloor(cx, cz, mansionFloors)) { holes++; continue; }
                float r = Mathf.Max(Mathf.Abs(cx), Mathf.Abs(cz));
                bool paved = FlatZones().Any(f => f.Contains(new Vector2(cx, cz)));
                var list = !paved && InOldSquare(cx, cz) && r < 71 && TrailDistance(cx, cz) < 1.8f ? dirt : green;
                int a = z * (nx + 1) + x, b = a + 1, c = a + nx + 1, d = c + 1;
                list.AddRange(new[] { a, c, b, b, c, d });
            }
            var mesh = new Mesh { name = "WoodlandGround_Expanded", indexFormat = IndexFormat.UInt32, vertices = vertices, uv = uv, subMeshCount = 2 };
            mesh.SetTriangles(green, 0); mesh.SetTriangles(dirt, 1); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            string path = Root + "/Meshes/WoodlandGround_Expanded.asset";
            var saved = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (saved) { EditorUtility.CopySerialized(mesh, saved); UnityEngine.Object.DestroyImmediate(mesh); EditorUtility.SetDirty(saved); }
            else { AssetDatabase.CreateAsset(mesh, path); saved = mesh; }
            filter.sharedMesh = saved; groundGo.GetComponent<MeshCollider>().sharedMesh = saved;
            Log.Add($"Ground: {vertices.Length} vertices, {(green.Count + dirt.Count) / 6} cells, {holes} cells opened under mansion floors");
        }

        // Only cells completely under the mansion's own floors/stairs are opened; partly covered cells keep
        // ground so thresholds and doorsteps around the facade stay continuous.
        static bool UnderMansionFloor(float cx, float cz, Collider[] floors)
        {
            foreach (var offset in new[] { Vector2.zero, new Vector2(-1f, -1f), new Vector2(1f, 1f), new Vector2(-1f, 1f), new Vector2(1f, -1f) })
            {
                var ray = new Ray(new Vector3(cx + offset.x, 1.2f, cz + offset.y), Vector3.down);
                if (!floors.Any(c => c.Raycast(ray, out _, 12f))) return false;
            }
            return true;
        }

        // ---------- Woodland ----------

        public static void Woodland()
        {
            var root = GameObject.Find(PerimeterRoot).transform;
            int removed = 0, moved = 0;
            var clear = ClearZones().ToArray();
            foreach (var groupName in new[] { "Playable woods — trunk collision and cover", "Distant woodland beyond the fence", "Forest floor — batched grass without collision" })
            {
                var group = root.Find(groupName); if (!group) throw new InvalidOperationException("Missing woodland group " + groupName);
                foreach (Transform t in group.Cast<Transform>().ToArray())
                {
                    bool grass = groupName.StartsWith("Forest floor");
                    var bounds = RenderBounds(t.gameObject);
                    // Batched grass meshes are authored in world space, so use their bounds rather than the pivot.
                    var p = grass ? new Vector2(bounds.center.x, bounds.center.z) : new Vector2(t.position.x, t.position.z);
                    float radius = grass ? 0 : Mathf.Min(2.5f, Mathf.Max(bounds.extents.x, bounds.extents.z) * .35f);
                    var footprint = Rect.MinMaxRect(bounds.min.x, bounds.min.z, bounds.max.x, bounds.max.z);
                    bool inClear = grass ? FlatZones().Any(r => r.Overlaps(footprint)) : clear.Any(r => Grow(r, radius).Contains(p));
                    bool distantNowInside = groupName.StartsWith("Distant") && InsidePerimeter(p, -2);
                    bool onNewFence = !InOldSquare(p.x, p.y) && DistanceToPerimeter(p) < 2.2f + radius;
                    if (distantNowInside || inClear || onNewFence) { UnityEngine.Object.DestroyImmediate(t.gameObject); removed++; continue; }
                    float delta = NewHeight(p.x, p.y) - OldHeight(p.x, p.y);
                    if (Mathf.Abs(delta) > .005f) { t.position += Vector3.up * delta; moved++; }
                }
            }
            // Trail posts that would stand in the new forecourt/spur paving.
            foreach (Transform t in root.Cast<Transform>().ToArray())
                if ((t.name == "Trail waymarker" || t.name == "Trail blaze") && clear.Any(r => r.Contains(new Vector2(t.position.x, t.position.z))))
                { UnityEngine.Object.DestroyImmediate(t.gameObject); removed++; }
            Log.Add($"Woodland: {removed} trees/shrubs/rocks/grass batches removed from new paving and building parcels; {moved} re-grounded");
        }

        // ---------- Perimeter ----------

        public static void Perimeter()
        {
            var fenceRoot = GameObject.Find(PerimeterRoot + "/Security fence — continuous collision")?.transform ?? throw new InvalidOperationException("Fence missing");
            var south = fenceRoot.Find("Fence side 0");
            var southBays = south.GetComponentsInChildren<Transform>().Where(t => t.name == "Chain link bay").ToArray();
            if (southBays.Length == 0) throw new InvalidOperationException("Original chain-link bays missing");
            var bay = southBays.OrderBy(t => t.position.y).First().gameObject;
            var post = south.GetComponentsInChildren<Transform>().First(t => t.name == "Tall steel post").gameObject;
            var plinth = south.GetComponentsInChildren<Transform>().First(t => t.name == "Concrete plinth").gameObject;
            var steel = post.GetComponent<Renderer>().sharedMaterial; var cement = plinth.GetComponent<Renderer>().sharedMaterial;
            var yellow = fenceRoot.Find("Fence side 3").GetComponentsInChildren<Transform>().First(t => t.name == "Locked access warning plate").GetComponent<Renderer>().sharedMaterial;
            float bayBase = bay.transform.position.y; // lowest tier of the retained south run (whose run rotation is identity)
            // The original east (side 1) and north (side 2) runs would cut through the expansion.
            foreach (var name in new[] { "Fence side 1", "Fence side 2" })
            {
                var side = fenceRoot.Find(name); if (side) UnityEngine.Object.DestroyImmediate(side.gameObject);
            }
            int index = 0;
            foreach (var (a2, b2, gate) in NewFence)
            {
                Vector3 a = new Vector3(a2.x, 0, a2.y), b = new Vector3(b2.x, 0, b2.y);
                var edge = Group(fenceRoot, "Fence expansion run " + (index++));
                var direction = (b - a).normalized; var inward = Vector3.Cross(direction, Vector3.up);
                var rotation = Quaternion.LookRotation(inward);
                float length = (b - a).magnitude;
                var boundary = Group(edge, "Solid continuous boundary"); boundary.position = (a + b) * .5f + Vector3.up * 3.05f; boundary.rotation = rotation;
                boundary.gameObject.AddComponent<BoxCollider>().size = new Vector3(length + .4f, 6.8f, .3f);
                var footing = Block(edge, "Concrete plinth", Vector3.zero, new Vector3(length + .3f, .34f, .45f), cement, false, 2);
                footing.transform.SetPositionAndRotation((a + b) * .5f + Vector3.up * .12f, rotation);
                int bays = Mathf.CeilToInt(length / 3 - .01f);
                for (int i = 0; i < bays; i++)
                {
                    float along = Mathf.Min(i * 3 + 1.5f, length - 1.5f);
                    Vector3 center = a + direction * along;
                    float ground = NewHeight(center.x, center.z);
                    for (int tier = 0; tier < 3; tier++)
                    {
                        var copy = UnityEngine.Object.Instantiate(bay, edge); copy.name = "Chain link bay";
                        copy.transform.SetPositionAndRotation(center + Vector3.up * (bayBase + tier * 1.83f + ground - Datum), rotation * bay.transform.rotation);
                    }
                    Vector3 p = a + direction * (i * 3);
                    var pole = Block(edge, "Tall steel post", Vector3.zero, new Vector3(.12f, 6.15f, .12f), steel, false, 1);
                    pole.transform.SetPositionAndRotation(p + Vector3.up * 3.03f, rotation);
                    Beam(edge, "Anti-climb angled arm", p + Vector3.up * 6.05f, p + Vector3.up * 6.6f + inward * .55f, .055f, steel);
                }
                if (index == NewFence.Length || (NewFence[index].a - b2).sqrMagnitude > 0.01f)
                {
                    var end = Block(edge, "Tall steel post", Vector3.zero, new Vector3(.12f, 6.15f, .12f), steel, false, 1);
                    end.transform.SetPositionAndRotation(b + Vector3.up * 3.03f, rotation);
                }
                for (int strand = 0; strand < 3; strand++)
                {
                    Vector3 offset = Vector3.up * (6.15f + strand * .2f) + inward * (.1f + strand * .2f);
                    Beam(edge, "Top security wire", a + offset, b + offset, .018f, steel);
                }
                if (gate)
                {
                    var center = (a + b) * .5f;
                    // Same paired frames as the original road-end gates; ReceiptWorldPresenter.FindGates pairs them.
                    for (int s = -1; s <= 1; s += 2) Beam(edge, "Locked gate frame", center + direction * (s * 4.5f), center + direction * (s * 4.5f) + Vector3.up * 5.8f, .2f, steel);
                    Beam(edge, "Gate cross beam", center - direction * 4.5f + Vector3.up * 5.8f, center + direction * 4.5f + Vector3.up * 5.8f, .2f, steel);
                    var sign = Block(edge, "Locked access warning plate", Vector3.zero, new Vector3(2, .65f, .06f), yellow, false, 1);
                    sign.transform.SetPositionAndRotation(center + Vector3.up * 2.1f + inward * .15f, rotation);
                }
            }
            Log.Add($"Perimeter: removed original east/north runs; built {NewFence.Length} new runs, east gate centred at (110, 0)");
        }

        static void Beam(Transform root, string name, Vector3 a, Vector3 b, float thickness, Material mat)
        {
            var go = Block(root, name, Vector3.zero, new Vector3(thickness, (b - a).magnitude, thickness), mat, false, 1);
            go.transform.SetPositionAndRotation((a + b) * .5f, Quaternion.FromToRotation(Vector3.up, (b - a).normalized));
        }

        // ---------- Streets, court and paths ----------

        public static Transform Paving(Transform root)
        {
            var g = Group(root, "Streets, car park, service court and paths");
            var asphalt = Lib("Asphalt_Street_V0"); var drive = Lib("Asphalt_Drive_V1"); var concrete = Lib("Concrete_Aged_V1");
            var oily = Lib("Concrete_Oily_V0"); var paver = Lib("Limestone_Gray_V0"); var path = Lib("Concrete_Cracked_V1");
            var paint = Mat("Expansion_RoadPaint", new Color(.82f, .80f, .70f), .2f); var yellowPaint = Mat("Expansion_CurbYellow", new Color(.75f, .58f, .12f), .2f);
            Slab(g, "Street extension to the commercial spur", StreetExtension, -.005f, asphalt, 4);
            Slab(g, "Commercial spur road", SpurRoad, -.004f, asphalt, 4);
            Slab(g, "North alley link", NorthAlleyLink, -.006f, drive, 4);
            Slab(g, "South alley link", SouthAlleyLink, -.006f, drive, 4);
            Slab(g, "Shop sidewalk", ShopSidewalk, .012f, concrete, 2);
            Slab(g, "Car park", Parking, -.003f, drive, 4);
            Slab(g, "Restaurant side alley", RestaurantAlley, .008f, path, 2);
            Slab(g, "Restaurant rear yard", R(79, 14, 89, 32), .004f, oily, 3);
            Slab(g, "Shared loading and service court", ServiceCourt, .002f, oily, 3);
            Slab(g, "South service lane", SouthLane, -.003f, drive, 4);
            Slab(g, "North service lane", NorthLane, -.003f, drive, 4);
            Slab(g, "Garden link to the mansion grounds", GardenLink, .006f, path, 2);
            Slab(g, "Mansion forecourt", MansionForecourt, .016f, paver, 3);
            Slab(g, "Mansion east garden walk", R(46, 44, 50, 136), .01f, path, 2);
            Slab(g, "Mansion rear walk", R(-40, 133, 50, 137), .01f, path, 2);
            Slab(g, "Mansion west garden walk", R(-40, 56, -36, 137), .01f, path, 2);
            Slab(g, "Store front walk", R(58, -48, 61, -12), .012f, concrete, 2);
            // Car-park stalls and lane markings.
            for (int i = 0; i < 7; i++) Block(g, "Parking stall line", new Vector3(64 + i * 3.2f, .004f, 4.5f), new Vector3(.12f, .01f, 5), paint, false);
            for (int i = 0; i < 7; i++) Block(g, "Parking stall line", new Vector3(64 + i * 3.2f, .004f, -6.5f), new Vector3(.12f, .01f, 5), paint, false);
            for (float z = -44; z <= 40; z += 7) Block(g, "Spur centre line", new Vector3(54, .002f, z), new Vector3(.12f, .01f, 3), paint, false);
            Block(g, "Loading zone hatch", new Vector3(95, .006f, -34), new Vector3(10, .01f, .2f), yellowPaint, false);
            Block(g, "Loading zone hatch", new Vector3(95, .006f, -22), new Vector3(10, .01f, .2f), yellowPaint, false);
            return g;
        }

        static void Slab(Transform parent, string name, Rect r, float top, Material m, float uv)
        {
            var go = Block(parent, name, new Vector3(r.center.x, top - .05f, r.center.y), new Vector3(r.width, .1f, r.height), m, true, uv);
            go.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        }

        // ---------- Lamps and outdoor dressing ----------

        public static void Lamps(Transform root)
        {
            var g = Group(root, "Exterior lamps — sodium and cold LED");
            var template = GameObject.Find("01 Street and perimeter").transform.Cast<Transform>().First(t => t.name == "Street lamp").gameObject;
            var points = new (Vector3 p, bool shadow, bool cold)[]
            {
                (new Vector3(59.6f, 0, 36), false, false), (new Vector3(59.6f, 0, 6), true, false), (new Vector3(59.6f, 0, -26), false, false), (new Vector3(49.2f, 0, -46), false, false),
                (new Vector3(107, 0, 26), false, true), (new Vector3(107, 0, -6), true, true), (new Vector3(107, 0, -40), false, true),
                (new Vector3(-24, 0, 45.2f), false, false), (new Vector3(4, 0, 45.2f), false, false), (new Vector3(36, 0, 45.2f), true, false),
                (new Vector3(50.8f, 0, 70), false, true), (new Vector3(50.8f, 0, 104), false, true), (new Vector3(-37, 0, 98), false, true),
            };
            foreach (var (p, shadow, cold) in points)
            {
                var lamp = UnityEngine.Object.Instantiate(template, g); lamp.name = "Street lamp";
                lamp.transform.position = p;
                foreach (var l in lamp.GetComponentsInChildren<Light>(true))
                {
                    l.shadows = shadow ? LightShadows.Soft : LightShadows.None;
                    if (cold) { l.color = new Color(.62f, .74f, 1f); l.intensity *= .65f; }
                }
            }
            Log.Add($"Exterior lamps: {points.Length} ({points.Count(p => p.shadow)} shadowed)");
        }

        public static void Dressing(Transform root)
        {
            var g = Group(root, "Court, car park and lane dressing");
            var cars = GameObject.Find("01 Street and perimeter").transform.Cast<Transform>().Where(t => t.name.StartsWith("DHB_Car_")).ToArray();
            var cart = GameObject.Find("06 Neighborhood character and finish").GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "DHB_Cart_96");
            if (cars.Length == 0) throw new InvalidOperationException("Street cars missing");
            void Car(int i, Vector3 p, float yaw) { var c = UnityEngine.Object.Instantiate(cars[i % cars.Length].gameObject, g); c.name = cars[i % cars.Length].name; c.transform.SetPositionAndRotation(p, Quaternion.Euler(0, yaw, 0)); }
            Car(0, new Vector3(67.2f, 0, 4.6f), 0); Car(1, new Vector3(76.8f, 0, 4.4f), 180); Car(2, new Vector3(70.4f, 0, -6.6f), 0); Car(3, new Vector3(83.2f, 0, -6.4f), 180);
            Car(4, new Vector3(100, 0, 20), 90);
            var green = Lib("Paint_DarkGreen_V0"); var rust = Lib("Metal_Rust_V0"); var wood = Lib("Wood_Weathered_V0"); var galv = Lib("Metal_Galvanized_V0");
            var trailerBody = Mat("Expansion_TrailerWhite", new Color(.62f, .63f, .62f), .25f); var blue = Mat("Expansion_WalDebtBlue", new Color(.08f, .22f, .55f), .35f);
            Dumpster(g, new Vector3(96.5f, 0, 9), 0, green, rust); Dumpster(g, new Vector3(84, 0, 29.6f), 90, green, rust); Dumpster(g, new Vector3(96.5f, 0, -50.5f), 0, rust, rust);
            // Box trailer parked at the loading dock: solid cover with a crawl-free gap behind it.
            var trailer = Group(g, "Parked box trailer at the dock"); trailer.position = new Vector3(100.5f, 0, -28);
            Block(trailer, "Trailer box", new Vector3(0, 2.25f, 0), new Vector3(2.6f, 2.9f, 12.5f), trailerBody, true, 2);
            Block(trailer, "Trailer stripe", new Vector3(-1.31f, 2.2f, 0), new Vector3(.02f, .35f, 12.4f), blue, false, 2);
            Block(trailer, "Trailer stripe", new Vector3(1.31f, 2.2f, 0), new Vector3(.02f, .35f, 12.4f), blue, false, 2);
            Block(trailer, "Trailer chassis", new Vector3(0, .55f, 0), new Vector3(2.2f, .3f, 12.2f), rust, true, 2);
            foreach (float z in new[] { -4.4f, -3.2f }) foreach (int s in new[] { -1, 1 })
                Block(trailer, "Trailer wheel", new Vector3(s * .95f, .5f, z), new Vector3(.35f, 1f, 1f), Lib("Rubber_V0"), true, 1);
            Block(trailer, "Landing gear", new Vector3(0, .55f, 4.5f), new Vector3(1.9f, 1.1f, .2f), galv, true, 1);
            for (int i = 0; i < 4; i++) Pallet(g, new Vector3(93 + (i % 2) * 1.4f, 0, -14 - (i / 2) * 1.3f), wood);
            for (int i = 0; i < 3; i++) Pallet(g, new Vector3(92.5f, 0, 25 + i * 1.3f), wood);
            if (cart) foreach (var p in new[] { new Vector3(86.5f, 0, 26.8f), new Vector3(87.3f, 0, 26.8f), new Vector3(98.8f, 0, -50.5f) })
            { var c = UnityEngine.Object.Instantiate(cart.gameObject, g); c.name = cart.name; c.transform.position = p; }
            // Planters and bollards edge the mansion forecourt without closing it.
            var stone = Lib("Limestone_Light_V0");
            foreach (float x in new[] { -28f, -14f, 0f, 30f })
                Block(g, "Forecourt planter", new Vector3(x, .3f, 45.6f), new Vector3(2.4f, .6f, 1.1f), stone, true, 1);
            foreach (float z in new[] { -45f, -38f, -31f, -24f, -17f })
                Block(g, "Shopfront bollard", new Vector3(59.2f, .5f, z), new Vector3(.22f, 1f, .22f), Lib("Paint_Yellow_V0"), true, 1);
            Log.Add("Dressing: cars, dumpsters, box trailer, pallets, forecourt planters and bollards");
        }

        static void Dumpster(Transform g, Vector3 p, float yaw, Material body, Material trim)
        {
            var t = Group(g, "Commercial dumpster"); t.SetPositionAndRotation(p, Quaternion.Euler(0, yaw, 0));
            Block(t, "Dumpster body", new Vector3(0, .72f, 0), new Vector3(1.9f, 1.3f, 1.2f), body, true, 1);
            Block(t, "Dumpster lid", new Vector3(0, 1.4f, -.05f), new Vector3(1.95f, .06f, 1.3f), trim, false, 1);
            Block(t, "Dumpster skid", new Vector3(0, .05f, 0), new Vector3(1.7f, .1f, 1f), trim, false, 1);
        }

        static void Pallet(Transform g, Vector3 p, Material wood)
        {
            var t = Group(g, "Stacked pallets"); t.position = p;
            int layers = 2 + Mathf.Abs((int)(p.x * 7 + p.z * 3)) % 4;
            Block(t, "Pallet stack", new Vector3(0, layers * .07f, 0), new Vector3(1.2f, layers * .14f, 1f), wood, true, 1);
        }

        // Ground mist strips for the new outdoor areas (same material and height as the street mist).
        public static void Mist(Transform root)
        {
            var template = GameObject.Find("09 Night atmosphere and practical lights")?.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Drifting ground mist — street");
            if (!template) return;
            var g = Group(root, "Drifting ground mist — expansion");
            void Strip(string name, Vector3 c, Vector3 size)
            {
                var m = UnityEngine.Object.Instantiate(template.gameObject, g); m.name = name;
                m.transform.position = new Vector3(c.x, template.position.y, c.z);
                var s = template.lossyScale; var b = template.GetComponent<Renderer>().bounds.size;
                m.transform.localScale = new Vector3(s.x * size.x / Mathf.Max(.01f, b.x), s.y, s.z * size.z / Mathf.Max(.01f, b.z));
            }
            Strip("Drifting ground mist — service court", new Vector3(98.5f, 0, -8), new Vector3(16, 1, 90));
            Strip("Drifting ground mist — mansion forecourt", new Vector3(4, 0, 50), new Vector3(70, 1, 10));
            Strip("Drifting ground mist — mansion east garden", new Vector3(52, 0, 92), new Vector3(16, 1, 90));
        }
    }
}
#endif
