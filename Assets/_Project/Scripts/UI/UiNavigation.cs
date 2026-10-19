using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    public static class UiNavigation
    {
        public static void ConfigureModule(EventSystem system)
        {
            var module = system.GetComponent<InputSystemUIInputModule>();
            if (module == null) module = system.gameObject.AddComponent<InputSystemUIInputModule>();
            if (module.actionsAsset == null) module.AssignDefaultActions();
            module.moveRepeatDelay = .35f;
            module.moveRepeatRate = .12f;
            module.deselectOnBackgroundClick = false;
        }

        public static void Wire(Transform root, string preferred = null, bool focus = true)
        {
            var items = root.GetComponentsInChildren<Selectable>().Where(s => s.IsActive() && s.IsInteractable()).ToArray();
            for (int i = 0; i < items.Length; i++)
            {
                var nav = new Navigation { mode = Navigation.Mode.Explicit,
                    selectOnUp = items[(i + items.Length - 1) % items.Length], selectOnDown = items[(i + 1) % items.Length] };
                // A setting consumes left/right itself; ordinary buttons may use either axis.
                if (!(items[i] is OptionStepper)) { nav.selectOnLeft = nav.selectOnUp; nav.selectOnRight = nav.selectOnDown; }
                items[i].navigation = nav;
            }
            if (!focus || EventSystem.current == null || items.Length == 0) return;
            var first = items.FirstOrDefault(s => s.name == preferred) ?? items[0];
            EventSystem.current.SetSelectedGameObject(first.gameObject);
        }

        public static void RestoreFocus(Transform root, string preferred = null)
        {
            var current = EventSystem.current?.currentSelectedGameObject;
            if (current != null && current.activeInHierarchy && current.transform.IsChildOf(root)
                && current.TryGetComponent<Selectable>(out var item) && item.IsInteractable()) return;
            Wire(root, preferred);
        }
    }
}
