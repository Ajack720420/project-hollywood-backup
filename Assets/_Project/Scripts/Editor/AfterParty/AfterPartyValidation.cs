#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using ProjectHollywood.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using L = ProjectHollywood.Gameplay.AfterPartyLayout;

namespace ProjectHollywood.Editor.AfterParty
{
    /// <summary>
    /// Checks the saved After-Party scene the way the match will use it: every checkpoint stands on floor with room for a
    /// player, every one is reachable on the bots' navmesh (built from collision, doors open) from Diddy's spawn, every
    /// door can be walked through both ways, and every landmark (phones, stashes, arsenal, signing tables) lands on the
    /// navmesh near where AfterPartyLayout puts it. Writes Recordings/AfterParty_2026-10-26/validation.txt.
    /// </summary>
    public static class AfterPartyValidation
    {
        static string Out => AfterPartyBuilder.Output;

        [MenuItem("ProjectHollywood/After-Party/Validate Saved Level")]
        public static int Run()
        {
            EditorSceneManager.OpenScene(AfterPartyBuilder.ScenePath, OpenSceneMode.Single);
            MapLandmarks.ActiveScene = L.Scene;
            Physics.SyncTransforms();
            var lines = new List<string>(); var failures = new List<string>();
            var markers = GameObject.Find("04 Traversal checkpoints").transform;
            var doors = UnityEngine.Object.FindObjectsByType<DoorInteractable>(FindObjectsSortMode.None);
            var disabled = new List<Collider>();
            foreach (var door in doors) foreach (var c in door.GetComponentsInChildren<Collider>()) if (c.enabled) { disabled.Add(c); c.enabled = false; }
            Physics.SyncTransforms();
            foreach (Transform m in markers)
            {
                var p = m.position;
                bool support = Physics.Raycast(p + Vector3.up * .3f, Vector3.down, out var hit, .8f, ~0, QueryTriggerInteraction.Ignore);
                if (support) p.y = hit.point.y + .04f;
                bool clear = support && GameplayPhysics.CanOccupy(p, 1.8f, .38f, null);
                string line = $"{m.name}: {(clear ? "PASS" : "FAIL")} at {p:F2}{(support ? "" : " (no floor)")}{(clear || !support ? "" : " blocked by " + Blocker(p))}";
                lines.Add(line); if (!clear) failures.Add(line);
            }

            var data = BotNavigationWorld.BuildCollisionData() ?? throw new InvalidOperationException("No navigation from collision");
            var handle = NavMesh.AddNavMeshData(data);
            try
            {
                var tri = NavMesh.CalculateTriangulation();
                lines.Add($"Navmesh: {tri.vertices.Length} vertices, {tri.indices.Length / 3} triangles");
                // Routes start on the Ave at the top of Freak St (the match paths its landmarks from the street too).
                var origin = new Vector3(0f, .05f, 2.5f);
                if (!NavMesh.SamplePosition(origin, out var o, 1.5f, NavMesh.AllAreas)) failures.Add("The Ave is off the navmesh " + origin);
                var path = new NavMeshPath();
                foreach (Transform m in markers)
                {
                    bool ok = NavMesh.SamplePosition(m.position, out var h, .8f, NavMesh.AllAreas) && BotNavigationWorld.Path(o.position, h.position, path, out _) && path.status == NavMeshPathStatus.PathComplete;
                    string line = $"Route {m.name}: {(ok ? "PASS" : "FAIL")}"; lines.Add(line); if (!ok) failures.Add(line);
                }
                Landmarks(lines, failures, o.position);
                NavPicture(tri, markers, failures);
            }
            finally { handle.Remove(); UnityEngine.Object.DestroyImmediate(data); }
            foreach (var c in disabled) c.enabled = true;
            Physics.SyncTransforms();
            DetroitNeighborhoodBuilder.ValidateDoorTraversal(doors, failures);

            var filters = UnityEngine.Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None);
            int missing = filters.Count(f => f.sharedMesh == null);
            int badMats = UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None).Count(r => r.sharedMaterials.Any(m => m == null || m.shader == null || m.shader.name.Contains("InternalError")));
            if (missing > 0 || badMats > 0) failures.Add($"Missing meshes {missing}, invalid materials {badMats}");
            int hides = UnityEngine.Object.FindObjectsByType<HidingSpotInteractable>(FindObjectsSortMode.None).Length;
            int vaults = UnityEngine.Object.FindObjectsByType<VaultObstacle>(FindObjectsSortMode.None).Length;
            int pickups = UnityEngine.Object.FindObjectsByType<WorldItemPickup>(FindObjectsSortMode.None).Length;
            int interiors = Enumerable.Range(1, 16).Count(i => GameObject.Find("Interior_" + i)), yards = Enumerable.Range(1, 16).Count(i => GameObject.Find("Yard_" + i));
            var gates = ReceiptWorldPresenter.FindGates();
            int houses = HouseLayout.All.Count;
            long tris = filters.Where(f => f.sharedMesh && f.TryGetComponent<Renderer>(out var r) && r.enabled).Sum(f => (long)f.sharedMesh.GetIndexCount(0) / 3);
            lines.Insert(0, $"After-Party: doors {doors.Length}, hiding spots {hides}, vaults {vaults}, pickups {pickups}, receipt markers {interiors} interior + {yards} yard, raid gates {gates.Count}, houses {houses}, renderers {filters.Length}, triangles {tris:N0}");
            if (gates.Count != L.Gates.Length) failures.Add($"Raid gates found {gates.Count}, expected {L.Gates.Length}");
            if (interiors + yards < 4) failures.Add("Too few receipt markers");
            if (houses != 6) failures.Add("HouseLayout found " + houses + " houses");
            lines.Add("Failures: " + failures.Count);
            lines.AddRange(failures.Select(f => "FAIL " + f));
            Directory.CreateDirectory(Out); File.WriteAllLines(Out + "/validation.txt", lines);
            Debug.Log($"[AfterParty] validation: {failures.Count} failures; {lines[0]}");
            return failures.Count;
        }

        // A top-down picture of the navmesh (0.25 m per pixel, brighter = higher) with the checkpoints: green reached,
        // red failed. Recordings/AfterParty_2026-10-26/navmesh.png.
        static void NavPicture(NavMeshTriangulation tri, Transform markers, List<string> failures)
        {
            const float half = 84f, cell = .25f; int size = Mathf.RoundToInt(half * 2 / cell);
            var px = new Color32[size * size];
            for (int i = 0; i < px.Length; i++) px[i] = new Color32(18, 18, 24, 255);
            for (int t = 0; t < tri.indices.Length; t += 3)
            {
                Vector3 a = tri.vertices[tri.indices[t]], b = tri.vertices[tri.indices[t + 1]], c = tri.vertices[tri.indices[t + 2]];
                float minX = Mathf.Min(a.x, b.x, c.x), maxX = Mathf.Max(a.x, b.x, c.x), minZ = Mathf.Min(a.z, b.z, c.z), maxZ = Mathf.Max(a.z, b.z, c.z);
                byte shade = (byte)Mathf.Clamp(110 + (a.y + b.y + c.y) / 3f * 40f, 60, 255);
                for (float z = minZ; z <= maxZ; z += cell * .5f)
                    for (float x = minX; x <= maxX; x += cell * .5f)
                    {
                        var p = new Vector2(x, z);
                        if (!Inside(p, new Vector2(a.x, a.z), new Vector2(b.x, b.z), new Vector2(c.x, c.z))) continue;
                        int ix = Mathf.FloorToInt((x + half) / cell), iz = Mathf.FloorToInt((z + half) / cell);
                        if (ix >= 0 && iz >= 0 && ix < size && iz < size) px[iz * size + ix] = new Color32(shade, shade, (byte)Mathf.Min(255, shade + 20), 255);
                    }
            }
            foreach (Transform m in markers)
            {
                bool failed = failures.Any(f => f.Contains(" " + m.name + ":") || f.StartsWith(m.name + ":"));
                var col = failed ? new Color32(255, 40, 40, 255) : new Color32(40, 230, 90, 255);
                int cx = Mathf.FloorToInt((m.position.x + half) / cell), cz = Mathf.FloorToInt((m.position.z + half) / cell);
                for (int dz = -2; dz <= 2; dz++) for (int dx = -2; dx <= 2; dx++)
                {
                    int ix = cx + dx, iz = cz + dz;
                    if (ix >= 0 && iz >= 0 && ix < size && iz < size) px[iz * size + ix] = col;
                }
            }
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false); tex.SetPixels32(px); tex.Apply();
            File.WriteAllBytes(Out + "/navmesh.png", tex.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(tex);
        }

        static bool Inside(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d1 = (p.x - b.x) * (a.y - b.y) - (a.x - b.x) * (p.y - b.y);
            float d2 = (p.x - c.x) * (b.y - c.y) - (b.x - c.x) * (p.y - c.y);
            float d3 = (p.x - a.x) * (c.y - a.y) - (c.x - a.x) * (p.y - a.y);
            bool neg = d1 < 0 || d2 < 0 || d3 < 0, pos = d1 > 0 || d2 > 0 || d3 > 0;
            return !(neg && pos);
        }

        /// <summary>Debug: what collision sits in the dispensary's lobby lanes and doorways (model frame points).</summary>
        public static void ProbeDispensary()
        {
            EditorSceneManager.OpenScene(AfterPartyBuilder.ScenePath, OpenSceneMode.Single);
            Physics.SyncTransforms();
            var lines = new List<string>();
            foreach (var (x, z) in new[] { (-9.3f, -1.5f), (-9.3f, -2.4f), (-9.3f, -5.5f), (-8.6f, -5.5f), (-10f, -5.5f), (-12f, -17.1f), (-17.1f, -20.1f), (-8f, -18.4f), (-8f, -21.7f), (-12.4f, -24.2f), (-4.6f, -.2f) })
            {
                var p = L.Dispensary(x, 0, z);
                var hits = Physics.OverlapCapsule(p + Vector3.up * .45f, p + Vector3.up * 1.4f, .42f, ~0, QueryTriggerInteraction.Ignore);
                lines.Add($"model ({x},{z}) world {p:F2}: " + string.Join(", ", hits.Select(h => (h.transform.parent ? h.transform.parent.name + "/" : "") + h.name + "[" + h.GetType().Name + "]")));
            }
            var vault = UnityEngine.Object.FindObjectsByType<DoorInteractable>(FindObjectsSortMode.None).FirstOrDefault(d => d.name.Contains("VaultDoor"));
            if (vault)
            {
                lines.Add($"vault door root {vault.transform.position:F2} yaw {vault.transform.eulerAngles.y:F0} open {vault.openAngleYaw} box {((BoxCollider)vault.blockingCollider).center:F2}/{((BoxCollider)vault.blockingCollider).size:F2}");
                vault.hingePivot.localRotation = Quaternion.Euler(0, vault.openAngleYaw, 0); Physics.SyncTransforms();
                for (float x = -15.8f; x >= -18.8f; x -= .25f)
                {
                    var p = L.Dispensary(x, 0, -20.14f);
                    var hits = Physics.OverlapCapsule(p + Vector3.up * .45f, p + Vector3.up * 1.4f, .38f, ~0, QueryTriggerInteraction.Ignore);
                    lines.Add($"vault open, model x {x:F2}: " + string.Join(", ", hits.Select(h => (h.transform.parent ? h.transform.parent.name + "/" : "") + h.name)));
                }
            }
            var data = BotNavigationWorld.BuildCollisionData(); var handle = NavMesh.AddNavMeshData(data);
            try
            {
                var lobby = L.Dispensary(-4.6f, 0, -3.6f);
                NavMesh.SamplePosition(lobby, out var from, 1f, NavMesh.AllAreas);
                foreach (var (x, z) in new[] { (-7.5f, -5.5f), (-8.6f, -5.5f), (-9.3f, -5.5f), (-10f, -5.5f), (-11f, -5.5f), (-12f, -6.5f), (-14f, -9.3f), (-7.5f, -2.4f), (-10f, -2.4f), (-12f, -2.6f) })
                {
                    var p = L.Dispensary(x, 0, z);
                    bool on = NavMesh.SamplePosition(p, out var hit, 2f, NavMesh.AllAreas);
                    var path = new NavMeshPath(); bool reach = on && NavMesh.CalculatePath(from.position, hit.position, NavMesh.AllAreas, path);
                    lines.Add($"nav model ({x},{z}): {(on ? $"nearest {hit.position:F2} d={Vector3.Distance(p, hit.position):F2}" : "none")} path={(reach ? path.status.ToString() : "-")}");
                }
            }
            finally { handle.Remove(); UnityEngine.Object.DestroyImmediate(data); }
            File.WriteAllLines(Out + "/probe.txt", lines);
        }

        static string Blocker(Vector3 feet)
        {
            var hits = Physics.OverlapCapsule(feet + Vector3.up * .42f, feet + Vector3.up * 1.38f, .38f, ~0, QueryTriggerInteraction.Ignore);
            return string.Join(",", hits.Select(h => h.transform.parent ? h.transform.parent.name + "/" + h.name : h.name).Distinct().Take(3));
        }

        // Each landmark: on the navmesh within reach and at the right height, connected to the street; phones also need the
        // booth's clear box. Failing ones get the nearest good point suggested.
        static void Landmarks(List<string> lines, List<string> failures, Vector3 from)
        {
            var map = MapLandmarks.AfterParty; var path = new NavMeshPath();
            void Check(string kind, string label, Vector3 p, bool booth)
            {
                bool ok = NavMesh.SamplePosition(p, out var hit, 1.5f, NavMesh.AllAreas) && Mathf.Abs(hit.position.y - p.y) < .8f &&
                          BotNavigationWorld.Path(from, hit.position, path, out _) && path.status == NavMeshPathStatus.PathComplete;
                if (ok && booth) ok = !Physics.CheckBox(hit.position + Vector3.up * 1.25f, new Vector3(.6f, .95f, .6f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
                string line = $"{kind} {label}: {(ok ? "PASS" : "FAIL")} {p:F1}";
                if (!ok)
                {
                    // Suggest the nearest clear navmesh point within 4 m.
                    for (float r = .5f; r <= 4f && !ok; r += .5f)
                        for (int a = 0; a < 16 && !ok; a++)
                        {
                            var c = p + Quaternion.Euler(0, a * 22.5f, 0) * Vector3.forward * r;
                            if (NavMesh.SamplePosition(c, out var h2, .5f, NavMesh.AllAreas) && Mathf.Abs(h2.position.y - p.y) < .8f &&
                                (!booth || !Physics.CheckBox(h2.position + Vector3.up * 1.25f, new Vector3(.6f, .95f, .6f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore)))
                            { line += $" -> try {h2.position:F2}"; ok = true; }
                        }
                    failures.Add(line); ok = false;
                }
                lines.Add(line);
            }
            foreach (var s in map.phones) Check("Phone", s.label, s.position, true);
            foreach (var s in map.stashes) Check("Stash", s.label, s.position, false);
            foreach (var s in map.arsenal) Check("Arsenal", s.label, s.position, false);
            foreach (var t in map.dealTables) Check("Table", t.label, t.position, true);
        }

        [MenuItem("ProjectHollywood/After-Party/Bake Player Navigation")]
        public static void BakeNavigation()
        {
            const string asset = "Assets/_Project/Resources/Navigation/" + L.Scene + ".asset";
            EditorSceneManager.OpenScene(AfterPartyBuilder.ScenePath, OpenSceneMode.Single);
            var data = BotNavigationWorld.BuildCollisionData() ?? throw new InvalidOperationException("No collision navigation");
            data.name = L.Scene + " collision navigation";
            var saved = AssetDatabase.LoadAssetAtPath<NavMeshData>(asset);
            if (saved) { EditorUtility.CopySerialized(data, saved); UnityEngine.Object.DestroyImmediate(data); EditorUtility.SetDirty(saved); }
            else AssetDatabase.CreateAsset(data, asset);
            AssetDatabase.SaveAssets();
            // Editor play uses the bake only when it is newer than the scene.
            File.SetLastWriteTimeUtc(asset, DateTime.UtcNow);
            Debug.Log("[AfterParty] baked player navigation " + asset);
        }

        /// <summary>Edit-mode review shots of the saved level (brightness as the game's default setting would show it).</summary>
        [MenuItem("ProjectHollywood/After-Party/Capture Review Shots")]
        public static void Capture()
        {
            EditorSceneManager.OpenScene(AfterPartyBuilder.ScenePath, OpenSceneMode.Single);
            string dir = Out + "/shots"; Directory.CreateDirectory(dir);
            var go = new GameObject("Review camera"); var cam = go.AddComponent<Camera>();
            cam.fieldOfView = 62; cam.nearClipPlane = .1f; cam.farClipPlane = 300; cam.clearFlags = CameraClearFlags.Skybox; cam.allowHDR = true;
            var data = go.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>(); data.renderPostProcessing = true;
            // The game's brightness setting (2.5) scales the scene ambient; do the same for the stills.
            float ambient = RenderSettings.ambientIntensity; RenderSettings.ambientIntensity = ambient * 2.5f;
            var shots = new (string name, Vector3 pos, Vector3 look)[]
            {
                ("01_overview", new Vector3(-62, 58, -74), new Vector3(0, 0, 4)),
                ("02_hexleaf_ave_west", new Vector3(-45, 1.8f, -2.5f), new Vector3(10, 2, 3)),
                ("03_hexleaf_storefront", L.Dispensary(-4f, 1.7f, 9f), L.Dispensary(-6f, 2.2f, 0f)),
                ("04_hexleaf_sales_floor", L.Dispensary(-4.5f, 1.65f, -9f), L.Dispensary(-20f, 1.2f, -8f)),
                ("05_hexleaf_vault", L.Dispensary(-17.8f, 1.6f, -20.1f), L.Dispensary(-24f, 1f, -21f)),
                ("06_freak_st", new Vector3(1.5f, 1.8f, -9f), new Vector3(-2, 1.5f, -45)),
                ("07_house_interior", new Vector3(-17.2f, 2.1f, -16.8f), new Vector3(-23.5f, 1.5f, -20.5f)),
                ("08_salvage_maze", new Vector3(-30f, 1.7f, 20f), new Vector3(-45f, 1.2f, 34f)),
                ("09_salvage_crane", new Vector3(-36f, 6f, 38f), new Vector3(-47f, 3f, 50f)),
                ("10_party_lot", new Vector3(4f, 2.2f, 14f), new Vector3(4f, 2.5f, 50f)),
                ("11_party_stage", new Vector3(12f, 2.5f, 40f), new Vector3(2f, 2f, 52f)),
                ("12_courts", new Vector3(40f, 2f, -20f), new Vector3(55f, 1.5f, -38f)),
                ("13_garden", new Vector3(-40f, 2f, -14f), new Vector3(-54f, 1f, -38f)),
                ("14_woods_trail", new Vector3(-71.5f, 1.7f, -20f), new Vector3(-71.5f, 1.3f, 10f)),
                ("15_raid_gate_south", new Vector3(0f, 2f, -66f), new Vector3(0f, 2f, -80f)),
                ("16_party_house_yard", new Vector3(42f, 7f, -9f), new Vector3(29f, 0f, -18f)),
                ("17_ranch_fronts", new Vector3(4f, 1.8f, -24f), new Vector3(-16f, 2.5f, -36f)),
                ("18_villa_front", new Vector3(-3f, 2f, -10f), new Vector3(18f, 3f, -18f)),
                ("19_freakwood_hills", new Vector3(4f, 1.8f, 22f), new Vector3(4f, 9f, 100f)),
                ("20_freak_st_billboard", new Vector3(1.5f, 1.8f, -30f), new Vector3(-8f, 6f, 12f)),
                ("21_villa_pool_party", new Vector3(37f, 8.5f, -31f), new Vector3(29.5f, .5f, -17.5f)),
                ("22_ave_east_billboard", new Vector3(18f, 1.8f, -2.5f), new Vector3(62f, 8f, 14f)),
                ("23_corner_signs", new Vector3(3.5f, 1.7f, -12f), new Vector3(6.3f, 2.4f, -6.45f)),
            };
            bool fog = RenderSettings.fog;
            foreach (var s in shots)
            {
                // The night director's fog-limited draw distance (NightLightingRules.FarClip) in play; the overview sees it all.
                bool overview = s.name.Contains("overview");
                RenderSettings.fog = fog && !overview;
                cam.farClipPlane = overview ? 300 : NightLightingRules.FarClip(RenderSettings.fogDensity, 300);
                Shot(cam, dir + "/" + s.name + ".png", s.pos, s.look);
            }
            RenderSettings.fog = fog;
            RenderSettings.ambientIntensity = ambient;
            UnityEngine.Object.DestroyImmediate(go);
            Debug.Log("[AfterParty] review shots in " + dir);
        }

        static void Shot(Camera cam, string file, Vector3 pos, Vector3 look)
        {
            cam.transform.position = pos; cam.transform.LookAt(look);
            var rt = new RenderTexture(1600, 900, 24, RenderTextureFormat.DefaultHDR); cam.targetTexture = rt;
            for (int i = 0; i < 3; i++) RenderPipeline.SubmitRenderRequest(cam, new RenderPipeline.StandardRequest { destination = rt });
            var ldr = RenderTexture.GetTemporary(1600, 900, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(rt, ldr);
            var old = RenderTexture.active; RenderTexture.active = ldr;
            var img = new Texture2D(1600, 900, TextureFormat.RGB24, false); img.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); img.Apply();
            File.WriteAllBytes(file, img.EncodeToPNG());
            RenderTexture.active = old; cam.targetTexture = null; RenderTexture.ReleaseTemporary(ldr); rt.Release();
            UnityEngine.Object.DestroyImmediate(rt); UnityEngine.Object.DestroyImmediate(img);
        }
    }
}
#endif
