#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using ProjectHollywood.Gameplay;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using L = ProjectHollywood.Gameplay.WhitePartyLayout;

namespace ProjectHollywood.Editor.WhiteParty
{
    // The party's front door to the street: the kerb outside the townhouse kept clear for Diddy's car and two blacked-out
    // escort SUVs (cover on 360th St's long open run), a white canopy over the red carpet from the kerb to the gate, the
    // step-and-repeat in the forecourt behind its press line, and two searchlights on the roof swinging their beams across
    // the sky so the party can be found from anywhere on the map.
    public static partial class WhitePartyBuilder
    {
        static void Arrival(Transform dressingRoot, Transform col)
        {
            var g = Group(townhouseRoot, "Arrival");
            float kerbZ = L.StreetHalf - 1.15f;
            Car(g, "benz", new Vector3(35f, 0f, kerbZ), 270, 5f);
            foreach (float x in new[] { 28.4f, 41.8f }) Paint(Car(g, "greensuv", new Vector3(x, 0f, kerbZ), 270, 5.2f), "EscortBlack", new Color(.13f, .13f, .14f));
            Canopy(g, col);
            StepAndRepeat(g, col);
            Searchlights(g, col);
            log.Add("Arrival: escort cars, canopy, step-and-repeat, searchlights");
        }

        /// <summary>Re-covers every material on a parked car with one tinted copy of its own (the GLBs share one atlas each).</summary>
        static void Paint(Transform car, string name, Color tint)
        {
            if (!car) return;
            var renderers = car.GetComponentsInChildren<Renderer>(true);
            var source = renderers.SelectMany(r => r.sharedMaterials).FirstOrDefault(m => m);
            if (!source) return;
            // Made fresh once per build (from this car's own material), then shared by every car painted the same.
            if (!matCache.TryGetValue(name, out var m) || !m)
            {
                string path = Mats + "/WP_" + name + ".mat";
                if (AssetDatabase.LoadAssetAtPath<Material>(path)) AssetDatabase.DeleteAsset(path);
                m = new Material(source); AssetDatabase.CreateAsset(m, path);
                foreach (var p in new[] { "baseColorFactor", "_BaseColor", "_Color" }) if (m.HasProperty(p)) m.SetColor(p, tint);
                foreach (var p in new[] { "roughnessFactor" }) if (m.HasProperty(p)) m.SetFloat(p, .25f);
                EditorUtility.SetDirty(m);
                matCache[name] = m;
            }
            foreach (var r in renderers) r.sharedMaterials = r.sharedMaterials.Select(x => x ? m : x).ToArray();
        }

