using System.Collections.Generic;
using UnityEngine;

namespace ProjectHollywood.Interaction
{
    /// <summary>
    /// A swinging door leaf is a collider moved by its transform, and a CharacterController that is overlapped by a collider moving
    /// into it is pushed out sideways: opening a door from the inside shoved you out of its way. Nobody opens a door like that.
    /// While a leaf swings, the characters near it ignore it (Physics.IgnoreCollision), so it passes through them, as the door's
    /// own rules already assume ("opening already swings through them"). Collision comes back for each character only once they
    /// are clear of the leaf, so a door that has settled shut (or stopped open) is solid again, and no one is trapped in it.
    /// </summary>
    public sealed class DoorLeafPassThrough
    {
        /// <summary>How far from the hinge a character is looked for (a leaf is under 1.6 m long).</summary>
        public const float Range = 4f;
        private readonly List<CharacterController> _passing = new List<CharacterController>(4);
        private static readonly Collider[] s_near = new Collider[32];

        /// <summary>True while any character is still being ignored (the door must keep ticking after it settles).</summary>
        public bool Active => _passing.Count > 0;

        /// <summary>
        /// Call every frame the leaf moves, and after it settles until <see cref="Active"/> is false. <paramref name="probe"/> is a
        /// capsule used to ask whether a character is still inside the leaf (BotCollisionSteering.CreateProbe).
        /// </summary>
        public void Tick(IReadOnlyList<Collider> leaves, Vector3 hinge, bool moving, CapsuleCollider probe)
        {
            if (leaves == null) return;
            if (moving)
            {
                int count = Physics.OverlapSphereNonAlloc(hinge, Range, s_near, ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < count; i++)
                {
                    if (!(s_near[i] is CharacterController controller) || !controller.enabled) continue;
                    Ignore(controller, leaves, true);   // re-applied every frame: Unity forgets a pair when either collider is toggled
                    if (!_passing.Contains(controller)) _passing.Add(controller);
                }
                return;
            }
            for (int i = _passing.Count - 1; i >= 0; i--)
            {
                var controller = _passing[i];
                if (controller == null) { _passing.RemoveAt(i); continue; }
                if (controller.enabled && StillInside(controller, leaves, probe)) { Ignore(controller, leaves, true); continue; }
                Ignore(controller, leaves, false);
                _passing.RemoveAt(i);
            }
        }

        /// <summary>Give every character back its collision with the leaf (the door was destroyed or disabled).</summary>
        public void Release(IReadOnlyList<Collider> leaves)
        {
            if (leaves != null) foreach (var controller in _passing) if (controller != null) Ignore(controller, leaves, false);
            _passing.Clear();
        }

        private static void Ignore(CharacterController controller, IReadOnlyList<Collider> leaves, bool ignore)
        {
            if (!controller || !controller.gameObject.activeInHierarchy) return;
            for (int i = 0; i < leaves.Count; i++)
            {
                var leaf = leaves[i];
                if (!leaf || leaf.isTrigger || !leaf.gameObject.activeInHierarchy) continue;
                if (leaf.enabled && controller.enabled) Physics.IgnoreCollision(controller, leaf, ignore);
                else if (!ignore) Physics.IgnoreCollision(controller, leaf, false);
            }
        }

        // Is the character's body overlapping any part of the leaf as it stands now (with a couple of centimetres of margin)?
        private static bool StillInside(CharacterController controller, IReadOnlyList<Collider> leaves, CapsuleCollider probe)
        {
            if (!probe) return false;
            float radius = probe.radius, height = probe.height; Vector3 centre = probe.center;
            probe.radius = controller.radius + .02f; probe.height = Mathf.Max(controller.height, probe.radius * 2f); probe.center = controller.center;
            try
            {
                var feet = controller.transform.position; var rotation = controller.transform.rotation;
                for (int i = 0; i < leaves.Count; i++)
                {
                    var leaf = leaves[i];
                    if (!leaf || !leaf.enabled || leaf.isTrigger || !leaf.gameObject.activeInHierarchy) continue;
                    if (Physics.ComputePenetration(probe, feet, rotation, leaf, leaf.transform.position, leaf.transform.rotation, out _, out _)) return true;
                }
                return false;
            }
            finally { probe.radius = radius; probe.height = height; probe.center = centre; }
        }
    }
}
