using System.Collections.Generic;
using ProjectHollywood.Player;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// The White Party's snowstorm, local to each screen (nothing networked): flakes falling and drifting in gusts round the
    /// camera in layers, snow catching the street lights (SnowfallPresenter.Weather), all switched off under a roof
    /// (houses, shops, the subway, the sidewalk shed), everyone's breath
    /// steaming in the cold every couple of seconds while they're outside, and footprints wherever anyone walks through
    /// deep snow (yards, the park, the garden, the site) that the falling snow fills back in after a minute or so. The
    /// shovelled sidewalks, the ploughed streets and the subway leave none. On the host the same "who is in deep snow"
    /// feeds the AI Diddy's trail reading (HunterBotController), so tracks give guests away to him as they would to a player.
    /// </summary>
    [DefaultExecutionOrder(210)]
    public sealed partial class SnowfallPresenter : MonoBehaviour
    {
        public float boxSize = 46f;
        public Vector3 wind = new Vector3(.9f, 0f, .35f);

        private ParticleSystem _snow, _breath;
        private bool _covered;
        private float _nextCheck, _nextBreath;
        private static Texture2D _dot;
        private readonly RaycastHit[] _hits = new RaycastHit[4];

        // Footprints: a ring of the most recent prints, drawn instanced; each fills in over its last stretch.
        public const float PrintSeconds = 70f, FillSeconds = 15f;
        private const int MaxPrints = 700;
        private readonly Vector3[] _printAt = new Vector3[MaxPrints];
        private readonly float[] _printYaw = new float[MaxPrints], _printTime = new float[MaxPrints];
        private readonly bool[] _printLeft = new bool[MaxPrints];
        private int _printNext, _printCount;
        private readonly Matrix4x4[] _matrices = new Matrix4x4[MaxPrints];
        private Mesh _quad; private Material _printMat;
        private readonly Dictionary<NetworkPlayerCharacter, (Vector3 last, bool left)> _walkers = new Dictionary<NetworkPlayerCharacter, (Vector3, bool)>();
        private static readonly HashSet<NetworkPlayerCharacter> _inDeepSnow = new HashSet<NetworkPlayerCharacter>();
        private float _nextGround;
        /// <summary>Is this character walking through deep snow right now (leaving tracks)? Kept on every peer.</summary>
        public static bool LeavesTracks(NetworkPlayerCharacter c) => c != null && _inDeepSnow.Contains(c);
        /// <summary>Test hook: prints laid since the scene started.</summary>
        public static int PrintsLaid;

        private void Awake()
        {
            BuildWeather();

            _breath = Build("Breath", 200, true);
            var bm = _breath.main;
            bm.startLifetime = new ParticleSystem.MinMaxCurve(1.1f, 1.6f); bm.startSpeed = 0f; bm.startSize = new ParticleSystem.MinMaxCurve(.12f, .2f);
            bm.startColor = new Color(.9f, .92f, .95f, .28f);
            var bsol = _breath.sizeOverLifetime; bsol.enabled = true; bsol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, .5f, 1f, 2.4f));
            var bcol = _breath.colorOverLifetime; bcol.enabled = true;
            var grad = new Gradient(); grad.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) }, new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(.6f, .15f), new GradientAlphaKey(0f, 1f) });
            bcol.color = grad;
            var bem = _breath.emission; bem.rateOverTime = 0f;
            BuildPrints();
        }

        private void OnDestroy() { _inDeepSnow.Clear(); _deepSnow.Clear(); }

        private void BuildPrints()
        {
            _quad = new Mesh { name = "Footprint quad" };
            _quad.SetVertices(new[] { new Vector3(-.5f, 0f, -.5f), new Vector3(.5f, 0f, -.5f), new Vector3(.5f, 0f, .5f), new Vector3(-.5f, 0f, .5f) });
            _quad.SetUVs(0, new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) });
            _quad.SetNormals(new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up });
            _quad.SetTriangles(new[] { 0, 2, 1, 0, 3, 2 }, 0);
            _quad.RecalculateBounds();
            // A boot sole (ball and heel) pressed into the snow, darker where it went deepest.
            var tex = new Texture2D(32, 64, TextureFormat.RGBA32, false) { name = "Footprint", wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < 64; y++) for (int x = 0; x < 32; x++)
            {
                float u = (x - 15.5f) / 15.5f, v = (y - 31.5f) / 31.5f;
                float ball = new Vector2(u / .95f, (v - .32f) / .62f).magnitude, heel = new Vector2(u / .8f, (v + .58f) / .38f).magnitude;
                float arch = Mathf.Abs(v + .1f) < .22f && Mathf.Abs(u) < .55f ? 1f - Mathf.Abs(u) / .55f : 0f;
                float a = Mathf.Max(Mathf.Clamp01((1f - ball) * 3f), Mathf.Clamp01((1f - heel) * 3f), arch * .6f);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
            tex.Apply();
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            _printMat = new Material(shader) { name = "Footprints (runtime)", enableInstancing = true };
            _printMat.SetTexture("_BaseMap", tex); _printMat.SetColor("_BaseColor", new Color(.2f, .24f, .34f, .72f));
            _printMat.SetFloat("_Surface", 1f); _printMat.SetFloat("_Blend", 0f);
            _printMat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha); _printMat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            _printMat.SetFloat("_ZWrite", 0f); _printMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); _printMat.renderQueue = 2990;
        }

        // Deep snow is ground drawn in one of the snow materials (the shovelled and ploughed surfaces aren't). Each collider
        // is looked up once: reading a material's name makes a new string every time, and the tracks and glints ask often.
        private static readonly Dictionary<Collider, bool> _deepSnow = new Dictionary<Collider, bool>();
        private static bool DeepSnow(RaycastHit hit)
        {
            if (_deepSnow.TryGetValue(hit.collider, out bool deep)) return deep;
            string name = hit.collider.TryGetComponent<Renderer>(out var r) && r.sharedMaterial != null ? r.sharedMaterial.name : "";
            deep = name.StartsWith("WP_Snow", System.StringComparison.Ordinal) || name.StartsWith("WP_GardenSnow", System.StringComparison.Ordinal);
            _deepSnow[hit.collider] = deep;
            return deep;
        }

        private void Tracks()
        {
            float now = Time.time;
            bool check = now >= _nextGround;
            if (check) _nextGround = now + .15f;
            foreach (var c in NetworkPlayerCharacter.MechanicsActors)
            {
                if (c == null || !c.IsSpawned) continue;
                var at = c.transform.position;
                if (check)
                {
                    bool deep = c.IsAlive.Value && !c.IsHidden.Value && !c.IsRidingTrain &&
                        Physics.Raycast(at + Vector3.up * .4f, Vector3.down, out var hit, 1f, ~0, QueryTriggerInteraction.Ignore) && DeepSnow(hit);
                    if (deep) _inDeepSnow.Add(c); else _inDeepSnow.Remove(c);
                }
                if (!_inDeepSnow.Contains(c)) { _walkers.Remove(c); continue; }
                if (!_walkers.TryGetValue(c, out var w)) { _walkers[c] = (at, false); continue; }
                var step = at - w.last; step.y = 0f;
                float stride = c.IsSprinting.Value ? .95f : .7f;
                if (step.sqrMagnitude < stride * stride) continue;
                var heading = step.normalized;
                var side = Vector3.Cross(Vector3.up, heading) * (w.left ? -.11f : .11f);
                if (Physics.Raycast(at + side + Vector3.up * .4f, Vector3.down, out var ground, 1f, ~0, QueryTriggerInteraction.Ignore))
                {
                    int i = _printNext; _printNext = (_printNext + 1) % MaxPrints; _printCount = Mathf.Min(_printCount + 1, MaxPrints);
                    _printAt[i] = ground.point + Vector3.up * .012f; _printYaw[i] = Mathf.Atan2(heading.x, heading.z) * Mathf.Rad2Deg; _printTime[i] = now; _printLeft[i] = w.left;
                    PrintsLaid++;
                }
                _walkers[c] = (at, !w.left);
            }
        }

        private void DrawPrints()
        {
            if (_printMat == null || _printCount == 0) return;
            float now = Time.time; int n = 0;
            for (int k = 0; k < _printCount; k++)
            {
                float age = now - _printTime[k];
                if (age < 0f || age > PrintSeconds) continue;
                float fill = Mathf.Clamp01((PrintSeconds - age) / FillSeconds);
                var scale = new Vector3((_printLeft[k] ? -1f : 1f) * .13f * fill, 1f, .3f * Mathf.Lerp(.6f, 1f, fill));
                _matrices[n++] = Matrix4x4.TRS(_printAt[k], Quaternion.Euler(0f, _printYaw[k], 0f), scale);
            }
            if (n == 0) return;
            var rp = new RenderParams(_printMat) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off, receiveShadows = false };
            Graphics.RenderMeshInstanced(rp, _quad, 0, _matrices, n);
        }

        private ParticleSystem Build(string name, int max, bool soft)
        {
            var go = new GameObject(name); go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main; main.loop = true; main.maxParticles = max; main.simulationSpace = ParticleSystemSimulationSpace.World; main.playOnAwake = true;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Billboard; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            var mat = new Material(shader) { name = name + " (runtime)" };
            mat.SetTexture("_BaseMap", Dot()); mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_Surface", 1f); mat.SetFloat("_Blend", 0f);
            mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha); mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f); mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); mat.renderQueue = 3000;
            r.sharedMaterial = mat;
            ps.Play();
            return ps;
        }

        private static Texture2D Dot()
        {
            if (_dot != null) return _dot;
            _dot = new Texture2D(32, 32, TextureFormat.RGBA32, false) { name = "Snow dot", wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < 32; y++) for (int x = 0; x < 32; x++)
            {
                float d = new Vector2(x - 15.5f, y - 15.5f).magnitude / 15.5f;
                float a = Mathf.Clamp01(1f - d); a = a * a * (3f - 2f * a);
                _dot.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
            _dot.Apply();
            return _dot;
        }

        private void LateUpdate()
        {
            Tracks();
            DrawPrints();
            var cam = Camera.main;
            if (cam == null || _snow == null) return;
            var p = cam.transform.position;
            if (Time.unscaledTime >= _nextCheck)
            {
                _nextCheck = Time.unscaledTime + .2f;
                bool covered = Physics.RaycastNonAlloc(p + Vector3.up * .2f, Vector3.up, _hits, 30f, ~0, QueryTriggerInteraction.Ignore) > 0;
                if (covered != _covered) { _covered = covered; Cover(covered); }
            }
            Weather(cam);
            if (Time.unscaledTime >= _nextBreath) { _nextBreath = Time.unscaledTime + .45f; Breathe(p); }
        }

        // Each character within sight steams out a puff every couple of seconds (staggered by who they are), out of doors.
        private void Breathe(Vector3 camera)
        {
            foreach (var c in NetworkPlayerCharacter.MechanicsActors)
            {
                if (c == null || !c.IsSpawned || !c.IsAlive.Value || c.IsHidden.Value) continue;
                var at = c.transform.position;
                if ((at - camera).sqrMagnitude > 28f * 28f || at.y < WhitePartyLayout.PlatformY + 4f && WhitePartyLayout.InSubway(at)) continue;
                int phase = (int)(c.NetworkObjectId % 5);
                if (((int)(Time.unscaledTime / .45f) + phase) % 5 != 0) continue;
                if (Physics.Raycast(at + Vector3.up * 1.9f, Vector3.up, 25f, ~0, QueryTriggerInteraction.Ignore)) continue;
                float head = c.IsCrouching.Value ? 1.05f : 1.6f;
                var mouth = at + Vector3.up * head + c.transform.forward * .2f;
                var p = new ParticleSystem.EmitParams { position = mouth, velocity = c.transform.forward * .45f + Vector3.up * .12f, applyShapeToPosition = false };
                _breath.Emit(p, 3);
            }
        }
    }
}
