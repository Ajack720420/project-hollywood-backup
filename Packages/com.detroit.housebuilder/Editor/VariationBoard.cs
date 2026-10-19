using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace DetroitHouseBuilder.Editor
{
    /// <summary>
    /// "Show me options": generates N alternative seeds of a property in an isolated preview scene
    /// and renders a thumbnail of each. Locked sections stay as they are (the stored plan is reused),
    /// so locking the house and asking for variations explores yards, garages and fences around it.
    /// Applying a variation reproduces the thumbnail exactly (generation is deterministic).
    /// </summary>
    public class VariationBoard
    {
        public class Item
        {
            public int seed;
            public Texture2D thumb;
            public string summary;
            public int errors, warnings;
        }

        public readonly List<Item> items = new List<Item>();
        public DetroitProperty source;
        /// <summary>Time split of the last Build (ms): generating vs rendering.</summary>
        public double generateMs, renderMs, setupMs;

        public void Clear()
        {
            foreach (var i in items) if (i.thumb != null) Object.DestroyImmediate(i.thumb);
            items.Clear();
            source = null;
        }

        /// <summary>Render `count` new variations of p (existing ones are replaced).</summary>
        public void Build(DetroitProperty p, int count, int width, int height, IList<int> seeds = null)
        {
            Clear();
            if (p == null) return;
            source = p;
            generateMs = renderMs = 0;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var stage = new PreviewRenderUtility();
            // a one-shot render must not catch placeholder shaders that are still compiling
            bool async = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            try
            {
                SetupStage(stage);
                setupMs = clock.Elapsed.TotalMilliseconds;
                for (int i = 0; i < count; i++)
                {
                    if (!Application.isBatchMode &&
                        EditorUtility.DisplayCancelableProgressBar("Detroit House Builder", $"Rendering variation {i + 1} / {count}", (i + 0.5f) / count))
                        break;
                    int seed = seeds != null && i < seeds.Count ? seeds[i] : DhbEditor.NewSeed();
                    items.Add(RenderOne(stage, p, seed, width, height));
                }
            }
            finally
            {
                ShaderUtil.allowAsyncCompilation = async;
                stage.Cleanup();
                EditorUtility.ClearProgressBar();
            }
        }

        static void SetupStage(PreviewRenderUtility stage)
        {
            var cam = stage.camera;
            cam.fieldOfView = 36f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 400f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.66f, 0.74f, 0.82f);
            // afternoon sun from the front-left (lights the street facade), cool fill from the right
            var sun = stage.lights[0];
            sun.type = LightType.Directional;
            sun.intensity = 1.35f;
            sun.color = new Color(1f, 0.95f, 0.86f);
            sun.transform.rotation = Quaternion.Euler(42f, 32f, 0f);
            sun.shadows = LightShadows.Soft;
            var fill = stage.lights[1];
            fill.type = LightType.Directional;
            fill.intensity = 0.45f;
            fill.color = new Color(0.75f, 0.82f, 0.95f);
            fill.transform.rotation = Quaternion.Euler(28f, -130f, 0f);
            stage.ambientColor = new Color(0.42f, 0.45f, 0.50f);
        }

        Item RenderOne(PreviewRenderUtility stage, DetroitProperty src, int seed, int w, int h)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var go = new GameObject("DHB_Variation") { hideFlags = HideFlags.HideAndDontSave };
            stage.AddSingleGO(go);
            var p = go.AddComponent<DetroitProperty>();
            try
            {
                p.catalog = src.catalog;
                p.materials = src.materials;
                p.archetype = src.archetype;
                p.buildColliders = false;
                p.spec = src.spec.Clone();
                p.locks = src.locks.Clone();
                p.plan = src.plan != null && src.plan.valid ? JsonUtility.FromJson<PropertyPlan>(JsonUtility.ToJson(src.plan)) : new PropertyPlan();
                p.seeds = src.seeds.Clone();
                p.Randomize(seed);

                var pl = p.plan;
                var lot = pl.lot;
                var hp = pl.house;
                // trees between the street and the facade would hide the house in a small picture
                var front = go.transform.Find("VEGETATION/FRONT");
                if (front != null)
                    foreach (Transform plant in front)
                    {
                        if (plant.localPosition.z >= hp.z) continue;
                        var rs = plant.GetComponentsInChildren<Renderer>(true);
                        float top = 0f;
                        foreach (var r in rs) top = Mathf.Max(top, r.bounds.max.y);
                        if (top > 3f) foreach (var r in rs) r.enabled = false;
                    }
                var target = new Vector3(hp.x + hp.width * 0.5f, 1.4f, hp.z + hp.depth * 0.4f);
                var eye = new Vector3(target.x - 10f, 12.5f, lot.CurbZ - 9f);
                stage.camera.transform.position = eye;
                stage.camera.transform.LookAt(target);
                generateMs += clock.Elapsed.TotalMilliseconds;

                clock.Restart();
                stage.BeginStaticPreview(new Rect(0, 0, w, h));
                stage.Render(true);
                var tex = stage.EndStaticPreview();
                renderMs += clock.Elapsed.TotalMilliseconds;
                tex.name = "DHB_Variation_" + seed;
                tex.hideFlags = HideFlags.HideAndDontSave;
                int err = 0, warn = 0;
                foreach (var i in p.issues)
                {
                    if (i.severity == IssueSeverity.Error) err++;
                    else if (i.severity == IssueSeverity.Warning) warn++;
                }
                return new Item { seed = seed, thumb = tex, summary = p.Summary(), errors = err, warnings = warn };
            }
            finally
            {
                PropertyBuilder.DestroyWithMeshes(go);
            }
        }
    }
}
