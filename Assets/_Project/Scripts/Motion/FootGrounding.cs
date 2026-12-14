using System.Collections.Generic;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;

namespace ProjectHollywood.Motion
{
    /// <summary>
    /// Feet on the ground (locomotion plan phase 3, 3.6), after everything else in SkeletalActionPresentation has posed the
    /// body, so the presenters from order 160 up see the final hips. GroundingRules holds the decisions:
    ///   1. The drawn body's height follows the capsule through a 0.1 s spring (a 0.4 m step up is a glide, not a pop).
    ///   2. One ray per foot finds the ground under it; each foot rises or drops by how much higher the ground under it is than under the body; the pelvis drops
    ///      so the lower foot can reach; the legs are solved with TwoBoneIK (knee kept forward), the ankle tilted to the slope.
    ///   3. A foot the clip says is down (its baked contact windows) stays where it landed until the clip lifts it or it would
    ///      have to stretch more than 12 cm.
    /// Off in the air, swimming, seated, riding, carried, downed, vaulting, rolling, ragdolled or dead, with a blend. Full
    /// detail for the local player and the three nearest visible characters within 15 m on a PC; the local player only on a
    /// phone; height smoothing only for the rest. Presentation only: the capsule and every hit check are untouched.
    /// PH_GROUNDING=off switches the pass off (before/after footage); a list with noheight, nofeet, nolock or nopelvis
    /// switches a part off.
    /// </summary>
    public sealed class FootGrounding
    {
        private static readonly string Switch = System.Environment.GetEnvironmentVariable("PH_GROUNDING") ?? "";
        public static readonly bool Off = Switch == "off";
        public static bool NoHeight = Off || Switch.Contains("noheight");
        public static bool NoFeet = Off || Switch.Contains("nofeet");
        public static bool NoLock = NoFeet || Switch.Contains("nolock");
        // The pelvis drop is off by default: the 2026-11-21 sweeps (gym-sweep) had it raising the hips' speed on stairs for no
        // fewer feet in the ground. PH_GROUNDING=withpelvis turns it on.
        public static bool NoPelvis = NoFeet || !Switch.Contains("withpelvis");
        /// <summary>The leg IK is skipped where the clip already has the foot this close (metres); 0 always solves.</summary>
        public static float SkipWithin = .003f;
        /// <summary>The knee aims at the clip's current bend (true), or at a remembered one that follows it at KneeFollow a second.</summary>
        public static bool KneeFromClip;
        public static float KneeFollow = 20f;
        /// <summary>The leg is never asked for more than this share of its reach.</summary>
        public static float ReachCap = .97f;
        /// <summary>The IK fades in over corrections from SkipWithin up to this size (metres), so it never switches on with a jump; 0 is off.</summary>
        public static float FadeIn = .05f;
        /// <summary>How fast a foot's slope follows the ground's (per second; 0 at once). A ray that clips a stair's edge gets a
        /// sideways normal for a frame: those (steeper than 45 degrees) count as flat, and the rest is eased.</summary>
        public static float SlopeFollow = 12f;
        /// <summary>Feet are held only after standing this long (seconds): a sharp reversal passes through a standstill for a few frames,
        /// and a foot held there was torn loose by the next stride.</summary>
        public static float StandLockDelay = .2f;

