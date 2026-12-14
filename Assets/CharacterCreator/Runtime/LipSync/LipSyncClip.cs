using System;
using System.Collections.Generic;
using UnityEngine;

namespace SlopCreator.LipSync
{
    /// <summary>
    /// One spoken line: the cleaned voice audio plus ARKit face curves made by tools/lipsync/lipsync.py.
    /// Curve values are deltas from the character's resting face (0 = rest, 1 = full shape);
    /// LipSyncPlayer shows rest + (1 - rest) * value, so relaxed lids or a resting expression from the
    /// recipe survive. Built from *.lipsync.json by LipSyncImporter (editor) or CreateFromJson (runtime).
    /// </summary>
    [CreateAssetMenu(menuName = "Slop Creator/Lip Sync Clip", fileName = "LipSyncClip", order = 400)]
    public class LipSyncClip : ScriptableObject
    {
        public const string HeadPitch = "headPitch";
        public const string HeadYaw = "headYaw";
        public const string HeadRoll = "headRoll";

        [Tooltip("The cleaned voice line (same timeline as the curves).")]
        public AudioClip audioClip;
        [Tooltip("The same face curves as a blendshape AnimationClip with the preset's resting face baked in " +
                 "(for Animator / Timeline Animation tracks). LipSyncPlayer does not need it.")]
        public AnimationClip animationClip;

        [Header("Line")]
        public string character;
        public string bodyType;
        public string clipName;
        [TextArea(2, 5)] public string transcript;
        public string emotion = "neutral";
        public string engine;
        [Tooltip("Where the face came from: audio, video (face capture) or tts (a generated voice).")]
        public string source;
        [Tooltip("The talk scene's line id (lines made by tools/talk/talk.py), empty otherwise.")]
        public string lineId;
        public float duration;
        public float fps = 60f;
        public int frameCount;

        [Header("Curves")]
        [Tooltip("Face channels that move in this line (ARKit names), 0..1 deltas from the resting face.")]
        public List<Channel> channels = new List<Channel>();
        [Tooltip("Head motion in degrees: headPitch (+ nod down), headYaw (+ turn right), headRoll (+ tilt left).")]
        public List<Channel> head = new List<Channel>();
        [Tooltip("Resting face the generator read from the character's preset (baked into the AnimationClip).")]
        public List<LipSyncNamedValue> baseline = new List<LipSyncNamedValue>();

        [Header("Timing + QA")]
        public List<LipSyncWord> words = new List<LipSyncWord>();
        public List<LipSyncPhoneme> phonemes = new List<LipSyncPhoneme>();
        public List<LipSyncEvent> events = new List<LipSyncEvent>();
        public LipSyncQA qa = new LipSyncQA();

        [Serializable]
        public class Channel
        {
            public string name;
            [HideInInspector] public float[] values;   // dense: one value per frame (exact)
            public AnimationCurve curve;               // keyframe-reduced copy (previews, AnimationClip)

            /// <summary>Linear interpolation between frames; holds the first/last value outside the clip.</summary>
            public float Sample(float time, float framesPerSecond)
            {
                if (values == null || values.Length == 0) return 0f;
                float f = time * framesPerSecond;
                if (!(f > 0f)) return values[0];
                int last = values.Length - 1;
                if (f >= last) return values[last];
                int i = (int)f;
                return values[i] + (values[i + 1] - values[i]) * (f - i);
            }
        }

        [NonSerialized] Dictionary<string, Channel> _lookup;
        [NonSerialized] int _hasBlinks = -1;

        /// <summary>Length of the line in seconds.</summary>
        public float Length => duration > 0f ? duration : (frameCount > 1 && fps > 0f ? (frameCount - 1) / fps : 0f);

        /// <summary>The line closes the lids itself somewhere (a blink, not only lids following a look down): face layers then
        /// leave the blinking to it while it plays.</summary>
        public bool HasBlinks
        {
            get
            {
                if (_hasBlinks < 0) _hasBlinks = Peak("eyeBlinkLeft") >= 0.5f || Peak("eyeBlinkRight") >= 0.5f ? 1 : 0;
                return _hasBlinks == 1;
            }
        }

        float Peak(string channelName)
        {
            var ch = Find(channelName);
            if (ch?.values == null) return 0f;
            float peak = 0f;
            foreach (var v in ch.values) peak = Mathf.Max(peak, v);
            return peak;
        }

        public Channel Find(string channelName)
        {
            if (_lookup == null)
            {
                _lookup = new Dictionary<string, Channel>();
                foreach (var c in channels) if (c != null && !string.IsNullOrEmpty(c.name)) _lookup[c.name] = c;
                foreach (var c in head) if (c != null && !string.IsNullOrEmpty(c.name)) _lookup[c.name] = c;
            }
            return _lookup.TryGetValue(channelName, out var ch) ? ch : null;
        }

        public float Sample(string channelName, float time)
        {
            var ch = Find(channelName);
            return ch != null ? ch.Sample(time, fps) : 0f;
        }

        void OnValidate()
        {
            _lookup = null;
            _hasBlinks = -1;
        }

        // ------------------------------------------------------------------ JSON

