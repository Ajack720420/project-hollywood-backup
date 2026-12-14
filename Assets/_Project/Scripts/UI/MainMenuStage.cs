using System.Collections.Generic;
using ProjectHollywood.Audio;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Motion;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ProjectHollywood.UI
{
    /// <summary>
    /// The main menu's club stage: Diddy dancing on a lit riser in front of an LED wall, under sweeping beams, with
    /// confetti, a giant bottle of baby oil and a NO PHONES sign. Everything but Diddy is built here at runtime from a
    /// few primitives and one unlit shader (MenuStage.shader), so the scene file holds only Diddy, the camera and the
    /// controller, and a phone draws the set in a couple of dozen cheap draws (no shadows, no post on phones).
    /// Stage space: origin on the floor under Diddy, +Z towards the camera, +Y up.
    /// </summary>
    [DefaultExecutionOrder(160)]
    public sealed class MainMenuStage : MonoBehaviour
    {
        public GameObject diddy;
        public Camera stageCamera;
        public Shader stageShader;
        public Shader signShader;

        /// <summary>Clips Diddy cycles through, from the menu dance pack (Resources/Motion/HunterMenuDancePack).</summary>
        public static readonly string[] Dances = { "menu_dance_groove", "menu_dance_bounce", "menu_dance_step", "menu_dance_twist" };
        public const string DancePack = "HunterMenuDance";
        public const float RiserHeight = .22f, RiserRadius = 1.3f;
        /// <summary>How long each dance plays before the next one blends in (seconds).</summary>
        public const float DanceSeconds = 11f, BlendSeconds = .6f;

        public static MainMenuStage Instance { get; private set; }
        public string CurrentDance => _clips.Count > 0 ? _clips[_dance].key : null;
        public bool Dancing => _binding != null && _clips.Count > 0;
        public Transform StageRoot => _root;

        private static readonly int BeatId = Shader.PropertyToID("_MenuBeat"), HueId = Shader.PropertyToID("_MenuHue"), ColorId = Shader.PropertyToID("_Color");

        private Transform _root;
        private readonly List<Object> _owned = new List<Object>();
        private MotionPack _pack; private MotionRigBinding _binding;
        private readonly List<MotionClipData> _clips = new List<MotionClipData>();
        private Quaternion[] _pose, _previous;
        private int _dance, _previousDance = -1; private float _time, _danceClock;
        private PoseSmoother _smoother;
        private bool _phone;
        private float _beat;
        private readonly List<(Transform beam, Vector3 aim, float phase)> _beams = new List<(Transform, Vector3, float)>();
        private readonly List<(Material material, Color colour)> _pulsing = new List<(Material, Color)>();
        private readonly List<(Transform t, Vector3 basePosition)> _woofers = new List<(Transform, Vector3)>();
        private Light _rimLeft, _rimRight, _key;
        private Transform _cameraPivot;

        private void Awake() => Instance = this;
        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            foreach (var o in _owned) if (o) Destroy(o);
        }

        private void Start()
        {
            _phone = !RuntimePlayerSettings.DesktopDisplay;
            if (!stageCamera) stageCamera = Camera.main;
            if (!stageShader) stageShader = Shader.Find("ProjectHollywood/Menu stage");
            if (!signShader) signShader = Shader.Find("ProjectHollywood/World sign text");
            Vector3 origin = diddy ? diddy.transform.position : Vector3.zero;
            Vector3 facing = Vector3.forward;
            if (diddy) PrepareDiddy(ref origin, ref facing);
            _root = new GameObject("Menu club stage").transform;
            _root.SetPositionAndRotation(origin, Quaternion.LookRotation(facing, Vector3.up));
            if (diddy) diddy.transform.position += Vector3.up * RiserHeight;
            if (diddy) HunterCharacter.Dress(diddy);
            if (stageShader) BuildSet();
            LightStage();
            Frame();
        }

        // ---- Diddy -------------------------------------------------------------------------------------------------

        private void PrepareDiddy(ref Vector3 origin, ref Vector3 facing)
        {
            foreach (var b in diddy.GetComponentsInChildren<Behaviour>(true)) if (b is Animation || b is RecoveredCharacterAnimation) b.enabled = false;
            RecoveredHunterWeights.Ensure(diddy);
            // His original axe is baked into a skinned material slot: no axe on the dance floor.
            foreach (var info in diddy.GetComponentsInChildren<RecoveredModelInfo>(true))
            {
                var renderer = info.GetComponent<SkinnedMeshRenderer>(); if (!renderer || info.materialSlots == null) continue;
                var materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length && i < info.materialSlots.Length; i++) if (info.materialSlots[i] == "Axe") materials[i] = WeaponModelFactory.Material("Hidden");
                renderer.sharedMaterials = materials;
                renderer.updateWhenOffscreen = true;   // the dance swings limbs well outside the bind-pose bounds
            }
            _pack = MotionPack.Load(DancePack);
            if (_pack != null) foreach (string key in Dances) { var clip = _pack.Get(key); if (clip != null) _clips.Add(clip); }
            if (_clips.Count == 0)
            {
                // No menu pack (an old build): the two dances the gameplay pack already has.
                _pack = MotionPack.Load("Hunter");
                if (_pack != null) foreach (string key in new[] { "emote_silly_dance", "emote_chicken" }) { var clip = _pack.Get(key); if (clip != null) _clips.Add(clip); }
            }
            if (_pack != null && _clips.Count > 0) _binding = MotionRigBinding.Bind(diddy, _pack);
            if (_binding == null) { _clips.Clear(); return; }
            _pose = new Quaternion[_pack.bones.Length]; _previous = new Quaternion[_pack.bones.Length];
            _binding.ApplyClip(_clips[0], 0);

            // Face and floor from the posed skeleton: the recovered rig's transform axes don't say which way he looks.
            var bones = new Dictionary<string, Transform>();
            foreach (var t in diddy.GetComponentsInChildren<Transform>(true)) if (!bones.ContainsKey(t.name)) bones[t.name] = t;
            if (bones.TryGetValue("thigh_l", out var thighL) && bones.TryGetValue("thigh_r", out var thighR) && bones.TryGetValue("head", out var head) && bones.TryGetValue("pelvis", out var pelvis))
            {
                Vector3 right = thighR.position - thighL.position, up = head.position - pelvis.position;
                Vector3 forward = Vector3.ProjectOnPlane(Vector3.Cross(right, up), Vector3.up);
                if (forward.sqrMagnitude > 1e-4f) facing = forward.normalized;
            }
            float floor = float.MaxValue;
            foreach (string name in new[] { "foot_l", "foot_r", "ball_l", "ball_r" }) if (bones.TryGetValue(name, out var t)) floor = Mathf.Min(floor, t.position.y);
            if (floor < float.MaxValue) origin.y = floor - .04f;
            if (bones.TryGetValue("pelvis", out var hips)) { origin.x = hips.position.x; origin.z = hips.position.z; }
        }

        private void LateUpdate()
        {
            float dt = Mathf.Min(Time.deltaTime, .1f);
            UpdateBeat();
            Dance(dt);
            Animate(dt);
            Frame();
        }

        private void Dance(float dt)
        {
            if (!Dancing) return;
            _danceClock += dt;
            bool switched = false;
            if (_clips.Count > 1 && _danceClock >= DanceSeconds)
            {
                _danceClock = 0; _previousDance = _dance;
                _dance = (_dance + 1) % _clips.Count; _time = 0; switched = true;
            }
            _time += dt;
            var clip = _clips[_dance];
            _pack.Sample(clip, Wrap(clip, _time), _pose, out var pelvis);
            // The next dance takes over through the players' smoothing (PoseSmoother) rather than a cross-fade.
            if (_smoother == null) _smoother = new PoseSmoother(_pose.Length);
            if (switched)
            {
                _pack.Sample(clip, Wrap(clip, Mathf.Max(0f, _time - dt)), _previous, out var before);
                _smoother.Switch(_pose, pelvis, _previous, before, dt, BlendSeconds);
            }
            _smoother.Finish(_pose, ref pelvis, dt);
            _binding.Apply(_pose, pelvis, 1f);
        }

        private static float Wrap(MotionClipData clip, float time) => clip.loop ? Mathf.Repeat(time, clip.duration) : Mathf.PingPong(time, clip.duration);

        // ---- Beat, lights, camera ----------------------------------------------------------------------------------

        private void UpdateBeat()
        {
            float phase;
            var music = PartyMusicDirector.Instance;
            if (music == null || !music.TryBeat(out _, out phase)) phase = Mathf.Repeat(Time.time * PartyMusicDirector.MenuBpm / 60f, 1f);
            float k = 1 - phase;
            _beat = k * k * k;
            Shader.SetGlobalFloat(BeatId, _beat);
            Shader.SetGlobalFloat(HueId, Time.time * .045f);
        }

        private void Animate(float dt)
        {
            float t = Time.time;
            for (int i = 0; i < _beams.Count; i++)
            {
                var (beam, aim, phase) = _beams[i];
                if (!beam) continue;
                Vector3 sweep = aim + new Vector3(Mathf.Sin(t * .55f + phase) * 2.6f, 0, Mathf.Cos(t * .37f + phase * 1.3f) * 1.6f);
                beam.localRotation = Quaternion.FromToRotation(Vector3.down, (sweep - beam.localPosition).normalized);
            }
            if (_ball) _ball.Rotate(0, 16f * dt, 0, Space.Self);
            foreach (var (material, colour) in _pulsing) material.SetColor(ColorId, colour * (.7f + .55f * _beat));
            foreach (var (woofer, basePosition) in _woofers) if (woofer) woofer.localPosition = basePosition + Vector3.forward * (.014f * _beat);
            if (_rimLeft) _rimLeft.intensity = 4.2f * (.8f + .35f * _beat);
            if (_rimRight) _rimRight.intensity = 4.2f * (.8f + .35f * Mathf.Repeat(_beat + .5f, 1f));
            if (_key) _key.color = Color.Lerp(new Color(1f, .86f, .74f), new Color(1f, .74f, .86f), .5f + .5f * Mathf.Sin(t * .3f));
        }

        /// <summary>Keeps Diddy on the right of the frame (the menu sits on the left) at any aspect, with a slow drift.</summary>
        private void Frame()
        {
            if (!stageCamera || !_root) return;
            float t = Time.time;
            float distance = 5.8f - .25f * Mathf.Sin(t * .11f);
            float fov = 34f;
            float aspect = Mathf.Max(1f, stageCamera.aspect);
            float target = _phone ? .72f : .67f;
            float halfWidth = Mathf.Tan(fov * .5f * Mathf.Deg2Rad) * aspect * distance;
            float offset = (target - .5f) * 2f * halfWidth;
            float yaw = Mathf.Sin(t * .17f) * 7f;
            var orbit = Quaternion.Euler(0, yaw, 0);
            Vector3 local = orbit * new Vector3(offset, 1.6f + Mathf.Sin(t * .23f) * .08f, distance);
            Vector3 look = orbit * new Vector3(offset, 1.0f, 0);
            stageCamera.fieldOfView = fov - .9f * _beat;
            stageCamera.transform.SetPositionAndRotation(_root.TransformPoint(local),
                Quaternion.LookRotation(_root.TransformDirection(look - local), Vector3.up));
        }

        private void LightStage()
        {
            RenderSettings.skybox = null;
            RenderSettings.fog = false;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.19f, .15f, .25f);
            if (stageCamera)
            {
                stageCamera.clearFlags = CameraClearFlags.SolidColor;
                stageCamera.backgroundColor = new Color(.012f, .006f, .02f);
                stageCamera.nearClipPlane = .1f; stageCamera.farClipPlane = 40f;
                var data = stageCamera.GetComponent<UniversalAdditionalCameraData>();
                if (data) data.renderPostProcessing = !_phone;
            }
            _key = Spot("Key light", new Vector3(1.7f, 3.4f, 3.2f), new Vector3(0, 1.3f, 0), new Color(1f, .86f, .74f), 9f, 10f, 42f);
            _rimLeft = Spot("Pink rim", new Vector3(-2.4f, 3.1f, -2.3f), new Vector3(0, 1.4f, 0), new Color(1f, .22f, .66f), 4.2f, 8f, 48f);
            _rimRight = Spot("Teal rim", new Vector3(2.5f, 2.9f, -2.1f), new Vector3(0, 1.4f, 0), new Color(.2f, .88f, 1f), 4.2f, 8f, 48f);
            var fill = new GameObject("Violet fill").AddComponent<Light>();
            fill.transform.SetParent(_root, false); fill.transform.localPosition = new Vector3(-1.1f, .7f, 2.3f);
            fill.type = LightType.Point; fill.color = new Color(.75f, .55f, 1f); fill.intensity = 1.6f; fill.range = 5f; fill.shadows = LightShadows.None;
            if (!_phone) PostVolume();
        }

        private Light Spot(string name, Vector3 at, Vector3 target, Color colour, float intensity, float range, float angle)
        {
            var light = new GameObject(name).AddComponent<Light>();
            light.transform.SetParent(_root, false);
            light.transform.localPosition = at;
            light.transform.localRotation = Quaternion.LookRotation(target - at, Vector3.up);
            light.type = LightType.Spot; light.color = colour; light.intensity = intensity; light.range = range;
            light.spotAngle = angle; light.innerSpotAngle = angle * .55f; light.shadows = LightShadows.None;
            return light;
        }

        private void PostVolume()
        {
            var profile = ScriptableObject.CreateInstance<VolumeProfile>(); _owned.Add(profile);
            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(.85f); bloom.intensity.Override(.9f); bloom.scatter.Override(.72f);
            var vignette = profile.Add<Vignette>(true);
            vignette.intensity.Override(.32f); vignette.smoothness.Override(.5f);
            var volume = new GameObject("Menu stage post").AddComponent<Volume>();
            volume.transform.SetParent(_root, false);
            volume.isGlobal = true; volume.priority = 50; volume.sharedProfile = profile;
        }

        // ---- The set -----------------------------------------------------------------------------------------------

        private void BuildSet()
        {
            int seg = _phone ? 32 : 56;
            var plastic = Lit(new Color(.05f, .045f, .06f), .5f);
            var steel = Lit(new Color(.36f, .36f, .41f), .6f, .35f);
            var rubber = Lit(new Color(.1f, .1f, .115f), .35f);
            BuildFloorAndRiser(seg);
            BuildWall(steel);
            BuildRig(steel, plastic);
            BuildSpeakers(plastic, steel, rubber, seg);
            BabyOil(new Vector3(-1.55f, 0, -.35f), 1.15f, -28f, seg);
            BabyOil(new Vector3(-2.05f, 0, .35f), .62f, 18f, seg);
            Sign(plastic, steel);
            MirrorBall(steel);
            if (!_phone) { Carpet(); WetFloor(); }   // the tiles of a phone menu sit over that corner
            Dust();
            Confetti();
        }

        private void BuildFloorAndRiser(int seg)
        {
            var floor = Part(PrimitiveType.Quad, "Club floor", new Vector3(0, 0, -1), new Vector3(90, 0, 0), new Vector3(16, 16, 1), Mat(4, Color.white, new Color(.5f, .12f, .4f)));
            floor.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;

            // A two-tier round riser: a wide base with a chamfered lip, then the stage deck, with LED strips on the ledge and the deck rim.
            float r = RiserRadius, h = RiserHeight;
            var body = new MenuStageMeshes();
            body.Lathe(new List<Vector2>
            {
                new Vector2(0, 0), new Vector2(r + .15f, 0), new Vector2(r + .15f, .06f), new Vector2(r + .12f, .09f), new Vector2(r, .09f),
                new Vector2(r, h - .03f), new Vector2(r - .03f, h), new Vector2(0, h),
            }, seg, false, Vector3.zero, Vector3.one, Quaternion.identity);
            Static("Riser", body.ToMesh("Menu riser"), Lit(new Color(.03f, .026f, .04f), .55f, .2f));
            var led = new MenuStageMeshes();
            led.Lathe(new List<Vector2> { new Vector2(r + .115f, .094f), new Vector2(r + .03f, .094f) }, seg, false, Vector3.zero, Vector3.one, Quaternion.identity);
            led.Lathe(new List<Vector2> { new Vector2(r - .03f, h + .003f), new Vector2(r - .09f, h + .003f) }, seg, false, Vector3.zero, Vector3.one, Quaternion.identity);
            Static("Riser LED", led.ToMesh("Menu riser LED"), Pulse(new Color(1f, .3f, .75f) * 2.2f));

            Part(PrimitiveType.Quad, "Spot pool", new Vector3(0, RiserHeight + .005f, 0), new Vector3(90, 0, 0), new Vector3(2.6f, 2.6f, 1), PulsingGlow(new Color(1f, .78f, .6f) * .55f));
            Part(PrimitiveType.Quad, "Floor glow", new Vector3(0, .01f, .2f), new Vector3(90, 0, 0), new Vector3(7.5f, 7.5f, 1), PulsingGlow(new Color(.9f, .2f, .65f) * .35f));
        }

        private void BuildWall(Material steel)
        {
            Part(PrimitiveType.Quad, "LED wall", new Vector3(0, 2.7f, -5.2f), new Vector3(0, 180, 0), new Vector3(13f, 5.2f, 1), Mat(3, Color.white * .6f));
            var frame = new MenuStageMeshes();
            frame.Box(new Vector3(0, 5.36f, -5.25f), Quaternion.identity, new Vector3(13.4f, .16f, .22f), .03f);
            frame.Box(new Vector3(0, .07f, -5.25f), Quaternion.identity, new Vector3(13.4f, .16f, .22f), .03f);
            frame.Box(new Vector3(-6.62f, 2.7f, -5.25f), Quaternion.identity, new Vector3(.16f, 5.4f, .22f), .03f);
            frame.Box(new Vector3(6.62f, 2.7f, -5.25f), Quaternion.identity, new Vector3(.16f, 5.4f, .22f), .03f);
            Static("LED frame", frame.ToMesh("Menu LED frame"), steel);
            Part(PrimitiveType.Quad, "Pink haze", new Vector3(-1.4f, 1.6f, -2.6f), new Vector3(0, 180, 0), new Vector3(6f, 4.5f, 1), Mat(2, new Color(.85f, .15f, .55f) * .22f, additive: true));
            Part(PrimitiveType.Quad, "Teal haze", new Vector3(2.2f, 1.9f, -3.2f), new Vector3(0, 180, 0), new Vector3(6f, 4.5f, 1), Mat(2, new Color(.1f, .7f, .9f) * .18f, additive: true));
        }

        // A square lattice truss over the stage with moving heads hanging from it. Each head sits on its own pivot, which is
        // also the origin of its beam, so the lamp body tilts with the light it throws.
        private void BuildRig(Material steel, Material plastic)
        {
            const float y = 4.75f, z = -1.6f, half = .15f, length = 12f;
            var rig = new MenuStageMeshes();
            foreach (var (cy, cz) in new[] { (half, half), (half, -half), (-half, half), (-half, -half) })
                rig.Beam(new Vector3(-length / 2, y + cy, z + cz), new Vector3(length / 2, y + cy, z + cz), .035f);
            float bay = _phone ? .5f : .3f;
            int bays = Mathf.RoundToInt(length / bay);
            for (int i = 0; i < bays; i++)
            {
                float x0 = -length / 2 + i * bay, x1 = x0 + bay;
                bool up = i % 2 == 0;
                rig.Beam(new Vector3(x0, y + (up ? -half : half), z + half), new Vector3(x1, y + (up ? half : -half), z + half), .02f);
                rig.Beam(new Vector3(x0, y - half, z + (up ? -half : half)), new Vector3(x1, y - half, z + (up ? half : -half)), .02f);
                rig.Beam(new Vector3(x0, y - half, z + half), new Vector3(x0, y + half, z + half), .02f);
            }

            var cone = Cone(7f, .07f, 1.0f, .175f); _owned.Add(cone);
            var housing = HeadHousing(); _owned.Add(housing);
            Color[] beamColours = { new Color(1f, .25f, .7f), new Color(.25f, .85f, 1f), new Color(1f, .78f, .38f) };
            var beamMats = new Material[beamColours.Length];
            for (int i = 0; i < beamColours.Length; i++) beamMats[i] = Mat(1, beamColours[i] * (_phone ? .9f : 1.2f), additive: true);
            var lensMats = new Material[beamColours.Length];
            for (int i = 0; i < beamColours.Length; i++) lensMats[i] = Mat(2, beamColours[i] * 1.8f, additive: true);
            int heads = _phone ? 4 : 6;
            for (int i = 0; i < heads; i++)
            {
                float x = Mathf.Lerp(-4.6f, 4.6f, heads == 1 ? .5f : i / (float)(heads - 1));
                // Clamp under the truss, a crossbar and the two yoke arms the head swings between.
                rig.Box(new Vector3(x, y - half - .03f, z), Quaternion.identity, new Vector3(.22f, .06f, .2f), .012f);
                rig.Box(new Vector3(x, 4.52f, z), Quaternion.identity, new Vector3(.42f, .04f, .07f), .01f);
                rig.Box(new Vector3(x - .2f, 4.345f, z), Quaternion.identity, new Vector3(.035f, .35f, .07f), .008f);
                rig.Box(new Vector3(x + .2f, 4.345f, z), Quaternion.identity, new Vector3(.035f, .35f, .07f), .008f);

                var pivot = new GameObject("Beam " + i, typeof(MeshFilter), typeof(MeshRenderer)).transform;
                pivot.SetParent(_root, false); pivot.localPosition = new Vector3(x, 4.30f, z);
                pivot.GetComponent<MeshFilter>().sharedMesh = cone;
                var r = pivot.GetComponent<MeshRenderer>(); r.sharedMaterial = beamMats[i % beamMats.Length]; r.shadowCastingMode = ShadowCastingMode.Off;
                var lamp = Static("Moving head " + i, housing, plastic, pivot);
                lamp.transform.localPosition = Vector3.zero;
                Part(PrimitiveType.Quad, "Lens " + i, new Vector3(0, -.178f, 0), new Vector3(-90, 0, 0), new Vector3(.22f, .22f, 1), lensMats[i % lensMats.Length], pivot);
                _beams.Add((pivot, new Vector3(x * .25f, 0, .4f), i * 1.7f));
            }
            Static("Truss", rig.ToMesh("Menu truss"), steel);
        }

        // The lamp body: a drum with a flared front and a domed back, axis vertical, lens facing down.
        private static Mesh HeadHousing()
        {
            var m = new MenuStageMeshes();
            m.Lathe(new List<Vector2>
            {
                new Vector2(.11f, -.17f), new Vector2(.14f, -.13f), new Vector2(.15f, -.03f), new Vector2(.15f, .08f),
                new Vector2(.12f, .15f), new Vector2(.06f, .18f), new Vector2(0, .19f),
            }, 20, true, Vector3.zero, Vector3.one, Quaternion.identity);
            return m.ToMesh("Menu head housing");
        }

        private void BuildSpeakers(Material plastic, Material steel, Material rubber, int seg)
        {
            // Cabinet: bevelled box with a raised front baffle. Trim: corner caps, side handles and the tweeter horn.
            var cabinet = new MenuStageMeshes();
            cabinet.Box(Vector3.zero, Quaternion.identity, new Vector3(.95f, .9f, .75f), .04f);
            cabinet.Box(new Vector3(0, 0, .385f), Quaternion.identity, new Vector3(.84f, .78f, .02f), .01f);
            var trim = new MenuStageMeshes();
            foreach (float sx in new[] { -1f, 1f })
                foreach (float sy in new[] { -1f, 1f })
                    foreach (float sz in new[] { -1f, 1f })
                        trim.Box(new Vector3(sx * .47f, sy * .445f, sz * .37f), Quaternion.identity, new Vector3(.11f, .11f, .11f), .025f);
            trim.Box(new Vector3(-.478f, 0, 0), Quaternion.identity, new Vector3(.025f, .09f, .3f), .008f);
            trim.Box(new Vector3(.478f, 0, 0), Quaternion.identity, new Vector3(.025f, .09f, .3f), .008f);
            trim.Lathe(new List<Vector2>
            {
                new Vector2(.105f, .006f), new Vector2(.09f, .006f), new Vector2(.09f, 0), new Vector2(.07f, -.02f), new Vector2(.045f, -.04f),
                new Vector2(.02f, -.05f), new Vector2(0, -.052f),
            }, 20, false, new Vector3(0, .31f, .397f), Vector3.one, Quaternion.Euler(90, 0, 0));
            var cabinetMesh = cabinet.ToMesh("Menu speaker cabinet"); var trimMesh = trim.ToMesh("Menu speaker trim");

            // Woofer: concave paper cone, dust cap, rubber surround; plus a glowing ring that pumps on the beat.
            var woofer = new MenuStageMeshes();
            woofer.Lathe(new List<Vector2>
            {
                new Vector2(.25f, 0), new Vector2(.21f, -.012f), new Vector2(.15f, -.035f), new Vector2(.10f, -.06f), new Vector2(.075f, -.068f),
                new Vector2(.06f, -.066f), new Vector2(.05f, -.058f), new Vector2(.03f, -.052f), new Vector2(0, -.05f),
            }, seg, true, Vector3.zero, Vector3.one, Quaternion.identity);
            var surround = new List<Vector2>();
            for (int i = 0; i <= 8; i++) { float a = Mathf.Lerp(-90f, 90f, i / 8f) * Mathf.Deg2Rad; surround.Add(new Vector2(.26f + .024f * Mathf.Cos(a), .024f * Mathf.Sin(a))); }
            woofer.Lathe(surround, seg, true, Vector3.zero, Vector3.one, Quaternion.identity);
            var wooferMesh = woofer.ToMesh("Menu woofer");
            var ring = new MenuStageMeshes();
            ring.Lathe(new List<Vector2> { new Vector2(.318f, .004f), new Vector2(.288f, .004f) }, seg, false, Vector3.zero, Vector3.one, Quaternion.identity);
            var ringMesh = ring.ToMesh("Menu woofer ring");
            var ringMaterial = Pulse(new Color(.35f, .8f, 1f) * 1.4f);

            for (int level = 0; level < 2; level++)
            {
                var speaker = new GameObject("Speaker " + level).transform;
                speaker.SetParent(_root, false);
                speaker.localPosition = new Vector3(-2.25f, .45f + level * .92f, -1.5f);
                speaker.localRotation = Quaternion.Euler(0, 14 - level * 3f, 0);
                Static("Cabinet", cabinetMesh, plastic, speaker);
                Static("Trim", trimMesh, steel, speaker);
                var drive = Static("Woofer", wooferMesh, rubber, speaker).transform;
                drive.localPosition = new Vector3(0, -.1f, .397f); drive.localRotation = Quaternion.Euler(90, 0, 0); drive.localScale = Vector3.one * .88f;
                Static("Woofer ring", ringMesh, ringMaterial, drive);
                _woofers.Add((drive, drive.localPosition));
            }
        }

        private Mesh _bottleBody, _bottleAir, _bottleCap, _bottleLabel, _bottleBand;
        private Transform _ball;

        // A parody of the classic pink baby-oil bottle ("JOHNSIN'S", no more tears, just slips): an oval pink body with a paler
        // empty shoulder above the oil line, a wide white flip-top cap, and a curved cream label with a red band. Built on a
        // unit height and scaled, so the small bottle is the same model.
        private void BabyOil(Vector3 at, float height, float yaw, int seg)
        {
            const float depth = .62f;
            if (_bottleBody == null)
            {
                var oil = new MenuStageMeshes();
                oil.Lathe(new List<Vector2>
                {
                    new Vector2(0, 0), new Vector2(.17f, 0), new Vector2(.20f, .012f), new Vector2(.213f, .04f), new Vector2(.215f, .08f), new Vector2(.215f, .55f),
                    new Vector2(.208f, .62f), new Vector2(.196f, .66f),
                }, seg, true, Vector3.zero, new Vector3(1, 1, depth), Quaternion.identity);
                _bottleBody = oil.ToMesh("Menu bottle oil");
                var air = new MenuStageMeshes();
                air.Lathe(new List<Vector2>
                {
                    new Vector2(.196f, .66f), new Vector2(.19f, .68f), new Vector2(.15f, .73f), new Vector2(.10f, .765f), new Vector2(.075f, .785f),
                    new Vector2(.07f, .80f), new Vector2(.07f, .86f),
                }, seg, true, Vector3.zero, new Vector3(1, 1, depth), Quaternion.identity);
                _bottleAir = air.ToMesh("Menu bottle shoulder");
                var cap = new MenuStageMeshes();
                cap.Lathe(new List<Vector2>
                {
                    new Vector2(0, .855f), new Vector2(.105f, .855f), new Vector2(.105f, .885f), new Vector2(.095f, .892f), new Vector2(.095f, .95f),
                    new Vector2(.085f, .972f), new Vector2(.05f, .985f), new Vector2(0, .988f),
                }, seg, true, Vector3.zero, new Vector3(1, 1, depth), Quaternion.identity);
                _bottleCap = cap.ToMesh("Menu bottle cap");
                var label = new MenuStageMeshes(); label.Band(.2195f, .2195f * depth, .15f, .50f, 62f, 16);
                _bottleLabel = label.ToMesh("Menu bottle label");
                var band = new MenuStageMeshes(); band.Band(.2205f, .2205f * depth, .50f, .56f, 62f, 16);
                _bottleBand = band.ToMesh("Menu bottle label band");
                _owned.Add(_bottleBody); _owned.Add(_bottleAir); _owned.Add(_bottleCap); _owned.Add(_bottleLabel); _owned.Add(_bottleBand);
            }
            var bottle = new GameObject("Giant baby oil").transform;
            bottle.SetParent(_root, false); bottle.localPosition = at; bottle.localRotation = Quaternion.Euler(0, yaw, 0); bottle.localScale = Vector3.one * height;
            Static("Oil", _bottleBody, Lit(new Color(1f, .56f, .66f), .95f, 0f, new Color(.55f, .17f, .26f)), bottle);
            Static("Shoulder", _bottleAir, Lit(new Color(1f, .8f, .84f), .95f, 0f, new Color(.4f, .27f, .3f)), bottle);
            Static("Cap", _bottleCap, Lit(new Color(.97f, .95f, .93f), .6f), bottle);
            Static("Label", _bottleLabel, Lit(new Color(.98f, .96f, .92f), .3f, 0f, new Color(.24f, .22f, .2f)), bottle);
            Static("Label band", _bottleBand, Lit(new Color(.86f, .08f, .14f), .4f, 0f, new Color(.5f, .03f, .06f)), bottle);
            float front = .2195f * depth + .012f;
            var brand = Text(bottle, "JOHNSIN'S", new Vector3(0, .445f, front), .0078f, new Color(.86f, .06f, .12f), FontStyle.BoldAndItalic);
            brand.transform.localRotation = Quaternion.Euler(0, 180, 0);
            var name = Text(bottle, "BABY\nOIL", new Vector3(0, .31f, front), .0112f, new Color(.9f, .22f, .46f));
            name.transform.localRotation = Quaternion.Euler(0, 180, 0);
            var tag = Text(bottle, "NO MORE TEARS", new Vector3(0, .185f, front), .0056f, new Color(.45f, .42f, .4f));
            tag.transform.localRotation = Quaternion.Euler(0, 180, 0);
        }

        // A faceted mirror ball hanging above and behind Diddy's left side, turning slowly (MenuStage.shader mode 5 sparkles).
        private void MirrorBall(Material steel)
        {
            var root = new GameObject("Mirror ball").transform;
            root.SetParent(_root, false); root.localPosition = new Vector3(.9f, 2.5f, -2.3f);
            var rod = new MenuStageMeshes();
            rod.Beam(new Vector3(0, .33f, 0), new Vector3(0, 3.5f, 0), .018f);
            Static("Rod", rod.ToMesh("Menu ball rod"), steel, root);
            var points = new List<Vector2>(); int rings = _phone ? 8 : 14;
            for (int i = 0; i <= rings; i++) { float a = Mathf.Lerp(-90f, 90f, i / (float)rings) * Mathf.Deg2Rad; points.Add(new Vector2(Mathf.Cos(a), Mathf.Sin(a))); }
            var sphere = new MenuStageMeshes();
            sphere.Lathe(points, _phone ? 18 : 28, true, Vector3.zero, Vector3.one * .34f, Quaternion.identity);
            _ball = Static("Ball", sphere.ToMesh("Menu mirror ball"), Mat(5, Color.white * 1.1f), root).transform;
            Part(PrimitiveType.Quad, "Ball halo", new Vector3(0, 0, .1f), new Vector3(0, 180, 0), new Vector3(1.9f, 1.9f, 1), Mat(2, new Color(1f, .8f, .9f) * .35f, additive: true), root);
        }

        // A red carpet with gold edging running in to the riser from the front left, where it stays in frame (straight on from
        // the camera it would sit below the bottom edge).
        private void Carpet()
        {
            const float yaw = 63f, length = 3.2f, width = 1.4f, centre = RiserRadius + .15f + length * .5f - .1f;
            var turn = Quaternion.Euler(0, yaw, 0);
            Vector3 along = turn * Vector3.forward, across = turn * Vector3.right;
            Vector3 middle = along * centre;
            var pile = new MenuStageMeshes();
            pile.Box(middle + Vector3.up * .008f, turn, new Vector3(width, .016f, length), .005f);
            Static("Red carpet", pile.ToMesh("Menu red carpet"), Lit(new Color(.42f, .03f, .07f), .2f, 0f, new Color(.1f, .005f, .015f)));
            var trim = new MenuStageMeshes();
            trim.Box(middle + across * (width * .5f) + Vector3.up * .013f, turn, new Vector3(.045f, .026f, length), .008f);
            trim.Box(middle - across * (width * .5f) + Vector3.up * .013f, turn, new Vector3(.045f, .026f, length), .008f);
            Static("Carpet trim", trim.ToMesh("Menu carpet trim"), Lit(new Color(.9f, .68f, .22f), .6f, .5f, new Color(.3f, .2f, .05f)));
            if (!_phone) Stanchions(yaw, length, width, centre);   // on a phone the button tiles sit over this corner
        }

        // Gold stanchions with red velvet rope along both edges of the runner: the VIP line.
        private void Stanchions(float yaw, float length, float width, float centre)
        {
            var turn = Quaternion.Euler(0, yaw, 0);
            Vector3 along = turn * Vector3.forward, across = turn * Vector3.right;
            var post = new MenuStageMeshes();
            var posts = new MenuStageMeshes();
            var ropes = new MenuStageMeshes();
            var profile = new List<Vector2>
            {
                new Vector2(0, 0), new Vector2(.13f, 0), new Vector2(.13f, .02f), new Vector2(.10f, .04f), new Vector2(.035f, .055f), new Vector2(.03f, .74f),
                new Vector2(.05f, .76f), new Vector2(.05f, .79f), new Vector2(.04f, .83f), new Vector2(.02f, .855f), new Vector2(0, .862f),
            };
            float start = centre - length * .5f + .35f, step = .85f;
            const float top = .70f;
            foreach (float side in new[] { 1f })   // the far side only: the near rope would cut across the sign
            {
                var anchors = new List<Vector3>();
                for (int i = 0; i < 3; i++) anchors.Add(along * (start + step * i) + across * (side * (width * .5f + .1f)));
                foreach (var a in anchors) posts.Lathe(profile, _phone ? 12 : 18, true, a, Vector3.one, Quaternion.identity);
                for (int i = 0; i < 2; i++)
                {
                    var path = new List<Vector3>();
                    for (int k = 0; k <= 8; k++)
                    {
                        float t = k / 8f, sag = .13f * (1f - (2f * t - 1f) * (2f * t - 1f));
                        path.Add(Vector3.Lerp(anchors[i], anchors[i + 1], t) + Vector3.up * (top - sag));
                    }
                    ropes.Tube(path, false, .022f, 8, across);
                }
            }
            Static("Stanchion posts", posts.ToMesh("Menu stanchion posts"), Lit(new Color(.9f, .68f, .22f), .7f, .6f, new Color(.28f, .2f, .05f)));
            Static("Velvet rope", ropes.ToMesh("Menu velvet rope"), Lit(new Color(.55f, .04f, .1f), .3f, 0f, new Color(.12f, .005f, .02f)));
        }

        // Dust and haze motes drifting in the beams.
        private void Dust()
        {
            var go = new GameObject("Dust motes", typeof(ParticleSystem));
            go.transform.SetParent(_root, false); go.transform.localPosition = new Vector3(0, 1.6f, -.5f);
            var ps = go.GetComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.duration = 10; main.loop = true; main.prewarm = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(7f, 11f);
            main.startSpeed = 0; main.gravityModifier = 0;
            main.startSize = new ParticleSystem.MinMaxCurve(.03f, .075f);
            main.startColor = new Color(1f, .92f, .85f, .65f);
            main.maxParticles = _phone ? 40 : 110;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            var emission = ps.emission; emission.rateOverTime = _phone ? 5 : 12;
            var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Box; shape.scale = new Vector3(7f, 3.2f, 5f);
            var velocity = ps.velocityOverLifetime; velocity.enabled = true; velocity.space = ParticleSystemSimulationSpace.Local;
            velocity.x = new ParticleSystem.MinMaxCurve(-.08f, .08f); velocity.y = new ParticleSystem.MinMaxCurve(.02f, .09f); velocity.z = new ParticleSystem.MinMaxCurve(-.06f, .06f);
            var fade = ps.colorOverLifetime; fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .2f), new GradientAlphaKey(1, .8f), new GradientAlphaKey(0, 1) });
            fade.color = gradient;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.sharedMaterial = Mat(2, Color.white * .55f, additive: true);
            renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
            ps.Play();
        }

        private static List<Vector2> UnitSphere(int rings)
        {
            var points = new List<Vector2>();
            for (int i = 0; i <= rings; i++) { float a = Mathf.Lerp(-90f, 90f, i / (float)rings) * Mathf.Deg2Rad; points.Add(new Vector2(Mathf.Cos(a), Mathf.Sin(a))); }
            return points;
        }

        // A giant wet-floor sign, knocked slightly crooked, standing in an oil puddle on the VIP carpet.
        private void WetFloor()
        {
            const float yaw = 63f;
            // The sign stands at the front left of the stage: clear of the options panel (which dims the far end of the
            // runner) and of Diddy.
            Vector3 spot = new Vector3(.95f, 0, 1.5f), signSpot = new Vector3(1.0f, 0, 1.45f);
            var puddle = new MenuStageMeshes();
            puddle.Lathe(new List<Vector2> { new Vector2(.7f, .022f), new Vector2(0, .022f) }, _phone ? 20 : 32, false, spot, new Vector3(1f, 1f, 1.25f), Quaternion.Euler(0, yaw, 0));
            Static("Oil puddle", puddle.ToMesh("Menu oil puddle"), Lit(new Color(.95f, .38f, .42f), 1f, .3f, new Color(.3f, .08f, .12f)));

            var sign = new GameObject("Wet floor sign").transform;
            sign.SetParent(_root, false); sign.localPosition = signSpot; sign.localRotation = Quaternion.Euler(0, -8, 6); sign.localScale = Vector3.one * 1.35f;
            const float lean = 15.4f;
            var panels = new MenuStageMeshes();
            panels.Box(new Vector3(0, .31f, .085f), Quaternion.Euler(-lean, 0, 0), new Vector3(.36f, .64f, .02f), .008f);
            panels.Box(new Vector3(0, .31f, -.085f), Quaternion.Euler(lean, 0, 0), new Vector3(.36f, .64f, .02f), .008f);
            Static("Sign panels", panels.ToMesh("Menu wet floor sign"), Lit(new Color(1f, .82f, .05f), .5f, 0f, new Color(.8f, .58f, 0f)), sign);
            Quaternion tilt = Quaternion.Euler(-lean, 0, 0);
            var words = Text(sign, "CAUTION\nWET FLOOR", new Vector3(0, .2f, .14f), .0075f, new Color(.03f, .03f, .03f));
            words.transform.localRotation = tilt * Quaternion.Euler(0, 180, 0);

            // The pictogram: a little man discovering the problem.
            var icon = new GameObject("Slip icon").transform;
            icon.SetParent(sign, false); icon.localPosition = new Vector3(0, .5f, .054f); icon.localRotation = tilt;
            var man = new MenuStageMeshes();
            man.Lathe(UnitSphere(6), 10, true, new Vector3(-.05f, .05f, 0), Vector3.one * .03f, Quaternion.identity);
            man.Beam(new Vector3(-.03f, .03f, 0), new Vector3(.03f, -.02f, 0), .022f);
            man.Beam(new Vector3(-.03f, .03f, 0), new Vector3(-.095f, -.005f, 0), .018f);
            man.Beam(new Vector3(-.02f, .025f, 0), new Vector3(-.075f, .065f, 0), .018f);
            man.Beam(new Vector3(.03f, -.02f, 0), new Vector3(.095f, .035f, 0), .02f);
            man.Beam(new Vector3(.03f, -.02f, 0), new Vector3(.1f, -.05f, 0), .02f);
            man.Beam(new Vector3(-.12f, -.07f, 0), new Vector3(.14f, -.07f, 0), .012f);
            Static("Slip icon mesh", man.ToMesh("Menu slip icon"), Lit(new Color(.03f, .03f, .03f), .4f), icon);
        }

        // The NO PHONES sign: a bevelled backer, a rounded neon tube frame, lettering, a soft glow behind, and two rods up
        // into the dark.
        private void Sign(Material plastic, Material steel)
        {
            var sign = new GameObject("NO PHONES sign").transform;
            sign.SetParent(_root, false); sign.localPosition = new Vector3(-2.9f, 2.42f, -3.6f); sign.localRotation = Quaternion.Euler(0, 12, 0);
            var backer = new MenuStageMeshes();
            backer.Box(new Vector3(0, 0, -.06f), Quaternion.identity, new Vector3(2.75f, .95f, .06f), .02f);
            Static("Backer", backer.ToMesh("Menu sign backer"), plastic, sign);
            var rods = new MenuStageMeshes();
            rods.Beam(new Vector3(-1.1f, .47f, -.06f), new Vector3(-1.1f, 3.2f, -.06f), .014f);
            rods.Beam(new Vector3(1.1f, .47f, -.06f), new Vector3(1.1f, 3.2f, -.06f), .014f);
            Static("Rods", rods.ToMesh("Menu sign rods"), steel, sign);
            var neon = new MenuStageMeshes();
            neon.Tube(MenuStageMeshes.RoundedRect(1.27f, .42f, .15f, 6, -.012f), true, .016f, 8, Vector3.forward);
            Static("Neon tube", neon.ToMesh("Menu sign neon"), Pulse(new Color(1f, .25f, .7f) * 2f), sign);
            Part(PrimitiveType.Quad, "Sign glow", new Vector3(0, 0, -.14f), Vector3.zero, new Vector3(4.2f, 2.2f, 1), Mat(2, new Color(.9f, .15f, .6f) * .3f, additive: true), sign);
            var big = Text(sign, "NO PHONES", new Vector3(0, .1f, 0), .03f, new Color(1f, .42f, .8f) * 1.6f);
            big.transform.localRotation = Quaternion.Euler(0, 180, 0);
            var small = Text(sign, "WHAT HAPPENS AT THE PARTY…", new Vector3(0, -.26f, 0), .0125f, new Color(1f, .82f, .45f) * 1.3f);
            small.transform.localRotation = Quaternion.Euler(0, 180, 0);
        }

        private void Confetti()
        {
            var go = new GameObject("Confetti", typeof(ParticleSystem));
            go.transform.SetParent(_root, false); go.transform.localPosition = new Vector3(0, 5.2f, -.6f);
            var ps = go.GetComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.duration = 10; main.loop = true; main.prewarm = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(6f, 8f);
            main.startSpeed = 0; main.gravityModifier = .04f;
            main.startSize3D = true;
            main.startSizeX = new ParticleSystem.MinMaxCurve(.035f, .06f); main.startSizeY = new ParticleSystem.MinMaxCurve(.05f, .09f); main.startSizeZ = 1;
            main.startRotation3D = true;
            main.startRotationX = main.startRotationY = main.startRotationZ = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(new Color(1f, .8f, .35f), 0), new GradientColorKey(new Color(1f, .3f, .72f), .45f), new GradientColorKey(Color.white, .7f), new GradientColorKey(new Color(.3f, .9f, 1f), 1) },
                new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(1, 1) });
            main.startColor = new ParticleSystem.MinMaxGradient(gradient) { mode = ParticleSystemGradientMode.RandomColor };
            main.maxParticles = _phone ? 90 : 220;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            var emission = ps.emission; emission.rateOverTime = _phone ? 12 : 28;
            var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Box; shape.scale = new Vector3(6f, .1f, 3f);
            var velocity = ps.velocityOverLifetime; velocity.enabled = true; velocity.space = ParticleSystemSimulationSpace.Local;
            velocity.x = new ParticleSystem.MinMaxCurve(-.18f, .18f); velocity.y = new ParticleSystem.MinMaxCurve(-.55f, -.35f); velocity.z = new ParticleSystem.MinMaxCurve(-.1f, .1f);
            var spin = ps.rotationOverLifetime; spin.enabled = true; spin.separateAxes = true;
            spin.x = new ParticleSystem.MinMaxCurve(-4f, 4f); spin.y = new ParticleSystem.MinMaxCurve(-3f, 3f); spin.z = new ParticleSystem.MinMaxCurve(-2f, 2f);
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Mesh;
            renderer.mesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            var material = Mat(0, Color.white * 1.3f); material.SetFloat("_Cull", 0);
            renderer.sharedMaterial = material; renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
            ps.Play();
        }

        // ---- Helpers -----------------------------------------------------------------------------------------------

        private GameObject Part(PrimitiveType type, string name, Vector3 at, Vector3 euler, Vector3 scale, Material material, Transform parent = null)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent ? parent : _root, false);
            go.transform.localPosition = at; go.transform.localRotation = Quaternion.Euler(euler); go.transform.localScale = scale;
            var r = go.GetComponent<MeshRenderer>(); r.sharedMaterial = material; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return go;
        }

        private Material Mat(int mode, Color colour, Color? second = null, bool additive = false)
        {
            var m = new Material(stageShader) { name = "Menu stage " + mode };
            m.SetFloat("_Mode", mode); m.SetColor(ColorId, colour);
            if (second.HasValue) m.SetColor("_ColorB", second.Value);
            if (additive)
            {
                m.SetFloat("_SrcBlend", (float)BlendMode.One); m.SetFloat("_DstBlend", (float)BlendMode.One);
                m.SetFloat("_ZWrite", 0); m.SetFloat("_Cull", 0); m.renderQueue = (int)RenderQueue.Transparent;
            }
            _owned.Add(m);
            return m;
        }

        private Material PulsingGlow(Color colour) { var m = Mat(2, colour, additive: true); _pulsing.Add((m, colour)); return m; }

        private Material Pulse(Color colour) { var m = Mat(0, colour); _pulsing.Add((m, colour)); return m; }

        private GameObject Static(string name, Mesh mesh, Material material, Transform parent = null)
        {
            if (!_owned.Contains(mesh)) _owned.Add(mesh);
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent ? parent : _root, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.GetComponent<MeshRenderer>(); r.sharedMaterial = material; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return go;
        }

        private Material Lit(Color colour, float smoothness, float metallic = 0f, Color? emission = null)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (!shader) return Mat(0, colour);
            var m = new Material(shader) { name = "Menu prop" };
            m.SetColor("_BaseColor", colour); m.SetFloat("_Smoothness", smoothness); m.SetFloat("_Metallic", metallic);
            if (emission.HasValue) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", emission.Value); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None; }
            _owned.Add(m);
            return m;
        }

        private TextMesh Text(Transform parent, string text, Vector3 at, float size, Color colour, FontStyle style = FontStyle.Normal)
        {
            var go = new GameObject("Text " + text.Split('\n')[0], typeof(MeshRenderer), typeof(TextMesh));
            go.transform.SetParent(parent, false); go.transform.localPosition = at;
            var mesh = go.GetComponent<TextMesh>();
            var font = HollywoodUiTheme.DisplayFont ? HollywoodUiTheme.DisplayFont : UiFactory.DefaultFont;
            mesh.font = font; mesh.text = text; mesh.fontSize = 96; mesh.characterSize = size; mesh.fontStyle = style;
            mesh.anchor = TextAnchor.MiddleCenter; mesh.alignment = TextAlignment.Center; mesh.color = Color.white;
            if (font != null)
            {
                Material m;
                if (signShader) { m = new Material(signShader) { mainTexture = font.material.mainTexture }; m.SetColor(ColorId, colour); _owned.Add(m); }
                else m = font.material;
                go.GetComponent<MeshRenderer>().sharedMaterial = m;
            }
            return mesh;
        }

        /// <summary>An open cone hanging down from its tip (local origin), uv.y running 0 at the tip to 1 at the mouth.</summary>
        private static Mesh Cone(float length, float tipRadius, float mouthRadius, float start = 0f)
        {
            const int sides = 18;
            var vertices = new Vector3[(sides + 1) * 2]; var normals = new Vector3[vertices.Length]; var uv = new Vector2[vertices.Length];
            var triangles = new int[sides * 6];
            float slope = (mouthRadius - tipRadius) / length;
            for (int i = 0; i <= sides; i++)
            {
                float a = i / (float)sides * Mathf.PI * 2; var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                vertices[i * 2] = dir * tipRadius + Vector3.down * start; vertices[i * 2 + 1] = dir * mouthRadius + Vector3.down * (length + start);
                normals[i * 2] = normals[i * 2 + 1] = (dir + Vector3.up * slope).normalized;
                uv[i * 2] = new Vector2(i / (float)sides, 0); uv[i * 2 + 1] = new Vector2(i / (float)sides, 1);
            }
            for (int i = 0; i < sides; i++)
            {
                int a = i * 2, t = i * 6;
                triangles[t] = a; triangles[t + 1] = a + 2; triangles[t + 2] = a + 1;
                triangles[t + 3] = a + 1; triangles[t + 4] = a + 2; triangles[t + 5] = a + 3;
            }
            var mesh = new Mesh { name = "Menu beam cone", vertices = vertices, normals = normals, uv = uv, triangles = triangles };
            mesh.bounds = new Bounds(Vector3.down * (length * .5f + start), new Vector3(mouthRadius * 2, length, mouthRadius * 2) * 1.2f);
            return mesh;
        }
    }
}
