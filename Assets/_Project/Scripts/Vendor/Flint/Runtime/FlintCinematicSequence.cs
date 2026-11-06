using System;
using System.Collections.Generic;
using UnityEngine;

namespace Flint.WorldBuilder
{
    public enum FlintCinematicTransition { Cut, Dissolve, FadeToBlack, MatchCut }
    public enum FlintCinematicEase { Linear, EaseIn, EaseOut, EaseInOut }
    public enum FlintCinematicShotSize { ExtremeWide, Wide, Medium, CloseUp, ExtremeCloseUp, Insert }
    public enum FlintCinematicMotion { Linear, Bezier, Orbit }
    public enum FlintCinematicAim { AuthoredRotation, LookAtSubject }
    // Append new kinds at the end: older numeric-enum exports store these values.
    public enum FlintCinematicCueKind { Event, Dialogue, Audio, Animation, Parameter, Move, LookAt }
    public enum FlintCinematicEndReason { Completed, Skipped, Stopped, Disabled }

    [Serializable]
    public sealed class FlintCinematicActor
    {
        public string id = string.Empty;
        public string sceneObjectPath = string.Empty;
        public Vector3 position;
        public Vector3 facingEuler;
        [Min(0.1f)] public float height = 1.8f;
    }

    [Serializable]
    public sealed class FlintCinematicCue
    {
        public string id = string.Empty;
        // Empty shotId makes timeSeconds relative to the sequence; otherwise it is shot-local.
        public string shotId = string.Empty;
        [Min(0f)] public float timeSeconds;
        [Min(0f)] public float durationSeconds;
        public FlintCinematicCueKind kind;
        public string actorId = string.Empty;
        // Event name, audio binding key, Animator state ("Draw" or "Upper Body.Draw"), or parameter ("Armed=true", "Draw" for a trigger).
        public string value = string.Empty;
        [TextArea] public string text = string.Empty;
        [Tooltip("Animation: Animator layer index, or -1 to use the layer that contains the state.")]
        public int layer = -1;
        [Tooltip("Animation: crossfade seconds. LookAt: seconds to blend the look in and out.")]
        [Min(0f)] public float blendSeconds = 0.12f;
        [Tooltip("Animation: seconds into the state to start from, for syncing a clip to the cut.")]
        [Min(0f)] public float offsetSeconds;
        [Tooltip("Move: world position the actor walks to over durationSeconds (0 snaps).")]
        public Vector3 position;
        [Tooltip("Move: actor to face on arrival. LookAt: actor to look at; empty releases the look.")]
        public string targetActorId = string.Empty;
    }

    [Serializable]
    public sealed class FlintCinematicShot
    {
        public string id = string.Empty;
        public string label = string.Empty;
        public string beatId = string.Empty;
        [TextArea] public string intent = string.Empty;
        public string subjectActorId = string.Empty;
        public string partnerActorId = string.Empty;
        public string continuityGroup = string.Empty;
        public bool allowAxisCrossing;
        [Tooltip("Aim and follow the midpoint between the subject and partner, keeping a two-shot balanced as either moves.")]
        public bool framePartner;
        [Min(0.1f)] public float durationSeconds = 3f;
        public FlintCinematicShotSize shotSize = FlintCinematicShotSize.Medium;
        public FlintCinematicTransition transition;
        public FlintCinematicEase ease = FlintCinematicEase.EaseInOut;
        public FlintCinematicMotion motion;
        public FlintCinematicAim aim;
        public Vector3 bezierControl1;
        public Vector3 bezierControl2;
        public float orbitDegrees = 20f;
        public bool followSubject;
        public Vector3 subjectOffset;
        [Range(0f, 1f)] public float aimHeightNormalized = 0.52f;
        public Vector2 subjectViewport = new Vector2(0.5f, 0.5f);
        [Min(0f)] public float transitionSeconds = 0.4f;
        public Vector3 cameraStartPosition;
        public Vector3 cameraStartEuler;
        public Vector3 cameraEndPosition;
        public Vector3 cameraEndEuler;
        [Range(1f, 170f)] public float fieldOfView = 50f;
        [Tooltip("Zero keeps the starting FOV; otherwise the lens animates to this vertical FOV.")]
        public float endFieldOfView;
        public Vector3 subjectPosition;
        [Min(0.1f)] public float subjectHeight = 1.8f;
        public bool allowSubjectOcclusion;
        public bool handheld;
        [Range(0f, 2f)] public float handheldStrength = 0.15f;
        [TextArea] public string dialogue = string.Empty;
        public string audioCue = string.Empty;
    }

    [FlintInspectorInfoBox(
        "Author shots and timed cues here, or import a director plan from your IDE. Use the Director window to scrub, frame, and inspect the same camera motion used at runtime.")]
    [CreateAssetMenu(fileName = "FlintCinematic", menuName = "Flint/Cinematic Sequence", order = 50)]
    public sealed class FlintCinematicSequence : ScriptableObject
    {
        public string sequenceId = "cinematic-id";
        public string displayName = "New Cinematic";
        [TextArea] public string dramaticPurpose = string.Empty;
        public string scenePath = string.Empty;
        [Min(0.1f)] public float aspectRatio = 16f / 9f;
        [Range(1, 120)] public int frameRate = 24;
        public bool skippable = true;
        public bool restoresPlayerControl = true;
        [Tooltip("Fades the final shot to black over these seconds; zero ends on a cut.")]
        [Min(0f)] public float fadeOutSeconds;
        public List<FlintCinematicShot> shots = new List<FlintCinematicShot>();
        public List<FlintCinematicActor> actors = new List<FlintCinematicActor>();
        public List<FlintCinematicCue> cues = new List<FlintCinematicCue>();
    }

    /// <summary>Optional bridge from a project's existing cinematic format into Flint's neutral sequence.</summary>
    public abstract class FlintCinematicAdapter : ScriptableObject
    {
        public abstract IReadOnlyList<string> ListSequenceIds();
        public abstract bool TryCreateSequence(string sequenceId, out FlintCinematicSequence sequence, out string error);
    }

}
