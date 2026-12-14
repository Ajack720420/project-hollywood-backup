using System;
using System.Collections.Generic;
using SlopCreator.Characters;
using UnityEngine;

namespace SlopCreator.LipSync
{
    /// <summary>
    /// Plays a LipSyncClip on a Slop Creator character.
    /// <list type="bullet">
    /// <item>Drives the face through CharacterBlendshapes.Set, so every part with the shape moves together
    /// (body, teeth, tongue, eyes, brows, lashes, beard). Only blendshapes: the unmapped Jaw bone is never touched.</item>
    /// <item>Locked to the AudioSource's playback position (sample clock), so long lines never drift.</item>
    /// <item>Keeps the character's resting face: shown value = rest + (1 - rest) * curve, where rest is what the
    /// recipe set (relaxed eyeBlink/eyeSquint lids, a resting smile...). Blinks close from the rest and return
    /// to it instead of snapping wide open, and the rest is restored when the line ends.</item>
    /// <item>Small head motion (nods, drift) is added on top of the animated pose in LateUpdate: 40 % on the neck, 60 % on the
    /// head. Runs after pose copiers (order 32000) and before hair sway (32100).</item>
    /// <item>The only writer of the face: face layers (<see cref="IFaceLayer"/>, e.g. <see cref="FaceLife"/>: blinks, glances,
    /// looking at the speaker, a listener's mood) are merged into the same write, also between lines.</item>
    /// </list>
    /// Use <see cref="Play"/>, playOnStart, Timeline (Lip Sync Track / LipSyncPlayableAsset) or <see cref="SlopTalk"/>.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(32050)]
    [AddComponentMenu("Slop Creator/Lip Sync Player")]
    public class LipSyncPlayer : MonoBehaviour
    {
        [Header("Line")]
        public LipSyncClip clip;
        [Tooltip("Plays the voice. Left empty, one is found or added on this GameObject.")]
        public AudioSource audioSource;
        public bool playOnStart;
        public bool loop;

        [Header("Mix")]
        [Tooltip("Size of jaw, lip and tongue movement.")]
        [Range(0f, 2f)] public float mouthIntensity = 1f;
        [Tooltip("Size of brow, squint, cheek and nose movement (brow pops, emotion).")]
        [Range(0f, 2f)] public float expressionIntensity = 1f;
        public bool blinks = true;
        public bool eyeDarts = true;
        public bool headMotion = true;
        [Range(0f, 2f)] public float headMotionScale = 1f;
        [Tooltip("Share of the head angles turned at the neck (the rest at the head). A character without a Neck bone turns the head only.")]
        [Range(0f, 1f)] public float neckShare = 0.4f;
        [Tooltip("Seconds the face runs ahead of the sound (negative = behind).")]
        [Range(-0.2f, 0.2f)] public float timeOffset;
        [Tooltip("Seconds to ease back to the resting face when a line ends or is stopped.")]
        [Range(0f, 1f)] public float fadeOut = 0.15f;
        [Tooltip("Spatial blend of an AudioSource this component adds itself (0 = 2D, 1 = 3D).")]
        [Range(0f, 1f)] public float spatialBlend;

        /// <summary>Raised when a line finishes (after the fade back to rest) or is stopped.</summary>
        public event Action<LipSyncPlayer> Finished;

        public bool IsPlaying => _state == State.Playing || _state == State.Paused;
        public bool IsPaused => _state == State.Paused;
        /// <summary>A line waits for its audio to load (<see cref="PlayWhenReady"/>).</summary>
        public bool IsPending => _pendingClip;

        /// <summary>Playing, paused, easing out of a line or waiting for its audio: anything a Stop would still end.</summary>
        public bool IsBusy => _state != State.Idle || _pendingClip;
        /// <summary>Current position in the line, in seconds (audio clock).</summary>
        public float PlaybackTime => _clock;

        /// <summary>Offline renders and tests: the time face layers see, in seconds (null = game time).</summary>
        public double? LayerTimeOverride { get; set; }

        /// <summary>The character root the head angles and gaze are measured in.</summary>
        public Transform Root
        {
            get
            {
                EnsureCharacter();
                return _root ? _root : transform;
            }
        }

        /// <summary>The head bone (null when the character has none).</summary>
        public Transform HeadBone
        {
            get
            {
                EnsureCharacter();
                return _head;
            }
        }

