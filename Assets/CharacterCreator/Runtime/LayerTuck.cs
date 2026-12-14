using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;

namespace SlopCreator.Characters
{
    /// <summary>
    /// Trousers and shorts worn under a top are tucked in under it (2026-11-29). A bottom is fitted on the bare body, a top on the bare body
    /// too, so where they overlap (waistband, belt loops, the top of the back and side pockets under a hoodie's hem) the two lie a few mm apart
    /// at rest and the bottom's cloth came out through the top as soon as the hips moved: a blue pocket corner through the sherpa hoodie's
    /// hem at every running step (the drafted tops clear the drafted bottoms with ClothLayerWaist, not the bulky cargo pants and jeans).
    /// The bottom is attached as a copy with one more shape, <see cref="Shape"/>: every vertex the top covers (a ray along its normal and
    /// tilted ones meet the top within <see cref="Reach"/>) moves toward the body, up to <see cref="Depth"/> and never closer than
    /// <see cref="Clearance"/> to the skin, faded by how covered it is and smoothed over the mesh so pockets and loops move with the panel
    /// under them. Measured once per (bottom mesh, top model), in the bind pose and body frame. CharacterOutfit sets the shape to 1.
    /// The covered part also SKINS like the top over it (2026-11-30): tucked in, the cargo pants' back pocket still rose through the hoodie's
    /// hem when the thigh came up in a sprint (the pocket follows the thigh, the hem the hips). Each covered vertex takes the bone weights of
    /// the nearest top vertex, blended by how covered it is (smoothed like the tuck), so under the top the two move together in any pose.
    /// </summary>
    public static class LayerTuck
    {
        public const string Shape = "ClothTuckUnderTop";
        /// <summary>The tuck measured again with every mesh at BodyHeavy 1, as a shape on top of <see cref="Shape"/> (heavy minus plain) that
        /// CharacterBlendshapes drives with BodyHeavy's weight (<see cref="CharacterBlendshapes.Followers"/>). 2026-11-30, the user: on heavy
        /// bodies the shirts "mostly always have the shorts or pants phasing through the bottom of them": measured on the plain body only, the
        /// tuck didn't know that the heavy belly, love handles and seat push the waistband out as far as the shirt's hem (the back waistband of
        /// jeans and cargo pants showed along the hem in every frame of the layer scan, tools/cloth_layer_scan.py).</summary>
        public const string HeavyShape = "ClothTuckUnderTopHeavy";
        public const string HeavyBody = "BodyHeavy";
        /// <summary>Seated (2026-11-30, heavy bodies sitting in the oversized hoodie: the sweatpants' lap came 21 mm through the hem): the tuck
        /// measured once more with the legs posed like the sit fixture (thighs <see cref="SeatHip"/> degrees forward, knees <see cref="SeatKnee"/>)
        /// on top of the standing one (plain; heavy at BodyHeavy 1), as extra shapes GarmentPose drives with its seated weight (x BodyHeavy).</summary>
        public const string SeatShape = "ClothTuckUnderTopSeat", SeatHeavyShape = "ClothTuckUnderTopSeatHeavy";
        const float SeatHip = 85f, SeatKnee = 95f;
        /// <summary>How far outside the bottom the top may lie and still cover it (meters).</summary>
        public const float Reach = 0.08f;
        /// <summary>The most a covered vertex moves in (meters).</summary>
        public const float Depth = 0.015f;
        /// <summary>How close to the skin a tucked vertex may come (meters).</summary>
        public const float Clearance = 0.006f;
        const float Cell = 0.02f, Step = 0.01f, Tilt = 30f, BodyCell = 0.02f, BodyMax = 0.10f, TopCell = 0.03f, TopMax = 0.12f;
        /// <summary>Skinning like the top is spread over this radius (meters, in space, not along the mesh): a pocket is its own piece over
        /// the panel, its faces and rim measured different coverage, and smoothed along the mesh the pocket tore at its corners.</summary>
        const float SkinRadius = 0.045f, TopWeightRadius = 0.04f;
        /// <summary>Bottom cloth that is already OUT through the top (the top lies just inside it: a ray along -normal meets the top within
        /// <see cref="PokeReach"/>) goes back in past it by the depth it pokes out + <see cref="PokeMargin"/>, up to <see cref="PokeDepth"/>,
        /// whatever its room to the skin (the skin there is hidden under the top and the bottom). 2026-11-30: the outward rays never saw
        /// those vertices (nothing outside them), so the heavy man's cargo waistband stayed out through the side of the tee.</summary>
        const float PokeReach = 0.036f, PokeMargin = 0.008f, PokeDepth = 0.044f;
        const float HeavyDepth = 0.028f, HeavyClearance = 0.000f;

        internal sealed class Tuck
        {
            public Vector3[] delta;
            public byte[] perVertex;        // null = the bottom keeps its own skinning
            public float[] legKeep;         // how much of the leg pose correctives each vertex keeps (null = all)
            public BoneWeight1[] weights;
            public Vector3[] heavy;         // HeavyShape (heavy tuck minus the plain one), null = none
            public Vector3[] seat, seatHeavy; // SeatShape, SeatHeavyShape (seated extra on top of the standing tuck), null = none
        }

        // per (bottom mesh, top model, top under outerwear), keyed by EntityId: holding the mesh or model kept every garment ever tucked
        // loaded (clothing loads on demand since 2026-12-04, LruCache); a tuck is a few Vector3 per vertex, the oldest go past 48
        static readonly LruCache<(EntityId, EntityId, bool), Tuck> Tucks = new LruCache<(EntityId, EntityId, bool), Tuck>(48);

