using System.Collections.Generic;
using ProjectHollywood.Config;
using ProjectHollywood.Networking;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Blood painted on the world: splats from a hit's spray, drips from wounded guests, smears from crawling, and pools
    /// that spread under bodies. Local to each peer and never networked (every peer paints from the same replicated
    /// events and state, so the splats land in roughly the same places). Each mark is a lit, transparent quad laid on the
    /// surface from a 2x2 atlas (Resources/Vfx/BloodSplats). Only static scenery takes paint: anything with a
    /// NetworkObject (doors, closets, players, pickups) or a rigidbody is skipped, so nothing floats when a door swings.
    /// A fixed budget recycles the oldest marks, and everything is wiped when the next match counts down.
    /// </summary>
    public sealed class BloodDecals : MonoBehaviour
    {
        public enum Mark { Splat = 0, Splatter = 1, Pool = 2, Drips = 3 }

        private sealed class Decal
        {
            public GameObject go; public MeshFilter filter;
            public float full, born, grow;
            public bool spreading;
        }

        private struct Pending { public float at; public Vector3 point, normal, along; public float radius; public Mark mark; }

        private static BloodDecals _instance;
        private static Material _material;
        private static readonly Mesh[] Meshes = new Mesh[4];
        private static readonly RaycastHit[] Hits = new RaycastHit[12];

        private readonly List<Decal> _decals = new List<Decal>();
        private readonly List<Pending> _pending = new List<Pending>();
        private int _next, _placed;
        private MatchPhase _phase = MatchPhase.WaitingForPlayers;

        /// <summary>Bumps every time the marks are wiped (a new match), so per-character state can reset with them.</summary>
        public static int Generation { get; private set; }
        /// <summary>Marks showing now (of one kind, or all). For tests and diagnostics.</summary>
        public static int Count => CountOf(null);
        public static int CountOf(Mark? mark)
        {
            int count = 0;
            if (_instance != null)
                foreach (var d in _instance._decals)
                    if (d.go != null && d.go.activeSelf && (mark == null || d.filter.sharedMesh == MeshFor(mark.Value))) count++;
            return count;
        }
        /// <summary>Radius of the biggest pool showing now (metres). For tests.</summary>
        public static float LargestPool
        {
            get
            {
                float largest = 0f;
                if (_instance != null)
                    foreach (var d in _instance._decals)
                        if (d.go != null && d.go.activeSelf && d.filter.sharedMesh == MeshFor(Mark.Pool)) largest = Mathf.Max(largest, d.go.transform.localScale.x);
                return largest;
            }
        }

        public static bool Enabled =>
            Application.isPlaying && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null && PlayerPrefs.GetInt(BloodRules.GorePreference, 1) != 0;

        private static BloodDecals Instance
        {
            get
            {
                if (_instance == null) _instance = new GameObject("Blood decals").AddComponent<BloodDecals>();
                return _instance;
            }
        }

        // ---------------------------------------------------------------- what the rest of the game asks for
        /// <summary>A hit's spray: splats on whatever static scenery is behind and around the wound, plus one on the floor below.</summary>
        public static void Splatter(Vector3 wound, Vector3 direction, int count, int seed)
        {
            if (!Enabled || count <= 0) return;
            direction.y = 0; direction = direction.sqrMagnitude > .0001f ? direction.normalized : Vector3.forward;
            var random = new System.Random(seed);
            float Range(float a, float b) => a + (float)random.NextDouble() * (b - a);
            if (Probe(wound, Vector3.down, 2.5f, out var floor))
                Instance.Queue(floor, direction, Range(.32f, .5f), Mark.Splatter, .12f);
            for (int i = 0; i < count; i++)
            {
                // Mostly out through the victim and down, some sprayed wide along the swing.
                Vector3 side = Vector3.Cross(Vector3.up, direction) * Range(-1.1f, 1.1f);
                Vector3 ray = (direction * Range(.6f, 1.2f) + side + Vector3.down * Range(.15f, 1.1f)).normalized;
                if (!Probe(wound, ray, BloodRules.SplatReach, out var hit)) continue;
                bool wall = Mathf.Abs(hit.normal.y) < .5f;
                Instance.Queue(hit, ray, Range(.18f, .42f) * (wall ? .85f : 1f), random.NextDouble() < .55 ? Mark.Splatter : Mark.Splat,
                    hit.distance * BloodRules.SplatSecondsPerMetre);
            }
        }

        /// <summary>A pool that spreads under a body from <paramref name="above"/> (pelvis height is fine).</summary>
        public static void Pool(Vector3 above, float full)
        {
            if (!Enabled || !Probe(above + Vector3.up * .2f, Vector3.down, 2.4f, out var floor) || floor.normal.y < .7f) return;
            Instance.Place(floor.point, floor.normal, Random.insideUnitSphere, full, Mark.Pool, BloodRules.PoolGrowSeconds);
        }

        /// <summary>A few drops under a wounded guest.</summary>
        public static void Drip(Vector3 feet)
        {
            if (!Enabled) return;
            Vector2 jitter = Random.insideUnitCircle * .18f;
            if (!Probe(feet + new Vector3(jitter.x, .6f, jitter.y), Vector3.down, 1.6f, out var floor)) return;
            Instance.Place(floor.point, floor.normal, Random.insideUnitSphere, Random.Range(.1f, .2f), Mark.Drips, 0);
        }

        /// <summary>A smear left by a guest crawling on the floor, drawn out along their movement.</summary>
        public static void Smear(Vector3 body, Vector3 along)
        {
            if (!Enabled || !Probe(body + Vector3.up * .5f, Vector3.down, 1.6f, out var floor)) return;
            Instance.Place(floor.point, floor.normal, along, Random.Range(.28f, .4f), Mark.Splatter, 0);
        }

        public static void Clear()
        {
            Generation++;
            if (_instance == null) return;
            foreach (var d in _instance._decals) if (d.go) d.go.SetActive(false);
            _instance._pending.Clear();
        }

        // ---------------------------------------------------------------- placement
        // Nearest static surface along the ray: characters, network objects (doors, closets, pickups) and rigidbodies are passed over.
        private static bool Probe(Vector3 from, Vector3 direction, float reach, out RaycastHit best)
        {
            best = default;
            int n = Physics.RaycastNonAlloc(from, direction, Hits, reach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float nearest = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                var h = Hits[i];
                if (h.distance >= nearest || h.distance <= 0f || h.collider.attachedRigidbody != null ||
                    h.collider.GetComponentInParent<NetworkObject>() != null) continue;
                nearest = h.distance; best = h;
            }
            return nearest < float.MaxValue;
        }

        private void Queue(RaycastHit hit, Vector3 along, float radius, Mark mark, float delay) =>
            _pending.Add(new Pending { at = Time.time + delay, point = hit.point, normal = hit.normal, along = along, radius = radius, mark = mark });

        private void Place(Vector3 point, Vector3 normal, Vector3 along, float radius, Mark mark, float grow)
        {
            // Shrink a mark that would hang off a ledge or a table edge until its corners all sit on the surface.
            radius = FitToSurface(point, normal, radius, mark == Mark.Pool ? 4 : 2);
            if (radius <= .05f) return;
            Vector3 tangent = Vector3.ProjectOnPlane(along, normal);
            if (tangent.sqrMagnitude < .0001f) tangent = Vector3.ProjectOnPlane(Random.onUnitSphere, normal);
            if (tangent.sqrMagnitude < .0001f) tangent = Vector3.Cross(normal, Vector3.right);
            var decal = Next();
            var t = decal.go.transform;
            // Later marks sit a hair higher, so overlapping blood stacks in the order it was spilled.
            t.SetPositionAndRotation(point + normal * (BloodRules.SurfaceOffset + (_placed++ % 16) * .0004f), Quaternion.LookRotation(tangent.normalized, normal));
            decal.filter.sharedMesh = MeshFor(mark);
            decal.full = radius; decal.born = Time.time; decal.grow = grow; decal.spreading = grow > 0;
            float start = decal.spreading ? BloodRules.PoolRadius(0, radius, grow) : radius;
            t.localScale = new Vector3(start, 1, start);
            decal.go.SetActive(true);
        }

        private static float FitToSurface(Vector3 point, Vector3 normal, float radius, int tries)
        {
            Vector3 a = Vector3.Cross(normal, Mathf.Abs(normal.y) > .9f ? Vector3.right : Vector3.up).normalized, b = Vector3.Cross(normal, a);
            for (int attempt = 0; attempt < tries; attempt++, radius *= .65f)
            {
                bool fits = true;
                foreach (var corner in new[] { a, -a, b, -b })
                {
                    Vector3 from = point + (corner * radius * .8f) + normal * .08f;
                    if (!Physics.Raycast(from, -normal, out var hit, .2f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                        Vector3.Dot(hit.normal, normal) < .9f) { fits = false; break; }
                }
                if (fits) return radius;
            }
            return 0f;
        }

        private Decal Next()
        {
            int budget = BloodRules.DecalBudget(RuntimePlayerSettings.DesktopDisplay);
            if (_decals.Count < budget)
            {
                var go = new GameObject("Blood");
                go.layer = 2; // Ignore Raycast: blood never blocks a probe, a camera or a line of sight
                go.transform.SetParent(transform, false);
                var filter = go.AddComponent<MeshFilter>();
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = LoadMaterial();
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.lightProbeUsage = LightProbeUsage.BlendProbes;
                var created = new Decal { go = go, filter = filter };
                _decals.Add(created);
                return created;
            }
            var reused = _decals[_next % _decals.Count];
            _next++;
            return reused;
        }

        private static Material LoadMaterial()
        {
            if (_material == null) _material = Resources.Load<Material>("Vfx/Vfx_BloodDecal");
            return _material;
        }

        // Quads on the XZ plane (radius 1) showing one cell of the 2x2 atlas.
        private static Mesh MeshFor(Mark mark)
        {
            int cell = (int)mark;
            if (Meshes[cell] != null) return Meshes[cell];
            float u = cell % 2 * .5f, v = cell / 2 * .5f;
            var mesh = new Mesh { name = "Blood " + mark };
            mesh.vertices = new[] { new Vector3(-1, 0, -1), new Vector3(1, 0, -1), new Vector3(1, 0, 1), new Vector3(-1, 0, 1) };
            mesh.uv = new[] { new Vector2(u, v), new Vector2(u + .5f, v), new Vector2(u + .5f, v + .5f), new Vector2(u, v + .5f) };
            mesh.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
            mesh.tangents = new[] { new Vector4(1, 0, 0, 1), new Vector4(1, 0, 0, 1), new Vector4(1, 0, 0, 1), new Vector4(1, 0, 0, 1) };
            mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            mesh.RecalculateBounds();
            return Meshes[cell] = mesh;
        }

        private void Update()
        {
            // A new match wipes last match's blood (the rounds of one match keep it).
            var match = MatchStateNetwork.Instance;
            if (match != null && match.IsSpawned)
            {
                var phase = match.Phase.Value;
                if (phase != _phase && (phase == MatchPhase.Countdown || phase == MatchPhase.WaitingForPlayers)) Clear();
                _phase = phase;
            }
            for (int i = _pending.Count - 1; i >= 0; i--)
            {
                var p = _pending[i];
                if (Time.time < p.at) continue;
                _pending.RemoveAt(i);
                Place(p.point, p.normal, p.along, p.radius, p.mark, 0);
            }
            foreach (var d in _decals)
            {
                if (!d.spreading || d.go == null || !d.go.activeSelf) continue;
                float age = Time.time - d.born;
                float r = BloodRules.PoolRadius(age, d.full, d.grow);
                d.go.transform.localScale = new Vector3(r, 1, r);
                if (age >= d.grow) d.spreading = false;
            }
        }

        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
        }
    }
}