        enum State { Idle, Playing, Paused, FadingOut }
        enum Kind { Mouth, Expression, Blink, Look }

        const float MaxAudioLead = 0.06f;  // never run further ahead of the last audio position than this (~2 mixer buffers)
        const float StallSeconds = 0.5f;   // audio position frozen this long while "playing": use the game clock
        const float LoadWait = 2f;         // PlayWhenReady: play anyway after this long (game clock fallback)

        State _state;
        bool _audioDriven, _audioMoving, _audioStarted, _warnedClock;
        float _clock, _fade, _lastAudioTime = -1f;
        double _lastAudioStamp;
        double _audioPlayStamp;   // when the voice was started or sought, and how much of it was left to play then (real seconds)
        float _audioLeft;

        LipSyncClip _pendingClip;
        float _pendingStart;
        double _pendingSince;

        CharacterBlendshapes _shapes;
        Transform _root, _head, _neck;
        readonly Dictionary<string, float> _rest = new Dictionary<string, float>();     // resting value per channel we drive
        readonly Dictionary<string, float> _written = new Dictionary<string, float>();  // last value we wrote
        readonly Dictionary<string, float> _blend = new Dictionary<string, float>();    // this frame's line mix
        readonly Dictionary<string, float> _mix = new Dictionary<string, float>();      // line + layers, to write
        readonly Dictionary<string, Kind> _kinds = new Dictionary<string, Kind>();
        readonly List<string> _scratch = new List<string>();
        readonly List<IFaceLayer> _layers = new List<IFaceLayer>();
        readonly FaceFrame _frame = new FaceFrame();
        Dictionary<string, KeyValuePair<SkinnedMeshRenderer, int>> _probe;
        Vector3 _blendHead, _headDeg;
        float _blendWeight;
        bool _blendHasBlinks;
        int _blendFrame = -1;

        struct Turned
        {
            public Quaternion baseRot, written;
            public bool applied;
        }

        Turned _neckTurn, _headTurn;

        // ------------------------------------------------------------------ playback

        void Start()
        {
            if (playOnStart && clip) Play();
        }

        void OnDisable()
        {
            if (_audioDriven && audioSource && clip && audioSource.clip == clip.audioClip) audioSource.Stop();
            _state = State.Idle;
            _pendingClip = null;
            Release();
            RestoreHead();
        }

        /// <summary>Play a line (or the assigned clip) from startTime seconds.</summary>
        public void Play(LipSyncClip line = null, float startTime = 0f)
        {
            _pendingClip = null;
            if (line) clip = line;
            if (!clip)
            {
                Debug.LogWarning("[LipSync] no clip to play", this);
                return;
            }
            if (!EnsureCharacter())
            {
                Debug.LogWarning("[LipSync] no CharacterBlendshapes / SkinnedMeshRenderer under " + name, this);
                return;
            }
            startTime = Mathf.Clamp(startTime, 0f, Mathf.Max(0f, clip.Length));
            _audioDriven = false;
            _audioStarted = false;
            if (clip.audioClip)
            {
                EnsureAudioSource();
                audioSource.Stop();
                audioSource.clip = clip.audioClip;
                audioSource.loop = loop;
                audioSource.Play();
                if (startTime > 0f) audioSource.time = Mathf.Max(0f, Mathf.Min(startTime, clip.audioClip.length - 0.01f));
                _audioDriven = true;
                _audioPlayStamp = Time.realtimeSinceStartupAsDouble;
                _audioLeft = Mathf.Max(0f, clip.audioClip.length - startTime) / Mathf.Max(0.01f, Mathf.Abs(audioSource.pitch));
            }
            _clock = startTime;
            _lastAudioTime = -1f;
            _lastAudioStamp = Time.realtimeSinceStartupAsDouble;
            _state = State.Playing;
            Evaluate(startTime + timeOffset);
        }

