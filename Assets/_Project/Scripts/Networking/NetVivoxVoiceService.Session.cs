using System;
using System.Collections;
using System.Reflection;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectHollywood.Networking
{
    // Async session lifecycle: the join/leave tasks plus the reflection shims that sign into Unity
    // Services and drive the Vivox SDK (initialize/login/channel join/leave). Split out of the main
    // NetVivoxVoiceService file to keep each partial under the runtime file-size budget; behaviour
    // is unchanged (same class, same private state).
    public sealed partial class NetVivoxVoiceService
    {
        private async Task JoinSessionAsync(int generation, string channelName, string displayName)
        {
            if (generation != joinGeneration || connected || !DesiredEnabled)
            {
                return;
            }

            lastStatus = "Voice: signing in to Unity services...";
            bool joinedChannel = false;

            try
            {
                Task leaveTask = pendingLeaveTask;
                if (leaveTask != null && !leaveTask.IsCompleted)
                {
                    lastStatus = "Voice: leaving previous channel...";
                    await leaveTask;
                    if (generation != joinGeneration)
                    {
                        return;
                    }
                }

                await EnsureUnityServicesSignedInAsync();
                if (generation != joinGeneration)
                {
                    return;
                }

                vivox = ResolveVivoxService();
                if (vivox == null)
                {
                    throw new InvalidOperationException("Install the Vivox package and connect Services in Project Settings.");
                }

                lastStatus = "Voice: initializing Vivox...";
                await InitializeVivoxAsync(vivox);
                if (generation != joinGeneration || !ShouldConnectAudio)
                {
                    return;
                }

                // Apply speaker/mic state before opening media streams so 0% Master Volume or muted output never pops.
                ApplyEffectiveOutputMuted();
                ApplyEffectiveInputMuted();

                lastStatus = "Voice: logging in...";
                await LoginVivoxAsync(vivox, displayName);
                if (generation != joinGeneration || !ShouldConnectAudio)
                {
                    return;
                }

                lastStatus = "Voice: joining channel...";
                await JoinGroupChannelAsync(vivox, channelName);
                joinedChannel = true;
                // Project Hollywood: the positional proximity channel for living players during a round.
                // Optional: if it cannot be joined, everyone simply stays on the group channel.
                proximityJoined = await TryJoinProximityChannelAsync(vivox, VoiceRoutingRules.ProximityChannel(channelName));
                if (generation != joinGeneration || !ShouldConnectAudio)
                {
                    await LeaveJoinedChannelAsync(vivox, channelName);
                    return;
                }

                activeChannelName = channelName;
                connected = true;
                ApplyEffectiveOutputMuted();
                ApplyEffectiveInputMuted();
                RefreshParticipantSummary();
                ApplyParticipantMutePreferences();
                lastStatus = "Vivox voice connected.";
                manager?.Toast("Voice chat connected. " + (!VoiceMicrophone.CanTalk ? VoiceMicrophone.ListeningOnly : PushToTalk ? TalkHint + " to talk." : "Change voice options in Settings > Voice Chat."));
            }
            catch (Exception ex)
            {
                if (joinedChannel)
                {
                    try
                    {
                        await LeaveJoinedChannelAsync(vivox, channelName);
                    }
                    catch (Exception cleanupEx)
                    {
                        Debug.LogWarning(
                            "[Voice] Vivox failed to clean up a partial channel join: " + CleanError(cleanupEx));
                    }
                }

                if (generation != joinGeneration)
                {
                    return;
                }

                connected = false;
                activeChannelName = null;
                ResetProximityState();
                participantSummary = "Voice roster unavailable.";
                lastStatus = "Voice unavailable: " + CleanError(ex);
                nextJoinRetryAt = Time.realtimeSinceStartup + 30f;
                manager?.Toast(lastStatus);
            }
            finally
            {
                if (activeJoinGeneration == generation)
                {
                    joining = false;
                    activeJoinGeneration = 0;
                    if (generation != joinGeneration)
                    {
                        StartJoin();
                    }
                }

                if (pendingJoinGeneration == generation)
                {
                    pendingJoinGeneration = 0;
                    pendingJoinTask = null;
                }
            }
        }

        private async Task LeaveSessionAsync(Task joinTaskToFinish)
        {
            activeChannelName = null;
            ResetProximityState();
            appliedVolumes.Clear();
            connected = false;
            hasActiveSpeaker = false;
            participantCount = 0;
            participantSummary = "No voice roster yet.";
            micMuteKnown = false;
            outputMuteKnown = false;
            outputVolumeKnown = false;
            currentMicMuted = true;
            userOutputMuted = PlayerPrefs.GetInt(OutputMutedPrefKey, 0) != 0;
            currentOutputMuted = IsEffectiveOutputMuted;

            if (joinTaskToFinish != null && !joinTaskToFinish.IsCompleted)
            {
                try
                {
                    await joinTaskToFinish;
                }
                catch (Exception)
                {
                    // The join path reports its own failure; the leave still needs to finish cleanup.
                }
            }

            object service = vivox ?? ResolveVivoxService();
            if (service == null)
            {
                return;
            }

            try
            {
                // Leave the group and proximity channels together.
                object leaveTask = NetCloudReflection.Invoke(service, "LeaveAllChannelsAsync");
                await NetCloudReflection.AwaitTaskObject(leaveTask, ServiceTaskTimeoutMilliseconds);

                if (NetCloudReflection.GetBoolMember(service, "IsLoggedIn"))
                {
                    object logoutTask = NetCloudReflection.Invoke(service, "LogoutAsync");
                    await NetCloudReflection.AwaitTaskObject(logoutTask, ServiceTaskTimeoutMilliseconds);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Voice] Vivox leave failed: " + CleanError(ex));
            }
        }

        private static async Task EnsureUnityServicesSignedInAsync()
        {
            Type unityServicesType = NetCloudReflection.FindType(
                "Unity.Services.Core.UnityServices, Unity.Services.Core",
                "Unity.Services.Core.UnityServices");
            Type authType = NetCloudReflection.FindType(
                "Unity.Services.Authentication.AuthenticationService, Unity.Services.Authentication",
                "Unity.Services.Authentication.AuthenticationService");

            if (unityServicesType == null || authType == null)
            {
                throw new InvalidOperationException("Install Unity Services Core and Authentication for Vivox.");
            }

            string state = NetCloudReflection.GetMemberSafe(unityServicesType, "State")?.ToString();
            if (string.Equals(state, "Initialized", StringComparison.OrdinalIgnoreCase))
            {
                unityServicesInitialized = true;
            }

            if (!unityServicesInitialized)
            {
                if (unityServicesInitializeTask == null
                    || unityServicesInitializeTask.IsFaulted
                    || unityServicesInitializeTask.IsCanceled)
                {
                    object initTask = NetCloudReflection.Invoke(unityServicesType, "InitializeAsync");
                    if (initTask == null)
                    {
                        throw new InvalidOperationException("UnityServices.InitializeAsync is unavailable.");
                    }

                    unityServicesInitializeTask = NetCloudReflection.AwaitTaskObject(
                        initTask, ServiceTaskTimeoutMilliseconds);
                }

                await unityServicesInitializeTask;
                unityServicesInitialized = true;
            }

            object auth = NetCloudReflection.GetSingletonInstance(authType);
            if (auth == null)
            {
                throw new InvalidOperationException("AuthenticationService is unavailable.");
            }

            if (!NetCloudReflection.GetBoolMember(auth, "IsSignedIn"))
            {
                object signInTask = NetCloudReflection.Invoke(auth, "SignInAnonymouslyAsync");
                await NetCloudReflection.AwaitTaskObject(signInTask, ServiceTaskTimeoutMilliseconds);
            }
        }

        private static object ResolveVivoxService()
        {
            Type vivoxType = NetCloudReflection.FindType(
                "Unity.Services.Vivox.VivoxService, Unity.Services.Vivox",
                "Unity.Services.Vivox.VivoxService");
            return vivoxType != null ? NetCloudReflection.GetSingletonInstance(vivoxType) : null;
        }

        private static async Task InitializeVivoxAsync(object service)
        {
            if (vivoxInitialized)
            {
                return;
            }

            object configOptions = BuildVivoxConfigurationOptions();
            object initTask = (configOptions != null ? NetCloudReflection.Invoke(service, "InitializeAsync", configOptions) : null)
                ?? NetCloudReflection.Invoke(service, "InitializeAsync", new object[] { null })
                ?? NetCloudReflection.Invoke(service, "InitializeAsync");
            if (initTask == null)
            {
                throw new InvalidOperationException("Vivox InitializeAsync is unavailable.");
            }

            await NetCloudReflection.AwaitTaskObject(initTask, ServiceTaskTimeoutMilliseconds);
            ConfigureVivoxAudioProcessing(service);

            vivoxInitialized = true;
        }

        private static object BuildVivoxConfigurationOptions()
        {
            Type optionsType = NetCloudReflection.FindType(
                "Unity.Services.Vivox.VivoxConfigurationOptions, Unity.Services.Vivox",
                "Unity.Services.Vivox.VivoxConfigurationOptions");
            if (optionsType == null)
            {
                return null;
            }

            object options = Activator.CreateInstance(optionsType);
            // Keep Unity FMOD mix levels steady and yield Android AudioRecord cleanly when interrupted.
            NetCloudReflection.TrySetMember(options, "DisableAudioDucking", true);
            NetCloudReflection.TrySetMember(options, "MobileRecordingConflictAvoidance", true);
            if (Application.isMobilePlatform)
            {
                // Keep Bluetooth headsets on A2DP instead of HFP/SCO telephony mode, which collides with 48 kHz FMOD into grating static,
                // disable dynamic HAL voice-processing swaps that trigger Android audio recovery resets, and widen OpenSL buffers slightly.
                Type btType = NetCloudReflection.FindType(
                    "Unity.Services.Vivox.BluetoothProfile, Unity.Services.Vivox",
                    "Unity.Services.Vivox.BluetoothProfile");
                if (btType != null)
                {
                    NetCloudReflection.TrySetMember(options, "BluetoothProfile", ResolveEnum(btType, "A2DP"));
                }
                NetCloudReflection.TrySetMember(options, "DynamicVoiceProcessingSwitching", false);
                NetCloudReflection.TrySetMember(options, "CaptureDeviceBufferSizeIntervals", 4);
                NetCloudReflection.TrySetMember(options, "RenderDeviceBufferSizeIntervals", 6);
            }
            return options;
        }

        private static void ConfigureVivoxAudioProcessing(object service)
        {
            try
            {
                NetCloudReflection.Invoke(service, "EnableAcousticEchoCancellation");
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Voice] Vivox echo cancellation unavailable: " + CleanError(ex));
            }

            object globalAudio = NetCloudReflection.GetMemberSafe(service, "VivoxGlobalAudioSettings");
            if (globalAudio == null)
            {
                return;
            }

            NetCloudReflection.TrySetMember(globalAudio, "AudioClippingProtectorEnabled", true);
            NetCloudReflection.TrySetMember(globalAudio, "PositionalChannelVolumeProtectionEnabled", true);
            NetCloudReflection.TrySetMember(globalAudio, "NoiseSuppressionEnabled", true);
            if (Application.isMobilePlatform)
            {
                // Avoid running mobile platform hardware AEC on top of Unity's media stream and Vivox software AEC.
                NetCloudReflection.TrySetMember(globalAudio, "PlatformAcousticEchoCancellationEnabled", false);
                NetCloudReflection.TrySetMember(globalAudio, "DynamicVoiceProcessingSwitchingEnabled", false);
            }
        }

        private static async Task LoginVivoxAsync(object service, string displayName)
        {
            if (NetCloudReflection.GetBoolMember(service, "IsLoggedIn"))
            {
                return;
            }

            object options = null;
            Type optionsType = NetCloudReflection.FindType(
                "Unity.Services.Vivox.LoginOptions, Unity.Services.Vivox",
                "Unity.Services.Vivox.LoginOptions");
            if (optionsType != null)
            {
                options = Activator.CreateInstance(optionsType);
                NetCloudReflection.TrySetMember(options, "DisplayName", displayName);
                NetCloudReflection.TrySetMember(options, "EnableTTS", false);
            }

            object loginTask = options != null
                ? NetCloudReflection.Invoke(service, "LoginAsync", options)
                : NetCloudReflection.Invoke(service, "LoginAsync", new object[] { null });
            if (loginTask == null)
            {
                loginTask = NetCloudReflection.Invoke(service, "LoginAsync");
            }

            await NetCloudReflection.AwaitTaskObject(loginTask, ServiceTaskTimeoutMilliseconds);
        }

        private static async Task JoinGroupChannelAsync(object service, string channelName)
        {
            Type chatCapabilityType = NetCloudReflection.FindType(
                "Unity.Services.Vivox.ChatCapability, Unity.Services.Vivox",
                "Unity.Services.Vivox.ChatCapability");
            if (chatCapabilityType == null)
            {
                throw new InvalidOperationException("Vivox ChatCapability type is unavailable.");
            }

            object capability = ResolveEnum(chatCapabilityType, "AudioOnly", "TextAndAudio");
            object joinTask = NetCloudReflection.Invoke(service, "JoinGroupChannelAsync", channelName, capability, null)
                ?? NetCloudReflection.Invoke(service, "JoinGroupChannelAsync", channelName, capability);
            if (joinTask == null)
            {
                throw new InvalidOperationException("Vivox JoinGroupChannelAsync is unavailable.");
            }

            await NetCloudReflection.AwaitTaskObject(joinTask, ServiceTaskTimeoutMilliseconds);
        }

        private static async Task LeaveJoinedChannelAsync(object service, string channelName)
        {
            if (service == null || string.IsNullOrWhiteSpace(channelName))
            {
                return;
            }

            object leaveTask = NetCloudReflection.Invoke(service, "LeaveAllChannelsAsync")
                ?? NetCloudReflection.Invoke(service, "LeaveChannelAsync", channelName);
            if (leaveTask != null)
            {
                await NetCloudReflection.AwaitTaskObject(leaveTask, ServiceTaskTimeoutMilliseconds);
            }
        }

    }
}
