#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectHollywood.Editor.Expansion
{
    // Interior review shots for every room of the level. Each point gets two auto-framed views: the camera stands
    // at eye height and looks down the two longest clear sight lines (at least 100 degrees apart), so no shot
    // stares into a wall.
    public static class LevelInteriorSurvey
    {
        static readonly (string name, Vector3 floor)[] Rooms =
        {
            ("mansion_foyer", new Vector3(16, .3f, 62)), ("mansion_main_hall", new Vector3(0, .3f, 65)), ("mansion_arcade", new Vector3(-23, .3f, 79)),
            ("mansion_dining_wing", new Vector3(8, .3f, 101)), ("mansion_home_gym", new Vector3(12, .3f, 120)), ("mansion_kitchen", new Vector3(26, .3f, 86)),
            ("mansion_west_wing", new Vector3(-2, .3f, 109)), ("mansion_upstairs_bedroom", new Vector3(0, 5.3f, 89)), ("mansion_upstairs_bath", new Vector3(14, 5.3f, 91)),
            ("mansion_upstairs_gallery", new Vector3(8, 5.3f, 80)), ("mansion_lower_level", new Vector3(16, -6.3f, 87)), ("mansion_stair_landing", new Vector3(12, -2.3f, 75.5f)),
            ("restaurant_dining", new Vector3(66.5f, .1f, 27.5f)), ("restaurant_counter", new Vector3(72.5f, .1f, 23)), ("restaurant_kitchen", new Vector3(75.4f, .1f, 21)),
            ("store_checkouts", new Vector3(68.2f, .1f, -26.5f)), ("store_cross_aisle", new Vector3(74.8f, .1f, -25)), ("store_cooler_aisle", new Vector3(73, .1f, -17)),
            ("store_apparel", new Vector3(75, .1f, -39)), ("store_stockroom_west", new Vector3(86.5f, .1f, -18)), ("store_stockroom_east", new Vector3(84.8f, .1f, -32.5f)),
            ("store_security_nook", new Vector3(85, .1f, -40)),
        };

        public static void Before() => Capture("Recordings/LevelPolish_2026-10-20/interiors_before");
        public static void After() => Capture("Recordings/LevelPolish_2026-10-20/interiors_after");

        public static void Capture(string folder)
        {
            var scene = EditorSceneManager.OpenScene(ExpansionBuilder.ScenePath, OpenSceneMode.Single);
            Directory.CreateDirectory(folder);
            Physics.SyncTransforms();
            var points = new List<(string, Vector3)>(Rooms);
            // House interiors: the receipt objective markers sit inside every home.
            foreach (var t in scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true))
                         .Where(t => t.name.StartsWith("Interior_")).OrderBy(t => int.TryParse(t.name.Substring(9), out int n) ? n : 99))
                points.Add(("house_" + t.name.ToLowerInvariant(), t.position));
            var log = new StringBuilder();
            int i = 0;
            foreach (var (name, p) in points)
            {
                var floor = ExpansionBuilder.FloorBelow(p + Vector3.up * 1.2f);
                var eye = floor + Vector3.up * 1.6f;
                var dirs = Enumerable.Range(0, 24).Select(k => Quaternion.Euler(0, k * 15, 0) * Vector3.forward)
                    .Select(d => (d, dist: Physics.SphereCast(eye, .12f, d, out var h, 14, ~0, QueryTriggerInteraction.Ignore) ? h.distance : 14f)).ToList();
                var first = dirs.OrderByDescending(x => x.dist).First();
                var second = dirs.Where(x => Vector3.Angle(x.d, first.d) >= 100).OrderByDescending(x => x.dist).First();
                int j = 0;
                foreach (var (d, dist) in new[] { first, second })
                {
                    var target = eye + d * Mathf.Clamp(dist - .5f, 1.5f, 7f); target.y = floor.y + 1.0f;
                    string file = $"{i:00}_{name}_{(j == 0 ? "a" : "b")}.png";
                    ExpansionCapture.View("../../../" + folder + "/" + file, eye - d * .25f, target, 72, 1280, 720, 120);
                    log.AppendLine($"{file}: eye {eye:F1} dir {d:F2} clear {dist:F1} m");
                    j++;
                }
                i++;
            }
            File.WriteAllText(folder + "/views.txt", log.ToString());
        }
    }
}
#endif
