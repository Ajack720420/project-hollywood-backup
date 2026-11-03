using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// The hangout's bullet effect, built to cost almost nothing: a small pool of line renderers for the tracers, one shared
    /// particle system for impact sparks and one for muzzle flashes (every shot just emits into them), and on desktop one
    /// shared light that jumps to the latest muzzle. A full-auto SMG makes about thirteen shots a second, and a shotgun
    /// seven pellets at once; an effect object per shot (lines, three particle systems and a light each) was far too much
    /// for a phone. Presentation only: it reads nothing and decides nothing.
    /// </summary>
    public static class BulletTracers
    {
        public const float Seconds = .12f, TracerWidth = .016f;
        private const int DesktopPool = 16, PhonePool = 8;

        private sealed class Tracer { public LineRenderer line; public float age = 99f; }

        private static Tracer[] _pool;
        private static int _next;
        private static ParticleSystem _sparks, _flash;
        private static Light _light;
        private static float _lightAt = -10f;
        private static Driver _driver;
        private static Material _sparkMaterial, _flashMaterial;

        /// <summary>A phone or tablet: a smaller pool, no light, fewer sparks.</summary>
        public static bool Lite => Application.isMobilePlatform;
        public static int PoolSize => Lite ? PhonePool : DesktopPool;

        /// <summary>Tracers still fading, for tests.</summary>
        public static int Live
        {
            get
            {
                if (_pool == null) return 0;
                int n = 0;
                foreach (var t in _pool) if (t != null && t.age < Seconds) n++;
                return n;
            }
        }

        /// <param name="surface">The bullet stopped on something (it didn't fly out to its range): sparks there.</param>
        /// <param name="muzzleFlash">The first pellet of a shot flashes at the muzzle; the rest of a shotgun blast don't.</param>
        public static void Fire(Vector3 start, Vector3 end, bool surface, bool muzzleFlash)
        {
            if (!Application.isPlaying || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || !GameplayPhysics.IsFinite(start) || !GameplayPhysics.IsFinite(end)) return;
            Ensure();
            var tracer = _pool[_next];
            _next = (_next + 1) % _pool.Length;   // the oldest is reused: there is never more than the pool
            tracer.age = 0f;
            tracer.line.SetPosition(0, start); tracer.line.SetPosition(1, end);
            tracer.line.enabled = true;
            Vector3 direction = end - start;
            direction = direction.sqrMagnitude > .0001f ? direction.normalized : Vector3.forward;
            if (surface) Sparks(end, -direction);
            if (muzzleFlash) Flash(start, direction);
        }

        private static void Sparks(Vector3 at, Vector3 normal)
        {
            if (_sparks == null) return;
            int count = Lite ? 2 : 4;
            for (int i = 0; i < count; i++)
            {
                Vector3 velocity = (normal + Random.insideUnitSphere * .9f).normalized * Random.Range(2.5f, 6f);
                _sparks.Emit(new ParticleSystem.EmitParams
                {
                    position = at, velocity = velocity, startLifetime = Random.Range(.18f, .34f), startSize = Random.Range(.03f, .06f),
                    startColor = Color.Lerp(new Color(1f, .93f, .62f), new Color(1f, .6f, .2f), Random.value),
                }, 1);
            }
        }

        private static void Flash(Vector3 at, Vector3 forward)
        {
            if (_flash != null)
                _flash.Emit(new ParticleSystem.EmitParams
                {
                    position = at + forward * .05f, velocity = Vector3.zero, startLifetime = .05f, startSize = Random.Range(.28f, .42f),
                    startColor = new Color(1f, .85f, .55f, .9f), rotation = Random.Range(0f, 360f),
                }, 1);
            if (_light != null) { _light.transform.position = at + forward * .1f; _lightAt = Time.time; }
        }

        // ---------------------------------------------------------------- the shared pieces, built once
        private static void Ensure()
        {
            if (_driver != null && _pool != null && _pool.Length == PoolSize) return;
            Teardown();
            var root = new GameObject("Bullet tracers");
            Object.DontDestroyOnLoad(root);
            _driver = root.AddComponent<Driver>();
            _pool = new Tracer[PoolSize];
            var beam = WeaponFx.FxMaterial("Beam");
            for (int i = 0; i < _pool.Length; i++)
            {
                var go = new GameObject("Tracer " + i) { layer = 2 };
                go.transform.SetParent(root.transform, false);
                var line = go.AddComponent<LineRenderer>();
                line.useWorldSpace = true; line.positionCount = 2; line.widthMultiplier = TracerWidth; line.numCapVertices = 2;
                line.sharedMaterial = beam; line.shadowCastingMode = ShadowCastingMode.Off; line.receiveShadows = false; line.enabled = false;
                _pool[i] = new Tracer { line = line };
            }
            _sparkMaterial = Resources.Load<Material>("Vfx/Vfx_Spark") ?? WeaponFx.FxMaterial("Droplet");
            _flashMaterial = Resources.Load<Material>("Vfx/Vfx_FlashHot");
            _sparks = NewSystem(root.transform, "Bullet sparks", _sparkMaterial, true);
            _flash = _flashMaterial != null ? NewSystem(root.transform, "Muzzle flashes", _flashMaterial, false) : null;
            if (!Lite)
            {
                var lightGo = new GameObject("Muzzle flash light") { layer = 2 };
                lightGo.transform.SetParent(root.transform, false);
                _light = lightGo.AddComponent<Light>();
                _light.type = LightType.Point; _light.range = 3f; _light.intensity = 0f; _light.color = new Color(1f, .82f, .5f); _light.shadows = LightShadows.None;
            }
        }

        private static ParticleSystem NewSystem(Transform parent, string name, Material material, bool stretch)
        {
            var go = new GameObject(name) { layer = 2 };
            go.transform.SetParent(parent, false);
            var system = go.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = system.main;
            main.playOnAwake = false; main.loop = true; main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = Lite ? 40 : 160; main.gravityModifier = stretch ? 1.2f : 0f;
            var emission = system.emission; emission.enabled = false;
            var shape = system.shape; shape.enabled = false;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material; renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
            renderer.maxParticleSize = 1f;
            if (stretch) { renderer.renderMode = ParticleSystemRenderMode.Stretch; renderer.velocityScale = .04f; renderer.lengthScale = 1.6f; }
            var fade = system.colorOverLifetime; fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(.8f, .5f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;
            system.Play();
            return system;
        }

        private static void Teardown()
        {
            if (_driver != null) Object.Destroy(_driver.gameObject);
            _driver = null; _pool = null; _sparks = _flash = null; _light = null; _next = 0;
        }

        // Fades the tracers and the light; the only thing in the effect that runs every frame.
        private sealed class Driver : MonoBehaviour
        {
            private void Update()
            {
                if (_pool == null) return;
                float dt = Time.deltaTime;
                for (int i = 0; i < _pool.Length; i++)
                {
                    var t = _pool[i];
                    if (t == null || t.age >= Seconds) continue;
                    t.age += dt;
                    if (t.age >= Seconds) { t.line.enabled = false; continue; }
                    float alpha = 1f - t.age / Seconds;
                    var colour = new Color(1f, .93f, .68f, alpha);
                    t.line.startColor = colour; colour.a = alpha * .25f; t.line.endColor = colour;
                }
                if (_light != null) _light.intensity = Mathf.Max(0f, 1f - (Time.time - _lightAt) / .07f) * 1.6f;
            }
        }
    }
}
