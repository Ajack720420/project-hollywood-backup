using System;
using System.Collections.Generic;
using System.IO;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    /// <summary>
    /// PHOTO MODE (pause menu): the HUD goes, the camera comes loose within a few metres of you (or whoever you're
    /// spectating), and you frame a shot with field of view, roll, a filter and depth of field, then save it to Pictures.
    /// A solo match stays frozen while you do; a multiplayer one carries on, as it does behind the pause menu. Local and
    /// presentation only: nothing here touches the network or the match.
    /// </summary>
    [DefaultExecutionOrder(10000)]
    public sealed class PhotoMode : MonoBehaviour
    {
        public static PhotoMode Instance { get; private set; }
        public static bool Active => Instance != null && Instance._active;
        /// <summary>Where photos go (tests point it elsewhere).</summary>
        public static string Folder { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Freak Off");
        /// <summary>The last photo written, for the toast and for tests.</summary>
        public static string LastSaved { get; private set; }

        private bool _active, _hideUi;
        private Transform _subject;
        private Vector3 _position;
        private float _yaw, _pitch, _roll, _fov;
        private int _filter, _depth;
        private bool _restoreCursorLock;
        private readonly List<Canvas> _hidden = new List<Canvas>();
        private Canvas _canvas;
        private Text _hint, _status, _toast;
        private Image _flash;
        private float _flashAt = -10f, _toastUntil;
        private Volume _volume;
        private VolumeProfile _profile;
        private ColorAdjustments _color;
        private Vignette _vignette;
        private FilmGrain _grain;
        private DepthOfField _dof;
        private bool _captureQueued;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            if (Instance != null) return;
            var go = new GameObject("Photo mode");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<PhotoMode>();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (_profile != null) Destroy(_profile);
        }

        /// <summary>Photo mode needs a camera and someone to frame; phones don't get it (no keys to drive it).</summary>
        public static bool Available
        {
            get
            {
                var local = NetworkPlayerCharacter.LocalPlayer;
                return local != null && local.IsSpawned && Camera.main != null && !TouchControls.Enabled &&
                       MatchStateNetwork.Instance != null && MatchStateNetwork.Instance.IsSpawned &&
                       MatchStateNetwork.Instance.Phase.Value == MatchPhase.Playing;
            }
        }

        public void Enter()
        {
            if (_active || !Available) return;
            var local = NetworkPlayerCharacter.LocalPlayer;
            var cam = Camera.main;
            _subject = local.IsAlive.Value && local.Role.Value != PlayerRole.Spectator ? local.transform
                : local.SpectatedPlayer != null ? local.SpectatedPlayer.transform : local.transform;
            _position = cam.transform.position;
            var angles = cam.transform.eulerAngles;
            _yaw = angles.y; _pitch = angles.x > 180f ? angles.x - 360f : angles.x; _roll = 0f; _fov = cam.fieldOfView;
            _filter = 0; _depth = 1; _hideUi = false;
            _active = true;
            SoloMatch.SetPaused(true);
            _restoreCursorLock = Cursor.lockState == CursorLockMode.Locked;
            Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
            EnsureUi();
            EnsureVolume();
            _canvas.gameObject.SetActive(true);
            ApplyLook();
        }

        public void Exit(bool backToPause = true)
        {
            if (!_active) return;
            _active = false;
            foreach (var canvas in _hidden) if (canvas != null) canvas.enabled = true;
            _hidden.Clear();
            if (_canvas != null) _canvas.gameObject.SetActive(false);
            if (_volume != null) _volume.enabled = false;
            if (Camera.main != null) { Camera.main.fieldOfView = RuntimePlayerSettings.Data.fieldOfView; }
            Cursor.lockState = _restoreCursorLock ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !_restoreCursorLock;
            SoloMatch.SetPaused(false);
            if (backToPause && NetworkPlayerCharacter.LocalPlayer != null) PlayerMenuUI.Instance?.OpenPause();
        }

        // ---------------------------------------------------------------- per frame
        private void LateUpdate()
        {
            if (!_active) return;
            var cam = Camera.main;
            if (cam == null || _subject == null || NetworkPlayerCharacter.LocalPlayer == null) { Exit(false); return; }
            float dt = Mathf.Min(Time.unscaledDeltaTime, .05f);
            if (PlayerMenuUI.HasInputFocus) Steer(dt);
            if (!_active) return;
            // The camera stays near the subject and out of walls.
            Vector3 anchor = _subject.position + Vector3.up * 1.2f;
            Vector3 offset = _position - anchor;
            if (offset.magnitude > PhotoModeRules.Radius) offset = offset.normalized * PhotoModeRules.Radius;
            _position = GameplayPhysics.ResolveCameraPosition(anchor, anchor + offset, _subject);
            cam.transform.SetPositionAndRotation(_position, Quaternion.Euler(_pitch, _yaw, _roll));
            cam.fieldOfView = _fov;
            if (_dof != null) _dof.focusDistance.value = Mathf.Max(.3f, Vector3.Distance(_position, anchor + Vector3.up * .35f));
            HideOtherCanvases();
            UpdateUi();
            if (_captureQueued) { _captureQueued = false; Capture(); }
        }

        private void Steer(float dt)
        {
            var kb = Keyboard.current; var mouse = Mouse.current; var pad = Gamepad.current;
            bool Pressed(UnityEngine.InputSystem.Controls.ButtonControl b) => b != null && b.wasPressedThisFrame;
            bool Held(UnityEngine.InputSystem.Controls.ButtonControl b) => b != null && b.isPressed;
            if (Pressed(kb?.escapeKey) || Pressed(pad?.buttonEast) || Pressed(pad?.startButton)) { Exit(); return; }

            Vector2 move = Vector2.zero, look = Vector2.zero; float lift = 0f, roll = 0f, zoom = 0f;
            if (kb != null)
            {
                move += new Vector2((Held(kb.dKey) ? 1 : 0) - (Held(kb.aKey) ? 1 : 0), (Held(kb.wKey) ? 1 : 0) - (Held(kb.sKey) ? 1 : 0));
                lift += (Held(kb.eKey) ? 1 : 0) - (Held(kb.qKey) ? 1 : 0);
                roll += (Held(kb.zKey) ? 1 : 0) - (Held(kb.cKey) ? 1 : 0);
                if (Pressed(kb.fKey)) _filter = (_filter + 1) % PhotoModeRules.FilterNames.Length;
                if (Pressed(kb.vKey)) _depth = (_depth + 1) % PhotoModeRules.DepthNames.Length;
                if (Pressed(kb.hKey)) _hideUi = !_hideUi;
                if (Pressed(kb.rKey)) { _roll = 0f; _fov = RuntimePlayerSettings.Data.fieldOfView; }
                if (Pressed(kb.spaceKey) || Pressed(kb.enterKey)) _captureQueued = true;
            }
            if (mouse != null)
            {
                look += mouse.delta.ReadValue() * .1f * RuntimePlayerSettings.Data.mouseSensitivity;
                zoom -= Mathf.Sign(mouse.scroll.ReadValue().y) * (Mathf.Abs(mouse.scroll.ReadValue().y) > .01f ? 3f : 0f);
                if (Pressed(mouse.leftButton)) _captureQueued = true;
            }
            if (pad != null)
            {
                move += GameControls.Deadzone(pad.leftStick.ReadUnprocessedValue(), RuntimePlayerSettings.Data.stickDeadzone);
                look += GameControls.Deadzone(pad.rightStick.ReadUnprocessedValue(), RuntimePlayerSettings.Data.stickDeadzone, true) * 120f * dt;
                lift += (GameControls.TriggerHeld(pad, true) ? 1f : 0f) - (GameControls.TriggerHeld(pad, false) ? 1f : 0f);
                roll += (Held(pad.leftShoulder) ? 1 : 0) - (Held(pad.rightShoulder) ? 1 : 0);
                if (pad.dpad.up.isPressed) zoom -= 40f * dt;
                if (pad.dpad.down.isPressed) zoom += 40f * dt;
                if (Pressed(pad.dpad.right)) _filter = (_filter + 1) % PhotoModeRules.FilterNames.Length;
                if (Pressed(pad.dpad.left)) _filter = (_filter + PhotoModeRules.FilterNames.Length - 1) % PhotoModeRules.FilterNames.Length;
                if (Pressed(pad.buttonNorth)) _depth = (_depth + 1) % PhotoModeRules.DepthNames.Length;
                if (Pressed(pad.buttonWest)) _hideUi = !_hideUi;
                if (Pressed(pad.rightStickButton)) { _roll = 0f; _fov = RuntimePlayerSettings.Data.fieldOfView; }
                if (Pressed(pad.buttonSouth)) _captureQueued = true;
            }
            bool fast = Held(kb?.leftShiftKey) || Held(pad?.leftStickButton);
            _yaw += look.x; _pitch = Mathf.Clamp(_pitch - look.y, -80f, 85f);
            _roll = Mathf.Clamp(_roll + roll * 45f * dt, -PhotoModeRules.MaxRoll, PhotoModeRules.MaxRoll);
            _fov = Mathf.Clamp(_fov + zoom, PhotoModeRules.MinFov, PhotoModeRules.MaxFov);
            var rotation = Quaternion.Euler(_pitch, _yaw, 0f);
            float speed = PhotoModeRules.Speed * (fast ? 2.5f : 1f);
            _position += (rotation * new Vector3(move.x, 0f, move.y) + Vector3.up * lift) * speed * dt;
            ApplyLook();
        }

        // Every other screen-space canvas stays off while composing (HUD scripts switch theirs back on each frame, so this
        // runs last, after them, and the canvases render after LateUpdate).
        private void HideOtherCanvases()
        {
            foreach (var canvas in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            {
                if (canvas == _canvas || !canvas.isRootCanvas || !canvas.enabled || canvas.renderMode != RenderMode.ScreenSpaceOverlay) continue;
                canvas.enabled = false;
                if (!_hidden.Contains(canvas)) _hidden.Add(canvas);
            }
        }

        // ---------------------------------------------------------------- the look
        private void EnsureVolume()
        {
            if (_volume != null) { _volume.enabled = true; return; }
            _profile = ScriptableObject.CreateInstance<VolumeProfile>();
            _profile.name = "Photo mode";
            _color = _profile.Add<ColorAdjustments>();
            _color.saturation.overrideState = _color.contrast.overrideState = _color.colorFilter.overrideState = _color.postExposure.overrideState = true;
            _vignette = _profile.Add<Vignette>();
            _vignette.intensity.overrideState = _vignette.smoothness.overrideState = true;
            _grain = _profile.Add<FilmGrain>();
            _grain.intensity.overrideState = _grain.type.overrideState = true;
            _dof = _profile.Add<DepthOfField>();
            _dof.mode.overrideState = _dof.focusDistance.overrideState = _dof.aperture.overrideState = _dof.focalLength.overrideState = true;
            _dof.mode.value = DepthOfFieldMode.Bokeh;
            var go = new GameObject("Photo mode volume");
            go.transform.SetParent(transform, false);
            _volume = go.AddComponent<Volume>();
            _volume.isGlobal = true; _volume.priority = 150; _volume.sharedProfile = _profile;
        }

        private void ApplyLook()
        {
            if (_profile == null) return;
            var look = PhotoModeRules.Filter(_filter);
            _color.saturation.value = look.saturation; _color.contrast.value = look.contrast;
            _color.colorFilter.value = look.tint; _color.postExposure.value = look.exposure;
            _vignette.intensity.value = look.vignette; _vignette.smoothness.value = .45f;
            _grain.intensity.value = look.grain; _grain.type.value = FilmGrainLookup.Medium3;
            _dof.active = _depth > 0;
            _dof.aperture.value = PhotoModeRules.Aperture(_depth);
            _dof.focalLength.value = PhotoModeRules.FocalLength(_fov);
        }

        // ---------------------------------------------------------------- the photo
        private void Capture()
        {
            try
            {
                Directory.CreateDirectory(Folder);
                string path = Path.Combine(Folder, $"FreakOff_{DateTime.Now:yyyyMMdd_HHmmss_fff}.png");
                // The game camera rendered straight into a picture at the screen's size (at least 1280x720): its own
                // post-processing and the photo's look, none of the HUD or this bar.
                var cam = Camera.main;
                int width = Mathf.Max(1280, Screen.width), height = Mathf.Max(720, Screen.height);
                if (width * 9 != height * 16 && Screen.width > 0 && Screen.height > 0) height = Mathf.RoundToInt(width * (float)Screen.height / Screen.width);
                var target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
                var previousTarget = cam.targetTexture; var previousActive = RenderTexture.active;
                var picture = new Texture2D(width, height, TextureFormat.RGB24, false);
                try
                {
                    cam.targetTexture = target;
                    cam.Render();
                    RenderTexture.active = target;
                    picture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                    picture.Apply();
                    File.WriteAllBytes(path, picture.EncodeToPNG());
                    LastSaved = path;
                }
                finally
                {
                    cam.targetTexture = previousTarget; RenderTexture.active = previousActive;
                    RenderTexture.ReleaseTemporary(target); Destroy(picture);
                }
                _flashAt = Time.unscaledTime; _toastUntil = Time.unscaledTime + 3.5f;
            }
            catch (Exception error)
            {
                Debug.LogWarning("[PhotoMode] could not save the photo: " + error.Message);
                LastSaved = null; _toastUntil = Time.unscaledTime + 3.5f;
            }
        }

        // ---------------------------------------------------------------- the bar
        private void EnsureUi()
        {
            if (_canvas != null) return;
            _canvas = UiFactory.EnsureCanvasAndEventSystem("PhotoModeCanvas");
            _canvas.transform.SetParent(transform, false);
            _canvas.sortingOrder = 150;
            var bar = UiFactory.CreatePanel(_canvas.transform, "PhotoBar", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 0f), new Vector2(0f, 74f), new Color(.01f, .012f, .018f, .78f));
            bar.GetComponent<Image>().raycastTarget = false;
            _status = UiFactory.CreateText(bar, "PhotoStatus", "", 17, TextAnchor.MiddleLeft, HollywoodUiTheme.Gold, new Vector2(.02f, .5f), new Vector2(.98f, 1f), Vector2.zero, Vector2.zero);
            _hint = UiFactory.CreateText(bar, "PhotoHint", "", 14, TextAnchor.MiddleLeft, HollywoodUiTheme.Paper, new Vector2(.02f, 0f), new Vector2(.98f, .5f), Vector2.zero, Vector2.zero);
            var title = UiFactory.CreateText(_canvas.transform, "PhotoTitle", "PHOTO MODE", 26, TextAnchor.UpperLeft, HollywoodUiTheme.Paper, new Vector2(.02f, .9f), new Vector2(.5f, .98f), Vector2.zero, Vector2.zero);
            HollywoodUiTheme.ApplyDisplayFont(title, true);
            title.gameObject.AddComponent<Shadow>().effectColor = new Color(0f, 0f, 0f, .7f);
            _toast = UiFactory.CreateText(_canvas.transform, "PhotoToast", "", 16, TextAnchor.UpperRight, HollywoodUiTheme.Paper, new Vector2(.4f, .9f), new Vector2(.98f, .98f), Vector2.zero, Vector2.zero);
            _toast.gameObject.AddComponent<Shadow>().effectColor = new Color(0f, 0f, 0f, .8f);
            _flash = UiFactory.CreatePanel(_canvas.transform, "PhotoFlash", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, Color.clear).GetComponent<Image>();
            _flash.raycastTarget = false;
            foreach (var t in _canvas.GetComponentsInChildren<Text>(true)) t.raycastTarget = false;
        }

        private void UpdateUi()
        {
            if (_canvas == null) return;
            _canvas.enabled = true;
            bool pad = GameControls.UsingController;
            foreach (Transform child in _canvas.transform)
                if (child.name != "PhotoFlash" && child.name != "PhotoToast") child.gameObject.SetActive(!_hideUi);
            _status.text = $"FILTER  {PhotoModeRules.FilterNames[_filter]}     DEPTH OF FIELD  {PhotoModeRules.DepthNames[_depth]}     FIELD OF VIEW  {_fov:0}°     ROLL  {_roll:+0;-0;0}°";
            _hint.text = pad
                ? $"LS Move · RS Look · {GameControls.LT}/{GameControls.RT} Down/up · {GameControls.LB}/{GameControls.RB} Roll · D-pad ↑↓ Zoom, ←→ Filter · [{GameControls.North}] Depth · [{GameControls.West}] Hide this · [{GameControls.South}] TAKE PHOTO · [{GameControls.East}] Back"
                : "WASD Move · Mouse Look · Q/E Down/up · Z/C Roll · Wheel Zoom · F Filter · V Depth · H Hide this · R Reset · Space/Click TAKE PHOTO · Esc Back";
            float flash = 1f - Mathf.Clamp01((Time.unscaledTime - _flashAt) / .35f);
            _flash.color = new Color(1f, 1f, 1f, flash * .85f);
            bool toast = Time.unscaledTime < _toastUntil;
            _toast.text = !toast ? "" : LastSaved != null ? "SAVED  ·  " + Path.GetFileName(LastSaved) + "\n" + Folder : "COULDN'T SAVE THE PHOTO";
        }
    }

    /// <summary>Photo mode's numbers and looks.</summary>
    public static class PhotoModeRules
    {
        /// <summary>How far from the subject the camera may roam (metres), and how fast it flies (m/s).</summary>
        public const float Radius = 12f, Speed = 3.2f;
        public const float MinFov = 15f, MaxFov = 90f, MaxRoll = 30f;
        public static readonly string[] FilterNames = { "None", "Noir", "Tabloid", "Polaroid", "Night vision", "Surveillance" };
        public static readonly string[] DepthNames = { "Off", "Soft", "Strong" };

        public struct Look { public float saturation, contrast, exposure, vignette, grain; public Color tint; }

        public static Look Filter(int index)
        {
            switch (index)
            {
                case 1: return new Look { saturation = -100f, contrast = 32f, exposure = .1f, vignette = .42f, grain = .35f, tint = Color.white };
                case 2: return new Look { saturation = 28f, contrast = 26f, exposure = .15f, vignette = .3f, grain = .12f, tint = new Color(1f, .93f, .82f) };
                case 3: return new Look { saturation = -22f, contrast = -14f, exposure = .25f, vignette = .38f, grain = .2f, tint = new Color(1f, .94f, .84f) };
                case 4: return new Look { saturation = -100f, contrast = 18f, exposure = 1.4f, vignette = .5f, grain = .65f, tint = new Color(.55f, 1f, .5f) };
                case 5: return new Look { saturation = -70f, contrast = 12f, exposure = .5f, vignette = .25f, grain = .5f, tint = new Color(.82f, .95f, 1f) };
                default: return new Look { saturation = 0f, contrast = 0f, exposure = 0f, vignette = 0f, grain = 0f, tint = Color.white };
            }
        }

        /// <summary>Lens aperture for the depth-of-field setting: wide open is the strong blur.</summary>
        public static float Aperture(int depth) => depth >= 2 ? 1.6f : depth == 1 ? 4f : 16f;

        /// <summary>A 35 mm-equivalent focal length for a vertical field of view, so zooming in narrows the focus too.</summary>
        public static float FocalLength(float verticalFov) => 12f / Mathf.Tan(Mathf.Clamp(verticalFov, 1f, 179f) * .5f * Mathf.Deg2Rad);
    }
}
