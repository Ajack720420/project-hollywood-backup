using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace ProjectHollywood.Motion
{
    // One baked animation: per-bone local rotations (and the pelvis local position) sampled
    // at a fixed rate, already retargeted to a specific character rig.
    public sealed class MotionClipData
    {
        public string key;
        public float fps, duration;
        public int frames;
        public bool loop;
        // Horizontal travel speed (m/s, rig scale) the clip was authored for. Used to match
        // playback speed to real movement speed so feet do not skate.
        public float nominalSpeed;
        // Seconds into the clip of the key moment (strike / release / recoil peak), or -1.
        public float contact = -1;
        public Quaternion[][] rotations;   // [bone][frame]
        public Vector3[] pelvis;           // [frame], local position of the pelvis bone

        public void Locate(float time, out int a, out int b, out float t)
        {
            float f = time * fps;
            if (loop)
            {
                f %= frames; if (f < 0) f += frames;
                a = Mathf.Min((int)f, frames - 1); b = (a + 1) % frames; t = f - a;
            }
            else
            {
                f = Mathf.Clamp(f, 0, frames - 1);
                a = Mathf.Min((int)f, frames - 1); b = Mathf.Min(a + 1, frames - 1); t = f - a;
            }
        }
    }

    // All clips baked for one rig, plus the bone list every clip's rotation tracks follow.
    public sealed class MotionPack
    {
        public const string Magic = "PHMOTN01";
        public string rig;
        public string[] bones;
        public readonly Dictionary<string, MotionClipData> clips = new Dictionary<string, MotionClipData>();

        public int PelvisIndex { get; private set; } = -1;

        public MotionClipData Get(string key) => key != null && clips.TryGetValue(key, out var c) ? c : null;

        public void Sample(MotionClipData clip, float time, Quaternion[] rotations, out Vector3 pelvis)
        {
            clip.Locate(time, out int a, out int b, out float t);
            for (int i = 0; i < clip.rotations.Length; i++)
            {
                var track = clip.rotations[i];
                rotations[i] = a == b || t <= 0 ? track[a] : Quaternion.Slerp(track[a], track[b], t);
            }
            pelvis = a == b || t <= 0 ? clip.pelvis[a] : Vector3.Lerp(clip.pelvis[a], clip.pelvis[b], t);
        }

        public void Finish() { PelvisIndex = Array.IndexOf(bones, "pelvis"); }

        public byte[] ToBytes()
        {
            using var ms = new MemoryStream();
            using (var w = new BinaryWriter(ms, Encoding.UTF8))
            {
                w.Write(Encoding.ASCII.GetBytes(Magic));
                WriteString(w, rig);
                w.Write(bones.Length);
                foreach (var bone in bones) WriteString(w, bone);
                w.Write(clips.Count);
                foreach (var clip in clips.Values)
                {
                    WriteString(w, clip.key);
                    w.Write(clip.fps); w.Write(clip.frames); w.Write(clip.duration); w.Write(clip.loop);
                    w.Write(clip.nominalSpeed); w.Write(clip.contact);
                    for (int b = 0; b < bones.Length; b++)
                        for (int f = 0; f < clip.frames; f++)
                        { var q = clip.rotations[b][f]; w.Write(q.x); w.Write(q.y); w.Write(q.z); w.Write(q.w); }
                    for (int f = 0; f < clip.frames; f++) { var p = clip.pelvis[f]; w.Write(p.x); w.Write(p.y); w.Write(p.z); }
                }
            }
            return ms.ToArray();
        }

        public static MotionPack FromBytes(byte[] data)
        {
            using var r = new BinaryReader(new MemoryStream(data), Encoding.UTF8);
            if (Encoding.ASCII.GetString(r.ReadBytes(8)) != Magic) throw new InvalidDataException("Not a motion pack.");
            var pack = new MotionPack { rig = ReadString(r) };
            int boneCount = r.ReadInt32();
            if (boneCount < 1 || boneCount > 512) throw new InvalidDataException("Bad bone count.");
            pack.bones = new string[boneCount];
            for (int i = 0; i < boneCount; i++) pack.bones[i] = ReadString(r);
            int clipCount = r.ReadInt32();
            if (clipCount < 0 || clipCount > 4096) throw new InvalidDataException("Bad clip count.");
            for (int c = 0; c < clipCount; c++)
            {
                var clip = new MotionClipData { key = ReadString(r), fps = r.ReadSingle(), frames = r.ReadInt32(), duration = r.ReadSingle(), loop = r.ReadBoolean(),
                    nominalSpeed = r.ReadSingle(), contact = r.ReadSingle() };
                if (clip.frames < 1 || clip.frames > 20000 || clip.fps < 1 || clip.fps > 240) throw new InvalidDataException("Bad clip header.");
                clip.rotations = new Quaternion[boneCount][];
                for (int b = 0; b < boneCount; b++)
                {
                    var track = clip.rotations[b] = new Quaternion[clip.frames];
                    for (int f = 0; f < clip.frames; f++) track[f] = new Quaternion(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                }
                clip.pelvis = new Vector3[clip.frames];
                for (int f = 0; f < clip.frames; f++) clip.pelvis[f] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                pack.clips[clip.key] = clip;
            }
            if (r.BaseStream.Position != r.BaseStream.Length) throw new InvalidDataException("Trailing pack data.");
            pack.Finish();
            return pack;
        }

        private static void WriteString(BinaryWriter w, string s) { var b = Encoding.UTF8.GetBytes(s ?? ""); w.Write(b.Length); w.Write(b); }
        private static string ReadString(BinaryReader r)
        {
            int n = r.ReadInt32();
            if (n < 0 || n > 4096) throw new InvalidDataException("Bad string length.");
            return Encoding.UTF8.GetString(r.ReadBytes(n));
        }

        // Packs are shipped as TextAssets under Resources/Motion and parsed once per rig.
        private static readonly Dictionary<string, MotionPack> Cache = new Dictionary<string, MotionPack>();
        public static MotionPack Load(string rigName)
        {
            if (Cache.TryGetValue(rigName, out var cached)) return cached;
            var asset = Resources.Load<TextAsset>("Motion/" + rigName + "Pack");
            MotionPack pack = null;
            if (asset != null)
            {
                try { pack = FromBytes(asset.bytes); }
                catch (Exception e) { Debug.LogWarning("Motion pack '" + rigName + "' unreadable: " + e.Message); }
            }
            Cache[rigName] = pack;
            return pack;
        }
        public static void ClearCache() => Cache.Clear();
    }
}
