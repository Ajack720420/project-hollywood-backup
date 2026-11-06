using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using UnityEngine;

namespace Flint.WorldBuilder.Editor
{
    [Serializable]
    internal sealed class FlintAnimationStateInfo
    {
        // The value to put in an Animation cue: the short name when unique in the controller, else the full path.
        public string cueValue;
        public string name;
        public string path;
        public int layer;
        public string tag;
        public float speed;
        public string motion;
        public bool blendTree;
        // The parameter a blend-tree state blends on (empty for a single clip).
        public string blendParameter = string.Empty;
        public float clipSeconds;
        // Seconds the state takes to play once at its speed (0 when its speed is 0).
        public float playSeconds;
        public bool loop;
        // Horizontal root-motion speed in metres per second (the fastest child of a blend tree); 0 for in-place clips.
        public float rootSpeed;
        // The slowest moving clip's root speed; equals rootSpeed unless the state is a blend tree.
        public float rootSpeedMin;
        public bool isDefault;
        // True when a lower layer has a state the cue value also names, so cues must set this state's layer.
        public bool needsLayer;
        // The state an exit-time transition moves to on its own, and when (seconds after the state starts).
        public string next = string.Empty;
        public float nextSeconds;
        public List<string> events = new List<string>();
    }

    [Serializable]
    internal sealed class FlintAnimationLayerInfo
    {
        public int index;
        public string name;
        public bool ikPass;
        public float defaultWeight;
        public string blending;
        // The layer this one is synced to (-1 when independent), and the motions it substitutes for that layer's states.
        public int syncedLayer;
        public List<string> syncedMotions = new List<string>();
    }

    [Serializable]
    internal sealed class FlintAnimationParameterInfo
    {
        public string name;
        public string type;
        public string defaultValue;
    }

    [Serializable]
    internal sealed class FlintAnimationActorInfo
    {
        public string actorId;
        public string sceneObjectPath;
        public string animatorPath;
        public bool readable;
        public string problem;
        public bool humanoid;
        public bool applyRootMotion;
        public string controller;
        public string controllerPath;
        public List<FlintAnimationLayerInfo> layers = new List<FlintAnimationLayerInfo>();
        public List<FlintAnimationStateInfo> states = new List<FlintAnimationStateInfo>();
        public List<FlintAnimationParameterInfo> parameters = new List<FlintAnimationParameterInfo>();

        internal FlintAnimationStateInfo FindState(string value, int layer)
        {
            if (string.IsNullOrEmpty(value)) return null;
            // Unity resolves Animator state names by exact hash, so matching is case-sensitive.
            return states.FirstOrDefault(state => (layer < 0 || state.layer == layer) && (state.path == value || state.name == value));
        }

        internal FlintAnimationParameterInfo FindParameter(string name) => parameters.FirstOrDefault(parameter => parameter.name == name);
    }

    [Serializable]
    internal sealed class FlintAnimationCatalogReport
    {
        public string schema = "flint-cinematic-animations.v1";
        public string sequenceId;
        public string scenePath;
        public List<FlintAnimationActorInfo> actors = new List<FlintAnimationActorInfo>();
    }

    internal struct FlintPerformanceIssue
    {
        public string severity;
        public string code;
        public string shotId;
        public int cost;
        public string detail;
        public string action;
        public string[] fields;
    }

