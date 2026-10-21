#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using static ProjectHollywood.Editor.Expansion.ExpansionKit;

namespace ProjectHollywood.Editor.Expansion
{
    // 2026-10-20 whole-level coherence pass on the live scene (backup: Recordings/PolishBackup_2026-10-20).
    // It does not rebuild anything: it edits materials and a few placed objects in place, and everything it adds
    // lives under one root that is replaced on every run, so re-running gives the same result.
    public static class LevelPolishPass
    {
        public const string RootName = "13 Level polish 2026-10-20 — coherence fixes";
        const string LogFile = "Recordings/LevelPolish_2026-10-20/pass_log.txt";
        static readonly List<string> Log = new List<string>();
        static readonly Color Warm = new Color(1f, .78f, .52f);

        public static void Apply()
        {
            Log.Clear();
            var scene = EditorSceneManager.OpenScene(ExpansionBuilder.ScenePath, OpenSceneMode.Single);
            foreach (var old in scene.GetRootGameObjects().Where(g => g.name == RootName)) Object.DestroyImmediate(old);
            var root = new GameObject(RootName).transform;
            root.gameObject.isStatic = true;

            Emissives();
            MirrorFinishes(scene);
            WestWalk(scene, root);
            WalDebtSign(scene, root);
            MansionEntry(root);
            ArcadeLights(scene, root);
            GrottoUplights(scene, root);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            File.WriteAllLines(LogFile, Log);
            Debug.Log("[LevelPolishPass]\n" + string.Join("\n", Log));
        }

        public static void ApplyAndShoot()
        {
            Apply();
            LevelPolishProbe.Shoot("Recordings/LevelPolish_2026-10-20/after_closeups");
            LevelPolishSurvey.AfterExtras();
        }

        // Apply, re-bake the player navigation, validate and shoot the after set in one Unity session.
        public static void ApplyAndVerify()
        {
            Apply();
            ExpansionBuilder.BakePlayerNavigation();
            ExpansionValidation.Run();
            LevelPolishSurvey.After();
            LevelPolishProbe.Shoot("Recordings/LevelPolish_2026-10-20/after_closeups");
        }

        // ---------- Glow that never rendered ----------
        // URP drops _EMISSION from a material whose GI flags are None, so these were saved dark. Only materials
        // meant to glow are touched: the recovered mansion props carry stale white emission colours from the
        // import, and only those with an emission mask are switched on (a flat colour would light the whole prop).
        static void Emissives()
        {
            string[] intended =
            {
                Root + "/Materials/Expansion_ComboverSignGlow.mat", Root + "/Materials/Expansion_ExitRed.mat", Root + "/Materials/Expansion_StaffPlate.mat",
                "Assets/_Project/DetroitHorror/Polish/Warm frosted lamp lens.mat",
                "Assets/_Project/Materials/M_CookingOilGlow.mat", "Assets/_Project/Materials/M_EnergyDrinkGlow.mat", "Assets/_Project/Materials/M_HockeyHelmetGlow.mat",
                "Assets/_Project/Materials/M_SpatulaGlow.mat", "Assets/_Project/Materials/M_CookingOilBottle.mat", "Assets/_Project/Materials/M_EnergyDrinkCan.mat",
                "Assets/DetroitRestaurants2026/Materials/DRR_light.mat", "Assets/DetroitRestaurants2026/Materials/DRR_order_screen.mat",
                "Assets/DetroitRestaurants2026/Materials/DRR_reader_display.mat",
            };
            foreach (var path in intended) Glow(path, 0, false);
            foreach (var guid in AssetDatabase.FindAssets("t:Material", new[] { "Assets/_Project/Recovered/Materials" }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (!m || !m.HasProperty("_EmissionColor") || m.IsKeywordEnabled("_EMISSION")) continue;
                string n = m.name;
                if (!(n.StartsWith("MI_RetroWallLight") || n.StartsWith("MI_SlotMachine_Header") || n.StartsWith("M_SlotmachinePlane")
                      || n.StartsWith("MI_BasketballHoop") || n.StartsWith("MI_PokerScreen") || n.StartsWith("MI_ArcadeTVScreen") || n.StartsWith("MI_ATMDisplay"))) continue;
                Glow(path, 4f, true);
            }
        }

        static void Glow(string path, float cap, bool needMask)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { Log.Add("glow: missing " + path); return; }
            if (needMask && !(m.HasProperty("_EmissionMap") && m.GetTexture("_EmissionMap")))
            {
                Log.Add($"glow: left off {m.name} ({path}) — no emission mask");
                return;
            }
            var e = m.GetColor("_EmissionColor");
            if (cap > 0 && e.maxColorComponent > cap) e *= cap / e.maxColorComponent;
            e.a = 1;
            m.SetColor("_EmissionColor", e);
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            EditorUtility.SetDirty(m);
            Log.Add($"glow: on {m.name} e={e} ({path})");
        }

