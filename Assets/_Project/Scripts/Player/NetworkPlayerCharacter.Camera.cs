using ProjectHollywood.Gameplay;
using UnityEngine;

namespace ProjectHollywood.Player
{
    public partial class NetworkPlayerCharacter
    {
        private bool _orbitInitialized;
        private Transform _orbitTarget;
        private NetworkPlayerCharacter _orbitActor;
        private CloseCameraBodyVisibility _cameraBodyVisibility;
        private Vector3 _orbitPivot, _pivotVelocity;
        private float _cameraSwim;
        private float _orbitYaw, _orbitPitch, _yawVelocity, _pitchVelocity, _boomLength = CameraRigRules.Boom, _boomVelocity;
        // Over-the-shoulder rig (CameraRigRules): which shoulder (+1 right, -1 left), sliding between them, and the sprint pull-out.
        private float _shoulderTarget = 1f, _shoulderSide = 1f, _shoulderVelocity, _sprintBoom;
        private float _shakeTrauma, _fovKick, _fovKickVelocity;
        private Vector3 _fovLastPosition;
        // Camera weight: landing dip, strafe lean, hurt recoil and FOV punch. All rotation/pivot offsets, never input.
        private FeelSpring _landSpring, _kickPitch, _kickYaw, _kickRoll, _fovPunch;
        private readonly LandingTracker _cameraLanding = new LandingTracker();
        private Transform _feelTarget;
        private Vector3 _feelLastPosition;
        private float _strafeRoll, _strafeRollVelocity;

        // The menu's "Camera shake" switch covers every camera motion effect, for motion-sensitive players.
        private static bool CameraMotionEnabled => PlayerPrefs.GetInt(CombatFeedbackRules.CameraShakePreference, 1) != 0;

        /// <summary>0-1 share of the sprint/sugar-rush FOV kick, for screen effects that follow speed.</summary>
        public float SpeedFeel => Mathf.Clamp01(_fovKick / 8f);

        private float FovPunch(float dt) => Mathf.Clamp(_fovPunch.Step(dt, 200f, .5f), -6f, 6f);

        private void AddCombatCameraFeel(CombatFeedbackKind kind, Vector3 worldPosition, int amount)
        {
            if (!CameraMotionEnabled) return;
            _fovPunch.Kick(GameFeelRules.FovPunch(kind));
            Vector3 kick;
            if (kind == CombatFeedbackKind.Damage)
            {
                Vector3 local = Quaternion.Inverse(Quaternion.Euler(0, _orbitYaw, 0)) * (worldPosition - transform.position);
                kick = GameFeelRules.DamageKick(local, amount / 50f);
            }
            else kick = BloodRules.StrikeKick(kind); // landing a blow: the view nods down into it and rolls with the swing
            KickCamera(kick);
        }

        private void KickCamera(Vector3 kick) { _kickPitch.Kick(kick.x); _kickYaw.Kick(kick.y); _kickRoll.Kick(kick.z); }

        // Your own swing moves the view: drawn back with the wind-up, whipped across at contact, hit or miss.
        private uint _swingSequence;
        private bool _swingSwept;
        private void StepSwingCameraFeel()
        {
            var state = ActionState.Value;
            if (state.kind != CharacterAction.Axe && state.kind != CharacterAction.Bat) return;
            float elapsed = ActionElapsed, contact = state.kind == CharacterAction.Axe ? CombatTimeline.AxeContact : CombatTimeline.BatContact;
            if (state.sequence != _swingSequence)
            {
                _swingSequence = state.sequence; _swingSwept = false;
                if (CameraMotionEnabled && elapsed < .15f) KickCamera(BloodRules.SwingWindUp);
            }
            if (_swingSwept || elapsed < contact) return;
            _swingSwept = true;
            if (CameraMotionEnabled && elapsed < contact + .2f) KickCamera(BloodRules.SwingSweep);
        }

        // Pivot drop (metres, <= 0) after the followed body lands from a jump, vault or fall.
        private float StepLandingDip(Transform target, float dt)
        {
            float impact = _cameraLanding.Sample(target.position.y, Time.unscaledTimeAsDouble);
            if (impact > 0f && CameraMotionEnabled) _landSpring.Kick(GameFeelRules.LandingDipImpulse(impact));
            return Mathf.Clamp(_landSpring.Step(dt, 170f, .62f), -.3f, .1f);
        }

