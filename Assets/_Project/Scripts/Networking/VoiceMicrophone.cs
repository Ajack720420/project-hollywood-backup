using UnityEngine;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine.Android;
#endif

namespace ProjectHollywood.Networking
{
    /// <summary>
    /// The microphone permission for voice chat. Android and iOS ask: the system prompt appears once per run, before the
    /// player goes online (the JOIN GAME and QUICK PLAY pages, see MainMenuUI.ShowPage in MainMenuPresentation) or, failing that, when voice
    /// first starts. The prompt pauses the game, and a phone host's lobby can't wait long. A player who declines still
    /// hears everyone; their mic stays muted (NetVivoxVoiceService.ApplyInputMuted). Desktop never asks.
    /// iOS shows its prompt only the first time the game ever asks (the text is the Microphone Usage Description in
    /// Player Settings, NSMicrophoneUsageDescription); after a "Don't Allow" the request answers at once, and only the
    /// Settings app can turn the mic back on, which ListeningOnly says.
    /// </summary>
    public static class VoiceMicrophone
    {
        private static bool _asked, _asking;
        private static float _askedAt;
        // A prompt that never answers (Android dropped it) mustn't hold voice and the pause menu back for the whole run.
        private const float AskTimeoutSeconds = 30f;
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
        private static bool _canTalk;
        private static float _checkedAt = float.NegativeInfinity;
#endif

        /// <summary>The system prompt is up (the game lost focus for it; the pause menu must not open over it).</summary>
        public static bool Asking
        {
            get
            {
                // Real time: the game doesn't run frames while the prompt covers it.
                if (_asking && Time.realtimeSinceStartup - _askedAt > AskTimeoutSeconds) Answered();
                return _asking;
            }
        }

        /// <summary>
        /// May voice capture the mic? Always on desktop. On Android and iOS, once the player allowed it; checked at most once a
        /// second (push-to-talk asks every frame), so turning it on in the system settings takes effect a moment after coming back.
        /// </summary>
        public static bool CanTalk
        {
            get
            {
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
                float now = Time.unscaledTime;
                if (now - _checkedAt >= 1f)
                {
                    _checkedAt = now;
                    _canTalk = HasPermission();
                }
                return _canTalk;
#else
                return true;
#endif
            }
        }

        /// <summary>Shows the prompt if voice is on, the mic isn't allowed yet and this run hasn't asked. Safe to call anywhere.</summary>
        public static void AskIfNeeded(bool voiceEnabled)
        {
            if (!voiceEnabled || _asked || _asking || CanTalk) return;
#if UNITY_ANDROID && !UNITY_EDITOR
            _asking = true;
            _askedAt = Time.realtimeSinceStartup;
            var callbacks = new PermissionCallbacks();
            callbacks.PermissionGranted += _ => Answered();
            callbacks.PermissionDenied += _ => Answered();
            callbacks.PermissionRequestDismissed += _ => Answered();
            Permission.RequestUserPermission(Permission.Microphone, callbacks);
#elif UNITY_IOS && !UNITY_EDITOR
            _asking = true;
            _askedAt = Time.realtimeSinceStartup;
            try
            {
                // Completes when the player answers, or straight away when iOS already has an answer (no prompt then).
                var request = Application.RequestUserAuthorization(UserAuthorization.Microphone);
                if (request == null || request.isDone) Answered();
                else request.completed += _ => Answered();
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("[Voice] Microphone request failed, staying listen-only: " + ex.Message);
                Answered();
            }
#endif
        }

        /// <summary>The voice status line's wording when the mic isn't allowed (names this OS's settings).</summary>
        public static string ListeningOnly => ProjectHollywood.Platform.MobilePlatformRules.ListeningOnly(ProjectHollywood.Platform.MobilePlatformRules.Current);

#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
        private static bool HasPermission()
        {
#if UNITY_ANDROID
            return Permission.HasUserAuthorizedPermission(Permission.Microphone);
#else
            return Application.HasUserAuthorization(UserAuthorization.Microphone);
#endif
        }
#endif

        private static void Answered()
        {
            _asking = false;
            _asked = true;
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
            _checkedAt = float.NegativeInfinity;
#endif
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetForPlayMode()
        {
            _asked = _asking = false;
            _askedAt = 0f;
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
            _canTalk = false;
            _checkedAt = float.NegativeInfinity;
#endif
        }
    }
}
