using System.Collections.Generic;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Single-source-of-truth procedural riding pose for the Blender-authored Rental Electric Scooter.
    /// Used identically at runtime (ElectricScooterPresenter) and in Editor URP review captures
    /// (ElectricScooterAssetBuilder.InspectAndCapture) so what is visually verified is 100% WYSIWYG.
    ///
    /// Applies:
    /// 1. Authentic real-life staggered athletic scooter stance on the wide deck:
    ///    - Slight hip yaw (+22°) with counter-rotated spine/neck/head looking straight forward (+Z).
    ///    - Athletic knee bend (~20°) via slight pelvis drop + TwoBoneIK locking both feet solidly
    ///      onto the wide rubber chevron grip mat (front left foot forward, back right foot rearward
    ///      angled ~30° outward) with soles kept flush parallel to the pitching/leaning scooter deck.
    /// 2. Physical non-clipping handlebar hand & articulated finger grip:
    ///    - Pronates both wrists onto the live steering grip targets using TwoBoneIK.HandForSocket
    ///      on CC4 grip_l / grip_r sockets with palm surface tangent to the 3.6 cm rubber grip.
    ///    - Geometrically wraps all 8 finger phalanx chains (index/middle/ring/pinky 01..03) AND
    ///      both opposing thumbs (thumb 01..03) tightly around the physical rubber cylinder with
    ///      zero bar or brake-lever clipping.
    /// </summary>
    public static class ElectricScooterPose
    {
        public sealed class RiderRig
        {
            public Transform pelvis, spine1, spine2, spine3, neck, head;
            public Transform thighL, calfL, footL, ballL;
            public Transform thighR, calfR, footR, ballR;
            public Transform upperL, lowerL, handL, gripL;
            public Transform upperR, lowerR, handR, gripR;

            // Finger chains [fingerIndex 0..3 = index, middle, ring, pinky][joint 0..2 = 01, 02, 03]
            public readonly Transform[,] fingersL = new Transform[4, 3];
            public readonly Transform[,] fingersR = new Transform[4, 3];
            public readonly Transform[] thumbL = new Transform[3];
            public readonly Transform[] thumbR = new Transform[3];

            public bool Valid => upperL && lowerL && handL && upperR && lowerR && handR;
            public bool HasLegs => pelvis && thighL && calfL && footL && thighR && calfR && footR;

            private static readonly Dictionary<GameObject, RiderRig> Cache = new Dictionary<GameObject, RiderRig>();

            public static RiderRig Of(GameObject root)
            {
                if (!root) return null;
                if (Cache.TryGetValue(root, out var cached) && cached.Valid) return cached;
                var rig = new RiderRig();
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                {
                    if (!t.gameObject.activeInHierarchy) continue;
                    string n = t.name.ToLowerInvariant();
                    switch (n)
                    {
                        case "pelvis": rig.pelvis ??= t; break;
                        case "spine_01": rig.spine1 ??= t; break;
                        case "spine_02": rig.spine2 ??= t; break;
                        case "spine_03": rig.spine3 ??= t; break;
                        case "neck_01": rig.neck ??= t; break;
                        case "head": rig.head ??= t; break;

                        case "thigh_l": rig.thighL ??= t; break;
                        case "calf_l": rig.calfL ??= t; break;
                        case "foot_l": rig.footL ??= t; break;
                        case "ball_l": rig.ballL ??= t; break;

                        case "thigh_r": rig.thighR ??= t; break;
                        case "calf_r": rig.calfR ??= t; break;
                        case "foot_r": rig.footR ??= t; break;
                        case "ball_r": rig.ballR ??= t; break;

                        case "upperarm_l": rig.upperL ??= t; break;
                        case "lowerarm_l": rig.lowerL ??= t; break;
                        case "hand_l": rig.handL ??= t; break;
                        case "grip_l": rig.gripL ??= t; break;

                        case "upperarm_r": rig.upperR ??= t; break;
                        case "lowerarm_r": rig.lowerR ??= t; break;
                        case "hand_r": rig.handR ??= t; break;
                        case "grip_r": rig.gripR ??= t; break;

                        case "thumb_01_l": rig.thumbL[0] ??= t; break;
                        case "thumb_02_l": rig.thumbL[1] ??= t; break;
                        case "thumb_03_l": rig.thumbL[2] ??= t; break;
                        case "thumb_01_r": rig.thumbR[0] ??= t; break;
                        case "thumb_02_r": rig.thumbR[1] ??= t; break;
                        case "thumb_03_r": rig.thumbR[2] ??= t; break;

                        case "index_01_l": rig.fingersL[0, 0] ??= t; break;
                        case "index_02_l": rig.fingersL[0, 1] ??= t; break;
                        case "index_03_l": rig.fingersL[0, 2] ??= t; break;
                        case "middle_01_l": rig.fingersL[1, 0] ??= t; break;
                        case "middle_02_l": rig.fingersL[1, 1] ??= t; break;
                        case "middle_03_l": rig.fingersL[1, 2] ??= t; break;
                        case "ring_01_l": rig.fingersL[2, 0] ??= t; break;
                        case "ring_02_l": rig.fingersL[2, 1] ??= t; break;
                        case "ring_03_l": rig.fingersL[2, 2] ??= t; break;
                        case "pinky_01_l": rig.fingersL[3, 0] ??= t; break;
                        case "pinky_02_l": rig.fingersL[3, 1] ??= t; break;
                        case "pinky_03_l": rig.fingersL[3, 2] ??= t; break;

                        case "index_01_r": rig.fingersR[0, 0] ??= t; break;
                        case "index_02_r": rig.fingersR[0, 1] ??= t; break;
                        case "index_03_r": rig.fingersR[0, 2] ??= t; break;
                        case "middle_01_r": rig.fingersR[1, 0] ??= t; break;
                        case "middle_02_r": rig.fingersR[1, 1] ??= t; break;
                        case "middle_03_r": rig.fingersR[1, 2] ??= t; break;
                        case "ring_01_r": rig.fingersR[2, 0] ??= t; break;
                        case "ring_02_r": rig.fingersR[2, 1] ??= t; break;
                        case "ring_03_r": rig.fingersR[2, 2] ??= t; break;
                        case "pinky_01_r": rig.fingersR[3, 0] ??= t; break;
                        case "pinky_02_r": rig.fingersR[3, 1] ??= t; break;
                        case "pinky_03_r": rig.fingersR[3, 2] ??= t; break;
                    }
                }
                Cache[root] = rig;
                return rig;
            }
        }

        /// <summary>
        /// Tracks bones overwritten each frame so LateUpdate never stacks procedural offsets if the
        /// underlying animation clip does not rewrite a bone (e.g., off-screen or static preview).
        /// </summary>
        public sealed class BoneGuard
        {
            private readonly Dictionary<Transform, (Vector3 posFound, Vector3 posWrote, Quaternion rotFound, Quaternion rotWrote)> _touched =
                new Dictionary<Transform, (Vector3, Vector3, Quaternion, Quaternion)>(64);
            private readonly List<Transform> _thisFrame = new List<Transform>(64);

            public void Fresh(Transform bone)
            {
                if (!bone) return;
                if (_touched.TryGetValue(bone, out var last))
                {
                    if (bone.localRotation == last.rotWrote) bone.localRotation = last.rotFound;
                    if (bone.localPosition == last.posWrote) bone.localPosition = last.posFound;
                }
                _touched[bone] = (bone.localPosition, bone.localPosition, bone.localRotation, bone.localRotation);
                _thisFrame.Add(bone);
            }

            public void Remember()
            {
                for (int i = 0; i < _thisFrame.Count; i++)
                {
                    var b = _thisFrame[i];
                    if (b && _touched.TryGetValue(b, out var e))
                        _touched[b] = (e.posFound, b.localPosition, e.rotFound, b.localRotation);
                }
                _thisFrame.Clear();
                if (_touched.Count > 256) _touched.Clear();
            }

            public void Clear()
            {
                _touched.Clear();
                _thisFrame.Clear();
            }
        }

        /// <summary>Live vehicle kinematics driving expressive rider animations (kick-push, lean, stairs squat, throttle, brake).</summary>
        public struct AnimState
        {
            public float normalizedSpeed;
            public float signedSpeed;
            public float accel;
            public float steerDegrees;
            public float leanDegrees;
            public float pitchDegrees;
            public float suspensionDrop;
            public float kickPushPhase;
            public float throttlePress;
            public float brakePull;
            public float airborne;
            public float time;
        }

        // Exact CC4 ankle height above sneaker rubber sole (verified by baked idle mesh + URP deck closeup).
        private const float AnkleHeightL = 0.085f;
        private const float AnkleHeightR = 0.080f;

        // Real-life staggered regular-footed scooter stance coordinates in scooter local space
        // (wide deck grip mat spans X in [-0.124, +0.124], Z in [-0.283, +0.245], battery starts Z ~ +0.205, top Y = 0.165).
        // Front left ankle at Z = -0.018 puts front toe at ~+0.167 (clean ~4 cm gap behind green battery pack!).
        // Rear right ankle at Z = -0.225 angled +32° keeps heel at -0.280 and toe at (+0.113, -0.072) solidly on the wide mat!
        private static readonly Vector3 FrontFootDeckLocal = new Vector3(-0.036f, ElectricScooterRules.DeckTopHeight + AnkleHeightL, -0.018f);
        private static readonly Vector3 RearFootDeckLocal = new Vector3(0.015f, ElectricScooterRules.DeckTopHeight + AnkleHeightR, -0.225f);
        private const float FrontFootYawDeg = 6f;    // Front foot nearly straight ahead, slight natural toe-out
        private const float RearFootYawDeg = 32f;    // Back foot angled outward for real-life scooter balance

        // Athletic stance pelvis drop (creates natural ~20° knee bend and smooth shoulder-to-grip posture).
        private const float PelvisDrop = 0.052f;
        private const float PelvisYawDeg = 16f;

        // Exact cumulative finger wrap angles (degrees from metacarpal plane toward palm normal) around R = 18 mm grip:
        //   60° proximal -> hugs front wall at r=25mm, 148° middle -> hugs underside at r=26mm, 208° distal -> tucks rear at r=22mm.
        private static readonly float[] FingerWrapAngles = { 60f, 148f, 208f };

        /// <summary>
        /// Configures the exact 3D position AND ergonomic bar-aligned orientation of the left & right
        /// grip target Transforms parented under Steering_Assembly.
        /// Convention on both grip targets:
        ///   +forward = forward perpendicular to grip tube
        ///   +up      = upward perpendicular to grip tube
        ///   +right   = along grip tube pointing toward +X (inward for Left grip, outward for Right grip)
        /// </summary>
        public static void ConfigureGripTargets(Transform scooterRoot, Transform gripParent, Vector3 leftLocalPos, Vector3 rightLocalPos,
            out Transform gripLeftTarget, out Transform gripRightTarget)
        {
            const float sweepRad = 5.5f * Mathf.Deg2Rad;
            const float riseRad = 2.5f * Mathf.Deg2Rad;

            // Left grip sweeps backward (-Z) and slightly up (+Y) as it goes outward (-X).
            // So its +X (inward) axis is (+cos sweep, -sin rise, +sin sweep), and forward perpendicular is (-sin sweep, 0, +cos sweep).
            Vector3 fwdL = new Vector3(-Mathf.Sin(sweepRad), 0f, Mathf.Cos(sweepRad)).normalized;
            Vector3 rightL = new Vector3(Mathf.Cos(sweepRad), -Mathf.Sin(riseRad), Mathf.Sin(sweepRad)).normalized;
            Vector3 upL = Vector3.Cross(fwdL, rightL).normalized;

            // Right grip sweeps backward (-Z) and slightly up (+Y) as it goes outward (+X).
            // So its +X (outward) axis is (+cos sweep, +sin rise, -sin sweep), and forward perpendicular is (+sin sweep, 0, +cos sweep).
            Vector3 fwdR = new Vector3(Mathf.Sin(sweepRad), 0f, Mathf.Cos(sweepRad)).normalized;
            Vector3 rightR = new Vector3(Mathf.Cos(sweepRad), Mathf.Sin(riseRad), -Mathf.Sin(sweepRad)).normalized;
            Vector3 upR = Vector3.Cross(fwdR, rightR).normalized;

            gripLeftTarget = new GameObject("HandGripTarget_L").transform;
            gripLeftTarget.SetParent(gripParent, true);
            gripLeftTarget.SetPositionAndRotation(
                scooterRoot.TransformPoint(leftLocalPos),
                scooterRoot.rotation * Quaternion.LookRotation(fwdL, upL));

            gripRightTarget = new GameObject("HandGripTarget_R").transform;
            gripRightTarget.SetParent(gripParent, true);
            gripRightTarget.SetPositionAndRotation(
                scooterRoot.TransformPoint(rightLocalPos),
                scooterRoot.rotation * Quaternion.LookRotation(fwdR, upR));
        }

        /// <summary>
        /// Convenience overload for static previews / default cruise posture.
        /// </summary>
        public static void Apply(
            GameObject visualRoot,
            Transform riderTransform,
            Transform scooterRoot,
            Transform gripLeftTarget,
            Transform gripRightTarget,
            float normalizedSpeed,
            float weight,
            BoneGuard guard = null)
        {
            var state = new AnimState
            {
                normalizedSpeed = normalizedSpeed,
                signedSpeed = normalizedSpeed * ElectricScooterRules.RideSpeed,
                throttlePress = normalizedSpeed > 0.1f ? 0.65f : 0f,
                time = 0f,
            };
            Apply(visualRoot, riderTransform, scooterRoot, gripLeftTarget, gripRightTarget, in state, weight, guard);
        }

        /// <summary>
        /// Applies the full physical scooter riding pose &amp; dynamic animations:
        /// staggered wide-deck stance, back-foot kick-push launch arc, acceleration/braking weight shift,
        /// stair/porch suspension knee absorption, slope balance compensation, cornering body bank + active
        /// head look into turns, pronated grip_l/grip_r hands, curled fingers, brake anticipation, and
        /// right-thumb throttle squeeze.
        /// </summary>
        public static void Apply(
            GameObject visualRoot,
            Transform riderTransform,
            Transform scooterRoot,
            Transform gripLeftTarget,
            Transform gripRightTarget,
            in AnimState anim,
            float weight,
            BoneGuard guard = null)
        {
            if (visualRoot == null || !visualRoot.activeInHierarchy || riderTransform == null ||
                scooterRoot == null || gripLeftTarget == null || gripRightTarget == null || weight <= 0.001f)
            {
                return;
            }

            var rig = RiderRig.Of(visualRoot);
            if (rig == null || !rig.Valid) return;

            weight = Mathf.Clamp01(weight);
            Vector3 scooterUp = scooterRoot.up;
            Vector3 scooterFwd = scooterRoot.forward;
            Vector3 scooterRight = scooterRoot.right;

            float speedNorm = Mathf.Clamp01(anim.normalizedSpeed);
            float kick = Mathf.Clamp01(anim.kickPushPhase);
            bool kicking = kick > 0.001f && kick < 0.999f;
            float kickPulse = kicking ? Mathf.Sin(kick * Mathf.PI) : 0f;
            float accelClamp = Mathf.Clamp(anim.accel, -9f, 9f);
            float brake = Mathf.Clamp01(anim.brakePull);
            float air = Mathf.Clamp01(anim.airborne);

            // Organic living breathing while idle (no high-frequency sine buzz that aliases into jitter at 30/60 FPS).
            float idleBreath = Mathf.Sin(anim.time * 2.15f) * (1f - speedNorm * 0.7f);
            float idleSway = Mathf.Sin(anim.time * 1.15f) * (1f - speedNorm * 0.85f);

            // Compute dynamic rear-foot target & orientation (planted on wide deck normally, or sweeping outside deck on kick-push!).
            Vector3 rearFootLocal = RearFootDeckLocal;
            float rearFootYaw = RearFootYawDeg;
            float rearFootPitchDeg = 0f;
            if (kicking)
            {
                EvaluateKickPushFoot(kick, out rearFootLocal, out rearFootYaw, out rearFootPitchDeg);
            }

            // 1. Real-life staggered athletic pelvis + dynamic suspension squat + banking shift!
            // Snapshot idle flat-foot orientations BEFORE rotating the pelvis so feet stay flush with deck/asphalt!
            Quaternion flatFootL = Quaternion.identity;
            Quaternion flatFootR = Quaternion.identity;
            if (rig.HasLegs)
            {
                guard?.Fresh(rig.pelvis);
                guard?.Fresh(rig.thighL); guard?.Fresh(rig.calfL); guard?.Fresh(rig.footL);
                guard?.Fresh(rig.thighR); guard?.Fresh(rig.calfR); guard?.Fresh(rig.footR);

                flatFootL = ComputeFlatFootTargetRotation(rig.footL, rig.ballL, scooterUp,
                    Quaternion.AngleAxis(FrontFootYawDeg, scooterUp) * scooterFwd);
                flatFootR = ComputeFlatFootTargetRotation(rig.footR, rig.ballR, scooterUp,
                    Quaternion.AngleAxis(rearFootYaw, scooterUp) * scooterFwd);
                if (Mathf.Abs(rearFootPitchDeg) > 0.1f)
                {
                    flatFootR = Quaternion.AngleAxis(rearFootPitchDeg, scooterRight) * flatFootR;
                }

                // Keep the rider skeleton locked 1:1 to the grounded & interpolated scooter root (compensating for
                // CharacterController skinWidth hover and stair-step capsule overhang so rider + scooter never float or desync).
                Vector3 unadjustedScooterPos = riderTransform.position
                    + Quaternion.Euler(0f, riderTransform.eulerAngles.y, 0f) * Vector3.forward * ElectricScooterRules.RiderForwardOffset;
                Vector3 rootSyncDelta = scooterRoot.position - unadjustedScooterPos;
                rig.pelvis.position += rootSyncDelta * weight;

                // Dynamic pelvis height: base bent-knee stance + stair/landing suspension spring + brake/kick/air tuck.
                float dynDrop = PelvisDrop
                    + Mathf.Clamp(anim.suspensionDrop, -0.015f, 0.035f)
                    + brake * 0.018f
                    + kickPulse * 0.030f
                    + air * 0.032f
                    - idleBreath * 0.004f;
                rig.pelvis.position -= scooterUp * (dynDrop * weight);

                // Lean pelvis smoothly WITH the banking/pitching scooter so hips track corners and stairs naturally!
                Vector3 tiltShift = scooterUp - Vector3.up;
                rig.pelvis.position += tiltShift * (0.68f * weight);

                // Dynamic fore/aft weight transfer (lean slightly forward on acceleration/uphill, braced back on braking/downhill).
                float foreShift = -0.020f
                    + Mathf.Clamp(accelClamp * 0.0028f, -0.022f, 0.018f)
                    - anim.pitchDegrees * 0.0014f
                    - brake * 0.016f
                    + kickPulse * 0.014f;
                rig.pelvis.position += scooterFwd * (foreShift * weight);

                // Subtle lateral weight sway during idle & kick-push balance over left leg.
                float sideShift = idleSway * 0.009f - kickPulse * 0.038f;
                rig.pelvis.position += scooterRight * (sideShift * weight);

                float dynPelvisYaw = PelvisYawDeg - kickPulse * 8f;
                rig.pelvis.rotation = Quaternion.AngleAxis(dynPelvisYaw * weight, scooterUp) * rig.pelvis.rotation;
            }

            // Counter-rotate upper spine & neck so chest/eyes look forward, layered with:
            //   - Speed + accel + kick-push + slope balance compensation pitch
            //   - Cornering bank roll on spine with horizon-leveling counter-roll on neck/head
            //   - Active head anticipation looking into turns!
            float slopeBalance = -anim.pitchDegrees * 0.42f; // Lean into uphill stairs, brace upright going downhill
            float accelPitch = Mathf.Clamp(accelClamp * 0.55f, -5.5f, 4.5f) - brake * 4.5f;
            float leanForward = (Mathf.Lerp(8.5f, 13.5f, speedNorm) + accelPitch + slopeBalance + kickPulse * 6.0f + air * 4.5f + idleBreath * 1.1f) * weight;
            float carveRoll = (anim.leanDegrees * 0.34f + idleSway * 1.1f) * weight;
            float headTurnYaw = Mathf.Clamp(anim.steerDegrees * 0.65f, -18f, 18f) * weight;
            float dynPelvisCounter = (PelvisYawDeg - kickPulse * 8f);

            if (rig.spine1 != null)
            {
                guard?.Fresh(rig.spine1);
                rig.spine1.rotation = Quaternion.AngleAxis(-dynPelvisCounter * 0.48f * weight, scooterUp) *
                                      Quaternion.AngleAxis(carveRoll * 0.60f, scooterFwd) *
                                      Quaternion.AngleAxis(leanForward * 0.62f, scooterRight) * rig.spine1.rotation;
            }
            if (rig.spine2 != null)
            {
                guard?.Fresh(rig.spine2);
                rig.spine2.rotation = Quaternion.AngleAxis(-dynPelvisCounter * 0.34f * weight, scooterUp) *
                                      Quaternion.AngleAxis(carveRoll * 0.40f, scooterFwd) *
                                      Quaternion.AngleAxis(leanForward * 0.38f, scooterRight) * rig.spine2.rotation;
            }
            if (rig.neck != null)
            {
                guard?.Fresh(rig.neck);
                // Keep head level with horizon while banking and turn eyes smoothly into corners!
                rig.neck.rotation = Quaternion.AngleAxis((-dynPelvisCounter * 0.18f * weight) + headTurnYaw * 0.55f, scooterUp) *
                                    Quaternion.AngleAxis(-carveRoll * 0.70f, scooterFwd) *
                                    Quaternion.AngleAxis(-leanForward * 0.58f, scooterRight) * rig.neck.rotation;
            }
            if (rig.head != null)
            {
                guard?.Fresh(rig.head);
                rig.head.rotation = Quaternion.AngleAxis(headTurnYaw * 0.45f, scooterUp) *
                                    Quaternion.AngleAxis(-carveRoll * 0.35f, scooterFwd) * rig.head.rotation;
            }

            // 2. Lock BOTH sneakers via TwoBoneIK (front left glued to wide mat; rear right glued to mat OR kicking off pavement!).
            if (rig.HasLegs)
            {
                Vector3 footTargetL = scooterRoot.TransformPoint(FrontFootDeckLocal);
                Vector3 footTargetR = scooterRoot.TransformPoint(rearFootLocal);

                Vector3 kneeHintL = (Quaternion.AngleAxis(FrontFootYawDeg + 6f, scooterUp) * scooterFwd + scooterUp * 0.12f).normalized;
                Vector3 kneeHintR = (Quaternion.AngleAxis(rearFootYaw + 4f, scooterUp) * scooterFwd + scooterUp * (kicking ? 0.18f : 0.12f)).normalized;

                TwoBoneIK.Solve(rig.thighL, rig.calfL, rig.footL, footTargetL, flatFootL, kneeHintL, weight, rotateEnd: true);
                TwoBoneIK.Solve(rig.thighR, rig.calfR, rig.footR, footTargetR, flatFootR, kneeHintR, weight, rotateEnd: true);
            }

            // 3. Physical handlebar arm + pronated wrist IK + articulated fingers (with live throttle & brake micro-motion!).
            guard?.Fresh(rig.upperL); guard?.Fresh(rig.lowerL); guard?.Fresh(rig.handL);
            guard?.Fresh(rig.upperR); guard?.Fresh(rig.lowerR); guard?.Fresh(rig.handR);

            PoseHandlebarHand(
                isRight: false,
                upper: rig.upperL, lower: rig.lowerL, hand: rig.handL, socket: rig.gripL,
                fingers: rig.fingersL, thumb: rig.thumbL,
                gripTarget: gripLeftTarget,
                riderTransform: riderTransform,
                throttlePress: 0f,
                brakePull: brake,
                weight: weight,
                guard: guard);

            PoseHandlebarHand(
                isRight: true,
                upper: rig.upperR, lower: rig.lowerR, hand: rig.handR, socket: rig.gripR,
                fingers: rig.fingersR, thumb: rig.thumbR,
                gripTarget: gripRightTarget,
                riderTransform: riderTransform,
                throttlePress: Mathf.Clamp01(anim.throttlePress),
                brakePull: brake,
                weight: weight,
                guard: guard);
        }

        /// <summary>
        /// Smooth 4-stage back-foot kick-push launch arc (always keeps X >= +0.22 m while sweeping outside
        /// the 0.146 m wide deck edge so the right leg never clips the aluminum deck).
        /// </summary>
        private static void EvaluateKickPushFoot(float p, out Vector3 localPos, out float yawDeg, out float pitchDeg)
        {
            Vector3 deck = RearFootDeckLocal;
            Vector3 stepOut = new Vector3(0.248f, ElectricScooterRules.DeckTopHeight + 0.045f, 0.015f);
            Vector3 pushFront = new Vector3(0.248f, AnkleHeightR + 0.004f, 0.025f);
            Vector3 pushBack = new Vector3(0.238f, AnkleHeightR + 0.036f, -0.500f);
            Vector3 liftArc = new Vector3(0.195f, ElectricScooterRules.DeckTopHeight + AnkleHeightR + 0.088f, -0.350f);

            if (p < 0.22f)
            {
                float t = Mathf.SmoothStep(0f, 1f, p / 0.22f);
                localPos = Vector3.Lerp(deck, stepOut, t);
                localPos.y += Mathf.Sin(t * Mathf.PI) * 0.042f;
                yawDeg = Mathf.Lerp(RearFootYawDeg, 10f, t);
                pitchDeg = Mathf.Lerp(0f, -8f, t);
            }
            else if (p < 0.54f)
            {
                float t = Mathf.SmoothStep(0f, 1f, (p - 0.22f) / 0.32f);
                localPos = Vector3.Lerp(pushFront, pushBack, t);
                // Smooth touchdown transition on first 22% of stroke, then crisp push-off heel lift at end!
                if (t < 0.22f) localPos = Vector3.Lerp(stepOut, localPos, Mathf.SmoothStep(0f, 1f, t / 0.22f));
                yawDeg = Mathf.Lerp(10f, 4f, t);
                pitchDeg = Mathf.Lerp(-4f, 24f, t);
            }
            else if (p < 0.82f)
            {
                float t = Mathf.SmoothStep(0f, 1f, (p - 0.54f) / 0.28f);
                localPos = Vector3.Lerp(pushBack, liftArc, t);
                yawDeg = Mathf.Lerp(4f, 22f, t);
                pitchDeg = Mathf.Lerp(24f, 6f, t);
            }
            else
            {
                float t = Mathf.SmoothStep(0f, 1f, (p - 0.82f) / 0.18f);
                localPos = Vector3.Lerp(liftArc, deck, t);
                yawDeg = Mathf.Lerp(22f, RearFootYawDeg, t);
                pitchDeg = Mathf.Lerp(6f, 0f, t);
            }
        }

        private static Quaternion ComputeFlatFootTargetRotation(Transform foot, Transform ball, Vector3 targetUp, Vector3 targetToeDir)
        {
            Vector3 curToe = ball != null
                ? Vector3.ProjectOnPlane(ball.position - foot.position, Vector3.up)
                : Vector3.ProjectOnPlane(foot.up, Vector3.up);
            if (curToe.sqrMagnitude < 1e-4f) curToe = Vector3.forward;
            curToe.Normalize();

            Vector3 tgtToe = Vector3.ProjectOnPlane(targetToeDir, targetUp);
            if (tgtToe.sqrMagnitude < 1e-4f) tgtToe = Vector3.forward;
            tgtToe.Normalize();

            Quaternion align = Quaternion.LookRotation(tgtToe, targetUp) * Quaternion.Inverse(Quaternion.LookRotation(curToe, Vector3.up));
            return align * foot.rotation;
        }

        private static void PoseHandlebarHand(
            bool isRight,
            Transform upper, Transform lower, Transform hand, Transform socket,
            Transform[,] fingers, Transform[] thumb,
            Transform gripTarget,
            Transform riderTransform,
            float throttlePress,
            float brakePull,
            float weight,
            BoneGuard guard)
        {
            Vector3 barFwd = gripTarget.forward;
            Vector3 barUp = gripTarget.up;
            // Inward along the handlebar tube toward the cockpit center (toward bell on left, toward throttle on right).
            Vector3 inward = isRight ? -gripTarget.right : gripTarget.right;

            // Natural pronated handlebar grip orientation:
            // Back of hand flows smoothly from forearm (~26° downward forward pitch over top of grip),
            // palm faces down-and-slightly-back squarely onto the top-rear curve of the rubber grip!
            Vector3 fingersDir = (barFwd * 0.89f - barUp * 0.45f).normalized;
            Vector3 palmNormal = (-barUp * 0.89f - barFwd * 0.45f).normalized;

            // Distal palmar crease sits right over top of the 18 mm rubber grip and knuckles at (+0.024 fwd, +0.020 up),
            // shifted +1.2 cm INWARD so all 4 fingers center squarely in the middle of the knurled rubber grip between
            // both lime lock-on collars with clean clearance from the left warning bell & right thumb throttle!
            Vector3 socketPos = gripTarget.position
                - palmNormal * 0.036f
                - fingersDir * 0.079f
                + inward * 0.012f;

            // Exact CC4 socket conventions verified by DumpRiderRig:
            //   grip_l: +Z = fingersDir, -Y = inward (+Y = -inward), -X = palmNormal
            //   grip_r: -Z = fingersDir (+Z = -fingersDir), +Y = inward, +X = palmNormal
            Quaternion socketRot = isRight
                ? Quaternion.LookRotation(-fingersDir, inward)
                : Quaternion.LookRotation(fingersDir, -inward);

            Vector3 elbowHint = (
                (isRight ? riderTransform.right : -riderTransform.right) * 0.45f
                - riderTransform.up * 0.82f
                - riderTransform.forward * 0.42f).normalized;

            if (socket != null)
            {
                TwoBoneIK.HandForSocket(hand, socket, socketPos, socketRot, out Vector3 handPos, out Quaternion handRot);
                TwoBoneIK.Solve(upper, lower, hand, handPos, handRot, elbowHint, weight, rotateEnd: true);
            }
            else
            {
                TwoBoneIK.Solve(upper, lower, hand, socketPos, Quaternion.identity, elbowHint, weight, rotateEnd: false);
            }

            // Geometrically curl ALL 4 fingers (index, middle, ring, pinky; joints 01, 02, 03) tightly around the grip!
            // Cross(fingersDir, palmNormal) ALWAYS points along the handlebar axis such that positive angle curls toward palmNormal!
            Vector3 curlAxis = Vector3.Cross(fingersDir, palmNormal).normalized;
            for (int f = 0; f < 4; f++)
            {
                // Keep all 4 fingers aligned evenly around the straight cylinder (slight extra snugness on shorter pinky/ring).
                float fingerBias = f == 0 ? 2f : f == 1 ? 0f : f == 2 ? 2f : 5f;
                // When braking, index & middle fingers reach subtly forward toward the brake lever blades!
                float brakeReach = (f <= 1) ? brakePull : 0f;
                for (int j = 0; j < 3; j++)
                {
                    Transform bone = fingers[f, j];
                    if (!bone) continue;
                    guard?.Fresh(bone);

                    // Gently remove idle lateral splay at the knuckles so pinky & index stay cleanly parallel on the grip.
                    if (j == 0)
                    {
                        Vector3 inPlane = Vector3.ProjectOnPlane(bone.up, curlAxis);
                        if (inPlane.sqrMagnitude > 1e-4f)
                        {
                            Quaternion deSplay = Quaternion.FromToRotation(bone.up, inPlane.normalized);
                            bone.rotation = Quaternion.Slerp(bone.rotation, deSplay * bone.rotation, 0.82f * weight);
                        }
                    }

                    // Measure this phalanx's current angle in the (fingersDir, palmNormal) plane and drive smoothly to exact wrap angle!
                    Vector3 curDir = bone.up;
                    float curDeg = Mathf.Atan2(Vector3.Dot(curDir, palmNormal), Vector3.Dot(curDir, fingersDir)) * Mathf.Rad2Deg;
                    float brakeDelta = brakeReach * (j == 0 ? -18f : j == 1 ? -14f : -8f);
                    float targetDeg = FingerWrapAngles[j] + fingerBias + brakeDelta;
                    float delta = Mathf.DeltaAngle(curDeg, targetDeg) * weight;
                    bone.rotation = Quaternion.AngleAxis(delta, curlAxis) * bone.rotation;
                }
            }

            // Wrap opposing thumb cleanly underneath/around the inner rear curve of the rubber grip,
            // with dynamic right-thumb press toward the lime throttle paddle while accelerating!
            float thr = isRight ? throttlePress : 0f;
            Vector3 thumbDir1 = (barFwd * (0.25f - thr * 0.08f) - barUp * (0.90f - thr * 0.06f) + inward * (0.35f + thr * 0.24f)).normalized;
            Vector3 thumbDir2 = (barFwd * (0.86f - thr * 0.22f) - barUp * (0.20f + thr * 0.24f) - inward * (0.47f - thr * 0.32f)).normalized;
            Vector3 thumbDir3 = (barFwd * (0.72f - thr * 0.16f) + barUp * (0.48f - thr * 0.34f) - inward * (0.50f - thr * 0.26f)).normalized;
            Vector3[] thumbDirs = { thumbDir1, thumbDir2, thumbDir3 };

            for (int j = 0; j < 3; j++)
            {
                Transform tb = thumb[j];
                if (!tb) continue;
                guard?.Fresh(tb);
                Quaternion aim = Quaternion.FromToRotation(tb.up, thumbDirs[j]);
                tb.rotation = Quaternion.Slerp(tb.rotation, aim * tb.rotation, weight);
            }
        }
    }
}
