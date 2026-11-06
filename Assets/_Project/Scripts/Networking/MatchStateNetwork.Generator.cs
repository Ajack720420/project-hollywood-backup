using UnityEngine;

namespace ProjectHollywood.Networking
{
    // Hooks the camp generator (Interaction.GeneratorInteractable, GeneratorRules) uses on the match: a noise AI Diddy hears like
    // a ringing burner, and an announcement everyone gets.
    public partial class MatchStateNetwork
    {
        /// <summary>Server: something loud at <paramref name="at"/> (a generator's cord being pulled): AI Diddy goes to look.</summary>
        public void HeardNoiseServer(Vector3 at, float range)
        {
            if (!IsServer) return;
            RingHeard?.Invoke(at, range);
        }

        /// <summary>Server: a party-event style announcement to everyone.</summary>
        public void AnnounceEventServer(string text)
        {
            if (!IsServer || string.IsNullOrEmpty(text)) return;
            Announce(AnnouncementKind.Event, text);
        }
    }
}
