using System.Collections.Generic;
using ProjectHollywood.Player;
using UnityEngine;

namespace ProjectHollywood.Networking
{
    // The match's sense of time and its stories: a call-out when a round starts, a one-minute and a thirty-second
    // warning in the final round (the raid keeps its own last call), the clock ticking down the last ten seconds, and the
    // numbers behind the fun awards on the results screen (who ran furthest, who had the most close calls, who spent
    // longest in a closet).
    public partial class MatchStateNetwork
    {
        private const float SampleSeconds = .5f, TeleportMeters = 6f;
        private int _warned = int.MaxValue, _lastTick = int.MaxValue;
        private float _sampleAt;
        private readonly Dictionary<NetworkPlayerCharacter, Vector3> _lastSampled = new Dictionary<NetworkPlayerCharacter, Vector3>();

        private void BeginDramaServer()
        {
            _warned = _lastTick = int.MaxValue;
            _sampleAt = 0f;
            _lastSampled.Clear();
        }

        private void AnnounceRoundServer(RoundStage round)
        {
            if (round == RoundStage.Round2)
                Announce(AnnouncementKind.Clock, ReceiptMode.Value ? "ROUND 2 OF 3. HALFTIME IS COMING, AND SO IS DIDDY'S PINK." : "ROUND 2 OF 3. KEEP YOUR HEAD DOWN.");
            else if (round == RoundStage.Round3)
                Announce(AnnouncementKind.Clock, ReceiptMode.Value && Raid.Value == RaidStage.None
                    ? "FINAL ROUND! LEAK THE RECEIPTS OR THE PARTY NEVER ENDS."
                    : "FINAL ROUND! HOLD ON!");
        }

        private void TickClockServer()
        {
            if (CurrentRound.Value != RoundStage.Round3) { _warned = _lastTick = int.MaxValue; return; }
            int left = Mathf.CeilToInt(PhaseTimer.Value);
            if (Raid.Value == RaidStage.None)
            {
                if (left <= 60 && left > 30 && _warned > 60)
                {
                    _warned = 60;
                    Announce(AnnouncementKind.Clock, ReceiptMode.Value ? "ONE MINUTE LEFT! LEAK THEM NOW OR NOBODY GOES HOME." : "ONE MINUTE LEFT!");
                }
                else if (left <= 30 && left > 10 && _warned > 30)
                {
                    _warned = 30;
                    Announce(AnnouncementKind.Clock, "THIRTY SECONDS!");
                }
            }
            if (left >= 1 && left <= 10 && left < _lastTick) { _lastTick = left; PlayCountdownBeepClientRpc(); }
        }

        // Every half second: how far everyone has moved (a jump bigger than a sprint is a teleport, not running) and
        // whether they're tucked away in a hiding spot.
        private void SampleMatchStatsServer()
        {
            if (Time.time < _sampleAt) return;
            _sampleAt = Time.time + SampleSeconds;
            foreach (var c in NetworkPlayerCharacter.MechanicsActors)
            {
                if (c == null || !c.IsSpawned || !c.IsAlive.Value || c.Role.Value == PlayerRole.Spectator || c.IsRecoveryProxy.Value) continue;
                var stats = Stats(c);
                Vector3 p = c.transform.position;
                if (_lastSampled.TryGetValue(c, out var before))
                {
                    float moved = HorizontalDistance(p, before);
                    if (moved < TeleportMeters) stats.meters += moved;
                }
                _lastSampled[c] = p;
                if (c.IsHidden.Value) stats.hiddenSeconds += SampleSeconds;
            }
        }

        /// <summary>Server: Diddy's axe just missed this guest by a hair (ChaseRules.NearMiss).</summary>
        public void NoteCloseCallServer(NetworkPlayerCharacter guest)
        {
            if (IsServer && guest != null) Stats(guest).closeCalls++;
        }

        // The fun awards for the results screen's highlights (empty when nobody earned one).
        private string AwardsHighlights()
        {
            MatchStats runner = null, dodger = null, hider = null;
            foreach (var stats in _stats.Values)
            {
                if (stats.meters >= 100f && (runner == null || stats.meters > runner.meters)) runner = stats;
                if (stats.closeCalls > 0 && (dodger == null || stats.closeCalls > dodger.closeCalls)) dodger = stats;
                if (stats.hiddenSeconds >= 15f && (hider == null || stats.hiddenSeconds > hider.hiddenSeconds)) hider = stats;
            }
            var text = new System.Text.StringBuilder();
            if (runner != null) text.Append($"MARATHON: {runner.name} ({runner.meters / 1000f:0.0} km)   ");
            if (dodger != null) text.Append($"CLOSE CALLS: {dodger.name} ({dodger.closeCalls} near miss{(dodger.closeCalls == 1 ? "" : "es")})   ");
            if (hider != null) text.Append($"CLOSET KING: {hider.name} ({hider.hiddenSeconds:0}s hidden)   ");
            return text.ToString();
        }
    }
}
