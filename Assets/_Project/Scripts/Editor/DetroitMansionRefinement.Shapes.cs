#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using ProjectHollywood.Editor.FreakwoodHills;
using UnityEditor;
using UnityEngine;

namespace ProjectHollywood.Editor
{
    public static partial class DetroitMansionRefinement
    {
        public const string RefinedRootName = "27 Mansion refinement 2026-11-12 — architectural rooms, corridors and lighting";
        const string AssetRoot = "Assets/_Project/MansionRefinement20261112";
        const string MeshAssetDir = AssetRoot + "/Meshes";
        const string MatAssetDir = AssetRoot + "/Materials";
        const string ProbeAssetDir = AssetRoot + "/Reflections";

        struct MaterialPalette
        {
            public Material Plaster;
            public Material PlasterAccent;
            public Material Ceiling;
            public Material Oak;
            public Material DarkOak;
            public Material SatinCharcoal;
            public Material Bronze;
            public Material Travertine;
            public Material BathCeramic;
            public Material LinenFabric;
            public Material DiffuserWarm;
        }

        static MaterialPalette BuildPalette()
        {
            Directory.CreateDirectory(MeshAssetDir);
            Directory.CreateDirectory(MatAssetDir);
            Directory.CreateDirectory(ProbeAssetDir);

            Material Load(string path) => AssetDatabase.LoadAssetAtPath<Material>(path);

            Material CloneOrUpdate(string name, string srcPath, Color baseColor, float smoothness, float metallic, float bumpScale, bool clearMap = false, bool emissive = false, Color emissionColor = default)
            {
                string path = $"{MatAssetDir}/{name}.mat";
                var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (!mat)
                {
                    var src = Load(srcPath) ?? new Material(Shader.Find("Universal Render Pipeline/Lit"));
                    mat = new Material(src) { name = name, enableInstancing = true };
                    AssetDatabase.CreateAsset(mat, path);
                }
                if (clearMap)
                {
                    mat.SetTexture("_BaseMap", null);
                    mat.SetTexture("_OcclusionMap", null);
                    mat.DisableKeyword("_OCCLUSIONMAP");
                    mat.SetTexture("_BumpMap", null);
                    mat.DisableKeyword("_NORMALMAP");
                }
                mat.SetColor("_BaseColor", baseColor);
                mat.SetFloat("_Smoothness", smoothness);
                if (metallic >= 0f)
                {
                    mat.SetTexture("_MetallicGlossMap", null);
                    mat.DisableKeyword("_METALLICSPECGLOSSMAP");
                    mat.SetFloat("_Metallic", metallic);
                }
                if (bumpScale >= 0f) mat.SetFloat("_BumpScale", bumpScale);
                if (emissive)
                {
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", emissionColor);
                    mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                }
                else
                {
                    mat.DisableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", Color.black);
                }
                EditorUtility.SetDirty(mat);
                return mat;
            }

            const string luxMat = "Assets/_Project/MansionLuxury20261019/Materials";
            const string detMat = "Assets/_Project/MansionLuxuryDetail20261019/Materials";
            var fhPlaster = Load("Assets/_Project/FreakwoodHills/Generated/Materials/FH_InteriorPlaster.mat");
            Texture plasterBase = fhPlaster && fhPlaster.HasProperty("_BaseMap") ? fhPlaster.GetTexture("_BaseMap") : null;
            Texture plasterBump = fhPlaster && fhPlaster.HasProperty("_BumpMap") ? fhPlaster.GetTexture("_BumpMap") : null;

            Material plaster = CloneOrUpdate("Refined_WarmPlaster", $"{luxMat}/Warm gallery plaster - Flint Plaster001.mat", new Color(0.86f, 0.82f, 0.76f), 0.18f, 0f, 0.22f, clearMap: false);
            Material plasterAccent = CloneOrUpdate("Refined_PanelPlaster", $"{luxMat}/Warm gallery plaster - Flint Plaster001.mat", new Color(0.77f, 0.73f, 0.67f), 0.20f, 0f, 0.22f, clearMap: false);
            Material ceiling = CloneOrUpdate("Refined_IvoryCeiling", $"{luxMat}/Quiet ivory ceiling - Flint Plaster001.mat", new Color(0.87f, 0.84f, 0.78f), 0.08f, 0f, 0.14f, clearMap: false);
            foreach (var pm in new[] { plaster, plasterAccent, ceiling })
            {
                if (!pm) continue;
                if (plasterBase && (!pm.HasProperty("_BaseMap") || !pm.GetTexture("_BaseMap"))) pm.SetTexture("_BaseMap", plasterBase);
                if (plasterBump && (!pm.HasProperty("_BumpMap") || !pm.GetTexture("_BumpMap"))) pm.SetTexture("_BumpMap", plasterBump);
                if (pm.HasProperty("_BumpMap") && pm.GetTexture("_BumpMap")) pm.EnableKeyword("_NORMALMAP");
                EditorUtility.SetDirty(pm);
            }

            return new MaterialPalette
            {
                Plaster = plaster,
                PlasterAccent = plasterAccent,
                Ceiling = ceiling,
                Oak = Load($"{luxMat}/Smoked oak joinery - generated oak and Flint Wood095.mat") ?? CloneOrUpdate("Refined_Oak", $"{luxMat}/Warm gallery plaster - Flint Plaster001.mat", new Color(0.45f, 0.34f, 0.23f), 0.42f, 0f, 0.12f),
                DarkOak = CloneOrUpdate("Refined_DarkWalnutOak", $"{luxMat}/Smoked oak joinery - generated oak and Flint Wood095.mat", new Color(0.32f, 0.23f, 0.16f), 0.44f, 0f, 0.12f),
                SatinCharcoal = CloneOrUpdate("Refined_SatinCharcoal", $"{luxMat}/Charcoal satin cabinetry - Flint Plaster001.mat", new Color(0.18f, 0.18f, 0.17f), 0.42f, 0.05f, 0.03f, clearMap: true),
                Bronze = CloneOrUpdate("Refined_DarkBronze", $"{luxMat}/Brushed champagne accents.mat", new Color(0.30f, 0.25f, 0.18f), 0.58f, 0.85f, 0.02f, clearMap: true),
                Travertine = Load($"{detMat}/Warm honed spa stone - Flint Porcelain001.mat") ?? CloneOrUpdate("Refined_Travertine", $"{luxMat}/Honed ivory stone - Flint Porcelain001.mat", new Color(0.68f, 0.64f, 0.58f), 0.22f, 0f, 0.05f, clearMap: true),
                BathCeramic = CloneOrUpdate("Refined_BathCeramic", $"{luxMat}/Honed ivory stone - Flint Porcelain001.mat", new Color(0.86f, 0.84f, 0.80f), 0.52f, 0f, 0.02f, clearMap: true),
                LinenFabric = Load($"{luxMat}/Ivory tailored upholstery - Flint Fabric076.mat"),
                DiffuserWarm = CloneOrUpdate("Refined_SoftWarmSconce", $"{luxMat}/Warm architectural diffuser.mat", new Color(1.0f, 0.90f, 0.74f), 0.20f, 0f, 0f, clearMap: true, emissive: true, emissionColor: new Color(1.15f, 0.88f, 0.56f))
            };
        }

