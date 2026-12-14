using System;
using System.Collections.Generic;
using UnityEngine;

namespace SlopCreator.Characters
{
    /// <summary>
    /// Extracts live 10-node guide splines directly from a character's existing <c>Hair:*</c> skinned meshes
    /// (with Face*, Body*, HairlineUp/Down, HairClothPush, HairRuffPush, and HairDrapes already evaluated)
    /// and procedurally generates:
    /// <list type="bullet">
    /// <item>Dense individual geometric hair strands (silky/wavy/curly card replacement, 3-strand braided plaits, 2-strand twists, coiled locs, 4C afro coils);</item>
    /// <item>3D backlit flyaways (crown part halos, silhouette strays, braid/loc fuzz loops, wispy tips);</item>
    /// <item>Skin-conforming individual baby hairs and laid edges projected onto the live baked <c>Body</c> head mesh.</item>
    /// </list>
    /// Zero extra FBX/disk assets required; 100% lossless and revertable.
    /// </summary>
    public static class HairStrandExtractor
    {
        const float TwoPi = Mathf.PI * 2f;
        const int MaxSimulatedGuides = 340;

        /// <summary>Opt-in step times (work/spawn_share, 2026-12-05): when not null, <see cref="Extract"/> and
        /// <see cref="HairStrandRenderer"/>'s rebuild add (step, ms) here. Null (off) in games.</summary>
        public static List<(string step, double ms)> Timings;
        static readonly System.Diagnostics.Stopwatch TimingClock = new System.Diagnostics.Stopwatch();

        /// <summary>Starts the clock of <see cref="Timings"/> (nothing while they are off).</summary>
        internal static void TimingStart()
        {
            if (Timings != null) TimingClock.Restart();
        }

        /// <summary>Adds the time since the last mark as <paramref name="step"/> (nothing while <see cref="Timings"/> are off).</summary>
        internal static void Mark(string step)
        {
            if (Timings == null) return;
            Timings.Add((step, TimingClock.Elapsed.TotalMilliseconds));
            TimingClock.Restart();
        }

        /// <summary>Anatomical head frame expressed inside the <c>Head</c> bone's local coordinate system.</summary>
        public struct HeadFrame
        {
            public Transform headBone;
            public Vector3 originLocal; // head bone origin in Head local space (usually 0)
            public Vector3 rightLocal;  // anatomical +X (character right) in Head local space
            public Vector3 upLocal;     // anatomical +Y (up) in Head local space
            public Vector3 fwdLocal;    // anatomical +Z (face forward) in Head local space
            public float eyeY;          // eye height above originLocal along upLocal
            public float skullTopY;     // top of skull above originLocal
            public float headRadiusX;   // half-width of skull at forehead
            public float headRadiusZ;   // half-depth of skull
            public Vector3 skullCenterAnat; // approximate skull center in anatomical head frame

            public Vector3 AnatToHeadLocal(Vector3 pAnat) =>
                originLocal + rightLocal * pAnat.x + upLocal * pAnat.y + fwdLocal * pAnat.z;

            public Vector3 HeadLocalToAnat(Vector3 pLocal)
            {
                Vector3 d = pLocal - originLocal;
                return new Vector3(Vector3.Dot(d, rightLocal), Vector3.Dot(d, upLocal), Vector3.Dot(d, fwdLocal));
            }

            public Vector3 DirAnatToHeadLocal(Vector3 dAnat) =>
                (rightLocal * dAnat.x + upLocal * dAnat.y + fwdLocal * dAnat.z).normalized;

            public Vector3 DirHeadLocalToAnat(Vector3 dLocal) =>
                new Vector3(Vector3.Dot(dLocal, rightLocal), Vector3.Dot(dLocal, upLocal), Vector3.Dot(dLocal, fwdLocal)).normalized;
        }

        /// <summary>Spatial hash of live baked head skin vertices in anatomical head coordinates for exact baby-hair projection.</summary>
        sealed class HeadSkinSurface
        {
            const float Cell = 0.008f; // 8 mm cells
            // The cells as flat arrays (2026-12-05, work/strand_speed: a Dictionary<Vector3Int, List<int>> lookup per cell was most of
            // the edges step): each cell holds its vertices in the order they were added, and Project visits the cells in the old order.
            Vector3[] _verts = Array.Empty<Vector3>();
            Vector3[] _norms = Array.Empty<Vector3>();
            int _count;
            Vector3Int _lo;
            int _nx, _ny, _nz;
            int[] _cellStart = Array.Empty<int>();   // _nx * _ny * _nz + 1
            int[] _cellItems = Array.Empty<int>();

            public int Count => _count;

            bool Cell3(int x, int y, int z, out int start, out int end)
            {
                x -= _lo.x; y -= _lo.y; z -= _lo.z;
                if ((uint)x >= (uint)_nx || (uint)y >= (uint)_ny || (uint)z >= (uint)_nz) { start = end = 0; return false; }
                int c = (x * _ny + y) * _nz + z;
                start = _cellStart[c];
                end = _cellStart[c + 1];
                return end > start;
            }

            public static HeadSkinSurface Build(SkinnedMeshRenderer body, HeadFrame frame)
            {
                var surf = new HeadSkinSurface();
                if (body == null || body.sharedMesh == null || frame.headBone == null) return surf;

                var baked = new Mesh();
                body.BakeMesh(baked, true);
                var verts = baked.vertices;
                var norms = baked.normals;
                bool hasNorms = norms != null && norms.Length == verts.Length;

                Matrix4x4 bodyToHead = frame.headBone.worldToLocalMatrix * body.transform.localToWorldMatrix;
                Matrix4x4 bodyDirToHead = bodyToHead.inverse.transpose;

                var cutP = new Vector3[verts.Length];
                var cutN = new Vector3[verts.Length];
                var keep = new bool[verts.Length];
                CutToHead(verts, norms, hasNorms, bodyToHead, bodyDirToHead, frame, cutP, cutN, keep);
                var pList = new List<Vector3>();
                var nList = new List<Vector3>();
                for (int i = 0; i < verts.Length; i++)
                {
                    if (!keep[i]) continue;
                    pList.Add(cutP[i]);
                    nList.Add(cutN[i]);
                }
                surf.Index(pList.ToArray(), nList.ToArray());

                UnityEngine.Object.DestroyImmediate(baked);
                return surf;
            }

            /// <summary>The old per-vertex statements (keep only head + upper neck skin), each vertex on its own, on every core.</summary>
            static void CutToHead(Vector3[] verts, Vector3[] norms, bool hasNorms, Matrix4x4 bodyToHead, Matrix4x4 bodyDirToHead,
                HeadFrame frame, Vector3[] cutP, Vector3[] cutN, bool[] keep)
            {
                int chunks = (verts.Length + Chunk - 1) / Chunk;
                System.Threading.Tasks.Parallel.For(0, chunks, c =>
                {
                    int end = Math.Min(verts.Length, (c + 1) * Chunk);
                    for (int i = c * Chunk; i < end; i++)
                    {
                        Vector3 pLocal = bodyToHead.MultiplyPoint3x4(verts[i]);
                        Vector3 pAnat = frame.HeadLocalToAnat(pLocal);
                        // Keep only head + upper neck skin region
                        if (pAnat.y < -0.14f || pAnat.y > 0.28f || Mathf.Abs(pAnat.x) > 0.14f || Mathf.Abs(pAnat.z) > 0.17f)
                            continue;
                        Vector3 nLocal = hasNorms ? bodyDirToHead.MultiplyVector(norms[i]).normalized : Vector3.up;
                        Vector3 nAnat = frame.DirHeadLocalToAnat(nLocal);
                        cutP[i] = pAnat;
                        cutN[i] = nAnat;
                        keep[i] = true;
                    }
                });
            }

            /// <summary>The kept vertices into their 8 mm cells, each cell in the order the vertices were kept.</summary>
            void Index(Vector3[] verts, Vector3[] norms)
            {
                _verts = verts;
                _norms = norms;
                _count = verts.Length;
                if (_count == 0) return;
                var keys = new Vector3Int[_count];
                Vector3Int lo = Key(verts[0]), hi = lo;
                for (int i = 0; i < _count; i++)
                {
                    var k = Key(verts[i]);
                    keys[i] = k;
                    lo = Vector3Int.Min(lo, k);
                    hi = Vector3Int.Max(hi, k);
                }
                _lo = lo;
                _nx = hi.x - lo.x + 1;
                _ny = hi.y - lo.y + 1;
                _nz = hi.z - lo.z + 1;
                var start = new int[_nx * _ny * _nz + 1];
                var cellOf = new int[_count];
                for (int i = 0; i < _count; i++)
                {
                    var k = keys[i];
                    int c = ((k.x - lo.x) * _ny + (k.y - lo.y)) * _nz + (k.z - lo.z);
                    cellOf[i] = c;
                    start[c + 1]++;
                }
                for (int c = 0; c + 1 < start.Length; c++) start[c + 1] += start[c];
                var fill = (int[])start.Clone();
                var items = new int[_count];
                for (int i = 0; i < _count; i++) items[fill[cellOf[i]]++] = i;
                _cellStart = start;
                _cellItems = items;
            }

            static Vector3Int Key(Vector3 p) => new Vector3Int(
                Mathf.FloorToInt(p.x / Cell),
                Mathf.FloorToInt(p.y / Cell),
                Mathf.FloorToInt(p.z / Cell));

            /// <summary>Project an anatomical head point onto the smooth local surface of the baked Body head mesh.</summary>
            public bool Project(Vector3 queryAnat, out Vector3 surfacePos, out Vector3 surfaceNorm)
            {
                surfacePos = queryAnat;
                surfaceNorm = new Vector3(queryAnat.x, 0.2f, queryAnat.z).normalized;
                if (_count == 0) return false;

                var c = Key(queryAnat);
                float bestSq = float.MaxValue;
                int bestIdx = -1;

                // Search expanding rings up to 4 cells (3.2 cm)
                for (int r = 0; r <= 4; r++)
                {
                    for (int dx = -r; dx <= r; dx++)
                        for (int dy = -r; dy <= r; dy++)
                            for (int dz = -r; dz <= r; dz++)
                            {
                                if (r > 0 && Mathf.Max(Mathf.Abs(dx), Mathf.Max(Mathf.Abs(dy), Mathf.Abs(dz))) != r) continue;
                                if (!Cell3(c.x + dx, c.y + dy, c.z + dz, out int s0, out int s1)) continue;
                                for (int i = s0; i < s1; i++)
                                {
                                    int idx = _cellItems[i];
                                    float dSq = (_verts[idx] - queryAnat).sqrMagnitude;
                                    if (dSq < bestSq)
                                    {
                                        bestSq = dSq;
                                        bestIdx = idx;
                                    }
                                }
                            }
                    if (bestIdx >= 0 && bestSq <= (r + 0.5f) * (r + 0.5f) * Cell * Cell) break;
                }

                if (bestIdx < 0) return false;

                // Distance-weighted smooth blend of nearest vertices within 7 mm so hair curves glide smoothly over mesh facets
                Vector3 p0 = _verts[bestIdx];
                Vector3 n0 = _norms[bestIdx];
                Vector3 sumP = p0 * 2f;
                Vector3 sumN = n0 * 2f;
                float sumW = 2f;
                var c0 = Key(p0);
                const float smoothR2 = 0.0075f * 0.0075f;
                for (int dx = -1; dx <= 1; dx++)
                    for (int dy = -1; dy <= 1; dy++)
                        for (int dz = -1; dz <= 1; dz++)
                        {
                            if (!Cell3(c0.x + dx, c0.y + dy, c0.z + dz, out int s0, out int s1)) continue;
                            for (int i = s0; i < s1; i++)
                            {
                                int idx = _cellItems[i];
                                float dSq = (_verts[idx] - queryAnat).sqrMagnitude;
                                if (dSq > smoothR2) continue;
                                if (Vector3.Dot(_norms[idx], n0) < 0.5f) continue;
                                float w = 1f / (dSq + 0.000012f);
                                sumP += _verts[idx] * w;
                                sumN += _norms[idx] * w;
                                sumW += w;
                            }
                        }

                surfacePos = sumP / sumW;
                surfaceNorm = sumN.sqrMagnitude > 1e-6f ? sumN.normalized : n0;
                // Project query onto the local tangent plane at surfacePos for continuous lateral smoothness
                Vector3 delta = queryAnat - surfacePos;
                float alongN = Vector3.Dot(delta, surfaceNorm);
                Vector3 tanStep = delta - surfaceNorm * alongN;
                if (tanStep.sqrMagnitude < 0.0045f * 0.0045f)
                    surfacePos += tanStep;
                return true;
            }

            /// <summary>Look the skin point up again from the skin's own radius. Men, and a hairline slid up; women's edges at their
            /// own hairline are laid out for the plain look-up (they come out a size smaller with it).</summary>
            public bool Refine;

            /// <summary>Ray-cast outward from skull center along direction (x,z) at height y to find exact forehead/temple skin point.</summary>
            public bool SampleAtAngleHeight(float theta, float yAnat, Vector3 skullCenter, out Vector3 surfacePos, out Vector3 surfaceNorm)
            {
                // Estimate point near forehead radius (~9.5 cm) and snap onto baked skin
                float sx = Mathf.Sin(theta);
                float sz = Mathf.Cos(theta);
                Vector3 guess = new Vector3(skullCenter.x + sx * 0.095f, yAnat, skullCenter.z + sz * 0.105f);
                if (!Project(guess, out surfacePos, out surfaceNorm)) return false;
                // Where the forehead slopes back from that radius (a high hairline), the guess lies far off the skin and every strand
                // snapped to the nearest vertices: a little fence of baby hairs (2026-12-09). Look again from the skin's own radius.
                for (int pass = 0; pass < (Refine ? 2 : 0); pass++)
                {
                    float r = (surfacePos.x - skullCenter.x) * sx + (surfacePos.z - skullCenter.z) * sz;
                    var again = new Vector3(skullCenter.x + sx * r, yAnat, skullCenter.z + sz * r);
                    if ((again - guess).sqrMagnitude < 0.002f * 0.002f) break;
                    guess = again;
                    if (!Project(guess, out surfacePos, out surfaceNorm)) return false;
                }
                return true;
            }
        }

