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
using L = ProjectHollywood.Gameplay.CristalLakeLayout;

namespace ProjectHollywood.Editor.CristalLake
{
    /// <summary>
    /// Checks the saved Cristal Lake scene the way the match will use it: every checkpoint stands on floor with room for a player
    /// and is reachable on the bots' navmesh (built from collision, doors open) from the trail below the lodge; every door can be
    /// walked through both ways; every landmark (phones, stashes, arsenal, signing tables, detours) lands on the navmesh near where
    /// CristalLakeLayout puts it (with a suggestion when it doesn't); the raid finds four gates and HouseLayout six houses; the lake
    /// is swimmable. Writes Recordings/CristalLake_2026-11-06/validation.txt and a picture of the navmesh.
    /// </summary>
    public static class CristalLakeValidation
    {
        static string Out => CristalLakeBuilder.Output;

        [MenuItem("ProjectHollywood/Cristal Lake/Validate Saved Level")]
        public static int Run()
        {
            EditorSceneManager.OpenScene(CristalLakeBuilder.ScenePath, OpenSceneMode.Single);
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

            var watch = System.Diagnostics.Stopwatch.StartNew();
            var data = BotNavigationWorld.BuildCollisionData() ?? throw new InvalidOperationException("No navigation from collision");
            lines.Add($"Navmesh built in {watch.ElapsedMilliseconds} ms");
            var handle = NavMesh.AddNavMeshData(data);
            try
            {
                var tri = NavMesh.CalculateTriangulation();
                int water = tri.areas.Count(a => a == SwimWater.NavArea);
                lines.Add($"Navmesh: {tri.vertices.Length} vertices, {tri.indices.Length / 3} triangles ({water} on the lake's swim surface)");
                if (water == 0) failures.Add("The lake's swim surface is not on the navmesh as slow water");
                var origin = new Vector3(0f, .1f, L.TrailB);
                if (!NavMesh.SamplePosition(origin, out var o, 2f, NavMesh.AllAreas)) failures.Add("The trail below the lodge is off the navmesh " + origin);
                var path = new NavMeshPath();
                // BotNavigationWorld.Path is the bots' own route: true when the first search completes or, for a long route that
                // ran out of search nodes (round the lake), when its stitched continuation does. The path object itself then still
                // says Partial, so its status is not the test.
                var near = new NavMeshPath();
                foreach (Transform m in markers)
                {
                    bool sampled = NavMesh.SamplePosition(m.position, out var h, .8f, NavMesh.AllAreas);
                    bool ok = sampled && BotNavigationWorld.Path(o.position, h.position, path, out _);
                    string line = $"Route {m.name}: {(ok ? "PASS" : "FAIL")}";
                    if (!ok)
                    {
                        // Why: no navmesh under it, or a search that gave up, or really cut off (tried again from close by).
                        line += sampled ? $" (navmesh at {h.position:F2}, search {path.status} with {path.corners.Length} corners" : " (no navmesh within 0.8 m";
                        if (sampled)
                        {
                            bool local = false;
                            for (float r = 6f; r <= 24f && !local; r += 6f)
                                for (int a = 0; a < 8 && !local; a++)
                                {
                                    var c = h.position + Quaternion.Euler(0, a * 45f, 0) * Vector3.forward * r;
                                    if (NavMesh.SamplePosition(c, out var hc, 2f, NavMesh.AllAreas) && NavMesh.CalculatePath(hc.position, h.position, NavMesh.AllAreas, near) && near.status == NavMeshPathStatus.PathComplete)
                                    {
                                        local = true;
                                        bool back = BotNavigationWorld.Path(o.position, hc.position, path, out _);
                                        line += $"; reachable from {hc.position:F1}, which the trail {(back ? "reaches" : "does not reach")}";
                                    }
                                }
                            if (!local) line += "; nothing within 24 m reaches it";
                        }
                        line += ")";
                    }
                    lines.Add(line); if (!ok) failures.Add(line);
                }
                // Round the trail: from the lodge side to the boathouse the bots should keep to the land, not swim.
                if (NavMesh.SamplePosition(L.Trail(270f), out var south, 2f, NavMesh.AllAreas) && BotNavigationWorld.Path(o.position, south.position, path, out _))
                {
                    var corners = BotNavigationWorld.Corners(path);
                    int wet = corners.Count(c => L.LakeE(c) < .97f);
                    lines.Add($"Lodge to boathouse: {Length(corners):F0} m, {wet} corners on the water");
                    if (wet > 0) failures.Add("Bots swim from the lodge to the boathouse instead of taking the trail");
                }
                foreach (var (fromP, toP, label) in new[] { (new Vector3(0f, .3f, -47f), new Vector3(0f, .3f, -31f), "boathouse -> dock walk"),
                    (new Vector3(0f, .3f, -31f), new Vector3(0f, .3f, -25.2f), "dock walk -> dock end"), (new Vector3(0f, .1f, -56f), new Vector3(0f, .3f, -47f), "trail -> boathouse"),
                    (L.OnYacht(-8f, L.YachtDeck, 0f), L.OnYacht(12.5f, L.YachtDeck, 0f), "yacht aft deck -> bow") })
                {
                    bool a = NavMesh.SamplePosition(fromP, out var ha, 1f, NavMesh.AllAreas), b = NavMesh.SamplePosition(toP, out var hb, 1f, NavMesh.AllAreas);
                    var raw = new NavMeshPath();
                    bool done = a && b && NavMesh.CalculatePath(ha.position, hb.position, NavMesh.AllAreas, raw);
                    lines.Add($"Raw path {label}: {(a && b ? (done ? raw.status + " " + raw.corners.Length + " corners" : "no path") : "off the navmesh")}");
                }
                // The long search to the dock end, leg by leg, as BotNavigationWorld.Path stitches it.
                if (NavMesh.SamplePosition(new Vector3(0f, .3f, -25.2f), out var dockEnd, 1f, NavMesh.AllAreas))
                {
                    var leg = new NavMeshPath(); var at = o.position;
                    for (int i = 0; i < 6; i++)
                    {
                        bool got = NavMesh.CalculatePath(at, dockEnd.position, NavMesh.AllAreas, leg);
                        var end = got && leg.corners.Length > 0 ? leg.corners[leg.corners.Length - 1] : at;
                        lines.Add($"Dock trace leg {i}: {(got ? leg.status.ToString() : "none")}, {leg.corners.Length} corners, {Length(leg.corners):F0} m, from {at:F1} to {end:F1}");
                        if (!got || leg.status == NavMeshPathStatus.PathComplete || (end - at).sqrMagnitude < .01f) break;
                        at = end;
                    }
                }
                Landmarks(lines, failures, o.position);
                NavPicture(tri, markers, failures);
            }
            finally { handle.Remove(); UnityEngine.Object.DestroyImmediate(data); }
            foreach (var c in disabled) c.enabled = true;
            Physics.SyncTransforms();
            DetroitNeighborhoodBuilder.ValidateDoorTraversal(doors, failures);
            var crowd = UnityEngine.Object.FindObjectsByType<AmbientNpc>(FindObjectsSortMode.None);
            foreach (var npc in crowd)
            {
                var feet = npc.transform.position + Vector3.up * .03f;
                if (!GameplayPhysics.CanOccupy(feet, 1.8f, .38f, null)) failures.Add($"Crowd member {npc.name} stands inside {Blocker(feet)}");
            }
            lines.Add($"Ambient crowd: {crowd.Length} characters");
            // The lake: someone standing on the swim surface out in the middle is swimming; someone on the dock or the beach isn't.
            var swims = UnityEngine.Object.FindObjectsByType<SwimWater>(FindObjectsSortMode.None);
            foreach (var w in swims) w.Refresh();
            bool Swimming(Vector3 feet) => swims.Any(w => SwimRules.Inside(w.Area, feet));
            if (!Swimming(new Vector3(-20f, L.SwimTop, 10f))) failures.Add("Out in the lake is not swimmable");
            if (Swimming(new Vector3(0f, L.DockY, -30f))) failures.Add("The dock counts as water");
            if (Swimming(L.Trail(0f) + Vector3.up * Height(L.Trail(0f)))) failures.Add("The east trail counts as water");
            if (Swimming(L.OnYacht(-8f, L.YachtDeck, 0f))) failures.Add("The yacht's deck counts as water");
            lines.Add($"Swim strips: {swims.Length}");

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
            int outdoorHides = UnityEngine.Object.FindObjectsByType<HidingSpotInteractable>(FindObjectsSortMode.None).Count(h => HouseLayout.At(h.transform.position, .5f) == null && !L.InLodge(h.transform.position) && !L.Boathouse.Contains(h.transform.position));
            lines.Insert(0, $"Cristal Lake: doors {doors.Length}, hiding spots {hides} ({outdoorHides} outdoors), vaults {vaults}, pickups {pickups}, receipt markers {interiors} interior + {yards} yard, raid gates {gates.Count}, houses {houses} ({string.Join(", ", HouseLayout.All.Select(h => h.name + " " + h.windows.Count + "w"))}), renderers {renderers.Length}, triangles {tris:N0}, lights {lights}");
            if (gates.Count != L.Gates.Length) failures.Add($"Raid gates found {gates.Count} ({string.Join(" ", gates)}), expected {L.Gates.Length}");
            foreach (var g in L.Gates) if (!gates.Any(f => Vector3.Distance(f, g) < 2f)) failures.Add("No raid gate found at " + g);
            if (interiors + yards < 8) failures.Add("Too few receipt markers");
            if (houses != 6) failures.Add("HouseLayout found " + houses + " houses (expected the lodge, the four cabins and the ranger station)");
            if (outdoorHides * 2 < hides) failures.Add($"Only {outdoorHides} of {hides} hiding spots are outdoors (want at least half)");
            var generators = UnityEngine.Object.FindObjectsByType<GeneratorInteractable>(FindObjectsSortMode.None);
            if (generators.Length != 1 || generators[0].GetComponent<Unity.Netcode.NetworkObject>() == null || generators[0].usePoint == null)
                failures.Add($"Expected one networked generator with a use point, found {generators.Length}");
            int dressed = UnityEngine.Object.FindFirstObjectByType<PowerCutDressing>()?.renderers.Length ?? 0;
            int offGrid = UnityEngine.Object.FindObjectsByType<OffGridLight>(FindObjectsSortMode.None).Length;
            lines.Add($"Generator: {generators.Length}, mains glow renderers {dressed}, off-grid lights {offGrid}");
            if (dressed < 5) failures.Add("The power cut dresses too few glowing renderers: " + dressed);
            lines.Add("Failures: " + failures.Count);
            lines.AddRange(failures.Select(f => "FAIL " + f));
            Directory.CreateDirectory(Out); File.WriteAllLines(Out + "/validation.txt", lines);
            Debug.Log($"[CristalLake] validation: {failures.Count} failures; {lines[0]}");
            return failures.Count;
        }

