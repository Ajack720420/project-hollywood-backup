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
        // When each foot is down: (start, end) seconds pairs (MotionContacts). Null in packs baked before format 3.
        public float[] leftContacts, rightContacts;
        // A turn or a start/stop clip's root curves, one value a frame (null otherwise; format 4): how far the body has turned
        // (degrees, + to the right, unwrapped) and travelled (metres, along the clip's own travel) since its first frame. The
        // turn is taken out of the pose, so the code turns the body by it (stepping turns, BodyFacing); the distance lets a
        // start or a stop be played by distance instead of by the clock (DistanceMatchRules).
        public float[] yawCurve, distCurve;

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
        // Format 1 stores every rotation as four floats. Format 2 (the one written now) stores four 16-bit numbers
        // a rotation (about 0.004 degrees of rounding) and one key for a bone that does not move in the clip, which
        // takes the shipped packs to about 40% of their size. Format 3 (written now) is format 2 plus each clip's foot contact
        // windows. All three are read, and the clips look the same in memory.
        public const string Magic = "PHMOTN01", Magic2 = "PHMOTN02", Magic3 = "PHMOTN03", Magic4 = "PHMOTN04";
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

        public byte[] ToBytes(int format = 4)
        {
            if (format < 1 || format > 4) throw new ArgumentOutOfRangeException(nameof(format));
            using var ms = new MemoryStream();
            using (var w = new BinaryWriter(ms, Encoding.UTF8))
            {
                w.Write(Encoding.ASCII.GetBytes(format == 1 ? Magic : format == 2 ? Magic2 : format == 3 ? Magic3 : Magic4));
                WriteString(w, rig);
                w.Write(bones.Length);
                foreach (var bone in bones) WriteString(w, bone);
                w.Write(clips.Count);
                foreach (var clip in clips.Values)
                {
                    WriteString(w, clip.key);
                    w.Write(clip.fps); w.Write(clip.frames); w.Write(clip.duration); w.Write(clip.loop);
                    w.Write(clip.nominalSpeed); w.Write(clip.contact);
                    if (format >= 3) { WriteFloats(w, clip.leftContacts); WriteFloats(w, clip.rightContacts); }
                    if (format >= 4) { WriteFloats(w, clip.yawCurve); WriteFloats(w, clip.distCurve); }
                    for (int b = 0; b < bones.Length; b++)
                    {
                        var track = clip.rotations[b];
                        if (format == 1)
                        {
                            for (int f = 0; f < clip.frames; f++) { var q = track[f]; w.Write(q.x); w.Write(q.y); w.Write(q.z); w.Write(q.w); }
                            continue;
                        }
                        bool still = IsStill(track);
                        w.Write(still);
                        for (int f = 0; f < (still ? 1 : clip.frames); f++) WriteQuantized(w, track[f]);
                    }
                    for (int f = 0; f < clip.frames; f++) { var p = clip.pelvis[f]; w.Write(p.x); w.Write(p.y); w.Write(p.z); }
                }
            }
            return ms.ToArray();
        }

        public static MotionPack FromBytes(byte[] data)
        {
            using var r = new BinaryReader(new MemoryStream(data), Encoding.UTF8);
            string magic = Encoding.ASCII.GetString(r.ReadBytes(8));
            int format = magic == Magic ? 1 : magic == Magic2 ? 2 : magic == Magic3 ? 3 : magic == Magic4 ? 4 : throw new InvalidDataException("Not a motion pack.");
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
                if (format >= 3) { clip.leftContacts = ReadFloats(r); clip.rightContacts = ReadFloats(r); }
                if (format >= 4) { clip.yawCurve = ReadFloats(r); clip.distCurve = ReadFloats(r); }
                clip.rotations = new Quaternion[boneCount][];
                for (int b = 0; b < boneCount; b++)
                {
                    var track = clip.rotations[b] = new Quaternion[clip.frames];
                    if (format == 1)
                    {
                        for (int f = 0; f < clip.frames; f++) track[f] = new Quaternion(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                        continue;
                    }
                    bool still = r.ReadBoolean();
                    track[0] = ReadQuantized(r);
                    for (int f = 1; f < clip.frames; f++)
                    {
                        if (still) { track[f] = track[0]; continue; }
                        var q = ReadQuantized(r);
                        // Neighbouring frames stay in one hemisphere, as the bake wrote them.
                        if (Quaternion.Dot(track[f - 1], q) < 0f) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
                        track[f] = q;
                    }
                }
                clip.pelvis = new Vector3[clip.frames];
                for (int f = 0; f < clip.frames; f++) clip.pelvis[f] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                pack.clips[clip.key] = clip;
            }
            if (r.BaseStream.Position != r.BaseStream.Length) throw new InvalidDataException("Trailing pack data.");
            pack.Finish();
            return pack;
        }

        // A bone whose rotation never changes by more than the 16-bit rounding takes a single key. (A dot product cannot judge
        // this: 1 - 1e-7 is about 0.05 degrees, and floats cannot tell it from 1.)
        private static bool IsStill(Quaternion[] track)
        {
            var a = track[0];
            for (int f = 1; f < track.Length; f++)
            {
                var b = track[f];
                float sign = a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w < 0f ? -1f : 1f;
                if (Mathf.Abs(a.x - sign * b.x) > 1.5e-5f || Mathf.Abs(a.y - sign * b.y) > 1.5e-5f ||
                    Mathf.Abs(a.z - sign * b.z) > 1.5e-5f || Mathf.Abs(a.w - sign * b.w) > 1.5e-5f) return false;
            }
            return true;
        }

        private static void WriteFloats(BinaryWriter w, float[] values)
        {
            int n = values?.Length ?? 0;
            w.Write((ushort)n);
            for (int i = 0; i < n; i++) w.Write(values[i]);
        }

        // An empty list reads back as null, as a clip baked before contacts were measured has.
        private static float[] ReadFloats(BinaryReader r)
        {
            int n = r.ReadUInt16();
            if (n == 0) return null;
            if (n > 4096) throw new InvalidDataException("Bad contact list.");
            var values = new float[n];
            for (int i = 0; i < n; i++) values[i] = r.ReadSingle();
            return values;
        }

        private static short Quantize(float v) => (short)Mathf.Clamp(Mathf.RoundToInt(v * 32767f), -32767, 32767);

        private static void WriteQuantized(BinaryWriter w, Quaternion q)
        {
            float length = Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w);
            if (length < 1e-6f) { q = new Quaternion(0, 0, 0, 1); length = 1f; }
            w.Write(Quantize(q.x / length)); w.Write(Quantize(q.y / length)); w.Write(Quantize(q.z / length)); w.Write(Quantize(q.w / length));
        }

        private static Quaternion ReadQuantized(BinaryReader r)
        {
            float x = r.ReadInt16() / 32767f, y = r.ReadInt16() / 32767f, z = r.ReadInt16() / 32767f, w = r.ReadInt16() / 32767f;
            float length = Mathf.Sqrt(x * x + y * y + z * z + w * w);
            if (length < 1e-6f) return new Quaternion(0, 0, 0, 1);
            return new Quaternion(x / length, y / length, z / length, w / length);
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
