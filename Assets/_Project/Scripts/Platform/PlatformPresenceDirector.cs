using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectHollywood.Platform
{
    /// <summary>
    /// Feeds IPlatformServices.SetRichPresence from read-only match state, checked once a second and sent only
    /// when the line changes. Attached next to SessionController so store adapters need no call sites of their own.
    /// </summary>
    public sealed class PlatformPresenceDirector : MonoBehaviour
    {
        private string _last;
        private IPlatformServices _sentTo;
        private float _next;

        public static void Attach(GameObject host)
        {
            if (!host.GetComponent<PlatformPresenceDirector>()) host.AddComponent<PlatformPresenceDirector>();
        }

        private void Update()
        {
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 1f;
            var match = MatchStateNetwork.Instance;
            bool inMatch = match != null && match.IsSpawned;
            string line = PlatformPresenceRules.Describe(inMatch,
                inMatch ? match.Phase.Value : MatchPhase.WaitingForPlayers,
                inMatch ? match.CurrentRound.Value : RoundStage.None,
                SceneManager.GetActiveScene().name,
                inMatch ? match.Players.Count : 0,
                GameConfig.Instance != null ? GameConfig.Instance.maxPlayers : 5,
                inMatch && match.IsHangout);
            var platform = PlatformServices.Current;
            if (line == _last && platform == _sentTo) return; // a store installed later still gets the current line
            _last = line; _sentTo = platform;
            platform.SetRichPresence(line);
        }
    }

    public static class PlatformPresenceRules
    {
        public static string Describe(bool inMatch, MatchPhase phase, RoundStage round, string scene, int players, int capacity, bool hangout = false)
        {
            if (!inMatch) return "In the main menu";
            string map = MapName(scene);
            if (hangout) return $"Hanging out · {map} ({players}/{capacity})";
            switch (phase)
            {
                case MatchPhase.WaitingForPlayers:
                case MatchPhase.Countdown:
                    return $"In a lobby · {map} ({players}/{capacity})";
                case MatchPhase.Results:
                    return $"Match results · {map}";
                default:
                    return round == RoundStage.None ? $"In a match · {map}" : $"In a match · {map} · Round {(int)round} of 3";
            }
        }

        public static string MapName(string scene) => scene switch
        {
            "Mansion" or "PrototypeMansion" => "Mansion",
            "NetworkTest" => "Test Arena",
            _ => MapLandmarks.For(scene)?.displayName ?? "Freak Off: The Game"
        };
    }
}
