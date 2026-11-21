using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;

namespace ProjectHollywood.Motion
{
    // Presentation-only motion layer. It reads replicated character state (role, crouch, stun, health, action,
    // movement) and poses the character with baked clips from the active rig's MotionPack:
    //   base layer    - 8-way locomotion, crouch, injured, oil-slowed, airborne, vault, stun, death; a new gait starts on
    //                   the step the feet are on (GaitMatchRules), and moving at an angle in front turns the hips toward
    //                   the travel (ApplyWarp)
    //   action layer  - bat swing / throw / oil-gun recoil on the upper body, timed to CombatTimeline
    //   hit layer     - flinch on the upper body when a confirmed hit lands
    // Sideways and backwards, the walk and jog clips of the two nearest directions are blended at one shared step
    // (LocomotionBlend). Diddy's own idle, walk and run are baked into his pack as k_idle, k_walk and k_run (they used to
    // play on the legacy Animation component with this driver faded out, which is still the fallback for a pack without
    // them). Every
    // switch of the drawn pose is smoothed by inertialization (PoseInertializer, in FinishPose).
    // Nothing here moves the controller or can cause damage.
    public sealed class MotionDriver
    {
        private sealed class Rig
        {
            public MotionRigBinding binding;
            public MotionPack pack;
            public GameObject root;
            public Quaternion[] poseA, poseB, layer, shown, mixTemp;
            // Smooths every jump of the drawn pose (PoseInertializer), and reads the feet so a new gait starts on the same step.
            public PoseInertializer inertia;
            public GaitFeatures.Probe feet;
            public bool feetTried;
            // Frames the base clip was last sampled and the whole pose last recorded.
            public int sampledFrame = int.MinValue / 2, recordedFrame = int.MinValue / 2;
            // The orientation warp's bones (pelvis, spine_01-03), what each held before the warp and what the warp left.
            public Transform[] warpBones;
            public Quaternion[] warpFound, warpWrote;
        }

        private readonly NetworkPlayerCharacter _actor;
        private readonly Rig _hunter;
        private Rig _survivor;
        private Rig _active;

        // Observed movement.
        private Vector3 _lastPosition; private bool _hasLast;
        private Vector3 _planarVelocity; private float _speed; private bool _moving;
        private float _verticalVelocity;
        private float _airTime, _airTopY, _landTimer = 99, _vaultTime, _slideTime;
        private bool _slideWasActive;
        private float _phoneWeight, _phoneTime;
        private bool _grounded = true, _tookOffRising, _vaultWasActive, _vaultFromWater;
        private AirPose _airPose;
        private int _sector;

        // Base channel: one clip at a time. A switch is smoothed by the rig's PoseInertializer (it used to be a two-slot
        // cross-fade, which popped whenever a third clip was asked for mid-fade: every start, stop and turn of the stick).
        private MotionClipData _cur;
        private float _curTime, _playSpeed = 1, _curRate = 1;
        private Vector3 _basePelvis;
        private bool _switchPending; private float _switchFade = .18f;
        // Walk, run or sprint (GaitMatchRules.GaitBand), kept until the speed is clearly past a threshold; -1 standing.
        private int _gaitBand = -1;
        public const float WalkToRun = 2.3f, RunToSprint = 4.3f, GaitMargin = .15f;
        private float _baseWeight; private bool _initialised;

        // The sideways/backwards blend space (LocomotionBlend): up to four clips sampled at one shared share of their cycle.
        private readonly MotionClipData[] _mix = new MotionClipData[4], _mixBefore = new MotionClipData[4];
        private readonly float[] _mixWeight = new float[4], _mixSpeed = new float[4], _mixDuration = new float[4];
        private readonly string[] _mixKeys = new string[4];
        private int _mixCount, _mixBeforeCount;
        private bool _mixing;
        private float _phase, _phaseRate, _phaseRateTarget;
        /// <summary>The clips blended now with their weights ("run_r 0.62 walk_r 0.38"), empty when one clip plays. For tests.</summary>
        public string MixDescription
        {
            get
            {
                if (!_mixing) return "";
                var text = new System.Text.StringBuilder();
                for (int i = 0; i < _mixCount; i++) text.Append(i > 0 ? " " : "").Append(_mix[i].key).Append(' ').Append(_mixWeight[i].ToString("0.00", System.Globalization.CultureInfo.InvariantCulture));
                return text.ToString();
            }
        }

        // Death presentation.
        private uint _deathSequence; private string _deathKey = "death_back";

        // Animation mechanics (MechanicsRules): a blend time forced by the current mechanic transition, and the
        // upper-body hold layers (carry, cart push) with their own weights and clocks.
        private float _blendOverride, _carryWeight, _pushWeight, _carryTime, _pushTime;
        // The dodge last seen, and a request to blend into the same clip again from the start (a chained dodge).
        private uint _dodgeSequence;
        private bool _restartClip;

        private static readonly RaycastHit[] Hits = new RaycastHit[8];
        private static readonly string[] HitKeys = { "hit_a", "hit_b", "hit_c", "hit_d" };
        public bool Ready => _hunter != null || _survivor != null;
        // Clip key the base layer is playing ("legacy" while the original recovered animation is in charge). For tests and diagnostics.
        public string CurrentKey { get; private set; } = "none";
        public float BaseWeight => _baseWeight;
        // Which hand interaction layer is currently drawn ("none" when idle). For tests and diagnostics.
        public string InteractionKey { get; private set; } = "none";
        // Which mechanic upper-body layer is drawn (carry, push, drink, reaction...), "none" when idle. For tests.
        public string MechanicsLayerKey { get; private set; } = "none";
        // How far the pelvis was moved onto the authored seat this frame (metres). For tests and diagnostics.
        public float SeatAlignment { get; private set; }
        public float AirTime => _airTime;
        public float Speed => _speed;

        // The frame a foot of the base gait came down (its baked contact window opened; MotionContacts), for footstep sounds
        // in time with the feet (StealthAudioDirector). Only walking and running loops; never a one-off clip.
        public int TouchdownFrame { get; private set; } = int.MinValue / 2;
        private MotionClipData _touchClip;
        private bool _leftWasDown, _rightWasDown;

        private void NoteTouchdown(MotionClipData clip, bool driven)
        {
            if (clip == null || driven || !clip.loop || !_moving || clip.leftContacts == null || clip.rightContacts == null || !GaitMatchRules.IsGait(clip.key))
            { _touchClip = null; return; }
            bool left = MotionContacts.IsDown(clip.leftContacts, _curTime, clip.duration, true);
            bool right = MotionContacts.IsDown(clip.rightContacts, _curTime, clip.duration, true);
            if (clip == _touchClip && ((left && !_leftWasDown) || (right && !_rightWasDown))) TouchdownFrame = Time.frameCount;
            _touchClip = clip; _leftWasDown = left; _rightWasDown = right;
        }
        /// <summary>Observed ground velocity (smoothed) and whether it counts as moving, as of the last Apply. BodyFacing reads them.</summary>
        public Vector3 PlanarVelocity => _planarVelocity;
        public bool Moving => _moving;
        /// <summary>
        /// The drawn body's yaw minus the capsule's (degrees), set by BodyFacing before Apply. The travel is read against the
        /// drawn body, so in the travel stance the forward gait plays whichever way the player moves.
        /// </summary>
        public float BodyYawOffset { get; set; }
        /// <summary>How much the chest turns back toward the look (0-1), set by BodyFacing before Apply.</summary>
        public float ChestToLook { get; set; }
        /// <summary>
        /// The bone the active rig binds a pack bone name to (null without one). FootGrounding uses these: a guest's visual root
        /// also holds the hidden skeletons of the other looks (SurvivorLooks), and a search by name can find one of those.
        /// </summary>
        public Transform ActiveBone(string name)
        {
            var rig = _active;
            if (rig == null) return null;
            int i = System.Array.IndexOf(rig.pack.bones, name);
            return i >= 0 ? rig.binding.bones[i] : null;
        }
        /// <summary>Changes whenever the active rig does (a role change or a new look): FootGrounding rebinds on a change.</summary>
        public object ActiveRig => _active;

        /// <summary>A stepping turn on the spot (BodyFacing): the turn clip to play and its time, set before Apply; null for none.</summary>
        public string SteppingKey { get; set; }
        public float SteppingTime { get; set; }
        /// <summary>A clip of the active rig's pack (null without it).</summary>
        public MotionClipData Clip(string key) => (_active ?? _survivor ?? _hunter)?.pack.Get(key);
        /// <summary>How out of breath (0-1, FacingRules.Exertion); a guest standing still while it is high plays idle_breath.</summary>
        public float Exertion => _exertion;
        private float _exertion; private bool _breathing;
        public const float BreathFrom = .4f, BreathUntil = .2f;
        /// <summary>
        /// Starts and stops (phase 4, a guest setting off or halting in the travel stance): the start clip is played where it has
        /// gone as far as the character has (DistanceMatchRules) until it keeps pace, then the gait takes over; halting from a walk
        /// plays the stop clip's settle. PH_STARTS=off (or the gym's "starts=0") leaves them out.
        /// </summary>
        public static bool StartsAndStops = System.Environment.GetEnvironmentVariable("PH_STARTS") != "off";
        private string _startKey, _stopKey;
        private float _startDist, _startClock, _stopTime, _lastMoveSpeed, _stillTime;
        /// <summary>A start plays only after standing this long (a reversal passes through a standstill for a few frames).</summary>
        public const float StartAfterStanding = .2f;
        private bool _wasMoving;
        // The capsule's speed this frame, unsmoothed: a start is chosen by it (the smoothed speed is still low on the first frame).
        private float _rawSpeed;
        /// <summary>The start or stop clip playing now, or null. For tests.</summary>
        public string StartStopKey => _startKey ?? _stopKey;

        /// <summary>On the ground (or just left it), as the driver sees it. FootGrounding stands down in the air.</summary>
        public bool Grounded => _grounded;
        /// <summary>The base layer plays a walk, run, sprint, crouch, hurt or oiled gait this frame.</summary>
        public bool InGait => _inGait;
        private bool _baseDriven;

        // ---------------------------------------------------------------- phase 5: jumps, landings and vaults
        /// <summary>
        /// Jumps played by vertical speed (standing and running clips), landings timed to the feet touching (a standing clip, a
        /// hard crouch, a roll at speed, or the hips dipping under the gait), vaults played by how far along their line the body
        /// is, and the roll after a window dive. PH_AIR=off keeps the old air presentation for before/after footage.
        /// </summary>
        public static bool AirAndVaults = System.Environment.GetEnvironmentVariable("PH_AIR") != "off";
        // The last physics step's velocity: between steps (the host's FixedUpdate is slower than the frame rate) a clip played by
        // distance or by vertical speed is carried on from it, or it would stall a frame and then jump.
        private Vector3 _stepVelocity;
        private float _gravity = 22f, _vaultNear, _vaultTop, _vaultPlantAt = .3f, _vaultPlantShare = .1f, _vaultReleaseAt = .5f;
        private bool _vaultSurveyed;
        private float _rawVertical, _sinceStep, _launch = 7.4f, _flightShown, _landFrom, _landShown, _landRate = 1f, _dipDepth, _sinceTouch = 99f, _vaultShare;
        private string _jumpKey, _landKey;
        private bool _landWhileMoving, _vaultKnown;
        private ushort _vaultSequence;
        private VaultMove _vaultMove;
        /// <summary>How far the hips are dipping for a landing now (metres, 0 when none). FootGrounding lowers them with the feet kept down.</summary>
        public float LandingDip => _dipDepth > 0f ? AirMotionRules.Dip(_dipDepth, _sinceTouch) : 0f;
        /// <summary>Seconds since the feet last touched down after a flight (negative just before, large when long ago).</summary>
        public float SinceLanding => _sinceTouch;
        /// <summary>The landing clip playing or due (land, land_stand, land_roll, jump_stand's own landing, dive_roll), or null. For tests.</summary>
        public string LandingKey => _landKey;
        /// <summary>How much the hands are on a tall vault's top now (0-1, VaultRules.HandHold). VaultHands reads it.</summary>
        public float VaultHandWeight { get; private set; }
        /// <summary>The kind of the vault being shown, or None (also None for a vault whose line has not arrived).</summary>
        public VaultKind ShownVault => _vaultWasActive && _vaultKnown ? _vaultMove.kind : VaultKind.None;

