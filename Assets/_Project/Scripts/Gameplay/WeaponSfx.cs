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
            if (Voices.Count >= 10)
            {
                var first = Voices[0];
                Voices.RemoveAt(0);
                first.Stop();
                Object.Destroy(first.gameObject);
            }
            Voices.Add(SpatialOneShot.Play(clip, position, .8f, 22f, minDistance: 2f,
                rolloff: AudioRolloffMode.Logarithmic, voiceName: "Weapon audio — " + style));
        }
    }
}