        // ---------- Mirror finishes in the shops ----------
        // Untextured pack materials at smoothness 1 turn floors and walls into black mirrors with pin-point
        // highlights at night. Matte them down to what the surface is (polished concrete, paint, vinyl).
        static void MirrorFinishes(UnityEngine.SceneManagement.Scene scene)
        {
            var roots = scene.GetRootGameObjects().Where(g => g.name.StartsWith("12 Wal-Debt") || g.name.StartsWith("11 Combover"));
            var users = new Dictionary<Material, List<string>>();
            foreach (var r in roots.SelectMany(g => g.GetComponentsInChildren<Renderer>(true)))
                foreach (var m in r.sharedMaterials)
                    if (m) { if (!users.TryGetValue(m, out var l)) users[m] = l = new List<string>(); l.Add(r.name.ToLowerInvariant()); }
            string[] metalWords = { "shopping_cart", "chrome", "steel", "metal", "_rail", "_rack", "hook", "pole", "handle", "faucet", "pipe", "gondola" };
            foreach (var kv in users.OrderBy(k => k.Key.name))
            {
                var m = kv.Key;
                if (!m.HasProperty("_Smoothness") || !m.HasProperty("_Metallic")) continue;
                if (m.HasProperty("_Surface") && m.GetFloat("_Surface") > .5f) continue; // glass
                if (m.HasProperty("_MetallicGlossMap") && m.GetTexture("_MetallicGlossMap")) continue; // map drives it
                if (m.HasProperty("_SmoothnessTextureChannel") && m.GetFloat("_SmoothnessTextureChannel") > .5f && m.GetTexture("_BaseMap")) continue;
                float s = m.GetFloat("_Smoothness"), metallic = m.GetFloat("_Metallic");
                // Metallic 1 + smoothness 1 with no maps is the pack importer's default, not a chosen chrome: the
                // "polished concrete" floor was a perfect mirror. Values this pass wrote earlier are re-classified
                // so a corrected rule takes effect on re-run.
                bool ours = m.name.StartsWith("DRI_Material_") && (Near(metallic, 0, s, .45f) || Near(metallic, 0, s, .28f) || Near(metallic, .85f, s, .55f) || Near(metallic, .85f, s, .5f));
                if (s < .9f && !ours) continue;
                bool floor = kv.Value.Any(n => n.Contains("floor") && !n.Contains("lamp"));
                bool metal = !floor && kv.Value.All(n => metalWords.Any(n.Contains));
                float newMetallic = metal ? .85f : 0, target = metal ? .5f : floor ? .45f : .28f;
                if (!ours && metallic < .5f) newMetallic = metallic; // a non-metal that was only too glossy
                m.SetFloat("_Smoothness", target);
                m.SetFloat("_Metallic", newMetallic);
                EditorUtility.SetDirty(m);
                Log.Add($"finish: {m.name} metallic {metallic:F2}->{newMetallic:F2} smoothness {s:F2}->{target} ({(metal ? "metal" : floor ? "floor" : "matte")}; e.g. {kv.Value[0]}, {kv.Value.Count} uses)");
            }
        }

        static bool Near(float metallic, float m, float smoothness, float s) => Mathf.Abs(metallic - m) < .001f && Mathf.Abs(smoothness - s) < .001f;

