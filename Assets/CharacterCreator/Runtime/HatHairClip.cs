using System.Collections.Generic;
using UnityEngine;

namespace SlopCreator.Characters
{
    /// <summary>
    /// Hair under hats and around glasses.
    /// <list type="bullet">
    /// <item><b>Hats:</b> Long hanging styles (<see cref="HairStyles.FitsUnderHat"/>: braids, locs, cornrows) stay visible under headwear.
    /// The Hair vertex shader smoothly tucks strands radially inside the hat's rim ellipse over a ~9.5 cm band below the rim and cuts
    /// what lies 1.6 cm up inside the hat (<c>_HatClip</c>, <c>_HatTuck</c>), so hair flows out from underneath the rim instead of poking
    /// through the crown or ending in a floating cut outside the hat. Volume/upward styles stay hidden by CharacterOutfit.</item>
    /// <item><b>Glasses:</b> the temple arms go on under the hair, as on a real head: locs, braids, twists and volume styles ride out
    /// over the arm (anything in the arm's band inside its outer face + 2.5 mm), hair lying on the scalp under the arm stays under
    /// it, and strands in front of the lenses are kept clear of them.</item>
    /// </list>
    /// All measurements are cached once per hat / eyewear mesh in the body's bind pose.
    /// </summary>
    public static class HatHairClip
    {
        const int Sectors = 16;
        /// <summary>A hat vertex this close to the skull is on the crown (excludes cap visors/bills and durag tails).</summary>
        const float OnHead = 0.015f;
        const float Cell = 0.02f;
        /// <summary>Cut height above the hat's rim edge (inside the opaque hat wall, so the cut edge is never exposed).</summary>
        const float CutLift = 0.014f;
        /// <summary>Vertical distance below the rim over which hanging strands tuck smoothly into the sweatband.</summary>
        const float TuckBand = 0.056f;
        /// <summary>Tiny inset inside the hat's outer rim vertices (clamped outside the skull so strands never pierce the face).</summary>
        const float RimInset = 0.002f;

        static readonly int ClipPlane = Shader.PropertyToID("_HatClip");
        static readonly int ClipOn = Shader.PropertyToID("_HatClipOn");
        static readonly int HeadX = Shader.PropertyToID("_HeadX");
        static readonly int HeadY = Shader.PropertyToID("_HeadY");
        static readonly int HeadZ = Shader.PropertyToID("_HeadZ");
        static readonly int HeadCurX = Shader.PropertyToID("_HeadCurX");
        static readonly int HeadCurY = Shader.PropertyToID("_HeadCurY");
        static readonly int HeadCurZ = Shader.PropertyToID("_HeadCurZ");
        static readonly int HatCenter = Shader.PropertyToID("_HatCenter");
        static readonly int HatTuck = Shader.PropertyToID("_HatTuck");
        static readonly int GlassesArm = Shader.PropertyToID("_GlassesArm");
        static readonly int GlassesCrest = Shader.PropertyToID("_GlassesCrest");
        static readonly int GlassesMode = Shader.PropertyToID("_GlassesMode");

        public struct RimInfo
        {
            public Vector4 plane;  // xyz = unit up normal, w = rim plane offset (body frame)
            public Vector3 center; // rim centre (body frame, x = 0)
            public float rx, rz;   // inner rim ellipse radii (metres)
            public float[] rimY;   // the rim's height (body frame y) in each of the Sectors around the head, gaps filled from neighbours
        }

        static readonly int[] RimIds =
        {
            Shader.PropertyToID("_HatRim0"), Shader.PropertyToID("_HatRim1"), Shader.PropertyToID("_HatRim2"), Shader.PropertyToID("_HatRim3"),
        };

        public struct GlassesInfo
        {
            public float armOuterX, armY, zFront, zBack, lensHalfH, lensY;
            public Vector3 crest;
            /// <summary>The temple arm as a line (body frame): x = its outer face |x|, y = its centre height, z = along the head.
            /// The front point is 2-3.5 cm behind the lenses, the back one where it reaches the top of the ear.</summary>
            public Vector3 armFront, armBack;
        }

