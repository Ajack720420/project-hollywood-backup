using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Flint.WorldBuilder.Editor
{
    [Serializable]
    internal sealed class FlintCinematicJsonHeader
    {
        public string schema = string.Empty;
    }

    [Serializable]
    public sealed class FlintCinematicSpec
    {
        public string schema = string.Empty;
        public string sequenceId = string.Empty;
        public string displayName = string.Empty;
        public string dramaticPurpose = string.Empty;
        public string scenePath = string.Empty;
        public float aspectRatio = 16f / 9f;
        public int frameRate = 24;
        public bool skippable = true;
        public bool restoresPlayerControl = true;
        public float fadeOutSeconds;
        public List<FlintCinematicActor> actors = new List<FlintCinematicActor>();
        public List<FlintCinematicShotSpec> shots = new List<FlintCinematicShotSpec>();
        public List<FlintCinematicCueSpec> cues = new List<FlintCinematicCueSpec>();
    }

    [Serializable]
    public sealed class FlintCinematicShotSpec
    {
        public string id = string.Empty;
        public string label = string.Empty;
        public string beatId = string.Empty;
        public string intent = string.Empty;
        public string subjectActorId = string.Empty;
        public string partnerActorId = string.Empty;
        public string continuityGroup = string.Empty;
        public bool allowAxisCrossing;
        public bool framePartner;
        public float durationSeconds = 3f;
        public string shotSize = "Medium";
        public string transition = "Cut";
        public string ease = "EaseInOut";
        public string motion = "Linear";
        public string aim = "AuthoredRotation";
        public Vector3 cameraStartPosition;
        public Vector3 cameraStartEuler;
        public Vector3 cameraEndPosition;
        public Vector3 cameraEndEuler;
        public Vector3 bezierControl1;
        public Vector3 bezierControl2;
        public float orbitDegrees = 20f;
        public bool followSubject;
        public Vector3 subjectOffset;
        public float aimHeightNormalized = 0.52f;
        public Vector2 subjectViewport = new Vector2(0.5f, 0.5f);
        public float transitionSeconds = 0.4f;
        public float fieldOfView = 50f;
        public float endFieldOfView;
        public Vector3 subjectPosition;
        public float subjectHeight = 1.8f;
        public bool allowSubjectOcclusion;
        public bool handheld;
        public float handheldStrength = 0.15f;
        public string dialogue = string.Empty;
        public string audioCue = string.Empty;
    }

    [Serializable]
    public sealed class FlintCinematicCueSpec
    {
        public string id = string.Empty;
        public string shotId = string.Empty;
        public float timeSeconds;
        public float durationSeconds;
        public string kind = "Event";
        public string actorId = string.Empty;
        public string value = string.Empty;
        public string text = string.Empty;
        public int layer = -1;
        public float blendSeconds = 0.12f;
        public float offsetSeconds;
        public Vector3 position;
        public string targetActorId = string.Empty;
    }

    [Serializable]
    public sealed class FlintCinematicValidationIssue
    {
        public string path;
        public string detail;
    }

    [Serializable]
    public sealed class FlintCinematicValidationReport
    {
        public string schema = "flint-cinematic-validation.v1";
        public bool passed;
        public int errorCount;
        public string sequenceId;
        public List<FlintCinematicValidationIssue> errors = new List<FlintCinematicValidationIssue>();
    }

    /// <summary>Portable cinematic authoring contract. Enums use names so IDEs can complete and validate them.</summary>
    public static class FlintCinematicJson
    {
        public const string SchemaId = "flint-cinematic.spec.v1";

        public static string Export(FlintCinematicSequence sequence)
        {
            if (sequence == null) throw new ArgumentNullException(nameof(sequence));
            var spec = new FlintCinematicSpec
            {
                schema = SchemaId, sequenceId = sequence.sequenceId, displayName = sequence.displayName,
                dramaticPurpose = sequence.dramaticPurpose, scenePath = sequence.scenePath,
                aspectRatio = sequence.aspectRatio, frameRate = sequence.frameRate, skippable = sequence.skippable,
                restoresPlayerControl = sequence.restoresPlayerControl, fadeOutSeconds = sequence.fadeOutSeconds,
                actors = sequence.actors ?? new List<FlintCinematicActor>()
            };
            foreach (FlintCinematicShot shot in sequence.shots ?? new List<FlintCinematicShot>())
            {
                if (shot == null) { spec.shots.Add(null); continue; }
                spec.shots.Add(new FlintCinematicShotSpec
                {
                    id = shot.id, label = shot.label, beatId = shot.beatId, intent = shot.intent,
                    subjectActorId = shot.subjectActorId, partnerActorId = shot.partnerActorId,
                    continuityGroup = shot.continuityGroup, allowAxisCrossing = shot.allowAxisCrossing, framePartner = shot.framePartner,
                    durationSeconds = shot.durationSeconds, shotSize = shot.shotSize.ToString(), transition = shot.transition.ToString(),
                    ease = shot.ease.ToString(), motion = shot.motion.ToString(), aim = shot.aim.ToString(),
                    cameraStartPosition = shot.cameraStartPosition, cameraEndPosition = shot.cameraEndPosition,
                    cameraStartEuler = shot.cameraStartEuler, cameraEndEuler = shot.cameraEndEuler,
                    bezierControl1 = shot.bezierControl1, bezierControl2 = shot.bezierControl2, orbitDegrees = shot.orbitDegrees,
                    followSubject = shot.followSubject, subjectOffset = shot.subjectOffset, aimHeightNormalized = shot.aimHeightNormalized,
                    subjectViewport = shot.subjectViewport, transitionSeconds = shot.transitionSeconds,
                    fieldOfView = shot.fieldOfView, endFieldOfView = shot.endFieldOfView, subjectPosition = shot.subjectPosition,
                    subjectHeight = shot.subjectHeight, allowSubjectOcclusion = shot.allowSubjectOcclusion,
                    handheld = shot.handheld, handheldStrength = shot.handheldStrength, dialogue = shot.dialogue, audioCue = shot.audioCue
                });
            }
            foreach (FlintCinematicCue cue in sequence.cues ?? new List<FlintCinematicCue>())
                spec.cues.Add(cue == null ? null : new FlintCinematicCueSpec
                {
                    id = cue.id, shotId = cue.shotId, timeSeconds = cue.timeSeconds, durationSeconds = cue.durationSeconds,
                    kind = cue.kind.ToString(), actorId = cue.actorId, value = cue.value, text = cue.text,
                    layer = cue.layer, blendSeconds = cue.blendSeconds, offsetSeconds = cue.offsetSeconds,
                    position = cue.position, targetActorId = cue.targetActorId
                });
            return JsonUtility.ToJson(spec, true);
        }

        /// <summary>Caller owns and must destroy the returned temporary ScriptableObject.</summary>
        public static FlintCinematicSequence Parse(string json)
        {
            if (string.IsNullOrWhiteSpace(json) || !json.TrimStart().StartsWith("{", StringComparison.Ordinal))
                throw new InvalidDataException("Cinematic JSON must be an object.");
            FlintCinematicJsonHeader header = JsonUtility.FromJson<FlintCinematicJsonHeader>(json);
            if (header == null) throw new InvalidDataException("Cinematic JSON is empty.");
            var sequence = ScriptableObject.CreateInstance<FlintCinematicSequence>();
            try
            {
                // Accept the original numeric-enum exports for existing projects.
                if (string.IsNullOrEmpty(header.schema))
                {
                    JsonUtility.FromJsonOverwrite(json, sequence);
                    return sequence;
                }
                if (header.schema != SchemaId) throw new InvalidDataException("Unsupported cinematic schema '" + header.schema + "'.");
                FlintCinematicSpec spec = JsonUtility.FromJson<FlintCinematicSpec>(json);
                sequence.sequenceId = spec.sequenceId;
                sequence.displayName = spec.displayName;
                sequence.dramaticPurpose = spec.dramaticPurpose;
                sequence.scenePath = spec.scenePath;
                sequence.aspectRatio = spec.aspectRatio;
                sequence.frameRate = spec.frameRate;
                sequence.skippable = spec.skippable;
                sequence.restoresPlayerControl = spec.restoresPlayerControl;
                sequence.fadeOutSeconds = spec.fadeOutSeconds;
                sequence.actors = spec.actors ?? new List<FlintCinematicActor>();
                foreach (FlintCinematicShotSpec shot in spec.shots ?? new List<FlintCinematicShotSpec>())
                {
                    if (shot == null) { sequence.shots.Add(null); continue; }
                    sequence.shots.Add(new FlintCinematicShot
                    {
                        id = shot.id, label = shot.label, beatId = shot.beatId, intent = shot.intent,
                        subjectActorId = shot.subjectActorId, partnerActorId = shot.partnerActorId,
                        continuityGroup = shot.continuityGroup, allowAxisCrossing = shot.allowAxisCrossing, framePartner = shot.framePartner,
                        durationSeconds = shot.durationSeconds, shotSize = EnumValue<FlintCinematicShotSize>(shot.shotSize, shot.id + ".shotSize"),
                        transition = EnumValue<FlintCinematicTransition>(shot.transition, shot.id + ".transition"),
                        ease = EnumValue<FlintCinematicEase>(shot.ease, shot.id + ".ease"),
                        motion = EnumValue<FlintCinematicMotion>(shot.motion, shot.id + ".motion"),
                        aim = EnumValue<FlintCinematicAim>(shot.aim, shot.id + ".aim"),
                        cameraStartPosition = shot.cameraStartPosition, cameraEndPosition = shot.cameraEndPosition,
                        cameraStartEuler = shot.cameraStartEuler, cameraEndEuler = shot.cameraEndEuler,
                        bezierControl1 = shot.bezierControl1, bezierControl2 = shot.bezierControl2, orbitDegrees = shot.orbitDegrees,
                        followSubject = shot.followSubject, subjectOffset = shot.subjectOffset, aimHeightNormalized = shot.aimHeightNormalized,
                        subjectViewport = shot.subjectViewport, transitionSeconds = shot.transitionSeconds,
                        fieldOfView = shot.fieldOfView, endFieldOfView = shot.endFieldOfView, subjectPosition = shot.subjectPosition,
                        subjectHeight = shot.subjectHeight, allowSubjectOcclusion = shot.allowSubjectOcclusion,
                        handheld = shot.handheld, handheldStrength = shot.handheldStrength, dialogue = shot.dialogue, audioCue = shot.audioCue
                    });
                }
                foreach (FlintCinematicCueSpec cue in spec.cues ?? new List<FlintCinematicCueSpec>())
                    sequence.cues.Add(cue == null ? null : new FlintCinematicCue
                    {
                        id = cue.id, shotId = cue.shotId, timeSeconds = cue.timeSeconds, durationSeconds = cue.durationSeconds,
                        kind = EnumValue<FlintCinematicCueKind>(cue.kind, cue.id + ".kind"), actorId = cue.actorId, value = cue.value, text = cue.text,
                        layer = cue.layer, blendSeconds = cue.blendSeconds, offsetSeconds = cue.offsetSeconds,
                        position = cue.position, targetActorId = cue.targetActorId
                    });
                return sequence;
            }
            catch { UnityEngine.Object.DestroyImmediate(sequence); throw; }
        }

        public static FlintCinematicValidationReport Validate(FlintCinematicSequence sequence)
        {
            var report = new FlintCinematicValidationReport { sequenceId = sequence != null ? sequence.sequenceId : string.Empty };
            if (sequence == null) { Issue(report, "sequence", "Sequence is missing."); return Finish(report); }
            if (string.IsNullOrWhiteSpace(sequence.sequenceId) || sequence.sequenceId.Length > 128) Issue(report, "sequenceId", "Assign a stable sequence id of 1–128 characters.");
            Range(report, "aspectRatio", sequence.aspectRatio, 0.1f, 8f);
            if (sequence.frameRate < 1 || sequence.frameRate > 120) Issue(report, "frameRate", "Use 1–120 frames per second.");
            if (sequence.shots == null || sequence.shots.Count == 0 || sequence.shots.Count > 512)
                Issue(report, "shots", "Author between 1 and 512 shots.");
            if ((sequence.actors?.Count ?? 0) > 256) Issue(report, "actors", "Use at most 256 actors.");
            if ((sequence.cues?.Count ?? 0) > 4096) Issue(report, "cues", "Use at most 4096 cues.");
            var actors = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < (sequence.actors?.Count ?? 0); i++)
            {
                FlintCinematicActor actor = sequence.actors[i];
                string path = "actors[" + i + "]";
                if (actor == null) { Issue(report, path, "Actor is null."); continue; }
                Id(report, actors, path + ".id", actor.id);
                Vector(report, path + ".position", actor.position);
                Vector(report, path + ".facingEuler", actor.facingEuler);
                Range(report, path + ".height", actor.height, 0.1f, 1000f);
            }
            var shots = new Dictionary<string, FlintCinematicShot>(StringComparer.OrdinalIgnoreCase);
            var shotIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < (sequence.shots?.Count ?? 0); i++)
            {
                FlintCinematicShot shot = sequence.shots[i];
                string path = "shots[" + i + "]";
                if (shot == null) { Issue(report, path, "Shot is null."); continue; }
                Id(report, shotIds, path + ".id", shot.id);
                if (!string.IsNullOrWhiteSpace(shot.id)) shots[shot.id] = shot;
                Reference(report, actors, path + ".subjectActorId", shot.subjectActorId);
                Reference(report, actors, path + ".partnerActorId", shot.partnerActorId);
                Range(report, path + ".durationSeconds", shot.durationSeconds, 0.1f, 600f);
                Range(report, path + ".fieldOfView", shot.fieldOfView, 1f, 170f);
                if (shot.endFieldOfView != 0f) Range(report, path + ".endFieldOfView", shot.endFieldOfView, 1f, 170f);
                Range(report, path + ".subjectHeight", shot.subjectHeight, 0.1f, 1000f);
                Range(report, path + ".aimHeightNormalized", shot.aimHeightNormalized, 0f, 1f);
                Range(report, path + ".subjectViewport.x", shot.subjectViewport.x, 0f, 1f);
                Range(report, path + ".subjectViewport.y", shot.subjectViewport.y, 0f, 1f);
                Range(report, path + ".transitionSeconds", shot.transitionSeconds, 0f, 600f);
                Range(report, path + ".orbitDegrees", shot.orbitDegrees, -720f, 720f);
                Range(report, path + ".handheldStrength", shot.handheldStrength, 0f, 2f);
                Vector(report, path + ".cameraStartPosition", shot.cameraStartPosition);
                Vector(report, path + ".cameraEndPosition", shot.cameraEndPosition);
                Vector(report, path + ".cameraStartEuler", shot.cameraStartEuler);
                Vector(report, path + ".cameraEndEuler", shot.cameraEndEuler);
                Vector(report, path + ".subjectPosition", shot.subjectPosition);
                Vector(report, path + ".subjectOffset", shot.subjectOffset);
                Vector(report, path + ".bezierControl1", shot.bezierControl1);
                Vector(report, path + ".bezierControl2", shot.bezierControl2);
                Defined(report, path + ".shotSize", shot.shotSize);
                Defined(report, path + ".transition", shot.transition);
                Defined(report, path + ".ease", shot.ease);
                Defined(report, path + ".motion", shot.motion);
                Defined(report, path + ".aim", shot.aim);
            }
            float total = FlintCinematicEvaluation.Duration(sequence);
            Range(report, "fadeOutSeconds", sequence.fadeOutSeconds, 0f, Mathf.Max(0f, total));
            var cues = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < (sequence.cues?.Count ?? 0); i++)
            {
                FlintCinematicCue cue = sequence.cues[i];
                string path = "cues[" + i + "]";
                if (cue == null) { Issue(report, path, "Cue is null."); continue; }
                Id(report, cues, path + ".id", cue.id);
                Reference(report, actors, path + ".actorId", cue.actorId);
                Defined(report, path + ".kind", cue.kind);
                bool global = string.IsNullOrEmpty(cue.shotId);
                float limit = total;
                if (!global)
                {
                    if (shots.TryGetValue(cue.shotId, out FlintCinematicShot shot)) limit = shot.durationSeconds;
                    else Issue(report, path + ".shotId", "Unknown shot '" + cue.shotId + "'.");
                }
                Range(report, path + ".timeSeconds", cue.timeSeconds, 0f, limit);
                Range(report, path + ".durationSeconds", cue.durationSeconds, 0f, Mathf.Max(0f, total - FlintCinematicEvaluation.CueTime(sequence, cue)));
                Reference(report, actors, path + ".targetActorId", cue.targetActorId);
                Range(report, path + ".blendSeconds", cue.blendSeconds, 0f, 10f);
                Range(report, path + ".offsetSeconds", cue.offsetSeconds, 0f, 600f);
                Vector(report, path + ".position", cue.position);
                if (cue.layer < -1 || cue.layer > 63) Issue(report, path + ".layer", "Use -1 to find the state's layer, or a layer index.");
                foreach ((string field, string detail) in CueRequirements(cue.kind, cue.actorId, cue.value, cue.text))
                    Issue(report, path + field, detail);
            }
            return Finish(report);
        }

        /// <summary>Fields each cue kind needs; shared by plan and brief validation.</summary>
        internal static IEnumerable<(string field, string detail)> CueRequirements(FlintCinematicCueKind kind, string actorId, string value, string text)
        {
            bool needsActor = kind == FlintCinematicCueKind.Animation || kind == FlintCinematicCueKind.Parameter
                || kind == FlintCinematicCueKind.Move || kind == FlintCinematicCueKind.LookAt;
            if (needsActor && string.IsNullOrWhiteSpace(actorId))
                yield return (".actorId", kind + " cues need the actor they drive.");
            switch (kind)
            {
                case FlintCinematicCueKind.Dialogue:
                    if (string.IsNullOrWhiteSpace(text)) yield return (".text", "Dialogue needs text.");
                    break;
                case FlintCinematicCueKind.Event:
                case FlintCinematicCueKind.Audio:
                    if (string.IsNullOrWhiteSpace(value)) yield return (".value", "Name the event or audio binding key.");
                    break;
                case FlintCinematicCueKind.Animation:
                    if (string.IsNullOrWhiteSpace(value)) yield return (".value", "Name the Animator state, such as Draw or \"Upper Body.Draw\"; `cinematic animations` lists them.");
                    break;
                case FlintCinematicCueKind.Parameter:
                    if (!FlintCinematicAnimation.TryParseParameter(value, out _, out _))
                        yield return (".value", "Use a trigger name or Name=value, such as Armed=true or Speed=1.5.");
                    break;
            }
        }

        internal static T EnumValue<T>(string value, string path) where T : struct
        {
            if (string.IsNullOrEmpty(value) || !Enum.GetNames(typeof(T)).Any(name => string.Equals(name, value, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException(path + ": expected " + string.Join("|", Enum.GetNames(typeof(T))) + "; got '" + value + "'.");
            return (T)Enum.Parse(typeof(T), value, true);
        }

        internal static void Id(FlintCinematicValidationReport report, HashSet<string> ids, string path, string id)
        {
            if (string.IsNullOrWhiteSpace(id) || id.Length > 128 || !ids.Add(id)) Issue(report, path, "Use a unique id of 1–128 characters (case-insensitive).");
        }
        private static void Reference(FlintCinematicValidationReport report, HashSet<string> ids, string path, string id)
        {
            if (!string.IsNullOrEmpty(id) && !ids.Contains(id)) Issue(report, path, "Unknown actor '" + id + "'.");
        }
        private static void Defined<T>(FlintCinematicValidationReport report, string path, T value) where T : struct
        {
            if (!Enum.IsDefined(typeof(T), value)) Issue(report, path, "Enum value is invalid.");
        }
        internal static void Vector(FlintCinematicValidationReport report, string path, Vector3 value)
        {
            if (!FlintCinematicEvaluation.IsFinite(value)) Issue(report, path, "Use finite coordinates.");
        }
        internal static void Range(FlintCinematicValidationReport report, string path, float value, float min, float max)
        {
            if (!FlintCinematicEvaluation.IsFinite(value) || value < min || value > max) Issue(report, path, "Use a finite value between " + min + " and " + max + ".");
        }
        internal static void Issue(FlintCinematicValidationReport report, string path, string detail)
        {
            report.errors.Add(new FlintCinematicValidationIssue { path = path, detail = detail });
        }
        internal static FlintCinematicValidationReport Finish(FlintCinematicValidationReport report)
        {
            report.errorCount = report.errors.Count;
            report.passed = report.errorCount == 0;
            return report;
        }
    }
}