        static float Height(Vector3 p) => Physics.Raycast(p + Vector3.up * 5f, Vector3.down, out var hit, 12f, ~0, QueryTriggerInteraction.Ignore) ? hit.point.y : 0f;

        static float Length(Vector3[] corners) { float s = 0; for (int i = 1; i < corners.Length; i++) s += Vector3.Distance(corners[i - 1], corners[i]); return s; }

        static string Blocker(Vector3 feet)
        {
            var hits = Physics.OverlapCapsule(feet + Vector3.up * .42f, feet + Vector3.up * 1.38f, .38f, ~0, QueryTriggerInteraction.Ignore);
            return string.Join(",", hits.Select(h => h.transform.parent ? h.transform.parent.name + "/" + h.name : h.name).Distinct().Take(3));
        }

        // Each landmark: on the navmesh within reach and at the right height, connected to the trail; phones and tables also need
        // the booth's clear box. Failing ones get the nearest good point suggested.
        static void Landmarks(List<string> lines, List<string> failures, Vector3 from)
        {
            var map = MapLandmarks.CristalLake; var path = new NavMeshPath();
            void Check(string kind, string label, Vector3 p, bool booth)
            {
                bool ok = NavMesh.SamplePosition(p, out var hit, 1.5f, NavMesh.AllAreas) && Mathf.Abs(hit.position.y - p.y) < .8f &&
                          BotNavigationWorld.Path(from, hit.position, path, out _);
                if (ok && booth) ok = !Physics.CheckBox(hit.position + Vector3.up * 1.25f, new Vector3(.6f, .95f, .6f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
                string line = $"{kind} {label}: {(ok ? "PASS" : "FAIL")} {p:F1}{(ok ? $" (navmesh y {hit.position.y:F2})" : "")}";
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
            var phones = map.phones.Select(s => s.position).ToList();
            float closest = phones.SelectMany((a, i) => phones.Skip(i + 1).Select(b => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z)))).DefaultIfEmpty(0f).Min();
            lines.Add($"Closest two phones {closest:F1} m");
            int outdoorStashes = map.stashes.Count(s => map.Area(s.position) == MapLandmarks.Outside);
            lines.Add($"Stashes outdoors {outdoorStashes} of {map.stashes.Length}");
        }

        // A top-down picture of the navmesh (0.25 m a pixel, brighter = higher, the lake's water blue) with the checkpoints.
        static void NavPicture(NavMeshTriangulation tri, Transform markers, List<string> failures)
        {
            const float half = 110f, cell = .25f; int size = Mathf.RoundToInt(half * 2 / cell);
            var px = new Color32[size * size];
            for (int i = 0; i < px.Length; i++) px[i] = new Color32(18, 18, 24, 255);
            for (int t = 0; t < tri.indices.Length; t += 3)
            {
                Vector3 a = tri.vertices[tri.indices[t]], b = tri.vertices[tri.indices[t + 1]], c = tri.vertices[tri.indices[t + 2]];
                bool wet = tri.areas[t / 3] == SwimWater.NavArea;
                float minX = Mathf.Min(a.x, b.x, c.x), maxX = Mathf.Max(a.x, b.x, c.x), minZ = Mathf.Min(a.z, b.z, c.z), maxZ = Mathf.Max(a.z, b.z, c.z);
                byte shade = (byte)Mathf.Clamp(110 + (a.y + b.y + c.y) / 3f * 22f, 60, 255);
                var col = wet ? new Color32(40, 70, (byte)Mathf.Min(255, shade + 40), 255) : new Color32(shade, shade, (byte)Mathf.Min(255, shade + 20), 255);
                for (float z = minZ; z <= maxZ; z += cell * .5f)
                    for (float x = minX; x <= maxX; x += cell * .5f)
                    {
                        if (!Inside(new Vector2(x, z), new Vector2(a.x, a.z), new Vector2(b.x, b.z), new Vector2(c.x, c.z))) continue;
                        int ix = Mathf.FloorToInt((x + half) / cell), iz = Mathf.FloorToInt((z + half) / cell);
                        if (ix >= 0 && iz >= 0 && ix < size && iz < size) px[iz * size + ix] = col;
                    }
            }
            foreach (Transform m in markers)
            {
                bool failed = failures.Any(f => f.Contains(" " + m.name + ":") || f.StartsWith(m.name + ":"));
                var col = failed ? new Color32(255, 40, 40, 255) : new Color32(40, 230, 90, 255);
                int cx = Mathf.FloorToInt((m.position.x + half) / cell), cz = Mathf.FloorToInt((m.position.z + half) / cell);
                for (int dz = -3; dz <= 3; dz++) for (int dx = -3; dx <= 3; dx++)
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

        [MenuItem("ProjectHollywood/Cristal Lake/Bake Player Navigation")]
        public static void BakeNavigation()
        {
            const string asset = "Assets/_Project/Resources/Navigation/" + L.Scene + ".asset";
            EditorSceneManager.OpenScene(CristalLakeBuilder.ScenePath, OpenSceneMode.Single);
            var data = BotNavigationWorld.BuildCollisionData() ?? throw new InvalidOperationException("No collision navigation");
            data.name = L.Scene + " collision navigation";
            var saved = AssetDatabase.LoadAssetAtPath<NavMeshData>(asset);
            if (saved) { EditorUtility.CopySerialized(data, saved); UnityEngine.Object.DestroyImmediate(data); EditorUtility.SetDirty(saved); }
            else AssetDatabase.CreateAsset(data, asset);
            AssetDatabase.SaveAssets();
            File.SetLastWriteTimeUtc(asset, DateTime.UtcNow);
            Debug.Log("[CristalLake] baked player navigation " + asset);
        }

        /// <summary>
        /// Edit-mode review shots of the saved level lit as the game lights it at night (the moon at its in-game gain, the outdoor
        /// ambient scaled and the default Brightness on top; interiors with the night indoor palette). Run in its own process after
        /// a build. Env CL_SHOT_LABEL names the folder, CL_SHOT_ONLY=03,07 keeps some, CL_SHOT_JPG=1 writes JPGs.
        /// </summary>
        [MenuItem("ProjectHollywood/Cristal Lake/Capture Review Shots")]
        public static void Capture()
        {
            EditorSceneManager.OpenScene(CristalLakeBuilder.ScenePath, OpenSceneMode.Single);
            bool asyncShaders = ShaderUtil.allowAsyncCompilation; ShaderUtil.allowAsyncCompilation = false;
            var posedCrowd = new List<GameObject>();
            if (Environment.GetEnvironmentVariable("CL_SHOT_NPCS") == "1")
                foreach (var npc in UnityEngine.Object.FindObjectsByType<AmbientNpc>(FindObjectsSortMode.None))
                {
                    var visual = UnityEngine.Object.Instantiate(npc.visualPrefab, npc.transform, false);
                    visual.hideFlags = HideFlags.DontSave; posedCrowd.Add(visual);
                    foreach (var animator in visual.GetComponentsInChildren<Animator>(true)) animator.enabled = false;
                    foreach (var animation in visual.GetComponentsInChildren<Animation>(true)) animation.enabled = false;
                    foreach (var collider in visual.GetComponentsInChildren<Collider>(true)) UnityEngine.Object.DestroyImmediate(collider);
                    var pack = ProjectHollywood.Motion.MotionPack.Load(npc.motionPack);
                    var rig = ProjectHollywood.Motion.MotionRigBinding.Bind(visual, pack);
                    var clip = pack.Get(npc.activities.Contains(NpcActivity.Dance) ? "emote_silly_dance" : "ambient_talk");
                    if (rig != null && clip != null) rig.ApplyClip(clip, clip.duration * .35f);
                }
            string label = Environment.GetEnvironmentVariable("CL_SHOT_LABEL") ?? "shots";
            string dir = Out + "/" + label; Directory.CreateDirectory(dir);
            var go = new GameObject("Review camera"); var cam = go.AddComponent<Camera>();
            cam.fieldOfView = 60; cam.nearClipPlane = .1f; cam.farClipPlane = 420; cam.clearFlags = CameraClearFlags.Skybox; cam.allowHDR = true;
            var data = go.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>(); data.renderPostProcessing = true; data.requiresDepthTexture = true;
            var moon = RenderSettings.sun; float moonIntensity = moon ? moon.intensity : 0f;
            if (moon) { moon.intensity *= NightLightingRules.MoonGain; moon.shadowStrength = NightLightingRules.MoonShadowStrength; }
            Color sky = RenderSettings.ambientSkyColor, eq = RenderSettings.ambientEquatorColor, ground = RenderSettings.ambientGroundColor;
            float reflection = RenderSettings.reflectionIntensity;
            const float gain = 2.5f; var outdoor = NightLightingRules.OutdoorAmbient;
            var indoorGrade = GameObject.Find(CristalLakeBuilder.IndoorGradeName)?.GetComponent<UnityEngine.Rendering.Volume>();
            void Ambient(bool indoor)
            {
                var i = NightLightingRules.Indoor;
                RenderSettings.ambientSkyColor = (indoor ? i.sky : sky * outdoor.x) * gain; RenderSettings.ambientEquatorColor = (indoor ? i.equator : eq * outdoor.y) * gain;
                RenderSettings.ambientGroundColor = (indoor ? i.ground : ground * outdoor.z) * gain; RenderSettings.reflectionIntensity = Mathf.Clamp01(reflection * gain);
                DynamicGI.UpdateEnvironment();
            }
            Vector3 T(float deg, float side, float y) { var p = L.Trail(deg); var n = new Vector3(p.x / (L.TrailA * L.TrailA), 0, p.z / (L.TrailB * L.TrailB)).normalized; p += n * side; p.y = y + Height(p); return p; }
            var Y = (Func<float, float, float, Vector3>)L.OnYacht;
            var shots = new (string name, Vector3 pos, Vector3 look, bool indoor)[]
            {
                ("01_overview", new Vector3(-70, 85, -150), new Vector3(0, 0, 10), false),
                ("02_red_carpet_trail", T(124f, 0f, 1.6f), T(108f, 0f, 1.2f), false),
                ("03_carpet_into_woods", new Vector3(-41.5f, 1.7f, 45.5f), new Vector3(-60f, 1.2f, 59f), false),
                ("04_lodge_from_lake", new Vector3(0f, 1.8f, 45.5f), new Vector3(0f, 4f, 72f), false),
                ("05_marquee", new Vector3(14f, 1.8f, 50f), new Vector3(0f, 2f, 59f), false),
                ("05b_marquee_inside", new Vector3(-9.5f, 1.7f, 56f), new Vector3(5f, 3.3f, 61f), false),
                ("05c_balloon_arch", new Vector3(3f, 1.7f, 47f), new Vector3(0f, 2.2f, 55f), false),
                ("06_great_room", new Vector3(4.5f, 2f, 70.5f), new Vector3(-6f, 1.5f, 73f), true),
                ("06b_great_room_piano", new Vector3(-4.2f, 2f, 71.2f), new Vector3(4.6f, 1.1f, 75.6f), true),
                ("06c_back_bar", new Vector3(-.6f, 1.9f, 73.6f), new Vector3(-4.6f, 1.9f, 77.9f), true),
                ("07b_lodge_kitchen", new Vector3(7.8f, 1.9f, 70.4f), new Vector3(12.6f, 1.1f, 76.6f), true),
                ("07c_lodge_bunk_room", new Vector3(3.7f, 1.9f, 80.2f), new Vector3(12f, 1f, 84f), true),
                ("07_control_room", new Vector3(-8f, 2f, 70.5f), new Vector3(-11f, 1.3f, 77f), true),
                ("08_label_office", new Vector3(-4f, 2f, 79.5f), new Vector3(-12f, 1.2f, 82f), true),
                ("09_lodge_drive_arch", new Vector3(-2f, 1.7f, 88f), new Vector3(2f, 3.5f, 100f), false),
                ("10_dead_car", new Vector3(2f, 1.6f, 103f), new Vector3(9.5f, .8f, 97.5f), false),
                ("11_production", new Vector3(28f, 1.8f, 66f), new Vector3(36f, 1.8f, 80f), false),
                ("12_camp_green", new Vector3(70f, 2f, -16f), new Vector3(86f, 2f, 8f), false),
                ("13_cabin_inside", new Vector3(83.2f, 1.9f, 6.2f), new Vector3(89.5f, 1.2f, 11f), true),
                ("14_boathouse_dock", new Vector3(-14f, 2f, -30f), new Vector3(0f, 1f, -40f), false),
                ("14b_dock_walk", new Vector3(0f, 1.7f, -42f), new Vector3(0f, 1.4f, -24f), false),
                ("14c_dock_crowd_floor", new Vector3(-5.8f, 1.25f, -28f), new Vector3(-3.2f, .85f, -24.9f), false),
                ("14d_dock_crowd_lake", new Vector3(-6.8f, 1.4f, -20f), new Vector3(-3f, 1.2f, -24.8f), false),
                ("14e_jet_ski_bow", new Vector3(-10.1f, .95f, -22.8f), new Vector3(-7.9f, .03f, -25.2f), false),
                ("14f_jet_ski_stern", new Vector3(-10.3f, .7f, -27.3f), new Vector3(-7.9f, .02f, -25.2f), false),
                ("14g_rowboat", new Vector3(12.5f, 1.4f, -15f), new Vector3(9.5f, -.12f, -18f), false),
                ("14h_canoes", new Vector3(-.7f, 1.7f, -48.8f), new Vector3(-4.7f, 2.9f, -46.75f), true),
                ("14i_boat_rack", new Vector3(14f, 1.4f, -44.6f), new Vector3(10.7f, .95f, -46.75f), false),
                ("12b_fire_pit_chairs", new Vector3(70.5f, 1.8f, -3f), new Vector3(76f, .6f, 1.5f), false),
                ("12c_camp_seating", new Vector3(75.2f, 1.05f, 1.3f), new Vector3(76f, .55f, 3.25f), false),
                ("12d_camp_seating_side", new Vector3(78f, .8f, 2.8f), new Vector3(76.1f, .48f, 3.2f), false),
                ("15_dock_end_yacht", new Vector3(0f, 1.9f, -26f), new Vector3(2f, 2.5f, 6f), false),
                ("16_yacht_close", Y(-24f, 2.5f, -10f), Y(0f, 2f, 0f), false),
                ("16b_yacht_profile", Y(-2f, 3.8f, -30f), Y(-1f, 3f, 0f), false),
                ("16c_yacht_deck", Y(-18f, 3.2f, -5f), Y(-7f, 2.8f, 0f), false),
                ("16d_yacht_bow", Y(24f, 6f, -17f), Y(0f, 3f, 0f), false),
                ("16e_yacht_stairwell", Y(-13.3f, 3.1f, 0f), Y(-17f, .3f, 0f), false),
                ("16f_yacht_windscreen", Y(10f, 3.4f, -5f), Y(4.7f, 3f, 0f), false),
                ("16g_yacht_lettering", Y(11.5f, 2.7f, -7f), Y(10.5f, 2.1f, -3.1f), false),
                ("16h_yacht_flybridge", Y(-5.8f, 5.9f, -4.8f), Y(-1.4f, 4.85f, 0f), false),
                ("16i_yacht_sunpad", Y(13.2f, 3.6f, -4.6f), Y(9f, 1.9f, 0f), false),
                ("16j_yacht_stem", Y(22f, 2.4f, -7.5f), Y(14.9f, 1.1f, 0f), false),
                ("16k_yacht_anchor", Y(17f, 3.1f, -5.5f), Y(14.2f, 1.7f, -1.3f), false),
                ("16l_yacht_swim_platform", Y(-23f, 1.1f, -5.7f), Y(-17.8f, .15f, 0f), false),
                ("16m_yacht_aft_lounge", Y(-16.2f, 3.05f, -1.4f), Y(-13.2f, 2.1f, 2f), false),
                ("16n_yacht_stern_service", Y(-20.3f, 1.4f, -4.8f), Y(-17.07f, .9f, -2.55f), false),
                ("17_yacht_salon", Y(-7f, L.YachtDeck + 1.6f, 0f), Y(4f, L.YachtDeck + .8f, 0f), true),
                ("17b_yacht_upholstery", Y(-5.1f, 3f, -.8f), Y(-2.4f, 2.15f, 2f), true),
                ("18_fire_tower", new Vector3(-74f, 1.8f, 2f), new Vector3(-88f, 4f, -6f), false),
                ("18b_tower_cab", new Vector3(-86.6f, L.TowerDeck + 1.7f, -4.6f), new Vector3(-89.5f, L.TowerDeck + .9f, -7.5f), false),
                ("18c_tower_close", new Vector3(-80f, 2.2f, -15f), new Vector3(-88f, 4.5f, -6f), false),
                ("19_from_the_tower", new Vector3(-87f, L.TowerDeck + 1.6f, -5f), new Vector3(0f, 0f, 0f), false),
                ("20_vip_clearing", new Vector3(-58f, 1.7f, 58f), new Vector3(-70f, 2.4f, 66f), false),
                ("20d_picnic_table", new Vector3(-69.3f, 1.5f, 57.2f), new Vector3(-72f, .55f, 58.5f), false),
                ("32b_trail_bench", T(31f, -L.TrailHalf - 4f, 1.1f), T(30f, -L.TrailHalf - 1.2f, .5f), false),
                ("32c_trail_bench_side", T(28.8f, -L.TrailHalf - 2f, .8f), T(30f, -L.TrailHalf - 1.2f, .45f), false),
                ("32d_west_bench", T(151f, -L.TrailHalf - 4f, 1.2f), T(150f, -L.TrailHalf - 1.2f, .5f), false),
                ("32e_creek_bench", T(317.5f, -L.TrailHalf - 4f, 1.1f), T(316.5f, -L.TrailHalf - 1.2f, .5f), false),
                ("21_generator_shed", new Vector3(-56f, 1.7f, -54f), new Vector3(-63f, 1.2f, -61f), false),
                ("21b_generator_shelf", new Vector3(-62.8f, 2.4f, -61.4f), new Vector3(-63.25f, 1.94f, -59.7f), false),
                ("21c_fuel_cans", new Vector3(-59.45f, .83f, -57.7f), new Vector3(-61.2f, .25f, -58.75f), false),
                ("21d_toolbox", new Vector3(-61.8f, 2.25f, -60.6f), new Vector3(-62.35f, 1.94f, -59.7f), false),
                ("22_dead_lights_trail", T(240f, 0f, 1.6f), T(215f, 0f, 1.2f), false),
                ("23_ranger_station", new Vector3(-30f, 1.7f, -70f), new Vector3(-41f, 2f, -78f), false),
                ("24_ranger_inside", new Vector3(-37.5f, 1.9f, -76f), new Vector3(-44.5f, 1f, -81f), true),
                ("25_tents", new Vector3(-74f, 1.7f, 22f), new Vector3(-84f, 1.2f, 27f), false),
                ("25b_tent_entrance", new Vector3(-80.3f, 1.25f, 26.8f), new Vector3(-78.2f, 1.1f, 30.2f), false),
                ("25c_tent_side", new Vector3(-74f, 1.4f, 31f), new Vector3(-78f, 1.1f, 30.5f), false),
                ("25d_tent_inside", new Vector3(-78.5f, 1.25f, 29f), new Vector3(-77.3f, 1.3f, 31f), true),
                ("26_creek_bridge", new Vector3(62f, 1.4f, -40f), new Vector3(53f, .5f, -31f), false),
                ("27b_forest_floor", new Vector3(-40f, 1.3f, 74f), new Vector3(-33f, 0f, 78f), false),
                ("27_woods_thicket", new Vector3(-40f, 1.6f, 74f), new Vector3(-20f, 1.6f, 80f), false),
                ("28_axe_stump", T(55f, 3f, 1.3f), T(58f, L.TrailHalf + 1.4f, .5f), false),
                ("28b_chopping_axe", T(57.3f, L.TrailHalf + 3.2f, 1.1f), T(58f, L.TrailHalf + 1.4f, .65f), false),
                ("28c_chopping_stump", T(58.5f, L.TrailHalf + 2.6f, .75f), T(58f, L.TrailHalf + 1.4f, .3f), false),
                ("28d_cheesecake_stump", new Vector3(59.4f, 1f, 62.6f), new Vector3(58f, .3f, 64f), false),
                ("52b_cabin_chopping", new Vector3(89f, 1.1f, L.Cabins[1].z - L.CabinWidth * .5f - 2.3f), new Vector3(87.5f, .6f, L.Cabins[1].z - L.CabinWidth * .5f - 1f), false),
                ("29_lake_moon", T(90f, -4f, 1.7f), new Vector3(-30f, 8f, -80f), false),
                ("30_east_woods", new Vector3(62f, 1.6f, 70f), new Vector3(40f, 1.5f, 85f), false),
                ("31_gate_north", new Vector3(0f, 1.8f, 92f), new Vector3(0f, 2f, 106f), false),
                ("32_trail_plaques", T(150f, 0f, 1.6f), T(135f, 2f, 2f), false),
                ("20b_vip_lounge", new Vector3(-60.3f, 1.7f, 59.2f), new Vector3(-69.5f, 1.5f, 64f), false),
                ("20c_vip_fire", new Vector3(-58.4f, 1.6f, 66.2f), new Vector3(-64.5f, .9f, 67.6f), false),
                ("11b_base_camp", new Vector3(49f, 1.8f, 80f), new Vector3(40f, 1.1f, 77f), false),
                ("09b_arch_close", new Vector3(6.5f, 1.7f, 93.5f), new Vector3(0f, 3.4f, 99f), false),
                ("50_lodge_entry", new Vector3(-12f, 1.7f, 63.9f), new Vector3(0f, 4.2f, 66.5f), false),
                ("50b_lodge_entry_gable", new Vector3(-7.5f, 1.7f, 63.9f), new Vector3(0f, 4.4f, 65.3f), false),
                ("51_lodge_roof", new Vector3(-22f, 11f, 58f), new Vector3(0f, 5.5f, 72f), false),
                ("52_cabin_porch", new Vector3(76.5f, 1.7f, 4.5f), new Vector3(82f, 2.2f, 9f), false),
                ("53_cabin_back", new Vector3(97.5f, 2.2f, 15f), new Vector3(91.5f, 3.6f, 9f), false),
                ("54_ranger_porch", new Vector3(-30.5f, 1.7f, -82.5f), new Vector3(-36f, 2.2f, -78f), false),
            };
            bool jpg = Environment.GetEnvironmentVariable("CL_SHOT_JPG") == "1";
            var only = (Environment.GetEnvironmentVariable("CL_SHOT_ONLY") ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var s in shots)
            {
                if (only.Length > 0 && !Array.Exists(only, p => s.name.StartsWith(p.Trim(), StringComparison.Ordinal))) continue;
                Ambient(s.indoor); if (indoorGrade) indoorGrade.weight = s.indoor ? 1f : 0f; Shot(cam, dir + "/" + s.name + (jpg ? ".jpg" : ".png"), s.pos, s.look, jpg);
            }
            // The same views with Diddy's power cut (GeneratorRules): what PartyEventPresenter does to the mains lights and the
            // ambient, and PowerCutDressing to the glowing things; lanterns, fires, the yacht and the moon stay as they are.
            var cut = new (string name, Vector3 pos, Vector3 look)[]
            {
                ("40_powercut_carpet", T(124f, 0f, 1.6f), T(108f, 0f, 1.2f)),
                ("41_powercut_lawn", new Vector3(0f, 1.8f, 45.5f), new Vector3(0f, 4f, 72f)),
                ("42_powercut_green", new Vector3(70f, 2f, -16f), new Vector3(86f, 2f, 8f)),
                ("43_powercut_lake", T(90f, -4f, 1.7f), new Vector3(-30f, 8f, -80f)),
                ("44_powercut_generator", new Vector3(-56f, 1.7f, -54f), new Vector3(-63f, 1.2f, -61f)),
            };
            if (only.Length == 0 || Array.Exists(only, p => p.Trim().StartsWith("4", StringComparison.Ordinal)))
            {
                var dimmed = new List<(Light light, float intensity)>();
                foreach (var light in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                    if (light.type != LightType.Directional && light.GetComponentInParent<OffGridLight>() == null && light.gameObject != go)
                    { dimmed.Add((light, light.intensity)); light.intensity *= .05f; }
                var dressing = UnityEngine.Object.FindFirstObjectByType<PowerCutDressing>();
                var block = new MaterialPropertyBlock();
                if (dressing != null)
                    for (int i = 0; i < dressing.renderers.Length; i++)
                        if (dressing.renderers[i])
                        {
                            var b = dressing.renderers[i].sharedMaterial.GetColor("_BaseColor") * dressing.keepBase; b.a = 1f;
                            block.SetColor("_EmissionColor", dressing.emission[i] * dressing.keep); block.SetColor("_BaseColor", b);
                            dressing.renderers[i].SetPropertyBlock(block);
                        }
                Color s0 = sky, e0 = eq, g0 = ground;
                sky *= .8f; eq *= .8f; ground *= .8f;
                foreach (var s in cut) { Ambient(false); Shot(cam, dir + "/" + s.name + (jpg ? ".jpg" : ".png"), s.pos, s.look, jpg); }
                sky = s0; eq = e0; ground = g0;
                foreach (var (light, intensity) in dimmed) if (light) light.intensity = intensity;
                if (dressing != null) foreach (var r in dressing.renderers) if (r) r.SetPropertyBlock(null);
            }
            RenderSettings.ambientSkyColor = sky; RenderSettings.ambientEquatorColor = eq; RenderSettings.ambientGroundColor = ground; RenderSettings.reflectionIntensity = reflection;
            if (moon) moon.intensity = moonIntensity;
            UnityEngine.Object.DestroyImmediate(go);
            foreach (var visual in posedCrowd) UnityEngine.Object.DestroyImmediate(visual);
            ShaderUtil.allowAsyncCompilation = asyncShaders;
            Debug.Log("[CristalLake] review shots in " + dir);
        }

        static void Shot(Camera cam, string file, Vector3 pos, Vector3 look, bool jpg)
        {
            cam.transform.position = pos; cam.transform.LookAt(look);
            var rt = new RenderTexture(1600, 900, 24, RenderTextureFormat.DefaultHDR); cam.targetTexture = rt;
            for (int i = 0; i < 3; i++) RenderPipeline.SubmitRenderRequest(cam, new RenderPipeline.StandardRequest { destination = rt });
            var ldr = RenderTexture.GetTemporary(1600, 900, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(rt, ldr);
            var old = RenderTexture.active; RenderTexture.active = ldr;
            var img = new Texture2D(1600, 900, TextureFormat.RGB24, false); img.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); img.Apply();
            File.WriteAllBytes(file, jpg ? img.EncodeToJPG(90) : img.EncodeToPNG());
            RenderTexture.active = old; cam.targetTexture = null; RenderTexture.ReleaseTemporary(ldr); rt.Release();
            UnityEngine.Object.DestroyImmediate(rt); UnityEngine.Object.DestroyImmediate(img);
        }
    }
}
#endif
