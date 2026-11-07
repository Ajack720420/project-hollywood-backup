#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace ProjectHollywood.Editor.CristalLake
{
    // Flint PBR surfaces (2026-11-06, user: "use Flint tools' PBR materials where needed"). The texture sets come from Flint's bank
    // (Samples~/BuiltInTextures/PBR in the local Flint checkout) and are staged into CristalLake/FlintPBR/Textures under Flint's own
    // names (Flint_<Set>_<Map>), so the vendored FlintBuiltInTexturePostprocessor imports them Flint's way: normal maps as normal
    // maps, data maps linear, repeat, mips, 2K, high-quality compression. Materials are set up as Flint's style installer does it:
    // base colour, normal, occlusion and a metallic-smoothness mask (RGB metal, A = 1 - roughness) with the URP keywords switched on.
    // One change from Flint: each mask's smoothness is re-centred on the material's tuned value (Flint multiplies the map by a
    // catalogue smoothness, which leaves wood near .1 and kills the night sheen), so the map adds variation without changing the look.
    // Once staged, the textures and masks live in the project; the Flint checkout is only needed to stage a new set.
    public static partial class CristalLakeBuilder
    {
        const string FlintBank = "C:/Users/aubre/Downloads/flint/Samples~/BuiltInTextures/PBR";
        const string FlintStage = "Assets/_Project/CristalLake/FlintPBR/Textures";
        static readonly HashSet<Material> flintDone = new HashSet<Material>();

        /// <summary>Gives a material one of Flint's PBR sets. Without <paramref name="albedo"/> it keeps its flat colour and takes only
        /// the surface (normal, mask, occlusion): for dyed leathers and painted metal whose Flint photo is the wrong colour.
        /// <paramref name="tiling"/> is repeats per UV unit along the grain; the other axis follows the photo's aspect.</summary>
        static Material Flint(Material m, string set, bool albedo = true, float tiling = 1f, float normalScale = 1f, float contrast = 1f, float occlusion = 1f)
        {
            if (!m || !flintDone.Add(m)) return m;
            float smoothness = m.GetFloat("_Smoothness"), metallic = m.GetFloat("_Metallic");
            var color = FlintMap(set, "Color"); var normal = FlintMap(set, "Normal"); var ao = FlintMap(set, "Occlusion");
            var mask = FlintMask(set, smoothness, metallic, contrast);
            if (albedo && color) m.SetTexture("_BaseMap", color);
            float aspect = color ? color.width / (float)color.height : 1f;
            m.SetTextureScale("_BaseMap", new Vector2(tiling, tiling * aspect));
            if (normal) { m.SetTexture("_BumpMap", normal); m.SetFloat("_BumpScale", normalScale); m.EnableKeyword("_NORMALMAP"); }
            if (mask)
            {
                m.SetTexture("_MetallicGlossMap", mask); m.EnableKeyword("_METALLICSPECGLOSSMAP");
                m.SetFloat("_SmoothnessTextureChannel", 0f); m.SetFloat("_Smoothness", 1f);
            }
            if (ao) { m.SetTexture("_OcclusionMap", ao); m.SetFloat("_OcclusionStrength", occlusion); m.EnableKeyword("_OCCLUSIONMAP"); }
            EditorUtility.SetDirty(m);
            if (!color && !normal) log.Add("Flint set " + set + " not found: " + m.name + " keeps its flat colour");
            return m;
        }

        /// <summary>One of Flint's maps for a set, staged into the project as Flint_&lt;set&gt;_&lt;map&gt;.jpg. Null when the set has no such map.</summary>
        static Texture2D FlintMap(string set, string map)
        {
            string dest = $"{FlintStage}/Flint_{set}_{map}.jpg";
            if (!File.Exists(dest))
            {
                var src = FlintSource(set, map == "Normal" ? "NormalGL" : map == "Occlusion" ? "AmbientOcclusion" : map);
                if (src == null) return null;
                Directory.CreateDirectory(FlintStage);
                File.Copy(src, dest);
                string notice = Path.GetDirectoryName(FlintStage).Replace('\\', '/') + "/Flint_THIRD_PARTY_NOTICES.md";
                string flintNotice = Path.Combine(FlintBank, "..", "..", "..", "THIRD_PARTY_NOTICES.md");
                if (!File.Exists(notice) && File.Exists(flintNotice)) File.Copy(flintNotice, notice);
                AssetDatabase.ImportAsset(dest, ImportAssetOptions.ForceSynchronousImport);
            }
            if (AssetImporter.GetAtPath(dest) is TextureImporter ti) PhoneCap(ti);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(dest);
        }

        static string FlintSource(string set, string map)
        {
            string dir = FlintBank + "/" + set;
            return Directory.Exists(dir) ? Directory.GetFiles(dir, "*_" + map + ".jpg").FirstOrDefault() : null;
        }

        /// <summary>Phones get at most 1K of any staged map (the 2K sets cost 4x the memory for detail a phone screen can't show).</summary>
        static void PhoneCap(TextureImporter ti)
        {
            var ps = ti.GetPlatformTextureSettings("Android");
            if (ps.overridden && ps.maxTextureSize <= 1024) return;
            ps.overridden = true; ps.maxTextureSize = 1024;
            ti.SetPlatformTextureSettings(ps); ti.SaveAndReimport();
        }

        /// <summary>Flint's metallic-smoothness mask for a set (RGB = metal, A = 1 - roughness, at most 1K), its smoothness re-centred
        /// on <paramref name="smoothness"/> and its spread scaled by <paramref name="contrast"/>.</summary>
        static Texture2D FlintMask(string set, float smoothness, float metallic, float contrast)
        {
            string path = $"{Textures}/CL_FlintMask_{set}_s{Mathf.RoundToInt(smoothness * 100f)}_m{Mathf.RoundToInt(metallic * 100f)}_c{Mathf.RoundToInt(contrast * 100f)}.png";
            if (!File.Exists(path))
            {
                var src = FlintSource(set, "Roughness");
                if (src == null) return null;
                var rough = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
                rough.LoadImage(File.ReadAllBytes(src));
                int step = Mathf.Max(1, rough.width / 1024), w = rough.width / step, h = rough.height / step;
                var srcPx = rough.GetPixels32(); int sw = rough.width;
                Object.DestroyImmediate(rough);
                var gloss = new float[w * h]; double sum = 0;
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        int acc = 0;
                        for (int dy = 0; dy < step; dy++) for (int dx = 0; dx < step; dx++) acc += srcPx[(y * step + dy) * sw + x * step + dx].r;
                        float g = 1f - acc / (255f * step * step);
                        gloss[y * w + x] = g; sum += g;
                    }
                float mean = (float)(sum / gloss.Length); byte metal = (byte)Mathf.RoundToInt(Mathf.Clamp01(metallic) * 255f);
                var px = new Color32[w * h];
                for (int i = 0; i < px.Length; i++)
                    px[i] = new Color32(metal, metal, metal, (byte)Mathf.RoundToInt(Mathf.Clamp01(smoothness + (gloss[i] - mean) * contrast) * 255f));
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, true);
                tex.SetPixels32(px); tex.Apply(false, false);
                File.WriteAllBytes(path, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            }
            if (AssetImporter.GetAtPath(path) is TextureImporter ti)
            {
                if (ti.sRGBTexture || ti.textureType != TextureImporterType.Default || ti.wrapMode != TextureWrapMode.Repeat || ti.maxTextureSize != 1024
                    || ti.textureCompression != TextureImporterCompression.CompressedHQ || ti.alphaSource != TextureImporterAlphaSource.FromInput)
                {
                    ti.textureType = TextureImporterType.Default; ti.sRGBTexture = false; ti.wrapMode = TextureWrapMode.Repeat; ti.mipmapEnabled = true;
                    ti.maxTextureSize = 1024; ti.textureCompression = TextureImporterCompression.CompressedHQ; ti.alphaSource = TextureImporterAlphaSource.FromInput;
                    ti.SaveAndReimport();
                }
                PhoneCap(ti);
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }
}
#endif
