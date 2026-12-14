using System;
using System.Collections.Generic;
using UnityEngine;

namespace SlopCreator.Characters
{
    /// <summary>Drives offline-baked cloth corrections from the animated limbs. A character
    /// with none of these blendshapes has no pose fitting work to do.</summary>
    [ExecuteAlways, DefaultExecutionOrder(ExecutionOrder), DisallowMultipleComponent]
    public sealed class GarmentPose : MonoBehaviour
    {
        /// <summary>After every pose writer (the Animator and its IK, a game's pose copy at 32000, LipSyncPlayer's head turns at 32050)
        /// and CharacterRig (32060), before HairSway (32100). At 100 (before 2026-12-07) it sampled the limbs before a late pose
        /// copy (Hollywood's CreatorSurvivor): the cloth correctives followed the arms a frame late.</summary>
        public const int ExecutionOrder = 32065;

        /// <summary>The body shapes the heavy / muscle / skinny / hip correctives are weighted with.</summary>
        public static readonly string[] BodyInputs = { "BodyBodybuilderSize", "BodyHeavy", "BodyEmaciated", "BodyBigHips", "BodyAssLarge" };

        /// <summary>The garment shapes this drives from the pose (2026-12-07: CharacterBaker keeps them in baked meshes).</summary>
        public static bool Drives(string name) =>
            name.StartsWith("ClothPose", StringComparison.Ordinal) || name.StartsWith("ClothShade", StringComparison.Ordinal) ||
            name.StartsWith("ClothLayer", StringComparison.Ordinal) || name == LayerTuck.SeatShape || name == LayerTuck.SeatHeavyShape;

        // a baked prefab (CharacterBaker) has its body shapes frozen into the meshes: the values it was baked with
        [SerializeField] List<string> _frozenBodyNames = new List<string>();
        [SerializeField] List<float> _frozenBodyValues = new List<float>();

        /// <summary>Keep the body values the correctives are weighted with: CharacterBaker freezes the body shapes into the meshes, so
        /// the baked character no longer has them to read.</summary>
        public void FreezeBody(CharacterBlendshapes shapes)
        {
            _frozenBodyNames.Clear();
            _frozenBodyValues.Clear();
            if (shapes == null) return;
            foreach (var n in BodyInputs)
            {
                _frozenBodyNames.Add(n);
                _frozenBodyValues.Add(shapes.Get(n));
            }
        }

        float Body(string name)
        {
            int i = _frozenBodyNames.IndexOf(name);
            return i >= 0 && i < _frozenBodyValues.Count ? _frozenBodyValues[i] : _shapes.Get(name);
        }

