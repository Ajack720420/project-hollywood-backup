using System.Collections.Generic;
using ProjectHollywood.Audio;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    public static class WeaponSfx
    {
        static readonly Dictionary<WeaponShotStyle,AudioClip> Clips=new Dictionary<WeaponShotStyle,AudioClip>();
        static readonly List<AudioSource> Voices=new List<AudioSource>();
        public static void Play(WeaponShotStyle style,Vector3 position)
        {
            if(!Application.isPlaying)return;
            if(!Clips.TryGetValue(style,out var clip)||!clip)Clips[style]=clip=Resources.Load<AudioClip>("WeaponPolish/Shot_"+style);
            if(!clip)return;
            Voices.RemoveAll(s=>!s);
            if(Voices.Count>=10){var first=Voices[0];Voices.RemoveAt(0);if(first)Object.Destroy(first.gameObject);}
            var go=new GameObject("Weapon audio — "+style);go.transform.position=position;var source=go.AddComponent<AudioSource>();Voices.Add(source);
            source.clip=clip;source.spatialBlend=1;source.rolloffMode=AudioRolloffMode.Logarithmic;source.minDistance=2;source.maxDistance=22;
            source.volume=(AudioManager.Instance?AudioManager.Instance.masterVolume:.65f)*.8f;source.pitch=1;source.Play();Object.Destroy(go,clip.length+.1f);
        }
    }
}
