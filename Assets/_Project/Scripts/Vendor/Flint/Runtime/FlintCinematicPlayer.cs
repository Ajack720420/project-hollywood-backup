using System;
using System.Collections.Generic;
using UnityEngine;

namespace Flint.WorldBuilder
{
    [Serializable]
    public sealed class FlintCinematicActorBinding
    {
        public string actorId = string.Empty;
        public Transform target;
        public Animator animator;
        public AudioSource audioSource;
    }

    [Serializable]
    public sealed class FlintCinematicAudioBinding
    {
        public string key = string.Empty;
        public AudioClip clip;
    }

    [AddComponentMenu("Flint/Cinematics/Cinematic Player")]
    public sealed class FlintCinematicPlayer : MonoBehaviour
    {
        public FlintCinematicSequence sequence;
        public Camera targetCamera;
        public bool playOnStart;
        public bool loop;
        public bool useUnscaledTime;
        public bool restoreCameraOnStop;
        public bool letterbox = true;
        public bool drawFadeOverlay = true;
        public AudioSource audioSource;
        public List<FlintCinematicActorBinding> actorBindings = new List<FlintCinematicActorBinding>();
        public List<FlintCinematicAudioBinding> audioBindings = new List<FlintCinematicAudioBinding>();
        public bool IsPlaying { get; private set; }
        public bool IsPaused { get; private set; }
        public int CurrentShotIndex { get; private set; } = -1;
        public float SequenceTime { get; private set; }
        public FlintCinematicSample CurrentSample { get; private set; }
        public event Action Completed;
        public event Action<int> ShotChanged;
        public event Action<FlintCinematicCue> CueReached;
        public event Action<FlintCinematicSample> FrameEvaluated;
        // Hook this on every exit path to restore gameplay input, UI, and project-specific state.
        public event Action<FlintCinematicEndReason> Ended;

        private sealed class ScheduledEvent
        {
            internal float time;
            internal int order;
            internal int shotIndex = -1;
            internal FlintCinematicCue cue;
        }

        private readonly List<ScheduledEvent> schedule = new List<ScheduledEvent>();
        private int nextEvent;
        private int playbackVersion;
        private bool cameraCaptured;
        private Camera capturedCamera;
        private FlintCinematicSequence activeSequence;
        private Vector3 originalPosition;
        private Quaternion originalRotation;
        private float originalFov;
        private float originalAspect;
        private bool originalAspectAutomatic;
        private bool originalOrthographic;
        private bool originalPhysical;
        private Rect originalRect;
        private Vector2 originalLensShift;
        private Vector2 originalSensorSize;
        private float originalFocalLength;
        private FlintCinematicPerformance performance;
        private FlintCinematicPerformance Performance => performance ?? (performance = new FlintCinematicPerformance(this));

        private void Start() { if (playOnStart) Play(); }
        private void Update() { Advance(useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime); }
        private void OnDisable() { if (IsPlaying) End(FlintCinematicEndReason.Disabled); }

        [FlintInspectorButton("Play Sequence", FlintInspectorButtonSize.Large)]
        public void Play()
        {
            if (sequence?.shots == null || sequence.shots.Count == 0)
            { Debug.LogWarning("Flint cinematic player: assign a sequence with at least one shot.", this); return; }
            for (int i = 0; i < sequence.shots.Count; i++)
            {
                FlintCinematicShot shot = sequence.shots[i];
                if (shot == null || !FlintCinematicEvaluation.IsFinite(shot.durationSeconds) || shot.durationSeconds < 0.1f)
                {
                    Debug.LogWarning("Flint cinematic player: '" + sequence.sequenceId + "' shot " + i
                        + " is missing or shorter than 0.1 seconds. Run 'cinematic validate' on the sequence.", this);
                    return;
                }
            }
            if (targetCamera == null) targetCamera = Camera.main;
            if (targetCamera == null)
            { Debug.LogWarning("Flint cinematic player: assign targetCamera or tag a camera MainCamera.", this); return; }
            if (IsPlaying)
            {
                End(FlintCinematicEndReason.Stopped);
                if (IsPlaying) return;
            }
            CaptureCamera();
            activeSequence = sequence;
            BuildSchedule();
            Performance.Begin(sequence);
            playbackVersion++;
            int version = playbackVersion;
            IsPlaying = true;
            IsPaused = false;
            SequenceTime = 0f;
            CurrentShotIndex = 0;
            nextEvent = 0;
            ApplyAt(0f);
            if (!IsPlaying || version != playbackVersion) return;
            ShotChanged?.Invoke(0);
            if (IsPlaying && version == playbackVersion) MoveTo(0f);
        }