        private float StepStrafeRoll(Transform target, float yaw, float dt, bool ownView)
        {
            Vector3 delta = target.position - _feelLastPosition;
            _feelLastPosition = target.position;
            float frame = Mathf.Max(Time.deltaTime, .0001f);
            float lateral = delta.sqrMagnitude < 9f ? Vector3.Dot(delta, Quaternion.Euler(0, yaw, 0) * Vector3.right) / frame : 0f;
            float goal = ownView && CameraMotionEnabled ? GameFeelRules.StrafeRoll(lateral) : 0f;
            _strafeRoll = Mathf.SmoothDamp(_strafeRoll, goal, ref _strafeRollVelocity, .22f, 30f, dt);
            return _strafeRoll;
        }

        private void ResetCameraFeel(Transform target)
        {
            _feelTarget = target;
            _feelLastPosition = target != null ? target.position : Vector3.zero;
            _cameraLanding.Reset(); _landSpring.Reset(); _kickPitch.Reset(); _kickYaw.Reset(); _kickRoll.Reset();
            _strafeRoll = _strafeRollVelocity = 0f;
        }

        // Eases the speed FOV kick in and out; the menu FOV setting stays the base value.
        private float SpeedFovKick()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, .05f);
            Vector3 delta = transform.position - _fovLastPosition; delta.y = 0;
            _fovLastPosition = transform.position;
            float speed = dt > 0 && delta.magnitude < 3f ? delta.magnitude / Mathf.Max(Time.deltaTime, .0001f) : 0f;
            bool ownView = IsAlive.Value && Role.Value != Networking.PlayerRole.Spectator;
            float target = ownView ? CombatFeedbackRules.SpeedFovKick(IsSprinting.Value, SugarRushRemaining.Value > 0 || IsRidingScooter, speed) : 0f;
            _fovKick = Mathf.SmoothDamp(_fovKick, target, ref _fovKickVelocity, target > _fovKick ? .35f : .5f, 60, dt);
            return _fovKick;
        }

        /// <summary>Shake this player's own camera (something heavy landed nearby). Follows the Camera shake setting.</summary>
        public void Jolt(float trauma) => AddCameraShake(trauma);

        private void AddCameraShake(float trauma)
        {
            if (PlayerPrefs.GetInt(CombatFeedbackRules.CameraShakePreference, 1) == 0) return;
            _shakeTrauma = Mathf.Clamp01(_shakeTrauma + trauma);
        }

        // Rotation-only shake (trauma squared, Perlin noise) so collision-resolved camera position is untouched.
        private Quaternion CameraShakeOffset(float dt, bool ownView)
        {
            if (_shakeTrauma <= 0f) return Quaternion.identity;
            _shakeTrauma = Mathf.Max(0f, _shakeTrauma - dt * 1.6f);
            if (!ownView) return Quaternion.identity;
            float shake = _shakeTrauma * _shakeTrauma, t = Time.unscaledTime * 24f;
            return Quaternion.Euler((Mathf.PerlinNoise(t, 3.1f) - .5f) * 6f * shake,
                (Mathf.PerlinNoise(7.7f, t) - .5f) * 6f * shake, (Mathf.PerlinNoise(t, 11.3f) - .5f) * 4f * shake);
        }
        private void PositionOrbitCamera(Camera camera, Transform target)
        {
            if (IsServer && Role.Value == Networking.PlayerRole.Hunter && HunterBotController.BotMatchRequested)
                _localCameraYaw = transform.eulerAngles.y;
            float dt = Mathf.Min(Time.unscaledDeltaTime, .05f);
            bool spectatorView = target != transform && (!IsAlive.Value || Role.Value == Networking.PlayerRole.Spectator);
            bool targetChanged = _orbitTarget != target;
            if (targetChanged)
            {
                _orbitActor = target.GetComponentInParent<NetworkPlayerCharacter>();
                _cameraBodyVisibility?.Restore();
                _cameraSwim = _orbitActor != null && _orbitActor.IsSwimming ? 1f : 0f;
                // A new spectator target starts behind that actor, rather than inheriting a wall-facing or vertical orbit.
                if (spectatorView && _orbitActor != null)
                {
                    _localCameraYaw = target.eulerAngles.y;
                    _localCameraPitch = 12f;
                    _shakeTrauma = _fovKick = _fovKickVelocity = 0f;
                    _fovPunch.Reset();
                }
            }
            if (spectatorView && _orbitActor != null) StepSpectatorFollow(target, targetChanged);
            bool crouching = _orbitActor != null && _orbitActor.IsCrouching.Value;
            if (_feelTarget != target) ResetCameraFeel(target);
            float landing = StepLandingDip(target, dt);
            // Afloat, the view drops to just over the water.
            var followed = target == transform ? this : target.GetComponentInParent<NetworkPlayerCharacter>();
            _cameraSwim = Mathf.MoveTowards(_cameraSwim, followed != null && followed.IsSwimming ? 1f : 0f, dt / Gameplay.SwimRules.BlendSeconds);
            // Eye level, close over the shoulder (GTA V / God of War framing), not a chase camera over the head.
            // Distance and the resting shoulder come from the GAMEPLAY settings page (Close, right shoulder by default).
            int distance = spectatorView && _orbitActor != null
                ? CameraRigRules.SpectatorDistance(GameplayPreferences.CameraDistance) : GameplayPreferences.CameraDistance;
            bool riding = followed != null ? followed.IsRidingVehicle : !spectatorView && IsRidingVehicle;
            float preferredShoulder = GameplayPreferences.PreferredShoulder;
            Vector3 pivot = target.position + Vector3.up * (CameraRigRules.PivotHeight(crouching, distance) + landing - _cameraSwim * Gameplay.SwimRules.CameraDrop) +
                (target == transform ? _predictionCameraOffset : Vector3.zero) + (riding ? Vector3.up * .9f : Vector3.zero);
            if (targetChanged && spectatorView && _orbitActor != null)
                _localCameraYaw = ClearSpectatorYaw(pivot, target, distance, _localCameraYaw);
            if (!_orbitInitialized || _orbitTarget != target || Vector3.Distance(pivot, _orbitPivot) > 5)
            {
                _orbitInitialized = true; _orbitTarget = target; _orbitPivot = pivot;
                _orbitYaw = _localCameraYaw; _orbitPitch = _localCameraPitch;
                _pivotVelocity = Vector3.zero; _yawVelocity = _pitchVelocity = 0; _boomVelocity = 0; _boomLength = CameraRigRules.BoomLength(0f, 0f, distance);
                _shoulderTarget = _shoulderSide = preferredShoulder; _shoulderVelocity = 0f; _sprintBoom = 0f;
            }
            _orbitPivot = Vector3.SmoothDamp(_orbitPivot, pivot, ref _pivotVelocity, .045f, 40, dt);
            _orbitYaw = Mathf.SmoothDampAngle(_orbitYaw, _localCameraYaw, ref _yawVelocity, .065f, 540, dt);
            _orbitPitch = Mathf.SmoothDampAngle(_orbitPitch, _localCameraPitch, ref _pitchVelocity, .065f, 360, dt);
            Quaternion rotation = Quaternion.Euler(_orbitPitch, _orbitYaw, 0);
            // Resolve the shoulder separately so a doorframe cannot push the pivot through a wall.
            // Keep a lagging pivot on the avatar side of a corner before extending the shoulder.
            Vector3 safePivot = GameplayPhysics.ResolveCameraPosition(pivot, _orbitPivot, target);
            // Over the right shoulder; hugging a wall on the right, it slides across to the left one and back when there's room.
            Vector3 side = rotation * Vector3.right * CameraRigRules.ShoulderFor(distance);
            float rightRoom = Vector3.Distance(safePivot, GameplayPhysics.ResolveCameraPosition(safePivot, safePivot + side, target));
            float leftRoom = Vector3.Distance(safePivot, GameplayPhysics.ResolveCameraPosition(safePivot, safePivot - side, target));
            _shoulderTarget = CameraRigRules.Shoulder(_shoulderTarget, rightRoom, leftRoom, preferredShoulder);
            _shoulderSide = Mathf.SmoothDamp(_shoulderSide, _shoulderTarget, ref _shoulderVelocity, CameraRigRules.SwapSeconds * .5f, 12f, dt);
            Vector3 shoulder = GameplayPhysics.ResolveCameraPosition(safePivot, safePivot + side * _shoulderSide, target);
            // A little further out to sprint or to look down at the ground; eased so the pull never jolts.
            bool sprinting = _orbitActor != null && _orbitActor.IsSprinting.Value && !crouching;
            _sprintBoom = Mathf.MoveTowards(_sprintBoom, sprinting ? 1f : 0f, dt / (sprinting ? .7f : .5f));
            // Aiming down a hangout gun pulls the camera in close over the shoulder.
            float aimedBoom = target == transform && IsAlive.Value && Role.Value != Networking.PlayerRole.Spectator
                ? HangoutAimRules.BoomScale(_adsBlend) : 1f;
            Vector3 desired = shoulder - rotation * Vector3.forward * (CameraRigRules.BoomLength(_orbitPitch > 180f ? _orbitPitch - 360f : _orbitPitch, Mathf.SmoothStep(0f, 1f, _sprintBoom), distance) * aimedBoom + (riding ? 4.6f : 0f));
            Vector3 clear = GameplayPhysics.ResolveCameraPosition(shoulder, desired, target);
            float allowed = Vector3.Distance(shoulder, clear);
            _boomLength = Mathf.SmoothDamp(_boomLength, allowed, ref _boomVelocity, allowed < _boomLength ? .045f : .32f, 35, dt);
            // Smooth recovery, with an immediate physical limit as walls/door leaves move.
            _boomLength = Mathf.Min(_boomLength, allowed);
            camera.transform.position = GameplayPhysics.ResolveCameraPosition(pivot, shoulder - rotation * Vector3.forward * _boomLength, target);
            _boomLength = Mathf.Min(_boomLength, Vector3.Distance(shoulder, camera.transform.position));
            bool ownView = target == transform;
            if (ownView && IsAlive.Value) StepSwingCameraFeel();
            float roll = StepStrafeRoll(target, _orbitYaw, dt, ownView && IsAlive.Value);
            Quaternion weight = Quaternion.Euler(_kickPitch.Step(dt, 140f, .55f) - landing * 14f,
                _kickYaw.Step(dt, 140f, .55f), _kickRoll.Step(dt, 140f, .55f) + roll);
            camera.transform.rotation = rotation * weight * CameraShakeOffset(dt, ownView);
            camera.nearClipPlane = .035f;
            if (_cameraBodyVisibility == null) _cameraBodyVisibility = new CloseCameraBodyVisibility();
            _cameraBodyVisibility.Present(target, camera.transform.position, pivot);
        }

        // Watching someone after being caught: once the viewer leaves the look input alone, the view drifts in behind the player
        // being watched while they're on the move (CameraRigRules.SpectatorFollowYaw). A switch only records where they stand.
        private Vector3 _spectateFollowLast;
        private float _spectateLookAt;

        private void StepSpectatorFollow(Transform target, bool switched)
        {
            Vector3 moved = target.position - _spectateFollowLast;
            _spectateFollowLast = target.position;
            float dt = Time.unscaledDeltaTime;
            if (switched || dt <= 0f) return;
            moved.y = 0f;
            float speed = moved.magnitude < 3f ? moved.magnitude / dt : 0f;   // a rescue warp or respawn isn't a run
            _localCameraYaw = CameraRigRules.SpectatorFollowYaw(_localCameraYaw, target.eulerAngles.y, Time.unscaledTime - _spectateLookAt, speed, Mathf.Min(dt, .05f));
        }

        // Only on a target switch: if its back is against a wall, start from a clear side instead of inside its head.
        // Subsequent frames keep the spectator's own orbit input. Every candidate still uses ordinary wall collision.
        private static float ClearSpectatorYaw(Vector3 pivot, Transform target, int distance, float preferred)
        {
            float bestYaw = preferred, bestRoom = -1f;
            for (int i = 0; i < 4; i++)
            {
                float yaw = preferred + (i == 0 ? 0f : i == 1 ? 90f : i == 2 ? -90f : 180f);
                Quaternion turn = Quaternion.Euler(12f, yaw, 0f);
                Vector3 shoulder = GameplayPhysics.ResolveCameraPosition(pivot,
                    pivot + turn * Vector3.right * CameraRigRules.ShoulderFor(distance), target);
                Vector3 desired = shoulder - turn * Vector3.forward * CameraRigRules.BoomLength(12f, 0f, distance);
                float room = Vector3.Distance(shoulder, GameplayPhysics.ResolveCameraPosition(shoulder, desired, target));
                if (i == 0 && room >= 1.5f) return preferred;
                if (room > bestRoom) { bestRoom = room; bestYaw = yaw; }
            }
            return bestYaw;
        }

        private void ResetOrbitPresentation()
        {
            _cameraBodyVisibility?.Restore(); _cameraBodyVisibility = null;
            _orbitInitialized = false; _orbitTarget = null; _orbitActor = null; _boomVelocity = 0; _shakeTrauma = 0;
            ResetCameraFeel(null); _fovPunch.Reset();
        }
    }
}
