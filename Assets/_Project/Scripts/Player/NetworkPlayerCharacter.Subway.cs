using ProjectHollywood.Gameplay;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Player
{
    // Riding the White Party's D train (SubwayDoor, SubwayTrainPresenter): aboard, a character is hidden in the car (out of
    // reach, out of sight) while the train runs to the next station, and their own camera rides along inside it; the host
    // lets them off on the platform when the doors open there.
    public partial class NetworkPlayerCharacter
    {
        /// <summary>The train this character is riding (0 eastbound, 1 westbound; -1 none) and which of its cars.</summary>
        public NetworkVariable<sbyte> RidingTrain = new NetworkVariable<sbyte>(-1, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public NetworkVariable<byte> RideCar = new NetworkVariable<byte>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public bool IsRidingTrain => RidingTrain.Value >= 0;
        /// <summary>Host: the trip of the train they boarded (a rider still aboard after it has gone is let off anyway).</summary>
        public long RideTripServer { get; private set; }

        /// <summary>Server: step aboard a train standing at a platform with its doors open.</summary>
        public void BoardTrainServer(int train, int car)
        {
            var presenter = SubwayTrainPresenter.Active;
            if (!IsServer || presenter == null || IsRidingTrain || IsHidden.Value || !IsAlive.Value) return;
            var state = presenter.Trains[train];
            int next = SubwayRules.NextStation(state);
            if (next < 0) return;
            RideTripServer = state.trip;
            RidingTrain.Value = (sbyte)train; RideCar.Value = (byte)car;
            IsHidden.Value = true;
            TeleportServer(presenter.CarPosition(train, car) + Vector3.up * 1.2f, transform.eulerAngles.y);
            if (!IsBot.Value) ItemNoticeRpc(new FixedString128Bytes("STAND CLEAR OF THE CLOSING DOORS. NEXT STOP: " + WhitePartyLayout.StationNames[next]));
            SubwayTrainPresenter.BoardingsServer++;
        }

        /// <summary>Server: off the train, onto the platform.</summary>
        public void LeaveTrainServer(Vector3 platform, float yaw)
        {
            if (!IsServer || !IsRidingTrain) return;
            RidingTrain.Value = -1;
            IsHidden.Value = false;
            TeleportServer(platform, yaw);
        }

        /// <summary>The local camera rides inside the car while aboard (orbiting from the middle of its floor).</summary>
        private Transform RideCameraTarget() =>
            IsRidingTrain && SubwayTrainPresenter.Active != null ? SubwayTrainPresenter.Active.CameraAnchor(RidingTrain.Value, RideCar.Value) : null;

        private string RidePrompt()
        {
            var presenter = SubwayTrainPresenter.Active;
            if (presenter == null) return "ON THE D TRAIN";
            var state = presenter.Trains[Mathf.Clamp(RidingTrain.Value, 0, 1)];
            int station = state.direction > 0 ? 1 : 0;
            return "ON THE D TRAIN — NEXT STOP: " + WhitePartyLayout.StationNames[station];
        }
    }
}
