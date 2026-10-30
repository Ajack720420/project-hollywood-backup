using System.Collections.Generic;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.AI;

namespace ProjectHollywood.Interaction
{
    /// <summary>
    /// The one pushable Wal-Debt shopping cart. While pushed, its pose is a fixed offset in front of the pusher (so every
    /// peer derives it from the pusher's replicated transform); at rest it uses the replicated resting pose. The host
    /// moves the pusher and sweeps this box against the world, keeps it inside the store and never lets it overlap
    /// another player. It is left out of the bot navigation bake and carves the navmesh only while parked.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public sealed class ShoppingCartProp : MonoBehaviour, IInteractable
    {
        public int propIndex;
        [Tooltip("Distance from the pusher's feet to this transform, measured along the cart's forward.")]
        public float pushDistance = MechanicsRules.CartHandleDistance;
        [Tooltip("World-space area the cart may be pushed around in (the store interior).")]
        public Bounds zone = new Bounds(Vector3.zero, Vector3.one * 10000);

        private static readonly List<ShoppingCartProp> All = new List<ShoppingCartProp>();
        private BoxCollider _body; private NavMeshObstacle _obstacle;
        private Vector3 _homePosition; private float _homeYaw; private bool _homeKnown;

        public BoxCollider Body => _body ? _body : _body = GetComponent<BoxCollider>();
        public Vector3 HomePosition { get { EnsureHome(); return _homePosition; } }
        public float HomeYaw { get { EnsureHome(); return _homeYaw; } }

        public static ShoppingCartProp ByIndex(int index)
        {
            for (int i = 0; i < All.Count; i++) if (All[i] && All[i].propIndex == index) return All[i];
            return null;
        }

        private void Awake() { EnsureHome(); _obstacle = GetComponent<NavMeshObstacle>(); }
        private void OnEnable() { if (!All.Contains(this)) All.Add(this); }
        private void OnDisable() { All.Remove(this); }
        private void EnsureHome() { if (_homeKnown) return; _homeKnown = true; _homePosition = transform.position; _homeYaw = transform.eulerAngles.y; }

        public Vector3 StandPoint(Vector3 cartPosition, float cartYaw) => cartPosition - Quaternion.Euler(0, cartYaw, 0) * Vector3.forward * pushDistance;
        public Vector3 CartPosition(Vector3 pusherPosition, float yaw) => pusherPosition + Quaternion.Euler(0, yaw, 0) * Vector3.forward * pushDistance;
        public bool InZone(Vector3 p) => zone.Contains(new Vector3(p.x, zone.center.y, p.z));

        public string GetPromptText(NetworkPlayerCharacter player) => player != null ? "[F] Push the cart" : string.Empty;

        public bool CanInteract(NetworkPlayerCharacter player)
        {
            if (player == null || !player.IsAlive.Value || player.IsHidden.Value || player.Hold.Value.kind != HoldKind.None || player.BodyActionLocksInteraction) return false;
            var world = MechanicsWorldDirector.Instance;
            if (world == null || !world.PropAvailable(propIndex)) return false;
            Vector3 stand = StandPoint(transform.position, transform.eulerAngles.y);
            return (player.transform.position - stand).sqrMagnitude <= 1.9f * 1.9f;
        }

        public void InteractServer(NetworkPlayerCharacter player)
        {
            if (player != null && player.IsServer) player.TryGrabCartServer(this);
        }

        // True when the cart box at this pose touches nothing but itself, the pusher and triggers.
        public bool PoseClear(Vector3 position, float yaw, Transform pusher)
        {
            var box = Body;
            var rotation = Quaternion.Euler(0, yaw, 0);
            Vector3 centre = position + rotation * Vector3.Scale(box.center, transform.lossyScale);
            Vector3 half = Vector3.Scale(box.size, transform.lossyScale) * .5f - Vector3.one * .02f;
            int n = Physics.OverlapBoxNonAlloc(centre, half, Hits, rotation, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (n == Hits.Length) return false;
            for (int i = 0; i < n; i++)
            {
                var t = Hits[i].transform;
                if (t.IsChildOf(transform) || (pusher != null && t.IsChildOf(pusher))) continue;
                return false;
            }
            return true;
        }
        private static readonly Collider[] Hits = new Collider[32];

        // Every peer: place the cart from the replicated state (pushed, parked or at home).
        public void Present(PropState state, NetworkPlayerCharacter pusher)
        {
            EnsureHome();
            Vector3 position; float yaw;
            if (pusher != null && pusher.Hold.Value.kind == HoldKind.Cart && !pusher.IsBodyAction(BodyActionKind.PushEnter))
            { yaw = pusher.transform.eulerAngles.y; position = CartPosition(pusher.transform.position, yaw); }
            else if ((state.flags & PropState.Placed) != 0) { position = state.position; yaw = state.yaw; }
            else { position = _homePosition; yaw = _homeYaw; }
            SetPose(position, yaw);
            if (_obstacle) _obstacle.carving = pusher == null;
        }

        public void SetPose(Vector3 position, float yaw) => transform.SetPositionAndRotation(position, Quaternion.Euler(0, yaw, 0));
    }
}
