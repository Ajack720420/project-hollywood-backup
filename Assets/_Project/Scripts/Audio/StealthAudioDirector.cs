using System.Collections.Generic;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Audio
{
    /// <summary>
    /// Client presentation from existing replicated positions/states. No RPCs or network writes.
    /// Footsteps use world direction; the survivor's heartbeat is private, non-directional audio.
    /// </summary>
    [DefaultExecutionOrder(150)]
    public sealed class StealthAudioDirector : MonoBehaviour
    {
        private sealed class ActorTrack
        {
            public readonly StealthStepCadence cadence = new StealthStepCadence();
            public readonly LandingTracker landing = new LandingTracker();
            public int variation;
            public uint epoch;
            // The actor's motion driver (its feet), and the last touchdown frame a step was taken on.
            public ProjectHollywood.Motion.MotionDriver motion;
            public int touchdownUsed = int.MinValue / 2;
        }

        private readonly struct SurfaceKey : System.IEquatable<SurfaceKey>
        {
            public readonly Collider collider;
            public readonly int submesh;
            public SurfaceKey(Collider collider, int submesh) { this.collider = collider; this.submesh = submesh; }
            public bool Equals(SurfaceKey other) => ReferenceEquals(collider, other.collider) && submesh == other.submesh;
            public override int GetHashCode() => ((!ReferenceEquals(collider, null) ? collider.GetHashCode() : 0) * 397) ^ submesh;
        }

        private static StealthAudioDirector _instance;
        private readonly Dictionary<NetworkPlayerCharacter, ActorTrack> _actors = new Dictionary<NetworkPlayerCharacter, ActorTrack>(10);
        private readonly List<NetworkPlayerCharacter> _stale = new List<NetworkPlayerCharacter>(10);
        private readonly RaycastHit[] _groundHits = new RaycastHit[16];
        private readonly RaycastHit[] _occlusionHits = new RaycastHit[32];
        private readonly Dictionary<SurfaceKey, FootSurface> _surfaces = new Dictionary<SurfaceKey, FootSurface>(256);
        private double _nextThreatSample, _lastHeartbeat = double.NegativeInfinity;
        private float _targetThreat, _threat;
        private bool _wasPlaying, _wasMuted, _felt, _rumbling;
        private double _lastBeat = double.NegativeInfinity;

        public static StealthAudioDirector Instance => _instance;
        public int RegisteredActorCount => _actors.Count;
        public float HeartbeatThreat => _threat;
        /// <summary>Diddy is within StealthAudioRules.FeltRadius of the local guest, seen or not.</summary>
        public bool HeartbeatFelt => _felt;
        /// <summary>0..1 kick of the last felt beat (1 on the beat, gone after FeltPulseSeconds), for the screen pulse.</summary>
        public float FeltPulse => _felt ? Mathf.Clamp01(1f - (float)(Time.unscaledTimeAsDouble - _lastBeat) / StealthAudioRules.FeltPulseSeconds) : 0f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { _instance = null; }

        public static void Register(NetworkPlayerCharacter actor)
        {
            if (actor == null || !actor.IsSpawned) return;
            var network = NetworkManager.Singleton;
            // A dedicated server never creates presentation objects or voices.
            if (network == null || (network.IsServer && !network.IsClient)) return;
            if (_instance == null)
            {
                var go = new GameObject("LocalStealthAudio");
                DontDestroyOnLoad(go); _instance = go.AddComponent<StealthAudioDirector>();
            }
            if (_instance._actors.ContainsKey(actor)) return;
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                AudioManager.Instance?.WarmStealthAudio();
            var track = new ActorTrack { variation = unchecked((int)actor.NetworkObjectId), epoch = actor.MovementEpoch.Value };
            track.cadence.Reset(actor.IsOwner ? actor.transform.position : actor.SyncedPosition.Value, Time.unscaledTimeAsDouble);
            _instance._actors.Add(actor, track);
        }

        public static void Unregister(NetworkPlayerCharacter actor)
        {
            if (_instance == null || ReferenceEquals(actor, null)) return;
            _instance._actors.Remove(actor);
            if (actor == NetworkPlayerCharacter.LocalPlayer) _instance.StopPresentation();
        }

        private void OnDestroy()
        {
            if (_instance == this) { StopPresentation(); _instance = null; }
        }

        private void StopRumble()
        {
            if (!_rumbling) return;
            _rumbling = false;
            UnityEngine.InputSystem.Gamepad.current?.SetMotorSpeeds(0f, 0f);
        }

        private void StopPresentation()
        {
            _targetThreat = _threat = 0f; _nextThreatSample = 0; _felt = false;
            _lastHeartbeat = double.NegativeInfinity;
            StopRumble();
            AudioManager.Instance?.StopStealthAudio(); _wasPlaying = false;
        }

        // A character close by and in view whose foot just came down (MotionDriver.TouchdownFrame): its step sounds now if the
        // distance owes one within StealthAudioRules.FootfallSyncLead seconds, so the sound lands with the foot.
        private bool FootLanded(NetworkPlayerCharacter actor, ActorTrack track, Vector3 feet, Camera camera, float stride, double now)
        {
            if (camera == null) return false;
            if (track.motion == null)
                track.motion = actor.TryGetComponent<ProjectHollywood.Player.SkeletalActionPresentation>(out var presentation) ? presentation.Motion : null;
            var motion = track.motion;
            if (motion == null || Time.frameCount - motion.TouchdownFrame > 1 || motion.TouchdownFrame == track.touchdownUsed) return false;
            track.touchdownUsed = motion.TouchdownFrame;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            FootfallTouchdowns++;
#endif
            // In view: the chest (the over-the-shoulder camera looks across the body, so the feet are often under the frame).
            Vector3 view = camera.WorldToViewportPoint(feet + Vector3.up * 1.1f);
            if (view.z <= 0f || view.z > StealthAudioRules.FootfallSyncRange || view.x < -.05f || view.x > 1.05f || view.y < -.05f || view.y > 1.05f) return false;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            FootfallInView++;
#endif
            if (!track.cadence.TakeEarly(now, stride, motion.Speed * StealthAudioRules.FootfallSyncLead)) return false;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            FootfallSyncedSteps++;
#endif
            return true;
        }

        private void LateUpdate()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            long before = System.GC.GetAllocatedBytesForCurrentThread();
#endif
            TickAudio();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            LastManagedTickBytes = System.GC.GetAllocatedBytesForCurrentThread() - before;
            PeakManagedTickBytes = System.Math.Max(PeakManagedTickBytes, LastManagedTickBytes);
            SampledTicks++;
#endif
        }

        private void TickAudio()
        {
            var viewer = NetworkPlayerCharacter.LocalPlayer;
            var match = MatchStateNetwork.Instance;
            var network = NetworkManager.Singleton;
            bool playing = network != null && network.IsClient && network.IsConnectedClient &&
                viewer != null && viewer.IsSpawned && match != null && match.IsSpawned && match.Phase.Value == MatchPhase.Playing;
            if (!playing)
            {
                if (_wasPlaying) StopPresentation();
                return;
            }
            _wasPlaying = true;
            var audio = AudioManager.Instance;
            bool muted = audio == null || audio.masterVolume <= 0f;
            if (muted && !_wasMuted) audio?.StopStealthAudio();
            _wasMuted = muted;
            var camera = Camera.main;
            bool canOutput = !muted && !AudioListener.pause && camera != null &&
                SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null &&
                camera.TryGetComponent<AudioListener>(out var listener) && listener.isActiveAndEnabled;
            Vector3 body = viewer.IsAlive.Value && viewer.Role.Value != PlayerRole.Spectator ? viewer.transform.position
                : camera != null ? camera.transform.position : viewer.transform.position;
            if (!GameplayPhysics.IsFinite(body) || !GameplayPhysics.IsFinite(viewer.SyncedPosition.Value))
            { StopPresentation(); return; }
            // Match relative sound direction to the avatar while retaining camera-facing stereo.
            Vector3 listenerOffset = camera != null ? camera.transform.position - body : Vector3.zero;
            double now = Time.unscaledTimeAsDouble;
            bool bassDrop = match.PartyEventOn(PartyEvent.BassDrop);
            _stale.Clear();
            foreach (var pair in _actors)
            {
                var actor = pair.Key; var track = pair.Value;
                if (actor == null || !actor.IsSpawned) { _stale.Add(actor); continue; }
                Vector3 feet = (actor == viewer && actor.IsOwner && actor.IsAlive.Value && !actor.IsRecoveryProxy.Value)
                    ? actor.transform.position
                    : actor.SyncedPosition.Value;
                if (!GameplayPhysics.IsFinite(feet)) { track.cadence.Reset(Vector3.zero, now); continue; }
                if (track.epoch != actor.MovementEpoch.Value)
                { track.epoch = actor.MovementEpoch.Value; track.cadence.Reset(feet, now); track.landing.Reset(); continue; }
                var profile = StealthAudioRules.StepProfile(actor.Role.Value, actor.IsCrouching.Value, actor.IsSprinting.Value, actor.IsCloaked.Value);
                // A human Diddy hears everyone else's steps with sharper ears (his own are not boosted).
                bool hunterEars = viewer.Role.Value == PlayerRole.Hunter && actor != viewer;
                profile = StealthAudioRules.HeardBy(profile, hunterEars);
                if (bassDrop && actor != viewer)
                    profile = new StealthStepProfile(profile.Stride, profile.Range * PartyEventRules.BassDropHearingFactor, profile.Gain * .65f);
                bool active = actor.IsAlive.Value && !actor.IsHidden.Value && !actor.IsRecoveryProxy.Value && !actor.IsStunned.Value && !actor.IsSwimming && !actor.IsRidingScooter &&
                    (actor.Role.Value == PlayerRole.Hunter || actor.Role.Value == PlayerRole.Survivor);
                bool inRange = (feet - body).sqrMagnitude <= profile.Range * profile.Range;
                RaycastHit groundHit = default;
                bool grounded = active && inRange && Grounded(actor, feet, out groundHit);
                float impact = track.landing.Sample(feet.y, now);
                bool landed = impact > 0f && grounded;
                if (landed) track.cadence.Reset(feet, now);
                else if (!track.cadence.Sample(feet, now, active, grounded, profile.Stride) && !(grounded && FootLanded(actor, track, feet, camera, profile.Stride, now))) continue;
                bool clear = actor == viewer || ClearSoundPath(body + Vector3.up * 1.4f,
                    feet + Vector3.up * (actor.IsCrouching.Value ? .85f : 1.3f), viewer.transform, actor.transform);
                float gain = profile.Gain * (clear ? 1f : StealthAudioRules.WallGain(hunterEars)) * (actor == viewer ? .4f : 1f);
                Vector3 point = feet + Vector3.up * .05f + listenerOffset;
                var surface = SurfaceOf(groundHit);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                LastStepSurface = surface;
                if (landed) { LandingsPlayed++; LastLandingImpact = impact; }
#endif
                if (landed)
                {
                    if (canOutput) audio.PlayStealthLanding(point, profile.Range, gain, track.variation++, surface, impact);
                    continue;
                }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                FootstepDecisions++; LastStepCrouched = actor.IsCrouching.Value; LastStepOccluded = !clear;
                LastStepRange = profile.Range; LastStepGain = gain; LastStepActor = actor.NetworkObjectId;
                LastStepWorldPosition = feet; LastStepVoicePosition = point;
                if (actor != viewer) RemoteFootstepDecisions++;
#endif
                if (canOutput && audio.PlayStealthFootstep(point, profile.Range, gain, track.variation++, surface, 1f))
                {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                    FootstepsPlayed++;
#endif
                }
            }
            for (int i = 0; i < _stale.Count; i++) _actors.Remove(_stale[i]);

            // The rumble is a short kick on each felt beat.
            if (_rumbling && Time.unscaledTimeAsDouble - _lastBeat > .09) StopRumble();
            if (!viewer.IsAlive.Value || viewer.Role.Value != PlayerRole.Survivor || viewer.IsRecoveryProxy.Value || viewer.IsTraitor.Value)
            {
                _threat = _targetThreat = 0; _felt = false;
                _lastHeartbeat = double.NegativeInfinity;
                audio?.StopStealthHeartbeat();
                return;
            }
            if (now >= _nextThreatSample)
            {
                _nextThreatSample = now + .1; _targetThreat = 0f; _felt = false;
                foreach (var pair in _actors)
                {
                    var hunter = pair.Key;
                    if (hunter == null || !hunter.IsSpawned || !hunter.IsAlive.Value || hunter.Role.Value != PlayerRole.Hunter ||
                        hunter.IsCloaked.Value || hunter.IsHidden.Value || hunter.IsRecoveryProxy.Value) continue;
                    Vector3 delta = hunter.SyncedPosition.Value - viewer.SyncedPosition.Value;
                    if (delta.sqrMagnitude >= StealthAudioRules.HeartbeatRadius * StealthAudioRules.HeartbeatRadius) continue;
                    if (!GameplayPhysics.IsFinite(hunter.SyncedPosition.Value)) continue;
                    bool clear = ClearSoundPath(body + Vector3.up * 1.2f,
                        hunter.SyncedPosition.Value + Vector3.up * 1.2f, viewer.transform, hunter.transform);
                    float threat = StealthAudioRules.HeartbeatThreat(delta.magnitude, clear) * (hunter.IsStunned.Value ? .3f : 1f);
                    // Close enough to feel: a wall between you doesn't muffle it.
                    if (delta.magnitude <= StealthAudioRules.FeltRadius && !hunter.IsStunned.Value)
                    { _felt = true; threat = Mathf.Max(threat, StealthAudioRules.FeltThreatFloor); }
                    _targetThreat = Mathf.Max(_targetThreat, threat);
                }
            }
            _threat = Mathf.MoveTowards(_threat, _targetThreat, Time.unscaledDeltaTime * 1.5f);
            // Unsent photos give the occasional nervous beat before the raid. Nearby danger can immediately speed it up.
            float nerves = match.Raid.Value == RaidStage.None ? ReceiptRules.NervesHeartbeat(viewer.Photos.Value) : 0f;
            float beat = Mathf.Max(_threat, nerves);
            if (beat <= .03f)
            {
                audio?.StopStealthHeartbeat();
                _lastHeartbeat = double.NegativeInfinity;
                return;
            }
            float interval = _threat > .03f ? StealthAudioRules.HeartbeatInterval(beat) : StealthAudioRules.NervesHeartbeatInterval(nerves);
            if (now - _lastHeartbeat < interval) return;
            _lastHeartbeat = now;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            HeartbeatDecisions++;
#endif
            if (_felt)
            {
                _lastBeat = Time.unscaledTimeAsDouble;
                var pad = UnityEngine.InputSystem.Gamepad.current;
                if (pad != null && GameControls.UsingController && canOutput) { pad.SetMotorSpeeds(.18f + .3f * _threat, .05f); _rumbling = true; }
            }
            if (canOutput && audio.PlayStealthHeartbeat(beat))
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                HeartbeatsPlayed++;
#endif
            }
        }

        private bool Grounded(NetworkPlayerCharacter actor, Vector3 feet, out RaycastHit groundHit)
        {
            groundHit = default;
            int hits = Physics.RaycastNonAlloc(feet + Vector3.up * .30f, Vector3.down, _groundHits, .75f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float nearest = float.MaxValue;
            for (int i = 0; i < hits; i++)
            {
                var hit = _groundHits[i];
                if (!ValidFloorHit(actor, hit)) continue;
                // RaycastNonAlloc is unordered; the closest hit is the floor actually underfoot (a rug over a floor).
                if (hit.distance < nearest) { nearest = hit.distance; groundHit = hit; }
            }
            if (groundHit.collider != null) return true;

            // Center ray missed a hairline seam or curb edge: sweep with a small foot-radius sphere.
            hits = Physics.SphereCastNonAlloc(feet + Vector3.up * .35f, .18f, Vector3.down, _groundHits, .65f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            nearest = float.MaxValue;
            for (int i = 0; i < hits; i++)
            {
                var hit = _groundHits[i];
                if (!ValidFloorHit(actor, hit)) continue;
                if (hit.distance < nearest) { nearest = hit.distance; groundHit = hit; }
            }
            return groundHit.collider != null;
        }

        private static bool ValidFloorHit(NetworkPlayerCharacter actor, in RaycastHit hit)
        {
            if (hit.collider == null || hit.normal.y < .45f) return false;
            if (hit.transform.IsChildOf(actor.transform)) return false;
            if (hit.collider.GetComponentInParent<NetworkPlayerCharacter>() != null) return false;
            return !hit.collider.TryGetComponent<SwimWater>(out _);
        }

        // Classification reads names, so it runs once per collider+submesh and is cached.
        private FootSurface SurfaceOf(in RaycastHit groundHit)
        {
            var ground = groundHit.collider;
            if (ground == null) return FootSurface.Concrete;
            int submesh = FootSurfaceProbe.SubmeshIndexOf(ground, groundHit.triangleIndex);
            var key = new SurfaceKey(ground, submesh);
            if (_surfaces.TryGetValue(key, out var surface)) return surface;
            if (_surfaces.Count > 4096) _surfaces.Clear();
            surface = FootSurfaceProbe.Resolve(groundHit);
            _surfaces[key] = surface;
            return surface;
        }

        private bool ClearSoundPath(Vector3 from, Vector3 to, Transform actor, Transform target)
        {
            Vector3 delta = to - from;
            float distance = delta.magnitude;
            if (distance < .01f) return true;
            int hits = Physics.RaycastNonAlloc(from, delta / distance, _occlusionHits, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            // Dense geometry remains muffled when the fixed query buffer fills.
            if (hits == _occlusionHits.Length) return false;
            for (int i = 0; i < hits; i++)
            {
                var hit = _occlusionHits[i];
                if (hit.transform.IsChildOf(actor) || hit.transform.IsChildOf(target) ||
                    hit.collider.GetComponentInParent<NetworkPlayerCharacter>() != null) continue;
                return false;
            }
            return true;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public int FootstepDecisions { get; private set; }
        /// <summary>Steps taken when a foot was seen to land rather than by distance alone. For tests.</summary>
        public int FootfallSyncedSteps { get; private set; }
        /// <summary>Feet seen landing on a heard character, and those in view (for tests and the gym).</summary>
        public int FootfallTouchdowns { get; private set; }
        public int FootfallInView { get; private set; }
        public int RemoteFootstepDecisions { get; private set; }
        public int FootstepsPlayed { get; private set; }
        public int HeartbeatDecisions { get; private set; }
        public int HeartbeatsPlayed { get; private set; }
        public bool LastStepCrouched { get; private set; }
        public bool LastStepOccluded { get; private set; }
        public float LastStepRange { get; private set; }
        public float LastStepGain { get; private set; }
        public ulong LastStepActor { get; private set; }
        public Vector3 LastStepWorldPosition { get; private set; }
        public Vector3 LastStepVoicePosition { get; private set; }
        public FootSurface LastStepSurface { get; private set; }
        public int LandingsPlayed { get; private set; }
        public float LastLandingImpact { get; private set; }
        public long LastManagedTickBytes { get; private set; }
        public long PeakManagedTickBytes { get; private set; }
        public int SampledTicks { get; private set; }
        public void ResetReviewAllocationPeak() { LastManagedTickBytes = PeakManagedTickBytes = 0; SampledTicks = 0; }
#endif
    }
}