        static readonly string[] ArmForward = { "ClothPoseArmLForward", "ClothPoseArmRForward" };
        static readonly string[] ArmForwardMid = { "ClothPoseArmLForwardMid", "ClothPoseArmRForwardMid" };
        static readonly string[] ArmBack = { "ClothPoseArmLBack", "ClothPoseArmRBack" };
        static readonly string[] ArmBackMid = { "ClothPoseArmLBackMid", "ClothPoseArmRBackMid" };
        static readonly string[] ArmForwardMuscle = { "ClothPoseArmLForwardMuscle", "ClothPoseArmRForwardMuscle" };
        static readonly string[] ArmBackMuscle = { "ClothPoseArmLBackMuscle", "ClothPoseArmRBackMuscle" };
        // 2026-12-04: the muscular body's own mid swings, arms down, seat and crouch (garment_fit MUSCLE_POSE_KEYS; optional)
        static readonly string[] ArmForwardMidMuscle = { "ClothPoseArmLForwardMidMuscle", "ClothPoseArmRForwardMidMuscle" };
        static readonly string[] ArmBackMidMuscle = { "ClothPoseArmLBackMidMuscle", "ClothPoseArmRBackMidMuscle" };
        static readonly string[] ArmDroppedMuscle = { "ClothPoseArmLDroppedMuscle", "ClothPoseArmRDroppedMuscle" };
        static readonly string[] ArmForwardHeavy = { "ClothPoseArmLForwardHeavy", "ClothPoseArmRForwardHeavy" };
        static readonly string[] ArmForwardMidHeavy = { "ClothPoseArmLForwardMidHeavy", "ClothPoseArmRForwardMidHeavy" };
        static readonly string[] ArmBackHeavy = { "ClothPoseArmLBackHeavy", "ClothPoseArmRBackHeavy" };
        static readonly string[] ArmBackMidHeavy = { "ClothPoseArmLBackMidHeavy", "ClothPoseArmRBackMidHeavy" };
        static readonly string[] ArmDropped = { "ClothPoseArmLDropped", "ClothPoseArmRDropped" };
        static readonly string[] ArmDroppedHeavy = { "ClothPoseArmLDroppedHeavy", "ClothPoseArmRDroppedHeavy" };
        static readonly string[] ArmRaised = { "ClothPoseArmLRaised", "ClothPoseArmRRaised" };
        /// <summary>2026-12-07: normal-only shapes that light the underarm of the skin-cut jackets while the arm is down
        /// (Editor/ClothArmShade makes them at import).</summary>
        public static readonly string[] ArmShade = { "ClothShadeArmL", "ClothShadeArmR" };
        static readonly string[] LegForward = { "ClothPoseLegLForward", "ClothPoseLegRForward" };
        static readonly string[] LegBack = { "ClothPoseLegLBack", "ClothPoseLegRBack" };
        static readonly string[] LegMuscle = { "ClothPoseLegLMuscle", "ClothPoseLegRMuscle" };
        static readonly string[] LayerStride = { "ClothLayerStrideL", "ClothLayerStrideR" };
        const string Seat = "ClothPoseSeat";
        public const string Crouch = "ClothPoseCrouch";
        public const string CrouchHeavy = "ClothPoseCrouchHeavy";
        public const string SeatMuscle = "ClothPoseSeatMuscle";
        public const string CrouchMuscle = "ClothPoseCrouchMuscle";
        public const string LayerWaist = "ClothLayerWaist";
        public const string LayerWaistHeavy = "ClothLayerWaistHeavy";
        public const string LayerWaistWide = "ClothLayerWaistWide";
        public const string LayerWaistHeavyWide = "ClothLayerWaistHeavyWide";
        // very skinny: the tee's hem pulls in further than the shorts' waistband (garment_fit.py LAYER_SKINNY)
        public const string LayerWaistSkinny = "ClothLayerWaistSkinny";
        public const string LayerWaistSkinnyWide = "ClothLayerWaistSkinnyWide";
        public const string LayerSeat = "ClothLayerSeat";
        public const string LayerSeatHeavy = "ClothLayerSeatHeavy";
        public const string LayerCrouch = "ClothLayerCrouch";
        public const string LayerCrouchHeavy = "ClothLayerCrouchHeavy";
        public const string LayerBend = "ClothLayerBend";
        public const string LayerBendHeavy = "ClothLayerBendHeavy";
        public const string SeatSupport = "ClothPoseSeatSupport";
        public const string SeatSupportHeavy = "ClothPoseSeatSupportHeavy";
        public const string SeatCurve = "ClothPoseSeatCurve";
        public const string LayerSeatCurve = "ClothLayerSeatCurve";

        struct Limb
        {
            public Transform start, end;
            public Vector3 Direction => start != null && end != null
                ? (end.position - start.position).normalized : Vector3.zero;
        }

        struct Frame
        {
            public Transform bone;
            public Vector3 localForward, localDown;

            public static Frame Bind(SkinnedMeshRenderer body, BodyBind bind, Transform reference)
            {
                int i = Array.IndexOf(body.bones, reference);
                if (i < 0) return default;
                var bodyToBone = body.sharedMesh.bindposes[i] * bind.meshToBody.inverse;
                return new Frame {
                    bone = reference,
                    localForward = bodyToBone.MultiplyVector(Vector3.forward).normalized,
                    localDown = bodyToBone.MultiplyVector(Vector3.down).normalized,
                };
            }

            public float Pitch(Limb limb)
            {
                var dir = limb.Direction;
                float forward = Vector3.Dot(dir, bone.TransformDirection(localForward));
                float down = Vector3.Dot(dir, bone.TransformDirection(localDown));
                // At a lateral T-pose the sagittal projection has no direction.
                if (forward * forward + down * down < .08f) return 0f;
                return Mathf.Atan2(forward, down) * Mathf.Rad2Deg;
            }

