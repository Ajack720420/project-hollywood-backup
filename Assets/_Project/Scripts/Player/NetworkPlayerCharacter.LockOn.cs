using System.Collections.Generic;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using UnityEngine;

namespace ProjectHollywood.Player
{
    // The lock-on (LockOnRules). The deliberate kind: LOCK on touch or holding the left trigger on a pad picks whoever is in front,
    // in range and in the clear, and holds the camera on them, so the axe lands without aiming and moving at once. On a pad letting
    // go of the trigger ends it and a flick of the right stick moves it to the next guest that way; on touch pressing again ends it.
    // The automatic kind: for Diddy on a controller, a guest close in front of him and plainly in sight for a moment takes the lock
    // by themselves. Moving the right stick gives the camera straight back, and that guest can't take it again until they've been
    // out of view. Either kind lets go when the guest slips out of sight, hides, is caught or gets away.
    public partial class NetworkPlayerCharacter
    {
        private RemoteTrack _remoteTrack;
        private NetworkPlayerCharacter _lockOnTarget;
        private float _lockOnUntil, _lockOnReadyAt, _lockOnSeenAt;
        private float _lockBlockedSince = -1f;
        private bool _padLockHeld, _lockOnAuto;

        public bool LockOnActive => _lockOnTarget != null && Time.time < _lockOnUntil;
        /// <summary>The lock came on by itself rather than from the trigger: moving the right stick takes it off.</summary>
        public bool LockOnIsAuto => _lockOnAuto && LockOnActive;

        private void ApplyLockOn(ref GameplayInput input)
        {
            ReadLookStick();
            // A pad's trigger: looks for someone for as long as it's held, and letting go lets go. Pulled during an automatic lock, it takes that lock over.
            bool padLock = input.padFocus && Role.Value == PlayerRole.Hunter && !HangoutOn;
            if (padLock)
            {
                if (_lockOnTarget == null) { if (Time.time >= _lockOnReadyAt) BeginLockOn(); }
                else if (_lockOnAuto) TakeOverAutoLock();
            }
            else if (_padLockHeld && _lockOnTarget != null) ReleaseLockOn();
            _padLockHeld = padLock;
            if (input.lockOn)
            {
                if (_lockOnTarget != null) ReleaseLockOn();
                else if (Time.time >= _lockOnReadyAt) BeginLockOn();
            }
            if (_lockOnTarget == null) TickAutoLock(padLock);
            if (_lockOnTarget == null) return;
            // Moving the right stick gives an automatic lock's camera straight back: this frame's look goes through untouched.
            if (_lockOnAuto && _lookStickLooking)
            {
                UI.ControlHints.FreedCamera();
                ReleaseLockOn();
                return;
            }
            bool ended = !IsAlive.Value || Time.time >= _lockOnUntil || !Targetable(_lockOnTarget) || !LockInReach(_lockOnTarget);
            // Walls are checked a few times a second: the cast allocates, and a phone feels that every frame.
            if (!ended && Time.time - _lockOnSeenAt > LockOnRules.SightCheckSeconds)
            {
                _lockOnSeenAt = Time.time;
                ended = !LockStillSeen(_lockOnTarget);
            }
            if (ended)
            {
                if (_lockOnAuto) { _autoReadyAt = Time.time + LockOnRules.AutoRelockSeconds; EndLockOn(0f); }
                else EndLockOn(Time.time >= _lockOnUntil && !GameControls.UsingController ? LockOnRules.Cooldown : .5f);
                return;
            }
            if (!_wheelOpen && !_lockOnAuto) FlickLockOn();
            // The camera turns itself; a drag still tilts it up and down.
            float turn = Mathf.DeltaAngle(_localCameraYaw, LockOnRules.Steer(_localCameraYaw, LockOnRules.YawTo(transform.position, _lockOnTarget.transform.position), Time.deltaTime));
            input.look.x = turn;
        }

        private void BeginLockOn()
        {
            var best = LockOnCandidate();
            if (best == null) { _lockOnReadyAt = Time.time + .4f; return; }
            _lockOnTarget = best;
            _lockOnAuto = false;
            _lockOnUntil = Time.time + LockSeconds;
            _lockOnSeenAt = Time.time;
            _lockBlockedSince = -1f;
            _lockFlickArmed = false;   // a stick already held over isn't a flick; it arms once it comes back
            if (GameControls.UsingController) UI.ControlHints.UsedLock();
        }

