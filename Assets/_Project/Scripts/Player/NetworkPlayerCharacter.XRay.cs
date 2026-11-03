using ProjectHollywood.Audio;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Player
{
    /// <summary>
    /// Diddy's X-ray (XRayRules) on his Reveal button: a few seconds of seeing every guest near him through walls and into
    /// hiding spots, then a long recharge. The host times it and tells the guests in range they've been seen (bot guests
    /// scatter, AI Diddy follows up); Diddy's own screen draws them (XRayVision).
    /// </summary>
    public partial class NetworkPlayerCharacter
    {
        public NetworkVariable<float> XRayRemaining = new NetworkVariable<float>(0f,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public NetworkVariable<float> XRayCooldown = new NetworkVariable<float>(0f,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public bool XRayOn => XRayRemaining.Value > 0f;
        /// <summary>Owner, local clock: when Diddy's X-ray last found this guest (ScreenEffectsDirector flashes the edges).</summary>
        public float XRaySpottedAt { get; private set; } = -100f;
        /// <summary>Server: the hiding spot this guest is in (AI Diddy's X-ray goes straight to it).</summary>
        public Interaction.HidingSpotInteractable CurrentHidingSpot => _currentHidingSpot;

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestXRayRpc() => TryXRayServer();

        /// <summary>Server: Diddy turns his X-ray on. False when he can't now (says why when it's the recharge).</summary>
        public bool TryXRayServer()
        {
            if (!IsServer || Role.Value != PlayerRole.Hunter || !CanActServer || IsHidden.Value || XRayOn) return false;
            var match = MatchStateNetwork.Instance;
            if (match == null || !match.IsSpawned || match.Phase.Value != MatchPhase.Playing) return false;
            if (XRayCooldown.Value > 0f) { MechanicsNoticeServer(XRayRules.RechargingNotice(XRayCooldown.Value)); return false; }
            XRayRemaining.Value = XRayRules.Seconds;
            XRayCooldown.Value = XRayRules.Cooldown;
            PlaySoundClientRpc(SoundCue.XRay, transform.position);
            int seen = 0;
            foreach (var guest in MechanicsActors)
            {
                if (!XRayShows(guest)) continue;
                seen++;
                guest.XRaySpottedRpc();
            }
            // Bot guests treat it like a scream from where he stands: the ones it found get moving.
            if (seen > 0) SurvivorTactics.HearCallout(transform.position);
            SessionController.Instance?.WriteTelemetry($"XRAY by={PlayerNameNet.Value} at={transform.position} seen={seen}");
            return true;
        }

        /// <summary>Whether this Diddy's X-ray shows a guest right now (any peer: positions and states are replicated).</summary>
        public bool XRayShows(NetworkPlayerCharacter guest) =>
            guest != null && guest != this && guest.IsSpawned && guest.Role.Value == PlayerRole.Survivor && !guest.IsRecoveryProxy.Value &&
            XRayRules.Shows(guest.IsAlive.Value, guest.HasEscaped.Value, guest.IsDealt, transform.position, guest.transform.position);

        // To the guest's own player: you've been seen.
        [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
        private void XRaySpottedRpc()
        {
            if (!IsOwner || IsBot.Value || IsRecoveryProxy.Value) return;
            XRaySpottedAt = Time.unscaledTime;
            UI.YNArsenalHud.Notice(this, XRayRules.SpottedNotice);
            AudioManager.Instance?.Play2D(SoundCue.TeamPingDanger, .9f);
        }

        private void TickXRayServer(float dt)
        {
            if (XRayRemaining.Value > 0f) XRayRemaining.Value = Mathf.Max(0f, XRayRemaining.Value - dt);
            if (XRayCooldown.Value > 0f) XRayCooldown.Value = Mathf.Max(0f, XRayCooldown.Value - dt);
        }

        // A new match: Diddy's first look comes XRayRules.FirstUseSeconds in.
        private void ResetXRayServer()
        {
            XRayRemaining.Value = 0f;
            XRayCooldown.Value = Role.Value == PlayerRole.Hunter ? XRayRules.FirstUseSeconds : 0f;
        }
    }
}
