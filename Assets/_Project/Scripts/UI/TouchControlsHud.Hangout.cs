using ProjectHollywood.Gameplay;
using ProjectHollywood.Player;
using UnityEngine;

namespace ProjectHollywood.UI
{
    /// <summary>
    /// The touch controls at a hangout (HangoutTouchRules): the GUN button beside ATTACK's cluster, and in a car the pedals,
    /// with ATTACK moved aside as the horn and JUMP as the handbrake. The labels come from TouchControlRules.Look, the
    /// context list from HangoutTouchRules.FilterContext; this file builds the buttons and moves the two core ones.
    /// </summary>
    public sealed partial class TouchControlsHud
    {
        private bool _drivingLayout;

        private void BuildHangoutButtons()
        {
            // Always in reach, not behind MORE (TouchControlRules.ShowPhoneContext); hidden until a hangout is live.
            _context[TouchButton.Gun] = Button(_cluster, TouchButton.Gun, "GUN", BottomRight, HangoutTouchRules.GunSpot, HangoutTouchRules.GunSize);
            // The pedals are held: gas for as long as the thumb is down.
            _context[TouchButton.Gas] = Button(_cluster, TouchButton.Gas, "GAS", BottomRight, HangoutTouchRules.GasSpot, HangoutTouchRules.GasSize, hold: true);
            _context[TouchButton.Reverse] = Button(_cluster, TouchButton.Reverse, "REVERSE", BottomRight, HangoutTouchRules.ReverseSpot, HangoutTouchRules.ReverseSize, hold: true);
            // A tap turns the car radio to the next preset (CarRadioRules), for the driver and passengers alike.
            _context[TouchButton.Radio] = Button(_cluster, TouchButton.Radio, "RADIO", BottomRight, HangoutTouchRules.RadioSpot, HangoutTouchRules.RadioSize);
            foreach (var button in new[] { TouchButton.Gun, TouchButton.Gas, TouchButton.Reverse, TouchButton.Radio }) _context[button].SetActive(false);
        }

        // Each frame, after the context buttons: in a car only USE, and for the driver the horn and the handbrake (ATTACK and
        // JUMP, moved clear of the pedals); on foot everything as before.
        private void UpdateHangoutTouch(bool playing)
        {
            bool hangout = playing && Networking.MatchStateNetwork.HangoutLive;
            var car = hangout ? _player.RidingVehicle : null;
            bool riding = car != null, driver = riding && car.SeatOf(_player) == 0;
            bool driving = HangoutTouchRules.DrivingLayout(hangout, riding, driver);
            if (driving != _drivingLayout)
            {
                _drivingLayout = driving;
                PlaceCore(TouchButton.Attack, driving); PlaceCore(TouchButton.Jump, driving);
            }
            ShowCore(TouchButton.Attack, hangout, riding, driver);
            ShowCore(TouchButton.Jump, hangout, riding, driver);
            if (riding) _views[TouchButton.Crouch].image.gameObject.SetActive(false);
        }

        private void ShowCore(TouchButton button, bool hangout, bool riding, bool driver)
        {
            var go = _views[button].image.gameObject;
            bool shown = HangoutTouchRules.CoreButtonShown(button, hangout, riding, driver);
            if (go.activeSelf != shown) go.SetActive(shown);
        }

        private void PlaceCore(TouchButton button, bool driving)
        {
            var view = _views[button];
            HangoutTouchRules.CoreSpot(button, driving, out Vector2 centre, out float size);
            var rect = view.image.rectTransform;
            rect.anchoredPosition = centre; rect.sizeDelta = new Vector2(size, size);
            bool big = size >= 100f;
            view.text.fontSize = big ? 20 : 14; view.detailSize = big ? 13 : 10;
        }
    }
}