        /// <summary>
        /// Sets the tunables from "key=value,..." after putting every one back to its default: lockspeed, reach, kneefollow,
        /// skip (metres), knee=clip|remember, release, footsmooth, pelvissmooth (seconds), and nolock, nopelvis, nofeet, noheight
        /// (=1). The locomotion gym's variant sweep (LOCO_GYM_VARIANTS) calls it between segments.
        /// </summary>
        public static void Configure(string settings)
        {
            NoHeight = Off || Switch.Contains("noheight"); NoFeet = Off || Switch.Contains("nofeet");
            NoLock = NoFeet || Switch.Contains("nolock"); NoPelvis = NoFeet || !Switch.Contains("withpelvis");
            SkipWithin = .003f; KneeFromClip = false; KneeFollow = 20f; ReachCap = .97f; LockBelowSpeed = .6f; FadeIn = .05f; SlopeFollow = 12f; StandLockDelay = .2f; GroundingRules.PelvisDropMost = -.35f;
            GroundingRules.LockReleaseSeconds = .07f; GroundingRules.FootSmoothSeconds = .06f; GroundingRules.PelvisSmoothSeconds = .1f;
            BodyFacing.SteppingTurns = System.Environment.GetEnvironmentVariable("PH_STEPTURNS") != "off";
            MotionDriver.StartsAndStops = System.Environment.GetEnvironmentVariable("PH_STARTS") != "off";
            if (string.IsNullOrEmpty(settings)) return;
            var invariant = System.Globalization.CultureInfo.InvariantCulture;
            foreach (var pair in settings.Split(','))
            {
                int eq = pair.IndexOf('=');
                if (eq <= 0) continue;
                string key = pair.Substring(0, eq).Trim(), value = pair.Substring(eq + 1).Trim();
                float.TryParse(value, System.Globalization.NumberStyles.Float, invariant, out float number);
                switch (key)
                {
                    case "lockspeed": LockBelowSpeed = number; break;
                    case "reach": ReachCap = number; break;
                    case "fadein": FadeIn = number; break;
                    case "slope": SlopeFollow = number; break;
                    case "standdelay": StandLockDelay = number; break;
                    case "pelvismost": GroundingRules.PelvisDropMost = -Mathf.Abs(number); break;
                    case "kneefollow": KneeFollow = number; break;
                    case "skip": SkipWithin = number; break;
                    case "knee": KneeFromClip = value == "clip"; break;
                    case "release": GroundingRules.LockReleaseSeconds = number; break;
                    case "footsmooth": GroundingRules.FootSmoothSeconds = number; break;
                    case "pelvissmooth": GroundingRules.PelvisSmoothSeconds = number; break;
                    case "nolock": NoLock = number > 0f; break;
                    case "nopelvis": NoPelvis = number > 0f; break;
                    case "withpelvis": NoPelvis = !(number > 0f); break;
                    case "stepturns": BodyFacing.SteppingTurns = number > 0f; break;
                    case "starts": MotionDriver.StartsAndStops = number > 0f; break;
                    case "nofeet": NoFeet = number > 0f; break;
                    case "noheight": NoHeight = number > 0f; break;
                }
            }
        }
        /// <summary>Full detail within this distance of the camera, for this many characters besides the local player.</summary>
        public const float FullDetailRange = 15f; public const int FullDetailCount = 3;
        /// <summary>Full detail for every character (the locomotion gym, which drives a guest that no camera may draw).</summary>
        public static bool ForceFullDetail;
        /// <summary>A lock lets go before the leg would have to stretch past this share of its length (a straight leg flips its knee).</summary>
        public const float MaxStretch = .96f;
        public const float BlendSeconds = .15f, LandBlendSeconds = .04f;
        /// <summary>How far the chest bows forward per metre of landing dip (degrees).</summary>
        public const float DipBowPerMetre = 55f;
        /// <summary>The ground ray starts this high above the capsule's feet and takes ground only this far above or below them.</summary>
        public const float GroundRayFrom = 1f, GroundReach = .5f;
        /// <summary>Feet are held only below this speed (m/s).</summary>
        public static float LockBelowSpeed = .6f;

        private sealed class Leg
        {
            public Transform thigh, calf, foot;
            public float length, raise, raiseVelocity, tilt;
            public Vector3 kneeAim, slope = Vector3.up;
            public GroundingRules.FootLock footLock;
            public bool locked;
        }

        private static readonly List<FootGrounding> All = new List<FootGrounding>();
        private static int _rankedFrame = -1;
        private static readonly RaycastHit[] Hits = new RaycastHit[8];