        public static void EnsureTexturedPlasterMaterials() => BuildPalette();

        const string BoxMeshLibPath = MeshAssetDir + "/RefinedBoxMeshes.asset";
        static Dictionary<string, Mesh> _boxMeshCache;

        public static Mesh GetOrCreateBoxUVMesh(Vector3 size, float tileMeters = 2.5f)
        {
            if (_boxMeshCache == null)
            {
                _boxMeshCache = new Dictionary<string, Mesh>(StringComparer.Ordinal);
                foreach (var obj in AssetDatabase.LoadAllAssetsAtPath(BoxMeshLibPath))
                    if (obj is Mesh m) _boxMeshCache[m.name] = m;
            }
            float sx = Mathf.Max(0.01f, Mathf.Abs(size.x));
            float sy = Mathf.Max(0.01f, Mathf.Abs(size.y));
            float sz = Mathf.Max(0.01f, Mathf.Abs(size.z));
            int kx = Mathf.RoundToInt(sx * 100f);
            int ky = Mathf.RoundToInt(sy * 100f);
            int kz = Mathf.RoundToInt(sz * 100f);
            string key = $"BoxUV_{kx}_{ky}_{kz}";
            if (_boxMeshCache.TryGetValue(key, out var cached) && cached) return cached;

            float ux = sx / tileMeters, uy = sy / tileMeters, uz = sz / tileMeters;
            var verts = new Vector3[]
            {
                // +Z
                new(-0.5f,-0.5f, 0.5f), new( 0.5f,-0.5f, 0.5f), new( 0.5f, 0.5f, 0.5f), new(-0.5f, 0.5f, 0.5f),
                // -Z
                new( 0.5f,-0.5f,-0.5f), new(-0.5f,-0.5f,-0.5f), new(-0.5f, 0.5f,-0.5f), new( 0.5f, 0.5f,-0.5f),
                // +X
                new( 0.5f,-0.5f, 0.5f), new( 0.5f,-0.5f,-0.5f), new( 0.5f, 0.5f,-0.5f), new( 0.5f, 0.5f, 0.5f),
                // -X
                new(-0.5f,-0.5f,-0.5f), new(-0.5f,-0.5f, 0.5f), new(-0.5f, 0.5f, 0.5f), new(-0.5f, 0.5f,-0.5f),
                // +Y
                new(-0.5f, 0.5f, 0.5f), new( 0.5f, 0.5f, 0.5f), new( 0.5f, 0.5f,-0.5f), new(-0.5f, 0.5f,-0.5f),
                // -Y
                new(-0.5f,-0.5f,-0.5f), new( 0.5f,-0.5f,-0.5f), new( 0.5f,-0.5f, 0.5f), new(-0.5f,-0.5f, 0.5f),
            };
            var uvs = new Vector2[]
            {
                new(0,0), new(ux,0), new(ux,uy), new(0,uy),
                new(0,0), new(ux,0), new(ux,uy), new(0,uy),
                new(0,0), new(uz,0), new(uz,uy), new(0,uy),
                new(0,0), new(uz,0), new(uz,uy), new(0,uy),
                new(0,0), new(ux,0), new(ux,uz), new(0,uz),
                new(0,0), new(ux,0), new(ux,uz), new(0,uz),
            };
            var tris = new[]
            {
                 0, 1, 2,  0, 2, 3,
                 4, 5, 6,  4, 6, 7,
                 8, 9,10,  8,10,11,
                12,13,14, 12,14,15,
                16,17,18, 16,18,19,
                20,21,22, 20,22,23,
            };
            var mesh = new Mesh { name = key, vertices = verts, uv = uvs, triangles = tris };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();

            Directory.CreateDirectory(MeshAssetDir);
            if (!File.Exists(BoxMeshLibPath))
                AssetDatabase.CreateAsset(mesh, BoxMeshLibPath);
            else
                AssetDatabase.AddObjectToAsset(mesh, BoxMeshLibPath);
            _boxMeshCache[key] = mesh;
            return mesh;
        }

        static GameObject CreateBox(Transform parent, string name, Vector3 worldPos, Vector3 size, Material mat, bool withCollider = true)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = worldPos;
            go.transform.localScale = size;
            go.isStatic = true;
            go.AddComponent<MeshFilter>().sharedMesh = GetOrCreateBoxUVMesh(size);
            var r = go.AddComponent<MeshRenderer>();
            if (mat) r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            r.receiveShadows = true;
            if (withCollider) go.AddComponent<BoxCollider>();
            return go;
        }