        /// <summary>Compute the exact anatomical head frame in Head-bone local space.</summary>
        public static bool TryComputeHeadFrame(GameObject character, out HeadFrame frame)
        {
            frame = default;
            if (character == null) return false;
            var anim = character.GetComponent<Animator>();
            Transform head = anim != null && anim.avatar != null && anim.avatar.isHuman
                ? anim.GetBoneTransform(HumanBodyBones.Head)
                : FindChildRecursive(character.transform, "Head");
            if (head == null) return false;

            frame.headBone = head;
            frame.originLocal = Vector3.zero;

            var body = BodyBind.BodyRenderer(character);
            var bind = body != null ? BodyBind.Of(body) : null;
            bool gotAxes = false;

            if (body != null && bind != null && body.sharedMesh != null)
            {
                int hi = Array.IndexOf(body.bones, head);
                if (hi >= 0)
                {
                    var headM = body.sharedMesh.bindposes[hi] * bind.meshToBody.inverse;
                    frame.rightLocal = headM.MultiplyVector(Vector3.right).normalized;
                    frame.upLocal = headM.MultiplyVector(Vector3.up).normalized;
                    frame.fwdLocal = headM.MultiplyVector(Vector3.forward).normalized;
                    gotAxes = frame.rightLocal.sqrMagnitude > 0.5f && frame.upLocal.sqrMagnitude > 0.5f;
                }
            }

            if (!gotAxes)
            {
                frame.rightLocal = head.InverseTransformDirection(character.transform.right).normalized;
                frame.upLocal = head.InverseTransformDirection(character.transform.up).normalized;
                frame.fwdLocal = head.InverseTransformDirection(character.transform.forward).normalized;
            }

            // Measure eyes in anatomical head frame
            Transform leftEye = anim != null && anim.avatar != null && anim.avatar.isHuman ? anim.GetBoneTransform(HumanBodyBones.LeftEye) : null;
            Transform rightEye = anim != null && anim.avatar != null && anim.avatar.isHuman ? anim.GetBoneTransform(HumanBodyBones.RightEye) : null;
            if (leftEye != null && rightEye != null)
            {
                Vector3 midWorld = 0.5f * (leftEye.position + rightEye.position);
                Vector3 midLocal = head.InverseTransformPoint(midWorld);
                Vector3 midAnat = frame.HeadLocalToAnat(midLocal);
                frame.eyeY = midAnat.y;
                frame.skullCenterAnat = new Vector3(0f, midAnat.y + 0.015f, midAnat.z - 0.075f);
            }
            else
            {
                frame.eyeY = 0.072f;
                frame.skullCenterAnat = new Vector3(0f, 0.088f, -0.005f);
            }

            frame.skullTopY = frame.eyeY + 0.125f;
            frame.headRadiusX = 0.078f;
            frame.headRadiusZ = 0.095f;
            return true;
        }

        static Transform FindChildRecursive(Transform root, string name)
        {
            if (root == null) return null;
            if (root.name == name) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                var found = FindChildRecursive(root.GetChild(i), name);
                if (found != null) return found;
            }
            return null;
        }

        /// <summary>Classify a material on a <c>Hair:*</c> renderer to decide extraction &amp; hide behavior.</summary>
        public enum SubmeshRole
        {
            KeepAlways,    // Cap, CapSlick, Tie, Anime, Brows, Lashes, Beard
            Cards,         // M_HairCards*
            BraidTubes,    // M_HairCore_Braids
            TwistTubes,    // M_HairCore_Twists
            LocTubes,      // M_HairCore_Locs
            VolumeShell,   // M_HairPuffCore, M_HairShell, M_HairWave
            LegacyFuzz,    // M_HairFuzz, M_HairLocFrizz
            LegacyEdges,   // M_HairEdges
        }

        public static SubmeshRole ClassifyMaterial(Material mat)
        {
            if (mat == null) return SubmeshRole.KeepAlways;
            string n = mat.name;
            if (n.Contains("Cap") || n.Contains("Tie") || n.Contains("Anime") || n.Contains("Brows") || n.Contains("Lashes") || n.Contains("Beard") || n.Contains("Wave"))
                return SubmeshRole.KeepAlways;
            if (n.Contains("Edges")) return SubmeshRole.LegacyEdges;
            if (n.Contains("Fuzz") || n.Contains("LocFrizz")) return SubmeshRole.LegacyFuzz;
            if (n.Contains("Core_Braids")) return SubmeshRole.BraidTubes;
            if (n.Contains("Core_Twists")) return SubmeshRole.TwistTubes;
            if (n.Contains("Core_Locs")) return SubmeshRole.LocTubes;
            if (n.Contains("Cards")) return SubmeshRole.Cards;
            if (n.Contains("PuffCore") || n.Contains("Shell")) return SubmeshRole.VolumeShell;
            return SubmeshRole.KeepAlways;
        }

        /// <summary>Build the full extracted strand groom for a character.</summary>
        public static ExtractedHairGroom Extract(
            GameObject character,
            IReadOnlyList<SkinnedMeshRenderer> hairRenderers,
            string styleId,
            bool isFemale,
            float hairlineSlider,
            HairStrandMode mode,
            HairEdgesMode edgesMode,
            float flyawayAmount,
            out HeadFrame headFrame,
            string hairlineShape = "")
        {
            var groom = new ExtractedHairGroom
            {
                mode = mode,
                edgesMode = edgesMode,
                category = HairStrandSystem.ClassifyStyle(styleId, hairRenderers),
            };

            if (!TryComputeHeadFrame(character, out headFrame) || mode == HairStrandMode.Legacy)
                return groom;
            Mark("head frame");

            float densityScale = Mathf.Clamp(HairStrandSystem.DensityScale, 0.25f, 1.5f);
            bool replaceMode = mode == HairStrandMode.Strands;
            bool hybridMode = mode == HairStrandMode.Hybrid;

            // Collect hairline contour & crown points from Hair:* meshes while extracting guides
            var capHairlineY = new float[36];
            var capHairlineHas = new bool[36];
            for (int i = 0; i < 36; i++) capHairlineY[i] = float.MaxValue;
            var crownAnchors = new List<(Vector3 posLocal, Vector3 normLocal)>();

            var cardSpecs = new List<CardGuideGroup>();
            var tubeGuides = new List<(ExtractedGuide guide, SubmeshRole role, float meanRadius, float length)>();
            var volumeSamples = new List<(Vector3 posLocal, Vector3 posWorld, Vector3 normLocal, Vector3 normWorld)>();

            Matrix4x4 worldToHead = headFrame.headBone.worldToLocalMatrix;

            if (hairRenderers != null)
            {
                for (int rIdx = 0; rIdx < hairRenderers.Count; rIdx++)
                {
                    var smr = hairRenderers[rIdx];
                    if (smr == null || smr.sharedMesh == null || !smr.gameObject.activeInHierarchy) continue;
                    var srcMesh = smr.sharedMesh;
                    var mats = smr.sharedMaterials;
                    if (mats == null || mats.Length == 0) continue;

                    var baked = new Mesh();
                    smr.BakeMesh(baked, true);
                    var verts = baked.vertices;
                    var norms = baked.normals;
                    if (verts == null || verts.Length == 0)
                    {
                        UnityEngine.Object.DestroyImmediate(baked);
                        continue;
                    }
                    bool hasNorms = norms != null && norms.Length == verts.Length;

                    // BakeMesh does not always copy colors/UVs on older platforms; read colors & UVs from sharedMesh (identical vertex count!),
                    // once per hair mesh (SourceOf: the same for everyone wearing it)
                    var src = srcMesh.isReadable ? SourceOf(srcMesh) : null;
                    var colors = src != null && src.colors.Length == verts.Length ? src.colors : baked.colors;
                    var uvs = src != null && src.uv.Length == verts.Length ? src.uv : baked.uv;
                    bool hasColors = colors != null && colors.Length == verts.Length;
                    bool hasUVs = uvs != null && uvs.Length == verts.Length;
                    Mark("bake hair");

                    Matrix4x4 smrToWorld = smr.transform.localToWorldMatrix;
                    Matrix4x4 smrToHead = worldToHead * smrToWorld;
                    Matrix4x4 smrDirToHead = smrToHead.inverse.transpose;
                    Matrix4x4 smrDirToWorld = smrToWorld.inverse.transpose;

                    // Pre-transform vertices to world & head-local once per renderer
                    var worldPts = new Vector3[verts.Length];
                    var headPts = new Vector3[verts.Length];
                    TransformAll(verts, smrToWorld, worldToHead, worldPts, headPts);
                    Mark("transform");

                    int subCount = Mathf.Min(srcMesh.subMeshCount, mats.Length);
                    for (int s = 0; s < subCount; s++)
                    {
                        var role = ClassifyMaterial(mats[s]);
                        var tris = src != null ? src.Triangles(srcMesh, s) : baked.GetTriangles(s);
                        Mark("triangles");
                        if (tris == null || tris.Length < 3) continue;

                        // Harvest hairline edge + crown points from scalp cap & strand roots
                        if (role == SubmeshRole.KeepAlways && mats[s] != null && mats[s].name.Contains("Cap"))
                        {
                            HarvestCapHairlineAndCrown(tris, headPts, norms, hasNorms, smrDirToHead, headFrame, capHairlineY, capHairlineHas, crownAnchors,
                                src?.FirstSeen(s, tris));
                            Mark("cap hairline");
                            continue;
                        }
                        if (role == SubmeshRole.KeepAlways || role == SubmeshRole.LegacyEdges || role == SubmeshRole.LegacyFuzz)
                            continue;

                        // Also record root vertices near scalp for hairline contour detection
                        HarvestRootHairline(tris, headPts, colors, hasColors, headFrame, capHairlineY, capHairlineHas, src?.FirstSeen(s, tris));
                        Mark("root hairline");

                        if (role == SubmeshRole.BraidTubes || role == SubmeshRole.TwistTubes || role == SubmeshRole.LocTubes)
                        {
                            ExtractTubeComponents(tris, worldPts, headPts, colors, hasColors, uvs, hasUVs,
                                headFrame, role, tubeGuides, src?.Components(s, tris));
                            Mark("tube components");
                        }
                        else if (role == SubmeshRole.Cards)
                        {
                            ExtractCardComponents(tris, worldPts, headPts, norms, hasNorms, smrDirToHead,
                                colors, hasColors, uvs, hasUVs, headFrame, groom.category, cardSpecs, src?.Components(s, tris));
                            Mark("card components");
                        }
                        else if (role == SubmeshRole.VolumeShell && groom.category != HairMeshCategory.Short3D)
                        {
                            SampleVolumeSurface(tris, worldPts, headPts, norms, hasNorms, smrDirToHead, smrDirToWorld,
                                headFrame, volumeSamples);
                            Mark("volume surface");
                        }
                    }

                    UnityEngine.Object.DestroyImmediate(baked);
                    Mark("free bake");
                }
            }

            int rngSeed = (styleId ?? "hair").GetHashCode() ^ (isFemale ? 0x5F37 : 0x1A2B);
            var rng = new System.Random(rngSeed);

            // 1. Register guides and synthesize main geometric strands + style-specific flyaways
            if (cardSpecs.Count > 0)
            {
                BuildCardGroom(groom, cardSpecs, headFrame, replaceMode, hybridMode, densityScale, flyawayAmount, rng);
                Mark("card groom");
            }
            if (tubeGuides.Count > 0)
            {
                BuildTubeGroom(groom, tubeGuides, headFrame, replaceMode, hybridMode, densityScale, flyawayAmount, rng);
                Mark("tube groom");
            }
            if (volumeSamples.Count > 0 && cardSpecs.Count == 0 && tubeGuides.Count == 0)
            {
                BuildVolumeGroom(groom, volumeSamples, headFrame, densityScale, flyawayAmount, rng);
                Mark("volume groom");
            }

            // 2. Crown & part backlit halo flyaways (breaks up helmet-smooth crown silhouettes on ALL mesh styles!)
            if (flyawayAmount > 0.02f && (crownAnchors.Count > 0 || groom.guides.Count > 0))
            {
                AddCrownFlyaways(groom, crownAnchors, headFrame, flyawayAmount, densityScale, rng);
                Mark("crown flyaways");
            }

            // 3. Skin-conforming individual Baby Hairs & Laid Edges projected onto the live baked Body head mesh
            if (edgesMode != HairEdgesMode.None)
            {
                var bodySmr = BodyBind.BodyRenderer(character);
                var skinSurface = HeadSkinSurface.Build(bodySmr, headFrame);
                Mark("skin surface");
                if (skinSurface.Count > 50)
                {
                    bool isParted = HairStyles.IsParted(styleId) ||
                                    (styleId != null && (styleId.Contains("silk_press") || styleId.Contains("body_wave") || styleId.Contains("sew_in") || styleId.Contains("curtain")));
                    bool hasNapeExposed = styleId != null && (styleId.Contains("ponytail") || styleId.Contains("bun") || styleId.Contains("puff") || styleId.Contains("bantu") || styleId.Contains("updo"));
                    float foreheadDeltaY = 0f;
                    if (character != null && character.TryGetComponent<CharacterBlendshapes>(out var bs))
                    {
                        float tallMax = isFemale ? 0.013f : 0.015f;
                        float shortMax = isFemale ? 0.010f : 0.011f;
                        foreheadDeltaY = bs.Get("FaceForeheadTall") * tallMax - bs.Get("FaceForeheadShort") * shortMax;
                    }
                    GenerateBabyHairsAndEdges(groom, skinSurface, headFrame, capHairlineY, capHairlineHas,
                        isFemale, hairlineSlider, hairlineShape, foreheadDeltaY, edgesMode, isParted, hasNapeExposed, densityScale, rng);
                    Mark("edges");
                }
            }

            if (groom.guides.Count > 0)
            {
                var radList = new List<float>(groom.guides.Count);
                for (int gi = 0; gi < groom.guides.Count; gi++)
                {
                    var rs = groom.guides[gi].radii;
                    if (rs == null || rs.Length == 0) continue;
                    float sum = 0f;
                    for (int bi = 0; bi < rs.Length; bi++) sum += rs[bi];
                    radList.Add(sum / rs.Length);
                }
                if (radList.Count > 0)
                {
                    radList.Sort();
                    groom.MedianGuideRadius = radList[radList.Count / 2];
                }
            }

            return groom;
        }

        // ------------------------------------------------------------------ hairline & crown harvesting