        private readonly NetworkPlayerCharacter _actor;
        private Transform _root, _pelvis, _rootParent;
        private Vector3 _rootRest;
        private Leg _left, _right;
        private float _standing;
        private float _shownY, _heightVelocity, _heightTrend, _lastCapsuleY, _pelvisOffset, _pelvisVelocity, _weight, _drop;
        private Transform _chest;
        private object _boundRig;
        private bool _hasHeight, _full;
        private Renderer _renderer;

        public FootGrounding(NetworkPlayerCharacter actor) { _actor = actor; All.Add(this); }
        public void Dispose() { All.Remove(this); }

        /// <summary>The drawn body's height minus the capsule's (metres): below zero while it catches up a step. For tests.</summary>
        public float HeightOffset { get; private set; }
        /// <summary>How far the pelvis was moved for the feet this frame (metres). For tests.</summary>
        public float PelvisOffset => _pelvisOffset;
        /// <summary>The pelvis move including a landing's dip (metres, negative is down). For tests and the gym.</summary>
        public float PelvisDrop => _drop;
        /// <summary>How much the feet pass is on (0-1), and whether each foot is held where it landed. For tests and the gym.</summary>
        public float Weight => _weight;
        public bool LeftLocked => _left != null && _left.locked;
        public bool RightLocked => _right != null && _right.locked;
        public bool FullDetail => _full;

        /// <summary>The visual root is about to change hands (a role change): put it back as found.</summary>
        public void Release()
        {
            if (_root && _root.parent == _rootParent) _root.localPosition = _rootRest;
            _root = null; _hasHeight = false;
        }

        public void Step(GameObject rigRoot, MotionDriver motion, bool ragdolled, float dt)
        {
            if (rigRoot == null) return;
            var root = rigRoot.transform;
            if (root != _root || (motion != null && motion.ActiveRig != _boundRig)) Bind(root, motion);
            if (_left == null || _right == null || !_pelvis) return;
            if (dt <= 0f) return;

            float capsuleY = _actor.transform.position.y;
            bool grounded = motion != null && motion.Grounded;
            bool standDown = ragdolled || motion == null || !_actor.IsAlive.Value || _actor.EliminationVisible || _actor.IsSwimming || _actor.IsSeated ||
                _actor.IsRidingScooter || _actor.IsRidingVehicle || _actor.IsDealt || _actor.IsKnockedDown || _actor.VaultPresentation.Value ||
                _actor.IsVaulting || _actor.IsHidden.Value || _actor.ShownBodyActionBusy || _actor.IsOilSliding.Value;

            // 1. Height: the drawn body after the capsule, through a spring, on the ground only (in the air it is the capsule's).
            if (!_hasHeight || NoHeight || ragdolled || !grounded || standDown) { _shownY = _lastCapsuleY = capsuleY; _heightVelocity = _heightTrend = 0f; _hasHeight = true; }
            else _shownY = GroundingRules.FollowHeightTrend(_shownY, capsuleY, ref _heightVelocity, ref _heightTrend, ref _lastCapsuleY, dt);
            HeightOffset = _shownY - capsuleY;
            // Only while the visual root hangs off its own capsule: a carried guest's is under Diddy's, a ragdoll's is loose.
            if (!ragdolled && root.parent == _rootParent && _rootParent) root.localPosition = _rootRest + _rootParent.InverseTransformVector(Vector3.up * HeightOffset);

            // 2-3. Feet, pelvis and lock, at full detail only.
            _full = !NoFeet && FullDetailFor(this);
            float target = _full && grounded && !standDown ? 1f : 0f;
            // Just after a landing the feet take hold at once (the hips are about to dip onto them).
            bool landing = motion != null && motion.SinceLanding >= 0f && motion.SinceLanding < .1f;
            _weight = Mathf.MoveTowards(_weight, target, dt / (landing ? LandBlendSeconds : BlendSeconds));
            if (_weight <= 0f) { _pelvisOffset = 0f; _pelvisVelocity = 0f; _drop = 0f; _left.footLock = default; _right.footLock = default; _left.locked = _right.locked = false; _left.raise = _right.raise = 0f; return; }
            Feet(motion, dt);
        }

