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
        }

        private static StealthAudioDirector _instance;
        private readonly Dictionary<NetworkPlayerCharacter, ActorTrack> _actors = new Dictionary<NetworkPlayerCharacter, ActorTrack>(10);
        private readonly List<NetworkPlayerCharacter> _stale = new List<NetworkPlayerCharacter>(10);
        private readonly RaycastHit[] _groundHits = new RaycastHit[16];
        private readonly RaycastHit[] _occlusionHits = new RaycastHit[32];
        private readonly Dictionary<Collider, FootSurface> _surfaces = new Dictionary<Collider, FootSurface>(256);
        private double _nextThreatSample, _nextHeartbeat;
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
            track.cadence.Reset(actor.SyncedPosition.Value, Time.unscaledTimeAsDouble);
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
            _targetThreat = _threat = 0f; _nextHeartbeat = _nextThreatSample = 0; _felt = false;
            StopRumble();
            AudioManager.Instance?.StopStealthAudio(); _wasPlaying = false;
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
            _stale.Clear();
            foreach (var pair in _actors)
            {
                var actor = pair.Key; var track = pair.Value;
                if (actor == null || !actor.IsSpawned) { _stale.Add(actor); continue; }
                Vector3 feet = actor.SyncedPosition.Value;
                if (!GameplayPhysics.IsFinite(feet)) { track.cadence.Reset(Vector3.zero, now); continue; }
                if (track.epoch != actor.MovementEpoch.Value)
                { track.epoch = actor.MovementEpoch.Value; track.cadence.Reset(feet, now); track.landing.Reset(); continue; }
                var profile = StealthAudioRules.StepProfile(actor.Role.Value, actor.IsCrouching.Value, actor.IsSprinting.Value, actor.IsCloaked.Value);
                // A human Diddy hears everyone else's steps with sharper ears (his own are not boosted).
                bool hunterEars = viewer.Role.Value == PlayerRole.Hunter && actor != viewer;
                profile = StealthAudioRules.HeardBy(profile, hunterEars);
                bool active = actor.IsAlive.Value && !actor.IsHidden.Value && !actor.IsRecoveryProxy.Value && !actor.IsStunned.Value && !actor.IsSwimming &&
                    (actor.Role.Value == PlayerRole.Hunter || actor.Role.Value == PlayerRole.Survivor);
                bool inRange = (feet - body).sqrMagnitude <= profile.Range * profile.Range;
                Collider ground = null;
                bool grounded = active && inRange && Grounded(actor, feet, out ground);
                float impact = track.landing.Sample(feet.y, now);
                bool landed = impact > 0f && grounded;
                if (landed) track.cadence.Reset(feet, now);
                else if (!track.cadence.Sample(feet, now, active, grounded, profile.Stride)) continue;
                bool clear = actor == viewer || ClearSoundPath(body + Vector3.up * 1.2f,
                    feet + Vector3.up * .8f, viewer.transform, actor.transform);
                float gain = profile.Gain * (clear ? 1f : StealthAudioRules.WallGain(hunterEars)) * (actor == viewer ? .4f : 1f);
                Vector3 point = feet + Vector3.up * .05f + listenerOffset;
                var surface = SurfaceOf(ground);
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
            { _threat = _targetThreat = 0; _felt = false; audio?.StopStealthHeartbeat(); return; }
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
            // Nerves: unsent photos on your own phone keep a heartbeat going with Diddy nowhere near. Audio only: the red
            // screen-edge throb (ScreenEffectsDirector reads HeartbeatThreat) stays his alone.
            float beat = Mathf.Max(_threat, ReceiptRules.NervesHeartbeat(viewer.Photos.Value));
            if (beat <= .03f) { audio?.StopStealthHeartbeat(); _nextHeartbeat = now; return; }
            if (now < _nextHeartbeat) return;
            _nextHeartbeat = now + StealthAudioRules.HeartbeatInterval(beat);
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

        private bool Grounded(NetworkPlayerCharacter actor, Vector3 feet, out Collider ground)
        {
            ground = null;
            int hits = Physics.RaycastNonAlloc(feet + Vector3.up * .25f, Vector3.down, _groundHits, .55f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float nearest = float.MaxValue;
            for (int i = 0; i < hits; i++)
            {
                var hit = _groundHits[i];
                if (hit.normal.y < .45f || hit.transform.IsChildOf(actor.transform) ||
                    hit.collider.GetComponentInParent<NetworkPlayerCharacter>() != null) continue;
                // RaycastNonAlloc is unordered; the closest hit is the floor actually underfoot (a rug over a floor).
                if (hit.distance < nearest) { nearest = hit.distance; ground = hit.collider; }
            }
            return ground != null;
        }

        // Classification reads names, so it runs once per collider and is cached.
        private FootSurface SurfaceOf(Collider ground)
        {
            if (ground == null) return FootSurface.Concrete;
            if (_surfaces.TryGetValue(ground, out var surface)) return surface;
            if (_surfaces.Count > 4096) _surfaces.Clear();
            surface = FootSurfaceProbe.Resolve(ground);
            _surfaces[ground] = surface;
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