        /// <summary>
        /// Play once the line's audio data is loaded (AudioClip.LoadAudioData), so the face follows the sound from the first frame:
        /// a clip that is still loading has a frozen sample clock and the player would fall back to the game clock.
        /// Generated lines are imported without preloading, so their first use loads them (or call <see cref="SlopTalk.Prepare"/>).
        /// </summary>
        public void PlayWhenReady(LipSyncClip line, float startTime = 0f)
        {
            if (!line) return;
            var audio = line.audioClip;
            if (audio && audio.loadState != AudioDataLoadState.Loaded)
            {
                if (audio.loadState == AudioDataLoadState.Unloaded) audio.LoadAudioData();
                if (audio.loadState == AudioDataLoadState.Loading)
                {
                    if (_state != State.Idle) Stop(true);
                    clip = line;
                    _pendingClip = line;
                    _pendingStart = startTime;
                    _pendingSince = Time.realtimeSinceStartupAsDouble;
                    return;
                }
            }
            Play(line, startTime);
        }

        public void Pause()
        {
            if (_state != State.Playing) return;
            if (_audioDriven && audioSource) audioSource.Pause();
            _state = State.Paused;
        }

        public void Resume()
        {
            if (_state != State.Paused) return;
            if (_audioDriven && audioSource) audioSource.UnPause();
            _lastAudioTime = -1f;
            _state = State.Playing;
        }

        /// <summary>Stop the line. The face eases back to rest over fadeOut seconds unless immediate.</summary>
        public void Stop(bool immediate = false)
        {
            _pendingClip = null;
            if (_audioDriven && audioSource && clip && audioSource.clip == clip.audioClip) audioSource.Stop();
            if (_state == State.Idle) return;
            if (immediate || fadeOut <= 0f) Finish();
            else
            {
                _state = State.FadingOut;
                _fade = 0f;
            }
        }

        public void Seek(float time)
        {
            if (!clip) return;
            time = Mathf.Clamp(time, 0f, clip.Length);
            if (_audioDriven && audioSource && audioSource.clip)
            {
                audioSource.time = Mathf.Max(0f, Mathf.Min(time, audioSource.clip.length - 0.01f));
                _audioPlayStamp = Time.realtimeSinceStartupAsDouble;
                _audioLeft = Mathf.Max(0f, audioSource.clip.length - time) / Mathf.Max(0.01f, Mathf.Abs(audioSource.pitch));
            }
            _clock = time;
            _lastAudioTime = -1f;
        }

        void Finish()
        {
            _state = State.Idle;
            Release();
            Finished?.Invoke(this);
        }

        void Update()
        {
            if (_pendingClip) UpdatePending();
            if (_state == State.Idle) return;   // between lines LateUpdate shows the face layers
            if (!clip)
            {
                Finish();
                return;
            }
            if (_state == State.Paused)
            {
                if (_layers.Count > 0) Evaluate(_clock + timeOffset);   // hold the line, keep the layers alive
                return;
            }
            if (_state == State.FadingOut)
            {
                _fade += Time.unscaledDeltaTime;
                float w = fadeOut > 0f ? 1f - _fade / fadeOut : 0f;
                if (w <= 0f) Finish();
                else Evaluate(_clock + timeOffset, w);
                return;
            }
            float t = ClockTime(out bool ended);
            if (ended)
            {
                if (loop)
                {
                    Play(clip);
                    return;
                }
                _clock = Mathf.Min(t, clip.Length);
                Evaluate(_clock + timeOffset);
                _state = State.FadingOut;
                _fade = 0f;
                return;
            }
            Evaluate(t + timeOffset);
        }

        void UpdatePending()
        {
            var line = _pendingClip;
            var audio = line.audioClip;
            bool waited = Time.realtimeSinceStartupAsDouble - _pendingSince > LoadWait;
            if (audio && audio.loadState == AudioDataLoadState.Loading && !waited) return;
            if (waited && audio && audio.loadState != AudioDataLoadState.Loaded)
                Debug.LogWarning($"[LipSync] the voice of '{line.name}' did not load in {LoadWait:0} s: playing it anyway", this);
            Play(line, _pendingStart);
        }

        float GameClockFallback(string why, out bool ended)
        {
            _audioDriven = false;
            if (!_warnedClock)
            {
                Debug.LogWarning($"[LipSync] {why}: playing '{(clip ? clip.name : "")}' on the game clock instead", this);
                _warnedClock = true;
            }
            _clock += Time.deltaTime;
            ended = _clock >= clip.Length;
            return _clock;
        }

        /// <summary>True while the face follows the AudioSource's playback position (false: game clock).</summary>
        public bool AudioDriven => _audioDriven;

