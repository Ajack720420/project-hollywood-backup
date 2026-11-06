using System.Collections.Generic;
using ProjectHollywood.Config;
using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using ProjectHollywood.UI;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Every peer's side of the party events (PartyEventRules): a stinger when one starts, a chip under the objective
    /// with its clock and what it means for you, the blackout itself (the scene's lights flicker and die, the ambient
    /// sinks, auto exposure holds still so the dark stays dark, then the power buzzes back), the paparazzi's flashes
    /// (a burst of light on Diddy and, for guests, a marker), and the security sweep's passes (markers for Diddy; a
    /// warning for a guest it caught). World markers and minimap dots read <see cref="Pings"/>. Presentation only.
    /// </summary>
    [DefaultExecutionOrder(225)]
    public sealed class PartyEventPresenter : MonoBehaviour
    {
        public struct EventPing
        {
            public Vector3 at;
            public string label;
            public Color color;
            public float until;
            public bool forDiddy;
            /// <summary>A teammate's ping: who placed it (their NetworkObjectId), so their next one replaces it; 0 for events.</summary>
            public ulong sender;
        }

        /// <summary>Markers the HUD and minimap draw for the local player (filter by <c>forDiddy</c> against your role).</summary>
        public static readonly List<EventPing> Pings = new List<EventPing>();

        /// <summary>Puts a marker up, or moves the one with the same sender: for markers refreshed every frame (the X-ray,
        /// Diddy's power case), whose short <c>until</c> lets them lapse once nothing refreshes them.</summary>
        public static void Hold(EventPing ping)
        {
            for (int i = 0; i < Pings.Count; i++) if (Pings[i].sender == ping.sender) { Pings[i] = ping; return; }
            Pings.Add(ping);
        }

        // What's left of each when the power is out. The street is lit mostly by the ambient sky colour, so that is the big
        // one; these leave shapes readable (Recordings/PartyEvents_2026-10-22/events.png review).
        private const float FlickerSeconds = .9f, KeepDirectional = .3f, KeepOther = .05f, KeepAmbient = .4f;
        private static readonly Color BlackoutColor = new Color(.55f, .62f, 1f), BassColor = new Color(1f, .35f, .85f),
            PressColor = new Color(1f, .95f, .72f), SweepColor = new Color(1f, .3f, .25f), HypeColor = new Color(1f, .62f, .15f);

        private Canvas _canvas;
        private RectTransform _chip;
        private Image _chipFill;
        private Text _chipTitle, _chipHint;
        private PartyEvent _shown = PartyEvent.None;
        private float _caughtUntil;

        // Blackout state: every light it dimmed with its own intensity, and the scene's ambient as it was.
        private readonly List<(Light light, float intensity, bool directional)> _lights = new List<(Light, float, bool)>();
        private SphericalHarmonicsL2 _ambient;
        private float _ambientIntensity, _dark;
        private bool _blackout, _holdingExposure, _exposureWasAuto, _gridShown;
        // A camp generator's cut (GeneratorRules) takes out the mains, not the moon: the sky keeps most of its light.
        private float _keepAmbient = KeepAmbient;
        private bool _gridOnly;
        private const ulong GeneratorPing = 0xC0FFEEUL;
        private Scene _blackoutScene;
        private SceneExposureBridge _exposure;

        private void Awake()
        {
            Build();
            MatchStateNetwork.PaparazziFlashed += OnFlash;
            MatchStateNetwork.SweepSeen += OnSweep;
        }

        private void OnDestroy()
        {
            MatchStateNetwork.PaparazziFlashed -= OnFlash;
            MatchStateNetwork.SweepSeen -= OnSweep;
            Pings.Clear();
            // Only put the lights back in the scene they were taken from (a menu scene has its own ambient).
            if (_blackout && SceneManager.GetActiveScene() == _blackoutScene) { ApplyDark(0f); Restore(); }
            if (_lightShow) TickPartyLights(false);
        }

        private void Build()
        {
            var go = new GameObject("Party event canvas");
            go.transform.SetParent(transform, false);
            _canvas = go.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay; _canvas.sortingOrder = 4;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; ProjectHollywood.UI.UiScale.Apply(scaler, new Vector2(1920, 1080)); scaler.matchWidthOrHeight = .5f;

            // Under the objective strip, clear of the announcement banner's text below it (1080p reference pixels).
            _chip = UiFactory.CreatePanel(go.transform, "PartyEventChip", new Vector2(.5f, 1f), new Vector2(.5f, 1f), Vector2.zero, Vector2.zero, new Color(.035f, .045f, .055f, .88f));
            _chip.pivot = new Vector2(.5f, 1f); _chip.anchoredPosition = new Vector2(0f, -166f); _chip.sizeDelta = new Vector2(470f, 62f);
            _chip.GetComponent<Image>().raycastTarget = false;
            var bar = UiFactory.CreatePanel(_chip, "Clock", new Vector2(.02f, .06f), new Vector2(.98f, .14f), Vector2.zero, Vector2.zero, new Color(.14f, .17f, .18f, 1f));
            _chipFill = UiFactory.CreatePanel(bar, "Left", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, Color.white).GetComponent<Image>();
            _chipTitle = UiFactory.CreateText(_chip, "Title", "", 24, TextAnchor.MiddleCenter, Color.white, new Vector2(0f, .5f), new Vector2(1f, 1f), Vector2.zero, Vector2.zero);
            _chipHint = UiFactory.CreateText(_chip, "Hint", "", 15, TextAnchor.MiddleCenter, HollywoodUiTheme.Paper, new Vector2(0f, .16f), new Vector2(1f, .52f), Vector2.zero, Vector2.zero);
            HollywoodUiTheme.ApplyDisplayFont(_chipTitle, true); HollywoodUiTheme.ApplyDisplayFont(_chipHint);
            _chipTitle.raycastTarget = _chipHint.raycastTarget = false;
            _chipTitle.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, .85f);
            _chip.gameObject.SetActive(false);
        }

        private void LateUpdate()
        {
            var match = MatchStateNetwork.Instance;
            var local = NetworkPlayerCharacter.LocalPlayer;
            bool playing = match != null && match.IsSpawned && match.Phase.Value == MatchPhase.Playing;
            PartyEvent now = playing ? match.PartyEventNow.Value : PartyEvent.None;
            if (now != _shown)
            {
                if (now != PartyEvent.None) Stinger(now);
                else if (_shown == PartyEvent.Blackout && playing) PlayClip("Event_PowerBack", .8f);
                _shown = now;
            }
            Pings.RemoveAll(p => p.until <= Time.time);
            if (!playing) Pings.Clear();
            // The camp generator (Cristal Lake): Diddy cut the power. The same blackout, but on the mains only.
            bool gridOut = playing && GeneratorRules.PowerOut;
            if (gridOut != _gridShown)
            {
                if (gridOut && now != PartyEvent.Blackout) Stinger(PartyEvent.Blackout);
                else if (!gridOut && playing && now != PartyEvent.Blackout) PlayClip("Event_PowerBack", .8f);
                _gridShown = gridOut;
            }
            var generator = GeneratorInteractable.Instance;
            if (gridOut && generator != null && local != null && local.Role.Value == PlayerRole.Survivor && !local.IsTraitor.Value)
                Hold(new EventPing { at = generator.UsePoint + Vector3.up * 2.4f, label = "GENERATOR", color = BlackoutColor, until = Time.time + .25f, forDiddy = false, sender = GeneratorPing });

            TickBlackout(now == PartyEvent.Blackout || gridOut, gridOut && now != PartyEvent.Blackout);
            TickPartyLights(now == PartyEvent.BassDrop);

            bool chip = (now != PartyEvent.None || gridOut) && local != null && local.IsSpawned && !PlayerMenuUI.IsOpen;
            if (_chip.gameObject.activeSelf != chip) _chip.gameObject.SetActive(chip);
            if (!chip) return;
            bool diddy = local.Role.Value == PlayerRole.Hunter || local.IsTraitor.Value;
            if (now == PartyEvent.None)
            {
                float back = generator != null ? generator.BackIn : 0f;
                _chipTitle.text = $"POWER CUT  {Mathf.CeilToInt(back)}s";
                _chipTitle.color = BlackoutColor;
                _chipHint.text = diddy ? "THEY CAN'T SEE THE TRAIL. THEY'RE SLOW." : "RESTART THE GENERATOR (IT'S LOUD)";
                _chipHint.color = HollywoodUiTheme.Paper;
                _chipFill.color = BlackoutColor;
                _chipFill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(back / GeneratorRules.MaxOutSeconds), 1f);
                _chip.localScale = Vector3.one;
                return;
            }
            Color color = ColorOf(now);
            float left = match.PartyEventLeft.Value, duration = PartyEventRules.Duration(now);
            _chipTitle.text = $"{PartyEventRules.Title(now)}  {Mathf.CeilToInt(left)}s";
            _chipTitle.color = color;
            bool caught = Time.time < _caughtUntil;
            _chipHint.text = caught ? "THE CAMERAS SAW YOU — MOVE!" : PartyEventRules.Hint(now, diddy);
            _chipHint.color = caught && Mathf.Repeat(Time.time, .4f) < .25f ? SweepColor : HollywoodUiTheme.Paper;
            _chipFill.color = color;
            _chipFill.rectTransform.anchorMax = new Vector2(duration > 0f ? Mathf.Clamp01(left / duration) : 0f, 1f);
            // A little pulse on the bass.
            _chip.localScale = Vector3.one * (now == PartyEvent.BassDrop ? 1f + Kick() * .06f : 1f);
        }

        public static Color ColorOf(PartyEvent e) => e switch
        {
            PartyEvent.Blackout => BlackoutColor,
            PartyEvent.BassDrop => BassColor,
            PartyEvent.Paparazzi => PressColor,
            PartyEvent.SecuritySweep => SweepColor,
            PartyEvent.HypeMan => HypeColor,
            _ => Color.white
        };

        private void Stinger(PartyEvent e)
        {
            string clip = e switch
            {
                PartyEvent.Blackout => "Event_Blackout",
                PartyEvent.BassDrop => "Event_BassDrop",
                PartyEvent.Paparazzi => "Event_Paparazzi",
                PartyEvent.SecuritySweep => "Event_Sweep",
                PartyEvent.HypeMan => "Event_HypeMan",
                _ => null
            };
            if (clip != null && !PlayClip(clip, .9f)) ProjectHollywood.Audio.AudioManager.Instance?.Play2D(ProjectHollywood.Audio.SoundCue.AbilityActivate, .8f);
        }

        private static readonly Dictionary<string, AudioClip> _clips = new Dictionary<string, AudioClip>();
        private AudioSource _source;

        private bool PlayClip(string name, float volume)
        {
            if (!_clips.TryGetValue(name, out var clip)) _clips[name] = clip = Resources.Load<AudioClip>("Audio/Music/" + name);
            if (clip == null) return false;
            if (_source == null) { _source = gameObject.AddComponent<AudioSource>(); _source.spatialBlend = 0f; _source.playOnAwake = false; }
            float master = ProjectHollywood.Audio.AudioManager.Instance != null ? ProjectHollywood.Audio.AudioManager.Instance.masterVolume : .65f;
            _source.PlayOneShot(clip, volume * master);
            return true;
        }

        // ------------------------------------------------------------------ paparazzi and sweep

        private void OnFlash(Vector3 at)
        {
            Pings.Add(new EventPing { at = at + Vector3.up * 2.4f, label = "DIDDY", color = PressColor, until = Time.time + PartyEventRules.FlashShownSeconds, forDiddy = false });
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            var flash = new GameObject("Paparazzi flash").AddComponent<Light>();
            flash.type = LightType.Point; flash.color = new Color(1f, .97f, .92f); flash.range = 14f; flash.intensity = 9f; flash.shadows = LightShadows.None;
            flash.transform.position = at + Vector3.up * 2.2f;
            flash.gameObject.AddComponent<FlashFade>();
        }

        private void OnSweep(Vector3[] seen)
        {
            var local = NetworkPlayerCharacter.LocalPlayer;
            if (local == null || seen == null) return;
            if (local.Role.Value == PlayerRole.Hunter)
            {
                foreach (var at in seen)
                    Pings.Add(new EventPing { at = at + Vector3.up * 2.2f, label = "SEEN", color = SweepColor, until = Time.time + PartyEventRules.SweepShownSeconds, forDiddy = true });
                PlayClip("Event_SweepPass", .55f);
                return;
            }
            foreach (var at in seen)
                if ((at - local.transform.position).sqrMagnitude < 2.5f * 2.5f) { _caughtUntil = Time.time + PartyEventRules.SweepShownSeconds; PlayClip("Event_SweepPass", .45f); break; }
        }

        private sealed class FlashFade : MonoBehaviour
        {
            private Light _light; private float _age;
            private void Awake() => _light = GetComponent<Light>();
            private void Update()
            {
                _age += Time.deltaTime;
                _light.intensity = 9f * Mathf.Clamp01(1f - _age / .35f);
                if (_age > .35f) Destroy(gameObject);
            }
        }

        // ------------------------------------------------------------------ blackout

        private void TickBlackout(bool on, bool gridOnly = false)
        {
            if (on && !_blackout) BeginBlackout(gridOnly);
            if (!_blackout) return;
            _dark = Mathf.MoveTowards(_dark, on ? 1f : 0f, Time.deltaTime / FlickerSeconds);
            // Flicker on the way down and back up: the power stutters before it gives out (and before it holds).
            float shown = _dark > 0f && _dark < 1f ? (Random.value < .35f ? 1f - _dark * .4f : _dark) : _dark;
            ApplyDark(shown);
            if (!on && _dark <= 0f) Restore();
        }

        private void BeginBlackout(bool gridOnly = false)
        {
            _blackout = true; _dark = 0f;
            _gridOnly = gridOnly; _keepAmbient = gridOnly ? .8f : KeepAmbient;
            _blackoutScene = SceneManager.GetActiveScene();
            _lights.Clear();
            _fires = null;
            // Lights the phone light budget has parked go dark too, so none comes back at full strength mid-blackout.
            foreach (var light in FindObjectsByType<Light>(FindObjectsSortMode.None))
                if ((light.enabled || PhoneLightBudget.IsParked(light)) && RunsOnMains(light) && !(gridOnly && light.type == LightType.Directional))
                    _lights.Add((light, light.intensity, light.type == LightType.Directional));
            _ambient = RenderSettings.ambientProbe;
            _ambientIntensity = RenderSettings.ambientIntensity;
            _exposure = FindFirstObjectByType<SceneExposureBridge>();
            if (_exposure != null) { _exposureWasAuto = _exposure.automatic; _exposure.automatic = false; _holdingExposure = true; }
        }

        private HashSet<Light> _fires;

        /// <summary>
        /// Does the blackout take this light out? Not flashlights or anything else a player carries (batteries), not the
        /// fire pits (EstateAmbientMotion flickers those itself), and not the match's own markers (receipt glows, tip-line
        /// lamps, signing-table lamps, flashes), which all hang under the presenters' object, this one's too.
        /// </summary>
        public bool RunsOnMains(Light light)
        {
            if (light == null || light.GetComponentInParent<NetworkPlayerCharacter>() != null || light.transform.IsChildOf(transform) ||
                light.GetComponent<FlashFade>() != null || light.GetComponentInParent<OffGridLight>() != null) return false;
            if (_fires == null)
            {
                _fires = new HashSet<Light>();
                foreach (var motion in FindObjectsByType<EstateAmbientMotion>(FindObjectsSortMode.None))
                    foreach (var fire in motion.lights) if (fire) _fires.Add(fire);
            }
            return !_fires.Contains(light);
        }

        private void ApplyDark(float dark)
        {
            foreach (var (light, intensity, directional) in _lights)
                if (light) light.intensity = intensity * Mathf.Lerp(1f, directional ? KeepDirectional : KeepOther, dark);
            SetAmbient(Mathf.Lerp(1f, _keepAmbient, dark));
        }

        // Detroit's ambient is a trilight sky colour, and Unity derives the ambient probe from the colours, so the colours
        // are what has to go down. GameplayBrightness owns them (it also blends them indoors), so the blackout dims through
        // it; the probe is set directly only for skybox-lit scenes.
        private void SetAmbient(float k)
        {
            GameplayBrightness.Dimmer = k;
            GameplayBrightness.Apply();
            if (RenderSettings.ambientMode != AmbientMode.Skybox) return;
            RenderSettings.ambientIntensity = _ambientIntensity * k;
            RenderSettings.ambientProbe = _ambient * k;
        }

        private void Restore()
        {
            foreach (var (light, intensity, _) in _lights) if (light) light.intensity = intensity;
            _lights.Clear();
            SetAmbient(1f);
            if (_holdingExposure && _exposure != null) _exposure.automatic = _exposureWasAuto;
            _holdingExposure = false; _blackout = false; _dark = 0f;
        }

        // ------------------------------------------------------------------ bass drop light show

        // The rooms around the speakers, not the whole mansion (45 m took in 265 lights).
        private const float PartyLightReach = 25f;
        private static readonly Color[] PartyColors = { new Color(1f, .25f, .85f), new Color(.25f, .85f, 1f), new Color(1f, .8f, .25f) };
        private readonly List<(Light light, float intensity, Color color)> _partyLights = new List<(Light, float, Color)>();
        private bool _lightShow;

        // How hard the kick is hitting right now (1 on the beat, falling away), in time with the music when it plays.
        private static float Kick()
        {
            var music = ProjectHollywood.Audio.PartyMusicDirector.Instance;
            float phase;
            if (music == null || !music.TryBeat(out _, out phase))
                phase = Mathf.Repeat(Time.time * ProjectHollywood.Audio.PartyMusicDirector.Bpm / 60f, 1f);
            return Mathf.Exp(-phase * 5f);
        }

        // The bass drop: every powered light near the party (club, lounge, pool bar) pumps with the kick and changes colour
        // on each beat; afterwards each one is put back exactly as it was.
        private void TickPartyLights(bool on)
        {
            if (on && !_lightShow)
            {
                _lightShow = true;
                _partyLights.Clear();
                foreach (var light in FindObjectsByType<Light>(FindObjectsSortMode.None))
                {
                    if (!light.enabled && !PhoneLightBudget.IsParked(light) || light.type == LightType.Directional || !RunsOnMains(light)) continue;
                    foreach (var spot in ProjectHollywood.Audio.PartyMusicDirector.PartySpots)
                        if ((light.transform.position - spot).sqrMagnitude < PartyLightReach * PartyLightReach) { _partyLights.Add((light, light.intensity, light.color)); break; }
                }
            }
            if (!_lightShow) return;
            if (!on)
            {
                foreach (var (light, intensity, color) in _partyLights) if (light) { light.intensity = intensity; light.color = color; }
                _partyLights.Clear(); _lightShow = false;
                return;
            }
            int beat = 0;
            var music = ProjectHollywood.Audio.PartyMusicDirector.Instance;
            if (music == null || !music.TryBeat(out beat, out _)) beat = Mathf.FloorToInt(Time.time * ProjectHollywood.Audio.PartyMusicDirector.Bpm / 60f);
            float kick = Kick();
            Color party = PartyColors[Mathf.Abs(beat) % PartyColors.Length];
            foreach (var (light, intensity, color) in _partyLights)
            {
                if (!light) continue;
                light.intensity = intensity * (.7f + 1.6f * kick);
                light.color = Color.Lerp(color, party, .6f);
            }
        }

        /// <summary>How many lights the bass drop's light show is driving right now.</summary>
        public int PartyLightCount => _lightShow ? _partyLights.Count : 0;

        /// <summary>How dark the blackout has the scene right now (0 lit .. 1 out), for tests and tools.</summary>
        public float Darkness => _blackout ? _dark : 0f;
    }
}
