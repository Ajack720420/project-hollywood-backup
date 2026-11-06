using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectHollywood.Player
{
    /// <summary>
    /// The controller's weapon wheel (WeaponWheelRules), on the owner's side. Hold the left bumper to open it, point the right
    /// stick, let go. Everything goes through the ordinary requests, so the host still decides and the keyboard and touch
    /// controls are untouched: a slot that stays in hand selects it, the rest set the same input a dedicated button would.
    /// </summary>
    public partial class NetworkPlayerCharacter
    {
        private bool _wheelOpen, _wheelUseSet;
        private int _wheelIndex = -1;
        private WeaponSlot _wheelUse;
        // A weapon picked but not in hand yet. The host refuses a swap while an action plays (a swing, a throw), and the wheel is
        // often used right in the middle of one: without this the pick would just be lost.
        private bool _wantEquipment, _wantWeapon;
        private HunterEquipment _wantedEquipment;
        private SurvivorWeapon _wantedWeapon;
        private float _wantUntil, _wantAskedAt;
        private const float WantSeconds = 2f, WantRetrySeconds = .12f;

        public bool WheelOpen => _wheelOpen;
        /// <summary>The lit slot (WeaponWheelRules.Slots), -1 until the stick points at one.</summary>
        public int WheelIndex => _wheelIndex;
        public WeaponSlot[] WheelSlots => WeaponWheelRules.Slots(Role.Value == PlayerRole.Hunter);
        /// <summary>The fire button pours a slip trap next, rather than firing the oil gun.</summary>
        public bool WheelUseSet => _wheelUseSet;
        public bool SlipTrapPicked => _wheelUseSet && _wheelUse == WeaponSlot.SlipTrap;

        // What a guest last picked for the fire button (PadFireRules): a swing puts the bat in their hand, and this stays.
        private WeaponSlot? _padPicked;

        /// <summary>What the attack button uses right now, for the wheel's gold rim and the HUD's first ticket.</summary>
        public WeaponSlot EquippedWeaponSlot
        {
            get
            {
                if (Role.Value == PlayerRole.Hunter)
                    return _wheelUseSet ? _wheelUse : ActiveHunterEquipment.Value switch
                    {
                        HunterEquipment.OilGun => WeaponSlot.OilGun,
                        HunterEquipment.Throwable => WeaponSlot.Bottle,
                        _ => WeaponSlot.Axe
                    };
                if (GameControls.UsingController && _padPicked.HasValue) return _padPicked.Value;
                return EquippedSurvivorWeapon.Value switch
                {
                    SurvivorWeapon.FreezeRay => WeaponSlot.FreezeRay,
                    SurvivorWeapon.TimeGun => WeaponSlot.TimeGun,
                    _ => WeaponSlot.Bat
                };
            }
        }

        // Every gameplay frame, before the camera turns: while the wheel is up the right stick picks a slot instead of looking.
        private void PreprocessWeaponWheel(ref GameplayInput input)
        {
            if (!_wheelOpen) return;
            if (HangoutOn || _mechanicsSwallowsDigits) { CloseWeaponWheel(); return; }
            var pad = Gamepad.current;
            if (pad != null) _wheelIndex = WeaponWheelRules.Pick(pad.rightStick.ReadUnprocessedValue(), WheelSlots.Length, _wheelIndex);
            input.look = Vector2.zero;
            input.flashlight = false;
            input.padSwing = input.padFire = false;
            if (SoloMatch.Active) SoloMatch.SlowMotion(WeaponWheelRules.SoloSlow, .12f);
        }

        private void CloseWeaponWheel() { _wheelOpen = false; _wheelIndex = -1; }

        private void WantEquipment(HunterEquipment equipment)
        {
            _wantEquipment = true; _wantWeapon = false; _wantedEquipment = equipment;
            _wantUntil = Time.unscaledTime + WantSeconds; _wantAskedAt = Time.unscaledTime;
            SelectHunterEquipmentRpc(equipment);
        }

        private void WantWeapon(SurvivorWeapon weapon)
        {
            _wantWeapon = true; _wantEquipment = false; _wantedWeapon = weapon;
            _wantUntil = Time.unscaledTime + WantSeconds; _wantAskedAt = Time.unscaledTime;
            SelectSurvivorWeaponRpc(weapon);
        }

        private void TickWantedWeapon()
        {
            if (!_wantEquipment && !_wantWeapon) return;
            bool got = _wantEquipment ? ActiveHunterEquipment.Value == _wantedEquipment : EquippedSurvivorWeapon.Value == _wantedWeapon;
            if (got || Time.unscaledTime >= _wantUntil) { _wantEquipment = _wantWeapon = false; return; }
            if (Time.unscaledTime - _wantAskedAt < WantRetrySeconds) return;
            _wantAskedAt = Time.unscaledTime;
            if (_wantEquipment) SelectHunterEquipmentRpc(_wantedEquipment); else SelectSurvivorWeaponRpc(_wantedWeapon);
        }

        private void TickWeaponWheel(in YNArsenalInput arsenal, ref GameplayInput input)
        {
            TickWantedWeapon();
            bool canOpen = (Role.Value == PlayerRole.Hunter || Role.Value == PlayerRole.Survivor) && IsAlive.Value;
            if (arsenal.wheelHeld && canOpen && !_wheelOpen) { _wheelOpen = true; _wheelIndex = -1; UI.ControlHints.UsedWheel(); }
            if (!_wheelOpen) return;
            if (arsenal.wheelReleased)
            {
                int chosen = _wheelIndex;
                var slots = WheelSlots;
                CloseWeaponWheel();
                if (chosen >= 0 && chosen < slots.Length) UseWeaponSlot(slots[chosen], ref input);
            }
            else if (!arsenal.wheelHeld) CloseWeaponWheel();   // the button went away some other way (the pad did, or a menu opened)
        }

        private void UseWeaponSlot(WeaponSlot slot, ref GameplayInput input)
        {
            string status = WheelStatus(slot, out bool usable);
            if (!usable)
            {
                UI.OilArsenalHud.Notice(this, $"{WeaponWheelRules.Name(slot)}: {status}", 1.6f);
                return;
            }
            if (WeaponWheelRules.StaysInHand(slot))
            {
                _wheelUseSet = false;
                UI.OilArsenalHud.Notice(this, WeaponWheelRules.UseLine(slot, GameControls.FireLabel.ToUpperInvariant()), 1.8f);
            }
            switch (slot)
            {
                case WeaponSlot.Axe: WantEquipment(HunterEquipment.Axe); break;
                case WeaponSlot.OilGun: WantEquipment(HunterEquipment.OilGun); break;
                case WeaponSlot.Bottle: WantEquipment(HunterEquipment.Throwable); break;
                case WeaponSlot.SlipTrap:
                    _wheelUse = slot; _wheelUseSet = true;
                    // Bottle in hand if he has one to show; traps don't use bottles up.
                    if (BabyOilCount.Value > 0) WantEquipment(HunterEquipment.Throwable);
                    break;
                case WeaponSlot.WideSpray:
                    _wheelUse = slot; _wheelUseSet = true;
                    WantEquipment(HunterEquipment.OilGun);
                    break;
                case WeaponSlot.OilRush: input.rush = true; break;
                case WeaponSlot.Switch: ToggleSwitchRpc(); break;
                case WeaponSlot.Pink: input.boost = true; break;
                case WeaponSlot.Light: input.flashlight = true; break;
                case WeaponSlot.Bat: WantWeapon(SurvivorWeapon.Bat); break;
                case WeaponSlot.FreezeRay: _padPicked = slot; WantWeapon(SurvivorWeapon.FreezeRay); break;
                case WeaponSlot.TimeGun: _padPicked = slot; WantWeapon(SurvivorWeapon.TimeGun); break;
                case WeaponSlot.Gadget: _padPicked = slot; break;
                case WeaponSlot.Shades: input.cloak = true; break;
                case WeaponSlot.FryerOil: RequestCookingOilRpc(); break;
                case WeaponSlot.Decoy: input.decoy = true; break;
                case WeaponSlot.Drink: input.drink = true; break;
                case WeaponSlot.Medkit: input.heal = true; break;
            }
        }

        /// <summary>What's left of a slot, as the wheel shows it; <paramref name="usable"/> is false when choosing it would do nothing.</summary>
        public string WheelStatus(WeaponSlot slot, out bool usable)
        {
            var match = MatchStateNetwork.Instance;
            int pressure = OilGunPressure.Value;
            string Power(bool unlocked, float cooldown, int cost, out bool ready)
            {
                ready = false;
                if (!unlocked) return DiddyPowerSetRules.LockedStatus;
                if (cooldown > 0f) return UI.HudNumbers.Seconds(cooldown);
                if (pressure < cost) return cost == 3 ? "NEED 3 PRESSURE" : "NEED 2 PRESSURE";
                ready = true;
                return "READY";
            }
            string Count(int left, float cooldown, string none, out bool ready)
            {
                ready = left > 0 && cooldown <= 0f;
                return left <= 0 ? none : cooldown > 0f ? UI.HudNumbers.Seconds(cooldown) : UI.HudNumbers.LeftReady(left);
            }
            switch (slot)
            {
                case WeaponSlot.Axe: usable = true; return "READY";
                case WeaponSlot.OilGun: usable = pressure > 0; return pressure <= 0 ? "RECHARGING" : UI.HudNumbers.Ratio("", pressure, Mathf.Max(1, OilGunCapacity), " READY");
                case WeaponSlot.Bottle: return Count(BabyOilCount.Value, 0f, "NO BOTTLES", out usable);
                case WeaponSlot.SlipTrap:
                    int traps = match != null ? match.OilTrapCharges.Value : 0;
                    usable = traps > 0;
                    return traps > 0 ? UI.HudNumbers.LeftReady(traps) : match != null ? UI.HudNumbers.Seconds(match.OilTrapRecharge.Value) : "NONE";
                case WeaponSlot.WideSpray: return Power(SprayUnlocked, OilSprayCooldown.Value, 3, out usable);
                case WeaponSlot.OilRush: return Power(RushUnlocked, OilRushCooldown.Value, 2, out usable);
                case WeaponSlot.Switch:
                    if (SwitchActive.Value) { usable = true; return "FIRE THE BURST"; }
                    usable = SwitchUnlocked && SwitchRecoveryRemaining.Value <= 0f && SwitchCharge.Value >= YNArsenalRules.SwitchMinCharge;
                    return !SwitchUnlocked ? DiddyPowerSetRules.LockedStatus : SwitchRecoveryRemaining.Value > 0f ? UI.HudNumbers.Seconds(SwitchRecoveryRemaining.Value) : usable ? "READY" : "RECHARGING";
                case WeaponSlot.Pink:
                    usable = !PinkUsed.Value && match != null && match.PinkOpen;
                    return PinkUsed.Value ? "USED" : usable ? "READY" : "AT HALFTIME";
                case WeaponSlot.Light: usable = true; return IsFlashlightOn.Value ? "ON" : "OFF";
                case WeaponSlot.Bat:
                    usable = HasMeleeWeapon;
                    return usable ? UI.HudNumbers.Ratio(HoldingSpatula ? "SPATULA " : "", MeleeDurability, MeleeMaxDurability, " HITS") : "FIND A BAT";
                case WeaponSlot.FreezeRay: return Count(FreezeCharges.Value, FreezeFireCooldown.Value, "FIND ONE", out usable);
                case WeaponSlot.TimeGun: return Count(TimeCharges.Value, TimeFireCooldown.Value, "FIND ONE", out usable);
                case WeaponSlot.Gadget:
                    usable = HeldGadget.Value != Gadget.None && GadgetCharges.Value > 0;
                    return HeldGadget.Value == Gadget.None ? "FIND ONE" : GadgetRules.Name(HeldGadget.Value);
                case WeaponSlot.FryerOil: return Count(IsTraitor.Value ? TraitorOil.Value : GreaseCharges.Value, 0f, "FIND SOME", out usable);
                case WeaponSlot.Shades:
                    usable = HasShades.Value;
                    return !HasShades.Value ? "FIND THEM" : IsCloaked.Value ? "ON" : "READY";
                case WeaponSlot.Decoy: return Count(Decoys.Value, 0f, "NONE LEFT", out usable);
                case WeaponSlot.Drink: return Count(SodaCount.Value, 0f, "NONE ON YOU", out usable);
                case WeaponSlot.Medkit: return Count(MedkitCount.Value, 0f, "NONE ON YOU", out usable);
                default: usable = false; return "";
            }
        }
    }
}
