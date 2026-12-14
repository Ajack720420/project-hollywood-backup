using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SlopCreator.CharacterCreator;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SlopCreator.Characters.Editor
{
    /// <summary>Preview sheets for skin decals, clothing zones and the NPC presets.</summary>
    static class DecalSheets
    {
        static GameObject Spawn(Scene scene, CharacterRecipe r, HairLibrary lib, float x) => PreviewSheet.Spawn(scene, r, lib, x);
        static Vector3 Bone(GameObject go, HumanBodyBones b) => PreviewSheet.Bone(go, b);

        /// <summary>Tattoos, marks, scars and wrinkles up close (top row: men, middle: women, bottom: deep skin, an elder, a light tone).</summary>
        public static void Decals(Scene scene, Camera cam, HairLibrary lib, string outPath)
        {
            var man = CharacterCreatorController.DefaultRecipe("Male");
            man.hair.style = "bald";
            man.hair.density = 0f;
            void Put(CharacterRecipe r, params (string id, string spot)[] decals)
            {
                foreach (var (id, spot) in decals) r.decals.Add(new DecalSetting { id = id, placement = spot });
            }
            Put(man, ("icon_undereye_stars", "under_eye_left"), ("icon_crescent_stars", "temple_right"), ("script_blessed", "neck_right"), ("script_313_oldeng", "neck_left"),
                ("script_detroit_arch", "chest_center"), ("icon_angel_wings", "upper_back"), ("icon_detroit_skyline", "forearm_right"), ("script_loyalty", "forearm_left"),
                ("icon_clock_313", "upper_arm_right"), ("icon_crown", "hand_right"), ("scar_brow_slash", "brow_left"), ("scar_cheek_vertical", "cheek_right"), ("script_respect", "belly"));
            var deep = CharacterCreatorController.Clone(man);
            deep.skinTone = 0.95f;
            var light = CharacterCreatorController.Clone(man);
            light.skinTone = 0.1f;
            light.undertone = 0f;
            var woman = CharacterCreatorController.DefaultRecipe("Female");
            woman.skinTone = 0.5f;
            woman.hair.style = "cornrows";
            CreatorCatalog.ApplyPaintedDefaults(woman.hair, "cornrows");
            Put(woman, ("freckles_full_face", "face_full"), ("freckles_shoulder_chest", "shoulders_chest"), ("mole_upper_lip", "lip_right"), ("mole_cheekbone", "cheekbone_left"),
                ("icon_laurel_ear", "behind_ear_right"), ("icon_fine_rose", "neck_right"), ("script_faith", "nape"), ("icon_diamond_rays", "thigh_right"), ("icon_dagger", "calf_right"));
            var elder = CharacterCreatorController.DefaultRecipe("Male");
            elder.skinTone = 0.6f;
            elder.shapes.Add(new ShapeValue { name = "FaceOldFace", value = 0.5f });
            Put(elder, ("aging_forehead_furrows", "forehead"), ("aging_crows_feet", "eyes_outer"), ("aging_under_eye_crepe", "eyes_lower"), ("scar_stitched_temple", "temple_right"));

            var sheet = new PreviewSheet(cam, outPath, 4, 16, 480, 480);
            void Views(CharacterRecipe r, params (HumanBodyBones bone, Vector3 aim, Vector3 from, float fov)[] views)
            {
                var go = Spawn(scene, r, lib, 180f);
                foreach (var v in views) sheet.Add(Bone(go, v.bone) + v.aim, v.from, v.fov);
                UnityEngine.Object.DestroyImmediate(go);
            }
            var face = (HumanBodyBones.Head, new Vector3(0f, 0.06f, 0.05f), new Vector3(0.10f, 0.02f, 0.8f), 17f);
            var right = (HumanBodyBones.Head, new Vector3(0f, 0.0f, 0.02f), new Vector3(0.78f, 0.02f, 0.36f), 20f);
            var left = (HumanBodyBones.Head, new Vector3(0f, 0.0f, 0.02f), new Vector3(-0.78f, 0.02f, 0.36f), 20f);
            var chest = (HumanBodyBones.Chest, new Vector3(0f, 0.02f, 0f), new Vector3(0.1f, 0.05f, 1.5f), 24f);
            var back = (HumanBodyBones.Chest, new Vector3(0f, 0.06f, 0f), new Vector3(0.1f, 0.05f, -1.5f), 24f);
            var arm = (HumanBodyBones.RightLowerArm, Vector3.zero, new Vector3(1.2f, 0.15f, 0.55f), 26f);
            var leftArm = (HumanBodyBones.LeftLowerArm, Vector3.zero, new Vector3(-1.2f, 0.15f, 0.55f), 26f);
            Views(man, face, right, left, chest, back, arm, leftArm);
            Views(deep, right, chest);
            Views(light, right, chest);
            Views(woman, face, (HumanBodyBones.Head, new Vector3(0f, -0.05f, 0f), new Vector3(0.75f, 0.05f, -0.25f), 22f),
                (HumanBodyBones.Chest, new Vector3(0f, 0.10f, 0f), new Vector3(0.1f, 0.05f, 1.1f), 24f),
                (HumanBodyBones.RightLowerLeg, new Vector3(0f, 0.05f, 0f), new Vector3(1.6f, 0.1f, 0.9f), 36f));
            Views(elder, (HumanBodyBones.Head, new Vector3(0f, 0.08f, 0.05f), new Vector3(0.28f, 0.02f, 0.66f), 17f));
            sheet.Save();
        }

        /// <summary>The body with clothing zones hidden: every zone alone, then whole garments (hoodie, tee, jeans, shoes, all).</summary>
        public static void Zones(Scene scene, Camera cam, HairLibrary lib, string outPath)
        {
            var sets = BodyZones.All.Select(z => z).Concat(new[]
            {
                BodyZone.Chest | BodyZone.Belly | BodyZone.UpperBack | BodyZone.LowerBack | BodyZone.UpperArms | BodyZone.Forearms,
                BodyZone.Chest | BodyZone.Belly | BodyZone.UpperBack | BodyZone.LowerBack,
                BodyZone.Pelvis | BodyZone.UpperThighs | BodyZone.Thighs | BodyZone.Calves,
            }).ToArray();
            var sheet = new PreviewSheet(cam, outPath, 7, sets.Length * 2, 260, 520);
            foreach (var body in new[] { "Male", "Female" })
            {
                var go = Spawn(scene, CharacterCreatorController.DefaultRecipe(body), lib, 210f);
                var outfit = go.GetComponent<CharacterOutfit>();
                foreach (var z in sets)
                {
                    outfit.Show(z, false);
                    sheet.Add(new Vector3(210f, 0.92f, 0f), new Vector3(0.6f, 0.3f, 4.2f), 26f);
                }
                UnityEngine.Object.DestroyImmediate(go);
            }
            sheet.Save();
        }

        /// <summary>Head shots of every preset list but the concept lineup: unity_presets_&lt;file&gt;.png, in file order.</summary>
        public static void Presets(Scene scene, Camera cam, HairLibrary lib, string dir)
        {
            foreach (var group in PresetImport.All().Where(p => p.file != PresetImport.LineupFile).GroupBy(p => p.file))
            {
                var list = group.Select(p => p.recipe).ToList();
                var sheet = new PreviewSheet(cam, Path.Combine(dir, $"unity_presets_{group.Key}.png"), 6, list.Count, 320, 400);
                foreach (var r in list)
                {
                    var go = Spawn(scene, r, lib, 240f);
                    sheet.Add(Bone(go, HumanBodyBones.Head) + new Vector3(0f, 0.02f, 0f), new Vector3(0.30f, 0.04f, 1.3f), 25f);
                    UnityEngine.Object.DestroyImmediate(go);
                }
                sheet.Save();
            }
        }

        static CharacterRecipe Dressed(string body, string hair, float skinTone, params (string id, string way)[] pieces)
        {
            var r = CharacterCreatorController.DefaultRecipe(body);
            r.skinTone = skinTone;
            r.hair.style = hair;
            CreatorCatalog.ApplyPaintedDefaults(r.hair, hair);
            r.outfit = pieces.Select(p => new OutfitSetting { id = p.id, colorway = p.way }).ToList();
            return r;
        }

        /// <summary>Full-body AAA Phase 5 Detroit / YN clothing showcase in Unity URP studio lighting
        /// (matches all 6 layered Detroit concept looks + YN black hoodie/cargo/AF1 turnaround + headwear).</summary>
        public static void Clothing(Scene scene, Camera cam, HairLibrary lib, string outPath)
        {
            var looks = new[]
            {
                // 1) YN Turnaround Hero: Jet Black oversized hoodie + Charcoal stacked cargos + Triple White AF1s + 18K Gold chain!
                Dressed("Male", "waves_360", 0.74f,
                    ("hoodie_heavyweight_oversized", "Jet Black"), ("cargo_jeans_stacked", "Charcoal Wash"),
                    ("sneakers_lowtop_leather", "Triple White"), ("jewelry_chain_hoops_grillz", "18K Yellow Gold")),
                // 2) Concept Dre: Open Matte Black boxy puffer + Crisp White tee + Baggy Tactical Black cargos + White AF1s + Gold chain!
                Dressed("Male", "waves_360", 0.76f,
                    ("puffer_cropped_lavender", "Matte Black"), ("tee_heavyweight_crew", "Crisp White"),
                    ("cargo_pants_baggy_utility", "Tactical Black"), ("sneakers_lowtop_leather", "Triple White"),
                    ("jewelry_chain_hoops_grillz", "18K Yellow Gold")),
                // 3) Concept Tay: Open Duck Wheat Detroit work jacket + Jet Black hoodie + Washed Black stacked cargos + Wheat Timbs + Gold chain!
                Dressed("Male", "freeform_locs", 0.82f,
                    ("work_jacket_duck_canvas", "Carhartt Wheat"), ("hoodie_heavyweight_oversized", "Jet Black"),
                    ("cargo_jeans_stacked", "Washed Black"), ("boots_wheat_work", "Wheat Nubuck"),
                    ("jewelry_chain_hoops_grillz", "18K Yellow Gold")),
                // 4) Concept Big Mook: Open Washed Black denim chore jacket + Cream hoodie + Tactical Black baggy cargos + White AF1s + Detroit Buffs!
                Dressed("Male", "twists", 0.78f,
                    ("work_jacket_denim", "Washed Black"), ("hoodie_heavyweight_oversized", "Cream"),
                    ("cargo_pants_baggy_utility", "Tactical Black"), ("sneakers_lowtop_leather", "Triple White"),
                    ("eyewear_cartelier_bluffs", "White Horn / Gold")),
                // 5) Concept Kiara: Open Lavender cropped puffer + White ribbed crop tank + Baggy Concrete Gray cargos + White AF1s + Gold hoops/chain!
                Dressed("Female", "knotless_braids", 0.62f,
                    ("puffer_cropped_lavender", "Lavender"), ("tank_crop_ribbed", "White"),
                    ("cargo_pants_baggy_utility", "Concrete Gray"), ("sneakers_lowtop_leather", "Triple White"),
                    ("jewelry_chain_hoops_grillz", "18K Yellow Gold")),
                // 6) Concept Nia: Open Obsidian Black fur-hood puffer + Heather Gray hoodie + Baggy Heather Gray fleece sweats + White AF1s + Gold hoops!
                Dressed("Female", "ponytail_sleek", 0.66f,
                    ("puffer_long_fur_hood", "Obsidian Black"), ("hoodie_heavyweight_oversized", "Heather Gray"),
                    ("sweatpants_heavy_fleece", "Heather Gray"), ("sneakers_lowtop_leather", "Triple White"),
                    ("jewelry_chain_hoops_grillz", "18K Yellow Gold")),
                // 7) Concept Jada/Zoe: Open Maroon cropped puffer + Cream Sherpa hoodie + Tactical Black baggy cargos + Wheat Timbs!
                Dressed("Female", "afro_puff", 0.70f,
                    ("puffer_cropped_lavender", "Maroon"), ("hoodie_sherpa_cream", "Cream Sherpa"),
                    ("cargo_pants_baggy_utility", "Tactical Black"), ("boots_wheat_work", "Wheat Nubuck")),
                // 8) Streetwear Solo + Headwear: Crisp White tee + Distressed Blue stacked cargos + White AF1s + Detroit Fitted Cap!
                Dressed("Male", "buzz_fade", 0.76f,
                    ("tee_heavyweight_crew", "Crisp White"), ("cargo_jeans_stacked", "Distressed Blue"),
                    ("sneakers_lowtop_leather", "Triple White"), ("cap_fitted_313", "Detroit Black")),
            };
            var sheet = new PreviewSheet(cam, outPath, 4, looks.Length, 480, 760);
            foreach (var r in looks)
            {
                var go = Spawn(scene, r, lib, 270f);
                var yMid = 0.91f * go.transform.localScale.y;
                sheet.Add(new Vector3(270f, yMid, 0f), new Vector3(0.55f, 0.05f, 3.85f), 27f);
                UnityEngine.Object.DestroyImmediate(go);
            }
            sheet.Save();
        }

        public static void Summer(Scene scene, Camera cam, HairLibrary lib, string outPath, bool checkFit = false)
        {
            var looks = new[] {
                ("Male", "buzz_fade", "shirt_rickies_service", "Service Blue", "shorts_carpartt_utility", "Foundry Ochre"),
                ("Female", "afro_puff", "tee_greedy_block_party", "Cherry Pop", "shorts_sike_court", "Eastside Teal"),
                ("Male", "waves_360", "shirt_louie_resort", "Coney Espresso", "shorts_louie_resort", "Coney Espresso"),
                ("Female", "cornrows", "tank_grouchy_riviera", "Pistachio", "shorts_sike_court", "Blacktop"),
                ("Male", "twists", "jersey_detroit_vs_nobody", "Belle Isle Navy", "shorts_adios_track", "Club Burgundy"),
                ("Female", "knotless_braids", "tee_al_sham_crop", "Mulberry", "jorts_detroit_relaxed", "Faded Lake Blue"),
                ("Female", "ponytail_sleek", "shirt_rickies_service", "Garage Navy", "shorts_carpartt_utility", "Toolbox Olive"),
                ("Male", "twists", "tee_greedy_block_party", "Bone", "shorts_sike_court", "Royal"),
                ("Female", "cornrows", "shirt_louie_resort", "River Mist", "shorts_louie_resort", "River Mist"),
                ("Male", "short_crop", "tank_grouchy_riviera", "Cassis", "shorts_carpartt_utility", "Asphalt"),
                ("Female", "afro_puff", "jersey_detroit_vs_nobody", "Brick Gym", "shorts_adios_track", "Ink Blue"),
                ("Male", "freeform_locs", "tee_al_sham_crop", "Porcelain", "jorts_detroit_relaxed", "Night Wash"),
                ("Male", "buzz_fade", "tee_mack_ave_motor_club", "Vintage Cream", "shorts_carpartt_utility", "Foundry Ochre"),
                ("Female", "afro_puff", "tee_belle_isle_yachtish", "River Club Blue", "shorts_sike_court", "Eastside Teal"),
                ("Male", "waves_360", "tee_coney_endurance", "Countertop Cream", "shorts_adios_track", "Club Burgundy"),
                ("Female", "cornrows", "tee_313_night_shift", "After Hours Black", "jorts_detroit_relaxed", "Faded Lake Blue"),
            };
            int cols = looks.Length / 2;
            var sheet = new PreviewSheet(cam, outPath, cols, looks.Length, 520, 760);
            for (int i = 0; i < looks.Length; i++)
            {
                var (body, hair, top, topColor, bottom, bottomColor) = looks[i];
                var r = Dressed(body, hair, 0.60f + 0.06f * (i % 4),
                    (top, topColor), (bottom, bottomColor), ("sneakers_lowtop_leather", "Triple White"));
                if (top == "shirt_louie_resort")
                    r.outfit.Add(new OutfitSetting { id = "eyewear_bluffs_sunburst", colorway = "Ivory Horn" });
                var view = new Vector3(i % 2 == 0 ? 0.48f : -0.38f, 0.08f, 3.95f);
                if (checkFit)
                {
                    r.shapes.Add(new ShapeValue { name = i < cols ? "BodyHeavy" : "BodyEmaciated", value = 1f });
                    bool rear = i % 2 == 0 || (top == "tee_al_sham_crop" && i >= cols);
                    view = Quaternion.Euler(0f, rear ? 152f : -53f, 0f) * view;
                }
                var go = Spawn(scene, r, lib, 270f);
                sheet.Add(new Vector3(270f, 0.93f * go.transform.localScale.y, 0f),
                          view, 29.5f);
                UnityEngine.Object.DestroyImmediate(go);
            }
            sheet.Save();
        }

        /// <summary>Full-body spring/summer satire-brand streetwear showcase (unity_streetwear_spring.png):
        /// A Bathing Chimp (fake BAPE), Subprime (fake Supreme), Adios (fake Adidas) &amp; Sike (fake Nike) on Male + Female.
        /// Men wear full-length summer/spring pants and below-knee baggy shorts (no short-shorts).</summary>
        public static void SpringStreetwear(Scene scene, Camera cam, HairLibrary lib, string outPath)
        {
            var looks = new[]
            {
                // 1) Male — A Bathing Chimp: Jungle 1st Camo Zip Hoodie over Big Head Tee + Jungle Camo Sweatpants + Bone Sike Slides!
                Dressed("Male", "waves_360", 0.74f,
                    ("hoodie_chimp_camo_zip", "Jungle 1st Camo"), ("tee_chimp_head", "Crisp White / 1st Camo"),
                    ("pants_chimp_camo", "Jungle 1st Camo"), ("slides_sike_foam", "Bone Foam"),
                    ("chain_cuban_diamond_pendant", "18K Yellow Gold")),
                // 2) Female — A Bathing Chimp: Pink Camo Zip Hoodie over Pink Camo Big Head Tee + Below-Knee Pink Camo Shorts + White AF1s!
                Dressed("Female", "knotless_braids", 0.64f,
                    ("hoodie_chimp_camo_zip", "Pink Camo"), ("tee_chimp_head", "Crisp White / Pink Camo"),
                    ("shorts_chimp_camo", "Pink Camo"), ("sneakers_lowtop_leather", "Triple White"),
                    ("earrings_gold_hoops", "18K Yellow Gold")),
                // 3) Male — Subprime: Crisp White Mortgage Stamp Tee + Khaki Tan Baggy Skate Pants + Jet Black 5-Panel Camp Cap + White AF1s!
                Dressed("Male", "buzz_fade", 0.76f,
                    ("tee_subprime_bogo", "Crisp White / Red Stamp"), ("pants_subprime_skate", "Khaki Tan"),
                    ("cap_subprime_camp", "Jet Black"), ("sneakers_lowtop_leather", "Triple White")),
                // 4) Female — Subprime: Ash Gray Spring Stamp Hoodie + Washed Black Baggy Skate Pants + Khaki Tan Camp Cap + White AF1s!
                Dressed("Female", "ponytail_sleek", 0.66f,
                    ("hoodie_subprime_box", "Ash Gray / Red Stamp"), ("pants_subprime_skate", "Washed Black"),
                    ("cap_subprime_camp", "Khaki Tan"), ("sneakers_lowtop_leather", "Triple White")),
                // 5) Male — Adios: Club Burgundy Athletic Track Jacket over Chalk White Soccer Jersey + Club Burgundy Track Pants + White AF1s!
                Dressed("Male", "twists", 0.78f,
                    ("jacket_adios_track", "Club Burgundy"), ("jersey_adios_soccer", "Chalk White"),
                    ("pants_adios_track", "Club Burgundy"), ("sneakers_lowtop_leather", "Triple White")),
                // 6) Female — Adios: Royal Pitch Retro Soccer Jersey + Ink Blue Track Pants + Triple Black Sike Slides!
                Dressed("Female", "afro_puff", 0.68f,
                    ("jersey_adios_soccer", "Royal Pitch"), ("pants_adios_track", "Ink Blue"),
                    ("slides_sike_foam", "Triple Black"), ("earrings_gold_hoops", "18K Yellow Gold")),
                // 7) Male — Sike: Blacktop Chevron Tech Windbreaker over Crisp White Sike Tee + Blacktop Ripstop Tech Windpants + Eastside Teal Slides!
                Dressed("Male", "freeform_locs", 0.80f,
                    ("jacket_sike_windbreaker", "Blacktop"), ("tee_sike_dri", "Crisp White"),
                    ("pants_sike_nylon", "Blacktop"), ("slides_sike_foam", "Eastside Teal")),
                // 8) Male — Summer Below-Knee Fit: Jet Black Big Head Tee + Below-Knee Night Camo Baggy Shorts + Cactus Sage Sike Slides!
                Dressed("Male", "short_crop", 0.72f,
                    ("tee_chimp_head", "Jet Black / 1st Camo"), ("shorts_chimp_camo", "Night Camo"),
                    ("slides_sike_foam", "Cactus Sage"), ("cap_subprime_camp", "Olive Drab")),
            };
            var sheet = new PreviewSheet(cam, outPath, 4, looks.Length, 520, 760);
            for (int i = 0; i < looks.Length; i++)
            {
                var go = Spawn(scene, looks[i], lib, 270f);
                var yMid = 0.92f * go.transform.localScale.y;
                var view = new Vector3(i % 2 == 0 ? 0.45f : -0.42f, 0.06f, 3.85f);
                sheet.Add(new Vector3(270f, yMid, 0f), view, 28f);
                UnityEngine.Object.DestroyImmediate(go);
            }
            sheet.Save();
        }

        /// <summary>Close-up macro QA of redesigned legally-safe brand prints, tailored drafted shoulders, new pants &amp; sculpted foam slides (3x2).</summary>
        public static void SpringStreetwearMacro(Scene scene, Camera cam, HairLibrary lib, string outPath)
        {
            var shots = new (CharacterRecipe recipe, HumanBodyBones bone, Vector3 aim, Vector3 from, float fov)[]
            {
                // 1) A Bathing Chimp: Drafted Jungle 1st Camo Zip Hoodie over Drafted Big Head Tee!
                (Dressed("Male", "waves_360", 0.74f,
                    ("hoodie_chimp_camo_zip", "Jungle 1st Camo"), ("tee_chimp_head", "Crisp White / 1st Camo"),
                    ("pants_chimp_camo", "Jungle 1st Camo")),
                    HumanBodyBones.Chest, new Vector3(0f, 0.04f, 0.04f), new Vector3(0.24f, 0.04f, 0.96f), 28f),
                // 2) Subprime: Drafted Crisp White Mortgage Stamp Tee (clean tailored shoulders!) + 5-Panel Camp Cap!
                (Dressed("Male", "buzz_fade", 0.76f,
                    ("tee_subprime_bogo", "Crisp White / Red Stamp"), ("pants_subprime_skate", "Khaki Tan"),
                    ("cap_subprime_camp", "Jet Black")),
                    HumanBodyBones.UpperChest, new Vector3(0f, 0.14f, 0.04f), new Vector3(0.20f, 0.05f, 0.96f), 28f),
                // 3) Subprime: Drafted Ash Gray Spring Stamp Hoodie (tailored shoulders, short cords above stamp!)
                (Dressed("Female", "ponytail_sleek", 0.66f,
                    ("hoodie_subprime_box", "Ash Gray / Red Stamp"), ("pants_subprime_skate", "Washed Black"),
                    ("cap_subprime_camp", "Khaki Tan")),
                    HumanBodyBones.Chest, new Vector3(0f, 0.06f, 0.04f), new Vector3(-0.22f, 0.04f, 0.96f), 28f),
                // 4) Adios: Drafted Club Burgundy Track Jacket (new 4-chevron shield crest + retro single racing panel!)
                (Dressed("Male", "twists", 0.78f,
                    ("jacket_adios_track", "Club Burgundy"), ("jersey_adios_soccer", "Chalk White"),
                    ("pants_adios_track", "Club Burgundy")),
                    HumanBodyBones.Chest, new Vector3(0.02f, 0.05f, 0.03f), new Vector3(0.45f, 0.06f, 0.96f), 28f),
                // 5) Sike: Drafted Blacktop Chevron Tech Windbreaker + redesigned wing-bolt Sike crest over Sike Tee!
                (Dressed("Male", "buzz_fade", 0.80f,
                    ("jacket_sike_windbreaker", "Blacktop"), ("tee_sike_dri", "Crisp White"),
                    ("pants_sike_nylon", "Blacktop")),
                    HumanBodyBones.Chest, new Vector3(0f, 0.05f, 0.04f), new Vector3(0.24f, 0.05f, 0.98f), 28f),
                // 6) Sike Cloud Foam Slides close-up with redesigned Sike wing-bolt emblem + bare toes!
                (Dressed("Male", "waves_360", 0.74f,
                    ("tee_sike_dri", "Crisp White"), ("pants_sike_nylon", "Blacktop"),
                    ("slides_sike_foam", "Bone Foam")),
                    HumanBodyBones.LeftFoot, new Vector3(-0.07f, 0.02f, 0.04f), new Vector3(0.18f, 0.28f, 0.62f), 26f),
            };
            var sheet = new PreviewSheet(cam, outPath, 3, shots.Length, 520, 520);
            foreach (var s in shots)
            {
                var go = Spawn(scene, s.recipe, lib, 300f);
                sheet.Add(Bone(go, s.bone) + s.aim, s.from, s.fov);
                UnityEngine.Object.DestroyImmediate(go);
            }
            sheet.Save();
        }

        /// <summary>Close-up AAA fabric, layering, 3D pockets, footwear &amp; Detroit accessory macro crops (3x3).</summary>
        public static void ClothingMacro(Scene scene, Camera cam, HairLibrary lib, string outPath)
        {
            var shots = new (CharacterRecipe recipe, HumanBodyBones bone, Vector3 aim, Vector3 from, float fov)[]
            {
                // 1) YN Black Hoodie: double-layer structured hood, gold Cuban chain, kangaroo pocket, elbow folds, ribbed cuffs/hem
                (Dressed("Male", "waves_360", 0.74f,
                    ("hoodie_heavyweight_oversized", "Jet Black"), ("cargo_jeans_stacked", "Charcoal Wash"),
                    ("sneakers_lowtop_leather", "Triple White"), ("jewelry_chain_hoops_grillz", "18K Yellow Gold")),
                    HumanBodyBones.Chest, new Vector3(0f, 0.02f, 0.04f), new Vector3(0.36f, 0.05f, 1.08f), 28f),
                // 2) Open Duck-Canvas Work Jacket + Corduroy Collar layered over Jet Black Hoodie + Gold Chain
                (Dressed("Male", "freeform_locs", 0.80f,
                    ("work_jacket_duck_canvas", "Carhartt Wheat"), ("hoodie_heavyweight_oversized", "Jet Black"),
                    ("cargo_jeans_stacked", "Washed Black"), ("boots_wheat_work", "Wheat Nubuck"),
                    ("jewelry_chain_hoops_grillz", "18K Yellow Gold")),
                    HumanBodyBones.Chest, new Vector3(0f, 0.06f, 0.04f), new Vector3(0.32f, 0.06f, 1.00f), 27f),
                // 3) Open Denim Chore Jacket + Wide Flap Pockets layered over Cream Hoodie + Detroit Buffs Glasses!
                (Dressed("Male", "twists", 0.78f,
                    ("work_jacket_denim", "Washed Black"), ("hoodie_heavyweight_oversized", "Cream"),
                    ("cargo_pants_baggy_utility", "Tactical Black"), ("eyewear_cartelier_bluffs", "White Horn / Gold")),
                    HumanBodyBones.UpperChest, new Vector3(0f, 0.14f, 0.03f), new Vector3(0.28f, 0.05f, 0.92f), 28f),
                // 4) Open Lavender Cropped Puffer layered cleanly over White Ribbed Crop Tank + Gold Hoops/Chain (Kiara!)
                (Dressed("Female", "knotless_braids", 0.62f,
                    ("puffer_cropped_lavender", "Lavender"), ("tank_crop_ribbed", "White"),
                    ("cargo_pants_baggy_utility", "Concrete Gray"), ("jewelry_chain_hoops_grillz", "18K Yellow Gold")),
                    HumanBodyBones.Chest, new Vector3(0f, 0.04f, 0.03f), new Vector3(0.32f, 0.05f, 1.00f), 28f),
                // 5) Open Obsidian Fur-Hood Winter Puffer + Lush Coyote Fur Ruff layered over Grey Hoodie (Nia!)
                (Dressed("Female", "ponytail_sleek", 0.66f,
                    ("puffer_long_fur_hood", "Obsidian Black"), ("hoodie_heavyweight_oversized", "Heather Gray"),
                    ("sweatpants_heavy_fleece", "Heather Gray"), ("jewelry_chain_hoops_grillz", "18K Yellow Gold")),
                    HumanBodyBones.UpperChest, new Vector3(0f, 0.06f, 0.03f), new Vector3(-0.34f, 0.06f, 0.98f), 28f),
                // 6) Baggy Utility Cargos: Chunky 3D Bellows Pockets + Overhanging Flaps + Buckle Straps + Calf Mini Pocket!
                (Dressed("Male", "waves_360", 0.74f,
                    ("hoodie_heavyweight_oversized", "Jet Black"), ("cargo_pants_baggy_utility", "Concrete Gray"),
                    ("sneakers_lowtop_leather", "Triple White")),
                    HumanBodyBones.LeftUpperLeg, new Vector3(-0.07f, -0.22f, 0.02f), new Vector3(0.46f, 0.04f, 1.15f), 29f),
                // 7) Stacked Cargo Denim + Crisp Chunky Triple-White AF1 Low-Tops (Midsole, Toe-Cap, Laces, Dubrae, Stacks!)
                (Dressed("Male", "waves_360", 0.74f,
                    ("hoodie_heavyweight_oversized", "Jet Black"), ("cargo_jeans_stacked", "Charcoal Wash"),
                    ("sneakers_lowtop_leather", "Triple White")),
                    HumanBodyBones.LeftFoot, new Vector3(-0.04f, 0.14f, 0.05f), new Vector3(0.32f, 0.12f, 0.82f), 26f),
                // 8) Wheat 6-Inch Nubuck Work Boots (Lug Sole, Padded Collar, Gold Hex Eyelets, Laces) + Baggy Cargo Break!
                (Dressed("Male", "waves_360", 0.74f,
                    ("work_jacket_duck_canvas", "Carhartt Wheat"), ("cargo_pants_baggy_utility", "Tactical Black"),
                    ("boots_wheat_work", "Wheat Nubuck")),
                    HumanBodyBones.LeftFoot, new Vector3(-0.04f, 0.10f, 0.06f), new Vector3(0.28f, 0.13f, 0.76f), 25f),
                // 9) Baggy Heavyweight Heather Gray Fleece Sweatpants (Drawstrings + Pooling Cuffs) + Silky Burgundy Durag!
                (Dressed("Male", "waves_360", 0.76f,
                    ("tee_heavyweight_crew", "Crisp White"), ("sweatpants_heavy_fleece", "Heather Gray"),
                    ("sneakers_lowtop_leather", "Triple White"), ("durag_silky", "Burgundy")),
                    HumanBodyBones.LeftUpperLeg, new Vector3(-0.07f, -0.24f, 0.02f), new Vector3(0.42f, 0.05f, 1.25f), 30f),
            };
            var sheet = new PreviewSheet(cam, outPath, 3, shots.Length, 520, 520);
            foreach (var s in shots)
            {
                var go = Spawn(scene, s.recipe, lib, 300f);
                sheet.Add(Bone(go, s.bone) + s.aim, s.from, s.fov);
                UnityEngine.Object.DestroyImmediate(go);
            }
            sheet.Save();
        }

        /// <summary>Jewelry, glasses and hats up close (unity_accessories.png): the Cuban chain on bare skin and lifted over a tee, a hoodie
        /// and a jersey (NecklaceFit), the women's chain with hoops, studs, the watch (and hidden under a hoodie cuff), a fitted cap, a durag
        /// and a wave cap over long hair (cut at the rim: HatHairClip), glasses with twists.</summary>
        public static void Accessories(Scene scene, Camera cam, HairLibrary lib, string outPath, bool handsOnly = false, bool hatsOnly = false,
            bool extrasOnly = false)
        {
            const string Cuban = "chain_cuban_diamond_pendant", Kit = "jewelry_chain_hoops_grillz";
            var chest = (HumanBodyBones.UpperChest, new Vector3(0f, -0.01f, 0.07f), new Vector3(0.16f, 0.03f, 0.85f), 26f);
            var earL = (HumanBodyBones.Head, new Vector3(-0.07f, 0.0f, 0.01f), new Vector3(-0.42f, 0.03f, 0.18f), 17f);
            var face34 = (HumanBodyBones.Head, new Vector3(0f, 0.0f, 0.03f), new Vector3(-0.36f, 0.03f, 0.55f), 24f);
            var wrist = (HumanBodyBones.LeftHand, new Vector3(0.0f, 0.04f, 0.0f), new Vector3(-0.42f, 0.06f, 0.22f), 15f);
            var back34 = (HumanBodyBones.Head, new Vector3(0f, -0.04f, -0.02f), new Vector3(-0.55f, 0.12f, -0.62f), 30f);
            var front34 = (HumanBodyBones.Head, new Vector3(0f, 0.0f, 0.02f), new Vector3(0.34f, 0.04f, 0.58f), 24f);
            var temple = (HumanBodyBones.Head, new Vector3(0.055f, 0.066f, 0.025f), new Vector3(0.50f, 0.045f, 0.15f), 24f);
            var collar = (HumanBodyBones.UpperChest, new Vector3(0f, 0.012f, 0.07f), new Vector3(0.46f, 0.12f, 0.62f), 23f);
            // the hands hang beside the thighs, backs outward: seen from outside and a little in front
            var handR = (HumanBodyBones.RightHand, new Vector3(0.0f, -0.055f, 0.01f), new Vector3(0.55f, 0.10f, 0.30f), 16f);
            var handL = (HumanBodyBones.LeftHand, new Vector3(0.0f, -0.035f, 0.01f), new Vector3(-0.55f, 0.10f, 0.30f), 19f);
            var ringMacro = (HumanBodyBones.RightHand, new Vector3(0.006f, -0.098f, 0.022f), new Vector3(0.50f, 0.16f, 0.40f), 9f);   // finger bones are not in the preview's bone lookup
            var shots = new (CharacterRecipe recipe, (HumanBodyBones bone, Vector3 aim, Vector3 from, float fov) view)[]
            {
                (Dressed("Male", "waves_360", 0.74f, ("shorts_sike_court", "Royal"), (Cuban, "18K Yellow Gold")), chest),
                (Dressed("Male", "waves_360", 0.74f, ("tee_heavyweight_crew", "Crisp White"), ("cargo_jeans_stacked", "Charcoal Wash"), (Cuban, "18K Yellow Gold")), chest),
                (Dressed("Male", "freeform_locs", 0.80f, ("hoodie_heavyweight_oversized", "Jet Black"), ("cargo_jeans_stacked", "Charcoal Wash"), (Cuban, "White Gold")), chest),
                (Dressed("Male", "waves_360", 0.70f, ("jersey_detroit_vs_nobody", "Belle Isle Navy"), ("shorts_adios_track", "Club Burgundy"), (Kit, "18K Yellow Gold")), chest),
                (Dressed("Female", "knotless_braids", 0.62f, ("tank_crop_ribbed", "White"), ("cargo_pants_baggy_utility", "Concrete Gray"), (Cuban, "18K Yellow Gold"), ("earrings_gold_hoops", "18K Yellow Gold")), chest),
                (Dressed("Female", "afro_puff", 0.66f, ("tee_greedy_block_party", "Bone"), ("shorts_sike_court", "Blacktop"), (Cuban, "Rose Gold"), ("earrings_gold_hoops", "18K Yellow Gold")), face34),
                (Dressed("Male", "waves_360", 0.74f, ("tee_heavyweight_crew", "Washed Black"), ("earrings_diamond_studs", "White Gold"), (Kit, "18K Yellow Gold")), earL),
                (Dressed("Female", "ponytail_sleek", 0.66f, ("tank_crop_ribbed", "Black"), ("earrings_diamond_studs", "White Gold")), earL),
                (Dressed("Male", "buzz_fade", 0.74f, ("tee_greedy_block_party", "Bone"), ("shorts_sike_court", "Blacktop"), ("watch_iced_presidential", "18K Yellow Gold")), wrist),
                (Dressed("Male", "buzz_fade", 0.74f, ("hoodie_heavyweight_oversized", "Heather Gray"), ("cargo_jeans_stacked", "Charcoal Wash"), ("watch_iced_presidential", "18K Yellow Gold")), wrist),
                (Dressed("Female", "knotless_braids", 0.62f, ("tank_crop_ribbed", "White"), ("shorts_sike_court", "Blacktop"), ("watch_iced_presidential", "Rose Gold")), wrist),
                (Dressed("Male", "freeform_locs", 0.80f, ("tee_heavyweight_crew", "Crisp White"), ("cap_fitted_313", "Detroit Black"), (Cuban, "18K Yellow Gold")), back34),
                (Dressed("Female", "knotless_braids", 0.62f, ("tank_crop_ribbed", "Black"), ("durag_silky", "Burgundy"), ("earrings_gold_hoops", "18K Yellow Gold")), back34),
                (Dressed("Male", "twists", 0.78f, ("tee_heavyweight_crew", "Cement Gray"), ("wave_cap_compression", "Black"), ("earrings_diamond_studs", "White Gold")), front34),
                (Dressed("Male", "freeform_locs", 0.80f, ("tee_heavyweight_crew", "Washed Black"), ("eyewear_cartelier_bluffs", "White Horn / Gold"), ("earrings_diamond_studs", "White Gold")), front34),
                (Dressed("Female", "knotless_braids", 0.62f, ("tank_crop_ribbed", "White"), ("eyewear_bluffs_sunburst", "Butterscotch Horn"), ("earrings_gold_hoops", "18K Yellow Gold")), front34),
                (Dressed("Male", "afro", 0.78f, ("tee_heavyweight_crew", "Crisp White"), ("eyewear_cartelier_bluffs", "White Horn / Gold")), front34),
                (Dressed("Male", "twists", 0.76f, ("tee_heavyweight_crew", "Cement Gray"), ("eyewear_bluffs_sunburst", "Butterscotch Horn")), front34),
                (Dressed("Male", "freeform_locs", 0.80f, ("tee_heavyweight_crew", "Washed Black"), ("cap_fitted_313", "Detroit Black"), ("eyewear_cartelier_bluffs", "White Horn / Gold")), front34),
                (Dressed("Female", "box_braids", 0.64f, ("tank_crop_ribbed", "Black"), ("cap_fitted_313", "Tigers Navy"), ("earrings_gold_hoops", "18K Yellow Gold")), face34),
                (Dressed("Male", "waves", 0.78f, ("eyewear_cartelier_bluffs", "White Horn / Gold")), temple),
                (Dressed("Female", "buzz", 0.66f, ("eyewear_bluffs_sunburst", "Butterscotch Horn")), temple),
                (Dressed("Male", "waves", 0.74f, ("tee_heavyweight_crew", "Crisp White"), (Cuban, "18K Yellow Gold")), collar),
                (Dressed("Female", "buzz", 0.66f, ("tee_heavyweight_crew", "Crisp White"), (Kit, "18K Yellow Gold")), collar),
                // hands (2026-11-27): rings on both hands, the watch next to them, gloves, a ring close-up
                (Dressed("Male", "buzz_fade", 0.74f, ("tee_heavyweight_crew", "Washed Black"), ("rings_iced_stack", "18K Yellow Gold")), handR),
                (Dressed("Male", "buzz_fade", 0.74f, ("tee_heavyweight_crew", "Washed Black"), ("rings_iced_stack", "18K Yellow Gold"), ("watch_iced_presidential", "18K Yellow Gold")), handL),
                (Dressed("Female", "knotless_braids", 0.62f, ("tank_crop_ribbed", "White"), ("ring_iced_cluster", "White Gold / Ice")), handR),
                (Dressed("Female", "knotless_braids", 0.62f, ("tank_crop_ribbed", "White"), ("ring_eternity_band", "Rose Gold"), ("watch_iced_presidential", "Rose Gold")), handL),
                (Dressed("Male", "buzz_fade", 0.74f, ("hoodie_heavyweight_oversized", "Jet Black"), ("gloves_leather_driving", "Black")), handR),
                (Dressed("Male", "buzz_fade", 0.74f, ("tee_heavyweight_crew", "Crisp White"), ("gloves_leather_driving", "Cognac"), ("watch_iced_presidential", "18K Yellow Gold")), handL),
                (Dressed("Female", "knotless_braids", 0.62f, ("tank_crop_ribbed", "Black"), ("gloves_leather_driving", "Oxblood")), handR),
                (Dressed("Male", "buzz_fade", 0.74f, ("tee_heavyweight_crew", "Washed Black"), ("rings_iced_stack", "White Gold / Ice")), ringMacro),
            };
            // "-previews hands": only the last two rows (rings, gloves, the watch by them): a quick check, 8 shots instead of 32
            if (handsOnly) shots = shots.Skip(shots.Length - 8).ToArray();
            // "-previews hats": every cap, the durag and the wave cap framed whole (crown, bill, back), both bodies
            // "-previews extras": the pieces added 2026-11-27 afternoon (bracelet, huggies, round wire frames, cuffed beanie)
            if (extrasOnly)
            {
                var wristR = (HumanBodyBones.RightHand, new Vector3(0.0f, 0.04f, 0.0f), new Vector3(0.42f, 0.06f, 0.22f), 15f);
                var ear = (HumanBodyBones.Head, new Vector3(-0.07f, 0.0f, 0.01f), new Vector3(-0.42f, 0.03f, 0.18f), 17f);
                var head34 = (HumanBodyBones.Head, new Vector3(0f, 0.03f, 0.02f), new Vector3(0.40f, 0.08f, 0.55f), 28f);
                shots = new (CharacterRecipe recipe, (HumanBodyBones bone, Vector3 aim, Vector3 from, float fov) view)[]
                {
                    (Dressed("Male", "buzz_fade", 0.74f, ("tee_heavyweight_crew", "Washed Black"), ("bracelet_cuban_iced", "18K Yellow Gold")), wristR),
                    (Dressed("Female", "knotless_braids", 0.62f, ("tank_crop_ribbed", "White"), ("bracelet_cuban_iced", "White Gold / Ice")), wristR),
                    (Dressed("Male", "waves_360", 0.74f, ("tee_heavyweight_crew", "Washed Black"), ("earrings_iced_huggies", "18K Yellow Gold")), ear),
                    (Dressed("Female", "ponytail_sleek", 0.66f, ("tank_crop_ribbed", "Black"), ("earrings_iced_huggies", "White Gold / Ice")), ear),
                    (Dressed("Male", "waves", 0.76f, ("tee_heavyweight_crew", "Crisp White"), ("eyewear_round_gold", "Gold / Smoke")), head34),
                    (Dressed("Female", "freeform_locs", 0.62f, ("tank_crop_ribbed", "Black"), ("eyewear_round_gold", "Gold / Smoke")), head34),
                    (Dressed("Male", "waves_360", 0.74f, ("hoodie_heavyweight_oversized", "Jet Black"), ("beanie_knit_cuffed", "Black")), head34),
                    (Dressed("Female", "box_braids", 0.64f, ("tank_crop_ribbed", "Black"), ("beanie_knit_cuffed", "Duck Brown")), head34),
                };
            }
            if (hatsOnly)
            {
                var cap34 = (HumanBodyBones.Head, new Vector3(0f, 0.045f, 0.02f), new Vector3(0.40f, 0.10f, 0.55f), 30f);
                var capSide = (HumanBodyBones.Head, new Vector3(0f, 0.045f, 0.0f), new Vector3(0.70f, 0.08f, 0.05f), 30f);
                var capBack = (HumanBodyBones.Head, new Vector3(0f, 0.035f, -0.01f), new Vector3(-0.35f, 0.12f, -0.62f), 32f);
                shots = new (CharacterRecipe recipe, (HumanBodyBones bone, Vector3 aim, Vector3 from, float fov) view)[]
                {
                    (Dressed("Male", "buzz_fade", 0.74f, ("tee_heavyweight_crew", "Crisp White"), ("cap_fitted_313", "Detroit Black")), cap34),
                    (Dressed("Male", "buzz_fade", 0.74f, ("tee_heavyweight_crew", "Crisp White"), ("cap_fitted_313", "Detroit Black")), capSide),
                    (Dressed("Male", "waves", 0.74f, ("tee_heavyweight_crew", "Cement Gray"), ("cap_subprime_camp", "Khaki Tan")), cap34),
                    (Dressed("Male", "waves", 0.74f, ("tee_heavyweight_crew", "Cement Gray"), ("cap_subprime_camp", "Khaki Tan")), capBack),
                    (Dressed("Female", "box_braids", 0.64f, ("tank_crop_ribbed", "Black"), ("cap_fitted_313", "Tigers Navy")), cap34),
                    (Dressed("Male", "waves_360", 0.74f, ("tee_heavyweight_crew", "Washed Black"), ("durag_silky", "Burgundy")), capSide),
                    (Dressed("Female", "knotless_braids", 0.62f, ("tank_crop_ribbed", "Black"), ("durag_silky", "Burgundy")), capBack),
                    (Dressed("Male", "twists", 0.78f, ("tee_heavyweight_crew", "Cement Gray"), ("wave_cap_compression", "Black")), cap34),
                };
            }
            var sheet = new PreviewSheet(cam, outPath, 4, shots.Length, 520, 520);
            foreach (var (recipe, view) in shots)
            {
                var go = Spawn(scene, recipe, lib, 300f);
                sheet.Add(Bone(go, view.bone) + view.aim, view.from, view.fov);
                UnityEngine.Object.DestroyImmediate(go);
            }
            sheet.Save();
        }

        /// <summary>"-previews sneakers": the seven parody sneakers (tools/blender_scripts/sneakers.py) on both bodies in court
        /// shorts, the left shoe from a low outer 3/4 (the angle of the user's AF1 photo) and from the outer side; one row per
        /// style, a colorway with its accents (CharacterOutfit.Tint).</summary>
        public static void Sneakers(Scene scene, Camera cam, HairLibrary lib, string outPath)
        {
            // the left shoe: the foot bone is the ankle joint, the shoe's middle ~6 cm in front of it and ~5 cm lower;
            // characters face +Z, so the left foot's outer side is -X
            var aim = new Vector3(0f, -0.05f, 0.06f);
            var ref34 = (aim, new Vector3(-0.44f, 0.05f, 0.30f), 27f);
            var side = (aim, new Vector3(-0.58f, 0.03f, -0.02f), 25f);
            var styles = new (string id, string way)[]
            {
                ("sneakers_sike_af_one", "Triple White"), ("sneakers_sike_jumpin_high", "Hare"),
                ("sneakers_adios_shelltoe", "Core White / Black"), ("sneakers_balencinah_triple", "Concrete Beige"),
                ("sneakers_newbounce_990", "Grey Day"), ("sneakers_diesel_dunk_attack", "Orlando"),
                ("sneakers_loubootin_spikes", "Black / Silver Spikes"),
            };
            var sheet = new PreviewSheet(cam, outPath, 4, styles.Length * 4, 480, 480);
            foreach (var (id, way) in styles)
                foreach (var (body, shorts) in new[] { ("Male", "Royal"), ("Female", "Blacktop") })
                {
                    var go = Spawn(scene, Dressed(body, "buzz_fade", body == "Male" ? 0.74f : 0.62f, ("shorts_sike_court", shorts), (id, way)),
                        lib, 300f);
                    var foot = Bone(go, HumanBodyBones.LeftFoot);
                    sheet.Add(foot + ref34.aim, ref34.Item2, ref34.Item3);
                    sheet.Add(foot + side.aim, side.Item2, side.Item3);
                    UnityEngine.Object.DestroyImmediate(go);
                }
            sheet.Save();
        }
    }
}
