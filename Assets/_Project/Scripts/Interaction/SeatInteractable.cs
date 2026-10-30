using System.Collections.Generic;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Player;
using UnityEngine;

namespace ProjectHollywood.Interaction
{
    /// <summary>
    /// An authored seat on existing furniture (Combover chairs). Plain scene component, not a network object: the host
    /// reserves it for one player at a time, and every peer reads occupancy from the occupant's replicated Hold state.
    /// The transform sits on the approach point, so the interact prompt picks the chair the player is standing at.
    /// </summary>
    public sealed class SeatInteractable : MonoBehaviour, IInteractable, IInteractionAvailability
    {
        public int seatId;
        [Tooltip("Pelvis target on the cushion; its forward is the way a seated person faces.")]
        public Transform seatPoint;
        [Tooltip("Floor point in front of the seat where sitting down starts and standing up normally ends.")]
        public Transform approachPoint;
        [Tooltip("Further floor points to stand up to when the approach point is blocked.")]
        public Transform[] exitPoints = new Transform[0];
        [Tooltip("Reserved for ambient customers; players cannot use it.")]
        public bool npcOnly;
        public string displayName = "chair";

        private static readonly List<SeatInteractable> All = new List<SeatInteractable>();
        private static readonly Dictionary<int, NetworkPlayerCharacter> Occupants = new Dictionary<int, NetworkPlayerCharacter>();

        public static SeatInteractable ById(int id)
        {
            for (int i = 0; i < All.Count; i++) if (All[i] && All[i].seatId == id) return All[i];
            return null;
        }

        private void OnEnable() { if (!All.Contains(this)) All.Add(this); }
        private void OnDisable() { All.Remove(this); }

        public float FacingYaw => seatPoint ? seatPoint.eulerAngles.y : transform.eulerAngles.y;
        public Vector3 PelvisTarget => seatPoint ? seatPoint.position : transform.position;
        public Vector3 ApproachPoint => approachPoint ? approachPoint.position : transform.position;
        // Where the capsule stands while seated: on the floor under the pelvis target (the seated clips are baked with
        // the pelvis centred over the root, so this puts the pelvis on the cushion).
        public Vector3 SeatFeet { get { var p = PelvisTarget; return new Vector3(p.x, ApproachPoint.y, p.z); } }

        // Any peer: the player sitting here according to replicated state (allocation-free; used by prompts).
        public NetworkPlayerCharacter Occupant
        {
            get
            {
                var actors = NetworkPlayerCharacter.MechanicsActors;
                for (int i = 0; i < actors.Count; i++)
                {
                    var a = actors[i];
                    if (a && a.IsSpawned && a.Hold.Value.kind == HoldKind.Seat && a.Hold.Value.id == seatId) return a;
                }
                return null;
            }
        }

        public bool HasAvailableAction(NetworkPlayerCharacter player) => Occupant == null || Occupant == player;

        public string GetPromptText(NetworkPlayerCharacter player)
        {
            if (player == null || npcOnly) return string.Empty;
            var occupant = Occupant;
            if (occupant != null && occupant != player) return "Seat taken";
            return "[F] Sit down";
        }

        // True while someone else sits here too, so the player gets "Seat taken" instead of nothing.
        public bool CanInteract(NetworkPlayerCharacter player) =>
            player != null && !npcOnly && player.IsAlive.Value && !player.IsHidden.Value && player.Hold.Value.kind == HoldKind.None &&
            !player.BodyActionLocksInteraction && (player.transform.position - ApproachPoint).sqrMagnitude <= 1.7f * 1.7f;

        public void InteractServer(NetworkPlayerCharacter player)
        {
            if (player != null && player.IsServer) player.TrySitServer(this);
        }

        // ---------------------------------------------------------------- host reservations
        public static bool TryReserveServer(SeatInteractable seat, NetworkPlayerCharacter player)
        {
            if (seat == null || player == null) return false;
            if (Occupants.TryGetValue(seat.seatId, out var current) && current != player)
            {
                bool stale = current == null || !current.IsSpawned || current.Hold.Value.kind != HoldKind.Seat || current.Hold.Value.id != seat.seatId;
                if (!stale) return false;
            }
            Occupants[seat.seatId] = player;
            return true;
        }

        public static void ReleaseServer(NetworkPlayerCharacter player)
        {
            if (player == null) return;
            var seats = ListPool;
            seats.Clear();
            foreach (var kv in Occupants) if (kv.Value == player || kv.Value == null) seats.Add(kv.Key);
            foreach (var id in seats) Occupants.Remove(id);
        }
        private static readonly List<int> ListPool = new List<int>(4);

        public static NetworkPlayerCharacter ReservedBy(int seatId) => Occupants.TryGetValue(seatId, out var p) ? p : null;

        // Somebody else's body is already in the seat volume (late, unreserved, or pushed in).
        public bool BlockedByOtherPlayer(NetworkPlayerCharacter player)
        {
            int n = Physics.OverlapSphereNonAlloc(SeatFeet + Vector3.up * .9f, .32f, Hits, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var other = Hits[i].GetComponentInParent<NetworkPlayerCharacter>();
                if (other != null && other != player) return true;
            }
            return false;
        }
        private static readonly Collider[] Hits = new Collider[16];

        // A collision-checked floor point to stand up to: the approach point first, then the authored side exits.
        public bool TryFindExit(NetworkPlayerCharacter player, float radius, out Vector3 exit)
        {
            if (Clear(ApproachPoint, player, radius)) { exit = ApproachPoint; return true; }
            foreach (var t in exitPoints) if (t && Clear(t.position, player, radius)) { exit = t.position; return true; }
            exit = ApproachPoint; return false;
        }

        // Last resort when an interruption forces the sitter up: the nearest clear spot around the chair, else the approach.
        public Vector3 FallbackExit(NetworkPlayerCharacter player, float radius)
        {
            if (TryFindExit(player, radius, out var exit)) return exit;
            for (float r = .5f; r <= 1.6f; r += .35f)
                for (int a = 0; a < 12; a++)
                {
                    var p = ApproachPoint + Quaternion.Euler(0, a * 30f, 0) * Vector3.forward * r;
                    if (Clear(p, player, radius) && GameplayPhysics.HasLineOfSight(SeatFeet + Vector3.up, p + Vector3.up, player.transform, null)) return p;
                }
            return ApproachPoint;
        }

        private static bool Clear(Vector3 p, NetworkPlayerCharacter player, float radius) =>
            GameplayPhysics.CanOccupy(p, 1.8f, radius, player.transform);

#if UNITY_EDITOR
        private void OnDrawGizmosSelected()
        {
            Gizmos.color = npcOnly ? Color.gray : Color.cyan;
            Gizmos.DrawWireSphere(PelvisTarget, .12f); Gizmos.DrawLine(PelvisTarget, PelvisTarget + Quaternion.Euler(0, FacingYaw, 0) * Vector3.forward * .4f);
            Gizmos.color = Color.green; Gizmos.DrawWireSphere(ApproachPoint, .2f);
            Gizmos.color = Color.yellow; foreach (var t in exitPoints) if (t) Gizmos.DrawWireSphere(t.position, .2f);
        }
#endif
    }
}
