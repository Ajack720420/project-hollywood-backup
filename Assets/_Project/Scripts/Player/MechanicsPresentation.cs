using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;
using UnityEngine;

namespace ProjectHollywood.Player
{
    // Per-character visuals for the animation mechanics, run after the motion layer has posed the rig: finds the active
    // rig's hands (the carried carton and pushed cart are fitted to them by their own components) and puts a Combover
    // cup in the drinking hand while a soda is being drunk (weapon presenters stow held items via
    // NetworkPlayerCharacter.HandsOccupiedByMechanics), and closes both hands onto the cart's handle bar while pushing.
    // Reads replicated state only; never writes gameplay.
    [DefaultExecutionOrder(160)]
    public sealed class MechanicsPresentation : MonoBehaviour
    {
        private NetworkPlayerCharacter _actor;
        private GameObject _rigRoot;
        private Transform _handL, _handR, _head, _upperL, _upperR, _lowerL, _lowerR;
        private float _cartGrip;
        private GameObject _cup;

        public static void Attach(NetworkPlayerCharacter actor)
        {
            if (actor.GetComponent<MechanicsPresentation>()) return;
            actor.gameObject.AddComponent<MechanicsPresentation>()._actor = actor;
        }

        private void RefreshRig()
        {
            if (_actor == null) return;
            var root = _actor.Role.Value == PlayerRole.Hunter ? _actor.hunterVisualRoot : _actor.survivorVisualRoot;
            if (root == _rigRoot) return;
            _rigRoot = root; _handL = _handR = _head = _upperL = _upperR = _lowerL = _lowerR = null;
            if (!root) return;
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "hand_l" && !_handL) _handL = t;
                else if (t.name == "hand_r" && !_handR) _handR = t;
                else if (t.name == "head" && !_head) _head = t;
                else if (t.name == "upperarm_l" && !_upperL) _upperL = t;
                else if (t.name == "upperarm_r" && !_upperR) _upperR = t;
                else if (t.name == "lowerarm_l" && !_lowerL) _lowerL = t;
                else if (t.name == "lowerarm_r" && !_lowerR) _lowerR = t;
            }
        }

        public bool TryGetHands(out Transform left, out Transform right)
        {
            RefreshRig();
            left = _handL; right = _handR;
            return _handL && _handR && _rigRoot && _rigRoot.activeInHierarchy;
        }

        private void LateUpdate()
        {
            if (_actor == null || !_actor.IsSpawned) return;
            RefreshRig();
            GripCart();
            bool drinking = _actor.IsBodyAction(BodyActionKind.Drink) && _rigRoot && _rigRoot.activeInHierarchy;
            bool rightHanded = drinking && _actor.BodyAction.Value.variant == 1;
            if (!drinking) { if (_cup) _cup.SetActive(false); return; }
            // The standing drink reuses the drinking clip (left hand); the seated sip lifts the right hand.
            var hand = rightHanded ? _handR : _handL;
            if (!hand) return;
            if (!_cup) _cup = MechanicsPropMeshes.BuildCup(transform);
            _cup.SetActive(true);
            // Upright in the palm, tipping toward the mouth as the hand comes up to the face.
            float lift = _head ? Mathf.InverseLerp(.45f, .1f, Vector3.Distance(hand.position, _head.position)) : 0;
            Vector3 toFace = _head ? (_head.position - hand.position) : transform.forward;
            Vector3 up = Vector3.Slerp(Vector3.up, Vector3.ProjectOnPlane(-toFace, Vector3.up).normalized + Vector3.up * .3f, lift * .85f).normalized;
            Vector3 palm = hand.position + (hand.position - (hand.parent ? hand.parent.position : hand.position)).normalized * .05f;
            _cup.transform.SetPositionAndRotation(palm - up * .07f, Quaternion.LookRotation(Vector3.ProjectOnPlane(transform.forward, up), up));
        }

        // The push clips are a generic heavy-object shove; this pins both hands to the actual handle bar (the top back
        // edge of the cart's box), fading in over the take-hold and out over the let-go.
        private void GripCart()
        {
            float target = 0; ShoppingCartProp cart = null;
            if (_actor.IsPushingCart && _actor.IsAlive.Value && (cart = ShoppingCartProp.ByIndex(_actor.Hold.Value.id)) != null)
            {
                var a = _actor.BodyAction.Value; float e = _actor.BodyActionElapsed / Mathf.Max(.01f, a.duration);
                target = _actor.IsBodyAction(BodyActionKind.PushEnter) ? Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.25f, .8f, e))
                    : _actor.IsBodyAction(BodyActionKind.PushExit) ? 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.1f, .6f, e)) : 1;
            }
            _cartGrip = Mathf.MoveTowards(_cartGrip, target, Time.deltaTime / .15f);
            if (_cartGrip <= .001f || cart == null || !_upperL || !_upperR || !_lowerL || !_lowerR || !_handL || !_handR) return;
            // Pushed, the cart is presented later this frame at a fixed offset from the pusher; use that pose directly.
            Vector3 position = cart.transform.position; Quaternion rotation = cart.transform.rotation;
            if (!_actor.IsBodyAction(BodyActionKind.PushEnter))
            {
                float yaw = _actor.transform.eulerAngles.y;
                position = cart.CartPosition(_actor.transform.position, yaw); rotation = Quaternion.Euler(0, yaw, 0);
            }
            var box = cart.Body; Vector3 back = box.center + new Vector3(0, box.size.y * .5f - .04f, -box.size.z * .5f + .03f);
            float half = Mathf.Min(.2f, box.size.x * .35f);
            Vector3 down = -_actor.transform.up, outward = _actor.transform.right;
            Reach(_upperL, _lowerL, _handL, position + rotation * (back - Vector3.right * half), down - outward * .5f, _cartGrip);
            Reach(_upperR, _lowerR, _handR, position + rotation * (back + Vector3.right * half), down + outward * .5f, _cartGrip);
        }

        // Two-bone IK (shoulder, elbow, wrist): set the elbow angle for the reach, then swing the upper arm onto the target.
        // The clip's elbow direction and the hand's own orientation are kept; out of reach, the arm straightens.
        private static void Reach(Transform upper, Transform lower, Transform hand, Vector3 target, Vector3 pole, float weight)
        {
            Vector3 a = upper.position, b = lower.position, c = hand.position;
            Quaternion handRotation = hand.rotation;
            Vector3 t = Vector3.Lerp(c, target, weight);
            float lab = (b - a).magnitude, lcb = (c - b).magnitude;
            if (lab < 1e-4f || lcb < 1e-4f) return;
            float lat = Mathf.Clamp((t - a).magnitude, .01f, (lab + lcb) * .999f);
            float elbowNow = Vector3.Angle(a - b, c - b);
            float elbowWanted = Mathf.Acos(Mathf.Clamp((lab * lab + lcb * lcb - lat * lat) / (2 * lab * lcb), -1, 1)) * Mathf.Rad2Deg;
            Vector3 hinge = Vector3.Cross(a - b, c - b);
            if (hinge.sqrMagnitude < 1e-8f) hinge = Vector3.Cross(c - a, pole);
            if (hinge.sqrMagnitude > 1e-8f) lower.rotation = Quaternion.AngleAxis(elbowWanted - elbowNow, hinge.normalized) * lower.rotation;
            upper.rotation = Quaternion.FromToRotation(hand.position - a, t - a) * upper.rotation;
            hand.rotation = handRotation;
        }

        private void OnDestroy()
        {
            if (_cup) Destroy(_cup);
        }
    }
}
