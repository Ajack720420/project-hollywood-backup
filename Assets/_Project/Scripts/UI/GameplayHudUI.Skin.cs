using System.Collections.Generic;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    // The match HUD's look, from the "VIP all-access × tabloid exposé" design (Claude Design canvas "Freak Off HUD
    // Redesign"): a laminated party pass for the role card, a marquee countdown, receipt slips for the leaks, drink-ticket
    // ability cells with keycaps and line icons, a vitals card with a heartbeat trace and segmented bar, a BREAKING
    // tabloid strip under the announcements and an invitation for the intro card. It dresses the labels the rest of
    // GameplayHudUI already drives; the game logic and the label texts tests read are unchanged.
    public partial class GameplayHudUI
    {
        private static readonly Color SkinGold = new Color(.902f, .761f, .478f), SkinGoldDim = new Color(.545f, .478f, .341f);
        private static readonly Color SkinPaper = new Color(.95f, .93f, .89f), SkinMuted = new Color(.66f, .64f, .6f);
        private static readonly Color SkinRed = new Color(.89f, .15f, .18f), SkinWarn = new Color(1f, .54f, .3f);
        private static readonly Color SkinInkTop = new Color(.071f, .067f, .086f, .94f), SkinInkBottom = new Color(.031f, .031f, .043f, .9f);
        private static readonly Color SkinReady = new Color(.56f, .94f, .69f);
        private const string GoldHex = "#E6C27A", MutedHex = "#A9A39A";

        // Role card (the pass)
        private Text _passKicker;
        private HudShape _passCard, _passHair;
        private HudStrokes _passChevron;
        // Countdown (the marquee)
        private HudShape _marquee;
        private readonly List<HudDisc> _bulbs = new List<HudDisc>();
        private readonly List<HudShape> _roundPips = new List<HudShape>();
        private Text _marqueeKicker;
        // Vitals
        private HudShape _statusCard, _statusStrip;
        private HudSegments _statusSegments;
        private HudStrokes _statusEcg;
        private Text _statusKicker, _statusValue;
        private float _segShown = -1f, _segChip, _segChipHold, _ecgPhase;
        // Objective (receipt slips)
        private Text _objKicker, _objCount;
        private readonly List<Slip> _slips = new List<Slip>();
        private RectTransform _slipRow;
        // Intro card (the invitation)
        private Text _introKicker, _introAdmit, _introStamp;
        private CanvasGroup _introGroup;
        // Announcement strip
        private RectTransform _bannerPlate;
        private HudShape _bannerTag, _bannerStrip;
        private Text _bannerTagText;
        private CanvasGroup _bannerGroup;
        // Prompt and condition badges
        private HudShape _conditionShape;

        private sealed class Slip
        {
            public RectTransform rect;
            public HudShape paper, blank, stampFrame;
            public Text stamp, mark;
            public HudShape[] lines;
        }

        private static T Make<T>(Transform parent, string name) where T : Graphic
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(T));
            go.transform.SetParent(parent, false);
            var g = go.GetComponent<T>();
            g.raycastTarget = false;
            return g;
        }

        private static T Fill<T>(T g, float left = 0, float bottom = 0, float right = 0, float top = 0) where T : Graphic
        {
            var r = g.rectTransform;
            r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one;
            r.offsetMin = new Vector2(left, bottom); r.offsetMax = new Vector2(-right, -top);
            return g;
        }

        private static T Pin<T>(T g, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size) where T : Graphic
        {
            Place(g.rectTransform, anchor, pivot, position, size);
            return g;
        }

        private static HudShape Card(Transform parent, string name, bool behind = true)
        {
            var shape = Fill(Make<HudShape>(parent, name));
            shape.Set(SkinInkTop, SkinInkBottom);
            if (behind) shape.transform.SetAsFirstSibling();
            return shape;
        }

        private static Text SkinText(Transform parent, string name, string value, bool display, int size, Color colour,
            TextAnchor alignment = TextAnchor.MiddleLeft, float tracking = 0f)
        {
            var text = UiFactory.CreateText(parent, name, value, size, alignment, colour, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            text.raycastTarget = false; text.supportRichText = true;
            text.horizontalOverflow = HorizontalWrapMode.Overflow; text.verticalOverflow = VerticalWrapMode.Overflow;
            HudFonts.Use(text, display, size, colour, FontStyle.Bold, tracking);
            return text;
        }

        private static void Band(Text text, float left, float right, float bottom, float top)
        {
            var r = text.rectTransform;
            r.anchorMin = new Vector2(0f, bottom); r.anchorMax = new Vector2(1f, top);
            r.offsetMin = new Vector2(left, 0f); r.offsetMax = new Vector2(-right, 0f);
        }

        // ------------------------------------------------------------------ build: role HUD
        private void SkinRoleHud()
        {
            // The pass: a dark laminated card cut on the right, the role colour down a lanyard strip with a punched hole,
            // a gold foil hairline, a tracked kicker, the role in heavy display type and the objective after a chevron.
            _identityPanel.GetComponent<Image>().color = Color.clear;
            _passCard = Card(_identityPanel, "PassCard").Slant(0, 0, 18, 0);
            var strip = _identityAccent.rectTransform;
            strip.anchorMin = Vector2.zero; strip.anchorMax = new Vector2(0f, 1f); strip.offsetMin = Vector2.zero; strip.offsetMax = new Vector2(20f, 0f);
            Pin(Make<HudDisc>(strip, "PassHole"), new Vector2(.5f, 1f), new Vector2(.5f, 1f), new Vector2(0f, -8f), new Vector2(8f, 8f)).color = new Color(.04f, .04f, .05f);
            _passHair = Make<HudShape>(_identityPanel, "PassFoil");
            _passHair.horizontal = true; _passHair.Set(SkinGold, new Color(SkinGold.r, SkinGold.g, SkinGold.b, 0f));
            var hair = _passHair.rectTransform; hair.anchorMin = new Vector2(0f, 1f); hair.anchorMax = Vector2.one; hair.offsetMin = new Vector2(20f, -1.5f); hair.offsetMax = new Vector2(-18f, 0f);
            _passKicker = SkinText(_identityPanel, "PassKicker", "", false, 11, SkinGold, TextAnchor.MiddleLeft, 1.1f);
            Band(_passKicker, 32f, 24f, .76f, .96f);
            HudFonts.Use(_identityTitle, true, 30, Color.white);
            _identityTitle.horizontalOverflow = HorizontalWrapMode.Overflow;
            Band(_identityTitle, 32f, 24f, .30f, .80f);
            HudFonts.Use(_identityObjective, false, 12, new Color(.91f, .89f, .85f), FontStyle.Bold, .4f);
            _identityObjective.horizontalOverflow = HorizontalWrapMode.Wrap;
            _identityObjective.verticalOverflow = VerticalWrapMode.Truncate;
            _identityObjective.resizeTextForBestFit = true;
            _identityObjective.resizeTextMinSize = 10; _identityObjective.resizeTextMaxSize = 12;
            Band(_identityObjective, 46f, 24f, .05f, .32f);
            _passChevron = Pin(Make<HudStrokes>(_identityPanel, "PassChevron"), Vector2.zero, Vector2.zero, new Vector2(32f, 7f), new Vector2(9f, 10f));
            _passChevron.thickness = 2f; _passChevron.Draw(HudIcons.Chevron);

            // The marquee: a trapezoid with a row of chasing bulbs, a tracked kicker, the countdown and round pips.
            var matchPanel = (RectTransform)_roundLabel.transform.parent;
            matchPanel.GetComponent<Image>().color = Color.clear;
            _marquee = Card(matchPanel, "Marquee").Slant(0, 0, 27, 27);
            _marquee.Set(new Color(.08f, .07f, .09f, .95f), SkinInkBottom);
            var bulbRow = new GameObject("MarqueeBulbs", typeof(RectTransform)).GetComponent<RectTransform>();
            bulbRow.SetParent(matchPanel, false);
            Place(bulbRow, new Vector2(.5f, 1f), new Vector2(.5f, 1f), new Vector2(0f, -7f), new Vector2(150f, 5f));
            for (int i = 0; i < 10; i++)
            {
                var bulb = Pin(Make<HudDisc>(bulbRow, "Bulb"), new Vector2(i / 9f, .5f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(4.6f, 4.6f));
                bulb.glow = 3.5f;
                _bulbs.Add(bulb);
            }
            _marqueeKicker = SkinText(matchPanel, "MarqueeKicker", "THE PARTY ENDS IN", false, 10, SkinGold, TextAnchor.MiddleCenter, 1.8f);
            Band(_marqueeKicker, 0f, 0f, .70f, .84f);
            HudFonts.Use(_timerLabel, true, 40, Color.white);
            _timerLabel.horizontalOverflow = HorizontalWrapMode.Overflow; _timerLabel.verticalOverflow = VerticalWrapMode.Overflow;
            _timerLabel.alignment = TextAnchor.MiddleCenter;
            Band(_timerLabel, 0f, 0f, .27f, .72f);
            var glow = _timerLabel.gameObject.AddComponent<Shadow>();
            glow.effectColor = new Color(1f, .84f, .55f, .22f); glow.effectDistance = new Vector2(0f, -2f);
            HudFonts.Use(_roundLabel, false, 11, new Color(.8f, .77f, .72f), FontStyle.Bold, .8f);
            _roundLabel.alignment = TextAnchor.MiddleCenter; _roundLabel.horizontalOverflow = HorizontalWrapMode.Overflow;
            Band(_roundLabel, 0f, 0f, .06f, .25f);
            for (int i = 0; i < 3; i++)
            {
                var pip = Make<HudShape>(matchPanel, "RoundPip");
                Place(pip.rectTransform, new Vector2(.5f, 0f), new Vector2(.5f, .5f), new Vector2(-60f + i * 10f, 15f), new Vector2(5.5f, 5.5f));
                pip.rectTransform.localEulerAngles = new Vector3(0f, 0f, 45f);
                _roundPips.Add(pip);
            }

            // Vitals: a card cut on the right with a tracked kicker, the big number, a heartbeat trace and a segmented bar;
            // the kit and status line sits on a thin strip under it.
            _statusPanel.GetComponent<Image>().color = Color.clear;
            var statusBar = (RectTransform)_statusFill.transform.parent;
            statusBar.GetComponent<Image>().color = Color.clear; _statusFill.enabled = false;
            _statusCard = Card(_statusPanel, "VitalsCard").Slant(0, 15, 0, 0);
            var cardRect = _statusCard.rectTransform; cardRect.anchorMin = new Vector2(0f, .30f); cardRect.anchorMax = Vector2.one; cardRect.offsetMin = cardRect.offsetMax = Vector2.zero;
            _statusStrip = Make<HudShape>(_statusPanel, "VitalsStrip");
            _statusStrip.Set(new Color(.04f, .04f, .05f, .86f), new Color(.03f, .03f, .04f, .82f));
            _statusStrip.transform.SetSiblingIndex(1);
            var stripRect = _statusStrip.rectTransform; stripRect.anchorMin = Vector2.zero; stripRect.anchorMax = new Vector2(1f, .25f); stripRect.offsetMin = stripRect.offsetMax = Vector2.zero;
            _statusKicker = SkinText(_statusPanel, "VitalsKicker", "VITALS", false, 10, SkinGold, TextAnchor.MiddleLeft, 1.8f);
            Band(_statusKicker, 13f, 20f, .84f, .97f);
            _statusValue = SkinText(_statusPanel, "VitalsValue", "", true, 31, Color.white);
            Band(_statusValue, 12f, 20f, .44f, .86f);
            _statusEcg = Pin(Make<HudStrokes>(_statusPanel, "Heartbeat"), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-26f, -8f), new Vector2(122f, 26f));
            _statusEcg.thickness = 1.8f;
            _statusSegments = Make<HudSegments>(_statusPanel, "VitalsSegments");
            var segRect = _statusSegments.rectTransform; segRect.anchorMin = new Vector2(0f, .345f); segRect.anchorMax = new Vector2(1f, .42f); segRect.offsetMin = new Vector2(13f, 0f); segRect.offsetMax = new Vector2(-26f, 0f);
            _statusSegments.gap = 2f; _statusSegments.slant = 1.5f;
            HudFonts.Use(_statusPrimary, false, 12, SkinPaper, FontStyle.Bold, .3f);
            _statusPrimary.horizontalOverflow = HorizontalWrapMode.Overflow;
            Band(_statusPrimary, 9f, 0f, 0f, .25f);
            _statusPrimary.rectTransform.anchorMax = new Vector2(.5f, .25f);
            HudFonts.Use(_statusSecondary, false, 12, new Color(.82f, .8f, .76f), FontStyle.Bold);
            _statusSecondary.alignment = TextAnchor.MiddleRight;
            // One line, shrinking to fit when several shop items are held.
            _statusSecondary.horizontalOverflow = HorizontalWrapMode.Wrap; _statusSecondary.verticalOverflow = VerticalWrapMode.Truncate;
            _statusSecondary.resizeTextForBestFit = true; _statusSecondary.resizeTextMinSize = 7; _statusSecondary.resizeTextMaxSize = 12;
            Band(_statusSecondary, 0f, 9f, .02f, .23f);
            _statusSecondary.rectTransform.anchorMin = new Vector2(.40f, .02f);

            // Condition badge (FROZEN, HIDDEN, ...): a slanted chip with an outline in the warning colour.
            _conditionPanel.GetComponent<Image>().color = Color.clear;
            _conditionShape = Card(_conditionPanel, "ConditionChip").Slant(8, 0, 0, 0);
            _conditionShape.Set(new Color(.1f, .05f, .03f, .9f), new Color(.06f, .03f, .02f, .88f));
            HudFonts.Use(_conditionText, false, 12, SkinWarn, FontStyle.Bold, 1f);
            _conditionText.rectTransform.offsetMin = new Vector2(14f, 0f);

            // The F1/F2/F3 hint line.
            HudFonts.Use(_hudToggleLabel, false, 11, new Color(.8f, .77f, .72f), FontStyle.Bold, .6f);
            _hudToggleLabel.supportRichText = true; _hudToggleLabel.horizontalOverflow = HorizontalWrapMode.Overflow;

            foreach (var cell in _hunterAbilities) SkinAbility(cell);
            foreach (var cell in _survivorAbilities) SkinAbility(cell);

            // Interaction prompt: a slanted black chip with a gold edge and a gold keycap.
            _promptPanel.GetComponent<Image>().color = Color.clear;
            Card(_promptPanel, "PromptChip").Slant(8, 0, 8, 0).Outline(1f, new Color(SkinGold.r, SkinGold.g, SkinGold.b, .6f)).Set(new Color(.05f, .05f, .06f, .92f), new Color(.03f, .03f, .04f, .9f));
            _promptKeyPanel.GetComponent<Image>().color = SkinGold;
            HudFonts.Use(_promptKeyText, true, 15, new Color(.04f, .04f, .05f));
            HudFonts.Use(_interactionPromptText, false, 15, Color.white, FontStyle.Bold, .8f);
        }

        // A drink ticket: a parallelogram with a keycap badge at its top-left, a line icon, the name and the status.
        private static void SkinAbility(RoleAbilityCell cell)
        {
            var panel = (RectTransform)cell.Background.transform;
            cell.Key = cell.Title.text;
            cell.Background.color = Color.clear;
            var ticket = Card(panel, "Ticket").Slant(9, 0, 9, 0);
            cell.Background = ticket;
            cell.Flash = Fill(Make<HudShape>(panel, "ReadyFlash")).Slant(9, 0, 9, 0);
            cell.Flash.transform.SetSiblingIndex(1); cell.Flash.color = Color.clear;
            cell.Selection.rectTransform.anchorMin = Vector2.zero; cell.Selection.rectTransform.anchorMax = new Vector2(1f, 0f);
            cell.Selection.rectTransform.offsetMin = new Vector2(9f, 0f); cell.Selection.rectTransform.offsetMax = new Vector2(-9f, 2.6f);
            cell.KeyCap = Make<HudShape>(panel, "KeyCap");
            cell.KeyCap.transform.SetSiblingIndex(2);
            cell.Icon = Pin(Make<HudStrokes>(panel, "Icon"), new Vector2(.5f, 1f), new Vector2(.5f, 1f), new Vector2(0f, -10f), new Vector2(19f, 19f));
            cell.Icon.thickness = 1.5f; cell.Icon.Draw(HudIcons.ForAbility(cell.Key));
            HudFonts.Use(cell.Input, false, 9, SkinGold, FontStyle.Bold);
            cell.Input.alignment = TextAnchor.MiddleCenter; cell.Input.horizontalOverflow = HorizontalWrapMode.Overflow;
            HudFonts.Use(cell.Title, true, 15, Color.white);
            cell.Title.alignment = TextAnchor.MiddleCenter; cell.Title.horizontalOverflow = HorizontalWrapMode.Overflow;
            cell.Title.rectTransform.anchorMin = new Vector2(0f, .27f); cell.Title.rectTransform.anchorMax = new Vector2(1f, .55f);
            cell.Title.rectTransform.offsetMin = new Vector2(8f, 0f); cell.Title.rectTransform.offsetMax = new Vector2(-8f, 0f);
            HudFonts.Use(cell.Status, false, 10, SkinPaper, FontStyle.Bold, .2f);
            cell.Status.alignment = TextAnchor.MiddleCenter; cell.Status.horizontalOverflow = HorizontalWrapMode.Overflow;
            cell.Status.rectTransform.anchorMin = new Vector2(0f, .06f); cell.Status.rectTransform.anchorMax = new Vector2(1f, .27f);
            cell.Status.rectTransform.offsetMin = new Vector2(8f, 0f); cell.Status.rectTransform.offsetMax = new Vector2(-8f, 0f);
        }

        // ------------------------------------------------------------------ build: receipts HUD
        private void SkinReceiptHud()
        {
            // One readable action first, progress beneath it. The dark card keeps directions legible over scenery.
            _objectiveStrip.GetComponent<Image>().color = Color.clear;
            Card(_objectiveStrip, "ObjectiveCard").Slant(8, 0, 8, 0).Outline(1f, new Color(SkinGold.r, SkinGold.g, SkinGold.b, .35f));
            _objKicker = SkinText(_objectiveStrip, "LeakKicker", "PHOTOS UPLOADED", false, 12, SkinGold, TextAnchor.MiddleLeft, .3f);
            _objKicker.horizontalOverflow = HorizontalWrapMode.Wrap;
            _objKicker.verticalOverflow = VerticalWrapMode.Truncate;
            Band(_objKicker, 12f, 70f, .34f, .52f);
            _objCount = SkinText(_objectiveStrip, "LeakCount", "", true, 24, Color.white, TextAnchor.MiddleRight);
            Band(_objCount, 12f, 12f, .30f, .56f);
            _slipRow = new GameObject("ReceiptSlips", typeof(RectTransform)).GetComponent<RectTransform>();
            _slipRow.SetParent(_objectiveStrip, false);
            _slipRow.anchorMin = new Vector2(0f, .07f); _slipRow.anchorMax = new Vector2(1f, .30f);
            _slipRow.offsetMin = new Vector2(12f, 0f); _slipRow.offsetMax = new Vector2(-12f, 0f);
            for (int i = 0; i < 8; i++) _slips.Add(MakeSlip(_slipRow));
            HudFonts.Use(_objectiveText, false, 16, SkinPaper, FontStyle.Bold);
            _objectiveText.alignment = TextAnchor.UpperLeft;
            _objectiveText.horizontalOverflow = HorizontalWrapMode.Wrap; _objectiveText.verticalOverflow = VerticalWrapMode.Truncate;
            _objectiveText.resizeTextForBestFit = true; _objectiveText.resizeTextMinSize = 14; _objectiveText.resizeTextMaxSize = 16;
            _objectiveText.rectTransform.anchorMin = new Vector2(0f, .53f); _objectiveText.rectTransform.anchorMax = new Vector2(1f, .95f);
            _objectiveText.rectTransform.offsetMin = new Vector2(12f, 0f); _objectiveText.rectTransform.offsetMax = new Vector2(-12f, 0f);
            HudFonts.Use(_feedText, false, 13, SkinPaper);
            _feedText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _feedText.verticalOverflow = VerticalWrapMode.Truncate;
            _feedText.lineSpacing = 1.12f;
            var fuse = (RectTransform)_objectiveFill.transform.parent;
            fuse.anchorMin = new Vector2(0f, .185f); fuse.anchorMax = new Vector2(1f, .2f);
            fuse.GetComponent<Image>().color = new Color(1f, 1f, 1f, .1f);

            // The intro card: an invitation with gold corner brackets, a tracked header, the headline and a red stamp.
            _introCard.GetComponent<Image>().color = Color.clear;
            _introAccent.color = Color.clear;
            Card(_introCard, "InviteCard");
            Bracket(_introCard, true); Bracket(_introCard, false);
            _introGroup = _introCard.gameObject.AddComponent<CanvasGroup>();
            _introKicker = SkinText(_introCard, "InviteKicker", "PRIVATE PARTY · INVITE ONLY", false, 10, SkinMuted, TextAnchor.UpperLeft, 1.6f);
            Band(_introKicker, 20f, 20f, .87f, .955f);
            _introAdmit = SkinText(_introCard, "InviteAdmit", "ADMIT ONE", false, 10, SkinGold, TextAnchor.UpperRight, 1.6f);
            Band(_introAdmit, 20f, 20f, .87f, .955f);
            HudFonts.Use(_introTitle, true, 25, SkinPaper);
            _introTitle.alignment = TextAnchor.UpperLeft; _introTitle.horizontalOverflow = HorizontalWrapMode.Overflow;
            Band(_introTitle, 20f, 20f, .72f, .86f);
            _introStamp = SkinText(_introCard, "InviteStamp", "", true, 40, new Color(.89f, .15f, .18f), TextAnchor.UpperLeft);
            Band(_introStamp, 20f, 20f, .55f, .74f);
            _introStamp.rectTransform.pivot = new Vector2(0f, .5f);
            _introStamp.rectTransform.localEulerAngles = new Vector3(0f, 0f, 3f);
            HudFonts.Use(_introBody, false, 13, new Color(.92f, .9f, .86f), FontStyle.Bold);
            _introBody.alignment = TextAnchor.UpperLeft; _introBody.lineSpacing = 1.05f; _introBody.supportRichText = true;
            _introBody.horizontalOverflow = HorizontalWrapMode.Wrap;
            Band(_introBody, 20f, 20f, .05f, .55f);
            var introRect = _introCard;
            introRect.anchorMin = new Vector2(.023f, .29f); introRect.anchorMax = new Vector2(.305f, .69f);

            // Announcements: a red BREAKING tag and a black strip behind the headline.
            _bannerPlate = new GameObject("BannerPlate", typeof(RectTransform)).GetComponent<RectTransform>();
            _bannerPlate.SetParent(_receiptRoot, false);
            _bannerPlate.SetSiblingIndex(_bannerText.transform.GetSiblingIndex());
            var bannerRect = _bannerText.rectTransform;
            _bannerPlate.anchorMin = bannerRect.anchorMin; _bannerPlate.anchorMax = bannerRect.anchorMax; _bannerPlate.offsetMin = _bannerPlate.offsetMax = Vector2.zero;
            _bannerGroup = _bannerPlate.gameObject.AddComponent<CanvasGroup>(); _bannerGroup.blocksRaycasts = false;
            _bannerStrip = Make<HudShape>(_bannerPlate, "BannerStrip").Slant(10, 0, 10, 0).Set(new Color(.04f, .04f, .05f, .93f), new Color(.02f, .02f, .03f, .9f));
            _bannerTag = Make<HudShape>(_bannerPlate, "BannerTag").Slant(10, 0, 10, 0).Set(SkinRed, new Color(.75f, .1f, .13f));
            _bannerTagText = SkinText(_bannerTag.transform, "BannerTagText", "BREAKING", true, 17, Color.white, TextAnchor.MiddleCenter, .8f);
            HudFonts.Use(_bannerText, true, 22, Color.white);
            _bannerText.horizontalOverflow = HorizontalWrapMode.Overflow;
            var outline = _bannerText.GetComponent<Outline>(); if (outline != null) outline.effectDistance = new Vector2(1f, -1f);

            // Leak progress at a tip line.
            _uploadPanel.GetComponent<Image>().color = Color.clear;
            Card(_uploadPanel, "UploadCard").Slant(8, 0, 8, 0).Outline(1f, new Color(SkinGold.r, SkinGold.g, SkinGold.b, .55f));
            HudFonts.Use(_uploadLabel, false, 12, Color.white, FontStyle.Bold, 1.2f);
            _uploadLabel.resizeTextForBestFit = true;
            _uploadLabel.resizeTextMinSize = 10; _uploadLabel.resizeTextMaxSize = 12;
        }

        private static void Bracket(RectTransform parent, bool topLeft)
        {
            Vector2 corner = topLeft ? new Vector2(0f, 1f) : new Vector2(1f, 0f);
            var h = Pin(Make<HudShape>(parent, "Bracket"), corner, corner, Vector2.zero, new Vector2(17f, 2f)); h.color = SkinGold;
            var v = Pin(Make<HudShape>(parent, "Bracket"), corner, corner, Vector2.zero, new Vector2(2f, 17f)); v.color = SkinGold;
        }

        private static Slip MakeSlip(RectTransform row)
        {
            var slip = new Slip();
            slip.rect = new GameObject("Slip", typeof(RectTransform)).GetComponent<RectTransform>();
            slip.rect.SetParent(row, false);
            slip.blank = Fill(Make<HudShape>(slip.rect, "Blank"));
            slip.blank.Set(new Color(.04f, .04f, .05f, .6f), new Color(.04f, .04f, .05f, .6f)).Outline(1f, new Color(SkinGold.r, SkinGold.g, SkinGold.b, .5f));
            slip.mark = SkinText(slip.rect, "Unknown", "?", true, 20, new Color(SkinGold.r, SkinGold.g, SkinGold.b, .62f), TextAnchor.MiddleCenter);
            slip.paper = Fill(Make<HudShape>(slip.rect, "Paper"));
            slip.paper.Set(new Color(.94f, .92f, .86f), new Color(.88f, .85f, .78f));
            slip.paper.teeth = 6; slip.paper.toothDepth = 4f;
            slip.lines = new HudShape[4];
            float[] widths = { .55f, .7f, .42f, .63f };
            for (int i = 0; i < 4; i++)
            {
                var line = Make<HudShape>(slip.paper.transform, "Line");
                var r = line.rectTransform; r.anchorMin = new Vector2(.13f, 0f); r.anchorMax = new Vector2(.13f + widths[i], 0f);
                r.pivot = new Vector2(0f, 1f); r.anchoredPosition = Vector2.zero; r.sizeDelta = new Vector2(0f, 2f);
                line.color = i == 0 ? new Color(.6f, .58f, .54f) : new Color(.72f, .7f, .65f);
                slip.lines[i] = line;
            }
            var stampRoot = new GameObject("Stamp", typeof(RectTransform)).GetComponent<RectTransform>();
            stampRoot.SetParent(slip.paper.transform, false);
            Place(stampRoot, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(0f, -4f), new Vector2(44f, 13f));
            stampRoot.localEulerAngles = new Vector3(0f, 0f, 14f);
            slip.stampFrame = Fill(Make<HudShape>(stampRoot, "StampFrame"));
            slip.stampFrame.fill = false; slip.stampFrame.Outline(1.6f, SkinRed);
            slip.stamp = SkinText(stampRoot, "StampText", "SENT", true, 10, SkinRed, TextAnchor.MiddleCenter, .4f);
            return slip;
        }

        // ------------------------------------------------------------------ per frame
        /// <summary>Seconds the role pass stays up at the start of a round (or after it changes) before it fades away.</summary>
        public const float PassHoldSeconds = 8f, PassFadeSeconds = .9f;
        private CanvasGroup _passGroup;
        private float _passShownAt;
        private int _passRound = -1, _passShownKey;

        // The pass is read once, then gets out of the way: it shows when a round starts and when the pass itself changes
        // (kit, wristband cut), then fades out for the rest of the round. The objective card keeps the live objective.
        private void FadePass(MatchStateNetwork match, int passKey)
        {
            if (_passGroup == null)
            {
                // Not ?? : a missing Unity component is a fake null that ?? lets through.
                if (!_identityPanel.TryGetComponent(out _passGroup)) _passGroup = _identityPanel.gameObject.AddComponent<CanvasGroup>();
                _passGroup.blocksRaycasts = false;
            }
            int round = match == null ? 0 : (int)match.CurrentRound.Value;
            float now = Time.unscaledTime;
            if (round != _passRound || passKey != _passShownKey) { _passRound = round; _passShownKey = passKey; _passShownAt = now; }
            float alpha = 1f - Mathf.Clamp01((now - _passShownAt - PassHoldSeconds) / PassFadeSeconds);
            if (!Mathf.Approximately(_passGroup.alpha, alpha)) _passGroup.alpha = alpha;
        }

        private string _passFor = "", _bannerSized;
        private int _passKey, _bulbStep = -1, _pipsRound = -1;
        private string _objectiveSource, _objectiveUpper;
        private Color _bulbColour;
        private float _pipsHalf;
        private static readonly string KeysLine = $"<color={GoldHex}>F1</color> HELP     <color={GoldHex}>F2</color> ROSTER     <color={GoldHex}>F3</color> HIDE HUD",
            ShowHudLine = $"<color={GoldHex}>F3</color> SHOW HUD";

        /// <summary>Runs after the role HUD has set its texts: the pass kicker, marquee bulbs, vitals art and tickets.</summary>
        private void UpdateHudSkin(NetworkPlayerCharacter local, bool playing)
        {
            if (!playing && _passGroup != null) { _passGroup.alpha = 1f; _passRound = -1; }
            if (_passKicker == null || local == null || !playing) return;
            var match = MatchStateNetwork.Instance;
            bool hunter = local.Role.Value == PlayerRole.Hunter;
            bool alive = local.IsAlive.Value && (hunter || local.Role.Value == PlayerRole.Survivor);
            Color accent = hunter ? new Color(1f, .37f, .24f) : new Color(.25f, .84f, .91f);
            float now = Time.unscaledTime;

            // The pass line and the upper-cased objective are rebuilt only when what they say changes (they were new
            // strings every frame).
            var kit = MatchStateNetwork.KitNow;
            int passKey = !alive ? -1 : hunter ? (int)kit : 1000 + (int)(local.NetworkObjectId * 7919 % 9000);
            if (passKey != _passKey || _passFor.Length == 0)
            {
                _passKey = passKey;
                string pass = hunter ? $"<color={GoldHex}>THE HOST</color>   <color={MutedHex}>{(kit != DiddyKit.None ? "KIT · " + MatchVarietyRules.Name(kit) : "NO PHOTOS · NO EXITS")}</color>"
                    : $"<color={GoldHex}>ALL ACCESS</color>   <color={MutedHex}>GUEST · WRISTBAND {passKey:0000}</color>";
                if (!alive) pass = $"<color={GoldHex}>WRISTBAND CUT</color>   <color={MutedHex}>THE PARTY GOES ON</color>";
                if (pass != _passFor) { _passFor = pass; _passKicker.text = pass; }
            }
            _identityTitle.color = Color.white;
            _passChevron.color = accent;
            string objective = _identityObjective.text;
            if (!ReferenceEquals(objective, _objectiveUpper))
            {
                if (!ReferenceEquals(objective, _objectiveSource)) { _objectiveSource = objective; _objectiveUpper = objective.ToUpperInvariant(); }
                _identityObjective.text = _objectiveUpper;
            }
            FadePass(match, passKey);

            // Marquee: every other bulb dark, chasing along; in the last thirty seconds they turn red and run faster.
            float remaining = match != null && !match.IsHangout ? Mathf.Max(0f, match.PhaseTimer.Value) : 999f;
            bool hurry = remaining <= 30f;
            int step = Mathf.FloorToInt(now * (hurry ? 9f : 3.2f));
            Color bulbOn = hurry ? new Color(1f, .35f, .26f) : hunter ? new Color(1f, .5f, .37f) : new Color(.97f, .84f, .56f);
            // The bulbs and the round pips are re-meshed only when they change (the chase steps a few times a second),
            // not every frame: each change rebuilds the HUD canvas.
            if (step != _bulbStep || bulbOn != _bulbColour)
            {
                _bulbStep = step; _bulbColour = bulbOn;
                for (int i = 0; i < _bulbs.Count; i++)
                {
                    bool lit = (i + step) % 4 != 0;
                    _bulbs[i].color = lit ? bulbOn : new Color(bulbOn.r * .45f, bulbOn.g * .4f, bulbOn.b * .35f, 1f);
                    _bulbs[i].glow = lit ? 3.5f : 0f; _bulbs[i].SetVerticesDirty();
                }
            }
            _marqueeKicker.text = match != null && match.IsHangout ? "HANGING OUT FOR" : hunter ? "LOCKDOWN ENDS IN" : "THE PARTY ENDS IN";
            int round = match == null ? 0 : match.CurrentRound.Value switch { RoundStage.Round1 => 1, RoundStage.Round2 => 2, RoundStage.Round3 => 3, _ => 0 };
            float labelHalf = (_roundLabel.preferredWidth + .8f * Mathf.Max(0, _roundLabel.text.Length - 1)) * .5f;
            if (round != _pipsRound || labelHalf != _pipsHalf)
            {
                _pipsRound = round; _pipsHalf = labelHalf;
                for (int i = 0; i < _roundPips.Count; i++)
                {
                    var pip = _roundPips[i];
                    bool done = i < round;
                    pip.fill = done; pip.Outline(done ? 0f : 1.2f, SkinGoldDim);
                    pip.color = done ? SkinGold : Color.white;
                    pip.rectTransform.anchoredPosition = new Vector2(-labelHalf - 30f + i * 9f, 15.5f);
                    pip.SetVerticesDirty();
                }
            }

            // Vitals.
            float target = Mathf.Clamp01(_statusFill.rectTransform.anchorMax.x);
            if (_segShown < 0f) { _segShown = _segChip = target; }
            if (target < _segShown - .001f) { _segChip = Mathf.Max(_segChip, _segShown); _segShown = target; _segChipHold = .4f; }
            else _segShown = Mathf.MoveTowards(_segShown, target, 1.2f * Time.unscaledDeltaTime);
            if (_segChipHold > 0f) _segChipHold -= Time.unscaledDeltaTime; else _segChip = Mathf.MoveTowards(_segChip, _segShown, .6f * Time.unscaledDeltaTime);
            int capacity = hunter ? Mathf.Clamp(local.OilGunCapacity, 1, 12) : 20;
            if (_statusSegments.count != capacity) { _statusSegments.count = capacity; _statusSegments.gap = hunter ? 4f : 2f; _statusSegments.SetVerticesDirty(); }
            float pulse = !hunter && alive ? LowHealthPulse(_segShown, now) : 0f;
            Color segColour = hunter ? accent : _segShown <= HealthLowThreshold ? Color.Lerp(HealthLow, Color.white, pulse * .3f) : _segShown < .6f ? HealthMid : accent;
            _statusSegments.Show(_segShown, Mathf.Max(_segChip, _segShown), segColour);
            _statusEcg.gameObject.SetActive(!hunter && alive);
            if (!hunter && alive)
            {
                // Faster as health falls: a resting beat at full health, racing when low.
                _ecgPhase = Mathf.Repeat(_ecgPhase + Time.unscaledDeltaTime * Mathf.Lerp(1.4f, .45f, _segShown), 1f);
                _statusEcg.color = segColour;
                _statusEcg.Draw(HudIcons.Heartbeat(_ecgPhase));
            }
            _statusKicker.text = !alive ? "SPECTATING" : hunter ? "OIL PRESSURE" : "VITALS";

            // F1 / F2 / F3 line: gold keys.
            if (!GameControls.UsingController && !TouchControls.Active)
                _hudToggleLabel.text = IsGameplayHudVisible ? KeysLine : ShowHudLine;
            _hudToggleLabel.color = new Color(.8f, .77f, .72f);
            if (_conditionShape != null) _conditionShape.Outline(1f, new Color(_conditionText.color.r, _conditionText.color.g, _conditionText.color.b, .8f));
        }

        /// <summary>The vitals card's big number: the value large, "/ max" smaller and grey.</summary>
        private static string BigNumber(int value, int max) => $"{value}<size=19><color=#8F897F> / {max}</color></size>";

        /// <summary>Ticket states, after the role HUD and the compact layer have written the cells' texts.</summary>
        private void SkinTickets(RoleAbilityCell[] cells, Color accent)
        {
            for (int i = 0; i < cells.Length; i++)
            {
                var cell = cells[i];
                if (cell.KeyCap == null) continue;
                bool equipped = i == 0;
                string status = cell.Status.text;
                bool dim = DiddyPowerSetRules.IsLockedStatus(status) || status.StartsWith("NO ") || status.Contains("EMPTY");
                if (equipped)
                {
                    cell.Background.color = Color.white;
                    ((HudShape)cell.Background).Set(new Color(.16f, .12f, .09f, .96f), new Color(.05f, .045f, .04f, .94f)).Outline(1f, new Color(accent.r, accent.g, accent.b, .75f));
                }
                else
                {
                    cell.Background.color = new Color(1f, 1f, 1f, dim ? .78f : 1f);
                    ((HudShape)cell.Background).Set(SkinInkTop, SkinInkBottom).Outline(0f, Color.clear);
                }
                cell.Selection.color = equipped ? accent : Color.clear;
                // Keycap: filled in the role colour on the equipped ticket, a gold outline elsewhere, sized to its text.
                bool hasKey = cell.Input.text.Length > 0;
                cell.KeyCap.gameObject.SetActive(hasKey);
                // A PlayStation button or a D-pad arm is drawn; an Xbox letter stays a letter, in its button's colour.
                var glyph = hasKey && GameControls.UsingController ? PadGlyphs.ForLabel(cell.Input.text, out _) : null;
                cell.Input.enabled = glyph == null;
                if (glyph != null && cell.Glyph == null)
                {
                    cell.Glyph = Make<HudStrokes>(cell.KeyCap.transform.parent, "PadGlyph");
                    cell.Glyph.thickness = 1.2f; cell.Glyph.raycastTarget = false;
                }
                if (cell.Glyph != null)
                {
                    cell.Glyph.gameObject.SetActive(glyph != null);
                    if (glyph != null)
                    {
                        PadGlyphs.ForLabel(cell.Input.text, out Color mark);
                        cell.Glyph.Draw(glyph);
                        cell.Glyph.color = equipped ? new Color(.04f, .04f, .05f) : dim ? new Color(.56f, .54f, .5f) : mark;
                        Place(cell.Glyph.rectTransform, Vector2.up, Vector2.up, new Vector2(13f, -4f), new Vector2(10f, 10f));
                    }
                }
                float keyWidth = glyph != null ? 14f : Mathf.Clamp(cell.Input.preferredWidth + 8f, 14f, 60f);
                Place(cell.KeyCap.rectTransform, Vector2.up, Vector2.up, new Vector2(13f, -4f), new Vector2(keyWidth, 12f));
                Place(cell.Input.rectTransform, Vector2.up, Vector2.up, new Vector2(13f, -4f), new Vector2(keyWidth, 12f));
                cell.KeyCap.fill = equipped;
                cell.KeyCap.color = Color.white;
                if (equipped) cell.KeyCap.Set(accent, accent).Outline(0f, Color.clear);
                else cell.KeyCap.Outline(1f, dim ? new Color(.36f, .35f, .32f) : new Color(SkinGold.r, SkinGold.g, SkinGold.b, .7f));
                cell.KeyCap.SetVerticesDirty();
                cell.Input.color = equipped ? new Color(.04f, .04f, .05f) : dim ? new Color(.56f, .54f, .5f) :
                    GameControls.UsingController && PadGlyphs.LetterColour(cell.Input.text, out Color letter) ? letter : SkinGold;
                cell.Icon.color = dim ? new Color(.48f, .46f, .43f) : SkinPaper;
                cell.Icon.rectTransform.anchoredPosition = new Vector2(hasKey ? 6f : 0f, -10f);
                if (dim) cell.Title.color = new Color(.56f, .54f, .5f);
                cell.Status.color = status.Contains("READY") ? SkinReady
                    : dim ? new Color(.78f, .55f, .48f)
                    : status.Contains("ACTIVE") || status.Contains("ON ·") ? SkinWarn
                    : (status.Length > 1 && char.IsDigit(status[0]) && status.EndsWith("s")) ? new Color(.62f, .9f, .96f)
                    : new Color(.78f, .76f, .72f);
                FitTicketStatus(cell.Status);
            }
        }

        // A long status ("NEED 3 PRESSURE" across eight of Diddy's tickets) steps its type down to fit its ticket instead of
        // running onto the next one; short ones keep the designed size. Only writes the size when it changes.
        private const int TicketStatusSize = 10, TicketStatusMinSize = 7;
        private static void FitTicketStatus(Text status)
        {
            float room = status.rectTransform.rect.width;
            string text = status.text;
            if (room <= 1f || string.IsNullOrEmpty(text)) return;
            int size = Mathf.Max(1, status.fontSize), spaces = 0;
            foreach (char c in text) if (c == ' ') spaces++;
            // preferredWidth is at the current size; HudTracking adds .2 per glyph and .18 of the size per word gap.
            float wide = (status.preferredWidth + spaces * size * .18f) * TicketStatusSize / size + text.Length * .2f;
            int want = wide <= room ? TicketStatusSize : Mathf.Clamp(Mathf.FloorToInt(TicketStatusSize * room / wide), TicketStatusMinSize, TicketStatusSize);
            if (want != status.fontSize) status.fontSize = want;
        }

        private readonly KeyedText<(int current, int target)> _objectiveCountCache = new KeyedText<(int, int)>();
        /// <summary>One slip per photo the team has sent before the raid; the escape target once a gate is opening.</summary>
        private void UpdateSlips(MatchStateNetwork match, NetworkPlayerCharacter local, float stampAge)
        {
            if (_slipRow == null) return;
            int leaked = match.ReceiptsLeaked.Value, required = Mathf.Max(1, match.ReceiptsRequired.Value);
            bool raid = match.Raid.Value != RaidStage.None;
            bool goalMet = raid && match.GuestsGotOut;
            bool againstGuests = local.Role.Value == PlayerRole.Hunter || local.IsTraitor.Value;
            _objKicker.text = goalMet ? (againstGuests ? "GUEST GOAL MET" : "TEAM GOAL MET") : raid ? "ESCAPED / NEEDED" : "PHOTOS UPLOADED";
            _objKicker.color = goalMet ? SkinReady : SkinGold;
            int current = raid ? match.EscapedCount.Value : leaked;
            int target = raid ? match.EscapesNeededToWin : required;
            _objectiveCountCache.Show(_objCount, (current, target), k => $"{k.current}<size=17><color=#BDB6AA> / {k.target}</color></size>");
            Band(_objKicker, 12f, _objCount.preferredWidth + 24f, raid ? .17f : .34f, raid ? .39f : .52f);
            Band(_objCount, 12f, 12f, raid ? .13f : .30f, raid ? .43f : .56f);
            float width = _slipRow.rect.width, height = _slipRow.rect.height;
            int n = Mathf.Clamp(required, 1, _slips.Count);
            float gap = 6f, slipWidth = Mathf.Min(height * .76f, (width - gap * (n - 1)) / n);
            for (int i = 0; i < _slips.Count; i++)
            {
                var slip = _slips[i];
                bool shown = i < n;
                if (slip.rect.gameObject.activeSelf != shown) slip.rect.gameObject.SetActive(shown);
                if (!shown) continue;
                // Right-aligned, like the rest of the corner.
                float x = width - (n - i) * slipWidth - (n - 1 - i) * gap;
                slip.rect.anchorMin = slip.rect.anchorMax = Vector2.zero; slip.rect.pivot = Vector2.zero;
                slip.rect.anchoredPosition = new Vector2(x, 0f); slip.rect.sizeDelta = new Vector2(slipWidth, height);
                bool done = i < leaked;
                slip.paper.gameObject.SetActive(done); slip.blank.gameObject.SetActive(!done); slip.mark.gameObject.SetActive(!done);
                if (!done) continue;
                for (int l = 0; l < slip.lines.Length; l++) slip.lines[l].rectTransform.anchoredPosition = new Vector2(0f, height - 8f - l * 5f);
                bool newest = i == leaked - 1;
                float punch = newest ? 1f - Mathf.Clamp01(stampAge / .3f) : 0f;
                slip.stampFrame.transform.parent.localScale = Vector3.one * (1f + .9f * punch * punch);
                slip.stamp.color = slip.stampFrame.outlineColor = new Color(SkinRed.r, SkinRed.g, SkinRed.b, 1f - .5f * punch);
                slip.stampFrame.SetVerticesDirty();
            }
        }

        /// <summary>Splits a headline like "YOU'RE AT DIDDY'S PARTY. GET OUT." into the headline and its red stamp.</summary>
        private void SetIntroHeadline(string headline)
        {
            if (_introStamp == null) { _introTitle.text = headline; return; }
            string trimmed = headline.TrimEnd();
            int cut = trimmed.Length > 1 ? trimmed.LastIndexOf(". ", trimmed.Length - 2, System.StringComparison.Ordinal) : -1;
            _introTitle.text = cut > 0 ? trimmed.Substring(0, cut + 1) : trimmed;
            _introStamp.text = cut > 0 ? trimmed.Substring(cut + 2) : "";
        }

        /// <summary>The intro body with its numbered steps set in gold display numerals.</summary>
        private static string IntroBodyText(string body)
        {
            var lines = body.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (line.Length > 2 && char.IsDigit(line[0]) && line[1] == '.')
                    lines[i] = $"<color={GoldHex}><size=17>0{line[0]}</size></color>   {line.Substring(2).TrimStart()}";
                else lines[i] = $"<color=#BDB6AA>{line}</color>";
            }
            return string.Join("\n", lines);
        }

        private void SetIntroAlpha(float alpha)
        {
            if (_introGroup != null) _introGroup.alpha = alpha;
        }

        /// <summary>The BREAKING strip follows the banner: same alpha and punch, sized to the headline.</summary>
        private void UpdateBannerPlate(bool shown, float alpha, float scale)
        {
            if (_bannerPlate == null) return;
            if (_bannerPlate.gameObject.activeSelf != shown) _bannerPlate.gameObject.SetActive(shown);
            if (!shown) return;
            _bannerGroup.alpha = alpha;
            _bannerPlate.localScale = Vector3.one * scale;
            float tagWidth = _bannerTagText.preferredWidth + 30f, height = 40f;
            // A long headline steps its type down until it fits beside the tag.
            if (_bannerText.text != _bannerSized)
            {
                _bannerSized = _bannerText.text;
                float room = _bannerPlate.rect.width - tagWidth - 50f;
                _bannerText.fontSize = 22;
                while (_bannerText.fontSize > 13 && _bannerText.preferredWidth > room) _bannerText.fontSize--;
            }
            float textWidth = _bannerText.preferredWidth, stripWidth = textWidth + 50f;
            float total = tagWidth + stripWidth - 4f, left = -total * .5f;
            Place(_bannerTag.rectTransform, new Vector2(.5f, .5f), new Vector2(0f, .5f), new Vector2(left, 0f), new Vector2(tagWidth, height));
            Place(_bannerStrip.rectTransform, new Vector2(.5f, .5f), new Vector2(0f, .5f), new Vector2(left + tagWidth - 4f, 0f), new Vector2(stripWidth, height));
            // The headline sits centred on the strip, so it moves right by half the tag.
            _bannerText.rectTransform.anchoredPosition = new Vector2((tagWidth - 4f) * .5f * scale, 0f);
            _bannerTag.color = Color.white;
            var tint = _bannerText.color;
            bool plain = tint.r > .9f && tint.g > .9f && tint.b > .9f;
            _bannerTag.Set(plain ? SkinRed : tint * .85f + new Color(0, 0, 0, .15f), plain ? new Color(.75f, .1f, .13f) : tint * .65f + new Color(0, 0, 0, .35f));
            _bannerTagText.color = plain || (tint.r + tint.g + tint.b) < 1.9f ? Color.white : new Color(.04f, .04f, .05f);
        }
    }
}
