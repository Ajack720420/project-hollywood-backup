#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using DetroitHouseBuilder;
using UnityEditor;
using UnityEngine;
using L = ProjectHollywood.Gameplay.AfterPartyLayout;

namespace ProjectHollywood.Editor.AfterParty
{
    // The After-Party is set in Southern California, so it doesn't read as the Detroit block again: single-storey Spanish
    // and mid-century ranches in pastel stucco under clay-tile roofs (and one white two-storey party villa with a lit
    // pool), palm-lined streets, cypress, gravel-and-succulent front yards, drought-dry lawns, and an LA night sky with a
    // pink-orange city glow. The house kit still builds the houses (and their playable ground floors); this sets their
    // shape and palette and re-dresses everything Midwestern about them.
    public static partial class AfterPartyBuilder
    {
        // Shape per house: four ranches of three kinds, a ranch-sized party villa on two floors, one more ranch.
        static readonly (HouseType type, StoryStyle style, RanchVariant ranch, string label)[] CaliforniaHouses =
        {
            (HouseType.DetroitRanch, StoryStyle.Auto, RanchVariant.ClassicHip, "SpanishRanch"),
            (HouseType.DetroitRanch, StoryStyle.Auto, RanchVariant.SideGable, "MidCenturyRanch"),
            (HouseType.DetroitRanch, StoryStyle.Auto, RanchVariant.NarrowHip, "CasitaRanch"),
            (HouseType.TwoStory, StoryStyle.Foursquare, RanchVariant.Random, "PartyVilla"),
            (HouseType.DetroitRanch, StoryStyle.Auto, RanchVariant.ClassicHip, "HaciendaRanch"),
            (HouseType.DetroitRanch, StoryStyle.Auto, RanchVariant.SideGable, "StuccoRanch"),
        };

        // Stucco tint, door / shutter paint, trim, roof (clay tile unless noted).
        static readonly (Color stucco, string door, string trim, bool clayRoof)[] CaliforniaColours =
        {
            (new Color(.95f, .76f, .74f), "Paint_Turquoise", "Paint_White", true),   // Casa Rosa
            (new Color(.92f, .86f, .72f), "Paint_Yellow", "Wood_StainedDark", false), // mid-century, dark gravel roof
            (new Color(.97f, .95f, .9f), "Paint_Mint", "Wood_StainedDark", true),
            (new Color(.98f, .98f, .96f), "Paint_Black", "Paint_Black", true),        // the party villa
            (new Color(.74f, .84f, .93f), "Paint_White", "Paint_White", true),        // Casa Azul
            (new Color(.98f, .82f, .68f), "Paint_Red", "Wood_StainedDark", true),
        };

        static void CaliforniaSpec(PropertySpec s, int index)
        {
            var (type, style, ranch, _) = CaliforniaHouses[index];
            s.houseType = type; s.style = style; s.ranchVariant = ranch;
            s.roof = RoofChoice.Hip; s.pitch = PitchChoice.P3;
            s.windowAC = false; s.windowAwnings = false; s.porch = PorchChoice.ConcreteStoop;
            s.accent = AccentChoice.None; s.pictureWindow = PictureWindowChoice.W280; s.bedroomWindows = BedWindowChoice.Slider;
            s.vegetation = VegetationDensity.None; s.condition = PropertyCondition.WellMaintained;
            if (index == PartyHouse) s.backyard = BackyardPreset.Minimal;
        }

        static void CaliforniaPalette(MaterialPalette pal, int index)
        {
            var c = CaliforniaColours[index];
            // Every cladding the kit might pick becomes stucco (tinted per house after baking, CaliforniaFinish).
            foreach (var role in new[] { "R_Brick", "R_Siding", "R_Shakes", "R_Stucco", "R_GarageWall", "R_Foundation", "R_Accent", "R_ShedWall" })
                pal.Set(role, "Stucco_White", 0);
            pal.Set("R_Roof", c.clayRoof ? "Terracotta" : "Shingle_Dark", 0);
            pal.Set("R_Trim", c.trim, 0); pal.Set("R_Cornice", c.trim, 0); pal.Set("R_Sill", "Stucco_White", 0);
            pal.Set("R_Gutter", "Paint_White", 0); pal.Set("R_WinFrame", index == 1 ? "Aluminum_Mill" : "Paint_Black", 0);
            pal.Set("R_Door", c.door, 0); pal.Set("R_Shutter", c.door, 0);
            pal.Set("R_GarageDoor", "GarageDoor_White", 0); pal.Set("R_Iron", "Metal_BlackPaint", 0);
            pal.Set("R_PorchFloor", "PorchFloor_Red", 0); pal.Set("R_Mulch", "Mulch_Red", 0);
            pal.Set("R_Walk", "Concrete_New", 0); pal.Set("R_Drive", "Concrete_New", 0);
        }

