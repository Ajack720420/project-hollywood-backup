using System;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// The pause menu's GAMEPLAY page: camera distance and shoulder, blood, the minimap, the highlight on what you can
    /// use. Saved in PlayerPrefs on this device, read every frame by presentation code only (nothing here reaches the
    /// host or changes a rule). Interface size lives in UiScale, Screen effects / Camera shake keep their own keys.
    /// </summary>
    public static class GameplayPreferences
    {
        public const string CameraDistanceKey = "ProjectHollywood.CameraDistance", ShoulderKey = "ProjectHollywood.CameraShoulder",
            MinimapKey = "ProjectHollywood.Minimap", HighlightKey = "ProjectHollywood.InteractHighlight";

        private static int _distance = -1, _leftShoulder = -1, _minimap = -1, _highlight = -1;

        /// <summary>Raised whenever one of these changes, so open HUDs can follow at once.</summary>
        public static event Action Changed;

        /// <summary>0 Close (the default over-the-shoulder rig), 1 Standard, 2 Far: CameraRigRules.DistanceNames.</summary>
        public static int CameraDistance
        {
            get => _distance >= 0 ? _distance : _distance = CameraRigRules.ClampDistance(PlayerPrefs.GetInt(CameraDistanceKey, 0));
            set => Write(ref _distance, CameraRigRules.ClampDistance(value), CameraDistanceKey);
        }

        /// <summary>The camera rests over the left shoulder instead of the right (it still crosses over at a wall).</summary>
        public static bool LeftShoulder
        {
            get => Read(ref _leftShoulder, ShoulderKey, 0);
            set => Write(ref _leftShoulder, value ? 1 : 0, ShoulderKey);
        }

        /// <summary>+1 right shoulder, -1 left: CameraRigRules.Shoulder's preferred side.</summary>
        public static float PreferredShoulder => LeftShoulder ? -1f : 1f;

        public static bool Minimap
        {
            get => Read(ref _minimap, MinimapKey, 1);
            set => Write(ref _minimap, value ? 1 : 0, MinimapKey);
        }

        /// <summary>The soft glow on the door, closet or item your interact button would use (InteractionHighlight).</summary>
        public static bool InteractHighlight
        {
            get => Read(ref _highlight, HighlightKey, 1);
            set => Write(ref _highlight, value ? 1 : 0, HighlightKey);
        }

        /// <summary>Blood and gore (BloodDecals.Enabled reads the key itself, so tests that set PlayerPrefs still work).</summary>
        public static bool Gore
        {
            get => PlayerPrefs.GetInt(BloodRules.GorePreference, 1) != 0;
            set
            {
                if (value == Gore) return;
                PlayerPrefs.SetInt(BloodRules.GorePreference, value ? 1 : 0);
                PlayerPrefs.Save();
                // Switched off mid-match: what's already painted goes too, so the world matches the setting.
                if (!value) BloodDecals.Clear();
                Changed?.Invoke();
            }
        }

        /// <summary>Forget the cached values (tests that write PlayerPrefs directly, or delete them).</summary>
        public static void Reload() { _distance = _leftShoulder = _minimap = _highlight = -1; Changed?.Invoke(); }

        private static bool Read(ref int cache, string key, int fallback)
        {
            if (cache < 0) cache = PlayerPrefs.GetInt(key, fallback) != 0 ? 1 : 0;
            return cache != 0;
        }

        private static void Write(ref int cache, int value, string key)
        {
            if (cache == value && PlayerPrefs.HasKey(key)) return;
            cache = value;
            PlayerPrefs.SetInt(key, value);
            PlayerPrefs.Save();
            Changed?.Invoke();
        }
    }
}
