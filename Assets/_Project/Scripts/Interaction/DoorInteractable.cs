using Unity.Netcode;
using UnityEngine;
using ProjectHollywood.Audio;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Player;

namespace ProjectHollywood.Interaction
{
    /// <summary>
    /// Host-authoritative door interactable ported from Bp_Door.
    /// Rotates smoothly between closed (0 deg) and open (-90 deg yaw) states and updates colliders.
    /// </summary>
    public class DoorInteractable : NetworkBehaviour, IInteractable
    {
        [Header("Door Configuration (Bp_Door)")]
        public Transform hingePivot;
        public float openAngleYaw = -90f;
        public float rotationSpeed = 280f;
        public Collider blockingCollider;

        public NetworkVariable<bool> IsOpen = new NetworkVariable<bool>(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        private Quaternion _closedLocalRot;
        private Quaternion _openLocalRot;
        private Collider[] _swingColliders;
        public Vector3 TraversalCenter { get; private set; }
        public Vector3 TraversalNormal { get; private set; }
        // Where the leaf's centre rests when open. With TraversalCenter (closed) it tells AI which side the leaf sweeps.
        public Vector3 OpenLeafCenter { get; private set; }
        public bool HasTraversalClearance => IsSpawned && IsOpen.Value && hingePivot &&
            Quaternion.Angle(hingePivot.localRotation, _openLocalRot) < 12f;

        // A full circle around the hinge rejects safe positions behind it in small rooms.
        // Test the actual moving leaf through its arc, including positions between the endpoints.
        public bool SweepIntersects(CapsuleCollider probe, Vector3 feet, Quaternion actorRotation, float actorRadius)
        {
            if (!hingePivot || !probe) return false;
            if (_swingColliders == null || _swingColliders.Length == 0)
                _swingColliders = hingePivot.GetComponentsInChildren<Collider>(true);
            Quaternion parent = hingePivot.parent ? hingePivot.parent.rotation : Quaternion.identity;
            Quaternion closed = parent * _closedLocalRot, open = parent * _openLocalRot;
            Quaternion inverseCurrent = Quaternion.Inverse(hingePivot.rotation);
            int steps = Mathf.Max(1, Mathf.CeilToInt(Quaternion.Angle(closed, open) / 3f));
            float originalRadius = probe.radius;
            // Six centimetres covers the space between the sampled poses of these door leaves.
            probe.radius = Mathf.Max(originalRadius, actorRadius + .06f);
            try
            {
                for (int step = 0; step <= steps; step++)
                {
                    Quaternion delta = Quaternion.Slerp(closed, open, (float)step / steps) * inverseCurrent;
                    foreach (var leaf in _swingColliders)
                    {
                        if (!leaf || !leaf.enabled || leaf.isTrigger || !leaf.gameObject.activeInHierarchy) continue;
                        Vector3 position = hingePivot.position + delta * (leaf.transform.position - hingePivot.position);
                        Quaternion rotation = delta * leaf.transform.rotation;
                        if (Physics.ComputePenetration(probe, feet, actorRotation, leaf, position, rotation, out _, out _)) return true;
                    }
                }
                return false;
            }
            finally { probe.radius = originalRadius; }
        }

        // Idempotent AI operation: an open door can never be closed by route recovery.
        public bool RequestOpenServer(NetworkPlayerCharacter player)
        {
            if (!IsServer || !IsSpawned || player == null || !player.CanActServer || !CanInteract(player)) return false;
            if (!IsOpen.Value) player.PresentInteractionServer(InteractionKind.Door);
            IsOpen.Value = true;
            return true;
        }

        private void Awake()
        {
            if (hingePivot == null)
            {
                hingePivot = transform;
            }

            _closedLocalRot = hingePivot.localRotation;
            _openLocalRot = _closedLocalRot * Quaternion.Euler(0f, openAngleYaw, 0f);
            TraversalCenter = blockingCollider ? blockingCollider.bounds.center : transform.position;
            TraversalNormal = hingePivot.forward;
            Vector3 leaf = Vector3.Scale(hingePivot.localScale, hingePivot.InverseTransformPoint(TraversalCenter));
            Vector3 open = hingePivot.localPosition + _openLocalRot * leaf;
            OpenLeafCenter = hingePivot.parent ? hingePivot.parent.TransformPoint(open) : open;
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            IsOpen.OnValueChanged += OnDoorStateChanged;
            ApplyImmediateVisual(IsOpen.Value);
            DoorNavigationObstacle.Attach(blockingCollider, this);
        }

        public override void OnNetworkDespawn()
        {
            IsOpen.OnValueChanged -= OnDoorStateChanged;
            base.OnNetworkDespawn();
        }

        private void OnDoorStateChanged(bool previousValue, bool newValue)
        {
            if (AudioManager.Instance != null)
            {
                AudioManager.Instance.Play3D(newValue ? SoundCue.DoorToggle : SoundCue.DoorClose, transform.position);
            }
        }

        private void Update()
        {
            if (hingePivot == null) return;
            bool open = IsSpawned && IsOpen.Value;
            Quaternion targetRot = open ? _openLocalRot : _closedLocalRot;
            hingePivot.localRotation = Quaternion.RotateTowards(
                hingePivot.localRotation,
                targetRot,
                rotationSpeed * Time.deltaTime);
        }

        private void ApplyImmediateVisual(bool open)
        {
            if (hingePivot == null) return;
            hingePivot.localRotation = open ? _openLocalRot : _closedLocalRot;
        }

        public string GetPromptText(NetworkPlayerCharacter player)
        {
            bool open = IsSpawned && IsOpen.Value;
            return open ? "[F] Close Door" : "[F] Open Door";
        }

        public bool CanInteract(NetworkPlayerCharacter player)
        {
            if (player == null || !player.IsAlive.Value || player.IsHidden.Value || player.IsStunned.Value)
            {
                return false;
            }
            return Vector3.Distance(player.transform.position, transform.position) <= 3.0f;
        }

        public void InteractServer(NetworkPlayerCharacter player)
        {
            if (!IsServer || player == null || !player.CanActServer || !CanInteract(player)) return;
            IsOpen.Value = !IsOpen.Value;
            player.PresentInteractionServer(InteractionKind.Door);
        }
    }
}