        static Material stuccoBase, clayTile, dryLawn, gravelYard, palmTrunk, palmFronds, cypressLeaves, stone;

        static void CaliforniaMaterials()
        {
            stuccoBase = library.Get("Stucco_White");
            clayTile = Pbr("ClayTile", "RoofingTiles014B", new Color(.95f, .62f, .45f), .2f);
            var lawnSource = library.Get("Lawn_Worn");
            dryLawn = Mat("DryLawn", new Color(.86f, .78f, .5f), .05f, 0, lawnSource ? lawnSource.GetTexture("_BaseMap") : null);
            gravelYard = Mat("DecomposedGranite", new Color(.95f, .86f, .7f), .08f, 0, gravel.GetTexture("_BaseMap"), gravel.GetTexture("_BumpMap"));
            palmTrunk = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Recovered/Materials/M_Veg_Palm_Trunk.mat") ?? Mat("PalmTrunk", new Color(.4f, .32f, .24f), .1f);
            palmFronds = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Recovered/Materials/MI_Veg_Palm1.mat") ?? Mat("PalmFronds", new Color(.25f, .4f, .18f), .1f);
            cypressLeaves = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/MansionExterior20261019/Materials/Clipped boxwood - Flint Foliage001.mat") ?? Mat("Cypress", new Color(.1f, .22f, .1f), .1f);
            stone = Mat("DesertStone", new Color(.62f, .55f, .47f), .15f, 0, concrete.GetTexture("_BaseMap"));
        }

        /// <summary>After baking: per-house stucco tint, clay tiles, dry lawn, and the yard planting.</summary>
        static void CaliforniaFinish(Transform lot, int index)
        {
            var c = CaliforniaColours[index];
            var stucco = Mat("Stucco_" + index, c.stucco, .08f, 0, stuccoBase ? stuccoBase.GetTexture("_BaseMap") : null, stuccoBase ? stuccoBase.GetTexture("_BumpMap") : null);
            int swapped = 0;
            foreach (var r in lot.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials; bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (!mats[i]) continue;
                    string n = mats[i].name;
                    if (n.StartsWith("Stucco_")) { mats[i] = stucco; changed = true; }
                    else if (n.StartsWith("Terracotta")) { mats[i] = clayTile; changed = true; }
                    else if (n.StartsWith("Lawn_")) { mats[i] = dryLawn; changed = true; }
                }
                if (changed) { r.sharedMaterials = mats; swapped++; }
            }

            // The kit's Midwest street trees (maples, locusts) go: palms take the tree lawn.
            var midwestLeaves = new[] { "Leaves_Maple", "Leaves_Locust", "Leaves_Spruce", "Leaves_Volunteer", "Bark" };
            foreach (var r in lot.GetComponentsInChildren<Renderer>(true).ToArray())
            {
                if (!r || !r.sharedMaterials.Any(m => m && midwestLeaves.Any(n => m.name.StartsWith(n)))) continue;
                // The whole tree: up to the piece under its section (past LOD children).
                var t = r.transform;
                while (t.parent && t.parent.parent && t.parent.parent != lot && !t.name.Contains("Tree")) t = t.parent;
                Object.DestroyImmediate(t.gameObject);
            }
            // Two tall fan palms in the tree lawn, a cypress pair by the house corners, and a gravel-and-succulent bed.
            var plants = Group(lot, "California planting");
            foreach (float x in new[] { 2.5f, 9.5f }) PalmUplight(plants, Palm(plants, lot.TransformPoint(new Vector3(x, 0, -2.6f)), Rand(12f, 16f), true), lot.right);
            foreach (float x in new[] { 3.6f, 14.4f }) Cypress(plants, lot.TransformPoint(new Vector3(x, 0, 6.3f)), Rand(5.5f, 7f));
            var bed = Block(plants, "Decomposed granite bed", Vector3.zero, new Vector3(3.2f, .025f, 2.6f), gravelYard, false, 2f, 0, false);
            bed.transform.position = lot.TransformPoint(new Vector3(2.2f, .015f, 3.2f)); bed.transform.rotation = lot.rotation;
            for (int i = 0; i < 3; i++)
                Succulent(plants, lot.TransformPoint(new Vector3(1.3f + i * .9f, .02f, 2.6f + (i % 2) * 1.1f)));
            Flintprop("rock_moss_set_01", plants, lot.TransformPoint(new Vector3(2.4f, -.25f, 3.6f)), Rand(0, 360), .22f, false, stone);
            // Back yard: a pair of palms by the back fence line.
            foreach (float x in new[] { 1.5f, 16.5f }) Palm(plants, lot.TransformPoint(new Vector3(x, 0, 28.6f)), Rand(9f, 13f), true);
            if (index == PartyHouse) PartyPool(lot);
            log.Add($"California finish lot {index + 1}: {swapped} renderers re-skinned");
        }

