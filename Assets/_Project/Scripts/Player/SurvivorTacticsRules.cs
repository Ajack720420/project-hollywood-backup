using System.Collections.Generic;
using ProjectHollywood.Audio;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;
using UnityEngine;

namespace ProjectHollywood.Player
{
    public enum SurvivorThreat { Calm, Alert, Chased }
    public enum SurvivorPlan { Wander, Objective, Pickup, Flee, Vault, Hide, Hidden, Fight, Down, Rescue, Interfere, Traitor, Cover }

    /// <summary>
    /// The judgement calls behind a survivor bot, kept free of scene state so they can be tested: how loud Diddy is,
    /// how scared to be, whether an escape route runs into him, and when a hiding spot is safe to use.
    /// </summary>
    public static class SurvivorTacticsRules
    {
        // Seen this recently and this close: run. Heard or called out this recently: be careful.
        public const float ChasedMemory = 3f, ChasedRange = 22f, CloseHeardRange = 9f, AlertMemory = 15f, AlertRange = 30f;
        // Getting in or out of a spot rustles (HidingSpotInteractable.TransitionSoundRange); a full spot pings every 30 s.
        public const float SilentHideDistance = HidingSpotInteractable.TransitionSoundRange + 1f;
        public const float MaxHideSeconds = 25f;
        // Out of his sight this long and this far ahead, a guest may gamble on a closet even though he could hear the door.
        public const float GambleAfterLosingSight = 1.5f, GambleHideDistance = 7f;
        // Diddy's shout rattles guests within 9 m that he can see; his swing reaches about 2.4 m.
        public const float ShoutDanger = 9.5f, ReachMargin = 2.6f;

        /// <summary>How far a survivor hears Diddy's footsteps: the same step profile and wall muffling the hunter hears with.</summary>
        public static float HunterAudibleRange(bool sprinting, bool cloaked, bool lineOfSight, float hearing = 1f)
        {
            float range = StealthAudioRules.StepProfile(PlayerRole.Hunter, false, sprinting, cloaked).Range;
            return range * (lineOfSight ? 1f : HunterSearchMemory.OccludedHearing) * Mathf.Max(0f, hearing);
        }

        public static SurvivorThreat Classify(float sinceSeen, float sinceHeard, float distance)
        {
            if (sinceSeen < ChasedMemory && distance < ChasedRange) return SurvivorThreat.Chased;
            if (sinceHeard < 2f && distance < CloseHeardRange) return SurvivorThreat.Chased;
            if (Mathf.Min(sinceSeen, sinceHeard) < AlertMemory && distance < AlertRange) return SurvivorThreat.Alert;
            return SurvivorThreat.Calm;
        }

        /// <summary>
        /// The worst lead a route keeps over a hunter running straight at each point of it: metres of distance left after
        /// he covers what he can while the survivor gets there. Negative means he can be waiting (or swinging) on the route.
        /// Only the first <paramref name="horizon"/> metres count: further on, both will have changed plans.
        /// </summary>
        public static float InterceptMargin(IList<Vector3> corners, Vector3 hunter, float survivorSpeed, float hunterSpeed, float horizon = 24f)
        {
            if (corners == null || corners.Count == 0) return float.NegativeInfinity;
            float margin = float.PositiveInfinity, travelled = 0;
            survivorSpeed = Mathf.Max(.5f, survivorSpeed);
            margin = Mathf.Min(margin, Flat(corners[0], hunter));
            for (int i = 1; i < corners.Count && travelled < horizon; i++)
            {
                float leg = Flat(corners[i - 1], corners[i]);
                for (float along = 1f; along <= leg + .001f && travelled + along <= horizon; along += 1f)
                {
                    Vector3 point = Vector3.Lerp(corners[i - 1], corners[i], along / Mathf.Max(.001f, leg));
                    margin = Mathf.Min(margin, Flat(point, hunter) - hunterSpeed * (travelled + along) / survivorSpeed);
                }
                travelled += leg;
            }
            return margin;
        }

        /// <summary>
        /// A spot is worth getting into when he is unlikely to hear it and is not watching, or as a gamble once he has lost
        /// sight of us and is a few strides behind.
        /// </summary>
        public static bool SafeToHide(float hunterDistance, bool hunterKnown, bool hunterSeesIt, bool carryingReceipt, float lostSightFor = 0f) =>
            !hunterSeesIt && (!carryingReceipt || !hunterKnown || hunterDistance >= ReceiptRules.MuffledRingRange + 2f) &&
            (!hunterKnown || hunterDistance >= SilentHideDistance || (lostSightFor >= GambleAfterLosingSight && hunterDistance >= GambleHideDistance));

        /// <summary>
        /// Leave a spot once things are quiet (or before its 30 s ping gives it away), unless he is right outside:
        /// stepping out next to him is worse than the ping.
        /// </summary>
        public static bool ShouldLeaveHiding(float hiddenFor, float quietFor, float calmWanted, float hunterDistance, bool hunterKnown)
        {
            bool nearby = hunterKnown && hunterDistance < 8f;
            if (hiddenFor >= MaxHideSeconds) return !nearby;
            return quietFor >= calmWanted && (!hunterKnown || hunterDistance >= SilentHideDistance);
        }

        public static float Flat(Vector3 a, Vector3 b) { a.y = b.y = 0; return Vector3.Distance(a, b); }
    }
}
