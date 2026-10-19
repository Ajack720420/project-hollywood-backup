using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace DetroitHouseBuilder.Editor
{
    /// <summary>
    /// Builds the shared Detroit material library for the active render pipeline (URP, HDRP or
    /// Built-in) from the manifest's material table: textures, tint, tiling by physical size,
    /// cutout/transparent/double-sided flags, and N seeded tint variants per family.
    /// </summary>
    public static class MaterialLibraryBuilder
    {
        public const string MaterialsFolder = KitCatalogBuilder.GeneratedRoot + "/Materials";
        public const string LibraryPath = KitCatalogBuilder.GeneratedRoot + "/MaterialLibrary.asset";

        enum Pipeline { BuiltIn, URP, HDRP }

        static Pipeline Active()
        {
            var rp = GraphicsSettings.currentRenderPipeline;
            if (rp == null) return Pipeline.BuiltIn;
            string n = rp.GetType().Name;
            if (n.Contains("Universal")) return Pipeline.URP;
            if (n.Contains("HD")) return Pipeline.HDRP;
            return Pipeline.URP;
        }

        [MenuItem("Tools/Detroit House Builder/Rebuild Material Library", priority = 21)]
        public static MaterialLibrary Build()
        {
            var manifest = KitCatalogBuilder.LoadManifest();
            if (manifest == null) return null;
            KitCatalogBuilder.EnsureFolder(MaterialsFolder);
            var pipe = Active();
            var lib = AssetDatabase.LoadAssetAtPath<MaterialLibrary>(LibraryPath);
            if (lib == null)
            {
                lib = ScriptableObject.CreateInstance<MaterialLibrary>();
                AssetDatabase.CreateAsset(lib, LibraryPath);
            }
            lib.entries.Clear();
            var mats = MiniJson.Obj(manifest, "materials");
            int count = 0, n = 0;
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var kv in mats)
                {
                    if (n++ % 8 == 0) EditorUtility.DisplayProgressBar("Detroit House Builder", "Materials: " + kv.Key, n / (float)mats.Count);
                    var e = kv.Value as Dictionary<string, object>;
                    int variants = Mathf.Max(1, (int)MiniJson.Num(e, "variants", 1));
                    var entry = new MaterialEntry { id = kv.Key, family = MiniJson.Str(e, "family"), variants = new Material[variants] };
                    for (int v = 0; v < variants; v++)
                    {
                        string path = $"{MaterialsFolder}/{kv.Key}_V{v}.mat";
                        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                        Shader sh = ShaderFor(pipe);
                        if (m == null)
                        {
                            m = new Material(sh);
                            AssetDatabase.CreateAsset(m, path);
                        }
                        else if (m.shader != sh) m.shader = sh;
                        Setup(m, kv.Key, e, v, pipe);
                        EditorUtility.SetDirty(m);
                        entry.variants[v] = m;
                        count++;
                    }
                    lib.entries.Add(entry);
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
                EditorUtility.ClearProgressBar();
            }
            lib.fallback = lib.Get("Paint_White");
            lib.InvalidateLookup();
            EditorUtility.SetDirty(lib);
            AssetDatabase.SaveAssets();
            Debug.Log($"[DHB] Material library ({pipe}): {lib.entries.Count} materials, {count} variants -> {LibraryPath}");
            return lib;
        }

        static Shader ShaderFor(Pipeline p)
        {
            Shader s = null;
            if (p == Pipeline.URP) s = Shader.Find("Universal Render Pipeline/Lit");
            else if (p == Pipeline.HDRP) s = Shader.Find("HDRP/Lit");
            return s != null ? s : Shader.Find("Standard");
        }

        static Texture2D Tex(Dictionary<string, object> e, string key)
        {
            string rel = MiniJson.Str(e, key);
            return string.IsNullOrEmpty(rel) ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(KitImportSettings.KitRoot + rel);
        }

        static Color Jitter(Color c, string id, int variant, float[] j)
        {
            if (variant == 0 || j == null || j.Length < 3) return c;
            var rng = new DetRandom(DetRandom.Hash((uint)variant * 7919u, id));
            Color.RGBToHSV(c, out float h, out float s, out float v);
            h = Mathf.Repeat(h + rng.Range(-j[0], j[0]), 1f);
            s = Mathf.Clamp01(s * (1f + rng.Range(-j[1], j[1])));
            v = Mathf.Clamp01(v * (1f + rng.Range(-j[2], j[2])));
            var o = Color.HSVToRGB(h, s, v);
            o.a = c.a;
            return o;
        }

        static void Setup(Material m, string id, Dictionary<string, object> e, int variant, Pipeline pipe)
        {
            m.name = variant == 0 ? id : $"{id}_V{variant}";
            var tintA = MiniJson.Floats(e, "tint") ?? new[] { 1f, 1f, 1f, 1f };
            var tint = new Color(tintA[0], tintA[1], tintA[2], tintA.Length > 3 ? tintA[3] : 1f);
            tint = Jitter(tint, id, variant, MiniJson.Floats(e, "jitter"));
            var baseTex = Tex(e, "base");
            var nrm = Tex(e, "normal");
            var mask = Tex(e, "mask");
            var size = MiniJson.Floats(e, "size");
            bool unit = MiniJson.Str(e, "uv", "metric") == "unit" || size == null;
            Vector2 tiling = unit ? Vector2.one : new Vector2(1f / Mathf.Max(0.01f, size[0]), 1f / Mathf.Max(0.01f, size[1]));
            string render = MiniJson.Str(e, "render", "opaque");
            bool doubleSided = MiniJson.Bool(e, "double_sided");
            float clip = MiniJson.Num(e, "alpha_clip", 0.5f);
            bool hasMetal = e.ContainsKey("metallic");
            float metallic = MiniJson.Num(e, "metallic", 0f);
            bool hasSmooth = e.ContainsKey("smoothness");
            float smooth = MiniJson.Num(e, "smoothness", 0.3f);
            m.shaderKeywords = new string[0];

            if (pipe == Pipeline.URP || pipe == Pipeline.HDRP)
            {
                string baseMap = pipe == Pipeline.URP ? "_BaseMap" : "_BaseColorMap";
                m.SetTexture(baseMap, baseTex);
                m.SetTextureScale(baseMap, tiling);
                m.SetColor("_BaseColor", tint);
                if (nrm != null)
                {
                    m.SetTexture(pipe == Pipeline.URP ? "_BumpMap" : "_NormalMap", nrm);
                    m.SetFloat(pipe == Pipeline.URP ? "_BumpScale" : "_NormalScale", 1f);
                    m.EnableKeyword(pipe == Pipeline.URP ? "_NORMALMAP" : "_NORMALMAP_TANGENT_SPACE");
                    if (pipe == Pipeline.HDRP) m.EnableKeyword("_NORMALMAP");
                }
                var detail = Tex(e, "detail");
                if (pipe == Pipeline.URP && detail != null)
                {
                    // macro variation: grayscale x2 detail albedo at a large metric tiling
                    float ds = Mathf.Max(1f, MiniJson.Num(e, "detail_size", 12f));
                    m.SetTexture("_DetailAlbedoMap", detail);
                    m.SetTextureScale("_DetailAlbedoMap", new Vector2(1f / ds, 1f / ds));
                    m.SetFloat("_DetailAlbedoMapScale", MiniJson.Num(e, "detail_strength", 1f));
                    m.EnableKeyword("_DETAIL_MULX2");
                }
                if (pipe == Pipeline.URP)
                {
                    if (mask != null && !hasMetal)
                    {
                        m.SetTexture("_MetallicGlossMap", mask);
                        m.EnableKeyword("_METALLICSPECGLOSSMAP");
                        m.SetTexture("_OcclusionMap", mask);
                        m.EnableKeyword("_OCCLUSIONMAP");
                        m.SetFloat("_OcclusionStrength", 1f);
                        m.SetFloat("_Smoothness", hasSmooth ? smooth : 1f);
                    }
                    else
                    {
                        if (mask != null) { m.SetTexture("_OcclusionMap", mask); m.EnableKeyword("_OCCLUSIONMAP"); }
                        m.SetFloat("_Metallic", metallic);
                        m.SetFloat("_Smoothness", hasSmooth ? smooth : 0.25f);
                    }
                    // parallax offset from the cavity (AO) channel of the mask: recessed mortar joints,
                    // siding laps, shingle butts. URP samples the height from the map's G channel.
                    float parallax = MiniJson.Num(e, "parallax", 0f);
                    if (parallax > 0f && mask != null)
                    {
                        m.SetTexture("_ParallaxMap", mask);
                        m.SetFloat("_Parallax", parallax);
                        m.EnableKeyword("_PARALLAXMAP");
                    }
                    m.SetFloat("_WorkflowMode", 1f);
                    m.SetFloat("_EnvironmentReflections", 1f);
                    m.SetFloat("_SpecularHighlights", 1f);
                    m.SetFloat("_Cull", doubleSided ? 0f : 2f);
                    if (render == "cutout")
                    {
                        m.SetFloat("_AlphaClip", 1f);
                        m.SetFloat("_Cutoff", clip);
                        m.EnableKeyword("_ALPHATEST_ON");
                        m.SetFloat("_Surface", 0f);
                        m.SetOverrideTag("RenderType", "TransparentCutout");
                        m.renderQueue = (int)RenderQueue.AlphaTest;
                        m.SetFloat("_ZWrite", 1f);
                    }
                    else if (render == "transparent")
                    {
                        // wire mesh (blend_clip) must fade its reflections with alpha, or the whole plane
                        // mirrors the sky; glass keeps URP's "preserve specular" (reflections stay strong).
                        // Mirrors URP's BaseShaderGUI.SetupMaterialBlendMode so its validation keeps it.
                        float blendClip = MiniJson.Num(e, "blend_clip", 0f);
                        bool preserveSpecular = blendClip <= 0f;
                        m.SetFloat("_Surface", 1f);
                        m.SetFloat("_Blend", 0f);
                        m.SetFloat("_BlendModePreserveSpecular", preserveSpecular ? 1f : 0f);
                        m.SetFloat("_AlphaClip", 0f);
                        m.SetFloat("_SrcBlend", (float)(preserveSpecular ? BlendMode.One : BlendMode.SrcAlpha));
                        m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                        m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
                        m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
                        m.SetFloat("_ZWrite", 0f);
                        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                        if (preserveSpecular) m.EnableKeyword("_ALPHAPREMULTIPLY_ON");
                        m.SetOverrideTag("RenderType", "Transparent");
                        m.renderQueue = (int)RenderQueue.Transparent;
                        // blended wire mesh: discard empty texels too, so shadows come from the wires only
                        if (blendClip > 0f)
                        {
                            m.SetFloat("_AlphaClip", 1f);
                            m.SetFloat("_Cutoff", blendClip);
                            m.EnableKeyword("_ALPHATEST_ON");
                        }
                    }
                    else
                    {
                        m.SetFloat("_Surface", 0f);
                        m.SetFloat("_AlphaClip", 0f);
                        m.SetFloat("_ZWrite", 1f);
                        m.SetFloat("_SrcBlend", (float)BlendMode.One);
                        m.SetFloat("_DstBlend", (float)BlendMode.Zero);
                        m.SetOverrideTag("RenderType", "Opaque");
                        m.renderQueue = (int)RenderQueue.Geometry;
                    }
                }
                else
                {
                    if (mask != null) m.SetTexture("_MaskMap", mask);
                    m.SetFloat("_Metallic", metallic);
                    m.SetFloat("_Smoothness", hasSmooth ? smooth : 0.5f);
                    m.SetFloat("_DoubleSidedEnable", doubleSided ? 1f : 0f);
                    if (render == "cutout") { m.SetFloat("_AlphaCutoffEnable", 1f); m.SetFloat("_AlphaCutoff", clip); m.EnableKeyword("_ALPHATEST_ON"); }
                    if (render == "transparent") { m.SetFloat("_SurfaceType", 1f); m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); }
                }
            }
            else
            {
                m.SetTexture("_MainTex", baseTex);
                m.SetTextureScale("_MainTex", tiling);
                m.SetColor("_Color", tint);
                if (nrm != null) { m.SetTexture("_BumpMap", nrm); m.EnableKeyword("_NORMALMAP"); }
                if (mask != null && !hasMetal)
                {
                    m.SetTexture("_MetallicGlossMap", mask);
                    m.EnableKeyword("_METALLICGLOSSMAP");
                    m.SetFloat("_GlossMapScale", hasSmooth ? smooth : 1f);
                    m.SetTexture("_OcclusionMap", mask);
                }
                else
                {
                    m.SetFloat("_Metallic", metallic);
                    m.SetFloat("_Glossiness", hasSmooth ? smooth : 0.25f);
                }
                if (render == "cutout")
                {
                    m.SetFloat("_Mode", 1f);
                    m.SetFloat("_Cutoff", clip);
                    m.EnableKeyword("_ALPHATEST_ON");
                    m.SetOverrideTag("RenderType", "TransparentCutout");
                    m.renderQueue = (int)RenderQueue.AlphaTest;
                }
                else if (render == "transparent")
                {
                    m.SetFloat("_Mode", 3f);
                    m.SetInt("_SrcBlend", (int)BlendMode.One);
                    m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                    m.SetInt("_ZWrite", 0);
                    m.EnableKeyword("_ALPHAPREMULTIPLY_ON");
                    m.SetOverrideTag("RenderType", "Transparent");
                    m.renderQueue = (int)RenderQueue.Transparent;
                }
            }
            m.enableInstancing = true;
        }
    }
}
