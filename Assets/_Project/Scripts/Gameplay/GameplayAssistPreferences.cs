using System;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    // Saved per device. The owning player sends the pickup and door choices to the host for their own character only;
    // toggle sprint, the empty-weapon switch and the ready sounds are read on the owner's device.
    public static class GameplayAssistPreferences
    {
        public const string AutoPickupKey = "ProjectHollywood.AutoPickup", ProtectLoadKey = "ProjectHollywood.AutoPickup.ProtectLoad",
            AutoDoorsKey = "ProjectHollywood.AutoDoors", ToggleSprintKey = "ProjectHollywood.ToggleSprint",
            WeaponFallbackKey = "ProjectHollywood.WeaponFallback", ReadySoundsKey = "ProjectHollywood.AbilityReadySounds",
            ControllerSprintKey = "ProjectHollywood.Controller.ToggleSprint";
        private static int _pickup = -1, _load = -1, _doors = -1, _toggleSprint = -1, _controllerSprint = -1, _fallback = -1, _readySounds = -1;
        public static event Action Changed;

        public static bool AutoPickup { get => Read(ref _pickup, AutoPickupKey); set => Write(ref _pickup, AutoPickupKey, value); }
        public static bool ProtectLoad { get => Read(ref _load, ProtectLoadKey); set => Write(ref _load, ProtectLoadKey, value); }
        public static bool AutoDoors { get => Read(ref _doors, AutoDoorsKey); set => Write(ref _doors, AutoDoorsKey, value); }
        /// <summary>A press of sprint starts a sprint that keeps going until pressed again or you stop (SprintToggleRules). Off by default.</summary>
        public static bool ToggleSprint { get => Read(ref _toggleSprint, ToggleSprintKey, 0); set => Write(ref _toggleSprint, ToggleSprintKey, value); }
        /// <summary>Controllers sprint with one stick click by default, independently of the keyboard's hold/toggle choice.</summary>
        public static bool ToggleControllerSprint { get => Read(ref _controllerSprint, ControllerSprintKey); set => Write(ref _controllerSprint, ControllerSprintKey, value); }
        /// <summary>An empty weapon gives way to one that can be used (WeaponFallbackRules).</summary>
        public static bool WeaponFallback { get => Read(ref _fallback, WeaponFallbackKey); set => Write(ref _fallback, WeaponFallbackKey, value); }
        /// <summary>A chime when an ability comes back from a real wait, as its HUD cell flashes.</summary>
        public static bool ReadySounds { get => Read(ref _readySounds, ReadySoundsKey); set => Write(ref _readySounds, ReadySoundsKey, value); }

        public static void Reload() { _pickup = _load = _doors = _toggleSprint = _controllerSprint = _fallback = _readySounds = -1; Changed?.Invoke(); }
        private static bool Read(ref int cache, string key, int fallback = 1)
        {
            if (cache < 0) cache = PlayerPrefs.GetInt(key, fallback) != 0 ? 1 : 0;
            return cache != 0;
        }
        private static void Write(ref int cache, string key, bool value)
        {
            int next = value ? 1 : 0;
            if (cache == next && PlayerPrefs.HasKey(key)) return;
            cache = next; PlayerPrefs.SetInt(key, next); PlayerPrefs.Save(); Changed?.Invoke();
        }
    }
}
