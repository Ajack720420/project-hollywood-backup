using System;
using System.Linq;
using UnityEngine;

namespace SlopCreator.Characters
{
    /// <summary>
    /// The body zones clothing can hide (PLAN section 4). A piece lists the zones it fully covers and those body triangles are not
    /// drawn at all, so skin or underwear can never poke through it. Zones are worked out from the bind pose, written to
    /// Skin_Zones.png by the pipeline (BodyZoneMask) and hidden in the skin shader's vertex stage.
    /// They stop a little short of the places garments open (wrists, ankles, neckline), so sleeves and collars never show a hole.
    /// </summary>
    [Flags]
    public enum BodyZone
    {
        None = 0,
        Neck = 1 << 0,
        Chest = 1 << 1,
        Belly = 1 << 2,
        UpperBack = 1 << 3,
        LowerBack = 1 << 4,
        UpperArms = 1 << 5,
        Forearms = 1 << 6,
        Pelvis = 1 << 7,
        Thighs = 1 << 8,
        Calves = 1 << 9,
        Feet = 1 << 10,
        /// <summary>The hand from 1.2 cm past the wrist joint (gloves). Appended: zone numbers in Skin_Zones.png keep their meaning.</summary>
        Hands = 1 << 11,
        /// <summary>The top of the thigh, from the crotch fold 9 cm down (2026-11-28). Appended. Every piece that hides the pelvis or
        /// the thighs hides it too (<see cref="Parse"/>): every pair of shorts covers it, and a heavy man's thighs rubbing in the sprint
        /// came through the inside of the shorts' legs (Editor/ClothClipScan).</summary>
        UpperThighs = 1 << 12,
        /// <summary>The middle of the thigh, from the upper-thigh band down to 10 cm over the knee joint (2026-11-28). Appended.
        /// Trousers hide it (<see cref="Parse"/>), and the shorts that reach the knee list it in the wardrobe blueprint
        /// (tools/clothing_zones_blueprint.py): a heavy or muscular man's thighs came through the inside of their legs in the run.</summary>
        MidThighs = 1 << 13,
        /// <summary>The shoulder cap and upper deltoid, from 1.2 cm inside the shoulder joint to 55% down the upper arm (2026-12-03).
        /// Appended (index 14 -> R=240 in Skin_Zones.png). Long-sleeve pieces that hide UpperArms hide it too (<see cref="Parse"/>), and
        /// short-sleeve tees/shirts/jerseys list it in tools/clothing_zones_blueprint.py; CharacterOutfit.SafeHides guards shorter cuffs.</summary>
        Shoulders = 1 << 14,
    }

    public sealed class BodyZones
    {
        /// <summary>Depth of the upper-thigh band below the crotch fold (m); make_clothing.py body_zone_of_point must agree.</summary>
        public const float UpperThighDepth = 0.09f;
        /// <summary>Back half of the neckline: past this distance from the neck axis the top of the shoulder is back, not neckline.</summary>
        public const float ShoulderTopR = 0.085f;
        /// <summary>The mid-thigh band stops this far over the knee joint (m); make_clothing / cloth_combos must agree.</summary>
        public const float MidThighKnee = 0.10f;
        /// <summary>Fraction of the upper arm (shoulder to elbow) belonging to Shoulders; make_clothing / cloth_combos must agree.</summary>
        public const float ShoulderArmFraction = 0.55f;

        public static readonly BodyZone[] All = Enum.GetValues(typeof(BodyZone)).Cast<BodyZone>().Where(z => z != BodyZone.None).ToArray();

        readonly Vector3 _neck, _head, _chest, _hips, _upperArm, _lowerArm, _hand, _upperLeg, _lowerLeg, _foot;
        readonly float _midZ, _crotchY;