        // Over the sidewalk from the kerb to the forecourt gate: four brass posts, a pitched white roof with a scalloped
        // valance, the party's name on the street end, a run of bulbs under the ridge and the carpet underfoot.
        static void Canopy(Transform g, Transform col)
        {
            float z0 = L.StreetHalf + .35f, z1 = L.StreetFront - .2f, x0 = 33.6f, x1 = 36.4f, h = 3.1f, mid = (z0 + z1) * .5f, len = z1 - z0;
            var posts = new Mb(1f); var cloth = new Mb(1.5f); var valance = new Mb(1f); var bulbs = new Mb(1f); var snowy = new Mb(2f);
            foreach (float x in new[] { x0, x1 })
                foreach (float z in new[] { z0, z1 })
                {
                    posts.Cylinder(new Vector3(x, L.SidewalkTop, z), .05f, h - L.SidewalkTop, 12);
                    posts.Cylinder(new Vector3(x, L.SidewalkTop, z), .11f, .06f, 12);
                    Solid(col, "Canopy post", new Vector3(x, h * .5f, z), new Vector3(.14f, h, .14f));
                }
            foreach (int side in new[] { -1, 1 })
            {
                var c = new Vector3(35f + side * .74f, h + .19f, mid);
                var tiltRot = Quaternion.Euler(0, 0, -side * 14f);
                cloth.Box(c, new Vector3(1.62f, .04f, len + .5f), tiltRot);
                snowy.Box(c + Vector3.up * .05f, new Vector3(1.5f, .05f, len + .4f), tiltRot);
                // Scalloped valance down each long side.
                for (float z = z0 - .2f; z < z1 + .2f; z += .45f)
                    valance.Blob(new Vector3(35f + side * 1.52f, h - .05f, z + .22f), new Vector3(.03f, .2f, .24f), 3, 8);
                valance.Box(new Vector3(35f + side * 1.52f, h + .06f, mid), new Vector3(.04f, .14f, len + .5f));
            }
            // The street end: a board under the gable with the party's name.
            valance.Box(new Vector3(35f, h + .05f, z0 - .25f), new Vector3(3.1f, .38f, .04f));
            for (float t = 0; t <= 1.001f; t += 1f / 14f) bulbs.Blob(new Vector3(35f, h + .3f, z0 + t * len) + Vector3.down * Mathf.Sin(t * Mathf.PI) * .12f, Vector3.one * .045f, 3, 6);
            Merged(g, "Canopy posts", brass, posts);
            Merged(g, "Canopy roof", whiteCloth, cloth);
            Merged(g, "Canopy valance", whiteCloth, valance);
            Merged(g, "Canopy bulbs", warmWindow, bulbs, false);
            Merged(snowRoot, "Canopy snow", snow, snowy, false);
            SignText(g, "THE  WHITE  PARTY", new Vector3(35f, h + .05f, z0 - .28f), 0, .022f, new Color(.95f, .76f, .32f));
            PointLight(night, "Canopy light source", new Vector3(35f, h - .2f, mid), new Color(1f, .82f, .6f), 2.2f, 7f, true);
            // The carpet carries on across the sidewalk to the kerb.
            Block(g, "Red carpet (sidewalk)", new Vector3(35f, L.SidewalkTop + .006f, (L.StreetHalf + .2f + L.StreetFront) * .5f), new Vector3(1.6f, .012f, L.StreetFront - L.StreetHalf - .2f), velvet, false, 1f, 0, false);
        }

        // In the forecourt, west of the stoop: the white board the guests are photographed against (CIROQUE and WHITE
        // PARTY repeated), lit by the facade floods, and a press line of brass stanchions and velvet rope in front of it.
        static void StepAndRepeat(Transform g, Transform col)
        {
            float x0 = 24.4f, x1 = 31.6f, z = 12.45f, top = 2.55f, foot = L.SidewalkTop;
            var board = new Mb(1f); var frame = new Mb(1f);
            board.Span(new Vector3(x0, foot + .1f, z), new Vector3(x1, top, z + .06f));
            frame.Span(new Vector3(x0 - .06f, foot, z - .02f), new Vector3(x0, top + .06f, z + .08f));
            frame.Span(new Vector3(x1, foot, z - .02f), new Vector3(x1 + .06f, top + .06f, z + .08f));
            frame.Span(new Vector3(x0, top, z - .02f), new Vector3(x1, top + .06f, z + .08f));
            foreach (float x in new[] { x0 - .03f, x1 + .03f }) frame.Span(new Vector3(x - .3f, foot, z - .3f), new Vector3(x + .3f, foot + .03f, z + .36f));
            Merged(g, "Step and repeat", Mat("StepRepeatBoard", new Color(.97f, .97f, .96f), .4f), board);
            Merged(g, "Step and repeat frame", chrome, frame);
            Solid(col, "Step and repeat", new Vector3((x0 + x1) * .5f, (foot + top) * .5f, z + .03f), new Vector3(x1 - x0 + .12f, top - foot, .16f));
            int row = 0;
            for (float y = top - .32f; y > foot + .35f; y -= .42f, row++)
                for (float x = x0 + .55f + (row % 2) * .6f; x < x1 - .4f; x += 1.2f)
                {
                    bool party = ((int)((x - x0) / 1.2f) + row) % 2 == 0;
                    SignText(g, party ? "WHITE PARTY" : "CIROQUE", new Vector3(x, y, z - .006f), 0, party ? .0105f : .012f,
                        party ? new Color(.08f, .08f, .12f) : new Color(.72f, .55f, .2f));
                }
            // The press line: brass stanchions with red velvet ropes sagging between them.
            var posts = new Mb(1f); var rope = new Mb(1f);
            float lineZ = 11f;
            var stops = new List<Vector3>();
            for (float x = x0 + .2f; x <= x1 - .1f; x += 1.75f) stops.Add(new Vector3(x, foot, lineZ));
            foreach (var p in stops)
            {
                posts.Cylinder(p, .16f, .03f, 14); posts.Cylinder(p, .025f, .95f, 10); posts.Blob(p + Vector3.up * .98f, Vector3.one * .045f, 3, 8);
                Solid(col, "Stanchion", p + Vector3.up * .48f, new Vector3(.12f, .95f, .12f));
            }
            for (int i = 0; i + 1 < stops.Count; i++)
            {
                var a = stops[i] + Vector3.up * .93f; var b = stops[i + 1] + Vector3.up * .93f;
                const int bits = 12;
                for (int k = 0; k < bits; k++)
                {
                    float t0 = k / (float)bits, t1 = (k + 1) / (float)bits;
                    var p0 = Vector3.Lerp(a, b, t0) + Vector3.down * Mathf.Sin(t0 * Mathf.PI) * .16f;
                    var p1 = Vector3.Lerp(a, b, t1) + Vector3.down * Mathf.Sin(t1 * Mathf.PI) * .16f;
                    rope.Box((p0 + p1) * .5f, new Vector3(.035f, .035f, (p1 - p0).magnitude + .01f), Quaternion.LookRotation(p1 - p0));
                }
            }
            Merged(g, "Press line stanchions", brass, posts);
            Merged(g, "Press line ropes", velvet, rope, false);
        }

