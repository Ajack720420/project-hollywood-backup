#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ProjectHollywood.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor
{
    /// <summary>
    /// Root 24 (2026-10-24): the house interiors and the Wal-Debt back of house stop looking bare, and the house fronts stop
    /// flickering.
    /// - Flicker: every house's ground-floor slab and the slab between its storeys reached exactly to the siding, so their
    ///   edges z-fought with it along the floor line and under the eaves. They are drawn by copies pulled 3 cm inside the
    ///   walls (and the doorway treads by copies 4 mm in); the originals keep their colliders and stop drawing. Same for the
    ///   corner where Wal-Debt's rear wall ran through its south wall.
    /// - House walls: one generated wall per home, laid out in metres on the walls' metric UVs (height above the floor):
    ///   painted beadboard to 0.9 m, a chair rail, patterned wallpaper and a crown moulding under the 2.57 m ceiling,
    ///   repeating every 2.73 m so the upper storey lines up too. Written into the homes' own wall materials, so every wall
    ///   that uses them (linings, partitions, closets, merged cells) changes at once. Finer, smoother ceilings.
    /// - Wal-Debt: painted block walls, polished concrete floor and acoustic tiles (copies with metric UVs), and the back of
    ///   house (staff passage and security nook) dressed with racks of stock, a pallet, a break counter, a notice board, a
    ///   time clock, cleaning gear and signs. Racks, counter and pallet have collision: re-bake navigation afterwards.
    /// Re-runnable: the previous run's copies are removed and the renderers it hid are shown again before it applies.
    /// </summary>
    public static class SurfaceFinishPass
    {
        const string ScenePath = "Assets/_Project/Scenes/DetroitNeighborhood.unity";
        const string RootName = "24 Surface finish 2026-10-24 — house walls, Wal-Debt back of house, flicker fixes";
        const string Folder = "Assets/_Project/SurfaceFinish20261024";
        const string Report = "Recordings/SurfaceFinish_2026-10-24";
        const string TwinPrefix = "SF24 twin — ";
        static string RecordPath => Folder + "/hidden_renderers.txt";

        static Transform _root; static readonly List<string> _log = new List<string>(); static readonly List<Renderer> _hidden = new List<Renderer>();
        // World-axis cuts (metres) per copy, low side and high side, applied together at the end.
        static readonly Dictionary<GameObject, (Renderer original, Vector3 low, Vector3 high)> _cuts = new Dictionary<GameObject, (Renderer, Vector3, Vector3)>();
        static void Cut(GameObject twin, Renderer original, Vector3 low, Vector3 high)
        {
            if (_cuts.TryGetValue(twin, out var c)) { low = Vector3.Max(low, c.low); high = Vector3.Max(high, c.high); }
            _cuts[twin] = (original, low, high);
        }

        // ------------------------------------------------------------------ entry points

        [MenuItem("ProjectHollywood/Detroit/Surface Finish Pass (2026-10-24)")]
        public static void Apply()
        {
            Directory.CreateDirectory(Report); EnsureFolder(Folder + "/Textures"); EnsureFolder(Folder + "/Materials"); EnsureFolder(Folder + "/Meshes");
            string backup = Report + "/DetroitNeighborhood.before-surface-finish.unity";
            if (!File.Exists(backup)) File.Copy(ScenePath, backup);
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            _log.Clear(); _hidden.Clear(); _cuts.Clear();
            Undo();
            _root = new GameObject(RootName).transform;
            HouseWalls();   // not inside StartAssetEditing: the generated textures must import before they are assigned
            AssetDatabase.SaveAssets();
            HouseFlicker();
            HouseWallUvs();
            ResolveCoplanar();
            ResolveInnerCoplanar();
            foreach (var kv in _cuts) Shrink(kv.Key, kv.Value.original, kv.Value.low, kv.Value.high);
            WalDebtSurfaces();
            WalDebtBackOfHouse();
            File.WriteAllLines(RecordPath, _hidden.Where(r => r).Select(r => IndexPath(r.transform)));
            AssetDatabase.ImportAsset(RecordPath);
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
            File.WriteAllText(Report + "/applied.txt", string.Join("\n", _log));
            Debug.Log("[SurfaceFinish] applied\n" + string.Join("\n", _log));
        }

        /// <summary>Apply, re-bake the player navigation (the new racks have collision) and run the expansion validation.</summary>
        public static void ApplyAndVerify()
        {
            Apply();
            Expansion.ExpansionBuilder.BakePlayerNavigation();
            Expansion.ExpansionValidation.Run();
        }

        // Shows what the last run hid and removes its copies and its root.
        static void Undo()
        {
            if (File.Exists(RecordPath))
                foreach (var path in File.ReadAllLines(RecordPath))
                {
                    var t = ResolveIndexPath(path);
                    if (t && t.TryGetComponent<Renderer>(out var r)) r.enabled = true;
                }
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include).Where(t => t && t.name.StartsWith(TwinPrefix)).ToList())
                if (t) Object.DestroyImmediate(t.gameObject);
            var old = GameObject.Find(RootName); if (old) Object.DestroyImmediate(old);
        }

        // ------------------------------------------------------------------ paths that survive a save (sibling indices)

        static string IndexPath(Transform t)
        {
            var parts = new List<string>();
            for (; t.parent; t = t.parent) parts.Add(t.GetSiblingIndex().ToString());
            parts.Add(t.name); parts.Reverse();
            return string.Join("/", parts);
        }

        static Transform ResolveIndexPath(string path)
        {
            var parts = path.Split('/');
            var root = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include).FirstOrDefault(t => !t.parent && t.name == parts[0]);
            for (int i = 1; root && i < parts.Length; i++)
            {
                int index = int.Parse(parts[i]);
                root = index < root.childCount ? root.GetChild(index) : null;
            }
            return root;
        }

        static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder)) return;
            EnsureFolder(Path.GetDirectoryName(folder).Replace('\\', '/'));
            AssetDatabase.CreateFolder(Path.GetDirectoryName(folder).Replace('\\', '/'), Path.GetFileName(folder));
        }

        // ------------------------------------------------------------------ copies that draw instead of an original

        // A child of the original with its own mesh and materials; the original stops drawing (its collider stays).
        static GameObject Twin(Renderer original, string label, Mesh mesh = null, Material[] materials = null)
        {
            var filter = original.GetComponent<MeshFilter>();
            var go = new GameObject(TwinPrefix + label);
            go.transform.SetParent(original.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh ? mesh : filter.sharedMesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = materials ?? original.sharedMaterials;
            r.shadowCastingMode = original.shadowCastingMode; r.receiveShadows = original.receiveShadows;
            r.lightProbeUsage = original.lightProbeUsage; r.reflectionProbeUsage = original.reflectionProbeUsage;
            GameObjectUtility.SetStaticEditorFlags(go, GameObjectUtility.GetStaticEditorFlags(original.gameObject));
            go.layer = original.gameObject.layer;
            original.enabled = false; _hidden.Add(original);
            return go;
        }

        // Shrinks a copy's world box per side (metres), keeping it where it was otherwise. Works for boxes square to the
        // world (all the houses and the store are), in the original's own space.
        static void Shrink(GameObject twin, Renderer original, Vector3 lowSide, Vector3 highSide)
        {
            var b = twin.GetComponent<MeshFilter>().sharedMesh.bounds;
            var t = original.transform;
            Vector3 f = Vector3.one, shift = Vector3.zero;
            for (int axis = 0; axis < 3; axis++)
            {
                Vector3 local = Vector3.zero; local[axis] = 1f;
                Vector3 world = t.TransformVector(local); float worldLength = world.magnitude * b.size[axis];
                if (worldLength < .001f) continue;
                int w = Mathf.Abs(world.x) > Mathf.Abs(world.y) ? (Mathf.Abs(world.x) > Mathf.Abs(world.z) ? 0 : 2) : (Mathf.Abs(world.y) > Mathf.Abs(world.z) ? 1 : 2);
                bool positive = world[w] > 0f;
                float cutLow = positive ? lowSide[w] : highSide[w], cutHigh = positive ? highSide[w] : lowSide[w];   // in this local axis' own direction
                f[axis] = Mathf.Max(.01f, (worldLength - cutLow - cutHigh) / worldLength);
                shift[axis] = (cutLow - cutHigh) * .5f / world.magnitude;   // local units
            }
            twin.transform.localScale = f;
            twin.transform.localPosition = new Vector3(b.center.x * (1f - f.x), b.center.y * (1f - f.y), b.center.z * (1f - f.z)) + shift;
        }

        // A copy of a mesh with UVs in metres, projected along the face's own axis in world space.
        static Mesh MetricCopy(Renderer original, string name)
        {
            var source = original.GetComponent<MeshFilter>().sharedMesh;
            var mesh = Object.Instantiate(source); var v = mesh.vertices; var n = mesh.normals; var uv = new Vector2[v.Length];
            var t = original.transform;
            for (int i = 0; i < v.Length; i++)
            {
                Vector3 p = t.TransformPoint(v[i]), d = t.TransformDirection(n[i]);
                uv[i] = Mathf.Abs(d.y) > .55f ? new Vector2(p.x, p.z) : Mathf.Abs(d.x) > .55f ? new Vector2(p.z, p.y) : new Vector2(p.x, p.y);
            }
            mesh.uv = uv; mesh.RecalculateTangents(); mesh.name = name;
            string path = $"{Folder}/Meshes/{Safe(name)}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing) { EditorUtility.CopySerialized(mesh, existing); Object.DestroyImmediate(mesh); return existing; }
            AssetDatabase.CreateAsset(mesh, path); return mesh;
        }

        static uint Fnv(string s) { uint h = 2166136261; foreach (char c in s) { h ^= c; h *= 16777619; } return h; }

        static string Safe(string s) => new string(s.Select(c => char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : '_').ToArray());

        // ------------------------------------------------------------------ 1. house fronts stop flickering

        static void HouseFlicker()
        {
            var lots = GameObject.Find("02 Modular Detroit lots").transform;
            int slabs = 0, treads = 0;
            foreach (Transform lot in lots)
            {
                var house = lot.Find("HOUSE"); if (!house) continue;
                foreach (var r in house.GetComponentsInChildren<MeshRenderer>(false).Where(r => r.enabled && r.transform.parent == house))
                {
                    if (r.name == "Ground floor" || r.name == "Ground floor ceiling")
                    {
                        var twin = Twin(r, r.name + " (inside the walls)");
                        Cut(twin, r, new Vector3(.03f, 0f, .03f), new Vector3(.03f, 0f, .03f));
                        slabs++;
                    }
                    else if (r.name == "Accessible doorway tread")
                    {
                        var twin = Twin(r, r.name + " (off the lining)");
                        Cut(twin, r, new Vector3(.004f, 0f, .004f), new Vector3(.004f, 0f, .004f));
                        treads++;
                    }
                }
            }
            // Wal-Debt: the rear wall ran through the south wall's corner; stop it at the south wall's inside face.
            var shell = GameObject.Find("Shell — floor, walls, roof and storefront")?.transform;
            var rear = shell ? shell.GetComponentsInChildren<MeshRenderer>().FirstOrDefault(r => r.name == "Rear wall (east run)") : null;
            var south = shell ? shell.GetComponentsInChildren<MeshRenderer>().FirstOrDefault(r => r.name == "East wall") : null;
            if (rear && south)
            {
                float cut = south.bounds.max.z - rear.bounds.min.z + .004f;
                var twin = Twin(rear, "Rear wall (east run) (clear of the corner)");
                Cut(twin, rear, new Vector3(0f, 0f, cut), Vector3.zero);
                _log.Add($"Wal-Debt rear wall stops {cut:F2} m short of the south wall's outer face");
            }
            _log.Add($"Flicker: {slabs} floor/ceiling slabs drawn 3 cm inside the siding, {treads} doorway treads 4 mm off the wall lining");
        }

        // ------------------------------------------------------------------ 2. house walls

        sealed class Palette
        {
            public string name; public int pattern; public Color paper, ink, ink2, wainscot, trim;
        }

        static readonly Palette[] Palettes =
        {
            new Palette { name = "sage stripe",        pattern = 0, paper = Hex("A9B59C"), ink = Hex("E9E3CF"), ink2 = Hex("8E9B80"), wainscot = Hex("EFE9DC"), trim = Hex("F5F2EA") },
            new Palette { name = "oxblood damask",     pattern = 1, paper = Hex("7C3236"), ink = Hex("94464A"), ink2 = Hex("B38A55"), wainscot = Hex("EEE5D4"), trim = Hex("F3EEE3") },
            new Palette { name = "navy and gold trellis", pattern = 2, paper = Hex("34445F"), ink = Hex("C7AE76"), ink2 = Hex("4A5B78"), wainscot = Hex("E8E3D6"), trim = Hex("F2EFE6") },
            new Palette { name = "dusty rose sprig",   pattern = 3, paper = Hex("DDBDB4"), ink = Hex("8E5157"), ink2 = Hex("71825C"), wainscot = Hex("F2ECE3"), trim = Hex("F7F4EE") },
            new Palette { name = "mustard damask",     pattern = 1, paper = Hex("C7A35A"), ink = Hex("D8BA7A"), ink2 = Hex("9C7B3C"), wainscot = Hex("ECE4D1"), trim = Hex("F4EFE4") },
            new Palette { name = "teal stripe",        pattern = 0, paper = Hex("3F6F6C"), ink = Hex("E3DCC7"), ink2 = Hex("2F5755"), wainscot = Hex("F1ECE1"), trim = Hex("F6F3EC") },
            new Palette { name = "dove grey trellis",  pattern = 2, paper = Hex("A3A8AB"), ink = Hex("EEECE6"), ink2 = Hex("8A9094"), wainscot = Hex("FAF8F3"), trim = Hex("FBFAF6") },
            new Palette { name = "olive sprig",        pattern = 3, paper = Hex("E4DDC6"), ink = Hex("6E793D"), ink2 = Hex("A0614A"), wainscot = Hex("D7D1BE"), trim = Hex("EFEBDF") },
        };

        static Color Hex(string h) { ColorUtility.TryParseHtmlString("#" + h, out var c); return c; }

        // The wall in metres: the texture covers 0.6 m across and one storey (2.73 m floor to floor) up.
        const float WallWidth = .6f, Storey = 2.73f, Dado = .9f, RailTop = .975f, Ceiling = 2.57f, CrownDepth = .13f;
        const int WallPx = 512, WallPy = 2048;

        static void HouseWalls()
        {
            var normals = new Texture2D[4];
            var masks = new Texture2D[4];
            for (int i = 0; i < 8; i++)
            {
                var p = Palettes[i];
                var color = MakeTexture($"SF_Wall_Home{i + 1:00}_Color", WallPx, WallPy, (x, y) => WallColor(p, x, y), false, false);
                if (!normals[p.pattern]) normals[p.pattern] = MakeNormal($"SF_Wall_Pattern{p.pattern}_Normal", WallPx, WallPy, WallPx / WallWidth, WallPy / Storey, (x, y) => WallHeight(p.pattern, x, y), 1.4f);
                if (!masks[p.pattern]) masks[p.pattern] = MakeTexture($"SF_Wall_Pattern{p.pattern}_Mask", 128, 512, (x, y) => WallMask(x * WallWidth / 128f, y * Storey / 512f), true, false);
                foreach (var name in new[] { $"Flint_PaintedPlaster_Home{i + 1:00}", $"Flint_Accent_Home{i + 1:00}" })
                {
                    var mat = AssetDatabase.LoadAssetAtPath<Material>($"Assets/_Project/DetroitInteriorPolish/Materials/{name}.mat");
                    if (!mat) { _log.Add("missing wall material " + name); continue; }
                    Dress(mat, color, normals[p.pattern], masks[p.pattern], new Vector2(1f / WallWidth, 1f / Storey), 1f);
                }
                var ceiling = AssetDatabase.LoadAssetAtPath<Material>($"Assets/_Project/DetroitInteriorPolish/Materials/Flint_Ceiling_Home{i + 1:00}.mat");
                if (ceiling)
                {
                    // Finer grain and a gentler relief than the blotchy 2.2 m plaster: a painted ceiling.
                    ceiling.SetTextureScale("_BaseMap", Vector2.one * 5.5f); ceiling.SetFloat("_BumpScale", .18f);
                    ceiling.SetColor("_BaseColor", new Color(.97f, .95f, .91f)); ceiling.SetFloat("_Smoothness", .35f);
                    EditorUtility.SetDirty(ceiling);
                }
                _log.Add($"Home {i + 1:00}: {p.name} wallpaper over painted beadboard, chair rail and crown");
            }
        }

        static void Dress(Material mat, Texture color, Texture normal, Texture mask, Vector2 tiling, float normalScale)
        {
            mat.shader = Shader.Find("Universal Render Pipeline/Lit");
            mat.SetColor("_BaseColor", Color.white); mat.SetColor("_Color", Color.white);
            mat.SetTexture("_BaseMap", color); mat.SetTextureScale("_BaseMap", tiling); mat.SetTextureOffset("_BaseMap", Vector2.zero);
            mat.SetTexture("_BumpMap", normal); mat.SetTextureScale("_BumpMap", tiling); mat.SetFloat("_BumpScale", normalScale); mat.EnableKeyword("_NORMALMAP");
            if (mask)
            {
                mat.SetTexture("_MetallicGlossMap", mask); mat.SetTextureScale("_MetallicGlossMap", tiling);
                mat.SetFloat("_Smoothness", 1f); mat.SetFloat("_SmoothnessTextureChannel", 0); mat.EnableKeyword("_METALLICSPECGLOSSMAP");
            }
            else { mat.SetTexture("_MetallicGlossMap", null); mat.DisableKeyword("_METALLICSPECGLOSSMAP"); }
            mat.SetFloat("_Metallic", 0f);
            mat.SetTexture("_OcclusionMap", null); mat.DisableKeyword("_OCCLUSIONMAP");
            EditorUtility.SetDirty(mat);
        }

        // Height above the floor (metres) and across the roll for a pixel.
        static void Metres(int x, int y, out float u, out float v) { u = (x + .5f) / WallPx * WallWidth; v = (y + .5f) / WallPy * Storey; }

        static Color WallColor(Palette p, int x, int y)
        {
            Metres(x, y, out float u, out float v);
            float grain = Noise(u * 40f, v * 40f) * .025f - .0125f;
            if (v < Dado)
            {
                // Painted beadboard: boards 7.5 cm wide with a V-groove, a shadowed cap at the top.
                float board = u % .075f; float groove = Mathf.Clamp01(1f - Mathf.Min(board, .075f - board) / .004f);
                float shade = 1f - groove * .28f - (v > Dado - .03f ? .05f : 0f) + grain;
                return Shade(p.wainscot, shade);
            }
            if (v < RailTop) { float t = (v - Dado) / (RailTop - Dado); return Shade(p.trim, .82f + .2f * Mathf.Sin(t * Mathf.PI) + grain); }
            if (v > Ceiling - CrownDepth && v < Ceiling)
            {
                float t = (v - (Ceiling - CrownDepth)) / CrownDepth;   // stepped cove: three bands
                float s = t < .3f ? .86f + t : t < .55f ? .97f : t < .8f ? .9f + (t - .55f) * .3f : 1f;
                return Shade(p.trim, s + grain);
            }
            // Wallpaper, with a soft shadow under the chair rail and the crown.
            float paperV = v - RailTop;
            Color c = Paper(p, u, paperV);
            float shadow = 1f - .18f * Mathf.Clamp01(1f - (v - RailTop) / .05f) - .14f * Mathf.Clamp01(1f - (Ceiling - CrownDepth - v) / .05f);
            return Shade(c, shadow + grain);
        }

        static Color Shade(Color c, float s) => new Color(Mathf.Clamp01(c.r * s), Mathf.Clamp01(c.g * s), Mathf.Clamp01(c.b * s), 1f);

        static Color Paper(Palette p, float u, float v)
        {
            float ink = PatternInk(p.pattern, u, v, out float second);
            Color c = Color.Lerp(p.paper, p.ink, ink);
            c = Color.Lerp(c, p.ink2, second);
            return c;
        }

        // 0-1 coverage of the main ink, and of a second colour, for each wallpaper.
        static float PatternInk(int pattern, float u, float v, out float second)
        {
            second = 0f;
            switch (pattern)
            {
                case 0:   // Regency stripe: a wide band of paper, a satin stripe and a hairline, four repeats a roll
                {
                    float t = (u % .15f) / .15f;
                    float satin = Smooth(t, .62f, .82f, .006f);
                    second = Smooth(t, .88f, .9f, .004f);
                    return satin;
                }
                case 1:   // damask: staggered medallions with a small diamond between them, tone on tone
                {
                    const float w = .15f, h = .21f;
                    int row = Mathf.FloorToInt(v / h); float x = (u + (row % 2 == 0 ? 0f : w * .5f)) % w - w * .5f, y = v - row * h - h * .5f;
                    float r = Mathf.Sqrt((x / (w * .5f)) * (x / (w * .5f)) + (y / (h * .5f)) * (y / (h * .5f)));
                    float a = Mathf.Atan2(y, x);
                    float edge = .62f * (.62f + .38f * Mathf.Cos(4f * a)) * (1f - .12f * Mathf.Sin(8f * a + 1f));
                    float body = Smooth01(edge - r, .02f) * (1f - Smooth01(.16f - r, .02f) * .8f);
                    float ring = Smooth01(.035f - Mathf.Abs(r - .36f), .01f) * .5f;
                    float diamond = Smooth01(.1f - (Mathf.Abs(x / (w * .5f) - (x > 0 ? 1f : -1f)) + Mathf.Abs(y / (h * .5f) - (y > 0 ? 1f : -1f))) * .5f, .015f);
                    second = diamond * .8f;
                    return Mathf.Clamp01(body + ring);
                }
                case 2:   // ogee trellis: two mirrored waves with a bead where they cross
                {
                    const float w = .15f, h = .24f;
                    float x = u % w, y = v % h, line = .0065f;
                    float c1 = w * .5f + w * .32f * Mathf.Sin(2f * Mathf.PI * y / h), c2 = w - c1;
                    float d = Mathf.Min(Mathf.Abs(x - c1), Mathf.Abs(x - c2));
                    float bead = Smooth01(.012f - new Vector2(x - w * .5f, Mathf.Min(y, h - y)).magnitude, .003f);
                    second = Smooth01(.004f - new Vector2(x - w * .5f, Mathf.Abs(y - h * .5f)).magnitude, .002f);
                    return Mathf.Clamp01(Smooth01(line - d, .0025f) + bead);
                }
                default:  // sprig: small five-petal flowers with two leaves, staggered, on a faint pinstripe
                {
                    const float w = .12f, h = .14f;
                    int row = Mathf.FloorToInt(v / h); float x = (u + (row % 2 == 0 ? 0f : w * .5f)) % w - w * .5f, y = v - row * h - h * .5f;
                    float r = Mathf.Sqrt(x * x + y * y), a = Mathf.Atan2(y, x);
                    float petals = Smooth01(.016f * (.55f + .45f * Mathf.Cos(5f * a)) + .004f - r, .0015f);
                    Vector2 leafA = new Vector2(x - .018f, y + .02f), leafB = new Vector2(x + .02f, y + .016f);
                    float leaves = Smooth01(1f - (leafA.x * leafA.x / (.012f * .012f) + leafA.y * leafA.y / (.005f * .005f)), .3f)
                                 + Smooth01(1f - (leafB.x * leafB.x / (.011f * .011f) + leafB.y * leafB.y / (.0045f * .0045f)), .3f);
                    second = Mathf.Clamp01(leaves);
                    float pin = Smooth01(.0012f - Mathf.Abs(u % .03f - .015f), .0006f) * .18f;
                    return Mathf.Clamp01(petals + pin);
                }
            }
        }

        static float Smooth01(float x, float soft) => Mathf.Clamp01(x / soft * .5f + .5f);
        static float Smooth(float t, float a, float b, float soft) => Smooth01(t - a, soft) * Smooth01(b - t, soft);

        // Relief for the normal map, metres.
        static float WallHeight(int pattern, int x, int y)
        {
            Metres(x, y, out float u, out float v);
            if (v < Dado)
            {
                float board = u % .075f; float groove = Mathf.Clamp01(1f - Mathf.Min(board, .075f - board) / .004f);
                return -.003f * groove + (v > Dado - .03f ? .006f * Mathf.Sin((v - (Dado - .03f)) / .03f * Mathf.PI * .5f) : 0f);
            }
            if (v < RailTop) { float t = (v - Dado) / (RailTop - Dado); return .012f * Mathf.Sin(t * Mathf.PI); }
            if (v > Ceiling - CrownDepth && v < Ceiling)
            {
                float t = (v - (Ceiling - CrownDepth)) / CrownDepth;
                return t < .3f ? .006f + t * .02f : t < .55f ? .016f : t < .8f ? .012f + (t - .55f) * .03f : .02f;
            }
            float ink = PatternInk(pattern, u, v - RailTop, out float second);
            return .00045f * Mathf.Max(ink, second) + Noise(u * 140f, v * 140f) * .00012f;
        }

        // Smoothness in alpha: semi-gloss paint and trim, matte paper.
        static Color WallMask(float u, float v)
        {
            bool painted = v < RailTop || (v > Ceiling - CrownDepth && v < Ceiling);
            return new Color(0f, 0f, 0f, painted ? .48f : .2f);
        }

        // Same-facing coplanar faces from two renderers z-fight. Inside each house's lot: keep the more important surface and
        // pull the other one's copy 3 mm back behind it, on the side where that face is (it must be the copy's outermost face
        // on that axis, or moving the box would not move the face). Only world-square planes; drawing only.
        static readonly string[] Importance = { "Walls", "Interior wall lining", "Roof", "Trim", "Closet", "Porch", "PorchRoof", "Foundation" };
        static int Rank(Renderer r)
        {
            string n = r.name.StartsWith(TwinPrefix) && r.transform.parent ? r.transform.parent.name : r.name;
            for (int i = 0; i < Importance.Length; i++) if (n == Importance[i] || (Importance[i] == "Closet" && n.StartsWith("Closet"))) return i;
            return Importance.Length;
        }

        static bool Readable(MeshRenderer r) { var f = r.GetComponent<MeshFilter>(); return f && f.sharedMesh && f.sharedMesh.isReadable; }

        static void ResolveCoplanar()
        {
            var lots = GameObject.Find("02 Modular Detroit lots").transform;
            int resolved = 0, unresolved = 0; var notes = new List<string>();
            foreach (Transform lot in lots)
            {
                var house = lot.Find("HOUSE"); if (!house) continue;
                var box = new Bounds(house.position, Vector3.zero);
                foreach (var r in house.GetComponentsInChildren<Renderer>()) if (r.enabled) box.Encapsulate(r.bounds);
                box.Expand(.5f);
                var renderers = Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude)
                    .Where(r => r.enabled && !r.forceRenderingOff && r.bounds.Intersects(box) && !r.transform.IsChildOf(_root) && Readable(r) && !r.GetComponentInParent<LODGroup>())
                    .ToList();
                var planes = new Dictionary<(int, int, int), List<(int r, Bounds b)>>();
                for (int ri = 0; ri < renderers.Count; ri++)
                {
                    var r = renderers[ri]; var mesh = r.GetComponent<MeshFilter>().sharedMesh; var v = mesh.vertices; var tris = mesh.triangles; var m = r.transform.localToWorldMatrix;
                    for (int i = 0; i < tris.Length; i += 3)
                    {
                        Vector3 a = m.MultiplyPoint3x4(v[tris[i]]), b = m.MultiplyPoint3x4(v[tris[i + 1]]), c = m.MultiplyPoint3x4(v[tris[i + 2]]);
                        Vector3 cross = Vector3.Cross(b - a, c - a); if (cross.magnitude * .5f < .005f) continue;
                        Vector3 n = cross.normalized; int axis = Mathf.Abs(n.x) > .98f ? 0 : Mathf.Abs(n.y) > .98f ? 1 : Mathf.Abs(n.z) > .98f ? 2 : -1;
                        if (axis < 0) continue;
                        var key = (axis, n[axis] > 0 ? 1 : -1, Mathf.RoundToInt(a[axis] * 500f));   // 2 mm planes
                        var tb = new Bounds(a, Vector3.zero); tb.Encapsulate(b); tb.Encapsulate(c);
                        if (!planes.TryGetValue(key, out var list)) planes[key] = list = new List<(int, Bounds)>();
                        list.Add((ri, tb));
                    }
                }
                var pairs = new Dictionary<(int, int, int, int), float>();
                var planeAt = new Dictionary<(int, int, int, int), float>();
                foreach (var kv in planes)
                {
                    var list = kv.Value; if (list.Count < 2) continue;
                    for (int i = 0; i < list.Count; i++)
                        for (int j = i + 1; j < list.Count; j++)
                        {
                            if (list[i].r == list[j].r) continue;
                            var bi = list[i].b; var bj = list[j].b; bi.Expand(.002f); bj.Expand(.002f);
                            if (!bi.Intersects(bj)) continue;
                            Vector3 lo = Vector3.Max(bi.min, bj.min), hi = Vector3.Min(bi.max, bj.max), sz = hi - lo;
                            float overlap = Mathf.Max(sz.x * sz.y, Mathf.Max(sz.x * sz.z, sz.y * sz.z));
                            int a = Mathf.Min(list[i].r, list[j].r), b = Mathf.Max(list[i].r, list[j].r);
                            var pk = (a, b, kv.Key.Item1, kv.Key.Item2);
                            pairs.TryGetValue(pk, out float sum); pairs[pk] = sum + overlap; planeAt[pk] = kv.Key.Item3 / 500f;
                        }
                }
                foreach (var kv in pairs.Where(p => p.Value >= .03f).OrderByDescending(p => p.Value))
                {
                    var (a, b, axis, sign) = kv.Key; float plane = planeAt[kv.Key];
                    var first = Rank(renderers[a]) >= Rank(renderers[b]) ? renderers[a] : renderers[b];
                    var second = first == renderers[a] ? renderers[b] : renderers[a];
                    bool done = false;
                    foreach (var loser in new[] { first, second })
                    {
                        var bounds = loser.bounds; float edge = sign > 0 ? bounds.max[axis] : bounds.min[axis];
                        if (Mathf.Abs(edge - plane) > .004f) continue;
                        GameObject twin; Renderer original;
                        if (loser.name.StartsWith(TwinPrefix)) { twin = loser.gameObject; original = loser.transform.parent.GetComponent<Renderer>(); }
                        else
                        {
                            original = loser; twin = Twin(loser, loser.name + " (behind the coplanar face)");
                            int at = renderers.IndexOf(loser); if (at >= 0) renderers[at] = twin.GetComponent<MeshRenderer>();
                        }
                        Vector3 low = Vector3.zero, high = Vector3.zero; if (sign > 0) high[axis] = .003f; else low[axis] = .003f;
                        Cut(twin, original, low, high);
                        resolved++; done = true;
                        if (kv.Value > .5f) notes.Add($"{lot.name}: {original.name} pulled behind {(loser == first ? second : first).name} ({kv.Value:F1} m2)");
                        break;
                    }
                    if (!done) { unresolved++; if (kv.Value > .2f) notes.Add($"{lot.name}: unresolved {first.name} / {second.name} ({kv.Value:F1} m2, inner face)"); }
                }
            }
            _log.Add($"Coplanar faces in the houses: {resolved} pulled 3 mm behind, {unresolved} left (faces inside a mesh)");
            _log.AddRange(notes.Select(n => "   " + n));
        }

        // Two materials of one mesh on the same plane (House 03's porch has brick pier bases laid over its siding knee wall)
        // fight too. The smaller piece is the detail meant to sit on top: its vertices on that plane move 3 mm out, in a
        // copy of the mesh.
        static void ResolveInnerCoplanar()
        {
            var lots = GameObject.Find("02 Modular Detroit lots").transform;
            int fixedMeshes = 0; var notes = new List<string>();
            foreach (Transform lot in lots)
            {
                var house = lot.Find("HOUSE"); if (!house) continue;
                foreach (var r in house.GetComponentsInChildren<MeshRenderer>())
                {
                    if (!r.enabled || !Readable(r)) continue;
                    var mesh = r.GetComponent<MeshFilter>().sharedMesh; if (mesh.subMeshCount < 2) continue;
                    var v = mesh.vertices; var m = r.transform.localToWorldMatrix;
                    // plane -> submesh -> (triangles' bounds, area, vertex indices)
                    var planes = new Dictionary<(int, int, int), Dictionary<int, (List<Bounds> boxes, float area, HashSet<int> verts)>>();
                    for (int sub = 0; sub < mesh.subMeshCount; sub++)
                    {
                        var tris = mesh.GetTriangles(sub);
                        for (int i = 0; i < tris.Length; i += 3)
                        {
                            Vector3 a = m.MultiplyPoint3x4(v[tris[i]]), b = m.MultiplyPoint3x4(v[tris[i + 1]]), c = m.MultiplyPoint3x4(v[tris[i + 2]]);
                            Vector3 cross = Vector3.Cross(b - a, c - a); float area = cross.magnitude * .5f; if (area < .002f) continue;
                            Vector3 n = cross.normalized; int axis = Mathf.Abs(n.x) > .98f ? 0 : Mathf.Abs(n.y) > .98f ? 1 : Mathf.Abs(n.z) > .98f ? 2 : -1;
                            if (axis < 0) continue;
                            var key = (axis, n[axis] > 0 ? 1 : -1, Mathf.RoundToInt(a[axis] * 500f));
                            if (!planes.TryGetValue(key, out var bySub)) planes[key] = bySub = new Dictionary<int, (List<Bounds>, float, HashSet<int>)>();
                            if (!bySub.TryGetValue(sub, out var entry)) entry = (new List<Bounds>(), 0f, new HashSet<int>());
                            var tb = new Bounds(a, Vector3.zero); tb.Encapsulate(b); tb.Encapsulate(c); tb.Expand(.002f);
                            entry.boxes.Add(tb); entry.verts.Add(tris[i]); entry.verts.Add(tris[i + 1]); entry.verts.Add(tris[i + 2]);
                            bySub[sub] = (entry.boxes, entry.area + area, entry.verts);
                        }
                    }
                    var moves = new Dictionary<int, Vector3>();   // vertex -> world offset
                    var mats = r.sharedMaterials;
                    foreach (var kv in planes)
                    {
                        var subs = kv.Value.Keys.ToList(); if (subs.Count < 2) continue;
                        for (int i = 0; i < subs.Count; i++)
                            for (int j = i + 1; j < subs.Count; j++)
                            {
                                var p = kv.Value[subs[i]]; var q = kv.Value[subs[j]];
                                float overlap = 0f;
                                foreach (var bi in p.boxes)
                                    foreach (var bj in q.boxes)
                                    {
                                        if (!bi.Intersects(bj)) continue;
                                        Vector3 sz = Vector3.Min(bi.max, bj.max) - Vector3.Max(bi.min, bj.min); sz[kv.Key.Item1] = 1f;
                                        overlap += sz.x * sz.y * sz.z;
                                    }
                                if (overlap < .03f) continue;
                                int front = p.area <= q.area ? subs[i] : subs[j], back = front == subs[i] ? subs[j] : subs[i];
                                Vector3 offset = Vector3.zero; offset[kv.Key.Item1] = .003f * kv.Key.Item2;
                                foreach (int vi in kv.Value[front].verts) moves[vi] = offset;
                                string Mat(int s) => s < mats.Length && mats[s] ? mats[s].name : "?";
                                notes.Add($"{lot.name}: {r.name} [{Mat(front)}] moved 3 mm out of [{Mat(back)}] ({overlap:F1} m2)");
                            }
                    }
                    if (moves.Count == 0) continue;
                    bool isTwin = r.name.StartsWith(TwinPrefix);
                    var original = isTwin ? r.transform.parent.GetComponent<Renderer>() : r;
                    var copy = Object.Instantiate(mesh); var cv = copy.vertices;
                    foreach (var mv in moves) cv[mv.Key] += r.transform.InverseTransformVector(mv.Value);
                    copy.vertices = cv; copy.RecalculateBounds(); copy.name = $"{lot.name} {original.name} (detail faces out)";
                    string path = $"{Folder}/Meshes/{Safe(copy.name)}.asset";
                    var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                    if (existing) { EditorUtility.CopySerialized(copy, existing); Object.DestroyImmediate(copy); copy = existing; }
                    else AssetDatabase.CreateAsset(copy, path);
                    if (isTwin) r.GetComponent<MeshFilter>().sharedMesh = copy;
                    else Twin(r, r.name + " (detail faces out)", copy);
                    fixedMeshes++;
                }
            }
            _log.Add($"Coplanar faces inside one mesh: {fixedMeshes} meshes with their detail faces moved 3 mm out");
            _log.AddRange(notes.Select(n => "   " + n));
        }

        // Walls that use a home's wall material but whose UVs are not metres above that home's floor (enclosed rooms,
        // closets, some merged cells) showed a stretched slice of the wall: they get copies with the home's metric UVs.
        static void HouseWallUvs()
        {
            var homes = GameObject.Find("07 Furnished households and daily life").transform.Cast<Transform>().Where(t => t.name.StartsWith("Home ")).ToArray();
            int fixedWalls = 0, alreadyMetric = 0, unreadable = 0;
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude).Where(r => r.enabled && !r.name.StartsWith(TwinPrefix)).ToList())
            {
                int home = -1;
                foreach (var m in r.sharedMaterials)
                {
                    if (!m) continue;
                    var match = System.Text.RegularExpressions.Regex.Match(m.name, @"^Flint_(PaintedPlaster|Accent)_Home(\d\d)$");
                    if (match.Success) { home = int.Parse(match.Groups[2].Value) - 1; break; }
                }
                if (home < 0 || home >= homes.Length || r.GetComponentInParent<LODGroup>()) continue;
                var filter = r.GetComponent<MeshFilter>(); var mesh = filter ? filter.sharedMesh : null;
                if (!mesh) continue;
                if (!mesh.isReadable) { unreadable++; continue; }
                if (IsHomeMetric(mesh, r.transform, homes[home])) { alreadyMetric++; continue; }
                var copy = HomeMetricCopy(r, homes[home], $"Home{home + 1:00}_{Safe(r.name)}_{Fnv(IndexPath(r.transform)):x8}");
                Twin(r, r.name + " (metric wall)", copy);
                fixedWalls++;
            }
            _log.Add($"House walls: {fixedWalls} given metric UVs, {alreadyMetric} already metric, {unreadable} unreadable");
        }

        // Vertical faces' V equals the height above the home's floor (to a centimetre) on a metric mesh.
        static bool IsHomeMetric(Mesh mesh, Transform t, Transform home)
        {
            var v = mesh.vertices; var n = mesh.normals; var uv = mesh.uv;
            if (uv == null || uv.Length != v.Length || n.Length != v.Length) return false;
            int checkedVerts = 0;
            for (int i = 0; i < v.Length && checkedVerts < 200; i += Mathf.Max(1, v.Length / 200))
            {
                var d = home.InverseTransformDirection(t.TransformDirection(n[i]));
                if (Mathf.Abs(d.y) > .45f) continue;
                var p = home.InverseTransformPoint(t.TransformPoint(v[i]));
                if (Mathf.Abs(uv[i].y - p.y) > .01f) return false;
                checkedVerts++;
            }
            return checkedVerts > 0;
        }

        static Mesh HomeMetricCopy(Renderer original, Transform home, string name)
        {
            var source = original.GetComponent<MeshFilter>().sharedMesh;
            var mesh = Object.Instantiate(source); var v = mesh.vertices; var n = mesh.normals; var uv = new Vector2[v.Length];
            var t = original.transform;
            for (int i = 0; i < v.Length; i++)
            {
                var p = home.InverseTransformPoint(t.TransformPoint(v[i])); var d = home.InverseTransformDirection(t.TransformDirection(n[i]));
                uv[i] = Mathf.Abs(d.y) > .55f ? new Vector2(p.x, p.z) : Mathf.Abs(d.x) > .55f ? new Vector2(p.z, p.y) : new Vector2(p.x, p.y);
            }
            mesh.uv = uv; mesh.RecalculateTangents(); mesh.name = name;
            string path = $"{Folder}/Meshes/{Safe(name)}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing) { EditorUtility.CopySerialized(mesh, existing); Object.DestroyImmediate(mesh); return existing; }
            AssetDatabase.CreateAsset(mesh, path); return mesh;
        }

        // ------------------------------------------------------------------ 3. Wal-Debt surfaces

        static void WalDebtSurfaces()
        {
            var shell = GameObject.Find("Shell — floor, walls, roof and storefront")?.transform;
            if (!shell) { _log.Add("Wal-Debt shell not found"); return; }
            var block = BlockMaterial(); var concrete = ConcreteMaterial(); var tiles = AcousticMaterial();
            int walls = 0, floors = 0, ceilings = 0;
            foreach (var r in shell.GetComponentsInChildren<MeshRenderer>(false).Where(r => r.enabled && r.sharedMaterials.Length == 1).ToList())
            {
                string m = r.sharedMaterial ? r.sharedMaterial.name : "";
                Material swap = m.Contains("1aa5a0f23cb46176dd34") ? block : m.Contains("76d0089e966e8588e0a8") ? concrete : m.Contains("a57e041fde5bff767f58") ? tiles : null;
                if (!swap || r.GetComponentInParent<LODGroup>()) continue;
                var mesh = MetricCopy(r, "WalDebt_" + r.name + "_" + Fnv(IndexPath(r.transform)).ToString("x8"));
                Twin(r, r.name + " (metric finish)", mesh, new[] { swap });
                if (swap == block) walls++; else if (swap == concrete) floors++; else ceilings++;
            }
            _log.Add($"Wal-Debt: {walls} walls painted block, {floors} floor tiles polished concrete, {ceilings} ceiling bays acoustic tile");
        }

        static Material Mat(string name, Texture color, Texture normal, Vector2 tiling, Color tint, float smoothness, float normalScale)
        {
            string path = $"{Folder}/Materials/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
            m.shader = Shader.Find("Universal Render Pipeline/Lit");
            m.SetColor("_BaseColor", tint); m.SetTexture("_BaseMap", color); m.SetTextureScale("_BaseMap", tiling);
            m.SetTexture("_BumpMap", normal); m.SetTextureScale("_BumpMap", tiling); m.SetFloat("_BumpScale", normalScale);
            if (normal) m.EnableKeyword("_NORMALMAP"); else m.DisableKeyword("_NORMALMAP");
            m.SetFloat("_Smoothness", smoothness); m.SetFloat("_Metallic", 0f); m.enableInstancing = true;
            EditorUtility.SetDirty(m); return m;
        }

        // Painted concrete block, running bond, 40 x 20 cm with concave joints. The texture covers 1.2 m square.
        static Material BlockMaterial()
        {
            const int px = 1024; const float span = 1.2f;
            float Joint(float u, float v)
            {
                int course = Mathf.FloorToInt(v / .2f); float x = (u + (course % 2 == 0 ? 0f : .2f)) % .4f, y = v % .2f;
                float d = Mathf.Min(Mathf.Min(x, .4f - x), Mathf.Min(y, .2f - y));
                return Mathf.Clamp01(1f - d / .006f);
            }
            var color = MakeTexture("SF_PaintedBlock_Color", px, px, (x, y) =>
            {
                float u = (x + .5f) / px * span, v = (y + .5f) / px * span;
                float s = 1f - Joint(u, v) * .2f + (Noise(u * 30f, v * 30f) - .5f) * .05f + (Noise(u * 160f, v * 160f) - .5f) * .03f;
                return Shade(Hex("DCD8CF"), s);
            }, false, false);
            var normal = MakeNormal("SF_PaintedBlock_Normal", px, px, px / span, px / span, (x, y) =>
            {
                float u = (x + .5f) / px * span, v = (y + .5f) / px * span;
                return -.004f * Joint(u, v) + Noise(u * 90f, v * 90f) * .0006f;
            }, 1.2f);
            return Mat("SF_PaintedBlock", color, normal, Vector2.one / span, Color.white, .32f, 1f);
        }

        static Material ConcreteMaterial()
        {
            var color = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Project/MansionExterior20261019/Textures/Concrete035/Concrete035_1K-JPG_Color.jpg");
            var normal = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Project/MansionExterior20261019/Textures/Concrete035/Concrete035_1K-JPG_NormalGL.jpg");
            return Mat("SF_PolishedConcrete", color, normal, Vector2.one / 2.2f, Hex("B4B2AB"), .58f, .35f);
        }

        // Acoustic ceiling: 60 cm tiles with fissures in a white T-bar grid. The texture covers 1.2 m square.
        static Material AcousticMaterial()
        {
            const int px = 512; const float span = 1.2f;
            float Bar(float u, float v) { float x = u % .6f, y = v % .6f; float d = Mathf.Min(Mathf.Min(x, .6f - x), Mathf.Min(y, .6f - y)); return Mathf.Clamp01(1f - (d - .009f) / .003f); }
            var color = MakeTexture("SF_AcousticTile_Color", px, px, (x, y) =>
            {
                float u = (x + .5f) / px * span, v = (y + .5f) / px * span;
                float fissure = Mathf.Clamp01((Noise(u * 60f, v * 13f) - .7f) * 6f) * .25f + Mathf.Clamp01((Noise(u * 220f, v * 220f) - .78f) * 8f) * .2f;
                float bar = Bar(u, v);
                return Color.Lerp(Shade(Hex("ECEBE6"), 1f - fissure), Hex("F7F7F5"), bar);
            }, false, false);
            var normal = MakeNormal("SF_AcousticTile_Normal", px, px, px / span, px / span, (x, y) =>
            {
                float u = (x + .5f) / px * span, v = (y + .5f) / px * span;
                return Bar(u, v) * .004f - Mathf.Clamp01((Noise(u * 60f, v * 13f) - .7f) * 6f) * .0008f;
            }, 1f);
            return Mat("SF_AcousticTile", color, normal, Vector2.one / span, Color.white, .1f, 1f);
        }

        // ------------------------------------------------------------------ 4. Wal-Debt back of house

        static Material _cardboard, _tape, _rackBlue, _rackOrange, _deck, _laminate, _counterTop, _blackPlastic, _steel, _glass, _cork, _paper, _red, _white, _yellow, _wood, _clockFace, _signPanel;
        static Font _font;

        static void WalDebtBackOfHouse()
        {
            var room = new GameObject("Wal-Debt back of house — stock, break corner, notices").transform; room.SetParent(_root, false);
            _cardboard = Mat("SF_Cardboard", CardboardTexture(), null, Vector2.one, Color.white, .12f, 0f);
            _rackBlue = ModelKit.Mat("SF_Rack upright blue", Hex("2C4F8C"), .35f, .2f);
            _rackOrange = ModelKit.Mat("SF_Rack beam orange", Hex("D9682B"), .4f, .2f);
            _deck = ModelKit.Mat("SF_Rack deck galvanised", Hex("8E9396"), .45f, .6f);
            _laminate = ModelKit.Mat("SF_Counter laminate", Hex("8A6A4B"), .35f);
            _counterTop = ModelKit.Mat("SF_Counter top", Hex("C9C4BA"), .5f);
            _blackPlastic = ModelKit.Mat("SF_Black plastic", Hex("1C1C1F"), .45f);
            _steel = ModelKit.Mat("SF_Brushed steel", Hex("B5B8BA"), .55f, .7f);
            _glass = ModelKit.Mat("SF_Dark glass", Hex("101418"), .9f, .1f);
            _cork = Mat("SF_Cork", CorkTexture(), null, Vector2.one, Color.white, .1f, 0f);
            _paper = ModelKit.Mat("SF_Notice paper", Hex("F3F1EA"), .15f);
            _red = ModelKit.Mat("SF_Safety red", Hex("B3201E"), .5f);
            _white = ModelKit.Mat("SF_Enamel white", Hex("F0F0EC"), .5f);
            _yellow = ModelKit.Mat("SF_Safety yellow", Hex("F2C230"), .45f);
            _wood = ModelKit.Mat("SF_Pallet pine", Hex("B08B5B"), .2f);
            _signPanel = ModelKit.Mat("SF_Sign panel", Hex("1E2A3A"), .4f);
            _clockFace = ModelKit.Mat("SF_Clock face", Hex("F5F3EE"), .3f);
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            // The room: x 81.1 (sales floor partition) to 88.85 (rear wall), z -45.85 (south wall) to -35.9 (stockroom wall),
            // floor at 0.02. Doorways: the partition z -40.8..-39.2, the stockroom wall x 84.2..85.8. Lockers on the south wall,
            // the security desk on the rear wall; the staff locker hiding spot's entry at (84, -44.25) stays clear.
            float floor = .02f, ceiling = CeilingAt(new Vector3(84.5f, 1f, -40f));
            Rack(room, "Stock rack — north wall", new Vector3(82.6f, floor, -36.47f), 0f, 2.4f, .62f, 2.1f, 11);
            Rack(room, "Stock rack — partition", new Vector3(81.48f, floor, -37.95f), -90f, 1.9f, .6f, 2.1f, 23);
            Pallet(room, new Vector3(81.95f, floor, -43.0f), 37);
            BreakCounter(room, new Vector3(87.0f, floor, -36.43f));
            NoticeBoard(room, new Vector3(87.0f, 1.75f, -36.12f), 180f);
            TimeClock(room, new Vector3(88.45f, 1.35f, -36.12f), 180f);
            Cleaning(room, floor);
            WallItems(room, floor);
            Fluorescent(room, new Vector3(83.4f, ceiling - .05f, -38.2f), 90f);
            Fluorescent(room, new Vector3(86.9f, ceiling - .05f, -44.0f), 0f);
            _log.Add($"Wal-Debt back of house dressed (ceiling at {ceiling:F2} m): 2 stock racks, a pallet, a break counter, a notice board, a time clock, cleaning gear, signs, 2 strip lights");
        }

        static float CeilingAt(Vector3 from)
        {
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude).Where(r => r.name.StartsWith("Rear band ceiling tile")))
                if (r.bounds.min.x - .5f < from.x && r.bounds.max.x + .5f > from.x) return r.bounds.min.y;
            return Physics.Raycast(from, Vector3.up, out var hit, 10f, ~0, QueryTriggerInteraction.Ignore) && hit.point.y < 3.6f ? hit.point.y : 3.2f;
        }

        static Mesh _cube;
        static Mesh Cube => _cube ? _cube : _cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");

        static GameObject Box(Transform parent, string name, Vector3 local, Vector3 size, Material m, bool shadows = true, float yaw = 0f)
            => ModelKit.Part(parent, name, Cube, m, local, new Vector3(0f, yaw, 0f), size, shadows);

        static Transform Group(Transform parent, string name, Vector3 at, float yaw)
        {
            var t = new GameObject(name).transform; t.SetParent(parent, false); t.position = at; t.rotation = Quaternion.Euler(0f, yaw, 0f);
            GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
            return t;
        }

        static void Solid(Transform group, Vector3 centre, Vector3 size)
        {
            var c = group.gameObject.AddComponent<BoxCollider>(); c.center = centre; c.size = size;
        }

        // Pallet racking: blue uprights, orange beams, galvanised decks, cartons of stock on each level. Front faces local -z.
        static void Rack(Transform room, string name, Vector3 at, float yaw, float length, float depth, float height, int seed)
        {
            var g = Group(room, name, at, yaw);
            var rng = new System.Random(seed);
            foreach (float x in new[] { -length * .5f + .04f, length * .5f - .04f })
                foreach (float z in new[] { -depth * .5f + .04f, depth * .5f - .04f })
                    Box(g, "Upright", new Vector3(x, height * .5f, z), new Vector3(.07f, height, .07f), _rackBlue);
            foreach (float y in new[] { .12f, .82f, 1.5f })
            {
                foreach (float z in new[] { -depth * .5f + .04f, depth * .5f - .04f })
                    Box(g, "Beam", new Vector3(0f, y + .05f, z), new Vector3(length - .08f, .1f, .05f), _rackOrange);
                Box(g, "Deck", new Vector3(0f, y + .11f, 0f), new Vector3(length - .1f, .02f, depth - .06f), _deck, false);
                // Cartons along the level, different sizes, some stacked.
                float x0 = -length * .5f + .12f;
                while (x0 < length * .5f - .3f)
                {
                    float w = .32f + (float)rng.NextDouble() * .2f, h = .22f + (float)rng.NextDouble() * .2f, d = Mathf.Min(depth - .12f, .34f + (float)rng.NextDouble() * .18f);
                    if (x0 + w > length * .5f - .1f) break;
                    if (rng.NextDouble() < .85)
                    {
                        float baseY = y + .12f;
                        Box(g, "Carton", new Vector3(x0 + w * .5f, baseY + h * .5f, -depth * .5f + .06f + d * .5f), new Vector3(w, h, d), _cardboard, true, (float)(rng.NextDouble() * 4 - 2));
                        if (y < 1.4f && rng.NextDouble() < .4 && h < .34f)
                            Box(g, "Carton", new Vector3(x0 + w * .5f, baseY + h + h * .4f, -depth * .5f + .06f + d * .5f), new Vector3(w * .9f, h * .8f, d * .9f), _cardboard, true, (float)(rng.NextDouble() * 6 - 3));
                    }
                    x0 += w + .04f + (float)rng.NextDouble() * .06f;
                }
            }
            Solid(g, new Vector3(0f, height * .5f, 0f), new Vector3(length, height, depth));
        }

        static void Pallet(Transform room, Vector3 at, int seed)
        {
            var g = Group(room, "Pallet of incoming stock", at, 90f);
            var rng = new System.Random(seed);
            for (int i = 0; i < 5; i++) Box(g, "Top board", new Vector3(-.5f + i * .25f, .13f, 0f), new Vector3(.14f, .02f, 1.0f), _wood);
            foreach (float z in new[] { -.45f, 0f, .45f }) Box(g, "Stringer", new Vector3(0f, .06f, z), new Vector3(1.2f, .1f, .09f), _wood);
            for (int layer = 0; layer < 3; layer++)
                for (int i = 0; i < 2; i++)
                    for (int j = 0; j < 2; j++)
                    {
                        if (layer == 2 && rng.NextDouble() < .35) continue;
                        Box(g, "Carton", new Vector3(-.28f + i * .56f, .14f + .19f + layer * .38f, -.24f + j * .48f), new Vector3(.54f, .37f, .46f), _cardboard, true, (float)(rng.NextDouble() * 3 - 1.5));
                    }
            Solid(g, new Vector3(0f, .6f, 0f), new Vector3(1.2f, 1.2f, 1.0f));
        }

        static void BreakCounter(Transform room, Vector3 at)
        {
            var g = Group(room, "Break counter", at, 0f);
            Box(g, "Base cabinet", new Vector3(0f, .43f, 0f), new Vector3(2.0f, .86f, .58f), _laminate);
            Box(g, "Toe kick", new Vector3(0f, .05f, -.27f), new Vector3(2.0f, .1f, .04f), _blackPlastic);
            for (int i = 0; i < 4; i++) Box(g, "Door line", new Vector3(-.75f + i * .5f, .46f, -.292f), new Vector3(.006f, .7f, .004f), _blackPlastic, false);
            for (int i = 0; i < 4; i++) Box(g, "Pull", new Vector3(-.95f + i * .5f + .42f, .75f, -.3f), new Vector3(.08f, .012f, .012f), _steel, false);
            Box(g, "Worktop", new Vector3(0f, .885f, -.01f), new Vector3(2.04f, .05f, .62f), _counterTop);
            // Microwave
            Box(g, "Microwave", new Vector3(-.55f, 1.06f, .02f), new Vector3(.5f, .3f, .38f), _white);
            Box(g, "Microwave door glass", new Vector3(-.6f, 1.06f, -.172f), new Vector3(.34f, .22f, .01f), _glass, false);
            Box(g, "Microwave keypad", new Vector3(-.36f, 1.06f, -.172f), new Vector3(.09f, .22f, .01f), _blackPlastic, false);
            // Coffee maker with a carafe
            Box(g, "Coffee maker", new Vector3(.25f, 1.1f, .06f), new Vector3(.24f, .38f, .26f), _blackPlastic);
            var carafe = ModelKit.Lathe("SF_Carafe", new[] { new Vector2(0, 0), new Vector2(.07f, .005f), new Vector2(.075f, .06f), new Vector2(.055f, .13f), new Vector2(.04f, .15f), new Vector2(0, .15f) }, 20);
            ModelKit.Part(g, "Carafe", carafe, _glass, new Vector3(.25f, .91f, -.04f));
            // Mugs and a paper towel roll
            var mug = ModelKit.Lathe("SF_Mug", new[] { new Vector2(0, 0), new Vector2(.042f, 0), new Vector2(.045f, .1f), new Vector2(.04f, .1f), new Vector2(.038f, .01f), new Vector2(0, .01f) }, 18);
            ModelKit.Part(g, "Mug", mug, _white, new Vector3(.55f, .91f, -.12f));
            ModelKit.Part(g, "Mug", mug, _red, new Vector3(.66f, .91f, -.05f));
            var roll = ModelKit.Rod("SF_Paper towel roll", .06f, .26f, 16);
            ModelKit.Part(g, "Paper towels", roll, _paper, new Vector3(.85f, 1.04f, .1f));
            Solid(g, new Vector3(0f, .46f, 0f), new Vector3(2.04f, .92f, .62f));
        }

        static void NoticeBoard(Transform room, Vector3 at, float yaw)
        {
            var g = Group(room, "Staff notice board", at, yaw);
            Box(g, "Frame", new Vector3(0f, 0f, .012f), new Vector3(1.24f, .84f, .025f), _laminate);
            Box(g, "Cork", new Vector3(0f, 0f, .026f), new Vector3(1.16f, .76f, .006f), _cork, false);
            var rng = new System.Random(5);
            for (int i = 0; i < 9; i++)
            {
                float w = .14f + (float)rng.NextDouble() * .1f, h = .18f + (float)rng.NextDouble() * .12f;
                var p = new Vector3(-.48f + (i % 4) * .3f + (float)rng.NextDouble() * .05f, .22f - (i / 4) * .26f + (float)rng.NextDouble() * .04f, .031f);
                var note = Box(g, "Notice", p, new Vector3(w, h, .002f), i % 3 == 0 ? _yellow : _paper, false);
                note.transform.localRotation = Quaternion.Euler(0f, 0f, (float)(rng.NextDouble() * 8 - 4));
                Box(g, "Pin", p + new Vector3(0f, h * .4f, .004f), new Vector3(.012f, .012f, .008f), _red, false);
            }
            Text(g, "STAFF NOTICES", new Vector3(0f, .46f, .03f), .055f, new Color(.12f, .12f, .14f));
        }

        static void TimeClock(Transform room, Vector3 at, float yaw)
        {
            var g = Group(room, "Time clock and card rack", at, yaw);
            Box(g, "Clock body", new Vector3(0f, 0f, .07f), new Vector3(.26f, .3f, .14f), Mat("SF_Clock beige", null, null, Vector2.one, Hex("D8D1BE"), .35f, 0f));
            Box(g, "Clock window", new Vector3(0f, .05f, .142f), new Vector3(.16f, .1f, .004f), _glass, false);
            Box(g, "Card slot", new Vector3(0f, -.09f, .142f), new Vector3(.12f, .012f, .004f), _blackPlastic, false);
            Box(g, "Card rack", new Vector3(0f, -.45f, .025f), new Vector3(.3f, .45f, .05f), _steel);
            for (int i = 0; i < 6; i++) Box(g, "Time card", new Vector3(-.09f + (i % 3) * .09f, -.36f - (i / 3) * .18f, .052f), new Vector3(.075f, .15f, .003f), _paper, false);
        }

        static void Cleaning(Transform room, float floor)
        {
            // Mop bucket with a wringer, a wet-floor sign, a hand truck leaning in the corner.
            var bucket = Group(room, "Mop bucket and wringer", new Vector3(86.0f, floor, -45.25f), 20f);
            Box(bucket, "Bucket", new Vector3(0f, .17f, 0f), new Vector3(.42f, .3f, .34f), _yellow);
            Box(bucket, "Wringer", new Vector3(.08f, .4f, 0f), new Vector3(.2f, .18f, .26f), _blackPlastic);
            ModelKit.Part(bucket, "Mop handle", ModelKit.Rod("SF_Mop handle", .013f, 1.35f, 10), _steel, new Vector3(-.06f, .78f, .02f), new Vector3(0f, 0f, 12f));
            foreach (float x in new[] { -.16f, .16f }) foreach (float z in new[] { -.13f, .13f }) Box(bucket, "Caster", new Vector3(x, .025f, z), new Vector3(.05f, .05f, .05f), _blackPlastic, false);
            Solid(bucket, new Vector3(0f, .25f, 0f), new Vector3(.44f, .5f, .36f));

            var sign = Group(room, "Wet floor sign", new Vector3(86.75f, floor, -44.9f), -30f);
            foreach (float s in new[] { -1f, 1f })
            {
                var panel = Box(sign, "Panel", new Vector3(0f, .31f, s * .09f), new Vector3(.3f, .62f, .015f), _yellow);
                panel.transform.localRotation = Quaternion.Euler(s * -15f, 0f, 0f);
            }
            Text(sign, "CAUTION\nWET FLOOR", new Vector3(0f, .42f, -.18f), .035f, new Color(.08f, .08f, .08f), 15f);

            var truck = Group(room, "Hand truck", new Vector3(85.35f, floor, -45.58f), 0f);
            foreach (float x in new[] { -.17f, .17f }) ModelKit.Part(truck, "Rail", ModelKit.Rod("SF_Hand truck rail", .016f, 1.2f, 10), _rackBlue, new Vector3(x, .62f, .05f), new Vector3(-8f, 0f, 0f));
            Box(truck, "Nose plate", new Vector3(0f, .02f, -.08f), new Vector3(.36f, .015f, .2f), _steel);
            var wheel = ModelKit.Rod("SF_Hand truck wheel", .1f, .06f, 16);
            foreach (float x in new[] { -.23f, .23f }) ModelKit.Part(truck, "Wheel", wheel, _blackPlastic, new Vector3(x, .1f, .1f), new Vector3(0f, 0f, 90f));
        }

        static void WallItems(Transform room, float floor)
        {
            // Fire extinguisher by the sales-floor doorway, first aid box, an EMPLOYEES ONLY sign over the doorway on both
            // sides, a wall clock and a safety tally on the rear wall.
            var ext = Group(room, "Fire extinguisher", new Vector3(81.2f, 1.0f, -41.2f), 90f);
            ModelKit.Part(ext, "Cylinder", ModelKit.Rod("SF_Extinguisher", .075f, .5f, 18), _red, new Vector3(0f, 0f, .09f));
            Box(ext, "Valve", new Vector3(0f, .3f, .09f), new Vector3(.05f, .07f, .05f), _blackPlastic);
            Box(ext, "Bracket", new Vector3(0f, 0f, .005f), new Vector3(.12f, .18f, .01f), _steel, false);
            Text(Group(room, "Fire extinguisher label", new Vector3(81.12f, 1.45f, -41.2f), 90f), "FIRE\nEXTINGUISHER", new Vector3(0f, 0f, .002f), .03f, new Color(.75f, .1f, .08f));

            var aid = Group(room, "First aid box", new Vector3(81.2f, 1.5f, -44.3f), 90f);
            Box(aid, "Box", new Vector3(0f, 0f, .06f), new Vector3(.36f, .28f, .12f), _white);
            Box(aid, "Cross upright", new Vector3(0f, 0f, .121f), new Vector3(.06f, .18f, .004f), _red, false);
            Box(aid, "Cross bar", new Vector3(0f, 0f, .121f), new Vector3(.18f, .06f, .004f), _red, false);

            foreach (var (x, yaw) in new[] { (80.88f, -90f), (81.12f, 90f) })
            {
                var s = Group(room, "EMPLOYEES ONLY sign", new Vector3(x, 2.3f, -40.0f), yaw);
                Box(s, "Panel", new Vector3(0f, 0f, .006f), new Vector3(.9f, .2f, .012f), _signPanel);
                Text(s, "EMPLOYEES ONLY", new Vector3(0f, 0f, .013f), .045f, new Color(.96f, .95f, .9f));
            }

            var clock = Group(room, "Wall clock", new Vector3(88.83f, 2.35f, -38.4f), -90f);
            var face = ModelKit.Lathe("SF_Wall clock", new[] { new Vector2(0, 0), new Vector2(.15f, 0), new Vector2(.16f, .02f), new Vector2(.15f, .045f), new Vector2(0, .045f) }, 32);
            ModelKit.Part(clock, "Body", face, _blackPlastic, Vector3.zero, new Vector3(-90f, 0f, 0f));
            Box(clock, "Face", new Vector3(0f, 0f, .046f), new Vector3(.27f, .27f, .002f), _clockFace, false);
            Box(clock, "Hour hand", new Vector3(.03f, .02f, .05f), new Vector3(.07f, .012f, .003f), _blackPlastic, false).transform.localRotation = Quaternion.Euler(0f, 0f, 35f);
            Box(clock, "Minute hand", new Vector3(-.02f, .05f, .052f), new Vector3(.012f, .11f, .003f), _blackPlastic, false).transform.localRotation = Quaternion.Euler(0f, 0f, 20f);

            var tally = Group(room, "Safety tally", new Vector3(88.83f, 1.55f, -38.4f), -90f);
            Box(tally, "Board", new Vector3(0f, 0f, .006f), new Vector3(.62f, .78f, .012f), _white);
            Box(tally, "Header", new Vector3(0f, .3f, .013f), new Vector3(.62f, .16f, .002f), Mat("SF_Safety green", null, null, Vector2.one, Hex("1F7A3C"), .4f, 0f), false);
            Text(tally, "SAFETY FIRST", new Vector3(0f, .3f, .015f), .04f, Color.white);
            Text(tally, "DAYS WITHOUT A\nBABY OIL INCIDENT", new Vector3(0f, .1f, .014f), .03f, new Color(.1f, .1f, .12f));
            Text(tally, "0", new Vector3(0f, -.18f, .014f), .16f, new Color(.7f, .08f, .06f));
        }

        static void Fluorescent(Transform room, Vector3 at, float yaw)
        {
            var g = Group(room, "Strip light", at, yaw);
            Box(g, "Housing", new Vector3(0f, 0f, 0f), new Vector3(1.22f, .06f, .18f), _white);
            Box(g, "Diffuser", new Vector3(0f, -.031f, 0f), new Vector3(1.18f, .004f, .14f), ModelKit.Mat("SF_Strip diffuser", Hex("F4F6F3"), .3f, 0f, null, null, Hex("F4F6F3") * 1.6f), false);
            var light = new GameObject("Strip light glow").AddComponent<Light>(); light.transform.SetParent(g, false); light.transform.localPosition = new Vector3(0f, -.25f, 0f);
            light.type = LightType.Point; light.range = 6f; light.intensity = 3.2f; light.color = new Color(.95f, .97f, 1f); light.shadows = LightShadows.None;
        }

        static void Text(Transform parent, string text, Vector3 local, float size, Color colour, float tilt = 0f)
        {
            var go = new GameObject("Text: " + text.Replace("\n", " / "));
            go.transform.SetParent(parent, false); go.transform.localPosition = local; go.transform.localRotation = Quaternion.Euler(tilt, 180f, 0f);
            var mesh = go.AddComponent<TextMesh>();
            mesh.text = text; mesh.font = _font; mesh.fontSize = 64; mesh.characterSize = size * .33f; mesh.lineSpacing = 1.0f;
            mesh.anchor = TextAnchor.MiddleCenter; mesh.alignment = TextAlignment.Center; mesh.color = colour; mesh.fontStyle = FontStyle.Bold;
            var r = go.GetComponent<MeshRenderer>(); r.sharedMaterial = SignTextMaterial(); r.shadowCastingMode = ShadowCastingMode.Off;
        }

        static Material SignTextMaterial()
        {
            string path = $"{Folder}/Materials/SF_SignText.mat";
            var shader = Shader.Find("ProjectHollywood/World sign text");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
            m.shader = shader; m.mainTexture = _font.material.mainTexture; m.color = Color.white; EditorUtility.SetDirty(m);
            return m;
        }

        static Texture2D CardboardTexture() => MakeTexture("SF_Cardboard_Color", 512, 512, (x, y) =>
        {
            float u = x / 512f, v = y / 512f;
            Color kraft = Shade(Hex("B88A57"), .94f + (Noise(u * 18f, v * 18f) - .5f) * .12f + Mathf.Sin(u * 512f * .6f) * .015f);
            bool tape = Mathf.Abs(v - .5f) < .07f;
            if (tape) kraft = Color.Lerp(kraft, Hex("D7B98B"), .55f);
            // A stencilled arrow pair and a block of print in one corner.
            float ax = u - .78f, ay = v - .76f;
            bool arrow = (Mathf.Abs(ax) < .015f && ay > -.08f && ay < .04f) || (ay > .02f && ay < .09f && Mathf.Abs(ax) < (.09f - ay) * .7f);
            bool print = u > .1f && u < .42f && v > .12f && v < .3f && ((int)(v * 60) % 3 != 0) && Noise(u * 40f, v * 6f) > .35f;
            if (arrow || print) kraft = Shade(kraft, .35f);
            return kraft;
        }, false, false);

        static Texture2D CorkTexture() => MakeTexture("SF_Cork_Color", 512, 512, (x, y) =>
        {
            float u = x / 512f, v = y / 512f;
            float n = Noise(u * 60f, v * 60f), n2 = Noise(u * 180f, v * 180f);
            return Shade(Hex("B4865A"), .78f + n * .25f + (n2 > .72f ? -.25f : 0f));
        }, false, false);

        // ------------------------------------------------------------------ texture helpers

        static float Noise(float x, float y)
        {
            // Tileable enough at these scales: value noise with a smooth lerp, two octaves.
            float Octave(float px, float py)
            {
                int ix = Mathf.FloorToInt(px), iy = Mathf.FloorToInt(py); float fx = px - ix, fy = py - iy;
                float H(int a, int b) { unchecked { uint h = (uint)(a * 374761393 + b * 668265263); h = (h ^ (h >> 13)) * 1274126177u; return (h & 0xffff) / 65535f; } }
                float sx = fx * fx * (3 - 2 * fx), sy = fy * fy * (3 - 2 * fy);
                return Mathf.Lerp(Mathf.Lerp(H(ix, iy), H(ix + 1, iy), sx), Mathf.Lerp(H(ix, iy + 1), H(ix + 1, iy + 1), sx), sy);
            }
            return Octave(x, y) * .65f + Octave(x * 2.3f + 17f, y * 2.3f + 5f) * .35f;
        }

        static Texture2D MakeTexture(string name, int w, int h, Func<int, int, Color> pixel, bool linear, bool normalMap)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, linear);
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) px[y * w + x] = pixel(x, y);
            tex.SetPixels32(px); tex.Apply();
            string path = $"{Folder}/Textures/{name}.png";
            File.WriteAllBytes(path, tex.EncodeToPNG()); Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = normalMap ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.sRGBTexture = !linear && !normalMap; importer.mipmapEnabled = true; importer.wrapMode = TextureWrapMode.Repeat;
            importer.anisoLevel = 4; importer.maxTextureSize = 2048; importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // A tangent-space normal map from a height field (metres), wrapping at the edges.
        static Texture2D MakeNormal(string name, int w, int h, float pxPerMetreX, float pxPerMetreY, Func<int, int, float> height, float strength)
        {
            var hf = new float[w * h];
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) hf[y * w + x] = height(x, y);
            return MakeTexture(name, w, h, (x, y) =>
            {
                float dx = (hf[y * w + (x + 1) % w] - hf[y * w + (x - 1 + w) % w]) * pxPerMetreX * .5f;
                float dy = (hf[((y + 1) % h) * w + x] - hf[((y - 1 + h) % h) * w + x]) * pxPerMetreY * .5f;
                var n = new Vector3(-dx * strength, -dy * strength, 1f).normalized;
                return new Color(n.x * .5f + .5f, n.y * .5f + .5f, n.z * .5f + .5f, 1f);
            }, true, true);
        }
    }
}
#endif
