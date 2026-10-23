using UnityEngine;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine.Android;
#endif

namespace ProjectHollywood.Networking
{
    /// <summary>
    /// The microphone permission for voice chat. Only Android asks: the system prompt appears once per run, before the
    /// player goes online (the JOIN GAME and QUICK PLAY pages, see MainMenuUI.ShowPage in MainMenuPresentation) or, failing that, when voice
    /// first starts. The prompt pauses the game, and a phone host's lobby can't wait long. A player who declines still
    /// hears everyone; their mic stays muted (NetVivoxVoiceService.ApplyInputMuted). Desktop never asks.
    /// </summary>
    public static class VoiceMicrophone
    {
        private static bool _asked, _asking;
        private static float _askedAt;
        // A prompt that never answers (Android dropped it) mustn't hold voice and the pause menu back for the whole run.
        private const float AskTimeoutSeconds = 30f;
#if UNITY_ANDROID && !UNITY_EDITOR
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
        /// May voice capture the mic? Always on desktop. On Android, once the player allowed it; checked at most once a second
        /// (push-to-talk asks every frame), so turning it on in Android settings takes effect a moment after coming back.
        /// </summary>
        public static bool CanTalk
        {
            get
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                float now = Time.unscaledTime;
                if (now - _checkedAt >= 1f)
                {
                    _checkedAt = now;
                    _canTalk = Permission.HasUserAuthorizedPermission(Permission.Microphone);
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
#endif
        }

        /// <summary>The voice status line's wording when the mic isn't allowed.</summary>
        public const string ListeningOnly = "Listening only: allow the microphone for this game in Android settings to talk.";

        private static void Answered()
        {
            _asking = false;
            _asked = true;
#if UNITY_ANDROID && !UNITY_EDITOR
            _checkedAt = float.NegativeInfinity;
#endif
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetForPlayMode()
        {
            _asked = _asking = false;
            _askedAt = 0f;
#if UNITY_ANDROID && !UNITY_EDITOR
            _canTalk = false;
            _checkedAt = float.NegativeInfinity;
#endif
        }
    }
}