        private static float LockSeconds => GameControls.UsingController ? LockOnRules.PadSeconds : LockOnRules.Seconds;

        /// <summary>Who pressing lock-on would pick right now: the one nearest the middle of the view that the player can see.</summary>
        public NetworkPlayerCharacter LockOnCandidate()
        {
            NetworkPlayerCharacter best = null;
            float bestAngle = float.MaxValue;
            foreach (var other in MechanicsActors)
            {
                if (!Targetable(other)) continue;
                if (!LockOnRules.InView(transform.position, _localCameraYaw, other.transform.position, out float angle) || angle >= bestAngle) continue;
                if (!LockSightClear(other, true)) continue;
                best = other; bestAngle = angle;
            }
            return best;
        }

        /// <summary>Who only the trigger would get right now: further off than the automatic lock reaches, or let go of and still in view. What the controller's hint points at.</summary>
        public NetworkPlayerCharacter TriggerOnlyCandidate()
        {
            var candidate = LockOnCandidate();
            return candidate != null && LockOnRules.InAutoRange(transform.position, candidate.transform.position, AutoSight(candidate)) && !_autoRefused.ContainsKey(candidate) ? null : candidate;
        }

        private bool _lockFlickArmed = true;

        // A flick of the right stick moves the lock to the next guest that way, if there's one in sight.
        private void FlickLockOn()
        {
            var pad = GameControls.UsingController ? UnityEngine.InputSystem.Gamepad.current : null;
            if (pad == null) return;
            float x = pad.rightStick.ReadUnprocessedValue().x;
            if (Mathf.Abs(x) < LockOnRules.FlickRearm) { _lockFlickArmed = true; return; }
            if (!_lockFlickArmed || Mathf.Abs(x) < LockOnRules.Flick) return;
            _lockFlickArmed = false;
            float from = Mathf.DeltaAngle(_localCameraYaw, LockOnRules.YawTo(transform.position, _lockOnTarget.transform.position));
            NetworkPlayerCharacter best = null;
            float bestGap = float.PositiveInfinity;
            foreach (var other in MechanicsActors)
            {
                if (other == _lockOnTarget || !Targetable(other) || !LockOnRules.Holds(transform.position, other.transform.position)) continue;
                float gap = LockOnRules.FlickGap(from, Mathf.DeltaAngle(_localCameraYaw, LockOnRules.YawTo(transform.position, other.transform.position)), x > 0f);
                if (gap >= bestGap || !LockSightClear(other, true)) continue;
                best = other; bestGap = gap;
            }
            if (best != null) LockCameraOn(best);
        }

        /// <summary>The guest (or Diddy) the camera is held on, or null.</summary>
        public NetworkPlayerCharacter LockOnTarget => LockOnActive ? _lockOnTarget : null;

        /// <summary>Hold the camera on this target from now (a touch oil-gun shot at them does this), refreshing the timer.</summary>
        public void LockCameraOn(NetworkPlayerCharacter target)
        {
            if (!Targetable(target)) return;
            // Firing at the guest an automatic lock is already on changes nothing: it has no timer, and the stick still frees it.
            if (_lockOnAuto && target == _lockOnTarget) return;
            _lockOnTarget = target;
            _lockOnAuto = false;
            _lockOnUntil = Time.time + LockSeconds;
            _lockOnSeenAt = Time.time;
            _lockBlockedSince = -1f;
        }

        private void EndLockOn(float cooldown)
        {
            _lockOnTarget = null;
            _lockOnAuto = false;
            _lockBlockedSince = -1f;
            _lockOnReadyAt = Time.time + cooldown;
        }

        // Out of a live round nothing carries over: by the next one he may not even be Diddy.
        private void ResetLockOn()
        {
            EndLockOn(0f);
            _autoRefused.Clear();
            _autoWatch = null;
        }

        // The other side, standing and in the open: Diddy locks onto guests (not one who's signed for him: his axe won't touch them),
        // a guest onto Diddy (unless he's cloaked).
        private bool Targetable(NetworkPlayerCharacter other) =>
            other != null && other != this && other.IsSpawned && other.IsAlive.Value && !other.IsHidden.Value && !other.IsDealt && !CoverHidesFromLock(other) &&
            ((Role.Value == PlayerRole.Hunter && other.Role.Value == PlayerRole.Survivor && !other.IsTraitor.Value) ||
             (Role.Value == PlayerRole.Survivor && other.Role.Value == PlayerRole.Hunter && !other.IsCloaked.Value));

