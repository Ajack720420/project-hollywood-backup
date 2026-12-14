using SlopCreator.Characters;
using UnityEngine;
using UnityEngine.UIElements;
#if ENABLE_INPUT_SYSTEM && SLOP_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace SlopCreator.CharacterCreator
{
    public enum StudioShot { FaceCloseUp, ThreeQuarterPortrait, SideProfile, Back, UpperBody, FullBody }

    /// <summary>
    /// Turntable studio camera for the creator: drag to orbit, scroll (or pinch, or the gamepad triggers) to zoom
    /// from a face close-up out to the full body, right/middle drag to move up and down, one-call shot presets.
    /// Zoom runs along one framing curve (face -> head and shoulders -> waist up -> full body), like a 2K creator.
    /// The studio lights turn with the camera, so the key light always models the side you are looking at.
    /// The image is shifted (off-center projection) so the character sits in the part of the screen the sidebar
    /// leaves free (<see cref="leftInset"/>, updated by the UI).
    /// </summary>
    [DefaultExecutionOrder(100)]
    [RequireComponent(typeof(Camera))]
    [AddComponentMenu("Slop Creator/Studio Camera")]
    public class StudioCameraController : MonoBehaviour
    {
        [Tooltip("Character to frame (set by the creator).")]
        public Transform target;
        [Tooltip("UI drawn over the view: drags and scrolls that start over it are left to the UI.")]
        public UIDocument uiDocument;
        [Tooltip("Studio lights: turned with the camera so the key light stays on the side you look at.")]
        public Transform lightRig;
        public bool lightsFollowCamera = true;
        [Tooltip("How much of the camera's orbit the lights follow. 1 = fully (the key then sits almost in front of the " +
                 "face in the 3/4 shot: flat); 0.5 keeps a sculptural Rembrandt key on the face from the front shots and " +
                 "still lights the side you turn to.")]
        [Range(0f, 1f)] public float lightFollow = 0.5f;
        [Tooltip("Part of the screen width covered by the sidebar (0..1): the character is framed in the rest.")]
        [Range(0f, 0.6f)] public float leftInset = 0.28f;

        [Header("Feel")]
        [Range(10f, 60f)] public float fieldOfView = 22f;
        [Tooltip("Degrees per pixel of mouse or touch drag.")]
        public float orbitSpeed = 0.28f;
        [Tooltip("Degrees per second at full right stick.")]
        public float gamepadOrbitSpeed = 140f;
        [Tooltip("Zoom (0 face .. 1 full body) per mouse wheel notch.")]
        public float zoomStep = 0.085f;
        public float smoothTime = 0.14f;
        public Vector2 pitchLimits = new Vector2(-12f, 38f);
        [Tooltip("Camera distance at the face close-up / full body end of the zoom (meters, at height scale 1). The full body " +
                 "leaves room for the top and bottom bars.")]
        public float closeDistance = 1f, farDistance = 6.6f;

        public struct Shot
        {
            public StudioShot id;
            public string label;
            public float yaw, pitch, zoom;
        }

        /// <summary>Yaw 0 = straight in front of the face (characters face +Z); + yaw swings to the character's right.</summary>
        public static readonly Shot[] Shots =
        {
            new Shot { id = StudioShot.FaceCloseUp, label = "Face", yaw = 10f, pitch = 2f, zoom = 0f },
            new Shot { id = StudioShot.ThreeQuarterPortrait, label = "3/4 Portrait", yaw = 35f, pitch = 3f, zoom = 0.2f },
            new Shot { id = StudioShot.SideProfile, label = "Profile", yaw = 90f, pitch = 1f, zoom = 0.06f },
            new Shot { id = StudioShot.Back, label = "Back", yaw = 180f, pitch = 5f, zoom = 0.25f },
            new Shot { id = StudioShot.UpperBody, label = "Upper Body", yaw = 16f, pitch = 4f, zoom = 0.5f },
            new Shot { id = StudioShot.FullBody, label = "Full Body", yaw = 22f, pitch = 6f, zoom = 1f },
        };

        public static Shot GetShot(StudioShot id)
        {
            foreach (var s in Shots) if (s.id == id) return s;
            return Shots[0];
        }

        [Tooltip("Gentle turntable rotation (auto-paused when the user drags to orbit).")]
        public bool autoSpin;
        public float spinSpeed = 22f;

        public event System.Action StateChanged;
        public StudioShot? ActiveShot { get; private set; } = StudioShot.ThreeQuarterPortrait;

        // goals (input writes these) and smoothed values (the camera shows these)
        float _yaw = 35f, _pitch = 3f, _zoom = 0.2f, _pan;
        float _yawS, _pitchS, _zoomS, _panS, _insetS;
        float _vYaw, _vPitch, _vZoom, _vPan, _vInset;
        bool _snap = true, _orbiting, _panning;
        float _lastPinch = -1f;
        Transform _framed;
        Vector3 _headLocal = new Vector3(0f, 1.62f, 0f);
        Vector3 _moveOffset, _moveOffsetS, _vMove;   // a move playing: the head's average place over it, minus where it stands
        Camera _cam;

        public Camera Camera => _cam != null ? _cam : (_cam = GetComponent<Camera>());
        /// <summary>0 = face close-up .. 1 = full body.</summary>
        public float Zoom => _zoom;

        void OnEnable() => _cam = GetComponent<Camera>();

        void OnDisable()
        {
            if (_cam != null) _cam.ResetProjectionMatrix();
        }

        public void SetAutoSpin(bool spin)
        {
            if (autoSpin == spin) return;
            autoSpin = spin;
            if (autoSpin) ActiveShot = null;
            StateChanged?.Invoke();
        }

        /// <summary>Glide to a shot.</summary>
        public void GoTo(StudioShot id)
        {
            var s = GetShot(id);
            _yaw = _yawS + Mathf.DeltaAngle(_yawS, s.yaw); // shortest way round
            _pitch = s.pitch;
            _zoom = s.zoom;
            _pan = 0f;
            ActiveShot = id;
            StateChanged?.Invoke();
        }

        /// <summary>Glide to any view: yaw/pitch in degrees, zoom 0 (face) .. 1 (full body), pan = meters up or down.</summary>
        public void LookFrom(float yaw, float pitch, float zoom, float pan = 0f)
        {
            _yaw = _yawS + Mathf.DeltaAngle(_yawS, yaw);
            _pitch = Mathf.Clamp(pitch, pitchLimits.x, pitchLimits.y);
            _zoom = Mathf.Clamp01(zoom);
            _pan = Mathf.Clamp(pan, -0.9f, 0.9f);
            if (ActiveShot != null)
            {
                ActiveShot = null;
                StateChanged?.Invoke();
            }
        }

        /// <summary>Glide to the side of the character that shows a decal spot.</summary>
        public void LookAt(DecalPlacements.View view)
        {
            switch (view)
            {
                case DecalPlacements.View.Face: LookFrom(8f, 2f, 0.02f); break;
                case DecalPlacements.View.FaceRight: LookFrom(46f, 2f, 0.02f); break;
                case DecalPlacements.View.FaceLeft: LookFrom(-46f, 2f, 0.02f); break;
                case DecalPlacements.View.Neck: LookFrom(8f, -4f, 0.06f, -0.10f); break;
                case DecalPlacements.View.NeckRight: LookFrom(80f, 0f, 0.06f, -0.08f); break;
                case DecalPlacements.View.NeckLeft: LookFrom(-80f, 0f, 0.06f, -0.08f); break;
                case DecalPlacements.View.Nape: LookFrom(180f, 4f, 0.08f, -0.08f); break;
                case DecalPlacements.View.Front: LookFrom(10f, 2f, 0.42f, -0.15f); break;
                case DecalPlacements.View.Back: LookFrom(176f, 4f, 0.42f, -0.12f); break;
                case DecalPlacements.View.ArmRight: LookFrom(62f, 4f, 0.50f, -0.12f); break;
                case DecalPlacements.View.ArmLeft: LookFrom(-62f, 4f, 0.50f, -0.12f); break;
                default: LookFrom(40f, 4f, 0.72f, -0.45f); break;
            }
        }

        /// <summary>Jump to a shot this frame (no glide).</summary>
        public void SnapTo(StudioShot id)
        {
            GoTo(id);
            _snap = true;
            UpdateCamera(0f);
        }

        /// <summary>Finish any glide now (orbit, zoom, sidebar inset): for screenshots.</summary>
        public void Settle()
        {
            _snap = true;
            UpdateCamera(0f);
        }

        /// <summary>Re-read the character's head height (after a new character or pose). Call it while the character stands.</summary>
        public void Reframe()
        {
            _framed = null;
            if (target != null) Frame();
        }

        /// <summary>While a move plays on the character, the close-ups look at the head's average place over the move (character space)
        /// instead of where it stands, so a running face stays in the frame without the camera bobbing along. The full body shot is
        /// unchanged. null = standing again. The camera glides there.</summary>
        public void FollowMove(Vector3? headLocal) => _moveOffset = headLocal.HasValue ? headLocal.Value - _headLocal : Vector3.zero;

        void Frame()
        {
            _framed = target;
            var anim = target.GetComponentInChildren<Animator>();
            Transform head = anim != null && anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.Head) : null;
            // in the character's local space (scale included later), so height changes keep the framing and
            // lip sync head nods do not shake the camera
            _headLocal = head != null ? target.InverseTransformPoint(head.position) : new Vector3(0f, 1.62f, 0f);
        }

        void LateUpdate()
        {
            ReadInput(Time.unscaledDeltaTime);
            UpdateCamera(Time.unscaledDeltaTime);
        }

        void UpdateCamera(float dt)
        {
            if (Camera == null) return;
            if (target != null && target != _framed) Frame();
            _zoom = Mathf.Clamp01(_zoom);
            _pitch = Mathf.Clamp(_pitch, pitchLimits.x, pitchLimits.y);
            if (autoSpin && !_orbiting && dt > 0f) _yaw += spinSpeed * dt;
            if (_snap || dt <= 0f)
            {
                _yawS = _yaw; _pitchS = _pitch; _zoomS = _zoom; _panS = _pan; _insetS = leftInset;
                _moveOffsetS = _moveOffset;
                _vYaw = _vPitch = _vZoom = _vPan = _vInset = 0f;
                _vMove = Vector3.zero;
                _snap = false;
            }
            else
            {
                _yawS = Mathf.SmoothDamp(_yawS, _yaw, ref _vYaw, smoothTime, Mathf.Infinity, dt);
                _pitchS = Mathf.SmoothDamp(_pitchS, _pitch, ref _vPitch, smoothTime, Mathf.Infinity, dt);
                _zoomS = Mathf.SmoothDamp(_zoomS, _zoom, ref _vZoom, smoothTime * 1.3f, Mathf.Infinity, dt);
                _panS = Mathf.SmoothDamp(_panS, _pan, ref _vPan, smoothTime, Mathf.Infinity, dt);
                _insetS = Mathf.SmoothDamp(_insetS, leftInset, ref _vInset, 0.12f, Mathf.Infinity, dt);
                _moveOffsetS = Vector3.SmoothDamp(_moveOffsetS, _moveOffset, ref _vMove, smoothTime * 2f, Mathf.Infinity, dt);
            }

            var root = target;
            float scale = root != null ? root.lossyScale.y : 1f;
            Vector3 eyes = root != null ? root.TransformPoint(_headLocal + _moveOffsetS + new Vector3(0f, 0.075f, 0f)) : new Vector3(0f, 1.7f, 0f);
            Vector3 middle = root != null
                ? root.TransformPoint(new Vector3(_headLocal.x, (_headLocal.y + 0.14f) * 0.5f, _headLocal.z))
                : new Vector3(0f, 0.92f, 0f);
            // the aim slides from the eyes (close) to the middle of the body (far)
            float t = Mathf.Clamp01((_zoomS - 0.05f) / 0.95f);
            t = t * t * (3f - 2f * t);
            Vector3 aim = Vector3.Lerp(eyes, middle, t) + Vector3.up * _panS;
            float distance = closeDistance * Mathf.Pow(farDistance / closeDistance, _zoomS) * Mathf.Max(0.5f, scale);
            float baseYaw = root != null ? root.eulerAngles.y : 0f;
            Vector3 dir = Quaternion.Euler(-_pitchS, baseYaw + _yawS, 0f) * Vector3.forward;
            transform.SetPositionAndRotation(aim + dir * distance, Quaternion.LookRotation(-dir, Vector3.up));
            if (lightRig != null && lightsFollowCamera) lightRig.rotation = Quaternion.Euler(0f, baseYaw + _yawS * lightFollow, 0f);

            var cam = Camera;
            cam.fieldOfView = fieldOfView;
            UpdateProjection(cam.pixelHeight > 0 ? cam.pixelWidth / (float)cam.pixelHeight : 16f / 9f);
        }

        /// <summary>Off-center projection: the view center (the character) moves right by half the sidebar width.
        /// Call with the target's aspect before rendering the camera by hand into a texture.</summary>
        public void UpdateProjection(float aspect)
        {
            var cam = Camera;
            var p = Matrix4x4.Perspective(cam.fieldOfView, aspect, cam.nearClipPlane, cam.farClipPlane);
            p[0, 2] = -Mathf.Clamp(_insetS, 0f, 0.8f);
            cam.projectionMatrix = p;
        }

        float CurrentDistance => closeDistance * Mathf.Pow(farDistance / closeDistance, _zoomS);

        // ------------------------------------------------------------------ input

        bool OverUI(Vector2 screenPos)
        {
            var panel = uiDocument != null && uiDocument.rootVisualElement != null ? uiDocument.rootVisualElement.panel : null;
            if (panel == null) return false;
            var p = RuntimePanelUtils.ScreenToPanel(panel, new Vector2(screenPos.x, Screen.height - screenPos.y));
            return panel.Pick(p) != null; // layout-only containers ignore picking: null = the 3D view
        }

        void Orbit(Vector2 pixels)
        {
            if (pixels.sqrMagnitude < 1e-4f) return;
            _yaw += pixels.x * orbitSpeed;
            _pitch = Mathf.Clamp(_pitch - pixels.y * orbitSpeed * 0.6f, pitchLimits.x, pitchLimits.y);
            LeaveShot(true);
        }

        /// <summary>The user moved the camera by hand: it is no longer at a named shot (and an orbit stops the turntable spin).</summary>
        void LeaveShot(bool stopSpin)
        {
            bool spin = stopSpin && autoSpin;
            if (!spin && ActiveShot == null) return;
            if (spin) autoSpin = false;
            ActiveShot = null;
            StateChanged?.Invoke();
        }

        void Pan(float pixelsY)
        {
            _pan = Mathf.Clamp(_pan - pixelsY * 0.0016f * CurrentDistance, -0.9f, 0.9f);
            if (Mathf.Abs(pixelsY) > 1e-3f) LeaveShot(false);
        }

        void ZoomBy(float delta)
        {
            float z = Mathf.Clamp01(_zoom + delta);
            if (Mathf.Abs(z - _zoom) < 1e-5f) return; // at the end of the range: still at the shot
            _zoom = z;
            LeaveShot(false);
        }

        /// <summary>Wheel notches (Windows reports 120 per notch, other platforms 1).</summary>
        static float Notches(float scroll)
        {
            float a = Mathf.Abs(scroll);
            if (a >= 30f) a /= 120f;
            return Mathf.Sign(scroll) * Mathf.Min(a, 4f);
        }

        void ReadInput(float dt)
        {
#if ENABLE_INPUT_SYSTEM && SLOP_INPUT_SYSTEM
            var touch = Touchscreen.current;
            int touches = 0;
            if (touch != null)
                foreach (var t in touch.touches)
                    if (t.press.isPressed) touches++;
            if (touches > 0) ReadTouch(touch, touches);
            else
            {
                _lastPinch = -1f;
                _touchId = -1;
                _pinchOk = false;
                var mouse = Mouse.current;
                if (mouse != null) ReadMouse(mouse);
            }
            var pad = Gamepad.current;
            if (pad != null)
            {
                Vector2 rs = pad.rightStick.ReadValue();
                if (rs.sqrMagnitude > 0.02f)
                {
                    _yaw += rs.x * gamepadOrbitSpeed * dt;
                    _pitch = Mathf.Clamp(_pitch - rs.y * gamepadOrbitSpeed * 0.5f * dt, pitchLimits.x, pitchLimits.y);
                    LeaveShot(true); // like a mouse orbit (the spin fought the stick)
                }
                float zoom = pad.leftTrigger.ReadValue() - pad.rightTrigger.ReadValue();
                if (Mathf.Abs(zoom) > 0.05f) ZoomBy(zoom * 0.8f * dt);
            }
#elif ENABLE_LEGACY_INPUT_MANAGER
            Vector2 pos = Input.mousePosition;
            bool overUI = OverUI(pos);
            if (Input.GetMouseButtonDown(0)) _orbiting = !overUI;
            if (Input.GetMouseButtonDown(1) || Input.GetMouseButtonDown(2)) _panning = !overUI;
            if (!Input.GetMouseButton(0)) _orbiting = false;
            if (!Input.GetMouseButton(1) && !Input.GetMouseButton(2)) _panning = false;
            var d = new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y")) * 12f;
            if (_orbiting) Orbit(d);
            if (_panning) Pan(d.y);
            float s = Input.mouseScrollDelta.y;
            if (Mathf.Abs(s) > 0.01f && !overUI) ZoomBy(-Notches(s) * zoomStep);
#endif
        }

#if ENABLE_INPUT_SYSTEM && SLOP_INPUT_SYSTEM
        void ReadMouse(Mouse mouse)
        {
            Vector2 pos = mouse.position.ReadValue();
            bool overUI = OverUI(pos);
            if (mouse.leftButton.wasPressedThisFrame) _orbiting = !overUI;
            if (mouse.rightButton.wasPressedThisFrame || mouse.middleButton.wasPressedThisFrame) _panning = !overUI;
            if (!mouse.leftButton.isPressed) _orbiting = false;
            if (!mouse.rightButton.isPressed && !mouse.middleButton.isPressed) _panning = false;
            Vector2 d = mouse.delta.ReadValue();
            if (_orbiting) Orbit(d);
            if (_panning) Pan(d.y);
            float s = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(s) > 0.01f && !overUI) ZoomBy(-Notches(s) * zoomStep);
        }

        int _touchId = -1;   // the finger the orbit belongs to
        bool _pinchOk;       // both fingers of the pinch came down on the 3D view

        void ReadTouch(Touchscreen touch, int count)
        {
            UnityEngine.InputSystem.Controls.TouchControl a = null, b = null;
            foreach (var t in touch.touches)
            {
                if (!t.press.isPressed) continue;
                if (a == null) a = t;
                else if (b == null) b = t;
            }
            if (a == null) return;
            int id = a.touchId.ReadValue();
            if (a.press.wasPressedThisFrame) _orbiting = !OverUI(a.position.ReadValue());
            else if (id != _touchId) _orbiting = false; // the first finger lifted: the one left (on the sidebar, say) doesn't orbit
            _touchId = id;
            if (count == 1)
            {
                _lastPinch = -1f;
                _pinchOk = false;
                if (_orbiting) Orbit(a.delta.ReadValue());
                return;
            }
            // two fingers: pinch zoom (only if both came down on the 3D view: a second finger scrolling the sidebar zoomed too)
            if (b.press.wasPressedThisFrame) _pinchOk = _orbiting && !OverUI(b.position.ReadValue());
            float span = Vector2.Distance(a.position.ReadValue(), b.position.ReadValue());
            if (_lastPinch > 0f && _pinchOk) ZoomBy(-(span - _lastPinch) * 0.0025f);
            _lastPinch = span;
        }
#endif
    }
}
