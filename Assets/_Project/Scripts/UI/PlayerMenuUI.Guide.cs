using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;

namespace ProjectHollywood.UI
{
    // The pause menu's HOW TO PLAY page and the controls lists, written for the local player's side (Diddy, a guest, or
    // Diddy's secret traitor) so nobody has to read the other side's buttons.
    public sealed partial class PlayerMenuUI
    {
        private static bool _guideDiddy;

        private static bool LocalIsDiddy
        {
            get
            {
                var local = NetworkPlayerCharacter.LocalPlayer;
                return local != null && local.IsSpawned && local.Role.Value == PlayerRole.Hunter;
            }
        }

        private static bool LocalIsTraitor
        {
            get
            {
                var local = NetworkPlayerCharacter.LocalPlayer;
                return local != null && local.IsSpawned && local.IsTraitor.Value;
            }
        }

        private void ShowHowToPlay()
        {
            Build("HOW TO PLAY", Page.HowToPlay);
            var role = Label(RoleGuide(LocalIsDiddy, LocalIsTraitor), .045f, .19f, .50f, .87f, 15);
            role.alignment = TextAnchor.UpperLeft; role.lineSpacing = 1.1f;
            FitGuide(role);
            var events = Label(EventsGuide(), .53f, .19f, .955f, .87f, 15);
            events.alignment = TextAnchor.UpperLeft; events.lineSpacing = 1.1f;
            FitGuide(events);
            Button("HowToPlayBackButton", "BACK", .045f, .065f, .26f, .16f, Back);
            Button("HowToPlayControlsButton", "CONTROLS & AUDIO", .275f, .065f, .60f, .16f, ShowControls);
            if (GameControls.UsingController) Button("HowToPlayControllerButton", "CONTROLLER", .615f, .065f, .955f, .16f, ShowControllerMap);
            Finish("HowToPlayBackButton");
        }

        // The sides' guides run to different lengths: the type steps down until the column fits above the buttons.
        private static void FitGuide(UnityEngine.UI.Text text)
        {
            text.horizontalOverflow = HorizontalWrapMode.Wrap; text.verticalOverflow = VerticalWrapMode.Truncate;
            text.resizeTextForBestFit = true; text.resizeTextMinSize = 9; text.resizeTextMaxSize = 15;
        }

        // The controller's two things a new player has to be told, top of the list.
        private static string WheelLines(bool diddy)
        {
            if (!GameControls.UsingController) return "";
            string wheel = $"• [{GameControls.WheelLabel}] for your WEAPON WHEEL. Point the right stick, let go. [{GameControls.FireLabel}] fires or uses what you picked.\n";
            return diddy ? wheel + "• Guests close in front of you LOCK ON by themselves. Move the right stick to get your camera back.\n" +
                    $"• [{GameControls.LockOnLabel}] locks on from further away. While you hold it, flick the right stick to change guest.\n"
                : wheel + $"• [{GameControls.PadName(PadLayout.Item)}] DODGES. Time it right and the axe goes straight through you.\n";
        }

