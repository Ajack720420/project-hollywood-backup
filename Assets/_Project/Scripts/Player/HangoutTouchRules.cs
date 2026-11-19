using System.Collections.Generic;
using ProjectHollywood.Gameplay;
using UnityEngine;

namespace ProjectHollywood.Player
{
    /// <summary>
    /// What phones and tablets get at a hangout (TouchControlsHud.Hangout): a GUN button that changes the gun, ATTACK that
    /// fires it (held for the SMG), a gentle aim assist, and in a car GAS and REVERSE pedals with ATTACK as the horn and JUMP
    /// as the handbrake. Pure rules, kept here so they can be tested without a screen.
    /// </summary>
    public static class HangoutTouchRules
    {
        // Spots in the thumb cluster, canvas units from its bottom-right corner (the ATTACK / JUMP spots are TouchControlsHud's own).
        public static readonly Vector2 AttackSpot = new Vector2(-132f, 210f), JumpSpot = new Vector2(-262f, 140f);
        public const float AttackSize = 124f, JumpSize = 88f;
        /// <summary>The pedals sit on the big thumb targets ATTACK and JUMP leave while driving.</summary>
        public static readonly Vector2 GasSpot = AttackSpot, ReverseSpot = JumpSpot;
        public const float GasSize = AttackSize, ReverseSize = JumpSize;
        /// <summary>The gun button has the spot decoys have in a match (nothing in a hangout uses it).</summary>
        public static readonly Vector2 GunSpot = new Vector2(-392f, 150f);
        public const float GunSize = 76f;
        /// <summary>In a car ATTACK becomes the horn and JUMP the handbrake, moved clear of the pedals.</summary>
        public static readonly Vector2 HornSpot = new Vector2(-392f, 150f), DriftSpot = new Vector2(-276f, 252f);
        public const float HornSize = 72f, DriftSize = 76f;
        /// <summary>RADIO, for anyone in a car, takes the dodge's spot beside USE (nobody dodges from a seat).</summary>
        public static readonly Vector2 RadioSpot = new Vector2(-258f, 362f);
        public const float RadioSize = 76f;

        /// <summary>The aim assist's half-angle on a touch screen: a thumb dragging the camera only has to point near a friend.</summary>
        public const float TouchAssistDegrees = 7f;

        public static bool DrivingLayout(bool hangout, bool riding, bool driver) => hangout && riding && driver;

        /// <summary>The look of a button at a hangout, or null to leave it as the match has it.</summary>
        public static TouchButtonLook? Look(TouchButton button, in TouchPlayerState s)
        {
            if (!s.hangout) return null;
            switch (button)
            {
                case TouchButton.Attack:
                    if (s.riding) return s.driver ? new TouchButtonLook("HORN", "", true, false) : new TouchButtonLook("—", "", false, false);
                    return new TouchButtonLook(s.gun == HangoutGun.Fists ? "SLAP" : HangoutGunRules.Name(s.gun), "", true, false);
                case TouchButton.Jump:
                    return s.riding && s.driver ? new TouchButtonLook("DRIFT", "", true, false) : (TouchButtonLook?)null;
                case TouchButton.Interact:
                    return s.riding ? new TouchButtonLook("GET OUT", "", true, true) : (TouchButtonLook?)null;
                case TouchButton.Gun:
                    return new TouchButtonLook("GUN", HangoutGunRules.Name(s.gun), true, s.gun != HangoutGun.Fists);
                case TouchButton.Gas: return new TouchButtonLook("GAS", "", true, false);
                case TouchButton.Reverse: return new TouchButtonLook("REVERSE", "", true, false);
                case TouchButton.Radio: return new TouchButtonLook("RADIO", CarRadioRules.ButtonDetail(s.radio), s.riding, CarRadioRules.Valid(s.radio));
                default: return null;
            }
        }

        /// <summary>
        /// Trims and extends the context buttons for a hangout: no decoys, pings or reveal (there's no Diddy), the GUN button, and
        /// in a car only the pedals for the driver and the radio for everyone aboard. Anyone who is down keeps just the camera cycle.
        /// </summary>
        public static void FilterContext(List<TouchButton> buttons, bool hangout, bool riding, bool driver)
        {
            if (!hangout) return;
            if (riding)
            {
                buttons.Clear();
                if (driver) { buttons.Add(TouchButton.Gas); buttons.Add(TouchButton.Reverse); }
                buttons.Add(TouchButton.Radio);
                return;
            }
            if (buttons.Contains(TouchButton.Spectate)) return;
            for (int i = buttons.Count - 1; i >= 0; i--)
                if (buttons[i] == TouchButton.Decoy || buttons[i] == TouchButton.Ping || buttons[i] == TouchButton.Reveal) buttons.RemoveAt(i);
            buttons.Insert(0, TouchButton.Gun);
        }

        /// <summary>Whether a core button shows at all while riding: only USE (to get out), and for the driver ATTACK as the horn and JUMP as the handbrake.</summary>
        public static bool CoreButtonShown(TouchButton button, bool hangout, bool riding, bool driver)
        {
            if (!hangout || !riding) return true;
            if (button == TouchButton.Interact) return true;
            return driver && (button == TouchButton.Attack || button == TouchButton.Jump);
        }

        /// <summary>Where ATTACK and JUMP sit: their own spots, or moved clear of the pedals while driving.</summary>
        public static void CoreSpot(TouchButton button, bool driving, out Vector2 centre, out float size)
        {
            if (button == TouchButton.Attack) { centre = driving ? HornSpot : AttackSpot; size = driving ? HornSize : AttackSize; return; }
            centre = driving ? DriftSpot : JumpSpot; size = driving ? DriftSize : JumpSize;
        }

        /// <summary>
        /// A gentle aim assist for touch screens: the friend nearest the crosshair's line, if one is within the half-angle, so
        /// the shot goes to them. Returns the index into <paramref name="chests"/> (chest-height points), or -1.
        /// </summary>
        public static int AssistAim(Vector3 eye, Vector3 aim, IReadOnlyList<Vector3> chests, float halfAngleDegrees, float range)
        {
            if (chests == null || !GameplayPhysics.IsFinite(eye) || !GameplayPhysics.IsFinite(aim)) return -1;
            Vector3 toAim = aim - eye;
            if (toAim.sqrMagnitude < .01f) return -1;
            int best = -1; float bestAngle = halfAngleDegrees;
            for (int i = 0; i < chests.Count; i++)
            {
                Vector3 to = chests[i] - eye;
                float distance = to.magnitude;
                if (distance < .5f || distance > range) continue;
                float angle = Vector3.Angle(toAim, to);
                if (angle < bestAngle) { bestAngle = angle; best = i; }
            }
            return best;
        }
    }
}