        public void Pause() { if (IsPlaying) IsPaused = true; }
        public void Resume() { if (IsPlaying) IsPaused = false; }

        /// <summary>Consumes the entire delta, including cuts and loop boundaries, without losing cue timing.</summary>
        public void Advance(float deltaSeconds)
        {
            if (!IsPlaying || IsPaused || !FlintCinematicEvaluation.IsFinite(deltaSeconds) || deltaSeconds <= 0f) return;
            if (sequence == null || sequence != activeSequence || targetCamera == null || targetCamera != capturedCamera)
            { End(FlintCinematicEndReason.Stopped); return; }
            float duration = FlintCinematicEvaluation.Duration(sequence);
            if (duration <= 0f) { End(FlintCinematicEndReason.Stopped); return; }
            int version = playbackVersion;
            float remaining = deltaSeconds;
            while (IsPlaying && !IsPaused && remaining > 0f && version == playbackVersion)
            {
                float amount = Mathf.Min(remaining, Mathf.Max(0f, duration - SequenceTime));
                MoveTo(SequenceTime + amount);
                remaining -= amount;
                if (!IsPlaying || IsPaused || version != playbackVersion || SequenceTime < duration) break;
                if (!loop) { End(FlintCinematicEndReason.Completed); break; }
                SequenceTime = 0f;
                nextEvent = 0;
                CurrentShotIndex = 0;
                ApplyAt(0f);
                if (!IsPlaying || version != playbackVersion) break;
                ShotChanged?.Invoke(0);
                if (IsPlaying && version == playbackVersion) MoveTo(0f);
            }
        }

        /// <summary>Scrubs silently by default. Forward seeks may explicitly dispatch crossed cues.</summary>
        public bool Seek(float seconds, bool emitCues = false)
        {
            if (sequence == null || targetCamera == null || !FlintCinematicEvaluation.IsFinite(seconds)) return false;
            playbackVersion++;
            float destination = Mathf.Clamp(seconds, 0f, FlintCinematicEvaluation.Duration(sequence));
            if (emitCues && IsPlaying && destination >= SequenceTime) MoveTo(destination, false);
            else
            {
                BuildSchedule();
                nextEvent = 0;
                while (nextEvent < schedule.Count && schedule[nextEvent].time <= destination) nextEvent++;
                ApplyAt(destination);
                // A silent scrub skips cues, so put each actor's Animator where the timeline says it should be.
                if (IsPlaying) Performance.Resync(destination);
            }
            return CurrentShotIndex >= 0;
        }

        [FlintInspectorButton("Stop Sequence", FlintInspectorButtonSize.Medium)]
        public void Stop() { if (IsPlaying) End(FlintCinematicEndReason.Stopped); }

        [FlintInspectorButton("Skip Sequence", FlintInspectorButtonSize.Small)]
        public void Skip() { if (IsPlaying && sequence != null && sequence.skippable) End(FlintCinematicEndReason.Skipped); }

