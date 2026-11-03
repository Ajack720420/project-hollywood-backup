using System.Collections.Generic;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>What a guest's left hand is doing: pouring the fryer oil, steadying the ray gun, holding the burner phone or a gadget, or nothing.</summary>
    public enum LeftHandUse { Free, Gun, Phone, Gadget, Pour }

    /// <summary>The guest skeleton's arm bones, sockets and hips, found once per survivor body.</summary>
    public sealed class SurvivorArms
    {
        public Transform upperR, lowerR, handR, gripR, upperL, lowerL, handL, gripL, pelvis;
        private static readonly Dictionary<GameObject, SurvivorArms> Cache = new Dictionary<GameObject, SurvivorArms>();

        public bool RightArm => upperR && lowerR && handR;
        public bool LeftArm => upperL && lowerL && handL;

        public static SurvivorArms Of(NetworkPlayerCharacter character)
        {
            var root = character ? character.survivorVisualRoot : null;
            if (!root) return null;
            if (Cache.TryGetValue(root, out var arms) && arms.handR) return arms;
            arms = new SurvivorArms();
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                switch (t.name.ToLowerInvariant())
                {
                    case "upperarm_r": arms.upperR = t; break;
                    case "lowerarm_r": arms.lowerR = t; break;
                    case "hand_r": arms.handR = t; break;
                    case "grip_r": arms.gripR = t; break;
                    case "upperarm_l": arms.upperL = t; break;
                    case "lowerarm_l": arms.lowerL = t; break;
                    case "hand_l": arms.handL = t; break;
                    case "grip_l": arms.gripL = t; break;
                    case "pelvis": arms.pelvis = t; break;
                }
            Cache[root] = arms;
            return arms;
        }

        /// <summary>
        /// Where something sits in the left palm and how it faces: along the forearm past the wrist, its top away from the
        /// fingers' direction, its front the way the guest faces. Worked out from the bones, so no socket axes are assumed.
        /// </summary>
        public bool LeftPalm(Transform actor, out Vector3 position, out Quaternion rotation) => Palm(actor, false, out position, out rotation);

        public bool Palm(Transform actor, bool right, out Vector3 position, out Quaternion rotation)
        {
            position = default; rotation = Quaternion.identity;
            Transform lower = right ? lowerR : lowerL, hand = right ? handR : handL;
            if (!lower || !hand) return false;
            Vector3 fingers = hand.position - lower.position;
            if (fingers.sqrMagnitude < 1e-6f) return false;
            fingers.Normalize();
            position = hand.position + fingers * .075f;
            Vector3 up = -fingers, forward = Vector3.ProjectOnPlane(actor.forward, up);
            if (forward.sqrMagnitude < 1e-4f) forward = Vector3.ProjectOnPlane(actor.up, up);
            rotation = Quaternion.LookRotation(forward.normalized, up);
            return true;
        }

        /// <summary>A spot on the belt, moving with the hips: side -1 left, +1 right; back moves it round towards the seat.</summary>
        public Vector3 Belt(Transform actor, float side, float back = 0f) =>
            (pelvis ? pelvis.position : actor.position + Vector3.up * .95f) + actor.rotation * new Vector3(side * .2f, -.04f, .06f - back);
    }

    public static class SurvivorHold
    {
        public static bool Visible(NetworkPlayerCharacter c) =>
            c && c.IsSpawned && c.IsAlive.Value && !c.IsHidden.Value && !c.IsRecoveryProxy.Value && c.Role.Value == PlayerRole.Survivor &&
            c.survivorVisualRoot && c.survivorVisualRoot.activeInHierarchy;

        /// <summary>The freeze ray or time gun is out: both hands on it.</summary>
        public static bool RayGunDrawn(NetworkPlayerCharacter c) =>
            Visible(c) && !c.HandsOccupiedByMechanics && c.EquippedSurvivorWeapon.Value != SurvivorWeapon.Bat &&
            (c.FreezeCharges.Value > 0 || c.TimeCharges.Value > 0);

        /// <summary>Tipping the fryer jug out (the left hand, so a bat or gun stays in the right).</summary>
        public static bool Pouring(NetworkPlayerCharacter c) =>
            Visible(c) && c.ActionBusy && c.ActionState.Value.kind == CharacterAction.Pour;

        /// <summary>A pour takes the left hand for a moment; then the ray gun takes both; then the burner phone comes before a gadget.</summary>
        public static LeftHandUse Left(NetworkPlayerCharacter c)
        {
            if (!Visible(c) || c.HandsOccupiedByMechanics) return LeftHandUse.Free;
            if (Pouring(c)) return LeftHandUse.Pour;
            if (RayGunDrawn(c)) return LeftHandUse.Gun;
            if (c.Photos.Value > 0 || c.PhotoProgress.Value > 0f) return LeftHandUse.Phone;
            return c.HeldGadget.Value != Gadget.None ? LeftHandUse.Gadget : LeftHandUse.Free;
        }
    }
}
