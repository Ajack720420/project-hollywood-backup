using System;
using System.Collections;
using System.Reflection;
using System.Threading.Tasks;
using ProjectHollywood.Audio;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectHollywood.Networking
{
    /// <summary>
    /// Optional Vivox bridge for the Mirror session. Reflection keeps LAN-only/editor builds alive
    /// until Unity imports the Vivox package and the project is linked to a Unity Dashboard project.
    /// </summary>
    public sealed partial class NetVivoxVoiceService
    {
        private const string EnabledPrefKey = "ph.voice.enabled";
        private const string PushToTalkPrefKey = "ph.voice.push_to_talk";
        private const string PadMicPrefKey = "ph.voice.pad_mic_open";
        private const string OutputMutedPrefKey = "ph.voice.output_muted";
        private const string HudVisiblePrefKey = "ph.voice.hud_visible";
        private const string HudAutoHidePrefKey = "ph.voice.hud_auto_hide";
        private const float ParticipantRefreshSeconds = 0.25f;
        private const int MaxChannelNameLength = 60;
        private const int ServiceTaskTimeoutMilliseconds = 20000;

        private static Task<object> unityServicesInitializeTask;
        private static bool unityServicesInitialized;
        private static bool vivoxInitialized;

        private readonly IVoiceSessionHost manager;

        private object vivox;
        private string pendingChannelName;
        private string pendingDisplayName;
        private string activeChannelName;
        private string participantSummary = "No voice roster yet.";
        private string lastStatus = "Voice idle.";
        private int joinGeneration;
        private int activeJoinGeneration;
        private int pendingJoinGeneration;
        private Task pendingJoinTask;
        private Task pendingLeaveTask;
        private bool joining;
        private bool connected;
        private bool manualMicMuted;
        private bool currentMicMuted = true;
        private bool userOutputMuted;
        private bool currentOutputMuted;
        private int currentOutputVolume;
        private bool hasActiveSpeaker;
        private int participantCount;
        private bool micMuteKnown;
        private bool applicationActive = true;
        private bool remoteHumanPresent = true;
        private bool outputMuteKnown;
        private bool outputVolumeKnown;
        private float nextParticipantRefreshAt;
        private float nextJoinRetryAt;
        private float nextDeviceControlRetryAt;
        private float nextRuntimeWarningAt;
        private readonly System.Collections.Generic.Dictionary<object, int> appliedVolumes = new System.Collections.Generic.Dictionary<object, int>();

        public NetVivoxVoiceService(IVoiceSessionHost manager)
        {
            this.manager = manager;
            userOutputMuted = PlayerPrefs.GetInt(OutputMutedPrefKey, 0) != 0;
            currentOutputMuted = IsEffectiveOutputMuted;
        }

        public bool DesiredEnabled => VoiceEnabledSetting;
        /// <summary>The saved voice on/off choice, readable before a voice session exists (the menus ask for the mic with it).</summary>
        public static bool VoiceEnabledSetting => PlayerPrefs.GetInt(EnabledPrefKey, 1) != 0;
        /// <summary>
        /// What to do for push-to-talk: hold the N key, tap the on-screen TALK button on touch screens, or on a controller
        /// switch the mic on from the pause menu (VoiceInputRules.TalkHint).
        /// </summary>
        public static string TalkHint => VoiceInputRules.TalkHint(ProjectHollywood.Player.GameControls.UsingController, ProjectHollywood.Player.TouchControls.Active);
        public bool PushToTalk => PlayerPrefs.GetInt(PushToTalkPrefKey, 1) != 0;
        /// <summary>
        /// A controller's mic switch under push-to-talk (VoiceInputRules.PushToTalkHeld). Off unless the player turned it
        /// on; saved, so someone who wants an open mic on a pad sets it once. Readable before a voice session exists.
        /// </summary>
        public static bool PadMicOpen => PlayerPrefs.GetInt(PadMicPrefKey, 0) != 0;
        public static void SetPadMicOpen(bool open) => SetVoicePref(PadMicPrefKey, open);
        public bool IsConnected => connected;
        public bool IsConnecting => joining;
        public bool IsMicMuted => currentMicMuted;
        public bool IsOutputMuted => IsEffectiveOutputMuted || currentOutputMuted;
        public bool HasRemoteHuman => remoteHumanPresent;
        public bool HudVisible => PlayerPrefs.GetInt(HudVisiblePrefKey, 1) != 0;
        public bool HudAutoHide => PlayerPrefs.GetInt(HudAutoHidePrefKey, 1) != 0;
        public bool HasActiveSpeaker => hasActiveSpeaker;
        public int ParticipantCount => participantCount;
        public string LastStatus => lastStatus;
        public string ActiveChannelName => activeChannelName;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            unityServicesInitializeTask = null;
            unityServicesInitialized = false;
            vivoxInitialized = false;
        }

        public static string SanitizeChannelName(string seed)
        {
            if (string.IsNullOrWhiteSpace(seed))
            {
                seed = "ph-voice";
            }

            var builder = new System.Text.StringBuilder(seed.Length);
            for (int i = 0; i < seed.Length && builder.Length < MaxChannelNameLength; i++)
            {
                char c = char.ToLowerInvariant(seed[i]);
                if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '-' || c == '_')
                {
                    builder.Append(c);
                }
                else if (builder.Length == 0 || builder[builder.Length - 1] != '-')
                {
                    builder.Append('-');
                }
            }

            string cleaned = builder.ToString().Trim('-');
            return cleaned.Length > 0 ? cleaned : "ph-voice";
        }

        public void SetSessionChannel(string channelName, string displayName)
        {
            channelName = SanitizeChannelName(channelName);
            displayName = JoinTicket.CleanName(displayName);
            bool requestedSessionChanged =
                !string.Equals(pendingChannelName, channelName, StringComparison.Ordinal)
                || !string.Equals(pendingDisplayName, displayName, StringComparison.Ordinal);
            pendingChannelName = channelName;
            pendingDisplayName = displayName;
            nextJoinRetryAt = 0f;

            if (joining && requestedSessionChanged && activeJoinGeneration == joinGeneration)
            {
                joinGeneration++;
            }

            if (connected && !string.Equals(activeChannelName, channelName, StringComparison.Ordinal))
            {
                LeaveSession();
            }

            if (ShouldConnectAudio)
            {
                StartJoin();
            }
            else
            {
                lastStatus = StandbyStatus();
            }
        }

        public void SetRemoteHumanPresent(bool present)
        {
            remoteHumanPresent = present;
        }

        public void UpdateRuntime()
        {
            if (!DesiredEnabled)
            {
                if (connected || joining)
                {
                    LeaveSession();
                }

                lastStatus = "Voice off.";
                return;
            }

            if (manager == null || !manager.SessionActive || string.IsNullOrWhiteSpace(pendingChannelName))
            {
                return;
            }

            ApplyEffectiveOutputMuted();

            if (!ShouldConnectAudio)
            {
                if (connected || joining)
                {
                    LeaveSession();
                }

                lastStatus = StandbyStatus();
                return;
            }

            if (!connected && !joining)
            {
                // Android asks for the mic first (if the menus didn't already), so voice joins with the mic it will have.
                VoiceMicrophone.AskIfNeeded(true);
                if (VoiceMicrophone.Asking) return;
                StartJoin();
                return;
            }

            if (!connected)
            {
                return;
            }

            // Open-mic mode also needs to react when a mobile permission or lifecycle state changes.
            ApplyEffectiveInputMuted();

            TickProximityRouting();

            float now = Time.realtimeSinceStartup;
            if (now >= nextParticipantRefreshAt)
            {
                nextParticipantRefreshAt = now + ParticipantRefreshSeconds;
                RefreshParticipantSummary();
            }
        }

        public void ToggleVoiceEnabled()
        {
            SetVoiceEnabled(!DesiredEnabled);
        }

        public void SetVoiceEnabled(bool enabled)
        {
            SetVoicePref(EnabledPrefKey, enabled);
            if (enabled)
            {
                nextJoinRetryAt = 0f;
                if (!ShouldConnectAudio || string.IsNullOrWhiteSpace(pendingChannelName))
                {
                    lastStatus = StandbyStatus();
                }
                else
                {
                    lastStatus = "Voice starting...";
                    StartJoin();
                }
            }
            else
            {
                LeaveSession();
                lastStatus = "Voice off.";
            }
        }

        public void TogglePushToTalk()
        {
            bool next = !PushToTalk;
            SetVoicePref(PushToTalkPrefKey, next);
            if (next)
            {
                ApplyEffectiveInputMuted();
                lastStatus = connected ? "Push-to-talk on. " + TalkHint + " to talk." : lastStatus;
            }
            else
            {
                manualMicMuted = false;
                ApplyEffectiveInputMuted();
                lastStatus = connected ? "Push-to-talk off. Mic is live." : lastStatus;
            }
        }

        /// <summary>The controller's mic switch (the pause menu's MIC button): flipped, and applied at once.</summary>
        public void TogglePadMic()
        {
            SetPadMicOpen(!PadMicOpen);
            ApplyEffectiveInputMuted();
            lastStatus = connected ? (PadMicOpen ? "Controller mic on." : "Controller mic off.") : lastStatus;
        }

        public void ToggleManualMic()
        {
            if (PushToTalk)
            {
                SetVoicePref(PushToTalkPrefKey, false);
                manualMicMuted = false;
            }
            else
            {
                manualMicMuted = !manualMicMuted;
            }

            ApplyEffectiveInputMuted();
            lastStatus = currentMicMuted ? "Mic muted." : "Mic live.";
        }

        public void ToggleOutputMuted()
        {
            userOutputMuted = !userOutputMuted;
            SetVoicePref(OutputMutedPrefKey, userOutputMuted);
            ApplyEffectiveOutputMuted();
            lastStatus = userOutputMuted ? "Voice output muted." : "Voice output live.";
        }

        public void ToggleHudVisible()
        {
            SetVoicePref(HudVisiblePrefKey, !HudVisible);
            lastStatus = HudVisible ? "Voice HUD shown." : "Voice HUD hidden.";
        }

        public void CycleHudMode()
        {
            if (!HudVisible)
            {
                SetVoicePref(HudVisiblePrefKey, true);
                SetVoicePref(HudAutoHidePrefKey, true);
                lastStatus = "Voice HUD auto-hide on.";
                return;
            }

            if (HudAutoHide)
            {
                SetVoicePref(HudAutoHidePrefKey, false);
                lastStatus = "Voice HUD stays visible.";
                return;
            }

            SetVoicePref(HudVisiblePrefKey, false);
            lastStatus = "Voice HUD hidden.";
        }

        public void ToggleHudAutoHide()
        {
            SetVoicePref(HudAutoHidePrefKey, !HudAutoHide);
            lastStatus = HudAutoHide ? "Voice HUD auto-hide on." : "Voice HUD stays visible.";
        }

        public void LeaveSession()
        {
            int leaveGeneration = ++joinGeneration;
            Task joinTaskToFinish = pendingJoinGeneration > 0 && pendingJoinGeneration < leaveGeneration
                ? pendingJoinTask
                : null;
            joining = false;

            if (!connected
                && string.IsNullOrWhiteSpace(activeChannelName)
                && pendingLeaveTask != null
                && !pendingLeaveTask.IsCompleted)
            {
                return;
            }

            pendingLeaveTask = LeaveSessionAsync(joinTaskToFinish);
            Forget(pendingLeaveTask, "Vivox leave");
        }

        public void RefreshLocalMutePreferences()
        {
            ApplyParticipantMutePreferences();
        }

        public string DescribeOverlayLine()
        {
            string mode = DesiredEnabled ? "ON" : "OFF";
            string connect = joining ? "connecting" : (connected ? "connected" : "idle");
            string mic = !VoiceMicrophone.CanTalk ? "not allowed" : currentMicMuted ? (PushToTalk ? TalkHint : "muted") : "live";
            string output = IsOutputMuted ? "speaker muted" : "speaker live";
            return "Voice " + mode + " | " + connect + " | mic " + mic + " | " + output + " | " + lastStatus;
        }

        public string DescribeControlsLine()
        {
            string hud = HudVisible ? (HudAutoHide ? "HUD auto" : "HUD fixed") : "HUD hidden";
            string ptt = PushToTalk ? TalkHint : "Manual mic";
            string mic = currentMicMuted ? "muted" : "live";
            return ptt + " | mic " + mic + " | " + hud;
        }

        public string DescribeHudText()
        {
            if (!DesiredEnabled)
            {
                return "Voice off";
            }

            if (joining)
            {
                return "Voice connecting...";
            }

            if (!connected)
            {
                return "Voice standby";
            }

            string mic = !VoiceMicrophone.CanTalk ? "Listening only" : currentMicMuted ? (PushToTalk ? TalkHint : "Muted") : "Live";
            string output = IsOutputMuted ? "speaker off" : "speaker on";
            return mic + " | " + output + " | " + participantSummary;
        }

        private float CurrentMasterVolume =>
            AudioManager.Instance != null ? AudioManager.Instance.masterVolume : AudioListener.volume;

        private bool MasterAudioSilenced =>
            VoiceOutputRules.IsMasterSilenced(CurrentMasterVolume, AudioListener.pause);

        private bool IsEffectiveOutputMuted =>
            VoiceOutputRules.EffectiveOutputMuted(userOutputMuted, CurrentMasterVolume, AudioListener.pause);

        private bool ShouldConnectAudio =>
            VoiceOutputRules.NeedsAudioSession(manager != null && manager.SessionActive, DesiredEnabled, remoteHumanPresent, CurrentMasterVolume, AudioListener.pause);

        private string StandbyStatus()
        {
            if (!DesiredEnabled) return "Voice off.";
            if (MasterAudioSilenced) return "Voice muted (Master volume 0%).";
            if (!remoteHumanPresent) return "Voice waiting for other players.";
            return manager != null && manager.SessionActive ? "Voice standby." : "Voice ready when online.";
        }

        private void StartJoin()
        {
            if (joining || connected || !ShouldConnectAudio || string.IsNullOrWhiteSpace(pendingChannelName))
            {
                return;
            }

            if (Time.realtimeSinceStartup < nextJoinRetryAt)
            {
                return;
            }

            int generation = ++joinGeneration;
            joining = true;
            activeJoinGeneration = generation;
            pendingJoinGeneration = generation;
            pendingJoinTask = JoinSessionAsync(generation, pendingChannelName, pendingDisplayName);
            Forget(pendingJoinTask, "Vivox join");
        }

        private void ApplyInputMuted(bool muted)
        {
            // Without the mic permission (an Android player who declined) voice is listen-only.
            muted = VoiceInputRules.MustMute(muted, VoiceMicrophone.CanTalk, applicationActive);
            if (micMuteKnown && currentMicMuted == muted)
            {
                return;
            }

            if (!micMuteKnown && Time.realtimeSinceStartup < nextDeviceControlRetryAt)
            {
                return;
            }

            object service = vivox ?? ResolveVivoxService();
            if (service != null)
            {
                try
                {
                    NetCloudReflection.Invoke(service, muted ? "MuteInputDevice" : "UnmuteInputDevice");
                    currentMicMuted = muted || NetCloudReflection.GetBoolMember(service, "IsInputDeviceMuted");
                }
                catch (Exception ex)
                {
                    currentMicMuted = true;
                    micMuteKnown = false;
                    ReportRuntimeVoiceFailure("microphone control", ex);
                    return;
                }
            }
            else
            {
                currentMicMuted = muted;
            }

            micMuteKnown = true;
        }

        private void ApplyEffectiveInputMuted()
        {
            ApplyInputMuted(PushToTalk ? !IsPushToTalkHeld() : manualMicMuted);
        }

        /// <summary>Called during mobile focus/pause callbacks, before Unity stops delivering Update frames.</summary>
        public void SetApplicationActive(bool active)
        {
            applicationActive = active;
            if (connected) ApplyEffectiveInputMuted();
        }

        private void ApplyEffectiveOutputMuted()
        {
            bool muted = IsEffectiveOutputMuted;
            int targetVolume = muted ? VoiceOutputRules.MinOutputGainDb : VoiceOutputRules.VivoxOutputVolume(CurrentMasterVolume);
            ApplyOutputState(muted, targetVolume);
        }

        private void ApplyOutputState(bool muted, int volumeDb)
        {
            bool muteChanged = !outputMuteKnown || currentOutputMuted != muted;
            bool volumeChanged = !outputVolumeKnown || currentOutputVolume != volumeDb;
            if (!muteChanged && !volumeChanged)
            {
                return;
            }

            object service = vivox ?? ResolveVivoxService();
            if (service != null)
            {
                try
                {
                    if (muteChanged)
                    {
                        NetCloudReflection.Invoke(service, muted ? "MuteOutputDevice" : "UnmuteOutputDevice");
                        currentOutputMuted = muted || NetCloudReflection.GetBoolMember(service, "IsOutputDeviceMuted");
                        outputMuteKnown = true;
                    }
                    if (volumeChanged)
                    {
                        NetCloudReflection.Invoke(service, "SetOutputDeviceVolume", volumeDb);
                        currentOutputVolume = volumeDb;
                        outputVolumeKnown = true;
                    }
                }
                catch (Exception ex)
                {
                    currentOutputMuted = muted;
                    outputMuteKnown = false;
                    outputVolumeKnown = false;
                    ReportRuntimeVoiceFailure("speaker control", ex);
                    return;
                }
            }
            else
            {
                currentOutputMuted = muted;
                currentOutputVolume = volumeDb;
                outputMuteKnown = true;
                outputVolumeKnown = true;
            }
        }

        private void RefreshParticipantSummary()
        {
            object service = vivox ?? ResolveVivoxService();
            if (service == null)
            {
                hasActiveSpeaker = false;
                participantCount = 0;
                participantSummary = "Voice roster unavailable.";
                return;
            }

            object participants;
            try
            {
                object activeChannels = NetCloudReflection.GetMember(service, "ActiveChannels");
                // The roster shows the channel you currently hear people on; ghost-muted group voices stay hidden.
                participants = TryGetDictionaryValue(activeChannels, SummaryChannelName);
                ApplyParticipantMutePreferences(TryGetDictionaryValue(activeChannels, activeChannelName), groupOutputMuted);
                if (proximityJoined) ApplyParticipantMutePreferences(TryGetDictionaryValue(activeChannels, ProximityChannelName), false);
            }
            catch (Exception ex)
            {
                hasActiveSpeaker = false;
                participantCount = 0;
                participantSummary = "Voice roster unavailable.";
                ReportRuntimeVoiceFailure("participant refresh", ex);
                return;
            }
            if (participants == null)
            {
                hasActiveSpeaker = false;
                participantCount = 0;
                participantSummary = "Waiting for voice roster...";
                return;
            }

            int total = 0;
            speakingNames.Clear();
            int speaking = 0;
            string firstSpeaker = null;
            foreach (object participant in NetCloudReflection.Enumerate(participants))
            {
                total++;
                bool isSpeaking = NetCloudReflection.GetBoolMember(participant, "SpeechDetected");
                if (!isSpeaking)
                {
                    continue;
                }

                speaking++;
                string speakerName = NetCloudReflection.GetStringMember(participant, "DisplayName");
                if (!string.IsNullOrEmpty(speakerName)) speakingNames.Add(speakerName);
                if (firstSpeaker == null)
                {
                    firstSpeaker = NetCloudReflection.GetStringMember(participant, "DisplayName")
                        ?? NetCloudReflection.GetStringMember(participant, "PlayerId");
                }
            }

            hasActiveSpeaker = speaking > 0;
            participantCount = total;
            if (speaking > 0)
            {
                participantSummary = (firstSpeaker ?? "player") + " speaking"
                    + (speaking > 1 ? " +" + (speaking - 1) : "");
            }
            else
            {
                participantSummary = total + " in voice";
            }
        }

        private void ApplyParticipantMutePreferences()
        {
            object service = vivox ?? ResolveVivoxService();
            if (service == null)
            {
                return;
            }

            object activeChannels = NetCloudReflection.GetMember(service, "ActiveChannels");
            ApplyParticipantMutePreferences(TryGetDictionaryValue(activeChannels, activeChannelName), groupOutputMuted && ProximityAvailable);
            if (proximityJoined) ApplyParticipantMutePreferences(TryGetDictionaryValue(activeChannels, ProximityChannelName), false);
        }

        // forceMuted: living players cannot hear the group channel (ghosts, spectators) during a round.
        private void ApplyParticipantMutePreferences(object participants, bool forceMuted)
        {
            if (participants == null)
            {
                return;
            }

            foreach (object participant in NetCloudReflection.Enumerate(participants))
            {
                if (participant == null || NetCloudReflection.GetBoolMember(participant, "IsSelf"))
                {
                    continue;
                }

                string displayName = NetCloudReflection.GetStringMember(participant, "DisplayName");
                string playerId = NetCloudReflection.GetStringMember(participant, "PlayerId");
                bool muted = forceMuted || IsEffectiveOutputMuted || NetMuteList.IsMuted(displayName) || NetMuteList.IsMuted(playerId);
                NetCloudReflection.Invoke(participant, muted ? "MutePlayerLocally" : "UnmutePlayerLocally");
                if (!muted)
                {
                    ApplyLocalVolume(participant, VoicePlayerLevels.VivoxVolume(NetVoiceLevelList.Get(displayName)));
                }
            }
        }

        // The SDK sends a request on every SetLocalVolume call, so only send changes. Participant objects are
        // replaced when someone rejoins, and a fresh one starts at volume 0.
        private void ApplyLocalVolume(object participant, int volume)
        {
            int applied = appliedVolumes.TryGetValue(participant, out int known) ? known : 0;
            if (applied == volume)
            {
                return;
            }

            if (appliedVolumes.Count > 256)
            {
                appliedVolumes.Clear();
            }

            NetCloudReflection.Invoke(participant, "SetLocalVolume", volume);
            appliedVolumes[participant] = volume;
        }

        private static object TryGetDictionaryValue(object dictionary, string key)
        {
            if (dictionary == null || string.IsNullOrWhiteSpace(key))
            {
                return null;
            }

            try
            {
                Type type = dictionary.GetType();
                MethodInfo contains = type.GetMethod("ContainsKey");
                if (contains != null && contains.Invoke(dictionary, new object[] { key }) is bool found && !found)
                {
                    return null;
                }

                PropertyInfo item = type.GetProperty("Item");
                return item != null ? item.GetValue(dictionary, new object[] { key }) : null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static object ResolveEnum(Type enumType, params string[] names)
        {
            for (int i = 0; i < names.Length; i++)
            {
                try
                {
                    return Enum.Parse(enumType, names[i]);
                }
                catch (Exception)
                {
                    // Try the next documented name.
                }
            }

            Array values = Enum.GetValues(enumType);
            return values.Length > 0 ? values.GetValue(0) : null;
        }

        private static bool IsPushToTalkHeld()
        {
            // A controller has no button to hold: its mic is a switch, off until the player turns it on (it used to be
            // always open). Touch screens tap the on-screen TALK button on and off; a keyboard holds N.
            var keyboard = Keyboard.current;
            return VoiceInputRules.PushToTalkHeld(ProjectHollywood.Player.GameControls.UsingController, PadMicOpen,
                ProjectHollywood.Player.TouchControls.TalkHeld, keyboard != null && keyboard.nKey.isPressed);
        }

        private static void SetVoicePref(string key, bool enabled)
        {
            PlayerPrefs.SetInt(key, enabled ? 1 : 0);
            PlayerPrefs.Save();
        }

        private void Forget(Task task, string context)
        {
            if (task == null)
            {
                return;
            }

            _ = ObserveTaskAsync(task, context);
        }

        private async Task ObserveTaskAsync(Task task, string context)
        {
            try
            {
                await task;
            }
            catch (Exception ex)
            {
                string message = CleanError(ex);
                lastStatus = "Voice unavailable: " + message;
                manager?.Toast(lastStatus);
                Debug.LogWarning("[Voice] " + context + " failed: " + message);
            }
        }

        private void ReportRuntimeVoiceFailure(string context, Exception ex)
        {
            string message = CleanError(ex);
            lastStatus = "Voice degraded: " + message;
            float now = Time.realtimeSinceStartup;
            nextDeviceControlRetryAt = now + 5f;
            if (now >= nextRuntimeWarningAt)
            {
                nextRuntimeWarningAt = now + 10f;
                Debug.LogWarning("[Voice] Vivox " + context + " failed: " + message);
            }
        }

        private static string CleanError(Exception ex)
        {
            if (ex == null)
            {
                return "unknown error";
            }

            Exception inner = ex is TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex;
            string message = inner.Message;
            return string.IsNullOrWhiteSpace(message) ? inner.GetType().Name : message;
        }
    }
}
