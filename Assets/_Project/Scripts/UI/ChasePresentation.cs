using ProjectHollywood.Audio;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    /// <summary>
    /// Owner-only chase presentation from the host's replicated ChaseHeat: a stinger and "SPOTTED" banner when a chase
    /// starts, chase music that rises with the heat, and a relief cue with "LOST HIM" when the survivor gets away.
    /// The music is ChaseTheme ("Sombras que caminhan", a slasher-film beat): it only plays during a chase, never as
    /// a bed over normal play, so its arrival means he has seen you (and it never competes with footsteps and the
    /// heartbeat while you are still hidden). The hunter gets the mirrored version, a little lower so it never covers
    /// the footsteps he is listening for. Reads replicated state only; never writes gameplay or network state.
    /// </summary>
    public sealed class ChasePresentation : MonoBehaviour
    {
        // The generated loop it replaced was mastered about 5 dB quieter than the theme, hence .46 against .8.
        private const float MusicVolume = .8f, ThemeVolume = .46f, HunterThemeFactor = .75f;
        private NetworkPlayerCharacter _player;
        private Text _banner, _subline;
        private HudShape _stamp, _chip;
        private AudioSource _music, _cue;
        private AudioClip _loop, _stinger, _escape;
        private bool _theme;
        private float _resume;
        private float _bannerAge = 100f, _bannerLife, _level, _lastStinger = -100f, _chaseStarted, _lastElimination = -100f;
        private bool _chasing;

        public bool Chasing => _chasing;
        public float MusicLevel => _level;
        public bool MusicPlaying => _music != null && _music.isPlaying;
        public string MusicClipName => _music != null && _music.clip != null ? _music.clip.name : "";
        public string Banner => _banner != null ? _banner.text : "";
        public int StingersPlayed { get; private set; }
        public int EscapesPlayed { get; private set; }

        public static void Attach(NetworkPlayerCharacter player)
        {
            var go = new GameObject("ChasePresentation", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            go.transform.SetParent(player.transform, false);
            go.AddComponent<ChasePresentation>().Configure(player);
        }

        private void Configure(NetworkPlayerCharacter player)
        {
            _player = player;
            var canvas = GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 4;
            var scaler = GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            UiScale.Apply(scaler, new Vector2(1280, 720));
            scaler.matchWidthOrHeight = .5f;
            _banner = Label("ChaseBanner", 42, new Vector2(.2f, .6f), new Vector2(.8f, .7f));
            _banner.fontStyle = FontStyle.Bold;
            _subline = Label("ChaseSubline", 16, new Vector2(.2f, .555f), new Vector2(.8f, .6f));
            // Tabloid stamp: heavy type a few degrees off square inside a frame of its colour (a child, so it punches and
            // fades with it); the line under it on a dark slanted chip drawn just behind it.
            HudFonts.Use(_banner, true, 44, Color.clear);
            _banner.rectTransform.localEulerAngles = new Vector3(0f, 0f, 4f);
            _stamp = HudKit.Frame(_banner.transform, "StampFrame", Color.white, 3.5f);
            HudFonts.Use(_subline, false, 15, Color.clear, FontStyle.Bold, 1f);
            _chip = HudKit.Make<HudShape>(transform, "SublineChip");
            _chip.transform.SetSiblingIndex(_subline.transform.GetSiblingIndex());
            _chip.Slant(10, 0, 10, 0).Set(HudKit.InkTop, HudKit.InkBottom);
            var chip = _chip.rectTransform; chip.anchorMin = chip.anchorMax = new Vector2(.5f, .5775f); chip.pivot = new Vector2(.5f, .5f);
            // The theme; the generated loop stands in if it is ever missing.
            _loop = Resources.Load<AudioClip>("Audio/Music/ChaseTheme");
            _theme = _loop != null;
            if (!_theme) _loop = Resources.Load<AudioClip>("Audio/Music/ChaseLoop");
            if (_loop != null && _loop.loadState == AudioDataLoadState.Unloaded) _loop.LoadAudioData();
            _stinger = Resources.Load<AudioClip>("Audio/Music/ChaseStinger");
            _escape = Resources.Load<AudioClip>("Audio/Music/ChaseEscape");
            _music = Source("ChaseMusic", true); _music.clip = _loop;
            _cue = Source("ChaseCue", false);
            _player.CombatFeedbackReceived += OnFeedback;
        }

        // A chase that ends in an elimination is not an escape: the victim's heat drops to zero as they go down.
        private void OnFeedback(CombatFeedback feedback)
        {
            if (feedback.Kind == CombatFeedbackKind.Elimination) _lastElimination = Time.unscaledTime;
        }

        private Text Label(string name, int size, Vector2 min, Vector2 max)
        {
            var text = UiFactory.CreateText(transform, name, "", size, TextAnchor.MiddleCenter, Color.clear, min, max, Vector2.zero, Vector2.zero);
            text.raycastTarget = false;
            text.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, .85f);
            return text;
        }

        private AudioSource Source(string name, bool loop)
        {
            var go = new GameObject(name); go.transform.SetParent(transform, false);
            var source = go.AddComponent<AudioSource>();
            source.playOnAwake = false; source.loop = loop; source.spatialBlend = 0f; source.priority = 32;
            return source;
        }

        private void Show(string banner, string subline, Color color, float life)
        {
            _banner.text = banner; _subline.text = subline;
            _banner.color = color; _subline.color = new Color(.92f, .9f, .86f);
            _bannerAge = 0f; _bannerLife = life;
            var frame = _stamp.rectTransform;
            frame.anchorMin = frame.anchorMax = frame.pivot = new Vector2(.5f, .5f); frame.anchoredPosition = Vector2.zero;
            frame.sizeDelta = new Vector2(_banner.preferredWidth + 34f, 56f);
            _chip.rectTransform.sizeDelta = new Vector2(_subline.preferredWidth + _subline.text.Length * 1f + 44f, 26f);
        }

        private void Cue(AudioClip clip, float volume)
        {
            var audio = AudioManager.Instance;
            if (clip == null || audio == null || audio.masterVolume <= 0f) return;
            _cue.PlayOneShot(clip, Mathf.Clamp01(audio.masterVolume * volume));
        }

        private void LateUpdate()
        {
            if (_player == null || !_player.IsSpawned || !_player.IsOwner) return;
            float dt = Time.unscaledDeltaTime;
            var match = MatchStateNetwork.Instance;
            bool playing = match != null && match.IsSpawned && match.Phase.Value == MatchPhase.Playing;
            bool alive = playing && _player.IsAlive.Value;
            bool hunter = _player.Role.Value == PlayerRole.Hunter;
            float heat = alive ? ChaseRules.Read(_player.ChaseHeat.Value) : 0f;

            bool chasing = alive && ChaseRules.Chasing(_chasing, heat);
            if (chasing && !_chasing)
            {
                _chaseStarted = Time.unscaledTime;
                if (Time.unscaledTime - _lastStinger >= ChaseRules.StingerCooldown)
                {
                    _lastStinger = Time.unscaledTime; StingersPlayed++;
                    Cue(_stinger, .9f);
                    if (hunter) Show("TARGET SPOTTED", GameControls.UsingController && ControlHints.TeachLock ? $"Close guests auto-lock · {GameControls.LockOnLabel} reaches further" : "Run them down before they break your line of sight", new Color(1f, .45f, .25f), 1.8f);
                    else Show("SPOTTED!", "Run — break his line of sight", new Color(1f, .22f, .18f), 1.8f);
                }
            }
            else if (!chasing && _chasing && alive && Time.unscaledTime - _chaseStarted > 2f && Time.unscaledTime - _lastElimination > 3f)
            {
                EscapesPlayed++;
                if (hunter) Show("LOST THEM", "Listen for footsteps", new Color(.85f, .82f, .76f), 1.6f);
                else { Cue(_escape, .8f); Show("LOST HIM", "You broke the chase", new Color(.5f, 1f, .62f), 1.6f); }
            }
            _chasing = chasing;

            // Music: rises fast with the chase, drains slowly after it, cuts quickly on elimination or match end.
            float target = ChaseRules.MusicLevel(heat, chasing);
            float rate = target > _level ? 3f : alive ? .45f : 2.5f;
            _level = Mathf.MoveTowards(_level, target, rate * dt);
            var audioManager = AudioManager.Instance;
            float master = audioManager != null ? audioManager.masterVolume : 0f;
            if (_level > .005f && _loop != null)
            {
                // Waits for the track's data (it loads in the background) rather than starting on silence.
                if (!_music.isPlaying && _loop.loadState == AudioDataLoadState.Loaded)
                {
                    if (_theme) _music.timeSamples = Mathf.Clamp(Mathf.RoundToInt(ChaseRules.ThemeStart(_resume, _loop.length) * _loop.frequency), 0, _loop.samples - 1);
                    _music.Play();
                }
                float volume = _theme ? ThemeVolume * (hunter ? HunterThemeFactor : 1f) : MusicVolume;
                _music.volume = Mathf.Clamp01(master * volume * _level);
            }
            else if (_music.isPlaying)
            {
                if (_theme) _resume = _music.time;
                _music.Stop();
            }

            _bannerAge += dt;
            bool visible = GameplayHudUI.IsEssentialHudVisible && !PlayerMenuUI.IsOpen && _bannerAge < _bannerLife;
            float alpha = visible ? Mathf.Clamp01((_bannerLife - _bannerAge) * 3f) : 0f;
            Fade(_banner, alpha); Fade(_subline, alpha * .9f);
            _stamp.outlineColor = _banner.color; _stamp.SetVerticesDirty();
            _chip.color = new Color(1f, 1f, 1f, alpha * .9f);
            _banner.rectTransform.localScale = Vector3.one * CombatFeedbackRules.Punch(_bannerAge, .35f, .22f);
        }

        private static void Fade(Text text, float alpha) { var c = text.color; c.a = alpha; text.color = c; }

        private void OnDestroy()
        {
            if (_player != null) _player.CombatFeedbackReceived -= OnFeedback;
            if (_music != null) _music.Stop();
        }
    }
}
