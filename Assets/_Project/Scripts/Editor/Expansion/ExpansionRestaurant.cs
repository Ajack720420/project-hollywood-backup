#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using ProjectHollywood.Audio;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using UnityEditor;
using UnityEngine;
using static ProjectHollywood.Editor.Expansion.ExpansionKit;

namespace ProjectHollywood.Editor.Expansion
{
    // Combover Burger (restaurant pack revision 0.17) as a walkable fast-food restaurant.
    // Room frame: front glazing at local z=0, kitchen strip local z -16..-12, x -9..9 (18 x 16 m).
    // World: front faces the commercial spur (west), kitchen backs onto the rear yard and service court.
    public static class ExpansionRestaurant
    {
        public const string RootName = "11 Combover Burger — fast-food restaurant";
        public static readonly Vector3 Origin = new Vector3(61, .03f, 23);
        public const float Yaw = -90;
        public static readonly List<string> Log = new List<string>();
        const string Prefabs = "Assets/DetroitRetailInteriors2026/Prefabs/";

        public static Transform Build(Transform gameplay)
        {
            var root = new GameObject(RootName).transform;
            root.SetPositionAndRotation(Origin, Quaternion.Euler(0, Yaw, 0));
            root.gameObject.AddComponent<IndoorShelter>();
            var room = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/DetroitRestaurants2026/Examples/Combover_Burger.prefab"), root);
            PrefabUtility.UnpackPrefabInstance(room, PrefabUnpackMode.OutermostRoot, InteractionMode.AutomatedAction);
            room.name = "Combover_Burger (restaurant pack 0.17 furnished room)";
            var r = room.transform;
            foreach (var t in r.GetComponentsInChildren<Transform>(true)) t.gameObject.isStatic = true;
            Physics.SyncTransforms();

            // Service counter: pulled 0.85 m forward and shortened to three modules so staff can pass at both
            // ends and reach the kitchen doorway behind it (the furnished layout leaves only 0.43 m).
            UnityEngine.Object.DestroyImmediate(Node(r, "RI_Fast_0042_Fast_Counter").gameObject);
            foreach (var name in new[] { "RI_Fast_0043_Fast_Counter", "RI_Fast_0044_Fast_Counter", "RI_Fast_0045_Fast_Counter" })
                Node(r, name).localPosition += new Vector3(0, 0, .85f);
            // West dining column moved 0.3 m toward the windows: 1.0 m aisles between table columns.
            foreach (Transform t in r.Cast<Transform>().ToArray())
                if (t.name.StartsWith("RI_Fast_00") && Mathf.Abs(t.localPosition.x + 6.5f) < .35f && t.localPosition.z > -8.5f && t.localPosition.z < -2.9f)
                    t.localPosition += new Vector3(-.3f, 0, 0);

            var wallRenderer = Node(r, "RI_Fast_0012_Fast_Wall").GetComponentInChildren<Renderer>();
            var wallMat = wallRenderer.sharedMaterial;
            var lining = Node(r, "Fast_Kitchen_Sanitary_Lining");
            var liningMat = lining.GetComponentInChildren<Renderer>().sharedMaterial;
            RearServiceDoor(root, r, gameplay, wallMat, lining, liningMat);
            FrontDoors(root, r, gameplay);
            Shell(root, r, wallMat);
            Fittings(root, gameplay);
            Log.Add($"Combover Burger placed at {Origin} facing west; counter opened at both ends; rear service door; front double doors");
            return root;
        }

        static Transform Node(Transform room, string name) => room.Find(name) ?? throw new InvalidOperationException("Combover node missing: " + name);