        static GameObject CreateTrimBox(Transform parent, string name, Vector3 worldPos, Vector3 size, Material mat)
            => CreateBox(parent, name, worldPos, size, mat, withCollider: false);

        static void EmitGeoSet(Transform parent, string prefix, GeoSet set)
        {
            int idx = 0;
            foreach (var kv in set.parts)
            {
                if (kv.Value.Empty) continue;
                string safeMat = kv.Key.name.Replace(" ", "_").Replace("•", "_").Replace("-", "_");
                string mName = $"{prefix}_{idx++}_{safeMat}";
                string mPath = $"{MeshAssetDir}/{mName}.asset";
                var old = AssetDatabase.LoadAssetAtPath<Mesh>(mPath);
                if (old) AssetDatabase.DeleteAsset(mPath);
                var mesh = kv.Value.ToMesh(mName);
                AssetDatabase.CreateAsset(mesh, mPath);

                var go = new GameObject(mName);
                go.transform.SetParent(parent, false);
                go.isStatic = true;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = kv.Key;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                mr.receiveShadows = true;
            }
        }

        /// <summary>
        /// Builds a full-height wall along X or Z from [startCoord .. endCoord] at fixed axis coord,
        /// with optional cased doorway openings (height = 2.90m, transom + lintel + oak/bronze jambs + baseboard).
        /// </summary>
        static void BuildPartitionWall(
            Transform parent,
            string label,
            bool alongX,
            float fixedCoord,
            float startCoord,
            float endCoord,
            float floorY,
            float topY,
            float thickness,
            MaterialPalette pal,
            params (float d0, float d1, float doorH)[] doors)
        {
            var root = new GameObject(label).transform;
            root.SetParent(parent, false);

            var sorted = new List<(float d0, float d1, float doorH)>(doors);
            sorted.Sort((a, b) => a.d0.CompareTo(b.d0));

            float cursor = startCoord;

            void PlaceSegment(float a, float b, float yMin, float yMax, bool addTrim, bool addPanel)
            {
                float len = b - a;
                if (len < 0.05f || yMax - yMin < 0.05f) return;
                float mid = (a + b) * 0.5f;
                float cy = (yMin + yMax) * 0.5f;
                float h = yMax - yMin;
                Vector3 pos = alongX ? new Vector3(mid, cy, fixedCoord) : new Vector3(fixedCoord, cy, mid);
                Vector3 sz = alongX ? new Vector3(len, h, thickness) : new Vector3(thickness, h, len);
                CreateBox(root, "Plaster_Wall", pos, sz, pal.Plaster, withCollider: true);

                if (addTrim && yMin <= floorY + 0.05f)
                {
                    float bbH = 0.14f;
                    Vector3 bbPos = alongX ? new Vector3(mid, floorY + bbH * 0.5f, fixedCoord) : new Vector3(fixedCoord, floorY + bbH * 0.5f, mid);
                    Vector3 bbSz = alongX ? new Vector3(len, bbH, thickness + 0.028f) : new Vector3(thickness + 0.028f, bbH, len);
                    CreateTrimBox(root, "Baseboard_Oak", bbPos, bbSz, pal.DarkOak);

                    Vector3 revPos = alongX ? new Vector3(mid, floorY + bbH + 0.01f, fixedCoord) : new Vector3(fixedCoord, floorY + bbH + 0.01f, mid);
                    Vector3 revSz = alongX ? new Vector3(len, 0.014f, thickness + 0.032f) : new Vector3(thickness + 0.032f, 0.014f, len);
                    CreateTrimBox(root, "Baseboard_BronzeReveal", revPos, revSz, pal.Bronze);

                    if (addPanel && len >= 1.5f)
                    {
                        float railY = floorY + 1.05f;
                        Vector3 railPos = alongX ? new Vector3(mid, railY, fixedCoord) : new Vector3(fixedCoord, railY, mid);
                        Vector3 railSz = alongX ? new Vector3(len, 0.055f, thickness + 0.028f) : new Vector3(thickness + 0.028f, 0.055f, len);
                        CreateTrimBox(root, "Wainscot_Rail", railPos, railSz, pal.DarkOak);

                        int bays = Mathf.Clamp(Mathf.RoundToInt(len / 2.4f), 1, 5);
                        float bayLen = len / bays;
                        for (int i = 0; i < bays; i++)
                        {
                            float bx0 = a + i * bayLen + 0.22f;
                            float bx1 = a + (i + 1) * bayLen - 0.22f;
                            if (bx1 - bx0 < 0.55f) continue;
                            float bMid = (bx0 + bx1) * 0.5f;
                            float bw = bx1 - bx0;
                            Vector3 upPos = alongX ? new Vector3(bMid, floorY + 2.35f, fixedCoord) : new Vector3(fixedCoord, floorY + 2.35f, bMid);
                            Vector3 upSz = alongX ? new Vector3(bw, 2.00f, thickness + 0.018f) : new Vector3(thickness + 0.018f, 2.00f, bw);
                            CreateTrimBox(root, "Panel_Accent", upPos, upSz, pal.PlasterAccent);

                            Vector3 loPos = alongX ? new Vector3(bMid, floorY + 0.58f, fixedCoord) : new Vector3(fixedCoord, floorY + 0.58f, bMid);
                            Vector3 loSz = alongX ? new Vector3(bw, 0.72f, thickness + 0.016f) : new Vector3(thickness + 0.016f, 0.72f, bw);
                            CreateTrimBox(root, "Panel_DadoAccent", loPos, loSz, pal.PlasterAccent);

                            foreach (float ex in new[] { bx0 - 0.025f, bx1 + 0.025f })
                            {
                                Vector3 stPos = alongX ? new Vector3(ex, floorY + 2.35f, fixedCoord) : new Vector3(fixedCoord, floorY + 2.35f, ex);
                                Vector3 stSz = alongX ? new Vector3(0.050f, 2.05f, thickness + 0.030f) : new Vector3(thickness + 0.030f, 2.05f, 0.050f);
                                CreateTrimBox(root, "Panel_OakStile", stPos, stSz, pal.Oak);

                                Vector3 dstPos = alongX ? new Vector3(ex, floorY + 0.58f, fixedCoord) : new Vector3(fixedCoord, floorY + 0.58f, ex);
                                Vector3 dstSz = alongX ? new Vector3(0.048f, 0.78f, thickness + 0.028f) : new Vector3(thickness + 0.028f, 0.78f, 0.048f);
                                CreateTrimBox(root, "Panel_DadoOakStile", dstPos, dstSz, pal.DarkOak);
                            }

                            // Closed mitered horizontal rails flush with Panel_OakStile outer edges (zero overhanging T-ears or floating transom bars)
                            float capW = bw + 0.10f;
                            foreach (float capY in new[] { floorY + 1.35f, floorY + 3.35f })
                            {
                                Vector3 cpPos = alongX ? new Vector3(bMid, capY, fixedCoord) : new Vector3(fixedCoord, capY, bMid);
                                Vector3 cpSz = alongX ? new Vector3(capW, 0.045f, thickness + 0.030f) : new Vector3(thickness + 0.030f, 0.045f, capW);
                                CreateTrimBox(root, "Panel_OakCapRail", cpPos, cpSz, pal.Oak);
                            }
                        }
                    }
                }
            }

            foreach (var (d0, d1, doorH) in sorted)
            {
                if (d0 > cursor)
                    PlaceSegment(cursor, d0, floorY, topY, addTrim: true, addPanel: true);

                float headerMin = floorY + doorH;
                if (topY - headerMin > 0.05f)
                    PlaceSegment(d0 - 0.04f, d1 + 0.04f, headerMin, topY, addTrim: false, addPanel: false);

                float jambW = 0.11f;
                float casingD = thickness + 0.08f;
                foreach (float sideCoord in new[] { d0 - jambW * 0.5f, d1 + jambW * 0.5f })
                {
                    Vector3 jPos = alongX ? new Vector3(sideCoord, floorY + doorH * 0.5f, fixedCoord) : new Vector3(fixedCoord, floorY + doorH * 0.5f, sideCoord);
                    Vector3 jSz = alongX ? new Vector3(jambW, doorH, casingD) : new Vector3(casingD, doorH, jambW);
                    CreateTrimBox(root, "Portal_OakJamb", jPos, jSz, pal.DarkOak);

                    float beadCoord = sideCoord < (d0 + d1) * 0.5f ? sideCoord + jambW * 0.5f + 0.008f : sideCoord - jambW * 0.5f - 0.008f;
                    Vector3 bPos = alongX ? new Vector3(beadCoord, floorY + doorH * 0.5f, fixedCoord) : new Vector3(fixedCoord, floorY + doorH * 0.5f, beadCoord);
                    Vector3 bSz = alongX ? new Vector3(0.018f, doorH, casingD - 0.02f) : new Vector3(casingD - 0.02f, doorH, 0.018f);
                    CreateTrimBox(root, "Portal_BronzeReveal", bPos, bSz, pal.Bronze);
                }

                float dw = d1 - d0;
                float dMid = (d0 + d1) * 0.5f;
                Vector3 lPos = alongX ? new Vector3(dMid, floorY + doorH + 0.07f, fixedCoord) : new Vector3(fixedCoord, floorY + doorH + 0.07f, dMid);
                Vector3 lSz = alongX ? new Vector3(dw + jambW * 2f, 0.14f, casingD + 0.02f) : new Vector3(casingD + 0.02f, 0.14f, dw + jambW * 2f);
                CreateTrimBox(root, "Portal_OakLintel", lPos, lSz, pal.DarkOak);

                Vector3 thPos = alongX ? new Vector3(dMid, floorY + 0.004f, fixedCoord) : new Vector3(fixedCoord, floorY + 0.004f, dMid);
                Vector3 thSz = alongX ? new Vector3(dw, 0.008f, thickness + 0.03f) : new Vector3(thickness + 0.03f, 0.008f, dw);
                CreateTrimBox(root, "Portal_Threshold", thPos, thSz, pal.Bronze);

                cursor = Mathf.Max(cursor, d1);
            }

            if (endCoord > cursor)
                PlaceSegment(cursor, endCoord, floorY, topY, addTrim: true, addPanel: true);
        }