        /// <summary>A copy of <paramref name="bottom"/>'s mesh with <see cref="Shape"/> added for wearing under <paramref name="top"/> (and the
        /// covered part skinned like the top), or null when nothing is covered or nothing can be measured. The caller owns the copy. (An
        /// outfit wears the copy shared by everyone in that look: <see cref="GarmentCopies"/>.)</summary>
        public static Mesh Under(SkinnedMeshRenderer bottom, GameObject top, SkinnedMeshRenderer body, BodyBind bind, bool topUnderOuterwear = false)
        {
            var tuck = Measured(bottom, top, body, bind, topUnderOuterwear);
            return tuck != null ? Copy(bottom.sharedMesh, tuck) : null;
        }

        /// <summary>How <paramref name="bottom"/>'s mesh tucks in under <paramref name="top"/> (measured once per pair, cached), or null
        /// when nothing is covered, the mesh is tucked already or nothing can be measured.</summary>
        internal static Tuck Measured(SkinnedMeshRenderer bottom, GameObject top, SkinnedMeshRenderer body, BodyBind bind, bool topUnderOuterwear)
        {
            var mesh = bottom != null ? bottom.sharedMesh : null;
            if (mesh == null || !mesh.isReadable || top == null || body == null || bind == null) return null;
            if (mesh.GetBlendShapeIndex(Shape) >= 0) return null;
            var cacheKey = (mesh.GetEntityId(), top.GetEntityId(), topUnderOuterwear);
            if (!Tucks.TryGetValue(cacheKey, out var tuck))
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                tuck = Measure(bottom, mesh, top, body, bind, null, false, null, topUnderOuterwear);
                if (tuck != null)
                {
                    var h = Measure(bottom, mesh, top, body, bind, HeavyBody, false, null, topUnderOuterwear);
                    if (h != null)
                    {
                        tuck.heavy = new Vector3[h.delta.Length];
                        for (int i = 0; i < h.delta.Length; i++) tuck.heavy[i] = h.delta[i] - tuck.delta[i];
                    }
                    var seat = Measure(bottom, mesh, top, body, bind, null, true, tuck.delta, topUnderOuterwear);
                    if (seat != null) tuck.seat = seat.delta;
                    if (h != null)
                    {
                        var sh = Measure(bottom, mesh, top, body, bind, HeavyBody, true, h.delta, topUnderOuterwear);
                        if (sh != null)
                        {
                            tuck.seatHeavy = new Vector3[sh.delta.Length];
                            for (int i = 0; i < sh.delta.Length; i++) tuck.seatHeavy[i] = sh.delta[i] - (tuck.seat != null ? tuck.seat[i] : Vector3.zero);
                        }
                    }
                }
                Debug.Log($"[LayerTuck] measured {mesh.name} under {top.name} (layered={topUnderOuterwear}) in {clock.ElapsedMilliseconds} ms");
                Tucks[cacheKey] = tuck;
            }
            return tuck;
        }

        /// <summary>A copy of <paramref name="mesh"/> wearing <paramref name="tuck"/> (<see cref="Measured"/>): the tuck shapes added, the
        /// covered part skinned like the top.</summary>
        internal static Mesh Copy(Mesh mesh, Tuck tuck)
        {
            var copy = Object.Instantiate(mesh);
            copy.name = mesh.name + " (tucked under the top)";
            copy.hideFlags = HideFlags.DontSave;
            if (tuck.legKeep != null) DampLegShapes(copy, tuck.legKeep);
            copy.AddBlendShapeFrame(Shape, 100f, tuck.delta, null, null);
            if (tuck.heavy != null) copy.AddBlendShapeFrame(HeavyShape, 100f, tuck.heavy, null, null);
            if (tuck.seat != null) copy.AddBlendShapeFrame(SeatShape, 100f, tuck.seat, null, null);
            if (tuck.seatHeavy != null) copy.AddBlendShapeFrame(SeatHeavyShape, 100f, tuck.seatHeavy, null, null);
            if (tuck.perVertex != null)
            {
                var counts = new NativeArray<byte>(tuck.perVertex, Allocator.Temp);
                var weights = new NativeArray<BoneWeight1>(tuck.weights, Allocator.Temp);
                copy.SetBoneWeights(counts, weights);
                counts.Dispose();
                weights.Dispose();
            }
            return copy;
        }

        /// <summary>A mesh's own deltas of body shape <paramref name="shape"/> at weight 1 (its last frame), or null.</summary>
        static Vector3[] ShapeDeltas(Mesh m, string shape)
        {
            if (shape == null || m == null) return null;
            for (int s = 0; s < m.blendShapeCount; s++)
            {
                if (CharacterBlendshapes.CleanName(m.GetBlendShapeName(s)) != shape) continue;
                var d = new Vector3[m.vertexCount];
                m.GetBlendShapeFrameVertices(s, m.GetBlendShapeFrameCount(s) - 1, d, null, null);
                return d;
            }
            return null;
        }

