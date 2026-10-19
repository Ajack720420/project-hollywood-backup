using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace DetroitHouseBuilder.Editor
{
    /// <summary>Builds the KitCatalog asset from Kit/kit_manifest.json and the imported FBX meshes.</summary>
    public static class KitCatalogBuilder
    {
        public const string GeneratedRoot = "Assets/DetroitHouseBuilder/Generated";
        public const string CatalogPath = GeneratedRoot + "/KitCatalog.asset";
        public const string ManifestPath = KitImportSettings.KitRoot + "kit_manifest.json";

        public static Dictionary<string, object> LoadManifest()
        {
            string full = Path.GetFullPath(ManifestPath);
            if (!File.Exists(full)) { Debug.LogError("[DHB] Kit manifest not found: " + full); return null; }
            return MiniJson.Parse(File.ReadAllText(full)) as Dictionary<string, object>;
        }

        public static void EnsureFolder(string path)
        {
            var parts = path.Split('/');
            string cur = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = cur + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(cur, parts[i]);
                cur = next;
            }
        }

        [MenuItem("Tools/Detroit House Builder/Rebuild Kit Catalog", priority = 20)]
        public static KitCatalog Build()
        {
            var manifest = LoadManifest();
            if (manifest == null) return null;
            EnsureFolder(GeneratedRoot);
            var catalog = AssetDatabase.LoadAssetAtPath<KitCatalog>(CatalogPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<KitCatalog>();
                AssetDatabase.CreateAsset(catalog, CatalogPath);
            }
            catalog.pieces.Clear();
            catalog.roleNames.Clear();
            catalog.roleDefaults.Clear();
            var roles = MiniJson.Obj(manifest, "roles");
            if (roles != null)
                foreach (var kv in roles) { catalog.roleNames.Add(kv.Key); catalog.roleDefaults.Add(kv.Value as string); }

            var pieces = MiniJson.Obj(manifest, "pieces");
            int ok = 0, missing = 0, n = 0;
            var meshCache = new Dictionary<string, Dictionary<string, Mesh>>();
            try
            {
            foreach (var kv in pieces)
            {
                if (n++ % 24 == 0) EditorUtility.DisplayProgressBar("Detroit House Builder", "Kit catalog: " + kv.Key, n / (float)pieces.Count);
                var e = kv.Value as Dictionary<string, object>;
                string fbx = KitImportSettings.KitRoot + MiniJson.Str(e, "fbx");
                if (!meshCache.TryGetValue(fbx, out var meshes))
                {
                    meshes = new Dictionary<string, Mesh>();
                    foreach (var a in AssetDatabase.LoadAllAssetsAtPath(fbx))
                        if (a is Mesh m) meshes[m.name] = m;
                    meshCache[fbx] = meshes;
                }
                var lodNames = MiniJson.Arr(e, "lods");
                var lodMeshes = new List<Mesh>();
                if (lodNames != null)
                    foreach (var ln in lodNames)
                        if (meshes.TryGetValue(ln as string, out var lm)) lodMeshes.Add(lm);
                if (lodMeshes.Count == 0 && meshes.Count > 0)
                    foreach (var m in meshes.Values) { lodMeshes.Add(m); break; }
                if (lodMeshes.Count == 0) { missing++; continue; }

                var p = new KitPiece
                {
                    id = kv.Key,
                    category = MiniJson.Str(e, "category"),
                    module = MiniJson.Str(e, "module"),
                    lods = lodMeshes.ToArray(),
                };
                var slots = MiniJson.Arr(e, "slots");
                p.slots = slots != null ? slots.ConvertAll(x => x as string).ToArray() : new string[0];
                var lodSlots = MiniJson.Arr(e, "lod_slots");
                if (lodSlots != null)
                    foreach (var ls in lodSlots)
                        p.lodSlots.Add(new SlotList { slots = ((List<object>)ls).ConvertAll(x => x as string).ToArray() });
                p.bounds = ToBounds(MiniJson.Obj(e, "bounds"));
                var cols = MiniJson.Arr(e, "colliders");
                if (cols != null) foreach (var c in cols) p.colliders.Add(ToBounds(c as Dictionary<string, object>));
                var sockets = MiniJson.Obj(e, "sockets");
                if (sockets != null)
                    foreach (var s in sockets)
                    {
                        var sp = MiniJson.Floats(s.Value, "pos");
                        p.sockets.Add(new KitSocket { name = s.Key, pos = new Vector3(sp[0], sp[1], sp[2]), yaw = MiniJson.Num(s.Value, "yaw") });
                    }
                // keep small metadata (everything except heavy/structural fields)
                var meta = new Dictionary<string, object>();
                foreach (var f in e)
                {
                    if (f.Key == "bounds" || f.Key == "colliders" || f.Key == "sockets" || f.Key == "slots" || f.Key == "lod_slots" || f.Key == "lods" || f.Key == "fbx" || f.Key == "mesh") continue;
                    meta[f.Key] = f.Value;
                }
                p.metaJson = MiniJson.Serialize(meta);
                catalog.pieces.Add(p);
                ok++;
            }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
            catalog.InvalidateLookup();
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            Debug.Log($"[DHB] Kit catalog: {ok} pieces ({missing} without meshes) -> {CatalogPath}");
            return catalog;
        }

        static Bounds ToBounds(Dictionary<string, object> b)
        {
            if (b == null) return new Bounds();
            var c = MiniJson.Floats(b, "center");
            var s = MiniJson.Floats(b, "size");
            return new Bounds(new Vector3(c[0], c[1], c[2]), new Vector3(s[0], s[1], s[2]));
        }
    }
}
