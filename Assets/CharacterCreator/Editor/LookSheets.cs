using System.Collections.Generic;
using SlopCreator.CharacterCreator;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SlopCreator.Characters.Editor
{
    /// <summary>Preview sheets for looks that are easy to break without noticing: every hair material in black, red, blonde and gray
    /// (hair, scalp and beard must read as one color), the default underwear on extreme bodies, lips up close.</summary>
    static class LookSheets
    {
        static readonly string[] HairHex =
        {
            "#0D0B0A", // jet black (the tuned look: it must not change)
            "#4A3020", // brown
            "#9C4A2A", // copper
            "#B98A4A", // honey blonde
            "#E3DCC8", // platinum
            "#6E6A66", // salt and pepper
            "#9A9792", // gray
            "#D9D6D0", // white
        };

        /// <summary>One row per hair color (top: black .. bottom: white): ponytail from behind and from the front (cap against tail), 3D buzz
        /// fade with a full beard on light and on deep skin, 3D waves with a goatee, short crop, TWA, knotless braids.</summary>
        public static void HairColors(Scene scene, Camera cam, HairLibrary lib, string outPath)
        {
            var portrait = (aim: new Vector3(0f, 0.045f, 0.01f), from: new Vector3(0.42f, 0.10f, 0.86f), fov: 18f);
            var shots = new (string body, string hair, string beard, float tone, Vector3 aim, Vector3 from, float fov)[]
            {
                ("Female", "ponytail_sleek", "none", 0.22f, new Vector3(0f, 0.03f, -0.05f), new Vector3(1.15f, 0.12f, -0.62f), 22f),
                ("Female", "ponytail_sleek", "none", 0.22f, new Vector3(0f, 0.06f, 0f), new Vector3(0.62f, 0.14f, 0.92f), 19f),
                ("Male", "buzz_fade", "full", 0.22f, portrait.aim, portrait.from, portrait.fov),
                ("Male", "buzz_fade", "full", 0.85f, portrait.aim, portrait.from, portrait.fov),
                ("Male", "waves_360", "goatee", 0.6f, portrait.aim, portrait.from, portrait.fov),
                ("Male", "short_crop", "none", 0.3f, portrait.aim, portrait.from, portrait.fov),
                ("Female", "twa", "none", 0.75f, new Vector3(0f, 0.06f, 0f), new Vector3(0.46f, 0.10f, 1.0f), 20f),
                ("Female", "knotless_braids", "none", 0.7f, new Vector3(0f, 0.04f, 0f), new Vector3(0.46f, 0.08f, 1.0f), 22f),
            };
            var sheet = new PreviewSheet(cam, outPath, shots.Length, shots.Length * HairHex.Length, 300, 300);
            foreach (var hex in HairHex)
                foreach (var s in shots)
                {
                    if (lib.FindEntry(s.hair, s.body)?.HasModel != true)
                    {
                        sheet.Skip();
                        continue;
                    }
                    var r = CharacterCreatorController.DefaultRecipe(s.body);
                    r.skinTone = s.tone;
                    r.hair.style = s.hair;
                    CreatorCatalog.ApplyPaintedDefaults(r.hair, s.hair);
                    BeardStyles.ApplyTo(r.beard, s.beard);
                    r.hair.color = r.beard.color = hex;
                    var go = PreviewSheet.Spawn(scene, r, lib, 270f);
                    sheet.Add(PreviewSheet.Bone(go, HumanBodyBones.Head) + s.aim, s.from, s.fov);
                    Object.DestroyImmediate(go);
                }
            sheet.Save();
        }

        /// <summary>The default underwear on extreme bodies: front, side and back rows, men above women. The waistband must run level and
        /// clean round the body on every one of them.</summary>
        public static void Underwear(Scene scene, Camera cam, HairLibrary lib, string outPath)
        {
            var bodies = new[]
            {
                new (string shape, float value)[0],
                new[] { ("BodyHeavy", 0.5f) },
                new[] { ("BodyHeavy", 1f) },
                new[] { ("BodyHeavy", 0.5f), ("BodyBodybuilderSize", 0.5f) },
                new[] { ("BodyPregnant", 0.8f) },
                new[] { ("BodyBigHips", 0.6f), ("BodyAssLarge", 0.6f), ("BodyNarrowWaist", 0.35f) },
                new[] { ("BodyEmaciated", 0.8f) },
            };
            var views = new[] { new Vector3(0.12f, 0.12f, 2.0f), new Vector3(2.0f, 0.12f, 0.12f), new Vector3(0.12f, 0.12f, -2.0f) };
            var sheet = new PreviewSheet(cam, outPath, bodies.Length, bodies.Length * views.Length * 2, 280, 260);
            foreach (var body in new[] { "Male", "Female" })
            {
                var people = new List<GameObject>();
                foreach (var shapes in bodies)
                {
                    var r = CharacterCreatorController.DefaultRecipe(body);
                    r.skinTone = 0.55f;
                    foreach (var (shape, value) in shapes) r.shapes.Add(new ShapeValue { name = shape, value = value });
                    var go = PreviewSheet.Spawn(scene, r, lib, 300f + people.Count * 3f);
                    people.Add(go);
                }
                foreach (var v in views)
                    foreach (var go in people)
                        sheet.Add(PreviewSheet.Bone(go, HumanBodyBones.Hips) + new Vector3(0f, 0.0f, 0f), v, 17f);
                foreach (var go in people) Object.DestroyImmediate(go);
            }
            sheet.Save();
        }

        /// <summary>Lips close up, men above women: four tones straight on, then the three-quarter view, a darker and a lighter lip tone.</summary>
        public static void Lips(Scene scene, Camera cam, HairLibrary lib, string outPath)
        {
            var cells = new (float tone, float lipTint, bool side)[]
            {
                (0.12f, 0f, false), (0.45f, 0f, false), (0.75f, 0f, false), (0.97f, 0f, false), (0.6f, 0f, true), (0.6f, 1f, false), (0.6f, -1f, false),
            };
            var sheet = new PreviewSheet(cam, outPath, cells.Length, cells.Length * 2, 300, 220);
            foreach (var body in new[] { "Male", "Female" })
                foreach (var c in cells)
                {
                    var r = CharacterCreatorController.DefaultRecipe(body);
                    r.skinTone = c.tone;
                    r.lipTint = c.lipTint;
                    r.beard.shadow = 0f;
                    var go = PreviewSheet.Spawn(scene, r, lib, 330f);
                    sheet.Add(PreviewSheet.Bone(go, HumanBodyBones.Head) + new Vector3(0f, -0.002f, 0.08f), c.side ? new Vector3(0.26f, 0.0f, 0.34f) : new Vector3(0.0f, 0.0f, 0.42f), 11f);
                    Object.DestroyImmediate(go);
                }
            sheet.Save();
        }
    }
}
