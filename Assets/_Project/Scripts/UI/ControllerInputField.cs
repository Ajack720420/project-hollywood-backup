using ProjectHollywood.Player;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    public sealed class ControllerInputField : InputField
    {
        public override void OnSubmit(BaseEventData eventData)
        {
            if (GameControls.UsingController && IsActive() && IsInteractable())
            {
                DeactivateInputField();
                PlayerMenuUI.Instance?.OpenKeyboard(this);
                eventData.Use();
            }
            else base.OnSubmit(eventData);
        }
    }
}