        static readonly Dictionary<string, Material[]> palmMats = new Dictionary<string, Material[]>();

        /// <summary>A fan palm from the project's palm models (centimetre FBX), trunk and fronds told apart by shape.</summary>
        static GameObject Palm(Transform parent, Vector3 at, float height, bool collide)
        {
            string model = "SM_Veg_PalmTree_0" + (1 + rng.Next(4));
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Models/Mansion/StaticMeshes/Veg/" + model + ".FBX");
            if (!asset) return null;
            var go = PlantModel(parent, asset, "Palm", at, height);
            var mf = go.GetComponentInChildren<MeshFilter>(); var mr = go.GetComponentInChildren<MeshRenderer>();
            var mesh = mf.sharedMesh;
            if (!palmMats.TryGetValue(model, out var mats))
            {
                // The trunk is the submesh tallest against its width (in the world); everything else is fronds.
                mats = new Material[mesh.subMeshCount]; int trunk = 0; float best = 0;
                for (int i = 0; i < mesh.subMeshCount; i++)
                {
                    var b = mesh.GetSubMesh(i).bounds; Vector3 lo = Vector3.one * float.MaxValue, hi = Vector3.one * float.MinValue;
                    for (int k = 0; k < 8; k++)
                    {
                        var corner = mf.transform.TransformPoint(b.center + Vector3.Scale(b.extents, new Vector3((k & 1) == 0 ? -1 : 1, (k & 2) == 0 ? -1 : 1, (k & 4) == 0 ? -1 : 1)));
                        lo = Vector3.Min(lo, corner); hi = Vector3.Max(hi, corner);
                    }
                    var size = hi - lo; float ratio = size.y / Mathf.Max(.01f, Mathf.Max(size.x, size.z));
                    if (ratio > best) { best = ratio; trunk = i; }
                }
                for (int i = 0; i < mats.Length; i++) mats[i] = i == trunk ? palmTrunk : palmFronds;
                palmMats[model] = mats;
            }
            mr.sharedMaterials = mats;
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.isStatic = true;
            if (collide) { var cap = go.AddComponent<CapsuleCollider>(); cap.radius = .28f / go.transform.localScale.x; cap.height = 4f / go.transform.localScale.x; cap.center = Vector3.up * cap.height * .5f; }
            return go;
        }

        // The plant FBX roots carry their own axis turn (-90 x) and non-uniform scale: keep those, and place, turn and
        // size a wrapper instead so the plant stands height metres tall.
        static GameObject PlantModel(Transform parent, GameObject asset, string name, Vector3 at, float height)
        {
            var wrapper = new GameObject(name); wrapper.transform.SetParent(parent, false);
            wrapper.transform.SetPositionAndRotation(at, Quaternion.Euler(0, Rand(0, 360), 0));
            var model = (GameObject)PrefabUtility.InstantiatePrefab(asset, wrapper.transform);
            model.transform.localPosition = Vector3.zero;
            var b = LocalBounds(wrapper.transform);
            wrapper.transform.localScale = Vector3.one * (height / Mathf.Max(.01f, b.size.y));
            wrapper.transform.position = at - Vector3.up * (b.min.y * wrapper.transform.localScale.y);
            return wrapper;
        }

