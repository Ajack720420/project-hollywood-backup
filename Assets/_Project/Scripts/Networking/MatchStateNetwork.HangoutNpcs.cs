using System.Collections.Generic;
using ProjectHollywood.Gameplay;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Networking
{
    /// <summary>
    /// The party crowd at a hangout can be shot (HangoutNpcRules): the host puts a person down, everyone sees the same fall, and
    /// after a while they get back up where they lay. The match's NPCs never take damage; this is for the hangout only.
    /// </summary>
    public partial class MatchStateNetwork
    {
        /// <summary>Who is down (HangoutNpcs.Ordered index as a bit).</summary>
        public NetworkVariable<HangoutNpcMask> HangoutNpcsDown = new NetworkVariable<HangoutNpcMask>(default,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        private readonly Dictionary<int, float> _npcGetUpAt = new Dictionary<int, float>();
        private readonly List<int> _npcGetUp = new List<int>(8);

        /// <summary>Server: a hit dropped NPC <paramref name="index"/>. Hangout knocks them down temporarily; regular play kills them for the match.</summary>
        public bool DropHangoutNpcServer(int index, Vector3 shooter, Vector3 at)
        {
            bool hangout = HangoutLive;
            bool playing = IsSpawned && Phase.Value == MatchPhase.Playing;
            if (!IsServer || (!hangout && !playing) || !HangoutNpcRules.Valid(index)) return false;
            var mask = HangoutNpcsDown.Value;
            if (mask.Get(index)) return false;
            HangoutNpcsDown.Value = mask.With(index, true);
            if (hangout) _npcGetUpAt[index] = Time.time + HangoutNpcRules.DownSeconds;
            else _npcGetUpAt.Remove(index);
            HangoutNpcFellRpc(index, shooter, at);
            return true;
        }

        // Every frame of a live hangout: anyone who has been down long enough gets back up.
        private void TickHangoutNpcsServer()
        {
            if (_npcGetUpAt.Count == 0) return;
            _npcGetUp.Clear();
            foreach (var pair in _npcGetUpAt) if (Time.time >= pair.Value) _npcGetUp.Add(pair.Key);
            if (_npcGetUp.Count == 0) return;
            var mask = HangoutNpcsDown.Value;
            foreach (int index in _npcGetUp) { mask = mask.With(index, false); _npcGetUpAt.Remove(index); }
            HangoutNpcsDown.Value = mask;
        }

        private void ResetHangoutNpcsServer()
        {
            _npcGetUpAt.Clear();
            if (IsServer) HangoutNpcsDown.Value = default;
        }

        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        private void HangoutNpcFellRpc(int index, Vector3 shooter, Vector3 at)
        {
            HangoutNpcs.Fell(index, shooter);
            Vector3 away = at - shooter; away.y = 0f;
            CombatImpactEffects.Play(ImpactEffectKind.Elimination, at, away.sqrMagnitude > .01f ? away.normalized : Vector3.forward);
            if (BloodDecals.Enabled)
                ProjectHollywood.Audio.AudioManager.Instance?.Play3D(ProjectHollywood.Audio.SoundCue.GoreImpact, at, 16f, .9f);
        }
    }
}