            public float Drop(Limb limb)
            {
                var direction = limb.Direction;
                float forward = Vector3.Dot(direction, bone.TransformDirection(localForward));
                float down = Vector3.Dot(direction, bone.TransformDirection(localDown));
                return down > 0f
                    ? Mathf.Asin(Mathf.Clamp01(Mathf.Sqrt(forward * forward + down * down))) * Mathf.Rad2Deg
                    : 0f;
            }

            public float Elevation(Limb limb) => -Vector3.Dot(limb.Direction, bone.TransformDirection(localDown));
        }

        readonly Limb[] _arms = new Limb[2], _legs = new Limb[2], _shins = new Limb[2];
        CharacterBlendshapes _shapes;
        Frame _chest, _hips;
        bool _top, _bottom, _layer, _supportsSeat, _crouch, _dropped, _raised, _shade;
        float _seatContact;
        [SerializeField] bool _wearingLayerPair;
        [SerializeField] bool _wideBottom;
        [SerializeField] bool _underOuterwear;

        /// <summary>Mute a layered top's ClothPoseArm* correctives under outerwear (the pre-LayerTrim workaround; off).</summary>
        public static bool MuteTopArmsUnderOuterwear = false;

        void OnEnable() => Refresh(_wearingLayerPair, _wideBottom, _underOuterwear);

        public void Refresh(bool wearingLayerPair, bool wideBottom = false, bool underOuterwear = false)
        {
            if (!TryGetComponent(out _shapes)) return;
            _wearingLayerPair = wearingLayerPair;
            _wideBottom = wideBottom;
            _underOuterwear = underOuterwear;
            _shade = _shapes.Has(ArmShade[0]);
            _top = _shapes.Has(ArmForward[0]) || _shade;
            _bottom = _shapes.Has(LegForward[0]) || _shapes.Has(LayerTuck.SeatShape);
            _layer = _shapes.Has(LayerWaist);
            _supportsSeat = _shapes.Has(SeatSupport);
            _crouch = _shapes.Has(Crouch);
            _dropped = _shapes.Has(ArmDropped[0]);
            _raised = _shapes.Has(ArmRaised[0]);
            if ((_top || _bottom) && _hips.bone == null) BindSkeleton();
            SamplePose();
        }

        void BindSkeleton()
        {
            if (!TryGetComponent<Animator>(out var anim) || anim.avatar == null || !anim.avatar.isHuman) return;
            var skin = BodyBind.BodyRenderer(gameObject);
            if (skin == null) return;
            var bind = BodyBind.Of(skin);
            _chest = Frame.Bind(skin, bind, anim.GetBoneTransform(HumanBodyBones.UpperChest));
            if (_chest.bone == null) _chest = Frame.Bind(skin, bind, anim.GetBoneTransform(HumanBodyBones.Chest));
            _hips = Frame.Bind(skin, bind, anim.GetBoneTransform(HumanBodyBones.Hips));

            Limb Link(HumanBodyBones start, HumanBodyBones end) =>
                new Limb { start = anim.GetBoneTransform(start), end = anim.GetBoneTransform(end) };

            _arms[0] = Link(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm);
            _arms[1] = Link(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm);
            _legs[0] = Link(HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg);
            _legs[1] = Link(HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg);
            _shins[0] = Link(HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot);
            _shins[1] = Link(HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot);
        }

        void LateUpdate() => SamplePose();

        /// <summary>Seat interaction weight. Raise it as the pelvis lands and release it as it leaves the support.</summary>
        public void SetSeatSupport(float contact)
        {
            _seatContact = Mathf.Clamp01(contact);
            SamplePose();
        }