        static void Cypress(Transform parent, Vector3 at, float height)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Models/Mansion/StaticMeshes/Veg/SM_Veg_Tree_Cypress.FBX");
            if (!asset) return;
            var go = PlantModel(parent, asset, "Italian cypress", at, height);
            foreach (var r in go.GetComponentsInChildren<Renderer>()) r.sharedMaterials = Enumerable.Repeat(cypressLeaves, r.sharedMaterials.Length).ToArray();
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.isStatic = true;
            var cap = go.AddComponent<CapsuleCollider>(); float s = go.transform.localScale.x; cap.radius = .45f / s; cap.height = 3f / s; cap.center = Vector3.up * cap.height * .5f;
        }

        // A low agave-like palm clump (no collision: you walk through planting).
        static void Succulent(Transform parent, Vector3 at)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Models/Mansion/StaticMeshes/Veg/SM_Veg_Plant_Palm_01.FBX");
            if (!asset) return;
            var go = PlantModel(parent, asset, "Succulent", at, Rand(.6f, .9f));
            foreach (var r in go.GetComponentsInChildren<Renderer>()) r.sharedMaterials = Enumerable.Repeat(palmFronds, r.sharedMaterials.Length).ToArray();
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
        }

        // The party villa's backyard pool, lit from below. A walkable cover-level surface (you run across the deck; it's
        // not a swimming pool), so the yard still plays as open ground.
        static void PartyPool(Transform lot)
        {
            var pool = Group(lot, "Party pool");
            pool.position = lot.TransformPoint(new Vector3(9f, 0, 20.6f)); pool.rotation = lot.rotation;
            var deck = Mat("PoolDeck", new Color(.9f, .86f, .78f), .15f, 0, concrete.GetTexture("_BaseMap"));
            var water = Mat("PoolWater", new Color(.15f, .65f, .85f, .82f), .95f, 0, null, null, null, new Color(.05f, .45f, .7f));
            var tile = Mat("PoolTile", new Color(.2f, .5f, .7f), .6f);
            Block(pool, "Pool deck", new Vector3(0, .012f, 0), new Vector3(9.2f, .024f, 5.4f), deck, false, 2f, 0, false);
            Block(pool, "Pool water", new Vector3(0, .03f, 0), new Vector3(7f, .01f, 3.2f), water, false, 1f, 0, false);
            foreach (int s in new[] { -1, 1 })
            {
                Block(pool, "Coping", new Vector3(0, .045f, s * 1.68f), new Vector3(7.36f, .03f, .18f), tile, false, 1f, 0, false);
                Block(pool, "Coping", new Vector3(s * 3.59f, .045f, 0), new Vector3(.18f, .03f, 3.2f), tile, false, 1f, 0, false);
            }
            var glow = PointLight(pool, "Pool underwater light", pool.TransformPoint(new Vector3(0, .25f, 0)), new Color(.25f, .75f, 1f), 3.2f, 8f);
            foreach (int s in new[] { -1, 1 })
                kit.Spawn("DHB_Chair_Plastic", pool, new Vector3(s * 2.2f, 0, 2.3f), Quaternion.Euler(0, s * 20, 0));
            PoolParty(lot, pool);
        }

        // An LA night: clearer than Detroit's overcast, the city's pink-orange glow low all round, a touch of magenta mist.
        static void CaliforniaSky()
        {
            var source = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/DetroitHorror/OvercastNightSky.mat");
            if (!source) return;
            string path = Mats + "/AP_LANightSky.mat";
            var sky = AssetDatabase.LoadAssetAtPath<Material>(path);
            // Every property is set here: after CopyPropertiesFromMaterial (the Detroit material saves only three) the
            // sets of the others never reached the saved asset, so the LA glow, clouds and hills were lost.
            if (!sky) { sky = new Material(source); AssetDatabase.CreateAsset(sky, path); } else sky.shader = source.shader;
            sky.SetColor("_Zenith", new Color(.012f, .012f, .04f)); sky.SetColor("_Horizon", new Color(.09f, .05f, .1f));
            sky.SetColor("_GlowColor", new Color(.36f, .14f, .17f)); sky.SetFloat("_GlowHeight", 13f);
            sky.SetFloat("_CloudCover", .34f); sky.SetColor("_CloudColor", new Color(.11f, .07f, .12f)); sky.SetFloat("_Stars", .35f);
            // The hills all round, highest to the north behind the FREAKWOOD sign, with lit houses on their slopes.
            sky.SetFloat("_RidgeHeight", 6.5f); sky.SetFloat("_RidgePeak", 12f); sky.SetVector("_RidgePeakDirection", new Vector4(0, 0, 1, 0));
            sky.SetColor("_RidgeColor", new Color(.026f, .02f, .042f)); sky.SetFloat("_RidgeLights", 2.6f);
            sky.SetVector("_MoonDirection", RenderSettings.sun ? -RenderSettings.sun.transform.forward : source.GetVector("_MoonDirection"));
            EditorUtility.SetDirty(sky);
            RenderSettings.skybox = sky;
            RenderSettings.fogColor = new Color(.15f, .12f, .19f);
            RenderSettings.ambientSkyColor = new Color(.19f, .17f, .3f); RenderSettings.ambientEquatorColor = new Color(.12f, .09f, .15f);
        }

        /// <summary>A tree for the wooded strip: palms and cypress mostly, the kit's broadleaf trees for body.</summary>
        static GameObject StripTree(Transform parent, Vector3 at, bool inside, bool low = false)
        {
            double roll = rng.NextDouble();
            if (roll < .45 && !low) return Palm(parent, at, Rand(10f, 17f), inside);
            if (roll < .65 || low) { Cypress(parent, at, Rand(6f, 9f)); return parent.GetChild(parent.childCount - 1).gameObject; }
            string id = rng.NextDouble() < .5 ? "DHB_Tree_Volunteer" : "DHB_Tree_Street_Locust";
            return kit.Spawn(id, parent, at, Quaternion.Euler(0, Rand(0, 360), 0), Vector3.one * Rand(.85f, 1.25f), null, null, inside);
        }
    }
}
#endif