        static void RearServiceDoor(Transform root, Transform room, Transform gameplay, Material wallMat, Transform lining, Material liningMat)
        {
            UnityEngine.Object.DestroyImmediate(Node(room, "RI_Fast_0012_Fast_Wall").gameObject); // back wall bay x -5..-3
            var g = Group(root, "Rear service door opening");
            const float z = -15.9f, thick = .24f, open0 = -4.7f, open1 = -3.3f, head = 2.25f;
            Block(g, "Service door jamb wall (left)", new Vector3((-5f + open0) * .5f, 1.5f, z), new Vector3(open0 + 5f, 3, thick), wallMat, true, 2);
            Block(g, "Service door jamb wall (right)", new Vector3((open1 - 3f) * .5f, 1.5f, z), new Vector3(-3f - open1, 3, thick), wallMat, true, 2);
            Block(g, "Service door header wall", new Vector3(-4f, (head + 3) * .5f, z), new Vector3(open1 - open0, 3 - head, thick), wallMat, true, 2);
            // The full-width kitchen lining is split around the new opening.
            foreach (var rr in lining.GetComponentsInChildren<Renderer>()) rr.enabled = false;
            Block(g, "Kitchen sanitary lining (west)", new Vector3((-8.75f + open0) * .5f, 1.5f, -15.72f), new Vector3(open0 + 8.75f, 3, .06f), liningMat, false, 1);
            Block(g, "Kitchen sanitary lining (east)", new Vector3((open1 + 8.75f) * .5f, 1.5f, -15.72f), new Vector3(8.75f - open1, 3, .06f), liningMat, false, 1);
            Block(g, "Kitchen sanitary lining (over door)", new Vector3(-4f, (head + 3) * .5f, -15.72f), new Vector3(open1 - open0, 3 - head, .06f), liningMat, false, 1);
            // The pack's staff door scaled across to a 1.2 m commercial leaf so bots (0.42 m radius) fit through.
            var frame = Prefab(Prefabs + "DRI_Staff_Door_Frame.prefab", g, new Vector3(-4f, 0, z), 0, new Vector3(1.3f, 1.04f, 1));
            var leaf = Prefab(Prefabs + "DRI_Staff_Steel_Door_Leaf.prefab", root, Vector3.zero, 0, new Vector3(1.25f, 1.04f, 1));
            var hinge = root.TransformPoint(new Vector3(-4.62f, 0, z));
            leaf.transform.SetPositionAndRotation(hinge, root.rotation);
            var door = Door(gameplay, "Combover rear service door", hinge, root.rotation, leaf, new Vector3(.6f, 1.09f, 0), new Vector3(1.2f, 2.18f, .08f), 90);
            Light(root, "Rear service door lamp (warm)", new Vector3(-4f, 2.65f, -16.6f), new Color(1f, .62f, .32f), 1.4f, 7, LightType.Point, false);
            Block(root, "Rear door lamp housing", new Vector3(-4f, 2.55f, -16.2f), new Vector3(.25f, .3f, .2f), Lib("Metal_BlackPaint_V0"), false, 1);
        }

        // The furnished room's front entry is an open 2 m doorway under the entry header; hang a pair of the
        // retail pack's glass shop doors in it (each leaf scaled across to half the measured opening).
        static void FrontDoors(Transform root, Transform room, Transform gameplay)
        {
            Physics.SyncTransforms();
            float left = -3.2f, right = 1.2f;
            var start = root.TransformPoint(new Vector3(-3.3f, 1.0f, -.12f)); var dir = root.TransformDirection(Vector3.right);
            float x = -3.3f; bool inside = false; float first = 0, last = 0;
            for (; x <= 1.3f; x += .02f)
            {
                var p = root.TransformPoint(new Vector3(x, 1.0f, -.12f));
                bool blocked = Physics.CheckBox(p, new Vector3(.009f, .4f, .25f), root.rotation, ~0, QueryTriggerInteraction.Ignore);
                if (!blocked && !inside) { inside = true; first = x; }
                if (!blocked) last = x;
                if (blocked && inside && x - first > .5f) break;
            }
            if (inside && last - first > 1.4f) { left = first; right = last; }
            else { left = -2.0f; right = 0f; }
            float width = right - left, leafWidth = width * .5f - .01f;
            float scale = leafWidth / 1.18f;
            var g = Group(gameplay, "Combover front double doors");
            for (int side = 0; side < 2; side++)
            {
                float hingeX = side == 0 ? left + .01f : right - .01f;
                var rot = root.rotation * Quaternion.Euler(0, side == 0 ? 0 : 180, 0);
                var hinge = root.TransformPoint(new Vector3(hingeX, 0, -.12f));
                var leaf = Prefab(Prefabs + "DRI_Shop_Glass_Door_Leaf.prefab", root, Vector3.zero, 0, new Vector3(scale, 1, 1));
                leaf.transform.SetPositionAndRotation(hinge, rot);
                Door(g, side == 0 ? "Combover front door (left leaf)" : "Combover front door (right leaf)", hinge, rot, leaf,
                    new Vector3(leafWidth * .5f, 1.15f, .03f), new Vector3(leafWidth, 2.3f, .1f), side == 0 ? -90 : 90);
            }
            Log.Add($"Combover front opening measured {width:F2} m (local x {left:F2}..{right:F2})");
        }

