using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>A light the camp's power cut leaves on: an oil lantern, a fire, the yacht on its own generator, a car's
    /// battery. The blackout (PartyEventPresenter.RunsOnMains) skips anything under one of these.</summary>
    public sealed class OffGridLight : MonoBehaviour { }
}
