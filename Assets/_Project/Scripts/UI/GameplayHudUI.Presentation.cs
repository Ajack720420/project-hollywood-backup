using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    public partial class GameplayHudUI
    {
        private bool _developerHud, _showRoster, _showHelp;
        private RectTransform _help;
        private static string MapLabel => SceneManager.GetActiveScene().name switch
        { "DetroitNeighborhood" => "NEIGHBORHOOD", "Mansion" or "PrototypeMansion" => "MANSION", "NetworkTest" => "TEST ARENA", _ => "MATCH" };
        private void BuildHelp(Transform parent)
        {
            _help = UiFactory.CreatePanel(parent, "Controls help", new Vector2(.30f,.27f), new Vector2(.70f,.73f), Vector2.zero, Vector2.zero, new Color(.04f,.06f,.09f,.95f));
            UiFactory.CreateText(_help,"Help text", $"CONTROLS\n\nWASD move · Mouse look · Shift sprint\nF interact · Space jump/vault · C crouch\n1 / 2 / 3 select equipment · LMB use selected\nG oil gun · B throw oil · H heal\nR spray · T rush · X switch mode\nY time ray · Enter reveal · I cloak · Esc pause\n\nController: {YNArsenalControls.NorthLabel(GameControls.PlayStation)} cycles equipment.\n{GameControls.LT} + {YNArsenalControls.NorthLabel(GameControls.PlayStation)} toggles Hunter switch mode.\n{GameControls.RT} uses selected · {GameControls.LT} fires freeze/oil · {GameControls.RB} throws oil\nD-pad: up cloak / down heal / left spray / right rush\n\nF1 close help · F2 roster · F3 show/hide HUD", 16, TextAnchor.MiddleCenter, Color.white, Vector2.zero, Vector2.one, new Vector2(14,12),new Vector2(-14,-12));
            _help.gameObject.SetActive(false);
        }
        private void UpdatePresentationHud(MatchStateNetwork match)
        {
            var keyboard = Keyboard.current;
            if (keyboard != null)
            {
                bool menuOpen = PlayerMenuUI.IsOpen;
                if (IsGameplayHudVisible && !menuOpen && keyboard.f1Key.wasPressedThisFrame) _showHelp = !_showHelp;
                if (IsGameplayHudVisible && !menuOpen && keyboard.f2Key.wasPressedThisFrame) _showRoster = !_showRoster;
                if (keyboard.f3Key.wasPressedThisFrame && !menuOpen) ToggleGameplayHud();
                if (Debug.isDebugBuild && keyboard.f9Key.wasPressedThisFrame) _developerHud = !_developerHud;
            }
            bool playing = match.Phase.Value == MatchPhase.Playing;
            _rosterText.transform.parent.gameObject.SetActive(!playing || (_showRoster && IsGameplayHudVisible));
            _help.gameObject.SetActive(_showHelp && playing && IsGameplayHudVisible && !PlayerMenuUI.IsOpen);
        }
        private string CompactVitals(NetworkPlayerCharacter player, int maxHp)
        {
            string state = player.IsStunned.Value ? $" · STUN {player.StunRemaining.Value:0.0}s" :
                player.IsHidden.Value ? " · HIDDEN" : player.IsOilSlowed.Value ? $" · SLOWED {player.OilSlowRemaining.Value:0.0}s" : "";
            string action = player.ActionBusy ? $" · {player.ActionState.Value.kind}" : "";
            string ready(float seconds) => seconds > 0 ? $"{seconds:0.0}s" : "READY";
            string text = $"HP {player.Health.Value}/{maxHp}{state}\n";
            if (player.Role.Value == PlayerRole.Hunter)
            {
                string spray = OilArsenalRules.SprayUnlocked(player.OilEliminations.Value) ? ready(player.OilSprayCooldown.Value) : "2 eliminations";
                string rush = OilArsenalRules.RushUnlocked(player.OilEliminations.Value) ? ready(player.OilRushCooldown.Value) : "3 eliminations";
                if (OilArsenalRules.SprayUnlocked(player.OilEliminations.Value) && player.OilGunPressure.Value < 3) spray = "Need 3 pressure";
                if (OilArsenalRules.RushUnlocked(player.OilEliminations.Value) && player.OilGunPressure.Value < 2) rush = "Need 2 pressure";
                text += $"{player.ActiveHunterEquipment.Value}{action} · Pressure {player.OilGunPressure.Value}/{player.OilGunCapacity} · Bottles {player.BabyOilCount.Value}\n";
                text += $"Spray {spray} · Rush {rush}\n";
                text += player.SwitchActive.Value || player.SwitchBursting ? $"Switch: {player.SwitchQueuedShots.Value} queued · {player.SwitchCharge.Value * 100:0}%" :
                    YNArsenalRules.SwitchUnlocked(player.OilEliminations.Value) ? $"Switch {player.SwitchCharge.Value * 100:0}% · {ready(player.SwitchRecoveryRemaining.Value)}" : "Switch unlocks after 1 elimination";
            }
            else
                text += $"{player.EquippedSurvivorWeapon.Value}{action} · {player.MeleeWeaponName} {player.MeleeDurability}/{player.MeleeMaxDurability} · Medkits {player.MedkitCount.Value}\n" +
                    $"Freeze {player.FreezeCharges.Value} · {ready(player.FreezeFireCooldown.Value)}   Time {player.TimeCharges.Value} · {ready(player.TimeFireCooldown.Value)}";
            return text;
        }
    }
}
