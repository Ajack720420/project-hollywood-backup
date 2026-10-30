#if UNITY_EDITOR
// Dispensary A - HexLeaf: builds the materials from DispA.materials.json and remaps them onto the imported FBX files.
// Runs automatically the first time the folder is imported; re-run any time from
// Tools > Game Assets > Dispensary A - HexLeaf > Build Materials.
// Pipeline aware: Built-in (Standard), URP (Universal Render Pipeline/Lit) and HDRP (HDRP/Lit).
using System;
using System.IO;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace GameAssets
{
    [Serializable]
    public class DispAMatDef
    {
        public string name;
        public string kind;                 // pbr | toon | outline
        public float[] color;               // sRGB rgba
        public float metallic;
        public float smoothness;
        public bool transparent;
        public float[] emissionColor;       // linear rgb
        public float emissionIntensity;
        public string albedo;
        public string metallicSmoothness;   // R = metallic, A = smoothness (also valid as an HDRP mask map)
        public string emissionMap;
        public float[] tiling;
    }

    [Serializable]
    public class DispAMatList
    {
        public DispAMatDef[] materials;
    }

    public class DispAMaterialSetup : AssetPostprocessor
    {
        const string JsonName = "DispA.materials.json";

        static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            foreach (string p in imported)
            {
                if (!p.EndsWith("/" + JsonName)) continue;
                string path = p;
                EditorApplication.delayCall += () => Build(path);
            }
        }

        // The FBX is exported flat as "<Collection>__<Object>"; regroup those into one GameObject per collection.
        void OnPostprocessModel(GameObject root)
        {
            if (!assetPath.Contains("/Dispensary_A_HexLeaf/Models/")) return;
            var groups = new Dictionary<string, Transform>();
            var kids = new List<Transform>();
            foreach (Transform t in root.transform) kids.Add(t);
            foreach (var t in kids)
            {
                int i = t.name.IndexOf("__", StringComparison.Ordinal);
                if (i <= 0) continue;
                string g = t.name.Substring(0, i);
                if (!groups.TryGetValue(g, out Transform parent))
                {
                    parent = new GameObject(g).transform;
                    parent.SetParent(root.transform, false);
                    groups[g] = parent;
                }
                t.name = t.name.Substring(i + 2);
                t.SetParent(parent, true);
            }
        }

        [MenuItem("Tools/Game Assets/Dispensary A - HexLeaf/Build Materials")]
        public static void Run()
        {
            foreach (string guid in AssetDatabase.FindAssets("DispA.materials"))
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                if (p.EndsWith("/" + JsonName)) Build(p);
            }
        }

        static string PipelineName()
        {
            var rp = GraphicsSettings.currentRenderPipeline;
            return rp == null ? "" : rp.GetType().Name;
        }

        static Shader LitShader()
        {
            string n = PipelineName();
            Shader s = null;
            if (n.Contains("Universal")) s = Shader.Find("Universal Render Pipeline/Lit");
            else if (n.Contains("HD")) s = Shader.Find("HDRP/Lit");
            return s != null ? s : Shader.Find("Standard");
        }

        static Color C(float[] c)
        {
            return new Color(c[0], c[1], c[2], c.Length > 3 ? c[3] : 1f);
        }

        static Texture2D Tex(string root, string file, bool linear)
        {
            if (string.IsNullOrEmpty(file)) return null;
            string path = root + "/Textures/" + file;
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti != null && ti.sRGBTexture == linear)
            {
                ti.sRGBTexture = !linear;
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static void SetTex(Material m, Texture t, params string[] props)
        {
            foreach (string p in props)
                if (m.HasProperty(p)) m.SetTexture(p, t);
        }

        static void SetTiling(Material m, Vector2 s, params string[] props)
        {
            foreach (string p in props)
                if (m.HasProperty(p)) m.SetTextureScale(p, s);
        }

        static void SetTransparent(Material m)
        {
            if (m.HasProperty("_Surface"))                       // URP / HDRP
            {
                m.SetFloat("_Surface", 1f);
                m.SetFloat("_SurfaceType", 1f);
                if (m.HasProperty("_Blend")) m.SetFloat("_Blend", 0f);
                if (m.HasProperty("_SrcBlend")) m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                if (m.HasProperty("_DstBlend")) m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 0f);
                m.SetOverrideTag("RenderType", "Transparent");
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.EnableKeyword("_ALPHAPREMULTIPLY_ON");
            }
            else if (m.HasProperty("_Mode"))                      // Standard
            {
                m.SetFloat("_Mode", 3f);
                m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                m.SetInt("_ZWrite", 0);
                m.EnableKeyword("_ALPHABLEND_ON");
                m.DisableKeyword("_ALPHATEST_ON");
                m.SetOverrideTag("RenderType", "Transparent");
            }
            m.renderQueue = (int)RenderQueue.Transparent;
        }

        static void Apply(Material m, DispAMatDef d, string root)
        {
            Color col = C(d.color);
            Vector2 tile = (d.tiling != null && d.tiling.Length == 2) ? new Vector2(d.tiling[0], d.tiling[1]) : Vector2.one;

            if (d.kind == "outline")
            {
                if (m.HasProperty("_Color")) m.SetColor("_Color", col);
                return;
            }
            if (d.kind == "toon")
            {
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", col);
                else if (m.HasProperty("_Color")) m.SetColor("_Color", col);
                return;
            }

            // PBR (works for Standard, URP Lit and HDRP Lit)
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", col);
            if (m.HasProperty("_Color")) m.SetColor("_Color", col);
            Texture2D alb = Tex(root, d.albedo, false);
            if (alb != null)
            {
                SetTex(m, alb, "_BaseMap", "_MainTex", "_BaseColorMap");
                SetTiling(m, tile, "_BaseMap", "_MainTex", "_BaseColorMap");
            }
            Texture2D ms = Tex(root, d.metallicSmoothness, true);
            if (ms != null)
            {
                if (m.HasProperty("_MaskMap"))                    // HDRP
                {
                    m.SetTexture("_MaskMap", ms);
                    m.SetFloat("_Metallic", 1f);
                    m.SetFloat("_SmoothnessRemapMax", 1f);
                    m.EnableKeyword("_MASKMAP");
                }
                else                                                // Standard + URP: metallic map, smoothness in alpha
                {
                    SetTex(m, ms, "_MetallicGlossMap");
                    m.EnableKeyword("_METALLICSPECGLOSSMAP");
                    if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 1f);
                    if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 1f);
                    if (m.HasProperty("_GlossMapScale")) m.SetFloat("_GlossMapScale", 1f);
                    if (m.HasProperty("_SmoothnessTextureChannel")) m.SetFloat("_SmoothnessTextureChannel", 0f);
                }
            }
            else
            {
                if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", d.metallic);
                if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", d.smoothness);
                if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", d.smoothness);
            }
            if (d.transparent) SetTransparent(m);

            if (d.emissionIntensity > 0f)
            {
                var ec = new Color(d.emissionColor[0], d.emissionColor[1], d.emissionColor[2], 1f) * d.emissionIntensity;
                Texture2D em = Tex(root, d.emissionMap, false);
                if (m.HasProperty("_EmissionColor"))
                {
                    m.EnableKeyword("_EMISSION");
                    m.SetColor("_EmissionColor", ec);
                    if (em != null) m.SetTexture("_EmissionMap", em);
                    m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
                }
                else if (m.HasProperty("_EmissiveColor"))
                {
                    m.SetColor("_EmissiveColor", ec);
                    if (em != null) m.SetTexture("_EmissiveColorMap", em);
                    m.EnableKeyword("_EMISSIVE_COLOR_MAP");
                }
            }
        }

        static Shader ShaderFor(DispAMatDef d)
        {
            Shader s = null;
            if (d.kind == "toon") s = Shader.Find("ScoutCentral/ToonCel");
            else if (d.kind == "outline") s = Shader.Find("ScoutCentral/ToonOutline");
            return s != null ? s : LitShader();
        }

        public static void Build(string jsonPath)
        {
            try
            {
                string root = Path.GetDirectoryName(jsonPath).Replace('\\', '/');
                var list = JsonUtility.FromJson<DispAMatList>(File.ReadAllText(jsonPath));
                string matDir = root + "/Materials";
                if (!AssetDatabase.IsValidFolder(matDir)) AssetDatabase.CreateFolder(root, "Materials");

                var map = new Dictionary<string, Material>();
                foreach (var d in list.materials)
                {
                    string mp = matDir + "/" + d.name + ".mat";
                    Shader sh = ShaderFor(d);
                    var m = AssetDatabase.LoadAssetAtPath<Material>(mp);
                    if (m == null)
                    {
                        m = new Material(sh);
                        AssetDatabase.CreateAsset(m, mp);
                    }
                    else m.shader = sh;
                    Apply(m, d, root);
                    EditorUtility.SetDirty(m);
                    map[d.name] = m;
                }
                AssetDatabase.SaveAssets();

                int models = 0;
                foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { root }))
                {
                    string p = AssetDatabase.GUIDToAssetPath(guid);
                    var imp = AssetImporter.GetAtPath(p) as ModelImporter;
                    if (imp == null) continue;
                    imp.importCameras = false;
                    imp.importLights = false;
                    foreach (var o in AssetDatabase.LoadAllAssetsAtPath(p))
                    {
                        var mm = o as Material;
                        if (mm != null && map.TryGetValue(mm.name, out Material target))
                            imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), mm.name), target);
                    }
                    imp.SaveAndReimport();
                    models++;
                }
                Debug.Log("[Dispensary A - HexLeaf] " + map.Count + " materials built, " + models + " models remapped (" +
                          (PipelineName() == "" ? "Built-in" : PipelineName()) + ").");
            }
            catch (Exception e)
            {
                Debug.LogError("[Dispensary A - HexLeaf] material setup failed: " + e);
            }
        }
    }
}
#endif
