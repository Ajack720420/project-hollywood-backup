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
using L = ProjectHollywood.Gameplay.WhitePartyLayout;

namespace ProjectHollywood.Editor.WhiteParty
{
    /// <summary>
    /// Checks the saved White Party scene the way the match will use it: every checkpoint stands on floor with room for a
    /// player and is reachable on the bots' navmesh (built from collision, doors open) from the crossing, every door can be
    /// walked through both ways, every landmark lands on the navmesh near where WhitePartyLayout puts it, and the subway's
    /// stairs, fare lines, footbridges and tunnel all join up. Writes Recordings/WhiteParty_2026-10-27/validation.txt.
    /// </summary>
    public static class WhitePartyValidation
    {
        static string Out => WhitePartyBuilder.Output;

        [MenuItem("ProjectHollywood/White Party/Validate Saved Level")]
        public static int Run()
        {
            EditorSceneManager.OpenScene(WhitePartyBuilder.ScenePath, OpenSceneMode.Single);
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
                var origin = new Vector3(0f, .05f, 0f);
                if (!NavMesh.SamplePosition(origin, out var o, 1.5f, NavMesh.AllAreas)) failures.Add("The crossing is off the navmesh " + origin);
                var path = new NavMeshPath();
                foreach (Transform m in markers)
                {
                    bool ok = NavMesh.SamplePosition(m.position, out var h, .8f, NavMesh.AllAreas) && BotNavigationWorld.Path(o.position, h.position, path, out _) && path.status == NavMeshPathStatus.PathComplete;
                    float length = 0f; if (ok) for (int i = 1; i < path.corners.Length; i++) length += Vector3.Distance(path.corners[i - 1], path.corners[i]);
                    string line = $"Route {m.name}: {(ok ? "PASS" : "FAIL")}{(ok ? $" {length:F0} m" : "")}"; lines.Add(line); if (!ok) failures.Add(line);
                }
                // The stations' back entrances: from the landing in the station wall to the street must go up their own
                // stair (a few metres), not round by the crossing.
                foreach (Transform m in markers)
                {
                    if (!m.name.StartsWith("SubwayExit_") || !m.name.EndsWith("_landing")) continue;
                    var street = markers.Find(m.name.Replace("_landing", "_street"));
                    bool ok = street && NavMesh.SamplePosition(m.position, out var a, .8f, NavMesh.AllAreas) && NavMesh.SamplePosition(street.position, out var b, .8f, NavMesh.AllAreas) &&
                              BotNavigationWorld.Path(a.position, b.position, path, out _) && path.status == NavMeshPathStatus.PathComplete;
                    float length = 0f; if (ok) for (int i = 1; i < path.corners.Length; i++) length += Vector3.Distance(path.corners[i - 1], path.corners[i]);
                    ok &= length < 12f;
                    string line = $"Back entrance {m.name}: {(ok ? "PASS" : "FAIL")} {length:F1} m"; lines.Add(line); if (!ok) failures.Add(line);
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
            int lights = UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Length;
            long tris = filters.Where(f => f.sharedMesh && f.TryGetComponent<Renderer>(out var r) && r.enabled).Sum(f => (long)f.sharedMesh.GetIndexCount(0) / 3);
            bool trains = UnityEngine.Object.FindFirstObjectByType<SubwayTrainPresenter>() != null, snowfall = UnityEngine.Object.FindFirstObjectByType<SnowfallPresenter>() != null;
            lines.Insert(0, $"White Party: doors {doors.Length}, hiding spots {hides}, vaults {vaults}, pickups {pickups}, receipt markers {interiors} interior + {yards} yard, raid gates {gates.Count}, houses {houses} ({string.Join(", ", HouseLayout.All.Select(h => h.windows.Count + " windows"))}), lights {lights}, renderers {filters.Length}, triangles {tris:N0}, trains {trains}, snowfall {snowfall}");
            if (gates.Count != L.Gates.Length) failures.Add($"Raid gates found {gates.Count}, expected {L.Gates.Length}: {string.Join(" ", gates)}");
            if (interiors + yards < 4) failures.Add("Too few receipt markers");
            if (houses != L.NorthRow.Length + L.SouthRow.Length) failures.Add("HouseLayout found " + houses + " houses");
            if (!trains) failures.Add("No SubwayTrainPresenter in the scene");
            if (!snowfall) failures.Add("No SnowfallPresenter in the scene");
            foreach (var house in HouseLayout.All) if (!MapLandmarks.WhiteParty.InHouseBlock(house.walls.center)) failures.Add($"House {house.name} centre {house.walls.center} is outside InHouseBlock");
            lines.Add("Failures: " + failures.Count);
            lines.AddRange(failures.Select(f => "FAIL " + f));
            Directory.CreateDirectory(Out); File.WriteAllLines(Out + "/validation.txt", lines);
            Debug.Log($"[WhiteParty] validation: {failures.Count} failures; {lines[0]}");
            return failures.Count;
        }

        // Top-down pictures of the navmesh (0.25 m per pixel): street level and the subway level, checkpoints green
        // reached / red failed. Recordings/WhiteParty_2026-10-27/navmesh.png and navmesh_subway.png.
        static void NavPicture(NavMeshTriangulation tri, Transform markers, List<string> failures)
        {
            foreach (var (file, minY, maxY) in new[] { ("navmesh.png", -1.5f, 30f), ("navmesh_subway.png", -9f, -1.5f) })
            {
                const float half = 84f, cell = .25f; int size = Mathf.RoundToInt(half * 2 / cell);
                var px = new Color32[size * size];
                for (int i = 0; i < px.Length; i++) px[i] = new Color32(18, 18, 24, 255);
                for (int t = 0; t < tri.indices.Length; t += 3)
                {
                    Vector3 a = tri.vertices[tri.indices[t]], b = tri.vertices[tri.indices[t + 1]], c = tri.vertices[tri.indices[t + 2]];
                    float my = (a.y + b.y + c.y) / 3f; if (my < minY || my > maxY) continue;
                    float minX = Mathf.Min(a.x, b.x, c.x), maxX = Mathf.Max(a.x, b.x, c.x), minZ = Mathf.Min(a.z, b.z, c.z), maxZ = Mathf.Max(a.z, b.z, c.z);
                    byte shade = (byte)Mathf.Clamp(110 + (my - minY) * 14f, 60, 255);
                    for (float z = minZ; z <= maxZ; z += cell * .5f)
                        for (float x = minX; x <= maxX; x += cell * .5f)
                        {
                            if (!Inside(new Vector2(x, z), new Vector2(a.x, a.z), new Vector2(b.x, b.z), new Vector2(c.x, c.z))) continue;
                            int ix = Mathf.FloorToInt((x + half) / cell), iz = Mathf.FloorToInt((z + half) / cell);
                            if (ix >= 0 && iz >= 0 && ix < size && iz < size) px[iz * size + ix] = new Color32(shade, shade, (byte)Mathf.Min(255, shade + 20), 255);
                        }
                }
                foreach (Transform m in markers)
                {
                    if (m.position.y < minY || m.position.y > maxY) continue;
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
                File.WriteAllBytes(Out + "/" + file, tex.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(tex);
            }
        }

        static bool Inside(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d1 = (p.x - b.x) * (a.y - b.y) - (a.x - b.x) * (p.y - b.y);
            float d2 = (p.x - c.x) * (b.y - c.y) - (b.x - c.x) * (p.y - c.y);
            float d3 = (p.x - a.x) * (c.y - a.y) - (c.x - a.x) * (p.y - a.y);
            bool neg = d1 < 0 || d2 < 0 || d3 < 0, pos = d1 > 0 || d2 > 0 || d3 > 0;
            return !(neg && pos);
        }

        static string Blocker(Vector3 feet)
        {
            var hits = Physics.OverlapCapsule(feet + Vector3.up * .42f, feet + Vector3.up * 1.38f, .38f, ~0, QueryTriggerInteraction.Ignore);
            return string.Join(",", hits.Select(h => h.transform.parent ? h.transform.parent.name + "/" + h.name : h.name).Distinct().Take(3));
        }

        // Each landmark: on the navmesh within reach and at the right height, connected to the crossing; phones and
        // tables also need the booth's / desk's clear box. Failing ones get the nearest good point suggested.
        static void Landmarks(List<string> lines, List<string> failures, Vector3 from)
        {
            var map = MapLandmarks.WhiteParty; var path = new NavMeshPath();
            void Check(string kind, string label, Vector3 p, bool booth)
            {
                bool ok = NavMesh.SamplePosition(p, out var hit, 1.5f, NavMesh.AllAreas) && Mathf.Abs(hit.position.y - p.y) < .8f &&
                          BotNavigationWorld.Path(from, hit.position, path, out _) && path.status == NavMeshPathStatus.PathComplete;
                if (ok && booth) ok = !Physics.CheckBox(hit.position + Vector3.up * 1.25f, new Vector3(.6f, .95f, .6f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
                string line = $"{kind} {label}: {(ok ? "PASS" : "FAIL")} {p:F1}";
                if (!ok)
                {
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

        [MenuItem("ProjectHollywood/White Party/Bake Player Navigation")]
        public static void BakeNavigation()
        {
            const string asset = "Assets/_Project/Resources/Navigation/" + L.Scene + ".asset";
            EditorSceneManager.OpenScene(WhitePartyBuilder.ScenePath, OpenSceneMode.Single);
            var data = BotNavigationWorld.BuildCollisionData() ?? throw new InvalidOperationException("No collision navigation");
            data.name = L.Scene + " collision navigation";
            var saved = AssetDatabase.LoadAssetAtPath<NavMeshData>(asset);
            if (saved) { EditorUtility.CopySerialized(data, saved); UnityEngine.Object.DestroyImmediate(data); EditorUtility.SetDirty(saved); }
            else AssetDatabase.CreateAsset(data, asset);
            AssetDatabase.SaveAssets();
            // Editor play uses the bake only when it is newer than the scene.
            File.SetLastWriteTimeUtc(asset, DateTime.UtcNow);
            Debug.Log("[WhiteParty] baked player navigation " + asset);
        }

        /// <summary>Edit-mode review shots of the saved level (brightness as the game's default setting would show it).</summary>
        [MenuItem("ProjectHollywood/White Party/Capture Review Shots")]
        public static void Capture()
        {
            EditorSceneManager.OpenScene(WhitePartyBuilder.ScenePath, OpenSceneMode.Single);
            string label = Environment.GetEnvironmentVariable("WP_SHOT_LABEL");
            string dir = Out + "/shots" + (string.IsNullOrEmpty(label) ? "" : "_" + label); Directory.CreateDirectory(dir);
            var go = new GameObject("Review camera"); var cam = go.AddComponent<Camera>();
            cam.fieldOfView = 62; cam.nearClipPlane = .1f; cam.farClipPlane = 300; cam.clearFlags = CameraClearFlags.Skybox; cam.allowHDR = true;
            var data = go.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>(); data.renderPostProcessing = true;
            float ambient = RenderSettings.ambientIntensity; RenderSettings.ambientIntensity = ambient * 2.5f;
            // Park the trains where the shots can see them: one standing at PARTY PL, one in the tunnel.
            var presenter = UnityEngine.Object.FindFirstObjectByType<SubwayTrainPresenter>();
            if (presenter != null) PlaceTrainsForShots(presenter);
            var shots = new (string name, Vector3 pos, Vector3 look)[]
            {
                ("01_overview", new Vector3(-62, 60, -74), new Vector3(0, 0, 4)),
                ("02_360th_st_west", new Vector3(-58f, 1.8f, -2.5f), new Vector3(0, 2.5f, 3)),
                ("03_the_crossing", new Vector3(-9f, 2f, -9f), new Vector3(10f, 3f, 10f)),
                ("04_townhouse_front", new Vector3(35f, 1.8f, -3f), new Vector3(35f, 6f, 14f)),
                ("05_townhouse_salon", new Vector3(30f, 2.6f, 15f), new Vector3(25f, 1.4f, 27f)),
                ("06_townhouse_gallery", new Vector3(34f, 2.4f, 14.5f), new Vector3(37.5f, 4f, 24f)),
                ("07_townhouse_lounge", new Vector3(35f, 7f, 15f), new Vector3(24f, 6f, 20f)),
                ("08_roof_terrace", new Vector3(40f, 11.6f, 16f), new Vector3(26f, 10f, 27f)),
                ("09_winter_garden", new Vector3(24f, 2.4f, 33f), new Vector3(42f, 1f, 42f)),
                ("10_brownstones", new Vector3(-38f, 1.8f, 4f), new Vector3(-50f, 5f, 16f)),
                ("11_brownstone_parlour", new Vector3(-27.5f, 2.9f, 14f), new Vector3(-29f, 2.2f, 22f)),
                ("12_brownstone_gardens", new Vector3(-58f, 3f, 37f), new Vector3(-30f, 1f, 28f)),
                ("13_bodega", new Vector3(-12.6f, 1.75f, 10.6f), new Vector3(-21f, 1.2f, 19f)),
                ("14_pizza", new Vector3(-12.6f, 1.75f, -10.4f), new Vector3(-20f, 1.2f, -18f)),
                ("15_laundromat", new Vector3(-24f, 1.75f, -10.4f), new Vector3(-34f, 1.2f, -18f)),
                ("16_subway_stairs", new Vector3(-10.5f, 1.8f, 7.4f), new Vector3(-20f, -3f, 7.4f)),
                ("17_platform_west", new Vector3(-26f, L.PlatformY + 1.7f, 6.4f), new Vector3(-60f, L.PlatformY + 1f, 3f)),
                ("18_platform_east_train", new Vector3(26f, L.PlatformY + 1.7f, -6.6f), new Vector3(60f, L.PlatformY + 1f, -3f)),
                ("19_fare_line", new Vector3(-24.2f, L.PlatformY + 1.7f, 7.6f), new Vector3(-31f, L.PlatformY + .9f, 6f)),
                ("20_tunnel", new Vector3(-20f, L.PlatformY + 1.6f, 4.9f), new Vector3(10f, L.PlatformY + .5f, 0f)),
                ("21_footbridge", new Vector3(-55f, L.PlatformY + 1.7f, 5.5f), new Vector3(-62.4f, L.BridgeDeck, -3f)),
                ("22_park_rink", new Vector3(26f, 2.6f, -20f), new Vector3(42f, 1f, -38f)),
                ("23_park_bandstand", new Vector3(48f, 2.2f, -50f), new Vector3(58f, 2f, -60f)),
                ("24_the_cage", new Vector3(-14f, 2.5f, 48f), new Vector3(-34f, 1f, 60f)),
                ("25_construction", new Vector3(-24f, 2.2f, -48f), new Vector3(-46f, 3f, -60f)),
                ("26_mews_garage", new Vector3(20f, 1.9f, 55f), new Vector3(46f, 1.5f, 64f)),
                ("27_police_gate_west", new Vector3(-58f, 2.2f, 2f), new Vector3(-72f, 2f, 0f)),
                ("28_fire_escape", new Vector3(51.5f, 1.8f, 12f), new Vector3(48.5f, 6f, 24f)),
                ("29_arrival_kerb", new Vector3(22.5f, 1.7f, 1.2f), new Vector3(36f, 1.6f, 8f)),
                ("30_searchlights", new Vector3(6f, 1.7f, -7.5f), new Vector3(35f, 24f, 14f)),
                ("31_step_and_repeat", new Vector3(33.4f, 1.7f, 10.1f), new Vector3(27f, 1.5f, 12.5f)),
                ("32_skyline_cornices", new Vector3(-30f, 1.8f, -3f), new Vector3(-75f, 16f, 12f)),
                ("33_bodega_coolers", new Vector3(-19.6f, 1.6f, 12f), new Vector3(-22f, 1.2f, 15.6f)),
                ("34_pizza_menu", new Vector3(-18.4f, 1.7f, -15.2f), new Vector3(-19f, 2.3f, -21.5f)),
                ("35_back_entrance_west", new Vector3(-57.5f, 1.8f, 3.5f), new Vector3(-62.4f, .3f, 11f)),
                ("36_back_entrance_from_bridge", new Vector3(-62.4f, L.BridgeDeck + 1.7f, 4.5f), new Vector3(-62.4f, L.BridgeDeck + 1.2f, 12f)),
                ("37_back_entrance_park", new Vector3(55.5f, 1.8f, -4.5f), new Vector3(62.4f, .3f, -11.5f)),
            };
            bool fog = RenderSettings.fog;
            foreach (var s in shots)
            {
                bool overview = s.name.Contains("overview");
                RenderSettings.fog = fog && !overview;
                cam.farClipPlane = overview ? 300 : NightLightingRules.FarClip(RenderSettings.fogDensity, 300);
                Shot(cam, dir + "/" + s.name + ".png", s.pos, s.look);
            }
            RenderSettings.fog = fog;
            RenderSettings.ambientIntensity = ambient;
            UnityEngine.Object.DestroyImmediate(go);
            Debug.Log("[WhiteParty] review shots in " + dir);
        }

        static void PlaceTrainsForShots(SubwayTrainPresenter presenter)
        {
            // Eastbound standing at PARTY PL with its doors open; westbound mid-tunnel.
            var stand = SubwayRules.At(SubwayRules.TripTime * .5f + .1f, 1);
            for (double t = 0; t < SubwayRules.Period; t += .25) { var s = SubwayRules.At(t, 1); if (s.phase == SubwayRules.Phase.Dwelling && s.station == 1 && s.doors > .99f) { stand = s; break; } }
            var run = SubwayRules.At(0, -1);
            for (double t = 0; t < SubwayRules.Period; t += .25) { var s = SubwayRules.At(t, -1); if (s.phase == SubwayRules.Phase.Hopping && Mathf.Abs(s.x) < 6f) { run = s; break; } }
            var method = typeof(SubwayTrainPresenter).GetMethod("Place", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            method?.Invoke(presenter, new object[] { 0, stand });
            method?.Invoke(presenter, new object[] { 1, run });
            for (int i = 0; i < presenter.doorLeaves.Length; i++)
                presenter.doorLeaves[i].localPosition = presenter.doorRest[i] + presenter.doorSlides[i] * (i < presenter.doorLeaves.Length / 2 ? stand.doors : 0f);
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
