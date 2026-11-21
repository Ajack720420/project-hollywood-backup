using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// The water answering a swimmer (2026-11-09, user: "the water doesn't respond to the swimming motions"). Presentation only,
    /// on every peer, read from the character's position and its posed bones like the swim pose itself:
    /// <list type="bullet">
    /// <item>Ripples: rings spreading on the surface round the swimmer, often while moving, slowly while treading water.</item>
    /// <item>Wake: small rings shed from the shoulders that drift outward, a V behind a moving swimmer.</item>
    /// <item>Strokes: when a hand comes down through the surface it throws up a few droplets, starts a little ring and splashes.</item>
    /// <item>Going in and coming out: a big splash and rings on entry; on climbing out a cascade and drips off the body.</item>
    /// </list>
    /// Two small particle systems a swimmer (built the first time they swim), one shared ring texture, bounded counts (halved on a
    /// phone): no extra passes and nothing on the water's shader. Sounds are physically modelled bubbles and slaps
    /// (Audio/build_swim_sfx.py).
    /// </summary>
    [DefaultExecutionOrder(270)]   // after the motion driver has posed and sunk the body
    public sealed class SwimPresentation : MonoBehaviour
    {
        NetworkPlayerCharacter _actor;
        ParticleSystem _rings, _spray;
        AudioSource _voice;
        Transform _handL, _handR, _head, _rig;
        float _handLPrev, _handRPrev, _rippleAt, _wakeAt, _dripUntil, _dripAt, _strokeSoundAt, _sloshAt;
        Vector3 _lastPos; float _speed; Vector2 _vel;
        // The surface bending round this swimmer (SwimWaves: the water shaders' rings, wake and splash pulses).
        readonly SwimWaves.Source _wave = new SwimWaves.Source();

        void OnEnable() => SwimWaves.Register(_wave);
        void OnDisable() { _wave.inWater = false; SwimWaves.Unregister(_wave); }
        bool _wasSwimming, _wasAlive;

        static Material _ringMat, _dropMat;
        static AudioClip[] _strokeClips, _entryClips, _exitClips;
        static readonly bool Phone = Application.isMobilePlatform;

        public static void Attach(NetworkPlayerCharacter actor)
        {
            if (actor == null || actor.GetComponent<SwimPresentation>()) return;
            actor.gameObject.AddComponent<SwimPresentation>()._actor = actor;
        }

        void LateUpdate()
        {
            if (_actor == null || !_actor.IsSpawned) return;
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            Vector3 pos = _actor.transform.position;
            Vector3 flat = new Vector3(pos.x - _lastPos.x, 0f, pos.z - _lastPos.z);
            _speed = Mathf.Lerp(_speed, Mathf.Min(flat.magnitude / dt, 12f), 1f - Mathf.Exp(-8f * dt));
            // The wake follows a steadier velocity (a teleport or a snap is capped, not a 40 m/s wake).
            _vel = Vector2.Lerp(_vel, Vector2.ClampMagnitude(new Vector2(flat.x, flat.z) / dt, 3f), 1f - Mathf.Exp(-4f * dt));
            _lastPos = pos;

            bool alive = _actor.IsAlive.Value && !_actor.IsHidden.Value;
            var water = alive && SwimWater.Any ? SwimWater.At(pos) : null;
            bool swimming = water != null && _actor.IsSwimming;
            _wave.inWater = swimming;
            if (swimming) { _wave.position = new Vector2(pos.x, pos.z); _wave.velocity = _vel; }
            if (!swimming && !_wasSwimming && Time.time >= _dripUntil) { _wasAlive = alive; return; }
            if (_rings == null) Build();
            FindBones();

            float now = Time.time;
            if (swimming)
            {
                float surface = water.waterline + .015f;
                if (!_wasSwimming && _wasAlive)
                {
                    // Going in: a heavy splash, rings spreading wide.
                    Burst(new Vector3(pos.x, surface, pos.z), Vector3.up, Phone ? 14 : 28, 2.8f, .5f);
                    for (int i = 0; i < 3; i++) Ring(new Vector3(pos.x, surface, pos.z), .6f + i * .35f, 2.6f + i * .8f, 1.5f + i * .35f, .42f - i * .08f, Vector3.zero);
                    Play(_entryClips, .9f);
                    _wave.Splash(pos, 1.5f);
                    _handLPrev = _handRPrev = float.MaxValue;
                }
                bool moving = _speed > .4f;
                Vector3 fwd = _actor.transform.forward; fwd.y = 0f; fwd.Normalize();
                Vector3 side = Vector3.Cross(Vector3.up, fwd);
                // The ring round the body: often while swimming, slow and soft while treading water.
                if (now >= _rippleAt)
                {
                    _rippleAt = now + (moving ? .3f : .95f) * Random.Range(.85f, 1.15f);
                    Vector3 at = (_head != null ? _head.position : pos) + (moving ? -fwd * .25f : Vector3.zero); at.y = surface;
                    Ring(at, .35f, moving ? 1.6f : 2.1f, moving ? 1.1f : 1.7f, moving ? .3f : .24f, Vector3.zero);
                }
                // The wake: small rings off each shoulder, drifting outward and back as the swimmer goes on.
                if (moving && now >= _wakeAt)
                {
                    _wakeAt = now + (Phone ? .2f : .12f);
                    Vector3 shoulders = (_head != null ? _head.position : pos + Vector3.up * .4f) - fwd * .35f; shoulders.y = surface;
                    float drift = Mathf.Clamp(_speed * .32f, .2f, .9f);
                    foreach (int s in new[] { -1, 1 })
                        Ring(shoulders + side * (s * .28f), .18f, .7f, .9f, .26f, side * (s * drift) - fwd * (drift * .4f));
                }
                // Treading water isn't silent: now and then a soft slosh as the arms sweep (the stroke recordings, quiet and low).
                if (!moving && now >= _sloshAt)
                {
                    _sloshAt = now + Random.Range(1.4f, 2.8f);
                    PlayStroke(.16f, Random.Range(.78f, .9f));
                }
                // Strokes: a hand coming down through the surface throws up spray and starts a ring.
                Stroke(_handL, ref _handLPrev, surface, fwd);
                Stroke(_handR, ref _handRPrev, surface, fwd);
            }
            else if (_wasSwimming && alive)
            {
                // Coming out: water sheets off the body and drips for a while.
                Vector3 body = pos + Vector3.up * 1.0f;
                Burst(body, Vector3.down, Phone ? 8 : 16, 1.2f, .2f);
                _dripUntil = now + 2.2f; _dripAt = now;
                Play(_exitClips, .7f);
                _wave.Splash(pos, 1f);
            }
            if (!swimming && now < _dripUntil && now >= _dripAt && alive)
            {
                _dripAt = now + Mathf.Lerp(.05f, .25f, 1f - (_dripUntil - now) / 2.2f);
                Vector3 off = new Vector3(Random.Range(-.22f, .22f), Random.Range(.3f, 1.4f), Random.Range(-.15f, .15f));
                Drop(pos + _actor.transform.rotation * off, Vector3.down * Random.Range(.1f, .5f), Random.Range(.025f, .045f), .9f);
            }
            _wasSwimming = swimming; _wasAlive = alive;
        }

        void Stroke(Transform hand, ref float prev, float surface, Vector3 fwd)
        {
            if (hand == null) return;
            float y = hand.position.y;
            // Down through the surface from a little above it: the hand going in.
            if (prev > surface + .06f && y <= surface + .02f)
            {
                Vector3 at = hand.position; at.y = surface;
                Burst(at, (Vector3.up * 1.4f + fwd * .6f).normalized, Phone ? 4 : 9, 1.6f, .18f);
                Ring(at, .15f, .9f, .8f, .3f, Vector3.zero);
                _wave.Splash(at, Mathf.Lerp(.45f, .7f, Mathf.Clamp01(_speed / 2.5f)));
                PlayStroke(Mathf.Lerp(.27f, .48f, Mathf.Clamp01(_speed / 2.5f)), Random.Range(.93f, 1.07f));
            }
            prev = y;
        }

        // ---------------------------------------------------------------- particles

        void Ring(Vector3 at, float size0, float size1, float life, float alpha, Vector3 velocity)
        {
            var p = new ParticleSystem.EmitParams
            {
                position = at, velocity = velocity, startLifetime = life, startSize = size0,
                rotation = Random.Range(0f, 360f), startColor = RingColour(alpha),
            };
            // Size grows from size0 to size1 over the life (the size-over-life curve is a 0..1 ramp scaled by the grow factor).
            p.startSize3D = new Vector3(size1, size1, size1);
            _rings.Emit(p, 1);
        }

        void Burst(Vector3 at, Vector3 dir, int count, float speed, float spread)
        {
            for (int i = 0; i < count; i++)
            {
                Vector3 v = (dir + Random.insideUnitSphere * (spread + .35f)).normalized * speed * Random.Range(.45f, 1.1f);
                Drop(at + Random.insideUnitSphere * .08f, v, Random.Range(.03f, .07f), Random.Range(.45f, .85f));
            }
        }

        void Drop(Vector3 at, Vector3 velocity, float size, float life)
        {
            _spray.Emit(new ParticleSystem.EmitParams { position = at, velocity = velocity, startSize = size, startLifetime = life, startColor = DropColour() }, 1);
        }

        static Color RingColour(float alpha)
        {
            bool day = MapLandmarks.Current != null && MapLandmarks.Current.daylight;
            return day ? new Color(.92f, .95f, .97f, alpha * 1.15f) : new Color(.5f, .52f, .54f, alpha);
        }

        static Color DropColour()
        {
            bool day = MapLandmarks.Current != null && MapLandmarks.Current.daylight;
            return day ? new Color(.9f, .95f, 1f, .85f) : new Color(.6f, .63f, .66f, .75f);
        }

        void Build()
        {
            EnsureShared();
            var root = new GameObject("Swim water") { layer = 2 }.transform;
            root.SetParent(transform, false);

            _rings = NewSystem(root, "Swim ripples", _ringMat, Phone ? 40 : 90, ParticleSystemRenderMode.HorizontalBillboard, 0f);
            // Rings grow and fade: the size curve runs 0..1 over the life, applied to the 3D start size (the end size); the start
            // size sets where it begins through the curve's floor.
            var sizeLife = _rings.sizeOverLifetime; sizeLife.enabled = true;
            sizeLife.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, .2f, 0f, 1.6f), new Keyframe(1f, 1f, .4f, 0f)));
            var fade = _rings.colorOverLifetime; fade.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, .1f), new GradientAlphaKey(.55f, .5f), new GradientAlphaKey(0f, 1f) });
            fade.color = g;
            var main = _rings.main; main.startSize3D = true;

            _spray = NewSystem(root, "Swim spray", _dropMat, Phone ? 50 : 120, ParticleSystemRenderMode.Stretch, 1f);
            var r = _spray.GetComponent<ParticleSystemRenderer>(); r.velocityScale = .06f; r.lengthScale = 1.4f;
            var sprayFade = _spray.colorOverLifetime; sprayFade.enabled = true;
            var sg = new Gradient();
            sg.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(.8f, .7f), new GradientAlphaKey(0f, 1f) });
            sprayFade.color = sg;

            _voice = gameObject.AddComponent<AudioSource>();
            _voice.playOnAwake = false; _voice.spatialBlend = 1f; _voice.rolloffMode = AudioRolloffMode.Linear;
            _voice.minDistance = 2f; _voice.maxDistance = 24f; _voice.dopplerLevel = 0f; _voice.priority = 160;
        }

        static ParticleSystem NewSystem(Transform root, string name, Material material, int max, ParticleSystemRenderMode mode, float gravity)
        {
            var go = new GameObject(name) { layer = 2 }; go.transform.SetParent(root, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main; main.playOnAwake = false; main.loop = false; main.maxParticles = max;
            main.simulationSpace = ParticleSystemSimulationSpace.World; main.gravityModifier = gravity; main.scalingMode = ParticleSystemScalingMode.Shape;
            var emission = ps.emission; emission.enabled = false;
            var shape = ps.shape; shape.enabled = false;
            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material; renderer.renderMode = mode;
            renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
            renderer.alignment = ParticleSystemRenderSpace.World;
            ps.Play();
            return ps;
        }

        float _bonesSearchedAt = -10f;
        void FindBones()
        {
            if (_rig != null && _handL != null && _handL.IsChildOf(transform)) return;
            if (Time.time - _bonesSearchedAt < 1f) return;   // a rig without the bones: look again now and then, not every frame
            _bonesSearchedAt = Time.time;
            _handL = _handR = _head = null;
            foreach (var t in GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "hand_l" && _handL == null) _handL = t;
                else if (t.name == "hand_r" && _handR == null) _handR = t;
                else if (t.name == "head" && _head == null) _head = t;
            }
            _rig = _head != null ? _head.root : transform;
            _handLPrev = _handRPrev = float.MaxValue;
        }

        void PlayStroke(float volume, float pitch)
        {
            float now = Time.unscaledTime;
            if (AudioListener.pause || now < _strokeSoundAt) return;
            // The left and right hands share a gap since each stroke recording lasts around 0.7 seconds.
            _strokeSoundAt = now + .6f;
            Play(_strokeClips, volume, pitch);
        }

        void Play(AudioClip[] clips, float volume) => Play(clips, volume, Random.Range(.93f, 1.07f));

        void Play(AudioClip[] clips, float volume, float pitch)
        {
            if (_voice == null || clips == null || clips.Length == 0) return;
            var clip = clips[Random.Range(0, clips.Length)];
            if (clip == null) return;
            _voice.pitch = pitch;
            _voice.PlayOneShot(clip, volume);
        }

        // ---------------------------------------------------------------- shared assets

        static void EnsureShared()
        {
            if (_ringMat != null) return;
            var source = Resources.Load<Material>("WeaponPolish/M_Droplet");
            _ringMat = source != null ? new Material(source) : new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
            _ringMat.name = "Swim ripple";
            _ringMat.SetTexture("_BaseMap", RingTexture()); _ringMat.SetColor("_BaseColor", Color.white);
            _dropMat = source != null ? new Material(source) : new Material(_ringMat);
            _dropMat.name = "Swim spray";
            _dropMat.SetColor("_BaseColor", Color.white);
            _strokeClips = Load("SwimStroke_", 4); _entryClips = Load("SwimEntry_", 2); _exitClips = Load("SwimExit_", 2);
        }

        static AudioClip[] Load(string prefix, int count)
        {
            var list = new System.Collections.Generic.List<AudioClip>();
            for (int i = 0; i < count; i++) { var c = Resources.Load<AudioClip>("Audio/Sfx/" + prefix + i); if (c != null) list.Add(c); }
            return list.ToArray();
        }

        /// <summary>A ripple ring: a bright crest near the rim, a fainter trough inside it, clear in the middle.</summary>
        static Texture2D RingTexture()
        {
            const int n = 64;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "Swim ripple ring", wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (x + .5f) / n * 2f - 1f, v = (y + .5f) / n * 2f - 1f, r = Mathf.Sqrt(u * u + v * v);
                    float crest = Mathf.Exp(-Mathf.Pow((r - .82f) / .07f, 2f));
                    float inner = Mathf.Exp(-Mathf.Pow((r - .62f) / .09f, 2f)) * .35f;
                    float a = Mathf.Clamp01((crest + inner) * (r < .98f ? 1f : 0f));
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            tex.SetPixels32(px); tex.Apply(true, true);
            return tex;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public int LiveRipples => _rings != null ? _rings.particleCount : 0;
        public int LiveSpray => _spray != null ? _spray.particleCount : 0;
#endif
    }
}
