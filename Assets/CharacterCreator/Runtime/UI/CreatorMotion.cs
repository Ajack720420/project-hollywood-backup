using System;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace SlopCreator.CharacterCreator
{
    /// <summary>One move the creator can play on its character (idle, walk, jog, sprint).</summary>
    [Serializable]
    public sealed class CreatorMotionClip
    {
        public string id;
        public string label;
        [Tooltip("A Humanoid clip made in place (Assets/CharacterCreator/Motion, imported by MotionImportPostprocessor).")]
        public AnimationClip clip;

        public bool Usable => clip != null && clip.isHumanMotion && clip.length > 0.01f && !string.IsNullOrEmpty(id);
    }

    /// <summary>
    /// Plays a Humanoid clip in place on the creator's character (2026-12-06, the owner: "let me see the characters in motion ... right
    /// there"): the same set-up as the motion films (Editor/MotionPreview: a PlayableGraph on the prefab's controller-less Animator, foot IK
    /// and root motion off), stepped by the creator's Update so the LateUpdates that follow the pose (GarmentPose, HairSway, the strand
    /// hair, the hat / glasses fit) see this frame's pose. The clips travel in place, so the character stays on the stage.
    /// Stopping puts the creator's relaxed pose back (<see cref="CreatorPose.Relax"/>).
    /// </summary>
    public sealed class CreatorMotion : IDisposable
    {
        PlayableGraph _graph;
        AnimationClipPlayable _player;
        Animator _animator;
        CreatorMotionClip _motion;
        double _time;

        /// <summary>The move playing now, or null (standing still).</summary>
        public CreatorMotionClip Playing => _graph.IsValid() ? _motion : null;
        /// <summary>The animator the move plays on (null when still).</summary>
        public Animator Target => _graph.IsValid() ? _animator : null;
        /// <summary>Seconds into the move's cycle.</summary>
        public double Time => _time;

        /// <summary>Play <paramref name="motion"/> on <paramref name="character"/> (from the start of its cycle unless it is the move playing
        /// already on that character). False when the character has no Humanoid avatar or the clip can't play.</summary>
        public bool Play(GameObject character, CreatorMotionClip motion)
        {
            if (character == null || motion == null || !motion.Usable) return false;
            var animator = character.GetComponent<Animator>();
            if (animator == null || animator.avatar == null || !animator.avatar.isHuman) return false;
            if (_graph.IsValid() && _animator == animator && _motion == motion) return true;
            bool sameCharacter = _graph.IsValid() && _animator == animator;
            Release();
            if (!sameCharacter) _time = 0.0;
            else _time %= motion.clip.length;
            _animator = animator;
            _motion = motion;
            animator.applyRootMotion = false;   // the clips are in place: the character stays on its spot
            // the imported model's Animator skips writing bones when no camera saw it (a batch test, a minimised window): always pose it
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            _graph = PlayableGraph.Create("CreatorMotion");
            _graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            var output = AnimationPlayableOutput.Create(_graph, "motion", animator);
            _player = AnimationClipPlayable.Create(_graph, motion.clip);
            _player.SetApplyFootIK(false);
            output.SetSourcePlayable(_player);
            Evaluate();
            return true;
        }

        /// <summary>Advance the move by <paramref name="dt"/> seconds of its own time (looping) and pose the character.</summary>
        public void Tick(float dt)
        {
            if (!_graph.IsValid()) return;
            if (_animator == null) { Release(); return; }   // the character went (body switch): the creator plays it again on the new one
            double length = _motion.clip.length;
            _time = (_time + Math.Max(0f, dt)) % length;
            Evaluate();
        }

        void Evaluate() => PoseAt(_time);

        /// <summary>Pose the character at <paramref name="time"/> seconds of the move without moving the clock (nothing when still).</summary>
        public void PoseAt(double time)
        {
            if (!_graph.IsValid() || _animator == null) return;
            _player.SetTime(time);
            _graph.Evaluate(0f);
        }

        /// <summary>Where the head is on average over the move's cycle, in the character's space (the camera frames a moving character
        /// there). The character is left posed where the move is now. False when still.</summary>
        public bool TryGetCycleHead(out Vector3 headLocal)
        {
            headLocal = default;
            if (!_graph.IsValid() || _animator == null) return false;
            var head = _animator.GetBoneTransform(HumanBodyBones.Head);
            if (head == null) return false;
            const int samples = 12;
            for (int i = 0; i < samples; i++)
            {
                PoseAt(_motion.clip.length * i / (double)samples);
                headLocal += _animator.transform.InverseTransformPoint(head.position) / samples;
            }
            Evaluate();
            return true;
        }

        /// <summary>Stop the move and stand the character in the creator's relaxed pose again.</summary>
        public void Stop(GameObject character)
        {
            bool was = _graph.IsValid();
            Release();
            _time = 0.0;
            if (was && character != null) CreatorPose.Relax(character);
        }

        /// <summary>Let go of the graph without touching the character (it is about to be destroyed or replaced).</summary>
        public void Release()
        {
            if (_graph.IsValid()) _graph.Destroy();
            _graph = default;
            _player = default;
            _animator = null;
            _motion = null;
        }

        public void Dispose() => Release();
    }
}