        private void Feet(MotionDriver motion, float dt)
        {
            float capsuleY = _actor.transform.position.y, rootY = _root.position.y;
            // The clip's floor is the ground under the body: each foot rises or drops by how much higher or lower the ground under
            // it is, plus however far the drawn body is lagging the capsule (the height spring). On flat ground nothing moves.
            float bodyGround = Ground(_actor.transform.position, out Vector3 under, out _) ? under.y : capsuleY;
            Vector3 ankleL = _left.foot.position, ankleR = _right.foot.position;
            // Feet are held standing still (turning on the spot no longer skates them), after a short standstill: a foot held while
            // moving gained almost nothing (the clips already keep pace) and was torn loose by the next stride, and a sharp
            // reversal passes through a standstill for a few frames (the 2026-11-21 gym sweeps).
            _standing = motion != null && motion.Speed < .5f ? _standing + dt : 0f;
            bool lockable = !NoLock && motion != null && motion.Speed < LockBelowSpeed && (StandLockDelay <= 0f || motion.Speed >= .5f || _standing >= StandLockDelay);
            bool downL = lockable && motion.FootDown(true), downR = lockable && motion.FootDown(false);
            Vector3 flatL = Hold(_left, downL, ankleL, dt), flatR = Hold(_right, downR, ankleR, dt);
            bool hitL = Ground(flatL, out Vector3 groundL, out Vector3 normalL), hitR = Ground(flatR, out Vector3 groundR, out Vector3 normalR);
            float raiseL = Raise(_left, hitL ? GroundingRules.FootRaise(groundL.y, bodyGround, capsuleY, rootY) : capsuleY - rootY, dt);
            float raiseR = Raise(_right, hitR ? GroundingRules.FootRaise(groundR.y, bodyGround, capsuleY, rootY) : capsuleY - rootY, dt);
            float pelvisWanted = NoPelvis ? 0f : GroundingRules.PelvisOffset(raiseL, raiseR) * _weight;
            _pelvisOffset = GroundingRules.FollowHeight(_pelvisOffset, pelvisWanted, ref _pelvisVelocity, GroundingRules.PelvisSmoothSeconds, dt);
            // A landing's dip (phase 5): the hips drop with the feet kept on the floor, so the knees take it, and the chest bows a little.
            float dip = motion != null ? motion.LandingDip * _weight : 0f;
            _drop = _pelvisOffset - dip;
            if (Mathf.Abs(_drop) > 1e-4f) _pelvis.position += Vector3.up * _drop;
            if (dip > 1e-3f && _chest)
            {
                Vector3 side = Vector3.Cross(Vector3.up, _actor.transform.forward);
                Vector3 bodyForward = Vector3.Cross(_right.thigh.position - _left.thigh.position, Vector3.up);
                if (bodyForward.sqrMagnitude > 1e-6f) side = Vector3.Cross(Vector3.up, bodyForward.normalized);
                _chest.rotation = Quaternion.AngleAxis(dip * DipBowPerMetre, side) * _chest.rotation;
            }

            Vector3 forward = Vector3.Cross(_right.thigh.position - _left.thigh.position, Vector3.up);
            forward = forward.sqrMagnitude > 1e-6f ? forward.normalized : _actor.transform.forward;
            Place(_left, ankleL, flatL, ankleL.y + raiseL, downL, hitL, normalL, forward, dt);
            Place(_right, ankleR, flatR, ankleR.y + raiseR, downR, hitR, normalR, forward, dt);
        }

        // The foot's lock (GroundingRules.StepLock): where it goes on the ground, flat.
        private static Vector3 Hold(Leg leg, bool planted, Vector3 animated, float dt)
        {
            Vector3 flat = GroundingRules.StepLock(ref leg.footLock, planted, animated, dt);
            leg.locked = leg.footLock.held;
            return flat;
        }

