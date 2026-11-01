using ProjectHollywood.Audio;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Player
{
    // Diddy's late-game powers (DiddyPowerRules): pink cocaine after halftime, and the invisibility he can toggle once he
    // has found the Blackout Shades. The cloak itself is the existing IsCloaked/CloakRemaining pair.
    public partial class NetworkPlayerCharacter
    {
        public NetworkVariable<bool> PinkUsed = new NetworkVariable<bool>(false,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public NetworkVariable<float> PinkRemaining = new NetworkVariable<float>(0f,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public NetworkVariable<bool> HasShades = new NetworkVariable<bool>(false,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        /// <summary>Which of SWITCH, WIDE SPRAY and OIL RUSH Diddy has this match (DiddyPowerSetRules): a random two at the
        /// start, the third from the power case on the map.</summary>
        public NetworkVariable<DiddyPower> DiddyPowers = new NetworkVariable<DiddyPower>(DiddyPower.None,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        // The Entourage kit brings the whole arsenal.
        private bool HasPower(DiddyPower power) => DiddyPowerSetRules.Has(DiddyPowers.Value, power) || MatchVarietyRules.ArsenalUnlocked(MatchStateNetwork.KitNow);
        public bool SwitchUnlocked => HasPower(DiddyPower.Switch);

        /// <summary>Server: the powers Diddy starts this match with.</summary>
        public void GrantStartingPowersServer(DiddyPower set)
        {
            if (!IsServer || Role.Value != PlayerRole.Hunter) return;
            DiddyPowers.Value = set;
            ItemNoticeRpc(new Unity.Collections.FixedString128Bytes(DiddyPowerSetRules.StartNotice(set)));
        }

        /// <summary>Server: Diddy opened the power case. False when he already had it.</summary>
        public bool UnlockPowerServer(DiddyPower power)
        {
            if (!IsServer || Role.Value != PlayerRole.Hunter || DiddyPowerSetRules.Has(DiddyPowers.Value, power)) return false;
            DiddyPowers.Value |= power;
            PlaySoundClientRpc(SoundCue.ItemPickup, transform.position);
            string key = power == DiddyPower.Switch ? "X / LT+Y" : power == DiddyPower.Spray ? "R / D-PAD LEFT" : "T / D-PAD RIGHT";
            ItemNoticeRpc(new Unity.Collections.FixedString128Bytes($"POWER CASE — {DiddyPowerSetRules.Name(power)} UNLOCKED [{key}]"));
            return true;
        }

        private float PowerSpeedFactor()
        {
            if (Role.Value != PlayerRole.Hunter) return 1f;
            float pink = PinkRemaining.Value > 0f ? DiddyPowerRules.PinkSpeedFactor : 1f;
            // The hype man party event (PartyEventRules) on top, never past double speed.
            var match = MatchStateNetwork.Instance;
            float hype = match != null && match.PartyEventOn(PartyEvent.HypeMan) ? PartyEventRules.HypeSpeedFactor : 1f;
            return Mathf.Min(PartyEventRules.MaxSpeedFactor, pink * hype);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestPinkRpc() => TryPinkServer();

        /// <summary>Server: Diddy takes his pink cocaine (once a match, from halftime on): double speed for a few seconds.</summary>
        public bool TryPinkServer()
        {
            if (!IsServer || Role.Value != PlayerRole.Hunter || !CanActServer || PinkUsed.Value) return false;
            var match = MatchStateNetwork.Instance;
            if (match == null || !match.PinkOpen) { MechanicsNoticeServer("NOT YET — THE PINK OPENS UP AT HALFTIME"); return false; }
            PinkUsed.Value = true;
            PinkRemaining.Value = DiddyPowerRules.PinkSeconds;
            PlaySoundClientRpc(SoundCue.AbilityActivate, transform.position);
            match.OnPinkServer(this);
            return true;
        }

        /// <summary>Server: Diddy picked up the Blackout Shades. Invisibility is his to toggle from now on, with a full meter.</summary>
        public void GrantShadesServer()
        {
            if (!IsServer || Role.Value != PlayerRole.Hunter || HasShades.Value) return;
            HasShades.Value = true;
            CloakRemaining.Value = DiddyPowerRules.CloakMaxSeconds;
            PlaySoundClientRpc(SoundCue.ItemPickup, transform.position);
            ItemNoticeRpc(new Unity.Collections.FixedString128Bytes($"BLACKOUT SHADES — [I / D-PAD UP] TOGGLES INVISIBILITY ({DiddyPowerRules.CloakMaxSeconds:0}s METER)"));
        }

        /// <summary>Server: what Diddy brought to this match (MatchVarietyRules), applied as the match starts.</summary>
        public void ApplyKitServer(DiddyKit kit)
        {
            if (!IsServer || Role.Value != PlayerRole.Hunter) return;
            switch (kit)
            {
                case DiddyKit.BlackoutShades: GrantShadesServer(); break;
                case DiddyKit.OpenBar: BabyOilCount.Value += MatchVarietyRules.OpenBarBottles; break;
                // The match isn't live yet (KitNow reads None), so the bigger tank is filled from the rules directly.
                case DiddyKit.PressureWasher: OilGunPressure.Value = OilArsenalRules.Capacity(0) + MatchVarietyRules.CapacityBonus(kit); break;
            }
        }

        // Invisibility (the shades): toggled on and off; on drains the meter, off refills it.
        private void ToggleCloakServer()
        {
            if (!CanActServer || SwitchActive.Value || SwitchBursting || IsHidden.Value || Role.Value != PlayerRole.Hunter) return;
            if (!HasShades.Value) { MechanicsNoticeServer("FIND THE BLACKOUT SHADES TO GO INVISIBLE"); return; }
            if (IsCloaked.Value) { IsCloaked.Value = false; PlaySoundClientRpc(SoundCue.AbilityActivate, transform.position); return; }
            if (IsCarryingGuest) { MechanicsNoticeServer("NOT WITH SOMEONE IN YOUR ARMS"); return; }
            if (CloakRemaining.Value < DiddyPowerRules.CloakMinimumCharge) { MechanicsNoticeServer($"SHADES RECHARGING ({CloakRemaining.Value:0}/{DiddyPowerRules.CloakMaxSeconds:0}s)"); return; }
            IsCloaked.Value = true;
            PlaySoundClientRpc(SoundCue.AbilityActivate, transform.position);
        }

        private void TickPowersServer(float dt)
        {
            if (PinkRemaining.Value > 0f) PinkRemaining.Value = Mathf.Max(0f, PinkRemaining.Value - dt);
            if (HasShades.Value && !IsCloaked.Value && CloakRemaining.Value < DiddyPowerRules.CloakMaxSeconds)
                CloakRemaining.Value = Mathf.Min(DiddyPowerRules.CloakMaxSeconds, CloakRemaining.Value + dt * DiddyPowerRules.CloakRechargePerSecond);
        }

        private void ResetPowersServer()
        {
            if (PinkUsed.Value) PinkUsed.Value = false;
            if (PinkRemaining.Value != 0f) PinkRemaining.Value = 0f;
            if (HasShades.Value) HasShades.Value = false;
            if (DiddyPowers.Value != DiddyPower.None) DiddyPowers.Value = DiddyPower.None;
            ResetXRayServer();
        }
    }
}
