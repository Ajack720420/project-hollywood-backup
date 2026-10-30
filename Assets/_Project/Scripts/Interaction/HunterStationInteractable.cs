using ProjectHollywood.Audio;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Interaction
{
    public enum HunterStation : byte { SecurityMonitors = 0, DeepFryer = 1 }

    /// <summary>
    /// Hunter-only shop stations, so Diddy has his own reasons to visit the shops: the Wal-Debt CCTV reveals every
    /// guest for a few seconds; the Combover deep fryer refills his oil gun. Each has a long shared cooldown.
    /// Host-authoritative; the cooldown is replicated so every hunter sees the same "recharging" prompt.
    /// </summary>
    public class HunterStationInteractable : NetworkBehaviour, IInteractable, IInteractionAvailability
    {
        public HunterStation station;
        public NetworkVariable<double> ReadyAt = new NetworkVariable<double>(0);

        double Now => IsSpawned && NetworkManager != null ? MatchClock.Now(NetworkManager) : Time.timeAsDouble;
        public float CooldownRemaining => Mathf.Max(0f, (float)(ReadyAt.Value - Now));
        public bool HasAvailableAction(NetworkPlayerCharacter player) => CooldownRemaining <= 0f;

        public string GetPromptText(NetworkPlayerCharacter player)
        {
            if (player == null || player.Role.Value != PlayerRole.Hunter) return string.Empty;
            string name = station == HunterStation.SecurityMonitors ? "CCTV" : "Deep Fryer";
            if (CooldownRemaining > 0f) return $"{name} (Recharging {CooldownRemaining:0}s)";
            return station == HunterStation.SecurityMonitors
                ? $"[F] Check The CCTV (See Every Guest {UniqueItemRules.CctvRevealSeconds:0}s)"
                : "[F] Refill Oil From The Deep Fryer";
        }

        // True during the cooldown too, so the hunter gets the "recharging" prompt instead of nothing.
        public bool CanInteract(NetworkPlayerCharacter player) =>
            player != null && player.Role.Value == PlayerRole.Hunter && player.IsAlive.Value && !player.IsHidden.Value &&
            !player.IsStunned.Value && Vector3.Distance(player.transform.position, transform.position) <= 2.6f;

        public void InteractServer(NetworkPlayerCharacter player)
        {
            if (!IsServer || player == null || !player.CanActServer || !CanInteract(player) || CooldownRemaining > 0f) return;
            if (station == HunterStation.SecurityMonitors)
            {
                player.IsSeeActive.Value = true;
                player.SeeRemaining.Value = Mathf.Max(player.SeeRemaining.Value, UniqueItemRules.CctvRevealSeconds);
                ReadyAt.Value = Now + UniqueItemRules.CctvCooldown;
                player.ItemNoticeRpc("CCTV — EVERY GUEST IS ON CAMERA");
            }
            else
            {
                int maxOil = GameConfig.Instance != null ? GameConfig.Instance.maxBabyOilCarry : 3;
                player.OilGunPressure.Value = player.OilGunCapacity;
                player.BabyOilCount.Value = Mathf.Min(maxOil, player.BabyOilCount.Value + 1);
                ReadyAt.Value = Now + UniqueItemRules.FryerCooldown;
                player.ItemNoticeRpc("DEEP FRYER — OIL GUN FULL, +1 BOTTLE");
            }
            player.PresentInteractionServer(InteractionKind.Pickup);
            ProjectHollywood.Networking.MatchStateNetwork.Instance?.NoteDareStationServer(player, station);
            PresentUseRpc(station);
        }

        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        private void PresentUseRpc(HunterStation used)
        {
            // Audible to nearby guests too: the CCTV beep or the fryer splash is the tell that he was here.
            AudioManager.Instance?.Play3D(used == HunterStation.SecurityMonitors ? SoundCue.AbilityActivate : SoundCue.BabyOilSplash, transform.position, 22f);
        }

        public void ResetStationServer() { if (IsServer) ReadyAt.Value = 0; }
    }
}
