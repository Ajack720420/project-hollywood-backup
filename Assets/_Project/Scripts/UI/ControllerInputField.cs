using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    public sealed class ControllerInputField : InputField
    {
        /// <summary>
        /// A field with its own full on-screen keyboard (the HANGOUT TV address box). On a phone or tablet a tap opens it, and a pad's
        /// A button does too, because the phone's own keyboard doesn't reliably come up over the game. A PC mouse still types normally.
        /// </summary>
        public System.Action<InputField> Opener;
        private bool UseOpener => Opener != null && IsActive() && IsInteractable();

        public override void OnPointerClick(PointerEventData eventData)
        {
            if (UseOpener && (Application.isMobilePlatform || GameControls.UsingController)) { DeactivateInputField(); Opener(this); return; }
            base.OnPointerClick(eventData);
        }

        public override void OnSubmit(BaseEventData eventData)
        {
            if (UseOpener && (Application.isMobilePlatform || GameControls.UsingController))
            {
                DeactivateInputField();
                Opener(this);
                eventData.Use();
            }
            else if (GameControls.UsingController && IsActive() && IsInteractable())
            {
                DeactivateInputField();
                PlayerMenuUI.Instance?.OpenKeyboard(this);
                eventData.Use();
            }
            else base.OnSubmit(eventData);
        }
    }
}
