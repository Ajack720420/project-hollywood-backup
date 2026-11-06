using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Flint.WorldBuilder.Editor
{
    public enum FlintCinematicCoverage { Establishing, TwoShot, OverShoulder, Single, Reaction, Insert }
    public enum FlintCinematicDirection { Static, PushIn, PullBack, Arc, Track }
    public enum FlintCinematicCameraAngle { Eye, Low, High }

    [Serializable]
    public sealed class FlintCinematicDirectorCue
    {
        // Optional stable id; empty ids become "<beat>-cue-<n>".
        public string id = string.Empty;
        public string kind = "Event";
        public string actorId = string.Empty;
        // Event name, audio binding key, Animator state, or parameter (Armed=true, or a trigger name); dialogue uses text.
        public string value = string.Empty;
        public string text = string.Empty;
        // Seconds from the start of the beat's shot.
        public float atSeconds;
        // Zero gives dialogue its reading time. Move: walking seconds (0 snaps). LookAt: hold seconds (0 holds).
        public float durationSeconds;
        // Animation: Animator layer (-1 finds the state's layer), crossfade seconds, and seconds into the state.
        public int layer = -1;
        public float blendSeconds = 0.12f;
        public float offsetSeconds;
        // Move: world destination. Move and LookAt: the actor to face on arrival or to look at.
        public Vector3 position;
        public string targetActorId = string.Empty;
    }

    [Serializable]
    public sealed class FlintCinematicDirectorBeat
    {
        public string id = string.Empty;
        public string intent = string.Empty;
        public string subjectActorId = string.Empty;
        public string partnerActorId = string.Empty;
        public string coverage = "Single";
        public string movement = "Static";
        public float durationSeconds = 3f;
        // Zero chooses a lens appropriate to the coverage; explicit values are full-frame millimetres.
        public float lensMm;
        public string dialogue = string.Empty;
        public string audioCue = string.Empty;
        // Eye keeps the lens at the subject's eyeline; Low looks up at power, High looks down on vulnerability.
        public string angle = "Eye";
        public bool handheld;
        // Transition into this beat's shot. FadeToBlack on the first beat fades in from black.
        public string transition = "Cut";
        public float transitionSeconds = 0.4f;
        public List<FlintCinematicDirectorCue> cues = new List<FlintCinematicDirectorCue>();
    }

    [Serializable]
    public sealed class FlintCinematicDirectorBrief
    {
        public string schema = "flint-cinematic.brief.v1";
        public string sequenceId = "confrontation";
        public string displayName = "The Confrontation";
        public string dramaticPurpose = "A confident arrival turns into a dangerous revelation.";
        public string scenePath = string.Empty;
        public float aspectRatio = 2.39f;
        public int frameRate = 24;
        // Every camera remains on this side of the actors' action axis unless the plan is edited explicitly.
        public int cameraSide = 1;
        public Vector3 stageForward = Vector3.forward;
        // Fades the final shot to black over these seconds; zero ends on a cut.
        public float fadeOutSeconds;
        public List<FlintCinematicActor> actors = new List<FlintCinematicActor>();
        public List<FlintCinematicDirectorBeat> beats = new List<FlintCinematicDirectorBeat>();
    }

    /// <summary>Converts explicit staging and dramatic beats into editable, motivated coverage.</summary>
    public static class FlintCinematicDirector
    {
        public const string BriefSchemaId = "flint-cinematic.brief.v1";

        public static FlintCinematicDirectorBrief Template()
        {
            FlintCinematicDirectorBeat arrival = Beat("arrival", "Establish the location and the distance between the characters.", "lead", "rival", "Establishing", "PushIn", 4f);
            arrival.transition = "FadeToBlack";
            arrival.transitionSeconds = 1f;
            return new FlintCinematicDirectorBrief
            {
                fadeOutSeconds = 1f,
                actors = new List<FlintCinematicActor>
                {
                    new FlintCinematicActor { id = "lead", position = new Vector3(-1.5f, 0f, 0f), facingEuler = new Vector3(0f, 90f, 0f) },
                    new FlintCinematicActor { id = "rival", position = new Vector3(1.5f, 0f, 0f), facingEuler = new Vector3(0f, -90f, 0f) }
                },
                beats = new List<FlintCinematicDirectorBeat>
                {
                    arrival,
                    Beat("challenge", "Give both characters space before the threat.", "lead", "rival", "TwoShot", "Static", 3f),
                    new FlintCinematicDirectorBeat { id = "reveal", intent = "The rival reveals information that changes the scene.",
                        subjectActorId = "rival", partnerActorId = "lead", coverage = "OverShoulder", movement = "PushIn",
                        durationSeconds = 4f, dialogue = "You should never have come back." },
                    Beat("reaction", "Hold on the lead processing the revelation.", "lead", "rival", "Reaction", "Static", 2.5f),
                    Beat("decision", "A restrained arc makes the lead's decision feel irreversible.", "lead", "rival", "Single", "Arc", 3.5f)
                }
            };
        }

        /// <summary>Checks a brief and reports every problem with its JSON path, without planning.</summary>
        public static FlintCinematicValidationReport ValidateBrief(FlintCinematicDirectorBrief brief)
        {
            var report = new FlintCinematicValidationReport { sequenceId = brief?.sequenceId ?? string.Empty };
            if (brief == null) { FlintCinematicJson.Issue(report, "brief", "Brief is missing."); return FlintCinematicJson.Finish(report); }
            if (brief.schema != BriefSchemaId) FlintCinematicJson.Issue(report, "schema", "Expected " + BriefSchemaId + ".");
            if (string.IsNullOrWhiteSpace(brief.sequenceId) || brief.sequenceId.Length > 128) FlintCinematicJson.Issue(report, "sequenceId", "Assign a stable sequence id of 1–128 characters.");
            FlintCinematicJson.Range(report, "aspectRatio", brief.aspectRatio, 0.1f, 8f);
            if (brief.frameRate < 1 || brief.frameRate > 120) FlintCinematicJson.Issue(report, "frameRate", "Use 1–120 frames per second.");
            if (brief.cameraSide != -1 && brief.cameraSide != 1) FlintCinematicJson.Issue(report, "cameraSide", "Use 1 or -1 to pick the side of the action axis.");
            if (!FlintCinematicEvaluation.IsFinite(brief.stageForward) || new Vector3(brief.stageForward.x, 0f, brief.stageForward.z).sqrMagnitude < 0.001f)
                FlintCinematicJson.Issue(report, "stageForward", "Use a finite direction with a horizontal component.");
            FlintCinematicJson.Range(report, "fadeOutSeconds", brief.fadeOutSeconds, 0f, 60f);

            var actors = new Dictionary<string, FlintCinematicActor>(StringComparer.OrdinalIgnoreCase);
            if (brief.actors == null || brief.actors.Count == 0 || brief.actors.Count > 256) FlintCinematicJson.Issue(report, "actors", "Stage 1–256 actors.");
            var actorIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < (brief.actors?.Count ?? 0); i++)
            {
                FlintCinematicActor actor = brief.actors[i];
                string path = "actors[" + i + "]";
                if (actor == null) { FlintCinematicJson.Issue(report, path, "Actor is null."); continue; }
                FlintCinematicJson.Id(report, actorIds, path + ".id", actor.id);
                FlintCinematicJson.Vector(report, path + ".position", actor.position);
                FlintCinematicJson.Vector(report, path + ".facingEuler", actor.facingEuler);
                FlintCinematicJson.Range(report, path + ".height", actor.height, 0.1f, 1000f);
                if (!string.IsNullOrWhiteSpace(actor.id) && !actors.ContainsKey(actor.id)) actors[actor.id] = actor;
            }

            if (brief.beats == null || brief.beats.Count == 0 || brief.beats.Count > 512) FlintCinematicJson.Issue(report, "beats", "Direct 1–512 beats.");
            var beatIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var cueIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < (brief.beats?.Count ?? 0); i++)
            {
                FlintCinematicDirectorBeat beat = brief.beats[i];
                string path = "beats[" + i + "]";
                if (beat == null) { FlintCinematicJson.Issue(report, path, "Beat is null."); continue; }
                // Beat ids become shot ids and prefix generated cue ids.
                FlintCinematicJson.Id(report, beatIds, path + ".id", beat.id);
                actors.TryGetValue(beat.subjectActorId ?? string.Empty, out FlintCinematicActor subject);
                actors.TryGetValue(beat.partnerActorId ?? string.Empty, out FlintCinematicActor partner);
                if (subject == null) FlintCinematicJson.Issue(report, path + ".subjectActorId", "Refer to a staged actor id; got '" + beat.subjectActorId + "'.");
                if (!string.IsNullOrEmpty(beat.partnerActorId) && partner == null) FlintCinematicJson.Issue(report, path + ".partnerActorId", "Unknown actor '" + beat.partnerActorId + "'.");
                if (subject != null && partner != null)
                {
                    Vector3 axis = partner.position - subject.position;
                    if (subject == partner) FlintCinematicJson.Issue(report, path + ".partnerActorId", "Subject and partner must differ.");
                    else if (new Vector2(axis.x, axis.z).sqrMagnitude < 0.01f)
                        FlintCinematicJson.Issue(report, path + ".partnerActorId", "Stage the subject and partner at least 0.1 m apart horizontally.");
                }
                bool durationValid = FlintCinematicEvaluation.IsFinite(beat.durationSeconds) && beat.durationSeconds >= 0.1f && beat.durationSeconds <= 600f;
                FlintCinematicJson.Range(report, path + ".durationSeconds", beat.durationSeconds, 0.1f, 600f);
                if (!FlintCinematicEvaluation.IsFinite(beat.lensMm) || (beat.lensMm != 0f && (beat.lensMm < 12f || beat.lensMm > 200f)))
                    FlintCinematicJson.Issue(report, path + ".lensMm", "Use 0 (automatic) or 12–200 mm.");
                bool coverageKnown = TryName(report, path + ".coverage", beat.coverage, out FlintCinematicCoverage coverage);
                TryName(report, path + ".movement", beat.movement, out FlintCinematicDirection _);
                TryName(report, path + ".angle", beat.angle, out FlintCinematicCameraAngle _);
                TryName(report, path + ".transition", beat.transition, out FlintCinematicTransition _);
                FlintCinematicJson.Range(report, path + ".transitionSeconds", beat.transitionSeconds, 0f, 10f);
                if (coverageKnown && partner == null && (coverage == FlintCinematicCoverage.TwoShot || coverage == FlintCinematicCoverage.OverShoulder))
                    FlintCinematicJson.Issue(report, path + ".partnerActorId", coverage + " coverage needs a partner actor.");
                if (!string.IsNullOrWhiteSpace(beat.id))
                {
                    if (!string.IsNullOrWhiteSpace(beat.dialogue)) cueIds.Add(beat.id + "-dialogue");
                    if (!string.IsNullOrWhiteSpace(beat.audioCue)) cueIds.Add(beat.id + "-audio");
                }
                float planned = durationValid ? PlannedDuration(beat) : float.PositiveInfinity;
                for (int j = 0; j < (beat.cues?.Count ?? 0); j++)
                {
                    FlintCinematicDirectorCue cue = beat.cues[j];
                    string cuePath = path + ".cues[" + j + "]";
                    if (cue == null) { FlintCinematicJson.Issue(report, cuePath, "Cue is null."); continue; }
                    FlintCinematicJson.Id(report, cueIds, cuePath + ".id", CueId(beat, cue, j));
                    bool kindKnown = TryName(report, cuePath + ".kind", cue.kind, out FlintCinematicCueKind kind);
                    if (!string.IsNullOrEmpty(cue.actorId) && !actors.ContainsKey(cue.actorId))
                        FlintCinematicJson.Issue(report, cuePath + ".actorId", "Unknown actor '" + cue.actorId + "'.");
                    if (!string.IsNullOrEmpty(cue.targetActorId) && !actors.ContainsKey(cue.targetActorId))
                        FlintCinematicJson.Issue(report, cuePath + ".targetActorId", "Unknown actor '" + cue.targetActorId + "'.");
                    FlintCinematicJson.Range(report, cuePath + ".atSeconds", cue.atSeconds, 0f, 600f);
                    FlintCinematicJson.Range(report, cuePath + ".durationSeconds", cue.durationSeconds, 0f, 600f);
                    FlintCinematicJson.Range(report, cuePath + ".blendSeconds", cue.blendSeconds, 0f, 10f);
                    FlintCinematicJson.Range(report, cuePath + ".offsetSeconds", cue.offsetSeconds, 0f, 600f);
                    FlintCinematicJson.Vector(report, cuePath + ".position", cue.position);
                    if (cue.layer < -1 || cue.layer > 63) FlintCinematicJson.Issue(report, cuePath + ".layer", "Use -1 to find the state's layer, or a layer index.");
                    if (kindKnown)
                        foreach ((string field, string detail) in FlintCinematicJson.CueRequirements(kind, cue.actorId, cue.value, cue.text))
                            FlintCinematicJson.Issue(report, cuePath + field, detail);
                    if (kindKnown && kind != FlintCinematicCueKind.Dialogue && FlintCinematicEvaluation.IsFinite(cue.atSeconds) && cue.atSeconds > planned)
                        FlintCinematicJson.Issue(report, cuePath + ".atSeconds", "Starts after this beat's shot ends at " + planned.ToString("0.##") + " s; lengthen the beat or move the cue to a later beat.");
                }
            }
            return FlintCinematicJson.Finish(report);
        }

        public static FlintCinematicSequence Plan(FlintCinematicDirectorBrief brief)
        {
            FlintCinematicValidationReport report = ValidateBrief(brief);
            if (!report.passed) throw new InvalidDataException(string.Join("\n", report.errors.Select(issue => issue.path + ": " + issue.detail)));
            var sequence = ScriptableObject.CreateInstance<FlintCinematicSequence>();
            try
            {
                sequence.sequenceId = brief.sequenceId;
                sequence.displayName = brief.displayName;
                sequence.dramaticPurpose = brief.dramaticPurpose;
                sequence.scenePath = brief.scenePath;
                sequence.aspectRatio = brief.aspectRatio;
                sequence.frameRate = brief.frameRate;
                sequence.fadeOutSeconds = brief.fadeOutSeconds;
                // Copy staging: changes to a returned plan must never mutate the caller's brief.
                sequence.actors = brief.actors.Select(actor => new FlintCinematicActor
                { id = actor.id, position = actor.position, facingEuler = actor.facingEuler, height = actor.height, sceneObjectPath = actor.sceneObjectPath }).ToList();
                foreach (FlintCinematicDirectorBeat beat in brief.beats)
                {
                    // Frame each beat where its actors stand once earlier Move cues have played.
                    float beatStart = FlintCinematicEvaluation.Duration(sequence);
                    FlintCinematicActor subject = StagedAt(sequence, beat.subjectActorId, beatStart);
                    FlintCinematicActor partner = StagedAt(sequence, beat.partnerActorId, beatStart);
                    FlintCinematicShot shot = CreateShot(sequence, brief, beat, subject, partner,
                        FlintCinematicJson.EnumValue<FlintCinematicCoverage>(beat.coverage, beat.id + ".coverage"),
                        FlintCinematicJson.EnumValue<FlintCinematicDirection>(beat.movement, beat.id + ".movement"),
                        FlintCinematicJson.EnumValue<FlintCinematicCameraAngle>(beat.angle, beat.id + ".angle"));
                    shot.transition = FlintCinematicJson.EnumValue<FlintCinematicTransition>(beat.transition, beat.id + ".transition");
                    shot.transitionSeconds = beat.transitionSeconds;
                    shot.handheld = beat.handheld;
                    sequence.shots.Add(shot);
                    if (!string.IsNullOrWhiteSpace(beat.dialogue))
                        sequence.cues.Add(new FlintCinematicCue { id = beat.id + "-dialogue", shotId = beat.id,
                            timeSeconds = 0.25f, durationSeconds = Mathf.Min(shot.durationSeconds - 0.25f, ReadingSeconds(beat.dialogue)),
                            kind = FlintCinematicCueKind.Dialogue, actorId = subject.id, text = beat.dialogue });
                    if (!string.IsNullOrWhiteSpace(beat.audioCue))
                        sequence.cues.Add(new FlintCinematicCue { id = beat.id + "-audio", shotId = beat.id,
                            kind = FlintCinematicCueKind.Audio, actorId = subject.id, value = beat.audioCue });
                    for (int j = 0; j < (beat.cues?.Count ?? 0); j++)
                    {
                        FlintCinematicDirectorCue cue = beat.cues[j];
                        FlintCinematicCueKind kind = FlintCinematicJson.EnumValue<FlintCinematicCueKind>(cue.kind, beat.id + ".cues[" + j + "].kind");
                        sequence.cues.Add(new FlintCinematicCue { id = CueId(beat, cue, j), shotId = beat.id, kind = kind,
                            timeSeconds = cue.atSeconds, durationSeconds = CueSpan(cue, kind), actorId = cue.actorId, value = cue.value, text = cue.text,
                            layer = cue.layer, blendSeconds = cue.blendSeconds, offsetSeconds = cue.offsetSeconds,
                            position = cue.position, targetActorId = cue.targetActorId });
                    }
                    // Label after the beat's own blocking is in place, since a walking subject changes the framing.
                    if (shot.shotSize != FlintCinematicShotSize.Insert) shot.shotSize = SizeFor(MeasuredFraming(sequence, sequence.shots.Count - 1));
                }
                FlintCinematicValidationReport validation = FlintCinematicJson.Validate(sequence);
                if (!validation.passed) throw new InvalidDataException(string.Join("\n", validation.errors.Select(issue => issue.path + ": " + issue.detail)));
                return sequence;
            }
            catch { UnityEngine.Object.DestroyImmediate(sequence); throw; }
        }

        /// <summary>An actor as staged at a sequence time, after the plan's Move cues so far.</summary>
        private static FlintCinematicActor StagedAt(FlintCinematicSequence sequence, string actorId, float seconds)
        {
            FlintCinematicActor actor = FlintCinematicEvaluation.FindActor(sequence, actorId);
            if (actor == null || !FlintCinematicEvaluation.HasBlocking(sequence, actor.id)) return actor;
            FlintCinematicEvaluation.ActorPose(sequence, actor, seconds, out Vector3 position, out Quaternion rotation);
            return new FlintCinematicActor { id = actor.id, sceneObjectPath = actor.sceneObjectPath, height = actor.height,
                position = position, facingEuler = rotation.eulerAngles };
        }

        /// <summary>The beat's shot length after holds for its dialogue line and dialogue cues.</summary>
        internal static float PlannedDuration(FlintCinematicDirectorBeat beat)
        {
            float duration = Mathf.Max(beat.durationSeconds, string.IsNullOrWhiteSpace(beat.dialogue) ? 0f : ReadingSeconds(beat.dialogue) + 0.65f);
            foreach (FlintCinematicDirectorCue cue in beat.cues ?? new List<FlintCinematicDirectorCue>())
                if (cue != null && string.Equals(cue.kind, nameof(FlintCinematicCueKind.Dialogue), StringComparison.OrdinalIgnoreCase)
                    && FlintCinematicEvaluation.IsFinite(cue.atSeconds) && FlintCinematicEvaluation.IsFinite(cue.durationSeconds))
                    duration = Mathf.Max(duration, cue.atSeconds + CueSpan(cue, FlintCinematicCueKind.Dialogue) + 0.4f);
            return duration;
        }

        private static float CueSpan(FlintCinematicDirectorCue cue, FlintCinematicCueKind kind)
        {
            return kind == FlintCinematicCueKind.Dialogue && cue.durationSeconds <= 0f ? ReadingSeconds(cue.text) : cue.durationSeconds;
        }

        private static string CueId(FlintCinematicDirectorBeat beat, FlintCinematicDirectorCue cue, int index)
        {
            return string.IsNullOrWhiteSpace(cue.id) ? beat.id + "-cue-" + (index + 1) : cue.id;
        }

        private static bool TryName<T>(FlintCinematicValidationReport report, string path, string value, out T result) where T : struct
        {
            result = default;
            string name = Enum.GetNames(typeof(T)).FirstOrDefault(item => string.Equals(item, value, StringComparison.OrdinalIgnoreCase));
            if (name != null) { result = (T)Enum.Parse(typeof(T), name); return true; }
            FlintCinematicJson.Issue(report, path, "Expected " + string.Join("|", Enum.GetNames(typeof(T))) + "; got '" + value + "'.");
            return false;
        }

        /// <summary>
        /// Recovers beat-level direction from a sequence so a workspace brief regenerates the same coverage.
        /// Plans made by <see cref="Plan"/> round-trip; hand-authored shots fall back to their shot size.
        /// </summary>
        internal static FlintCinematicDirectorBrief BriefFromSequence(FlintCinematicSequence sequence)
        {
            var brief = new FlintCinematicDirectorBrief
            {
                sequenceId = sequence.sequenceId, displayName = sequence.displayName, dramaticPurpose = sequence.dramaticPurpose,
                scenePath = sequence.scenePath, aspectRatio = sequence.aspectRatio, frameRate = sequence.frameRate,
                fadeOutSeconds = sequence.fadeOutSeconds,
                actors = (sequence.actors ?? new List<FlintCinematicActor>()).Where(actor => actor != null).Select(actor => new FlintCinematicActor
                    { id = actor.id, sceneObjectPath = actor.sceneObjectPath, position = actor.position, facingEuler = actor.facingEuler, height = actor.height }).ToList(),
                beats = new List<FlintCinematicDirectorBeat>()
            };
            bool sideKnown = false;
            for (int index = 0; index < (sequence.shots?.Count ?? 0); index++)
            {
                FlintCinematicShot shot = sequence.shots[index];
                if (shot == null) continue;
                // The point the shot was planned around: its subject (or the pair's midpoint) where it stood at the cut.
                FlintCinematicSample opening = FlintCinematicEvaluation.EvaluateShot(sequence, index, 0f, FlintCinematicEvaluation.ShotStart(sequence, index));
                Vector3 focus = opening.subjectPosition + Vector3.up * opening.subjectHeight * shot.aimHeightNormalized;
                FlintCinematicActor subject = FlintCinematicEvaluation.FindActor(sequence, shot.subjectActorId);
                FlintCinematicActor partner = FlintCinematicEvaluation.FindActor(sequence, shot.partnerActorId);
                FlintCinematicCoverage coverage = CoverageOf(shot);
                if (!sideKnown && subject != null && partner != null)
                {
                    Vector3 canonical = partner.position - subject.position;
                    canonical.y = 0f;
                    if (canonical.sqrMagnitude > 0.0001f)
                    {
                        if (string.Compare(subject.id, partner.id, StringComparison.OrdinalIgnoreCase) > 0) canonical = -canonical;
                        Vector3 cameraOffset = shot.cameraStartPosition - subject.position;
                        brief.cameraSide = Vector3.Dot(cameraOffset, Vector3.Cross(Vector3.up, canonical)) < 0f ? -1 : 1;
                        sideKnown = true;
                    }
                }
                brief.beats.Add(new FlintCinematicDirectorBeat
                {
                    id = shot.id, intent = shot.intent, subjectActorId = shot.subjectActorId, partnerActorId = shot.partnerActorId,
                    coverage = coverage.ToString(), movement = MovementOf(shot, focus).ToString(), durationSeconds = shot.durationSeconds,
                    lensMm = LensOf(shot, coverage, sequence.aspectRatio, focus), dialogue = shot.dialogue, audioCue = shot.audioCue,
                    angle = AngleOf(shot, focus).ToString(), handheld = shot.handheld,
                    transition = shot.transition.ToString(), transitionSeconds = shot.transitionSeconds,
                    // Timed cues return to their beat; the beat's own dialogue/audio cues are regenerated from its fields.
                    cues = (sequence.cues ?? new List<FlintCinematicCue>())
                        .Where(cue => cue != null && string.Equals(cue.shotId, shot.id, StringComparison.OrdinalIgnoreCase)
                            && !string.Equals(cue.id, shot.id + "-dialogue", StringComparison.OrdinalIgnoreCase)
                            && !string.Equals(cue.id, shot.id + "-audio", StringComparison.OrdinalIgnoreCase))
                        .Select(cue => new FlintCinematicDirectorCue { id = cue.id, kind = cue.kind.ToString(), actorId = cue.actorId,
                            value = cue.value, text = cue.text, atSeconds = cue.timeSeconds, durationSeconds = cue.durationSeconds,
                            layer = cue.layer, blendSeconds = cue.blendSeconds, offsetSeconds = cue.offsetSeconds,
                            position = cue.position, targetActorId = cue.targetActorId }).ToList()
                });
            }
            return brief;
        }

        private static FlintCinematicCoverage CoverageOf(FlintCinematicShot shot)
        {
            // Planned shots are labelled "<Coverage> — <beat>".
            string prefix = (shot.label ?? string.Empty).Split(new[] { " — " }, StringSplitOptions.None)[0].Trim();
            foreach (FlintCinematicCoverage value in Enum.GetValues(typeof(FlintCinematicCoverage)))
                if (string.Equals(value.ToString(), prefix, StringComparison.OrdinalIgnoreCase)) return value;
            switch (shot.shotSize)
            {
                case FlintCinematicShotSize.ExtremeWide:
                case FlintCinematicShotSize.Wide: return FlintCinematicCoverage.Establishing;
                case FlintCinematicShotSize.CloseUp:
                case FlintCinematicShotSize.ExtremeCloseUp: return FlintCinematicCoverage.Reaction;
                case FlintCinematicShotSize.Insert: return FlintCinematicCoverage.Insert;
                default: return FlintCinematicCoverage.Single;
            }
        }

        private static FlintCinematicDirection MovementOf(FlintCinematicShot shot, Vector3 focus)
        {
            if (shot.motion == FlintCinematicMotion.Orbit) return FlintCinematicDirection.Arc;
            if (Vector3.Distance(shot.cameraStartPosition, shot.cameraEndPosition) < 0.01f) return FlintCinematicDirection.Static;
            float startDistance = Vector3.Distance(shot.cameraStartPosition, focus);
            float ratio = startDistance > 0.001f ? Vector3.Distance(shot.cameraEndPosition, focus) / startDistance : 1f;
            return ratio < 0.95f ? FlintCinematicDirection.PushIn : ratio > 1.05f ? FlintCinematicDirection.PullBack : FlintCinematicDirection.Track;
        }

        private static FlintCinematicCameraAngle AngleOf(FlintCinematicShot shot, Vector3 focus)
        {
            Vector3 toCamera = shot.cameraStartPosition - focus;
            if (toCamera.sqrMagnitude < 0.0001f) return FlintCinematicCameraAngle.Eye;
            // Eye-level plans put the lens exactly at the focus height.
            float elevation = Mathf.Asin(Mathf.Clamp(toCamera.y / toCamera.magnitude, -1f, 1f)) * Mathf.Rad2Deg;
            return elevation > 0.05f ? FlintCinematicCameraAngle.High : elevation < -0.05f ? FlintCinematicCameraAngle.Low : FlintCinematicCameraAngle.Eye;
        }

        private static float LensOf(FlintCinematicShot shot, FlintCinematicCoverage coverage, float aspectRatio, Vector3 focus)
        {
            if (!FlintCinematicEvaluation.IsFinite(shot.fieldOfView) || shot.fieldOfView <= 0f || shot.fieldOfView >= 180f || aspectRatio <= 0f) return 0f;
            // Inverse of the planner's full-frame (36 mm gate) horizontal lens fit.
            float lens = Mathf.Round(36f / (2f * aspectRatio * Mathf.Tan(shot.fieldOfView * Mathf.Deg2Rad * 0.5f)) * 100f) / 100f;
            float automatic = coverage == FlintCinematicCoverage.OverShoulder
                ? OverShoulderLens(shot.subjectHeight, Vector3.Distance(shot.cameraStartPosition, focus), aspectRatio, 2f)
                : AutomaticLens(coverage);
            if (Mathf.Abs(lens - automatic) < 0.05f || lens < 12f || lens > 200f) return 0f;
            return lens;
        }

        /// <summary>Full-frame lens that gives the requested framing at an over-the-shoulder distance.</summary>
        private static float OverShoulderLens(float height, float distance, float aspectRatio, float framing)
        {
            float tangent = height / (2f * framing * Mathf.Max(0.1f, distance));
            return Mathf.Clamp(Mathf.Round(36f / (2f * aspectRatio * tangent) * 100f) / 100f, 24f, 135f);
        }

        private static float AutomaticLens(FlintCinematicCoverage coverage)
        {
            bool wide = coverage == FlintCinematicCoverage.Establishing || coverage == FlintCinematicCoverage.TwoShot;
            bool close = coverage == FlintCinematicCoverage.Reaction || coverage == FlintCinematicCoverage.Insert;
            return wide ? 35f : close ? 85f : 50f;
        }

        internal static float ReadingSeconds(string dialogue)
        {
            return string.IsNullOrWhiteSpace(dialogue) ? 0f : dialogue.Split((char[])null, StringSplitOptions.RemoveEmptyEntries).Length / 2.5f + 0.5f;
        }

        private static FlintCinematicShot CreateShot(FlintCinematicSequence sequence, FlintCinematicDirectorBrief brief,
            FlintCinematicDirectorBeat beat, FlintCinematicActor subject, FlintCinematicActor partner,
            FlintCinematicCoverage coverage, FlintCinematicDirection movement, FlintCinematicCameraAngle angle)
        {
            bool wide = coverage == FlintCinematicCoverage.Establishing || coverage == FlintCinematicCoverage.TwoShot;
            bool close = coverage == FlintCinematicCoverage.Reaction || coverage == FlintCinematicCoverage.Insert;
            float lens = beat.lensMm > 0f ? beat.lensMm : AutomaticLens(coverage);
            float fov = 2f * Mathf.Atan(36f / (2f * lens * sequence.aspectRatio)) * Mathf.Rad2Deg;
            // Subject height over frame height: small full figures for establishing coverage, knees-up two-shots,
            // waist-up singles, chest-up over-the-shoulders, head-and-shoulder reactions, and tight inserts.
            float framing;
            switch (coverage)
            {
                case FlintCinematicCoverage.Establishing: framing = 0.28f; break;
                case FlintCinematicCoverage.TwoShot: framing = 0.7f; break;
                case FlintCinematicCoverage.OverShoulder: framing = 2f; break;
                case FlintCinematicCoverage.Reaction: framing = 3.6f; break;
                case FlintCinematicCoverage.Insert: framing = 5f; break;
                default: framing = 1.7f; break;
            }
            Vector3 center = wide && partner != null ? (subject.position + partner.position) * 0.5f : subject.position;
            Vector3 offset = center - subject.position;
            float height = subject.height;
            // Character coverage aims at the eyeline and holds it near the upper third.
            float aimHeight = wide ? 0.55f : 0.92f;
            Vector3 focus = center + Vector3.up * height * aimHeight;
            float distance = height / (2f * Mathf.Tan(fov * Mathf.Deg2Rad * 0.5f) * framing);
            // Without a partner the action axis runs across the stage, so solo coverage turns with stageForward.
            Vector3 stageForward = new Vector3(brief.stageForward.x, 0f, brief.stageForward.z).normalized;
            Vector3 axis = partner != null ? partner.position - subject.position : Vector3.Cross(Vector3.up, stageForward);
            axis.y = 0f;
            // Canonicalize the action axis by actor id so reverse coverage preserves the same screen side.
            Vector3 canonical = axis.normalized;
            if (partner != null && string.Compare(subject.id, partner.id, StringComparison.OrdinalIgnoreCase) > 0) canonical = -canonical;
            Vector3 side = Vector3.Cross(Vector3.up, canonical) * brief.cameraSide;
            // The camera looks back along -side, so screen right is canonical * cameraSide. Leave look room
            // toward the partner, or toward a solo actor's facing; a solo actor facing the lens stays centred.
            Vector3 gaze = partner != null ? axis.normalized : Quaternion.Euler(subject.facingEuler) * Vector3.forward;
            gaze.y = 0f;
            float look = Vector3.Dot(gaze.normalized, canonical * brief.cameraSide);
            float lookSign = look > 0.2f ? 1f : look < -0.2f ? -1f : 0f;
            if (wide && partner != null)
                distance = Mathf.Max(distance, axis.magnitude / (1.4f * Mathf.Tan(fov * Mathf.Deg2Rad * 0.5f) * sequence.aspectRatio));
            Vector3 direction = side;
            if (coverage == FlintCinematicCoverage.OverShoulder)
            {
                // Stand just behind the partner, off the shoulder on the camera side, so their shoulder frames
                // the subject; an automatic lens keeps the subject chest-up at that distance.
                Vector3 shoulder = axis + axis.normalized * 0.8f + side * 0.35f;
                distance = shoulder.magnitude;
                direction = shoulder / distance;
                if (beat.lensMm <= 0f)
                {
                    lens = OverShoulderLens(height, distance, sequence.aspectRatio, framing);
                    fov = 2f * Mathf.Atan(36f / (2f * lens * sequence.aspectRatio)) * Mathf.Rad2Deg;
                }
            }
            // Favour the side the subject faces so the camera reads their eyes.
            else if (!wide) direction = (side + (partner != null ? axis.normalized : canonical * brief.cameraSide * lookSign) * 0.22f).normalized;
            if (angle != FlintCinematicCameraAngle.Eye)
            {
                // Tilt the camera about the subject at the same distance so the framing size is kept.
                float elevation = (angle == FlintCinematicCameraAngle.High ? 25f : -15f) * Mathf.Deg2Rad;
                if (angle == FlintCinematicCameraAngle.Low)
                {
                    // Keep the lens above the lowest staged actor's base.
                    float ground = partner != null ? Mathf.Min(subject.position.y, partner.position.y) : subject.position.y;
                    float floor = ground + Mathf.Max(0.3f, height * 0.2f);
                    elevation = Mathf.Max(elevation, Mathf.Asin(Mathf.Clamp((floor - focus.y) / distance, -1f, 0f)));
                }
                direction = direction * Mathf.Cos(elevation) + Vector3.up * Mathf.Sin(elevation);
            }
            Vector3 start = focus + direction * distance;
            Vector3 end = start;
            FlintCinematicMotion motion = FlintCinematicMotion.Linear;
            switch (movement)
            {
                case FlintCinematicDirection.PushIn: end = focus + direction * distance * 0.86f; break;
                case FlintCinematicDirection.PullBack: end = focus + direction * distance * 1.16f; break;
                case FlintCinematicDirection.Track: end += canonical * Mathf.Min(1.5f, distance * 0.12f); break;
                case FlintCinematicDirection.Arc:
                    motion = FlintCinematicMotion.Orbit;
                    end = center + Quaternion.AngleAxis(18f * brief.cameraSide, Vector3.up) * (start - center);
                    break;
            }
            string group = partner != null ? string.Join("/", new[] { subject.id, partner.id }.OrderBy(id => id, StringComparer.OrdinalIgnoreCase)) : string.Empty;
            return new FlintCinematicShot
            {
                id = beat.id, beatId = beat.id, label = coverage + " — " + beat.id, intent = beat.intent,
                subjectActorId = subject.id, partnerActorId = partner?.id ?? string.Empty, continuityGroup = group,
                // Wide coverage frames the pair's live midpoint, so the two-shot stays balanced while either actor moves.
                framePartner = wide && partner != null,
                durationSeconds = PlannedDuration(beat),
                // Plan relabels non-insert shots by the framing they achieve once the shot can be evaluated.
                shotSize = coverage == FlintCinematicCoverage.Insert ? FlintCinematicShotSize.Insert : FlintCinematicShotSize.Medium,
                aim = FlintCinematicAim.LookAtSubject, subjectOffset = wide && partner != null ? Vector3.zero : offset, aimHeightNormalized = aimHeight,
                subjectViewport = new Vector2(wide ? 0.5f : 0.5f - 0.1f * lookSign, wide ? 0.55f : 0.64f),
                followSubject = !wide, fieldOfView = fov, motion = motion, orbitDegrees = 18f * brief.cameraSide,
                subjectPosition = subject.position, subjectHeight = height,
                cameraStartPosition = start, cameraEndPosition = end,
                cameraStartEuler = Quaternion.LookRotation(focus - start, Vector3.up).eulerAngles,
                cameraEndEuler = Quaternion.LookRotation(focus - end, Vector3.up).eulerAngles,
                bezierControl1 = Vector3.Lerp(start, end, 1f / 3f), bezierControl2 = Vector3.Lerp(start, end, 2f / 3f),
                dialogue = beat.dialogue, audioCue = beat.audioCue
            };
        }

        /// <summary>
        /// Mean subject height over frame height across a shot, sampled with the runtime evaluator the same way
        /// the audit measures coverage. Staging can force an over-the-shoulder wider than asked, and steep
        /// angles foreshorten the figure, so shots are labelled by what the camera actually frames.
        /// </summary>
        internal static float MeasuredFraming(FlintCinematicSequence sequence, int index, Func<string, Transform> resolveActor = null)
        {
            const int samples = 25;
            FlintCinematicShot shot = sequence.shots[index];
            float total = 0f;
            for (int i = 0; i < samples; i++)
            {
                float time = FlintCinematicEvaluation.ShotDuration(shot) * i / (samples - 1);
                FlintCinematicSample sample = FlintCinematicEvaluation.EvaluateShot(sequence, index, time, time, resolveActor);
                Quaternion toCamera = Quaternion.Inverse(sample.rotation);
                float tangent = Mathf.Tan(sample.fieldOfView * Mathf.Deg2Rad * 0.5f);
                Vector3 feet = toCamera * (sample.subjectPosition - sample.position);
                Vector3 head = toCamera * (sample.subjectPosition + Vector3.up * sample.subjectHeight - sample.position);
                total += Mathf.Abs(head.y / Mathf.Max(0.01f, head.z) - feet.y / Mathf.Max(0.01f, feet.z)) / tangent * 0.5f;
            }
            return total / samples;
        }

        /// <summary>Shot size for a subject-height-over-frame-height ratio, matching the audit's bands.</summary>
        internal static FlintCinematicShotSize SizeFor(float framing)
        {
            return framing < 0.15f ? FlintCinematicShotSize.ExtremeWide : framing < 0.92f ? FlintCinematicShotSize.Wide
                : framing < 2.5f ? FlintCinematicShotSize.Medium : framing < 5f ? FlintCinematicShotSize.CloseUp
                : FlintCinematicShotSize.ExtremeCloseUp;
        }

        private static FlintCinematicDirectorBeat Beat(string id, string intent, string subject, string partner,
            string coverage, string movement, float seconds)
        {
            return new FlintCinematicDirectorBeat { id = id, intent = intent, subjectActorId = subject,
                partnerActorId = partner, coverage = coverage, movement = movement, durationSeconds = seconds };
        }
    }
}
