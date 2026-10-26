using UnityEngine;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    // The lobby / countdown panels and the results card in the same party-pass look as the match HUD (GameplayHudUI.Skin):
    // dark gradient cards with gold brackets and foil, heavy display type for headlines and numbers, condensed labels.
    // The results card reads as the gossip rag's late edition. Layout and texts are as before; only the dressing changes.
    public partial class GameplayHudUI
    {
        private void SkinLobbyHud()
        {
            // Top bar: a dark strip with a gold foil underline; the phase in display type, the countdown big.
            _topBar.GetComponent<Image>().color = Color.clear;
            HudKit.Card(_topBar, "TopBarCard");
            HudKit.Foil(_topBar, false);
            HudFonts.Use(_topPhaseText, true, 18, _topPhaseText.color);
            HudFonts.Use(_topTimerText, true, 26, Color.white);
            HudFonts.Use(_topEndpointText, false, 13, _topEndpointText.color, FontStyle.Bold, .4f);

            // Role banner: a slanted chip with a gold edge.
            _roleBar.GetComponent<Image>().color = Color.clear;
            HudKit.Card(_roleBar, "RoleBannerChip").Slant(12, 0, 12, 0).Outline(1f, new Color(HudKit.Gold.r, HudKit.Gold.g, HudKit.Gold.b, .65f));
            HudFonts.Use(_roleBannerText, true, 18, _roleBannerText.color);

            // Roster and loadout cards: gradient card, brackets instead of the coral edge.
            foreach (var panel in new[] { _rosterPanel, _vitalsPanel })
            {
                panel.GetComponent<Image>().color = Color.clear;
                HudKit.Card(panel, "Card");
                HudKit.Brackets(panel);
                foreach (var accent in new[] { "RosterAccent", "VitalsAccent" })
                {
                    var found = panel.Find(accent);
                    if (found != null) found.GetComponent<Image>().color = Color.clear;
                }
            }
            HudFonts.Use(_rosterText, false, 14, _rosterText.color, FontStyle.Bold);
            HudFonts.Use(_vitalsAndInventoryText, false, 14, _vitalsAndInventoryText.color, FontStyle.Bold);
        }

        private void SkinResults()
        {
            if (_resultsCard == null) return;
            _resultsCard.GetComponent<Image>().color = Color.clear;
            HudKit.Card(_resultsCard, "ResultsCardShape", .82f);
            HudKit.Brackets(_resultsCard, 26f, 3f);
            HudKit.Foil(_resultsCard, true, 0f);
            var rule = _resultsCard.Find("WarmAccentRule");
            if (rule != null) rule.GetComponent<Image>().color = HudKit.Red;

            HudFonts.Use(_resultsEyebrowText, false, 13, HudKit.Gold, FontStyle.Bold, 1.2f);
            _resultsEyebrowText.horizontalOverflow = HorizontalWrapMode.Overflow;
            HudFonts.Use(_resultsTitleText, true, 50, HudKit.Paper);
            _resultsTitleText.resizeTextMinSize = 30; _resultsTitleText.resizeTextMaxSize = 50;
            HudFonts.Use(_resultsSummaryText, false, 19, new Color(.88f, .86f, .82f), FontStyle.Bold);
            _resultsSummaryText.resizeTextMinSize = 15; _resultsSummaryText.resizeTextMaxSize = 19;

            var strip = _resultsCard.Find("KeyStatStrip");
            if (strip != null)
            {
                strip.GetComponent<Image>().color = Color.clear;
                HudKit.Card(strip, "StatTicket", .9f).Slant(0, 0, 14, 0);
                var top = strip.Find("StatTopRule");
                if (top != null) top.GetComponent<Image>().color = HudKit.Gold;
                var divider = strip.Find("StatDivider");
                if (divider != null) divider.GetComponent<Image>().color = new Color(HudKit.Gold.r, HudKit.Gold.g, HudKit.Gold.b, .35f);
            }
            HudFonts.Use(_resultsMetricLabelText, false, 12, HudKit.Gold, FontStyle.Bold, 1.4f);
            HudFonts.Use(_resultsMetricValueText, true, 42, HudKit.Gold);
            _resultsMetricValueText.resizeTextMinSize = 28; _resultsMetricValueText.resizeTextMaxSize = 42;
            HudFonts.Use(_resultsBadgeText, false, 15, HudKit.Paper, FontStyle.Bold, .5f);
            _resultsBadgeText.resizeTextMinSize = 11; _resultsBadgeText.resizeTextMaxSize = 15;
            HudFonts.Use(_resultsBreakdownText, false, 14, new Color(.82f, .8f, .76f), FontStyle.Bold);
            _resultsBreakdownText.resizeTextMinSize = 11; _resultsBreakdownText.resizeTextMaxSize = 14;
            HudFonts.Use(_resultsFootnoteText, false, 13, HudKit.Muted, FontStyle.Bold);
            _resultsFootnoteText.resizeTextMinSize = 10; _resultsFootnoteText.resizeTextMaxSize = 13;
            HudFonts.Use(_resultsDisplayText, false, 11, new Color(.89f, .88f, .82f, .82f), FontStyle.Bold, 1f);
        }
    }
}
