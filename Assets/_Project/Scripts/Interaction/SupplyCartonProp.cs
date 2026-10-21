using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;

namespace ProjectHollywood.Interaction
{
    /// <summary>
    /// A sealed Wal-Debt supply carton a guest can carry and set down, or take to a picked-clean shelf to restock it.
    /// Scene object driven by replicated state (MatchStateNetwork.MechanicsProp*): every peer places it at its home, at
    /// its last resting pose, or between the carrier's hands. It only has a trigger, so a dropped carton never blocks a
    /// doorway, a hiding spot or bot navigation.
    /// </summary>
    public sealed class SupplyCartonProp : MonoBehaviour, IInteractable
    {
        public int propIndex = 1;
        public Vector3 halfExtents = new Vector3(.24f, .17f, .2f);
        public Transform visual;
        private Vector3 _homePosition; private Quaternion _homeRotation; private bool _homeKnown;
        private Collider _trigger; private Renderer[] _renderers;

        public Vector3 HomePosition { get { EnsureHome(); return _homePosition; } }
        public Quaternion HomeRotation { get { EnsureHome(); return _homeRotation; } }

        private void Awake() { EnsureHome(); _trigger = GetComponent<Collider>(); _renderers = GetComponentsInChildren<Renderer>(true); }
        private void EnsureHome() { if (_homeKnown) return; _homeKnown = true; _homePosition = transform.position; _homeRotation = transform.rotation; }

        public string GetPromptText(NetworkPlayerCharacter player) =>
            player != null && player.Role.Value == PlayerRole.Survivor ? "[F] Pick up the supply carton" : string.Empty;

        public bool CanInteract(NetworkPlayerCharacter player)
        {
            if (player == null || player.Role.Value != PlayerRole.Survivor || !player.IsAlive.Value || player.IsHidden.Value ||
                player.Hold.Value.kind != HoldKind.None || player.BodyActionLocksInteraction) return false;
            var world = MechanicsWorldDirector.Instance;
            if (world == null || !world.PropAvailable(propIndex)) return false;
            return (player.transform.position - transform.position).sqrMagnitude <= 2.2f * 2.2f;
        }

        public void InteractServer(NetworkPlayerCharacter player)
        {
            if (player != null && player.IsServer) player.TryPickUpCartonServer(this);
        }

        // Every peer, after animation: put the carton where the replicated state says it is.
        public void Present(PropState state, NetworkPlayerCharacter holder)
        {
            EnsureHome();
            bool consumed = (state.flags & PropState.Consumed) != 0;
            bool visible = !consumed && (holder == null || holder.IsAlive.Value && !holder.IsHidden.Value);
            if (_renderers != null) foreach (var r in _renderers) if (r) r.enabled = visible;
            if (_trigger) _trigger.enabled = !consumed && holder == null;
            if (consumed) return;
            if (holder != null)
            {
                transform.SetPositionAndRotation(CarryPose(holder, out var rotation), rotation);
                return;
            }
            if ((state.flags & PropState.Placed) != 0) transform.SetPositionAndRotation(state.position, Quaternion.Euler(0, state.yaw, 0));
            else transform.SetPositionAndRotation(_homePosition, _homeRotation);
        }

        // Between the carrier's palms, a little in front of the chest; falls back to a chest-height pose without a rig.
        public Vector3 CarryPose(NetworkPlayerCharacter holder, out Quaternion rotation)
        {
            rotation = Quaternion.Euler(0, holder.transform.eulerAngles.y, 0);
            var hands = holder.GetComponent<MechanicsPresentation>();
            if (hands != null && hands.TryGetHands(out var left, out var right))
            {
                Vector3 mid = (left.position + right.position) * .5f;
                // The pivot is at the carton's base: hang it so the palms hold its sides.
                return mid + rotation * Vector3.forward * .06f - Vector3.up * halfExtents.y;
            }
            return holder.transform.position + rotation * new Vector3(0, .95f, .42f);
        }
    }
}
