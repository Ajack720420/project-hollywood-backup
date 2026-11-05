using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using UnityEngine;

namespace ProjectHollywood.Player
{
    /// <summary>
    /// Empty-weapon fallback (WeaponFallbackRules), on the owner's side: an empty weapon in hand is swapped for one that
    /// works, and an attack pressed with an empty weapon goes to that one. Everything goes through the ordinary select and
    /// attack requests, so the host still decides; nothing here changes a rule.
    /// </summary>
    public partial class NetworkPlayerCharacter
    {
        // The host refuses a select while an action plays; ask again shortly rather than every frame.
        private const float FallbackRetrySeconds = .35f;
        private float _fallbackAskedAt = -10f;

        private bool FallbackOn => GameplayAssistPreferences.WeaponFallback && !IsTraitor.Value;

        private SurvivorWeapon UsableSurvivorWeapon =>
            WeaponFallbackRules.Survivor(EquippedSurvivorWeapon.Value, HasMeleeWeapon, FreezeCharges.Value, TimeCharges.Value);

        private bool HunterFallbackApplies => !SwitchActive.Value && !SwitchBursting;

        // A cooldown ticking is fine (it's coming back); no traps or pressure left to use is not.
        private bool WheelUseReady => _wheelUse == WeaponSlot.SlipTrap
            ? MatchStateNetwork.Instance != null && MatchStateNetwork.Instance.OilTrapCharges.Value > 0
            : OilGunPressure.Value >= 3;

        // Owner, every gameplay frame: swap out a weapon that has just run dry once the hands are free.
        private void TickWeaponFallback()
        {
            if (!FallbackOn || ActionBusy || IsHidden.Value || Time.unscaledTime - _fallbackAskedAt < FallbackRetrySeconds) return;
            if (Role.Value == PlayerRole.Survivor)
            {
                var from = EquippedSurvivorWeapon.Value;
                var to = UsableSurvivorWeapon;
                if (to == from) return;
                _fallbackAskedAt = Time.unscaledTime;
                SelectSurvivorWeaponRpc(to);
                UI.YNArsenalHud.Notice(this, WeaponFallbackRules.Notice(WeaponFallbackRules.Name(from), WeaponFallbackRules.Name(to)));
            }
            else if (Role.Value == PlayerRole.Hunter && HunterFallbackApplies)
            {
                // The wheel's slip trap or spray ran dry: back to the axe, rather than a button that does nothing mid-chase.
                if (_wheelUseSet && !WheelUseReady)
                {
                    string spent = WeaponWheelRules.Name(_wheelUse);
                    _wheelUseSet = false;
                    _fallbackAskedAt = Time.unscaledTime;
                    SelectHunterEquipmentRpc(HunterEquipment.Axe);
                    UI.OilArsenalHud.Notice(this, WeaponFallbackRules.Notice(spent, "AXE"), 1.5f);
                    return;
                }
                if (_wheelUseSet) return;
                var from = ActiveHunterEquipment.Value;
                var to = WeaponFallbackRules.Hunter(from, OilGunPressure.Value, BabyOilCount.Value);
                if (to == from) return;
                _fallbackAskedAt = Time.unscaledTime;
                SelectHunterEquipmentRpc(to);
                UI.OilArsenalHud.Notice(this, WeaponFallbackRules.Notice(WeaponFallbackRules.Name(from), WeaponFallbackRules.Name(to)), 1.5f);
            }
        }

        /// <summary>
        /// The attack press, sent to whatever weapon will actually fire: the equipped one, or with the fallback on and the
        /// equipped one empty, the one the fallback picks.
        /// </summary>
        private void SendAttackPress()
        {
            if (Role.Value == PlayerRole.Hunter)
            {
                // The wheel's slip trap and wide spray: the attack button is what uses them while they're picked.
                if (_wheelUseSet && _wheelUse == WeaponSlot.SlipTrap) { RequestPourOilTrapRpc(CrosshairAimPoint()); return; }
                if (_wheelUseSet && _wheelUse == WeaponSlot.WideSpray) { RequestOilGunAtRpc(OilAimPoint(), true, PadAim); return; }
                var equipment = ActiveHunterEquipment.Value;
                if (FallbackOn && HunterFallbackApplies) equipment = WeaponFallbackRules.Hunter(equipment, OilGunPressure.Value, BabyOilCount.Value);
                // The swing hands Diddy the axe itself (PerformPrimaryAttackServer).
                if (equipment == HunterEquipment.OilGun) RequestOilGunAtRpc(OilAimPoint(), false, PadAim);
                else if (equipment == HunterEquipment.Throwable) RequestThrowBabyOilAtServerRpc(CrosshairAimPoint());
                else RequestPrimaryAttackServerRpc();
                return;
            }
            if (Role.Value != PlayerRole.Survivor) { RequestPrimaryAttackServerRpc(); return; }
            var weapon = EquippedSurvivorWeapon.Value;
            if (FallbackOn) weapon = UsableSurvivorWeapon;
            if (weapon != SurvivorWeapon.Bat) { RequestSurvivorRayAtRpc(weapon == SurvivorWeapon.TimeGun, CrosshairAimPoint()); return; }
            // Back to the bat first: both requests reach the host in order, and a guest's select starts no action.
            if (EquippedSurvivorWeapon.Value != SurvivorWeapon.Bat) SelectSurvivorWeaponRpc(SurvivorWeapon.Bat);
            RequestPrimaryAttackServerRpc();
        }
    }
}