        private void BuildSchedule()
        {
            schedule.Clear();
            float start = 0f;
            if (sequence?.shots != null)
                for (int i = 0; i < sequence.shots.Count; i++)
                {
                    if (sequence.shots[i] != null && i > 0)
                        schedule.Add(new ScheduledEvent { time = start, order = -1, shotIndex = i });
                    start += FlintCinematicEvaluation.ShotDuration(sequence.shots[i]);
                }
            if (sequence?.cues != null)
                for (int i = 0; i < sequence.cues.Count; i++)
                {
                    FlintCinematicCue cue = sequence.cues[i];
                    float time = FlintCinematicEvaluation.CueTime(sequence, cue);
                    if (cue != null && FlintCinematicEvaluation.IsFinite(time) && time >= 0f && time <= start)
                        schedule.Add(new ScheduledEvent { time = time, order = i, cue = cue });
                }
            schedule.Sort((a, b) => a.time != b.time ? a.time.CompareTo(b.time) : a.order.CompareTo(b.order));
        }

        private void MoveTo(float destination, bool honorPause = true)
        {
            int version = playbackVersion;
            while (nextEvent < schedule.Count && schedule[nextEvent].time <= destination)
            {
                ScheduledEvent item = schedule[nextEvent];
                ApplyAt(item.time);
                if (!IsPlaying || (honorPause && IsPaused) || version != playbackVersion) return;
                nextEvent++;
                if (item.shotIndex >= 0) ShotChanged?.Invoke(item.shotIndex);
                // A cue crossed late by a long frame starts its animation that far in, staying on the timeline.
                else DispatchCue(item.cue, destination - item.time);
                if (!IsPlaying || (honorPause && IsPaused) || version != playbackVersion) return;
            }
            ApplyAt(destination);
        }

        private void ApplyAt(float seconds)
        {
            if (IsPlaying && (sequence != activeSequence || targetCamera != capturedCamera || targetCamera == null))
            { End(FlintCinematicEndReason.Stopped); return; }
            if (targetCamera == null) return;
            if (IsPlaying) Performance.Apply(seconds);
            if (!FlintCinematicEvaluation.TrySample(sequence, seconds, out FlintCinematicSample sample, ResolveActor)) return;
            SequenceTime = sample.sequenceTime;
            CurrentShotIndex = sample.shotIndex;
            CurrentSample = sample;
            FlintCinematicEvaluation.Apply(targetCamera, sequence, sample);
            if (letterbox && cameraCaptured)
            {
                float width = targetCamera.targetTexture != null ? targetCamera.targetTexture.width : Screen.width;
                float height = targetCamera.targetTexture != null ? targetCamera.targetTexture.height : Screen.height;
                float availableAspect = width * originalRect.width / Mathf.Max(1f, height * originalRect.height);
                Rect rect = originalRect;
                if (availableAspect > sequence.aspectRatio)
                {
                    rect.width *= sequence.aspectRatio / availableAspect;
                    rect.x += (originalRect.width - rect.width) * 0.5f;
                }
                else
                {
                    rect.height *= availableAspect / sequence.aspectRatio;
                    rect.y += (originalRect.height - rect.height) * 0.5f;
                }
                targetCamera.rect = rect;
            }
            FrameEvaluated?.Invoke(sample);
        }

        // Explicit actorBindings win; otherwise actors resolve from their sceneObjectPath, as in editor previews.
        private Transform ResolveActor(string id) => Performance.ResolveTransform(id);

        private void DispatchCue(FlintCinematicCue cue, float lateSeconds)
        {
            if (cue.kind == FlintCinematicCueKind.Audio)
            {
                FlintCinematicAudioBinding sound = audioBindings?.Find(item => item != null && string.Equals(item.key, cue.value, StringComparison.OrdinalIgnoreCase));
                AudioSource actorSource = Performance.ResolveAudio(cue.actorId);
                AudioSource source = actorSource != null ? actorSource : audioSource;
                if (source != null && sound?.clip != null) source.PlayOneShot(sound.clip);
            }
            else if (cue.kind == FlintCinematicCueKind.Animation || cue.kind == FlintCinematicCueKind.Parameter)
                Performance.Dispatch(cue, lateSeconds);
            CueReached?.Invoke(cue);
        }

