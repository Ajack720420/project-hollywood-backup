using UnityEngine;

namespace ProjectHollywood.Player
{
    public struct GameplayInput
    {
        public Vector2 move, look;
        public bool sprint, jump, crouch, interact, attack, oilGun, oilBottle, spray, rush, heal, reveal, cloak, flashlight, spectate, shout, gadget;
        // Animation mechanics: emote wheel (held), dodge (Left Alt; the left-stick click only counts for guests, whose
        // stick click is not a sprint), and drinking a soda (the guest's spray buttons, R / D-pad left).
        public bool emote, dodge, dodgeStick, drink;
        /// <summary>The touch LOCK button: toggles holding the camera on whoever is in sight (LockOnRules).</summary>
        public bool lockOn;
        /// <summary>The bottle button is down (Diddy holds it to pour a slip trap, OilTrapRules.HoldToPour).</summary>
        public bool oilBottleHeld;
        /// <summary>The touch TRAP button: Diddy pours a slip trap just in front of him (OilTrapRules).</summary>
        public bool oilTrap;
        // Diddy's one-shot boost (H / Y) and a guest's decoy burner (X / D-pad up, which only Diddy uses otherwise).
        public bool boost, decoy;
        /// <summary>The sprint button went down this frame (toggle sprint), and a guest's ping (T / D-pad right, Diddy's rush buttons).</summary>
        public bool sprintPressed, ping;
        /// <summary>A pad's right stick went down: Diddy's lock-on, a guest's flashlight (NetworkPlayerCharacter sorts out which).</summary>
        public bool padStickPress;
    }

}