        /// <summary>Line time from the AudioSource's sample position, extrapolated between audio buffer updates.</summary>
        float ClockTime(out bool ended)
        {
            ended = false;
            float length = clip.Length;
            if (!_audioDriven)
            {
                _clock += Time.deltaTime;
                ended = _clock >= length;
                return _clock;
            }
            var src = audioSource;
            if (!src)
            {
                ended = true;
                return _clock;
            }
            var ac = src.clip;
            float audioT = ac && ac.frequency > 0 ? src.timeSamples / (float)ac.frequency : src.time;
            double now = Time.realtimeSinceStartupAsDouble;
            if (!src.isPlaying)
            {
                if (AudioListener.pause) return _clock;    // the whole game's audio is paused: hold the face
                if (!_audioStarted)
                {
                    // a short line (or a long hitch) can start and end between two frames: then the sound is over, and
                    // the game clock would mouth the whole line again in silence
                    if (now - _audioPlayStamp >= _audioLeft)
                    {
                        ended = true;
                        return Mathf.Max(_clock, length);
                    }
                    return GameClockFallback("the voice did not start (audio disabled?)", out ended);
                }
                ended = true;
                return Mathf.Max(_clock, audioT);
            }
            if (audioT != _lastAudioTime)
            {
                // the first reading after Play/Seek/Resume only primes the clock: until the audio position is
                // seen moving (the sound has really started), hold instead of running ahead of it
                _audioMoving = _lastAudioTime >= 0f;
                if (_audioMoving) _audioStarted = true;
                _lastAudioTime = audioT;
                _lastAudioStamp = now;
            }
            else if (now - _lastAudioStamp > StallSeconds && !AudioListener.pause)
            {
                // the source says it plays but its position never moves (no output device): never freeze the face
                return GameClockFallback("the voice's clock is not moving (no audio device?)", out ended);
            }
            float t = _audioMoving ? audioT + (float)(now - _lastAudioStamp) * Mathf.Abs(src.pitch) : audioT;
            t = Mathf.Min(t, audioT + MaxAudioLead);
            if (t < _clock && _clock - t < 0.05f) t = _clock;   // no small steps backwards (a real seek is bigger)
            _clock = t;
            if (!src.loop && t >= length) ended = true;
            return t;
        }

        // ------------------------------------------------------------------ face layers

        /// <summary>Add a face layer (blinks, glances, look-at, mood). The player merges it into every frame it writes.</summary>
        public void AddLayer(IFaceLayer layer)
        {
            if (layer != null && !_layers.Contains(layer)) _layers.Add(layer);
        }

        public void RemoveLayer(IFaceLayer layer)
        {
            if (layer == null || !_layers.Remove(layer)) return;
            if (_layers.Count == 0 && _state == State.Idle) Release();   // nothing drives the face any more: back to rest
        }

        public int LayerCount => _layers.Count;

        /// <summary>A layer that reads the pose after the Animator (<see cref="FaceRig"/>: the eye bones) changed after this frame's
        /// write (lines are written in Update, before the Animator runs): merge the frame again. Nothing happens when the player has
        /// not written this frame yet: its LateUpdate merges the layers then.</summary>
        public void RemergeLayers()
        {
            if (_blendFrame == Time.frameCount && _layers.Count > 0) EndBlend();
        }

        void LateUpdate()
        {
            // between lines nothing else calls EndBlend: the layers still need their frame (one write per frame)
            if (_layers.Count > 0 && _state == State.Idle && _blendFrame != Time.frameCount)
            {
                BeginBlend();
                EndBlend();
            }
            ApplyHead();
        }

        // ------------------------------------------------------------------ evaluation

        /// <summary>Show the assigned clip at a time (seconds). weight 0 = resting face, 1 = full clip.</summary>
        public void Evaluate(float time, float weight = 1f)
        {
            BeginBlend();
            AddBlend(clip, time, weight);
            EndBlend();
        }

        /// <summary>For Timeline/Playables: start a frame's mix of one or more clips.</summary>
        public void BeginBlend()
        {
            _blend.Clear();
            _blendHead = Vector3.zero;
            _blendWeight = 0f;
            _blendHasBlinks = false;
        }