        static void BuildCorridorPortalArch(
            Transform parent,
            string label,
            bool archSpansZ,
            float archPosOnRun,
            float wallMinCoord,
            float wallMaxCoord,
            float openingStart,
            float openingEnd,
            float floorY,
            float topY,
            float archDepth,
            MaterialPalette pal)
        {
            BuildPartitionWall(
                parent,
                label,
                alongX: !archSpansZ,
                fixedCoord: archPosOnRun,
                startCoord: wallMinCoord,
                endCoord: wallMaxCoord,
                floorY: floorY,
                topY: topY,
                thickness: archDepth,
                pal: pal,
                doors: (openingStart, openingEnd, 2.95f));
        }

        static void NarrowExistingOpening(
            Transform parent,
            string label,
            bool alongX,
            float fixedCoord,
            float rawGapStart,
            float rawGapEnd,
            float desiredClearWidth,
            float floorY,
            float topY,
            float thickness,
            MaterialPalette pal)
        {
            float wrapThickness = Mathf.Clamp(thickness, 0.22f, 0.26f);
            float rawWidth = rawGapEnd - rawGapStart;
            float openMid = (rawGapStart + rawGapEnd) * 0.5f;
            float halfW = Mathf.Min(desiredClearWidth, rawWidth - 0.1f) * 0.5f;
            if (rawWidth <= desiredClearWidth + 0.15f)
            {
                BuildPartitionWall(parent, label, alongX, fixedCoord, rawGapStart, rawGapEnd, floorY, topY, wrapThickness, pal, (rawGapStart + 0.08f, rawGapEnd - 0.08f, 2.92f));
                return;
            }
            BuildPartitionWall(parent, label, alongX, fixedCoord, rawGapStart, rawGapEnd, floorY, topY, wrapThickness, pal, (openMid - halfW, openMid + halfW, 2.92f));
        }

