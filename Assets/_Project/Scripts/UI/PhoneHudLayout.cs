using ProjectHollywood.Player;

namespace ProjectHollywood.UI
{
    /// <summary>
    /// The touch HUD's progressive disclosure: a small summary card instead of the pass, status card and minimap, and the
    /// ability tray and extra buttons behind MORE. Every touch screen gets it, tablets too (the full desktop HUD under a
    /// dozen touch buttons was far too busy); desktop keeps its own presentation.
    /// </summary>
    public static class PhoneHudLayout
    {
        public static bool ActionsExpanded { get; set; }

        /// <summary>Menus on a touch screen (sized for the small screen whatever is plugged in).</summary>
        public static bool Compact => TouchControls.Enabled;

        /// <summary>
        /// The in-match HUD's touch layout: a touch screen with no controller in use. Pick up a controller and the match
        /// plays like the PC version (the full HUD, no on-screen buttons); touch the screen and the touch layout is back.
        /// </summary>
        public static bool MatchHud => TouchControls.Active;
    }
}