        /// <summary>
        /// Whether the base clip has this foot down now (its baked contact windows, MotionContacts), for the foot lock. False
        /// in the air, in a driven one-shot (vault, jump, death...), while the base is fading, and for a clip baked without
        /// contacts.
        /// </summary>
        public bool FootDown(bool left)
        {
            if (_cur == null || _baseDriven || !_grounded || _baseWeight < .9f) return false;
            var windows = left ? _cur.leftContacts : _cur.rightContacts;
            return windows != null && MotionContacts.IsDown(windows, _curTime, _cur.duration, _cur.loop);
        }

        public static MotionDriver Create(NetworkPlayerCharacter actor)
        {
            var driver = new MotionDriver(actor);
            return driver.Ready ? driver : null;
        }

        private MotionDriver(NetworkPlayerCharacter actor)
        {
            _actor = actor;
            _hunter = BuildRig(actor.hunterVisualRoot, "Hunter");
            _survivor = BuildRig(actor.survivorVisualRoot,
                actor.survivorVisualRoot && actor.survivorVisualRoot.TryGetComponent<SurvivorLooks>(out var looks) ? looks.PackName : "Survivor");
        }


        // Diddy's own clips baked into his pack (MotionBake, k_idle / k_walk / k_run), and not switched off for footage.
        private static bool DiddyOwnClips(Rig rig) => rig != null && rig.pack.Get("k_idle") != null && rig.pack.Get("k_walk") != null && rig.pack.Get("k_run") != null;

        // The legacy player keeps running underneath, as it always did while he strafes: the driver takes the 52 pack bones at
        // full weight, and his idle's twist bones (forearm, upper arm, thigh, calf), which the pack cannot carry, still move.
        // Its OnEnable also puts his full skin weights on (RecoveredHunterWeights), so it must not be switched off.

        /// <summary>The survivor body changed character (SurvivorLooks): drive the same bones with that character's pack.</summary>
        public void UseSurvivorPack(string packName)
        {
            var rig = BuildRig(_actor.survivorVisualRoot, packName);
            if (rig == null) return;
            if (_active == _survivor) _active = null;
            _survivor = rig;
        }

        private static Rig BuildRig(GameObject root, string packName)
        {
            if (!root) return null;
            var pack = MotionPack.Load(packName);
            var binding = MotionRigBinding.Bind(root, pack);
            if (binding == null) return null;
            int n = pack.bones.Length;
            return new Rig { binding = binding, pack = pack, root = root, poseA = new Quaternion[n], poseB = new Quaternion[n], layer = new Quaternion[n],
                shown = new Quaternion[n], mixTemp = new Quaternion[n], inertia = new PoseInertializer(n) };
        }

        /// <summary>How much of the last base-pose switch is still being smoothed out (degrees, the largest bone). For tests.</summary>
        public float TransitionGapDegrees => _active != null ? _active.inertia.LargestGapDegrees() : 0f;

        // Whether this driver animates the given situation for the currently active rig (otherwise the procedural fallback runs).
        public bool HandlesStun => _active != null && _active.pack.Get("idle_stun") != null;
        public bool HandlesHit => _active != null && _active.pack.Get("hit_a") != null;
        public bool HandlesElimination => _active != null && _active.pack.Get("death_back") != null;
        public bool HandlesAction(CharacterAction kind) => _active != null && ActionKey(kind) != null && _active.pack.Get(ActionKey(kind)) != null;
        // Diddy's axe swing is his own recovered clip baked into his pack (k_axe); a pack without it leaves the swing to the old
        // whole-skeleton sample in SkeletalActionPresentation.
        private static string ActionKey(CharacterAction kind) =>
            kind == CharacterAction.Bat ? "bat_swing" : kind == CharacterAction.Throw ? "throw" : kind == CharacterAction.Fire ? "fire" :
            kind == CharacterAction.Axe ? "k_axe" : null;

        // A one-shot full-body clip another presenter plays over the base pose (Diddy's door kick). Call after Apply in the same
        // frame. Returns false when the active pack has no such clip; contact is the clip's key moment in seconds.
        public bool OverlayFullBody(string key, float time, float weight, out float duration, out float contact)
        {
            duration = contact = 0;
            var rig = _active;
            var clip = rig != null ? rig.pack.Get(key) : null;
            if (clip == null) return false;
            duration = clip.duration; contact = clip.contact > 0 ? clip.contact : clip.duration * 0.4f;
            if (weight <= 0.001f) return true;
            rig.pack.Sample(clip, Mathf.Clamp(time, 0f, clip.duration), rig.layer, out var pelvis);
            rig.binding.Apply(rig.layer, pelvis, weight);
            return true;
        }

        public void Apply(float dt)
        {
            var role = _actor.Role.Value;
            var rig = role == PlayerRole.Hunter ? _hunter : role == PlayerRole.Survivor ? _survivor : null;
            if (rig == null || !rig.root || !rig.root.activeInHierarchy) { _active = null; _hasLast = false; CurrentKey = "inactive"; return; }
            if (rig != _active) { _active = rig; ResetChannels(); }
            dt = Mathf.Clamp(dt, 0.00001f, 0.1f);
            Observe(dt);

            string key = SelectBase(rig, dt, out bool legacy, out float drivenTime, out bool driven);
            _baseDriven = driven;
            var clip = legacy ? null : rig.pack.Get(key);
            if (clip == null) legacy = true;
            CurrentKey = legacy ? "legacy" : key;
            float weightTarget = legacy ? 0 : 1;
            if (!_initialised) { _baseWeight = weightTarget; _initialised = true; }
            _baseWeight = Mathf.MoveTowards(_baseWeight, weightTarget, dt / (clip != null && clip.key.StartsWith("death") ? 0.06f : 0.15f));

            if (clip != null) AdvanceBase(rig, clip, dt, driven, drivenTime);
            NoteTouchdown(legacy ? null : _cur, driven);
            if (_baseWeight > 0.001f && _cur != null)
            {
                SampleBase(rig, out var pelvis);
                rig.binding.Apply(rig.poseA, pelvis, _baseWeight);
                AlignPelvisToSeat(rig);
                SinkIntoWater(rig, dt);
                LiftOntoScooter(rig, dt);
                LowerOntoVaultLine(rig);
            }
            else { _swimSink = 0; _scooterLiftWeight = 0; }

            InteractionKey = "none";
            MechanicsLayerKey = "none";
            ActionLayerKey = "none";
            _axeWeight = 0f;
            if (_actor.IsAlive.Value && !_vaultWasActive)
            {
                // Afloat, the upper-body layers (carrying, reactions, hand interactions) would fold a swimmer's body; only
                // combat (swings, flinches) still shows, and only while treading upright.
                bool afloat = _cur != null && (_cur.key == "swim" || _cur.key == "swim_idle");
                if (!afloat) { ApplyMechanicsLayers(rig, dt); if (!_actor.IsRidingScooter) ApplyInteractionLayer(rig, dt); }
                if (!_actor.IsKnockedDown && !_actor.ShownDodging && !(afloat && _cur.key == "swim")) { ApplyActionLayer(rig); ApplyHitLayer(rig); }
            }
            if (rig == _hunter) RelaxHunterArms(rig);
            ApplyWarp(rig, dt);
            FinishPose(rig, dt);
        }

        // ---------------------------------------------------------------- orientation warp
        // Moving at an angle in front (the diagonals, and up to the side), the legs run the forward gait with the hips turned
        // toward the travel and the spine turning back across three bones, so the chest, head, arms and anything held still
        // face where the player looks (every swing and aim is the capsule's anyway). Drawn body only.
        public const float MaxWarpDegrees = 70f, WarpFollow = 10f;
        private static readonly string[] WarpBoneNames = { "pelvis", "spine_01", "spine_02", "spine_03" };
        private static readonly float[] WarpShare = { 1f, -.35f, -.35f, -.3f };
        private float _warp, _warpTarget;
        /// <summary>How far the hips are turned toward the travel this frame (degrees). For tests and diagnostics.</summary>
        public float WarpDegrees => _warp;

        // The chest's share of the look (plan 3.2): with the body turned away from where the player looks, the spine turns back
        // toward the look by up to ChestShare degrees across spine_01-03; the head does the rest (HeadLookPresenter).
        public const float ChestShare = 35f;
        private static readonly float[] ChestBoneShare = { 0f, .3f, .35f, .35f };
        // Lean (plan phase 2): rolled into turns from the turn rate and speed (as a body leans into a curve, half of it), up to
        // LeanJog degrees jogging and LeanSprint sprinting; pitched into speeding up and braking, up to LeanPitch. On the pelvis,
        // with half taken back out at spine_02 so the head stays nearer level, through a short spring.
        public const float LeanJog = 8f, LeanSprint = 12f, LeanPitch = 6f, LeanSmoothSeconds = .12f, LeanShare = .5f;
        private float _roll, _rollVelocity, _pitch, _pitchVelocity, _turnRate, _leanHeading, _leanSpeed;
        private bool _inGait, _leanPrimed;
        /// <summary>The lean this frame (degrees): roll (+ leans left) and pitch (+ leans forward). For tests and diagnostics.</summary>
        public Vector2 LeanDegrees => new Vector2(_roll, _pitch);

        private void UpdateLean(float dt)
        {
            float heading = _planarVelocity.sqrMagnitude > 1e-4f ? Mathf.Atan2(_planarVelocity.x, _planarVelocity.z) * Mathf.Rad2Deg : _leanHeading;
            float rate = _leanPrimed && _speed > 1f ? Mathf.DeltaAngle(_leanHeading, heading) / dt : 0f;
            float accel = _leanPrimed ? (_speed - _leanSpeed) / dt : 0f;
            _leanHeading = heading; _leanSpeed = _speed; _leanPrimed = true;
            _turnRate = Mathf.Lerp(_turnRate, Mathf.Clamp(rate, -720f, 720f), 1f - Mathf.Exp(-10f * dt));
            bool lean = _inGait && _grounded && _baseWeight > .5f && !_actor.IsKnockedDown;
            float maxRoll = Mathf.Lerp(LeanJog, LeanSprint, Mathf.InverseLerp(4.3f, 6f, _speed));
            // Turning right (+ yaw rate) leans right: a negative roll about the travel.
            float rollTarget = lean ? -Mathf.Clamp(Mathf.Atan(_speed * _turnRate * Mathf.Deg2Rad / 9.81f) * Mathf.Rad2Deg * LeanShare, -maxRoll, maxRoll) : 0f;
            float pitchTarget = lean ? Mathf.Clamp(Mathf.Atan(accel / 9.81f) * Mathf.Rad2Deg * LeanShare, -LeanPitch, LeanPitch) : 0f;
            _roll = FacingRules.TurnToward(_roll, rollTarget, ref _rollVelocity, LeanSmoothSeconds, 400f, dt);
            _pitch = FacingRules.TurnToward(_pitch, pitchTarget, ref _pitchVelocity, LeanSmoothSeconds, 400f, dt);
        }