    /// <summary>
    /// Animation facts and checks that need no Unity editor APIs: catalog rendering for agents, and the audit of
    /// performance cues against an actor's controller description.
    /// </summary>
    internal static class FlintCinematicPerformanceAudit
    {
        /// <summary>
        /// Checks Animation, Parameter, LookAt, and Move cues against the actors' real Animator controllers: missing
        /// states and parameters, values that do not fit a parameter's type, look-ats the rig cannot perform, and
        /// moves whose speed does not match the locomotion clip (sliding or gliding feet).
        /// </summary>
        internal static List<FlintPerformanceIssue> Check(FlintCinematicSequence sequence, Func<string, FlintAnimationActorInfo> infoFor)
        {
            var report = new List<FlintPerformanceIssue>();
            List<FlintCinematicCue> cues = sequence.cues ?? new List<FlintCinematicCue>();
            if (!cues.Any(cue => cue != null && cue.kind >= FlintCinematicCueKind.Animation)) return report;
            var unverified = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < cues.Count; i++)
            {
                FlintCinematicCue cue = cues[i];
                if (cue == null || string.IsNullOrEmpty(cue.actorId) || cue.kind < FlintCinematicCueKind.Animation) continue;
                string path = "cues[" + i + "]";
                FlintAnimationActorInfo info = infoFor(cue.actorId);
                if (!info.readable)
                {
                    if (cue.kind != FlintCinematicCueKind.Move && unverified.Add(cue.actorId))
                        Add(report, "info", "animation", "animation_unverified", cue.shotId, 0,
                            "Performance cues for '" + cue.actorId + "' cannot be checked: " + info.problem,
                            "Set the actor's sceneObjectPath, then run `cinematic animations` for its states and parameters.", ActorField(sequence, cue.actorId));
                    continue;
                }
                switch (cue.kind)
                {
                    case FlintCinematicCueKind.Animation:
                        FlintAnimationStateInfo state = info.FindState(cue.value, cue.layer);
                        if (state == null)
                        {
                            string closest = Closest(cue.value, info.states.Select(item => item.cueValue));
                            Add(report, "error", "animation", "animation_state_missing", cue.shotId, 10,
                                "'" + cue.actorId + "' has no state '" + cue.value + "'" + (cue.layer >= 0 ? " on layer " + cue.layer : string.Empty)
                                + " in " + info.controller + "." + (closest != null ? " Closest: " + closest + "." : string.Empty),
                                "Use a Cue value from animations.md.", path + ".value", path + ".layer");
                            break;
                        }
                        List<FlintAnimationStateInfo> twins = info.states.Where(item => item.layer == state.layer && item.name == cue.value).ToList();
                        if (twins.Count > 1)
                            Add(report, "warning", "animation", "animation_state_ambiguous", cue.shotId, 4,
                                "'" + cue.value + "' names " + twins.Count + " states on layer " + state.layer + " of " + info.controller
                                + " (" + string.Join(", ", twins.Select(item => item.path)) + "); Unity may play either.",
                                "Use the full path as the value.", path + ".value");
                        FlintAnimationLayerInfo layer = info.layers.FirstOrDefault(item => item.index == state.layer);
                        if (layer != null && layer.index > 0 && layer.defaultWeight <= 0.001f)
                            Add(report, "warning", "animation", "animation_layer_silent", cue.shotId, 4,
                                "'" + state.cueValue + "' is on layer " + layer.index + " (" + layer.name + "), whose weight is 0, so it plays without moving '" + cue.actorId + "'.",
                                "Raise the layer's default weight in " + info.controller + ", or cue a base-layer state.", path + ".layer");
                        CheckHeldPose(report, sequence, cue, state, info);
                        break;
                    case FlintCinematicCueKind.Parameter:
                        FlintCinematicAnimation.TryParseParameter(cue.value, out string name, out string argument);
                        FlintAnimationParameterInfo parameter = info.FindParameter(name);
                        if (parameter == null)
                        {
                            string closest = Closest(name, info.parameters.Select(item => item.name));
                            Add(report, "error", "animation", "animation_parameter_missing", cue.shotId, 10,
                                "'" + cue.actorId + "' has no parameter '" + name + "' in " + info.controller + "." + (closest != null ? " Closest: " + closest + "." : string.Empty),
                                "Use a parameter listed in animations.md.", path + ".value");
                        }
                        else if (Enum.TryParse(parameter.type, out AnimatorControllerParameterType type)
                            && !FlintCinematicAnimation.TryConvertParameter(type, argument, out _, out _, out _))
                            Add(report, "error", "animation", "animation_parameter_value", cue.shotId, 8,
                                "'" + parameter.name + "' is a " + parameter.type + "; '" + argument + "' is not a valid value.",
                                type == AnimatorControllerParameterType.Trigger ? "Use the bare trigger name." : "Use Name=value with a " + parameter.type.ToLowerInvariant() + " value.",
                                path + ".value");
                        break;
                    case FlintCinematicCueKind.LookAt:
                        if (!info.humanoid)
                            Add(report, "warning", "animation", "look_at_unavailable", cue.shotId, 4,
                                "'" + cue.actorId + "' has a generic rig, so LookAt head IK has no effect.",
                                "Use a humanoid Avatar, or turn the head with an Animation cue.", path);
                        else if (!info.layers.Any(layer => layer.ikPass))
                            Add(report, "warning", "animation", "look_at_needs_ik_pass", cue.shotId, 4,
                                "No layer of " + info.controller + " has IK Pass enabled, so LookAt has no effect on '" + cue.actorId + "'.",
                                "Enable IK Pass on the controller's base layer.", path);
                        break;
                    case FlintCinematicCueKind.Move:
                        CheckLocomotion(report, sequence, cue, path, info);
                        break;
                }
            }
            return report;
        }

