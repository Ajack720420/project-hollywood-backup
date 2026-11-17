#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.ExteriorFinish
{
    public static partial class ExteriorFinishBaker
    {
        /// <summary>One point on a surface to measure: where, which way the surface faces, and which way lies the face's own interior (so rays start clear of a neighbouring face at a corner).</summary>
        struct Sample
        {
            public Vector3 position, normal, inward;
        }

        /// <summary>
        /// The brightest sky value the bake writes. A finished vertex is never pure white in red, so the shader can tell a
        /// finished surface from an unfinished one sharing its mesh (the room side of the same wall) and leave that one
        /// exactly as Lit draws it.
        /// </summary>
        const float MaxSky = 250f / 255f;

        // The ray side of the bake. Every drawn opaque mesh near the houses becomes a temporary world-space mesh collider
        // (architecture on layer 31, everything else on layer 30), and each sample is measured with one batch of rays:
        //   64 cosine-spread rays over the face's hemisphere. How near each stops gives corner tightness (0.5 m), local
        //      occlusion (3 m) and how enclosed the place is (6 m) at once; a ray that lands on an up-facing surface counts
        //      for less (the ground blocks the sky but throws light back). The share that meets nothing in 40 m is how
        //      open the spot is.
        //   one ray up the face, 3 cm off it, against architecture only: the ledge rain runs off onto this point.
        //   one ray straight up from 45 cm out: is the spot rained on at all, or under an eave, a porch roof, a ceiling?
        //   one ray straight down from 12 cm out, against the ground and paving only (not a sill or a quoin): how far
        //      below is the surface rain splashes up from? A second from 60 cm out must find the same surface, so a snow
        //      cap on a sill or a fire-escape grating (not architecture, but no broader than a ledge) splashes nothing.
        // Indoors is the voxel grid's call alone: a test on the rays ("sheltered and sees no open air") also caught the
        // underside of every cornice and the walls under the chateau's balconies, whose rays all end on the ground.
        sealed class Tracer : IDisposable
        {
            public const int ArchitectureLayer = 31, SurroundLayer = 30;
            const int HemisphereRays = 64, RaysPerSample = HemisphereRays + 4;
            const float Reach = 6f, LocalReach = 3f, CornerReach = .5f, OpenReach = 40f;
            const int ChunkSamples = 4000;

            readonly List<GameObject> blockers = new List<GameObject>();
            readonly List<Mesh> meshes = new List<Mesh>();
            readonly Vector3[] hemisphere = new Vector3[HemisphereRays];
            NativeArray<RaycastCommand> commands;
            NativeArray<RaycastHit> hits;
            public long RaysCast, ColliderTriangles;
            public int ColliderCount;
            /// <summary>What sheltered the samples the rays put indoors (by occluder), for the report.</summary>
            public readonly Dictionary<string, int> ShelterHits = new Dictionary<string, int>();

            public Tracer(IEnumerable<(Vector3[] world, int[] triangles, bool architecture, string label)> occluders)
            {
                // Cosine-weighted directions about +Z on a golden-angle spiral: the same set for every sample, turned into
                // the face's frame, so two neighbouring vertices on one wall are measured with parallel rays and the result
                // varies smoothly between them instead of carrying sampling noise.
                const float golden = 2.39996323f;
                for (int i = 0; i < HemisphereRays; i++)
                {
                    float u = (i + .5f) / HemisphereRays, r = Mathf.Sqrt(u), phi = i * golden;
                    hemisphere[i] = new Vector3(r * Mathf.Cos(phi), r * Mathf.Sin(phi), Mathf.Sqrt(1f - u));
                }
                foreach (var (world, triangles, architecture, label) in occluders)
                {
                    if (triangles.Length < 3 || world.Length < 3) continue;
                    var mesh = new Mesh { name = "Exterior finish blocker", indexFormat = world.Length > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16, hideFlags = HideFlags.HideAndDontSave };
                    mesh.SetVertices(world); mesh.SetTriangles(triangles, 0, true);
                    var go = new GameObject(label) { layer = architecture ? ArchitectureLayer : SurroundLayer, hideFlags = HideFlags.HideAndDontSave };
                    var c = go.AddComponent<MeshCollider>();
                    c.cookingOptions = MeshColliderCookingOptions.UseFastMidphase;   // as the survey proved: quick to cook, same hits as single casts
                    c.sharedMesh = mesh;
                    blockers.Add(go); meshes.Add(mesh); ColliderTriangles += triangles.Length / 3;
                }
                ColliderCount = blockers.Count;
                Physics.SyncTransforms();
                commands = new NativeArray<RaycastCommand>(ChunkSamples * RaysPerSample, Allocator.Persistent);
                hits = new NativeArray<RaycastHit>(ChunkSamples * RaysPerSample, Allocator.Persistent);
            }

            public void Dispose()
            {
                if (commands.IsCreated) commands.Dispose();
                if (hits.IsCreated) hits.Dispose();
                foreach (var b in blockers) if (b) Object.DestroyImmediate(b);
                foreach (var m in meshes) if (m) Object.DestroyImmediate(m);
                blockers.Clear(); meshes.Clear();
            }

            /// <summary>
            /// The finish at each sample (x = open sky and air, 1 = clear; y = run-off from a ledge above; z = splash grime;
            /// w = corner tightness; all 0..1), and whether the spot counts as outdoors at all.
            /// </summary>
            public void Measure(IList<Sample> samples, Vector4[] values, bool[] exposed)
            {
                var all = new QueryParameters((1 << ArchitectureLayer) | (1 << SurroundLayer), false, QueryTriggerInteraction.Ignore, true);
                var architecture = new QueryParameters(1 << ArchitectureLayer, false, QueryTriggerInteraction.Ignore, true);
                var ground = new QueryParameters(1 << SurroundLayer, false, QueryTriggerInteraction.Ignore, true);
                for (int start = 0; start < samples.Count; start += ChunkSamples)
                {
                    int count = Mathf.Min(ChunkSamples, samples.Count - start);
                    for (int s = 0; s < count; s++)
                    {
                        var sample = samples[start + s];
                        var n = sample.normal;
                        // A frame on the face that depends on the normal alone.
                        var helper = Mathf.Abs(n.y) < .999f ? Vector3.up : Vector3.right;
                        var t = Vector3.Cross(helper, n).normalized; var b = Vector3.Cross(n, t);
                        var from = sample.position + n * .012f + sample.inward * .018f;
                        int k = s * RaysPerSample;
                        for (int i = 0; i < HemisphereRays; i++)
                        {
                            var h = hemisphere[i];
                            commands[k + i] = new RaycastCommand(from, t * h.x + b * h.y + n * h.z, all, OpenReach);
                        }
                        // Up the face (up the slope of a roof): what overhangs this point, close in?
                        var up = Vector3.up - n * n.y;
                        bool faceRunsUp = n.y > -.3f && n.y < .97f && up.sqrMagnitude > 1e-4f;
                        commands[k + HemisphereRays] = new RaycastCommand(sample.position + n * .03f + sample.inward * .018f, faceRunsUp ? up.normalized : Vector3.up, architecture, faceRunsUp ? 3.5f : .001f);
                        commands[k + HemisphereRays + 1] = new RaycastCommand(sample.position + n * .45f + Vector3.up * .02f, Vector3.up, all, n.y > -.3f ? 40f : .001f);
                        bool wall = Mathf.Abs(n.y) < .5f;
                        commands[k + HemisphereRays + 2] = new RaycastCommand(sample.position + n * .12f, Vector3.down, ground, wall ? 2.5f : .001f);
                        commands[k + HemisphereRays + 3] = new RaycastCommand(sample.position + n * .6f, Vector3.down, ground, wall ? 2.8f : .001f);
                    }
                    RaycastCommand.ScheduleBatch(commands.GetSubArray(0, count * RaysPerSample), hits.GetSubArray(0, count * RaysPerSample), 512, 1).Complete();
                    RaysCast += (long)count * RaysPerSample;
                    for (int s = 0; s < count; s++)
                    {
                        var n = samples[start + s].normal;
                        int k = s * RaysPerSample;
                        float local = 0, far = 0, corner = 0; int open = 0;
                        for (int i = 0; i < HemisphereRays; i++)
                        {
                            var hit = hits[k + i];
                            if (hit.normal == Vector3.zero) { open++; continue; }   // nothing within 40 m
                            float d = hit.distance;
                            if (d >= Reach) continue;
                            float bounce = hit.normal.y > .5f ? .6f : 1f;
                            if (d < LocalReach) { float f = 1f - d / LocalReach; local += bounce * f * f; }
                            far += bounce * (1f - d / Reach);
                            if (d < CornerReach) corner += 1f - d / CornerReach;
                        }
                        local /= HemisphereRays; far /= HemisphereRays; corner /= HemisphereRays;
                        float sky = Mathf.Clamp(1f - (.85f * local + .45f * far), .18f, MaxSky);

                        var ledge = hits[k + HemisphereRays]; var rain = hits[k + HemisphereRays + 1]; var below = hits[k + HemisphereRays + 2]; var beyond = hits[k + HemisphereRays + 3];
                        bool downward = n.y <= -.3f, faceRunsUp = n.y > -.3f && n.y < .97f;
                        bool sheltered = downward || rain.normal != Vector3.zero, underLedge = ledge.normal != Vector3.zero;
                        float streak = 0f;
                        if (faceRunsUp && !sheltered) streak = underLedge ? Mathf.Exp(-ledge.distance / .9f) : .06f;
                        float grime = 0f;
                        if (!sheltered && Mathf.Abs(n.y) < .5f && below.normal != Vector3.zero && beyond.normal != Vector3.zero && Mathf.Abs(beyond.distance - below.distance) < .15f)
                            grime = Mathf.Exp(-below.distance / .45f);
                        values[start + s] = new Vector4(sky, streak, grime, Mathf.Clamp01(corner * 2.4f));
                        exposed[start + s] = true;
                    }
                }
            }
        }
    }
}
#endif
