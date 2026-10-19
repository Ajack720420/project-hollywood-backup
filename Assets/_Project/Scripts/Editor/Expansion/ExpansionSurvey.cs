#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectHollywood.Editor.Expansion
{
    // Read-only measurement of the saved neighborhood and original mansion scenes.
    public static class ExpansionSurvey
    {
        const string Output = "Recordings/ExpansionStudy/Survey";

        [MenuItem("ProjectHollywood/Detroit expansion/Survey saved scenes")]
        public static void Run()
        {
            Directory.CreateDirectory(Output);
            Dump("Assets/_Project/Scenes/DetroitNeighborhood.unity", "detroit.txt", 3);
            Dump("Assets/_Project/Scenes/Mansion.unity", "mansion.txt", 4);
            MansionSources();
            Debug.Log("[ExpansionSurvey] complete");
        }

        static string B(Bounds b) => $"c=({b.center.x:F1},{b.center.y:F1},{b.center.z:F1}) s=({b.size.x:F1},{b.size.y:F1},{b.size.z:F1})";
        static string P(Vector3 p) => $"({p.x:F2},{p.y:F2},{p.z:F2})";

        static bool Sane(Bounds b) => b.size.magnitude < 2000 && b.center.magnitude < 2000;

        public static bool RenderBounds(Transform t, out Bounds bounds, out int count)
        {
            bounds = default; count = 0; bool any = false;
            foreach (var r in t.GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer || !Sane(r.bounds)) continue;
                count++;
                if (!any) { bounds = r.bounds; any = true; } else bounds.Encapsulate(r.bounds);
            }
            return any;
        }

        static void Node(StringBuilder sb, Transform t, int depth, int maxDepth)
        {
            RenderBounds(t, out var rb, out int rc);
            int cc = t.GetComponentsInChildren<Collider>(true).Count(c => !c.isTrigger);
            int lights = t.GetComponentsInChildren<Light>(true).Length;
            var comps = string.Join(",", t.GetComponents<Component>().Where(c => c && !(c is Transform)).Select(c => c.GetType().Name).Distinct());
            sb.AppendLine($"{new string(' ', depth * 2)}- {t.name} [{(t.gameObject.activeSelf ? "on" : "OFF")}] kids={t.childCount} rend={rc} col={cc} lights={lights} pos={P(t.position)} {(rc > 0 ? B(rb) : "")} {{{comps}}}");
            if (depth >= maxDepth) return;
            int shown = 0;
            foreach (Transform c in t)
            {
                if (++shown > 45) { sb.AppendLine($"{new string(' ', depth * 2 + 2)}... {t.childCount - 45} more"); break; }
                Node(sb, c, depth + 1, maxDepth);
            }
        }

        static void Dump(string scenePath, string file, int maxDepth)
        {
            var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            var sb = new StringBuilder();
            sb.AppendLine($"SCENE {scenePath}");
            sb.AppendLine($"fog={RenderSettings.fog} mode={RenderSettings.fogMode} color={RenderSettings.fogColor} density={RenderSettings.fogDensity} start={RenderSettings.fogStartDistance} end={RenderSettings.fogEndDistance}");
            sb.AppendLine($"ambientMode={RenderSettings.ambientMode} ambient={RenderSettings.ambientLight} sky={RenderSettings.ambientSkyColor} skybox={(RenderSettings.skybox ? RenderSettings.skybox.name : "none")} sun={(RenderSettings.sun ? RenderSettings.sun.name : "none")}");
            var lights = Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            sb.AppendLine($"lights total={lights.Length} shadowed={lights.Count(l => l.shadows != LightShadows.None)} byType={string.Join(",", lights.GroupBy(l => l.type).Select(g => g.Key + ":" + g.Count()))}");
            foreach (var l in lights.Where(l => l.type == LightType.Directional || l.shadows != LightShadows.None).Take(40))
                sb.AppendLine($"  light {l.name} {l.type} I={l.intensity:F2} range={l.range:F1} col={l.color} shadows={l.shadows} pos={P(l.transform.position)} rot={l.transform.eulerAngles}");
            sb.AppendLine($"renderers={Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None).Length} colliders={Object.FindObjectsByType<Collider>(FindObjectsSortMode.None).Length} lodgroups={Object.FindObjectsByType<LODGroup>(FindObjectsSortMode.None).Length}");
            sb.AppendLine("ROOTS");
            foreach (var root in scene.GetRootGameObjects()) Node(sb, root.transform, 0, maxDepth);

            sb.AppendLine("DOORS");
            foreach (var d in Object.FindObjectsByType<DoorInteractable>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                sb.AppendLine($"  {Path(d.transform)} pos={P(d.transform.position)} yaw={d.transform.eulerAngles.y:F0} open={d.openAngleYaw}");
            sb.AppendLine("CLOSETS");
            foreach (var d in Object.FindObjectsByType<BuiltInClosetDoor>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                sb.AppendLine($"  {Path(d.transform)} pos={P(d.transform.position)}");
            sb.AppendLine("HIDING");
            foreach (var h in Object.FindObjectsByType<HidingSpotInteractable>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                sb.AppendLine($"  {Path(h.transform)} '{h.spotDisplayName}' pos={P(h.transform.position)} entry={(h.entryPoint ? P(h.entryPoint.position) : "-")} access={(h.accessVolume ? h.accessVolume.name : "-")}");
            sb.AppendLine("MATCH");
            foreach (var m in Object.FindObjectsByType<MatchStateNetwork>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                foreach (var s in m.hunterSpawnPoints ?? new Transform[0]) sb.AppendLine($"  hunterSpawn {(s ? s.name + P(s.position) : "null")}");
                foreach (var s in m.survivorSpawnPoints ?? new Transform[0]) sb.AppendLine($"  survivorSpawn {(s ? s.name + P(s.position) : "null")}");
            }
            sb.AppendLine("MARKERS/PICKUPS/VAULTS");
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                string n = t.name;
                if (n.StartsWith("Interior_") || n.StartsWith("Yard_") || n.StartsWith("Alley_") || n.StartsWith("LockerExit_") || n.StartsWith("VaultLanding_"))
                    sb.AppendLine($"  marker {n} {P(t.position)} parent={(t.parent ? t.parent.name : "-")}");
            }
            foreach (var p in Object.FindObjectsByType<ProjectHollywood.Gameplay.WorldItemPickup>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                sb.AppendLine($"  pickup {p.name} {p.itemType} {P(p.transform.position)}");
            foreach (var v in Object.FindObjectsByType<VaultObstacle>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                sb.AppendLine($"  vault {Path(v.transform)} {P(v.transform.position)}");
            sb.AppendLine("NETWORK OBJECTS " + Object.FindObjectsByType<Unity.Netcode.NetworkObject>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length);
            sb.AppendLine("CAMERAS/AUDIO/VOLUMES");
            foreach (var c in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None)) sb.AppendLine($"  camera {Path(c.transform)}");
            foreach (var c in Object.FindObjectsByType<AudioSource>(FindObjectsInactive.Include, FindObjectsSortMode.None).Take(20)) sb.AppendLine($"  audio {Path(c.transform)}");
            foreach (var c in Object.FindObjectsByType<UnityEngine.Rendering.Volume>(FindObjectsInactive.Include, FindObjectsSortMode.None)) sb.AppendLine($"  volume {Path(c.transform)} global={c.isGlobal} profile={(c.sharedProfile ? c.sharedProfile.name : "-")}");
            foreach (var c in Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(m => m && m.GetType().Namespace != null && m.GetType().Namespace.StartsWith("ProjectHollywood")).GroupBy(m => m.GetType().Name))
                sb.AppendLine($"  behaviour {c.Key} x{c.Count()} e.g. {Path(c.First().transform)}");
            File.WriteAllText(Output + "/" + file, sb.ToString());
        }

        static string Path(Transform t) { var s = t.name; while (t.parent) { t = t.parent; s = t.name + "/" + s; } return s; }

        public static void PackDetails()
        {
            MansionDoors();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var sb = new StringBuilder();
            var combover = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/DetroitRestaurants2026/Examples/Combover_Burger.prefab"));
            foreach (Transform c in combover.transform)
            {
                RenderBounds(c, out var b, out int n);
                var src = PrefabUtility.GetCorrespondingObjectFromSource(c.gameObject);
                sb.AppendLine($"{c.name} pos={P(c.localPosition)} yaw={c.localEulerAngles.y:F0} {(n > 0 ? B(b) : "")} prefab={(src ? AssetDatabase.GetAssetPath(src) : "-")} cols={c.GetComponentsInChildren<Collider>().Length}");
            }
            File.WriteAllText(Output + "/combover_nodes.txt", sb.ToString());

            sb.Clear();
            var reference = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/DetroitSuperstore2026/ReferenceModels/Wal_Debt_Supercenter.fbx");
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(reference);
            sb.AppendLine("root children " + inst.transform.childCount);
            var meshes = new Dictionary<Mesh, int>();
            foreach (Transform c in inst.transform)
            {
                bool stock = c.name.StartsWith("DSS_STOCK_Bay_");
                if (stock) foreach (var f in c.GetComponentsInChildren<MeshFilter>(true)) { meshes.TryGetValue(f.sharedMesh, out int k); meshes[f.sharedMesh] = k + 1; }
                if (!(c.name.StartsWith("DSS_STOCK_Bay_000") || c.name.StartsWith("DSS_Blue_Trim_Gondola_Placed_000") || c.name.StartsWith("DSS_ARCH") || c.name.Contains("Sliding") || c.name.Contains("Front"))) continue;
                RenderBounds(c, out var b, out int n);
                sb.AppendLine($"{c.name} pos={P(c.position)} rot={c.eulerAngles} kids={c.childCount} rend={n} {(n > 0 ? B(b) : "")}");
                foreach (var f in c.GetComponentsInChildren<MeshFilter>(true).Take(6))
                {
                    int tris = 0; for (int s = 0; s < f.sharedMesh.subMeshCount; s++) tris += (int)f.sharedMesh.GetIndexCount(s) / 3;
                    sb.AppendLine($"    {f.name} mesh={f.sharedMesh.name} tris={tris} lpos={P(f.transform.localPosition)} mats={string.Join(",", f.GetComponent<Renderer>().sharedMaterials.Select(m => m ? m.name : "-"))}");
                }
            }
            sb.AppendLine("stock unique meshes " + meshes.Count + " uses " + meshes.Values.Sum());
            File.WriteAllText(Output + "/superstore_reference_nodes.txt", sb.ToString());
        }

        // Door, stair and opening geometry of the recovered mansion, in source coordinates.
        public static void MansionDoors()
        {
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/Mansion.unity", OpenSceneMode.Single);
            var sb = new StringBuilder();
            foreach (var info in Object.FindObjectsByType<RecoveredPlacementInfo>(FindObjectsInactive.Include))
            {
                var f = info.GetComponent<MeshFilter>();
                if (!f || !f.sharedMesh) continue;
                string mesh = f.sharedMesh.name;
                if (!(mesh.Contains("Door") || mesh.Contains("Stairs") || mesh.Contains("Gate") || mesh.Contains("Wall_Int_02") || mesh.Contains("Hidden") ||
                      info.sourceName.Contains("Cube"))) continue;
                var t = info.transform; var lb = f.sharedMesh.bounds; var r = info.GetComponent<Renderer>();
                var c = info.GetComponent<Collider>();
                sb.AppendLine($"{mesh} [{info.sourceId}] owner={info.ownerName} pos={P(t.position)} rot={t.eulerAngles} scale={t.lossyScale} local=({lb.min.x:F2},{lb.min.y:F2},{lb.min.z:F2})..({lb.max.x:F2},{lb.max.y:F2},{lb.max.z:F2}) world={B(r.bounds)} collider={(c ? c.GetType().Name + (c.enabled ? "" : "(off)") : "none")} vis={info.sourceVisible} renderer={(r && r.enabled)}");
            }
            foreach (var h in Object.FindObjectsByType<HidingSpotInteractable>(FindObjectsInactive.Include))
            {
                var box = h.GetComponent<BoxCollider>();
                sb.AppendLine($"HIDE {h.name} pos={P(h.transform.position)} rot={h.transform.eulerAngles} box={(box ? box.center + " " + box.size + " trigger=" + box.isTrigger : "-")}");
                foreach (var hit in Physics.OverlapSphere(h.transform.position + Vector3.up, 1.5f))
                    sb.AppendLine($"   near {hit.name}");
            }
            File.WriteAllText(Output + "/mansion_doors.txt", sb.ToString());
        }

        // Group recovered placements by source map and top-level parent so the real mansion parcel can be isolated.
        static void MansionSources()
        {
            var sb = new StringBuilder();
            var infos = Object.FindObjectsByType<RecoveredPlacementInfo>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            sb.AppendLine("placements " + infos.Length);
            foreach (var g in infos.GroupBy(i => i.sourceMap + " | " + (i.transform.root.name)).OrderBy(g => g.Key))
            {
                Bounds b = default; bool any = false; int n = 0;
                foreach (var i in g)
                {
                    if (!RenderBounds(i.transform, out var rb, out int c)) continue;
                    n++; if (!any) { b = rb; any = true; } else b.Encapsulate(rb);
                }
                sb.AppendLine($"{g.Key}: {g.Count()} rendered={n} {(any ? B(b) : "")}");
            }
            sb.AppendLine("CLASSES");
            foreach (var g in infos.GroupBy(i => i.sourceClass).OrderByDescending(g => g.Count()))
                sb.AppendLine($"  {g.Key} x{g.Count()}");
            sb.AppendLine("LARGE ITEMS (>8m)");
            foreach (var i in infos)
            {
                if (!RenderBounds(i.transform, out var rb, out int c)) continue;
                if (rb.size.x > 8 || rb.size.z > 8)
                    sb.AppendLine($"  {i.sourceMap} {i.sourceName} [{i.sourceClass}] {Path(i.transform)} {B(rb)} vis={i.sourceVisible} hidden={i.sourceHidden}");
            }
            File.WriteAllText(Output + "/mansion_sources.txt", sb.ToString());
        }
    }
}
#endif
