#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectHollywood.Editor.HangoutWorld
{
    /// <summary>
    /// Stages and packs full 4-channel Flint PBR texture sets (Color, NormalGL, AmbientOcclusion, packed Metalness+Smoothness)
    /// from the local Flint WorldBuilder library, plus safely places authored FlintProps GLBs inside open-world combat arenas.
    /// </summary>
    internal sealed class HangoutWorldFlintPbr
    {
        const string FlintTexDir = "Assets/_Project/HangoutWorld/FlintPBR";
        const string WpTex = "Assets/_Project/WhiteParty/Textures/";
        const string EnvTex = "Assets/_Project/EnvironmentTextures20261019/Textures/";
        const string ClTex = "Assets/_Project/CristalLake/FlintPBR/Textures/";
        const string FlintPropsDir = "Assets/_Project/AfterParty/FlintProps/";
        static readonly string FlintPackageTextures = @"C:\Users\aubre\Downloads\flint\Samples~\BuiltInTextures";

        internal Material pbrTarmac;
        internal Material pbrConcreteApron;
        internal Material pbrConcreteBunker;
        internal Material pbrBrickMasonry;
        internal Material pbrStructuralSteel;
        internal Material pbrDiamondPlate;
        internal Material pbrRustMetal;
        internal Material pbrCorrugatedRoof;
        internal Material pbrCorrugatedRed;
        internal Material pbrCorrugatedBlue;
        internal Material pbrCorrugatedOlive;
        internal Material pbrTimberPlank;
        internal Material pbrCrateWood;
        internal Material pbrCarbonTactical;
        internal Material pbrRubberTrap;
        internal Material pbrMetalGrate;
        internal Material pbrToxicSludge;
        internal Material pbrBarrelRed;
        internal Material pbrHazardChevron;
        internal Material pbrGraffitiWall;
        internal Material pbrBarrierConcrete;
        internal Material pbrScorchedEarth;
        internal Material pbrDesertAdobe;

        readonly string _matFolder;
        readonly List<string> _log;
        readonly List<string> _dirtyImports = new List<string>();

        internal HangoutWorldFlintPbr(string matFolder, List<string> log)
        {
            _matFolder = matFolder;
            _log = log;
            BuildAll();
        }

        void BuildAll()
        {
            Directory.CreateDirectory(FlintTexDir);
            StageFlintMaps();
            FlushImports();

            // Shared already-imported project maps + newly staged Flint PBR channels.
            var metalColor = Tex(WpTex + "Metal055B/Metal055B_2K-JPG_Color.jpg");
            var metalNorm = Normal(WpTex + "Metal055B/Metal055B_2K-JPG_NormalGL.jpg");
            var metalMask = PackMetallicGloss("Metal055B",
                FlintTexDir + "/Metal055B_Metalness.jpg",
                FlintTexDir + "/Metal055B_Roughness.jpg");

            var steelColor = Tex(WpTex + "Steel001/Steel001_1K-JPG_Color.jpg");
            var steelNorm = Normal(WpTex + "Steel001/Steel001_1K-JPG_NormalGL.jpg");
            var steelAo = LinearTex(FlintTexDir + "/Steel001_AO.jpg");
            var steelMask = PackMetallicGloss("Steel001", null, FlintTexDir + "/Steel001_Roughness.jpg", metallicFallback: 215);

            var sheetColor = Tex(WpTex + "SheetMetal002/SheetMetal002_1K-JPG_Color.jpg");
            var sheetNorm = Normal(WpTex + "SheetMetal002/SheetMetal002_1K-JPG_NormalGL.jpg");
            var sheetMask = PackMetallicGloss("SheetMetal002",
                FlintTexDir + "/SheetMetal002_Metalness.jpg",
                FlintTexDir + "/SheetMetal002_Roughness.jpg");

            var rustColor = Tex(WpTex + "Rust001/Rust001_1K-JPG_Color.jpg");
            var rustNorm = Normal(WpTex + "Rust001/Rust001_1K-JPG_NormalGL.jpg");
            var rustAo = LinearTex(WpTex + "Rust001/Rust001_1K-JPG_AmbientOcclusion.jpg");
            var rustMask = Tex(WpTex + "Rust001/Rust001_MetallicSmoothness.png");

            var conc01Color = Tex(WpTex + "Concrete001/Concrete001_1K-JPG_Color.jpg");
            var conc01Norm = Normal(WpTex + "Concrete001/Concrete001_1K-JPG_NormalGL.jpg");
            var conc35Color = Tex(WpTex + "Concrete035/Concrete035_1K-JPG_Color.jpg");
            var conc35Norm = Normal(WpTex + "Concrete035/Concrete035_1K-JPG_NormalGL.jpg");
            var conc35Mask = PackMetallicGloss("Concrete035", null, FlintTexDir + "/Concrete035_Roughness.jpg", metallicFallback: 0);

            var brickColor = Tex(WpTex + "Bricks002/Bricks002_1K-JPG_Color.jpg");
            var brickNorm = Normal(WpTex + "Bricks002/Bricks002_1K-JPG_NormalGL.jpg");
            var brickMask = PackMetallicGloss("Bricks002", null, FlintTexDir + "/Bricks002_Roughness.jpg", metallicFallback: 0);

            var woodColor = Tex(WpTex + "WoodFloor054/WoodFloor054_2K-JPG_Color.jpg");
            var woodNorm = Normal(WpTex + "WoodFloor054/WoodFloor054_2K-JPG_NormalGL.jpg");
            var crateColor = Tex(ClTex + "Flint_Wood095_Color.jpg");
            var crateNorm = Normal(ClTex + "Flint_Wood095_Normal.jpg");

            var asphaltColor = Tex(EnvTex + "WeatheredAsphalt/WeatheredAsphalt_BaseColor.png");
            var asphaltNorm = Normal(EnvTex + "WeatheredAsphalt/Asphalt001_1K-JPG_NormalGL.jpg");

            // Newly staged Flint PBR & Realistic packs + height-derived normals for Flint Realistic reliefs.
            var carbonColor = Tex(FlintTexDir + "/CarbonFiber_Color.jpg");
            var carbonNorm = Normal(FlintTexDir + "/CarbonFiber_Normal.jpg");
            var carbonAo = LinearTex(FlintTexDir + "/CarbonFiber_AO.jpg");
            var carbonMask = PackMetallicGloss("CarbonFiber", null, FlintTexDir + "/CarbonFiber_Roughness.jpg", metallicFallback: 32);

            var rubberColor = Tex(FlintTexDir + "/Rubber_Color.jpg");
            var rubberNorm = Normal(FlintTexDir + "/Rubber_Normal.jpg");
            var rubberAo = LinearTex(FlintTexDir + "/Rubber_AO.jpg");
            var rubberMask = PackMetallicGloss("Rubber", null, FlintTexDir + "/Rubber_Roughness.jpg", metallicFallback: 0);

            var toxicColor = Tex(FlintTexDir + "/ToxicSludge_Color.jpg");
            var toxicNorm = Normal(FlintTexDir + "/ToxicSludge_Normal.jpg");
            var toxicAo = LinearTex(FlintTexDir + "/ToxicSludge_AO.jpg");
            var toxicMask = PackMetallicGloss("ToxicSludge", null, FlintTexDir + "/ToxicSludge_Roughness.jpg", metallicFallback: 0);

            var corrTex = Tex(FlintTexDir + "/realistic_corrugated_metal.png");
            var corrNorm = NormalFromHeight("CorrugatedMetal", FlintTexDir + "/realistic_corrugated_metal.png", 4.2f);
            var grateTex = Tex(FlintTexDir + "/realistic_metal_grate.png");
            var grateNorm = NormalFromHeight("MetalGrate", FlintTexDir + "/realistic_metal_grate.png", 4.5f);
            var graffitiTex = Tex(FlintTexDir + "/realistic_graffiti_wall.png");
            var barrierTex = Tex(FlintTexDir + "/realistic_barrier.png");
            var scorchedTex = Tex(FlintTexDir + "/realistic_scorched_earth.png");
            var hazardTex = HazardChevronTexture();

            // Build full 4-map Flint PBR Materials.
            pbrTarmac = CreatePbr("PBR_CombatTarmac", new Color(.36f, .37f, .39f), .04f, .24f, asphaltColor, asphaltNorm, null, null, 0.35f, 0.9f);
            pbrConcreteApron = CreatePbr("PBR_ConcreteApron", new Color(.66f, .65f, .62f), 0f, .26f, conc01Color, conc01Norm, null, conc35Mask, 0.45f, 1.0f);
            pbrConcreteBunker = CreatePbr("PBR_ConcreteBunker", new Color(.52f, .53f, .51f), 0f, .28f, conc35Color, conc35Norm, null, conc35Mask, 0.42f, 1.15f);
            pbrBrickMasonry = CreatePbr("PBR_BrickMasonry", new Color(.72f, .54f, .46f), 0f, .25f, brickColor, brickNorm, null, brickMask, 0.6f, 1.15f);

            pbrStructuralSteel = CreatePbr("PBR_StructuralSteel", new Color(.46f, .49f, .53f), .86f, .48f, metalColor, metalNorm, null, metalMask, 0.65f, 1.1f);
            pbrDiamondPlate = CreatePbr("PBR_DiamondPlate", new Color(.64f, .67f, .70f), .90f, .58f, steelColor, steelNorm, steelAo, steelMask, 1.0f, 1.1f);
            pbrRustMetal = CreatePbr("PBR_RustMetal", new Color(.72f, .58f, .50f), .58f, .34f, rustColor, rustNorm, rustAo, rustMask, 0.8f, 1.1f);

            pbrCorrugatedRoof = CreatePbr("PBR_CorrugatedRoof", new Color(.64f, .68f, .72f), .82f, .52f, corrTex ?? sheetColor, corrNorm ?? sheetNorm, null, sheetMask, 0.75f, 1.35f);
            pbrCorrugatedRed = CreatePbr("PBR_CorrugatedRed", new Color(.62f, .19f, .15f), .38f, .42f, corrTex ?? sheetColor, corrNorm ?? metalNorm, null, sheetMask, 0.55f, 1.35f);
            pbrCorrugatedBlue = CreatePbr("PBR_CorrugatedBlue", new Color(.22f, .34f, .48f), .42f, .44f, corrTex ?? sheetColor, corrNorm ?? metalNorm, null, sheetMask, 0.55f, 1.35f);
            pbrCorrugatedOlive = CreatePbr("PBR_CorrugatedOlive", new Color(.34f, .40f, .28f), .36f, .38f, corrTex ?? sheetColor, corrNorm ?? metalNorm, null, sheetMask, 0.55f, 1.35f);

            pbrTimberPlank = CreatePbr("PBR_TimberPlank", new Color(.70f, .56f, .42f), 0f, .30f, woodColor, woodNorm, null, null, 0.65f, 1.1f);
            pbrCrateWood = CreatePbr("PBR_CrateWood", new Color(.78f, .64f, .45f), 0f, .32f, crateColor, crateNorm, null, null, 0.9f, 1.0f);
            pbrCarbonTactical = CreatePbr("PBR_CarbonTactical", new Color(.48f, .52f, .58f), .18f, .62f, carbonColor, carbonNorm, carbonAo, carbonMask, 1.2f, 1.1f);
            pbrRubberTrap = CreatePbr("PBR_RubberTrap", new Color(.45f, .46f, .48f), 0f, .30f, rubberColor, rubberNorm, rubberAo, rubberMask, 0.9f, 1.25f);
            pbrMetalGrate = CreatePbr("PBR_MetalGrate", new Color(.70f, .73f, .76f), .88f, .55f, grateTex ?? steelColor, grateNorm ?? steelNorm, steelAo, steelMask, 1.2f, 1.35f);

            pbrToxicSludge = CreatePbr("PBR_ToxicSludge", new Color(.55f, .92f, .35f), .05f, .82f, toxicColor, toxicNorm, toxicAo, toxicMask, 0.55f, 1.2f,
                emission: new Color(.14f, .58f, .08f), emissionMap: toxicColor);

            pbrBarrelRed = CreatePbr("PBR_BarrelRed", new Color(.88f, .16f, .10f), .45f, .54f, metalColor, metalNorm, null, metalMask, 1.0f, 1.1f,
                emission: new Color(.08f, .01f, .01f));
            pbrHazardChevron = CreatePbr("PBR_HazardChevron", Color.white, .25f, .55f, hazardTex, steelNorm, null, steelMask, 1.0f, 0.85f);

            pbrGraffitiWall = CreatePbr("PBR_GraffitiWall", new Color(.72f, .72f, .70f), 0f, .22f, graffitiTex ?? conc35Color, conc35Norm, null, conc35Mask, 0.25f, 1.0f);
            pbrBarrierConcrete = CreatePbr("PBR_BarrierConcrete", new Color(.78f, .77f, .74f), 0f, .24f, barrierTex ?? conc01Color, conc01Norm, null, conc35Mask, 0.4f, 1.05f);
            pbrScorchedEarth = CreatePbr("PBR_ScorchedEarth", new Color(.48f, .44f, .40f), 0f, .18f, scorchedTex ?? conc35Color, Normal(WpTex + "Rock022/Rock022_1K-JPG_NormalGL.jpg"), null, null, 0.45f, 1.0f);

            var plaster = Tex(WpTex + "Plaster001/Plaster001_1K-JPG_Color.jpg");
            pbrDesertAdobe = CreatePbr("PBR_DesertAdobe", new Color(.76f, .52f, .34f), 0f, .20f, plaster, conc35Norm, null, conc35Mask, 0.5f, 0.9f);
        }

        void StageFlintMaps()
        {
            if (!Directory.Exists(FlintPackageTextures))
            {
                _log.Add("INFO Flint package checkout not found at " + FlintPackageTextures + "; using existing project textures");
                return;
            }
            var copies = new (string srcRel, string dstFile)[]
            {
                ("PBR/Metal055B/Metal055B_2K-JPG_Metalness.jpg", "Metal055B_Metalness.jpg"),
                ("PBR/Metal055B/Metal055B_2K-JPG_Roughness.jpg", "Metal055B_Roughness.jpg"),
                ("PBR/Steel001/Steel001_1K-JPG_AmbientOcclusion.jpg", "Steel001_AO.jpg"),
                ("PBR/Steel001/Steel001_1K-JPG_Roughness.jpg", "Steel001_Roughness.jpg"),
                ("PBR/SheetMetal002/SheetMetal002_1K-JPG_Metalness.jpg", "SheetMetal002_Metalness.jpg"),
                ("PBR/SheetMetal002/SheetMetal002_1K-JPG_Roughness.jpg", "SheetMetal002_Roughness.jpg"),
                ("PBR/Concrete035/Concrete035_1K-JPG_Roughness.jpg", "Concrete035_Roughness.jpg"),
                ("PBR/Bricks002/Bricks002_1K-JPG_Roughness.jpg", "Bricks002_Roughness.jpg"),
                ("PBR/AIGenCarbonFiber001/AIGenCarbonFiber001_1K-JPG_Color.jpg", "CarbonFiber_Color.jpg"),
                ("PBR/AIGenCarbonFiber001/AIGenCarbonFiber001_1K-JPG_NormalGL.jpg", "CarbonFiber_Normal.jpg"),
                ("PBR/AIGenCarbonFiber001/AIGenCarbonFiber001_1K-JPG_AmbientOcclusion.jpg", "CarbonFiber_AO.jpg"),
                ("PBR/AIGenCarbonFiber001/AIGenCarbonFiber001_1K-JPG_Roughness.jpg", "CarbonFiber_Roughness.jpg"),
                ("PBR/AIGenRubber001/AIGenRubber001_1K-JPG_Color.jpg", "Rubber_Color.jpg"),
                ("PBR/AIGenRubber001/AIGenRubber001_1K-JPG_NormalGL.jpg", "Rubber_Normal.jpg"),
                ("PBR/AIGenRubber001/AIGenRubber001_1K-JPG_AmbientOcclusion.jpg", "Rubber_AO.jpg"),
                ("PBR/AIGenRubber001/AIGenRubber001_1K-JPG_Roughness.jpg", "Rubber_Roughness.jpg"),
                ("PBR/ToxicSludge001/ToxicSludge001_1K-JPG_Color.jpg", "ToxicSludge_Color.jpg"),
                ("PBR/ToxicSludge001/ToxicSludge001_1K-JPG_NormalGL.jpg", "ToxicSludge_Normal.jpg"),
                ("PBR/ToxicSludge001/ToxicSludge001_1K-JPG_AmbientOcclusion.jpg", "ToxicSludge_AO.jpg"),
                ("PBR/ToxicSludge001/ToxicSludge001_1K-JPG_Roughness.jpg", "ToxicSludge_Roughness.jpg"),
                ("Realistic/realistic_corrugated_metal.png", "realistic_corrugated_metal.png"),
                ("Realistic/realistic_metal_grate.png", "realistic_metal_grate.png"),
                ("Realistic/realistic_graffiti_wall.png", "realistic_graffiti_wall.png"),
                ("Realistic/realistic_barrier.png", "realistic_barrier.png"),
                ("Realistic/realistic_scorched_earth.png", "realistic_scorched_earth.png"),
            };

            string projRoot = Directory.GetParent(Application.dataPath).FullName;
            foreach (var (srcRel, dstFile) in copies)
            {
                string src = Path.Combine(FlintPackageTextures, srcRel.Replace('/', Path.DirectorySeparatorChar));
                if (!File.Exists(src)) continue;
                string assetPath = FlintTexDir + "/" + dstFile;
                string dst = Path.Combine(projRoot, assetPath.Replace('/', Path.DirectorySeparatorChar));
                if (!File.Exists(dst))
                {
                    File.Copy(src, dst, false);
                    _dirtyImports.Add(assetPath);
                }
            }
        }

        void FlushImports()
        {
            if (_dirtyImports.Count == 0) return;
            foreach (var p in _dirtyImports)
                AssetDatabase.ImportAsset(p, ImportAssetOptions.ForceSynchronousImport);
            foreach (var p in _dirtyImports)
            {
                if (!(AssetImporter.GetAtPath(p) is TextureImporter ti)) continue;
                bool normal = p.EndsWith("_Normal.jpg", StringComparison.OrdinalIgnoreCase);
                bool linear = normal || p.Contains("Roughness") || p.Contains("Metalness") || p.Contains("_AO");
                bool dirty = false;
                if (normal && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; dirty = true; }
                if (linear && ti.sRGBTexture) { ti.sRGBTexture = false; dirty = true; }
                if (!ti.mipmapEnabled) { ti.mipmapEnabled = true; dirty = true; }
                if (ti.maxTextureSize > 1024) { ti.maxTextureSize = 1024; dirty = true; }
                if (dirty) ti.SaveAndReimport();
            }
            _dirtyImports.Clear();
        }

        Texture2D Tex(string path) => AssetDatabase.LoadAssetAtPath<Texture2D>(path);

        Texture2D LinearTex(string path)
        {
            if (AssetImporter.GetAtPath(path) is TextureImporter ti && ti.sRGBTexture)
            {
                ti.sRGBTexture = false;
                ti.SaveAndReimport();
            }
            return Tex(path);
        }

        Texture2D Normal(string path)
        {
            if (AssetImporter.GetAtPath(path) is TextureImporter ti && ti.textureType != TextureImporterType.NormalMap)
            {
                ti.textureType = TextureImporterType.NormalMap;
                ti.SaveAndReimport();
            }
            return Tex(path);
        }

        Texture2D PackMetallicGloss(string id, string metalPath, string roughPath, byte metallicFallback = 0)
        {
            string outAsset = FlintTexDir + "/Packed_" + id + "_MetallicGloss.png";
            var existing = Tex(outAsset);
            if (existing != null) return existing;

            Texture2D metal = !string.IsNullOrEmpty(metalPath) ? LinearTex(metalPath) : null;
            Texture2D rough = !string.IsNullOrEmpty(roughPath) ? LinearTex(roughPath) : null;
            if (metal == null && rough == null) return null;

            int w = Mathf.Min(512, Mathf.Max(metal != null ? metal.width : 4, rough != null ? rough.width : 4));
            int h = Mathf.Min(512, Mathf.Max(metal != null ? metal.height : 4, rough != null ? rough.height : 4));
            Color32[] mp = BlitReadLinear(metal, w, h);
            Color32[] rp = BlitReadLinear(rough, w, h);
            var px = new Color32[w * h];
            for (int i = 0; i < px.Length; i++)
            {
                byte m = mp != null ? mp[i].r : metallicFallback;
                byte r = rp != null ? rp[i].r : (byte)160;
                px[i] = new Color32(m, m, m, (byte)(255 - r));
            }
            return SaveTexturePng(outAsset, w, h, px, isLinear: true, isNormal: false, hasAlpha: true);
        }

        Texture2D NormalFromHeight(string id, string sourcePath, float strength)
        {
            string outAsset = FlintTexDir + "/Derived_" + id + "_Normal.png";
            var existing = Tex(outAsset);
            if (existing != null) return Normal(outAsset);

            var src = Tex(sourcePath);
            if (src == null) return null;
            const int size = 512;
            Color32[] srcPx = BlitReadLinear(src, size, size);
            var px = new Color32[size * size];
            float H(int x, int y)
            {
                var c = srcPx[((y + size) % size) * size + ((x + size) % size)];
                return (c.r + c.g + c.b) / (3f * 255f);
            }
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (H(x + 1, y) - H(x - 1, y)) * strength;
                    float dy = (H(x, y + 1) - H(x, y - 1)) * strength;
                    var n = new Vector3(-dx, -dy, 1f).normalized;
                    px[y * size + x] = new Color32(
                        (byte)Mathf.Clamp(Mathf.RoundToInt((n.x * .5f + .5f) * 255f), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt((n.y * .5f + .5f) * 255f), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt((n.z * .5f + .5f) * 255f), 0, 255),
                        255);
                }
            }
            return SaveTexturePng(outAsset, size, size, px, isLinear: true, isNormal: true, hasAlpha: false);
        }

        Texture2D HazardChevronTexture()
        {
            string outAsset = FlintTexDir + "/Flint_HazardChevron.png";
            var existing = Tex(outAsset);
            if (existing != null) return existing;

            const int size = 256;
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int band = ((x + y) / 32) & 1;
                    byte noise = (byte)(((x * 37 ^ y * 17) & 7) - 3);
                    if (band == 0)
                        px[y * size + x] = new Color32((byte)(212 + noise), (byte)(156 + noise), 18, 255);
                    else
                        px[y * size + x] = new Color32((byte)(24 + noise), (byte)(24 + noise), (byte)(26 + noise), 255);
                }
            }
            return SaveTexturePng(outAsset, size, size, px, isLinear: false, isNormal: false, hasAlpha: false);
        }

        static Color32[] BlitReadLinear(Texture2D source, int width, int height)
        {
            if (source == null) return null;
            var prev = RenderTexture.active;
            var rt = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            try
            {
                Graphics.Blit(source, rt);
                RenderTexture.active = rt;
                var tmp = new Texture2D(width, height, TextureFormat.RGBA32, false, true);
                tmp.ReadPixels(new Rect(0f, 0f, width, height), 0, 0);
                tmp.Apply(false, false);
                var data = tmp.GetPixels32();
                UnityEngine.Object.DestroyImmediate(tmp);
                return data;
            }
            finally
            {
                RenderTexture.active = prev;
                RenderTexture.ReleaseTemporary(rt);
            }
        }

        static Texture2D SaveTexturePng(string assetPath, int w, int h, Color32[] px, bool isLinear, bool isNormal, bool hasAlpha)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, isLinear);
            try
            {
                tex.SetPixels32(px);
                tex.Apply(false, false);
                string projRoot = Directory.GetParent(Application.dataPath).FullName;
                File.WriteAllBytes(Path.Combine(projRoot, assetPath.Replace('/', Path.DirectorySeparatorChar)), tex.EncodeToPNG());
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(tex);
            }
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
            if (AssetImporter.GetAtPath(assetPath) is TextureImporter ti)
            {
                ti.sRGBTexture = !isLinear;
                ti.textureType = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                ti.alphaSource = hasAlpha ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
                ti.wrapMode = TextureWrapMode.Repeat;
                ti.mipmapEnabled = true;
                ti.textureCompression = TextureImporterCompression.Compressed;
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        Material CreatePbr(string name, Color tint, float metallic, float smoothness,
            Texture albedo, Texture normal, Texture occlusion, Texture metallicGloss,
            float tiling, float normalScale, Color? emission = null, Texture emissionMap = null)
        {
            string path = _matFolder + "/HW_" + name + ".mat";
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(lit); AssetDatabase.CreateAsset(m, path); }
            m.shader = lit;
            var scale = Vector2.one * tiling;

            m.SetColor("_BaseColor", tint);
            m.SetTexture("_BaseMap", albedo);
            m.SetTextureScale("_BaseMap", scale);

            m.SetFloat("_Metallic", metallic);
            m.SetFloat("_Smoothness", smoothness);

            if (metallicGloss != null)
            {
                m.SetTexture("_MetallicGlossMap", metallicGloss);
                m.SetTextureScale("_MetallicGlossMap", scale);
                m.EnableKeyword("_METALLICSPECGLOSSMAP");
            }
            else
            {
                m.SetTexture("_MetallicGlossMap", null);
                m.DisableKeyword("_METALLICSPECGLOSSMAP");
            }

            if (normal != null)
            {
                m.SetTexture("_BumpMap", normal);
                m.SetTextureScale("_BumpMap", scale);
                m.SetFloat("_BumpScale", normalScale);
                m.EnableKeyword("_NORMALMAP");
            }
            else
            {
                m.SetTexture("_BumpMap", null);
                m.DisableKeyword("_NORMALMAP");
            }

            if (occlusion != null)
            {
                m.SetTexture("_OcclusionMap", occlusion);
                m.SetTextureScale("_OcclusionMap", scale);
                m.SetFloat("_OcclusionStrength", 1f);
            }
            else
            {
                m.SetTexture("_OcclusionMap", null);
                m.SetFloat("_OcclusionStrength", 0f);
            }

            if (emission.HasValue)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emission.Value);
                m.SetTexture("_EmissionMap", emissionMap);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            else
            {
                m.DisableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", Color.black);
                m.SetTexture("_EmissionMap", null);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            }

            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>
        /// Safely instantiates a Flint GLB prop anchored cleanly by its bottom bounding plane at <paramref name="groundPos"/>.
        /// Strips any Light components to protect the world light budget and normalizes optional height.
        /// </summary>
        internal GameObject SpawnFlintProp(string glbName, Transform parent, Vector3 groundPos, float yaw,
            float targetHeight = -1f, bool collide = true, Material overrideMat = null)
        {
            string path = FlintPropsDir + glbName + ".glb";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null)
            {
                _log.Add("WARN missing FlintProp " + path);
                return null;
            }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            go.name = "FlintProp_" + glbName;
            go.transform.SetPositionAndRotation(groundPos, Quaternion.Euler(0f, yaw, 0f));

            foreach (var l in go.GetComponentsInChildren<Light>(true)) UnityEngine.Object.DestroyImmediate(l);
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) UnityEngine.Object.DestroyImmediate(c);
            foreach (var g in go.GetComponentsInChildren<LODGroup>(true).Skip(1)) UnityEngine.Object.DestroyImmediate(g);
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                r.gameObject.isStatic = true;
                if (overrideMat != null)
                    r.sharedMaterials = Enumerable.Repeat(overrideMat, r.sharedMaterials.Length).ToArray();
            }
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.isStatic = true;

            Physics.SyncTransforms();
            var b = MeasureBounds(go.transform);
            if (targetHeight > 0f && b.size.y > 0.001f)
            {
                float s = targetHeight / b.size.y;
                go.transform.localScale = Vector3.one * s;
                Physics.SyncTransforms();
                b = MeasureBounds(go.transform);
            }
            // Snap bottom flush to requested floor elevation.
            float liftY = groundPos.y - b.min.y;
            go.transform.position = new Vector3(groundPos.x, groundPos.y + liftY, groundPos.z);

            if (collide && b.size.sqrMagnitude > 0.001f)
            {
                var col = go.AddComponent<BoxCollider>();
                col.center = go.transform.InverseTransformPoint(b.center + Vector3.up * liftY);
                float invS = 1f / Mathf.Max(go.transform.localScale.y, 0.001f);
                col.size = b.size * invS;
            }
            return go;
        }

        static Bounds MeasureBounds(Transform root)
        {
            bool any = false;
            var b = new Bounds(root.position, Vector3.zero);
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (!any) { b = r.bounds; any = true; }
                else b.Encapsulate(r.bounds);
            }
            return b;
        }
    }
}
#endif
