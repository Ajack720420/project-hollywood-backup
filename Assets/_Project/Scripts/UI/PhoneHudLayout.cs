using ProjectHollywood.Player;
using UnityEngine;

namespace ProjectHollywood.UI
{
    /// <summary>Phone-only progressive disclosure. Tablet and desktop layouts keep their existing presentation.</summary>
    public static class PhoneHudLayout
    {
        private static int _width, _height;
        private static bool _phone;
        public static bool ActionsExpanded { get; set; }

        public static bool Compact
        {
            get
            {
                if (!TouchControls.Enabled) return false;
                if (_width == Screen.width && _height == Screen.height) return _phone;
                _width = Screen.width; _height = Screen.height;
                float shortestDp = 0f;
#if UNITY_ANDROID && !UNITY_EDITOR
                try
                {
                    using var unity = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                    using var activity = unity.GetStatic<AndroidJavaObject>("currentActivity");
                    using var resources = activity.Call<AndroidJavaObject>("getResources");
                    using var configuration = resources.Call<AndroidJavaObject>("getConfiguration");
                    shortestDp = configuration.Get<int>("smallestScreenWidthDp");
                }
                catch (AndroidJavaException) { /* Simulator / vendor fallback below. */ }
#endif
                return _phone = TouchControlRules.UsePhoneHud(shortestDp, _width, _height, Screen.dpi);
            }
        }
    }
}