        /// <summary>shape null = the plain body; else every mesh (body, top, bottom) with that body shape at 1, and no reskinning (the
        /// plain measure does that).</summary>
        static Tuck Measure(SkinnedMeshRenderer bottom, Mesh mesh, GameObject top, SkinnedMeshRenderer body, BodyBind bind, string shape,
                            bool seated, Vector3[] preDelta, bool topUnderOuterwear = false)
        {
            var pose = seated ? SeatPose(bind) : null;
            var toBody = PersonalFace.PartToBody(bottom, mesh, body, bind);
            if (!toBody.HasValue) return null;
            var botShape = ShapeDeltas(mesh, shape);
            if (shape != null && botShape == null) return null;
            var bodyShape = ShapeDeltas(bind.mesh, shape);
            var fromBody = toBody.Value.inverse;

            // the bottom's bones by name (its weights index them)
            var bottomBone = new Dictionary<string, int>();
            int nBind = mesh.bindposes.Length;
            for (int i = 0; i < bottom.bones.Length && i < nBind; i++)
                if (bottom.bones[i] != null && !bottomBone.ContainsKey(bottom.bones[i].name)) bottomBone[bottom.bones[i].name] = i;

            // the top's triangles in the body frame, in a grid; each point remembers its renderer and vertex (for its skinning)
            var pts = new List<Vector3>();
            var tris = new List<int>();
            var ptPart = new List<int>();
            var ptVert = new List<int>();
            var parts = new List<(int[] start, byte[] count, BoneWeight1[] weights, int[] toBottom)>();
            var stood = new SortedSet<string>();   // the top's bones the bottom lacks (their weight goes to an ancestor)
            foreach (var smr in top.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var m = smr.sharedMesh;
                if (m == null || !m.isReadable) continue;
                var to = PersonalFace.PartToBody(smr, m, body, bind);
                if (!to.HasValue) continue;
                int start = pts.Count;
                var mv = m.vertices;
                if (topUnderOuterwear)
                {
                    var uoShape = ShapeDeltas(m, "UnderOuterwear");
                    if (uoShape != null) for (int v = 0; v < mv.Length; v++) mv[v] += uoShape[v];
                }
                var topShape = ShapeDeltas(m, shape);
                if (topShape != null) for (int v = 0; v < mv.Length; v++) mv[v] += topShape[v];
                var topMats = pose != null ? VertexPose(smr, m, pose) : null;
                for (int v = 0; v < mv.Length; v++)
                {
                    var q = to.Value.MultiplyPoint3x4(mv[v]);
                    if (topMats != null) q = topMats[v].MultiplyPoint3x4(q);
                    pts.Add(q); ptPart.Add(parts.Count); ptVert.Add(v);
                }
                foreach (var i in m.triangles) tris.Add(start + i);
                parts.Add(Skinning(smr, m, bottomBone, stood));
            }
            if (tris.Count == 0) return null;
            var grid = new Dictionary<Vector3Int, List<int>>();
            float pad = Step * 0.5f + 0.001f;
            float topLow = float.MaxValue;
            foreach (var q in pts) topLow = Mathf.Min(topLow, q.y);
            for (int t = 0; t < tris.Count; t += 3)
            {
                Vector3 a = pts[tris[t]], b = pts[tris[t + 1]], c = pts[tris[t + 2]];
                var lo = Key(Vector3.Min(a, Vector3.Min(b, c)) - Vector3.one * pad, Cell);
                var hi = Key(Vector3.Max(a, Vector3.Max(b, c)) + Vector3.one * pad, Cell);
                for (int x = lo.x; x <= hi.x; x++)
                for (int y = lo.y; y <= hi.y; y++)
                for (int z = lo.z; z <= hi.z; z++)
                {
                    var k = new Vector3Int(x, y, z);
                    if (!grid.TryGetValue(k, out var list)) grid[k] = list = new List<int>();
                    list.Add(t);
                }
            }
            // the body's skin round the hips, in a grid (nearest skin point + outward normal)
            var bodyGrid = new Dictionary<Vector3Int, List<(Vector3 p, Vector3 n)>>();
            var bodyVerts = bind.Vertices;
            var rawBodyNorms = bind.mesh.normals;
            var bodyNorms = new Vector3[bodyVerts.Length];
            for (int i = 0; i < bodyVerts.Length && i < rawBodyNorms.Length; i++)
            {
                var bn = bind.meshToBody.MultiplyVector(rawBodyNorms[i]);
                if (bn.sqrMagnitude > 1e-12f) bodyNorms[i] = bn.normalized;
            }
            if (bodyShape != null || pose != null)
            {
                bodyVerts = (Vector3[])bodyVerts.Clone();
                if (bodyShape != null)
                    for (int i = 0; i < bodyVerts.Length && i < bodyShape.Length; i++) bodyVerts[i] += bind.meshToBody.MultiplyVector(bodyShape[i]);
                if (pose != null)
                {
                    var bm = VertexPose(body, bind.mesh, pose);
                    for (int i = 0; i < bodyVerts.Length && i < bm.Length; i++)
                    {
                        bodyVerts[i] = bm[i].MultiplyPoint3x4(bodyVerts[i]);
                        if (bodyNorms[i].sqrMagnitude > 1e-6f) bodyNorms[i] = bm[i].MultiplyVector(bodyNorms[i]).normalized;
                    }
                }
            }
            for (int i = 0; i < bodyVerts.Length; i++)
            {
                var v = bodyVerts[i];
                if (v.y < topLow - 0.15f) continue;
                var k = Key(v, BodyCell);
                if (!bodyGrid.TryGetValue(k, out var list)) bodyGrid[k] = list = new List<(Vector3 p, Vector3 n)>();
                list.Add((v, bodyNorms[i]));
            }

            var verts = mesh.vertices;
            if (botShape != null) for (int i = 0; i < verts.Length; i++) verts[i] += botShape[i];
            if (preDelta != null) for (int i = 0; i < verts.Length && i < preDelta.Length; i++) verts[i] += preDelta[i];
            var normals = mesh.normals;
            var botMats = pose != null ? VertexPose(bottom, mesh, pose) : null;
            int nv = verts.Length;
            float maxDepth = shape != null ? HeavyDepth : Depth;
            float clearance = shape != null ? HeavyClearance : Clearance;
            var amount = new float[nv];
            var cover = new float[nv];
            var skinRaw = new float[nv];
            var at = new Vector3[nv];
            var room = new float[nv];
            var toward = new Vector3[nv];
            var cap = new float[nv];
            var minAmount = new float[nv];
            int poked = 0;
            float cos = Mathf.Cos(Tilt * Mathf.Deg2Rad), sin = Mathf.Sin(Tilt * Mathf.Deg2Rad);
            int moved = 0, covered = 0;
            // every vertex on its own, on every core (2026-12-05, work/spawn_speed: the four measurements of a first spawn's bottom took
            // ~0.3 s on the main thread): each worker has its own seen set and counts (summed at the end); the same rays meet the same
            // triangles in the same order, so nothing changes
            void OneVertex(int i, TuckWork w)
            {
                var p = toBody.Value.MultiplyPoint3x4(verts[i]);
                if (botMats != null) p = botMats[i].MultiplyPoint3x4(p);
                at[i] = p;
                if (p.y < topLow - 0.06f) return;   // (well below the top nothing covers it)
                bool skinNear = NearestSkin(bodyGrid, p, out var skin, out var skinN);
                bool hasSkinN = skinNear && skinN.sqrMagnitude > 0.5f;
                if (skinNear)
                {
                    float signedSkin = hasSkinN ? Vector3.Dot(p - skin, skinN) : (p - skin).magnitude;
                    if (signedSkin < 0f && hasSkinN)
                    {
                        // Vertex is buried inside the shaped body skin (e.g. heavy belly over waistband):
                        // inward is strictly -skinN (never skin - p, which points outward through the top).
                        toward[i] = -skinN;
                        room[i] = (!seated && shape != null) ? maxDepth : 0f;
                    }
                    else
                    {
                        room[i] = Mathf.Max(0f, (p - skin).magnitude - clearance);
                        var toSkin = skin - p;
                        toward[i] = toSkin.sqrMagnitude > 1e-10f ? toSkin.normalized : -skinN;
                        // Under an overhanging heavy belly, skin - p can tilt upward/forward instead of inward.
                        if (hasSkinN && Vector3.Dot(toward[i], skinN) > -0.20f) toward[i] = -skinN;
                    }
                }
                if (p.y < topLow - 0.05f || i >= normals.Length) return;   // (down to 5 cm under it: the band a tilted ray still sees the hem from)
                var n = toBody.Value.MultiplyVector(normals[i]);
                if (botMats != null) n = botMats[i].MultiplyVector(n);
                if (n.sqrMagnitude < 1e-12f) return;
                n.Normalize();
                // Inner-facing turned-hem, waistband top-lip and drawstring vertices have mesh normal `n` pointing downward,
                // sideways or inward; requiring alignment with BOTH -toward[i] AND the outward body normal skinN prevents
                // flipping `-outN` upward/forward into an overhanging heavy belly shirt.
                bool validN = !skinNear || (Vector3.Dot(toward[i], n) <= -0.25f && (!hasSkinN || Vector3.Dot(n, skinN) >= 0.35f));
                var outN = validN ? n : (hasSkinN ? skinN : -toward[i]);
                var t1 = Vector3.Cross(outN, Mathf.Abs(outN.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
                var t2 = Vector3.Cross(outN, t1);
                int hits = (Hits(p, outN, grid, pts, tris, w.seen) ? 1 : 0)
                           + (Hits(p, outN * cos + t1 * sin, grid, pts, tris, w.seen) ? 1 : 0) + (Hits(p, outN * cos - t1 * sin, grid, pts, tris, w.seen) ? 1 : 0)
                           + (Hits(p, outN * cos + t2 * sin, grid, pts, tris, w.seen) ? 1 : 0) + (Hits(p, outN * cos - t2 * sin, grid, pts, tris, w.seen) ? 1 : 0);
                // skinning: wholly the top's from 2 of the 5 rays, half from one: the band just under the hem, where a tilted ray still
                // meets the top, moves partly with it (the flap of a back pocket there rose over the hoodie's hem with the knee up in a
                // sprint: 0 / 1/3 / 1/2 for one ray measured ~55 / 20-35 / ? px over the hem in the creator's hips shot)
                skinRaw[i] = Mathf.InverseLerp(0f, 2f, hits);
                bool allowPoke = !seated || p.y >= topLow - 0.005f;
                bool outward = skinNear && Vector3.Dot(toward[i], outN) < -0.25f && (!hasSkinN || Vector3.Dot(outN, skinN) >= 0.35f);
                float poke = (allowPoke && outward) ? HitDist(p, -outN, PokeReach, grid, pts, tris, w.seen) : -1f;
                if (allowPoke && outward && poke <= 0f && p.y >= topLow - 0.015f)
                {
                    var upDir = (-outN * cos + Vector3.up * sin).normalized;
                    var dnDir = (-outN * cos - Vector3.up * sin).normalized;
                    float p1 = Vector3.Dot(upDir, toward[i]) > 0.35f ? HitDist(p, upDir, PokeReach * 0.85f, grid, pts, tris, w.seen) : -1f;
                    float p2 = Vector3.Dot(dnDir, toward[i]) > 0.35f ? HitDist(p, dnDir, PokeReach * 0.85f, grid, pts, tris, w.seen) : -1f;
                    if (p1 > 0f && p2 > 0f) poke = Mathf.Min(p1, p2);
                    else if (p1 > 0f) poke = p1;
                    else if (p2 > 0f) poke = p2;
                }
                if (poke > 0f)
                {
                    cover[i] = 1f;
                    skinRaw[i] = 1f;
                    w.covered++;
                    float maxPoke = seated ? 0.024f : PokeDepth;
                    float need = Mathf.Min(maxPoke, poke + PokeMargin);
                    cap[i] = amount[i] = minAmount[i] = need;
                    toward[i] = -outN;
                    w.poked++;
                    w.moved++;
                    return;
                }
                if (hits < 2) return;
                cover[i] = Mathf.InverseLerp(1f, 5f, hits);
                w.covered++;
                if (!skinNear || room[i] <= 0f) return;
                // seated: the posed skin is only approximate (a heavy belly folds over the waistband), and "toward the skin" could point OUT
                // of the cloth: the court shorts' waistband was pushed out along the jersey's hem. Seated, only moves into the cloth count.
                if (seated && Vector3.Dot(toward[i], outN) > -0.3f) return;
                amount[i] = Mathf.Min(maxDepth, room[i]) * cover[i];
                cap[i] = Mathf.Min(maxDepth, room[i]);
                w.moved++;
            }
            System.Threading.Tasks.Parallel.For(0, nv, () => new TuckWork(), (i, _, w) => { OneVertex(i, w); return w; }, w =>
            {
                System.Threading.Interlocked.Add(ref poked, w.poked);
                System.Threading.Interlocked.Add(ref moved, w.moved);
                System.Threading.Interlocked.Add(ref covered, w.covered);
            });
            if (covered == 0) return null;

            // smooth over the mesh (pockets, flaps and loops ride with the panel under them; no step where the covered part ends), then
            // keep poked vertices anchored by their minAmount floor so smoothing never drags waistbands back outside the top hem
            var tri = mesh.triangles;
            var sum = new float[nv];
            var sumCover = new float[nv];
            var cnt = new float[nv];
            for (int pass = 0; pass < 4; pass++)
            {
                System.Array.Clear(sum, 0, nv); System.Array.Clear(sumCover, 0, nv); System.Array.Clear(cnt, 0, nv);
                for (int t = 0; t + 2 < tri.Length; t += 3)
                    for (int e = 0; e < 3; e++)
                    {
                        int a = tri[t + e], b = tri[t + (e + 1) % 3];
                        sum[a] += amount[b]; sumCover[a] += cover[b]; cnt[a] += 1f;
                        sum[b] += amount[a]; sumCover[b] += cover[a]; cnt[b] += 1f;
                    }
                for (int i = 0; i < nv; i++)
                {
                    if (cnt[i] <= 0f) continue;
                    float smoothed = 0.5f * amount[i] + 0.5f * sum[i] / cnt[i];
                    float hi = Mathf.Max(cap[i], Mathf.Min(room[i], maxDepth));
                    amount[i] = Mathf.Clamp(smoothed, minAmount[i], Mathf.Max(hi, minAmount[i]));
                    cover[i] = 0.5f * cover[i] + 0.5f * sumCover[i] / cnt[i];
                }
            }
            var tuck = new Tuck { delta = new Vector3[nv] };
            for (int i = 0; i < nv; i++)
                if (amount[i] > 1e-5f && toward[i].sqrMagnitude > 0.5f)
                {
                    var d = toward[i] * amount[i];
                    if (botMats != null) d = botMats[i].inverse.MultiplyVector(d);   // posed body frame -> bind body frame
                    tuck.delta[i] = fromBody.MultiplyVector(d);
                }

            if (shape != null || seated)
            {
                Debug.Log($"[LayerTuck] {mesh.name} under {top.name} at {shape} 1: {moved} of {nv} vertices tucked in ({poked} were out through it)");
                return tuck;
            }
            // the covered part skins like the top over it
            var skinCover = Spread(at, skinRaw, topLow);
            int reskinned = Reskin(mesh, at, skinCover, pts, ptPart, ptVert, parts, tuck);
            // the leg pose correctives (GarmentPose: ClothPoseLeg*, ClothLayerStride*) push the seat out once a thigh is 55 degrees
            // forward, for the buttock: under the top the pants move with the top and the skin there is hidden, and the push lifted the
            // flap of a back pocket over the hoodie's hem at every sprint step
            tuck.legKeep = new float[nv];
            for (int i = 0; i < nv; i++) tuck.legKeep[i] = 1f - Mathf.Clamp01(skinCover[i]);
            Debug.Log($"[LayerTuck] {mesh.name} under {top.name}: {moved} of {nv} vertices tucked in (up to {Depth * 1000f:0} mm; {poked} out through it, back in up to {PokeDepth * 1000f:0} mm), " +
                      $"{reskinned} skinned like the top" + (stood.Count > 0 ? $" (top bones the bottom lacks: {string.Join(", ", stood)})" : ""));
            return tuck;
        }

        /// <summary>A top renderer's weights per vertex, its bones mapped to the bottom's (a bone the bottom lacks goes to its nearest
        /// ancestor the bottom has: Spine -> Hips; -1 = none).</summary>
        static (int[] start, byte[] count, BoneWeight1[] weights, int[] toBottom) Skinning(SkinnedMeshRenderer smr, Mesh m, Dictionary<string, int> bottomBone,
                                                                                                         SortedSet<string> stood)
        {
            var counts = m.GetBonesPerVertex();
            var all = m.GetAllBoneWeights();
            var count = counts.ToArray();
            var weights = all.ToArray();
            var start = new int[count.Length];
            for (int i = 0, at = 0; i < count.Length; at += count[i], i++) start[i] = at;
            var toBottom = new int[smr.bones.Length];
            for (int b = 0; b < smr.bones.Length; b++)
            {
                toBottom[b] = -1;
                for (var t = smr.bones[b]; t != null; t = t.parent)
                    if (bottomBone.TryGetValue(t.name, out var j))
                    {
                        toBottom[b] = j;
                        if (t != smr.bones[b]) stood.Add($"{smr.bones[b].name}->{t.name}");
                        break;
                    }
            }
            return (start, count, weights, toBottom);
        }

        static bool LegShape(string name)
        {
            var clean = CharacterBlendshapes.CleanName(name);
            return clean.StartsWith("ClothPoseLeg") || clean.StartsWith("ClothLayerStride");
        }

        /// <summary>Scales the leg pose correctives of <paramref name="mesh"/> per vertex (blendshapes can only be re-added, in order).</summary>
        static void DampLegShapes(Mesh mesh, float[] keep)
        {
            int n = mesh.vertexCount, count = mesh.blendShapeCount;
            if (keep.Length != n) return;
            bool any = false;
            for (int s = 0; s < count && !any; s++) any = LegShape(mesh.GetBlendShapeName(s));
            if (!any) return;
            var frames = new List<(string name, float weight, Vector3[] dv, Vector3[] dn, Vector3[] dt)>();
            for (int s = 0; s < count; s++)
            {
                string name = mesh.GetBlendShapeName(s);
                bool leg = LegShape(name);
                for (int f = 0; f < mesh.GetBlendShapeFrameCount(s); f++)
                {
                    var dv = new Vector3[n]; var dn = new Vector3[n]; var dt = new Vector3[n];
                    mesh.GetBlendShapeFrameVertices(s, f, dv, dn, dt);
                    if (leg)
                        for (int i = 0; i < n; i++) { dv[i] *= keep[i]; dn[i] *= keep[i]; dt[i] *= keep[i]; }
                    frames.Add((name, mesh.GetBlendShapeFrameWeight(s, f), dv, dn, dt));
                }
            }
            mesh.ClearBlendShapes();
            foreach (var fr in frames) mesh.AddBlendShapeFrame(fr.name, fr.weight, fr.dv, fr.dn, fr.dt);
        }

        /// <summary>A per-vertex value averaged over every vertex within <see cref="SkinRadius"/> (tent weights), whatever piece it is on.</summary>
        static float[] Spread(Vector3[] at, float[] raw, float topLow)
        {
            int nv = at.Length;
            var grid = new Dictionary<Vector3Int, List<int>>();
            for (int i = 0; i < nv; i++)
            {
                if (at[i].y < topLow - 0.08f) continue;
                var k = Key(at[i], SkinRadius);
                if (!grid.TryGetValue(k, out var list)) grid[k] = list = new List<int>();
                list.Add(i);
            }
            var outv = new float[nv];
            for (int i = 0; i < nv; i++)
            {
                if (at[i].y < topLow - 0.08f) continue;
                var c = Key(at[i], SkinRadius);
                float sum = 0f, wsum = 0f;
                for (int x = -1; x <= 1; x++)
                for (int y = -1; y <= 1; y++)
                for (int z = -1; z <= 1; z++)
                {
                    if (!grid.TryGetValue(new Vector3Int(c.x + x, c.y + y, c.z + z), out var list)) continue;
                    foreach (var j in list)
                    {
                        float w = 1f - (at[j] - at[i]).magnitude / SkinRadius;
                        if (w <= 0f) continue;
                        sum += w * raw[j]; wsum += w;
                    }
                }
                outv[i] = wsum > 0f ? sum / wsum : 0f;
            }
            return outv;
        }

        static int Reskin(Mesh mesh, Vector3[] at3, float[] cover, List<Vector3> pts, List<int> ptPart, List<int> ptVert,
                          List<(int[] start, byte[] count, BoneWeight1[] weights, int[] toBottom)> parts, Tuck tuck)
        {
            int nv = at3.Length;
            var ownCounts = mesh.GetBonesPerVertex();
            var ownAll = mesh.GetAllBoneWeights();
            if (ownCounts.Length != nv) return 0;
            var topGrid = new Dictionary<Vector3Int, List<int>>();
            for (int i = 0; i < pts.Count; i++)
            {
                var k = Key(pts[i], TopCell);
                if (!topGrid.TryGetValue(k, out var list)) topGrid[k] = list = new List<int>();
                list.Add(i);
            }
            var perVertex = new byte[nv];
            var outWeights = new List<BoneWeight1>(ownAll.Length + nv);
            var mix = new Dictionary<int, float>();
            var topMix = new Dictionary<int, float>();
            var sorted = new List<KeyValuePair<int, float>>();
            int at = 0, reskinned = 0;
            for (int i = 0; i < nv; i++)
            {
                int own = ownCounts[i];
                float c = Mathf.Clamp01(cover[i]);
                bool blended = false;
                if (c > 0.02f && TopWeights(topGrid, pts, ptPart, ptVert, parts, at3[i], topMix))
                {
                    mix.Clear();
                    for (int j = 0; j < own; j++) Add(mix, ownAll[at + j].boneIndex, (1f - c) * ownAll[at + j].weight);
                    foreach (var kv in topMix) Add(mix, kv.Key, c * kv.Value);
                    {
                        sorted.Clear();
                        sorted.AddRange(mix);
                        sorted.Sort((x, y) => y.Value.CompareTo(x.Value));
                        int keep = Mathf.Min(4, sorted.Count);
                        float total = 0f;
                        for (int j = 0; j < keep; j++) total += sorted[j].Value;
                        if (total > 1e-6f)
                        {
                            for (int j = 0; j < keep; j++) outWeights.Add(new BoneWeight1 { boneIndex = sorted[j].Key, weight = sorted[j].Value / total });
                            perVertex[i] = (byte)keep;
                            blended = true;
                            reskinned++;
                        }
                    }
                }
                if (!blended)
                {
                    for (int j = 0; j < own; j++) outWeights.Add(ownAll[at + j]);
                    perVertex[i] = (byte)own;
                }
                at += own;
            }
            if (reskinned > 0)
            {
                tuck.perVertex = perVertex;
                tuck.weights = outWeights.ToArray();
            }
            return reskinned;
        }

        static void Add(Dictionary<int, float> mix, int bone, float w)
        {
            if (w <= 0f) return;
            mix.TryGetValue(bone, out var had);
            mix[bone] = had + w;
        }

        /// <summary>The top's skinning round <paramref name="p"/>: its vertices within <see cref="TopWeightRadius"/> (tent weights; the nearest
        /// one when none is that close), mapped to the bottom's bones and normalized. False when nothing maps.</summary>
        static bool TopWeights(Dictionary<Vector3Int, List<int>> grid, List<Vector3> pts, List<int> ptPart, List<int> ptVert,
                               List<(int[] start, byte[] count, BoneWeight1[] weights, int[] toBottom)> parts, Vector3 p, Dictionary<int, float> mix)
        {
            mix.Clear();
            var c = Key(p, TopCell);
            int rings = Mathf.CeilToInt(TopWeightRadius / TopCell);
            float total = 0f;
            for (int x = -rings; x <= rings; x++)
            for (int y = -rings; y <= rings; y++)
            for (int z = -rings; z <= rings; z++)
            {
                if (!grid.TryGetValue(new Vector3Int(c.x + x, c.y + y, c.z + z), out var list)) continue;
                foreach (var i in list)
                {
                    float w = 1f - (pts[i] - p).magnitude / TopWeightRadius;
                    if (w > 0f) total += AddTop(parts, ptPart[i], ptVert[i], w, mix);
                }
            }
            if (total <= 1e-6f)
            {
                int near = Nearest(grid, pts, p);
                if (near < 0) return false;
                total = AddTop(parts, ptPart[near], ptVert[near], 1f, mix);
                if (total <= 1e-6f) return false;
            }
            var keys = new List<int>(mix.Keys);
            float sum = 0f;
            foreach (var k in keys) sum += mix[k];
            if (sum <= 1e-6f) return false;
            foreach (var k in keys) mix[k] /= sum;
            return true;
        }

        static float AddTop(List<(int[] start, byte[] count, BoneWeight1[] weights, int[] toBottom)> parts, int part, int v, float scale, Dictionary<int, float> mix)
        {
            var sk = parts[part];
            if (v >= sk.count.Length) return 0f;
            float mapped = 0f;
            for (int j = 0; j < sk.count[v]; j++)
            {
                var w = sk.weights[sk.start[v] + j];
                int b = w.boneIndex < sk.toBottom.Length ? sk.toBottom[w.boneIndex] : -1;
                if (b < 0) continue;
                Add(mix, b, scale * w.weight);
                mapped += w.weight;
            }
            return mapped * scale;
        }

        static int Nearest(Dictionary<Vector3Int, List<int>> grid, List<Vector3> pts, Vector3 p)
        {
            var c = Key(p, TopCell);
            int rings = Mathf.CeilToInt(TopMax / TopCell);
            int found = -1;
            float best = TopMax;
            for (int r = 0; r <= rings; r++)
            {
                for (int x = -r; x <= r; x++)
                for (int y = -r; y <= r; y++)
                for (int z = -r; z <= r; z++)
                {
                    if (Mathf.Max(Mathf.Abs(x), Mathf.Max(Mathf.Abs(y), Mathf.Abs(z))) != r) continue;
                    if (!grid.TryGetValue(new Vector3Int(c.x + x, c.y + y, c.z + z), out var list)) continue;
                    foreach (var i in list)
                    {
                        float d = (pts[i] - p).magnitude;
                        if (d < best) { best = d; found = i; }
                    }
                }
                if (found >= 0 && best <= r * TopCell) break;
            }
            return found;
        }

        /// <summary>One worker's scratch in <see cref="Measure"/>'s vertex loop.</summary>
        sealed class TuckWork
        {
            public readonly HashSet<int> seen = new HashSet<int>();
            public int poked, moved, covered;
        }

        static Vector3Int Key(Vector3 p, float cell) =>
            new Vector3Int(Mathf.FloorToInt(p.x / cell), Mathf.FloorToInt(p.y / cell), Mathf.FloorToInt(p.z / cell));

        static bool NearestSkin(Dictionary<Vector3Int, List<(Vector3 p, Vector3 n)>> grid, Vector3 p, out Vector3 nearest, out Vector3 nearestN)
        {
            nearest = default;
            nearestN = default;
            float best = BodyMax;
            var c = Key(p, BodyCell);
            int rings = Mathf.CeilToInt(BodyMax / BodyCell);
            bool found = false;
            for (int r = 0; r <= rings; r++)
            {
                for (int x = -r; x <= r; x++)
                for (int y = -r; y <= r; y++)
                for (int z = -r; z <= r; z++)
                {
                    if (Mathf.Max(Mathf.Abs(x), Mathf.Max(Mathf.Abs(y), Mathf.Abs(z))) != r) continue;
                    if (!grid.TryGetValue(new Vector3Int(c.x + x, c.y + y, c.z + z), out var list)) continue;
                    foreach (var v in list)
                    {
                        float d = (v.p - p).magnitude;
                        if (d < best) { best = d; nearest = v.p; nearestN = v.n; found = true; }
                    }
                }
                if (found && best <= r * BodyCell) break;
            }
            return found;
        }

        static bool Hits(Vector3 origin, Vector3 dir, Dictionary<Vector3Int, List<int>> grid, List<Vector3> pts, List<int> tris, HashSet<int> seen)
        {
            seen.Clear();
            for (float s = 0f; s <= Reach + 1e-4f; s += Step)
            {
                if (!grid.TryGetValue(Key(origin + dir * s, Cell), out var list)) continue;
                foreach (var t in list)
                {
                    if (!seen.Add(t)) continue;
                    if (Ray(origin, dir, pts[tris[t]], pts[tris[t + 1]], pts[tris[t + 2]], out float d) && d > 0.0005f && d <= Reach) return true;
                }
            }
            return false;
        }

        /// <summary>Per bone name, the body-frame transform of the seated pose: thighs forward about the hip joints, shins back about the knees.</summary>
        static Dictionary<string, Matrix4x4> SeatPose(BodyBind bind)
        {
            var pose = new Dictionary<string, Matrix4x4>();
            if (!bind.Has("LeftUpperLeg") || !bind.Has("LeftLowerLeg") || !bind.Has("LeftFoot")) return pose;
            // forward = the way the toes point (the body frame's own convention)
            var toe = bind.Has("LeftToes") ? bind.Bone("LeftToes") : bind.Bone("LeftFoot") + Vector3.forward * 0.1f;
            float fwd = Mathf.Sign((toe - bind.Bone("LeftFoot")).z);
            foreach (var side in new[] { "Left", "Right" })
            {
                var hip = bind.Bone(side + "UpperLeg");
                var knee = bind.Bone(side + "LowerLeg");
                var thigh = Matrix4x4.Translate(hip) * Matrix4x4.Rotate(Quaternion.AngleAxis(-SeatHip * fwd, Vector3.right)) * Matrix4x4.Translate(-hip);
                var bend = Matrix4x4.Translate(knee) * Matrix4x4.Rotate(Quaternion.AngleAxis(SeatKnee * fwd, Vector3.right)) * Matrix4x4.Translate(-knee);
                var shin = thigh * bend;
                pose[side + "UpperLeg"] = thigh;
                pose[side + "UpperLegTwist"] = thigh;
                foreach (var b in new[] { "LowerLeg", "LowerLegTwist", "Foot", "Toes" }) pose[side + b] = shin;
            }
            return pose;
        }

        /// <summary>Linear-blend skinning matrices (body frame) of a renderer's vertices for a pose given per bone name.</summary>
        static Matrix4x4[] VertexPose(SkinnedMeshRenderer smr, Mesh m, Dictionary<string, Matrix4x4> pose)
        {
            var counts = m.GetBonesPerVertex();
            var all = m.GetAllBoneWeights();
            var mats = new Matrix4x4[m.vertexCount];
            var boneMat = new Matrix4x4[smr.bones.Length];
            for (int b = 0; b < boneMat.Length; b++)
                boneMat[b] = smr.bones[b] != null && pose.TryGetValue(smr.bones[b].name, out var pm) ? pm : Matrix4x4.identity;
            for (int v = 0, at = 0; v < mats.Length && v < counts.Length; at += counts[v], v++)
            {
                var acc = new Matrix4x4();
                float tw = 0f;
                for (int k = 0; k < counts[v]; k++)
                {
                    var bw = all[at + k];
                    if (bw.boneIndex < 0 || bw.boneIndex >= boneMat.Length) continue;
                    var bm = boneMat[bw.boneIndex];
                    for (int e = 0; e < 16; e++) acc[e] += bm[e] * bw.weight;
                    tw += bw.weight;
                }
                if (tw < 1e-4f) { mats[v] = Matrix4x4.identity; continue; }
                for (int e = 0; e < 16; e++) acc[e] /= tw;
                mats[v] = acc;
            }
            return mats;
        }

        /// <summary>Distance to the nearest top triangle along the ray within maxDist, or -1.</summary>
        static float HitDist(Vector3 origin, Vector3 dir, float maxDist, Dictionary<Vector3Int, List<int>> grid, List<Vector3> pts, List<int> tris, HashSet<int> seen)
        {
            seen.Clear();
            float best = -1f;
            for (float s = 0f; s <= maxDist + Step; s += Step * 0.5f)
            {
                if (!grid.TryGetValue(Key(origin + dir * s, Cell), out var list)) continue;
                foreach (var t in list)
                {
                    if (!seen.Add(t)) continue;
                    if (Ray(origin, dir, pts[tris[t]], pts[tris[t + 1]], pts[tris[t + 2]], out float d) && d > 0.0005f && d <= maxDist && (best < 0f || d < best))
                        best = d;
                }
            }
            return best;
        }

        // Moller-Trumbore, both faces
        static bool Ray(Vector3 o, Vector3 d, Vector3 a, Vector3 b, Vector3 c, out float t)
        {
            t = 0f;
            Vector3 e1 = b - a, e2 = c - a, h = Vector3.Cross(d, e2);
            float det = Vector3.Dot(e1, h);
            if (Mathf.Abs(det) < 1e-12f) return false;
            float inv = 1f / det;
            Vector3 s = o - a;
            float u = Vector3.Dot(s, h) * inv;
            if (u < 0f || u > 1f) return false;
            var q = Vector3.Cross(s, e1);
            float v = Vector3.Dot(d, q) * inv;
            if (v < 0f || u + v > 1f) return false;
            t = Vector3.Dot(e2, q) * inv;
            return true;
        }
    }
}