        static void HarvestCapHairlineAndCrown(
            int[] tris, Vector3[] headPts, Vector3[] norms, bool hasNorms, Matrix4x4 dirToHead,
            HeadFrame frame, float[] hairlineY, bool[] hairlineHas, List<(Vector3, Vector3)> crownAnchors, int[] firstSeen = null)
        {
            var order = firstSeen ?? FirstSeenOf(tris, headPts.Length);
            for (int i = 0; i < order.Length; i++)
            {
                int vi = order[i];
                Vector3 pLocal = headPts[vi];
                Vector3 pAnat = frame.HeadLocalToAnat(pLocal);
                float dx = pAnat.x - frame.skullCenterAnat.x;
                float dz = pAnat.z - frame.skullCenterAnat.z;
                float rXZ = Mathf.Sqrt(dx * dx + dz * dz);
                if (rXZ < 0.015f) continue;

                // Hairline contour: lowest cap vertices around the perimeter (front forehead, temples, nape)
                float theta = Mathf.Atan2(dx, dz); // 0 = front forehead, +-PI = back nape
                int bin = Mathf.Clamp(Mathf.FloorToInt(((theta + Mathf.PI) / TwoPi) * 36f), 0, 35);
                if (pAnat.y > frame.eyeY - 0.11f && pAnat.y < frame.eyeY + 0.13f && pAnat.y < hairlineY[bin])
                {
                    hairlineY[bin] = pAnat.y;
                    hairlineHas[bin] = true;
                }

                // Crown points for upper silhouette flyaways
                if (pAnat.y > frame.eyeY + 0.055f && crownAnchors.Count < 400)
                {
                    Vector3 nLocal = hasNorms ? dirToHead.MultiplyVector(norms[vi]).normalized : frame.upLocal;
                    crownAnchors.Add((pLocal, nLocal));
                }
            }
        }

        static void HarvestRootHairline(
            int[] tris, Vector3[] headPts, Color[] colors, bool hasColors,
            HeadFrame frame, float[] hairlineY, bool[] hairlineHas, int[] firstSeen = null)
        {
            if (!hasColors) return;
            var order = firstSeen ?? FirstSeenOf(tris, headPts.Length);
            for (int i = 0; i < order.Length; i++)
            {
                int vi = order[i];
                if (colors[vi].g > 0.10f) continue; // roots only
                Vector3 pAnat = frame.HeadLocalToAnat(headPts[vi]);
                float dx = pAnat.x - frame.skullCenterAnat.x;
                float dz = pAnat.z - frame.skullCenterAnat.z;
                if (dx * dx + dz * dz > 0.13f * 0.13f) continue;
                float theta = Mathf.Atan2(dx, dz);
                int bin = Mathf.Clamp(Mathf.FloorToInt(((theta + Mathf.PI) / TwoPi) * 36f), 0, 35);
                // Forehead/temple roots stay above eyeY - 0.025; nape roots can go down to eyeY - 0.10
                float minY = Mathf.Abs(theta) > 2.0f ? frame.eyeY - 0.10f : frame.eyeY - 0.015f;
                if (pAnat.y > minY && pAnat.y < frame.eyeY + 0.12f && pAnat.y < hairlineY[bin])
                {
                    hairlineY[bin] = pAnat.y;
                    hairlineHas[bin] = true;
                }
            }
        }

        // ------------------------------------------------------------------ what a hair mesh gives every character wearing it

        /// <summary>What the strand build reads from a hair mesh that is the same for everyone wearing it (2026-12-05,
        /// work/spawn_share/STATUS.md): its colors and UVs, each submesh's triangles and their connected components (cards, tubes).
        /// Read once per mesh instead of on every spawn; a fitted copy uses its source mesh's (<see cref="HairClothPush.SourceId"/>: the
        /// same arrays). Only ever read.</summary>
        sealed class SourceData
        {
            public int vertexCount;
            public int[] indexCounts;
            public Color[] colors;
            public Vector2[] uv;
            public int[][] tris;
            public List<List<int>>[] components;
            public int[][] firstSeen;

            public int[] Triangles(Mesh mesh, int s) => tris[s] ??= mesh.GetTriangles(s);
            public List<List<int>> Components(int s, int[] t) => components[s] ??= FindConnectedComponents(t, vertexCount);
            /// <summary>The submesh's vertices in the order its triangles first name them (the hairline harvests' walk).</summary>
            public int[] FirstSeen(int s, int[] t) => firstSeen[s] ??= FirstSeenOf(t, vertexCount);
        }

        /// <summary>The last few hair meshes' (~5-10 MB each for a long style).</summary>
        static readonly LruCache<EntityId, SourceData> Sources = new LruCache<EntityId, SourceData>(4);

        /// <summary>Forgets the hair meshes' data read so far (SlopCharacters.ReleaseUnused): read again at the next strand build.</summary>
        public static void ForgetMeshData() => Sources.Clear();

        static SourceData SourceOf(Mesh mesh)
        {
            var id = HairClothPush.SourceId(mesh);
            int subs = mesh.subMeshCount;
            if (Sources.TryGetValue(id, out var known) && known.vertexCount == mesh.vertexCount && known.indexCounts.Length == subs)
            {
                bool same = true;
                for (int sm = 0; sm < subs && same; sm++) same = known.indexCounts[sm] == (int)mesh.GetIndexCount(sm);
                if (same) return known;
            }
            var data = new SourceData
            {
                vertexCount = mesh.vertexCount,
                indexCounts = new int[subs],
                colors = mesh.colors,
                uv = mesh.uv,
                tris = new int[subs][],
                components = new List<List<int>>[subs],
                firstSeen = new int[subs][],
            };
            for (int sm = 0; sm < subs; sm++) data.indexCounts[sm] = (int)mesh.GetIndexCount(sm);
            Sources[id] = data;
            return data;
        }

        /// <summary>Each index's vertex once, in the order the triangles first name it (what a HashSet walk over the indices visits).</summary>
        static int[] FirstSeenOf(int[] tris, int vertexCount)
        {
            var seen = new bool[vertexCount];
            var order = new List<int>();
            for (int i = 0; i < tris.Length; i++)
            {
                int vi = tris[i];
                if (seen[vi]) continue;
                seen[vi] = true;
                order.Add(vi);
            }
            return order.ToArray();
        }

        const int Chunk = 4096;

        /// <summary>Every vertex to world and head space: the old two statements per vertex, on every core (2026-12-05,
        /// work/strand_speed).</summary>
        static void TransformAll(Vector3[] verts, Matrix4x4 toWorld, Matrix4x4 toHead, Vector3[] worldPts, Vector3[] headPts)
        {
            int chunks = (verts.Length + Chunk - 1) / Chunk;
            System.Threading.Tasks.Parallel.For(0, chunks, c =>
            {
                int end = Math.Min(verts.Length, (c + 1) * Chunk);
                for (int v = c * Chunk; v < end; v++)
                {
                    worldPts[v] = toWorld.MultiplyPoint3x4(verts[v]);
                    headPts[v] = toHead.MultiplyPoint3x4(worldPts[v]);
                }
            });
        }

        // ------------------------------------------------------------------ union-find connected components

        static List<List<int>> FindConnectedComponents(int[] tris, int vertexCount)
        {
            var parent = new int[vertexCount];
            var used = new bool[vertexCount];
            for (int i = 0; i < vertexCount; i++) parent[i] = i;

            int Find(int x)
            {
                while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; }
                return x;
            }
            void Union(int a, int b)
            {
                int ra = Find(a), rb = Find(b);
                if (ra != rb) parent[rb] = ra;
            }

            for (int i = 0; i + 2 < tris.Length; i += 3)
            {
                int a = tris[i], b = tris[i + 1], c = tris[i + 2];
                used[a] = used[b] = used[c] = true;
                Union(a, b);
                Union(b, c);
            }