        static void BuildCofferedCeiling(
            Transform parent,
            string label,
            float x0,
            float x1,
            float z0,
            float z1,
            float ceilingBottomY,
            MaterialPalette pal,
            bool withCofferRim = true,
            bool addWarmBounce = true,
            float bounceIntensity = 2.0f)
        {
            float w = x1 - x0;
            float d = z1 - z0;
            if (w < 0.8f || d < 0.8f) return;

            var root = new GameObject(label).transform;
            root.SetParent(parent, false);
            float cx = (x0 + x1) * 0.5f;
            float cz = (z0 + z1) * 0.5f;

            CreateBox(root, "Ceiling_MainSlab", new Vector3(cx, ceilingBottomY + 0.16f, cz), new Vector3(w, 0.24f, d), pal.Ceiling, withCollider: true);

            if (withCofferRim && w >= 3.2f && d >= 3.2f)
            {
                float rimW = 0.42f;
                float dropH = 0.11f;
                float rimY = ceilingBottomY - dropH * 0.5f + 0.04f;
                CreateTrimBox(root, "Coffer_Soffit_S", new Vector3(cx, rimY, z0 + rimW * 0.5f), new Vector3(w, dropH, rimW), pal.Ceiling);
                CreateTrimBox(root, "Coffer_Soffit_N", new Vector3(cx, rimY, z1 - rimW * 0.5f), new Vector3(w, dropH, rimW), pal.Ceiling);
                CreateTrimBox(root, "Coffer_Soffit_W", new Vector3(x0 + rimW * 0.5f, rimY, cz), new Vector3(rimW, dropH, Mathf.Max(0.2f, d - rimW * 2f)), pal.Ceiling);
                CreateTrimBox(root, "Coffer_Soffit_E", new Vector3(x1 - rimW * 0.5f, rimY, cz), new Vector3(rimW, dropH, Mathf.Max(0.2f, d - rimW * 2f)), pal.Ceiling);

                float iw = w - rimW * 2f;
                float id = d - rimW * 2f;
                if (iw > 1.2f && id > 1.2f)
                {
                    float trimY = rimY - dropH * 0.5f + 0.015f;
                    CreateTrimBox(root, "Coffer_OakTrim_S", new Vector3(cx, trimY, z0 + rimW), new Vector3(iw, 0.03f, 0.05f), pal.Oak);
                    CreateTrimBox(root, "Coffer_OakTrim_N", new Vector3(cx, trimY, z1 - rimW), new Vector3(iw, 0.03f, 0.05f), pal.Oak);
                    CreateTrimBox(root, "Coffer_OakTrim_W", new Vector3(x0 + rimW, trimY, cz), new Vector3(0.05f, 0.03f, id), pal.Oak);
                    CreateTrimBox(root, "Coffer_OakTrim_E", new Vector3(x1 - rimW, trimY, cz), new Vector3(0.05f, 0.03f, id), pal.Oak);
                }
            }

            if (addWarmBounce)
            {
                float maxSpan = Mathf.Max(w, d);
                float range = Mathf.Clamp(maxSpan * 0.85f + 3.2f, 10.0f, 14.5f);
                // Downward-aimed wide SpotLights right below ceiling soffit give rich, even floor/furniture/wall light with ZERO white ceiling circles
                float spotY = ceilingBottomY - 0.28f;
                float bounceY = ceilingBottomY - 2.45f;
                float fillMult = ceilingBottomY > 6.0f ? 0.16f : 0.21f;
                Color warm = new Color(1.0f, 0.90f, 0.76f);
                if (maxSpan >= 8.5f)
                {
                    float offset = maxSpan * 0.25f;
                    Vector3 p0 = w >= d ? new Vector3(cx - offset, spotY, cz) : new Vector3(cx, spotY, cz - offset);
                    Vector3 p1 = w >= d ? new Vector3(cx + offset, spotY, cz) : new Vector3(cx, spotY, cz + offset);
                    AddDownSpotLight(root, "Ceiling_DownWash_A", p0, warm, bounceIntensity * 1.25f, range, outerAngle: 146f, innerAngle: 52f);
                    AddDownSpotLight(root, "Ceiling_DownWash_B", p1, warm, bounceIntensity * 1.25f, range, outerAngle: 146f, innerAngle: 52f);
                    AddPointLight(root, "Ceiling_AmbientFill", new Vector3(cx, bounceY, cz), warm, bounceIntensity * fillMult, range, castShadows: false);
                }
                else
                {
                    AddDownSpotLight(root, "Ceiling_DownWash", new Vector3(cx, spotY, cz), warm, bounceIntensity * 1.30f, range, outerAngle: 148f, innerAngle: 56f);
                    AddPointLight(root, "Ceiling_AmbientFill", new Vector3(cx, bounceY, cz), warm, bounceIntensity * fillMult, range, castShadows: false);
                }
            }
        }

