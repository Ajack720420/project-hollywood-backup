using System.Collections.Generic;
using ProjectHollywood.Audio;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Player
{
    /// <summary>
    /// A guest at a HANGOUT (HangoutRules): the attack is a slap (a smack with a bat or spatula in hand) that throws a
    /// friend across the room as a ragdoll and does no damage; the pause menu warps you to a friend or back to a spawn.
    /// </summary>
    public partial class NetworkPlayerCharacter
    {
        private static bool HangoutOn => MatchStateNetwork.HangoutLive;
        /// <summary>A guest's personal, server-replicated choice to take a break from pranks.</summary>
        public NetworkVariable<bool> HangoutChill = new NetworkVariable<bool>(false,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public bool IsHangoutChilling => HangoutOn && HangoutChill.Value;
        public bool CanMeetUpInHangout => HangoutOn && IsSpawned && IsAlive.Value && !IsHidden.Value &&
            !IsRecoveryProxy.Value && Role.Value == PlayerRole.Survivor && !IsKnockedDown && !IsSwimming;
        private ulong _hangoutWarpLast = ulong.MaxValue;
        private float _nextHangoutTeleportAt;
        private static readonly List<NetworkPlayerCharacter> s_HangoutFriends = new List<NetworkPlayerCharacter>(8);

        // Server, from PerformPrimaryAttackServer: true when the swing was the hangout's (taken or refused), so the match's
        // own melee rules never run there.
        private bool TryHangoutSwingServer()
        {
            if (!HangoutOn || Role.Value != PlayerRole.Survivor) return false;
            if (!CanActServer || IsHidden.Value || ActionBusy || _vaultTimer > 0 || _meleeCooldownTimer > 0 || MechanicsBlocksCombat) return true;
            bool armed = HasMeleeWeapon && EquippedSurvivorWeapon.Value == SurvivorWeapon.Bat;
            float duration = CombatTimeline.BatDuration;
            _meleeCooldownTimer = Mathf.Max(duration, HangoutRules.SlapCooldown);
            var aimed = PickHangoutTargetServer();
            BeginCharacterActionServer(CharacterAction.Bat, duration, CombatTimeline.BatContact, () => HangoutContactServer(armed),
                aimed != null ? aimed.NetworkObjectId : 0);
            PlaySoundClientRpc(SoundCue.MeleeSwing, transform.position);
            return true;
        }

        // Anyone standing in the open can be slapped: no sides at a hangout.
        private bool CanSlap(NetworkPlayerCharacter target) =>
            target != null && target != this && target.IsSpawned && target.IsAlive.Value && !target.IsHidden.Value &&
            !target.IsRecoveryProxy.Value && target.Role.Value == PlayerRole.Survivor && !target.IsKnockedDown &&
            HangoutRules.PranksAllowed(HangoutChill.Value, target.HangoutChill.Value);

        private NetworkPlayerCharacter PickHangoutTargetServer()
        {
            NetworkPlayerCharacter best = null; float bestScore = float.MaxValue;
            float yaw = transform.eulerAngles.y;
            Vector3 eye = transform.position + Vector3.up * .9f;
            foreach (var other in MechanicsActors)
            {
                if (!CanSlap(other) || !MeleeAssistRules.Score(transform.position, yaw, other.transform.position, MeleeAssistRules.BatMagnetRange, out float score) || score >= bestScore) continue;
                if (!GameplayPhysics.HasLineOfSight(eye, other.transform.position + Vector3.up * .9f, transform, other.transform)) continue;
                best = other; bestScore = score;
            }
            return best;
        }

        // The swing lands on the first friend in its sweep and throws them (BodyRagdoll on every screen). No damage, no stun.
        private void HangoutContactServer(bool armed)
        {
            var cfg = GameConfig.Instance;
            float range = armed && cfg != null ? cfg.baseballBatRange : HangoutRules.SlapRange;
            Vector3 sweep = SwingDirection();
            ulong aimed = ActionState.Value.target;
            s_SwingCandidates.Clear(); s_SwingCandidates.AddRange(MechanicsActors);
            foreach (var target in s_SwingCandidates)
            {
                if (!CanSlap(target) || !MeleeAssistRules.InSweep(transform.position, sweep, target.transform.position, range, target.NetworkObjectId == aimed) ||
                    !CanReachWithBlade(target)) continue;
                Vector3 away = target.transform.position - transform.position; away.y = 0;
                away = away.sqrMagnitude > .01f ? away.normalized : sweep;
                target.LaunchServer(away, armed ? HangoutRules.BatSpeed : HangoutRules.SlapSpeed, armed ? HangoutRules.BatUp : HangoutRules.SlapUp,
                    armed ? HangoutRules.BatNotice : HangoutRules.SlapNotice);
                PlaySoundClientRpc(armed ? SoundCue.BatStunHit : SoundCue.MeleeHit, target.transform.position);
                PlayImpactEffectClientRpc(armed ? ImpactEffectKind.BatStun : ImpactEffectKind.SpatulaSmack, ImpactPoint(target, away), away, target.NetworkObjectId);
                MatchStateNetwork.Instance?.HangoutSlapLandedServer(this, target);   // TAG: IT's slap passes it on
                return;
            }
            TryHitNpcMeleeServer(sweep, range, !armed);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestHangoutWarpRpc() => WarpToFriendServer();

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestHangoutWarpToRpc(ulong friendId) => WarpToFriendServer(friendId);

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void SetHangoutChillRpc(bool chilling) => SetHangoutChillServer(chilling);

        public bool SetHangoutChillServer(bool chilling)
        {
            if (!IsServer || !IsSpawned || !HangoutOn || IsRecoveryProxy.Value || Role.Value != PlayerRole.Survivor) return false;
            if (HangoutChill.Value == chilling) return true;
            HangoutChill.Value = chilling;
            _gunStack = 0; _gunWindowStart = -100;
            MechanicsNoticeServer(chilling ? "CHILL MODE ON · PRANKS OFF" : "CHILL MODE OFF · PRANKS ON");
            return true;
        }

        /// <summary>PARTY GAMES > START A GAME OF TAG, from any guest.</summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestHangoutTagRpc()
        {
            if (!IsServer || !IsSpawned || !HangoutOn || IsRecoveryProxy.Value) return;
            MatchStateNetwork.Instance?.StartHangoutTagServer(this);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestHangoutRespawnRpc()
        {
            if (!IsServer || !IsSpawned || !HangoutOn || IsRecoveryProxy.Value || Time.unscaledTime < _nextHangoutTeleportAt) return;
            _nextHangoutTeleportAt = Time.unscaledTime + HangoutRules.TeleportCooldown;
            MatchStateNetwork.Instance?.RespawnInHangoutServer(this);
        }

        /// <summary>
        /// Server: meet the selected friend, or cycle in join order when no ID was given. Requires clear ground they can
        /// see on the same floor. Returns who they were warped to, or null without moving the caller.
        /// </summary>
        public NetworkPlayerCharacter WarpToFriendServer(ulong friendId = ulong.MaxValue)
        {
            if (!IsServer || !CanMeetUpInHangout || !CanActServer || Time.unscaledTime < _nextHangoutTeleportAt) return null;
            _nextHangoutTeleportAt = Time.unscaledTime + HangoutRules.TeleportCooldown;
            s_HangoutFriends.Clear();
            foreach (var other in MechanicsActors)
                if (other != null && other != this && other.CanMeetUpInHangout) s_HangoutFriends.Add(other);
            if (s_HangoutFriends.Count == 0) { MechanicsNoticeServer("NOBODY ELSE IS HERE YET"); return null; }
            s_HangoutFriends.Sort((a, b) => a.SessionClientId.CompareTo(b.SessionClientId));
            var ids = new ulong[s_HangoutFriends.Count];
            for (int i = 0; i < ids.Length; i++) ids[i] = s_HangoutFriends[i].SessionClientId;
            int pick = friendId == ulong.MaxValue ? HangoutRules.NextFriend(ids, SessionClientId, _hangoutWarpLast) : System.Array.IndexOf(ids, friendId);
            if (pick < 0) { MechanicsNoticeServer("THAT FRIEND ISN'T READY TO MEET UP"); return null; }
            var friend = s_HangoutFriends[pick];
            if (!TryFindHangoutWarpSpot(friend, out Vector3 spot))
            {
                MechanicsNoticeServer("NO CLEAR SPACE BY " + friend.PlayerNameNet.Value.ToString().ToUpperInvariant());
                return null;
            }
            _hangoutWarpLast = friend.SessionClientId;
            InterruptMechanicsServer(MechanicsInterrupt.Reset);
            Vector3 at = friend.transform.position;
            Vector3 face = at - spot; face.y = 0;
            TeleportServer(spot, face.sqrMagnitude > .01f ? Quaternion.LookRotation(face).eulerAngles.y : friend.transform.eulerAngles.y);
            MechanicsNoticeServer("PULLED UP ON " + friend.PlayerNameNet.Value.ToString().ToUpperInvariant());
            return friend;
        }

        /// <summary>Never fall back to the friend's occupied capsule, a ledge, or the floor below them.</summary>
        public bool TryFindHangoutWarpSpot(NetworkPlayerCharacter friend, out Vector3 spot)
        {
            spot = default;
            if (friend == null || friend == this || !friend.CanMeetUpInHangout) return false;
            Vector3 at = friend.transform.position;
            for (int attempt = 0; attempt < HangoutRules.WarpAttempts; attempt++)
                if (TryHangoutLanding(HangoutRules.WarpSpot(at, friend.transform.eulerAngles.y, attempt), friend, out spot)) return true;
            return false;
        }

        // A landing beside someone: supporting ground (not a person or a car) within a step of the spot, standing room,
        // and a clear view from them, so a warp never lands on a ledge, through a wall or on the floor below.
        private bool TryHangoutLanding(Vector3 candidate, NetworkPlayerCharacter beside, out Vector3 spot)
        {
            spot = default;
            float height = _cc != null ? _cc.height : 1.8f, radius = _cc != null ? _cc.radius : .35f;
            float tolerance = HangoutRules.WarpFloorTolerance;
            if (!Physics.Raycast(candidate + Vector3.up * tolerance, Vector3.down, out var floor, tolerance * 2f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || floor.normal.y < HangoutRules.WarpMinGroundNormal ||
                floor.collider.GetComponentInParent<NetworkPlayerCharacter>() != null ||
                floor.collider.GetComponentInParent<HangoutVehicle>() != null) return false;
            candidate = floor.point + Vector3.up * .04f;
            if (!GameplayPhysics.CanOccupy(candidate, height, radius, transform) ||
                !GameplayPhysics.HasLineOfSight(beside.transform.position + Vector3.up, candidate + Vector3.up, beside.transform, transform)) return false;
            spot = candidate;
            return true;
        }

        /// <summary>
        /// Server (the host's GATHER EVERYONE HERE): land in the first free ring spot around the host, facing them. Spots
        /// already handed out (<paramref name="taken"/>) are skipped, so guests never land on each other. False leaves
        /// the guest where they were.
        /// </summary>
        public bool GatherToServer(NetworkPlayerCharacter host, List<Vector3> taken)
        {
            if (!IsServer || host == null || host == this || !CanMeetUpInHangout || !CanActServer) return false;
            Vector3 at = host.transform.position;
            for (int slot = 0; slot < HangoutRules.GatherSlots; slot++)
            {
                if (!TryHangoutLanding(HangoutRules.GatherSpot(at, host.transform.eulerAngles.y, slot), host, out Vector3 spot)) continue;
                bool crowded = false;
                foreach (var other in taken)
                    if ((other - spot).sqrMagnitude < HangoutRules.GatherSpacing * HangoutRules.GatherSpacing) { crowded = true; break; }
                if (crowded) continue;
                taken.Add(spot);
                InterruptMechanicsServer(MechanicsInterrupt.Reset);
                Vector3 face = at - spot; face.y = 0;
                TeleportServer(spot, face.sqrMagnitude > .01f ? Quaternion.LookRotation(face).eulerAngles.y : transform.eulerAngles.y);
                _nextHangoutTeleportAt = Time.unscaledTime + HangoutRules.TeleportCooldown;
                MechanicsNoticeServer("THE HOST CALLED YOU OVER");
                return true;
            }
            return false;
        }
    }
}
