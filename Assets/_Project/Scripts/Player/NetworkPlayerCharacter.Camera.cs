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
        private float _orbitYaw, _orbitPitch, _yawVelocity, _pitchVelocity, _boomLength = 3.8f, _boomVelocity;
        private float _shakeTrauma, _fovKick, _fovKickVelocity;
        private Vector3 _fovLastPosition;

        // Eases the speed FOV kick in and out; the menu FOV setting stays the base value.
        private float SpeedFovKick()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, .05f);
            Vector3 delta = transform.position - _fovLastPosition; delta.y = 0;
            _fovLastPosition = transform.position;
            float speed = dt > 0 && delta.magnitude < 3f ? delta.magnitude / Mathf.Max(Time.deltaTime, .0001f) : 0f;
            bool ownView = IsAlive.Value && Role.Value != Networking.PlayerRole.Spectator;
            float target = ownView ? CombatFeedbackRules.SpeedFovKick(IsSprinting.Value, SugarRushRemaining.Value > 0, speed) : 0f;
            _fovKick = Mathf.SmoothDamp(_fovKick, target, ref _fovKickVelocity, target > _fovKick ? .35f : .5f, 60, dt);
            return _fovKick;
        }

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
            if (_orbitTarget != target) _orbitActor = target.GetComponent<NetworkPlayerCharacter>();
            bool crouching = _orbitActor != null && _orbitActor.IsCrouching.Value;
            Vector3 pivot = target.position + Vector3.up * (crouching ? 1.05f : 1.50f) +
                (target == transform ? _predictionCameraOffset : Vector3.zero);
            if (!_orbitInitialized || _orbitTarget != target || Vector3.Distance(pivot, _orbitPivot) > 5)
            {
                _orbitInitialized = true; _orbitTarget = target; _orbitPivot = pivot;
                _orbitYaw = _localCameraYaw; _orbitPitch = _localCameraPitch;
                _pivotVelocity = Vector3.zero; _yawVelocity = _pitchVelocity = 0; _boomVelocity = 0; _boomLength = 3.8f;
            }
            _orbitPivot = Vector3.SmoothDamp(_orbitPivot, pivot, ref _pivotVelocity, .045f, 40, dt);
            _orbitYaw = Mathf.SmoothDampAngle(_orbitYaw, _localCameraYaw, ref _yawVelocity, .065f, 540, dt);
            _orbitPitch = Mathf.SmoothDampAngle(_orbitPitch, _localCameraPitch, ref _pitchVelocity, .065f, 360, dt);
            Quaternion rotation = Quaternion.Euler(_orbitPitch, _orbitYaw, 0);
            // Resolve the shoulder separately so a doorframe cannot push the pivot through a wall.
            // Keep a lagging pivot on the avatar side of a corner before extending the shoulder.
            Vector3 safePivot = GameplayPhysics.ResolveCameraPosition(pivot, _orbitPivot, target);
            Vector3 shoulder = GameplayPhysics.ResolveCameraPosition(safePivot, safePivot + rotation * Vector3.right * .28f, target);
            Vector3 desired = shoulder - rotation * Vector3.forward * 3.8f;
            Vector3 clear = GameplayPhysics.ResolveCameraPosition(shoulder, desired, target);
            float allowed = Vector3.Distance(shoulder, clear);
            _boomLength = Mathf.SmoothDamp(_boomLength, allowed, ref _boomVelocity, allowed < _boomLength ? .045f : .32f, 35, dt);
            // Smooth recovery, with an immediate physical limit as walls/door leaves move.
            _boomLength = Mathf.Min(_boomLength, allowed);
            camera.transform.position = GameplayPhysics.ResolveCameraPosition(pivot, shoulder - rotation * Vector3.forward * _boomLength, target);
            _boomLength = Mathf.Min(_boomLength, Vector3.Distance(shoulder, camera.transform.position));
            camera.transform.rotation = rotation * CameraShakeOffset(dt, target == transform);
            camera.nearClipPlane = .035f;
            if (_cameraBodyVisibility == null) _cameraBodyVisibility = new CloseCameraBodyVisibility();
            _cameraBodyVisibility.Present(target, camera.transform.position, pivot);
        }

        private void ResetOrbitPresentation()
        {
            _cameraBodyVisibility?.Restore(); _cameraBodyVisibility = null;
            _orbitInitialized = false; _orbitTarget = null; _orbitActor = null; _boomVelocity = 0; _shakeTrauma = 0;
        }
    }
}
