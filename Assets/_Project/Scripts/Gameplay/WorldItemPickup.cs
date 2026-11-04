using Unity.Netcode;
using UnityEngine;
using ProjectHollywood.Audio;
using ProjectHollywood.Config;
using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;

namespace ProjectHollywood.Gameplay
{
    public enum PickupItemType : byte
    {
        BabyOil = 0,
        BaseballBat = 1,
        Medkit = 2,
        // Expansion shop items (UniqueItemRules).
        Spatula = 3,
        CookingOil = 4,
        EnergyDrink = 5,
        Helmet = 6
    }

    /// <summary>
    /// Host-authoritative item pickup ported from Bp_BabyOilPickup and Bp_Baseball_Pickup.
    /// Uses NetworkVariable<bool> IsAvailable so scene-placed pickups can be cleanly reset across rematches.
    /// </summary>
    public class WorldItemPickup : NetworkBehaviour, IInteractable
    {
        public PickupItemType itemType = PickupItemType.BabyOil;
        public Transform visualRoot;
        public float respawnSeconds = 45f;

        public NetworkVariable<bool> IsAvailable = new NetworkVariable<bool>(
            true,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        private float _respawnTimer;

        private void Awake()
        {
            if (visualRoot == null && transform.childCount > 0)
            {
                visualRoot = transform.GetChild(0);
            }
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            WeaponPickupArt.Attach(this);
            IsAvailable.OnValueChanged += OnAvailabilityChanged;
            UpdateVisualState(IsAvailable.Value);
        }

        public override void OnNetworkDespawn()
        {
            IsAvailable.OnValueChanged -= OnAvailabilityChanged;
            base.OnNetworkDespawn();
        }

        private void OnAvailabilityChanged(bool previousValue, bool newValue)
        {
            UpdateVisualState(newValue);
            if (!newValue && AudioManager.Instance != null)
            {
                AudioManager.Instance.Play3D(PickupCue(itemType), transform.position);
            }
        }

        // The shop items sound like what they are (a spatula's ring, a jug of oil, the can opening, a helmet strap); the rest share the generic grab.
        public static SoundCue PickupCue(PickupItemType type)
        {
            switch (type)
            {
                case PickupItemType.Spatula: return SoundCue.SpatulaGrab;
                case PickupItemType.CookingOil: return SoundCue.JugSlosh;
                case PickupItemType.EnergyDrink: return SoundCue.EnergyDrink;
                case PickupItemType.Helmet: return SoundCue.HelmetEquip;
                default: return SoundCue.ItemPickup;
            }
        }

        private void UpdateVisualState(bool available)
        {
            if (visualRoot != null)
            {
                visualRoot.gameObject.SetActive(available);
            }
            else
            {
                var renderers = GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < renderers.Length; i++)
                {
                    renderers[i].enabled = available;
                }
            }
        }

        private void Update()
        {
            if (IsAvailable.Value && visualRoot != null)
            {
                visualRoot.Rotate(0f, 65f * Time.deltaTime, 0f, Space.World);
            }

            // Bats never come back once taken: a handful are out each match (MatchStateNetwork) and that's it.
            if (IsServer && IsSpawned && !IsAvailable.Value && LiveThisMatch && respawnSeconds > 0f && itemType != PickupItemType.BaseballBat)
            {
                _respawnTimer += Time.deltaTime;
                if (_respawnTimer >= respawnSeconds)
                {
                    _respawnTimer = 0f;
                    IsAvailable.Value = true;
                }
            }
        }

        public string GetPromptText(NetworkPlayerCharacter player)
        {
            if (!IsAvailable.Value || player == null) return string.Empty;

            switch (itemType)
            {
                case PickupItemType.BabyOil:
                    if (player.Role.Value == PlayerRole.Hunter)
                    {
                        int maxOil = GameConfig.Instance != null ? GameConfig.Instance.maxBabyOilCarry : 3;
                        if (player.BabyOilCount.Value < maxOil) return "[F] Pick Up Baby Oil";
                        return player.OilGunPressure.Value < player.OilGunCapacity
                            ? "[F] Refill Oil Gun With Baby Oil"
                            : $"Baby Oil (Full {maxOil}/{maxOil})";
                    }
                    return "Baby Oil Bottle (Hunter Item)";

                case PickupItemType.BaseballBat:
                    if (player.Role.Value == PlayerRole.Survivor)
                    {
                        return player.BatDurability.Value > 0 ? "Baseball Bat (Already Equipped)"
                            : player.HoldingSpatula ? "[F] Swap Spatula For Baseball Bat (2 Hits)"
                            : "[F] Pick Up Baseball Bat (2 Hits)";
                    }
                    return "Baseball Bat (Survivor Item)";

                case PickupItemType.Medkit:
                    if (player.Role.Value == PlayerRole.Survivor)
                    {
                        return $"[F] Pick Up MedKit (+{(GameConfig.Instance != null ? GameConfig.Instance.medkitHealAmount : 25)} HP)";
                    }
                    return "MedKit (Survivor Item)";

                case PickupItemType.Spatula:
                    if (player.Role.Value != PlayerRole.Survivor) return "Spatula (Survivor Item)";
                    return player.HoldingSpatula ? "Spatula (Already Equipped)"
                        : player.BatDurability.Value > 0 ? $"[F] Swap Bat For Spatula ({UniqueItemRules.SpatulaHits} Smacks · Stun + Knockback)"
                        : $"[F] Pick Up Spatula ({UniqueItemRules.SpatulaHits} Smacks · Stun + Knockback)";

                case PickupItemType.CookingOil:
                    if (player.Role.Value != PlayerRole.Survivor) return "Cooking Oil (Survivor Item)";
                    return player.GreaseCharges.Value >= UniqueItemRules.MaxGrease
                        ? $"Cooking Oil (Full {UniqueItemRules.MaxGrease}/{UniqueItemRules.MaxGrease})"
                        : "[F] Take The Fryer Oil (Spill It So Diddy Slips)";

                case PickupItemType.EnergyDrink:
                    if (player.Role.Value != PlayerRole.Survivor) return "Energy Drink (Survivor Item)";
                    return player.SugarRushRemaining.Value > 0f
                        ? "Energy Drink (Already Wired)"
                        : $"[F] Chug Energy Drink (+{(UniqueItemRules.SugarRushSpeed - 1f) * 100f:0}% Speed {UniqueItemRules.SugarRushSeconds:0}s)";

                case PickupItemType.Helmet:
                    if (player.Role.Value != PlayerRole.Survivor) return "Hockey Helmet (Survivor Item)";
                    return player.HelmetCharges.Value >= UniqueItemRules.MaxHelmet
                        ? "Hockey Helmet (Already Wearing One)"
                        : "[F] Put On Hockey Helmet (Blocks 1 Axe Hit)";
            }

            return string.Empty;
        }

