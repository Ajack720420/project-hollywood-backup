using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Flint.WorldBuilder
{
    /// <summary>Animator helpers shared by cinematic playback, editor audits, and previews.</summary>
    public static class FlintCinematicAnimation
    {
        /// <summary>Layer that contains a state ("Draw" or "Upper Body.Draw"), honouring an explicit layer; -1 if none.</summary>
        public static int FindStateLayer(Animator animator, string state, int requestedLayer = -1)
        {
            if (animator == null || string.IsNullOrEmpty(state) || animator.runtimeAnimatorController == null) return -1;
            int hash = Animator.StringToHash(state);
            if (requestedLayer >= 0) return requestedLayer < animator.layerCount && animator.HasState(requestedLayer, hash) ? requestedLayer : -1;
            for (int layer = 0; layer < animator.layerCount; layer++)
                if (animator.HasState(layer, hash)) return layer;
            return -1;
        }

        /// <summary>Splits a Parameter cue value: "Draw" (trigger), "Armed=true", "Stance=2", or "Speed=1.5".</summary>
        public static bool TryParseParameter(string value, out string name, out string argument)
        {
            name = argument = string.Empty;
            if (string.IsNullOrWhiteSpace(value)) return false;
            int equals = value.IndexOf('=');
            name = (equals < 0 ? value : value.Substring(0, equals)).Trim();
            argument = equals < 0 ? string.Empty : value.Substring(equals + 1).Trim();
            return name.Length > 0;
        }

        /// <summary>Checks that an argument suits a parameter type; triggers take none (or "false" to reset).</summary>
        public static bool TryConvertParameter(AnimatorControllerParameterType type, string argument,
            out bool boolValue, out int intValue, out float floatValue)
        {
            boolValue = false; intValue = 0; floatValue = 0f;
            switch (type)
            {
                case AnimatorControllerParameterType.Trigger:
                    return argument.Length == 0 || argument.Equals("true", StringComparison.OrdinalIgnoreCase)
                        || argument.Equals("false", StringComparison.OrdinalIgnoreCase);
                case AnimatorControllerParameterType.Bool:
                    return bool.TryParse(argument, out boolValue);
                case AnimatorControllerParameterType.Int:
                    return int.TryParse(argument, NumberStyles.Integer, CultureInfo.InvariantCulture, out intValue);
                case AnimatorControllerParameterType.Float:
                    return float.TryParse(argument, NumberStyles.Float, CultureInfo.InvariantCulture, out floatValue)
                        && FlintCinematicEvaluation.IsFinite(floatValue);
                default: return false;
            }
        }

        /// <summary>Eye point of an actor: the humanoid head bone when available, otherwise 92% of staged height.</summary>
        public static Vector3 EyePoint(Transform root, Animator animator, Vector3 fallbackRoot, float height)
        {
            if (animator != null && animator.isHuman)
            {
                Transform head = animator.GetBoneTransform(HumanBodyBones.Head);
                if (head != null) return head.position + Vector3.up * height * 0.04f;
            }
            return (root != null ? root.position : fallbackRoot) + Vector3.up * height * 0.92f;
        }
    }

    /// <summary>
    /// Drives a playing sequence's actors: Animator states and parameters with timeline-accurate offsets, Move
    /// blocking (root motion is suppressed while the cutscene owns an actor), and LookAt head IK. Actors resolve
    /// from explicit bindings first, then from the sequence's sceneObjectPath values.
    /// </summary>
    internal sealed class FlintCinematicPerformance
    {
        private sealed class ActorState
        {
            internal FlintCinematicActor actor;
            internal Transform transform;
            internal Animator animator;
            internal AnimatorControllerParameter[] parameters;
            internal bool blocked;
            internal bool looks;
            internal bool rootMotionCaptured;
            internal bool originalRootMotion;
            internal FlintCinematicLookAtDriver driver;
            internal bool driverAdded;
        }

        private readonly FlintCinematicPlayer owner;
        private readonly Dictionary<string, ActorState> actors = new Dictionary<string, ActorState>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> warnings = new HashSet<string>(StringComparer.Ordinal);
        private FlintCinematicSequence sequence;
        private bool active;

        internal FlintCinematicPerformance(FlintCinematicPlayer owner) { this.owner = owner; }

        internal void Begin(FlintCinematicSequence target)
        {
            End();
            Reset(target);
            active = true;
            foreach (FlintCinematicActor actor in sequence?.actors ?? new List<FlintCinematicActor>())
            {
                if (actor == null || string.IsNullOrEmpty(actor.id)) continue;
                ActorState state = State(actor.id);
                state.blocked = FlintCinematicEvaluation.HasBlocking(sequence, actor.id);
                state.looks = HasCue(actor.id, FlintCinematicCueKind.LookAt);
                // The cutscene owns a blocked actor's root, so root motion must not push it off its marks.
                if (state.blocked && state.animator != null)
                {
                    state.originalRootMotion = state.animator.applyRootMotion;
                    state.rootMotionCaptured = true;
                    state.animator.applyRootMotion = false;
                }
            }
        }

        internal Transform ResolveTransform(string actorId)
        {
            if (owner.sequence != sequence) Reset(owner.sequence);
            return string.IsNullOrEmpty(actorId) ? null : State(actorId).transform;
        }

        internal Animator ResolveAnimator(string actorId) => string.IsNullOrEmpty(actorId) ? null : State(actorId).animator;

        internal AudioSource ResolveAudio(string actorId)
        {
            FlintCinematicActorBinding binding = Binding(actorId);
            return binding != null ? binding.audioSource : null;
        }

        /// <summary>Places blocked actors and updates look-at IK for a sequence time.</summary>
        internal void Apply(float seconds)
        {
            if (!active || sequence == null) return;
            foreach (ActorState state in actors.Values)
            {
                if (state.actor == null) continue;
                if (state.blocked && state.transform != null)
                {
                    FlintCinematicEvaluation.ActorPose(sequence, state.actor, seconds, out Vector3 position, out Quaternion rotation);
                    state.transform.SetPositionAndRotation(position, rotation);
                }
                if (state.looks && state.animator != null) ApplyLook(state, seconds);
            }
        }

        /// <summary>Plays Animation and Parameter cues; <paramref name="lateSeconds"/> keeps a late cue in sync with the timeline.</summary>
        internal void Dispatch(FlintCinematicCue cue, float lateSeconds)
        {
            if (!active || cue == null || string.IsNullOrEmpty(cue.actorId)) return;
            ActorState state = State(cue.actorId);
            if (cue.kind == FlintCinematicCueKind.Animation) PlayState(state, cue, Mathf.Max(0f, lateSeconds));
            else if (cue.kind == FlintCinematicCueKind.Parameter) SetParameter(state, cue);
        }

        /// <summary>
        /// Restores each actor's Animator to what the timeline implies at <paramref name="seconds"/> after a seek: the
        /// latest state per layer at its elapsed time, and the latest value of each non-trigger parameter.
        /// </summary>
        internal void Resync(float seconds)
        {
            if (!active || sequence?.cues == null) return;
            var latestStates = new Dictionary<string, (FlintCinematicCue cue, float time, int layer)>(StringComparer.OrdinalIgnoreCase);
            var latestParameters = new Dictionary<string, FlintCinematicCue>(StringComparer.Ordinal);
            foreach (FlintCinematicCue cue in sequence.cues)
            {
                if (cue == null || string.IsNullOrEmpty(cue.actorId)) continue;
                float time = FlintCinematicEvaluation.CueTime(sequence, cue);
                if (!FlintCinematicEvaluation.IsFinite(time) || time < 0f || time > seconds) continue;
                Animator animator = State(cue.actorId).animator;
                if (cue.kind == FlintCinematicCueKind.Animation)
                {
                    int layer = FlintCinematicAnimation.FindStateLayer(animator, cue.value, cue.layer);
                    if (layer < 0) continue;
                    string key = cue.actorId + "#" + layer;
                    if (!latestStates.TryGetValue(key, out var current) || time >= current.time) latestStates[key] = (cue, time, layer);
                }
                else if (cue.kind == FlintCinematicCueKind.Parameter && FlintCinematicAnimation.TryParseParameter(cue.value, out string name, out _))
                    latestParameters[cue.actorId.ToLowerInvariant() + "#" + name] = cue;
            }
            foreach (var entry in latestStates.Values)
            {
                Animator animator = State(entry.cue.actorId).animator;
                if (Ready(animator))
                    animator.CrossFadeInFixedTime(entry.cue.value, 0f, entry.layer, Mathf.Max(0f, entry.cue.offsetSeconds) + (seconds - entry.time), 0f);
            }
            foreach (FlintCinematicCue cue in latestParameters.Values)
            {
                ActorState state = State(cue.actorId);
                if (Parameter(state, cue, out AnimatorControllerParameter parameter, out _) && parameter.type != AnimatorControllerParameterType.Trigger)
                    SetParameter(state, cue);
            }
        }

        internal void End()
        {
            foreach (ActorState state in actors.Values)
            {
                if (state.rootMotionCaptured && state.animator != null) state.animator.applyRootMotion = state.originalRootMotion;
                state.rootMotionCaptured = false;
                if (state.driver != null)
                {
                    state.driver.weight = 0f;
                    if (state.driverAdded)
                    {
                        if (Application.isPlaying) UnityEngine.Object.Destroy(state.driver);
                        else UnityEngine.Object.DestroyImmediate(state.driver);
                    }
                }
                state.driver = null;
                state.driverAdded = false;
            }
            active = false;
        }

        private void Reset(FlintCinematicSequence target)
        {
            actors.Clear();
            warnings.Clear();
            sequence = target;
        }

        private ActorState State(string actorId)
        {
            if (actors.TryGetValue(actorId, out ActorState state)) return state;
            state = new ActorState { actor = FlintCinematicEvaluation.FindActor(sequence, actorId) };
            FlintCinematicActorBinding binding = Binding(actorId);
            state.transform = binding?.target != null ? binding.target : FindInScenes(state.actor?.sceneObjectPath);
            state.animator = binding?.animator != null ? binding.animator
                : state.transform != null ? state.transform.GetComponentInChildren<Animator>(true) : null;
            actors[actorId] = state;
            return state;
        }

        private FlintCinematicActorBinding Binding(string actorId)
        {
            if (owner.actorBindings == null) return null;
            foreach (FlintCinematicActorBinding binding in owner.actorBindings)
                if (binding != null && string.Equals(binding.actorId, actorId, StringComparison.OrdinalIgnoreCase)) return binding;
            return null;
        }

        /// <summary>Finds a root-relative path in the sequence's scene, the player's scene, then any loaded scene.</summary>
        private Transform FindInScenes(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return null;
            string[] parts = path.Trim('/').Split('/');
            var scenes = new List<Scene>();
            if (!string.IsNullOrEmpty(sequence?.scenePath)) scenes.Add(SceneManager.GetSceneByPath(sequence.scenePath));
            scenes.Add(owner.gameObject.scene);
            for (int i = 0; i < SceneManager.sceneCount; i++) scenes.Add(SceneManager.GetSceneAt(i));
            foreach (Scene scene in scenes)
            {
                if (!scene.IsValid() || !scene.isLoaded) continue;
                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    if (root.name != parts[0]) continue;
                    Transform found = parts.Length == 1 ? root.transform : root.transform.Find(string.Join("/", parts, 1, parts.Length - 1));
                    if (found != null) return found;
                }
            }
            return null;
        }

        private bool HasCue(string actorId, FlintCinematicCueKind kind)
        {
            foreach (FlintCinematicCue cue in sequence?.cues ?? new List<FlintCinematicCue>())
                if (cue != null && cue.kind == kind && string.Equals(cue.actorId, actorId, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private static bool Ready(Animator animator) =>
            animator != null && animator.isActiveAndEnabled && animator.runtimeAnimatorController != null;

        private void PlayState(ActorState state, FlintCinematicCue cue, float lateSeconds)
        {
            if (!Ready(state.animator) || string.IsNullOrEmpty(cue.value)) { Warn(cue, "has no active Animator with a controller to play '" + cue.value + "'"); return; }
            int layer = FlintCinematicAnimation.FindStateLayer(state.animator, cue.value, cue.layer);
            if (layer < 0) { Warn(cue, "cannot find state '" + cue.value + "'" + (cue.layer >= 0 ? " on layer " + cue.layer : string.Empty) + "; run 'cinematic animations' for the real state names"); return; }
            state.animator.CrossFadeInFixedTime(cue.value, Mathf.Max(0f, cue.blendSeconds), layer, Mathf.Max(0f, cue.offsetSeconds) + lateSeconds, 0f);
        }

        private void SetParameter(ActorState state, FlintCinematicCue cue)
        {
            if (!Ready(state.animator)) { Warn(cue, "has no active Animator to set '" + cue.value + "'"); return; }
            if (!Parameter(state, cue, out AnimatorControllerParameter parameter, out string argument)) return;
            if (!FlintCinematicAnimation.TryConvertParameter(parameter.type, argument, out bool boolValue, out int intValue, out float floatValue))
            { Warn(cue, "cannot set " + parameter.type + " parameter '" + parameter.name + "' to '" + argument + "'"); return; }
            switch (parameter.type)
            {
                case AnimatorControllerParameterType.Trigger:
                    if (argument.Equals("false", StringComparison.OrdinalIgnoreCase)) state.animator.ResetTrigger(parameter.name);
                    else state.animator.SetTrigger(parameter.name);
                    break;
                case AnimatorControllerParameterType.Bool: state.animator.SetBool(parameter.name, boolValue); break;
                case AnimatorControllerParameterType.Int: state.animator.SetInteger(parameter.name, intValue); break;
                case AnimatorControllerParameterType.Float: state.animator.SetFloat(parameter.name, floatValue); break;
            }
        }

        private bool Parameter(ActorState state, FlintCinematicCue cue, out AnimatorControllerParameter parameter, out string argument)
        {
            parameter = null;
            if (!FlintCinematicAnimation.TryParseParameter(cue.value, out string name, out argument)) { Warn(cue, "needs a parameter name"); return false; }
            if (!Ready(state.animator)) return false;
            if (state.parameters == null) state.parameters = state.animator.parameters;
            foreach (AnimatorControllerParameter candidate in state.parameters)
                if (candidate.name == name) { parameter = candidate; return true; }
            foreach (AnimatorControllerParameter candidate in state.parameters)
                if (string.Equals(candidate.name, name, StringComparison.OrdinalIgnoreCase)) { parameter = candidate; return true; }
            Warn(cue, "cannot find Animator parameter '" + name + "'");
            return false;
        }

        private void ApplyLook(ActorState state, float seconds)
        {
            FlintCinematicLook look = FlintCinematicEvaluation.EvaluateLook(sequence, state.actor.id, seconds);
            if (state.driver == null)
            {
                if (look.weight <= 0f) return;
                state.driver = state.animator.GetComponent<FlintCinematicLookAtDriver>();
                if (state.driver == null)
                {
                    state.driver = state.animator.gameObject.AddComponent<FlintCinematicLookAtDriver>();
                    state.driverAdded = true;
                }
            }
            state.driver.weight = look.weight;
            if (look.weight <= 0f || string.IsNullOrEmpty(look.targetActorId)) return;
            Vector3 target = EyesOf(look.targetActorId, seconds);
            if (!string.IsNullOrEmpty(look.previousTargetActorId) && look.targetBlend < 1f)
                target = Vector3.Lerp(EyesOf(look.previousTargetActorId, seconds), target, look.targetBlend);
            state.driver.target = target;
        }

        private Vector3 EyesOf(string actorId, float seconds)
        {
            ActorState state = State(actorId);
            if (state.actor == null) return state.transform != null ? state.transform.position : Vector3.zero;
            Vector3 staged = FlintCinematicEvaluation.ActorPosition(sequence, state.actor, seconds);
            return FlintCinematicAnimation.EyePoint(state.transform, state.animator, staged, state.actor.height);
        }

        private void Warn(FlintCinematicCue cue, string problem)
        {
            string key = cue.id + "|" + problem;
            if (warnings.Add(key)) Debug.LogWarning("Flint cinematic '" + sequence?.sequenceId + "' cue '" + cue.id + "' (" + cue.actorId + ") " + problem + ".", owner);
        }
    }
}
