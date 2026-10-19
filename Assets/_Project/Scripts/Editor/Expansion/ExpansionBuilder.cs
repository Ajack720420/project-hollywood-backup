#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ProjectHollywood.Networking;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using static ProjectHollywood.Editor.Expansion.ExpansionKit;

namespace ProjectHollywood.Editor.Expansion
{
    // Rebuilds the expanded Detroit district from the pre-expansion baseline so the result is repeatable.
    // Baseline: Recordings/ExpansionBackup_2026-10-18/Scenes/DetroitNeighborhood.unity (taken before any edit).
    public static class ExpansionBuilder
    {
        public const string ScenePath = "Assets/_Project/Scenes/DetroitNeighborhood.unity";
        public const string Baseline = "Recordings/ExpansionBackup_2026-10-18/Scenes/DetroitNeighborhood.unity";
        public const string Report = "Recordings/ExpansionStudy/Build";
        public const string SiteRoot = "10 Detroit expansion — streets, court and perimeter";

        [MenuItem("ProjectHollywood/Detroit expansion/Rebuild expanded district from baseline")]
        public static void Rebuild()
        {
            if (!File.Exists(Baseline)) throw new FileNotFoundException("Pre-expansion baseline missing", Baseline);
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            File.Copy(Baseline, ScenePath, true);
            AssetDatabase.ImportAsset(ScenePath, ImportAssetOptions.ForceUpdate);
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            EnsureFolders();
            foreach (var log in new[] { ExpansionSite.Log, ExpansionMansion.Log, ExpansionRestaurant.Log, ExpansionStore.Log }) log.Clear();

            var gameplayParent = GameObject.Find("Detroit Neighborhood — Eight Mile Court/03 Networked gameplay")?.transform ?? throw new InvalidOperationException("Networked gameplay group missing");
            var gameplay = Group(gameplayParent, "Expansion — doors, hiding spots and supplies");
            var site = new GameObject(SiteRoot).transform;

            ExpansionSite.Ground(null);
            ExpansionSite.Woodland();
            ExpansionSite.Perimeter();
            Physics.SyncTransforms();
            var mansion = ExpansionMansion.Build(gameplay);
            Physics.SyncTransforms();
            ExpansionSite.Ground(mansion); // second pass opens the ground under the mansion's floors and stairwell
            ExpansionSite.Paving(site);
            ExpansionSite.Lamps(site);
            ExpansionSite.Dressing(site);
            ExpansionSite.Mist(site);
            ExpansionRestaurant.Build(gameplay);
            ExpansionStore.Build(gameplay);
            Physics.SyncTransforms();
            Objectives(mansion);
            Wayfinding(site);

            EditorSceneManager.MarkSceneDirty(scene);
            AssetDatabase.SaveAssets();
            if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Scene save failed");
            RefreshNetworkIds();
            Directory.CreateDirectory(Report);
            var lines = new List<string> { "Detroit expansion build " + DateTime.Now.ToString("u") };
            lines.AddRange(ExpansionSite.Log); lines.AddRange(ExpansionMansion.Log); lines.AddRange(ExpansionRestaurant.Log); lines.AddRange(ExpansionStore.Log);
            File.WriteAllLines(Report + "/build_log.txt", lines);
            Debug.Log("[ExpansionBuilder] saved expanded district\n" + string.Join("\n", lines));
        }