        // A foot's rise, smoothed: the ground under it jumps a riser in one frame as it crosses a stair's edge.
        private static float Raise(Leg leg, float wanted, float dt) =>
            leg.raise = GroundingRules.FollowHeight(leg.raise, wanted, ref leg.raiseVelocity, GroundingRules.FootSmoothSeconds, dt);

        private void Place(Leg leg, Vector3 animated, Vector3 flat, float targetY, bool planted, bool hit, Vector3 normal, Vector3 forward, float dt)
        {
            Vector3 target = new Vector3(flat.x, targetY, flat.z);
            // A held foot the body has moved too far from lets go before the leg goes straight (where the knee would flip).
            if (leg.footLock.held && leg.length > 0f && Vector3.Distance(leg.thigh.position, target) > leg.length * MaxStretch)
            {
                GroundingRules.ReleaseLock(ref leg.footLock, animated); leg.footLock.spent = true; leg.locked = false;
                Vector2 eased = leg.footLock.offset;
                target = new Vector3(animated.x + eased.x, targetY, animated.z + eased.y);
            }
            Vector3 hip = leg.thigh.position, ankle = leg.foot.position;
            Vector3 goal = Vector3.Lerp(animated + Vector3.up * _drop, target, _weight);
            // Never more than 97% of the leg's reach: a straight leg has no knee direction, and it flipped (down stairs at a sprint).
            Vector3 reach = goal - hip;
            if (leg.length > 0f && reach.magnitude > leg.length * ReachCap) goal = hip + reach.normalized * leg.length * ReachCap;
            // The knee bends the way the clip bends it; the direction is remembered, so a leg the clip nearly straightens keeps
            // its side (the body's forward stands in until there is one).
            Vector3 line = ankle - hip;
            Vector3 knee = leg.calf.position - (hip + Vector3.Project(leg.calf.position - hip, line.sqrMagnitude > 1e-8f ? line : Vector3.down));
            if (leg.kneeAim.sqrMagnitude < 1e-6f) leg.kneeAim = forward;
            if (knee.magnitude > .02f) leg.kneeAim = KneeFromClip ? knee.normalized : Vector3.Slerp(leg.kneeAim, knee.normalized, 1f - Mathf.Exp(-KneeFollow * dt)).normalized;
            Quaternion footBefore = leg.foot.rotation;
            // Where the clip already has the foot, leave the leg as it is.
            float off = Vector3.Distance(goal, ankle);
            float ik = FadeIn > SkipWithin ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(SkipWithin, FadeIn, off)) : (SkipWithin <= 0f || off > SkipWithin ? 1f : 0f);
            if (ik > 0f) TwoBoneIK.Solve(leg.thigh, leg.calf, leg.foot, goal, Quaternion.identity, leg.kneeAim, ik, false);
            // The foot keeps the clip's turn; a planted foot tilts to the slope under it.
            leg.foot.rotation = footBefore;
            leg.tilt = Mathf.MoveTowards(leg.tilt, planted && hit ? 1f : 0f, dt / GroundingRules.LockBlendSeconds);
            Vector3 slope = hit && normal.y > .7f ? GroundingRules.ClampNormal(normal) : Vector3.up;
            leg.slope = SlopeFollow > 0f ? Vector3.Slerp(leg.slope, slope, 1f - Mathf.Exp(-SlopeFollow * dt)).normalized : slope;
            if (leg.tilt > 0f)
                leg.foot.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(Vector3.up, leg.slope), leg.tilt * _weight) * leg.foot.rotation;
        }

        // The ground under a foot: a ray from well above it, ignoring characters (their capsules and limbs) and triggers.
        private bool Ground(Vector3 at, out Vector3 point, out Vector3 normal)
        {
            point = at; normal = Vector3.up;
            float feet = _actor.transform.position.y;
            Vector3 origin = new Vector3(at.x, feet + GroundRayFrom, at.z);
            int count = Physics.RaycastNonAlloc(origin, Vector3.down, Hits, GroundRayFrom + GroundReach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue; bool found = false;
            for (int i = 0; i < count; i++)
            {
                var hit = Hits[i];
                if (Mathf.Abs(hit.point.y - feet) > GroundReach) continue;
                if (hit.collider is CharacterController || hit.collider.attachedRigidbody != null && !hit.collider.attachedRigidbody.isKinematic) continue;
                if (hit.collider.transform.IsChildOf(_actor.transform)) continue;
                if (hit.collider.GetComponentInParent<NetworkPlayerCharacter>() != null) continue;
                if (hit.distance < best) { best = hit.distance; point = hit.point; normal = hit.normal; found = true; }
            }
            return found;
        }

        // The legs are the motion driver's own bones for the active rig (a search by name under the visual root can find a
        // hidden skeleton of another look, and did: the guests' feet pass moved invisible legs).
        private void Bind(Transform root, MotionDriver motion)
        {
            if (_root != root)
            {
                if (_root && _root.parent == _rootParent) _root.localPosition = _rootRest;
                _root = root; _rootRest = root.localPosition; _rootParent = root.parent; _hasHeight = false;
            }
            _weight = 0f; _pelvisOffset = 0f; _boundRig = motion?.ActiveRig;
            _left = new Leg(); _right = new Leg();
            _pelvis = motion?.ActiveBone("pelvis"); _chest = motion?.ActiveBone("spine_02");
            _left.thigh = motion?.ActiveBone("thigh_l"); _left.calf = motion?.ActiveBone("calf_l"); _left.foot = motion?.ActiveBone("foot_l");
            _right.thigh = motion?.ActiveBone("thigh_r"); _right.calf = motion?.ActiveBone("calf_r"); _right.foot = motion?.ActiveBone("foot_r");
            _renderer = null;
            if (_left.foot) foreach (var r in root.GetComponentsInChildren<SkinnedMeshRenderer>(false)) { _renderer = r; break; }
            if (!_left.thigh || !_left.calf || !_left.foot || !_right.thigh || !_right.calf || !_right.foot) { _left = _right = null; return; }
            foreach (var leg in new[] { _left, _right })
                leg.length = Vector3.Distance(leg.thigh.position, leg.calf.position) + Vector3.Distance(leg.calf.position, leg.foot.position);
        }

        // Full detail: the local player, and (on a PC) the three nearest characters a camera sees within 15 m.
        private static readonly List<(float distance, FootGrounding who)> Ranked = new List<(float, FootGrounding)>();
        private static bool FullDetailFor(FootGrounding me)
        {
            if (ForceFullDetail || me._actor == NetworkPlayerCharacter.LocalPlayer) return true;
            // A phone, or the phone profile on a PC (PH_EMULATE_PHONE=1 in the editor, for measuring its cost).
            if (!ProjectHollywood.Config.RuntimePlayerSettings.DesktopDisplay) return false;
            if (_rankedFrame != Time.frameCount)
            {
                _rankedFrame = Time.frameCount;
                Ranked.Clear();
                var cam = Camera.main;
                Vector3 eye = cam ? cam.transform.position : Vector3.zero;
                foreach (var g in All)
                {
                    if (g._actor == null || g._actor == NetworkPlayerCharacter.LocalPlayer || !cam) continue;
                    float d = Vector3.Distance(eye, g._actor.transform.position);
                    if (d > FullDetailRange || g._renderer == null) continue;
                    if (!g._renderer.isVisible && !(CreatorSurvivor.On(g._renderer.gameObject) is { } drawn && drawn.Seen)) continue;   // (a body drawn as a creator character is hidden itself)
                    Ranked.Add((d, g));
                }
                Ranked.Sort((a, b) => a.distance.CompareTo(b.distance));
            }
            for (int i = 0; i < Ranked.Count && i < FullDetailCount; i++) if (Ranked[i].who == me) return true;
            return false;
        }
    }
}