        // per hat / eyewear mesh, keyed by EntityId: holding the mesh kept every hat and pair of glasses ever worn loaded (clothing loads on
        // demand since 2026-12-04, LruCache)
        static readonly LruCache<EntityId, RimInfo?> Rims = new LruCache<EntityId, RimInfo?>(256);
        static readonly LruCache<EntityId, GlassesInfo?> Glasses = new LruCache<EntityId, GlassesInfo?>(256);

        /// <summary>Apply hat rim tuck/cut only (overload kept for callers without eyewear).</summary>
        public static void Apply(GameObject character, SkinnedMeshRenderer hat) => Apply(character, hat, null, null);

        /// <summary>Apply hat rim tuck/cut and glasses hair clearance to every <c>Hair:*</c> mesh on <paramref name="character"/>.</summary>
        public static void Apply(GameObject character, SkinnedMeshRenderer hat, SkinnedMeshRenderer eyewear, string hairStyle)
        {
            var body = BodyBind.BodyRenderer(character);
            var bind = BodyBind.Of(body);
            RimInfo? rim = hat != null && body != null && bind != null ? MeasureRim(hat, body, bind) : null;
            float gMode = eyewear == null ? 0f
                : HairStyles.DrapesOverGlasses(hairStyle) ? 1f
                : HairStyles.GroovesForGlasses(hairStyle) ? -1f
                : 0f;
            GlassesInfo? glass = gMode != 0f && body != null && bind != null ? MeasureGlasses(eyewear, body, bind) : null;
            Vector3 headOrigin = bind != null && bind.Has("Head") ? new Vector3(0f, bind.Bone("Head").y, bind.Bone("Head").z) : Vector3.zero;

            var mpb = new MaterialPropertyBlock();
            foreach (var r in character.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!r.name.StartsWith("Hair:")) continue;
                r.GetPropertyBlock(mpb);
                var toBody = (rim.HasValue || glass.HasValue) && r.sharedMesh != null ? PersonalFace.PartToBody(r, r.sharedMesh, body, bind) : null;
                if (toBody.HasValue)
                {
                    var m = toBody.Value;
                    // rows of m's 3x3 rotation convert bindPos -> head-centered body frame (and are also the body axes in hair mesh space)
                    var r0 = new Vector3(m.m00, m.m01, m.m02);
                    var r1 = new Vector3(m.m10, m.m11, m.m12);
                    var r2 = new Vector3(m.m20, m.m21, m.m22);
                    var t = (Vector3)m.GetColumn(3) - headOrigin;
                    mpb.SetVector(HeadX, new Vector4(r0.x, r0.y, r0.z, t.x));
                    mpb.SetVector(HeadY, new Vector4(r1.x, r1.y, r1.z, t.y));
                    mpb.SetVector(HeadZ, new Vector4(r2.x, r2.y, r2.z, t.z));
                    SetCurrentHeadAxes(mpb, r, r0, r1, r2);

                    if (rim.HasValue)
                    {
                        var info = rim.Value;
                        var n = (Vector3)info.plane;
                        var nm = m.transpose.MultiplyVector(n);
                        float wm = (info.plane.w + CutLift) - Vector3.Dot(n, m.GetColumn(3));
                        mpb.SetVector(ClipPlane, new Vector4(nm.x, nm.y, nm.z, wm));
                        mpb.SetFloat(ClipOn, 1f);
                        var rc = info.center - headOrigin;
                        mpb.SetVector(HatCenter, new Vector4(rc.x, rc.y, rc.z, CutLift));
                        mpb.SetVector(HatTuck, new Vector4(info.rx, info.rz, TuckBand, 1f));
                        // the cut follows the rim sector by sector (HairInput.hlsl HatSide), heights in the head frame
                        for (int q = 0; q < 4; q++)
                            mpb.SetVector(RimIds[q], new Vector4(info.rimY[4 * q] - headOrigin.y, info.rimY[4 * q + 1] - headOrigin.y,
                                                                 info.rimY[4 * q + 2] - headOrigin.y, info.rimY[4 * q + 3] - headOrigin.y));
                    }
                    else
                    {
                        mpb.SetFloat(ClipOn, 0f);
                        mpb.SetVector(HatTuck, new Vector4(0.08f, 0.09f, TuckBand, 0f));
                    }

                    if (glass.HasValue)
                    {
                        var g = glass.Value;
                        mpb.SetVector(GlassesArm, new Vector4(g.armFront.x, g.armFront.y - headOrigin.y, g.armFront.z - headOrigin.z, g.zFront - headOrigin.z));
                        mpb.SetVector(GlassesCrest, new Vector4(g.armBack.x, g.armBack.y - headOrigin.y, g.armBack.z - headOrigin.z, g.armOuterX));
                        mpb.SetVector(GlassesMode, new Vector4(1f, gMode, g.lensHalfH, g.lensY - headOrigin.y));
                    }
                    else
                    {
                        mpb.SetVector(GlassesMode, Vector4.zero);
                    }
                }
                else
                {
                    mpb.SetFloat(ClipOn, 0f);
                    mpb.SetVector(HatTuck, new Vector4(0.08f, 0.09f, TuckBand, 0f));
                    mpb.SetVector(GlassesMode, Vector4.zero);
                }
                r.SetPropertyBlock(mpb);
            }
        }