        // Crouched in cover with no light on, a guest only shows right up close (StealthRules: AI Diddy's sight, and the shading on his screen).
        private bool CoverHidesFromLock(NetworkPlayerCharacter other) =>
            other.InCover.Value && !other.IsFlashlightOn.Value &&
            (other.transform.position - transform.position).sqrMagnitude > StealthRules.CoverAlwaysSeen * StealthRules.CoverAlwaysSeen;

        // ---------------------------------------------------------------- seeing them

        private static Vector3 LockTorso(NetworkPlayerCharacter other) =>
            other.transform.position + Vector3.up * LockOnRules.TorsoAbove(other.IsCrouching.Value);

        // The sight lines every kind of lock goes by: clear to the upper torso from his eyes and from the camera the player sees
        // through, so the third-person view can't lock on round a corner he can't see past, or the other way about. X-ray doesn't
        // come into it. The middle of the torso is enough to keep a lock; taking one also wants a shoulder in the clear.
        private bool LockSightClear(NetworkPlayerCharacter other, bool taking)
        {
            Vector3 torso = LockTorso(other), eye = transform.position + Vector3.up * LockOnRules.EyeHeight;
            var cam = Camera.main;
            return TorsoInClear(eye, torso, other, taking) && (cam == null || TorsoInClear(cam.transform.position, torso, other, taking));
        }

        private bool TorsoInClear(Vector3 from, Vector3 torso, NetworkPlayerCharacter other, bool taking)
        {
            // The Feds' smoke has no collider, but it hides anyone in it or behind it, from him as from AI Diddy.
            var match = MatchStateNetwork.Instance;
            if (match != null && match.SmokeBlocks(from, torso)) return false;
            if (!GameplayPhysics.HasLineOfSight(from, torso, transform, other.transform)) return false;
            if (!taking) return true;
            Vector3 shoulder = LockOnRules.ShoulderFrom(from, torso);
            return GameplayPhysics.HasLineOfSight(from, torso + shoulder, transform, other.transform) ||
                   GameplayPhysics.HasLineOfSight(from, torso - shoulder, transform, other.transform);
        }

        // False once the sight lines have stayed blocked a moment (or an automatic lock's guest is off the screen: the stick isn't there to tilt after them).
        private bool LockStillSeen(NetworkPlayerCharacter target)
        {
            var cam = Camera.main;
            bool seen = LockSightClear(target, false) && (!_lockOnAuto || cam == null || LockOnRules.OnScreen(cam.WorldToViewportPoint(LockTorso(target))));
            if (seen) { _lockBlockedSince = -1f; return true; }
            if (_lockBlockedSince < 0f) _lockBlockedSince = Time.time;
            return Time.time - _lockBlockedSince < LockOnRules.BlockedSeconds;
        }

        private bool LockInReach(NetworkPlayerCharacter target) => _lockOnAuto
            ? AutoLockStillFits && LockOnRules.AutoHolds(transform.position, target.transform.position, AutoSight(target))
            : LockOnRules.Holds(transform.position, target.transform.position);

        // ---------------------------------------------------------------- the automatic lock (LockOnRules has the tuning)

        private readonly Dictionary<NetworkPlayerCharacter, float> _autoRefused = new Dictionary<NetworkPlayerCharacter, float>(8);
        private NetworkPlayerCharacter _autoWatch;
        private float _autoWatchSince, _autoScanAt, _autoReadyAt;
        private float _lookStickMovedAt = float.NegativeInfinity;
        private bool _lookStickLooking, _lookStickElsewhere;

        // A lock that came on by itself goes as soon as it doesn't fit: he's picked someone up, got on a train, or gone back to the keyboard.
        private bool AutoLockStillFits => GameControls.UsingController && !HangoutOn && !IsHidden.Value && !IsCarryingGuest;

        // A party blackout shortens how far off the automatic lock works, as it does AI Diddy's sight; a lit flashlight still shows.
        private static float AutoSight(NetworkPlayerCharacter other) => other.IsFlashlightOn.Value ? 1f : MatchStateNetwork.SightFactor;

