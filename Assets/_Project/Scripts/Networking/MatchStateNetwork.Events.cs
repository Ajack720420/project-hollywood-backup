using System;
using System.Collections.Generic;
using ProjectHollywood.Audio;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Player;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Networking
{
    // Party events (PartyEventRules): the host draws one every couple of minutes of play, runs its clock and its beats
    // (the paparazzi's flashes, the security sweep's passes); every peer presents it from PartyEventNow/PartyEventLeft.
    public partial class MatchStateNetwork
    {
        public NetworkVariable<PartyEvent> PartyEventNow = new NetworkVariable<PartyEvent>(PartyEvent.None,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public NetworkVariable<float> PartyEventLeft = new NetworkVariable<float>(0f,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        /// <summary>Every peer: a paparazzi flash went off on Diddy, here.</summary>
        public static event Action<Vector3> PaparazziFlashed;
        /// <summary>Every peer: the security sweep's latest pass saw guests at these spots.</summary>
        public static event Action<Vector3[]> SweepSeen;
        /// <summary>Host only (bots): the same pass.</summary>
        public static event Action<Vector3[]> SweepSeenServer;

        private readonly List<PartyEvent> _eventBag = new List<PartyEvent>();
        private readonly List<Vector3> _swept = new List<Vector3>();
        private PartyEvent _lastEvent;
        private System.Random _eventRng;
        private float _nextEventIn = float.MaxValue;
        // Pacing (PartyEventRules.Read/Pace): how long nobody has been in Diddy's sight, and since the last event ended.
        private float _quietFor, _sinceEventEnded;

        /// <summary>Host: seconds since any loyal guest was last in Diddy's sight (tests and the benchmark).</summary>
        public float QuietForServer => _quietFor;

        public bool PartyEventOn(PartyEvent e) => IsSpawned && Phase.Value == MatchPhase.Playing && PartyEventNow.Value == e;

        /// <summary>AI Diddy's sight and hearing multipliers from the event that's on (1 when none is).</summary>
        public static float SightFactor => Instance != null && Instance.PartyEventOn(PartyEvent.Blackout) ? PartyEventRules.BlackoutSightFactor : 1f;
        public static float HearingFactor => (Instance != null && Instance.PartyEventOn(PartyEvent.BassDrop) ? PartyEventRules.BassDropHearingFactor : 1f) *
            MatchVarietyRules.HearingFactor(KitNow);

        // A burner ringing under the bass carries half as far.
        private float RingRange(float range) => range * HearingFactor;

        private void BeginPartyEventsServer()
        {
            _eventRng = new System.Random(Environment.TickCount);
            _eventBag.Clear();
            _lastEvent = PartyEvent.None;
            _nextEventIn = PartyEventRules.FirstDelay(_eventRng);
            _quietFor = 0f; _sinceEventEnded = 0f;
            EndPartyEventServer();
        }

        // The room as the party reads it: is a loyal guest down, carried or on a table, is one in Diddy's sight (any chase
        // heat), and is a chase properly on?
        private PartyEventRules.Mood ReadRoomServer(float dt)
        {
            bool trouble = false, seen = false, chase = false;
            foreach (var c in NetworkPlayerCharacter.MechanicsActors)
            {
                if (c == null || !c.IsSpawned || c.Role.Value != PlayerRole.Survivor || !c.IsAlive.Value || c.HasEscaped.Value || !c.IsLoyalGuest) continue;
                if (c.IsDealt) { trouble = true; continue; }
                float heat = c.ChaseHeatServer;
                if (heat > 0f) seen = true;
                if (heat >= ChaseRules.StartHeat) chase = true;
            }
            _quietFor = seen || trouble ? 0f : _quietFor + dt;
            return PartyEventRules.Read(_quietFor, trouble, chase);
        }

        private void TickPartyEventsServer(float dt)
        {
            if (!ReceiptMode.Value) return;
            var mood = ReadRoomServer(dt);
            var now = PartyEventNow.Value;
            if (now != PartyEvent.None)
            {
                float before = PartyEventLeft.Value, left = Mathf.Max(0f, before - dt), duration = PartyEventRules.Duration(now);
                PartyEventLeft.Value = left;
                if (now == PartyEvent.Paparazzi && PartyEventRules.Beat(before, left, duration, PartyEventRules.FlashEverySeconds)) FlashDiddyServer();
                if (now == PartyEvent.SecuritySweep && PartyEventRules.Beat(before, left, duration, PartyEventRules.SweepEverySeconds)) SweepServer();
                // The raid is the finale: whatever was on stops for it.
                if (left <= 0f || Raid.Value != RaidStage.None) EndPartyEventServer();
                return;
            }
            if (Raid.Value != RaidStage.None) return;
            _sinceEventEnded += dt;
            // Cristal Lake's power cut is an event of its own: nothing else starts while the camp is dark, and the next one
            // waits a while after the lights come back (a blackout on top of a cut was the same darkness twice).
            if (GeneratorRules.PowerOut) { _nextEventIn = Mathf.Max(_nextEventIn, PartyEventRules.AfterPowerCutSeconds); return; }
            _nextEventIn = PartyEventRules.Pace(_nextEventIn - dt, _quietFor, _sinceEventEnded, PartyEventRules.SweepLeft(_eventBag, _lastEvent));
            if (_nextEventIn <= 0f) StartPartyEventServer(PartyEventRules.Draw(_eventBag, _lastEvent, _eventRng ??= new System.Random(), mood));
        }

        /// <summary>Server: start a party event now (the schedule calls this; tests and tools may too).</summary>
        public void StartPartyEventServer(PartyEvent e)
        {
            if (!IsServer || e == PartyEvent.None) return;
            _eventRng ??= new System.Random(Environment.TickCount);
            _lastEvent = e;
            PartyEventNow.Value = e;
            PartyEventLeft.Value = PartyEventRules.Duration(e);
            _nextEventIn = PartyEventRules.NextDelay(_eventRng);
            _sinceEventEnded = 0f;
            Announce(AnnouncementKind.Event, PartyEventRules.Announcement(e));
            SessionController.Instance?.WriteTelemetry($"PARTY_EVENT {e}");
        }

        private void EndPartyEventServer()
        {
            if (!IsServer) return;
            if (PartyEventNow.Value != PartyEvent.None) PartyEventNow.Value = PartyEvent.None;
            if (PartyEventLeft.Value != 0f) PartyEventLeft.Value = 0f;
        }

        // The press only shoots what they can see: an invisible (or hidden) Diddy gets no flash.
        private void FlashDiddyServer()
        {
            foreach (var c in NetworkPlayerCharacter.MechanicsActors)
                if (c != null && c.IsSpawned && c.Role.Value == PlayerRole.Hunter && c.IsAlive.Value && !c.IsHidden.Value && !c.IsCloaked.Value)
                    PaparazziFlashRpc(c.transform.position);
        }

        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        private void PaparazziFlashRpc(Vector3 at)
        {
            AudioManager.Instance?.Play3D(SoundCue.CameraFlash, at + Vector3.up * 1.6f, 40f, .9f);
            PaparazziFlashed?.Invoke(at);
        }

        // One pass of the cameras: every free, loyal guest who isn't tucked away in a hiding spot.
        private void SweepServer()
        {
            _swept.Clear();
            foreach (var c in NetworkPlayerCharacter.MechanicsActors)
                if (c != null && c.IsFreeGuest && !c.IsHidden.Value) _swept.Add(c.transform.position);
            var seen = _swept.ToArray();
            SweepSeenServer?.Invoke(seen);
            SweepRpc(seen);
        }

        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        private void SweepRpc(Vector3[] seen) => SweepSeen?.Invoke(seen);
    }
}