        static Light AddPointLight(Transform parent, string name, Vector3 worldPos, Color col, float intensity, float range, bool castShadows = false)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = worldPos;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = col;
            l.intensity = intensity;
            l.range = range;
            l.shadows = castShadows ? LightShadows.Soft : LightShadows.None;
            return l;
        }

        static Light AddDownSpotLight(Transform parent, string name, Vector3 worldPos, Color col, float intensity, float range, float outerAngle = 120f, float innerAngle = 65f)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = worldPos;
            go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            var l = go.AddComponent<Light>();
            l.type = LightType.Spot;
            l.color = col;
            l.intensity = intensity;
            l.range = range;
            l.spotAngle = outerAngle;
            l.innerSpotAngle = innerAngle;
            l.shadows = LightShadows.None;
            return l;
        }

        /// <summary>
        /// Builds a sculpted freestanding oval travertine soaking vessel + bronze floor bath filler using Geo/GeoSet.
        /// </summary>
        static void BuildSculptedSoakingTub(Transform parent, Bounds worldBounds, MaterialPalette pal)
        {
            var root = new GameObject("Sculpted_Spa_Soaking_Tub").transform;
            root.SetParent(parent, false);
            float floorY = worldBounds.min.y + 0.02f;
            Vector3 origin = new Vector3(worldBounds.center.x, floorY, worldBounds.center.z);
            root.position = origin;

            float halfLenZ = Mathf.Min(1.30f, worldBounds.extents.z * 0.76f);
            float halfRadX = Mathf.Min(0.64f, worldBounds.extents.x * 0.74f);

            var set = new GeoSet(1.5f);
            var gStone = set[pal.Travertine];
            var gBronze = set[pal.Bronze];

            // Honed stone low plinth + tucked recessed shadow reveal (no dark protruding mat)
            gStone.Bevel(new Vector3(0f, 0.022f, 0f), new Vector3(halfRadX * 2.04f, 0.044f, halfLenZ * 2.00f), 0.012f);
            gBronze.Bevel(new Vector3(0f, 0.050f, 0f), new Vector3(halfRadX * 1.12f, 0.012f, halfLenZ * 1.12f), 0.004f);

            // Soft superellipse oval profile (rounded sculpted soaking tub with zero sharp pinched canoe tips)
            Vector2 OvalPt(float angle, float rx, float rz)
            {
                float ca = Mathf.Cos(angle);
                float sa = Mathf.Sin(angle);
                const float exp = 0.86f;
                return new Vector2(
                    Mathf.Sign(ca) * Mathf.Pow(Mathf.Abs(ca), exp) * rx,
                    Mathf.Sign(sa) * Mathf.Pow(Mathf.Abs(sa), exp) * rz);
            }

            const int segs = 72;
            float[] yOut = { 0.055f, 0.20f, 0.42f, 0.58f, 0.635f, 0.642f };
            float[] sOut = { 0.84f,  0.94f, 0.99f, 1.00f, 0.97f,  0.915f };
            var outerRows = new List<Vector3[]>(yOut.Length);
            for (int r = 0; r < yOut.Length; r++)
            {
                var row = new Vector3[segs + 1];
                for (int i = 0; i <= segs; i++)
                {
                    float a = (float)i / segs * Mathf.PI * 2f;
                    var p = OvalPt(a, halfRadX * sOut[r], halfLenZ * sOut[r]);
                    row[i] = new Vector3(p.x, yOut[r], p.y);
                }
                outerRows.Add(row);
            }
            gStone.Loft(outerRows, new Vector3(0f, 0.35f, 0f));

            // Smooth shared-vertex ceramic inner basin & rounded bullnose rim mesh (seamlessly bridges sOut top 0.915)
            float[] yIn = { 0.642f, 0.634f, 0.56f, 0.38f, 0.20f, 0.14f };
            float[] sIn = { 0.920f, 0.845f, 0.81f, 0.75f, 0.66f, 0.52f };
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();

            int stride = segs + 1;
            for (int r = 0; r < yIn.Length; r++)
            {
                for (int i = 0; i <= segs; i++)
                {
                    float a = (float)i / segs * Mathf.PI * 2f;
                    var p = OvalPt(a, halfRadX * sIn[r], halfLenZ * sIn[r]);
                    verts.Add(new Vector3(p.x, yIn[r], p.y));
                    Vector3 n = r == 0 ? Vector3.up :
                                r == yIn.Length - 1 ? new Vector3(-p.x, 1.8f, -p.y).normalized :
                                new Vector3(-Mathf.Cos(a), 0.30f, -Mathf.Sin(a)).normalized;
                    norms.Add(n);
                    uvs.Add(new Vector2((float)i / segs * 4f, (float)r / (yIn.Length - 1)));
                }
            }
            for (int r = 0; r < yIn.Length - 1; r++)
            {
                for (int i = 0; i < segs; i++)
                {
                    int i0 = r * stride + i, i1 = i0 + 1, i2 = (r + 1) * stride + i, i3 = i2 + 1;
                    tris.Add(i0); tris.Add(i1); tris.Add(i3);
                    tris.Add(i0); tris.Add(i3); tris.Add(i2);
                }
            }
            int centerIdx = verts.Count;
            verts.Add(new Vector3(0f, yIn[yIn.Length - 1], 0f));
            norms.Add(Vector3.up);
            uvs.Add(new Vector2(0.5f, 0.5f));
            int lastRow = (yIn.Length - 1) * stride;
            for (int i = 0; i < segs; i++)
            {
                tris.Add(centerIdx); tris.Add(lastRow + i + 1); tris.Add(lastRow + i);
            }

            string basinPath = $"{MeshAssetDir}/Spa_Tub_SmoothBasin.asset";
            var oldBasin = AssetDatabase.LoadAssetAtPath<Mesh>(basinPath);
            if (oldBasin) AssetDatabase.DeleteAsset(basinPath);
            var basinMesh = new Mesh { name = "Spa_Tub_SmoothBasin" };
            basinMesh.SetVertices(verts);
            basinMesh.SetNormals(norms);
            basinMesh.SetUVs(0, uvs);
            basinMesh.SetTriangles(tris, 0);
            basinMesh.RecalculateBounds();
            AssetDatabase.CreateAsset(basinMesh, basinPath);
            var basinGo = new GameObject("Spa_Tub_SmoothBasin");
            basinGo.transform.SetParent(root, false);
            basinGo.isStatic = true;
            basinGo.AddComponent<MeshFilter>().sharedMesh = basinMesh;
            var basinMr = basinGo.AddComponent<MeshRenderer>();
            basinMr.sharedMaterial = pal.BathCeramic;
            basinMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            basinMr.receiveShadows = true;

            // Brushed bronze drain disc + freestanding column bath filler at -Z end
            float fillerZ = -(halfLenZ + 0.14f);
            gBronze.Cylinder(new Vector3(0f, yIn[yIn.Length - 1] + 0.002f, -0.45f), 0.045f, 0.006f, 20);
            gBronze.Cylinder(new Vector3(0f, 0.045f, fillerZ), 0.068f, 0.04f, 20);
            gBronze.Cylinder(new Vector3(0f, 0.075f, fillerZ), 0.022f, 0.82f, 16);
            gBronze.Bevel(new Vector3(0f, 0.895f, fillerZ + 0.13f), new Vector3(0.028f, 0.028f, 0.28f), 0.006f);
            gBronze.Cylinder(new Vector3(0f, 0.845f, fillerZ + 0.255f), 0.015f, 0.06f, 14);
            gBronze.Bevel(new Vector3(0.045f, 0.835f, fillerZ), new Vector3(0.075f, 0.015f, 0.020f), 0.004f);

            EmitGeoSet(root, "Spa_Tub", set);
        }

        /// <summary>
        /// Refines the kitchen island base with fluted smoked-oak paneling, travertine waterfall cheeks, and a bronze kick-plinth
        /// matching the existing island top footprint.
        /// </summary>
        static void BuildKitchenIslandJoinery(Transform parent, Bounds islandBounds, MaterialPalette pal)
        {
            var root = new GameObject("Kitchen_Island_TailoredJoinery").transform;
            root.SetParent(parent, false);
            float floorY = islandBounds.min.y;
            float baseTopY = islandBounds.max.y - 0.12f;
            float h = Mathf.Clamp(baseTopY - floorY, 0.65f, 0.92f);
            float bw = Mathf.Max(0.70f, islandBounds.size.x - 0.18f);
            float bd = Mathf.Max(1.60f, islandBounds.size.z - 0.14f);
            Vector3 c = new Vector3(islandBounds.center.x, floorY, islandBounds.center.z);

            var set = new GeoSet(1.5f);
            var gOak = set[pal.Oak];
            var gStone = set[pal.Travertine];
            var gBronze = set[pal.Bronze];
            var gCharcoal = set[pal.SatinCharcoal];

            // Recessed bronze plinth toe-kick
            gBronze.Box(c + Vector3.up * 0.055f, new Vector3(bw - 0.08f, 0.11f, bd - 0.08f));
            // Solid satin-charcoal inner core carcass
            gCharcoal.Box(c + Vector3.up * (0.11f + (h - 0.11f) * 0.5f), new Vector3(bw - 0.06f, h - 0.11f, bd - 0.06f));
            // Honed travertine waterfall end cheeks (North & South ends)
            float cheekD = 0.075f;
            foreach (float endSign in new[] { -1f, 1f })
                gStone.Bevel(c + new Vector3(0f, h * 0.5f, endSign * (bd * 0.5f - cheekD * 0.5f)), new Vector3(bw + 0.04f, h, cheekD), 0.012f);

            // Vertical smoked-oak architectural flutes along both X sides
            float spanZ = bd - cheekD * 2f - 0.06f;
            int flutes = Mathf.Clamp(Mathf.FloorToInt(spanZ / 0.14f), 8, 28);
            float stepZ = spanZ / flutes;
            for (int i = 0; i <= flutes; i++)
            {
                float zOff = -spanZ * 0.5f + i * stepZ;
                foreach (float xSign in new[] { -1f, 1f })
                    gOak.Bevel(c + new Vector3(xSign * (bw * 0.5f - 0.015f), 0.11f + (h - 0.11f) * 0.5f, zOff), new Vector3(0.036f, h - 0.13f, stepZ * 0.55f), 0.005f);
            }

            EmitGeoSet(root, "Kitchen_Island_Joinery", set);
        }

        /// <summary>
        /// Builds a subtle fluted smoked-oak & travertine recessed spa feature backdrop behind the freestanding soaking tub.
        /// </summary>
        static void BuildSpaFeatureWall(Transform parent, MaterialPalette pal)
        {
            var root = new GameObject("Spa_Feature_Wall_Millwork").transform;
            root.SetParent(parent, false);
            const float wallX = 16.72f;
            const float floorY = 5.20f;
            const float topY = 9.48f;
            float h = topY - floorY;
            const float cz = 123.6f;
            const float spanZ = 6.6f;

            var set = new GeoSet(1.5f);
            var gOak = set[pal.Oak];
            var gStone = set[pal.Travertine];
            var gBronze = set[pal.Bronze];
            var gDiffuser = set[pal.DiffuserWarm];

            // Outer fluted smoked-oak piers flanking central stone niche
            gOak.Bevel(new Vector3(wallX - 0.04f, floorY + h * 0.5f, cz - 2.38f), new Vector3(0.08f, h, 1.80f), 0.008f);
            gOak.Bevel(new Vector3(wallX - 0.04f, floorY + h * 0.5f, cz + 2.38f), new Vector3(0.08f, h, 1.80f), 0.008f);
            for (int s = 0; s < 6; s++)
            {
                float zOff = 0.22f + s * 0.26f;
                gOak.Bevel(new Vector3(wallX - 0.085f, floorY + h * 0.5f, cz - 3.12f + zOff), new Vector3(0.03f, h - 0.28f, 0.075f), 0.004f);
                gOak.Bevel(new Vector3(wallX - 0.085f, floorY + h * 0.5f, cz + 1.56f + zOff), new Vector3(0.03f, h - 0.28f, 0.075f), 0.004f);
            }

            // Central travertine stone slab + bronze reveal frame
            gStone.Bevel(new Vector3(wallX - 0.03f, floorY + h * 0.5f, cz), new Vector3(0.06f, h - 0.10f, 3.00f), 0.010f);
            gBronze.Bevel(new Vector3(wallX - 0.07f, floorY + 0.12f, cz), new Vector3(0.04f, 0.04f, spanZ), 0.004f);
            gBronze.Bevel(new Vector3(wallX - 0.07f, floorY + 2.25f, cz - 1.50f), new Vector3(0.04f, 2.75f, 0.04f), 0.004f);
            gBronze.Bevel(new Vector3(wallX - 0.07f, floorY + 2.25f, cz + 1.50f), new Vector3(0.04f, 2.75f, 0.04f), 0.004f);

            // Concealed warm vertical sconce blades
            gDiffuser.Box(new Vector3(wallX - 0.065f, floorY + 2.20f, cz - 1.45f), new Vector3(0.02f, 2.40f, 0.03f));
            gDiffuser.Box(new Vector3(wallX - 0.065f, floorY + 2.20f, cz + 1.45f), new Vector3(0.02f, 2.40f, 0.03f));

            EmitGeoSet(root, "Spa_Feature_Wall", set);
        }

        /// <summary>
        /// Adds a low architectural oak & bronze headboard panel + wall sconces tucked neatly beneath rear window sill behind a bed.
        /// </summary>
        static void BuildBedHeadboardPanel(Transform parent, string label, Vector3 wallCenterFloor, float normalDirX, float spanZ, MaterialPalette pal)
        {
            var root = new GameObject(label).transform;
            root.SetParent(parent, false);
            var set = new GeoSet(1.5f);
            var gOak = set[pal.DarkOak];
            var gPlaster = set[pal.PlasterAccent];
            var gBronze = set[pal.Bronze];
            var gDiff = set[pal.DiffuserWarm];

            float wx = wallCenterFloor.x + normalDirX * 0.04f;
            float fy = wallCenterFloor.y;
            float cz = wallCenterFloor.z;

            // Low architectural headboard (h=1.18m) so rear glass window above stays unobstructed
            gOak.Bevel(new Vector3(wx, fy + 0.59f, cz), new Vector3(0.075f, 1.18f, spanZ), 0.008f);
            gPlaster.Bevel(new Vector3(wx + normalDirX * 0.022f, fy + 0.66f, cz), new Vector3(0.04f, 0.78f, spanZ - 0.72f), 0.008f);
            gBronze.Bevel(new Vector3(wx + normalDirX * 0.038f, fy + 1.18f, cz), new Vector3(0.085f, 0.035f, spanZ + 0.04f), 0.004f);

            // Subtle warm linear cove along top headboard ledge
            foreach (float szOff in new[] { -spanZ * 0.43f, spanZ * 0.43f })
            {
                gBronze.Bevel(new Vector3(wx + normalDirX * 0.055f, fy + 0.86f, cz + szOff), new Vector3(0.04f, 0.24f, 0.09f), 0.005f);
                gDiff.Box(new Vector3(wx + normalDirX * 0.072f, fy + 0.86f, cz + szOff), new Vector3(0.020f, 0.18f, 0.065f));
            }

            EmitGeoSet(root, label, set);
        }

        /// <summary>
        /// Builds a subtle fluted smoked-oak & travertine architectural wall feature bay with warm bronze reveal sconces flush on existing plaster walls.
        /// </summary>
        static void BuildArchitecturalWallBay(Transform parent, string label, Vector3 wallCenterFloor, Vector3 inwardNormal, float span, float floorY, float topY, MaterialPalette pal)
        {
            var root = new GameObject(label).transform;
            root.SetParent(parent, false);
            var set = new GeoSet(1.5f);
            var gOak = set[pal.Oak];
            var gStone = set[pal.Travertine];
            var gBronze = set[pal.Bronze];
            var gDiff = set[pal.DiffuserWarm];

            bool facingX = Mathf.Abs(inwardNormal.x) > Mathf.Abs(inwardNormal.z);
            float h = topY - floorY;
            float cy = floorY + h * 0.5f;
            float inset = 0.05f;
            Vector3 c = wallCenterFloor + inwardNormal * inset;

            Vector3 Sz(float horiz, float vert, float depth)
                => facingX ? new Vector3(depth, vert, horiz) : new Vector3(horiz, vert, depth);
            Vector3 Off(float along, float dy, float outD)
                => c + (facingX ? new Vector3(inwardNormal.x * outD, dy, along) : new Vector3(along, dy, inwardNormal.z * outD));

            // Flanking fluted smoked-oak pilasters
            float pillarW = Mathf.Min(0.45f, span * 0.18f);
            foreach (float side in new[] { -1f, 1f })
            {
                float px = side * (span * 0.5f - pillarW * 0.5f);
                gOak.Bevel(Off(px, h * 0.5f, 0f), Sz(pillarW, h - 0.18f, 0.06f), 0.008f);
                gBronze.Bevel(Off(px - side * pillarW * 0.52f, h * 0.5f, 0.01f), Sz(0.028f, h - 0.24f, 0.04f), 0.004f);
                gDiff.Box(Off(px - side * (pillarW * 0.5f - 0.01f), 2.0f, 0.038f), Sz(0.022f, 1.85f, 0.020f));
            }

            // Center honed travertine wainscot apron + bronze shadow shelf
            float innerSpan = Mathf.Max(0.8f, span - pillarW * 2.15f);
            gStone.Bevel(Off(0f, 0.54f, -0.005f), Sz(innerSpan, 0.92f, 0.045f), 0.008f);
            gBronze.Bevel(Off(0f, 1.03f, 0.01f), Sz(innerSpan + 0.04f, 0.032f, 0.055f), 0.004f);

            EmitGeoSet(root, label, set);
        }
    }
}
#endif