        /// <summary>Add one clip at a local time with a mix weight (weights of overlapping clips should sum to 1).</summary>
        public void AddBlend(LipSyncClip line, float time, float weight)
        {
            if (!line || weight <= 0f) return;
            float rate = line.fps;
            foreach (var ch in line.channels)
            {
                if (ch == null || string.IsNullOrEmpty(ch.name)) continue;
                float v = ch.Sample(time, rate) * weight;
                _blend[ch.name] = _blend.TryGetValue(ch.name, out float s) ? s + v : v;
            }
            _blendHead += new Vector3(line.Sample(LipSyncClip.HeadPitch, time), line.Sample(LipSyncClip.HeadYaw, time),
                                      line.Sample(LipSyncClip.HeadRoll, time)) * weight;
            _blendWeight += weight;
            if (line.HasBlinks) _blendHasBlinks = true;
        }

        /// <summary>Apply the frame's mix (with the face layers at game time, or <see cref="LayerTimeOverride"/>).
        /// Channels nothing drives this frame return to rest.</summary>
        public void EndBlend() => EndBlend(LayerTimeOverride ?? (Application.isPlaying ? Time.timeAsDouble : 0d));

        /// <summary>Apply the frame's mix with the face layers at an explicit time (seconds).</summary>
        public void EndBlend(double layerTime)
        {
            if (!EnsureCharacter()) return;
            _blendFrame = Time.frameCount;
            _mix.Clear();
            foreach (var kv in _blend) _mix[kv.Key] = kv.Value * Scale(kv.Key);
            var head = headMotion ? _blendHead * headMotionScale : Vector3.zero;
            if (_layers.Count > 0) MergeLayers(layerTime, ref head);
            foreach (var kv in _mix) Write(kv.Key, kv.Value);
            if (_written.Count > 0)
            {
                _scratch.Clear();
                foreach (var name in _written.Keys) if (!_mix.ContainsKey(name)) _scratch.Add(name);
                foreach (var name in _scratch) Write(name, 0f);
            }
            _headDeg = head;
        }

        // per eye: the channels that look toward the character's right, left, up, down
        static readonly string[][] LookChannels =
        {
            new[] { "eyeLookInLeft", "eyeLookOutLeft", "eyeLookUpLeft", "eyeLookDownLeft" },
            new[] { "eyeLookOutRight", "eyeLookInRight", "eyeLookUpRight", "eyeLookDownRight" },
        };

        void MergeLayers(double layerTime, ref Vector3 head)
        {
            float w = Mathf.Clamp01(_blendWeight);
            _frame.Begin(layerTime, w, _blendHasBlinks, _root ? _root : transform, _head, head);
            for (int i = 0; i < _layers.Count; i++)
            {
                var layer = _layers[i];
                if (layer == null || (layer is UnityEngine.Object o && !o))
                {
                    _layers.RemoveAt(i--);
                    continue;
                }
                try
                {
                    layer.Evaluate(_frame);
                }
                catch (Exception e)
                {
                    Debug.LogException(e, this);
                }
            }
            float silent = 1f - w;
            foreach (var kv in _frame.Table)
            {
                var kind = KindOf(kv.Key);
                if (kind == Kind.Look) continue;                       // merged below as signed directions
                float v = kind == Kind.Mouth ? kv.Value * silent : kv.Value;
                if (v != 0f) _mix[kv.Key] = (_mix.TryGetValue(kv.Key, out var c) ? c : 0f) + v;
            }
            float pulse = _blendHasBlinks ? silent : 1f;               // a line with its own blinks keeps them
            MergeBlink("eyeBlinkLeft", _frame.blinkLeft * pulse);
            MergeBlink("eyeBlinkRight", _frame.blinkRight * pulse);
            MergeGaze(LookChannels[0], _frame.gazeLeft);
            MergeGaze(LookChannels[1], _frame.gazeRight);
            head += _frame.headDegrees;
        }

        void MergeBlink(string channel, float pulse)
        {
            if (pulse <= 0f) return;
            if (!_mix.TryGetValue(channel, out var v) || pulse > v) _mix[channel] = pulse;
        }

        float LookValue(string channel) => (_mix.TryGetValue(channel, out var v) ? v : 0f) + _frame.Added(channel);

        void MergeGaze(string[] ch, Vector2 add)
        {
            float x = Mathf.Clamp(LookValue(ch[0]) - LookValue(ch[1]) + add.x, -1f, 1f);
            float y = Mathf.Clamp(LookValue(ch[2]) - LookValue(ch[3]) + add.y, -1f, 1f);
            _mix[ch[0]] = Mathf.Max(x, 0f);
            _mix[ch[1]] = Mathf.Max(-x, 0f);
            _mix[ch[2]] = Mathf.Max(y, 0f);
            _mix[ch[3]] = Mathf.Max(-y, 0f);
        }

