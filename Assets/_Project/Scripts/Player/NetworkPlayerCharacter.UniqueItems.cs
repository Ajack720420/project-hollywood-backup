using ProjectHollywood.Audio;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Player
{
    // Expansion shop items (UniqueItemRules): spatula, cooking oil, energy drink and hockey helmet.
    // Host-authoritative like every other item; peers only read the replicated state.
    public partial class NetworkPlayerCharacter
    {
        public NetworkVariable<int> SpatulaDurability = new NetworkVariable<int>(0);
        public NetworkVariable<int> GreaseCharges = new NetworkVariable<int>(0);
        public NetworkVariable<float> SugarRushRemaining = new NetworkVariable<float>(0);
        public NetworkVariable<int> HelmetCharges = new NetworkVariable<int>(0);
        private float _greaseImmunity;

        // The bat and the spatula share the melee slot: a guest holds at most one of them.
        public bool HasMeleeWeapon => BatDurability.Value > 0 || SpatulaDurability.Value > 0;
        public bool HoldingSpatula => SpatulaDurability.Value > 0;
        public string MeleeWeaponName => HoldingSpatula ? "Spatula" : BatDurability.Value > 0 ? "Bat" : "Nothing";
        public int MeleeDurability => HoldingSpatula ? SpatulaDurability.Value : BatDurability.Value;
        public int MeleeMaxDurability => HoldingSpatula ? UniqueItemRules.SpatulaHits
            : GameConfig.Instance != null ? GameConfig.Instance.baseballBatMaxDurability : 2;
        private float ItemSpeedFactor() => UniqueItemRules.SpeedFactor(SugarRushRemaining.Value);

        private bool CollectUniqueItemServer(PickupItemType type)
        {
            if (Role.Value != PlayerRole.Survivor) return false;
            switch (type)
            {
                case PickupItemType.Spatula:
                    if (HoldingSpatula) return false;
                    bool swapped = BatDurability.Value > 0;
                    BatDurability.Value = 0; // one melee slot: the spatula replaces a held bat
                    SpatulaDurability.Value = UniqueItemRules.SpatulaHits;
                    EquippedSurvivorWeapon.Value = SurvivorWeapon.Bat;
                    ItemNoticeRpc(swapped ? "SWAPPED THE BAT FOR THE SPATULA" : "SPATULA — SMACK HIM AND FLIP HIM AWAY");
                    return true;

                case PickupItemType.CookingOil:
                    if (GreaseCharges.Value >= UniqueItemRules.MaxGrease) return false;
                    GreaseCharges.Value++;
                    bool wiped = IsOilSlowed.Value;
                    if (wiped) { IsOilSlowed.Value = false; OilSlowRemaining.Value = 0; }
                    ItemNoticeRpc(wiped ? "COOKING OIL — BABY OIL WIPED OFF" : $"GREASED UP — NEXT {GreaseCharges.Value} BABY OIL HIT(S) SLIDE OFF");
                    return true;

                case PickupItemType.EnergyDrink:
                    if (SugarRushRemaining.Value > 0) return false;
                    SugarRushRemaining.Value = UniqueItemRules.SugarRushSeconds;
                    PlaySoundClientRpc(SoundCue.AbilityActivate, transform.position);
                    ItemNoticeRpc("ENERGY DRINK — RUN!");
                    return true;

                case PickupItemType.Helmet:
                    if (HelmetCharges.Value >= UniqueItemRules.MaxHelmet) return false;
                    HelmetCharges.Value++;
                    ItemNoticeRpc("HOCKEY HELMET — HIS NEXT AXE HIT IS BLOCKED");
                    return true;
            }
            return false;
        }

        // Cooking oil. True when a baby oil effect must not land: a bottle is spent, or the guest is still slick
        // from the last one (so a spray, a burst or a lingering puddle costs one bottle, not several).
        private bool TryRepelBabyOilServer()
        {
            if (!IsServer || Role.Value != PlayerRole.Survivor) return false;
            if (_greaseImmunity > 0) return true;
            if (GreaseCharges.Value <= 0) return false;
            GreaseCharges.Value--;
            _greaseImmunity = UniqueItemRules.GreaseImmunitySeconds;
            PlaySoundClientRpc(SoundCue.BabyOilSplash, transform.position);
            PresentGreaseRepelRpc();
            ItemNoticeRpc(GreaseCharges.Value > 0 ? $"BABY OIL SLID RIGHT OFF — {GreaseCharges.Value} COOKING OIL LEFT" : "BABY OIL SLID RIGHT OFF — OUT OF COOKING OIL");
            return true;
        }

        // Hockey helmet. True when the axe hit was absorbed.
        private bool TryHelmetBlockServer()
        {
            if (!IsServer || Role.Value != PlayerRole.Survivor || HelmetCharges.Value <= 0) return false;
            HelmetCharges.Value--;
            HitReactionAt.Value = PresentationTime;
            ItemNoticeRpc("THE HELMET TOOK THE HIT — IT'S WRECKED");
            return true;
        }

        // Shove along the ground, stepping back from walls; used by the spatula and the air horn.
        private void ShoveServer(Vector3 away, float distance)
        {
            away.y = 0f;
            if (_cc == null || away.sqrMagnitude < .01f) return;
            away.Normalize();
            foreach (float step in new[] { distance, distance * .6f, distance * .3f })
            {
                Vector3 target = transform.position + away * step;
                if (!GameplayPhysics.CanOccupy(target, _cc.height, _cc.radius, transform) ||
                    !GameplayPhysics.HasLineOfSight(transform.position + Vector3.up, target + Vector3.up, transform, null)) continue;
                TeleportServer(target, transform.eulerAngles.y);
                return;
            }
        }

        private void TickUniqueItemsServer(float dt)
        {
            _greaseImmunity = Mathf.Max(0, _greaseImmunity - dt);
            if (SugarRushRemaining.Value > 0) SugarRushRemaining.Value = Mathf.Max(0, SugarRushRemaining.Value - dt);
        }

        private void ResetUniqueItemsServer()
        {
            SpatulaDurability.Value = GreaseCharges.Value = HelmetCharges.Value = 0;
            SugarRushRemaining.Value = _greaseImmunity = 0;
        }

        private void InitializeUniqueItemPresentation()
        {
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null) UniqueItemPresentation.Attach(this);
        }

        [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
        public void ItemNoticeRpc(FixedString128Bytes message)
        {
            if (!IsOwner || IsBot.Value || IsRecoveryProxy.Value) return;
            if (Role.Value == PlayerRole.Hunter) UI.OilArsenalHud.Notice(this, message.ToString(), 2f);
            else UI.YNArsenalHud.Notice(this, message.ToString());
        }

        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        private void PresentGreaseRepelRpc() => GetComponent<UniqueItemPresentation>()?.Repel();
    }
}
