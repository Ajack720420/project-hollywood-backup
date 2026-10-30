using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// One doorway of a D train car (platform side). While the train stands at the first stop of its run with its doors
    /// open, anyone on the platform beside it can step aboard (SubwayRules.CanBoard): they ride hidden in the car to the next
    /// station and step off there. At the last stop the doors only let people out. Moves with its car (SubwayTrainPresenter).
    /// </summary>
    public sealed class SubwayDoor : MonoBehaviour, IInteractable
    {
        /// <summary>0 eastbound, 1 westbound (SubwayTrainPresenter's train index), and which car of it.</summary>
        public int train, car;

        private SubwayRules.Train State => SubwayTrainPresenter.Active != null ? SubwayTrainPresenter.Active.Trains[train] : default;

        public string GetPromptText(NetworkPlayerCharacter player)
        {
            var state = State;
            int next = SubwayRules.NextStation(state);
            return next < 0 ? string.Empty : $"[F] Board the D to {WhitePartyLayout.StationNames[next]}";
        }

        public bool CanInteract(NetworkPlayerCharacter player)
        {
            if (player == null || !player.IsAlive.Value || player.IsHidden.Value || player.IsRidingTrain || player.IsDealt || player.IsCarryingGuest) return false;
            if (player.Role.Value != PlayerRole.Survivor && player.Role.Value != PlayerRole.Hunter) return false;
            var state = State;
            if (!SubwayRules.CanBoard(state)) return false;
            // On the platform beside this doorway, not down on the tracks.
            var offset = player.transform.position - transform.position;
            return Mathf.Abs(player.transform.position.y - WhitePartyLayout.PlatformY) < .6f && new Vector2(offset.x, offset.z).magnitude < 2.4f;
        }

        public void InteractServer(NetworkPlayerCharacter player)
        {
            if (!CanInteract(player)) return;
            player.BoardTrainServer(train, car);
        }
    }
}
