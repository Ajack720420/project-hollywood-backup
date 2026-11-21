using System.Collections.Generic;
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

        /// <param name="byLayout">
        /// Navigate by where the buttons are on screen (UiNavigationRules): the menu pages, whose buttons sit in grids.
        /// Off keeps the flat order (next/previous in the order made), which the front list and the lobby HUD still use.
        /// A page of settings rows stays flat either way: a row takes Left/Right to change its value, so Up/Down have to
        /// reach every row, column after column.
        /// </param>
        public static void Wire(Transform root, string preferred = null, bool focus = true, bool byLayout = false)
        {
            var items = root.GetComponentsInChildren<Selectable>().Where(s => s.IsActive() && s.IsInteractable()).ToArray();
            if (!byLayout || items.Length < 2 || items.Any(s => s is OptionStepper) || !WireByLayout(root, items)) WireInOrder(items);
            if (!focus || EventSystem.current == null || items.Length == 0) return;
            var first = items.FirstOrDefault(s => s.name == preferred) ?? items[0];
            EventSystem.current.SetSelectedGameObject(first.gameObject);
        }

        private static void WireInOrder(Selectable[] items)
        {
            for (int i = 0; i < items.Length; i++)
            {
                var nav = new Navigation { mode = Navigation.Mode.Explicit,
                    selectOnUp = items[(i + items.Length - 1) % items.Length], selectOnDown = items[(i + 1) % items.Length] };
                // A setting consumes left/right itself; ordinary buttons may use either axis.
                if (!(items[i] is OptionStepper)) { nav.selectOnLeft = nav.selectOnUp; nav.selectOnRight = nav.selectOnDown; }
                items[i].navigation = nav;
            }
        }

        private static readonly Vector3[] Corners = new Vector3[4];
        private static readonly List<NavRect> Boxes = new List<NavRect>(32);

        private static bool WireByLayout(Transform root, Selectable[] items)
        {
            // A menu built this frame may not have been laid out yet: lay it out once before giving up on its geometry.
            if (!ReadBoxes(root, items))
            {
                Canvas.ForceUpdateCanvases();
                if (!ReadBoxes(root, items)) return false;
            }
            for (int i = 0; i < items.Length; i++)
            {
                items[i].navigation = new Navigation
                {
                    mode = Navigation.Mode.Explicit,
                    selectOnUp = Toward(items, i, NavDirection.Up), selectOnDown = Toward(items, i, NavDirection.Down),
                    selectOnLeft = Toward(items, i, NavDirection.Left), selectOnRight = Toward(items, i, NavDirection.Right),
                };
            }
            return true;
        }

        private static Selectable Toward(Selectable[] items, int from, NavDirection direction)
        {
            int index = UiNavigationRules.Neighbor(Boxes, from, direction);
            return index == UiNavigationRules.None ? null : items[index];
        }

        // Every item's box in the root's own plane, so a canvas drawn through a camera (or turned) reads the same.
        private static bool ReadBoxes(Transform root, Selectable[] items)
        {
            Boxes.Clear();
            foreach (var item in items)
            {
                if (!(item.transform is RectTransform rect)) return false;
                rect.GetWorldCorners(Corners);
                float xMin = float.PositiveInfinity, yMin = float.PositiveInfinity, xMax = float.NegativeInfinity, yMax = float.NegativeInfinity;
                for (int c = 0; c < 4; c++)
                {
                    Vector3 local = root.InverseTransformPoint(Corners[c]);
                    xMin = Mathf.Min(xMin, local.x); xMax = Mathf.Max(xMax, local.x);
                    yMin = Mathf.Min(yMin, local.y); yMax = Mathf.Max(yMax, local.y);
                }
                Boxes.Add(new NavRect(xMin, yMin, xMax, yMax));
            }
            return UiNavigationRules.HasLayout(Boxes);
        }

        public static void RestoreFocus(Transform root, string preferred = null, bool byLayout = false)
        {
            var current = EventSystem.current?.currentSelectedGameObject;
            if (current != null && current.activeInHierarchy && current.transform.IsChildOf(root)
                && current.TryGetComponent<Selectable>(out var item) && item.IsInteractable()) return;
            Wire(root, preferred, byLayout: byLayout);
        }
    }
}
