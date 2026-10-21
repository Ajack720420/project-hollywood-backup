#if UNITY_EDITOR
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectHollywood.Editor.Expansion
{
    // Whole-level review shots for the 2026-10-20 coherence/polish pass (read-only).
    public static class LevelPolishSurvey
    {
        public static readonly (string name, Vector3 from, Vector3 to)[] Views =
        {
            ("00_aerial_south", new Vector3(20, 120, -150), new Vector3(20, 0, 30)),
            ("01_aerial_east", new Vector3(190, 95, 30), new Vector3(20, 0, 40)),
            ("02_aerial_north", new Vector3(10, 110, 230), new Vector3(10, 0, 40)),
            ("03_hub_street_east", new Vector3(-30, 1.7f, -2), new Vector3(30, 1.5f, 0)),
            ("04_hub_street_west", new Vector3(40, 1.7f, 2), new Vector3(-20, 1.5f, 0)),
            ("05_north_alley_to_mansion", new Vector3(-20, 1.7f, 41.5f), new Vector3(20, 3, 60)),
            ("06_south_alley_east", new Vector3(-30, 1.7f, -41.5f), new Vector3(50, 1.5f, -41.5f)),
            ("07_west_woods_trail", new Vector3(-58, 1.7f, -20), new Vector3(-58, 1.5f, 20)),
            ("08_west_gate", new Vector3(-60, 1.7f, 0), new Vector3(-72, 2, 0)),
            ("09_spur_north", new Vector3(54, 1.7f, -40), new Vector3(54, 1.5f, 30)),
            ("10_spur_south", new Vector3(54, 1.7f, 38), new Vector3(54, 1.5f, -30)),
            ("11_restaurant_front", new Vector3(50, 2, 10), new Vector3(66, 2, 24)),
            ("12_restaurant_dining", new Vector3(62.2f, 1.65f, 28.5f), new Vector3(74, 1.1f, 22)),
            ("13_restaurant_kitchen", new Vector3(74.5f, 1.65f, 30), new Vector3(75, 1, 15)),
            ("14_restaurant_rear", new Vector3(88, 1.8f, 8), new Vector3(77, 1.3f, 22)),
            ("15_store_front", new Vector3(52, 2, -4), new Vector3(62, 3, -30)),
            ("16_store_sales", new Vector3(63.5f, 1.75f, -43), new Vector3(80, 1.2f, -22)),
            ("17_store_aisles", new Vector3(69, 1.7f, -28), new Vector3(81, 1.1f, -28)),
            ("18_store_stockroom", new Vector3(82, 1.7f, -18), new Vector3(87, 1, -28)),
            ("19_service_court", new Vector3(104, 2.2f, -48), new Vector3(96, 1.5f, 10)),
            ("20_north_lane", new Vector3(100, 1.8f, 36), new Vector3(60, 1.5f, 38)),
            ("21_mansion_approach", new Vector3(21, 1.8f, 42), new Vector3(21, 3, 60)),
            ("22_mansion_facade_wide", new Vector3(-10, 3, 44), new Vector3(15, 3, 62)),
            ("23_mansion_east_garden_pool", new Vector3(50, 2.2f, 70), new Vector3(58, 1, 100)),
            ("24_pool_from_north", new Vector3(58, 2.2f, 118), new Vector3(57, 0, 90)),
            ("25_mansion_west_side", new Vector3(-38, 1.8f, 60), new Vector3(-38, 1.5f, 130)),
            ("26_mansion_rear", new Vector3(50, 2, 138), new Vector3(-20, 1.5f, 134)),
            ("27_mansion_foyer", new Vector3(19, 1.9f, 59), new Vector3(10, 1.5f, 75)),
            ("28_mansion_great_hall", new Vector3(5, 1.9f, 64), new Vector3(-5, 1.4f, 80)),
            ("29_mansion_arcade", new Vector3(-12, 1.9f, 76), new Vector3(-26, 1.2f, 82)),
            ("30_mansion_kitchen", new Vector3(20, 1.9f, 82), new Vector3(30, 1.2f, 90)),
            ("31_mansion_upstairs", new Vector3(6, 6.9f, 83), new Vector3(-2, 6, 92)),
            ("32_mansion_lower", new Vector3(10, -4.4f, 92), new Vector3(16, -5, 84)),
            ("33_ne_corner_fence", new Vector3(58, 1.8f, 130), new Vector3(66, 2, 142)),
            ("34_se_corner_fence", new Vector3(95, 1.8f, -62), new Vector3(110, 2, -72)),
            ("35_hub_from_mansion_roofline", new Vector3(20, 9, 54), new Vector3(0, 0, 0)),
        };

        // Extra after-only views: the fixed spots, plus replacements for baseline cameras that ended up inside
        // geometry (24 grotto rocks, 29 arcade cabinet, 32 lower-level wall).
        public static readonly (string name, Vector3 from, Vector3 to)[] Extras =
        {
            ("40_waldebt_storefront_sign", new Vector3(46, 2.2f, -16), new Vector3(60.8f, 4.6f, -28)),
            ("41_mansion_front_door", new Vector3(19, 1.7f, 47), new Vector3(22.3f, 1.8f, 57)),
            ("42_estate_west_walk", new Vector3(-38, 1.7f, 58), new Vector3(-38, 1.5f, 100)),
            ("43_mansion_arcade", new Vector3(-12.5f, 1.7f, 85), new Vector3(-27, 1.3f, 77)),
            ("44_pool_from_north_lawn", new Vector3(50, 2.2f, 124), new Vector3(57, .5f, 96)),
            ("45_store_sales_floor", new Vector3(63.5f, 1.75f, -40), new Vector3(78, .9f, -26)),
            ("46_combover_from_street", new Vector3(50, 1.8f, 30), new Vector3(61, 3, 21)),
        };

        public static void Capture(string folder)
        {
            EditorSceneManager.OpenScene(ExpansionBuilder.ScenePath, OpenSceneMode.Single);
            Directory.CreateDirectory(folder);
            foreach (var (name, from, to) in Views)
                ExpansionCapture.View(Rel(folder, name + ".png"), from, to, 66, 1280, 720, 450);
            ExpansionCapture.Plan(Rel(folder, "plan_overview.png"), new Vector2(-80, -80), new Vector2(116, 150), 40, -12, 5);
        }

        // ExpansionCapture writes under Recordings/ExpansionStudy/Captures; step back out to the given folder.
        static string Rel(string folder, string file) => "../../../" + folder + "/" + file;

        public static void Before() { Capture("Recordings/LevelPolish_2026-10-20/before"); DumpRoots(); }
        public static void After()
        {
            Capture("Recordings/LevelPolish_2026-10-20/after");
            AfterExtras();
        }

        public static void AfterExtras()
        {
            EditorSceneManager.OpenScene(ExpansionBuilder.ScenePath, OpenSceneMode.Single);
            foreach (var (name, from, to) in Extras)
                ExpansionCapture.View(Rel("Recordings/LevelPolish_2026-10-20/after", name + ".png"), from, to, 66, 1280, 720, 450);
        }

        public static void DumpRoots()
        {
            var scene = EditorSceneManager.OpenScene(ExpansionBuilder.ScenePath, OpenSceneMode.Single);
            var sb = new StringBuilder();
            foreach (var root in scene.GetRootGameObjects())
            {
                ExpansionSurvey.RenderBounds(root.transform, out var b, out int n);
                sb.AppendLine($"{root.name} [{(root.activeSelf ? "on" : "OFF")}] kids={root.transform.childCount} renderers={n} lights={root.GetComponentsInChildren<Light>(true).Length} bounds={b.center:F0}/{b.size:F0}");
                foreach (Transform c in root.transform)
                {
                    ExpansionSurvey.RenderBounds(c, out var cb, out int cn);
                    sb.AppendLine($"   {c.name} [{(c.gameObject.activeSelf ? "on" : "OFF")}] kids={c.childCount} renderers={cn} bounds={cb.center:F0}/{cb.size:F0}");
                }
            }
            var lights = Object.FindObjectsByType<Light>();
            sb.AppendLine($"LIGHTS {lights.Length}, shadowed {lights.Count(l => l.shadows != LightShadows.None)}");
            File.WriteAllText("Recordings/LevelPolish_2026-10-20/scene_roots.txt", sb.ToString());
        }
    }
}
#endif
