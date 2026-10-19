#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectHollywood.Editor.Expansion
{
    // Runs the supplied pack builders in their intended PBR/LOD/collision workflow.
    // The superstore and retail builders' furnished examples (120 x 96 m supercenter, three
    // retail shops) are not needed here, so only their material bank and the reusable
    // prefabs the expansion places are generated with the packs' own MakeMaterial/CreateItem.
    public static class ExpansionPackSetup
    {
        public const string SuperstoreRoot = "Assets/DetroitSuperstore2026";
        public const string RetailRoot = "Assets/DetroitRetailInteriors2026";
        public const string RestaurantRoot = "Assets/DetroitRestaurants2026";

        public static readonly string[] SuperstoreItems =
        {
            "DSS_Blue_Trim_Gondola", "DSS_Blue_Trim_Cooler", "DSS_Checkout_Conveyor", "DRI_Cash_Register", "DRI_Card_Terminal",
            "DRI_Barcode_Scanner", "DRI_Receipt_Printer", "DSS_Self_Checkout", "DSS_Exit_Security_Gate", "DSS_Shopping_Cart",
            "DRI_Stock_Carton", "DSS_Wal_Debt_Sign", "DSS_Grocery_Sign", "DSS_Checkout_Sign", "DSS_Home_Essentials_Sign",
            "DSS_Low_Price_Sign", "DSS_Electronics_Sign", "DSS_Ceiling_LED_Bay", "DRI_Clothing_Rail", "DRI_Four_Way_Rack",
            "DRI_Circular_Rack", "DRI_Two_Tier_Pants_Rack", "DRI_Display_Table", "DRI_Accessory_Shelf", "DRI_Mike_Hanging_Tee",
            "DRI_Cartart_Hanging_Tee", "DRI_Clip_Jeans_Dark", "DRI_Security_Dome_Camera", "DRI_Eyes_Open_Quad_Monitor",
            "DRI_Night_Drop_Undercounter_Safe", "DRI_Fire_Extinguisher", "DRI_Open_Trash_Bin", "DRI_Shopping_Basket",
            "DSS_Produce_Island", "DSS_Apple_Crate", "DSS_Orange_Crate", "DSS_Banana_Bunch", "DSS_Scamsung_TV55",
            "DSS_Electronics_Cabinet", "DSSX_Folded_Tees", "DSSX_Cookie_Box", "DSS_Scamsung_TV55_Box", "DSS_Scamsung_TV65_Box",
            "DSSX_Microwave_Box", "DSSX_Air_Fryer_Box", "DSSX_Vacuum_Box", "DSSX_Water_Six_Pack", "DSS_Grate_Value_Milk",
            "DSS_DebtGiorno_Pizza", "DSSX_Egg_Carton", "DSSX_Sneaker_Pair", "DSSX_Backpack", "DSSX_Bath_Towel_Stack",
            "DRI_Payper_Paper_Towels", "DSS_Grate_Value_Cereal", "DRI_Good_Owe_Dog_Food"
        };

        [MenuItem("ProjectHollywood/Detroit expansion/Build imported pack prefabs")]
        public static void BuildAll()
        {
            AssetDatabase.Refresh();
            Detroit.Restaurants.Editor.DetroitRestaurantBuilder.Build();
            BuildCatalogSubset("Detroit.Superstore.Editor.DetroitSuperstoreBuilder", SuperstoreRoot, SuperstoreItems);
            BuildCatalogSubset("Detroit.RetailInteriors.Editor.DetroitRetailBuilder", RetailRoot, null);
            AssetDatabase.SaveAssets(); AssetDatabase.Refresh();
            StripNestedLodGroups();
            Report();
            Debug.Log("[ExpansionPackSetup] packs built");
        }

        // The pack builders instantiate each library model (whose importer adds its own LODGroup), rename it
        // Visual_LODn and then add the item's real LODGroup on the root, so every renderer is registered with
        // two groups. Unity warns once per renderer on every scene load (thousands of stack-traced warnings)
        // and either group may toggle the renderer. Keep only the root group.
        [MenuItem("ProjectHollywood/Detroit expansion/Remove nested pack LOD groups")]
        public static void StripNestedLodGroups()
        {
            int prefabs = 0, groups = 0;
            foreach (var folder in new[] { RestaurantRoot + "/Prefabs", SuperstoreRoot + "/Prefabs", RetailRoot + "/Prefabs" })
            {
                if (!AssetDatabase.IsValidFolder(folder)) continue;
                foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { folder }))
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                    if (!asset.GetComponent<LODGroup>() || asset.GetComponentsInChildren<LODGroup>(true).Length < 2) continue;
                    var contents = PrefabUtility.LoadPrefabContents(path);
                    try
                    {
                        var root = contents.GetComponent<LODGroup>();
                        foreach (var nested in contents.GetComponentsInChildren<LODGroup>(true).Where(g => g != root).ToArray()) { UnityEngine.Object.DestroyImmediate(nested); groups++; }
                        PrefabUtility.SaveAsPrefabAsset(contents, path); prefabs++;
                    }
                    finally { PrefabUtility.UnloadPrefabContents(contents); }
                }
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[ExpansionPackSetup] removed {groups} nested LODGroups from {prefabs} pack prefabs");
        }

        static void BuildCatalogSubset(string builderType, string root, string[] wanted)
        {
            var builder = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(builderType)).FirstOrDefault(t => t != null)
                ?? throw new InvalidOperationException("Pack builder missing: " + builderType);
            var catalogType = builder.Assembly.GetType(builderType.Substring(0, builderType.LastIndexOf('.')) + ".RetailCatalog");
            var data = JsonUtility.FromJson(File.ReadAllText(root + "/Data/RetailUnityCatalog.json"), catalogType);
            var flags = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
            var makeMaterial = builder.GetMethod("MakeMaterial", flags);
            var createItem = builder.GetMethod("CreateItem", flags);
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            foreach (string folder in new[] { "Materials", "Prefabs" }) Directory.CreateDirectory(root + "/" + folder);
            AssetDatabase.Refresh();

            // Same importer conventions the pack's Build() enforces before creating materials.
            foreach (string path in Directory.GetFiles(root + "/Textures"))
            {
                if (path.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)) continue;
                string assetPath = path.Replace('\\', '/');
                var t = AssetImporter.GetAtPath(assetPath) as TextureImporter;
                if (!t) continue;
                string filename = Path.GetFileName(assetPath);
                bool normal = filename.StartsWith("DRI_Normal_", StringComparison.Ordinal);
                bool scalar = filename.StartsWith("DRI_MetallicSmoothness_", StringComparison.Ordinal) || filename.StartsWith("DRI_AO_", StringComparison.Ordinal);
                var type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                if (t.textureType != type || t.sRGBTexture != (!normal && !scalar) || t.maxTextureSize != 2048 || !t.mipmapEnabled || t.isReadable)
                {
                    t.textureType = type; t.sRGBTexture = !normal && !scalar; t.maxTextureSize = 2048; t.mipmapEnabled = true;
                    t.wrapMode = TextureWrapMode.Repeat; t.alphaSource = TextureImporterAlphaSource.FromInput;
                    t.textureCompression = TextureImporterCompression.Compressed; t.isReadable = false; t.SaveAndReimport();
                }
            }
            foreach (string path in Directory.GetFiles(root, "*.fbx", SearchOption.AllDirectories))
            {
                var importer = AssetImporter.GetAtPath(path.Replace('\\', '/')) as ModelImporter;
                if (importer && !importer.bakeAxisConversion) { importer.bakeAxisConversion = true; importer.SaveAndReimport(); }
            }

            var materialType = makeMaterial.GetParameters()[0].ParameterType;
            var bank = new Dictionary<string, Material>();
            foreach (var s in (IEnumerable)catalogType.GetField("materials").GetValue(data))
                bank[(string)materialType.GetField("key").GetValue(s)] = (Material)makeMaterial.Invoke(null, new object[] { s, shader, true });

            var itemType = createItem.GetParameters()[0].ParameterType;
            int made = 0;
            foreach (var item in (IEnumerable)catalogType.GetField("items").GetValue(data))
            {
                string id = (string)itemType.GetField("id").GetValue(item);
                var lods = (IEnumerable)itemType.GetField("lods").GetValue(item);
                bool available = true;
                foreach (var lod in lods)
                    if (!File.Exists(root + "/" + (string)lod.GetType().GetField("file").GetValue(lod))) available = false;
                if (!available || (wanted != null && !wanted.Contains(id))) continue;
                EditorUtility.DisplayProgressBar("Expansion pack prefabs", id, 0);
                createItem.Invoke(null, new object[] { item, bank });
                made++;
            }
            EditorUtility.ClearProgressBar();
            Debug.Log($"[ExpansionPackSetup] {builder.Name}: {bank.Count} materials, {made} prefabs");
        }

        // Measured prefab bounds for layout work.
        public static void Report()
        {
            var sb = new StringBuilder();
            foreach (var root in new[] { RestaurantRoot + "/Prefabs", RestaurantRoot + "/Examples", SuperstoreRoot + "/Prefabs", RetailRoot + "/Prefabs" })
            {
                if (!Directory.Exists(root)) continue;
                foreach (var path in Directory.GetFiles(root, "*.prefab").OrderBy(p => p))
                {
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path.Replace('\\', '/'));
                    var renderers = prefab.GetComponentsInChildren<Renderer>(true);
                    var lod0 = prefab.transform.Find("Visual_LOD0");
                    var rs = lod0 ? lod0.GetComponentsInChildren<Renderer>(true) : renderers;
                    if (rs.Length == 0) continue;
                    var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
                    int tris = 0; foreach (var f in (lod0 ? lod0 : prefab.transform).GetComponentsInChildren<MeshFilter>(true)) if (f.sharedMesh) for (int s = 0; s < f.sharedMesh.subMeshCount; s++) tris += (int)(f.sharedMesh.GetIndexCount(s) / 3);
                    sb.AppendLine($"{Path.GetFileNameWithoutExtension(path)} min=({b.min.x:F2},{b.min.y:F2},{b.min.z:F2}) max=({b.max.x:F2},{b.max.y:F2},{b.max.z:F2}) size=({b.size.x:F2},{b.size.y:F2},{b.size.z:F2}) cols={prefab.GetComponentsInChildren<Collider>(true).Length} lod0tris={tris} kids={prefab.transform.childCount}");
                }
            }
            Directory.CreateDirectory("Recordings/ExpansionStudy/Survey");
            File.WriteAllText("Recordings/ExpansionStudy/Survey/pack_prefab_bounds.txt", sb.ToString());
        }
    }
}
#endif
