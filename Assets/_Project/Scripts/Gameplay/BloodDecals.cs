using System.Collections.Generic;
using ProjectHollywood.Config;
using ProjectHollywood.Networking;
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
    /// Footprints: anyone who walks through a wet pool or splatter leaves a few prints that fade as their soles run dry
    /// (BloodPresenter steps, BloodRules numbers), drawn from a small sole atlas made here at runtime.
    /// </summary>
    public sealed class BloodDecals : MonoBehaviour
    {
        public enum Mark { Splat = 0, Splatter = 1, Pool = 2, Drips = 3, Footprint = 4 }

        private sealed class Decal
        {
            public GameObject go; public MeshFilter filter; public MeshRenderer renderer;
            public Mark mark;
            public float full, born, grow;
            public bool spreading;
        }

        private struct Pending { public float at; public Vector3 point, normal, along; public float radius; public Mark mark; }

        private static BloodDecals _instance;
        private static Material _material, _footMaterial;
        private static Texture2D _footAtlas;
        private static readonly Mesh[] Meshes = new Mesh[4];
        private static readonly Mesh[] FootMeshes = new Mesh[8];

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
                    if (d.go != null && d.go.activeSelf && (mark == null || d.mark == mark.Value)) count++;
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
                        if (d.go != null && d.go.activeSelf && d.mark == Mark.Pool) largest = Mathf.Max(largest, d.go.transform.localScale.x);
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

        /// <summary>A foot coming down here lands in wet blood: most of a pool, or the middle of a splatter on the floor.</summary>
        public static bool WetBloodAt(Vector3 feet)
        {
            if (!Enabled || _instance == null) return false;
            float now = Time.time;
            foreach (var d in _instance._decals)
            {
                if (d.go == null || !d.go.activeSelf || (d.mark != Mark.Pool && d.mark != Mark.Splatter && d.mark != Mark.Splat)) continue;
                var t = d.go.transform;
                if (t.up.y < .7f) continue; // a splat on a wall
                Vector3 offset = feet - t.position;
                float across = new Vector2(offset.x, offset.z).magnitude;
                if (BloodRules.StepsIn(across, offset.y, t.localScale.x, d.mark == Mark.Pool, now - d.born)) return true;
            }
            return false;
        }

        /// <summary>One bloody print under a foot coming down, toes along <paramref name="forward"/>; level 0 is a full print, 3 the last smudge.</summary>
        public static void Footprint(Vector3 foot, Vector3 forward, bool left, int level)
        {
            if (!Enabled) return;
            forward.y = 0f;
            if (forward.sqrMagnitude < .0001f || !Probe(foot + Vector3.up * .45f, Vector3.down, 1.1f, out var floor) || floor.normal.y < .75f) return;
            Instance.PlaceFootprint(floor.point, floor.normal, forward.normalized, left, Mathf.Clamp(level, 0, 3));
        }

        public static void Clear()
        {
            Generation++;
            if (_instance == null) return;
            foreach (var d in _instance._decals) if (d.go) d.go.SetActive(false);
            _instance._pending.Clear();
        }

        // ---------------------------------------------------------------- placement
        // Nearest static surface along the ray (StaticScenery): characters, doors, closets, pickups and rigidbodies are passed over.
        private static bool Probe(Vector3 from, Vector3 direction, float reach, out RaycastHit best) => StaticScenery.Raycast(from, direction, reach, out best);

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
            decal.mark = mark;
            if (decal.renderer.sharedMaterial != LoadMaterial()) decal.renderer.sharedMaterial = LoadMaterial();
            decal.full = radius; decal.born = Time.time; decal.grow = grow; decal.spreading = grow > 0;
            float start = decal.spreading ? BloodRules.PoolRadius(0, radius, grow) : radius;
            t.localScale = new Vector3(start, 1, start);
            decal.go.SetActive(true);
        }

        private void PlaceFootprint(Vector3 point, Vector3 normal, Vector3 forward, bool left, int level)
        {
            var material = FootMaterial();
            if (material == null) return;
            // Over a ledge or a stair edge a print just isn't made (no shrinking: a half-size shoe would look wrong).
            if (FitToSurface(point, normal, BloodRules.FootprintSize * .5f, 1) <= 0f) return;
            Vector3 tangent = Vector3.ProjectOnPlane(forward, normal);
            if (tangent.sqrMagnitude < .0001f) return;
            var decal = Next();
            var t = decal.go.transform;
            // Prints go on top of the pool they came out of, so they sit a little higher than the other marks.
            t.SetPositionAndRotation(point + normal * (BloodRules.SurfaceOffset + .007f + (_placed++ % 16) * .0004f), Quaternion.LookRotation(tangent.normalized, normal));
            decal.filter.sharedMesh = FootMesh(level, left);
            decal.mark = Mark.Footprint;
            if (decal.renderer.sharedMaterial != material) decal.renderer.sharedMaterial = material;
            decal.full = BloodRules.FootprintSize; decal.born = Time.time; decal.grow = 0f; decal.spreading = false;
            t.localScale = new Vector3(BloodRules.FootprintSize, 1, BloodRules.FootprintSize);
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
                var created = new Decal { go = go, filter = filter, renderer = renderer };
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

        // The prints' material: the blood decal's, with the sole atlas instead of the splats.
        private static Material FootMaterial()
        {
            if (_footMaterial != null) return _footMaterial;
            var source = LoadMaterial();
            if (source == null) return null;
            _footMaterial = new Material(source) { name = "Blood footprints (runtime)" };
            var atlas = FootAtlas();
            if (_footMaterial.HasProperty("_BaseMap")) _footMaterial.SetTexture("_BaseMap", atlas);
            if (_footMaterial.HasProperty("_MainTex")) _footMaterial.SetTexture("_MainTex", atlas);
            return _footMaterial;
        }

        /// <summary>
        /// A 2x2 atlas of a left shoe's sole printed in blood, toes up: a full print, then three ever fainter and more broken
        /// ones as the blood runs out. Made once in code (a small texture, no import settings to keep right).
        /// </summary>
        public static Texture2D FootAtlas()
        {
            if (_footAtlas != null) return _footAtlas;
            const int cell = 128, size = cell * 2;
            var pixels = new Color32[size * size];
            float[] strength = { 1f, .78f, .55f, .34f }, dropout = { .0f, .18f, .38f, .58f };
            for (int level = 0; level < 4; level++)
            {
                int ox = level % 2 * cell, oy = level / 2 * cell;
                for (int y = 0; y < cell; y++)
                    for (int x = 0; x < cell; x++)
                    {
                        float u = (x + .5f) / cell * 2f - 1f, v = (y + .5f) / cell * 2f - 1f;
                        float a = SoleCoverage(u, v);
                        if (a > 0f)
                        {
                            // Tread lines across the sole, blotchy coverage, and more of it missing the drier the shoe.
                            float tread = .62f + .38f * Mathf.Clamp01(Mathf.Sin(v * 46f) * 3f + 1.2f);
                            float blot = Mathf.PerlinNoise(x * .11f + level * 17.3f, y * .11f + level * 5.1f);
                            float speck = Mathf.PerlinNoise(x * .37f + 91f, y * .37f + level * 23f);
                            float keep = Mathf.Clamp01((blot * .7f + speck * .3f - dropout[level]) * 4f);
                            a *= tread * keep * strength[level];
                        }
                        float shade = .78f + .22f * Mathf.PerlinNoise(x * .05f + 40f, y * .05f);
                        pixels[(oy + y) * size + ox + x] = new Color32((byte)(96 * shade), (byte)(5 * shade), (byte)(7 * shade), (byte)(Mathf.Clamp01(a) * 235f));
                    }
            }
            _footAtlas = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = "Blood footprints", wrapMode = TextureWrapMode.Clamp, anisoLevel = 4, filterMode = FilterMode.Trilinear };
            _footAtlas.SetPixels32(pixels);
            _footAtlas.Apply(true, false);   // kept readable (256 px, small) so tests can check the prints
            return _footAtlas;
        }

        // How much of a left sole covers (u, v), both -1..1 across the cell, toes at +v: a forefoot that bulges to the
        // outside, a narrow arch that barely touches, and a round heel. Soft edges.
        private static float SoleCoverage(float u, float v)
        {
            float Ellipse(float cu, float cv, float ru, float rv) { float du = (u - cu) / ru, dv = (v - cv) / rv; return 1f - Mathf.Sqrt(du * du + dv * dv); }
            float fore = Ellipse(-.04f, .42f, .36f, .5f);
            float toe = Ellipse(.02f, .78f, .27f, .17f);
            float heel = Ellipse(.01f, -.66f, .25f, .28f);
            float arch = v > -.42f && v < .02f ? (1f - Mathf.Abs(u + .1f) / .13f) * .45f : -1f;
            float shape = Mathf.Max(Mathf.Max(fore, toe), Mathf.Max(heel, arch));
            return Mathf.Clamp01(shape * 9f);
        }

        // A print's quad: one cell of the sole atlas, mirrored for the right foot.
        private static Mesh FootMesh(int level, bool left)
        {
            int index = level * 2 + (left ? 0 : 1);
            if (FootMeshes[index] != null) return FootMeshes[index];
            float u0 = level % 2 * .5f, v0 = level / 2 * .5f, u1 = u0 + .5f, v1 = v0 + .5f;
            if (!left) (u0, u1) = (u1, u0);
            var mesh = new Mesh { name = "Blood footprint " + level + (left ? " L" : " R") };
            mesh.vertices = new[] { new Vector3(-1, 0, -1), new Vector3(1, 0, -1), new Vector3(1, 0, 1), new Vector3(-1, 0, 1) };
            mesh.uv = new[] { new Vector2(u0, v0), new Vector2(u1, v0), new Vector2(u1, v1), new Vector2(u0, v1) };
            mesh.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
            mesh.tangents = new[] { new Vector4(1, 0, 0, 1), new Vector4(1, 0, 0, 1), new Vector4(1, 0, 0, 1), new Vector4(1, 0, 0, 1) };
            mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            mesh.RecalculateBounds();
            return FootMeshes[index] = mesh;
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
