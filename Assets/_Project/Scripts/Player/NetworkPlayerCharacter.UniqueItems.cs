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
        private float _oilSpillReadyAt;

        // The bat and the spatula share the melee slot: a guest holds at most one of them.
        public bool HasMeleeWeapon => BatDurability.Value > 0 || SpatulaDurability.Value > 0;
        public bool HoldingSpatula => SpatulaDurability.Value > 0;
        public string MeleeWeaponName => HoldingSpatula ? "Spatula" : BatDurability.Value > 0 ? "Bat" : "Nothing";
        public int MeleeDurability => HoldingSpatula ? SpatulaDurability.Value : BatDurability.Value;
        public int MeleeMaxDurability => HoldingSpatula ? UniqueItemRules.SpatulaHits
            : GameConfig.Instance != null ? GameConfig.Instance.baseballBatMaxDurability : 2;
        private float ItemSpeedFactor() => UniqueItemRules.SpeedFactor(SugarRushRemaining.Value) *
            (Role.Value == PlayerRole.Survivor ? UniqueItemRules.LoadSpeedFactor(ItemsInHand) : 1f);

        /// <summary>How many things a guest has in hand (UniqueItemRules.ItemsInHand): more than one slows them down.</summary>
        public int ItemsInHand => UniqueItemRules.ItemsInHand(HasMeleeWeapon, GreaseCharges.Value > 0, HeldGadget.Value != Gadget.None && GadgetCharges.Value > 0,
            FreezeCharges.Value > 0, TimeCharges.Value > 0);

        private bool CollectUniqueItemServer(PickupItemType type, bool equip)
        {
            if (Role.Value != PlayerRole.Survivor) return false;
            switch (type)
            {
                case PickupItemType.Spatula:
                    if (HoldingSpatula) return false;
                    bool swapped = BatDurability.Value > 0;
                    BatDurability.Value = 0; // one melee slot: the spatula replaces a held bat
                    SpatulaDurability.Value = UniqueItemRules.SpatulaHits;
                    if (equip) EquippedSurvivorWeapon.Value = SurvivorWeapon.Bat;
                    ItemNoticeRpc(swapped ? "SWAPPED THE BAT FOR THE SPATULA" : "SPATULA — SMACK HIM AND FLIP HIM AWAY");
                    return true;

                case PickupItemType.CookingOil:
                    if (GreaseCharges.Value >= UniqueItemRules.MaxGrease) return false;
                    GreaseCharges.Value = UniqueItemRules.MaxGrease;
                    if (IsOilSlowed.Value) { IsOilSlowed.Value = false; OilSlowRemaining.Value = 0; }
                    ItemNoticeRpc($"FRYER OIL — SPILL IT BEHIND YOU (B), HE SLIPS · {GreaseCharges.Value} LEFT");
                    return true;

                case PickupItemType.EnergyDrink:
                    if (SugarRushRemaining.Value > 0) return false;
                    SugarRushRemaining.Value = UniqueItemRules.SugarRushSeconds;
                    // The can-crack-and-gulp is played from the pickup itself (WorldItemPickup), where everyone hears it.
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

        // Cooking oil: tip the jug out behind you as you run. The slick (CookingOilSlick) trips him if he runs through it.
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestCookingOilRpc() => PerformCookingOilServer();

        public bool PerformCookingOilServer()
        {
            if (IsTraitor.Value) return TryTraitorOilServer();
            if (!CanActServer || Role.Value != PlayerRole.Survivor || IsHidden.Value || ActionBusy || _vaultTimer > 0 ||
                GreaseCharges.Value <= 0 || Time.time < _oilSpillReadyAt) return false;
            _oilSpillReadyAt = Time.time + UniqueItemRules.OilSpillCooldown;
            GreaseCharges.Value--;
            BeginCharacterActionServer(CharacterAction.Pour, UniqueItemRules.OilSpillActionSeconds, UniqueItemRules.OilSpillContact, SpillCookingOilServer);
            return true;
        }

        private void SpillCookingOilServer()
        {
            Vector3 spot = transform.position - transform.forward * UniqueItemRules.OilSpillBehind;
            if (UnityEngine.AI.NavMesh.SamplePosition(spot, out var hit, 1.5f, UnityEngine.AI.NavMesh.AllAreas) && Mathf.Abs(hit.position.y - spot.y) < 1f) spot = hit.position;
            SpillCookingOilRpc(spot, NetworkObjectId);
        }

        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        private void SpillCookingOilRpc(Vector3 point, ulong spiller) => CookingOilSlick.Spawn(point, IsServer, spiller);

        // The traitor's baby oil: a pale, quiet slick that trips guests instead of Diddy.
        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        private void PourTraitorOilRpc(Vector3 point, ulong spiller) => CookingOilSlick.Spawn(point, IsServer, spiller, true);

        /// <summary>Server: Diddy ran into a cooking oil slick spilled by <paramref name="spiller"/>.</summary>
        public void SlipOnCookingOilServer(NetworkPlayerCharacter spiller)
        {
            if (!IsServer || Role.Value != PlayerRole.Hunter || !IsAlive.Value || IsStunned.Value) return;
            ApplyStunServer(UniqueItemRules.OilSlipSeconds);
            ShoveServer(transform.forward, UniqueItemRules.OilSlipSlide);
            PlaySoundClientRpc(SoundCue.BabyOilSplash, transform.position);
            if (spiller) MatchStateNetwork.Instance?.ReportDiddyStunServer(spiller, "COOKING OIL");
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
            if (SugarRushRemaining.Value > 0) SugarRushRemaining.Value = Mathf.Max(0, SugarRushRemaining.Value - dt);
        }

        private void ResetUniqueItemsServer()
        {
            SpatulaDurability.Value = GreaseCharges.Value = HelmetCharges.Value = 0;
            SugarRushRemaining.Value = 0; _oilSpillReadyAt = 0;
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

    }
}
