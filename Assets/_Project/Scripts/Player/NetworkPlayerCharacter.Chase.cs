using System.Collections.Generic;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Player
{
    // Chases (ChaseRules). The host owns the heat: a survivor heats up while any hunter has them in view and cools once
    // they break sight; a hunter's heat follows the hottest survivor (so both sides lose the chase together). Peers present it (UI/ChasePresentation).
    public partial class NetworkPlayerCharacter
    {
        public NetworkVariable<byte> ChaseHeat = new NetworkVariable<byte>(0,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        private static readonly List<NetworkPlayerCharacter> s_ChaseActors = new List<NetworkPlayerCharacter>(8);
        private float _chaseHeat, _chaseSightAt, _chaseSeenDistance = float.MaxValue, _chaseSeenRange = ChaseRules.ViewRange;
        private bool _chaseSeen;

        public float ChaseHeatServer => _chaseHeat;

        private void RegisterChaseActor() { if (!s_ChaseActors.Contains(this)) s_ChaseActors.Add(this); }
        private void UnregisterChaseActor() => s_ChaseActors.Remove(this);

        private void TickChaseServer(float dt)
        {
            var match = MatchStateNetwork.Instance;
            bool playing = match != null && match.IsSpawned && match.Phase.Value == MatchPhase.Playing;
            if (!playing || !IsAlive.Value || IsRecoveryProxy.Value || IsDealt) { SetChaseHeatServer(0f); NoteChaseVoiceServer(false); return; }

            if (Role.Value == PlayerRole.Survivor)
            {
                if (Time.time >= _chaseSightAt) { _chaseSightAt = Time.time + .15f; SenseHuntersServer(); }
                SetChaseHeatServer(ChaseRules.Step(_chaseHeat, _chaseSeen, _chaseSeenDistance, dt, _chaseSeenRange));
                NoteChaseVoiceServer(true);
            }
            else if (Role.Value == PlayerRole.Hunter)
            {
                float hottest = 0f;
                for (int i = 0; i < s_ChaseActors.Count; i++)
                {
                    var other = s_ChaseActors[i];
                    if (other != null && other.Role.Value == PlayerRole.Survivor) hottest = Mathf.Max(hottest, other._chaseHeat);
                }
                SetChaseHeatServer(hottest);
            }
            else SetChaseHeatServer(0f);
        }

        private void SenseHuntersServer()
        {
            _chaseSeen = false; _chaseSeenDistance = float.MaxValue; _chaseSeenBy = null;
            if (IsHidden.Value) return;
            bool lit = IsFlashlightOn.Value;
            _chaseSeenRange = lit ? ChaseRules.LitViewRange : ChaseRules.ViewRange;
            Vector3 chest = transform.position + Vector3.up * (IsCrouching.Value ? .8f : 1.1f);
            for (int i = 0; i < s_ChaseActors.Count; i++)
            {
                var hunter = s_ChaseActors[i];
                if (hunter == null || !hunter.IsSpawned || hunter.Role.Value != PlayerRole.Hunter || !hunter.IsAlive.Value ||
                    hunter.IsHidden.Value || hunter.IsStunned.Value || hunter.IsRecoveryProxy.Value) continue;
                // Invisible (the Blackout Shades): his gaze gives nothing away.
                if (hunter.IsCloaked.Value) continue;
                Vector3 eye = hunter.transform.position + Vector3.up * 1.6f;
                if (!ChaseRules.InView(eye, hunter.transform.forward, chest, lit)) continue;
                if (!GameplayPhysics.HasLineOfSight(eye, chest, hunter.transform, transform)) continue;
                _chaseSeen = true;
                float distance = Vector3.Distance(eye, chest);
                // The closest one looking is the one who calls them out (NetworkPlayerCharacter.VoiceLines).
                if (distance < _chaseSeenDistance) _chaseSeenBy = hunter;
                _chaseSeenDistance = Mathf.Min(_chaseSeenDistance, distance);
            }
        }

        private void SetChaseHeatServer(float heat)
        {
            _chaseHeat = heat;
            if (heat <= 0f) { _chaseSeen = false; }
            byte published = ChaseRules.Publish(heat);
            // Two-point steps keep the replicated value from changing every tick while it climbs or cools.
            if (published != ChaseHeat.Value && (published == 0 || published == 100 || Mathf.Abs(published - ChaseHeat.Value) >= 2))
                ChaseHeat.Value = published;
        }

        /// <summary>Server: the axe hit nobody; a survivor it just missed gets a close-call scare and the chase spikes.</summary>
        private void ReportAxeNearMissServer(float reach)
        {
            NetworkPlayerCharacter closest = null; float best = float.MaxValue;
            for (int i = 0; i < s_ChaseActors.Count; i++)
            {
                var survivor = s_ChaseActors[i];
                if (survivor == null || !survivor.IsSpawned || survivor.Role.Value != PlayerRole.Survivor || !survivor.IsAlive.Value || survivor.IsDealt ||
                    survivor.IsHidden.Value || !ChaseRules.NearMiss(transform.position, transform.forward, survivor.transform.position, reach)) continue;
                float d = (survivor.transform.position - transform.position).sqrMagnitude;
                if (d >= best || !GameplayPhysics.HasLineOfSight(transform.position + Vector3.up * 1.2f,
                        survivor.transform.position + Vector3.up * 1.1f, transform, survivor.transform)) continue;
                best = d; closest = survivor;
            }
            if (closest == null) return;
            closest._chaseSeen = true; closest._chaseSeenDistance = Mathf.Sqrt(best); closest._chaseSeenBy = this;
            closest.SetChaseHeatServer(Mathf.Max(closest._chaseHeat, ChaseRules.NearMissHeat));
            MatchStateNetwork.Instance?.NoteCloseCallServer(closest);
            closest.PresentCombatFeedbackRpc(CombatFeedbackKind.NearMiss, transform.position, 0);
        }
    }
}
