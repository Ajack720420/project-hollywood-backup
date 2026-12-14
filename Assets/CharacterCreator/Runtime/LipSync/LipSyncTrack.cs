#if SLOP_TIMELINE
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace SlopCreator.LipSync
{
    /// <summary>Timeline track for lip sync lines. Bind it to the character's LipSyncPlayer; overlapping
    /// clips cross-fade. Add each line's AudioClip on an Audio Track at the same time.</summary>
    [TrackColor(0.86f, 0.36f, 0.52f)]
    [TrackClipType(typeof(LipSyncPlayableAsset))]
    [TrackBindingType(typeof(LipSyncPlayer))]
    public class LipSyncTrack : TrackAsset
    {
        public override Playable CreateTrackMixer(PlayableGraph graph, GameObject go, int inputCount)
        {
            return ScriptPlayable<LipSyncMixerBehaviour>.Create(graph, inputCount);
        }
    }

    /// <summary>Mixes every active lip sync clip of the track into the bound player each frame.</summary>
    public class LipSyncMixerBehaviour : PlayableBehaviour
    {
        LipSyncPlayer _player;

        public override void ProcessFrame(Playable playable, FrameData info, object playerData)
        {
            var bound = playerData as LipSyncPlayer;
            if (!bound) return;
            _player = bound;
            bound.BeginBlend();
            int count = playable.GetInputCount();
            for (int i = 0; i < count; i++)
            {
                float w = playable.GetInputWeight(i);
                if (w <= 0f) continue;
                var input = (ScriptPlayable<LipSyncPlayableBehaviour>)playable.GetInput(i);
                var behaviour = input.GetBehaviour();
                if (behaviour == null || !behaviour.clip) continue;
                bound.AddBlend(behaviour.clip, (float)input.GetTime(), w);
            }
            bound.EndBlend();
        }

        public override void OnGraphStop(Playable playable)
        {
            if (_player) _player.ReleaseExternal();
        }

        public override void OnPlayableDestroy(Playable playable)
        {
            if (_player) _player.ReleaseExternal();
        }
    }
}
#endif
