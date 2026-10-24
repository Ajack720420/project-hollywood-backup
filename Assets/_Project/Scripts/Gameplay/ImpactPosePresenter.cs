using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// The weight of a landed blow on the bodies (MeleeImpactFeel). Hit-stop: the attacker's and the victim's whole pose is
    /// held for a few frames at the moment of impact, then the animation snaps on from where the server clock says it
    /// is, so the follow-through cracks through instead of gliding. The victim also shudders while held, then their body
    /// is knocked back along the blow (pelvis pushed, spine bent away) and springs back.
    /// Runs after every other pose layer (motion 150, NPCs 155, mechanics 160, head look 170). It only moves bones of the
    /// visible rig: the capsule, the camera pivot and every gameplay value stay where they are.
    /// </summary>
    [DefaultExecutionOrder(195)]
    public sealed class ImpactPosePresenter : MonoBehaviour
    {
        private NetworkPlayerCharacter _actor;
        private Transform _root, _pelvis, _spine;
        private Transform[] _bones;
        private Quaternion[] _held;
        private Vector3 _heldPelvis;
        private float _holdUntil, _holdSeconds;
        private bool _capture;
        private Vector3 _recoilDirection;
        private float _recoilDistance, _recoilLean, _recoilStart = -100f;
        // What this presenter wrote last frame, so an animation that skipped a frame does not get the offset stacked twice.
        private bool _wrote;
        private Vector3 _basePelvis, _writtenPelvis;
        private Quaternion _baseSpine, _writtenSpine;

        public bool Holding => Time.time < _holdUntil;
        /// <summary>Length of the last hit-stop (seconds) and when it began. For tests.</summary>
        public float LastHold => _holdSeconds;
        public float LastHoldAt => _holdUntil - _holdSeconds;
        /// <summary>0..1 share of the recoil being shown now. For tests.</summary>
        public float Recoil => Holding ? 0f : BloodRules.RecoilCurve(Time.time - _recoilStart);

        public static ImpactPosePresenter For(NetworkPlayerCharacter actor)
        {
            if (actor == null || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return null;
            if (!actor.TryGetComponent<ImpactPosePresenter>(out var presenter)) { presenter = actor.gameObject.AddComponent<ImpactPosePresenter>(); presenter._actor = actor; }
            return presenter;
        }

        /// <summary>The attacker: hold the pose at the moment the blow lands.</summary>
        public void Hold(float seconds)
        {
            _holdSeconds = seconds; _holdUntil = Time.time + seconds; _capture = true;
        }

        /// <summary>The victim: hold, shudder, then get knocked back along <paramref name="direction"/>.</summary>
        public void Hit(float seconds, Vector3 direction, float distance, float lean)
        {
            Hold(seconds);
            direction.y = 0f;
            _recoilDirection = direction.sqrMagnitude > .0001f ? direction.normalized : -_actor.transform.forward;
            _recoilDistance = distance; _recoilLean = lean; _recoilStart = _holdUntil;
        }

        private GameObject ActiveRoot() =>
            _actor.Role.Value == PlayerRole.Hunter ? _actor.hunterVisualRoot : _actor.Role.Value == PlayerRole.Survivor ? _actor.survivorVisualRoot : null;

        private void Bind(Transform root)
        {
            _root = root;
            _bones = root.GetComponentsInChildren<Transform>(true);
            _held = new Quaternion[_bones.Length];
            _pelvis = _spine = null;
            foreach (var t in _bones)
            {
                string n = t.name.ToLowerInvariant();
                if (_pelvis == null && (n == "pelvis" || n == "cc_base_hip")) _pelvis = t;
                else if (_spine == null && (n == "spine_02" || n == "cc_base_spine02")) _spine = t;
            }
            _wrote = false;
        }

        private void LateUpdate()
        {
            if (_actor == null) { Destroy(this); return; }
            var root = ActiveRoot();
            if (root == null || !root.activeInHierarchy) { _root = null; return; }
            if (root.transform != _root) Bind(root.transform);
            if (_pelvis == null) return;

            // Undo last frame's offsets if nothing re-posed those bones since (an animation skipped a frame).
            if (_wrote)
            {
                if (_pelvis.localPosition == _writtenPelvis) _pelvis.localPosition = _basePelvis;
                if (_spine != null && _spine.localRotation == _writtenSpine) _spine.localRotation = _baseSpine;
                _wrote = false;
            }

            float now = Time.time;
            if (now < _holdUntil)
            {
                if (_capture)
                {
                    for (int i = 0; i < _bones.Length; i++) if (_bones[i]) _held[i] = _bones[i].localRotation;
                    _heldPelvis = _pelvis.localPosition;
                    _capture = false;
                }
                else
                {
                    for (int i = 0; i < _bones.Length; i++) if (_bones[i]) _bones[i].localRotation = _held[i];
                    _pelvis.localPosition = _heldPelvis;
                }
                if (_recoilStart >= _holdUntil - .001f && _recoilDistance > 0f)
                {
                    float left = Mathf.Clamp01((_holdUntil - now) / Mathf.Max(.01f, _holdSeconds));
                    Remember();
                    _pelvis.position += Random.insideUnitSphere * (BloodRules.StopShudder * left);
                    Written();
                }
                return;
            }

            float recoil = BloodRules.RecoilCurve(now - _recoilStart);
            if (recoil <= 0f || _recoilDistance <= 0f) return;
            Remember();
            _pelvis.position += _recoilDirection * (_recoilDistance * recoil);
            if (_spine != null)
                _spine.rotation = Quaternion.AngleAxis(_recoilLean * recoil, Vector3.Cross(Vector3.up, _recoilDirection)) * _spine.rotation;
            Written();
        }

        private void Remember() { _basePelvis = _pelvis.localPosition; if (_spine != null) _baseSpine = _spine.localRotation; }
        private void Written() { _writtenPelvis = _pelvis.localPosition; if (_spine != null) _writtenSpine = _spine.localRotation; _wrote = true; }
    }
}
