using System.Collections.Generic;
using System.IO;
using System.Linq;
using SlopCreator.CharacterCreator;
using UnityEditor;
using UnityEngine;

namespace SlopCreator.Characters.Editor
{
    /// <summary>
    /// Small pictures of every hairstyle (painted and 3D) and facial hair style on each body, for the creator's style buttons. Rendered with
    /// the studio rig into Characters/Thumbnails (gitignored like everything made from the purchased meshes) and listed in the HairLibrary.
    /// </summary>
    static class StyleThumbnails
    {
        const string Dir = CharacterImportPostprocessor.Root + "Thumbnails";
        const int Size = 224;

        /// <summary>Render all thumbnails with the given studio camera (a scene with the studio lights must be open).</summary>
        public static int Render(Camera cam, IEnumerable<string> bodies, HairLibrary lib)
        {
            if (!AssetDatabase.IsValidFolder(Dir)) AssetDatabase.CreateFolder(CharacterImportPostprocessor.Root.TrimEnd('/'), "Thumbnails");
            var wanted = new List<(string kind, string body, string style, string path)>();
            var background = cam.backgroundColor;
            cam.backgroundColor = new Color(0.16f, 0.165f, 0.18f);
            foreach (var body in bodies)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CharacterPipeline.PrefabPath(body));
                if (prefab == null) continue;
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                go.transform.position = new Vector3(150f, 0f, 0f);
                var baseRecipe = CharacterCreatorController.DefaultRecipe(body);
                baseRecipe.skinTone = 0.66f;

                void Shot(string kind, string style, CharacterRecipe r, Vector3 aim, Vector3 from, float fov)
                {
                    CharacterRecipeApplier.Apply(go, r, lib);
                    CreatorPose.Relax(go);
                    var head = go.GetComponent<Animator>().GetBoneTransform(HumanBodyBones.Head);
                    cam.fieldOfView = fov;
                    cam.transform.position = head.position + aim + from;
                    cam.transform.LookAt(head.position + aim);
                    string path = $"{Dir}/{body}_{kind}_{style}.png";
                    CharacterPipeline.Snap(cam, Size, Size, Path.GetFullPath(path));
                    wanted.Add((kind, body, style, path));
                }

                var styles = CreatorCatalog.PaintedStyles.Select(p => p.id).Concat(lib.entries.Where(e => e.bodyType == body && e.HasModel).Select(e => e.style));
                foreach (var style in styles.Distinct())
                {
                    var r = CharacterCreatorController.Clone(baseRecipe);
                    r.hair.style = style;
                    CreatorCatalog.ApplyPaintedDefaults(r.hair, style);
                    bool anime = HairStyles.IsAnimeStyle(style);
                    if (anime)
                    {
                        // Render shonen anime hairstyle thumbnails in Anime mode so their cel shading, angel-ring
                        // sheen, and crisp ink outlines read cleanly on the creator buttons.
                        r.style = ArtStyles.Anime;
                        r.hair.color = style == "anime_wild_flare" ? "#E8BC2E" : "#182034";
                    }
                    bool tall = anime || style == "high_top" || style == "flat_top" || style == "blowout_taper" || style == "locs_updo" || style == "afro_large" || style == "afro_puff" || style == "ponytail_sleek" || style == "afro";
                    bool wide = tall || style.Contains("braids") || style.Contains("locs") || style == "jheri_curl" || style == "mullet_modern" || style == "plaits_short" || style == "broccoli_perm";
                    bool sideFade = style == "drop_fade" || style == "burst_fade" || style == "temple_taper" || style == "mullet_modern" || style == "locs_mohawk" || style == "cornrows_fade";
                    float fov = style == "afro_large" || style == "anime_wild_flare" ? 25.5f
                        : style == "anime_spiky_hero" || style == "anime_high_tail" ? 23.5f
                        : wide ? 21.5f : 16f;
                    var from = sideFade ? new Vector3(0.96f, 0.08f, 0.78f) : new Vector3(0.72f, 0.10f, 1.05f);
                    Shot("hair", style, r, new Vector3(0f, tall ? 0.115f : 0.075f, 0f), from, fov);
                }
                if (body != "Female")
                    foreach (var s in BeardStyles.All)
                    {
                        var r = CharacterCreatorController.Clone(baseRecipe);
                        BeardStyles.ApplyTo(r.beard, s.id);
                        r.beard.shadow = s.id == BeardStyles.None ? 0f : 0.3f;
                        Shot("beard", s.id, r, new Vector3(0f, 0.018f, 0.04f), new Vector3(0.62f, 0.02f, 0.98f), 10.5f);
                    }
                Object.DestroyImmediate(go);
            }
            cam.backgroundColor = background;

            AssetDatabase.Refresh();
            lib.thumbnails = new List<HairLibrary.Thumbnail>();
            foreach (var (kind, body, style, path) in wanted)
            {
                var ti = (TextureImporter)AssetImporter.GetAtPath(path);
                if (ti != null && (ti.maxTextureSize != 256 || ti.wrapMode != TextureWrapMode.Clamp))
                {
                    ti.maxTextureSize = 256;
                    ti.wrapMode = TextureWrapMode.Clamp;
                    ti.SaveAndReimport();
                }
                lib.thumbnails.Add(new HairLibrary.Thumbnail { kind = kind, bodyType = body, style = style, image = AssetDatabase.LoadAssetAtPath<Texture2D>(path) });
            }
            EditorUtility.SetDirty(lib);
            AssetDatabase.SaveAssets();
            Debug.Log($"[SlopCreator] style thumbnails: {wanted.Count}");
            return wanted.Count;
        }
    }
}