        /// <summary>Timeline/Playables entry point for a single clip (used by LipSyncPlayableBehaviour).</summary>
        public void DriveExternal(LipSyncClip line, float time, float weight)
        {
            BeginBlend();
            AddBlend(line, time, weight);
            EndBlend();
        }

        /// <summary>Called when a Timeline stops driving this player: back to rest unless Play() is running.</summary>
        public void ReleaseExternal()
        {
            if (_state == State.Idle) Release();
        }

        /// <summary>Put every channel this player moved back to its resting value and forget the rest values
        /// (they are read again on the next line, so recipe changes in between are picked up).</summary>
        public void Release()
        {
            if (_shapes)
                foreach (var kv in _rest)
                    _shapes.Set(kv.Key, kv.Value);
            _rest.Clear();
            _written.Clear();
            _headDeg = Vector3.zero;
        }

        /// <summary>
        /// Read the resting face again (call after changing the recipe while face layers keep the face moving between lines).
        /// Channels the recipe changed since keep their new value; the others go back to the old rest first.
        /// </summary>
        /// <summary>The recipe set <paramref name="channel"/> to <paramref name="value"/> while this player moves it (an eyelid slider during
        /// a line): that is its rest now, and the next frame writes on top of it instead of putting the old rest back.</summary>
        public void SetRest(string channel, float value)
        {
            if (!_rest.ContainsKey(channel)) return;
            _rest[channel] = Mathf.Clamp01(value);
            _written.Remove(channel);
        }

        public void RefreshRest()
        {
            if (_shapes)
                foreach (var kv in _rest)
                {
                    bool ours = _written.TryGetValue(kv.Key, out var w) && Mathf.Abs(_shapes.Get(kv.Key) - w) < 1e-4f;
                    if (ours) _shapes.Set(kv.Key, kv.Value);
                }
            _rest.Clear();
            _written.Clear();
            _probe = null;
        }

        void Write(string channel, float delta)
        {
            if (!_rest.TryGetValue(channel, out float rest))
            {
                rest = Mathf.Clamp01(ReadCurrent(channel));
                _rest[channel] = rest;
            }
            float v = rest + (1f - rest) * Mathf.Clamp01(delta);
            if (_written.TryGetValue(channel, out float last) && Mathf.Abs(last - v) < 1e-4f) return;
            _written[channel] = v;
            _shapes.Set(channel, v);
        }

        Kind KindOf(string channel)
        {
            if (_kinds.TryGetValue(channel, out var kind)) return kind;
            if (channel.StartsWith("eyeBlink", StringComparison.Ordinal)) kind = Kind.Blink;
            else if (channel.StartsWith("eyeLook", StringComparison.Ordinal)) kind = Kind.Look;
            else if (channel.StartsWith("jaw", StringComparison.Ordinal) || channel.StartsWith("mouth", StringComparison.Ordinal) ||
                     channel == "tongueOut" || channel == "cheekPuff") kind = Kind.Mouth;
            else kind = Kind.Expression;
            _kinds[channel] = kind;
            return kind;
        }

        float Scale(string channel)
        {
            switch (KindOf(channel))
            {
                case Kind.Blink: return blinks ? 1f : 0f;
                case Kind.Look: return eyeDarts ? 1f : 0f;
                case Kind.Mouth: return mouthIntensity;
                default: return expressionIntensity;
            }
        }

        /// <summary>The resting value: what CharacterBlendshapes remembers, else what the face renderer shows.</summary>
        float ReadCurrent(string channel)
        {
            float v = _shapes.Get(channel);
            if (v != 0f) return v;
            if (_probe == null)
            {
                _probe = new Dictionary<string, KeyValuePair<SkinnedMeshRenderer, int>>();
                foreach (var smr in _shapes.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    var mesh = smr.sharedMesh;
                    if (!mesh) continue;
                    bool body = smr.name == "Body";
                    for (int i = 0; i < mesh.blendShapeCount; i++)
                    {
                        var n = CharacterBlendshapes.CleanName(mesh.GetBlendShapeName(i));
                        if (body || !_probe.ContainsKey(n)) _probe[n] = new KeyValuePair<SkinnedMeshRenderer, int>(smr, i);
                    }
                }
            }
            if (!_probe.TryGetValue(channel, out var p) || !p.Key) return 0f;
            // the mesh shows value + the art style's offset (anime brows): the rest is the value; Set adds the offset again
            return Mathf.Max(0f, p.Key.GetBlendShapeWeight(p.Value) / 100f - _shapes.StyleOffset(channel));
        }

