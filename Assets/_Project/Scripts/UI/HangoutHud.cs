using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    /// <summary>
    /// Owner-only readout at a hangout: a crosshair while a gun is out, which gun it is and how to change it, and a small
    /// speedometer with the controls while sitting in a car, and who's IT while a game of tag runs. Built once and only
    /// touched when what it says changes.
    /// </summary>
    public sealed class HangoutHud : MonoBehaviour
    {
        private NetworkPlayerCharacter _player;
        private Text _hint, _reticle, _speed, _chill, _tag, _scores;
        private Text _zombieBanner, _combatNotice;
        private string _zombieShown = "";
        private float _nextZombieAt, _combatNoticeUntil;
        private string _scoresShown = "";
        private float _nextScoresAt;
        private static readonly Color ScoreAhead = new Color(.54f, .91f, .62f), ScoreBehind = new Color(1f, .55f, .48f), ScoreEven = new Color(.97f, .93f, .82f);
        private string _hintShown = "", _speedShown = "", _tagShown = "";
        private float _nextTagAt;
        private static readonly Color TagItColor = new Color(1f, .45f, .62f), TagColor = new Color(.97f, .93f, .82f);
        private bool _reticleOn;
        private bool _chillOn;
        private bool? _touchLayout;
        // The car radio's line (CarRadioRules): what's on, and a little pop when the station changes or you get in.
        private Text _radio;
        private string _radioShown = "";
        private HangoutVehicle _radioCar;
        private byte _radioStation = byte.MaxValue;
        private float _radioPopAt = -10f, _nextRadioAt;
        private static readonly Color RadioColor = new Color(.97f, .9f, .72f), RadioPopColor = new Color(1f, .78f, .38f);

        public static void Attach(NetworkPlayerCharacter player)
        {
            if (player.GetComponentInChildren<HangoutHud>()) return;
            var go = new GameObject("Hangout HUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            go.transform.SetParent(player.transform, false);
            go.AddComponent<HangoutHud>().Build(player);
        }

        private void Build(NetworkPlayerCharacter player)
        {
            _player = player;
            var canvas = GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 3;
            var scaler = GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            UiScale.Apply(scaler, new Vector2(1280, 720)); scaler.matchWidthOrHeight = .5f;
            _reticle = UiFactory.CreateText(transform, "Gun reticle", "+", 26, TextAnchor.MiddleCenter, new Color(1f, .92f, .55f),
                new Vector2(.48f, .48f), new Vector2(.52f, .52f), Vector2.zero, Vector2.zero);
            _hint = UiFactory.CreateText(transform, "Gun and car hint", "", 15, TextAnchor.MiddleCenter, new Color(.97f, .93f, .82f),
                new Vector2(.2f, .245f), new Vector2(.8f, .295f), Vector2.zero, Vector2.zero);
            _speed = UiFactory.CreateText(transform, "Speedometer", "", 34, TextAnchor.MiddleRight, new Color(1f, .93f, .7f),
                new Vector2(.74f, .07f), new Vector2(.975f, .17f), Vector2.zero, Vector2.zero);
            HollywoodUiTheme.ApplyDisplayFont(_speed, true);
            _chill = UiFactory.CreateText(transform, "Chill mode status", "CHILL MODE · PRANKS OFF", 13, TextAnchor.MiddleCenter, new Color(.54f, .91f, .82f),
                new Vector2(.34f, .845f), new Vector2(.66f, .88f), Vector2.zero, Vector2.zero);
            _tag = UiFactory.CreateText(transform, "Tag status", "", 17, TextAnchor.MiddleCenter, TagColor,
                new Vector2(.2f, .795f), new Vector2(.8f, .84f), Vector2.zero, Vector2.zero);
            _tag.supportRichText = false;
            // The NBA score line (SCORES page), just under the tag and chill lines below the marquee: only when it's turned on and
            // the favourite team has a game around now.
            _scores = UiFactory.CreateText(transform, "NBA score chip", "", 17, TextAnchor.MiddleCenter, ScoreEven,
                new Vector2(.28f, .745f), new Vector2(.72f, .79f), Vector2.zero, Vector2.zero);
            _scores.supportRichText = false;
            HollywoodUiTheme.ApplyDisplayFont(_scores, true);
            _scores.gameObject.AddComponent<Shadow>().effectColor = new Color(0f, 0f, 0f, .9f);
            HollywoodUiTheme.ApplyDisplayFont(_tag, true);
            _radio = UiFactory.CreateText(transform, "Car radio", "", 17, TextAnchor.MiddleCenter, RadioColor,
                new Vector2(.25f, .30f), new Vector2(.75f, .345f), Vector2.zero, Vector2.zero);
            _radio.supportRichText = false;
            HollywoodUiTheme.ApplyDisplayFont(_radio, true);
            _zombieBanner = UiFactory.CreateText(transform, "Zombie swarm banner", "", 17, TextAnchor.MiddleCenter, new Color(.48f, .96f, .52f),
                new Vector2(.18f, .695f), new Vector2(.82f, .74f), Vector2.zero, Vector2.zero);
            _zombieBanner.supportRichText = false;
            HollywoodUiTheme.ApplyDisplayFont(_zombieBanner, true);
            _combatNotice = UiFactory.CreateText(transform, "Combat hit notice", "", 19, TextAnchor.MiddleCenter, new Color(1f, .92f, .55f),
                new Vector2(.28f, .55f), new Vector2(.72f, .60f), Vector2.zero, Vector2.zero);
            _combatNotice.supportRichText = false;
            HollywoodUiTheme.ApplyDisplayFont(_combatNotice, true);
            // Over a dark street or a bright window alike.
            foreach (var text in new[] { _hint, _speed, _reticle, _chill, _tag, _radio, _zombieBanner, _combatNotice }) text.gameObject.AddComponent<Shadow>().effectColor = new Color(0f, 0f, 0f, .9f);
            foreach (var graphic in GetComponentsInChildren<Graphic>()) graphic.raycastTarget = false;
            _reticle.enabled = false;
            _chill.enabled = false;
        }

        // The speedometer sits bottom right on a desktop; a touch screen's thumb cluster is there, so it goes under the round timer.
        private void LayoutFor(bool touch)
        {
            var tag = _tag.rectTransform;
            tag.anchorMin = new Vector2(.2f, touch ? .70f : .795f); tag.anchorMax = new Vector2(.8f, touch ? .745f : .84f);
            // The radio sits over the driving hint on a desktop; on a touch screen (no hint line, thumbs at the bottom) under the tag line.
            var radio = _radio.rectTransform;
            radio.anchorMin = new Vector2(.25f, touch ? .655f : .30f); radio.anchorMax = new Vector2(.75f, touch ? .70f : .345f);
            var rect = _speed.rectTransform;
            if (touch) { rect.anchorMin = new Vector2(.38f, .76f); rect.anchorMax = new Vector2(.62f, .84f); _speed.alignment = TextAnchor.MiddleCenter; _speed.fontSize = 28; }
            else { rect.anchorMin = new Vector2(.74f, .07f); rect.anchorMax = new Vector2(.975f, .17f); _speed.alignment = TextAnchor.MiddleRight; _speed.fontSize = 34; }
        }

        private void Update()
        {
            if (!_player) return;
            bool live = MatchStateNetwork.HangoutLive && _player.IsSpawned && _player.IsAlive.Value && GameplayHudUI.IsEssentialHudVisible &&
                !PlayerMenuUI.IsOpen && _player.Role.Value == PlayerRole.Survivor;
            var car = live ? _player.RidingVehicle : null;
            var gun = live && car == null && !_player.IsHidden.Value ? _player.HangoutGunHeld : HangoutGun.Fists;

            bool reticle = gun != HangoutGun.Fists;
            if (reticle != _reticleOn) { _reticleOn = reticle; _reticle.enabled = reticle; }
            // Aimed down the gun, the crosshair tightens and goes white.
            if (reticle)
            {
                float aim = _player.HangoutAimBlend;
                _reticle.rectTransform.localScale = Vector3.one * HangoutAimRules.ReticleScale(aim);
                _reticle.color = Color.Lerp(new Color(1f, .92f, .55f), Color.white, aim);
            }
            bool chill = live && _player.HangoutChill.Value;
            if (chill != _chillOn) { _chillOn = chill; _chill.enabled = chill; }

            // On a touch screen the buttons say it all (GUN, GAS, REVERSE, DRIFT, HORN, GET OUT): no hint line to clutter it.
            bool touch = TouchControls.Active;
            if (_touchLayout != touch) { _touchLayout = touch; LayoutFor(touch); }
            string hint = "";
            if (car != null)
                hint = car.SeatOf(_player) == 0
                    ? GameControls.UsingController ? $"[{GameControls.PadName(PadLayout.Fire)}] gas  ·  [{GameControls.PadName(PadLayout.Focus)}] reverse  ·  [{GameControls.PadName(PadLayout.Jump)}] handbrake  ·  [{GameControls.PadName(PadLayout.Item)}] horn  ·  [{GameControls.InteractLabel}] get out"
                        : touch ? "" : "[W A S D] drive  ·  [Space] handbrake  ·  [Click] horn  ·  [F] get out"
                    : $"Riding with {car.DriverName}  ·  [{GameControls.InteractLabel}] get out";
            else if (live && !_player.IsHidden.Value && !touch)
                hint = HangoutGunRules.Hint(gun, GameControls.UsingController, false, GameControls.PlayStation);
            if (hint != _hintShown) { _hintShown = hint; _hint.text = hint; }

            UpdateTag(live);
            UpdateScores(live);
            UpdateRadio(car, touch);
            UpdateZombie(live);
            if (_combatNotice.enabled && Time.unscaledTime >= _combatNoticeUntil) _combatNotice.enabled = false;

            string speed = car != null && car.SeatOf(_player) == 0 ? Mathf.RoundToInt(Mathf.Abs(car.SpeedMetresPerSecond) * 3.6f) + " km/h" : "";
            if (speed != _speedShown) { _speedShown = speed; _speed.text = speed; }
        }

        // The car radio while riding: "97.9  THE PULL UP  ·  Bouncy Trap Run  ·  [R] next station". The text is rebuilt only when
        // the station changes or a few times a second (a playlist moving on to its next song); the pop runs every frame.
        private void UpdateRadio(HangoutVehicle car, bool touch)
        {
            byte station = car != null ? car.Station.Value : CarRadioRules.Off;
            bool changed = car != _radioCar || station != _radioStation;
            if (changed && car != null) _radioPopAt = Time.unscaledTime;
            _radioCar = car; _radioStation = car != null ? station : byte.MaxValue;
            if (changed || Time.unscaledTime >= _nextRadioAt)
            {
                _nextRadioAt = Time.unscaledTime + .5f;
                string text = "";
                if (car != null)
                {
                    bool on = CarRadioRules.Valid(station);
                    string what = on ? "next station" : "turn it on";
                    string controls = touch ? "" : GameControls.UsingController ? $"[{GameControls.PadName(PadLayout.Right)}] {what}" : $"[R] {what}";
                    text = CarRadioRules.NowPlaying(station, CarRadio.Now);
                    if (controls.Length > 0) text += "  ·  " + controls;
                }
                if (text != _radioShown) { _radioShown = text; _radio.text = text; }
            }
            float pop = car != null ? Mathf.Clamp01(1f - (Time.unscaledTime - _radioPopAt) / .35f) : 0f;
            float scale = 1f + .16f * pop;
            if (_radio.rectTransform.localScale.x != scale) _radio.rectTransform.localScale = new Vector3(scale, scale, 1f);
            var colour = Color.Lerp(RadioColor, RadioPopColor, pop);
            if (_radio.color != colour) _radio.color = colour;
        }

        // The NBA score chip: the favourite team's game as one line, coloured by who's ahead. A few times a second.
        private void UpdateScores(bool live)
        {
            if (Time.unscaledTime < _nextScoresAt) return;
            _nextScoresAt = Time.unscaledTime + .5f;
            string text = "";
            var colour = ScoreEven;
            if (live && NbaScoreboard.ChipOn)
            {
                var board = NbaScoreboard.Ensure();
                string team = NbaScoreboard.Favorite;
                var game = NbaScoreRules.Pick(board.Games, team);
                if (NbaScoreRules.ChipVisible(game, System.DateTime.UtcNow))
                {
                    text = NbaScoreRules.ChipLine(game, team, NbaScoreboard.LocalOffset);
                    int mood = NbaScoreRules.Mood(game, team);
                    colour = mood > 0 ? ScoreAhead : mood < 0 ? ScoreBehind : ScoreEven;
                }
            }
            if (text != _scoresShown) { _scoresShown = text; _scores.text = text; }
            if (_scores.color != colour) _scores.color = colour;
        }

        // TAG: "YOU'RE IT" in pink for the one who is, and who's IT with how far away for everyone else. A few times a second.
        private void UpdateTag(bool live)
        {
            var match = MatchStateNetwork.Instance;
            bool running = live && match != null && match.HangoutTagRunning;
            if (running && Time.unscaledTime < _nextTagAt) return;
            _nextTagAt = Time.unscaledTime + .2f;
            string text = "";
            bool mine = false;
            if (running)
            {
                NetworkPlayerCharacter it = null;
                foreach (var character in NetworkPlayerCharacter.MechanicsActors)
                    if (character != null && character.IsSpawned && !character.IsRecoveryProxy.Value && character.SessionClientId == match.HangoutTagIt.Value) { it = character; break; }
                mine = it == _player;
                float metres = it != null && !mine ? Vector3.Distance(_player.transform.position, it.transform.position) : -1f;
                text = HangoutRules.TagStatus(mine, it != null ? it.PlayerNameNet.Value.ToString() : "", metres, match.HangoutTagLeft.Value);
            }
            if (text == _tagShown) return;
            _tagShown = text;
            _tag.text = text;
            _tag.color = mine ? TagItColor : TagColor;
        }

        public void ShowCombatNotice(string text, bool special)
        {
            if (_combatNotice == null) return;
            _combatNotice.text = text ?? "";
            _combatNotice.color = special ? new Color(1f, .44f, .28f) : new Color(1f, .92f, .55f);
            _combatNotice.enabled = !string.IsNullOrEmpty(text);
            _combatNoticeUntil = Time.unscaledTime + 1.9f;
        }

        private void UpdateZombie(bool live)
        {
            if (_zombieBanner == null || Time.unscaledTime < _nextZombieAt) return;
            _nextZombieAt = Time.unscaledTime + .25f;
            string text = "";
            var arena = HangoutZombieArena.ActiveInstance;
            if (live && arena != null && arena.IsSpawned)
            {
                bool near = (_player.transform.position - arena.arenaCenter).sqrMagnitude < (arena.triggerRadius + 24f) * (arena.triggerRadius + 24f);
                if (arena.SwarmActive.Value && (near || arena.Wave.Value > 0))
                    text = arena.PhaseState.Value == 2
                        ? $"SECTOR Z  ·  WAVE {arena.Wave.Value} CLEARED  ·  KILLS {arena.TotalKills.Value} ({arena.TotalHeadshots.Value} HS)"
                        : $"SECTOR Z  ·  WAVE {arena.Wave.Value}  ·  {arena.AliveCount.Value} LEFT  ·  KILLS {arena.TotalKills.Value}";
                else if (near)
                    text = "SECTOR Z QUARANTINE  ·  STEP INSIDE OR HIT ALARM FOR ZOMBIE SWARM (2/3/4 GUNS)";
            }
            if (text == _zombieShown) return;
            _zombieShown = text;
            _zombieBanner.text = text;
        }
    }
}