        // Brick-clad shell, flat roof and parapet, fascia sign and entry canopy around the actual openings.
        static void Shell(Transform root, Transform room, Material wallMat)
        {
            var g = Group(root, "Exterior shell, roof and signage");
            var brick = Lib("Brick_DetroitRed_V1"); var cap = Lib("Concrete_Aged_V0"); var membrane = Mat("Expansion_RoofMembrane", new Color(.11f, .11f, .12f), .15f);
            var red = Mat("Expansion_ComboverRed", new Color(.52f, .07f, .05f), .35f); var steel = Lib("Metal_BlackPaint_V0");
            Block(g, "Roof deck", new Vector3(0, 3.25f, -8f), new Vector3(18.6f, .2f, 16.6f), membrane, true, 4);
            // Solid north (local +x) and rear walls get a brick skin; the glazed front and south keep their modules.
            Block(g, "Brick skin (north wall)", new Vector3(9.09f, 1.6f, -8f), new Vector3(.14f, 3.3f, 16.3f), brick, true, 2);
            Block(g, "Brick skin (rear wall west)", new Vector3((-9.16f - 4.77f) * .5f, 1.6f, -16.09f), new Vector3(4.39f, 3.3f, .14f), brick, true, 2);
            Block(g, "Brick skin (rear wall east)", new Vector3((-3.23f + 9.16f) * .5f, 1.6f, -16.09f), new Vector3(12.39f, 3.3f, .14f), brick, true, 2);
            Block(g, "Brick skin (over service door)", new Vector3(-4f, 2.78f, -16.09f), new Vector3(1.54f, 1.04f, .14f), brick, true, 2);
            // Parapet and coping.
            Block(g, "Parapet (front fascia)", new Vector3(0, 3.65f, .1f), new Vector3(18.6f, 1.1f, .26f), red, true, 2);
            Block(g, "Parapet (rear)", new Vector3(0, 3.65f, -16.18f), new Vector3(18.6f, 1.1f, .26f), brick, true, 2);
            Block(g, "Parapet (north)", new Vector3(9.18f, 3.65f, -8f), new Vector3(.26f, 1.1f, 16.6f), brick, true, 2);
            Block(g, "Parapet (south)", new Vector3(-9.18f, 3.65f, -8f), new Vector3(.26f, 1.1f, 16.6f), brick, true, 2);
            foreach (var (c, s) in new[] { (new Vector3(0, 4.24f, .1f), new Vector3(18.8f, .08f, .36f)), (new Vector3(0, 4.24f, -16.18f), new Vector3(18.8f, .08f, .36f)),
                (new Vector3(9.18f, 4.24f, -8f), new Vector3(.36f, .08f, 16.8f)), (new Vector3(-9.18f, 4.24f, -8f), new Vector3(.36f, .08f, 16.8f)) })
                Block(g, "Parapet coping", c, s, cap, false, 1);
            // Entry canopy and the restaurant's own business-name sign, enlarged on the fascia.
            Block(g, "Entry canopy", new Vector3(-1f, 3.02f, .95f), new Vector3(4.6f, .14f, 1.7f), steel, true, 1);
            Light(g, "Entry canopy downlight", new Vector3(-1f, 2.85f, 1.1f), new Color(1f, .78f, .5f), 1.3f, 6, LightType.Spot, false, 100, new Vector3(90, 0, 0));
            var nameNode = room.Find("Fast_Business_Name");
            if (nameNode)
            {
                var sign = UnityEngine.Object.Instantiate(nameNode.gameObject, g); sign.name = "COMBOVER BURGER fascia sign";
                foreach (var c in sign.GetComponentsInChildren<Collider>()) UnityEngine.Object.DestroyImmediate(c);
                var b = RenderBounds(nameNode.gameObject);
                var local = root.InverseTransformPoint(b.center);
                sign.transform.localScale = nameNode.localScale * 2.4f;
                sign.transform.localPosition += new Vector3(-1 - local.x * 2.4f, 3.62f - local.y * 2.4f, .25f - local.z * 2.4f);
                var glow = Mat("Expansion_ComboverSignGlow", new Color(1f, .86f, .7f), .4f, new Color(1.6f, .35f, .18f));
                foreach (var rr in sign.GetComponentsInChildren<Renderer>()) rr.sharedMaterials = rr.sharedMaterials.Select(_ => glow).ToArray();
            }
            Light(g, "Fascia sign wash", new Vector3(-1f, 3.6f, 1.6f), new Color(1f, .45f, .3f), 1.2f, 5, LightType.Point, false);
        }

