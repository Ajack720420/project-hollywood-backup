using System;
using UnityEngine;

namespace ProjectHollywood.Config
{
    [Serializable]
    public sealed class PlayerSettingsData
    {
        public int preset = 2;
        public float renderScale = 1f;
        public int shadows = 2;
        public int antiAliasing;
        public int textureLimit;
        public bool vSync;
        public int frameLimit = 60;
        public float fieldOfView = 60f;
        // Multiplies the level's night ambient light (1 = the art pass as authored; the default lifts it so the street reads).
        public float brightness = 2.5f;
        public float lookSensitivity = 180f;
        public float stickDeadzone = .15f;
        public bool invertLookY;

        public void Sanitize()
        {
            preset = Mathf.Clamp(preset, 0, 3);
            renderScale = FiniteClamp(renderScale, .7f, 1f, 1f);
            shadows = Mathf.Clamp(shadows, 0, 2);
            antiAliasing = Mathf.Clamp(antiAliasing, 0, 2);
            textureLimit = Mathf.Clamp(textureLimit, 0, 2);
            if (frameLimit != 30 && frameLimit != 60 && frameLimit != 90 && frameLimit != 120 && frameLimit != 144 && frameLimit != 0) frameLimit = 60;
            fieldOfView = FiniteClamp(fieldOfView, 50, 90, 60);
            brightness = FiniteClamp(brightness, .6f, 3.5f, 2.5f);
            lookSensitivity = FiniteClamp(lookSensitivity, 60, 300, 180);
            stickDeadzone = FiniteClamp(stickDeadzone, .05f, .35f, .15f);
        }

        private static float FiniteClamp(float value, float min, float max, float fallback)
            => float.IsNaN(value) || float.IsInfinity(value) ? fallback : Mathf.Clamp(value, min, max);

        public void SetPreset(int value)
        {
            preset = Mathf.Clamp(value, 0, 2);
            renderScale = preset == 0 ? .7f : preset == 1 ? .85f : 1f;
            shadows = preset;
            textureLimit = preset == 0 ? 1 : 0;
            antiAliasing = preset == 0 ? 0 : 1;
        }
    }
}
