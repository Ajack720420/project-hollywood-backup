using System;
using System.Collections.Generic;

namespace SlopCreator.LipSync
{
    /// <summary>
    /// The *.lipsync.json file written by tools/lipsync/lipsync.py, as JsonUtility reads it.
    /// Channels are the 52 ARKit names; values are 0..1 deltas from the resting face, one per frame.
    /// Head channels are degrees (headPitch + = nod down, headYaw + = turn right, headRoll + = tilt left).
    /// </summary>
    [Serializable]
    public class LipSyncJson
    {
        public const string SchemaName = "slopcreator.lipsync";
        public const int SupportedVersion = 1;

        public string schema;
        public int schemaVersion;
        public string generator;
        public string engine;
        public string createdUtc;
        public string character;
        public string characterFolder;
        public string characterId;
        public string bodyType;
        public string clipName;
        public string audioFile;
        public int audioSampleRate;
        public string sourceFile;
        public float trimStart;
        public float duration;
        public float fps;
        public int frameCount;
        public string emotion;
        public float emotionStrength;
        public string transcript;
        public string textSource;
        public string language;
        public string source;       // audio | video | tts (optional, newer files)
        public string lineId;       // the talk scene's line id (optional: lines made by tools/talk/talk.py)
        public List<LipSyncJsonChannel> channels = new List<LipSyncJsonChannel>();
        public List<LipSyncJsonChannel> head = new List<LipSyncJsonChannel>();
        public List<LipSyncNamedValue> baseline = new List<LipSyncNamedValue>();
        public List<LipSyncWord> words = new List<LipSyncWord>();
        public List<LipSyncPhoneme> phonemes = new List<LipSyncPhoneme>();
        public List<LipSyncEvent> events = new List<LipSyncEvent>();
        public LipSyncQA qa = new LipSyncQA();
    }

    [Serializable]
    public class LipSyncJsonChannel
    {
        public string name;
        public float[] values;
    }

    [Serializable]
    public class LipSyncNamedValue
    {
        public string name;
        public float value;
    }

    [Serializable]
    public class LipSyncWord
    {
        public string text;
        public float start;
        public float end;
        public float confidence = -1f;   // Whisper word probability, -1 when the words came from --text
        public float alignScore;
        public int token;
    }

    [Serializable]
    public class LipSyncPhoneme
    {
        public string phone;    // ARPAbet with stress digit ("AA1")
        public string viseme;
        public float start;
        public float end;
        public int word;
    }

    [Serializable]
    public class LipSyncEvent
    {
        public string type;     // blink | browPop | gaze | emotion | tag
        public string name;
        public float time;
        public float duration;
        public float strength;
        public float h;
        public float v;
    }

    [Serializable]
    public class LipSyncQA
    {
        public int bilabialCount;
        public int bilabialClosed;
        public int labiodentalCount;
        public int labiodentalTucked;
        public int minSealFrames;
        public int nanCount;
        public int outOfRange;
        public float maxValue;
        public int closeOverJaw;
        public float jawPeak;
        public float effort;
        public string alignMethod;
        public List<string> lowConfidenceWords = new List<string>();
        public List<LipSyncQAFailure> failures = new List<LipSyncQAFailure>();

        public bool Passed => bilabialClosed == bilabialCount && labiodentalTucked == labiodentalCount &&
                              nanCount == 0 && outOfRange == 0;
    }

    [Serializable]
    public class LipSyncQAFailure
    {
        public string phone;
        public string word;
        public float time;
        public int frames;
    }
}
