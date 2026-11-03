using System.Collections.Generic;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    // The full-screen MAP: the minimap's top-down snapshot of the whole estate, north up, cropped to where the game is
    // played, with the places named, you as an arrow, and the same markers the corner map shows (MapMarkers), plus a
    // legend for your side. M opens it from the match (and shuts it); pads and touch screens open it from the pause menu.
    // Like the rest of this menu a solo match stops while it's open, and a multiplayer one carries on (the markers move).
    public sealed partial class PlayerMenuUI
    {
        private const int MapIconPool = 40;
        /// <summary>Places named on the map: the label and where it sits (MapLandmarks.Map.places).</summary>
        private static (string label, Vector3 at)[] MapPlaces => MapLandmarks.Current.places;

        private bool _mapDirect;
        private RawImage _mapImage;
        private RectTransform _mapYou;
        private Text _mapStatus;
        private readonly List<Image> _mapIcons = new List<Image>();
        private readonly List<MapMarker> _mapMarkers = new List<MapMarker>();
        private Vector2 _mapMin;
        private float _mapSize;

        /// <summary>The match has a map picture to show (Detroit, once the corner map has taken its snapshot).</summary>
        public static bool MapAvailable => MinimapHud.Active != null && MinimapHud.Active.Snapshot != null && MinimapHud.Active.WorldSpan > 1f;

        /// <summary>Straight to the map from the match (M): Back or M again returns to the match.</summary>
        public void OpenMap()
        {
            if (!MapAvailable) return;
            Begin(true);
            ShowMap(true);
        }

        private void ShowMap(bool direct)
        {
            var minimap = MinimapHud.Active;
            if (minimap == null || minimap.Snapshot == null) { ShowPause(); return; }
            _mapDirect = direct;
            Build("MAP", Page.Map);
            _mapStatus = Label("", .045f, .81f, .95f, .88f, 16);
            _mapStatus.supportRichText = true;

            // The part of the world shown: every landmark and stash with a margin, as a square, inside the snapshot.
            Vector2 lo = new Vector2(float.MaxValue, float.MaxValue), hi = new Vector2(float.MinValue, float.MinValue);
            foreach (var spot in MapLandmarks.Current.phones) Grow(spot.position);
            foreach (var spot in MapLandmarks.Current.stashes) Grow(spot.position);
            void Grow(Vector3 p) { lo = Vector2.Min(lo, new Vector2(p.x, p.z)); hi = Vector2.Max(hi, new Vector2(p.x, p.z)); }
            _mapSize = Mathf.Min(Mathf.Max(hi.x - lo.x, hi.y - lo.y) + 70f, minimap.WorldSpan);
            Vector2 centre = (lo + hi) * .5f;
            _mapMin = centre - Vector2.one * _mapSize * .5f;
            _mapMin = Vector2.Max(minimap.WorldMin, Vector2.Min(_mapMin, minimap.WorldMin + Vector2.one * (minimap.WorldSpan - _mapSize)));

            // A square frame, as big as the space left of the legend allows, the map inset in it.
            var area = new GameObject("MapArea", typeof(RectTransform)).GetComponent<RectTransform>();
            area.SetParent(_panel, false);
            area.anchorMin = new Vector2(.045f, .055f); area.anchorMax = new Vector2(.615f, .80f); area.offsetMin = area.offsetMax = Vector2.zero;
            var frame = UiFactory.CreatePanel(area, "MapFrame", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Color(0f, 0f, 0f, .6f));
            frame.GetComponent<Image>().raycastTarget = false;
            var fitter = frame.gameObject.AddComponent<AspectRatioFitter>();
            fitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent; fitter.aspectRatio = 1f;
            var frameEdge = UiFactory.CreatePanel(frame, "MapEdge", Vector2.zero, Vector2.one, new Vector2(3f, 3f), new Vector2(-3f, -3f), new Color(.97f, .78f, .34f, .35f));
            frameEdge.GetComponent<Image>().raycastTarget = false;
            var imageGo = new GameObject("MapImage", typeof(RectTransform), typeof(RawImage));
            var rect = (RectTransform)imageGo.transform;
            rect.SetParent(frame, false);
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = new Vector2(5f, 5f); rect.offsetMax = new Vector2(-5f, -5f);
            _mapImage = imageGo.GetComponent<RawImage>();
            _mapImage.texture = minimap.Snapshot; _mapImage.raycastTarget = false;
            _mapImage.color = new Color(.86f, .88f, .92f, 1f);
            _mapImage.uvRect = new Rect((_mapMin - minimap.WorldMin) / minimap.WorldSpan, Vector2.one * (_mapSize / minimap.WorldSpan));

            // Place names on dark plates, so they read over roofs and trees alike.
            foreach (var (label, at) in MapPlaces)
            {
                Vector2 uv = MapUv(new Vector3(at.x, 0f, at.z));
                var plate = UiFactory.CreatePanel(rect, "Place " + label, uv, uv, Vector2.zero, Vector2.zero, new Color(.02f, .025f, .035f, .72f));
                plate.GetComponent<Image>().raycastTarget = false;
                var text = UiFactory.CreateText(plate, "Name", label, 15, TextAnchor.MiddleCenter, new Color(1f, .95f, .82f, 1f),
                    Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                text.raycastTarget = false;
                HollywoodUiTheme.ApplyDisplayFont(text, true);
                plate.sizeDelta = new Vector2(text.preferredWidth + 14f, 22f);
            }

            _mapIcons.Clear();
            for (int i = 0; i < MapIconPool; i++)
            {
                var icon = new GameObject("Marker", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                icon.rectTransform.SetParent(rect, false); icon.sprite = MinimapHud.Circle; icon.raycastTarget = false;
                icon.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, .7f);
                icon.gameObject.SetActive(false);
                _mapIcons.Add(icon);
            }
            var you = new GameObject("You", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            _mapYou = you.rectTransform; _mapYou.SetParent(rect, false); _mapYou.sizeDelta = new Vector2(18f, 21f);
            you.sprite = MinimapHud.Triangle; you.color = Color.white; you.raycastTarget = false;
            you.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, .9f);

            BuildMapLegend();
            Label(TouchControls.Active ? "PAUSE or Back closes the map" : GameControls.UsingController ? $"[{GameControls.East}] Back" : "[M / Esc] Close the map",
                .65f, .165f, .955f, .225f, 14);
            Button("MapBackButton", "BACK", .65f, .065f, .955f, .16f, Back);
            Finish("MapBackButton");
            UpdateMap();
        }

        private void BuildMapLegend()
        {
            var local = NetworkPlayerCharacter.LocalPlayer;
            bool diddy = LocalIsDiddy, traitor = LocalIsTraitor;
            var lines = new List<(Color color, string text, bool arrow)> { (Color.white, "You (pointing the way you face)", true) };
            if (diddy)
            {
                lines.Add((MapMarkers.PhoneColor, MapMarkers.Describe(MapMarkerKind.Phone), false));
                lines.Add((MapMarkers.TableColor, "Your traitor / a free signing table", false));
                lines.Add((new Color(.75f, .55f, 1f), MapMarkers.Describe(MapMarkerKind.Event), false));
                lines.Add((MapMarkers.TrapColor, MapMarkers.Describe(MapMarkerKind.Trap), false));
                lines.Add((XRayVision.HotColour, MapMarkers.Describe(MapMarkerKind.Seen), false));
                lines.Add((ShadesPresenter.CaseColour, MapMarkers.Describe(MapMarkerKind.Find), false));
            }
            else
            {
                lines.Add((MapMarkers.PhoneColor, MapMarkers.Describe(MapMarkerKind.Phone), false));
                lines.Add((MapMarkers.ExitColor, MapMarkers.Describe(MapMarkerKind.Exit) + " (after enough receipts are sent)", false));
                lines.Add((MapMarkers.ReceiptColor, MapMarkers.Describe(MapMarkerKind.Receipt), false));
                lines.Add((MapMarkers.MateColor, MapMarkers.Describe(MapMarkerKind.Teammate), false));
                lines.Add((MapMarkers.DownColor, MapMarkers.Describe(MapMarkerKind.Downed), false));
                lines.Add((TeamPingRules.ColorOf(TeamPing.Route), MapMarkers.Describe(MapMarkerKind.Ping), false));
                if (traitor) lines.Add((MapMarkers.DiddyColor, MapMarkers.Describe(MapMarkerKind.Diddy), false));
            }
            var heading = Label("LEGEND", .65f, .73f, .955f, .79f, 17);
            heading.color = HollywoodUiTheme.Gold;
            for (int i = 0; i < lines.Count; i++)
            {
                float y = .675f - i * .062f;
                var dot = new GameObject("Legend dot", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                dot.rectTransform.SetParent(_panel, false);
                dot.rectTransform.anchorMin = dot.rectTransform.anchorMax = new Vector2(.665f, y);
                dot.rectTransform.sizeDelta = lines[i].arrow ? new Vector2(14f, 16f) : new Vector2(12f, 12f);
                dot.sprite = lines[i].arrow ? MinimapHud.Triangle : MinimapHud.Circle; dot.color = lines[i].color; dot.raycastTarget = false;
                Label(lines[i].text, .685f, y - .03f, .955f, y + .03f, 14);
            }
            Label(diddy ? "Hidden guests never show here. Listen for their burner phones ringing."
                    : "Hidden teammates don't show. Diddy never does: keep your eyes open.",
                .65f, .235f, .955f, .315f, 13).alignment = TextAnchor.UpperLeft;
        }

        // A world position as a point on the shown square (0..1 both ways, north up).
        private Vector2 MapUv(Vector3 world) => new Vector2((world.x - _mapMin.x) / _mapSize, (world.z - _mapMin.y) / _mapSize);

        private void UpdateMap()
        {
            if (_page != Page.Map || _mapImage == null) return;
            var local = NetworkPlayerCharacter.LocalPlayer;
            var match = MatchStateNetwork.Instance;
            if (local == null || !local.IsSpawned || match == null || !match.IsSpawned) { _mapYou.gameObject.SetActive(false); return; }

            _mapMarkers.Clear();
            MapMarkers.Collect(local, match, _mapMarkers);
            int used = 0;
            foreach (var marker in _mapMarkers)
            {
                if (used >= _mapIcons.Count) break;
                Vector2 uv = MapUv(marker.world);
                bool outside = uv.x < 0f || uv.x > 1f || uv.y < 0f || uv.y > 1f;
                if (outside && !marker.pinned) continue;
                uv = new Vector2(Mathf.Clamp(uv.x, .015f, .985f), Mathf.Clamp(uv.y, .015f, .985f));
                var icon = _mapIcons[used++];
                if (!icon.gameObject.activeSelf) icon.gameObject.SetActive(true);
                icon.color = marker.color;
                icon.rectTransform.anchorMin = icon.rectTransform.anchorMax = uv;
                icon.rectTransform.anchoredPosition = Vector2.zero;
                icon.rectTransform.sizeDelta = Vector2.one * (marker.size + 3f);
            }
            for (int i = used; i < _mapIcons.Count; i++) if (_mapIcons[i].gameObject.activeSelf) _mapIcons[i].gameObject.SetActive(false);

            bool here = local.IsAlive.Value && local.Role.Value != PlayerRole.Spectator && !local.HasEscaped.Value;
            _mapYou.gameObject.SetActive(here);
            if (here)
            {
                Vector2 uv = MapUv(local.transform.position);
                _mapYou.anchorMin = _mapYou.anchorMax = new Vector2(Mathf.Clamp01(uv.x), Mathf.Clamp01(uv.y));
                _mapYou.anchoredPosition = Vector2.zero;
                _mapYou.localEulerAngles = new Vector3(0f, 0f, -local.transform.eulerAngles.y);
                // A slow pulse so you find yourself at a glance.
                _mapYou.localScale = Vector3.one * (1f + .14f * Mathf.Sin(Time.unscaledTime * 5f));
            }
            _mapStatus.text = MapStatus(local, match, here);
        }

        private static string MapStatus(NetworkPlayerCharacter local, MatchStateNetwork match, bool here)
        {
            string where = !here ? "You're out of this round: watching." : "You're " + AreaPhrase(local.transform.position) + ".";
            if (!match.ReceiptMode.Value) return where;
            string progress = match.Raid.Value != RaidStage.None
                ? $"Guests escaped: {match.EscapedCount.Value}/{match.EscapesNeededToWin} needed to win"
                : $"Receipts sent: {match.ReceiptsLeaked.Value}/{match.ReceiptsRequired.Value}";
            string next = local != null && local.IsSpawned ? "   ·   " + GameplayHudUI.ReceiptNextAction(match, local) : "";
            return where + "   ·   " + progress + next;
        }

        private static string AreaPhrase(Vector3 p)
        {
            if (MapLandmarks.Current.areaPhrase != null) return MapLandmarks.Current.areaPhrase(p);
            switch (MapLandmarks.Current.Area(p))
            {
                case MapLandmarks.Club: return "down in <b>THE CLUB</b>, under the mansion";
                case MapLandmarks.Houses: return $"on <b>{MapLandmarks.Current.houseStreet}</b>";
                case MapLandmarks.Dispensary: return "in <b>HEXLEAF</b>, the dispensary";
                case MapLandmarks.Salvage: return "in <b>BAD BOY SALVAGE</b>";
                case MapLandmarks.PartyLot: return "at <b>THE PARTY LOT</b>";
                case MapLandmarks.WalDebt: return "in <b>WAL-DEBT</b>";
                case MapLandmarks.Combover: return "at <b>COMBOVER BURGER</b>";
                case MapLandmarks.Mansion: return p.y > 3f ? "upstairs in <b>THE MANSION</b>" : "at <b>THE MANSION</b>";
                default: return "outside, on the grounds";
            }
        }
    }
}