            var map = new Dictionary<int, List<int>>();
            for (int i = 0; i < vertexCount; i++)
            {
                if (!used[i]) continue;
                int r = Find(i);
                if (!map.TryGetValue(r, out var list))
                    map[r] = list = new List<int>(32);
                list.Add(i);
            }
            return new List<List<int>>(map.Values);
        }

        // ------------------------------------------------------------------ tube extraction (braids / twists / locs)

        static void ExtractTubeComponents(
            int[] tris, Vector3[] worldPts, Vector3[] headPts,
            Color[] colors, bool hasColors, Vector2[] uvs, bool hasUVs,
            HeadFrame frame, SubmeshRole role,
            List<(ExtractedGuide guide, SubmeshRole role, float meanRadius, float length)> outList,
            List<List<int>> knownComponents = null)
        {
            var comps = knownComponents ?? FindConnectedComponents(tris, worldPts.Length);

            // each tube on its own core, by the old statements (TubeGuideOf), added in the old order (2026-12-05, work/strand_speed)
            var found = new (ExtractedGuide guide, SubmeshRole role, float meanRadius, float length)?[comps.Count];
            System.Threading.Tasks.Parallel.For(0, comps.Count, ci =>
                found[ci] = TubeGuideOf(ci, comps[ci], worldPts, headPts, colors, hasColors, uvs, hasUVs, frame, role));
            for (int ci = 0; ci < found.Length; ci++)
                if (found[ci].HasValue) outList.Add(found[ci].Value);

        }

        static (ExtractedGuide guide, SubmeshRole role, float meanRadius, float length)? TubeGuideOf(
            int ci, List<int> verts, Vector3[] worldPts, Vector3[] headPts,
            Color[] colors, bool hasColors, Vector2[] uvs, bool hasUVs, HeadFrame frame, SubmeshRole role)
        {
            const int N = HairStrandSystem.NodesPerGuide;
            var sumL = new Vector3[N];
            var sumW = new Vector3[N];
            var cnt = new int[N];
            var radSum = new float[N];

            if (verts.Count < 8) return null;

            // Determine root->tip parameter t in [0..1]
            float minG = float.MaxValue, maxG = float.MinValue;
            if (hasColors)
            {
                for (int k = 0; k < verts.Count; k++)
                {
                    float g = colors[verts[k]].g;
                    if (g < minG) minG = g;
                    if (g > maxG) maxG = g;
                }
            }
            bool useG = hasColors && (maxG - minG) > 0.15f;

            // Fallback axis: from vertex closest to skull center -> farthest
            Vector3 axisStart = Vector3.zero, axisDir = Vector3.down;
            float axisSpan = 0.01f;
            if (!useG)
            {
                float bestD = float.MaxValue, farD = -1f;
                Vector3 nearP = headPts[verts[0]], farP = headPts[verts[0]];
                Vector3 skullLocal = frame.AnatToHeadLocal(frame.skullCenterAnat);
                for (int k = 0; k < verts.Count; k++)
                {
                    float d = (headPts[verts[k]] - skullLocal).sqrMagnitude;
                    if (d < bestD) { bestD = d; nearP = headPts[verts[k]]; }
                    if (d > farD) { farD = d; farP = headPts[verts[k]]; }
                }
                axisStart = nearP;
                Vector3 diff = farP - nearP;
                axisSpan = Mathf.Max(0.01f, diff.magnitude);
                axisDir = diff / axisSpan;
            }

            Array.Clear(sumL, 0, N);
            Array.Clear(sumW, 0, N);
            Array.Clear(cnt, 0, N);
            Array.Clear(radSum, 0, N);

            var vertBins = new int[verts.Count];
            var vertT = new float[verts.Count];
            for (int k = 0; k < verts.Count; k++)
            {
                int vi = verts[k];
                float t = useG
                    ? Mathf.Clamp01((colors[vi].g - minG) / (maxG - minG))
                    : Mathf.Clamp01(Vector3.Dot(headPts[vi] - axisStart, axisDir) / axisSpan);
                int b = Mathf.Clamp(Mathf.RoundToInt(t * (N - 1)), 0, N - 1);
                vertT[k] = t;
                vertBins[k] = b;
                sumL[b] += headPts[vi];
                sumW[b] += worldPts[vi];
                cnt[b]++;
            }

            var restLocal = new Vector3[N];
            var initWorld = new Vector3[N];
            var radii = new float[N];
            var thicknesses = new float[N];

            int firstValid = -1, lastValid = -1;
            for (int b = 0; b < N; b++)
            {
                if (cnt[b] > 0)
                {
                    restLocal[b] = sumL[b] / cnt[b];
                    initWorld[b] = sumW[b] / cnt[b];
                    if (firstValid < 0) firstValid = b;
                    lastValid = b;
                }
            }
            if (firstValid < 0 || lastValid <= firstValid) return null;

            // Fill any empty bins cleanly
            FillEmptyBins(restLocal, initWorld, cnt, firstValid, lastValid);

            // Measure true perpendicular distance to the continuous polyline centerline (never axial slice error!)
            for (int k = 0; k < verts.Count; k++)
            {
                float f = vertT[k] * (N - 1);
                int i0 = Mathf.Clamp(Mathf.FloorToInt(f), 0, N - 2);
                float frac = f - i0;
                Vector3 axisPt = Vector3.Lerp(restLocal[i0], restLocal[i0 + 1], frac);
                Vector3 segDir = restLocal[i0 + 1] - restLocal[i0];
                Vector3 delta = headPts[verts[k]] - axisPt;
                float segSq = segDir.sqrMagnitude;
                if (segSq > 1e-10f)
                    delta -= segDir * (Vector3.Dot(delta, segDir) / segSq);
                radSum[vertBins[k]] += delta.magnitude;
            }
            float meanRad = 0f;
            int radBins = 0;
            for (int b = 0; b < N; b++)
            {
                if (cnt[b] > 0)
                {
                    radii[b] = Mathf.Clamp(radSum[b] / cnt[b], 0.0014f, 0.012f);
                    meanRad += radii[b];
                    radBins++;
                }
            }
            meanRad = radBins > 0 ? meanRad / radBins : 0.0035f;
            for (int b = 0; b < N; b++)
            {
                if (radii[b] <= 0f) radii[b] = meanRad;
                thicknesses[b] = radii[b];
            }

            // Light interior smoothing to remove faceted discretization jitter while preserving curve bends
            LightSmoothCurve(restLocal);
            LightSmoothCurve(initWorld);

            float len = CurveLength(restLocal);
            if (len < 0.018f) return null;

            Vector3 rootAnat = frame.HeadLocalToAnat(restLocal[0]);
            Vector3 tipAnat = frame.HeadLocalToAnat(restLocal[N - 1]);
            Vector3 outN = frame.DirAnatToHeadLocal(new Vector3(rootAnat.x, 0.25f, rootAnat.z));
            Vector3 t0 = (restLocal[1] - restLocal[0]).normalized;
            Vector3 n0 = Vector3.ProjectOnPlane(outN, t0);
            if (n0.sqrMagnitude < 1e-4f) n0 = Vector3.ProjectOnPlane(frame.fwdLocal, t0);
            n0 = n0.sqrMagnitude > 1e-5f ? n0.normalized : frame.rightLocal;

            var kind = role == SubmeshRole.BraidTubes ? HairStrandKind.BraidPlait3
                     : role == SubmeshRole.TwistTubes ? HairStrandKind.TwistHelix2
                     : HairStrandKind.LocCoil;

            var guide = new ExtractedGuide
            {
                restLocal = restLocal,
                initWorld = initWorld,
                radii = radii,
                thicknesses = thicknesses,
                rootNormalLocal = n0,
                kind = kind,
                stiffnessScale = role == SubmeshRole.LocTubes ? 1.25f : 1.05f,
                dragScale = role == SubmeshRole.LocTubes ? 0.85f : 0.95f,
                phaseSeed = hasColors ? colors[verts[0]].b : (ci * 0.6180339f) % 1f,
                componentId = ci,
                spineIndex = 0,
                spineCount = 1,
                isFrontSide = tipAnat.z > 0.025f,
            };
            return (guide, role, meanRad, len);
                }

        // ------------------------------------------------------------------ card extraction (silk press, body wave, ponytail, bob...)

        sealed class CardGuideGroup
        {
            public readonly List<ExtractedGuide> spines = new List<ExtractedGuide>();
            public float area;
            public float width;
            public float length;
        }

        static void ExtractCardComponents(
            int[] tris, Vector3[] worldPts, Vector3[] headPts, Vector3[] norms, bool hasNorms, Matrix4x4 dirToHead,
            Color[] colors, bool hasColors, Vector2[] uvs, bool hasUVs,
            HeadFrame frame, HairMeshCategory category, List<CardGuideGroup> outGroups, List<List<int>> knownComponents = null)
        {
            var comps = knownComponents ?? FindConnectedComponents(tris, worldPts.Length);

            // Decide spine split count based on total card count so we stay in the 130..210 guide sweet spot
            int maxSpinesPerCard = comps.Count > 110 ? 1 : comps.Count > 55 ? 2 : 3;

            // each card on its own core, by the old statements (CardGroupOf), added in the old order (2026-12-05, work/strand_speed)
            var groups = new CardGuideGroup[comps.Count];
            System.Threading.Tasks.Parallel.For(0, comps.Count, ci =>
                groups[ci] = CardGroupOf(ci, comps[ci], maxSpinesPerCard, worldPts, headPts, norms, hasNorms, dirToHead,
                    colors, hasColors, uvs, hasUVs, frame, category));
            for (int ci = 0; ci < groups.Length; ci++)
                if (groups[ci] != null) outGroups.Add(groups[ci]);

        }

        static CardGuideGroup CardGroupOf(int ci, List<int> verts, int maxSpinesPerCard, Vector3[] worldPts, Vector3[] headPts,
            Vector3[] norms, bool hasNorms, Matrix4x4 dirToHead, Color[] colors, bool hasColors, Vector2[] uvs, bool hasUVs,
            HeadFrame frame, HairMeshCategory category)
        {
            const int N = HairStrandSystem.NodesPerGuide;

            if (verts.Count < 4) return null;

            // Determine along-strand t (vertex color G or UV.y) and across-card u (UV.x)
            float minG = float.MaxValue, maxG = float.MinValue;
            float minU = float.MaxValue, maxU = float.MinValue;
            float minV = float.MaxValue, maxV = float.MinValue;
            for (int k = 0; k < verts.Count; k++)
            {
                int vi = verts[k];
                if (hasColors) { float g = colors[vi].g; if (g < minG) minG = g; if (g > maxG) maxG = g; }
                if (hasUVs)
                {
                    float u = uvs[vi].x, v = uvs[vi].y;
                    if (u < minU) minU = u; if (u > maxU) maxU = u;
                    if (v < minV) minV = v; if (v > maxV) maxV = v;
                }
            }
            bool useG = hasColors && (maxG - minG) > 0.12f;
            bool useU = hasUVs && (maxU - minU) > 0.05f;
            bool useV = !useG && hasUVs && (maxV - minV) > 0.10f;

            // Measure card physical width near mid-length (left u < 0.25 vs right u > 0.75)
            Vector3 leftSum = Vector3.zero, rightSum = Vector3.zero, normSum = Vector3.zero;
            int leftCnt = 0, rightCnt = 0;
            Vector3 skullLocal = frame.AnatToHeadLocal(frame.skullCenterAnat);

            // If using UV.y fallback, check whether v=0 or v=1 is closer to skull
            bool invertV = false;
            if (useV)
            {
                float dLo = 0f, dHi = 0f; int cLo = 0, cHi = 0;
                for (int k = 0; k < verts.Count; k++)
                {
                    int vi = verts[k];
                    float vn = (uvs[vi].y - minV) / (maxV - minV);
                    float d = (headPts[vi] - skullLocal).magnitude;
                    if (vn < 0.2f) { dLo += d; cLo++; }
                    else if (vn > 0.8f) { dHi += d; cHi++; }
                }
                if (cLo > 0 && cHi > 0 && (dLo / cLo) > (dHi / cHi)) invertV = true;
            }

            // Compute principal axis fallback if neither G nor UV.y works
            Vector3 axisStart = headPts[verts[0]], axisDir = Vector3.down;
            float axisSpan = 0.01f;
            if (!useG && !useV)
            {
                float bestD = float.MaxValue, farD = -1f;
                Vector3 nearP = headPts[verts[0]], farP = headPts[verts[0]];
                for (int k = 0; k < verts.Count; k++)
                {
                    float d = (headPts[verts[k]] - skullLocal).sqrMagnitude;
                    if (d < bestD) { bestD = d; nearP = headPts[verts[k]]; }
                    if (d > farD) { farD = d; farP = headPts[verts[k]]; }
                }
                axisStart = nearP;
                Vector3 diff = farP - nearP;
                axisSpan = Mathf.Max(0.01f, diff.magnitude);
                axisDir = diff / axisSpan;
            }

            var tVals = new float[verts.Count];
            var uVals = new float[verts.Count];
            for (int k = 0; k < verts.Count; k++)
            {
                int vi = verts[k];
                float t;
                if (useG) t = Mathf.Clamp01((colors[vi].g - minG) / (maxG - minG));
                else if (useV)
                {
                    float vn = Mathf.Clamp01((uvs[vi].y - minV) / (maxV - minV));
                    t = invertV ? 1f - vn : vn;
                }
                else t = Mathf.Clamp01(Vector3.Dot(headPts[vi] - axisStart, axisDir) / axisSpan);
                tVals[k] = t;

                float u = useU ? Mathf.Clamp01((uvs[vi].x - minU) / (maxU - minU)) : 0.5f;
                uVals[k] = u;

                if (t >= 0.20f && t <= 0.80f)
                {
                    if (u <= 0.30f) { leftSum += headPts[vi]; leftCnt++; }
                    else if (u >= 0.70f) { rightSum += headPts[vi]; rightCnt++; }
                }
                if (hasNorms) normSum += dirToHead.MultiplyVector(norms[vi]);
            }

            float cardWidth = (leftCnt > 0 && rightCnt > 0)
                ? ((rightSum / rightCnt) - (leftSum / leftCnt)).magnitude
                : 0.022f;
            cardWidth = Mathf.Clamp(cardWidth, 0.008f, 0.14f);

            int spineCount = !useU ? 1
                : (cardWidth > 0.048f ? Mathf.Min(3, maxSpinesPerCard)
                : cardWidth > 0.020f ? Mathf.Min(2, maxSpinesPerCard) : 1);

            var group = new CardGuideGroup { width = cardWidth };
            float perSpineHalfW = (cardWidth / spineCount) * 0.48f;
            float cardThickness = Mathf.Clamp(cardWidth * 0.12f, 0.0020f, 0.0052f);

            for (int sp = 0; sp < spineCount; sp++)
            {
                float uCenter = spineCount == 1 ? 0.5f : (sp + 0.5f) / spineCount;
                float uHalfBand = (0.60f / spineCount);

                var sumL = new Vector3[N];
                var sumW = new Vector3[N];
                var wSum = new float[N];
                var cnt = new int[N];
                var binHalfW = new float[N];
                var binLeft = new Vector3[N];
                var binRight = new Vector3[N];
                var binLC = new int[N];
                var binRC = new int[N];

                for (int k = 0; k < verts.Count; k++)
                {
                    float du = Mathf.Abs(uVals[k] - uCenter);
                    if (spineCount > 1 && du > uHalfBand) continue;
                    int vi = verts[k];
                    float w = Mathf.Max(0.15f, 1f - du / Mathf.Max(0.05f, uHalfBand));
                    int b = Mathf.Clamp(Mathf.RoundToInt(tVals[k] * (N - 1)), 0, N - 1);
                    sumL[b] += headPts[vi] * w;
                    sumW[b] += worldPts[vi] * w;
                    wSum[b] += w;
                    cnt[b]++;

                    if (uVals[k] <= uCenter) { binLeft[b] += headPts[vi]; binLC[b]++; }
                    else { binRight[b] += headPts[vi]; binRC[b]++; }
                }

                var restLocal = new Vector3[N];
                var initWorld = new Vector3[N];
                int firstValid = -1, lastValid = -1;
                for (int b = 0; b < N; b++)
                {
                    if (wSum[b] > 0f)
                    {
                        restLocal[b] = sumL[b] / wSum[b];
                        initWorld[b] = sumW[b] / wSum[b];
                        if (firstValid < 0) firstValid = b;
                        lastValid = b;
                    }
                }
                if (firstValid < 0 || lastValid <= firstValid) continue;
                FillEmptyBins(restLocal, initWorld, cnt, firstValid, lastValid);

                // Compute exact width vector & half-width per bin so child strands fill the exact card sheet width!
                var radii = new float[N];
                var thicknesses = new float[N];
                Vector3 acrossDirSum = Vector3.zero;
                for (int b = 0; b < N; b++)
                {
                    if (binLC[b] > 0 && binRC[b] > 0)
                    {
                        Vector3 dAcross = (binRight[b] / binRC[b]) - (binLeft[b] / binLC[b]);
                        float wMag = dAcross.magnitude;
                        if (wMag > 0.001f)
                        {
                            acrossDirSum += dAcross / wMag;
                            // binLeft (~u=0.25) to binRight (~u=0.75) spans ~0.5 * cardWidth = 1.0 * halfWidth
                            binHalfW[b] = Mathf.Clamp(wMag * 0.94f, 0.0028f, perSpineHalfW * 1.15f);
                        }
                    }
                    radii[b] = binHalfW[b] > 0f ? binHalfW[b] : perSpineHalfW;
                    // Mesh geometry already tapers roots and tips; keep only a gentle end taper so subsampled cards stay dense
                    float tipFrac = b / (float)(N - 1);
                    float rootTight = Mathf.Lerp(0.94f, 1.0f, Smooth01(0.0f, 0.14f, tipFrac));
                    radii[b] *= rootTight * Mathf.Lerp(1.0f, 0.88f, Smooth01(0.88f, 1.0f, tipFrac));
                    thicknesses[b] = cardThickness * Mathf.Lerp(0.60f, 1.05f, tipFrac);
                }

                // Preserve exact scalp curvature (k=0..2) and real wave crests on wavy/curly styles!
                if (category == HairMeshCategory.CardsStraight)
                {
                    SmoothCurveLower(restLocal, 3, 1);
                    SmoothCurveLower(initWorld, 3, 1);
                }
                float len = CurveLength(restLocal);
                if (len < 0.006f) continue;

                // Root normal N0 points ACROSS the card width (so offsetN spreads strands cleanly across the card, and offsetB = B = cross(T,N) adds 3D sheet thickness!)
                Vector3 t0 = (restLocal[1] - restLocal[0]).normalized;
                Vector3 n0;
                if (acrossDirSum.sqrMagnitude > 1e-4f)
                    n0 = Vector3.ProjectOnPlane(acrossDirSum.normalized, t0);
                else if (leftCnt > 0 && rightCnt > 0)
                    n0 = Vector3.ProjectOnPlane((rightSum / rightCnt) - (leftSum / leftCnt), t0);
                else
                {
                    Vector3 surfN = normSum.sqrMagnitude > 1e-4f ? normSum.normalized : frame.fwdLocal;
                    n0 = Vector3.Cross(t0, surfN);
                }
                if (n0.sqrMagnitude < 1e-5f) n0 = Vector3.ProjectOnPlane(frame.rightLocal, t0);
                n0 = n0.sqrMagnitude > 1e-5f ? n0.normalized : frame.rightLocal;

                Vector3 tipAnat = frame.HeadLocalToAnat(restLocal[N - 1]);
                var guide = new ExtractedGuide
                {
                    restLocal = restLocal,
                    initWorld = initWorld,
                    radii = radii,
                    thicknesses = thicknesses,
                    rootNormalLocal = n0,
                    kind = HairStrandKind.SmoothCard,
                    stiffnessScale = category == HairMeshCategory.CardsCurly ? 1.0f
                                   : category == HairMeshCategory.CardsWavy ? 0.88f : 0.78f,
                    dragScale = 1.12f,
                    phaseSeed = hasColors ? colors[verts[0]].b : (ci * 0.6180339f + sp * 0.27f) % 1f,
                    componentId = ci,
                    spineIndex = sp,
                    spineCount = spineCount,
                    isFrontSide = tipAnat.z > 0.025f,
                };
                group.spines.Add(guide);
                group.length = Mathf.Max(group.length, len);
            }

            if (group.spines.Count == 0) return null;
            group.area = group.width * group.length;
            return group;
                }

        // ------------------------------------------------------------------ volume surface sampling (afro / puff / bun)

        static void SampleVolumeSurface(
            int[] tris, Vector3[] worldPts, Vector3[] headPts, Vector3[] norms, bool hasNorms,
            Matrix4x4 dirToHead, Matrix4x4 dirToWorld, HeadFrame frame,
            List<(Vector3 posLocal, Vector3 posWorld, Vector3 normLocal, Vector3 normWorld)> outSamples)
        {
            Vector3 skullLocal = frame.AnatToHeadLocal(frame.skullCenterAnat);
            // Scan the ENTIRE mesh (never break early halfway through the triangle array, which left one half of the head bare!)
            // then uniformly subsample across the full head so coils cover both sides symmetrically.
            int triCount = tris.Length / 3;
            int step = Mathf.Max(1, triCount / 900);
            var cellTaken = new HashSet<Vector3Int>();
            const float minSpacing = 0.014f; // 1.4 cm minimum spacing between coily guides
            var candidates = new List<(Vector3 posLocal, Vector3 posWorld, Vector3 normLocal, Vector3 normWorld)>();

            for (int t = 0; t < triCount; t += step)
            {
                int a = tris[t * 3], b = tris[t * 3 + 1], c = tris[t * 3 + 2];
                Vector3 pL = (headPts[a] + headPts[b] + headPts[c]) * (1f / 3f);
                Vector3 pW = (worldPts[a] + worldPts[b] + worldPts[c]) * (1f / 3f);
                Vector3 pAnat = frame.HeadLocalToAnat(pL);
                // Keep outer visible crown/puff area above ear/nape
                if (pAnat.y < frame.eyeY - 0.04f) continue;

                var cell = new Vector3Int(
                    Mathf.FloorToInt(pL.x / minSpacing),
                    Mathf.FloorToInt(pL.y / minSpacing),
                    Mathf.FloorToInt(pL.z / minSpacing));
                if (!cellTaken.Add(cell)) continue;

                Vector3 nL = hasNorms
                    ? dirToHead.MultiplyVector(norms[a] + norms[b] + norms[c]).normalized
                    : (pL - skullLocal).normalized;
                Vector3 nW = hasNorms
                    ? dirToWorld.MultiplyVector(norms[a] + norms[b] + norms[c]).normalized
                    : Vector3.up;
                if (Vector3.Dot(nL, pL - skullLocal) < 0f) { nL = -nL; nW = -nW; }

                candidates.Add((pL, pW, nL, nW));
            }
            const int maxSamples = 160;
            if (candidates.Count <= maxSamples)
            {
                outSamples.AddRange(candidates);
            }
            else
            {
                for (int i = 0; i < maxSamples; i++)
                {
                    int idx = (int)((long)i * candidates.Count / maxSamples);
                    outSamples.Add(candidates[idx]);
                }
            }
        }

        // ------------------------------------------------------------------ groom builders

        static void BuildCardGroom(
            ExtractedHairGroom groom, List<CardGuideGroup> groups, HeadFrame frame,
            bool replaceMode, bool hybridMode, float densityScale, float flyawayAmount, System.Random rng)
        {
            const int N = HairStrandSystem.NodesPerGuide;
            int maxCardGuides = MaxSimulatedGuides - 36;

            // Spatially stratified selection across azimuth, elevation, and radial layer so front-framing, crown, sides,
            // and back keep uniform dense coverage instead of cutting off shorter outer/front cards by area!
            List<CardGuideGroup> selectedGroups;
            if (groups.Count <= maxCardGuides)
            {
                selectedGroups = groups;
            }
            else
            {
                const int AzBins = 24, ElevBins = 4, LayerBins = 3;
                const int CellCount = AzBins * ElevBins * LayerBins;
                var cells = new List<CardGuideGroup>[CellCount];

                for (int gi = 0; gi < groups.Count; gi++)
                {
                    var grp = groups[gi];
                    var sp0 = grp.spines[0];
                    Vector3 rootAnat = frame.HeadLocalToAnat(sp0.restLocal[0]);
                    Vector3 midAnat = frame.HeadLocalToAnat(sp0.restLocal[N / 2]);

                    float dx = rootAnat.x - frame.skullCenterAnat.x;
                    float dz = rootAnat.z - frame.skullCenterAnat.z;
                    float theta = Mathf.Atan2(dx, dz); // -PI..PI, 0 = front
                    int azBin = Mathf.Clamp(Mathf.FloorToInt(((theta + Mathf.PI) / TwoPi) * AzBins), 0, AzBins - 1);

                    float elevT = Mathf.InverseLerp(frame.eyeY - 0.04f, frame.skullTopY + 0.01f, rootAnat.y);
                    int elevBin = Mathf.Clamp(Mathf.FloorToInt(elevT * ElevBins), 0, ElevBins - 1);

                    float midR = new Vector2(midAnat.x - frame.skullCenterAnat.x, midAnat.z - frame.skullCenterAnat.z).magnitude;
                    float layerT = Mathf.InverseLerp(0.085f, 0.135f, midR);
                    int layerBin = Mathf.Clamp(Mathf.FloorToInt(layerT * LayerBins), 0, LayerBins - 1);

                    int cellIdx = (azBin * ElevBins + elevBin) * LayerBins + layerBin;
                    if (cells[cellIdx] == null) cells[cellIdx] = new List<CardGuideGroup>(8);
                    cells[cellIdx].Add(grp);
                }

                for (int c = 0; c < CellCount; c++)
                {
                    var list = cells[c];
                    if (list == null || list.Count <= 1) continue;
                    // Front-framing / silhouette coverage first, varied by deterministic component hash
                    list.Sort((a, b) =>
                    {
                        var sa = a.spines[0];
                        var sb = b.spines[0];
                        int fCmp = sb.isFrontSide.CompareTo(sa.isFrontSide);
                        if (fCmp != 0) return fCmp;
                        int ha = (sa.componentId * 73856093) & 0x7FFFFFFF;
                        int hb = (sb.componentId * 73856093) & 0x7FFFFFFF;
                        return ha.CompareTo(hb);
                    });
                }

                selectedGroups = new List<CardGuideGroup>(maxCardGuides);
                var cursors = new int[CellCount];
                int guideUsed = 0;
                bool addedAny = true;
                while (guideUsed < maxCardGuides && addedAny)
                {
                    addedAny = false;
                    for (int c = 0; c < CellCount && guideUsed < maxCardGuides; c++)
                    {
                        var list = cells[c];
                        if (list == null || cursors[c] >= list.Count) continue;
                        var grp = list[cursors[c]++];
                        if (guideUsed + grp.spines.Count > maxCardGuides) continue;
                        selectedGroups.Add(grp);
                        guideUsed += grp.spines.Count;
                        addedAny = true;
                    }
                }
            }

            float fillBoost = groups.Count > maxCardGuides ? 1.12f : 1.0f;
            float totalArea = 0f;
            var groupGuideOffsets = new List<(CardGuideGroup grp, int startIdx, int count)>(selectedGroups.Count);
            foreach (var g in selectedGroups)
            {
                if (groom.guides.Count + g.spines.Count > maxCardGuides) break;
                int start = groom.guides.Count;
                for (int i = 0; i < g.spines.Count; i++)
                {
                    var sp = g.spines[i];
                    if (fillBoost > 1.001f)
                    {
                        for (int b = 0; b < sp.radii.Length; b++) sp.radii[b] *= fillBoost;
                    }
                    groom.guides.Add(sp);
                }
                groupGuideOffsets.Add((g, start, g.spines.Count));
                totalArea += Mathf.Max(0.0005f, g.area);
            }
            if (totalArea <= 0f || groom.guides.Count == 0) return;

            bool isCurly = groom.category == HairMeshCategory.CardsCurly;
            bool isWavy = groom.category == HairMeshCategory.CardsWavy;

            // Strand count budget: lush full density in Strands replacement mode, lighter augmentation in Hybrid mode
            int mainTarget = Mathf.RoundToInt((replaceMode ? 12800f : 3200f) * densityScale);
            int flyTarget = Mathf.RoundToInt((replaceMode ? 1050f : 900f) * flyawayAmount * densityScale);
            groom.OpaqueSegments = (isCurly || isWavy) ? 16 : HairStrandSystem.SegmentsMain;

            foreach (var (grp, startIdx, spCount) in groupGuideOffsets)
            {
                int nMain = Mathf.Max(spCount * 16, Mathf.RoundToInt(mainTarget * (grp.area / totalArea)));
                // flyaways off (<= 0.02, where the legacy fuzz stays shown) means none: the minimums put them back on every card
                int nFly = flyawayAmount > 0.02f ? Mathf.Max(2, Mathf.RoundToInt(flyTarget * (grp.area / totalArea))) : 0;

                // Spatially coherent root coordinate for smooth synchronized Hollywood waves on wavy styles
                Vector3 rootAnat = frame.HeadLocalToAnat(grp.spines[0].restLocal[0]);
                float coherentPhase = (rootAnat.y - frame.eyeY) * 18.0f + (rootAnat.x >= 0f ? 0f : 0.4f);

                // Virtual sub-clumps across this card so strands naturally ribbon into soft salon locks
                int clumpCount = Mathf.Clamp(Mathf.RoundToInt(grp.width / 0.007f), 2, 10);
                var clumpU = new float[clumpCount];
                var clumpWavePhase = new float[clumpCount];
                for (int c = 0; c < clumpCount; c++)
                {
                    clumpU[c] = (c + 0.5f + NextSigned(rng) * 0.25f) / clumpCount;
                    clumpWavePhase[c] = isWavy
                        ? (coherentPhase + NextSigned(rng) * 0.22f)
                        : NextFloat(rng) * TwoPi;
                }

                for (int s = 0; s < nMain; s++)
                {
                    float uRaw = NextFloat(rng);
                    int clumpIdx = Mathf.Clamp(Mathf.FloorToInt(uRaw * clumpCount), 0, clumpCount - 1);
                    // Pull strands softly toward their clump center for realistic clumping without gaps
                    float clumpPull = isCurly ? 0.52f : isWavy ? 0.34f : 0.26f;
                    float uCard = Mathf.Clamp01(Mathf.Lerp(uRaw, clumpU[clumpIdx], clumpPull * 0.55f));

                    uint gA, gB;
                    float gBlend, offN;
                    if (spCount == 1)
                    {
                        gA = gB = (uint)startIdx;
                        gBlend = 0f;
                        // Stay cleanly inside the card's physical width [-0.94..+0.94] (covers side ear without crossing eyes!)
                        offN = (uCard - 0.5f) * 1.88f;
                    }
                    else
                    {
                        float f = uCard * (spCount - 1);
                        int i0 = Mathf.Clamp(Mathf.FloorToInt(f), 0, spCount - 2);
                        gA = (uint)(startIdx + i0);
                        gB = (uint)(startIdx + i0 + 1);
                        gBlend = f - i0;
                        offN = NextSigned(rng) * 0.26f;
                        // Only extend up to the outer half-spine boundary (never beyond the physical card silhouette!)
                        if (i0 == 0 && gBlend < 0.25f) offN -= (0.25f - gBlend) * 0.75f;
                        if (i0 == spCount - 2 && gBlend > 0.75f) offN += (gBlend - 0.75f) * 0.75f;
                    }

                    // 3D depth across card sheet thickness (mapped to [0.42..1.00] so dyed tips never turn muddy dark!)
                    float depth = NextSigned(rng); // -1 inner .. +1 outer
                    float offB = depth * 0.72f;
                    float depthAO = Mathf.Clamp01(0.42f + 0.58f * (depth * 0.5f + 0.5f));

                    // Individual strand thickness (solid salon hair fiber coverage at portrait distance)
                    float width = replaceMode
                        ? Mathf.Lerp(0.00038f, 0.00064f, NextFloat(rng))
                        : Mathf.Lerp(0.00020f, 0.00036f, NextFloat(rng));

                    // Coherent curl / wave / micro-frizz per style (keep front-framing roots neat!)
                    float curlAmp, curlFreq, curlPhase;
                    if (isCurly)
                    {
                        curlAmp = Mathf.Lerp(0.0045f, 0.0085f, NextFloat(rng));
                        curlFreq = Mathf.Lerp(24f, 36f, NextFloat(rng));
                        curlPhase = clumpWavePhase[clumpIdx] + NextSigned(rng) * 0.38f;
                    }
                    else if (isWavy)
                    {
                        // 16-node guide splines already preserve the sculpted 1.2 cm S-waves; keep coherent gentle ripple aligned to ~8.5 cm wave
                        curlAmp = Mathf.Lerp(0.0009f, 0.0022f, NextFloat(rng));
                        curlFreq = Mathf.Lerp(32f, 36f, NextFloat(rng));
                        curlPhase = coherentPhase + NextSigned(rng) * 0.25f;
                    }
                    else
                    {
                        // Silk press / sleek ponytail: silky micro-variation so strands look real & sleek
                        curlAmp = Mathf.Lerp(0.0003f, 0.0010f, NextFloat(rng));
                        curlFreq = Mathf.Lerp(5f, 10f, NextFloat(rng));
                        curlPhase = NextFloat(rng) * TwoPi;
                    }

                    float tipStart = Mathf.Lerp(0.89f, 1.00f, Mathf.Pow(NextFloat(rng), 0.45f));
                    float melanin = NextFloat(rng);

                    groom.opaqueStrands.Add(new StrandDescGpu
                    {
                        guideA = gA,
                        guideB = gB,
                        guideBlend = gBlend,
                        offsetN = offN,
                        offsetB = offB,
                        width = width,
                        curlAmp = curlAmp,
                        curlFreq = curlFreq,
                        curlPhase = curlPhase,
                        melaninRnd = melanin,
                        tipStart = tipStart,
                        packedMeta = StrandDescGpu.PackMeta(HairStrandKind.SmoothCard, 0, depthAO, 1.0f, clumpPull),
                    });
                    groom.MainStrandCount++;
                }

                // Backlit 3D silhouette & surface flyaways peeling delicately off the cards (Submesh 1 alpha-blended)
                for (int f = 0; f < nFly; f++)
                {
                    int sp = rng.Next(spCount);
                    var spGuide = grp.spines[sp];
                    uint gIdx = (uint)(startIdx + sp);
                    float frontCalm = spGuide.isFrontSide ? 0.55f : 1.0f;
                    float offN = NextSigned(rng) * (1.05f * frontCalm);
                    float offB = Mathf.Lerp(0.55f, 1.85f, NextFloat(rng)) * frontCalm * (NextFloat(rng) < 0.78f ? 1f : -1f);
                    float width = Mathf.Lerp(0.00010f, 0.00017f, NextFloat(rng));
                    float curlAmp = Mathf.Lerp(0.0038f, 0.0125f, NextFloat(rng)) * frontCalm;
                    float curlFreq = Mathf.Lerp(9f, 22f, NextFloat(rng));
                    float opacity = Mathf.Lerp(0.28f, 0.62f, NextFloat(rng));
                    float tipStart = Mathf.Lerp(0.55f, 1.00f, NextFloat(rng));

                    groom.blendStrands.Add(new StrandDescGpu
                    {
                        guideA = gIdx,
                        guideB = gIdx,
                        guideBlend = 0f,
                        offsetN = offN,
                        offsetB = offB,
                        width = width,
                        curlAmp = curlAmp,
                        curlFreq = curlFreq,
                        curlPhase = NextFloat(rng) * TwoPi,
                        melaninRnd = NextFloat(rng),
                        tipStart = tipStart,
                        packedMeta = StrandDescGpu.PackMeta(HairStrandKind.Flyaway, 0, 0.92f, opacity, 0f),
                    });
                    groom.FlyawayStrandCount++;
                }
            }
        }

        static void BuildTubeGroom(
            ExtractedHairGroom groom,
            List<(ExtractedGuide guide, SubmeshRole role, float meanRadius, float length)> tubes,
            HeadFrame frame, bool replaceMode, bool hybridMode, float densityScale, float flyawayAmount, System.Random rng)
        {
            int maxTubes = MaxSimulatedGuides - 12;
            if (tubes.Count > maxTubes)
            {
                // Keep front/part tubes prioritized and spatially stride the back so hairline & part never get pruned
                tubes.Sort((a, b) =>
                {
                    int fCmp = b.guide.isFrontSide.CompareTo(a.guide.isFrontSide);
                    if (fCmp != 0) return fCmp;
                    Vector3 pa = frame.HeadLocalToAnat(a.guide.restLocal[0]);
                    Vector3 pb = frame.HeadLocalToAnat(b.guide.restLocal[0]);
                    float ta = Mathf.Atan2(pa.x, pa.z - frame.skullCenterAnat.z);
                    float tb = Mathf.Atan2(pb.x, pb.z - frame.skullCenterAnat.z);
                    return ta.CompareTo(tb);
                });
            }
            int useTubes = Mathf.Min(tubes.Count, maxTubes);
            if (useTubes == 0) return;

            groom.OpaqueSegments = HairStrandSystem.SegmentsBraid;

            int totalMainTarget = Mathf.RoundToInt((replaceMode ? 13600f : 3200f) * densityScale);
            int totalFlyTarget = Mathf.RoundToInt((replaceMode ? 1600f : 1200f) * flyawayAmount * densityScale);

            int perTubeMain = Mathf.Clamp(totalMainTarget / useTubes, replaceMode ? 44 : 20, replaceMode ? 140 : 54);
            int perTubeFly = flyawayAmount > 0.02f ? Mathf.Clamp(totalFlyTarget / useTubes, 4, 34) : 0;

            for (int ti = 0; ti < useTubes; ti++)
            {
                var (guide, role, meanRad, len) = tubes[ti];
                uint gIdx = (uint)groom.guides.Count;
                groom.guides.Add(guide);

                bool isBraid = role == SubmeshRole.BraidTubes;
                bool isTwist = role == SubmeshRole.TwistTubes;
                bool isLoc = role == SubmeshRole.LocTubes;
                var kind = isBraid ? HairStrandKind.BraidPlait3
                         : isTwist ? HairStrandKind.TwistHelix2
                         : HairStrandKind.LocCoil;

                // Physical stitch/helix/coil frequency along length (~11.5 mm braid plait, ~15.5 mm twist, ~10 mm loc bump)
                float pitchM = isBraid ? 0.0115f : isTwist ? 0.0155f : 0.010f;
                float plaitFreq = Mathf.Clamp((len / pitchM) * TwoPi, isLoc ? 28f : 22f, isLoc ? 240f : 260f);

                if (replaceMode)
                {
                    int coreCount = Mathf.Max(14, Mathf.RoundToInt(perTubeMain * 0.35f));
                    int outerCount = Mathf.Max(1, perTubeMain - coreCount);
                    float radScale = Mathf.Clamp(meanRad / 0.0036f, 0.78f, 1.65f);

                    for (int s = 0; s < perTubeMain; s++)
                    {
                        bool isCore = s < coreCount;
                        int subStrand = isBraid ? (s % 3) : isTwist ? (s % 2) : (s % 4);

                        float ang;
                        float radFrac;
                        if (isCore)
                        {
                            ang = NextFloat(rng) * TwoPi;
                            radFrac = Mathf.Sqrt(NextFloat(rng)) * (isLoc ? 0.66f : 0.64f);
                        }
                        else
                        {
                            // Evenly distribute surface strands 360 degrees around the cylinder so every braid/loc is 100% solid!
                            int oi = s - coreCount;
                            ang = ((oi + 0.5f + NextSigned(rng) * 0.38f) / outerCount) * TwoPi;
                            radFrac = Mathf.Lerp(0.68f, isLoc ? 1.08f : 1.00f, Mathf.Sqrt(NextFloat(rng)));
                        }

                        float offN = Mathf.Cos(ang) * radFrac;
                        float offB = Mathf.Sin(ang) * radFrac;

                        float width = isCore
                            ? (isLoc ? Mathf.Lerp(0.00090f, 0.00135f, NextFloat(rng)) : Mathf.Lerp(0.00085f, 0.00125f, NextFloat(rng))) * radScale
                            : (isLoc ? Mathf.Lerp(0.00042f, 0.00068f, NextFloat(rng)) : Mathf.Lerp(0.00038f, 0.00062f, NextFloat(rng))) * Mathf.Lerp(1f, radScale, 0.75f);

                        float depthAO = isCore
                            ? Mathf.Lerp(isLoc ? 0.16f : 0.22f, isLoc ? 0.38f : 0.44f, NextFloat(rng))
                            : Mathf.Lerp(isLoc ? 0.48f : 0.62f, isLoc ? 0.96f : 1.00f, Mathf.Clamp01((radFrac - 0.66f) / 0.36f));

                        float tipStart = isCore
                            ? Mathf.Lerp(0.95f, 0.99f, NextFloat(rng))
                            : Mathf.Lerp(0.90f, 1.00f, Mathf.Pow(NextFloat(rng), 0.35f));

                        float curlAmp = isLoc ? Mathf.Lerp(0.90f, 1.14f, NextFloat(rng)) : 1.0f;

                        groom.opaqueStrands.Add(new StrandDescGpu
                        {
                            guideA = gIdx,
                            guideB = gIdx,
                            guideBlend = 0f,
                            offsetN = offN,
                            offsetB = offB,
                            width = width,
                            curlAmp = curlAmp,
                            curlFreq = plaitFreq,
                            curlPhase = guide.phaseSeed * TwoPi,
                            melaninRnd = NextFloat(rng),
                            tipStart = tipStart,
                            packedMeta = StrandDescGpu.PackMeta(kind, subStrand, depthAO, 1.0f, isCore ? 0.95f : 0.40f),
                        });
                        groom.MainStrandCount++;
                    }
                }

                // In Hybrid mode, keep sculpted tubes clean and augment with delicate 3D flyaways (or subtle 4C halo on locs);
                // in Strands mode, locs get a full dense 4C coily frizz halo.
                float fuzzMult = (isLoc && replaceMode) ? 1.85f : isLoc ? 0.65f : (hybridMode ? 0.45f : 0.62f);
                float frontCalmT = guide.isFrontSide ? 0.50f : 1.0f;
                int nFly = perTubeFly == 0 ? 0
                    : Mathf.Clamp(Mathf.RoundToInt(perTubeFly * fuzzMult), (isLoc && replaceMode) ? 16 : 3, (isLoc && replaceMode) ? 38 : 18);
                for (int f = 0; f < nFly; f++)
                {
                    float ang = NextFloat(rng) * TwoPi;
                    float radOut = Mathf.Lerp(isLoc ? 1.04f : 1.00f, isLoc ? 1.52f : 1.18f, NextFloat(rng));
                    float width = isLoc
                        ? Mathf.Lerp(0.00014f, 0.00024f, NextFloat(rng))
                        : Mathf.Lerp(0.00007f, 0.00011f, NextFloat(rng));
                    float curlAmp = (isLoc
                        ? Mathf.Lerp(0.0012f, 0.0028f, NextFloat(rng))
                        : Mathf.Lerp(0.0006f, 0.0016f, NextFloat(rng))) * frontCalmT;
                    float curlFreq = isLoc
                        ? Mathf.Lerp(34f, 58f, NextFloat(rng))
                        : Mathf.Lerp(10f, 18f, NextFloat(rng));
                    float op = isLoc
                        ? Mathf.Lerp(0.34f, 0.68f, NextFloat(rng))
                        : Mathf.Lerp(0.18f, 0.40f, NextFloat(rng));
                    float tipSt = isLoc
                        ? Mathf.Lerp(0.35f, 1.00f, NextFloat(rng))
                        : Mathf.Lerp(0.55f, 1.00f, NextFloat(rng));

                    groom.blendStrands.Add(new StrandDescGpu
                    {
                        guideA = gIdx,
                        guideB = gIdx,
                        guideBlend = 0f,
                        offsetN = Mathf.Cos(ang) * radOut,
                        offsetB = Mathf.Sin(ang) * radOut,
                        width = width,
                        curlAmp = curlAmp,
                        curlFreq = curlFreq,
                        curlPhase = NextFloat(rng) * TwoPi,
                        melaninRnd = NextFloat(rng),
                        tipStart = tipSt,
                        packedMeta = StrandDescGpu.PackMeta(HairStrandKind.Flyaway, 0, isLoc ? 0.85f : 0.90f, op, 0f),
                    });
                    groom.FlyawayStrandCount++;
                }
            }

            // Spawn extra dedicated loose simulated flyaway guides in remaining guide budget without dropping any braid/loc!
            int extraFlyGuides = Mathf.Min(20, MaxSimulatedGuides - groom.guides.Count);
            if (flyawayAmount > 0.05f && useTubes > 0 && extraFlyGuides > 0)
            {
                const int N = HairStrandSystem.NodesPerGuide;
                for (int e = 0; e < extraFlyGuides; e++)
                {
                    var parent = tubes[(e * 7) % useTubes].guide;
                    var restLocal = new Vector3[N];
                    var initWorld = new Vector3[N];
                    var radii = new float[N];
                    var thicks = new float[N];
                    float ang = NextFloat(rng) * TwoPi;
                    Vector3 sideL = (parent.rootNormalLocal * Mathf.Cos(ang) +
                                     Vector3.Cross((parent.restLocal[1] - parent.restLocal[0]).normalized, parent.rootNormalLocal) * Mathf.Sin(ang)).normalized;
                    Vector3 sideW = frame.headBone.TransformDirection(sideL);
                    float spread = Mathf.Lerp(0.004f, 0.012f, NextFloat(rng));
                    for (int k = 0; k < N; k++)
                    {
                        float t = k / (float)(N - 1);
                        float lift = Mathf.Sin(t * Mathf.PI) * spread + t * spread * 0.6f;
                        restLocal[k] = parent.restLocal[k] + sideL * lift;
                        initWorld[k] = parent.initWorld[k] + sideW * lift;
                        radii[k] = 0.0025f;
                        thicks[k] = 0.0025f;
                    }
                    uint fgIdx = (uint)groom.guides.Count;
                    groom.guides.Add(new ExtractedGuide
                    {
                        restLocal = restLocal,
                        initWorld = initWorld,
                        radii = radii,
                        thicknesses = thicks,
                        rootNormalLocal = parent.rootNormalLocal,
                        kind = HairStrandKind.Flyaway,
                        stiffnessScale = 0.45f,
                        dragScale = 1.85f,
                        phaseSeed = NextFloat(rng),
                        componentId = 10000 + e,
                        spineIndex = 0,
                        spineCount = 1,
                        isFrontSide = parent.isFrontSide,
                    });

                    // 4 gossamer strands per dedicated loose flyaway guide
                    for (int s = 0; s < 4; s++)
                    {
                        groom.blendStrands.Add(new StrandDescGpu
                        {
                            guideA = fgIdx,
                            guideB = fgIdx,
                            guideBlend = 0f,
                            offsetN = NextSigned(rng) * 0.9f,
                            offsetB = NextSigned(rng) * 0.9f,
                            width = Mathf.Lerp(0.00009f, 0.00015f, NextFloat(rng)),
                            curlAmp = Mathf.Lerp(0.003f, 0.009f, NextFloat(rng)),
                            curlFreq = Mathf.Lerp(10f, 22f, NextFloat(rng)),
                            curlPhase = NextFloat(rng) * TwoPi,
                            melaninRnd = NextFloat(rng),
                            tipStart = Mathf.Lerp(0.65f, 1.00f, NextFloat(rng)),
                            packedMeta = StrandDescGpu.PackMeta(HairStrandKind.Flyaway, 0, 0.95f, Mathf.Lerp(0.35f, 0.68f, NextFloat(rng)), 0f),
                        });
                        groom.FlyawayStrandCount++;
                    }
                }
            }
        }

        static void BuildVolumeGroom(
            ExtractedHairGroom groom,
            List<(Vector3 posLocal, Vector3 posWorld, Vector3 normLocal, Vector3 normWorld)> samples,
            HeadFrame frame, float densityScale, float flyawayAmount, System.Random rng)
        {
            const int N = HairStrandSystem.NodesPerGuide;
            groom.OpaqueSegments = 10;
            int guideLimit = Mathf.Min(samples.Count, 160);
            if (guideLimit == 0) return;

            int coilsPerGuide = Mathf.RoundToInt(Mathf.Lerp(26f, 44f, densityScale));
            int haloPerGuide = flyawayAmount > 0.02f ? Mathf.RoundToInt(Mathf.Lerp(4f, 12f, flyawayAmount) * densityScale) : 0;

            for (int i = 0; i < guideLimit; i++)
            {
                var (pL, pW, nL, _) = samples[i];
                float len = Mathf.Lerp(0.016f, 0.032f, NextFloat(rng));
                var restLocal = new Vector3[N];
                var initWorld = new Vector3[N];
                var radii = new float[N];
                var thicks = new float[N];

                Vector3 refUp = Mathf.Abs(Vector3.Dot(nL, frame.upLocal)) < 0.9f ? frame.upLocal : frame.rightLocal;
                Vector3 tanL = Vector3.Cross(nL, refUp).normalized;
                float droop = Mathf.Lerp(0.001f, 0.005f, NextFloat(rng));

                for (int k = 0; k < N; k++)
                {
                    float t = k / (float)(N - 1);
                    // Start slightly recessed inside puff shell so roots never float
                    float outDist = (t - 0.15f) * len;
                    Vector3 offsetL = nL * outDist - frame.upLocal * (t * t * droop);
                    Vector3 offsetW = frame.headBone.TransformDirection(offsetL);
                    restLocal[k] = pL + offsetL;
                    initWorld[k] = pW + offsetW;
                    radii[k] = 0.011f;
                    thicks[k] = 0.011f;
                }

                uint gIdx = (uint)groom.guides.Count;
                groom.guides.Add(new ExtractedGuide
                {
                    restLocal = restLocal,
                    initWorld = initWorld,
                    radii = radii,
                    thicknesses = thicks,
                    rootNormalLocal = tanL,
                    kind = HairStrandKind.AfroCoil,
                    stiffnessScale = 2.2f, // springy 4C coils bounce cleanly without drooping!
                    dragScale = 1.2f,
                    phaseSeed = NextFloat(rng),
                    componentId = i,
                    spineIndex = 0,
                    spineCount = 1,
                    isFrontSide = false,
                });

                // Tight 4C helical coily micro-strands covering the afro/puff shell organically
                for (int c = 0; c < coilsPerGuide; c++)
                {
                    float r = Mathf.Sqrt(NextFloat(rng));
                    float a = NextFloat(rng) * TwoPi;
                    groom.opaqueStrands.Add(new StrandDescGpu
                    {
                        guideA = gIdx,
                        guideB = gIdx,
                        guideBlend = 0f,
                        offsetN = Mathf.Cos(a) * r,
                        offsetB = Mathf.Sin(a) * r,
                        width = Mathf.Lerp(0.00016f, 0.00028f, NextFloat(rng)),
                        curlAmp = Mathf.Lerp(0.0022f, 0.0048f, NextFloat(rng)),
                        curlFreq = Mathf.Lerp(32f, 62f, NextFloat(rng)),
                        curlPhase = NextFloat(rng) * TwoPi,
                        melaninRnd = NextFloat(rng),
                        tipStart = Mathf.Lerp(0.68f, 1.00f, NextFloat(rng)),
                        packedMeta = StrandDescGpu.PackMeta(HairStrandKind.AfroCoil, 0, Mathf.Lerp(0.45f, 0.95f, NextFloat(rng)), 0.95f, 0.2f),
                    });
                    groom.MainStrandCount++;
                }

                // Airy backlit 4C halo flyaway wisps extending gently past the puff silhouette
                for (int f = 0; f < haloPerGuide; f++)
                {
                    float a = NextFloat(rng) * TwoPi;
                    float r = Mathf.Lerp(0.4f, 1.3f, NextFloat(rng));
                    groom.blendStrands.Add(new StrandDescGpu
                    {
                        guideA = gIdx,
                        guideB = gIdx,
                        guideBlend = 0f,
                        offsetN = Mathf.Cos(a) * r,
                        offsetB = Mathf.Sin(a) * r,
                        width = Mathf.Lerp(0.00008f, 0.00014f, NextFloat(rng)),
                        curlAmp = Mathf.Lerp(0.0035f, 0.0075f, NextFloat(rng)),
                        curlFreq = Mathf.Lerp(26f, 52f, NextFloat(rng)),
                        curlPhase = NextFloat(rng) * TwoPi,
                        melaninRnd = NextFloat(rng),
                        tipStart = Mathf.Lerp(0.55f, 1.00f, NextFloat(rng)),
                        packedMeta = StrandDescGpu.PackMeta(HairStrandKind.Flyaway, 0, 0.95f, Mathf.Lerp(0.28f, 0.62f, NextFloat(rng)), 0f),
                    });
                    groom.FlyawayStrandCount++;
                }
            }
        }

        // ------------------------------------------------------------------ crown & part backlit halo flyaways

        static void AddCrownFlyaways(
            ExtractedHairGroom groom, List<(Vector3 posLocal, Vector3 normLocal)> crownAnchors,
            HeadFrame frame, float flyawayAmount, float densityScale, System.Random rng)
        {
            if (crownAnchors.Count == 0) return;
            const int S = HairStrandSystem.NodesPerStaticStrand;
            int count = Mathf.RoundToInt(Mathf.Lerp(90f, 240f, flyawayAmount) * densityScale);

            for (int i = 0; i < count; i++)
            {
                var (pLocal, nLocal) = crownAnchors[rng.Next(crownAnchors.Count)];
                Vector3 pAnat = frame.HeadLocalToAnat(pLocal);
                // Bias slightly toward upper silhouette & crown part where rim light catches stray hairs
                if (pAnat.y < frame.eyeY + 0.06f) continue;

                Vector3 nAnat = frame.DirHeadLocalToAnat(nLocal);
                if (nAnat.y < -0.1f) nAnat = (pAnat - frame.skullCenterAnat).normalized;

                // Arched flyaway curve rising 3-11 mm off the crown surface and curving softly back/sideways
                Vector3 flowDir = new Vector3(
                    (pAnat.x >= 0f ? 1f : -1f) * Mathf.Lerp(0.45f, 0.95f, NextFloat(rng)),
                    Mathf.Lerp(-0.35f, 0.25f, NextFloat(rng)),
                    Mathf.Lerp(-0.65f, 0.20f, NextFloat(rng)));
                flowDir = Vector3.ProjectOnPlane(flowDir, nAnat);
                if (flowDir.sqrMagnitude < 1e-4f) flowDir = Vector3.back;
                flowDir.Normalize();

                Vector3 sideDir = Vector3.Cross(nAnat, flowDir).normalized;
                float length = Mathf.Lerp(0.022f, 0.058f, NextFloat(rng));
                float archHeight = Mathf.Lerp(0.0025f, 0.0095f, NextFloat(rng));
                float waveAmp = Mathf.Lerp(0.0012f, 0.0045f, NextFloat(rng));
                float wavePhase = NextFloat(rng) * TwoPi;

                uint startNode = (uint)groom.staticNodes.Count;
                for (int k = 0; k < S; k++)
                {
                    float t = k / (float)(S - 1);
                    float arch = Mathf.Sin(t * Mathf.PI * 0.85f) * archHeight;
                    float wave = Mathf.Sin(t * 7.5f + wavePhase) * waveAmp * t;
                    // Curve softly down over the skull curvature
                    float droop = -t * t * length * 0.22f;
                    Vector3 ptAnat = pAnat + flowDir * (t * length) + nAnat * (arch + droop) + sideDir * wave;
                    Vector3 ptLocal = frame.AnatToHeadLocal(ptAnat);

                    // Width & opacity fade cleanly at root and tip
                    float wProfile = Mathf.Sin(Mathf.Clamp01(t * 0.92f + 0.08f) * Mathf.PI);
                    float opProfile = Smooth01(0f, 0.18f, t) * (1f - Smooth01(0.55f, 1.0f, t));
                    groom.staticNodes.Add(new StaticNodeGpu
                    {
                        posWidth = new Vector4(ptLocal.x, ptLocal.y, ptLocal.z, Mathf.Max(0.20f, wProfile)),
                        // Zero normal w-flag (< 0) tells shader to camera-billboard this static crown flyaway!
                        skinNorm = new Vector4(0f, 0f, 0f, Mathf.Clamp01(opProfile)),
                    });
                }

                groom.blendStrands.Add(new StrandDescGpu
                {
                    guideA = startNode,
                    guideB = startNode,
                    guideBlend = 0f,
                    offsetN = 0f,
                    offsetB = 0f,
                    width = Mathf.Lerp(0.00009f, 0.00015f, NextFloat(rng)),
                    curlAmp = 0f,
                    curlFreq = 0f,
                    curlPhase = 0f,
                    melaninRnd = NextFloat(rng),
                    tipStart = 1.0f,
                    packedMeta = StrandDescGpu.PackMeta(HairStrandKind.BabyHairEdge, 1, 0.95f, Mathf.Lerp(0.32f, 0.65f, NextFloat(rng)), 0f),
                });
                groom.FlyawayStrandCount++;
            }
        }

        // ------------------------------------------------------------------ skin-conforming individual baby hairs & laid edges

        // Exact anatomical hairline table matching tools/blender_scripts/export_character.py compute_skin_fields
        static readonly float[] HairlineCtrlDeg = { 0f, 20f, 34f, 42f, 50f, 58f, 68f, 78f, 88f, 98f, 108f, 118f, 128f, 140f, 156f, 180f };
        static readonly float[] HairlineMaleDz = { 0.066f, 0.066f, 0.064f, 0.055f, 0.042f, 0.029f, 0.020f, 0.015f, 0.014f, 0.012f, 0.007f, -0.003f, -0.016f, -0.034f, -0.054f, -0.072f };
        static readonly float[] HairlineFemaleDz = { 0.060f, 0.059f, 0.056f, 0.049f, 0.040f, 0.030f, 0.022f, 0.018f, 0.016f, 0.015f, 0.010f, -0.001f, -0.014f, -0.032f, -0.052f, -0.070f };

        static float SampleAnatomicalHairlineY(float absDeg, float eyeY, bool isFemale, float hairlineSlider, string hairlineShape = "", float foreheadDeltaY = 0f)
        {
            var dz = isFemale ? HairlineFemaleDz : HairlineMaleDz;
            float shift = Mathf.Clamp(hairlineSlider, -1f, 1f) * 0.011f;
            float d = Mathf.Clamp(absDeg, 0f, 180f);
            float h = dz[dz.Length - 1];
            for (int i = 0; i < HairlineCtrlDeg.Length - 1; i++)
            {
                if (d <= HairlineCtrlDeg[i + 1])
                {
                    float t = (d - HairlineCtrlDeg[i]) / Mathf.Max(0.01f, HairlineCtrlDeg[i + 1] - HairlineCtrlDeg[i]);
                    h = Mathf.Lerp(dz[i], dz[i + 1], t);
                    break;
                }
            }
            // Shift & hairline shape apply fully across front/temples and fade out toward the nape
            float shiftWeight = 1f - Smooth01(65f, 120f, d);
            float shapeOffset = HairStyles.HairlineShapeOffsetMeters(d / 180f, hairlineShape);
            float fhWeight = Smooth01(0.024f, 0.068f, h);
            return eyeY + h + (shift + shapeOffset) * shiftWeight + foreheadDeltaY * fhWeight;
        }

        static void GenerateBabyHairsAndEdges(
            ExtractedHairGroom groom,
            HeadSkinSurface skin,
            HeadFrame frame,
            float[] capHairlineY,
            bool[] capHairlineHas,
            bool isFemale,
            float hairlineSlider,
            string hairlineShape,
            float foreheadDeltaY,
            HairEdgesMode edgesMode,
            bool isParted,
            bool hasNapeExposed,
            float densityScale,
            System.Random rng)
        {
            const int S = HairStrandSystem.NodesPerStaticStrand;
            skin.Refine = !isFemale || hairlineSlider > 0.25f;

            // Use the exact anatomical hairline curve from export_character.py (clamped softly near cap edge only at the nape
            // so transparent cap apron skirts on the forehead never drag laid edges down off the real hairline!)
            float EvalHairlineY(float theta)
            {
                float absDeg = Mathf.Abs(theta) * Mathf.Rad2Deg;
                float anatY = SampleAnatomicalHairlineY(absDeg, frame.eyeY, isFemale, hairlineSlider, hairlineShape, foreheadDeltaY);
                if (absDeg > 125f)
                {
                    int bin = Mathf.Clamp(Mathf.FloorToInt(((theta + Mathf.PI) / TwoPi) * 36f), 0, 35);
                    if (capHairlineHas[bin])
                        return Mathf.Clamp(capHairlineY[bin] + 0.004f, anatY - 0.012f, anatY + 0.012f);
                }
                else if (absDeg < 35f)
                {
                    // a style whose edge sits above the skin's hairline (locs with the hairline slid up) left a little fence of baby
                    // hairs on the bare forehead under it (2026-12-09)
                    int bin = Mathf.Clamp(Mathf.FloorToInt(((theta + Mathf.PI) / TwoPi) * 36f), 0, 35);
                    if (capHairlineHas[bin] && capHairlineY[bin] > anatY + 0.003f)
                        return Mathf.Min(capHairlineY[bin], anatY + 0.025f);
                }
                return anatY;
            }

            void EmitSkinStrand(Vector3[] ptsAnat, Vector3[] normsAnat, float baseWidth, float opacity, float melanin, float tipFadeStart)
            {
                uint startNode = (uint)groom.staticNodes.Count;
                for (int k = 0; k < S; k++)
                {
                    float t = k / (float)(S - 1);
                    Vector3 pL = frame.AnatToHeadLocal(ptsAnat[k]);
                    Vector3 nL = frame.DirAnatToHeadLocal(normsAnat[k]);
                    // Taper smoothly from full root tucked inside the hairline down to gossamer feathered tip
                    float wScale = Mathf.Lerp(1.05f, 0.16f, Mathf.Pow(t, 1.15f));
                    // Root stays FULL opacity right out of the hairline (zero bare-skin gap!); tip dissolves softly into skin
                    float opScale = 1f - Smooth01(tipFadeStart, 1.0f, t);
                    groom.staticNodes.Add(new StaticNodeGpu
                    {
                        posWidth = new Vector4(pL.x, pL.y, pL.z, wScale),
                        skinNorm = new Vector4(nL.x, nL.y, nL.z, Mathf.Clamp01(opScale)),
                    });
                }

                groom.blendStrands.Add(new StrandDescGpu
                {
                    guideA = startNode,
                    guideB = startNode,
                    guideBlend = 0f,
                    offsetN = 0f,
                    offsetB = 0f,
                    width = baseWidth,
                    curlAmp = 0f,
                    curlFreq = 0f,
                    curlPhase = 0f,
                    melaninRnd = melanin,
                    tipStart = 1.0f,
                    packedMeta = StrandDescGpu.PackMeta(HairStrandKind.BabyHairEdge, 0, 0.85f, opacity, 0f),
                });
                groom.BabyHairStrandCount++;
            }

            var pts = new Vector3[S];
            var nrms = new Vector3[S];

            void EmitSwoopSet((float deg, float spanDeg, float drop, float sweepDeg, float curlUp, int count)[] swoops,
                float wMin, float wMax, float opMin, float opMax, float sWaveFreq, float sWaveAmp, bool honorPart)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    for (int sw = 0; sw < swoops.Length; sw++)
                    {
                        var cfg = swoops[sw];
                        float centerDeg = (honorPart && isParted && sw == 0) ? cfg.deg + 4.5f : cfg.deg;
                        int nStrands = Mathf.RoundToInt(cfg.count * densityScale);

                        for (int i = 0; i < nStrands; i++)
                        {
                            float u = (i / (float)Mathf.Max(1, nStrands - 1)) * 2f - 1f;
                            float uJit = Mathf.Clamp(u + NextSigned(rng) * 0.14f, -1.15f, 1.15f);
                            float rootDeg = side * (centerDeg + uJit * (cfg.spanDeg * 0.5f));
                            float rootTheta = rootDeg * Mathf.Deg2Rad;
                            float baseY = EvalHairlineY(rootTheta);

                            float centerWeight = 1f - 0.28f * Mathf.Abs(uJit);
                            float drop = cfg.drop * centerWeight * Mathf.Lerp(0.86f, 1.14f, NextFloat(rng));
                            float sweepRad = side * cfg.sweepDeg * Mathf.Deg2Rad * Mathf.Lerp(0.88f, 1.14f, NextFloat(rng));
                            float curlUp = cfg.curlUp * centerWeight * Mathf.Lerp(0.84f, 1.18f, NextFloat(rng));

                            float targetTipTheta = (side * centerDeg) * Mathf.Deg2Rad + sweepRad;
                            bool valid = true;

                            for (int k = 0; k < S; k++)
                            {
                                float t = k / (float)(S - 1);
                                float archDown = Mathf.Sin(t * Mathf.PI * 0.78f) * drop;
                                float hookUp = Mathf.Pow(Mathf.Max(0f, t - 0.40f) / 0.60f, 1.70f) * curlUp;
                                float y = baseY + 0.0055f * (1f - t) - archDown + hookUp;

                                float conv = Smooth01(0f, 1f, Mathf.Pow(t, 0.78f));
                                float theta = Mathf.Lerp(rootTheta, targetTipTheta, conv) +
                                              side * (sWaveAmp * Mathf.Sin(t * Mathf.PI * sWaveFreq)) * (1f - Mathf.Abs(uJit) * 0.42f);

                                if (!skin.SampleAtAngleHeight(theta, y, frame.skullCenterAnat, out Vector3 sPos, out Vector3 sNorm))
                                {
                                    valid = false;
                                    break;
                                }
                                float lift = 0.00048f + 0.00014f * Mathf.Sin(t * Mathf.PI);
                                pts[k] = sPos + sNorm * lift;
                                nrms[k] = sNorm;
                            }
                            if (!valid) continue;

                            float width = Mathf.Lerp(wMin, wMax, NextFloat(rng));
                            float opacity = Mathf.Lerp(opMin, opMax, centerWeight) * Mathf.Lerp(0.88f, 1.0f, NextFloat(rng));
                            EmitSkinStrand(pts, nrms, width, opacity, NextFloat(rng), 0.50f);
                        }
                    }
                }
            }

            if (edgesMode == HairEdgesMode.Laid)
            {
                // Classic sleek gelled C-swoops across forehead, arch, temple & sideburn
                var swoops = new (float deg, float spanDeg, float drop, float sweepDeg, float curlUp, int count)[]
                {
                    (17f,  19f, 0.0135f,  18f, 0.0080f, 92),  // Inner forehead C-swoop
                    (40f,  20f, 0.0155f,  20f, 0.0092f, 98),  // Mid-forehead / arch C-swoop
                    (61f,  15f, 0.0145f,  14f, 0.0075f, 82),  // Temple corner S-swoop
                    (74f,  10f, 0.0175f,  -8f, 0.0058f, 64),  // Pre-ear sideburn baby-hair curl
                };
                EmitSwoopSet(swoops, 0.00017f, 0.00028f, 0.66f, 0.95f, 1.0f, 0.036f, true);

                int bridgeCount = Mathf.RoundToInt(280 * densityScale);
                EmitNaturalHairlineWisps(skin, frame, EvalHairlineY, bridgeCount, isParted, -78f, 78f,
                    0.0050f, 0.0105f, 0.00012f, 0.00018f, 0.38f, 0.66f, pts, nrms, EmitSkinStrand, rng);
            }
            else if (edgesMode == HairEdgesMode.Swirls)
            {
                // Bold dramatic gelled S-waves & double-C swirls (iconic Detroit / glam laid edges!)
                var swoops = new (float deg, float spanDeg, float drop, float sweepDeg, float curlUp, int count)[]
                {
                    (11f,  16f, 0.0175f,  18f, 0.0115f, 108), // Bold inner forehead swoop
                    (31f,  20f, 0.0215f,  24f, 0.0138f, 118), // Dramatic mid-forehead S-wave
                    (52f,  18f, 0.0200f,  20f, 0.0128f, 104), // Deep temple spiral swirl
                    (68f,  13f, 0.0225f, -14f, 0.0110f, 92),  // Sculpted hooked sideburn C-curl
                    (77f,  9f,  0.0205f,  11f, 0.0090f, 64),  // Lower pre-ear baby curl
                };
                EmitSwoopSet(swoops, 0.00020f, 0.00033f, 0.76f, 0.98f, 1.65f, 0.055f, true);

                int bridgeCount = Mathf.RoundToInt(320 * densityScale);
                EmitNaturalHairlineWisps(skin, frame, EvalHairlineY, bridgeCount, isParted, -80f, 80f,
                    0.0055f, 0.0115f, 0.00013f, 0.00020f, 0.44f, 0.72f, pts, nrms, EmitSkinStrand, rng);
            }
            else if (edgesMode == HairEdgesMode.Sideburn)
            {
                // Clean understated forehead with bold sculpted temple & sideburn C-curls
                var swoops = new (float deg, float spanDeg, float drop, float sweepDeg, float curlUp, int count)[]
                {
                    (57f,  14f, 0.0165f,  14f, 0.0095f, 88),  // Temple corner baby curl
                    (72f,  12f, 0.0215f, -12f, 0.0095f, 96),  // Pre-ear sideburn C-swirl
                };
                EmitSwoopSet(swoops, 0.00017f, 0.00028f, 0.68f, 0.95f, 1.25f, 0.042f, false);

                int softForehead = Mathf.RoundToInt(180 * densityScale);
                EmitNaturalHairlineWisps(skin, frame, EvalHairlineY, softForehead, isParted, -54f, 54f,
                    0.0038f, 0.0075f, 0.00010f, 0.00015f, 0.24f, 0.46f, pts, nrms, EmitSkinStrand, rng);
            }
            else if (edgesMode == HairEdgesMode.Wispy)
            {
                // Soft romantic wispy baby hairs & delicate longer temple/cheekbone tendrils
                int foreheadWisps = Mathf.RoundToInt(420 * densityScale);
                EmitNaturalHairlineWisps(skin, frame, EvalHairlineY, foreheadWisps, isParted, -76f, 76f,
                    0.0075f, 0.0175f, 0.00011f, 0.00018f, 0.38f, 0.72f, pts, nrms, EmitSkinStrand, rng);

                // Delicate curving temple & pre-ear wispy tendrils draping softly down along the cheekbone edge
                var wisps = new (float deg, float spanDeg, float drop, float sweepDeg, float curlUp, int count)[]
                {
                    (46f,  14f, 0.0165f,  10f, 0.0025f, 54),  // Soft outer brow baby wisp
                    (66f,  14f, 0.0245f,  -5f, 0.0030f, 70),  // Long feathery temple/sideburn tendril
                };
                EmitSwoopSet(wisps, 0.00013f, 0.00021f, 0.44f, 0.76f, 1.4f, 0.028f, false);
            }
            else if (edgesMode == HairEdgesMode.Natural)
            {
                // Soft feathery organic baby hairs all along forehead, temples, and sideburns (more subtle on men)
                int count = Mathf.RoundToInt((isFemale ? 480f : 260f) * densityScale);
                float minLen = isFemale ? 0.0058f : 0.0038f;
                float maxLen = isFemale ? 0.0130f : 0.0085f;
                float minOp = isFemale ? 0.40f : 0.24f;
                float maxOp = isFemale ? 0.72f : 0.48f;
                EmitNaturalHairlineWisps(skin, frame, EvalHairlineY, count, isParted, -76f, 76f,
                    minLen, maxLen, 0.00011f, 0.00017f, minOp, maxOp, pts, nrms, EmitSkinStrand, rng);
            }

            // Nape baby hairs (visible on ponytails, buns, puffs, updos, and side/back views!)
            if (hasNapeExposed || edgesMode == HairEdgesMode.Laid || edgesMode == HairEdgesMode.Swirls || edgesMode == HairEdgesMode.Wispy)
            {
                int napeCount = Mathf.RoundToInt((hasNapeExposed ? 180f : 80f) * densityScale);
                for (int i = 0; i < napeCount; i++)
                {
                    float deg = Mathf.Lerp(142f, 218f, NextFloat(rng));
                    if (deg > 180f) deg -= 360f;
                    float rootTheta = deg * Mathf.Deg2Rad;
                    float baseY = EvalHairlineY(rootTheta);
                    float side = deg >= 0f ? 1f : -1f;
                    float len = Mathf.Lerp(0.006f, 0.014f, NextFloat(rng));
                    float curl = (edgesMode == HairEdgesMode.Laid ? 1f : 0.45f) * Mathf.Lerp(0.0018f, 0.0048f, NextFloat(rng));
                    bool valid = true;

                    for (int k = 0; k < S; k++)
                    {
                        float t = k / (float)(S - 1);
                        float yDir = hasNapeExposed ? 0.45f : -0.75f;
                        float y = baseY - 0.001f + yDir * t * len - Mathf.Sin(t * Mathf.PI) * curl * 0.5f;
                        float theta = rootTheta - side * t * 0.08f + Mathf.Sin(t * 4.5f) * 0.020f;
                        if (!skin.SampleAtAngleHeight(theta, y, frame.skullCenterAnat, out Vector3 sPos, out Vector3 sNorm))
                        {
                            valid = false;
                            break;
                        }
                        pts[k] = sPos + sNorm * (0.00048f + 0.00014f * t);
                        nrms[k] = sNorm;
                    }
                    if (!valid) continue;
                    EmitSkinStrand(pts, nrms, Mathf.Lerp(0.00010f, 0.00017f, NextFloat(rng)),
                        Mathf.Lerp(0.36f, 0.68f, NextFloat(rng)), NextFloat(rng), 0.48f);
                }
            }
        }

        static void EmitNaturalHairlineWisps(
            HeadSkinSurface skin, HeadFrame frame, Func<float, float> evalHairlineY,
            int count, bool isParted, float minDeg, float maxDeg,
            float minLen, float maxLen, float minWidth, float maxWidth, float minOp, float maxOp,
            Vector3[] pts, Vector3[] nrms,
            Action<Vector3[], Vector3[], float, float, float, float> emit, System.Random rng)
        {
            const int S = HairStrandSystem.NodesPerStaticStrand;
            for (int i = 0; i < count; i++)
            {
                float deg = Mathf.Lerp(minDeg, maxDeg, NextFloat(rng));
                if (isParted && Mathf.Abs(deg) < 3.5f) continue;

                float rootTheta = deg * Mathf.Deg2Rad;
                float baseY = evalHairlineY(rootTheta);
                float side = deg >= 0f ? 1f : -1f;
                float drop = Mathf.Lerp(minLen, maxLen, NextFloat(rng));
                float sweep = side * Mathf.Lerp(0.04f, 0.16f, NextFloat(rng)) * (0.45f + 0.55f * Mathf.Abs(deg) / 76f);
                float curlSign = NextFloat(rng) < 0.5f ? 1f : -1f;
                float wigg = Mathf.Lerp(0.0006f, 0.0020f, NextFloat(rng));
                bool valid = true;

                for (int k = 0; k < S; k++)
                {
                    float t = k / (float)(S - 1);
                    // Start 4.5 mm tucked inside hairline so natural baby hairs feather continuously out of the hairline!
                    float y = baseY + 0.0045f * (1f - t) - t * drop + Mathf.Sin(t * Mathf.PI) * wigg * 0.5f;
                    float theta = rootTheta + sweep * (t * t) + curlSign * Mathf.Sin(t * 5.0f) * 0.015f * t;
                    if (!skin.SampleAtAngleHeight(theta, y, frame.skullCenterAnat, out Vector3 sPos, out Vector3 sNorm))
                    {
                        valid = false;
                        break;
                    }
                    pts[k] = sPos + sNorm * (0.00044f + 0.00020f * t * t);
                    nrms[k] = sNorm;
                }
                if (!valid) continue;

                emit(pts, nrms,
                    Mathf.Lerp(minWidth, maxWidth, NextFloat(rng)),
                    Mathf.Lerp(minOp, maxOp, NextFloat(rng)),
                    NextFloat(rng), 0.42f);
            }
        }

        // ------------------------------------------------------------------ curve utilities

        static void FillEmptyBins(Vector3[] restLocal, Vector3[] initWorld, int[] cnt, int firstValid, int lastValid)
        {
            int n = restLocal.Length;
            for (int b = 0; b < firstValid; b++) { restLocal[b] = restLocal[firstValid]; initWorld[b] = initWorld[firstValid]; }
            for (int b = lastValid + 1; b < n; b++) { restLocal[b] = restLocal[lastValid]; initWorld[b] = initWorld[lastValid]; }

            int prev = firstValid;
            for (int b = firstValid + 1; b <= lastValid; b++)
            {
                if (cnt[b] > 0)
                {
                    if (b > prev + 1)
                    {
                        for (int m = prev + 1; m < b; m++)
                        {
                            float t = (m - prev) / (float)(b - prev);
                            restLocal[m] = Vector3.Lerp(restLocal[prev], restLocal[b], t);
                            initWorld[m] = Vector3.Lerp(initWorld[prev], initWorld[b], t);
                        }
                    }
                    prev = b;
                }
            }
        }

        static void SmoothCurveLower(Vector3[] pts, int startIndex, int passes)
        {
            int n = pts.Length;
            if (n < startIndex + 2) return;
            var tmp = new Vector3[n];
            for (int p = 0; p < passes; p++)
            {
                Array.Copy(pts, tmp, n);
                for (int i = startIndex; i < n - 1; i++)
                    tmp[i] = pts[i - 1] * 0.20f + pts[i] * 0.60f + pts[i + 1] * 0.20f;
                Array.Copy(tmp, pts, n);
            }
        }

        static void LightSmoothCurve(Vector3[] pts)
        {
            int n = pts.Length;
            if (n < 3) return;
            var tmp = new Vector3[n];
            tmp[0] = pts[0];
            tmp[n - 1] = pts[n - 1];
            for (int i = 1; i < n - 1; i++)
                tmp[i] = pts[i - 1] * 0.15f + pts[i] * 0.70f + pts[i + 1] * 0.15f;
            Array.Copy(tmp, pts, n);
        }

        static void SmoothCurve(Vector3[] pts, int passes)
        {
            int n = pts.Length;
            if (n < 3) return;
            var tmp = new Vector3[n];
            for (int p = 0; p < passes; p++)
            {
                tmp[0] = pts[0];
                tmp[n - 1] = pts[n - 1];
                for (int i = 1; i < n - 1; i++)
                    tmp[i] = pts[i - 1] * 0.22f + pts[i] * 0.56f + pts[i + 1] * 0.22f;
                Array.Copy(tmp, pts, n);
            }
        }

        static float CurveLength(Vector3[] pts)
        {
            float sum = 0f;
            for (int i = 1; i < pts.Length; i++)
                sum += (pts[i] - pts[i - 1]).magnitude;
            return sum;
        }

        static float NextFloat(System.Random rng) => (float)rng.NextDouble();
        static float NextSigned(System.Random rng) => (float)(rng.NextDouble() * 2.0 - 1.0);
        static float Smooth01(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / Mathf.Max(1e-6f, edge1 - edge0));
            return t * t * (3f - 2f * t);
        }
    }
}