        // Two searchlights on the roof's front corners. The heads swing (SearchlightSweep, cosmetic); each beam is a fan of
        // crossed planes of additive light, soft at their edges and fading out along their length, so it reads as a soft
        // shaft from any side (nested cones showed hard stripes from a distance).
        static void Searchlights(Transform g, Transform col)
        {
            var specs = new[] { (at: new Vector3(23.7f, R, 14.35f), yaw: 158f, phase: 0f), (at: new Vector3(46.3f, R, 14.35f), yaw: 202f, phase: 2.4f) };
            var housing = Mat("SearchlightHousing", new Color(.2f, .21f, .22f), .55f, .6f);
            var lens = Mat("SearchlightLens", new Color(1f, 1f, .95f), .9f, 0, null, null, new Color(9f, 9f, 8f));
            for (int n = 0; n < specs.Length; n++)
            {
                var (at, yaw, phase) = specs[n];
                var stand = new Mb(1f);
                stand.Cylinder(at, .5f, .22f, 18);
                stand.Span(at + new Vector3(-.56f, .22f, -.07f), at + new Vector3(-.46f, 1.05f, .07f));
                stand.Span(at + new Vector3(.46f, .22f, -.07f), at + new Vector3(.56f, 1.05f, .07f));
                Merged(g, "Searchlight stand", housing, stand);
                Solid(col, "Searchlight", at + Vector3.up * .55f, new Vector3(1.15f, 1.1f, 1.15f));
                PointLight(g, "Searchlight spill", at + Vector3.up * 1.6f, new Color(.85f, .9f, 1f), 1.2f, 5f);

                var head = Group(g, "Searchlight head");
                head.position = at + Vector3.up * .95f;
                var sweep = head.gameObject.AddComponent<SearchlightSweep>();
                sweep.baseYaw = yaw; sweep.phase = phase;
                head.rotation = SearchlightSweep.Pose(sweep.baseYaw, sweep.yawSwing, sweep.tilt, sweep.tiltSwing, sweep.period, sweep.phase, 0f);
                var drum = new Mb(1f); drum.Cylinder(new Vector3(0, -.42f, 0), .4f, .8f, 20);
                for (int k = 0; k < 4; k++) drum.Cylinder(new Vector3(0, -.36f + k * .18f, 0), .43f, .04f, 20);
                var glass = new Mb(1f); glass.Cylinder(new Vector3(0, .38f, 0), .36f, .02f, 20);
                Moving(Merged(head, "Searchlight drum", housing, drum));
                Moving(Merged(head, "Searchlight lens", lens, glass, false));
                var beam = new GameObject("Searchlight beam"); beam.transform.SetParent(head, false);
                beam.AddComponent<MeshFilter>().sharedMesh = SaveMesh(BeamMesh(95f), "WP_Searchlight_beam_" + n);
                var r = beam.AddComponent<MeshRenderer>(); r.sharedMaterial = BeamMaterial("SearchlightBeam", .21f);
                r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            }
        }

