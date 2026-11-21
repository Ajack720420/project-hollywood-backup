using ProjectHollywood.Gameplay;
using ProjectHollywood.Player;
using UnityEngine;

namespace ProjectHollywood.Motion
{
    /// <summary>
    /// Hands on the obstacle in a tall vault (locomotion plan phase 5). While the vault clip has the hands down
    /// (MotionDriver.VaultHandWeight, from VaultRules.HandHold), each hand finds the top under it, is put there by two-bone IK
    /// and stays there in the world while the body swings over, as a planted foot does. A top too far above or below the
    /// clip's hand is left alone (the obstacle is much lower or higher than the clip's box). Runs after FootGrounding, for any
    /// visible character within 30 m: vaults are short and rare, and the hands are what the eye reads.
    /// PH_VAULTHANDS=off leaves the clip's hands.
    /// </summary>
    public sealed class VaultHands
    {
        public static bool Enabled = System.Environment.GetEnvironmentVariable("PH_VAULTHANDS") != "off";
        public const float Range = 30f, PalmLift = .045f;
        private static readonly RaycastHit[] Hits = new RaycastHit[8];

        private sealed class Arm
        {
            public Transform upper, lower, hand;
            public bool planted, missed;
            public Vector3 target;
        }

        private readonly NetworkPlayerCharacter _actor;
        private Arm _left, _right;
        private object _boundRig;
        private float _weight;
        public const float FadeSeconds = .04f;

        public VaultHands(NetworkPlayerCharacter actor) { _actor = actor; }

        /// <summary>Whether each hand is held on a top now. For tests and the gym.</summary>
        public bool LeftPlanted => _left != null && _left.planted;
        public bool RightPlanted => _right != null && _right.planted;

        public void Step(MotionDriver motion)
        {
            // Eased in real time too: at a vault's pace the line can cross the whole fade in a frame or two.
            float wanted = Enabled && motion != null ? motion.VaultHandWeight : 0f;
            _weight = Mathf.MoveTowards(_weight, wanted, Time.deltaTime / FadeSeconds);
            float weight = _weight;
            if (weight <= 0f) { Clear(); return; }
            if (motion.ActiveRig != _boundRig || _left == null) Bind(motion);
            if (_left == null) return;
            var cam = Camera.main;
            if (cam && Vector3.Distance(cam.transform.position, _actor.transform.position) > Range) return;
            Vector3 side = _actor.transform.right;
            Place(_left, weight, -side);
            Place(_right, weight, side);
        }

        private void Clear()
        {
            if (_left != null) { _left.planted = _left.missed = false; }
            if (_right != null) { _right.planted = _right.missed = false; }
        }

        private void Place(Arm arm, float weight, Vector3 outward)
        {
            if (!arm.planted && !arm.missed)
            {
                // The first frame of the plant: the top under the hand, if it is within reach of where the clip put it.
                if (Top(arm.hand.position, out Vector3 top) && VaultRules.CanPlant(arm.hand.position.y, top.y))
                { arm.target = top + Vector3.up * PalmLift; arm.planted = true; }
                else arm.missed = true;
            }
            if (!arm.planted) return;
            // The elbow bends out and back, the way a hand-on-a-rail vault bends it.
            Vector3 hint = outward - _actor.transform.forward * .5f + Vector3.up * .2f;
            TwoBoneIK.Solve(arm.upper, arm.lower, arm.hand, arm.target, Quaternion.identity, hint, weight, false);
        }

        // The highest walkable surface under a point, from half a metre above it (characters and triggers ignored).
        private bool Top(Vector3 at, out Vector3 point)
        {
            point = at;
            int count = Physics.RaycastNonAlloc(at + Vector3.up * .5f, Vector3.down, Hits, .5f + VaultRules.PlantReachDown + .1f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue; bool found = false;
            for (int i = 0; i < count; i++)
            {
                var hit = Hits[i];
                if (hit.normal.y < .6f) continue;
                if (hit.collider is CharacterController || hit.collider.transform.IsChildOf(_actor.transform)) continue;
                if (hit.collider.GetComponentInParent<NetworkPlayerCharacter>() != null) continue;
                if (hit.distance < best) { best = hit.distance; point = hit.point; found = true; }
            }
            return found;
        }

        private void Bind(MotionDriver motion)
        {
            _boundRig = motion.ActiveRig;
            _left = new Arm { upper = motion.ActiveBone("upperarm_l"), lower = motion.ActiveBone("lowerarm_l"), hand = motion.ActiveBone("hand_l") };
            _right = new Arm { upper = motion.ActiveBone("upperarm_r"), lower = motion.ActiveBone("lowerarm_r"), hand = motion.ActiveBone("hand_r") };
            if (!_left.upper || !_left.lower || !_left.hand || !_right.upper || !_right.lower || !_right.hand) _left = _right = null;
        }
    }
}
