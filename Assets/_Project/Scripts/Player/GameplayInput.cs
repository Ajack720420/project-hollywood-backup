using UnityEngine;

namespace ProjectHollywood.Player
{
    public struct GameplayInput
    {
        public Vector2 move, look;
        public bool sprint, jump, crouch, interact, attack, oilGun, oilBottle, spray, rush, heal, reveal, cloak, flashlight, spectate, shout, gadget;
        // Animation mechanics: emote wheel (held), dodge (Left Alt), and drinking a soda (R; on a pad the wheel, or D-pad left at a hangout).
        public bool emote, dodge, drink;
        /// <summary>The touch LOCK button: toggles holding the camera on whoever is in sight (LockOnRules).</summary>
        public bool lockOn;
        /// <summary>The bottle button is down (Diddy holds it to pour a slip trap, OilTrapRules.HoldToPour).</summary>
        public bool oilBottleHeld;
        /// <summary>The touch TRAP button: Diddy pours a slip trap just in front of him (OilTrapRules).</summary>
        public bool oilTrap;
        // Diddy's one-shot boost (H; on a pad the wheel) and a guest's decoy burner (X / D-pad left).
        public bool boost, decoy;
        /// <summary>The sprint button went down this frame (toggle sprint), and a guest's ping (T / D-pad right, Diddy's rush buttons).</summary>
        public bool sprintPressed, ping;
        // A controller's buttons that mean something different by side or by what's in hand (PadLayout): NetworkPlayerCharacter
        // sorts them out, so the keyboard's own attack, bottle and dodge keep working as they always have.
        /// <summary>Swing the axe or the bat.</summary>
        public bool padSwing;
        /// <summary>Fire or use what's in hand.</summary>
        public bool padFire;
        /// <summary>Held: Diddy locks on, a guest aims.</summary>
        public bool padFocus;
        /// <summary>Diddy's bottle, a guest's dodge.</summary>
        public bool padItem, padItemHeld;
    }

}
