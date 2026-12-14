using UnityEngine;
using UnityEngine.Playables;
#if SLOP_TIMELINE
using UnityEngine.Timeline;
#endif

namespace SlopCreator.LipSync
{
    /// <summary>
    /// A lip sync line as a Timeline / Playables clip.
    /// In Timeline: put it on a Lip Sync Track bound to the character's LipSyncPlayer (or on a plain
    /// Playable Track and fill in Player), and put the line's AudioClip on an Audio Track at the same time.
    /// The face follows the Timeline's clock, so scrubbing and cutscenes stay in sync.
    /// </summary>
    [System.Serializable]
    public class LipSyncPlayableAsset : PlayableAsset
#if SLOP_TIMELINE
        , ITimelineClipAsset
#endif
    {
        public LipSyncClip clip;
        [Tooltip("Only needed on a plain Playable Track; a Lip Sync Track gets the player from its binding.")]
        public ExposedReference<LipSyncPlayer> player;

        public override double duration => clip ? clip.Length : base.duration;

#if SLOP_TIMELINE
        public ClipCaps clipCaps => ClipCaps.Blending | ClipCaps.ClipIn | ClipCaps.SpeedMultiplier | ClipCaps.Extrapolation;
#endif

        public override Playable CreatePlayable(PlayableGraph graph, GameObject owner)
        {
            var playable = ScriptPlayable<LipSyncPlayableBehaviour>.Create(graph);
            var behaviour = playable.GetBehaviour();
            behaviour.clip = clip;
            behaviour.player = player.Resolve(graph.GetResolver());
            return playable;
        }
    }

    /// <summary>Plays one LipSyncClip at the playable's local time.</summary>
    public class LipSyncPlayableBehaviour : PlayableBehaviour
    {
        public LipSyncClip clip;
        public LipSyncPlayer player;   // set when the clip sits on a plain Playable Track

        public override void ProcessFrame(Playable playable, FrameData info, object playerData)
        {
            if (playerData is LipSyncPlayer) return;   // on a Lip Sync Track the mixer blends all clips
            if (!player || !clip) return;
            player.DriveExternal(clip, (float)playable.GetTime(), info.effectiveWeight);
        }

        public override void OnBehaviourPause(Playable playable, FrameData info)
        {
            if (player) player.ReleaseExternal();
        }

        public override void OnPlayableDestroy(Playable playable)
        {
            if (player) player.ReleaseExternal();
        }
    }
}