        public static string RoleGuide(bool diddy, bool traitor)
        {
            if (traitor)
                return "<b>YOU SIGNED THE 360 DEAL</b>\nYou're Diddy's secret traitor. Nobody else knows.\n\n" +
                       $"• [{GameControls.AttackLabel}] dirty work: trip the guest in front of you, lock a closet with someone in it, or jam a door shut.\n" +
                       $"• [{GameControls.OilLabel}] pours a baby-oil slick (two a match).\n" +
                       "• Every trick tips Diddy off to where you are.\n" +
                       "• You win when Diddy wins. Stay close to the guests and don't get caught.";
            if (diddy)
                return "<b>AS DIDDY</b>\n" +
                       "1. Catch the CIA operatives before they upload enough photos. Listen for buzzing phones.\n" +
                       "2. Destroy evidence you find. Watch the Starlinks where guests send their photos.\n" +
                       "3. If a gate opens, stop guests escaping. You win if time runs out before enough escape.\n\n" +
                       WheelLines(true) +
                       $"• Two axe hits put a guest down. Finish them, or [{GameControls.InteractLabel}] carry them to a signing table: nobody breaks free of your arms, only a stun on you drops them.\n" +
                       "• One guest a match can sign the 360 Deal and secretly turn traitor for you.\n" +
                       $"• X-RAY [{GameControls.XRayLabel}]: {XRayRules.Seconds:0}s of seeing every guest within {XRayRules.Range:0} m through walls, hiders too. Recharges {XRayRules.Cooldown:0}s; the guests it finds are warned.\n" +
                       "• You start with two of SWITCH, WIDE SPRAY and OIL RUSH. The third is in a gold power case by a signing table, marked on your map.\n" +
                       "• TAKE THAT! shakes guests nearby: they slow down, and a photo or send in progress is spoiled.\n" +
                       "• Watch for camera flashes: a guest just photographed evidence there.\n" +
                       "• Pink cocaine opens up at halftime: double speed for ten seconds, once.\n" +
                       "• The Blackout Shades are hidden by a signing table. Find them to toggle invisibility.";
            return "<b>AS A GUEST</b>   (a CIA operative)\n" +
                   "You're a CIA operative, undercover at the party.\n" +
                   "1. Diddy jammed every signal. Find the evidence (big, ridiculous, a viewfinder round it) and PHOTOGRAPH it: hold still a moment, and the flash can give you away.\n" +
                   "2. Each unsent photo makes you more NERVOUS: slower, with your heart pounding, and your phone buzzes as it hunts for signal. You can hold three.\n" +
                   "3. Upload them at a STARLINK dish. More photos take longer to send. Used Starlinks move: check your map.\n" +
                   "4. If Diddy downs you he smashes your phone and every unsent photo is lost.\n" +
                   "5. Send enough to open a gate. Escape through it: at least half the starting guests must escape for your team to win. The HUD shows how many.\n\n" +
                   WheelLines(false) +
                   "• Crouch against a wall or under a table: in cover he can barely see you.\n" +
                   "• Closets hide you and muffle your phone, but a traitor can lock you in.\n" +
                   "• Decoy burners buzz just like a phone full of photos. Throw them away from where you're going.\n" +
                   "• Stun him with a camera, subpoena or air horn. Bats are rare and break in one hit.\n" +
                   "• Hurt, you drip blood and he can follow the trail. A medkit stops the bleeding.\n" +
                   "• Chased? Run into a house and shut the door: it's braced, he has to kick it in. Then dive out a back window. He can't fit, so he goes round.\n" +
                   "• One thing in your hands at a time: carry two and you're no faster than him.\n" +
                   "• Downed? Crawl away. A teammate can help you up, or free you from a signing table. Carried off? Nobody breaks free alone: a teammate has to stun Diddy to drop you.";
        }

        public static string EventsGuide()
        {
            var text = new System.Text.StringBuilder("<b>PARTY EVENTS</b>   every couple of minutes\n");
            foreach (var e in PartyEventRules.All)
                text.Append($"<color=#{ColorUtility.ToHtmlStringRGB(PartyEventPresenter.ColorOf(e))}>{PartyEventRules.Title(e)}</color>  {EventLine(e)}\n");
            text.Append("\n<b>THE CLOCK</b>\nThree rounds of eight minutes. Halftime unlocks Diddy's pink.\n" +
                        "The final round gets a one-minute warning, then the last ten seconds count down.\n" +
                        "An open gate gives you two minutes to escape. Once enough guests escape to win, anyone still inside has up to twenty seconds left.");
            return text.ToString();
        }

        private static string EventLine(PartyEvent e) => e switch
        {
            PartyEvent.Blackout => "The lights die. Flashlights still work, and give you away.",
            PartyEvent.BassDrop => "The music drowns out buzzing phones and footsteps.",
            PartyEvent.Paparazzi => "Camera flashes show everyone where Diddy is (not while he's invisible).",
            PartyEvent.SecuritySweep => "Diddy sees every guest out in the open. Get in a closet.",
            PartyEvent.HypeMan => "Diddy runs a quarter faster for a while.",
            _ => ""
        };

        // Toggle sprint (GAMEPLAY › ASSISTS) changes what the button does.
        private static string SprintWord => GameplayAssistPreferences.ToggleSprint ? "Sprint (toggle)" : "Sprint";
        private static string PadSprintWord => GameplayAssistPreferences.ToggleControllerSprint ? "Sprint (toggle)" : "Sprint";