        static void Fittings(Transform root, Transform gameplay)
        {
            var lights = Group(root, "Night practical lights — restaurant");
            var fluorescent = new Color(.78f, .88f, 1f); var warm = new Color(1f, .82f, .58f);
            Light(lights, "Dining fluorescent (dim)", new Vector3(4.5f, 2.85f, -5.5f), fluorescent, 1.8f, 8.5f, LightType.Point, true);
            Light(lights, "Dining fluorescent (failing)", new Vector3(-5.2f, 2.85f, -5.5f), fluorescent, .9f, 7f, LightType.Point, false);
            Light(lights, "Menu board glow", new Vector3(0, 2.4f, -10.9f), warm, 1.4f, 5.5f, LightType.Point, false);
            Light(lights, "Kitchen hood light", new Vector3(.4f, 2.1f, -14.6f), fluorescent, 1.8f, 6.5f, LightType.Point, false);
            Light(lights, "Kitchen prep light", new Vector3(-5f, 2.7f, -14f), fluorescent, 1.3f, 6f, LightType.Point, false);
            // One kitchen hiding spot: the stainless dry-storage cabinet beside the rear door.
            var spots = Group(gameplay, "Restaurant hiding spot");
            var world = root.TransformPoint(new Vector3(-6.15f, 0, -15.36f));
            var spot = Hide(spots, "Combover dry-storage cabinet", world, root.eulerAngles.y, new Vector3(0, .1f, 1.2f), new Vector3(0, .1f, 0),
                new Vector3(0, 1.05f, .25f), new Vector3(1.4f, 2.1f, 1.2f));
            var steel = Mat("Expansion_Stainless", new Color(.62f, .64f, .66f), .7f, null, .85f); var dark = Lib("Metal_BlackPaint_V0");
            var t = spot.transform;
            Block(t, "Cabinet body", new Vector3(0, 1.05f, 0), new Vector3(1.3f, 2.1f, .62f), steel, true, 1).isStatic = false;
            for (int s = -1; s <= 1; s += 2)
            {
                Block(t, "Cabinet door", new Vector3(s * .32f, 1.07f, .318f), new Vector3(.62f, 1.96f, .02f), steel, false, 1).isStatic = false;
                Block(t, "Cabinet handle", new Vector3(s * .06f, 1.1f, .345f), new Vector3(.025f, .32f, .03f), dark, false, 1).isStatic = false;
            }
            Block(t, "Cabinet louvre", new Vector3(0, 1.85f, .33f), new Vector3(1.0f, .12f, .01f), dark, false, 1).isStatic = false;
            var supplies = Group(gameplay, "Restaurant supplies");
            ProjectSetup.CreateSceneItemPickup("Combover_Kitchen_Medkit", PickupItemType.Medkit, root.TransformPoint(new Vector3(5.6f, .7f, -13.8f))).transform.SetParent(supplies, true);
            ProjectSetup.CreateSceneItemPickup("Combover_Alley_Oil", PickupItemType.BabyOil, new Vector3(72, .7f, 12f)).transform.SetParent(supplies, true);
            // Shop-only items on the cook line: the spatula off the griddle, a jug of fryer oil beside it.
            ProjectSetup.CreateSceneItemPickup("Combover_Griddle_Spatula", PickupItemType.Spatula, root.TransformPoint(new Vector3(1.0f, .7f, -14.3f))).transform.SetParent(supplies, true);
            ProjectSetup.CreateSceneItemPickup("Combover_Fryer_CookingOil", PickupItemType.CookingOil, root.TransformPoint(new Vector3(-0.9f, .7f, -14.3f))).transform.SetParent(supplies, true);
            Log.Add("Combover Burger: shop items — spatula at the griddle, cooking oil at the fryer");
            Station(supplies, "Combover deep fryer (hunter oil refill)", root.TransformPoint(new Vector3(-0.3f, 0, -14.9f)), root.eulerAngles.y, HunterStation.DeepFryer);
            Log.Add("Combover Burger: hunter station — deep fryer refills his oil gun");
        }

        public static Vector3 Local(float x, float z, float y = 0) => Origin + Quaternion.Euler(0, Yaw, 0) * new Vector3(x, y, z);
    }
}
#endif