        /// <summary>Not static: the sweep turns it (static batching would bake it where it stood).</summary>
        static void Moving(GameObject go) { if (go) go.isStatic = false; }

        /// <summary>
        /// The shaft up local +Y: six planes fanned round the axis for the wide glow and six narrower ones for the core
        /// (dimmer through vertex alpha, one material). u runs across each plane, v from the lens (0) to the far end (1).
        /// </summary>
        static Mesh BeamMesh(float length)
        {
            var verts = new List<Vector3>(); var uv = new List<Vector2>(); var tris = new List<int>(); var colours = new List<Color>();
            foreach (var (r0, r1, weight) in new[] { (.4f, 7.5f, .55f), (.25f, 2.6f, 1f) })
                for (int i = 0; i < 6; i++)
                {
                    float a = i * Mathf.PI / 6f; var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    int k = verts.Count;
                    verts.Add(-d * r0 + Vector3.up * .4f); verts.Add(d * r0 + Vector3.up * .4f);
                    verts.Add(-d * r1 + Vector3.up * length); verts.Add(d * r1 + Vector3.up * length);
                    uv.Add(new Vector2(0, 0)); uv.Add(new Vector2(1, 0)); uv.Add(new Vector2(0, 1)); uv.Add(new Vector2(1, 1));
                    for (int c = 0; c < 4; c++) colours.Add(new Color(1f, 1f, 1f, weight));
                    tris.AddRange(new[] { k, k + 2, k + 1, k + 1, k + 2, k + 3 });
                }
            var mesh = new Mesh();
            mesh.SetVertices(verts); mesh.SetUVs(0, uv); mesh.SetColors(colours); mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            return mesh;
        }

        static Material BeamMaterial(string name, float alpha)
        {
            if (matCache.TryGetValue(name, out var cached) && cached) return cached;
            string path = Mats + "/WP_" + name + ".mat";
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
            m.shader = shader;
            m.SetTexture("_BaseMap", BeamFade());
            m.SetColor("_BaseColor", new Color(.82f, .87f, 1f, alpha));
            m.SetFloat("_Surface", 1); m.SetFloat("_Blend", 2); m.SetFloat("_Cull", 0);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.One); m.SetFloat("_ZWrite", 0);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.SetOverrideTag("RenderType", "Transparent"); m.renderQueue = 3100;
            EditorUtility.SetDirty(m);
            return matCache[name] = m;
        }

        /// <summary>The beam's fall-off: soft across each plane (u), full at the lens and gone at the far end (v).</summary>
        static Texture2D BeamFade()
        {
            string path = AssetRoot + "/Generated/WP_BeamFade3.png";
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (tex) return tex;
            var t = new Texture2D(32, 128, TextureFormat.RGBA32, false);
            for (int y = 0; y < 128; y++)
                for (int x = 0; x < 32; x++)
                {
                    float v = y / 127f, u = Mathf.Abs(x / 31f * 2f - 1f);
                    float across = Mathf.Pow(1f - u, 2.2f), along = Mathf.Pow(1f - v, 1.2f) * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(v / .015f));
                    t.SetPixel(x, y, new Color(1f, 1f, 1f, across * along));
                }
            t.Apply();
            System.IO.File.WriteAllBytes(path, t.EncodeToPNG());
            Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(path);
            if (AssetImporter.GetAtPath(path) is TextureImporter ti) { ti.alphaIsTransparency = true; ti.wrapMode = TextureWrapMode.Clamp; ti.mipmapEnabled = false; ti.SaveAndReimport(); }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }
}
#endif
