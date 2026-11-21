using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.UI;
using W = ProjectHollywood.Gameplay.HangoutWorldLayout;

namespace ProjectHollywood.UI
{
    /// <summary>
    /// The open world's lines on screen (HangoutWorldLayout, WorldTripRules): the trip countdown everyone sees across the
    /// top (HEADING TO DETROIT IN 4 · JAY IS AT THE GATE · BACK OUT TO CANCEL), and in the open world itself, where you are,
    /// how far the gate at the end of your road is, and your speed when you're driving. Presentation only.
    /// </summary>
    [DefaultExecutionOrder(240)]
    public sealed class WorldTripHud : MonoBehaviour
    {
        private static WorldTripHud _instance;
        private Canvas _canvas;
        private Text _banner, _place, _speed;
        private RectTransform _bannerBack;
        private float _nextPlaceAt;
        private string _placeText = "";
        private int _shownSpeed = -1;
        private WorldTripState _shownTrip;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (_instance != null || (Application.isBatchMode && SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)) return;
            var go = new GameObject("WorldTripHud");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<WorldTripHud>();
        }

        private void Awake()
        {
            var go = new GameObject("World trip canvas", typeof(RectTransform));
            go.transform.SetParent(transform, false);
            _canvas = go.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay; _canvas.sortingOrder = 40;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; UiScale.Apply(scaler, new Vector2(1920, 1080)); scaler.matchWidthOrHeight = .5f;
            var group = go.AddComponent<CanvasGroup>(); group.interactable = false; group.blocksRaycasts = false;
            var safe = new GameObject("Safe area", typeof(RectTransform)).GetComponent<RectTransform>();
            safe.SetParent(go.transform, false); safe.anchorMin = Vector2.zero; safe.anchorMax = Vector2.one; safe.offsetMin = safe.offsetMax = Vector2.zero;
            safe.gameObject.AddComponent<SafeAreaFitter>();

            _bannerBack = UiFactory.CreatePanel(safe, "Trip banner", new Vector2(.14f, .80f), new Vector2(.86f, .87f), Vector2.zero, Vector2.zero, new Color(0f, 0f, 0f, .62f));
            _bannerBack.GetComponent<Image>().raycastTarget = false;
            _banner = Label(_bannerBack, "Trip countdown", 26, TextAnchor.MiddleCenter, new Color(1f, .86f, .42f), Vector2.zero, Vector2.one, true);
            _place = Label(safe, "Where you are", 18, TextAnchor.UpperCenter, new Color(.92f, .92f, .88f, .92f), new Vector2(.25f, .925f), new Vector2(.75f, .965f), true);
            _speed = Label(safe, "Speed", 30, TextAnchor.LowerCenter, new Color(.95f, .95f, .92f, .95f), new Vector2(.42f, .03f), new Vector2(.58f, .1f), true);
            _canvas.enabled = false;
        }

        private static Text Label(Transform parent, string name, int size, TextAnchor anchor, Color color, Vector2 min, Vector2 max, bool bold)
        {
            var text = UiFactory.CreateText(parent, name, "", size, anchor, color, min, max, Vector2.zero, Vector2.zero);
            HollywoodUiTheme.ApplyDisplayFont(text, bold);
            text.raycastTarget = false; text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.gameObject.AddComponent<Shadow>().effectColor = new Color(0f, 0f, 0f, .75f);
            return text;
        }

        private void LateUpdate()
        {
            var match = MatchStateNetwork.Instance;
            var local = NetworkPlayerCharacter.LocalPlayer;
            bool live = match != null && match.IsSpawned && match.IsHangout && match.WorldSession.Value && match.Phase.Value == MatchPhase.Playing &&
                local != null && local.IsSpawned && !LoadingScreen.Visible && !PhotoMode.Active;
            if (_canvas.enabled != live) _canvas.enabled = live;
            if (!live) return;

            var trip = match.WorldTrip.Value;
            bool counting = trip.stage == TripStage.Countdown;
            if (_bannerBack.gameObject.activeSelf != counting) _bannerBack.gameObject.SetActive(counting);
            if (counting && !trip.Equals(_shownTrip))
                _banner.text = WorldTripRules.Countdown(trip.road, trip.toWorld, trip.secondsLeft, trip.starter.ToString());
            _shownTrip = trip;

            bool world = match.InOpenWorldScene;
            if (_place.enabled != world) _place.enabled = world;
            if (world && Time.unscaledTime >= _nextPlaceAt)
            {
                _nextPlaceAt = Time.unscaledTime + .5f;
                _placeText = PlaceLine(local.transform.position);
                _place.text = _placeText;
            }
            var car = world ? local.RidingVehicle : null;
            bool driving = car != null && car.Driver == local;
            if (_speed.enabled != driving) _speed.enabled = driving;
            if (driving)
            {
                int kmh = Mathf.RoundToInt(Mathf.Abs(car.SpeedMetresPerSecond) * 3.6f);
                if (kmh != _shownSpeed) { _shownSpeed = kmh; _speed.text = kmh + " KM/H"; }
            }
        }

        /// <summary>"THE PINE HILLS · NEW YORK GATE 3.4 KM" on a road, "FOUR CORNERS" in the hub.</summary>
        public static string PlaceLine(Vector3 p)
        {
            if (W.InHubZone(p.x, p.z)) return "FOUR CORNERS · THE LOOP";
            var near = W.Nearest(p.x, p.z);
            if (near.road < 0) return "FOUR CORNERS";
            var road = W.Roads[near.road];
            float left = Mathf.Max(0f, road.length - near.s) / 1000f;
            string distance = left < .1f ? "AT THE GATE" : $"{road.destinationLabel} GATE {left:0.0} KM";
            return $"{W.Info(near.land).name} · {distance}";
        }
    }
}
