using System.Collections.Generic;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    // HUD layer for "Leak the Receipts": objective strip, announcements, feed, shouts and world markers.
    public partial class GameplayHudUI
    {
        private const int MarkerPool = 20;
        private Canvas _receiptCanvas;
        private RectTransform _receiptRoot;
        private RectTransform _objectiveStrip;
        private Text _objectiveText;
        private Image _objectiveFill;
        private Text _bannerText;
        private Text _feedText;
        private Text _shoutText;
        private Text _shookText;
        private RectTransform _uploadPanel;
        private Image _uploadFill;
        private Text _uploadLabel;
        private readonly List<Text> _markers = new List<Text>();
        private readonly List<Image> _markerPins = new List<Image>(), _markerArrows = new List<Image>();
        private readonly Queue<(string text, Color color)> _bannerQueue = new Queue<(string, Color)>();
        private readonly List<(string text, float at)> _feed = new List<(string, float)>();
        private readonly List<(Vector3 position, float at, float range)> _rings = new List<(Vector3, float, float)>();
        private readonly List<(Vector3 position, float at)> _snitches = new List<(Vector3, float)>();
        private float _bannerUntil, _shoutUntil, _flashUntil, _introUntil, _bannerShownAt = -10f;
        private Vector3 _shoutAt;
        private Image _flashOverlay;
        private RectTransform _introCard;
        private Image _introAccent;
        private Text _introTitle, _introBody;
        private const float IntroSeconds = 9f, IntroRise = 14f;
        // Once the player has moved this far the card has done its job and fades out within IntroLeaveSeconds.
        private const float IntroLeaveMetres = 6f, IntroLeaveSeconds = 1.2f, IntroMinSeconds = 3.5f;
        private Vector3 _introFrom; private bool _introHasFrom;
        private MatchPhase _introPhase = MatchPhase.WaitingForPlayers;

        private void BuildReceiptHud(Transform parent)
        {
            _receiptCanvas = parent.GetComponentInParent<Canvas>();
            var rootObject = new GameObject("ReceiptsHud", typeof(RectTransform));
            rootObject.transform.SetParent(parent, false);
            _receiptRoot = rootObject.GetComponent<RectTransform>();
            _receiptRoot.anchorMin = Vector2.zero; _receiptRoot.anchorMax = Vector2.one;
            _receiptRoot.offsetMin = _receiptRoot.offsetMax = Vector2.zero;

            _flashOverlay = Panel(_receiptRoot, "PaparazziFlash", Vector2.zero, Vector2.one, new Color(1f, 1f, 1f, 0f)).GetComponent<Image>();

            for (int i = 0; i < MarkerPool; i++)
            {
                var marker = UiFactory.CreateText(_receiptRoot, "WorldMarker", "", 13, TextAnchor.MiddleCenter, Color.white,
                    Vector2.zero, Vector2.zero, new Vector2(-90f, -14f), new Vector2(90f, 14f));
                marker.fontStyle = FontStyle.Bold; marker.raycastTarget = false;
                // One line, always: a label that wrapped at the screen edge read as two markers.
                marker.horizontalOverflow = HorizontalWrapMode.Overflow;
                marker.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, .85f);
                _markerPins.Add(MarkerShape(marker.transform, "Pin", HudSprites.Diamond, 13f));
                _markerArrows.Add(MarkerShape(marker.transform, "EdgeArrow", HudSprites.Arrow, 22f));
                marker.gameObject.SetActive(false);
                _markers.Add(marker);
            }

            _objectiveStrip = Panel(_receiptRoot, "ReceiptObjective", new Vector2(.34f, .855f), new Vector2(.66f, .9f), new Color(.035f, .045f, .055f, .84f));
            var bar = Panel(_objectiveStrip, "ObjectiveBar", new Vector2(.02f, .08f), new Vector2(.98f, .2f), new Color(.14f, .17f, .18f, 1f));
            _objectiveFill = Panel(bar, "ObjectiveFill", Vector2.zero, new Vector2(0f, 1f), new Color(.98f, .8f, .3f, 1f)).GetComponent<Image>();
            _objectiveText = Label(_objectiveStrip, "ObjectiveText", "", 13, FontStyle.Bold, Color.white, new Vector2(.02f, .22f), new Vector2(.98f, 1f));
            _objectiveText.alignment = TextAnchor.MiddleCenter;

            _bannerText = UiFactory.CreateText(_receiptRoot, "ReceiptBanner", "", 22, TextAnchor.MiddleCenter, Color.white,
                new Vector2(.12f, .72f), new Vector2(.88f, .83f), Vector2.zero, Vector2.zero);
            _bannerText.fontStyle = FontStyle.Bold; _bannerText.raycastTarget = false;
            _bannerText.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, .9f);

            _feedText = UiFactory.CreateText(_receiptRoot, "ReceiptFeed", "", 12, TextAnchor.UpperRight, Color.white,
                new Vector2(.58f, .52f), new Vector2(.985f, .84f), Vector2.zero, Vector2.zero);
            _feedText.raycastTarget = false;
            _feedText.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, .85f);

            _shoutText = UiFactory.CreateText(_receiptRoot, "ShoutText", "", 64, TextAnchor.MiddleCenter, new Color(1f, .82f, .2f),
                new Vector2(.1f, .42f), new Vector2(.9f, .66f), Vector2.zero, Vector2.zero);
            _shoutText.fontStyle = FontStyle.BoldAndItalic; _shoutText.raycastTarget = false;
            _shoutText.gameObject.AddComponent<Outline>().effectColor = new Color(.25f, 0f, 0f, 1f);

            _shookText = UiFactory.CreateText(_receiptRoot, "ShookText", "SHOOK!", 30, TextAnchor.MiddleCenter, new Color(1f, .35f, .3f),
                new Vector2(.3f, .3f), new Vector2(.7f, .38f), Vector2.zero, Vector2.zero);
            _shookText.fontStyle = FontStyle.Bold; _shookText.raycastTarget = false;
            _shookText.gameObject.AddComponent<Outline>().effectColor = Color.black;

            _uploadPanel = Panel(_receiptRoot, "UploadPanel", new Vector2(.36f, .2f), new Vector2(.64f, .25f), new Color(.035f, .045f, .055f, .88f));
            var uploadBar = Panel(_uploadPanel, "UploadBar", new Vector2(.03f, .12f), new Vector2(.97f, .38f), new Color(.14f, .17f, .18f, 1f));
            _uploadFill = Panel(uploadBar, "UploadFill", Vector2.zero, new Vector2(0f, 1f), new Color(.4f, 1f, .5f, 1f)).GetComponent<Image>();
            _uploadLabel = Label(_uploadPanel, "UploadLabel", "LEAKING TO THE FEDS...", 12, FontStyle.Bold, Color.white, new Vector2(.03f, .42f), new Vector2(.97f, .98f));
            _uploadLabel.alignment = TextAnchor.MiddleCenter;

            // The left side, between the role card and the vitals: the middle of the screen belongs to the crosshair and your
            // character, and the chase and announcement banners used to land on this card when a match opened with Diddy
            // in sight.
            _introCard = Panel(_receiptRoot, "RoleIntroCard", new Vector2(.018f, .34f), new Vector2(.33f, .64f), new Color(.035f, .045f, .055f, .82f));
            _introAccent = Panel(_introCard, "IntroAccent", new Vector2(0f, 0f), new Vector2(.008f, 1f), HollywoodUiTheme.Coral).GetComponent<Image>();
            _introTitle = Label(_introCard, "IntroTitle", "", 19, FontStyle.Bold, new Color(1f, .82f, .3f), new Vector2(.06f, .8f), new Vector2(.96f, .96f));
            _introTitle.alignment = TextAnchor.MiddleLeft;
            _introBody = Label(_introCard, "IntroBody", "", 12, FontStyle.Normal, Color.white, new Vector2(.06f, .04f), new Vector2(.95f, .78f));
            _introBody.alignment = TextAnchor.UpperLeft;
            _introBody.lineSpacing = 1.12f;
            _introCard.gameObject.SetActive(false);
            BuildCompactObjectivePresentation();
            SkinReceiptHud();

            MatchStateNetwork.GadgetUsed += OnGadgetUsedHud;
            MatchStateNetwork.SnitchSpotted += OnSnitchSpotted;
            MatchStateNetwork.Announced += OnReceiptAnnouncement;
            MatchStateNetwork.RingHeard += OnRingHeard;
            MatchStateNetwork.ShoutHeard += OnShoutHeard;
        }

        private void OnDestroy()
        {
            MatchStateNetwork.GadgetUsed -= OnGadgetUsedHud;
            MatchStateNetwork.SnitchSpotted -= OnSnitchSpotted;
            MatchStateNetwork.Announced -= OnReceiptAnnouncement;
            MatchStateNetwork.RingHeard -= OnRingHeard;
            MatchStateNetwork.ShoutHeard -= OnShoutHeard;
        }

        private void OnReceiptAnnouncement(AnnouncementKind kind, string text)
        {
            Color color = kind switch
            {
                AnnouncementKind.Leak => new Color(.45f, 1f, .55f),
                AnnouncementKind.Elimination => new Color(1f, .45f, .35f),
                AnnouncementKind.Escape => new Color(.45f, .85f, 1f),
                AnnouncementKind.Raid => new Color(1f, .3f, .3f),
                AnnouncementKind.Shred => new Color(.98f, .8f, .3f),
                AnnouncementKind.Stun => new Color(.85f, .55f, 1f),
                AnnouncementKind.Dare => new Color(1f, .82f, .3f),
                AnnouncementKind.Deal => new Color(1f, .72f, .2f),
                AnnouncementKind.Event => new Color(1f, .45f, .9f),
                AnnouncementKind.Clock => new Color(1f, .62f, .25f),
                _ => Color.white
            };
            if (kind == AnnouncementKind.Elimination || kind == AnnouncementKind.Leak || kind == AnnouncementKind.Escape ||
                kind == AnnouncementKind.Shred || kind == AnnouncementKind.Stun || kind == AnnouncementKind.Deal ||
                (kind == AnnouncementKind.Dare && text.Contains("PULLED OFF")))
            {
                _feed.Add(($"<color=#{ColorUtility.ToHtmlStringRGB(color)}>{text}</color>", Time.time));
                if (_feed.Count > 5) _feed.RemoveAt(0);
            }
            if (kind != AnnouncementKind.Elimination) _bannerQueue.Enqueue((text, color));
        }

        private void OnRingHeard(Vector3 position, float range) => _rings.Add((position, Time.time, range));

        private void OnSnitchSpotted(Vector3 position) => _snitches.Add((position, Time.time));

        private void OnGadgetUsedHud(Gadget gadget, Vector3 from, Vector3 to, bool hit)
        {
            var local = NetworkPlayerCharacter.LocalPlayer;
            if (local == null || gadget != Gadget.PaparazziCamera) return;
            // Diddy eats the flash; anyone else standing close gets a lighter one.
            if (hit && local.Role.Value == PlayerRole.Hunter) _flashUntil = Time.time + 1.6f;
            else if (Vector3.Distance(local.transform.position, from) < 6f) _flashUntil = Mathf.Max(_flashUntil, Time.time + .35f);
        }

        private void UpdateIntroCard(MatchStateNetwork match, NetworkPlayerCharacter local)
        {
            if (match.Phase.Value != _introPhase)
            {
                if (match.Phase.Value == MatchPhase.Playing) { _introUntil = Time.time + IntroSeconds; _introHasFrom = false; }
                _introPhase = match.Phase.Value;
            }
            // Moving off: the player has read it (or doesn't need it); let it go early.
            if (local != null && local.IsSpawned && Time.time < _introUntil)
            {
                if (!_introHasFrom) { _introFrom = local.transform.position; _introHasFrom = true; }
                float shown = IntroSeconds - (_introUntil - Time.time);
                if (shown > IntroMinSeconds && (local.transform.position - _introFrom).sqrMagnitude > IntroLeaveMetres * IntroLeaveMetres)
                    _introUntil = Mathf.Min(_introUntil, Time.time + IntroLeaveSeconds);
            }
            bool show = Time.time < _introUntil && local != null && local.IsSpawned && !PlayerMenuUI.IsOpen;
            _introCard.gameObject.SetActive(show);
            if (!show) return;
            bool hunter = local.Role.Value == PlayerRole.Hunter;
            string shout = GameControls.Hint("D-PAD DOWN", "TAKE THAT!", "Z");
            string gadgetKey = GameControls.Hint(GameControls.RB, "GADGET", "Z");
            if (match.ReceiptMode.Value)
            {
                SetIntroHeadline(hunter ? "YOU'RE DIDDY. NOBODY LEAVES." : "YOU'RE AT DIDDY'S PARTY. GET OUT.");
                _introBody.text = IntroBodyText(hunter
                    ? string.Join("\n", "Guests are hunting for receipts to leak to the Feds.",
                        "Listen for ringing burner phones. Shred any receipt you find.",
                        $"Down a guest, then finish them, or [{GameControls.InteractLabel}] carry them to a signing table: one 360 Deal a match buys a secret traitor.",
                        $"[{shout}] TAKE THAT! makes guests drop everything.  [{GameControls.BoostLabel}] pink cocaine from halftime.",
                        "Find the Blackout Shades to go invisible. Keep the gates locked until time runs out.")
                    : string.Join("\n", "1. Find receipts in the houses (your burner rings, he can hear it).",
                        "2. Leak them at an FBI TIP LINE payphone.",
                        "3. When the Feds blow the gate, RUN for the EXIT.",
                        $"Crouch by a wall or under a table to vanish into cover.  [{GameControls.DecoyLabel}] throws a decoy burner.",
                        $"Stun him with a camera, subpoena or air horn [{gadgetKey}].  Watch out for party events!"));
            }
            else
            {
                SetIntroHeadline(hunter ? "YOU'RE DIDDY." : "SURVIVE DIDDY.");
                _introBody.text = IntroBodyText(hunter
                    ? string.Join("\n", "Track down every guest.", $"[{shout}] TAKE THAT! shakes up anyone nearby.")
                    : string.Join("\n", "Hide, heal and outlast all three rounds.",
                        $"Grab a camera, subpoena or air horn and stun him with [{gadgetKey}]."));
            }
            float alpha = Mathf.Clamp01(_introUntil - Time.time);
            // In: a quick fade and a small rise into place. Out: the last second fades.
            float age = IntroSeconds - (_introUntil - Time.time);
            float arrive = Mathf.Clamp01(age / .35f);
            alpha = Mathf.Min(alpha, arrive);
            _introCard.anchoredPosition = new Vector2(0f, -IntroRise * (1f - arrive) * (1f - arrive));
            if (_introGroup != null) SetIntroAlpha(alpha);
            else
            {
                _introCard.GetComponent<Image>().canvasRenderer.SetAlpha(alpha);
                _introAccent.canvasRenderer.SetAlpha(alpha);
                _introTitle.canvasRenderer.SetAlpha(alpha);
                _introBody.canvasRenderer.SetAlpha(alpha);
            }
        }

        private void OnShoutHeard(Vector3 position, string line)
        {
            var local = NetworkPlayerCharacter.LocalPlayer;
            if (local != null && Vector3.Distance(local.transform.position, position) > 34f && local.Role.Value != PlayerRole.Hunter) return;
            _shoutText.text = line;
            _shoutUntil = Time.time + 1.4f;
            _shoutAt = position;
        }

        private void UpdateReceiptHud(MatchStateNetwork match, NetworkPlayerCharacter local)
        {
            if (_receiptRoot == null) return;
            bool playing = match != null && match.IsSpawned && match.Phase.Value == MatchPhase.Playing;
            bool active = playing && match.ReceiptMode.Value && local != null && local.IsSpawned;
            bool visible = active && IsGameplayHudVisible && !PlayerMenuUI.IsOpen;
            _receiptRoot.gameObject.SetActive(playing && !PlayerMenuUI.IsOpen);
            if (!playing) { _bannerQueue.Clear(); _feed.Clear(); _rings.Clear(); _snitches.Clear(); _introPhase = match != null ? match.Phase.Value : MatchPhase.WaitingForPlayers; return; }
            UpdateIntroCard(match, local);
            float flashLeft = _flashUntil - Time.time;
            _flashOverlay.color = new Color(1f, 1f, .97f, Mathf.Clamp01(flashLeft / 1.1f) * .95f);

            // Announcements always show: they're the story of the match.
            if (Time.time >= _bannerUntil && _bannerQueue.Count > 0)
            {
                var (text, color) = _bannerQueue.Dequeue();
                _bannerText.text = text; _bannerText.color = color;
                _bannerUntil = Time.time + (_bannerQueue.Count > 0 ? 2.6f : 4.2f);
                _bannerShownAt = Time.time;
            }
            float bannerLeft = _bannerUntil - Time.time;
            _bannerText.gameObject.SetActive(bannerLeft > 0f);
            if (bannerLeft > 0f)
            {
                // Each announcement lands: a quick fade up and a punch from slightly large, then the usual fade at the end.
                float arrive = Mathf.Clamp01((Time.time - _bannerShownAt) / .22f);
                float bannerAlpha = Mathf.Min(Mathf.Clamp01(arrive * 1.8f), Mathf.Clamp01(bannerLeft * 2f));
                float bannerScale = 1f + .16f * (1f - arrive) * (1f - arrive);
                _bannerText.canvasRenderer.SetAlpha(bannerAlpha);
                _bannerText.rectTransform.localScale = Vector3.one * bannerScale;
                UpdateBannerPlate(true, bannerAlpha, bannerScale);
            }
            else UpdateBannerPlate(false, 0f, 1f);

            _feed.RemoveAll(entry => Time.time - entry.at > 10f);
            var feed = new System.Text.StringBuilder();
            foreach (var entry in _feed) feed.AppendLine(entry.text);
            _feedText.text = feed.ToString();

            float shoutLeft = _shoutUntil - Time.time;
            _shoutText.gameObject.SetActive(shoutLeft > 0f);
            if (shoutLeft > 0f)
            {
                float punch = 1f + Mathf.Clamp01((shoutLeft - 1.1f) * 4f) * .5f;
                _shoutText.rectTransform.localScale = Vector3.one * punch;
                _shoutText.rectTransform.anchoredPosition = new Vector2(Mathf.Sin(Time.time * 55f) * 6f, Mathf.Cos(Time.time * 47f) * 4f);
                _shoutText.canvasRenderer.SetAlpha(Mathf.Clamp01(shoutLeft * 2.5f));
            }

            _rings.RemoveAll(r => Time.time - r.at > ReceiptRules.RingPingSeconds);
            _snitches.RemoveAll(s => Time.time - s.at > 5f);

            _objectiveStrip.gameObject.SetActive(visible);
            _shookText.gameObject.SetActive(active && local.ShookRemaining.Value > 0f);
            if (_shookText.gameObject.activeSelf)
                _shookText.rectTransform.anchoredPosition = new Vector2(Mathf.Sin(Time.time * 40f) * 8f, 0f);
            bool uploading = active && local.UploadProgress.Value > 0f;
            _uploadPanel.gameObject.SetActive(uploading);
            if (uploading)
            {
                _uploadFill.rectTransform.anchorMax = new Vector2(local.UploadProgress.Value, 1f);
                _uploadLabel.text = match != null && match.RaidGateOpen
                    ? $"SLIPPING PAST THE FEDS... {local.UploadProgress.Value * 100f:0}%"
                    : $"LEAKING TO THE FEDS... {local.UploadProgress.Value * 100f:0}%";
            }

            if (local == null || !local.IsSpawned) { HideMarkers(0); return; }
            if (active) UpdateObjectiveStrip(match, local);
            UpdateWorldMarkers(match, local, IsGameplayHudVisible && !PlayerMenuUI.IsOpen);
        }

        private void UpdateObjectiveStrip(MatchStateNetwork match, NetworkPlayerCharacter local)
        {
            int leaked = match.ReceiptsLeaked.Value, required = Mathf.Max(1, match.ReceiptsRequired.Value);
            bool hunter = local.Role.Value == PlayerRole.Hunter;
            string gateSide = match.RaidGate.Value.x < 0 ? "WEST" : "EAST";
            float fill = (float)leaked / required;
            Color fillColor = new Color(.98f, .8f, .3f);
            string text;
            if (match.Raid.Value == RaidStage.Incoming)
            {
                text = $"RAID IN {Mathf.CeilToInt(match.RaidFuse.Value)}s  ·  {gateSide} GATE";
                fill = 1f - match.RaidFuse.Value / ReceiptRules.RaidFuseSeconds; fillColor = new Color(1f, .3f, .3f);
            }
            else if (match.Raid.Value == RaidStage.GateOpen)
            {
                text = hunter ? $"GUARD THE {gateSide} GATE  ·  ESCAPED {match.EscapedCount.Value}"
                              : $"RUN TO THE {gateSide} GATE  ·  ESCAPED {match.EscapedCount.Value}";
                fill = 1f; fillColor = Mathf.Repeat(Time.time, .5f) < .25f ? new Color(1f, .25f, .25f) : new Color(.3f, .45f, 1f);
            }
            else if (hunter)
                text = _slipRow != null ? "STOP THE LEAKS  ·  LISTEN FOR RINGING BURNERS" : $"STOP THE LEAKS  ·  {leaked}/{required} UPLOADED";
            else if (local.CarriedReceipt.Value >= 0)
                text = _slipRow != null ? $"CARRYING {ReceiptRules.ItemName(match.Receipts[local.CarriedReceipt.Value].item)}  ·  REACH A TIP LINE"
                    : $"CARRYING {ReceiptRules.ItemName(match.Receipts[local.CarriedReceipt.Value].item)}\nREACH A TIP LINE  ·  {leaked}/{required} UPLOADED";
            else
                text = _slipRow != null ? "SEARCH THE HOUSES  ·  YOUR BURNER RINGS NEAR ONE" : $"SEARCH THE HOUSES  ·  {leaked}/{required} UPLOADED";
            _objectiveText.text = text;

            // An upload lands as a gold flash and a small punch on the card while the bar eases up to the new count, so the
            // team's progress registers mid-chase. A drop (a new match) snaps; the HUD's first second never flashes.
            float now = Time.unscaledTime;
            if (_leaksSeen >= 0 && leaked > _leaksSeen && now - _hudEnteredAt > 1f) _leakLandedAt = now;
            _leaksSeen = leaked;
            fill = Mathf.Clamp01(fill);
            _shownObjectiveFill = fill < _shownObjectiveFill ? fill
                : Mathf.Lerp(_shownObjectiveFill, fill, 1f - Mathf.Exp(-8f * Time.unscaledDeltaTime));
            float flash = 1f - Mathf.Clamp01((now - _leakLandedAt) / .6f);
            float punch = flash * flash;
            if (_objectiveStripImage == null) _objectiveStripImage = _objectiveStrip.GetComponent<Image>();
            _objectiveStripImage.color = _slipRow != null ? Color.clear : Color.Lerp(HudInk, new Color(.98f, .8f, .3f, .9f), .5f * punch);
            UpdateSlips(leaked, required, hunter, now - _leakLandedAt);
            if (_slipRow != null) _objectiveFill.transform.parent.gameObject.SetActive(match.Raid.Value != RaidStage.None);
            _objectiveStrip.localScale = Vector3.one * (1f + .06f * punch);
            _objectiveFill.color = Color.Lerp(fillColor, Color.white, punch);
            _objectiveFill.rectTransform.anchorMax = new Vector2(_shownObjectiveFill, 1f);
        }
        private int _leaksSeen = -1;
        private float _leakLandedAt = -10f, _shownObjectiveFill;
        private Image _objectiveStripImage;

        private void UpdateWorldMarkers(MatchStateNetwork match, NetworkPlayerCharacter local, bool visible)
        {
            int used = 0;
            var cam = Camera.main;
            if (!visible || cam == null || !local.IsAlive.Value) { HideMarkers(0); return; }
            bool hunter = local.Role.Value == PlayerRole.Hunter;
            Vector3 me = local.transform.position;

            if (!hunter)
                for (int i = 0; i < match.Gadgets.Count; i++)
                {
                    var slot = match.Gadgets[i];
                    bool arsenal = GadgetRules.IsArsenal(slot.gadget);
                    bool wanted = slot.gadget == Gadget.FreezeRay ? local.FreezeCharges.Value < YNArsenalRules.MaxFreezeCharges
                        : slot.gadget == Gadget.TimeGun ? local.TimeCharges.Value < YNArsenalRules.MaxTimeCharges
                        : local.HeldGadget.Value == Gadget.None;
                    if (!slot.available || !wanted || Vector3.Distance(me, slot.position) > (arsenal ? 30f : 18f)) continue;
                    used = Marker(used, cam, slot.position + Vector3.up * 1.3f, GadgetRules.Name(slot.gadget), arsenal ? new Color(.55f, .8f, 1f) : new Color(.4f, .9f, 1f));
                }
            if (hunter)
                foreach (var snitch in _snitches)
                    used = Marker(used, cam, snitch.position + Vector3.up * 3.2f, "SNITCH!", new Color(1f, .25f, .25f));
            // Party events: the paparazzi's flashes on Diddy (guests), the security sweep's sightings (Diddy).
            foreach (var ping in PartyEventPresenter.Pings)
                if (ping.forDiddy == hunter && ping.until > Time.time)
                    used = Marker(used, cam, ping.at, $"{ping.label} · {Vector3.Distance(me, ping.at):0}m", ping.color);
            if (!match.ReceiptMode.Value) { HideMarkers(used); return; }

            if (match.Raid.Value != RaidStage.None)
                used = Marker(used, cam, match.EscapePoint + Vector3.up * 3f, $"EXIT {Vector3.Distance(me, match.EscapePoint):0}m", new Color(.4f, 1f, .5f));
            else
                for (int i = 0; i < 2; i++)
                {
                    Vector3 tip = match.TipLine(i);
                    if (tip == Vector3.zero) continue;
                    bool urgent = !hunter && local.CarriedReceipt.Value >= 0;
                    used = Marker(used, cam, tip + Vector3.up * 2.7f, $"TIP LINE · {match.TipLineLabel(i)} {Vector3.Distance(me, tip):0}m",
                        urgent ? new Color(1f, .9f, .25f) : new Color(.6f, .75f, 1f, .75f));
                }

            if (match.DealActive) used = DealMarkers(used, cam, match, local, hunter, me);

            if (!hunter && match.Raid.Value == RaidStage.None && local.CarriedReceipt.Value < 0)
                for (int i = 0; i < match.Receipts.Count; i++)
                {
                    var slot = match.Receipts[i];
                    // Close-range sparkle only: guests still have to search the houses.
                    if (slot.state != ReceiptState.Available || Vector3.Distance(me, slot.position) > 13f) continue;
                    used = Marker(used, cam, slot.position + Vector3.up * 1.2f, ReceiptRules.ItemName(slot.item), new Color(1f, .82f, .35f));
                }

            if (hunter)
                foreach (var ring in _rings)
                {
                    if (Vector3.Distance(me, ring.position) > ring.range) continue;
                    used = Marker(used, cam, ring.position + Vector3.up * 2f, "RING RING", new Color(1f, .3f, .3f));
                }
            HideMarkers(used);
        }

        // Tables a guest has seen someone sat at (until that contract ends), so the countdown stays up once spotted.
        private readonly Dictionary<int, double> _spottedTables = new Dictionary<int, double>();

        // The 360 Deal. Guests: downed teammates (everyone hears about those), and a carry or a contract only if they have
        // spotted it (close by, or in plain sight). Diddy: downed guests close by, the free tables while he carries
        // someone, his traitor, the guests near his traitor, and the traitor's latest tip-off. The traitor sees Diddy.
        private int DealMarkers(int used, Camera cam, MatchStateNetwork match, NetworkPlayerCharacter local, bool hunter, Vector3 me)
        {
            bool blink = Mathf.Repeat(Time.time, .8f) < .5f;
            bool traitor = local.IsTraitor.Value;
            Vector3 eye = cam.transform.position;
            foreach (var guest in NetworkPlayerCharacter.MechanicsActors)
            {
                if (guest == null || guest == local || !guest.IsSpawned || !guest.IsAlive.Value) continue;
                string name = guest.PlayerNameNet.Value.ToString().ToUpperInvariant();
                float distance = Vector3.Distance(me, guest.transform.position);
                if (hunter && guest.IsTraitor.Value && !guest.IsHidden.Value)
                    used = Marker(used, cam, guest.transform.position + Vector3.up * 2.3f, $"YOUR TRAITOR · {name} {distance:0}m", new Color(.95f, .75f, .2f));
                if (traitor && guest.Role.Value == PlayerRole.Hunter && !guest.IsHidden.Value)
                    used = Marker(used, cam, guest.transform.position + Vector3.up * 2.5f, $"DIDDY · {distance:0}m", new Color(.95f, .75f, .2f));
                if (!guest.IsDealt) continue;
                switch (guest.DealStage)
                {
                    case DealStage.Downed:
                        if (hunter && distance > 25f) break;
                        used = Marker(used, cam, guest.transform.position + Vector3.up * .9f, $"DOWN · {name} {distance:0}m", new Color(1f, .55f, .2f));
                        break;
                    case DealStage.Carried:
                        var carrier = guest.DealCarrier;
                        if (!hunter && carrier != null && Spotted(eye, me, carrier.transform.position + Vector3.up * 1.3f, carrier.transform))
                            used = Marker(used, cam, carrier.transform.position + Vector3.up * 2.5f, $"DIDDY HAS {name}", new Color(1f, .35f, .25f));
                        break;
                    case DealStage.Tabled:
                        int table = guest.DealTable;
                        if (table < 0 || table >= match.DealTables.Count) break;
                        Vector3 desk = match.DealTables[table].position;
                        if (!hunter)
                        {
                            bool seen = _spottedTables.TryGetValue(table, out double since) && since == guest.Deal.Value.since;
                            if (!seen && Spotted(eye, me, desk + Vector3.up * 1f, guest.transform)) { _spottedTables[table] = guest.Deal.Value.since; seen = true; }
                            if (!seen) break;
                        }
                        float left = guest.DealRemaining;
                        Color color = left < 12f && blink ? new Color(1f, .25f, .2f) : new Color(1f, .78f, .25f);
                        used = Marker(used, cam, desk + Vector3.up * 2.3f,
                            hunter ? $"{name} · {Mathf.CeilToInt(left)}s" : $"{name} IS SIGNING · {Mathf.CeilToInt(left)}s · {Vector3.Distance(me, desk):0}m", color);
                        break;
                }
            }
            if (hunter)
            {
                // His traitor snitches: every loyal guest near them shows up for him.
                foreach (var spy in NetworkPlayerCharacter.MechanicsActors)
                {
                    if (spy == null || !spy.IsSpawned || !spy.IsTraitor.Value || !spy.IsAlive.Value) continue;
                    foreach (var guest in NetworkPlayerCharacter.MechanicsActors)
                    {
                        float fromSpy = guest != null ? Vector3.Distance(guest.transform.position, spy.transform.position) : float.MaxValue;
                        if (guest == null || !guest.IsFreeGuest || guest.IsHidden.Value || fromSpy > DealRules.SnitchRadius) continue;
                        // In cover, only the traitor right beside them can point them out.
                        if (guest.InCover.Value && fromSpy > StealthRules.CoverAlwaysSeen + 2f) continue;
                        used = Marker(used, cam, guest.transform.position + Vector3.up * 2.1f,
                            $"SNITCHED · {guest.PlayerNameNet.Value.ToString().ToUpperInvariant()} {Vector3.Distance(me, guest.transform.position):0}m", new Color(1f, .45f, .3f));
                    }
                }
                if (match.TraitorTipLive)
                    used = Marker(used, cam, match.TraitorTipAt.Value + Vector3.up * 2f, $"TIP-OFF · {match.TraitorTipLabel.Value} · {Vector3.Distance(me, match.TraitorTipAt.Value):0}m",
                        blink ? new Color(1f, .3f, .2f) : new Color(1f, .75f, .2f));
            }
            if (hunter && local.IsCarryingGuest)
                for (int i = 0; i < match.DealTables.Count; i++)
                {
                    if (!match.TableFree(i)) continue;
                    float distance = Vector3.Distance(me, match.DealTables[i].position);
                    if (distance < 70f) used = Marker(used, cam, match.DealTables[i].position + Vector3.up * 2.3f, $"SIGNING TABLE · {match.TableLabel(i)} {distance:0}m", new Color(1f, .8f, .3f));
                }
            return used;
        }

        // Close enough to hear it, or in plain sight within DealRules.SpotRange (a body in the way doesn't count as cover).
        private static bool Spotted(Vector3 eye, Vector3 me, Vector3 point, Transform subject)
        {
            float distance = Vector3.Distance(me, point);
            if (distance <= DealRules.HearRange) return true;
            if (distance > DealRules.SpotRange) return false;
            return !Physics.Linecast(eye, point, out var hit, ~0, QueryTriggerInteraction.Ignore) ||
                hit.collider.GetComponentInParent<NetworkPlayerCharacter>() != null || (subject && hit.collider.transform.IsChildOf(subject));
        }

        private static Image MarkerShape(Transform parent, string name, Sprite sprite, float size)
        {
            var image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            image.rectTransform.SetParent(parent, false);
            image.rectTransform.anchorMin = image.rectTransform.anchorMax = new Vector2(.5f, .5f);
            image.rectTransform.sizeDelta = new Vector2(size, size);
            image.sprite = sprite; image.raycastTarget = false;
            image.gameObject.SetActive(false);
            return image;
        }

        // The HUD's own bands (the top panels; the weapon bar, prompt and vitals along the bottom) and a side margin, as
        // shares of the screen: markers stay out of them, so a label never sits on the timer or the weapon cells.
        private const float MarkerTopBand = .15f, MarkerBottomBand = .18f, MarkerSideBand = .035f;
        private const float PinLift = 17f;

        // A world marker: a pin on the spot with a one-line label above it, fading back a little with distance. Anything
        // off-screen, behind the camera or under the HUD bands slides to the edge of the safe area as a chevron pointing
        // the way, its label beside it (behind you used to mean no marker at all).
        private int Marker(int index, Camera cam, Vector3 world, string label, Color color)
        {
            if (index >= _markers.Count) return index;
            float scale = _receiptCanvas != null ? Mathf.Max(.01f, _receiptCanvas.scaleFactor) : 1f;
            Vector3 screen = cam.WorldToScreenPoint(world);
            bool behind = screen.z < .1f;
            // Behind the camera the projection comes out mirrored through the centre: flip it back.
            if (behind) { screen.x = Screen.width - screen.x; screen.y = Screen.height - screen.y; }
            // The bands grow with the Interface size setting, as the panels in them do.
            float grow = UiScale.Factor;
            var safe = Rect.MinMaxRect(Screen.width * MarkerSideBand, Screen.height * MarkerBottomBand * grow,
                Screen.width * (1f - MarkerSideBand), Screen.height * (1f - MarkerTopBand * grow));
            Vector2 point = new Vector2(screen.x, screen.y);
            bool edge = behind || !safe.Contains(point);
            Vector2 toward = Vector2.zero;
            if (edge)
            {
                toward = point - safe.center;
                if (toward.sqrMagnitude < 1f) toward = Vector2.down;
                float tx = Mathf.Abs(toward.x) > .001f ? safe.width * .5f / Mathf.Abs(toward.x) : float.MaxValue;
                float ty = Mathf.Abs(toward.y) > .001f ? safe.height * .5f / Mathf.Abs(toward.y) : float.MaxValue;
                point = safe.center + toward * Mathf.Min(tx, ty);
                toward.Normalize();
            }

            var marker = _markers[index];
            marker.gameObject.SetActive(true);
            marker.text = label;
            color.a *= Mathf.Lerp(1f, .6f, Mathf.InverseLerp(35f, 120f, Vector3.Distance(cam.transform.position, world)));
            marker.color = color;
            var pin = _markerPins[index]; var arrow = _markerArrows[index];
            if (pin.gameObject.activeSelf == edge) pin.gameObject.SetActive(!edge);
            if (arrow.gameObject.activeSelf != edge) arrow.gameObject.SetActive(edge);

            float halfWidth = marker.preferredWidth * .5f;
            Vector2 labelAt;
            if (!edge) labelAt = point + new Vector2(0f, PinLift * scale);
            else
            {
                // Beside the arrow, on the screen side of it: across from a side edge, above or below a top or bottom one.
                Vector2 inward = Mathf.Abs(toward.x) > Mathf.Abs(toward.y)
                    ? new Vector2(-Mathf.Sign(toward.x) * (halfWidth + 20f), 0f)
                    : new Vector2(0f, -Mathf.Sign(toward.y) * 22f);
                labelAt = point + inward * scale;
                arrow.rectTransform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(toward.y, toward.x) * Mathf.Rad2Deg);
                arrow.color = color;
            }
            // The whole label stays on screen, including on 4:3 and ultrawide screens.
            float margin = (halfWidth + 8f) * scale;
            labelAt.x = Mathf.Clamp(labelAt.x, Mathf.Min(margin, Screen.width * .5f), Mathf.Max(Screen.width - margin, Screen.width * .5f));
            marker.rectTransform.anchoredPosition = labelAt / scale;
            var shape = edge ? arrow : pin;
            if (!edge) pin.color = color;
            // The pin (or arrow) stays exactly on its point even when the label was nudged.
            shape.rectTransform.anchoredPosition = (point - labelAt) / scale;
            return index + 1;
        }

        private void HideMarkers(int from)
        {
            for (int i = from; i < _markers.Count; i++)
                if (_markers[i].gameObject.activeSelf) _markers[i].gameObject.SetActive(false);
        }

        private static string ReceiptResultsSummary(MatchStateNetwork match)
        {
            if (!match.ReceiptMode.Value) return string.Empty;
            return $"\n\nReceipts leaked: {match.ReceiptsLeaked.Value}/{match.ReceiptsRequired.Value}  ·  Guests escaped: {match.EscapedCount.Value}";
        }
    }
}
