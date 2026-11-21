using System.Collections.Generic;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    // HUD layer for the evidence objective: objective strip, announcements, feed, shouts, the photo and send bar, the
    // NERVES meter and world markers.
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
        private RectTransform _feedPlate;
        private Text _shoutText;
        private Text _shookText;
        private RectTransform _uploadPanel;
        private Image _uploadFill;
        private Text _uploadLabel;
        // NERVES: one pip per unsent photo, shaking harder as they fill (ReceiptRules.Nerves).
        private RectTransform _nervesPanel;
        private Text _nervesLabel;
        private readonly List<Image> _nervesPips = new List<Image>();
        private readonly List<Text> _markers = new List<Text>();
        private readonly List<Image> _markerPins = new List<Image>(), _markerArrows = new List<Image>();
        private readonly GameplayAnnouncementQueue _bannerQueue = new GameplayAnnouncementQueue();
        private readonly List<(string text, float at, AnnouncementKind kind)> _feed = new List<(string, float, AnnouncementKind)>();
        private bool _feedChanged;
        private readonly List<(Vector3 position, float at, float range)> _rings = new List<(Vector3, float, float)>();
        private readonly List<(Vector3 position, float at)> _snitches = new List<(Vector3, float)>();
        private float _bannerUntil, _shoutUntil, _flashUntil, _introUntil, _bannerShownAt = -10f;
        private AnnouncementKind _shownBannerKind;
        private Vector3 _shoutAt;
        private Image _flashOverlay;
        private RectTransform _introCard;
        private Image _introAccent;
        private Text _introTitle, _introBody;
        private NetworkPlayerCharacter _introDiddy;
        private string _introGuestHeadline;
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
            _feedPlate = Panel(_receiptRoot, "NoticeBackground", Vector2.zero, Vector2.one, new Color(.025f, .032f, .039f, .88f));
            _feedPlate.GetComponent<Image>().raycastTarget = false;
            _feedPlate.SetSiblingIndex(_feedText.transform.GetSiblingIndex());
            _feedPlate.gameObject.SetActive(false);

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
            _uploadLabel = Label(_uploadPanel, "UploadLabel", "UPLOADING PHOTOS...", 12, FontStyle.Bold, Color.white, new Vector2(.03f, .42f), new Vector2(.97f, .98f));
            _uploadLabel.alignment = TextAnchor.MiddleCenter;

            _nervesPanel = Panel(_receiptRoot, "NervesMeter", new Vector2(.42f, .258f), new Vector2(.58f, .292f), new Color(.035f, .045f, .055f, .88f));
            _nervesLabel = Label(_nervesPanel, "NervesLabel", "NERVES", 12, FontStyle.Bold, new Color(1f, .55f, .4f), new Vector2(.05f, 0f), new Vector2(.5f, 1f));
            _nervesLabel.alignment = TextAnchor.MiddleLeft;
            for (int i = 0; i < ReceiptRules.MaxPhotos; i++)
            {
                var pip = Panel(_nervesPanel, "NervesPip", new Vector2(.54f + i * .14f, .25f), new Vector2(.64f + i * .14f, .75f), new Color(.2f, .22f, .24f, 1f)).GetComponent<Image>();
                pip.raycastTarget = false;
                _nervesPips.Add(pip);
            }
            _nervesPanel.gameObject.SetActive(false);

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
            BuildPadObjective();
            BuildCompactObjectivePresentation();
            SkinReceiptHud();

            MatchStateNetwork.GadgetUsed += OnGadgetUsedHud;
            MatchStateNetwork.SnitchSpotted += OnSnitchSpotted;
            MatchStateNetwork.Announced += OnReceiptAnnouncement;
            MatchStateNetwork.RingHeard += OnRingHeard;
            MatchStateNetwork.ShoutHeard += OnShoutHeard;
            MatchStateNetwork.PhotoFlashed += OnPhotoFlashHud;
        }

        private void OnDestroy()
        {
            MatchStateNetwork.GadgetUsed -= OnGadgetUsedHud;
            MatchStateNetwork.SnitchSpotted -= OnSnitchSpotted;
            MatchStateNetwork.Announced -= OnReceiptAnnouncement;
            MatchStateNetwork.RingHeard -= OnRingHeard;
            MatchStateNetwork.ShoutHeard -= OnShoutHeard;
            MatchStateNetwork.PhotoFlashed -= OnPhotoFlashHud;
        }

        // Your own photo: a quick white blink on screen, the same flash everyone nearby sees in the world.
        private void OnPhotoFlashHud(Vector3 at)
        {
            var local = NetworkPlayerCharacter.LocalPlayer;
            if (local == null || Vector3.Distance(local.transform.position + Vector3.up * 1.4f, at) > 1.5f) return;
            _flashUntil = Mathf.Max(_flashUntil, Time.time + .32f);
        }

        private void OnReceiptAnnouncement(AnnouncementKind kind, string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            Color color = AnnouncementColor(kind);
            if (GameplayAnnouncementQueue.Priority(kind) == 0)
            {
                string line = $"<color=#{ColorUtility.ToHtmlStringRGB(color)}>{text}</color>";
                int last = _feed.Count - 1;
                if (last >= 0 && _feed[last].text == line && Time.time - _feed[last].at < 1f) return;
                // A send and its phone move are one update, rather than two competing instructions.
                if (kind == AnnouncementKind.PhoneMoved && last >= 0 && _feed[last].kind == AnnouncementKind.Leak && Time.time - _feed[last].at < 1f)
                    _feed[last] = (_feed[last].text + "\n" + line, Time.time, kind);
                else _feed.Add((line, Time.time, kind));
                if (_feed.Count > 3) _feed.RemoveAt(0);
                _feedChanged = true;
            }
            else
            {
                if (_shownBannerKind == kind && _bannerText.text == text && _bannerUntil > Time.time) return;
                _bannerQueue.Push(kind, text, Time.time);
                if (kind == AnnouncementKind.Raid)
                {
                    // A phase change replaces the current banner immediately. Old phone directions no longer apply.
                    _bannerUntil = 0f;
                    _feed.Clear(); _feedChanged = true;
                }
            }
        }

        private static Color AnnouncementColor(AnnouncementKind kind) => kind switch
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
                if (match.Phase.Value == MatchPhase.Playing) { _introUntil = Time.time + IntroSeconds; _introHasFrom = false; _introGuestHeadline = null; }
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
            // A phone starts with the short objective in its essentials card; the full guide lives in Pause.
            bool show = !PhoneHudLayout.MatchHud && IsHudDetailsVisible && Time.time < _introUntil && local != null && local.IsSpawned &&
                local.IsAlive.Value && !local.HasEscaped.Value && !PlayerMenuUI.IsOpen && !match.IsHangout;   // a hangout has no Diddy to brief
            _introCard.gameObject.SetActive(show);
            if (!show) return;
            bool hunter = local.Role.Value == PlayerRole.Hunter;
            string gadgetKey = GameControls.Hint(GameControls.FireLabel, "GADGET", "Z");
            // Guests: a friend cast as Diddy is named (he goes round the lobby, DiddyRotationRules); the AI isn't.
            NetworkPlayerCharacter diddy = null;
            if (!hunter)
                foreach (var actor in NetworkPlayerCharacter.MechanicsActors)
                    if (actor != null && actor.Role.Value == PlayerRole.Hunter && !actor.IsRecoveryProxy.Value) { diddy = actor; break; }
            if (_introGuestHeadline == null || diddy != _introDiddy)
            {
                _introDiddy = diddy;
                _introGuestHeadline = DiddyRotationRules.GuestHeadline(diddy != null ? diddy.PlayerNameNet.Value.ToString() : "",
                    diddy != null && !diddy.IsBot.Value, match.ReceiptMode.Value);
            }
            string guestHeadline = _introGuestHeadline;
            if (match.ReceiptMode.Value)
            {
                SetIntroHeadline(hunter ? "YOU'RE DIDDY. NOBODY LEAVES." : guestHeadline);
                _introBody.text = IntroBodyText(hunter
                    ? string.Join("\n", "1. Catch guests before they send enough photos.",
                        "2. Listen for buzzing phones. Destroy evidence you find.",
                        "3. If a gate opens, stop the guests escaping.",
                        "You win if time runs out before enough guests escape.",
                        "Pause for abilities and controls.")
                    : local.IsTraitor.Value ? string.Join("\n", "You secretly work for Diddy.",
                        "Help him stop the guests. You win when he wins.", "Pause for your tricks and controls.")
                    : string.Join("\n", "1. Find the evidence and PHOTOGRAPH it. Each photo makes you nervous (slower).",
                        "2. Upload your photos at a STARLINK. Stay close while they send.",
                        "3. When a gate opens, escape through it.",
                        $"Your team needs {match.EscapesNeededToWin} guests to escape to win.",
                        "Pause for abilities and controls."));
            }
            else
            {
                SetIntroHeadline(hunter ? "YOU'RE DIDDY." : guestHeadline);
                _introBody.text = IntroBodyText(hunter
                    ? string.Join("\n", "Track down every guest.", "TAKE THAT! shakes nearby guests and slows them down.")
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

        // A controller's trimmed HUD has no objective card (HUD DETAILS brings it back), and a playtester had no idea what to do: so
        // the one line of what to do next, under the timer, always. It pops when it changes.
        private Text _padObjective;
        private HudShape _padObjectiveChip;
        private string _padObjectivePrimary;
        private int _padObjectiveLeaked = -1;
        private float _padObjectiveChangedAt = -10f;

        private void BuildPadObjective()
        {
            _padObjectiveChip = HudKit.Make<HudShape>(_receiptRoot, "PadObjectiveChip");
            _padObjectiveChip.Slant(12f, 0f, 12f, 0f).Set(HudKit.InkTop, HudKit.InkBottom);
            var chip = _padObjectiveChip.rectTransform;
            chip.anchorMin = chip.anchorMax = new Vector2(.5f, 1f); chip.pivot = new Vector2(.5f, 1f); chip.anchoredPosition = new Vector2(0f, -92f);
            _padObjective = UiFactory.CreateText(_receiptRoot, "PadObjectiveLine", "", 15, TextAnchor.MiddleCenter, HudKit.Gold, new Vector2(.5f, 1f), new Vector2(.5f, 1f), Vector2.zero, Vector2.zero);
            _padObjective.rectTransform.pivot = new Vector2(.5f, 1f); _padObjective.rectTransform.anchoredPosition = new Vector2(0f, -92f); _padObjective.rectTransform.sizeDelta = new Vector2(760f, 28f);
            _padObjective.raycastTarget = false; _padObjective.supportRichText = false;
            _padObjective.horizontalOverflow = HorizontalWrapMode.Overflow;
            HudFonts.Use(_padObjective, false, 15, HudKit.Gold, FontStyle.Bold, 1f);
            _padObjectiveChip.gameObject.SetActive(false); _padObjective.gameObject.SetActive(false);
        }

        private void UpdatePadObjective(MatchStateNetwork match, NetworkPlayerCharacter local, bool show)
        {
            if (_padObjective == null) return;
            if (_padObjective.gameObject.activeSelf != show) { _padObjective.gameObject.SetActive(show); _padObjectiveChip.gameObject.SetActive(show); }
            if (!show) return;
            string primary = ReceiptPrimaryAction(match, local);
            int leaked = match.Raid.Value == RaidStage.None ? match.ReceiptsLeaked.Value : -1;
            if (!ReferenceEquals(primary, _padObjectivePrimary) && primary != _padObjectivePrimary || leaked != _padObjectiveLeaked)
            {
                // A gate's countdown changes every second: that's no reason to pop.
                bool news = _padObjectivePrimary == null || leaked != _padObjectiveLeaked || !SameBesidesDigits(primary, _padObjectivePrimary);
                _padObjectivePrimary = primary; _padObjectiveLeaked = leaked;
                _padObjective.text = leaked >= 0 ? $"{primary}   ·   {leaked}/{Mathf.Max(1, match.ReceiptsRequired.Value)} UPLOADED" : primary;
                _padObjectiveChip.rectTransform.sizeDelta = new Vector2(_padObjective.preferredWidth + _padObjective.text.Length * 1f + 48f, 28f);
                if (news) _padObjectiveChangedAt = Time.unscaledTime;
            }
            float t = Mathf.Clamp01((Time.unscaledTime - _padObjectiveChangedAt) / .5f);
            float pop = (1f - t) * (1f - t);
            _padObjective.rectTransform.localScale = Vector3.one * (1f + .14f * pop);
            _padObjective.color = Color.Lerp(HudKit.Gold, Color.white, pop);
        }

        private static bool SameBesidesDigits(string a, string b)
        {
            int i = 0, j = 0;
            while (true)
            {
                while (i < a.Length && char.IsDigit(a[i])) i++;
                while (j < b.Length && char.IsDigit(b[j])) j++;
                if (i >= a.Length || j >= b.Length) return i >= a.Length && j >= b.Length;
                if (a[i++] != b[j++]) return false;
            }
        }

        private void UpdateReceiptHud(MatchStateNetwork match, NetworkPlayerCharacter local)
        {
            if (_receiptRoot == null) return;
            bool playing = match != null && match.IsSpawned && match.Phase.Value == MatchPhase.Playing;
            bool active = playing && match.ReceiptMode.Value && local != null && local.IsSpawned;
            bool visible = active && IsEssentialHudVisible && !PlayerMenuUI.IsOpen;
            _receiptRoot.gameObject.SetActive(playing && !PlayerMenuUI.IsOpen);
            if (!playing)
            {
                _bannerQueue.Clear(); _bannerUntil = _shoutUntil = _flashUntil = _introUntil = 0f;
                _leaksSeen = -1; _leakLandedAt = -10f; _shownObjectiveFill = 0f;
                _feed.Clear(); _feedChanged = true; _upperNames.Clear(); _rings.Clear(); _snitches.Clear();
                _introPhase = match != null ? match.Phase.Value : MatchPhase.WaitingForPlayers;
                return;
            }
            UpdateIntroCard(match, local);
            float flashLeft = _flashUntil - Time.time;
            _flashOverlay.color = new Color(1f, 1f, .97f, Mathf.Clamp01(flashLeft / 1.1f) * .95f);

            // Only major changes take the centre; queued warnings expire instead of becoming stale instructions.
            if (Time.time >= _bannerUntil && _bannerQueue.TryTake(Time.time, out var notice))
            {
                _bannerText.text = notice.text; _bannerText.color = AnnouncementColor(notice.kind); _shownBannerKind = notice.kind;
                _bannerUntil = Time.time + 3.2f;
                _bannerShownAt = Time.time;
            }
            float bannerLeft = _bannerUntil - Time.time;
            bool showMessages = IsEssentialHudVisible && !PlayerMenuUI.IsOpen;
            _bannerText.gameObject.SetActive(showMessages && bannerLeft > 0f);
            if (showMessages && bannerLeft > 0f)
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

            // The feed's text is only rebuilt when a line arrives or leaves, not as a new string every frame.
            if (_feed.RemoveAll(entry => Time.time - entry.at > 6f) > 0 || _feedChanged)
            {
                _feedChanged = false;
                var feed = new System.Text.StringBuilder();
                int start = PhoneHudLayout.MatchHud ? Mathf.Max(0, _feed.Count - 1) : 0;
                for (int i = start; i < _feed.Count; i++) feed.AppendLine(_feed[i].text);
                _feedText.text = feed.ToString();
            }

            float shoutLeft = _shoutUntil - Time.time;
            _shoutText.gameObject.SetActive(showMessages && shoutLeft > 0f);
            if (shoutLeft > 0f)
            {
                float punch = 1f + Mathf.Clamp01((shoutLeft - 1.1f) * 4f) * .5f;
                _shoutText.rectTransform.localScale = Vector3.one * punch;
                _shoutText.rectTransform.anchoredPosition = new Vector2(Mathf.Sin(Time.time * 55f) * 6f, Mathf.Cos(Time.time * 47f) * 4f);
                _shoutText.canvasRenderer.SetAlpha(Mathf.Clamp01(shoutLeft * 2.5f));
            }

            _rings.RemoveAll(r => Time.time - r.at > ReceiptRules.RingPingSeconds);
            _snitches.RemoveAll(s => Time.time - s.at > 5f);

            _objectiveStrip.gameObject.SetActive(visible && IsHudDetailsVisible);
            UpdatePadObjective(match, local, visible && !IsHudDetailsVisible && !PhoneHudLayout.MatchHud);
            _shookText.gameObject.SetActive(visible && local.ShookRemaining.Value > 0f);
            if (_shookText.gameObject.activeSelf)
                _shookText.rectTransform.anchoredPosition = new Vector2(Mathf.Sin(Time.time * 40f) * 8f, 0f);
            bool standing = visible && local.IsAlive.Value && !local.HasEscaped.Value && !local.IsDealt;
            bool uploading = standing && (!local.IsTraitor.Value || match.Raid.Value == RaidStage.None) && local.UploadProgress.Value > 0f;
            bool snapping = standing && !uploading && local.PhotoProgress.Value > 0f;
            _uploadPanel.gameObject.SetActive(uploading || snapping);
            if (uploading)
            {
                _uploadFill.rectTransform.anchorMax = new Vector2(local.UploadProgress.Value, 1f);
                _uploadLabel.text = match != null && match.RaidGateOpen
                    ? $"ESCAPING... {local.UploadProgress.Value * 100f:0}%"
                    : $"UPLOADING PHOTOS... {local.UploadProgress.Value * 100f:0}% · STAY NEARBY";
            }
            else if (snapping)
            {
                _uploadFill.rectTransform.anchorMax = new Vector2(local.PhotoProgress.Value, 1f);
                _uploadLabel.text = $"TAKING PHOTO... {local.PhotoProgress.Value * 100f:0}% · HOLD STEADY";
            }
            UpdateNervesMeter(standing && local.Role.Value == PlayerRole.Survivor && !local.IsTraitor.Value && match.Raid.Value == RaidStage.None ? local.Photos.Value : 0);

            if (local == null || !local.IsSpawned) { HideMarkers(0); return; }
            if (active) UpdateObjectiveStrip(match, local);
            UpdateWorldMarkers(match, local, IsEssentialHudVisible && !PlayerMenuUI.IsOpen);
        }

        // NERVES: shown while there are unsent photos on the phone, one lit pip each, the whole meter trembling harder as it
        // fills (the speed cost is ReceiptRules.NervesSpeedFactor).
        private void UpdateNervesMeter(int photos)
        {
            if (_nervesPanel == null) return;
            bool show = photos > 0;
            if (_nervesPanel.gameObject.activeSelf != show) _nervesPanel.gameObject.SetActive(show);
            if (!show) return;
            float nerves = ReceiptRules.Nerves(photos), t = Time.unscaledTime;
            float amp = 1.5f + 4.5f * nerves;
            _nervesPanel.anchoredPosition = new Vector2((Mathf.PerlinNoise(t * 14f, .3f) - .5f) * 2f * amp, (Mathf.PerlinNoise(.7f, t * 13f) - .5f) * 2f * amp);
            Color hot = Color.Lerp(new Color(1f, .78f, .3f), new Color(1f, .28f, .22f), nerves);
            for (int i = 0; i < _nervesPips.Count; i++) _nervesPips[i].color = i < photos ? hot : new Color(.2f, .22f, .24f, 1f);
            _nervesLabel.color = hot;
            _nervesLabel.text = photos >= ReceiptRules.MaxPhotos ? "NERVES · FULL" : "NERVES";
        }

        // The raided gates this player knows of, by side ("WEST", "WEST + NORTH"); the second team's shows once it blows.
        private static string KnownGates(MatchStateNetwork match, bool hunter)
        {
            string sides = null;
            for (int b = 0; b < match.BreachCount; b++)
            {
                if ((b > 0 && !match.BreachOpen(b)) || (hunter && !match.DiddyKnowsBreach(b))) continue;
                string side = ReceiptRules.GateSide(match.BreachGate(b));
                sides = sides == null ? side : $"{sides} + {side}";
            }
            return sides;
        }

        private void UpdateObjectiveStrip(MatchStateNetwork match, NetworkPlayerCharacter local)
        {
            int leaked = match.ReceiptsLeaked.Value, required = Mathf.Max(1, match.ReceiptsRequired.Value);
            float fill = (float)leaked / required;
            Color fillColor = new Color(.98f, .8f, .3f);
            bool raid = match.Raid.Value != RaidStage.None;
            if (match.Raid.Value == RaidStage.Incoming)
            {
                fill = 1f - match.RaidFuse.Value / ReceiptRules.RaidFuseSeconds; fillColor = new Color(1f, .3f, .3f);
            }
            else if (match.Raid.Value == RaidStage.GateOpen)
            {
                fill = 1f; fillColor = Mathf.Repeat(Time.time, .5f) < .25f ? new Color(1f, .25f, .25f) : new Color(.3f, .45f, 1f);
            }
            _objectiveText.text = ReceiptNextAction(match, local);
            if (_slipRow == null) _objectiveText.text += $"\nPHOTOS UPLOADED: {leaked}/{required}";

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
            UpdateSlips(match, local, now - _leakLandedAt);
            if (_slipRow != null)
            {
                _slipRow.gameObject.SetActive(!raid);
                _objectiveText.rectTransform.anchorMin = new Vector2(0f, raid ? .46f : .53f);
                _objectiveText.rectTransform.anchorMax = new Vector2(1f, .95f);
                var bar = (RectTransform)_objectiveFill.transform.parent;
                bar.gameObject.SetActive(match.Raid.Value == RaidStage.Incoming);
                bar.anchorMin = new Vector2(.04f, .07f); bar.anchorMax = new Vector2(.96f, .10f);
            }
            _objectiveStrip.localScale = Vector3.one * (1f + .06f * punch);
            _objectiveFill.color = Color.Lerp(fillColor, Color.white, punch);
            _objectiveFill.rectTransform.anchorMax = new Vector2(_shownObjectiveFill, 1f);
        }
        private int _leaksSeen = -1;
        private float _leakLandedAt = -10f, _shownObjectiveFill;
        private Image _objectiveStripImage;

        private static MatchStateNetwork _objectiveMatch;
        private static NetworkPlayerCharacter _objectiveLocal;
        private static (PlayerRole role, bool alive, bool escaped, bool traitor, DealStage deal, int photos, bool sending,
            RaidStage raid, RaidStage second, Vector3 gate, Vector3 gateB, bool knows, int reveal, int fuse, int fuseB) _objectiveKey;
        private static string _objectiveAction, _objectivePrimary;

        // Shared by every objective surface. Rebuild only on a task/state change or a whole countdown second,
        // rather than allocating gate directions on each HUD's Update every frame.
        internal static string ReceiptNextAction(MatchStateNetwork match, NetworkPlayerCharacter local)
        {
            if (match == null || local == null) return "WAITING FOR THE MATCH";
            var key = (local.Role.Value, local.IsAlive.Value, local.HasEscaped.Value, local.IsTraitor.Value, local.Deal.Value.stage,
                local.Photos.Value + (local.PhotoProgress.Value > 0f ? 100 : 0), local.UploadProgress.Value > 0f, match.Raid.Value, match.RaidB.Value,
                match.RaidGate.Value, match.RaidGateB.Value, match.DiddyKnowsGate, Mathf.CeilToInt(match.DiddyTipOffIn),
                Mathf.CeilToInt(match.RaidFuse.Value), Mathf.CeilToInt(match.RaidFuseB.Value));
            if (_objectiveMatch == match && _objectiveLocal == local && _objectiveAction != null && _objectiveKey.Equals(key))
                return _objectiveAction;
            _objectiveMatch = match; _objectiveLocal = local; _objectiveKey = key;
            _objectiveAction = BuildReceiptAction(match, local);
            int lineBreak = _objectiveAction.IndexOf('\n');
            _objectivePrimary = lineBreak < 0 ? _objectiveAction : _objectiveAction.Substring(0, lineBreak);
            return _objectiveAction;
        }

        private static string BuildReceiptAction(MatchStateNetwork match, NetworkPlayerCharacter local)
        {
            if (local.HasEscaped.Value) return "YOU ESCAPED · SPECTATING";
            if (!local.IsAlive.Value || (local.Role.Value != PlayerRole.Hunter && local.Role.Value != PlayerRole.Survivor))
                return "SPECTATING · WATCH THE REMAINING PLAYERS";
            if (local.IsDowned) return "YOU'RE DOWN · CRAWL TO SAFETY";
            if (local.IsCarried) return "BEING CARRIED · WAIT FOR RESCUE";
            if (local.IsTabled) return "TRAPPED · A TEAMMATE CAN FREE YOU";
            bool hunter = local.Role.Value == PlayerRole.Hunter;
            if (local.IsTraitor.Value) return "HELP DIDDY STOP THE GUESTS";
            if (match.Raid.Value == RaidStage.None)
                return hunter ? "STOP THE GUESTS · DESTROY THE EVIDENCE"
                    : local.UploadProgress.Value > 0f ? "UPLOADING · STAY AT THE STARLINK"
                    : local.PhotoProgress.Value > 0f ? "TAKING A PHOTO · HOLD STEADY"
                    : local.Photos.Value >= ReceiptRules.MaxPhotos ? "PHONE FULL · UPLOAD AT A STARLINK"
                    : local.Photos.Value > 1 ? $"UPLOAD YOUR {local.Photos.Value} PHOTOS AT A STARLINK"
                    : local.Photos.Value == 1 ? "UPLOAD YOUR PHOTO AT A STARLINK" : "FIND THE EVIDENCE · PHOTOGRAPH IT";

            string gates = KnownGates(match, hunter);
            if (hunter && gates == null)
                return $"STOP THE GUESTS · GATE LOCATION IN {Mathf.CeilToInt(match.DiddyTipOffIn)}s";
            if (match.Raid.Value == RaidStage.Incoming)
                return $"{gates} GATE OPENS IN {Mathf.CeilToInt(match.RaidFuse.Value)}s";
            if (!hunter && local.UploadProgress.Value > 0f) return "ESCAPING · STAY AT THE GATE";
            string word = gates != null && gates.Contains("+") ? "GATES" : "GATE";
            string action = hunter ? $"STOP GUESTS AT THE {gates} {word}" : $"ESCAPE THROUGH THE {gates} {word}";
            if (match.RaidB.Value == RaidStage.Incoming)
                action += $"\n{ReceiptRules.GateSide(match.RaidGateB.Value)} GATE OPENS IN {Mathf.CeilToInt(match.RaidFuseB.Value)}s";
            return action;
        }

        private static string ReceiptPrimaryAction(MatchStateNetwork match, NetworkPlayerCharacter local)
        {
            ReceiptNextAction(match, local);
            return match == null || local == null ? "WAITING FOR THE MATCH" : _objectivePrimary;
        }

        private ReceiptWorldPresenter _receiptPresenter;

        private void UpdateWorldMarkers(MatchStateNetwork match, NetworkPlayerCharacter local, bool visible)
        {
            if (_receiptPresenter == null && match.ReceiptMode.Value) _receiptPresenter = FindFirstObjectByType<ReceiptWorldPresenter>();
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
                    used = Marker(used, cam, snitch.position + Vector3.up * 3.2f, "STARLINK JUST USED", new Color(1f, .25f, .25f));
            // Party events: the paparazzi's flashes on Diddy (guests), the security sweep's sightings (Diddy).
            foreach (var ping in PartyEventPresenter.Pings)
                if (ping.forDiddy == hunter && ping.until > Time.time)
                    used = Marker(used, cam, ping.at, DistanceLabel(used, ping.label, " · ", Vector3.Distance(me, ping.at)), ping.color);
            if (!match.ReceiptMode.Value) { HideMarkers(used); return; }

            if (match.Raid.Value != RaidStage.None && (!hunter || match.DiddysBreach >= 0))
                for (int b = 0; b < match.BreachCount; b++)
                {
                    if (hunter && !match.DiddyKnowsBreach(b)) continue;
                    Vector3 exit = match.BreachExit(b);
                    bool open = match.BreachOpen(b);
                    string label = GateMarkerLabel(match, b);
                    used = Marker(used, cam, exit + Vector3.up * 3f, DistanceLabel(used, label, " · ", Vector3.Distance(me, exit)),
                        open ? new Color(.4f, 1f, .5f) : new Color(1f, .82f, .35f));
                }
            else if (match.Raid.Value == RaidStage.None)
                for (int i = 0; i < 2; i++)
                {
                    Vector3 tip = match.TipLine(i);
                    if (tip == Vector3.zero) continue;
                    bool urgent = !hunter && local.Photos.Value > 0;
                    used = Marker(used, cam, tip + Vector3.up * 2.7f, DistanceLabel(used, match.TipLineLabel(i), " ", Vector3.Distance(me, tip), "STARLINK · "),
                        urgent ? new Color(1f, .9f, .25f) : new Color(.6f, .75f, 1f, .75f));
                }

            if (match.DealActive) used = DealMarkers(used, cam, match, local, hunter, me);

            if (!hunter && match.Raid.Value == RaidStage.None && local.Photos.Value < ReceiptRules.MaxPhotos)
                for (int i = 0; i < match.Receipts.Count; i++)
                {
                    var slot = match.Receipts[i];
                    // Close-range sparkle only: guests still have to search the houses.
                    if (slot.state != ReceiptState.Available || Vector3.Distance(me, slot.position) > 13f) continue;
                    used = Marker(used, cam, (_receiptPresenter != null ? _receiptPresenter.EvidenceCentre(i, slot.position) : slot.position) + Vector3.up * 1.4f, "EVIDENCE · PHOTOGRAPH IT", new Color(1f, .82f, .35f));
                }

            if (hunter)
                foreach (var ring in _rings)
                {
                    if (Vector3.Distance(me, ring.position) > ring.range) continue;
                    used = Marker(used, cam, ring.position + Vector3.up * 2f, "SOUND HEARD", new Color(1f, .3f, .3f));
                }
            HideMarkers(used);
        }

        // "[head]name[gap]12m" for marker slot `index`, kept from the last frame while the slot shows the same name at the same
        // whole metres: the markers are redrawn every frame, and building the label each time made new strings every frame.
        private string DistanceLabel(int index, string name, string gap, float metres, string head = "")
        {
            int m = (int)(metres + .5f);
            while (_markerLabels.Count <= index) _markerLabels.Add((null, null, -1, null));
            var shown = _markerLabels[index];
            if (ReferenceEquals(shown.name, name) && ReferenceEquals(shown.head, head) && shown.metres == m) return shown.label;
            string label = string.Concat(head, name, gap, m.ToString(), "m");
            _markerLabels[index] = (head, name, m, label);
            return label;
        }
        private readonly List<(string head, string name, int metres, string label)> _markerLabels = new List<(string, string, int, string)>();
        private readonly (Vector3 gate, bool open, int seconds)[] _gateMarkerKeys = new (Vector3, bool, int)[2];
        private readonly string[] _gateMarkerLabels = new string[2];

        private string GateMarkerLabel(MatchStateNetwork match, int breach)
        {
            bool open = match.BreachOpen(breach);
            int seconds = open ? 0 : Mathf.CeilToInt(breach == 0 ? match.RaidFuse.Value : match.RaidFuseB.Value);
            var key = (match.BreachGate(breach), open, seconds);
            if (_gateMarkerLabels[breach] == null || !_gateMarkerKeys[breach].Equals(key))
            {
                _gateMarkerKeys[breach] = key;
                string side = ReceiptRules.GateSide(key.Item1);
                _gateMarkerLabels[breach] = open ? side + " EXIT" : $"{side} GATE · OPENS IN {seconds}s";
            }
            return _gateMarkerLabels[breach];
        }

        // Players' names in capitals, kept until a name changes: the deal markers ask for every guest's every frame.
        private string UpperName(NetworkPlayerCharacter player)
        {
            var raw = player.PlayerNameNet.Value;
            if (_upperNames.TryGetValue(player, out var known) && known.raw.Equals(raw)) return known.upper;
            string upper = raw.ToString().ToUpperInvariant();
            _upperNames[player] = (raw, upper);
            return upper;
        }
        private readonly Dictionary<NetworkPlayerCharacter, (Unity.Collections.FixedString64Bytes raw, string upper)> _upperNames =
            new Dictionary<NetworkPlayerCharacter, (Unity.Collections.FixedString64Bytes, string)>();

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
                string name = UpperName(guest);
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
                            used = Marker(used, cam, carrier.transform.position + Vector3.up * 2.5f, $"DIDDY HAS {name} · STUN HIM TO FREE THEM", new Color(1f, .35f, .25f));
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
                            $"GUEST SPOTTED · {UpperName(guest)} {Vector3.Distance(me, guest.transform.position):0}m", new Color(1f, .45f, .3f));
                    }
                }
                if (match.TraitorTipLive)
                    used = Marker(used, cam, match.TraitorTipAt.Value + Vector3.up * 2f, $"TRAITOR SIGNAL · {match.TraitorTipLabel.Value} · {Vector3.Distance(me, match.TraitorTipAt.Value):0}m",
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
            return !Physics.Linecast(eye, point, out var hit, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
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
        // The top band reaches past the F1/F2/F3 row under the role pass (its bottom is 118 of the HUD's 720 units, 16.4%).
        private const float MarkerTopBand = .17f, MarkerBottomBand = .18f, MarkerSideBand = .035f;
        private const float PinLift = 17f, MarkerLabelHalfHeight = 9f;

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
            // The label rides PinLift above its pin, so the pin stays that much (and half a label) under the band: checking
            // the pin alone let a label sit on the hint row.
            var safe = Rect.MinMaxRect(Screen.width * MarkerSideBand, Screen.height * MarkerBottomBand * grow,
                Screen.width * (1f - MarkerSideBand), Screen.height * (1f - MarkerTopBand * grow) - (PinLift + MarkerLabelHalfHeight) * scale);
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
            return $"\n\nPhotos uploaded: {match.ReceiptsLeaked.Value}/{match.ReceiptsRequired.Value}  ·  Guests escaped: {match.EscapedCount.Value}/{match.EscapesNeededToWin} needed to win";
        }
    }
}
