using UnityEngine;

namespace ProjectHollywood.Audio
{
    internal sealed class SpatialOneShot : MonoBehaviour
    {
        private AudioSource _source;
        private int _startedFrame;

        internal static AudioSource Play(AudioClip clip, Vector3 position, float volume, float maxDistance,
            float minDistance = 1.5f, float pitch = 1f, AudioRolloffMode rolloff = AudioRolloffMode.Linear,
            string voiceName = "Spatial one-shot")
        {
            var voice = new GameObject(voiceName);
            voice.transform.position = position;
            var source = voice.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.clip = clip;
            source.spatialBlend = 1f;
            source.rolloffMode = rolloff;
            source.minDistance = minDistance;
            source.maxDistance = maxDistance;
            source.volume = volume;
            source.pitch = pitch;

            var lifetime = voice.AddComponent<SpatialOneShot>();
            lifetime._source = source;
            lifetime._startedFrame = Time.frameCount;
            source.Play();
            return source;
        }

        private void LateUpdate()
        {
            // Play can be queued until the next frame, until the clip has loaded, or until listener pause ends.
            if (Time.frameCount == _startedFrame || AudioListener.pause) return;
            if (_source != null)
            {
                var clip = _source.clip;
                if (_source.isPlaying || (clip != null && clip.loadState == AudioDataLoadState.Loading)) return;
            }
            Destroy(gameObject);
        }
    }
}