        private static string ControllerGuide(bool diddy)
        {
            string a = GameControls.PadName(PadLayout.Jump), b = GameControls.PadName(PadLayout.Crouch), use = GameControls.InteractLabel;
            string swing = GameControls.AttackLabel, fire = GameControls.FireLabel, wheel = GameControls.WheelLabel, item = GameControls.PadName(PadLayout.Item);
            string light = GameControls.PadName(PadLayout.Light), map = GameControls.PadName(PadLayout.MapEmote);
            return diddy
                ? $"CONTROLLER · DIDDY\nLeft stick Move · Right stick Look · [{GameControls.PadName(PadLayout.Sprint)}] {PadSprintWord}\n[{a}] Jump · [{b}] Crouch · [{use}] Use / pick up / carry\n" +
                  $"[{swing}] Axe · [{fire}] Oil gun · [{GameControls.LockOnLabel}] Lock on from further\n" +
                  $"[{item}] Bottle (hold: slip trap) · [{wheel}] WEAPON WHEEL\n" +
                  $"D-pad ↑ X-ray · ↓ TAKE THAT! · ← Spray · → Rush\n[{light}] Flashlight · [{map}] Tap: Map, hold: Emote · [{GameControls.PauseLabel}] Pause"
                : $"CONTROLLER · GUEST\nLeft stick Move · Right stick Look · [{item}] Dodge\n[{a}] Jump / vault · [{b}] Crouch (cover) · [{use}] Use / photograph / upload\n" +
                  $"[{swing}] Bat · [{fire}] Fire / use what you're holding · [{GameControls.PadHold(PadLayout.Focus)}] Aim\n" +
                  $"[{wheel}] WEAPON WHEEL\n" +
                  $"D-pad ↑ Reveal · ↓ Medkit · ← Decoy · → Ping\n[{light}] Flashlight · [{map}] Tap: Map, hold: Emote\n[{map}] Next camera when out · [{GameControls.PauseLabel}] Pause";
        }

        // The second column: the on-screen controls on phones and tablets (a pad still gets the first), else the keyboard.
        private static string SecondGuide(bool diddy) => TouchControls.Enabled ? TouchGuide(diddy) : KeyboardGuide(diddy);

        private static string TouchGuide(bool diddy)
        {
            string abilities = PhoneHudLayout.Compact ? "MORE: abilities and extra actions · MAP: navigate\n" : "Tap the ability bar to use your abilities\n";
            return (diddy ? "TOUCH · DIDDY\n" : "TOUCH · GUEST\n") +
                (diddy ? "Left side: move · rim: sprint (gold when active)\n" : "Left side: ease to walk · push farther to run\n") +
                "Look: drag right side or ATTACK / JUMP / DODGE\n" +
                (diddy ? "JUMP · USE · ATTACK\n" : "CROUCH / STAND · USE · NEXT when out\n") + abilities +
                (diddy ? "BOTTLE: tap to throw · hold to pour a trap\nOil gun · spray · rush · switch · cloak · shout · X-RAY\n"
                    : "Freeze · time · medkit · gadget · light\nDECOY · SODA · PING · REVEAL · DODGE\n") +
                "Tap timer: roster · hold EMOTE and slide · PAUSE";
        }

        // Short lines: the column is narrow, and a wrapped binding reads as two.
        private static string KeyboardGuide(bool diddy) => diddy
            ? $"KEYBOARD & MOUSE · DIDDY\nWASD Move · Mouse Look · Shift {SprintWord} · Space Jump\nC Crouch · F Interact / pick up · LMB / V Attack\n" +
              "1-3 Weapons · G Oil gun · B Oil bottle · R Spray\nT Rush · Z TAKE THAT! · H Pink cocaine · M Map\nI Invisibility · L Light · Enter X-ray · Alt Dodge\nHold J Emote · Esc Pause · F3 HUD"
            : "KEYBOARD & MOUSE · GUEST\nWASD Move · Mouse Look · Space Jump / vault\nC Crouch (cover) · F Interact · LMB / V Attack\n" +
              "1-3 Weapons · G Freeze · Y Time gun · T Ping · M Map\nZ Gadget / cooking oil · B Spill oil · X Decoy\nH Heal · R Energy drink · Alt / Mouse 4 Dodge · L Light\nEnter Reveal · Hold J Emote · Tab Spectate · Esc Pause";
    }
}
