using System.Collections.Generic;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Motion;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ProjectHollywood.UI
{
    /// <summary>A visual-only club set. No network player, world lighting changes, or gameplay components are spawned.</summary>
    public sealed class SurvivorSelectionStage : MonoBehaviour
    {
        private const int PreviewLayer = 31;
        private const float Deck = .18f;
        private const float KeyBaseIntensity = 10.5f;
        private readonly List<Object> _owned = new List<Object>();
        private readonly List<(Light light, bool hadPreviewBit)> _maskedSceneLights = new List<(Light, bool)>();
        private readonly Dictionary<int, RenderTexture> _portraits = new Dictionary<int, RenderTexture>();
        private Transform _set, _turntable, _ball;
        private Camera _camera;
        private SurvivorLooks _looks;
        private MotionPack _pack;
        private MotionRigBinding _binding;
        private MotionClipData _idle, _gesture, _walk;
        private Quaternion[] _pose, _other;
        private CreatorSurvivor _own, _hunterOwn;
        private int _hunterSettle;
        private int _ownSettle;
        private GameObject _hunterVisual;
        private MotionPack _hunterPack;
        private MotionRigBinding _hunterBinding;
        private MotionClipData _hunterIdle, _hunterGesture, _hunterWalk;
        private Quaternion[] _hunterPose, _hunterOther;
        private Vector3 _hunterBasePos;
        private Quaternion _hunterBaseRot = Quaternion.identity;
        private float _hunterHeight = 1.92f;
        private RenderTexture _target;
        private Material _rim;
        private Light _key;
        private float _age, _gestureAt = float.NegativeInfinity, _yaw = -12, _zoom = 1, _pulse;
        private float _modelHeight = 1.85f;
        private bool _entrance, _still, _hadFog, _fogHidden;
        private int _width, _height;
        public bool HunterMode { get; private set; }
        public bool Ready => (_looks != null && _binding != null && _idle != null) || (HunterMode && _hunterBinding != null && _hunterIdle != null);
        public Camera PreviewCamera => _camera;
        public SurvivorLooks Looks => _looks;
        public RenderTexture Target => _target;
        private MotionClipData ActiveGesture => HunterMode ? _hunterGesture : _gesture;
        public bool Posing => !_still && ActiveGesture != null && _age - _gestureAt >= 0 && _age - _gestureAt < ActiveGesture.duration;
        public bool Still
        {
            get => _still;
            set
            {
                _still = value;
                if (value) { _entrance = false; _pulse = 0; }
                // Freeze just this set's materials; the main menu and the live match keep their own music timing.
                foreach (var item in _owned)
                    if (item is Material material && material.HasProperty("_FreezeTime")) material.SetFloat("_FreezeTime", value ? 0 : -1);
            }
        }

        public void Initialize()
        {
            _set = new GameObject("Survivor spotlight set").transform;
            _set.SetParent(transform, false);
            _set.localPosition = new Vector3(0, -5000, 0);
            _camera = new GameObject("Survivor preview camera").AddComponent<Camera>();
            _camera.transform.SetParent(_set, false);
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = new Color(.014f, .012f, .024f);
            _camera.cullingMask = 1 << PreviewLayer;
            _camera.nearClipPlane = .05f; _camera.farClipPlane = 28;
            _camera.depth = -20; _camera.allowHDR = true;
            var data = _camera.gameObject.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = false; data.renderShadows = false;
            data.volumeLayerMask = 0;
            BuildSet();
            MaskSceneDirectionalLights();
            // Even directional key on PreviewLayer prevents dark upper-body falloff in both dark lobbies and spot-limited mobile tiers.
            Directional("Stage key light", new Vector3(-.32f, -.25f, -.91f), new Color(1f, .94f, .88f), .72f);
            _key = Spot("Warm key", new Vector3(1.1f, 2.85f, 3f), new Vector3(0, 1.42f, 0), new Color(1f, .89f, .78f), KeyBaseIntensity, 72);
            Spot("Soft face fill", new Vector3(-1.6f, 1.75f, 2.45f), new Vector3(0, 1.45f, 0), new Color(.76f, .84f, 1f), 5.2f, 78);
            Spot("Pink rim", new Vector3(1.8f, 2.35f, -1.6f), new Vector3(0, 1.35f, 0), new Color(1f, .22f, .56f), 6.5f, 72);
            Spot("Teal rim", new Vector3(-1.8f, 2.25f, -1.4f), new Vector3(0, 1.35f, 0), new Color(.16f, .80f, 1f), 6.5f, 72);
            RenderPipelineManager.beginCameraRendering += BeginStageRender;
            RenderPipelineManager.endCameraRendering += EndStageRender;
            _turntable = new GameObject("Survivor turntable").transform;
            _turntable.SetParent(_set, false);
            var prefab = GameConfig.Instance.survivorPreviewPrefab;
            if (prefab != null)
            {
                var visual = Instantiate(prefab, _turntable, false);
                visual.name = "Live survivor preview";
                visual.transform.localPosition = Vector3.zero;
                _looks = visual.GetComponent<SurvivorLooks>();
                foreach (var animator in visual.GetComponentsInChildren<Animator>(true)) animator.enabled = false;
                foreach (var animation in visual.GetComponentsInChildren<Animation>(true)) animation.enabled = false;
                foreach (var renderer in visual.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    renderer.updateWhenOffscreen = true; renderer.shadowCastingMode = ShadowCastingMode.Off;
                    renderer.lightProbeUsage = LightProbeUsage.Off; renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                }
            }
            BuildHunterPreview();
            foreach (var child in _set.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = PreviewLayer;
            Resize();
            Select(Progression.PlayerProgress.PlayableSurvivor);
        }

        private void BuildHunterPreview()
        {
            GameObject source = MainMenuStage.Instance != null && MainMenuStage.Instance.diddy != null
                ? MainMenuStage.Instance.diddy
                : Unity.Netcode.NetworkManager.Singleton != null && Unity.Netcode.NetworkManager.Singleton.NetworkConfig != null && Unity.Netcode.NetworkManager.Singleton.NetworkConfig.PlayerPrefab != null
                    ? Unity.Netcode.NetworkManager.Singleton.NetworkConfig.PlayerPrefab.GetComponent<NetworkPlayerCharacter>()?.hunterVisualRoot
                    : null;
            if (source == null) return;
            _hunterVisual = Instantiate(source, _turntable, false);
            _hunterVisual.name = "Live hunter preview";
            _hunterVisual.transform.localPosition = Vector3.zero;
            _hunterVisual.transform.localRotation = Quaternion.identity;
            _hunterVisual.transform.localScale = Vector3.one;
            foreach (var b in _hunterVisual.GetComponentsInChildren<Behaviour>(true))
                if (b is Animator || b is Animation || b is RecoveredCharacterAnimation) b.enabled = false;
            RecoveredHunterWeights.Ensure(_hunterVisual);
            foreach (var info in _hunterVisual.GetComponentsInChildren<RecoveredModelInfo>(true))
            {
                var r = info.GetComponent<SkinnedMeshRenderer>();
                if (!r || info.materialSlots == null) continue;
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length && i < info.materialSlots.Length; i++)
                    if (info.materialSlots[i] == "Axe") mats[i] = WeaponModelFactory.Material("Hidden");
                r.sharedMaterials = mats;
            }
            foreach (var renderer in _hunterVisual.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                renderer.updateWhenOffscreen = true; renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.lightProbeUsage = LightProbeUsage.Off; renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            }
            _hunterPack = MotionPack.Load(MainMenuStage.DancePack) ?? MotionPack.Load("Hunter");
            if (_hunterPack == null) { _hunterVisual.SetActive(false); return; }
            _hunterBinding = MotionRigBinding.Bind(_hunterVisual, _hunterPack);
            if (_hunterBinding == null) { _hunterVisual.SetActive(false); return; }
            _hunterPose = new Quaternion[_hunterPack.bones.Length];
            _hunterOther = new Quaternion[_hunterPose.Length];
            _hunterIdle = _hunterPack.Get("menu_dance_groove") ?? _hunterPack.Get("idle");
            _hunterGesture = _hunterPack.Get("menu_dance_bounce") ?? _hunterPack.Get("emote_silly_dance") ?? _hunterIdle;
            _hunterWalk = _hunterPack.Get("menu_dance_step") ?? _hunterIdle;
            if (_hunterIdle != null)
            {
                _hunterPack.Sample(_hunterIdle, 0f, _hunterPose, out var pelvis);
                _hunterBinding.Apply(_hunterPose, pelvis, 1f);
            }
            var bones = new Dictionary<string, Transform>();
            foreach (var t in _hunterVisual.GetComponentsInChildren<Transform>(true))
                if (!bones.ContainsKey(t.name)) bones[t.name] = t;
            if (bones.TryGetValue("thigh_l", out var thighL) && bones.TryGetValue("thigh_r", out var thighR) &&
                bones.TryGetValue("head", out var head) && bones.TryGetValue("pelvis", out var pel))
            {
                Vector3 right = _turntable.InverseTransformDirection(thighR.position - thighL.position);
                Vector3 up = _turntable.InverseTransformDirection(head.position - pel.position);
                Vector3 fwd = Vector3.ProjectOnPlane(Vector3.Cross(right, up), Vector3.up);
                if (fwd.sqrMagnitude > 1e-4f)
                    _hunterBaseRot = Quaternion.FromToRotation(fwd.normalized, Vector3.forward);
            }
            _hunterVisual.transform.localRotation = _hunterBaseRot;
            float floor = float.MaxValue;
            foreach (string n in new[] { "foot_l", "foot_r", "ball_l", "ball_r" })
                if (bones.TryGetValue(n, out var ft)) floor = Mathf.Min(floor, _turntable.InverseTransformPoint(ft.position).y);
            Vector3 pelLocal = bones.TryGetValue("pelvis", out var pBone) ? _turntable.InverseTransformPoint(pBone.position) : Vector3.zero;
            _hunterBasePos = new Vector3(-pelLocal.x, floor < float.MaxValue ? -floor : 0f, -pelLocal.z);
            _hunterVisual.transform.localPosition = _hunterBasePos;
            if (bones.TryGetValue("head", out var hBone))
                _hunterHeight = Mathf.Clamp(_turntable.InverseTransformPoint(hBone.position).y + .24f, 1.65f, 2.2f);
            _hunterVisual.SetActive(false);
        }

        public void SetHunterMode(bool hunter)
        {
            if (hunter && (_hunterVisual == null || _hunterBinding == null || _hunterIdle == null)) hunter = false;
            if (HunterMode == hunter && (_hunterVisual == null || _hunterVisual.activeSelf == hunter)) return;
            HunterMode = hunter;
            if (_looks != null) _looks.gameObject.SetActive(!hunter);
            if (_hunterVisual != null) _hunterVisual.SetActive(hunter);
            if (hunter && _hunterOwn == null) { _hunterOwn = HunterCharacter.Dress(_hunterVisual); _hunterSettle = 60; }
            if (_hunterOwn != null) _hunterOwn.Drive();   // shown or hidden at once: a portrait may be drawn this frame
            _age = 0; _gestureAt = float.NegativeInfinity; _yaw = -12; _zoom = 1; _entrance = true;
            Animate(0);
            Frame();
        }

        /// <summary>One of the player's created characters, moved by this survivor's animations.</summary>
        public void SelectOwn(int survivor, SlopCreator.Characters.CharacterRecipe recipe)
        {
            Select(survivor);
            if (_looks == null || _binding == null || recipe == null || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            _own = CreatorSurvivor.Wear(_looks.gameObject, recipe);
            _ownSettle = 60;
        }

        /// <summary>The created character on the stage, or null.</summary>
        public CreatorSurvivor Own => _own;

        private void ClearOwn()
        {
            if (_own != null) _own.Remove();
            _own = null;
        }

        public void Select(int index)
        {
            if (HunterMode) SetHunterMode(false);
            ClearOwn();
            if (_looks == null) return;
            // Match by stable key rather than assuming prefab and UI indices will always agree.
            int look = System.Array.FindIndex(_looks.looks, item => item.key == SurvivorCharacters.Key(index));
            _binding = null;
            if (look < 0) return;
            _looks.Apply(look, true);
            _looks.lodGroup?.ForceLOD(PhoneHudLayout.Compact ? 1 : 0);
            _pack = MotionPack.Load(_looks.PackName);
            _binding = MotionRigBinding.Bind(_looks.gameObject, _pack);
            if (_binding == null) return;
            _pose = new Quaternion[_pack.bones.Length]; _other = new Quaternion[_pose.Length];
            _idle = _pack.Get("idle"); _walk = _pack.Get("walk_f") ?? _idle;
            string[] gestures = { "emote_shrug", "emote_taunt", "emote_clap", "emote_victory" };
            _gesture = _pack.Get(gestures[SurvivorCharacters.Wrap(index) % gestures.Length]) ?? _idle;
            _age = 0; _gestureAt = float.NegativeInfinity; _yaw = -12; _zoom = 1; _entrance = true;
            Animate(0);
            if (_looks.HeadBone != null)
                _modelHeight = Mathf.Clamp(_looks.HeadBone.position.y - _turntable.position.y + .22f, 1.5f, 2.2f);
            Frame();
        }

        public void Pose() { _gestureAt = _age; _entrance = false; }
        public void Idle() { _gestureAt = float.NegativeInfinity; _entrance = false; }
        public void Celebrate() { Pose(); if (!_still) _pulse = 1; }
        public void Orbit(float degrees) { if (Finite(degrees)) _yaw = Mathf.Repeat(_yaw + Mathf.Clamp(degrees, -360, 360) + 180, 360) - 180; }
        public void Zoom(float amount) { if (Finite(amount)) _zoom = Mathf.Clamp(_zoom + amount, .88f, 1.14f); }
        public void ResetView() { _yaw = -12; _zoom = 1; }
        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        public void StopRendering()
        {
            enabled = false;
            if (_camera != null) _camera.enabled = false;
            RestoreSceneRenderState();
        }

        public RenderTexture Portrait(int index)
        {
            if (_portraits.TryGetValue(index, out var portrait)) return portrait;
            portrait = new RenderTexture(224, 224, 24, RenderTextureFormat.ARGB32) { name = "Survivor portrait " + index, antiAliasing = 2 };
            portrait.Create(); _owned.Add(portrait); _portraits.Add(index, portrait);
            bool wasHunter = HunterMode;
            Select(index);
            if (_looks != null && _binding != null && _idle != null && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
            {
                // Render once, into a GPU texture, then restore the same camera for the full-body live view.
                _pack.Sample(_idle, .4f, _pose, out var pelvis); _binding.Apply(_pose, pelvis, 1);
                _turntable.localPosition = Vector3.up * Deck;
                _turntable.localRotation = Quaternion.identity;
                Vector3 face = _looks.HeadBone ? _looks.HeadBone.position + Vector3.up * .04f : _set.position + Vector3.up * 1.7f;
                _camera.orthographic = true; _camera.orthographicSize = .27f; _camera.aspect = 1;
                _camera.transform.SetPositionAndRotation(face + Vector3.forward * 2, Quaternion.Euler(0, 180, 0));
                _camera.targetTexture = portrait;
                RenderPipeline.SubmitRenderRequest(_camera, new RenderPipeline.StandardRequest { destination = portrait });
                _camera.orthographic = false; _camera.targetTexture = _target;
            }
            if (wasHunter) SetHunterMode(true);
            return portrait;
        }

        public void Resize()
        {
            Resize(Screen.width, Screen.height);
        }

        public void Resize(int viewWidth, int viewHeight)
        {
            int width = Mathf.Clamp(viewWidth, PhoneHudLayout.Compact ? 640 : 1280, PhoneHudLayout.Compact ? 1280 : 1920);
            int height = Mathf.Max(256, Mathf.RoundToInt(width * Mathf.Max(1, viewHeight) / (float)Mathf.Max(1, viewWidth)));
            if (height > 1440) { width = Mathf.Max(256, Mathf.RoundToInt(width * 1440f / height)); height = 1440; }
            if (_target != null && width == _width && height == _height) return;
            if (_target != null) { _camera.targetTexture = null; _target.Release(); _owned.Remove(_target); Destroy(_target); }
            _width = width; _height = height;
            _target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { name = "Live survivor stage", antiAliasing = 2 };
            _target.Create(); _owned.Add(_target); _camera.targetTexture = _target;
            Frame();
        }

        private void LateUpdate()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, .05f);
            _age += dt; _pulse = Mathf.MoveTowards(_pulse, 0, dt * 2);
            Animate(dt); Frame();
            // Parts that join the created character after it spawned (hair strands) belong on the stage's layer too.
            if (_own != null && _ownSettle > 0 && _ownSettle-- % 10 == 0)
                foreach (var part in _own.GetComponentsInChildren<Transform>(true)) part.gameObject.layer = PreviewLayer;
            if (_hunterOwn != null && _hunterSettle > 0 && _hunterSettle-- % 10 == 0)
                foreach (var part in _hunterOwn.GetComponentsInChildren<Transform>(true)) part.gameObject.layer = PreviewLayer;
            if (_ball != null && !_still) _ball.Rotate(0, dt * 8, 0, Space.Self);
            Color rimColor = HunterMode ? new Color(.98f, .80f, .38f) : new Color(1f, .18f, .54f);
            if (_rim != null) _rim.SetColor("_Color", rimColor * (1.25f + _pulse));
            if (_key != null) _key.intensity = KeyBaseIntensity * (_still ? 1 : Mathf.Lerp(.78f, 1, Mathf.SmoothStep(0, 1, _age / .7f))) + _pulse * 3f;
        }

        private void Animate(float dt)
        {
            if (!Ready) return;
            float enter = _entrance && !_still ? Mathf.SmoothStep(0, 1, _age / .7f) : 1;
            _turntable.localPosition = new Vector3(0, Deck, Mathf.Lerp(-.32f, 0, enter));
            _turntable.localRotation = Quaternion.Euler(0, _yaw, 0);
            float time = _still ? .4f : _age;
            if (HunterMode && _hunterBinding != null && _hunterIdle != null)
            {
                float tIdle = _hunterIdle.loop ? Mathf.Repeat(time, Mathf.Max(.01f, _hunterIdle.duration)) : time;
                _hunterPack.Sample(_hunterIdle, tIdle, _hunterPose, out var hPelvis);
                float gTime = _age - _gestureAt;
                if (!_still && _hunterGesture != null && gTime >= 0 && gTime < _hunterGesture.duration)
                {
                    float w = Mathf.Min(Mathf.Clamp01(gTime / .18f), Mathf.Clamp01((_hunterGesture.duration - gTime) / .3f));
                    _hunterPack.Sample(_hunterGesture, gTime, _hunterOther, out var hp);
                    for (int i = 0; i < _hunterPose.Length; i++) _hunterPose[i] = Quaternion.Slerp(_hunterPose[i], _hunterOther[i], w);
                    hPelvis = Vector3.Lerp(hPelvis, hp, w);
                }
                _hunterBinding.Apply(_hunterPose, hPelvis, 1f);
                _hunterVisual.transform.localPosition = _hunterBasePos;
                _hunterVisual.transform.localRotation = _hunterBaseRot;
                return;
            }
            _pack.Sample(_idle, time, _pose, out var pelvis);
            if (_entrance && !_still && _age < .85f)
            {
                float weight = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.3f, .85f, _age));
                _pack.Sample(_walk, _age, _other, out var p); Blend(weight, ref pelvis, p);
            }
            float gestureTime = _age - _gestureAt;
            if (!_still && gestureTime >= 0 && gestureTime < _gesture.duration)
            {
                float weight = Mathf.Min(Mathf.Clamp01(gestureTime / .18f), Mathf.Clamp01((_gesture.duration - gestureTime) / .3f));
                _pack.Sample(_gesture, gestureTime, _other, out var p); Blend(weight, ref pelvis, p);
            }
            _binding.Apply(_pose, pelvis, 1);
        }

        private void Blend(float weight, ref Vector3 pelvis, Vector3 otherPelvis)
        {
            for (int i = 0; i < _pose.Length; i++) _pose[i] = Quaternion.Slerp(_pose[i], _other[i], weight);
            pelvis = Vector3.Lerp(pelvis, otherPelvis, weight);
        }

        private void Frame()
        {
            if (_camera == null) return;
            float aspect = _target != null ? (float)_target.width / _target.height : 16f / 9;
            bool portrait = aspect < 1.25f;
            _camera.aspect = aspect;
            float fov = 31, distance = (portrait ? 6.5f : 6f) / _zoom;
            float reveal = _still ? 1 : Mathf.SmoothStep(0, 1, _age / .85f);
            distance += (1 - reveal) * .3f;
            // Hero center and feet stay above the portrait rail, clear of the information panel.
            float screenX = portrait ? .68f : .645f;
            float halfWidth = Mathf.Tan(fov * .5f * Mathf.Deg2Rad) * aspect * distance;
            // Keep the head below the header and the feet above the controls, including maximum zoom and short screens.
            float heightModel = HunterMode ? _hunterHeight : _modelHeight;
            distance = Mathf.Max(distance, heightModel / (.54f * 2 * Mathf.Tan(fov * .5f * Mathf.Deg2Rad)));
            halfWidth = Mathf.Tan(fov * .5f * Mathf.Deg2Rad) * aspect * distance;
            float offset = (screenX - .5f) * 2 * halfWidth;
            float verticalSpan = halfWidth * 2 / aspect;
            Vector3 at = new Vector3(offset, Deck + verticalSpan * .15f, distance);
            _camera.fieldOfView = fov;
            _camera.transform.localPosition = at;
            _camera.transform.localRotation = Quaternion.Euler(0, 180, 0);
        }

        private Material Mat(int mode, Color color, bool additive = false)
        {
            var mat = new Material(Shader.Find("ProjectHollywood/Menu stage")); _owned.Add(mat);
            mat.SetFloat("_Mode", mode); mat.SetColor("_Color", color);
            if (additive) { mat.SetFloat("_DstBlend", 1); mat.SetFloat("_ZWrite", 0); mat.SetFloat("_Cull", 0); mat.renderQueue = 3000; }
            return mat;
        }

        private Material Lit(Color color, float metallic = 0)
        {
            var mat = new Material(Shader.Find("Universal Render Pipeline/Lit")); _owned.Add(mat);
            mat.SetColor("_BaseColor", color); mat.SetFloat("_Smoothness", .55f); mat.SetFloat("_Metallic", metallic);
            return mat;
        }

        private GameObject Part(PrimitiveType type, string name, Vector3 at, Vector3 scale, Material material, Vector3 rotation = default)
        {
            var go = GameObject.CreatePrimitive(type); go.name = name; go.transform.SetParent(_set, false);
            go.transform.localPosition = at; go.transform.localScale = scale; go.transform.localEulerAngles = rotation;
            go.layer = PreviewLayer;
            var collider = go.GetComponent<Collider>(); if (collider != null) { collider.enabled = false; Destroy(collider); }
            var renderer = go.GetComponent<Renderer>(); renderer.sharedMaterial = material; renderer.shadowCastingMode = ShadowCastingMode.Off;
            return go;
        }

        private void Mesh(string name, MenuStageMeshes mesh, Material material)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer)); go.layer = PreviewLayer;
            go.transform.SetParent(_set, false); var built = mesh.ToMesh(name); _owned.Add(built);
            go.GetComponent<MeshFilter>().sharedMesh = built;
            var renderer = go.GetComponent<MeshRenderer>(); renderer.sharedMaterial = material; renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        private Light Spot(string name, Vector3 at, Vector3 toward, Color color, float power, float angle)
        {
            var light = new GameObject(name).AddComponent<Light>(); light.transform.SetParent(_set, false);
            light.transform.localPosition = at; light.transform.localRotation = Quaternion.LookRotation(toward - at);
            light.type = LightType.Spot; light.color = color; light.intensity = power; light.range = 10;
            light.spotAngle = angle; light.innerSpotAngle = angle * .65f; light.cullingMask = 1 << PreviewLayer; light.shadows = LightShadows.None;
            return light;
        }

        private Light Directional(string name, Vector3 forward, Color color, float power)
        {
            var light = new GameObject(name).AddComponent<Light>(); light.transform.SetParent(_set, false);
            light.transform.localRotation = Quaternion.LookRotation(forward.normalized, Vector3.up);
            light.type = LightType.Directional; light.color = color; light.intensity = power;
            light.cullingMask = 1 << PreviewLayer; light.shadows = LightShadows.None;
            return light;
        }

        private void MaskSceneDirectionalLights()
        {
            int previewMask = 1 << PreviewLayer;
            foreach (var light in FindObjectsByType<Light>(FindObjectsInactive.Include))
            {
                if (light == null || light.type != LightType.Directional || light.transform.IsChildOf(_set)) continue;
                bool hadBit = (light.cullingMask & previewMask) != 0;
                if (!hadBit) continue;
                _maskedSceneLights.Add((light, true));
                light.cullingMask &= ~previewMask;
            }
        }

        private void BeginStageRender(ScriptableRenderContext context, Camera camera)
        {
            if (camera != _camera) return;
            _hadFog = RenderSettings.fog;
            _fogHidden = _hadFog;
            if (_fogHidden) RenderSettings.fog = false;
        }

        private void EndStageRender(ScriptableRenderContext context, Camera camera)
        {
            if (camera != _camera || !_fogHidden) return;
            RenderSettings.fog = _hadFog;
            _fogHidden = false;
        }

        private void RestoreSceneRenderState()
        {
            RenderPipelineManager.beginCameraRendering -= BeginStageRender;
            RenderPipelineManager.endCameraRendering -= EndStageRender;
            if (_fogHidden) { RenderSettings.fog = _hadFog; _fogHidden = false; }
            int previewMask = 1 << PreviewLayer;
            foreach (var entry in _maskedSceneLights)
                if (entry.light != null && entry.hadPreviewBit) entry.light.cullingMask |= previewMask;
            _maskedSceneLights.Clear();
        }

        private void BuildSet()
        {
            var dark = Lit(new Color(.035f, .032f, .048f), .25f);
            var floor = Mat(4, Color.white * .45f); floor.SetColor("_ColorB", new Color(.24f, .04f, .17f));
            Part(PrimitiveType.Quad, "Club tiles", new Vector3(0, -.025f, 0), new Vector3(18, 18, 1), floor, new Vector3(90, 0, 0));
            Part(PrimitiveType.Cylinder, "Lower riser", new Vector3(0, .035f, 0), new Vector3(2.9f, .035f, 2.9f), dark);
            Part(PrimitiveType.Cylinder, "Spotlight deck", new Vector3(0, .125f, 0), new Vector3(2.55f, .055f, 2.55f), dark);
            var shadow = Mat(6, new Color(0, 0, 0, .8f));
            shadow.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); shadow.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            shadow.SetFloat("_ZWrite", 0); shadow.renderQueue = 2990;
            Part(PrimitiveType.Quad, "Survivor contact shadow", new Vector3(0, Deck + .002f, 0), new Vector3(1.4f, 1.1f, 1), shadow, new Vector3(90, 0, 0));
            _rim = Mat(0, new Color(1, .22f, .58f) * 1.25f);
            var rings = new MenuStageMeshes();
            foreach (var ring in new[] { new Vector2(1.27f, .182f), new Vector2(1.44f, .072f) })
            {
                var points = new List<Vector3>();
                for (int i = 0; i < 64; i++) { float a = i * Mathf.PI * 2 / 64; points.Add(new Vector3(Mathf.Cos(a) * ring.x, ring.y, Mathf.Sin(a) * ring.x)); }
                rings.Tube(points, true, .012f, 5, Vector3.up);
            }
            Mesh("Neon stage rings", rings, _rim);
            Part(PrimitiveType.Quad, "LED backdrop", new Vector3(0, 2.5f, -4), new Vector3(13, 5, 1), Mat(3, Color.white * .065f), new Vector3(0, 180, 0));
            Part(PrimitiveType.Quad, "Pink atmosphere", new Vector3(1.5f, 1.9f, -2), new Vector3(4, 4, 1), Mat(2, new Color(.24f, .018f, .10f), true), new Vector3(0, 180, 0));
            Part(PrimitiveType.Quad, "Teal atmosphere", new Vector3(-1.6f, 2.2f, -2.4f), new Vector3(4, 4, 1), Mat(2, new Color(.02f, .12f, .16f), true), new Vector3(0, 180, 0));
            var speaker = Lit(new Color(.016f, .018f, .026f));
            speaker.SetFloat("_Smoothness", .25f);
            var cone = Lit(new Color(.06f, .065f, .085f)); var teal = Mat(0, new Color(.06f, .34f, .4f));
            foreach (float x in new[] { -2.6f, 2.6f })
            {
                Part(PrimitiveType.Cube, "Speaker cabinet", new Vector3(x, .85f, -1.9f), new Vector3(.68f, 1.7f, .5f), speaker);
                foreach (float y in new[] { .45f, 1.15f })
                {
                    Part(PrimitiveType.Cylinder, "Speaker rim", new Vector3(x, y, -1.63f), new Vector3(.48f, .018f, .48f), teal, new Vector3(90, 0, 0));
                    Part(PrimitiveType.Cylinder, "Speaker cone", new Vector3(x, y, -1.60f), new Vector3(.43f, .018f, .43f), cone, new Vector3(90, 0, 0));
                }
            }
            _ball = Part(PrimitiveType.Sphere, "Disco ball", new Vector3(1.6f, 2.65f, -2.3f), Vector3.one * .34f, Mat(5, Color.white * .7f)).transform;
            var gold = Lit(new Color(.64f, .43f, .13f), .65f); var velvet = Lit(new Color(.24f, .018f, .045f));
            var goldRings = new MenuStageMeshes();
            foreach (var gr in new[] { new Vector2(1.46f, .068f), new Vector2(1.28f, .178f) })
            {
                var pts = new List<Vector3>();
                for (int i = 0; i < 64; i++) { float a = i * Mathf.PI * 2 / 64; pts.Add(new Vector3(Mathf.Cos(a) * gr.x, gr.y, Mathf.Sin(a) * gr.x)); }
                goldRings.Tube(pts, true, .009f, 5, Vector3.up);
            }
            Mesh("Gold deck trim", goldRings, gold);
            foreach (float side in new[] { -1f, 1f })
            {
                Part(PrimitiveType.Cylinder, "Neon light pillar", new Vector3(side * 2.98f, .86f, -1.88f), new Vector3(.024f, .84f, .024f), side < 0 ? teal : _rim);
                Part(PrimitiveType.Cylinder, "Pillar base cap", new Vector3(side * 2.98f, .02f, -1.88f), new Vector3(.12f, .02f, .12f), gold);
                Part(PrimitiveType.Sphere, "Pillar top finial", new Vector3(side * 2.98f, 1.72f, -1.88f), Vector3.one * .07f, gold);
                var rope = new MenuStageMeshes(); var points = new List<Vector3>();
                for (int i = 0; i <= 12; i++) { float t = i / 12f; points.Add(new Vector3(side * 1.9f, .62f - Mathf.Sin(t * Mathf.PI) * .12f, -.9f + t * 1.4f)); }
                rope.Tube(points, false, .025f, 6, Vector3.up); Mesh("Velvet rope", rope, velvet);
                foreach (float z in new[] { -.9f, .5f })
                {
                    Part(PrimitiveType.Cylinder, "Brass post", new Vector3(side * 1.9f, .32f, z), new Vector3(.055f, .32f, .055f), gold);
                    Part(PrimitiveType.Sphere, "Brass finial", new Vector3(side * 1.9f, .67f, z), Vector3.one * .12f, gold);
                    Part(PrimitiveType.Cylinder, "Post base", new Vector3(side * 1.9f, .02f, z), new Vector3(.25f, .02f, .25f), gold);
                }
            }
        }

        private void OnDestroy()
        {
            ClearOwn();
            RestoreSceneRenderState();
            if (_camera != null) { _camera.enabled = false; _camera.targetTexture = null; }
            foreach (var owned in _owned)
            {
                if (owned is RenderTexture texture) texture.Release();
                if (owned != null) Destroy(owned);
            }
        }
    }
}