        private static void CheckLocomotion(List<FlintPerformanceIssue> report, FlintCinematicSequence sequence, FlintCinematicCue move,
            string path, FlintAnimationActorInfo info)
        {
            FlintCinematicActor actor = FlintCinematicEvaluation.FindActor(sequence, move.actorId);
            float start = FlintCinematicEvaluation.CueTime(sequence, move);
            if (actor == null || start < 0f || move.durationSeconds <= 0.05f) return;
            FlintCinematicEvaluation.ActorPose(sequence, actor, start, out Vector3 from, out Quaternion _);
            Vector3 travel = move.position - from;
            float distance = new Vector2(travel.x, travel.z).magnitude;
            if (distance < 0.2f) return;
            float speed = distance / move.durationSeconds;
            // The state playing as the walk begins: the latest Animation cue up to just after the move starts.
            FlintAnimationStateInfo playing = null;
            float playingAt = float.NegativeInfinity;
            foreach (FlintCinematicCue cue in sequence.cues)
            {
                if (cue == null || cue.kind != FlintCinematicCueKind.Animation || !string.Equals(cue.actorId, move.actorId, StringComparison.OrdinalIgnoreCase)) continue;
                float at = FlintCinematicEvaluation.CueTime(sequence, cue);
                if (at < 0f || at > start + 0.25f || at < playingAt) continue;
                FlintAnimationStateInfo state = info.FindState(cue.value, cue.layer);
                if (state == null) continue;
                playing = state;
                playingAt = at;
            }
            if (playing == null) playing = info.states.FirstOrDefault(state => state.layer == 0 && state.isDefault);
            FlintAnimationStateInfo locomotion = info.states.Where(state => state.rootSpeed > 0.3f)
                .OrderBy(state => Mathf.Abs(state.rootSpeed - speed)).FirstOrDefault();
            string pace = distance.ToString("0.00") + " m in " + move.durationSeconds.ToString("0.00") + " s (" + speed.ToString("0.00") + " m/s)";
            if (playing != null && playing.rootSpeed > 0.3f)
            {
                // A blend tree covers the range between its slowest and fastest moving clips once its parameter is set.
                float slowest = playing.blendTree && playing.rootSpeedMin > 0f ? playing.rootSpeedMin : playing.rootSpeed;
                if (speed < slowest * 0.75f || speed > playing.rootSpeed * 1.33f)
                {
                    float matched = speed < slowest ? slowest : playing.rootSpeed;
                    string travels = playing.blendTree && slowest < playing.rootSpeed
                        ? "covers " + slowest.ToString("0.00") + "–" + playing.rootSpeed.ToString("0.00") + " m/s"
                        : "travels " + playing.rootSpeed.ToString("0.00") + " m/s";
                    Add(report, "warning", "animation", "foot_sliding", move.shotId, 4,
                        "'" + move.actorId + "' moves " + pace + " while '" + playing.cueValue + "' " + travels + ", so its feet slide.",
                        "Set durationSeconds to " + (distance / matched).ToString("0.00") + " s"
                        + (locomotion != null && locomotion != playing ? ", or play '" + locomotion.cueValue + "' (" + locomotion.rootSpeed.ToString("0.00") + " m/s)" : string.Empty) + ".",
                        path + ".durationSeconds");
                }
            }
            else if (locomotion != null)
                Add(report, "warning", "animation", "actor_glides", move.shotId, 4,
                    "'" + move.actorId + "' moves " + pace + " while playing " + (playing != null ? "'" + playing.cueValue + "'" : "no state") + ", which has no root motion, so it glides.",
                    "Cue '" + locomotion.cueValue + "' as the move starts and set durationSeconds to " + (distance / locomotion.rootSpeed).ToString("0.00") + " s.", path);
        }