        private void CaptureCamera()
        {
            capturedCamera = targetCamera;
            originalPosition = targetCamera.transform.position;
            originalRotation = targetCamera.transform.rotation;
            originalFov = targetCamera.fieldOfView;
            originalAspect = targetCamera.aspect;
            // Unity derives aspect from the viewport until a script assigns it; remember which case applies
            // so restoring never pins a resolution-dependent value.
            Rect pixels = targetCamera.pixelRect;
            originalAspectAutomatic = pixels.height > 0f && Mathf.Abs(originalAspect - pixels.width / pixels.height) < 0.001f;
            originalOrthographic = targetCamera.orthographic;
            originalPhysical = targetCamera.usePhysicalProperties;
            originalRect = targetCamera.rect;
            originalLensShift = targetCamera.lensShift;
            originalSensorSize = targetCamera.sensorSize;
            originalFocalLength = targetCamera.focalLength;
            cameraCaptured = true;
        }

        private void End(FlintCinematicEndReason reason)
        {
            IsPlaying = false;
            IsPaused = false;
            CurrentShotIndex = -1;
            playbackVersion++;
            if (cameraCaptured && capturedCamera != null)
            {
                // The letterbox viewport and sequence aspect are presentation overrides. Undo them on every exit
                // so gameplay never resumes in a shrunken or stretched view, even without restoreCameraOnStop.
                capturedCamera.rect = originalRect;
                if (originalAspectAutomatic) capturedCamera.ResetAspect();
                else capturedCamera.aspect = originalAspect;
            }
            if (restoreCameraOnStop && cameraCaptured && capturedCamera != null)
            {
                capturedCamera.transform.SetPositionAndRotation(originalPosition, originalRotation);
                capturedCamera.orthographic = originalOrthographic;
                capturedCamera.usePhysicalProperties = false;
                capturedCamera.fieldOfView = originalFov;
                capturedCamera.sensorSize = originalSensorSize;
                capturedCamera.lensShift = originalLensShift;
                capturedCamera.usePhysicalProperties = originalPhysical;
                if (originalPhysical) capturedCamera.focalLength = originalFocalLength;
            }
            cameraCaptured = false;
            capturedCamera = null;
            activeSequence = null;
            // Return root motion and remove look-at drivers before gameplay resumes; blocked actors stay on their marks.
            performance?.End();
            Ended?.Invoke(reason);
            if (reason == FlintCinematicEndReason.Completed || reason == FlintCinematicEndReason.Skipped) Completed?.Invoke();
        }

        private void OnGUI()
        {
            if (!IsPlaying || targetCamera == null || targetCamera.targetTexture != null) return;
            Color previous = GUI.color;
            int depth = GUI.depth;
            try
            {
                GUI.depth = -1000;
                if (letterbox)
                {
                    GUI.color = Color.black;
                    Rect r = targetCamera.rect;
                    Rect area = new Rect(originalRect.x * Screen.width, (1f - originalRect.yMax) * Screen.height,
                        originalRect.width * Screen.width, originalRect.height * Screen.height);
                    float left = r.x * Screen.width, top = (1f - r.yMax) * Screen.height;
                    GUI.DrawTexture(new Rect(area.x, area.y, area.width, top - area.y), Texture2D.whiteTexture);
                    GUI.DrawTexture(new Rect(area.x, (1f - r.y) * Screen.height, area.width, area.yMax - (1f - r.y) * Screen.height), Texture2D.whiteTexture);
                    GUI.DrawTexture(new Rect(area.x, top, left - area.x, r.height * Screen.height), Texture2D.whiteTexture);
                    GUI.DrawTexture(new Rect(r.xMax * Screen.width, top, area.xMax - r.xMax * Screen.width, r.height * Screen.height), Texture2D.whiteTexture);
                }
                if (drawFadeOverlay && CurrentSample.fadeOpacity > 0f)
                {
                    GUI.color = new Color(0f, 0f, 0f, CurrentSample.fadeOpacity);
                    Rect r = targetCamera.pixelRect;
                    GUI.DrawTexture(new Rect(r.x, Screen.height - r.yMax, r.width, r.height), Texture2D.whiteTexture);
                }
            }
            finally { GUI.color = previous; GUI.depth = depth; }
        }
    }
}
