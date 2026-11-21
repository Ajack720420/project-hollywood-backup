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
        // Worked out once per scene: a scene's name is a new string every time it's read, and the HUD asks every frame.
        private static Scene _mapLabelScene;
        private static string _mapLabel;
        private static string MapLabel
        {
            get
            {
                var active = SceneManager.GetActiveScene();
                if (_mapLabel != null && active == _mapLabelScene) return _mapLabel;
                _mapLabelScene = active;
                return _mapLabel = active.name switch
                { "Mansion" or "PrototypeMansion" => "MANSION", "NetworkTest" => "TEST ARENA", var scene => MapLandmarks.For(scene)?.hudLabel ?? "MATCH" };
            }
        }
        private void BuildHelp(Transform parent)
        {
            _help = UiFactory.CreatePanel(parent, "Controls help", new Vector2(.20f,.16f), new Vector2(.80f,.84f),
                Vector2.zero, Vector2.zero, new Color(.020f,.029f,.039f,.96f));
            _help.GetComponent<Image>().raycastTarget = true;
            UiFactory.CreatePanel(_help, "ControlsAccent", new Vector2(.055f,.91f), new Vector2(.19f,.918f),
                Vector2.zero, Vector2.zero, HollywoodUiTheme.Coral);
            Text title = UiFactory.CreateText(_help,"ControlsTitle","FIELD GUIDE   /   CONTROLS",18,TextAnchor.MiddleLeft,
                HollywoodUiTheme.Paper,new Vector2(.055f,.925f),new Vector2(.94f,.985f),Vector2.zero,Vector2.zero);
            HollywoodUiTheme.ApplyDisplayFont(title,true);
            UiFactory.CreateText(_help,"KeyboardControls",
                "KEYBOARD & MOUSE\n\nWASD  Move  ·  Mouse  Look  ·  Shift  Sprint\nF  Interact  ·  Space  Jump / vault  ·  C  Crouch\n1 / 2 / 3  Select equipment  ·  LMB  Use selected\nG  Oil gun  ·  B  Oil bottle  ·  H  Heal\nR  Spray  ·  T  Rush  ·  X  Switch mode\nY  Time ray  ·  Enter  Reveal  ·  I  Cloak  ·  Esc  Pause\nHold J  Emotes  ·  L-Alt / Mouse 4  Dodge  ·  R  Drink soda (guest)",
                14,TextAnchor.UpperLeft,HollywoodUiTheme.Paper,new Vector2(.055f,.30f),new Vector2(.49f,.86f),new Vector2(0,-6),Vector2.zero);
            UiFactory.CreateText(_help,"ControllerControls",
                $"CONTROLLER\n\nLeft stick  Move  ·  Right stick  Look\n[{GameControls.PadName(PadLayout.Jump)}]  Jump / vault  ·  [{GameControls.PadName(PadLayout.Crouch)}]  Crouch\n[{GameControls.AttackLabel}]  Swing  ·  [{GameControls.InteractLabel}]  Use\n[{GameControls.FireLabel}]  Fire  ·  [{GameControls.LockOnLabel}]  Lock on / aim\n[{GameControls.WheelLabel}]  Weapon wheel  ·  [{GameControls.PadName(PadLayout.Item)}]  Bottle / dodge\n[{GameControls.PadName(PadLayout.Sprint)}]  Sprint  ·  [{GameControls.PadName(PadLayout.Light)}]  Flashlight\nD-pad  ↑ X-ray / reveal  ·  ↓ Take that! / medkit  ·  ← Spray / decoy  ·  → Rush / ping\n[{GameControls.PadName(PadLayout.MapEmote)}]  Tap: map  ·  Hold: emotes",
                14,TextAnchor.UpperLeft,HollywoodUiTheme.Paper,new Vector2(.53f,.30f),new Vector2(.945f,.86f),new Vector2(0,-6),Vector2.zero);
            UiFactory.CreatePanel(_help,"GuideDivider",new Vector2(.505f,.29f),new Vector2(.508f,.85f),
                Vector2.zero,Vector2.zero,new Color(1f,1f,1f,.16f));
            Text footer = UiFactory.CreateText(_help,"ControlsFooter","F1  CLOSE GUIDE     ·     F2  ROSTER     ·     F3  SHOW / HIDE HUD",
                11,TextAnchor.MiddleLeft,HollywoodUiTheme.Muted,new Vector2(.055f,.075f),new Vector2(.945f,.16f),Vector2.zero,Vector2.zero);
            HollywoodUiTheme.ApplyDisplayFont(footer,true);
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
            var roster = _rosterText.transform.parent.gameObject;
            bool showRoster = !playing || (_showRoster && IsGameplayHudVisible);
            if (showRoster != roster.activeSelf) { roster.SetActive(showRoster); if (showRoster) UpdateRoster(match); }
            _help.gameObject.SetActive(_showHelp && playing && IsGameplayHudVisible && !PlayerMenuUI.IsOpen);
        }
        private string CompactVitals(NetworkPlayerCharacter player, int maxHp)
        {
            string state = player.IsStunned.Value ? $" · STUN {player.StunRemaining.Value:0.0}s" :
                player.IsHidden.Value ? (player.IsRidingVehicle ? " · IN A CAR" : " · HIDDEN") : player.IsOilSlowed.Value ? $" · SLOWED {player.OilSlowRemaining.Value:0.0}s" : "";
            string action = !player.ActionBusy ? "" : player.ActionState.Value.kind switch
            {
                CharacterAction.Equip => " · Switching",
                CharacterAction.Axe or CharacterAction.Bat => " · Swinging",
                CharacterAction.Fire => " · Firing",
                CharacterAction.Throw => " · Throwing",
                CharacterAction.Eliminate => " · Finishing",
                CharacterAction.Pour => " · Pouring",
                _ => ""
            };
            string ready(float seconds) => seconds > 0 ? $"{seconds:0.0}s" : "READY";
            string text = $"<color=#E8573A><b>HEALTH</b></color>  {player.Health.Value}/{maxHp}{state}\n";
            if (player.Role.Value == PlayerRole.Hunter)
            {
                string equipment = player.ActiveHunterEquipment.Value switch
                {
                    HunterEquipment.OilGun => "Oil gun",
                    HunterEquipment.Throwable => "Oil bottle",
                    _ => "Axe"
                };
                string spray = player.SprayUnlocked ? ready(player.OilSprayCooldown.Value) : "in the power case";
                string rush = player.RushUnlocked ? ready(player.OilRushCooldown.Value) : "in the power case";
                if (player.SprayUnlocked && player.OilGunPressure.Value < 3) spray = "Need 3 pressure";
                if (player.RushUnlocked && player.OilGunPressure.Value < 2) rush = "Need 2 pressure";
                text += $"{equipment}{action} · Pressure {player.OilGunPressure.Value}/{player.OilGunCapacity} · Bottles {player.BabyOilCount.Value}\n";
                text += $"Spray {spray} · Rush {rush}\n";
                text += player.SwitchActive.Value || player.SwitchBursting ? $"Switch: {player.SwitchQueuedShots.Value} queued · {player.SwitchCharge.Value * 100:0}%" :
                    player.SwitchUnlocked ? $"Switch {player.SwitchCharge.Value * 100:0}% · {ready(player.SwitchRecoveryRemaining.Value)}" : "Switch is in the power case";
            }
            else
            {
                string melee = player.HasMeleeWeapon ? $"{player.MeleeWeaponName} {player.MeleeDurability}/{player.MeleeMaxDurability}" : "No bat";
                string charges(int count, float cooldown) => count > 0 ? $"{count} ({ready(cooldown)})" : "none";
                text += $"<color=#E8573A><b>CARRYING</b></color>  {melee}{action}  ·  {player.MedkitCount.Value} medkit{(player.MedkitCount.Value == 1 ? "" : "s")}\n" +
                    $"<color=#E8573A><b>GADGETS</b></color>  Freeze {charges(player.FreezeCharges.Value, player.FreezeFireCooldown.Value)}  ·  Time {charges(player.TimeCharges.Value, player.TimeFireCooldown.Value)}";
            }
            return text;
        }
    }
}
