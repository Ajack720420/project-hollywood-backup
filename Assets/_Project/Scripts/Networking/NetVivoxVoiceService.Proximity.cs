using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace ProjectHollywood.Networking
{
    // Project Hollywood addition to the Tales of a YN voice service: a positional proximity channel next to
    // the group channel. VoiceRoutingRules decides which one you talk on and whether the group is muted.
    public sealed partial class NetVivoxVoiceService
    {
        private bool proximityJoined, routingProximity, groupOutputMuted, transmitKnown, transmitOnProximity, positionSent;
        private GameObject listener;
        private float nextPositionUpdateAt, lastPositionSentAt;
        private Vector3 sentPosition, sentForward;
        private Task pendingTransmitTask;
        private readonly List<string> speakingNames = new List<string>();

        public bool ProximityAvailable => connected && proximityJoined;
        public bool RoutingProximity => routingProximity && ProximityAvailable;
        /// <summary>Display names currently talking on the channel you hear (filter by distance before showing).</summary>
        public IReadOnlyList<string> SpeakingDisplayNames => speakingNames;
        private string ProximityChannelName => string.IsNullOrEmpty(activeChannelName) ? null : VoiceRoutingRules.ProximityChannel(activeChannelName);
        private string SummaryChannelName => RoutingProximity ? ProximityChannelName : activeChannelName;

        /// <summary>Called every frame by the session director with the local player's state.</summary>
        public void SetRouting(bool useProximity, bool muteGroupOutput, GameObject localPlayer)
        {
            routingProximity = useProximity;
            listener = localPlayer;
            muteGroupOutput &= RoutingProximity;
            if (groupOutputMuted != muteGroupOutput)
            {
                groupOutputMuted = muteGroupOutput;
                if (connected) ApplyParticipantMutePreferences();
            }
        }

        private void ResetProximityState()
        {
            proximityJoined = transmitKnown = transmitOnProximity = positionSent = false;
            speakingNames.Clear();
            nextPositionUpdateAt = 0;
        }

        private void TickProximityRouting()
        {
            if (!connected) return;
            object service = vivox ?? ResolveVivoxService();
            if (service == null) return;

            // Everyone in the proximity channel needs a position (ghosts still hear the living near them).
            float now = Time.realtimeSinceStartup;
            if (proximityJoined && listener != null && now >= nextPositionUpdateAt)
            {
                nextPositionUpdateAt = now + VoiceRoutingRules.PositionUpdateSeconds;
                Transform body = listener.transform;
                if (!positionSent || now >= lastPositionSentAt + 3f
                    || VoiceRoutingRules.PositionChanged(sentPosition, body.position, sentForward, body.forward))
                {
                    try { NetCloudReflection.Invoke(service, "Set3DPosition", listener, ProximityChannelName, true); }
                    catch (Exception ex) { ReportRuntimeVoiceFailure("position update", ex); }
                    positionSent = true; lastPositionSentAt = now;
                    sentPosition = body.position; sentForward = body.forward;
                }
            }

            bool wantProximity = RoutingProximity;
            if ((transmitKnown && transmitOnProximity == wantProximity) || (pendingTransmitTask != null && !pendingTransmitTask.IsCompleted)) return;
            string channel = wantProximity ? ProximityChannelName : activeChannelName;
            pendingTransmitTask = SetTransmissionChannelAsync(service, channel, wantProximity);
            Forget(pendingTransmitTask, "Vivox transmission switch");
        }

        private async Task SetTransmissionChannelAsync(object service, string channel, bool proximity)
        {
            Type modeType = NetCloudReflection.FindType("Unity.Services.Vivox.TransmissionMode, Unity.Services.Vivox", "Unity.Services.Vivox.TransmissionMode");
            if (modeType == null || string.IsNullOrEmpty(channel)) return;
            object single = ResolveEnum(modeType, "Single");
            object task = NetCloudReflection.Invoke(service, "SetChannelTransmissionModeAsync", single, channel);
            await NetCloudReflection.AwaitTaskObject(task, ServiceTaskTimeoutMilliseconds);
            transmitOnProximity = proximity;
            transmitKnown = true;
            lastStatus = proximity ? "Proximity voice: only players near you can hear you." : "Lobby voice: everyone can hear you.";
        }

        private static async Task<bool> TryJoinProximityChannelAsync(object service, string channelName)
        {
            try
            {
                Type capabilityType = NetCloudReflection.FindType("Unity.Services.Vivox.ChatCapability, Unity.Services.Vivox", "Unity.Services.Vivox.ChatCapability");
                Type propertiesType = NetCloudReflection.FindType("Unity.Services.Vivox.Channel3DProperties, Unity.Services.Vivox", "Unity.Services.Vivox.Channel3DProperties");
                Type fadeType = NetCloudReflection.FindType("Unity.Services.Vivox.AudioFadeModel, Unity.Services.Vivox", "Unity.Services.Vivox.AudioFadeModel");
                if (capabilityType == null || propertiesType == null || fadeType == null) return false;
                object capability = ResolveEnum(capabilityType, "AudioOnly", "TextAndAudio");
                object fade = ResolveEnum(fadeType, "InverseByDistance");
                object properties = Activator.CreateInstance(propertiesType, VoiceRoutingRules.AudibleDistance, VoiceRoutingRules.ConversationalDistance, VoiceRoutingRules.AudioFadeIntensity, fade);
                object joinTask = NetCloudReflection.Invoke(service, "JoinPositionalChannelAsync", channelName, capability, properties, null)
                    ?? NetCloudReflection.Invoke(service, "JoinPositionalChannelAsync", channelName, capability, properties);
                if (joinTask == null) return false;
                await NetCloudReflection.AwaitTaskObject(joinTask, ServiceTaskTimeoutMilliseconds);
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Voice] Proximity channel unavailable, using lobby voice only: " + CleanError(ex));
                return false;
            }
        }
    }
}
