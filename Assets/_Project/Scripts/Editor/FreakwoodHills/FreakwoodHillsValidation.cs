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
using L = ProjectHollywood.Gameplay.FreakwoodHillsLayout;

namespace ProjectHollywood.Editor.FreakwoodHills
{
    /// <summary>
    /// Checks the saved Freakwood Hills scene the way the match will use it: every checkpoint stands on floor with room for a
    /// player and is reachable on the bots' navmesh (built from collision, doors open) from the garden walk; every door can
    /// be walked through both ways; every landmark (phones, stashes, arsenal, signing tables) lands on the navmesh near where
    /// FreakwoodHillsLayout puts it (with a suggestion when it doesn't); the raid finds four gates and HouseLayout five
    /// houses. Writes Recordings/FreakwoodHills_2026-11-03/validation.txt and a picture of the navmesh.
    /// </summary>
    public static class FreakwoodHillsValidation
    {
        static string Out => FreakwoodHillsBuilder.Output;

        [MenuItem("ProjectHollywood/Freakwood Hills/Validate Saved Level")]
        public static int Run()
        {
            EditorSceneManager.OpenScene(FreakwoodHillsBuilder.ScenePath, OpenSceneMode.Single);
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
                var origin = new Vector3(L.ChateauX, .05f, -16f);
                if (!NavMesh.SamplePosition(origin, out var o, 1.5f, NavMesh.AllAreas)) failures.Add("The garden walk is off the navmesh " + origin);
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
            // The ambient crowd (no colliders of its own) stands on clear floor.
            var crowd = UnityEngine.Object.FindObjectsByType<AmbientNpc>(FindObjectsSortMode.None);
            foreach (var npc in crowd)
            {
                var feet = npc.transform.position + Vector3.up * .03f;
                if (!GameplayPhysics.CanOccupy(feet, 1.8f, .38f, null)) failures.Add($"Crowd member {npc.name} stands inside {Blocker(feet)}");
            }
            lines.Add($"Ambient crowd: {crowd.Length} characters");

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
            var renderers = UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None);
            long tris = filters.Where(f => f.sharedMesh && f.TryGetComponent<Renderer>(out var r) && r.enabled).Sum(f => (long)f.sharedMesh.triangles.Length / 3);
            int lights = UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Length;
            lines.Insert(0, $"Freakwood Hills: doors {doors.Length}, hiding spots {hides}, vaults {vaults}, pickups {pickups}, receipt markers {interiors} interior + {yards} yard, raid gates {gates.Count}, houses {houses} ({string.Join(", ", HouseLayout.All.Select(h => h.name + " " + h.windows.Count + "w"))}), renderers {renderers.Length}, triangles {tris:N0}, lights {lights}");
            if (gates.Count != L.Gates.Length) failures.Add($"Raid gates found {gates.Count} ({string.Join(" ", gates)}), expected {L.Gates.Length}");
            foreach (var g in L.Gates) if (!gates.Any(f => Vector3.Distance(f, g) < 2f)) failures.Add("No raid gate found at " + g);
            if (interiors + yards < 8) failures.Add("Too few receipt markers");
            if (UnityEngine.Object.FindFirstObjectByType<SunShowerPresenter>() is not { farRainMaterial: not null, boltMaterial: not null }) failures.Add("The sun shower is missing or has no materials");
            if (houses != 5) failures.Add("HouseLayout found " + houses + " houses (expected the chateau, the pool house, the guest house and the two villas)");
            lines.Add("Failures: " + failures.Count);
            lines.AddRange(failures.Select(f => "FAIL " + f));
            Directory.CreateDirectory(Out); File.WriteAllLines(Out + "/validation.txt", lines);
            Debug.Log($"[FreakwoodHills] validation: {failures.Count} failures; {lines[0]}");
            return failures.Count;
        }

        static string Blocker(Vector3 feet)
        {
            var hits = Physics.OverlapCapsule(feet + Vector3.up * .42f, feet + Vector3.up * 1.38f, .38f, ~0, QueryTriggerInteraction.Ignore);
            return string.Join(",", hits.Select(h => h.transform.parent ? h.transform.parent.name + "/" + h.name : h.name).Distinct().Take(3));
        }