        bool EnsureCharacter()
        {
            if (_shapes) return true;
            _shapes = GetComponent<CharacterBlendshapes>();
            if (!_shapes) _shapes = GetComponentInParent<CharacterBlendshapes>();
            if (!_shapes) _shapes = GetComponentInChildren<CharacterBlendshapes>();
            if (!_shapes && GetComponentInChildren<SkinnedMeshRenderer>(true)) _shapes = gameObject.AddComponent<CharacterBlendshapes>();
            _probe = null;
            FindHead();
            return _shapes;
        }

        void EnsureAudioSource()
        {
            if (audioSource) return;
            audioSource = GetComponent<AudioSource>();
            if (audioSource) return;
            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = spatialBlend;
        }

        // ------------------------------------------------------------------ head

        void FindHead()
        {
            if (_head) return;
            var anim = GetComponentInParent<Animator>();
            if (!anim) anim = GetComponentInChildren<Animator>();
            _root = anim ? anim.transform : transform;
            if (anim && anim.avatar && anim.isHuman)
            {
                _head = anim.GetBoneTransform(HumanBodyBones.Head);
                _neck = anim.GetBoneTransform(HumanBodyBones.Neck);
            }
            if (!_head) _head = FindDeep(_root, "Head");
            if (!_neck) _neck = FindDeep(_root, "Neck");
            if (_neck && (!_head || !_head.IsChildOf(_neck) || _head == _neck)) _neck = null;   // only a neck above this head
        }

        static Transform FindDeep(Transform t, string n)
        {
            if (t.name == n) return t;
            for (int i = 0; i < t.childCount; i++)
            {
                var found = FindDeep(t.GetChild(i), n);
                if (found) return found;
            }
            return null;
        }

        /// <summary>Turn the neck and head bones by this frame's head angles (nods, drift, looking at someone) on top of the pose
        /// they have: <see cref="neckShare"/> at the neck, the rest at the head. LateUpdate calls it every frame; editor batch
        /// renders (where LateUpdate does not run) call it after Evaluate.</summary>
        public void ApplyHead()
        {
            if (!_head) return;
            var root = _root ? _root : transform;
            float share = _neck ? Mathf.Clamp01(neckShare) : 0f;
            if (_neck) Turn(ref _neckTurn, _neck, _headDeg * share, root);
            Turn(ref _headTurn, _head, _headDeg * (1f - share), root);
        }

        /// <summary>Turn one bone by degrees in the character's frame: pitch about its right axis (+ = nod down),
        /// yaw about up (+ = turn right), roll about forward (+ = tilt toward its left).</summary>
        static void Turn(ref Turned turn, Transform bone, Vector3 deg, Transform root)
        {
            var current = bone.localRotation;
            // nothing (no Animator, no pose copier) rewrote the bone since our last write: start again from the un-turned pose
            bool untouched = turn.applied && current == turn.written;
            var baseRot = untouched ? turn.baseRot : current;
            if (deg == Vector3.zero)
            {
                if (untouched) bone.localRotation = turn.baseRot;
                turn.applied = false;
                return;
            }
            var world = Quaternion.AngleAxis(deg.y, root.up) * Quaternion.AngleAxis(deg.x, root.right) *
                        Quaternion.AngleAxis(deg.z, root.forward);
            var parentRot = bone.parent ? bone.parent.rotation : Quaternion.identity;
            var next = Quaternion.Inverse(parentRot) * world * parentRot * baseRot;
            bone.localRotation = next;
            turn.baseRot = baseRot;
            turn.written = next;
            turn.applied = true;
        }

        void RestoreHead()
        {
            Restore(ref _headTurn, _head);
            Restore(ref _neckTurn, _neck);
            _headDeg = Vector3.zero;
        }

        static void Restore(ref Turned turn, Transform bone)
        {
            if (bone && turn.applied && bone.localRotation == turn.written) bone.localRotation = turn.baseRot;
            turn.applied = false;
        }
    }
}
