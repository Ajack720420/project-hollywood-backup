using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Flint.WorldBuilder;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Flint.WorldBuilder.Editor
{
    [Serializable]
    internal sealed class FlintCinematicFinding
    {
        public string severity;
        public string category;
        public string code;
        public string shotId;
        public string detail;
        public string action;
        public int scoreCost;
        // Index into the plan's shots, or -1 for sequence-level findings.
        public int shotIndex = -1;
        // sequence.json paths to edit when repairing this finding, e.g. shots[3].subjectViewport.
        public string[] fields = Array.Empty<string>();
    }

    [Serializable]
    internal sealed class FlintCinematicShotMetrics
    {
        public string shotId;
        public float durationSeconds;
        public float cameraTravelMeters;
        public float maxLinearSpeed;
        public float angularSpeedDegrees;
        public float subjectViewportX;
        public float subjectViewportY;
        public float subjectCoverage;
        public float headroom;
        public bool subjectOnScreen;
        public int collisionSamples;
        public int occlusionSamples;
        public int sampleCount;
    }

    [Serializable]
    internal sealed class FlintCinematicAuditReport
    {
        public string schema = "flint-cinematic-audit.v1";
        public string sequenceId;
        public string assetPath;
        public string scenePath;
        public string generatedUtc;
        public bool passed;
        public int score;
        public string band;
        public int errorCount;
        public int warningCount;
        public int shotCount;
        public int shotSizeVariety;
        public float totalDurationSeconds;
        public float averageShotSeconds;
        public float totalCameraTravelMeters;
        public string nextAction;
        public List<FlintCinematicShotMetrics> shots = new List<FlintCinematicShotMetrics>();
        public List<FlintCinematicFinding> findings = new List<FlintCinematicFinding>();
    }

    internal static class FlintCinematicAudit
    {
        private const int MotionSamples = 25;

        internal static FlintCinematicAuditReport Run(FlintCinematicSequence sequence, bool write = true)
        {
            FlintCinematicAuditReport report = Analyze(sequence);
            if (write) FlintCinematicArtifacts.WriteAudit(report);
            return report;
        }

        internal static FlintCinematicAuditReport Analyze(FlintCinematicSequence sequence)
        {
            if (sequence == null) throw new ArgumentNullException(nameof(sequence));
            using (var context = new FlintCinematicSceneContext(sequence)) return Analyze(sequence, context);
        }

        private static FlintCinematicAuditReport Analyze(FlintCinematicSequence sequence, FlintCinematicSceneContext context)
        {
            var report = new FlintCinematicAuditReport
            {
                sequenceId = sequence.sequenceId,
                assetPath = AssetDatabase.GetAssetPath(sequence),
                scenePath = sequence.scenePath,
                generatedUtc = DateTime.UtcNow.ToString("O"),
                shotCount = sequence.shots?.Count ?? 0
            };
            List<FlintCinematicShot> shots = sequence.shots ?? new List<FlintCinematicShot>();
            report.shotSizeVariety = shots.Where(item => item != null).Select(item => item.shotSize).Distinct().Count();
            if (string.IsNullOrWhiteSpace(sequence.sequenceId)) Add(report, "error", "authoring", "sequence_id_missing", "", 10, "Sequence id is empty.", "Assign a stable sequence id.");
            if (string.IsNullOrWhiteSpace(sequence.dramaticPurpose)) Add(report, "warning", "story", "dramatic_purpose_missing", "", 8, "Dramatic purpose is empty.", "State what changes emotionally or narratively in this sequence.");
            if (shots.Count == 0) Add(report, "error", "authoring", "no_shots", "", 30, "Sequence has no shots.", "Author at least one camera shot.");
            if (!sequence.restoresPlayerControl) Add(report, "error", "flow", "control_not_restored", "", 20, "Sequence does not promise to restore player control.", "Restore control on completion, skip, failure, and interruption.");

            FlintCinematicValidationReport validation = FlintCinematicJson.Validate(sequence);
            if (!validation.passed)
            {
                foreach (FlintCinematicValidationIssue issue in validation.errors)
                    Add(report, "error", "authoring", "invalid_data", issue.path, 10, issue.detail, "Repair this field before sampling the sequence.", issue.path);
                return FinishReport(report, sequence);
            }
            for (int i = 0; i < (sequence.actors?.Count ?? 0); i++)
            {
                FlintCinematicActor actor = sequence.actors[i];
                if (!string.IsNullOrWhiteSpace(actor.sceneObjectPath) && context.ResolveActor(actor.id) == null)
                    Add(report, "error", "binding", "actor_binding_missing", actor.id, 15,
                        "Scene object '" + actor.sceneObjectPath + "' could not be resolved.", "Correct the root-relative sceneObjectPath or remove it to use planned staging.",
                        "actors[" + i + "].sceneObjectPath");
            }
            for (int i = 0; i < (sequence.cues?.Count ?? 0); i++)
            {
                FlintCinematicCue cue = sequence.cues[i];
                if (cue.kind == FlintCinematicCueKind.Dialogue && cue.durationSeconds < FlintCinematicDirector.ReadingSeconds(cue.text))
                    Add(report, "warning", "pacing", "dialogue_reading_time", cue.shotId, 6,
                        "Dialogue cue '" + cue.id + "' has insufficient reading time.", "Lengthen the cue/shot or shorten the line.",
                        "cues[" + i + "].durationSeconds", "cues[" + i + "].text");
            }

            AuditPerformance(report, sequence, context);

            var cameraObject = new GameObject("FlintCinematicAuditCamera") { hideFlags = HideFlags.HideAndDontSave };
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.aspect = Mathf.Max(0.1f, sequence.aspectRatio);
            // Physics checks see blocked actors on their marks at every sample.
            var blocking = new FlintCinematicActorPreview(sequence, context, false);
            try
            {
                var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < shots.Count; i++)
                {
                    FlintCinematicShot shot = shots[i];
                    if (shot == null)
                    {
                        Add(report, "error", "authoring", "null_shot", "shot_" + i, 20, "Shot entry is null.", "Remove or replace the null entry.");
                        continue;
                    }
                    string id = string.IsNullOrWhiteSpace(shot.id) ? "shot_" + (i + 1) : shot.id;
                    if (string.IsNullOrWhiteSpace(shot.id) || !ids.Add(shot.id))
                        Add(report, "error", "authoring", "shot_id_invalid", id, 10, "Shot id is empty or duplicated.", "Assign a unique stable shot id.");
                    if (shot.durationSeconds < 0.1f || float.IsNaN(shot.durationSeconds) || float.IsInfinity(shot.durationSeconds))
                        Add(report, "error", "pacing", "duration_invalid", id, 15, "Shot duration is invalid.", "Use a finite duration of at least 0.1 seconds.");
                    else if (shot.durationSeconds < 0.65f)
                        Add(report, "warning", "pacing", "shot_too_short", id, 4, "Shot is shorter than 0.65 seconds.", "Lengthen it unless this is an intentional impact insert.");
                    else if (shot.durationSeconds > 10f)
                        Add(report, "warning", "pacing", "shot_too_long", id, 5, "Shot exceeds ten seconds.", "Add motivated motion, dialogue blocking, or split the shot.");
                    FlintCinematicShotMetrics metrics = MeasureShot(sequence, i, id, camera, context, blocking);
                    report.shots.Add(metrics);
                    report.totalDurationSeconds += Mathf.Max(0f, shot.durationSeconds);
                    report.totalCameraTravelMeters += metrics.cameraTravelMeters;
                    AddMetricFindings(report, shot, metrics);
                    CheckContinuity(report, sequence, i, context);
                    if (i > 0 && SimilarComposition(sequence, i, context))
                        Add(report, "warning", "editing", "repeated_composition", id, 5,
                            "Composition closely repeats the previous shot.", "Change shot size, screen side, elevation, or camera axis.");
                }
            }
            finally
            {
                blocking.Dispose();
                UnityEngine.Object.DestroyImmediate(cameraObject);
            }

            report.averageShotSeconds = report.shotCount > 0 ? report.totalDurationSeconds / report.shotCount : 0f;
            if (report.shotCount >= 4 && report.shotSizeVariety < 2)
                Add(report, "warning", "editing", "low_shot_variety", "", 10,
                    "Four or more shots use fewer than two shot sizes.", "Build visual progression with wide, medium, close, and insert coverage.");
            return FinishReport(report, sequence);
        }

        private static FlintCinematicAuditReport FinishReport(FlintCinematicAuditReport report, FlintCinematicSequence sequence)
        {
            AttachFields(report, sequence);
            report.errorCount = report.findings.Count(item => item.severity == "error");
            report.warningCount = report.findings.Count(item => item.severity == "warning");
            report.score = Mathf.Clamp(100 - report.findings.Sum(item => item.scoreCost), 0, 100);
            report.band = report.score >= 90 ? "strong" : report.score >= 72 ? "solid" : report.score >= 50 ? "rough" : "early";
            report.passed = report.errorCount == 0 && report.score >= 50;
            report.nextAction = report.findings.All(item => item.severity == "info") ? "cinematic_ready"
                : "repair_highest_cost_cinematic_finding";
            return report;
        }

        private static FlintCinematicShotMetrics MeasureShot(FlintCinematicSequence sequence, int index,
            string id, Camera camera, FlintCinematicSceneContext context, FlintCinematicActorPreview blocking)
        {
            FlintCinematicShot shot = sequence.shots[index];
            var metrics = new FlintCinematicShotMetrics { shotId = id, durationSeconds = shot.durationSeconds };
            float coverage = 0f, headroom = 0f, viewportX = 0f, viewportY = 0f;
            int onScreen = 0;
            float start = FlintCinematicEvaluation.ShotStart(sequence, index);
            float interval = shot.durationSeconds / (MotionSamples - 1);
            FlintCinematicSample previous = default;
            Transform subjectActor = context.ResolveActor(shot.subjectActorId);
            Transform partnerActor = context.ResolveActor(shot.partnerActorId);
            Physics.SyncTransforms();
            for (int i = 0; i < MotionSamples; i++)
            {
                float seconds = i * interval;
                blocking.Apply(start + seconds);
                FlintCinematicSample sample = FlintCinematicEvaluation.EvaluateShot(sequence, index, seconds, start + seconds, context.ResolveActor);
                Vector3 position = sample.position;
                FlintCinematicEvaluation.Apply(camera, sequence, sample);
                metrics.sampleCount++;
                bool collision = Physics.OverlapSphere(position, 0.2f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                    .Any(hit => hit.gameObject.scene == context.Scene);
                if (i > 0)
                {
                    Vector3 delta = position - previous.position;
                    float distance = delta.magnitude;
                    metrics.cameraTravelMeters += distance;
                    metrics.maxLinearSpeed = Mathf.Max(metrics.maxLinearSpeed, distance / interval);
                    metrics.angularSpeedDegrees = Mathf.Max(metrics.angularSpeedDegrees, Quaternion.Angle(previous.rotation, sample.rotation) / interval);
                    if (distance > 0.001f)
                        collision |= Physics.SphereCastAll(previous.position, 0.2f, delta / distance, distance,
                            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore).Any(hit => hit.collider.gameObject.scene == context.Scene);
                }
                if (collision) metrics.collisionSamples++;
                previous = sample;
                // The shot's aim point (the eyeline for character coverage) must stay visible; close-ups crop the body.
                Vector3 subjectMid = sample.subjectPosition + Vector3.up * sample.subjectHeight * shot.aimHeightNormalized;
                Vector3 toSubject = subjectMid - position;
                if (toSubject.magnitude > 0.1f && Physics.RaycastAll(position, toSubject.normalized,
                    toSubject.magnitude - 0.1f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                    .Any(hit => hit.collider.gameObject.scene == context.Scene && (subjectActor == null || !hit.transform.IsChildOf(subjectActor))
                        // A partner framed in the foreground, as in an over-the-shoulder, is composition rather than occlusion.
                        && (partnerActor == null || hit.distance > 1.2f || !hit.transform.IsChildOf(partnerActor))))
                    metrics.occlusionSamples++;
                Vector3 feet = camera.WorldToViewportPoint(sample.subjectPosition);
                Vector3 head = camera.WorldToViewportPoint(sample.subjectPosition + Vector3.up * sample.subjectHeight);
                Vector3 middle = camera.WorldToViewportPoint(subjectMid);
                bool visible = middle.z > 0f && middle.x >= 0f && middle.x <= 1f && middle.y >= 0f && middle.y <= 1f;
                if (visible) onScreen++;
                viewportX += middle.x;
                viewportY += middle.y;
                coverage += Mathf.Abs(head.y - feet.y);
                headroom += 1f - head.y;
            }
            metrics.subjectViewportX = viewportX / MotionSamples;
            metrics.subjectViewportY = viewportY / MotionSamples;
            metrics.subjectCoverage = coverage / MotionSamples;
            metrics.headroom = headroom / MotionSamples;
            metrics.subjectOnScreen = onScreen == MotionSamples;
            return metrics;
        }

        private static void CheckContinuity(FlintCinematicAuditReport report, FlintCinematicSequence sequence, int index,
            FlintCinematicSceneContext context)
        {
            FlintCinematicShot current = sequence.shots[index];
            if (current.allowAxisCrossing || string.IsNullOrEmpty(current.subjectActorId)
                || string.IsNullOrEmpty(current.partnerActorId)) return;
            FlintCinematicActor subject = FlintCinematicEvaluation.FindActor(sequence, current.subjectActorId);
            FlintCinematicActor partner = FlintCinematicEvaluation.FindActor(sequence, current.partnerActorId);
            Vector3 a = context.ResolveActor(subject.id)?.position ?? subject.position;
            Vector3 b = context.ResolveActor(partner.id)?.position ?? partner.position;
            Vector3 normal = Vector3.Cross(Vector3.up, b - a).normalized;
            float shotStart = FlintCinematicEvaluation.ShotStart(sequence, index);
            FlintCinematicSample outgoing = FlintCinematicEvaluation.EvaluateShot(sequence, index, 0f, shotStart, context.ResolveActor);
            if (index > 0)
            {
                FlintCinematicShot previous = sequence.shots[index - 1];
                bool samePair = (SameId(current.subjectActorId, previous.subjectActorId) && SameId(current.partnerActorId, previous.partnerActorId))
                    || (SameId(current.subjectActorId, previous.partnerActorId) && SameId(current.partnerActorId, previous.subjectActorId));
                bool sameGroup = string.IsNullOrEmpty(current.continuityGroup) || SameId(current.continuityGroup, previous.continuityGroup);
                if (samePair && sameGroup && !previous.allowAxisCrossing)
                    outgoing = FlintCinematicEvaluation.EvaluateShot(sequence, index - 1, previous.durationSeconds, shotStart, context.ResolveActor);
            }
            float side = Vector3.Dot(outgoing.position - a, normal);
            bool crossing = false;
            for (int i = 0; i < MotionSamples; i++)
            {
                float time = current.durationSeconds * i / (MotionSamples - 1);
                FlintCinematicSample sample = FlintCinematicEvaluation.EvaluateShot(sequence, index, time,
                    FlintCinematicEvaluation.ShotStart(sequence, index) + time, context.ResolveActor);
                if (side * Vector3.Dot(sample.position - a, normal) < -0.01f) { crossing = true; break; }
            }
            if (crossing) Add(report, "warning", "continuity", "action_axis_crossed", current.id, 10,
                "Camera coverage crosses the characters' action axis, reversing screen direction.",
                "Keep the camera on the established side, add neutral bridging coverage, or explicitly set allowAxisCrossing.");
        }

        private static void AddMetricFindings(FlintCinematicAuditReport report,
            FlintCinematicShot shot, FlintCinematicShotMetrics metrics)
        {
            if (metrics.collisionSamples > 0)
                Add(report, "error", "safety", "camera_collision", metrics.shotId, 20,
                    metrics.collisionSamples + "/" + metrics.sampleCount + " camera-path samples intersect geometry.",
                    "Move the camera path outside geometry and preserve near-clip clearance.");
            if (metrics.occlusionSamples > 0 && !shot.allowSubjectOcclusion)
                Add(report, "error", "safety", "subject_occluded", metrics.shotId, 15,
                    metrics.occlusionSamples + "/" + metrics.sampleCount + " samples are occluded.",
                    "Clear the sight line, move the camera, or explicitly allow motivated occlusion.");
            if (!metrics.subjectOnScreen)
                Add(report, "error", "framing", "subject_leaves_frame", metrics.shotId, 18,
                    "The subject leaves frame during the shot.", "Re-aim the camera or reduce camera/subject motion.");
            // Extreme close-ups and inserts conventionally crop the top of the head.
            bool cropsHead = shot.shotSize == FlintCinematicShotSize.ExtremeCloseUp || shot.shotSize == FlintCinematicShotSize.Insert;
            if (!cropsHead && (metrics.headroom < -0.05f || metrics.headroom > 0.35f))
                Add(report, "warning", "framing", "headroom", metrics.shotId, 5,
                    "Average normalized headroom is " + metrics.headroom.ToString("0.00") + ".",
                    "Reframe for intentional headroom (usually 0.05–0.25).");
            ExpectedCoverage(shot.shotSize, out float min, out float max);
            if (metrics.subjectCoverage < min || metrics.subjectCoverage > max)
                Add(report, "warning", "framing", "shot_size_mismatch", metrics.shotId, 6,
                    shot.shotSize + " subject coverage is " + metrics.subjectCoverage.ToString("0.00") + ".",
                    "Adjust camera distance/FOV or relabel the intended shot size.");
            if (metrics.maxLinearSpeed > 25f)
                Add(report, "warning", "motion", "camera_speed", metrics.shotId, 6,
                    "Camera moves at " + metrics.maxLinearSpeed.ToString("0.0") + " m/s.",
                    "Slow the move, lengthen the shot, or justify the whip movement.");
            if (metrics.angularSpeedDegrees > 120f)
                Add(report, "warning", "motion", "whip_pan", metrics.shotId, 6,
                    "Camera turns at " + metrics.angularSpeedDegrees.ToString("0") + "°/s.",
                    "Lengthen the turn or mark it as an intentional whip pan.");
        }

        private static bool SameId(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        private static bool SimilarComposition(FlintCinematicSequence sequence, int index, FlintCinematicSceneContext context)
        {
            FlintCinematicShot left = sequence.shots[index - 1], right = sequence.shots[index];
            float at = FlintCinematicEvaluation.ShotStart(sequence, index);
            FlintCinematicSample a = FlintCinematicEvaluation.EvaluateShot(sequence, index - 1, left.durationSeconds, at, context.ResolveActor);
            FlintCinematicSample b = FlintCinematicEvaluation.EvaluateShot(sequence, index, 0f, at, context.ResolveActor);
            return left.shotSize == right.shotSize && Mathf.Abs(a.fieldOfView - b.fieldOfView) < 3f
                && Vector3.Distance(a.position, b.position) < 0.5f && Quaternion.Angle(a.rotation, b.rotation) < 5f;
        }

        private static void AuditPerformance(FlintCinematicAuditReport report, FlintCinematicSequence sequence, FlintCinematicSceneContext context)
        {
            var actors = new Dictionary<string, FlintAnimationActorInfo>(StringComparer.OrdinalIgnoreCase);
            FlintAnimationActorInfo InfoFor(string actorId)
            {
                if (actors.TryGetValue(actorId, out FlintAnimationActorInfo known)) return known;
                FlintCinematicActor actor = FlintCinematicEvaluation.FindActor(sequence, actorId);
                FlintAnimationActorInfo described = FlintCinematicAnimationCatalog.Describe(actorId, actor?.sceneObjectPath, context.ResolveActor(actorId), out _);
                actors[actorId] = described;
                return described;
            }
            foreach (FlintPerformanceIssue issue in FlintCinematicPerformanceAudit.Check(sequence, InfoFor))
                Add(report, issue.severity, "animation", issue.code, issue.shotId, issue.cost, issue.detail, issue.action, issue.fields);
        }

        private static void ExpectedCoverage(FlintCinematicShotSize size, out float min, out float max)
        {
            switch (size)
            {
                // Subject height over frame height. Wide covers full figures, Medium waist/chest up,
                // CloseUp head and shoulders, ExtremeCloseUp the face.
                case FlintCinematicShotSize.ExtremeWide: min = 0.02f; max = 0.25f; break;
                case FlintCinematicShotSize.Wide: min = 0.08f; max = 0.95f; break;
                case FlintCinematicShotSize.Medium: min = 0.9f; max = 2.6f; break;
                case FlintCinematicShotSize.CloseUp: min = 2.4f; max = 5.5f; break;
                case FlintCinematicShotSize.ExtremeCloseUp: min = 4.5f; max = 15f; break;
                default: min = 0.1f; max = 15f; break;
            }
        }

        private static void Add(FlintCinematicAuditReport report, string severity, string category,
            string code, string shot, int cost, string detail, string action, params string[] fields)
        {
            report.findings.Add(new FlintCinematicFinding
            {
                severity = severity, category = category, code = code, shotId = shot,
                scoreCost = cost, detail = detail, action = action, fields = fields ?? Array.Empty<string>()
            });
        }

        // Plan fields that usually repair each shot finding; directed plans can instead change the beat with the shot's id.
        private static readonly Dictionary<string, string[]> ShotFields = new Dictionary<string, string[]>
        {
            ["shot_id_invalid"] = new[] { "id" },
            ["duration_invalid"] = new[] { "durationSeconds" },
            ["shot_too_short"] = new[] { "durationSeconds" },
            ["shot_too_long"] = new[] { "durationSeconds" },
            ["repeated_composition"] = new[] { "shotSize", "fieldOfView", "cameraStartPosition" },
            ["action_axis_crossed"] = new[] { "cameraStartPosition", "cameraEndPosition", "allowAxisCrossing" },
            ["camera_collision"] = new[] { "cameraStartPosition", "cameraEndPosition", "bezierControl1", "bezierControl2" },
            ["subject_occluded"] = new[] { "cameraStartPosition", "cameraEndPosition", "allowSubjectOcclusion" },
            ["subject_leaves_frame"] = new[] { "aim", "subjectViewport", "followSubject", "cameraStartEuler", "cameraEndEuler" },
            ["headroom"] = new[] { "subjectViewport", "aimHeightNormalized" },
            ["shot_size_mismatch"] = new[] { "shotSize", "fieldOfView", "cameraStartPosition", "cameraEndPosition" },
            ["camera_speed"] = new[] { "durationSeconds", "cameraEndPosition" },
            ["whip_pan"] = new[] { "durationSeconds", "cameraEndEuler", "orbitDegrees" },
        };

        private static readonly Dictionary<string, string[]> SequenceFields = new Dictionary<string, string[]>
        {
            ["sequence_id_missing"] = new[] { "sequenceId" },
            ["dramatic_purpose_missing"] = new[] { "dramaticPurpose" },
            ["no_shots"] = new[] { "shots" },
            ["control_not_restored"] = new[] { "restoresPlayerControl" },
            ["low_shot_variety"] = new[] { "shots[*].shotSize" },
        };

        private static void AttachFields(FlintCinematicAuditReport report, FlintCinematicSequence sequence)
        {
            List<FlintCinematicShot> shots = sequence?.shots ?? new List<FlintCinematicShot>();
            foreach (FlintCinematicFinding finding in report.findings)
            {
                finding.shotIndex = string.IsNullOrEmpty(finding.shotId) ? -1
                    : shots.FindIndex(shot => shot != null && SameId(shot.id, finding.shotId));
                if (finding.fields != null && finding.fields.Length > 0) continue;
                if (finding.shotIndex >= 0 && ShotFields.TryGetValue(finding.code, out string[] shotFields))
                    finding.fields = shotFields.Select(field => "shots[" + finding.shotIndex + "]." + field).ToArray();
                else if (SequenceFields.TryGetValue(finding.code, out string[] sequenceFields))
                    finding.fields = sequenceFields;
                else finding.fields = Array.Empty<string>();
            }
        }
    }

    internal static class FlintCinematicArtifacts
    {
        internal static string Root(string sequenceId)
        {
            string safe = string.Concat((sequenceId ?? "cinematic").Select(c => char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '_'));
            return "var/flint-toolkit/cinematics/" + safe;
        }

        internal static void WriteAudit(FlintCinematicAuditReport report)
        {
            string root = Root(report.sequenceId);
            FlintToolkitPaths.WriteAtomic(FlintToolkitPaths.ProjectPath(root + "/audit.json"), JsonUtility.ToJson(report, true));
            var text = new StringBuilder();
            text.AppendLine("# Flint Cinematic Audit").AppendLine();
            text.AppendLine("- Result: **" + (report.passed ? "PASS" : "FAIL") + "**");
            text.AppendLine("- Score: " + report.score + " / 100 (" + report.band + ")");
            text.AppendLine("- Shots / duration: " + report.shotCount + " / " + report.totalDurationSeconds.ToString("0.0") + " s");
            text.AppendLine("- Next action: `" + report.nextAction + "`").AppendLine();
            text.AppendLine("## Findings").AppendLine();
            if (report.findings.Count == 0) text.AppendLine("No findings.");
            foreach (FlintCinematicFinding finding in report.findings)
                text.AppendLine("- **" + finding.severity.ToUpperInvariant() + " / " + finding.category + " / "
                    + finding.code + "**" + (string.IsNullOrEmpty(finding.shotId) ? "" : " `" + finding.shotId + "`")
                    + ": " + finding.detail + " Action: " + finding.action
                    + (finding.fields == null || finding.fields.Length == 0 ? "" : " Fields: " + string.Join(", ", finding.fields.Select(field => "`" + field + "`"))));
            FlintToolkitPaths.WriteAtomic(FlintToolkitPaths.ProjectPath(root + "/audit.md"), text.ToString());
        }
    }
}
