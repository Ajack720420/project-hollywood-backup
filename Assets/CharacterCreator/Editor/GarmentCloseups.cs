using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SlopCreator.CharacterCreator;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SlopCreator.Characters.Editor
{
    /// <summary>
    /// Close-ups of garment trouble spots in the creator's relaxed pose (work/previews/garment_closeups.png): crew tee collars from the
    /// face shots, the hoodie cuff, long locs over a white tee from behind, the afro puff. Also logs, per character, how far the face bones
    /// (Jaw, Neck, Head) sit from their bind rotation and the HairClothPush weight (work/reports/garment_closeups.txt).
    /// Batch: Unity.exe -batchmode -projectPath UnityProject -executeMethod SlopCreator.Characters.Editor.GarmentCloseups.Batch
    /// </summary>
    public static class GarmentCloseups
    {
        public static void Batch()
        {
            int code = 0;
            try
            {
                using (new CharacterPipeline.PortraitShadows(12f)) Run();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                code = 1;
            }
            EditorApplication.Exit(code);
        }

        static CharacterRecipe Dressed(string body, string hair, float tone, params (string id, string way)[] pieces)
        {
            var r = CharacterCreatorController.DefaultRecipe(body);
            r.skinTone = tone;
            r.hair.style = hair;
            CreatorCatalog.ApplyPaintedDefaults(r.hair, hair);
            r.outfit = pieces.Select(p => new OutfitSetting { id = p.id, colorway = p.way }).ToList();
            return r;
        }

        static void Run()
        {
            ShaderUtil.allowAsyncCompilation = false;
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var lib = AssetDatabase.LoadAssetAtPath<HairLibrary>(CharacterImportPostprocessor.Root + "HairLibrary.asset");
            var rig = CharacterPipeline.SetupStudio(scene);
            var cam = CharacterPipeline.MakeCamera();
            CharacterPipeline.ApplyLightingPreset(rig, cam, "studio");
            var work = Path.GetFullPath(Path.Combine(Application.dataPath, "../.."));
            cam.transform.position = new Vector3(0, 1.0f, 6f);
            cam.transform.LookAt(new Vector3(0, 0.95f, 0));
            CharacterPipeline.Snap(cam, 64, 64, Path.Combine(work, "work/previews/_warmup.png"));

            var face34 = (HumanBodyBones.Head, new Vector3(0f, 0.0f, 0.02f), new Vector3(0.34f, 0.04f, 0.58f), 24f);
            var collar = (HumanBodyBones.Neck, new Vector3(0f, -0.05f, 0.04f), new Vector3(0.22f, 0.10f, 0.42f), 22f);
            var collarL = (HumanBodyBones.Neck, new Vector3(0f, -0.05f, 0.04f), new Vector3(-0.30f, 0.12f, 0.40f), 22f);
            var wrist = (HumanBodyBones.LeftHand, new Vector3(0.0f, 0.04f, 0.0f), new Vector3(-0.42f, 0.06f, 0.22f), 15f);
            var forearm = (HumanBodyBones.LeftLowerArm, new Vector3(0.0f, -0.08f, 0.0f), new Vector3(-0.55f, 0.08f, 0.35f), 26f);
            var back34 = (HumanBodyBones.Head, new Vector3(0f, -0.04f, -0.02f), new Vector3(-0.55f, 0.12f, -0.62f), 30f);
            var backFull = (HumanBodyBones.Chest, new Vector3(0f, 0.05f, -0.02f), new Vector3(0.15f, 0.15f, -1.4f), 30f);
            var headWide = (HumanBodyBones.Head, new Vector3(0f, 0.06f, 0f), new Vector3(-0.55f, 0.12f, 0.85f), 30f);
            var cells = new (string label, CharacterRecipe r, (HumanBodyBones bone, Vector3 aim, Vector3 from, float fov)[] views)[]
            {
                ("crew grey", Dressed("Male", "twists", 0.78f, ("tee_heavyweight_crew", "Cement Gray")), new[] { face34, collar, collarL }),
                ("crew white", Dressed("Male", "afro", 0.78f, ("tee_heavyweight_crew", "Crisp White")), new[] { face34, collar }),
                ("drafted tee", Dressed("Male", "buzz_fade", 0.74f, ("tee_subprime_bogo", "")), new[] { collar }),
                ("hoodie cuff", Dressed("Male", "buzz_fade", 0.74f, ("hoodie_heavyweight_oversized", "Heather Gray"),
                    ("cargo_jeans_stacked", "Charcoal Wash")), new[] { wrist, forearm }),
                ("drafted hoodie cuff", Dressed("Male", "buzz_fade", 0.74f, ("hoodie_subprime_box", "")), new[] { wrist }),
                ("locs white tee cap", Dressed("Male", "freeform_locs", 0.80f, ("tee_heavyweight_crew", "Crisp White"),
                    ("cap_fitted_313", "Detroit Black")), new[] { back34, backFull }),
                ("locs white tee", Dressed("Male", "freeform_locs", 0.80f, ("tee_heavyweight_crew", "Crisp White")), new[] { backFull, back34 }),
                ("locs white tee push 2.0", Dressed("Male", "freeform_locs", 0.80f, ("tee_heavyweight_crew", "Crisp White")), new[] { backFull, back34 }),
                ("locs white tee push 2.6", Dressed("Male", "freeform_locs", 0.80f, ("tee_heavyweight_crew", "Crisp White")), new[] { backFull, back34 }),
                ("locs hoodie", Dressed("Male", "freeform_locs", 0.80f, ("hoodie_heavyweight_oversized", "Heather Gray")), new[] { backFull }),
                ("locs bare", Dressed("Male", "freeform_locs", 0.80f), new[] { backFull }),
                ("afro puff", Dressed("Female", "afro_puff", 0.66f, ("tee_greedy_block_party", "Bone")), new[] { face34, headWide }),
            };
            int count = cells.Sum(c => c.views.Length);
            var sheet = new PreviewSheet(cam, Path.Combine(work, "work/previews/garment_closeups.png"), 5, count, 400, 400);
            var sb = new StringBuilder();
            sb.AppendLine($"Garment close-ups {DateTime.Now:yyyy-MM-dd HH:mm} (cells left to right, top to bottom)");
            foreach (var (label, r, views) in cells)
            {
                var go = PreviewSheet.Spawn(scene, r, lib, 0f);
                try
                {
                    int at = label.IndexOf(" push ", StringComparison.Ordinal);
                    if (at >= 0) ForcePush(go, float.Parse(label.Substring(at + 6), System.Globalization.CultureInfo.InvariantCulture));
                    sb.AppendLine($"{label}: {views.Length} cell(s); {BoneOffsets(go)}; HairClothPush {HairPush(go)}; hair parts {Parts(go, "Hair")}; " +
                                  $"{HairInsideTops(go)}; top shapes on: {TopShapes(go)}");
                    foreach (var v in views) sheet.Add(PreviewSheet.Bone(go, v.bone) + v.aim, v.from, v.fov);
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(go);
                }
            }
            sheet.Save();
            File.WriteAllText(Path.Combine(work, "work/reports/garment_closeups.txt"), sb.ToString());
            Debug.Log("[SlopCreator] garment close-ups:\n" + sb);
        }

        static string BoneOffsets(GameObject go)
        {
            var anim = go.GetComponent<Animator>();
            if (anim == null || anim.avatar == null) return "no avatar";
            var rest = anim.avatar.humanDescription.skeleton.ToDictionary(b => b.name, b => b.rotation);
            var parts = new List<string>();
            foreach (var name in new[] { "Jaw", "Neck", "Head", "UpperChest", "LeftShoulder" })
            {
                var t = go.GetComponentsInChildren<Transform>(true).FirstOrDefault(x => x.name == name);
                if (t == null || !rest.TryGetValue(name, out var q)) continue;
                parts.Add($"{name} {Quaternion.Angle(t.localRotation, q):F1} deg off bind");
            }
            return string.Join(", ", parts);
        }

        /// <summary>Set the hair meshes' HairClothPush weight directly (past CharacterBlendshapes' 0..2 clamp, for look-dev).</summary>
        static void ForcePush(GameObject go, float weight)
        {
            foreach (var r in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!r.name.StartsWith("Hair:", StringComparison.Ordinal) || r.sharedMesh == null) continue;
                for (int s = 0; s < r.sharedMesh.blendShapeCount; s++)
                    if (CharacterBlendshapes.CleanName(r.sharedMesh.GetBlendShapeName(s)) == HairClothPush.Shape) r.SetBlendShapeWeight(s, weight * 100f);
            }
        }

        static Vector3[] Baked(SkinnedMeshRenderer r, out int[] tris)
        {
            var m = new Mesh();
            r.BakeMesh(m, true);
            var v = m.vertices;
            tris = m.triangles;
            var w = r.transform.localToWorldMatrix;
            for (int i = 0; i < v.Length; i++) v[i] = w.MultiplyPoint3x4(v[i]);
            UnityEngine.Object.DestroyImmediate(m);
            return v;
        }

        /// <summary>Share of the hair's vertices over the back and shoulders that lie INSIDE a worn top: a ray from the vertex straight
        /// away from the spine (horizontal) meets the top within 8 cm.</summary>
        static string HairInsideTops(GameObject go)
        {
            if (!go.TryGetComponent<CharacterParts>(out var parts)) return "no parts";
            var tops = parts.Get(CharacterOutfit.PartSlot(ClothingSlot.Top)).Where(x => x != null && x.enabled).ToList();
            var hairs = parts.Get("Hair").Where(x => x != null && x.enabled).ToList();
            if (tops.Count == 0 || hairs.Count == 0) return "hair inside top: n/a";
            var anim = go.GetComponent<Animator>();
            float hip = anim.GetBoneTransform(HumanBodyBones.Hips).position.y + 0.05f;
            float sh = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm).position.y + 0.04f;
            var axis = anim.GetBoneTransform(HumanBodyBones.Chest).position;
            var tri = new List<Vector3>();
            foreach (var t in tops)
            {
                var v = Baked(t, out var ix);
                for (int i = 0; i + 2 < ix.Length; i += 3)
                {
                    var a = v[ix[i]];
                    if (a.y < hip - 0.05f || a.y > sh + 0.08f) continue;
                    tri.Add(a);
                    tri.Add(v[ix[i + 1]]);
                    tri.Add(v[ix[i + 2]]);
                }
            }
            int n = 0, inside = 0;
            foreach (var h in hairs)
            {
                var v = Baked(h, out _);
                int step = Mathf.Max(1, v.Length / 6000);
                for (int i = 0; i < v.Length; i += step)
                {
                    var p = v[i];
                    if (p.y < hip || p.y > sh) continue;
                    var d = new Vector3(p.x - axis.x, 0f, p.z - axis.z);
                    if (d.sqrMagnitude < 1e-6f) continue;
                    d.Normalize();
                    n++;
                    if (Hit(p, d, 0.08f, tri)) inside++;
                }
            }
            return n == 0 ? "hair inside top: no hair over the torso" : $"hair inside top {inside}/{n} = {100f * inside / n:F1}%";
        }

        static bool Hit(Vector3 o, Vector3 d, float reach, List<Vector3> tris)
        {
            for (int t = 0; t + 2 < tris.Count; t += 3)
            {
                var a = tris[t];
                var e1 = tris[t + 1] - a;
                var e2 = tris[t + 2] - a;
                var p = Vector3.Cross(d, e2);
                float det = Vector3.Dot(e1, p);
                if (Mathf.Abs(det) < 1e-12f) continue;
                float inv = 1f / det;
                var s = o - a;
                float u = Vector3.Dot(s, p) * inv;
                if (u < 0f || u > 1f) continue;
                var q = Vector3.Cross(s, e1);
                float w = Vector3.Dot(d, q) * inv;
                if (w < 0f || u + w > 1f) continue;
                float dist = Vector3.Dot(e2, q) * inv;
                if (dist > 0f && dist < reach) return true;
            }
            return false;
        }

        /// <summary>Blend shapes with a weight on the worn tops (what moves the cloth besides the bones).</summary>
        static string TopShapes(GameObject go)
        {
            if (!go.TryGetComponent<CharacterParts>(out var parts)) return "-";
            var on = new List<string>();
            foreach (var r in parts.Get(CharacterOutfit.PartSlot(ClothingSlot.Top)).Where(x => x != null))
                for (int s = 0; s < r.sharedMesh.blendShapeCount; s++)
                    if (r.GetBlendShapeWeight(s) > 0.5f) on.Add($"{CharacterBlendshapes.CleanName(r.sharedMesh.GetBlendShapeName(s))}={r.GetBlendShapeWeight(s):F0}");
            return on.Count == 0 ? "none" : string.Join(" ", on);
        }

        static string HairPush(GameObject go) =>
            go.TryGetComponent<CharacterBlendshapes>(out var s) && s.Has("HairClothPush") ? s.Get("HairClothPush").ToString("F2") : "-";

        static int Parts(GameObject go, string slot) =>
            go.TryGetComponent<CharacterParts>(out var p) ? p.Get(slot).Count(x => x != null) : 0;
    }
}
