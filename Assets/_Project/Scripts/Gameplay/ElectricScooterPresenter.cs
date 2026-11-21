using ProjectHollywood.Audio;
using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// World presenter for the Blender-authored commercial rental Electric Scooter on every peer.
    /// Loads Resources/Vehicles/RentalElectricScooter, follows the rider smoothly when ridden (preserving
    /// exact GLB wheel/stem axes, pitching smoothly on house porches & stairs, turning handlebars into
    /// corners, folding the kickstand cleanly back underneath the deck, locking both rider hands onto
    /// the moving grips with TwoBoneIK, shining headlight & dynamic brake light, and synthesizing
    /// realistic brushless electric hub-motor whir + metallic thumb bell).
    /// </summary>
    [DefaultExecutionOrder(205)]
    public sealed class ElectricScooterPresenter : MonoBehaviour
    {
        public static ElectricScooterPresenter Active { get; private set; }

        private GameObject _root;
        private Transform _visual;
        private Transform _steeringAssembly;
        private Transform _frontWheel;
        private Transform _rearWheel;
        private Transform _kickstand;
        private Transform _gripLeftTarget;
        private Transform _gripRightTarget;

        private Quaternion _steerBaseRot = Quaternion.identity;
        private Quaternion _frontWheelBaseRot = Quaternion.identity;
        private Quaternion _rearWheelBaseRot = Quaternion.identity;
        private Quaternion _kickstandBaseRot = Quaternion.identity;

        private Light _headlight;
        private Light _taillight;
        private Light _beaconLight;
        private Transform _contactShadow;
        private BoxCollider _interactTrigger;
        private ElectricScooterInteractable _interactable;
        private AudioSource _motorAudio;

        private Vector3 _lastPos;
        private float _lastYaw;
        private bool _haveLast;
        private Vector3 _prevFixedPos;
        private Vector3 _currFixedPos;
        private float _prevFixedYaw;
        private float _currFixedYaw;
        private float _lastFixedStepTime = -1f;
        private float _lastSampledFixedTime = -1f;
        private bool _haveFixed;
        private float _physForwardSpeed;
        private float _physLateralSpeed;
        private float _physVertSpeed;
        private float _physYawRate;
        private float _frontWheelY;
        private float _rearWheelY;
        private bool _haveWheelY;
        private bool _isJumpAirborne;
        private float _smoothedJumpLift;
        private float _smoothedSpeed;
        private float _prevSmoothedSpeed;
        private float _smoothedAccel;
        private float _lastVertSpeed;
        private float _bouncePos;
        private float _bounceVel;
        private float _kickPushTimer;
        private float _kickPushCooldown;
        private float _throttlePress;
        private float _brakePull;
        private float _airborneBlend;
        private float _steerAngle;
        private float _wheelAngle;
        private float _leanAngle;
        private float _pitchAngle;
        private float _headingOffset;
        private float _kickstandFold;
        private float _ikBlend;
        private bool _wasRidden;
        private const float KickPushDuration = 0.76f;
        private const float WheelHalfBase = 0.46f;
        private const float TireContactSink = 0.005f;

        private readonly ElectricScooterPose.BoneGuard _boneGuard = new ElectricScooterPose.BoneGuard();
        private static readonly RaycastHit[] _groundHits = new RaycastHit[16];
        private static Material _contactShadowMat;

        private static AudioClip _motorClip;
        private static AudioClip _bellClip;

        public Vector3 WorldPosition => _root != null ? _root.transform.position : Vector3.zero;
        public float WorldYaw => _root != null ? _root.transform.eulerAngles.y : 0f;
        public float FrontWheelGroundGap { get; private set; }
        public float RearWheelGroundGap { get; private set; }
        public bool IsShown => _root != null && _root.activeSelf;

        private void OnEnable() => Active = this;

        private void OnDisable()
        {
            if (Active == this) Active = null;
            if (_motorAudio != null) _motorAudio.Stop();
        }

        private void OnDestroy()
        {
            if (Active == this) Active = null;
            if (_root != null) Destroy(_root);
        }

        private void FixedUpdate()
        {
            var match = MatchStateNetwork.Instance;
            if (match == null || !match.IsSpawned || !match.ElectricScooter.Value.active)
            {
                _haveFixed = false;
                return;
            }

            var state = match.ElectricScooter.Value;
            var rider = state.IsRidden ? match.CurrentScooterRider() : null;
            bool ridden = rider != null && rider.IsAlive.Value && !rider.IsHidden.Value;
            if (!ridden)
            {
                _haveFixed = false;
                _physForwardSpeed = 0f;
                _physLateralSpeed = 0f;
                _physVertSpeed = 0f;
                _physYawRate = 0f;
                return;
            }

            float yaw = rider.transform.eulerAngles.y;
            Vector3 pos = rider.transform.position + Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * ElectricScooterRules.RiderForwardOffset;
            float fdt = Mathf.Max(0.0001f, Time.fixedDeltaTime);

            if (_haveFixed)
            {
                Vector3 rawDelta = pos - _currFixedPos;
                Vector3 planar = new Vector3(rawDelta.x, 0f, rawDelta.z);
                if (planar.sqrMagnitude < 4f && Mathf.Abs(rawDelta.y) < 0.60f)
                {
                    _prevFixedPos = _currFixedPos;
                    _prevFixedYaw = _currFixedYaw;
                    Quaternion yawRot = Quaternion.Euler(0f, yaw, 0f);
                    _physForwardSpeed = Vector3.Dot(planar, yawRot * Vector3.forward) / fdt;
                    _physLateralSpeed = Vector3.Dot(planar, yawRot * Vector3.right) / fdt;
                    _physVertSpeed = Mathf.Clamp(rawDelta.y / fdt, -10f, 10f);
                    _physYawRate = Mathf.DeltaAngle(_prevFixedYaw, yaw) / fdt;
                }
                else
                {
                    // Teleport / respawn: snap previous state to current so sub-tick interpolation never streaks.
                    _prevFixedPos = pos;
                    _prevFixedYaw = yaw;
                    _physForwardSpeed = 0f;
                    _physLateralSpeed = 0f;
                    _physVertSpeed = 0f;
                    _physYawRate = 0f;
                    _haveWheelY = false;
                }
            }
            else
            {
                _prevFixedPos = pos;
                _prevFixedYaw = yaw;
                _physForwardSpeed = 0f;
                _physLateralSpeed = 0f;
                _physVertSpeed = 0f;
                _physYawRate = 0f;
                _haveFixed = true;
            }

            _currFixedPos = pos;
            _currFixedYaw = yaw;
            _lastFixedStepTime = Time.fixedTime;
        }

        private void LateUpdate()
        {
            var match = MatchStateNetwork.Instance;
            bool active = match != null && match.IsSpawned && match.ElectricScooter.Value.active;
            if (!active)
            {
                if (_root != null && _root.activeSelf) _root.SetActive(false);
                if (_motorAudio != null && _motorAudio.isPlaying) _motorAudio.Pause();
                _haveLast = false;
                _haveFixed = false;
                _haveWheelY = false;
                _ikBlend = 0f;
                return;
            }

            EnsureBuilt();
            if (!_root.activeSelf) _root.SetActive(true);

            var state = match.ElectricScooter.Value;
            var rider = state.IsRidden ? match.CurrentScooterRider() : null;
            bool ridden = rider != null && rider.IsAlive.Value && !rider.IsHidden.Value;
            bool snapWheelGround = false;
            if (ridden != _wasRidden)
            {
                // Mounting/dismounting snaps scooter to/from rider: clear previous-frame delta so a real kick-push
                // waits for actual throttle acceleration instead of firing at stationary mount.
                _wasRidden = ridden;
                _haveLast = false;
                _haveFixed = false;
                _haveWheelY = false;
                _isJumpAirborne = false;
                snapWheelGround = true;
                _smoothedJumpLift = 0f;
                _smoothedSpeed = 0f;
                _prevSmoothedSpeed = 0f;
                _smoothedAccel = 0f;
                _lastVertSpeed = 0f;
                _bouncePos = 0f;
                _bounceVel = 0f;
                _kickPushTimer = 0f;
                _kickPushCooldown = ridden ? 0.08f : 0f;
            }

            float dt = Mathf.Clamp(Time.deltaTime, 0.0001f, 0.08f);
            Vector3 targetPos;
            float baseYaw;

            if (ridden)
            {
                float rawYaw = rider.transform.eulerAngles.y;
                Vector3 rawPos = rider.transform.position + Quaternion.Euler(0f, rawYaw, 0f) * Vector3.forward * ElectricScooterRules.RiderForwardOffset;
                if (_haveFixed && (rawPos - _currFixedPos).sqrMagnitude < 0.04f)
                {
                    float fdt = Mathf.Max(0.0001f, Time.fixedDeltaTime);
                    float alpha = Mathf.Clamp01((Time.time - _lastFixedStepTime) / fdt);
                    targetPos = Vector3.Lerp(_prevFixedPos, _currFixedPos, alpha);
                    baseYaw = Mathf.LerpAngle(_prevFixedYaw, _currFixedYaw, alpha);
                }
                else
                {
                    // Direct transform fallback (e.g. immediately after an Update-phase teleport).
                    targetPos = rawPos;
                    baseYaw = rawYaw;
                    _prevFixedPos = _currFixedPos = rawPos;
                    _prevFixedYaw = _currFixedYaw = rawYaw;
                    snapWheelGround = true;
                }
            }
            else
            {
                targetPos = state.position;
                baseYaw = state.yaw;
            }

            // Use true physics-tick kinematics whenever FixedUpdate is driving the rider so 50 Hz vs 30/60/144 Hz
            // frame cadences never introduce 1x/2x/0x velocity or acceleration jitter!
            float forwardSpeed = 0f;
            float lateralSpeed = 0f;
            float vertSpeed = 0f;
            float yawRate = 0f;
            if (ridden && _haveFixed)
            {
                forwardSpeed = _physForwardSpeed;
                lateralSpeed = _physLateralSpeed;
                vertSpeed = _physVertSpeed;
                yawRate = _physYawRate;
            }
            else if (_haveLast)
            {
                Vector3 rawDelta = targetPos - _lastPos;
                Vector3 delta = new Vector3(rawDelta.x, 0f, rawDelta.z);
                if (delta.sqrMagnitude < 9f)
                {
                    Quaternion yawRot = Quaternion.Euler(0f, baseYaw, 0f);
                    forwardSpeed = Vector3.Dot(delta, yawRot * Vector3.forward) / dt;
                    lateralSpeed = Vector3.Dot(delta, yawRot * Vector3.right) / dt;
                    vertSpeed = Mathf.Clamp(rawDelta.y / dt, -10f, 10f);
                }
                yawRate = Mathf.DeltaAngle(_lastYaw, baseYaw) / dt;
            }
            if (_haveLast && (targetPos - _lastPos).sqrMagnitude > 9f) snapWheelGround = true;
            _lastPos = targetPos;
            _lastYaw = baseYaw;
            _haveLast = true;

            bool newFixedSample = _lastFixedStepTime != _lastSampledFixedTime;
            _lastSampledFixedTime = _lastFixedStepTime;

            if (!ridden || newFixedSample)
            {
                float sampleDt = (ridden && _haveFixed) ? Mathf.Max(dt, Time.fixedDeltaTime) : dt;
                _prevSmoothedSpeed = _smoothedSpeed;
                _smoothedSpeed = Mathf.Lerp(_smoothedSpeed, forwardSpeed, 1f - Mathf.Exp(-14f * sampleDt));
                float rawAccel = Mathf.Clamp((_smoothedSpeed - _prevSmoothedSpeed) / sampleDt, -10f, 10f);
                _smoothedAccel = Mathf.Lerp(_smoothedAccel, rawAccel, 1f - Mathf.Exp(-10f * sampleDt));

                float dv = vertSpeed - _lastVertSpeed;
                _lastVertSpeed = vertSpeed;
                if (ridden && Mathf.Abs(dv) > 1.35f)
                {
                    _bounceVel += Mathf.Clamp(dv * 0.035f, -0.22f, 0.28f);
                }
            }
            // Over-damped suspension spring: smooth single knee absorption on stair landings with zero oscillation.
            const float springK = 70f;
            const float springDamp = 18.5f;
            _bounceVel += (-springK * _bouncePos - springDamp * _bounceVel) * dt;
            _bouncePos = Mathf.Clamp(_bouncePos + _bounceVel * dt, -0.012f, 0.032f);

            float visualYaw = baseYaw;
            _headingOffset = 0f;

            // Steering angle and athletic cornering lean smoothed cleanly from physics yaw rate.
            float wantedSteer = ridden
                ? Mathf.Clamp(yawRate * 0.14f, -ElectricScooterRules.MaxSteerDegrees, ElectricScooterRules.MaxSteerDegrees)
                : 0f;
            _steerAngle = Mathf.Lerp(_steerAngle, wantedSteer, 1f - Mathf.Exp(-12f * dt));

            float wantedLean = ridden && Mathf.Abs(_smoothedSpeed) > 1.1f
                ? Mathf.Clamp(-yawRate * 0.062f, -10f, 10f)
                : 0f;
            _leanAngle = Mathf.Lerp(_leanAngle, wantedLean, 1f - Mathf.Exp(-10f * dt));

            // Two-wheel ground contact solver: locks BOTH front and rear tires directly to the ground/stairs/sidewalk
            // beneath them (eliminating CharacterController.skinWidth hover and stair-descent capsule overhang!).
            ResolveWheelGrounding(ref targetPos, visualYaw, rider, ridden, dt, snapWheelGround, out bool deckGrounded);
            _airborneBlend = Mathf.MoveTowards(_airborneBlend, ridden && !deckGrounded ? 1f : 0f, dt / 0.12f);

            // Trigger authentic back-foot kick-push launch when taking off from near-standstill on dry level ground!
            if (_kickPushCooldown > 0f) _kickPushCooldown -= dt;
            if (!ridden)
            {
                _kickPushTimer = 0f;
                _kickPushCooldown = 0f;
                _bouncePos = 0f;
                _bounceVel = 0f;
            }
            else if (_kickPushTimer > 0f)
            {
                _kickPushTimer = Mathf.Max(0f, _kickPushTimer - dt);
            }
            else if (_kickPushCooldown <= 0f && deckGrounded && Mathf.Abs(_pitchAngle) < 8f &&
                     _prevSmoothedSpeed < 1.15f && forwardSpeed > 1.35f)
            {
                _kickPushTimer = KickPushDuration;
                _kickPushCooldown = 2.8f;
            }
            float kickPushPhase = _kickPushTimer > 0f ? 1f - (_kickPushTimer / KickPushDuration) : 0f;

            // Smooth throttle thumb press & brake lever finger reach states.
            bool underThrottle = ridden && state.HasCharge && _smoothedSpeed > 0.55f && _smoothedAccel > -1.8f;
            bool brakingNow = ridden && (_smoothedSpeed < -0.2f || _smoothedAccel < -2.4f);
            _throttlePress = Mathf.MoveTowards(_throttlePress, underThrottle ? 1f : 0f, dt / 0.14f);
            _brakePull = Mathf.MoveTowards(_brakePull, brakingNow ? 1f : 0f, dt / 0.12f);

            _root.transform.SetPositionAndRotation(
                targetPos,
                Quaternion.Euler(_pitchAngle, visualYaw, _leanAngle));

            // Spin 10-inch front & rear wheels proportionally to distance traveled, preserving GLB base rotations!
            if (Mathf.Abs(_smoothedSpeed) > 0.04f)
            {
                float deg = (_smoothedSpeed * dt / ElectricScooterRules.WheelRadius) * Mathf.Rad2Deg;
                _wheelAngle = (_wheelAngle + deg) % 360f;
            }
            if (_frontWheel != null) _frontWheel.localRotation = _frontWheelBaseRot * Quaternion.Euler(_wheelAngle, 0f, 0f);
            if (_rearWheel != null) _rearWheel.localRotation = _rearWheelBaseRot * Quaternion.Euler(_wheelAngle, 0f, 0f);

            // Turn steering assembly cleanly around its slanted local Y axis.
            if (_steeringAssembly != null)
            {
                _steeringAssembly.localRotation = _steerBaseRot * Quaternion.Euler(0f, _steerAngle, 0f);
            }

            // Fold dual-leg commercial kickstand cleanly BACKWARD tucked underneath the rear deck (+78° around +X).
            _kickstandFold = Mathf.MoveTowards(_kickstandFold, ridden ? 1f : 0f, dt * 8f);
            if (_kickstand != null)
            {
                _kickstand.localRotation = _kickstandBaseRot * Quaternion.Euler(78f * _kickstandFold, 0f, 0f);
            }

            // Apply single-source-of-truth dynamic scooter riding animations + pronated handlebar finger grip!
            _ikBlend = Mathf.MoveTowards(_ikBlend, ridden ? 1f : 0f, dt / 0.18f);
            if (ridden && _ikBlend > 0.01f)
            {
                var anim = new ElectricScooterPose.AnimState
                {
                    normalizedSpeed = Mathf.Clamp01(Mathf.Abs(_smoothedSpeed) / ElectricScooterRules.RideSpeed),
                    signedSpeed = _smoothedSpeed,
                    accel = _smoothedAccel,
                    steerDegrees = _steerAngle,
                    leanDegrees = _leanAngle,
                    pitchDegrees = _pitchAngle,
                    suspensionDrop = _bouncePos,
                    kickPushPhase = kickPushPhase,
                    throttlePress = _throttlePress,
                    brakePull = _brakePull,
                    airborne = _airborneBlend,
                    time = Time.time,
                };
                ElectricScooterPose.Apply(
                    rider.survivorVisualRoot,
                    rider.transform,
                    _root.transform,
                    _gripLeftTarget,
                    _gripRightTarget,
                    in anim,
                    Mathf.SmoothStep(0f, 1f, _ikBlend),
                    _boneGuard);
            }
            _boneGuard.Remember();

            // Non-blocking trigger collider only active while parked.
            if (_interactTrigger != null && _interactTrigger.enabled == ridden)
            {
                _interactTrigger.enabled = !ridden;
            }

            // Lights: bright front headlight + dynamic rear taillight when ridden; battery-coded finder glow when parked.
            if (_headlight != null)
            {
                _headlight.enabled = ridden && state.HasCharge;
            }
            if (_taillight != null)
            {
                _taillight.enabled = ridden && state.HasCharge;
                if (_taillight.enabled)
                {
                    bool braking = _smoothedSpeed < -0.2f || (_prevSmoothedSpeed - _smoothedSpeed) / dt > 4.5f;
                    _taillight.intensity = braking ? 2.6f : 1.0f;
                }
            }
            if (_beaconLight != null)
            {
                _beaconLight.enabled = !ridden;
                if (!ridden)
                {
                    float bat = state.battery;
                    if (!state.HasCharge)
                    {
                        _beaconLight.color = new Color(0.95f, 0.14f, 0.10f);
                        _beaconLight.intensity = 0.65f;
                    }
                    else if (bat <= ElectricScooterRules.LowBatteryThreshold)
                    {
                        _beaconLight.color = new Color(0.98f, 0.56f, 0.12f);
                        _beaconLight.intensity = 1.2f + 0.6f * Mathf.Sin(Time.time * 6.0f);
                    }
                    else
                    {
                        _beaconLight.color = new Color(0.16f, 0.94f, 0.34f);
                        _beaconLight.intensity = 1.55f + 0.45f * Mathf.Sin(Time.time * 2.8f);
                    }
                }
            }

            UpdateMotorAudio(ridden && state.HasCharge, Mathf.Abs(_smoothedSpeed), dt);
        }

        private void ResolveWheelGrounding(
            ref Vector3 centre,
            float yaw,
            NetworkPlayerCharacter rider,
            bool ridden,
            float dt,
            bool snapImmediate,
            out bool isGrounded)
        {
            Transform ignoreRider = rider != null ? rider.transform : null;
            Vector3 fwd = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            float refY = ignoreRider != null ? ignoreRider.position.y : centre.y;
            float footY = ridden && ignoreRider != null ? refY - 0.08f : centre.y;
            bool jumpAirborne = ridden && rider != null && rider.IsScooterJumpAirborne;

            Vector3 frontProbe = new Vector3(centre.x + fwd.x * WheelHalfBase, refY, centre.z + fwd.z * WheelHalfBase);
            Vector3 rearProbe = new Vector3(centre.x - fwd.x * WheelHalfBase, refY, centre.z - fwd.z * WheelHalfBase);
            Vector3 midProbe = new Vector3(centre.x, refY, centre.z);

            if (!TrySampleGroundY(midProbe, fwd, ignoreRider, out float cy))
                cy = footY;
            if (ridden && !jumpAirborne)
                cy = Mathf.Clamp(cy, footY - 0.24f, footY + 0.24f);

            if (!TrySampleGroundY(frontProbe, fwd, ignoreRider, out float fy))
                fy = cy;
            if (!TrySampleGroundY(rearProbe, fwd, ignoreRider, out float ry))
                ry = cy;

            // Clamp maximum plausible height delta across the 0.92m wheelbase so a probe over a porch edge never drops to sub-porch dirt.
            const float maxHalfBaseDiff = 0.26f;
            const float maxWheelDiff = 0.48f;
            if (ridden && !jumpAirborne)
            {
                fy = Mathf.Clamp(fy, cy - maxHalfBaseDiff, cy + maxHalfBaseDiff);
                ry = Mathf.Clamp(ry, cy - maxHalfBaseDiff, cy + maxHalfBaseDiff);
            }
            if (fy < ry - maxWheelDiff) fy = ry - maxWheelDiff;
            else if (ry < fy - maxWheelDiff) ry = fy - maxWheelDiff;

            if (snapImmediate || !_haveWheelY || Mathf.Abs(fy - _frontWheelY) > 0.55f || Mathf.Abs(ry - _rearWheelY) > 0.55f)
            {
                _frontWheelY = fy;
                _rearWheelY = ry;
                _haveWheelY = true;
            }
            else
            {
                // On streets, sidewalks, porches, slopes, or whenever both wheels have landed on a level surface
                // (|fy - ry| < 0.03f), lock 1:1 to exact ground surface with zero lag.
                // On discrete stair risers while spanning two steps, roll smoothly across the step nosing.
                bool flatLanding = Mathf.Abs(fy - ry) < 0.03f;
                _frontWheelY = (flatLanding || Mathf.Abs(fy - _frontWheelY) <= 0.04f)
                    ? fy
                    : Mathf.Lerp(_frontWheelY, fy, 1f - Mathf.Exp(-42f * dt));
                _rearWheelY = (flatLanding || Mathf.Abs(ry - _rearWheelY) <= 0.04f)
                    ? ry
                    : Mathf.Lerp(_rearWheelY, ry, 1f - Mathf.Exp(-42f * dt));
            }

            // Use exact arcsin (since a rotated rigid wheelbase of length 2*WheelHalfBase has vertical delta = 2*WheelHalfBase*sin(-pitch))
            // so BOTH front and rear wheels sit flush on _frontWheelY and _rearWheelY even on steep 30° porch stairs!
            float dy = Mathf.Clamp(_frontWheelY - _rearWheelY, -maxWheelDiff, maxWheelDiff);
            float sinTarget = Mathf.Clamp(dy / (WheelHalfBase * 2f), -0.559f, 0.559f);
            _pitchAngle = -Mathf.Asin(sinTarget) * Mathf.Rad2Deg;

            float wheelMidY = 0.5f * (_frontWheelY + _rearWheelY) - TireContactSink;

            if (ridden && ignoreRider != null)
            {
                _isJumpAirborne = jumpAirborne;
                float highestGround = Mathf.Max(fy, Mathf.Max(cy, ry));
                float rawJump = jumpAirborne ? Mathf.Max(0f, footY - highestGround) : 0f;
                _smoothedJumpLift = jumpAirborne
                    ? Mathf.MoveTowards(_smoothedJumpLift, rawJump, dt * 10f)
                    : Mathf.MoveTowards(_smoothedJumpLift, 0f, dt * 14f);
                centre.y = wheelMidY + _smoothedJumpLift;
                isGrounded = !jumpAirborne && _smoothedJumpLift < 0.02f;
            }
            else
            {
                _isJumpAirborne = false;
                _smoothedJumpLift = 0f;
                centre.y = wheelMidY;
                isGrounded = true;
            }

            // Compute wheel-to-ground gap: on flat/sloped ground (|fy - ry| < 0.03f) compare against raw raycast ground fy/ry;
            // on stair steps compare against the rolling step plane _frontWheelY/_rearWheelY.
            float pitchRad = _pitchAngle * Mathf.Deg2Rad;
            float sinP = Mathf.Sin(pitchRad);
            float worldFrontTireBottom = centre.y - WheelHalfBase * sinP;
            float worldRearTireBottom = centre.y + WheelHalfBase * sinP;
            bool levelPatch = Mathf.Abs(fy - ry) < 0.03f;
            FrontWheelGroundGap = worldFrontTireBottom - (levelPatch ? fy : _frontWheelY);
            RearWheelGroundGap = worldRearTireBottom - (levelPatch ? ry : _rearWheelY);
        }

        private static bool TrySampleGroundY(Vector3 point, Vector3 fwd, Transform ignoreRider, out float groundY)
        {
            // Sample directly beneath the wheel axle center first so descending stair edges never hold the wheel
            // up via a trailing-edge ray; fall back to +/-3 cm along the tire footprint only if the center ray hits a seam.
            if (TryRaycastSingleGroundY(point, ignoreRider, out groundY))
                return true;
            if (TryRaycastSingleGroundY(point + fwd * 0.03f, ignoreRider, out groundY))
                return true;
            if (TryRaycastSingleGroundY(point - fwd * 0.03f, ignoreRider, out groundY))
                return true;
            groundY = point.y;
            return false;
        }

        private static bool TryRaycastSingleGroundY(Vector3 point, Transform ignoreRider, out float groundY)
        {
            int count = Physics.RaycastNonAlloc(point + Vector3.up * 0.58f, Vector3.down, _groundHits, 1.35f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float maxAllowedY = point.y + 0.46f;
            float bestY = float.MinValue;
            float bestVisibleY = float.MinValue;
            bool bestIsHiddenTread = false;
            groundY = point.y;
            for (int i = 0; i < count; i++)
            {
                var hit = _groundHits[i];
                if (hit.collider == null || hit.distance <= 0.001f || hit.normal.y < 0.45f) continue;
                if (hit.point.y > maxAllowedY) continue;
                if (hit.collider.TryGetComponent<SwimWater>(out _)) continue;
                if (ignoreRider != null && hit.transform.IsChildOf(ignoreRider)) continue;
                if (hit.collider.GetComponentInParent<NetworkPlayerCharacter>() != null) continue;
                if (hit.collider.GetComponentInParent<DoorInteractable>() != null) continue;

                float hy = hit.point.y;
                var mr = hit.collider.GetComponent<MeshRenderer>();
                bool hiddenTread = hit.collider.name == "Accessible doorway tread" && (mr == null || !mr.enabled);
                if (hy > bestY)
                {
                    bestY = hy;
                    bestIsHiddenTread = hiddenTread;
                }
                if (!hiddenTread && hy > bestVisibleY)
                {
                    bestVisibleY = hy;
                }
            }
            if (bestY == float.MinValue) return false;
            // Inside brick front porches, an unrendered "Accessible doorway tread" landing slab sits 4 cm proud of
            // the visible PORCH/Porch floor collider right below it: snap to the visible porch floor when within 6.5 cm.
            if (bestIsHiddenTread && bestVisibleY > float.MinValue && (bestY - bestVisibleY) <= 0.065f)
            {
                groundY = bestVisibleY;
            }
            else
            {
                groundY = bestY;
            }
            return true;
        }

        private void EnsureBuilt()
        {
            if (_root != null) return;
            _root = new GameObject("ElectricScooterWorld");
            _root.transform.SetParent(transform, false);

            var prefab = Resources.Load<GameObject>(ElectricScooterRules.VisualResourcePath);
            if (prefab != null)
            {
                var inst = Instantiate(prefab, _root.transform);
                inst.name = "ScooterVisual";
                inst.transform.localPosition = Vector3.zero;
                inst.transform.localRotation = Quaternion.identity;
                inst.transform.localScale = Vector3.one;
                if (Application.isMobilePlatform)
                {
                    foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
                        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
                _visual = inst.transform;
                BindRigNodes(_visual);
            }
            else
            {
                _visual = BuildFallbackVisual(_root.transform);
            }

            // Lightweight non-blocking trigger collider for IInteractable prompt + InteractionHighlight glow.
            _interactTrigger = _root.AddComponent<BoxCollider>();
            _interactTrigger.isTrigger = true;
            _interactTrigger.center = new Vector3(0f, 0.62f, 0f);
            _interactTrigger.size = new Vector3(0.68f, 1.24f, 1.26f);

            _interactable = _root.AddComponent<ElectricScooterInteractable>();

            // Lights (skip in headless batchmode or mobile shadow budget).
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null && !Application.isMobilePlatform)
            {
                Transform hlParent = _steeringAssembly != null ? _steeringAssembly : _root.transform;
                var hlGo = new GameObject("ScooterHeadlight");
                hlGo.transform.SetParent(hlParent, false);
                hlGo.transform.position = _root.transform.TransformPoint(new Vector3(0f, 1.18f, 0.24f));
                hlGo.transform.rotation = _root.transform.rotation * Quaternion.Euler(9f, 0f, 0f);
                _headlight = hlGo.AddComponent<Light>();
                _headlight.type = LightType.Spot;
                _headlight.spotAngle = 58f;
                _headlight.innerSpotAngle = 28f;
                _headlight.range = 20f;
                _headlight.intensity = 5.0f;
                _headlight.color = new Color(0.92f, 0.98f, 1f);
                _headlight.shadows = LightShadows.None;
                _headlight.enabled = false;

                var tlGo = new GameObject("ScooterTaillightGlow");
                tlGo.transform.SetParent(_root.transform, false);
                tlGo.transform.localPosition = new Vector3(0f, 0.24f, -0.62f);
                tlGo.transform.localRotation = Quaternion.Euler(24f, 180f, 0f);
                _taillight = tlGo.AddComponent<Light>();
                _taillight.type = LightType.Spot;
                _taillight.spotAngle = 82f;
                _taillight.innerSpotAngle = 38f;
                _taillight.range = 1.85f;
                _taillight.intensity = 0.75f;
                _taillight.color = new Color(1f, 0.08f, 0.04f);
                _taillight.shadows = LightShadows.None;
                _taillight.enabled = false;

                var bGo = new GameObject("ScooterStatusGlow");
                bGo.transform.SetParent(_root.transform, false);
                bGo.transform.localPosition = new Vector3(0f, 0.58f, 0.12f);
                _beaconLight = bGo.AddComponent<Light>();
                _beaconLight.type = LightType.Point;
                _beaconLight.range = 3.6f;
                _beaconLight.intensity = 1.6f;
                _beaconLight.color = new Color(0.16f, 0.94f, 0.34f);
                _beaconLight.shadows = LightShadows.None;

                BuildContactShadow(_root.transform);
            }
        }

        private void BuildContactShadow(Transform parent)
        {
            if (_contactShadowMat == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
                if (shader == null) return;
                const int w = 64, h = 128;
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
                {
                    name = "ScooterContactShadowTex",
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear
                };
                var cols = new Color32[w * h];
                for (int y = 0; y < h; y++)
                {
                    float ny = (y / (float)(h - 1)) * 2f - 1f; // -1 (rear) .. +1 (front)
                    for (int x = 0; x < w; x++)
                    {
                        float nx = (x / (float)(w - 1)) * 2f - 1f; // -1 .. +1
                        // Capsule deck shadow + extra contact darkness directly under front & rear tires (ny ≈ ±0.76)
                        float deckDx = Mathf.Abs(nx) / 0.72f;
                        float deckDy = Mathf.Max(0f, Mathf.Abs(ny) - 0.62f) / 0.36f;
                        float deckDist = Mathf.Sqrt(deckDx * deckDx + deckDy * deckDy);
                        float deckAlpha = Mathf.SmoothStep(1f, 0f, Mathf.Clamp01(deckDist)) * 0.72f;

                        float frontTireDist = Mathf.Sqrt((nx / 0.42f) * (nx / 0.42f) + ((ny - 0.76f) / 0.20f) * ((ny - 0.76f) / 0.20f));
                        float rearTireDist = Mathf.Sqrt((nx / 0.42f) * (nx / 0.42f) + ((ny + 0.76f) / 0.20f) * ((ny + 0.76f) / 0.20f));
                        float tireAlpha = Mathf.Max(
                            Mathf.SmoothStep(1f, 0f, Mathf.Clamp01(frontTireDist)),
                            Mathf.SmoothStep(1f, 0f, Mathf.Clamp01(rearTireDist))) * 0.88f;

                        byte a = (byte)Mathf.RoundToInt(Mathf.Clamp01(Mathf.Max(deckAlpha, tireAlpha)) * 255f);
                        cols[y * w + x] = new Color32(0, 0, 0, a);
                    }
                }
                tex.SetPixels32(cols);
                tex.Apply(false, true);

                _contactShadowMat = new Material(shader) { name = "ScooterContactShadowMat" };
                _contactShadowMat.mainTexture = tex;
                if (_contactShadowMat.HasProperty("_BaseMap")) _contactShadowMat.SetTexture("_BaseMap", tex);
                if (_contactShadowMat.HasProperty("_BaseColor")) _contactShadowMat.SetColor("_BaseColor", Color.white);
                if (_contactShadowMat.HasProperty("_Surface")) _contactShadowMat.SetFloat("_Surface", 1f);
                if (_contactShadowMat.HasProperty("_Blend")) _contactShadowMat.SetFloat("_Blend", 0f);
                if (_contactShadowMat.HasProperty("_SrcBlend")) _contactShadowMat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                if (_contactShadowMat.HasProperty("_DstBlend")) _contactShadowMat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                if (_contactShadowMat.HasProperty("_ZWrite")) _contactShadowMat.SetFloat("_ZWrite", 0f);
                _contactShadowMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                _contactShadowMat.renderQueue = 2990;
            }

            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "ScooterContactShadow";
            Destroy(quad.GetComponent<Collider>());
            quad.transform.SetParent(parent, false);
            quad.transform.localPosition = new Vector3(0f, 0.008f, 0f);
            quad.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            quad.transform.localScale = new Vector3(0.38f, 1.22f, 1f);
            var mr = quad.GetComponent<MeshRenderer>();
            mr.sharedMaterial = _contactShadowMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            _contactShadow = quad.transform;
        }

        private void BindRigNodes(Transform root)
        {
            Vector3 gripA = Vector3.zero, gripB = Vector3.zero;
            bool hasA = false, hasB = false;

            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (_steeringAssembly == null && t.name == "Steering_Assembly")
                {
                    _steeringAssembly = t;
                    _steerBaseRot = t.localRotation;
                }
                else if (_frontWheel == null && t.name == "Wheel_Front")
                {
                    _frontWheel = t;
                    _frontWheelBaseRot = t.localRotation;
                }
                else if (_rearWheel == null && t.name == "Wheel_Rear")
                {
                    _rearWheel = t;
                    _rearWheelBaseRot = t.localRotation;
                }
                else if (_kickstand == null && t.name == "Kickstand_Assembly")
                {
                    _kickstand = t;
                    _kickstandBaseRot = t.localRotation;
                }
                else if (t.name == "Cockpit_Grip_Left")
                {
                    var r = t.GetComponent<Renderer>();
                    if (r != null) { gripA = r.bounds.center; hasA = true; }
                }
                else if (t.name == "Cockpit_Grip_Right")
                {
                    var r = t.GetComponent<Renderer>();
                    if (r != null) { gripB = r.bounds.center; hasB = true; }
                }
            }

            // Create left (-X) and right (+X) bar-aligned handlebar hand-IK targets parented to Steering_Assembly
            // so both hand positions AND curled grip orientations follow live steering turns!
            Transform gripParent = _steeringAssembly != null ? _steeringAssembly : _root.transform;
            Vector3 localLeft = new Vector3(-0.238f, 1.180f, 0.132f);
            Vector3 localRight = new Vector3(0.238f, 1.180f, 0.132f);
            if (hasA && hasB)
            {
                Vector3 aLocal = _root.transform.InverseTransformPoint(gripA);
                Vector3 bLocal = _root.transform.InverseTransformPoint(gripB);
                localLeft = aLocal.x < bLocal.x ? aLocal : bLocal;
                localRight = aLocal.x < bLocal.x ? bLocal : aLocal;
            }

            ElectricScooterPose.ConfigureGripTargets(_root.transform, gripParent, localLeft, localRight,
                out _gripLeftTarget, out _gripRightTarget);
        }

        private static Transform BuildFallbackVisual(Transform parent)
        {
            var root = new GameObject("ScooterFallbackVisual").transform;
            root.SetParent(parent, false);
            var dark = ReceiptWorldPresenter.Mat("ScooterFallbackDark", new Color(0.12f, 0.14f, 0.16f));
            var lime = ReceiptWorldPresenter.Mat("ScooterFallbackLime", new Color(0.14f, 0.86f, 0.28f));
            var white = ReceiptWorldPresenter.Mat("ScooterFallbackWhite", new Color(0.90f, 0.92f, 0.94f));
            ReceiptWorldPresenter.Part(root, "Deck", PrimitiveType.Cube, new Vector3(0f, 0.14f, 0f), new Vector3(0.22f, 0.08f, 0.72f), dark);
            ReceiptWorldPresenter.Part(root, "Battery", PrimitiveType.Cube, new Vector3(0f, 0.24f, 0.26f), new Vector3(0.12f, 0.22f, 0.14f), lime);
            ReceiptWorldPresenter.Part(root, "Stem", PrimitiveType.Cylinder, new Vector3(0f, 0.70f, 0.26f), new Vector3(0.06f, 0.48f, 0.06f), white);
            ReceiptWorldPresenter.Part(root, "Bars", PrimitiveType.Cylinder, new Vector3(0f, 1.16f, 0.16f), new Vector3(0.04f, 0.26f, 0.04f), dark).transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            return root;
        }

        private void UpdateMotorAudio(bool active, float speed, float dt)
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null || !Application.isPlaying) return;
            if (_motorAudio == null && active)
            {
                _motorAudio = _root.AddComponent<AudioSource>();
                _motorAudio.clip = GetMotorClip();
                _motorAudio.loop = true;
                _motorAudio.spatialBlend = 1f;
                _motorAudio.rolloffMode = AudioRolloffMode.Logarithmic;
                _motorAudio.minDistance = 2.5f;
                _motorAudio.maxDistance = 28f;
                _motorAudio.dopplerLevel = 0f;
                _motorAudio.playOnAwake = false;
            }
            if (_motorAudio == null) return;

            float norm = Mathf.Clamp01(speed / ElectricScooterRules.RideSpeed);
            float targetVol = active ? (0.04f + norm * 0.24f) : 0f;
            _motorAudio.volume = Mathf.MoveTowards(_motorAudio.volume, targetVol, dt * 1.8f);
            _motorAudio.pitch = Mathf.Lerp(0.75f, 1.95f, norm);

            if (_motorAudio.volume > 0.002f && !_motorAudio.isPlaying) _motorAudio.Play();
            else if (_motorAudio.volume <= 0.002f && !active && _motorAudio.isPlaying) _motorAudio.Pause();
        }

        public static void PlayBellSfx(Vector3 position)
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null || !Application.isPlaying) return;
            SpatialOneShot.Play(GetBellClip(), position + Vector3.up * 1.1f, 0.55f, 30f, 2f, Random.Range(0.97f, 1.03f),
                AudioRolloffMode.Logarithmic, "Scooter bell");
        }

        private static AudioClip GetMotorClip()
        {
            if (_motorClip != null) return _motorClip;
            const int rate = 22050;
            var samples = new float[rate];
            // Clean futuristic brushless hub-motor harmonic hum (seamless 1s loop).
            for (int i = 0; i < rate; i++)
            {
                float t = i / (float)rate;
                float s = 0.55f * Mathf.Sin(2f * Mathf.PI * 180f * t)
                        + 0.28f * Mathf.Sin(2f * Mathf.PI * 360f * t + 0.4f)
                        + 0.14f * Mathf.Sin(2f * Mathf.PI * 720f * t + 1.1f)
                        + 0.06f * Mathf.Sin(2f * Mathf.PI * 1080f * t);
                samples[i] = s * 0.42f;
            }
            _motorClip = AudioClip.Create("scooter_motor_hum", rate, 1, rate, false);
            _motorClip.SetData(samples, 0);
            return _motorClip;
        }

        private static AudioClip GetBellClip()
        {
            if (_bellClip != null) return _bellClip;
            const int rate = 22050;
            int n = (int)(rate * 0.55f);
            var samples = new float[n];
            // Crisp metallic bicycle/scooter thumb-bell "DING-DING!"
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float s = 0f;
                for (int strike = 0; strike < 2; strike++)
                {
                    float ts = t - strike * 0.14f;
                    if (ts < 0f) continue;
                    float env = Mathf.Clamp01(ts / 0.003f) * Mathf.Exp(-ts * 10.5f);
                    float tone = Mathf.Sin(2f * Mathf.PI * 2460f * ts)
                               + 0.45f * Mathf.Sin(2f * Mathf.PI * 4935f * ts)
                               + 0.22f * Mathf.Sin(2f * Mathf.PI * 7410f * ts);
                    s += tone * env * 0.42f;
                }
                samples[i] = Mathf.Clamp(s, -1f, 1f);
            }
            _bellClip = AudioClip.Create("scooter_bell", n, 1, rate, false);
            _bellClip.SetData(samples, 0);
            return _bellClip;
        }
    }

    /// <summary>
    /// Parked scooter interactable component: picked up by NetworkPlayerCharacter.FindBestInteractable
    /// and highlighted by InteractionHighlight.
    /// </summary>
    public sealed class ElectricScooterInteractable : MonoBehaviour, IInteractable, IInteractionAvailability
    {
        public bool CanInteract(NetworkPlayerCharacter player)
        {
            var match = MatchStateNetwork.Instance;
            if (match == null || !match.IsSpawned || player == null || !player.IsAlive.Value ||
                player.IsHidden.Value || player.IsStunned.Value || player.IsDowned || player.IsDealt ||
                player.IsRidingScooter || player.IsRidingVehicle || player.IsRidingTrain)
            {
                return false;
            }
            var s = match.ElectricScooter.Value;
            if (!s.IsParked) return false;
            return Vector3.Distance(player.transform.position, transform.position) <= ElectricScooterRules.MountReach;
        }

        public bool HasAvailableAction(NetworkPlayerCharacter player)
        {
            var match = MatchStateNetwork.Instance;
            if (match == null || !match.IsSpawned || player == null) return false;
            var s = match.ElectricScooter.Value;
            return s.IsParked && player.Role.Value == PlayerRole.Survivor && s.HasCharge;
        }

        public string GetPromptText(NetworkPlayerCharacter player)
        {
            var match = MatchStateNetwork.Instance;
            if (match == null || !match.IsSpawned) return string.Empty;
            bool canRide = player != null && player.Role.Value == PlayerRole.Survivor;
            return ElectricScooterRules.ParkedPrompt(match.ElectricScooter.Value.battery, canRide);
        }

        public void InteractServer(NetworkPlayerCharacter player)
        {
            if (player == null || !player.IsServer) return;
            MatchStateNetwork.Instance?.TryMountScooterServer(player);
        }
    }
}
