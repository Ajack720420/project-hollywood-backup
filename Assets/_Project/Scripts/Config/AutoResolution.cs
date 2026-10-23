using UnityEngine;

namespace ProjectHollywood.Config
{
    /// <summary>
    /// Phones and tablets, with Visual Settings › Auto resolution on (the default): during a match the world's resolution
    /// follows how the phone keeps up (AutoResolutionRules), and Android's thermal status caps it while the phone runs hot.
    /// The HUD and menus stay sharp. Leaving the match puts the scale back. Desktop never changes.
    /// </summary>
    public static class AutoResolution
    {
        private const float ThermalPollSeconds = 5f;
        private static AutoResolutionState _state;
        private static FrameWindow _window;
        private static bool _running;
        private static float _nextThermalAt;
        private static int _thermal = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { _running = false; _window = default; _thermal = -1; }

        /// <summary>
        /// Every frame (PlayerMenuUI). <paramref name="inMatch"/>: a match (or its lobby) is loaded with a local player;
        /// <paramref name="sampling"/>: it's on screen, with no menu open and the app in front.
        /// </summary>
        public static void Tick(bool inMatch, bool sampling)
        {
            if (RuntimePlayerSettings.DesktopDisplay) return;
            float now = Time.unscaledTime;
            if (!inMatch || !RuntimePlayerSettings.Data.autoResolution)
            {
                if (_running) { _running = false; RuntimePlayerSettings.SetAutoScale(1f); }
                return;
            }
            if (!_running) { _running = true; _state = AutoResolutionRules.Start(now); _window = default; _nextThermalAt = now; }
            if (now >= _nextThermalAt) { _nextThermalAt = now + ThermalPollSeconds; _thermal = ThermalStatus(); }
            // A menu, the app in the background or a loading hitch says nothing about how the match runs.
            if (!sampling) { _window = default; return; }
            if (!AutoResolutionRules.AddFrame(ref _window, Time.unscaledDeltaTime, out float averageMs)) return;
            float target = AutoResolutionRules.TargetMs(Application.targetFrameRate, Screen.currentResolution.refreshRateRatio.value);
            float floor = AutoResolutionRules.Floor(RuntimePlayerSettings.RenderHeightBeforeAuto);
            if (AutoResolutionRules.Step(ref _state, now, averageMs, target, floor, AutoResolutionRules.ThermalCap(_thermal)))
                RuntimePlayerSettings.SetAutoScale(_state.scale);
        }

        private static int ThermalStatus()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            return ProjectHollywood.Platform.AndroidPlatformServices.ThermalStatus();
#else
            return -1;
#endif
        }
    }
}