        /// <summary>Parse and check a *.lipsync.json text. Returns null and an error message if it is not valid.</summary>
        public static LipSyncJson ParseJson(string json, out string error)
        {
            error = null;
            LipSyncJson data;
            try
            {
                data = JsonUtility.FromJson<LipSyncJson>(json);
            }
            catch (Exception e)
            {
                error = "not valid JSON: " + e.Message;
                return null;
            }
            if (data == null) { error = "empty file"; return null; }
            if (data.schema != LipSyncJson.SchemaName) { error = $"schema is '{data.schema}', expected '{LipSyncJson.SchemaName}'"; return null; }
            if (data.schemaVersion > LipSyncJson.SupportedVersion) { error = $"schema version {data.schemaVersion} is newer than this importer ({LipSyncJson.SupportedVersion})"; return null; }
            if (data.fps <= 0f || data.frameCount <= 0) { error = "fps and frameCount must be positive"; return null; }
            if (data.channels == null || data.channels.Count == 0) { error = "no channels"; return null; }
            foreach (var c in data.channels)
            {
                if (c == null || string.IsNullOrEmpty(c.name)) { error = "unnamed channel"; return null; }
                if (c.values == null || c.values.Length != data.frameCount) { error = $"channel {c.name} has {c.values?.Length ?? 0} values, expected {data.frameCount}"; return null; }
            }
            return data;
        }

        /// <summary>Fill this clip from parsed JSON (runtime-safe, no editor APIs). Silent channels are dropped.</summary>
        public void ApplyJson(LipSyncJson data, float keyTolerance = 0.003f)
        {
            character = data.character;
            bodyType = data.bodyType;
            clipName = data.clipName;
            transcript = data.transcript;
            emotion = string.IsNullOrEmpty(data.emotion) ? "neutral" : data.emotion;
            engine = data.engine;
            source = data.source ?? "";
            lineId = data.lineId ?? "";
            fps = data.fps;
            frameCount = data.frameCount;
            duration = data.duration > 0f ? data.duration : (data.frameCount - 1) / data.fps;
            channels = Convert(data.channels, data.frameCount, data.fps, keyTolerance, 1e-4f);
            head = Convert(data.head, data.frameCount, data.fps, 0.02f, 1e-3f);
            baseline = data.baseline != null ? new List<LipSyncNamedValue>(data.baseline) : new List<LipSyncNamedValue>();
            words = data.words ?? new List<LipSyncWord>();
            phonemes = data.phonemes ?? new List<LipSyncPhoneme>();
            events = data.events ?? new List<LipSyncEvent>();
            qa = data.qa ?? new LipSyncQA();
            _lookup = null;
            _hasBlinks = -1;
        }

        static List<Channel> Convert(List<LipSyncJsonChannel> source, int frames, float rate, float tolerance, float silent)
        {
            var list = new List<Channel>();
            if (source == null) return list;
            foreach (var c in source)
            {
                if (c?.values == null || c.values.Length != frames) continue;
                bool moves = false;
                foreach (var v in c.values) if (Mathf.Abs(v) > silent) { moves = true; break; }
                if (!moves) continue;
                var values = (float[])c.values.Clone();
                list.Add(new Channel { name = c.name, values = values, curve = BuildCurve(values, rate, tolerance) });
            }
            return list;
        }

        /// <summary>Build a LipSyncClip at runtime from JSON text (e.g. lines generated after the build).</summary>
        public static LipSyncClip CreateFromJson(string json, AudioClip audio = null)
        {
            var data = ParseJson(json, out var error);
            if (data == null)
            {
                Debug.LogError("[LipSync] " + error);
                return null;
            }
            var clip = CreateInstance<LipSyncClip>();
            clip.name = string.IsNullOrEmpty(data.clipName) ? "LipSyncClip" : data.clipName;
            clip.ApplyJson(data);
            clip.audioClip = audio;
            return clip;
        }

        /// <summary>
        /// Dense samples -> AnimationCurve with as few keys as possible (Ramer-Douglas-Peucker, linear
        /// segments, error at every frame &lt;= tolerance). Output value = offset + scale * sample.
        /// </summary>
        public static AnimationCurve BuildCurve(float[] values, float framesPerSecond, float tolerance,
                                                float scale = 1f, float offset = 0f)
        {
            var curve = new AnimationCurve();
            if (values == null || values.Length == 0 || framesPerSecond <= 0f) return curve;
            int n = values.Length;
            if (n == 1)
            {
                curve.AddKey(new Keyframe(0f, offset + scale * values[0]));
                return curve;
            }
            var keep = new bool[n];
            keep[0] = keep[n - 1] = true;
            var stack = new Stack<Vector2Int>();
            stack.Push(new Vector2Int(0, n - 1));
            while (stack.Count > 0)
            {
                var span = stack.Pop();
                int a = span.x, b = span.y;
                if (b - a < 2) continue;
                float worst = 0f;
                int at = -1;
                float va = values[a], step = (values[b] - va) / (b - a);
                for (int i = a + 1; i < b; i++)
                {
                    float err = Mathf.Abs(values[i] - (va + step * (i - a)));
                    if (err > worst) { worst = err; at = i; }
                }
                if (worst > tolerance && at > 0)
                {
                    keep[at] = true;
                    stack.Push(new Vector2Int(a, at));
                    stack.Push(new Vector2Int(at, b));
                }
            }
            var idx = new List<int>();
            for (int i = 0; i < n; i++) if (keep[i]) idx.Add(i);
            var keys = new Keyframe[idx.Count];
            for (int k = 0; k < idx.Count; k++)
            {
                int i = idx[k];
                float t = i / framesPerSecond, v = offset + scale * values[i];
                float inSlope = 0f, outSlope = 0f;
                if (k > 0)
                {
                    int p = idx[k - 1];
                    inSlope = scale * (values[i] - values[p]) * framesPerSecond / (i - p);
                }
                if (k < idx.Count - 1)
                {
                    int q = idx[k + 1];
                    outSlope = scale * (values[q] - values[i]) * framesPerSecond / (q - i);
                }
                if (k == 0) inSlope = outSlope;
                if (k == idx.Count - 1) outSlope = inSlope;
                keys[k] = new Keyframe(t, v, inSlope, outSlope);
            }
            curve.keys = keys;
            return curve;
        }
    }
}