        /// <summary>Keep the vertex displacement axes aligned with the live Head bone during animated head turns and nods.</summary>
        public static void UpdatePose(GameObject character)
        {
            var mpb = new MaterialPropertyBlock();
            foreach (var r in character.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!r.enabled || !r.name.StartsWith("Hair:") || r.sharedMesh == null) continue;
                r.GetPropertyBlock(mpb);
                if (Value(mpb, r, HatTuck).w < 0.5f && Value(mpb, r, GlassesMode).x < 0.5f) continue;
                Vector3 r0 = Value(mpb, r, HeadX), r1 = Value(mpb, r, HeadY), r2 = Value(mpb, r, HeadZ);
                SetCurrentHeadAxes(mpb, r, r0, r1, r2);
                r.SetPropertyBlock(mpb);
            }
        }

        /// <summary>A tuck value from the renderer's block, else its material: a baked prefab (CharacterBaker) has them in its
        /// materials, and without this its hair kept the head's direction it was baked in (2026-12-07).</summary>
        static Vector4 Value(MaterialPropertyBlock mpb, SkinnedMeshRenderer r, int id)
        {
            if (mpb.HasVector(id)) return mpb.GetVector(id);
            foreach (var m in r.sharedMaterials)
                if (m != null && m.HasProperty(id)) return m.GetVector(id);
            return Vector4.zero;
        }

        static void SetCurrentHeadAxes(MaterialPropertyBlock mpb, SkinnedMeshRenderer r, Vector3 r0, Vector3 r1, Vector3 r2)
        {
            // r0/r1/r2 are rows of m (hair bind space -> body frame, scale = meters). For an orthogonal scaled matrix, columns of
            // m.inverse (body metres -> hair bind space) are r_i / |r_i|^2. Multiplying by Head's skinning matrix into WORLD space
            // avoids any rootBone (Hips 180-deg roll) ambiguity and scales automatically with character heightScale.
            Vector3 i0 = r0 / Mathf.Max(r0.sqrMagnitude, 1e-8f);
            Vector3 i1 = r1 / Mathf.Max(r1.sqrMagnitude, 1e-8f);
            Vector3 i2 = r2 / Mathf.Max(r2.sqrMagnitude, 1e-8f);
            int h = FindHeadBone(r);
            Matrix4x4 toWorld = h >= 0 && r.sharedMesh != null && h < r.sharedMesh.bindposes.Length
                ? r.bones[h].localToWorldMatrix * r.sharedMesh.bindposes[h]
                : r.transform.localToWorldMatrix;
            Vector3 cx = toWorld.MultiplyVector(i0);
            Vector3 cy = toWorld.MultiplyVector(i1);
            Vector3 cz = toWorld.MultiplyVector(i2);
            mpb.SetVector(HeadCurX, new Vector4(cx.x, cx.y, cx.z, 0f));
            mpb.SetVector(HeadCurY, new Vector4(cy.x, cy.y, cy.z, 0f));
            mpb.SetVector(HeadCurZ, new Vector4(cz.x, cz.y, cz.z, 0f));
        }

        static int FindHeadBone(SkinnedMeshRenderer r)
        {
            var bones = r.bones;
            if (bones == null) return -1;
            for (int i = 0; i < bones.Length; i++)
                if (bones[i] != null && bones[i].name == "Head") return i;
            return -1;
        }

        /// <summary>The hat's rim plane in the body frame (back-compatible wrapper).</summary>
        public static Vector4? Rim(SkinnedMeshRenderer hat, SkinnedMeshRenderer body, BodyBind bind) =>
            MeasureRim(hat, body, bind)?.plane;

        /// <summary>The hat's rim plane and inner ellipse in the body bind frame, null when too little of the hat sits on the head.</summary>
        public static RimInfo? MeasureRim(SkinnedMeshRenderer hat, SkinnedMeshRenderer body, BodyBind bind)
        {
            var mesh = ClothLod.Full(hat); // its own mesh, not a far level
            if (mesh == null || !mesh.isReadable) return null;
            if (Rims.TryGetValue(mesh.GetEntityId(), out var known)) return known;
            RimInfo? result = null;
            var toBody = PersonalFace.PartToBody(hat, mesh, body, bind);
            if (toBody.HasValue && bind.Has("Head"))
            {
                var m = toBody.Value;
                var skull = bind.Bone("Head");
                float eyeY = bind.Has("LeftEye") ? bind.Bone("LeftEye").y : skull.y + 0.075f;
                // Only index the head down to the nape so durag tails hanging off the neck are never treated as hat rim. The floor
                // was the Head bone + 22 mm = eye-4 mm on the man, eye+9 mm on the woman: a durag tied at the nape (back rim eye-43 mm,
                // make_clothing.py 2026-11-27) was not "on the head" at the back, so braids hung over it instead of under it.
                float skullMinY = Mathf.Min(skull.y + 0.022f, eyeY - 0.062f);
                var grid = new Dictionary<Vector3Int, List<Vector3>>();
                foreach (var v in bind.Vertices)
                {
                    if (v.y < skullMinY) continue;
                    var key = Key(v);
                    if (!grid.TryGetValue(key, out var list)) grid[key] = list = new List<Vector3>();
                    list.Add(v);
                }
                var centre = new Vector3(0f, skull.y + 0.08f, skull.z);
                float rimFloorY = Mathf.Max(skullMinY + 0.004f, eyeY - 0.050f);
                var low = new Vector3[Sectors];
                var found = new bool[Sectors];
                foreach (var v in mesh.vertices)
                {
                    var p = m.MultiplyPoint3x4(v);
                    // Exclude durag cape tails (hanging below nape rim) and cap visors (protruding forward past the forehead)
                    if (p.y < rimFloorY || p.z > skull.z + 0.138f) continue;
                    if (p.z > skull.z + 0.065f && p.y < eyeY + 0.016f) continue;
                    if (!Near(grid, p, OnHead)) continue;
                    float ang = Mathf.Atan2(p.x - centre.x, p.z - centre.z);
                    int s = Mathf.Clamp(Mathf.FloorToInt((ang + Mathf.PI) / (2f * Mathf.PI) * Sectors), 0, Sectors - 1);
                    if (!found[s] || p.y < low[s].y)
                    {
                        low[s] = p;
                        found[s] = true;
                    }
                }
                double sx = 0, sz = 0, sy = 0, sxx = 0, szz = 0, sxz = 0, sxy = 0, szy = 0;
                int count = 0;
                for (int s = 0; s < Sectors; s++)
                {
                    if (!found[s]) continue;
                    var p = low[s];
                    count++;
                    sx += p.x; sz += p.z; sy += p.y;
                    sxx += p.x * p.x; szz += p.z * p.z; sxz += p.x * p.z; sxy += p.x * p.y; szy += p.z * p.y;
                }
                if (count >= Sectors / 2 && Solve(count, sx, sz, sxx, szz, sxz, sy, sxy, szy, out double a, out double b, out double c))
                {
                    var n = new Vector3((float)-b, 1f, (float)-c);
                    float len = n.magnitude;
                    var plane = new Vector4(n.x / len, n.y / len, n.z / len, (float)a / len);
                    var rimCenter = new Vector3(0f, (float)(sy / count), (float)(sz / count));
                    var sideR = new List<float>();
                    var fbR = new List<float>();
                    for (int s = 0; s < Sectors; s++)
                    {
                        if (!found[s]) continue;
                        float dx = Mathf.Abs(low[s].x - rimCenter.x);
                        float dz = Mathf.Abs(low[s].z - rimCenter.z);
                        if (dx > dz) sideR.Add(dx);
                        else fbR.Add(dz);
                    }
                    // Measure the skull's own radius at rim height so HatTuck NEVER pulls hair inside the face/temples!
                    var skSide = new List<float>();
                    var skFB = new List<float>();
                    foreach (var v in bind.Vertices)
                    {
                        if (Mathf.Abs(v.y - rimCenter.y) > 0.028f) continue;
                        float dx = Mathf.Abs(v.x - rimCenter.x);
                        float dz = Mathf.Abs(v.z - rimCenter.z);
                        if (dz < 0.035f) skSide.Add(dx);
                        if (dx < 0.035f) skFB.Add(dz);
                    }
                    float skullRx = skSide.Count > 4 ? Percentile(skSide, 0.92f) : 0.072f;
                    float skullRz = skFB.Count > 4 ? Percentile(skFB, 0.92f) : 0.090f;
                    float hatRx = sideR.Count > 0 ? Median(sideR) - RimInset : skullRx + 0.004f;
                    float hatRz = fbR.Count > 0 ? Median(fbR) - RimInset : skullRz + 0.004f;
                    // per-sector rim heights; a sector with no hat vertex takes the nearest measured ones (the plane where none are)
                    var rimY = new float[Sectors];
                    for (int s = 0; s < Sectors; s++)
                    {
                        if (found[s]) { rimY[s] = low[s].y; continue; }
                        int prev = -1, next = -1;
                        for (int d = 1; d < Sectors && (prev < 0 || next < 0); d++)
                        {
                            if (prev < 0 && found[(s - d + Sectors) % Sectors]) prev = (s - d + Sectors) % Sectors;
                            if (next < 0 && found[(s + d) % Sectors]) next = (s + d) % Sectors;
                        }
                        rimY[s] = prev >= 0 && next >= 0 ? 0.5f * (low[prev].y + low[next].y) : (float)(sy / count);
                    }
                    result = new RimInfo
                    {
                        plane = plane,
                        center = rimCenter,
                        rimY = rimY,
                        rx = Mathf.Clamp(Mathf.Max(hatRx, skullRx + 0.003f), 0.073f, 0.096f),
                        rz = Mathf.Clamp(Mathf.Max(hatRz, skullRz + 0.003f), 0.088f, 0.114f),
                    };
                }
            }
            Rims[mesh.GetEntityId()] = result;
            return result;
        }

        /// <summary>The eyewear's temple arms and front lens bounds in the body bind frame.</summary>
        public static GlassesInfo? MeasureGlasses(SkinnedMeshRenderer eyewear, SkinnedMeshRenderer body, BodyBind bind)
        {
            var mesh = eyewear.sharedMesh;
            if (mesh == null || !mesh.isReadable) return null;
            if (Glasses.TryGetValue(mesh.GetEntityId(), out var known)) return known;
            GlassesInfo? result = null;
            var toBody = PersonalFace.PartToBody(eyewear, mesh, body, bind);
            if (toBody.HasValue)
            {
                var m = toBody.Value;
                var sideX = new List<float>();
                var allPts = new List<Vector3>();
                float zFront = float.MinValue, zBack = float.MaxValue;
                foreach (var v in mesh.vertices)
                {
                    var p = m.MultiplyPoint3x4(v);
                    allPts.Add(p);
                    if (p.z > zFront) zFront = p.z;
                    float ax = Mathf.Abs(p.x);
                    if (ax > 0.055f)
                    {
                        sideX.Add(ax);
                        if (p.z < zBack) zBack = p.z;
                    }
                }
                if (sideX.Count >= 8)
                {
                    sideX.Sort();
                    float outerX = sideX[Mathf.Clamp((int)(sideX.Count * 0.95f), 0, sideX.Count - 1)];
                    var armYs = new List<float>();
                    var crest = new Vector3(0f, float.MinValue, zBack);
                    float lensMinY = float.MaxValue, lensMaxY = float.MinValue;
                    foreach (var p in allPts)
                    {
                        float ax = Mathf.Abs(p.x);
                        if (ax > 0.055f && p.z < zBack + 0.055f && p.y > crest.y) crest = p;
                        if (ax > 0.060f && p.z > zBack + 0.025f) armYs.Add(p.y);
                        if (p.z > zFront - 0.025f && ax < outerX - 0.008f)
                        {
                            if (p.y < lensMinY) lensMinY = p.y;
                            if (p.y > lensMaxY) lensMaxY = p.y;
                        }
                    }
                    float armY = armYs.Count > 0 ? Median(armYs) : 0.5f * (lensMinY + lensMaxY);
                    float lensHalfH = lensMaxY > lensMinY ? 0.5f * (lensMaxY - lensMinY) : 0.020f;
                    // The arm climbs from the hinge to the root of the ear: two points on it, outer face and centre height.
                    Vector3 Bin(float zLo, float zHi)
                    {
                        float ox = 0f, sy = 0f, sz = 0f; int count = 0;
                        foreach (var p in allPts)
                        {
                            if (Mathf.Abs(p.x) < 0.055f || p.z < zLo || p.z > zHi) continue;
                            ox = Mathf.Max(ox, Mathf.Abs(p.x)); sy += p.y; sz += p.z; count++;
                        }
                        return count > 0 ? new Vector3(ox, sy / count, sz / count) : new Vector3(outerX, armY, 0.5f * (zLo + zHi));
                    }
                    var front = Bin(zFront - 0.036f, zFront - 0.022f);
                    var back = Bin(crest.z - 0.004f, crest.z + 0.008f);
                    result = new GlassesInfo
                    {
                        armOuterX = outerX,
                        armY = armY,
                        crest = crest - Vector3.up * 0.0025f,
                        zFront = zFront,
                        zBack = zBack,
                        lensHalfH = Mathf.Clamp(lensHalfH, 0.014f, 0.032f),
                        lensY = lensMaxY > lensMinY ? 0.5f * (lensMinY + lensMaxY) : armY,
                        armFront = front,
                        armBack = back,
                    };
                }
            }
            Glasses[mesh.GetEntityId()] = result;
            return result;
        }

        static float Median(List<float> values) => Percentile(values, 0.5f);

        static float Percentile(List<float> values, float p)
        {
            values.Sort();
            return values[Mathf.Clamp((int)((values.Count - 1) * p), 0, values.Count - 1)];
        }

        /// <summary>Normal equations of y = a + b x + c z.</summary>
        static bool Solve(int n, double sx, double sz, double sxx, double szz, double sxz, double sy, double sxy, double szy,
            out double a, out double b, out double c)
        {
            var M = new double[3, 3] { { n, sx, sz }, { sx, sxx, sxz }, { sz, sxz, szz } };
            var r = new[] { sy, sxy, szy };
            double det = Det(M);
            a = b = c = 0;
            if (System.Math.Abs(det) < 1e-12) return false;
            var x = new double[3];
            for (int col = 0; col < 3; col++)
            {
                var Mc = (double[,])M.Clone();
                for (int row = 0; row < 3; row++) Mc[row, col] = r[row];
                x[col] = Det(Mc) / det;
            }
            a = x[0];
            b = x[1];
            c = x[2];
            return true;
        }

        static double Det(double[,] m) =>
            m[0, 0] * (m[1, 1] * m[2, 2] - m[1, 2] * m[2, 1]) - m[0, 1] * (m[1, 0] * m[2, 2] - m[1, 2] * m[2, 0]) +
            m[0, 2] * (m[1, 0] * m[2, 1] - m[1, 1] * m[2, 0]);

        static Vector3Int Key(Vector3 p) => new Vector3Int(Mathf.FloorToInt(p.x / Cell), Mathf.FloorToInt(p.y / Cell), Mathf.FloorToInt(p.z / Cell));

        static bool Near(Dictionary<Vector3Int, List<Vector3>> grid, Vector3 p, float within)
        {
            var c = Key(p);
            int r = Mathf.CeilToInt(within / Cell);
            float w2 = within * within;
            for (int x = -r; x <= r; x++)
                for (int y = -r; y <= r; y++)
                    for (int z = -r; z <= r; z++)
                        if (grid.TryGetValue(new Vector3Int(c.x + x, c.y + y, c.z + z), out var list))
                            foreach (var v in list)
                                if ((v - p).sqrMagnitude < w2) return true;
            return false;
        }
    }
}
