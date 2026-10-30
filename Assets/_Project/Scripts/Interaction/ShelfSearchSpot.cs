using System.Collections.Generic;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;

namespace ProjectHollywood.Interaction
{
    /// <summary>
    /// A searchable Wal-Debt shelf that hands out one existing supply (medkit, energy drink, cooking oil...) and then
    /// restocks on a timer, or straight away when a guest carries a supply carton to it. The host reserves the shelf
    /// for one searcher, grants on completion only, and replicates the restock time through MatchStateNetwork.
    /// </summary>
    public sealed class ShelfSearchSpot : MonoBehaviour, IInteractable, IInteractionAvailability
    {
        public int spotIndex;
        public PickupItemType reward = PickupItemType.Medkit;
        public string label = "top shelf";
        [Tooltip("Where the searcher stands; its forward faces the shelf.")]
        public Transform standPoint;

        private static readonly Dictionary<int, NetworkPlayerCharacter> Searchers = new Dictionary<int, NetworkPlayerCharacter>();

        public Vector3 StandPoint => standPoint ? standPoint.position : transform.position;
        /// <summary>What a search finds now: a bat shelf gives its bat once a match, then medkits (bats are scarce).</summary>
        public PickupItemType Reward => reward == PickupItemType.BaseballBat && MatchStateNetwork.Instance != null && MatchStateNetwork.Instance.ShelfBatGiven.Value
            ? PickupItemType.Medkit : reward;
        public float FacingYaw => standPoint ? standPoint.eulerAngles.y : transform.eulerAngles.y;

        public static string RewardName(PickupItemType type) => type switch
        {
            PickupItemType.Medkit => "a medkit",
            PickupItemType.BaseballBat => "a baseball bat",
            PickupItemType.BabyOil => "baby oil",
            _ => UniqueItemRules.Name(type),
        };

        public bool HasAvailableAction(NetworkPlayerCharacter player)
        {
            bool ready = MechanicsWorldDirector.Instance == null || MechanicsWorldDirector.Instance.ShelfReady(spotIndex);
            return player != null && (player.Hold.Value.kind == HoldKind.Carton ? !ready : ready);
        }

        public string GetPromptText(NetworkPlayerCharacter player)
        {
            if (player == null || player.Role.Value != PlayerRole.Survivor) return string.Empty;
            var world = MechanicsWorldDirector.Instance;
            bool ready = world == null || world.ShelfReady(spotIndex);
            if (player.Hold.Value.kind == HoldKind.Carton)
                return ready ? $"The {label} is fully stocked" : $"[F] Restock the {label}";
            if (ready) return $"[F] Search the {label} ({RewardName(Reward)})";
            return $"The {label} is picked clean ({Mathf.CeilToInt(world.ShelfRestockIn(spotIndex))}s) — bring a supply carton";
        }

        public bool CanInteract(NetworkPlayerCharacter player) =>
            player != null && player.Role.Value == PlayerRole.Survivor && player.IsAlive.Value && !player.IsHidden.Value &&
            (player.Hold.Value.kind == HoldKind.None || player.Hold.Value.kind == HoldKind.Carton) && !player.BodyActionLocksInteraction &&
            (player.transform.position - StandPoint).sqrMagnitude <= 2.1f * 2.1f;

        public void InteractServer(NetworkPlayerCharacter player)
        {
            if (player != null && player.IsServer) player.InteractShelfServer(this);
        }

        public static bool TryReserveServer(ShelfSearchSpot spot, NetworkPlayerCharacter player)
        {
            if (Searchers.TryGetValue(spot.spotIndex, out var current) && current != null && current != player && current.IsSpawned &&
                current.IsBodyAction(BodyActionKind.Search) && current.SearchingSpot == spot) return false;
            Searchers[spot.spotIndex] = player;
            return true;
        }

        public static void ReleaseServer(ShelfSearchSpot spot, NetworkPlayerCharacter player)
        {
            if (spot != null && Searchers.TryGetValue(spot.spotIndex, out var current) && (current == player || current == null))
                Searchers.Remove(spot.spotIndex);
        }
    }
}
