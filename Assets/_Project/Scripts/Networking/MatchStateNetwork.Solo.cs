using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Player;
using ProjectHollywood.Progression;
using UnityEngine;

namespace ProjectHollywood.Networking
{
    /// <summary>
    /// Solo (offline) match flow: the house fills with the chosen number of bots and the match starts at once, a bot
    /// plays P. Diddy when the player is a guest, and the finished match is scored against the player's personal best.
    /// </summary>
    public partial class MatchStateNetwork
    {
        private const float SoloCountdownSeconds = 5f;
        private float _matchStartedAt, _localGuestDownAt = -1;

        private void TickSoloLobbyServer()
        {
            int bots = 0;
            foreach (var player in Players) if (player.isBot) bots++;
            for (; bots < SoloMatch.Guests; bots++) if (SpawnBotSurvivorServer() == null) break;
            if (Players.Count >= 2 && AllHumansReady) StartCountdownNowServer();
        }

        // Out of the party as a guest: the rest of the match plays at fast-forward instead of minutes of spectating.
        private void TickSoloServer()
        {
            var local = NetworkPlayerCharacter.LocalPlayer;
            SoloMatch.SetFastForward(Phase.Value == MatchPhase.Playing && local != null && local.IsSpawned &&
                local.Role.Value == PlayerRole.Survivor && !local.IsAlive.Value);
        }

        /// <summary>Hard/Nightmare hunter bot hunches: the player is warned when the hunch is about them.</summary>
        public void WarnOfHunchServer(NetworkPlayerCharacter target)
        {
            if (!IsServer || !SoloMatch.Active || target == null || target.IsBot.Value || Phase.Value != MatchPhase.Playing) return;
            Announce(AnnouncementKind.Info, target.IsHidden.Value
                ? "YOU FEEL WATCHED. DIDDY HAS A HUNCH ABOUT YOUR HIDING SPOT."
                : "YOU FEEL WATCHED. DIDDY HAS A HUNCH WHERE YOU ARE.");
            ProjectHollywood.Audio.AudioManager.Instance?.Play2D(ProjectHollywood.Audio.SoundCue.Heartbeat, .9f);
        }

        /// <summary>Pause menu RESTART MATCH: throw this match away (unscored) and start a fresh one with the same setup.</summary>
        public void RestartSoloServer()
        {
            if (!IsServer || !SoloMatch.Active || Phase.Value == MatchPhase.WaitingForPlayers) return;
            SoloMatch.ClearResult();
            if (Phase.Value != MatchPhase.Results) { WinReason.Value = MatchWinReason.HostEndedMatch; Phase.Value = MatchPhase.Results; }
            TriggerRematchServer();
        }

        // Placeholder until AssignSurvivorLooksServer names the bot after the character it plays.
        private string NextBotName() => SoloRules.GuestBotName(_spawnedBots.Count);

        /// <summary>The player when they hunt this match (Random re-rolls every match), else a bot.</summary>
        private static NetworkPlayerCharacter PickSoloHunter(NetworkPlayerCharacter[] characters)
        {
            bool humanHunts = SoloRules.HumanHunts(SoloMatch.Role, Random.value);
            foreach (var character in characters) if (character.IsBot.Value != humanHunts) return character;
            return null;
        }

        // A bot cast as Diddy wears his name; bots on the guest list go by their character (AssignSurvivorLooksServer).
        private void NameHunterBotServer(NetworkPlayerCharacter hunter)
        {
            if (hunter != null && hunter.IsBot.Value) RenamePlayerServer(hunter, SoloRules.HunterBotName);
        }

        private void StartMatchClockServer()
        {
            _matchStartedAt = Time.time; _localGuestDownAt = -1;
            SoloMatch.ClearResult();
        }

        private void NoteEliminationForSoloServer(NetworkPlayerCharacter eliminated)
        {
            if (SoloMatch.Active && eliminated != null && !eliminated.IsBot.Value && _localGuestDownAt < 0) _localGuestDownAt = Time.time;
        }

        private static float TotalMatchSeconds
        {
            get
            {
                var cfg = GameConfig.Instance;
                return cfg != null ? cfg.round1DurationSeconds + cfg.round2DurationSeconds + cfg.round3DurationSeconds : 540f;
            }
        }

        private void RecordSoloResultServer(NetworkPlayerCharacter character, MatchResultSummary summary)
        {
            if (!SoloMatch.Active || !character.IsOwner) return;
            float elapsed = Time.time - _matchStartedAt;
            float survived = summary.role == PlayerRole.Survivor && _localGuestDownAt >= 0 ? _localGuestDownAt - _matchStartedAt : elapsed;
            SoloMatch.RecordResult(summary, elapsed, survived, TotalMatchSeconds);
        }
    }
}
