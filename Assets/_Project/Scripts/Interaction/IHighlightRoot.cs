using UnityEngine;

namespace ProjectHollywood.Interaction
{
    /// <summary>An interactable whose meshes live somewhere else (a window's trigger, say): InteractionHighlight outlines these.</summary>
    public interface IHighlightRoot
    {
        Transform HighlightRoot { get; }
    }
}
