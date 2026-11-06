using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Flint.WorldBuilder.Editor
{
    [Serializable]
    internal sealed class FlintCinematicTimelineShot
    {
        public string id;
        public string beatId;
        public string intent;
        public float inSeconds;
        public float outSeconds;
        public int inFrame;
        public int outFrame;
    }

    [Serializable]
    internal sealed class FlintCinematicTimelineCue
    {
        public string id;
        public string shotId;
        public string kind;
        public string actorId;
        public string value;
        public string text;
        public float atSeconds;
        public float endSeconds;
    }

    [Serializable]
    internal sealed class FlintCinematicTimeline
    {
        public string schema = "flint-cinematic-timeline.v1";
        public string sequenceId;
        public int frameRate;
        public float durationSeconds;
        public List<FlintCinematicTimelineShot> shots = new List<FlintCinematicTimelineShot>();
        public List<FlintCinematicTimelineCue> cues = new List<FlintCinematicTimelineCue>();
    }

    internal static class FlintCinematicAuthoring
    {
        internal static string Schema(string output)
        {
            if (string.IsNullOrWhiteSpace(output)) return FlintCinematicSchema.Json;
            string absolute = JsonPath(output);
            FlintToolkitPaths.WriteAtomic(absolute, FlintCinematicSchema.Json);
            return Result("created", string.Empty, FlintToolkitPaths.ToProjectRelative(absolute), "IDE completion schema written.");
        }

        internal static string BriefTemplate(string output)
        {
            string absolute = JsonPath(string.IsNullOrWhiteSpace(output) ? "var/flint-toolkit/cinematics/director-brief.json" : output);
            if (File.Exists(absolute)) throw new IOException("Director brief already exists at " + output + ".");
            WriteBrief(absolute);
            return Result("created", "confrontation", FlintToolkitPaths.ToProjectRelative(absolute), "Edit the staged actors and dramatic beats, then run cinematic direct.");
        }

        internal static string Direct(string input, string output)
        {
            FlintCinematicDirectorBrief brief = JsonUtility.FromJson<FlintCinematicDirectorBrief>(ReadJson(input));
            FlintCinematicSequence plan = FlintCinematicDirector.Plan(brief);
            try
            {
                string absolute = JsonPath(string.IsNullOrWhiteSpace(output) ? FlintCinematicArtifacts.Root(plan.sequenceId) + "/sequence.json" : output);
                WriteSpec(plan, absolute);
                return Result("planned", plan.sequenceId, FlintToolkitPaths.ToProjectRelative(absolute),
                    "Generated " + plan.shots.Count + " shots with action-axis continuity and dialogue reading time. Review frames after import; the planner does not avoid scene geometry.");
            }
            finally { UnityEngine.Object.DestroyImmediate(plan); }
        }

        internal static string ValidateBrief(string input)
        {
            string json = ReadJson(input);
            try
            {
                FlintCinematicDirectorBrief brief = JsonUtility.FromJson<FlintCinematicDirectorBrief>(json);
                return JsonUtility.ToJson(FlintCinematicDirector.ValidateBrief(brief), true);
            }
            catch (ArgumentException ex)
            {
                var report = new FlintCinematicValidationReport { errorCount = 1 };
                report.errors.Add(new FlintCinematicValidationIssue { path = "json", detail = ex.Message });
                return JsonUtility.ToJson(report, true);
            }
        }

        internal static bool IsBrief(string json)
        {
            try { return JsonUtility.FromJson<FlintCinematicJsonHeader>(json)?.schema == FlintCinematicDirector.BriefSchemaId; }
            catch (ArgumentException) { return false; }
        }

        /// <summary>Writes shots.md and shots.json: each shot described in cinematographic terms with its audit findings.</summary>
        internal static string WriteShotReport(FlintCinematicSequence sequence, FlintCinematicAuditReport audit)
        {
            FlintCinematicShotReport report;
            using (var context = new FlintCinematicSceneContext(sequence))
            {
                FlintAnimationCatalogReport catalog = FlintCinematicAnimationCatalog.Build(sequence, context);
                report = FlintCinematicReport.Build(sequence, context.ResolveActor, cue => AnimationNote(catalog, cue));
            }
            foreach (FlintCinematicShotReportEntry shot in report.shots)
                shot.findings.AddRange(audit.findings.Where(finding => finding.shotIndex == shot.index)
                    .Select(finding => finding.severity + " " + finding.code + ": " + finding.detail
                        + (finding.fields != null && finding.fields.Length > 0 ? " (edit " + string.Join(", ", finding.fields) + ")" : string.Empty)));
            string relative = FlintCinematicArtifacts.Root(sequence.sequenceId) + "/shots.md";
            FlintToolkitPaths.WriteAtomic(FlintToolkitPaths.ProjectPath(relative), FlintCinematicReport.ToMarkdown(report));
            FlintToolkitPaths.WriteAtomic(FlintToolkitPaths.ProjectPath(Path.ChangeExtension(relative, ".json")), JsonUtility.ToJson(report, true));
            return relative;
        }

        /// <summary>Clip facts behind an Animation or Parameter cue, from the actor's real controller.</summary>
        private static string AnimationNote(FlintAnimationCatalogReport catalog, FlintCinematicCue cue)
        {
            FlintAnimationActorInfo actor = catalog.actors.FirstOrDefault(item => string.Equals(item.actorId, cue.actorId, StringComparison.OrdinalIgnoreCase));
            if (actor == null || !actor.readable) return null;
            if (cue.kind == FlintCinematicCueKind.Animation)
            {
                FlintAnimationStateInfo state = actor.FindState(cue.value, cue.layer);
                if (state == null) return "state not in " + actor.controller;
                return (state.motion ?? "no motion") + ", " + state.playSeconds.ToString("0.##", CultureInfo.InvariantCulture) + " s "
                    + (state.loop ? "loop" : string.IsNullOrEmpty(state.next) ? "once, then holds" : "once, then " + state.next)
                    + (state.rootSpeed > 0.05f ? ", " + state.rootSpeed.ToString("0.##", CultureInfo.InvariantCulture) + " m/s" : string.Empty)
                    + (state.layer > 0 ? ", layer " + state.layer : string.Empty);
            }
            if (cue.kind == FlintCinematicCueKind.Parameter && FlintCinematicAnimation.TryParseParameter(cue.value, out string name, out _))
            {
                FlintAnimationParameterInfo parameter = actor.FindParameter(name);
                return parameter == null ? "parameter not in " + actor.controller : parameter.type;
            }
            return null;
        }

        /// <summary>Writes animations.md and animations.json: the states, clips, and parameters each actor can perform.</summary>
        internal static string WriteAnimations(FlintCinematicSequence sequence)
        {
            FlintAnimationCatalogReport catalog;
            using (var context = new FlintCinematicSceneContext(sequence)) catalog = FlintCinematicAnimationCatalog.Build(sequence, context);
            string relative = FlintCinematicArtifacts.Root(sequence.sequenceId) + "/animations.md";
            FlintToolkitPaths.WriteAtomic(FlintToolkitPaths.ProjectPath(relative),
                FlintCinematicPerformanceAudit.CatalogMarkdown(catalog, "Animations for " + sequence.displayName));
            FlintToolkitPaths.WriteAtomic(FlintToolkitPaths.ProjectPath(Path.ChangeExtension(relative, ".json")), JsonUtility.ToJson(catalog, true));
            return relative;
        }

        /// <summary>Lists every Animator in a scene with its hierarchy path, to fill actors' sceneObjectPath values.</summary>
        internal static string WriteSceneAnimations(string scenePath)
        {
            var probe = ScriptableObject.CreateInstance<FlintCinematicSequence>();
            try
            {
                probe.scenePath = scenePath ?? string.Empty;
                FlintAnimationCatalogReport catalog;
                using (var context = new FlintCinematicSceneContext(probe)) catalog = FlintCinematicAnimationCatalog.BuildScene(context.Scene);
                string name = string.IsNullOrEmpty(catalog.scenePath) ? "active-scene" : Path.GetFileNameWithoutExtension(catalog.scenePath);
                string relative = FlintCinematicArtifacts.Root("scene-" + name) + "/animations.md";
                FlintToolkitPaths.WriteAtomic(FlintToolkitPaths.ProjectPath(relative), FlintCinematicPerformanceAudit.CatalogMarkdown(catalog,
                    "Animators in " + (string.IsNullOrEmpty(catalog.scenePath) ? "the active scene" : catalog.scenePath)
                    + "\n\nEach heading is a hierarchy path; use the character's root path as the actor's sceneObjectPath."));
                FlintToolkitPaths.WriteAtomic(FlintToolkitPaths.ProjectPath(Path.ChangeExtension(relative, ".json")), JsonUtility.ToJson(catalog, true));
                return Result("created", string.Empty, relative, "Listed " + catalog.actors.Count + " Animator(s) with their states, clips, and parameters.");
            }
            finally { UnityEngine.Object.DestroyImmediate(probe); }
        }

        internal static string ValidateJsonText(string json)
        {
            FlintCinematicSequence plan = null;
            try
            {
                plan = FlintCinematicJson.Parse(json);
                return JsonUtility.ToJson(FlintCinematicJson.Validate(plan), true);
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidDataException)
            {
                var report = new FlintCinematicValidationReport { errorCount = 1 };
                report.errors.Add(new FlintCinematicValidationIssue { path = "json", detail = ex.Message });
                return JsonUtility.ToJson(report, true);
            }
            finally { if (plan != null) UnityEngine.Object.DestroyImmediate(plan); }
        }

        internal static string ValidateJson(string input) => ValidateJsonText(ReadJson(input));

        internal static string Import(string input, string assetPath) => ImportJson(ReadJson(input), assetPath);

        internal static string ImportJson(string json, string assetPath)
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("Cinematic import requires edit mode.");
            string absolute = Path.GetFullPath(Path.Combine(FlintToolkitPaths.ProjectRoot(), assetPath.Replace('\\', '/')));
            string relative = FlintToolkitPaths.ToProjectRelative(absolute);
            if (!FlintToolkitPaths.IsInsideProject(absolute) || !relative.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase)
                || !relative.EndsWith(".asset", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Cinematic import destination must be Assets/.../*.asset inside the project.");
            FlintCinematicSequence incoming = FlintCinematicJson.Parse(json);
            try
            {
                FlintCinematicValidationReport validation = FlintCinematicJson.Validate(incoming);
                if (!validation.passed) throw new InvalidDataException(string.Join("\n", validation.errors.Select(issue => issue.path + ": " + issue.detail)));
                UnityEngine.Object existing = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(relative);
                if (existing != null && !(existing is FlintCinematicSequence)) throw new IOException("Destination contains a different asset type.");
                FlintCinematicSequence target = existing as FlintCinematicSequence;
                if (target != null && !string.Equals(target.sequenceId, incoming.sequenceId, StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Destination belongs to sequence '" + target.sequenceId + "'. Choose another asset path.");
                if (existing == null && File.Exists(absolute)) throw new IOException("Destination already contains an unimported file.");
                if (target != null)
                {
                    Undo.RecordObject(target, "Import Flint Cinematic Plan");
                    string assetName = target.name;
                    EditorUtility.CopySerialized(incoming, target);
                    target.name = assetName;
                    EditorUtility.SetDirty(target);
                }
                else
                {
                    EnsureFolder(Path.GetDirectoryName(relative)?.Replace('\\', '/'));
                    incoming.name = Path.GetFileNameWithoutExtension(relative);
                    AssetDatabase.CreateAsset(incoming, relative);
                    target = incoming;
                    Undo.RegisterCreatedObjectUndo(target, "Import Flint Cinematic Plan");
                }
                AssetDatabase.SaveAssets();
                return Result(existing != null ? "updated" : "created", target.sequenceId, relative,
                    "Validated director plan imported. Asset identity and scene references are preserved on updates.");
            }
            finally { if (incoming != null && !AssetDatabase.Contains(incoming)) UnityEngine.Object.DestroyImmediate(incoming); }
        }

        internal static string Export(FlintCinematicSequence sequence, string output)
        {
            string absolute = JsonPath(string.IsNullOrWhiteSpace(output) ? FlintCinematicArtifacts.Root(sequence.sequenceId) + "/sequence.json" : output);
            WriteSpec(sequence, absolute);
            return Result("exported", sequence.sequenceId, FlintToolkitPaths.ToProjectRelative(absolute), "Editable plan and IDE schema exported.");
        }

        internal static string Sample(FlintCinematicSequence sequence, string seconds)
        {
            if (!float.TryParse(seconds, NumberStyles.Float, CultureInfo.InvariantCulture, out float time)
                || !FlintCinematicEvaluation.IsFinite(time)) throw new ArgumentException("Sample time must be a finite number of seconds.");
            RequireValid(sequence);
            using (var context = new FlintCinematicSceneContext(sequence))
            {
                FlintCinematicEvaluation.TrySample(sequence, time, out FlintCinematicSample sample, context.ResolveActor);
                return JsonUtility.ToJson(sample, true);
            }
        }

        internal static string Workspace(FlintCinematicSequence sequence)
        {
            RequireValid(sequence);
            string root = FlintCinematicArtifacts.Root(sequence.sequenceId);
            string specPath = root + "/sequence.json";
            WriteSpec(sequence, FlintToolkitPaths.ProjectPath(specPath));
            WriteTimeline(sequence);
            string brief = root + "/director-brief.json";
            // Only seed the brief once so an IDE's authored direction survives repeated workspace exports.
            if (!File.Exists(FlintToolkitPaths.ProjectPath(brief)))
                WriteBrief(FlintToolkitPaths.ProjectPath(brief), FlintCinematicDirector.BriefFromSequence(sequence));
            string assetPath = AssetDatabase.GetAssetPath(sequence);
            string destination = string.IsNullOrEmpty(assetPath) ? "Assets/FlintGenerated/Cinematics/" + SafeName(sequence.sequenceId) + ".asset" : assetPath;
            var guide = new StringBuilder("# " + sequence.displayName + "\n\n");
            guide.AppendLine(sequence.dramaticPurpose).AppendLine();
            guide.AppendLine("Edit `sequence.json` for precise shots, lens animation, composition, and cues. Its local JSON schema provides IDE completion.");
            guide.AppendLine("`director-brief.json` offers beat-level direction. It is seeded once with the coverage, movement, lens, and camera side recovered from this sequence; fill any missing actor ids/positions, check `stageForward` for single-actor beats, and adjust beats before regenerating a plan. Regeneration replaces the plan's hand-edited shots.").AppendLine();
            guide.AppendLine("## Agent loop").AppendLine();
            guide.AppendLine("Run from the Unity project root with the package's `tools/flint-bridge.py` (any OS), or type the `cinematic` commands into the Toolkit console. Lint after every edit: Unity silently ignores misspelled JSON keys.").AppendLine("```sh");
            guide.AppendLine("python <flint>/tools/flint-bridge.py cinematic animations \"" + destination + "\"   # states, clip lengths, parameters per actor");
            guide.AppendLine("python <flint>/tools/flint-cinematic-lint.py \"" + brief + "\"");
            guide.AppendLine("python <flint>/tools/flint-bridge.py cinematic review \"" + brief + "\" \"" + destination + "\"");
            guide.AppendLine("# hand-tuned plan instead of the brief:");
            guide.AppendLine("python <flint>/tools/flint-bridge.py cinematic review \"" + specPath + "\" \"" + destination + "\"");
            guide.AppendLine("```").AppendLine();
            guide.AppendLine("Then read `review.md` (result and the fields to edit), `shots.md` (every shot as text), `animations.md` (the states and parameters each actor can perform), and `frames/contact-sheet.png` (every sample in one image). Fix the highest-cost finding, preferring the brief beat whose id matches the shot, and review again. The bridge exits 0 on success, 2 when the audit gate fails, 1 on errors, and 3 on timeout.").AppendLine();
            guide.AppendLine("Camera samples use the runtime evaluator. Scene actors are resolved only from explicit sceneObjectPath values; missing paths are audit errors.");
            guide.AppendLine("## Performance").AppendLine();
            guide.AppendLine("Animation cues take a Cue value from `animations.md` (case-sensitive; set `layer` when it says so). Parameter cues take `Trigger` or `Name=value`. Move cues walk an actor to `position` over `durationSeconds`; match distance ÷ the locomotion state's root speed so feet do not slide. LookAt cues need a humanoid rig and a layer with IK Pass. Time follow-up cues from each state's seconds and its `then` state. The audit checks all of this against the real controllers.").AppendLine();
            guide.AppendLine("Frame capture and scrubbing sample cameras against current scene state, with blocked actors on their marks and posed by their latest base-layer Animation cue. Overlay layers, parameter-driven transitions, IK, audio, physics, and project events appear only in Play mode.");
            guide.AppendLine("At runtime, actors without actorBindings are found by sceneObjectPath; assign audioBindings; subscribe to CueReached for dialogue/events, FrameEvaluated for focus/compositing, and Ended to restore gameplay control. Enable restoreCameraOnStop when the gameplay camera must be returned.");
            guide.AppendLine("Cuts and black fades render directly. Dissolve and MatchCut are transition metadata for a project compositor/editorial integration.");
            FlintToolkitPaths.WriteAtomic(FlintToolkitPaths.ProjectPath(root + "/DIRECTING.md"), guide.ToString());
            var result = new FlintCinematicCommandResult { ok = true, status = "created", sequenceId = sequence.sequenceId,
                path = root + "/DIRECTING.md", message = "IDE directing workspace exported.", artifacts = new List<string>
                { specPath, root + "/cinematic.schema.json", brief, root + "/director-brief.schema.json", root + "/timeline.json", root + "/DIRECTING.md" } };
            return JsonUtility.ToJson(result, true);
        }

        internal static string Timeline(FlintCinematicSequence sequence)
        {
            RequireValid(sequence);
            string relative = WriteTimeline(sequence);
            return Result("created", sequence.sequenceId, relative, "Shot timecodes and resolved cue times exported.");
        }

        internal static FlintCinematicTimeline BuildTimeline(FlintCinematicSequence sequence)
        {
            var timeline = new FlintCinematicTimeline { sequenceId = sequence.sequenceId, frameRate = sequence.frameRate,
                durationSeconds = FlintCinematicEvaluation.Duration(sequence) };
            float start = 0f;
            foreach (FlintCinematicShot shot in sequence.shots)
            {
                if (shot == null) continue;
                float end = start + FlintCinematicEvaluation.ShotDuration(shot);
                timeline.shots.Add(new FlintCinematicTimelineShot { id = shot.id, beatId = shot.beatId, intent = shot.intent,
                    inSeconds = start, outSeconds = end, inFrame = Mathf.RoundToInt(start * sequence.frameRate), outFrame = Mathf.RoundToInt(end * sequence.frameRate) });
                start = end;
            }
            foreach (FlintCinematicCue cue in sequence.cues ?? new List<FlintCinematicCue>())
            {
                if (cue == null) continue;
                float time = FlintCinematicEvaluation.CueTime(sequence, cue);
                timeline.cues.Add(new FlintCinematicTimelineCue { id = cue.id, shotId = cue.shotId, kind = cue.kind.ToString(),
                    actorId = cue.actorId, value = cue.value, text = cue.text, atSeconds = time, endSeconds = time + cue.durationSeconds });
            }
            timeline.cues = timeline.cues.OrderBy(cue => cue.atSeconds).ToList();
            return timeline;
        }

        internal static void RequireValid(FlintCinematicSequence sequence)
        {
            FlintCinematicValidationReport report = FlintCinematicJson.Validate(sequence);
            if (!report.passed) throw new InvalidDataException(string.Join("\n", report.errors.Select(issue => issue.path + ": " + issue.detail)));
        }

        internal static string JsonPath(string path)
        {
            string absolute = Path.GetFullPath(Path.IsPathRooted(path) ? path : Path.Combine(FlintToolkitPaths.ProjectRoot(), path));
            if (!FlintToolkitPaths.IsInsideProject(absolute) || !absolute.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Cinematic JSON files must stay inside the Unity project and end in .json.");
            return absolute;
        }

        internal static string ReadProjectJson(string path) => ReadJson(path);

        private static string ReadJson(string path)
        {
            string absolute = JsonPath(path);
            if (!File.Exists(absolute)) throw new FileNotFoundException("Cinematic JSON was not found.", path);
            if (new FileInfo(absolute).Length > 8L * 1024L * 1024L) throw new InvalidDataException("Cinematic JSON exceeds 8 MB.");
            return File.ReadAllText(absolute);
        }

        internal static void WriteSpec(FlintCinematicSequence sequence, string absolute)
        {
            FlintToolkitPaths.WriteAtomic(absolute, WithSchema(FlintCinematicJson.Export(sequence), "cinematic.schema.json"));
            FlintToolkitPaths.WriteAtomic(Path.Combine(Path.GetDirectoryName(absolute), "cinematic.schema.json"), FlintCinematicSchema.Json);
        }
        private static void WriteBrief(string absolute, FlintCinematicDirectorBrief brief = null)
        {
            FlintToolkitPaths.WriteAtomic(absolute, WithSchema(JsonUtility.ToJson(brief ?? FlintCinematicDirector.Template(), true), "director-brief.schema.json"));
            FlintToolkitPaths.WriteAtomic(Path.Combine(Path.GetDirectoryName(absolute), "director-brief.schema.json"), FlintCinematicSchema.BriefJson);
        }
        private static string WithSchema(string json, string schema) => json.Insert(json.IndexOf('{') + 1, "\n    \"$schema\": \"./" + schema + "\",");
        private static string WriteTimeline(FlintCinematicSequence sequence)
        {
            string relative = FlintCinematicArtifacts.Root(sequence.sequenceId) + "/timeline.json";
            FlintToolkitPaths.WriteAtomic(FlintToolkitPaths.ProjectPath(relative), JsonUtility.ToJson(BuildTimeline(sequence), true));
            return relative;
        }
        private static void EnsureFolder(string folder)
        {
            if (string.IsNullOrEmpty(folder) || AssetDatabase.IsValidFolder(folder)) return;
            EnsureFolder(Path.GetDirectoryName(folder)?.Replace('\\', '/'));
            AssetDatabase.CreateFolder(Path.GetDirectoryName(folder)?.Replace('\\', '/'), Path.GetFileName(folder));
        }
        private static string SafeName(string value) => string.Concat((value ?? "cinematic").Select(c => char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '_'));
        private static string Result(string status, string id, string path, string message) => JsonUtility.ToJson(new FlintCinematicCommandResult
        { ok = true, status = status, sequenceId = id, path = path, message = message, artifacts = new List<string> { path } }, true);
    }
}
