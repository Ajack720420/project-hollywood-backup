using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.UI;
using W = ProjectHollywood.Gameplay.HangoutWorldLayout;

namespace ProjectHollywood.UI
{
    /// <summary>
    /// Pause > HANGOUT > TRAVEL, in the OPEN WORLD (HangoutWorldLayout): for people on foot, a jump to Four Corners or to the
    /// end of any road (the gates are three minutes' drive out). The host can also call off a trip's countdown here.
    /// </summary>
    public sealed partial class PlayerMenuUI
    {
        private Text _travelHelp;
        private Button _travelCancel;

        private static bool InOpenWorldScene => MatchStateNetwork.InOpenWorld;

        private void ShowHangoutTravel()
        {
            Build("TRAVEL", Page.HangoutTravel);
            _travelHelp = Label("Jump to Four Corners or to the end of a road. Drive or walk into a gate to take everyone to that map.", .075f, .79f, .925f, .88f, 15);
            for (int i = 0; i < W.PlaceCount; i++)
            {
                var place = (W.Place)i;
                float top = .765f - i * .1f;
                Button("WorldTravelButton" + i, W.PlaceName(place), .075f, top - .085f, .925f, top, () =>
                {
                    NetworkPlayerCharacter.LocalPlayer?.RequestWorldTravelRpc((byte)place);
                    Close();
                });
            }
            _travelCancel = Button("WorldTripCancelButton", "CALL OFF THE TRIP", .075f, .175f, .925f, .26f, () =>
            {
                NetworkPlayerCharacter.LocalPlayer?.RequestCancelWorldTripRpc();
                Close();
            });
            _travelCancel.gameObject.SetActive(HangoutHost);
            Button("WorldTravelBackButton", "BACK TO HANGOUT", .075f, .07f, .925f, .16f, ShowHangout);
            UpdateHangoutTravel();
            Finish("WorldTravelButton0");
        }

        private void UpdateHangoutTravel()
        {
            var match = MatchStateNetwork.Instance;
            if (_travelCancel != null) _travelCancel.interactable = HangoutHost && match != null && match.WorldTrip.Value.stage == TripStage.Countdown;
            var local = NetworkPlayerCharacter.LocalPlayer;
            if (_travelHelp != null && local != null)
            {
                var near = W.Nearest(local.transform.position.x, local.transform.position.z);
                string where = W.InHubZone(local.transform.position.x, local.transform.position.z) ? "FOUR CORNERS" : W.Info(near.land).name;
                _travelHelp.text = $"You're in {where}. Jump to Four Corners or to the end of a road.\nDrive or walk into a gate to take everyone to that map.";
            }
        }
    }
}