        public bool CanInteract(NetworkPlayerCharacter player)
        {
            if (!IsAvailable.Value || player == null || !player.IsAlive.Value || player.IsHidden.Value)
            {
                return false;
            }

            if (Vector3.Distance(player.transform.position, transform.position) > 2.8f)
            {
                return false;
            }

            switch (itemType)
            {
                case PickupItemType.BabyOil:
                    int maxOil = GameConfig.Instance != null ? GameConfig.Instance.maxBabyOilCarry : 3;
                    // Full bottles still top up the oil gun (TryCollectItemServer refills its pressure).
                    return player.Role.Value == PlayerRole.Hunter &&
                        (player.BabyOilCount.Value < maxOil || player.OilGunPressure.Value < player.OilGunCapacity);

                // One melee slot: USE can swap weapons; automatic collection only fills an empty slot.
                case PickupItemType.BaseballBat:
                    return player.Role.Value == PlayerRole.Survivor && !player.IsTraitor.Value && player.BatDurability.Value <= 0;

                case PickupItemType.Spatula:
                    return player.Role.Value == PlayerRole.Survivor && !player.HoldingSpatula;

                case PickupItemType.Medkit:
                    return player.Role.Value == PlayerRole.Survivor && player.MedkitCount.Value < 3;

                case PickupItemType.CookingOil:
                    return player.Role.Value == PlayerRole.Survivor && player.GreaseCharges.Value < UniqueItemRules.MaxGrease;

                case PickupItemType.EnergyDrink:
                    return player.Role.Value == PlayerRole.Survivor && player.SugarRushRemaining.Value <= 0f;

                case PickupItemType.Helmet:
                    return player.Role.Value == PlayerRole.Survivor && player.HelmetCharges.Value < UniqueItemRules.MaxHelmet;
            }

            return false;
        }

        public void InteractServer(NetworkPlayerCharacter player)
            => CollectServer(player, false);

        public void TryAutoCollectServer(NetworkPlayerCharacter player)
        {
            if (player != null && player.CanAutoCollectItem(this)) CollectServer(player, true);
        }

        private void CollectServer(NetworkPlayerCharacter player, bool automatic)
        {
            if (!IsServer || player == null || !player.CanActServer || !CanInteract(player)) return;
            if (!GameplayPhysics.HasLineOfSight(player.transform.position + Vector3.up * 0.9f,
                transform.position, player.transform, transform)) return;

            bool collected = player.TryCollectItemServer(itemType, !automatic);
            if (collected)
            {
                _respawnTimer = 0f;
                IsAvailable.Value = false;
                if (automatic && !UniqueItemRules.IsUnique(itemType))
                    player.ItemNoticeRpc(itemType == PickupItemType.BaseballBat ? "PICKED UP BASEBALL BAT"
                        : itemType == PickupItemType.Medkit ? "PICKED UP MEDKIT" : "PICKED UP BABY OIL");
            }
        }

        public void ResetPickupServer()
        {
            if (!IsServer) return;
            _respawnTimer = 0f;
            IsAvailable.Value = LiveThisMatch;
        }

        /// <summary>Server: whether this pickup is out at all this match (only some of the bat and medkit spots are).</summary>
        public bool LiveThisMatch { get; private set; } = true;

        public void SetLiveThisMatchServer(bool live)
        {
            if (!IsServer) return;
            LiveThisMatch = live;
            _respawnTimer = 0f;
            IsAvailable.Value = live;
        }

        /// <summary>How many of the map's bat spots have a bat each match.</summary>
        public const int BatsPerMatch = 3;
    }
}
