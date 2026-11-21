using System.Collections.Generic;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    /// <summary>
    /// A round minimap in the bottom-right corner, turned so the camera's forward is up. The map is one top-down snapshot
    /// of the estate taken when the match's scene is up (brightened so the night doesn't swallow it), so it costs a
    /// single render, not a second camera every frame. Icons: the payphones and, once the Feds come, the way out;
    /// receipts lying about; teammates (guests) — or, for Diddy, the signing tables while he carries someone and his
    /// traitor; the traitor sees Diddy. Under it, a line for the local player's own kit (decoys, or Diddy's powers).
    /// Presentation only.
    /// </summary>
    [DefaultExecutionOrder(230)]
    public sealed class MinimapHud : MonoBehaviour
    {
        private const float ViewRadius = 45f, FrameSize = 210f;
        private const int SnapshotSize = 1024, IconPool = 32;

        /// <summary>The match's minimap, whose snapshot the full map (PlayerMenuUI's MAP page) shows too.</summary>
        public static MinimapHud Active { get; private set; }
        /// <summary>The top-down picture of the whole map, once taken; WorldMin/WorldSpan say what part of the world it covers.</summary>
        public Texture Snapshot => !_snapshotTaken ? null : _worldMap != null ? (Texture)_worldMap : _snapshot;
        public Vector2 WorldMin => _min;
        public float WorldSpan => _span;
        private readonly List<MapMarker> _markers = new List<MapMarker>();

        private Canvas _canvas;
        private RectTransform _frame, _map, _arrow;
        private RawImage _mapImage;
        private Text _status;
        private RectTransform _rim;
        // Both sides have a bar of weapon cells along the bottom right (a guest's reaches the corner too, so at 64 the map
        // sat on its last cell): a guest's map clears that bar with its kit line above it; Diddy's sits above his
        // oil-gun panel (OilArsenalHud, up to 25% of the screen height) with the kit line under it.
        private const float GuestLift = 134f, DiddyLift = 300f;
        // Touch screens: down from the top edge, under the role card and the HUD hint.
        private const float TouchTop = 150f;
        private bool _diddyLayout, _placed;
        private readonly List<Image> _icons = new List<Image>();
        private int _iconsUsed;
        private RenderTexture _snapshot;
        // The open world (HangoutWorldLayout) has no navmesh to photograph and is kilometres across: a drawn road map
        // (WorldMapTexture) instead, and a wider view round the player so a car at 40 m/s doesn't leave it in a second.
        private Texture2D _worldMap;
        private const float WorldViewRadius = 240f;
        private float ViewRadiusNow => _worldMap != null ? WorldViewRadius : ViewRadius;
        private Vector2 _min; private float _span;
        // The minimap lives in the match scene and goes with it, so one snapshot per instance is one per scene.
        private bool _snapshotTaken;
        private float _retryAt;
        private static Sprite _circle, _ring, _triangle;

        private void Awake() { Active = this; Build(); }

        private void Build()
        {
            var go = new GameObject("Minimap canvas");
            go.transform.SetParent(transform, false);
            _canvas = go.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay; _canvas.sortingOrder = 4;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; UiScale.Apply(scaler, new Vector2(1920, 1080)); scaler.matchWidthOrHeight = .5f;

            _frame = new GameObject("Minimap", typeof(RectTransform), typeof(Image), typeof(Mask)).GetComponent<RectTransform>();
            _frame.SetParent(go.transform, false);
            _frame.anchorMin = _frame.anchorMax = new Vector2(1f, 0f); _frame.pivot = new Vector2(1f, 0f);
            _frame.anchoredPosition = new Vector2(-28f, 64f); _frame.sizeDelta = new Vector2(FrameSize, FrameSize);
            var back = _frame.GetComponent<Image>(); back.sprite = Circle; back.color = new Color(0f, 0f, 0f, .62f);
            _frame.GetComponent<Mask>().showMaskGraphic = true;

            _mapImage = new GameObject("Map", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            _map = _mapImage.rectTransform; _map.SetParent(_frame, false);
            _map.anchorMin = _map.anchorMax = new Vector2(.5f, .5f);
            _mapImage.color = new Color(1f, 1f, 1f, .9f); _mapImage.raycastTarget = false;

            for (int i = 0; i < IconPool; i++)
            {
                var icon = new GameObject("Icon", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                icon.rectTransform.SetParent(_frame, false); icon.sprite = Circle; icon.raycastTarget = false;
                icon.rectTransform.anchorMin = icon.rectTransform.anchorMax = new Vector2(.5f, .5f);
                icon.gameObject.SetActive(false); _icons.Add(icon);
            }
            var arrow = new GameObject("You", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            _arrow = arrow.rectTransform; _arrow.SetParent(_frame, false);
            _arrow.anchorMin = _arrow.anchorMax = new Vector2(.5f, .5f); _arrow.sizeDelta = new Vector2(16f, 18f);
            arrow.sprite = Triangle; arrow.color = Color.white; arrow.raycastTarget = false;

            var ring = new GameObject("Rim", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            _rim = ring.rectTransform;
            ring.rectTransform.SetParent(go.transform, false);
            ring.rectTransform.anchorMin = ring.rectTransform.anchorMax = new Vector2(1f, 0f); ring.rectTransform.pivot = new Vector2(1f, 0f);
            ring.rectTransform.anchoredPosition = _frame.anchoredPosition; ring.rectTransform.sizeDelta = _frame.sizeDelta;
            ring.sprite = Ring; ring.color = new Color(.97f, .78f, .34f, .7f); ring.raycastTarget = false;

            _status = new GameObject("Kit", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            _status.rectTransform.SetParent(go.transform, false);
            _status.rectTransform.anchorMin = _status.rectTransform.anchorMax = new Vector2(1f, 0f); _status.rectTransform.pivot = new Vector2(1f, 0f);
            _status.rectTransform.anchoredPosition = new Vector2(-28f, 28f); _status.rectTransform.sizeDelta = new Vector2(420f, 32f);
            // The HUD's label face (the condensed display face at this size was a smudge at 720p), with a drop shadow so it
            // reads over a lit street or the snow.
            _status.font = HollywoodUiTheme.DisplayFont;
            HudFonts.Use(_status, false, 20, HollywoodUiTheme.Paper, FontStyle.Bold, .4f);
            // One line, growing away from the screen edge: at this size Diddy's longest line ("PINK READY [Y hold] · INVISIBLE
            // 12s [LB]") is wider than the box, and a wrap would have lost its second half under the box's bottom.
            _status.alignment = TextAnchor.LowerRight; _status.raycastTarget = false;
            _status.horizontalOverflow = HorizontalWrapMode.Overflow; _status.verticalOverflow = VerticalWrapMode.Overflow;
            var shadow = _status.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, .85f); shadow.effectDistance = new Vector2(1.5f, -1.5f);
            // Phones: the map and its kit line sit inside the safe area, clear of a camera cutout.
            if (TouchControls.Enabled)
            {
                var safe = new GameObject("Safe area", typeof(RectTransform)).GetComponent<RectTransform>();
                safe.SetParent(go.transform, false);
                safe.anchorMin = Vector2.zero; safe.anchorMax = Vector2.one; safe.offsetMin = safe.offsetMax = Vector2.zero;
                safe.gameObject.AddComponent<SafeAreaFitter>();
                _frame.SetParent(safe, false); _rim.SetParent(safe, false); _status.rectTransform.SetParent(safe, false);
            }
            _canvas.enabled = false;
        }

        private void LateUpdate()
        {
            var local = NetworkPlayerCharacter.LocalPlayer;
            var match = MatchStateNetwork.Instance;
            var cam = Camera.main;
            bool show = local != null && local.IsSpawned && local.IsAlive.Value && local.Role.Value != PlayerRole.Spectator && cam != null &&
                match != null && match.IsSpawned && (match.Phase.Value == MatchPhase.Playing || match.Phase.Value == MatchPhase.Countdown) &&
                !PlayerMenuUI.IsOpen && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;
            // A render texture's pixels can be lost with the graphics context (a phone app sent to the background): retake it.
            if (_snapshotTaken && _snapshot != null && !_snapshot.IsCreated()) _snapshotTaken = false;
            // Taken even with the corner map switched off (GAMEPLAY settings): the full map uses the same picture.
            if (show && !_snapshotTaken && Time.unscaledTime >= _retryAt) TakeSnapshot();
            show &= (_snapshot != null || _worldMap != null) && GameplayPreferences.Minimap && !PhoneHudLayout.MatchHud;
            if (_canvas.enabled != show) _canvas.enabled = show;
            if (!show) return;
            Place(local.Role.Value == PlayerRole.Hunter);

            float ppm = FrameSize * .5f / ViewRadiusNow;
            Vector3 me = local.transform.position;
            float camYaw = cam.transform.eulerAngles.y;
            _map.sizeDelta = Vector2.one * _span * ppm;
            _map.pivot = new Vector2((me.x - _min.x) / _span, (me.z - _min.y) / _span);
            _map.anchoredPosition = Vector2.zero;
            _map.localEulerAngles = new Vector3(0f, 0f, camYaw);
            _arrow.localEulerAngles = new Vector3(0f, 0f, camYaw - local.transform.eulerAngles.y);

            _iconsUsed = 0;
            _markers.Clear();
            MapMarkers.Collect(local, match, _markers);
            foreach (var marker in _markers) Icon(marker.world, marker.color, marker.size, marker.pinned, me, camYaw, ppm);
            for (int i = _iconsUsed; i < _icons.Count; i++) if (_icons[i].gameObject.activeSelf) _icons[i].gameObject.SetActive(false);
            _status.text = CachedKitLine(local, match);
        }

        private void Place(bool diddy)
        {
            // (Checking the frame's height instead of a flag kept a guest's map at its build position, so a guest's lift
            // was never applied.)
            if (_placed && _diddyLayout == diddy) return;
            _placed = true; _diddyLayout = diddy;
            if (TouchControls.Enabled) { PlaceForTouch(); return; }
            float lift = diddy ? DiddyLift : GuestLift;
            _frame.anchoredPosition = _rim.anchoredPosition = new Vector2(-28f, lift);
            _status.rectTransform.anchoredPosition = new Vector2(-28f, diddy ? lift - 36f : lift + FrameSize + 6f);
        }

        // The whole right side belongs to the on-screen thumb cluster (TouchControlsHud), which on a wide phone reaches up
        // into the top-right corner, so on touch screens the map sits top left for both roles, its kit line under it.
        private void PlaceForTouch()
        {
            foreach (var rect in new[] { _frame, _rim, _status.rectTransform }) rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.up;
            _frame.anchoredPosition = _rim.anchoredPosition = new Vector2(28f, -TouchTop);
            _status.rectTransform.anchoredPosition = new Vector2(28f, -TouchTop - FrameSize - 6f);
            _status.alignment = TextAnchor.UpperLeft;
        }

        // A dot at a world position, turned with the map. Past the rim: pinned to the rim (pinned), or not drawn.
        private void Icon(Vector3 world, Color color, float size, bool pinned, Vector3 me, float camYaw, float ppm)
        {
            if (_iconsUsed >= _icons.Count) return;
            Vector2 offset = new Vector2(world.x - me.x, world.z - me.z) * ppm;
            offset = Rotate(offset, camYaw);
            float rim = FrameSize * .5f - size * .5f - 3f;
            if (offset.magnitude > rim) { if (!pinned) return; offset = offset.normalized * rim; }
            var icon = _icons[_iconsUsed++];
            if (!icon.gameObject.activeSelf) icon.gameObject.SetActive(true);
            icon.color = color; icon.rectTransform.sizeDelta = new Vector2(size, size);
            icon.rectTransform.anchoredPosition = offset;
        }

        private static Vector2 Rotate(Vector2 v, float degrees)
        {
            float r = degrees * Mathf.Deg2Rad, c = Mathf.Cos(r), s = Mathf.Sin(r);
            return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
        }

        // The line is the same for seconds at a time: build it only when something it shows changes (it was a new string
        // every frame, garbage the phones' HUD budget doesn't have room for).
        private (bool hunter, int pink, bool pinkUsed, bool half, bool shades, bool cloaked, int cloak, int decoys, string boost, string cloakKey, string decoyKey, bool pad) _kitKey;
        private string _kitText;
        private string CachedKitLine(NetworkPlayerCharacter local, MatchStateNetwork match)
        {
            bool hunter = local.Role.Value == PlayerRole.Hunter;
            var key = (hunter, hunter ? Mathf.RoundToInt(local.PinkRemaining.Value) : 0, hunter && local.PinkUsed.Value, hunter && match.PastHalfway,
                hunter && local.HasShades.Value, hunter && local.IsCloaked.Value, hunter ? Mathf.RoundToInt(local.CloakRemaining.Value) : 0,
                hunter ? 0 : local.Decoys.Value, GameControls.BoostLabel, GameControls.CloakLabel, GameControls.DecoyLabel, GameControls.UsingController);
            if (_kitText == null || !_kitKey.Equals(key)) { _kitKey = key; _kitText = KitLine(local, match); }
            return _kitText;
        }

        private static string KitLine(NetworkPlayerCharacter local, MatchStateNetwork match)
        {
            if (local.Role.Value == PlayerRole.Hunter)
            {
                string pink = local.PinkRemaining.Value > 0f ? $"PINK {local.PinkRemaining.Value:0}s"
                    : local.PinkUsed.Value ? "PINK USED"
                    : match.PastHalfway ? $"PINK READY [{GameControls.BoostLabel}]" : "PINK AT HALFTIME";
                string shades = !local.HasShades.Value ? "SHADES: FIND THEM"
                    : local.IsCloaked.Value ? $"INVISIBLE {local.CloakRemaining.Value:0}s [{GameControls.CloakLabel}]"
                    : $"SHADES {local.CloakRemaining.Value:0}/{DiddyPowerRules.CloakMaxSeconds:0}s [{GameControls.CloakLabel}]";
                return pink + "   ·   " + shades;
            }
            return local.Decoys.Value > 0 ? $"DECOYS {local.Decoys.Value} [{GameControls.DecoyLabel}]" : "NO DECOYS LEFT";
        }

        // ---------------------------------------------------------------- the map snapshot
        private void TakeSnapshot()
        {
            _snapshotTaken = true;
            if (gameObject.scene.name == HangoutWorldLayout.Scene || UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == HangoutWorldLayout.Scene)
            {
                _worldMap = WorldMapTexture.Get();
                HangoutWorldLayout.MapBounds(out _min, out _span);
                _mapImage.texture = _worldMap;
                return;
            }
            // Only the server registers the navmesh for its own sake (for the bots), so a client that joined someone's
            // game had none and its minimap never came up: load the map's navigation here too (a no-op on the host).
            BotNavigationWorld.EnsureReady();
            var triangulation = NavMesh.CalculateTriangulation();
            // No navmesh yet (it registers as the match sets up): try again in a moment.
            if (triangulation.vertices == null || triangulation.vertices.Length == 0) { _snapshotTaken = false; _retryAt = Time.unscaledTime + 1f; return; }
            var bounds = new Bounds(triangulation.vertices[0], Vector3.zero);
            foreach (var v in triangulation.vertices) bounds.Encapsulate(v);
            _span = Mathf.Max(bounds.size.x, bounds.size.z) + 20f;
            _min = new Vector2(bounds.center.x - _span * .5f, bounds.center.z - _span * .5f);

            var camGo = new GameObject("Minimap snapshot camera");
            var camera = camGo.AddComponent<Camera>();
            camera.enabled = false; camera.orthographic = true; camera.orthographicSize = _span * .5f;
            // From above the map, outside the occlusion bake's view volume: draw everything, as the bake can't speak for this view.
            camera.useOcclusionCulling = false;
            camera.transform.SetPositionAndRotation(new Vector3(bounds.center.x, bounds.max.y + 80f, bounds.center.z), Quaternion.Euler(90f, 0f, 0f));
            camera.nearClipPlane = 1f; camera.farClipPlane = bounds.size.y + 200f;
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.05f, .06f, .07f, 1f);
            var data = camGo.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = false; data.renderShadows = false;
            if (_snapshot == null) _snapshot = new RenderTexture(SnapshotSize, SnapshotSize, 24, RenderTextureFormat.ARGB32) { name = "Minimap" };

            // Lift the night for the snapshot only, then put everything back.
            var mode = RenderSettings.ambientMode; var flat = RenderSettings.ambientLight; bool fog = RenderSettings.fog;
            var sky = RenderSettings.ambientSkyColor; var equator = RenderSettings.ambientEquatorColor; var ground = RenderSettings.ambientGroundColor;
            try
            {
                RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(.85f, .85f, .9f); RenderSettings.fog = false;
                DynamicGI.UpdateEnvironment();
                // The whole map from above: pieces the mist hides from the player's camera are drawn too.
                FogDetailCulling.Suspend(true);
                RenderPipeline.SubmitRenderRequest(camera, new RenderPipeline.StandardRequest { destination = _snapshot });
            }
            catch (System.Exception error) { Debug.LogWarning("[Minimap] snapshot failed: " + error.Message); }
            finally
            {
                FogDetailCulling.Suspend(false);
                RenderSettings.ambientMode = mode; RenderSettings.ambientLight = flat; RenderSettings.fog = fog;
                RenderSettings.ambientSkyColor = sky; RenderSettings.ambientEquatorColor = equator; RenderSettings.ambientGroundColor = ground;
                DynamicGI.UpdateEnvironment();
                Destroy(camGo);
            }
            _mapImage.texture = _snapshot;
        }

        private void OnDestroy()
        {
            if (Active == this) Active = null;
            if (_snapshot != null) { _snapshot.Release(); Destroy(_snapshot); }
        }

        // ---------------------------------------------------------------- generated sprites
        internal static Sprite Circle => _circle ??= MakeSprite(64, (x, y, r) => Mathf.Clamp01(r * 32f - Mathf.Sqrt(x * x + y * y) * 32f + .5f));
        internal static Sprite Ring => _ring ??= MakeSprite(128, (x, y, r) => { float d = Mathf.Sqrt(x * x + y * y); return Mathf.Clamp01(1f - Mathf.Abs(d - .97f) * 64f); });
        internal static Sprite Triangle => _triangle ??= MakeSprite(32, (x, y, r) => y > -1f && Mathf.Abs(x) < (1f - y) * .5f ? 1f : 0f);

        // Coordinates are -1..1 across the sprite; r is the radius (1).
        private static Sprite MakeSprite(int size, System.Func<float, float, float, float> alpha)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Minimap sprite" };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (x + .5f) / size * 2f - 1f, v = (y + .5f) / size * 2f - 1f;
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(alpha(u, v, 1f)) * 255));
                }
            texture.SetPixels32(pixels); texture.Apply();
            return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(.5f, .5f), size);
        }
    }
}
