using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectHollywood.Player
{
    /// <summary>
    /// Guns at a HANGOUT (HangoutGunRules): 1-4 (or Y / the TIME button) pick fists, pistol, SMG or shotgun; the attack button
    /// fires, the SMG while held. The host casts the bullet from the muzzle through the crosshair; a friend it finds flinches
    /// and stumbles and nobody takes damage. Enough bullets in a row, or one shotgun blast, throw them as a ragdoll.
    /// </summary>
    public partial class NetworkPlayerCharacter
    {
        /// <summary>What is in this guest's hands at a hangout (HangoutGun as a byte); everyone sees it.</summary>
        public NetworkVariable<byte> HangoutGunId = new NetworkVariable<byte>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public HangoutGun HangoutGunHeld => HangoutGunRules.FromId(HangoutGunId.Value);

        private double _nextShotAt = -100, _gunWindowStart = -100;
        private int _gunStack;
        private float _localNextShot;

        // ---------------------------------------------------------------- owner: choosing and firing
        // Called from GatherAndSendLocalInput in place of the match's weapon keys while a hangout is live.
        private void GatherHangoutGunInput()
        {
            var keys = YNArsenalControls.Read();
            int slot = keys.slot;
            var kb = Keyboard.current;
            if (kb != null && kb.digit4Key.wasPressedThisFrame) slot = 3;
            if (keys.quickTime || keys.cycleWeapon || TouchControls.Consume(TouchButton.Gun)) slot = (int)HangoutGunRules.Next(HangoutGunHeld);
            if (slot >= 0 && slot != HangoutGunId.Value) SelectHangoutGunRpc((byte)slot);
        }

        // The attack button at a hangout: a gun fires, empty hands slap, and in a car it's the horn.
        private void HangoutAttack(bool pressed, bool pointerOverUi)
        {
            var gun = HangoutGunHeld;
            if (gun == HangoutGun.Fists || Role.Value != PlayerRole.Survivor) { if (pressed) RequestPrimaryAttackServerRpc(); return; }
            var spec = HangoutGunRules.Of(gun);
            var mouse = Mouse.current; var kb = Keyboard.current; var pad = Gamepad.current;
            bool held = (mouse != null && mouse.leftButton.isPressed && _cursorLocked && !pointerOverUi && !_mechanicsSwallowsClick) ||
                (kb != null && kb.vKey.isPressed) || (pad != null && GameControls.TriggerHeld(pad, true)) || TouchControls.IsHeld(TouchButton.Attack);
            // A semi-automatic gun fires on each press; an automatic one for as long as the trigger is down.
            bool fire = spec.automatic ? held || pressed : pressed;
            if (!fire || Time.unscaledTime < _localNextShot) return;
            _localNextShot = Time.unscaledTime + spec.interval;
            FireHangoutGunRpc(GunAimPoint(spec.range), HangoutAiming);
        }

        // Where a shot goes: the crosshair's point, and on a touch screen (where a thumb dragging the camera can't be precise) a
        // friend within a few degrees of it in the clear, so the shot goes to them (HangoutTouchRules.AssistAim).
        private static readonly System.Collections.Generic.List<Vector3> s_AssistChests = new System.Collections.Generic.List<Vector3>(8);

        private Vector3 GunAimPoint(float range)
        {
            Vector3 aim = CrosshairAimPoint(range);
            // A thumb dragging the camera, or a pad's stick, can't be exact: a target near the crosshair gets the shot (a mouse: none).
            float assistDegrees = HangoutAimRules.AssistDegrees(TouchControls.Active, GameControls.UsingController, HangoutAiming);
            if (assistDegrees <= 0f) return aim;
            Vector3 eye = ArsenalMuzzleOrigin();
            var camera = Camera.main;
            Vector3 view = camera != null ? camera.transform.position : eye;
            s_AssistChests.Clear();
            foreach (var other in MechanicsActors)
            {
                if (!CanShootAt(other)) continue;
                Vector3 chest = other.transform.position + Vector3.up * 1.1f;
                if ((chest - eye).sqrMagnitude > range * range || !GameplayPhysics.HasLineOfSight(eye, chest, transform, other.transform)) continue;
                if (camera != null && !GameplayPhysics.HasLineOfSight(view, chest, transform, other.transform)) continue;
                s_AssistChests.Add(chest);
            }
            // The party crowd too (they have no colliders, so only the world can block the line).
            var crowd = HangoutNpcs.Ordered;
            for (int i = 0; i < crowd.Count; i++)
            {
                var npc = crowd[i];
                if (npc == null || npc.IsDown || npc.FarHidden || !npc.isActiveAndEnabled) continue;
                Vector3 chest = npc.transform.position + Vector3.up * 1.1f;
                if ((chest - eye).sqrMagnitude > range * range || !GameplayPhysics.HasLineOfSight(eye, chest, transform, npc.transform)) continue;
                if (camera != null && !GameplayPhysics.HasLineOfSight(view, chest, transform, npc.transform)) continue;
                s_AssistChests.Add(chest);
            }
            // Active zombies in open-world quarantine arenas also receive controller/touch aim assist.
            for (int i = 0; i < HangoutZombie.Active.Count; i++)
            {
                var z = HangoutZombie.Active[i];
                if (z == null || z.IsDead) continue;
                Vector3 chest = z.AimChestPoint;
                if ((chest - eye).sqrMagnitude > range * range || !GameplayPhysics.HasLineOfSight(eye, chest, transform, z.transform)) continue;
                if (camera != null && !GameplayPhysics.HasLineOfSight(view, chest, transform, z.transform)) continue;
                s_AssistChests.Add(chest);
            }
            // Score what the player sees. The shoulder camera's offset otherwise pushes a close friend outside the cone,
            // even when the crosshair is only a few degrees away. The muzzle check above keeps the gun's actual range.
            int pick = HangoutTouchRules.AssistAim(view, aim, s_AssistChests, assistDegrees, range + Vector3.Distance(view, eye));
            return pick >= 0 ? s_AssistChests[pick] : aim;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void SelectHangoutGunRpc(byte gun) => SelectHangoutGunServer(gun);

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void FireHangoutGunRpc(Vector3 aim, bool aiming) => PerformHangoutShotServer(aim, aiming);

        // ---------------------------------------------------------------- host
        public bool SelectHangoutGunServer(int gun)
        {
            if (!IsServer || !HangoutOn || !HangoutGunRules.Valid(gun) || !IsAlive.Value || Role.Value != PlayerRole.Survivor || IsRecoveryProxy.Value) return false;
            HangoutGunId.Value = (byte)gun;
            return true;
        }

        private bool CanShootAt(NetworkPlayerCharacter target) =>
            target != null && target != this && target.IsSpawned && target.IsAlive.Value && !target.IsHidden.Value && !target.IsRecoveryProxy.Value &&
            target.Role.Value == PlayerRole.Survivor && !target.IsRidingVehicle &&
            HangoutRules.PranksAllowed(HangoutChill.Value, target.HangoutChill.Value);

        /// <summary>Server: a shot from the guest's muzzle toward <paramref name="aim"/> (what their crosshair was on).</summary>
        public bool PerformHangoutShotServer(Vector3 aim, bool aiming = false)
        {
            if (!IsServer || !HangoutOn || !GameplayPhysics.IsFinite(aim)) return false;
            var gun = HangoutGunHeld;
            if (gun == HangoutGun.Fists || !CanActServer || Role.Value != PlayerRole.Survivor || IsHidden.Value || IsRidingVehicle || _vaultTimer > 0f || MechanicsBlocksCombat) return false;
            var spec = HangoutGunRules.Of(gun);
            double now = PresentationTime;
            if (!HangoutGunRules.CanFire(now, _nextShotAt)) return false;
            _nextShotAt = HangoutGunRules.NextShotAt(now, _nextShotAt, spec.interval);
            InterruptMechanicsForCombatServer(CharacterAction.Fire);
            if (DodgeRecovering) EndDodgeServer();

            Vector3 origin = ArsenalMuzzleOrigin();
            CombatAimRules.AimAngles(transform.eulerAngles.y, origin, aim, out float yawOffset, out float pitch);
            int hitPellets = 0; NetworkPlayerCharacter firstHit = null; float firstDistance = 0f;
            var targets = s_ShotTargets; var counts = s_ShotCounts;
            targets.Clear(); counts.Clear();
            for (int pellet = 0; pellet < spec.pellets; pellet++)
            {
                Vector2 spread = HangoutGunRules.SpreadOffset(spec.spreadDegrees * HangoutAimRules.SpreadScale(aiming, gun), Random.value, Random.value);
                float shotYaw = transform.eulerAngles.y + yawOffset + spread.x, shotPitch = pitch + spread.y;
                var hitCol = CastArsenalRayCollider(origin, shotYaw, shotPitch, spec.range, HangoutGunRules.BulletRadius, out var end);
                var victim = hitCol != null ? hitCol.GetComponentInParent<NetworkPlayerCharacter>() : null;
                bool hit = CanShootAt(victim);
                // The party crowd (no colliders): the nearest standing NPC in front of whatever the bullet would have hit goes down.
                Vector3 shotDirection = Quaternion.Euler(Mathf.Clamp(shotPitch, -25, 60), shotYaw, 0) * Vector3.forward;
                bool npcHit = TryDropNpcAlongRayServer(origin, shotDirection, HangoutGunRules.BulletRadius, ref end);
                if (npcHit) hit = false;   // the bullet stopped in them
                bool worldHit = false;
                if (!npcHit && !hit && hitCol != null)
                {
                    var rangeTarget = hitCol.GetComponentInParent<WorldShootingTarget>();
                    if (rangeTarget != null) { rangeTarget.HitServer(this, gun, end, shotDirection, hitCol); worldHit = true; }
                    else
                    {
                        var zombie = hitCol.GetComponentInParent<HangoutZombie>();
                        if (zombie != null && !zombie.IsDead) { zombie.TakeShotServer(this, gun, end, shotDirection, hitCol); worldHit = true; }
                    }
                }
                if (hit)
                {
                    hitPellets++;
                    int index = targets.IndexOf(victim);
                    if (index < 0) { targets.Add(victim); counts.Add(1); } else counts[index]++;
                    if (firstHit == null) { firstHit = victim; firstDistance = Vector3.Distance(origin, end); }
                }
                PresentHangoutShotRpc(origin, end, (byte)gun, hit || npcHit || worldHit, pellet == 0);
            }
            for (int i = 0; i < targets.Count; i++)
                targets[i].GunHitServer(this, gun, targets[i].transform.position - transform.position, counts[i], i == 0 ? firstDistance : spec.range * .5f);
            return true;
        }

        private static readonly System.Collections.Generic.List<NetworkPlayerCharacter> s_ShotTargets = new System.Collections.Generic.List<NetworkPlayerCharacter>(4);
        private static readonly System.Collections.Generic.List<int> s_ShotCounts = new System.Collections.Generic.List<int>(4);

        // A bullet found this guest: flinch, stumble, and when enough have landed (or it was a shotgun) go flying. No damage.
        private void GunHitServer(NetworkPlayerCharacter shooter, HangoutGun gun, Vector3 away, int bullets, float distance)
        {
            if (!IsServer || !IsAlive.Value || shooter == null || !HangoutRules.PranksAllowed(shooter.HangoutChill.Value, HangoutChill.Value)) return;
            double now = PresentationTime;
            _gunStack = HangoutGunRules.Stack(_gunStack, _gunWindowStart, now, bullets, out _gunWindowStart);
            away.y = 0f;
            if (away.sqrMagnitude < .01f) away = -transform.forward;
            away.Normalize();
            HitReactionAt.Value = now;   // the flinch clip (MotionDriver) and a stumble
            var spec = HangoutGunRules.Of(gun);
            if (HangoutGunRules.ShouldLaunch(gun, _gunStack))
            {
                _gunStack = 0;
                bool shotgun = spec.launches;
                LaunchServer(away, shotgun ? HangoutGunRules.ShotgunLaunchSpeed(distance) : HangoutGunRules.StackLaunchSpeed,
                    shotgun ? HangoutGunRules.ShotgunLaunchUp : HangoutGunRules.StackLaunchUp, shotgun ? HangoutGunRules.ShotgunNotice : HangoutGunRules.StackNotice);
            }
            else ShoveServer(away, spec.knock);
            PresentHangoutHitRpc(transform.position + Vector3.up * 1.1f, away);
        }

        // Every peer: the muzzle flash and tracer from the shooter's gun, and the crack once per trigger pull.
        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        private void PresentHangoutShotRpc(Vector3 origin, Vector3 end, byte gun, bool hit, bool sound)
        {
            var presenter = GetComponent<HangoutGunPresentation>();
            if (presenter != null) presenter.Fire(origin, end, HangoutGunRules.FromId(gun), hit, sound);
            else if (sound) GunSfx.Shot(HangoutGunRules.FromId(gun), origin);
        }

        // Where a bullet landed on a friend: a spray of flecks (no blood) and a quick shudder.
        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        private void PresentHangoutHitRpc(Vector3 position, Vector3 direction)
        {
            CombatImpactEffects.Play(ImpactEffectKind.SpatulaSmack, position, direction);
            ImpactPosePresenter.For(this)?.Hit(.025f, direction, .07f, 6f);
        }

        [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
        public void HangoutCombatNoticeRpc(string message, bool special)
        {
            GetComponentInChildren<UI.HangoutHud>()?.ShowCombatNotice(message, special);
        }
    }
}
