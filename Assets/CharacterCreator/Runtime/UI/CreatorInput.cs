using UnityEngine;
#if SLOP_UGUI
using UnityEngine.EventSystems;
#endif
#if ENABLE_INPUT_SYSTEM && SLOP_INPUT_SYSTEM
using UnityEngine.InputSystem.UI;
#endif

namespace SlopCreator.CharacterCreator
{
    public static class CreatorInput
    {
        /// <summary>One EventSystem for UI navigation (mouse, touch, and the handheld's gamepad / d-pad on the
        /// sidebar). The project runs the Input System only, so it gets the Input System UI module.</summary>
        public static GameObject EnsureEventSystem()
        {
#if SLOP_UGUI
            var existing = Object.FindAnyObjectByType<EventSystem>(FindObjectsInactive.Include);
            if (existing != null) return existing.gameObject;
            var go = new GameObject("EventSystem");
            go.AddComponent<EventSystem>();
#if ENABLE_INPUT_SYSTEM && SLOP_INPUT_SYSTEM
            go.AddComponent<InputSystemUIInputModule>();
#else
            go.AddComponent<StandaloneInputModule>();
#endif
            return go;
#else
            return null;
#endif
        }
    }
}
