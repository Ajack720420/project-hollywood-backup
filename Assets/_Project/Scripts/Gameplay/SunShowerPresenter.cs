using System.Collections.Generic;
using ProjectHollywood.Audio;
using ProjectHollywood.Config;
using ProjectHollywood.Player;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Freakwood Hills' sun shower, local to each screen and timed off the shared clock (SunShowerRules): rain falling round the
    /// camera, rings where it lands, far rain on two faint rings out past the walls (so it shows through windows from indoors), the
    /// sun easing as the rain comes on, a rainbow as it goes off, lightning on the horizon with its thunder after it, the rain's
    /// hiss muffled indoors. Cheap on purpose: one draw for the near rain, one for the splashes, one for the far rain, one for a
    /// bolt only while it is lit. A flash changes no ambient and no post-processing (both of those hitch), only the sky through
    /// a global, and a shadowless fill light that exists for half a second.
    /// </summary>
    [DefaultExecutionOrder(215)]
    public sealed class SunShowerPresenter : MonoBehaviour
    {
        /// <summary>Set by the builder, so the scene carries the shaders into a build.</summary>
        public Material farRainMaterial, boltMaterial;

        /// <summary>A sun shower is on this map (the ambience turns the birds down for it).</summary>
        public static bool Active { get; private set; }

        private static readonly int RainId = Shader.PropertyToID(SunShowerRules.RainGlobal), FlashId = Shader.PropertyToID(SunShowerRules.FlashGlobal),
            StrikeId = Shader.PropertyToID(SunShowerRules.StrikeGlobal), BowId = Shader.PropertyToID(SunShowerRules.BowGlobal), LevelId = Shader.PropertyToID("_Level");

        private const float FallHeight = 12f, FallBelow = 2.5f, FarHeight = 70f;
        private static readonly Vector3 Wind = new Vector3(1.1f, 0f, .5f);

        private readonly RaycastHit[] _hits = new RaycastHit[1];
        private ParticleSystem _rain, _rings, _flicks;
        private bool _desktop, _covered;
        private float _nextCheck, _splashCarry, _shower = -1f, _emission;
        private GameObject _far;
        private Light _sun, _fill;
        private Color _sunColor;
        private AudioSource _hiss, _thunder;
        private AudioLowPassFilter _hissMuffle;
        private readonly AudioClip[] _thunderClips = new AudioClip[3];

        private Mesh[] _bolts;
        private MeshFilter _boltFilter;
        private MeshRenderer _boltRenderer;
        private Material _boltLit;
        private int _nextStrike = int.MinValue, _strikeKind;
        private float _flashAt = -10f, _thunderAt = -1f, _flashStrength;
        private Vector3 _strikeDirection = Vector3.up;

        /// <summary>Drops in the air right now (tests).</summary>
        public int DropsAlive => _rain != null ? _rain.particleCount : 0;
        /// <summary>Strikes so far this scene (tests).</summary>
        public int Strikes { get; private set; }

        private void Awake()
        {
            Active = true;
            _desktop = RuntimePlayerSettings.DesktopDisplay;
            BuildRain();
            BuildFarRain();
            BuildBolts();
            BuildSound();
            var fill = new GameObject("Lightning fill"); fill.transform.SetParent(transform, false);
            _fill = fill.AddComponent<Light>();
            _fill.type = LightType.Directional; _fill.shadows = LightShadows.None; _fill.color = new Color(.84f, .9f, 1f); _fill.enabled = false;
        }

        private void OnDestroy()
        {
            Active = false;
            if (_sun != null) _sun.color = _sunColor;
            Shader.SetGlobalFloat(RainId, 0f); Shader.SetGlobalFloat(FlashId, 0f); Shader.SetGlobalFloat(BowId, 0f);
        }

        private static double Clock()
        {
            var network = NetworkManager.Singleton;
            return network != null && network.IsListening ? network.ServerTime.Time : Time.timeAsDouble;
        }

        private void LateUpdate()
        {
            var camera = Camera.main;
            if (camera == null) return;
            if (_sun == null && RenderSettings.sun != null) { _sun = RenderSettings.sun; _sunColor = _sun.color; }
            double now = Clock();
            var view = camera.transform.position;
            var ahead = camera.transform.forward; ahead.y = 0f; ahead = ahead.sqrMagnitude > .01f ? ahead.normalized : Vector3.forward;
            float shower = SunShowerRules.Shower(now);
            var night = NightLightingDirector.Instance;
            float inside = night != null ? night.IndoorWeight : 0f;

            if (Time.unscaledTime >= _nextCheck)
            {
                _nextCheck = Time.unscaledTime + .2f;
                SetCovered(Covered(view, ahead));
            }
            SetRate(shower);
            _rain.transform.position = view + ahead * (SunShowerRules.FallWidth(_desktop) * .2f) + Vector3.up * (FallHeight * .5f - FallBelow) - Wind * .6f;
            if (!_covered) Splashes(view, ahead, shower);
            if (_far != null) _far.transform.position = new Vector3(view.x, view.y - FarHeight * .25f, view.z);

            // The sun eases by colour, not intensity: the blackout owns the sun's intensity while it runs.
            if (_sun != null) _sun.color = _sunColor * SunShowerRules.SunLevel(shower);
            Shader.SetGlobalFloat(RainId, shower * Mathf.Lerp(1f, .6f, inside));
            Shader.SetGlobalFloat(BowId, SunShowerRules.BowLevel(shower));

            Lightning(now, view, ahead);
            Sound(shower, inside);
        }

        // ---------------------------------------------------------------- the rain

        private void BuildRain()
        {
            int drops = SunShowerRules.Drops(_desktop);
            float width = SunShowerRules.FallWidth(_desktop);
            _rain = Particles("Rain", drops, Streak(), ParticleSystemRenderMode.Stretch);
            var main = _rain.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(.72f, .95f); main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(SunShowerRules.DropWidthMin(_desktop), SunShowerRules.DropWidthMax(_desktop)); main.startColor = new Color(.86f, .91f, 1f, .6f);
            var shape = _rain.shape; shape.enabled = true; shape.shapeType = ParticleSystemShapeType.Box; shape.scale = new Vector3(width, FallHeight, width);
            var velocity = _rain.velocityOverLifetime; velocity.enabled = true; velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = new ParticleSystem.MinMaxCurve(Wind.x * .8f, Wind.x * 1.2f);
            velocity.y = new ParticleSystem.MinMaxCurve(-13.5f, -10.5f);
            velocity.z = new ParticleSystem.MinMaxCurve(Wind.z * .8f, Wind.z * 1.2f);
            // Faded in over the first moment, so a drop doesn't pop in halfway down the box.
            Fade(_rain, 0f, .08f, .9f);
            var renderer = _rain.GetComponent<ParticleSystemRenderer>();
            renderer.velocityScale = SunShowerRules.DropLength(_desktop); renderer.lengthScale = 1f; renderer.cameraVelocityScale = 0f;

            _rings = Particles("Rain rings", Mathf.RoundToInt(SunShowerRules.SplashesPerSecond(_desktop) * .4f) + 4, Ring(), ParticleSystemRenderMode.HorizontalBillboard);
            var rm = _rings.main;
            rm.startLifetime = new ParticleSystem.MinMaxCurve(.2f, .32f); rm.startSpeed = 0f;
            rm.startSize = new ParticleSystem.MinMaxCurve(SunShowerRules.RingSizeMin(_desktop), SunShowerRules.RingSizeMax(_desktop)); rm.startColor = new Color(.88f, .92f, 1f, .6f);
            var re = _rings.emission; re.rateOverTime = 0f;
            var rs = _rings.sizeOverLifetime; rs.enabled = true; rs.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, .35f, 1f, 1.5f));
            Fade(_rings, 1f, 0f, .25f);

            if (!SunShowerRules.SplashFlicks(_desktop)) return;
            _flicks = Particles("Rain flicks", 120, Streak(), ParticleSystemRenderMode.Stretch);
            var fm = _flicks.main;
            fm.startLifetime = new ParticleSystem.MinMaxCurve(.1f, .2f); fm.startSpeed = 0f; fm.gravityModifier = .9f;
            fm.startSize = new ParticleSystem.MinMaxCurve(.012f, .022f); fm.startColor = new Color(.9f, .94f, 1f, .7f);
            var fe = _flicks.emission; fe.rateOverTime = 0f;
            var fr = _flicks.GetComponent<ParticleSystemRenderer>();
            fr.velocityScale = .07f; fr.lengthScale = 1f;
        }

        private ParticleSystem Particles(string name, int max, Texture texture, ParticleSystemRenderMode mode)
        {
            var go = new GameObject(name); go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main; main.loop = true; main.maxParticles = max; main.simulationSpace = ParticleSystemSimulationSpace.World; main.playOnAwake = true;
            var shape = ps.shape; shape.enabled = false;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = mode; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            var mat = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit")) { name = name + " (runtime)" };
            mat.SetTexture("_BaseMap", texture); mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_Surface", 1f); mat.SetFloat("_Blend", 0f);
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f); mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); mat.renderQueue = 3000;
            r.sharedMaterial = mat;
            ps.Play();
            return ps;
        }

        private static void Fade(ParticleSystem ps, float start, float fullBy, float holdTo)
        {
            var col = ps.colorOverLifetime; col.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(start, 0f), new GradientAlphaKey(1f, Mathf.Max(fullBy, .001f)), new GradientAlphaKey(1f, holdTo), new GradientAlphaKey(0f, 1f) });
            col.color = gradient;
        }

        // Under a roof that reaches well past the camera in every direction (a room, the party tent), not just an awning the
        // camera happens to pass beneath, which would flick the rain off and on as a player walks along the shops.
        private bool Covered(Vector3 view, Vector3 ahead)
        {
            var side = new Vector3(ahead.z, 0f, -ahead.x);
            int roofs = 0;
            if (Roof(view)) roofs++;
            if (Roof(view + ahead * 2.5f)) roofs++;
            if (Roof(view - ahead * 2.5f)) roofs++;
            if (Roof(view + side * 2.5f)) roofs++;
            if (Roof(view - side * 2.5f)) roofs++;
            return roofs >= 4;
        }

        private bool Roof(Vector3 from) =>
            Physics.RaycastNonAlloc(from + Vector3.up * .2f, Vector3.up, _hits, 40f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) > 0;

        private void SetCovered(bool covered)
        {
            if (covered == _covered) return;
            _covered = covered;
            var emission = _rain.emission; emission.enabled = !covered;
            if (covered) { _rain.Clear(); _rings.Clear(); if (_flicks != null) _flicks.Clear(); }
            else { _rain.Simulate(.9f, true, false, false); _rain.Play(); }
        }

        private void SetRate(float shower)
        {
            if (Mathf.Abs(shower - _shower) < .02f) return;
            _shower = shower;
            _emission = SunShowerRules.Drops(_desktop) / .84f * shower;
            var emission = _rain.emission; emission.rateOverTime = _emission;
        }

        // Rings on whatever the rain lands on just ahead of the camera: a ray down per splash, a few dozen rays a second at most.
        private void Splashes(Vector3 view, Vector3 ahead, float shower)
        {
            _splashCarry += SunShowerRules.SplashesPerSecond(_desktop) * shower * Time.deltaTime;
            while (_splashCarry >= 1f)
            {
                _splashCarry -= 1f;
                var probe = view + Quaternion.Euler(0f, Random.Range(-75f, 75f), 0f) * ahead * Random.Range(1f, 12f) + Vector3.up * 8f;
                if (!Physics.Raycast(probe, Vector3.down, out var hit, 16f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || hit.normal.y < .8f) continue;
                var at = hit.point + Vector3.up * .05f;
                _rings.Emit(new ParticleSystem.EmitParams { position = at, velocity = Vector3.zero, applyShapeToPosition = false }, 1);
                if (_flicks == null) continue;
                for (int i = 0; i < 2; i++)
                    _flicks.Emit(new ParticleSystem.EmitParams { position = at, velocity = new Vector3(Random.Range(-.5f, .5f), Random.Range(.9f, 1.6f), Random.Range(-.5f, .5f)), applyShapeToPosition = false }, 1);
            }
        }

        private static Texture2D _streak, _ring;

        // One long soft drop.
        private static Texture2D Streak()
        {
            if (_streak != null) return _streak;
            const int w = 8, h = 64;
            _streak = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = "Rain streak", wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float across = 1f - Mathf.Abs(x / (w - 1f) * 2f - 1f), along = y / (h - 1f);
                    _streak.SetPixel(x, y, new Color(1f, 1f, 1f, across * Mathf.Sin(along * Mathf.PI)));
                }
            _streak.Apply();
            return _streak;
        }

        private static Texture2D Ring()
        {
            if (_ring != null) return _ring;
            const int n = 64;
            _ring = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "Rain ring", wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = new Vector2(x - (n - 1) * .5f, y - (n - 1) * .5f).magnitude / (n * .5f);
                    float ring = Mathf.Clamp01(1f - Mathf.Abs(d - .78f) / .14f), inner = Mathf.Clamp01(1f - Mathf.Abs(d - .4f) / .1f) * .35f;
                    _ring.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Max(ring * ring, inner)));
                }
            _ring.Apply();
            return _ring;
        }

        // ---------------------------------------------------------------- the far rain

        // Open rings round the camera, past most walls: seen over the distance out of doors and through a window from a room.
        private void BuildFarRain()
        {
            if (farRainMaterial == null) return;
            var radii = SunShowerRules.FarRings(_desktop) > 1 ? new[] { 28f, 58f } : new[] { 34f };
            var verts = new List<Vector3>(); var uv = new List<Vector2>(); var colours = new List<Color>(); var tris = new List<int>();
            foreach (float radius in radii)
                for (int i = 0, first = verts.Count; i <= 24; i++)
                {
                    float a = i / 24f * Mathf.PI * 2f;
                    var d = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                    float u = i / 24f * radius * .28f;
                    for (int k = 0; k <= 2; k++)
                    {
                        float height = k * .5f * FarHeight;
                        verts.Add(d * radius + Vector3.up * height);
                        uv.Add(new Vector2(u, height * .055f + radius));
                        colours.Add(new Color(1f, 1f, 1f, k == 2 ? 0f : 1f));
                    }
                    if (i == 24) continue;
                    int at = first + i * 3;
                    for (int k = 0; k < 2; k++) tris.AddRange(new[] { at + k, at + k + 1, at + k + 3, at + k + 1, at + k + 4, at + k + 3 });
                }
            var mesh = new Mesh { name = "Far rain (runtime)" };
            mesh.SetVertices(verts); mesh.SetUVs(0, uv); mesh.SetColors(colours); mesh.SetTriangles(tris, 0);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 2000f);
            _far = new GameObject("Far rain"); _far.transform.SetParent(transform, false);
            _far.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = _far.AddComponent<MeshRenderer>();
            var material = new Material(farRainMaterial);
            var tint = material.GetColor("_Tint"); tint.a *= SunShowerRules.FarRainStrength(_desktop); material.SetColor("_Tint", tint);
            r.sharedMaterial = material; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off; r.allowOcclusionWhenDynamic = false;
        }

        // ---------------------------------------------------------------- lightning

        private void BuildBolts()
        {
            if (boltMaterial == null) return;
            _bolts = new Mesh[4];
            for (int i = 0; i < _bolts.Length; i++) _bolts[i] = BoltMesh(4100 + i * 37);
            var go = new GameObject("Lightning bolt"); go.transform.SetParent(transform, false);
            _boltFilter = go.AddComponent<MeshFilter>();
            _boltRenderer = go.AddComponent<MeshRenderer>();
            _boltLit = new Material(boltMaterial);
            _boltRenderer.sharedMaterial = _boltLit; _boltRenderer.shadowCastingMode = ShadowCastingMode.Off; _boltRenderer.receiveShadows = false;
            _boltRenderer.lightProbeUsage = LightProbeUsage.Off; _boltRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off; _boltRenderer.allowOcclusionWhenDynamic = false;
            _boltRenderer.enabled = false;
        }

        // A jagged ribbon from the cloud base to the ground with a few forks, flat in its own plane (it is turned to face the camera).
        private static Mesh BoltMesh(int seed)
        {
            var random = new System.Random(seed);
            var verts = new List<Vector3>(); var uv = new List<Vector2>(); var tris = new List<int>();
            void Ribbon(Vector2 start, float width, float length, float lean, int steps)
            {
                var p = start;
                int first = verts.Count;
                for (int i = 0; i <= steps; i++)
                {
                    float t = i / (float)steps, half = width * .5f * (1f - t * .55f);
                    verts.Add(new Vector3(p.x - half, p.y, 0f)); verts.Add(new Vector3(p.x + half, p.y, 0f));
                    uv.Add(new Vector2(0f, t)); uv.Add(new Vector2(1f, t));
                    if (i < steps) { int a = first + i * 2; tris.AddRange(new[] { a, a + 2, a + 1, a + 1, a + 2, a + 3 }); }
                    float jag = ((float)random.NextDouble() * 2f - 1f) * length / steps * 1.1f + lean * length / steps;
                    p += new Vector2(jag, -length / steps * (.7f + (float)random.NextDouble() * .6f));
                }
            }
            Ribbon(new Vector2(0f, 175f), 2.4f, 178f, 0f, 16);
            for (int k = 0; k < 3; k++)
                Ribbon(new Vector2(((float)random.NextDouble() - .5f) * 16f, 150f - k * 42f), 1.1f, 34f + (float)random.NextDouble() * 22f, (k % 2 == 0 ? -1f : 1f) * .8f, 6);
            var mesh = new Mesh { name = "Lightning bolt (runtime)" };
            mesh.SetVertices(verts); mesh.SetUVs(0, uv); mesh.SetTriangles(tris, 0);
            mesh.bounds = new Bounds(new Vector3(0f, 90f, 0f), new Vector3(200f, 200f, 10f));
            return mesh;
        }

        private void Lightning(double now, Vector3 view, Vector3 ahead)
        {
            if (_nextStrike == int.MinValue) _nextStrike = SunShowerRules.NextStrike(now);
            if (now >= SunShowerRules.StrikeTime(_nextStrike))
            {
                Strike(_nextStrike, view, ahead);
                _nextStrike = SunShowerRules.NextStrike(now);
            }
            if (_thunderAt >= 0f && Time.unscaledTime >= _thunderAt) Thunder();

            float seconds = Time.unscaledTime - _flashAt;
            float flash = SunShowerRules.Flash(seconds) * _flashStrength;
            Shader.SetGlobalFloat(FlashId, flash);
            if (flash > .001f) Shader.SetGlobalVector(StrikeId, _strikeDirection);
            bool lit = flash > .02f;
            if (_fill != null)
            {
                if (_fill.enabled != lit) _fill.enabled = lit;
                if (lit) _fill.intensity = flash * .75f;
            }
            if (_boltRenderer != null)
            {
                if (_boltRenderer.enabled != lit) _boltRenderer.enabled = lit;
                if (lit) _boltLit.SetFloat(LevelId, flash);
            }
        }

        private void Strike(int index, Vector3 view, Vector3 ahead)
        {
            Strikes++;
            _strikeKind = SunShowerRules.StrikeKind(index);
            _flashStrength = SunShowerRules.FlashStrength(_strikeKind);
            _flashAt = Time.unscaledTime;
            _thunderAt = Time.unscaledTime + SunShowerRules.ThunderDelay(_strikeKind);
            var direction = Quaternion.Euler(0f, SunShowerRules.StrikeYaw(index), 0f) * ahead;
            var foot = new Vector3(view.x, 0f, view.z) + direction * SunShowerRules.BoltDistance(_strikeKind);
            _strikeDirection = (foot + Vector3.up * 90f - view).normalized;
            if (_fill != null) _fill.transform.rotation = Quaternion.LookRotation(-_strikeDirection);
            if (_boltRenderer != null)
            {
                _boltFilter.sharedMesh = _bolts[Mathf.Abs(index) % _bolts.Length];
                _boltRenderer.transform.SetPositionAndRotation(foot, Quaternion.LookRotation(-direction));
            }
        }

        private void Thunder()
        {
            _thunderAt = -1f;
            var clip = _thunderClips[_strikeKind];
            if (clip != null && _thunder != null) _thunder.PlayOneShot(clip, Master() * (_strikeKind == SunShowerRules.Near ? 1f : _strikeKind == SunShowerRules.Middle ? .8f : .6f));
            if (_strikeKind == SunShowerRules.Near && NetworkPlayerCharacter.LocalPlayer != null) NetworkPlayerCharacter.LocalPlayer.Jolt(.16f);
        }

        // ---------------------------------------------------------------- sound

        private void BuildSound()
        {
            var bed = Resources.Load<AudioClip>("Audio/Ambience/RainBed");
            for (int i = 0; i < _thunderClips.Length; i++) _thunderClips[i] = Resources.Load<AudioClip>("Audio/Ambience/Thunder" + i);
            _hiss = gameObject.AddComponent<AudioSource>();
            _hiss.clip = bed; _hiss.loop = true; _hiss.spatialBlend = 0f; _hiss.playOnAwake = false; _hiss.volume = 0f; _hiss.priority = 60;
            _hissMuffle = gameObject.AddComponent<AudioLowPassFilter>();
            var thunder = new GameObject("Thunder"); thunder.transform.SetParent(transform, false);
            _thunder = thunder.AddComponent<AudioSource>();
            _thunder.spatialBlend = 0f; _thunder.playOnAwake = false; _thunder.priority = 40;
        }

        private static float Master() => AudioManager.Instance != null ? Mathf.Clamp01(AudioManager.Instance.masterVolume) : 1f;

        private void Sound(float shower, float inside)
        {
            if (_hiss == null || _hiss.clip == null) return;
            if (!_hiss.isPlaying) _hiss.Play();
            _hiss.volume = Master() * Mathf.Lerp(.16f, .34f, shower) * Mathf.Lerp(1f, .4f, inside);
            _hissMuffle.cutoffFrequency = Mathf.Lerp(16000f, 1400f, inside);
        }
    }
}
