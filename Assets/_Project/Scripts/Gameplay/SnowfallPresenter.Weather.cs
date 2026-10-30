using System.Collections.Generic;
using ProjectHollywood.Config;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    // The falling snow, in layers that each cost little:
    //  - the fall: fine flakes through a deep box round the camera, from below the knees to well overhead;
    //  - close flakes: fewer, bigger, tumbling, in a small box just in front of the camera (what sells it on screen);
    //  - veils: a few large faint sprites of scattered flakes 20-40 m out, drifting down, so far streets read as snowing;
    //  - drift: wisps blown along the ground with the wind;
    //  - lamplight: under the nearest street lights, warm bright flakes falling through a soft cone of light (unlit
    //    particles can't pick light up themselves, and a snowy night is mostly snow in lamplight);
    //  - glints: now and then a tiny sparkle on the deep snow just ahead of the player.
    // The wind gusts: the flakes' drift swells and eases together. Phones draw less of it (SnowRules): a fall as thick round
    // the player in a smaller box, most of the close flakes, about half the rest, and fewer veils.
    public sealed partial class SnowfallPresenter
    {
        private const float FallHeight = 13f, FallBelow = 2.5f, NearBox = 10f;
        private ParticleSystem _near, _veils, _drift, _lampFlakes, _glints;
        private Material _shaftMat;
        private readonly List<Vector3> _lamps = new List<Vector3>();
        private readonly List<int> _litLamps = new List<int>();
        private float _budget = 1f, _fallWidth, _veilInterval, _nextLampSort, _nextVeil, _nextGround2, _groundY = float.NaN, _lampCarry, _glintCarry;
        private static Texture2D _field, _shaft;

        /// <summary>Snow particles alive in every layer (tests and the review shots).</summary>
        public int ParticlesAlive => (_snow ? _snow.particleCount : 0) + (_near ? _near.particleCount : 0) + (_veils ? _veils.particleCount : 0) +
                                     (_drift ? _drift.particleCount : 0) + (_lampFlakes ? _lampFlakes.particleCount : 0) + (_glints ? _glints.particleCount : 0);
        /// <summary>Street lights the snow is lit under (lamplight shafts).</summary>
        public int LampCount => _lamps.Count;

        private void BuildWeather()
        {
            bool desktop = RuntimePlayerSettings.DesktopDisplay;
            _budget = SnowRules.ParticleShare(desktop);
            _fallWidth = SnowRules.FallWidth(boxSize, desktop);
            _veilInterval = SnowRules.VeilInterval(desktop);

            _snow = Build("Snowflakes", Mathf.RoundToInt(5200 * SnowRules.FallShare(desktop)), false);
            var main = _snow.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(7.5f, 9.5f); main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(.03f, .075f); main.startColor = new Color(.95f, .97f, 1f, .8f);
            var shape = _snow.shape; shape.shapeType = ParticleSystemShapeType.Box; shape.scale = new Vector3(_fallWidth, FallHeight, _fallWidth);
            Fall(_snow, -1.7f, -1f, .55f, .3f);
            var em = _snow.emission; em.rateOverTime = main.maxParticles / 8.5f;

            _near = Build("Close snowflakes", Mathf.RoundToInt(900 * SnowRules.CloseShare(desktop)), false);
            var nm = _near.main;
            nm.startLifetime = new ParticleSystem.MinMaxCurve(3.5f, 4.5f); nm.startSpeed = 0f;
            nm.startSize = new ParticleSystem.MinMaxCurve(.04f, .08f); nm.startColor = new Color(1f, 1f, 1f, .92f);
            nm.startRotation = new ParticleSystem.MinMaxCurve(0f, 6.28f);
            var ns = _near.shape; ns.shapeType = ParticleSystemShapeType.Box; ns.scale = new Vector3(NearBox, 6f, NearBox);
            Fall(_near, -1.3f, -.8f, 1f, .8f);
            var nem = _near.emission; nem.rateOverTime = nm.maxParticles / 4f;

            _veils = Build("Snow veils", 48, false);
            var vm = _veils.main;
            vm.startLifetime = 6f; vm.startSpeed = 0f; vm.startSize = new ParticleSystem.MinMaxCurve(10f, 16f);
            vm.startColor = new Color(.92f, .94f, 1f, 1f); vm.startRotation = new ParticleSystem.MinMaxCurve(-.2f, .2f);
            var vem = _veils.emission; vem.rateOverTime = 0f;
            Fade(_veils, SnowRules.VeilPeak(desktop));
            _veils.GetComponent<ParticleSystemRenderer>().sharedMaterial.SetTexture("_BaseMap", FlakeField());

            _drift = Build("Drifting snow", Mathf.RoundToInt(260 * _budget), false);
            var dm = _drift.main;
            dm.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 2.2f); dm.startSpeed = 0f;
            dm.startSize = new ParticleSystem.MinMaxCurve(.25f, .55f); dm.startColor = new Color(.9f, .93f, 1f, 1f);
            var dem = _drift.emission; dem.rateOverTime = 0f;
            Fade(_drift, .16f);
            var dr = _drift.GetComponent<ParticleSystemRenderer>();
            dr.renderMode = ParticleSystemRenderMode.Stretch; dr.velocityScale = .14f; dr.lengthScale = 1.4f;

            _lampFlakes = Build("Snow in lamplight", Mathf.RoundToInt(600 * _budget), false);
            var lm = _lampFlakes.main;
            lm.startLifetime = new ParticleSystem.MinMaxCurve(1.6f, 2.4f); lm.startSpeed = 0f;
            lm.startSize = new ParticleSystem.MinMaxCurve(.03f, .06f); lm.startColor = Color.white;
            var lem = _lampFlakes.emission; lem.rateOverTime = 0f;
            Fade(_lampFlakes, 1f);
            // Brighter than white: the flakes in the light bloom a little, warm like the lamps.
            _lampFlakes.GetComponent<ParticleSystemRenderer>().sharedMaterial.SetColor("_BaseColor", new Color(2.3f, 1.9f, 1.4f, 1f));

            _glints = Build("Snow glints", 80, false);
            var gm = _glints.main;
            gm.startLifetime = new ParticleSystem.MinMaxCurve(.25f, .5f); gm.startSpeed = 0f;
            gm.startSize = new ParticleSystem.MinMaxCurve(.012f, .022f); gm.startColor = Color.white;
            var gem = _glints.emission; gem.rateOverTime = 0f;
            Fade(_glints, 1f);
            _glints.GetComponent<ParticleSystemRenderer>().sharedMaterial.SetColor("_BaseColor", new Color(2.2f, 2.3f, 2.6f, 1f));

            FindLamps();
            BuildShafts();
        }

        // Falling: down at a range of speeds, drifting with the wind (set each frame by the gusts), wobbling as they go.
        private void Fall(ParticleSystem ps, float fastest, float slowest, float wobble, float wobbleScale)
        {
            var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
            vel.y = new ParticleSystem.MinMaxCurve(fastest, slowest);
            Gust(ps, 1f);
            var noise = ps.noise; noise.enabled = true; noise.strength = wobble; noise.frequency = wobbleScale; noise.scrollSpeed = .25f;
            noise.quality = ParticleSystemNoiseQuality.Low;
        }

        private void Gust(ParticleSystem ps, float gust)
        {
            var vel = ps.velocityOverLifetime;
            vel.x = new ParticleSystem.MinMaxCurve(wind.x * gust * .6f, wind.x * gust * 1.4f);
            vel.z = new ParticleSystem.MinMaxCurve(wind.z * gust * .4f, wind.z * gust * 1.6f);
        }

        // Fade in and out over each particle's life, up to `peak` alpha.
        private static void Fade(ParticleSystem ps, float peak)
        {
            var col = ps.colorOverLifetime; col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(peak, .2f), new GradientAlphaKey(peak, .7f), new GradientAlphaKey(0f, 1f) });
            col.color = grad;
        }

        private void Cover(bool covered)
        {
            foreach (var ps in new[] { _snow, _near })
            {
                var em = ps.emission; em.enabled = !covered;
                if (covered) ps.Clear(); else { ps.Simulate(ps == _snow ? 4f : 2f, true, false, false); ps.Play(); }
            }
            foreach (var ps in new[] { _veils, _drift, _lampFlakes, _glints }) if (covered) ps.Clear();
        }

        private void Weather(Camera cam)
        {
            var p = cam.transform.position;
            var ahead = cam.transform.forward; ahead.y = 0f; ahead = ahead.sqrMagnitude > .01f ? ahead.normalized : Vector3.forward;
            // The boxes lead the camera so it never looks out at an empty edge, and sit upwind so the flakes blow in.
            _snow.transform.position = p + ahead * (_fallWidth * .2f) + Vector3.up * (FallHeight * .5f - FallBelow) - wind * 2f;
            _near.transform.position = p + ahead * (NearBox * .35f) + Vector3.up * 1.2f - wind * .8f;
            float t = Time.time, gust = Mathf.Clamp(1f + .55f * Mathf.Sin(t * .31f) + .25f * Mathf.Sin(t * .97f + 1.7f), .3f, 1.9f);
            Gust(_snow, gust); Gust(_near, gust);
            if (_covered) return;
            float dt = Time.deltaTime;

            // Veils: one every 0.3 s (phones 0.45 s) on a ring ahead of the camera.
            if (Time.time >= _nextVeil)
            {
                _nextVeil = Time.time + _veilInterval;
                float angle = Random.Range(-80f, 80f), range = Random.Range(20f, 38f);
                var at = p + Quaternion.Euler(0f, angle, 0f) * ahead * range + Vector3.up * Random.Range(-1f, 6f);
                _veils.Emit(new ParticleSystem.EmitParams { position = at, velocity = wind * gust * .8f + Vector3.down * 1.2f, applyShapeToPosition = false }, 1);
            }

            // Drift: along the ground round the player's feet (only where there's open ground under the camera).
            if (Time.time >= _nextGround2)
            {
                _nextGround2 = Time.time + .2f;
                _groundY = Physics.Raycast(p, Vector3.down, out var hit, 8f, ~0, QueryTriggerInteraction.Ignore) ? hit.point.y : float.NaN;
            }
            if (!float.IsNaN(_groundY))
            {
                float rate = 80f * _budget * gust, count = rate * dt + Random.value;
                var flat = new Vector3(wind.x, 0f, wind.z).normalized;
                for (int i = 0; i < (int)count; i++)
                {
                    var at = new Vector3(p.x + Random.Range(-11f, 11f), _groundY + Random.Range(.03f, .5f), p.z + Random.Range(-11f, 11f)) + ahead * 4f;
                    var v = flat * Random.Range(2.5f, 4.5f) * gust + Vector3.up * Random.Range(0f, .3f);
                    _drift.Emit(new ParticleSystem.EmitParams { position = at, velocity = v, applyShapeToPosition = false }, 1);
                }
            }

            // Glints: a few sparkles a second on deep snow in the 9 m ahead (a ray down per sparkle).
            _glintCarry += 35f * _budget * dt;
            while (_glintCarry >= 1f)
            {
                _glintCarry -= 1f;
                var probe = p + Quaternion.Euler(0f, Random.Range(-55f, 55f), 0f) * ahead * Random.Range(1.5f, 9f) + Vector3.up * 2f;
                if (Physics.Raycast(probe, Vector3.down, out var snowHit, 6f, ~0, QueryTriggerInteraction.Ignore) && DeepSnow(snowHit))
                    _glints.Emit(new ParticleSystem.EmitParams { position = snowHit.point + Vector3.up * .03f, velocity = Vector3.zero, applyShapeToPosition = false }, 1);
            }

            // Lamplight: the nearest few street lights, flakes falling through a cone under each.
            if (Time.time >= _nextLampSort)
            {
                _nextLampSort = Time.time + .25f;
                _litLamps.Clear();
                for (int i = 0; i < _lamps.Count; i++) if ((_lamps[i] - p).sqrMagnitude < 34f * 34f) _litLamps.Add(i);
                _litLamps.Sort((a, b) => (_lamps[a] - p).sqrMagnitude.CompareTo((_lamps[b] - p).sqrMagnitude));
                if (_litLamps.Count > 6) _litLamps.RemoveRange(6, _litLamps.Count - 6);
            }
            _lampCarry += 46f * _budget * dt * _litLamps.Count;
            while (_lampCarry >= 1f && _litLamps.Count > 0)
            {
                _lampCarry -= 1f;
                var lamp = _lamps[_litLamps[Random.Range(0, _litLamps.Count)]];
                float depth = Random.Range(.3f, 5.2f), radius = (.35f + depth * .5f) * Mathf.Sqrt(Random.value), a = Random.Range(0f, 6.283f);
                var at = lamp + Vector3.down * depth + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radius;
                _lampFlakes.Emit(new ParticleSystem.EmitParams { position = at, velocity = Vector3.down * Random.Range(.8f, 1.5f) + wind * gust * .8f, applyShapeToPosition = false }, 1);
            }
        }

        // The street lights: warm point lights 3-9 m up out of doors (nothing over them), the ones named as light sources.
        private void FindLamps()
        {
            _lamps.Clear();
            foreach (var light in FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (light.type != LightType.Point || !light.name.Contains("Light source") || light.name.Contains("Canopy")) continue;
                var at = light.transform.position;
                if (at.y < 3f || at.y > 9f || light.color.r < light.color.b) continue;
                if (Physics.Raycast(at + Vector3.up * .3f, Vector3.up, 30f, ~0, QueryTriggerInteraction.Ignore)) continue;
                _lamps.Add(at);
            }
        }

        // A soft cone of light under each street light, from its head to the ground: three crossed quads each, all of
        // them one mesh and one draw call (additive, fading toward the ground and toward the cone's edges).
        private void BuildShafts()
        {
            if (_lamps.Count == 0) return;
            var verts = new List<Vector3>(); var uv = new List<Vector2>(); var tris = new List<int>(); var colours = new List<Color>();
            foreach (var lamp in _lamps)
            {
                float ground = Physics.Raycast(lamp, Vector3.down, out var hit, 10f, ~0, QueryTriggerInteraction.Ignore) ? hit.point.y : lamp.y - 5.5f;
                float length = lamp.y - ground;
                for (int i = 0; i < 3; i++)
                {
                    float a = i * Mathf.PI / 3f; var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    int k = verts.Count;
                    verts.Add(lamp - d * .2f); verts.Add(lamp + d * .2f);
                    var foot = lamp + Vector3.down * length;
                    float r = .35f + length * .45f;
                    verts.Add(foot - d * r); verts.Add(foot + d * r);
                    uv.Add(new Vector2(0, 0)); uv.Add(new Vector2(1, 0)); uv.Add(new Vector2(0, 1)); uv.Add(new Vector2(1, 1));
                    for (int c = 0; c < 4; c++) colours.Add(Color.white);
                    tris.AddRange(new[] { k, k + 2, k + 1, k + 1, k + 2, k + 3 });
                }
            }
            var mesh = new Mesh { name = "Lamplight shafts (runtime)" };
            mesh.SetVertices(verts); mesh.SetUVs(0, uv); mesh.SetColors(colours); mesh.SetTriangles(tris, 0); mesh.RecalculateBounds();
            var go = new GameObject("Lamplight shafts"); go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r_ = go.AddComponent<MeshRenderer>(); r_.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r_.receiveShadows = false;
            _shaftMat = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit")) { name = "Lamplight shafts (runtime)" };
            _shaftMat.SetTexture("_BaseMap", Shaft()); _shaftMat.SetColor("_BaseColor", new Color(1f, .82f, .58f, .16f));
            _shaftMat.SetFloat("_Surface", 1f); _shaftMat.SetFloat("_Blend", 2f); _shaftMat.SetFloat("_Cull", 0f);
            _shaftMat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha); _shaftMat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
            _shaftMat.SetFloat("_ZWrite", 0f); _shaftMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); _shaftMat.renderQueue = 3001;
            r_.sharedMaterial = _shaftMat;
        }

        // Scattered soft flakes inside a round soft edge: one veil sprite is a few hundred far-off flakes.
        private static Texture2D FlakeField()
        {
            if (_field != null) return _field;
            const int n = 128;
            var px = new Color[n * n];
            var random = new System.Random(36027);
            for (int f = 0; f < 220; f++)
            {
                float cx = (float)random.NextDouble() * n, cy = (float)random.NextDouble() * n, r = .6f + (float)random.NextDouble() * 1.1f;
                for (int y = Mathf.Max(0, (int)(cy - 3)); y < Mathf.Min(n, (int)(cy + 4)); y++)
                    for (int x = Mathf.Max(0, (int)(cx - 3)); x < Mathf.Min(n, (int)(cx + 4)); x++)
                    {
                        float a = Mathf.Clamp01(1f - new Vector2(x + .5f - cx, y + .5f - cy).magnitude / (r + .8f));
                        px[y * n + x].a = Mathf.Max(px[y * n + x].a, a);
                    }
            }
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = new Vector2(x - (n - 1) * .5f, y - (n - 1) * .5f).magnitude / (n * .5f), edge = Mathf.Clamp01(1f - d);
                    edge = edge * edge * (3f - 2f * edge);
                    // A faint haze under the flakes too, so a veil softens what's behind it like falling snow does.
                    px[y * n + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(px[y * n + x].a * .9f + .12f) * edge);
                }
            _field = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "Snow veil", wrapMode = TextureWrapMode.Clamp };
            _field.SetPixels(px); _field.Apply();
            return _field;
        }

        // A lamplight shaft: brightest under the lamp, soft at the sides, fading out toward the ground.
        private static Texture2D Shaft()
        {
            if (_shaft != null) return _shaft;
            const int w = 32, h = 64;
            _shaft = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = "Lamplight shaft", wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float u = Mathf.Abs(x / (w - 1f) * 2f - 1f), v = y / (h - 1f);
                    float across = Mathf.Pow(1f - u, 1.8f), along = Mathf.Pow(1f - v, 1.3f) * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(v / .05f));
                    _shaft.SetPixel(x, y, new Color(1f, 1f, 1f, across * along));
                }
            _shaft.Apply();
            return _shaft;
        }
    }
}
