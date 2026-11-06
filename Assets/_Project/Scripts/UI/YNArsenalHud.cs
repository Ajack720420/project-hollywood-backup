using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    public sealed class YNArsenalHud : MonoBehaviour
    {
        private NetworkPlayerCharacter _player;
        private Text _readout, _notice, _reticle;
        private GameObject _panel;
        private float _noticeUntil;
        public static void Attach(NetworkPlayerCharacter player)
        {
            if (player.GetComponentInChildren<YNArsenalHud>()) return;
            var go = new GameObject("YN arsenal HUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            go.transform.SetParent(player.transform, false); go.AddComponent<YNArsenalHud>().Build(player);
        }
        private void Build(NetworkPlayerCharacter player)
        {
            _player = player; var canvas = GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 3;
            var scaler = GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            UiScale.Apply(scaler, new Vector2(1280, 720)); scaler.matchWidthOrHeight = .5f;
            var panel = UiFactory.CreatePanel(transform, "Utility arsenal", new Vector2(.68f, .58f), new Vector2(.985f, .82f), Vector2.zero, Vector2.zero, new Color(.035f, .07f, .1f, .92f));
            _panel = panel.gameObject;
            _readout = UiFactory.CreateText(panel, "Weapon status", "", 15, TextAnchor.UpperLeft, new Color(.7f, .92f, 1), Vector2.zero, Vector2.one, new Vector2(12, 8), new Vector2(-12, -8));
            _notice = UiFactory.CreateText(transform, "Ray confirmation", "", 20, TextAnchor.MiddleCenter, new Color(.4f, .9f, 1), new Vector2(.22f, .57f), new Vector2(.78f, .64f), Vector2.zero, Vector2.zero);
            _reticle = UiFactory.CreateText(transform, "Utility aiming dot", "+", 22, TextAnchor.MiddleCenter, new Color(.5f, .9f, 1), new Vector2(.48f, .48f), new Vector2(.52f, .52f), Vector2.zero, Vector2.zero);
            foreach (var graphic in GetComponentsInChildren<Graphic>()) graphic.raycastTarget = false;
        }
        public static void Notice(NetworkPlayerCharacter player, string message)
        {
            var hud = player.GetComponentInChildren<YNArsenalHud>(); if (!hud) return;
            hud._notice.text = message; hud._noticeUntil = Time.unscaledTime + 1.5f;
        }
        private string Ready(float seconds) => seconds > 0 ? $"{seconds:0.0}s" : "READY";
        private void Update()
        {
            if (!_player) return;
            bool playing = _player.IsSpawned && _player.IsAlive.Value && !_player.IsRecoveryProxy.Value &&
                MatchStateNetwork.Instance != null && MatchStateNetwork.Instance.Phase.Value == MatchPhase.Playing;
            bool survivor = _player.Role.Value == PlayerRole.Survivor;
            _panel.SetActive(false);
            // A pad's fire button doesn't care what's in hand, so holding aim brings the crosshair up as well.
            _reticle.enabled = playing && GameplayHudUI.IsEssentialHudVisible && survivor && !_player.IsHidden.Value &&
                (_player.EquippedSurvivorWeapon.Value != SurvivorWeapon.Bat || _player.HangoutAiming);
            if (!playing || !GameplayHudUI.IsEssentialHudVisible || Time.unscaledTime >= _noticeUntil) _notice.text = "";
            // The readout lives on the panel, which stays hidden (the role HUD's ability tray shows the arsenal): building
            // its text anyway was half a kilobyte of garbage every frame.
            if (!playing || !_panel.activeSelf) return;
            bool controller = GameControls.UsingController;
            string switchKey = controller ? GameControls.WheelLabel : "X";
            string fireKey = controller ? GameControls.FireLabel : "LMB / V";
            string freezeKey = controller ? GameControls.FireLabel : "G";
            string select = controller ? $"[{switchKey}] Pick Freeze / Time" : "[1] Bat   [2] Freeze ray   [3] Time gun";
            string timeKey = controller ? "Pick Time + " + fireKey : "Y";
            if (survivor)
                _readout.text = $"SURVIVOR ARSENAL · {_player.EquippedSurvivorWeapon.Value}\n{select}\n[{fireKey}] Fire selected weapon\n[{freezeKey}] Freeze: {_player.FreezeCharges.Value} shots · {Ready(_player.FreezeFireCooldown.Value)}\n[{timeKey}] Time: {_player.TimeCharges.Value} shots · {Ready(_player.TimeFireCooldown.Value)}\n2.75s freeze / 4s slow · charges per round";
            else
            {
                string state = !_player.SwitchUnlocked ? "LOCKED · IN THE POWER CASE" :
                    _player.SwitchActive.Value ? $"AIMING · [{freezeKey}] QUEUE / [{switchKey}] RELEASE" : _player.SwitchQueuedShots.Value > 0 ? "BURST FIRING" : Ready(_player.SwitchRecoveryRemaining.Value);
                string status = _player.FrozenRemaining.Value > 0 ? $"FROZEN {_player.FrozenRemaining.Value:0.0}s" :
                    _player.TimeSlowRemaining.Value > 0 ? $"TIME SLOWED {_player.TimeSlowRemaining.Value:0.0}s" :
                    _player.FreezeImmunityRemaining.Value > 0 ? $"THAW SHIELD {_player.FreezeImmunityRemaining.Value:0.0}s" : "";
                _readout.text = $"[{switchKey}] SWITCH MODE · {state}\nCHARGE {_player.SwitchCharge.Value * 100:0}% · QUEUED {_player.SwitchQueuedShots.Value}/3\nQueue oil shots, release a rapid burst.\nVisible survivors within 8m move slower.\nStuns cancel the burst.\n{status}";
            }
        }
    }
}