        private void ApplyWarp(Rig rig, float dt)
        {
            // Slow feet give a shaky direction: the warp comes in between 0.4 and 1.2 m/s.
            float weight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.4f, 1.2f, _speed));
            _warp = Mathf.Lerp(_warp, _warpTarget * weight, 1f - Mathf.Exp(-WarpFollow * dt));
            UpdateLean(dt);
            // Fades out toward straight behind, where turning left or right meet (it flipped from +35 to -35 there).
            float chest = Mathf.Clamp(-BodyYawOffset, -ChestShare, ChestShare) * ChestToLook * Mathf.InverseLerp(180f, 140f, Mathf.Abs(BodyYawOffset));
            Vector3 travel = _planarVelocity.sqrMagnitude > .25f ? _planarVelocity.normalized
                : _actor.transform.rotation * Quaternion.Euler(0f, BodyYawOffset, 0f) * Vector3.forward;
            travel.y = 0f; travel.Normalize();
            Vector3 across = Vector3.Cross(Vector3.up, travel);
            if (rig.warpBones == null)
            {
                rig.warpBones = new Transform[WarpBoneNames.Length];
                rig.warpFound = new Quaternion[WarpBoneNames.Length]; rig.warpWrote = new Quaternion[WarpBoneNames.Length];
                for (int i = 0; i < WarpBoneNames.Length; i++)
                {
                    int at = System.Array.IndexOf(rig.pack.bones, WarpBoneNames[i]);
                    rig.warpBones[i] = at >= 0 ? rig.binding.bones[at] : null;
                    if (rig.warpBones[i]) rig.warpWrote[i] = new Quaternion(float.NaN, 0, 0, 0);
                }
            }
            Vector3 up = rig.root.transform.up;
            for (int i = 0; i < rig.warpBones.Length; i++)
            {
                var bone = rig.warpBones[i];
                if (!bone) continue;
                // Nothing rewrote this bone since the last warp (an off-screen legacy clip stops writing): take that warp off
                // first, so it never stacks. Exact comparison: Unity's == lets a slow bone match and would freeze it.
                if (Same(bone.localRotation, rig.warpWrote[i])) bone.localRotation = rig.warpFound[i];
                rig.warpFound[i] = bone.localRotation;
                float yaw = _warp * WarpShare[i] + chest * ChestBoneShare[i];
                Quaternion turn = Mathf.Abs(yaw) > .05f ? Quaternion.AngleAxis(yaw, up) : Quaternion.identity;
                // The lean on the pelvis, half of it taken back at spine_02.
                float leanShare = i == 0 ? 1f : i == 2 ? -.5f : 0f;
                if (leanShare != 0f && (Mathf.Abs(_roll) > .05f || Mathf.Abs(_pitch) > .05f))
                    turn = Quaternion.AngleAxis(_roll * leanShare, travel) * Quaternion.AngleAxis(_pitch * leanShare, across) * turn;
                if (turn != Quaternion.identity) bone.rotation = turn * bone.rotation;
                rig.warpWrote[i] = bone.localRotation;
            }
        }

        private static bool Same(Quaternion a, Quaternion b) => a.x == b.x && a.y == b.y && a.z == b.z && a.w == b.w;

        // A rewrite of the bones after the warp (FinishPose) is not a new pose: keep the warp's marks on what is there now.
        private static void KeepWarpMarks(Rig rig)
        {
            if (rig.warpBones == null) return;
            for (int i = 0; i < rig.warpBones.Length; i++) if (rig.warpBones[i]) rig.warpWrote[i] = rig.warpBones[i].localRotation;
        }

        // The driver's whole pose for the frame (the base clip, the seat, water and scooter offsets, every upper-body layer,
        // Diddy's arm fix) goes through the rig's PoseInertializer last. A switch of the base clip is smoothed from what was
        // actually drawn, so a reaction or a stumble handed from the upper-body layer to the whole body (a guest stopping
        // mid-stagger) no longer snaps the arms, and nothing the layers add can make a switch jump.
        private void FinishPose(Rig rig, float dt)
        {
            var bones = rig.binding.bones; var pose = rig.shown; var pelvisBone = rig.binding.pelvis;
            for (int i = 0; i < bones.Length; i++) pose[i] = bones[i].localRotation;
            Vector3 pelvis = pelvisBone.localPosition;
            // Nothing was recorded last frame (a ragdoll had the body, the role just changed): there is nothing to carry on from.
            if (Time.frameCount - rig.recordedFrame > 1) rig.inertia.Reset();
            rig.recordedFrame = Time.frameCount;
            if (_switchPending)
            {
                _switchPending = false;
                if (rig.inertia.HasHistory && rig.sampledFrame == Time.frameCount)
                {
                    // How fast the new target moves by itself: the base clip one frame back, carried onto the whole pose.
                    float back = dt * (_cur.loop ? _playSpeed : 1f);
                    Vector3 basePelvisBefore;
                    if (_mixing && _mixCount > 0) SampleMix(rig, _phase - dt * _phaseRate, rig.poseB, out basePelvisBefore);
                    else rig.pack.Sample(_cur, _cur.loop ? _curTime - back : Mathf.Max(0f, _curTime - back), rig.poseB, out basePelvisBefore);
                    for (int i = 0; i < pose.Length; i++) rig.poseB[i] = rig.poseB[i] * Quaternion.Inverse(rig.poseA[i]) * pose[i];
                    rig.inertia.Begin(pose, pelvis, rig.poseB, pelvis - (_basePelvis - basePelvisBefore), dt, _switchFade * PoseInertializer.HalfLifePerFade);
                }
            }
            if (rig.inertia.Apply(pose, ref pelvis, dt))
            {
                for (int i = 0; i < bones.Length; i++) bones[i].localRotation = pose[i];
                pelvisBone.localPosition = pelvis;
                if (rig == _hunter) KeepArmFixMarks();
                KeepWarpMarks(rig);
            }
            rig.inertia.Record(pose, pelvis, dt);
        }

        // RelaxHunterArms leaves alone an arm nothing has rewritten since its last fix (an off-screen legacy clip stops
        // writing); FinishPose's rewrite is not a new pose, so it keeps those marks true.
        private void KeepArmFixMarks()
        {
            if (_hunterArm == null) return;
            if (_hunterArm[0]) _armWritten[0] = _hunterArm[0].localRotation;
            if (_hunterArm[1]) _armWritten[1] = _hunterArm[1].localRotation;
            if (_hunterArm[3]) _armWritten[2] = _hunterArm[3].localRotation;
            if (_hunterArm[4]) _armWritten[3] = _hunterArm[4].localRotation;
        }

        // Diddy's recovered idle/walk/run hold his arms well out from his sides with the elbows flared. While an arm hangs
        // down, pull it in toward his side; raised arms (swings, throws, aiming the oil gun) are left as they are.
        private const float ArmRestOutward = 6f, UpperArmPull = .65f, ForearmPull = .4f;
        private Transform[] _hunterArm;
        private readonly Quaternion[] _armWritten = new Quaternion[4];

        private void RelaxHunterArms(Rig rig)
        {
            if (_hunterArm == null)
            {
                _hunterArm = new Transform[6];
                string[] names = { "upperarm_l", "lowerarm_l", "hand_l", "upperarm_r", "lowerarm_r", "hand_r" };
                foreach (var t in rig.root.GetComponentsInChildren<Transform>(true))
                {
                    int i = System.Array.IndexOf(names, t.name);
                    if (i >= 0 && !_hunterArm[i]) _hunterArm[i] = t;
                }
            }
            // His axe swing is drawn as the recovered clip has it (the old whole-skeleton sample came after this fix): the fix
            // fades out by the swing's weight, so the arm dropping through the follow-through doesn't trip it on mid-swing.
            float strength = 1f - _axeWeight;
            for (int side = 0; side < 2; side++)
            {
                Transform upper = _hunterArm[side * 3], lower = _hunterArm[side * 3 + 1], hand = _hunterArm[side * 3 + 2];
                if (!upper || !lower || !hand) continue;
                // Nothing rewrote the arm since our last correction (an off-screen legacy clip): don't stack another one.
                if (upper.localRotation == _armWritten[side * 2]) continue;
                // The drawn body's own sides (BodyFacing turns it away from the capsule): with the capsule's, an arm was pulled
                // across the body once it turned past about 100 degrees (a stepping turn, a sideways run).
                Vector3 bodyRight = _actor.transform.rotation * Quaternion.Euler(0f, BodyYawOffset, 0f) * Vector3.right;
                Vector3 outward = side == 0 ? -bodyRight : bodyRight;
                PullIn(upper, hand.position, outward, UpperArmPull * strength, side * 2);
                PullIn(lower, hand.position, outward, ForearmPull * strength, side * 2 + 1);
                SwivelElbow(upper, lower, hand, outward, side * 2, strength);
            }
        }

        // Hands resting near the hips (doors, strafing, the shout) left the elbows sticking straight out to the side.
        // Turn the arm about the shoulder-to-hand line so the elbow points back instead; the hand stays where it was.
        private const float ElbowSwivel = .6f;

        private void SwivelElbow(Transform upper, Transform lower, Transform hand, Vector3 outward, int slot, float strength = 1f)
        {
            Vector3 s = upper.position, axis = hand.position - s;
            float length = axis.magnitude;
            if (length < .1f) return;
            axis /= length;
            if (-axis.y < .35f) return;
            Vector3 elbow = Vector3.ProjectOnPlane(lower.position - s, axis);
            Vector3 bodyForward = _actor.transform.rotation * Quaternion.Euler(0f, BodyYawOffset, 0f) * Vector3.forward;
            Vector3 back = Vector3.ProjectOnPlane(-bodyForward * .9f + outward * .3f, axis);
            if (elbow.sqrMagnitude < 1e-4f || back.sqrMagnitude < 1e-4f || Vector3.Dot(elbow.normalized, outward) < .35f) return;
            upper.rotation = Quaternion.AngleAxis(Vector3.SignedAngle(elbow, back, axis) * ElbowSwivel * strength, axis) * upper.rotation;
            _armWritten[slot] = upper.localRotation;
        }

        private void PullIn(Transform bone, Vector3 end, Vector3 outward, float pull, int slot)
        {
            Vector3 d = end - bone.position; float length = d.magnitude;
            if (length < .05f) return;
            d /= length;
            float hanging = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.55f, .85f, -d.y));
            float excess = Vector3.Dot(d, outward) - Mathf.Sin(ArmRestOutward * Mathf.Deg2Rad);
            if (hanging <= 0f || excess <= 0f) { _armWritten[slot] = bone.localRotation; return; }
            Vector3 target = (d - outward * (excess * pull * hanging)).normalized;
            bone.rotation = Quaternion.FromToRotation(d, target) * bone.rotation;
            _armWritten[slot] = bone.localRotation;
        }

        private void ResetChannels()
        {
            _roll = _pitch = _rollVelocity = _pitchVelocity = _turnRate = 0f; _leanPrimed = false;
            _cur = null; _switchPending = false; _gaitBand = -1; _mixing = false; _mixCount = _mixBeforeCount = 0; _diddyRun = false; _warp = 0; _baseWeight = 0; _initialised = false; _hasLast = false; _airTime = 0; _landTimer = 99; _airPose = AirPose.None;
            _landKey = null; _jumpKey = null; _dipDepth = 0f; _sinceTouch = 99f; _flightShown = 0f;
            _active?.inertia.Reset();
        }

        // ---------------------------------------------------------------- observation
        private void Observe(float dt)
        {
            Vector3 pos = _actor.transform.position;
            if (_hasLast)
            {
                Vector3 delta = pos - _lastPosition;
                if (delta.magnitude > 3f) { delta = Vector3.zero; _planarVelocity = Vector3.zero; }   // teleport / respawn
                Vector3 v = delta / dt;
                // The unsmoothed speeds are taken per real step: the host moves capsules in FixedUpdate (50 Hz), so at a higher
                // frame rate most frames see no movement at all, and a per-frame reading would drop to zero between steps.
                _sinceStep += dt;
                if (delta.sqrMagnitude > 1e-12f)
                {
                    // Setting off after standing: the move happened this frame, not over the whole wait.
                    Vector3 step = delta / Mathf.Max(1e-4f, _sinceStep > .1f ? dt : _sinceStep);
                    _rawSpeed = new Vector2(step.x, step.z).magnitude; _rawVertical = step.y; _stepVelocity = step; _sinceStep = 0f;
                }
                else if (_sinceStep > .1f) { _rawSpeed = 0f; _rawVertical = 0f; _stepVelocity = Vector3.zero; }
                _verticalVelocity = Mathf.Lerp(_verticalVelocity, v.y, 1 - Mathf.Exp(-20 * dt));
                v.y = 0;
                _planarVelocity = Vector3.Lerp(_planarVelocity, v, 1 - Mathf.Exp(-14 * dt));
            }
            else { _planarVelocity = Vector3.zero; _verticalVelocity = 0; _rawVertical = 0f; }
            _lastPosition = pos; _hasLast = true;
            _speed = _planarVelocity.magnitude;
            _moving = _moving ? _speed > 0.25f : _speed > 0.5f;
            _exertion = FacingRules.Exertion(_exertion, _speed, dt);

            bool groundedNow = ProbeGround(pos, out float gap);
            bool vaulting = _actor.VaultPresentation.Value || _actor.IsVaulting;
            if (!AirAndVaults)
            {
                if (groundedNow) { if (!_grounded && AirMotionRules.HardLanding(_airTopY - pos.y)) { _landTimer = 0; } _airTime = 0; }
                else
                {
                    if (_airTime <= 0.001f) { _tookOffRising = _verticalVelocity > 1.2f; _airTopY = pos.y; }
                    _airTopY = Mathf.Max(_airTopY, pos.y);
                    _airTime += dt; _landTimer = 99;
                }
                _grounded = groundedNow || _airTime < 0.12f;
                _airPose = AirMotionRules.Pose(_airTime, _tookOffRising);
                _landTimer += dt;
            }
            else ObserveAir(pos, groundedNow, gap, vaulting, dt);

            // A vault that starts in the water is a climb out (SwimRules.FindHaulOut): it plays swim_out, not the box vault.
            if (vaulting)
            {
                if (!_vaultWasActive) { _vaultTime = 0; _vaultFromWater = _actor.IsSwimming; _vaultShare = 0f; }
                _vaultTime += dt;
                // The host shares each vault's kind and line (VaultShown) as it starts it; a new one is taken up at once.
                var shown = _actor.VaultShown.Value;
                if (shown.sequence != _vaultSequence) { _vaultSequence = shown.sequence; _vaultMove = shown; _vaultKnown = shown.kind != VaultKind.None; _vaultShare = 0f; _vaultSurveyed = false; }
            }
            else if (_vaultWasActive)
            {
                // Out of a window dive: the hands go down and the roll plays on from the landing.
                if (AirAndVaults && _vaultKnown && _vaultMove.kind == VaultKind.Window && Clip("dive_roll") != null)
                { _landKey = "dive_roll"; _landTimer = 0f; _landShown = 0f; _landFrom = 0f; _landWhileMoving = true; _dipDepth = 0f; _sinceTouch = 0f; }
                _vaultKnown = false;
            }
            _vaultWasActive = vaulting;

            bool sliding = _actor.IsOilSliding.Value;
            if (sliding) { if (!_slideWasActive) _slideTime = 0; _slideTime += dt; }
            _slideWasActive = sliding;
        }

        // Whether there is floor within 0.4 m of the feet, and how far below them the nearest is (metres; 0 at or above them).
        private bool ProbeGround(Vector3 pos, out float gap)
        {
            Vector3 origin = pos + Vector3.up * 0.3f;
            int count = Physics.RaycastNonAlloc(origin, Vector3.down, Hits, 0.3f + 0.4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            gap = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                var hit = Hits[i];
                if (hit.collider.transform.IsChildOf(_actor.transform)) continue;
                if (hit.collider.GetComponentInParent<NetworkPlayerCharacter>() != null) continue;
                gap = Mathf.Min(gap, Mathf.Max(0f, hit.distance - 0.3f));
            }
            if (gap == float.MaxValue) { gap = 0f; return false; }
            return true;
        }

        // Phase 5 air tracking. The probe finds the floor up to 0.4 m before the feet reach it, so a landing is booked that
        // many milliseconds ahead (SecondsToTouch) and the flight pose holds until then; FootGrounding and the landing clip
        // start when the feet really touch. A vault has its own landing, so nothing is tracked while one runs.
        private void ObserveAir(Vector3 pos, bool groundedNow, float gap, bool vaulting, float dt)
        {
            var cfg = GameConfig.Instance;
            _launch = AirMotionRules.LaunchSpeed(cfg != null ? cfg.jumpHeight : 1.25f, cfg != null ? cfg.gravity : -22f);
            _gravity = Mathf.Abs(cfg != null ? cfg.gravity : -22f);
            if (vaulting) { _airTime = 0f; _airTopY = pos.y; _airPose = AirPose.None; _jumpKey = null; _grounded = true; return; }
            if (groundedNow)
            {
                if (_airTime >= .12f) Land(pos, gap, cfg != null ? cfg.gravity : -22f);
                _airTime = 0f;
            }
            else
            {
                if (_airTime <= 0.001f)
                {
                    _tookOffRising = _verticalVelocity > 1.2f; _airTopY = pos.y; _flightShown = 0f;
                    _jumpKey = _tookOffRising ? (AirMotionRules.RunningJump(_speed) ? "jump_run" : "jump_stand") : null;
                    if (_landTimer < 0f) { _landKey = null; _landTimer = 99f; }   // off again before the feet touched
                }
                _airTopY = Mathf.Max(_airTopY, pos.y);
                _airTime += dt;
            }
            _landTimer += dt; _sinceTouch += dt;
            bool touching = _landTimer >= 0f;
            if (groundedNow && touching) _jumpKey = null;   // kept through the last frames of a flight the probe has seen end
            _grounded = groundedNow ? touching : _airTime < 0.12f;
            // While the feet are still coming down onto floor the probe has found, the flight pose holds.
            if (!(groundedNow && !touching)) _airPose = AirMotionRules.Pose(_airTime, _tookOffRising, _rawVertical, _launch);
        }

        // A flight has found the floor: book the touch-down and pick what it shows (AirMotionRules.Landing).
        private void Land(Vector3 pos, float gap, float gravity)
        {
            float fall = Mathf.Max(0f, -_rawVertical);
            float until = AirMotionRules.SecondsToTouch(gap, fall);
            float impact = fall + Mathf.Abs(gravity) * until;
            _landTimer = -until; _sinceTouch = -until;
            _landKey = null; _dipDepth = 0f; _landWhileMoving = false; _landRate = 1f; _landFrom = 0f; _landShown = 0f;
            switch (AirMotionRules.Landing(_airTopY - pos.y, _speed))
            {
                case AirMotionRules.LandKind.Hard:
                    if (Clip("land") != null) { _landKey = "land"; _landRate = 1.5f; }
                    break;
                case AirMotionRules.LandKind.Roll:
                    if (Clip("land_roll") != null) { _landKey = "land_roll"; _landRate = 1.5f; _landWhileMoving = true; }
                    else _dipDepth = AirMotionRules.DipDepth(impact);
                    break;
                case AirMotionRules.LandKind.Stand:
                    // A standing jump lands in its own clip; anything else in the standing landing.
                    if (_jumpKey == "jump_stand" && Clip("jump_stand") != null) { _landKey = "jump_stand"; _landFrom = AirMotionRules.StandTouchDown; _landRate = 1.15f; }
                    else if (Clip("land_stand") != null) { _landKey = "land_stand"; _landRate = 1.3f; }
                    else _dipDepth = AirMotionRules.DipDepth(impact);
                    break;
                case AirMotionRules.LandKind.Dip:
                    _dipDepth = AirMotionRules.DipDepth(impact);
                    break;
            }
        }

        // A tall vault, once at its start: where along the line the obstacle begins and how high it is (rays down along the line;
        // every peer has the same geometry), and so where the clip's hands go down.
        private static readonly RaycastHit[] SurveyHits = new RaycastHit[8];
        private void SurveyVault(MotionClipData clip, float from, float to)
        {
            _vaultSurveyed = true;
            Vector3 a = _vaultMove.from, b = _vaultMove.to;
            float length = new Vector2(b.x - a.x, b.z - a.z).magnitude;
            _vaultNear = -1f; _vaultTop = 0f;
            float far = 0f;
            const int Samples = 32;
            for (int i = 0; i <= Samples; i++)
            {
                Vector3 q = Vector3.Lerp(a, b, i / (float)Samples);
                int count = Physics.RaycastNonAlloc(new Vector3(q.x, a.y + 2.5f, q.z), Vector3.down, SurveyHits, 3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                float best = float.MaxValue, top = a.y;
                for (int h = 0; h < count; h++)
                {
                    var hit = SurveyHits[h];
                    if (hit.collider is CharacterController || hit.collider.GetComponentInParent<NetworkPlayerCharacter>() != null) continue;
                    if (hit.distance < best) { best = hit.distance; top = hit.point.y; }
                }
                if (top - a.y < .25f) continue;
                if (_vaultNear < 0f) _vaultNear = i / (float)Samples * length;
                far = i / (float)Samples * length;
                _vaultTop = Mathf.Max(_vaultTop, top - a.y);
            }
            if (_vaultNear < 0f) { _vaultNear = length * .45f; far = _vaultNear + .4f; _vaultTop = VaultRules.ClipBoxTop; }   // nothing found: the clip as baked
            _vaultPlantAt = VaultRules.PlantProgress(_vaultNear, length);
            _vaultReleaseAt = VaultRules.ReleaseProgress(far, length, _vaultPlantAt);
            float start = DistanceMatchRules.DistanceAt(clip.distCurve, clip.fps, from), end = DistanceMatchRules.DistanceAt(clip.distCurve, clip.fps, to);
            float plant = DistanceMatchRules.DistanceAt(clip.distCurve, clip.fps, VaultRules.PlantClipTime);
            _vaultPlantShare = clip.distCurve != null && end - start > .05f ? (plant - start) / (end - start) : VaultRules.PlantClipTime / Mathf.Max(.1f, to - from);
        }

        // A tall vault is drawn at the clip's own height over the obstacle, not the capsule's arc: the arc comes back out of the
        // body, and the rise is scaled to the obstacle's height, so the hands can reach its top.
        private void LowerOntoVaultLine(Rig rig)
        {
            if (!_vaultWasActive || !_vaultKnown || _vaultMove.kind != VaultKind.Tall || rig.binding.pelvis == null) return;
            // How high the capsule is above its straight line right now (the host's arc, as this peer sees the capsule): exact at
            // both ends, so nothing jumps when the vault starts or ends.
            Vector3 at = _actor.transform.position;
            float along = VaultRules.Progress(at, _vaultMove.from, _vaultMove.to);
            float above = Mathf.Max(0f, at.y - Mathf.Lerp(_vaultMove.from.y, _vaultMove.to.y, along));
            var clip = CurrentKey == "vault" ? rig.pack.Get("vault") : null;
            float lift = clip != null ? VaultRules.Lift(_vaultTop, Mathf.Clamp01(_curTime / Mathf.Max(.01f, clip.duration))) : 0f;
            rig.binding.pelvis.position += Vector3.down * (above - lift);
        }

        // Phase 5: the flight played by vertical speed, then the landing (null when neither shows).
        private string SelectAir(Rig rig, float dt, out bool driven, out float drivenTime)
        {
            driven = false; drivenTime = 0f;
            if (_airPose == AirPose.Fall) return "air";
            if (_airPose == AirPose.Jump)
            {
                var flight = _jumpKey != null ? rig.pack.Get(_jumpKey) : null;
                if (flight != null && AirMotionRules.FlightWindow(_jumpKey, out float takeOff, out float touchDown))
                {
                    _flightShown = AirMotionRules.FlightClipTime(AirMotionRules.TimedFlightPhase(_airTime, _launch, _gravity), takeOff, touchDown, _flightShown);
                    driven = true; drivenTime = _flightShown; return _jumpKey;
                }
                var jump = rig.pack.Get("jump");
                if (jump != null) { driven = true; drivenTime = AirMotionRules.JumpClipTime(_airTime, jump.duration); return "jump"; }
            }
            if (_landKey != null && _landTimer >= 0f)
            {
                var landing = rig.pack.Get(_landKey);
                bool roll = _landKey == "dive_roll";
                _landShown += dt * (roll ? VaultRules.RollPlayRate(_speed) : _landRate);
                float t = _landFrom + _landShown;
                bool over = landing == null || t >= landing.duration || _actor.IsStunned.Value ||
                    !_landWhileMoving && _speed > AirMotionRules.StandLandBelow || roll && _landTimer > VaultRules.RollLongest;
                if (!over) { driven = true; drivenTime = t; return _landKey; }
                _landKey = null;
            }
            return null;
        }

        // ---------------------------------------------------------------- base selection
        private string SelectBase(Rig rig, float dt, out bool legacy, out float drivenTime, out bool driven)
        {
            legacy = false; drivenTime = 0; driven = false; _playSpeed = 1; _blendOverride = 0; _warpTarget = 0; _mixCount = 0; _inGait = false; VaultHandWeight = 0f;
            bool hunter = rig == _hunter;

            if (_actor.EliminationVisible && rig.pack.Get("death_back") != null)
            {
                var state = _actor.ActionState.Value;
                if (state.sequence != _deathSequence) { _deathSequence = state.sequence; _deathKey = PickDeath(); }
                var clip = rig.pack.Get(_deathKey);
                driven = true; drivenTime = _actor.ActionElapsed * clip.duration / Mathf.Max(0.3f, state.duration);
                return _deathKey;
            }
            if (!_actor.IsAlive.Value) { legacy = true; return null; }
            string deal = SelectDealBase(rig, out bool dealDriven, out float dealTime);
            if (deal != null) { driven = dealDriven; drivenTime = dealTime; return deal; }

            if (_vaultWasActive && _vaultFromWater && rig.pack.Get("swim_out") != null)
            {
                var climb = rig.pack.Get("swim_out");
                driven = true; drivenTime = Mathf.Min(_vaultTime, SwimRules.HaulOutSeconds) * climb.duration / SwimRules.HaulOutSeconds;
                return "swim_out";
            }
            bool vaultRunUp = false;
            if (_vaultWasActive && AirAndVaults && _vaultKnown && _vaultMove.kind != VaultKind.HaulOut)
            {
                // Played by how far along the host's line the body is, so the clip stretches to the real vault; a hurdle is the
                // running leap's flight, a window the head-first dive.
                var clip = rig.pack.Get(VaultRules.ClipFor(_vaultMove.kind)) ?? rig.pack.Get("vault");
                if (clip != null)
                {
                    var kind = clip.key == "jump_run" ? VaultKind.Low : clip.key == "dive" ? VaultKind.Window : VaultKind.Tall;
                    VaultRules.Span(kind, clip.duration, out float from, out float to);
                    Vector3 seen = _actor.transform.position + new Vector3(_stepVelocity.x, 0f, _stepVelocity.z) * Mathf.Min(_sinceStep, .05f);
                    _vaultShare = Mathf.Max(_vaultShare, VaultRules.Progress(seen, _vaultMove.from, _vaultMove.to));
                    float share = _vaultShare;
                    // A vault lands on its own: no start or stop clip straight after it.
                    _stillTime = 0f; _wasMoving = true; _startKey = null; _stopKey = null; _lastMoveSpeed = 9f;
                    if (kind == VaultKind.Tall)
                    {
                        // The hands go down where the obstacle really is. Started well short of it, the body runs on until the
                        // clip's own run-up fits, and the hands are held on the top while the line carries the body over it.
                        if (!_vaultSurveyed) SurveyVault(clip, from, to);
                        share = VaultRules.AlignedShare(_vaultShare, _vaultPlantAt, _vaultPlantShare);
                        VaultHandWeight = VaultRules.HandHold(_vaultShare, _vaultPlantAt, _vaultReleaseAt);
                        if (share < 0f) vaultRunUp = true;
                    }
                    if (!vaultRunUp)
                    {
                        float time = VaultRules.ClipTime(share, from, to, clip.distCurve, clip.fps);
                        driven = true; drivenTime = time;
                        return clip.key;
                    }
                }
            }
            if (_vaultWasActive && !vaultRunUp && rig.pack.Get("vault") != null)
            {
                var clip = rig.pack.Get("vault");
                float vaultSeconds = GameConfig.Instance != null ? Mathf.Max(0.2f, GameConfig.Instance.vaultDurationSeconds) : 0.45f;
                driven = true; drivenTime = _vaultTime * clip.duration / vaultSeconds;
                return "vault";
            }
            if (_slideWasActive && rig.pack.Get("oil_slide") != null)
            {
                // Dragged along the floor by the oil gun: drop into the slide pose and hold it for the whole pull.
                driven = true; drivenTime = _slideTime;
                return "oil_slide";
            }
            // Afloat, the swim clips win over reactions, emotes and the like (they are all standing poses).
            if (_actor.IsSwimming && rig.pack.Get("swim_idle") != null)
            {
                var stroke = rig.pack.Get("swim");
                if (!_moving || stroke == null) return "swim_idle";
                if (stroke.nominalSpeed > 0.2f) _playSpeed = Mathf.Clamp(_speed / stroke.nominalSpeed, 0.8f, 2.2f);
                return "swim";
            }
            // Riding the electric scooter: plant feet calmly on the deck instead of running legs through it.
            if (_actor.IsRidingScooter && rig.pack.Get("idle") != null)
            {
                _blendOverride = 0.14f;
                return "idle";
            }
            string mechanic = SelectMechanicsBase(rig, out bool mechanicDriven, out float mechanicTime);
            if (mechanic != null) { driven = mechanicDriven; drivenTime = mechanicTime; return mechanic; }
            // AirMotionRules: a jump plays its take-off and holds it on the way down; short drops keep the
            // walk/run going; only long falls get the falling loop.
            if (AirAndVaults)
            {
                string air = SelectAir(rig, dt, out driven, out drivenTime);
                if (air != null) return air;
            }
            else
            {
                if (_airPose == AirPose.Fall) return "air";
                if (_airPose == AirPose.Jump)
                {
                    var jump = rig.pack.Get("jump");
                    if (jump != null) { driven = true; drivenTime = AirMotionRules.JumpClipTime(_airTime, jump.duration); return "jump"; }
                }
                var land = rig.pack.Get("land");
                if (land != null && _landTimer < land.duration / 1.5f && _speed < 3.2f && !_actor.IsStunned.Value)
                { driven = true; drivenTime = _landTimer * 1.5f; return "land"; }
            }

            if (_actor.IsStunned.Value) return "idle_stun";

            bool crouching = _actor.IsCrouching.Value, slowed = _actor.IsOilSlowed.Value;
            var cfg = GameConfig.Instance;
            bool injured = !hunter && cfg != null && _actor.Health.Value <= cfg.survivorMaxHealth * 0.5f;

            if (!_moving)
            {
                _gaitBand = -1;
                _startKey = null; _stillTime += dt;
                // Halting from a walk: the stop clip's settle (the capsule stops at once; the body eases to a stand).
                if (_wasMoving)
                {
                    _wasMoving = false;
                    if (StartsAndStops && !hunter && !crouching && !slowed && !injured && _lastMoveSpeed < 2.6f && rig.pack.Get("stop_walk") is MotionClipData halt && halt.distCurve != null)
                    { _stopKey = halt.key; _stopTime = DistanceMatchRules.SettleFrom(halt.distCurve, halt.fps, .12f); }
                }
                if (_stopKey != null)
                {
                    var halt = rig.pack.Get(_stopKey);
                    _stopTime += dt;
                    if (halt != null && _stopTime < halt.duration && SteppingKey == null) { driven = true; drivenTime = _stopTime; return _stopKey; }
                    _stopKey = null;
                }
                // A stepping turn on the spot (BodyFacing drives the body's yaw by the clip's own turn).
                if (SteppingKey != null && rig.pack.Get(SteppingKey) is MotionClipData turn)
                { driven = true; drivenTime = Mathf.Min(SteppingTime, turn.duration); return SteppingKey; }
                string idle = crouching ? "idle_crouch" : slowed ? "idle_drunk" : injured ? "idle_injured" : "idle";
                // Out of breath after a run: the breathing idle, quicker the harder the run was (a guest; Diddy keeps his own).
                _breathing = _breathing ? _exertion > BreathUntil : _exertion > BreathFrom;
                if (!hunter && idle == "idle" && _breathing && rig.pack.Get("idle_breath") != null)
                { _playSpeed = 1f + .6f * _exertion; return "idle_breath"; }
                if (hunter && idle == "idle") { if (DiddyOwnClips(rig)) return "k_idle"; legacy = true; }
                return idle;
            }
            _gaitBand = GaitMatchRules.GaitBand(_speed, _gaitBand, WalkToRun, RunToSprint, GaitMargin);
            _inGait = true;

            // Direction of travel relative to the drawn body (BodyFacing turns it toward the travel in the travel stance), with
            // hysteresis so diagonals do not flicker.
            Vector3 local = Quaternion.Inverse(_actor.transform.rotation * Quaternion.Euler(0f, BodyYawOffset, 0f)) * _planarVelocity;
            float angle = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;
            int target = Mathf.RoundToInt(angle / 45f); if (target < 0) target += 8; target %= 8;
            float centre = _sector * 45f; if (centre > 180) centre -= 360;
            if (Mathf.Abs(Mathf.DeltaAngle(angle, centre)) > 29f) _sector = target;
            bool forwardish = _sector == 0 || _sector == 1 || _sector == 7;
            // Anywhere in front (straight on and the diagonals), the forward gait plays with the hips turned toward the
            // travel (ApplyWarp), instead of the diagonal jogs, which had to run at 1.75x and still skated.
            if (forwardish) _warpTarget = Mathf.Clamp(angle, -MaxWarpDegrees, MaxWarpDegrees);

            // Setting off: the start clip, played by distance, until it keeps pace with the character.
            _stopKey = null;
            if (!_wasMoving)
            {
                _wasMoving = true; _startKey = null; _startDist = 0f;
                if (StartsAndStops && !hunter && forwardish && !crouching && !slowed && !injured && _stillTime >= StartAfterStanding)
                {
                    string startKey = _rawSpeed < WalkToRun ? "start_walk" : "start_run";
                    var start = rig.pack.Get(startKey);
                    if (start?.distCurve != null && DistanceMatchRules.StartFits(start.distCurve, start.fps, _rawSpeed)) { _startKey = startKey; _startClock = 0f; }
                }
            }
            _lastMoveSpeed = _speed; _stillTime = 0f;
            if (_startKey != null)
            {
                var start = rig.pack.Get(_startKey);
                _startDist += _speed * dt; _startClock += dt;
                float startTime = DistanceMatchRules.TimeAt(start.distCurve, start.fps, _startDist);
                if (!forwardish || crouching || slowed || _startClock > DistanceMatchRules.LongestStart || DistanceMatchRules.StartDone(start.distCurve, start.fps, startTime, _speed)
                    || DistanceMatchRules.Outrun(start.distCurve, start.fps, _rawSpeed)) _startKey = null;
                else { driven = true; drivenTime = startTime; return _startKey; }
            }

            if (hunter && !crouching && forwardish)
            {
                // Diddy's own walk and run (2.16 and 5.25 m/s), switching at 3.5 m/s as the legacy player did, with a margin.
                if (!DiddyOwnClips(rig)) { legacy = true; return null; }
                _diddyRun = _diddyRun ? _speed > DiddyRunSpeed - GaitMargin * 2f : _speed > DiddyRunSpeed + GaitMargin * 2f;
                string own = _diddyRun ? "k_run" : "k_walk";
                var ownClip = rig.pack.Get(own);
                if (ownClip.nominalSpeed > .2f) _playSpeed = Mathf.Clamp(_speed / ownClip.nominalSpeed, .55f, 1.65f);
                return own;
            }

            string result;
            // The travel sets by speed (phase 2): a crouched run, an oiled run and a hurt sprint above their walks, each switched
            // with a margin; a pack without one keeps the slower clip.
            _crouchRun = forwardish && rig.pack.Get("crouch_run") != null && (_crouchRun ? _speed > CrouchRunSpeed - GaitMargin : _speed > CrouchRunSpeed + GaitMargin);
            _oilRun = rig.pack.Get("drunk_run") != null && (_oilRun ? _speed > OilRunSpeed - GaitMargin : _speed > OilRunSpeed + GaitMargin);
            if (crouching)
                result = _sector == 2 ? "crouch_r" : _sector == 6 ? "crouch_l" : forwardish ? (_crouchRun ? "crouch_run" : "crouch_f") : "crouch_b";
            else if (slowed) result = forwardish && _oilRun ? "drunk_run" : "drunk_walk";
            else if (forwardish)
                result = _gaitBand == 0 ? (injured ? "injured_walk" : "walk_f") : _gaitBand == 1 ? (injured ? "injured_run" : "run_f") :
                    (injured ? (rig.pack.Get("injured_sprint") != null ? "injured_sprint" : "injured_run") : "sprint_f");
            else
            {
                result = _sector == 2 ? "run_r" : _sector == 6 ? "run_l" : _sector == 4 ? "run_b" : _sector == 3 ? "run_ba" : "run_bb";
                string blended = SideMix(rig, angle, dt);
                if (blended != null) return blended;
            }

            var chosen = rig.pack.Get(result);
            if (chosen != null && chosen.nominalSpeed > 0.2f) _playSpeed = Mathf.Clamp(_speed / chosen.nominalSpeed, 0.55f, result == "sprint_f" ? 1.3f : 1.75f);
            return result;
        }

        public const float DiddyRunSpeed = 3.5f;
        private bool _diddyRun;
        // Where the crouched walk gives way to the crouched run, and the oiled stagger to the oiled run (m/s; GaitMargin either side).
        public const float CrouchRunSpeed = 2.2f, OilRunSpeed = 1.45f;
        private bool _crouchRun, _oilRun;

        // Sideways and backwards: the jog clips of the two directions the travel falls between, mixed by speed with the walk
        // clips the same way (LocomotionBlend). Returns the heaviest clip's key, or null when the pack lacks the set.
        // The speed and direction the blend reads, smoothed. The body moves on the 50 Hz physics step and is drawn at 60 fps, so
        // the speed seen frame to frame wobbles at 10 Hz; weights that followed it every frame shook the legs between the walk
        // and the jog ten times a second (the gym counted 91 jumps over 20 degrees).
        public const float BlendFollow = 4f;
        private float _blendSpeed, _blendAngle;

        private string SideMix(Rig rig, float angle, float dt)
        {
            if (!_mixing) { _blendSpeed = _speed; _blendAngle = angle; }
            float follow = 1f - Mathf.Exp(-BlendFollow * dt);
            _blendSpeed = Mathf.Lerp(_blendSpeed, _speed, follow);
            _blendAngle = Mathf.LerpAngle(_blendAngle, angle, follow);
            angle = _blendAngle;
            float speed = _blendSpeed;
            float around = Mathf.Clamp(LocomotionBlend.Around(angle), LocomotionBlend.JogAngles[0], LocomotionBlend.JogAngles[LocomotionBlend.JogAngles.Length - 1]);
            LocomotionBlend.Bracket(around, LocomotionBlend.JogAngles, out int ja, out int jb, out float jt);
            LocomotionBlend.Bracket(around, LocomotionBlend.WalkAngles, out int wa, out int wb, out float wt);
            MotionClipData jogA = rig.pack.Get(LocomotionBlend.JogKeys[ja]), jogB = rig.pack.Get(LocomotionBlend.JogKeys[jb]);
            MotionClipData walkA = rig.pack.Get(LocomotionBlend.WalkKeys[wa]), walkB = rig.pack.Get(LocomotionBlend.WalkKeys[wb]);
            if (jogA == null || jogB == null) return null;
            bool walks = walkA != null && walkB != null && walkA.nominalSpeed > .1f && walkB.nominalSpeed > .1f;
            float jogSpeed = Mathf.Lerp(jogA.nominalSpeed, jogB.nominalSpeed, jt);
            MotionClipData sprintA = rig.pack.Get(LocomotionBlend.SprintKeys[ja]), sprintB = rig.pack.Get(LocomotionBlend.SprintKeys[jb]);
            bool sprints = sprintA != null && sprintB != null;
            float sprintSpeed = sprints ? Mathf.Lerp(sprintA.nominalSpeed, sprintB.nominalSpeed, jt) : 0f;
            if (sprints && sprintSpeed > jogSpeed && speed > jogSpeed)
            {
                // Past the jog's own speed: the jog mixes into the sprint strafes the same way the walk mixes into the jog.
                float up = LocomotionBlend.JogShare(speed, jogSpeed, sprintSpeed);
                _mixKeys[0] = jogA.key; _mixWeight[0] = (1f - jt) * (1f - up);
                _mixKeys[1] = jogB.key; _mixWeight[1] = jt * (1f - up);
                _mixKeys[2] = sprintA.key; _mixWeight[2] = (1f - jt) * up;
                _mixKeys[3] = sprintB.key; _mixWeight[3] = jt * up;
            }
            else
            {
                float share = walks ? LocomotionBlend.JogShare(speed, Mathf.Lerp(walkA.nominalSpeed, walkB.nominalSpeed, wt), jogSpeed) : 1f;
                _mixKeys[0] = jogA.key; _mixWeight[0] = (1f - jt) * share;
                _mixKeys[1] = jogB.key; _mixWeight[1] = jt * share;
                _mixKeys[2] = walks ? walkA.key : null; _mixWeight[2] = (1f - wt) * (1f - share);
                _mixKeys[3] = walks ? walkB.key : null; _mixWeight[3] = wt * (1f - share);
            }
            _mixCount = LocomotionBlend.Tidy(_mixKeys, _mixWeight, 4);
            for (int i = 0; i < _mixCount; i++)
            {
                _mix[i] = rig.pack.Get(_mixKeys[i]);
                _mixSpeed[i] = _mix[i].nominalSpeed; _mixDuration[i] = _mix[i].duration;
            }
            _phaseRateTarget = LocomotionBlend.CycleRate(speed, _mixWeight, _mixSpeed, _mixDuration, _mixCount, out float rate);
            _playSpeed = rate;
            return _mix[0].key;
        }

        private bool WasBlended(MotionClipData clip)
        {
            for (int i = 0; i < _mixBeforeCount; i++) if (_mixBefore[i] == clip) return true;
            return false;
        }

        // Every blended clip at the shared share of its cycle, mixed by weight.
        private void SampleMix(Rig rig, float phase, Quaternion[] into, out Vector3 pelvis)
        {
            phase = Mathf.Repeat(phase, 1f);
            rig.pack.Sample(_mix[0], phase * _mix[0].duration, into, out pelvis);
            float total = _mixWeight[0];
            for (int k = 1; k < _mixCount; k++)
            {
                rig.pack.Sample(_mix[k], phase * _mix[k].duration, rig.mixTemp, out var p);
                float t = _mixWeight[k] / (total + _mixWeight[k]);
                for (int i = 0; i < into.Length; i++) into[i] = Quaternion.Slerp(into[i], rig.mixTemp[i], t);
                pelvis = Vector3.Lerp(pelvis, p, t);
                total += _mixWeight[k];
            }
        }

        private string PickDeath()
        {
            // Fall away from whoever struck the blow: nearest living hunter.
            NetworkPlayerCharacter killer = null; float best = float.MaxValue;
            foreach (var other in Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None))
            {
                if (other == _actor || other.Role.Value != PlayerRole.Hunter) continue;
                float d = (other.transform.position - _actor.transform.position).sqrMagnitude;
                if (d < best) { best = d; killer = other; }
            }
            if (killer == null) return "death_back";
            Vector3 local = Quaternion.Inverse(_actor.transform.rotation) * (killer.transform.position - _actor.transform.position);
            if (Mathf.Abs(local.z) >= Mathf.Abs(local.x)) return local.z >= 0 ? "death_back" : "death_fwd";
            return local.x >= 0 ? "death_left" : "death_right";
        }

        // ---------------------------------------------------------------- base channel
        // The playback rate follows the speed through a short filter. The capsule moves on the 50 Hz physics tick, so the
        // speed seen frame to frame flutters, and a rate that followed it every frame made swinging arms and legs judder.
        public const float RateFollow = 8f;

        private void AdvanceBase(Rig rig, MotionClipData clip, float dt, bool driven, float drivenTime)
        {
            bool blending = _mixCount > 0 && !driven;
            if (blending && _mixing && !_restartClip && (clip == _cur || WasBlended(clip)))
            {
                // Still in the blend space: the weights move, the shared step carries on, nothing switches.
                _cur = clip;
                _phaseRate = Mathf.Lerp(_phaseRate, _phaseRateTarget, 1f - Mathf.Exp(-RateFollow * dt));
                _phase = Mathf.Repeat(_phase + dt * _phaseRate, 1f);
                _curTime = _phase * clip.duration; _curRate = _playSpeed;
                RememberMix();
                return;
            }
            AdvanceSingle(rig, clip, dt, driven, drivenTime);
            _mixing = blending;
            if (blending) { _phase = Mathf.Repeat(_curTime / clip.duration, 1f); _phaseRate = _phaseRateTarget; RememberMix(); }
            else _mixBeforeCount = 0;
        }

        private void RememberMix()
        {
            _mixBeforeCount = _mixCount;
            for (int i = 0; i < _mixCount; i++) _mixBefore[i] = _mix[i];
        }

        private void AdvanceSingle(Rig rig, MotionClipData clip, float dt, bool driven, float drivenTime)
        {
            bool switched = clip != _cur || _restartClip;
            if (switched)
            {
                _restartClip = false;
                var from = _cur; float fromTime = _curTime, fromRate = _curRate;
                _cur = clip;
                _curTime = from != null && clip.loop && !driven ? StartTime(rig, from, fromTime, fromRate, clip) : 0f;
                _switchPending = from != null;
                _switchFade = _blendOverride > 0 ? _blendOverride : driven ? 0.08f : 0.18f;
            }
            if (driven) { _curTime = Mathf.Min(drivenTime, clip.duration); _curRate = 1f; return; }
            _curRate = switched ? _playSpeed : Mathf.Lerp(_curRate, _playSpeed, 1f - Mathf.Exp(-RateFollow * dt));
            _playSpeed = _curRate;
            _curTime += dt * _curRate;
        }

        private static string FamilyOf(string key) { int i = key.IndexOf('_'); return i < 0 ? key : key.Substring(0, i); }

        // Where a loop the base layer switches to starts. Into a gait (walk, run, sprint, crouch, hurt, oiled), on the frame
        // whose feet sit most like the feet being left (GaitMatchRules), so a new gait or direction carries on the same step
        // instead of swapping legs through the blend. Otherwise, as before: the same phase within one family of clips.
        private float StartTime(Rig rig, MotionClipData from, float fromTime, float fromRate, MotionClipData to)
        {
            float familyPhase = from.loop && FamilyOf(from.key) == FamilyOf(to.key) ? fromTime / from.duration * to.duration : 0f;
            if (!GaitMatchRules.IsGait(to.key)) return familyPhase;
            if (!rig.feetTried) { rig.feetTried = true; rig.feet = GaitFeatures.Probe.For(rig.binding, rig.root.transform); }
            var probe = rig.feet;
            var target = probe?.Measure(to);
            if (target == null) return familyPhase;
            // The pose being left: the old clip where it was shown, or whatever the rig holds now when this driver did not
            // draw it (Diddy's own walk and run, a ragdoll's blend back).
            bool shown = rig.inertia.HasHistory && Time.frameCount - rig.sampledFrame <= 1 && _baseWeight > .5f;
            bool moving = shown && GaitMatchRules.IsGait(from.key);
            Vector3 feet = shown ? probe.FeetAt(from, fromTime) : probe.FeetNow(), feetSpeed = Vector3.zero;
            if (moving)
            {
                float step = 1f / Mathf.Max(1f, from.fps);
                feetSpeed = (feet - probe.FeetAt(from, fromTime - step)) / step * fromRate;
            }
            int frame = GaitMatchRules.BestFrame(feet, feetSpeed, moving, target.feet, target.speed, Mathf.Max(.05f, _playSpeed));
            return frame < 0 ? familyPhase : frame / to.fps;
        }

        // The base clip's pose this frame into poseA (FinishPose smooths any switch once the layers are on).
        private void SampleBase(Rig rig, out Vector3 pelvis)
        {
            if (_mixing && _mixCount > 0) SampleMix(rig, _phase, rig.poseA, out pelvis);
            else rig.pack.Sample(_cur, _curTime, rig.poseA, out pelvis);
            _basePelvis = pelvis;
            rig.sampledFrame = Time.frameCount;
        }

        // ---------------------------------------------------------------- upper-body layers
        private static string InteractionClipKey(InteractionKind kind)
        {
            switch (kind)
            {
                case InteractionKind.Door: return "interact_door";
                case InteractionKind.Pickup: case InteractionKind.Shred: return "interact_pickup";
                case InteractionKind.Heal: return "interact_heal";
                case InteractionKind.Shout: return "interact_shout";
                default: return null;
            }
        }

        // Hand interactions (doors, pickups, healing, shouting, the payphone leak) play on the upper body, so the
        // character can keep moving while doing them. Timing comes from the replicated InteractionState.
        private void ApplyInteractionLayer(Rig rig, float dt)
        {
            // Sending at the uplink, or lining up a photo of the evidence: the phone is up.
            bool phone = (_actor.UploadProgress.Value > 0f || _actor.PhotoProgress.Value > 0f) && !_actor.ActionBusy;
            _phoneWeight = Mathf.MoveTowards(_phoneWeight, phone ? 1 : 0, dt / 0.25f);
            var phoneClip = _phoneWeight > 0.001f ? rig.pack.Get("interact_phone") : null;
            if (phoneClip != null)
            {
                _phoneTime += dt;
                rig.pack.Sample(phoneClip, _phoneTime, rig.layer, out _);
                rig.binding.Apply(rig.layer, Mathf.SmoothStep(0, 1, _phoneWeight), rig.binding.upperWeight);
                InteractionKey = "interact_phone";
            }
            else if (!phone) _phoneTime = 0;

            if (!_actor.InteractionBusy) return;
            if (CurrentKey == "dive" || CurrentKey == "dive_roll") return;
            var state = _actor.Interaction.Value;
            string key = InteractionClipKey(state.kind);
            var clip = key != null ? rig.pack.Get(key) : null;
            if (clip == null) return;
            float e = _actor.InteractionElapsed, d = Mathf.Max(0.2f, state.duration);
            float weight = Mathf.SmoothStep(0, 1, Mathf.Clamp01(Mathf.Min(e / 0.12f, (d - e) / 0.22f)));
            rig.pack.Sample(clip, Mathf.Min(e / d * clip.duration, clip.duration), rig.layer, out _);
            rig.binding.Apply(rig.layer, weight, rig.binding.upperWeight);
            InteractionKey = key;
        }

        /// <summary>The swing, throw or shot clip the action layer drew this frame ("none" when none). For tests.</summary>
        public string ActionLayerKey { get; private set; } = "none";

        private void ApplyActionLayer(Rig rig)
        {
            ActionLayerKey = "none";
            if (!_actor.ActionBusy) return;
            var state = _actor.ActionState.Value;
            string key = ActionKey(state.kind);
            var clip = key != null ? rig.pack.Get(key) : null;
            if (clip == null) return;
            ActionLayerKey = key;
            float contact, duration;
            switch (state.kind)
            {
                case CharacterAction.Bat: contact = CombatTimeline.BatContact; duration = CombatTimeline.BatDuration; break;
                case CharacterAction.Throw: contact = CombatTimeline.ThrowContact; duration = CombatTimeline.ThrowDuration; break;
                case CharacterAction.Axe: contact = CombatTimeline.AxeContact; duration = CombatTimeline.AxeDuration; break;
                default: contact = CombatTimeline.FireContact; duration = CombatTimeline.FireDuration; break;
            }
            float e = _actor.ActionElapsed, clipContact = clip.contact > 0 ? clip.contact : clip.duration * 0.4f;
            // Map the authoritative strike moment onto the clip's own strike moment.
            float t = e <= contact ? e / contact * clipContact : clipContact + (e - contact) / Mathf.Max(0.01f, duration - contact) * (clip.duration - clipContact);
            float weight = Mathf.SmoothStep(0, 1, Mathf.Clamp01(Mathf.Min(e / 0.07f, (duration - e) / 0.14f)));
            rig.pack.Sample(clip, Mathf.Min(t, clip.duration), rig.layer, out _);
            bool axe = state.kind == CharacterAction.Axe;
            // The axe lunge throws his whole trunk, as the old whole-skeleton sample did; other swings keep the soft waist.
            rig.binding.Apply(rig.layer, weight, axe ? rig.binding.upperFull : rig.binding.upperWeight);
            if (axe) _axeWeight = weight;
        }

        // How much of Diddy's axe swing is drawn this frame: his arm fix stands back by as much (RelaxHunterArms).
        private float _axeWeight;

        private void ApplyHitLayer(Rig rig)
        {
            float since = (float)(_actor.PresentationTime - _actor.HitReactionAt.Value);
            if (since < 0 || since > 1.2f) return;
            int variant = (int)(System.Math.Abs(_actor.HitReactionAt.Value) * 1000) % 4;
            var clip = rig.pack.Get(HitKeys[variant]);
            if (clip == null) return;
            const float speed = 1.35f;
            float t = since * speed;
            if (t >= clip.duration) return;
            float weight = Mathf.SmoothStep(0, 1, Mathf.Clamp01(Mathf.Min(t / 0.05f, (clip.duration - t) / 0.30f))) * 0.85f;
            // Added on top (its change from its own first frame), so a guest hit on the run flinches while still running.
            rig.pack.Sample(clip, t, rig.layer, out _);
            rig.pack.Sample(clip, 0f, rig.poseB, out _);
            rig.binding.ApplyAdditive(rig.layer, rig.poseB, weight, rig.binding.upperWeight);
        }

        // ---------------------------------------------------------------- animation mechanics
        public static string EmoteClipKey(EmoteId id) => MechanicsRules.TryGetEmote(id, out var e) ? e.clip : null;

        // Maps a timed action's elapsed time onto its clip: one-shots are stretched to the replicated duration, loops run
        // at recorded speed. Every peer derives the same pose from server time, so a late joiner sees the right phase.
        private static float Fit(MotionClipData clip, float elapsed, float duration) =>
            clip == null ? 0 : clip.loop ? elapsed : Mathf.Min(clip.duration, elapsed / Mathf.Max(.01f, duration) * clip.duration);

        // The 360 Deal (DealRules), guests only: the forward fall and then the prone crawl while down (barely moving when
        // they lie still), sat in Diddy's arms, writing at the signing table, and the get-up once back on their feet.
        private string SelectDealBase(Rig rig, out bool driven, out float time)
        {
            driven = false; time = 0;
            if (rig != _survivor) return null;
            var deal = _actor.Deal.Value;
            switch (deal.stage)
            {
                case DealStage.Downed:
                    var fall = rig.pack.Get("death_fwd");
                    float since = _actor.DealSince;
                    if (fall != null && since < DealRules.FallSeconds) { driven = true; time = Mathf.Min(fall.duration, since / DealRules.FallSeconds * fall.duration); return "death_fwd"; }
                    var crawl = rig.pack.Get("deal_crawl");
                    if (crawl == null) return null;
                    _blendOverride = .45f;
                    _playSpeed = _moving && crawl.nominalSpeed > .05f ? Mathf.Clamp(_speed / crawl.nominalSpeed, .5f, 2f) : .12f;
                    return "deal_crawl";
                case DealStage.Carried:
                    _blendOverride = .3f;
                    return rig.pack.Get("seat_idle") != null ? "seat_idle" : null;
                case DealStage.Tabled:
                    _blendOverride = .3f;
                    return rig.pack.Get("deal_sign") != null ? "deal_sign" : null;
            }
            var up = rig.pack.Get("oil_get_up");
            if (_actor.DealRising && up != null)
            {
                driven = true; _blendOverride = .3f;
                time = Mathf.Min(up.duration, (float)(_actor.PresentationTime - deal.risen) / DealRules.GetUpSeconds * up.duration);
                return "oil_get_up";
            }
            return null;
        }

        // Full-body mechanic clips from the replicated BodyAction/Hold (ShownBodyAction: on a guest's own client, a dodge of
        // theirs that runs ahead of the host). Null falls through to airborne/stun/locomotion.
        private string SelectMechanicsBase(Rig rig, out bool driven, out float time)
        {
            driven = true; time = 0;
            var state = _actor.ShownBodyAction; bool busy = _actor.ShownBodyActionBusy; float e = _actor.ShownBodyActionElapsed;
            if (busy && state.kind == BodyActionKind.OilKnockdown)
            {
                var phase = MechanicsRules.Knockdown(state.variant, e, out float phaseTime);
                string fall = state.variant == MechanicsRules.StumbleKnockdown ? "oil_stumble_back" : "oil_slip";
                // The fall's end pose eases into the get-up's first frame across the "down" window.
                _blendOverride = MechanicsRules.KnockdownDown(state.variant);
                if (phase == MechanicsRules.KnockdownPhase.Falling)
                { time = Fit(rig.pack.Get(fall), phaseTime, MechanicsRules.KnockdownFall(state.variant)); return fall; }
                time = phase == MechanicsRules.KnockdownPhase.GettingUp ? Fit(rig.pack.Get("oil_get_up"), phaseTime, MechanicsRules.KnockdownGetUpSeconds(state.variant)) : 0;
                return "oil_get_up";
            }
            if (busy && state.kind == BodyActionKind.Dodge)
            {
                var kind = EvadeRules.KindOf(state.variant);
                string key = kind == DodgeDirection.Left ? "dodge_left" : kind == DodgeDirection.Right ? "dodge_right" : "dodge_forward";
                // Through the same warp the host moves the capsule along (EvadeRules): wind-up skipped, burst first.
                var clip = rig.pack.Get(key);
                time = clip != null ? clip.duration * EvadeRules.ClipPhase(EvadeRules.Envelope(kind), e / Mathf.Max(.01f, state.duration)) : 0;
                // A dodge chained out of another one of the same kind starts its clip again from a blend, not a pop.
                if (state.sequence != _dodgeSequence) { _dodgeSequence = state.sequence; _restartClip = _cur != null && _cur.key == key; }
                return key;
            }
            if (_actor.Hold.Value.kind == HoldKind.Seat)
            {
                string key = busy && state.kind == BodyActionKind.SeatEnter ? "seat_enter" : busy && state.kind == BodyActionKind.SeatExit ? "seat_exit"
                    : busy && state.kind == BodyActionKind.Drink ? "seat_drink" : "seat_idle";
                if (key == "seat_idle") { driven = false; return key; }
                _blendOverride = .25f;
                time = Fit(rig.pack.Get(key), e, state.duration);
                return key;
            }
            if (!busy || _actor.Hold.Value.kind != HoldKind.None) return null;
            string standing = null; float span = state.duration;
            switch (state.kind)
            {
                // The host ends emotes and shelf searches as soon as the player moves, so they are always full-body here;
                // reactions and the stagger can happen on the run and drop to the upper body then.
                case BodyActionKind.Emote: standing = EmoteClipKey((EmoteId)state.variant); break;
                case BodyActionKind.Search: if (state.variant == (byte)SearchKind.Shelf) standing = "store_search_high"; break;
                // Kneeling beside a downed teammate; bent over the desk ripping up a teammate's contract.
                case BodyActionKind.DealHelp: standing = "deal_kneel"; break;
                case BodyActionKind.DealFree: standing = "interact_pickup"; break;
                case BodyActionKind.Reaction: if (!_moving) standing = state.variant == (byte)ReactionKind.Fear ? "react_fear" : "react_disappointed"; break;
                case BodyActionKind.OilStumble: if (!_moving) { standing = "oil_stumble_back"; span = state.duration * (rig.pack.Get("oil_stumble_back")?.duration ?? 1) / MechanicsRules.StumbleClipSeconds; } break;
            }
            if (standing == null || rig.pack.Get(standing) == null) return null;
            _blendOverride = .2f;
            time = Fit(rig.pack.Get(standing), e, span);
            return standing;
        }

        // Swimming: sinks the posed body into the pool (presentation only) so a treading head, or a stroking back, sits at
        // the waterline. The sink follows its target slowly so the clips keep their own bob, and the feet never go
        // through the sloping pool floor. Sinking in and climbing out blend over SwimRules.BlendSeconds.
        private float _swimWeight, _swimSink, _swimStroke;
        private Transform _swimHead;
        public float SwimSink => _swimSink * Mathf.SmoothStep(0, 1, _swimWeight);

        private void SinkIntoWater(Rig rig, float dt)
        {
            // Climbing out: hold the sink the swimmer had and let it go with the haul's progress, so the body rises out of the
            // water with the pull-up (the capsule's lift plus this release add up to the swim_out clip's own rise).
            if (_vaultWasActive && _vaultFromWater && _swimSink > 0f)
            {
                float progress = Mathf.Clamp01(_vaultTime / SwimRules.HaulOutSeconds);
                _swimWeight = Mathf.Min(_swimWeight, 1f - progress);
                if (_swimWeight > 0f && rig.binding.pelvis != null) rig.binding.pelvis.position += Vector3.down * SwimSink;
                return;
            }
            var water = _actor.IsSwimming ? SwimWater.At(_actor.transform.position) : null;
            _swimWeight = Mathf.MoveTowards(_swimWeight, water != null ? 1f : 0f, dt / SwimRules.BlendSeconds);
            if (_swimWeight <= 0f) { _swimSink = 0; return; }
            var pelvis = rig.binding.pelvis;
            if (water != null)
            {
                if (_swimHead == null || !_swimHead.IsChildOf(rig.root.transform))
                    foreach (var bone in rig.binding.bones) if (bone != null && bone.name == "head") { _swimHead = bone; break; }
                bool stroking = _cur != null && _cur.key == "swim";
                _swimStroke = Mathf.MoveTowards(_swimStroke, stroking ? 1f : 0f, dt / .25f);
                if (_swimHead != null && _swimStroke > 0f)
                {
                    // Level the stroke: turn the whole posed body about the pelvis so the head rides just above it.
                    float level = SwimRules.LevelCorrection(_swimHead.position - pelvis.position, _actor.transform.forward) * _swimStroke * _swimWeight;
                    pelvis.rotation = Quaternion.AngleAxis(-level, _actor.transform.right) * pelvis.rotation;
                }
                float headY = _swimHead != null ? _swimHead.position.y : pelvis.position.y + .5f;
                float wanted = Mathf.Lerp(SwimRules.WantedSink(false, pelvis.position.y, headY, water.waterline),
                    SwimRules.WantedSink(true, pelvis.position.y, headY, water.waterline), _swimStroke);
                wanted = SwimRules.ClampToFloor(wanted, pelvis.position.y, water.FloorAt(_actor.transform.position));
                _swimSink = _swimSink <= 0f ? wanted : Mathf.Lerp(_swimSink, wanted, 1 - Mathf.Exp(-SwimRules.SinkFollow * dt));
            }
            pelvis.position += Vector3.down * SwimSink;
            if (water != null) KeepFeetUnder(rig, water.waterline, _swimWeight);
        }

        // The stroke's kick lifts the heels to the surface. The shins under them can't be seen through the water (the shader
        // has no depth texture), so a heel that broke the surface read as a loose hand floating behind the swimmer: swing the
        // thigh until the foot is back under (2026-11-09).
        private readonly Transform[] _swimLegs = new Transform[4];   // thigh_l, foot_l, thigh_r, foot_r

        private void KeepFeetUnder(Rig rig, float waterline, float weight)
        {
            if (_swimLegs[0] == null || !_swimLegs[0].IsChildOf(rig.root.transform))
                foreach (var bone in rig.binding.bones)
                {
                    if (bone == null) continue;
                    int at = bone.name == "thigh_l" ? 0 : bone.name == "foot_l" ? 1 : bone.name == "thigh_r" ? 2 : bone.name == "foot_r" ? 3 : -1;
                    if (at >= 0) _swimLegs[at] = bone;
                }
            float under = waterline - SwimRules.FeetBelowWater;
            for (int s = 0; s < 4; s += 2)
            {
                Transform thigh = _swimLegs[s], foot = _swimLegs[s + 1];
                if (thigh == null || foot == null) continue;
                float excess = foot.position.y - under;
                if (excess <= 0f) continue;
                Vector3 leg = foot.position - thigh.position;
                thigh.rotation = Quaternion.FromToRotation(leg, leg + Vector3.down * (excess * weight)) * thigh.rotation;
            }
        }

        // Electric scooter deck elevation: smoothly lifts the standing rider's feet onto the 16.5 cm deck mat.
        private float _scooterLiftWeight;

        private void LiftOntoScooter(Rig rig, float dt)
        {
            _scooterLiftWeight = Mathf.MoveTowards(_scooterLiftWeight, _actor.IsRidingScooter ? 1f : 0f, dt / 0.14f);
            if (_scooterLiftWeight <= 0.001f || rig.binding.pelvis == null) return;
            float lift = ElectricScooterRules.DeckTopHeight * Mathf.SmoothStep(0f, 1f, _scooterLiftWeight) * _baseWeight;
            rig.binding.pelvis.position += Vector3.up * lift;
        }

        // Moves the posed pelvis onto the seat's authored pelvis target (presentation only): fully while seated or
        // sipping, phased in as the sit-down lands and out as the stand-up lifts off.
        private void AlignPelvisToSeat(Rig rig)
        {
            SeatAlignment = 0;
            if (_actor.Hold.Value.kind != HoldKind.Seat || rig.binding.pelvis == null || _cur == null) return;
            var seat = ProjectHollywood.Interaction.SeatInteractable.ById(_actor.Hold.Value.id);
            if (seat == null) return;
            float t = _actor.BodyActionBusy ? _actor.BodyActionElapsed / Mathf.Max(.01f, _actor.BodyAction.Value.duration) : 1;
            float weight = _cur.key == "seat_enter" ? Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.45f, .85f, t))
                : _cur.key == "seat_exit" ? 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.1f, .5f, t))
                : _cur.key == "seat_idle" || _cur.key == "seat_drink" ? 1 : 0;
            weight *= _baseWeight;
            if (weight <= 0.001f) return;
            Vector3 delta = Vector3.ClampMagnitude(seat.PelvisTarget - rig.binding.pelvis.position, .35f) * weight;
            rig.binding.pelvis.position += delta;
            SeatAlignment = delta.magnitude;
        }

        private void ApplyUpper(Rig rig, string key, float time, float weight)
        {
            var clip = rig.pack.Get(key);
            if (clip == null || weight <= 0.001f) return;
            rig.pack.Sample(clip, time, rig.layer, out _);
            rig.binding.Apply(rig.layer, weight, rig.binding.upperWeight);
            MechanicsLayerKey = key;
        }

        // Upper-body mechanic layers over locomotion: carrying a carton, pushing the cart (legs keep walking), a
        // standing sip, patting pockets, and emotes/reactions caught while moving.
        private void ApplyMechanicsLayers(Rig rig, float dt)
        {
            var hold = _actor.Hold.Value.kind; var state = _actor.BodyAction.Value; bool busy = _actor.BodyActionBusy; float e = _actor.BodyActionElapsed;

            // A carton, or (Diddy) a guest carried in his arms.
            _carryWeight = Mathf.MoveTowards(_carryWeight, hold == HoldKind.Carton || _actor.IsCarryingGuest ? 1 : 0, dt / .2f);
            if (_carryWeight > 0.001f) { _carryTime += dt; ApplyUpper(rig, "store_carry", _carryTime, Mathf.SmoothStep(0, 1, _carryWeight)); }
            else _carryTime = 0;

            bool pushing = hold == HoldKind.Cart;
            _pushWeight = Mathf.MoveTowards(_pushWeight, pushing ? 1 : 0, dt / .25f);
            if (pushing && busy && state.kind == BodyActionKind.PushEnter)
                ApplyUpper(rig, "store_push_enter", Fit(rig.pack.Get("store_push_enter"), e, state.duration), Mathf.SmoothStep(0, 1, Mathf.Clamp01(e / .2f)));
            else if (pushing && busy && state.kind == BodyActionKind.PushExit)
                ApplyUpper(rig, "store_push_exit", Fit(rig.pack.Get("store_push_exit"), e, state.duration), 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.6f, 1f, e / Mathf.Max(.01f, state.duration))));
            else if (_pushWeight > 0.001f)
            {
                var loop = rig.pack.Get("store_push_loop");
                float rate = loop != null && loop.nominalSpeed > .05f ? Mathf.Clamp(_speed / loop.nominalSpeed, .25f, 2.5f) : 1;
                _pushTime += dt * rate;
                ApplyUpper(rig, "store_push_loop", _pushTime, Mathf.SmoothStep(0, 1, _pushWeight));
            }
            else _pushTime = 0;

            if (!busy || hold == HoldKind.Seat) return;
            float fade = Mathf.SmoothStep(0, 1, Mathf.Clamp01(Mathf.Min(e / .15f, (state.duration - e) / .3f)));
            switch (state.kind)
            {
                case BodyActionKind.Drink:
                    ApplyUpper(rig, "interact_heal", Fit(rig.pack.Get("interact_heal"), e, state.duration), fade); break;
                case BodyActionKind.Search when state.variant == (byte)SearchKind.Pockets:
                    ApplyUpper(rig, "store_search_pockets", Fit(rig.pack.Get("store_search_pockets"), e, state.duration), fade); break;
                case BodyActionKind.Reaction when _moving:
                    ApplyUpper(rig, state.variant == (byte)ReactionKind.Fear ? "react_fear" : "react_disappointed",
                        Fit(rig.pack.Get(state.variant == (byte)ReactionKind.Fear ? "react_fear" : "react_disappointed"), e, state.duration), fade * .85f); break;
                case BodyActionKind.OilStumble when _moving:
                    var stumble = rig.pack.Get("oil_stumble_back");
                    if (stumble != null) ApplyUpper(rig, "oil_stumble_back", Mathf.Min(MechanicsRules.StumbleClipSeconds, e / Mathf.Max(.01f, state.duration) * MechanicsRules.StumbleClipSeconds), fade); break;
            }
        }
    }
}