        // ---------- Estate west walk ----------
        static void WestWalk(UnityEngine.SceneManagement.Scene scene, Transform root)
        {
            var all = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true)).ToList();
            // A spruce from the playable woods was standing in the middle of the limestone walk.
            var woods = all.FirstOrDefault(t => t.name.StartsWith("Playable woods"));
            if (woods)
                foreach (Transform tree in woods)
                {
                    var r = tree.GetComponentInChildren<Renderer>(true); if (!r) continue;
                    var c = r.bounds.center;
                    if (c.x > -40.6f && c.x < -35.4f && c.z > 56 && c.z < 137)
                    {
                        tree.gameObject.SetActive(false);
                        Log.Add($"west walk: hid {tree.name} at {c:F1} (stood on the walk, trunk collision removed with it)");
                    }
                }
            // Extend the cypress screen along the west wall down to the walk's south end, where the spruce stood.
            var gardens = all.FirstOrDefault(t => t.name.StartsWith("Gardens — limestone walks"));
            var template = gardens ? gardens.Cast<Transform>().Where(t => t.name.Contains("Cypress") && Mathf.Abs(t.position.x + 42.85f) < .3f)
                .OrderBy(t => t.position.z).FirstOrDefault() : null;
            if (template)
            {
                var g = Group(root, "West walk cypress screen extension");
                var rnd = new System.Random(20261020);
                foreach (float z in new[] { 61.2f, 65.8f, 70.4f })
                {
                    var c = Object.Instantiate(template.gameObject, g);
                    c.name = template.name;
                    c.transform.SetPositionAndRotation(new Vector3(template.position.x, template.position.y, z), Quaternion.Euler(0, (float)rnd.NextDouble() * 360, 0));
                }
                Log.Add($"west walk: 3 cypress continue the screen from z {template.position.z:F1} to 61.2");
            }
            else Log.Add("west walk: no cypress template found");
            // The old street lamp (and the carriage lantern that replaced its head) stood 1 m inside the walk.
            foreach (var groupName in new[] { "Exterior lamps — sodium and cold LED", "Carriage lanterns replacing garden street lamps" })
            {
                var group = all.FirstOrDefault(t => t.name == groupName); if (!group) continue;
                foreach (Transform lamp in group)
                {
                    var p = lamp.position;
                    if (p.x > -40 && p.x < -36 && p.z > 56 && p.z < 137)
                    {
                        lamp.position = new Vector3(-34.9f, p.y, p.z);
                        Log.Add($"west walk: moved {lamp.name} from {p:F1} to the walk's lawn edge {lamp.position:F1}");
                    }
                }
            }
        }

        // ---------- Wal-Debt identity sign ----------
        // The pack sign is a blank panel at night, so the store had no readable name from the street.
        static void WalDebtSign(UnityEngine.SceneManagement.Scene scene, Transform root)
        {
            if (scene.GetRootGameObjects().Any(g => g.name == StorefrontBrandingPass.BrandingRoot))
            {
                Log.Add("wal-debt sign: retained the authored storefront branding");
                return;
            }
            var sign = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true)).FirstOrDefault(t => t.name == "Wal-Debt identity sign (exterior)");
            if (!sign) { Log.Add("wal-debt sign: not found"); return; }
            var renderers = sign.GetComponentsInChildren<Renderer>().Where(r => r.name.Contains("LOD0")).ToArray();
            if (renderers.Length == 0) renderers = sign.GetComponentsInChildren<Renderer>();
            var b = renderers[0].bounds; foreach (var r in renderers) b.Encapsulate(r.bounds);
            var g = Group(root, "Wal-Debt sign lettering and wash");
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            float face = b.min.x - .025f, width = b.size.z, height = b.size.y;
            Lettering(g, font, "WAL-DEBT", new Vector3(face, b.center.y + height * .1f, b.center.z), width * .78f, height * .52f, new Color(1f, .9f, .42f));
            Lettering(g, font, "EVERYDAY LOW EXPECTATIONS", new Vector3(face, b.center.y - height * .3f, b.center.z), width * .7f, height * .16f, new Color(.78f, .88f, 1f));
            // Two cold washes from the canopy line so the panel reads as a lit box, not a hole in the fascia.
            foreach (float dz in new[] { -width * .3f, width * .3f })
                Light(g, "Sign wash (cold LED)", new Vector3(face - 1.2f, b.min.y - .4f, b.center.z + dz), new Color(.7f, .82f, 1f), 1.4f, 6.5f, LightType.Spot, false, 70,
                    Quaternion.LookRotation(new Vector3(face, b.center.y, b.center.z + dz) - new Vector3(face - 1.2f, b.min.y - .4f, b.center.z + dz)).eulerAngles);
            Log.Add($"wal-debt sign: lettering on panel {b.center:F1}/{b.size:F1}");
        }

        static void Lettering(Transform parent, Font font, string text, Vector3 world, float maxWidth, float maxHeight, Color color)
        {
            var go = new GameObject("Sign lettering: " + text);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(world, Quaternion.Euler(0, 90, 0)); // read from the street (west), looking east
            var mesh = go.AddComponent<TextMesh>();
            mesh.text = text; mesh.font = font; mesh.fontSize = 96; mesh.characterSize = .05f; mesh.fontStyle = FontStyle.Bold;
            mesh.anchor = TextAnchor.MiddleCenter; mesh.alignment = TextAlignment.Center; mesh.color = color;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(Root + "/Materials/Expansion_SignText.mat");
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            // Fit: TextMesh size is only known once its mesh exists, so measure and rescale.
            var size = renderer.bounds.size; float w = Mathf.Max(size.x, size.z), h = size.y;
            if (w > .01f && h > .01f) mesh.characterSize *= Mathf.Min(maxWidth / w, maxHeight / h);
            else mesh.characterSize = maxHeight / (mesh.fontSize * .1f);
            go.isStatic = true;
            Log.Add($"lettering '{text}': measured {w:F2}x{h:F2}, characterSize {mesh.characterSize:F3}");
        }

        static Bounds? BoundsOf(UnityEngine.SceneManagement.Scene scene, System.Func<Renderer, bool> match)
        {
            Bounds? b = null;
            foreach (var r in scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Renderer>(false)).Where(match))
                if (b.HasValue) { var x = b.Value; x.Encapsulate(r.bounds); b = x; } else b = r.bounds;
            return b;
        }

        // ---------- Mansion arcade ----------
        // The game room read as a black box: the slot and cabinet screens glow now, and the billiard table gets
        // the pendant pool of light it is dressed for, with a low violet spill off the cabinet row.
        static void ArcadeLights(UnityEngine.SceneManagement.Scene scene, Transform root)
        {
            var tables = scene.GetRootGameObjects().SelectMany(go => go.GetComponentsInChildren<Renderer>(false))
                .Where(r => r.sharedMaterials.Any(m => m && m.name.StartsWith("M_PoolTable"))).Select(r => r.bounds).ToList();
            var table = BoundsOf(scene, r => r.sharedMaterials.Any(m => m && m.name.StartsWith("M_PoolTable")));
            var cabinets = BoundsOf(scene, r => r.sharedMaterials.Any(m => m && m.name.StartsWith("MI_ArcadeTV")));
            if (!table.HasValue || !cabinets.HasValue) { Log.Add("arcade: pool table or cabinets not found"); return; }
            var g = Group(root, "Mansion arcade practicals");
            var t = table.Value;
            // One pendant pool per table (inverse-square falloff: ~1.4 m to the felt).
            foreach (var tb in tables)
                Light(g, "Billiard pendant pool", new Vector3(tb.center.x, tb.max.y + 1.2f, tb.center.z), new Color(1f, .84f, .6f), 3.2f, 4f, LightType.Spot, false, 75, new Vector3(90, 0, 0));
            var c = cabinets.Value;
            Light(g, "Cabinet row spill (violet)", new Vector3(c.center.x, 2.3f, c.center.z), new Color(.62f, .5f, 1f), 1.4f, 9f);
            Log.Add($"arcade: pendant over pool table {t.center:F1}, spill at cabinets {c.center:F1}");
        }

        // ---------- Grotto ----------
        // Seen from the north lawn the boulders were flat black shapes. Warm in-ground uplights graze the rock.
        static void GrottoUplights(UnityEngine.SceneManagement.Scene scene, Transform root)
        {
            var grotto = scene.GetRootGameObjects().SelectMany(go => go.GetComponentsInChildren<Transform>(true)).FirstOrDefault(x => x.name.StartsWith("Grotto — rock arch"));
            if (!grotto) { Log.Add("grotto: not found"); return; }
            var rs = grotto.GetComponentsInChildren<Renderer>(); var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
            var g = Group(root, "Grotto rock uplights");
            var bronze = Mat("Polish_DarkBronze", new Color(.075f, .062f, .05f), .45f, null, .6f);
            var lens = Mat("Polish_LanternGlow", new Color(1f, .86f, .62f), .3f, new Color(2.4f, 1.6f, .78f));
            Physics.SyncTransforms();
            int n = 0;
            foreach (float dx in new[] { -.32f, 0, .32f })
            {
                var p = new Vector3(b.center.x + dx * b.size.x, 3, b.max.z + .7f);
                if (!Physics.Raycast(p, Vector3.down, out var ground, 6, ~0, QueryTriggerInteraction.Ignore)) continue;
                p = ground.point;
                Block(g, "In-ground uplight housing", p + new Vector3(0, .02f, 0), new Vector3(.2f, .04f, .2f), bronze, false, 1, 0, false);
                Block(g, "In-ground uplight lens", p + new Vector3(0, .042f, 0), new Vector3(.14f, .006f, .14f), lens, false, 1, 0, false);
                var aim = new Vector3(b.center.x + dx * b.size.x * .8f, 2.2f, b.max.z - 3.5f); // low enough to graze the base boulders too
                Light(g, "Grotto rock uplight", p + Vector3.up * .15f, new Color(1f, .8f, .58f), 14f, 9, LightType.Spot, false, 85, Quaternion.LookRotation(aim - p).eulerAngles);
                n++; Log.Add($"grotto: uplight at {p:F1} on {ground.collider.name}, aimed at {aim:F1}");
            }
            Log.Add($"grotto: {n} uplights on the north side of {b.center:F1}/{b.size:F1}");
        }

        // ---------- Mansion front door ----------
        // The entry had no light of its own: a pair of bronze wall lanterns and a soft downlight mark the door.
        static void MansionEntry(Transform root)
        {
            Physics.SyncTransforms();
            float doorX = 22.3f; // measured from the close-up: the 2.4 m frame is centred here
            if (!Physics.Raycast(new Vector3(doorX, 2.6f, 50), Vector3.forward, out var hit, 12, ~0, QueryTriggerInteraction.Ignore))
            {
                Log.Add("mansion entry: facade not found");
                return;
            }
            float wall = hit.point.z;
            var g = Group(root, "Mansion front door lanterns");
            var bronze = Mat("Polish_DarkBronze", new Color(.075f, .062f, .05f), .45f, null, .6f);
            var glass = Mat("Polish_LanternGlow", new Color(1f, .86f, .62f), .3f, new Color(2.4f, 1.6f, .78f));
            glass.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            foreach (float dx in new[] { -1.45f, 1.45f }) // just outside the frame, clear of the potted cypress
            {
                // Each lantern sits on the wall face beside the door (the door itself may be recessed).
                float face = Physics.Raycast(new Vector3(doorX + dx, 2.05f, 50), Vector3.forward, out var side, 12, ~0, QueryTriggerInteraction.Ignore) ? side.point.z : wall;
                Log.Add($"mansion entry: lantern at x {doorX + dx:F2} on {(side.collider ? side.collider.name : "door plane")} z {face:F2}");
                var p = new Vector3(doorX + dx, 2.05f, face);
                Block(g, "Wall lantern backplate", p + new Vector3(0, 0, -.02f), new Vector3(.14f, .46f, .04f), bronze, false, 1, 0, false);
                Block(g, "Wall lantern body", p + new Vector3(0, 0, -.11f), new Vector3(.16f, .34f, .14f), bronze, false, 1, 0, false);
                Block(g, "Wall lantern glass", p + new Vector3(0, 0, -.185f), new Vector3(.12f, .28f, .012f), glass, false, 1, 0, false);
                Block(g, "Wall lantern cap", p + new Vector3(0, .2f, -.11f), new Vector3(.2f, .03f, .18f), bronze, false, 1, 0, false);
                Light(g, "Wall lantern glow", p + new Vector3(0, 0, -.35f), Warm, .7f, 3.2f);
            }
            Light(g, "Entry downlight", new Vector3(doorX, 3.2f, wall - .7f), Warm, 2.4f, 7.5f, LightType.Spot, false, 105, new Vector3(90, 0, 0));
            Log.Add($"mansion entry: lanterns either side of the door, facade face z {wall:F2} ({hit.collider.name})");
        }
    }
}
#endif