        public BodyZones(BodyBind b)
        {
            _neck = b.Bone("Neck");
            _head = b.Bone("Head");
            _chest = b.Bone("Chest");
            _hips = b.Bone("Hips");
            _upperArm = b.Bone("RightUpperArm");
            _lowerArm = b.Bone("RightLowerArm");
            _hand = b.Bone("RightHand");
            _upperLeg = b.Bone("RightUpperLeg");
            _lowerLeg = b.Bone("RightLowerLeg");
            _foot = b.Bone("RightFoot");
            float min = float.MaxValue, max = float.MinValue;
            _crotchY = float.MaxValue;
            foreach (var p in b.Vertices)
            {
                if (Mathf.Abs(p.x) < 0.05f && Mathf.Abs(p.y - _chest.y) < 0.03f)
                {
                    min = Mathf.Min(min, p.z);
                    max = Mathf.Max(max, p.z);
                }
                if (Mathf.Abs(p.x) < 0.006f && p.y < _upperLeg.y && p.y > _upperLeg.y - 0.2f) _crotchY = Mathf.Min(_crotchY, p.y);
            }
            _midZ = (min + max) * 0.5f;
        }

        /// <summary>Zone of a point on the skin (body frame, bind pose), None for the head and the open edges (wrist, ankle, neckline).</summary>
        public BodyZone At(Vector3 p)
        {
            float ax = Mathf.Abs(p.x);
            // arms stick out sideways in the bind pose
            if (ax > _upperArm.x - 0.012f && p.y > _upperArm.y - 0.13f)
            {
                if (ax < Mathf.Lerp(_upperArm.x, _lowerArm.x, ShoulderArmFraction)) return BodyZone.Shoulders;
                if (ax < _lowerArm.x) return BodyZone.UpperArms;
                if (ax < _hand.x - 0.02f) return BodyZone.Forearms;
                return ax > _hand.x + 0.012f ? BodyZone.Hands : BodyZone.None;   // the wrist between them stays: a cuff opens there
            }
            // neckline: from the base of the neck down toward the middle of the chest, up over the shoulders
            float neckline = _neck.y - 0.012f - 0.03f * Mathf.Clamp01((p.z - _midZ) / 0.08f) * Mathf.Clamp01(1f - ax / 0.09f);
            // behind and beside the neck, the top of the shoulders (trapezius) more than ShoulderTopR from the neck belongs to the back:
            // every top covers it, and left open it showed through the tee when the running arms raised the shoulders (2026-11-28)
            float fromNeck = new Vector2(p.x, p.z - _neck.z).magnitude;
            bool shoulderTop = fromNeck > ShoulderTopR && p.z < _neck.z + 0.01f && p.y < _neck.y + 0.02f;
            if (p.y > neckline && ax < 0.10f && !shoulderTop)
                return p.y < _head.y - 0.025f && p.y > _neck.y && fromNeck < 0.095f ? BodyZone.Neck : BodyZone.None;
            float waist = _hips.y + 0.055f;
            if (p.y > waist)
            {
                bool front = p.z > _midZ;
                if (p.y > _chest.y - 0.012f) return front ? BodyZone.Chest : BodyZone.UpperBack;
                return front ? BodyZone.Belly : BodyZone.LowerBack;
            }
            float fold = Mathf.Lerp(_crotchY - 0.02f, _upperLeg.y - 0.01f, Mathf.Clamp01((ax - 0.02f) / (_upperLeg.x + 0.05f)));
            if (p.y > fold) return BodyZone.Pelvis;
            if (p.y > fold - UpperThighDepth) return BodyZone.UpperThighs;
            if (p.y > _lowerLeg.y + MidThighKnee) return BodyZone.MidThighs;
            if (p.y > _lowerLeg.y) return BodyZone.Thighs;
            if (p.y > _foot.y + 0.045f) return BodyZone.Calves;
            return p.y < _foot.y + 0.02f ? BodyZone.Feet : BodyZone.None;
        }

        /// <summary>Wardrobe zone name ("Back", "Chest"...) -> zones. "ScalpHair" is not skin (it hides hair meshes).</summary>
        public static BodyZone Parse(string name)
        {
            if (name == "Back") return BodyZone.UpperBack | BodyZone.LowerBack;
            if (name == "UpperArms") return BodyZone.UpperArms | BodyZone.Shoulders;
            if (name == "Pelvis") return BodyZone.Pelvis | BodyZone.UpperThighs;
            if (name == "Thighs") return BodyZone.Thighs | BodyZone.UpperThighs | BodyZone.MidThighs;
            return Enum.TryParse(name, out BodyZone z) ? z : BodyZone.None;
        }

        public static int Index(BodyZone zone) => Array.IndexOf(All, zone);
    }
}