        // Is the right stick turning the camera this frame? Not while it points at a wheel (the bumper counts from the moment it's
        // down), nor after that until it has come back to rest, or picking a weapon mid-chase would drop the lock.
        private void ReadLookStick()
        {
            var pad = GameControls.UsingController ? UnityEngine.InputSystem.Gamepad.current : null;
            bool moved = pad != null && LockOnRules.LookStickMoved(pad.rightStick.ReadUnprocessedValue(), RuntimePlayerSettings.Data.stickDeadzone);
            if (_wheelOpen || _emoteWheelOpen || GameControls.PadHeld(pad, PadLayout.Wheel)) _lookStickElsewhere = true;
            else if (!moved) _lookStickElsewhere = false;
            if (moved) _lookStickMovedAt = Time.time;
            _lookStickLooking = moved && !_lookStickElsewhere;
        }

        // With no lock on: looks for a guest a few times a second, cheapest checks first, and locks once one has stayed the best clear view for a moment.
        private void TickAutoLock(bool triggerHeld)
        {
            if (!GameControls.UsingController || Role.Value != PlayerRole.Hunter || HangoutOn || !IsAlive.Value) { _autoWatch = null; return; }
            float now = Time.time;
            if (now < _autoScanAt) return;
            if (now - _autoScanAt > LockOnRules.AutoScanGapSeconds) _autoWatch = null;
            _autoScanAt = now + LockOnRules.AutoScanSeconds;
            var cam = Camera.main;
            if (cam == null) return;
            // The refusals below keep running while a lock can't start, so waiting something out isn't a way back in.
            bool taking = !triggerHeld && now >= _autoReadyAt && now - _lookStickMovedAt >= LockOnRules.AutoStickCalmSeconds && !_lookStickElsewhere &&
                !_wheelOpen && !_emoteWheelOpen && AutoLockStillFits && !IsStunned.Value && !IsKnockedDown;
            NetworkPlayerCharacter best = null;
            float bestScore = float.PositiveInfinity;
            foreach (var other in MechanicsActors)
            {
                if (other == null) continue;
                bool refused = _autoRefused.TryGetValue(other, out float lastInView);
                if (refused && LockOnRules.AutoRefusalOver(lastInView, now)) { _autoRefused.Remove(other); refused = false; }
                if ((!taking && !refused) || !Targetable(other)) continue;
                float sight = AutoSight(other);
                if (!LockOnRules.AutoHolds(transform.position, other.transform.position, sight)) continue;
                float score = LockOnRules.AutoViewScore(cam.WorldToViewportPoint(LockTorso(other)));
                if (refused)
                {
                    if (score <= LockOnRules.AutoRefusedViewScore && LockSightClear(other, false)) _autoRefused[other] = now;
                    continue;
                }
                if (!LockOnRules.InAutoRange(transform.position, other.transform.position, sight) || score > 1f || score >= bestScore || !LockSightClear(other, true)) continue;
                best = other; bestScore = score;
            }
            if (best != _autoWatch) { _autoWatch = best; _autoWatchSince = now; }
            if (best != null && LockOnRules.AutoAcquired(_autoWatchSince, now)) BeginAutoLock(best);
        }

        private void BeginAutoLock(NetworkPlayerCharacter guest)
        {
            _lockOnTarget = guest;
            _lockOnAuto = true;
            _lockOnUntil = float.PositiveInfinity;   // no clock: it stays until it breaks or the player takes over
            _lockOnSeenAt = Time.time;
            _lockBlockedSince = -1f;
            _autoWatch = null;
        }

        // The trigger on a lock that came on by itself: the same guest, now the deliberate kind (the flick works, and it reaches further).
        private void TakeOverAutoLock()
        {
            _lockOnAuto = false;
            _lockOnUntil = Time.time + LockSeconds;
            _lockFlickArmed = false;
            UI.ControlHints.UsedLock();
        }

        // The player took the camera back (let go of the trigger, moved the stick): whoever's in view now stays out of it until
        // they've been gone a moment, so it isn't snatched straight back by the same guest or the one beside them.
        private void ReleaseLockOn()
        {
            float now = Time.time;
            _autoRefused[_lockOnTarget] = now;
            var cam = Camera.main;
            if (cam != null)
                foreach (var other in MechanicsActors)
                    if (Targetable(other) && LockOnRules.AutoHolds(transform.position, other.transform.position) &&
                        LockOnRules.AutoViewScore(cam.WorldToViewportPoint(LockTorso(other))) <= LockOnRules.AutoRefusedViewScore)
                        _autoRefused[other] = now;
            _autoWatch = null;
            EndLockOn(0f);
        }
    }
}
