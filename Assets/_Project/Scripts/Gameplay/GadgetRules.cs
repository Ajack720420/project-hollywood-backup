using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    // FreezeRay and TimeGun are arsenal caches: grabbing one adds a charge to that weapon instead of being held.
    public enum Gadget : byte { None = 0, PaparazziCamera = 1, Subpoena = 2, AirHorn = 3, FreezeRay = 4, TimeGun = 5 }

    // Guest-side stun gadgets found around the map. Each one is a different way to buy an escape:
    // the camera rewards catching Diddy looking at you, the subpoena rewards aim at range,
    // the air horn is a panic button when he's already on top of you.
    public static class GadgetRules
    {
        public const int FieldCount = 5;
        public const float RespawnSeconds = 35f, PickupRange = 2.2f, UseCooldown = 1.2f;
        // After any gadget stun Diddy shrugs off further gadget stuns for a moment: no stun-locking.
        public const float StunImmunitySeconds = 5f;

        public const float CameraRange = 11f, CameraConeDot = .80f, CameraFacingDot = .2f;
        public const float SubpoenaRange = 18f, SubpoenaAimDegrees = 9f;
        public const float HornRadius = 4.6f, HornKnockback = 2.4f;

        public const float ArsenalRespawnSeconds = 50f;
        public static bool IsArsenal(Gadget gadget) => gadget == Gadget.FreezeRay || gadget == Gadget.TimeGun;

        public static int Charges(Gadget gadget) => gadget switch
        {
            Gadget.FreezeRay => 1,
            Gadget.TimeGun => 1,
            Gadget.PaparazziCamera => 2,
            Gadget.Subpoena => 1,
            Gadget.AirHorn => 2,
            _ => 0
        };

        public static float StunSeconds(Gadget gadget) => gadget switch
        {
            Gadget.PaparazziCamera => 3.5f,
            Gadget.Subpoena => 5f,
            Gadget.AirHorn => 2.2f,
            _ => 0f
        };

        public static string Name(Gadget gadget) => gadget switch
        {
            Gadget.PaparazziCamera => "PAPARAZZI CAMERA",
            Gadget.Subpoena => "SUBPOENA",
            Gadget.AirHorn => "DJ AIR HORN",
            Gadget.FreezeRay => "FREEZE RAY",
            Gadget.TimeGun => "TIME GUN",
            _ => "NOTHING"
        };

        public static string Hint(Gadget gadget) => gadget switch
        {
            Gadget.PaparazziCamera => "flash him when he's looking at you",
            Gadget.Subpoena => "aim and throw: longest stun",
            Gadget.AirHorn => "close-range blast that knocks him back",
            Gadget.FreezeRay => "one shot: ices him for a few seconds",
            Gadget.TimeGun => "one shot: slows him to half speed",
            _ => ""
        };

        public static string HitLine(Gadget gadget) => gadget switch
        {
            Gadget.PaparazziCamera => "NO PHOTOS!!",
            Gadget.Subpoena => "YOU'VE BEEN SERVED!",
            Gadget.AirHorn => "BWAAAAAP!",
            _ => "STUNNED!"
        };

        public static readonly string[] StunAnnouncements =
        {
            "{0} got Diddy with the {1}!",
            "{0} hit Diddy with the {1}. He's seeing stars.",
            "{0} used the {1}. Diddy is NOT having a good night.",
        };

        public static Gadget ForSlot(int slot) => (Gadget)(1 + Mathf.Abs(slot) % 3);
    }
}
