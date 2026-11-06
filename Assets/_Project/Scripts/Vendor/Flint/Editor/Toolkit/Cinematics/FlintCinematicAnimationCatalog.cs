using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Flint.WorldBuilder.Editor
{
    /// <summary>
    /// Reads the Animator controllers behind a cutscene's actors (or every Animator in a scene) so an IDE agent can
    /// cue real states with known lengths, loops, root-motion speeds, events, and parameter types.
    /// </summary>
    internal static class FlintCinematicAnimationCatalog
    {
        /// <summary>One playable state with the objects needed to sample it.</summary>
        internal sealed class StateEntry
        {
            internal FlintAnimationStateInfo info;
            internal AnimatorState state;
            internal Motion motion;
            internal AnimationClip clip;
        }

        internal static FlintAnimationCatalogReport Build(FlintCinematicSequence sequence, FlintCinematicSceneContext context)
        {
            var report = new FlintAnimationCatalogReport { sequenceId = sequence.sequenceId, scenePath = context.Scene.path };
            foreach (FlintCinematicActor actor in sequence.actors ?? new List<FlintCinematicActor>())
                if (actor != null) report.actors.Add(Describe(actor.id, actor.sceneObjectPath, context.ResolveActor(actor.id), out _));
            return report;
        }

        internal static FlintAnimationCatalogReport BuildScene(Scene scene)
        {
            var report = new FlintAnimationCatalogReport { scenePath = scene.path };
            if (!scene.IsValid() || !scene.isLoaded) return report;
            foreach (GameObject root in scene.GetRootGameObjects())
                foreach (Animator animator in root.GetComponentsInChildren<Animator>(true))
                {
                    string path = HierarchyPath(animator.transform);
                    report.actors.Add(Describe(string.Empty, path, animator.transform, out _));
                }
            return report;
        }

        /// <summary>Describes the Animator under <paramref name="root"/>; entries carry the objects for pose sampling.</summary>
        internal static FlintAnimationActorInfo Describe(string actorId, string sceneObjectPath, Transform root, out List<StateEntry> entries)
        {
            entries = new List<StateEntry>();
            var info = new FlintAnimationActorInfo { actorId = actorId, sceneObjectPath = sceneObjectPath };
            if (root == null)
            {
                info.problem = string.IsNullOrWhiteSpace(sceneObjectPath)
                    ? "No sceneObjectPath; set it to the actor's scene object so Flint can read its Animator."
                    : "Scene object '" + sceneObjectPath + "' was not found in the cinematic's scene.";
                return info;
            }
            Animator animator = root.GetComponentInChildren<Animator>(true);
            if (animator == null) { info.problem = "No Animator on or under '" + HierarchyPath(root) + "'."; return info; }
            info.animatorPath = HierarchyPath(animator.transform);
            info.humanoid = animator.avatar != null && animator.avatar.isHuman;
            info.applyRootMotion = animator.applyRootMotion;
            RuntimeAnimatorController runtime = animator.runtimeAnimatorController;
            if (runtime == null) { info.problem = "The Animator has no controller."; return info; }
            info.controller = runtime.name;
            info.controllerPath = AssetDatabase.GetAssetPath(runtime);
            var overrides = new Dictionary<AnimationClip, AnimationClip>();
            RuntimeAnimatorController current = runtime;
            while (current is AnimatorOverrideController overrideController)
            {
                var pairs = new List<KeyValuePair<AnimationClip, AnimationClip>>();
                overrideController.GetOverrides(pairs);
                foreach (KeyValuePair<AnimationClip, AnimationClip> pair in pairs)
                    if (pair.Key != null && pair.Value != null && !overrides.ContainsKey(pair.Key)) overrides[pair.Key] = pair.Value;
                current = overrideController.runtimeAnimatorController;
            }
            var controller = current as AnimatorController;
            if (controller == null) { info.problem = "Controller '" + runtime.name + "' is not an editable AnimatorController."; return info; }
            AnimatorControllerLayer[] layers = controller.layers;
            for (int i = 0; i < layers.Length; i++)
            {
                AnimatorControllerLayer layer = layers[i];
                info.layers.Add(new FlintAnimationLayerInfo { index = i, name = layer.name, ikPass = layer.iKPass,
                    defaultWeight = i == 0 ? 1f : layer.defaultWeight, blending = layer.blendingMode.ToString(), syncedLayer = layer.syncedLayerIndex });
                if (layer.syncedLayerIndex >= 0)
                {
                    // A synced layer follows its source layer's current state and cannot be cued on its own; list the
                    // motions it swaps in so agents know what cueing the source state also plays.
                    if (layer.syncedLayerIndex < layers.Length && layers[layer.syncedLayerIndex].stateMachine != null)
                        SyncedMotions(layers[layer.syncedLayerIndex].stateMachine, layer, overrides, info.layers[i].syncedMotions);
                    continue;
                }
                if (layer.stateMachine != null) Walk(layer.stateMachine, layer.name, i, overrides, entries, true);
            }
            foreach (StateEntry entry in entries)
            {
                // Short names are only safe when unique on their layer; Animator hashes cannot tell sub-machine twins apart.
                bool unique = entries.Count(other => other.info.layer == entry.info.layer && other.info.name == entry.info.name) == 1;
                entry.info.cueValue = unique ? entry.info.name : entry.info.path;
                // With layer -1 the player plays the lowest layer that has the state, so a shadowed state needs its layer.
                entry.info.needsLayer = entries.Any(other => other.info.layer < entry.info.layer
                    && (other.info.name == entry.info.cueValue || other.info.path == entry.info.cueValue));
                info.states.Add(entry.info);
            }
            // Humanoid root motion is authored at human scale 1 and scaled by the rig's size when it plays.
            float scale = info.humanoid && animator.humanScale > 0.01f ? animator.humanScale : 1f;
            foreach (FlintAnimationStateInfo state in info.states) { state.rootSpeed *= scale; state.rootSpeedMin *= scale; }
            foreach (AnimatorControllerParameter parameter in controller.parameters)
                info.parameters.Add(new FlintAnimationParameterInfo { name = parameter.name, type = parameter.type.ToString(), defaultValue = DefaultValue(parameter) });
            info.readable = true;
            return info;
        }

        private static void Walk(AnimatorStateMachine machine, string prefix, int layer,
            Dictionary<AnimationClip, AnimationClip> overrides, List<StateEntry> entries, bool topLevel)
        {
            foreach (ChildAnimatorState child in machine.states)
            {
                AnimatorState state = child.state;
                if (state == null) continue;
                Motion motion = state.motion;
                var info = new FlintAnimationStateInfo
                {
                    name = state.name, path = prefix + "." + state.name, layer = layer, tag = state.tag, speed = state.speed,
                    isDefault = topLevel && machine.defaultState == state
                };
                AnimationClip clip = null;
                DescribeMotion(motion, overrides, info, ref clip);
                info.playSeconds = Mathf.Abs(info.speed) > 0.0001f ? info.clipSeconds / Mathf.Abs(info.speed) : 0f;
                // Where the controller takes the state on its own once it has played (the first exit-time transition).
                AnimatorStateTransition exit = (state.transitions ?? new AnimatorStateTransition[0])
                    .FirstOrDefault(transition => transition != null && transition.hasExitTime && !transition.mute);
                if (exit != null)
                {
                    info.next = exit.destinationState != null ? exit.destinationState.name
                        : exit.destinationStateMachine != null ? exit.destinationStateMachine.name : "Exit";
                    info.nextSeconds = exit.exitTime * info.playSeconds;
                }
                entries.Add(new StateEntry { info = info, state = state, motion = motion, clip = clip });
            }
            foreach (ChildAnimatorStateMachine child in machine.stateMachines)
                if (child.stateMachine != null)
                    Walk(child.stateMachine, prefix + "." + child.stateMachine.name, layer, overrides, entries, false);
        }

        private static void SyncedMotions(AnimatorStateMachine machine, AnimatorControllerLayer synced,
            Dictionary<AnimationClip, AnimationClip> overrides, List<string> motions)
        {
            foreach (ChildAnimatorState child in machine.states)
            {
                Motion motion = child.state != null ? synced.GetOverrideMotion(child.state) : null;
                if (motion == null) continue;
                if (motion is AnimationClip clip && overrides.TryGetValue(clip, out AnimationClip replacement)) motion = replacement;
                motions.Add(child.state.name + " → " + motion.name);
            }
            foreach (ChildAnimatorStateMachine child in machine.stateMachines)
                if (child.stateMachine != null) SyncedMotions(child.stateMachine, synced, overrides, motions);
        }

        private static void DescribeMotion(Motion motion, Dictionary<AnimationClip, AnimationClip> overrides, FlintAnimationStateInfo info, ref AnimationClip representative)
        {
            if (motion is AnimationClip clip)
            {
                if (overrides.TryGetValue(clip, out AnimationClip replacement)) clip = replacement;
                if (representative == null) representative = clip;
                if (string.IsNullOrEmpty(info.motion)) info.motion = clip.name;
                info.clipSeconds = Mathf.Max(info.clipSeconds, clip.length);
                info.loop |= clip.isLooping;
                Vector3 velocity = clip.averageSpeed;
                float speed = new Vector2(velocity.x, velocity.z).magnitude;
                info.rootSpeed = Mathf.Max(info.rootSpeed, speed);
                // A blend tree's slowest moving child bounds the speeds it can match without sliding.
                if (speed > 0.05f) info.rootSpeedMin = info.rootSpeedMin > 0f ? Mathf.Min(info.rootSpeedMin, speed) : speed;
                foreach (AnimationEvent animationEvent in clip.events)
                    info.events.Add(animationEvent.functionName + "@" + animationEvent.time.ToString("0.##", CultureInfo.InvariantCulture) + "s");
            }
            else if (motion is BlendTree tree)
            {
                if (!info.blendTree)
                {
                    info.blendTree = true;
                    info.blendParameter = tree.blendParameter;
                    info.motion = tree.name + " (blend tree on " + tree.blendParameter + ")";
                }
                foreach (ChildMotion child in tree.children) DescribeMotion(child.motion, overrides, info, ref representative);
            }
        }

        private static string DefaultValue(AnimatorControllerParameter parameter)
        {
            switch (parameter.type)
            {
                case AnimatorControllerParameterType.Float: return parameter.defaultFloat.ToString("0.###", CultureInfo.InvariantCulture);
                case AnimatorControllerParameterType.Int: return parameter.defaultInt.ToString(CultureInfo.InvariantCulture);
                case AnimatorControllerParameterType.Bool: return parameter.defaultBool ? "true" : "false";
                default: return string.Empty;
            }
        }

        internal static string HierarchyPath(Transform transform)
        {
            var names = new List<string>();
            for (Transform current = transform; current != null; current = current.parent) names.Insert(0, current.name);
            return string.Join("/", names);
        }

    }

    /// <summary>
    /// Poses a cutscene's actors in the editor for frames, previews, and physics audits: blocked actors move to their
    /// marks, and (when sampling) each actor's latest cued state, or its default state, is sampled with AnimationMode.
    /// Everything is restored on Dispose.
    /// </summary>
    internal sealed class FlintCinematicActorPreview : IDisposable
    {
        private sealed class Entry
        {
            internal FlintCinematicActor actor;
            internal Transform root;
            internal Animator animator;
            internal bool blocked;
            internal Vector3 position;
            internal Quaternion rotation;
            internal Vector3 animatorLocalPosition;
            internal Quaternion animatorLocalRotation;
            internal List<FlintCinematicAnimationCatalog.StateEntry> states;
        }

        private readonly FlintCinematicSequence sequence;
        private readonly List<Entry> entries = new List<Entry>();
        private readonly bool sampling;

        internal string SkippedReason { get; }

        internal FlintCinematicActorPreview(FlintCinematicSequence sequence, FlintCinematicSceneContext context, bool samplePoses)
        {
            this.sequence = sequence;
            foreach (FlintCinematicActor actor in sequence.actors ?? new List<FlintCinematicActor>())
            {
                if (actor == null) continue;
                Transform root = context.ResolveActor(actor.id);
                if (root == null) continue;
                bool blocked = FlintCinematicEvaluation.HasBlocking(sequence, actor.id);
                Animator animator = samplePoses ? root.GetComponentInChildren<Animator>(true) : null;
                if (!blocked && animator == null) continue;
                var entry = new Entry { actor = actor, root = root, animator = animator, blocked = blocked,
                    position = root.position, rotation = root.rotation };
                if (animator != null)
                {
                    entry.animatorLocalPosition = animator.transform.localPosition;
                    entry.animatorLocalRotation = animator.transform.localRotation;
                    FlintCinematicAnimationCatalog.Describe(actor.id, actor.sceneObjectPath, root, out entry.states);
                }
                entries.Add(entry);
            }
            if (samplePoses && entries.Any(entry => entry.animator != null))
            {
                // Never take over an Animation window recording or preview the user started.
                if (AnimationMode.InAnimationMode()) SkippedReason = "Animation Mode is already active, so poses were not sampled.";
                else { AnimationMode.StartAnimationMode(); sampling = true; }
            }
        }

        internal void Apply(float seconds)
        {
            if (sampling) AnimationMode.BeginSampling();
            try
            {
                foreach (Entry entry in entries)
                {
                    if (sampling && entry.animator != null && TryPose(entry, seconds, out AnimationClip clip, out float time))
                        AnimationMode.SampleAnimationClip(entry.animator.gameObject, clip, time);
                    // Clip root curves must not move the actor: the blocking (or the scene) owns its root.
                    if (entry.animator != null && entry.animator.transform != entry.root)
                        entry.animator.transform.SetLocalPositionAndRotation(entry.animatorLocalPosition, entry.animatorLocalRotation);
                    if (entry.blocked)
                    {
                        FlintCinematicEvaluation.ActorPose(sequence, entry.actor, seconds, out Vector3 position, out Quaternion rotation);
                        entry.root.SetPositionAndRotation(position, rotation);
                    }
                    else entry.root.SetPositionAndRotation(entry.position, entry.rotation);
                }
            }
            finally { if (sampling) AnimationMode.EndSampling(); }
            Physics.SyncTransforms();
        }

        /// <summary>The latest cued state at a time (or the base layer's default state) and the clip time to show.</summary>
        private bool TryPose(Entry entry, float seconds, out AnimationClip clip, out float time)
        {
            clip = null;
            time = 0f;
            FlintCinematicAnimationCatalog.StateEntry chosen = null;
            float started = 0f, offset = 0f;
            foreach (FlintCinematicCue cue in sequence.cues ?? new List<FlintCinematicCue>())
            {
                if (cue == null || cue.kind != FlintCinematicCueKind.Animation
                    || !string.Equals(cue.actorId, entry.actor.id, StringComparison.OrdinalIgnoreCase)) continue;
                float at = FlintCinematicEvaluation.CueTime(sequence, cue);
                if (at < 0f || at > seconds || (chosen != null && at < started)) continue;
                // Resolve the layer as the player does (lowest layer with the state); only the base layer sets the
                // whole-body pose, so overlay-layer gestures are left to playback.
                FlintCinematicAnimationCatalog.StateEntry state = entry.states.FirstOrDefault(candidate =>
                    (cue.layer < 0 || candidate.info.layer == cue.layer) && (candidate.info.path == cue.value || candidate.info.name == cue.value));
                if (state?.clip == null || state.info.layer != 0) continue;
                chosen = state;
                started = at;
                offset = Mathf.Max(0f, cue.offsetSeconds);
            }
            if (chosen == null)
            {
                chosen = entry.states.FirstOrDefault(candidate => candidate.info.layer == 0 && candidate.info.isDefault && candidate.clip != null);
                started = 0f;
                offset = 0f;
            }
            if (chosen?.clip == null || chosen.clip.length <= 0f) return false;
            clip = chosen.clip;
            float elapsed = (seconds - started) * (Mathf.Abs(chosen.info.speed) > 0.0001f ? chosen.info.speed : 1f) + offset;
            time = clip.isLooping ? Mathf.Repeat(elapsed, clip.length) : Mathf.Clamp(elapsed, 0f, clip.length);
            return true;
        }

        public void Dispose()
        {
            if (sampling) AnimationMode.StopAnimationMode();
            foreach (Entry entry in entries)
            {
                if (entry.root == null) continue;
                entry.root.SetPositionAndRotation(entry.position, entry.rotation);
                if (entry.animator != null && entry.animator.transform != entry.root)
                    entry.animator.transform.SetLocalPositionAndRotation(entry.animatorLocalPosition, entry.animatorLocalRotation);
            }
            Physics.SyncTransforms();
        }
    }
}