        // Player builds load Resources/Navigation/<scene>; Editor play rebuilds from live collision instead.
        // Only this scene is re-baked here (the delivery bake of all scenes requires 12.5 GiB free).
        [MenuItem("ProjectHollywood/Detroit expansion/Bake player navigation for the expanded district")]
        public static void BakePlayerNavigation()
        {
            const string asset = "Assets/_Project/Resources/Navigation/DetroitNeighborhood.asset";
            const string backup = "Recordings/ExpansionBackup_2026-10-18/Navigation/DetroitNeighborhood.asset";
            if (File.Exists(asset) && !File.Exists(backup))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(backup));
                File.Copy(asset, backup); File.Copy(asset + ".meta", backup + ".meta");
            }
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var data = ProjectHollywood.Player.BotNavigationWorld.BuildCollisionData() ?? throw new InvalidOperationException("No collision navigation");
            data.name = "DetroitNeighborhood collision navigation";
            var saved = AssetDatabase.LoadAssetAtPath<UnityEngine.AI.NavMeshData>(asset);
            if (saved) { EditorUtility.CopySerialized(data, saved); UnityEngine.Object.DestroyImmediate(data); EditorUtility.SetDirty(saved); }
            else AssetDatabase.CreateAsset(data, asset);
            AssetDatabase.SaveAssets();
            Debug.Log("[ExpansionBuilder] baked player navigation " + asset);
        }

        // In-scene NetworkObjects take their GlobalObjectIdHash from the saved scene's object ids, which only
        // exist after the first save. Reopen, regenerate every hash (NGO's own OnValidate), verify and save again.
        public static void RefreshNetworkIds()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var validate = typeof(Unity.Netcode.NetworkObject).GetMethod("OnValidate", flags);
            var hash = typeof(Unity.Netcode.NetworkObject).GetField("GlobalObjectIdHash", flags);
            var all = UnityEngine.Object.FindObjectsByType<Unity.Netcode.NetworkObject>(FindObjectsInactive.Include);
            foreach (var n in all) validate.Invoke(n, null);
            var ids = all.Select(n => (uint)hash.GetValue(n)).ToList();
            if (ids.Any(i => i == 0) || ids.Distinct().Count() != ids.Count) throw new InvalidOperationException("In-scene NetworkObject ids are not unique");
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
            Debug.Log($"[ExpansionBuilder] {all.Length} in-scene NetworkObject ids regenerated and unique");
        }

        // Receipt/gadget candidate markers (MatchStateNetwork discovers Interior_1..16 and Yard_1..16) and two
        // extra survivor starts. Markers sit on the walkable floor so receipt sampling stays within 0.6 m height.
        static void Objectives(Transform mansion)
        {
            var checkpoints = GameObject.Find("Detroit Neighborhood — Eight Mile Court/04 Traversal checkpoints")?.transform ?? throw new InvalidOperationException("Checkpoint group missing");
            void Mark(string name, Vector3 p)
            {
                var floor = FloorBelow(p + Vector3.up * 1.2f);
                Marker(checkpoints, name, floor + Vector3.up * .08f);
            }
            Mark("Interior_9", ExpansionRestaurant.Local(2.5f, -14.1f));     // Combover kitchen
            Mark("Interior_10", ExpansionRestaurant.Local(0f, -6.5f));       // Combover dining room
            Mark("Interior_11", ExpansionStore.Local(-5f, 13.8f));           // Wal-Debt cross aisle
            Mark("Interior_12", ExpansionStore.Local(-9f, 25.3f));           // Wal-Debt stockroom
            Mark("Interior_13", mansion.TransformPoint(new Vector3(-17f, -3.6f, 28f)));   // mansion foyer
            Mark("Interior_14", mansion.TransformPoint(new Vector3(-34f, -3.6f, -11f)));  // mansion game room
            Mark("Interior_15", mansion.TransformPoint(new Vector3(-41f, -3.6f, 36.5f))); // mansion kitchen
            Mark("Interior_16", mansion.TransformPoint(new Vector3(-44f, 1.4f, 12f)));    // mansion upstairs bedroom
            Mark("Yard_9", new Vector3(84, 0, 22));    // restaurant rear yard
            Mark("Yard_10", new Vector3(95, 0, -12));  // loading court
            Mark("Yard_11", new Vector3(74, 0, -1));   // car park
            Mark("Yard_12", new Vector3(72, 0, 36));   // north service lane
            Mark("Yard_13", new Vector3(8, 0, 50));    // mansion forecourt
            Mark("Yard_14", new Vector3(48, 0, 96));   // mansion east garden walk
            Mark("Yard_15", new Vector3(-38, 0, 100)); // mansion west garden walk
            Mark("Yard_16", new Vector3(99, 0, -52));  // service court south end
            var match = UnityEngine.Object.FindFirstObjectByType<MatchStateNetwork>() ?? throw new InvalidOperationException("MatchStateNetwork missing");
            var spawns = GameObject.Find("SpawnPoints").transform;
            var extra = new List<Transform>(match.survivorSpawnPoints);
            void Spawn(string name, Vector3 p, float yaw)
            {
                var t = Marker(spawns, name, FloorBelow(p + Vector3.up * 1.2f) + Vector3.up * .15f);
                t.rotation = Quaternion.Euler(0, yaw, 0); extra.Add(t);
            }
            Spawn("SurvivorSpawn_5", ExpansionRestaurant.Local(-1.0f, -8.6f), 270);
            Spawn("SurvivorSpawn_6", mansion.TransformPoint(new Vector3(-19.3f, -3.6f, -1.3f)), 180);
            match.survivorSpawnPoints = extra.ToArray();
            EditorUtility.SetDirty(match);
        }

        public static Vector3 FloorBelow(Vector3 from)
        {
            var hits = Physics.RaycastAll(from, Vector3.down, 4f, ~0, QueryTriggerInteraction.Ignore).Where(h => h.normal.y > .7f).OrderBy(h => h.distance).ToArray();
            return hits.Length > 0 ? hits[0].point : from - Vector3.up * 1.2f;
        }

        // District signposts at the hub's edges. The front face is read walking out of the neighborhood
        // (local +z is away from the viewer); the back face points home.
        static void Wayfinding(Transform site)
        {
            var g = Group(site, "District wayfinding posts");
            var post = Lib("Metal_BlackPaint_V0"); var board = Mat("Expansion_WayfindingGreen", new Color(.08f, .26f, .16f), .3f);
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            const string home = "EIGHT MILE COURT\n(NEIGHBORHOOD)";
            foreach (var (p, yaw, front, back) in new[] {
                (new Vector3(47.5f, 0, 6.6f), 90f, "<  COMBOVER BURGER\nWAL-DEBT  >", home),
                (new Vector3(41, 0, 45.4f), 0f, "<  THE MANSION\nBURGER & SHOPS  >", home),
                (new Vector3(47.5f, 0, -45.4f), 90f, "<  WAL-DEBT\nSERVICE COURT AHEAD", home),
                // The back-lane loop between the restaurant's rear yard and the mansion's east garden.
                (new Vector3(58.9f, 0, 41.8f), 0f, "MANSION GARDEN\nAHEAD", "COMBOVER BURGER\n& WAL-DEBT AHEAD") })
            {
                var t = Group(g, "Wayfinding post"); t.SetPositionAndRotation(p, Quaternion.Euler(0, yaw, 0));
                // The post stops under the board so it never crosses the lettering on either face.
                Block(t, "Post", new Vector3(0, 1.0f, .07f), new Vector3(.1f, 2.0f, .1f), post, true, 1);
                Block(t, "Board", new Vector3(0, 2.3f, .07f), new Vector3(2.1f, .62f, .04f), board, false, 1);
                Block(t, "Board trim", new Vector3(0, 2.63f, .07f), new Vector3(2.16f, .04f, .06f), post, false, 1);
                SignText(t, font, front, new Vector3(0, 2.3f, .046f), 0);
                SignText(t, font, back, new Vector3(0, 2.3f, .094f), 180);
            }
        }

        // The font's own GUI/Text shader draws through walls under URP, so each sign face would show the other face
        // mirrored. The project's depth-tested, one-sided text shader keeps each face on its own side.
        static Material SignTextMaterial(Font font)
        {
            string path = Root + "/Materials/Expansion_SignText.mat";
            var shader = Shader.Find("ProjectHollywood/World sign text") ?? throw new InvalidOperationException("World sign text shader missing");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
            m.shader = shader; m.mainTexture = font.material.mainTexture; m.color = Color.white;
            EditorUtility.SetDirty(m);
            return m;
        }

        // Unlit lettering (the font's own shader) so the boards stay legible at night like reflective signs.
        static void SignText(Transform parent, Font font, string text, Vector3 local, float yaw)
        {
            var go = new GameObject("Sign text: " + text.Replace("\n", " / "));
            go.transform.SetParent(parent, false); go.transform.localPosition = local; go.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            var mesh = go.AddComponent<TextMesh>();
            mesh.text = text; mesh.font = font; mesh.fontSize = 64; mesh.characterSize = .021f; mesh.lineSpacing = 1.05f;
            mesh.anchor = TextAnchor.MiddleCenter; mesh.alignment = TextAlignment.Center; mesh.color = new Color(.95f, .93f, .82f);
            var renderer = go.GetComponent<MeshRenderer>(); renderer.sharedMaterial = SignTextMaterial(font);
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            go.isStatic = true;
        }
    }
}
#endif
