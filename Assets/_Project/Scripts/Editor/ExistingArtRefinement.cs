#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Globalization;
using System.Text.RegularExpressions;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor
{
    /// <summary>In-place finish and lighting corrections. Never creates saved scene objects.</summary>
    public static class ExistingArtRefinement
    {
        const string Output = "Recordings/ExistingArt_2026-11-09";
        static readonly string[] Maps = { "AfterParty", "CristalLake", "WhiteParty" };
        static T[] All<T>(Scene scene) where T : Component => scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<T>(true)).ToArray();
        static string PathOf(Transform t) => t.parent ? PathOf(t.parent) + "/" + t.name : t.name;
        static Vector3 Focus(string map) => map == "AfterParty" ? new Vector3(4, 2, 52) : map == "CristalLake" ? new Vector3(8, 1.5f, -48) : new Vector3(-25, 2, -17);

        static string Identity(Object value) => GlobalObjectId.GetGlobalObjectIdSlow(value).ToString();
        // Include every saved component and transform, plus exact serialized physics and network state.
        // In-process checks catch any mutation; the identity/transform check also survives a saved reload.
        internal static string Structure(Scene scene) => string.Join("\n", All<Transform>(scene).Select(t =>
            Identity(t) + ":" + PathOf(t) + ":" + t.gameObject.activeSelf + ":" + t.gameObject.layer + ":" +
            t.localPosition.ToString("F6") + t.localRotation.ToString("F6") + t.localScale.ToString("F6") + ":" +
            string.Join(",", t.GetComponents<Component>().Select(c => c ? Identity(c) + c.GetType().FullName : "missing"))).OrderBy(x => x));
        internal static string Gameplay(Scene scene) => string.Join("\n", All<Component>(scene)
            .Where(c => c is Collider || c is NetworkBehaviour || c is NetworkObject)
            .Select(c => Identity(c) + EditorJsonUtility.ToJson(c)).OrderBy(x => x));

        public static void Apply()
        {
            Directory.CreateDirectory(Output + "/Backups");
            ShaderUtil.allowAsyncCompilation = false;
            var log = new StringBuilder();
            foreach (string map in Maps)
            {
                string path = "Assets/_Project/Scenes/" + map + ".unity";
                string backup = Output + "/Backups/" + map + ".unity";
                if (!File.Exists(backup)) File.Copy(path, backup);
                var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                string structure = Structure(scene), gameplay = Gameplay(scene);
                if (map == "AfterParty")
                {
                    RefineCabinet(scene, log);
                    RefineBackdrop(scene, log);
                    Finish("Assets/_Project/AfterParty/Generated/Materials/AP_DJBooth.mat", new Color(.09f, .105f, .13f), .18f, 0, log);
                    MattePaint("Assets/_Project/AfterParty/Generated/Materials/AP_DJBooth.mat");
                    Finish("Assets/_Project/Art/MapPersonality/Materials/Brushed aluminium.mat", new Color(.42f, .46f, .50f), .28f, .75f, log);
                    Tune(scene, "Stage fill", 1.8f, 7, new Color(.66f, .58f, 1f), log);
                    Tune(scene, "Stage wash magenta", 18f, 34, new Color(1f, .2f, .8f), log);
                    Tune(scene, "Stage wash cyan", 16f, 34, new Color(.2f, .7f, 1f), log);
                }
                if (map == "CristalLake")
                {
                    var cue = All<Light>(scene).Single(l => PathOf(l.transform).Contains("Boathouse_CookingOil/") && l.name == "ShopItemGlowLight");
                    SetLight(cue, .12f, 1.25f, cue.color, log);
                    Tune(scene, "Boathouse light", 8.0f, 11.2f, new Color(1f, .87f, .70f), log);
                }
                if (map == "WhiteParty")
                {
                    // These are the active detailed fixtures, including the folded table in the enamel batch.
                    // Their older generated stand-ins are disabled and must not be polished instead.
                    Finish("Assets/_Project/WhiteParty/VisualPolish/Materials/KitchenBrushedSteel.mat", new Color(.42f, .46f, .50f), .24f, .60f, log);
                    Finish("Assets/_Project/WhiteParty/VisualPolish/Materials/KitchenChrome.mat", new Color(.54f, .58f, .61f), .42f, .72f, log);
                    Finish("Assets/_Project/WhiteParty/VisualPolish/Materials/ApplianceEnamel.mat", new Color(.74f, .79f, .76f), .29f, 0, log);
                    Finish("Assets/_Project/WhiteParty/VisualPolish/Materials/ApplianceSteel.mat", new Color(.50f, .57f, .60f), .35f, .55f, log);
                    Finish("Assets/_Project/WhiteParty/VisualPolish/Materials/DrumSteel.mat", new Color(.22f, .28f, .31f), .38f, .65f, log);
                    foreach (var light in All<Light>(scene).Where(l => l.name == "ShopItemGlowLight" && (PathOf(l.transform).Contains("Pizza_") || PathOf(l.transform).Contains("Laundromat_"))))
                        SetLight(light, .12f, 1.25f, light.color, log);
                    Tune(scene, "Oven glow light", .28f, 2.5f, new Color(1f, .47f, .19f), log);
                    Tune(scene, "Counter heat lamp", .0012f, .9f, new Color(1f, .75f, .50f), log);
                    foreach (var light in All<Light>(scene).Where(l => l.name == "Laundromat fluorescent"))
                        SetLight(light, light.transform.position.z > -16 ? 8f : 6.5f, 11, new Color(.92f, .97f, 1f), log);
                    foreach (var light in All<Light>(scene).Where(l => l.name == "Pizza fluorescent"))
                        SetLight(light, light.transform.position.z > -16 ? 4f : 3.4f, light.range, new Color(1f, .94f, .84f), log);
                }
                if (Structure(scene) != structure || Gameplay(scene) != gameplay)
                    throw new InvalidOperationException("Existing object, transform, physics or network state changed in " + map);
                int objects = All<Transform>(scene).Length, renderers = All<Renderer>(scene).Length, lights = All<Light>(scene).Length;
                EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
                scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                if (Structure(scene) != structure) throw new InvalidOperationException("Saved scene structure changed: " + map);
                foreach (var r in All<Renderer>(scene))
                    if (r.sharedMaterials.Any(m => m && (!m.shader || m.shader.name.Contains("InternalError"))))
                        throw new InvalidOperationException("Invalid material on " + PathOf(r.transform));
                log.AppendLine($"{map}: SAVED RELOAD PASS. {objects} objects, {renderers} renderers, {lights} lights. No objects/components added or removed. All transforms, collider data and network state unchanged.");
                Shots(map, "after");
                File.WriteAllText(Output + "/verification.txt", log.ToString());
            }
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        static void Finish(string path, Color color, float smoothness, float metallic, StringBuilder log)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material || !material.HasProperty("_BaseColor")) throw new InvalidOperationException("Missing finish: " + path);
            string backup = Output + "/Backups/" + material.name + ".mat";
            if (!File.Exists(backup)) File.Copy(path, backup);
            log.AppendLine($"FINISH {material.name}: smoothness {material.GetFloat("_Smoothness")} -> {smoothness}, metallic {material.GetFloat("_Metallic")} -> {metallic}, color {material.GetColor("_BaseColor")} -> {color}");
            material.SetColor("_BaseColor", color); material.SetColor("_Color", color);
            material.SetFloat("_Smoothness", smoothness); material.SetFloat("_Metallic", metallic);
            EditorUtility.SetDirty(material);
            if (path.Contains("/WhiteParty/VisualPolish/")) RetouchVisiblePalette(material, color, smoothness, metallic, log);
        }
        static void RetouchVisiblePalette(Material source, Color color, float smoothness, float metallic, StringBuilder log)
        {
            // The phone batching pass stores original solid finishes in palette texels. Match the
            // complete original albedo/metallic/smoothness tuple so unrelated finishes stay intact.
            string original = File.ReadAllText(Output + "/Backups/" + source.name + ".mat");
            float Number(string property) => float.Parse(Regex.Match(original, @"- " + property + @": ([\d.eE+-]+)").Groups[1].Value, CultureInfo.InvariantCulture);
            var match = Regex.Match(original, @"- _BaseColor: \{r: ([\d.eE+-]+), g: ([\d.eE+-]+), b: ([\d.eE+-]+), a: ([\d.eE+-]+)\}");
            Color oldColor = new Color(float.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture), float.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture), float.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture), 1);
            float oldMetal = Number("_Metallic"), oldSmooth = Number("_Smoothness");
            bool Near(float a, float b) => Mathf.Abs(a - b) < 1.1f / 255;
            bool Same(Color a, Color b) => Near(a.r, b.r) && Near(a.g, b.g) && Near(a.b, b.b);
            int matches = 0;
            var palettes = All<Renderer>(SceneManager.GetActiveScene()).Where(r => r.enabled && r.gameObject.activeInHierarchy)
                .SelectMany(r => r.sharedMaterials).Where(m => m && AssetDatabase.GetAssetPath(m).Contains("/WhiteParty/PhonePass/") && m.name.StartsWith("Palette")).Distinct();
            foreach (var palette in palettes)
            {
                var albedo = palette.GetTexture("_BaseMap") as Texture2D;
                var gloss = palette.GetTexture("_MetallicGlossMap") as Texture2D;
                if (!albedo || !gloss || albedo.width != gloss.width) throw new InvalidOperationException("Invalid existing palette");
                var colors = albedo.GetPixels(); var finishes = gloss.GetPixels(); bool changed = false;
                for (int i = 0; i < colors.Length; i++)
                {
                    bool old = Same(colors[i], oldColor) && Near(finishes[i].r, oldMetal) && Near(finishes[i].a, oldSmooth);
                    bool current = Same(colors[i], color) && Near(finishes[i].r, metallic) && Near(finishes[i].a, smoothness);
                    if (!old && !current) continue;
                    matches++;
                    foreach (var texture in new[] { albedo, gloss })
                    {
                        string path = AssetDatabase.GetAssetPath(texture);
                        string backup = Output + "/Backups/" + new DirectoryInfo(Path.GetDirectoryName(path)).Name + "_" + Path.GetFileName(path);
                        if (!File.Exists(backup)) File.Copy(path, backup);
                    }
                    colors[i] = color; finishes[i] = new Color(metallic, 0, 0, smoothness); changed = true;
                    log.AppendLine($"VISIBLE PALETTE {source.name}: {AssetDatabase.GetAssetPath(palette)} texel {i % albedo.width},{i / albedo.width} updated in place.");
                }
                if (changed)
                {
                    albedo.SetPixels(colors); albedo.Apply(false, false); EditorUtility.SetDirty(albedo);
                    gloss.SetPixels(finishes); gloss.Apply(false, false); EditorUtility.SetDirty(gloss);
                }
            }
            if (matches != 1) throw new InvalidOperationException($"Expected exactly one visible finish texel for {source.name}; found {matches}");
        }
        static void MattePaint(string path)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            material.SetFloat("_SpecularHighlights", 0);
            material.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
            EditorUtility.SetDirty(material);
        }
        static void Tune(Scene scene, string name, float intensity, float range, Color color, StringBuilder log)
            => SetLight(All<Light>(scene).Single(l => l.name == name), intensity, range, color, log);
        static void SetLight(Light light, float intensity, float range, Color color, StringBuilder log)
        {
            log.AppendLine($"LIGHT {PathOf(light.transform)}: intensity {light.intensity} -> {intensity}, range {light.range} -> {range}");
            light.intensity = intensity; light.range = range; light.color = color; EditorUtility.SetDirty(light);
        }
        static void RoundExisting(Scene scene, string path, float radius, string meshName, StringBuilder log)
        {
            var filter = All<MeshFilter>(scene).Single(f => PathOf(f.transform) == path);
            if (!filter.GetComponent<Renderer>().enabled || !filter.gameObject.activeInHierarchy)
                throw new InvalidOperationException("Refusing to refine a hidden stand-in: " + path);
            var old = filter.sharedMesh;
            if (old.vertexCount != 24 && old.name != meshName) throw new InvalidOperationException("Expected one existing box: " + path);
            var bounds = old.bounds;
            var mesh = ModelKit.RoundedBox(meshName, bounds.size, radius, 3);
            var vertices = mesh.vertices;
            for (int i = 0; i < vertices.Length; i++) vertices[i] += bounds.center;
            mesh.vertices = vertices; mesh.RecalculateBounds(); mesh.RecalculateTangents(); EditorUtility.SetDirty(mesh);
            if (Vector3.Distance(mesh.bounds.center, bounds.center) > .0001f || Vector3.Distance(mesh.bounds.size, bounds.size) > .0001f)
                throw new InvalidOperationException("Refined mesh changed its footprint: " + path);
            filter.sharedMesh = mesh; EditorUtility.SetDirty(filter);
            log.AppendLine($"MODEL {path}: softened existing edges to {radius:F3} m, exact outer bounds and original collider retained.");
        }

        static void RefineCabinet(Scene scene, StringBuilder log)
        {
            var filter = All<MeshFilter>(scene).Single(f => PathOf(f.transform) == "08 The party lot/Party stage/DJ booth");
            var saved = filter.sharedMesh;
            if (!filter.GetComponent<Renderer>().enabled || !AssetDatabase.Contains(saved)) throw new InvalidOperationException("Missing visible booth mesh");
            if (All<MeshCollider>(scene).Any(c => c.sharedMesh == saved)) throw new InvalidOperationException("Booth mesh is used by physics");
            var bounds = saved.bounds;
            if (Vector3.Distance(bounds.size, new Vector3(2.6f, 1, .9f)) > .001f) throw new InvalidOperationException("Unexpected booth dimensions");
            string backup = Output + "/Backups/Booth_before_panel_refinement.asset";
            if (!File.Exists(backup)) File.Copy(AssetDatabase.GetAssetPath(saved), backup);
            var body = new WhiteParty.PropMesh();
            body.SoftBox(new Vector3(0, .005f, .035f), new Vector3(2.52f, .92f, .8f), .025f);
            body.SoftBox(new Vector3(0, .4675f, 0), new Vector3(2.6f, .065f, .9f), .018f);
            body.SoftBox(new Vector3(0, -.45f, .025f), new Vector3(2.46f, .1f, .78f), .022f);
            foreach (float x in new[] { -1.275f, 1.275f })
                body.SoftBox(new Vector3(x, -.02f, .01f), new Vector3(.05f, .86f, .86f), .018f);
            foreach (float x in new[] { -.835f, 0, .835f })
                body.SoftBox(new Vector3(x, -.025f, -.415f), new Vector3(.808f, .80f, .07f), .014f);
            var mesh = body.ToMesh(saved.name);
            try
            {
                if (Vector3.Distance(mesh.bounds.center, bounds.center) > .0001f || Vector3.Distance(mesh.bounds.size, bounds.size) > .0001f)
                    throw new InvalidOperationException("Cabinet footprint changed");
                if (mesh.normals.Any(n => !float.IsFinite(n.x) || !float.IsFinite(n.y) || !float.IsFinite(n.z) || n.sqrMagnitude < .99f))
                    throw new InvalidOperationException("Invalid cabinet normals");
                EditorUtility.CopySerialized(mesh, saved); EditorUtility.SetDirty(saved);
            }
            finally { Object.DestroyImmediate(mesh); }
            log.AppendLine("Existing DJ cabinet mesh: formed worktop, three recessed front panels, side cheeks and inset plinth. Original mesh asset identity, bounds, renderer, material, transform and collider retained.");
        }

        static void RefineBackdrop(Scene scene, StringBuilder log)
        {
            var filter = All<MeshFilter>(scene).Single(f => PathOf(f.transform) == "08 The party lot/Party stage/Backdrop");
            var renderer = filter.GetComponent<Renderer>();
            if (!renderer.enabled || !filter.gameObject.activeInHierarchy) throw new InvalidOperationException("Backdrop is not visible");
            Bounds bounds = filter.sharedMesh.bounds;
            if (Vector3.Distance(bounds.size, new Vector3(9.6f, 5, .1f)) > .001f || bounds.center.sqrMagnitude > .00001f)
                throw new InvalidOperationException("Unexpected existing backdrop footprint");
            var vertices = new List<Vector3>(); var normals = new List<Vector3>(); var uv = new List<Vector2>(); var triangles = new List<int>();
            const int segments = 240; const float width = 9.6f, height = 5, back = .05f;
            float X(int i) => -width * .5f + width * i / segments;
            float Z(int i) => -.01f - .04f * Mathf.Cos(i * 30f * Mathf.PI * 2 / segments);
            for (int row = 0; row < 2; row++)
                for (int i = 0; i <= segments; i++)
                {
                    float slope = .04f * (30f * Mathf.PI * 2 / width) * Mathf.Sin(i * 30f * Mathf.PI * 2 / segments);
                    vertices.Add(new Vector3(X(i), row == 0 ? -height * .5f : height * .5f, Z(i)));
                    normals.Add(new Vector3(slope, 0, -1).normalized); uv.Add(new Vector2(i / (float)segments, row));
                }
            for (int i = 0; i < segments; i++)
            {
                int a = i, b = i + 1, c = i + segments + 1, d = c + 1;
                triangles.AddRange(new[] { a, c, b, b, c, d });
            }
            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal)
            {
                int start = vertices.Count;
                vertices.AddRange(new[] { a, b, c, d });
                for (int i = 0; i < 4; i++) normals.Add(normal);
                uv.AddRange(new[] { Vector2.zero, Vector2.right, Vector2.one, Vector2.up });
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), normal) >= 0)
                    triangles.AddRange(new[] { start, start + 1, start + 2, start, start + 2, start + 3 });
                else triangles.AddRange(new[] { start, start + 2, start + 1, start, start + 3, start + 2 });
            }
            Quad(new Vector3(-4.8f, -2.5f, back), new Vector3(4.8f, -2.5f, back), new Vector3(4.8f, 2.5f, back), new Vector3(-4.8f, 2.5f, back), Vector3.forward);
            for (int i = 0; i < segments; i++)
                foreach (int sign in new[] { -1, 1 })
                    Quad(new Vector3(X(i), sign * 2.5f, Z(i)), new Vector3(X(i + 1), sign * 2.5f, Z(i + 1)),
                        new Vector3(X(i + 1), sign * 2.5f, back), new Vector3(X(i), sign * 2.5f, back), Vector3.up * sign);
            foreach (int i in new[] { 0, segments })
                Quad(new Vector3(X(i), -2.5f, Z(i)), new Vector3(X(i), 2.5f, Z(i)),
                    new Vector3(X(i), 2.5f, back), new Vector3(X(i), -2.5f, back), i == 0 ? Vector3.left : Vector3.right);
            var mesh = new Mesh { name = "Refined_AP_stage_backdrop" };
            mesh.SetVertices(vertices); mesh.SetNormals(normals); mesh.SetUVs(0, uv); mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds(); mesh.RecalculateTangents();
            if (Vector3.Distance(mesh.bounds.center, bounds.center) > .0001f || Vector3.Distance(mesh.bounds.size, bounds.size) > .0001f)
                throw new InvalidOperationException("Backdrop refinement changed outer dimensions");
            string path = ModelKit.MeshFolder + "/Refined_AP_stage_backdrop.asset";
            var saved = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (saved) { EditorUtility.CopySerialized(mesh, saved); Object.DestroyImmediate(mesh); EditorUtility.SetDirty(saved); }
            else { AssetDatabase.CreateAsset(mesh, path); saved = mesh; }
            filter.sharedMesh = saved; EditorUtility.SetDirty(filter);
            Finish("Assets/_Project/AfterParty/Generated/Materials/AP_Backdrop.mat", new Color(.085f, .04f, .10f), .12f, 0, log);
            log.AppendLine("Existing stage backdrop: 30 soft vertical fabric folds inside its original 9.6 x 5 x 0.1 m footprint; original renderer, material, collider and transform retained.");
        }

        public static void FinishStageSurface()
        {
            ShaderUtil.allowAsyncCompilation = false;
            const string path = "Assets/_Project/Scenes/AfterParty.unity";
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            string backup = Output + "/Backups/AfterParty_before_backdrop_refinement.unity";
            if (!File.Exists(backup)) File.Copy(path, backup);
            string structure = Structure(scene), gameplay = Gameplay(scene);
            Capture(new Vector3(4, 3.7f, 44.7f), new Vector3(4, 3.3f, 53.9f), "Stage_surface_before");
            var log = new StringBuilder(); RefineBackdrop(scene, log);
            Tune(scene, "Stage fill", 1.8f, 7, new Color(.66f, .58f, 1f), log);
            if (Structure(scene) != structure || Gameplay(scene) != gameplay) throw new InvalidOperationException("Stage surface changed scene/gameplay structure");
            AssetDatabase.SaveAssets(); EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
            scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            if (Structure(scene) != structure) throw new InvalidOperationException("Saved stage structure changed");
            Capture(new Vector3(4, 3.7f, 44.7f), new Vector3(4, 3.3f, 53.9f), "Stage_surface_after");
            File.WriteAllText(Output + "/stage-surface-verification.txt", log + "\nSaved reload and unchanged component, transform, collider and network checks PASS.\n");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        public static void ReviewStageSurface()
        {
            ShaderUtil.allowAsyncCompilation = false;
            var scene = EditorSceneManager.OpenScene("Assets/_Project/Scenes/AfterParty.unity", OpenSceneMode.Single);
            string structure = Structure(scene), gameplay = Gameplay(scene);
            Capture(new Vector3(4, 3.7f, 44.7f), new Vector3(4, 3.3f, 53.9f), "Stage_surface_saved");
            Capture(new Vector3(3.1f, 3, 49.9f), new Vector3(4, 2.13f, 52), "DJ_cabinet_saved");
            if (Structure(scene) != structure || Gameplay(scene) != gameplay) throw new InvalidOperationException("Stage render review changed scene/gameplay data");
            File.AppendAllText(Output + "/stage-surface-verification.txt", "Fresh-process graded render and unchanged scene checks PASS.\n");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        public static void ContinueFixtures()
        {
            Directory.CreateDirectory(Output + "/FixtureIsolation");
            TraceHotspots();
            var scene = EditorSceneManager.OpenScene("Assets/_Project/Scenes/AfterParty.unity", OpenSceneMode.Single);
            string structure = Structure(scene), gameplay = Gameplay(scene);
            Shots("AfterParty", "cabinet_before");
            var log = new StringBuilder(); RefineCabinet(scene, log);
            if (Structure(scene) != structure || Gameplay(scene) != gameplay) throw new InvalidOperationException("Cabinet changed scene/gameplay structure");
            AssetDatabase.SaveAssets();
            Shots("AfterParty", "cabinet_after");
            File.WriteAllText(Output + "/cabinet-verification.txt", log + "\nScene component identities, transforms, physics and network data unchanged. PASS.\n");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        public static void ReviewPipeline()
        {
            ShaderUtil.allowAsyncCompilation = false;
            foreach (string map in new[] { "AfterParty", "WhiteParty" })
            {
                var scene = EditorSceneManager.OpenScene("Assets/_Project/Scenes/" + map + ".unity", OpenSceneMode.Single);
                string structure = Structure(scene), gameplay = Gameplay(scene);
                Shots(map, "graded_review");
                if (Structure(scene) != structure || Gameplay(scene) != gameplay) throw new InvalidOperationException("Pipeline review changed scene data");
            }
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        static void TraceHotspots()
        {
            ShaderUtil.allowAsyncCompilation = false;
            var log = new StringBuilder();
            foreach (string map in new[] { "AfterParty", "WhiteParty" })
            {
                var scene = EditorSceneManager.OpenScene("Assets/_Project/Scenes/" + map + ".unity", OpenSceneMode.Single);
                bool stage = map == "AfterParty";
                Vector3 eye = stage ? new Vector3(3.1f, 3, 49.9f) : new Vector3(-19.1f, 1.7f, -15.9f);
                Vector3 target = stage ? new Vector3(4, 2.13f, 52) : new Vector3(-20.6f, 1.3f, -18);
                var lights = All<Light>(scene); var states = lights.Select(l => l.enabled).ToArray();
                var enabled = lights.Where(l => l.isActiveAndEnabled).ToArray();
                var go = new GameObject("Temporary light trace camera"); var camera = go.AddComponent<Camera>();
                camera.transform.position = eye; camera.transform.LookAt(target); camera.fieldOfView = 58;
                camera.nearClipPlane = .03f; camera.farClipPlane = 250; camera.clearFlags = CameraClearFlags.Skybox;
                var rt = RenderTexture.GetTemporary(480, 300, 24); camera.targetTexture = rt;
                var pixels = new Texture2D(480, 300, TextureFormat.RGB24, false);
                var previous = RenderTexture.active;
                try
                {
                    int Measure(Light[] group)
                    {
                        foreach (var l in lights) l.enabled = false;
                        foreach (var l in group) l.enabled = true;
                        camera.Render(); camera.Render(); RenderTexture.active = rt;
                        pixels.ReadPixels(new Rect(0, 0, 480, 300), 0, 0); pixels.Apply();
                        return pixels.GetPixels32().Count(c => c.r > 240 && c.g > 240 && c.b > 230);
                    }
                    int ambient = Measure(Array.Empty<Light>());
                    void Trace(Light[] group, int depth)
                    {
                        int clipped = Measure(group);
                        log.AppendLine($"{map}: depth {depth}, {group.Length} lights, {clipped} white pixels (ambient {ambient}).");
                        if (clipped <= ambient + 35) return;
                        if (group.Length == 1)
                        {
                            var l = group[0];
                            log.AppendLine($"HOT LIGHT: {PathOf(l.transform)} at {l.transform.position:F3}; range {l.range}; intensity {l.intensity}; color {l.color}; distance to fixture {Vector3.Distance(l.transform.position, target):F3}");
                            return;
                        }
                        int split = group.Length / 2;
                        Trace(group.Take(split).ToArray(), depth + 1); Trace(group.Skip(split).ToArray(), depth + 1);
                    }
                    Trace(enabled, 0);
                }
                finally
                {
                    for (int i = 0; i < lights.Length; i++) lights[i].enabled = states[i];
                    RenderTexture.active = previous; camera.targetTexture = null;
                    RenderTexture.ReleaseTemporary(rt); Object.DestroyImmediate(pixels); Object.DestroyImmediate(go);
                }
                File.WriteAllText(Output + "/FixtureIsolation/hotspot-trace.txt", log.ToString());
            }
        }

        public static void Survey()
        {
            Directory.CreateDirectory(Output);
            ShaderUtil.allowAsyncCompilation = false;
            var log = new StringBuilder();
            foreach (string map in Maps)
            {
                var scene = EditorSceneManager.OpenScene("Assets/_Project/Scenes/" + map + ".unity", OpenSceneMode.Single);
                log.AppendLine("\n" + map);
                foreach (var light in All<Light>(scene).Where(l => Vector3.Distance(l.transform.position, Focus(map)) < (map == "WhiteParty" ? 14 : 10)))
                    log.AppendLine($"LIGHT {PathOf(light.transform)} pos={light.transform.position:F3} type={light.type} intensity={light.intensity} range={light.range} color={light.color} shadow={light.shadows}");
                foreach (var r in All<MeshRenderer>(scene).Where(r => Vector3.Distance(r.bounds.center, Focus(map)) < (map == "WhiteParty" ? 8 : 4)))
                {
                    var mesh = r.GetComponent<MeshFilter>();
                    log.AppendLine($"MESH {PathOf(r.transform)} center={r.bounds.center:F3} size={r.bounds.size:F3} scale={r.transform.lossyScale:F3} localBounds={(mesh && mesh.sharedMesh ? mesh.sharedMesh.bounds.ToString() : "none")} materials={string.Join(",", r.sharedMaterials.Select(m => m ? AssetDatabase.GetAssetPath(m) : "missing"))}");
                }
                Shots(map, "before");
            }
            File.WriteAllText(Output + "/survey.txt", log.ToString());
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        // Run in a fresh editor process after material imports; captures never alter the scene.
        public static void VerifySaved()
        {
            ShaderUtil.allowAsyncCompilation = false;
            foreach (string map in Maps)
            {
                var scene = EditorSceneManager.OpenScene("Assets/_Project/Scenes/" + map + ".unity", OpenSceneMode.Single);
                string structure = Structure(scene), gameplay = Gameplay(scene);
                Shots(map, "after");
                if (Structure(scene) != structure || Gameplay(scene) != gameplay)
                    throw new InvalidOperationException("Review camera changed saved content: " + map);
                File.AppendAllText(Output + "/verification.txt", map + ": fresh-process render review; no scene/material edits during capture. PASS.\n");
            }
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        static int reviewMap;
        static double reviewReadyAt;
        static string reviewStructure, reviewGameplay;
        static Scene reviewScene;
        public static void ReviewOverFrames()
        {
            ShaderUtil.allowAsyncCompilation = false;
            reviewMap = -1; reviewReadyAt = 0;
            EditorApplication.update += ReviewTick;
        }
        static void ReviewTick()
        {
            try
            {
                EditorApplication.QueuePlayerLoopUpdate();
                if (EditorApplication.timeSinceStartup < reviewReadyAt) return;
                if (reviewMap >= 0)
                {
                    Shots(Maps[reviewMap], "after");
                    if (Structure(reviewScene) != reviewStructure || Gameplay(reviewScene) != reviewGameplay)
                        throw new InvalidOperationException("Frame review changed scene data");
                    File.AppendAllText(Output + "/verification.txt", Maps[reviewMap] + ": settled editor-frame capture and unchanged scene checks PASS.\n");
                }
                if (++reviewMap == Maps.Length)
                {
                    EditorApplication.update -= ReviewTick;
                    EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                    EditorApplication.Exit(0); return;
                }
                reviewScene = EditorSceneManager.OpenScene("Assets/_Project/Scenes/" + Maps[reviewMap] + ".unity", OpenSceneMode.Single);
                reviewStructure = Structure(reviewScene); reviewGameplay = Gameplay(reviewScene);
                reviewReadyAt = EditorApplication.timeSinceStartup + 2;
            }
            catch (Exception error)
            {
                Debug.LogException(error); EditorApplication.update -= ReviewTick; EditorApplication.Exit(1);
            }
        }

        public static void DiagnoseGlare()
        {
            ShaderUtil.allowAsyncCompilation = false;
            var scene = EditorSceneManager.OpenScene("Assets/_Project/Scenes/AfterParty.unity", OpenSceneMode.Single);
            var log = new StringBuilder();
            log.AppendLine($"Ambient: {RenderSettings.ambientMode} {RenderSettings.ambientIntensity}, reflection: {RenderSettings.reflectionIntensity}, sky: {RenderSettings.skybox}");
            foreach (var l in All<Light>(scene))
            {
                if (l.isActiveAndEnabled && (l.type == LightType.Directional || Vector3.Distance(l.transform.position, Focus("AfterParty")) < l.range))
                    log.AppendLine($"{PathOf(l.transform)}: color={l.color} intensity={l.intensity} range={l.range} mode={l.lightmapBakeType}");
                l.enabled = false;
            }
            Capture(new Vector3(3.1f, 3, 49.9f), new Vector3(4, 2.13f, 52), "DJ_diagnostic_no_lights");
            foreach (var probe in All<ReflectionProbe>(scene)) { log.AppendLine("Probe: " + PathOf(probe.transform)); probe.enabled = false; }
            RenderSettings.reflectionIntensity = 0; RenderSettings.ambientIntensity = 0;
            RenderSettings.ambientLight = Color.black; RenderSettings.ambientSkyColor = Color.black;
            RenderSettings.ambientEquatorColor = Color.black; RenderSettings.ambientGroundColor = Color.black;
            Capture(new Vector3(3.1f, 3, 49.9f), new Vector3(4, 2.13f, 52), "DJ_diagnostic_no_environment");
            File.WriteAllText(Output + "/glare-diagnosis.txt", log.ToString());
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        public static void IsolateFixtures()
        {
            Directory.CreateDirectory(Output + "/FixtureIsolation");
            ShaderUtil.allowAsyncCompilation = false;
            var log = new StringBuilder();
            foreach (string map in new[] { "AfterParty", "WhiteParty" })
            {
                var scene = EditorSceneManager.OpenScene("Assets/_Project/Scenes/" + map + ".unity", OpenSceneMode.Single);
                bool stage = map == "AfterParty";
                Vector3 eye = stage ? new Vector3(3.1f, 3, 49.9f) : new Vector3(-19.1f, 1.7f, -15.9f);
                Vector3 target = stage ? new Vector3(4, 2.13f, 52) : new Vector3(-20.6f, 1.3f, -18);
                var lights = All<Light>(scene);
                var states = lights.Select(l => l.enabled).ToArray();
                Capture(eye, target, "FixtureIsolation/" + map + "_baseline");
                var candidates = lights.Where(l => l.isActiveAndEnabled && (l.type == LightType.Directional || Vector3.Distance(l.transform.position, target) < l.range)).ToArray();
                foreach (var l in lights) l.enabled = false;
                Capture(eye, target, "FixtureIsolation/" + map + "_ambient");
                int index = 0;
                foreach (var light in candidates)
                {
                    light.enabled = true;
                    log.AppendLine($"{map}_{index}: {PathOf(light.transform)}, {light.type}, intensity {light.intensity}, color {light.color}, temperature {light.useColorTemperature}/{light.colorTemperature}");
                    Capture(eye, target, "FixtureIsolation/" + map + "_" + index++);
                    light.enabled = false;
                }
                for (int i = 0; i < lights.Length; i++) lights[i].enabled = states[i];
            }
            File.WriteAllText(Output + "/FixtureIsolation/lights.txt", log.ToString());
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        static void Shots(string map, string phase)
        {
            if (map == "AfterParty") Capture(new Vector3(3.1f, 3, 49.9f), new Vector3(4, 2.13f, 52), "DJ_" + phase);
            if (map == "CristalLake") Capture(new Vector3(6.2f, 1.9f, -48.3f), new Vector3(8.68f, 2.13f, -49.02f), "Boathouse_" + phase);
            if (map == "WhiteParty")
            {
                Capture(new Vector3(-27.9f, 1.7f, -15.6f), new Vector3(-29.8f, 1.05f, -16.65f), "Laundry_" + phase);
                Capture(new Vector3(-19.1f, 1.7f, -15.9f), new Vector3(-20.6f, 1.3f, -18), "Pizza_" + phase);
            }
        }
        static void Capture(Vector3 eye, Vector3 target, string name)
            => CaptureTo(eye, target, Output + "/" + name + ".png");

        internal static void CaptureTo(Vector3 eye, Vector3 target, string path, float fieldOfView = 58)
        {
            var go = new GameObject("Temporary art review camera");
            var camera = go.AddComponent<Camera>();
            camera.enabled = false;
            go.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing = true;
            camera.fieldOfView = fieldOfView; camera.nearClipPlane = .03f; camera.farClipPlane = 250;
            camera.clearFlags = CameraClearFlags.Skybox; camera.allowHDR = true;
            camera.transform.position = eye; camera.transform.LookAt(target);
            var rt = RenderTexture.GetTemporary(1440, 900, 24);
            var previous = RenderTexture.active;
            try
            {
                camera.targetTexture = rt;
                for (int frame = 0; frame < 2; frame++)
                {
                    var request = new RenderPipeline.StandardRequest { destination = rt };
                    if (RenderPipeline.SupportsRenderRequest(camera, request)) RenderPipeline.SubmitRenderRequest(camera, request);
                    else camera.Render();
                }
                RenderTexture.active = rt;
                var texture = new Texture2D(1440, 900, TextureFormat.RGB24, false);
                texture.ReadPixels(new Rect(0, 0, 1440, 900), 0, 0); texture.Apply();
                File.WriteAllBytes(path, texture.EncodeToPNG());
                Object.DestroyImmediate(texture);
            }
            finally
            {
                RenderTexture.active = previous; camera.targetTexture = null;
                RenderTexture.ReleaseTemporary(rt); Object.DestroyImmediate(go);
            }
        }
    }
}
#endif