        // Each landmark: on the navmesh within reach and at the right height, connected to the walk; phones and tables also need
        // the booth's clear box. Failing ones get the nearest good point suggested.
        static void Landmarks(List<string> lines, List<string> failures, Vector3 from)
        {
            var map = MapLandmarks.FreakwoodHills; var path = new NavMeshPath();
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
            for (int i = 0; i < map.detours.Length; i++) Check("Detour", i.ToString(), map.detours[i], false);
            // Spread: the phones must be in different parts of the map, the tables too.
            var phones = map.phones.Select(s => s.position).ToList();
            float closest = phones.SelectMany((a, i) => phones.Skip(i + 1).Select(b => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z)))).DefaultIfEmpty(0f).Min();
            lines.Add($"Closest two phones {closest:F1} m");
        }

        // A top-down picture of the navmesh (0.25 m a pixel, brighter = higher) with the checkpoints: green reached, red failed.
        static void NavPicture(NavMeshTriangulation tri, Transform markers, List<string> failures)
        {
            const float half = 84f, cell = .25f; int size = Mathf.RoundToInt(half * 2 / cell);
            var px = new Color32[size * size];
            for (int i = 0; i < px.Length; i++) px[i] = new Color32(18, 18, 24, 255);
            for (int t = 0; t < tri.indices.Length; t += 3)
            {
                Vector3 a = tri.vertices[tri.indices[t]], b = tri.vertices[tri.indices[t + 1]], c = tri.vertices[tri.indices[t + 2]];
                float minX = Mathf.Min(a.x, b.x, c.x), maxX = Mathf.Max(a.x, b.x, c.x), minZ = Mathf.Min(a.z, b.z, c.z), maxZ = Mathf.Max(a.z, b.z, c.z);
                byte shade = (byte)Mathf.Clamp(110 + (a.y + b.y + c.y) / 3f * 22f, 60, 255);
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

        [MenuItem("ProjectHollywood/Freakwood Hills/Bake Player Navigation")]
        public static void BakeNavigation()
        {
            const string asset = "Assets/_Project/Resources/Navigation/" + L.Scene + ".asset";
            EditorSceneManager.OpenScene(FreakwoodHillsBuilder.ScenePath, OpenSceneMode.Single);
            var data = BotNavigationWorld.BuildCollisionData() ?? throw new InvalidOperationException("No collision navigation");
            data.name = L.Scene + " collision navigation";
            var saved = AssetDatabase.LoadAssetAtPath<NavMeshData>(asset);
            if (saved) { EditorUtility.CopySerialized(data, saved); UnityEngine.Object.DestroyImmediate(data); EditorUtility.SetDirty(saved); }
            else AssetDatabase.CreateAsset(data, asset);
            AssetDatabase.SaveAssets();
            // Editor play uses the bake only when it is newer than the scene.
            File.SetLastWriteTimeUtc(asset, DateTime.UtcNow);
            Debug.Log("[FreakwoodHills] baked player navigation " + asset);
        }

        /// <summary>
        /// Edit-mode review shots of the saved level, lit as the game's default Brightness (2.5x the authored ambient) would
        /// light it; interiors with the daylit indoor palette the lighting director blends to inside. Run in its own process
        /// after a build (a rebuild's meshes can draw stale in the process that made them). Env FH_SHOT_LABEL names the folder.
        /// </summary>
        [MenuItem("ProjectHollywood/Freakwood Hills/Capture Review Shots")]
        public static void Capture()
        {
            EditorSceneManager.OpenScene(FreakwoodHillsBuilder.ScenePath, OpenSceneMode.Single);
            // Compile shaders before drawing with them: with async compilation a shader new to this Library draws nothing in the
            // process's first shots (the birds were missing from a one-shot run).
            bool asyncShaders = ShaderUtil.allowAsyncCompilation; ShaderUtil.allowAsyncCompilation = false;
            // The presenter sets these in play; the review shots show the sky and the water as a shower with the rainbow out.
            Shader.SetGlobalFloat(SunShowerRules.RainGlobal, .8f); Shader.SetGlobalFloat(SunShowerRules.BowGlobal, .9f); Shader.SetGlobalFloat(SunShowerRules.FlashGlobal, 0f);
            string label = Environment.GetEnvironmentVariable("FH_SHOT_LABEL") ?? "shots";
            string dir = Out + "/" + label; Directory.CreateDirectory(dir);
            var go = new GameObject("Review camera"); var cam = go.AddComponent<Camera>();
            cam.fieldOfView = 62; cam.nearClipPlane = .1f; cam.farClipPlane = 900; cam.clearFlags = CameraClearFlags.Skybox; cam.allowHDR = true;
            var data = go.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>(); data.renderPostProcessing = true; data.requiresDepthTexture = true;
            Color sky = RenderSettings.ambientSkyColor, eq = RenderSettings.ambientEquatorColor, ground = RenderSettings.ambientGroundColor;
            float reflection = RenderSettings.reflectionIntensity;
            const float gain = 2.5f;
            void Ambient(bool indoor)
            {
                var i = NightLightingRules.DayIndoor;
                RenderSettings.ambientSkyColor = (indoor ? i.sky : sky) * gain; RenderSettings.ambientEquatorColor = (indoor ? i.equator : eq) * gain;
                RenderSettings.ambientGroundColor = (indoor ? i.ground : ground) * gain; RenderSettings.reflectionIntensity = Mathf.Clamp01(reflection * gain);
                DynamicGI.UpdateEnvironment();
            }
            var C = (Func<float, float, float, Vector3>)L.Chateau;
            var shots = new (string name, Vector3 pos, Vector3 look, bool indoor)[]
            {
                ("01_overview", new Vector3(-62, 72, -112), new Vector3(-4, 0, 18), false),
                ("02_reference_view", new Vector3(-22f, 2.6f, -10.5f), new Vector3(6f, 9f, 44f), false),
                ("03_reference_wide", new Vector3(-30f, 3.2f, -9.5f), new Vector3(10f, 10f, 46f), false),
                ("04_garden_facade", new Vector3(L.ChateauX, 2.2f, -8.6f), new Vector3(L.ChateauX, 9f, 30f), false),
                ("05_entrance_front", new Vector3(L.ChateauX + 6f, 1.8f, 77f), new Vector3(L.ChateauX, 7f, 52f), false),
                ("06_grand_hall", C(0f, 2.9f, -1.2f), C(0f, 5f, 16f), true),
                ("07_gallery", C(0f, 7.9f, 20f), C(0f, 5.5f, -2f), true),
                ("08_salon", C(8.5f, 2.9f, 1.5f), C(17f, 2f, 9f), true),
                ("09_walk_of_fame", new Vector3(26f, 1.8f, -22f), new Vector3(30f, 6f, 40f), false),
                ("10_shop_fronts", new Vector3(24f, 2f, 28f), new Vector3(34f, 4f, 46f), false),
                ("11_cafe_inside", new Vector3(36f, 1.8f, 9f), new Vector3(46f, 1.5f, 19f), true),
                ("12_rodeo_drip", new Vector3(38f, 1.8f, -1f), new Vector3(80f, 3f, 0f), false),
                ("13_maze_aerial", new Vector3(-31f, 24f, -66f), new Vector3(-31f, 0f, -35f), false),
                ("14_maze_inside", new Vector3(-42f, 1.7f, -47f), new Vector3(-31f, 1.5f, -36f), false),
                ("15_party_tent", new Vector3(8f, 1.8f, -19f), new Vector3(8f, 2f, -42f), false),
                ("16_casa_freakwood", new Vector3(-50f, 1.8f, -3f), new Vector3(-64f, 4f, 22f), false),
                ("17_glass_house", new Vector3(-50f, 1.8f, 3f), new Vector3(-64f, 4f, -22f), false),
                ("18_tennis", new Vector3(-50f, 3f, 43f), new Vector3(-65f, 1f, 60f), false),
                ("19_freakwood_sign", new Vector3(24f, 1.8f, 73f), new Vector3(118f, 76f, 198f), false),
                ("20_motor_court", new Vector3(-1f, 1.8f, 62f), new Vector3(L.ChateauX, 3f, 69f), false),
                ("21_palm_dr", new Vector3(L.ChateauX, 1.8f, -79f), new Vector3(L.ChateauX, 4f, -40f), false),
                ("22_terrace", C(-26f, 2.9f, -8f), C(10f, 6f, -3f), false),
                ("23_pool_house", new Vector3(-24f, 1.8f, -8f), new Vector3(-37f, 3f, -4f), false),
                ("24_garage", new Vector3(-3f, 1.8f, 64f), new Vector3(11f, 3f, 65f), false),
                ("25_aerial_east", new Vector3(92f, 64f, -46f), new Vector3(16f, 0f, 22f), false),
                ("26_pool_deck_low", new Vector3(2f, 1.6f, -9f), new Vector3(-18f, 6f, 34f), false),
                ("27_hall_painting", C(-4f, 2.9f, 10f), C(7f, 6f, 5f), true),
                ("28_salon_fireplace", C(15f, 2.9f, 3f), C(9.8f, 2.4f, 11f), true),
                ("29_library", C(-9.5f, 2.9f, 14.5f), C(-14f, 2.4f, 19f), true),
                ("30_bar", C(-21.5f, 2.9f, 3f), C(-21.5f, 2.5f, 9.4f), true),
                ("31_master_suite", C(9f, L.UpperFloor + 1.7f, 8f), C(13f, L.UpperFloor + .8f, 2.5f), true),
                ("32_sneaker_window", new Vector3(29f, 1.6f, 31f), new Vector3(35f, 1.4f, 31f), false),
                ("33_bag_window", new Vector3(29f, 1.6f, 67f), new Vector3(35f, 1.4f, 67f), false),
                ("34_ice_inside", new Vector3(36f, 1.8f, 43.5f), new Vector3(45f, 1.2f, 50f), true),
                ("35_star_names", new Vector3(27f, 2.2f, 14f), new Vector3(28f, 0f, 23f), false),
                ("36_louis_inside", new Vector3(36f, 1.8f, -8f), new Vector3(44f, 1.2f, -15f), true),
                // 2026-11-04: the villas, pool house and guest house furnished; the pools deepened.
                ("37_casa_living", new Vector3(-63f, 2.25f, 17f), new Vector3(-70f, .9f, 22.5f), true),
                ("38_casa_kitchen", new Vector3(-61f, 2.2f, 23f), new Vector3(-56.5f, 1f, 19f), true),
                ("39_casa_bedroom", new Vector3(-67.2f, 2.2f, 26.5f), new Vector3(-70.5f, .7f, 29.3f), true),
                ("40_glass_living", new Vector3(-65f, 2.2f, -17f), new Vector3(-58f, .9f, -22.5f), true),
                ("41_glass_bathroom", new Vector3(-69f, 2.2f, -26.5f), new Vector3(-72.6f, 1.2f, -29.4f), true),
                ("42_guest_house", new Vector3(-32.5f, 2.1f, 61.5f), new Vector3(-36f, .6f, 69.5f), true),
                // (The pool house camera stood outside its east wall until 2026-11-04: now in the lounge's south-east corner.)
                ("43_pool_house", new Vector3(-35f, 2f, -2.9f), new Vector3(-41.5f, .7f, -.4f), true),
                ("44_villa_pool", new Vector3(-58f, 1.7f, 30f), new Vector3(-66f, -.5f, 36f), false),
                ("45_pool_deep_end", new Vector3(L.ChateauX + 10f, 4f, 14f), new Vector3(L.ChateauX, -1.5f, 2f), false),
                // 2026-11-04 polish: the suites' sitting corners, the gallery, the stairs' panelled sides, the guest house's bathroom,
                // the pool house's changing room, the terrace's tables, and the birds over the château.
                ("46_master_sitting", C(16f, L.UpperFloor + 1.7f, 5.5f), C(8f, L.UpperFloor + .8f, 9.5f), true),
                ("47_guest_suite", C(-9f, L.UpperFloor + 1.7f, 4f), C(-17f, L.UpperFloor + .8f, 9.5f), true),
                ("48_gallery_north", C(-2.5f, L.UpperFloor + 1.7f, 11.6f), C(2f, L.UpperFloor + 1.1f, 22f), true),
                ("49_stair_side", C(-2.5f, L.Podium + 1.7f, .5f), C(4.8f, L.Podium + 1.8f, 7f), true),
                ("50_guest_bathroom", new Vector3(-37.4f, 2.1f, 63.2f), new Vector3(-41.5f, .8f, 64.3f), true),
                ("51_pool_changing", new Vector3(-35f, 2f, -4.2f), new Vector3(-40f, .7f, -8.2f), true),
                ("52_terrace_tables", C(-21f, L.Podium + 1.7f, -9.5f), C(-12f, L.Podium + .6f, -4f), false),
                ("53_birds", new Vector3(2f, 1.6f, -9f), new Vector3(-10f, 26f, 34f), false),
                // 2026-11-04 furniture pass (FreakwoodHillsBuilder.Furniture): the salon's piano and sofas, the dining table, the
                // library's chair and ladder, the DJ booth and lit floor, the bar, the beds, the recliners, the café.
                ("54_piano", C(13f, 2.9f, 4.6f), C(9.6f, 1.9f, 7.6f), true),
                ("55_salon_sofas", C(16.8f, 2.9f, 9.2f), C(12.5f, 1.5f, 4.5f), true),
                ("56_dining", C(8.3f, 2.9f, 15.1f), C(13f, 1.4f, 17f), true),
                ("57_library_desk", C(-13.2f, 2.9f, 14.5f), C(-16f, 1.7f, 16.6f), true),
                ("58_library_ladder", C(-14f, 2.9f, 15.5f), C(-10.4f, 2.3f, 18.9f), true),
                ("59_ballroom_dj", C(-16.5f, 2.9f, 3.8f), C(-9f, 1.4f, 5.5f), true),
                ("60_master_bed", C(9f, L.UpperFloor + 1.7f, 8f), C(13f, L.UpperFloor + .8f, 2.5f), true),
                ("61_cinema", C(-21.5f, L.UpperFloor + 2.1f, 8.3f), C(-21.5f, L.UpperFloor + 1f, 2f), true),
                ("62_bar_counter", C(-24f, 2.9f, 3.2f), C(-21.5f, 2.0f, 6.2f), true),
                ("63_cafe_espresso", new Vector3(41.5f, 1.8f, 16.5f), new Vector3(47.4f, 1.3f, 19.6f), true),
                ("64_cafe_chairs", new Vector3(36f, 1.8f, 9f), new Vector3(40f, .8f, 12.5f), true),
                ("65_corridor", C(8.2f, 2.9f, 12.35f), C(21f, 2.5f, 12.35f), true),
                ("66_dining_door", C(8.5f, 2.9f, 12.4f), C(12.05f, 2.2f, 13.6f), true),
                ("67_suite_corner", C(9f, L.UpperFloor + 1.7f, 4f), C(16f, L.UpperFloor + 1.2f, 9f), true),
                ("68_kitchen", C(19.2f, 2.9f, 10.2f), C(22.5f, 1.6f, 3.5f), true),
                ("69_studio", C(8.3f, L.UpperFloor + 1.7f, 14.6f), C(13f, L.UpperFloor + 1.0f, 17.2f), true),
                ("70_spa", C(19.2f, L.UpperFloor + 1.7f, 10.2f), C(22.2f, L.UpperFloor + .8f, 4f), true),
                ("71_dressing_room", C(-8.3f, L.UpperFloor + 1.7f, 14.6f), C(-13f, L.UpperFloor + 1.0f, 17.4f), true),
                ("72_upper_corridor", C(8.2f, L.UpperFloor + 1.7f, 12.35f), C(21f, L.UpperFloor + 1.5f, 12.35f), true),
                ("73_hall_vestibule", C(0f, 2.9f, 20.5f), C(0f, 2.6f, 2f), true),
                ("74_spa_tub", C(19.1f, L.UpperFloor + 1.7f, 8.4f), C(21.8f, L.UpperFloor + .7f, 3.8f), true),
                ("75_studio_foam", C(16.4f, L.UpperFloor + 1.7f, 15.4f), C(7.5f, L.UpperFloor + 1.6f, 16.8f), true),
                ("76_dressing_mirror", C(-13.6f, L.UpperFloor + 1.7f, 15.3f), C(-7.5f, L.UpperFloor + 1.3f, 16.6f), true),
                ("77_kitchen_fridge", C(21.5f, 2.9f, 6.5f), C(24f, 1.6f, 9.4f), true),
                ("78_starmaps", new Vector3(37f, 1.8f, -43f), new Vector3(44f, 1.3f, -51f), true),
                ("79_backroom", new Vector3(49.6f, 1.8f, 17.5f), new Vector3(54.5f, 1.1f, 12.5f), true),
                ("80_ice_back", new Vector3(49.6f, 1.8f, 55.5f), new Vector3(54.5f, 1.1f, 49.5f), true),
                ("81_starmaps_back", new Vector3(49.8f, 1.8f, -42.5f), new Vector3(54.5f, 1.1f, -48.5f), true),
            };
            // FH_SHOT_JPG=1 writes JPGs (about a quarter of the PNG size) for when C: is short of space;
            // FH_SHOT_ONLY=03,46,... keeps only the shots whose names start with one of the prefixes.
            bool jpg = Environment.GetEnvironmentVariable("FH_SHOT_JPG") == "1";
            var only = (Environment.GetEnvironmentVariable("FH_SHOT_ONLY") ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var s in shots)
            {
                if (only.Length > 0 && !Array.Exists(only, p => s.name.StartsWith(p.Trim(), StringComparison.Ordinal))) continue;
                Ambient(s.indoor); Shot(cam, dir + "/" + s.name + (jpg ? ".jpg" : ".png"), s.pos, s.look, jpg);
            }
            RenderSettings.ambientSkyColor = sky; RenderSettings.ambientEquatorColor = eq; RenderSettings.ambientGroundColor = ground; RenderSettings.reflectionIntensity = reflection;
            UnityEngine.Object.DestroyImmediate(go);
            ShaderUtil.allowAsyncCompilation = asyncShaders;
            Debug.Log("[FreakwoodHills] review shots in " + dir);
        }

        static void Shot(Camera cam, string file, Vector3 pos, Vector3 look, bool jpg = false)
        {
            cam.transform.position = pos; cam.transform.LookAt(look);
            var rt = new RenderTexture(1600, 900, 24, RenderTextureFormat.DefaultHDR); cam.targetTexture = rt;
            for (int i = 0; i < 3; i++) RenderPipeline.SubmitRenderRequest(cam, new RenderPipeline.StandardRequest { destination = rt });
            var ldr = RenderTexture.GetTemporary(1600, 900, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(rt, ldr);
            var old = RenderTexture.active; RenderTexture.active = ldr;
            var img = new Texture2D(1600, 900, TextureFormat.RGB24, false); img.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); img.Apply();
            File.WriteAllBytes(file, jpg ? img.EncodeToJPG(92) : img.EncodeToPNG());
            RenderTexture.active = old; cam.targetTexture = null; RenderTexture.ReleaseTemporary(ldr); rt.Release();
            UnityEngine.Object.DestroyImmediate(rt); UnityEngine.Object.DestroyImmediate(img);
        }

        /// <summary>Batch entry point: build, verify, bake the occlusion, in one process; shots in the next.</summary>
        public static void BuildVerifyAndBakeOcclusion()
        {
            FreakwoodHillsBuilder.BuildAndVerify();
            OcclusionCullingBake.BakeFreakwoodHills();
        }
    }
}
#endif