        /// <summary>Also called by the preview camera after applying a pose in edit mode.</summary>
        public void SamplePose()
        {
            // a bottom tucked under a top may come with only the seated tuck (no leg correctives): it is attached after Refresh ran
            if (!_bottom && _shapes != null && _shapes.Has(LayerTuck.SeatShape))
            {
                _bottom = true;
                if (_hips.bone == null) BindSkeleton();
            }
            if (!_top && !_bottom) return;
            float muscle = Mathf.Clamp01(Body("BodyBodybuilderSize"));
            float armHeavy = Mathf.Clamp01(Body("BodyHeavy"));
            if (_top && _chest.bone != null)
                for (int i = 0; i < 2; i++)
                {
                    var pitch = _chest.Pitch(_arms[i]);
                    float drop = _chest.Drop(_arms[i]);
                    var angles = ArmAngles;
                    if (i == 0) { angles.x = pitch; angles.y = drop; } else { angles.z = pitch; angles.w = drop; }
                    ArmAngles = angles;
                    // the underarm shading: in as the arm drops, out when it reaches far forward or back
                    if (_shade) Set(ArmShade[i], Ease(35f, 55f, drop) * Ease(70f, 50f, Mathf.Abs(pitch)));
                    float reach = Ease(32f, 50f, pitch), retreat = Ease(-15f, -30f, pitch);
                    float raised = _raised ? Ease(.06f, .49f, _chest.Elevation(_arms[i])) : 0f;
                    float swing = 1f - raised;
                    if (_raised) Set(ArmRaised[i], raised);
                    float fwdMid = swing * (1f - reach) * Ease(10f, 32f, pitch);
                    float backMid = swing * (1f - retreat) * Ease(-5f, -15f, pitch);
                    Set(ArmForward[i], swing * reach);
                    Set(ArmForwardMid[i], fwdMid);
                    Set(ArmBack[i], swing * retreat);
                    Set(ArmBackMid[i], backMid);
                    Set(ArmForwardMuscle[i], swing * reach * muscle);
                    Set(ArmBackMuscle[i], swing * retreat * muscle);
                    Set(ArmForwardMidMuscle[i], fwdMid * muscle);
                    Set(ArmBackMidMuscle[i], backMid * muscle);
                    Set(ArmForwardHeavy[i], swing * reach * armHeavy);
                    Set(ArmForwardMidHeavy[i], fwdMid * armHeavy);
                    Set(ArmBackHeavy[i], swing * retreat * armHeavy);
                    Set(ArmBackMidHeavy[i], backMid * armHeavy);
                    if (_dropped)
                    {
                        float dropW = Ease(72f, 81f, drop) * (1f - .43f * Mathf.Max(reach, retreat));
                        Set(ArmDropped[i], dropW);
                        Set(ArmDroppedHeavy[i], dropW * armHeavy);
                        Set(ArmDroppedMuscle[i], dropW * muscle);
                    }
                }
            if (_bottom && _hips.bone != null)
            {
                float left = _hips.Pitch(_legs[0]), right = _hips.Pitch(_legs[1]);
                float bent = Ease(48f, 80f, Mathf.Min(left, right));
                float crouching = 0f;
                if (_crouch && bent > .001f)
                {
                    float leftBend = Mathf.DeltaAngle(_hips.Pitch(_shins[0]), left);
                    float rightBend = Mathf.DeltaAngle(_hips.Pitch(_shins[1]), right);
                    crouching = bent * (1f - _seatContact) * Ease(105f, 124f, Mathf.Min(leftBend, rightBend));
                }
                float seated = bent - crouching;
                float heavy = Mathf.Clamp01(Body("BodyHeavy"));
                float skinny = Mathf.Clamp01(Body("BodyEmaciated"));
                Set(Seat, seated);
                Set("ClothPoseSeatHeavy", seated * heavy);
                Set(SeatMuscle, seated * muscle);
                // When a Top is worn under Outerwear, LayerTuck already tucks the bottom inside the Top (with UnderOuterwear).
                // Firing ClothLayerWaist/ClothLayerStride (30-65 mm outward hem push) on the inner Top while Outerwear has no
                // ClothLayer* shapes blasts the shirt's bottom hem straight out through the jacket front on every stride!
                bool useLayer = _wearingLayerPair && !_underOuterwear;
                // the bottom's seated tuck under the top (LayerTuck); a drafted pair that has its own seated layer correctives
                // (ClothLayerSeat*) keeps only those: both together put the court shorts' waistband out along the jersey's hem
                float seatTuck = _layer && useLayer && _shapes.Has(LayerSeat) ? 0f : seated;
                Set(LayerTuck.SeatShape, seatTuck);
                Set(LayerTuck.SeatHeavyShape, seatTuck * heavy);
                float hipCurve = seated * _seatContact *
                    Mathf.Clamp01((Body("BodyBigHips") + Body("BodyAssLarge")) / 1.1f);
                if (_crouch)
                {
                    Set(Crouch, crouching);
                    Set(CrouchHeavy, crouching * heavy);
                    Set(CrouchMuscle, crouching * muscle);
                }
                if (_supportsSeat)
                {
                    float pressure = seated * _seatContact;
                    Set(SeatSupport, pressure);
                    Set(SeatSupportHeavy, pressure * heavy);
                    Set(SeatCurve, hipCurve);
                }
                if (_layer)
                {
                    float paired = useLayer ? 1f : 0f;
                    Set(LayerWaist, paired * (1f - bent));
                    Set(LayerWaistHeavy, paired * (1f - bent) * heavy);
                    Set(LayerWaistSkinny, paired * (1f - bent) * skinny);
                    Set(LayerSeat, paired * seated);
                    Set(LayerSeatHeavy, paired * seated * heavy);
                    Set(LayerSeatCurve, hipCurve * paired);
                    if (_crouch)
                    {
                        // Both thighs load the front hem partway through the bend.
                        // Release this correction before the full seat or crouch.
                        float pitch = Mathf.Min(left, right);
                        float midBend = paired * Ease(49f,62f,pitch) * Ease(80f,71f,pitch);
                        Set(LayerBend, midBend);
                        Set(LayerBendHeavy, midBend * heavy);
                        Set(LayerCrouch, paired * crouching);
                        Set(LayerCrouchHeavy, paired * crouching * heavy);
                        Set(LayerStride[0], paired * (1f - bent) * Ease(8f, 55f, left));
                        Set(LayerStride[1], paired * (1f - bent) * Ease(8f, 55f, right));
                        float wide = _wideBottom ? paired * (1f - bent) : 0f;
                        Set(LayerWaistWide, wide);
                        Set(LayerWaistHeavyWide, wide * heavy);
                        Set(LayerWaistSkinnyWide, wide * skinny);
                    }
                }
                for (int i = 0; i < 2; i++)
                {
                    float pitch = i == 0 ? left : right;
                    float forward = (1f - bent) * Ease(6f, 55f, pitch);
                    Set(LegForward[i], forward);
                    Set(LegMuscle[i], forward * muscle);
                    Set(LegBack[i], (1f - bent) * Ease(-5f, -25f, pitch));
                }
            }
            // Off since LayerTrim (2026-11-29): the covered sleeves and sides are not drawn any more, and muting the tee's arm
            // correctives let its armpit cloth fold out through the front of an open jacket (the duck jacket, every sprint step).
            if (MuteTopArmsUnderOuterwear && _underOuterwear && TryGetComponent<CharacterParts>(out var parts))
            {
                // When a Top is tucked under full-sleeve Outerwear (UnderOuterwear=100), mute the Top's own
                // untucked ClothPoseArm* expansion so arm swings never puff the hidden tee sleeve through the jacket!
                foreach (var smr in parts.Get(CharacterOutfit.PartSlot(ClothingSlot.Top)))
                {
                    if (smr == null || smr.sharedMesh == null) continue;
                    var mesh = smr.sharedMesh;
                    for (int s = 0; s < mesh.blendShapeCount; s++)
                    {
                        string sn = CharacterBlendshapes.CleanName(mesh.GetBlendShapeName(s));
                        if (sn.StartsWith("ClothPoseArm", StringComparison.Ordinal))
                            smr.SetBlendShapeWeight(s, 0f);
                    }
                }
            }
        }

        /// <summary>QA (ClothClipScan "logPose"): the arms' last sampled pitch and drop in the chest frame, degrees (x, y left; z, w right).</summary>
        public Vector4 ArmAngles { get; private set; }

        /// <summary>QA only (ClothClipScan case "mute", 2026-12-04): correctives held at 0, exact names or a prefix ending in '*'.</summary>
        public static string[] Muted;

        static bool IsMuted(string name)
        {
            foreach (var m in Muted)
                if (!string.IsNullOrEmpty(m) && (m.EndsWith("*") ? name.StartsWith(m.Substring(0, m.Length - 1), StringComparison.Ordinal) : name == m))
                    return true;
            return false;
        }

        void Set(string name, float value)
        {
            if (Muted != null && Muted.Length > 0 && IsMuted(name)) value = 0f;
            if (Mathf.Abs(_shapes.Get(name) - value) > 0.001f) _shapes.Set(name, value);
        }

        static float Ease(float from, float to, float value)
        {
            float t = Mathf.Clamp01((value - from) / (to - from));
            return t * t * (3f - 2f * t);
        }
    }
}
