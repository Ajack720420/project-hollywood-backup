using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SlopCreator.CharacterCreator;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace SlopCreator.Characters.Editor
{
    /// <summary>
    /// Whole-body sheets for the body builds (CreatorCatalog.BodyTypes) and the body sliders' limits, in the creator's studio light.
    /// <para><see cref="Types"/>: the four builds on both bodies, front and side, in underwear and in a tee + shorts + sneakers (the clothing
    /// follows the body shapes), then long locs over the tee on the heavy and very muscular builds (HairClothPush), plus the ends of each
    /// build's fine-tune range (the lightest and the most extreme body the sliders allow from it).</para>
    /// <para><see cref="FromSpec"/>: any grid of bodies from a JSON file, for look-dev of slider values without recompiling
    /// (<c>CharacterPipeline.BodySheetBatch -bodySpec spec.json -bodyOut out.png</c>).</para>
    /// </summary>
    static class BodySheets
    {
        const string Tee = "tee_greedy_block_party";
        const string Shorts = "shorts_sike_court";
        const string Shoes = "sneakers_lowtop_leather";

        [Serializable]
        class Spec
        {
            public int cols = 8, cellW = 180, cellH = 360;
            public float dist = 3.9f, fov = 30f;
            public Cell[] cells = Array.Empty<Cell>();
        }

        [Serializable]
        class Cell
        {
            public string body = "Male";
            public string build = "";          // a CreatorCatalog body type first ("" = the plain body)
            public string shapes = "";         // then these: "BodyHeavy=1;BodyBodybuilderSize=0.5"
            public float angle;                // 0 = front, 90 = side, 180 = back
            public bool dressed;               // tee + shorts + sneakers
            public string outfit = "";         // instead of `dressed`: "id:colorway:fit|id:colorway|id" ("" parts = the item's defaults)
            public string hair = "";           // "" = the default recipe's
            public string view = "full";       // full | torso | legs (hips to the floor, closer)
            public string skin = "";           // skin shader floats for look-dev: "_BodySheen=0;_HasDetailScale=0"
            public bool skip;
        }

        /// <summary>A recipe on the default face and skin, with a build and/or body shapes, optionally dressed.</summary>
        static CharacterRecipe Recipe(string body, string build, IEnumerable<(string shape, float value)> shapes, bool dressed, string hair)
        {
            bool female = body == "Female";
            var r = CharacterCreatorController.DefaultRecipe(body);
            r.skinTone = female ? .70f : .77f;
            var values = r.shapes.ToDictionary(s => s.name, s => s.value);
            var type = CreatorCatalog.BodyTypeById(build);
            if (type != null)
            {
                foreach (var kv in CreatorCatalog.BodyTypeValues(type, body)) values[kv.Key] = kv.Value;
                r.build = type.id;
            }
            foreach (var (shape, value) in shapes) values[shape] = value;
            r.shapes = values.Where(kv => kv.Value > 0f).Select(kv => new ShapeValue { name = kv.Key, value = kv.Value }).ToList();
            if (!string.IsNullOrEmpty(hair))
            {
                r.hair.style = hair;
                CreatorCatalog.ApplyPaintedDefaults(r.hair, hair);
            }
            if (dressed)
            {
                r.outfit.Add(new OutfitSetting { id = Tee, colorway = female ? "Cherry Pop" : "Bone" });
                r.outfit.Add(new OutfitSetting { id = Shorts, colorway = female ? "Eastside Teal" : "Royal" });
                r.outfit.Add(new OutfitSetting { id = Shoes, colorway = "Triple White" });
            }
            return r;
        }

        /// <summary>A cell's own outfit: "id:colorway:fit|id:colorway|id" (2026-12-07, jeans look-dev).</summary>
        static void Wear(CharacterRecipe r, string outfit)
        {
            if (string.IsNullOrEmpty(outfit)) return;
            r.outfit.Clear();
            foreach (var piece in outfit.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var p = piece.Split(':');
                r.outfit.Add(new OutfitSetting
                {
                    id = p[0].Trim(),
                    colorway = p.Length > 1 ? p[1].Trim() : "",
                    fit = p.Length > 2 ? p[2].Trim() : "",
                });
            }
        }

        static IEnumerable<(string, float)> ParseShapes(string text)
        {
            foreach (var part in (text ?? "").Split(new[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var kv = part.Split('=');
                if (kv.Length == 2 && float.TryParse(kv[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v))
                    yield return (kv[0].Trim(), v);
            }
        }

        static GameObject Spawn(Scene scene, CharacterRecipe r, HairLibrary lib)
        {
            var go = PreviewSheet.Spawn(scene, r, lib, 270f);
            go.GetComponent<GarmentPose>()?.SamplePose();
            return go;
        }

        /// <summary>The whole body (feet to the top of the head) from <paramref name="angle"/> degrees around it, or the torso closer up.</summary>
        static void Shot(PreviewSheet sheet, GameObject go, float angle, float dist, float fov, string view = "full")
        {
            var hips = PreviewSheet.Bone(go, HumanBodyBones.Hips);
            var head = PreviewSheet.Bone(go, HumanBodyBones.Head);
            bool torso = view == "torso", legs = view == "legs";
            float y = torso ? Mathf.Lerp(hips.y, head.y, 0.45f) : legs ? hips.y * 0.55f : (head.y + 0.13f) * 0.5f;
            var view3 = Quaternion.Euler(0f, angle, 0f) * new Vector3(0f, 0.03f, torso || legs ? dist * 0.6f : dist);
            sheet.Add(new Vector3(hips.x, y, hips.z), view3, fov);
        }

        /// <summary>Look-dev: skin shader floats on top of what CharacterAppearance set (its property block keeps the rest).</summary>
        static void SkinFloats(GameObject go, string text)
        {
            var body = BodyBind.BodyRenderer(go);
            if (body == null || string.IsNullOrEmpty(text)) return;
            var mpb = new MaterialPropertyBlock();
            body.GetPropertyBlock(mpb, 0);
            foreach (var (name, value) in ParseShapes(text)) mpb.SetFloat(name, value);
            body.SetPropertyBlock(mpb, 0);
        }

        public static void FromSpec(Scene scene, Camera cam, HairLibrary lib, string specPath, string outPath)
        {
            var spec = JsonUtility.FromJson<Spec>(File.ReadAllText(specPath));
            var sheet = new PreviewSheet(cam, outPath, spec.cols, spec.cells.Length, spec.cellW, spec.cellH);
            // one character per distinct body, posed once, then every view of it
            GameObject go = null;
            string key = null;
            foreach (var c in spec.cells)
            {
                if (c.skip)
                {
                    sheet.Skip();
                    continue;
                }
                string k = $"{c.body}|{c.build}|{c.shapes}|{c.dressed}|{c.outfit}|{c.hair}|{c.skin}";
                if (k != key)
                {
                    if (go != null) Object.DestroyImmediate(go);
                    var recipe = Recipe(c.body, c.build, ParseShapes(c.shapes), c.dressed, c.hair);
                    Wear(recipe, c.outfit);
                    go = Spawn(scene, recipe, lib);
                    SkinFloats(go, c.skin);
                    key = k;
                }
                Shot(sheet, go, c.angle, spec.dist, spec.fov, c.view);
            }
            if (go != null) Object.DestroyImmediate(go);
            sheet.Save();
        }

        /// <summary>Per body (men, then women), 8 columns: the four builds front + side in underwear; the same dressed; long locs over
        /// the tee on the heavy and very muscular builds (three-quarter, side, back); the near and far end of each build's range
        /// (CreatorCatalog.BodyTypeRange: what the randomizer draws from) in underwear, then dressed.</summary>
        public static void Types(Scene scene, Camera cam, HairLibrary lib, string outPath)
        {
            const float dist = 3.9f, fov = 30f;
            var types = CreatorCatalog.BodyTypes;
            int rows = 0;
            var plan = new List<Action<PreviewSheet>>();
            foreach (var body in new[] { "Male", "Female" })
            {
                foreach (bool dressed in new[] { false, true })
                {
                    rows++;
                    plan.Add(sheet =>
                    {
                        foreach (var t in types)
                        {
                            var go = Spawn(scene, Recipe(body, t.id, Array.Empty<(string, float)>(), dressed, ""), lib);
                            Shot(sheet, go, 0f, dist, fov);
                            Shot(sheet, go, 90f, dist, fov);
                            Object.DestroyImmediate(go);
                        }
                    });
                }
                // long locs over the tee (hair rides out over the shirt: HairClothPush)
                rows++;
                plan.Add(sheet =>
                {
                    int used = 0;
                    foreach (var id in new[] { "heavy", "muscular" })
                    {
                        if (lib == null || lib.FindEntry("freeform_locs", body)?.HasModel != true) break;
                        var go = Spawn(scene, Recipe(body, id, Array.Empty<(string, float)>(), true, "freeform_locs"), lib);
                        foreach (float a in new[] { 20f, 90f, 180f })
                        {
                            Shot(sheet, go, a, dist, fov, "torso");
                            used++;
                        }
                        Object.DestroyImmediate(go);
                    }
                    for (; used < 8; used++) sheet.Skip();
                });
                // the ends of each build's range (near end, far end), bare and dressed
                foreach (bool dressed in new[] { false, true })
                {
                    rows++;
                    plan.Add(sheet =>
                    {
                        foreach (var t in types)
                        {
                            var (low, high) = CreatorCatalog.BodyTypeRange(t, body);
                            foreach (var ends in new[] { low, high })
                            {
                                var go = Spawn(scene, Recipe(body, "", ends.Select(kv => (kv.Key, kv.Value)), dressed, ""), lib);
                                Shot(sheet, go, 0f, dist, fov);
                                Object.DestroyImmediate(go);
                            }
                        }
                    });
                }
            }
            var sheetOut = new PreviewSheet(cam, outPath, 8, rows * 8, 180, 360);
            foreach (var step in plan) step(sheetOut);
            sheetOut.Save();
        }
    }
}