        /// <summary>
        /// A state that plays once with no exit-time transition freezes on its last frame until the next cue on its
        /// layer, which reads as a stall when the gap is long.
        /// </summary>
        private static void CheckHeldPose(List<FlintPerformanceIssue> report, FlintCinematicSequence sequence, FlintCinematicCue cue,
            FlintAnimationStateInfo state, FlintAnimationActorInfo info)
        {
            if (state.loop || !string.IsNullOrEmpty(state.next) || state.playSeconds <= 0f) return;
            float start = FlintCinematicEvaluation.CueTime(sequence, cue);
            if (start < 0f) return;
            float ends = start + Mathf.Max(0f, state.playSeconds - cue.offsetSeconds);
            float until = FlintCinematicEvaluation.Duration(sequence);
            foreach (FlintCinematicCue other in sequence.cues)
            {
                if (other == null || other == cue || other.kind != FlintCinematicCueKind.Animation
                    || !string.Equals(other.actorId, cue.actorId, StringComparison.OrdinalIgnoreCase)) continue;
                float at = FlintCinematicEvaluation.CueTime(sequence, other);
                FlintAnimationStateInfo next = info.FindState(other.value, other.layer);
                if (at > start && at < until && next != null && next.layer == state.layer) until = at;
            }
            float held = until - ends;
            if (held < 0.75f) return;
            Add(report, "info", "animation", "animation_holds_pose", cue.shotId, 0,
                "'" + state.cueValue + "' plays once and ends at " + ends.ToString("0.0#") + " s, so '" + cue.actorId + "' holds its last frame for "
                + held.ToString("0.0#") + " s.",
                "If the hold is not intended, cue the next state (often an idle) at " + ends.ToString("0.0#") + " s.", "cues");
        }

        private static string ActorField(FlintCinematicSequence sequence, string actorId)
        {
            int index = (sequence.actors ?? new List<FlintCinematicActor>()).FindIndex(actor => actor != null && string.Equals(actor.id, actorId, StringComparison.OrdinalIgnoreCase));
            return index >= 0 ? "actors[" + index + "].sceneObjectPath" : "cues";
        }

        /// <summary>The closest candidate by edit distance, when it is plausibly a typo.</summary>
        internal static string Closest(string value, IEnumerable<string> candidates)
        {
            if (string.IsNullOrEmpty(value)) return null;
            string best = null;
            int bestDistance = int.MaxValue;
            foreach (string candidate in candidates)
            {
                if (string.IsNullOrEmpty(candidate)) continue;
                int distance = EditDistance(value.ToLowerInvariant(), candidate.ToLowerInvariant());
                if (distance < bestDistance) { best = candidate; bestDistance = distance; }
            }
            return best != null && bestDistance <= Math.Max(2, value.Length / 3) ? best : null;
        }

        private static int EditDistance(string a, string b)
        {
            var row = new int[b.Length + 1];
            for (int j = 0; j <= b.Length; j++) row[j] = j;
            for (int i = 1; i <= a.Length; i++)
            {
                int diagonal = row[0];
                row[0] = i;
                for (int j = 1; j <= b.Length; j++)
                {
                    int above = row[j];
                    row[j] = Math.Min(Math.Min(row[j] + 1, row[j - 1] + 1), diagonal + (a[i - 1] == b[j - 1] ? 0 : 1));
                    diagonal = above;
                }
            }
            return row[b.Length];
        }

        private static void Add(List<FlintPerformanceIssue> report, string severity, string category, string code, string shotId, int cost,
            string detail, string action, params string[] fields)
        {
            report.Add(new FlintPerformanceIssue { severity = severity, code = code, shotId = shotId, cost = cost, detail = detail, action = action, fields = fields });
        }

        internal static string CatalogMarkdown(FlintAnimationCatalogReport report, string title)
        {
            var text = new StringBuilder("# " + title + "\n\n");
            text.AppendLine("Use **Cue value** in Animation cues (`\"kind\": \"Animation\", \"value\": ...`); when the layer says *set `layer`*, also set the cue's layer, because layer -1 plays the lowest layer that has the state. **Plays** says whether a state loops, where the controller sends it on its own, or that it holds its last frame, so time the next cue from **Seconds**. For Move cues, set durationSeconds to distance ÷ the locomotion state's root speed so feet do not slide; in-place clips show no root speed. LookAt needs a humanoid rig and a layer with IK Pass. Parameter cues take `Name` (trigger) or `Name=value`.").AppendLine();
            if (report.actors.Count == 0) text.AppendLine("No Animators found.");
            foreach (FlintAnimationActorInfo actor in report.actors)
            {
                text.Append("## ").Append(string.IsNullOrEmpty(actor.actorId) ? actor.sceneObjectPath : actor.actorId);
                if (!string.IsNullOrEmpty(actor.actorId) && !string.IsNullOrEmpty(actor.sceneObjectPath)) text.Append(" — `").Append(actor.sceneObjectPath).Append('`');
                text.AppendLine().AppendLine();
                if (!actor.readable) { text.Append("Not readable: ").AppendLine(actor.problem).AppendLine(); continue; }
                text.Append("Animator `").Append(actor.animatorPath).Append("` · ").Append(actor.humanoid ? "humanoid" : "generic")
                    .Append(" · root motion ").Append(actor.applyRootMotion ? "on" : "off").Append(" · controller ").Append(actor.controller);
                if (!string.IsNullOrEmpty(actor.controllerPath)) text.Append(" (`").Append(actor.controllerPath).Append("`)");
                text.AppendLine().AppendLine();
                text.Append("Layers: ").AppendLine(string.Join(" · ", actor.layers.Select(layer => layer.index + " " + layer.name
                    + (layer.ikPass ? " (IK pass)" : string.Empty) + (layer.index > 0 ? " weight " + F(layer.defaultWeight) + " " + layer.blending : string.Empty)
                    + (layer.syncedLayer >= 0 ? " synced to " + layer.syncedLayer + (layer.syncedMotions.Count > 0 ? " (" + string.Join(", ", layer.syncedMotions) + ")" : string.Empty) : string.Empty))));
                text.AppendLine().AppendLine("| Cue value | Layer | Motion | Seconds | Plays | Root speed | Events |").AppendLine("| --- | --- | --- | --- | --- | --- | --- |");
                foreach (FlintAnimationStateInfo state in actor.states)
                {
                    string seconds = F(state.clipSeconds) + (Mathf.Abs(state.speed - 1f) > 0.001f ? " at speed " + F(state.speed) + " → " + F(state.playSeconds) : string.Empty);
                    string plays = string.IsNullOrEmpty(state.motion) ? "empty" : state.loop ? "loop" : "once";
                    if (!string.IsNullOrEmpty(state.next)) plays += ", then " + state.next + " at " + F(state.nextSeconds) + " s";
                    else if (!state.loop && !string.IsNullOrEmpty(state.motion)) plays += ", holds last frame";
                    string speed = state.rootSpeed <= 0.05f ? "–"
                        : state.blendTree && state.rootSpeedMin > 0f && state.rootSpeedMin < state.rootSpeed - 0.05f
                            ? F(state.rootSpeedMin) + "–" + F(state.rootSpeed) + " m/s via `" + state.blendParameter + "`"
                            : F(state.rootSpeed) + " m/s";
                    text.Append("| `").Append(state.cueValue).Append('`').Append(state.isDefault ? " (default)" : string.Empty)
                        .Append(" | ").Append(state.layer).Append(state.needsLayer ? " (set `layer`)" : string.Empty)
                        .Append(" | ").Append(state.motion ?? "none").Append(" | ").Append(seconds)
                        .Append(" | ").Append(plays).Append(" | ").Append(speed)
                        .Append(" | ").Append(string.Join(", ", state.events)).AppendLine(" |");
                }
                text.AppendLine().Append("Parameters: ").AppendLine(actor.parameters.Count == 0 ? "none"
                    : string.Join(" · ", actor.parameters.Select(parameter => "`" + parameter.name + "` " + parameter.type
                        + (string.IsNullOrEmpty(parameter.defaultValue) ? string.Empty : " (" + parameter.defaultValue + ")")))).AppendLine();
            }
            return text.ToString();
        }

        private static string F(float value) => value.ToString("0.##", CultureInfo.InvariantCulture);
    }
}
